using System;
using Fusion;
using UnityEngine;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Fusion 2 NetworkBehaviour attached to Player.prefab.
    /// Bridges Fusion Host-Mode authority, NetworkTransform, [Networked] animation/equipment/attack state,
    /// and Host-authoritative world pickup RPCs with Nightfall's existing NetworkPlayerAuthorityBridge.
    /// Single-player (when Object == null or not spawned by Runner) is completely unaffected.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(NetworkPlayerAuthorityBridge))]
    public sealed class FusionPlayerNetworkBehaviour : NetworkBehaviour
    {
        [Networked] public NetworkString<_32> NetworkNickname { get; set; }
        [Networked] public int NetColorIndex { get; set; }
        [Networked] public int NetworkMapSeed { get; set; }
        [Networked] public float NetMoveSpeed { get; set; }
        [Networked] public NetworkBool NetGrounded { get; set; }
        [Networked] public NetworkBool NetJumping { get; set; }
        [Networked] public NetworkBool NetConsuming { get; set; }
        [Networked] public int NetHeldItemId { get; set; }
        [Networked] public int NetHelmetId { get; set; }
        [Networked] public int NetTorsoId { get; set; }
        [Networked] public int NetPantsId { get; set; }
        [Networked] public int NetBootsId { get; set; }
        [Networked] public int NetAttackSequence { get; set; }
        [Networked] public int NetAttackComboIndex { get; set; }

        private NetworkPlayerAuthorityBridge authorityBridge;
        private NetworkTransform networkTransform;
        private DucThanh.PlayerController localPlayerController;
        private FusionSessionBackend backend;

        private int localAttackSequence;
        private int localAttackCombo;
        private float nextClientSendTime;
        private string lastAppliedNickname;
        private int lastAppliedColorIndex = -1;

        public override void Spawned()
        {
            authorityBridge = GetComponent<NetworkPlayerAuthorityBridge>();
            networkTransform = GetComponent<NetworkTransform>();
            localPlayerController = GetComponent<DucThanh.PlayerController>();
            backend = FindFirstObjectByType<FusionSessionBackend>();

            bool isLocal = Object.HasInputAuthority;
            int ownerId = Object.InputAuthority.PlayerId;
            string nick = isLocal
                ? PlayerPrefs.GetString("Nightfall_Nickname", $"Survivor_{ownerId}")
                : NetworkNickname.ToString();

            if (authorityBridge != null)
            {
                authorityBridge.ConfigureAuthority(isLocal, ownerId, nick);
                // On remote proxies where NetworkTransform is active, let NetworkTransform handle transform interpolation.
                authorityBridge.SetExternalTransformSync(!isLocal && networkTransform != null);
            }

            // On a non-Host local Client, let local PlayerController move smoothly without NetworkTransform snapping it back;
            // Client sends authoritative snapshots to Host, which replicates to all other peers via NetworkTransform.
            if (networkTransform != null && isLocal && !Object.HasStateAuthority)
                networkTransform.enabled = false;

            if (isLocal && localPlayerController != null)
            {
                localPlayerController.OnAttackCombo -= HandleLocalAttackCombo;
                localPlayerController.OnAttackCombo += HandleLocalAttackCombo;
            }

            if (Object.HasStateAuthority && backend != null)
            {
                if (NetworkMapSeed == 0 && backend.MapSeed != 0)
                    NetworkMapSeed = backend.MapSeed;
            }
            else if (NetworkMapSeed != 0 && backend != null)
            {
                backend.SetSyncedMapSeed(NetworkMapSeed);
            }

            if (isLocal)
            {
                string myNick = PlayerPrefs.GetString("Nightfall_Nickname", $"Survivor_{ownerId}");
                int myColor = PlayerColorCustomization.GetSavedColorIndex();
                ApplyColorVisual(myColor);
                if (Object.HasStateAuthority)
                {
                    NetworkNickname = myNick;
                    NetColorIndex = myColor;
                    backend?.UpdatePlayerNickname(Object.InputAuthority, myNick);
                    backend?.UpdatePlayerColor(Object.InputAuthority, myColor);
                }
                else
                {
                    RPC_SetNickname(myNick);
                    RPC_SetColorIndex(myColor);
                }
            }
            else
            {
                ApplyColorVisual(NetColorIndex);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (localPlayerController != null)
                localPlayerController.OnAttackCombo -= HandleLocalAttackCombo;
        }

        private void HandleLocalAttackCombo(int comboIndex)
        {
            localAttackSequence++;
            localAttackCombo = comboIndex & 1;
        }

        public override void FixedUpdateNetwork()
        {
            if (Object == null || !Object.IsValid) return;

            if (Object.HasInputAuthority && authorityBridge != null)
            {
                PlayerNetworkStateSnapshot snap = authorityBridge.CaptureLocalState(localAttackSequence, localAttackCombo);

                if (Object.HasStateAuthority)
                {
                    ApplySnapshotToNetworkedProperties(snap);
                }
                else if (Time.unscaledTime >= nextClientSendTime)
                {
                    nextClientSendTime = Time.unscaledTime + 0.04f; // ~25Hz state sync to Host
                    RPC_SyncClientState(
                        snap.position,
                        snap.yaw,
                        snap.moveSpeed,
                        snap.grounded,
                        snap.jumping,
                        snap.consuming,
                        snap.heldItemId,
                        snap.helmetId,
                        snap.torsoId,
                        snap.pantsId,
                        snap.bootsId,
                        snap.attackSequence,
                        snap.attackComboIndex);
                }
            }
        }

        public override void Render()
        {
            if (Object == null || !Object.IsValid || authorityBridge == null) return;

            string currentNick = NetworkNickname.ToString();
            if (!string.IsNullOrEmpty(currentNick) && currentNick != lastAppliedNickname)
            {
                lastAppliedNickname = currentNick;
                backend?.UpdatePlayerNickname(Object.InputAuthority, currentNick);
            }

            if (NetColorIndex != lastAppliedColorIndex)
            {
                ApplyColorVisual(NetColorIndex);
                backend?.UpdatePlayerColor(Object.InputAuthority, NetColorIndex);
            }

            if (Object.HasInputAuthority) return;

            authorityBridge.ApplyRemoteState(new PlayerNetworkStateSnapshot
            {
                playerId = Object.InputAuthority.PlayerId,
                position = transform.position,
                yaw = transform.eulerAngles.y,
                moveSpeed = NetMoveSpeed,
                grounded = NetGrounded,
                jumping = NetJumping,
                consuming = NetConsuming,
                heldItemId = NetHeldItemId,
                helmetId = NetHelmetId,
                torsoId = NetTorsoId,
                pantsId = NetPantsId,
                bootsId = NetBootsId,
                attackSequence = NetAttackSequence,
                attackComboIndex = NetAttackComboIndex
            });
        }

        private void ApplySnapshotToNetworkedProperties(PlayerNetworkStateSnapshot snap)
        {
            NetMoveSpeed = snap.moveSpeed;
            NetGrounded = snap.grounded;
            NetJumping = snap.jumping;
            NetConsuming = snap.consuming;
            NetHeldItemId = snap.heldItemId;
            NetHelmetId = snap.helmetId;
            NetTorsoId = snap.torsoId;
            NetPantsId = snap.pantsId;
            NetBootsId = snap.bootsId;
            NetAttackSequence = snap.attackSequence;
            NetAttackComboIndex = snap.attackComboIndex;
        }

        public void ApplyLocalColorChange(int colorIndex)
        {
            int clamped = PlayerColorCustomization.ClampIndex(colorIndex);
            ApplyColorVisual(clamped);
            if (Object == null || !Object.IsValid) return;
            if (Object.HasStateAuthority)
            {
                NetColorIndex = clamped;
                backend?.UpdatePlayerColor(Object.InputAuthority, clamped);
            }
            else if (Object.HasInputAuthority)
            {
                RPC_SetColorIndex(clamped);
            }
        }

        private void ApplyColorVisual(int colorIndex)
        {
            int clamped = PlayerColorCustomization.ClampIndex(colorIndex);
            lastAppliedColorIndex = clamped;
            PlayerColorCustomization.ApplyColorToCharacter(gameObject, clamped);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_SetNickname(string nickname)
        {
            NetworkNickname = nickname;
            backend?.UpdatePlayerNickname(Object.InputAuthority, nickname);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_SetColorIndex(int colorIndex)
        {
            int clamped = PlayerColorCustomization.ClampIndex(colorIndex);
            NetColorIndex = clamped;
            ApplyColorVisual(clamped);
            backend?.UpdatePlayerColor(Object.InputAuthority, clamped);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_SyncClientState(
            Vector3 position,
            float yaw,
            float moveSpeed,
            bool grounded,
            bool jumping,
            bool consuming,
            int heldItemId,
            int helmetId,
            int torsoId,
            int pantsId,
            int bootsId,
            int attackSequence,
            int attackComboIndex)
        {
            // Host updates the player's NetworkTransform target & [Networked] properties so all peers see it.
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            NetMoveSpeed = moveSpeed;
            NetGrounded = grounded;
            NetJumping = jumping;
            NetConsuming = consuming;
            NetHeldItemId = heldItemId;
            NetHelmetId = helmetId;
            NetTorsoId = torsoId;
            NetPantsId = pantsId;
            NetBootsId = bootsId;
            NetAttackSequence = attackSequence;
            NetAttackComboIndex = attackComboIndex;
        }

        // =====================================================================
        // HOST-AUTHORITATIVE WORLD PICKUP SYNCHRONIZATION
        // =====================================================================
        public void NotifyPickupClaimFromLocal(string pickupKey)
        {
            if (Object == null || !Object.IsValid || string.IsNullOrEmpty(pickupKey))
                return;

            if (Object.HasStateAuthority)
            {
                if (NetworkWorldPickupRegistry.TryAuthoritativeClaim(pickupKey))
                    RPC_BroadcastPickupClaim(pickupKey);
            }
            else
            {
                RPC_RequestPickupClaim(pickupKey, Object.InputAuthority);
            }
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_RequestPickupClaim(string pickupKey, PlayerRef requester)
        {
            if (NetworkWorldPickupRegistry.TryAuthoritativeClaim(pickupKey))
            {
                RPC_ApprovePickupToRequester(pickupKey, requester);
                RPC_BroadcastPickupClaim(pickupKey);
            }
            else
            {
                // Already claimed by another player — ensure requester also depletes stale node.
                RPC_BroadcastPickupClaim(pickupKey);
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        private void RPC_ApprovePickupToRequester(string pickupKey, PlayerRef requester)
        {
            if (Runner != null && Runner.LocalPlayer == requester)
                NetworkWorldPickupRegistry.CompleteApprovedLocalClaim(pickupKey);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_BroadcastPickupClaim(string pickupKey)
        {
            // Authoritative Host already applied local claim if Host was the collector; other peers deplete node.
            if (backend != null)
                backend.RaiseRemotePickupClaimed(pickupKey);
            else
                NetworkWorldPickupRegistry.ApplyRemoteClaim(pickupKey);
        }
    }
}
