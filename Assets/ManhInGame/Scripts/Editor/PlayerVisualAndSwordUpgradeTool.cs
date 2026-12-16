#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Nightfall.Multiplayer;
using Nightfall.Stats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class PlayerVisualAndSwordUpgradeTool
{
    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string NewVisualPrefabPath = "Assets/NewPlayerVisual.prefab";
    private const string BodyMaterialPath = "Assets/Asset3D/Material/BodyMaterial_0.mat";
    private const string AvatarFbxPath = "Assets/Khoa/PlayerRagdoll_Fingers.fbx";
    private const string PersistentReportPath = "Assets/ManhInGame/Scripts/Editor/last_upgrade_report.txt";

    private const string WoodPickaxeItemSoPath = "Assets/ManhInGame/ScriptableObjects/Items/Materials/Wood Pickaxe.asset";
    private const string SteelAxeItemSoPath = "Assets/ManhInGame/ScriptableObjects/Items/Materials/Steel Axe.asset";

    private static readonly string[] SwordItemSoPaths =
    {
        "Assets/ManhInGame/ScriptableObjects/Items/Materials/Steel Sword.asset",
        "Assets/ManhInGame/ScriptableObjects/Items/Materials/Gold Sword.asset",
        "Assets/ManhInGame/ScriptableObjects/Items/Materials/Mithril Sword.asset",
        "Assets/ManhInGame/ScriptableObjects/Items/Materials/Obamium Sword.asset"
    };

    private static readonly string[] WorldSwordPrefabPaths =
    {
        "Assets/ManhInGame/Resources/WorldItems/adamantite_sword.prefab",
        "Assets/ManhInGame/Resources/WorldItems/gold_sword.prefab",
        "Assets/ManhInGame/Resources/WorldItems/mithril_sword.prefab",
        "Assets/ManhInGame/Resources/WorldItems/Obanium_Sword.prefab",
        "Assets/ManhInGame/Resources/WorldItems/steel_sword.prefab"
    };

    [MenuItem("Tools/Nightfall/Upgrade Player Visual & Run Verification")]
    public static void ApplyAllAndVerify()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== NIGHTFALL PLAYER VISUAL, SWORD & GRIP UPGRADE + VERIFICATION ===");
        sb.AppendLine("UTC Time: " + DateTime.UtcNow.ToString("O"));

        try
        {
            // Step 1: Replace old newPlayer with NewPlayerVisual directly inside Assets/Tca/Player.prefab
            ReplaceWithNewPlayerVisual(sb);

            // Step 2: Calibrate World-Hand grips + PlayerRigAttack safe angles + First-Person Sword matching Pickaxe rendered bounds
            CalibratePlayerHeldItemsAndRig(sb);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Step 3: Run strict automated verification reloading Player.prefab fresh from disk
            RunAutomatedVerification(sb);

            sb.AppendLine("\n[ALL TESTS PASSED] Every requirement (a), (b), (c) verified on disk and in live Unity simulation.");
        }
        catch (Exception ex)
        {
            sb.AppendLine("\n[FAILED] " + ex);
            Debug.LogError(ex);
            throw;
        }
        finally
        {
            File.WriteAllText(PersistentReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }
    }

    private static void SavePrefabStrict(GameObject root, string assetPath, StringBuilder sb)
    {
        DateTime beforeUtc = File.Exists(assetPath) ? File.GetLastWriteTimeUtc(assetPath) : DateTime.MinValue;
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, assetPath, out bool success);
        if (!success || saved == null)
            throw new Exception($"PrefabUtility.SaveAsPrefabAsset FAILED for '{assetPath}' (success={success}, saved={saved})!");

        AssetDatabase.SaveAssets();
        DateTime afterUtc = File.GetLastWriteTimeUtc(assetPath);
        sb.AppendLine($"[SAVED] {assetPath} (success={success}, beforeUtc={beforeUtc:HH:mm:ss.fff}, afterUtc={afterUtc:HH:mm:ss.fff})");
    }

    private static void ReplaceWithNewPlayerVisual(StringBuilder sb)
    {
        sb.AppendLine("\n--- 1. Replace old newPlayer with NewPlayerVisual in Assets/Tca/Player.prefab ---");

        GameObject newVisualAsset = AssetDatabase.LoadAssetAtPath<GameObject>(NewVisualPrefabPath);
        if (newVisualAsset == null)
            throw new Exception("Could not load " + NewVisualPrefabPath);

        Material bodyMat = AssetDatabase.LoadAssetAtPath<Material>(BodyMaterialPath);
        Avatar targetAvatar = LoadAvatarFromAsset(AvatarFbxPath);
        if (targetAvatar == null)
            throw new Exception("Could not load Avatar from " + AvatarFbxPath);

        GameObject playerRoot = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            Transform oldVisual = FindChildRecursive(playerRoot.transform, "newPlayer")
                                  ?? FindChildRecursive(playerRoot.transform, "NewPlayerVisual");
            if (oldVisual == null)
                throw new Exception("Could not find 'newPlayer' or 'NewPlayerVisual' inside " + PlayerPrefabPath);

            Transform visualParent = oldVisual.parent;
            Vector3 oldLocalPos = oldVisual.localPosition;
            Quaternion oldLocalRot = oldVisual.localRotation;
            Vector3 oldLocalScale = oldVisual.localScale;
            int oldSiblingIdx = oldVisual.GetSiblingIndex();

            // Capture Cube layer & shadowCastingMode so FPS body hiding works identically
            int bodyLayer = 0;
            ShadowCastingMode bodyShadowMode = ShadowCastingMode.On;
            Transform oldCube = FindChildRecursive(oldVisual, "Cube");
            if (oldCube != null)
            {
                bodyLayer = oldCube.gameObject.layer;
                var oldSmr = oldCube.GetComponent<SkinnedMeshRenderer>();
                if (oldSmr != null) bodyShadowMode = oldSmr.shadowCastingMode;
            }

            // Capture all serialized references outside oldVisual pointing inside oldVisual
            var refRecords = CaptureExternalReferences(playerRoot, oldVisual);
            sb.AppendLine($"Captured {refRecords.Count} serialized references pointing into old visual '{oldVisual.name}'.");

            // Capture PlayerArmorVisuals settings from oldVisual if present
            var oldArmor = oldVisual.GetComponent<PlayerArmorVisuals>();
            string oldArmorJson = oldArmor != null ? EditorJsonUtility.ToJson(oldArmor) : null;

            // Instantiate NewPlayerVisual cleanly under visualParent, unpack so it becomes part of Player.prefab
            GameObject newVisualGo = (GameObject)PrefabUtility.InstantiatePrefab(newVisualAsset, visualParent);
            PrefabUtility.UnpackPrefabInstance(newVisualGo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            newVisualGo.name = "NewPlayerVisual";
            newVisualGo.transform.SetSiblingIndex(oldSiblingIdx);
            newVisualGo.transform.localPosition = oldLocalPos;
            newVisualGo.transform.localRotation = oldLocalRot;
            newVisualGo.transform.localScale = oldLocalScale;

            // Clean missing refs inherited from NewPlayerVisual.prefab (Eat AudioSource & EatParticles)
            CleanBrokenAudioAndParticles(newVisualGo, sb);

            // Configure Cube SMR: layer, shadow mode, BodyMaterial on slot 1 for PlayerColorCustomization
            Transform newCube = FindChildRecursive(newVisualGo.transform, "Cube");
            if (newCube == null)
                throw new Exception("NewPlayerVisual.prefab is missing 'Cube' SkinnedMeshRenderer!");

            newCube.gameObject.layer = bodyLayer;
            var cubeSmr = newCube.GetComponent<SkinnedMeshRenderer>();
            if (cubeSmr != null)
            {
                cubeSmr.shadowCastingMode = bodyShadowMode;
                if (bodyMat != null)
                {
                    var mats = cubeSmr.sharedMaterials;
                    if (mats != null && mats.Length >= 2)
                    {
                        mats[1] = bodyMat;
                        cubeSmr.sharedMaterials = mats;
                        sb.AppendLine($"Assigned '{bodyMat.name}' to Cube material slot 1 for PlayerColorCustomization.");
                    }
                }
            }

            // Set armor mesh layers to bodyLayer
            foreach (string partName in new[] { "Helmet", "Torso", "Pants", "Shoes" })
            {
                Transform part = FindChildRecursive(newVisualGo.transform, partName);
                if (part != null) part.gameObject.layer = bodyLayer;
            }

            // Preserve 100% of NewPlayerVisual's native eyes (Eye & Eye (1) + pupil children), only strip SphereColliders & sync layer
            Transform head = FindChildRecursive(newVisualGo.transform, "Head");
            if (head == null)
                throw new Exception("NewPlayerVisual.prefab is missing 'Head' bone!");

            int cleanedEyes = 0;
            for (int i = 0; i < head.childCount; i++)
            {
                Transform child = head.GetChild(i);
                if (child.name == "Eye" || child.name.StartsWith("Eye (", StringComparison.OrdinalIgnoreCase))
                {
                    SetLayerRecursive(child.gameObject, bodyLayer);
                    foreach (var col in child.GetComponentsInChildren<Collider>(true))
                        UnityEngine.Object.DestroyImmediate(col);
                    cleanedEyes++;
                }
            }
            sb.AppendLine($"Preserved {cleanedEyes} native eye meshes on Head (colliders stripped, layer={bodyLayer}).");

            // Create WorldHandSocket under new Armature's Right Hand (Hand.R_end)
            Transform newHandEnd = FindChildRecursive(newVisualGo.transform, "Hand.R_end")
                                   ?? FindChildRecursive(newVisualGo.transform, "Hand.R");
            if (newHandEnd == null)
                throw new Exception("NewPlayerVisual.prefab is missing Hand.R_end / Hand.R!");

            var worldSocketGo = new GameObject("WorldHandSocket");
            worldSocketGo.transform.SetParent(newHandEnd, false);
            worldSocketGo.transform.localPosition = Vector3.zero;
            worldSocketGo.transform.localRotation = Quaternion.identity;
            worldSocketGo.transform.localScale = Vector3.one;
            sb.AppendLine($"Created WorldHandSocket under {GetRelativePath(newVisualGo.transform, newHandEnd)}.");

            // Attach & bind PlayerArmorVisuals on NewPlayerVisual AND re-bind any PlayerArmorVisuals on Player root
            var newArmor = newVisualGo.GetComponent<PlayerArmorVisuals>() ?? newVisualGo.AddComponent<PlayerArmorVisuals>();
            if (!string.IsNullOrEmpty(oldArmorJson))
                EditorJsonUtility.FromJsonOverwrite(oldArmorJson, newArmor);

            // Destroy old visual BEFORE binding root components so FindChildRecursive never sees oldVisual
            UnityEngine.Object.DestroyImmediate(oldVisual.gameObject);

            foreach (var pav in playerRoot.GetComponentsInChildren<PlayerArmorVisuals>(true))
                BindArmorVisuals(pav, newVisualGo.transform);

            // Assign Avatar onto Player Animator
            var animator = playerRoot.GetComponent<Animator>();
            if (animator == null)
                throw new Exception("Player root is missing Animator component!");
            animator.avatar = targetAvatar;
            EditorUtility.SetDirty(animator);
            sb.AppendLine($"Assigned Avatar '{targetAvatar.name}' to Player Animator (Controller='{animator.runtimeAnimatorController?.name}').");

            // Restore all captured serialized references into NewPlayerVisual
            int rebound = RestoreExternalReferences(refRecords, newVisualGo.transform, sb);
            sb.AppendLine($"Re-bound {rebound}/{refRecords.Count} serialized references into NewPlayerVisual.");

            // Explicitly bind HeldItemController.worldHandSocket, PlayerEyesVisual.bodyRenderer, PlayerRigAttack bones
            var held = playerRoot.GetComponentInChildren<HeldItemController>(true);
            if (held != null)
            {
                var hso = new SerializedObject(held);
                hso.FindProperty("worldHandSocket").objectReferenceValue = worldSocketGo.transform;
                hso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(held);
            }

            var eyesVis = playerRoot.GetComponentInChildren<PlayerEyesVisual>(true);
            if (eyesVis != null)
            {
                var eso = new SerializedObject(eyesVis);
                eso.FindProperty("bodyRenderer").objectReferenceValue = cubeSmr;
                eso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(eyesVis);
            }

            var rigAttack = playerRoot.GetComponentInChildren<PlayerRigAttack>(true);
            if (rigAttack != null)
            {
                var rso = new SerializedObject(rigAttack);
                rso.FindProperty("rightShoulder").objectReferenceValue = FindChildRecursive(newVisualGo.transform, "Shoulder.R");
                rso.FindProperty("rightHand").objectReferenceValue = FindChildRecursive(newVisualGo.transform, "Hand.R");
                rso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rigAttack);
            }

            SavePrefabStrict(playerRoot, PlayerPrefabPath, sb);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(playerRoot);
        }
    }

    private static void CalibratePlayerHeldItemsAndRig(StringBuilder sb)
    {
        sb.AppendLine("\n--- 2. Calibrate First-Person Sword (Exact Pickaxe Visual Distance), World Hand Grips & Rig Attack ---");

        // Ensure all 5 WorldItems Sword prefabs have clean scale (1,1,1) so FitSize & bounds behave consistently with Pickaxes
        foreach (string swPath in WorldSwordPrefabPaths)
        {
            if (!File.Exists(swPath)) continue;
            GameObject swRoot = PrefabUtility.LoadPrefabContents(swPath);
            try
            {
                if (swRoot.transform.localScale != Vector3.one)
                {
                    swRoot.transform.localScale = Vector3.one;
                    EditorUtility.SetDirty(swRoot.transform);
                    SavePrefabStrict(swRoot, swPath, sb);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(swRoot);
            }
        }

        ItemDefinitionSO pickaxeDef = AssetDatabase.LoadAssetAtPath<ItemDefinitionSO>(WoodPickaxeItemSoPath);
        ItemDefinitionSO swordDef = AssetDatabase.LoadAssetAtPath<ItemDefinitionSO>(SwordItemSoPaths[0]);
        ItemDefinitionSO axeDef = AssetDatabase.LoadAssetAtPath<ItemDefinitionSO>(SteelAxeItemSoPath);
        if (pickaxeDef == null || swordDef == null || axeDef == null)
            throw new Exception("Could not load Wood Pickaxe / Steel Sword / Steel Axe ItemDefinitionSO assets!");

        GameObject playerRoot = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            var held = playerRoot.GetComponentInChildren<HeldItemController>(true);
            if (held == null) throw new Exception("HeldItemController missing on Player.prefab");

            var so = new SerializedObject(held);
            Transform handSocket = so.FindProperty("handSocket")?.objectReferenceValue as Transform;
            Transform worldSocket = so.FindProperty("worldHandSocket")?.objectReferenceValue as Transform;
            Camera fpCam = so.FindProperty("firstPersonCamera")?.objectReferenceValue as Camera
                           ?? playerRoot.GetComponentInChildren<Camera>(true);

            if (handSocket == null || worldSocket == null || fpCam == null)
                throw new Exception("Missing handSocket, worldHandSocket, or firstPersonCamera on Player.prefab!");

            // --- A) Measure Pickaxe's ACTUAL rendered visual bounds center in Camera space ---
            Vector3 toolEuler = so.FindProperty("pickaxeEuler").vector3Value;
            Vector3 toolLocalPos = so.FindProperty("toolCameraPosition").vector3Value;
            float toolCamSize = so.FindProperty("toolCameraSize").floatValue;
            float mult = Mathf.Max(0.1f, so.FindProperty("weaponToolScaleMultiplier").floatValue);

            Vector3 pickaxeCamCenter = MeasureSimulatedFirstPersonBoundsCenter(
                handSocket, fpCam.transform, pickaxeDef, toolCamSize * mult, toolLocalPos, toolEuler, out Vector3 pickaxeCamSize);
            sb.AppendLine($"Pickaxe actual FPS rendered center in CamSpace: {pickaxeCamCenter} (size={pickaxeCamSize})");

            // --- B) Compute upright Sword rotation in Camera space -> HeldItemSocket local Euler ---
            Mesh swordMesh = GetSourceMesh(swordDef);
            AnalyzeWeaponMeshAxes(swordMesh, isSword: true, out Vector3 tipLocal, out Vector3 edgeLocal);

            Vector3 desiredTipCam = new Vector3(-0.15f, 0.97f, 0.18f).normalized;
            Vector3 desiredEdgeCam = Vector3.ProjectOnPlane(Vector3.forward, desiredTipCam).normalized;
            Quaternion meshBasis = Quaternion.LookRotation(edgeLocal, tipLocal);
            Quaternion targetCamBasis = Quaternion.LookRotation(desiredEdgeCam, desiredTipCam);
            Quaternion desiredMeshInCam = targetCamBasis * Quaternion.Inverse(meshBasis);

            Quaternion socketInCamRot = Quaternion.Inverse(fpCam.transform.rotation) * handSocket.rotation;
            Vector3 swordEuler = (Quaternion.Inverse(socketInCamRot) * desiredMeshInCam).eulerAngles;

            // Target sword visual size = 0.92 (bold & clear, balanced with pickaxe 0.80)
            float targetSwordCamSize = 0.92f;

            // Measure where Sword's rendered bounds center lands when swordLocalPos == Vector3.zero
            Vector3 swordCenterAtZero = MeasureSimulatedFirstPersonBoundsCenter(
                handSocket, fpCam.transform, swordDef, targetSwordCamSize * mult, Vector3.zero, swordEuler, out Vector3 swordCamSize);

            // Exact desired visual center in Camera space: SAME depth Z as Pickaxe, slightly higher (+0.07 Y) so blade stands tall & unclipped
            Vector3 desiredSwordCamCenter = new Vector3(pickaxeCamCenter.x + 0.01f, pickaxeCamCenter.y + 0.07f, pickaxeCamCenter.z);
            Vector3 deltaCam = desiredSwordCamCenter - swordCenterAtZero;
            Vector3 deltaWorld = fpCam.transform.TransformVector(deltaCam);
            Vector3 swordLocalPos = handSocket.InverseTransformVector(deltaWorld);

            // Re-verify simulated Sword center with solved swordLocalPos
            Vector3 verifiedSwordCamCenter = MeasureSimulatedFirstPersonBoundsCenter(
                handSocket, fpCam.transform, swordDef, targetSwordCamSize * mult, swordLocalPos, swordEuler, out _);
            sb.AppendLine($"Solved Sword FPS pose: swordCameraPosition={swordLocalPos}, swordEuler={swordEuler}, weaponCameraSize={targetSwordCamSize:F2} -> rendered CamCenter={verifiedSwordCamCenter} (deltaZ vs Pickaxe = {(verifiedSwordCamCenter.z - pickaxeCamCenter.z):F4}m)");

            // --- C) Calibrate World-Hand Socket grips for Sword, Pickaxe, Axe (blade/head pointing forward & slightly up) ---
            worldSocket.localPosition = Vector3.zero;
            worldSocket.localRotation = Quaternion.identity;
            worldSocket.localScale = Vector3.one;

            Quaternion worldSocketInPlayer = Quaternion.Inverse(playerRoot.transform.rotation) * worldSocket.rotation;
            Vector3 desiredWorldTipPlayer = new Vector3(0.05f, 0.34f, 0.938f).normalized;
            Vector3 desiredWorldEdgePlayer = Vector3.ProjectOnPlane(Vector3.down, desiredWorldTipPlayer).normalized;

            Vector3 worldSwordEuler = ComputeWorldGripEuler(GetSourceMesh(swordDef), true, worldSocketInPlayer, desiredWorldTipPlayer, desiredWorldEdgePlayer);
            Vector3 worldPickaxeEuler = ComputeWorldGripEuler(GetSourceMesh(pickaxeDef), false, worldSocketInPlayer, desiredWorldTipPlayer, desiredWorldEdgePlayer);
            Vector3 worldAxeEuler = ComputeWorldGripEuler(GetSourceMesh(axeDef), false, worldSocketInPlayer, desiredWorldTipPlayer, desiredWorldEdgePlayer);

            so.FindProperty("weaponCameraSize").floatValue = targetSwordCamSize;
            so.FindProperty("swordEuler").vector3Value = swordEuler;
            so.FindProperty("swordCameraPosition").vector3Value = swordLocalPos;
            so.FindProperty("worldSwordEuler").vector3Value = worldSwordEuler;
            so.FindProperty("worldPickaxeEuler").vector3Value = worldPickaxeEuler;
            so.FindProperty("worldAxeEuler").vector3Value = worldAxeEuler;
            so.FindProperty("worldDefaultOffset").vector3Value = Vector3.zero;
            so.FindProperty("weaponWorldSize").floatValue = 1.05f;
            so.FindProperty("toolWorldSize").floatValue = 0.96f;
            so.FindProperty("gripWeaponsAndToolsAtHandle").boolValue = true;
            so.FindProperty("handleGripRatio").floatValue = 0.18f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(held);

            sb.AppendLine($"Calibrated WorldHandSocket grips: sword={worldSwordEuler}, pickaxe={worldPickaxeEuler}, axe={worldAxeEuler}, gripAtHandle=true(0.18)");

            // --- D) Save safe PlayerRigAttack angles + clamps onto Player.prefab ---
            var rigAttack = playerRoot.GetComponentInChildren<PlayerRigAttack>(true);
            if (rigAttack != null)
            {
                var rso = new SerializedObject(rigAttack);
                SetVec3(rso, "attack1WindUpShoulder", new Vector3(-42f, 20f, 12f));
                SetVec3(rso, "attack1WindUpHand", new Vector3(-26f, -8f, 8f));
                SetVec3(rso, "attack1ImpactShoulder", new Vector3(-14f, -32f, -16f));
                SetVec3(rso, "attack1ImpactHand", new Vector3(-8f, -24f, -14f));
                SetVec3(rso, "attack1FollowShoulder", new Vector3(-6f, -38f, -18f));
                SetVec3(rso, "attack1FollowHand", new Vector3(-4f, -30f, -16f));
                SetVec3(rso, "attack2WindUpShoulder", new Vector3(-40f, -24f, -12f));
                SetVec3(rso, "attack2WindUpHand", new Vector3(-24f, 14f, -10f));
                SetVec3(rso, "attack2ImpactShoulder", new Vector3(-14f, 26f, 16f));
                SetVec3(rso, "attack2ImpactHand", new Vector3(-8f, 24f, 14f));
                SetVec3(rso, "attack2FollowShoulder", new Vector3(-6f, 32f, 18f));
                SetVec3(rso, "attack2FollowHand", new Vector3(-4f, 30f, 16f));
                SetVec3(rso, "maxShoulderAngles", new Vector3(52f, 48f, 32f));
                SetVec3(rso, "maxHandAngles", new Vector3(36f, 42f, 30f));
                rso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rigAttack);
                sb.AppendLine("Updated PlayerRigAttack serialized swing angles and safety clamps on Player.prefab.");
            }

            SavePrefabStrict(playerRoot, PlayerPrefabPath, sb);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(playerRoot);
        }
    }

    private static void RunAutomatedVerification(StringBuilder sb)
    {
        sb.AppendLine("\n--- 3. AUTOMATED VERIFICATION SUITE (Freshly Reloaded From Disk) ---");

        // === (a) Verify on-disk YAML & freshly loaded Player.prefab ===
        string diskYaml = File.ReadAllText(PlayerPrefabPath);
        if (!diskYaml.Contains("m_Name: NewPlayerVisual"))
            throw new Exception("[FAIL (a)] Disk YAML of Player.prefab does NOT contain 'm_Name: NewPlayerVisual'!");
        if (diskYaml.Contains("m_Name: newPlayer"))
            throw new Exception("[FAIL (a)] Disk YAML of Player.prefab STILL contains old 'm_Name: newPlayer'!");

        GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (prefabAsset == null)
            throw new Exception("[FAIL (a)] Could not reload Player.prefab asset!");

        // Open an isolated empty scene for live component tests
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        GameObject playerInst = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
        playerInst.transform.position = Vector3.zero;
        playerInst.transform.rotation = Quaternion.identity;

        try
        {
            // Check (a1): Hierarchy & Native Eyes & Animator Avatar
            Transform visual = FindChildRecursive(playerInst.transform, "NewPlayerVisual");
            Transform legacy = FindChildRecursive(playerInst.transform, "newPlayer");
            if (visual == null) throw new Exception("[FAIL (a)] 'NewPlayerVisual' missing in instantiated Player.prefab!");
            if (legacy != null) throw new Exception("[FAIL (a)] Legacy 'newPlayer' still exists in Player.prefab!");

            Transform head = FindChildRecursive(visual, "Head");
            if (!PlayerEyesVisual.TryFindNativeVisualEyes(head, out Transform eyeL, out Transform eyeR))
                throw new Exception("[FAIL (a)] Native eyes (Eye / Eye (1)) missing under NewPlayerVisual Head!");

            // Verify PlayerEyesVisual does NOT spawn duplicate eyes
            var eyesComp = playerInst.GetComponent<PlayerEyesVisual>();
            if (eyesComp != null)
            {
                eyesComp.EnsureEyes();
                if (head.Find(PlayerEyesVisual.LeftEyeName) != null || head.Find(PlayerEyesVisual.RightEyeName) != null)
                    throw new Exception("[FAIL (a)] PlayerEyesVisual spawned duplicate legacy eyes on top of NewPlayerVisual native eyes!");
            }

            // Check (a2): Animator Avatar & Controller
            var anim = playerInst.GetComponent<Animator>();
            if (anim == null || anim.avatar == null || anim.avatar.name != "PlayerRagdoll_FingersAvatar" || anim.runtimeAnimatorController == null)
                throw new Exception($"[FAIL (a)] Invalid Animator on Player (avatar={anim?.avatar?.name}, ctrl={anim?.runtimeAnimatorController?.name})!");

            // Check (a3): PlayerColorCustomization & InventoryPlayerPreviewStage
            GameObject previewClone = UnityEngine.Object.Instantiate(visual.gameObject);
            try
            {
                if (!PlayerColorCustomization.ApplyColorToCharacter(previewClone, 3))
                    throw new Exception("[FAIL (a)] PlayerColorCustomization.ApplyColorToCharacter returned false!");
            }
            finally { UnityEngine.Object.DestroyImmediate(previewClone); }

            var stageHost = new GameObject("TestInventoryPreviewHost");
            try
            {
                var invStage = stageHost.AddComponent<InventoryPlayerPreviewStage>();
                invStage.Configure(prefabAsset, null);
                invStage.EnsureBuilt();
                if (invStage.CharacterInstance == null)
                    throw new Exception("[FAIL (a)] InventoryPlayerPreviewStage failed to build CharacterInstance from NewPlayerVisual!");
                Transform previewHead = FindChildRecursive(invStage.CharacterInstance.transform, "Head");
                if (!PlayerEyesVisual.TryFindNativeVisualEyes(previewHead, out _, out _))
                    throw new Exception("[FAIL (a)] InventoryPlayerPreviewStage character is missing native NewPlayerVisual eyes!");
                if (previewHead.Find(PlayerEyesVisual.LeftEyeName) != null)
                    throw new Exception("[FAIL (a)] InventoryPlayerPreviewStage spawned duplicate old eyes!");
            }
            finally { UnityEngine.Object.DestroyImmediate(stageHost); }

            // Check (a4): Zero Missing Scripts & Zero Missing Serialized Refs on Player.prefab
            int ms = 0, mr = 0;
            CountMissingInHierarchy(playerInst, ref ms, ref mr, sb, PlayerPrefabPath);
            if (ms > 0 || mr > 0)
                throw new Exception($"[FAIL (a)] Player.prefab has MissingScripts={ms}, MissingSerializedRefs={mr}!");

            sb.AppendLine("[PASS (a)] NewPlayerVisual on disk (no newPlayer), native eyes intact, Animator Avatar valid, Color & Inventory 3D Preview pass, 0 Missing Refs.");

            // === (b) & (c) Live Equip Tests via real HeldItemController + ItemDatabase ===
            var held = playerInst.GetComponent<HeldItemController>();
            var heldSo = new SerializedObject(held);
            Transform handSocket = heldSo.FindProperty("handSocket").objectReferenceValue as Transform;
            Transform worldSocket = heldSo.FindProperty("worldHandSocket").objectReferenceValue as Transform;
            Camera fpCam = heldSo.FindProperty("firstPersonCamera").objectReferenceValue as Camera;

            if (worldSocket == null || !worldSocket.IsChildOf(visual))
                throw new Exception("[FAIL (c)] WorldHandSocket is not inside NewPlayerVisual!");
            Transform rightHandBone = FindChildRecursive(visual, "Hand.R");
            if (rightHandBone == null || !worldSocket.IsChildOf(rightHandBone))
                throw new Exception("[FAIL (c)] WorldHandSocket is not attached under Right Hand bone (Hand.R)!");

            // Load the real project ItemCatalog so HeldItemController runs against the exact runtime item definitions
            string[] catalogGuids = AssetDatabase.FindAssets("t:ItemCatalog");
            if (catalogGuids == null || catalogGuids.Length == 0)
                throw new Exception("[FAIL (b)] Could not find ItemCatalog asset in project!");
            ItemCatalog realCatalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(AssetDatabase.GUIDToAssetPath(catalogGuids[0]));
            if (realCatalog == null)
                throw new Exception("[FAIL (b)] Failed to load ItemCatalog!");

            var dbGo = new GameObject("TempItemDatabase");
            var db = dbGo.AddComponent<ItemDatabase>();
            var dbSo = new SerializedObject(db);
            dbSo.FindProperty("catalog").objectReferenceValue = realCatalog;
            dbSo.ApplyModifiedPropertiesWithoutUndo();
            InvokePrivateMethod(db, "Awake");
            InvokePrivateMethod(held, "Awake");

            ItemDefinitionSO pickaxeDef = AssetDatabase.LoadAssetAtPath<ItemDefinitionSO>(WoodPickaxeItemSoPath);
            ItemDefinitionSO axeDef = AssetDatabase.LoadAssetAtPath<ItemDefinitionSO>(SteelAxeItemSoPath);
            ItemDefinitionSO miscDef = FindSampleMiscItemDef();

            // Gather ALL swords from the real ItemCatalog
            var allSwordDefs = new List<ItemDefinitionSO>();
            foreach (var def in realCatalog.Items)
            {
                if (def != null && !string.IsNullOrEmpty(def.ItemCode) &&
                    def.ItemCode.IndexOf("sword", StringComparison.OrdinalIgnoreCase) >= 0)
                    allSwordDefs.Add(def);
            }
            if (allSwordDefs.Count == 0)
                throw new Exception("[FAIL (b)] No sword definitions found in ItemCatalog!");

            try
            {
                // Equip Pickaxe and measure actual FPS Camera distance & World Hand grip
                EquipAndMeasure(held, fpCam.transform, worldSocket, playerInst.transform, pickaxeDef,
                    out Vector3 pickaxeFpsCamCenter, out float pickaxeFpsSize, out float pickaxeHandleErr, out float pickaxeFwdDot, out Transform pickaxeWorldParent);

                if (pickaxeWorldParent != worldSocket)
                    throw new Exception("[FAIL (c)] Pickaxe world visual not parented to WorldHandSocket!");
                if (pickaxeHandleErr > 0.05f)
                    throw new Exception($"[FAIL (c)] Pickaxe handle grip error too large: {pickaxeHandleErr:F4}m (> 0.05m)");
                if (pickaxeFwdDot < 0.70f)
                    throw new Exception($"[FAIL (c)] Pickaxe head not facing forward in hand! dot={pickaxeFwdDot:F3}");

                sb.AppendLine($"[TEST] Wood Pickaxe: FPS CamCenter={pickaxeFpsCamCenter} (size={pickaxeFpsSize:F2}), WorldHandleErr={pickaxeHandleErr:F4}m, FwdDot={pickaxeFwdDot:F3}");

                // Equip ALL Swords in ItemCatalog and assert FPS distance matches Pickaxe + World Hand grips handle + points forward
                foreach (var swDef in allSwordDefs)
                {
                    if (swDef == null) continue;

                    EquipAndMeasure(held, fpCam.transform, worldSocket, playerInst.transform, swDef,
                        out Vector3 swFpsCamCenter, out float swFpsSize, out float swHandleErr, out float swFwdDot, out Transform swWorldParent);

                    float deltaZ = Mathf.Abs(swFpsCamCenter.z - pickaxeFpsCamCenter.z);
                    float deltaDist = Mathf.Abs(swFpsCamCenter.magnitude - pickaxeFpsCamCenter.magnitude);
                    sb.AppendLine($"[TEST] {swDef.ItemCode}: FPS CamCenter={swFpsCamCenter} (size={swFpsSize:F2}, dZ={deltaZ:F4}m, dDist={deltaDist:F4}m), WorldHandleErr={swHandleErr:F4}m, FwdDot={swFwdDot:F3}");

                    if (deltaZ > 0.06f)
                        throw new Exception($"[FAIL (b)] {swDef.ItemCode} FPS Z distance ({swFpsCamCenter.z:F3}) differs from Pickaxe ({pickaxeFpsCamCenter.z:F3}) by {deltaZ:F3}m!");
                    if (swFpsSize < 0.85f)
                        throw new Exception($"[FAIL (b)] {swDef.ItemCode} FPS size too small: {swFpsSize:F3}");
                    if (swWorldParent != worldSocket)
                        throw new Exception($"[FAIL (c)] {swDef.ItemCode} world visual not parented to WorldHandSocket!");
                    if (swHandleErr > 0.05f)
                        throw new Exception($"[FAIL (c)] {swDef.ItemCode} handle grip error too large: {swHandleErr:F4}m!");
                    if (swFwdDot < 0.70f)
                        throw new Exception($"[FAIL (c)] {swDef.ItemCode} blade not facing forward in hand! dot={swFwdDot:F3}");
                }

                // Equip Steel Axe and assert World Hand grips handle + points forward
                EquipAndMeasure(held, fpCam.transform, worldSocket, playerInst.transform, axeDef,
                    out _, out _, out float axeHandleErr, out float axeFwdDot, out Transform axeWorldParent);
                sb.AppendLine($"[TEST] Steel Axe: WorldHandleErr={axeHandleErr:F4}m, FwdDot={axeFwdDot:F3}");
                if (axeWorldParent != worldSocket || axeHandleErr > 0.05f || axeFwdDot < 0.70f)
                    throw new Exception($"[FAIL (c)] Steel Axe grip failed (handleErr={axeHandleErr:F4}m, fwdDot={axeFwdDot:F3})!");

                // Equip non-weapon misc item and assert centered in palm
                if (miscDef != null)
                {
                    EquipAndMeasure(held, fpCam.transform, worldSocket, playerInst.transform, miscDef,
                        out _, out _, out float miscPalmErr, out _, out Transform miscWorldParent);
                    sb.AppendLine($"[TEST] Misc Item ({miscDef.ItemCode}): PalmCenterErr={miscPalmErr:F4}m");
                    if (miscWorldParent != worldSocket || miscPalmErr > 0.06f)
                        throw new Exception($"[FAIL (c)] Misc item {miscDef.ItemCode} not centered in palm (err={miscPalmErr:F4}m)!");
                }

                sb.AppendLine("[PASS (b)] All Swords match Pickaxe camera distance within <=0.06m with bold upright blade.");

                // === (c2) Automated PlayerRigAttack swing verification (zero >180 flip, zero accumulation) ===
                var rigAttack = playerInst.GetComponent<PlayerRigAttack>();
                if (rigAttack == null) throw new Exception("[FAIL (c)] PlayerRigAttack missing on Player.prefab!");
                Transform shoulder = FindChildRecursive(visual, "Shoulder.R");
                Transform hand = FindChildRecursive(visual, "Hand.R");
                Quaternion shRest = shoulder.localRotation;
                Quaternion hdRest = hand.localRotation;

                MethodInfo evalMethod = typeof(PlayerRigAttack).GetMethod("EvaluateRigAngles", BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo clampMethod = typeof(PlayerRigAttack).GetMethod("ClampAngles", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo applyMethod = typeof(PlayerRigAttack).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic);

                var rigSo = new SerializedObject(rigAttack);
                float shScale = rigSo.FindProperty("shoulderRotationScale").floatValue;
                float hdScale = rigSo.FindProperty("handRotationScale").floatValue;
                Vector3 maxSh = rigSo.FindProperty("maxShoulderAngles").vector3Value;
                Vector3 maxHd = rigSo.FindProperty("maxHandAngles").vector3Value;

                float worstShoulderAngle = 0f;
                float worstHandAngle = 0f;
                float worstTotalAngle = 0f;

                for (int combo = 0; combo < 2; combo++)
                {
                    for (int step = 0; step <= 20; step++)
                    {
                        float t = step / 20f;
                        // Reset to rest before applying (as PlayerRigAttack.LateUpdate guards against accumulation)
                        shoulder.localRotation = shRest;
                        hand.localRotation = hdRest;

                        object[] evalArgs = { t, combo, Vector3.zero, Vector3.zero };
                        evalMethod.Invoke(rigAttack, evalArgs);
                        Vector3 sE = (Vector3)clampMethod.Invoke(null, new object[] { ((Vector3)evalArgs[2]) * shScale, maxSh });
                        Vector3 hE = (Vector3)clampMethod.Invoke(null, new object[] { ((Vector3)evalArgs[3]) * hdScale, maxHd });

                        object[] a1 = { shoulder, sE, Quaternion.identity, Quaternion.identity };
                        applyMethod.Invoke(rigAttack, a1);
                        object[] a2 = { hand, hE, Quaternion.identity, Quaternion.identity };
                        applyMethod.Invoke(rigAttack, a2);

                        float shDeg = Quaternion.Angle(shRest, shoulder.localRotation);
                        float hdDeg = Quaternion.Angle(hdRest, hand.localRotation);
                        float totDeg = shDeg + hdDeg;

                        if (shDeg > worstShoulderAngle) worstShoulderAngle = shDeg;
                        if (hdDeg > worstHandAngle) worstHandAngle = hdDeg;
                        if (totDeg > worstTotalAngle) worstTotalAngle = totDeg;
                    }
                }

                sb.AppendLine($"[TEST] PlayerRigAttack max rotation across Combo 0 & 1: Shoulder={worstShoulderAngle:F1} deg, Hand={worstHandAngle:F1} deg, Combined={worstTotalAngle:F1} deg");
                if (worstShoulderAngle > 85f || worstHandAngle > 75f || worstTotalAngle > 135f)
                    throw new Exception($"[FAIL (c)] Arm swing angle too extreme! Shoulder={worstShoulderAngle:F1}, Hand={worstHandAngle:F1}, Combined={worstTotalAngle:F1}");

                sb.AppendLine("[PASS (c)] All held items attach to NewPlayerVisual Hand.R/WorldHandSocket, grip handle accurately, face forward, and arm swing never flips >180 deg.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(dbGo);
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(playerInst);
        }
    }

    private static void EquipAndMeasure(
        HeldItemController held,
        Transform camTf,
        Transform worldSocket,
        Transform playerTf,
        ItemDefinitionSO def,
        out Vector3 fpsCamCenter,
        out float fpsMaxSize,
        out float worldGripError,
        out float worldForwardDot,
        out Transform worldVisualParent)
    {
        // Set private displayedItem & trigger real RebuildVisual()
        var itemData = new ItemData { id = def.ItemId, itemCode = def.ItemCode, type = def.ItemType };
        FieldInfo dispField = typeof(HeldItemController).GetField("displayedItem", BindingFlags.Instance | BindingFlags.NonPublic);
        dispField.SetValue(held, itemData);
        InvokePrivateMethod(held, "RebuildVisual");

        Physics.SyncTransforms();

        // Measure FPS visual bounds center in Camera space
        Transform camVisual = held.CameraPoseTransform;
        if (camVisual == null)
            throw new Exception($"HeldItemController failed to build FPS visual for '{def.ItemCode}'!");

        Bounds fpsBounds = ComputeExactWorldBounds(camVisual);
        fpsCamCenter = camTf.InverseTransformPoint(fpsBounds.center);
        fpsMaxSize = Mathf.Max(fpsBounds.size.x, Mathf.Max(fpsBounds.size.y, fpsBounds.size.z));

        // Measure World visual grip accuracy & forward alignment
        Transform wVisual = held.HandPoseTransform;
        if (wVisual == null)
            throw new Exception($"HeldItemController failed to build World visual for '{def.ItemCode}'!");

        worldVisualParent = wVisual.parent;
        bool isWeapon = string.Equals(def.ItemType, "Weapon", StringComparison.OrdinalIgnoreCase);
        bool isTool = string.Equals(def.ItemType, "Tool", StringComparison.OrdinalIgnoreCase);
        bool isSword = def.ItemCode.ToLowerInvariant().Contains("sword") || def.ItemCode.ToLowerInvariant().Contains("blade");

        if (isWeapon || isTool)
        {
            var mf = wVisual.GetComponentInChildren<MeshFilter>(true);
            Mesh mesh = mf.sharedMesh;
            AnalyzeWeaponMeshAxes(mesh, isSword, out Vector3 tipLocal, out _);

            // Compute exact handle point (18% from handle end) in world space
            Bounds mb = mesh.bounds;
            Vector3[] verts = mesh.vertices;
            float minP = float.MaxValue, maxP = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                float d = Vector3.Dot(verts[i], tipLocal);
                if (d < minP) minP = d;
                if (d > maxP) maxP = d;
            }
            float gripP = Mathf.Lerp(minP, maxP, 0.18f);
            Vector3 gripMesh = mb.center + tipLocal * (gripP - Vector3.Dot(mb.center, tipLocal));
            Vector3 gripWorld = mf.transform.TransformPoint(gripMesh);
            worldGripError = Vector3.Distance(gripWorld, worldSocket.position);

            Vector3 tipDirWorld = mf.transform.TransformDirection(tipLocal).normalized;
            Vector3 tipDirPlayer = playerTf.InverseTransformDirection(tipDirWorld).normalized;
            worldForwardDot = Vector3.Dot(tipDirPlayer, Vector3.forward);
        }
        else
        {
            Bounds wb = ComputeExactWorldBounds(wVisual);
            worldGripError = Vector3.Distance(wb.center, worldSocket.position);
            worldForwardDot = 1f;
        }
    }

    private static Bounds ComputeExactWorldBounds(Transform root)
    {
        bool has = false;
        Bounds total = default;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds lb = mf.sharedMesh.bounds;
            Vector3 c = lb.center;
            Vector3 e = lb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 wp = mf.transform.TransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!has) { total = new Bounds(wp, Vector3.zero); has = true; }
                        else total.Encapsulate(wp);
                    }
        }
        if (!has) return new Bounds(root.position, Vector3.zero);
        return total;
    }

    private static Vector3 MeasureSimulatedFirstPersonBoundsCenter(
        Transform handSocket, Transform camTf, ItemDefinitionSO def, float desiredSize, Vector3 localPos, Vector3 localEuler, out Vector3 camSpaceSize)
    {
        Transform source = def.HeldVisualPrefab != null ? def.HeldVisualPrefab.transform : def.WorldPrefab.transform;
        var visGo = new GameObject("SimVisual");
        visGo.transform.SetParent(handSocket, false);
        var contentGo = new GameObject("Visual");
        contentGo.transform.SetParent(visGo.transform, false);

        try
        {
            CopyRenderTreeSimple(source, contentGo.transform, true);
            Bounds lb = ComputeExactWorldBounds(contentGo.transform);
            float largest = Mathf.Max(lb.size.x, Mathf.Max(lb.size.y, lb.size.z));
            if (largest > 0.0001f) contentGo.transform.localScale *= desiredSize / largest;

            bool centerGeom = def.HeldVisualPrefab == null;
            if (centerGeom)
            {
                Bounds nb = ComputeExactWorldBounds(contentGo.transform);
                contentGo.transform.localPosition -= visGo.transform.InverseTransformVector(nb.center - visGo.transform.position);
            }

            visGo.transform.localPosition = localPos;
            visGo.transform.localRotation = Quaternion.Euler(localEuler);

            Bounds worldB = ComputeExactWorldBounds(visGo.transform);
            camSpaceSize = worldB.size;
            return camTf.InverseTransformPoint(worldB.center);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(visGo);
        }
    }

    private static void CopyRenderTreeSimple(Transform source, Transform target, bool root)
    {
        if (!source.gameObject.activeSelf) return;
        Transform dst = target;
        if (!root)
        {
            var go = new GameObject(source.name);
            dst = go.transform;
            dst.SetParent(target, false);
            dst.localPosition = source.localPosition;
            dst.localRotation = source.localRotation;
            dst.localScale = source.localScale;
        }
        else dst.localScale = source.localScale;

        var mf = source.GetComponent<MeshFilter>();
        var mr = source.GetComponent<MeshRenderer>();
        if (mf != null && mf.sharedMesh != null && mr != null && mr.enabled)
        {
            dst.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            dst.gameObject.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
        }
        foreach (Transform c in source) CopyRenderTreeSimple(c, dst, false);
    }

    private static ItemDefinitionSO FindSampleMiscItemDef()
    {
        string[] guids = AssetDatabase.FindAssets("t:ItemDefinitionSO", new[] { "Assets/ManhInGame/ScriptableObjects" });
        foreach (string g in guids)
        {
            var def = AssetDatabase.LoadAssetAtPath<ItemDefinitionSO>(AssetDatabase.GUIDToAssetPath(g));
            if (def == null) continue;
            if (string.Equals(def.ItemType, "Weapon", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(def.ItemType, "Tool", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(def.ItemType, "Armor", StringComparison.OrdinalIgnoreCase))
                continue;
            Transform src = def.HeldVisualPrefab != null ? def.HeldVisualPrefab.transform : (def.WorldPrefab != null ? def.WorldPrefab.transform : null);
            if (src != null && src.GetComponentInChildren<MeshFilter>(true)?.sharedMesh != null)
                return def;
        }
        return null;
    }

    private static Mesh GetSourceMesh(ItemDefinitionSO def)
    {
        Transform src = def.HeldVisualPrefab != null ? def.HeldVisualPrefab.transform : def.WorldPrefab?.transform;
        return src != null ? src.GetComponentInChildren<MeshFilter>(true)?.sharedMesh : null;
    }

    private static void InvokePrivateMethod(object target, string methodName)
    {
        MethodInfo mi = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        mi?.Invoke(target, null);
    }

    private static Vector3 ComputeWorldGripEuler(Mesh mesh, bool isSword, Quaternion socketInPlayer, Vector3 desiredTipPlayer, Vector3 desiredEdgePlayer)
    {
        if (mesh == null) return new Vector3(45f, 90f, 90f);
        AnalyzeWeaponMeshAxes(mesh, isSword, out Vector3 tipLocal, out Vector3 edgeLocal);
        Quaternion meshBasis = Quaternion.LookRotation(edgeLocal, tipLocal);
        Quaternion targetPlayerBasis = Quaternion.LookRotation(desiredEdgePlayer, desiredTipPlayer);
        Quaternion desiredMeshInPlayer = targetPlayerBasis * Quaternion.Inverse(meshBasis);
        return (Quaternion.Inverse(socketInPlayer) * desiredMeshInPlayer).eulerAngles;
    }

    private static void AnalyzeWeaponMeshAxes(Mesh mesh, bool isSword, out Vector3 tipAxis, out Vector3 edgeAxis)
    {
        Bounds b = mesh.bounds;
        Vector3 size = b.size;
        int longest = 0;
        if (size.y > size.x && size.y >= size.z) longest = 1;
        else if (size.z > size.x && size.z > size.y) longest = 2;

        Vector3 axis = longest == 0 ? Vector3.right : (longest == 1 ? Vector3.up : Vector3.forward);
        Vector3[] verts = mesh.vertices;
        float minProj = float.MaxValue, maxProj = float.MinValue;
        for (int i = 0; i < verts.Length; i++)
        {
            float d = Vector3.Dot(verts[i], axis);
            if (d < minProj) minProj = d;
            if (d > maxProj) maxProj = d;
        }
        float len = Mathf.Max(0.0001f, maxProj - minProj);
        float nearMinSpread = 0f, nearMaxSpread = 0f;
        int minCount = 0, maxCount = 0;
        for (int i = 0; i < verts.Length; i++)
        {
            float t = (Vector3.Dot(verts[i], axis) - minProj) / len;
            float perp = (verts[i] - axis * Vector3.Dot(verts[i], axis)).magnitude;
            if (t < 0.22f) { nearMinSpread += perp; minCount++; }
            else if (t > 0.78f) { nearMaxSpread += perp; maxCount++; }
        }
        float avgMin = minCount > 0 ? nearMinSpread / minCount : 0f;
        float avgMax = maxCount > 0 ? nearMaxSpread / maxCount : 0f;

        tipAxis = isSword
            ? ((avgMax <= avgMin) ? axis : -axis)
            : ((avgMax >= avgMin) ? axis : -axis);

        int second = (longest == 0) ? (size.y >= size.z ? 1 : 2)
                   : (longest == 1) ? (size.x >= size.z ? 0 : 2)
                   : (size.x >= size.y ? 0 : 1);
        edgeAxis = second == 0 ? Vector3.right : (second == 1 ? Vector3.up : Vector3.forward);
    }

    private static void CleanBrokenAudioAndParticles(GameObject root, StringBuilder sb)
    {
        foreach (var src in root.GetComponentsInChildren<AudioSource>(true))
        {
            var so = new SerializedObject(src);
            bool dirty = false;
            foreach (string propName in new[] { "m_Resource", "m_audioClip" })
            {
                var p = so.FindProperty(propName);
                if (p != null && p.objectReferenceValue == null && p.objectReferenceInstanceIDValue != 0)
                {
                    p.objectReferenceValue = null;
                    dirty = true;
                }
            }
            if (dirty) { so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(src); }
        }

        foreach (var psr in root.GetComponentsInChildren<ParticleSystemRenderer>(true))
        {
            var so = new SerializedObject(psr);
            bool dirty = false;
            var it = so.GetIterator();
            bool enter = true;
            while (it.Next(enter))
            {
                enter = true;
                if (it.propertyType == SerializedPropertyType.ObjectReference &&
                    it.objectReferenceValue == null &&
                    it.objectReferenceInstanceIDValue != 0)
                {
                    it.objectReferenceValue = null;
                    dirty = true;
                }
            }
            if (dirty) { so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(psr); }
        }
    }

    private static void CountMissingInHierarchy(GameObject root, ref int missingScripts, ref int missingRefs, StringBuilder sb, string context)
    {
        foreach (var tf in root.GetComponentsInChildren<Transform>(true))
        {
            int ms = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tf.gameObject);
            if (ms > 0)
            {
                missingScripts += ms;
                sb.AppendLine($"  [MISSING SCRIPT] {context} :: {GetFullPath(tf)} ({ms})");
            }
            foreach (var comp in tf.GetComponents<Component>())
            {
                if (comp == null) continue;
                var so = new SerializedObject(comp);
                var it = so.GetIterator();
                bool enter = true;
                while (it.Next(enter))
                {
                    enter = true;
                    if (it.propertyType == SerializedPropertyType.ObjectReference &&
                        it.objectReferenceValue == null &&
                        it.objectReferenceInstanceIDValue != 0)
                    {
                        missingRefs++;
                        if (missingRefs <= 25)
                            sb.AppendLine($"  [MISSING REF] {context} :: {GetFullPath(tf)} -> {comp.GetType().Name}.{it.propertyPath}");
                    }
                }
            }
        }
    }

    private sealed class RefRecord
    {
        public Component host;
        public string propertyPath;
        public string relativePath;
        public Type targetType;
        public string targetName;
    }

    private static List<RefRecord> CaptureExternalReferences(GameObject playerRoot, Transform oldVisual)
    {
        var list = new List<RefRecord>();
        foreach (var comp in playerRoot.GetComponentsInChildren<Component>(true))
        {
            if (comp == null || comp.transform.IsChildOf(oldVisual)) continue;
            var so = new SerializedObject(comp);
            var it = so.GetIterator();
            bool enter = true;
            while (it.Next(enter))
            {
                enter = true;
                if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                UnityEngine.Object obj = it.objectReferenceValue;
                if (obj == null) continue;
                Transform targetTf = obj is GameObject go ? go.transform : (obj is Component c ? c.transform : null);
                if (targetTf != null && targetTf.IsChildOf(oldVisual))
                {
                    list.Add(new RefRecord
                    {
                        host = comp,
                        propertyPath = it.propertyPath,
                        relativePath = GetRelativePath(oldVisual, targetTf),
                        targetType = obj.GetType(),
                        targetName = targetTf.name
                    });
                }
            }
        }
        return list;
    }

    private static int RestoreExternalReferences(List<RefRecord> records, Transform newVisual, StringBuilder sb)
    {
        int restored = 0;
        var grouped = new Dictionary<Component, List<RefRecord>>();
        foreach (var r in records)
        {
            if (!grouped.TryGetValue(r.host, out var l)) { l = new List<RefRecord>(); grouped[r.host] = l; }
            l.Add(r);
        }

        foreach (var kv in grouped)
        {
            var so = new SerializedObject(kv.Key);
            bool dirty = false;
            foreach (var r in kv.Value)
            {
                Transform match = string.IsNullOrEmpty(r.relativePath)
                    ? newVisual
                    : newVisual.Find(r.relativePath) ?? FindChildRecursive(newVisual, r.targetName);
                if (match == null) continue;

                UnityEngine.Object resolved = r.targetType == typeof(GameObject)
                    ? (UnityEngine.Object)match.gameObject
                    : (r.targetType == typeof(Transform) ? (UnityEngine.Object)match : match.GetComponent(r.targetType));

                var prop = so.FindProperty(r.propertyPath);
                if (prop != null && resolved != null)
                {
                    prop.objectReferenceValue = resolved;
                    dirty = true;
                    restored++;
                }
            }
            if (dirty) { so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(kv.Key); }
        }
        return restored;
    }

    private static void BindArmorVisuals(PlayerArmorVisuals armor, Transform visualRoot)
    {
        var so = new SerializedObject(armor);
        AssignSmr(so, "bodyRenderer", FindChildRecursive(visualRoot, "Cube"));
        AssignSmr(so, "helmet", FindChildRecursive(visualRoot, "Helmet"));
        AssignSmr(so, "pants", FindChildRecursive(visualRoot, "Pants"));
        AssignSmr(so, "torso", FindChildRecursive(visualRoot, "Torso"));
        AssignSmr(so, "boots", FindChildRecursive(visualRoot, "Shoes") ?? FindChildRecursive(visualRoot, "Boots"));
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(armor);
    }

    private static void AssignSmr(SerializedObject so, string propName, Transform tf)
    {
        var p = so.FindProperty(propName);
        if (p != null && tf != null) p.objectReferenceValue = tf.GetComponent<SkinnedMeshRenderer>();
    }

    private static void SetVec3(SerializedObject so, string propName, Vector3 val)
    {
        var p = so.FindProperty(propName);
        if (p != null) p.vector3Value = val;
    }

    private static Avatar LoadAvatarFromAsset(string assetPath)
    {
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            if (obj is Avatar av) return av;
        return null;
    }

    private static Transform FindChildRecursive(Transform parent, string name)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform c = parent.GetChild(i);
            if (c.name == name) return c;
            Transform nested = FindChildRecursive(c, name);
            if (nested != null) return nested;
        }
        return null;
    }

    private static string GetRelativePath(Transform root, Transform target)
    {
        if (target == root) return string.Empty;
        var parts = new Stack<string>();
        Transform cur = target;
        while (cur != null && cur != root) { parts.Push(cur.name); cur = cur.parent; }
        return string.Join("/", parts);
    }

    private static string GetFullPath(Transform t)
    {
        var parts = new Stack<string>();
        while (t != null) { parts.Push(t.name); t = t.parent; }
        return string.Join("/", parts);
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
    }
}
#endif
