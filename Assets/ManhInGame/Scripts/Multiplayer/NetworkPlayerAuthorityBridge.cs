using Nightfall.Stats;
using UnityEngine;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Isolates local player control/camera/UI from remote multiplayer player proxies on Player.prefab.
    /// In single-player (default IsLocalAuthority = true), all existing gameplay systems behave identically.
    /// For remote players (IsLocalAuthority = false), disables local input/camera/HUD/AudioListener,
    /// exposes body + armor + eyes on Default layer (0) so other players can see them, and smoothly applies
    /// synchronized movement, Animator state, armor, held weapon, and forward melee swings.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkPlayerAuthorityBridge : MonoBehaviour
    {
        [Header("Authority")]
        [SerializeField] private bool isLocalAuthority = true;
        [SerializeField] private int networkPlayerId;
        [SerializeField] private string playerNickname = "Survivor";

        [Header("Remote Interpolation")]
        [SerializeField, Min(1f)] private float positionLerpSpeed = 14f;
        [SerializeField, Min(1f)] private float rotationLerpSpeed = 16f;
        [SerializeField, Min(0.5f)] private float teleportSnapDistance = 8f;

        private DucThanh.PlayerController playerController;
        private CharacterController characterController;
        private Animator animator;
        private HeldItemController heldItemController;
        private PlayerArmorVisuals armorVisuals;
        private PlayerEyesVisual eyesVisual;
        private PlayerRigAttack rigAttack;
        private PlayerConsumeController consumeController;
        private PlayerWorldInteraction worldInteraction;
        private FurnacePlacement furnacePlacement;
        private GameplayAudioManager gameplayAudio;
        private CombatAudioController combatAudio;

        private PlayerNetworkStateSnapshot targetSnapshot;
        private bool hasSnapshot;
        private int lastAppliedAttackSequence;
        private bool externalTransformSync;

        public void SetExternalTransformSync(bool enabled)
        {
            externalTransformSync = enabled;
        }

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int GroundedHash = Animator.StringToHash("Grounded");
        private static readonly int JumpingHash = Animator.StringToHash("Jumping");
        private static readonly int EatingHash = Animator.StringToHash("Eating");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int AnimationSpeedHash = Animator.StringToHash("AnimationSpeed");

        public bool IsLocalAuthority => isLocalAuthority;
        public int NetworkPlayerId => networkPlayerId;
        public string PlayerNickname => playerNickname;

        private void Awake()
        {
            CacheComponents();
        }

        private void CacheComponents()
        {
            if (playerController == null) playerController = GetComponent<DucThanh.PlayerController>();
            if (characterController == null) characterController = GetComponent<CharacterController>();
            if (animator == null) animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>(true);
            if (heldItemController == null) heldItemController = GetComponent<HeldItemController>();
            if (armorVisuals == null) armorVisuals = GetComponent<PlayerArmorVisuals>();
            if (eyesVisual == null) eyesVisual = GetComponent<PlayerEyesVisual>();
            if (rigAttack == null) rigAttack = GetComponent<PlayerRigAttack>();
            if (consumeController == null) consumeController = GetComponent<PlayerConsumeController>();
            if (worldInteraction == null) worldInteraction = GetComponent<PlayerWorldInteraction>();
            if (furnacePlacement == null) furnacePlacement = GetComponent<FurnacePlacement>();
            if (gameplayAudio == null) gameplayAudio = GetComponent<GameplayAudioManager>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudioController>();
        }

        /// <summary>
        /// Configures this Player instance as either the Local controlled player or a Remote visual proxy.
        /// Called by the Photon Fusion NetworkBehaviour when the networked Player spawns.
        /// </summary>
        public void ConfigureAuthority(bool local, int playerId, string nickname)
        {
            CacheComponents();
            isLocalAuthority = local;
            networkPlayerId = playerId;
            if (!string.IsNullOrWhiteSpace(nickname))
                playerNickname = nickname;

            // Local-only gameplay/input/HUD/camera scripts
            if (playerController != null) playerController.enabled = local;
            if (characterController != null) characterController.enabled = local;
            if (consumeController != null) consumeController.enabled = local;
            if (worldInteraction != null) worldInteraction.enabled = local;
            if (furnacePlacement != null) furnacePlacement.enabled = local;
            if (gameplayAudio != null) gameplayAudio.enabled = local;
            if (combatAudio != null) combatAudio.enabled = local;

            // First-person camera, ViewModelCamera, AudioListeners, and HUDCanvas are strictly local-only
            foreach (Camera cam in GetComponentsInChildren<Camera>(true))
                cam.enabled = local && cam.gameObject.activeSelf;

            foreach (AudioListener listener in GetComponentsInChildren<AudioListener>(true))
            {
                bool keep = local && listener.gameObject.name != "ViewModelCamera";
                listener.enabled = keep;
            }

            Transform hudCanvas = transform.Find("HUDCanvas");
            if (hudCanvas != null)
                hudCanvas.gameObject.SetActive(local);

            // Disable local FirstPersonCamera look script on remote proxies
            var fpsCam = GetComponent<FirstPersonCamera>();
            if (fpsCam != null) fpsCam.enabled = local;

            var building = GetComponent<PlayerBuilding>();
            if (building != null) building.enabled = local;

            if (!local)
            {
                // Make remote player's body, armor, and eyes visible on Default layer (0) to local player's camera!
                Transform bodyRoot = transform.Find("GameObject/NewPlayerVisual") ?? transform.Find("GameObject/newPlayer");
                if (bodyRoot != null)
                {
                    foreach (var smr in bodyRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        smr.gameObject.layer = 0;
                        smr.updateWhenOffscreen = true;
                    }
                }
                if (eyesVisual != null)
                {
                    eyesVisual.SetMatchBodyLayer(false);
                    eyesVisual.SetLayerImmediate(0);
                }
                if (heldItemController != null)
                    heldItemController.SetLocalViewEnabled(false);
            }
        }

        /// <summary>
        /// Captures the local player's current authoritative state for network transmission.
        /// </summary>
        public PlayerNetworkStateSnapshot CaptureLocalState(int attackSeq, int attackCombo)
        {
            CacheComponents();
            var equip = GetComponent<PlayerEquipment>();
            int heldId = 0;
            if (HotbarManager.Instance != null)
            {
                var item = HotbarManager.Instance.GetSelectedItem();
                if (item != null) heldId = item.id;
            }

            Vector3 vel = playerController != null ? playerController.Velocity : Vector3.zero;
            float animMoveSpeed = playerController != null
                ? playerController.NormalizedAnimSpeed
                : new Vector2(vel.x, vel.z).magnitude / 5f;

            return new PlayerNetworkStateSnapshot
            {
                playerId = networkPlayerId,
                position = transform.position,
                yaw = transform.eulerAngles.y,
                moveSpeed = animMoveSpeed,
                grounded = playerController == null || playerController.IsCharacterGrounded,
                jumping = playerController != null && !playerController.IsCharacterGrounded && playerController.VerticalVelocity > 0.5f,
                consuming = playerController != null && playerController.IsConsuming,
                heldItemId = heldId,
                helmetId = equip != null ? equip.GetId(ArmorSlot.Helmet) : 0,
                torsoId = equip != null ? equip.GetId(ArmorSlot.Torso) : 0,
                pantsId = equip != null ? equip.GetId(ArmorSlot.Pants) : 0,
                bootsId = equip != null ? equip.GetId(ArmorSlot.Boots) : 0,
                attackSequence = attackSeq,
                attackComboIndex = attackCombo
            };
        }

        /// <summary>
        /// Feeds an incoming synchronized network state into this remote player proxy.
        /// </summary>
        public void ApplyRemoteState(PlayerNetworkStateSnapshot snapshot)
        {
            if (isLocalAuthority) return;
            CacheComponents();

            if (!hasSnapshot)
            {
                transform.position = snapshot.position;
                transform.rotation = Quaternion.Euler(0f, snapshot.yaw, 0f);
                lastAppliedAttackSequence = snapshot.attackSequence;
                hasSnapshot = true;
            }

            targetSnapshot = snapshot;

            if (heldItemController != null)
                heldItemController.SetRemoteHeldItem(snapshot.heldItemId);

            if (armorVisuals != null)
                armorVisuals.SetRemoteEquipmentIds(snapshot.helmetId, snapshot.torsoId, snapshot.pantsId, snapshot.bootsId);

            if (snapshot.attackSequence != lastAppliedAttackSequence)
            {
                lastAppliedAttackSequence = snapshot.attackSequence;
                if (animator != null && HasAnimatorTrigger(animator, AttackHash))
                {
                    animator.ResetTrigger(AttackHash);
                    animator.SetTrigger(AttackHash);
                }
                if (rigAttack != null && rigAttack.isActiveAndEnabled)
                    rigAttack.TriggerNetworkAttack(snapshot.attackComboIndex);
            }
        }

        private static bool HasAnimatorTrigger(Animator anim, int hash)
        {
            if (anim == null || anim.runtimeAnimatorController == null) return false;
            var parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == hash && parameters[i].type == AnimatorControllerParameterType.Trigger)
                    return true;
            }
            return false;
        }

        private void Update()
        {
            if (isLocalAuthority || !hasSnapshot) return;

            if (!externalTransformSync)
            {
                float dt = Time.deltaTime;
                float dist = Vector3.Distance(transform.position, targetSnapshot.position);
                if (dist >= teleportSnapDistance)
                    transform.position = targetSnapshot.position;
                else
                    transform.position = Vector3.Lerp(transform.position, targetSnapshot.position, 1f - Mathf.Exp(-positionLerpSpeed * dt));

                Quaternion targetRot = Quaternion.Euler(0f, targetSnapshot.yaw, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-rotationLerpSpeed * dt));
            }

            if (animator != null && animator.runtimeAnimatorController != null)
            {
                animator.SetFloat(SpeedHash, targetSnapshot.moveSpeed, 0.05f, Time.deltaTime);
                animator.SetBool(GroundedHash, targetSnapshot.grounded);
                animator.SetBool(JumpingHash, targetSnapshot.jumping);
                animator.SetBool(EatingHash, targetSnapshot.consuming);
                animator.SetFloat(AnimationSpeedHash, targetSnapshot.moveSpeed > 1.05f ? 1.3f : 1f);
            }
        }
    }
}
