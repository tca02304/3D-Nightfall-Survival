using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Full-screen 3D Stage Multiplayer Room UI:
    /// - Shared full-screen 4x MSAA 3D survival cabin stage with 4 standing spots in Generic Player_Idle pose
    /// - Floating overhead nameplates ("YOU" / player name) + golden Ready checkmark above each 3D model
    /// - Top-Left: Circular "X" BackMenu button (awaits Runner.Shutdown() & closes panel back to Home)
    /// - Top-Right: Prominent "Out Room" button (awaits Runner.Shutdown(), cleans up old room & returns to Create/Join Room screen)
    /// - Top-Center: Large Room Code pill (click to Copy when in room)
    /// - Bottom-Center: Circular Player color swatch row + Main CTA ("CREATE ROOM" when offline, "START GAME" for Host, "READY" for Client)
    /// - Bottom-Left: Room Code input field + "Join Room" button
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

        [Header("Top-Left BackMenu (X) & Top-Right Out Room")]
        [SerializeField] private Button leaveCloseButton;
        [SerializeField] private Button outRoomButton;
        [SerializeField] private Image outRoomBackground;
        [SerializeField] private TMP_Text outRoomLabel;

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
        [Tooltip("When false (default), opening Multiplayer starts cleanly at the Create/Find Room screen without auto-joining any previous room.")]
        [SerializeField] private bool autoCreateRoomOnEnable = false;

        private NightfallMultiplayerManager manager;
        private int localColorIndex;
        private string displayedRoomCode = string.Empty;
        private float copyFeedbackUntil;
        private bool isShuttingDownRoom;

        private static readonly Color PrimaryGoldColor = new Color(0.97f, 0.78f, 0.22f, 1f);
        private static readonly Color PrimaryReadyOnColor = new Color(0.22f, 0.78f, 0.48f, 1f);
        private static readonly Color PrimaryDisabledColor = new Color(0.32f, 0.34f, 0.39f, 0.92f);
        private static readonly Color PrimaryDarkTextColor = new Color(0.16f, 0.12f, 0.06f, 1f);
        private static readonly Color PrimaryLightTextColor = new Color(0.96f, 0.97f, 0.99f, 1f);
        private static readonly Color OutRoomActiveColor = new Color(0.84f, 0.26f, 0.26f, 0.96f);
        private static readonly Color OutRoomDisabledColor = new Color(0.24f, 0.26f, 0.31f, 0.72f);

        public LobbyPlayerPreviewStage PreviewStage => previewStage;
        public int LocalColorIndex => localColorIndex;
        public string DisplayedRoomCode => displayedRoomCode;
        public Button PrimaryActionButton => primaryActionButton;
        public TMP_Text PrimaryActionLabel => primaryActionLabel;
        public Button LeaveCloseButton => leaveCloseButton;
        public Button OutRoomButton => outRoomButton;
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
            isShuttingDownRoom = false;
            EnsureManager();
            EnsureFullScreenStretch();
            WireButtons();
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

            MultiplayerConnectionState currentState = manager != null ? manager.ConnectionState : MultiplayerConnectionState.Offline;
            if (currentState == MultiplayerConnectionState.Offline || currentState == MultiplayerConnectionState.Error)
            {
                displayedRoomCode = string.Empty;
                if (joinCodeInput != null)
                    joinCodeInput.SetTextWithoutNotify(string.Empty);

                if (autoCreateRoomOnEnable && manager != null)
                {
                    BeginAutoCreateRoom();
                }
                else
                {
                    RefreshUI(MultiplayerConnectionState.Offline, string.Empty);
                }
            }
            else
            {
                displayedRoomCode = manager != null ? manager.CurrentRoomName : string.Empty;
                RefreshUI(currentState, manager != null ? manager.SdkDiagnosticMessage : string.Empty);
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
                    roomCodeHintLabel.text = string.IsNullOrWhiteSpace(displayedRoomCode) ? "Create or Join Room" : "Click to copy";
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
            WireButton(outRoomButton, OnClickOutRoom);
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
            if (isShuttingDownRoom) return;
            EnsureManager();
            if (manager == null) return;

            MultiplayerConnectionState st = manager.ConnectionState;
            if (st == MultiplayerConnectionState.Offline || st == MultiplayerConnectionState.Error)
            {
                BeginAutoCreateRoom();
                return;
            }

            if (st != MultiplayerConnectionState.InRoom)
                return;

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
            if (isShuttingDownRoom) return;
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

        /// <summary>
        /// "Out Room" button: awaits NetworkRunner.Shutdown(), destroys current NetworkRunner & room state,
        /// and keeps MultiplayerRoomPanel open on the clean Create/Find Room screen.
        /// </summary>
        public void OnClickOutRoom()
        {
            if (isShuttingDownRoom) return;
            _ = OutRoomAsync();
        }

        public async Task OutRoomAsync()
        {
            if (isShuttingDownRoom) return;
            isShuttingDownRoom = true;
            EnsureManager();

            displayedRoomCode = string.Empty;
            if (joinCodeInput != null)
                joinCodeInput.SetTextWithoutNotify(string.Empty);

            RefreshUI(MultiplayerConnectionState.Disconnecting, "Leaving room...");

            try
            {
                if (manager != null)
                    await manager.LeaveRoomAsync();
            }
            finally
            {
                isShuttingDownRoom = false;
            }

            if (this == null) return;
            displayedRoomCode = string.Empty;
            RefreshUI(MultiplayerConnectionState.Offline, "Left room — Create a new room or enter a Room Code");
        }

        /// <summary>
        /// Top-Left "X" / BackMenu button: awaits NetworkRunner.Shutdown(), destroys current NetworkRunner,
        /// and closes MultiplayerRoomPanel back to Home.
        /// </summary>
        public void OnClickLeaveAndClose()
        {
            if (isShuttingDownRoom) return;
            _ = LeaveAndCloseToHomeAsync();
        }

        public async Task LeaveAndCloseToHomeAsync()
        {
            if (isShuttingDownRoom) return;
            isShuttingDownRoom = true;
            EnsureManager();

            displayedRoomCode = string.Empty;
            if (joinCodeInput != null)
                joinCodeInput.SetTextWithoutNotify(string.Empty);

            RefreshUI(MultiplayerConnectionState.Disconnecting, "Disconnecting...");

            try
            {
                if (manager != null)
                    await manager.LeaveRoomAsync();
            }
            finally
            {
                isShuttingDownRoom = false;
            }

            if (this == null) return;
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
            if (state == MultiplayerConnectionState.Offline || state == MultiplayerConnectionState.Disconnecting)
            {
                displayedRoomCode = string.Empty;
            }
            else if (manager != null && !string.IsNullOrWhiteSpace(manager.CurrentRoomName))
            {
                displayedRoomCode = manager.CurrentRoomName;
            }
            RefreshUI(state, message);
        }

        private void HandlePlayersChanged(IReadOnlyList<NetworkPlayerSummary> players)
        {
            RefreshStageAndOverlays(players);
            RefreshPrimaryButton(manager != null ? manager.ConnectionState : MultiplayerConnectionState.Offline);
            RefreshOutRoomButton(manager != null ? manager.ConnectionState : MultiplayerConnectionState.Offline);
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
            if (state == MultiplayerConnectionState.Offline || state == MultiplayerConnectionState.Disconnecting)
            {
                displayedRoomCode = string.Empty;
            }
            else if (manager != null && !string.IsNullOrWhiteSpace(manager.CurrentRoomName))
            {
                displayedRoomCode = manager.CurrentRoomName;
            }

            bool hasActiveRoomCode = !string.IsNullOrWhiteSpace(displayedRoomCode) &&
                                     (state == MultiplayerConnectionState.InRoom || state == MultiplayerConnectionState.Connecting);

            if (roomCodeValueLabel != null)
            {
                roomCodeValueLabel.text = hasActiveRoomCode ? displayedRoomCode : "------";
            }

            if (roomCodeCopyButton != null)
                roomCodeCopyButton.interactable = hasActiveRoomCode;

            if (roomCodeHintLabel != null && copyFeedbackUntil <= 0f)
                roomCodeHintLabel.text = hasActiveRoomCode ? "Click to copy" : "Create or Join Room";

            bool busy = state == MultiplayerConnectionState.Disconnecting || isShuttingDownRoom;
            if (joinCodeInput != null) joinCodeInput.interactable = !busy;
            if (joinRoomButton != null) joinRoomButton.interactable = !busy;
            if (leaveCloseButton != null) leaveCloseButton.interactable = !busy;

            RefreshOutRoomButton(state);
            RefreshRoomStatusSummary(state, message);
            RefreshPrimaryButton(state);
            RefreshStageAndOverlays(manager != null ? manager.Players : null);
        }

        private void RefreshOutRoomButton(MultiplayerConnectionState state)
        {
            if (outRoomButton == null) return;
            outRoomButton.gameObject.SetActive(true);

            bool canLeaveRoom = !isShuttingDownRoom &&
                                (state == MultiplayerConnectionState.InRoom || state == MultiplayerConnectionState.Connecting);
            outRoomButton.interactable = canLeaveRoom;

            if (outRoomBackground != null)
                outRoomBackground.color = canLeaveRoom ? OutRoomActiveColor : OutRoomDisabledColor;

            if (outRoomLabel != null)
            {
                outRoomLabel.text = (isShuttingDownRoom || state == MultiplayerConnectionState.Disconnecting)
                    ? "LEAVING..."
                    : "OUT ROOM";
                outRoomLabel.color = canLeaveRoom
                    ? Color.white
                    : new Color(0.82f, 0.84f, 0.88f, 0.55f);
            }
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
            else if (state == MultiplayerConnectionState.Disconnecting || isShuttingDownRoom)
            {
                SetStatusText("<color=#F8C93E>Leaving room...</color>");
            }
            else if (state == MultiplayerConnectionState.Error)
            {
                SetStatusText($"<color=#F0625C>{(string.IsNullOrEmpty(message) ? "Connection failed" : message)}</color>");
            }
            else
            {
                SetStatusText(string.IsNullOrEmpty(message)
                    ? "Not in a room  •  Click <color=#F8C93E>CREATE ROOM</color> or enter a code to <color=#6CB2FF>Join Room</color>"
                    : message);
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

            if (state == MultiplayerConnectionState.Offline || state == MultiplayerConnectionState.Error)
            {
                bool canCreate = !isShuttingDownRoom;
                primaryActionButton.interactable = canCreate;
                if (primaryActionLabel != null)
                {
                    primaryActionLabel.text = "CREATE ROOM";
                    primaryActionLabel.color = canCreate ? PrimaryDarkTextColor : PrimaryLightTextColor;
                }
                if (primaryActionBackground != null)
                    primaryActionBackground.color = canCreate ? PrimaryGoldColor : PrimaryDisabledColor;
                return;
            }

            bool inRoom = state == MultiplayerConnectionState.InRoom && manager != null && !isShuttingDownRoom;
            bool isHost = manager == null || manager.IsLocalHost;

            if (!inRoom)
            {
                primaryActionButton.interactable = false;
                if (primaryActionLabel != null)
                {
                    primaryActionLabel.text = (state == MultiplayerConnectionState.Disconnecting || isShuttingDownRoom)
                        ? "LEAVING..."
                        : "CONNECTING...";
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
            bool hasRoomPlayers = players != null && players.Count > 0 &&
                                  manager != null && manager.ConnectionState == MultiplayerConnectionState.InRoom;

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
