using System;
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

        private bool isDead = false;
        private DayNightController dayNightController;

        // Cache chỉ số gốc của Transform & di chuyển để không bị nhân dồn khi tái sử dụng từ Pool
        private bool hasCachedBaseMovement = false;
        private Vector3 baseLocalScale = Vector3.one;
        private float baseAgentSpeed = 3.5f;
        private float basePatrolSpeed = 2.5f;
        private float baseChaseSpeed = 5f;
        private NavMeshAgent cachedAgent;
        private NavMeshEnemyAI cachedNavAI;

        public float MaxHealth => currentMaxHealth;
        public float CurrentHealth => currentHealth;
        public float CurrentDamage => currentDamage;
        public bool IsDead => isDead;
        public EnemyTypeConfigSO TypeConfig => typeConfig;
        public bool IsBloodMoonBuffed => isBloodMoonBuffed;
        public bool IsElite => isElite;
        public EnemyEliteModifier EliteModifier => eliteModifier;
        public bool IsBoss => typeConfig != null && typeConfig.IsBoss;

        public event Action<float, float> OnHealthChanged; // (current, max)
        public event Action<float> OnDamageUpdated;         // (currentDamage)
        public event Action OnDeath;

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
        }

        private void OnEnable()
        {
            if (dayNightController != null)
            {
                dayNightController.OnDayChanged += HandleDayChanged;
            }
        }

        private void OnDisable()
        {
            if (dayNightController != null)
            {
                dayNightController.OnDayChanged -= HandleDayChanged;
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

            // Đồng bộ sang EnemyDamageDealer nếu có gắn cùng GameObject
            EnemyDamageDealer damageDealer = GetComponent<EnemyDamageDealer>();
            if (damageDealer != null)
            {
                damageDealer.SetBaseDamage(currentDamage);
            }

            OnHealthChanged?.Invoke(currentHealth, currentMaxHealth);
            OnDamageUpdated?.Invoke(currentDamage);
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

            currentHealth -= damage;
            if (currentHealth < 0f)
            {
                currentHealth = 0f;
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

            OnDeath?.Invoke();
            Debug.Log($"<color=gray>[EnemyStats] {gameObject.name} đã chết!</color>");
            Destroy(gameObject, destroyDelay);
        }
    }
}
