#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nightfall.Stats;
using Nightfall.Crafting;

public static class NightfallV31Setup
{
    const string Root = "Assets/ManhInGame/";
    const string Player = "Assets/Tca/Player.prefab";
    const string Station = Root + "Resources/WorldItems/Furnace.prefab";
    const string Drop = Root + "Resources/WorldItems/furnace_pickup.prefab";
    const string Catalog = Root + "ScriptableObjects/Items/ItemCatalog.asset";
    static void Set(UnityEngine.Object o, string key, UnityEngine.Object value) { var so = new SerializedObject(o); var p = so.FindProperty(key); if (p == null) throw new Exception("Missing field " + key); p.objectReferenceValue = value; so.ApplyModifiedPropertiesWithoutUndo(); }
    static void Number(UnityEngine.Object o, string key, float value) { var so = new SerializedObject(o); var p = so.FindProperty(key); if (p == null) throw new Exception("Missing field " + key); if (p.propertyType == SerializedPropertyType.Integer) p.intValue = (int)value; else p.floatValue = value; so.ApplyModifiedPropertiesWithoutUndo(); }
    static T Ensure<T>(GameObject go) where T : Component => go.GetComponent<T>() ?? go.AddComponent<T>();
    [MenuItem("Tools/Nightfall/V31/1 - Setup HUD and pose")]
    static void HUD()
    {
        var root = PrefabUtility.LoadPrefabContents(Player);
        try
        {
            var ts = root.GetComponentsInChildren<Transform>(true);
            var gold = ts.FirstOrDefault(t => t.name == "GoldText");
            var wallet = root.GetComponent<GoldWallet>();
            if (gold != null && wallet != null)
            {
                var label = gold.GetComponentInChildren<TMP_Text>(true);
                if (label != null)
                {
                    Number(wallet, "gold", 0);
                    var hud = Ensure<GoldHUD>(gold.gameObject); Set(hud, "wallet", wallet); Set(hud, "label", label); label.text = "0";
                    var r = gold as RectTransform; if (r != null) { r.sizeDelta = new Vector2(42, 42); r.anchoredPosition = new Vector2(48, -185); }
                    var lr = label.rectTransform; if (lr.parent == gold) { lr.anchorMin = lr.anchorMax = new Vector2(1, .5f); lr.pivot = new Vector2(0, .5f); lr.anchoredPosition = new Vector2(8, 0); lr.sizeDelta = new Vector2(170, 42); }
                    var image = gold.GetComponent<Image>(); if (image != null) { image.preserveAspect = true; image.raycastTarget = false; }
                }
                else Debug.LogWarning("[V31] GoldText has no TMP label.");
            }
            else Debug.LogWarning("[V31] GoldText or GoldWallet missing.");
            var canvas = ts.FirstOrDefault(t => t.name == "HUDCanvas")?.GetComponent<Canvas>();
            if (canvas != null && canvas.isRootCanvas) { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 50; }
            else Debug.LogWarning("[V31] HUDCanvas is not a root canvas; inspect render order manually.");
            var grid = ts.FirstOrDefault(t => t.name == "PowerupsGrid" || t.name == "PowerupGrid");
            if (grid != null)
            {
                var hud = Ensure<PowerupGridHUD>(grid.gameObject); Number(hud, "iconSize", 80); Number(hud, "columns", 8);
                var so = new SerializedObject(hud); so.FindProperty("fitToPanel").boolValue = false; so.FindProperty("spacing").vector2Value = new Vector2(4, 4); so.ApplyModifiedPropertiesWithoutUndo();
                var r = grid as RectTransform; if (r != null) { r.anchorMin = r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(1, 1); r.anchoredPosition = new Vector2(-24, -24); r.sizeDelta = new Vector2(668, 248); }
            }
            PrefabUtility.SaveAsPrefabAsset(root, Player);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets(); Debug.Log("[V31] HUD setup finished. Check anchoring and safe area visually.");
    }
    [MenuItem("Tools/Nightfall/V31/2 - Setup Furnace item and placement")]
    static void Furnace()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(Catalog);
        var station = AssetDatabase.LoadAssetAtPath<GameObject>(Station);
        if (catalog == null || station == null || station.GetComponent<FurnaceController>() == null) { Debug.LogError("[V31] Missing existing furnace station or catalog."); return; }
        catalog.Initialize(); if (!catalog.IsValid) return;
        var def = catalog.GetByCode("furnace"); int id = def != null ? def.ItemId : 1100;
        if (def == null && catalog.Contains(id)) { Debug.LogError("[V31] Item ID 1100 already used; create furnace definition with a free ID first."); return; }
        // Static station and pickup prefab are distinct; pickup never contains a running station controller.
        var stage = PrefabUtility.LoadPrefabContents(Station);
        try
        {
            if (stage.GetComponent<WorldItem>() != null || stage.GetComponent<Rigidbody>() != null) throw new Exception("Station must not be a pickup or dynamic Rigidbody.");
            var mf = stage.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) throw new Exception("Expected root furnace mesh; assign BoxCollider manually if model changed.");
            var box = Ensure<BoxCollider>(stage); box.center = mf.sharedMesh.bounds.center; box.size = mf.sharedMesh.bounds.size; box.isTrigger = false;
            PrefabUtility.SaveAsPrefabAsset(stage, Station);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Drop) == null)
            {
                var pickup = new GameObject("furnace_pickup");
                try
                {
                    pickup.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    pickup.AddComponent<MeshRenderer>().sharedMaterials = stage.GetComponent<MeshRenderer>().sharedMaterials;
                    var b = pickup.AddComponent<BoxCollider>(); b.center = box.center; b.size = box.size;
                    var body = pickup.AddComponent<Rigidbody>(); body.mass = 1;
                    var w = pickup.AddComponent<WorldItem>(); Number(w, "itemId", id); Number(w, "amount", 1);
                    PrefabUtility.SaveAsPrefabAsset(pickup, Drop);
                }
                finally { UnityEngine.Object.DestroyImmediate(pickup); }
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(stage); }
        var drop = AssetDatabase.LoadAssetAtPath<GameObject>(Drop); var world = drop.GetComponent<WorldItem>();
        if (world == null || world.ItemId != id || drop.GetComponentInChildren<FurnaceController>(true) != null) { Debug.LogError("[V31] Existing pickup invalid or wrong ID; repair manually."); return; }
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<ItemDefinitionSO>(); var so = new SerializedObject(def);
            so.FindProperty("itemId").intValue = id; so.FindProperty("itemCode").stringValue = "furnace"; so.FindProperty("displayName").stringValue = "Furnace";
            so.FindProperty("description").stringValue = "Place on ground with F."; so.FindProperty("itemType").stringValue = "Placeable"; so.FindProperty("maxStack").intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(def, Root + "ScriptableObjects/Items/Furnace.asset");
            var cs = new SerializedObject(catalog); var list = cs.FindProperty("items"); list.InsertArrayElementAtIndex(list.arraySize); list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = def; cs.ApplyModifiedPropertiesWithoutUndo();
        }
        Set(def, "worldPrefab", world); Set(def, "heldVisualPrefab", drop);
        var root = PrefabUtility.LoadPrefabContents(Player);
        try
        {
            var p = Ensure<FurnacePlacement>(root); Set(p, "stationPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(Station).GetComponent<FurnaceController>());
            var camera = root.GetComponentsInChildren<Camera>(true).FirstOrDefault(c => c.CompareTag("MainCamera")); if (camera != null) Set(p, "viewCamera", camera);
            var so = new SerializedObject(p); if (so.FindProperty("groundMask").intValue == 0) so.FindProperty("groundMask").intValue = LayerMask.GetMask("Ground"); so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, Player);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets(); Debug.Log("[V31] Furnace item ID " + id + ". Assign icon, check ground mask and camera.");
    }
    [MenuItem("Tools/Nightfall/V31/3 - Extend and audit recipes")]
    static void Recipes()
    {
        var c = AssetDatabase.LoadAssetAtPath<ItemCatalog>(Catalog); if (c == null) return; c.Initialize(); if (!c.IsValid) return;
        string grid = Root + "Data/Crafting/GridRecipes.csv", flat = Root + "Data/Crafting/RecipeCatalog.csv";
        if (!File.Exists(grid) || !File.Exists(flat)) { Debug.LogError("[V31] Missing recipe CSV."); return; }
        var rows = new List<string[]>();
        rows.Add(new[] { "furnace", "Furnace", "BasicWorkbench", "stone", "15", ".|stone:5|.|stone:5|.|stone:5|.|.|." });
        string[] tiers = { "wolf", "steel", "gold", "mithril", "adamantite", "obamium", "chunkium" };
        string[] mats = { "wolf_claw", "iron_bar", "gold_bar", "mithril_bar", "adamantite_bar", "obamium_bar", "chunkium_bar" };
        string[] slots = { "helmet", "pants", "torso", "boots" }; int[] qty = { 5, 7, 10, 4 };
        for (int i = 0; i < tiers.Length; i++) for (int j = 0; j < slots.Length; j++)
        {
            string m = mats[i], token = m + ":"; int n = qty[j]; string shape = j == 0 ? $"{token}2|{token}1|{token}2|.|.|.|.|.|." : j == 1 ? $"{token}2|{token}1|{token}2|{token}1|.|{token}1|.|.|." : j == 2 ? $"{token}2|.|{token}2|{token}2|{token}2|{token}2|.|.|." : $".|.|.|{token}2|.|{token}2|.|.|.";
            rows.Add(new[] { tiers[i] + "_" + slots[j], tiers[i] + " " + slots[j], "AdvancedWorkbench", m, n.ToString(), shape });
        }
        var g = File.ReadAllLines(grid).ToList(); var f = File.ReadAllLines(flat).ToList(); int added = 0;
        foreach (var r in rows)
        {
            if (c.GetByCode(r[0]) == null || c.GetByCode(r[3]) == null) { Debug.LogWarning("[V31 RECIPE SKIP] " + r[0] + " missing definition or ingredient"); continue; }
            if (!g.Any(x => x.StartsWith(r[0] + ","))) { g.Add(string.Join(",", r[0], r[1], r[2], r[0], "1", r[5])); added++; }
            if (!f.Any(x => x.StartsWith(r[0] + ","))) f.Add(string.Join(",", r[0], r[1], r[2], r[0], "1", r[3] + ":" + r[4], "Nightfall_v31_proposed"));
        }
        // Validate entire proposed grid before changing files.
        var text = new TextAsset(string.Join("\n", g));
        try { GridRecipeCatalog.Parse(text, null, c); } catch (Exception e) { Debug.LogError("[V31] No CSV written: " + e.Message); return; } finally { UnityEngine.Object.DestroyImmediate(text); }
        File.WriteAllLines(grid, g); File.WriteAllLines(flat, f);
        string ids = Root + "Data/Crafting/ItemCodeIds.csv";
        var idLines = new List<string> { "itemCode,itemId" };
        idLines.AddRange(c.Items.Where(x => x != null).Select(x => x.ItemCode + "," + x.ItemId));
        File.WriteAllLines(ids, idLines); AssetDatabase.Refresh();
        Debug.Log("[V31] Added " + added + " grid recipes; existing recipes preserved. Review provisional balance.");
    }
}
#endif
