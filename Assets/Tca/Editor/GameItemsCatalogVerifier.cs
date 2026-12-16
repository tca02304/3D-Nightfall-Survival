using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class GameItemsCatalogVerifier
{
    private const string DontDestroyPrefabPath = "Assets/Tca/PrefabAsset/=====DONTDESTROY=====.prefab";
    private const string InventoryItemsFolder = "Assets/Tca/Prefabs/Inventoryitem";

    [MenuItem("Nightfall/Verify All Items & Categories")]
    public static void RunAllFromMenu()
    {
        var sections = new (string Title, Func<List<string>, List<string>, bool> Check)[]
        {
            ("1. Melee Weapons (Kiem, Bua, Giao, Dao)", VerifyMeleeWeapons),
            ("2. Tools (Riu, Cuoc, Xeng, Duoc)", VerifyTools),
            ("3. Armor (Mu, Ao, Quan, Giay)", VerifyArmor),
            ("4. Food & Healing (Do an & Hoi phuc)", VerifyFoodAndHealing),
            ("5. Stations, Chests & Wood Structures", VerifyStationsChestsAndStructures),
            ("6. Resources, Minerals & Quest Items", VerifyResourcesMineralsAndQuestItems),
            ("7. Bows, Arrows & All Crafting Recipes", VerifyBowsArrowsAndRecipes),
            ("8. Mobs, Bosses, Shrines & 5 Gem Guardians", VerifyMobsBossesAndShrines),
        };

        StringBuilder sb = new StringBuilder();
        int totalErrors = 0;

        foreach (var sec in sections)
        {
            List<string> report = new List<string>();
            List<string> errors = new List<string>();
            bool ok = sec.Check(report, errors);
            totalErrors += errors.Count;

            sb.AppendLine($"=== {sec.Title} : {(ok ? "PASS" : $"FAIL ({errors.Count} errors)")} ===");
            foreach (string r in report) sb.AppendLine("  " + r);
            foreach (string e in errors) sb.AppendLine("  [FAIL] " + e);
        }

        if (totalErrors == 0)
        {
            Debug.Log("[ItemCatalogVerifier] ALL 7 CATEGORIES PASSED!\n" + sb.ToString());
        }
        else
        {
            Debug.LogError($"[ItemCatalogVerifier] Finished with {totalErrors} error(s):\n" + sb.ToString());
        }
    }

    private static List<InventoryItem> LoadAllItems(out HashSet<InventoryItem> registeredInItemManager)
    {
        registeredInItemManager = new HashSet<InventoryItem>();
        GameObject dd = AssetDatabase.LoadAssetAtPath<GameObject>(DontDestroyPrefabPath);
        if (dd != null)
        {
            ItemManager im = dd.GetComponent<ItemManager>();
            if (im != null && im.allScriptableItems != null)
            {
                foreach (InventoryItem it in im.allScriptableItems)
                {
                    if (it != null) registeredInItemManager.Add(it);
                }
            }
        }

        string[] guids = AssetDatabase.FindAssets("t:InventoryItem", new[] { InventoryItemsFolder });
        List<InventoryItem> list = new List<InventoryItem>();
        foreach (string g in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(g);
            InventoryItem item = AssetDatabase.LoadAssetAtPath<InventoryItem>(path);
            if (item != null) list.Add(item);
        }
        return list.OrderBy(i => i.name).ToList();
    }

    private static bool IsInternalProjectileOrTest(InventoryItem item)
    {
        string assetName = item.name ?? "";
        string fileName = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(item));
        return fileName.IndexOf("Projectile", StringComparison.OrdinalIgnoreCase) >= 0
            || fileName.IndexOf("Fireball", StringComparison.OrdinalIgnoreCase) >= 0
            || fileName.IndexOf("WaterBall", StringComparison.OrdinalIgnoreCase) >= 0
            || fileName.IndexOf("Windball", StringComparison.OrdinalIgnoreCase) >= 0
            || fileName.IndexOf("SpikeAttack", StringComparison.OrdinalIgnoreCase) >= 0
            || fileName.IndexOf("TestTool", StringComparison.OrdinalIgnoreCase) >= 0
            || assetName.IndexOf("Projectile", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static void CheckCommonVisualsAndRegistration(InventoryItem item, HashSet<InventoryItem> registered, List<string> errors, bool requireMesh = true)
    {
        if (!registered.Contains(item))
        {
            errors.Add($"'{item.name}' is NOT registered in =====DONTDESTROY===== ItemManager.allScriptableItems.");
        }
        if (string.IsNullOrEmpty(item.name))
        {
            errors.Add($"Asset '{AssetDatabase.GetAssetPath(item)}' has empty item.name.");
        }
        if (item.sprite == null)
        {
            errors.Add($"'{item.name}' is missing Sprite (UI icon).");
        }
        if (requireMesh && item.mesh == null)
        {
            errors.Add($"'{item.name}' is missing Mesh.");
        }
        if (requireMesh && item.material == null)
        {
            errors.Add($"'{item.name}' is missing Material.");
        }
    }

    private static void CheckRecipeIfCraftable(InventoryItem item, List<string> errors)
    {
        if (!item.craftable) return;
        if (item.requirements == null || item.requirements.Length == 0)
        {
            errors.Add($"Craftable item '{item.name}' has no CraftRequirements.");
            return;
        }
        if (item.craftAmount <= 0)
        {
            errors.Add($"Craftable item '{item.name}' has craftAmount <= 0 ({item.craftAmount}).");
        }
        for (int i = 0; i < item.requirements.Length; i++)
        {
            var req = item.requirements[i];
            if (req == null || req.item == null || req.amount <= 0)
            {
                errors.Add($"Craftable item '{item.name}' has invalid requirement at index {i}.");
            }
        }
    }

    // 1. Melee Weapons (Kiếm, Búa, Giáo, Dao)
    public static bool VerifyMeleeWeapons(List<string> report, List<string> errors)
    {
        var items = LoadAllItems(out var registered);
        var melee = items.Where(i => !IsInternalProjectileOrTest(i) && i.type == InventoryItem.ItemType.Sword).ToList();

        if (melee.Count == 0)
        {
            errors.Add("No melee weapons found (ItemType.Sword).");
            return false;
        }

        foreach (var w in melee)
        {
            CheckCommonVisualsAndRegistration(w, registered, errors);
            CheckRecipeIfCraftable(w, errors);

            if (w.attackDamage <= 0)
                errors.Add($"Melee weapon '{w.name}' has attackDamage <= 0 ({w.attackDamage}).");
            if (w.attackSpeed <= 0f)
                errors.Add($"Melee weapon '{w.name}' has attackSpeed <= 0 ({w.attackSpeed}).");
            if (w.attackRange < 0f)
                errors.Add($"Melee weapon '{w.name}' has attackRange < 0 ({w.attackRange}).");
            if (w.stackable)
                errors.Add($"Melee weapon '{w.name}' should not be stackable.");

            report.Add($"[WEAPON] {w.name,-22} | dmg={w.attackDamage,3} | spd={w.attackSpeed:F2} | rng={w.attackRange:F1} | craft={w.craftable}");
        }

        return errors.Count == 0;
    }

    // 2. Tools (Rìu, Cuốc, Xẻng, Đuốc)
    public static bool VerifyTools(List<string> report, List<string> errors)
    {
        var items = LoadAllItems(out var registered);
        var tools = items.Where(i =>
        {
            if (IsInternalProjectileOrTest(i)) return false;
            string fn = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(i));
            bool isAxe = fn.StartsWith("Axe_", StringComparison.OrdinalIgnoreCase);
            bool isPick = i.type == InventoryItem.ItemType.Pickaxe || fn.StartsWith("Pickaxe_", StringComparison.OrdinalIgnoreCase);
            bool isShovel = i.type == InventoryItem.ItemType.Shovel;
            bool isTorch = fn.Equals("Torch", StringComparison.OrdinalIgnoreCase);
            return isAxe || isPick || isShovel || isTorch;
        }).ToList();

        if (tools.Count == 0)
        {
            errors.Add("No tools found (Axe/Pickaxe/Shovel/Torch).");
            return false;
        }

        foreach (var t in tools)
        {
            string fn = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(t));
            CheckCommonVisualsAndRegistration(t, registered, errors);
            CheckRecipeIfCraftable(t, errors);

            if (fn.StartsWith("Axe_", StringComparison.OrdinalIgnoreCase))
            {
                if (t.type != InventoryItem.ItemType.Axe)
                    errors.Add($"Tool '{t.name}' expected type=Axe, got {t.type}.");
                if (t.resourceDamage <= 0)
                    errors.Add($"Axe '{t.name}' has resourceDamage <= 0 ({t.resourceDamage}).");
                if (t.attackDamage <= 0)
                    errors.Add($"Axe '{t.name}' has attackDamage <= 0 ({t.attackDamage}).");
            }
            else if (fn.StartsWith("Pickaxe_", StringComparison.OrdinalIgnoreCase))
            {
                if (t.type != InventoryItem.ItemType.Pickaxe)
                    errors.Add($"Tool '{t.name}' expected type=Pickaxe, got {t.type}.");
                if (t.resourceDamage <= 0)
                    errors.Add($"Pickaxe '{t.name}' has resourceDamage <= 0 ({t.resourceDamage}).");
                if (t.attackDamage <= 0)
                    errors.Add($"Pickaxe '{t.name}' has attackDamage <= 0 ({t.attackDamage}).");
            }
            else if (t.type == InventoryItem.ItemType.Shovel)
            {
                if (t.attackDamage <= 0)
                    errors.Add($"Shovel '{t.name}' has attackDamage <= 0 ({t.attackDamage}).");
            }
            else if (fn.Equals("Torch", StringComparison.OrdinalIgnoreCase))
            {
                if (!t.buildable || t.prefab == null)
                    errors.Add($"Torch '{t.name}' must be buildable with a valid prefab.");
            }

            report.Add($"[TOOL]   {t.name,-22} | type={t.type,-7} | tier={t.tier} | resDmg={t.resourceDamage,2} | atkDmg={t.attackDamage,2}");
        }

        return errors.Count == 0;
    }

    // 3. Armor (Mũ, Áo, Quần, Giày)
    public static bool VerifyArmor(List<string> report, List<string> errors)
    {
        var items = LoadAllItems(out var registered);
        var armors = items.Where(i => i.IsArmour()).ToList();

        if (armors.Count == 0)
        {
            errors.Add("No armor items found.");
            return false;
        }

        int helmets = 0, chests = 0, pants = 0, boots = 0;
        foreach (var a in armors)
        {
            CheckCommonVisualsAndRegistration(a, registered, errors);
            CheckRecipeIfCraftable(a, errors);

            if (a.armor <= 0)
                errors.Add($"Armor '{a.name}' has armor <= 0 ({a.armor}).");
            if (a.stackable)
                errors.Add($"Armor '{a.name}' should not be stackable.");

            if (a.tag == InventoryItem.ItemTag.Helmet) helmets++;
            else if (a.tag == InventoryItem.ItemTag.Torso) chests++;
            else if (a.tag == InventoryItem.ItemTag.Legs) pants++;
            else if (a.tag == InventoryItem.ItemTag.Feet) boots++;

            report.Add($"[ARMOR]  {a.name,-24} | slot={a.tag,-6} | armor={a.armor,2} | craft={a.craftable}");
        }

        if (helmets == 0 || chests == 0 || pants == 0 || boots == 0)
        {
            errors.Add($"Incomplete armor slots: Helmet={helmets}, Torso={chests}, Legs={pants}, Feet={boots}.");
        }
        report.Add($"[INFO] Armor counts -> Helmet:{helmets}, Torso:{chests}, Legs:{pants}, Feet:{boots}");

        return errors.Count == 0;
    }

    // 4. Food & Healing (Đồ ăn & Hồi phục)
    public static bool VerifyFoodAndHealing(List<string> report, List<string> errors)
    {
        var items = LoadAllItems(out var registered);
        var foods = items.Where(i =>
            i.tag == InventoryItem.ItemTag.Food ||
            (i.type == InventoryItem.ItemType.Food && !i.name.Equals("Bowl", StringComparison.OrdinalIgnoreCase))
        ).ToList();

        if (foods.Count == 0)
        {
            errors.Add("No food/healing items found.");
            return false;
        }

        // Spin up temporary PlayerStatus to test Eat() actually restores stats
        PlayerStatus prevPs = PlayerStatus.Instance;
        GameObject tempGo = new GameObject("__TempFoodTest__");
        tempGo.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            PlayerStatus ps = tempGo.AddComponent<PlayerStatus>();
            ps.maxHp = 100;
            ps.maxHunger = 100f;
            ps.maxStamina = 100f;
            PlayerStatus.Instance = ps;

            foreach (var f in foods)
            {
                CheckCommonVisualsAndRegistration(f, registered, errors);
                CheckRecipeIfCraftable(f, errors);

                if (f.heal <= 0f && f.hunger <= 0f && f.stamina <= 0f)
                {
                    errors.Add($"Food '{f.name}' restores 0 HP, 0 Hunger, and 0 Stamina.");
                }
                if (!f.stackable || f.max <= 1)
                {
                    errors.Add($"Food '{f.name}' should be stackable with max > 1 (stackable={f.stackable}, max={f.max}).");
                }
                if (f.processable && (f.processedItem == null || f.processTime <= 0f))
                {
                    errors.Add($"Processable food '{f.name}' has missing processedItem or invalid processTime.");
                }

                // Functional Eat() test
                ps.hp = 20f;
                ps.hunger = 20f;
                ps.stamina = 20f;
                ps.Eat(f);

                bool restoredOk = true;
                if (f.heal > 0f && ps.hp <= 20f) restoredOk = false;
                if (f.hunger > 0f && ps.hunger <= 20f) restoredOk = false;
                if (f.stamina > 0f && ps.stamina <= 20f) restoredOk = false;

                if (!restoredOk)
                {
                    errors.Add($"Food '{f.name}' failed PlayerStatus.Eat() test (hp={ps.hp}, hunger={ps.hunger}, stamina={ps.stamina}).");
                }

                report.Add($"[FOOD]   {f.name,-20} | heal={f.heal,4:F0} | hunger={f.hunger,4:F0} | stam={f.stamina,4:F0} | cook={f.processable}");
            }
        }
        finally
        {
            PlayerStatus.Instance = prevPs;
            UnityEngine.Object.DestroyImmediate(tempGo);
        }

        return errors.Count == 0;
    }

    // 5. Stations, Chests & Wood Structures (Bàn chế tạo, Rương & Công trình gỗ)
    public static bool VerifyStationsChestsAndStructures(List<string> report, List<string> errors)
    {
        var items = LoadAllItems(out var registered);
        var buildables = items.Where(i =>
            i.buildable ||
            i.type == InventoryItem.ItemType.Station ||
            i.type == InventoryItem.ItemType.Storage
        ).ToList();

        if (buildables.Count == 0)
        {
            errors.Add("No stations, chests, or buildable wood structures found.");
            return false;
        }

        foreach (var b in buildables)
        {
            CheckCommonVisualsAndRegistration(b, registered, errors);
            CheckRecipeIfCraftable(b, errors);

            if (!b.buildable)
                errors.Add($"Station/Storage '{b.name}' has buildable == false.");
            if (b.prefab == null)
            {
                errors.Add($"Buildable '{b.name}' has null prefab.");
            }
            else
            {
                if (b.prefab.GetComponentInChildren<Renderer>() == null)
                    errors.Add($"Buildable '{b.name}' prefab '{b.prefab.name}' has no Renderer.");
                if (b.prefab.GetComponentInChildren<Collider>() == null)
                    errors.Add($"Buildable '{b.name}' prefab '{b.prefab.name}' has no Collider.");

                if (b.type == InventoryItem.ItemType.Station || b.type == InventoryItem.ItemType.Storage)
                {
                    if (b.prefab.GetComponentInChildren<Interactable>() == null)
                        errors.Add($"Station/Storage '{b.name}' prefab '{b.prefab.name}' is missing Interactable component.");
                }
            }

            report.Add($"[BUILD]  {b.name,-22} | type={b.type,-7} | grid={b.grid,-5} | prefab={(b.prefab != null ? b.prefab.name : "NULL")}");
        }

        return errors.Count == 0;
    }

    // 6. Resources, Minerals & Quest Items (Tài nguyên, Khoáng sản & Vật phẩm nhiệm vụ)
    public static bool VerifyResourcesMineralsAndQuestItems(List<string> report, List<string> errors)
    {
        var items = LoadAllItems(out var registered);
        var resources = items.Where(i =>
        {
            if (IsInternalProjectileOrTest(i)) return false;
            if (i.IsArmour()) return false;
            if (i.buildable) return false;
            if (i.tag == InventoryItem.ItemTag.Food || i.tag == InventoryItem.ItemTag.Arrow) return false;
            if (i.type == InventoryItem.ItemType.Sword || i.type == InventoryItem.ItemType.Pickaxe ||
                i.type == InventoryItem.ItemType.Shovel || i.type == InventoryItem.ItemType.Bow ||
                i.type == InventoryItem.ItemType.Station || i.type == InventoryItem.ItemType.Storage)
                return false;
            string fn = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(i));
            if (fn.StartsWith("Axe_", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }).ToList();

        int gemCount = 0;
        int fuelCount = 0;
        int smeltableCount = 0;

        foreach (var r in resources)
        {
            CheckCommonVisualsAndRegistration(r, registered, errors);
            CheckRecipeIfCraftable(r, errors);

            if (r.tag == InventoryItem.ItemTag.Gem)
            {
                gemCount++;
                if (!r.important)
                    errors.Add($"Quest Gem '{r.name}' should have important == true.");
            }
            if (r.tag == InventoryItem.ItemTag.Fuel)
            {
                fuelCount++;
                if (r.fuel == null || r.fuel.speedMultiplier <= 0f || r.fuel.maxUses <= 0)
                    errors.Add($"Fuel item '{r.name}' has invalid ItemFuel config.");
            }
            if (r.processable)
            {
                smeltableCount++;
                if (r.processedItem == null || r.processTime <= 0f)
                    errors.Add($"Processable resource '{r.name}' has null processedItem or processTime <= 0.");
            }

            report.Add($"[RES]    {r.name,-22} | tag={r.tag,-5} | stack={r.max,2} | smelt={(r.processable ? r.processedItem?.name : "-")}");
        }

        if (gemCount < 5)
        {
            errors.Add($"Expected 5 Quest Gems, found only {gemCount}.");
        }
        report.Add($"[INFO] Checked {resources.Count} resources/minerals/quest items (Gems:{gemCount}, Fuels:{fuelCount}, Smeltable:{smeltableCount})");

        // Verify world resource prefabs drop valid items
        string[] resourcePrefabPaths =
        {
            "Assets/Tca/PrefabAsset/Prefab/Tree.prefab",
            "Assets/Tca/PrefabAsset/Prefab/Fir.prefab",
            "Assets/Tca/PrefabAsset/Prefab/Oak.prefab",
            "Assets/Tca/Prefabs/DonePrefab/Birch.prefab",
            "Assets/Tca/Prefabs/DonePrefab/DarkOak.prefab",
            "Assets/Tca/Prefabs/Rock.prefab",
            "Assets/Tca/Prefabs/DonePrefab/Iron.prefab",
            "Assets/Tca/Prefabs/DonePrefab/Gold.prefab",
            "Assets/Tca/Prefabs/DonePrefab/Mihtril.prefab",
            "Assets/Tca/Prefabs/DonePrefab/Adamantite.prefab",
            "Assets/Tca/Prefabs/DonePrefab/Obamium.prefab",
            "Assets/Tca/Prefabs/DonePrefab/Ruby.prefab"
        };

        foreach (string p in resourcePrefabPaths)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go == null)
            {
                errors.Add($"Resource prefab missing: {p}");
                continue;
            }
            HitableResource hr = go.GetComponentInChildren<HitableResource>();
            if (hr == null)
            {
                errors.Add($"Resource prefab '{go.name}' is missing HitableResource.");
                continue;
            }
            if (hr.dropTable == null && hr.dropItem == null)
            {
                errors.Add($"Resource prefab '{go.name}' has both dropTable and dropItem null.");
            }
            else if (hr.dropTable != null && !hr.dropTable.dropOne)
            {
                if (hr.dropTable.loot == null || hr.dropTable.loot.Length == 0 || hr.dropTable.loot.Any(l => l.item == null))
                {
                    errors.Add($"Resource prefab '{go.name}' has empty or null entry in dropTable '{hr.dropTable.name}'.");
                }
            }
        }

        return errors.Count == 0;
    }

    // 7. Bows, Arrows & All Crafting Recipes
    public static bool VerifyBowsArrowsAndRecipes(List<string> report, List<string> errors)
    {
        var items = LoadAllItems(out var registered);
        var bows = items.Where(i => i.type == InventoryItem.ItemType.Bow).ToList();
        var arrows = items.Where(i => !IsInternalProjectileOrTest(i) && i.tag == InventoryItem.ItemTag.Arrow).ToList();

        foreach (var bow in bows)
        {
            CheckCommonVisualsAndRegistration(bow, registered, errors);
            CheckRecipeIfCraftable(bow, errors);
            if (bow.bowComponent == null)
                errors.Add($"Bow '{bow.name}' is missing BowComponent.");
            else if (bow.bowComponent.projectileSpeed <= 0f || bow.bowComponent.nArrows <= 0)
                errors.Add($"Bow '{bow.name}' has invalid BowComponent (speed={bow.bowComponent.projectileSpeed}, nArrows={bow.bowComponent.nArrows}).");

            report.Add($"[BOW]    {bow.name,-20} | projSpd={(bow.bowComponent != null ? bow.bowComponent.projectileSpeed : 0):F1} | nArrows={(bow.bowComponent != null ? bow.bowComponent.nArrows : 0)}");
        }

        foreach (var arr in arrows)
        {
            CheckCommonVisualsAndRegistration(arr, registered, errors);
            CheckRecipeIfCraftable(arr, errors);
            if (arr.attackDamage <= 0)
                errors.Add($"Arrow '{arr.name}' has attackDamage <= 0 ({arr.attackDamage}).");

            report.Add($"[ARROW]  {arr.name,-20} | dmg={arr.attackDamage,3} | craft={arr.craftable}");
        }

        int craftableCount = 0;
        foreach (var it in items)
        {
            if (it.craftable)
            {
                craftableCount++;
                CheckRecipeIfCraftable(it, errors);
            }
        }
        report.Add($"[INFO] Verified {bows.Count} bows, {arrows.Count} arrows, and {craftableCount} craftable recipes.");

        return errors.Count == 0;
    }

    // 8. Mobs, Bosses, Boss Shrines, Combat Shrines & 5 Gem Guardians
    public static bool VerifyMobsBossesAndShrines(List<string> report, List<string> errors)
    {
        // A. Verify all MobType assets in Assets/Tca
        string[] mobGuids = AssetDatabase.FindAssets("t:MobType", new[] { "Assets/Tca" });
        int mobCount = 0;
        foreach (string g in mobGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(g);
            MobType mt = AssetDatabase.LoadAssetAtPath<MobType>(path);
            if (mt == null || mt.mobPrefab == null) continue;
            mobCount++;

            Mob mob = mt.mobPrefab.GetComponentInChildren<Mob>();
            Hitable hitable = mt.mobPrefab.GetComponentInChildren<Hitable>();
            if (mob == null)
                errors.Add($"MobType '{mt.name}' prefab '{mt.mobPrefab.name}' is missing Mob component.");
            if (hitable == null)
                errors.Add($"MobType '{mt.name}' prefab '{mt.mobPrefab.name}' is missing Hitable component.");
            else if (hitable.maxHp <= 0)
                errors.Add($"MobType '{mt.name}' prefab '{mt.mobPrefab.name}' has maxHp <= 0.");

            report.Add($"[MOB]    {mt.name,-20} | boss={mt.boss,-5} | prefab={mt.mobPrefab.name} | hp={(hitable != null ? hitable.maxHp : 0)}");
        }
        if (mobCount == 0)
            errors.Add("No valid MobType assets with mobPrefab found.");

        // B. Verify 3 Boss Shrines
        string[] bossShrinePaths =
        {
            "Assets/Tca/Prefabs/DonePrefab/BossShrineChief.prefab",
            "Assets/Tca/Prefabs/DonePrefab/BossShrineChunk.prefab",
            "Assets/Tca/Prefabs/DonePrefab/BossShrineGronk.prefab"
        };
        foreach (string p in bossShrinePaths)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go == null) { errors.Add($"Missing Boss Shrine prefab: {p}"); continue; }
            ShrineBoss sb = go.GetComponentInChildren<ShrineBoss>();
            if (sb == null) { errors.Add($"'{go.name}' missing ShrineBoss component."); continue; }
            if (sb.boss == null || sb.boss.mobPrefab == null)
                errors.Add($"Boss Shrine '{go.name}' has null boss or boss.mobPrefab.");
            if (sb.destroyShrineFx == null)
                errors.Add($"Boss Shrine '{go.name}' has null destroyShrineFx.");
            if (go.GetComponentInChildren<Collider>() == null)
                errors.Add($"Boss Shrine '{go.name}' has no Collider.");
            report.Add($"[SHRINE] {go.name,-20} | boss={(sb.boss != null ? sb.boss.name : "NULL")}");
        }

        // C. Verify Combat Shrine (ShrineCombat)
        GameObject combatShrine = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tca/Prefabs/DonePrefab/ShrineCombat.prefab");
        if (combatShrine == null)
        {
            errors.Add("Missing ShrineCombat.prefab.");
        }
        else
        {
            ShrineInteractable si = combatShrine.GetComponentInChildren<ShrineInteractable>();
            if (si == null) errors.Add("ShrineCombat.prefab missing ShrineInteractable.");
            else
            {
                if (si.lights == null || si.lights.Length < 3) errors.Add("ShrineCombat needs at least 3 lights.");
                if (si.lightMat == null) errors.Add("ShrineCombat missing lightMat.");
                if (si.destroyShrineFx == null) errors.Add("ShrineCombat missing destroyShrineFx.");
                report.Add($"[SHRINE] {combatShrine.name,-20} | lights={(si.lights != null ? si.lights.Length : 0)}");
            }
        }

        // D. Verify ShrineGuardian.prefab, Guardian.prefab (5 Gems), and GuardianSpawner
        GameObject sgPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tca/Prefabs/DonePrefab/ShrineGuardian.prefab");
        if (sgPrefab == null)
        {
            errors.Add("Missing ShrineGuardian.prefab.");
        }
        else
        {
            ShrineGuardian sg = sgPrefab.GetComponentInChildren<ShrineGuardian>();
            if (sg == null) errors.Add("ShrineGuardian.prefab missing ShrineGuardian script.");
            else
            {
                if (sg.boss == null || sg.boss.mobPrefab == null) errors.Add("ShrineGuardian missing boss MobType/mobPrefab.");
                if (sg.gemRend == null) errors.Add("ShrineGuardian missing gemRend.");
                if (sg.gemMats == null || sg.gemMats.Length < 5 || sg.gemMats.Any(m => m == null))
                    errors.Add("ShrineGuardian must have 5 non-null gemMats (Red, Yellow, Green, Blue, Pink).");
                if (sg.destroyShrineFx == null) errors.Add("ShrineGuardian missing destroyShrineFx.");
                report.Add($"[SHRINE] {sgPrefab.name,-20} | boss={(sg.boss != null ? sg.boss.name : "NULL")} | gemMats={(sg.gemMats != null ? sg.gemMats.Length : 0)}");
            }
        }

        GameObject guardianPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tca/Prefabs/DonePrefab/Guardian.prefab");
        if (guardianPrefab == null)
        {
            errors.Add("Missing Guardian.prefab.");
        }
        else
        {
            Guardian gComp = guardianPrefab.GetComponentInChildren<Guardian>();
            if (gComp == null) errors.Add("Guardian.prefab missing Guardian component.");
            else
            {
                if (gComp.gems == null || gComp.gems.Length != 5 || gComp.gems.Any(x => x == null))
                    errors.Add("Guardian.prefab must have exactly 5 non-null Gems (Red, Yellow, Green, Blue, Pink).");
                else
                {
                    foreach (var gem in gComp.gems)
                    {
                        if (gem.tag != InventoryItem.ItemTag.Gem)
                            errors.Add($"Guardian gem '{gem.name}' does not have ItemTag.Gem.");
                    }
                }
                if (gComp.guardianMaterial == null || gComp.guardianMaterial.Length < 6)
                    errors.Add("Guardian.prefab needs 6 guardianMaterial entries.");
                if (gComp.fxMaterial == null || gComp.fxMaterial.Length < 6)
                    errors.Add("Guardian.prefab needs 6 fxMaterial entries.");
                if (gComp.hitable == null || gComp.hitable.dropTable == null)
                    errors.Add("Guardian.prefab missing hitable or dropTable.");
                report.Add($"[GUARD]  Guardian.prefab      | gems={(gComp.gems != null ? string.Join(", ", gComp.gems.Select(x => x != null ? x.name : "NULL")) : "NULL")}");
            }
        }

        GameObject rgPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tca/Prefabs/ResourceGenerators.prefab");
        if (rgPrefab != null)
        {
            GuardianSpawner gs = rgPrefab.GetComponentInChildren<GuardianSpawner>(true);
            if (gs == null)
            {
                errors.Add("ResourceGenerators.prefab missing GuardianSpawner.");
            }
            else
            {
                if (!gs.gameObject.activeSelf || !gs.enabled)
                    errors.Add("GuardianSpawner in ResourceGenerators.prefab is disabled (5 Gem Guardian shrines will not spawn).");
                if (gs.maxCaves != 5 || gs.minCaves != 5)
                    errors.Add($"GuardianSpawner should have maxCaves=5, minCaves=5 (got max={gs.maxCaves}, min={gs.minCaves}).");
                if (gs.structurePrefabs == null || gs.structurePrefabs.Length == 0 || gs.structurePrefabs[0].prefab == null || gs.structurePrefabs[0].prefab.GetComponentInChildren<ShrineGuardian>() == null)
                    errors.Add("GuardianSpawner structurePrefabs[0] must point to ShrineGuardian.prefab.");
            }
        }

        return errors.Count == 0;
    }

    // 9. Build Readiness (.exe), Scenes, Custom Shaders, Traders & Save Serialization
    public static bool VerifyBuildReadinessAndTraders(List<string> report, List<string> errors)
    {
        // A. Build Settings scenes
        var buildScenes = EditorBuildSettings.scenes;
        bool hasMenu = buildScenes.Any(s => s.enabled && s.path == "Assets/SceneGamePlay/Menu.unity");
        bool hasGame = buildScenes.Any(s => s.enabled && s.path == "Assets/SceneGamePlay/GameAfterLobby.unity");
        if (!hasMenu)
            errors.Add("Build Settings is missing enabled scene 'Assets/SceneGamePlay/Menu.unity'.");
        if (!hasGame)
            errors.Add("Build Settings is missing enabled scene 'Assets/SceneGamePlay/GameAfterLobby.unity'.");
        foreach (var s in buildScenes.Where(sc => sc.enabled))
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(s.path) == null)
                errors.Add($"Enabled Build Settings scene does not exist: {s.path}");
        }
        report.Add($"[BUILD]  Scenes enabled: Menu={hasMenu}, GameAfterLobby={hasGame} (total={buildScenes.Count(s => s.enabled)})");

        // B. Custom shaders compile cleanly & are locked in GraphicsSettings.asset (AlwaysIncludedShaders)
        string[] shaderPaths =
        {
            "Assets/Tca/Shaders/StylizedTerrain.shader",
            "Assets/Tca/Shaders/StylizedWater.shader",
            "Assets/Tca/Shaders/StylizedGrass.shader"
        };
        string graphicsAssetText = System.IO.File.Exists("ProjectSettings/GraphicsSettings.asset")
            ? System.IO.File.ReadAllText("ProjectSettings/GraphicsSettings.asset")
            : "";

        foreach (string sp in shaderPaths)
        {
            Shader sh = AssetDatabase.LoadAssetAtPath<Shader>(sp);
            if (sh == null)
            {
                errors.Add($"Custom shader missing: {sp}");
                continue;
            }
            if (ShaderUtil.ShaderHasError(sh))
            {
                errors.Add($"Custom shader has compile errors: {sp} ({sh.name})");
            }
            string guid = AssetDatabase.AssetPathToGUID(sp);
            if (!string.IsNullOrEmpty(guid) && !graphicsAssetText.Contains(guid))
            {
                errors.Add($"Custom shader '{sh.name}' ({sp}) is NOT in GraphicsSettings.asset AlwaysIncludedShaders (risk of stripping in .exe build).");
            }
            string shaderText = System.IO.File.Exists(sp) ? System.IO.File.ReadAllText(sp) : "";
            if (shaderText.Contains("Universal Render Pipeline/Lit"))
            {
                errors.Add($"Custom shader '{sh.name}' ({sp}) references 'Universal Render Pipeline/Lit' (causes 1M+ shader variants build failure when AlwaysIncluded).");
            }
            report.Add($"[SHADER] {sh.name,-28} | error={ShaderUtil.ShaderHasError(sh)} | alwaysIncluded={graphicsAssetText.Contains(guid)}");
        }

        // C. Verify =====DONTDESTROY===== prefab critical singletons
        GameObject ddolPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tca/PrefabAsset/=====DONTDESTROY=====.prefab");
        if (ddolPrefab == null)
        {
            errors.Add("Missing =====DONTDESTROY=====.prefab.");
        }
        else
        {
            if (ddolPrefab.GetComponentInChildren<ItemManager>(true) == null) errors.Add("=====DONTDESTROY===== missing ItemManager.");
            if (ddolPrefab.GetComponentInChildren<NetworkController>(true) == null) errors.Add("=====DONTDESTROY===== missing NetworkController.");
            if (ddolPrefab.GetComponentInChildren<CurrentSettings>(true) == null) errors.Add("=====DONTDESTROY===== missing CurrentSettings.");
            if (ddolPrefab.GetComponentInChildren<SaveManager>(true) == null) errors.Add("=====DONTDESTROY===== missing SaveManager.");
            if (ddolPrefab.GetComponentInChildren<LocalClient>(true) == null) errors.Add("=====DONTDESTROY===== missing LocalClient.");
        }

        // D. Verify all WoodmanTrades tables
        string[] tradeGuids = AssetDatabase.FindAssets("t:WoodmanTrades", new[] { "Assets/Tca" });
        int tradeTableCount = 0;
        foreach (string g in tradeGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(g);
            WoodmanTrades wt = AssetDatabase.LoadAssetAtPath<WoodmanTrades>(path);
            if (wt == null) continue;
            tradeTableCount++;
            if (wt.trades == null || wt.trades.Length == 0)
            {
                errors.Add($"WoodmanTrades '{wt.name}' has 0 trades.");
                continue;
            }
            int validTrades = wt.trades.Count(t => t != null && t.item != null && t.amount > 0 && t.price >= 0);
            if (validTrades == 0)
            {
                errors.Add($"WoodmanTrades '{wt.name}' has no valid trades with non-null item.");
            }
            report.Add($"[TRADE]  {wt.name,-22} | validTrades={validTrades}/{wt.trades.Length}");
        }
        if (tradeTableCount == 0)
        {
            errors.Add("No WoodmanTrades assets found in Assets/Tca.");
        }

        // E. Verify UI (1).prefab CraftingUI (including Handcrafting -> Workbench) and TraderUI
        GameObject uiPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tca/Prefabs/UI (1).prefab");
        if (uiPrefab == null)
        {
            errors.Add("Missing Assets/Tca/Prefabs/UI (1).prefab.");
        }
        else
        {
            CraftingUI[] craftingUis = uiPrefab.GetComponentsInChildren<CraftingUI>(true);
            bool foundHandcraftWorkbench = false;
            foreach (var cui in craftingUis)
            {
                if (cui.cellPrefab == null)
                    errors.Add($"CraftingUI '{cui.gameObject.name}' has null cellPrefab.");
                if (cui.requirementPrefab == null)
                    errors.Add($"CraftingUI '{cui.gameObject.name}' has null requirementPrefab.");
                if (cui.tabs == null || cui.tabs.Length == 0)
                    errors.Add($"CraftingUI '{cui.gameObject.name}' has no tabs.");
                else
                {
                    foreach (var tab in cui.tabs)
                    {
                        if (tab == null || tab.items == null) continue;
                        foreach (var item in tab.items)
                        {
                            if (item == null)
                                errors.Add($"CraftingUI '{cui.gameObject.name}' has a null/missing item entry.");
                            else if (cui.handCrafts && item.name == "Workbench")
                                foundHandcraftWorkbench = true;
                        }
                    }
                }
            }
            if (!foundHandcraftWorkbench)
                errors.Add("Handcrafting CraftingUI in UI (1).prefab is missing Workbench recipe.");

            TraderUI tui = uiPrefab.GetComponentInChildren<TraderUI>(true);
            if (tui == null) errors.Add("UI (1).prefab missing TraderUI.");
            else
            {
                if (tui.title == null) errors.Add("TraderUI.title is null in UI (1).prefab.");
                if (tui.listParent == null) errors.Add("TraderUI.listParent is null in UI (1).prefab.");
                if (tui.tradePrefab == null) errors.Add("TraderUI.tradePrefab is null in UI (1).prefab.");
                if (tui.root == null) errors.Add("TraderUI.root is null in UI (1).prefab.");
            }
        }

        // F. Verify PlayerSave XML round-trip serialization (SaveManager)
        try
        {
            PlayerSave sample = new PlayerSave();
            var serializer = new System.Xml.Serialization.XmlSerializer(typeof(PlayerSave));
            using (var sw = new System.IO.StringWriter())
            {
                serializer.Serialize(sw, sample);
                string xml = sw.ToString();
                using (var sr = new System.IO.StringReader(xml))
                {
                    PlayerSave restored = (PlayerSave)serializer.Deserialize(sr);
                    if (restored == null)
                        errors.Add("PlayerSave XML deserialization returned null.");
                }
            }
            report.Add("[SAVE]   PlayerSave XML round-trip serialization OK.");
        }
        catch (System.Exception ex)
        {
            errors.Add("PlayerSave XML serialization failed: " + ex.Message);
        }

        return errors.Count == 0;
    }
}
