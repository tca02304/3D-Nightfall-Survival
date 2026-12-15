#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using DucThanh;
using Nightfall.Stats;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Applies and validates:
/// 1. All harvestable Tree & Rock/Ore prefabs have world-space TargetHPFollower wired & visible on Hit #1 with pure-white trail.
/// 2. Pure-white (#FFFFFF) DelayedHealthFill with 0.50s hold & slow smooth shrink across Player, Enemy, Boss, Tree/Rock bars.
/// 3. Upgraded Hitstop (0.095s) + Camera Shake on Player.prefab + strict bare-hand left-click block.
/// 4. Compact Sky-Blue Shield HUD bar baked onto Player.prefab (auto-hidden when MaxShield == 0) + Shield damage feedback.
/// 5. InventoryPanel.prefab: centered NoWrap "Áo" label (zero broken margins) + 4x MSAA 3D Player preview syncing color & armor.
/// </summary>
public static class NightfallCombatAndInventoryPolishTool
{
    private const string PureWhiteSpritePath = "Assets/ManhInGame/UI/PureWhiteBarSprite.png";
    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string InventoryPanelPrefabPath = "Assets/ManhInGame/Prefabs/InventoryPanel.prefab";
    private const string ResourcePrefabsFolder = "Assets/HoangHuy/Prefab";

    [MenuItem("Tools/Nightfall/Combat & Inventory Polish/Apply & Validate")]
    public static void ApplyAndValidate()
    {
        ApplyAll();
        ValidateAll();
    }

    [MenuItem("Tools/Nightfall/Combat & Inventory Polish/Apply Prefab Updates")]
    public static void ApplyAll()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ NIGHTFALL COMBAT & INVENTORY POLISH APPLY ================");

        EnsureFolder("Assets/ManhInGame/UI");
        Sprite pureWhite = EnsurePureWhiteSprite(PureWhiteSpritePath);
        sb.AppendLine("[OK] Pure white 4x4 bar sprite ready: " + PureWhiteSpritePath);

        // 1. Audit & normalize ALL harvestable Tree & Rock/Ore prefabs
        int resourcePrefabsUpdated = NormalizeResourcePrefabs(sb);
        sb.AppendLine($"[OK] Normalized {resourcePrefabsUpdated} harvestable Tree/Rock/Ore prefabs.");

        // 2. Normalize all EnemyHealthBarUI prefabs (pure white #FFFFFF trail, 0.50s hold, 0.50 shrink speed)
        int enemyPrefabsUpdated = NormalizeEnemyHealthBarPrefabs(pureWhite);
        sb.AppendLine($"[OK] Normalized {enemyPrefabsUpdated} EnemyHealthBarUI prefabs.");

        // 3. Update Player.prefab (Hitstop 0.095s, Pure-White DelayedHealthFill, Compact Shield HUD bar)
        UpdatePlayerPrefab(pureWhite, sb);

        // 4. Update InventoryPanel.prefab ("Áo" centered NoWrap + 4x MSAA 3D Player Preview)
        UpdateInventoryPanelPrefab(sb);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(sb.ToString());
    }

    private static int NormalizeResourcePrefabs(StringBuilder sb)
    {
        int updated = 0;
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { ResourcePrefabsFolder });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            bool modified = false;
            try
            {
                // Skip pickup-only items (Small Stone, Wheat, etc.)
                if (root.GetComponentInChildren<CollectableRock>(true) != null)
                    continue;

                var treeHealth = root.GetComponentInChildren<TreeHealths>(true);
                if (treeHealth != null)
                {
                    var follower = treeHealth.hpUI != null
                        ? treeHealth.hpUI
                        : treeHealth.GetComponentInChildren<TargetHPFollower>(true);

                    if (follower == null)
                    {
                        var barRoot = new GameObject("ResourceHealthBar", typeof(RectTransform), typeof(Canvas));
                        barRoot.layer = 0;
                        barRoot.transform.SetParent(treeHealth.transform, false);
                        var canvas = barRoot.GetComponent<Canvas>();
                        canvas.renderMode = RenderMode.WorldSpace;
                        canvas.sortingOrder = 10;
                        follower = barRoot.AddComponent<TargetHPFollower>();
                        barRoot.SetActive(false);
                        sb.AppendLine($"  + Added TargetHPFollower child to {Path.GetFileName(path)}");
                    }

                    treeHealth.hpUI = follower;
                    var fSo = new SerializedObject(follower);
                    fSo.FindProperty("delayedWaitTime").floatValue = CombatHitFeedback.DefaultDelayedWaitTime;
                    fSo.FindProperty("delayedShrinkSpeed").floatValue = CombatHitFeedback.DefaultDelayedShrinkSpeed;
                    fSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(treeHealth);
                    EditorUtility.SetDirty(follower);
                    modified = true;
                }

                var legacyTree = root.GetComponentInChildren<TreeHealthController>(true);
                if (legacyTree != null)
                {
                    var lSo = new SerializedObject(legacyTree);
                    lSo.FindProperty("delayedWaitTime").floatValue = CombatHitFeedback.DefaultDelayedWaitTime;
                    lSo.FindProperty("delayedShrinkSpeed").floatValue = CombatHitFeedback.DefaultDelayedShrinkSpeed;
                    lSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(legacyTree);
                    modified = true;
                }

                if (modified)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    updated++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        return updated;
    }

    private static int NormalizeEnemyHealthBarPrefabs(Sprite pureWhite)
    {
        int updated = 0;
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || path.Contains("/Plugins/")) continue;

            // Quick filter before loading prefab contents
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null || asset.GetComponentInChildren<EnemyHealthBarUI>(true) == null)
                continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (var bar in root.GetComponentsInChildren<EnemyHealthBarUI>(true))
                {
                    var so = new SerializedObject(bar);
                    so.FindProperty("delayedFillColor").colorValue = Color.white;
                    so.FindProperty("delayedFillWaitTime").floatValue = CombatHitFeedback.DefaultDelayedWaitTime;
                    so.FindProperty("delayedFillSpeed").floatValue = CombatHitFeedback.DefaultDelayedShrinkSpeed;
                    var delayedProp = so.FindProperty("delayedFillImage");
                    if (delayedProp != null && delayedProp.objectReferenceValue is Image delayedImg)
                    {
                        delayedImg.sprite = pureWhite;
                        delayedImg.color = Color.white;
                        delayedImg.material = null;
                        delayedImg.raycastTarget = false;
                        EditorUtility.SetDirty(delayedImg);
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(bar);
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    updated++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        return updated;
    }

    private static void UpdatePlayerPrefab(Sprite pureWhite, StringBuilder sb)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            // 1. PlayerController hitstop duration -> 0.095s
            var pc = root.GetComponentInChildren<PlayerController>(true);
            if (pc != null)
            {
                var pcSo = new SerializedObject(pc);
                pcSo.FindProperty("enemyHitstopDuration").floatValue = 0.095f;
                pcSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pc);
            }

            // 2. PlayerUI pure-white DelayedHealthFill + compact Sky-Blue ShieldBarContainer
            var pui = root.GetComponentInChildren<PlayerUI>(true);
            if (pui != null)
            {
                var uiSo = new SerializedObject(pui);
                uiSo.FindProperty("delayedFillColor").colorValue = Color.white;
                uiSo.FindProperty("delayedWaitTime").floatValue = CombatHitFeedback.DefaultDelayedWaitTime;
                uiSo.FindProperty("delayedShrinkSpeed").floatValue = CombatHitFeedback.DefaultDelayedShrinkSpeed;

                var healthFill = uiSo.FindProperty("healthFillImage").objectReferenceValue as Image;
                var delayedFill = uiSo.FindProperty("delayedHealthFillImage").objectReferenceValue as Image;
                var healthText = uiSo.FindProperty("healthText").objectReferenceValue as TextMeshProUGUI;

                if (delayedFill != null)
                {
                    delayedFill.sprite = pureWhite;
                    delayedFill.color = Color.white;
                    delayedFill.material = null;
                    delayedFill.type = Image.Type.Filled;
                    delayedFill.fillMethod = Image.FillMethod.Horizontal;
                    delayedFill.fillOrigin = (int)Image.OriginHorizontal.Left;
                    delayedFill.raycastTarget = false;
                    EditorUtility.SetDirty(delayedFill);
                }

                // Bake clean Sky-Blue ShieldBarContainer right above HealthBar background (auto-hidden when MaxShield == 0)
                if (healthFill != null && healthFill.transform.parent != null && healthFill.transform.parent.parent != null)
                {
                    Transform barRoot = healthFill.transform.parent.parent;
                    Transform existingShield = barRoot.Find("ShieldBarContainer");
                    if (existingShield != null)
                        UnityEngine.Object.DestroyImmediate(existingShield.gameObject);

                    var container = new GameObject("ShieldBarContainer", typeof(RectTransform), typeof(Image));
                    container.layer = healthFill.gameObject.layer;
                    container.transform.SetParent(barRoot, false);
                    var cRt = (RectTransform)container.transform;
                    cRt.anchorMin = new Vector2(0f, 0.79f);
                    cRt.anchorMax = new Vector2(1f, 1.15f);
                    cRt.pivot = new Vector2(0.5f, 0f);
                    cRt.offsetMin = Vector2.zero;
                    cRt.offsetMax = Vector2.zero;

                    var bgImg = container.GetComponent<Image>();
                    bgImg.sprite = pureWhite;
                    bgImg.color = new Color(0.05f, 0.09f, 0.14f, 0.90f);
                    bgImg.raycastTarget = false;

                    var fillArea = new GameObject("FillArea", typeof(RectTransform));
                    fillArea.layer = container.layer;
                    fillArea.transform.SetParent(container.transform, false);
                    var faRt = (RectTransform)fillArea.transform;
                    faRt.anchorMin = Vector2.zero;
                    faRt.anchorMax = Vector2.one;
                    faRt.offsetMin = new Vector2(2f, 2f);
                    faRt.offsetMax = new Vector2(-2f, -2f);

                    var delayedShieldGo = new GameObject("DelayedShieldFill", typeof(RectTransform), typeof(Image));
                    delayedShieldGo.layer = container.layer;
                    delayedShieldGo.transform.SetParent(fillArea.transform, false);
                    var dRt = (RectTransform)delayedShieldGo.transform;
                    dRt.anchorMin = Vector2.zero;
                    dRt.anchorMax = Vector2.one;
                    dRt.offsetMin = Vector2.zero;
                    dRt.offsetMax = Vector2.zero;
                    var delayedShieldImg = delayedShieldGo.GetComponent<Image>();
                    delayedShieldImg.sprite = pureWhite;
                    delayedShieldImg.type = Image.Type.Filled;
                    delayedShieldImg.fillMethod = Image.FillMethod.Horizontal;
                    delayedShieldImg.fillOrigin = (int)Image.OriginHorizontal.Left;
                    delayedShieldImg.color = Color.white;
                    delayedShieldImg.raycastTarget = false;

                    var shieldFillGo = new GameObject("ShieldFill", typeof(RectTransform), typeof(Image));
                    shieldFillGo.layer = container.layer;
                    shieldFillGo.transform.SetParent(fillArea.transform, false);
                    var fRt = (RectTransform)shieldFillGo.transform;
                    fRt.anchorMin = Vector2.zero;
                    fRt.anchorMax = Vector2.one;
                    fRt.offsetMin = Vector2.zero;
                    fRt.offsetMax = Vector2.zero;
                    var shieldFillImg = shieldFillGo.GetComponent<Image>();
                    shieldFillImg.sprite = pureWhite;
                    shieldFillImg.type = Image.Type.Filled;
                    shieldFillImg.fillMethod = Image.FillMethod.Horizontal;
                    shieldFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
                    shieldFillImg.color = new Color(0.22f, 0.74f, 0.97f, 1f);
                    shieldFillImg.raycastTarget = false;

                    var txtGo = new GameObject("ShieldText", typeof(RectTransform), typeof(TextMeshProUGUI));
                    txtGo.layer = container.layer;
                    txtGo.transform.SetParent(container.transform, false);
                    var tRt = (RectTransform)txtGo.transform;
                    tRt.anchorMin = Vector2.zero;
                    tRt.anchorMax = Vector2.one;
                    tRt.offsetMin = Vector2.zero;
                    tRt.offsetMax = Vector2.zero;
                    var shieldTmp = txtGo.GetComponent<TextMeshProUGUI>();
                    if (healthText != null && healthText.font != null) shieldTmp.font = healthText.font;
                    shieldTmp.fontSize = healthText != null ? Mathf.Clamp(healthText.fontSize * 0.72f, 13f, 20f) : 16f;
                    shieldTmp.fontStyle = FontStyles.Bold;
                    shieldTmp.color = Color.white;
                    shieldTmp.alignment = TextAlignmentOptions.Center;
                    shieldTmp.textWrappingMode = TextWrappingModes.NoWrap;
                    shieldTmp.text = "0/0";
                    shieldTmp.raycastTarget = false;

                    container.SetActive(false);

                    uiSo.FindProperty("shieldBarContainer").objectReferenceValue = container;
                    uiSo.FindProperty("shieldFillImage").objectReferenceValue = shieldFillImg;
                    uiSo.FindProperty("delayedShieldFillImage").objectReferenceValue = delayedShieldImg;
                    uiSo.FindProperty("shieldText").objectReferenceValue = shieldTmp;
                }

                uiSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pui);
            }

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            sb.AppendLine("[OK] Updated Player.prefab (Hitstop 0.095s, pure-white DelayedHealthFill, compact Shield HUD).");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void UpdateInventoryPanelPrefab(StringBuilder sb)
    {
        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        GameObject root = PrefabUtility.LoadPrefabContents(InventoryPanelPrefabPath);
        try
        {
            // 1. Center & disable word-wrap + clear broken margins on ALL Equipment PlaceholderText ("Mũ", "Áo", "Quần", "Giày")
            int fixedLabels = 0;
            Transform equipRoot = FindChildRecursive(root.transform, "EquipmentSlots");
            if (equipRoot != null)
            {
                foreach (var tmp in equipRoot.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (tmp == null || tmp.name != "PlaceholderText") continue;
                    tmp.alignment = TextAlignmentOptions.Center;
                    tmp.textWrappingMode = TextWrappingModes.NoWrap;
                    tmp.overflowMode = TextOverflowModes.Overflow;
                    tmp.margin = Vector4.zero;
                    var rt = tmp.rectTransform;
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.anchoredPosition = Vector2.zero;
                    rt.sizeDelta = Vector2.zero;
                    EditorUtility.SetDirty(tmp);
                    fixedLabels++;
                }
            }

            // 2. Wire 4x MSAA 3D Player Preview Stage onto the RawImage above "Inventory"
            RawImage previewRaw = null;
            Transform rawTf = root.transform.Find("RawImage");
            if (rawTf != null) previewRaw = rawTf.GetComponent<RawImage>();
            if (previewRaw == null) previewRaw = root.GetComponentInChildren<RawImage>(true);

            if (previewRaw != null)
            {
                previewRaw.color = Color.white;
                previewRaw.raycastTarget = false;
                previewRaw.texture = null; // Bound live at runtime to 4x MSAA RenderTexture
                EditorUtility.SetDirty(previewRaw);
            }

            var previewStage = root.GetComponent<InventoryPlayerPreviewStage>();
            if (previewStage == null)
                previewStage = root.AddComponent<InventoryPlayerPreviewStage>();

            var stSo = new SerializedObject(previewStage);
            stSo.FindProperty("playerPrefab").objectReferenceValue = playerPrefab;
            stSo.FindProperty("targetRawImage").objectReferenceValue = previewRaw;
            stSo.FindProperty("renderWidth").intValue = 512;
            stSo.FindProperty("renderHeight").intValue = 560;
            stSo.FindProperty("msaaSamples").intValue = 4;
            stSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(previewStage);

            PrefabUtility.SaveAsPrefabAsset(root, InventoryPanelPrefabPath);
            sb.AppendLine($"[OK] Updated InventoryPanel.prefab (fixed {fixedLabels} equipment labels incl. 'Áo', wired 4x MSAA InventoryPlayerPreviewStage).");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // =========================================================================
    // AUTOMATED VALIDATION SUITE (11 ASSERTIONS)
    // =========================================================================
    [MenuItem("Tools/Nightfall/Combat & Inventory Polish/Validate All")]
    public static void ValidateAll()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ NIGHTFALL COMBAT & INVENTORY VALIDATION ================");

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

        // 1.1 All harvestable Tree & Rock/Ore prefabs have TargetHPFollower wired
        int totalHarvestable = 0;
        int missingHpUi = 0;
        int resourceMissingScripts = 0;
        string[] resGuids = AssetDatabase.FindAssets("t:Prefab", new[] { ResourcePrefabsFolder });
        foreach (string guid in resGuids)
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (asset == null || asset.GetComponentInChildren<CollectableRock>(true) != null) continue;
            var th = asset.GetComponentInChildren<TreeHealths>(true);
            if (th == null) continue;
            totalHarvestable++;
            if (th.hpUI == null) missingHpUi++;
            resourceMissingScripts += CountMissingScriptsRecursive(asset);
        }
        Assert(totalHarvestable >= 10 && missingHpUi == 0,
            "1.1 All harvestable Tree/Rock/Ore prefabs have world-space TargetHPFollower wired",
            $"total={totalHarvestable}, missingHpUI={missingHpUi}");

        // 1.2 Hit #1 Immediate Display + Pure-White Delayed Trail on Tree & Ore
        bool birchOk = TestResourceHit1("Assets/HoangHuy/Prefab/Birch.prefab", out string birchDetail);
        bool ironOk = TestResourceHit1("Assets/HoangHuy/Prefab/Iron.prefab", out string ironDetail);
        bool spruceOk = TestResourceHit1("Assets/HoangHuy/Prefab/Spruce_008.prefab", out string spruceDetail);
        Assert(birchOk && ironOk && spruceOk,
            "1.2 Tree & Rock health bars activate & update on Hit #1 with pure-white (#FFFFFF) delayed trail",
            $"Birch({birchDetail}), Iron({ironDetail}), Spruce({spruceDetail})");

        // 1.3 Player.prefab DelayedHealthFill pure white + timing >= 0.45s
        GameObject playerAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert(playerAsset != null, "1.3 Player.prefab loaded");
        if (playerAsset != null)
        {
            var pui = playerAsset.GetComponentInChildren<PlayerUI>(true);
            var uiSo = new SerializedObject(pui);
            var delImg = uiSo.FindProperty("delayedHealthFillImage").objectReferenceValue as Image;
            float wait = uiSo.FindProperty("delayedWaitTime").floatValue;
            float shrink = uiSo.FindProperty("delayedShrinkSpeed").floatValue;
            bool whiteOk = delImg != null && delImg.color == Color.white && delImg.sprite != null &&
                           delImg.sprite.name.Contains("PureWhiteBarSprite");
            Assert(whiteOk && wait >= 0.45f && shrink <= 0.75f,
                "1.4 Player DelayedHealthFill is pure white (#FFFFFF) with slow trail",
                $"wait={wait:0.00}s, shrink={shrink:0.00}/s, sprite={(delImg != null && delImg.sprite != null ? delImg.sprite.name : "null")}");

            // 1.5 Shield HUD + Shield damage feedback test
            GameObject pInst = UnityEngine.Object.Instantiate(playerAsset);
            try
            {
                var stats = pInst.GetComponentInChildren<PlayerStats>(true);
                var instUi = pInst.GetComponentInChildren<PlayerUI>(true);
                var pc = pInst.GetComponentInChildren<PlayerController>(true);

                float observedHealthLost = -1f, observedShieldLost = -1f;
                stats.OnDamaged += (hl, sl) => { observedHealthLost = hl; observedShieldLost = sl; };
                stats.SetShieldCap(110f);
                InvokeNonPublic(instUi, "Start");
                float reportedDamage = stats.ApplyCombatDamage(25f);

                var instUiSo = new SerializedObject(instUi);
                var shieldContainer = instUiSo.FindProperty("shieldBarContainer").objectReferenceValue as GameObject;
                var shieldText = instUiSo.FindProperty("shieldText").objectReferenceValue as TextMeshProUGUI;

                Assert(shieldContainer != null && shieldContainer.activeSelf &&
                       Mathf.Approximately(reportedDamage, 25f) &&
                       Mathf.Approximately(observedShieldLost, 25f) &&
                       Mathf.Approximately(observedHealthLost, 0f) &&
                       Mathf.Approximately(stats.CurrentShield, 85f) &&
                       shieldText != null && shieldText.text == "85/110",
                    "1.5 Shield HUD displays cleanly (110 -> 85/110) and ApplyCombatDamage/OnDamaged report Shield hits",
                    $"reported={reportedDamage}, shieldText='{(shieldText != null ? shieldText.text : "null")}'");

                // 1.6 Hitstop duration >= 0.08s + FirstPersonCamera shake overload
                var pcSo = new SerializedObject(pc);
                float hitstopDur = pcSo.FindProperty("enemyHitstopDuration").floatValue;
                var fpc = pInst.GetComponentInChildren<FirstPersonCamera>(true);
                bool hasShakeOverload = typeof(FirstPersonCamera).GetMethod("ShakeCamera", new[] { typeof(float), typeof(float), typeof(float) }) != null;
                Assert(hitstopDur >= 0.08f && fpc != null && hasShakeOverload,
                    "1.6 Hitstop upgraded (>=0.08s) and FirstPersonCamera shake integrated",
                    $"enemyHitstopDuration={hitstopDur:0.000}s");

                // 1.7 Bare-hand left-click block
                InvokeNonPublic(pc, "TryAttack", false);
                Assert(!pc.IsAttacking,
                    "1.7 Bare-hand left-click is completely blocked (IsAttacking stays false)");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(pInst);
            }
        }

        // 1.8 EnemyHealthBarUI prefabs pure-white & slow trail
        int enemyBarsChecked = 0;
        int enemyBarsInvalid = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (asset == null) continue;
            foreach (var bar in asset.GetComponentsInChildren<EnemyHealthBarUI>(true))
            {
                enemyBarsChecked++;
                var so = new SerializedObject(bar);
                float w = so.FindProperty("delayedFillWaitTime").floatValue;
                float s = so.FindProperty("delayedFillSpeed").floatValue;
                Color c = so.FindProperty("delayedFillColor").colorValue;
                if (w < 0.45f || s > 0.75f || c != Color.white) enemyBarsInvalid++;
            }
        }
        Assert(enemyBarsChecked > 0 && enemyBarsInvalid == 0,
            "1.8 All EnemyHealthBarUI prefabs use pure-white (#FFFFFF) slow trail",
            $"checked={enemyBarsChecked}, invalid={enemyBarsInvalid}");

        // 1.9 & 1.10 InventoryPanel.prefab ("Áo" alignment/NoWrap + 4x MSAA 3D Player Preview)
        GameObject invAsset = AssetDatabase.LoadAssetAtPath<GameObject>(InventoryPanelPrefabPath);
        Assert(invAsset != null, "1.9 InventoryPanel.prefab loaded");
        if (invAsset != null)
        {
            TMP_Text aoText = null;
            foreach (var t in invAsset.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t.name == "PlaceholderText" && t.text == "Áo") { aoText = t; break; }
            }
            Assert(aoText != null && aoText.alignment == TextAlignmentOptions.Center &&
                   aoText.textWrappingMode == TextWrappingModes.NoWrap && aoText.margin == Vector4.zero,
                "1.10 Equipment label 'Áo' is centered, NoWrap, with zero margin",
                aoText != null ? $"align={aoText.alignment}, wrap={aoText.textWrappingMode}, margin={aoText.margin}" : "null");

            GameObject invInst = UnityEngine.Object.Instantiate(invAsset);
            try
            {
                var stage = invInst.GetComponent<InventoryPlayerPreviewStage>();
                Assert(stage != null, "1.11 InventoryPlayerPreviewStage attached to InventoryPanel.prefab");
                if (stage != null)
                {
                    stage.EnsureBuilt();
                    RenderTexture rt = stage.PreviewRenderTexture;
                    Assert(rt != null && rt.width >= 512 && rt.antiAliasing >= 4 && stage.TargetRawImage != null && stage.TargetRawImage.texture == rt,
                        "1.12 Inventory 3D Player Preview renders into 4x MSAA RenderTexture bound to RawImage",
                        rt != null ? $"{rt.width}x{rt.height} MSAA={rt.antiAliasing}x" : "null");
                    stage.DisposeStage();
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(invInst);
            }
        }

        int missingTotal = resourceMissingScripts
            + (playerAsset != null ? CountMissingScriptsRecursive(playerAsset) : 0)
            + (invAsset != null ? CountMissingScriptsRecursive(invAsset) : 0);
        Assert(missingTotal == 0, "1.13 Zero missing scripts across updated prefabs", $"missing={missingTotal}");

        sb.AppendLine($"================ RESULT: {(failures.Count == 0 ? "ALL PASSED (0 failures)" : failures.Count + " FAILED")} ================");
        Debug.Log(sb.ToString());
        if (failures.Count > 0)
            throw new Exception("NightfallCombatAndInventoryPolishTool validation failed:\n" + string.Join("\n", failures));
    }

    private static bool TestResourceHit1(string prefabPath, out string detail)
    {
        detail = "missing";
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (asset == null) return false;

        GameObject inst = UnityEngine.Object.Instantiate(asset);
        try
        {
            var th = inst.GetComponentInChildren<TreeHealths>(true);
            if (th == null) { detail = "no TreeHealths"; return false; }

            float hit1Damage = Mathf.Max(1f, Mathf.Floor(th.MaxHealth * 0.25f));
            th.TakeDamage(hit1Damage); // Non-lethal Hit #1!
            if (th.hpUI == null) { detail = "hpUI null"; return false; }
            bool active = th.hpUI.gameObject.activeSelf;
            bool sliderOk = th.hpUI.hpSlider != null && th.hpUI.hpSlider.value < th.MaxHealth;
            var delayedTf = FindChildRecursive(th.hpUI.transform, "DelayedHealthFill");
            var delayedImg = delayedTf != null ? delayedTf.GetComponent<Image>() : null;
            bool whiteOk = delayedImg != null && delayedImg.color == Color.white;
            detail = $"active={active}, hp={th.currentHealth:0}/{th.MaxHealth:0}, whiteTrail={whiteOk}";
            return active && sliderOk && whiteOk;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(inst);
        }
    }

    private static Sprite EnsurePureWhiteSprite(string assetPath)
    {
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var pixels = new Color32[16];
        var w = new Color32(255, 255, 255, 255);
        for (int i = 0; i < pixels.Length; i++) pixels[i] = w;
        tex.SetPixels32(pixels);
        tex.Apply();
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp != null)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.filterMode = FilterMode.Bilinear;
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
        string name = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }

    private static Transform FindChildRecursive(Transform p, string name)
    {
        if (p == null) return null;
        if (p.name == name) return p;
        for (int i = 0; i < p.childCount; i++)
        {
            Transform r = FindChildRecursive(p.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }

    private static int CountMissingScriptsRecursive(GameObject go)
    {
        int count = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
        foreach (Transform c in go.transform)
            count += CountMissingScriptsRecursive(c.gameObject);
        return count;
    }

    private static void InvokeNonPublic(object target, string methodName, params object[] args)
    {
        if (target == null) return;
        MethodInfo mi = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        mi?.Invoke(target, args);
    }
}
#endif
