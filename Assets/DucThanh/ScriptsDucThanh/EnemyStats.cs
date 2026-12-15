using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace DucThanh
{
    /// <summary>
    /// Component quản lý chỉ số máu, sát thương và cơ chế tăng sức mạnh theo từng ngày cho quái (theo GDD 12, 12.1, 23).
    /// - Hỗ trợ gán EnemyTypeConfigSO để tái sử dụng và quản lý nhiều loại quái tối ưu nhất.
    /// - Hỗ trợ Maximum Scaling Cap, Night Escalation, Blood Moon và Elite Modifiers (Giant / Berserker / Swift).
    /// - Tự động cập nhật chỉ số khi bước sang ngày mới qua DayNightController (không nhảy cấp giữa lúc đang đánh nửa đêm).
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyStats : MonoBehaviour
    {
        [Header("Enemy Type Configuration (Tối ưu cho nhiều loại quái)")]
        [Tooltip("ScriptableObject cấu hình loại quái. Nếu để trống sẽ dùng các thông số mặc định bên dưới.")]
        [SerializeField] private EnemyTypeConfigSO typeConfig;

        [Header("Standalone Stats (Dùng khi không có ScriptableObject)")]
        [SerializeField] private float baseMaxHealth = 100f;
        [SerializeField] private float baseDamage = 15f;
        [SerializeField] private EnemyGrowthType fallbackGrowthType = EnemyGrowthType.Linear;
        [Range(0f, 2f)]
        [SerializeField] private float fallbackHealthGrowthRate = 0.20f;
        [Range(0f, 2f)]
        [SerializeField] private float fallbackDamageGrowthRate = 0.15f;

        [Header("Runtime State (Hiển thị runtime)")]
        [SerializeField] private float currentMaxHealth;
        [SerializeField] private float currentHealth;
        [SerializeField] private float currentDamage;
        [SerializeField] private int registeredDay = 1;
        [SerializeField] private bool isBloodMoonBuffed = false;
        [SerializeField] private bool isElite = false;
        [SerializeField] private EnemyEliteModifier eliteModifier = EnemyEliteModifier.None;
        [Range(0f, 1f)]
        [SerializeField] private float appliedNightProgress = 0f;
        [SerializeField] private float destroyDelay = 0.3f;

        [Header("Debug")]
        [SerializeField] private bool logDamageDebug = true;

        private static readonly List<EnemyStats> activeBosses = new List<EnemyStats>();
        public static IReadOnlyList<EnemyStats> ActiveBosses => activeBosses;
        public static event Action<EnemyStats> OnBossRegistered;
        public static event Action<EnemyStats> OnBossUnregistered;

        private bool isDead = false;
        private bool isRegisteredAsBoss = false;
        private DayNightController dayNightController;

        // Cache chỉ số gốc của Transform & di chuyển để không bị nhân dồn khi tái sử dụng từ Pool
        private bool hasCachedBaseMovement = false;
        private Vector3 baseLocalScale = Vector3.one;
        private float baseAgentSpeed = 3.5f;
        private float basePatrolSpeed = 2.5f;
        private float baseChaseSpeed = 5f;
        private NavMeshAgent cachedAgent;
        private NavMeshEnemyAI cachedNavAI;
        private Animator cachedAnimator;
        private EnemyDamageDealer cachedDamageDealer;
        private EnemyMeleeHit cachedMeleeHit;
        private GronkBossAI cachedGronkAI;
        private GronkSwordThrower cachedGronkSwordThrower;
        private GronkGroundSlash cachedGronkGroundSlash;
        private GolemBossAI cachedGolemAI;
        private GolemHandHitbox cachedGolemHandHitbox;
        private float baseSwordThrowDamage = 25f;
        private float baseGroundSlashDamage = 35f;
        private float baseGolemGroundDamage = 20f;
        private float baseGolemBoulderDamage = 40f;
        private float baseGolemHandDamage = 30f;

        public float MaxHealth => currentMaxHealth;
        public float CurrentHealth => currentHealth;
        public float CurrentDamage => currentDamage;
        public bool IsDead => isDead;
        public EnemyTypeConfigSO TypeConfig => typeConfig;
        public bool IsBloodMoonBuffed => isBloodMoonBuffed;
        public bool IsElite => isElite;
        public EnemyEliteModifier EliteModifier => eliteModifier;
        public bool IsBoss => typeConfig != null && typeConfig.IsBoss;
        public string DisplayName =>
            typeConfig != null && !string.IsNullOrWhiteSpace(typeConfig.EnemyTypeName)
                ? typeConfig.EnemyTypeName
                : gameObject.name.Replace("(Clone)", "").Trim();

        public event Action<float, float> OnHealthChanged; // (current, max)
        public event Action<float> OnDamageUpdated;         // (currentDamage)
        public event Action OnDeath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticBossRegistry()
        {
            activeBosses.Clear();
            OnBossRegistered = null;
            OnBossUnregistered = null;
        }

        private void Awake()
        {
            CacheBaseMovementAndScale();
            dayNightController = UnityEngine.Object.FindFirstObjectByType<DayNightController>();
            int startingDay = dayNightController != null ? dayNightController.CurrentDay : 1;
            bool isBloodMoon = dayNightController != null && dayNightController.IsBloodMoonDay;
            ApplyStatsForDay(startingDay, isInitialSetup: true, nightProgress: 0f, isBloodMoon: isBloodMoon, elite: false, modifier: EnemyEliteModifier.None);
        }

        private void CacheBaseMovementAndScale()
        {
            if (hasCachedBaseMovement) return;
            hasCachedBaseMovement = true;

            baseLocalScale = transform.localScale;
            cachedAgent = GetComponent<NavMeshAgent>();
            if (cachedAgent != null)
            {
                baseAgentSpeed = cachedAgent.speed;
            }

            cachedNavAI = GetComponent<NavMeshEnemyAI>();
            if (cachedNavAI != null)
            {
                basePatrolSpeed = cachedNavAI.patrolSpeed;
                baseChaseSpeed = cachedNavAI.chaseSpeed;
            }

            cachedDamageDealer = GetComponent<EnemyDamageDealer>();
            cachedMeleeHit = GetComponent<EnemyMeleeHit>();
            cachedGronkAI = GetComponent<GronkBossAI>();
            cachedGronkSwordThrower = GetComponent<GronkSwordThrower>();
            if (cachedGronkSwordThrower != null)
            {
                baseSwordThrowDamage = cachedGronkSwordThrower.damage;
            }

            cachedGronkGroundSlash = GetComponent<GronkGroundSlash>();
            if (cachedGronkGroundSlash != null)
            {
                baseGroundSlashDamage = cachedGronkGroundSlash.damage;
            }

            cachedGolemAI = GetComponent<GolemBossAI>();
            if (cachedGolemAI != null)
            {
                baseGolemGroundDamage = cachedGolemAI.groundAttackDamage;
                baseGolemBoulderDamage = cachedGolemAI.boulderDamage;
            }

            cachedGolemHandHitbox = GetComponentInChildren<GolemHandHitbox>(true);
            if (cachedGolemHandHitbox != null)
            {
                baseGolemHandDamage = cachedGolemHandHitbox.damage;
            }

            cachedAnimator = GetComponentInChildren<Animator>();
        }

        private void OnEnable()
        {
            if (dayNightController != null)
            {
                dayNightController.OnDayChanged += HandleDayChanged;
            }

            RegisterAsBossIfNeeded();
        }

        private void OnDisable()
        {
            if (dayNightController != null)
            {
                dayNightController.OnDayChanged -= HandleDayChanged;
            }

            UnregisterAsBoss();
        }

        private void OnDestroy()
        {
            UnregisterAsBoss();
        }

        private void RegisterAsBossIfNeeded()
        {
            if (IsBoss && !isDead && gameObject.activeInHierarchy && enabled)
            {
                if (!activeBosses.Contains(this))
                {
                    activeBosses.Add(this);
                }

                if (!isRegisteredAsBoss)
                {
                    isRegisteredAsBoss = true;
                    OnBossRegistered?.Invoke(this);
                }
            }
            else if (isRegisteredAsBoss)
            {
                UnregisterAsBoss();
            }
        }

        private void UnregisterAsBoss()
        {
            bool removed = activeBosses.Remove(this);
            if (isRegisteredAsBoss || removed)
            {
                isRegisteredAsBoss = false;
                OnBossUnregistered?.Invoke(this);
            }
        }

        /// <summary>
        /// Xử lý khi bước sang ngày mới: chỉ tăng tiến quái đang sống vào lúc bình minh/ban ngày,
        /// không nhảy cấp đột ngột lúc 00:00 nửa đêm khi người chơi đang giao chiến.
        /// </summary>
        private void HandleDayChanged(int newDay)
        {
            if (isDead) return;
            if (dayNightController != null && dayNightController.CurrentHour < 6f) return;

            bool isBloodMoon = DayNightController.CheckBloodMoonDay(newDay);
            ApplyStatsForDay(newDay, isInitialSetup: false, nightProgress: 0f, isBloodMoon: isBloodMoon, elite: isElite, modifier: eliteModifier);
        }

        /// <summary>
        /// Cập nhật máu và dame tương ứng với ngày hiện tại (tương thích ngược)
        /// </summary>
        public void ApplyStatsForDay(int day, bool isInitialSetup = false)
        {
            bool isBloodMoon = DayNightController.CheckBloodMoonDay(Mathf.Max(1, day));
            ApplyStatsForDay(day, isInitialSetup, 0f, isBloodMoon, false, EnemyEliteModifier.None);
        }

        /// <summary>
        /// Cập nhật máu, dame, tốc độ và kích thước theo Ngày, Tiến trình đêm, Blood Moon và Elite Modifier.
        /// </summary>
        public void ApplyStatsForDay(
            int day,
            bool isInitialSetup,
            float nightProgress,
            bool isBloodMoon,
            bool elite,
            EnemyEliteModifier modifier)
        {
            CacheBaseMovementAndScale();

            registeredDay = Mathf.Max(1, day);
            appliedNightProgress = Mathf.Clamp01(nightProgress);
            isBloodMoonBuffed = isBloodMoon;

            bool allowElite = typeConfig == null || (!typeConfig.IsBoss && typeConfig.CanBeElite);
            isElite = elite && allowElite;
            eliteModifier = isElite ? modifier : EnemyEliteModifier.None;

            float newMaxHealth;
            float newDamage;
            float speedMultiplier = 1f;
            float scaleMultiplier = 1f;

            if (typeConfig != null)
            {
                typeConfig.CalculateFinalStats(
                    registeredDay,
                    appliedNightProgress,
                    isBloodMoonBuffed,
                    isElite,
                    eliteModifier,
                    out newMaxHealth,
                    out newDamage,
                    out speedMultiplier,
                    out scaleMultiplier);
            }
            else
            {
                int effectiveDay = Mathf.Min(registeredDay, 20);
                int dayOffset = Mathf.Max(0, effectiveDay - 2);
                if (fallbackGrowthType == EnemyGrowthType.Linear)
                {
                    newMaxHealth = baseMaxHealth * (1f + (dayOffset * fallbackHealthGrowthRate));
                    newDamage = baseDamage * (1f + (dayOffset * fallbackDamageGrowthRate));
                }
                else
                {
                    newMaxHealth = baseMaxHealth * Mathf.Pow(1f + fallbackHealthGrowthRate, dayOffset);
                    newDamage = baseDamage * Mathf.Pow(1f + fallbackDamageGrowthRate, dayOffset);
                }

                if (isBloodMoonBuffed)
                {
                    newMaxHealth *= 1.25f;
                    newDamage *= 1.30f;
                }

                if (isElite)
                {
                    newMaxHealth *= 1.30f;
                    newDamage *= 1.20f;
                    scaleMultiplier = 1.15f;
                    if (eliteModifier == EnemyEliteModifier.Giant) { newMaxHealth *= 2.0f; scaleMultiplier *= 1.15f; }
                    else if (eliteModifier == EnemyEliteModifier.Berserker) { newDamage *= 1.50f; scaleMultiplier *= 1.08f; }
                    else if (eliteModifier == EnemyEliteModifier.Swift) { speedMultiplier *= 1.40f; scaleMultiplier *= 1.05f; }
                }

                newMaxHealth = Mathf.Max(1f, Mathf.Round(newMaxHealth));
                newDamage = Mathf.Max(1f, Mathf.Round(newDamage * 10f) / 10f);
            }

            if (isInitialSetup)
            {
                isDead = false;
                currentMaxHealth = newMaxHealth;
                currentHealth = currentMaxHealth;
                if (cachedMeleeHit != null) cachedMeleeHit.enabled = true;
                if (cachedNavAI != null && cachedNavAI.IsDead) cachedNavAI.ResetForRespawn();
            }
            else
            {
                float healthRatio = currentMaxHealth > 0 ? (currentHealth / currentMaxHealth) : 1f;
                currentMaxHealth = newMaxHealth;
                currentHealth = Mathf.Clamp(currentMaxHealth * healthRatio, 1f, currentMaxHealth);
            }

            currentDamage = newDamage;

            // Áp dụng kích thước và tốc độ từ giá trị gốc đã cache (không cộng dồn)
            transform.localScale = baseLocalScale * scaleMultiplier;
            if (cachedAgent != null)
            {
                cachedAgent.speed = baseAgentSpeed * speedMultiplier;
            }
            if (cachedNavAI != null)
            {
                cachedNavAI.patrolSpeed = basePatrolSpeed * speedMultiplier;
                cachedNavAI.chaseSpeed = baseChaseSpeed * speedMultiplier;
            }

            // Đồng bộ sát thương sang các hệ thống tấn công của Enemy & Boss (không cộng dồn)
            if (cachedDamageDealer == null) cachedDamageDealer = GetComponent<EnemyDamageDealer>();
            if (cachedDamageDealer != null)
            {
                cachedDamageDealer.SetBaseDamage(currentDamage);
            }

            float baseDmgRef = typeConfig != null && typeConfig.BaseDamage > 0f
                ? typeConfig.BaseDamage
                : Mathf.Max(1f, baseDamage);
            float damageScale = Mathf.Max(0.1f, currentDamage / baseDmgRef);

            if (cachedGronkSwordThrower != null)
            {
                cachedGronkSwordThrower.damage = Mathf.Round(baseSwordThrowDamage * damageScale * 10f) / 10f;
            }
            if (cachedGronkGroundSlash != null)
            {
                cachedGronkGroundSlash.damage = Mathf.Round(baseGroundSlashDamage * damageScale * 10f) / 10f;
            }
            if (cachedGolemAI != null)
            {
                cachedGolemAI.groundAttackDamage = Mathf.Round(baseGolemGroundDamage * damageScale * 10f) / 10f;
                cachedGolemAI.boulderDamage = Mathf.Round(baseGolemBoulderDamage * damageScale * 10f) / 10f;
            }
            if (cachedGolemHandHitbox != null)
            {
                cachedGolemHandHitbox.damage = Mathf.Round(baseGolemHandDamage * damageScale * 10f) / 10f;
            }

            OnHealthChanged?.Invoke(currentHealth, currentMaxHealth);
            OnDamageUpdated?.Invoke(currentDamage);
            RegisterAsBossIfNeeded();
        }

        /// <summary>
        /// Gán cấu hình loại quái động (tương thích ngược)
        /// </summary>
        public void SetTypeConfig(EnemyTypeConfigSO newConfig, int currentDay = 1)
        {
            typeConfig = newConfig;
            bool isBloodMoon = DayNightController.CheckBloodMoonDay(Mathf.Max(1, currentDay));
            ApplyStatsForDay(currentDay, isInitialSetup: true, nightProgress: 0f, isBloodMoon: isBloodMoon, elite: false, modifier: EnemyEliteModifier.None);
        }

        /// <summary>
        /// Gán cấu hình loại quái động kèm trạng thái Đêm / Blood Moon / Elite từ NightMonsterSpawner
        /// </summary>
        public void SetTypeConfig(
            EnemyTypeConfigSO newConfig,
            int currentDay,
            float nightProgress,
            bool isBloodMoon,
            bool elite,
            EnemyEliteModifier modifier)
        {
            typeConfig = newConfig;
            ApplyStatsForDay(currentDay, isInitialSetup: true, nightProgress: nightProgress, isBloodMoon: isBloodMoon, elite: elite, modifier: modifier);
        }

        /// <summary>
        /// Nhận sát thương khi bị tấn công
        /// </summary>
        public void TakeDamage(float damage)
        {
            if (isDead) return;

            float beforeHealth = currentHealth;
            currentHealth -= damage;
            if (currentHealth < 0f)
            {
                currentHealth = 0f;
            }

            float applied = Mathf.Max(0f, beforeHealth - currentHealth);

            if (logDamageDebug)
            {
                Debug.Log($"<color=#ffaa33>[DamageDebug][Enemy Nhận Dame]</color> {DisplayName} ({gameObject.name}) nhận {damage:0.##} dame (thực mất: {applied:0.##}) | HP còn: {currentHealth:0.##}/{currentMaxHealth:0.##}", this);
            }

            if (applied > 0f && gameObject.activeInHierarchy)
            {
                Nightfall.Stats.EnemyHitFlash.TriggerFor(this);
            }

            OnHealthChanged?.Invoke(currentHealth, currentMaxHealth);

            if (currentHealth <= 0f)
            {
                Die();
            }
        }

        private void Die()
        {
            if (isDead) return;
            isDead = true;

            if (cachedDamageDealer != null)
            {
                cachedDamageDealer.DisableWeaponHitbox();
                cachedDamageDealer.enabled = false;
            }
            if (cachedMeleeHit != null)
            {
                cachedMeleeHit.enabled = false;
            }
            if (cachedGronkAI != null)
            {
                cachedGronkAI.enabled = false;
            }
            if (cachedGronkSwordThrower != null)
            {
                cachedGronkSwordThrower.enabled = false;
            }
            if (cachedGronkGroundSlash != null)
            {
                cachedGronkGroundSlash.enabled = false;
            }
            if (cachedGolemHandHitbox != null)
            {
                cachedGolemHandHitbox.Close();
                cachedGolemHandHitbox.enabled = false;
            }
            if (cachedGolemAI != null)
            {
                cachedGolemAI.enabled = false;
            }

            // Immediately stop & clear lingering ParticleSystems, TrailRenderers, and world-space Canvases on death
            // so no white billboard quads or blank UI boxes appear when Boss/Enemy dies.
            foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps == null) continue;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var psr = ps.GetComponent<ParticleSystemRenderer>();
                if (psr != null) psr.enabled = false;
            }
            foreach (TrailRenderer tr in GetComponentsInChildren<TrailRenderer>(true))
            {
                if (tr == null) continue;
                tr.emitting = false;
                tr.Clear();
                tr.enabled = false;
            }
            foreach (Canvas cv in GetComponentsInChildren<Canvas>(true))
            {
                if (cv != null && cv.renderMode == RenderMode.WorldSpace)
                    cv.enabled = false;
            }

            if (cachedNavAI != null)
            {
                cachedNavAI.Die();
            }
            else
            {
                if (cachedAgent != null && cachedAgent.enabled)
                {
                    if (cachedAgent.isOnNavMesh)
                    {
                        cachedAgent.isStopped = true;
                        cachedAgent.velocity = Vector3.zero;
                    }
                    cachedAgent.enabled = false;
                }

                foreach (Collider col in GetComponentsInChildren<Collider>(true))
                {
                    if (col != null) col.enabled = false;
                }

                TriggerDeathAnimation();
            }

            UnregisterAsBoss();
            OnDeath?.Invoke();
            Debug.Log($"<color=gray>[EnemyStats] {gameObject.name} đã chết!</color>");
            float finalDestroyDelay = ResolveDestroyDelay();
            if (Application.isPlaying)
                Destroy(gameObject, finalDestroyDelay);
        }

        private void TriggerDeathAnimation()
        {
            if (cachedAnimator == null) return;

            AnimatorControllerParameter[] parameters = cachedAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].type == AnimatorControllerParameterType.Float && parameters[i].name == "Speed")
                {
                    cachedAnimator.SetFloat(parameters[i].nameHash, 0f);
                    break;
                }
            }

            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].type == AnimatorControllerParameterType.Trigger &&
                    (parameters[i].name == "Die" || parameters[i].name == "Death"))
                {
                    cachedAnimator.SetTrigger(parameters[i].nameHash);
                    return;
                }
            }

            string[] deathStates = { "Die", "Death", "LilDave_Death" };
            for (int layer = 0; layer < cachedAnimator.layerCount; layer++)
            {
                for (int s = 0; s < deathStates.Length; s++)
                {
                    int hash = Animator.StringToHash(deathStates[s]);
                    if (cachedAnimator.HasState(layer, hash))
                    {
                        cachedAnimator.CrossFadeInFixedTime(deathStates[s], 0.1f, layer);
                        break;
                    }
                }
            }
        }

        private float ResolveDestroyDelay()
        {
            float delay = Mathf.Max(0f, destroyDelay);
            if (cachedAnimator == null || cachedAnimator.runtimeAnimatorController == null)
            {
                return delay;
            }

            AnimationClip[] clips = cachedAnimator.runtimeAnimatorController.animationClips;
            float maxDeathClipLength = 0f;
            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip == null) continue;
                string clipName = clip.name;
                if (clipName.IndexOf("Die", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    clipName.IndexOf("Death", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (clip.length > maxDeathClipLength)
                    {
                        maxDeathClipLength = clip.length;
                    }
                }
            }

            return maxDeathClipLength > 0f ? Mathf.Max(delay, maxDeathClipLength + 0.25f) : delay;
        }
    }
}
