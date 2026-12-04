using System.Reflection;
using UnityEngine;

namespace DucThanh
{
    /// <summary>
    /// Đồng bộ thời điểm gây sát thương của Player khớp đúng với animation đánh (hoặc swing fallback),
    /// đồng thời chặn spam click gây nhiều dame liên tiếp khi animation chưa vung xong.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerAttackAnimationSync : MonoBehaviour
    {
        [Header("Animator Attack State")]
        [SerializeField] private string attackStateName = "Attack";
        [SerializeField] private string attackTriggerName = "Attack";
        [SerializeField] private int attackLayerIndex = -1;
        [SerializeField, Range(0.05f, 0.95f)] private float hitNormalizedTime = 0.40f;
        [SerializeField, Range(0.50f, 0.99f)] private float resetTriggerBeforeNormalizedTime = 0.78f;

        [Header("Fallback (khi Animator không có state Attack)")]
        [SerializeField, Min(0.05f)] private float fallbackSwingDuration = 0.28f;
        [SerializeField, Range(0.05f, 0.95f)] private float fallbackHitNormalizedTime = 0.50f;

        [Header("Debug")]
        [SerializeField] private bool logSyncDebug = false;

        private PlayerController playerController;
        private PlayerStats playerStats;
        private Animator animator;

        private int attackStateHash;
        private int attackTriggerHash;
        private int resolvedAttackLayer = -1;
        private bool hasAnimatorAttackState = false;
        private bool hasAttackTriggerParam = false;
        private bool isInitialized = false;
        private bool isSubscribedToOnAttack = false;

        private bool inAttackState = false;
        private int lastAttackCycle = -1;
        private bool hitFiredThisCycle = false;

        private float effectiveFallbackSwingDuration = 0.28f;
        private float fallbackCooldownEndTime = 0f;
        private bool fallbackHitPending = false;
        private float fallbackHitTime = 0f;

        private void Awake()
        {
            InitializeIfNeeded();
        }

        private void OnEnable()
        {
            InitializeIfNeeded();
            SubscribeFallbackIfNeeded();
        }

        private void Start()
        {
            InitializeIfNeeded();
            SubscribeFallbackIfNeeded();
        }

        private void OnDisable()
        {
            UnsubscribeFallback();
            ResetPendingState();
        }

        private void InitializeIfNeeded()
        {
            if (isInitialized) return;
            isInitialized = true;

            playerController = GetComponent<PlayerController>();
            playerStats = GetComponent<PlayerStats>();

            if (GetComponent<Nightfall.Stats.PlayerStatProvider>() != null)
            {
                enabled = false; // ManhInGame/Tca accepted attack owns the hit window
                return;
            }

            if (playerController != null)
            {
                animator = playerController.Animator != null
                    ? playerController.Animator
                    : GetComponentInChildren<Animator>();

                FieldInfo animEventField = typeof(PlayerController).GetField(
                    "useAnimationEventForHit",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (animEventField != null && animEventField.FieldType == typeof(bool))
                {
                    animEventField.SetValue(playerController, true);
                }
            }

            attackStateHash = Animator.StringToHash(attackStateName);
            attackTriggerHash = Animator.StringToHash(attackTriggerName);

            ResolveAnimatorAttackState();
            ResolveFallbackSwingDuration();
        }

        private void ResolveAnimatorAttackState()
        {
            hasAnimatorAttackState = false;
            hasAttackTriggerParam = false;
            resolvedAttackLayer = -1;

            if (animator == null || animator.runtimeAnimatorController == null) return;

            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].type == AnimatorControllerParameterType.Trigger &&
                    parameters[i].name == attackTriggerName)
                {
                    hasAttackTriggerParam = true;
                    break;
                }
            }

            if (!hasAttackTriggerParam) return;

            if (attackLayerIndex >= 0 && attackLayerIndex < animator.layerCount)
            {
                if (animator.HasState(attackLayerIndex, attackStateHash))
                {
                    resolvedAttackLayer = attackLayerIndex;
                    hasAnimatorAttackState = true;
                }
                return;
            }

            for (int i = 0; i < animator.layerCount; i++)
            {
                if (animator.HasState(i, attackStateHash))
                {
                    resolvedAttackLayer = i;
                    hasAnimatorAttackState = true;
                    break;
                }
            }
        }

        private void ResolveFallbackSwingDuration()
        {
            effectiveFallbackSwingDuration = Mathf.Max(0.05f, fallbackSwingDuration);

            Nightfall.Stats.HeldItemSwing swing = GetComponentInChildren<Nightfall.Stats.HeldItemSwing>(true);
            if (swing == null) return;

            FieldInfo durationField = typeof(Nightfall.Stats.HeldItemSwing).GetField(
                "swingDuration",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (durationField != null && durationField.FieldType == typeof(float))
            {
                float val = (float)durationField.GetValue(swing);
                if (val > 0.05f)
                {
                    effectiveFallbackSwingDuration = val;
                }
            }
        }

        private void SubscribeFallbackIfNeeded()
        {
            if (!enabled || hasAnimatorAttackState || isSubscribedToOnAttack || playerController == null) return;

            playerController.OnAttack += HandleFallbackAttack;
            isSubscribedToOnAttack = true;
        }

        private void UnsubscribeFallback()
        {
            if (!isSubscribedToOnAttack || playerController == null) return;

            playerController.OnAttack -= HandleFallbackAttack;
            isSubscribedToOnAttack = false;
        }

        private void HandleFallbackAttack()
        {
            if (Time.time < fallbackCooldownEndTime) return;

            fallbackCooldownEndTime = Time.time + effectiveFallbackSwingDuration;
            fallbackHitPending = true;
            fallbackHitTime = Time.time + effectiveFallbackSwingDuration * fallbackHitNormalizedTime;
        }

        private void ResetPendingState()
        {
            inAttackState = false;
            lastAttackCycle = -1;
            hitFiredThisCycle = false;
            fallbackHitPending = false;
        }

        private void Update()
        {
            if (playerController == null || (playerStats != null && playerStats.IsDead))
            {
                ResetPendingState();
                return;
            }

            if (hasAnimatorAttackState && animator != null && resolvedAttackLayer >= 0)
            {
                AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(resolvedAttackLayer);
                bool isAttack = state.shortNameHash == attackStateHash || state.IsName(attackStateName);

                if (isAttack)
                {
                    int cycle = Mathf.FloorToInt(state.normalizedTime);
                    float cycleProgress = state.normalizedTime - cycle;

                    if (!inAttackState || cycle != lastAttackCycle)
                    {
                        inAttackState = true;
                        lastAttackCycle = cycle;
                        hitFiredThisCycle = false;
                    }

                    if (cycleProgress < resetTriggerBeforeNormalizedTime)
                    {
                        animator.ResetTrigger(attackTriggerHash);
                    }

                    if (!hitFiredThisCycle && cycleProgress >= hitNormalizedTime)
                    {
                        hitFiredThisCycle = true;
                        playerController.UseHitbox();

                        if (logSyncDebug)
                        {
                            Debug.Log($"[PlayerAttackAnimationSync] Triggered UseHitbox at normalizedTime={state.normalizedTime:0.000} (cycleProgress={cycleProgress:0.000})", this);
                        }
                    }
                }
                else
                {
                    inAttackState = false;
                    lastAttackCycle = -1;
                    hitFiredThisCycle = false;
                }
            }
            else if (fallbackHitPending && Time.time >= fallbackHitTime)
            {
                fallbackHitPending = false;
                playerController.UseHitbox();

                if (logSyncDebug)
                {
                    Debug.Log($"[PlayerAttackAnimationSync] Triggered fallback UseHitbox at t={Time.time:0.000}", this);
                }
            }
        }
    }
}
