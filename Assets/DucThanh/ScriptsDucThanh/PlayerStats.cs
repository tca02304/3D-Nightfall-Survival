using UnityEngine;
using Nightfall.Stats;

namespace DucThanh
{
    public class PlayerStats : MonoBehaviour
    {
        [Header("Health & Shield Settings")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float currentHealth;
        [SerializeField] private float maxShield = 0f;
        [SerializeField] private float currentShield = 0f;
        [SerializeField] private float defense = 0f;

        [Header("Muck Power-ups")]
        [SerializeField] private int redPillCount = 0;
        [SerializeField] private float healthPerRedPill = 10f;
        [SerializeField] private int bluePillCount = 0;
        [SerializeField] private float shieldPerBluePill = 10f;
        [SerializeField] private int broccoliCount = 0;
        [SerializeField] private int spoooBeansCount = 0;
        [SerializeField] private int peanutButterCount = 0;
        [SerializeField] private float staminaBonusPerPeanutButter = 0.15f; // +15% sức bền gốc mỗi cái

        [Header("Hunger Settings")]
        [Tooltip("Tổng điểm đói tối đa")]
        [SerializeField] private float maxHunger = 100f;
        [SerializeField] private float currentHunger;

        [Tooltip("Hệ số giảm đói cơ bản khi đứng yên/đi bộ (Muck: 0.075)")]
        [SerializeField] private float baseHungerDrainRate = 0.075f;

        [Tooltip("Hệ số giảm đói khi chạy nước rút (Muck: 0.375 = gấp 5 lần)")]
        [SerializeField] private float sprintHungerDrainRate = 0.375f;

        [Tooltip("Bật nếu muốn trừ máu khi đói về 0 (Muck gốc: tắt, chỉ chặn hồi thể lực)")]
        [SerializeField] private bool takeDamageWhenStarving = false;

        [Tooltip("Số máu bị trừ / giây khi điểm đói cạn kiệt (về 0)")]
        [SerializeField] private float starvingDamageRate = 2f;

        [Header("Stamina Settings")]
        [SerializeField] private float baseMaxStamina = 100f;
        [SerializeField] private float maxStamina = 100f;
        [SerializeField] private float currentStamina;
        [SerializeField] private float sprintDrainRate = 12f;              // 12 điểm/giây (~8.3s ở n=0)
        [SerializeField] private float staminaRegenPercentPerSec = 0.15f;  // Hồi 15% maxStamina/giây
        [SerializeField] private float regenDelay = 1.0f;

        private float staminaCooldownTimer = 0f;

        [Header("Debug")]
        [SerializeField] private bool logDamageDebug = true;

        private PlayerController playerController;
        private PlayerStatProvider derivedStats;
        private bool isDead = false;

        // Getters
        public float MaxHealth => maxHealth;
        public float CurrentHealth => currentHealth;
        public float HealthPercent => Mathf.Clamp01(currentHealth / Mathf.Max(1f, maxHealth));

        public float MaxShield => maxShield;
        public float CurrentShield => currentShield;
        public float ShieldPercent => maxShield > 0f ? Mathf.Clamp01(currentShield / maxShield) : 0f;
        public float TotalHealth => currentHealth + currentShield;
        public float Defense => defense;

        public float MaxHunger => maxHunger;
        public float CurrentHunger => currentHunger;
        public float HungerPercent => Mathf.Clamp01(currentHunger / Mathf.Max(1f, maxHunger));

        public float MaxStamina => maxStamina;
        public float CurrentStamina => currentStamina;
        public float StaminaPercent => Mathf.Clamp01(currentStamina / Mathf.Max(1f, maxStamina));

        public int RedPillCount => redPillCount;
        public int BluePillCount => bluePillCount;
        public int BroccoliCount => broccoliCount;
        public int SpoooBeansCount => spoooBeansCount;
        public int PeanutButterCount => peanutButterCount;

        public bool CanSprint => !isDead && currentStamina > 0.1f;
        public bool IsDead => isDead;

        // Events
        public event System.Action OnPlayerDied;
        public event System.Action OnStatsChanged;

        private void Awake()
        {
            playerController = GetComponent<PlayerController>();
            derivedStats = GetComponent<PlayerStatProvider>();

            maxStamina = baseMaxStamina * (1f + peanutButterCount * staminaBonusPerPeanutButter);

            currentHealth = maxHealth;
            currentShield = maxShield;
            currentHunger = maxHunger;
            currentStamina = maxStamina;
            isDead = false;
        }

        private void Start()
        {
            if (playerController == null)
                playerController = GetComponentInParent<PlayerController>();

            if (playerController == null)
                Debug.LogError("<color=red>[PlayerStats] KHÔNG TÌM THẤY PlayerController trên GameObject này!</color>");
            else if (GetComponent<PlayerAttackAnimationSync>() == null)
                gameObject.AddComponent<PlayerAttackAnimationSync>();

            OnStatsChanged?.Invoke();
        }

        private void Update()
        {
            if (isDead) return;

            HandleHealthRegenLogic();
            HandleHungerLogic();
            HandleStaminaLogic();
        }

        /// <summary>
        /// Hồi máu theo thời gian từ Bông cải xanh: n / 4 máu mỗi giây
        /// </summary>
        private void HandleHealthRegenLogic()
        {
            if (broccoliCount <= 0 || currentHealth >= maxHealth) return;

            float regenPerSecond = broccoliCount / 4f;
            currentHealth = Mathf.Clamp(currentHealth + regenPerSecond * Time.deltaTime, 0f, maxHealth);
            OnStatsChanged?.Invoke();
        }

        /// <summary>
        /// Công thức giảm đói Muck: rate * dt * (1 + e^(-0.2 * n))
        /// rate = 0.075 (đi bộ/đứng yên), 0.375 (chạy nước rút)
        /// </summary>
        private void HandleHungerLogic()
        {
            if (currentHunger > 0f)
            {
                bool isSprinting = playerController != null && playerController.IsMoving && playerController.IsSprinting;
                float rate = isSprinting ? sprintHungerDrainRate : baseHungerDrainRate;

                float spoooFactor = 1f + Mathf.Exp(-0.2f * Mathf.Max(0, spoooBeansCount));
                float extraMultiplier = derivedStats != null ? derivedStats.GetStat(StatType.HungerDrainMultiplier) : 1f;

                float hungerLoss = rate * spoooFactor * extraMultiplier * Time.deltaTime;
                currentHunger = Mathf.Clamp(currentHunger - hungerLoss, 0f, maxHunger);
                OnStatsChanged?.Invoke();
            }
            else if (takeDamageWhenStarving && currentHealth > 0f)
            {
                ModifyHealth(-starvingDamageRate * Time.deltaTime);
            }
        }

        /// <summary>
        /// Tiêu hao 12 thể lực/giây khi Sprint; tự hồi 15% maxStamina/giây khi thanh Đói > 0
        /// </summary>
        private void HandleStaminaLogic()
        {
            if (playerController == null) return;

            if (playerController.IsMoving && playerController.IsSprinting)
            {
                float costMultiplier = derivedStats != null ? derivedStats.GetStat(StatType.StaminaCostMultiplier) : 1f;
                currentStamina = Mathf.Clamp(currentStamina - sprintDrainRate * costMultiplier * Time.deltaTime, 0f, maxStamina);
                staminaCooldownTimer = regenDelay;
                OnStatsChanged?.Invoke();
            }
            else
            {
                if (staminaCooldownTimer > 0f)
                {
                    staminaCooldownTimer -= Time.deltaTime;
                }
                else if (currentStamina < maxStamina && currentHunger > 0f)
                {
                    float regenAmount = maxStamina * staminaRegenPercentPerSec * Time.deltaTime;
                    currentStamina = Mathf.Clamp(currentStamina + regenAmount, 0f, maxStamina);
                    OnStatsChanged?.Invoke();
                }
            }
        }

        /// <summary>
        /// Nhận sát thương (có tính Phòng thủ và trừ Giáp trước Máu)
        /// </summary>
        public void TakeDamage(float rawDamage, bool ignoreDefense = false)
        {
            if (isDead || rawDamage <= 0f) return;

            float finalDamage = ignoreDefense
                ? rawDamage
                : rawDamage * (100f / (100f + Mathf.Max(0f, defense)));

            float shieldAbsorbed = 0f;
            if (currentShield > 0f)
            {
                shieldAbsorbed = Mathf.Min(currentShield, finalDamage);
                currentShield -= shieldAbsorbed;
                finalDamage -= shieldAbsorbed;
            }

            if (finalDamage > 0f)
            {
                currentHealth = Mathf.Clamp(currentHealth - finalDamage, 0f, maxHealth);
            }

            if (logDamageDebug)
            {
                Debug.Log($"<color=#ff5555>[DamageDebug][Player Nhận Dame]</color> Raw={rawDamage:0.##} | Trừ Giáp={shieldAbsorbed:0.##} | Trừ Máu={finalDamage:0.##} | HP còn: {currentHealth:0.##}/{maxHealth:0.##} (Shield: {currentShield:0.##}/{maxShield:0.##})", this);
            }

            OnStatsChanged?.Invoke();

            if (currentHealth <= 0f)
            {
                Die();
            }
        }

        // =========================================================
        // POWER-UP API
        // =========================================================

        public void AddRedPill(int amount = 1)
        {
            if (amount <= 0) return;
            redPillCount += amount;
            float bonus = amount * healthPerRedPill;
            maxHealth += bonus;
            if (!isDead) currentHealth = Mathf.Clamp(currentHealth + bonus, 0f, maxHealth);
            OnStatsChanged?.Invoke();
        }

        public void AddBluePill(int amount = 1)
        {
            if (amount <= 0) return;
            bluePillCount += amount;
            float bonus = amount * shieldPerBluePill;
            maxShield += bonus;
            if (!isDead) currentShield = Mathf.Clamp(currentShield + bonus, 0f, maxShield);
            OnStatsChanged?.Invoke();
        }

        public void AddBroccoli(int amount = 1)
        {
            if (amount <= 0) return;
            broccoliCount += amount;
            OnStatsChanged?.Invoke();
        }

        public void AddSpoooBeans(int amount = 1)
        {
            if (amount <= 0) return;
            spoooBeansCount += amount;
            OnStatsChanged?.Invoke();
        }

        public void AddPeanutButter(int amount = 1)
        {
            if (amount <= 0) return;

            float ratio = maxStamina > 0f ? Mathf.Clamp01(currentStamina / maxStamina) : 1f;
            peanutButterCount += amount;
            maxStamina = baseMaxStamina * (1f + peanutButterCount * staminaBonusPerPeanutButter);
            currentStamina = maxStamina * ratio;
            OnStatsChanged?.Invoke();
        }

        public void AddDefense(float amount)
        {
            defense = Mathf.Max(0f, defense + amount);
            OnStatsChanged?.Invoke();
        }

        public void RestoreShield(float amount)
        {
            if (isDead || amount <= 0f || maxShield <= 0f) return;
            currentShield = Mathf.Clamp(currentShield + amount, 0f, maxShield);
            OnStatsChanged?.Invoke();
        }

        // =========================================================
        // EXISTING API (Tương thích PlayerController & StatLink)
        // =========================================================

        public void ModifyHealth(float amount)
        {
            if (isDead && amount <= 0f) return;

            if (amount < 0f)
            {
                TakeDamage(-amount, ignoreDefense: true);
                return;
            }

            currentHealth = Mathf.Clamp(currentHealth + amount, 0f, maxHealth);
            OnStatsChanged?.Invoke();

            if (isDead && currentHealth > 0f)
            {
                Revive();
            }
        }

        public void ApplyHealing(float amount)
        {
            if (isDead || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f) return;
            ModifyHealth(amount);
        }

        public void ApplyDerivedCaps(float healthCap, float hungerCap, float staminaCap)
        {
            if (float.IsNaN(healthCap) || float.IsInfinity(healthCap) ||
                float.IsNaN(hungerCap) || float.IsInfinity(hungerCap) ||
                float.IsNaN(staminaCap) || float.IsInfinity(staminaCap)) return;

            baseMaxStamina = Mathf.Max(1f, staminaCap);

            float finalHealthCap = Mathf.Max(1f, healthCap + redPillCount * healthPerRedPill);
            float finalHungerCap = Mathf.Max(1f, hungerCap);
            float finalStaminaCap = Mathf.Max(1f, baseMaxStamina * (1f + peanutButterCount * staminaBonusPerPeanutButter));

            if (Mathf.Approximately(maxHealth, finalHealthCap) &&
                Mathf.Approximately(maxHunger, finalHungerCap) &&
                Mathf.Approximately(maxStamina, finalStaminaCap)) return;

            float healthRatio = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 1f;
            float hungerRatio = maxHunger > 0f ? Mathf.Clamp01(currentHunger / maxHunger) : 1f;
            float staminaRatio = maxStamina > 0f ? Mathf.Clamp01(currentStamina / maxStamina) : 1f;

            maxHealth = finalHealthCap;
            maxHunger = finalHungerCap;
            maxStamina = finalStaminaCap;

            currentHealth = isDead ? 0f : maxHealth * healthRatio;
            currentHunger = maxHunger * hungerRatio;
            currentStamina = maxStamina * staminaRatio;
            OnStatsChanged?.Invoke();
        }

        public void ModifyHealths(float amount) => ModifyHealth(amount);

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
            currentHealth = 0f;
            currentShield = 0f;
            Debug.Log("<color=red><b>[Player] Player đã chết!</b></color>");
            OnStatsChanged?.Invoke();
            OnPlayerDied?.Invoke();
        }

        public void Revive(float healthPercent = 1f)
        {
            isDead = false;
            currentHealth = Mathf.Clamp(maxHealth * healthPercent, 1f, maxHealth);
            currentShield = maxShield;
            OnStatsChanged?.Invoke();
        }
    }
}