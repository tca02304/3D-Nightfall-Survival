using UnityEngine;
using Nightfall.Stats;

namespace DucThanh
{
    public class PlayerStats : MonoBehaviour
    {
        [Header("Health Settings")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float currentHealth;

        [Header("Hunger Settings")]
        [Tooltip("Tổng điểm đói tối đa")]
        [SerializeField] private float maxHunger = 100f;
        [SerializeField] private float currentHunger;

        [Tooltip("Thời gian để giảm 1 điểm đói (mặc định 10s)")]
        [SerializeField] private float hungerInterval = 10f;

        [Tooltip("Khi đói về 0 thì có trừ máu dần theo thời gian không")]
        [SerializeField] private bool takeDamageWhenStarving = true;

        [Tooltip("Số máu bị trừ / giây khi điểm đói cạn kiệt (về 0)")]
        [SerializeField] private float starvingDamageRate = 2f;

        [Header("Stamina Settings")]
        [SerializeField] private float maxStamina = 100f;
        [SerializeField] private float currentStamina;
        [SerializeField] private float walkDrainRate = 1.5f;
        [SerializeField] private float sprintDrainRate = 15f;
        [SerializeField] private float staminaRegenRate = 10f;
        [SerializeField] private float regenDelay = 1.0f;

        private float hungerTimer = 0f;
        private float staminaCooldownTimer = 0f;

        private PlayerController playerController;
        private PlayerStatProvider derivedStats;
        private bool isDead = false;
        [Header("Powerup Shield")]
        [SerializeField] private float shieldRegenRate = 9f;
        [SerializeField] private float shieldRegenDelay = 3f;
        private float currentShield, maxShield, lastCombatHit = -999f;
        public float CurrentShield => currentShield;
        public float MaxShield => maxShield;

        public void SetShieldCap(float cap)
        {
            cap = Mathf.Max(0f, cap);
            if (Mathf.Approximately(maxShield, cap)) return;
            currentShield = Mathf.Min(currentShield, cap);
            maxShield = cap;
            OnStatsChanged?.Invoke();
        }

        // The caller has already applied armor. Starvation still bypasses shield.
        public float ApplyCombatDamage(float damage)
        {
            if (isDead || !(damage > 0f) || float.IsInfinity(damage)) return 0f;
            lastCombatHit = Time.time;
            float absorbed = Mathf.Min(currentShield, damage);
            currentShield -= absorbed;
            float before = currentHealth;
            ModifyHealth(-(damage - absorbed));
            return before - currentHealth;
        }

        // Getters
        public float MaxHealth => maxHealth;
        public float CurrentHealth => currentHealth;
        public float HealthPercent => Mathf.Clamp01(currentHealth / maxHealth);

        public float MaxHunger => maxHunger;
        public float CurrentHunger => currentHunger;
        public float HungerPercent => Mathf.Clamp01(currentHunger / maxHunger);

        public float MaxStamina => maxStamina;
        public float CurrentStamina => currentStamina;
        public float StaminaPercent => Mathf.Clamp01(currentStamina / maxStamina);

        public bool CanSprint => !isDead && currentStamina > 0.1f;
        public bool IsDead => isDead;

        // Events
        public event System.Action OnPlayerDied;
        public event System.Action OnStatsChanged;

        private void Awake()
        {
            playerController = GetComponent<PlayerController>();
            derivedStats = GetComponent<PlayerStatProvider>();

            currentHealth = maxHealth;
            currentHunger = maxHunger;
            currentStamina = maxStamina;
            isDead = false;
        }

        private void Start()
        {
            if (playerController == null)
            {
                playerController = GetComponentInParent<PlayerController>();
            }

            if (playerController == null)
            {
                Debug.LogError("<color=red>[PlayerStats] KHÔNG TÌM THẤY PlayerController trên GameObject này!</color>");
            }

            OnStatsChanged?.Invoke();
        }

        private void Update()
        {
            if (isDead) return;

            HandleHungerLogic();
            HandleStaminaLogic();
            if (Time.time - lastCombatHit >= shieldRegenDelay && currentShield < maxShield)
            {
                currentShield = Mathf.Min(maxShield, currentShield + shieldRegenRate * Time.deltaTime);
                OnStatsChanged?.Invoke();
            }
        }

        /// <summary>
        /// Logic tự động giảm điểm đói và mất máu khi chết đói
        /// </summary>
        private void HandleHungerLogic()
        {
            // 1. Trừ điểm đói theo khoảng thời gian hungerInterval
            if (currentHunger > 0f)
            {
                hungerTimer += Time.deltaTime * (derivedStats != null ?
                    derivedStats.GetStat(StatType.HungerDrainMultiplier) : 1f);
                if (hungerTimer >= hungerInterval)
                {
                    hungerTimer = 0f;
                    currentHunger = Mathf.Clamp(currentHunger - 1f, 0f, maxHunger);
                    OnStatsChanged?.Invoke();
                }
            }
            // 2. Khi đói về 0, nếu bật takeDamageWhenStarving sẽ bị trừ máu từ từ theo thời gian
            else if (takeDamageWhenStarving && currentHealth > 0f)
            {
                ModifyHealth(-starvingDamageRate * Time.deltaTime);
            }
        }

        /// <summary>
        /// Logic tiêu hao và tự hồi thể lực (Stamina)
        /// </summary>
        private void HandleStaminaLogic()
        {
            if (playerController == null) return;

            // Kiểm tra PlayerController đang di chuyển VÀ đang bấm Sprint
            if (playerController.IsMoving && playerController.IsSprinting)
            {
                float costMultiplier = derivedStats != null ? derivedStats.GetStat(StatType.StaminaCostMultiplier) : 1f;
                currentStamina = Mathf.Clamp(currentStamina - sprintDrainRate * costMultiplier * Time.deltaTime, 0f, maxStamina);
                staminaCooldownTimer = regenDelay;
                OnStatsChanged?.Invoke();
            }
            else
            {
                // Tự hồi thể lực khi nhả phím chạy / đứng yên
                if (staminaCooldownTimer > 0)
                {
                    staminaCooldownTimer -= Time.deltaTime;
                }
                else if (currentStamina < maxStamina)
                {
                    currentStamina = Mathf.Clamp(currentStamina + staminaRegenRate * Time.deltaTime, 0f, maxStamina);
                    OnStatsChanged?.Invoke();
                }
            }
        }

        public void ModifyHealth(float amount)
        {
            if (isDead && amount <= 0f) return;

            currentHealth = Mathf.Clamp(currentHealth + amount, 0f, maxHealth);
            OnStatsChanged?.Invoke();

            if (!isDead && currentHealth <= 0f)
            {
                Die();
            }
            else if (isDead && currentHealth > 0f)
            {
                Revive();
            }
        }

        // Heal the existing health pool without creating a second source of player HP.
        public void ApplyHealing(float amount)
        {
            if (isDead || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f) return;
            ModifyHealth(amount);
        }

        // Apply derived stat caps while keeping existing health, hunger, and stamina within their new limits.
        public void ApplyDerivedCaps(float healthCap, float hungerCap, float staminaCap)
        {
            if (float.IsNaN(healthCap) || float.IsInfinity(healthCap) ||
                float.IsNaN(hungerCap) || float.IsInfinity(hungerCap) ||
                float.IsNaN(staminaCap) || float.IsInfinity(staminaCap)) return;

            healthCap = Mathf.Max(1f, healthCap);
            hungerCap = Mathf.Max(1f, hungerCap);
            staminaCap = Mathf.Max(1f, staminaCap);

            if (Mathf.Approximately(maxHealth, healthCap) &&
                Mathf.Approximately(maxHunger, hungerCap) &&
                Mathf.Approximately(maxStamina, staminaCap)) return;

            float healthRatio = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 1f;
            float hungerRatio = maxHunger > 0f ? Mathf.Clamp01(currentHunger / maxHunger) : 1f;
            float staminaRatio = maxStamina > 0f ? Mathf.Clamp01(currentStamina / maxStamina) : 1f;

            maxHealth = healthCap;
            maxHunger = hungerCap;
            maxStamina = staminaCap;

            currentHealth = isDead ? 0f : maxHealth * healthRatio;
            currentHunger = maxHunger * hungerRatio;
            currentStamina = maxStamina * staminaRatio;
            OnStatsChanged?.Invoke();
        }

        public void ModifyHealths(float amount)
        {
            ModifyHealth(amount);
        }

        public void ModifyHunger(float amount)
        {
            if (isDead) return;
            currentHunger = Mathf.Clamp(currentHunger + amount, 0f, maxHunger);
            OnStatsChanged?.Invoke();
        }

        public void ModifyStamina(float amount)
        {
            if (isDead) return;
            currentStamina = Mathf.Clamp(currentStamina + amount, 0f, maxStamina);
            OnStatsChanged?.Invoke();
        }

        public bool ConsumeStamina(float amount)
        {
            if (isDead) return false;
            amount *= derivedStats != null ? derivedStats.GetStat(StatType.StaminaCostMultiplier) : 1f;
            if (amount <= 0f) return true;
            if (currentStamina < amount) return false;

            currentStamina = Mathf.Clamp(currentStamina - amount, 0f, maxStamina);
            staminaCooldownTimer = regenDelay;
            OnStatsChanged?.Invoke();
            return true;
        }

        private void Die()
        {
            isDead = true;
            currentShield = 0f;
            currentHealth = 0f;
            Debug.Log("<color=red><b>[Player] Player đã chết!</b></color>");
            OnStatsChanged?.Invoke();
            OnPlayerDied?.Invoke();
        }

        public void Revive(float healthPercent = 1f)
        {
            isDead = false;
            currentHealth = Mathf.Clamp(maxHealth * healthPercent, 1f, maxHealth);
            OnStatsChanged?.Invoke();
        }
    }
}