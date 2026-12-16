using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class PowerupStatsVerifier
{
    private const string DontDestroyPrefabPath = "Assets/Tca/PrefabAsset/=====DONTDESTROY=====.prefab";

    [MenuItem("Nightfall/Verify All 25 Powerups")]
    public static void RunMenuVerification()
    {
        List<string> report = new List<string>();
        List<string> errors = new List<string>();

        bool passed = RunAllPowerupChecks(report, errors);

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"[PowerupVerifier] Completed: {(passed ? "ALL PASSED" : $"{errors.Count} FAILED")}");
        foreach (string line in report)
        {
            sb.AppendLine(line);
        }

        if (passed)
        {
            Debug.Log(sb.ToString());
        }
        else
        {
            sb.AppendLine("--- FAILURES ---");
            foreach (string err in errors)
            {
                sb.AppendLine("  [FAIL] " + err);
            }
            Debug.LogError(sb.ToString());
        }
    }

    public static bool RunAllPowerupChecks(List<string> report, List<string> errors)
    {
        if (report == null) report = new List<string>();
        if (errors == null) errors = new List<string>();

        // 1. Load all Powerup assets in Assets/Tca
        string[] guids = AssetDatabase.FindAssets("t:Powerup", new[] { "Assets/Tca" });
        List<Powerup> allAssets = new List<Powerup>();
        HashSet<string> assetNames = new HashSet<string>();
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Powerup p = AssetDatabase.LoadAssetAtPath<Powerup>(path);
            if (p != null)
            {
                allAssets.Add(p);
                assetNames.Add(p.name);
            }
        }

        if (allAssets.Count == 0)
        {
            errors.Add("No Powerup assets found in Assets/Tca.");
            return false;
        }

        // 2. Check registration in =====DONTDESTROY=====.prefab ItemManager
        GameObject ddPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DontDestroyPrefabPath);
        if (ddPrefab != null)
        {
            ItemManager prefabIm = ddPrefab.GetComponent<ItemManager>();
            if (prefabIm != null)
            {
                HashSet<string> registered = new HashSet<string>();
                CollectNames(prefabIm.powerupsWhite, registered, "powerupsWhite", errors);
                CollectNames(prefabIm.powerupsBlue, registered, "powerupsBlue", errors);
                CollectNames(prefabIm.powerupsOrange, registered, "powerupsOrange", errors);

                foreach (Powerup p in allAssets)
                {
                    if (!registered.Contains(p.name))
                    {
                        errors.Add($"Powerup asset '{p.name}' is NOT registered in =====DONTDESTROY=====.prefab ItemManager.");
                    }
                }
                report.Add($"[INFO] Found {allAssets.Count} Powerup assets; {registered.Count} registered in =====DONTDESTROY=====.");
            }
        }

        // 3. Spin up temporary runtime rig (cleaned up in finally)
        ItemManager prevIm = ItemManager.Instance;
        PowerupInventory prevPi = PowerupInventory.Instance;
        PlayerStatus prevPs = PlayerStatus.Instance;
        PowerupCalculations prevPc = PowerupCalculations.Instance;

        GameObject tempRoot = new GameObject("__TempPowerupVerifier__");
        tempRoot.hideFlags = HideFlags.HideAndDontSave;

        try
        {
            ItemManager im = tempRoot.AddComponent<ItemManager>();
            im.allItems = new Dictionary<int, InventoryItem>();
            im.allDropTables = new Dictionary<int, LootDrop>();
            im.allPowerups = new Dictionary<int, Powerup>();
            im.stringToPowerupId = new Dictionary<string, int>();
            im.list = new Dictionary<int, GameObject>();

            for (int i = 0; i < allAssets.Count; i++)
            {
                Powerup clone = UnityEngine.Object.Instantiate(allAssets[i]);
                clone.id = i;
                im.allPowerups[i] = clone;
                im.stringToPowerupId[clone.name] = i;
            }
            ItemManager.Instance = im;

            PlayerStatus ps = tempRoot.AddComponent<PlayerStatus>();

            void SetAdrenalineBoost(bool active)
            {
                PropertyInfo prop = typeof(PlayerStatus).GetProperty("adrenalineBoost", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop != null && prop.CanWrite)
                {
                    prop.SetValue(ps, active);
                }
            }

            ps.maxHp = 100;
            ps.hp = 100f;
            SetAdrenalineBoost(false);
            ps.currentSpeedArmorMultiplier = 1f;
            PlayerStatus.Instance = ps;

            PowerupInventory pi = tempRoot.AddComponent<PowerupInventory>();
            PowerupInventory.Instance = pi;

            PowerupCalculations pc = tempRoot.AddComponent<PowerupCalculations>();
            PowerupCalculations.Instance = pc;

            int count = im.allPowerups.Count;
            int[] zero = new int[count];

            int[] MakeStacks(string powerupName, int stacks)
            {
                int[] arr = new int[count];
                if (im.stringToPowerupId.TryGetValue(powerupName, out int id))
                {
                    arr[id] = stacks;
                }
                return arr;
            }

            void SetInternalPowerups(int[] arr)
            {
                FieldInfo f = typeof(PowerupInventory).GetField("powerups", BindingFlags.Instance | BindingFlags.NonPublic);
                if (f != null)
                {
                    f.SetValue(pi, (int[])arr.Clone());
                }
            }

            void CheckFloat(string powerupName, string statName, Func<int[], float> getter, bool lowerIsBetter = false, float? expected1 = null, float? expected5 = null)
            {
                if (!im.stringToPowerupId.ContainsKey(powerupName))
                {
                    errors.Add($"{powerupName}: missing from ItemManager.stringToPowerupId");
                    return;
                }
                float v0 = getter(zero);
                float v1 = getter(MakeStacks(powerupName, 1));
                float v5 = getter(MakeStacks(powerupName, 5));

                bool monotonic = lowerIsBetter ? (v1 < v0 && v5 < v1) : (v1 > v0 && v5 > v1);
                bool match1 = !expected1.HasValue || Mathf.Abs(v1 - expected1.Value) < 0.02f;
                bool match5 = !expected5.HasValue || Mathf.Abs(v5 - expected5.Value) < 0.02f;

                if (monotonic && match1 && match5)
                {
                    report.Add($"  [PASS] {powerupName,-18} | {statName,-22} | 0->{v0:F3}, 1->{v1:F3}, 5->{v5:F3}");
                }
                else
                {
                    string msg = $"{powerupName} ({statName}): 0->{v0:F3}, 1->{v1:F3}, 5->{v5:F3}" +
                        (expected1.HasValue ? $" (expected 1->{expected1.Value:F3}, 5->{expected5.Value:F3})" : "");
                    report.Add($"  [FAIL] {msg}");
                    errors.Add(msg);
                }
            }

            void CheckInt(string powerupName, string statName, Func<int[], int> getter, int expected0, int expected1, int expected5)
            {
                if (!im.stringToPowerupId.ContainsKey(powerupName))
                {
                    errors.Add($"{powerupName}: missing from ItemManager.stringToPowerupId");
                    return;
                }
                int v0 = getter(zero);
                int v1 = getter(MakeStacks(powerupName, 1));
                int v5 = getter(MakeStacks(powerupName, 5));

                if (v0 == expected0 && v1 == expected1 && v5 == expected5)
                {
                    report.Add($"  [PASS] {powerupName,-18} | {statName,-22} | 0->{v0}, 1->{v1}, 5->{v5}");
                }
                else
                {
                    string msg = $"{powerupName} ({statName}): got 0->{v0}, 1->{v1}, 5->{v5} (expected {expected0}, {expected1}, {expected5})";
                    report.Add($"  [FAIL] {msg}");
                    errors.Add(msg);
                }
            }

            void CheckProbabilistic(string powerupName, string statName, Func<int[], float> getter, float inactiveVal, Func<float, bool> triggered)
            {
                if (!im.stringToPowerupId.ContainsKey(powerupName))
                {
                    errors.Add($"{powerupName}: missing from ItemManager.stringToPowerupId");
                    return;
                }
                UnityEngine.Random.InitState(42);
                float v0 = getter(zero);
                bool zeroOk = Mathf.Abs(v0 - inactiveVal) < 0.001f;

                int hits = 0;
                float maxTriggered = inactiveVal;
                int[] stacks5 = MakeStacks(powerupName, 5);
                for (int i = 0; i < 200; i++)
                {
                    float val = getter(stacks5);
                    if (triggered(val))
                    {
                        hits++;
                        if (val > maxTriggered) maxTriggered = val;
                    }
                }

                if (zeroOk && hits > 0)
                {
                    report.Add($"  [PASS] {powerupName,-18} | {statName,-22} | 0->{v0:F2}, 5-stack triggered {hits}/200 (max={maxTriggered:F2})");
                }
                else
                {
                    string msg = $"{powerupName} ({statName}): 0->{v0:F2}, 5-stack triggered {hits}/200";
                    report.Add($"  [FAIL] {msg}");
                    errors.Add(msg);
                }
            }

            // --- Verify all 25 Powerups ---
            CheckInt("Red Pill", "Max HP Bonus", a => pi.GetHpMultiplier(a), 0, 10, 50);
            CheckInt("Blue Pill", "Max Shield Bonus", a => pi.GetShield(a), 0, 10, 50);
            CheckFloat("Danis Milk", "Defense", a => pi.GetDefenseMultiplier(a));
            CheckFloat("Dumbbell", "Strength", a => pi.GetStrengthMultiplier(a), false, 1.1f, 1.5f);

            // Berserk requires missing HP
            ps.maxHp = 100;
            ps.hp = 50f;
            CheckFloat("Berserk", "Strength @50% HP", a => pi.GetStrengthMultiplier(a), false, 1.5f, 3.5f);
            ps.hp = 100f;

            CheckFloat("Orange Juice", "Attack Speed", a => pi.GetAttackSpeedMultiplier(a));
            CheckFloat("Peanut Butter", "Stamina", a => pi.GetStaminaMultiplier(a), false, 1.15f, 1.75f);
            CheckFloat("Broccoli", "HP Regen", a => pi.GetHealingMultiplier(a), false, 0.05f, 0.25f);
            CheckFloat("Checkered Shirt", "Resource Damage", a => pi.GetResourceMultiplier(a));
            CheckFloat("Piggybank", "Loot Multiplier", a => pi.GetLootMultiplier(a));
            CheckFloat("Sniper Scope", "Max Snipe Damage", a => pi.GetSniperScopeDamageMultiplier(a));
            CheckProbabilistic("Sniper Scope", "Snipe Proc", a => pi.GetSniperScopeMultiplier(a), 1f, v => v > 1f);
            CheckProbabilistic("Knuts Hammer", "Lightning Proc", a => pi.GetLightningMultiplier(a), -1f, v => v >= 2f);
            CheckInt("Dracula", "HP Per Kill", a => pi.GetHpIncreasePerKill(a), 0, 1, 5);
            CheckFloat("Spooo Bean", "Hunger Drain (lower)", a => pi.GetHungerMultiplier(a), lowerIsBetter: true);
            CheckFloat("Juice", "Crit Speed Boost", a => pi.GetJuiceMultiplier(a));
            CheckFloat("Robin Hood Hat", "Bow Multiplier", a => pi.GetRobinMultiplier(a));
            CheckFloat("Enforcer", "Speed Damage @20m/s", a => pi.GetEnforcerMultiplier(a, 20f));
            CheckFloat("Sneaker", "Move Speed", a => pi.GetSpeedMultiplier(a));

            // Adrenaline boost + active state
            CheckFloat("Adrenaline", "Adrenaline Boost", a => pi.GetAdrenalineBoost(a));
            SetInternalPowerups(MakeStacks("Adrenaline", 1));
            SetAdrenalineBoost(true);
            float speedWithAdren = pi.GetSpeedMultiplier(zero);
            SetAdrenalineBoost(false);
            if (speedWithAdren > 1.5f)
            {
                report.Add($"  [PASS] {"Adrenaline (Active)",-18} | {"Speed @<30% HP",-22} | boost -> {speedWithAdren:F3}x");
            }
            else
            {
                string msg = $"Adrenaline active speed boost failed: got {speedWithAdren:F3}x";
                report.Add($"  [FAIL] {msg}");
                errors.Add(msg);
            }
            SetInternalPowerups(zero);

            CheckFloat("Horseshoe", "Crit Chance", a => pi.GetCritChance(a));
            CheckFloat("Jetpack", "Jump Multiplier", a => pi.GetJumpMultiplier(a));
            CheckInt("Janniks Frog", "Extra Jumps", a => pi.GetExtraJumps(a), 0, 1, 5);
            CheckFloat("Wings of Glory", "Falling Damage", a => pi.GetFallWingsMultiplier(a));
            CheckProbabilistic("Bulldozer", "Knockback Proc", a => pi.GetKnockbackMultiplier(a), 0f, v => v > 0f);
            CheckFloat("Crimson Dagger", "Lifesteal", a => pi.GetLifestealMultiplier(a));

            // Extra integration check: Dracula max stacks
            SetInternalPowerups(MakeStacks("Dracula", 2));
            int maxDracula = pi.GetMaxDraculaStacks();
            if (maxDracula == 80)
            {
                report.Add($"  [PASS] {"Dracula (Cap)",-18} | {"Max Stacks (2x40)",-22} | 2->{maxDracula}");
            }
            else
            {
                string msg = $"Dracula GetMaxDraculaStacks(2) expected 80, got {maxDracula}";
                report.Add($"  [FAIL] {msg}");
                errors.Add(msg);
            }
        }
        finally
        {
            ItemManager.Instance = prevIm;
            PowerupInventory.Instance = prevPi;
            PlayerStatus.Instance = prevPs;
            PowerupCalculations.Instance = prevPc;
            UnityEngine.Object.DestroyImmediate(tempRoot);
        }

        return errors.Count == 0;
    }

    private static void CollectNames(Powerup[] list, HashSet<string> target, string fieldName, List<string> errors)
    {
        if (list == null)
        {
            errors.Add($"ItemManager.{fieldName} is null.");
            return;
        }
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] == null)
            {
                errors.Add($"ItemManager.{fieldName}[{i}] is null.");
            }
            else
            {
                target.Add(list[i].name);
            }
        }
    }
}
