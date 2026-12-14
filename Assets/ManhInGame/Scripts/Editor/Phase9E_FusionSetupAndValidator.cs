#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Fusion;
using Nightfall.Multiplayer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class Phase9E_FusionSetupAndValidator
{
    private delegate void AssertFn(bool condition, string name, string detail = "");

    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string SplashScenePath = "Assets/Hoanng/SPLASH/SPLASH.unity";
    private const string HomeScenePath = "Assets/Hoanng/Home/Home.unity";
    private const string GameplayScenePath = "Assets/SceneGamePlay/GamePlay.unity";

    [MenuItem("Tools/Nightfall/Phase 9E/Apply Fusion 2 Setup & Validate")]
    public static void ApplyAndValidateFusion()
    {
        ApplyFusionSetup();
        ValidateFusionSetup();
    }

    public static void ApplyFusionSetup()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ PHASE 9E FUSION 2 SETUP ================");

        // 1. Configure Player.prefab with NetworkObject, NetworkTransform, FusionPlayerNetworkBehaviour
        GameObject playerRoot = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        if (playerRoot != null)
        {
            try
            {
                if (playerRoot.GetComponent<NetworkObject>() == null)
                    playerRoot.AddComponent<NetworkObject>();

                if (playerRoot.GetComponent<NetworkTransform>() == null)
                    playerRoot.AddComponent<NetworkTransform>();

                if (playerRoot.GetComponent<NetworkPlayerAuthorityBridge>() == null)
                    playerRoot.AddComponent<NetworkPlayerAuthorityBridge>();

                if (playerRoot.GetComponent<FusionPlayerNetworkBehaviour>() == null)
                    playerRoot.AddComponent<FusionPlayerNetworkBehaviour>();

                PrefabUtility.SaveAsPrefabAsset(playerRoot, PlayerPrefabPath);
                sb.AppendLine("[OK] Configured Player.prefab with NetworkObject, NetworkTransform, NetworkPlayerAuthorityBridge, FusionPlayerNetworkBehaviour");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(playerRoot);
            }
        }

        // 2. Configure SPLASH.unity NightfallMultiplayerManager with FusionSessionBackend
        Scene splash = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        var mpMgr = UnityEngine.Object.FindFirstObjectByType<NightfallMultiplayerManager>(FindObjectsInactive.Include);
        if (mpMgr == null)
        {
            var go = new GameObject("NightfallMultiplayerManager");
            mpMgr = go.AddComponent<NightfallMultiplayerManager>();
        }
        if (mpMgr.GetComponent<FusionSessionBackend>() == null)
            mpMgr.gameObject.AddComponent<FusionSessionBackend>();

        var mpSo = new SerializedObject(mpMgr);
        mpSo.FindProperty("playerPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        mpSo.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(splash);
        EditorSceneManager.SaveScene(splash);
        sb.AppendLine("[OK] Wired FusionSessionBackend onto SPLASH/NightfallMultiplayerManager");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(sb.ToString());
    }

    public static void ValidateFusionSetup()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ PHASE 9E FUSION 2 VALIDATION ================");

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

        // 1. SDK & PhotonAppSettings check (never logs AppId value)
        var mpTestGo = new GameObject("MpDiagTest", typeof(NightfallMultiplayerManager));
        var mpDiag = mpTestGo.GetComponent<NightfallMultiplayerManager>();
        InvokeMethod(mpDiag, "Awake");
        Assert(mpDiag.IsPhotonFusionSdkPresent && mpDiag.HasPhotonAppIdConfigured,
            "Fusion 2 SDK and PhotonAppSettings AppId detected",
            mpDiag.SdkDiagnosticMessage);
        UnityEngine.Object.DestroyImmediate(mpTestGo);

        // 2. Player.prefab Network components check
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert(playerPrefab != null &&
               playerPrefab.GetComponent<NetworkObject>() != null &&
               playerPrefab.GetComponent<NetworkTransform>() != null &&
               playerPrefab.GetComponent<FusionPlayerNetworkBehaviour>() != null &&
               playerPrefab.GetComponent<NetworkPlayerAuthorityBridge>() != null,
            "Player.prefab has NetworkObject, NetworkTransform, FusionPlayerNetworkBehaviour, NetworkPlayerAuthorityBridge");

        // 3. SPLASH.unity NightfallMultiplayerManager + FusionSessionBackend check
        Scene splash = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        var splashMp = UnityEngine.Object.FindFirstObjectByType<NightfallMultiplayerManager>(FindObjectsInactive.Include);
        Assert(splashMp != null && splashMp.GetComponent<FusionSessionBackend>() != null && splashMp.PlayerPrefab != null,
            "SPLASH.unity NightfallMultiplayerManager has FusionSessionBackend and PlayerPrefab assigned");

        // 4. Authoritative Pickup Registry prevents double-claim
        NetworkWorldPickupRegistry.Clear();
        string testKey = NetworkWorldPickupRegistry.ComputeKey("ligon_mushroom", new Vector3(10f, 0f, 15f));
        bool firstClaim = NetworkWorldPickupRegistry.TryAuthoritativeClaim(testKey);
        bool secondClaim = NetworkWorldPickupRegistry.TryAuthoritativeClaim(testKey);
        Assert(firstClaim && !secondClaim,
            "NetworkWorldPickupRegistry.TryAuthoritativeClaim atomically prevents two players from collecting the same item");
        NetworkWorldPickupRegistry.Clear();

        // 5. Missing script check across Player.prefab & all 3 scenes
        int playerMissing = CountMissingScriptsRecursive(playerPrefab);
        Assert(playerMissing == 0, "Zero missing scripts on Player.prefab", $"missing={playerMissing}");

        foreach (var sp in new[] { SplashScenePath, HomeScenePath, GameplayScenePath })
        {
            Scene s = EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            int m = 0;
            foreach (var r in s.GetRootGameObjects()) m += CountMissingScriptsRecursive(r);
            Assert(m == 0, $"Zero missing scripts in {Path.GetFileName(sp)}", $"missing={m}");
        }

        sb.AppendLine($"================ RESULT: {(failures.Count == 0 ? "ALL PASSED (0 failures)" : failures.Count + " FAILED")} ================");
        Debug.Log(sb.ToString());
        if (failures.Count > 0)
            throw new Exception($"Phase 9E validation failed with {failures.Count} error(s):\n" + string.Join("\n", failures));
    }

    private static int CountMissingScriptsRecursive(GameObject go)
    {
        if (go == null) return -1;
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
