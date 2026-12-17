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
        private static readonly ReliableKey LobbyProfileKey = ReliableKey.FromInts(0x4E46, 0x4C4F, 0x4242, 0x5901);

        private readonly List<NetworkPlayerSummary> players = new List<NetworkPlayerSummary>();
        private readonly Dictionary<PlayerRef, string> playerNicknames = new Dictionary<PlayerRef, string>();
        private readonly Dictionary<PlayerRef, int> playerColors = new Dictionary<PlayerRef, int>();
        private readonly Dictionary<PlayerRef, bool> playerReadyStates = new Dictionary<PlayerRef, bool>();
        private readonly Dictionary<PlayerRef, NetworkObject> spawnedPlayers = new Dictionary<PlayerRef, NetworkObject>();

        private NightfallMultiplayerManager manager;
        private NetworkRunner runner;
        private NetworkSceneManagerDefault sceneManager;
        private MultiplayerConnectionState state = MultiplayerConnectionState.Offline;
        private string currentRoomName = string.Empty;
        private string localNickname = "Survivor";
        private int localColorIndex;
        private bool localReady;
        private int mapSeed;
        private int sessionGeneration;
        private Task activeTransitionTask;
        private Coroutine pendingSpawnCoroutine;

        public string BackendName => "Photon Fusion 2 (Host Mode)";
        public bool IsSdkInstalled => manager != null && manager.IsPhotonFusionSdkPresent;
        public bool HasValidAppConfiguration => manager != null && manager.HasPhotonAppIdConfigured;
        public string ConfigurationWarning => manager != null ? manager.SdkDiagnosticMessage : string.Empty;
        public MultiplayerConnectionState State => state;
        public string CurrentRoomName => currentRoomName;
        public int LocalPlayerId => runner != null && runner.IsRunning ? runner.LocalPlayer.PlayerId : 0;
        public bool LocalIsReady => runner != null && runner.IsRunning && runner.IsServer ? true : localReady;
        public int MapSeed => mapSeed;
        public IReadOnlyList<NetworkPlayerSummary> Players => players;
        public NetworkRunner Runner => runner;

        public event Action<MultiplayerConnectionState, string> OnStateChanged;
        public event Action<IReadOnlyList<NetworkPlayerSummary>> OnPlayersChanged;
        public event Action<string> OnPickupClaimedRemote;

        private void Awake()
        {
            manager = GetComponent<NightfallMultiplayerManager>() ?? NightfallMultiplayerManager.Instance;
            localColorIndex = PlayerColorCustomization.GetSavedColorIndex();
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

            string normalizedCode = NightfallMultiplayerManager.NormalizeRoomCode(roomName);
            if (string.IsNullOrWhiteSpace(normalizedCode))
            {
                SetState(MultiplayerConnectionState.Error, "Room Code cannot be empty.");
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

            int myGen = ++sessionGeneration;
            activeTransitionTask = StartSessionQueuedAsync(myGen, normalizedCode, fusionMode, Mathf.Clamp(maxPlayers, 2, 8), activeTransitionTask);
        }

        public void LeaveRoom()
        {
            _ = LeaveRoomAsync();
        }

        public async Task LeaveRoomAsync()
        {
            int myGen = ++sessionGeneration;
            Task shutdownTask = ShutdownSessionQueuedAsync(myGen, "Left room.", activeTransitionTask);
            activeTransitionTask = shutdownTask;
            await shutdownTask;
        }

        public void SetLocalPlayerColor(int colorIndex)
        {
            localColorIndex = PlayerColorCustomization.ClampIndex(colorIndex);
            PlayerColorCustomization.SaveColorIndex(localColorIndex);

            if (runner != null && runner.IsRunning)
            {
                playerColors[runner.LocalPlayer] = localColorIndex;
                BroadcastProfileUpdate(runner.LocalPlayer, localNickname, localColorIndex, LocalIsReady);

                var localBehaviour = GetLocalPlayerNetworkBehaviour();
                if (localBehaviour != null)
                    localBehaviour.ApplyLocalColorChange(localColorIndex);

                RebuildRoster();
            }
        }

        public void SetLocalPlayerReady(bool isReady)
        {
            localReady = isReady;
            if (runner != null && runner.IsRunning)
            {
                bool effectiveReady = runner.IsServer ? true : localReady;
                playerReadyStates[runner.LocalPlayer] = effectiveReady;
                BroadcastProfileUpdate(runner.LocalPlayer, localNickname, localColorIndex, effectiveReady);
                RebuildRoster();
            }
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

        private async Task StartSessionQueuedAsync(int myGen, string roomName, GameMode gameMode, int maxPlayers, Task previousTask)
        {
            if (previousTask != null)
            {
                try { await previousTask; } catch { /* previous transition handled its own error */ }
            }
            if (myGen != sessionGeneration || this == null) return;

            try
            {
                // Cleanly leave any currently active room (e.g. auto-created Host room) before connecting to target code
                if (runner != null)
                    SetState(MultiplayerConnectionState.Disconnecting, $"Switching to room {roomName}...");
                await ShutdownRunnerIfExistsAsync();

                if (myGen != sessionGeneration || this == null) return;

                localReady = false;
                currentRoomName = roomName;
                SetState(MultiplayerConnectionState.Connecting,
                    gameMode == GameMode.Client ? $"Joining room {roomName}..." : $"Creating room {roomName}...");

                var runnerGo = new GameObject("NightfallNetworkRunner");
                DontDestroyOnLoad(runnerGo);

                var newRunner = runnerGo.AddComponent<NetworkRunner>();
                runner = newRunner;
                newRunner.ProvideInput = true;
                newRunner.AddCallbacks(this);

                sceneManager = runnerGo.AddComponent<NetworkSceneManagerDefault>();
                sceneManager.IsSceneTakeOverEnabled = true;

                int activeBuildIndex = SceneManager.GetActiveScene().buildIndex;
                SceneRef currentSceneRef = activeBuildIndex >= 0 ? SceneRef.FromIndex(activeBuildIndex) : default;

                Dictionary<string, SessionProperty> sessionProps = null;
                if (gameMode == GameMode.Host || gameMode == GameMode.AutoHostOrClient)
                {
                    mapSeed = UnityEngine.Random.Range(100000, 999999);
                    sessionProps = new Dictionary<string, SessionProperty>
                    {
                        ["mapSeed"] = mapSeed
                    };
                }

                var args = new StartGameArgs
                {
                    GameMode = gameMode,
                    SessionName = roomName,
                    PlayerCount = maxPlayers,
                    Scene = currentSceneRef,
                    SceneManager = sceneManager,
                    SessionProperties = sessionProps
                };

                StartGameResult result = await newRunner.StartGame(args);

                if (myGen != sessionGeneration || this == null)
                {
                    // Superseded while connecting (e.g. player immediately joined another code or exited lobby)
                    if (newRunner != null)
                    {
                        newRunner.RemoveCallbacks(this);
                        if (newRunner.IsRunning)
                            await newRunner.Shutdown(destroyGameObject: true);
                        else if (newRunner.gameObject != null)
                            Destroy(newRunner.gameObject);
                    }
                    if (runner == newRunner) runner = null;
                    return;
                }

                if (!result.Ok)
                {
                    string reason = !string.IsNullOrEmpty(result.ErrorMessage)
                        ? result.ErrorMessage
                        : result.ShutdownReason.ToString();
                    Debug.LogWarning($"[FusionSessionBackend] StartGame failed: {reason}", this);
                    CleanupRunnerImmediate();
                    SetState(MultiplayerConnectionState.Error, $"Room {roomName}: {reason}");
                    return;
                }

                currentRoomName = newRunner.SessionInfo.IsValid && !string.IsNullOrEmpty(newRunner.SessionInfo.Name)
                    ? newRunner.SessionInfo.Name
                    : roomName;

                if (newRunner.SessionInfo.IsValid &&
                    newRunner.SessionInfo.Properties != null &&
                    newRunner.SessionInfo.Properties.TryGetValue("mapSeed", out SessionProperty syncedSeedProp))
                {
                    int propSeed = (int)syncedSeedProp;
                    if (propSeed != 0) mapSeed = propSeed;
                }
                if (mapSeed == 0)
                    mapSeed = NightfallMultiplayerManager.ComputeDeterministicRoomSeed(currentRoomName);

                localColorIndex = PlayerColorCustomization.GetSavedColorIndex();
                localReady = newRunner.IsServer;
                playerNicknames[newRunner.LocalPlayer] = localNickname;
                playerColors[newRunner.LocalPlayer] = localColorIndex;
                playerReadyStates[newRunner.LocalPlayer] = localReady;
                BroadcastProfileUpdate(newRunner.LocalPlayer, localNickname, localColorIndex, localReady);

                RebuildRoster();
                SetState(MultiplayerConnectionState.InRoom,
                    newRunner.IsServer ? $"Room {currentRoomName} ready" : $"Joined room {currentRoomName}");
            }
            catch (Exception ex)
            {
                if (myGen != sessionGeneration) return;
                Debug.LogError($"[FusionSessionBackend] Exception starting session: {ex.Message}", this);
                CleanupRunnerImmediate();
                SetState(MultiplayerConnectionState.Error, ex.Message);
            }
        }

        private async Task ShutdownSessionQueuedAsync(int myGen, string reasonMessage, Task previousTask)
        {
            if (previousTask != null)
            {
                try { await previousTask; } catch { }
            }
            if (myGen != sessionGeneration || this == null) return;

            SetState(MultiplayerConnectionState.Disconnecting, "Leaving room...");
            await ShutdownRunnerIfExistsAsync();
            if (myGen != sessionGeneration || this == null) return;
            SetState(MultiplayerConnectionState.Offline, reasonMessage);
        }

        private async Task ShutdownRunnerIfExistsAsync()
        {
            if (pendingSpawnCoroutine != null)
            {
                StopCoroutine(pendingSpawnCoroutine);
                pendingSpawnCoroutine = null;
            }

            NetworkRunner oldRunner = runner;
            runner = null;
            sceneManager = null;

            if (oldRunner != null)
            {
                oldRunner.RemoveCallbacks(this);
                try
                {
                    if (oldRunner.IsRunning)
                        await oldRunner.Shutdown(destroyGameObject: true);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[FusionSessionBackend] Runner.Shutdown warning: {ex.Message}");
                }

                if (oldRunner != null && oldRunner.gameObject != null)
                    Destroy(oldRunner.gameObject);
            }

            // Ensure zero stray NetworkRunner instances survive across BackMenu / Out Room transitions
            foreach (var stray in FindObjectsByType<NetworkRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (stray == null) continue;
                stray.RemoveCallbacks(this);
                try
                {
                    if (stray.IsRunning)
                        await stray.Shutdown(destroyGameObject: true);
                }
                catch { }
                if (stray != null && stray.gameObject != null)
                    Destroy(stray.gameObject);
            }

            currentRoomName = string.Empty;
            mapSeed = 0;
            localReady = false;
            playerNicknames.Clear();
            playerColors.Clear();
            playerReadyStates.Clear();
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
            mapSeed = 0;
            localReady = false;
            playerNicknames.Clear();
            playerColors.Clear();
            playerReadyStates.Clear();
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
                    int colorIdx = playerColors.TryGetValue(pRef, out int knownColor)
                        ? PlayerColorCustomization.ClampIndex(knownColor)
                        : (isLocal ? localColorIndex : PlayerColorCustomization.ClampIndex(pRef.PlayerId));

                    bool isHost = runner.IsServer ? isLocal : pRef.PlayerId == 1;
                    bool isReady = isHost || (playerReadyStates.TryGetValue(pRef, out bool knownReady)
                        ? knownReady
                        : (isLocal && localReady));

                    players.Add(new NetworkPlayerSummary
                    {
                        playerId = pRef.PlayerId,
                        nickname = nick,
                        colorIndex = colorIdx,
                        isLocal = isLocal,
                        isHost = isHost,
                        isReady = isReady
                    });
                }

                players.Sort((a, b) =>
                {
                    if (a.isHost != b.isHost) return a.isHost ? -1 : 1;
                    return a.playerId.CompareTo(b.playerId);
                });
            }
            OnPlayersChanged?.Invoke(players);
        }

        internal void UpdatePlayerNickname(PlayerRef player, string nickname)
        {
            if (string.IsNullOrWhiteSpace(nickname)) return;
            playerNicknames[player] = nickname.Trim();
            RebuildRoster();
        }

        internal void UpdatePlayerColor(PlayerRef player, int colorIndex)
        {
            playerColors[player] = PlayerColorCustomization.ClampIndex(colorIndex);
            RebuildRoster();
        }

        private void BroadcastProfileUpdate(PlayerRef subject, string nickname, int colorIndex, bool isReady)
        {
            if (runner == null || !runner.IsRunning) return;
            byte[] payload = EncodeProfilePayload(subject.PlayerId, colorIndex, isReady, nickname);
            if (runner.IsServer)
            {
                foreach (PlayerRef peer in runner.ActivePlayers)
                {
                    if (peer == runner.LocalPlayer) continue;
                    runner.SendReliableDataToPlayer(peer, LobbyProfileKey, payload);
                }
            }
            else
            {
                runner.SendReliableDataToServer(LobbyProfileKey, payload);
            }
        }

        private void SendAllKnownProfilesToPlayer(PlayerRef target)
        {
            if (runner == null || !runner.IsRunning || !runner.IsServer || target == runner.LocalPlayer) return;
            foreach (PlayerRef pRef in runner.ActivePlayers)
            {
                bool isLocal = pRef == runner.LocalPlayer;
                string nick = playerNicknames.TryGetValue(pRef, out string known) && !string.IsNullOrWhiteSpace(known)
                    ? known
                    : (isLocal ? localNickname : $"Player_{pRef.PlayerId}");
                int col = playerColors.TryGetValue(pRef, out int knownCol)
                    ? knownCol
                    : (isLocal ? localColorIndex : PlayerColorCustomization.ClampIndex(pRef.PlayerId));
                bool isHost = pRef == runner.LocalPlayer;
                bool rdy = isHost || (playerReadyStates.TryGetValue(pRef, out bool knownRdy) && knownRdy);

                byte[] payload = EncodeProfilePayload(pRef.PlayerId, col, rdy, nick);
                runner.SendReliableDataToPlayer(target, LobbyProfileKey, payload);
            }
        }

        public static byte[] EncodeProfilePayload(int playerId, int colorIndex, bool isReady, string nickname)
        {
            byte[] nickBytes = System.Text.Encoding.UTF8.GetBytes(nickname ?? string.Empty);
            int nickLen = Mathf.Min(nickBytes.Length, 48);
            byte[] buf = new byte[1 + 4 + 4 + 1 + 2 + nickLen];
            buf[0] = 2; // Protocol v2 includes isReady byte
            BitConverter.GetBytes(playerId).CopyTo(buf, 1);
            BitConverter.GetBytes(PlayerColorCustomization.ClampIndex(colorIndex)).CopyTo(buf, 5);
            buf[9] = isReady ? (byte)1 : (byte)0;
            BitConverter.GetBytes((ushort)nickLen).CopyTo(buf, 10);
            if (nickLen > 0)
                Buffer.BlockCopy(nickBytes, 0, buf, 12, nickLen);
            return buf;
        }

        public static bool TryDecodeProfilePayload(ArraySegment<byte> data, out int playerId, out int colorIndex, out bool isReady, out string nickname)
        {
            playerId = 0;
            colorIndex = 0;
            isReady = false;
            nickname = string.Empty;
            if (data.Array == null || data.Count < 11) return false;
            int offset = data.Offset;
            byte version = data.Array[offset];
            if (version == 2)
            {
                if (data.Count < 12) return false;
                playerId = BitConverter.ToInt32(data.Array, offset + 1);
                colorIndex = PlayerColorCustomization.ClampIndex(BitConverter.ToInt32(data.Array, offset + 5));
                isReady = data.Array[offset + 9] != 0;
                int nickLen = BitConverter.ToUInt16(data.Array, offset + 10);
                if (nickLen > 0 && data.Count >= 12 + nickLen)
                    nickname = System.Text.Encoding.UTF8.GetString(data.Array, offset + 12, nickLen);
                return true;
            }
            if (version == 1)
            {
                playerId = BitConverter.ToInt32(data.Array, offset + 1);
                colorIndex = PlayerColorCustomization.ClampIndex(BitConverter.ToInt32(data.Array, offset + 5));
                int nickLen = BitConverter.ToUInt16(data.Array, offset + 9);
                if (nickLen > 0 && data.Count >= 11 + nickLen)
                    nickname = System.Text.Encoding.UTF8.GetString(data.Array, offset + 11, nickLen);
                return true;
            }
            return false;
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

        /// <summary>
        /// Computes a deterministic co-op cluster spawn pose (2.4m lateral spacing, identical forward look direction,
        /// terrain-grounded at each player's spot) so all players spawn side-by-side cleanly.
        /// </summary>
        public void ResolveClusterSpawnPoseForPlayer(PlayerRef targetPlayer, out Vector3 spawnPos, out Quaternion spawnRot)
        {
            RandomMapManager mapMgr = FindFirstObjectByType<RandomMapManager>();
            Vector3 basePos = mapMgr != null && mapMgr.HasResolvedSpawnTransform
                ? mapMgr.LastResolvedSpawnPosition
                : new Vector3(0f, 3f, 0f);
            Quaternion baseRot = mapMgr != null && mapMgr.HasResolvedSpawnTransform
                ? Quaternion.Euler(0f, mapMgr.LastResolvedSpawnRotation.eulerAngles.y, 0f)
                : Quaternion.identity;

            int slotIndex = GetDeterministicPlayerSlotIndex(targetPlayer);
            Vector3 localClusterOffset = ComputeClusterFormationOffset(slotIndex);
            Vector3 desiredWorldPos = basePos + (baseRot * localClusterOffset);

            spawnPos = mapMgr != null && mapMgr.HasResolvedSpawnTransform
                ? mapMgr.ResolveClusterGroundPosition(desiredWorldPos)
                : desiredWorldPos;
            spawnRot = baseRot;
        }

        private int GetDeterministicPlayerSlotIndex(PlayerRef targetPlayer)
        {
            if (runner == null || !runner.IsRunning)
                return 0;

            var ordered = new List<PlayerRef>();
            foreach (PlayerRef p in runner.ActivePlayers)
                ordered.Add(p);

            ordered.Sort((a, b) =>
            {
                bool aHost = a == runner.LocalPlayer && runner.IsServer;
                bool bHost = b == runner.LocalPlayer && runner.IsServer;
                if (aHost != bHost) return aHost ? -1 : 1;
                return a.PlayerId.CompareTo(b.PlayerId);
            });

            int idx = ordered.IndexOf(targetPlayer);
            return idx >= 0 ? idx : Mathf.Max(0, ordered.Count);
        }

        private static Vector3 ComputeClusterFormationOffset(int slotIndex)
        {
            // Neat side-by-side cluster (2.4m - 2.7m spacing), all facing the exact same forward direction!
            switch (slotIndex)
            {
                case 0: return Vector3.zero;
                case 1: return new Vector3(2.4f, 0f, 0f);
                case 2: return new Vector3(-2.4f, 0f, 0f);
                case 3: return new Vector3(1.2f, 0f, -2.4f);
                default:
                    int row = slotIndex / 3;
                    int col = (slotIndex % 3) - 1;
                    return new Vector3(col * 2.5f, 0f, -row * 2.5f);
            }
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

            var orderedPlayers = new List<PlayerRef>();
            foreach (PlayerRef p in runner.ActivePlayers)
                orderedPlayers.Add(p);

            orderedPlayers.Sort((a, b) =>
            {
                bool aHost = a == runner.LocalPlayer && runner.IsServer;
                bool bHost = b == runner.LocalPlayer && runner.IsServer;
                if (aHost != bHost) return aHost ? -1 : 1;
                return a.PlayerId.CompareTo(b.PlayerId);
            });

            for (int i = 0; i < orderedPlayers.Count; i++)
            {
                PlayerRef pRef = orderedPlayers[i];
                if (spawnedPlayers.TryGetValue(pRef, out NetworkObject existing) && existing != null && existing.IsValid)
                    continue;

                ResolveClusterSpawnPoseForPlayer(pRef, out Vector3 spawnPos, out Quaternion spawnRot);

                string initNick = playerNicknames.TryGetValue(pRef, out string kn) && !string.IsNullOrWhiteSpace(kn)
                    ? kn
                    : (pRef == runner.LocalPlayer ? localNickname : $"Survivor_{pRef.PlayerId}");
                int initColor = playerColors.TryGetValue(pRef, out int kc)
                    ? PlayerColorCustomization.ClampIndex(kc)
                    : (pRef == runner.LocalPlayer ? localColorIndex : PlayerColorCustomization.ClampIndex(pRef.PlayerId));
                int currentSeed = mapSeed;

                NetworkObject spawned = runner.Spawn(
                    prefab,
                    spawnPos,
                    spawnRot,
                    pRef,
                    (r, obj) =>
                    {
                        var netPlayer = obj.GetComponent<FusionPlayerNetworkBehaviour>();
                        if (netPlayer != null)
                            netPlayer.InitializePreSpawnState(spawnPos, spawnRot, initNick, initColor, currentSeed);
                    });

                if (spawned != null)
                {
                    spawnedPlayers[pRef] = spawned;
                    runner.SetPlayerObject(pRef, spawned);
                }
            }

            pendingSpawnCoroutine = null;
        }

        // =====================================================================
        // INetworkRunnerCallbacks (Fusion 2.0.12)
        // =====================================================================
        public void OnPlayerJoined(NetworkRunner r, PlayerRef player)
        {
            if (r != runner) return;
            if (player == r.LocalPlayer)
            {
                bool effectiveReady = r.IsServer ? true : localReady;
                playerNicknames[player] = localNickname;
                playerColors[player] = localColorIndex;
                playerReadyStates[player] = effectiveReady;
                BroadcastProfileUpdate(player, localNickname, localColorIndex, effectiveReady);
            }
            else if (r.IsServer)
            {
                playerReadyStates[player] = false;
                SendAllKnownProfilesToPlayer(player);
            }

            RebuildRoster();

            if (r.IsServer)
                TryBeginSpawnPlayersInGameplay();
        }

        public void OnPlayerLeft(NetworkRunner r, PlayerRef player)
        {
            if (r != runner) return;
            playerNicknames.Remove(player);
            playerColors.Remove(player);
            playerReadyStates.Remove(player);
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
            if (r != runner) return;
            if (r.IsServer)
                TryBeginSpawnPlayersInGameplay();
        }

        public void OnShutdown(NetworkRunner r, ShutdownReason shutdownReason)
        {
            if (r != runner) return;
            bool wasError = shutdownReason != ShutdownReason.Ok;
            CleanupRunnerImmediate();
            OnPlayersChanged?.Invoke(players);
            SetState(
                wasError ? MultiplayerConnectionState.Error : MultiplayerConnectionState.Offline,
                wasError ? $"Disconnected: {shutdownReason}" : "Offline");
        }

        public void OnDisconnectedFromServer(NetworkRunner r, NetDisconnectReason reason)
        {
            if (r != runner) return;
            CleanupRunnerImmediate();
            OnPlayersChanged?.Invoke(players);
            SetState(MultiplayerConnectionState.Error, $"Disconnected from server: {reason}");
        }

        public void OnConnectFailed(NetworkRunner r, NetAddress remoteAddress, NetConnectFailedReason reason)
        {
            if (r != runner) return;
            CleanupRunnerImmediate();
            OnPlayersChanged?.Invoke(players);
            SetState(MultiplayerConnectionState.Error, $"Connection failed: {reason}");
        }

        public void OnConnectedToServer(NetworkRunner r) { }
        public void OnConnectRequest(NetworkRunner r, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) => request.Accept();
        public void OnInput(NetworkRunner r, NetworkInput input)
        {
            if (r != runner || !r.IsRunning) return;

            var localPlayer = FusionPlayerNetworkBehaviour.LocalInstance ?? GetLocalPlayerNetworkBehaviour();
            if (localPlayer != null && localPlayer.TryBuildLocalNetworkInput(out PlayerNetworkInputData data))
            {
                input.Set(data);
            }
        }
        public void OnInputMissing(NetworkRunner r, PlayerRef player, NetworkInput input) { }
        public void OnUserSimulationMessage(NetworkRunner r, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner r, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner r, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner r, HostMigrationToken hostMigrationToken) { }
        public void OnSceneLoadStart(NetworkRunner r) { }
        public void OnReliableDataReceived(NetworkRunner r, PlayerRef player, ReliableKey key, ArraySegment<byte> data)
        {
            if (r != runner || key != LobbyProfileKey) return;
            if (!TryDecodeProfilePayload(data, out int subjectId, out int colorIdx, out bool isReady, out string nick)) return;

            PlayerRef subject = r.IsServer ? player : PlayerRef.FromIndex(subjectId);
            if (!subject.IsRealPlayer)
            {
                foreach (PlayerRef p in r.ActivePlayers)
                {
                    if (p.PlayerId == subjectId) { subject = p; break; }
                }
            }
            if (!subject.IsRealPlayer) return;

            if (!string.IsNullOrWhiteSpace(nick))
                playerNicknames[subject] = nick.Trim();
            playerColors[subject] = colorIdx;
            playerReadyStates[subject] = isReady;

            if (r.IsServer)
            {
                byte[] relay = EncodeProfilePayload(
                    subject.PlayerId,
                    colorIdx,
                    isReady,
                    playerNicknames.TryGetValue(subject, out string n) ? n : nick);
                foreach (PlayerRef peer in r.ActivePlayers)
                {
                    if (peer == r.LocalPlayer || peer == player) continue;
                    r.SendReliableDataToPlayer(peer, LobbyProfileKey, relay);
                }
            }

            RebuildRoster();
        }
        public void OnReliableDataProgress(NetworkRunner r, PlayerRef player, ReliableKey key, float progress) { }
        public void OnObjectExitAOI(NetworkRunner r, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner r, NetworkObject obj, PlayerRef player) { }
    }
}
