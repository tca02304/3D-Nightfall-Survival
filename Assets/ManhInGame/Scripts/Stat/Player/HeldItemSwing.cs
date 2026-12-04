using UnityEngine;
namespace Nightfall.Stats
{
    [DisallowMultipleComponent]
    public sealed class HeldItemSwing : MonoBehaviour
    {
        [SerializeField] private Transform heldItemSocket;
        [SerializeField] private bool requireLockedCursor = true;
        [SerializeField] private bool autoSwingWhileHeld = true;
        [SerializeField] private bool syncWithAcceptedAttack = true;
        [SerializeField] private DucThanh.PlayerController combatController;
        [Header("Legacy fallback (items without a custom profile)")]
        [SerializeField, Min(.05f)] private float swingDuration = .28f;
        [SerializeField] private Vector3 swingEuler = new Vector3(25, 55, 25);
        [SerializeField] private Vector3 swingPosition = new Vector3(-.10f, -.10f, .06f);
        [SerializeField] private bool allowLegacyMouseFallback = false;
        [SerializeField] private HeldItemController heldController;
        private DucThanh.PlayerController subscribedController;
        private PlayerStatProvider stats;
        private Transform target, model;
        private Vector3 restingPosition;
        private Quaternion restingRotation;
        private HeldItemSwingProfile active;
        private float elapsed, duration;
        private bool swinging, preview;
        private float progress;
        public float Progress => progress;
        [SerializeField] private bool cosmeticSwingForOtherItems = true;
        private int lastAcceptedFrame = -1;
        [Header("V34 - Shared swing direction")]
        [SerializeField] private bool unifySwingRotation = true;
        private static Vector3 MatchRotationRatio(Vector3 euler)
        {
            float peak = Mathf.Max(Mathf.Abs(euler.x), Mathf.Abs(euler.y), Mathf.Abs(euler.z));
            return new Vector3(25f, 55f, 25f) * (peak / 55f);
        }
        private HeldItemSwingProfile ApplySharedDirection(HeldItemSwingProfile profile)
        {
            var item = heldController != null ? heldController.CurrentItem : null;
            bool toolOrWeapon = item != null && (string.Equals(item.type, "Weapon", System.StringComparison.OrdinalIgnoreCase) || string.Equals(item.type, "Tool", System.StringComparison.OrdinalIgnoreCase));
            if (!toolOrWeapon) profile.pivot = Vector3.zero;
            if (unifySwingRotation) profile.euler = MatchRotationRatio(profile.euler);
            return profile;
        }
        private bool IsCombatItem()
        {
            var item = heldController != null ? heldController.CurrentItem : null;
            return item != null && (string.Equals(item.type, "Weapon", System.StringComparison.OrdinalIgnoreCase) || string.Equals(item.type, "Tool", System.StringComparison.OrdinalIgnoreCase) || string.Equals(item.itemCode, "stone", System.StringComparison.OrdinalIgnoreCase));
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
        public bool IsPreviewing => preview;
        private void OnEnable()
        {
            if (heldController == null) heldController = GetComponentInParent<HeldItemController>();
            if (combatController == null) combatController = GetComponentInParent<DucThanh.PlayerController>();
            if (heldController != null) stats = heldController.GetComponent<PlayerStatProvider>();
            if (syncWithAcceptedAttack && combatController != null)
            { subscribedController = combatController; subscribedController.OnAttack += OnAcceptedAttack; }
            else if (!allowLegacyMouseFallback) Debug.LogWarning("[V32 Swing] No accepted attack subscription; assign PlayerController and enable sync.", this);
        }
        public HeldItemSwingProfile GetEffectiveProfile()
        {
            var item = heldController != null ? heldController.CurrentItem : null;
            if (item == null) return null;
            var p = heldController.FindSwingProfile(item.itemCode);
            bool combat = IsCombatItem();
            if (p != null)
            {
                // Do not mutate saved profiles. Upgrade only the untouched V32 curve.
                var copy = JsonUtility.FromJson<HeldItemSwingProfile>(JsonUtility.ToJson(p));
                if (combat && HeldItemSwingProfile.IsOldDefault(copy.translationCurve)) copy.translationCurve = HeldItemSwingProfile.DefaultCurve();
                if (combat && HeldItemSwingProfile.IsOldDefault(copy.rotationCurve)) copy.rotationCurve = HeldItemSwingProfile.DefaultCurve();
                return ApplySharedDirection(copy);
            }
            return ApplySharedDirection(combat ? new HeldItemSwingProfile { itemCode = item.itemCode, enabled = true, duration = swingDuration, euler = swingEuler, position = swingPosition }
                : new HeldItemSwingProfile { itemCode = item.itemCode, enabled = true, duration = .24f, euler = new Vector3(15, 33, 15), position = new Vector3(-.025f, -.04f, .025f), translationCurve = HeldItemSwingProfile.LightCurve(), rotationCurve = HeldItemSwingProfile.LightCurve(), scaleWithAttackSpeed = false });
        }
        private bool BindTarget()
        {
            var current = heldController != null ? heldController.CameraPoseTransform : null;
            var candidate = current != null ? current.parent : heldItemSocket;
            if (candidate != target || current != model)
            {
                StopMotion(); target = candidate; model = current;
                if (target != null) { restingPosition = target.localPosition; restingRotation = target.localRotation; }
            }
            return target != null && model != null && model.gameObject.activeInHierarchy;
        }
        private void OnAcceptedAttack()
        {
            if (preview || (requireLockedCursor && Cursor.lockState != CursorLockMode.Locked)) return;
            lastAcceptedFrame = Time.frameCount;
            StartMotion(false);
        }
        private void StartMotion(bool isPreview)
        {
            if (!BindTarget()) return;
            StopMotion(); var p = GetEffectiveProfile();
            if (p == null || (!p.enabled && !isPreview)) return;
            active = p; elapsed = 0; progress = 0; duration = Mathf.Max(.05f, p.duration);
            if (!isPreview && p.scaleWithAttackSpeed && stats != null)
                duration = Mathf.Max(.05f, duration / Mathf.Max(.05f, stats.GetStat(StatType.AttackSpeed)));
            preview = isPreview; swinging = true;
        }
        private void Update()
        {
            if (!BindTarget()) { StopMotion(); return; }
            if (preview) return;
            if (requireLockedCursor && Cursor.lockState != CursorLockMode.Locked) { StopMotion(); return; }
            if (subscribedController == null && allowLegacyMouseFallback && !swinging && (MousePressed() || (autoSwingWhileHeld && MouseHeld()))) StartMotion(false);
        }
        private void LateUpdate()
        {
            // LateUpdate runs after the combat controller's Update, so an accepted attack wins.
            if (!preview && !swinging && cosmeticSwingForOtherItems && !IsCombatItem() &&
                lastAcceptedFrame != Time.frameCount && Cursor.lockState == CursorLockMode.Locked &&
                Time.timeScale > 0 && MousePressed() && (UIManager.Instance == null || !UIManager.Instance.IsGameplayInputBlocked)) StartMotion(false);
            if (!swinging || !BindTarget() || !swinging) return;
            elapsed += preview ? Time.unscaledDeltaTime : Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            progress = t; Apply(t);
            if (t >= 1f) StopMotion();
        }
        private void Apply(float t)
        {
            if (target == null || active == null) return;
            float a = active.translationCurve != null ? active.translationCurve.Evaluate(t) : Mathf.Sin(t * Mathf.PI);
            float b = active.rotationCurve != null ? active.rotationCurve.Evaluate(t) : Mathf.Sin(t * Mathf.PI);
            var q = Quaternion.Euler(active.euler * b);
            // Offset the socket so that rotation occurs around the specified local pivot.
            target.localPosition = restingPosition + restingRotation * (active.position * a + active.pivot - q * active.pivot);
            target.localRotation = restingRotation * q;
        }
        public void PreviewSwing() { if (Application.isPlaying) StartMotion(true); }
        public void PreviewAt(float t)
        {
            if (!Application.isPlaying || !BindTarget()) return;
            StopMotion(); active = GetEffectiveProfile(); if (active == null) return;
            preview = true; swinging = false; progress = Mathf.Clamp01(t); Apply(progress);
        }
        public void StopMotion()
        {
            if ((swinging || preview) && target != null) { target.localPosition = restingPosition; target.localRotation = restingRotation; }
            swinging = false; preview = false; active = null; elapsed = 0; progress = 0;
        }
        [ContextMenu("V33 - Audit hand rig and Animator")]
        private void AuditRig()
        {
            var c = combatController != null ? combatController : GetComponentInParent<DucThanh.PlayerController>();
            var h = heldController != null ? heldController : GetComponentInParent<HeldItemController>();
            var a = c != null ? c.Animator : null;
            var hand = h != null ? h.HandPoseTransform : null;
            Debug.Log($"[V33 Rig] Controller={c}, Animator={a}, Hand model={hand}, Hand socket={(hand != null ? hand.parent : null)}", this);
            if (a == null) return;
            bool trigger = false;
            foreach (var param in a.parameters) if (param.name == "Attack" && param.type == AnimatorControllerParameterType.Trigger) trigger = true;
            Debug.Log($"[V33 Rig] Animator enabled={a.enabled}, controller={a.runtimeAnimatorController}, Attack trigger={trigger}, speed={a.speed}, culling={a.cullingMode}, hand under Animator={(hand != null && hand.IsChildOf(a.transform))}", a);
            if (Application.isPlaying && a.runtimeAnimatorController != null)
                for (int i = 0; i < a.layerCount; i++) Debug.Log($"[V33 Rig] Layer {i}: {a.GetLayerName(i)}, weight={a.GetLayerWeight(i)}, stateHash={a.GetCurrentAnimatorStateInfo(i).fullPathHash}", a);
        }
        private void OnDisable()
        {
            if (subscribedController != null) subscribedController.OnAttack -= OnAcceptedAttack;
            subscribedController = null; StopMotion(); target = null; model = null;
        }
    }
}
