#if UNITY_EDITOR
using Nightfall.Crafting;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class FurnaceUIBuilder
{
    // Build or redesign a balanced, dark-fantasy survival FurnacePanel with clear Input, Fuel, Progress, and Output zones.
    [MenuItem("Nightfall/Setup/Create Furnace Panel In Selected Canvas")]
    public static void Build()
    {
        GameObject selected = Selection.activeGameObject;
        Canvas canvas = selected != null ? selected.GetComponent<Canvas>() : null;
        if (canvas == null) { EditorUtility.DisplayDialog("Furnace UI", "Select a Canvas GameObject in Hierarchy first.", "OK"); return; }
        if (canvas.transform.Find("FurnacePanel") != null)
        { EditorUtility.DisplayDialog("Furnace UI", "FurnacePanel already exists. Choose the upgrade menu instead.", "OK"); return; }

        GameObject panel = Element("FurnacePanel", canvas.transform, new Vector2(640f, 380f), new Vector2(0f, 290f));
        panel.AddComponent<Image>();
        var ui = panel.AddComponent<FurnacePanelUI>();
        ApplyRedesignedLayout(panel, ui);
        panel.SetActive(false);
        Undo.RegisterCreatedObjectUndo(panel, "Create Furnace Panel");
        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        Selection.activeGameObject = panel;
        Debug.Log("[Furnace] Phase 9B FurnacePanel created.", panel);
    }

    // Upgrade the existing FurnacePanel in place without replacing its GameObject or UIManager reference.
    [MenuItem("Nightfall/Setup/Upgrade Existing Furnace Panel To v18")]
    public static void Upgrade()
    {
        var go = Selection.activeGameObject;
        var panel = go != null ? go.GetComponent<FurnacePanelUI>() : null;
        if (panel == null)
        { EditorUtility.DisplayDialog("Furnace UI", "Select the existing FurnacePanel with FurnacePanelUI.", "OK"); return; }
        Undo.RecordObject(panel.gameObject, "Upgrade Furnace Panel");
        ApplyRedesignedLayout(panel.gameObject, panel);
        EditorSceneManager.MarkSceneDirty(panel.gameObject.scene);
        Debug.Log("[Furnace] Existing FurnacePanel upgraded to Phase 9B layout.", panel);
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

        var panelRt = (RectTransform)panelGo.transform;
        panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(640f, 380f);
        panelRt.anchoredPosition = new Vector2(0f, 290f);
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

        // Ensure dedicated override Canvas above InventoryPanel (100) and HUDCanvas (50), below Cursor (500).
        var canvas = panelGo.GetComponent<Canvas>();
        if (canvas == null) canvas = panelGo.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 115;
        if (panelGo.GetComponent<GraphicRaycaster>() == null)
            panelGo.AddComponent<GraphicRaycaster>();

        // 1. Header Bar (y = [+144, +190])
        var headerGo = Element("HeaderBar", panelGo.transform, new Vector2(640f, 46f), new Vector2(0f, 167f));
        headerGo.AddComponent<Image>().color = new Color(0.14f, 0.11f, 0.10f, 0.99f);
        var headerAccent = Element("HeaderAccent", headerGo.transform, new Vector2(640f, 2f), new Vector2(0f, -22f));
        headerAccent.AddComponent<Image>().color = new Color(0.92f, 0.58f, 0.20f, 0.85f);

        var title = Label("Title", headerGo.transform, "FURNACE", new Vector2(-20f, 0f), new Vector2(360f, 34f), 24, sharedFont);
        title.fontStyle = FontStyles.Bold;
        title.color = new Color(0.98f, 0.76f, 0.32f, 1f);
        title.alignment = TextAlignmentOptions.Center;

        var close = ButtonAt(headerGo.transform, "Close", "X", new Vector2(292f, 0f), new Vector2(40f, 32f),
            new Color(0.72f, 0.22f, 0.20f, 0.98f), sharedFont);
        UnityEditor.Events.UnityEventTools.AddPersistentListener(close.onClick, ui.ClosePanel);

        // 2. Left Column: Ore Input (top) -> Flame Indicator -> Fuel Input (bottom)
        var ore = Slot(panelGo.transform, "OreInput", "INPUT", new Vector2(-195f, 74f), new Vector2(94f, 94f),
            new Color(0.14f, 0.16f, 0.22f, 1f), new Color(0.55f, 0.62f, 0.74f, 0.85f), ui, FurnaceDropTarget.FurnaceInput.Ore, sharedFont);

        // Flame indicator pill between Input & Fuel
        var flameGo = Element("FlameBadge", panelGo.transform, new Vector2(118f, 22f), new Vector2(-195f, 5f));
        var flameImg = flameGo.AddComponent<Image>();
        flameImg.color = new Color(0.28f, 0.30f, 0.36f, 0.72f);
        flameImg.raycastTarget = false;
        var fuelLabel = Label("BurnCredits", flameGo.transform, "Fuel credits: 0", Vector2.zero, new Vector2(114f, 20f), 11, sharedFont);
        fuelLabel.fontStyle = FontStyles.Bold;
        fuelLabel.color = new Color(1f, 0.95f, 0.84f, 1f);

        var fuel = Slot(panelGo.transform, "FuelInput", "FUEL", new Vector2(-195f, -86f), new Vector2(94f, 94f),
            new Color(0.16f, 0.13f, 0.12f, 1f), new Color(0.86f, 0.46f, 0.18f, 0.85f), ui, FurnaceDropTarget.FurnaceInput.Fuel, sharedFont);

        // 3. Center Zone: Smelting Arrow + Progress Bar + Status
        var percentLbl = Label("ProgressPercent", panelGo.transform, "IDLE", new Vector2(0f, 34f), new Vector2(210f, 24f), 14, sharedFont);
        percentLbl.fontStyle = FontStyles.Bold;
        percentLbl.color = new Color(0.96f, 0.80f, 0.44f, 1f);

        var bar = Element("Progress", panelGo.transform, new Vector2(210f, 22f), new Vector2(0f, 6f));
        var slider = bar.AddComponent<Slider>();
        slider.interactable = false;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.transition = Selectable.Transition.None;

        var bg = Element("Background", bar.transform, new Vector2(210f, 22f), Vector2.zero);
        bg.AddComponent<Image>().color = new Color(0.13f, 0.15f, 0.20f, 1f);
        var bgOutline = bg.AddComponent<Outline>();
        bgOutline.effectColor = new Color(0.42f, 0.46f, 0.56f, 0.75f);
        bgOutline.effectDistance = new Vector2(1f, -1f);

        var fillArea = Element("Fill Area", bar.transform, new Vector2(204f, 16f), Vector2.zero);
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

        var statusLbl = Label("StatusLabel", panelGo.transform, "Waiting for input", new Vector2(0f, -32f), new Vector2(236f, 42f), 13, sharedFont);
        statusLbl.color = new Color(0.80f, 0.86f, 0.94f, 1f);
        statusLbl.textWrappingMode = TextWrappingModes.Normal;

        // 4. Right Column: Emphasized Output Slot
        var output = Slot(panelGo.transform, "Output", "OUTPUT", new Vector2(195f, 6f), new Vector2(118f, 118f),
            new Color(0.15f, 0.14f, 0.11f, 1f), new Color(0.96f, 0.76f, 0.28f, 0.92f), ui, null, sharedFont);
        var click = output.root.AddComponent<FurnaceOutputClick>();
        var clickSo = new SerializedObject(click);
        clickSo.FindProperty("panel").objectReferenceValue = ui;
        clickSo.ApplyModifiedPropertiesWithoutUndo();

        var collectHint = Label("CollectHint", panelGo.transform, "Click to collect", new Vector2(195f, -72f), new Vector2(160f, 24f), 12, sharedFont);
        collectHint.fontStyle = FontStyles.Bold;
        collectHint.color = new Color(0.44f, 0.96f, 0.58f, 1f);
        collectHint.gameObject.SetActive(false);

        // 5. Bottom Footer Hint Strip (y = [-190, -156])
        var footerGo = Element("FooterBar", panelGo.transform, new Vector2(640f, 34f), new Vector2(0f, -173f));
        footerGo.AddComponent<Image>().color = new Color(0.05f, 0.06f, 0.09f, 0.96f);
        var help = Label("Help", footerGo.transform,
            "Drag or Click into Input / Fuel   |   Right-Click: Place 1   |   Click Output to Collect",
            Vector2.zero, new Vector2(620f, 26f), 12, sharedFont);
        help.color = new Color(0.72f, 0.78f, 0.88f, 0.92f);

        // Wire all serialized fields cleanly.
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
    }

    private static GameObject Element(string name, Transform parent, Vector2 size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent != null ? parent.gameObject.layer : 5;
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
        FurnaceDropTarget.FurnaceInput? input, TMP_FontAsset font)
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
}
#endif
