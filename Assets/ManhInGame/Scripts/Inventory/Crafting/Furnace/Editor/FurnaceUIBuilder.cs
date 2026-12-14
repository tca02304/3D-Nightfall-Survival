#if UNITY_EDITOR
using Nightfall.Crafting;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class FurnaceUIBuilder
{
    private const string InventoryPanelPrefabPath = "Assets/ManhInGame/Prefabs/InventoryPanel.prefab";
    private const string CursorItemPrefabPath = "Assets/ManhInGame/Prefabs/CursorItem.prefab";

    // Build a standalone FurnacePanel with Furnace, Inventory, and Hotbar sections sharing the unified Drag & Drop system.
    [MenuItem("Nightfall/Setup/Create Furnace Panel In Selected Canvas")]
    public static void Build()
    {
        GameObject selected = Selection.activeGameObject;
        Canvas canvas = selected != null ? selected.GetComponent<Canvas>() : null;
        if (canvas == null) { EditorUtility.DisplayDialog("Furnace UI", "Select a Canvas GameObject in Hierarchy first.", "OK"); return; }
        if (canvas.transform.Find("FurnacePanel") != null)
        { EditorUtility.DisplayDialog("Furnace UI", "FurnacePanel already exists. Choose the upgrade menu instead.", "OK"); return; }

        GameObject panel = Element("FurnacePanel", canvas.transform, new Vector2(860f, 890f), Vector2.zero);
        panel.AddComponent<Image>();
        var ui = panel.AddComponent<FurnacePanelUI>();
        ApplyRedesignedLayout(panel, ui);
        panel.SetActive(false);
        Undo.RegisterCreatedObjectUndo(panel, "Create Furnace Panel");
        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        Selection.activeGameObject = panel;
        Debug.Log("[Furnace] Phase 9C standalone FurnacePanel created.", panel);
    }

    // Upgrade the existing FurnacePanel in place without replacing its GameObject or UIManager reference.
    [MenuItem("Nightfall/Setup/Upgrade Existing Furnace Panel To Phase 9C")]
    public static void Upgrade()
    {
        var go = Selection.activeGameObject;
        var panel = go != null ? go.GetComponent<FurnacePanelUI>() : null;
        if (panel == null)
        { EditorUtility.DisplayDialog("Furnace UI", "Select the existing FurnacePanel with FurnacePanelUI.", "OK"); return; }
        Undo.RecordObject(panel.gameObject, "Upgrade Furnace Panel");
        ApplyRedesignedLayout(panel.gameObject, panel);
        EditorSceneManager.MarkSceneDirty(panel.gameObject.scene);
        Debug.Log("[Furnace] Existing FurnacePanel upgraded to Phase 9C standalone layout.", panel);
    }

    // Deterministic in-place layout upgrade usable from both MenuItem and Batchmode automation.
    public static void ApplyRedesignedLayout(GameObject panelGo, FurnacePanelUI ui)
    {
        if (panelGo == null || ui == null) return;

        // Preserve existing TMP font if present so typography matches the rest of the project.
        TMP_FontAsset sharedFont = null;
        foreach (var existingTmp in panelGo.GetComponentsInChildren<TMP_Text>(true))
        {
            if (existingTmp.font != null) { sharedFont = existingTmp.font; break; }
        }

        // Remove legacy children so layout stays clean and non-duplicated.
        for (int i = panelGo.transform.childCount - 1; i >= 0; i--)
        {
            Object.DestroyImmediate(panelGo.transform.GetChild(i).gameObject);
        }

        // Force UI layer (5) on the entire FurnacePanel hierarchy.
        panelGo.layer = 5;

        const float panelW = 860f;
        const float panelH = 890f;

        var panelRt = (RectTransform)panelGo.transform;
        panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(panelW, panelH);
        panelRt.anchoredPosition = Vector2.zero;
        panelRt.localScale = Vector3.one;

        var panelBg = panelGo.GetComponent<Image>();
        if (panelBg == null) panelBg = panelGo.AddComponent<Image>();
        panelBg.sprite = null;
        panelBg.color = new Color(0.08f, 0.09f, 0.13f, 0.97f);
        panelBg.raycastTarget = true;

        var outline = panelGo.GetComponent<Outline>();
        if (outline == null) outline = panelGo.AddComponent<Outline>();
        outline.effectColor = new Color(0.88f, 0.56f, 0.22f, 0.85f);
        outline.effectDistance = new Vector2(2f, -2f);

        // Ensure dedicated override Canvas above HUD (50) and Inventory (100), below Cursor (500) and DragGhost (32767).
        var canvas = panelGo.GetComponent<Canvas>();
        if (canvas == null) canvas = panelGo.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 115;
        if (panelGo.GetComponent<GraphicRaycaster>() == null)
            panelGo.AddComponent<GraphicRaycaster>();

        // Ensure responsive scaling across all aspect ratios without clipping off-screen.
        var scaler = panelGo.GetComponent<ResponsivePanelScaler>();
        if (scaler == null) scaler = panelGo.AddComponent<ResponsivePanelScaler>();
        var scalerSo = new SerializedObject(scaler);
        var hPad = scalerSo.FindProperty("horizontalPadding");
        var vPad = scalerSo.FindProperty("verticalPadding");
        if (hPad != null) hPad.floatValue = 16f;
        if (vPad != null) vPad.floatValue = 16f;
        scalerSo.ApplyModifiedPropertiesWithoutUndo();

        // ---------------------------------------------------------------------
        // 1. HEADER BAR (y = [+399, +445])
        // ---------------------------------------------------------------------
        var headerGo = Element("HeaderBar", panelGo.transform, new Vector2(panelW, 46f), new Vector2(0f, 422f));
        headerGo.AddComponent<Image>().color = new Color(0.14f, 0.11f, 0.10f, 0.99f);
        var headerAccent = Element("HeaderAccent", headerGo.transform, new Vector2(panelW, 2f), new Vector2(0f, -22f));
        headerAccent.AddComponent<Image>().color = new Color(0.92f, 0.58f, 0.20f, 0.85f);

        var title = Label("Title", headerGo.transform, "FURNACE", new Vector2(-10f, 0f), new Vector2(360f, 34f), 24, sharedFont);
        title.fontStyle = FontStyles.Bold;
        title.color = new Color(0.98f, 0.76f, 0.32f, 1f);
        title.alignment = TextAlignmentOptions.Center;

        var close = ButtonAt(headerGo.transform, "Close", "X", new Vector2(panelW * 0.5f - 28f, 0f), new Vector2(40f, 32f),
            new Color(0.72f, 0.22f, 0.20f, 0.98f), sharedFont);
        UnityEditor.Events.UnityEventTools.AddPersistentListener(close.onClick, ui.ClosePanel);

        // ---------------------------------------------------------------------
        // 2. FURNACE SMELTING AREA (y = [+115, +390])
        // ---------------------------------------------------------------------
        var furnaceZone = Element("FurnaceArea", panelGo.transform, new Vector2(790f, 266f), new Vector2(0f, 254f));
        var furnaceZoneBg = furnaceZone.AddComponent<Image>();
        furnaceZoneBg.color = new Color(0.11f, 0.12f, 0.16f, 0.94f);
        furnaceZoneBg.raycastTarget = false;
        var furnaceZoneOutline = furnaceZone.AddComponent<Outline>();
        furnaceZoneOutline.effectColor = new Color(0.45f, 0.34f, 0.20f, 0.65f);
        furnaceZoneOutline.effectDistance = new Vector2(1f, -1f);

        // Left Column: Ore Input (top) -> Flame Indicator -> Fuel Input (bottom)
        var ore = Slot(panelGo.transform, "OreInput", "INPUT", new Vector2(-215f, 322f), new Vector2(88f, 88f),
            new Color(0.14f, 0.16f, 0.22f, 1f), new Color(0.55f, 0.62f, 0.74f, 0.85f), ui,
            FurnaceSlotKind.Ore, FurnaceDropTarget.FurnaceInput.Ore, sharedFont);

        var flameGo = Element("FlameBadge", panelGo.transform, new Vector2(126f, 22f), new Vector2(-215f, 256f));
        var flameImg = flameGo.AddComponent<Image>();
        flameImg.color = new Color(0.28f, 0.30f, 0.36f, 0.72f);
        flameImg.raycastTarget = false;
        var fuelLabel = Label("BurnCredits", flameGo.transform, "Fuel credits: 0", Vector2.zero, new Vector2(120f, 20f), 11, sharedFont);
        fuelLabel.fontStyle = FontStyles.Bold;
        fuelLabel.color = new Color(1f, 0.95f, 0.84f, 1f);

        var fuel = Slot(panelGo.transform, "FuelInput", "FUEL", new Vector2(-215f, 178f), new Vector2(88f, 88f),
            new Color(0.16f, 0.13f, 0.12f, 1f), new Color(0.86f, 0.46f, 0.18f, 0.85f), ui,
            FurnaceSlotKind.Fuel, FurnaceDropTarget.FurnaceInput.Fuel, sharedFont);

        // Center Zone: Progress Bar + % + Status
        var percentLbl = Label("ProgressPercent", panelGo.transform, "IDLE", new Vector2(0f, 286f), new Vector2(230f, 24f), 15, sharedFont);
        percentLbl.fontStyle = FontStyles.Bold;
        percentLbl.color = new Color(0.96f, 0.80f, 0.44f, 1f);

        var bar = Element("Progress", panelGo.transform, new Vector2(230f, 22f), new Vector2(0f, 256f));
        var slider = bar.AddComponent<Slider>();
        slider.interactable = false;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.transition = Selectable.Transition.None;

        var bg = Element("Background", bar.transform, new Vector2(230f, 22f), Vector2.zero);
        bg.AddComponent<Image>().color = new Color(0.13f, 0.15f, 0.20f, 1f);
        var bgOutline = bg.AddComponent<Outline>();
        bgOutline.effectColor = new Color(0.42f, 0.46f, 0.56f, 0.75f);
        bgOutline.effectDistance = new Vector2(1f, -1f);

        var fillArea = Element("Fill Area", bar.transform, new Vector2(224f, 16f), Vector2.zero);
        var fill = Element("Fill", fillArea.transform, Vector2.zero, Vector2.zero);
        var fillRt = (RectTransform)fill.transform;
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.sizeDelta = Vector2.zero;
        var fillImg = fill.AddComponent<Image>();
        fillImg.color = new Color(0.96f, 0.58f, 0.16f, 1f);
        fillImg.raycastTarget = false;
        slider.fillRect = fillRt;
        slider.targetGraphic = fillImg;

        var statusLbl = Label("StatusLabel", panelGo.transform, "Waiting for input", new Vector2(0f, 214f), new Vector2(260f, 44f), 13, sharedFont);
        statusLbl.color = new Color(0.80f, 0.86f, 0.94f, 1f);
        statusLbl.textWrappingMode = TextWrappingModes.Normal;

        // Right Column: Output Slot (draggable + click to collect)
        var output = Slot(panelGo.transform, "Output", "OUTPUT", new Vector2(215f, 256f), new Vector2(112f, 112f),
            new Color(0.15f, 0.14f, 0.11f, 1f), new Color(0.96f, 0.76f, 0.28f, 0.92f), ui,
            FurnaceSlotKind.Output, null, sharedFont);
        var click = output.root.AddComponent<FurnaceOutputClick>();
        var clickSo = new SerializedObject(click);
        clickSo.FindProperty("panel").objectReferenceValue = ui;
        clickSo.ApplyModifiedPropertiesWithoutUndo();

        var collectHint = Label("CollectHint", panelGo.transform, "Click or Drag to collect", new Vector2(215f, 182f), new Vector2(190f, 24f), 12, sharedFont);
        collectHint.fontStyle = FontStyles.Bold;
        collectHint.color = new Color(0.44f, 0.96f, 0.58f, 1f);
        collectHint.gameObject.SetActive(false);

        // ---------------------------------------------------------------------
        // 3. EMBEDDED INVENTORY & HOTBAR SECTIONS (Reusing existing InventoryUI & HotbarUI!)
        // ---------------------------------------------------------------------
        var invHeader = Label("InventorySectionTitle", panelGo.transform, "INVENTORY", new Vector2(-318f, 94f), new Vector2(160f, 24f), 14, sharedFont);
        invHeader.fontStyle = FontStyles.Bold;
        invHeader.alignment = TextAlignmentOptions.Left;
        invHeader.color = new Color(0.88f, 0.84f, 0.74f, 0.95f);

        var hotbarHeader = Label("HotbarSectionTitle", panelGo.transform, "HOTBAR", new Vector2(-318f, -296f), new Vector2(160f, 24f), 14, sharedFont);
        hotbarHeader.fontStyle = FontStyles.Bold;
        hotbarHeader.alignment = TextAlignmentOptions.Left;
        hotbarHeader.color = new Color(0.96f, 0.78f, 0.40f, 0.95f);

        BuildEmbeddedInventoryAndHotbar(panelGo, sharedFont);

        // ---------------------------------------------------------------------
        // 4. BOTTOM FOOTER HINT STRIP (y = [-445, -413])
        // ---------------------------------------------------------------------
        var footerGo = Element("FooterBar", panelGo.transform, new Vector2(panelW, 32f), new Vector2(0f, -429f));
        footerGo.AddComponent<Image>().color = new Color(0.05f, 0.06f, 0.09f, 0.96f);
        var help = Label("Help", footerGo.transform,
            "Drag & Drop between Furnace, Inventory & Hotbar   |   Right-Click: Place 1 / Split   |   Click or Drag Output",
            Vector2.zero, new Vector2(panelW - 24f, 24f), 12, sharedFont);
        help.color = new Color(0.72f, 0.78f, 0.88f, 0.92f);

        // Wire all FurnacePanelUI serialized fields cleanly.
        SerializedObject so = new SerializedObject(ui);
        so.FindProperty("oreIcon").objectReferenceValue = ore.icon;
        so.FindProperty("fuelIcon").objectReferenceValue = fuel.icon;
        so.FindProperty("outputIcon").objectReferenceValue = output.icon;
        so.FindProperty("oreCount").objectReferenceValue = ore.count;
        so.FindProperty("fuelCount").objectReferenceValue = fuel.count;
        so.FindProperty("outputCount").objectReferenceValue = output.count;
        so.FindProperty("remainingFuelLabel").objectReferenceValue = fuelLabel;
        so.FindProperty("statusLabel").objectReferenceValue = statusLbl;
        so.FindProperty("progress").objectReferenceValue = slider;
        so.FindProperty("panelSortingOrder").intValue = 115;
        so.FindProperty("flameIndicator").objectReferenceValue = flameImg;
        so.FindProperty("progressPercentLabel").objectReferenceValue = percentLbl;
        so.FindProperty("collectHintLabel").objectReferenceValue = collectHint;
        so.ApplyModifiedPropertiesWithoutUndo();

        SetLayerRecursive(panelGo, 5);
    }

    private static void BuildEmbeddedInventoryAndHotbar(GameObject panelGo, TMP_FontAsset sharedFont)
    {
        GameObject invPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(InventoryPanelPrefabPath);
        GameObject cursorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CursorItemPrefabPath);

        Transform invGridTf = null;
        Transform hotbarTf = null;

        if (invPrefab != null)
        {
            Transform srcGrid = invPrefab.transform.Find("InventoryGrid");
            if (srcGrid != null)
            {
                GameObject clonedGrid = Object.Instantiate(srcGrid.gameObject, panelGo.transform);
                clonedGrid.name = "InventoryGrid";
                var grt = (RectTransform)clonedGrid.transform;
                grt.anchorMin = grt.anchorMax = new Vector2(0.5f, 0.5f);
                grt.pivot = new Vector2(0.5f, 0.5f);
                grt.anchoredPosition = new Vector2(0f, -96f);
                grt.sizeDelta = new Vector2(760f, 360f);
                grt.localScale = Vector3.one;

                var glg = clonedGrid.GetComponent<GridLayoutGroup>();
                if (glg != null)
                {
                    glg.cellSize = new Vector2(82f, 82f);
                    glg.spacing = new Vector2(10f, 10f);
                    glg.childAlignment = TextAnchor.MiddleCenter;
                }
                invGridTf = clonedGrid.transform;
            }

            Transform srcHotbar = invPrefab.transform.Find("InventoryHotbarContainer");
            if (srcHotbar != null)
            {
                GameObject clonedHotbar = Object.Instantiate(srcHotbar.gameObject, panelGo.transform);
                clonedHotbar.name = "InventoryHotbarContainer";
                var hrt = (RectTransform)clonedHotbar.transform;
                hrt.anchorMin = hrt.anchorMax = new Vector2(0.5f, 0.5f);
                hrt.pivot = new Vector2(0.5f, 0.5f);
                hrt.anchoredPosition = new Vector2(0f, -356f);
                hrt.sizeDelta = new Vector2(760f, 92f);
                hrt.localScale = Vector3.one;

                var hlg = clonedHotbar.GetComponent<HorizontalLayoutGroup>();
                if (hlg != null)
                {
                    hlg.spacing = 10f;
                    hlg.childAlignment = TextAnchor.MiddleCenter;
                }
                var hGlg = clonedHotbar.GetComponent<GridLayoutGroup>();
                if (hGlg != null)
                {
                    hGlg.cellSize = new Vector2(82f, 82f);
                    hGlg.spacing = new Vector2(10f, 10f);
                    hGlg.childAlignment = TextAnchor.MiddleCenter;
                }
                hotbarTf = clonedHotbar.transform;
            }
        }

        // Reuse existing InventoryUI on FurnacePanel (bound to embedded InventoryGrid + CursorItem)
        GameObject cursorObj = null;
        ItemUI cursorUI = null;
        if (cursorPrefab != null)
        {
            cursorObj = Object.Instantiate(cursorPrefab, panelGo.transform);
            cursorObj.name = "CursorItem";
            cursorObj.SetActive(false);
            cursorUI = cursorObj.GetComponent<ItemUI>();
            // Strip any redundant DraggableItem on CursorItem so it can never intercept drags.
            foreach (var d in cursorObj.GetComponentsInChildren<DraggableItem>(true))
                Object.DestroyImmediate(d);
            foreach (var g in cursorObj.GetComponentsInChildren<Graphic>(true))
                g.raycastTarget = false;
        }

        var invUi = panelGo.GetComponent<InventoryUI>();
        if (invUi == null) invUi = panelGo.AddComponent<InventoryUI>();
        var invUiSo = new SerializedObject(invUi);
        invUiSo.FindProperty("inventoryGrid").objectReferenceValue = invGridTf;
        invUiSo.FindProperty("cursorObj").objectReferenceValue = cursorObj;
        invUiSo.FindProperty("cursorUI").objectReferenceValue = cursorUI;
        invUiSo.ApplyModifiedPropertiesWithoutUndo();

        // Reuse existing HotbarUI on FurnacePanel (bound to embedded InventoryHotbarContainer)
        var hotbarUi = panelGo.GetComponent<HotbarUI>();
        if (hotbarUi == null) hotbarUi = panelGo.AddComponent<HotbarUI>();
        var hotbarUiSo = new SerializedObject(hotbarUi);
        hotbarUiSo.FindProperty("hotbarGrid").objectReferenceValue = hotbarTf;
        hotbarUiSo.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject Element(string name, Transform parent, Vector2 size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = pos;
        return go;
    }

    private static TMP_Text Label(string name, Transform parent, string value, Vector2 pos, Vector2 size, int fontSize, TMP_FontAsset font)
    {
        var go = Element(name, parent, size, pos);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = value;
        tmp.fontSize = fontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static (GameObject root, Image icon, TMP_Text count) Slot(
        Transform parent, string name, string title, Vector2 pos, Vector2 size,
        Color bgColor, Color borderColor, FurnacePanelUI panel,
        FurnaceSlotKind slotKind, FurnaceDropTarget.FurnaceInput? input, TMP_FontAsset font)
    {
        var go = Element(name, parent, size, pos);
        var bg = go.AddComponent<Image>();
        bg.color = bgColor;
        bg.raycastTarget = true;

        var outline = go.AddComponent<Outline>();
        outline.effectColor = borderColor;
        outline.effectDistance = new Vector2(2f, -2f);

        var titleLbl = Label("Label", go.transform, title, new Vector2(0f, size.y * 0.5f + 11f), new Vector2(120f, 18f), 12, font);
        titleLbl.fontStyle = FontStyles.Bold;
        titleLbl.color = new Color(0.88f, 0.91f, 0.96f, 0.95f);

        float iconDim = Mathf.Round(size.x * 0.72f);
        var iconGo = Element("ItemIcon", go.transform, new Vector2(iconDim, iconDim), Vector2.zero);
        var icon = iconGo.AddComponent<Image>();
        icon.raycastTarget = false;
        icon.preserveAspect = true;
        icon.enabled = false;

        var count = Label("Amount", go.transform, "", new Vector2(size.x * 0.5f - 24f, -size.y * 0.5f + 14f), new Vector2(44f, 24f), 16, font);
        count.fontStyle = FontStyles.Bold;
        count.alignment = TextAlignmentOptions.BottomRight;
        count.color = new Color(1f, 0.96f, 0.80f, 1f);

        // Attach shared Drag Source to ALL Furnace slots (Ore, Fuel, Output) for bidirectional drag & drop!
        var dragSource = go.AddComponent<FurnaceSlotDragSource>();
        var dsSo = new SerializedObject(dragSource);
        dsSo.FindProperty("panel").objectReferenceValue = panel;
        dsSo.FindProperty("slotKind").enumValueIndex = (int)slotKind;
        dsSo.ApplyModifiedPropertiesWithoutUndo();

        if (input.HasValue)
        {
            var target = go.AddComponent<FurnaceDropTarget>();
            var so = new SerializedObject(target);
            so.FindProperty("panel").objectReferenceValue = panel;
            so.FindProperty("input").enumValueIndex = (int)input.Value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        return (go, icon, count);
    }

    private static Button ButtonAt(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color bgColor, TMP_FontAsset font)
    {
        var go = Element(name, parent, size, pos);
        var image = go.AddComponent<Image>();
        image.color = bgColor;
        var button = go.AddComponent<Button>();
        button.targetGraphic = image;
        var lbl = Label("Text", go.transform, label, Vector2.zero, size, 18, font);
        lbl.fontStyle = FontStyles.Bold;
        return button;
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        if (go == null) return;
        go.layer = layer;
        foreach (Transform c in go.transform)
            SetLayerRecursive(c.gameObject, layer);
    }
}
#endif
