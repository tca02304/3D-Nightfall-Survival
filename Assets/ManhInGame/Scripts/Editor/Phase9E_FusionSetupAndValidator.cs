#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using DucThanh;
using Fusion;
using Fusion.Editor;
using Nightfall.Multiplayer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class Phase9E_FusionSetupAndValidator
{
    private delegate void AssertFn(bool condition, string name, string detail = "");

    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string MultiplayerRoomPrefabPath = "Assets/ManhInGame/Prefabs/MultiplayerRoomPanel.prefab";
    private const string PlayerAnimatorControllerPath = "Assets/Tca/Animations/PlayerHumanoid.controller";
    private const string SplashScenePath = "Assets/Hoanng/SPLASH/SPLASH.unity";
    private const string HomeScenePath = "Assets/Hoanng/Home/Home.unity";
    private const string GameplayScenePath = "Assets/SceneGamePlay/GamePlay.unity";

    [MenuItem("Tools/Nightfall/Phase 9E/Apply All Multiplayer Fixes, Rebuild Prefab Table & Validate")]
    public static void ApplyAllMultiplayerFixesAndVerifyBatch()
    {
        ApplyFusionSetup();
        NightfallMultiplayerLobbyBuilder.BuildAndWireHome();
        NetworkProjectConfigUtilities.RebuildPrefabTable();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        NightfallMultiplayerLobbyBuilder.ValidateLobby();
        ValidateFusionSetup();
    }

    [MenuItem("Tools/Nightfall/Phase 9E/Apply Fusion 2 Setup & Validate")]
    public static void ApplyAndValidateFusion()
    {
        ApplyFusionSetup();
        NetworkProjectConfigUtilities.RebuildPrefabTable();
        ValidateFusionSetup();
    }

    public static void ApplyFusionSetup()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ PHASE 9E FUSION 2 FULL MULTIPLAYER SETUP ================");

        RuntimeAnimatorController playerCtrl = NightfallMultiplayerLobbyBuilder.EnsurePlayerIdleStateOnController();

        // 1. Configure Assets/Tca/Player.prefab with NetworkObject, NetworkTransform, NetworkPlayerAuthorityBridge, FusionPlayerNetworkBehaviour
        GameObject playerRoot = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        if (playerRoot != null)
        {
            try
            {
                // Normalize root & visual local offsets so CharacterController + NetworkTransform never snap to stale coordinates
                playerRoot.transform.localPosition = Vector3.zero;
                playerRoot.transform.localRotation = Quaternion.identity;

                Transform holderTf = playerRoot.transform.Find("GameObject");
                if (holderTf != null)
                {
                    holderTf.localPosition = Vector3.zero;
                    holderTf.localRotation = Quaternion.identity;
                }

                Transform visualTf = playerRoot.transform.Find("GameObject/NewPlayerVisual") ?? playerRoot.transform.Find("GameObject/newPlayer");
                if (visualTf != null)
                {
                    visualTf.localPosition = Vector3.zero;
                    visualTf.localRotation = Quaternion.identity;
                }

                Animator rootAnim = playerRoot.GetComponent<Animator>();
                if (rootAnim != null)
                {
                    rootAnim.avatar = null; // Generic Rig (Avatar = None)
                    if (playerCtrl != null)
                        rootAnim.runtimeAnimatorController = playerCtrl;
                }

                if (playerRoot.GetComponent<NetworkObject>() == null)
                    playerRoot.AddComponent<NetworkObject>();

                if (playerRoot.GetComponent<NetworkTransform>() == null)
                    playerRoot.AddComponent<NetworkTransform>();

                if (playerRoot.GetComponent<NetworkPlayerAuthorityBridge>() == null)
                    playerRoot.AddComponent<NetworkPlayerAuthorityBridge>();

                if (playerRoot.GetComponent<FusionPlayerNetworkBehaviour>() == null)
                    playerRoot.AddComponent<FusionPlayerNetworkBehaviour>();

                PrefabUtility.SaveAsPrefabAsset(playerRoot, PlayerPrefabPath);
                sb.AppendLine("[OK] Configured Assets/Tca/Player.prefab with zeroed origin, Generic Rig Animator, NetworkObject, NetworkTransform, NetworkPlayerAuthorityBridge, FusionPlayerNetworkBehaviour");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(playerRoot);
            }
        }

        // Force reimport of Player.prefab so Fusion's NetworkObject baker populates NetworkedBehaviours immediately
        AssetDatabase.ImportAsset(PlayerPrefabPath, ImportAssetOptions.ForceUpdate);

        // 2. Configure SPLASH.unity NightfallMultiplayerManager with FusionSessionBackend & Player.prefab
        GameObject savedPlayerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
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
        mpSo.FindProperty("playerPrefab").objectReferenceValue = savedPlayerPrefab;
        mpSo.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(splash);
        EditorSceneManager.SaveScene(splash);
        sb.AppendLine("[OK] Wired FusionSessionBackend & Assets/Tca/Player.prefab onto SPLASH/NightfallMultiplayerManager");

        // 3. Configure GamePlay.unity: attach NetworkObject + FusionDayNightNetworkSync onto DayNightController & verify RandomMapManager
        Scene gameplay = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Single);
        var dayNight = UnityEngine.Object.FindFirstObjectByType<DayNightController>(FindObjectsInactive.Include);
        if (dayNight != null)
        {
            if (dayNight.GetComponent<NetworkObject>() == null)
                dayNight.gameObject.AddComponent<NetworkObject>();
            if (dayNight.GetComponent<FusionDayNightNetworkSync>() == null)
                dayNight.gameObject.AddComponent<FusionDayNightNetworkSync>();
            EditorUtility.SetDirty(dayNight.gameObject);
            sb.AppendLine("[OK] Wired NetworkObject + FusionDayNightNetworkSync onto DayNightController in GamePlay.unity");
        }

        var randomMap = UnityEngine.Object.FindFirstObjectByType<RandomMapManager>(FindObjectsInactive.Include);
        if (randomMap != null && savedPlayerPrefab != null)
        {
            randomMap.playerPrefab = savedPlayerPrefab;
            EditorUtility.SetDirty(randomMap);
        }

        EditorSceneManager.MarkSceneDirty(gameplay);
        EditorSceneManager.SaveScene(gameplay);

        // 4. Rebuild Photon Fusion 2 Prefab Table
        NetworkProjectConfigUtilities.RebuildPrefabTable();
        sb.AppendLine("[OK] Rebuilt Photon Fusion 2 Prefab Table");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(sb.ToString());
    }

    public static void ValidateFusionSetup()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ PHASE 9E FUSION 2 FULL VALIDATION ================");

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

        // 1. SDK & PhotonAppSettings check
        var mpTestGo = new GameObject("MpDiagTest", typeof(NightfallMultiplayerManager));
        var mpDiag = mpTestGo.GetComponent<NightfallMultiplayerManager>();
        InvokeMethod(mpDiag, "Awake");
        Assert(mpDiag.IsPhotonFusionSdkPresent && mpDiag.HasPhotonAppIdConfigured,
            "1. Fusion 2 SDK and PhotonAppSettings AppId detected",
            mpDiag.SdkDiagnosticMessage);
        UnityEngine.Object.DestroyImmediate(mpTestGo);

        // 2. Player.prefab Network components, baked NetworkedBehaviours, and PrefabTable ID check
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        var netObj = playerPrefab != null ? playerPrefab.GetComponent<NetworkObject>() : null;
        var netTrsp = playerPrefab != null ? playerPrefab.GetComponent<NetworkTransform>() : null;
        var netBeh = playerPrefab != null ? playerPrefab.GetComponent<FusionPlayerNetworkBehaviour>() : null;
        var authBridge = playerPrefab != null ? playerPrefab.GetComponent<NetworkPlayerAuthorityBridge>() : null;

        Assert(playerPrefab != null && netObj != null && netTrsp != null && netBeh != null && authBridge != null,
            "2.1 Assets/Tca/Player.prefab has NetworkObject, NetworkTransform, FusionPlayerNetworkBehaviour, NetworkPlayerAuthorityBridge");

        if (netObj != null)
        {
            var netObjSo = new SerializedObject(netObj);
            var nbProp = netObjSo.FindProperty("NetworkedBehaviours");
            int bakedCount = nbProp != null ? nbProp.arraySize : 0;
            Assert(bakedCount >= 2, "2.2 NetworkObject.NetworkedBehaviours baked on Player.prefab", $"count={bakedCount}");
        }

        bool inPrefabTable = NetworkProjectConfigUtilities.TryGetPrefabId(PlayerPrefabPath, out NetworkPrefabId prefabId) && prefabId.IsValid;
        Assert(inPrefabTable, "2.3 Assets/Tca/Player.prefab is registered in Photon Fusion 2 Prefab Table", $"prefabId={prefabId}");

        // 3. Authority isolation verification on instantiated Player.prefab (Remote vs Local)
        if (playerPrefab != null)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject remoteInst = UnityEngine.Object.Instantiate(playerPrefab);
            GameObject localInst = UnityEngine.Object.Instantiate(playerPrefab);
            try
            {
                var remoteBridge = remoteInst.GetComponent<NetworkPlayerAuthorityBridge>();
                var localBridge = localInst.GetComponent<NetworkPlayerAuthorityBridge>();

                remoteBridge.ConfigureAuthority(local: false, stateAuthority: false, playerId: 2, nickname: "RemotePeer");
                localBridge.ConfigureAuthority(local: true, stateAuthority: true, playerId: 1, nickname: "LocalOwner");

                bool remoteCamerasOff = true;
                foreach (var c in remoteInst.GetComponentsInChildren<Camera>(true))
                    if (c.enabled) remoteCamerasOff = false;

                bool remoteListenersOff = true;
                foreach (var al in remoteInst.GetComponentsInChildren<AudioListener>(true))
                    if (al.enabled) remoteListenersOff = false;

                Transform remoteHud = remoteInst.transform.Find("HUDCanvas");
                Transform localHud = localInst.transform.Find("HUDCanvas");
                bool hudIsolated = remoteHud != null && !remoteHud.gameObject.activeSelf &&
                                   localHud != null && localHud.gameObject.activeSelf;

                var remoteFpc = remoteInst.GetComponent<FirstPersonCamera>();
                var localFpc = localInst.GetComponent<FirstPersonCamera>();
                bool fpcIsolated = remoteFpc != null && !remoteFpc.enabled && !remoteFpc.HasLocalInputAuthority &&
                                   localFpc != null && localFpc.enabled && localFpc.HasLocalInputAuthority;

                Assert(remoteCamerasOff && remoteListenersOff && hudIsolated && fpcIsolated &&
                       NetworkPlayerAuthorityBridge.LocalInstance == localBridge,
                    "3. HasInputAuthority isolation disables all remote Cameras/AudioListeners/HUDCanvas/MouseLook & binds local owner");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(remoteInst);
                UnityEngine.Object.DestroyImmediate(localInst);
            }
        }

        // 4. SPLASH.unity NightfallMultiplayerManager + FusionSessionBackend check
        Scene splash = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
        var splashMp = UnityEngine.Object.FindFirstObjectByType<NightfallMultiplayerManager>(FindObjectsInactive.Include);
        Assert(splashMp != null && splashMp.GetComponent<FusionSessionBackend>() != null && splashMp.PlayerPrefab == playerPrefab,
            "4. SPLASH.unity NightfallMultiplayerManager has FusionSessionBackend and Assets/Tca/Player.prefab assigned");

        // 5. GamePlay.unity DayNightController FusionDayNightNetworkSync check
        Scene gameplay = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Single);
        var gpDayNight = UnityEngine.Object.FindFirstObjectByType<DayNightController>(FindObjectsInactive.Include);
        Assert(gpDayNight != null &&
               gpDayNight.GetComponent<NetworkObject>() != null &&
               gpDayNight.GetComponent<FusionDayNightNetworkSync>() != null,
            "5. GamePlay.unity DayNightController has NetworkObject and FusionDayNightNetworkSync attached");

        // 6. Missing script & broken reference check across Player.prefab, MultiplayerRoomPanel.prefab & all 3 build scenes
        var roomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MultiplayerRoomPrefabPath);
        int playerMissing = CountMissingScriptsRecursive(playerPrefab);
        int roomMissing = CountMissingScriptsRecursive(roomPrefab);
        int playerBrokenRefs = CountBrokenObjectReferences(playerPrefab);
        int roomBrokenRefs = CountBrokenObjectReferences(roomPrefab);

        Assert(playerMissing == 0 && playerBrokenRefs == 0,
            "6.1 Zero missing scripts or broken Missing References on Assets/Tca/Player.prefab",
            $"missingScripts={playerMissing}, brokenRefs={playerBrokenRefs}");
        Assert(roomPrefab != null && roomMissing == 0 && roomBrokenRefs == 0,
            "6.2 Zero missing scripts or broken Missing References on MultiplayerRoomPanel.prefab",
            $"missingScripts={roomMissing}, brokenRefs={roomBrokenRefs}");

        foreach (var sp in new[] { SplashScenePath, HomeScenePath, GameplayScenePath })
        {
            Scene s = EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            int m = 0;
            foreach (var r in s.GetRootGameObjects()) m += CountMissingScriptsRecursive(r);
            Assert(m == 0, $"6.3 Zero missing scripts in {Path.GetFileName(sp)}", $"missing={m}");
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

    /// <summary>
    /// Detects genuine "Missing (Object)" references (non-zero instanceID whose objectReferenceValue is null).
    /// </summary>
    private static int CountBrokenObjectReferences(GameObject root)
    {
        if (root == null) return -1;
        int broken = 0;
        foreach (var comp in root.GetComponentsInChildren<Component>(true))
        {
            if (comp == null) { broken++; continue; }
            var so = new SerializedObject(comp);
            var it = so.GetIterator();
            bool enterChildren = true;
            while (it.NextVisible(enterChildren))
            {
                enterChildren = true;
                if (it.propertyType == SerializedPropertyType.ObjectReference &&
                    it.objectReferenceValue == null &&
                    it.objectReferenceInstanceIDValue != 0)
                {
                    Debug.LogWarning($"[MissingRef] {comp.gameObject.name}.{comp.GetType().Name}.{it.propertyPath}");
                    broken++;
                }
            }
        }
        return broken;
    }

    private static void InvokeMethod(object obj, string methodName)
    {
        if (obj == null) return;
        var m = obj.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        m?.Invoke(obj, null);
    }
}
#endif
