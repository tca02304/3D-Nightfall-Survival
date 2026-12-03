#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Nightfall.Stats
{
    public static class StatDataAssetGenerator
    {
        private const string Folder = "Assets/ManhInGame/Data/Powerups";

        // Rebuild the catalog from the existing migrated assets; never create duplicate Powerups or overwrite their effects.
        [MenuItem("Tools/Nightfall/Stat/Migrate Powerups To 3 Rarities")]
        private static void Generate()
        {
            var definitions = new List<PowerupDefinitionSO>(); var codes = new HashSet<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:PowerupDefinitionSO", new[] { Folder }))
            {
                var def = AssetDatabase.LoadAssetAtPath<PowerupDefinitionSO>(AssetDatabase.GUIDToAssetPath(guid));
                if (def == null || string.IsNullOrWhiteSpace(def.Code) || !codes.Add(def.Code) || (def.RuntimeEffects.Length == 0 && def.ModifiersPerStack.Length == 0))
                { Debug.LogError("[StatData] Missing effect, blank or duplicate powerup code. Apply v12 migrated assets first.", def); return; }
                definitions.Add(def);
            }
            if (definitions.Count == 0) { Debug.LogError("[StatData] No Powerup definitions."); return; }
            // Validate every directory before changing any serialized asset.
            foreach (var def in definitions)
            {
                string path = AssetDatabase.GetAssetPath(def);
                if (!path.Contains("/Common/") && !path.Contains("/Rare/") && !path.Contains("/Legendary/"))
                { Debug.LogError("[StatData] Unknown rarity folder: " + path); return; }
            }
            if (!EditorUtility.DisplayDialog("Nightfall", "Migrate rarity and chest probabilities? Existing visual references are preserved.", "Migrate", "Cancel")) return;
            int missing = 0;
            foreach (var def in definitions)
            {
                string path = AssetDatabase.GetAssetPath(def);
                int value = path.Contains("/Common/") ? 0 : path.Contains("/Rare/") ? 2 : 4;
                Undo.RecordObject(def, "Migrate Powerup Rarity");
                var serialized = new SerializedObject(def);
                serialized.FindProperty("rarity").intValue = value;
                serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(def);
                if (!PowerupPickup.CanSpawnWorldVisual(def)) { missing++; Debug.LogWarning("[StatData] Missing 3D visual: " + def.Code, def); }
            }
            Debug.Log($"[StatData] {definitions.Count} definitions; {missing} missing 3D visuals.");
            definitions.Sort((a, b) => string.CompareOrdinal(a.Code, b.Code));
            var catalog = GetOrCreate<PowerupCatalogSO>(Folder + "/PowerupCatalog.asset");
            catalog.Configure(definitions); EditorUtility.SetDirty(catalog);
            if (!AssetDatabase.IsValidFolder(Folder + "/Chests")) AssetDatabase.CreateFolder(Folder, "Chests");
            MakeChest("Basic", ChestTier.Basic, 0, catalog, new float[] { 90, 9, 1 });
            MakeChest("Wooden", ChestTier.Wooden, 50, catalog, new float[] { 80.3f, 18.5f, 1.2f });
            MakeChest("Iron", ChestTier.Iron, 150, catalog, new float[] { 0, 85, 15 });
            MakeChest("Crystal", ChestTier.Crystal, 400, catalog, new float[] { 0, 0, 100 });
            MakeChest("Aether", ChestTier.Aether, 1000, catalog, new float[] { 0, 0, 100 });
            // Preserve all item drop entries and Gold values; tune only existing boss powerup links.
            foreach (string guid in AssetDatabase.FindAssets("t:EnemyLootTableSO", new[] { "Assets/ManhInGame/Data/Loot" }))
            {
                var loot = AssetDatabase.LoadAssetAtPath<EnemyLootTableSO>(AssetDatabase.GUIDToAssetPath(guid));
                if (loot == null || loot.BossPowerupTable == null) continue;
                var tier = loot.EnemyCode == "guardian" ? "Crystal" : "Iron";
                var table = AssetDatabase.LoadAssetAtPath<ChestDropTableSO>(Folder + "/Chests/ChestDrop_" + tier + ".asset");
                Undo.RecordObject(loot, "Migrate Boss Loot");
                var so = new SerializedObject(loot);
                so.FindProperty("bossPowerupTable").objectReferenceValue = table;
                so.FindProperty("powerupChancePercent").floatValue = 100f;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(loot);
            }
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log($"[StatData] {definitions.Count} existing Powerups linked, five chest tables updated. No duplicate powerup assets created.");
        }

        // Reuse or create one chest asset with stable GUID and three approved rarity weights.
        private static void MakeChest(string name, ChestTier tier, int cost, PowerupCatalogSO catalog, float[] values)
        {
            var table = GetOrCreate<ChestDropTableSO>(Folder + "/Chests/ChestDrop_" + name + ".asset");
            var weights = new RarityWeight[values.Length];
            for (int i = 0; i < values.Length; i++) weights[i] = new RarityWeight((PowerupRarity)(i * 2), values[i]);
            Undo.RecordObject(table, "Migrate Chest Table");
            table.Configure(tier, table.Catalog != null ? table.GoldCost : cost, catalog, weights); EditorUtility.SetDirty(table);
        }

        // Reuse the catalog/table asset if present rather than replacing existing project references.
        private static T GetOrCreate<T>(string path) where T : ScriptableObject
        {
            var value = AssetDatabase.LoadAssetAtPath<T>(path);
            if (value != null) return value;
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) throw new InvalidOperationException("Wrong asset type: " + path);
            value = ScriptableObject.CreateInstance<T>(); AssetDatabase.CreateAsset(value, path); return value;
        }
    }
}
#endif
