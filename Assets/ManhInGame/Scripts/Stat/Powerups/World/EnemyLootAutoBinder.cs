using System;
using System.Text;
using DucThanh;
using UnityEngine;

namespace Nightfall.Stats
{
    [DisallowMultipleComponent]
    public sealed class EnemyLootAutoBinder : MonoBehaviour
    {
        [SerializeField] private EnemyLootTableSO[] lootTables = Array.Empty<EnemyLootTableSO>();
        [SerializeField, Min(0.1f)] private float scanInterval = 0.5f;
        [SerializeField] private string[] eliteCodes = { "gronk", "guardian", "chief", "big_chunk" };
        private float nextScan;

        // Reconcile newly spawned EnemyStats instances with ManhInGame's reward tables.
        private void Update()
        {
            if (Time.time < nextScan) return;
            nextScan = Time.time + scanInterval;
            foreach (var enemy in FindObjectsByType<EnemyStats>(FindObjectsSortMode.None))
            {
                EnsureBound(enemy);
            }
        }

        // Called before damage as well as by the periodic scan; no missed instant kills.
        public static EnemyDeathReward EnsureFor(EnemyStats enemy)
        {
            if (enemy == null) return null;
            var existing = enemy.GetComponent<EnemyDeathReward>() ?? enemy.GetComponentInChildren<EnemyDeathReward>();
            if (existing != null) return existing;
            var binder = FindFirstObjectByType<EnemyLootAutoBinder>();
            return binder != null ? binder.EnsureBound(enemy) : null;
        }

        private EnemyDeathReward EnsureBound(EnemyStats enemy)
        {
            if (enemy == null || enemy.IsDead) return null;
            var existing = enemy.GetComponent<EnemyDeathReward>() ?? enemy.GetComponentInChildren<EnemyDeathReward>();
            if (existing != null) return existing;
            string typeName = enemy.TypeConfig != null ? enemy.TypeConfig.EnemyTypeName : enemy.name;
            var table = Match(typeName) ?? Match(enemy.name);
            if (table == null) return null;
            var reward = enemy.gameObject.AddComponent<EnemyDeathReward>();
            reward.Configure(table, IsElite(table.EnemyCode));
            return reward;
        }

        // Match the longest configured enemy code before shorter aliases such as dave vs fire_dave.
        private EnemyLootTableSO Match(string value)
        {
            string name = Normalize(value);
            EnemyLootTableSO best = null;
            int length = -1;
            foreach (var table in lootTables)
            {
                if (table == null) continue;
                string code = Normalize(table.EnemyCode);
                if (code.Length > length && code.Length > 0 && name.Contains(code))
                { best = table; length = code.Length; }
            }
            return best;
        }

        // Identify optional elite tables without modifying the existing enemy or day-growth logic.
        private bool IsElite(string code)
        {
            foreach (string candidate in eliteCodes)
                if (string.Equals(candidate, code, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Produce stable lowercase names from prefab and SO labels, stripping Clone suffixes.
        private static string Normalize(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var sb = new StringBuilder(value.Length);
            foreach (char c in value)
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString().Replace("clone", string.Empty);
        }

#if UNITY_EDITOR
        // Auto-populate all existing loot tables in the Inspector only when the component is first added.
        private void Reset()
        {
            var ids = UnityEditor.AssetDatabase.FindAssets("t:EnemyLootTableSO", new[] { "Assets/ManhInGame/Data/Loot" });
            lootTables = new EnemyLootTableSO[ids.Length];
            for (int i = 0; i < ids.Length; i++)
                lootTables[i] = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyLootTableSO>(
                    UnityEditor.AssetDatabase.GUIDToAssetPath(ids[i]));
        }
#endif
    }
}
