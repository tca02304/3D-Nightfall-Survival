using DucThanh;
using UnityEngine;

namespace Nightfall.Stats
{
    [DisallowMultipleComponent]
    public sealed class PlayerGameplayStatLink : MonoBehaviour
    {
        [SerializeField] private PlayerStatProvider provider;
        [SerializeField] private PlayerStats health;
        [SerializeField] private PlayerController movement;

        // Find existing components on the same player; never spawn a second stats system.
        private void Awake()
        {
            if (provider == null) provider = GetComponent<PlayerStatProvider>();
            if (health == null) health = GetComponent<PlayerStats>();
            if (movement == null) movement = GetComponent<PlayerController>();
        }

        private float regenAccumulator;

        // Begin forwarding computed stats and healing into the existing gameplay scripts.
        private void OnEnable()
        {
            if (provider == null) return;
            provider.StatsChanged += ApplyStats;
            provider.HealRequested += ApplyHealing;
            ApplyStats();
        }

        // Apply initial values after all components finish their Awake initialization.
        private void Start() => ApplyStats();

        // Ensure old scene or player listeners cannot retain references to a destroyed player.
        private void OnDisable()
        {
            if (provider == null) return;
            provider.StatsChanged -= ApplyStats;
            provider.HealRequested -= ApplyHealing;
        }

        // Feed live movement and HP context back to conditional powerups, without duplicating HP state.
        private void Update()
        {
            if (provider == null || health == null) return;
            float move = movement != null ? Mathf.Clamp01(new Vector2(movement.Velocity.x, movement.Velocity.z).magnitude / 8f) : 0f;
            bool falling = movement != null && !movement.IsGrounded && movement.Velocity.y < -0.1f;
            provider.SetCombatContext(health.CurrentHealth, health.MaxHealth, move, falling);
            if (health.IsDead) return;
            regenAccumulator += Time.deltaTime;
            if (regenAccumulator < 0.25f) return;
            float elapsed = regenAccumulator;
            regenAccumulator = 0f;
            float healing = provider.GetStat(StatType.HealthRegen) * elapsed;
            if (healing > 0f && health.CurrentHunger > 0f) health.ApplyHealing(healing);
            float stamina = provider.GetStat(StatType.StaminaRegen) * elapsed;
            if (stamina > 0f) health.ModifyStamina(stamina);
        }

        // Apply derived caps, movement multipliers and attack cooldown from the core provider.
        public void ApplyStats()
        {
            if (provider == null) return;
            if (health != null) health.ApplyDerivedCaps(provider.GetStat(StatType.MaxHealth),
                provider.GetStat(StatType.MaxHunger), provider.GetStat(StatType.MaxStamina));
            if (health != null) health.SetShieldCap(provider.GetStat(StatType.MaxShield));
            if (movement != null) movement.ApplyStatMultipliers(provider.GetStat(StatType.MoveSpeed),
                provider.GetStat(StatType.JumpPower));
        }

        // Forward lifesteal and timed healing to the existing PlayerStats component.
        private void ApplyHealing(float amount)
        {
            if (health != null) health.ApplyHealing(amount);
        }
    }
}
