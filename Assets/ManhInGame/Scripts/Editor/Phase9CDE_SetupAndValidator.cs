#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Nightfall.Crafting;
using Nightfall.Multiplayer;
using Nightfall.Stats;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class Phase9CDE_SetupAndValidator
{
    private delegate void AssertFn(bool condition, string name, string detail = "");

    private const string SplashScenePath = "Assets/Hoanng/SPLASH/SPLASH.unity";
    private const string HomeScenePath = "Assets/Hoanng/Home/Home.unity";
    private const string GameplayScenePath = "Assets/SceneGamePlay/GamePlay.unity";

    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string InventoryPrefabPath = "Assets/ManhInGame/Prefabs/InventoryPanel.prefab";
    private const string FurnacePanelPrefabPath = "Assets/ManhInGame/Prefabs/FurnacePanel.prefab";
    private const string MultiplayerRoomPrefabPath = "Assets/ManhInGame/Prefabs/MultiplayerRoomPanel.prefab";
    private const string Map5PrefabPath = "Assets/HoangHuy/Scene/Map5/Map 5.prefab";
    private const string WorldSystemsPath = "Assets/ManhInGame/Prefabs/WorldSystems.prefab";
    private const string ItemCatalogPath = "Assets/ManhInGame/ScriptableObjects/Items/ItemCatalog.asset";

    private const string EyeScleraMatPath = "Assets/Asset3D/Material/ChestWhite.mat";
    private const string EyePupilMatPath = "Assets/Asset3D/Material/Hair.mat";

    private const string MushroomMeshPath = "Assets/Asset3D/Mesh/Cylinder_11.asset";
    private const string MushroomPrefabFolder = "Assets/HoangHuy/Prefab/Mushrooms";
    private const string SpawnProfileFolder = "Assets/HoangHuy/Scrip/Script obj/SpawnProfiles";
    private const string MushroomProfilePath = SpawnProfileFolder + "/MushroomTierSpawnProfile.asset";

    private const string AudioRoot = "Assets/Asset3D/AudioClip/";

    private struct MushroomSpec
    {
        public string rarity;
        public string prefabName;
        public string itemCode;
        public string displayName;
        public string description;
        public int expectedId;
        public int healHP;
        public int restoreStamina;
        public int restoreHunger;
        public string materialPath;
        public int tier;
        public float spawnWeight;
        public float minSameDist;
        public int minGuaranteed;
        public int maxCap;
        public float minScale;
        public float maxScale;
        public float visualScale;
    }

    private static readonly MushroomSpec[] MushroomSpecs =
    {
        new MushroomSpec
        {
            rarity = "Common",
            prefabName = "Mushroom_Common_Ligon.prefab",
            itemCode = "ligon_mushroom",
            displayName = "Ligon Mushroom",
            description = "[Common] Wild orange forest mushroom. Restores a small amount of HP, Stamina, and Hunger.",
            expectedId = 26,
            healHP = 10,
            restoreStamina = 5,
            restoreHunger = 12,
            materialPath = "Assets/Asset3D/Material/ShroomOrange.mat",
            tier = 1,
            spawnWeight = 52f,
            minSameDist = 5f,
            minGuaranteed = 10,
            maxCap = 0,
            minScale = 0.85f,
            maxScale = 1.15f,
            visualScale = 0.36f
        },
        new MushroomSpec
        {
            rarity = "Uncommon",
            prefabName = "Mushroom_Uncommon_Sugon.prefab",
            itemCode = "sugon_mushroom",
            displayName = "Sugon Mushroom",
            description = "[Uncommon] Vibrant pink woodland mushroom. Restores moderate HP, Stamina, and Hunger.",
            expectedId = 27,
            healHP = 18,
            restoreStamina = 10,
            restoreHunger = 18,
            materialPath = "Assets/Asset3D/Material/ShroomPink.mat",
            tier = 2,
            spawnWeight = 28f,
            minSameDist = 9f,
            minGuaranteed = 6,
            maxCap = 0,
            minScale = 0.90f,
            maxScale = 1.20f,
            visualScale = 0.39f
        },
        new MushroomSpec
        {
            rarity = "Rare",
            prefabName = "Mushroom_Rare_Gulpon.prefab",
            itemCode = "gulpon_mushroom",
            displayName = "Gulpon Mushroom",
            description = "[Rare] Crimson-capped forest mushroom. Restores substantial HP, Stamina, and Hunger.",
            expectedId = 28,
            healHP = 28,
            restoreStamina = 18,
            restoreHunger = 25,
            materialPath = "Assets/Asset3D/Material/ShroomRed.mat",
            tier = 3,
            spawnWeight = 14f,
            minSameDist = 16f,
            minGuaranteed = 4,
            maxCap = 0,
            minScale = 0.95f,
            maxScale = 1.25f,
            visualScale = 0.42f
        },
        new MushroomSpec
        {
            rarity = "Epic",
            prefabName = "Mushroom_Epic_Slurp.prefab",
            itemCode = "slurp_mushroom",
            displayName = "Slurp Mushroom",
            description = "[Epic] Bioluminescent mystical mushroom. Richly restores HP, Stamina, and Hunger.",
            expectedId = 29,
            healHP = 45,
            restoreStamina = 30,
            restoreHunger = 38,
            materialPath = "Assets/Asset3D/Material/ShroomSus.mat",
            tier = 4,
            spawnWeight = 6f,
            minSameDist = 28f,
            minGuaranteed = 2,
            maxCap = 12,
            minScale = 1.05f,
            maxScale = 1.35f,
            visualScale = 0.46f
        }
    };

    // =========================================================================
    // MENU ENTRYPOINTS
    // =========================================================================

    [MenuItem("Tools/Nightfall/Phase 9C-9D-9E/Apply All & Validate")]
    public static void ApplyAndValidateAll()
    {
        ApplyAll();
        ValidateAll();
    }

    [MenuItem("Tools/Nightfall/Phase 9C-9D-9E/Apply All Setup")]
    public static void ApplyAll()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ PHASE 9C + 9A-MUSHROOMS + 9D + 9E APPLY ================");

        ApplyPlayerRigAndAudioSetup(sb);
        ApplyStandaloneFurnaceUI(sb);
        ApplyFourMushroomsAndMap5Spawner(sb);
        ApplyMultiplayerRoomUIAndHomeWiring(sb);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        sb.AppendLine("================ APPLY COMPLETE ================");
        Debug.Log(sb.ToString());
    }

    [MenuItem("Tools/Nightfall/Phase 9C-9D-9E/Run Full Validation")]
    public static void ValidateAll()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ PHASE 9C + 9A-MUSHROOMS + 9D + 9E VALIDATION ================");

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

        ValidatePhase9CRigAndModel(Assert);
        ValidatePhase9CFurnaceDragDrop(Assert);
        ValidateFourMushroomsAndMap5(Assert);
        ValidatePhase9DAudio(Assert);
        ValidatePhase9EMultiplayer(Assert);
        ValidateZeroMissingScripts(Assert);

        sb.AppendLine($"================ SUMMARY: {(failures.Count == 0 ? "ALL PASSED (0 failures)" : failures.Count + " FAILED")} ================");
        Debug.Log(sb.ToString());
        if (failures.Count > 0)
            throw new Exception($"Phase 9C/9D/9E validation failed with {failures.Count} error(s):\n" + string.Join("\n", failures));
    }

    // =========================================================================
    // 1. PHASE 9C.1 (RIG/MODEL/EYES/ARMOR/WEAPONS) + PHASE 9D (AUDIO) ON PLAYER.PREFAB
    // =========================================================================
    private static void ApplyPlayerRigAndAudioSetup(StringBuilder sb)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        if (root == null)
        {
            sb.AppendLine($"[ERROR] Could not load {PlayerPrefabPath}");
            return;
        }

        try
        {
            // A. Attach & align stylized Eyes on world Player.prefab (Layer 6 PlayerBody -> invisible to own FPS camera, visible in 3P/Preview/MP)
            var eyes = root.GetComponent<PlayerEyesVisual>();
            if (eyes == null) eyes = root.AddComponent<PlayerEyesVisual>();
            var eyesSo = new SerializedObject(eyes);
            eyesSo.FindProperty("scleraMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(EyeScleraMatPath);
            eyesSo.FindProperty("pupilMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(EyePupilMatPath);
            eyesSo.FindProperty("matchBodyLayer").boolValue = true;
            eyesSo.ApplyModifiedPropertiesWithoutUndo();
            eyes.EnsureEyes();
            sb.AppendLine($"[OK] PlayerEyesVisual attached on Player.prefab (HasEyes={eyes.HasEyesAttached})");

            // B. Align Armor SkinnedMeshRenderers on PlayerBody layer (6) with updateWhenOffscreen=true & clean zero local transforms
            int playerBodyLayer = LayerMask.NameToLayer("PlayerBody");
            if (playerBodyLayer < 0) playerBodyLayer = 6;
            string[] armorNames = { "Helmet", "Torso", "Pants", "Shoes" };
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (Array.IndexOf(armorNames, smr.name) >= 0)
                {
                    smr.gameObject.layer = playerBodyLayer;
                    smr.updateWhenOffscreen = true;
                    smr.transform.localPosition = Vector3.zero;
                    smr.transform.localRotation = Quaternion.identity;
                }
            }
            sb.AppendLine("[OK] Aligned Helmet/Torso/Pants/Shoes on PlayerBody layer with updateWhenOffscreen=true");

            // C. HeldItemController forward weapon/tool orientations (camera + world hand)
            var heldCtrl = root.GetComponent<HeldItemController>();
            if (heldCtrl != null)
            {
                var hso = new SerializedObject(heldCtrl);
                hso.FindProperty("axeEuler").vector3Value = new Vector3(348f, 316f, 330f);
                hso.FindProperty("pickaxeEuler").vector3Value = new Vector3(346.9f, 312.8f, 331.5f);
                hso.FindProperty("swordEuler").vector3Value = new Vector3(352f, 324f, 336f);
                hso.FindProperty("worldDefaultEuler").vector3Value = new Vector3(12f, 0f, 0f);
                hso.FindProperty("worldDefaultOffset").vector3Value = new Vector3(0f, -0.04f, 0.08f);
                hso.FindProperty("worldAxeEuler").vector3Value = new Vector3(18f, 0f, 0f);
                hso.FindProperty("worldPickaxeEuler").vector3Value = new Vector3(20f, 0f, 0f);
                hso.FindProperty("worldSwordEuler").vector3Value = new Vector3(14f, 0f, 0f);
                hso.ApplyModifiedPropertiesWithoutUndo();
                sb.AppendLine("[OK] Updated HeldItemController forward weapon/tool camera & world hand axes");
            }

            // D. HeldItemSwing expanded forward swing arc
            var swing = root.GetComponentInChildren<HeldItemSwing>(true);
            if (swing != null)
            {
                var sso = new SerializedObject(swing);
                sso.FindProperty("attackArc").floatValue = 1.42f;
                sso.FindProperty("followThroughStrength").floatValue = 1.15f;
                sso.FindProperty("attack1WindUpPos").vector3Value = new Vector3(0.22f, 0.28f, -0.06f);
                sso.FindProperty("attack1WindUpEuler").vector3Value = new Vector3(-42f, 28f, -36f);
                sso.FindProperty("attack1ImpactPos").vector3Value = new Vector3(-0.44f, -0.18f, 0.24f);
                sso.FindProperty("attack1ImpactEuler").vector3Value = new Vector3(58f, -72f, 52f);
                sso.FindProperty("attack1FollowPos").vector3Value = new Vector3(-0.52f, -0.24f, 0.18f);
                sso.FindProperty("attack1FollowEuler").vector3Value = new Vector3(68f, -82f, 60f);
                sso.FindProperty("attack2WindUpPos").vector3Value = new Vector3(-0.48f, 0.26f, -0.04f);
                sso.FindProperty("attack2WindUpEuler").vector3Value = new Vector3(-38f, -54f, 46f);
                sso.FindProperty("attack2ImpactPos").vector3Value = new Vector3(0.24f, -0.18f, 0.24f);
                sso.FindProperty("attack2ImpactEuler").vector3Value = new Vector3(56f, 64f, -48f);
                sso.FindProperty("attack2FollowPos").vector3Value = new Vector3(0.32f, -0.24f, 0.18f);
                sso.FindProperty("attack2FollowEuler").vector3Value = new Vector3(66f, 74f, -56f);
                sso.ApplyModifiedPropertiesWithoutUndo();
                sb.AppendLine("[OK] Updated HeldItemSwing forward-driven expanded swing arc (attackArc=1.42)");
            }

            // E. PlayerRigAttack expanded forward third-person arm slash
            var rigAttack = root.GetComponent<PlayerRigAttack>();
            if (rigAttack != null)
            {
                var rso = new SerializedObject(rigAttack);
                rso.FindProperty("shoulderRotationScale").floatValue = 0.95f;
                rso.FindProperty("handRotationScale").floatValue = 1.12f;
                rso.FindProperty("followThroughStrength").floatValue = 1.05f;
                rso.FindProperty("attack1WindUpShoulder").vector3Value = new Vector3(-72f, 24f, 18f);
                rso.FindProperty("attack1WindUpHand").vector3Value = new Vector3(-68f, -12f, 14f);
                rso.FindProperty("attack1ImpactShoulder").vector3Value = new Vector3(-16f, -38f, -20f);
                rso.FindProperty("attack1ImpactHand").vector3Value = new Vector3(-12f, -34f, -22f);
                rso.FindProperty("attack1FollowShoulder").vector3Value = new Vector3(-8f, -46f, -24f);
                rso.FindProperty("attack1FollowHand").vector3Value = new Vector3(-6f, -42f, -26f);
                rso.FindProperty("attack2WindUpShoulder").vector3Value = new Vector3(-68f, -30f, -18f);
                rso.FindProperty("attack2WindUpHand").vector3Value = new Vector3(-64f, 20f, -16f);
                rso.FindProperty("attack2ImpactShoulder").vector3Value = new Vector3(-16f, 30f, 20f);
                rso.FindProperty("attack2ImpactHand").vector3Value = new Vector3(-12f, 32f, 20f);
                rso.FindProperty("attack2FollowShoulder").vector3Value = new Vector3(-8f, 38f, 24f);
                rso.FindProperty("attack2FollowHand").vector3Value = new Vector3(-6f, 40f, 24f);
                rso.ApplyModifiedPropertiesWithoutUndo();
                sb.AppendLine("[OK] Updated PlayerRigAttack forward-driven expanded arm swing");
            }

            // F. ViewModelCamera: set nearClipPlane=0.05 (no weapon clipping) & disable duplicate AudioListener
            Transform vmCamTf = FindChildRecursive(root.transform, "ViewModelCamera");
            if (vmCamTf != null)
            {
                var vmCam = vmCamTf.GetComponent<Camera>();
                if (vmCam != null) vmCam.nearClipPlane = 0.05f;
                var dupListener = vmCamTf.GetComponent<AudioListener>();
                if (dupListener != null) dupListener.enabled = false;
                sb.AppendLine("[OK] Fixed ViewModelCamera (nearClipPlane=0.05, disabled duplicate AudioListener)");
            }

            // G. Clean up leftover null-mesh Weapon (1) renderer & dead empty FirstPersonViewModel/FirstPersonWeapon scripts
            Transform legacyWeapon = FindChildRecursive(root.transform, "Weapon (1)");
            if (legacyWeapon != null)
            {
                var mr = legacyWeapon.GetComponent<MeshRenderer>();
                var mf = legacyWeapon.GetComponent<MeshFilter>();
                if (mr != null && (mf == null || mf.sharedMesh == null))
                    mr.enabled = false;
            }
            var deadVm = root.GetComponentInChildren<FirstPersonViewModel>(true);
            if (deadVm != null) deadVm.enabled = false;
            var deadWep = root.GetComponentInChildren<FirstPersonWeapon>(true);
            if (deadWep != null) deadWep.enabled = false;

            // H. Phase 9D Audio: attach & configure GameplayAudioManager + fix Eating.ogg + separate DayNightAudio AudioSources
            var audioMgr = root.GetComponent<GameplayAudioManager>();
            if (audioMgr == null) audioMgr = root.AddComponent<GameplayAudioManager>();
            WireGameplayAudioManager(root, audioMgr, sb);

            // Fix Armature/Audio/Eat missing Eating.ogg clip
            Transform eatAudioTf = FindChildRecursive(root.transform, "Eat");
            if (eatAudioTf != null)
            {
                var eatSrc = eatAudioTf.GetComponent<AudioSource>();
                var eatClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "Eating.ogg");
                if (eatSrc != null && eatClip != null)
                {
                    eatSrc.clip = eatClip;
                    eatSrc.playOnAwake = false;
                    sb.AppendLine("[OK] Assigned Eating.ogg to Player/Armature/Audio/Eat");
                }
            }

            // Fix DayNightAudio sharing the exact same AudioSource for musicSource & newDaySource
            var dayNightAudio = root.GetComponentInChildren<DucThanh.DayNightAudio>(true);
            Transform musicTf = FindChildRecursive(root.transform, "Music");
            if (dayNightAudio != null && musicTf != null)
            {
                var sources = musicTf.GetComponents<AudioSource>();
                if (sources.Length >= 2)
                {
                    var dso = new SerializedObject(dayNightAudio);
                    var mProp = dso.FindProperty("musicSource");
                    var nProp = dso.FindProperty("newDaySource");
                    if (mProp != null && nProp != null && mProp.objectReferenceValue == nProp.objectReferenceValue)
                    {
                        mProp.objectReferenceValue = sources[0];
                        nProp.objectReferenceValue = sources[1];
                        sources[0].playOnAwake = false;
                        sources[1].playOnAwake = false;
                        dso.ApplyModifiedPropertiesWithoutUndo();
                        sb.AppendLine("[OK] Separated DayNightAudio musicSource and newDaySource onto distinct AudioSources");
                    }
                }
            }

            // I. Phase 9E: attach NetworkPlayerAuthorityBridge (defaults to isLocalAuthority=true, zero single-player impact)
            var authBridge = root.GetComponent<NetworkPlayerAuthorityBridge>();
            if (authBridge == null) authBridge = root.AddComponent<NetworkPlayerAuthorityBridge>();

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            sb.AppendLine("[OK] Saved updated Player.prefab");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void WireGameplayAudioManager(GameObject playerRoot, GameplayAudioManager audioMgr, StringBuilder sb)
    {
        var pickupDefault = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "Pickup_normal.ogg");
        var pickupConsumable = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "pickup_orange.ogg");
        var pickupEquipment = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "PickupItem.ogg");
        var mediumStep = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "MediumStep.ogg");
        var dirt0 = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "Dirt0.ogg");
        var dirt1 = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioRoot + "Dirt1.ogg");

        // Pre-create dedicated AudioSource children on Player.prefab so zero AudioSources are ever allocated at runtime!
        AudioSource pickupSrc = EnsureChildAudioSource(playerRoot.transform, "PickupSFX");
        AudioSource landingSrc = EnsureChildAudioSource(playerRoot.transform, "LandingSFX");

        var so = new SerializedObject(audioMgr);
        so.FindProperty("pickupSource").objectReferenceValue = pickupSrc;
        so.FindProperty("movementSource").objectReferenceValue = landingSrc;
        so.FindProperty("playerController").objectReferenceValue = playerRoot.GetComponent<DucThanh.PlayerController>();

        SetSoundGroupClips(so.FindProperty("pickupDefault"), new[] { pickupDefault }, 0.80f, 0.94f, 1.06f);
        SetSoundGroupClips(so.FindProperty("pickupConsumable"), new[] { pickupConsumable }, 0.85f, 0.96f, 1.08f);
        SetSoundGroupClips(so.FindProperty("pickupEquipment"), new[] { pickupEquipment }, 0.88f, 0.92f, 1.04f);
        SetSoundGroupClips(so.FindProperty("landingSoft"), new[] { mediumStep, dirt0 }, 0.65f, 0.92f, 1.06f);
        SetSoundGroupClips(so.FindProperty("landingHeavy"), new[] { dirt1, mediumStep }, 0.95f, 0.84f, 0.96f);
        so.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("[OK] Wired GameplayAudioManager on Player.prefab (Pickup + Landing clips & pre-allocated AudioSources)");
    }

    private static AudioSource EnsureChildAudioSource(Transform parent, string childName)
    {
        Transform child = parent.Find(childName);
        GameObject go;
        if (child != null) go = child.gameObject;
        else
        {
            go = new GameObject(childName);
            go.transform.SetParent(parent, false);
        }
        var src = go.GetComponent<AudioSource>();
        if (src == null) src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = false;
        src.spatialBlend = 0f;
        return src;
    }

    private static void SetSoundGroupClips(SerializedProperty groupProp, AudioClip[] clips, float vol, float minP, float maxP)
    {
        if (groupProp == null) return;
        var clipsProp = groupProp.FindPropertyRelative("clips");
        var valid = new List<AudioClip>();
        if (clips != null)
            foreach (var c in clips) if (c != null) valid.Add(c);
        clipsProp.arraySize = valid.Count;
        for (int i = 0; i < valid.Count; i++)
            clipsProp.GetArrayElementAtIndex(i).objectReferenceValue = valid[i];
        groupProp.FindPropertyRelative("volume").floatValue = vol;
        groupProp.FindPropertyRelative("minPitch").floatValue = minP;
        groupProp.FindPropertyRelative("maxPitch").floatValue = maxP;
    }

    // =========================================================================
    // 2. PHASE 9C.2 — STANDALONE FURNACE UI IN SPLASH.UNITY + PREFAB
    // =========================================================================
    private static void ApplyStandaloneFurnaceUI(StringBuilder sb)
    {
        Scene splash = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        var uiMgr = UnityEngine.Object.FindFirstObjectByType<UIManager>(FindObjectsInactive.Include);
        if (uiMgr == null)
        {
            sb.AppendLine("[ERROR] UIManager not found in SPLASH.unity");
            return;
        }

        Transform furnaceTf = uiMgr.transform.Find("FurnacePanel");
        if (furnaceTf == null)
        {
            sb.AppendLine("[ERROR] FurnacePanel not found under UIManager in SPLASH.unity");
            return;
        }

        var furnaceUi = furnaceTf.GetComponent<FurnacePanelUI>();
        if (furnaceUi == null) furnaceUi = furnaceTf.gameObject.AddComponent<FurnacePanelUI>();

        FurnaceUIBuilder.ApplyRedesignedLayout(furnaceTf.gameObject, furnaceUi);
        furnaceTf.gameObject.SetActive(false);

        // Save standalone FurnacePanel prefab asset for reuse/testing
        PrefabUtility.SaveAsPrefabAsset(furnaceTf.gameObject, FurnacePanelPrefabPath);

        // Register FurnacePanel on InventoryWorldDropHandler so drops inside FurnacePanel never throw items into world
        var dropHandler = uiMgr.GetComponentInChildren<InventoryWorldDropHandler>(true);
        if (dropHandler != null)
        {
            var dso = new SerializedObject(dropHandler);
            AddUniqueRectToArray(dso.FindProperty("additionalDropBoundaries"), (RectTransform)furnaceTf);
            AddUniqueRectToArray(dso.FindProperty("protectedAreas"), (RectTransform)furnaceTf);
            dso.ApplyModifiedPropertiesWithoutUndo();
        }

        // Also ensure NightfallMultiplayerManager exists persistently in SPLASH.unity (inactive/offline by default)
        var mpMgr = UnityEngine.Object.FindFirstObjectByType<NightfallMultiplayerManager>(FindObjectsInactive.Include);
        if (mpMgr == null)
        {
            var mpGo = new GameObject("NightfallMultiplayerManager");
            mpMgr = mpGo.AddComponent<NightfallMultiplayerManager>();
        }
        var mpSo = new SerializedObject(mpMgr);
        mpSo.FindProperty("playerPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        mpSo.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(splash);
        EditorSceneManager.SaveScene(splash);
        sb.AppendLine("[OK] Upgraded SPLASH/UIManager/FurnacePanel to Phase 9C standalone layout (Furnace + 32 Inv + 7 Hotbar + shared DragGhost) & saved FurnacePanel.prefab");
    }

    private static void AddUniqueRectToArray(SerializedProperty arrayProp, RectTransform target)
    {
        if (arrayProp == null || target == null) return;
        for (int i = 0; i < arrayProp.arraySize; i++)
            if (arrayProp.GetArrayElementAtIndex(i).objectReferenceValue == target)
                return;
        int idx = arrayProp.arraySize;
        arrayProp.InsertArrayElementAtIndex(idx);
        arrayProp.GetArrayElementAtIndex(idx).objectReferenceValue = target;
    }

    // =========================================================================
    // 3. PHASE 9A SUPPLEMENT — FOUR MUSHROOM TYPES + GROUND SPAWNING ON MAP 5
    // =========================================================================
    private static void ApplyFourMushroomsAndMap5Spawner(StringBuilder sb)
    {
        EnsureFolderExists(MushroomPrefabFolder);
        EnsureFolderExists(SpawnProfileFolder);

        var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
        if (catalog == null)
        {
            sb.AppendLine("[ERROR] Missing ItemCatalog.asset");
            return;
        }
        catalog.Initialize();

        Mesh shroomMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MushroomMeshPath);
        if (shroomMesh == null)
        {
            sb.AppendLine("[ERROR] Missing mushroom mesh at " + MushroomMeshPath);
            return;
        }

        var entries = new WeightedResourceEntry[MushroomSpecs.Length];

        for (int i = 0; i < MushroomSpecs.Length; i++)
        {
            var spec = MushroomSpecs[i];
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(spec.materialPath);

            // A. Update ItemDefinitionSO metadata & consumable stats (preserving ItemId, ItemCode, Icon, WorldPrefab, HeldVisualPrefab)
            var def = catalog.GetByCode(spec.itemCode);
            if (def != null)
            {
                var dso = new SerializedObject(def);
                var descProp = dso.FindProperty("description");
                if (descProp != null) descProp.stringValue = spec.description;
                var csProp = dso.FindProperty("consumableStat");
                if (csProp != null)
                {
                    csProp.FindPropertyRelative("itemId").intValue = def.ItemId;
                    csProp.FindPropertyRelative("healHP").intValue = spec.healHP;
                    csProp.FindPropertyRelative("restoreStamina").intValue = spec.restoreStamina;
                    csProp.FindPropertyRelative("restoreHunger").intValue = spec.restoreHunger;
                }
                dso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(def);
            }

            // B. Build ground-aligned pickup prefab (bottom of mesh strictly at localY = 0 -> never floating or buried!)
            string prefabPath = MushroomPrefabFolder + "/" + spec.prefabName;
            GameObject go = new GameObject(Path.GetFileNameWithoutExtension(spec.prefabName));
            try
            {
                go.layer = 0;
                go.transform.position = Vector3.zero;
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;

                var visualGo = new GameObject("Visual");
                visualGo.layer = 0;
                visualGo.transform.SetParent(go.transform, false);
                visualGo.transform.localScale = Vector3.one * spec.visualScale;
                // Offset visual Y so mesh.bounds.min.y rests at exact localY = 0!
                float bottomOffsetY = -shroomMesh.bounds.min.y * spec.visualScale;
                visualGo.transform.localPosition = new Vector3(0f, bottomOffsetY, 0f);
                visualGo.transform.localRotation = Quaternion.identity;

                var mf = visualGo.AddComponent<MeshFilter>();
                mf.sharedMesh = shroomMesh;
                var mr = visualGo.AddComponent<MeshRenderer>();
                if (mat != null) mr.sharedMaterial = mat;

                var rb = go.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;

                var trigGo = new GameObject("PickupTrigger");
                trigGo.layer = 0;
                trigGo.transform.SetParent(go.transform, false);
                trigGo.transform.localPosition = new Vector3(0f, Mathf.Max(0.15f, shroomMesh.bounds.size.y * spec.visualScale * 0.5f), 0f);
                var sc = trigGo.AddComponent<SphereCollider>();
                sc.isTrigger = true;
                sc.radius = 0.75f;

                var cr = go.AddComponent<CollectableRock>();
                var cso = new SerializedObject(cr);
                cso.FindProperty("interactDistance").floatValue = 3.5f;
                cso.FindProperty("itemGivenName").stringValue = spec.displayName;
                cso.FindProperty("quantity").intValue = 1;
                cso.FindProperty("itemCode").stringValue = spec.itemCode;
                cso.FindProperty("autoPickupOnApproach").boolValue = false;
                cso.FindProperty("autoPickupRadius").floatValue = 0.75f;
                cso.FindProperty("allowInteractKeyPickup").boolValue = true;
                cso.ApplyModifiedPropertiesWithoutUndo();

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);

                entries[i] = new WeightedResourceEntry
                {
                    resourceName = $"{spec.rarity} - {spec.displayName}",
                    prefab = saved,
                    resourceTier = spec.tier,
                    spawnWeight = spec.spawnWeight,
                    minSameTypeDistance = spec.minSameDist,
                    minGuaranteedCount = spec.minGuaranteed,
                    maxCountCap = spec.maxCap,
                    minScale = spec.minScale,
                    maxScale = spec.maxScale
                };
                sb.AppendLine($"[OK] Created ground-aligned pickup prefab {prefabPath} (tier={spec.tier}, weight={spec.spawnWeight}, bottomOffsetY={bottomOffsetY:F3})");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // C. Create/update MushroomTierSpawnProfile.asset (Inspector-editable weighted random profile!)
        var profile = AssetDatabase.LoadAssetAtPath<ResourceTierSpawnProfileSO>(MushroomProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<ResourceTierSpawnProfileSO>();
            AssetDatabase.CreateAsset(profile, MushroomProfilePath);
        }
        profile.entries = entries;
        EditorUtility.SetDirty(profile);
        sb.AppendLine($"[OK] Saved {MushroomProfilePath} (Weights: Common=52, Uncommon=28, Rare=14, Epic=6)");

        // D. Add/Update MushroomSpawner on Map 5.prefab (WITHOUT touching ChestManager or any existing Tree/Ore/Rock spawners!)
        GameObject map5 = PrefabUtility.LoadPrefabContents(Map5PrefabPath);
        if (map5 != null)
        {
            try
            {
                Terrain terrain = map5.GetComponentInChildren<Terrain>(true);
                Transform spawnerTf = map5.transform.Find("MushroomSpawner");
                GameObject spawnerGo;
                if (spawnerTf != null)
                {
                    spawnerGo = spawnerTf.gameObject;
                }
                else
                {
                    spawnerGo = new GameObject("MushroomSpawner");
                    spawnerGo.transform.SetParent(map5.transform, false);
                    spawnerGo.transform.localPosition = Vector3.zero;
                }

                var ts = spawnerGo.GetComponent<TreeSpawner>();
                if (ts == null) ts = spawnerGo.AddComponent<TreeSpawner>();

                var tso = new SerializedObject(ts);
                tso.FindProperty("terrain").objectReferenceValue = terrain;
                tso.FindProperty("tierSpawnProfile").objectReferenceValue = profile;
                tso.FindProperty("applyGuaranteedCounts").boolValue = true;
                tso.FindProperty("numberOfTrees").intValue = 140;
                tso.FindProperty("minTreeCount").intValue = 0;
                tso.FindProperty("maxTreeCount").intValue = 0;
                tso.FindProperty("densityMultiplier").floatValue = 1f;
                tso.FindProperty("minTreeDistance").floatValue = 5.0f;
                tso.FindProperty("crossSpawnerClearance").floatValue = 1.5f;
                tso.FindProperty("useCrossSpawnerRegistry").boolValue = true;
                tso.FindProperty("spawnRadius").floatValue = 380f;
                tso.FindProperty("maxSlopeAngle").floatValue = 28f;
                tso.FindProperty("spawnOffsetY").floatValue = -0.01f; // Slightly seated into terrain so zero floating on slopes
                tso.FindProperty("alignSubtleSlopeTilt").boolValue = true;
                tso.FindProperty("allowClusterSpawn").boolValue = false;
                tso.FindProperty("groundLayers").intValue = 1 << 3;   // Layer 3 Ground
                tso.FindProperty("obstacleLayers").intValue = 1 << 8; // Layer 8 Village
                tso.FindProperty("obstacleCheckRadius").floatValue = 2.0f;
                tso.FindProperty("visibleSpawnRadius").floatValue = 75f;
                tso.FindProperty("visibleDespawnRadius").floatValue = 100f;
                tso.FindProperty("prewarmPerPrefab").intValue = 8;
                tso.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(map5, Map5PrefabPath);
                sb.AppendLine("[OK] Configured MushroomSpawner on Map 5.prefab (140 spots, weighted rarity, Chest & existing spawners UNTOUCHED)");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(map5);
            }
        }
    }

    // =========================================================================
    // 4. PHASE 9E — MULTIPLAYER ROOM UI PREFAB & HOME.UNITY BUTTON
    // =========================================================================
    internal static void ApplyMultiplayerRoomUIAndHomeWiring(StringBuilder sb)
    {
        // Build reusable MultiplayerRoomPanel.prefab
        GameObject panel = BuildMultiplayerRoomPanelGameObject(null);
        try
        {
            PrefabUtility.SaveAsPrefabAsset(panel, MultiplayerRoomPrefabPath);
            sb.AppendLine("[OK] Saved " + MultiplayerRoomPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(panel);
        }

        // Wire Multiplayer button & hidden MultiplayerRoomPanel cleanly into Home.unity
        Scene home = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        Canvas homeCanvas = UnityEngine.Object.FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
        if (homeCanvas != null)
        {
            Transform existingRoom = homeCanvas.transform.Find("MultiplayerRoomPanel");
            if (existingRoom != null)
                UnityEngine.Object.DestroyImmediate(existingRoom.gameObject);

            GameObject roomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MultiplayerRoomPrefabPath);
            GameObject roomInstance = (GameObject)PrefabUtility.InstantiatePrefab(roomPrefab, homeCanvas.transform);
            roomInstance.name = "MultiplayerRoomPanel";
            roomInstance.SetActive(false);

            // Add a clean "Multiplayer" button inside ButtonGroup if not already present
            Transform btnGroup = FindChildRecursive(homeCanvas.transform, "ButtonGroup");
            if (btnGroup != null)
            {
                Transform mpBtnTf = btnGroup.Find("MultiplayerButton");
                if (mpBtnTf == null)
                {
                    Transform playBtnTf = btnGroup.Find("PlayButton");
                    if (playBtnTf != null)
                    {
                        GameObject mpBtnGo = UnityEngine.Object.Instantiate(playBtnTf.gameObject, btnGroup);
                        mpBtnGo.name = "MultiplayerButton";
                        mpBtnGo.transform.SetSiblingIndex(playBtnTf.GetSiblingIndex() + 1);
                        var txt = mpBtnGo.GetComponentInChildren<TMP_Text>(true);
                        if (txt != null) txt.text = "MULTIPLAYER";
                        mpBtnTf = mpBtnGo.transform;
                    }
                }
                if (mpBtnTf != null)
                {
                    var btn = mpBtnTf.GetComponent<Button>();
                    if (btn != null)
                    {
                        while (btn.onClick.GetPersistentEventCount() > 0)
                            UnityEventTools.RemovePersistentListener(btn.onClick, 0);
                        UnityEventTools.AddBoolPersistentListener(btn.onClick, roomInstance.SetActive, true);
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(home);
            EditorSceneManager.SaveScene(home);
            sb.AppendLine("[OK] Wired MultiplayerButton + MultiplayerRoomPanel into Home.unity");
        }
    }

    private static GameObject BuildMultiplayerRoomPanelGameObject(Transform parent)
    {
        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        const float panelW = 720f;
        const float panelH = 590f;
        const float contentW = 664f;

        var panel = new GameObject("MultiplayerRoomPanel", typeof(RectTransform), typeof(Image), typeof(Canvas), typeof(GraphicRaycaster));
        panel.layer = 5;
        if (parent != null) panel.transform.SetParent(parent, false);

        var rt = (RectTransform)panel.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(panelW, panelH);
        rt.anchoredPosition = Vector2.zero;

        // Deep charcoal-obsidian card synchronized with Nightfall Home Menu dark theme.
        panel.GetComponent<Image>().color = new Color(0.07f, 0.08f, 0.12f, 0.98f);
        var outline = panel.AddComponent<Outline>();
        outline.effectColor = new Color(0.79f, 0.58f, 0.26f, 0.85f);
        outline.effectDistance = new Vector2(2f, -2f);

        var cv = panel.GetComponent<Canvas>();
        cv.overrideSorting = true;
        cv.sortingOrder = 150;

        panel.AddComponent<ResponsivePanelScaler>();
        var roomUi = panel.AddComponent<MultiplayerRoomUI>();

        // 1. Header Bar (y = [+239, +295])
        var header = MakeRect("Header", panel.transform, new Vector2(panelW, 56f), new Vector2(0f, 267f));
        header.AddComponent<Image>().color = new Color(0.09f, 0.11f, 0.15f, 1f);
        var headerAccent = MakeRect("HeaderAccent", header.transform, new Vector2(panelW, 2f), new Vector2(0f, -27f));
        var accentImg = headerAccent.AddComponent<Image>();
        accentImg.color = new Color(0.79f, 0.58f, 0.26f, 0.90f);
        accentImg.raycastTarget = false;

        var title = MakeText("Title", header.transform, "MULTIPLAYER LOBBY", new Vector2(-120f, 8f), new Vector2(424f, 28f), 21, font, TextAlignmentOptions.Left);
        title.fontStyle = FontStyles.Bold;
        title.color = new Color(0.96f, 0.94f, 0.90f, 1f);

        var subtitle = MakeText("Subtitle", header.transform, "PHOTON FUSION CO-OP SESSION", new Vector2(-120f, -13f), new Vector2(424f, 18f), 11, font, TextAlignmentOptions.Left);
        subtitle.fontStyle = FontStyles.Bold;
        subtitle.color = new Color(0.79f, 0.61f, 0.31f, 0.95f);

        var closeBtn = MakeButton("CloseButton", header.transform, "X", new Vector2(328f, 0f), new Vector2(36f, 34f), new Color(0.56f, 0.17f, 0.16f, 1f), font);
        var closeOutline = closeBtn.gameObject.AddComponent<Outline>();
        closeOutline.effectColor = new Color(0.84f, 0.32f, 0.30f, 0.75f);
        closeOutline.effectDistance = new Vector2(1f, -1f);

        // 2. SDK / AppId Status Pill (y = [+190, +228])
        var bannerCard = MakeRect("SdkBannerCard", panel.transform, new Vector2(contentW, 38f), new Vector2(0f, 209f));
        var sdkBannerBg = bannerCard.AddComponent<Image>();
        sdkBannerBg.color = new Color(0.11f, 0.14f, 0.19f, 0.95f);
        sdkBannerBg.raycastTarget = false;
        var bannerOutline = bannerCard.AddComponent<Outline>();
        bannerOutline.effectColor = new Color(0.24f, 0.30f, 0.42f, 0.80f);
        bannerOutline.effectDistance = new Vector2(1f, -1f);

        var sdkBanner = MakeText("SdkBanner", bannerCard.transform, "Checking Photon Fusion SDK & App ID...", Vector2.zero, new Vector2(contentW - 24f, 32f), 12, font, TextAlignmentOptions.Center);
        sdkBanner.textWrappingMode = TextWrappingModes.Normal;
        sdkBanner.color = new Color(1.0f, 0.78f, 0.38f, 1f);

        // 3. Session Setup Form Card (y = [+16, +180])
        var formCard = MakeRect("SessionFormCard", panel.transform, new Vector2(contentW, 164f), new Vector2(0f, 98f));
        var formBg = formCard.AddComponent<Image>();
        formBg.color = new Color(0.10f, 0.12f, 0.17f, 0.96f);
        formBg.raycastTarget = false;
        var formOutline = formCard.AddComponent<Outline>();
        formOutline.effectColor = new Color(0.20f, 0.24f, 0.34f, 0.90f);
        formOutline.effectDistance = new Vector2(1f, -1f);

        var formTitle = MakeText("FormSectionLabel", formCard.transform, "SESSION SETUP", new Vector2(-220f, 64f), new Vector2(196f, 20f), 11, font, TextAlignmentOptions.Left);
        formTitle.fontStyle = FontStyles.Bold;
        formTitle.color = new Color(0.62f, 0.68f, 0.78f, 0.95f);

        var nickLbl = MakeText("NickLabel", formCard.transform, "Nickname", new Vector2(-248f, 28f), new Vector2(140f, 32f), 14, font, TextAlignmentOptions.Left);
        nickLbl.fontStyle = FontStyles.Bold;
        nickLbl.color = new Color(0.88f, 0.91f, 0.96f, 1f);
        var nickInput = MakeInputField("NicknameInput", formCard.transform, "Enter player name...", new Vector2(78f, 28f), new Vector2(476f, 36f), font);

        var roomLbl = MakeText("RoomLabel", formCard.transform, "Room Name", new Vector2(-248f, -16f), new Vector2(140f, 32f), 14, font, TextAlignmentOptions.Left);
        roomLbl.fontStyle = FontStyles.Bold;
        roomLbl.color = new Color(0.88f, 0.91f, 0.96f, 1f);
        var roomInput = MakeInputField("RoomNameInput", formCard.transform, "e.g. Nightfall-01", new Vector2(78f, -16f), new Vector2(476f, 36f), font);

        var createBtn = MakeButton("CreateRoomButton", formCard.transform, "CREATE ROOM", new Vector2(-214f, -60f), new Vector2(202f, 36f), new Color(0.15f, 0.44f, 0.29f, 1f), font);
        AddSubtleOutline(createBtn.gameObject, new Color(0.26f, 0.68f, 0.46f, 0.85f));
        var joinBtn = MakeButton("JoinRoomButton", formCard.transform, "JOIN ROOM", new Vector2(0f, -60f), new Vector2(202f, 36f), new Color(0.16f, 0.34f, 0.56f, 1f), font);
        AddSubtleOutline(joinBtn.gameObject, new Color(0.32f, 0.56f, 0.84f, 0.85f));
        var quickBtn = MakeButton("QuickJoinButton", formCard.transform, "QUICK JOIN", new Vector2(214f, -60f), new Vector2(202f, 36f), new Color(0.52f, 0.35f, 0.14f, 1f), font);
        AddSubtleOutline(quickBtn.gameObject, new Color(0.82f, 0.58f, 0.26f, 0.85f));

        // 4. Room Info & Player Roster Card (y = [-200, +4])
        var rosterBox = MakeRect("RosterBox", panel.transform, new Vector2(contentW, 204f), new Vector2(0f, -98f));
        var rosterBg = rosterBox.AddComponent<Image>();
        rosterBg.color = new Color(0.08f, 0.10f, 0.14f, 0.96f);
        rosterBg.raycastTarget = false;
        var rosterOutline = rosterBox.AddComponent<Outline>();
        rosterOutline.effectColor = new Color(0.20f, 0.24f, 0.34f, 0.90f);
        rosterOutline.effectDistance = new Vector2(1f, -1f);

        var rosterHeader = MakeRect("RosterHeader", rosterBox.transform, new Vector2(contentW, 38f), new Vector2(0f, 83f));
        var rosterHeaderBg = rosterHeader.AddComponent<Image>();
        rosterHeaderBg.color = new Color(0.12f, 0.14f, 0.20f, 1f);
        rosterHeaderBg.raycastTarget = false;
        var rosterDiv = MakeRect("Divider", rosterHeader.transform, new Vector2(contentW, 1f), new Vector2(0f, -18.5f));
        var rosterDivImg = rosterDiv.AddComponent<Image>();
        rosterDivImg.color = new Color(0.24f, 0.29f, 0.40f, 0.90f);
        rosterDivImg.raycastTarget = false;

        var roomInfo = MakeText("RoomInfoLabel", rosterHeader.transform, "ROOM ROSTER  —  NOT CONNECTED", new Vector2(-94f, 0f), new Vector2(444f, 26f), 13, font, TextAlignmentOptions.Left);
        roomInfo.fontStyle = FontStyles.Bold;
        roomInfo.color = new Color(0.93f, 0.78f, 0.46f, 1f);

        var roomBadge = MakeText("RoomCapacityBadge", rosterHeader.transform, "OFFLINE", new Vector2(236f, 0f), new Vector2(160f, 24f), 12, font, TextAlignmentOptions.Right);
        roomBadge.fontStyle = FontStyles.Bold;
        roomBadge.color = new Color(0.62f, 0.68f, 0.78f, 0.95f);

        var playerList = MakeText("PlayerListLabel", rosterBox.transform, "No players in room yet.", new Vector2(0f, -18f), new Vector2(contentW - 32f, 146f), 14, font, TextAlignmentOptions.TopLeft);
        playerList.textWrappingMode = TextWrappingModes.Normal;
        playerList.lineSpacing = 8f;
        playerList.color = new Color(0.92f, 0.94f, 0.98f, 1f);

        // 5. Bottom Action Controls (y = [-252, -212])
        var startBtn = MakeButton("StartGameButton", panel.transform, "ENTER GAMEPLAY", new Vector2(-170f, -232f), new Vector2(324f, 40f), new Color(0.17f, 0.50f, 0.30f, 1f), font);
        AddSubtleOutline(startBtn.gameObject, new Color(0.32f, 0.76f, 0.48f, 0.90f));
        var leaveBtn = MakeButton("LeaveRoomButton", panel.transform, "LEAVE ROOM", new Vector2(170f, -232f), new Vector2(324f, 40f), new Color(0.50f, 0.18f, 0.17f, 1f), font);
        AddSubtleOutline(leaveBtn.gameObject, new Color(0.76f, 0.30f, 0.28f, 0.85f));

        // 6. Connection Status Footer Strip (y = [-295, -259])
        var statusBar = MakeRect("StatusFooterBar", panel.transform, new Vector2(panelW, 36f), new Vector2(0f, -277f));
        var statusBarBg = statusBar.AddComponent<Image>();
        statusBarBg.color = new Color(0.04f, 0.05f, 0.08f, 0.99f);
        statusBarBg.raycastTarget = false;
        var statusTopLine = MakeRect("TopLine", statusBar.transform, new Vector2(panelW, 1f), new Vector2(0f, 17.5f));
        var statusTopImg = statusTopLine.AddComponent<Image>();
        statusTopImg.color = new Color(0.18f, 0.22f, 0.30f, 0.90f);
        statusTopImg.raycastTarget = false;

        var statusDotGo = MakeRect("StatusDot", statusBar.transform, new Vector2(10f, 10f), new Vector2(-336f, 0f));
        var statusDot = statusDotGo.AddComponent<Image>();
        statusDot.color = new Color(0.55f, 0.60f, 0.68f, 1f);
        statusDot.raycastTarget = false;

        var statusLbl = MakeText("StatusLabel", statusBar.transform, "Status: OFFLINE", new Vector2(12f, 0f), new Vector2(664f, 24f), 12, font, TextAlignmentOptions.Left);
        statusLbl.color = new Color(0.80f, 0.85f, 0.92f, 0.98f);
        statusLbl.overflowMode = TextOverflowModes.Ellipsis;

        var so = new SerializedObject(roomUi);
        so.FindProperty("nicknameInput").objectReferenceValue = nickInput;
        so.FindProperty("roomNameInput").objectReferenceValue = roomInput;
        so.FindProperty("createRoomButton").objectReferenceValue = createBtn;
        so.FindProperty("joinRoomButton").objectReferenceValue = joinBtn;
        so.FindProperty("quickJoinButton").objectReferenceValue = quickBtn;
        so.FindProperty("startGameButton").objectReferenceValue = startBtn;
        so.FindProperty("leaveRoomButton").objectReferenceValue = leaveBtn;
        so.FindProperty("closeButton").objectReferenceValue = closeBtn;
        so.FindProperty("statusLabel").objectReferenceValue = statusLbl;
        so.FindProperty("sdkBannerLabel").objectReferenceValue = sdkBanner;
        so.FindProperty("roomInfoLabel").objectReferenceValue = roomInfo;
        so.FindProperty("playerListLabel").objectReferenceValue = playerList;
        so.FindProperty("statusDotImage").objectReferenceValue = statusDot;
        so.FindProperty("sdkBannerBackground").objectReferenceValue = sdkBannerBg;
        so.FindProperty("roomCapacityBadge").objectReferenceValue = roomBadge;
        so.ApplyModifiedPropertiesWithoutUndo();

        return panel;
    }

    private static void AddSubtleOutline(GameObject go, Color color)
    {
        if (go == null) return;
        var o = go.AddComponent<Outline>();
        o.effectColor = color;
        o.effectDistance = new Vector2(1f, -1f);
    }

    // =========================================================================
    // VALIDATION SUITE
    // =========================================================================
    private static void ValidatePhase9CRigAndModel(AssertFn Assert)
    {
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert(playerPrefab != null, "Player.prefab loaded");
        if (playerPrefab == null) return;

        var eyes = playerPrefab.GetComponent<PlayerEyesVisual>();
        Transform head = FindChildRecursive(playerPrefab.transform, "Head");
        Transform eyeL = head != null ? head.Find(PlayerEyesVisual.LeftEyeName) : null;
        Transform eyeR = head != null ? head.Find(PlayerEyesVisual.RightEyeName) : null;
        int playerBodyLayer = LayerMask.NameToLayer("PlayerBody");
        Assert(eyes != null && eyeL != null && eyeR != null && eyeL.gameObject.layer == playerBodyLayer && eyeR.gameObject.layer == playerBodyLayer,
            "Phase 9C.1: World Player has aligned PlayerEyesVisual on PlayerBody layer (hidden from FPS cam, visible in 3P/MP)");

        var vmCamTf = FindChildRecursive(playerPrefab.transform, "ViewModelCamera");
        var vmCam = vmCamTf != null ? vmCamTf.GetComponent<Camera>() : null;
        Assert(vmCam != null && vmCam.nearClipPlane <= 0.06f,
            "Phase 9C.1: ViewModelCamera nearClipPlane <= 0.06 (prevents weapon clipping on wide swings)",
            vmCam != null ? $"near={vmCam.nearClipPlane:F3}" : "null");

        int enabledListeners = 0;
        foreach (var al in playerPrefab.GetComponentsInChildren<AudioListener>(true))
            if (al.enabled) enabledListeners++;
        Assert(enabledListeners == 1, "Phase 9C.1/9D: Exactly 1 enabled AudioListener on Player.prefab", $"count={enabledListeners}");

        var swing = playerPrefab.GetComponentInChildren<HeldItemSwing>(true);
        var rig = playerPrefab.GetComponent<PlayerRigAttack>();
        float arc = swing != null ? new SerializedObject(swing).FindProperty("attackArc").floatValue : 0f;
        float shScale = rig != null ? new SerializedObject(rig).FindProperty("shoulderRotationScale").floatValue : 0f;
        Assert(arc >= 1.40f && shScale >= 0.90f,
            "Phase 9C.1: Expanded forward swing amplitude on HeldItemSwing & PlayerRigAttack",
            $"attackArc={arc:F2}, shoulderScale={shScale:F2}");

        string[] armorNames = { "Helmet", "Torso", "Pants", "Shoes" };
        int alignedArmor = 0;
        foreach (var smr in playerPrefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (Array.IndexOf(armorNames, smr.name) >= 0 && smr.gameObject.layer == playerBodyLayer && smr.updateWhenOffscreen)
                alignedArmor++;
        }
        Assert(alignedArmor == 4, "Phase 9C.1: All 4 Armor SkinnedMeshRenderers aligned on PlayerBody layer with updateWhenOffscreen", $"aligned={alignedArmor}/4");
    }

    private static void ValidatePhase9CFurnaceDragDrop(AssertFn Assert)
    {
        Scene splash = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        var uiMgr = UnityEngine.Object.FindFirstObjectByType<UIManager>(FindObjectsInactive.Include);
        var furnaceTf = uiMgr != null ? uiMgr.transform.Find("FurnacePanel") : null;
        var furnaceUi = furnaceTf != null ? furnaceTf.GetComponent<FurnacePanelUI>() : null;
        Assert(furnaceUi != null && furnaceTf.gameObject.layer == 5 && furnaceUi.PanelSortingOrder == 115,
            "Phase 9C.2: SPLASH/UIManager/FurnacePanel exists on UI layer (5) with sortingOrder=115");

        int invSlotCount = furnaceTf != null && furnaceTf.Find("InventoryGrid") != null
            ? furnaceTf.Find("InventoryGrid").GetComponentsInChildren<ItemSlot>(true).Length : 0;
        int hotbarSlotCount = furnaceTf != null && furnaceTf.Find("InventoryHotbarContainer") != null
            ? furnaceTf.Find("InventoryHotbarContainer").GetComponentsInChildren<ItemSlot>(true).Length : 0;
        int furnaceDraggers = furnaceTf != null ? furnaceTf.GetComponentsInChildren<FurnaceSlotDragSource>(true).Length : 0;
        Assert(invSlotCount == 32 && hotbarSlotCount == 7 && furnaceDraggers == 3 &&
               furnaceTf.GetComponent<InventoryUI>() != null && furnaceTf.GetComponent<HotbarUI>() != null,
            "Phase 9C.2: Standalone FurnacePanel embeds 32 Inventory slots + 7 Hotbar slots + 3 FurnaceSlotDragSources (Ore/Fuel/Output)",
            $"inv={invSlotCount}, hotbar={hotbarSlotCount}, furnaceDraggers={furnaceDraggers}");

        // Live isolated Furnace bidirectional drag/drop, merge, swap, invalid-drop, and shared DragGhost test
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rig = new GameObject("FurnaceDragTestRig");
        try
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
            var mgr = new GameObject("Managers", typeof(ItemDatabase), typeof(InventoryManager), typeof(HotbarManager));
            mgr.transform.SetParent(rig.transform);
            var db = mgr.GetComponent<ItemDatabase>();
            var dbSo = new SerializedObject(db);
            dbSo.FindProperty("catalog").objectReferenceValue = catalog;
            dbSo.ApplyModifiedPropertiesWithoutUndo();
            InvokeMethod(db, "Awake");
            db.LoadCatalog();
            var inv = mgr.GetComponent<InventoryManager>();
            InvokeMethod(inv, "Awake");

            // Spawn Furnace station from prefab
            var furPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ManhInGame/Resources/WorldItems/Furnace.prefab");
            var furGo = UnityEngine.Object.Instantiate(furPrefab, rig.transform);
            var fur = furGo.GetComponent<FurnaceController>();
            Assert(fur != null && fur.Initialize(), "Phase 9C.2: Live FurnaceController initialized");

            var ironOre = db.GetItemById(catalog.GetByCode("iron_ore").ItemId);
            var goldOre = db.GetItemById(catalog.GetByCode("gold_ore").ItemId);
            var coal = db.GetItemById(catalog.GetByCode("coal").ItemId);
            var woodPick = db.GetItemById(catalog.GetByCode("wood_pickaxe").ItemId);

            // Seed Inventory slot 0 = 5x iron_ore, Hotbar slot 32 = 3x gold_ore, Hotbar slot 33 = 4x coal
            SetSlot(inv.Slots[0], ironOre, 5);
            SetSlot(inv.Slots[32], goldOre, 3);
            SetSlot(inv.Slots[33], coal, 4);

            // 1. Move iron_ore from Inventory slot 0 -> Furnace Ore
            bool movedOre = fur.TryDropInventorySlotToFurnace(0, FurnaceSlotKind.Ore, 5);
            Assert(movedOre && fur.OreId == ironOre.id && fur.OreAmount == 5 && inv.Slots[0].isEmpty(),
                "Phase 9C.2: Drag Inventory -> Furnace Ore moves stack cleanly");

            // 2. Swap gold_ore from Hotbar slot 32 <-> occupied Furnace Ore (5x iron_ore)
            bool swappedOre = fur.TryDropInventorySlotToFurnace(32, FurnaceSlotKind.Ore, 3);
            Assert(swappedOre && fur.OreId == goldOre.id && fur.OreAmount == 3 &&
                   inv.Slots[32].ItemId == ironOre.id && inv.Slots[32].Amount == 5,
                "Phase 9C.2: Drag Hotbar -> occupied Furnace Ore swaps stacks cleanly");

            // 3. Insert coal from Hotbar slot 33 -> Furnace Fuel & smelt 1 gold bar
            bool movedFuel = fur.TryDropInventorySlotToFurnace(33, FurnaceSlotKind.Fuel, 4);
            fur.Tick(Mathf.Max(1f, fur.CurrentRecipeSeconds + 0.1f));
            Assert(movedFuel && fur.OutputAmount >= 1,
                "Phase 9C.2: Smelting produces Output after inserting Ore & Fuel",
                $"outputId={fur.OutputId}, outputAmt={fur.OutputAmount}");

            // 4. Drag Output FROM Furnace -> specific empty Hotbar slot 34
            int outId = fur.OutputId;
            int outAmt = fur.OutputAmount;
            bool draggedOut = fur.TryTransferFurnaceSlotToInventorySlot(FurnaceSlotKind.Output, 34, outAmt);
            Assert(draggedOut && fur.OutputAmount == 0 && inv.Slots[34].ItemId == outId && inv.Slots[34].Amount == outAmt,
                "Phase 9C.2: Drag FROM Furnace Output -> Hotbar slot 34 succeeds");

            // 5. Drag Ore FROM Furnace -> Inventory slot 1 (same gold_ore stack) -> Merge!
            SetSlot(inv.Slots[1], goldOre, 2);
            int remainingOreInFur = fur.OreAmount;
            bool mergedBack = fur.TryTransferFurnaceSlotToInventorySlot(FurnaceSlotKind.Ore, 1, remainingOreInFur);
            Assert(mergedBack && fur.OreAmount == 0 && inv.Slots[1].ItemId == goldOre.id && inv.Slots[1].Amount == 2 + remainingOreInFur,
                "Phase 9C.2: Drag FROM Furnace Ore -> Inventory merges into matching stack");

            // 6. Test same-item full-stack / tool swap (two wood_pickaxes with different durability)
            SetSlot(inv.Slots[2], woodPick, 1); inv.Slots[2].CurrentDurability = 10; inv.Slots[2].MaxDurability = 50;
            SetSlot(inv.Slots[3], woodPick, 1); inv.Slots[3].CurrentDurability = 40; inv.Slots[3].MaxDurability = 50;
            bool swappedTools = inv.MoveItemAmount(2, 3, 1);
            Assert(swappedTools && inv.Slots[2].CurrentDurability == 40 && inv.Slots[3].CurrentDurability == 10,
                "Phase 9C.2: Same-ItemId full stacks/tools swap cleanly preserving durability");

            // 7. Test shared UIDragGhost lifecycle (no duplicate ghosts, clean hide)
            UIDragGhost.Show(null, 3, new Vector2(400f, 300f), new Vector2(72f, 72f), 0, 0, "Test");
            bool ghostActive = UIDragGhost.IsActive;
            UIDragGhost.Hide();
            Assert(ghostActive && !UIDragGhost.IsActive, "Phase 9C.2: Shared UIDragGhost shows & hides cleanly");
            UIDragGhost.DestroyOverlay();
        }
        finally { UnityEngine.Object.DestroyImmediate(rig); }
    }

    private static void ValidateFourMushroomsAndMap5(AssertFn Assert)
    {
        var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
        Assert(catalog != null, "Phase 9A-Mushrooms: ItemCatalog loaded");
        if (catalog == null) return;
        catalog.Initialize();

        var profile = AssetDatabase.LoadAssetAtPath<ResourceTierSpawnProfileSO>(MushroomProfilePath);
        Assert(profile != null && profile.entries != null && profile.entries.Length == 4,
            "Phase 9A-Mushrooms: MushroomTierSpawnProfile.asset exists with 4 entries");
        if (profile == null || profile.entries == null || profile.entries.Length != 4) return;

        bool weightsDesc = profile.entries[0].spawnWeight > profile.entries[1].spawnWeight &&
                           profile.entries[1].spawnWeight > profile.entries[2].spawnWeight &&
                           profile.entries[2].spawnWeight > profile.entries[3].spawnWeight &&
                           profile.entries[3].spawnWeight > 0f;
        Assert(weightsDesc, "Phase 9A-Mushrooms: Spawn weights strictly descend Common > Uncommon > Rare > Epic",
            $"weights=[{profile.entries[0].spawnWeight}, {profile.entries[1].spawnWeight}, {profile.entries[2].spawnWeight}, {profile.entries[3].spawnWeight}]");

        for (int i = 0; i < MushroomSpecs.Length; i++)
        {
            var spec = MushroomSpecs[i];
            var def = catalog.GetByCode(spec.itemCode);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MushroomPrefabFolder + "/" + spec.prefabName);
            var cr = prefab != null ? prefab.GetComponent<CollectableRock>() : null;
            var th = prefab != null ? prefab.GetComponentInChildren<TreeHealths>(true) : null;
            var mr = prefab != null ? prefab.GetComponentInChildren<MeshRenderer>(true) : null;
            bool bottomAligned = mr != null && Mathf.Abs(mr.bounds.min.y) < 0.05f;
            Assert(def != null && def.ItemId == spec.expectedId && def.Icon != null &&
                   cr != null && !cr.AutoPickupOnApproach && cr.AllowInteractKeyPickup && th == null && bottomAligned,
                $"Phase 9A-Mushrooms: {spec.rarity} ({spec.itemCode}) prefab & ItemDefinitionSO valid and ground-aligned",
                mr != null ? $"boundsMinY={mr.bounds.min.y:F3}" : "noMesh");
        }

        // Chest spawn invariance check
        var ws = AssetDatabase.LoadAssetAtPath<GameObject>(WorldSystemsPath);
        var cm = ws != null ? ws.GetComponent<ChestManager>() : null;
        bool chestUnchanged = cm != null && Mathf.Approximately(cm.spawnRadius, 400f) &&
                              cm.countBeginning == 50 && cm.countFree == 50 && cm.countGold == 20 && cm.countMedium == 35 && cm.countAether == 5;
        Assert(chestUnchanged, "Phase 9A-Mushrooms: ChestManager spawn rates 100% UNCHANGED");

        // Full Map 5 simulated spawn test (mushrooms on terrain + rarity monotonicity + pickup test)
        var map5Asset = AssetDatabase.LoadAssetAtPath<GameObject>(Map5PrefabPath);
        if (map5Asset != null)
        {
            Scene testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject mapInstance = (GameObject)PrefabUtility.InstantiatePrefab(map5Asset, testScene);
            mapInstance.transform.position = Vector3.zero;
            Physics.SyncTransforms();

            Terrain terrain = mapInstance.GetComponentInChildren<Terrain>(true);
            WorldSpawnPlacementRegistry.Clear();
            UnityEngine.Random.InitState(9002);

            TreeSpawner mushSpawner = null;
            foreach (var ts in mapInstance.GetComponentsInChildren<TreeSpawner>(true))
                if (ts.name == "MushroomSpawner") { mushSpawner = ts; break; }

            Assert(mushSpawner != null && mushSpawner.TierSpawnProfile == profile,
                "Phase 9A-Mushrooms: Map 5.prefab contains MushroomSpawner wired to MushroomTierSpawnProfile");

            if (mushSpawner != null)
            {
                mushSpawner.GenerateTreeSpots();
                var counts = mushSpawner.GetSpotCountsByPrefab();
                int cCommon = 0, cUncommon = 0, cRare = 0, cEpic = 0;
                foreach (var kv in counts)
                {
                    if (kv.Key.name.Contains("Common")) cCommon = kv.Value;
                    else if (kv.Key.name.Contains("Uncommon")) cUncommon = kv.Value;
                    else if (kv.Key.name.Contains("Rare")) cRare = kv.Value;
                    else if (kv.Key.name.Contains("Epic")) cEpic = kv.Value;
                }
                bool rarityOrderOk = cCommon > cUncommon && cUncommon > cRare && cRare > cEpic && cEpic > 0;
                Assert(rarityOrderOk, "Phase 9A-Mushrooms: Simulated Map 5 spawn counts follow Common > Uncommon > Rare > Epic > 0",
                    $"Common={cCommon}, Uncommon={cUncommon}, Rare={cRare}, Epic={cEpic} (Total={mushSpawner.TotalSpotCount})");

                // Verify ground placement: zero floating or buried spots
                var spotsField = typeof(TreeSpawner).GetField("spots", BindingFlags.Instance | BindingFlags.NonPublic);
                int badHeights = 0;
                if (spotsField != null && terrain != null)
                {
                    var spotList = spotsField.GetValue(mushSpawner) as System.Collections.IList;
                    if (spotList != null)
                    {
                        foreach (var s in spotList)
                        {
                            var posField = s.GetType().GetField("position");
                            Vector3 pos = (Vector3)posField.GetValue(s);
                            float terrainY = terrain.SampleHeight(pos) + terrain.transform.position.y;
                            if (Mathf.Abs(pos.y - terrainY) > 0.12f) badHeights++;
                        }
                    }
                }
                Assert(badHeights == 0, "Phase 9A-Mushrooms: All mushroom spawn spots sit flush on Terrain (zero floating/buried)",
                    $"outliers={badHeights}");
            }

            // Live Pickup -> Inventory test for all 4 mushrooms
            var mgr = new GameObject("PickupMgr", typeof(ItemDatabase), typeof(InventoryManager));
            var db = mgr.GetComponent<ItemDatabase>();
            var dbSo = new SerializedObject(db);
            dbSo.FindProperty("catalog").objectReferenceValue = catalog;
            dbSo.ApplyModifiedPropertiesWithoutUndo();
            InvokeMethod(db, "Awake");
            db.LoadCatalog();
            var inv = mgr.GetComponent<InventoryManager>();
            InvokeMethod(inv, "Awake");

            int pickedTypes = 0;
            foreach (var spec in MushroomSpecs)
            {
                var inst = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MushroomPrefabFolder + "/" + spec.prefabName));
                var cr = inst.GetComponent<CollectableRock>();
                InvokeMethod(cr, "Awake");
                InvokeMethod(cr, "OnEnable");
                if (cr.TryPickup() && inv.CountItem(spec.expectedId) == 1)
                    pickedTypes++;
                if (inst != null) UnityEngine.Object.DestroyImmediate(inst);
            }
            Assert(pickedTypes == 4, "Phase 9A-Mushrooms: All 4 mushroom types pick up via CollectableRock into InventoryManager",
                $"pickedTypes={pickedTypes}/4");

            UnityEngine.Object.DestroyImmediate(mgr);
            WorldSpawnPlacementRegistry.Clear();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }

    private static void ValidatePhase9DAudio(AssertFn Assert)
    {
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert(playerPrefab != null, "Phase 9D: Player.prefab loaded");
        if (playerPrefab == null) return;

        var audioMgr = playerPrefab.GetComponent<GameplayAudioManager>();
        Assert(audioMgr != null && audioMgr.PickupAudioSource != null && audioMgr.MovementAudioSource != null,
            "Phase 9D: GameplayAudioManager attached with pre-allocated PickupSFX & LandingSFX AudioSources");

        var eatTf = FindChildRecursive(playerPrefab.transform, "Eat");
        var eatSrc = eatTf != null ? eatTf.GetComponent<AudioSource>() : null;
        Assert(eatSrc != null && eatSrc.clip != null && eatSrc.clip.name == "Eating",
            "Phase 9D: Eating.ogg assigned on Armature/Audio/Eat");

        var dna = playerPrefab.GetComponentInChildren<DucThanh.DayNightAudio>(true);
        if (dna != null)
        {
            var dso = new SerializedObject(dna);
            var ms = dso.FindProperty("musicSource").objectReferenceValue;
            var ns = dso.FindProperty("newDaySource").objectReferenceValue;
            Assert(ms != null && ns != null && ms != ns,
                "Phase 9D: DayNightAudio musicSource and newDaySource use separate AudioSources");
        }

        // Live runtime test: zero AudioSource allocations, cooldown anti-spam, landing trigger behavior
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var inst = UnityEngine.Object.Instantiate(playerPrefab);
        try
        {
            var mgr = inst.GetComponent<GameplayAudioManager>();
            InvokeMethod(mgr, "Awake");
            InvokeMethod(mgr, "OnEnable");
            int sourcesBefore = inst.GetComponentsInChildren<AudioSource>(true).Length;

            // Pickup sound plays once, then immediate duplicate within cooldown is blocked
            var dummyFood = new ItemData { id = 26, itemCode = "ligon_mushroom", name = "Ligon Mushroom", type = "Consumable" };
            bool firstPickup = mgr.PlayPickup(dummyFood);
            bool spamPickup = mgr.PlayPickup(dummyFood);
            Assert(firstPickup && !spamPickup, "Phase 9D: Pickup audio plays and suppresses same-frame duplicate spam");

            // Landing sound ignores tiny sub-threshold velocity (standing still / small bump) & plays on real fall speed
            bool ignoredIdle = mgr.PlayLanding(0.5f);
            bool validLand = mgr.PlayLanding(6.5f);
            bool spamLand = mgr.PlayLanding(6.5f);
            Assert(!ignoredIdle && validLand && !spamLand,
                "Phase 9D: Landing audio ignores idle/tiny bumps, plays on real fall impact, and suppresses cooldown spam");

            int sourcesAfter = inst.GetComponentsInChildren<AudioSource>(true).Length;
            Assert(sourcesBefore == sourcesAfter, "Phase 9D: Zero AudioSources allocated at runtime",
                $"before={sourcesBefore}, after={sourcesAfter}");

            // Volume adjustment works
            mgr.MasterVolume = 0.5f;
            Assert(Mathf.Approximately(mgr.MasterVolume, 0.5f), "Phase 9D: Master volume adjustment supported");
        }
        finally { UnityEngine.Object.DestroyImmediate(inst); }
    }

    private static void ValidatePhase9EMultiplayer(AssertFn Assert)
    {
        var roomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MultiplayerRoomPrefabPath);
        var roomUi = roomPrefab != null ? roomPrefab.GetComponent<MultiplayerRoomUI>() : null;
        Assert(roomUi != null, "Phase 9E: MultiplayerRoomPanel.prefab exists with MultiplayerRoomUI");

        // Test NightfallMultiplayerManager SDK detection & zero NGO conflict
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var mpGo = new GameObject("MPTest", typeof(NightfallMultiplayerManager));
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        var remotePlayer = UnityEngine.Object.Instantiate(playerPrefab);
        try
        {
            var mp = mpGo.GetComponent<NightfallMultiplayerManager>();
            InvokeMethod(mp, "Awake");
            Assert(!string.IsNullOrEmpty(mp.SdkDiagnosticMessage) && !mp.ShouldOverrideSinglePlayerSpawn,
                "Phase 9E: NightfallMultiplayerManager detects SDK/AppId cleanly and keeps single-player untouched when offline",
                mp.SdkDiagnosticMessage);

            // Test NetworkPlayerAuthorityBridge remote isolation
            var bridge = remotePlayer.GetComponent<NetworkPlayerAuthorityBridge>();
            Assert(bridge != null && bridge.IsLocalAuthority, "Phase 9E: Player.prefab has NetworkPlayerAuthorityBridge defaulting to local");
            if (bridge != null)
            {
                bridge.ConfigureAuthority(false, 2, "PeerSurvivor");
                int activeCams = 0;
                foreach (var c in remotePlayer.GetComponentsInChildren<Camera>(true)) if (c.enabled) activeCams++;
                int activeListeners = 0;
                foreach (var al in remotePlayer.GetComponentsInChildren<AudioListener>(true)) if (al.enabled) activeListeners++;
                var cube = FindChildRecursive(remotePlayer.transform, "Cube");
                Assert(!bridge.IsLocalAuthority && activeCams == 0 && activeListeners == 0 && cube != null && cube.gameObject.layer == 0,
                    "Phase 9E: Remote player proxy disables local Camera/AudioListener/Input and exposes Character on Layer 0");
            }

            // Test NetworkWorldPickupRegistry remote claim depletion
            NetworkWorldPickupRegistry.Clear();
            var mushInst = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MushroomPrefabFolder + "/Mushroom_Common_Ligon.prefab"));
            mushInst.transform.position = new Vector3(12f, 0f, 18f);
            var cr = mushInst.GetComponent<CollectableRock>();
            InvokeMethod(cr, "Awake");
            InvokeMethod(cr, "OnEnable");
            string key = NetworkWorldPickupRegistry.ComputeKey("ligon_mushroom", mushInst.transform.position);
            bool applied = NetworkWorldPickupRegistry.ApplyRemoteClaim(key);
            Assert(applied && !cr.CanPickup, "Phase 9E: NetworkWorldPickupRegistry depletes remote pickup node cleanly");
            if (mushInst != null) UnityEngine.Object.DestroyImmediate(mushInst);
            NetworkWorldPickupRegistry.Clear();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(remotePlayer);
            UnityEngine.Object.DestroyImmediate(mpGo);
        }
    }

    private static void ValidateZeroMissingScripts(AssertFn Assert)
    {
        var prefabs = new List<string>
        {
            PlayerPrefabPath, InventoryPrefabPath, FurnacePanelPrefabPath, MultiplayerRoomPrefabPath, Map5PrefabPath
        };
        foreach (var spec in MushroomSpecs)
            prefabs.Add(MushroomPrefabFolder + "/" + spec.prefabName);

        foreach (var p in prefabs)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            int m = go != null ? CountMissingScriptsRecursive(go) : -1;
            Assert(m == 0, $"Zero missing scripts in {Path.GetFileName(p)}", $"missing={m}");
        }

        string[] scenes = { SplashScenePath, HomeScenePath, GameplayScenePath };
        foreach (var sp in scenes)
        {
            Scene s = EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            int m = 0;
            foreach (var r in s.GetRootGameObjects()) m += CountMissingScriptsRecursive(r);
            Assert(m == 0, $"Zero missing scripts in {Path.GetFileName(sp)}", $"missing={m}");
        }
    }

    // =========================================================================
    // HELPERS
    // =========================================================================
    private static void SetSlot(InventorySlotData slot, ItemData item, int amount)
    {
        slot.ItemId = item.id;
        slot.ItemCode = item.itemCode;
        slot.ItemName = item.name;
        slot.Amount = amount;
        slot.MaxStack = item.maxStack;
        slot.InitializeDurability(item);
    }

    private static GameObject MakeRect(string name, Transform parent, Vector2 size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        return go;
    }

    private static TMP_Text MakeText(string name, Transform parent, string text, Vector2 pos, Vector2 size, int fontSize, TMP_FontAsset font, TextAlignmentOptions align)
    {
        var go = MakeRect(name, parent, size, pos);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.alignment = align;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button MakeButton(string name, Transform parent, string label, Vector2 pos, Vector2 size, Color bgColor, TMP_FontAsset font)
    {
        var go = MakeRect(name, parent, size, pos);
        var img = go.AddComponent<Image>();
        img.color = bgColor;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        var lbl = MakeText("Label", go.transform, label, Vector2.zero, size, 15, font, TextAlignmentOptions.Center);
        lbl.fontStyle = FontStyles.Bold;
        return btn;
    }

    private static TMP_InputField MakeInputField(string name, Transform parent, string placeholder, Vector2 pos, Vector2 size, TMP_FontAsset font)
    {
        var go = MakeRect(name, parent, size, pos);
        go.AddComponent<Image>().color = new Color(0.05f, 0.06f, 0.09f, 1f);
        AddSubtleOutline(go, new Color(0.23f, 0.28f, 0.39f, 0.95f));
        var input = go.AddComponent<TMP_InputField>();

        var textArea = MakeRect("Text Area", go.transform, size - new Vector2(20f, 6f), Vector2.zero);
        textArea.AddComponent<RectMask2D>();

        var ph = MakeText("Placeholder", textArea.transform, placeholder, Vector2.zero, size - new Vector2(20f, 6f), 14, font, TextAlignmentOptions.Left);
        ph.color = new Color(0.50f, 0.56f, 0.66f, 0.78f);

        var txt = MakeText("Text", textArea.transform, "", Vector2.zero, size - new Vector2(20f, 6f), 14, font, TextAlignmentOptions.Left);
        txt.color = new Color(0.96f, 0.97f, 0.99f, 1f);

        input.textViewport = (RectTransform)textArea.transform;
        input.textComponent = txt;
        input.placeholder = ph;
        return input;
    }

    private static void EnsureFolderExists(string assetFolderPath)
    {
        string normalized = assetFolderPath.Replace("\\", "/").TrimEnd('/');
        if (AssetDatabase.IsValidFolder(normalized)) return;
        string[] parts = normalized.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static Transform FindChildRecursive(Transform parent, string targetName)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            var c = parent.GetChild(i);
            if (c.name == targetName) return c;
            var found = FindChildRecursive(c, targetName);
            if (found != null) return found;
        }
        return null;
    }

    private static int CountMissingScriptsRecursive(GameObject go)
    {
        int total = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
        foreach (Transform c in go.transform) total += CountMissingScriptsRecursive(c.gameObject);
        return total;
    }

    private static void InvokeMethod(object obj, string methodName)
    {
        if (obj == null) return;
        var m = obj.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        m?.Invoke(obj, null);
    }
}
#endif
