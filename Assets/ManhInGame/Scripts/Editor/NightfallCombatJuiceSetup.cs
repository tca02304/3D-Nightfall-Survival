#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using DucThanh;
using Nightfall.Stats;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Generates the soft procedural pickup WAV, wires Player.prefab (playerHit.ogg + SFX_PickupSoft.wav + white DelayedHealthFill),
/// syncs EnemyHealthBarUI prefabs to instant-drop + white trail, and runs automated combat juice & bare-hand rule verification.
/// </summary>
public static class NightfallCombatJuiceSetup
{
    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string PlayerHitClipPath = "Assets/Asset3D/AudioClip/playerHit.ogg";
    private const string SoftPickupWavPath = "Assets/ManhInGame/Audio/SFX_PickupSoft.wav";

    [MenuItem("Tools/Nightfall/Combat Juice & Audio/Apply All & Validate")]
    public static void ApplyAllAndValidate()
    {
        ApplyAll();
        ValidateAll();
    }

    [MenuItem("Tools/Nightfall/Combat Juice & Audio/Apply All")]
    public static void ApplyAll()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ NIGHTFALL COMBAT JUICE & AUDIO SETUP ================");

        // 1. Generate gentle, warm procedural pickup WAV
        GenerateSoftPickupWav(SoftPickupWavPath);
        AssetDatabase.ImportAsset(SoftPickupWavPath, ImportAssetOptions.ForceUpdate);
        sb.AppendLine("[OK] Generated soft pickup WAV at " + SoftPickupWavPath);

        AudioClip softPickupClip = AssetDatabase.LoadAssetAtPath<AudioClip>(SoftPickupWavPath);
        AudioClip playerHitClip = AssetDatabase.LoadAssetAtPath<AudioClip>(PlayerHitClipPath);

        // 2. Wire Player.prefab (GameplayAudioManager + PlayerUI white damage trail + PlayerController hitstop)
        ConfigurePlayerPrefab(softPickupClip, playerHitClip, sb);

        // 3. Ensure all EnemyHealthBarUI prefabs use instant drop + pure white delayed trail
        ConfigureEnemyHealthBarPrefabs(sb);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(sb.ToString());
    }

    private static void ConfigurePlayerPrefab(AudioClip softPickupClip, AudioClip playerHitClip, StringBuilder sb)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        if (root == null)
        {
            sb.AppendLine("[ERROR] Could not load " + PlayerPrefabPath);
            return;
        }

        try
        {
            var stats = root.GetComponent<PlayerStats>();
            var ctrl = root.GetComponent<PlayerController>();

            // A) GameplayAudioManager: soft pickup WAV + playerHit.ogg on Player damaged
            var audioMgr = root.GetComponentInChildren<GameplayAudioManager>(true);
            if (audioMgr == null)
                audioMgr = root.AddComponent<GameplayAudioManager>();

            var audioSo = new SerializedObject(audioMgr);
            audioSo.FindProperty("pickupVolumeScale").floatValue = 0.85f;
            audioSo.FindProperty("playerHurtVolumeScale").floatValue = 1.0f;
            if (stats != null)
                audioSo.FindProperty("playerStats").objectReferenceValue = stats;
            if (ctrl != null)
                audioSo.FindProperty("playerController").objectReferenceValue = ctrl;

            SetSoundGroup(audioSo.FindProperty("pickupDefault"), softPickupClip, 0.40f, 0.94f, 1.06f);
            SetSoundGroup(audioSo.FindProperty("pickupConsumable"), softPickupClip, 0.42f, 0.97f, 1.09f);
            SetSoundGroup(audioSo.FindProperty("pickupEquipment"), softPickupClip, 0.44f, 0.90f, 1.02f);
            if (playerHitClip != null)
                SetSoundGroup(audioSo.FindProperty("playerHurt"), playerHitClip, 0.85f, 0.92f, 1.06f);

            audioSo.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine("[OK] Wired GameplayAudioManager on Player.prefab (playerHit.ogg + SFX_PickupSoft.wav)");

            // B) PlayerUI: pre-create pure-white DelayedHealthFill directly behind healthFillImage
            var playerUi = root.GetComponentInChildren<PlayerUI>(true);
            if (playerUi != null)
            {
                var uiSo = new SerializedObject(playerUi);
                Image healthFill = uiSo.FindProperty("healthFillImage").objectReferenceValue as Image;
                if (healthFill != null && healthFill.transform.parent != null)
                {
                    Transform parent = healthFill.transform.parent;
                    Transform existing = parent.Find("DelayedHealthFill");
                    GameObject delayedGo;
                    if (existing != null)
                    {
                        delayedGo = existing.gameObject;
                    }
                    else
                    {
                        delayedGo = new GameObject("DelayedHealthFill", typeof(RectTransform), typeof(Image));
                        delayedGo.layer = healthFill.gameObject.layer;
                        delayedGo.transform.SetParent(parent, false);
                    }
                    delayedGo.transform.SetSiblingIndex(healthFill.transform.GetSiblingIndex());

                    RectTransform srcRt = healthFill.rectTransform;
                    RectTransform dstRt = delayedGo.GetComponent<RectTransform>();
                    dstRt.anchorMin = srcRt.anchorMin;
                    dstRt.anchorMax = srcRt.anchorMax;
                    dstRt.pivot = srcRt.pivot;
                    dstRt.anchoredPosition = srcRt.anchoredPosition;
                    dstRt.sizeDelta = srcRt.sizeDelta;
                    dstRt.localRotation = srcRt.localRotation;
                    dstRt.localScale = srcRt.localScale;

                    Image delayedImg = delayedGo.GetComponent<Image>();
                    delayedImg.sprite = healthFill.sprite;
                    delayedImg.type = healthFill.type;
                    delayedImg.fillMethod = healthFill.fillMethod;
                    delayedImg.fillOrigin = healthFill.fillOrigin;
                    delayedImg.fillClockwise = healthFill.fillClockwise;
                    delayedImg.preserveAspect = healthFill.preserveAspect;
                    delayedImg.color = Color.white;
                    delayedImg.raycastTarget = false;

                    uiSo.FindProperty("delayedHealthFillImage").objectReferenceValue = delayedImg;
                    uiSo.FindProperty("delayedFillColor").colorValue = Color.white;
                    uiSo.FindProperty("delayedWaitTime").floatValue = 0.22f;
                    uiSo.FindProperty("delayedShrinkSpeed").floatValue = 1.6f;
                    uiSo.ApplyModifiedPropertiesWithoutUndo();
                    sb.AppendLine("[OK] Added white DelayedHealthFill behind healthFillImage on Player.prefab");
                }
            }

            // C) PlayerController: confirm hitstop duration in [0.04, 0.06]
            if (ctrl != null)
            {
                var ctrlSo = new SerializedObject(ctrl);
                var hsProp = ctrlSo.FindProperty("enemyHitstopDuration");
                if (hsProp != null) hsProp.floatValue = 0.05f;
                ctrlSo.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            sb.AppendLine("[OK] Saved " + PlayerPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void ConfigureEnemyHealthBarPrefabs(StringBuilder sb)
    {
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        int updated = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) ||
                path.Contains("/Photon/") ||
                path.Contains("/TextMesh Pro/") ||
                path.Contains("/Plugins/"))
                continue;

            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefabAsset == null || prefabAsset.GetComponentInChildren<EnemyHealthBarUI>(true) == null)
                continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            if (root == null) continue;
            try
            {
                bool dirty = false;
                foreach (var bar in root.GetComponentsInChildren<EnemyHealthBarUI>(true))
                {
                    var so = new SerializedObject(bar);
                    so.FindProperty("smoothFill").boolValue = false;
                    so.FindProperty("delayedFillSpeed").floatValue = 1.8f;
                    so.FindProperty("delayedFillWaitTime").floatValue = 0.22f;
                    so.FindProperty("delayedFillColor").colorValue = Color.white;

                    Image delayedImg = so.FindProperty("delayedFillImage").objectReferenceValue as Image;
                    if (delayedImg != null)
                    {
                        delayedImg.color = Color.white;
                        delayedImg.raycastTarget = false;
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                    dirty = true;
                }

                if (dirty)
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

        sb.AppendLine($"[OK] Updated {updated} Enemy prefab(s) with instant-drop + white delayed health trail.");
    }

    /// <summary>
    /// Generates a gentle, warm, pleasant 16-bit 44.1kHz mono PCM WAV:
    /// soft marimba-like rising pop (390Hz -> 640Hz) + very subtle low-pass filtered rustle.
    /// Zero harsh metallic high frequencies.
    /// </summary>
    private static void GenerateSoftPickupWav(string assetPath)
    {
        string dir = Path.GetDirectoryName(assetPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        const int sampleRate = 44100;
        const float duration = 0.115f;
        int sampleCount = Mathf.RoundToInt(sampleRate * duration);
        short[] pcm = new short[sampleCount];

        var rng = new System.Random(2026);
        float phase1 = 0f;
        float phase2 = 0f;
        float lp1 = 0f;
        float lp2 = 0f;

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;
            float u = t / duration;

            // Smooth raised-cosine attack (6ms) + warm exponential decay
            float attack = t < 0.006f ? 0.5f * (1f - Mathf.Cos(Mathf.PI * t / 0.006f)) : 1f;
            float release = Mathf.Exp(-t * 30f) * (1f - u * u * u);
            float env = attack * release;

            // Gentle upward pop pitch contour (390Hz -> 640Hz)
            float freq = Mathf.Lerp(390f, 640f, 1f - Mathf.Pow(1f - u, 2.2f));
            phase1 += 2f * Mathf.PI * freq / sampleRate;
            phase2 += 2f * Mathf.PI * (freq * 2f) / sampleRate;

            float tone = Mathf.Sin(phase1) * 0.82f + Mathf.Sin(phase2) * 0.14f;

            // Whisper-soft double low-pass filtered cloth/leaf rustle
            float white = (float)rng.NextDouble() * 2f - 1f;
            lp1 = lp1 * 0.90f + white * 0.10f;
            lp2 = lp2 * 0.88f + lp1 * 0.12f;
            float rustleEnv = attack * Mathf.Exp(-t * 42f);

            float sample = (tone * env * 0.56f) + (lp2 * rustleEnv * 0.24f);
            sample = Mathf.Clamp(sample, -0.95f, 0.95f);
            pcm[i] = (short)Mathf.RoundToInt(sample * short.MaxValue);
        }

        WriteWav16Mono(assetPath, sampleRate, pcm);
    }

    private static void WriteWav16Mono(string path, int sampleRate, short[] samples)
    {
        int byteRate = sampleRate * 2;
        int dataSize = samples.Length * 2;
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataSize);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1); // PCM
            bw.Write((short)1); // Mono
            bw.Write(sampleRate);
            bw.Write(byteRate);
            bw.Write((short)2); // BlockAlign
            bw.Write((short)16); // BitsPerSample
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataSize);
            for (int i = 0; i < samples.Length; i++)
                bw.Write(samples[i]);
        }
    }

    private static void SetSoundGroup(SerializedProperty groupProp, AudioClip clip, float volume, float minPitch, float maxPitch)
    {
        if (groupProp == null) return;
        var clipsProp = groupProp.FindPropertyRelative("clips");
        if (clipsProp != null && clipsProp.isArray)
        {
            clipsProp.arraySize = clip != null ? 1 : 0;
            if (clip != null)
                clipsProp.GetArrayElementAtIndex(0).objectReferenceValue = clip;
        }
        var volProp = groupProp.FindPropertyRelative("volume");
        if (volProp != null) volProp.floatValue = volume;
        var minP = groupProp.FindPropertyRelative("minPitch");
        if (minP != null) minP.floatValue = minPitch;
        var maxP = groupProp.FindPropertyRelative("maxPitch");
        if (maxP != null) maxP.floatValue = maxPitch;
    }

    // =========================================================================
    // VALIDATION SUITE
    // =========================================================================
    [MenuItem("Tools/Nightfall/Combat Juice & Audio/Validate All")]
    public static void ValidateAll()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ NIGHTFALL COMBAT JUICE & AUDIO VALIDATION ================");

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

        // 1. Soft Pickup WAV check
        AudioClip softPickup = AssetDatabase.LoadAssetAtPath<AudioClip>(SoftPickupWavPath);
        AudioClip playerHit = AssetDatabase.LoadAssetAtPath<AudioClip>(PlayerHitClipPath);
        Assert(softPickup != null && softPickup.length > 0.08f, "1.1 SFX_PickupSoft.wav generated and imported cleanly", softPickup != null ? $"len={softPickup.length:F3}s" : "null");
        Assert(playerHit != null, "1.2 Existing playerHit.ogg found in project");

        // 2. Player.prefab wiring check
        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert(playerPrefab != null, "2.1 Player.prefab loaded");
        if (playerPrefab != null)
        {
            var audioMgr = playerPrefab.GetComponentInChildren<GameplayAudioManager>(true);
            Assert(audioMgr != null, "2.2 GameplayAudioManager present on Player.prefab");
            if (audioMgr != null)
            {
                var aso = new SerializedObject(audioMgr);
                var hurtClips = aso.FindProperty("playerHurt.clips");
                var pickClips = aso.FindProperty("pickupDefault.clips");
                float pickVol = aso.FindProperty("pickupDefault.volume").floatValue;
                bool hurtOk = hurtClips != null && hurtClips.arraySize > 0 && hurtClips.GetArrayElementAtIndex(0).objectReferenceValue == playerHit;
                bool pickOk = pickClips != null && pickClips.arraySize > 0 && pickClips.GetArrayElementAtIndex(0).objectReferenceValue == softPickup && pickVol <= 0.45f;
                Assert(hurtOk, "2.3 GameplayAudioManager.playerHurt wired to playerHit.ogg");
                Assert(pickOk, "2.4 GameplayAudioManager.pickupDefault wired to SFX_PickupSoft.wav at soft volume", $"vol={pickVol:F2}");
            }

            var pui = playerPrefab.GetComponentInChildren<PlayerUI>(true);
            Assert(pui != null, "2.5 PlayerUI present on Player.prefab");
            if (pui != null)
            {
                var uiso = new SerializedObject(pui);
                Image mainFill = uiso.FindProperty("healthFillImage").objectReferenceValue as Image;
                Image delayedFill = uiso.FindProperty("delayedHealthFillImage").objectReferenceValue as Image;
                bool behind = mainFill != null && delayedFill != null &&
                              delayedFill.transform.parent == mainFill.transform.parent &&
                              delayedFill.transform.GetSiblingIndex() < mainFill.transform.GetSiblingIndex() &&
                              delayedFill.color == Color.white;
                Assert(behind, "2.6 PlayerUI has pure-white DelayedHealthFill directly behind healthFillImage");
            }

            Assert(CountMissingScriptsRecursive(playerPrefab) == 0, "2.7 Zero missing scripts on Player.prefab");
        }

        // 3. Bare-hand rule validation (ItemGameplayRules + PlayerStatProvider)
        var stoneItem = new ItemData { id = 999, itemCode = "stone", name = "Stone", type = "Material" };
        var woodAxe = new ItemData
        {
            id = 998, itemCode = "wood_axe", name = "Wood Axe", type = "Tool",
            toolStat = new ToolStatData { toolType = "Axe", toolTier = 1, toolPower = 10, durability = 60 }
        };
        var woodPick = new ItemData
        {
            id = 997, itemCode = "wood_pickaxe", name = "Wood Pickaxe", type = "Tool",
            toolStat = new ToolStatData { toolType = "Pickaxe", toolTier = 1, toolPower = 10, durability = 60 }
        };

        var bareWood = ItemGameplayRules.EvaluateGather(null, "wood", out _, out _, out _, out _);
        var bareStone = ItemGameplayRules.EvaluateGather(null, "stone", out _, out _, out _, out _);
        var stoneWood = ItemGameplayRules.EvaluateGather(stoneItem, "wood", out _, out _, out _, out _);
        var stoneBoulder = ItemGameplayRules.EvaluateGather(stoneItem, "stone", out _, out _, out _, out _);
        var axeWood = ItemGameplayRules.EvaluateGather(woodAxe, "wood", out _, out _, out _, out _);
        var pickStone = ItemGameplayRules.EvaluateGather(woodPick, "stone", out _, out _, out _, out _);

        Assert(bareWood == GatherValidationStatus.WrongToolType && ItemGameplayRules.GetBaseGatherDamage(null, "wood") == 0f,
            "3.1 Bare hand strictly blocked from chopping trees", $"status={bareWood}");
        Assert(bareStone == GatherValidationStatus.WrongToolType && ItemGameplayRules.GetBaseGatherDamage(null, "stone") == 0f,
            "3.2 Bare hand strictly blocked from mining rocks", $"status={bareStone}");
        Assert(stoneWood == GatherValidationStatus.Allowed && ItemGameplayRules.GetBaseGatherDamage(stoneItem, "wood") == 1f,
            "3.3 Picked-up Stone still allows chopping basic Tier 1 wood (avoids early-game softlock)");
        Assert(stoneBoulder == GatherValidationStatus.WrongToolType,
            "3.4 Stone cannot mine boulders/ores (requires Pickaxe)");
        Assert(axeWood == GatherValidationStatus.Allowed && pickStone == GatherValidationStatus.Allowed,
            "3.5 Proper Axe and Pickaxe gather normally");

        // 4. Runtime simulation: White damage trail, Player hurt audio, Enemy white hit flash, Bare-hand combat block
        RunCombatJuiceRuntimeChecks(Assert, playerHit);

        sb.AppendLine($"================ RESULT: {(failures.Count == 0 ? "ALL PASSED (0 failures)" : failures.Count + " FAILED")} ================");
        Debug.Log(sb.ToString());
        if (failures.Count > 0)
            throw new Exception("NightfallCombatJuiceSetup validation failed:\n" + string.Join("\n", failures));
    }

    private static void RunCombatJuiceRuntimeChecks(Action<bool, string, string> Assert, AudioClip playerHit)
    {
        var root = new GameObject("CombatJuiceTestRoot");
        try
        {
            // A) Player hurt audio + white damage trail on PlayerUI
            var playerGo = new GameObject("TestPlayer", typeof(CharacterController), typeof(PlayerController), typeof(PlayerStats), typeof(GameplayAudioManager));
            playerGo.transform.SetParent(root.transform);
            var stats = playerGo.GetComponent<PlayerStats>();
            var audio = playerGo.GetComponent<GameplayAudioManager>();
            var aso = new SerializedObject(audio);
            aso.FindProperty("playerStats").objectReferenceValue = stats;
            SetSoundGroup(aso.FindProperty("playerHurt"), playerHit, 0.85f, 0.92f, 1.06f);
            aso.ApplyModifiedPropertiesWithoutUndo();

            InvokeNonPublic(stats, "Awake");
            InvokeNonPublic(audio, "Awake");
            InvokeNonPublic(audio, "OnEnable");

            // Setup isolated PlayerUI with main fill + delayed white fill
            var uiGo = new GameObject("TestPlayerUI", typeof(RectTransform), typeof(PlayerUI));
            uiGo.transform.SetParent(root.transform);
            var fillGo = new GameObject("HealthFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(uiGo.transform);
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.type = Image.Type.Filled;
            fillImg.fillAmount = 1f;

            var pui = uiGo.GetComponent<PlayerUI>();
            var uiso = new SerializedObject(pui);
            uiso.FindProperty("playerStats").objectReferenceValue = stats;
            uiso.FindProperty("healthFillImage").objectReferenceValue = fillImg;
            uiso.ApplyModifiedPropertiesWithoutUndo();
            InvokeNonPublic(pui, "Start");

            Image delayedImg = uiGo.transform.Find("DelayedHealthFill")?.GetComponent<Image>();
            Assert(delayedImg != null && delayedImg.color == Color.white, "4.1 PlayerUI auto-created pure-white DelayedHealthFill behind HealthFill", "");

            stats.TakeDamage(25f, ignoreDefense: true);
            Assert(audio.PlayerHurtPlayCount == 1, "4.2 PlayerStats.TakeDamage triggers GameplayAudioManager hurt SFX", $"plays={audio.PlayerHurtPlayCount}");
            Assert(Mathf.Approximately(fillImg.fillAmount, 0.75f) && delayedImg != null && Mathf.Approximately(delayedImg.fillAmount, 1.0f),
                "4.3 Player health bar drops immediately to 0.75 while white trail stays at 1.00",
                $"main={fillImg.fillAmount:F2}, white={delayedImg?.fillAmount:F2}");

            // B) EnemyStats -> EnemyHitFlash + EnemyHealthBarUI instant drop + white trail
            var enemyGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            enemyGo.name = "TestEnemy";
            enemyGo.transform.SetParent(root.transform);
            var enemyStats = enemyGo.AddComponent<EnemyStats>();
            InvokeNonPublic(enemyStats, "Awake");

            var barGo = new GameObject("TestEnemyBar", typeof(RectTransform), typeof(Canvas), typeof(EnemyHealthBarUI));
            barGo.transform.SetParent(enemyGo.transform);
            var eFillGo = new GameObject("HealthFill", typeof(RectTransform), typeof(Image));
            eFillGo.transform.SetParent(barGo.transform);
            var eFillImg = eFillGo.GetComponent<Image>();
            eFillImg.type = Image.Type.Filled;
            eFillImg.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f);
            eFillImg.fillAmount = 1f;

            var eBar = barGo.GetComponent<EnemyHealthBarUI>();
            var eso = new SerializedObject(eBar);
            eso.FindProperty("enemyStats").objectReferenceValue = enemyStats;
            eso.FindProperty("healthFillImage").objectReferenceValue = eFillImg;
            eso.FindProperty("smoothFill").boolValue = false;
            eso.FindProperty("billboardToCamera").boolValue = false;
            eso.ApplyModifiedPropertiesWithoutUndo();
            InvokeNonPublic(eBar, "Awake");
            InvokeNonPublic(eBar, "OnEnable");

            Image eDelayed = barGo.transform.Find("DelayedFill")?.GetComponent<Image>();
            float maxHp = enemyStats.MaxHealth;
            enemyStats.TakeDamage(maxHp * 0.30f);

            var hitFlash = enemyGo.GetComponent<EnemyHitFlash>();
            Assert(hitFlash != null, "4.4 EnemyStats.TakeDamage attaches and triggers EnemyHitFlash automatically", "");
            Assert(Mathf.Approximately(eFillImg.fillAmount, 0.70f) && eDelayed != null && Mathf.Approximately(eDelayed.fillAmount, 1.0f) && eDelayed.color == Color.white,
                "4.5 Enemy health bar snaps immediately to 0.70 while white trail stays at 1.00",
                $"main={eFillImg.fillAmount:F2}, white={eDelayed?.fillAmount:F2}");

            // C) PlayerController bare-hand check
            var ctrl = playerGo.GetComponent<PlayerController>();
            var isBareMethod = typeof(PlayerController).GetMethod("IsBareHanded", BindingFlags.Instance | BindingFlags.NonPublic);
            bool bareNow = isBareMethod != null && (bool)isBareMethod.Invoke(ctrl, null);
            Assert(bareNow, "4.6 PlayerController.IsBareHanded() returns true when no weapon/tool is held (blocks combat & gathering)", "");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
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
