using UnityEngine;

namespace DucThanh
{
    public enum EnemyGrowthType
    {
        Linear,      // Tăng đều tuyến tính từ Ngày bắt đầu scale (mặc định Ngày 3): Base * (1 + (Day - (StartDay - 1)) * Rate)
        Percentage   // Tăng theo cấp số nhân % từ Ngày bắt đầu scale (mặc định Ngày 3): Base * (1 + Rate)^(Day - (StartDay - 1))
    }

    public enum EnemyEliteModifier
    {
        None = 0,
        Giant = 1,      // +100% HP (GDD 12.1)
        Berserker = 2,  // +50% Damage (GDD 12.1)
        Swift = 3       // +40% Move Speed (GDD 12.1)
    }

    /// <summary>
    /// ScriptableObject định nghĩa cấu hình chỉ số cơ bản, tốc độ tăng trưởng theo ngày (GDD 12),
    /// giới hạn scaling (Maximum Scaling Cap), tăng tiến trong đêm (GDD 3.3, 13), Blood Moon (GDD 23) và Elite (GDD 12.1).
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyTypeConfig", menuName = "DucThanh/Enemy Type Config")]
    public class EnemyTypeConfigSO : ScriptableObject
    {
        [Header("General Info")]
        [Tooltip("Tên định danh loại quái")]
        [SerializeField] private string enemyTypeName = "Normal Monster";

        [Tooltip("Đánh dấu nếu đây là Boss / Mini Boss (không bị despawn khi bình minh và không biến thành Elite ngẫu nhiên)")]
        [SerializeField] private bool isBoss = false;

        [Tooltip("Cho phép quái này có cơ hội xuất hiện dạng Elite từ Đêm 2 trở đi")]
        [SerializeField] private bool canBeElite = true;

        [Header("Base Stats (Chỉ số gốc ngày 1)")]
        [Tooltip("Lượng máu tối đa gốc")]
        [SerializeField] private float baseMaxHealth = 100f;

        [Tooltip("Lượng sát thương cơ bản gốc")]
        [SerializeField] private float baseDamage = 15f;

        [Header("Growth Scaling (Cơ chế quái mạnh lên theo ngày - GDD 12)")]
        [Tooltip("Công thức tăng tiến chỉ số (Tuyến tính hoặc Tăng % lũy tiến)")]
        [SerializeField] private EnemyGrowthType growthType = EnemyGrowthType.Linear;

        [Tooltip("Tỉ lệ tăng máu mỗi ngày (GDD: 0.20 = +20% máu cơ bản mỗi ngày)")]
        [Range(0f, 2f)]
        [SerializeField] private float healthGrowthRatePerDay = 0.20f;

        [Tooltip("Tỉ lệ tăng sát thương mỗi ngày (GDD: 0.15 = +15% dame cơ bản mỗi ngày)")]
        [Range(0f, 2f)]
        [SerializeField] private float damageGrowthRatePerDay = 0.15f;

        [Tooltip("Ngày bắt đầu tăng sức mạnh (Mặc định 3 = Ngày 1 & 2 giữ nguyên Base Stats, từ Ngày 3 mới tăng)")]
        [SerializeField, Min(1)] private int scalingStartDay = 3;

        [Tooltip("Giới hạn số ngày tối đa tính scaling (GDD Maximum Scaling Cap). 0 = không giới hạn ngày.")]
        [SerializeField, Min(0)] private int maxScalingDayCap = 20;

        [Tooltip("Máu tối đa theo ngày (Maximum Scaling Cap). Đặt <= 0 nếu không giới hạn.")]
        [SerializeField] private float maxHealthCap = 500f;

        [Tooltip("Sát thương tối đa theo ngày (Maximum Scaling Cap). Đặt <= 0 nếu không giới hạn.")]
        [SerializeField] private float maxDamageCap = 60f;

        [Header("Blood Moon & Night Escalation (GDD 3.3, 13, 23)")]
        [Tooltip("Tỉ lệ máu cộng thêm khi đêm kéo dài gần tới bình minh (VD: 0.15 = +15% HP lúc cuối đêm)")]
        [SerializeField, Range(0f, 1f)] private float nightEscalationHealthBonus = 0.15f;

        [Tooltip("Tỉ lệ sát thương cộng thêm khi đêm kéo dài gần tới bình minh (VD: 0.10 = +10% DMG lúc cuối đêm)")]
        [SerializeField, Range(0f, 1f)] private float nightEscalationDamageBonus = 0.10f;

        [Tooltip("Hệ số nhân máu trong đêm Blood Moon (mỗi 5 ngày)")]
        [SerializeField, Min(1f)] private float bloodMoonHealthMultiplier = 1.25f;

        [Tooltip("Hệ số nhân sát thương trong đêm Blood Moon (mỗi 5 ngày)")]
        [SerializeField, Min(1f)] private float bloodMoonDamageMultiplier = 1.30f;

        public string EnemyTypeName => enemyTypeName;
        public bool IsBoss => isBoss;
        public bool CanBeElite => canBeElite;
        public float BaseMaxHealth => baseMaxHealth;
        public float BaseDamage => baseDamage;
        public EnemyGrowthType GrowthType => growthType;
        public float HealthGrowthRatePerDay => healthGrowthRatePerDay;
        public float DamageGrowthRatePerDay => damageGrowthRatePerDay;
        public int ScalingStartDay => scalingStartDay;
        public int MaxScalingDayCap => maxScalingDayCap;
        public float MaxHealthCap => maxHealthCap;
        public float MaxDamageCap => maxDamageCap;
        public float NightEscalationHealthBonus => nightEscalationHealthBonus;
        public float NightEscalationDamageBonus => nightEscalationDamageBonus;
        public float BloodMoonHealthMultiplier => bloodMoonHealthMultiplier;
        public float BloodMoonDamageMultiplier => bloodMoonDamageMultiplier;

        /// <summary>
        /// Tính toán lượng máu tối đa cho một ngày cụ thể (Ngày 1 & 2 giữ nguyên Base HP, từ Ngày 3 trở đi mới tăng).
        /// Công thức: Enemy HP = Base HP * (1 + (Day - (ScalingStartDay - 1)) * Rate)
        /// </summary>
        public float CalculateMaxHealthForDay(int day)
        {
            int effectiveDay = maxScalingDayCap > 0 ? Mathf.Min(Mathf.Max(1, day), maxScalingDayCap) : Mathf.Max(1, day);
            int startDay = Mathf.Max(1, scalingStartDay);
            int dayOffset = Mathf.Max(0, effectiveDay - (startDay - 1));
            float calculatedHealth = baseMaxHealth;

            switch (growthType)
            {
                case EnemyGrowthType.Linear:
                    calculatedHealth = baseMaxHealth * (1f + (dayOffset * healthGrowthRatePerDay));
                    break;
                case EnemyGrowthType.Percentage:
                    calculatedHealth = baseMaxHealth * Mathf.Pow(1f + healthGrowthRatePerDay, dayOffset);
                    break;
            }

            if (maxHealthCap > 0f)
            {
                calculatedHealth = Mathf.Min(calculatedHealth, maxHealthCap);
            }

            return Mathf.Max(1f, Mathf.Round(calculatedHealth));
        }

        /// <summary>
        /// Tính toán sát thương cố định cho một ngày cụ thể (Ngày 1 & 2 giữ nguyên Base Damage, từ Ngày 3 trở đi mới tăng).
        /// Công thức: Enemy Damage = Base Damage * (1 + (Day - (ScalingStartDay - 1)) * Rate)
        /// </summary>
        public float CalculateDamageForDay(int day)
        {
            int effectiveDay = maxScalingDayCap > 0 ? Mathf.Min(Mathf.Max(1, day), maxScalingDayCap) : Mathf.Max(1, day);
            int startDay = Mathf.Max(1, scalingStartDay);
            int dayOffset = Mathf.Max(0, effectiveDay - (startDay - 1));
            float calculatedDamage = baseDamage;

            switch (growthType)
            {
                case EnemyGrowthType.Linear:
                    calculatedDamage = baseDamage * (1f + (dayOffset * damageGrowthRatePerDay));
                    break;
                case EnemyGrowthType.Percentage:
                    calculatedDamage = baseDamage * Mathf.Pow(1f + damageGrowthRatePerDay, dayOffset);
                    break;
            }

            if (maxDamageCap > 0f)
            {
                calculatedDamage = Mathf.Min(calculatedDamage, maxDamageCap);
            }

            return Mathf.Max(1f, Mathf.Round(calculatedDamage * 10f) / 10f);
        }

        /// <summary>
        /// Tính toán chỉ số hoàn chỉnh sau khi áp dụng Ngày + Tiến trình đêm + Blood Moon + Elite Modifier.
        /// </summary>
        public void CalculateFinalStats(
            int day,
            float nightProgress,
            bool isBloodMoon,
            bool isElite,
            EnemyEliteModifier eliteModifier,
            out float finalHealth,
            out float finalDamage,
            out float speedMultiplier,
            out float scaleMultiplier)
        {
            float hp = CalculateMaxHealthForDay(day);
            float dmg = CalculateDamageForDay(day);
            speedMultiplier = 1f;
            scaleMultiplier = 1f;

            if (day >= Mathf.Max(1, scalingStartDay))
            {
                float clampedProgress = Mathf.Clamp01(nightProgress);
                hp *= 1f + (clampedProgress * nightEscalationHealthBonus);
                dmg *= 1f + (clampedProgress * nightEscalationDamageBonus);
            }

            if (isBloodMoon)
            {
                hp *= Mathf.Max(1f, bloodMoonHealthMultiplier);
                dmg *= Mathf.Max(1f, bloodMoonDamageMultiplier);
            }

            if (isElite && canBeElite && !isBoss)
            {
                hp *= 1.30f;
                dmg *= 1.20f;
                scaleMultiplier = 1.15f;

                switch (eliteModifier)
                {
                    case EnemyEliteModifier.Giant:
                        hp *= 2.0f;
                        scaleMultiplier *= 1.15f;
                        break;
                    case EnemyEliteModifier.Berserker:
                        dmg *= 1.50f;
                        scaleMultiplier *= 1.08f;
                        break;
                    case EnemyEliteModifier.Swift:
                        speedMultiplier *= 1.40f;
                        scaleMultiplier *= 1.05f;
                        break;
                }
            }

            // Trần an toàn cho cả trường hợp Day 20 + Blood Moon + Giant/Berserker
            if (maxHealthCap > 0f)
            {
                hp = Mathf.Min(hp, maxHealthCap * 2.5f);
            }
            if (maxDamageCap > 0f)
            {
                dmg = Mathf.Min(dmg, maxDamageCap * 1.75f);
            }

            finalHealth = Mathf.Max(1f, Mathf.Round(hp));
            finalDamage = Mathf.Max(1f, Mathf.Round(dmg * 10f) / 10f);
        }
    }
}
