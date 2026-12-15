using System;
using UnityEngine;

namespace Nightfall.Stats
{
    public enum SwingPhase
    {
        Idle,
        WindUp,
        Attack,
        ImpactPause,
        FollowThrough,
        Recovery
    }

    [DisallowMultipleComponent]
    public sealed class HeldItemSwing : MonoBehaviour
    {
        [SerializeField] private Transform heldItemSocket;
        [SerializeField] private bool requireLockedCursor = true;
        [SerializeField] private bool autoSwingWhileHeld = true;
        [SerializeField] private bool syncWithAcceptedAttack = true;
        [SerializeField] private DucThanh.PlayerController combatController;
        [SerializeField] private HeldItemController heldController;

        [Header("Phase Durations (Seconds - Inspector Configurable)")]
        [SerializeField, Min(0.03f)] private float windUpDuration = 0.165f;
        [SerializeField, Min(0.03f)] private float attackDuration = 0.135f;
        [Tooltip("Brief hit-stop pause at the moment of impact for weight and tactile punch.")]
        [SerializeField, Range(0f, 0.15f)] private float impactPause = 0.065f;
        [SerializeField, Min(0.05f)] private float recoveryDuration = 0.235f;

        [Header("Arc & Impact Feel (Inspector Configurable)")]
        [Tooltip("Scales the overall forward and diagonal sweep width of both ViewModel swings.")]
        [SerializeField, Range(0.5f, 2.2f)] private float attackArc = 1.42f;
        [Tooltip("Controls overshoot follow-through and subtle impact recoil.")]
        [SerializeField, Range(0f, 2.0f)] private float followThroughStrength = 1.15f;
        [SerializeField] private Vector3 impactRecoilPos = new Vector3(0f, -0.028f, -0.06f);
        [SerializeField] private Vector3 impactRecoilEuler = new Vector3(-12f, 0f, 0f);
        [SerializeField] private AnimationCurve windUpCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 1.6f), new Keyframe(0.75f, 0.90f, 0.6f, 0.6f), new Keyframe(1f, 1f, 0f, 0f));
        [SerializeField] private AnimationCurve attackSlashCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0.05f, 0.05f), new Keyframe(0.45f, 0.48f, 2.1f, 2.1f), new Keyframe(0.85f, 0.96f, 1.2f, 1.2f), new Keyframe(1f, 1f, 0.1f, 0f));
        [SerializeField] private AnimationCurve recoveryCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0.4f), new Keyframe(1f, 1f, 0f, 0f));

        [Header("Attack 1: Forward Top-Right -> Center -> Bottom-Left (Camera-space ViewModel)")]
        [SerializeField] private Vector3 attack1WindUpPos = new Vector3(0.22f, 0.28f, -0.06f);
        [SerializeField] private Vector3 attack1WindUpEuler = new Vector3(-42f, 28f, -36f);
        [SerializeField] private Vector3 attack1ImpactPos = new Vector3(-0.44f, -0.18f, 0.24f);
        [SerializeField] private Vector3 attack1ImpactEuler = new Vector3(58f, -72f, 52f);
        [SerializeField] private Vector3 attack1FollowPos = new Vector3(-0.52f, -0.24f, 0.18f);
        [SerializeField] private Vector3 attack1FollowEuler = new Vector3(68f, -82f, 60f);

        [Header("Attack 2: Forward Top-Left -> Center -> Bottom-Right (Camera-space ViewModel)")]
        [SerializeField] private Vector3 attack2WindUpPos = new Vector3(-0.48f, 0.26f, -0.04f);
        [SerializeField] private Vector3 attack2WindUpEuler = new Vector3(-38f, -54f, 46f);
        [SerializeField] private Vector3 attack2ImpactPos = new Vector3(0.24f, -0.18f, 0.24f);
        [SerializeField] private Vector3 attack2ImpactEuler = new Vector3(56f, 64f, -48f);
        [SerializeField] private Vector3 attack2FollowPos = new Vector3(0.32f, -0.24f, 0.18f);
        [SerializeField] private Vector3 attack2FollowEuler = new Vector3(66f, 74f, -56f);

        [Header("Legacy fallback (kept for scene/prefab compatibility)")]
        [SerializeField, Min(0.15f)] private float swingDuration = 0.45f;
        [SerializeField] private Vector3 swingEuler = new Vector3(25f, 55f, 25f);
        [SerializeField] private Vector3 swingPosition = new Vector3(-0.10f, -0.10f, 0.06f);
        [SerializeField] private bool allowLegacyMouseFallback = false;
        [SerializeField] private bool cosmeticSwingForOtherItems = false;
        [SerializeField] private bool unifySwingRotation = true;

        private DucThanh.PlayerController subscribedController;
        private PlayerStatProvider stats;
        private Transform target, model;
        private Vector3 restingPosition;
        private Quaternion restingRotation;
        private bool hasRestingPose;
        private HeldItemSwingProfile active;
        private float elapsed, duration;
        private bool swinging, preview;
        private bool impactFired;
        private float progress;
        private int currentComboIndex;
        private bool externalOverrideActive;
        private bool hitstopPaused;

        public event Action OnSwingImpact;

        public void SetHitstopPaused(bool paused) => hitstopPaused = paused;

        public float TotalBaseDuration => Mathf.Max(0.16f, windUpDuration + attackDuration + impactPause + recoveryDuration);
        public float WindUpEnd => windUpDuration / TotalBaseDuration;
        public float ImpactNormalized => (windUpDuration + attackDuration) / TotalBaseDuration;
        public float AttackEnd => ImpactNormalized;
        public float ImpactPauseEnd => (windUpDuration + attackDuration + impactPause) / TotalBaseDuration;
        public float RecoveryStart => Mathf.Min(0.92f, ImpactPauseEnd + (recoveryDuration * 0.28f) / TotalBaseDuration);
        public float FollowThroughStrength => followThroughStrength;

        public float Progress => progress;
        public bool IsSwinging => swinging;
        public bool IsPreviewing => preview;
        public int CurrentComboIndex => currentComboIndex;
        public SwingPhase CurrentPhase => EvaluatePhase(progress, swinging);

        public bool ExternalOverrideActive
        {
            get => externalOverrideActive;
            set
            {
                if (externalOverrideActive == value) return;
                externalOverrideActive = value;
                if (externalOverrideActive) StopMotion();
            }
        }

        public Transform GetSocketTransform()
        {
            BindTarget();
            return target;
        }

        public Vector3 RestingPosition
        {
            get { BindTarget(); return restingPosition; }
        }

        public Quaternion RestingRotation
        {
            get { BindTarget(); return restingRotation; }
        }

        public float GetEffectiveDuration(float attackSpeedMultiplier)
        {
            var p = GetEffectiveProfile();
            float baseDur = p != null && p.enabled ? Mathf.Max(TotalBaseDuration, p.duration) : TotalBaseDuration;
            bool scale = p == null || p.scaleWithAttackSpeed;
            if (scale) baseDur /= Mathf.Max(0.05f, attackSpeedMultiplier);
            return Mathf.Max(0.16f, baseDur);
        }

        private bool IsCombatItem()
        {
            var item = heldController != null ? heldController.CurrentItem : null;
            return item != null && (
                string.Equals(item.type, "Weapon", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.type, "Tool", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.itemCode, "stone", StringComparison.OrdinalIgnoreCase));
        }

        private static bool MousePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        private static bool MouseHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.isPressed;
#else
            return Input.GetMouseButton(0);
#endif
        }

        private void Awake()
        {
            if (heldItemSocket != null)
            {
                target = heldItemSocket;
                restingPosition = heldItemSocket.localPosition;
                restingRotation = heldItemSocket.localRotation;
                hasRestingPose = true;
            }
        }

        private void OnEnable()
        {
            if (heldController == null) heldController = GetComponentInParent<HeldItemController>();
            if (combatController == null) combatController = GetComponentInParent<DucThanh.PlayerController>();
            if (heldController != null) stats = heldController.GetComponent<PlayerStatProvider>();
            if (stats == null) stats = GetComponentInParent<PlayerStatProvider>();

            if (syncWithAcceptedAttack && combatController != null)
            {
                subscribedController = combatController;
                subscribedController.OnAttackCombo += OnAcceptedAttackCombo;
            }
            else if (!allowLegacyMouseFallback)
            {
                Debug.LogWarning("[V32 Swing] No accepted attack subscription; assign PlayerController and enable sync.", this);
            }
        }

        private bool IsBareHanded()
        {
            if (heldController != null)
                return heldController.CurrentItem == null;
            if (stats != null)
                return stats.HeldItem == null;
            return HotbarManager.Instance != null && HotbarManager.Instance.GetSelectedItem() == null;
        }

        public HeldItemSwingProfile GetEffectiveProfile()
        {
            var item = heldController != null ? heldController.CurrentItem : null;
            if (item == null)
            {
                return new HeldItemSwingProfile
                {
                    itemCode = "empty_hand",
                    enabled = false,
                    duration = TotalBaseDuration,
                    euler = swingEuler,
                    position = swingPosition,
                    scaleWithAttackSpeed = true
                };
            }
            var p = heldController.FindSwingProfile(item.itemCode);
            bool combat = IsCombatItem();
            if (p != null)
            {
                var copy = JsonUtility.FromJson<HeldItemSwingProfile>(JsonUtility.ToJson(p));
                copy.duration = Mathf.Max(TotalBaseDuration, copy.duration);
                if (!combat) copy.pivot = Vector3.zero;
                return copy;
            }
            return new HeldItemSwingProfile
            {
                itemCode = item.itemCode,
                enabled = true,
                duration = TotalBaseDuration,
                euler = swingEuler,
                position = swingPosition,
                scaleWithAttackSpeed = combat
            };
        }

        private bool BindTarget()
        {
            var current = heldController != null ? heldController.CameraPoseTransform : null;
            // Always prefer the camera-aligned HeldItemSwingPivot so +Z/+X/+Y swing axes stay cleanly aligned with the forward view.
            var candidate = heldItemSocket != null ? heldItemSocket : (current != null ? current.parent : null);
            if (candidate != target)
            {
                if (!externalOverrideActive) RestoreTargetToRest();
                target = candidate;
                model = current;
                if (target != null)
                {
                    restingPosition = target.localPosition;
                    restingRotation = target.localRotation;
                    hasRestingPose = true;
                }
            }
            else if (current != model)
            {
                model = current;
            }
            return target != null && model != null && model.gameObject.activeInHierarchy;
        }

        private void OnAcceptedAttackCombo(int comboIndex)
        {
            if (externalOverrideActive || preview || IsBareHanded()) return;
            if (requireLockedCursor && Cursor.lockState != CursorLockMode.Locked) return;
            currentComboIndex = comboIndex & 1;
            StartMotion(false);
        }

        private void StartMotion(bool isPreview)
        {
            if (externalOverrideActive && !isPreview) return;
            BindTarget();
            RestoreTargetToRest();

            var p = GetEffectiveProfile();
            if (p == null || (!p.enabled && !isPreview))
            {
                swinging = false;
                return;
            }

            active = p;
            elapsed = 0f;
            progress = 0f;
            impactFired = false;

            float speedMult = stats != null ? Mathf.Max(0.05f, stats.GetStat(StatType.AttackSpeed)) : 1f;
            duration = Mathf.Max(0.16f, p.duration);
            if (!isPreview && p.scaleWithAttackSpeed)
                duration = Mathf.Max(0.16f, duration / speedMult);

            preview = isPreview;
            swinging = true;
        }

        private void Update()
        {
            if (externalOverrideActive) return;
            BindTarget();
            if (preview) return;
            if (requireLockedCursor && Cursor.lockState != CursorLockMode.Locked)
            {
                StopMotion();
                return;
            }
            if (subscribedController == null && allowLegacyMouseFallback && !swinging && !IsBareHanded() && (MousePressed() || (autoSwingWhileHeld && MouseHeld())))
            {
                currentComboIndex = 1 - currentComboIndex;
                StartMotion(false);
            }
        }

        private void LateUpdate()
        {
            if (externalOverrideActive) return;
            if (!swinging && !preview)
            {
                if (hasRestingPose && target != null)
                    RestoreTargetToRest();
                return;
            }

            bool hasVisual = BindTarget();
            if (swinging)
            {
                if (!hitstopPaused)
                    elapsed += preview ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
                progress = t;

                // Fire damage/gather strictly once right as the weapon arrives at the impact point.
                if (!preview && !impactFired && t >= ImpactNormalized)
                {
                    impactFired = true;
                    OnSwingImpact?.Invoke();
                }

                if (hasVisual) ApplySwingPose(t, currentComboIndex);

                if (t >= 1f)
                {
                    if (!preview && !impactFired)
                    {
                        impactFired = true;
                        OnSwingImpact?.Invoke();
                    }
                    StopMotion();
                }
            }
            else if (preview && hasVisual)
            {
                ApplySwingPose(progress, currentComboIndex);
            }
        }

        public SwingPhase EvaluatePhase(float t, bool isActive)
        {
            if (!isActive) return SwingPhase.Idle;
            if (t < WindUpEnd) return SwingPhase.WindUp;
            if (t < ImpactNormalized) return SwingPhase.Attack;
            if (t < ImpactPauseEnd) return SwingPhase.ImpactPause;
            if (t < RecoveryStart) return SwingPhase.FollowThrough;
            return SwingPhase.Recovery;
        }

        private void ApplySwingPose(float t, int comboIndex)
        {
            if (target == null || !hasRestingPose) return;

            float itemScale = (IsCombatItem() ? 1f : 0.65f) * Mathf.Clamp(attackArc, 0.5f, 2.2f);
            float rotScale = Mathf.Min(1.50f, itemScale);
            Vector3 windPos = (comboIndex == 0 ? attack1WindUpPos : attack2WindUpPos) * itemScale;
            Vector3 windEuler = (comboIndex == 0 ? attack1WindUpEuler : attack2WindUpEuler) * rotScale;
            Vector3 impactPos = (comboIndex == 0 ? attack1ImpactPos : attack2ImpactPos) * itemScale;
            Vector3 impactEuler = (comboIndex == 0 ? attack1ImpactEuler : attack2ImpactEuler) * rotScale;

            Vector3 followDeltaPos = ((comboIndex == 0 ? attack1FollowPos : attack2FollowPos) - (comboIndex == 0 ? attack1ImpactPos : attack2ImpactPos)) * followThroughStrength * itemScale;
            Vector3 followDeltaEuler = ((comboIndex == 0 ? attack1FollowEuler : attack2FollowEuler) - (comboIndex == 0 ? attack1ImpactEuler : attack2ImpactEuler)) * followThroughStrength;
            Vector3 followPos = impactPos + followDeltaPos;
            Vector3 followEuler = impactEuler + followDeltaEuler;

            float wEnd = WindUpEnd;
            float impT = ImpactNormalized;
            float pauseEnd = ImpactPauseEnd;
            float recStart = RecoveryStart;

            Vector3 offsetPos;
            Vector3 offsetEuler;

            if (t <= wEnd)
            {
                // Phase 1: Wind-up — cock weapon clearly into upper-right (Attack 1) or upper-left (Attack 2)
                float u = t / Mathf.Max(0.001f, wEnd);
                float ease = windUpCurve != null && windUpCurve.length > 0 ? windUpCurve.Evaluate(u) : (1f - (1f - u) * (1f - u));
                offsetPos = Vector3.LerpUnclamped(Vector3.zero, windPos, ease);
                offsetEuler = Vector3.LerpUnclamped(Vector3.zero, windEuler, ease);
            }
            else if (t <= impT)
            {
                // Phase 2: Explosive forward-driving diagonal slash cutting through the center crosshair
                float u = (t - wEnd) / Mathf.Max(0.001f, impT - wEnd);
                float ease = attackSlashCurve != null && attackSlashCurve.length > 0 ? attackSlashCurve.Evaluate(u) : (u * u * (3f - 2f * u));
                float arcForward = Mathf.Sin(u * Mathf.PI) * 0.16f * itemScale;
                float arcDrop = -Mathf.Sin(u * Mathf.PI) * 0.035f * itemScale;
                offsetPos = Vector3.LerpUnclamped(windPos, impactPos, ease) + new Vector3(0f, arcDrop, arcForward);
                offsetEuler = Vector3.LerpUnclamped(windEuler, impactEuler, ease);
            }
            else if (t <= pauseEnd)
            {
                // Phase 3: Brief tactile impact pause + subtle recoil kickback
                float u = (t - impT) / Mathf.Max(0.001f, pauseEnd - impT);
                float recoilPulse = Mathf.Sin(u * Mathf.PI) * followThroughStrength;
                offsetPos = impactPos + impactRecoilPos * recoilPulse;
                offsetEuler = impactEuler + impactRecoilEuler * recoilPulse;
            }
            else if (t <= recStart)
            {
                // Phase 4: Punchy follow-through settle after contact
                float u = (t - pauseEnd) / Mathf.Max(0.001f, recStart - pauseEnd);
                float ease = 1f - (1f - u) * (1f - u);
                offsetPos = Vector3.LerpUnclamped(impactPos, followPos, ease);
                offsetEuler = Vector3.LerpUnclamped(impactEuler, followEuler, ease);
            }
            else
            {
                // Phase 5: Smooth ease-in-out recovery back to natural resting pose
                float u = (t - recStart) / Mathf.Max(0.001f, 1f - recStart);
                float ease = recoveryCurve != null && recoveryCurve.length > 0 ? recoveryCurve.Evaluate(u) : (u * u * (3f - 2f * u));
                offsetPos = Vector3.LerpUnclamped(followPos, Vector3.zero, ease);
                offsetEuler = Vector3.LerpUnclamped(followEuler, Vector3.zero, ease);
            }

            // Clamp Z offset and final local Z so the weapon never pushes toward or behind the ViewModelCamera near clip plane.
            offsetPos.z = Mathf.Max(offsetPos.z, -0.16f);

            Quaternion q = Quaternion.Euler(offsetEuler);
            Vector3 pivot = active != null ? active.pivot : Vector3.zero;
            Vector3 finalLocalPos = restingPosition + offsetPos + restingRotation * (pivot - q * pivot);
            finalLocalPos.z = Mathf.Max(finalLocalPos.z, Mathf.Max(0.45f, restingPosition.z - 0.16f));
            target.localPosition = finalLocalPos;
            target.localRotation = q * restingRotation;
        }

        private void RestoreTargetToRest()
        {
            if (hasRestingPose && target != null && !externalOverrideActive)
            {
                target.localPosition = restingPosition;
                target.localRotation = restingRotation;
            }
        }

        public void CancelSwing() => StopMotion();

        public void PreviewSwing()
        {
            if (Application.isPlaying) StartMotion(true);
        }

        public void PreviewAt(float t)
        {
            if (!Application.isPlaying || !BindTarget()) return;
            StopMotion();
            active = GetEffectiveProfile();
            if (active == null) return;
            preview = true;
            swinging = false;
            progress = Mathf.Clamp01(t);
            ApplySwingPose(progress, currentComboIndex);
        }

        public void StopMotion()
        {
            if (swinging || preview) RestoreTargetToRest();
            swinging = false;
            preview = false;
            impactFired = false;
            active = null;
            elapsed = 0f;
            progress = 0f;
            hitstopPaused = false;
        }

        [ContextMenu("V33 - Audit hand rig and Animator")]
        private void AuditRig()
        {
            var c = combatController != null ? combatController : GetComponentInParent<DucThanh.PlayerController>();
            var h = heldController != null ? heldController : GetComponentInParent<HeldItemController>();
            var a = c != null ? c.Animator : null;
            var hand = h != null ? h.HandPoseTransform : null;
            Debug.Log($"[V33 Rig] Controller={c}, Animator={a}, Hand model={hand}, Hand socket={(hand != null ? hand.parent : null)}", this);
        }

        private void OnDisable()
        {
            if (subscribedController != null) subscribedController.OnAttackCombo -= OnAcceptedAttackCombo;
            subscribedController = null;
            StopMotion();
            target = null;
            model = null;
            hasRestingPose = false;
        }
    }
}
