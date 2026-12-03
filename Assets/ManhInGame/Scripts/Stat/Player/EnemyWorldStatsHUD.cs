using DucThanh;
using TMPro;
using UnityEngine;

namespace Nightfall.Stats
{
    public sealed class EnemyWorldStatsHUD : MonoBehaviour
    {
        [SerializeField] private EnemyStats enemy;
        [SerializeField] private TMP_Text label;
        [SerializeField] private bool showDamage = true;

        // Read the actual EnemyStats HP owner even on a nested World Space Canvas.
        private void Awake()
        {
            if (enemy == null) enemy = GetComponentInParent<EnemyStats>();
            if (label == null) label = GetComponent<TMP_Text>();
        }

        // Subscribe to the existing EnemyStats component, including bosses that use the same component.
        private void OnEnable()
        {
            if (enemy == null) enemy = GetComponentInParent<EnemyStats>();
            if (enemy == null) return;
            enemy.OnHealthChanged += OnHealthChanged;
            enemy.OnDamageUpdated += OnDamageChanged;
            Refresh();
        }

        // Prevent stale callbacks for pooled enemies and dynamically destroyed health bars.
        private void OnDisable()
        {
            if (enemy == null) return;
            enemy.OnHealthChanged -= OnHealthChanged;
            enemy.OnDamageUpdated -= OnDamageChanged;
        }

        // Update the number whenever the underlying health changes.
        private void OnHealthChanged(float _, float __) => Refresh();

        // Update the number whenever enemy day growth changes the attack damage.
        private void OnDamageChanged(float _) => Refresh();

        // Show real enemy HP and optional damage, not a second stat record.
        public void Refresh()
        {
            if (enemy == null || label == null) return;
            label.text = $"{enemy.name}  HP {enemy.CurrentHealth:0}/{enemy.MaxHealth:0}" +
                         (showDamage ? $"  ATK {enemy.CurrentDamage:0.#}" : string.Empty);
        }
    }
}
