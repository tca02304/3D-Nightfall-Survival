using Nightfall.Stats;
using UnityEngine;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Isolates local player control/camera/UI from remote multiplayer player proxies on Player.prefab.
    /// In single-player (default IsLocalAuthority = true), all existing gameplay systems behave identically.
    /// For remote players (IsLocalAuthority = false), disables local input/camera/HUD/AudioListener/persistence,
    /// exposes body + armor + eyes + held weapon on Default layer (0) so other players see them cleanly in Editor & Build,
    /// and smoothly applies synchronized Animator state, armor, held weapon, melee swings, and death state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkPlayerAuthorityBridge : MonoBehaviour
    {
        public static NetworkPlayerAuthorityBridge LocalInstance { get; private set; }

        [Header("Authority")]
        [SerializeField] private bool isLocalAuthority = true;
        [SerializeField] private bool hasNetworkStateAuthority = true;
        [SerializeField] private bool isNetworkSpawned;
        [SerializeField] private int networkPlayerId;
        [SerializeField] private string playerNickname = "Survivor";

        [Header("Remote Interpolation")]
        [SerializeField, Min(1f)] private float positionLerpSpeed = 14f;
        [SerializeField, Min(1f)] private float rotationLerpSpeed = 16f;
        [SerializeField, Min(0.5f)] private float teleportSnapDistance = 8f;

        private DucThanh.PlayerController playerController;
        private DucThanh.PlayerStats playerStats;
        private DucThanh.PlayerDeathHandler deathHandler;
        private FirstPersonCamera firstPersonCamera;
        private CharacterController characterController;
        private Animator animator;
        private HeldItemController heldItemController;
        private PlayerArmorVisuals[] allArmorVisuals;
        private PlayerEyesVisual eyesVisual;
        private PlayerRigAttack rigAttack;
        private PlayerConsumeController consumeController;
        private PlayerWorldInteraction worldInteraction;
        private FurnacePlacement furnacePlacement;
        private GameplayAudioManager gameplayAudio;
        private CombatAudioController combatAudio;
        private PlayerProgressPersistence progressPersistence;
        private PlayerDropBinder dropBinder;
        private PlayerPowerupHUDBinder powerupHudBinder;
        private PlayerDerivedStatsHUD derivedStatsHud;
        private Transform visualHolderTransform;
        private Transform newPlayerVisualTransform;
        private Transform headBoneTransform;

        private PlayerNetworkStateSnapshot targetSnapshot;
        private bool hasSnapshot;
        private int lastAppliedAttackSequence;
        private bool externalTransformSync;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int GroundedHash = Animator.StringToHash("Grounded");
        private static readonly int JumpingHash = Animator.StringToHash("Jumping");
        private static readonly int EatingHash = Animator.StringToHash("Eating");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int AnimationSpeedHash = Animator.StringToHash("AnimationSpeed");

        public bool IsLocalAuthority => isLocalAuthority;
        public bool HasNetworkStateAuthority => hasNetworkStateAuthority;
        public bool IsNetworkSpawned => isNetworkSpawned;
        public int NetworkPlayerId => networkPlayerId;
        public string PlayerNickname => playerNickname;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LocalInstance = null;
        }

        /// <summary>
        /// Returns true if the given component belongs to a non-networked object or the local HasInputAuthority Player.
        /// Returns false if it belongs to a remote Player proxy (!HasInputAuthority).
        /// </summary>
        public static bool IsObjectLocalAuthority(Component comp)
        {
            if (comp == null) return false;
            var bridge = comp.GetComponentInParent<NetworkPlayerAuthorityBridge>();
            return bridge == null || bridge.IsLocalAuthority;
        }

        /// <summary>
        /// Resolves a component belonging strictly to the local player (never a remote multiplayer proxy).
        /// Works identically in both Single-player and Photon Fusion 2 Multiplayer.
        /// </summary>
        public static T ResolveLocalPlayerComponent<T>(Component context = null) where T : Component
        {
            if (context != null)
            {
                T inParent = context.GetComponentInParent<T>();
                if (inParent != null && IsObjectLocalAuthority(inParent))
                    return inParent;
            }

            if (LocalInstance != null)
            {
                T onLocal = LocalInstance.GetComponent<T>() ?? LocalInstance.GetComponentInChildren<T>(true);
                if (onLocal != null)
                    return onLocal;
            }

            foreach (T candidate in FindObjectsByType<T>(FindObjectsSortMode.None))
            {
                if (candidate != null && IsObjectLocalAuthority(candidate))
                    return candidate;
            }

            return null;
        }

        public void SetExternalTransformSync(bool enabled)
        {
            externalTransformSync = enabled;
        }

        private void Awake()
        {
            CacheComponents();
        }

        private void OnDestroy()
        {
            if (LocalInstance == this)
                LocalInstance = null;
            if (isLocalAuthority && HotbarManager.Instance != null)
                HotbarManager.Instance.ClearLocalPlayerOwner(gameObject);
        }

        private void CacheComponents()
        {
            if (playerController == null) playerController = GetComponent<DucThanh.PlayerController>();
            if (playerStats == null) playerStats = GetComponent<DucThanh.PlayerStats>();
            if (deathHandler == null) deathHandler = GetComponent<DucThanh.PlayerDeathHandler>();
            if (firstPersonCamera == null) firstPersonCamera = GetComponent<FirstPersonCamera>();
            if (characterController == null) characterController = GetComponent<CharacterController>();
            if (animator == null) animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>(true);
            if (heldItemController == null) heldItemController = GetComponent<HeldItemController>();
            if (allArmorVisuals == null || allArmorVisuals.Length == 0)
                allArmorVisuals = GetComponentsInChildren<PlayerArmorVisuals>(true);
            if (eyesVisual == null) eyesVisual = GetComponent<PlayerEyesVisual>();
            if (rigAttack == null) rigAttack = GetComponent<PlayerRigAttack>();
            if (consumeController == null) consumeController = GetComponent<PlayerConsumeController>();
            if (worldInteraction == null) worldInteraction = GetComponent<PlayerWorldInteraction>();
            if (furnacePlacement == null) furnacePlacement = GetComponent<FurnacePlacement>();
            if (gameplayAudio == null) gameplayAudio = GetComponent<GameplayAudioManager>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudioController>();
            if (progressPersistence == null) progressPersistence = GetComponent<PlayerProgressPersistence>();
            if (dropBinder == null) dropBinder = GetComponent<PlayerDropBinder>();
            if (powerupHudBinder == null) powerupHudBinder = GetComponent<PlayerPowerupHUDBinder>();
            if (derivedStatsHud == null) derivedStatsHud = GetComponent<PlayerDerivedStatsHUD>();
            if (visualHolderTransform == null) visualHolderTransform = transform.Find("GameObject");
            if (newPlayerVisualTransform == null)
                newPlayerVisualTransform = transform.Find("GameObject/NewPlayerVisual") ?? transform.Find("GameObject/newPlayer");
            if (headBoneTransform == null && newPlayerVisualTransform != null)
                headBoneTransform = FindChildRecursive(newPlayerVisualTransform, "Head");
        }

        public void ConfigureAuthority(bool local, int playerId, string nickname)
        {
            ConfigureAuthority(local, local, playerId, nickname);
        }

        /// <summary>
        /// Configures this Player instance inside Fusion Spawned() according to Object.HasInputAuthority & Object.HasStateAuthority.
        /// </summary>
        public void ConfigureAuthority(bool local, bool stateAuthority, int playerId, string nickname)
        {
            CacheComponents();
            isNetworkSpawned = true;
            isLocalAuthority = local;
            hasNetworkStateAuthority = stateAuthority;
            networkPlayerId = playerId;
            if (!string.IsNullOrWhiteSpace(nickname))
                playerNickname = nickname;

            // Keep visual hierarchy strictly aligned to root so root NetworkTransform & NewPlayerVisual never drift.
            EnsureVisualAlignedWithRoot();

            // 1. Movement, Look, Stats & Death authority isolation
            bool needCharacterController = local || stateAuthority;
            if (characterController != null)
                characterController.enabled = needCharacterController;

            if (playerController != null)
            {
                playerController.ConfigureNetworkAuthority(true, local, stateAuthority);
                playerController.enabled = local || stateAuthority;
            }

            if (firstPersonCamera != null)
                firstPersonCamera.ConfigureNetworkAuthority(true, local);

            if (playerStats != null)
                playerStats.ConfigureNetworkAuthority(true, local);

            if (deathHandler != null)
                deathHandler.ConfigureNetworkAuthority(true, local);

            // 2. Local-only interaction, audio, persistence, and HUD binders
            if (consumeController != null) consumeController.enabled = local;
            if (worldInteraction != null) worldInteraction.enabled = local;
            if (furnacePlacement != null) furnacePlacement.enabled = local;
            if (gameplayAudio != null) gameplayAudio.enabled = local;
            if (combatAudio != null) combatAudio.enabled = local;
            if (progressPersistence != null) progressPersistence.enabled = local;
            if (dropBinder != null) dropBinder.enabled = local;
            if (powerupHudBinder != null) powerupHudBinder.enabled = local;
            if (derivedStatsHud != null) derivedStatsHud.enabled = local;

            var building = GetComponent<PlayerBuilding>();
            if (building != null) building.enabled = local;

            // 3. Cameras, AudioListeners, and HUDCanvas isolation
            foreach (Camera cam in GetComponentsInChildren<Camera>(true))
            {
                if (!local)
                {
                    cam.enabled = false;
                }
                else
                {
                    cam.enabled = cam.gameObject.activeSelf;
                }
            }

            bool assignedActiveListener = false;
            foreach (AudioListener listener in GetComponentsInChildren<AudioListener>(true))
            {
                bool keep = local && !assignedActiveListener && listener.gameObject.name != "ViewModelCamera";
                listener.enabled = keep;
                if (keep) assignedActiveListener = true;
            }

            Transform hudCanvas = transform.Find("HUDCanvas");
            if (hudCanvas != null)
                hudCanvas.gameObject.SetActive(local);

            if (animator != null)
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            if (!local)
            {
                if (LocalInstance == this)
                    LocalInstance = null;

                // Remote player: detach from local HotbarManager/Equipment and expose ALL visual meshes on Default layer (0)
                if (heldItemController != null)
                    heldItemController.SetRemoteHeldItem(0);

                if (allArmorVisuals != null)
                {
                    for (int i = 0; i < allArmorVisuals.Length; i++)
                    {
                        if (allArmorVisuals[i] != null)
                            allArmorVisuals[i].SetRemoteEquipmentIds(0, 0, 0, 0);
                    }
                }

                ExposeRemoteVisualsOnDefaultLayer();
            }
            else
            {
                // Local player (Object.HasInputAuthority): register as sole owner for Hotbar, InventoryUI, DeathHandler & HUD binders
                LocalInstance = this;
                BindLocalPlayerToAllUI(hudCanvas);
            }
        }

        private void BindLocalPlayerToAllUI(Transform localHudCanvas)
        {
            var statProvider = GetComponent<PlayerStatProvider>();
            var wallet = GetComponent<GoldWallet>();
            var equipment = GetComponent<PlayerEquipment>();

            if (HotbarManager.Instance != null)
                HotbarManager.Instance.BindLocalPlayerOwner(gameObject);

            foreach (var invUi in FindObjectsByType<InventoryUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (invUi != null)
                    invUi.BindLocalPlayerOwner(gameObject);
            }

            foreach (var eqSlot in FindObjectsByType<EquipmentSlotUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (eqSlot != null)
                    eqSlot.BindOwner(equipment);
            }

            foreach (var fullStats in FindObjectsByType<InventoryFullStatsUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (fullStats != null)
                    fullStats.BindOwner(statProvider, playerStats, wallet);
            }

            foreach (var previewStage in FindObjectsByType<InventoryPlayerPreviewStage>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (previewStage != null)
                    previewStage.BindOwner(equipment);
            }

            if (localHudCanvas != null)
            {
                foreach (var pUi in localHudCanvas.GetComponentsInChildren<DucThanh.PlayerUI>(true))
                    pUi.BindOwner(playerStats);

                foreach (var goldHud in localHudCanvas.GetComponentsInChildren<GoldHUD>(true))
                    goldHud.BindOwner(wallet);

                foreach (var dHud in localHudCanvas.GetComponentsInChildren<PlayerDerivedStatsHUD>(true))
                    dHud.BindOwner(statProvider, wallet);

                foreach (var pGrid in localHudCanvas.GetComponentsInChildren<PowerupGridHUD>(true))
                    pGrid.BindOwner(statProvider);
            }

            if (derivedStatsHud != null)
                derivedStatsHud.BindOwner(statProvider, wallet);

            if (dropBinder != null)
                dropBinder.BindForLocalPlayer();

            if (firstPersonCamera != null)
                CombatHitFeedback.BindLocalPlayerCamera(firstPersonCamera);

            if (UIManager.Instance != null && localHudCanvas != null)
                UIManager.Instance.BindLocalPlayerHud(localHudCanvas);
        }

        private void ExposeRemoteVisualsOnDefaultLayer()
        {
            if (visualHolderTransform != null)
                visualHolderTransform.gameObject.layer = 0;

            Transform bodyRoot = newPlayerVisualTransform ?? visualHolderTransform;
            if (bodyRoot != null)
            {
                SetLayerRecursive(bodyRoot.gameObject, 0);
                foreach (var smr in bodyRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    smr.gameObject.layer = 0;
                    smr.updateWhenOffscreen = true;
                    smr.forceRenderingOff = false;
                }
                foreach (var mr in bodyRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    mr.gameObject.layer = 0;
                    mr.forceRenderingOff = false;
                }
            }

            if (eyesVisual != null)
            {
                eyesVisual.SetMatchBodyLayer(false);
                eyesVisual.SetLayerImmediate(0);
            }
        }

        public void EnsureVisualAlignedWithRoot()
        {
            if (visualHolderTransform != null)
            {
                visualHolderTransform.localPosition = Vector3.zero;
                visualHolderTransform.localRotation = Quaternion.identity;
            }
            if (newPlayerVisualTransform != null)
            {
                newPlayerVisualTransform.localPosition = Vector3.zero;
                newPlayerVisualTransform.localRotation = Quaternion.identity;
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
                pitch = firstPersonCamera != null ? firstPersonCamera.CurrentPitch : 0f,
                moveSpeed = animMoveSpeed,
                grounded = playerController == null || playerController.IsCharacterGrounded,
                jumping = playerController != null && !playerController.IsCharacterGrounded && playerController.VerticalVelocity > 0.5f,
                consuming = playerController != null && playerController.IsConsuming,
                isDead = playerStats != null && playerStats.IsDead,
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

            EnsureVisualAlignedWithRoot();

            if (!hasSnapshot)
            {
                if (!externalTransformSync)
                {
                    transform.position = snapshot.position;
                    transform.rotation = Quaternion.Euler(0f, snapshot.yaw, 0f);
                }
                lastAppliedAttackSequence = snapshot.attackSequence;
                hasSnapshot = true;
            }

            targetSnapshot = snapshot;

            if (heldItemController != null)
            {
                heldItemController.SetRemoteHeldItem(snapshot.heldItemId);
                // Ensure world-hand held weapon meshes are also visible on Default layer (0) for remote observers
                if (newPlayerVisualTransform != null)
                {
                    foreach (var mr in newPlayerVisualTransform.GetComponentsInChildren<MeshRenderer>(true))
                        mr.gameObject.layer = 0;
                }
            }

            if (allArmorVisuals != null)
            {
                for (int i = 0; i < allArmorVisuals.Length; i++)
                {
                    if (allArmorVisuals[i] != null)
                        allArmorVisuals[i].SetRemoteEquipmentIds(snapshot.helmetId, snapshot.torsoId, snapshot.pantsId, snapshot.bootsId);
                }
            }

            if (snapshot.attackSequence != lastAppliedAttackSequence)
            {
                lastAppliedAttackSequence = snapshot.attackSequence;
                if (!snapshot.isDead)
                {
                    if (animator != null && HasAnimatorTrigger(animator, AttackHash))
                    {
                        animator.ResetTrigger(AttackHash);
                        animator.SetTrigger(AttackHash);
                    }
                    if (rigAttack != null && rigAttack.isActiveAndEnabled)
                        rigAttack.TriggerNetworkAttack(snapshot.attackComboIndex);
                }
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

            if (animator != null && animator.runtimeAnimatorController != null && !targetSnapshot.isDead)
            {
                if (animator.speed == 0f)
                    animator.speed = 1f;
                animator.SetFloat(SpeedHash, targetSnapshot.moveSpeed, 0.05f, Time.deltaTime);
                animator.SetBool(GroundedHash, targetSnapshot.grounded);
                animator.SetBool(JumpingHash, targetSnapshot.jumping);
                animator.SetBool(EatingHash, targetSnapshot.consuming);
                animator.SetFloat(AnimationSpeedHash, targetSnapshot.moveSpeed > 1.05f ? 1.3f : 1f);
            }
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            if (string.Equals(root.name, targetName, System.StringComparison.OrdinalIgnoreCase))
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
