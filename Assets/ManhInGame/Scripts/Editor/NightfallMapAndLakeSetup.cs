#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DucThanh;
using Nightfall.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Upgrades Map 5.prefab's Terrain with natural organic hills, 6 blended stylized PBR terrain layers
/// (meadow grass, forest floor, rocky dirt, cliff rock, sandy lakeshore, underwater lakebed),
/// clumped detail grass, and a scenic lake with custom URP water shader + WaterVolume depth trigger.
/// Strictly preserves PlayerSpawn safety (dry elevated meadow) and re-snaps static map objects to terrain.
/// </summary>
public static class NightfallMapAndLakeSetup
{
    private const string Map5PrefabPath = "Assets/HoangHuy/Scene/Map5/Map 5.prefab";
    private const string GameplayScenePath = "Assets/SceneGamePlay/GamePlay.unity";
    private const string DucThanhScenePath = "Assets/DucThanh/SceneDucThanh/SceneDucThanh.unity";
    private const string WaterShaderName = "Nightfall/URP/StylizedLakeWater";
    private const string WaterMaterialPath = "Assets/ManhInGame/Materials/NightfallLakeWater.mat";
    private const string WaterMeshPath = "Assets/ManhInGame/Meshes/NightfallLakeSurface.asset";
    private const string TerrainLayersDir = "Assets/ManhInGame/TerrainLayers";

    private const string TexBaseDir = "Assets/HoangHuy/Enviroment Can sua/Game Buffs/Free Stylized Textures/Textures";
    private const string PureDirtAlbedoPath = "Assets/Asset3D/Texture2D/Ground026_2K_Color.png";
    private const string PureDirtNormalPath = "Assets/Asset3D/Texture2D/Ground026_2K_Normal.png";
    private const string GrassBladeTexPath = "Assets/HoangHuy/Enviroment Can sua/StylizedGrass/Textures/grassblade.png";
    private const string GrassAltTexPath = "Assets/Asset3D/Texture2D/Grass.png";

    private const float BaseGroundHeightMeters = 8.0f;
    private const float WaterSurfaceHeightLocal = 6.75f;
    private const float LakeMaxDepthMeters = 3.35f; // Deepest center ~3.40m (3.35m below water surface)
    private const float LakeRadiusX = 26f;
    private const float LakeRadiusZ = 21f;

    [MenuItem("Tools/Nightfall/Map & Lake Upgrade/Apply To Map 5 & Validate")]
    public static void ApplyAndValidate()
    {
        ApplyToMap5();
        ValidateMap5();
    }

    [MenuItem("Tools/Nightfall/Map & Lake Upgrade/Apply To Map 5")]
    public static void ApplyToMap5()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ NIGHTFALL MAP 5 TERRAIN & LAKE UPGRADE ================");

        EnsureFolderExists("Assets/ManhInGame/Materials");
        EnsureFolderExists("Assets/ManhInGame/Meshes");
        EnsureFolderExists(TerrainLayersDir);

        // 1. Build 6 stylized PBR TerrainLayers from existing project textures
        TerrainLayer[] layers = CreateOrUpdateTerrainLayers(sb);

        // 2. Build URP Water Material and subdivided Lake Surface Mesh
        Material waterMat = CreateOrUpdateWaterMaterial(sb);
        Mesh lakeMesh = CreateOrUpdateSubdividedLakeMesh(sb);

        // 3. Load Map 5.prefab and upgrade Terrain + Lake + Re-snap markers
        GameObject mapRoot = PrefabUtility.LoadPrefabContents(Map5PrefabPath);
        if (mapRoot == null)
            throw new Exception("Could not load " + Map5PrefabPath);

        try
        {
            Terrain terrain = mapRoot.GetComponentInChildren<Terrain>(true);
            if (terrain == null || terrain.terrainData == null)
                throw new Exception("Map 5.prefab is missing Terrain or TerrainData.");

            TerrainData td = terrain.terrainData;
            Vector3 tPos = terrain.transform.position;
            Vector3 tSize = td.size;
            sb.AppendLine($"[INFO] Terrain '{terrain.name}' pos={tPos}, size={tSize}, heightmapRes={td.heightmapResolution}, alphamapRes={td.alphamapResolution}");

            // Ensure vertical terrain scale comfortably accommodates base ground + hills + deep lake
            if (tSize.y < 30f)
            {
                tSize.y = 60f;
                td.size = tSize;
                sb.AppendLine("[OK] Expanded TerrainData vertical size to 60m for rich relief.");
            }

            // Locate PlayerSpawn marker
            Transform spawnMarker = FindPlayerSpawnMarker(mapRoot.transform);
            Vector3 spawnWorld = spawnMarker != null
                ? spawnMarker.position
                : new Vector3(tPos.x + tSize.x * 0.5f, tPos.y, tPos.z + tSize.z * 0.5f);

            // Pick scenic lake center near central map, cleanly separated from PlayerSpawn and map edges
            Vector2 lakeCenterXZ = ResolveSafeLakeCenterXZ(tPos, tSize, new Vector2(spawnWorld.x, spawnWorld.z));
            sb.AppendLine($"[INFO] PlayerSpawn XZ=({spawnWorld.x:F1}, {spawnWorld.z:F1}) | LakeCenter XZ=({lakeCenterXZ.x:F1}, {lakeCenterXZ.y:F1})");

            // 4. Sculpt organic hills + flat walkable spawn plateau + smooth lake basin
            SculptTerrainHeightmap(td, tPos, new Vector2(spawnWorld.x, spawnWorld.z), lakeCenterXZ);
            sb.AppendLine("[OK] Sculpted organic terrain relief, safe spawn plateau, and natural lake basin.");

            // 4.5. Collect all houses/warehouses/structures, keep them dry outside the lake,
            // and gently level smooth foundation pads into TerrainData so zero corners float or bury floors.
            List<Transform> structures = CollectMapStructures(mapRoot.transform);
            List<Bounds> flattenedPads = LevelTerrainPadsUnderStructures(structures, terrain, td, lakeCenterXZ, sb);

            // 5. Assign 6 PBR TerrainLayers and paint earthy-dominant splatmap (~85% Forest_Ground + Rocky_Dirt, ~15% scattered grass)
            td.terrainLayers = layers;
            PaintMultiLayerSplatmap(td, tPos, lakeCenterXZ, flattenedPads);
            sb.AppendLine("[OK] Painted 6-layer earthy-dominant PBR splatmap (~85% Forest_Ground/Rocky_Dirt, ~15% scattered grass + shore/lakebed/cliffs).");

            // 6. Configure and paint sparse natural Detail Grass (zero underwater/cliff/inside-house grass)
            ConfigureAndPaintDetailGrass(terrain, td, tPos, new Vector2(spawnWorld.x, spawnWorld.z), lakeCenterXZ, flattenedPads, sb);

            // Sync TerrainCollider with modified TerrainData
            var tc = terrain.GetComponent<TerrainCollider>();
            if (tc != null)
            {
                tc.terrainData = null;
                tc.terrainData = td;
            }
            terrain.Flush();
            EditorUtility.SetDirty(td);

            // 7. Ground ALL houses/warehouses/structures cleanly onto leveled pads & ensure complete per-part Colliders
            GroundStructuresAndEnsureColliders(structures, terrain, sb);

            // 7.5. Re-snap PlayerSpawn and existing static ground props cleanly onto new terrain surface
            ResnapMapObjectsToTerrain(mapRoot.transform, terrain, lakeCenterXZ, sb);

            // 8. Build / refresh NightfallLake (WaterSurface mesh + WaterVolume trigger + Splash SFX)
            BuildOrReplaceLakeObject(mapRoot.transform, terrain, lakeCenterXZ, waterMat, lakeMesh, sb);

            PrefabUtility.SaveAsPrefabAsset(mapRoot, Map5PrefabPath);
            sb.AppendLine("[OK] Saved upgraded " + Map5PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(mapRoot);
        }

        // 9. Update DayNightController fastForwardKey -> KeyCode.M (hold), skipToNextDayKey -> KeyCode.N across gameplay scenes
        UpdateDayNightKeysInScene(GameplayScenePath, sb);
        UpdateDayNightKeysInScene(DucThanhScenePath, sb);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(sb.ToString());
    }

    private static Vector2 ResolveSafeLakeCenterXZ(Vector3 tPos, Vector3 tSize, Vector2 spawnXZ)
    {
        Vector2 mapCenter = new Vector2(tPos.x + tSize.x * 0.5f, tPos.z + tSize.z * 0.5f);
        Vector2 dir = mapCenter - spawnXZ;
        if (dir.sqrMagnitude < 100f)
            dir = new Vector2(0.84f, 0.54f);
        else
            dir.Normalize();

        // Place lake ~46m from PlayerSpawn so it's immediately discoverable & scenic without overlapping spawn.
        Vector2 candidate = spawnXZ + dir * 48f;
        float marginX = LakeRadiusX + 26f;
        float marginZ = LakeRadiusZ + 26f;
        candidate.x = Mathf.Clamp(candidate.x, tPos.x + marginX, tPos.x + tSize.x - marginX);
        candidate.y = Mathf.Clamp(candidate.y, tPos.z + marginZ, tPos.z + tSize.z - marginZ);

        // If clamping pushed candidate too close to spawn, mirror to opposite side of mapCenter.
        if (Vector2.Distance(candidate, spawnXZ) < LakeRadiusX + 18f)
        {
            candidate = spawnXZ - dir * 50f;
            candidate.x = Mathf.Clamp(candidate.x, tPos.x + marginX, tPos.x + tSize.x - marginX);
            candidate.y = Mathf.Clamp(candidate.y, tPos.z + marginZ, tPos.z + tSize.z - marginZ);
        }
        return candidate;
    }

    private static float OrganicLakeNormalizedRadius(Vector2 worldXZ, Vector2 lakeCenterXZ)
    {
        float dx = (worldXZ.x - lakeCenterXZ.x) / LakeRadiusX;
        float dz = (worldXZ.y - lakeCenterXZ.y) / LakeRadiusZ;
        float angle = Mathf.Atan2(dz, dx);
        // Subtle organic shoreline lobes so the lake feels natural rather than a geometric oval.
        float warp = 1f
            + 0.11f * Mathf.Sin(angle * 2f + 0.6f)
            + 0.07f * Mathf.Cos(angle * 3f - 1.1f)
            + 0.04f * Mathf.Sin(angle * 5f + 2.3f);
        return Mathf.Sqrt(dx * dx + dz * dz) / Mathf.Max(0.65f, warp);
    }

    private static void SculptTerrainHeightmap(TerrainData td, Vector3 tPos, Vector2 spawnXZ, Vector2 lakeCenterXZ)
    {
        int res = td.heightmapResolution;
        float[,] heights = new float[res, res];
        Vector3 size = td.size;

        for (int z = 0; z < res; z++)
        {
            float nz = (float)z / (res - 1);
            float wz = tPos.z + nz * size.z;

            for (int x = 0; x < res; x++)
            {
                float nx = (float)x / (res - 1);
                float wx = tPos.x + nx * size.x;
                Vector2 worldXZ = new Vector2(wx, wz);

                // Multi-octave organic hills
                float n1 = Mathf.PerlinNoise(wx * 0.0085f + 11.3f, wz * 0.0085f + 27.9f) - 0.5f;
                float n2 = Mathf.PerlinNoise(wx * 0.022f + 71.1f, wz * 0.022f + 43.7f) - 0.5f;
                float n3 = Mathf.PerlinNoise(wx * 0.055f + 131.5f, wz * 0.055f + 89.2f) - 0.5f;
                float rollingHills = n1 * 7.8f + n2 * 2.4f + n3 * 0.65f;

                // Gentle outer highland rim near map boundaries for natural framing
                float edgeDistX = Mathf.Min(nx, 1f - nx);
                float edgeDistZ = Mathf.Min(nz, 1f - nz);
                float edgeDist = Mathf.Min(edgeDistX, edgeDistZ);
                float rimFactor = 1f - SmoothStep(0.03f, 0.16f, edgeDist);
                float rimHeight = rimFactor * rimFactor * (9.5f + Mathf.PerlinNoise(wx * 0.018f, wz * 0.018f) * 6.5f);

                // Smooth walkable meadow plateau around PlayerSpawn
                float distSpawn = Vector2.Distance(worldXZ, spawnXZ);
                float spawnFlatMask = SmoothStep(10f, 28f, distSpawn);

                float landHeight = BaseGroundHeightMeters + (rollingHills * (0.18f + 0.82f * spawnFlatMask)) + rimHeight;
                landHeight = Mathf.Max(WaterSurfaceHeightLocal + 1.15f, landHeight);

                // Carve natural lake basin smoothly from shore rim down to ~3.4m deep center
                float lakeR = OrganicLakeNormalizedRadius(worldXZ, lakeCenterXZ);
                float finalHeight = landHeight;

                if (lakeR < 1.55f)
                {
                    // Gentle transition from surrounding hills down to lake bank (r = 1.55 -> 1.0)
                    float bankBlend = SmoothStep(1.0f, 1.55f, lakeR);
                    float shoreBankTarget = WaterSurfaceHeightLocal + 1.05f + (n2 * 0.45f);
                    finalHeight = Mathf.Lerp(shoreBankTarget, landHeight, bankBlend);

                    if (lakeR < 1.12f)
                    {
                        // Smooth beach slope into shallow wading zone, then deeper swim basin
                        float basinT = 1f - SmoothStep(0.0f, 1.08f, lakeR);
                        float bedNoise = (n2 * 0.32f + n3 * 0.16f) * (1f - SmoothStep(0.75f, 1.08f, lakeR));
                        float targetBedY = (WaterSurfaceHeightLocal + 0.55f) - Mathf.Pow(basinT, 1.35f) * (LakeMaxDepthMeters + 0.55f) + bedNoise;
                        targetBedY = Mathf.Max(1.2f, targetBedY);

                        float carveWeight = 1f - SmoothStep(0.92f, 1.12f, lakeR);
                        finalHeight = Mathf.Lerp(finalHeight, targetBedY, carveWeight);
                    }
                }

                heights[z, x] = Mathf.Clamp01(finalHeight / size.y);
            }
        }

        td.SetHeights(0, 0, heights);
    }

    private static void PaintMultiLayerSplatmap(TerrainData td, Vector3 tPos, Vector2 lakeCenterXZ, List<Bounds> buildingPads)
    {
        int alphaW = td.alphamapWidth;
        int alphaH = td.alphamapHeight;
        int layerCount = td.alphamapLayers;
        if (layerCount < 6) return;

        float[,,] map = new float[alphaH, alphaW, layerCount];
        Vector3 size = td.size;

        for (int z = 0; z < alphaH; z++)
        {
            float nz = (float)z / (alphaH - 1);
            float wz = tPos.z + nz * size.z;

            for (int x = 0; x < alphaW; x++)
            {
                float nx = (float)x / (alphaW - 1);
                float wx = tPos.x + nx * size.x;

                float h = td.GetInterpolatedHeight(nx, nz);
                float slope = td.GetSteepness(nx, nz);
                float lakeR = OrganicLakeNormalizedRadius(new Vector2(wx, wz), lakeCenterXZ);

                float macroNoise = Mathf.PerlinNoise(wx * 0.018f + 5.2f, wz * 0.018f + 19.7f);
                float detailNoise = Mathf.PerlinNoise(wx * 0.065f + 41.3f, wz * 0.065f + 63.8f);
                float grassPatchNoise = Mathf.PerlinNoise(wx * 0.024f + 23.4f, wz * 0.024f + 67.1f) * 0.72f + detailNoise * 0.28f;

                float wGrass = 0f;
                float wForest = 0f;
                float wDirt = 0f;
                float wCliff = 0f;
                float wSand = 0f;
                float wLakebed = 0f;

                // 1. Lakebed (deep underwater)
                float depthBelowWater = WaterSurfaceHeightLocal - h;
                if (depthBelowWater > 0.35f)
                {
                    wLakebed = SmoothStep(0.35f, 1.35f, depthBelowWater);
                }

                // 2. Sandy shoreline band around water's edge
                float shoreDelta = h - WaterSurfaceHeightLocal;
                if (lakeR < 1.38f && shoreDelta > -1.1f && shoreDelta < 1.55f)
                {
                    float lower = SmoothStep(-1.1f, -0.15f, shoreDelta);
                    float upper = 1f - SmoothStep(0.45f, 1.45f + (detailNoise - 0.5f) * 0.45f, shoreDelta);
                    wSand = lower * upper * (1f - SmoothStep(1.12f, 1.38f, lakeR));
                }

                // 3. Steep cliff rock & moderate slope dirt transitions
                wCliff = SmoothStep(20f, 33f, slope);
                float slopeDirt = SmoothStep(8f, 18f, slope) * (1f - wCliff);

                // 4. Earthy-dominant dry ground (~85% Forest_Ground + Rocky_Dirt, ~15% natural scattered Grass patches)
                float dryMask = Mathf.Clamp01(1f - wLakebed - wSand * 0.92f - wCliff);
                float padDirtBoost = ComputeBuildingPadInfluence(wx, wz, buildingPads, 3.0f);

                // Sparse natural grass islands (~14-16% of dry ground) only on gentle terrain away from house yards
                float gentleSlopeMask = 1f - SmoothStep(10f, 17f, slope);
                float rawGrassPatch = SmoothStep(0.50f, 0.67f, grassPatchNoise) * gentleSlopeMask * (1f - padDirtBoost);
                wGrass = dryMask * rawGrassPatch * 0.85f;

                float earthyMask = Mathf.Max(0f, dryMask - wGrass);
                float rockyPatch = SmoothStep(0.36f, 0.72f, macroNoise * 0.62f + detailNoise * 0.38f);
                float dirtRatio = Mathf.Clamp(0.26f + rockyPatch * 0.36f + slopeDirt * 0.32f + padDirtBoost * 0.45f, 0.18f, 0.78f);

                wDirt = earthyMask * dirtRatio;
                wForest = earthyMask - wDirt;

                // Normalize weights cleanly
                float sum = wGrass + wForest + wDirt + wCliff + wSand + wLakebed;
                if (sum <= 0.0001f)
                {
                    wForest = 1f;
                    sum = 1f;
                }

                map[z, x, 0] = wGrass / sum;
                map[z, x, 1] = wForest / sum;
                map[z, x, 2] = wDirt / sum;
                map[z, x, 3] = wCliff / sum;
                map[z, x, 4] = wSand / sum;
                map[z, x, 5] = wLakebed / sum;
            }
        }

        td.SetAlphamaps(0, 0, map);
    }

    private static void ConfigureAndPaintDetailGrass(
        Terrain terrain,
        TerrainData td,
        Vector3 tPos,
        Vector2 spawnXZ,
        Vector2 lakeCenterXZ,
        List<Bounds> buildingPads,
        StringBuilder sb)
    {
        Texture2D bladeTex = AssetDatabase.LoadAssetAtPath<Texture2D>(GrassBladeTexPath);
        Texture2D altGrassTex = AssetDatabase.LoadAssetAtPath<Texture2D>(GrassAltTexPath);
        if (bladeTex == null) bladeTex = altGrassTex;
        if (bladeTex == null)
        {
            sb.AppendLine("[WARN] No grass texture found for terrain details.");
            return;
        }

        var prototypes = new List<DetailPrototype>
        {
            new DetailPrototype
            {
                prototypeTexture = bladeTex,
                usePrototypeMesh = false,
                renderMode = DetailRenderMode.GrassBillboard,
                minWidth = 0.50f,
                maxWidth = 0.92f,
                minHeight = 0.38f,
                maxHeight = 0.76f,
                noiseSpread = 0.35f,
                healthyColor = new Color(0.36f, 0.58f, 0.22f, 1f),
                dryColor = new Color(0.60f, 0.62f, 0.25f, 1f),
                density = 1f
            }
        };

        if (altGrassTex != null && altGrassTex != bladeTex)
        {
            prototypes.Add(new DetailPrototype
            {
                prototypeTexture = altGrassTex,
                usePrototypeMesh = false,
                renderMode = DetailRenderMode.GrassBillboard,
                minWidth = 0.45f,
                maxWidth = 0.85f,
                minHeight = 0.34f,
                maxHeight = 0.66f,
                noiseSpread = 0.45f,
                healthyColor = new Color(0.28f, 0.52f, 0.18f, 1f),
                dryColor = new Color(0.54f, 0.56f, 0.22f, 1f),
                density = 1f
            });
        }

        td.SetDetailResolution(256, 16);
        td.detailPrototypes = prototypes.ToArray();
        td.wavingGrassStrength = 0.30f;
        td.wavingGrassSpeed = 0.40f;
        td.wavingGrassAmount = 0.28f;
        td.wavingGrassTint = new Color(0.84f, 0.90f, 0.74f, 1f);

        int dw = td.detailWidth;
        int dh = td.detailHeight;
        int alphaW = td.alphamapWidth;
        int alphaH = td.alphamapHeight;
        float[,,] alphaMap = td.GetAlphamaps(0, 0, alphaW, alphaH);
        Vector3 size = td.size;
        int[,] layer0 = new int[dh, dw];
        int[,] layer1 = prototypes.Count > 1 ? new int[dh, dw] : null;
        int totalGrassCells = 0;

        for (int z = 0; z < dh; z++)
        {
            float nz = (float)z / (dh - 1);
            float wz = tPos.z + nz * size.z;
            int az = Mathf.Clamp(Mathf.RoundToInt(nz * (alphaH - 1)), 0, alphaH - 1);

            for (int x = 0; x < dw; x++)
            {
                float nx = (float)x / (dw - 1);
                float wx = tPos.x + nx * size.x;
                int ax = Mathf.Clamp(Mathf.RoundToInt(nx * (alphaW - 1)), 0, alphaW - 1);

                float h = td.GetInterpolatedHeight(nx, nz);
                float slope = td.GetSteepness(nx, nz);

                // Strictly keep grass off water, sandy beaches, steep cliffs, and building footprints/interiors.
                if (h <= WaterSurfaceHeightLocal + 1.25f || slope > 18f)
                    continue;
                if (ComputeBuildingPadInfluence(wx, wz, buildingPads, 1.5f) > 0.05f)
                    continue;

                float grassSplat = alphaMap[az, ax, 0];
                float clump = Mathf.PerlinNoise(wx * 0.055f + 17.4f, wz * 0.055f + 51.8f);

                // Grow sparse natural tufts mainly on painted grass patches, plus rare dry edge tufts
                bool onGrassPatch = grassSplat > 0.14f && clump > 0.36f;
                bool rareDryTuft = grassSplat <= 0.14f && clump > 0.74f;
                if (!onGrassPatch && !rareDryTuft)
                    continue;

                float distSpawn = Vector2.Distance(new Vector2(wx, wz), spawnXZ);
                float spawnDensity = distSpawn < 8f ? 0.35f : 1f;

                int density0 = onGrassPatch
                    ? Mathf.RoundToInt(Mathf.Lerp(1f, 3f, Mathf.Clamp01((grassSplat - 0.14f) / 0.55f)) * spawnDensity)
                    : 1;
                layer0[z, x] = Mathf.Clamp(density0, 0, 3);
                if (layer0[z, x] > 0) totalGrassCells++;

                if (layer1 != null && onGrassPatch)
                {
                    float clump2 = Mathf.PerlinNoise(wx * 0.082f + 91.2f, wz * 0.082f + 13.6f);
                    if (clump2 > 0.56f)
                        layer1[z, x] = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 2f, (clump2 - 0.56f) / 0.44f) * spawnDensity), 0, 2);
                }
            }
        }

        td.SetDetailLayer(0, 0, 0, layer0);
        if (layer1 != null) td.SetDetailLayer(0, 0, 1, layer1);

        terrain.drawTreesAndFoliage = true;
        terrain.detailObjectDistance = 90f;
        terrain.detailObjectDensity = 0.55f;
        sb.AppendLine($"[OK] Painted sparse natural detail grass across {totalGrassCells} terrain detail cells (zero underwater/cliff/house grass).");
    }

    // =========================================================================
    // STRUCTURE DETECTION, FOUNDATION PAD LEVELING, GROUNDING & COLLIDERS
    // =========================================================================
    private static bool IsStructureRootName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        return name.IndexOf("House", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("WareHouse", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Campfire", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Cabin", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Barn", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Tavern", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static List<Transform> CollectMapStructures(Transform mapRoot)
    {
        var found = new List<Transform>();
        if (mapRoot == null) return found;
        CollectStructuresRecursive(mapRoot, found);
        return found;
    }

    private static void CollectStructuresRecursive(Transform current, List<Transform> results)
    {
        for (int i = 0; i < current.childCount; i++)
        {
            Transform child = current.GetChild(i);
            if (child == null) continue;
            if (IsStructureRootName(child.name))
            {
                results.Add(child);
                continue; // Do not recurse inside a building root
            }
            CollectStructuresRecursive(child, results);
        }
    }

    private static bool TryComputeRendererBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool hasAny = false;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
            if (!hasAny) { bounds = r.bounds; hasAny = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return hasAny;
    }

    private static List<Bounds> LevelTerrainPadsUnderStructures(
        List<Transform> structures,
        Terrain terrain,
        TerrainData td,
        Vector2 lakeCenterXZ,
        StringBuilder sb)
    {
        var pads = new List<Bounds>();
        if (structures == null || structures.Count == 0) return pads;

        Vector3 tPos = terrain.transform.position;
        Vector3 size = td.size;
        int res = td.heightmapResolution;
        float[,] heights = td.GetHeights(0, 0, res, res);
        int relocated = 0;

        // First compute bounds and relocate any building overlapping the lake
        var rawBounds = new List<Bounds>();
        var rawTargetY = new List<float>();
        for (int i = 0; i < structures.Count; i++)
        {
            Transform st = structures[i];
            if (st == null || !TryComputeRendererBounds(st, out Bounds b))
                continue;

            Vector2 centerXZ = new Vector2(b.center.x, b.center.z);
            float lakeR = OrganicLakeNormalizedRadius(centerXZ, lakeCenterXZ);
            if (lakeR < 1.38f)
            {
                Vector2 dir = centerXZ - lakeCenterXZ;
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.right;
                dir.Normalize();
                float targetDistX = LakeRadiusX * 1.48f + b.extents.x;
                float targetDistZ = LakeRadiusZ * 1.48f + b.extents.z;
                Vector2 newXZ = new Vector2(
                    Mathf.Clamp(lakeCenterXZ.x + dir.x * targetDistX, tPos.x + 12f, tPos.x + size.x - 12f),
                    Mathf.Clamp(lakeCenterXZ.y + dir.y * targetDistZ, tPos.z + 12f, tPos.z + size.z - 12f));
                Vector3 delta = new Vector3(newXZ.x - b.center.x, 0f, newXZ.y - b.center.z);
                st.position += delta;
                TryComputeRendererBounds(st, out b);
                relocated++;
            }

            float cx = b.center.x;
            float cz = b.center.z;
            float ex = Mathf.Max(1.5f, b.extents.x);
            float ez = Mathf.Max(1.5f, b.extents.z);

            float hSum = 0f;
            Vector2[] samples =
            {
                new Vector2(cx, cz),
                new Vector2(cx - ex, cz - ez),
                new Vector2(cx + ex, cz - ez),
                new Vector2(cx - ex, cz + ez),
                new Vector2(cx + ex, cz + ez)
            };
            for (int s = 0; s < samples.Length; s++)
            {
                float nx = Mathf.Clamp01((samples[s].x - tPos.x) / size.x);
                float nz = Mathf.Clamp01((samples[s].y - tPos.z) / size.z);
                hSum += td.GetInterpolatedHeight(nx, nz);
            }
            float padLocalY = Mathf.Max(WaterSurfaceHeightLocal + 1.35f, hSum / samples.Length);
            rawBounds.Add(b);
            rawTargetY.Add(padLocalY);
        }

        // Unify elevation for nearby structures (within 32m, e.g., Village cluster) so neighboring pads never clash or tilt each other
        int count = rawBounds.Count;
        bool[] visited = new bool[count];
        for (int i = 0; i < count; i++)
        {
            if (visited[i]) continue;
            var cluster = new List<int> { i };
            visited[i] = true;
            for (int q = 0; q < cluster.Count; q++)
            {
                int idx = cluster[q];
                Vector2 pi = new Vector2(rawBounds[idx].center.x, rawBounds[idx].center.z);
                for (int j = 0; j < count; j++)
                {
                    if (visited[j]) continue;
                    Vector2 pj = new Vector2(rawBounds[j].center.x, rawBounds[j].center.z);
                    float maxDist = 32f + rawBounds[idx].extents.magnitude + rawBounds[j].extents.magnitude;
                    if (Vector2.Distance(pi, pj) <= maxDist)
                    {
                        visited[j] = true;
                        cluster.Add(j);
                    }
                }
            }
            float avgY = 0f;
            for (int k = 0; k < cluster.Count; k++) avgY += rawTargetY[cluster[k]];
            avgY /= cluster.Count;
            for (int k = 0; k < cluster.Count; k++) rawTargetY[cluster[k]] = avgY;
        }

        // Pass 1: Smooth outer transition apron (7m falloff) around each building
        for (int i = 0; i < count; i++)
        {
            Bounds b = rawBounds[i];
            float cx = b.center.x;
            float cz = b.center.z;
            float ex = Mathf.Max(2.2f, b.extents.x);
            float ez = Mathf.Max(2.2f, b.extents.z);
            float padLocalY = rawTargetY[i];
            float padNorm = Mathf.Clamp01(padLocalY / size.y);

            float innerHalfX = ex + 2.5f;
            float innerHalfZ = ez + 2.5f;
            float blendWidth = 7.0f;

            int minX = Mathf.Clamp(Mathf.FloorToInt(((cx - innerHalfX - blendWidth) - tPos.x) / size.x * (res - 1)), 0, res - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt(((cx + innerHalfX + blendWidth) - tPos.x) / size.x * (res - 1)), 0, res - 1);
            int minZ = Mathf.Clamp(Mathf.FloorToInt(((cz - innerHalfZ - blendWidth) - tPos.z) / size.z * (res - 1)), 0, res - 1);
            int maxZ = Mathf.Clamp(Mathf.CeilToInt(((cz + innerHalfZ + blendWidth) - tPos.z) / size.z * (res - 1)), 0, res - 1);

            for (int z = minZ; z <= maxZ; z++)
            {
                float wz = tPos.z + ((float)z / (res - 1)) * size.z;
                float dz = Mathf.Max(0f, Mathf.Abs(wz - cz) - innerHalfZ);
                for (int x = minX; x <= maxX; x++)
                {
                    float wx = tPos.x + ((float)x / (res - 1)) * size.x;
                    float dx = Mathf.Max(0f, Mathf.Abs(wx - cx) - innerHalfX);
                    float distOut = Mathf.Sqrt(dx * dx + dz * dz);
                    if (distOut >= blendWidth) continue;

                    float w = 1f - SmoothStep(0f, blendWidth, distOut);
                    heights[z, x] = Mathf.Lerp(heights[z, x], padNorm, w);
                }
            }

            pads.Add(new Bounds(new Vector3(cx, padLocalY, cz), new Vector3(ex * 2f, 1f, ez * 2f)));
        }

        // Pass 2: Enforce 100% flat inner foundation pad (+2.5m margin covering full heightmap grid cells)
        for (int i = 0; i < pads.Count; i++)
        {
            Bounds p = pads[i];
            float cx = p.center.x;
            float cz = p.center.z;
            float innerHalfX = p.extents.x + 2.5f;
            float innerHalfZ = p.extents.z + 2.5f;
            float padNorm = Mathf.Clamp01(p.center.y / size.y);

            int minX = Mathf.Clamp(Mathf.FloorToInt(((cx - innerHalfX) - tPos.x) / size.x * (res - 1)), 0, res - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt(((cx + innerHalfX) - tPos.x) / size.x * (res - 1)), 0, res - 1);
            int minZ = Mathf.Clamp(Mathf.FloorToInt(((cz - innerHalfZ) - tPos.z) / size.z * (res - 1)), 0, res - 1);
            int maxZ = Mathf.Clamp(Mathf.CeilToInt(((cz + innerHalfZ) - tPos.z) / size.z * (res - 1)), 0, res - 1);

            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                    heights[z, x] = padNorm;
        }

        td.SetHeights(0, 0, heights);
        sb.AppendLine($"[OK] Leveled smooth unified foundation pads under {pads.Count} building(s) on Map 5 (relocated {relocated} away from lake).");
        return pads;
    }

    private static float ComputeBuildingPadInfluence(float wx, float wz, List<Bounds> pads, float featherMeters)
    {
        if (pads == null || pads.Count == 0) return 0f;
        float maxW = 0f;
        for (int i = 0; i < pads.Count; i++)
        {
            Bounds b = pads[i];
            float dx = Mathf.Max(0f, Mathf.Abs(wx - b.center.x) - (b.extents.x + 0.6f));
            float dz = Mathf.Max(0f, Mathf.Abs(wz - b.center.z) - (b.extents.z + 0.6f));
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            if (dist < featherMeters)
            {
                float w = 1f - SmoothStep(0f, featherMeters, dist);
                if (w > maxW) maxW = w;
            }
        }
        return maxW;
    }

    private static void GroundStructuresAndEnsureColliders(List<Transform> structures, Terrain terrain, StringBuilder sb)
    {
        if (structures == null || structures.Count == 0) return;

        Vector3 tPos = terrain.transform.position;
        int groundedCount = 0;
        int addedColliders = 0;
        int verifiedColliders = 0;

        for (int i = 0; i < structures.Count; i++)
        {
            Transform st = structures[i];
            if (st == null || !TryComputeRendererBounds(st, out Bounds b))
                continue;

            // Sample terrain at center and all 4 base corners; seat building flush to lowest corner (-0.03m anti-gap)
            float hCenter = terrain.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) + tPos.y;
            float hMin = hCenter;
            float ex = b.extents.x * 0.9f;
            float ez = b.extents.z * 0.9f;
            hMin = Mathf.Min(hMin, terrain.SampleHeight(new Vector3(b.center.x - ex, 0f, b.center.z - ez)) + tPos.y);
            hMin = Mathf.Min(hMin, terrain.SampleHeight(new Vector3(b.center.x + ex, 0f, b.center.z - ez)) + tPos.y);
            hMin = Mathf.Min(hMin, terrain.SampleHeight(new Vector3(b.center.x - ex, 0f, b.center.z + ez)) + tPos.y);
            hMin = Mathf.Min(hMin, terrain.SampleHeight(new Vector3(b.center.x + ex, 0f, b.center.z + ez)) + tPos.y);

            float deltaY = (hMin - 0.03f) - b.min.y;
            st.position += new Vector3(0f, deltaY, 0f);
            groundedCount++;

            // Ensure complete accurate per-part MeshColliders on all walls/floors/roofs (preserves open doorways!)
            bool isCampfire = st.name.IndexOf("Campfire", StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (var mf in st.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;

                // Ensure any existing non-trigger collider is enabled
                var existingCols = mf.GetComponents<Collider>();
                bool hasSolidCol = false;
                for (int c = 0; c < existingCols.Length; c++)
                {
                    if (existingCols[c] == null) continue;
                    if (!existingCols[c].isTrigger)
                    {
                        existingCols[c].enabled = true;
                        hasSolidCol = true;
                        verifiedColliders++;
                    }
                }

                if (!hasSolidCol && !isCampfire)
                {
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = false;
                    mc.isTrigger = false;
                    mc.enabled = true;
                    addedColliders++;
                }
            }
        }

        sb.AppendLine($"[OK] Grounded {groundedCount} building(s)/structure(s) flush to terrain; added {addedColliders} MeshCollider(s), verified {verifiedColliders} existing solid collider(s).");
    }

    private static void UpdateDayNightKeysInScene(string scenePath, StringBuilder sb)
    {
        if (!File.Exists(scenePath)) return;
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var controllers = UnityEngine.Object.FindObjectsByType<DayNightController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int updated = 0;
        for (int i = 0; i < controllers.Length; i++)
        {
            var ctrl = controllers[i];
            if (ctrl == null) continue;
            var so = new SerializedObject(ctrl);
            so.FindProperty("enableFastForward").boolValue = true;
            so.FindProperty("fastForwardKey").intValue = (int)KeyCode.M;
            so.FindProperty("toggleFastForward").boolValue = false;
            so.FindProperty("skipToNextDayKey").intValue = (int)KeyCode.N;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ctrl);
            updated++;
        }

        if (updated > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            sb.AppendLine($"[OK] Updated {updated} DayNightController(s) in {scenePath}: FastForward=M (hold), NextDay=N (P freed for Powerup).");
        }
    }

    private static int GetKeyCodeEnumIndex(SerializedProperty prop, KeyCode target)
    {
        prop.intValue = (int)target;
        return prop.enumValueIndex;
    }

    private static void ResnapMapObjectsToTerrain(Transform mapRoot, Terrain terrain, Vector2 lakeCenterXZ, StringBuilder sb)
    {
        int snapped = 0;
        int relocated = 0;
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = terrain.terrainData.size;
        float waterWorldY = tPos.y + WaterSurfaceHeightLocal;

        for (int i = 0; i < mapRoot.childCount; i++)
        {
            Transform child = mapRoot.GetChild(i);
            if (child == null || child == terrain.transform || child.name == "NightfallLake")
                continue;

            Vector3 p = child.position;
            if (p.x < tPos.x || p.x > tPos.x + tSize.x || p.z < tPos.z || p.z > tPos.z + tSize.z)
                continue;

            // Keep static placed objects and spawn markers dry on shore if they fell inside the carved lake basin
            float h = terrain.SampleHeight(p) + tPos.y;
            if (h < waterWorldY + 0.55f)
            {
                Vector2 dir = new Vector2(p.x - lakeCenterXZ.x, p.z - lakeCenterXZ.y);
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.right;
                dir.Normalize();
                p.x = Mathf.Clamp(lakeCenterXZ.x + dir.x * (LakeRadiusX + 8f), tPos.x + 8f, tPos.x + tSize.x - 8f);
                p.z = Mathf.Clamp(lakeCenterXZ.y + dir.y * (LakeRadiusZ + 8f), tPos.z + 8f, tPos.z + tSize.z - 8f);
                h = terrain.SampleHeight(p) + tPos.y;
                relocated++;
            }

            // Re-snap PlayerSpawn / SpawnPoint / ground props onto new terrain elevation
            if (child.CompareTag("PlayerSpawnPoint") ||
                child.name.IndexOf("Spawn", StringComparison.OrdinalIgnoreCase) >= 0 ||
                child.name.IndexOf("ObjectInGround", StringComparison.OrdinalIgnoreCase) >= 0 ||
                child.name.IndexOf("Grass", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                float yOffset = child.CompareTag("PlayerSpawnPoint") || child.name.IndexOf("PlayerSpawn", StringComparison.OrdinalIgnoreCase) >= 0 ? 0.5f : 0f;
                child.position = new Vector3(p.x, h + yOffset, p.z);
                snapped++;
            }
        }

        // Also ensure any nested PlayerSpawnPoint marker is cleanly above ground
        Transform nestedSpawn = FindPlayerSpawnMarker(mapRoot);
        if (nestedSpawn != null && nestedSpawn.parent != mapRoot)
        {
            Vector3 sp = nestedSpawn.position;
            float sh = terrain.SampleHeight(sp) + tPos.y;
            nestedSpawn.position = new Vector3(sp.x, sh + 0.5f, sp.z);
            snapped++;
        }

        sb.AppendLine($"[OK] Re-snapped {snapped} map object(s)/spawn marker(s) to updated terrain (relocated {relocated} away from lake basin).");
    }

    private static void BuildOrReplaceLakeObject(
        Transform mapRoot,
        Terrain terrain,
        Vector2 lakeCenterXZ,
        Material waterMat,
        Mesh lakeMesh,
        StringBuilder sb)
    {
        Transform existing = mapRoot.Find("NightfallLake");
        if (existing != null)
            UnityEngine.Object.DestroyImmediate(existing.gameObject);

        Vector3 tPos = terrain.transform.position;
        float waterWorldY = tPos.y + WaterSurfaceHeightLocal;

        var lakeRoot = new GameObject("NightfallLake");
        lakeRoot.transform.SetParent(mapRoot, false);
        lakeRoot.transform.position = new Vector3(lakeCenterXZ.x, waterWorldY, lakeCenterXZ.y);

        // 1. Subdivided water surface mesh extending slightly into shore banks so zero edge gaps appear
        var surfaceGo = new GameObject("WaterSurface", typeof(MeshFilter), typeof(MeshRenderer));
        surfaceGo.transform.SetParent(lakeRoot.transform, false);
        surfaceGo.transform.localPosition = Vector3.zero;
        surfaceGo.transform.localScale = new Vector3(LakeRadiusX * 2.38f, 1f, LakeRadiusZ * 2.38f);
        surfaceGo.layer = LayerMask.NameToLayer("Water") >= 0 ? LayerMask.NameToLayer("Water") : 4;

        surfaceGo.GetComponent<MeshFilter>().sharedMesh = lakeMesh;
        var mr = surfaceGo.GetComponent<MeshRenderer>();
        mr.sharedMaterial = waterMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = true;

        // 2. WaterTriggerVolume (BoxCollider trigger from lakebed to water surface + WaterVolume depth API)
        var triggerGo = new GameObject("WaterTriggerVolume", typeof(BoxCollider), typeof(WaterVolume));
        triggerGo.transform.SetParent(lakeRoot.transform, false);
        triggerGo.layer = surfaceGo.layer;

        float volumeHeight = LakeMaxDepthMeters + 2.0f;
        triggerGo.transform.localPosition = new Vector3(0f, -volumeHeight * 0.5f, 0f);

        var box = triggerGo.GetComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(LakeRadiusX * 2.15f, volumeHeight, LakeRadiusZ * 2.15f);
        box.center = Vector3.zero;

        var waterVol = triggerGo.GetComponent<WaterVolume>();
        var wso = new SerializedObject(waterVol);
        wso.FindProperty("waterSurfaceWorldY").floatValue = waterWorldY;
        wso.FindProperty("waterSurfaceTransform").objectReferenceValue = surfaceGo.transform;
        wso.FindProperty("basinRadiiXZ").vector2Value = new Vector2(LakeRadiusX * 1.05f, LakeRadiusZ * 1.05f);
        wso.FindProperty("swimDepthThreshold").floatValue = 1.05f;

        // Wire existing splash audio clips from Assets/Asset3D/AudioClip/
        var splashClips = new List<AudioClip>();
        for (int i = 0; i <= 3; i++)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Asset3D/AudioClip/Splash{i}.ogg");
            if (clip != null) splashClips.Add(clip);
        }
        var clipsProp = wso.FindProperty("splashClips");
        if (clipsProp != null && clipsProp.isArray)
        {
            clipsProp.arraySize = splashClips.Count;
            for (int i = 0; i < splashClips.Count; i++)
                clipsProp.GetArrayElementAtIndex(i).objectReferenceValue = splashClips[i];
        }
        wso.ApplyModifiedPropertiesWithoutUndo();

        sb.AppendLine($"[OK] Built NightfallLake at ({lakeCenterXZ.x:F1}, {waterWorldY:F2}, {lakeCenterXZ.y:F1}) with URP Water Shader, WaterVolume trigger, and {splashClips.Count} splash SFX.");
    }

    private static TerrainLayer[] CreateOrUpdateTerrainLayers(StringBuilder sb)
    {
        var specs = new (string file, string albedoPath, string normalPath, Vector2 tile, float smooth)[]
        {
            ("TL_LushGrass.terrainlayer",    $"{TexBaseDir}/Grass_37/Grass_37_Albedo.png",                                       $"{TexBaseDir}/Grass_37/Grass_37_Normal.png",                                       new Vector2(12f, 12f), 0.06f),
            ("TL_ForestFloor.terrainlayer",  PureDirtAlbedoPath,                                                                 PureDirtNormalPath,                                                                 new Vector2(14f, 14f), 0.08f),
            ("TL_RockyDirt.terrainlayer",    $"{TexBaseDir}/Rocky_Dirt_2/Rocky_Dirt_2_Albedo.png",                               $"{TexBaseDir}/Rocky_Dirt_2/Rocky_Dirt_2_Normal.png",                               new Vector2(10f, 10f), 0.10f),
            ("TL_CliffRock.terrainlayer",    $"{TexBaseDir}/Cliff_Rock_Surface_21/Cliff_Rock_Surface_21_Albedo.png",             $"{TexBaseDir}/Cliff_Rock_Surface_21/Cliff_Rock_Surface_21_Normal.png",             new Vector2(16f, 16f), 0.14f),
            ("TL_ShoreSand.terrainlayer",    $"{TexBaseDir}/Rippled_Sand_2/Rippled_Sand_2_Albedo.png",                           $"{TexBaseDir}/Rippled_Sand_2/Rippled_Sand_2_Normal.png",                           new Vector2(9f, 9f),   0.12f),
            ("TL_LakebedRock.terrainlayer",  $"{TexBaseDir}/Underwater_Rock_Surface_3/Underwater_Rock_Surface_3_Albedo.png",     $"{TexBaseDir}/Underwater_Rock_Surface_3/Underwater_Rock_Surface_3_Normal.png",     new Vector2(10f, 10f), 0.20f)
        };

        var result = new TerrainLayer[specs.Length];
        for (int i = 0; i < specs.Length; i++)
        {
            var s = specs[i];
            string path = $"{TerrainLayersDir}/{s.file}";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(s.albedoPath);
            Texture2D normal = LoadNormalTextureIfValid(s.normalPath);

            layer.diffuseTexture = albedo;
            layer.normalMapTexture = normal;
            layer.normalScale = 0.85f;
            layer.tileSize = s.tile;
            layer.tileOffset = Vector2.zero;
            layer.metallic = 0f;
            layer.smoothness = s.smooth;
            EditorUtility.SetDirty(layer);
            result[i] = layer;
        }

        sb.AppendLine($"[OK] Prepared {result.Length} PBR TerrainLayers in {TerrainLayersDir} (pure dirt Ground026_2K primary ground).");
        return result;
    }

    private static Texture2D LoadNormalTextureIfValid(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null && importer.textureType != TextureImporterType.NormalMap)
        {
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static Material CreateOrUpdateWaterMaterial(StringBuilder sb)
    {
        Shader shader = Shader.Find(WaterShaderName);
        if (shader == null)
            throw new Exception("Water shader not found: " + WaterShaderName);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, WaterMaterialPath);
        }
        else
        {
            mat.shader = shader;
        }

        mat.SetColor("_ShallowColor", new Color(0.18f, 0.72f, 0.74f, 0.76f));
        mat.SetColor("_DeepColor", new Color(0.04f, 0.24f, 0.36f, 0.94f));
        mat.SetColor("_FoamColor", new Color(0.90f, 0.96f, 0.98f, 0.88f));
        mat.SetColor("_SpecularColor", new Color(1.0f, 0.97f, 0.88f, 1f));
        mat.SetFloat("_DepthMaxDistance", 3.4f);
        mat.SetFloat("_FoamDistance", 0.70f);
        mat.SetFloat("_FoamNoiseScale", 2.4f);
        mat.SetFloat("_WaveSpeed", 0.72f);
        mat.SetFloat("_WaveScale", 0.36f);
        mat.SetFloat("_WaveHeight", 0.055f);
        mat.SetFloat("_NormalStrength", 0.35f);
        mat.SetFloat("_FresnelPower", 3.2f);
        mat.SetFloat("_Smoothness", 96f);
        mat.SetFloat("_MinAlpha", 0.68f);
        EditorUtility.SetDirty(mat);

        sb.AppendLine("[OK] Created/updated URP Lake Water Material: " + WaterMaterialPath);
        return mat;
    }

    private static Mesh CreateOrUpdateSubdividedLakeMesh(StringBuilder sb)
    {
        const int segs = 64;
        int vertsPerSide = segs + 1;
        var vertices = new Vector3[vertsPerSide * vertsPerSide];
        var normals = new Vector3[vertices.Length];
        var uvs = new Vector2[vertices.Length];
        var triangles = new int[segs * segs * 6];

        int v = 0;
        for (int z = 0; z < vertsPerSide; z++)
        {
            float vz = (float)z / segs;
            for (int x = 0; x < vertsPerSide; x++)
            {
                float vx = (float)x / segs;
                vertices[v] = new Vector3(vx - 0.5f, 0f, vz - 0.5f);
                normals[v] = Vector3.up;
                uvs[v] = new Vector2(vx, vz);
                v++;
            }
        }

        int ti = 0;
        for (int z = 0; z < segs; z++)
        {
            for (int x = 0; x < segs; x++)
            {
                int i0 = z * vertsPerSide + x;
                int i1 = i0 + 1;
                int i2 = i0 + vertsPerSide;
                int i3 = i2 + 1;

                triangles[ti++] = i0;
                triangles[ti++] = i2;
                triangles[ti++] = i1;
                triangles[ti++] = i1;
                triangles[ti++] = i2;
                triangles[ti++] = i3;
            }
        }

        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(WaterMeshPath);
        if (mesh == null)
        {
            mesh = new Mesh { name = "NightfallLakeSurface" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, WaterMeshPath);
        }
        else
        {
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
        }

        sb.AppendLine($"[OK] Generated subdivided lake mesh ({vertices.Length} verts) at {WaterMeshPath}");
        return mesh;
    }

    // =========================================================================
    // VALIDATION SUITE
    // =========================================================================
    [MenuItem("Tools/Nightfall/Map & Lake Upgrade/Validate Map 5")]
    public static void ValidateMap5()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ NIGHTFALL MAP 5 TERRAIN & LAKE VALIDATION ================");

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

        Shader waterShader = Shader.Find(WaterShaderName);
        Material waterMat = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPath);
        Assert(waterShader != null && waterShader.isSupported && waterMat != null && waterMat.shader == waterShader,
            "1.1 Custom URP StylizedLakeWater shader compiled cleanly and assigned to NightfallLakeWater.mat");

        GameObject mapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Map5PrefabPath);
        Assert(mapPrefab != null, "1.2 Map 5.prefab loaded");
        if (mapPrefab != null)
        {
            var terrain = mapPrefab.GetComponentInChildren<Terrain>(true);
            var td = terrain != null ? terrain.terrainData : null;
            Assert(terrain != null && td != null, "1.3 Map 5 has valid Terrain + TerrainData");
            if (td != null)
            {
                Assert(td.terrainLayers != null && td.terrainLayers.Length == 6 && td.terrainLayers[0].diffuseTexture != null,
                    "1.4 Terrain has all 6 PBR TerrainLayers assigned", $"layers={td.terrainLayers?.Length ?? 0}");
                Assert(td.detailPrototypes != null && td.detailPrototypes.Length >= 1,
                    "1.5 Terrain detail grass prototypes configured", $"details={td.detailPrototypes?.Length ?? 0}");

                // Check real height variation (not flat!)
                float[,] h = td.GetHeights(0, 0, td.heightmapResolution, td.heightmapResolution);
                float minH = float.MaxValue, maxH = float.MinValue;
                for (int z = 0; z < td.heightmapResolution; z++)
                    for (int x = 0; x < td.heightmapResolution; x++)
                    {
                        float hm = h[z, x] * td.size.y;
                        if (hm < minH) minH = hm;
                        if (hm > maxH) maxH = hm;
                    }
                Assert(maxH - minH > 6f, "1.6 Terrain has natural relief & carved lake depth", $"min={minH:F2}m, max={maxH:F2}m");

                // Validate NightfallLake, WaterSurface, and WaterVolume depth
                Transform lakeTf = mapPrefab.transform.Find("NightfallLake");
                var waterVol = lakeTf != null ? lakeTf.GetComponentInChildren<WaterVolume>(true) : null;
                var surfaceMr = lakeTf?.Find("WaterSurface")?.GetComponent<MeshRenderer>();
                var triggerBox = waterVol != null ? waterVol.GetComponent<BoxCollider>() : null;

                Assert(lakeTf != null && waterVol != null && surfaceMr != null && surfaceMr.sharedMaterial == waterMat && triggerBox != null && triggerBox.isTrigger,
                    "1.7 NightfallLake has WaterSurface mesh (URP water material) + BoxCollider trigger + WaterVolume");

                if (waterVol != null)
                {
                    Vector3 lakeCenter = lakeTf.position;
                    float lakebedY = terrain.SampleHeight(lakeCenter) + terrain.transform.position.y;
                    float centerDepth = waterVol.GetSubmersionDepth(new Vector3(lakeCenter.x, lakebedY, lakeCenter.z));
                    Assert(centerDepth >= 2.5f, "1.8 Lake basin center has real swim-ready depth (>= 2.5m)", $"waterY={waterVol.WaterSurfaceY:F2}, bedY={lakebedY:F2}, depth={centerDepth:F2}m");

                    Transform spawn = FindPlayerSpawnMarker(mapPrefab.transform);
                    if (spawn != null)
                    {
                        float spawnGroundY = terrain.SampleHeight(spawn.position) + terrain.transform.position.y;
                        float spawnDepth = waterVol.GetSubmersionDepth(new Vector3(spawn.position.x, spawnGroundY, spawn.position.z));
                        Assert(spawnDepth == 0f && spawnGroundY > waterVol.WaterSurfaceY + 0.5f,
                            "1.9 PlayerSpawn is safely on dry elevated ground outside the lake",
                            $"spawnGroundY={spawnGroundY:F2}, waterY={waterVol.WaterSurfaceY:F2}");
                    }
                }
            }

            Assert(CountMissingScriptsRecursive(mapPrefab) == 0, "1.10 Zero missing scripts on Map 5.prefab");

            // 1.11 Verify earthy ground dominance (~85% Forest_Ground + Rocky_Dirt vs ~15% scattered grass)
            if (td != null && td.alphamapLayers >= 6)
            {
                float[,,] am = td.GetAlphamaps(0, 0, td.alphamapWidth, td.alphamapHeight);
                double grassSum = 0, earthySum = 0, drySamples = 0;
                int step = Mathf.Max(1, td.alphamapWidth / 64);
                for (int z = 0; z < td.alphamapHeight; z += step)
                {
                    for (int x = 0; x < td.alphamapWidth; x += step)
                    {
                        float dry = am[z, x, 0] + am[z, x, 1] + am[z, x, 2];
                        if (dry < 0.6f) continue;
                        grassSum += am[z, x, 0] / dry;
                        earthySum += (am[z, x, 1] + am[z, x, 2]) / dry;
                        drySamples += 1.0;
                    }
                }
                double earthyPct = drySamples > 0 ? (earthySum / drySamples) * 100.0 : 0.0;
                double grassPct = drySamples > 0 ? (grassSum / drySamples) * 100.0 : 0.0;
                Assert(earthyPct >= 75.0 && grassPct <= 25.0,
                    "1.11 Dry terrain splatmap is earthy-dominant (Forest_Ground + Rocky_Dirt ~85%, scattered grass ~15%)",
                    $"earthy={earthyPct:F1}%, grass={grassPct:F1}%");
            }

            // 1.12 Verify all houses/warehouses/structures are grounded flush to terrain AND have complete solid Colliders
            GameObject mapInst = UnityEngine.Object.Instantiate(mapPrefab);
            try
            {
                var instTerrain = mapInst.GetComponentInChildren<Terrain>(true);
                Vector3 instTPos = instTerrain.transform.position;
                var structs = CollectMapStructures(mapInst.transform);
                int floatingCount = 0;
                int missingMeshColliders = 0;
                float worstGap = 0f;
                string worstName = "";

                foreach (var st in structs)
                {
                    if (!TryComputeRendererBounds(st, out Bounds b)) continue;
                    float gCenter = instTerrain.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) + instTPos.y;
                    float gap = Mathf.Abs(b.min.y - gCenter);
                    if (gap > worstGap) { worstGap = gap; worstName = st.name; }
                    if (gap > 0.25f) floatingCount++;

                    bool isCampfire = st.name.IndexOf("Campfire", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isCampfire)
                    {
                        foreach (var mf in st.GetComponentsInChildren<MeshFilter>(true))
                        {
                            if (mf == null || mf.sharedMesh == null) continue;
                            var mr = mf.GetComponent<MeshRenderer>();
                            if (mr == null || !mr.enabled) continue;
                            bool hasSolid = false;
                            foreach (var col in mf.GetComponents<Collider>())
                                if (col != null && col.enabled && !col.isTrigger) { hasSolid = true; break; }
                            if (!hasSolid) missingMeshColliders++;
                        }
                    }
                }

                Assert(structs.Count > 0 && floatingCount == 0,
                    "1.12 All Map 5 houses/warehouses/structures sit flush on leveled terrain pads (zero floating)",
                    $"structures={structs.Count}, floating={floatingCount}, maxDelta={worstGap:F3}m ({worstName})");

                Assert(missingMeshColliders == 0,
                    "1.13 All Map 5 house/warehouse walls/floors/roofs have enabled solid Colliders",
                    $"missingMeshColliders={missingMeshColliders}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mapInst);
            }
        }

        // 1.14 Verify DayNightController in GamePlay.unity uses M (hold) for FastForward and N for NextDay (never P)
        Scene gpScene = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Single);
        var gpDn = UnityEngine.Object.FindFirstObjectByType<DayNightController>(FindObjectsInactive.Include);
        if (gpDn != null)
        {
            var dnSo = new SerializedObject(gpDn);
            KeyCode ffKey = (KeyCode)dnSo.FindProperty("fastForwardKey").intValue;
            KeyCode nextKey = (KeyCode)dnSo.FindProperty("skipToNextDayKey").intValue;
            bool isToggle = dnSo.FindProperty("toggleFastForward").boolValue;
            Assert(ffKey == KeyCode.M && !isToggle && nextKey == KeyCode.N,
                "1.14 GamePlay.unity DayNightController uses Hold M for FastForward and N for NextDay (P completely freed)",
                $"fastForward={ffKey}, toggle={isToggle}, nextDay={nextKey}");
        }
        else
        {
            Assert(false, "1.14 GamePlay.unity DayNightController found");
        }

        sb.AppendLine($"================ RESULT: {(failures.Count == 0 ? "ALL PASSED (0 failures)" : failures.Count + " FAILED")} ================");
        Debug.Log(sb.ToString());
        if (failures.Count > 0)
            throw new Exception("NightfallMapAndLakeSetup validation failed:\n" + string.Join("\n", failures));
    }

    private static Transform FindPlayerSpawnMarker(Transform root)
    {
        if (root == null) return null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.CompareTag("PlayerSpawnPoint")) return t;
        }
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.Equals("PlayerSpawn", StringComparison.OrdinalIgnoreCase)) return t;
        }
        return null;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
        return t * t * (3f - 2f * t);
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

    private static int CountMissingScriptsRecursive(GameObject go)
    {
        if (go == null) return -1;
        int total = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
        foreach (Transform c in go.transform) total += CountMissingScriptsRecursive(c.gameObject);
        return total;
    }
}
#endif
