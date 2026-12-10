#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Nightfall.Stats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class Phase9AMapAndPickupSetup
{
    private const string SpawnProfileFolder = "Assets/HoangHuy/Scrip/Script obj/SpawnProfiles";
    private const string TreeProfilePath = SpawnProfileFolder + "/TreeTierSpawnProfile.asset";
    private const string OreProfilePath = SpawnProfileFolder + "/OreTierSpawnProfile.asset";
    private const string RockProfilePath = SpawnProfileFolder + "/RockClusterSpawnProfile.asset";

    private const string Map5Path = "Assets/HoangHuy/Scene/Map5/Map 5.prefab";
    private const string WorldSystemsPath = "Assets/ManhInGame/Prefabs/WorldSystems.prefab";
    private const string GamePlayScenePath = "Assets/SceneGamePlay/GamePlay.unity";
    private const string ItemCatalogPath = "Assets/ManhInGame/ScriptableObjects/Items/ItemCatalog.asset";
    private const string PowerupCatalogPath = "Assets/ManhInGame/Data/Powerups/PowerupCatalog.asset";

    private const string PrefabRoot = "Assets/HoangHuy/Prefab/";

    [MenuItem("Tools/Nightfall/Phase 9A/Apply Spawn Profiles, Pickup Prefabs & Map 5")]
    public static void ApplyPhase9A()
    {
        EnsureFolderExists(SpawnProfileFolder);

        ResourceTierSpawnProfileSO treeProfile = CreateOrUpdateTreeProfile();
        ResourceTierSpawnProfileSO oreProfile = CreateOrUpdateOreProfile();
        ResourceTierSpawnProfileSO rockProfile = CreateOrUpdateRockProfile();

        ConfigurePickupPrefab(PrefabRoot + "SM_Rocks_01.prefab", "stone", "Stone", 1, false);
        ConfigurePickupPrefab(PrefabRoot + "wheat 1.prefab", "wheat", "Wheat", 1, false);
        ConfigurePickupPrefab(PrefabRoot + "Coal.prefab", "coal", "Coal", 1, true);

        ConfigureMap5(treeProfile, oreProfile, rockProfile);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Phase9A] Applied Spawn Profiles, Pickup Prefabs (SM_Rocks_01, wheat 1, Coal), and Map 5 spawners (ChestManager untouched).");
    }

    public static void ApplyAndValidatePhase9A()
    {
        ApplyPhase9A();
        ValidatePhase9A();
    }

    [MenuItem("Tools/Nightfall/Phase 9A/Run Full Validation")]
    public static void ValidatePhase9A()
    {
        var sb = new StringBuilder();
        int failures = 0;

        sb.AppendLine("================ PHASE 9A BATCHMODE VALIDATION ================");

        // 1. Validate Pickup vs Harvest Prefabs
        sb.AppendLine("\n--- 1. PREFAB PICKUP VS HARVEST EXCLUSIVITY & BOUNDS ---");
        ItemCatalog catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
        if (catalog == null)
        {
            failures++;
            sb.AppendLine("[FAIL] Missing ItemCatalog at " + ItemCatalogPath);
        }
        else
        {
            catalog.Initialize();
        }

        string[] pickupPrefabs = { "SM_Rocks_01.prefab", "wheat 1.prefab", "Coal.prefab" };
        string[] expectedPickupCodes = { "stone", "wheat", "coal" };
        for (int i = 0; i < pickupPrefabs.Length; i++)
        {
            string path = PrefabRoot + pickupPrefabs[i];
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) { failures++; sb.AppendLine($"[FAIL] Missing prefab {path}"); continue; }

            var cr = go.GetComponentInChildren<CollectableRock>(true);
            var th = go.GetComponentInChildren<TreeHealths>(true);
            var cols = go.GetComponentsInChildren<Collider>(true);
            int missingScripts = CountMissingScripts(go);

            bool hasTriggerCol = false;
            bool hasSolidCol = false;
            foreach (var c in cols)
            {
                if (!c.enabled) continue;
                if (c.isTrigger) hasTriggerCol = true;
                else hasSolidCol = true;
            }

            string code = cr != null ? cr.ResolvedItemCode : "";
            ItemDefinitionSO def = catalog != null ? catalog.GetByCode(code) : null;

            bool ok = cr != null && cr.enabled && th == null && missingScripts == 0 &&
                      string.Equals(code, expectedPickupCodes[i], StringComparison.OrdinalIgnoreCase) &&
                      def != null && def.ItemId > 0 && hasTriggerCol && !hasSolidCol;

            if (!ok) failures++;
            sb.AppendLine($"[{(ok ? "PASS" : "FAIL")}] Pickup {pickupPrefabs[i]} | CollectableRock={(cr != null && cr.enabled)} | TreeHealths={(th != null)} | Code={code} | ItemId={(def != null ? def.ItemId : -1)} | TriggerCol={hasTriggerCol} | SolidCol={hasSolidCol} | MissingScripts={missingScripts}");
        }

        var harvestSpecs = new (string file, string expectedCode, GatheringKind expectedKind, int expectedTier)[]
        {
            ("SM_Rocks_02.prefab", "stone", GatheringKind.Pickaxe, 1),
            ("SM_Rocks_05.prefab", "stone", GatheringKind.Pickaxe, 1),
            ("Iron.prefab", "iron_ore", GatheringKind.Pickaxe, 2),
            ("Gold.prefab", "gold_ore", GatheringKind.Pickaxe, 3),
            ("Mithr.prefab", "mithril_ore", GatheringKind.Pickaxe, 4),
            ("Adamatite.prefab", "adamantite_ore", GatheringKind.Pickaxe, 5),
            ("Obamium.prefab", "obamium_ore", GatheringKind.Pickaxe, 6),
            ("Bush_001.prefab", "wood", GatheringKind.Axe, 1),
            ("Poplar.prefab", "wood", GatheringKind.Axe, 1),
            ("Birch.prefab", "wood_birch", GatheringKind.Axe, 2),
            ("Spruce_008.prefab", "wood_fir", GatheringKind.Axe, 3),
            ("Oak.prefab", "wood_oak", GatheringKind.Axe, 4),
        };

        foreach (var spec in harvestSpecs)
        {
            string path = PrefabRoot + spec.file;
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) { failures++; sb.AppendLine($"[FAIL] Missing prefab {path}"); continue; }

            var cr = go.GetComponentInChildren<CollectableRock>(true);
            var th = go.GetComponentInChildren<TreeHealths>(true);
            var cols = go.GetComponentsInChildren<Collider>(true);
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            int missingScripts = CountMissingScripts(go);

            bool hasSolidCol = false;
            foreach (var c in cols) if (c.enabled && !c.isTrigger) hasSolidCol = true;

            string code = "";
            if (th != null)
            {
                SerializedObject so = new SerializedObject(th);
                code = so.FindProperty("resourceItemCode")?.stringValue ?? "";
            }

            bool ruleOk = ItemGameplayRules.TryGetResource(code, out GatheringKind kind, out int tier) &&
                          kind == spec.expectedKind && tier == spec.expectedTier;
            ItemDefinitionSO def = catalog != null ? catalog.GetByCode(code) : null;

            string boundsStr = renderers.Length > 0 ? $"{renderers[0].bounds.size.x:F2}x{renderers[0].bounds.size.y:F2}x{renderers[0].bounds.size.z:F2}" : "n/a";

            bool ok = th != null && th.enabled && th.treeData != null && cr == null &&
                      missingScripts == 0 && hasSolidCol && ruleOk && def != null && def.ItemId > 0 &&
                      string.Equals(code, spec.expectedCode, StringComparison.OrdinalIgnoreCase);

            if (!ok) failures++;
            sb.AppendLine($"[{(ok ? "PASS" : "FAIL")}] Harvest {spec.file} | TreeHealths={(th != null && th.enabled)} | TreeData={(th != null && th.treeData != null ? th.treeData.name + "(HP=" + th.treeData.maxHealth + ")" : "NULL")} | CollectableRock={(cr != null)} | Code={code}(T{tier},{kind},Id={(def != null ? def.ItemId : -1)}) | SolidCol={hasSolidCol} | MeshSize={boundsStr} | MissingScripts={missingScripts}");
        }

        // 2. Validate Chest Spawn Invariance
        sb.AppendLine("\n--- 2. CHEST SPAWN INVARIANCE CHECK ---");
        GameObject wsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldSystemsPath);
        if (wsPrefab == null) { failures++; sb.AppendLine("[FAIL] Missing WorldSystems.prefab"); }
        else
        {
            var cm = wsPrefab.GetComponent<ChestManager>();
            bool chestOk = cm != null &&
                           Mathf.Approximately(cm.spawnRadius, 400f) &&
                           Mathf.Approximately(cm.checkOverlapRadius, 2.5f) &&
                           Mathf.Approximately(cm.spawnOffsetY, 0f) &&
                           cm.countBeginning == 50 &&
                           cm.countFree == 50 &&
                           cm.countGold == 20 &&
                           cm.countMedium == 35 &&
                           cm.countAether == 5;
            if (!chestOk) failures++;
            sb.AppendLine($"[{(chestOk ? "PASS" : "FAIL")}] WorldSystems ChestManager | radius={cm?.spawnRadius} | overlap={cm?.checkOverlapRadius} | offsetY={cm?.spawnOffsetY} | counts=[Beg={cm?.countBeginning}, Free={cm?.countFree}, Gold={cm?.countGold}, Med={cm?.countMedium}, Aether={cm?.countAether}]");
        }

        GameObject map5Asset = AssetDatabase.LoadAssetAtPath<GameObject>(Map5Path);
        if (map5Asset == null) { failures++; sb.AppendLine("[FAIL] Missing Map 5.prefab"); }
        else
        {
            int mapMissing = CountMissingScripts(map5Asset);
            var mapCm = map5Asset.GetComponentInChildren<ChestManager>(true);
            bool mapChestOk = mapCm != null && !mapCm.enabled &&
                              mapCm.countBeginning == 100 && mapCm.countFree == 10 &&
                              mapCm.countGold == 15 && mapCm.countMedium == 20 && mapCm.countAether == 5;
            if (!mapChestOk || mapMissing > 0) failures++;
            sb.AppendLine($"[{(mapChestOk ? "PASS" : "FAIL")}] Map5 Legacy ChestManager (Disabled) | enabled={mapCm?.enabled} | counts=[100,10,15,20,5] | Map5MissingScripts={mapMissing}");
        }

        // 3. Validate Map 5 Spawner Simulation (actual terrain raycast + distribution + rare spacing)
        sb.AppendLine("\n--- 3. MAP 5 SIMULATED SPAWN DISTRIBUTION & SPACING TEST ---");
        if (map5Asset != null)
        {
            Scene testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject mapInstance = (GameObject)PrefabUtility.InstantiatePrefab(map5Asset, testScene);
            mapInstance.transform.position = Vector3.zero;
            Physics.SyncTransforms();

            Terrain terrain = mapInstance.GetComponentInChildren<Terrain>(true);
            sb.AppendLine($"Map5 Terrain: {(terrain != null && terrain.terrainData != null ? $"{terrain.name} size={terrain.terrainData.size} pos={terrain.transform.position}" : "MISSING")}");

            WorldSpawnPlacementRegistry.Clear();
            UnityEngine.Random.InitState(9001);

            var treeSpawners = mapInstance.GetComponentsInChildren<TreeSpawner>(true);
            var oreManagers = mapInstance.GetComponentsInChildren<OreManager>(true);
            sb.AppendLine($"Found {treeSpawners.Length} TreeSpawner(s), {oreManagers.Length} OreManager(s) on Map 5.");

            var treeTotals = new Dictionary<string, int>();
            var rockTotals = new Dictionary<string, int>();
            var oreTotals = new Dictionary<string, int>();
            int totalTrees = 0, totalLargeRocks = 0, totalSmallRocks = 0, totalWheat = 0, totalOres = 0;

            // Run OreManager first, then RockClusters, then Trees & Pickups (mirroring runtime cross-registry)
            foreach (var om in oreManagers)
            {
                if (!om.enabled) continue;
                om.GenerateAllOreSpots();
                totalOres += om.TotalSpotCount;
                var counts = om.GetSpotCountsByPrefab();
                foreach (var kv in counts)
                {
                    oreTotals.TryGetValue(kv.Key.name, out int prev);
                    oreTotals[kv.Key.name] = prev + kv.Value;
                    float minDist = om.GetMinimumSamePrefabDistance(kv.Key);
                    sb.AppendLine($"  OreManager [{om.name}] -> {kv.Key.name}: {kv.Value} ({(om.TotalSpotCount > 0 ? kv.Value * 100f / om.TotalSpotCount : 0f):F1}%) | minSameDist={(float.IsInfinity(minDist) ? "n/a" : minDist.ToString("F1") + "m")}");
                }
            }

            foreach (var ts in treeSpawners)
            {
                if (!ts.enabled) continue;
                ts.GenerateTreeSpots();
                var counts = ts.GetSpotCountsByPrefab();
                string profileName = ts.TierSpawnProfile != null ? ts.TierSpawnProfile.name : "LegacyArray";
                sb.AppendLine($"  TreeSpawner [{ts.transform.parent?.name}/{ts.name}] profile={profileName} -> total={ts.TotalSpotCount}");

                foreach (var kv in counts)
                {
                    string pname = kv.Key.name;
                    float minDist = ts.GetMinimumSamePrefabDistance(kv.Key);
                    sb.AppendLine($"    - {pname}: {kv.Value} | minSameDist={(float.IsInfinity(minDist) ? "n/a" : minDist.ToString("F1") + "m")}");

                    if (profileName == "TreeTierSpawnProfile")
                    {
                        treeTotals.TryGetValue(pname, out int prev);
                        treeTotals[pname] = prev + kv.Value;
                        totalTrees += kv.Value;
                    }
                    else if (profileName == "RockClusterSpawnProfile")
                    {
                        rockTotals.TryGetValue(pname, out int prev);
                        rockTotals[pname] = prev + kv.Value;
                        totalLargeRocks += kv.Value;
                    }
                    else if (pname.Contains("SM_Rocks_01"))
                    {
                        totalSmallRocks += kv.Value;
                    }
                    else if (pname.ToLowerInvariant().Contains("wheat"))
                    {
                        totalWheat += kv.Value;
                    }
                }
            }

            // Verify Tree Tier Monotonicity: T1 (Poplar+Bush) > T2 (Birch) > T3 (Spruce) > T4 (Oak) > 0
            treeTotals.TryGetValue("Poplar", out int cPoplar);
            treeTotals.TryGetValue("Bush_001", out int cBush);
            treeTotals.TryGetValue("Birch", out int cBirch);
            treeTotals.TryGetValue("Spruce_008", out int cSpruce);
            treeTotals.TryGetValue("Oak", out int cOak);
            int cT1Wood = cPoplar + cBush;
            bool treeOrderOk = cT1Wood > cBirch && cBirch > cSpruce && cSpruce > cOak && cOak > 0 && cPoplar > 0 && cBush > 0;
            if (!treeOrderOk) failures++;
            sb.AppendLine($"[{(treeOrderOk ? "PASS" : "FAIL")}] Tree Tier Totals (Total={totalTrees}): T1(Poplar={cPoplar}+Bush={cBush}={cT1Wood}) > T2(Birch={cBirch}) > T3(Spruce={cSpruce}) > T4(Oak={cOak})");

            // Verify Ore Tier Monotonicity: T1(Coal) >= T2(Iron) > T3(Gold) > T4(Mithr) > T5(Adamatite) > T6(Obamium) > 0
            oreTotals.TryGetValue("Coal", out int cCoal);
            oreTotals.TryGetValue("Iron", out int cIron);
            oreTotals.TryGetValue("Gold", out int cGold);
            oreTotals.TryGetValue("Mithr", out int cMithr);
            oreTotals.TryGetValue("Adamatite", out int cAdam);
            oreTotals.TryGetValue("Obamium", out int cObam);
            bool oreOrderOk = cCoal >= cIron && cIron > cGold && cGold > cMithr && cMithr > cAdam && cAdam > cObam && cObam > 0;
            if (!oreOrderOk) failures++;
            sb.AppendLine($"[{(oreOrderOk ? "PASS" : "FAIL")}] Ore Tier Totals (Total={totalOres}): T1(Coal={cCoal}) >= T2(Iron={cIron}) > T3(Gold={cGold}) > T4(Mithr={cMithr}) > T5(Adam={cAdam}) > T6(Obam={cObam})");

            // Verify Rock Counts
            rockTotals.TryGetValue("SM_Rocks_02", out int cRock2);
            rockTotals.TryGetValue("SM_Rocks_05", out int cRock5);
            bool rocksOk = totalSmallRocks >= 90 && totalLargeRocks >= 100 && cRock5 >= cRock2 && cRock2 > 0;
            if (!rocksOk) failures++;
            sb.AppendLine($"[{(rocksOk ? "PASS" : "FAIL")}] Rock Totals: SmallPickup(SM_Rocks_01)={totalSmallRocks} | HarvestableLargeClusters={totalLargeRocks} (SM_Rocks_05={cRock5}, SM_Rocks_02={cRock2}) | Wheat(TreeSpawner)={totalWheat}");

            WorldSpawnPlacementRegistry.Clear();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        // 4. Validate Milk vs Orange Juice Powerup Separation
        sb.AppendLine("\n--- 4. MILK VS ORANGE JUICE POWERUP SEPARATION CHECK ---");
        PowerupCatalogSO puCatalog = AssetDatabase.LoadAssetAtPath<PowerupCatalogSO>(PowerupCatalogPath);
        if (puCatalog == null) { failures++; sb.AppendLine("[FAIL] Missing PowerupCatalog.asset"); }
        else
        {
            var oj = puCatalog.Find("orange_juice");
            var milk = puCatalog.Find("danis_milk");
            var juice = puCatalog.Find("juice");

            bool sepOk = oj != null && milk != null &&
                         oj != milk &&
                         oj.Rarity == PowerupRarity.Common &&
                         milk.Rarity == PowerupRarity.Rare &&
                         oj.Icon != null && milk.Icon != null && oj.Icon != milk.Icon &&
                         oj.WorldVisualPrefab != null && milk.WorldVisualPrefab != null && oj.WorldVisualPrefab != milk.WorldVisualPrefab &&
                         oj.RuntimeEffects.Length > 0 && milk.RuntimeEffects.Length > 0 &&
                         oj.RuntimeEffects[0].stat == StatType.AttackSpeed &&
                         milk.RuntimeEffects[0].stat == StatType.Defense;

            Material ojMat = oj != null && oj.WorldVisualPrefab != null ? oj.WorldVisualPrefab.GetComponent<MeshRenderer>()?.sharedMaterial : null;
            Material milkMat = milk != null && milk.WorldVisualPrefab != null ? milk.WorldVisualPrefab.GetComponent<MeshRenderer>()?.sharedMaterial : null;
            sepOk = sepOk && ojMat != null && milkMat != null && ojMat != milkMat;

            if (!sepOk) failures++;
            sb.AppendLine($"[{(sepOk ? "PASS" : "FAIL")}] Orange Juice vs Danis Milk Separation:");
            sb.AppendLine($"  orange_juice: name='{oj?.DisplayName}', rarity={oj?.Rarity}, stat={oj?.RuntimeEffects[0].stat}, icon={oj?.Icon?.name}, prefab={oj?.WorldVisualPrefab?.name}, mat={ojMat?.name}");
            sb.AppendLine($"  danis_milk:   name='{milk?.DisplayName}', rarity={milk?.Rarity}, stat={milk?.RuntimeEffects[0].stat}, icon={milk?.Icon?.name}, prefab={milk?.WorldVisualPrefab?.name}, mat={milkMat?.name}");
            sb.AppendLine($"  juice (3rd):  name='{juice?.DisplayName}', rarity={juice?.Rarity}, stat={(juice != null && juice.RuntimeEffects.Length > 0 ? juice.RuntimeEffects[0].stat.ToString() : "n/a")}, condition={(juice != null && juice.RuntimeEffects.Length > 0 ? juice.RuntimeEffects[0].condition.ToString() : "n/a")}");
        }

        // 5. Validate GamePlay.unity has zero missing scripts
        sb.AppendLine("\n--- 5. GAMEPLAY SCENE INTEGRITY ---");
        Scene gpScene = EditorSceneManager.OpenScene(GamePlayScenePath, OpenSceneMode.Single);
        int sceneMissing = 0;
        foreach (GameObject root in gpScene.GetRootGameObjects())
            sceneMissing += CountMissingScripts(root);
        if (sceneMissing > 0) failures++;
        sb.AppendLine($"[{(sceneMissing == 0 ? "PASS" : "FAIL")}] GamePlay.unity missing scripts: {sceneMissing}");

        sb.AppendLine($"\n================ RESULT: {(failures == 0 ? "ALL CHECKS PASSED (0 failures)" : $"{failures} FAILURE(S)")} ================");
        Debug.Log(sb.ToString());

        if (failures > 0 && Application.isBatchMode)
            EditorApplication.Exit(1);
    }

    private static ResourceTierSpawnProfileSO CreateOrUpdateTreeProfile()
    {
        var profile = LoadOrCreateProfile(TreeProfilePath);
        profile.entries = new[]
        {
            new WeightedResourceEntry
            {
                resourceName = "Poplar (Tier 1 Wood)",
                prefab = LoadPrefab(PrefabRoot + "Poplar.prefab"),
                resourceTier = 1,
                spawnWeight = 32f,
                minSameTypeDistance = 7f,
                minGuaranteedCount = 0,
                maxCountCap = 0,
                minScale = 1f,
                maxScale = 1f
            },
            new WeightedResourceEntry
            {
                resourceName = "Bush (Tier 1 Wood)",
                prefab = LoadPrefab(PrefabRoot + "Bush_001.prefab"),
                resourceTier = 1,
                spawnWeight = 18f,
                minSameTypeDistance = 7f,
                minGuaranteedCount = 0,
                maxCountCap = 0,
                minScale = 1f,
                maxScale = 1f
            },
            new WeightedResourceEntry
            {
                resourceName = "Birch (Tier 2 Wood)",
                prefab = LoadPrefab(PrefabRoot + "Birch.prefab"),
                resourceTier = 2,
                spawnWeight = 28f,
                minSameTypeDistance = 10f,
                minGuaranteedCount = 0,
                maxCountCap = 0,
                minScale = 1f,
                maxScale = 1f
            },
            new WeightedResourceEntry
            {
                resourceName = "Spruce / Fir (Tier 3 Wood)",
                prefab = LoadPrefab(PrefabRoot + "Spruce_008.prefab"),
                resourceTier = 3,
                spawnWeight = 15f,
                minSameTypeDistance = 18f,
                minGuaranteedCount = 4,
                maxCountCap = 0,
                minScale = 1f,
                maxScale = 1f
            },
            new WeightedResourceEntry
            {
                resourceName = "Oak (Tier 4 Wood)",
                prefab = LoadPrefab(PrefabRoot + "Oak.prefab"),
                resourceTier = 4,
                spawnWeight = 7f,
                minSameTypeDistance = 32f,
                minGuaranteedCount = 2,
                maxCountCap = 0,
                minScale = 1f,
                maxScale = 1f
            }
        };
        EditorUtility.SetDirty(profile);
        return profile;
    }

    private static ResourceTierSpawnProfileSO CreateOrUpdateOreProfile()
    {
        var profile = LoadOrCreateProfile(OreProfilePath);
        profile.entries = new[]
        {
            new WeightedResourceEntry
            {
                resourceName = "Coal Chunk (Tier 1 Pickup)",
                prefab = LoadPrefab(PrefabRoot + "Coal.prefab"),
                resourceTier = 1,
                spawnWeight = 32f,
                minSameTypeDistance = 10f,
                minGuaranteedCount = 15,
                maxCountCap = 0,
                minScale = 1f,
                maxScale = 1f
            },
            new WeightedResourceEntry
            {
                resourceName = "Iron Ore (Tier 2)",
                prefab = LoadPrefab(PrefabRoot + "Iron.prefab"),
                resourceTier = 2,
                spawnWeight = 28f,
                minSameTypeDistance = 12f,
                minGuaranteedCount = 15,
                maxCountCap = 0,
                minScale = 1f,
                maxScale = 1f
            },
            new WeightedResourceEntry
            {
                resourceName = "Gold Ore (Tier 3)",
                prefab = LoadPrefab(PrefabRoot + "Gold.prefab"),
                resourceTier = 3,
                spawnWeight = 18f,
                minSameTypeDistance = 20f,
                minGuaranteedCount = 10,
                maxCountCap = 0,
                minScale = 1f,
                maxScale = 1f
            },
            new WeightedResourceEntry
            {
                resourceName = "Mithril Ore (Tier 4)",
                prefab = LoadPrefab(PrefabRoot + "Mithr.prefab"),
                resourceTier = 4,
                spawnWeight = 12f,
                minSameTypeDistance = 32f,
                minGuaranteedCount = 6,
                maxCountCap = 0,
                minScale = 1f,
                maxScale = 1f
            },
            new WeightedResourceEntry
            {
                resourceName = "Adamantite Ore (Tier 5)",
                prefab = LoadPrefab(PrefabRoot + "Adamatite.prefab"),
                resourceTier = 5,
                spawnWeight = 7f,
                minSameTypeDistance = 45f,
                minGuaranteedCount = 4,
                maxCountCap = 0,
                minScale = 1f,
                maxScale = 1f
            },
            new WeightedResourceEntry
            {
                resourceName = "Obamium Ore (Tier 6)",
                prefab = LoadPrefab(PrefabRoot + "Obamium.prefab"),
                resourceTier = 6,
                spawnWeight = 3f,
                minSameTypeDistance = 75f,
                minGuaranteedCount = 3,
                maxCountCap = 12,
                minScale = 1f,
                maxScale = 1f
            }
        };
        EditorUtility.SetDirty(profile);
        return profile;
    }

    private static ResourceTierSpawnProfileSO CreateOrUpdateRockProfile()
    {
        var profile = LoadOrCreateProfile(RockProfilePath);
        profile.entries = new[]
        {
            new WeightedResourceEntry
            {
                resourceName = "Large Boulder (SM_Rocks_05 Big)",
                prefab = LoadPrefab(PrefabRoot + "SM_Rocks_05.prefab"),
                resourceTier = 1,
                spawnWeight = 45f,
                minSameTypeDistance = 4.5f,
                minGuaranteedCount = 0,
                maxCountCap = 0,
                minScale = 1.8f,
                maxScale = 2.75f
            },
            new WeightedResourceEntry
            {
                resourceName = "Large Rock (SM_Rocks_05 Standard)",
                prefab = LoadPrefab(PrefabRoot + "SM_Rocks_05.prefab"),
                resourceTier = 1,
                spawnWeight = 25f,
                minSameTypeDistance = 3.2f,
                minGuaranteedCount = 0,
                maxCountCap = 0,
                minScale = 1.15f,
                maxScale = 1.65f
            },
            new WeightedResourceEntry
            {
                resourceName = "Medium Rock (SM_Rocks_02)",
                prefab = LoadPrefab(PrefabRoot + "SM_Rocks_02.prefab"),
                resourceTier = 1,
                spawnWeight = 30f,
                minSameTypeDistance = 3.0f,
                minGuaranteedCount = 0,
                maxCountCap = 0,
                minScale = 1.25f,
                maxScale = 2.0f
            }
        };
        EditorUtility.SetDirty(profile);
        return profile;
    }

    private static void ConfigurePickupPrefab(string prefabPath, string itemCode, string itemName, int quantity, bool resetLocalPosition)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        if (root == null)
        {
            Debug.LogError("[Phase9A] Could not load prefab: " + prefabPath);
            return;
        }

        try
        {
            if (resetLocalPosition)
                root.transform.localPosition = Vector3.zero;

            // Remove any Harvest/Mining TreeHealths and WorldSpace HP bar child so it can NEVER be hit/mined.
            foreach (var th in root.GetComponentsInChildren<TreeHealths>(true))
                UnityEngine.Object.DestroyImmediate(th, true);

            foreach (var follower in root.GetComponentsInChildren<TargetHPFollower>(true))
                UnityEngine.Object.DestroyImmediate(follower.gameObject, true);

            // Configure existing colliders as convex triggers so player walks smoothly over small pickup items.
            foreach (var col in root.GetComponentsInChildren<Collider>(true))
            {
                if (col is MeshCollider mc)
                    mc.convex = true;
                col.isTrigger = true;
                col.enabled = true;
            }

            CollectableRock pickup = root.GetComponent<CollectableRock>();
            if (pickup == null) pickup = root.AddComponent<CollectableRock>();
            pickup.enabled = true;

            SerializedObject so = new SerializedObject(pickup);
            so.FindProperty("interactDistance").floatValue = 3f;
            so.FindProperty("itemGivenName").stringValue = itemName;
            so.FindProperty("quantity").intValue = quantity;
            so.FindProperty("itemCode").stringValue = itemCode;
            so.FindProperty("autoPickupOnApproach").boolValue = true;
            so.FindProperty("autoPickupRadius").floatValue = 1.45f;
            so.FindProperty("allowInteractKeyPickup").boolValue = true;
            so.FindProperty("retryInterval").floatValue = 0.25f;
            so.FindProperty("allowLegacyKeyPickup").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Debug.Log($"[Phase9A] Configured Pickup-only prefab: {prefabPath} (itemCode='{itemCode}')");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void ConfigureMap5(
        ResourceTierSpawnProfileSO treeProfile,
        ResourceTierSpawnProfileSO oreProfile,
        ResourceTierSpawnProfileSO rockProfile)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(Map5Path);
        if (root == null)
        {
            Debug.LogError("[Phase9A] Could not load Map 5 prefab at " + Map5Path);
            return;
        }

        try
        {
            Terrain terrain = root.GetComponentInChildren<Terrain>(true);
            int groundMask = 1 << 3;   // Layer 3 = Ground
            int villageMask = 1 << 8;  // Layer 8 = Village

            // 1. Update OreManager (Tiered Probability Spawn)
            OreManager oreManager = root.GetComponentInChildren<OreManager>(true);
            if (oreManager != null)
            {
                SerializedObject oso = new SerializedObject(oreManager);
                oso.FindProperty("useTierProbabilitySpawn").boolValue = true;
                oso.FindProperty("tierSpawnProfile").objectReferenceValue = oreProfile;
                oso.FindProperty("totalOreSpawnCount").intValue = 220;
                oso.FindProperty("minOreDistance").floatValue = 6f;
                oso.FindProperty("maxSlopeAngle").floatValue = 25f;
                oso.FindProperty("checkOverlapRadius").floatValue = 2.2f;
                oso.FindProperty("crossSpawnerClearance").floatValue = 2.4f;
                oso.FindProperty("useCrossSpawnerRegistry").boolValue = true;
                oso.FindProperty("obstacleLayers").intValue = villageMask;

                // Keep fallback oreList synced with expected tier counts for Inspector readability
                SerializedProperty oreListProp = oso.FindProperty("oreList");
                if (oreListProp != null && oreListProp.isArray)
                {
                    for (int i = 0; i < oreListProp.arraySize; i++)
                    {
                        SerializedProperty elem = oreListProp.GetArrayElementAtIndex(i);
                        string oreName = elem.FindPropertyRelative("oreName")?.stringValue ?? "";
                        string lower = oreName.ToLowerInvariant();
                        SerializedProperty countProp = elem.FindPropertyRelative("spawnCount");
                        if (countProp == null) continue;
                        if (lower.Contains("coal")) countProp.intValue = 70;
                        else if (lower.Contains("iron")) countProp.intValue = 62;
                        else if (lower.Contains("gold")) countProp.intValue = 40;
                        else if (lower.Contains("mithr")) countProp.intValue = 26;
                        else if (lower.Contains("adam")) countProp.intValue = 15;
                        else if (lower.Contains("obam") || lower.Contains("oban")) countProp.intValue = 7;
                    }
                }
                oso.ApplyModifiedPropertiesWithoutUndo();
            }

            // 2. Update existing TreeSpawners (4 quadrant Tree spawners + StoneBeginning small stones)
            Transform stoneCenterRef = null;
            TreeSpawner[] spawners = root.GetComponentsInChildren<TreeSpawner>(true);
            foreach (TreeSpawner ts in spawners)
            {
                if (ts.name == "RockClusterSpawner") continue;

                string parentName = ts.transform.parent != null ? ts.transform.parent.name : "";
                SerializedObject tso = new SerializedObject(ts);

                if (ts.name == "StoneBeginning")
                {
                    stoneCenterRef = ts.centerPoint != null ? ts.centerPoint : ts.transform;
                    tso.FindProperty("numberOfTrees").intValue = 110;
                    tso.FindProperty("minTreeDistance").floatValue = 7f;
                    tso.FindProperty("obstacleLayers").intValue = villageMask;
                    tso.FindProperty("obstacleCheckRadius").floatValue = 3.5f;
                    tso.FindProperty("crossSpawnerClearance").floatValue = 1.2f;
                    tso.FindProperty("useCrossSpawnerRegistry").boolValue = true;
                    tso.FindProperty("enableLeftClickInteract").boolValue = false;
                    tso.ApplyModifiedPropertiesWithoutUndo();
                }
                else if (ts.name == "WheatSpawn")
                {
                    tso.FindProperty("minTreeDistance").floatValue = 5f;
                    tso.FindProperty("obstacleLayers").intValue = villageMask;
                    tso.FindProperty("obstacleCheckRadius").floatValue = 3.0f;
                    tso.FindProperty("crossSpawnerClearance").floatValue = 0.8f;
                    tso.FindProperty("useCrossSpawnerRegistry").boolValue = true;
                    tso.FindProperty("enableLeftClickInteract").boolValue = false;
                    tso.ApplyModifiedPropertiesWithoutUndo();
                }
                else if (parentName.StartsWith("Tree_", StringComparison.OrdinalIgnoreCase))
                {
                    // Apply unified Tiered Probability Tree Profile across all 4 forest quadrants (4 x 140 = 560 trees)
                    tso.FindProperty("tierSpawnProfile").objectReferenceValue = treeProfile;
                    tso.FindProperty("numberOfTrees").intValue = 140;
                    tso.FindProperty("applyGuaranteedCounts").boolValue = true;
                    tso.FindProperty("minTreeDistance").floatValue = 6f;
                    tso.FindProperty("maxSlopeAngle").floatValue = 30f;
                    tso.FindProperty("obstacleLayers").intValue = villageMask;
                    tso.FindProperty("obstacleCheckRadius").floatValue = 3.5f;
                    tso.FindProperty("crossSpawnerClearance").floatValue = 2.2f;
                    tso.FindProperty("useCrossSpawnerRegistry").boolValue = true;
                    tso.FindProperty("allowClusterSpawn").boolValue = false;
                    tso.FindProperty("alignSubtleSlopeTilt").boolValue = false;
                    tso.FindProperty("visibleSpawnRadius").floatValue = 190f;
                    tso.FindProperty("visibleDespawnRadius").floatValue = 220f;
                    tso.FindProperty("prewarmPerPrefab").intValue = 10;
                    tso.FindProperty("enableLeftClickInteract").boolValue = false;
                    tso.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // 3. Add/Update Large Rock & Cluster Spawner on Map 5 (reusing existing TreeSpawner architecture)
            Transform rockSpawnerTr = root.transform.Find("RockClusterSpawner");
            GameObject rockSpawnerGo;
            if (rockSpawnerTr == null)
            {
                rockSpawnerGo = new GameObject("RockClusterSpawner");
                rockSpawnerGo.transform.SetParent(root.transform, false);
                rockSpawnerGo.transform.localPosition = stoneCenterRef != null ? stoneCenterRef.localPosition : new Vector3(343f, -27f, 184f);
            }
            else
            {
                rockSpawnerGo = rockSpawnerTr.gameObject;
            }

            TreeSpawner rockSpawner = rockSpawnerGo.GetComponent<TreeSpawner>();
            if (rockSpawner == null) rockSpawner = rockSpawnerGo.AddComponent<TreeSpawner>();

            SerializedObject rso = new SerializedObject(rockSpawner);
            rso.FindProperty("terrain").objectReferenceValue = terrain;
            rso.FindProperty("centerPoint").objectReferenceValue = stoneCenterRef != null ? stoneCenterRef : rockSpawnerGo.transform;
            rso.FindProperty("spawnRadius").floatValue = 485f;
            rso.FindProperty("numberOfTrees").intValue = 140;
            rso.FindProperty("tierSpawnProfile").objectReferenceValue = rockProfile;
            rso.FindProperty("applyGuaranteedCounts").boolValue = false;
            rso.FindProperty("minTreeDistance").floatValue = 11f;
            rso.FindProperty("maxSlopeAngle").floatValue = 28f;
            rso.FindProperty("groundLayers").intValue = groundMask;
            rso.FindProperty("obstacleLayers").intValue = villageMask;
            rso.FindProperty("obstacleCheckRadius").floatValue = 4.5f;
            rso.FindProperty("spawnOffsetY").floatValue = -0.06f;
            rso.FindProperty("crossSpawnerClearance").floatValue = 1.6f;
            rso.FindProperty("useCrossSpawnerRegistry").boolValue = true;
            rso.FindProperty("allowClusterSpawn").boolValue = true;
            rso.FindProperty("clusterMinSize").intValue = 2;
            rso.FindProperty("clusterMaxSize").intValue = 4;
            rso.FindProperty("clusterSpreadRadius").floatValue = 7.5f;
            rso.FindProperty("clusterMemberMinDistance").floatValue = 2.8f;
            rso.FindProperty("alignSubtleSlopeTilt").boolValue = true;
            rso.FindProperty("playerTag").stringValue = "Player";
            rso.FindProperty("visibleSpawnRadius").floatValue = 150f;
            rso.FindProperty("visibleDespawnRadius").floatValue = 180f;
            rso.FindProperty("checkInterval").floatValue = 0.25f;
            rso.FindProperty("prewarmPerPrefab").intValue = 12;
            rso.FindProperty("enableLeftClickInteract").boolValue = false;
            rso.ApplyModifiedPropertiesWithoutUndo();

            // ChestManager on Map 5 is explicitly NEVER modified.
            PrefabUtility.SaveAsPrefabAsset(root, Map5Path);
            Debug.Log("[Phase9A] Updated Map 5.prefab spawners cleanly without touching ChestManager.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static ResourceTierSpawnProfileSO LoadOrCreateProfile(string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<ResourceTierSpawnProfileSO>(path);
        if (existing != null) return existing;
        var created = ScriptableObject.CreateInstance<ResourceTierSpawnProfileSO>();
        AssetDatabase.CreateAsset(created, path);
        return created;
    }

    private static GameObject LoadPrefab(string path)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
            Debug.LogError("[Phase9A] Missing prefab asset: " + path);
        return prefab;
    }

    private static void EnsureFolderExists(string assetPath)
    {
        string[] parts = assetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static int CountMissingScripts(GameObject root)
    {
        int missing = 0;
        foreach (Transform tr in root.GetComponentsInChildren<Transform>(true))
        {
            var comps = tr.gameObject.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
                if (comps[i] == null) missing++;
        }
        return missing;
    }
}
#endif
