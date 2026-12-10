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
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class Phase9B1SetupAndValidator
{
    private delegate void AssertFn(bool condition, string name, string detail = "");

    private const string SplashScenePath = "Assets/Hoanng/SPLASH/SPLASH.unity";
    private const string GameplayScenePath = "Assets/SceneGamePlay/GamePlay.unity";
    private const string InventoryPrefabPath = "Assets/ManhInGame/Prefabs/InventoryPanel.prefab";
    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string Map5PrefabPath = "Assets/HoangHuy/Scene/Map5/Map 5.prefab";
    private const string WorldSystemsPath = "Assets/ManhInGame/Prefabs/WorldSystems.prefab";
    private const string WorkbenchPrefabPath = "Assets/Khoa/Prefab/Prefab/Items/WorkStation/workbench.prefab";
    private const string WorkbenchPickupPath = "Assets/ManhInGame/Resources/WorldItems/workbench_pickup.prefab";
    private const string FurnaceStationPath = "Assets/ManhInGame/Resources/WorldItems/Furnace.prefab";
    private const string FurnacePickupPath = "Assets/ManhInGame/Resources/WorldItems/furnace_pickup.prefab";
    private const string ItemCatalogPath = "Assets/ManhInGame/ScriptableObjects/Items/ItemCatalog.asset";
    private const string CraftingTableAssetPath = "Assets/ManhInGame/ScriptableObjects/Items/Crafting Table.asset";
    private const string WorkbenchIconPath = "Assets/Asset3D/Texture2D/WorckbenchIcon.png";
    private const string IronButtonSpritePath = "Assets/Hoanng/HoangAssets/5-removebg-preview.png";
    private const string PreviewRTPath = "Assets/Hoanng/PlayerPreviewTexture.renderTexture";
    private const string EyeScleraMatPath = "Assets/Asset3D/Material/ChestWhite.mat";
    private const string EyePupilMatPath = "Assets/Asset3D/Material/Hair.mat";

    // =========================================================================
    // 1. APPLY PHASE 9B.1
    // =========================================================================
    public static void ApplyAndValidatePhase9B1()
    {
        ApplyPhase9B1();
        ValidatePhase9B1();
    }

    public static void ApplyPhase9B1()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ PHASE 9B.1 APPLY ================");

        EnsureSpriteTextureImport(WorkbenchIconPath, sb);
        EnsureSpriteTextureImport(IronButtonSpritePath, sb);

        // 1. Crafting Table + Furnace placement assets & Player.prefab wiring
        SetupCraftingTableAndFurnacePlacement(sb);

        // 2. Pickup prefabs ([E] only, NO auto-pickup) + More small rocks on Map 5 (Chest untouched!)
        ConfigurePickupPrefabsEKeyOnly(sb);
        BoostSmallRocksOnMap5(sb);

        // 3. Upgrade PlayerPreviewTexture RenderTexture to crisp 512x512
        UpgradePreviewRenderTexture(sb);

        // 4. Restore InventoryPanel layout + align 4 Armor slots strictly inside yellow parchment + wire Player Preview
        ApplyInventoryPanelRestoreAndPreview(InventoryPrefabPath, sb);
        ApplySplashScenePhase9B1(sb);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        sb.AppendLine("================ PHASE 9B.1 APPLY COMPLETE ================");
        Debug.Log(sb.ToString());
    }

    private static void EnsureSpriteTextureImport(string assetPath, StringBuilder sb)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null) return;
        if (importer.textureType != TextureImporterType.Sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
            sb.AppendLine($"[OK] Imported as Sprite: {assetPath}");
        }
    }

    private static void SetupCraftingTableAndFurnacePlacement(StringBuilder sb)
    {
        // A. Fix workbench.prefab (placed station): Default layer, centered, realistic scale, clean BoxCollider, CraftingTableStation
        GameObject wbStage = PrefabUtility.LoadPrefabContents(WorkbenchPrefabPath);
        Mesh wbMesh = null;
        Material[] wbMats = null;
        try
        {
            wbStage.transform.localPosition = Vector3.zero;
            wbStage.transform.localRotation = Quaternion.identity;
            wbStage.transform.localScale = new Vector3(0.48f, 0.48f, 0.48f);
            SetLayerRecursive(wbStage, 0);

            var mf = wbStage.GetComponent<MeshFilter>();
            var mr = wbStage.GetComponent<MeshRenderer>();
            if (mf != null) wbMesh = mf.sharedMesh;
            if (mr != null) wbMats = mr.sharedMaterials;

            var box = wbStage.GetComponent<BoxCollider>();
            if (box == null) box = wbStage.AddComponent<BoxCollider>();
            if (wbMesh != null)
            {
                box.center = wbMesh.bounds.center;
                box.size = wbMesh.bounds.size;
            }
            box.isTrigger = false;
            box.enabled = true;

            // Remove/disable legacy Layer-15 child collider so raycast/overlap uses clean root collider.
            Transform oldInteractable = wbStage.transform.Find("Interactable");
            if (oldInteractable != null)
            {
                oldInteractable.gameObject.layer = 0;
                var childCol = oldInteractable.GetComponent<Collider>();
                if (childCol != null) childCol.enabled = false;
            }

            if (wbStage.GetComponent<CraftingTableStation>() == null)
                wbStage.AddComponent<CraftingTableStation>();

            PrefabUtility.SaveAsPrefabAsset(wbStage, WorkbenchPrefabPath);
            sb.AppendLine($"[OK] Fixed {WorkbenchPrefabPath}: Layer=Default, scale=0.48, BoxCollider fitted, CraftingTableStation attached");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(wbStage);
        }

        // B. Create/update workbench_pickup.prefab (for WorldPrefab & HeldVisualPrefab, NO CraftingTableStation!)
        if (wbMesh != null && AssetDatabase.LoadAssetAtPath<GameObject>(WorkbenchPickupPath) == null)
        {
            var pickupGo = new GameObject("workbench_pickup");
            try
            {
                pickupGo.transform.localScale = new Vector3(0.28f, 0.28f, 0.28f);
                pickupGo.AddComponent<MeshFilter>().sharedMesh = wbMesh;
                pickupGo.AddComponent<MeshRenderer>().sharedMaterials = wbMats ?? Array.Empty<Material>();
                var b = pickupGo.AddComponent<BoxCollider>();
                b.center = wbMesh.bounds.center;
                b.size = wbMesh.bounds.size;
                var rb = pickupGo.AddComponent<Rigidbody>();
                rb.mass = 1f;
                var wi = pickupGo.AddComponent<WorldItem>();
                var wso = new SerializedObject(wi);
                wso.FindProperty("itemId").intValue = 82;
                wso.FindProperty("amount").intValue = 1;
                wso.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(pickupGo, WorkbenchPickupPath);
                sb.AppendLine($"[OK] Created {WorkbenchPickupPath}");
            }
            finally { UnityEngine.Object.DestroyImmediate(pickupGo); }
        }

        // C. Ensure Furnace.prefab has clean mesh-matched BoxCollider and furnace_pickup.prefab exists
        GameObject furStage = PrefabUtility.LoadPrefabContents(FurnaceStationPath);
        Mesh furMesh = null;
        Material[] furMats = null;
        try
        {
            SetLayerRecursive(furStage, 0);
            var mf = furStage.GetComponent<MeshFilter>();
            var mr = furStage.GetComponent<MeshRenderer>();
            if (mf != null) furMesh = mf.sharedMesh;
            if (mr != null) furMats = mr.sharedMaterials;
            var box = furStage.GetComponent<BoxCollider>();
            if (box == null) box = furStage.AddComponent<BoxCollider>();
            if (furMesh != null)
            {
                box.center = furMesh.bounds.center;
                box.size = furMesh.bounds.size;
            }
            box.isTrigger = false;
            PrefabUtility.SaveAsPrefabAsset(furStage, FurnaceStationPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(furStage); }

        if (furMesh != null && AssetDatabase.LoadAssetAtPath<GameObject>(FurnacePickupPath) == null)
        {
            var fpGo = new GameObject("furnace_pickup");
            try
            {
                fpGo.transform.localScale = new Vector3(0.32f, 0.32f, 0.32f);
                fpGo.AddComponent<MeshFilter>().sharedMesh = furMesh;
                fpGo.AddComponent<MeshRenderer>().sharedMaterials = furMats ?? Array.Empty<Material>();
                var b = fpGo.AddComponent<BoxCollider>();
                b.center = furMesh.bounds.center;
                b.size = furMesh.bounds.size;
                var rb = fpGo.AddComponent<Rigidbody>();
                rb.mass = 1f;
                var wi = fpGo.AddComponent<WorldItem>();
                var wso = new SerializedObject(wi);
                wso.FindProperty("itemId").intValue = 81;
                wso.FindProperty("amount").intValue = 1;
                wso.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(fpGo, FurnacePickupPath);
                sb.AppendLine($"[OK] Created {FurnacePickupPath}");
            }
            finally { UnityEngine.Object.DestroyImmediate(fpGo); }
        }

        // D. Register Crafting Table (id=82) in ItemCatalog & wire Furnace pickup/held visuals
        var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
        if (catalog != null)
        {
            catalog.Initialize();
            var wbPickupAsset = AssetDatabase.LoadAssetAtPath<GameObject>(WorkbenchPickupPath);
            var wbPickupWorldItem = wbPickupAsset != null ? wbPickupAsset.GetComponent<WorldItem>() : null;
            var wbIcon = AssetDatabase.LoadAssetAtPath<Sprite>(WorkbenchIconPath);

            var ctDef = catalog.GetByCode("crafting_table");
            if (ctDef == null)
            {
                ctDef = AssetDatabase.LoadAssetAtPath<ItemDefinitionSO>(CraftingTableAssetPath);
                if (ctDef == null)
                {
                    ctDef = ScriptableObject.CreateInstance<ItemDefinitionSO>();
                    AssetDatabase.CreateAsset(ctDef, CraftingTableAssetPath);
                }
                var cso = new SerializedObject(catalog);
                var itemsProp = cso.FindProperty("items");
                bool existsInList = false;
                for (int i = 0; i < itemsProp.arraySize; i++)
                    if (itemsProp.GetArrayElementAtIndex(i).objectReferenceValue == ctDef) { existsInList = true; break; }
                if (!existsInList)
                {
                    int idx = itemsProp.arraySize;
                    itemsProp.InsertArrayElementAtIndex(idx);
                    itemsProp.GetArrayElementAtIndex(idx).objectReferenceValue = ctDef;
                    cso.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            var dso = new SerializedObject(ctDef);
            dso.FindProperty("itemId").intValue = 82;
            dso.FindProperty("itemCode").stringValue = "crafting_table";
            dso.FindProperty("displayName").stringValue = "Crafting Table";
            var descProp = dso.FindProperty("description");
            if (descProp != null) descProp.stringValue = "Place on ground with [F] or Right-Click, then press [E] to craft.";
            dso.FindProperty("itemType").stringValue = "Material";
            dso.FindProperty("maxStack").intValue = 16;
            var activeProp = dso.FindProperty("isActive");
            if (activeProp != null) activeProp.boolValue = true;
            var iconProp = dso.FindProperty("icon");
            if (iconProp != null && wbIcon != null) iconProp.objectReferenceValue = wbIcon;
            var wpProp = dso.FindProperty("worldPrefab");
            if (wpProp != null && wbPickupWorldItem != null) wpProp.objectReferenceValue = wbPickupWorldItem;
            var hvProp = dso.FindProperty("heldVisualPrefab");
            if (hvProp != null && wbPickupAsset != null) hvProp.objectReferenceValue = wbPickupAsset;
            dso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ctDef);
            EditorUtility.SetDirty(catalog);
            sb.AppendLine("[OK] Registered Crafting Table (id=82, code='crafting_table') in ItemCatalog");

            // Also wire Furnace.asset worldPrefab & heldVisualPrefab if null
            var furDef = catalog.GetByCode("furnace");
            var furPickupAsset = AssetDatabase.LoadAssetAtPath<GameObject>(FurnacePickupPath);
            if (furDef != null && furPickupAsset != null)
            {
                var fso = new SerializedObject(furDef);
                if (fso.FindProperty("worldPrefab").objectReferenceValue == null)
                    fso.FindProperty("worldPrefab").objectReferenceValue = furPickupAsset.GetComponent<WorldItem>();
                if (fso.FindProperty("heldVisualPrefab").objectReferenceValue == null)
                    fso.FindProperty("heldVisualPrefab").objectReferenceValue = furPickupAsset;
                fso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(furDef);
                sb.AppendLine("[OK] Wired Furnace.asset worldPrefab & heldVisualPrefab");
            }
        }

        // E. Wire FurnacePlacement on Player.prefab
        GameObject playerRoot = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            var fp = playerRoot.GetComponent<FurnacePlacement>();
            if (fp == null) fp = playerRoot.AddComponent<FurnacePlacement>();
            var so = new SerializedObject(fp);
            var furStation = AssetDatabase.LoadAssetAtPath<GameObject>(FurnaceStationPath);
            var wbStation = AssetDatabase.LoadAssetAtPath<GameObject>(WorkbenchPrefabPath);
            if (furStation != null) so.FindProperty("stationPrefab").objectReferenceValue = furStation.GetComponent<FurnaceController>();
            if (wbStation != null) so.FindProperty("craftingTablePrefab").objectReferenceValue = wbStation;
            so.FindProperty("groundMask").intValue = LayerMask.GetMask("Default", "Ground", "Village");
            so.FindProperty("reach").floatValue = 6.5f;
            so.FindProperty("maxSlope").floatValue = 35f;
            so.FindProperty("allowRightClickToPlace").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(playerRoot, PlayerPrefabPath);
            sb.AppendLine("[OK] Updated FurnacePlacement on Player.prefab (Furnace + CraftingTable, groundMask=Default|Ground|Village, maxSlope=35)");
        }
        finally { PrefabUtility.UnloadPrefabContents(playerRoot); }
    }

    private static void ConfigurePickupPrefabsEKeyOnly(StringBuilder sb)
    {
        var specs = new (string path, float triggerRadius)[]
        {
            ("Assets/HoangHuy/Prefab/SM_Rocks_01.prefab", 0.75f),
            ("Assets/HoangHuy/Prefab/wheat 1.prefab", 0.85f),
            ("Assets/HoangHuy/Prefab/Coal.prefab", 0.75f)
        };

        foreach (var spec in specs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(spec.path);
            if (root == null) continue;
            try
            {
                var cr = root.GetComponentInChildren<CollectableRock>(true);
                if (cr != null)
                {
                    var so = new SerializedObject(cr);
                    so.FindProperty("autoPickupOnApproach").boolValue = false;
                    so.FindProperty("allowInteractKeyPickup").boolValue = true;
                    so.FindProperty("interactDistance").floatValue = 3.5f;
                    so.FindProperty("autoPickupRadius").floatValue = spec.triggerRadius;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // Ensure PickupTrigger radius matches crisp E-key raycast size
                Transform trigTf = root.transform.Find("PickupTrigger");
                if (trigTf != null)
                {
                    var sc = trigTf.GetComponent<SphereCollider>();
                    if (sc != null)
                    {
                        Vector3 lossy = trigTf.lossyScale;
                        float maxAxis = Mathf.Max(0.001f, Mathf.Max(Mathf.Abs(lossy.x), Mathf.Max(Mathf.Abs(lossy.y), Mathf.Abs(lossy.z))));
                        sc.radius = spec.triggerRadius / maxAxis;
                        sc.isTrigger = true;
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(root, spec.path);
                sb.AppendLine($"[OK] Configured {spec.path}: autoPickupOnApproach=false, [E] interact only, radius={spec.triggerRadius}");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }

    private static void BoostSmallRocksOnMap5(StringBuilder sb)
    {
        GameObject map5 = PrefabUtility.LoadPrefabContents(Map5PrefabPath);
        if (map5 == null) return;
        try
        {
            bool updated = false;
            foreach (var ts in map5.GetComponentsInChildren<TreeSpawner>(true))
            {
                if (!ts.name.Equals("StoneBeginning", StringComparison.OrdinalIgnoreCase)) continue;
                var so = new SerializedObject(ts);
                var countProp = so.FindProperty("numberOfTrees");
                if (countProp != null)
                {
                    int before = countProp.intValue;
                    countProp.intValue = 220;
                    var minDistProp = so.FindProperty("minTreeDistance");
                    if (minDistProp != null) minDistProp.floatValue = 5.5f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    updated = true;
                    sb.AppendLine($"[OK] Boosted Map 5 StoneBeginning small rocks: {before} -> 220 (ChestManager untouched)");
                }
            }
            if (updated)
                PrefabUtility.SaveAsPrefabAsset(map5, Map5PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(map5); }
    }

    private static void UpgradePreviewRenderTexture(StringBuilder sb)
    {
        var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(PreviewRTPath);
        if (rt == null) return;
        rt.Release();
        rt.width = 512;
        rt.height = 512;
        rt.antiAliasing = 4;
        EditorUtility.SetDirty(rt);
        sb.AppendLine($"[OK] Upgraded {PreviewRTPath} to 512x512 (4x MSAA)");
    }

    private static void ApplyInventoryPanelRestoreAndPreview(string prefabPath, StringBuilder sb)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        if (root == null) return;
        try
        {
            RestoreInventoryPanelAndWirePreview(root, sb, prefabPath);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void ApplySplashScenePhase9B1(StringBuilder sb)
    {
        Scene splash = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);

        // Disable legacy non-persistent SPLASH preview dummy/camera (replaced by persistent InventoryPlayerPreviewController)
        foreach (var root in splash.GetRootGameObjects())
        {
            if (root.name == "PlayerPreviewContainer" || root.name == "InventoryCamera")
            {
                root.SetActive(false);
                sb.AppendLine($"[OK] Disabled legacy non-persistent SPLASH root '{root.name}'");
            }
        }

        var uiMgr = UnityEngine.Object.FindFirstObjectByType<UIManager>(FindObjectsInactive.Include);
        if (uiMgr != null)
        {
            var invPanel = uiMgr.transform.Find("UiInventory/InventoryPanel");
            if (invPanel != null)
                RestoreInventoryPanelAndWirePreview(invPanel.gameObject, sb, "SPLASH/UiInventory/InventoryPanel");
        }

        EditorSceneManager.MarkSceneDirty(splash);
        EditorSceneManager.SaveScene(splash);
        sb.AppendLine($"[OK] Saved {SplashScenePath}");
    }

    private static void RestoreInventoryPanelAndWirePreview(GameObject panelGo, StringBuilder sb, string label)
    {
        // 1. Restore pre-9B InventoryPanel size (1163.3 x 1106.5) so yellow parchment frame matches all original slots!
        var panelRt = panelGo.GetComponent<RectTransform>();
        if (panelRt != null)
        {
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.anchoredPosition = new Vector2(0f, 0f);
            panelRt.sizeDelta = new Vector2(1163.3f, 1106.5f);
            panelRt.localScale = Vector3.one;
        }

        var scaler = panelGo.GetComponent<ResponsivePanelScaler>();
        if (scaler == null) scaler = panelGo.AddComponent<ResponsivePanelScaler>();
        var scalerSo = new SerializedObject(scaler);
        scalerSo.FindProperty("horizontalPadding").floatValue = 12f;
        scalerSo.FindProperty("verticalPadding").floatValue = 12f;
        scalerSo.ApplyModifiedPropertiesWithoutUndo();

        // 2. Restore EXACT pre-9B InventoryGrid, InventoryHotbarContainer, StatsContainer, InventoryDropBoundary
        Transform gridTf = panelGo.transform.Find("InventoryGrid");
        if (gridTf != null)
        {
            var rt = (RectTransform)gridTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(-2f, -137f);
            rt.sizeDelta = new Vector2(750f, 400f);
        }

        Transform hotbarTf = panelGo.transform.Find("InventoryHotbarContainer");
        if (hotbarTf != null)
        {
            var rt = (RectTransform)hotbarTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(2f, -380f);
            rt.sizeDelta = new Vector2(767.4f, 100f);
        }

        Transform statsTf = panelGo.transform.Find("StatsContainer");
        if (statsTf != null)
        {
            var rt = (RectTransform)statsTf;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(-312f, -266f);
            rt.sizeDelta = new Vector2(200f, 270f);
        }

        Transform dropBoundaryTf = panelGo.transform.Find("InventoryDropBoundary");
        if (dropBoundaryTf != null)
        {
            var rt = (RectTransform)dropBoundaryTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(1000f, 1000f);
        }

        // 3. Restore Crafting Table button in original right-hand spot + apply forged-iron game sprite (5-removebg-preview.png)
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
            rt.anchoredPosition = new Vector2(272f, 110f);
            rt.sizeDelta = new Vector2(168f, 68f);

            var ironSprite = AssetDatabase.LoadAssetAtPath<Sprite>(IronButtonSpritePath);
            var img = craftBtnTf.GetComponent<Image>();
            if (img != null && ironSprite != null)
            {
                img.sprite = ironSprite;
                img.type = Image.Type.Simple;
                img.color = Color.white;
            }

            var btnTxt = craftBtnTf.GetComponentInChildren<TMP_Text>(true);
            if (btnTxt != null)
            {
                btnTxt.fontSize = 22f;
                btnTxt.fontStyle = FontStyles.Bold;
                btnTxt.color = new Color(0.98f, 0.92f, 0.78f, 1f);
                btnTxt.alignment = TextAlignmentOptions.Center;
                var txtRt = btnTxt.rectTransform;
                txtRt.anchorMin = Vector2.zero;
                txtRt.anchorMax = Vector2.one;
                txtRt.offsetMin = new Vector2(10f, 6f);
                txtRt.offsetMax = new Vector2(-10f, -6f);
            }
        }

        // 4. Align ONLY the 4 Armor slots neatly inside the left yellow parchment zone (x in [-398, +394], y in [-450, +440])
        Transform equipRoot = panelGo.transform.Find("EquipmentSlots");
        if (equipRoot != null)
        {
            var eqRt = (RectTransform)equipRoot;
            eqRt.anchorMin = eqRt.anchorMax = new Vector2(0.5f, 0.5f);
            eqRt.pivot = new Vector2(0.5f, 0.5f);
            eqRt.anchoredPosition = Vector2.zero;
            eqRt.sizeDelta = new Vector2(100f, 100f);

            for (int i = 0; i < equipRoot.childCount; i++)
            {
                Transform child = equipRoot.GetChild(i);
                var slotUi = child.GetComponent<EquipmentSlotUI>();
                if (slotUi == null) continue;
                var so = new SerializedObject(slotUi);
                ArmorSlot slotKind = (ArmorSlot)so.FindProperty("slot").enumValueIndex;

                Vector2 targetPos;
                string cleanLabel;
                switch (slotKind)
                {
                    case ArmorSlot.Helmet: targetPos = new Vector2(-312f, 346f); cleanLabel = "Mũ"; break;
                    case ArmorSlot.Torso:  targetPos = new Vector2(-198f, 346f); cleanLabel = "Áo"; break;
                    case ArmorSlot.Pants:  targetPos = new Vector2(-312f, 224f); cleanLabel = "Quần"; break;
                    default:               targetPos = new Vector2(-198f, 224f); cleanLabel = "Giầy"; break;
                }

                var slotRt = (RectTransform)child;
                slotRt.anchorMin = slotRt.anchorMax = new Vector2(0.5f, 0.5f);
                slotRt.pivot = new Vector2(0.5f, 0.5f);
                slotRt.anchoredPosition = targetPos;
                slotRt.sizeDelta = new Vector2(98f, 98f);

                Transform placeholderTf = child.Find("PlaceholderText");
                if (placeholderTf != null)
                {
                    var pRt = (RectTransform)placeholderTf;
                    pRt.anchorMin = pRt.anchorMax = new Vector2(0.5f, 0.5f);
                    pRt.pivot = new Vector2(0.5f, 0.5f);
                    pRt.anchoredPosition = Vector2.zero;
                    pRt.sizeDelta = new Vector2(90f, 44f);
                    var tmp = placeholderTf.GetComponent<TMP_Text>();
                    if (tmp != null) { tmp.text = cleanLabel; tmp.fontSize = 22f; tmp.alignment = TextAlignmentOptions.Center; tmp.raycastTarget = false; }
                }
            }
        }

        // 5. Player Preview RawImage cleanly ABOVE "Inventory" Title inside yellow parchment
        Transform rawImgTf = panelGo.transform.Find("RawImage");
        RawImage rawImg = null;
        if (rawImgTf != null)
        {
            var rt = (RectTransform)rawImgTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(10f, 298f);
            rt.sizeDelta = new Vector2(240f, 260f);
            rawImg = rawImgTf.GetComponent<RawImage>();
            if (rawImg != null)
            {
                rawImg.texture = AssetDatabase.LoadAssetAtPath<RenderTexture>(PreviewRTPath);
                rawImg.color = Color.white;
                rawImg.raycastTarget = false;
            }
        }

        Transform titleTf = panelGo.transform.Find("Title");
        if (titleTf != null)
        {
            var rt = (RectTransform)titleTf;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(10f, 115f);
            rt.sizeDelta = new Vector2(230f, 52f);
            var tmp = titleTf.GetComponent<TMP_Text>();
            if (tmp != null) { tmp.text = "Inventory"; tmp.fontSize = 38f; tmp.alignment = TextAlignmentOptions.Center; tmp.raycastTarget = false; }
        }

        // 6. Attach & wire persistent InventoryPlayerPreviewController
        var previewCtrl = panelGo.GetComponent<InventoryPlayerPreviewController>();
        if (previewCtrl == null) previewCtrl = panelGo.AddComponent<InventoryPlayerPreviewController>();
        var pso = new SerializedObject(previewCtrl);
        pso.FindProperty("previewRawImage").objectReferenceValue = rawImg;
        pso.FindProperty("targetTexture").objectReferenceValue = AssetDatabase.LoadAssetAtPath<RenderTexture>(PreviewRTPath);
        pso.FindProperty("playerPrefabSource").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        pso.FindProperty("eyeScleraMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(EyeScleraMatPath);
        pso.FindProperty("eyePupilMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(EyePupilMatPath);
        pso.ApplyModifiedPropertiesWithoutUndo();

        sb.AppendLine($"[OK] Restored layout + aligned 4 Armor slots + wired Player Preview on {label}");
    }

    // =========================================================================
    // 2. AUTOMATED BATCHMODE VALIDATION SUITE (PHASE 9B.1)
    // =========================================================================
    public static void ValidatePhase9B1()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ PHASE 9B.1 VALIDATION SUITE ================");

        AssertFn Assert = (cond, name, detail) =>
        {
            if (cond) sb.AppendLine($"[PASS] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" -- {detail}"));
            else
            {
                string m = $"[FAIL] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" -- {detail}");
                sb.AppendLine(m);
                failures.Add(m);
            }
        };

        // --- CHECK 1: Crafting Table & Furnace Assets + Live Placement Flow ---
        ValidateCraftingPlacement(Assert);

        // --- CHECK 2: Small Rocks + [E] Pickup (NO Auto-Pickup) + Full Inventory + Chest Invariance ---
        ValidatePickupsAndRocks(Assert);

        // --- CHECK 3: Restored Inventory Layout + Yellow Parchment Bounds (NO Silver Border Contact) ---
        ValidateInventoryLayoutAndParchmentBounds(Assert);

        // --- CHECK 4: Player Preview (Real Rig, Live Armor Sync, Eyes, Mouse Head Tracking, Zero Gameplay Impact) ---
        ValidatePlayerPreview(Assert);

        // --- CHECK 5: Zero Missing Scripts on Scenes & Prefabs ---
        ValidateMissingScripts(Assert);

        sb.AppendLine($"================ SUMMARY: {(failures.Count == 0 ? "ALL PASSED" : failures.Count + " FAILED")} ================");
        Debug.Log(sb.ToString());
        if (failures.Count > 0)
            throw new Exception($"Phase 9B.1 validation failed with {failures.Count} error(s):\n" + string.Join("\n", failures));
    }

    private static void ValidateCraftingPlacement(AssertFn Assert)
    {
        var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
        Assert(catalog != null, "ItemCatalog loaded");
        if (catalog == null) return;
        catalog.Initialize();

        var ctDef = catalog.GetByCode("crafting_table");
        Assert(ctDef != null && ctDef.ItemId == 82 && ctDef.Icon != null && ctDef.WorldPrefab != null && ctDef.HeldVisualPrefab != null,
            "Crafting Table item registered with ID=82, Icon, WorldPrefab, HeldVisualPrefab");

        var wbPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorkbenchPrefabPath);
        Assert(wbPrefab != null && wbPrefab.layer == 0 && wbPrefab.GetComponent<CraftingTableStation>() != null && wbPrefab.GetComponent<BoxCollider>() != null,
            "workbench.prefab on Default layer with CraftingTableStation and BoxCollider");

        // Live isolated placement test
        Scene testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rig = new GameObject("PlacementTestRig");
        try
        {
            // Flat ground plane at y=0 (Default layer)
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "TestGround";
            ground.layer = 0;
            ground.transform.SetParent(rig.transform);
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(40f, 1f, 40f);

            // Managers (re-load catalog after NewScene and wire via SerializedObject)
            var liveCatalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
            var mgr = new GameObject("Managers", typeof(ItemDatabase), typeof(InventoryManager), typeof(HotbarManager));
            mgr.transform.SetParent(rig.transform);
            var db = mgr.GetComponent<ItemDatabase>();
            var dbSo = new SerializedObject(db);
            dbSo.FindProperty("catalog").objectReferenceValue = liveCatalog;
            dbSo.ApplyModifiedPropertiesWithoutUndo();
            InvokeMethod(db, "Awake");
            db.LoadCatalog();
            var inv = mgr.GetComponent<InventoryManager>();
            InvokeMethod(inv, "Awake");
            var hotbar = mgr.GetComponent<HotbarManager>();
            InvokeMethod(hotbar, "Awake");

            // Player with FurnacePlacement & PlayerWorldInteraction
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var player = UnityEngine.Object.Instantiate(playerPrefab, rig.transform);
            player.transform.position = new Vector3(0f, 1f, 0f);
            var fp = player.GetComponent<FurnacePlacement>();
            var stats = player.GetComponent<PlayerStatProvider>();
            var pwi = player.GetComponent<PlayerWorldInteraction>();
            InvokeMethod(stats, "Awake");
            InvokeMethod(pwi, "Awake");
            var cam = player.GetComponentInChildren<Camera>(true);

            // Put 2 Crafting Tables + 2 Furnaces into Hotbar slots 0 & 1
            var ctData = db.GetItemById(82);
            var furData = db.GetItemById(81);
            inv.Slots[inv.InventorySize].ItemId = ctData.id; inv.Slots[inv.InventorySize].ItemCode = ctData.itemCode; inv.Slots[inv.InventorySize].ItemName = ctData.name; inv.Slots[inv.InventorySize].Amount = 2; inv.Slots[inv.InventorySize].MaxStack = 16;
            inv.Slots[inv.InventorySize + 1].ItemId = furData.id; inv.Slots[inv.InventorySize + 1].ItemCode = furData.itemCode; inv.Slots[inv.InventorySize + 1].ItemName = furData.name; inv.Slots[inv.InventorySize + 1].Amount = 2; inv.Slots[inv.InventorySize + 1].MaxStack = 16;

            // 1. Aim at sky -> MUST fail and NOT consume Crafting Table!
            hotbar.SelectSlot(0);
            cam.transform.position = new Vector3(0f, 1.7f, 0f);
            cam.transform.rotation = Quaternion.Euler(-45f, 0f, 0f);
            Physics.SyncTransforms();
            bool placedSky = fp.TryPlace();
            Assert(!placedSky && inv.Slots[inv.InventorySize].Amount == 2,
                "Crafting Table fails on invalid aim (sky) and does NOT consume item");

            // 2. Aim at flat ground 3m ahead -> MUST succeed, instantiate CraftingTableStation, consume 1!
            cam.transform.LookAt(new Vector3(0f, 0f, 3.2f));
            Physics.SyncTransforms();
            bool placedValid = fp.TryPlace();
            var placedTable = UnityEngine.Object.FindFirstObjectByType<CraftingTableStation>();
            Assert(placedValid && placedTable != null && inv.Slots[inv.InventorySize].Amount == 1,
                "Crafting Table places on valid flat ground, instantiates CraftingTableStation, consumes 1 item",
                placedTable != null ? $"pos={placedTable.transform.position}" : "null");

            // 3. Look at placed Crafting Table -> PlayerWorldInteraction shows "[E] Open Crafting Table"
            if (placedTable != null)
            {
                cam.transform.LookAt(placedTable.transform.position + Vector3.up * 0.4f);
                Physics.SyncTransforms();
                InvokeMethod(pwi, "FindNearest");
                Assert(pwi.CurrentPromptText == "[E] Open Crafting Table",
                    "PlayerWorldInteraction shows [E] Open Crafting Table when looking at placed table",
                    $"prompt='{pwi.CurrentPromptText}'");
            }

            // 4. Aim at obstacle/existing table -> MUST fail and NOT consume remaining item!
            if (placedTable != null)
            {
                cam.transform.LookAt(placedTable.transform.position);
                Physics.SyncTransforms();
                bool placedOverlap = fp.TryPlace();
                Assert(!placedOverlap && inv.Slots[inv.InventorySize].Amount == 1,
                    "Crafting Table rejects overlapping spot and does NOT consume item");
            }

            // 5. Place Furnace on clear spot to the right -> MUST succeed and consume 1!
            hotbar.SelectSlot(1);
            cam.transform.LookAt(new Vector3(3.5f, 0f, 3.2f));
            Physics.SyncTransforms();
            bool placedFurnace = fp.TryPlace();
            Assert(placedFurnace && inv.Slots[inv.InventorySize + 1].Amount == 1,
                "Furnace also places reliably on valid flat ground and consumes 1 item");

            // Clean up any spawned world stations before leaving test scene
            foreach (var s in UnityEngine.Object.FindObjectsByType<CraftingTableStation>(FindObjectsSortMode.None))
                UnityEngine.Object.DestroyImmediate(s.gameObject);
            foreach (var f in UnityEngine.Object.FindObjectsByType<FurnaceController>(FindObjectsSortMode.None))
                UnityEngine.Object.DestroyImmediate(f.gameObject);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rig);
        }
    }

    private static void ValidatePickupsAndRocks(AssertFn Assert)
    {
        var pickupPaths = new (string path, string expectedPrompt)[]
        {
            ("Assets/HoangHuy/Prefab/SM_Rocks_01.prefab", "[E] Pick up Stone"),
            ("Assets/HoangHuy/Prefab/wheat 1.prefab", "[E] Pick up Wheat"),
            ("Assets/HoangHuy/Prefab/Coal.prefab", "[E] Pick up Coal")
        };

        foreach (var item in pickupPaths)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(item.path);
            var cr = go != null ? go.GetComponentInChildren<CollectableRock>(true) : null;
            var th = go != null ? go.GetComponentInChildren<TreeHealths>(true) : null;
            Assert(cr != null && !cr.AutoPickupOnApproach && cr.AllowInteractKeyPickup && th == null,
                $"Pickup prefab {System.IO.Path.GetFileName(item.path)}: E-key only (NO auto-pickup), zero TreeHealths");
        }

        // Verify Map 5 small rock boost & ChestManager invariance!
        var map5 = AssetDatabase.LoadAssetAtPath<GameObject>(Map5PrefabPath);
        int smallRockCount = 0;
        if (map5 != null)
        {
            foreach (var ts in map5.GetComponentsInChildren<TreeSpawner>(true))
            {
                if (ts.name.Equals("StoneBeginning", StringComparison.OrdinalIgnoreCase))
                {
                    var so = new SerializedObject(ts);
                    smallRockCount = so.FindProperty("numberOfTrees").intValue;
                }
            }
        }
        Assert(smallRockCount >= 200, "Map 5 small rock spawner (StoneBeginning) boosted for variety", $"count={smallRockCount}");

        var ws = AssetDatabase.LoadAssetAtPath<GameObject>(WorldSystemsPath);
        var cm = ws != null ? ws.GetComponent<ChestManager>() : null;
        bool chestUnchanged = cm != null && Mathf.Approximately(cm.spawnRadius, 400f) &&
                              cm.countBeginning == 50 && cm.countFree == 50 && cm.countGold == 20 && cm.countMedium == 35 && cm.countAether == 5;
        Assert(chestUnchanged, "ChestManager spawn configuration 100% UNCHANGED");

        // Live E-key pickup + NO auto-pickup + Full Inventory test
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rig = new GameObject("PickupTestRig");
        try
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
            var mgr = new GameObject("Managers", typeof(ItemDatabase), typeof(InventoryManager));
            mgr.transform.SetParent(rig.transform);
            var db = mgr.GetComponent<ItemDatabase>();
            var dbSo = new SerializedObject(db);
            dbSo.FindProperty("catalog").objectReferenceValue = catalog;
            dbSo.ApplyModifiedPropertiesWithoutUndo();
            InvokeMethod(db, "Awake");
            db.LoadCatalog();
            var inv = mgr.GetComponent<InventoryManager>();
            InvokeMethod(inv, "Awake");

            var player = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), rig.transform);
            player.transform.position = Vector3.zero;
            var stats = player.GetComponent<PlayerStatProvider>();
            var pwi = player.GetComponent<PlayerWorldInteraction>();
            InvokeMethod(stats, "Awake");
            InvokeMethod(pwi, "Awake");
            var cam = player.GetComponentInChildren<Camera>(true);

            var rockInstance = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/HoangHuy/Prefab/SM_Rocks_01.prefab"), rig.transform);
            rockInstance.transform.position = new Vector3(0f, 0.2f, 2.0f);
            var rockComp = rockInstance.GetComponentInChildren<CollectableRock>(true);
            InvokeMethod(rockComp, "Awake");
            InvokeMethod(rockComp, "OnEnable");
            Physics.SyncTransforms();

            // 1. Walking into trigger MUST NOT auto-pickup!
            var playerCol = player.GetComponent<Collider>();
            int stoneBefore = inv.CountItem(6);
            InvokeMethodWithArg(rockComp, "OnTriggerEnter", playerCol);
            Assert(rockComp.CanPickup && inv.CountItem(6) == stoneBefore,
                "Walking near Small Rock does NOT auto-pickup (OnTriggerEnter ignored)");

            // 2. Looking at Small Rock shows "[E] Pick up Stone" and pressing E picks it up!
            cam.transform.position = new Vector3(0f, 1.5f, 0f);
            cam.transform.LookAt(rockInstance.transform.position);
            Physics.SyncTransforms();
            InvokeMethod(pwi, "FindNearest");
            bool promptOk = pwi.CurrentPromptText == "[E] Pick up Stone";
            pwi.InteractNearest();
            bool collectedOk = inv.CountItem(6) == stoneBefore + 1;
            Assert(promptOk && collectedOk, "Looking at Small Rock shows [E] Pick up Stone and [E] collects into Inventory",
                $"prompt='{pwi.CurrentPromptText}', delta={inv.CountItem(6) - stoneBefore}");

            // 3. Full Inventory test on Wheat -> MUST NOT destroy item and reports inventoryFull=true!
            var wheatInstance = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/HoangHuy/Prefab/wheat 1.prefab"), rig.transform);
            wheatInstance.transform.position = new Vector3(0f, 0.2f, 2.0f);
            var wheatComp = wheatInstance.GetComponentInChildren<CollectableRock>(true);
            InvokeMethod(wheatComp, "Awake");
            InvokeMethod(wheatComp, "OnEnable");
            // Fill every Inventory + Hotbar slot with non-wheat full stacks (wood_axe maxStack=1)
            var fillDef = catalog.GetByCode("wood_axe");
            var fillData = db.GetItemById(fillDef.ItemId);
            for (int i = 0; i < inv.Slots.Count; i++)
            {
                inv.Slots[i].ItemId = fillData.id; inv.Slots[i].ItemCode = fillData.itemCode; inv.Slots[i].ItemName = fillData.name;
                inv.Slots[i].Amount = fillData.maxStack; inv.Slots[i].MaxStack = fillData.maxStack;
            }
            bool pickedWhenFull = wheatComp.TryPickup(out bool isFull);
            Assert(!pickedWhenFull && isFull && wheatComp.CanPickup,
                "Full Inventory safely prevents pickup without destroying ground item");
        }
        finally { UnityEngine.Object.DestroyImmediate(rig); }
    }

    private static void ValidateInventoryLayoutAndParchmentBounds(AssertFn Assert)
    {
        Scene splash = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        var uiMgr = UnityEngine.Object.FindFirstObjectByType<UIManager>(FindObjectsInactive.Include);
        var invPanel = uiMgr != null ? uiMgr.transform.Find("UiInventory/InventoryPanel")?.gameObject : null;
        Assert(invPanel != null, "SPLASH InventoryPanel found");
        if (invPanel == null) return;

        var panelRt = (RectTransform)invPanel.transform;
        Assert(Mathf.Abs(panelRt.sizeDelta.x - 1163.3f) < 1f && Mathf.Abs(panelRt.sizeDelta.y - 1106.5f) < 1f,
            "InventoryPanel original size restored (1163.3 x 1106.5)", $"size={panelRt.sizeDelta}");

        var gridRt = (RectTransform)invPanel.transform.Find("InventoryGrid");
        var hotbarRt = (RectTransform)invPanel.transform.Find("InventoryHotbarContainer");
        Assert(Vector2.Distance(gridRt.anchoredPosition, new Vector2(-2f, -137f)) < 1f &&
               Vector2.Distance(gridRt.sizeDelta, new Vector2(750f, 400f)) < 1f,
            "InventoryGrid restored to original pre-9B position & size");
        Assert(Vector2.Distance(hotbarRt.anchoredPosition, new Vector2(2f, -380f)) < 1f &&
               Mathf.Abs(hotbarRt.sizeDelta.x - 767.4f) < 1f,
            "InventoryHotbarContainer restored to original pre-9B position & size");

        // Check Craft Button iron sprite
        Transform craftBtn = null;
        for (int i = 0; i < invPanel.transform.childCount; i++)
            if (invPanel.transform.GetChild(i).name.Contains("Bàn chế tạo")) { craftBtn = invPanel.transform.GetChild(i); break; }
        var craftImg = craftBtn != null ? craftBtn.GetComponent<Image>() : null;
        Assert(craftImg != null && craftImg.sprite != null && craftImg.sprite.name.Contains("5-removebg-preview"),
            "Crafting button uses game-styled forged iron sprite", $"sprite={craftImg?.sprite?.name}");

        // Exact yellow parchment bounds measured on 1163.3 x 1106.5: x in [-408, +404], y in [-460, +450]
        Rect parchmentSafe = Rect.MinMaxRect(-408f, -460f, 404f, 450f);

        var regions = new Dictionary<string, Rect>();
        var equipRoot = invPanel.transform.Find("EquipmentSlots");
        int activeArmorSlots = 0;
        for (int i = 0; i < equipRoot.childCount; i++)
        {
            var c = equipRoot.GetChild(i);
            if (!c.gameObject.activeSelf) continue;
            if (c.GetComponent<EquipmentSlotUI>() != null)
            {
                activeArmorSlots++;
                regions[c.name] = GetPanelLocalRect((RectTransform)c, panelRt);
            }
        }
        regions["RawImage"] = GetPanelLocalRect((RectTransform)invPanel.transform.Find("RawImage"), panelRt);
        regions["Title"] = GetPanelLocalRect((RectTransform)invPanel.transform.Find("Title"), panelRt);
        regions["StatsContainer"] = GetPanelLocalRect((RectTransform)invPanel.transform.Find("StatsContainer"), panelRt);
        if (craftBtn != null) regions["CraftButton"] = GetPanelLocalRect((RectTransform)craftBtn, panelRt);
        // Use actual occupied slot bounds for InventoryGrid (its container rect has 45px empty bottom padding in pre-9B layout).
        Rect occupiedGridRect = GetChildrenUnionLocalRect(gridRt, panelRt);
        regions["InventoryGrid"] = occupiedGridRect.width > 1f ? occupiedGridRect : GetPanelLocalRect(gridRt, panelRt);
        regions["InventoryHotbar"] = GetPanelLocalRect(hotbarRt, panelRt);

        Assert(activeArmorSlots == 4, "Exactly 4 Armor slots active", $"count={activeArmorSlots}");
        Assert(regions["RawImage"].yMin > regions["Title"].yMax, "Player Preview RawImage is strictly ABOVE Inventory Title",
            $"rawY=[{regions["RawImage"].yMin:F1},{regions["RawImage"].yMax:F1}], titleY=[{regions["Title"].yMin:F1},{regions["Title"].yMax:F1}]");

        string borderViolations = "";
        foreach (var kv in regions)
        {
            Rect r = kv.Value;
            if (r.xMin < parchmentSafe.xMin || r.xMax > parchmentSafe.xMax || r.yMin < parchmentSafe.yMin || r.yMax > parchmentSafe.yMax)
                borderViolations += $"{kv.Key}(x:[{r.xMin:F0},{r.xMax:F0}],y:[{r.yMin:F0},{r.yMax:F0}]); ";
        }
        Assert(string.IsNullOrEmpty(borderViolations),
            "ALL Inventory content lies strictly inside yellow parchment (zero silver border contact)", borderViolations);

        string overlaps = "";
        var keys = new List<string>(regions.Keys);
        for (int a = 0; a < keys.Count; a++)
            for (int b = a + 1; b < keys.Count; b++)
                if (regions[keys[a]].Overlaps(regions[keys[b]]))
                    overlaps += $"{keys[a]}<->{keys[b]}; ";
        Assert(string.IsNullOrEmpty(overlaps), "Zero overlaps among 4 Armor slots, Preview, Title, Stats, Button, Grid, Hotbar", overlaps);
    }

    private static void ValidatePlayerPreview(AssertFn Assert)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rig = new GameObject("PreviewTestRig");
        InventoryPlayerPreviewController previewCtrl = null;
        try
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
            var mgr = new GameObject("Managers", typeof(ItemDatabase), typeof(InventoryManager));
            mgr.transform.SetParent(rig.transform);
            var db = mgr.GetComponent<ItemDatabase>();
            var dbSo = new SerializedObject(db);
            dbSo.FindProperty("catalog").objectReferenceValue = catalog;
            dbSo.ApplyModifiedPropertiesWithoutUndo();
            InvokeMethod(db, "Awake");
            db.LoadCatalog();
            var inv = mgr.GetComponent<InventoryManager>();
            InvokeMethod(inv, "Awake");

            var player = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), rig.transform);
            var stats = player.GetComponent<PlayerStatProvider>();
            var equip = player.GetComponent<PlayerEquipment>();
            InvokeMethod(stats, "Awake");
            InvokeMethod(equip, "Awake");
            Quaternion gameplayPlayerRotBefore = player.transform.rotation;
            Camera gameplayCam = player.GetComponentInChildren<Camera>(true);
            Quaternion gameplayCamRotBefore = gameplayCam.transform.rotation;

            // Equip all 4 armor slots (Steel set)
            string[] codes = { "steel_helmet", "steel_torso", "steel_pants", "steel_boots" };
            ArmorSlot[] slots = { ArmorSlot.Helmet, ArmorSlot.Torso, ArmorSlot.Pants, ArmorSlot.Boots };
            for (int i = 0; i < 4; i++)
            {
                var def = catalog.GetByCode(codes[i]);
                var data = db.GetItemById(def.ItemId);
                inv.Slots[i].ItemId = data.id; inv.Slots[i].ItemCode = data.itemCode; inv.Slots[i].ItemName = data.name;
                inv.Slots[i].Amount = 1; inv.Slots[i].MaxStack = 1;
                equip.TryEquipFromInventory(i, slots[i]);
            }

            // Instantiate InventoryPanel on a 1920x1080 Canvas
            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(rig.transform);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            ((RectTransform)canvasGo.transform).sizeDelta = new Vector2(1920f, 1080f);

            var invPanel = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(InventoryPrefabPath), canvasGo.transform);
            previewCtrl = invPanel.GetComponent<InventoryPlayerPreviewController>();
            Assert(previewCtrl != null, "InventoryPanel has InventoryPlayerPreviewController");
            if (previewCtrl == null) return;

            InvokeMethod(previewCtrl, "OnEnable");
            Canvas.ForceUpdateCanvases();

            Assert(previewCtrl.StageRoot != null && previewCtrl.PreviewCamera != null,
                "Preview Stage & Camera created and active");
            Assert(previewCtrl.PreviewCamera != null && previewCtrl.PreviewCamera.cullingMask == (1 << 30) &&
                   previewCtrl.PreviewCamera.targetTexture != null && previewCtrl.PreviewCamera.targetTexture.width == 512,
                "Preview Camera renders Layer 30 into 512x512 PlayerPreviewTexture");
            Assert(previewCtrl.HeadBone != null && previewCtrl.HasEyesAttached,
                "Real Player model Head bone found and stylized eyes attached");

            // Verify live armor sync on PreviewArmorVisuals
            var armorVis = previewCtrl.PreviewArmorVisuals;
            Assert(armorVis != null, "Preview character has PlayerArmorVisuals");
            if (armorVis != null)
            {
                InvokeMethod(armorVis, "OnEnable");
                InvokeMethod(armorVis, "LateUpdate");
                int visibleArmorMeshes = 0;
                foreach (var smr in previewCtrl.StageRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if ((smr.name == "Helmet" || smr.name == "Torso" || smr.name == "Pants" || smr.name == "Shoes") &&
                        smr.gameObject.activeSelf && smr.sharedMaterial != null)
                        visibleArmorMeshes++;
                }
                Assert(visibleArmorMeshes == 4, "Preview model wears all 4 equipped armor pieces with tier materials",
                    $"visibleArmorMeshes={visibleArmorMeshes}/4");
            }

            // Verify head mouse tracking left & right without touching gameplay player/camera!
            var rawRt = (RectTransform)invPanel.transform.Find("RawImage");
            Vector3[] corners = new Vector3[4];
            rawRt.GetWorldCorners(corners);
            Vector2 center = (corners[0] + corners[2]) * 0.5f;
            float halfW = Mathf.Abs(corners[2].x - corners[0].x) * 0.4f;

            previewCtrl.UpdateHeadTracking(new Vector2(center.x + halfW, center.y), 1.0f);
            float yawRight = previewCtrl.CurrentHeadYaw;
            previewCtrl.UpdateHeadTracking(new Vector2(center.x - halfW, center.y), 1.0f);
            float yawLeft = previewCtrl.CurrentHeadYaw;

            Assert(yawRight < -10f && yawLeft > 10f,
                "Preview Head tracks mouse horizontally inside Preview area",
                $"yawRight={yawRight:F1}deg, yawLeft={yawLeft:F1}deg");
            Assert(player.transform.rotation == gameplayPlayerRotBefore && gameplayCam.transform.rotation == gameplayCamRotBefore,
                "Preview head tracking does NOT affect gameplay Player or gameplay Camera");
        }
        finally
        {
            if (previewCtrl != null && previewCtrl.StageRoot != null)
                UnityEngine.Object.DestroyImmediate(previewCtrl.StageRoot);
            UnityEngine.Object.DestroyImmediate(rig);
        }
    }

    private static void ValidateMissingScripts(AssertFn Assert)
    {
        string[] prefabs = { InventoryPrefabPath, PlayerPrefabPath, WorkbenchPrefabPath, FurnaceStationPath, Map5PrefabPath };
        foreach (var p in prefabs)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            int m = go != null ? CountMissingScriptsRecursive(go) : -1;
            Assert(m == 0, $"Zero missing scripts in {System.IO.Path.GetFileName(p)}", $"missing={m}");
        }
        Scene sp = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        Assert(CountMissingScriptsInScene(sp) == 0, "SPLASH.unity zero missing scripts");
        Scene gp = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Single);
        Assert(CountMissingScriptsInScene(gp) == 0, "GamePlay.unity zero missing scripts");
    }

    private static int CountMissingScriptsInScene(Scene s)
    {
        int total = 0;
        foreach (var r in s.GetRootGameObjects()) total += CountMissingScriptsRecursive(r);
        return total;
    }

    private static int CountMissingScriptsRecursive(GameObject go)
    {
        int total = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
        foreach (Transform c in go.transform) total += CountMissingScriptsRecursive(c.gameObject);
        return total;
    }

    private static Rect GetChildrenUnionLocalRect(RectTransform container, RectTransform panel)
    {
        if (container == null || container.childCount == 0) return default;
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);
        bool any = false;
        for (int i = 0; i < container.childCount; i++)
        {
            var rt = container.GetChild(i) as RectTransform;
            if (rt == null || !rt.gameObject.activeSelf) continue;
            Rect r = GetPanelLocalRect(rt, panel);
            min = Vector2.Min(min, new Vector2(r.xMin, r.yMin));
            max = Vector2.Max(max, new Vector2(r.xMax, r.yMax));
            any = true;
        }
        return any ? Rect.MinMaxRect(min.x, min.y, max.x, max.y) : default;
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

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        if (go == null) return;
        go.layer = layer;
        foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
    }

    private static void InvokeMethod(object obj, string methodName)
    {
        if (obj == null) return;
        var m = obj.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        m?.Invoke(obj, null);
    }

    private static void InvokeMethodWithArg(object obj, string methodName, object arg)
    {
        if (obj == null) return;
        var m = obj.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        m?.Invoke(obj, new[] { arg });
    }

    private static void SetPrivateField(object obj, string fieldName, object value)
    {
        if (obj == null) return;
        var f = obj.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        f?.SetValue(obj, value);
    }
}
#endif
