using UnityEngine;
using Nightfall.Stats;

// Controlled, natural 4-phase procedural rig attack (Shoulder.R + Hand.R), layered after Animator evaluation.
// Coordinates smaller, natural shoulder rotation with crisp wrist/forearm arc, locked 1:1 to HeldItemSwing's timeline and impact pause.
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class PlayerRigAttack : MonoBehaviour
{
    [SerializeField] private DucThanh.PlayerController combatController;
    [SerializeField] private HeldItemController heldController;
    [SerializeField] private HeldItemSwing cameraSwing;
    [SerializeField] private Animator animator;
    [SerializeField] private Transform rightShoulder, rightHand;

    [Header("Timing & Amplitude (Inspector Configurable)")]
    [SerializeField, Min(0.15f)] private float fallbackDuration = 0.60f;
    [SerializeField, Range(0.2f, 1.8f)] private float shoulderRotationScale = 0.95f;
    [SerializeField, Range(0.2f, 1.8f)] private float handRotationScale = 1.12f;
    [SerializeField, Range(0f, 1.5f)] private float followThroughStrength = 1.05f;
    [SerializeField] private bool useHeldSwingTiming = true;
    [SerializeField] private bool animateWhenEmptyHand = true;

    [Header("Attack 1: Forward-Driven Top-Right -> Bottom-Left (Player-relative degrees)")]
    [SerializeField] private Vector3 attack1WindUpShoulder = new Vector3(-42f, 20f, 12f);
    [SerializeField] private Vector3 attack1WindUpHand = new Vector3(-26f, -8f, 8f);
    [SerializeField] private Vector3 attack1ImpactShoulder = new Vector3(-14f, -32f, -16f);
    [SerializeField] private Vector3 attack1ImpactHand = new Vector3(-8f, -24f, -14f);
    [SerializeField] private Vector3 attack1FollowShoulder = new Vector3(-6f, -38f, -18f);
    [SerializeField] private Vector3 attack1FollowHand = new Vector3(-4f, -30f, -16f);

    [Header("Attack 2: Forward-Driven Top-Left -> Bottom-Right (Player-relative degrees)")]
    [SerializeField] private Vector3 attack2WindUpShoulder = new Vector3(-40f, -24f, -12f);
    [SerializeField] private Vector3 attack2WindUpHand = new Vector3(-24f, 14f, -10f);
    [SerializeField] private Vector3 attack2ImpactShoulder = new Vector3(-14f, 26f, 16f);
    [SerializeField] private Vector3 attack2ImpactHand = new Vector3(-8f, 24f, 14f);
    [SerializeField] private Vector3 attack2FollowShoulder = new Vector3(-6f, 32f, 18f);
    [SerializeField] private Vector3 attack2FollowHand = new Vector3(-4f, 30f, 16f);

    [Header("Safety Clamps (prevent >180 backward arm flip on any rig)")]
    [SerializeField] private Vector3 maxShoulderAngles = new Vector3(52f, 48f, 32f);
    [SerializeField] private Vector3 maxHandAngles = new Vector3(36f, 42f, 30f);

    [Header("Legacy serialized fields (retained for prefab compatibility)")]
    [SerializeField] private Vector3 shoulderEuler = new Vector3(-45f, -14f, 10f);
    [SerializeField] private Vector3 handEuler = new Vector3(-20f, -8f, 0f);

    private PlayerStatProvider stats;
    private DucThanh.PlayerController subscribed;
    private bool playing;
    private int currentComboIndex;
    private float elapsed, duration;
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
        if (combatController != null)
        {
            subscribed = combatController;
            subscribed.OnAttackCombo += StartAttackCombo;
        }
        if (rightShoulder == null || rightHand == null || subscribed == null)
            Debug.LogWarning("[V35 Rig] Assign PlayerController, Shoulder.R and Hand.R.", this);
    }

    private Transform FindBone(string boneName, HumanBodyBones human)
    {
        if (animator != null && animator.isHuman && animator.avatar != null && animator.avatar.isValid)
        {
            var bone = animator.GetBoneTransform(human);
            if (bone != null) return bone;
        }
        var root = animator != null ? animator.transform : transform;
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == boneName) return t;
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == boneName) return t;
        return null;
    }

    public void TriggerNetworkAttack(int comboIndex)
    {
        StartAttackCombo(comboIndex);
    }

    private void StartAttackCombo(int comboIndex)
    {
        if (rightShoulder == null || rightHand == null) return;
        if (!animateWhenEmptyHand && (heldController == null || heldController.CurrentItem == null)) return;
        Restore();

        currentComboIndex = comboIndex & 1;
        float speedMult = stats != null ? Mathf.Max(0.05f, stats.GetStat(StatType.AttackSpeed)) : 1f;
        duration = useHeldSwingTiming && cameraSwing != null
            ? cameraSwing.GetEffectiveDuration(speedMult)
            : Mathf.Max(0.16f, fallbackDuration / speedMult);
        elapsed = 0f;
        playing = true;
    }

    // Restore only if our previous output is still present, never overwrite a new Animator pose.
    private void Restore()
    {
        if (handApplied && rightHand != null && Quaternion.Angle(rightHand.localRotation, handAfter) < 2.0f)
            rightHand.localRotation = handBefore;
        if (shoulderApplied && rightShoulder != null && Quaternion.Angle(rightShoulder.localRotation, shoulderAfter) < 2.0f)
            rightShoulder.localRotation = shoulderBefore;
        handApplied = shoulderApplied = false;
    }

    private void Update() => Restore();

    private void LateUpdate()
    {
        if (rightShoulder == null || rightHand == null ||
            !rightShoulder.gameObject.activeInHierarchy || !rightHand.gameObject.activeInHierarchy ||
            (combatController != null && combatController.IsConsuming))
        {
            playing = false;
            Restore();
            return;
        }

        bool syncedToSwing = useHeldSwingTiming && cameraSwing != null && cameraSwing.isActiveAndEnabled &&
                             (cameraSwing.IsSwinging || cameraSwing.IsPreviewing);
        float t;
        int combo;

        if (syncedToSwing)
        {
            t = cameraSwing.Progress;
            combo = cameraSwing.CurrentComboIndex;
            playing = true;
        }
        else if (playing)
        {
            if (useHeldSwingTiming && cameraSwing != null && cameraSwing.isActiveAndEnabled && !cameraSwing.IsSwinging && !cameraSwing.IsPreviewing)
            {
                playing = false;
                Restore();
                return;
            }
            elapsed += Time.deltaTime;
            t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
            combo = currentComboIndex;
            if (t >= 1f)
            {
                playing = false;
                Restore();
                return;
            }
        }
        else
        {
            return;
        }

        EvaluateRigAngles(t, combo, out Vector3 sEuler, out Vector3 hEuler);
        Vector3 clampedShoulder = ClampAngles(sEuler * shoulderRotationScale, maxShoulderAngles);
        Vector3 clampedHand = ClampAngles(hEuler * handRotationScale, maxHandAngles);

        // Guard against frame-to-frame accumulation if Animator did not overwrite the bone this frame.
        if (shoulderApplied && Quaternion.Angle(rightShoulder.localRotation, shoulderAfter) < 2.0f)
            rightShoulder.localRotation = shoulderBefore;
        if (handApplied && Quaternion.Angle(rightHand.localRotation, handAfter) < 2.0f)
            rightHand.localRotation = handBefore;

        Apply(rightShoulder, clampedShoulder, out shoulderBefore, out shoulderAfter);
        shoulderApplied = true;
        Apply(rightHand, clampedHand, out handBefore, out handAfter);
        handApplied = true;
    }

    private static Vector3 ClampAngles(Vector3 euler, Vector3 maxAbs)
    {
        return new Vector3(
            Mathf.Clamp(euler.x, -Mathf.Abs(maxAbs.x), Mathf.Abs(maxAbs.x)),
            Mathf.Clamp(euler.y, -Mathf.Abs(maxAbs.y), Mathf.Abs(maxAbs.y)),
            Mathf.Clamp(euler.z, -Mathf.Abs(maxAbs.z), Mathf.Abs(maxAbs.z)));
    }

    private void EvaluateRigAngles(float t, int comboIndex, out Vector3 sEuler, out Vector3 hEuler)
    {
        Vector3 sWind = comboIndex == 0 ? attack1WindUpShoulder : attack2WindUpShoulder;
        Vector3 hWind = comboIndex == 0 ? attack1WindUpHand : attack2WindUpHand;
        Vector3 sImp = comboIndex == 0 ? attack1ImpactShoulder : attack2ImpactShoulder;
        Vector3 hImp = comboIndex == 0 ? attack1ImpactHand : attack2ImpactHand;
        Vector3 sFol = sImp + ((comboIndex == 0 ? attack1FollowShoulder : attack2FollowShoulder) - sImp) * followThroughStrength;
        Vector3 hFol = hImp + ((comboIndex == 0 ? attack1FollowHand : attack2FollowHand) - hImp) * followThroughStrength;

        float wEnd = useHeldSwingTiming && cameraSwing != null ? cameraSwing.WindUpEnd : 0.27f;
        float impT = useHeldSwingTiming && cameraSwing != null ? cameraSwing.ImpactNormalized : 0.50f;
        float pauseEnd = useHeldSwingTiming && cameraSwing != null ? cameraSwing.ImpactPauseEnd : 0.60f;
        float recStart = useHeldSwingTiming && cameraSwing != null ? cameraSwing.RecoveryStart : 0.71f;

        if (t <= wEnd)
        {
            float u = t / Mathf.Max(0.001f, wEnd);
            float ease = 1f - (1f - u) * (1f - u);
            sEuler = Vector3.LerpUnclamped(Vector3.zero, sWind, ease);
            hEuler = Vector3.LerpUnclamped(Vector3.zero, hWind, ease);
        }
        else if (t <= impT)
        {
            float u = (t - wEnd) / Mathf.Max(0.001f, impT - wEnd);
            float ease = u < 0.5f ? 4f * u * u * u : 1f - Mathf.Pow(-2f * u + 2f, 3f) * 0.5f;
            sEuler = Vector3.LerpUnclamped(sWind, sImp, ease);
            hEuler = Vector3.LerpUnclamped(hWind, hImp, ease);
        }
        else if (t <= pauseEnd)
        {
            // Match HeldItemSwing's brief tactile impact pause with tiny wrist kick
            float u = (t - impT) / Mathf.Max(0.001f, pauseEnd - impT);
            float kick = Mathf.Sin(u * Mathf.PI) * 3f * followThroughStrength;
            sEuler = sImp;
            hEuler = hImp + new Vector3(-kick, 0f, 0f);
        }
        else if (t <= recStart)
        {
            float u = (t - pauseEnd) / Mathf.Max(0.001f, recStart - pauseEnd);
            float ease = 1f - (1f - u) * (1f - u);
            sEuler = Vector3.LerpUnclamped(sImp, sFol, ease);
            hEuler = Vector3.LerpUnclamped(hImp, hFol, ease);
        }
        else
        {
            float u = (t - recStart) / Mathf.Max(0.001f, 1f - recStart);
            float ease = u * u * (3f - 2f * u);
            sEuler = Vector3.LerpUnclamped(sFol, Vector3.zero, ease);
            hEuler = Vector3.LerpUnclamped(hFol, Vector3.zero, ease);
        }
    }

    private void Apply(Transform bone, Vector3 euler, out Quaternion before, out Quaternion after)
    {
        before = bone.localRotation;
        // Build pure Quaternion delta in Player space (never read/write localEulerAngles to avoid 180-degree gimbal flips).
        Quaternion worldDelta =
            Quaternion.AngleAxis(euler.y, transform.up) *
            Quaternion.AngleAxis(euler.x, transform.right) *
            Quaternion.AngleAxis(euler.z, transform.forward);
        bone.rotation = worldDelta * bone.rotation;
        after = bone.localRotation;
    }

    [ContextMenu("V35 - Preview rig attack 1 (Play Mode)")]
    private void PreviewAttack1() { if (Application.isPlaying) StartAttackCombo(0); }

    [ContextMenu("V35 - Preview rig attack 2 (Play Mode)")]
    private void PreviewAttack2() { if (Application.isPlaying) StartAttackCombo(1); }

    [ContextMenu("V35 - Audit rig bindings")]
    private void Audit()
    {
        Debug.Log($"[V35 Rig] controller={combatController}, animator={animator}, shoulder={rightShoulder}, hand={rightHand}, swing={cameraSwing}", this);
    }

    private void OnDisable()
    {
        if (subscribed != null) subscribed.OnAttackCombo -= StartAttackCombo;
        subscribed = null;
        playing = false;
        Restore();
    }
}
