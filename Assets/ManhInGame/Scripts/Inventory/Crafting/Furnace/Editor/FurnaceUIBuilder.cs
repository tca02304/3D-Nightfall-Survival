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

    // Shared warm wooden brown palette (Muck-inspired) also referenced by CraftingPanel theme updater.
    public static readonly Color WoodPanelBg = new Color(0.55f, 0.38f, 0.27f, 0.99f);        // #8C6145 warm wood frame
    public static readonly Color WoodOuterBorder = new Color(0.14f, 0.08f, 0.05f, 1f);       // #24140D crisp dark border
    public static readonly Color WoodInnerBevel = new Color(0.65f, 0.47f, 0.34f, 0.45f);     // subtle warm top rim
    public static readonly Color WoodDividerLine = new Color(0.16f, 0.09f, 0.05f, 0.96f);    // dark engraved divider
    public static readonly Color WoodSlotBg = new Color(0.36f, 0.24f, 0.16f, 1f);            // #5C3D29 recessed slot
    public static readonly Color WoodSlotInnerShadow = new Color(0.22f, 0.14f, 0.09f, 0.85f);// recessed top/left shadow
    public static readonly Color WoodSlotBorder = new Color(0.13f, 0.08f, 0.04f, 1f);        // #21140A dark slot border
    public static readonly Color WoodInkText = new Color(0.11f, 0.06f, 0.03f, 1f);           // #1C0F08 bold title & labels
    public static readonly Color WoodProgressBg = new Color(0.22f, 0.14f, 0.09f, 1f);        // recessed bar groove
    public static readonly Color WoodProgressFill = new Color(0.95f, 0.62f, 0.16f, 1f);      // warm smelting glow

    // Build a standalone FurnacePanel with warm wood Muck layout and embedded 4x8 Inventory + 1x7 Hotbar.
    [MenuItem("Nightfall/Setup/Create Furnace Panel In Selected Canvas")]
    public static void Build()
    {
        GameObject selected = Selection.activeGameObject;
        Canvas canvas = selected != null ? selected.GetComponent<Canvas>() : null;
        if (canvas == null) { EditorUtility.DisplayDialog("Furnace UI", "Select a Canvas GameObject in Hierarchy first.", "OK"); return; }
        if (canvas.transform.Find("FurnacePanel") != null)
        { EditorUtility.DisplayDialog("Furnace UI", "FurnacePanel already exists. Choose the upgrade menu instead.", "OK"); return; }

        GameObject panel = Element("FurnacePanel", canvas.transform, new Vector2(740f, 670f), Vector2.zero);
        panel.AddComponent<Image>();
        var ui = panel.AddComponent<FurnacePanelUI>();
        ApplyRedesignedLayout(panel, ui);
        panel.SetActive(false);
        Undo.RegisterCreatedObjectUndo(panel, "Create Furnace Panel");
        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        Selection.activeGameObject = panel;
        Debug.Log("[Furnace] Warm wood standalone FurnacePanel created.", panel);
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
        Debug.Log("[Furnace] Existing FurnacePanel upgraded to warm wood 4x8+7 layout.", panel);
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
        if (sharedFont == null)
            sharedFont = TMP_Settings.defaultFontAsset;

        // Remove legacy children so layout stays clean and non-duplicated.
        for (int i = panelGo.transform.childCount - 1; i >= 0; i--)
        {
            Object.DestroyImmediate(panelGo.transform.GetChild(i).gameObject);
        }

        // Force UI layer (5) on the entire FurnacePanel hierarchy.
        panelGo.layer = 5;

        const float panelW = 740f;
        const float panelH = 670f;

        var panelRt = (RectTransform)panelGo.transform;
        panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(panelW, panelH);
        panelRt.anchoredPosition = Vector2.zero;
        panelRt.localScale = Vector3.one;

        // Warm wooden brown frame with thick crisp dark border.
        var panelBg = panelGo.GetComponent<Image>();
        if (panelBg == null) panelBg = panelGo.AddComponent<Image>();
        panelBg.sprite = null;
        panelBg.color = WoodPanelBg;
        panelBg.raycastTarget = true;

        var outline = panelGo.GetComponent<Outline>();
        if (outline == null) outline = panelGo.AddComponent<Outline>();
        outline.effectColor = WoodOuterBorder;
        outline.effectDistance = new Vector2(4f, -4f);

        // Subtle inner highlight frame for crafted wood panel depth.
        var topTrim = Element("WoodTopHighlight", panelGo.transform, new Vector2(panelW - 8f, 3f), new Vector2(0f, panelH * 0.5f - 3f));
        var topTrimImg = topTrim.AddComponent<Image>();
        topTrimImg.color = WoodInnerBevel;
        topTrimImg.raycastTarget = false;

        // Dedicated override Canvas above HUD (50) and Inventory (100), below Cursor (500) and DragGhost (32767).
        var canvas = panelGo.GetComponent<Canvas>();
        if (canvas == null) canvas = panelGo.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 115;
        if (panelGo.GetComponent<GraphicRaycaster>() == null)
            panelGo.AddComponent<GraphicRaycaster>();

        // Responsive scaling across all aspect ratios without clipping off-screen.
        var scaler = panelGo.GetComponent<ResponsivePanelScaler>();
        if (scaler == null) scaler = panelGo.AddComponent<ResponsivePanelScaler>();
        var scalerSo = new SerializedObject(scaler);
        var hPad = scalerSo.FindProperty("horizontalPadding");
        var vPad = scalerSo.FindProperty("verticalPadding");
        if (hPad != null) hPad.floatValue = 16f;
        if (vPad != null) vPad.floatValue = 16f;
        scalerSo.ApplyModifiedPropertiesWithoutUndo();

        // Subtle Close button in top-right corner.
        var close = ButtonAt(panelGo.transform, "Close", "X", new Vector2(panelW * 0.5f - 24f, panelH * 0.5f - 24f), new Vector2(30f, 28f),
            new Color(0.42f, 0.18f, 0.14f, 0.96f), sharedFont, 15);
        var closeOutline = close.gameObject.AddComponent<Outline>();
        closeOutline.effectColor = WoodOuterBorder;
        closeOutline.effectDistance = new Vector2(1.5f, -1.5f);
        UnityEditor.Events.UnityEventTools.AddPersistentListener(close.onClick, ui.ClosePanel);

        // ---------------------------------------------------------------------
        // 1. TOP FURNACE AREA (Matches reference: Fuel | Metal  ====>  Output)
        // ---------------------------------------------------------------------
        const float slotY = 236f;
        const float slotDim = 88f;

        // Left Input 1: Fuel
        var fuel = Slot(panelGo.transform, "FuelInput", "Fuel", new Vector2(-232f, slotY), new Vector2(slotDim, slotDim),
            ui, FurnaceSlotKind.Fuel, FurnaceDropTarget.FurnaceInput.Fuel, sharedFont);

        // Left Input 2: Metal (Ore / Smeltable input)
        var ore = Slot(panelGo.transform, "OreInput", "Metal", new Vector2(-128f, slotY), new Vector2(slotDim, slotDim),
            ui, FurnaceSlotKind.Ore, FurnaceDropTarget.FurnaceInput.Ore, sharedFont);

        // Subtle fuel credit indicator tucked below Fuel slot.
        var flameGo = Element("FlameBadge", panelGo.transform, new Vector2(96f, 18f), new Vector2(-232f, 179f));
        var flameImg = flameGo.AddComponent<Image>();
        flameImg.color = new Color(0.32f, 0.21f, 0.14f, 0.90f);
        flameImg.raycastTarget = false;
        var flameOutline = flameGo.AddComponent<Outline>();
        flameOutline.effectColor = WoodSlotBorder;
        flameOutline.effectDistance = new Vector2(1f, -1f);
        var fuelLabel = Label("BurnCredits", flameGo.transform, "Fuel credits: 0", Vector2.zero, new Vector2(92f, 16f), 10, sharedFont);
        fuelLabel.fontStyle = FontStyles.Bold;
        fuelLabel.color = new Color(0.98f, 0.92f, 0.80f, 1f);

        // Center: Horizontal Recessed Progress Bar
        var percentLbl = Label("ProgressPercent", panelGo.transform, "IDLE", new Vector2(52f, 260f), new Vector2(190f, 20f), 12, sharedFont);
        percentLbl.fontStyle = FontStyles.Bold;
        percentLbl.color = WoodInkText;

        var bar = Element("Progress", panelGo.transform, new Vector2(210f, 16f), new Vector2(52f, slotY));
        var slider = bar.AddComponent<Slider>();
        slider.interactable = false;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.transition = Selectable.Transition.None;

        var bg = Element("Background", bar.transform, new Vector2(210f, 16f), Vector2.zero);
        var bgImg = bg.AddComponent<Image>();
        bgImg.color = WoodProgressBg;
        bgImg.raycastTarget = false;
        var bgOutline = bg.AddComponent<Outline>();
        bgOutline.effectColor = WoodSlotBorder;
        bgOutline.effectDistance = new Vector2(2f, -2f);

        var fillArea = Element("Fill Area", bar.transform, new Vector2(204f, 10f), Vector2.zero);
        var fill = Element("Fill", fillArea.transform, Vector2.zero, Vector2.zero);
        var fillRt = (RectTransform)fill.transform;
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.sizeDelta = Vector2.zero;
        var fillImg = fill.AddComponent<Image>();
        fillImg.color = WoodProgressFill;
        fillImg.raycastTarget = false;
        slider.fillRect = fillRt;
        slider.targetGraphic = fillImg;

        var statusLbl = Label("StatusLabel", panelGo.transform, "Waiting for input", new Vector2(52f, 210f), new Vector2(220f, 24f), 11, sharedFont);
        statusLbl.fontStyle = FontStyles.Bold;
        statusLbl.color = WoodInkText;
        statusLbl.textWrappingMode = TextWrappingModes.NoWrap;
        statusLbl.overflowMode = TextOverflowModes.Ellipsis;

        // Right: Output Slot (draggable + click to collect)
        var output = Slot(panelGo.transform, "Output", "", new Vector2(232f, slotY), new Vector2(slotDim, slotDim),
            ui, FurnaceSlotKind.Output, null, sharedFont);
        var click = output.root.AddComponent<FurnaceOutputClick>();
        var clickSo = new SerializedObject(click);
        clickSo.FindProperty("panel").objectReferenceValue = ui;
        clickSo.ApplyModifiedPropertiesWithoutUndo();

        var collectHint = Label("CollectHint", panelGo.transform, "Click / Drag", new Vector2(232f, 179f), new Vector2(110f, 18f), 11, sharedFont);
        collectHint.fontStyle = FontStyles.Bold;
        collectHint.color = new Color(1.0f, 0.94f, 0.68f, 1f);
        collectHint.gameObject.SetActive(false);

        // ---------------------------------------------------------------------
        // 2. MIDDLE DIVIDER TITLE BAR ("FURNACE")
        // ---------------------------------------------------------------------
        var title = Label("Title", panelGo.transform, "FURNACE", new Vector2(0f, 154f), new Vector2(300f, 30f), 24, sharedFont);
        title.fontStyle = FontStyles.Bold;
        title.color = WoodInkText;
        title.alignment = TextAlignmentOptions.Center;

        var divider = Element("FurnaceDivider", panelGo.transform, new Vector2(panelW - 18f, 3f), new Vector2(0f, 134f));
        var dividerImg = divider.AddComponent<Image>();
        dividerImg.color = WoodDividerLine;
        dividerImg.raycastTarget = false;

        // ---------------------------------------------------------------------
        // 3. EMBEDDED PLAYER INVENTORY (4x8 = 32 slots) + GAP + HOTBAR (1x7 = 7 slots)
        // ---------------------------------------------------------------------
        BuildEmbeddedInventoryAndHotbar(panelGo);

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

    private static void BuildEmbeddedInventoryAndHotbar(GameObject panelGo)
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
                grt.anchoredPosition = new Vector2(0f, -46f);
                grt.sizeDelta = new Vector2(680f, 336f);
                grt.localScale = Vector3.one;

                // Transparent grid container so warm wood panel background shows cleanly between slots.
                var gridBg = clonedGrid.GetComponent<Image>();
                if (gridBg != null) gridBg.color = new Color(0f, 0f, 0f, 0f);

                var glg = clonedGrid.GetComponent<GridLayoutGroup>();
                if (glg != null)
                {
                    glg.cellSize = new Vector2(78f, 78f);
                    glg.spacing = new Vector2(8f, 8f);
                    glg.padding = new RectOffset(0, 0, 0, 0);
                    glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                    glg.constraintCount = 8;
                    glg.childAlignment = TextAnchor.MiddleCenter;
                }

                ApplyRecessedWoodSlotStyleToContainer(clonedGrid.transform);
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
                hrt.anchoredPosition = new Vector2(0f, -275f);
                hrt.sizeDelta = new Vector2(680f, 82f);
                hrt.localScale = Vector3.one;

                var hbBg = clonedHotbar.GetComponent<Image>();
                if (hbBg != null) hbBg.color = new Color(0f, 0f, 0f, 0f);

                var hlg = clonedHotbar.GetComponent<HorizontalLayoutGroup>();
                if (hlg != null)
                {
                    hlg.spacing = 8f;
                    hlg.padding = new RectOffset(0, 0, 0, 0);
                    hlg.childAlignment = TextAnchor.MiddleCenter;
                    hlg.childControlWidth = false;
                    hlg.childControlHeight = false;
                    hlg.childForceExpandWidth = false;
                    hlg.childForceExpandHeight = false;
                }
                var hGlg = clonedHotbar.GetComponent<GridLayoutGroup>();
                if (hGlg != null)
                {
                    hGlg.cellSize = new Vector2(78f, 78f);
                    hGlg.spacing = new Vector2(8f, 8f);
                    hGlg.padding = new RectOffset(0, 0, 0, 0);
                    hGlg.childAlignment = TextAnchor.MiddleCenter;
                }

                // Ensure every hotbar child slot matches the exact 78x78 recessed wood dimensions.
                for (int i = 0; i < clonedHotbar.transform.childCount; i++)
                {
                    var childRt = clonedHotbar.transform.GetChild(i) as RectTransform;
                    if (childRt != null && childRt.GetComponent<ItemSlot>() != null)
                        childRt.sizeDelta = new Vector2(78f, 78f);
                }

                ApplyRecessedWoodSlotStyleToContainer(clonedHotbar.transform);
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

    public static void ApplyRecessedWoodSlotStyleToContainer(Transform container)
    {
        if (container == null) return;
        for (int i = 0; i < container.childCount; i++)
        {
            Transform child = container.GetChild(i);
            if (child.GetComponent<ItemSlot>() == null && child.GetComponent<GridCraftingIngredientSlot>() == null)
                continue;
            ApplyRecessedWoodSlotStyle(child.gameObject);
        }
    }

    public static void ApplyRecessedWoodSlotStyle(GameObject slotGo)
    {
        if (slotGo == null) return;
        var bg = slotGo.GetComponent<Image>();
        if (bg != null)
        {
            bg.sprite = null;
            bg.color = WoodSlotBg;
            bg.raycastTarget = true;
        }

        var outline = slotGo.GetComponent<Outline>();
        if (outline == null) outline = slotGo.AddComponent<Outline>();
        outline.effectColor = WoodSlotBorder;
        outline.effectDistance = new Vector2(2f, -2f);

        // Add subtle top inner bevel shadow so the slot looks recessed into the wooden board.
        Transform existingBevel = slotGo.transform.Find("RecessTopShadow");
        if (existingBevel == null)
        {
            var bevel = new GameObject("RecessTopShadow", typeof(RectTransform), typeof(Image));
            bevel.layer = 5;
            bevel.transform.SetParent(slotGo.transform, false);
            bevel.transform.SetAsFirstSibling();
            var brt = (RectTransform)bevel.transform;
            brt.anchorMin = new Vector2(0f, 1f);
            brt.anchorMax = new Vector2(1f, 1f);
            brt.pivot = new Vector2(0.5f, 1f);
            brt.anchoredPosition = Vector2.zero;
            brt.sizeDelta = new Vector2(0f, 5f);
            var bImg = bevel.GetComponent<Image>();
            bImg.color = WoodSlotInnerShadow;
            bImg.raycastTarget = false;
        }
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
        FurnacePanelUI panel,
        FurnaceSlotKind slotKind, FurnaceDropTarget.FurnaceInput? input, TMP_FontAsset font)
    {
        var go = Element(name, parent, size, pos);
        var bg = go.AddComponent<Image>();
        bg.color = WoodSlotBg;
        bg.raycastTarget = true;

        ApplyRecessedWoodSlotStyle(go);

        if (!string.IsNullOrEmpty(title))
        {
            var titleLbl = Label("Label", go.transform, title, new Vector2(0f, size.y * 0.5f + 16f), new Vector2(110f, 24f), 17, font);
            titleLbl.fontStyle = FontStyles.Bold;
            titleLbl.color = WoodInkText;
        }

        float iconDim = Mathf.Round(size.x * 0.74f);
        var iconGo = Element("ItemIcon", go.transform, new Vector2(iconDim, iconDim), Vector2.zero);
        var icon = iconGo.AddComponent<Image>();
        icon.raycastTarget = false;
        icon.preserveAspect = true;
        icon.enabled = false;

        var count = Label("Amount", go.transform, "", new Vector2(size.x * 0.5f - 24f, -size.y * 0.5f + 14f), new Vector2(44f, 24f), 16, font);
        count.fontStyle = FontStyles.Bold;
        count.alignment = TextAlignmentOptions.BottomRight;
        count.color = new Color(1f, 0.96f, 0.84f, 1f);

        // Attach shared Drag Source to ALL Furnace slots (Ore, Fuel, Output) for bidirectional drag & drop + Split-1!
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

    private static Button ButtonAt(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color bgColor, TMP_FontAsset font, int fontSize = 18)
    {
        var go = Element(name, parent, size, pos);
        var image = go.AddComponent<Image>();
        image.color = bgColor;
        var button = go.AddComponent<Button>();
        button.targetGraphic = image;
        var lbl = Label("Text", go.transform, label, Vector2.zero, size, fontSize, font);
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
