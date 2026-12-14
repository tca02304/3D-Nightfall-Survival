using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Clean, self-contained Multiplayer Room UI Panel (Create Room / Join Room / Quick Join / Leave / Player Roster / Status).
    /// Displays clear SDK and Photon App ID configuration status if Photon Fusion is not yet installed or configured.
    /// Can be toggled from Home Menu or in-game without interfering with single-player gameplay.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MultiplayerRoomUI : MonoBehaviour
    {
        [Header("Inputs")]
        [SerializeField] private TMP_InputField nicknameInput;
        [SerializeField] private TMP_InputField roomNameInput;

        [Header("Action Buttons")]
        [SerializeField] private Button createRoomButton;
        [SerializeField] private Button joinRoomButton;
        [SerializeField] private Button quickJoinButton;
        [SerializeField] private Button startGameButton;
        [SerializeField] private Button leaveRoomButton;
        [SerializeField] private Button closeButton;

        [Header("Status & Roster Displays")]
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private TMP_Text sdkBannerLabel;
        [SerializeField] private TMP_Text roomInfoLabel;
        [SerializeField] private TMP_Text playerListLabel;

        private NightfallMultiplayerManager manager;

        private void Awake()
        {
            WireButtons();
        }

        private void OnEnable()
        {
            EnsureManager();
            if (manager != null)
            {
                manager.OnConnectionStateChanged += HandleStateChanged;
                manager.OnPlayerListChanged += HandlePlayersChanged;
                manager.DetectInstalledNetworkingSdks();
            }

            if (nicknameInput != null && string.IsNullOrWhiteSpace(nicknameInput.text))
                nicknameInput.text = PlayerPrefs.GetString("Nightfall_Nickname", "Survivor_" + Random.Range(100, 999));
            if (roomNameInput != null && string.IsNullOrWhiteSpace(roomNameInput.text))
                roomNameInput.text = "Nightfall-01";

            RefreshUI(manager != null ? manager.ConnectionState : MultiplayerConnectionState.Offline,
                      manager != null ? manager.SdkDiagnosticMessage : "Offline");
        }

        private void OnDisable()
        {
            if (manager != null)
            {
                manager.OnConnectionStateChanged -= HandleStateChanged;
                manager.OnPlayerListChanged -= HandlePlayersChanged;
            }
        }

        private void EnsureManager()
        {
            if (manager != null) return;
            manager = NightfallMultiplayerManager.Instance ?? FindFirstObjectByType<NightfallMultiplayerManager>();
            if (manager == null)
            {
                var go = new GameObject("NightfallMultiplayerManager");
                manager = go.AddComponent<NightfallMultiplayerManager>();
            }
        }

        private void WireButtons()
        {
            if (createRoomButton != null)
            {
                createRoomButton.onClick.RemoveListener(OnClickCreateRoom);
                createRoomButton.onClick.AddListener(OnClickCreateRoom);
            }
            if (joinRoomButton != null)
            {
                joinRoomButton.onClick.RemoveListener(OnClickJoinRoom);
                joinRoomButton.onClick.AddListener(OnClickJoinRoom);
            }
            if (quickJoinButton != null)
            {
                quickJoinButton.onClick.RemoveListener(OnClickQuickJoin);
                quickJoinButton.onClick.AddListener(OnClickQuickJoin);
            }
            if (startGameButton != null)
            {
                startGameButton.onClick.RemoveListener(OnClickStartGame);
                startGameButton.onClick.AddListener(OnClickStartGame);
            }
            if (leaveRoomButton != null)
            {
                leaveRoomButton.onClick.RemoveListener(OnClickLeaveRoom);
                leaveRoomButton.onClick.AddListener(OnClickLeaveRoom);
            }
            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(OnClickClose);
                closeButton.onClick.AddListener(OnClickClose);
            }
        }

        public void OnClickCreateRoom()
        {
            EnsureManager();
            SaveNickname();
            manager.CreateRoom(GetRoomName(), GetNickname(), MultiplayerSessionMode.Host);
        }

        public void OnClickJoinRoom()
        {
            EnsureManager();
            SaveNickname();
            manager.JoinRoom(GetRoomName(), GetNickname());
        }

        public void OnClickQuickJoin()
        {
            EnsureManager();
            SaveNickname();
            manager.QuickJoinSharedRoom(GetNickname());
        }

        public void OnClickStartGame()
        {
            EnsureManager();
            manager.StartMultiplayerGameplay();
        }

        public void OnClickLeaveRoom()
        {
            EnsureManager();
            manager.LeaveRoom();
        }

        public void OnClickClose()
        {
            gameObject.SetActive(false);
        }

        private string GetNickname() => nicknameInput != null ? nicknameInput.text.Trim() : "Survivor";
        private string GetRoomName() => roomNameInput != null ? roomNameInput.text.Trim() : "Nightfall-01";

        private void SaveNickname()
        {
            string nick = GetNickname();
            if (!string.IsNullOrWhiteSpace(nick))
                PlayerPrefs.SetString("Nightfall_Nickname", nick);
        }

        private void HandleStateChanged(MultiplayerConnectionState state, string message)
        {
            RefreshUI(state, message);
        }

        private void HandlePlayersChanged(IReadOnlyList<NetworkPlayerSummary> players)
        {
            RefreshRoster(players);
        }

        private void RefreshUI(MultiplayerConnectionState state, string message)
        {
            bool inRoom = state == MultiplayerConnectionState.InRoom;
            bool busy = state == MultiplayerConnectionState.Connecting || state == MultiplayerConnectionState.Disconnecting;

            if (sdkBannerLabel != null && manager != null)
            {
                sdkBannerLabel.text = manager.SdkDiagnosticMessage;
                sdkBannerLabel.color = (manager.IsPhotonFusionSdkPresent && manager.HasPhotonAppIdConfigured)
                    ? new Color(0.42f, 0.94f, 0.58f, 1f)
                    : new Color(1.0f, 0.72f, 0.30f, 1f);
            }

            if (statusLabel != null)
                statusLabel.text = $"Status: {state}" + (string.IsNullOrEmpty(message) ? string.Empty : $" — {message}");

            if (roomInfoLabel != null)
                roomInfoLabel.text = inRoom && manager != null
                    ? $"Room: {manager.CurrentRoomName}   ({manager.Players.Count}/{manager.DefaultMaxPlayers})"
                    : "Not in a room";

            if (createRoomButton != null) createRoomButton.interactable = !inRoom && !busy;
            if (joinRoomButton != null) joinRoomButton.interactable = !inRoom && !busy;
            if (quickJoinButton != null) quickJoinButton.interactable = !inRoom && !busy;
            if (startGameButton != null) startGameButton.interactable = inRoom;
            if (leaveRoomButton != null) leaveRoomButton.interactable = inRoom || busy;

            RefreshRoster(manager != null ? manager.Players : null);
        }

        private void RefreshRoster(IReadOnlyList<NetworkPlayerSummary> players)
        {
            if (playerListLabel == null) return;
            if (players == null || players.Count == 0)
            {
                playerListLabel.text = "Players: (None)";
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine($"Players ({players.Count}):");
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                sb.Append(" • ").Append(string.IsNullOrWhiteSpace(p.nickname) ? $"Player {p.playerId}" : p.nickname);
                if (p.isLocal) sb.Append(" [You]");
                if (p.isHost) sb.Append(" [Host]");
                sb.AppendLine();
            }
            playerListLabel.text = sb.ToString().TrimEnd();
        }
    }
}
