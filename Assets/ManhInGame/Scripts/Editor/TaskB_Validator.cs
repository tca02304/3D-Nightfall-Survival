#if UNITY_EDITOR
using System;
using System.Reflection;
using System.Text;
using DucThanh;
using Nightfall.Stats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class TaskB_Validator
{
    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string ItemCatalogPath = "Assets/ManhInGame/ScriptableObjects/Items/ItemCatalog.asset";

    private static readonly string[] SmallEnemyPrefabs =
    {
        "Assets/Khoa/Prefab/Prefab/Enemy/Goblin.prefab",
        "Assets/Khoa/Prefab/Prefab/Enemy/LilDave.prefab",
        "Assets/Khoa/Prefab/Prefab/Enemy/Firedave.prefab",
        "Assets/Khoa/Prefab/Prefab/Enemy/WaterDave.prefab",
        "Assets/Khoa/Prefab/Prefab/Enemy/LightningDave.prefab",
        "Assets/Khoa/Prefab/Prefab/Enemy/Wolf (1).prefab"
    };

    [MenuItem("Tools/Nightfall/Validate Task B")]
    public static void RunAll()
    {
        int passed = 0;
        int failed = 0;
        var sb = new StringBuilder();
        sb.AppendLine("=== TASK B AUTOMATED VALIDATION ===");

        void Assert(bool cond, string name, string detail = "")
        {
            if (cond)
            {
                passed++;
                sb.AppendLine($"[PASS] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" ({detail})"));
            }
            else
            {
                failed++;
                sb.AppendLine($"[FAIL] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" ({detail})"));
            }
        }

        try
        {
            ValidateSmallEnemiesDamage(Assert);
            ValidateWeaponAndGatherDamageClassification(Assert);
        }
        catch (Exception ex)
        {
            failed++;
            sb.AppendLine($"[FAIL] Unhandled exception: {ex}");
        }

        sb.AppendLine($"=== SUMMARY: {passed} PASSED, {failed} FAILED ===");
        Debug.Log(sb.ToString());

        if (Application.isBatchMode)
            EditorApplication.Exit(failed == 0 ? 0 : 1);
    }

    private static void ValidateSmallEnemiesDamage(Action<bool, string, string> Assert)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert(playerPrefab != null, "1.0 Player.prefab loaded", "");
        if (playerPrefab == null) return;

        var playerGo = UnityEngine.Object.Instantiate(playerPrefab, new Vector3(0f, 1.95f, 0f), Quaternion.identity);
        playerGo.tag = "Player";
        var playerStats = playerGo.GetComponent<PlayerStats>();
        InvokeMethod(playerStats, "Awake");
        // Ensure zero defense and zero shield so HP drop equals exact enemy damage
        SetPrivateField(playerStats, "defense", 0f);
        SetPrivateField(playerStats, "currentShield", 0f);
        SetPrivateField(playerStats, "maxHealth", 500f);
        SetPrivateField(playerStats, "currentHealth", 500f);

        try
        {
            for (int i = 0; i < SmallEnemyPrefabs.Length; i++)
            {
                string path = SmallEnemyPrefabs[i];
                var enemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                string label = System.IO.Path.GetFileNameWithoutExtension(path);
                Assert(enemyPrefab != null, $"1.{i + 1}a Loaded {label} prefab", "");
                if (enemyPrefab == null) continue;

                // Place enemy facing player at valid close melee distance
                var enemyGo = UnityEngine.Object.Instantiate(enemyPrefab, new Vector3(0f, 0f, 1.15f), Quaternion.Euler(0f, 180f, 0f));
                try
                {
                    var stats = enemyGo.GetComponent<EnemyStats>();
                    var ai = enemyGo.GetComponent<NavMeshEnemyAI>();
                    var hit = enemyGo.GetComponent<EnemyMeleeHit>();
                    if (stats != null) InvokeMethod(stats, "Awake");
                    if (ai != null) InvokeMethod(ai, "Awake");
                    if (hit != null) InvokeMethod(hit, "Awake");

                    // 1) Out-of-range check must NOT deal damage
                    enemyGo.transform.position = new Vector3(0f, 0f, 10f);
                    Physics.SyncTransforms();
                    float hpBeforeFar = playerStats.CurrentHealth;
                    SetPrivateField(ai, "attackInProgress", true);
                    SetPrivateField(ai, "hitDoneThisSwing", false);
                    ai.EnableWeaponHitbox();
                    ai.DealHit();
                    bool farNoDamage = Mathf.Approximately(playerStats.CurrentHealth, hpBeforeFar);

                    // 2) Move inside valid attack reach -> attack connects ONCE even when multiple callbacks fire during the same swing
                    // Position enemy so its AttackPoint is within attackReach of Player's surface
                    ai.playerTarget = playerGo.transform;
                    Vector3 attackOriginOffset = (Vector3)InvokeMethod(ai, "GetAttackOrigin") - enemyGo.transform.position;
                    // Target 0.15m inside attackReach from Player's 0.5m radius CharacterController
                    float desiredZ = 0.5f + Mathf.Max(0.1f, ai.attackReach - 0.15f) - attackOriginOffset.z;
                    enemyGo.transform.position = new Vector3(0f, 0f, desiredZ);
                    Physics.SyncTransforms();

                    float hpBeforeHit = playerStats.CurrentHealth;
                    float expectedDmg = Mathf.Max(1f, hit.CurrentDamage);
                    SetPrivateField(ai, "attackInProgress", true);
                    SetPrivateField(ai, "hitDoneThisSwing", false);
                    SetPrivateField(ai, "weaponHitboxWindowOpen", false);

                    // Fire EnableWeaponHitbox, DealHit, SpawnFx, and multiple UpdateAttackSwing ticks in the same swing
                    ai.EnableWeaponHitbox();
                    ai.DealHit();
                    ai.SpawnFx();
                    InvokeMethod(ai, "DoHit");

                    float actualDrop = hpBeforeHit - playerStats.CurrentHealth;
                    bool hitExactlyOnce = Mathf.Abs(actualDrop - expectedDmg) < 0.05f;

                    // 3) End swing sets cooldown > Time.time
                    InvokeMethod(ai, "EndAttackSwing");
                    float nextTime = (float)GetPrivateField(ai, "nextAttackTime");
                    bool cooldownSet = nextTime >= Time.time + ai.attackCooldown - 0.05f;

                    // 4) Pool respawn check: Die() then ApplyStatsForDay(isInitialSetup=true) restores combat capability
                    stats.TakeDamage(999999f);
                    bool died = stats.IsDead && ai.IsDead && !hit.enabled;
                    stats.ApplyStatsForDay(1, isInitialSetup: true);
                    bool revived = !stats.IsDead && !ai.IsDead && hit.enabled;

                    Assert(farNoDamage && hitExactlyOnce && cooldownSet && died && revived,
                        $"1.{i + 1}b {label}: out-of-range blocked, single hit deals -{expectedDmg:F1} HP, cooldown active, respawn resets",
                        $"farOK={farNoDamage}, drop={actualDrop:F1}/{expectedDmg:F1}, cd={cooldownSet}, dieRevive={died && revived}");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(enemyGo);
                }
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(playerGo);
        }
    }

    private static void ValidateWeaponAndGatherDamageClassification(Action<bool, string, string> Assert)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rig = new GameObject("WeaponClassificationRig");
        try
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
            var mgr = new GameObject("Managers", typeof(ItemDatabase), typeof(InventoryManager));
            mgr.transform.SetParent(rig.transform);

            var db = mgr.GetComponent<ItemDatabase>();
            var dbSo = new SerializedObject(db);
            dbSo.FindProperty("catalog").objectReferenceValue = catalog;
            dbSo.ApplyModifiedPropertiesWithoutUndo();
            InvokeMethod(db, "Awake");
            db.LoadCatalog();

            var inv = mgr.GetComponent<InventoryManager>();
            InvokeMethod(inv, "Awake");

            var providerGo = new GameObject("PlayerStatsProvider", typeof(PlayerStatProvider));
            providerGo.transform.SetParent(rig.transform);
            var provider = providerGo.GetComponent<PlayerStatProvider>();

            // Unarmed baseline Attack
            provider.SetHeldItem(null);
            float unarmedAtk = provider.GetStat(StatType.Attack);

            // 5. Swords retain full weaponStat.damage bonus
            ItemData steelSword = db.GetItemById(catalog.GetByCode("steel_sword").ItemId);
            ItemData adamSword = db.GetItemById(catalog.GetByCode("adamantite_sword").ItemId);
            provider.SetHeldItem(steelSword);
            float steelSwordAtk = provider.GetStat(StatType.Attack);
            provider.SetHeldItem(adamSword);
            float adamSwordAtk = provider.GetStat(StatType.Attack);
            Assert(Mathf.Approximately(steelSwordAtk, unarmedAtk + steelSword.weaponStat.damage) &&
                   Mathf.Approximately(adamSwordAtk, unarmedAtk + adamSword.weaponStat.damage),
                "2.1 Swords retain full weapon damage bonus against enemies",
                $"base={unarmedAtk}, steel={steelSwordAtk} (expected {unarmedAtk + steelSword.weaponStat.damage}), adam={adamSwordAtk} (expected {unarmedAtk + adamSword.weaponStat.damage})");

            // 6. Pickaxes receive ZERO additional enemy combat damage bonus
            string[] pickaxes = { "wood_pickaxe", "steel_pickaxe", "gold_pickaxe", "mithril_pickaxe", "adamantite_pickaxe" };
            bool allPickaxesNoBonus = true;
            foreach (string code in pickaxes)
            {
                ItemData pick = db.GetItemById(catalog.GetByCode(code).ItemId);
                provider.SetHeldItem(pick);
                float atk = provider.GetStat(StatType.Attack);
                if (!Mathf.Approximately(atk, unarmedAtk))
                    allPickaxesNoBonus = false;
            }
            Assert(allPickaxesNoBonus, "2.2 All 5 Pickaxes receive zero additional enemy combat damage bonus", $"base={unarmedAtk}");

            // 7. Axes receive ZERO additional enemy combat damage bonus
            string[] axes = { "wood_axe", "steel_axe", "gold_axe", "mithril_axe", "adamantite_axe" };
            bool allAxesNoBonus = true;
            foreach (string code in axes)
            {
                ItemData axe = db.GetItemById(catalog.GetByCode(code).ItemId);
                provider.SetHeldItem(axe);
                float atk = provider.GetStat(StatType.Attack);
                if (!Mathf.Approximately(atk, unarmedAtk))
                    allAxesNoBonus = false;
            }
            Assert(allAxesNoBonus, "2.3 All 5 Axes receive zero additional enemy combat damage bonus", $"base={unarmedAtk}");

            // 8. Pickaxe still deals full gathering damage to rocks & ores and respects tier/type gating
            ItemData woodPick = db.GetItemById(catalog.GetByCode("wood_pickaxe").ItemId);
            ItemData adamPick = db.GetItemById(catalog.GetByCode("adamantite_pickaxe").ItemId);
            provider.SetHeldItem(woodPick);
            float woodPickStone = provider.GetGatherDamage("stone");
            float woodPickIron = provider.GetGatherDamage("iron_ore");
            float woodPickGold = provider.GetGatherDamage("gold_ore"); // Tier 3 > 1+1 -> blocked (0)
            float woodPickWood = provider.GetGatherDamage("wood");     // Wrong tool -> blocked (0)
            provider.SetHeldItem(adamPick);
            float adamPickOre = provider.GetGatherDamage("adamantite_ore");
            Assert(Mathf.Approximately(woodPickStone, woodPick.toolStat.toolPower) &&
                   Mathf.Approximately(woodPickIron, woodPick.toolStat.toolPower) &&
                   Mathf.Approximately(woodPickGold, 0f) &&
                   Mathf.Approximately(woodPickWood, 0f) &&
                   Mathf.Approximately(adamPickOre, adamPick.toolStat.toolPower),
                "2.4 Pickaxes preserve rock/ore gathering damage and tier/type gating",
                $"woodPickStone={woodPickStone}, iron={woodPickIron}, goldBlocked={woodPickGold}, adamOre={adamPickOre}");

            // 9. Axe still deals full gathering damage to trees and respects tier/type gating
            ItemData woodAxe = db.GetItemById(catalog.GetByCode("wood_axe").ItemId);
            ItemData adamAxe = db.GetItemById(catalog.GetByCode("adamantite_axe").ItemId);
            provider.SetHeldItem(woodAxe);
            float woodAxePoplar = provider.GetGatherDamage("wood");
            float woodAxeBirch = provider.GetGatherDamage("wood_birch");
            float woodAxeFir = provider.GetGatherDamage("wood_fir"); // Tier 3 > 1+1 -> blocked (0)
            float woodAxeStone = provider.GetGatherDamage("stone");  // Wrong tool -> blocked (0)
            provider.SetHeldItem(adamAxe);
            float adamAxeDarkOak = provider.GetGatherDamage("wood_dark_oak");
            Assert(Mathf.Approximately(woodAxePoplar, woodAxe.toolStat.toolPower) &&
                   Mathf.Approximately(woodAxeBirch, woodAxe.toolStat.toolPower) &&
                   Mathf.Approximately(woodAxeFir, 0f) &&
                   Mathf.Approximately(woodAxeStone, 0f) &&
                   Mathf.Approximately(adamAxeDarkOak, adamAxe.toolStat.toolPower),
                "2.5 Axes preserve tree gathering damage and tier/type gating",
                $"woodAxe={woodAxePoplar}, birch={woodAxeBirch}, firBlocked={woodAxeFir}, adamDarkOak={adamAxeDarkOak}");

            // 10. Tool & weapon durability intact
            inv.AddItem(woodPick, 1);
            int maxDur = inv.Slots[0].MaxDurability;
            bool damaged = inv.DamageItemAt(0, 1, out bool broken, out _);
            Assert(maxDur > 0 && damaged && !broken && inv.Slots[0].CurrentDurability == maxDur - 1,
                "2.6 Tool durability deduction remains intact",
                $"maxDur={maxDur}, after={inv.Slots[0].CurrentDurability}");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rig);
        }
    }

    private static object InvokeMethod(object target, string methodName)
    {
        var mi = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return mi?.Invoke(target, null);
    }

    private static object GetPrivateField(object target, string fieldName)
    {
        var fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return fi?.GetValue(target);
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        var fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        fi?.SetValue(target, value);
    }
}
#endif
