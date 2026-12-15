#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Nightfall.Crafting;
using Nightfall.Multiplayer;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Applies and validates:
/// 1. Redesigned Multiplayer Lobby UI (dark Home Menu theme) -> MultiplayerRoomPanel.prefab & Home.unity
/// 2. Warm wood Furnace UI (Muck layout with 4x8 + 7 embedded slots) -> FurnacePanel.prefab & SPLASH.unity
/// 3. Warm wood background theme ONLY on CraftingPanel -> CraftingPanel.prefab & SPLASH.unity
/// 4. Split-1 Drag & Drop verification across Inventory, Furnace, and Crafting Grid.
/// </summary>
public static class NightfallUIAndSplit1Setup
{
    private const string SplashScenePath = "Assets/Hoanng/SPLASH/SPLASH.unity";
    private const string HomeScenePath = "Assets/Hoanng/Home/Home.unity";
    private const string FurnacePanelPrefabPath = "Assets/ManhInGame/Prefabs/FurnacePanel.prefab";
    private const string CraftingPanelPrefabPath = "Assets/ManhInGame/Prefabs/CraftingPanel.prefab";
    private const string MultiplayerRoomPrefabPath = "Assets/ManhInGame/Prefabs/MultiplayerRoomPanel.prefab";

    [MenuItem("Tools/Nightfall/UI Overhaul & Split-1/Apply All & Validate")]
    public static void ApplyAllAndValidate()
    {
        ApplyAll();
        ValidateAll();
    }

    [MenuItem("Tools/Nightfall/UI Overhaul & Split-1/Apply All UI Updates")]
    public static void ApplyAll()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ NIGHTFALL UI & SPLIT-1 SETUP ================");

        // 1. Rebuild MultiplayerRoomPanel.prefab & Home.unity wiring
        Phase9CDE_SetupAndValidator.ApplyMultiplayerRoomUIAndHomeWiring(sb);

        // 2. Apply warm wood background theme ONLY to CraftingPanel.prefab
        ApplyWarmWoodThemeToCraftingPrefab(sb);

        // 3. Upgrade SPLASH.unity: FurnacePanel (warm wood 4x8+7) + CraftingPanel (warm wood background)
        UpgradeSplashPanels(sb);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(sb.ToString());
    }

    private static void ApplyWarmWoodThemeToCraftingPrefab(StringBuilder sb)
    {
        if (!File.Exists(CraftingPanelPrefabPath))
        {
            sb.AppendLine("[WARN] CraftingPanel.prefab not found at " + CraftingPanelPrefabPath);
            return;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(CraftingPanelPrefabPath);
        if (root == null) return;
        try
        {
            ApplyWarmWoodBackgroundToCraftingPanel(root);
            PrefabUtility.SaveAsPrefabAsset(root, CraftingPanelPrefabPath);
            sb.AppendLine("[OK] Applied warm wood background theme to " + CraftingPanelPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void UpgradeSplashPanels(StringBuilder sb)
    {
        Scene splash = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        var uiMgr = UnityEngine.Object.FindFirstObjectByType<UIManager>(FindObjectsInactive.Include);
        if (uiMgr == null)
        {
            sb.AppendLine("[ERROR] UIManager not found in SPLASH.unity");
            return;
        }

        // Upgrade FurnacePanel in-place and save FurnacePanel.prefab
        Transform furnaceTf = uiMgr.transform.Find("FurnacePanel");
        if (furnaceTf != null)
        {
            var furnaceUi = furnaceTf.GetComponent<FurnacePanelUI>();
            if (furnaceUi == null) furnaceUi = furnaceTf.gameObject.AddComponent<FurnacePanelUI>();
            FurnaceUIBuilder.ApplyRedesignedLayout(furnaceTf.gameObject, furnaceUi);
            PrefabUtility.SaveAsPrefabAsset(furnaceTf.gameObject, FurnacePanelPrefabPath);
            RegisterFurnaceDropBoundary(uiMgr.gameObject, furnaceTf as RectTransform);
            sb.AppendLine("[OK] Upgraded SPLASH/UIManager/FurnacePanel and saved " + FurnacePanelPrefabPath);
        }
        else
        {
            sb.AppendLine("[WARN] FurnacePanel not found under UIManager in SPLASH.unity");
        }

        // Apply warm wood background theme to CraftingPanel instance in SPLASH.unity
        Transform uiCraftingTf = uiMgr.transform.Find("UiCrafting");
        Transform craftPanelTf = uiCraftingTf != null ? uiCraftingTf.Find("CraftingPanel") : null;
        if (craftPanelTf != null)
        {
            ApplyWarmWoodBackgroundToCraftingPanel(craftPanelTf.gameObject);
            sb.AppendLine("[OK] Applied warm wood background theme to SPLASH/UIManager/UiCrafting/CraftingPanel");
        }
        else
        {
            sb.AppendLine("[WARN] CraftingPanel not found under SPLASH/UIManager/UiCrafting");
        }

        EditorSceneManager.MarkSceneDirty(splash);
        EditorSceneManager.SaveScene(splash);
        sb.AppendLine("[OK] Saved " + SplashScenePath);
    }

    /// <summary>
    /// Updates ONLY the background & recessed slot theme of CraftingPanel to match the warm wood Furnace style,
    /// preserving all existing layout transforms, hierarchy, slots, and scripts untouched.
    /// </summary>
    public static void ApplyWarmWoodBackgroundToCraftingPanel(GameObject panelGo)
    {
        if (panelGo == null) return;

        // 1. Root CraftingPanel warm wood background + dark border
        var rootBg = panelGo.GetComponent<Image>();
        if (rootBg != null)
        {
            rootBg.sprite = null;
            rootBg.color = FurnaceUIBuilder.WoodPanelBg;
        }

        var rootOutline = panelGo.GetComponent<Outline>();
        if (rootOutline == null) rootOutline = panelGo.AddComponent<Outline>();
        rootOutline.effectColor = FurnaceUIBuilder.WoodOuterBorder;
        rootOutline.effectDistance = new Vector2(4f, -4f);

        // 2. Sub-containers (Workbench area, TabGroup, Inventory/Hotbar containers)
        Transform workbench = panelGo.transform.Find("CraftingWorkbenchPanel");
        if (workbench != null)
        {
            var wbImg = workbench.GetComponent<Image>();
            if (wbImg != null)
            {
                wbImg.sprite = null;
                wbImg.color = new Color(0.47f, 0.32f, 0.22f, 0.92f);
            }
            var wbOutline = workbench.GetComponent<Outline>();
            if (wbOutline == null) wbOutline = workbench.gameObject.AddComponent<Outline>();
            wbOutline.effectColor = FurnaceUIBuilder.WoodSlotBorder;
            wbOutline.effectDistance = new Vector2(2f, -2f);
        }

        Transform tabGroup = panelGo.transform.Find("TabGroup");
        if (tabGroup != null)
        {
            var tabImg = tabGroup.GetComponent<Image>();
            if (tabImg != null)
            {
                tabImg.sprite = null;
                tabImg.color = new Color(0.38f, 0.25f, 0.17f, 0.96f);
            }
        }

        // Clear any dark container tint behind grid/hotbar so warm wood panel shows cleanly between slots
        foreach (Transform child in panelGo.transform)
        {
            string n = child.name;
            if (n.StartsWith("InventoryGrid", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("InventoryHotbar", StringComparison.OrdinalIgnoreCase))
            {
                var cImg = child.GetComponent<Image>();
                if (cImg != null) cImg.color = new Color(0f, 0f, 0f, 0f);
                FurnaceUIBuilder.ApplyRecessedWoodSlotStyleToContainer(child);
            }
        }

        // Style 3x3 IngredientsGrid & ResultSlot with matching recessed warm wood slots
        Transform ingredientsGrid = FindChildRecursive(panelGo.transform, "IngredientsGrid");
        if (ingredientsGrid != null)
        {
            var igImg = ingredientsGrid.GetComponent<Image>();
            if (igImg != null) igImg.color = new Color(0f, 0f, 0f, 0f);
            FurnaceUIBuilder.ApplyRecessedWoodSlotStyleToContainer(ingredientsGrid);
        }

        Transform resultSlot = FindChildRecursive(panelGo.transform, "ResultSlot");
        if (resultSlot != null)
        {
            FurnaceUIBuilder.ApplyRecessedWoodSlotStyle(resultSlot.gameObject);
        }

        // Update serialized CraftingHelpPanelUI warm wood theme colors if attached
        var helpUi = panelGo.GetComponent<CraftingHelpPanelUI>();
        if (helpUi != null)
        {
            var so = new SerializedObject(helpUi);
            SetColorProp(so, "panelBackgroundColor", FurnaceUIBuilder.WoodPanelBg);
            SetColorProp(so, "headerColor", new Color(0.42f, 0.28f, 0.19f, 0.99f));
            SetColorProp(so, "cardBackgroundColor", new Color(0.38f, 0.25f, 0.17f, 0.98f));
            SetColorProp(so, "miniCellEmptyColor", new Color(0.24f, 0.15f, 0.10f, 0.96f));
            SetColorProp(so, "miniCellFilledColor", new Color(0.48f, 0.33f, 0.22f, 0.99f));
            SetColorProp(so, "accentColor", new Color(1.0f, 0.86f, 0.50f, 1f));
            SetColorProp(so, "tabNormalColor", new Color(0.32f, 0.21f, 0.14f, 0.96f));
            SetColorProp(so, "tabSelectedColor", new Color(0.76f, 0.45f, 0.16f, 1f));
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void RegisterFurnaceDropBoundary(GameObject uiMgrGo, RectTransform furnaceRt)
    {
        if (uiMgrGo == null || furnaceRt == null) return;
        foreach (var handler in uiMgrGo.GetComponentsInChildren<InventoryWorldDropHandler>(true))
        {
            var so = new SerializedObject(handler);
            var addProp = so.FindProperty("additionalDropBoundaries");
            if (addProp == null || !addProp.isArray) continue;
            bool exists = false;
            for (int i = 0; i < addProp.arraySize; i++)
            {
                if (addProp.GetArrayElementAtIndex(i).objectReferenceValue == furnaceRt)
                {
                    exists = true;
                    break;
                }
            }
            if (!exists)
            {
                int idx = addProp.arraySize;
                addProp.InsertArrayElementAtIndex(idx);
                addProp.GetArrayElementAtIndex(idx).objectReferenceValue = furnaceRt;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }

    // =========================================================================
    // VALIDATION SUITE
    // =========================================================================
    [MenuItem("Tools/Nightfall/UI Overhaul & Split-1/Validate All")]
    public static void ValidateAll()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ NIGHTFALL UI & SPLIT-1 VALIDATION ================");

        void Assert(bool cond, string name, string detail = "")
        {
            if (cond) sb.AppendLine($"[PASS] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" -- {detail}"));
            else
            {
                string line = $"[FAIL] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" -- {detail}");
                sb.AppendLine(line);
                failures.Add(line);
            }
        }

        // 1. Multiplayer UI validation
        var mpPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MultiplayerRoomPrefabPath);
        var mpUi = mpPrefab != null ? mpPrefab.GetComponent<MultiplayerRoomUI>() : null;
        Assert(mpUi != null, "1.1 MultiplayerRoomPanel.prefab loaded with MultiplayerRoomUI");
        if (mpUi != null)
        {
            var mpSo = new SerializedObject(mpUi);
            Assert(mpSo.FindProperty("nicknameInput").objectReferenceValue != null &&
                   mpSo.FindProperty("roomNameInput").objectReferenceValue != null &&
                   mpSo.FindProperty("createRoomButton").objectReferenceValue != null &&
                   mpSo.FindProperty("joinRoomButton").objectReferenceValue != null &&
                   mpSo.FindProperty("quickJoinButton").objectReferenceValue != null &&
                   mpSo.FindProperty("startGameButton").objectReferenceValue != null &&
                   mpSo.FindProperty("leaveRoomButton").objectReferenceValue != null &&
                   mpSo.FindProperty("statusLabel").objectReferenceValue != null &&
                   mpSo.FindProperty("statusDotImage").objectReferenceValue != null &&
                   mpSo.FindProperty("sdkBannerBackground").objectReferenceValue != null &&
                   mpSo.FindProperty("roomCapacityBadge").objectReferenceValue != null,
                "1.2 MultiplayerRoomUI has all inputs, buttons, roster, and Home-aligned visual accents wired");
            Assert(CountMissingScriptsRecursive(mpPrefab) == 0, "1.3 Zero missing scripts on MultiplayerRoomPanel.prefab");
        }

        // 2. Furnace UI validation (warm wood, Fuel left of Metal, progress center, Output right, FURNACE divider, 32+7 slots)
        var furPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FurnacePanelPrefabPath);
        var furUi = furPrefab != null ? furPrefab.GetComponent<FurnacePanelUI>() : null;
        Assert(furUi != null, "2.1 FurnacePanel.prefab loaded with FurnacePanelUI");
        if (furPrefab != null)
        {
            var bg = furPrefab.GetComponent<Image>();
            bool warmWood = bg != null && bg.color.r > bg.color.g && bg.color.g > bg.color.b && bg.color.r > 0.45f;
            Assert(warmWood, "2.2 FurnacePanel uses warm wooden brown background", bg != null ? bg.color.ToString() : "null");

            var fuelRt = furPrefab.transform.Find("FuelInput") as RectTransform;
            var oreRt = furPrefab.transform.Find("OreInput") as RectTransform;
            var progRt = furPrefab.transform.Find("Progress") as RectTransform;
            var outRt = furPrefab.transform.Find("Output") as RectTransform;
            var titleTmp = furPrefab.transform.Find("Title")?.GetComponent<TMP_Text>();
            var divider = furPrefab.transform.Find("FurnaceDivider");

            Assert(fuelRt != null && oreRt != null && progRt != null && outRt != null &&
                   fuelRt.anchoredPosition.x < oreRt.anchoredPosition.x &&
                   oreRt.anchoredPosition.x < progRt.anchoredPosition.x &&
                   progRt.anchoredPosition.x < outRt.anchoredPosition.x,
                "2.3 Top layout order is Fuel -> Metal -> Progress -> Output left-to-right");

            string fuelLbl = fuelRt?.Find("Label")?.GetComponent<TMP_Text>()?.text;
            string oreLbl = oreRt?.Find("Label")?.GetComponent<TMP_Text>()?.text;
            Assert(fuelLbl == "Fuel" && oreLbl == "Metal" && titleTmp != null && titleTmp.text == "FURNACE" && divider != null,
                "2.4 Labels are 'Fuel', 'Metal', and middle divider title 'FURNACE'",
                $"fuel={fuelLbl}, ore={oreLbl}, title={titleTmp?.text}");

            var invGrid = furPrefab.transform.Find("InventoryGrid");
            var hbGrid = furPrefab.transform.Find("InventoryHotbarContainer");
            int invSlots = invGrid != null ? invGrid.GetComponentsInChildren<ItemSlot>(true).Length : 0;
            int hbSlots = hbGrid != null ? hbGrid.GetComponentsInChildren<ItemSlot>(true).Length : 0;
            var glg = invGrid != null ? invGrid.GetComponent<GridLayoutGroup>() : null;
            Assert(invSlots == 32 && hbSlots == 7 && glg != null && glg.constraintCount == 8,
                "2.5 FurnacePanel embeds 32 main slots (4x8) + 7 hotbar slots (1x7)",
                $"invSlots={invSlots}, hbSlots={hbSlots}, cols={glg?.constraintCount}");

            Assert(CountMissingScriptsRecursive(furPrefab) == 0, "2.6 Zero missing scripts on FurnacePanel.prefab");
        }

        // 3. Crafting Panel warm wood background validation
        var craftPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CraftingPanelPrefabPath);
        Assert(craftPrefab != null, "3.1 CraftingPanel.prefab loaded");
        if (craftPrefab != null)
        {
            var cBg = craftPrefab.GetComponent<Image>();
            bool cWarmWood = cBg != null && Mathf.Abs(cBg.color.r - FurnaceUIBuilder.WoodPanelBg.r) < 0.02f;
            var gridUi = craftPrefab.GetComponent<GridCraftingUI>();
            var ingGrid = FindChildRecursive(craftPrefab.transform, "IngredientsGrid");
            int cellCount = ingGrid != null ? ingGrid.childCount : 0;
            Assert(cWarmWood && gridUi != null && cellCount == 9,
                "3.2 CraftingPanel.prefab has warm wood background while preserving GridCraftingUI and 9 crafting cells",
                $"color={cBg?.color}, cells={cellCount}");
            Assert(CountMissingScriptsRecursive(craftPrefab) == 0, "3.3 Zero missing scripts on CraftingPanel.prefab");
        }

        // 4. Runtime logic validation for Split-1 Drag & Drop (Inventory, Furnace, Crafting)
        ValidateSplit1DragLogic(Assert);

        // 5. Scene integrity check (Home.unity & SPLASH.unity)
        foreach (var sp in new[] { HomeScenePath, SplashScenePath })
        {
            Scene s = EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            int missing = 0;
            foreach (var r in s.GetRootGameObjects()) missing += CountMissingScriptsRecursive(r);
            Assert(missing == 0, $"5. Zero missing scripts in {Path.GetFileName(sp)}", $"missing={missing}");
        }

        sb.AppendLine($"================ RESULT: {(failures.Count == 0 ? "ALL PASSED (0 failures)" : failures.Count + " FAILED")} ================");
        Debug.Log(sb.ToString());
        if (failures.Count > 0)
            throw new Exception("NightfallUIAndSplit1Setup validation failed:\n" + string.Join("\n", failures));
    }

    private static void ValidateSplit1DragLogic(Action<bool, string, string> Assert)
    {
        // Spin up isolated in-memory InventoryManager + ItemDatabase + Canvas for pure deterministic verification.
        var root = new GameObject("Split1TestRoot", typeof(RectTransform), typeof(Canvas));
        try
        {
            var dbGo = new GameObject("TestItemDB");
            dbGo.transform.SetParent(root.transform);
            var db = dbGo.AddComponent<ItemDatabase>();
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/ManhInGame/Data/Items/ItemCatalog.asset");
            if (catalog == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:ItemCatalog");
                if (guids.Length > 0)
                    catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(AssetDatabase.GUIDToAssetPath(guids[0]));
            }
            var dbSo = new SerializedObject(db);
            dbSo.FindProperty("catalog").objectReferenceValue = catalog;
            dbSo.ApplyModifiedPropertiesWithoutUndo();
            InvokeNonPublic(db, "Awake");

            var invGo = new GameObject("TestInvMgr");
            invGo.transform.SetParent(root.transform);
            var inv = invGo.AddComponent<InventoryManager>();
            InvokeNonPublic(inv, "Awake");

            // Pick a stackable wood/ore item from catalog
            var woodDef = db.Catalog != null ? db.Catalog.GetByCode("wood") : null;
            ItemData wood = (woodDef != null ? db.GetItemById(woodDef.ItemId) : null) ?? db.GetItemById(1);
            Assert(wood != null && wood.maxStack >= 10, "4.1 Resolved stackable test item from ItemDatabase", wood?.name ?? "null");
            if (wood == null) return;

            // Build Slot 0 with ItemSlot + ItemUI + DraggableItem
            var slot0Go = new GameObject("Slot0", typeof(RectTransform), typeof(Image), typeof(ItemSlot), typeof(ItemUI));
            slot0Go.transform.SetParent(root.transform);
            var slot0 = slot0Go.GetComponent<ItemSlot>();
            slot0.SetIndex(0);

            var iconGo = new GameObject("ItemIcon", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(DraggableItem));
            iconGo.transform.SetParent(slot0Go.transform);
            var amtGo = new GameObject("AmountText", typeof(RectTransform), typeof(TextMeshProUGUI));
            amtGo.transform.SetParent(iconGo.transform);
            InvokeNonPublic(slot0Go.GetComponent<ItemUI>(), "Awake");
            var drag = iconGo.GetComponent<DraggableItem>();
            InvokeNonPublic(drag, "Awake");

            // Seed Slot 0 with 10 items
            inv.Slots[0].ItemId = wood.id;
            inv.Slots[0].ItemCode = wood.itemCode;
            inv.Slots[0].ItemName = wood.name;
            inv.Slots[0].MaxStack = wood.maxStack;
            inv.Slots[0].Amount = 10;

            var ev = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = new Vector2(100f, 100f)
            };

            // A) Left-drag full stack (10) -> Right-click source slot 3 times -> invalid drop merges back to 10
            drag.OnBeginDrag(ev);
            Assert(DraggableItem.ActiveDrag == drag && drag.RemainingDragAmount == 10 && DraggableItem.GetDisplayedSlotAmount(0, 10) == 0,
                "4.2 Left-drag picks full stack of 10 and hides source slot", "");

            bool p1 = drag.TryPlaceOneOnSlot(0);
            bool p2 = drag.TryPlaceOneOnSlot(0);
            bool p3 = drag.TryPlaceOneOnSlot(0);
            Assert(p1 && p2 && p3 && drag.RemainingDragAmount == 7 && DraggableItem.GetDisplayedSlotAmount(0, 10) == 3 && inv.Slots[0].Amount == 10,
                "4.3 Right-clicking source slot 3x leaves 3 visually in slot 0 and 7 in hand",
                $"drag={drag.RemainingDragAmount}, shown={DraggableItem.GetDisplayedSlotAmount(0, 10)}, actual={inv.Slots[0].Amount}");

            // Simulate drop on invalid UI spot (no slot OnDrop called -> OnEndDrag cleans up without world drop)
            drag.OnEndDrag(ev);
            Assert(DraggableItem.ActiveDrag == null && inv.Slots[0].Amount == 10 && inv.Slots[1].isEmpty(),
                "4.4 Dropping remaining 7 on invalid UI merges back with the 3 in slot 0 -> exact 10 (no loss/duplication)",
                $"slot0={inv.Slots[0].Amount}");

            // B) Left-drag 10 -> Right-click source slot 3x (3 left, 7 in hand) -> drop remaining 7 on Slot 1
            drag.OnBeginDrag(ev);
            drag.TryPlaceOneOnSlot(0);
            drag.TryPlaceOneOnSlot(0);
            drag.TryPlaceOneOnSlot(0);
            drag.CompleteDrop(1);
            Assert(DraggableItem.ActiveDrag == null && inv.Slots[0].Amount == 3 && inv.Slots[1].Amount == 7,
                "4.5 Dropping remaining 7 on Slot 1 moves 7 and preserves 3 in source Slot 0",
                $"slot0={inv.Slots[0].Amount}, slot1={inv.Slots[1].Amount}");

            // C) Left-drag 3 from Slot 0 -> Right-click Slot 0 once (1 left, 2 in hand) -> Right-click Slot 2 once (1 in Slot 2, 1 left in hand) -> Invalid drop returns last 1 to Slot 0 (total 2 in Slot 0, 1 in Slot 2)
            drag.OnBeginDrag(ev);
            drag.TryPlaceOneOnSlot(0); // 1 left in slot 0, 2 in hand
            drag.TryPlaceOneOnSlot(2); // 1 moved to slot 2 -> slot 0 has 2 actual (1 left + 1 in hand)
            Assert(drag.RemainingDragAmount == 1 && inv.Slots[0].Amount == 2 && inv.Slots[2].Amount == 1 && DraggableItem.GetDisplayedSlotAmount(0, 2) == 1,
                "4.6 Mixed split-1 on source + another slot keeps exact accounting mid-drag",
                $"drag={drag.RemainingDragAmount}, s0={inv.Slots[0].Amount}, s2={inv.Slots[2].Amount}");
            drag.OnEndDrag(ev);
            Assert(inv.Slots[0].Amount == 2 && inv.Slots[1].Amount == 7 && inv.Slots[2].Amount == 1,
                "4.7 Total item conservation across all splits and invalid drop == 10",
                $"total={inv.Slots[0].Amount + inv.Slots[1].Amount + inv.Slots[2].Amount}");

            // D) Furnace Split-1 verification
            var furPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FurnacePanelPrefabPath);
            var furInst = UnityEngine.Object.Instantiate(furPrefab, root.transform);
            var furPanel = furInst.GetComponent<FurnacePanelUI>();
            var furCtrlGo = new GameObject("TestFurnaceCtrl");
            furCtrlGo.transform.SetParent(root.transform);
            var furCtrl = furCtrlGo.AddComponent<FurnaceController>();
            var recipesCsv = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/ManhInGame/Data/Furnace/SmeltingRecipes.csv");
            var fuelCsv = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/ManhInGame/Data/Furnace/FurnaceFuel.csv");
            bool furConfigured = recipesCsv != null && fuelCsv != null && furCtrl.ConfigureTables(recipesCsv, fuelCsv);
            Assert(furConfigured, "4.7b FurnaceController configured with SmeltingRecipes.csv & FurnaceFuel.csv", "");
            if (furConfigured)
            {
                // Put 5 wood into Fuel via slot 1
                furCtrl.TryInsertFuelFromSlot(1, 5);
                furPanel.Bind(furCtrl);
                var fuelDragger = furInst.transform.Find("FuelInput").GetComponent<FurnaceSlotDragSource>();
                fuelDragger.OnBeginDrag(ev);
                bool fp1 = fuelDragger.TryPlaceOneOnFurnaceSlot(FurnaceSlotKind.Fuel);
                bool fp2 = fuelDragger.TryPlaceOneOnFurnaceSlot(FurnaceSlotKind.Fuel);
                Assert(fp1 && fp2 && fuelDragger.DragAmount == 3 && furCtrl.FuelAmount == 5,
                    "4.8 Furnace right-click on source Fuel slot places 2 back, keeping 3 in hand",
                    $"drag={fuelDragger.DragAmount}, fuel={furCtrl.FuelAmount}");
                fuelDragger.CancelExternalDrop();
                Assert(FurnaceSlotDragSource.ActiveDrag == null && furCtrl.FuelAmount == 5,
                    "4.9 Furnace invalid drop merges remaining 3 back into Fuel -> exact 5",
                    $"fuel={furCtrl.FuelAmount}");

                // Now split 2 back and drop remaining 3 into empty Inventory slot 5
                fuelDragger.OnBeginDrag(ev);
                fuelDragger.TryPlaceOneOnFurnaceSlot(FurnaceSlotKind.Fuel);
                fuelDragger.TryPlaceOneOnFurnaceSlot(FurnaceSlotKind.Fuel);
                fuelDragger.DropOnInventorySlot(5);
                Assert(furCtrl.FuelAmount == 2 && inv.Slots[5].Amount == 3,
                    "4.10 Furnace drop after Split-1 transfers 3 to Inventory and leaves 2 in Fuel",
                    $"fuel={furCtrl.FuelAmount}, slot5={inv.Slots[5].Amount}");
            }

            // E) Crafting Grid Split-1 verification
            var craftCtrlGo = new GameObject("TestCraftCtrl");
            craftCtrlGo.transform.SetParent(root.transform);
            var craftCtrl = craftCtrlGo.AddComponent<GridCraftingController>();
            // Seed slot 6 with 6 wood and move all 6 into crafting cell 0
            inv.Slots[6].ItemId = wood.id;
            inv.Slots[6].ItemCode = wood.itemCode;
            inv.Slots[6].ItemName = wood.name;
            inv.Slots[6].MaxStack = wood.maxStack;
            inv.Slots[6].Amount = 6;
            int movedIn = craftCtrl.TryMoveAmountFromInventory(6, 0, 6);
            var craftIconGo = new GameObject("CraftCell0Icon", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(GridCraftingDragSource));
            craftIconGo.transform.SetParent(root.transform);
            craftIconGo.GetComponent<Image>().sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
            var craftDrag = craftIconGo.GetComponent<GridCraftingDragSource>();
            InvokeNonPublic(craftDrag, "Awake");
            craftDrag.Configure(craftCtrl, 0, false);

            craftDrag.OnBeginDrag(ev);
            bool cp1 = craftDrag.TryPlaceOneOnCell(0);
            bool cp2 = craftDrag.TryPlaceOneOnCell(0);
            Assert(movedIn == 6 && cp1 && cp2 && craftDrag.DragAmount == 4 && GridCraftingDragSource.GetDisplayedCellAmount(0, 6) == 2 && craftCtrl.GetCell(0).amount == 6,
                "4.11 Crafting Grid right-click on source Cell 0 leaves 2 visually and 4 in hand",
                $"drag={craftDrag.DragAmount}, shown={GridCraftingDragSource.GetDisplayedCellAmount(0, 6)}, cell0={craftCtrl.GetCell(0).amount}");
            craftDrag.CancelExternalDrop();
            Assert(GridCraftingDragSource.ActiveDrag == null && craftCtrl.GetCell(0).amount == 6,
                "4.12 Crafting Grid invalid drop merges remaining 4 back into Cell 0 -> exact 6",
                $"cell0={craftCtrl.GetCell(0).amount}");

            // Now split 2 back and drop remaining 4 onto Inventory slot 6
            craftDrag.OnBeginDrag(ev);
            craftDrag.TryPlaceOneOnCell(0);
            craftDrag.TryPlaceOneOnCell(0);
            craftDrag.DropOnInventory(6);
            Assert(craftCtrl.GetCell(0).amount == 2 && inv.Slots[6].Amount == 4,
                "4.13 Crafting Grid drop after Split-1 returns 4 to Inventory and leaves 2 in Cell 0",
                $"cell0={craftCtrl.GetCell(0).amount}, slot6={inv.Slots[6].Amount}");
        }
        finally
        {
            DraggableItem.CancelActiveDrag();
            FurnaceSlotDragSource.CancelActiveDrag();
            GridCraftingDragSource.CancelActiveDrag();
            UIDragGhost.DestroyOverlay();
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void SetColorProp(SerializedObject so, string propName, Color color)
    {
        var p = so.FindProperty(propName);
        if (p != null) p.colorValue = color;
    }

    private static Transform FindChildRecursive(Transform parent, string name)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform c = parent.GetChild(i);
            if (c.name == name) return c;
            Transform nested = FindChildRecursive(c, name);
            if (nested != null) return nested;
        }
        return null;
    }

    private static int CountMissingScriptsRecursive(GameObject go)
    {
        if (go == null) return -1;
        int total = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
        foreach (Transform c in go.transform) total += CountMissingScriptsRecursive(c.gameObject);
        return total;
    }

    private static void InvokeNonPublic(object target, string method)
    {
        if (target == null) return;
        var m = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        m?.Invoke(target, null);
    }
}
#endif
