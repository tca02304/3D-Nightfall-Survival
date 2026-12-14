#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text;
using Nightfall.Crafting;
using Nightfall.Stats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class TaskA_Validator
{
    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string FurnacePanelPrefabPath = "Assets/ManhInGame/Prefabs/FurnacePanel.prefab";
    private const string FurnaceWorldPrefabPath = "Assets/ManhInGame/Resources/WorldItems/Furnace.prefab";
    private const string ItemCatalogPath = "Assets/ManhInGame/ScriptableObjects/Items/ItemCatalog.asset";
    private const string SplashScenePath = "Assets/Hoanng/SPLASH/SPLASH.unity";

    [MenuItem("Tools/Nightfall/Validate Task A")]
    public static void RunAll()
    {
        int passed = 0;
        int failed = 0;
        var sb = new StringBuilder();
        sb.AppendLine("=== TASK A AUTOMATED VALIDATION ===");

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
            ValidateHeldItemAndCamera(Assert);
            ValidateFurnacePanelPrefab(Assert);
            ValidateRuntimeSystemsInIsolatedScene(Assert);
        }
        catch (Exception ex)
        {
            failed++;
            sb.AppendLine($"[FAIL] Unhandled exception: {ex}");
        }
        finally
        {
            UIDragGhost.DestroyOverlay();
        }

        sb.AppendLine($"=== SUMMARY: {passed} PASSED, {failed} FAILED ===");
        string report = sb.ToString();
        Debug.Log(report);

        string outPath = Path.Combine(Application.dataPath, "..", "Temp", "TaskA_ValidationReport.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
        File.WriteAllText(outPath, report);

        if (Application.isBatchMode)
            EditorApplication.Exit(failed == 0 ? 0 : 1);
    }

    private static void ValidateHeldItemAndCamera(Action<bool, string, string> Assert)
    {
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert(playerPrefab != null, "1.1 Player.prefab loaded", "");
        if (playerPrefab == null) return;

        var held = playerPrefab.GetComponent<HeldItemController>();
        Assert(held != null, "1.2 HeldItemController present on Player.prefab", "");
        if (held != null)
        {
            var so = new SerializedObject(held);
            int posesCount = so.FindProperty("poses").arraySize;
            int worldPosesCount = so.FindProperty("worldPoses").arraySize;
            int swingProfilesCount = so.FindProperty("swingProfiles").arraySize;
            Assert(posesCount == 0 && worldPosesCount == 0 && swingProfilesCount == 0,
                "1.3 Adamantite Pickaxe has no per-item pose/worldPose/swingProfile override (matches all pickaxes)",
                $"poses={posesCount}, worldPoses={worldPosesCount}, swingProfiles={swingProfilesCount}");

            Vector3 pickEuler = so.FindProperty("pickaxeEuler").vector3Value;
            Vector3 axeEuler = so.FindProperty("axeEuler").vector3Value;
            Vector3 worldPick = so.FindProperty("worldPickaxeEuler").vector3Value;
            Vector3 worldAxe = so.FindProperty("worldAxeEuler").vector3Value;
            Assert(Vector3.Distance(pickEuler, axeEuler) < 0.01f,
                "1.4 First-person pickaxeEuler and axeEuler standardized",
                $"pick={pickEuler}, axe={axeEuler}");
            Assert(Vector3.Distance(worldPick, new Vector3(55f, 90f, 90f)) < 0.01f &&
                   Vector3.Distance(worldAxe, new Vector3(55f, 90f, 90f)) < 0.01f,
                "1.5 Third-person worldPickaxeEuler and worldAxeEuler upright forward-facing (55,90,90)",
                $"worldPick={worldPick}, worldAxe={worldAxe}");

            Assert(held.FindSwingProfile("adamantite_pickaxe") == null &&
                   held.FindSwingProfile("wood_pickaxe") == null,
                "1.6 Adamantite Pickaxe swing profile parity with Wood Pickaxe", "");
        }

        // Verify HeldItemSwing rest-pose recovery after simulated external displacement (knockback)
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var instance = UnityEngine.Object.Instantiate(playerPrefab);
        try
        {
            var swing = instance.GetComponentInChildren<HeldItemSwing>(true);
            Assert(swing != null, "1.7 HeldItemSwing present on Player instance", "");
            if (swing != null)
            {
                InvokeMethod(swing, "Awake");
                Transform pivot = swing.GetSocketTransform();
                Vector3 restPos = swing.RestingPosition;
                Quaternion restRot = swing.RestingRotation;

                // Simulate external displacement pushing pivot toward camera
                pivot.localPosition = new Vector3(0.42f, -0.24f, 0.05f);
                pivot.localRotation = Quaternion.Euler(25f, -30f, 15f);
                InvokeMethod(swing, "LateUpdate");

                Assert(Vector3.Distance(pivot.localPosition, restPos) < 0.0001f &&
                       Quaternion.Angle(pivot.localRotation, restRot) < 0.01f,
                    "1.8 HeldItemSwing restores HeldItemSwingPivot to rest pose after external displacement",
                    $"pos={pivot.localPosition}, rest={restPos}");
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(instance);
        }
    }

    private static void ValidateFurnacePanelPrefab(Action<bool, string, string> Assert)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FurnacePanelPrefabPath);
        Assert(prefab != null, "5.1 FurnacePanel.prefab loaded", "");
        if (prefab == null) return;

        var panelUi = prefab.GetComponent<FurnacePanelUI>();
        var invUi = prefab.GetComponent<InventoryUI>();
        var hotbarUi = prefab.GetComponent<HotbarUI>();
        int draggers = prefab.GetComponentsInChildren<FurnaceSlotDragSource>(true).Length;
        int dropTargets = prefab.GetComponentsInChildren<FurnaceDropTarget>(true).Length;
        int outClicks = prefab.GetComponentsInChildren<FurnaceOutputClick>(true).Length;
        Transform invGrid = prefab.transform.Find("InventoryGrid");
        Transform hotbarGrid = prefab.transform.Find("InventoryHotbarContainer");
        int invSlots = invGrid != null ? invGrid.GetComponentsInChildren<ItemSlot>(true).Length : 0;
        int hotbarSlots = hotbarGrid != null ? hotbarGrid.GetComponentsInChildren<ItemSlot>(true).Length : 0;

        Assert(panelUi != null && invUi != null && hotbarUi != null,
            "5.2 Standalone FurnacePanel has FurnacePanelUI + embedded InventoryUI + HotbarUI", "");
        Assert(draggers == 3 && dropTargets == 2 && outClicks == 1 && invSlots == 32 && hotbarSlots == 7,
            "5.3 FurnacePanel slot wiring complete (3 draggers, 2 drop targets, 1 output click, 32 inv, 7 hotbar)",
            $"draggers={draggers}, targets={dropTargets}, outClicks={outClicks}, inv={invSlots}, hotbar={hotbarSlots}");
    }

    private static void ValidateRuntimeSystemsInIsolatedScene(Action<bool, string, string> Assert)
    {
        // Grab GridCraftingController CSV references from SPLASH before creating isolated scene
        TextAsset recipesCsv = null;
        TextAsset itemCodeIdsCsv = null;
        EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        var splashCraft = UnityEngine.Object.FindFirstObjectByType<GridCraftingController>(FindObjectsInactive.Include);
        if (splashCraft != null)
        {
            var cso = new SerializedObject(splashCraft);
            recipesCsv = cso.FindProperty("gridRecipesCsv").objectReferenceValue as TextAsset;
            itemCodeIdsCsv = cso.FindProperty("itemCodeIdsCsv").objectReferenceValue as TextAsset;
        }

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rig = new GameObject("TaskA_TestRig");
        try
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
            var mgr = new GameObject("Managers", typeof(ItemDatabase), typeof(InventoryManager), typeof(HotbarManager));
            mgr.transform.SetParent(rig.transform);

            var db = mgr.GetComponent<ItemDatabase>();
            var dbSo = new SerializedObject(db);
            dbSo.FindProperty("catalog").objectReferenceValue = catalog;
            dbSo.ApplyModifiedPropertiesWithoutUndo();
            InvokeMethod(db, "Awake");
            db.LoadCatalog();

            var inv = mgr.GetComponent<InventoryManager>();
            InvokeMethod(inv, "Awake");

            ItemData wood = db.GetItemById(catalog.GetByCode("wood").ItemId);
            ItemData ironOre = db.GetItemById(catalog.GetByCode("iron_ore").ItemId);
            ItemData goldOre = db.GetItemById(catalog.GetByCode("gold_ore").ItemId);
            ItemData coal = db.GetItemById(catalog.GetByCode("coal").ItemId);
            ItemData woodPick = db.GetItemById(catalog.GetByCode("wood_pickaxe").ItemId);
            Assert(wood != null && ironOre != null && goldOre != null && coal != null && woodPick != null,
                "2.0 Test items resolved from ItemCatalog", "");

            // --- SECTION 2: PICKUP AUTO-STACK PRIORITY ---
            int maxStack = wood.maxStack;
            SetSlot(inv.Slots[0], wood, maxStack - 2);               // Inventory slot 0 has room for 2
            SetSlot(inv.Slots[inv.InventorySize], wood, maxStack - 3); // Hotbar slot 0 has room for 3
            // Fill remaining Inventory slots 1..31 with coal so only 1 empty inv slot is left (slot 1)
            for (int i = 2; i < inv.InventorySize; i++) SetSlot(inv.Slots[i], coal, coal.maxStack);
            // Leave inv slot 1 empty, and hotbar slot 1 (index 33) empty; fill hotbar 34..38
            for (int i = inv.InventorySize + 2; i < inv.Slots.Count; i++) SetSlot(inv.Slots[i], coal, coal.maxStack);

            // Add 2 + 3 + maxStack + 4 = maxStack + 9 wood
            int toAdd = maxStack + 9;
            int rem1 = inv.AddItem(wood, toAdd);
            Assert(rem1 == 0 &&
                   inv.Slots[0].Amount == maxStack &&
                   inv.Slots[inv.InventorySize].Amount == maxStack &&
                   inv.Slots[1].ItemId == wood.id && inv.Slots[1].Amount == maxStack &&
                   inv.Slots[inv.InventorySize + 1].ItemId == wood.id && inv.Slots[inv.InventorySize + 1].Amount == 4,
                "2.1 Pickup priority: Inv stack -> Hotbar stack -> Empty Inv -> Empty Hotbar with partial overflow",
                $"rem={rem1}, inv0={inv.Slots[0].Amount}, hb0={inv.Slots[inv.InventorySize].Amount}, inv1={inv.Slots[1].Amount}, hb1={inv.Slots[inv.InventorySize + 1].Amount}");

            // Overflow when BOTH Inventory & Hotbar are completely full
            inv.Slots[inv.InventorySize + 1].Amount = maxStack - 1; // only 1 space left in hotbar
            int remFull = inv.AddItem(wood, 5);
            Assert(remFull == 4 && inv.Slots[inv.InventorySize + 1].Amount == maxStack,
                "2.2 Partial pickup overflow when Inventory+Hotbar full leaves exact remainder (4 of 5) in world",
                $"remFull={remFull}");
            int remZeroSpace = inv.AddItem(wood, 3);
            Assert(remZeroSpace == 3, "2.3 Zero space leaves full amount (3) in world without losing items", $"rem={remZeroSpace}");

            // Durability preservation
            foreach (var s in inv.Slots) s.Clear();
            int remDur1 = inv.AddItem(woodPick, 1, 17);
            int remDur2 = inv.AddItem(woodPick, 1, 9);
            Assert(remDur1 == 0 && remDur2 == 0 &&
                   inv.Slots[0].ItemId == woodPick.id && inv.Slots[0].Amount == 1 && inv.Slots[0].CurrentDurability == 17 &&
                   inv.Slots[1].ItemId == woodPick.id && inv.Slots[1].Amount == 1 && inv.Slots[1].CurrentDurability == 9,
                "2.4 Durable items preserve exact durability and never merge",
                $"dur0={inv.Slots[0].CurrentDurability}, dur1={inv.Slots[1].CurrentDurability}");

            // --- SECTION 4: INVENTORY <-> HOTBAR TRANSFERS & DRAGGHOST ---
            foreach (var s in inv.Slots) s.Clear();
            SetSlot(inv.Slots[0], wood, 5);
            bool invToHb = inv.MoveItemAmount(0, inv.InventorySize, 1); // split 1 to Hotbar
            Assert(invToHb && inv.Slots[0].Amount == 4 && inv.Slots[inv.InventorySize].ItemId == wood.id && inv.Slots[inv.InventorySize].Amount == 1,
                "4.1 Inventory -> Hotbar single-item split transfer", "");
            bool hbToInvMerge = inv.MoveItemAmount(inv.InventorySize, 0, 1); // merge back to Inventory
            Assert(hbToInvMerge && inv.Slots[0].Amount == 5 && inv.Slots[inv.InventorySize].isEmpty(),
                "4.2 Hotbar -> Inventory stack merge transfer", "");

            var ghost = UIDragGhost.Show(null, 5, new Vector2(100, 100), new Vector2(64, 64), 0, 0, "Wood");
            bool ghostShown = ghost != null && UIDragGhost.IsActive;
            UIDragGhost.UpdateAmount(3);
            UIDragGhost.Hide();
            bool ghostCleared = !UIDragGhost.IsActive && UIDragGhost.GhostObject == null;
            Assert(ghostShown && ghostCleared, "4.3 Shared UIDragGhost shows, updates, and cleans up cleanly", "");

            // --- SECTION 3: CRAFTING SPLIT & LEFTOVER RETURN ---
            if (recipesCsv != null && itemCodeIdsCsv != null)
            {
                var craftGo = new GameObject("GridCrafting", typeof(GridCraftingController));
                craftGo.transform.SetParent(rig.transform);
                var craft = craftGo.GetComponent<GridCraftingController>();
                var cso = new SerializedObject(craft);
                cso.FindProperty("gridRecipesCsv").objectReferenceValue = recipesCsv;
                cso.FindProperty("itemCodeIdsCsv").objectReferenceValue = itemCodeIdsCsv;
                cso.FindProperty("itemCatalog").objectReferenceValue = catalog;
                cso.ApplyModifiedPropertiesWithoutUndo();
                craft.ReloadCatalog();

                foreach (var s in inv.Slots) s.Clear();
                SetSlot(inv.Slots[0], wood, 6);
                int movedToCraft = craft.TryMoveAmountFromInventory(0, 0, 6);
                int splitCell = craft.TryMoveAmountBetweenCells(0, 1, 1);
                int returnOne = craft.TryReturnCellAmountToInventory(0, 0, 1);
                Assert(movedToCraft == 6 && splitCell == 1 && returnOne == 1 &&
                       craft.GetCell(0).amount == 4 && craft.GetCell(1).amount == 1 && inv.Slots[0].Amount == 1,
                    "3.1 Crafting ingredient split (1 item between cells & 1 item back to Inventory) preserves exact count",
                    $"c0={craft.GetCell(0).amount}, c1={craft.GetCell(1).amount}, inv0={inv.Slots[0].Amount}");

                // Fill Inventory slots 0..31 so ReturnGridIngredientsToInventoryOrWorld must use Hotbar!
                int addedEventCount = 0;
                inv.OnItemAdded += (_, __) => addedEventCount++;
                for (int i = 0; i < inv.InventorySize; i++) SetSlot(inv.Slots[i], coal, coal.maxStack);
                // Grid currently has 4 wood in cell 0 and 1 wood in cell 1 (= 5 wood total)
                bool returnedAll = craft.ReturnGridIngredientsToInventoryOrWorld();
                Assert(returnedAll &&
                       craft.GetCell(0).amount == 0 && craft.GetCell(1).amount == 0 &&
                       inv.Slots[inv.InventorySize].ItemId == wood.id && inv.Slots[inv.InventorySize].Amount == 5 &&
                       addedEventCount == 0,
                    "3.2 Crafting leftover return falls back to Hotbar when Inventory is full, without false OnItemAdded",
                    $"returned={returnedAll}, hb0={inv.Slots[inv.InventorySize].Amount}, addedEvents={addedEventCount}");

                // If both Inventory and Hotbar are full and no ItemDropper exists, leftovers are NOT silently discarded
                for (int i = 0; i < inv.Slots.Count; i++) SetSlot(inv.Slots[i], coal, coal.maxStack);
                inv.Slots[0].Clear();
                SetSlot(inv.Slots[0], wood, 3);
                craft.TryMoveAmountFromInventory(0, 0, 3);
                SetSlot(inv.Slots[0], coal, coal.maxStack);
                bool returnedWhenFullNoDropper = craft.ReturnGridIngredientsToInventoryOrWorld();
                Assert(!returnedWhenFullNoDropper && craft.GetCell(0).itemId == wood.id && craft.GetCell(0).amount == 3,
                    "3.3 Crafting leftover return never silently discards items if Inventory+Hotbar full and dropper unavailable",
                    $"cell0={craft.GetCell(0).amount}");
            }
            else
            {
                Assert(false, "3.0 GridCrafting CSV assets found in SPLASH scene", "Missing CSV reference");
            }

            // --- SECTION 5: FURNACE CONTROLLER MOVE/MERGE/SWAP/SMELT/OUTPUT ---
            foreach (var s in inv.Slots) s.Clear();
            var furPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FurnaceWorldPrefabPath);
            var furGo = UnityEngine.Object.Instantiate(furPrefab, rig.transform);
            var fur = furGo.GetComponent<FurnaceController>();
            Assert(fur != null && fur.Initialize(), "5.4 Live FurnaceController initialized", "");

            SetSlot(inv.Slots[0], ironOre, 5);
            SetSlot(inv.Slots[inv.InventorySize], goldOre, 3);
            SetSlot(inv.Slots[inv.InventorySize + 1], coal, 4);
            SetSlot(inv.Slots[1], wood, 6);

            bool fMoveOre = fur.TryDropInventorySlotToFurnace(0, FurnaceSlotKind.Ore, 5);
            bool fSwapOre = fur.TryDropInventorySlotToFurnace(inv.InventorySize, FurnaceSlotKind.Ore, 3);
            bool fMoveFuel = fur.TryDropInventorySlotToFurnace(inv.InventorySize + 1, FurnaceSlotKind.Fuel, 4);
            bool fInvalidOre = fur.TryDropInventorySlotToFurnace(inv.InventorySize + 1, FurnaceSlotKind.Ore, 1); // empty slot
            SetSlot(inv.Slots[2], woodPick, 1);
            bool fRejectPickaxe = fur.TryDropInventorySlotToFurnace(2, FurnaceSlotKind.Ore, 1);
            Assert(fMoveOre && fSwapOre && fMoveFuel && !fInvalidOre && !fRejectPickaxe &&
                   fur.OreId == goldOre.id && fur.OreAmount == 3 &&
                   fur.FuelId == coal.id && fur.FuelAmount == 4 &&
                   inv.Slots[inv.InventorySize].ItemId == ironOre.id && inv.Slots[inv.InventorySize].Amount == 5 &&
                   inv.Slots[2].ItemId == woodPick.id && inv.Slots[2].Amount == 1,
                "5.5 Furnace move, swap, and invalid-drop rejection preserve all items cleanly", "");

            // Smelt and collect output into Inventory/Hotbar
            fur.Tick(20f);
            int outputGenerated = fur.OutputAmount;
            int outId = fur.OutputId;
            int taken = fur.TakeOutput();
            Assert(outputGenerated > 0 && taken == outputGenerated && fur.OutputAmount == 0 && inv.CountItem(outId) == taken,
                "5.6 Furnace smelting generates output and TakeOutput collects exact count",
                $"generated={outputGenerated}, taken={taken}");

            // Single-item transfer between Furnace slots (Wood is valid as both Ore/Input and Fuel? Check or test Ore->Inv 1 item)
            bool fTakeOneFuel = fur.TryTransferFurnaceSlotToInventorySlot(FurnaceSlotKind.Fuel, 3, 1);
            Assert(fTakeOneFuel && inv.Slots[3].ItemId == coal.id && inv.Slots[3].Amount == 1,
                "5.7 Furnace single-item drag/transfer from Fuel -> Inventory slot", "");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rig);
        }
    }

    private static void SetSlot(InventorySlotData slot, ItemData item, int amount)
    {
        slot.ItemId = item.id;
        slot.ItemCode = item.itemCode;
        slot.ItemName = item.name;
        slot.MaxStack = item.maxStack;
        slot.Amount = amount;
        slot.InitializeDurability(item);
    }

    private static void InvokeMethod(object target, string methodName)
    {
        var mi = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        mi?.Invoke(target, null);
    }
}
#endif
