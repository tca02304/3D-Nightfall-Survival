using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Central singleton coordinator for Nightfall Survival multiplayer (Photon Fusion architecture).
    /// Keeps single-player gameplay 100% untouched when Offline, prevents any dual NGO/Fusion control,
    /// detects whether Photon Fusion SDK & PhotonAppSettings AppId are present, and routes Room/Player/Pickup state.
    /// Never stores or hardcodes Photon App IDs or API keys.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NightfallMultiplayerManager : MonoBehaviour
    {
        public const int RoomCodeLength = 6;
        private const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public static NightfallMultiplayerManager Instance { get; private set; }

        [Header("Scene & Player Prefab")]
        [SerializeField] private string gameplaySceneName = "GamePlay";
        [SerializeField] private GameObject playerPrefab;
        [SerializeField, Range(2, 8)] private int defaultMaxPlayers = 4;

        private INetworkSessionBackend activeBackend;
        private readonly List<NetworkPlayerSummary> emptyPlayers = new List<NetworkPlayerSummary>();
        private bool isPhotonFusionSdkPresent;
        private bool hasPhotonAppIdConfigured;
        private string sdkDiagnosticMessage = string.Empty;

        public bool IsPhotonFusionSdkPresent => isPhotonFusionSdkPresent;
        public bool HasPhotonAppIdConfigured => hasPhotonAppIdConfigured;
        public string SdkDiagnosticMessage => sdkDiagnosticMessage;
        public MultiplayerConnectionState ConnectionState => activeBackend != null ? activeBackend.State : MultiplayerConnectionState.Offline;
        public bool IsMultiplayerActive => activeBackend != null && activeBackend.State == MultiplayerConnectionState.InRoom;
        public bool IsHostAuthority
        {
            get
            {
                if (activeBackend is FusionSessionBackend fb && fb.Runner != null && fb.Runner.IsRunning)
                    return fb.Runner.IsServer;
                if (activeBackend != null && activeBackend.Players != null)
                {
                    for (int i = 0; i < activeBackend.Players.Count; i++)
                    {
                        if (activeBackend.Players[i].isLocal)
                            return activeBackend.Players[i].isHost;
                    }
                }
                return true;
            }
        }
        public bool IsLocalHost => IsHostAuthority;
        public bool LocalIsReady => activeBackend != null && activeBackend.LocalIsReady;
        public bool ShouldOverrideSinglePlayerSpawn =>
            (IsMultiplayerActive && activeBackend != null && activeBackend.IsSdkInstalled) ||
            (activeBackend is FusionSessionBackend fbRun && fbRun.Runner != null && fbRun.Runner.IsRunning);
        public string CurrentRoomName => activeBackend != null ? activeBackend.CurrentRoomName : string.Empty;
        public int SharedMapSeed
        {
            get
            {
                int backendSeed = activeBackend != null ? activeBackend.MapSeed : 0;
                if (backendSeed != 0) return backendSeed;
                string room = CurrentRoomName;
                if (!string.IsNullOrWhiteSpace(room))
                    return ComputeDeterministicRoomSeed(room);
                return 0;
            }
        }

        public static int ComputeDeterministicRoomSeed(string roomCode)
        {
            if (string.IsNullOrWhiteSpace(roomCode)) return 100001;
            unchecked
            {
                int hash = 216613626;
                string norm = NormalizeRoomCode(roomCode);
                for (int i = 0; i < norm.Length; i++)
                    hash = (hash ^ norm[i]) * 16777619;
                int positive = Mathf.Abs(hash);
                return positive > 0 ? positive : 100001;
            }
        }
        public int DefaultMaxPlayers => defaultMaxPlayers;
        public GameObject PlayerPrefab => playerPrefab;
        public IReadOnlyList<NetworkPlayerSummary> Players => activeBackend != null ? activeBackend.Players : emptyPlayers;

        public event Action<MultiplayerConnectionState, string> OnConnectionStateChanged;
        public event Action<IReadOnlyList<NetworkPlayerSummary>> OnPlayerListChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            if (Application.isPlaying)
                DontDestroyOnLoad(gameObject);

            DetectInstalledNetworkingSdks();
            ResolveBackend();
        }

        private void OnDestroy()
        {
            UnbindBackend();
            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// Inspects loaded assemblies at runtime/editor without hardcoding or assuming any Fusion version API.
        /// Also checks for NGO conflict so NGO and Photon Fusion can never run side-by-side.
        /// </summary>
        public void DetectInstalledNetworkingSdks()
        {
            bool fusionFound = false;
            bool ngoFound = false;

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string asmName = asm.GetName().Name;
                if (string.Equals(asmName, "Fusion.Runtime", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(asmName, "Fusion.Unity", StringComparison.OrdinalIgnoreCase))
                {
                    fusionFound = true;
                }
                else if (string.Equals(asmName, "Unity.Netcode.Runtime", StringComparison.OrdinalIgnoreCase))
                {
                    ngoFound = true;
                }
            }

            isPhotonFusionSdkPresent = fusionFound;

            // Check PhotonAppSettings resource for a user-configured AppId (never hardcoded in code!).
            hasPhotonAppIdConfigured = false;
            if (fusionFound)
            {
                UnityEngine.Object photonSettings = Resources.Load("PhotonAppSettings");
                if (photonSettings != null)
                {
                    string json = JsonUtility.ToJson(photonSettings);
                    hasPhotonAppIdConfigured = !string.IsNullOrEmpty(json) &&
                                               json.Contains("AppIdFusion") &&
                                               !json.Contains("\"AppIdFusion\":\"\"");
                }
            }

            if (ngoFound && fusionFound)
            {
                sdkDiagnosticMessage = "WARNING: Both Unity Netcode (NGO) and Photon Fusion detected. Remove NGO so only Photon Fusion controls networking.";
                Debug.LogError("[NightfallMultiplayer] " + sdkDiagnosticMessage, this);
            }
            else if (!fusionFound)
            {
                sdkDiagnosticMessage = "Photon Fusion SDK is NOT installed in this project yet. Import Photon Fusion 2 SDK (.unitypackage) and enter your App ID in PhotonAppSettings.";
            }
            else if (!hasPhotonAppIdConfigured)
            {
                sdkDiagnosticMessage = "Photon Fusion SDK detected, but Photon App ID is missing in Resources/PhotonAppSettings. Configure your App ID in Photon Hub/Settings.";
            }
            else
            {
                sdkDiagnosticMessage = "Photon Fusion SDK & PhotonAppSettings ready.";
            }
        }

        public void RegisterBackend(INetworkSessionBackend backend)
        {
            if (backend == null) return;
            UnbindBackend();
            activeBackend = backend;
            activeBackend.OnStateChanged += HandleBackendStateChanged;
            activeBackend.OnPlayersChanged += HandleBackendPlayersChanged;
            activeBackend.OnPickupClaimedRemote += HandleRemotePickupClaimed;
            OnConnectionStateChanged?.Invoke(activeBackend.State, activeBackend.ConfigurationWarning);
            OnPlayerListChanged?.Invoke(activeBackend.Players);
        }

        private void ResolveBackend()
        {
            // Look for any custom Photon Fusion backend attached to this manager or in the scene.
            var existing = GetComponent<INetworkSessionBackend>();
            if (existing != null)
            {
                RegisterBackend(existing);
                return;
            }

            if (isPhotonFusionSdkPresent)
            {
                var fusionBackend = gameObject.AddComponent<FusionSessionBackend>();
                RegisterBackend(fusionBackend);
                return;
            }

            // Fallback diagnostic backend when Photon Fusion SDK has not been imported yet.
            RegisterBackend(new MissingSdkSessionBackend(this));
        }

        private void UnbindBackend()
        {
            if (activeBackend == null) return;
            activeBackend.OnStateChanged -= HandleBackendStateChanged;
            activeBackend.OnPlayersChanged -= HandleBackendPlayersChanged;
            activeBackend.OnPickupClaimedRemote -= HandleRemotePickupClaimed;
            activeBackend = null;
        }

        public static string GenerateRoomCode()
        {
            char[] chars = new char[RoomCodeLength];
            for (int i = 0; i < RoomCodeLength; i++)
            {
                chars[i] = RoomCodeAlphabet[UnityEngine.Random.Range(0, RoomCodeAlphabet.Length)];
            }
            return new string(chars);
        }

        public static string NormalizeRoomCode(string rawCode)
        {
            if (string.IsNullOrWhiteSpace(rawCode)) return string.Empty;
            var sb = new System.Text.StringBuilder(rawCode.Length);
            for (int i = 0; i < rawCode.Length; i++)
            {
                char c = rawCode[i];
                if (char.IsLetterOrDigit(c))
                    sb.Append(char.ToUpperInvariant(c));
            }
            return sb.ToString();
        }

        public static bool IsValidRoomCode(string rawCode)
        {
            string normalized = NormalizeRoomCode(rawCode);
            return normalized.Length >= 4 && normalized.Length <= 12;
        }

        public string CreateAutoRoom(string nickname)
        {
            string code = GenerateRoomCode();
            CreateRoom(code, nickname, MultiplayerSessionMode.Host);
            return code;
        }

        public void CreateRoom(string roomName, string nickname, MultiplayerSessionMode mode = MultiplayerSessionMode.Shared)
        {
            string normalized = NormalizeRoomCode(roomName);
            if (string.IsNullOrEmpty(normalized))
                normalized = GenerateRoomCode();
            if (string.IsNullOrWhiteSpace(nickname))
                nickname = "Survivor_" + UnityEngine.Random.Range(100, 999);

            activeBackend?.CreateOrJoinRoom(normalized, nickname.Trim(), mode, defaultMaxPlayers);
        }

        public void JoinRoom(string roomCode, string nickname)
        {
            string normalized = NormalizeRoomCode(roomCode);
            if (!IsValidRoomCode(normalized))
            {
                OnConnectionStateChanged?.Invoke(MultiplayerConnectionState.Error, "Enter a valid Room Code (4-12 chars).");
                return;
            }
            if (string.IsNullOrWhiteSpace(nickname))
                nickname = "Survivor_" + UnityEngine.Random.Range(100, 999);

            activeBackend?.CreateOrJoinRoom(normalized, nickname.Trim(), MultiplayerSessionMode.Client, defaultMaxPlayers);
        }

        public void JoinRoomByCode(string roomCode, string nickname) => JoinRoom(roomCode, nickname);

        public void QuickJoinSharedRoom(string nickname)
        {
            CreateRoom("NFPLAY", nickname, MultiplayerSessionMode.Shared);
        }

        public int LocalColorIndex => PlayerColorCustomization.GetSavedColorIndex();

        public void SetLocalPlayerColor(int colorIndex)
        {
            int clamped = PlayerColorCustomization.ClampIndex(colorIndex);
            PlayerColorCustomization.SaveColorIndex(clamped);
            activeBackend?.SetLocalPlayerColor(clamped);
        }

        public void SetLocalPlayerReady(bool isReady)
        {
            activeBackend?.SetLocalPlayerReady(isReady);
        }

        public bool ToggleLocalPlayerReady()
        {
            bool next = !LocalIsReady;
            SetLocalPlayerReady(next);
            return next;
        }

        public void GetClientReadyCounts(out int readyClients, out int totalClients)
        {
            readyClients = 0;
            totalClients = 0;
            var list = Players;
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].isHost) continue;
                totalClients++;
                if (list[i].isReady) readyClients++;
            }
        }

        public bool AreAllClientsReady()
        {
            if (!IsMultiplayerActive || !IsLocalHost) return false;
            GetClientReadyCounts(out int readyClients, out int totalClients);
            return totalClients == 0 || readyClients >= totalClients;
        }

        public void LeaveRoom()
        {
            activeBackend?.LeaveRoom();
        }

        public async Task LeaveRoomAsync()
        {
            if (activeBackend != null)
                await activeBackend.LeaveRoomAsync();
        }

        public void StartMultiplayerGameplay()
        {
            if (activeBackend == null) return;
            if (!IsLocalHost)
            {
                OnConnectionStateChanged?.Invoke(ConnectionState, "Only Host can start the game.");
                return;
            }
            if (!AreAllClientsReady())
            {
                GetClientReadyCounts(out int readyClients, out int totalClients);
                OnConnectionStateChanged?.Invoke(ConnectionState, $"Waiting for all players to Ready ({readyClients}/{totalClients}).");
                return;
            }
            activeBackend.LoadGameplayScene(gameplaySceneName);
        }

        public void NotifyLocalPickupClaimed(string pickupKey)
        {
            if (!IsMultiplayerActive || string.IsNullOrEmpty(pickupKey)) return;
            activeBackend?.BroadcastPickupClaim(pickupKey);
        }

        private void HandleBackendStateChanged(MultiplayerConnectionState state, string message)
        {
            OnConnectionStateChanged?.Invoke(state, message);
        }

        private void HandleBackendPlayersChanged(IReadOnlyList<NetworkPlayerSummary> players)
        {
            OnPlayerListChanged?.Invoke(players);
        }

        private void HandleRemotePickupClaimed(string pickupKey)
        {
            NetworkWorldPickupRegistry.ApplyRemoteClaim(pickupKey);
        }

        /// <summary>
        /// Safe fallback backend when Photon Fusion SDK is not yet installed.
        /// Prevents null errors, clearly reports SDK/AppId requirements in Room UI, and never fakes network APIs.
        /// </summary>
        private sealed class MissingSdkSessionBackend : INetworkSessionBackend
        {
            private readonly NightfallMultiplayerManager owner;
            private readonly List<NetworkPlayerSummary> players = new List<NetworkPlayerSummary>();
            private MultiplayerConnectionState state = MultiplayerConnectionState.Offline;
            private string roomName = string.Empty;

            public MissingSdkSessionBackend(NightfallMultiplayerManager owner) => this.owner = owner;

            public string BackendName => "Photon Fusion (SDK Not Installed)";
            public bool IsSdkInstalled => owner.isPhotonFusionSdkPresent;
            public bool HasValidAppConfiguration => owner.hasPhotonAppIdConfigured;
            public string ConfigurationWarning => owner.sdkDiagnosticMessage;
            public MultiplayerConnectionState State => state;
            public string CurrentRoomName => roomName;
            public int LocalPlayerId => 0;
            public bool LocalIsReady => false;
            public int MapSeed => 0;
            public IReadOnlyList<NetworkPlayerSummary> Players => players;

            public event Action<MultiplayerConnectionState, string> OnStateChanged;
            public event Action<IReadOnlyList<NetworkPlayerSummary>> OnPlayersChanged;
            public event Action<string> OnPickupClaimedRemote;

            public void CreateOrJoinRoom(string targetRoom, string nickname, MultiplayerSessionMode mode, int maxPlayers)
            {
                owner.DetectInstalledNetworkingSdks();
                state = MultiplayerConnectionState.Error;
                roomName = string.Empty;
                string msg = owner.sdkDiagnosticMessage;
                Debug.LogWarning("[NightfallMultiplayer] Cannot start room '" + targetRoom + "': " + msg, owner);
                OnStateChanged?.Invoke(state, msg);
                OnPlayersChanged?.Invoke(players);
            }

            public void LeaveRoom()
            {
                state = MultiplayerConnectionState.Offline;
                roomName = string.Empty;
                players.Clear();
                OnStateChanged?.Invoke(state, "Disconnected (Offline).");
                OnPlayersChanged?.Invoke(players);
            }

            public Task LeaveRoomAsync()
            {
                LeaveRoom();
                return Task.CompletedTask;
            }

            public void SetLocalPlayerColor(int colorIndex)
            {
                PlayerColorCustomization.SaveColorIndex(colorIndex);
            }

            public void SetLocalPlayerReady(bool isReady) { }

            public void BroadcastPickupClaim(string pickupKey)
            {
                // No-op when offline/SDK missing.
                _ = OnPickupClaimedRemote;
            }

            public void LoadGameplayScene(string sceneName)
            {
                if (!owner.isPhotonFusionSdkPresent || !owner.hasPhotonAppIdConfigured)
                {
                    OnStateChanged?.Invoke(MultiplayerConnectionState.Error, owner.sdkDiagnosticMessage);
                    return;
                }
                if (!string.IsNullOrEmpty(sceneName))
                    SceneManager.LoadScene(sceneName);
            }
        }
    }
}
