#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nightfall.Stats;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class NightfallV28Setup
{
    private const string Root = "Assets/ManhInGame";
    private const string CatalogPath = Root + "/ScriptableObjects/Items/ItemCatalog.asset";
    private const string ArmorPath = Root + "/ScriptableObjects/Items/Armor";
    private const string WorldPath = Root + "/Resources/WorldItems/Armor";
    private static readonly int[,] PV = { { 3, 6, 8, 2 }, { 4, 8, 10, 3 }, { 3, 6, 8, 2 }, { 6, 10, 14, 4 }, { 8, 14, 18, 6 }, { 9, 16, 20, 7 }, { 6, 11, 15, 4 } };
    private static string[] modelPaths;
    private static string[] spritePaths;
    private static string Normalize(string s) => new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()).Replace("mythril", "mithril").Replace("mihtril", "mithril").Replace("obanium", "obamium").Replace("wolfskin", "wolf").Replace("chestplate", "torso").Replace("leggings", "pants");
    private static string FileKey(string path) => Normalize(Path.GetFileNameWithoutExtension(path));
    private static bool HasMesh(GameObject g) => g != null && (g.GetComponentsInChildren<MeshFilter>(true).Any(m => m.sharedMesh != null && m.sharedMesh.name != "Quad" && m.sharedMesh.name != "Plane" && m.GetComponent<MeshRenderer>() != null) || g.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(m => m.sharedMesh != null));
    private static void Index()
    {
        var paths = AssetDatabase.GetAllAssetPaths();
        modelPaths = paths.Where(p => (p.StartsWith("Assets/Asset3D/", StringComparison.OrdinalIgnoreCase) || p.StartsWith("Assets/Khoa/", StringComparison.OrdinalIgnoreCase) || p.StartsWith(Root + "/Resources/WorldItems/", StringComparison.OrdinalIgnoreCase)) && new[] { ".fbx", ".obj", ".prefab", ".blend" }.Contains(Path.GetExtension(p).ToLowerInvariant())).ToArray();
        spritePaths = paths.Where(p => p.StartsWith("Assets/") && new[] { ".png", ".jpg", ".tga", ".psd" }.Contains(Path.GetExtension(p).ToLowerInvariant())).ToArray();
    }
    private static HashSet<string> Keys(ItemDefinitionSO d)
    {
        var keys = new HashSet<string> { Normalize(d.ItemCode), Normalize(d.DisplayName) };
        if (d.Icon != null) keys.Add(Normalize(d.Icon.name));
        string[] parts = d.ItemCode.Split('_'); if (parts.Length >= 2) keys.Add(Normalize(string.Join("", parts.Reverse())));
        if (d.ItemCode == "stone") { keys.Add("rock"); keys.Add("rockicon"); }
        if (d.ItemCode == "wood_bow") { keys.Add("bownormal"); keys.Add("woodbow"); }
        if (d.ItemCode == "wolf_claw") keys.Add("wolfclaws");
        return keys;
    }
    private static GameObject FindModel(ItemDefinitionSO d)
    {
        if (HasMesh(d.HeldVisualPrefab)) return d.HeldVisualPrefab;
        if (d.WorldPrefab != null && HasMesh(d.WorldPrefab.gameObject)) return d.WorldPrefab.gameObject;
        var keys = Keys(d);
        var matches = modelPaths.Where(p => keys.Contains(FileKey(p))).Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p)).Where(HasMesh).Distinct().ToList();
        var world = matches.Where(g => g.GetComponent<WorldItem>() != null && g.GetComponent<WorldItem>().ItemId == d.ItemId).ToList();
        if (world.Count == 1) return world[0];
        if (matches.Count == 1) return matches[0];
        if (matches.Count > 1) Debug.LogWarning("[V28] Ambiguous 3D model: " + d.ItemCode + " -> " + string.Join(", ", matches.Select(AssetDatabase.GetAssetPath)), d);
        return null;
    }
    private static Sprite FindSprite(IEnumerable<string> names)
    {
        var keys = new HashSet<string>(names.Select(Normalize));
        var matches = spritePaths.Where(p => keys.Contains(FileKey(p))).SelectMany(p => AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>()).Distinct().ToList();
        return matches.Count == 1 ? matches[0] : null;
    }
    [MenuItem("Tools/Nightfall/V28/1 - Generate Armor and Bind 3D Assets")]
    public static void Generate()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(CatalogPath);
        if (catalog == null) { Debug.LogError("[V28] ItemCatalog not found at " + CatalogPath); return; }
        catalog.Initialize(); if (!catalog.IsValid) return;
        Directory.CreateDirectory(ArmorPath); Directory.CreateDirectory(WorldPath); AssetDatabase.Refresh(); Index();
        var list = catalog.Items.Where(d => d != null).ToList();
        for (int tier = 0; tier < 7; tier++) for (int slot = 0; slot < 4; slot++)
        {
            string title = (ArmorTier)tier + " " + (ArmorSlot)slot;
            string code = title.ToLowerInvariant().Replace(' ', '_');
            int id = 1001 + tier * 4 + slot;
            string path = ArmorPath + "/" + title + ".asset";
            var d = list.FirstOrDefault(x => string.Equals(x.ItemCode, code, StringComparison.OrdinalIgnoreCase));
            if (d == null) d = AssetDatabase.LoadAssetAtPath<ItemDefinitionSO>(path);
            if (d != null && (!string.Equals(d.ItemCode, code, StringComparison.OrdinalIgnoreCase) || !string.Equals(d.ItemType, "Armor", StringComparison.OrdinalIgnoreCase))) { Debug.LogError("[V28] Existing conflicting item: " + code, d); continue; }
            if (d == null && list.Any(x => x.ItemId == id)) { Debug.LogError("[V28] ID collision " + id + " for " + code); continue; }
            if (d == null)
            {
                d = ScriptableObject.CreateInstance<ItemDefinitionSO>();
                var so = new SerializedObject(d); so.FindProperty("itemId").intValue = id; so.FindProperty("itemCode").stringValue = code; so.FindProperty("displayName").stringValue = title; so.FindProperty("description").stringValue = "Armor: " + PV[tier, slot] + " defense points"; so.FindProperty("itemType").stringValue = "Armor"; so.FindProperty("maxStack").intValue = 1; so.FindProperty("isActive").boolValue = true;
                var armor = so.FindProperty("armor"); armor.FindPropertyRelative("slot").enumValueIndex = slot; armor.FindPropertyRelative("tier").enumValueIndex = tier; armor.FindPropertyRelative("defense").floatValue = PV[tier, slot];
                so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.CreateAsset(d, path);
            }
            if (list.Any(x => x != d && x.ItemId == d.ItemId)) { Debug.LogError("[V28] Duplicate ID " + d.ItemId, d); continue; }
            if (!list.Contains(d)) list.Add(d);
        }
        var serialized = new SerializedObject(catalog); var entries = serialized.FindProperty("items"); entries.arraySize = list.Count;
        for (int i = 0; i < list.Count; i++) entries.GetArrayElementAtIndex(i).objectReferenceValue = list[i]; serialized.ApplyModifiedPropertiesWithoutUndo();
        foreach (var d in list)
        {
            if (d.ItemCode == "black_shard") continue;
            Bind(d);
        }
        BindPowerupIcons(); AssetDatabase.SaveAssets(); catalog.Initialize();
        Debug.Log("<color=#66FFAA>[V28] Armor catalog ready. Review missing assets in Console.</color>", catalog);
    }
    private static void Bind(ItemDefinitionSO d)
    {
        var so = new SerializedObject(d); var model = FindModel(d); bool armor = string.Equals(d.ItemType, "Armor", StringComparison.OrdinalIgnoreCase);
        if (model != null && !HasMesh(d.HeldVisualPrefab)) so.FindProperty("heldVisualPrefab").objectReferenceValue = model;
        if (armor && (d.WorldPrefab == null || !HasMesh(d.WorldPrefab.gameObject)) && model != null)
        {
            var world = model.GetComponent<WorldItem>();
            if (world == null || world.ItemId != d.ItemId) world = CreateWorld(d, model);
            if (world != null) so.FindProperty("worldPrefab").objectReferenceValue = world;
        }
        if (d.Icon == null)
        {
            var sprite = FindSprite(Keys(d));
            if (sprite != null) so.FindProperty("icon").objectReferenceValue = sprite;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        if (model == null) Debug.LogWarning("[V28 MISSING MESH] " + d.ItemCode + " — assign Held Visual Prefab", d);
        if (armor && d.WorldPrefab == null) Debug.LogWarning("[V28 MISSING WORLD] " + d.ItemCode, d);
        if (d.Icon == null) Debug.LogWarning("[V28 MISSING ICON] " + d.ItemCode, d);
    }
    private static WorldItem CreateWorld(ItemDefinitionSO d, GameObject model)
    {
        string path = WorldPath + "/" + d.ItemCode + ".prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing.GetComponent<WorldItem>();
        var root = new GameObject(d.ItemCode); var visual = new GameObject("Visual"); visual.transform.SetParent(root.transform, false);
        try
        {
            CopyMesh(model.transform, visual.transform, true);
            var rs = visual.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return null;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            float largest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)); if (largest <= .0001f) return null;
            visual.transform.localScale *= .7f / largest;
            b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            visual.transform.localPosition -= b.center - root.transform.position;
            var box = root.AddComponent<BoxCollider>(); box.size = new Vector3(Mathf.Max(.08f, b.size.x), Mathf.Max(.08f, b.size.y), Mathf.Max(.08f, b.size.z));
            root.AddComponent<Rigidbody>(); var item = root.AddComponent<WorldItem>(); var so = new SerializedObject(item); so.FindProperty("itemId").intValue = d.ItemId; so.FindProperty("amount").intValue = 1; so.ApplyModifiedPropertiesWithoutUndo();
            var saved = PrefabUtility.SaveAsPrefabAsset(root, path); return saved != null ? saved.GetComponent<WorldItem>() : null;
        }
        finally { Object.DestroyImmediate(root); }
    }
    private static void CopyMesh(Transform src, Transform parent, bool isRoot)
    {
        var go = new GameObject(src.name); go.transform.SetParent(parent, false); go.transform.localPosition = isRoot ? Vector3.zero : src.localPosition; go.transform.localRotation = isRoot ? Quaternion.identity : src.localRotation; go.transform.localScale = src.localScale;
        var mf = src.GetComponent<MeshFilter>(); var mr = src.GetComponent<MeshRenderer>(); var sk = src.GetComponent<SkinnedMeshRenderer>();
        Mesh mesh = mf != null && mr != null ? mf.sharedMesh : sk != null ? sk.sharedMesh : null;
        if (mesh != null && mesh.name != "Quad" && mesh.name != "Plane") { go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = mr != null ? mr.sharedMaterials : sk.sharedMaterials; }
        foreach (Transform child in src) CopyMesh(child, go.transform, false);
    }
    private static void BindPowerupIcons()
    {
        var aliases = new Dictionary<string, string[]> { { "blue_pill", new[] { "PillBlue" } }, { "red_pill", new[] { "PillRed" } }, { "broccoli", new[] { "Broccolo" } }, { "danis_milk", new[] { "Milk" } }, { "janniks_frog", new[] { "Frog" } }, { "checkered_shirt", new[] { "CheckedShirt", "Chekered Shirt" } }, { "knuts_hammer", new[] { "Hammer" } }, { "wings_of_glory", new[] { "Wings" } } };
        foreach (var guid in AssetDatabase.FindAssets("t:PowerupDefinitionSO", new[] { Root + "/Data/Powerups" }))
        {
            var d = AssetDatabase.LoadAssetAtPath<PowerupDefinitionSO>(AssetDatabase.GUIDToAssetPath(guid)); if (d == null || d.Icon != null) continue;
            // Do not match unrelated generic item icons outside the Powerup image folder.
            var keys = new HashSet<string>(new[] { d.Code, d.DisplayName }.Concat(aliases.TryGetValue(d.Code, out var a) ? a : Array.Empty<string>()).Select(Normalize));
            var matches = spritePaths.Where(p => p.StartsWith(Root + "/Images/Powerups/") && keys.Contains(FileKey(p))).SelectMany(p => AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>()).Distinct().ToList();
            if (matches.Count == 1) { var so = new SerializedObject(d); so.FindProperty("icon").objectReferenceValue = matches[0]; so.ApplyModifiedPropertiesWithoutUndo(); }
            else Debug.LogWarning("[V28 MISSING POWERUP ICON] " + d.Code, d);
        }
    }
    [MenuItem("Tools/Nightfall/V28/2 - Wire Player and Inventory UI")]
    public static void Wire()
    {
        EditPrefab("Assets/Tca/Player.prefab", root => {
            if (root.GetComponent<PlayerStatProvider>() == null) { Debug.LogError("[V28] Missing PlayerStatProvider on Player root"); return; }
            if (root.GetComponent<PlayerEquipment>() == null) root.AddComponent<PlayerEquipment>();
            if (root.GetComponent<PlayerGameplayStatLink>() == null) root.AddComponent<PlayerGameplayStatLink>();
            if (root.GetComponent<PlayerPowerupHUDBinder>() == null) root.AddComponent<PlayerPowerupHUDBinder>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if ((t.name == "PowerupGrid" || t.name == "PowerupsGrid") && t.GetComponent<PowerupGridHUD>() == null) t.gameObject.AddComponent<PowerupGridHUD>();
        });
        EditPrefab(Root + "/Prefabs/InventoryPanel.prefab", root => {
            var map = new Dictionary<string, ArmorSlot> { { "EquipSlot(Mũ)", ArmorSlot.Helmet }, { "EquipSlot(Quần)", ArmorSlot.Pants }, { "EquipSlot(Áo)", ArmorSlot.Torso }, { "EquipSlot(Giầy)", ArmorSlot.Boots }, { "EquipSlot(Giày)", ArmorSlot.Boots }, { "Helmet", ArmorSlot.Helmet }, { "Pants", ArmorSlot.Pants }, { "Torso", ArmorSlot.Torso }, { "Boots", ArmorSlot.Boots } };
            var found = new HashSet<ArmorSlot>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "StatsContainer" && t.GetComponent<InventoryFullStatsUI>() == null) t.gameObject.AddComponent<InventoryFullStatsUI>();
                if (!map.TryGetValue(t.name.Trim(), out var slot) || !found.Add(slot)) continue;
                var ui = t.GetComponent<EquipmentSlotUI>() ?? t.gameObject.AddComponent<EquipmentSlotUI>(); ui.Configure(slot); EditorUtility.SetDirty(ui);
            }
            Debug.Log("[V28] Equipment UI slots wired: " + found.Count + "/4");
        }); AssetDatabase.SaveAssets();
    }
    private static void EditPrefab(string path, Action<GameObject> action)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { Debug.LogError("[V28] Prefab missing: " + path); return; }
        var root = PrefabUtility.LoadPrefabContents(path);
        try { action(root); PrefabUtility.SaveAsPrefabAsset(root, path); } finally { PrefabUtility.UnloadPrefabContents(root); }
    }
    [MenuItem("Tools/Nightfall/V28/3b - Bake Missing Armor Icons (retry if preview pending)")]
    public static void BakeMissingArmorIcons()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(CatalogPath); if (catalog == null) return;
        Index(); int done = 0, pending = 0;
        foreach (var d in catalog.Items)
        {
            if (d == null || d.ItemType != "Armor" || d.Icon != null) continue;
            if (BakeIconFor(d)) done++; else pending++;
        }
        AssetDatabase.SaveAssets(); Debug.Log("[V28] Armor icons baked: " + done + "; missing/pending: " + pending);
    }
    // Select a generated armor ItemDefinition to create a 2D icon from its actual 3D model preview.
    [MenuItem("Tools/Nightfall/V28/3 - Bake Selected Item Icon (model preview)")]
    public static void BakeIcon()
    {
        var d = Selection.activeObject as ItemDefinitionSO;
        if (d == null) { Debug.LogError("Select an ItemDefinition asset first."); return; }
        Index(); BakeIconFor(d);
    }
    private static bool BakeIconFor(ItemDefinitionSO d)
    {
        if (d.Icon != null) return true;
        var model = FindModel(d); if (model == null) { Debug.LogWarning("[V28] Assign a valid 3D model first: " + d.ItemCode, d); return false; }
        var preview = AssetPreview.GetAssetPreview(model);
        if (preview == null) { Debug.LogWarning("[V28] Model preview not ready: " + d.ItemCode + ". Retry this menu.", d); return false; }
        string folder = Root + "/Images/Items/ArmorGenerated"; Directory.CreateDirectory(folder);
        string path = folder + "/" + d.ItemCode + ".png";
        var old = RenderTexture.active; var rt = RenderTexture.GetTemporary(preview.width, preview.height, 0, RenderTextureFormat.ARGB32); Texture2D tex = null;
        try { Graphics.Blit(preview, rt); RenderTexture.active = rt; tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); File.WriteAllBytes(path, tex.EncodeToPNG()); }
        finally { RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt); if (tex != null) Object.DestroyImmediate(tex); }
        AssetDatabase.ImportAsset(path); var importer = AssetImporter.GetAtPath(path) as TextureImporter; importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single; importer.alphaIsTransparency = true; importer.SaveAndReimport();
        var so = new SerializedObject(d); so.FindProperty("icon").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(path); so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets(); return d.Icon != null;
    }
}
#endif
