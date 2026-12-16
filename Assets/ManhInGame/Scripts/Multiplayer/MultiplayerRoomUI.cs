using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Full-screen 3D Stage Multiplayer Room UI (Party Animals–inspired layout):
    /// - Shared full-screen 4x MSAA 3D survival cabin stage with 4 standing spots facing straight forward
    /// - Floating overhead nameplates ("YOU" / player name) + golden Ready checkmark above each 3D model
    /// - Top-Left: Circular "X" Leave Room button back to Home
    /// - Top-Center: Large Room Code pill (auto-generated & auto-hosted on open, click to Copy)
    /// - Bottom-Center: Circular Player color swatch row (synced via Photon Fusion) + Main READY (Client) / START GAME (Host) button
    /// - Bottom-Left: Room Code input field + "Join Room" button (leaves auto-created room & joins target code)
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MultiplayerRoomUI : MonoBehaviour
    {
        [Serializable]
        public sealed class LobbySlotOverlay
        {
            public RectTransform anchorRect;
            public GameObject readyTickObject;
            public TMP_Text nameLabel;
        }

        [Header("3D Shared Stage")]
        [SerializeField] private LobbyPlayerPreviewStage previewStage;
        [SerializeField] private RawImage stageRawImage;
        [SerializeField] private LobbySlotOverlay[] slotOverlays = new LobbySlotOverlay[LobbyPlayerPreviewStage.MaxSlots];

        [Header("Top-Left Leave (X)")]
        [SerializeField] private Button leaveCloseButton;

        [Header("Top-Center Room Code & Status")]
        [SerializeField] private Button roomCodeCopyButton;
        [SerializeField] private TMP_Text roomCodeValueLabel;
        [SerializeField] private TMP_Text roomCodeHintLabel;
        [SerializeField] private TMP_Text statusLabel;

        [Header("Bottom-Center Color Swatches & Primary CTA")]
        [SerializeField] private Button[] colorButtons;
        [SerializeField] private GameObject[] colorSelectionRings;
        [SerializeField] private Button primaryActionButton;
        [SerializeField] private Image primaryActionBackground;
        [SerializeField] private TMP_Text primaryActionLabel;

        [Header("Bottom-Left Join By Room Code")]
        [SerializeField] private TMP_InputField joinCodeInput;
        [SerializeField] private Button joinRoomButton;

        [Header("Behavior")]
        [SerializeField] private bool autoCreateRoomOnEnable = true;

        private NightfallMultiplayerManager manager;
        private int localColorIndex;
        private string displayedRoomCode = string.Empty;
        private float copyFeedbackUntil;

        private static readonly Color PrimaryGoldColor = new Color(0.97f, 0.78f, 0.22f, 1f);
        private static readonly Color PrimaryReadyOnColor = new Color(0.22f, 0.78f, 0.48f, 1f);
        private static readonly Color PrimaryDisabledColor = new Color(0.32f, 0.34f, 0.39f, 0.92f);
        private static readonly Color PrimaryDarkTextColor = new Color(0.16f, 0.12f, 0.06f, 1f);
        private static readonly Color PrimaryLightTextColor = new Color(0.96f, 0.97f, 0.99f, 1f);

        public LobbyPlayerPreviewStage PreviewStage => previewStage;
        public int LocalColorIndex => localColorIndex;
        public string DisplayedRoomCode => displayedRoomCode;
        public Button PrimaryActionButton => primaryActionButton;
        public TMP_Text PrimaryActionLabel => primaryActionLabel;
        public Button LeaveCloseButton => leaveCloseButton;
        public Button JoinRoomButton => joinRoomButton;
        public TMP_InputField JoinCodeInput => joinCodeInput;
        public TMP_Text RoomCodeValueLabel => roomCodeValueLabel;
        public LobbySlotOverlay[] SlotOverlays => slotOverlays;

        private void Awake()
        {
            localColorIndex = PlayerColorCustomization.GetSavedColorIndex();
            WireButtons();
            WireColorButtons();
            BindStage();
        }

        private void OnEnable()
        {
            EnsureManager();
            EnsureFullScreenStretch();
            localColorIndex = manager != null ? manager.LocalColorIndex : PlayerColorCustomization.GetSavedColorIndex();

            if (manager != null)
            {
                manager.OnConnectionStateChanged -= HandleStateChanged;
                manager.OnPlayerListChanged -= HandlePlayersChanged;
                manager.OnConnectionStateChanged += HandleStateChanged;
                manager.OnPlayerListChanged += HandlePlayersChanged;
                manager.DetectInstalledNetworkingSdks();

                if (previewStage != null && !previewStage.HasPlayerPrefab && manager.PlayerPrefab != null)
                    previewStage.SetPlayerPrefab(manager.PlayerPrefab);
            }

            if (joinCodeInput != null)
            {
                joinCodeInput.onValueChanged.RemoveListener(HandleJoinCodeEdited);
                joinCodeInput.onValueChanged.AddListener(HandleJoinCodeEdited);
            }

            BindStage();
            if (previewStage != null)
                previewStage.EnsureBuilt();

            RefreshColorPickerVisuals();

            // Automatically create a brand-new room with a random 6-char code when opening Multiplayer
            if (autoCreateRoomOnEnable && manager != null &&
                (manager.ConnectionState == MultiplayerConnectionState.Offline ||
                 manager.ConnectionState == MultiplayerConnectionState.Error))
            {
                BeginAutoCreateRoom();
            }
            else
            {
                if (manager != null && !string.IsNullOrWhiteSpace(manager.CurrentRoomName))
                    displayedRoomCode = manager.CurrentRoomName;
                RefreshUI(manager != null ? manager.ConnectionState : MultiplayerConnectionState.Offline,
                          manager != null ? manager.SdkDiagnosticMessage : string.Empty);
            }
        }

        private void OnDisable()
        {
            if (joinCodeInput != null)
                joinCodeInput.onValueChanged.RemoveListener(HandleJoinCodeEdited);

            if (manager != null)
            {
                manager.OnConnectionStateChanged -= HandleStateChanged;
                manager.OnPlayerListChanged -= HandlePlayersChanged;
            }
        }

        private void LateUpdate()
        {
            UpdateSlotOverlayPositions();

            if (copyFeedbackUntil > 0f && Time.unscaledTime >= copyFeedbackUntil)
            {
                copyFeedbackUntil = 0f;
                if (roomCodeHintLabel != null)
                    roomCodeHintLabel.text = "Click to copy";
            }
        }

        public void SetAutoCreateOnEnable(bool enabled) => autoCreateRoomOnEnable = enabled;

        public string BeginAutoCreateRoom()
        {
            EnsureManager();
            manager.SetLocalPlayerColor(localColorIndex);
            displayedRoomCode = manager.CreateAutoRoom(GetSavedNickname());
            RefreshUI(manager.ConnectionState, $"Creating room {displayedRoomCode}...");
            return displayedRoomCode;
        }

        private void EnsureFullScreenStretch()
        {
            var rt = transform as RectTransform;
            if (rt == null) return;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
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

        private void BindStage()
        {
            if (previewStage != null && stageRawImage != null)
                previewStage.BindStageTarget(stageRawImage);
        }

        private void WireButtons()
        {
            WireButton(leaveCloseButton, OnClickLeaveAndClose);
            WireButton(roomCodeCopyButton, OnClickCopyRoomCode);
            WireButton(primaryActionButton, OnClickPrimaryAction);
            WireButton(joinRoomButton, OnClickJoinRoom);
        }

        private static void WireButton(Button btn, UnityEngine.Events.UnityAction handler)
        {
            if (btn == null) return;
            btn.onClick.RemoveListener(handler);
            btn.onClick.AddListener(handler);
        }

        private void WireColorButtons()
        {
            if (colorButtons == null) return;
            for (int i = 0; i < colorButtons.Length; i++)
            {
                Button btn = colorButtons[i];
                if (btn == null) continue;
                int captured = i;
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(() => OnSelectPlayerColor(captured));
            }
        }

        public void OnSelectPlayerColor(int colorIndex)
        {
            localColorIndex = PlayerColorCustomization.ClampIndex(colorIndex);
            EnsureManager();
            if (manager != null)
                manager.SetLocalPlayerColor(localColorIndex);
            else
                PlayerColorCustomization.SaveColorIndex(localColorIndex);

            RefreshColorPickerVisuals();
            RefreshStageAndOverlays(manager != null ? manager.Players : null);
        }

        public void OnClickCopyRoomCode()
        {
            if (string.IsNullOrWhiteSpace(displayedRoomCode)) return;
            GUIUtility.systemCopyBuffer = displayedRoomCode;
            copyFeedbackUntil = Time.unscaledTime + 1.5f;
            if (roomCodeHintLabel != null)
                roomCodeHintLabel.text = "COPIED!";
        }

        public void OnClickPrimaryAction()
        {
            EnsureManager();
            if (manager == null || manager.ConnectionState != MultiplayerConnectionState.InRoom) return;

            if (manager.IsLocalHost)
            {
                manager.StartMultiplayerGameplay();
            }
            else
            {
                manager.ToggleLocalPlayerReady();
                RefreshPrimaryButton(manager.ConnectionState);
                RefreshStageAndOverlays(manager.Players);
            }
        }

        public void OnClickJoinRoom()
        {
            EnsureManager();
            string code = joinCodeInput != null
                ? NightfallMultiplayerManager.NormalizeRoomCode(joinCodeInput.text)
                : string.Empty;

            if (!NightfallMultiplayerManager.IsValidRoomCode(code))
            {
                SetStatusText("<color=#F0625C>Please enter a valid Room Code (4-12 chars)</color>");
                return;
            }

            if (manager.ConnectionState == MultiplayerConnectionState.InRoom &&
                string.Equals(manager.CurrentRoomName, code, StringComparison.OrdinalIgnoreCase))
            {
                SetStatusText($"<color=#F8C93E>Already in room {code}</color>");
                return;
            }

            displayedRoomCode = code;
            manager.SetLocalPlayerColor(localColorIndex);
            manager.JoinRoomByCode(code, GetSavedNickname());
            RefreshUI(manager.ConnectionState, $"Joining room {code}...");
        }

        public void OnClickLeaveAndClose()
        {
            EnsureManager();
            if (manager != null &&
                (manager.ConnectionState == MultiplayerConnectionState.InRoom ||
                 manager.ConnectionState == MultiplayerConnectionState.Connecting))
            {
                manager.LeaveRoom();
            }
            displayedRoomCode = string.Empty;
            gameObject.SetActive(false);
        }

        private void HandleJoinCodeEdited(string raw)
        {
            if (joinCodeInput == null) return;
            string upper = NightfallMultiplayerManager.NormalizeRoomCode(raw);
            if (!string.Equals(raw, upper, StringComparison.Ordinal))
                joinCodeInput.SetTextWithoutNotify(upper);
        }

        private static string GetSavedNickname()
        {
            string saved = PlayerPrefs.GetString("Nightfall_Nickname", string.Empty);
            if (!string.IsNullOrWhiteSpace(saved)) return saved.Trim();
            string generated = "Survivor_" + UnityEngine.Random.Range(100, 999);
            PlayerPrefs.SetString("Nightfall_Nickname", generated);
            return generated;
        }

        private void HandleStateChanged(MultiplayerConnectionState state, string message)
        {
            if (manager != null && !string.IsNullOrWhiteSpace(manager.CurrentRoomName))
                displayedRoomCode = manager.CurrentRoomName;
            RefreshUI(state, message);
        }

        private void HandlePlayersChanged(IReadOnlyList<NetworkPlayerSummary> players)
        {
            RefreshStageAndOverlays(players);
            RefreshPrimaryButton(manager != null ? manager.ConnectionState : MultiplayerConnectionState.Offline);
            RefreshRoomStatusSummary(manager != null ? manager.ConnectionState : MultiplayerConnectionState.Offline, null);
        }

        private void RefreshColorPickerVisuals()
        {
            if (colorSelectionRings == null) return;
            for (int i = 0; i < colorSelectionRings.Length; i++)
            {
                if (colorSelectionRings[i] != null)
                    colorSelectionRings[i].SetActive(i == localColorIndex);
            }
        }

        public void RefreshUI(MultiplayerConnectionState state, string message)
        {
            if (manager != null && !string.IsNullOrWhiteSpace(manager.CurrentRoomName))
                displayedRoomCode = manager.CurrentRoomName;

            if (roomCodeValueLabel != null)
            {
                roomCodeValueLabel.text = string.IsNullOrWhiteSpace(displayedRoomCode)
                    ? "------"
                    : displayedRoomCode;
            }

            if (roomCodeHintLabel != null && copyFeedbackUntil <= 0f)
                roomCodeHintLabel.text = "Click to copy";

            bool busy = state == MultiplayerConnectionState.Disconnecting;
            if (joinCodeInput != null) joinCodeInput.interactable = !busy;
            if (joinRoomButton != null) joinRoomButton.interactable = !busy;

            RefreshRoomStatusSummary(state, message);
            RefreshPrimaryButton(state);
            RefreshStageAndOverlays(manager != null ? manager.Players : null);
        }

        private void RefreshRoomStatusSummary(MultiplayerConnectionState state, string message)
        {
            if (statusLabel == null) return;

            if (state == MultiplayerConnectionState.InRoom && manager != null)
            {
                int count = manager.Players != null ? manager.Players.Count : 1;
                int max = manager.DefaultMaxPlayers;
                if (manager.IsLocalHost)
                {
                    manager.GetClientReadyCounts(out int readyClients, out int totalClients);
                    if (totalClients == 0)
                        SetStatusText($"<color=#5CE08A>{count}/{max} Players</color>  •  Host Ready — Share code or Start Game");
                    else if (readyClients >= totalClients)
                        SetStatusText($"<color=#5CE08A>{count}/{max} Players</color>  •  <color=#F8C93E>All Players Ready!</color>");
                    else
                        SetStatusText($"<color=#5CE08A>{count}/{max} Players</color>  •  Waiting for Ready ({readyClients}/{totalClients})");
                }
                else
                {
                    SetStatusText(manager.LocalIsReady
                        ? $"<color=#5CE08A>{count}/{max} Players</color>  •  <color=#F8C93E>Ready! Waiting for Host...</color>"
                        : $"<color=#5CE08A>{count}/{max} Players</color>  •  Click READY when prepared");
                }
                return;
            }

            if (state == MultiplayerConnectionState.Connecting)
            {
                SetStatusText($"<color=#F8C93E>{(string.IsNullOrEmpty(message) ? "Connecting..." : message)}</color>");
            }
            else if (state == MultiplayerConnectionState.Disconnecting)
            {
                SetStatusText("<color=#F8C93E>Switching room...</color>");
            }
            else if (state == MultiplayerConnectionState.Error)
            {
                SetStatusText($"<color=#F0625C>{(string.IsNullOrEmpty(message) ? "Connection failed" : message)}</color>");
            }
            else
            {
                SetStatusText(string.IsNullOrEmpty(message) ? "Offline Preview" : message);
            }
        }

        private void SetStatusText(string text)
        {
            if (statusLabel != null)
                statusLabel.text = text;
        }

        private void RefreshPrimaryButton(MultiplayerConnectionState state)
        {
            if (primaryActionButton == null) return;

            bool inRoom = state == MultiplayerConnectionState.InRoom && manager != null;
            bool isHost = manager == null || manager.IsLocalHost;

            if (!inRoom)
            {
                primaryActionButton.interactable = false;
                if (primaryActionLabel != null)
                {
                    primaryActionLabel.text = state == MultiplayerConnectionState.Connecting
                        ? "CONNECTING..."
                        : (isHost ? "START GAME" : "READY");
                    primaryActionLabel.color = PrimaryLightTextColor;
                }
                if (primaryActionBackground != null)
                    primaryActionBackground.color = PrimaryDisabledColor;
                return;
            }

            if (isHost)
            {
                bool allReady = manager.AreAllClientsReady();
                manager.GetClientReadyCounts(out int readyClients, out int totalClients);
                primaryActionButton.interactable = allReady;
                if (primaryActionLabel != null)
                {
                    primaryActionLabel.text = allReady
                        ? "START GAME"
                        : $"WAITING ({readyClients}/{totalClients})";
                    primaryActionLabel.color = allReady ? PrimaryDarkTextColor : PrimaryLightTextColor;
                }
                if (primaryActionBackground != null)
                    primaryActionBackground.color = allReady ? PrimaryGoldColor : PrimaryDisabledColor;
            }
            else
            {
                bool ready = manager.LocalIsReady;
                primaryActionButton.interactable = true;
                if (primaryActionLabel != null)
                {
                    primaryActionLabel.text = ready ? "READY ✓" : "READY";
                    primaryActionLabel.color = ready ? PrimaryLightTextColor : PrimaryDarkTextColor;
                }
                if (primaryActionBackground != null)
                    primaryActionBackground.color = ready ? PrimaryReadyOnColor : PrimaryGoldColor;
            }
        }

        private void RefreshStageAndOverlays(IReadOnlyList<NetworkPlayerSummary> players)
        {
            bool hasRoomPlayers = players != null && players.Count > 0;

            for (int i = 0; i < LobbyPlayerPreviewStage.MaxSlots; i++)
            {
                bool occupied;
                string displayName;
                int colorIdx;
                bool isReady;

                if (hasRoomPlayers)
                {
                    if (i < players.Count)
                    {
                        var p = players[i];
                        occupied = true;
                        displayName = p.isLocal
                            ? "YOU"
                            : (string.IsNullOrWhiteSpace(p.nickname) ? $"Player {p.playerId}" : p.nickname);
                        colorIdx = p.isLocal ? localColorIndex : PlayerColorCustomization.ClampIndex(p.colorIndex);
                        isReady = p.isReady;
                    }
                    else
                    {
                        occupied = false;
                        displayName = string.Empty;
                        colorIdx = 0;
                        isReady = false;
                    }
                }
                else
                {
                    // Before Photon Fusion connects, display local player in Slot 0 on the 3D stage immediately
                    if (i == 0)
                    {
                        occupied = true;
                        displayName = "YOU";
                        colorIdx = localColorIndex;
                        isReady = false;
                    }
                    else
                    {
                        occupied = false;
                        displayName = string.Empty;
                        colorIdx = 0;
                        isReady = false;
                    }
                }

                if (previewStage != null)
                    previewStage.SetSlotState(i, occupied, colorIdx);

                if (slotOverlays != null && i < slotOverlays.Length && slotOverlays[i] != null)
                {
                    var ov = slotOverlays[i];
                    if (ov.anchorRect != null)
                        ov.anchorRect.gameObject.SetActive(occupied);
                    if (ov.nameLabel != null)
                        ov.nameLabel.text = displayName;
                    if (ov.readyTickObject != null)
                        ov.readyTickObject.SetActive(occupied && isReady);
                }
            }

            UpdateSlotOverlayPositions();
        }

        public void UpdateSlotOverlayPositions()
        {
            if (previewStage == null || !previewStage.IsBuilt || slotOverlays == null) return;

            for (int i = 0; i < slotOverlays.Length && i < LobbyPlayerPreviewStage.MaxSlots; i++)
            {
                var ov = slotOverlays[i];
                if (ov == null || ov.anchorRect == null || !ov.anchorRect.gameObject.activeSelf) continue;

                if (previewStage.TryGetSlotHeadViewportPoint(i, out Vector2 vp))
                {
                    ov.anchorRect.anchorMin = vp;
                    ov.anchorRect.anchorMax = vp;
                    ov.anchorRect.anchoredPosition = new Vector2(0f, 12f);
                }
            }
        }
    }
}
