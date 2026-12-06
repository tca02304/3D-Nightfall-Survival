using UnityEngine;
using Nightfall.Stats;

// Visual-only procedural upper-arm/hand attack, layered after Animator evaluation.
// Disable this component if a dedicated attack clip already drives these bones correctly.
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class PlayerRigAttack : MonoBehaviour
{
    [SerializeField] private DucThanh.PlayerController combatController;
    [SerializeField] private HeldItemController heldController;
    [SerializeField] private HeldItemSwing cameraSwing;
    [SerializeField] private Animator animator;
    [SerializeField] private Transform rightShoulder, rightHand;
    [Header("Procedural attack (Player-relative axes, degrees)")]
    [SerializeField] private Vector3 shoulderEuler = new Vector3(65, 18, -12);
    [SerializeField] private Vector3 handEuler = new Vector3(22, 8, 0);
    [SerializeField, Min(.05f)] private float fallbackDuration = .4f;
    [SerializeField] private bool useHeldSwingTiming = true;
    [SerializeField] private bool animateWhenEmptyHand = true;
    private PlayerStatProvider stats;
    private DucThanh.PlayerController subscribed;
    private bool playing;
    private float elapsed, duration;
    private HeldItemSwingProfile profile;
    private Quaternion shoulderBefore, shoulderAfter, handBefore, handAfter;
    private bool shoulderApplied, handApplied;

    private void OnEnable()
    {
        if (combatController == null) combatController = GetComponentInParent<DucThanh.PlayerController>();
        if (heldController == null) heldController = GetComponentInParent<HeldItemController>();
        if (cameraSwing == null) cameraSwing = GetComponentInChildren<HeldItemSwing>(true);
        if (animator == null) animator = combatController != null ? combatController.Animator : GetComponentInChildren<Animator>(true);
        if (animator == null) animator = GetComponentInChildren<Animator>(true);
        stats = GetComponentInParent<PlayerStatProvider>();
        if (rightShoulder == null) rightShoulder = FindBone("Shoulder.R", HumanBodyBones.RightUpperArm);
        if (rightHand == null) rightHand = FindBone("Hand.R", HumanBodyBones.RightHand);
        if (combatController != null) { subscribed = combatController; subscribed.OnAttack += StartAttack; }
        if (rightShoulder == null || rightHand == null || subscribed == null) Debug.LogWarning("[V35 Rig] Assign PlayerController, Shoulder.R and Hand.R.", this);
    }
    private Transform FindBone(string boneName, HumanBodyBones human)
    {
        if (animator != null && animator.isHuman && animator.avatar != null && animator.avatar.isValid)
        { var bone = animator.GetBoneTransform(human); if (bone != null) return bone; }
        var root = animator != null ? animator.transform : transform;
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == boneName) return t;
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == boneName) return t;
        return null;
    }
    private void StartAttack()
    {
        if (rightShoulder == null || rightHand == null) return;
        if (!animateWhenEmptyHand && (heldController == null || heldController.CurrentItem == null)) return;
        Restore();
        profile = useHeldSwingTiming && cameraSwing != null ? cameraSwing.GetEffectiveProfile() : null;
        if (profile != null && !profile.enabled) { playing = false; return; }
        duration = Mathf.Max(.05f, profile != null ? profile.duration : fallbackDuration);
        if (stats != null && (profile == null || profile.scaleWithAttackSpeed)) duration = Mathf.Max(.05f, duration / Mathf.Max(.05f, stats.GetStat(StatType.AttackSpeed)));
        elapsed = 0; playing = true;
    }
    // Restore only if our previous output is still present, never overwrite a new Animator pose.
    private void Restore()
    {
        if (handApplied && rightHand != null && Quaternion.Angle(rightHand.localRotation, handAfter) < .1f) rightHand.localRotation = handBefore;
        if (shoulderApplied && rightShoulder != null && Quaternion.Angle(rightShoulder.localRotation, shoulderAfter) < .1f) rightShoulder.localRotation = shoulderBefore;
        handApplied = shoulderApplied = false;
    }
    private void Update() { Restore(); }
    private void LateUpdate()
    {
        if (!playing) return;
        if (rightShoulder == null || rightHand == null || !rightShoulder.gameObject.activeInHierarchy || !rightHand.gameObject.activeInHierarchy) { playing = false; Restore(); return; }
        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);
        if (t >= 1) { playing = false; Restore(); return; }
        float a = profile != null && profile.rotationCurve != null ? profile.rotationCurve.Evaluate(t) : HeldItemSwingProfile.DefaultCurve().Evaluate(t);
        Apply(rightShoulder, shoulderEuler * a, out shoulderBefore, out shoulderAfter); shoulderApplied = true;
        Apply(rightHand, handEuler * a, out handBefore, out handAfter); handApplied = true;
    }
    private void Apply(Transform bone, Vector3 euler, out Quaternion before, out Quaternion after)
    {
        before = bone.localRotation;
        Quaternion reference = transform.rotation;
        Quaternion delta = reference * Quaternion.Euler(euler) * Quaternion.Inverse(reference);
        bone.rotation = delta * bone.rotation;
        after = bone.localRotation;
    }
    [ContextMenu("V35 - Preview rig attack (Play Mode)")]
    private void Preview() { if (Application.isPlaying) StartAttack(); }
    [ContextMenu("V35 - Audit rig bindings")]
    private void Audit() { Debug.Log($"[V35 Rig] controller={combatController}, animator={animator}, shoulder={rightShoulder}, hand={rightHand}", this); }
    private void OnDisable() { if (subscribed != null) subscribed.OnAttack -= StartAttack; subscribed = null; playing = false; Restore(); }
}
