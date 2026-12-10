#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Nightfall.Crafting;
using Nightfall.Stats;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class Phase9BSetupAndValidator
{
    private delegate void AssertFn(bool condition, string name, string detail = "");

    private const string SplashScenePath = "Assets/Hoanng/SPLASH/SPLASH.unity";
    private const string GameplayScenePath = "Assets/SceneGamePlay/GamePlay.unity";
    private const string InventoryPrefabPath = "Assets/ManhInGame/Prefabs/InventoryPanel.prefab";
    private const string CraftingPrefabPath = "Assets/ManhInGame/Prefabs/CraftingPanel.prefab";
    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string HudCanvasPrefabPath = "Assets/Hoanng/PrefabUI/HUDCanvas.prefab";

    // =========================================================================
    // 1. APPLY PHASE 9B PREFAB & SCENE UPDATES
    // =========================================================================
    public static void ApplyPhase9B()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ PHASE 9B APPLY ================");

        ApplyPowerupSettingsOnPrefab(PlayerPrefabPath, sb);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(HudCanvasPrefabPath) != null)
            ApplyPowerupSettingsOnPrefab(HudCanvasPrefabPath, sb);

        ApplyInventoryPrefabLayout(InventoryPrefabPath, sb);
        ApplyCraftingPrefabSettings(CraftingPrefabPath, sb);
        ApplySplashSceneUpdates(sb);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        sb.AppendLine("================ PHASE 9B APPLY COMPLETE ================");
        Debug.Log(sb.ToString());
    }

    private static void ApplyPowerupSettingsOnPrefab(string prefabPath, StringBuilder sb)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        if (root == null)
        {
            sb.AppendLine($"[SKIP] Prefab not found: {prefabPath}");
            return;
        }
        try
        {
            bool dirty = false;
            var drawer = root.GetComponentInChildren<PowerupDrawerUI>(true);
            if (drawer != null)
            {
                var so = new SerializedObject(drawer);
                so.FindProperty("panelSize").vector2Value = new Vector2(560f, 410f);
                so.FindProperty("buttonSize").vector2Value = new Vector2(70f, 82f);
                so.ApplyModifiedPropertiesWithoutUndo();
                dirty = true;
                sb.AppendLine($"[OK] Updated PowerupDrawerUI on {prefabPath}: panelSize=(560,410), buttonSize=(70,82)");
            }

            var grid = root.GetComponentInChildren<PowerupGridHUD>(true);
            if (grid != null)
            {
                var so = new SerializedObject(grid);
                so.FindProperty("cellSize").vector2Value = new Vector2(90f, 90f);
                so.FindProperty("spacing").vector2Value = new Vector2(10f, 10f);
                so.FindProperty("columns").intValue = 5;
                so.FindProperty("iconSize").floatValue = 90f;
                var minProp = so.FindProperty("minIconSize");
                if (minProp != null) minProp.floatValue = 74f;
                so.ApplyModifiedPropertiesWithoutUndo();
                dirty = true;
                sb.AppendLine($"[OK] Updated PowerupGridHUD on {prefabPath}: iconSize=90, minIconSize=74, cols=5, spacing=(10,10)");
            }

            // Ensure PlayerProgressPersistence has PlayerEquipment wired on Player.prefab
            var persistence = root.GetComponentInChildren<PlayerProgressPersistence>(true);
            var equipment = root.GetComponentInChildren<PlayerEquipment>(true);
            if (persistence != null && equipment != null)
            {
                var so = new SerializedObject(persistence);
                var eqProp = so.FindProperty("equipment");
                if (eqProp != null && eqProp.objectReferenceValue == null)
                {
                    eqProp.objectReferenceValue = equipment;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    dirty = true;
                    sb.AppendLine($"[OK] Wired PlayerEquipment to PlayerProgressPersistence on {prefabPath}");
                }
            }

            if (dirty)
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void ApplyInventoryPrefabLayout(string prefabPath, StringBuilder sb)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        if (root == null)
        {
            sb.AppendLine($"[ERROR] Could not load {prefabPath}");
            return;
        }
        try
        {
            ReworkInventoryPanelTransform(root, sb, prefabPath);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void ApplyCraftingPrefabSettings(string prefabPath, StringBuilder sb)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        if (root == null)
        {
            sb.AppendLine($"[SKIP] Prefab not found: {prefabPath}");
            return;
        }
        try
        {
            ConfigureCraftingPanel(root, sb, prefabPath);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void ApplySplashSceneUpdates(StringBuilder sb)
    {
        Scene scene = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        var uiManager = UnityEngine.Object.FindFirstObjectByType<UIManager>(FindObjectsInactive.Include);
        if (uiManager == null)
        {
            sb.AppendLine("[ERROR] UIManager not found in SPLASH.unity");
            return;
        }

        // 1. UiInventory + InventoryPanel
        Transform uiInventoryTf = uiManager.transform.Find("UiInventory");
        if (uiInventoryTf != null)
        {
            var invCanvas = uiInventoryTf.GetComponent<Canvas>();
            if (invCanvas == null) invCanvas = uiInventoryTf.gameObject.AddComponent<Canvas>();
            invCanvas.overrideSorting = true;
            invCanvas.sortingOrder = 100;
            if (uiInventoryTf.GetComponent<GraphicRaycaster>() == null)
                uiInventoryTf.gameObject.AddComponent<GraphicRaycaster>();

            Transform invPanel = uiInventoryTf.Find("InventoryPanel");
            if (invPanel != null)
            {
                if (!PrefabUtility.IsPartOfPrefabInstance(invPanel.gameObject))
                {
                    ReworkInventoryPanelTransform(invPanel.gameObject, sb, "SPLASH/UiInventory/InventoryPanel");
                }
                else
                {
                    // Prefab instance automatically inherits removed children from InventoryPanel.prefab;
                    // revert any stale position/size overrides so it matches the clean prefab layout.
                    sb.AppendLine("[INFO] SPLASH/UiInventory/InventoryPanel is a PrefabInstance; syncing layout cleanly.");
                    ReworkInventoryPanelTransform(invPanel.gameObject, sb, "SPLASH/UiInventory/InventoryPanel (Instance)");
                }
            }
        }

        // 2. UiCrafting + CraftingPanel
        Transform uiCraftingTf = uiManager.transform.Find("UiCrafting");
        if (uiCraftingTf != null)
        {
            var craftCanvas = uiCraftingTf.GetComponent<Canvas>();
            if (craftCanvas == null) craftCanvas = uiCraftingTf.gameObject.AddComponent<Canvas>();
            craftCanvas.overrideSorting = true;
            craftCanvas.sortingOrder = 105;
            if (uiCraftingTf.GetComponent<GraphicRaycaster>() == null)
                uiCraftingTf.gameObject.AddComponent<GraphicRaycaster>();
            sb.AppendLine("[OK] Configured UiCrafting Canvas overrideSorting=true, sortingOrder=105");

            Transform craftPanel = uiCraftingTf.Find("CraftingPanel");
            if (craftPanel != null)
                ConfigureCraftingPanel(craftPanel.gameObject, sb, "SPLASH/UiCrafting/CraftingPanel");
        }

        // 3. FurnacePanel redesign & sorting order
        Transform furnaceTf = uiManager.transform.Find("FurnacePanel");
        if (furnaceTf != null)
        {
            var furnaceUI = furnaceTf.GetComponent<FurnacePanelUI>();
            if (furnaceUI != null)
            {
                FurnaceUIBuilder.ApplyRedesignedLayout(furnaceTf.gameObject, furnaceUI);
                sb.AppendLine("[OK] Redesigned SPLASH/UIManager/FurnacePanel (640x380, sortingOrder=115)");
            }

            // Also register FurnacePanel on InventoryWorldDropHandler.additionalDropBoundaries
            var dropHandler = uiManager.GetComponentInChildren<InventoryWorldDropHandler>(true);
            if (dropHandler != null)
            {
                var so = new SerializedObject(dropHandler);
                var prop = so.FindProperty("additionalDropBoundaries");
                if (prop != null)
                {
                    bool alreadyListed = false;
                    for (int i = 0; i < prop.arraySize; i++)
                    {
                        if (prop.GetArrayElementAtIndex(i).objectReferenceValue == (RectTransform)furnaceTf)
                        {
                            alreadyListed = true;
                            break;
                        }
                    }
                    if (!alreadyListed)
                    {
                        int idx = prop.arraySize;
                        prop.InsertArrayElementAtIndex(idx);
                        prop.GetArrayElementAtIndex(idx).objectReferenceValue = (RectTransform)furnaceTf;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        sb.AppendLine("[OK] Added FurnacePanel to InventoryWorldDropHandler.additionalDropBoundaries");
                    }
                }
            }
        }
        else
        {
            sb.AppendLine("[WARN] FurnacePanel not found under UIManager in SPLASH.unity");
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        sb.AppendLine($"[OK] Saved {SplashScenePath}");
    }

    private static void ConfigureCraftingPanel(GameObject panelGo, StringBuilder sb, string label)
    {
        var rt = panelGo.GetComponent<RectTransform>();
        if (rt != null)
            rt.anchoredPosition = Vector2.zero;

        var scaler = panelGo.GetComponent<ResponsivePanelScaler>();
        if (scaler == null) scaler = panelGo.AddComponent<ResponsivePanelScaler>();
        var help = panelGo.GetComponent<CraftingHelpPanelUI>();
        if (help != null)
        {
            var so = new SerializedObject(help);
            var orderProp = so.FindProperty("drawerSortingOrder");
            if (orderProp != null) orderProp.intValue = 220;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        sb.AppendLine($"[OK] Configured {label}: ResponsivePanelScaler + Help sortingOrder=220");
    }

    private static void ReworkInventoryPanelTransform(GameObject panelGo, StringBuilder sb, string label)
    {
        bool isPrefabInstance = PrefabUtility.IsPartOfPrefabInstance(panelGo);
        var panelRt = panelGo.GetComponent<RectTransform>();
        if (panelRt != null)
        {
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.anchoredPosition = Vector2.zero;
            panelRt.sizeDelta = new Vector2(920f, 980f);
            panelRt.localScale = Vector3.one;
        }

        if (panelGo.GetComponent<ResponsivePanelScaler>() == null)
            panelGo.AddComponent<ResponsivePanelScaler>();

        // 1. Remove Weapon & Shield slots from UI (never delete PlayerEquipment data!)
        Transform equipRoot = panelGo.transform.Find("EquipmentSlots");
        if (equipRoot != null)
        {
            var eqRt = (RectTransform)equipRoot;
            eqRt.anchorMin = eqRt.anchorMax = new Vector2(0.5f, 0.5f);
            eqRt.pivot = new Vector2(0.5f, 0.5f);
            eqRt.anchoredPosition = Vector2.zero;
            eqRt.sizeDelta = new Vector2(100f, 100f);

            var toRemove = new List<GameObject>();
            for (int i = 0; i < equipRoot.childCount; i++)
            {
                Transform child = equipRoot.GetChild(i);
                string n = child.name.ToLowerInvariant();
                bool isWeaponOrShield = n.Contains("vũ khí") || n.Contains("vu khi") || n.Contains("weapon") ||
                                        n.Contains("khiên") || n.Contains("khien") || n.Contains("shield");
                if (isWeaponOrShield)
                {
                    toRemove.Add(child.gameObject);
                    continue;
                }

                // Re-align the 4 armor slots in a clean symmetric 2x2 grid on the left side.
                var slotUi = child.GetComponent<EquipmentSlotUI>();
                if (slotUi == null) continue;
                var so = new SerializedObject(slotUi);
                ArmorSlot slotKind = (ArmorSlot)so.FindProperty("slot").enumValueIndex;

                Vector2 targetPos;
                string cleanLabel;
                switch (slotKind)
                {
                    case ArmorSlot.Helmet: targetPos = new Vector2(-305f, 360f); cleanLabel = "Mũ"; break;
                    case ArmorSlot.Torso:  targetPos = new Vector2(-195f, 360f); cleanLabel = "Áo"; break;
                    case ArmorSlot.Pants:  targetPos = new Vector2(-305f, 248f); cleanLabel = "Quần"; break;
                    default:               targetPos = new Vector2(-195f, 248f); cleanLabel = "Giầy"; break;
                }

                var slotRt = (RectTransform)child;
                slotRt.anchorMin = slotRt.anchorMax = new Vector2(0.5f, 0.5f);
                slotRt.pivot = new Vector2(0.5f, 0.5f);
                slotRt.anchoredPosition = targetPos;
                slotRt.sizeDelta = new Vector2(96f, 96f);

                Transform placeholderTf = child.Find("PlaceholderText");
                if (placeholderTf != null)
                {
                    var pRt = (RectTransform)placeholderTf;
                    pRt.anchorMin = pRt.anchorMax = new Vector2(0.5f, 0.5f);
                    pRt.pivot = new Vector2(0.5f, 0.5f);
                    pRt.anchoredPosition = Vector2.zero;
                    pRt.sizeDelta = new Vector2(90f, 44f);
                    var tmp = placeholderTf.GetComponent<TMP_Text>();
                    if (tmp != null)
                    {
                        tmp.text = cleanLabel;
                        tmp.fontSize = 22f;
                        tmp.alignment = TextAlignmentOptions.Center;
                        tmp.raycastTarget = false;
                    }
                }

                Transform iconTf = child.Find("ItemIcon");
                if (iconTf != null)
                {
                    var iRt = (RectTransform)iconTf;
                    iRt.anchorMin = Vector2.zero;
                    iRt.anchorMax = Vector2.one;
                    iRt.pivot = new Vector2(0.5f, 0.5f);
                    iRt.offsetMin = new Vector2(6f, 6f);
                    iRt.offsetMax = new Vector2(-6f, -6f);
                    var img = iconTf.GetComponent<Image>();
                    if (img != null) { img.preserveAspect = true; img.raycastTarget = false; }
                }
            }

            foreach (var rem in toRemove)
            {
                string remName = rem.name;
                if (!isPrefabInstance)
                {
                    UnityEngine.Object.DestroyImmediate(rem);
                    sb.AppendLine($"[OK] Removed UI slot '{remName}' from {label}");
                }
                else
                {
                    rem.SetActive(false);
                    sb.AppendLine($"[OK] Disabled prefab-instance slot '{remName}' on {label}");
                }
            }
        }

        // 2. Character Preview (RawImage) centered cleanly ABOVE "Inventory" Title
        Transform rawImgTf = panelGo.transform.Find("RawImage");
        if (rawImgTf != null)
        {
            var rt = (RectTransform)rawImgTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, 330f);
            rt.sizeDelta = new Vector2(210f, 230f);
            var raw = rawImgTf.GetComponent<RawImage>();
            if (raw != null) raw.raycastTarget = false;
        }

        // 3. "Inventory" Title cleanly centered BELOW Character Preview and ABOVE InventoryGrid
        Transform titleTf = panelGo.transform.Find("Title");
        if (titleTf != null)
        {
            var rt = (RectTransform)titleTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, 145f);
            rt.sizeDelta = new Vector2(260f, 54f);
            var tmp = titleTf.GetComponent<TMP_Text>();
            if (tmp != null)
            {
                tmp.text = "Inventory";
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.fontSize = 38f;
                tmp.raycastTarget = false;
            }
        }

        // 4. Right Column: StatsContainer + Crafting Table button
        Transform statsTf = panelGo.transform.Find("StatsContainer");
        if (statsTf != null)
        {
            var rt = (RectTransform)statsTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(255f, 325f);
            rt.sizeDelta = new Vector2(220f, 235f);
        }

        Transform craftBtnTf = null;
        for (int i = 0; i < panelGo.transform.childCount; i++)
        {
            var c = panelGo.transform.GetChild(i);
            if (c.name.Contains("Bàn chế tạo") || c.name.ToLowerInvariant().Contains("craft"))
            {
                craftBtnTf = c;
                break;
            }
        }
        if (craftBtnTf != null)
        {
            var rt = (RectTransform)craftBtnTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(255f, 145f);
            rt.sizeDelta = new Vector2(210f, 64f);
            var btnTxt = craftBtnTf.GetComponentInChildren<TMP_Text>(true);
            if (btnTxt != null)
            {
                btnTxt.fontSize = 26f;
                btnTxt.alignment = TextAlignmentOptions.Center;
                var txtRt = btnTxt.rectTransform;
                txtRt.anchorMin = Vector2.zero;
                txtRt.anchorMax = Vector2.one;
                txtRt.offsetMin = Vector2.zero;
                txtRt.offsetMax = Vector2.zero;
            }
        }

        // 5. InventoryGrid & Hotbar centered neatly below
        Transform gridTf = panelGo.transform.Find("InventoryGrid");
        if (gridTf != null)
        {
            var rt = (RectTransform)gridTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -125f);
            rt.sizeDelta = new Vector2(750f, 400f);
        }

        Transform hotbarTf = panelGo.transform.Find("InventoryHotbarContainer");
        if (hotbarTf != null)
        {
            var rt = (RectTransform)hotbarTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -385f);
            rt.sizeDelta = new Vector2(770f, 110f);
        }

        Transform dropBoundaryTf = panelGo.transform.Find("InventoryDropBoundary");
        if (dropBoundaryTf != null)
        {
            var rt = (RectTransform)dropBoundaryTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(920f, 980f);
        }

        sb.AppendLine($"[OK] Reworked InventoryPanel layout on {label}");
    }

    // =========================================================================
    // 2. AUTOMATED PHASE 9B VALIDATION SUITE (BATCHMODE)
    // =========================================================================
    public static void ValidatePhase9B()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ PHASE 9B VALIDATION SUITE ================");

        AssertFn Assert = (condition, name, detail) =>
        {
            if (condition)
                sb.AppendLine($"[PASS] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" -- {detail}"));
            else
            {
                string msg = $"[FAIL] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" -- {detail}");
                sb.AppendLine(msg);
                failures.Add(msg);
            }
        };

        // --- TEST 1: Missing Scripts & Scene/Prefab Integrity ---
        CheckMissingScriptsInPrefab(InventoryPrefabPath, Assert);
        CheckMissingScriptsInPrefab(CraftingPrefabPath, Assert);
        CheckMissingScriptsInPrefab(PlayerPrefabPath, Assert);

        Scene splash = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        int splashMissing = CountMissingScriptsInScene(splash);
        Assert(splashMissing == 0, "SPLASH.unity zero missing scripts", $"missing={splashMissing}");

        var uiManager = UnityEngine.Object.FindFirstObjectByType<UIManager>(FindObjectsInactive.Include);
        Assert(uiManager != null, "SPLASH UIManager exists");
        Assert(uiManager != null && uiManager.uiInventory != null && uiManager.uiCrafting != null, "UIManager Inventory & Crafting refs wired");

        var furnacePanel = uiManager != null ? uiManager.GetComponentInChildren<FurnacePanelUI>(true) : null;
        Assert(furnacePanel != null, "SPLASH FurnacePanelUI exists");

        // --- TEST 2: Sorting Orders (Help UI > HUDCanvas, Furnace > Inventory > HUD) ---
        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        int hudOrder = -1;
        if (playerPrefab != null)
        {
            var hudCanvasTf = playerPrefab.transform.Find("HUDCanvas");
            if (hudCanvasTf != null && hudCanvasTf.GetComponent<Canvas>() != null)
                hudOrder = hudCanvasTf.GetComponent<Canvas>().sortingOrder;
        }
        int invOrder = uiManager != null && uiManager.transform.Find("UiInventory")?.GetComponent<Canvas>() != null
            ? uiManager.transform.Find("UiInventory").GetComponent<Canvas>().sortingOrder : -1;
        int craftOrder = uiManager != null && uiManager.transform.Find("UiCrafting")?.GetComponent<Canvas>() != null
            ? uiManager.transform.Find("UiCrafting").GetComponent<Canvas>().sortingOrder : -1;
        int furnaceOrder = furnacePanel != null && furnacePanel.GetComponent<Canvas>() != null
            ? furnacePanel.GetComponent<Canvas>().sortingOrder : -1;
        var helpComp = uiManager != null ? uiManager.GetComponentInChildren<CraftingHelpPanelUI>(true) : null;
        int helpOrder = helpComp != null ? helpComp.DrawerSortingOrder : -1;

        Assert(hudOrder == 50, "HUDCanvas sortingOrder == 50", $"order={hudOrder}");
        Assert(invOrder > hudOrder, "UiInventory above HUDCanvas", $"inv={invOrder} > hud={hudOrder}");
        Assert(craftOrder > hudOrder, "UiCrafting above HUDCanvas", $"craft={craftOrder} > hud={hudOrder}");
        Assert(furnaceOrder > invOrder, "FurnacePanel above UiInventory", $"furnace={furnaceOrder} > inv={invOrder}");
        Assert(helpOrder > hudOrder && helpOrder > invOrder && helpOrder > furnaceOrder,
            "Help UI strictly above Health bar, Powerup [P], Inventory, and Furnace",
            $"help={helpOrder}, furnace={furnaceOrder}, inv={invOrder}, hud={hudOrder}");

        // --- TEST 3: Powerup Drawer Icon Size ---
        TestPowerupDrawerSizing(playerPrefab, Assert);

        // --- TEST 4: Inventory Layout (No Weapon/Shield, Preview Above Title, Zero Overlaps, Multi-Resolution) ---
        ValidateInventoryLayout(uiManager?.transform.Find("UiInventory/InventoryPanel")?.gameObject, "SPLASH/InventoryPanel", Assert);
        var invPrefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(InventoryPrefabPath);
        ValidateInventoryLayout(invPrefabAsset, "InventoryPanel.prefab", Assert);
        TestMultiResolutionFit(uiManager?.transform.Find("UiInventory/InventoryPanel")?.gameObject, furnacePanel?.gameObject, Assert);

        // --- TEST 5, 6, 7: Runtime Functional Simulation (Equipment Drag, Durability, Furnace, Save/Load) ---
        RunRuntimeInteractionTests(Assert);

        // --- TEST 8: Check GamePlay.unity has zero missing scripts ---
        Scene gp = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Single);
        int gpMissing = CountMissingScriptsInScene(gp);
        Assert(gpMissing == 0, "GamePlay.unity zero missing scripts", $"missing={gpMissing}");

        sb.AppendLine($"================ SUMMARY: {(failures.Count == 0 ? "ALL PASSED" : failures.Count + " FAILED")} ================");
        Debug.Log(sb.ToString());
        if (failures.Count > 0)
            throw new Exception($"Phase 9B validation failed with {failures.Count} error(s):\n" + string.Join("\n", failures));
    }

    private static void CheckMissingScriptsInPrefab(string path, AssertFn Assert)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) { Assert(false, $"Prefab exists: {path}", "not found"); return; }
        int missing = CountMissingScriptsRecursive(prefab);
        Assert(missing == 0, $"Zero missing scripts in {path}", $"missing={missing}");
    }

    private static int CountMissingScriptsInScene(Scene scene)
    {
        int total = 0;
        foreach (var root in scene.GetRootGameObjects())
            total += CountMissingScriptsRecursive(root);
        return total;
    }

    private static int CountMissingScriptsRecursive(GameObject go)
    {
        int total = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
        foreach (Transform child in go.transform)
            total += CountMissingScriptsRecursive(child.gameObject);
        return total;
    }

    private static void TestPowerupDrawerSizing(GameObject playerPrefab, AssertFn Assert)
    {
        if (playerPrefab == null) { Assert(false, "Player.prefab loaded for Powerup test", "null"); return; }
        GameObject tempCanvasGo = new GameObject("TempPowerupTestCanvas", typeof(RectTransform), typeof(Canvas));
        tempCanvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        ((RectTransform)tempCanvasGo.transform).sizeDelta = new Vector2(1920f, 1080f);

        GameObject instance = UnityEngine.Object.Instantiate(playerPrefab);
        try
        {
            var drawer = instance.GetComponentInChildren<PowerupDrawerUI>(true);
            var grid = instance.GetComponentInChildren<PowerupGridHUD>(true);
            var stats = instance.GetComponentInChildren<PlayerStatProvider>(true);
            Assert(drawer != null && grid != null && stats != null, "PowerupDrawerUI + PowerupGridHUD + PlayerStatProvider present");
            if (drawer == null || grid == null || stats == null) return;

            Assert(drawer.PanelSize.x >= 520f && drawer.PanelSize.y >= 380f, "Powerup Drawer size enlarged", $"panelSize={drawer.PanelSize}");
            Assert(grid.ConfiguredIconSize >= 84f, "PowerupGridHUD iconSize >= 84", $"iconSize={grid.ConfiguredIconSize}");

            // Force Awake/OnEnable initialization in edit-mode batchmode via reflection
            InvokeMethod(stats, "Awake");
            InvokeMethod(grid, "Awake");
            InvokeMethod(drawer, "Awake");
            InvokeMethod(grid, "OnEnable");

            // Grant 12 distinct powerups to ensure ScrollRect prevents shrinking below 74px
            int granted = 0;
            if (stats.Powerups != null && stats.Powerups.Catalog != null)
            {
                foreach (var def in stats.Powerups.Catalog.Definitions)
                {
                    if (def == null) continue;
                    stats.Powerups.TryAdd(def.Code, 2);
                    granted++;
                    if (granted >= 12) break;
                }
            }
            Canvas.ForceUpdateCanvases();
            InvokeMethod(grid, "Render");
            var scroll = drawer.DrawerPanel != null ? drawer.DrawerPanel.GetComponentInChildren<ScrollRect>(true) : null;
            Assert(scroll != null, "Powerup Drawer uses ScrollRect so icons never squish");
            Assert(grid.CurrentCellSize.x >= 74f && grid.CurrentCellSize.y >= 74f,
                "Powerup rendered cell size >= 74x74 with 12 powerups",
                $"granted={granted}, cellSize={grid.CurrentCellSize}");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(instance);
            UnityEngine.Object.DestroyImmediate(tempCanvasGo);
        }
    }

    private static void ValidateInventoryLayout(GameObject invPanel, string label, AssertFn Assert)
    {
        if (invPanel == null) { Assert(false, $"{label} exists", "null"); return; }

        Transform equipRoot = invPanel.transform.Find("EquipmentSlots");
        Assert(equipRoot != null, $"{label} has EquipmentSlots");
        if (equipRoot == null) return;

        bool foundWeaponOrShield = false;
        var slotRects = new Dictionary<string, Rect>();
        int armorCount = 0;
        for (int i = 0; i < equipRoot.childCount; i++)
        {
            Transform c = equipRoot.GetChild(i);
            string n = c.name.ToLowerInvariant();
            if (c.gameObject.activeSelf && (n.Contains("vũ khí") || n.Contains("vu khi") || n.Contains("weapon") ||
                                             n.Contains("khiên") || n.Contains("khien") || n.Contains("shield")))
                foundWeaponOrShield = true;

            var slotUi = c.GetComponent<EquipmentSlotUI>();
            if (slotUi != null && c.gameObject.activeSelf)
            {
                armorCount++;
                slotRects[c.name] = GetPanelLocalRect((RectTransform)c, (RectTransform)invPanel.transform);
            }
        }
        Assert(!foundWeaponOrShield, $"{label}: Weapon & Shield UI slots removed");
        Assert(armorCount == 4, $"{label}: Exactly 4 Armor EquipmentSlotUI active", $"count={armorCount}");

        Rect rawRect = GetPanelLocalRect((RectTransform)invPanel.transform.Find("RawImage"), (RectTransform)invPanel.transform);
        Rect titleRect = GetPanelLocalRect((RectTransform)invPanel.transform.Find("Title"), (RectTransform)invPanel.transform);
        Rect statsRect = GetPanelLocalRect((RectTransform)invPanel.transform.Find("StatsContainer"), (RectTransform)invPanel.transform);
        Rect gridRect = GetPanelLocalRect((RectTransform)invPanel.transform.Find("InventoryGrid"), (RectTransform)invPanel.transform);
        Rect hotbarRect = GetPanelLocalRect((RectTransform)invPanel.transform.Find("InventoryHotbarContainer"), (RectTransform)invPanel.transform);

        Assert(rawRect.yMin > titleRect.yMax, $"{label}: Character preview RawImage is strictly ABOVE Inventory Title",
            $"rawY=[{rawRect.yMin:F1},{rawRect.yMax:F1}], titleY=[{titleRect.yMin:F1},{titleRect.yMax:F1}]");
        Assert(titleRect.yMin > gridRect.yMax, $"{label}: Inventory Title is strictly ABOVE InventoryGrid",
            $"titleYMin={titleRect.yMin:F1}, gridYMax={gridRect.yMax:F1}");

        var allRegions = new Dictionary<string, Rect>(slotRects)
        {
            ["RawImage"] = rawRect,
            ["Title"] = titleRect,
            ["StatsContainer"] = statsRect,
            ["InventoryGrid"] = gridRect,
            ["InventoryHotbar"] = hotbarRect
        };
        string overlapDetail = "";
        var keys = new List<string>(allRegions.Keys);
        for (int a = 0; a < keys.Count; a++)
        {
            for (int b = a + 1; b < keys.Count; b++)
            {
                if (allRegions[keys[a]].Overlaps(allRegions[keys[b]]))
                    overlapDetail += $"{keys[a]}<->{keys[b]}; ";
            }
        }
        Assert(string.IsNullOrEmpty(overlapDetail), $"{label}: Zero overlapping regions", overlapDetail);
        Assert(invPanel.GetComponent<ResponsivePanelScaler>() != null, $"{label}: Has ResponsivePanelScaler");
    }

    private static void TestMultiResolutionFit(GameObject invPanel, GameObject furnacePanel, AssertFn Assert)
    {
        if (invPanel == null || furnacePanel == null) return;
        Vector2[] resolutions =
        {
            new Vector2(1920, 1080),
            new Vector2(1600, 900),
            new Vector2(1280, 720),
            new Vector2(1440, 900),
            new Vector2(1024, 768)
        };

        var invRt = (RectTransform)invPanel.transform;
        var furRt = (RectTransform)furnacePanel.transform;
        bool allFit = true;
        string details = "";
        foreach (var res in resolutions)
        {
            float invScale = Mathf.Clamp(Mathf.Min(1f, (res.x - 48f) / invRt.rect.width, (res.y - 40f) / invRt.rect.height), 0.45f, 1f);
            float invW = invRt.rect.width * invScale;
            float invH = invRt.rect.height * invScale;

            float furScale = Mathf.Clamp(Mathf.Min(1f, (res.x - 40f) / furRt.rect.width, (res.y * 0.40f) / furRt.rect.height), 0.50f, 1f);
            float furW = furRt.rect.width * furScale;
            float furH = furRt.rect.height * furScale;
            float furTopY = (res.y * 0.5f) - (furH * 0.5f) - 16f;
            float furBottomEdge = Mathf.Max(68f, furTopY) - furH * 0.5f;
            float invGridTopEdge = (-125f + 200f) * invScale; // +75 * invScale

            bool fits = invW <= res.x && invH <= res.y && furW <= res.x && (furBottomEdge >= invGridTopEdge - 1f);
            if (!fits) allFit = false;
            details += $"{(int)res.x}x{(int)res.y}(invSc={invScale:F2},furBot={furBottomEdge:F0},gridTop={invGridTopEdge:F0}) ";
        }
        Assert(allFit, "Multi-resolution Inventory & Furnace fit with zero InventoryGrid overlap", details.Trim());
    }

    private static void RunRuntimeInteractionTests(AssertFn Assert)
    {
        // Build isolated runtime rig in memory using real ItemCatalog, InventoryManager, PlayerEquipment, FurnaceController, and UI!
        var catalogGuids = AssetDatabase.FindAssets("t:ItemCatalog");
        ItemCatalog catalog = catalogGuids.Length > 0
            ? AssetDatabase.LoadAssetAtPath<ItemCatalog>(AssetDatabase.GUIDToAssetPath(catalogGuids[0]))
            : null;
        Assert(catalog != null, "ItemCatalog found for runtime tests");
        if (catalog == null) return;

        var testRoot = new GameObject("Phase9B_RuntimeTestRig");
        var eventSystemGo = new GameObject("TestEventSystem", typeof(EventSystem));
        eventSystemGo.transform.SetParent(testRoot.transform);
        var es = eventSystemGo.GetComponent<EventSystem>();

        var managersGo = new GameObject("TestManagers", typeof(ItemDatabase), typeof(InventoryManager));
        managersGo.transform.SetParent(testRoot.transform);
        var db = managersGo.GetComponent<ItemDatabase>();
        SetPrivateField(db, "catalog", catalog);
        InvokeMethod(db, "Awake");
        var inv = managersGo.GetComponent<InventoryManager>();
        InvokeMethod(inv, "Awake");

        // Player with StatProvider & Equipment
        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        GameObject playerInstance = UnityEngine.Object.Instantiate(playerPrefab, testRoot.transform);
        var stats = playerInstance.GetComponentInChildren<PlayerStatProvider>(true);
        var equip = playerInstance.GetComponentInChildren<PlayerEquipment>(true);
        InvokeMethod(stats, "Awake");
        InvokeMethod(equip, "Awake");

        // UI Canvas with InventoryPanel instance
        var canvasGo = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(testRoot.transform);
        canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        ((RectTransform)canvasGo.transform).sizeDelta = new Vector2(1920f, 1080f);

        GameObject invPanelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(InventoryPrefabPath);
        GameObject invPanelInstance = UnityEngine.Object.Instantiate(invPanelPrefab, canvasGo.transform);
        var invUI = invPanelInstance.GetComponentInChildren<InventoryUI>(true);
        if (invUI != null) InvokeMethod(invUI, "Awake");

        // Cache hotbar slots manually so Hotbar ItemSlots have indices 32..38
        var hotbarContainer = invPanelInstance.transform.Find("InventoryHotbarContainer");
        var hotbarSlots = new List<ItemSlot>();
        if (hotbarContainer != null)
        {
            for (int i = 0; i < hotbarContainer.childCount; i++)
            {
                var s = hotbarContainer.GetChild(i).GetComponent<ItemSlot>();
                if (s != null) { s.SetIndex(inv.InventorySize + hotbarSlots.Count); hotbarSlots.Add(s); }
            }
        }
        var invGrid = invPanelInstance.transform.Find("InventoryGrid");
        var invSlots = new List<ItemSlot>();
        if (invGrid != null)
        {
            for (int i = 0; i < invGrid.childCount; i++)
            {
                var s = invGrid.GetChild(i).GetComponent<ItemSlot>();
                if (s != null) { s.SetIndex(invSlots.Count); invSlots.Add(s); }
            }
        }

        // Bind EquipmentSlotUI instances
        var equipUIs = invPanelInstance.GetComponentsInChildren<EquipmentSlotUI>(true);
        foreach (var eui in equipUIs)
        {
            InvokeMethod(eui, "Awake");
            InvokeMethod(eui, "OnEnable");
        }

        try
        {
            // Find 1 armor definition per ArmorSlot + 1 alternate Helmet for swap test
            var armorsBySlot = new Dictionary<ArmorSlot, List<ItemDefinitionSO>>();
            ItemDefinitionSO durableTool1 = null;
            ItemDefinitionSO durableTool2 = null;
            foreach (var def in catalog.Items)
            {
                if (def == null || !def.IsActive) continue;
                if (string.Equals(def.ItemType, "Armor", StringComparison.OrdinalIgnoreCase) && def.Armor != null)
                {
                    if (!armorsBySlot.ContainsKey(def.Armor.slot)) armorsBySlot[def.Armor.slot] = new List<ItemDefinitionSO>();
                    armorsBySlot[def.Armor.slot].Add(def);
                }
                else
                {
                    ItemData idata = db.GetItemById(def.ItemId);
                    if (ItemGameplayRules.GetMaxDurability(idata) > 0)
                    {
                        if (durableTool1 == null) durableTool1 = def;
                        else if (durableTool2 == null) durableTool2 = def;
                    }
                }
            }

            // === TEST A: Equipment Drag & Drop (All 4 slots: Helmet, Torso, Pants, Boots) ===
            bool allEquipDragsPassed = true;
            string equipLog = "";
            foreach (ArmorSlot armorSlot in Enum.GetValues(typeof(ArmorSlot)))
            {
                if (!armorsBySlot.TryGetValue(armorSlot, out var list) || list.Count == 0) continue;
                var def = list[0];
                var slotUI = Array.Find(equipUIs, u => u.Slot == armorSlot);
                if (slotUI == null) { allEquipDragsPassed = false; equipLog += $"missing UI for {armorSlot}; "; continue; }

                // Put in inv slot 0 and equip
                inv.Slots[0].Clear();
                inv.AddItem(db.GetItemById(def.ItemId), 1);
                int srcIdx = inv.FindItem(def.ItemId);
                bool equipped = equip.TryEquipFromInventory(srcIdx, armorSlot);
                slotUI.Render();

                // 1. BeginDrag -> source icon MUST hide while PlayerEquipment retains data!
                var ped = new PointerEventData(es) { button = PointerEventData.InputButton.Left, position = new Vector2(960f, 540f) };
                slotUI.OnBeginDrag(ped);
                bool hidIcon = slotUI.IconImage != null && !slotUI.IconImage.enabled;
                bool keptData = equip.GetId(armorSlot) == def.ItemId;
                bool ghostValid = slotUI.GhostRoot != null && slotUI.GhostRoot.GetComponent<Canvas>().sortingOrder == 32767;

                // 2. Failed drop (dropped inside InventoryPanel, not over a slot) -> MUST restore icon & data!
                slotUI.OnEndDrag(ped);
                bool restoredIcon = slotUI.IconImage != null && slotUI.IconImage.enabled;
                bool restoredData = equip.GetId(armorSlot) == def.ItemId;
                bool ghostCleaned = slotUI.GhostRoot == null && EquipmentSlotUI.ActiveEquipmentDrag == null;

                // 3. Successful drop to Inventory slot 10 via ItemSlot.OnDrop
                slotUI.OnBeginDrag(ped);
                ped.pointerDrag = slotUI.gameObject;
                invSlots[10].OnDrop(ped);
                bool movedToInv = equip.GetId(armorSlot) == 0 && inv.Slots[10].ItemId == def.ItemId && inv.Slots[10].Amount == 1;

                // 4. Re-equip and drop to Hotbar slot 32 (hotbar index 0) via ItemSlot.OnDrop
                bool reEquipped = equip.TryEquipFromInventory(10, armorSlot);
                slotUI.OnBeginDrag(ped);
                ped.pointerDrag = slotUI.gameObject;
                hotbarSlots[0].OnDrop(ped);
                bool movedToHotbar = equip.GetId(armorSlot) == 0 && inv.Slots[32].ItemId == def.ItemId && inv.Slots[32].Amount == 1;

                // Clean slot 32 back to equipped for Save/Load test later
                equip.TryEquipFromInventory(32, armorSlot);

                bool slotOk = equipped && hidIcon && keptData && ghostValid && restoredIcon && restoredData && ghostCleaned && movedToInv && reEquipped && movedToHotbar;
                if (!slotOk)
                {
                    allEquipDragsPassed = false;
                    equipLog += $"{armorSlot}(eq={equipped},hid={hidIcon},kept={keptData},gh={ghostValid},rstI={restoredIcon},rstD={restoredData},cln={ghostCleaned},inv={movedToInv},hb={movedToHotbar}); ";
                }
            }
            Assert(allEquipDragsPassed, "All 4 Equipment slots (Helmet/Torso/Pants/Boots): Hide icon on drag, restore on fail, drop to Inv & Hotbar", equipLog);

            // === TEST B: Durability Preservation + DragGhost Durability Bar ===
            if (durableTool1 != null && durableTool2 != null)
            {
                inv.Slots[5].Clear();
                inv.Slots[6].Clear();
                inv.Slots[33].Clear();
                ItemData t1 = db.GetItemById(durableTool1.ItemId);
                ItemData t2 = db.GetItemById(durableTool2.ItemId);
                int max1 = ItemGameplayRules.GetMaxDurability(t1);
                int max2 = ItemGameplayRules.GetMaxDurability(t2);
                inv.Slots[5].ItemId = t1.id; inv.Slots[5].ItemCode = t1.itemCode; inv.Slots[5].ItemName = t1.name; inv.Slots[5].Amount = 1; inv.Slots[5].MaxStack = 1;
                inv.Slots[5].InitializeDurability(t1, Mathf.Max(1, max1 / 3));
                inv.Slots[6].ItemId = t2.id; inv.Slots[6].ItemCode = t2.itemCode; inv.Slots[6].ItemName = t2.name; inv.Slots[6].Amount = 1; inv.Slots[6].MaxStack = 1;
                inv.Slots[6].InitializeDurability(t2, Mathf.Max(1, (max2 * 2) / 3));

                int expectedCur1 = inv.Slots[5].CurrentDurability;
                int expectedCur2 = inv.Slots[6].CurrentDurability;

                // Test DragGhost has DurabilityBar on DraggableItem
                var dragComp = invSlots[5].GetComponentInChildren<DraggableItem>(true);
                if (dragComp != null) InvokeMethod(dragComp, "Awake");
                var ped = new PointerEventData(es) { button = PointerEventData.InputButton.Left, position = new Vector2(960f, 540f) };
                dragComp.OnBeginDrag(ped);
                bool ghostHasDurBar = dragComp.DragGhostObject != null && dragComp.DragGhostObject.transform.Find("DurabilityBar") != null &&
                                      dragComp.DragGhostObject.transform.Find("DurabilityBar").gameObject.activeSelf;

                // Drop tool1 onto Hotbar slot 33 via ItemSlot.OnDrop
                ped.pointerDrag = dragComp.gameObject;
                hotbarSlots[1].OnDrop(ped);
                bool hotbarPreserved = inv.Slots[5].isEmpty() && inv.Slots[33].ItemId == t1.id &&
                                       inv.Slots[33].CurrentDurability == expectedCur1 && inv.Slots[33].MaxDurability == max1;

                // Swap Hotbar slot 33 (tool1) with Inventory slot 6 (tool2)
                inv.MoveSwapOrMergeItem(33, 6);
                bool swapPreserved = inv.Slots[6].ItemId == t1.id && inv.Slots[6].CurrentDurability == expectedCur1 &&
                                     inv.Slots[33].ItemId == t2.id && inv.Slots[33].CurrentDurability == expectedCur2;

                Assert(ghostHasDurBar, "DragGhost renders active DurabilityBar for durable item");
                Assert(hotbarPreserved && swapPreserved, "Durability preserved across Inventory <-> Hotbar drag & swap",
                    $"tool1={inv.Slots[6].CurrentDurability}/{max1}, tool2={inv.Slots[33].CurrentDurability}/{max2}");
            }
            else
            {
                Assert(false, "Found durable tools in catalog for durability test");
            }

            // === TEST C: Furnace Full Stack, Partial Stack, Cursor Click, Invalid Drop Rejection, Smelt, Close Safety ===
            TestFurnaceFlow(testRoot.transform, canvasGo.transform, es, db, inv, invSlots, durableTool1, Assert);

            // === TEST D: Save/Load Round-Trip for Equipment + Inventory Durability ===
            EquipmentSnapshot eqSnap = equip.Capture();
            string eqJson = JsonUtility.ToJson(eqSnap);
            int savedHelmet = equip.GetId(ArmorSlot.Helmet);
            int savedTorso = equip.GetId(ArmorSlot.Torso);
            int savedPants = equip.GetId(ArmorSlot.Pants);
            int savedBoots = equip.GetId(ArmorSlot.Boots);
            float defenseBefore = stats.GetStat(StatType.Defense);

            // Clear equipment, then restore from JSON
            equip.TryRestore(new EquipmentSnapshot());
            bool clearedEq = equip.GetId(ArmorSlot.Helmet) == 0 && equip.GetId(ArmorSlot.Boots) == 0;
            EquipmentSnapshot reloaded = JsonUtility.FromJson<EquipmentSnapshot>(eqJson);
            bool restoredEq = equip.TryRestore(reloaded);
            float defenseAfter = stats.GetStat(StatType.Defense);

            Assert(clearedEq && restoredEq &&
                   equip.GetId(ArmorSlot.Helmet) == savedHelmet &&
                   equip.GetId(ArmorSlot.Torso) == savedTorso &&
                   equip.GetId(ArmorSlot.Pants) == savedPants &&
                   equip.GetId(ArmorSlot.Boots) == savedBoots &&
                   Mathf.Approximately(defenseBefore, defenseAfter),
                "Equipment Save/Load JSON round-trip preserves all 4 slots & Defense stat",
                $"defBefore={defenseBefore}, defAfter={defenseAfter}");
        }
        finally
        {
            DraggableItem.CancelActiveDrag();
            EquipmentSlotUI.CancelActiveDrag();
            UnityEngine.Object.DestroyImmediate(testRoot);
        }
    }

    private static void TestFurnaceFlow(
        Transform testRoot, Transform canvasTf, EventSystem es,
        ItemDatabase db, InventoryManager inv, List<ItemSlot> invSlots,
        ItemDefinitionSO nonSmeltableTool, AssertFn Assert)
    {
        var recipesCsv = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/ManhInGame/Data/Furnace/SmeltingRecipes.csv");
        var fuelCsv = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/ManhInGame/Data/Furnace/FurnaceFuel.csv");
        if (recipesCsv == null || fuelCsv == null)
        {
            // Search by filename
            foreach (var g in AssetDatabase.FindAssets("SmeltingRecipes t:TextAsset"))
                recipesCsv = AssetDatabase.LoadAssetAtPath<TextAsset>(AssetDatabase.GUIDToAssetPath(g));
            foreach (var g in AssetDatabase.FindAssets("FurnaceFuel t:TextAsset"))
                fuelCsv = AssetDatabase.LoadAssetAtPath<TextAsset>(AssetDatabase.GUIDToAssetPath(g));
        }
        Assert(recipesCsv != null && fuelCsv != null, "Furnace CSV data tables located");
        if (recipesCsv == null || fuelCsv == null) return;

        var furnaceGo = new GameObject("TestFurnace", typeof(FurnaceController));
        furnaceGo.transform.SetParent(testRoot);
        var furnace = furnaceGo.GetComponent<FurnaceController>();
        bool initOk = furnace.ConfigureTables(recipesCsv, fuelCsv);
        Assert(initOk, "FurnaceController initialized from CSV tables");

        // Build FurnacePanelUI via FurnaceUIBuilder
        var panelGo = new GameObject("FurnacePanel", typeof(RectTransform), typeof(Image), typeof(FurnacePanelUI));
        panelGo.transform.SetParent(canvasTf, false);
        var panelUI = panelGo.GetComponent<FurnacePanelUI>();
        FurnaceUIBuilder.ApplyRedesignedLayout(panelGo, panelUI);
        panelUI.Bind(furnace);

        var oreTarget = panelGo.transform.Find("OreInput").GetComponent<FurnaceDropTarget>();
        var fuelTarget = panelGo.transform.Find("FuelInput").GetComponent<FurnaceDropTarget>();
        var outputClick = panelGo.transform.Find("Output").GetComponent<FurnaceOutputClick>();

        // Resolve first valid ore & coal fuel from recipes
        var recipe = furnace.RecipeInfos[0];
        ItemData oreItem = db.GetItemById(recipe.inputId);
        ItemDefinitionSO coalDef = db.Catalog.GetByCode("coal") ?? db.Catalog.GetByCode("wood");
        ItemData fuelItem = coalDef != null ? db.GetItemById(coalDef.ItemId) : null;

        // Clear slots 12, 13, 14 for clean Furnace test
        inv.Slots[12].Clear(); inv.Slots[13].Clear(); inv.Slots[14].Clear();
        inv.Slots[12].ItemId = oreItem.id; inv.Slots[12].ItemCode = oreItem.itemCode; inv.Slots[12].ItemName = oreItem.name; inv.Slots[12].Amount = 10; inv.Slots[12].MaxStack = oreItem.maxStack;
        inv.Slots[13].ItemId = fuelItem.id; inv.Slots[13].ItemCode = fuelItem.itemCode; inv.Slots[13].ItemName = fuelItem.name; inv.Slots[13].Amount = 5; inv.Slots[13].MaxStack = fuelItem.maxStack;

        // 1. Mid-drag right-click places 1 ore, then drop remaining 9 -> total 10 ore in Furnace, 0 in slot 12
        var oreDrag = invSlots[12].GetComponentInChildren<DraggableItem>(true);
        InvokeMethod(oreDrag, "Awake");
        var ped = new PointerEventData(es) { button = PointerEventData.InputButton.Left, position = new Vector2(960f, 540f) };
        oreDrag.OnBeginDrag(ped);
        var rPed = new PointerEventData(es) { button = PointerEventData.InputButton.Right, position = new Vector2(960f, 540f) };
        oreTarget.OnPointerDown(rPed);
        bool partialMidDrag = furnace.OreAmount == 1 && oreDrag.RemainingDragAmount == 9 && inv.Slots[12].Amount == 9;
        ped.pointerDrag = oreDrag.gameObject;
        oreTarget.OnDrop(ped);
        bool fullRemainderDrag = furnace.OreAmount == 10 && inv.Slots[12].isEmpty() && DraggableItem.ActiveDrag == null;

        // 2. Partial stack via CursorSlot right-click split (slot 13 has 5 fuel -> split 2 onto cursor)
        inv.HandleRightClick(13); // cursor=2, slot13=3
        fuelTarget.OnPointerClick(new PointerEventData(es) { button = PointerEventData.InputButton.Right }); // deposits 1
        bool cursorRightDeposit = furnace.FuelAmount == 1 && inv.CursorSlot.Amount == 1;
        fuelTarget.OnPointerClick(new PointerEventData(es) { button = PointerEventData.InputButton.Left }); // deposits remaining 1
        bool cursorLeftDeposit = furnace.FuelAmount == 2 && inv.CursorSlot.isEmpty();

        // 3. Invalid drop rejection (drag non-smeltable tool onto OreInput & Output -> tool stays in slot 14, not lost!)
        bool invalidDropSafe = true;
        if (nonSmeltableTool != null)
        {
            ItemData toolData = db.GetItemById(nonSmeltableTool.ItemId);
            inv.Slots[14].ItemId = toolData.id; inv.Slots[14].ItemCode = toolData.itemCode; inv.Slots[14].ItemName = toolData.name;
            inv.Slots[14].Amount = 1; inv.Slots[14].MaxStack = 1;
            var toolDrag = invSlots[14].GetComponentInChildren<DraggableItem>(true);
            InvokeMethod(toolDrag, "Awake");
            toolDrag.OnBeginDrag(ped);
            ped.pointerDrag = toolDrag.gameObject;
            oreTarget.OnDrop(ped);
            invalidDropSafe = inv.Slots[14].ItemId == toolData.id && inv.Slots[14].Amount == 1 && DraggableItem.ActiveDrag == null;

            // Also test dropping on Output & Panel background
            toolDrag.OnBeginDrag(ped);
            outputClick.OnDrop(ped);
            invalidDropSafe &= inv.Slots[14].ItemId == toolData.id && DraggableItem.ActiveDrag == null;
            toolDrag.OnBeginDrag(ped);
            panelUI.OnDrop(ped);
            invalidDropSafe &= inv.Slots[14].ItemId == toolData.id && DraggableItem.ActiveDrag == null;
        }

        // 4. Smelt tick + Collect output
        furnace.Tick(recipe.seconds * 2.5f);
        int produced = furnace.OutputAmount;
        int beforeCount = inv.CountItem(recipe.outputId);
        outputClick.OnPointerClick(new PointerEventData(es) { button = PointerEventData.InputButton.Left });
        int afterCount = inv.CountItem(recipe.outputId);
        bool smeltAndCollectOk = produced >= 2 && furnace.OutputAmount == 0 && (afterCount - beforeCount) == produced;

        // 5. Close UI while holding partial stack on CursorSlot -> TryReturnCursorToInventory safely returns all items!
        inv.HandleRightClick(13); // slot 13 had 3 fuel -> cursor gets 1, slot 13 has 2
        int totalFuelBeforeClose = inv.Slots[13].Amount + inv.CursorSlot.Amount;
        bool returnedOk = inv.TryReturnCursorToInventory();
        bool closeCursorSafe = returnedOk && inv.CursorSlot.isEmpty() && inv.CountItem(fuelItem.id) >= totalFuelBeforeClose;

        Assert(partialMidDrag && fullRemainderDrag, "Furnace mid-drag right-click (1 item) + remainder drop exact conservation",
            $"oreInFurnace={furnace.OreAmount}");
        Assert(cursorRightDeposit && cursorLeftDeposit, "Furnace CursorSlot right-click (1) & left-click (all) partial stack deposit");
        Assert(invalidDropSafe, "Furnace invalid drops (OreInput, Output, PanelBg) cleanly cancelled with zero item loss");
        Assert(smeltAndCollectOk, "Furnace smelting progress + click Output collects exact quantity",
            $"produced={produced}, deltaInv={afterCount - beforeCount}");
        Assert(closeCursorSafe, "Closing UI with partial stack on CursorSlot returns 100% of items safely to Inventory");
    }

    private static Rect GetPanelLocalRect(RectTransform target, RectTransform panel)
    {
        Vector3[] corners = new Vector3[4];
        target.GetWorldCorners(corners);
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);
        for (int i = 0; i < 4; i++)
        {
            Vector3 local = panel.InverseTransformPoint(corners[i]);
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private static void InvokeMethod(object obj, string methodName)
    {
        if (obj == null) return;
        var m = obj.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        m?.Invoke(obj, null);
    }

    private static void SetPrivateField(object obj, string fieldName, object value)
    {
        if (obj == null) return;
        var f = obj.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        f?.SetValue(obj, value);
    }
}
#endif
