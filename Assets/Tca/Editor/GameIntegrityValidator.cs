using System.Collections.Generic;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

public static class GameIntegrityValidator
{
    [MenuItem("Tools/DATN/Check Game Integrity")]
    public static void RunMenuCheck()
    {
        List<string> errors = new List<string>();
        List<string> warnings = new List<string>();
        RunAllChecks(errors, warnings);

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"[GameIntegrity] Completed: {errors.Count} error(s), {warnings.Count} warning(s).");
        foreach (string err in errors)
        {
            sb.AppendLine("  [ERROR] " + err);
        }
        foreach (string warn in warnings)
        {
            sb.AppendLine("  [WARN] " + warn);
        }

        if (errors.Count > 0)
        {
            Debug.LogError(sb.ToString());
        }
        else
        {
            Debug.Log(sb.ToString());
        }
    }

    public static bool RunAllChecks(List<string> errors, List<string> warnings)
    {
        CheckShadersAndMaterials(errors);
        CheckPrefabs(errors, warnings);
        CheckResourceGenerators(errors, warnings);
        CheckGameplayScene(errors, warnings);
        return errors.Count == 0;
    }

    private static void CheckShadersAndMaterials(List<string> errors)
    {
        string[] requiredShaders =
        {
            "Custom/URP/StylizedTerrain",
            "Custom/URP/StylizedWater",
            "Custom/URP/StylizedGrass",
            "Custom/URP_ItemOutline"
        };
        foreach (string shaderName in requiredShaders)
        {
            Shader s = Shader.Find(shaderName);
            if (s == null || !s.isSupported)
            {
                errors.Add($"Shader missing or unsupported: {shaderName}");
            }
        }

        string[] matPaths =
        {
            "Assets/Asset3D/Material/Grass_0.mat",
            "Assets/Asset3D/Material/Stylized Water 2.mat",
            "Assets/Tca/Material/StylizedGrass.mat",
            "Assets/Asset3D/Material/Outline.mat"
        };
        foreach (string path in matPaths)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || mat.shader == null || mat.shader.name == "Hidden/InternalErrorShader")
            {
                errors.Add($"Material invalid or error shader: {path}");
            }
        }
    }

    private static void CheckPrefabs(List<string> errors, List<string> warnings)
    {
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Tca/Prefabs", "Assets/Tca/PrefabAsset" });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                continue;
            }
            int missing = CountMissingScriptsRecursive(prefab);
            if (missing > 0)
            {
                warnings.Add($"Prefab '{path}' has {missing} missing script(s).");
            }
        }

        CheckHitableHp("Assets/Tca/Prefabs/DonePrefab/Birch.prefab", errors);
        CheckHitableHp("Assets/Tca/Prefabs/DonePrefab/DarkOak.prefab", errors);

        GameObject attackWarning = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tca/Prefabs/DonePrefab/AttackWarning.prefab");
        if (attackWarning != null)
        {
            Collider col = attackWarning.GetComponent<Collider>();
            if (col != null && col.enabled && !col.isTrigger)
            {
                errors.Add("AttackWarning.prefab collider is enabled and non-trigger (will block Player).");
            }
        }
    }

    private static void CheckHitableHp(string path, List<string> errors)
    {
        GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null)
        {
            errors.Add($"Missing prefab: {path}");
            return;
        }
        Hitable h = go.GetComponentInChildren<Hitable>(true);
        if (h == null || h.hp <= 0 || h.maxHp <= 0)
        {
            errors.Add($"Prefab '{path}' has invalid Hitable HP (hp={h?.hp}, maxHp={h?.maxHp}).");
        }
    }

    private static void CheckResourceGenerators(List<string> errors, List<string> warnings)
    {
        GameObject rg = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tca/Prefabs/ResourceGenerators.prefab");
        if (rg == null)
        {
            errors.Add("Missing Assets/Tca/Prefabs/ResourceGenerators.prefab.");
            return;
        }

        int groundMask = LayerMask.GetMask("Ground");
        foreach (ResourceGenerator gen in rg.GetComponentsInChildren<ResourceGenerator>(true))
        {
            if (gen.resourcePrefabs == null || gen.resourcePrefabs.Length == 0)
            {
                errors.Add($"ResourceGenerator '{gen.name}' has no resourcePrefabs.");
                continue;
            }
            foreach (var entry in gen.resourcePrefabs)
            {
                if (entry.prefab == null)
                {
                    errors.Add($"ResourceGenerator '{gen.name}' has a null prefab entry.");
                }
            }
        }

        CampSpawner camp = rg.GetComponentInChildren<CampSpawner>(true);
        if (camp == null)
        {
            errors.Add("CampSpawner missing in ResourceGenerators.prefab.");
        }
        else
        {
            if (camp.maxCaves != 1 || camp.minCaves != 1)
            {
                warnings.Add($"CampSpawner expected 1 village, found min={camp.minCaves}, max={camp.maxCaves}.");
            }
            if ((camp.whatIsTerrain.value & groundMask) == 0)
            {
                errors.Add("CampSpawner.whatIsTerrain does not include Ground layer.");
            }
            if (camp.structurePrefabs == null || camp.structurePrefabs.Length == 0 || camp.structurePrefabs[0].prefab == null)
            {
                errors.Add("CampSpawner has no valid Camp prefab assigned.");
            }
        }

        GuardianSpawner guardian = rg.GetComponentInChildren<GuardianSpawner>(true);
        if (guardian != null && guardian.enabled)
        {
            bool spawnsLiveBoss = guardian.structurePrefabs != null && guardian.structurePrefabs.Length > 0 &&
                guardian.structurePrefabs[0].prefab != null &&
                guardian.structurePrefabs[0].prefab.GetComponentInChildren<Guardian>() != null;
            if (spawnsLiveBoss)
            {
                errors.Add("GuardianSpawner points to live Guardian boss prefab instead of ShrineGuardian.");
            }
        }
    }

    private static void CheckGameplayScene(List<string> errors, List<string> warnings)
    {
        string scenePath = "Assets/SceneGamePlay/GameAfterLobby.unity";
        Scene activeBefore = SceneManager.GetActiveScene();
        bool alreadyLoaded = activeBefore.path == scenePath;

        Scene scene = alreadyLoaded
            ? activeBefore
            : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);

        try
        {
            GameObject[] roots = scene.GetRootGameObjects();
            int activeEventSystems = 0;
            ItemManager itemManager = null;
            GameManager gameManager = null;
            World world = null;

            foreach (GameObject root in roots)
            {
                foreach (EventSystem es in root.GetComponentsInChildren<EventSystem>(false))
                {
                    if (es.gameObject.activeInHierarchy && es.enabled)
                    {
                        activeEventSystems++;
                    }
                }
                if (itemManager == null) itemManager = root.GetComponentInChildren<ItemManager>(true);
                if (gameManager == null) gameManager = root.GetComponentInChildren<GameManager>(true);
                if (world == null) world = root.GetComponentInChildren<World>(true);
            }

            if (activeEventSystems != 1)
            {
                errors.Add($"Expected 1 active EventSystem in GameAfterLobby, found {activeEventSystems}.");
            }
            if (itemManager == null || itemManager.dropItem == null)
            {
                errors.Add("ItemManager or ItemManager.dropItem is null in GameAfterLobby.");
            }
            if (gameManager == null || gameManager.generateNavmesh == null)
            {
                errors.Add("GameManager or GameManager.generateNavmesh is null in GameAfterLobby.");
            }
            if (world == null)
            {
                errors.Add("World component not found in GameAfterLobby.");
            }
            else
            {
                Transform meshTf = world.transform.Find("Mesh");
                if (meshTf != null)
                {
                    if (meshTf.gameObject.layer != LayerMask.NameToLayer("Ground"))
                    {
                        errors.Add("World/Mesh is not on Ground layer.");
                    }
                    NavMeshSurface extraSurface = meshTf.GetComponent<NavMeshSurface>();
                    if (extraSurface != null && extraSurface.enabled)
                    {
                        errors.Add("Duplicate NavMeshSurface on World/Mesh is still enabled.");
                    }
                }
                if (world.GetComponentInChildren<GrassInstancer>(true) == null)
                {
                    warnings.Add("GrassInstancer not found under ===World===.");
                }
            }
        }
        finally
        {
            if (!alreadyLoaded && scene.IsValid())
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static int CountMissingScriptsRecursive(GameObject go)
    {
        int count = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
        foreach (Transform child in go.transform)
        {
            count += CountMissingScriptsRecursive(child.gameObject);
        }
        return count;
    }
}
