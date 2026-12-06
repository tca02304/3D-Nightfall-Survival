#if UNITY_EDITOR
using Nightfall.Crafting;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class FurnaceUIBuilder
{
    // Build a 2-input, auto-smelting furnace panel beside inventory in the selected Canvas.
    [MenuItem("Nightfall/Setup/Create Furnace Panel In Selected Canvas")]
    public static void Build()
    {
        GameObject selected = Selection.activeGameObject;
        Canvas canvas = selected != null ? selected.GetComponent<Canvas>() : null;
        if (canvas == null) { EditorUtility.DisplayDialog("Furnace UI", "Select a Canvas GameObject in Hierarchy first.", "OK"); return; }
        if (canvas.transform.Find("FurnacePanel") != null)
        { EditorUtility.DisplayDialog("Furnace UI", "FurnacePanel already exists. Choose the upgrade menu instead.", "OK"); return; }
        GameObject panel = Element("FurnacePanel", canvas.transform, new Vector2(530f, 370f), new Vector2(-340f, 0f));
        panel.AddComponent<Image>().color = new Color(.08f, .11f, .16f, .96f);
        var ui = panel.AddComponent<FurnacePanelUI>();
        Label("Title", panel.transform, "FURNACE", new Vector2(0f, 155f), 28);
        var ore = Slot(panel.transform, "OreInput", "INPUT", new Vector2(-160f, 35f), ui, FurnaceDropTarget.FurnaceInput.Ore);
        var fuel = Slot(panel.transform, "FuelInput", "FUEL", new Vector2(0f, 35f), ui, FurnaceDropTarget.FurnaceInput.Fuel);
        var output = Slot(panel.transform, "Output", "OUTPUT", new Vector2(160f, 35f), ui, null);
        var bar = Element("Progress", panel.transform, new Vector2(400f, 16f), new Vector2(0f, -100f));
        var slider = bar.AddComponent<Slider>(); slider.interactable = false; slider.minValue = 0f; slider.maxValue = 1f;
        var bg = Element("Background", bar.transform, new Vector2(400f, 16f), Vector2.zero);
        bg.AddComponent<Image>().color = new Color(.2f, .23f, .28f, 1f);
        var fill = Element("Fill", bar.transform, new Vector2(400f, 16f), Vector2.zero);
        fill.AddComponent<Image>().color = new Color(.95f, .61f, .23f, 1f);
        slider.fillRect = (RectTransform)fill.transform;
        slider.targetGraphic = fill.GetComponent<Image>();
        var fuelLabel = Label("BurnCredits", panel.transform, "Fuel credits: 0", new Vector2(-115f, -143f), 14);
        var statusLbl = Label("StatusLabel", panel.transform, "Waiting for input", new Vector2(105f, -143f), 14);
        Label("Help", panel.transform, "Drag ore, raw meat, or wood + fuel  |  Auto-smelt  |  Click output to collect", new Vector2(0f, -177f), 12);
        var close = ButtonAt(panel.transform, "Close", "X", new Vector2(231f, 153f), new Vector2(38f, 33f));
        UnityEditor.Events.UnityEventTools.AddPersistentListener(close.onClick, ui.ClosePanel);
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
        so.ApplyModifiedPropertiesWithoutUndo();
        var click = output.root.AddComponent<FurnaceOutputClick>();
        var clickSo = new SerializedObject(click);
        clickSo.FindProperty("panel").objectReferenceValue = ui;
        clickSo.ApplyModifiedPropertiesWithoutUndo();
        panel.SetActive(false);
        Undo.RegisterCreatedObjectUndo(panel, "Create Furnace Panel");
        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        Selection.activeGameObject = panel;
        Debug.Log("[Furnace] v18 panel created. Position InventoryPanel to right; assign FurnacePanelUI to UIManager.", panel);
    }

    // Upgrade the existing v17 FurnacePanel in place without replacing its GUID or references.
    [MenuItem("Nightfall/Setup/Upgrade Existing Furnace Panel To v18")]
    public static void Upgrade()
    {
        var go = Selection.activeGameObject;
        var panel = go != null ? go.GetComponent<FurnacePanelUI>() : null;
        if (panel == null)
        { EditorUtility.DisplayDialog("Furnace UI", "Select the existing FurnacePanel with FurnacePanelUI.", "OK"); return; }
        Undo.RecordObject(panel.gameObject, "Upgrade Furnace Panel");
        foreach (string name in new[] { "InsertOre", "InsertFuel", "TakeOre", "TakeFuel", "TakeOutput" })
        {
            Transform child = panel.transform.Find(name);
            if (child != null) Undo.DestroyObjectImmediate(child.gameObject);
        }
        var output = panel.transform.Find("Output");
        if (output != null)
        {
            var c = output.GetComponent<FurnaceOutputClick>();
            if (c == null) c = Undo.AddComponent<FurnaceOutputClick>(output.gameObject);
            SerializedObject so = new SerializedObject(c);
            so.FindProperty("panel").objectReferenceValue = panel;
            so.ApplyModifiedPropertiesWithoutUndo();
            var image = output.GetComponent<Image>();
            if (image != null) { Undo.RecordObject(image, "Enable Output Raycast"); image.raycastTarget = true; }
        }
        else Debug.LogWarning("[Furnace] Output child not found; create an Output UI object and add FurnaceOutputClick.", panel);
        EditorSceneManager.MarkSceneDirty(panel.gameObject.scene);
        Debug.Log("[Furnace] Existing panel upgraded: auto smelting, output click, no ingredient returns.", panel);
    }

    // Create a centered UI object in the currently selected Canvas hierarchy.
    private static GameObject Element(string name, Transform parent, Vector2 size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = size; rect.anchoredPosition = pos;
        return go;
    }

    // Create a TMP label with disabled raycast interception.
    private static TMP_Text Label(string name, Transform parent, string value, Vector2 pos, int fontSize)
    {
        var go = Element(name, parent, new Vector2(460f, 32f), pos);
        var tmp = go.AddComponent<TextMeshProUGUI>(); tmp.text = value; tmp.fontSize = fontSize;
        tmp.alignment = TextAlignmentOptions.Center; tmp.color = Color.white; tmp.raycastTarget = false;
        return tmp;
    }

    // Create a visual slot that accepts inventory drag-drop or clicks on finished output.
    private static (GameObject root, Image icon, TMP_Text count) Slot(Transform parent, string name, string title, Vector2 pos,
        FurnacePanelUI panel, FurnaceDropTarget.FurnaceInput? input)
    {
        var go = Element(name, parent, new Vector2(120f, 116f), pos);
        var bg = go.AddComponent<Image>(); bg.color = new Color(.2f, .24f, .30f, 1f); bg.raycastTarget = true;
        Label("Label", go.transform, title, new Vector2(0f, 78f), 17);
        var iconGo = Element("ItemIcon", go.transform, new Vector2(76f, 76f), Vector2.zero);
        var icon = iconGo.AddComponent<Image>(); icon.raycastTarget = false; icon.enabled = false;
        var count = Label("Amount", go.transform, "", new Vector2(30f, -42f), 16);
        if (input.HasValue)
        {
            var target = go.AddComponent<FurnaceDropTarget>();
            var so = new SerializedObject(target); so.FindProperty("panel").objectReferenceValue = panel;
            so.FindProperty("input").enumValueIndex = (int)input.Value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        return (go, icon, count);
    }

    // Create the closing button; smelting starts automatically without a Start button.
    private static Button ButtonAt(Transform parent, string name, string label, Vector2 pos, Vector2 size)
    {
        var go = Element(name, parent, size, pos);
        var image = go.AddComponent<Image>(); image.color = new Color(.28f, .38f, .47f, 1f);
        var button = go.AddComponent<Button>(); button.targetGraphic = image;
        Label("Text", go.transform, label, Vector2.zero, 18);
        return button;
    }
}
#endif
