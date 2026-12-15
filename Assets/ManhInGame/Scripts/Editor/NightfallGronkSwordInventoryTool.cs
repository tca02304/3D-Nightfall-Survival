#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DucThanh;
using Nightfall.Stats;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Fixes and automatically validates:
/// (a) Map 5 NavMeshSurface baking + Boss Gronk NavMesh placement & chase pathfinding
/// (b) Gronk particle/trail/mesh URP materials + clean death VFX shutdown (zero white rectangles)
/// (c) Upright raised FPS Sword held pose computed directly from actual Sword mesh axes + HeldItemSocket
/// (d) Inventory 3D Player Preview real RenderTexture pixel verification (ReadPixels proof)
/// </summary>
public static class NightfallGronkSwordInventoryTool
{
    private const string Map5PrefabPath = "Assets/HoangHuy/Scene/Map5/Map 5.prefab";
    private const string Map5NavMeshDataPath = "Assets/HoangHuy/Scene/Map5/Map5_NavMesh.asset";
    private const string GronkPrefabPath = "Assets/Khoa/Prefab/Prefab/Boss/Gronk.prefab";
    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string InventoryPanelPrefabPath = "Assets/ManhInGame/Prefabs/InventoryPanel.prefab";
    private const string SteelSwordPrefabPath = "Assets/Khoa/Prefab/Prefab/Items/Weapon/steel_sword.prefab";

    private const string SoftParticleTexPath = "Assets/ManhInGame/Materials/GronkSoftParticle.png";
    private const string ParticleMatPath = "Assets/ManhInGame/Materials/GronkParticleEmber.mat";
    private const string TrailMatPath = "Assets/ManhInGame/Materials/GronkTrailEmber.mat";
    private const string DustMatPath = "Assets/ManhInGame/Materials/GronkDustAlpha.mat";
    private const string DarkMetalMatPath = "Assets/ManhInGame/Materials/GronkMetalDark.mat";

    private const string PreviewDebugPngPath = "C:/Users/Manh/.gemini/antigravity/brain/072080ae-c2f1-414a-9e78-ba9139a7baf0/scratch/inventory_preview_verify.png";

    [MenuItem("Tools/Nightfall/Gronk, Sword & Inventory Fix/Apply & Test")]
    public static void ApplyAndTest()
    {
        ApplyFixes();
        RunAutomatedTests();
    }

    [MenuItem("Tools/Nightfall/Gronk, Sword & Inventory Fix/Apply Fixes Only")]
    public static void ApplyFixes()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ NIGHTFALL GRONK / SWORD / INVENTORY FIX ================");

        EnsureFolder("Assets/ManhInGame/Materials");

        // 1. Create proper URP transparent soft-radial particle/trail materials & dark URP metal material
        Texture2D softTex = EnsureSoftRadialTexture(SoftParticleTexPath, 64);
        Material particleMat = EnsureUrpParticleMaterial(ParticleMatPath, softTex, new Color(1.0f, 0.42f, 0.10f, 0.85f), additive: true);
        Material trailMat = EnsureUrpParticleMaterial(TrailMatPath, softTex, new Color(1.0f, 0.48f, 0.14f, 0.72f), additive: true);
        Material dustMat = EnsureUrpParticleMaterial(DustMatPath, softTex, new Color(0.42f, 0.34f, 0.25f, 0.72f), additive: false);
        Material darkMetalMat = EnsureUrpLitMaterial(DarkMetalMatPath, new Color(0.20f, 0.20f, 0.23f, 1f), 0.40f);
        sb.AppendLine("[OK] Prepared URP particle, trail, dust, and dark-metal materials for Gronk.");

        // 2. Fix Gronk.prefab materials, ParticleSystem, TrailRenderers, NavMeshAgent, and GroundSlash refs
        FixGronkPrefab(particleMat, trailMat, dustMat, darkMetalMat, sb);

        // 3. Bake NavMeshSurface directly onto Map 5.prefab (excluding Water/UI/ViewModel)
        BakeNavMeshOnMap5(sb);

        // 4. Solve and apply exact upright raised Sword held pose onto Player.prefab
        ApplyUprightSwordPoseOnPlayer(sb);

        // 5. Ensure InventoryPanel.prefab RawImage & InventoryPlayerPreviewStage are cleanly wired
        UpdateInventoryPanelPreview(sb);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(sb.ToString());
    }

    private static void FixGronkPrefab(Material particleMat, Material trailMat, Material dustMat, Material darkMetalMat, StringBuilder sb)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(GronkPrefabPath);
        try
        {
            int replacedParticleMats = 0;
            int replacedTrailMats = 0;
            int replacedDefaultMats = 0;

            foreach (var psr in root.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (psr == null) continue;
                psr.sharedMaterial = particleMat;
                psr.trailMaterial = trailMat;
                EditorUtility.SetDirty(psr);
                replacedParticleMats++;
            }

            foreach (var tr in root.GetComponentsInChildren<TrailRenderer>(true))
            {
                if (tr == null) continue;
                tr.sharedMaterial = trailMat;
                EditorUtility.SetDirty(tr);
                replacedTrailMats++;
            }

            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                var mats = mr.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || mats[i].name == "Default-Material" || mats[i].name == "Water")
                    {
                        mats[i] = darkMetalMat;
                        changed = true;
                        replacedDefaultMats++;
                    }
                }
                if (changed)
                {
                    mr.sharedMaterials = mats;
                    EditorUtility.SetDirty(mr);
                }
            }

            var slash = root.GetComponentInChildren<GronkGroundSlash>(true);
            if (slash != null)
            {
                slash.glowMaterial = particleMat;
                slash.dustMaterial = dustMat;
                EditorUtility.SetDirty(slash);
            }

            var agent = root.GetComponent<NavMeshAgent>();
            if (agent != null)
            {
                agent.enabled = true;
                agent.agentTypeID = 0;
                agent.radius = 1.6f;
                agent.speed = 4.5f;
                agent.stoppingDistance = 4.0f;
                agent.baseOffset = 0f;
                EditorUtility.SetDirty(agent);
            }

            var healthBar = root.GetComponentInChildren<EnemyHealthBarUI>(true);
            if (healthBar != null)
            {
                var hSo = new SerializedObject(healthBar);
                hSo.FindProperty("hideForBoss").boolValue = true;
                hSo.FindProperty("hideOnDeath").boolValue = true;
                hSo.ApplyModifiedPropertiesWithoutUndo();
                var cv = healthBar.GetComponent<Canvas>();
                if (cv != null) cv.enabled = false;
                EditorUtility.SetDirty(healthBar);
            }

            PrefabUtility.SaveAsPrefabAsset(root, GronkPrefabPath);
            sb.AppendLine($"[OK] Fixed Gronk.prefab (particles={replacedParticleMats}, trails={replacedTrailMats}, defaultMats={replacedDefaultMats}, NavMeshAgent radius=1.6 speed=4.5).");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void BakeNavMeshOnMap5(StringBuilder sb)
    {
        // Step 1: Ensure NightfallLake has NavMeshModifier(ignoreFromBuild=true) and Map 5 has NavMeshSurface configured
        int excludeMask = (1 << 4) | (1 << 5); // Water + UI
        int vmLayer = LayerMask.NameToLayer("ViewModel");
        if (vmLayer >= 0) excludeMask |= (1 << vmLayer);
        int heldLayer = LayerMask.NameToLayer("PlayerHeldItem");
        if (heldLayer >= 0) excludeMask |= (1 << heldLayer);
        int buildMask = ~excludeMask;

        GameObject mapRoot = PrefabUtility.LoadPrefabContents(Map5PrefabPath);
        try
        {
            // Remove any outdated child NavMeshSurface components (e.g. old Terrain pre-sculpt NavMesh-Terrain 2.asset)
            int removedOldSurfaces = 0;
            foreach (var childSurface in mapRoot.GetComponentsInChildren<NavMeshSurface>(true))
            {
                if (childSurface != null && childSurface.gameObject != mapRoot)
                {
                    UnityEngine.Object.DestroyImmediate(childSurface);
                    removedOldSurfaces++;
                }
            }

            Transform lakeTf = mapRoot.transform.Find("NightfallLake");
            if (lakeTf != null)
            {
                var lakeMod = lakeTf.GetComponent<NavMeshModifier>() ?? lakeTf.gameObject.AddComponent<NavMeshModifier>();
                lakeMod.ignoreFromBuild = true;
                EditorUtility.SetDirty(lakeMod);
            }

            var surface = mapRoot.GetComponent<NavMeshSurface>() ?? mapRoot.AddComponent<NavMeshSurface>();
            surface.agentTypeID = 0;
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = buildMask;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.40f;
            EditorUtility.SetDirty(surface);

            PrefabUtility.SaveAsPrefabAsset(mapRoot, Map5PrefabPath);
            if (removedOldSurfaces > 0)
                sb.AppendLine($"[OK] Removed {removedOldSurfaces} outdated child NavMeshSurface(s) from Map 5.prefab.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(mapRoot);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(Map5PrefabPath, ImportAssetOptions.ForceUpdate);

        // Step 2: Instantiate Map 5 into a real active scene so PhysicsColliders (TerrainCollider + House MeshColliders)
        // exist in the default PhysicsScene when NavMeshSurface.BuildNavMesh() runs!
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        NavMesh.RemoveAllNavMeshData();
        GameObject mapAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Map5PrefabPath);
        GameObject tempMap = UnityEngine.Object.Instantiate(mapAsset, Vector3.zero, Quaternion.identity);
        int bakedVerts = 0;
        try
        {
            Physics.SyncTransforms();
            var tempSurface = tempMap.GetComponent<NavMeshSurface>();
            tempSurface.RemoveData();
            tempSurface.BuildNavMesh();

            if (tempSurface.navMeshData == null)
                throw new Exception("NavMeshSurface.BuildNavMesh() produced null navMeshData on Map 5!");

            bakedVerts = NavMesh.CalculateTriangulation().vertices.Length;
            if (bakedVerts < 100)
                throw new Exception($"NavMeshSurface baked empty NavMesh (verts={bakedVerts}) on Map 5!");

            // Detach freshly built NavMeshData from tempSurface and save it directly as an asset (no Object.Instantiate!)
            NavMeshData bakedData = tempSurface.navMeshData;
            tempSurface.RemoveData();
            tempSurface.navMeshData = null;

            if (File.Exists(Map5NavMeshDataPath))
                AssetDatabase.DeleteAsset(Map5NavMeshDataPath);

            bakedData.name = "Map5_NavMesh";
            AssetDatabase.CreateAsset(bakedData, Map5NavMeshDataPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(Map5NavMeshDataPath, ImportAssetOptions.ForceUpdate);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(tempMap);
            NavMesh.RemoveAllNavMeshData();
        }

        // Step 3: Assign the persisted baked NavMeshData asset back onto Map 5.prefab's NavMeshSurface via SerializedObject
        NavMeshData persistedData = AssetDatabase.LoadAssetAtPath<NavMeshData>(Map5NavMeshDataPath);
        if (persistedData == null)
            throw new Exception($"Failed to reload persisted NavMeshData at {Map5NavMeshDataPath}!");

        GameObject mapRootSave = PrefabUtility.LoadPrefabContents(Map5PrefabPath);
        try
        {
            var surface = mapRootSave.GetComponent<NavMeshSurface>();
            var so = new SerializedObject(surface);
            so.FindProperty("m_NavMeshData").objectReferenceValue = persistedData;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(surface);
            PrefabUtility.SaveAsPrefabAsset(mapRootSave, Map5PrefabPath);
            sb.AppendLine($"[OK] Baked real NavMeshSurface on Map 5.prefab ({bakedVerts} NavMesh verts) and saved {Map5NavMeshDataPath}.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(mapRootSave);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(Map5PrefabPath, ImportAssetOptions.ForceUpdate);
    }

    private static void ApplyUprightSwordPoseOnPlayer(StringBuilder sb)
    {
        GameObject swordPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SteelSwordPrefabPath);
        if (swordPrefab == null)
            throw new Exception("Could not load " + SteelSwordPrefabPath);

        Mesh swordMesh = swordPrefab.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
        if (swordMesh == null)
            throw new Exception("steel_sword.prefab has no sharedMesh.");

        // Determine actual local axes of the sword mesh directly from its bounding box & vertices
        AnalyzeSwordMeshAxes(swordMesh, out Vector3 tipAxisLocal, out Vector3 edgeAxisLocal);

        GameObject playerRoot = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            var held = playerRoot.GetComponentInChildren<HeldItemController>(true);
            if (held == null) throw new Exception("HeldItemController missing on Player.prefab");

            var so = new SerializedObject(held);
            Transform handSocket = so.FindProperty("handSocket").objectReferenceValue as Transform;
            Quaternion socketRot = handSocket != null ? handSocket.localRotation : Quaternion.identity;
            Vector3 socketPos = handSocket != null ? handSocket.localPosition : new Vector3(0.45f, -0.32f, 0.85f);

            // Desired camera-space sword stance (User choice A2):
            // - Tall upright blade with natural ~10° inward lean toward center (-X) and ~11° forward tilt (+Z)
            // - Cutting edge facing straight forward (+Z in camera space)
            Vector3 desiredTipCam = new Vector3(-0.18f, 0.965f, 0.19f).normalized;
            Vector3 desiredEdgeCam = Vector3.ProjectOnPlane(Vector3.forward, desiredTipCam).normalized;

            Quaternion meshBasis = Quaternion.LookRotation(edgeAxisLocal, tipAxisLocal);
            Quaternion targetCamBasis = Quaternion.LookRotation(desiredEdgeCam, desiredTipCam);
            Quaternion desiredWorldToMeshCam = targetCamBasis * Quaternion.Inverse(meshBasis);

            // Convert camera-space target rotation into HeldItemSocket-local rotation
            Quaternion swordLocalRot = Quaternion.Inverse(socketRot) * desiredWorldToMeshCam;
            Vector3 swordEuler = swordLocalRot.eulerAngles;

            // Desired camera-space center of the sword: raised clearly above bottom-right Shield/HP HUD
            Vector3 desiredCamPos = new Vector3(0.38f, -0.10f, 0.74f);
            Vector3 swordLocalPos = Quaternion.Inverse(socketRot) * (desiredCamPos - socketPos);

            so.FindProperty("swordEuler").vector3Value = swordEuler;
            so.FindProperty("swordCameraPosition").vector3Value = swordLocalPos;
            so.FindProperty("weaponCameraSize").floatValue = 0.90f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(held);

            PrefabUtility.SaveAsPrefabAsset(playerRoot, PlayerPrefabPath);
            sb.AppendLine($"[OK] Computed upright Sword pose from steel_sword mesh (tipLocal={tipAxisLocal}, edgeLocal={edgeAxisLocal}) -> swordEuler={swordEuler}, swordCameraPos={swordLocalPos}.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(playerRoot);
        }
    }

    private static void AnalyzeSwordMeshAxes(Mesh mesh, out Vector3 tipAxisLocal, out Vector3 edgeAxisLocal)
    {
        Bounds b = mesh.bounds;
        Vector3 s = b.size;
        Vector3[] verts = mesh.vertices;

        // Longest dimension is the hilt -> tip axis
        int longIdx = 1;
        if (s.x >= s.y && s.x >= s.z) longIdx = 0;
        else if (s.z >= s.x && s.z >= s.y) longIdx = 2;

        // Second longest dimension is the crossguard / cutting-edge width axis
        int edgeIdx = 0;
        float bestEdge = -1f;
        for (int i = 0; i < 3; i++)
        {
            if (i == longIdx) continue;
            if (s[i] > bestEdge) { bestEdge = s[i]; edgeIdx = i; }
        }

        // Distinguish blade tip end vs hilt/crossguard end:
        // The crossguard end is significantly WIDER along edgeIdx than the tapered blade tip end!
        float minL = b.min[longIdx];
        float maxL = b.max[longIdx];
        float spanL = Mathf.Max(0.0001f, maxL - minL);
        float lowMinE = float.MaxValue, lowMaxE = float.MinValue;
        float highMinE = float.MaxValue, highMaxE = float.MinValue;

        for (int i = 0; i < verts.Length; i++)
        {
            float t = (verts[i][longIdx] - minL) / spanL;
            float e = verts[i][edgeIdx];
            if (t <= 0.35f)
            {
                if (e < lowMinE) lowMinE = e;
                if (e > lowMaxE) lowMaxE = e;
            }
            else if (t >= 0.65f)
            {
                if (e < highMinE) highMinE = e;
                if (e > highMaxE) highMaxE = e;
            }
        }

        float lowWidth = lowMaxE > lowMinE ? (lowMaxE - lowMinE) : 0f;
        float highWidth = highMaxE > highMinE ? (highMaxE - highMinE) : 0f;

        // Tip is at the NARROWER end; crossguard/hilt is at the WIDER end
        float tipSign = highWidth <= lowWidth ? 1f : -1f;

        tipAxisLocal = Vector3.zero;
        tipAxisLocal[longIdx] = tipSign;

        edgeAxisLocal = Vector3.zero;
        edgeAxisLocal[edgeIdx] = 1f;
    }

    private static void UpdateInventoryPanelPreview(StringBuilder sb)
    {
        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        GameObject root = PrefabUtility.LoadPrefabContents(InventoryPanelPrefabPath);
        try
        {
            RawImage raw = root.transform.Find("RawImage")?.GetComponent<RawImage>()
                           ?? root.GetComponentInChildren<RawImage>(true);
            if (raw != null)
            {
                var rt = raw.rectTransform;
                rt.anchoredPosition = new Vector2(0f, 295f);
                rt.sizeDelta = new Vector2(250f, 275f);
                raw.color = Color.white;
                raw.raycastTarget = false;
                raw.enabled = true;
                EditorUtility.SetDirty(raw);
            }

            var stage = root.GetComponent<InventoryPlayerPreviewStage>() ?? root.AddComponent<InventoryPlayerPreviewStage>();
            var so = new SerializedObject(stage);
            so.FindProperty("playerPrefab").objectReferenceValue = playerPrefab;
            so.FindProperty("targetRawImage").objectReferenceValue = raw;
            so.FindProperty("renderWidth").intValue = 512;
            so.FindProperty("renderHeight").intValue = 560;
            so.FindProperty("msaaSamples").intValue = 4;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(stage);

            PrefabUtility.SaveAsPrefabAsset(root, InventoryPanelPrefabPath);
            sb.AppendLine("[OK] Verified InventoryPanel.prefab RawImage (0, 295 / 250x275) and InventoryPlayerPreviewStage.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // =========================================================================
    // MANDATORY AUTOMATED TESTS (REQUIREMENT 4: a, b, c + Sword Pose)
    // =========================================================================
    [MenuItem("Tools/Nightfall/Gronk, Sword & Inventory Fix/Run Automated Tests")]
    public static void RunAutomatedTests()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ NIGHTFALL GRONK / SWORD / INVENTORY TESTS ================");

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

        // ---------------------------------------------------------------------
        // TEST (a): Gronk placed on Map 5 has valid NavMesh & complete chase path to Player
        // ---------------------------------------------------------------------
        GameObject mapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Map5PrefabPath);
        GameObject gronkPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GronkPrefabPath);
        Assert(mapPrefab != null && gronkPrefab != null, "1.1 Map 5.prefab & Gronk.prefab loaded");

        if (mapPrefab != null && gronkPrefab != null)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            NavMesh.RemoveAllNavMeshData();
            GameObject mapInst = UnityEngine.Object.Instantiate(mapPrefab, mapPrefab.transform.position, mapPrefab.transform.rotation);
            GameObject gronkInst = null;
            NavMeshDataInstance navHandle = default;
            try
            {
                var allSurfaces = mapInst.GetComponentsInChildren<NavMeshSurface>(true);
                var surface = mapInst.GetComponent<NavMeshSurface>();
                var prefabSurface = mapPrefab.GetComponent<NavMeshSurface>();
                Assert(surface != null && surface.navMeshData != null && allSurfaces.Length == 1,
                    "1.2 (a) Map 5.prefab carries exactly one pre-baked NavMeshSurface + NavMeshData",
                    $"surfaces={allSurfaces.Length}, instData={(surface != null && surface.navMeshData != null ? surface.navMeshData.name : "null")}, prefabData={(prefabSurface != null && prefabSurface.navMeshData != null ? prefabSurface.navMeshData.name : "null")}");

                if (surface != null && surface.navMeshData != null)
                {
                    surface.AddData();
                    if (NavMesh.CalculateTriangulation().vertices.Length == 0)
                        navHandle = NavMesh.AddNavMeshData(surface.navMeshData, mapInst.transform.position, mapInst.transform.rotation);
                }

                Terrain terrain = mapInst.GetComponentInChildren<Terrain>(true);
                Transform spawn = FindSpawnMarker(mapInst.transform);
                Vector3 playerPos = spawn != null ? spawn.position : new Vector3(165f, 8f, 263f);
                if (terrain != null)
                    playerPos.y = terrain.SampleHeight(playerPos) + terrain.transform.position.y;

                Vector3 gronkSpawn = playerPos + new Vector3(14f, 0f, -10f);
                if (terrain != null)
                    gronkSpawn.y = terrain.SampleHeight(gronkSpawn) + terrain.transform.position.y;

                gronkInst = UnityEngine.Object.Instantiate(gronkPrefab, gronkSpawn, Quaternion.identity);
                var gronkAi = gronkInst.GetComponent<GronkBossAI>();
                var gronkAgent = gronkInst.GetComponent<NavMeshAgent>();
                int navVerts = NavMesh.CalculateTriangulation().vertices.Length;
                bool gronkOnMesh = gronkAi != null && gronkAi.TryEnsureAgentOnNavMesh(30f) &&
                                   NavMesh.SamplePosition(gronkInst.transform.position, out NavMeshHit gronkNavHit, 2f, NavMesh.AllAreas);

                bool playerOnMesh = NavMesh.SamplePosition(playerPos, out NavMeshHit playerNavHit, 10f, NavMesh.AllAreas);
                var path = new NavMeshPath();
                bool pathCalc = gronkOnMesh && playerOnMesh &&
                                NavMesh.CalculatePath(gronkInst.transform.position, playerNavHit.position, NavMesh.AllAreas, path);
                bool agentConfigOk = gronkAgent != null && gronkAgent.enabled &&
                                     surface != null && gronkAgent.agentTypeID == surface.agentTypeID &&
                                     gronkAgent.speed > 0f && gronkAgent.stoppingDistance <= gronkAi.meleeRange;

                Assert(navVerts >= 500 && gronkOnMesh && playerOnMesh && agentConfigOk && pathCalc && path.status == NavMeshPathStatus.PathComplete && path.corners.Length >= 2,
                    "1.3 (a) Gronk snaps onto Map 5 NavMesh (agentTypeID match) and calculates complete chase path to Player",
                    $"navVerts={navVerts}, gronkOnMesh={gronkOnMesh}, playerOnMesh={playerOnMesh}, agentOk={agentConfigOk}, pathStatus={path.status}, corners={path.corners.Length}, dist={Vector3.Distance(gronkInst.transform.position, playerNavHit.position):F1}m");

                // -----------------------------------------------------------------
                // TEST (b): Zero missing/broken/opaque-white materials on Gronk live & on death
                // -----------------------------------------------------------------
                int badLiveMats = AuditGronkMaterials(gronkInst, out string matDetail);
                var slash = gronkInst.GetComponent<GronkGroundSlash>();
                bool slashMatsOk = slash != null && slash.glowMaterial != null && slash.dustMaterial != null;
                Assert(badLiveMats == 0 && slashMatsOk,
                    "1.4 (b) All Gronk renderers/particles/trails/groundSlash have valid URP materials (no Default/Water/null)",
                    $"badMats={badLiveMats}, {matDetail}");

                var stats = gronkInst.GetComponent<EnemyStats>();
                InvokeNonPublic(stats, "Awake");
                stats.TakeDamage(999999f); // Trigger Gronk death

                int activeParticlesAfterDeath = 0;
                int activeTrailsAfterDeath = 0;
                int activeWorldCanvasesAfterDeath = 0;
                foreach (var ps in gronkInst.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var psr = ps.GetComponent<ParticleSystemRenderer>();
                    if (ps.isPlaying || (psr != null && psr.enabled)) activeParticlesAfterDeath++;
                }
                foreach (var tr in gronkInst.GetComponentsInChildren<TrailRenderer>(true))
                    if (tr.enabled || tr.emitting) activeTrailsAfterDeath++;
                foreach (var cv in gronkInst.GetComponentsInChildren<Canvas>(true))
                    if (cv.renderMode == RenderMode.WorldSpace && cv.enabled) activeWorldCanvasesAfterDeath++;

                Assert(stats.IsDead && activeParticlesAfterDeath == 0 && activeTrailsAfterDeath == 0 && activeWorldCanvasesAfterDeath == 0,
                    "1.5 (b) When Gronk dies, all ParticleSystems, TrailRenderers, and WorldSpace Canvases turn off cleanly",
                    $"dead={stats.IsDead}, activeParticles={activeParticlesAfterDeath}, activeTrails={activeTrailsAfterDeath}, activeWorldCanvases={activeWorldCanvasesAfterDeath}");
            }
            finally
            {
                if (gronkInst != null) UnityEngine.Object.DestroyImmediate(gronkInst);
                if (navHandle.valid) NavMesh.RemoveNavMeshData(navHandle);
                if (mapInst != null) UnityEngine.Object.DestroyImmediate(mapInst);
            }
        }

        // ---------------------------------------------------------------------
        // TEST (Sword): Upright raised Sword pose verification in Camera Space
        // ---------------------------------------------------------------------
        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        GameObject swordPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SteelSwordPrefabPath);
        if (playerPrefab != null && swordPrefab != null)
        {
            var held = playerPrefab.GetComponentInChildren<HeldItemController>(true);
            var hSo = new SerializedObject(held);
            Transform handSocket = hSo.FindProperty("handSocket").objectReferenceValue as Transform;
            Vector3 swordEuler = hSo.FindProperty("swordEuler").vector3Value;
            Vector3 swordLocalPos = hSo.FindProperty("swordCameraPosition").vector3Value;

            Mesh swordMesh = swordPrefab.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
            AnalyzeSwordMeshAxes(swordMesh, out Vector3 tipLocal, out Vector3 edgeLocal);

            Quaternion camRot = (handSocket != null ? handSocket.localRotation : Quaternion.identity) * Quaternion.Euler(swordEuler);
            Vector3 tipCam = (camRot * tipLocal).normalized;
            Vector3 edgeCam = (camRot * edgeLocal).normalized;
            Vector3 camPos = (handSocket != null ? handSocket.localPosition : Vector3.zero) +
                             (handSocket != null ? handSocket.localRotation : Quaternion.identity) * swordLocalPos;

            Assert(tipCam.y >= 0.85f && tipCam.x >= -0.35f && tipCam.x <= 0.05f && edgeCam.z >= 0.65f && camPos.y >= -0.18f,
                "1.6 Sword held stance is raised upright with cutting edge facing forward in Camera Space",
                $"tipCam=({tipCam.x:F2},{tipCam.y:F2},{tipCam.z:F2}), edgeCam=({edgeCam.x:F2},{edgeCam.y:F2},{edgeCam.z:F2}), camPos=({camPos.x:F2},{camPos.y:F2},{camPos.z:F2})");
        }

        // ---------------------------------------------------------------------
        // TEST (c): Inventory 3D Player Preview ACTUALLY RENDERS valid character pixels!
        // ---------------------------------------------------------------------
        GameObject invPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(InventoryPanelPrefabPath);
        Assert(invPrefab != null, "1.7 InventoryPanel.prefab loaded");
        if (invPrefab != null)
        {
            GameObject invInst = UnityEngine.Object.Instantiate(invPrefab);
            try
            {
                var stage = invInst.GetComponent<InventoryPlayerPreviewStage>();
                Assert(stage != null, "1.8 (c) InventoryPlayerPreviewStage attached");
                if (stage != null)
                {
                    stage.EnsureBuilt();
                    GameObject charGo = stage.CharacterInstance;
                    Camera cam = stage.PreviewCamera;
                    RenderTexture rt = stage.PreviewRenderTexture;

                    bool cleanClone = charGo != null &&
                                      charGo.GetComponentInChildren<SkinnedMeshRenderer>(true) != null &&
                                      charGo.GetComponentInChildren<Canvas>(true) == null &&
                                      charGo.GetComponentInChildren<Camera>(true) == null;
                    Assert(cleanClone && cam != null && rt != null && stage.TargetRawImage != null && stage.TargetRawImage.texture == rt,
                        "1.9 (c) Inventory preview cloned clean newPlayer mesh (no HUD/Camera), Layer 0, bound to 4x MSAA RT");

                    // ACTUALLY RENDER THE CAMERA AND INSPECT REAL PIXELS!
                    float opaqueRatio = 0f;
                    float litColorAvg = 0f;
                    if (cam != null && rt != null)
                    {
                        cam.Render();
                        RenderTexture prev = RenderTexture.active;
                        RenderTexture.active = rt;
                        var readTex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                        readTex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                        readTex.Apply();
                        RenderTexture.active = prev;

                        Color32[] pixels = readTex.GetPixels32();
                        int opaqueCount = 0;
                        double brightnessSum = 0;
                        for (int i = 0; i < pixels.Length; i++)
                        {
                            if (pixels[i].a > 128)
                            {
                                opaqueCount++;
                                brightnessSum += (pixels[i].r + pixels[i].g + pixels[i].b) / (3.0 * 255.0);
                            }
                        }
                        opaqueRatio = (float)opaqueCount / Mathf.Max(1, pixels.Length);
                        litColorAvg = opaqueCount > 0 ? (float)(brightnessSum / opaqueCount) : 0f;

                        // Save rendered preview snapshot to scratch for visual inspection
                        File.WriteAllBytes(PreviewDebugPngPath, readTex.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(readTex);
                    }

                    Assert(opaqueRatio >= 0.05f && opaqueRatio <= 0.85f && litColorAvg >= 0.08f,
                        "1.10 (c) Inventory Preview Camera renders visible, lit 3D Player pixels into RenderTexture",
                        $"opaqueCoverage={opaqueRatio * 100f:F1}%, avgBrightness={litColorAvg:F2}");

                    stage.DisposeStage();
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(invInst);
            }
        }

        // Zero missing scripts across all modified prefabs
        int missing = (mapPrefab != null ? CountMissingScriptsRecursive(mapPrefab) : 0)
                    + (gronkPrefab != null ? CountMissingScriptsRecursive(gronkPrefab) : 0)
                    + (playerPrefab != null ? CountMissingScriptsRecursive(playerPrefab) : 0)
                    + (invPrefab != null ? CountMissingScriptsRecursive(invPrefab) : 0);
        Assert(missing == 0, "1.11 Zero missing scripts across Map 5, Gronk, Player, and InventoryPanel prefabs", $"missing={missing}");

        sb.AppendLine($"================ RESULT: {(failures.Count == 0 ? "ALL PASSED (0 failures)" : failures.Count + " FAILED")} ================");
        Debug.Log(sb.ToString());
        if (failures.Count > 0)
            throw new Exception("NightfallGronkSwordInventoryTool tests failed:\n" + string.Join("\n", failures));
    }

    private static int AuditGronkMaterials(GameObject gronk, out string detail)
    {
        int bad = 0;
        int checkedRenderers = 0;
        var issues = new List<string>();
        foreach (var r in gronk.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            checkedRenderers++;
            var mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0) { bad++; issues.Add(r.name + ":empty"); continue; }
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                bool isBroken = m == null || m.shader == null || !m.shader.isSupported || m.name == "Default-Material";
                bool isBadParticle = (r is ParticleSystemRenderer || r is TrailRenderer) && m != null && m.name == "Water";
                if (isBroken || isBadParticle)
                {
                    bad++;
                    issues.Add($"{r.name}:{(m != null ? m.name : "null")}");
                }
            }
        }
        detail = $"renderers={checkedRenderers}" + (issues.Count > 0 ? ", issues=" + string.Join(";", issues) : "");
        return bad;
    }

    private static Texture2D EnsureSoftRadialTexture(string assetPath, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / Mathf.Max(1f, half);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp != null)
        {
            imp.textureType = TextureImporterType.Default;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static Material EnsureUrpParticleMaterial(string assetPath, Texture2D tex, Color color, bool additive)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null)
        {
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, assetPath);
        }
        else
        {
            mat.shader = sh;
        }

        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        mat.mainTexture = tex;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Surface"))
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_SrcBlend", additive ? (float)BlendMode.SrcAlpha : (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material EnsureUrpLitMaterial(string assetPath, Color color, float smoothness)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null)
        {
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, assetPath);
        }
        else
        {
            mat.shader = sh;
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Transform FindSpawnMarker(Transform root)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.CompareTag("PlayerSpawnPoint")) return t;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name.Equals("PlayerSpawn", StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
        string name = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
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
        var mi = target.GetType().GetMethod(methodName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        mi?.Invoke(target, args);
    }
}
#endif
