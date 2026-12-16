using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class GameSmokePlayModeTests
{
    private static Type GetGameType(string name)
    {
        return Type.GetType($"{name}, Assembly-CSharp");
    }

    private static object GetSingleton(string typeName)
    {
        Type t = GetGameType(typeName);
        if (t == null) return null;

        BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        object val = null;
        FieldInfo f = t.GetField("Instance", flags) ?? t.GetField("instance", flags);
        if (f != null)
        {
            val = f.GetValue(null);
        }
        else
        {
            PropertyInfo p = t.GetProperty("Instance", flags) ?? t.GetProperty("instance", flags);
            if (p != null) val = p.GetValue(null);
        }

        if (val is UnityEngine.Object uo)
        {
            return uo != null ? val : null;
        }
        if (val != null) return val;

        UnityEngine.Object found = UnityEngine.Object.FindFirstObjectByType(t);
        return found != null ? found : null;
    }

    [UnityTest]
    public IEnumerator Game_FullEndToEndFlow_StartToBoatVictory()
    {
        AsyncOperation load = SceneManager.LoadSceneAsync("GameAfterLobby", LoadSceneMode.Single);
        Assert.IsNotNull(load, "Failed to start loading GameAfterLobby.");
        while (!load.isDone)
        {
            yield return null;
        }

        // 1. Wait for world, resources, NavMesh, and Player to initialize
        float timeout = 35f;
        float elapsed = 0f;
        object resourceMgr = null;
        object playerMove = null;
        int resourceCount = 0;

        while (elapsed < timeout)
        {
            playerMove = GetSingleton("PlayerMovement");
            resourceMgr = GetSingleton("ResourceManager");
            if (resourceMgr != null)
            {
                FieldInfo listField = resourceMgr.GetType().GetField("list", BindingFlags.Public | BindingFlags.Instance);
                if (listField != null && listField.GetValue(resourceMgr) is System.Collections.IDictionary dict)
                {
                    resourceCount = dict.Count;
                }
            }
            if (playerMove != null && resourceCount > 50)
            {
                break;
            }
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return null;
        yield return null;

        Assert.IsNotNull(playerMove, "PlayerMovement.Instance was not spawned.");
        object playerStatus = GetSingleton("PlayerStatus");
        object inventoryUi = GetSingleton("InventoryUI");
        object itemMgr = GetSingleton("ItemManager");
        object boat = GetSingleton("Boat");

        Assert.IsNotNull(playerStatus, "PlayerStatus.Instance is null.");
        Assert.IsNotNull(inventoryUi, "InventoryUI.Instance is null.");
        Assert.IsNotNull(itemMgr, "ItemManager.Instance is null.");
        Assert.IsNotNull(GetSingleton("World"), "World.Instance is null.");
        Assert.Greater(resourceCount, 50, "Expected resources/trees/ores to spawn.");

        // 2. Verify NavMesh, 1 central Village, 0 starting Guardian boss, and GrassInstancer
        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        Assert.Greater(tri.vertices.Length, 0, "NavMesh has no baked vertices.");

        Type campType = GetGameType("GenerateCamp");
        UnityEngine.Object[] camps = campType != null ? UnityEngine.Object.FindObjectsByType(campType, FindObjectsSortMode.None) : new UnityEngine.Object[0];
        Assert.AreEqual(1, camps.Length, $"Expected exactly 1 village camp, found {camps.Length}.");

        Type guardianType = GetGameType("Guardian");
        UnityEngine.Object[] guardians = guardianType != null ? UnityEngine.Object.FindObjectsByType(guardianType, FindObjectsSortMode.None) : new UnityEngine.Object[0];
        Assert.AreEqual(0, guardians.Length, "No Guardian boss should spawn automatically at game start.");

        Type grassType = GetGameType("GrassInstancer");
        UnityEngine.Object[] grassInstancers = grassType != null ? UnityEngine.Object.FindObjectsByType(grassType, FindObjectsSortMode.None) : new UnityEngine.Object[0];
        Assert.Greater(grassInstancers.Length, 0, "GrassInstancer is missing in scene.");

        // 3. Test chopping a Tree Normal -> must drop loot into ItemManager.list
        FieldInfo itemListField = itemMgr.GetType().GetField("list", BindingFlags.Public | BindingFlags.Instance);
        var itemDict = itemListField.GetValue(itemMgr) as System.Collections.IDictionary;
        int itemsBeforeChop = itemDict != null ? itemDict.Count : 0;

        Type hitableTreeType = GetGameType("HitableTree");
        UnityEngine.Object[] trees = hitableTreeType != null ? UnityEngine.Object.FindObjectsByType(hitableTreeType, FindObjectsInactive.Include, FindObjectsSortMode.None) : new UnityEngine.Object[0];
        Component targetTree = null;
        FieldInfo entityNameField = GetGameType("Hitable")?.GetField("entityName", BindingFlags.Public | BindingFlags.Instance);
        foreach (UnityEngine.Object tObj in trees)
        {
            if (tObj is Component c && entityNameField != null && (string)entityNameField.GetValue(c) == "Tree Normal")
            {
                targetTree = c;
                break;
            }
        }
        Assert.IsNotNull(targetTree, "Could not find any Tree Normal to chop.");
        targetTree.gameObject.SetActive(true);
        yield return null;

        FieldInfo hpField = GetGameType("Hitable").GetField("hp", BindingFlags.Public | BindingFlags.Instance);
        int treeHp = (int)hpField.GetValue(targetTree);
        MethodInfo hitMethod = targetTree.GetType().GetMethod("Hit", BindingFlags.Public | BindingFlags.Instance);
        hitMethod.Invoke(targetTree, new object[] { treeHp + 10, 1f, 0, targetTree.transform.position, 0 });
        yield return null;

        int itemsAfterChop = itemDict != null ? itemDict.Count : 0;
        Assert.Greater(itemsAfterChop, itemsBeforeChop, "Chopping Tree Normal did not drop any item.");

        // 4. Test Inventory drop item into world
        MethodInfo dropMethod = itemMgr.GetType().GetMethod("DropItem", BindingFlags.Public | BindingFlags.Instance);
        MethodInfo nextIdMethod = itemMgr.GetType().GetMethod("GetNextId", BindingFlags.Public | BindingFlags.Instance);
        int dropId = (int)nextIdMethod.Invoke(itemMgr, null);
        dropMethod.Invoke(itemMgr, new object[] { 0, 0, 1, dropId });
        Assert.IsTrue(itemDict.Contains(dropId), "Dropped item was not registered in ItemManager.list.");

        // 5. Test Player taking damage
        FieldInfo playerHpField = playerStatus.GetType().GetField("hp", BindingFlags.Public | BindingFlags.Instance);
        float hpBefore = (float)playerHpField.GetValue(playerStatus);
        MethodInfo dealDamage = playerStatus.GetType().GetMethod("DealDamage", BindingFlags.Public | BindingFlags.Instance);
        dealDamage.Invoke(playerStatus, new object[] { 15, 0, false, -1 });
        float hpAfter = (float)playerHpField.GetValue(playerStatus);
        Assert.Less(hpAfter, hpBefore, "Player HP did not decrease after taking damage.");

        // 6. Test Boat end-game flow (LeaveIsland)
        Assert.IsNotNull(boat, "Boat.Instance not found in scene.");
        MethodInfo leaveIsland = boat.GetType().GetMethod("LeaveIsland", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(leaveIsland, "Boat.LeaveIsland method not found.");
        leaveIsland.Invoke(boat, null);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Game_MobsBossesShrinesAndFiveGemGuardians_RuntimeTest()
    {
        AsyncOperation load = SceneManager.LoadSceneAsync("GameAfterLobby", LoadSceneMode.Single);
        Assert.IsNotNull(load, "Failed to load GameAfterLobby.");
        while (!load.isDone)
        {
            yield return null;
        }

        // Wait for world, resources, and Player to initialize
        float timeout = 35f;
        float elapsed = 0f;
        object playerMove = null;
        object mobMgr = null;
        object itemMgr = null;
        int resourceCount = 0;

        while (elapsed < timeout)
        {
            playerMove = GetSingleton("PlayerMovement");
            mobMgr = GetSingleton("MobManager");
            itemMgr = GetSingleton("ItemManager");
            object resourceMgr = GetSingleton("ResourceManager");
            if (resourceMgr != null)
            {
                FieldInfo listField = resourceMgr.GetType().GetField("list", BindingFlags.Public | BindingFlags.Instance);
                if (listField != null && listField.GetValue(resourceMgr) is System.Collections.IDictionary dict)
                {
                    resourceCount = dict.Count;
                }
            }
            if (playerMove != null && mobMgr != null && itemMgr != null && resourceCount > 50)
            {
                break;
            }
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return new WaitForSeconds(0.5f);

        Assert.IsNotNull(mobMgr, "MobManager.Instance is null.");
        Assert.IsNotNull(itemMgr, "ItemManager.Instance is null.");

        FieldInfo mobsField = mobMgr.GetType().GetField("mobs", BindingFlags.Public | BindingFlags.Instance);
        var mobsDict = mobsField.GetValue(mobMgr) as System.Collections.IDictionary;
        Assert.IsNotNull(mobsDict, "MobManager.mobs is null.");

        FieldInfo itemListField = itemMgr.GetType().GetField("list", BindingFlags.Public | BindingFlags.Instance);
        var itemDict = itemListField.GetValue(itemMgr) as System.Collections.IDictionary;
        Assert.IsNotNull(itemDict, "ItemManager.list is null.");

        // 1. Verify 0 live Guardians at start, and 5 ShrineGuardian shrines spawned on map
        Type guardianType = GetGameType("Guardian");
        UnityEngine.Object[] initialGuardians = UnityEngine.Object.FindObjectsByType(guardianType, FindObjectsSortMode.None);
        Assert.AreEqual(0, initialGuardians.Length, "No live Guardian should spawn before interacting with ShrineGuardian.");

        Type shrineGuardianType = GetGameType("ShrineGuardian");
        UnityEngine.Object[] guardianShrines = UnityEngine.Object.FindObjectsByType(shrineGuardianType, FindObjectsInactive.Include, FindObjectsSortMode.None);
        Assert.AreEqual(5, guardianShrines.Length, $"Expected 5 ShrineGuardian shrines (for 5 Gems), found {guardianShrines.Length}.");

        // 2. Test Combat Shrine (ShrineInteractable) -> spawns mobs
        Type combatShrineType = GetGameType("ShrineInteractable");
        UnityEngine.Object[] combatShrines = UnityEngine.Object.FindObjectsByType(combatShrineType, FindObjectsInactive.Include, FindObjectsSortMode.None);
        Assert.Greater(combatShrines.Length, 0, "Expected at least 1 Combat Shrine (ShrineInteractable) on map.");

        Component combatShrine = combatShrines[0] as Component;
        combatShrine.gameObject.SetActive(true);
        int mobsBeforeCombat = mobsDict.Count;
        MethodInfo combatInteract = combatShrineType.GetMethod("Interact", BindingFlags.Public | BindingFlags.Instance);
        combatInteract.Invoke(combatShrine, null);
        yield return new WaitForSeconds(0.25f);
        Assert.Greater(mobsDict.Count, mobsBeforeCombat, "Combat Shrine Interact() did not spawn any mobs.");

        // 3. Test Boss Shrine (ShrineBoss: Chief / Big Chunk / Gronk) -> explodes and spawns Boss
        Type bossShrineType = GetGameType("ShrineBoss");
        UnityEngine.Object[] bossShrines = UnityEngine.Object.FindObjectsByType(bossShrineType, FindObjectsInactive.Include, FindObjectsSortMode.None);
        Assert.Greater(bossShrines.Length, 0, "Expected at least 1 Boss Shrine (ShrineBoss) on map.");

        Component bossShrine = bossShrines[0] as Component;
        bossShrine.gameObject.SetActive(true);
        int mobsBeforeBoss = mobsDict.Count;
        MethodInfo bossInteract = bossShrineType.GetMethod("Interact", BindingFlags.Public | BindingFlags.Instance);
        bossInteract.Invoke(bossShrine, null);
        yield return new WaitForSeconds(1.55f);
        Assert.Greater(mobsDict.Count, mobsBeforeBoss, "Boss Shrine Interact() exploded but did NOT spawn its Boss.");

        // 4. Test all 5 Gem Guardian Shrines -> spawn 5 colored Guardians holding the 5 Gems
        MethodInfo guardianInteract = shrineGuardianType.GetMethod("Interact", BindingFlags.Public | BindingFlags.Instance);
        foreach (UnityEngine.Object obj in guardianShrines)
        {
            Component sg = obj as Component;
            sg.gameObject.SetActive(true);
            guardianInteract.Invoke(sg, null);
        }

        yield return new WaitForSeconds(1.7f);

        UnityEngine.Object[] spawnedGuardians = UnityEngine.Object.FindObjectsByType(guardianType, FindObjectsSortMode.None);
        Assert.AreEqual(5, spawnedGuardians.Length, $"Expected all 5 Gem Guardians to spawn, found {spawnedGuardians.Length}.");

        // Verify all 5 distinct GuardianTypes (Red=1..Pink=5) and kill 1 Guardian to verify Gem drop
        FieldInfo gTypeField = guardianType.GetField("type", BindingFlags.Public | BindingFlags.Instance);
        var distinctTypes = new System.Collections.Generic.HashSet<int>();
        Component firstGuardian = null;
        foreach (UnityEngine.Object gObj in spawnedGuardians)
        {
            if (gObj is Component gc)
            {
                int tVal = Convert.ToInt32(gTypeField.GetValue(gc));
                distinctTypes.Add(tVal);
                if (firstGuardian == null) firstGuardian = gc;
            }
        }
        Assert.AreEqual(5, distinctTypes.Count, "Expected 5 distinct colored Guardians (Red, Yellow, Green, Blue, Pink).");

        // Kill first Guardian via HitableMob.Hit (looping to respect defense & maxFractionHit) -> must drop Gem/loot
        int itemsBeforeGuardianKill = itemDict.Count;
        Component gHitable = firstGuardian.GetComponentInChildren(GetGameType("Hitable"));
        Assert.IsNotNull(gHitable, "Spawned Guardian is missing Hitable component.");
        FieldInfo gHpField = GetGameType("Hitable").GetField("hp", BindingFlags.Public | BindingFlags.Instance);
        MethodInfo gHitMethod = gHitable.GetType().GetMethod("Hit", BindingFlags.Public | BindingFlags.Instance);
        for (int hitIdx = 0; hitIdx < 30 && gHitable != null && (int)gHpField.GetValue(gHitable) > 0; hitIdx++)
        {
            int curHp = (int)gHpField.GetValue(gHitable);
            gHitMethod.Invoke(gHitable, new object[] { Mathf.Max(curHp, 500), 100f, 0, firstGuardian.transform.position, 0 });
        }
        yield return null;

        Assert.Greater(itemDict.Count, itemsBeforeGuardianKill, "Killing a Gem Guardian did not drop its Gem/loot into ItemManager.list.");
    }

    [UnityTest]
    public IEnumerator Game_BoatRepairToDragonBossVictory_EndGameTest()
    {
        AsyncOperation load = SceneManager.LoadSceneAsync("GameAfterLobby", LoadSceneMode.Single);
        Assert.IsNotNull(load, "Failed to load GameAfterLobby.");
        while (!load.isDone)
        {
            yield return null;
        }

        // 1. Wait for world, Boat, and Player to initialize
        float timeout = 35f;
        float elapsed = 0f;
        object boat = null;
        object playerMove = null;
        object gameMgr = null;

        while (elapsed < timeout)
        {
            boat = GetSingleton("Boat");
            playerMove = GetSingleton("PlayerMovement");
            gameMgr = GetSingleton("GameManager");
            if (boat != null && playerMove != null && gameMgr != null)
            {
                break;
            }
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return new WaitForSeconds(0.5f);

        Assert.IsNotNull(boat, "Boat.Instance not found in scene.");
        Assert.IsNotNull(playerMove, "PlayerMovement.Instance not found.");
        Assert.IsNotNull(gameMgr, "GameManager.instance not found.");

        Type boatType = boat.GetType();

        // 2. Repair EVERY RepairInteract part on the Boat (including wood holes & 5 gem sockets)
        FieldInfo repairsField = boatType.GetField("repairs", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(repairsField, "Boat.repairs field not found.");
        Component[] repairs = repairsField.GetValue(boat) as Component[];
        Assert.IsNotNull(repairs, "Boat.repairs array is null.");
        Assert.Greater(repairs.Length, 0, "Expected Boat to have repairable parts.");

        MethodInfo repairAllExec = GetGameType("RepairInteract").GetMethod("AllExecute", BindingFlags.Public | BindingFlags.Instance);
        foreach (Component r in repairs)
        {
            if (r != null)
            {
                repairAllExec.Invoke(r, null);
            }
        }
        // Destroy(this) on RepairInteract runs at end of frame
        yield return null;
        yield return null;

        MethodInfo checkRepaired = boatType.GetMethod("CheckBoatFullyRepaired", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsTrue((bool)checkRepaired.Invoke(boat, null), "Boat should report fully repaired after repairing all parts.");

        // 3. Trigger Boat SlowUpdate -> steering wheel (FinishGameInteract) must activate
        MethodInfo slowUpdate = boatType.GetMethod("SlowUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
        slowUpdate.Invoke(boat, null);
        yield return null;

        FieldInfo wheelField = boatType.GetField("wheel", BindingFlags.Public | BindingFlags.Instance);
        GameObject wheelGo = wheelField.GetValue(boat) as GameObject;
        Assert.IsNotNull(wheelGo, "Boat.wheel is null.");
        Assert.IsTrue(wheelGo.activeSelf, "Boat steering wheel did not activate after full repair.");

        Component finishInteract = wheelGo.GetComponent(GetGameType("FinishGameInteract"));
        Assert.IsNotNull(finishInteract, "FinishGameInteract was not added to Boat wheel.");

        // 4. Register local player on CountPlayersOnBoat and interact with wheel -> LeaveIsland
        FieldInfo countPlayersField = boatType.GetField("countPlayers", BindingFlags.Public | BindingFlags.Instance);
        object countPlayersObj = countPlayersField.GetValue(boat);
        Assert.IsNotNull(countPlayersObj, "Boat.countPlayers is null.");
        FieldInfo playersListField = countPlayersObj.GetType().GetField("players", BindingFlags.Public | BindingFlags.Instance);
        var playersList = playersListField.GetValue(countPlayersObj) as System.Collections.IList;
        Component pmComp = ((Component)playerMove).GetComponent(GetGameType("PlayerManager"))
            ?? (UnityEngine.Object.FindFirstObjectByType(GetGameType("PlayerManager")) as Component);
        Assert.IsNotNull(pmComp, "PlayerManager not found for CountPlayersOnBoat.");
        if (!playersList.Contains(pmComp))
        {
            playersList.Add(pmComp);
        }

        MethodInfo wheelInteractMethod = finishInteract.GetType().GetMethod("Interact", BindingFlags.Public | BindingFlags.Instance);
        wheelInteractMethod.Invoke(finishInteract, null);
        yield return null;

        FieldInfo statusField = boatType.GetField("status", BindingFlags.Public | BindingFlags.Instance);
        Assert.AreEqual(3, Convert.ToInt32(statusField.GetValue(boat)), "Boat.status did not transition to LeftIsland (3).");

        // 5. Fast-forward ocean rise past y > 85f and call MoveBoat -> Bob the Dragon must spawn ALIVE
        object worldObj = GetSingleton("World");
        if (worldObj != null)
        {
            FieldInfo waterField = worldObj.GetType().GetField("water", BindingFlags.Public | BindingFlags.Instance);
            Transform waterTr = waterField != null ? waterField.GetValue(worldObj) as Transform : null;
            if (waterTr != null)
            {
                waterTr.position = new Vector3(waterTr.position.x, 86f, waterTr.position.z);
            }
        }
        FieldInfo fallbackWaterField = boatType.GetField("fallbackWaterY", BindingFlags.NonPublic | BindingFlags.Instance);
        if (fallbackWaterField != null)
        {
            fallbackWaterField.SetValue(boat, 86f);
        }

        MethodInfo moveBoatMethod = boatType.GetMethod("MoveBoat", BindingFlags.NonPublic | BindingFlags.Instance);
        moveBoatMethod.Invoke(boat, null);
        yield return null;
        yield return null;

        Type dragonType = GetGameType("Dragon");
        Component dragon = UnityEngine.Object.FindFirstObjectByType(dragonType) as Component;
        Assert.IsNotNull(dragon, "Bob the Dragon did NOT spawn after Boat finished sailing (y > 85)!");

        Component dragonHitable = dragon.GetComponent(GetGameType("Hitable"));
        Assert.IsNotNull(dragonHitable, "Bob the Dragon is missing Hitable component.");
        FieldInfo dragonHpField = GetGameType("Hitable").GetField("hp", BindingFlags.Public | BindingFlags.Instance);
        int dragonHp = (int)dragonHpField.GetValue(dragonHitable);
        Assert.Greater(dragonHp, 0, "Bob the Dragon spawned with 0 HP (killed himself immediately on spawn!).");

        // 6. Defeat Bob the Dragon -> triggers Victory (winnerId == -3) & GameoverUI displays "Victory!"
        MethodInfo dragonHitMethod = dragonHitable.GetType().GetMethod("Hit", BindingFlags.Public | BindingFlags.Instance);
        for (int i = 0; i < 100 && dragonHitable != null && (int)dragonHpField.GetValue(dragonHitable) > 0; i++)
        {
            int curHp = (int)dragonHpField.GetValue(dragonHitable);
            dragonHitMethod.Invoke(dragonHitable, new object[] { Mathf.Max(curHp, 1000), 100f, 0, dragon.transform.position, 0 });
        }
        yield return null;
        yield return null;

        FieldInfo winnerIdField = gameMgr.GetType().GetField("winnerId", BindingFlags.Public | BindingFlags.Instance);
        Assert.AreEqual(-3, (int)winnerIdField.GetValue(gameMgr), "Defeating Bob the Dragon did not set GameManager.winnerId to -3 (Victory).");

        // Trigger ShowEndScreen immediately instead of waiting 8 real seconds
        MethodInfo showEndScreen = gameMgr.GetType().GetMethod("ShowEndScreen", BindingFlags.NonPublic | BindingFlags.Instance);
        showEndScreen.Invoke(gameMgr, null);
        yield return null;

        FieldInfo gameoverUiField = gameMgr.GetType().GetField("gameoverUi", BindingFlags.Public | BindingFlags.Instance);
        GameObject gameoverUiGo = gameoverUiField.GetValue(gameMgr) as GameObject;
        Assert.IsNotNull(gameoverUiGo, "GameManager.gameoverUi is null.");
        Assert.IsTrue(gameoverUiGo.activeSelf, "GameoverUI did not activate on Victory.");

        Component gameoverUiComp = gameoverUiGo.GetComponent(GetGameType("GameoverUI"));
        Assert.IsNotNull(gameoverUiComp, "GameoverUI component missing on gameoverUi GameObject.");
        FieldInfo headerField = gameoverUiComp.GetType().GetField("header", BindingFlags.Public | BindingFlags.Instance);
        object headerTmp = headerField.GetValue(gameoverUiComp);
        Assert.IsNotNull(headerTmp, "GameoverUI.header TMP is null.");
        PropertyInfo textProp = headerTmp.GetType().GetProperty("text", BindingFlags.Public | BindingFlags.Instance);
        string headerText = (string)textProp.GetValue(headerTmp);
        Assert.AreEqual("Victory!", headerText, $"Expected GameoverUI header 'Victory!', got '{headerText}'.");
    }

    [UnityTest]
    public IEnumerator Game_FurnaceCauldronBuildChestsAndTrader_RuntimeTest()
    {
        AsyncOperation load = SceneManager.LoadSceneAsync("GameAfterLobby", LoadSceneMode.Single);
        Assert.IsNotNull(load, "Failed to load GameAfterLobby.");
        while (!load.isDone)
        {
            yield return null;
        }

        float timeout = 35f;
        float elapsed = 0f;
        object playerMove = null;
        object itemMgr = null;
        object chestMgr = null;
        object buildMgr = null;
        int resourceCount = 0;
        while (elapsed < timeout)
        {
            playerMove = GetSingleton("PlayerMovement");
            itemMgr = GetSingleton("ItemManager");
            chestMgr = GetSingleton("ChestManager");
            buildMgr = GetSingleton("BuildManager");
            object rm = GetSingleton("ResourceManager");
            if (rm != null)
            {
                FieldInfo lf = rm.GetType().GetField("list", BindingFlags.Public | BindingFlags.Instance);
                if (lf != null && lf.GetValue(rm) is System.Collections.IDictionary d)
                {
                    resourceCount = d.Count;
                }
            }
            if (playerMove != null && itemMgr != null && chestMgr != null && buildMgr != null && resourceCount > 50)
            {
                break;
            }
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
        yield return null;

        Assert.IsNotNull(playerMove, "PlayerMovement not initialized.");
        Assert.IsNotNull(itemMgr, "ItemManager not initialized.");
        Assert.IsNotNull(chestMgr, "ChestManager not initialized.");
        Assert.IsNotNull(buildMgr, "BuildManager not initialized.");

        Type itemMgrType = itemMgr.GetType();
        MethodInfo getItemByName = itemMgrType.GetMethod("GetItemByName", BindingFlags.Public | BindingFlags.Instance);
        Type clientSendType = GetGameType("ClientSend");
        MethodInfo requestBuild = clientSendType.GetMethod("RequestBuild", BindingFlags.Public | BindingFlags.Static);
        MethodInfo chestUpdate = clientSendType.GetMethod("ChestUpdate", BindingFlags.Public | BindingFlags.Static);
        MethodInfo requestChest = clientSendType.GetMethod("RequestChest", BindingFlags.Public | BindingFlags.Static);

        Vector3 basePos = ((Component)playerMove).transform.position + Vector3.forward * 4f;

        // 1. Build Furnace, Cauldron, Chest, Wood Wall via ClientSend.RequestBuild
        string[] buildNames = { "Furnace", "Cauldron", "Chest", "Wood Wall" };
        object resourceMgr = GetSingleton("ResourceManager");
        FieldInfo buildsField = resourceMgr.GetType().GetField("builds", BindingFlags.Public | BindingFlags.Instance);
        var buildsDict = buildsField.GetValue(resourceMgr) as System.Collections.IDictionary;
        int buildsBefore = buildsDict.Count;

        for (int i = 0; i < buildNames.Length; i++)
        {
            object bItem = getItemByName.Invoke(itemMgr, new object[] { buildNames[i] });
            Assert.IsNotNull(bItem, $"Buildable item '{buildNames[i]}' not found in ItemManager.");
            int itemId = (int)bItem.GetType().GetField("id").GetValue(bItem);
            requestBuild.Invoke(null, new object[] { itemId, basePos + Vector3.right * (i * 3.5f), 0 });
        }
        yield return null;
        yield return null;

        Assert.GreaterOrEqual(buildsDict.Count, buildsBefore + 4, "Not all 4 built structures registered in ResourceManager.builds.");

        // 2. Furnace smelting: Coal (fuel) + Iron ore -> Iron bar
        Type furnaceType = GetGameType("FurnaceSync");
        Component furnace = UnityEngine.Object.FindFirstObjectByType(furnaceType) as Component;
        Assert.IsNotNull(furnace, "Built FurnaceSync not found in scene.");
        int furnaceId = (int)furnaceType.GetProperty("id", BindingFlags.Public | BindingFlags.Instance).GetValue(furnace);

        object coalItem = getItemByName.Invoke(itemMgr, new object[] { "Coal" });
        object ironOreItem = getItemByName.Invoke(itemMgr, new object[] { "Iron Ore" });
        Assert.IsNotNull(coalItem, "Coal item not found.");
        Assert.IsNotNull(ironOreItem, "Iron Ore item not found.");
        int coalId = (int)coalItem.GetType().GetField("id").GetValue(coalItem);
        int ironOreId = (int)ironOreItem.GetType().GetField("id").GetValue(ironOreItem);

        chestUpdate.Invoke(null, new object[] { furnaceId, 0, coalId, 5 });
        chestUpdate.Invoke(null, new object[] { furnaceId, 1, ironOreId, 3 });
        yield return null;

        MethodInfo furnaceCanProcess = furnaceType.GetMethod("CanProcess", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsTrue((bool)furnaceCanProcess.Invoke(furnace, null), "FurnaceSync.CanProcess() returned false with Coal + Iron ore.");

        MethodInfo furnaceProcess = furnaceType.GetMethod("ProcessItem", BindingFlags.Public | BindingFlags.Instance);
        furnaceProcess.Invoke(furnace, null);
        yield return null;

        Array furnaceCells = furnaceType.GetField("cells", BindingFlags.Public | BindingFlags.Instance).GetValue(furnace) as Array;
        object smeltedResult = furnaceCells.GetValue(2);
        Assert.IsNotNull(smeltedResult, "FurnaceSync did not produce smelted output in cells[2].");
        string smeltedName = (string)smeltedResult.GetType().GetField("name").GetValue(smeltedResult);
        int smeltedAmount = (int)smeltedResult.GetType().GetField("amount").GetValue(smeltedResult);
        Assert.AreEqual("Iron bar", smeltedName, $"Expected 'Iron bar' from Furnace, got '{smeltedName}'.");
        Assert.GreaterOrEqual(smeltedAmount, 1, "Smelted Iron bar amount should be >= 1.");

        // 3. Cauldron cooking: Coal + valid recipe ingredients -> cooked food in cells[5]
        Type cauldronType = GetGameType("CauldronSync");
        Component cauldron = UnityEngine.Object.FindFirstObjectByType(cauldronType) as Component;
        Assert.IsNotNull(cauldron, "Built CauldronSync not found in scene.");
        int cauldronId = (int)cauldronType.GetProperty("id", BindingFlags.Public | BindingFlags.Instance).GetValue(cauldron);

        object cauldronUi = GetSingleton("CauldronUI");
        Assert.IsNotNull(cauldronUi, "CauldronUI.Instance is null.");
        Array processableFood = cauldronUi.GetType().GetField("processableFood", BindingFlags.Public | BindingFlags.Instance).GetValue(cauldronUi) as Array;
        Assert.IsNotNull(processableFood, "CauldronUI.processableFood is null.");

        object chosenRecipe = null;
        foreach (object food in processableFood)
        {
            if (food == null) continue;
            Array reqs = food.GetType().GetField("requirements").GetValue(food) as Array;
            if (reqs != null && reqs.Length > 0 && reqs.Length <= 4)
            {
                bool allValid = true;
                foreach (object r in reqs)
                {
                    if (r.GetType().GetField("item").GetValue(r) == null) allValid = false;
                }
                if (allValid)
                {
                    chosenRecipe = food;
                    break;
                }
            }
        }
        Assert.IsNotNull(chosenRecipe, "No valid cookable recipe found in CauldronUI.processableFood.");
        string expectedFoodName = (string)chosenRecipe.GetType().GetField("name").GetValue(chosenRecipe);

        chestUpdate.Invoke(null, new object[] { cauldronId, 0, coalId, 5 });
        Array chosenReqs = chosenRecipe.GetType().GetField("requirements").GetValue(chosenRecipe) as Array;
        for (int i = 0; i < chosenReqs.Length; i++)
        {
            object req = chosenReqs.GetValue(i);
            object reqItem = req.GetType().GetField("item").GetValue(req);
            int reqAmt = (int)req.GetType().GetField("amount").GetValue(req);
            int reqId = (int)reqItem.GetType().GetField("id").GetValue(reqItem);
            chestUpdate.Invoke(null, new object[] { cauldronId, i + 1, reqId, Mathf.Max(reqAmt, 2) });
        }
        yield return null;

        MethodInfo cauldronCanProcess = cauldronType.GetMethod("CanProcess", BindingFlags.Public | BindingFlags.Instance);
        object canCookResult = cauldronCanProcess.Invoke(cauldron, null);
        Assert.IsNotNull(canCookResult, $"CauldronSync.CanProcess() returned null for recipe '{expectedFoodName}'.");

        MethodInfo cauldronProcess = cauldronType.GetMethod("ProcessItem", BindingFlags.Public | BindingFlags.Instance);
        cauldronProcess.Invoke(cauldron, null);
        yield return null;

        Array cauldronCells = cauldronType.GetField("cells", BindingFlags.Public | BindingFlags.Instance).GetValue(cauldron) as Array;
        object cookedResult = cauldronCells.GetValue(5);
        Assert.IsNotNull(cookedResult, "CauldronSync did not produce cooked food in cells[5].");
        string cookedName = (string)cookedResult.GetType().GetField("name").GetValue(cookedResult);
        Assert.AreEqual(expectedFoodName, cookedName, $"Expected '{expectedFoodName}' from Cauldron, got '{cookedName}'.");

        // 4. Open & Close Chest + Open Powerup Chest (LootContainerInteract)
        Type chestType = GetGameType("Chest");
        UnityEngine.Object[] allChests = UnityEngine.Object.FindObjectsByType(chestType, FindObjectsSortMode.None);
        Component plainChest = null;
        foreach (Component c in allChests)
        {
            if (c.GetType() == chestType)
            {
                plainChest = c;
                break;
            }
        }
        Assert.IsNotNull(plainChest, "No standard Chest found in scene.");
        int plainChestId = (int)chestType.GetProperty("id", BindingFlags.Public | BindingFlags.Instance).GetValue(plainChest);
        requestChest.Invoke(null, new object[] { plainChestId, true });
        yield return null;
        object otherInput = GetSingleton("OtherInput");
        Assert.AreEqual(plainChest, otherInput.GetType().GetField("currentChest").GetValue(otherInput), "Opening Chest did not set OtherInput.currentChest.");
        requestChest.Invoke(null, new object[] { plainChestId, false });
        yield return null;

        // Give player 5000 Coins for Powerup Chest & Village Trader
        object invUi = GetSingleton("InventoryUI");
        MethodInfo addItemMethod = invUi.GetType().GetMethod("AddItemToInventory", BindingFlags.Public | BindingFlags.Instance);
        MethodInfo getMoneyMethod = invUi.GetType().GetMethod("GetMoney", BindingFlags.Public | BindingFlags.Instance);
        object coinAsset = getItemByName.Invoke(itemMgr, new object[] { "Coin" });
        Assert.IsNotNull(coinAsset, "Coin item not found in ItemManager.");
        object coinStack = UnityEngine.Object.Instantiate((UnityEngine.Object)coinAsset);
        coinStack.GetType().GetField("amount").SetValue(coinStack, 5000);
        addItemMethod.Invoke(invUi, new object[] { coinStack });
        yield return null;
        Assert.GreaterOrEqual((int)getMoneyMethod.Invoke(invUi, null), 5000, "Failed to add Coins to inventory.");

        Type lootChestType = GetGameType("LootContainerInteract");
        Component powerupChest = UnityEngine.Object.FindFirstObjectByType(lootChestType) as Component;
        if (powerupChest != null)
        {
            FieldInfo itemListField = itemMgrType.GetField("list", BindingFlags.Public | BindingFlags.Instance);
            int itemsBeforePowerup = (itemListField.GetValue(itemMgr) as System.Collections.IDictionary).Count;
            lootChestType.GetMethod("Interact", BindingFlags.Public | BindingFlags.Instance).Invoke(powerupChest, null);
            yield return null;
            int itemsAfterPowerup = (itemListField.GetValue(itemMgr) as System.Collections.IDictionary).Count;
            Assert.Greater(itemsAfterPowerup, itemsBeforePowerup, "Opening Powerup chest did not drop a Powerup item.");
        }

        // 5. Village Trader: Open TraderUI, verify trades, Buy and Sell with Coins
        Type traderInteractType = GetGameType("TraderInteract");
        UnityEngine.Object[] traders = UnityEngine.Object.FindObjectsByType(traderInteractType, FindObjectsSortMode.None);
        Assert.Greater(traders.Length, 0, "No Village TraderInteract found in central village.");

        Component activeTrader = null;
        foreach (Component tr in traders)
        {
            var buyList = traderInteractType.GetField("buy", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(tr) as System.Collections.IList;
            var sellList = traderInteractType.GetField("sell", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(tr) as System.Collections.IList;
            if (buyList != null && buyList.Count > 0 && sellList != null && sellList.Count > 0)
            {
                activeTrader = tr;
                break;
            }
        }
        Assert.IsNotNull(activeTrader, "Village Traders had no generated buy/sell trades.");

        traderInteractType.GetMethod("Interact", BindingFlags.Public | BindingFlags.Instance).Invoke(activeTrader, null);
        yield return null;

        object traderUi = GetSingleton("TraderUI");
        Assert.IsNotNull(traderUi, "TraderUI.Instance is null.");
        GameObject traderRoot = traderUi.GetType().GetField("root", BindingFlags.Public | BindingFlags.Instance).GetValue(traderUi) as GameObject;
        Assert.IsTrue(traderRoot != null && traderRoot.activeSelf, "TraderUI did not open on TraderInteract.Interact().");

        Transform listParent = traderUi.GetType().GetField("listParent", BindingFlags.Public | BindingFlags.Instance).GetValue(traderUi) as Transform;
        Assert.Greater(listParent.childCount, 0, "TraderUI Buy list is empty.");

        // Execute Buy on first TradeUi
        Type tradeUiType = GetGameType("TradeUi");
        Component firstBuyUi = listParent.GetChild(0).GetComponent(tradeUiType);
        Assert.IsNotNull(firstBuyUi, "First TraderUI child is missing TradeUi component.");
        int coinsBeforeBuy = (int)getMoneyMethod.Invoke(invUi, null);
        tradeUiType.GetMethod("BuySell", BindingFlags.Public | BindingFlags.Instance).Invoke(firstBuyUi, null);
        yield return null;
        int coinsAfterBuy = (int)getMoneyMethod.Invoke(invUi, null);
        Assert.Less(coinsAfterBuy, coinsBeforeBuy, "Buying from Village Trader did not deduct Coins.");

        // Switch to Sell tab, give required item, and Sell for Coins
        traderUi.GetType().GetMethod("OpenSell", BindingFlags.Public | BindingFlags.Instance).Invoke(traderUi, null);
        yield return null;
        Assert.Greater(listParent.childCount, 0, "TraderUI Sell list is empty.");
        Component firstSellUi = listParent.GetChild(0).GetComponent(tradeUiType);
        object sellTradeObj = tradeUiType.GetField("trade", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(firstSellUi);
        object sellItemAsset = sellTradeObj.GetType().GetField("item").GetValue(sellTradeObj);
        int sellAmount = (int)sellTradeObj.GetType().GetField("amount").GetValue(sellTradeObj);
        object sellStack = UnityEngine.Object.Instantiate((UnityEngine.Object)sellItemAsset);
        sellStack.GetType().GetField("amount").SetValue(sellStack, sellAmount);
        addItemMethod.Invoke(invUi, new object[] { sellStack });
        yield return null;

        int coinsBeforeSell = (int)getMoneyMethod.Invoke(invUi, null);
        tradeUiType.GetMethod("BuySell", BindingFlags.Public | BindingFlags.Instance).Invoke(firstSellUi, null);
        yield return null;
        int coinsAfterSell = (int)getMoneyMethod.Invoke(invUi, null);
        Assert.Greater(coinsAfterSell, coinsBeforeSell, "Selling to Village Trader did not award Coins.");

        traderUi.GetType().GetMethod("Hide", BindingFlags.Public | BindingFlags.Instance).Invoke(traderUi, null);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Game_MenuSettingsDeathAndReturnToMenuLoop_RuntimeTest()
    {
        // 1. Load Menu scene and verify MenuUI, Settings, KeyListener, and persistent singletons
        AsyncOperation loadMenu1 = SceneManager.LoadSceneAsync("Menu", LoadSceneMode.Single);
        Assert.IsNotNull(loadMenu1, "Failed to load Menu scene.");
        while (!loadMenu1.isDone)
        {
            yield return null;
        }
        yield return null;
        yield return null;

        Component menuUi = UnityEngine.Object.FindFirstObjectByType(GetGameType("MenuUI")) as Component;
        Assert.IsNotNull(menuUi, "MenuUI not found in Menu scene.");
        Assert.IsNotNull(GetSingleton("KeyListener"), "KeyListener.Instance is null in Menu scene (Controls rebinding broken).");
        Assert.IsNotNull(GetSingleton("CurrentSettings"), "CurrentSettings.Instance is null in Menu scene.");
        Assert.IsNotNull(GetSingleton("SaveManager"), "SaveManager.Instance is null in Menu scene.");
        Assert.IsNotNull(GetSingleton("ItemManager"), "ItemManager.Instance is null in Menu scene.");
        Assert.IsNotNull(GetSingleton("NetworkController"), "NetworkController.Instance is null in Menu scene.");

        // 2. Start Game #1 from Menu -> GameAfterLobby
        menuUi.GetType().GetMethod("StartGame", BindingFlags.Public | BindingFlags.Instance).Invoke(menuUi, null);

        float timeout = 35f;
        float elapsed = 0f;
        while (elapsed < timeout && SceneManager.GetActiveScene().name != "GameAfterLobby")
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        Assert.AreEqual("GameAfterLobby", SceneManager.GetActiveScene().name, "MenuUI.StartGame() did not load GameAfterLobby.");

        elapsed = 0f;
        object playerStatus = null;
        object gameMgr = null;
        while (elapsed < timeout)
        {
            playerStatus = GetSingleton("PlayerStatus");
            gameMgr = GetSingleton("GameManager");
            if (playerStatus != null && gameMgr != null && GetSingleton("PlayerMovement") != null)
            {
                break;
            }
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
        yield return null;

        Assert.IsNotNull(playerStatus, "PlayerStatus did not spawn in Game #1.");
        MethodInfo isDeadMethod = playerStatus.GetType().GetMethod("IsPlayerDead", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsFalse((bool)isDeadMethod.Invoke(playerStatus, null), "Player should start alive in Game #1.");

        // 3. Kill player -> verify GameManager sets winnerId == -2 and GameoverUI displays "Defeat.."
        MethodInfo dealDamage = playerStatus.GetType().GetMethod("DealDamage", BindingFlags.Public | BindingFlags.Instance);
        dealDamage.Invoke(playerStatus, new object[] { 99999, 0, true, 0 });
        yield return null;
        yield return null;

        Assert.IsTrue((bool)isDeadMethod.Invoke(playerStatus, null), "Player did not die after lethal damage.");
        int winnerId = (int)gameMgr.GetType().GetField("winnerId", BindingFlags.Public | BindingFlags.Instance).GetValue(gameMgr);
        Assert.AreEqual(-2, winnerId, $"Expected winnerId == -2 (Defeat) on player death, got {winnerId}.");

        gameMgr.GetType().GetMethod("ShowEndScreen", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(gameMgr, null);
        yield return null;

        GameObject gameoverUiGo = gameMgr.GetType().GetField("gameoverUi", BindingFlags.Public | BindingFlags.Instance).GetValue(gameMgr) as GameObject;
        Assert.IsTrue(gameoverUiGo != null && gameoverUiGo.activeSelf, "GameoverUI did not activate on player death.");
        Component gameoverComp = gameoverUiGo.GetComponent(GetGameType("GameoverUI"));
        object headerTmp = gameoverComp.GetType().GetField("header", BindingFlags.Public | BindingFlags.Instance).GetValue(gameoverComp);
        string headerText = (string)headerTmp.GetType().GetProperty("text", BindingFlags.Public | BindingFlags.Instance).GetValue(headerTmp);
        Assert.AreEqual("Defeat..", headerText, $"Expected GameoverUI header 'Defeat..', got '{headerText}'.");

        // 4. Return to Menu -> wait frames for duplicate DONTDESTROY destruction -> verify ALL singletons survive!
        gameMgr.GetType().GetMethod("ReturnToMenu", BindingFlags.Public | BindingFlags.Instance).Invoke(gameMgr, null);
        elapsed = 0f;
        while (elapsed < timeout && SceneManager.GetActiveScene().name != "Menu")
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        Assert.AreEqual("Menu", SceneManager.GetActiveScene().name, "ReturnToMenu() did not load Menu scene.");
        yield return null;
        yield return null;
        yield return null;

        // Critical check: Unity Object null check (catches destroyed singletons!)
        UnityEngine.Object itemMgrObj = GetSingleton("ItemManager") as UnityEngine.Object;
        UnityEngine.Object settingsObj = GetSingleton("CurrentSettings") as UnityEngine.Object;
        UnityEngine.Object saveMgrObj = GetSingleton("SaveManager") as UnityEngine.Object;
        UnityEngine.Object netCtrlObj = GetSingleton("NetworkController") as UnityEngine.Object;
        UnityEngine.Object localClientObj = GetSingleton("LocalClient") as UnityEngine.Object;
        UnityEngine.Object achMgrObj = GetSingleton("AchievementManager") as UnityEngine.Object;

        Assert.IsTrue(itemMgrObj != null, "ItemManager.Instance was DESTROYED after returning to Menu!");
        Assert.IsTrue(settingsObj != null, "CurrentSettings.Instance was DESTROYED after returning to Menu!");
        Assert.IsTrue(saveMgrObj != null, "SaveManager.Instance was DESTROYED after returning to Menu!");
        Assert.IsTrue(netCtrlObj != null, "NetworkController.Instance was DESTROYED after returning to Menu!");
        Assert.IsTrue(localClientObj != null, "LocalClient.instance was DESTROYED after returning to Menu!");
        Assert.IsTrue(achMgrObj != null, "AchievementManager.Instance was DESTROYED after returning to Menu!");

        var allItemsDict = itemMgrObj.GetType().GetField("allItems", BindingFlags.Public | BindingFlags.Instance).GetValue(itemMgrObj) as System.Collections.IDictionary;
        Assert.Greater(allItemsDict.Count, 100, "ItemManager.allItems lost its items after returning to Menu.");

        // 5. Start Game #2 cleanly from Menu -> verify Player spawns ALIVE!
        Component menuUi2 = UnityEngine.Object.FindFirstObjectByType(GetGameType("MenuUI")) as Component;
        Assert.IsNotNull(menuUi2, "MenuUI missing after returning to Menu.");
        menuUi2.GetType().GetMethod("StartGame", BindingFlags.Public | BindingFlags.Instance).Invoke(menuUi2, null);

        elapsed = 0f;
        while (elapsed < timeout && SceneManager.GetActiveScene().name != "GameAfterLobby")
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        Assert.AreEqual("GameAfterLobby", SceneManager.GetActiveScene().name, "Failed to start Game #2 from Menu.");

        elapsed = 0f;
        object playerStatus2 = null;
        while (elapsed < timeout)
        {
            playerStatus2 = GetSingleton("PlayerStatus");
            if (playerStatus2 != null && GetSingleton("PlayerMovement") != null)
            {
                break;
            }
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
        yield return null;

        Assert.IsNotNull(playerStatus2, "PlayerStatus did not spawn in Game #2.");
        Assert.IsFalse((bool)isDeadMethod.Invoke(playerStatus2, null), "Player started DEAD in Game #2 (stale dead state from Game #1!).");
        Assert.IsTrue((GetSingleton("ItemManager") as UnityEngine.Object) != null, "ItemManager.Instance became null in Game #2.");
    }
}
