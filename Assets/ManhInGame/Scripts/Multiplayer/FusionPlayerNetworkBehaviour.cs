using System;
using Fusion;
using UnityEngine;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Photon Fusion 2 NetworkBehaviour attached to Assets/Tca/Player.prefab.
    /// - Strictly isolates Input, Camera, AudioListener, and HUD/UI ownership by Object.HasInputAuthority in Spawned().
    /// - Processes movement exclusively in FixedUpdateNetwork() from Fusion NetworkInput (PlayerNetworkInputData)
    ///   and runs local camera look in Render() ordered after NetworkTransform so Host & Client never control each other.
    /// - Synchronizes root & NewPlayerVisual transforms, animations, equipment, held weapons, health/death, respawns, and pickups.
    /// - Leaves Single-player (when Object == null) 100% untouched.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(NetworkTransform))]
    [RequireComponent(typeof(NetworkPlayerAuthorityBridge))]
    [DefaultExecutionOrder(100)]
    public sealed class FusionPlayerNetworkBehaviour : NetworkBehaviour, IBeforeAllTicks
    {
        public static FusionPlayerNetworkBehaviour LocalInstance { get; private set; }

        [Networked] public NetworkString<_32> NetworkNickname { get; set; }
        [Networked] public int NetColorIndex { get; set; }
        [Networked] public int NetworkMapSeed { get; set; }
        [Networked] public Vector3 NetHorizontalVelocity { get; set; }
        [Networked] public float NetVerticalVelocity { get; set; }
        [Networked] public int NetAirJumpsUsed { get; set; }
        [Networked] public float NetLookPitch { get; set; }
        [Networked] public float NetMoveSpeed { get; set; }
        [Networked] public NetworkBool NetGrounded { get; set; }
        [Networked] public NetworkBool NetJumping { get; set; }
        [Networked] public NetworkBool NetConsuming { get; set; }
        [Networked] public float NetCurrentHealth { get; set; }
        [Networked] public float NetMaxHealth { get; set; }
        [Networked] public NetworkBool NetIsDead { get; set; }
        [Networked] public int NetHeldItemId { get; set; }
        [Networked] public int NetHelmetId { get; set; }
        [Networked] public int NetTorsoId { get; set; }
        [Networked] public int NetPantsId { get; set; }
        [Networked] public int NetBootsId { get; set; }
        [Networked] public int NetAttackSequence { get; set; }
        [Networked] public int NetAttackComboIndex { get; set; }

        private NetworkPlayerAuthorityBridge authorityBridge;
        private NetworkTransform networkTransform;
        private CharacterController characterController;
        private DucThanh.PlayerController playerController;
        private DucThanh.PlayerStats playerStats;
        private DucThanh.PlayerDeathHandler deathHandler;
        private FirstPersonCamera firstPersonCamera;
        private FusionSessionBackend backend;

        private int localAttackSequence;
        private int localAttackCombo;
        private float nextVisualStateSendTime;
        private string lastAppliedNickname;
        private int lastAppliedColorIndex = -1;
        private bool lastAppliedDeadState;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LocalInstance = null;
        }

        public void InitializePreSpawnState(Vector3 spawnPos, Quaternion spawnRot, string nickname, int colorIndex, int mapSeed)
        {
            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            transform.SetPositionAndRotation(spawnPos, spawnRot);

            if (!string.IsNullOrWhiteSpace(nickname))
                NetworkNickname = nickname;
            NetColorIndex = PlayerColorCustomization.ClampIndex(colorIndex);
            if (mapSeed != 0)
                NetworkMapSeed = mapSeed;
            NetHorizontalVelocity = Vector3.zero;
            NetVerticalVelocity = 0f;
            NetAirJumpsUsed = 0;
            NetIsDead = false;
            var stats = GetComponent<DucThanh.PlayerStats>();
            NetMaxHealth = stats != null ? stats.MaxHealth : 130f;
            NetCurrentHealth = NetMaxHealth;
        }

        public override void Spawned()
        {
            authorityBridge = GetComponent<NetworkPlayerAuthorityBridge>();
            networkTransform = GetComponent<NetworkTransform>();
            characterController = GetComponent<CharacterController>();
            playerController = GetComponent<DucThanh.PlayerController>();
            playerStats = GetComponent<DucThanh.PlayerStats>();
            deathHandler = GetComponent<DucThanh.PlayerDeathHandler>();
            firstPersonCamera = GetComponent<FirstPersonCamera>();
            backend = FindFirstObjectByType<FusionSessionBackend>();

            bool isLocal = Object.HasInputAuthority;
            bool hasStateAuth = Object.HasStateAuthority;
            int ownerId = Object.InputAuthority.PlayerId;

            gameObject.name = isLocal ? $"Player_Local_{ownerId}" : $"Player_Remote_{ownerId}";

            // Reset CharacterController cached native position at exact spawn pose so first Move() never snaps back to prefab origin!
            Vector3 initialPos = transform.position;
            Quaternion initialRot = transform.rotation;
            if (characterController != null)
            {
                characterController.enabled = false;
                transform.SetPositionAndRotation(initialPos, initialRot);
                Physics.SyncTransforms();
            }

            string nick = isLocal
                ? PlayerPrefs.GetString("Nightfall_Nickname", $"Survivor_{ownerId}")
                : NetworkNickname.ToString();

            if (authorityBridge != null)
            {
                authorityBridge.ConfigureAuthority(isLocal, hasStateAuth, ownerId, nick);
                // Keep NetworkTransform active on ALL peers so Fusion replicates & interpolates positions smoothly in Editor & Build.
                authorityBridge.SetExternalTransformSync(networkTransform != null);
            }

            if (networkTransform != null)
                networkTransform.enabled = true;

            if (playerController != null)
                playerController.ResetMotionState();

            if (isLocal)
            {
                LocalInstance = this;
                if (firstPersonCamera != null)
                    firstPersonCamera.ResetViewAngles(initialRot.eulerAngles.y, 0f);

                if (playerController != null)
                {
                    playerController.OnAttackCombo -= HandleLocalAttackCombo;
                    playerController.OnAttackCombo += HandleLocalAttackCombo;
                }
            }

            if (hasStateAuth && backend != null)
            {
                if (NetworkMapSeed == 0 && backend.MapSeed != 0)
                    NetworkMapSeed = backend.MapSeed;
                if (playerStats != null)
                {
                    NetMaxHealth = playerStats.MaxHealth;
                    NetCurrentHealth = playerStats.CurrentHealth;
                    NetIsDead = playerStats.IsDead;
                }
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
                if (hasStateAuth)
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
                lastAppliedDeadState = NetIsDead;
                if (NetIsDead && playerStats != null && !playerStats.IsDead)
                    playerStats.ApplyRemoteNetworkState(0f, NetMaxHealth, true);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (playerController != null)
                playerController.OnAttackCombo -= HandleLocalAttackCombo;
            if (LocalInstance == this)
                LocalInstance = null;
        }

        private void HandleLocalAttackCombo(int comboIndex)
        {
            localAttackSequence++;
            localAttackCombo = comboIndex & 1;
        }

        /// <summary>
        /// Collects Fusion NetworkInput strictly from THIS local machine's Player (Object.HasInputAuthority).
        /// Called by FusionSessionBackend.OnInput().
        /// </summary>
        public bool TryBuildLocalNetworkInput(out PlayerNetworkInputData inputData)
        {
            inputData = default;
            if (Object == null || !Object.IsValid || !Object.HasInputAuthority || playerController == null)
                return false;

            return playerController.TryCollectFusionInput(firstPersonCamera, out inputData);
        }

        /// <summary>
        /// Runs right after NetworkTransform.BeforeAllTicks restores transform state during client resimulation,
        /// ensuring Unity's native CharacterController & velocity state match the authoritative tick state.
        /// </summary>
        void IBeforeAllTicks.BeforeAllTicks(bool resimulation, int tickCount)
        {
            if (Object == null || !Object.IsValid) return;
            if (!Object.HasStateAuthority && !Object.HasInputAuthority) return;

            if (resimulation)
            {
                if (characterController != null && characterController.enabled)
                {
                    Vector3 pos = transform.position;
                    Quaternion rot = transform.rotation;
                    characterController.enabled = false;
                    transform.SetPositionAndRotation(pos, rot);
                    characterController.enabled = true;
                }

                if (playerController != null)
                {
                    playerController.SetNetworkMotionState(NetHorizontalVelocity, NetVerticalVelocity, NetAirJumpsUsed);
                }
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (Object == null || !Object.IsValid) return;

            // 1. Authoritative & predicted movement strictly driven by THIS player's NetworkInput
            if (GetInput<PlayerNetworkInputData>(out var netInput))
            {
                if (playerController != null)
                {
                    playerController.SetNetworkMotionState(NetHorizontalVelocity, NetVerticalVelocity, NetAirJumpsUsed);
                    playerController.SimulateNetworkTick(netInput, Runner.DeltaTime);
                    playerController.GetNetworkMotionState(out Vector3 hVel, out float vVel, out int airJumps);
                    NetHorizontalVelocity = hVel;
                    NetVerticalVelocity = vVel;
                    NetAirJumpsUsed = airJumps;

                    if (Object.HasStateAuthority)
                    {
                        NetLookPitch = netInput.lookPitch;
                        NetMoveSpeed = playerController.NormalizedAnimSpeed;
                        NetGrounded = playerController.IsCharacterGrounded;
                        NetJumping = !playerController.IsCharacterGrounded && playerController.VerticalVelocity > 0.5f;
                    }
                }
            }

            // 2. Local equipment / held item / attack / health state sync from InputAuthority -> StateAuthority
            if (Object.HasInputAuthority && authorityBridge != null && Runner.IsForward)
            {
                PlayerNetworkStateSnapshot snap = authorityBridge.CaptureLocalState(localAttackSequence, localAttackCombo);
                float curHp = playerStats != null ? playerStats.CurrentHealth : 130f;
                float maxHp = playerStats != null ? playerStats.MaxHealth : 130f;
                bool dead = playerStats != null && playerStats.IsDead;

                if (Object.HasStateAuthority)
                {
                    ApplyVisualAndStatsToNetworked(snap, curHp, maxHp, dead);
                }
                else if (Time.unscaledTime >= nextVisualStateSendTime)
                {
                    nextVisualStateSendTime = Time.unscaledTime + 0.05f;
                    RPC_SyncClientVisualAndStats(
                        snap.consuming,
                        snap.heldItemId,
                        snap.helmetId,
                        snap.torsoId,
                        snap.pantsId,
                        snap.bootsId,
                        snap.attackSequence,
                        snap.attackComboIndex,
                        curHp,
                        maxHp,
                        dead);
                }
            }
        }

        public override void Render()
        {
            if (Object == null || !Object.IsValid || authorityBridge == null) return;

            authorityBridge.EnsureVisualAlignedWithRoot();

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

            if (Object.HasInputAuthority)
            {
                // Render zero-latency local camera look after NetworkTransform interpolation
                if (firstPersonCamera != null && firstPersonCamera.enabled)
                    firstPersonCamera.RenderLocalCamera();
                return;
            }

            // Remote proxy: mirror death / revive transitions and visual animation state
            if (playerStats != null && (bool)NetIsDead != lastAppliedDeadState)
            {
                lastAppliedDeadState = NetIsDead;
                playerStats.ApplyRemoteNetworkState(NetCurrentHealth, NetMaxHealth, NetIsDead);
            }

            authorityBridge.ApplyRemoteState(new PlayerNetworkStateSnapshot
            {
                playerId = Object.InputAuthority.PlayerId,
                position = transform.position,
                yaw = transform.eulerAngles.y,
                pitch = NetLookPitch,
                moveSpeed = NetMoveSpeed,
                grounded = NetGrounded,
                jumping = NetJumping,
                consuming = NetConsuming,
                isDead = NetIsDead,
                heldItemId = NetHeldItemId,
                helmetId = NetHelmetId,
                torsoId = NetTorsoId,
                pantsId = NetPantsId,
                bootsId = NetBootsId,
                attackSequence = NetAttackSequence,
                attackComboIndex = NetAttackComboIndex
            });
        }

        private void ApplyVisualAndStatsToNetworked(PlayerNetworkStateSnapshot snap, float curHp, float maxHp, bool dead)
        {
            NetConsuming = snap.consuming;
            NetHeldItemId = snap.heldItemId;
            NetHelmetId = snap.helmetId;
            NetTorsoId = snap.torsoId;
            NetPantsId = snap.pantsId;
            NetBootsId = snap.bootsId;
            NetAttackSequence = snap.attackSequence;
            NetAttackComboIndex = snap.attackComboIndex;
            NetCurrentHealth = curHp;
            NetMaxHealth = maxHp;
            NetIsDead = dead;
        }

        public void NotifyLocalDeathStateChanged(bool isDeadNow)
        {
            if (Object == null || !Object.IsValid || !Object.HasInputAuthority) return;
            if (Object.HasStateAuthority)
            {
                NetIsDead = isDeadNow;
                if (isDeadNow)
                {
                    NetCurrentHealth = 0f;
                    NetHorizontalVelocity = Vector3.zero;
                    NetVerticalVelocity = 0f;
                    NetMoveSpeed = 0f;
                }
            }
            else
            {
                RPC_ReportDeathState(isDeadNow);
            }
        }

        public void RequestNetworkRespawn()
        {
            if (Object == null || !Object.IsValid || !Object.HasInputAuthority) return;
            if (Object.HasStateAuthority)
            {
                AuthoritativeExecuteRespawn();
            }
            else
            {
                RPC_RequestRespawn();
            }
        }

        private void AuthoritativeExecuteRespawn()
        {
            if (!Object.HasStateAuthority) return;

            Vector3 spawnPos = transform.position + Vector3.up * 1.5f;
            Quaternion spawnRot = Quaternion.identity;
            if (backend == null) backend = FindFirstObjectByType<FusionSessionBackend>();
            if (backend != null)
                backend.ResolveClusterSpawnPoseForPlayer(Object.InputAuthority, out spawnPos, out spawnRot);

            if (characterController != null) characterController.enabled = false;
            if (networkTransform != null)
                networkTransform.Teleport(spawnPos, spawnRot);
            else
                transform.SetPositionAndRotation(spawnPos, spawnRot);

            NetHorizontalVelocity = Vector3.zero;
            NetVerticalVelocity = 0f;
            NetAirJumpsUsed = 0;
            NetMoveSpeed = 0f;
            NetIsDead = false;
            if (playerStats != null)
            {
                NetMaxHealth = playerStats.MaxHealth;
                NetCurrentHealth = playerStats.MaxHealth;
            }

            RPC_BroadcastRespawn(spawnPos, spawnRot);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_ReportDeathState(NetworkBool isDeadNow)
        {
            NetIsDead = isDeadNow;
            if (isDeadNow)
            {
                NetCurrentHealth = 0f;
                NetHorizontalVelocity = Vector3.zero;
                NetVerticalVelocity = 0f;
                NetMoveSpeed = 0f;
                if (playerStats != null && !playerStats.IsDead)
                    playerStats.ApplyRemoteNetworkState(0f, NetMaxHealth, true);
            }
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_RequestRespawn()
        {
            AuthoritativeExecuteRespawn();
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_BroadcastRespawn(Vector3 spawnPos, Quaternion spawnRot)
        {
            lastAppliedDeadState = false;
            bool enableCC = Object != null && Object.IsValid && (Object.HasStateAuthority || Object.HasInputAuthority);
            if (deathHandler != null)
            {
                deathHandler.RestoreFromRespawn(spawnPos, spawnRot, enableCC);
            }
            else if (playerStats != null)
            {
                playerStats.ReviveFull();
            }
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
        private void RPC_SyncClientVisualAndStats(
            NetworkBool consuming,
            int heldItemId,
            int helmetId,
            int torsoId,
            int pantsId,
            int bootsId,
            int attackSequence,
            int attackComboIndex,
            float currentHealth,
            float maxHealth,
            NetworkBool isDead)
        {
            NetConsuming = consuming;
            NetHeldItemId = heldItemId;
            NetHelmetId = helmetId;
            NetTorsoId = torsoId;
            NetPantsId = pantsId;
            NetBootsId = bootsId;
            NetAttackSequence = attackSequence;
            NetAttackComboIndex = attackComboIndex;
            NetCurrentHealth = currentHealth;
            NetMaxHealth = maxHealth;
            if ((bool)isDead != (bool)NetIsDead)
            {
                NetIsDead = isDead;
                if (isDead && playerStats != null && !playerStats.IsDead)
                    playerStats.ApplyRemoteNetworkState(0f, maxHealth, true);
            }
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
            if (backend != null)
                backend.RaiseRemotePickupClaimed(pickupKey);
            else
                NetworkWorldPickupRegistry.ApplyRemoteClaim(pickupKey);
        }
    }
}
