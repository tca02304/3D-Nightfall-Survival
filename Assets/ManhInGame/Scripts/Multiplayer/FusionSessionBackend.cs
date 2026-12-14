using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Photon Fusion 2.0.12 session backend implementing Host Mode (Host / Client / AutoHostOrClient Quick Join).
    /// Manages a single NetworkRunner lifecycle, scene synchronization, player spawn/despawn,
    /// roster updates, and error/disconnect recovery without touching single-player flow when offline.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FusionSessionBackend : MonoBehaviour, INetworkSessionBackend, INetworkRunnerCallbacks
    {
        private readonly List<NetworkPlayerSummary> players = new List<NetworkPlayerSummary>();
        private readonly Dictionary<PlayerRef, string> playerNicknames = new Dictionary<PlayerRef, string>();
        private readonly Dictionary<PlayerRef, NetworkObject> spawnedPlayers = new Dictionary<PlayerRef, NetworkObject>();

        private NightfallMultiplayerManager manager;
        private NetworkRunner runner;
        private NetworkSceneManagerDefault sceneManager;
        private MultiplayerConnectionState state = MultiplayerConnectionState.Offline;
        private string currentRoomName = string.Empty;
        private string localNickname = "Survivor";
        private int mapSeed;
        private bool isStartingOrShuttingDown;
        private Coroutine pendingSpawnCoroutine;

        public string BackendName => "Photon Fusion 2 (Host Mode)";
        public bool IsSdkInstalled => manager != null && manager.IsPhotonFusionSdkPresent;
        public bool HasValidAppConfiguration => manager != null && manager.HasPhotonAppIdConfigured;
        public string ConfigurationWarning => manager != null ? manager.SdkDiagnosticMessage : string.Empty;
        public MultiplayerConnectionState State => state;
        public string CurrentRoomName => currentRoomName;
        public int LocalPlayerId => runner != null && runner.IsRunning ? runner.LocalPlayer.PlayerId : 0;
        public int MapSeed => mapSeed;
        public IReadOnlyList<NetworkPlayerSummary> Players => players;
        public NetworkRunner Runner => runner;

        public event Action<MultiplayerConnectionState, string> OnStateChanged;
        public event Action<IReadOnlyList<NetworkPlayerSummary>> OnPlayersChanged;
        public event Action<string> OnPickupClaimedRemote;

        private void Awake()
        {
            manager = GetComponent<NightfallMultiplayerManager>() ?? NightfallMultiplayerManager.Instance;
        }

        private void OnDestroy()
        {
            if (pendingSpawnCoroutine != null)
            {
                StopCoroutine(pendingSpawnCoroutine);
                pendingSpawnCoroutine = null;
            }
            CleanupRunnerImmediate();
        }

        public void CreateOrJoinRoom(string roomName, string nickname, MultiplayerSessionMode mode, int maxPlayers)
        {
            if (isStartingOrShuttingDown || state == MultiplayerConnectionState.Connecting)
            {
                SetState(MultiplayerConnectionState.Connecting, "Connection already in progress...");
                return;
            }

            if (manager == null)
                manager = GetComponent<NightfallMultiplayerManager>() ?? NightfallMultiplayerManager.Instance;

            if (manager != null)
                manager.DetectInstalledNetworkingSdks();

            if (manager == null || !manager.IsPhotonFusionSdkPresent || !manager.HasPhotonAppIdConfigured)
            {
                string warning = manager != null ? manager.SdkDiagnosticMessage : "Missing Photon Fusion configuration.";
                SetState(MultiplayerConnectionState.Error, warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(roomName))
            {
                SetState(MultiplayerConnectionState.Error, "Room Name cannot be empty.");
                return;
            }

            localNickname = string.IsNullOrWhiteSpace(nickname)
                ? "Survivor_" + UnityEngine.Random.Range(100, 999)
                : nickname.Trim();

            GameMode fusionMode = mode switch
            {
                MultiplayerSessionMode.Host => GameMode.Host,
                MultiplayerSessionMode.Client => GameMode.Client,
                _ => GameMode.AutoHostOrClient
            };

            _ = StartSessionAsync(roomName.Trim(), fusionMode, Mathf.Clamp(maxPlayers, 2, 8));
        }

        public void LeaveRoom()
        {
            if (isStartingOrShuttingDown) return;
            _ = ShutdownSessionAsync("Left room.");
        }

        public void BroadcastPickupClaim(string pickupKey)
        {
            if (runner == null || !runner.IsRunning || string.IsNullOrEmpty(pickupKey))
                return;

            var localBehaviour = GetLocalPlayerNetworkBehaviour();
            if (localBehaviour != null)
                localBehaviour.NotifyPickupClaimFromLocal(pickupKey);
        }

        public void LoadGameplayScene(string sceneName)
        {
            if (runner == null || !runner.IsRunning)
            {
                SetState(MultiplayerConnectionState.Error, "Not connected to a Fusion session.");
                return;
            }

            if (!runner.IsServer)
            {
                SetState(state, "Waiting for Host to start GamePlay...");
                return;
            }

            if (string.IsNullOrWhiteSpace(sceneName))
                sceneName = "GamePlay";

            int buildIndex = SceneUtility.GetBuildIndexByScenePath(sceneName);
            if (buildIndex < 0)
            {
                // Try matching by scene name in Build Settings
                for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
                {
                    string path = SceneUtility.GetScenePathByBuildIndex(i);
                    string nameOnly = System.IO.Path.GetFileNameWithoutExtension(path);
                    if (string.Equals(nameOnly, sceneName, StringComparison.OrdinalIgnoreCase))
                    {
                        buildIndex = i;
                        break;
                    }
                }
            }

            if (buildIndex >= 0)
                runner.LoadScene(SceneRef.FromIndex(buildIndex), LoadSceneMode.Single);
            else
                runner.LoadScene(sceneName, LoadSceneMode.Single);
        }

        private async Task StartSessionAsync(string roomName, GameMode gameMode, int maxPlayers)
        {
            isStartingOrShuttingDown = true;
            try
            {
                await ShutdownRunnerIfExistsAsync();

                SetState(MultiplayerConnectionState.Connecting, $"Connecting ({gameMode}) to '{roomName}'...");

                var runnerGo = new GameObject("NightfallNetworkRunner");
                DontDestroyOnLoad(runnerGo);

                runner = runnerGo.AddComponent<NetworkRunner>();
                runner.ProvideInput = true;
                runner.AddCallbacks(this);

                sceneManager = runnerGo.AddComponent<NetworkSceneManagerDefault>();
                sceneManager.IsSceneTakeOverEnabled = true;

                int activeBuildIndex = SceneManager.GetActiveScene().buildIndex;
                SceneRef currentSceneRef = activeBuildIndex >= 0 ? SceneRef.FromIndex(activeBuildIndex) : default;

                if (gameMode == GameMode.Host || gameMode == GameMode.AutoHostOrClient)
                    mapSeed = UnityEngine.Random.Range(100000, 999999);

                var args = new StartGameArgs
                {
                    GameMode = gameMode,
                    SessionName = roomName,
                    PlayerCount = maxPlayers,
                    Scene = currentSceneRef,
                    SceneManager = sceneManager
                };

                StartGameResult result = await runner.StartGame(args);
                if (!result.Ok)
                {
                    string reason = !string.IsNullOrEmpty(result.ErrorMessage)
                        ? result.ErrorMessage
                        : result.ShutdownReason.ToString();
                    Debug.LogWarning($"[FusionSessionBackend] StartGame failed: {reason}", this);
                    CleanupRunnerImmediate();
                    SetState(MultiplayerConnectionState.Error, $"Failed to join/create room: {reason}");
                    return;
                }

                currentRoomName = runner.SessionInfo.IsValid && !string.IsNullOrEmpty(runner.SessionInfo.Name)
                    ? runner.SessionInfo.Name
                    : roomName;

                RebuildRoster();
                SetState(MultiplayerConnectionState.InRoom,
                    runner.IsServer ? $"Hosting '{currentRoomName}'" : $"Joined '{currentRoomName}'");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[FusionSessionBackend] Exception starting session: {ex.Message}", this);
                CleanupRunnerImmediate();
                SetState(MultiplayerConnectionState.Error, ex.Message);
            }
            finally
            {
                isStartingOrShuttingDown = false;
            }
        }

        private async Task ShutdownSessionAsync(string reasonMessage)
        {
            isStartingOrShuttingDown = true;
            try
            {
                SetState(MultiplayerConnectionState.Disconnecting, "Disconnecting...");
                await ShutdownRunnerIfExistsAsync();
                SetState(MultiplayerConnectionState.Offline, reasonMessage);
            }
            finally
            {
                isStartingOrShuttingDown = false;
            }
        }

        private async Task ShutdownRunnerIfExistsAsync()
        {
            if (pendingSpawnCoroutine != null)
            {
                StopCoroutine(pendingSpawnCoroutine);
                pendingSpawnCoroutine = null;
            }

            if (runner != null)
            {
                runner.RemoveCallbacks(this);
                if (runner.IsRunning)
                    await runner.Shutdown(destroyGameObject: true);
                else
                    Destroy(runner.gameObject);
            }

            runner = null;
            sceneManager = null;
            currentRoomName = string.Empty;
            playerNicknames.Clear();
            spawnedPlayers.Clear();
            players.Clear();
            NetworkWorldPickupRegistry.Clear();
            OnPlayersChanged?.Invoke(players);
        }

        private void CleanupRunnerImmediate()
        {
            if (runner != null)
            {
                runner.RemoveCallbacks(this);
                if (runner.gameObject != null)
                    Destroy(runner.gameObject);
            }
            runner = null;
            sceneManager = null;
            currentRoomName = string.Empty;
            playerNicknames.Clear();
            spawnedPlayers.Clear();
            players.Clear();
        }

        private void SetState(MultiplayerConnectionState newState, string message)
        {
            state = newState;
            OnStateChanged?.Invoke(state, message);
        }

        private void RebuildRoster()
        {
            players.Clear();
            if (runner != null && runner.IsRunning)
            {
                foreach (PlayerRef pRef in runner.ActivePlayers)
                {
                    bool isLocal = pRef == runner.LocalPlayer;
                    string nick = playerNicknames.TryGetValue(pRef, out string known) && !string.IsNullOrWhiteSpace(known)
                        ? known
                        : (isLocal ? localNickname : $"Player_{pRef.PlayerId}");

                    bool isHost = runner.IsServer ? isLocal : pRef.PlayerId == 1;
                    players.Add(new NetworkPlayerSummary
                    {
                        playerId = pRef.PlayerId,
                        nickname = nick,
                        isLocal = isLocal,
                        isHost = isHost
                    });
                }
            }
            OnPlayersChanged?.Invoke(players);
        }

        internal void UpdatePlayerNickname(PlayerRef player, string nickname)
        {
            if (string.IsNullOrWhiteSpace(nickname)) return;
            playerNicknames[player] = nickname.Trim();
            RebuildRoster();
        }

        internal void SetSyncedMapSeed(int seed)
        {
            if (seed != 0)
                mapSeed = seed;
        }

        internal void RaiseRemotePickupClaimed(string pickupKey)
        {
            OnPickupClaimedRemote?.Invoke(pickupKey);
        }

        private FusionPlayerNetworkBehaviour GetLocalPlayerNetworkBehaviour()
        {
            if (runner == null || !runner.IsRunning) return null;
            if (runner.TryGetPlayerObject(runner.LocalPlayer, out NetworkObject netObj) && netObj != null)
                return netObj.GetComponent<FusionPlayerNetworkBehaviour>();

            foreach (var b in FindObjectsByType<FusionPlayerNetworkBehaviour>(FindObjectsSortMode.None))
            {
                if (b.HasInputAuthority)
                    return b;
            }
            return null;
        }

        private void TryBeginSpawnPlayersInGameplay()
        {
            if (runner == null || !runner.IsRunning || !runner.IsServer)
                return;

            if (!string.Equals(SceneManager.GetActiveScene().name, "GamePlay", StringComparison.OrdinalIgnoreCase))
                return;

            if (pendingSpawnCoroutine != null)
                StopCoroutine(pendingSpawnCoroutine);
            pendingSpawnCoroutine = StartCoroutine(SpawnActivePlayersWhenReady());
        }

        private IEnumerator SpawnActivePlayersWhenReady()
        {
            float deadline = Time.realtimeSinceStartup + 8f;
            RandomMapManager mapMgr = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                mapMgr = FindFirstObjectByType<RandomMapManager>();
                if (mapMgr != null && mapMgr.HasResolvedSpawnTransform)
                    break;
                yield return null;
            }

            if (runner == null || !runner.IsRunning || !runner.IsServer)
            {
                pendingSpawnCoroutine = null;
                yield break;
            }

            GameObject prefab = manager != null && manager.PlayerPrefab != null
                ? manager.PlayerPrefab
                : (mapMgr != null ? mapMgr.playerPrefab : null);

            if (prefab == null || prefab.GetComponent<NetworkObject>() == null)
            {
                Debug.LogError("[FusionSessionBackend] Player prefab is missing or lacks NetworkObject!", this);
                pendingSpawnCoroutine = null;
                yield break;
            }

            Vector3 basePos = mapMgr != null && mapMgr.HasResolvedSpawnTransform
                ? mapMgr.LastResolvedSpawnPosition
                : new Vector3(0f, 3f, 0f);
            Quaternion baseRot = mapMgr != null && mapMgr.HasResolvedSpawnTransform
                ? mapMgr.LastResolvedSpawnRotation
                : Quaternion.identity;

            int index = 0;
            foreach (PlayerRef pRef in runner.ActivePlayers)
            {
                if (spawnedPlayers.TryGetValue(pRef, out NetworkObject existing) && existing != null)
                {
                    index++;
                    continue;
                }

                // Spread players slightly on spawn so they don't overlap on the exact same capsule center.
                float angle = index * 1.25f;
                Vector3 offset = index == 0
                    ? Vector3.zero
                    : new Vector3(Mathf.Cos(angle) * 2.0f, 0f, Mathf.Sin(angle) * 2.0f);

                NetworkObject spawned = runner.Spawn(prefab, basePos + offset, baseRot, pRef);
                if (spawned != null)
                {
                    spawnedPlayers[pRef] = spawned;
                    runner.SetPlayerObject(pRef, spawned);
                }
                index++;
            }

            pendingSpawnCoroutine = null;
        }

        // =====================================================================
        // INetworkRunnerCallbacks (Fusion 2.0.12)
        // =====================================================================
        public void OnPlayerJoined(NetworkRunner r, PlayerRef player)
        {
            if (player == r.LocalPlayer)
                playerNicknames[player] = localNickname;

            RebuildRoster();

            if (r.IsServer)
                TryBeginSpawnPlayersInGameplay();
        }

        public void OnPlayerLeft(NetworkRunner r, PlayerRef player)
        {
            playerNicknames.Remove(player);
            if (r.IsServer && spawnedPlayers.TryGetValue(player, out NetworkObject netObj))
            {
                spawnedPlayers.Remove(player);
                if (netObj != null && netObj.IsValid)
                    r.Despawn(netObj);
            }
            RebuildRoster();
        }

        public void OnSceneLoadDone(NetworkRunner r)
        {
            if (r.IsServer)
                TryBeginSpawnPlayersInGameplay();
        }

        public void OnShutdown(NetworkRunner r, ShutdownReason shutdownReason)
        {
            bool wasError = shutdownReason != ShutdownReason.Ok;
            CleanupRunnerImmediate();
            OnPlayersChanged?.Invoke(players);
            SetState(
                wasError ? MultiplayerConnectionState.Error : MultiplayerConnectionState.Offline,
                wasError ? $"Disconnected: {shutdownReason}" : "Offline");
        }

        public void OnDisconnectedFromServer(NetworkRunner r, NetDisconnectReason reason)
        {
            CleanupRunnerImmediate();
            OnPlayersChanged?.Invoke(players);
            SetState(MultiplayerConnectionState.Error, $"Disconnected from server: {reason}");
        }

        public void OnConnectFailed(NetworkRunner r, NetAddress remoteAddress, NetConnectFailedReason reason)
        {
            CleanupRunnerImmediate();
            OnPlayersChanged?.Invoke(players);
            SetState(MultiplayerConnectionState.Error, $"Connection failed: {reason}");
        }

        public void OnConnectedToServer(NetworkRunner r) { }
        public void OnConnectRequest(NetworkRunner r, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) => request.Accept();
        public void OnInput(NetworkRunner r, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner r, PlayerRef player, NetworkInput input) { }
        public void OnUserSimulationMessage(NetworkRunner r, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner r, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner r, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner r, HostMigrationToken hostMigrationToken) { }
        public void OnSceneLoadStart(NetworkRunner r) { }
        public void OnReliableDataReceived(NetworkRunner r, PlayerRef player, ReliableKey key, ArraySegment<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner r, PlayerRef player, ReliableKey key, float progress) { }
        public void OnObjectExitAOI(NetworkRunner r, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner r, NetworkObject obj, PlayerRef player) { }
    }
}
