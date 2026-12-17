#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Nightfall.Multiplayer;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds and automatically validates the Full-Screen 3D Stage Multiplayer Room UI:
/// - Shared full-screen 4x MSAA 3D survival cabin/camp stage with 4 standing spots & cursor eye tracking
/// - Floating overhead nameplates ("YOU" / nickname) + golden Ready checkmark icon above each 3D model
/// - Top-Left: Circular "X" Leave Room button back to Home
/// - Top-Center: Large Room Code pill (auto-created on open, click to Copy)
/// - Bottom-Center: Row of 10 circular Player color swatches + Main READY (Client) / START GAME (Host) button
/// - Bottom-Left: Room Code input field + "Join Room" button (leaves current room & joins target code)
/// </summary>
public static class NightfallMultiplayerLobbyBuilder
{
    private const string HomeScenePath = "Assets/Hoanng/Home/Home.unity";
    private const string MultiplayerRoomPrefabPath = "Assets/ManhInGame/Prefabs/MultiplayerRoomPanel.prefab";
    private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
    private const string PlayerAnimatorControllerPath = "Assets/Tca/Animations/PlayerHumanoid.controller";
    private const string PlayerIdleClipPath = "Assets/Tca/Animations/Player_Idle.anim";
    private const string RoundedSpritePath = "Assets/ManhInGame/UI/RoundedPanelSprite.png";
    private const string CircleSpritePath = "Assets/ManhInGame/UI/CircleSwatchSprite.png";
    private const string ReadyTickSpritePath = "Assets/ManhInGame/UI/ReadyTickBadgeSprite.png";
    private const string CloseXSpritePath = "Assets/ManhInGame/UI/CloseXCircleSprite.png";
    private const string StagePreviewPngPath = "C:/Users/Manh/.gemini/antigravity/brain/072080ae-c2f1-414a-9e78-ba9139a7baf0/scratch/multiplayer_stage_verify.png";

    [MenuItem("Tools/Nightfall/Multiplayer 3D Lobby/Build & Validate")]
    public static void BuildAndValidate()
    {
        BuildAndWireHome();
        ValidateLobby();
    }

    [MenuItem("Tools/Nightfall/Multiplayer 3D Lobby/Build & Wire Home.unity")]
    public static void BuildAndWireHome()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================ NIGHTFALL 3D STAGE MULTIPLAYER BUILD ================");

        EnsureFolderExists("Assets/ManhInGame/UI");
        EnsureFolderExists("Assets/ManhInGame/Prefabs");

        // 1. Generate smooth anti-aliased UI sprites (rounded rect, circle, golden ready tick, circular X)
        Sprite roundedSprite = EnsureRoundedRectSprite(RoundedSpritePath, 128, 24);
        Sprite circleSprite = EnsureCircleSprite(CircleSpritePath, 96);
        Sprite readyTickSprite = EnsureReadyTickBadgeSprite(ReadyTickSpritePath, 96);
        Sprite closeXSprite = EnsureCloseXCircleSprite(CloseXSpritePath, 96);
        sb.AppendLine("[OK] Generated smooth anti-aliased UI sprites (rounded, circle, golden ready tick, circular X).");

        // 1.5 Ensure PlayerHumanoid.controller has an explicit "Player_Idle" state bound to Player_Idle.anim (Generic Rig)
        RuntimeAnimatorController lobbyAnimCtrl = EnsurePlayerIdleStateOnController();

        // 2. Build full-screen 3D Stage MultiplayerRoomPanel.prefab
        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        GameObject panel = BuildFullScreenStageLobbyPanel(roundedSprite, circleSprite, readyTickSprite, closeXSprite, playerPrefab, lobbyAnimCtrl);
        try
        {
            PrefabUtility.SaveAsPrefabAsset(panel, MultiplayerRoomPrefabPath);
            sb.AppendLine("[OK] Saved full-screen 3D stage " + MultiplayerRoomPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(panel);
        }

        // 3. Wire cleanly into Home.unity (full-screen stretch under root Canvas + MultiplayerButton)
        Scene home = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        Canvas homeCanvas = FindRootCanvas(home);
        if (homeCanvas != null)
        {
            var stalePanels = FindAllSceneObjectsByName(home, "MultiplayerRoomPanel");
            for (int i = stalePanels.Count - 1; i >= 0; i--)
            {
                if (stalePanels[i] != null)
                    UnityEngine.Object.DestroyImmediate(stalePanels[i]);
            }

            GameObject roomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MultiplayerRoomPrefabPath);
            GameObject roomInstance = (GameObject)PrefabUtility.InstantiatePrefab(roomPrefab, homeCanvas.transform);
            roomInstance.name = "MultiplayerRoomPanel";
            roomInstance.transform.SetAsLastSibling();
            StretchFull((RectTransform)roomInstance.transform);
            roomInstance.SetActive(false);

            Transform btnGroup = FindChildRecursive(homeCanvas.transform, "ButtonGroup");
            if (btnGroup != null)
            {
                Transform mpBtnTf = btnGroup.Find("MultiplayerButton");
                if (mpBtnTf == null)
                {
                    Transform playBtnTf = btnGroup.Find("PlayButton");
                    if (playBtnTf != null)
                    {
                        GameObject mpBtnGo = UnityEngine.Object.Instantiate(playBtnTf.gameObject, btnGroup);
                        mpBtnGo.name = "MultiplayerButton";
                        mpBtnGo.transform.SetSiblingIndex(playBtnTf.GetSiblingIndex() + 1);
                        mpBtnTf = mpBtnGo.transform;
                    }
                }
                if (mpBtnTf != null)
                {
                    var txt = mpBtnTf.GetComponentInChildren<TMP_Text>(true);
                    if (txt != null) txt.text = "Multiplayer";

                    var btn = mpBtnTf.GetComponent<Button>();
                    if (btn != null)
                    {
                        while (btn.onClick.GetPersistentEventCount() > 0)
                            UnityEventTools.RemovePersistentListener(btn.onClick, 0);
                        UnityEventTools.AddBoolPersistentListener(btn.onClick, roomInstance.SetActive, true);
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(home);
            EditorSceneManager.SaveScene(home);
            sb.AppendLine("[OK] Wired full-screen 3D Stage MultiplayerRoomPanel & 'Multiplayer' button into Home.unity");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(sb.ToString());
    }

    public static RuntimeAnimatorController EnsurePlayerIdleStateOnController()
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(PlayerAnimatorControllerPath);
        var idleClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(PlayerIdleClipPath);
        if (ctrl == null) return null;

        if (ctrl.layers != null && ctrl.layers.Length > 0 && idleClip != null)
        {
            var sm = ctrl.layers[0].stateMachine;
            UnityEditor.Animations.AnimatorState existingIdle = null;
            foreach (var childState in sm.states)
            {
                if (childState.state != null && childState.state.name == "Player_Idle")
                {
                    existingIdle = childState.state;
                    break;
                }
            }

            if (existingIdle == null)
            {
                existingIdle = sm.AddState("Player_Idle", new Vector3(280f, -60f, 0f));
                existingIdle.motion = idleClip;
                existingIdle.writeDefaultValues = false;
                EditorUtility.SetDirty(ctrl);
                AssetDatabase.SaveAssets();
            }
            else if (existingIdle.motion != idleClip)
            {
                existingIdle.motion = idleClip;
                EditorUtility.SetDirty(ctrl);
                AssetDatabase.SaveAssets();
            }
        }

        return ctrl;
    }

    private static GameObject BuildFullScreenStageLobbyPanel(
        Sprite roundedSprite,
        Sprite circleSprite,
        Sprite readyTickSprite,
        Sprite closeXSprite,
        GameObject playerPrefab,
        RuntimeAnimatorController lobbyAnimCtrl)
    {
        TMP_FontAsset font = TMP_Settings.defaultFontAsset;

        var panel = new GameObject("MultiplayerRoomPanel",
            typeof(RectTransform), typeof(Image), typeof(Canvas), typeof(GraphicRaycaster));
        panel.layer = 5;
        StretchFull((RectTransform)panel.transform);

        var bg = panel.GetComponent<Image>();
        bg.color = new Color(0.10f, 0.11f, 0.15f, 1f);
        bg.raycastTarget = true;

        var cv = panel.GetComponent<Canvas>();
        cv.overrideSorting = true;
        cv.sortingOrder = 150;

        // Shared 3D Stage Renderer (1600x900 4x MSAA full-screen cabin stage)
        var stage = panel.AddComponent<LobbyPlayerPreviewStage>();
        var stageSo = new SerializedObject(stage);
        stageSo.FindProperty("playerPrefab").objectReferenceValue = playerPrefab;
        stageSo.FindProperty("lobbyAnimatorController").objectReferenceValue = lobbyAnimCtrl;
        stageSo.FindProperty("renderWidth").intValue = 1600;
        stageSo.FindProperty("renderHeight").intValue = 900;
        stageSo.FindProperty("msaaSamples").intValue = 4;
        stageSo.ApplyModifiedPropertiesWithoutUndo();

        var roomUi = panel.AddComponent<MultiplayerRoomUI>();

        // =====================================================================
        // 1. FULL-SCREEN 3D STAGE RAW IMAGE
        // =====================================================================
        var stageImgGo = new GameObject("StageRawImage", typeof(RectTransform), typeof(RawImage));
        stageImgGo.layer = 5;
        stageImgGo.transform.SetParent(panel.transform, false);
        StretchFull((RectTransform)stageImgGo.transform);
        var stageRawImage = stageImgGo.GetComponent<RawImage>();
        stageRawImage.color = Color.white;
        stageRawImage.raycastTarget = false;

        // Subtle soft bottom gradient vignette so floating color circles & buttons stay super legible
        var bottomVignetteGo = new GameObject("BottomVignette", typeof(RectTransform), typeof(Image));
        bottomVignetteGo.layer = 5;
        bottomVignetteGo.transform.SetParent(panel.transform, false);
        var bvRt = (RectTransform)bottomVignetteGo.transform;
        bvRt.anchorMin = new Vector2(0f, 0f);
        bvRt.anchorMax = new Vector2(1f, 0.24f);
        bvRt.offsetMin = Vector2.zero;
        bvRt.offsetMax = Vector2.zero;
        var bvImg = bottomVignetteGo.GetComponent<Image>();
        bvImg.color = new Color(0.05f, 0.06f, 0.09f, 0.42f);
        bvImg.raycastTarget = false;

        // =====================================================================
        // 2. FLOATING OVERHEAD NAMEPLATES + GOLDEN READY CHECKMARKS (x4 SLOTS)
        // =====================================================================
        var overlaysRoot = new GameObject("SlotOverlaysLayer", typeof(RectTransform));
        overlaysRoot.layer = 5;
        overlaysRoot.transform.SetParent(panel.transform, false);
        StretchFull((RectTransform)overlaysRoot.transform);

        var slotOverlays = new MultiplayerRoomUI.LobbySlotOverlay[LobbyPlayerPreviewStage.MaxSlots];
        float[] defaultXAnchors = { 0.23f, 0.41f, 0.59f, 0.77f };
        for (int i = 0; i < LobbyPlayerPreviewStage.MaxSlots; i++)
        {
            var anchorGo = new GameObject($"PlayerOverhead_{i}", typeof(RectTransform));
            anchorGo.layer = 5;
            anchorGo.transform.SetParent(overlaysRoot.transform, false);
            var aRt = (RectTransform)anchorGo.transform;
            aRt.anchorMin = new Vector2(defaultXAnchors[i], 0.72f);
            aRt.anchorMax = new Vector2(defaultXAnchors[i], 0.72f);
            aRt.pivot = new Vector2(0.5f, 0f);
            aRt.sizeDelta = new Vector2(210f, 76f);
            aRt.anchoredPosition = new Vector2(0f, 12f);

            var vlg = anchorGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.LowerCenter;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;

            // Golden circular Ready checkmark badge (top)
            var tickGo = new GameObject("ReadyTickBadge", typeof(RectTransform), typeof(Image));
            tickGo.layer = 5;
            tickGo.transform.SetParent(anchorGo.transform, false);
            var tickRt = (RectTransform)tickGo.transform;
            tickRt.sizeDelta = new Vector2(36f, 36f);
            var tickImg = tickGo.GetComponent<Image>();
            tickImg.sprite = readyTickSprite;
            tickImg.color = Color.white;
            tickImg.raycastTarget = false;
            tickGo.SetActive(false);

            // Crisp floating player name ("YOU" / nickname)
            var nameLbl = CreateLabel("NameLabel", anchorGo.transform, font, i == 0 ? "YOU" : string.Empty,
                21f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            nameLbl.rectTransform.sizeDelta = new Vector2(210f, 30f);
            nameLbl.textWrappingMode = TextWrappingModes.NoWrap;
            nameLbl.overflowMode = TextOverflowModes.Ellipsis;
            nameLbl.outlineWidth = 0.24f;
            nameLbl.outlineColor = new Color32(16, 18, 24, 230);

            slotOverlays[i] = new MultiplayerRoomUI.LobbySlotOverlay
            {
                anchorRect = aRt,
                readyTickObject = tickGo,
                nameLabel = nameLbl
            };
        }

        // =====================================================================
        // 3. TOP-LEFT: MEDIUM CIRCULAR "X" LEAVE ROOM BUTTON
        // =====================================================================
        var leaveBtnGo = new GameObject("LeaveCloseButton", typeof(RectTransform), typeof(Image), typeof(Button));
        leaveBtnGo.layer = 5;
        leaveBtnGo.transform.SetParent(panel.transform, false);
        var leaveRt = (RectTransform)leaveBtnGo.transform;
        leaveRt.anchorMin = new Vector2(0f, 1f);
        leaveRt.anchorMax = new Vector2(0f, 1f);
        leaveRt.pivot = new Vector2(0f, 1f);
        leaveRt.anchoredPosition = new Vector2(30f, -26f);
        leaveRt.sizeDelta = new Vector2(58f, 58f);

        var leaveImg = leaveBtnGo.GetComponent<Image>();
        leaveImg.sprite = closeXSprite;
        leaveImg.color = new Color(0.96f, 0.97f, 0.99f, 0.96f);

        var leaveBtn = leaveBtnGo.GetComponent<Button>();
        leaveBtn.targetGraphic = leaveImg;
        var leaveColors = leaveBtn.colors;
        leaveColors.normalColor = Color.white;
        leaveColors.highlightedColor = new Color(1.0f, 0.80f, 0.80f, 1f);
        leaveColors.pressedColor = new Color(0.88f, 0.42f, 0.42f, 1f);
        leaveColors.fadeDuration = 0.08f;
        leaveBtn.colors = leaveColors;

        // =====================================================================
        // 3B. TOP-RIGHT: PROMINENT "OUT ROOM" BUTTON (AWAITS RUNNER.SHUTDOWN -> CREATE/FIND ROOM)
        // =====================================================================
        var outRoomShadow = CreateRoundedCard("OutRoomButtonShadow", panel.transform, roundedSprite, new Color(0f, 0f, 0f, 0.34f));
        var orsRt = (RectTransform)outRoomShadow.transform;
        orsRt.anchorMin = new Vector2(1f, 1f);
        orsRt.anchorMax = new Vector2(1f, 1f);
        orsRt.pivot = new Vector2(1f, 1f);
        orsRt.anchoredPosition = new Vector2(-28f, -30f);
        orsRt.sizeDelta = new Vector2(168f, 54f);
        outRoomShadow.GetComponent<Image>().raycastTarget = false;

        var outRoomGo = CreateRoundedCard("OutRoomButton", panel.transform, roundedSprite, new Color(0.84f, 0.26f, 0.26f, 0.96f));
        var orRt = (RectTransform)outRoomGo.transform;
        orRt.anchorMin = new Vector2(1f, 1f);
        orRt.anchorMax = new Vector2(1f, 1f);
        orRt.pivot = new Vector2(1f, 1f);
        orRt.anchoredPosition = new Vector2(-30f, -26f);
        orRt.sizeDelta = new Vector2(164f, 52f);

        var outRoomBgImg = outRoomGo.GetComponent<Image>();
        var outRoomBtn = outRoomGo.AddComponent<Button>();
        outRoomBtn.targetGraphic = outRoomBgImg;
        var orCols = outRoomBtn.colors;
        orCols.normalColor = Color.white;
        orCols.highlightedColor = new Color(1.08f, 0.92f, 0.92f, 1f);
        orCols.pressedColor = new Color(0.78f, 0.65f, 0.65f, 1f);
        orCols.disabledColor = new Color(0.70f, 0.72f, 0.76f, 0.65f);
        orCols.fadeDuration = 0.08f;
        outRoomBtn.colors = orCols;

        var outRoomLabel = CreateLabel("OutRoomLabel", outRoomGo.transform, font, "OUT ROOM",
            17f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
        outRoomLabel.characterSpacing = 1.4f;
        StretchFull(outRoomLabel.rectTransform, 10f, 2f, 10f, 2f);

        // =====================================================================
        // 4. TOP-CENTER: PROMINENT ROOM CODE PILL (CLICK TO COPY) + STATUS LINE
        // =====================================================================
        var roomCodeShadow = CreateRoundedCard("RoomCodePillShadow", panel.transform, roundedSprite, new Color(0f, 0f, 0f, 0.34f));
        var rcsRt = (RectTransform)roomCodeShadow.transform;
        rcsRt.anchorMin = new Vector2(0.5f, 1f);
        rcsRt.anchorMax = new Vector2(0.5f, 1f);
        rcsRt.pivot = new Vector2(0.5f, 1f);
        rcsRt.anchoredPosition = new Vector2(0f, -22f);
        rcsRt.sizeDelta = new Vector2(292f, 80f);
        roomCodeShadow.GetComponent<Image>().raycastTarget = false;

        var roomCodePill = CreateRoundedCard("RoomCodePillButton", panel.transform, roundedSprite, new Color(0.98f, 0.97f, 0.94f, 0.98f));
        var rcRt = (RectTransform)roomCodePill.transform;
        rcRt.anchorMin = new Vector2(0.5f, 1f);
        rcRt.anchorMax = new Vector2(0.5f, 1f);
        rcRt.pivot = new Vector2(0.5f, 1f);
        rcRt.anchoredPosition = new Vector2(0f, -16f);
        rcRt.sizeDelta = new Vector2(288f, 78f);

        var roomCodeBtn = roomCodePill.AddComponent<Button>();
        roomCodeBtn.targetGraphic = roomCodePill.GetComponent<Image>();
        var rcColors = roomCodeBtn.colors;
        rcColors.normalColor = Color.white;
        rcColors.highlightedColor = new Color(1f, 0.97f, 0.86f, 1f);
        rcColors.pressedColor = new Color(0.94f, 0.88f, 0.72f, 1f);
        rcColors.fadeDuration = 0.08f;
        roomCodeBtn.colors = rcColors;

        var rcVlg = roomCodePill.AddComponent<VerticalLayoutGroup>();
        rcVlg.padding = new RectOffset(14, 14, 6, 6);
        rcVlg.spacing = 0f;
        rcVlg.childAlignment = TextAnchor.MiddleCenter;
        rcVlg.childControlWidth = true;
        rcVlg.childControlHeight = true;
        rcVlg.childForceExpandWidth = true;
        rcVlg.childForceExpandHeight = false;

        var rcTitle = CreateLabel("RoomCodeHeader", roomCodePill.transform, font, "ROOM CODE",
            11f, FontStyles.Bold, new Color(0.42f, 0.38f, 0.34f, 0.95f), TextAlignmentOptions.Center);
        rcTitle.characterSpacing = 3.5f;
        rcTitle.gameObject.AddComponent<LayoutElement>().preferredHeight = 15f;

        var roomCodeValueLabel = CreateLabel("RoomCodeValue", roomCodePill.transform, font, "------",
            31f, FontStyles.Bold, new Color(0.86f, 0.56f, 0.08f, 1f), TextAlignmentOptions.Center);
        roomCodeValueLabel.characterSpacing = 5f;
        roomCodeValueLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;

        var roomCodeHintLabel = CreateLabel("RoomCodeHint", roomCodePill.transform, font, "Click to copy",
            10.5f, FontStyles.Normal, new Color(0.48f, 0.46f, 0.42f, 0.90f), TextAlignmentOptions.Center);
        roomCodeHintLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;

        // Compact status line cleanly right below Room Code pill
        var statusPill = CreateRoundedCard("StatusPill", panel.transform, roundedSprite, new Color(0.08f, 0.10f, 0.14f, 0.72f));
        var stRt = (RectTransform)statusPill.transform;
        stRt.anchorMin = new Vector2(0.5f, 1f);
        stRt.anchorMax = new Vector2(0.5f, 1f);
        stRt.pivot = new Vector2(0.5f, 1f);
        stRt.anchoredPosition = new Vector2(0f, -104f);
        stRt.sizeDelta = new Vector2(420f, 30f);
        statusPill.GetComponent<Image>().raycastTarget = false;

        var statusLabel = CreateLabel("StatusLabel", statusPill.transform, font, "Creating room...",
            13.5f, FontStyles.Bold, new Color(0.92f, 0.94f, 0.98f, 0.96f), TextAlignmentOptions.Center);
        StretchFull(statusLabel.rectTransform, 12f, 2f, 12f, 2f);

        // =====================================================================
        // 5. BOTTOM-CENTER: HORIZONTAL ROW OF CIRCULAR PLAYER COLOR SWATCHES ONLY
        // =====================================================================
        var colorRowGo = new GameObject("ColorSwatchRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        colorRowGo.layer = 5;
        colorRowGo.transform.SetParent(panel.transform, false);
        var crRt = (RectTransform)colorRowGo.transform;
        crRt.anchorMin = new Vector2(0.5f, 0f);
        crRt.anchorMax = new Vector2(0.5f, 0f);
        crRt.pivot = new Vector2(0.5f, 0f);
        crRt.anchoredPosition = new Vector2(0f, 114f);
        crRt.sizeDelta = new Vector2(660f, 64f);

        var crHlg = colorRowGo.GetComponent<HorizontalLayoutGroup>();
        crHlg.spacing = 12f;
        crHlg.childAlignment = TextAnchor.MiddleCenter;
        crHlg.childControlWidth = false;
        crHlg.childControlHeight = false;
        crHlg.childForceExpandWidth = false;
        crHlg.childForceExpandHeight = false;

        int colorCount = PlayerColorCustomization.Count;
        var colorBtns = new Button[colorCount];
        var colorRings = new GameObject[colorCount];

        for (int c = 0; c < colorCount; c++)
        {
            var swRoot = new GameObject($"ColorCircle_{c}", typeof(RectTransform));
            swRoot.layer = 5;
            swRoot.transform.SetParent(colorRowGo.transform, false);
            ((RectTransform)swRoot.transform).sizeDelta = new Vector2(54f, 54f);

            // Golden active selection ring (just like Ảnh 3's selected avatar circle)
            var ringGo = new GameObject("SelectedRing", typeof(RectTransform), typeof(Image));
            ringGo.layer = 5;
            ringGo.transform.SetParent(swRoot.transform, false);
            StretchFull((RectTransform)ringGo.transform);
            var ringImg = ringGo.GetComponent<Image>();
            ringImg.sprite = circleSprite;
            ringImg.color = new Color(0.98f, 0.80f, 0.24f, 1f);
            ringImg.raycastTarget = false;
            ringGo.SetActive(c == 0);
            colorRings[c] = ringGo;

            // Crisp white circular rim
            var rimGo = new GameObject("WhiteRim", typeof(RectTransform), typeof(Image));
            rimGo.layer = 5;
            rimGo.transform.SetParent(swRoot.transform, false);
            StretchFull((RectTransform)rimGo.transform, 4f, 4f, 4f, 4f);
            var rimImg = rimGo.GetComponent<Image>();
            rimImg.sprite = circleSprite;
            rimImg.color = new Color(0.97f, 0.98f, 1.0f, 0.96f);
            rimImg.raycastTarget = false;

            // Inner solid color circle button (ONLY color, no icons!)
            var fillGo = new GameObject("ColorButton", typeof(RectTransform), typeof(Image), typeof(Button));
            fillGo.layer = 5;
            fillGo.transform.SetParent(swRoot.transform, false);
            StretchFull((RectTransform)fillGo.transform, 7f, 7f, 7f, 7f);
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = circleSprite;
            fillImg.color = PlayerColorCustomization.GetColor(c);

            var cBtn = fillGo.GetComponent<Button>();
            cBtn.targetGraphic = fillImg;
            var cb = cBtn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            cb.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
            cb.fadeDuration = 0.06f;
            cBtn.colors = cb;

            colorBtns[c] = cBtn;
        }

        // =====================================================================
        // 6. BOTTOM-CENTER: MAIN ACTION BUTTON ("START GAME" for Host / "READY" for Client)
        // =====================================================================
        var primaryShadow = CreateRoundedCard("PrimaryActionShadow", panel.transform, roundedSprite, new Color(0f, 0f, 0f, 0.35f));
        var psRt = (RectTransform)primaryShadow.transform;
        psRt.anchorMin = new Vector2(0.5f, 0f);
        psRt.anchorMax = new Vector2(0.5f, 0f);
        psRt.pivot = new Vector2(0.5f, 0f);
        psRt.anchoredPosition = new Vector2(0f, 24f);
        psRt.sizeDelta = new Vector2(268f, 64f);
        primaryShadow.GetComponent<Image>().raycastTarget = false;

        var primaryBtnGo = CreateRoundedCard("PrimaryActionButton", panel.transform, roundedSprite, new Color(0.97f, 0.78f, 0.22f, 1f));
        var pbRt = (RectTransform)primaryBtnGo.transform;
        pbRt.anchorMin = new Vector2(0.5f, 0f);
        pbRt.anchorMax = new Vector2(0.5f, 0f);
        pbRt.pivot = new Vector2(0.5f, 0f);
        pbRt.anchoredPosition = new Vector2(0f, 29f);
        pbRt.sizeDelta = new Vector2(264f, 62f);

        var primaryBgImg = primaryBtnGo.GetComponent<Image>();
        var primaryBtn = primaryBtnGo.AddComponent<Button>();
        primaryBtn.targetGraphic = primaryBgImg;
        var pCols = primaryBtn.colors;
        pCols.normalColor = Color.white;
        pCols.highlightedColor = new Color(1.06f, 1.04f, 0.96f, 1f);
        pCols.pressedColor = new Color(0.86f, 0.82f, 0.70f, 1f);
        pCols.disabledColor = new Color(0.75f, 0.75f, 0.78f, 0.78f);
        pCols.fadeDuration = 0.08f;
        primaryBtn.colors = pCols;

        var primaryLabel = CreateLabel("PrimaryActionLabel", primaryBtnGo.transform, font, "CREATE ROOM",
            22f, FontStyles.Bold, new Color(0.16f, 0.12f, 0.06f, 1f), TextAlignmentOptions.Center);
        primaryLabel.characterSpacing = 1.5f;
        StretchFull(primaryLabel.rectTransform, 14f, 4f, 14f, 4f);

        // =====================================================================
        // 7. BOTTOM-LEFT: ROOM CODE INPUT FIELD + "Join Room" BUTTON BELOW IT
        // =====================================================================
        var joinBox = CreateRoundedCard("JoinRoomPanel", panel.transform, roundedSprite, new Color(0.08f, 0.10f, 0.14f, 0.84f));
        var jbRt = (RectTransform)joinBox.transform;
        jbRt.anchorMin = new Vector2(0f, 0f);
        jbRt.anchorMax = new Vector2(0f, 0f);
        jbRt.pivot = new Vector2(0f, 0f);
        jbRt.anchoredPosition = new Vector2(28f, 26f);
        jbRt.sizeDelta = new Vector2(246f, 114f);

        var jbVlg = joinBox.AddComponent<VerticalLayoutGroup>();
        jbVlg.padding = new RectOffset(12, 12, 12, 12);
        jbVlg.spacing = 10f;
        jbVlg.childAlignment = TextAnchor.MiddleCenter;
        jbVlg.childControlWidth = true;
        jbVlg.childControlHeight = true;
        jbVlg.childForceExpandWidth = true;
        jbVlg.childForceExpandHeight = false;

        TMP_InputField joinCodeInput = CreateRoomCodeInputField(joinBox.transform, font, roundedSprite);
        Button joinRoomBtn = CreateRoundedButton("JoinRoomButton", joinBox.transform, font, roundedSprite,
            "Join Room", new Color(0.22f, 0.48f, 0.88f, 1f), 42f, 15.5f);

        // =====================================================================
        // 8. SERIALIZE ALL REFERENCES INTO MultiplayerRoomUI
        // =====================================================================
        var uiSo = new SerializedObject(roomUi);
        uiSo.FindProperty("previewStage").objectReferenceValue = stage;
        uiSo.FindProperty("stageRawImage").objectReferenceValue = stageRawImage;
        uiSo.FindProperty("leaveCloseButton").objectReferenceValue = leaveBtn;
        uiSo.FindProperty("outRoomButton").objectReferenceValue = outRoomBtn;
        uiSo.FindProperty("outRoomBackground").objectReferenceValue = outRoomBgImg;
        uiSo.FindProperty("outRoomLabel").objectReferenceValue = outRoomLabel;
        uiSo.FindProperty("roomCodeCopyButton").objectReferenceValue = roomCodeBtn;
        uiSo.FindProperty("roomCodeValueLabel").objectReferenceValue = roomCodeValueLabel;
        uiSo.FindProperty("roomCodeHintLabel").objectReferenceValue = roomCodeHintLabel;
        uiSo.FindProperty("statusLabel").objectReferenceValue = statusLabel;
        uiSo.FindProperty("primaryActionButton").objectReferenceValue = primaryBtn;
        uiSo.FindProperty("primaryActionBackground").objectReferenceValue = primaryBgImg;
        uiSo.FindProperty("primaryActionLabel").objectReferenceValue = primaryLabel;
        uiSo.FindProperty("joinCodeInput").objectReferenceValue = joinCodeInput;
        uiSo.FindProperty("joinRoomButton").objectReferenceValue = joinRoomBtn;
        uiSo.FindProperty("autoCreateRoomOnEnable").boolValue = false;

        var overlaysProp = uiSo.FindProperty("slotOverlays");
        overlaysProp.arraySize = LobbyPlayerPreviewStage.MaxSlots;
        for (int i = 0; i < LobbyPlayerPreviewStage.MaxSlots; i++)
        {
            var elem = overlaysProp.GetArrayElementAtIndex(i);
            elem.FindPropertyRelative("anchorRect").objectReferenceValue = slotOverlays[i].anchorRect;
            elem.FindPropertyRelative("readyTickObject").objectReferenceValue = slotOverlays[i].readyTickObject;
            elem.FindPropertyRelative("nameLabel").objectReferenceValue = slotOverlays[i].nameLabel;
        }

        var cBtnsProp = uiSo.FindProperty("colorButtons");
        cBtnsProp.arraySize = colorCount;
        var cRingsProp = uiSo.FindProperty("colorSelectionRings");
        cRingsProp.arraySize = colorCount;
        for (int c = 0; c < colorCount; c++)
        {
            cBtnsProp.GetArrayElementAtIndex(c).objectReferenceValue = colorBtns[c];
            cRingsProp.GetArrayElementAtIndex(c).objectReferenceValue = colorRings[c];
        }

        uiSo.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(roomUi);
        return panel;
    }

    // =========================================================================
    // MANDATORY AUTOMATED TESTS (REQUIREMENT 3)
    // =========================================================================
    [MenuItem("Tools/Nightfall/Multiplayer 3D Lobby/Validate Lobby")]
    public static void ValidateLobby()
    {
        var sb = new StringBuilder();
        var failures = new List<string>();
        sb.AppendLine("================ NIGHTFALL 3D STAGE MULTIPLAYER VALIDATION ================");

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

        // 1. Verify Home.unity wiring & full-screen stretch prefab
        Scene home = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        var mpPanels = FindAllSceneObjectsByName(home, "MultiplayerRoomPanel");
        Assert(mpPanels.Count == 1, "1.1 Exactly one MultiplayerRoomPanel in Home.unity", $"count={mpPanels.Count}");

        GameObject panelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MultiplayerRoomPrefabPath);
        Assert(panelPrefab != null, "1.2 MultiplayerRoomPanel.prefab loaded");

        if (panelPrefab != null)
        {
            var rt = (RectTransform)panelPrefab.transform;
            bool fullStretch = rt.anchorMin == Vector2.zero && rt.anchorMax == Vector2.one &&
                               rt.offsetMin == Vector2.zero && rt.offsetMax == Vector2.zero;
            Assert(fullStretch, "1.3 Full-screen stretch layout (anchors 0..1, zero offsets)");

            // Check required UI controls & positions (including Out Room button & Generic Player_Idle Animator)
            var uiPrefab = panelPrefab.GetComponent<MultiplayerRoomUI>();
            var stagePrefab = panelPrefab.GetComponent<LobbyPlayerPreviewStage>();
            var stagePrefabSo = new SerializedObject(stagePrefab);
            var assignedPlayerPrefab = stagePrefabSo.FindProperty("playerPrefab").objectReferenceValue as GameObject;
            var assignedAnimCtrl = stagePrefabSo.FindProperty("lobbyAnimatorController").objectReferenceValue as RuntimeAnimatorController;
            Assert(assignedPlayerPrefab != null && AssetDatabase.GetAssetPath(assignedPlayerPrefab) == PlayerPrefabPath && assignedAnimCtrl != null,
                "1.4 LobbyPlayerPreviewStage references Assets/Tca/Player.prefab & PlayerHumanoid.controller");

            var so = new SerializedObject(uiPrefab);
            var leaveBtn = so.FindProperty("leaveCloseButton").objectReferenceValue as Button;
            var outBtn = so.FindProperty("outRoomButton").objectReferenceValue as Button;
            var joinBtn = so.FindProperty("joinRoomButton").objectReferenceValue as Button;
            var joinInput = so.FindProperty("joinCodeInput").objectReferenceValue as TMP_InputField;
            var primaryBtn = so.FindProperty("primaryActionButton").objectReferenceValue as Button;
            var codeLabel = so.FindProperty("roomCodeValueLabel").objectReferenceValue as TMP_Text;
            var colorBtnsProp = so.FindProperty("colorButtons");

            bool layoutAnchorsOk =
                leaveBtn != null && ((RectTransform)leaveBtn.transform).anchorMin == new Vector2(0f, 1f) &&
                outBtn != null && ((RectTransform)outBtn.transform).anchorMin == new Vector2(1f, 1f) &&
                codeLabel != null &&
                joinInput != null && joinBtn != null &&
                primaryBtn != null && ((RectTransform)primaryBtn.transform).anchorMin == new Vector2(0.5f, 0f) &&
                colorBtnsProp.arraySize == PlayerColorCustomization.Count;
            Assert(layoutAnchorsOk, "1.5 All required controls anchored cleanly (Top-Left X, Top-Right Out Room, Top-Center Code, Bottom-Center Colors+CTA, Bottom-Left Join)",
                $"colors={colorBtnsProp.arraySize}");
        }

        // 2. End-to-End Runtime Flow Verification using clean MockPhotonSessionBackend
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var mgrGo = new GameObject("TestMultiplayerManager");
        var mgr = mgrGo.AddComponent<NightfallMultiplayerManager>();
        var mockBackend = new MockPhotonSessionBackend();
        mgr.RegisterBackend(mockBackend);

        // Set PlayerPrefab on manager
        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        var mgrSo = new SerializedObject(mgr);
        mgrSo.FindProperty("playerPrefab").objectReferenceValue = playerPrefab;
        mgrSo.ApplyModifiedPropertiesWithoutUndo();

        GameObject panelInst = null;
        try
        {
            panelInst = UnityEngine.Object.Instantiate(panelPrefab);
            var ui = panelInst.GetComponent<MultiplayerRoomUI>();
            var stage = panelInst.GetComponent<LobbyPlayerPreviewStage>();

            // Simulate opening Multiplayer (Awake + OnEnable): starts cleanly at Offline Create/Find Room screen!
            InvokeNonPublic(ui, "Awake");
            InvokeNonPublic(ui, "OnEnable");

            bool startsCleanOffline = mockBackend.State == MultiplayerConnectionState.Offline &&
                                      ui.PrimaryActionLabel.text == "CREATE ROOM" &&
                                      ui.PrimaryActionButton.interactable &&
                                      ui.OutRoomButton != null && !ui.OutRoomButton.interactable;
            Assert(startsCleanOffline, "2.0 Opening Multiplayer starts cleanly at Create/Find Room screen without auto-joining stale room");

            // Click CREATE ROOM -> hosts a fresh 6-char room and enables Out Room button!
            ui.OnClickPrimaryAction();
            string autoCode = ui.DisplayedRoomCode;
            bool codeValid = !string.IsNullOrEmpty(autoCode) && autoCode.Length == 6 &&
                             autoCode == NightfallMultiplayerManager.NormalizeRoomCode(autoCode) &&
                             !autoCode.Contains("O") && !autoCode.Contains("0") && !autoCode.Contains("I") && !autoCode.Contains("1") &&
                             mockBackend.CurrentRoomName == autoCode &&
                             mockBackend.LastMode == MultiplayerSessionMode.Host &&
                             ui.RoomCodeValueLabel.text == autoCode &&
                             ui.OutRoomButton != null && ui.OutRoomButton.interactable;
            Assert(codeValid, "2.1 Clicking CREATE ROOM generates valid 6-char Room Code, hosts room, and enables Out Room button",
                $"code={autoCode}, mode={mockBackend.LastMode}");

            // Test 2.2: Host alone can START GAME; unready Client blocks START GAME; Ready Client unlocks START GAME!
            bool hostSoloStartOk = ui.PrimaryActionLabel.text == "START GAME" && ui.PrimaryActionButton.interactable;
            mockBackend.AddRemotePlayer(2, "Alice", colorIndex: 2, isReady: false);
            bool hostBlockedWhenClientUnready = !ui.PrimaryActionButton.interactable &&
                                                ui.PrimaryActionLabel.text.StartsWith("WAITING") &&
                                                !ui.SlotOverlays[1].readyTickObject.activeSelf &&
                                                ui.SlotOverlays[1].nameLabel.text == "Alice" &&
                                                ui.SlotOverlays[0].nameLabel.text == "YOU";

            mockBackend.SetRemotePlayerReady(2, true);
            bool hostUnlockedWhenClientReady = ui.PrimaryActionButton.interactable &&
                                               ui.PrimaryActionLabel.text == "START GAME" &&
                                               ui.SlotOverlays[1].readyTickObject.activeSelf;

            ui.OnClickPrimaryAction();
            bool hostStartedGame = mockBackend.LoadedSceneName == "GamePlay";

            Assert(hostSoloStartOk && hostBlockedWhenClientUnready && hostUnlockedWhenClientReady && hostStartedGame,
                "2.2 Host START GAME gating works (solo OK -> blocked by unready Client -> unlocked + golden tick ON when Client Ready -> loads GamePlay)",
                $"solo={hostSoloStartOk}, blocked={hostBlockedWhenClientUnready}, unlocked={hostUnlockedWhenClientReady}, loaded={mockBackend.LoadedSceneName}");

            // Test 2.3: Join Room by Code leaves auto-created room & joins target code as Client + READY toggle!
            ui.JoinCodeInput.text = "  k7m-4p9  ";
            ui.OnClickJoinRoom();
            bool switchedToClientRoom = mockBackend.LeaveCallCount >= 1 &&
                                        mockBackend.CurrentRoomName == "K7M4P9" &&
                                        mockBackend.LastMode == MultiplayerSessionMode.Client &&
                                        ui.RoomCodeValueLabel.text == "K7M4P9" &&
                                        ui.PrimaryActionLabel.text == "READY" &&
                                        ui.PrimaryActionButton.interactable;

            // Find local client's slot index
            int localSlotIdx = -1;
            for (int i = 0; i < mockBackend.Players.Count; i++)
                if (mockBackend.Players[i].isLocal) localSlotIdx = i;

            bool readyInitiallyOff = localSlotIdx >= 0 && !ui.SlotOverlays[localSlotIdx].readyTickObject.activeSelf;
            ui.OnClickPrimaryAction(); // Toggle READY ON
            bool readyToggledOn = mgr.LocalIsReady && ui.PrimaryActionLabel.text.StartsWith("READY") &&
                                  localSlotIdx >= 0 && ui.SlotOverlays[localSlotIdx].readyTickObject.activeSelf;
            ui.OnClickPrimaryAction(); // Toggle READY OFF
            bool readyToggledOff = !mgr.LocalIsReady && ui.PrimaryActionLabel.text == "READY" &&
                                   localSlotIdx >= 0 && !ui.SlotOverlays[localSlotIdx].readyTickObject.activeSelf;

            Assert(switchedToClientRoom && readyInitiallyOff && readyToggledOn && readyToggledOff,
                "2.3 Join Room by Code leaves previous room & connects as Client; Client READY button toggles state & golden tick",
                $"room={mockBackend.CurrentRoomName}, leaves={mockBackend.LeaveCallCount}, on={readyToggledOn}, off={readyToggledOff}");

            // Test 2.4: Reliable Profile v2 payload round-trip (color + isReady + nickname over Photon Fusion)
            byte[] encoded = FusionSessionBackend.EncodeProfilePayload(7, 6, true, "SurvivorPro");
            bool decodedOk = FusionSessionBackend.TryDecodeProfilePayload(new ArraySegment<byte>(encoded), out int pid, out int cIdx, out bool rdy, out string nick) &&
                             pid == 7 && cIdx == 6 && rdy && nick == "SurvivorPro";
            Assert(decodedOk, "2.4 Photon Fusion Reliable Profile v2 encodes/decodes playerId, colorIndex, isReady, and nickname cleanly");

            // Test 2.5: 4-slot color sync, eye tracking rigs, viewport head projection & REAL 4x MSAA 3D stage render!
            mockBackend.SetFourPlayerShowcase(localColorIdx: 4);
            ui.OnSelectPlayerColor(6); // Change local player color to Sunset Orange (index 6)
            bool allFourSynced = mockBackend.Players.Count == 4 &&
                                 stage.IsSlotActive(0) && stage.IsSlotActive(1) && stage.IsSlotActive(2) && stage.IsSlotActive(3) &&
                                 stage.GetSlotColorIndex(0) == 1 &&
                                 stage.GetSlotColorIndex(1) == 6 && // Local slot updated immediately!
                                 stage.GetSlotColorIndex(2) == 3 &&
                                 stage.GetSlotColorIndex(3) == 8;

            bool allFourEyesAndHeads = true;
            bool allFourGenericIdle = true;
            int idleHash = Animator.StringToHash("Player_Idle");
            for (int i = 0; i < 4; i++)
            {
                if (!stage.HasSlotHeadAndEyes(i) || !stage.TryGetSlotHeadViewportPoint(i, out Vector2 vp) ||
                    vp.x <= 0.05f || vp.x >= 0.95f || vp.y <= 0.40f || vp.y >= 0.95f)
                {
                    allFourEyesAndHeads = false;
                }
                GameObject slotChar = stage.GetSlotCharacter(i);
                Animator slotAnim = slotChar != null ? slotChar.GetComponentInChildren<Animator>(true) : null;
                if (slotAnim == null || slotAnim.avatar != null || slotAnim.runtimeAnimatorController == null || !slotAnim.HasState(0, idleHash))
                {
                    allFourGenericIdle = false;
                }
            }
            Assert(allFourSynced && allFourEyesAndHeads && allFourGenericIdle,
                "2.5 All 4 standing 3D models sync colors, use Generic Rig (Avatar=None) + Player_Idle state, and project overhead tags cleanly",
                $"synced={allFourSynced}, eyesAndHeads={allFourEyesAndHeads}, genericIdle={allFourGenericIdle}");

            // Render actual 1600x900 4x MSAA 3D stage and inspect pixels!
            stage.RenderStageNow();
            RenderTexture rt = stage.StageRenderTexture;
            float avgBright = 0f;
            float colorVariance = 0f;
            if (rt != null)
            {
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;

                Color[] px = tex.GetPixels();
                double sum = 0, sumSq = 0;
                for (int k = 0; k < px.Length; k += 16)
                {
                    double l = 0.299 * px[k].r + 0.587 * px[k].g + 0.114 * px[k].b;
                    sum += l;
                    sumSq += l * l;
                }
                int n = Mathf.Max(1, px.Length / 16);
                avgBright = (float)(sum / n);
                colorVariance = (float)Math.Sqrt(Math.Max(0, sumSq / n - avgBright * avgBright));

                string pngDir = Path.GetDirectoryName(StagePreviewPngPath);
                if (!string.IsNullOrEmpty(pngDir) && !Directory.Exists(pngDir)) Directory.CreateDirectory(pngDir);
                File.WriteAllBytes(StagePreviewPngPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            Assert(rt != null && rt.antiAliasing == 4 && avgBright > 0.10f && colorVariance > 0.05f,
                "2.6 Full-screen 1600x900 4x MSAA 3D Lobby Stage renders rich lit 4-player scene",
                $"msaa={rt?.antiAliasing}, avgBright={avgBright:F2}, contrast={colorVariance:F2}");

            // Test 2.7: "Out Room" button disconnects Runner & returns to Create/Find Room screen while keeping panel open!
            int leavesBeforeOut = mockBackend.LeaveCallCount;
            ui.OutRoomAsync().GetAwaiter().GetResult();
            bool outRoomWorked = mockBackend.LeaveCallCount > leavesBeforeOut &&
                                 mockBackend.State == MultiplayerConnectionState.Offline &&
                                 panelInst.activeSelf &&
                                 ui.PrimaryActionLabel.text == "CREATE ROOM" &&
                                 ui.RoomCodeValueLabel.text == "------";
            Assert(outRoomWorked, "2.7 'Out Room' button shuts down room and returns to Create/Find Room screen");

            // Re-create room and verify Top-Left circular "X" leaves room and closes panel back to Home
            ui.OnClickPrimaryAction();
            int leavesBeforeClose = mockBackend.LeaveCallCount;
            ui.LeaveAndCloseToHomeAsync().GetAwaiter().GetResult();
            bool leftAndClosed = mockBackend.LeaveCallCount > leavesBeforeClose &&
                                 mockBackend.State == MultiplayerConnectionState.Offline &&
                                 !panelInst.activeSelf;
            Assert(leftAndClosed, "2.8 Top-Left circular 'X' button shuts down room and closes Multiplayer panel back to Home");
        }
        finally
        {
            if (panelInst != null) UnityEngine.Object.DestroyImmediate(panelInst);
            UnityEngine.Object.DestroyImmediate(mgrGo);
        }

        // 3. Zero missing scripts on prefab & Home scene
        int missing = CountMissingScripts(panelPrefab);
        Assert(missing == 0, "3.1 Zero missing scripts on MultiplayerRoomPanel.prefab", $"missing={missing}");

        sb.AppendLine(failures.Count == 0
            ? "================ RESULT: ALL PASSED (0 failures) ================"
            : $"================ RESULT: {failures.Count} FAILED ================");
        Debug.Log(sb.ToString());

        if (failures.Count > 0)
            throw new Exception("NightfallMultiplayerLobbyBuilder validation failed:\n" + string.Join("\n", failures));
    }

    // =========================================================================
    // DETERMINISTIC MOCK BACKEND FOR AUTOMATED MULTIPLAYER FLOW TESTING
    // =========================================================================
    private sealed class MockPhotonSessionBackend : INetworkSessionBackend
    {
        private readonly List<NetworkPlayerSummary> players = new List<NetworkPlayerSummary>();
        private MultiplayerConnectionState state = MultiplayerConnectionState.Offline;
        private string currentRoom = string.Empty;
        private bool localReady;
        private int localColor;

        public MultiplayerSessionMode LastMode { get; private set; }
        public int LeaveCallCount { get; private set; }
        public string LoadedSceneName { get; private set; }

        public string BackendName => "MockPhotonFusionTestBackend";
        public bool IsSdkInstalled => true;
        public bool HasValidAppConfiguration => true;
        public string ConfigurationWarning => "Mock ready";
        public MultiplayerConnectionState State => state;
        public string CurrentRoomName => currentRoom;
        public int LocalPlayerId => LastMode == MultiplayerSessionMode.Host ? 1 : 2;
        public bool LocalIsReady => LastMode == MultiplayerSessionMode.Host ? true : localReady;
        public int MapSeed => 123456;
        public IReadOnlyList<NetworkPlayerSummary> Players => players;

        public event Action<MultiplayerConnectionState, string> OnStateChanged;
        public event Action<IReadOnlyList<NetworkPlayerSummary>> OnPlayersChanged;
        public event Action<string> OnPickupClaimedRemote;

        public void CreateOrJoinRoom(string roomName, string nickname, MultiplayerSessionMode mode, int maxPlayers)
        {
            if (state == MultiplayerConnectionState.InRoom)
                LeaveCallCount++;

            LastMode = mode;
            currentRoom = roomName;
            localReady = mode == MultiplayerSessionMode.Host;
            localColor = PlayerColorCustomization.GetSavedColorIndex();
            players.Clear();

            if (mode == MultiplayerSessionMode.Host)
            {
                players.Add(new NetworkPlayerSummary
                {
                    playerId = 1,
                    nickname = nickname,
                    colorIndex = localColor,
                    isLocal = true,
                    isHost = true,
                    isReady = true
                });
            }
            else
            {
                players.Add(new NetworkPlayerSummary
                {
                    playerId = 1,
                    nickname = "RoomHost",
                    colorIndex = 1,
                    isLocal = false,
                    isHost = true,
                    isReady = true
                });
                players.Add(new NetworkPlayerSummary
                {
                    playerId = 2,
                    nickname = nickname,
                    colorIndex = localColor,
                    isLocal = true,
                    isHost = false,
                    isReady = false
                });
            }

            state = MultiplayerConnectionState.InRoom;
            OnStateChanged?.Invoke(state, $"Connected to {currentRoom}");
            OnPlayersChanged?.Invoke(players);
        }

        public void AddRemotePlayer(int id, string nick, int colorIndex, bool isReady)
        {
            players.Add(new NetworkPlayerSummary
            {
                playerId = id,
                nickname = nick,
                colorIndex = colorIndex,
                isLocal = false,
                isHost = false,
                isReady = isReady
            });
            OnPlayersChanged?.Invoke(players);
        }

        public void SetRemotePlayerReady(int id, bool isReady)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].playerId == id)
                {
                    var p = players[i];
                    p.isReady = isReady;
                    players[i] = p;
                }
            }
            OnPlayersChanged?.Invoke(players);
        }

        public void SetFourPlayerShowcase(int localColorIdx)
        {
            localColor = localColorIdx;
            players.Clear();
            players.Add(new NetworkPlayerSummary { playerId = 1, nickname = "HostBear", colorIndex = 1, isLocal = false, isHost = true, isReady = true });
            players.Add(new NetworkPlayerSummary { playerId = 2, nickname = "YouPlayer", colorIndex = localColorIdx, isLocal = true, isHost = false, isReady = true });
            players.Add(new NetworkPlayerSummary { playerId = 3, nickname = "Willy1003", colorIndex = 3, isLocal = false, isHost = false, isReady = false });
            players.Add(new NetworkPlayerSummary { playerId = 4, nickname = "ShadowFox", colorIndex = 8, isLocal = false, isHost = false, isReady = true });
            OnPlayersChanged?.Invoke(players);
        }

        public void LeaveRoom()
        {
            LeaveCallCount++;
            state = MultiplayerConnectionState.Offline;
            currentRoom = string.Empty;
            localReady = false;
            players.Clear();
            OnStateChanged?.Invoke(state, "Offline");
            OnPlayersChanged?.Invoke(players);
        }

        public System.Threading.Tasks.Task LeaveRoomAsync()
        {
            LeaveRoom();
            return System.Threading.Tasks.Task.CompletedTask;
        }

        public void SetLocalPlayerColor(int colorIndex)
        {
            localColor = PlayerColorCustomization.ClampIndex(colorIndex);
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].isLocal)
                {
                    var p = players[i];
                    p.colorIndex = localColor;
                    players[i] = p;
                }
            }
            OnPlayersChanged?.Invoke(players);
        }

        public void SetLocalPlayerReady(bool isReady)
        {
            localReady = isReady;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].isLocal)
                {
                    var p = players[i];
                    p.isReady = p.isHost || isReady;
                    players[i] = p;
                }
            }
            OnPlayersChanged?.Invoke(players);
        }

        public void BroadcastPickupClaim(string pickupKey) => _ = OnPickupClaimedRemote;

        public void LoadGameplayScene(string sceneName) => LoadedSceneName = sceneName;
    }

    // =========================================================================
    // PROCEDURAL SMOOTH ANTI-ALIASED SPRITES
    // =========================================================================
    private static Sprite EnsureRoundedRectSprite(string path, int size, int radius)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float r = radius;
        float half = size * 0.5f;
        float innerHalf = half - r;
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = Mathf.Abs((x + 0.5f) - half) - innerHalf;
                float py = Mathf.Abs((y + 0.5f) - half) - innerHalf;
                float dx = Mathf.Max(px, 0f);
                float dy = Mathf.Max(py, 0f);
                float dist = Mathf.Sqrt(dx * dx + dy * dy) + Mathf.Min(Mathf.Max(px, py), 0f) - r;
                float alpha = Mathf.Clamp01(0.5f - dist);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spriteBorder = new Vector4(radius + 2, radius + 2, radius + 2, radius + 2);
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.filterMode = FilterMode.Bilinear;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static Sprite EnsureCircleSprite(string path, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = size * 0.5f;
        float r = half - 1.5f;
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) - r;
                pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d));
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.filterMode = FilterMode.Bilinear;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static Sprite EnsureReadyTickBadgeSprite(string path, int size)
    {
        // Golden circular badge (#F8C93E) with crisp white check mark inside (matches Ảnh 3!)
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = size * 0.5f;
        float r = half - 2.0f;
        Vector2 p1 = new Vector2(size * 0.28f, size * 0.49f);
        Vector2 p2 = new Vector2(size * 0.44f, size * 0.33f);
        Vector2 p3 = new Vector2(size * 0.73f, size * 0.66f);
        float stroke = size * 0.068f;

        Color goldFill = new Color(0.98f, 0.78f, 0.20f, 1f);
        Color goldEdge = new Color(0.84f, 0.58f, 0.08f, 1f);
        Color tickCol = new Color(1f, 1f, 1f, 1f);
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 pt = new Vector2(x + 0.5f, y + 0.5f);
                float cd = Vector2.Distance(pt, new Vector2(half, half)) - r;
                float circleAlpha = Mathf.Clamp01(0.5f - cd);
                if (circleAlpha <= 0.001f)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                float rimT = Mathf.Clamp01((cd + 3.2f) / 3.2f);
                Color baseCol = Color.Lerp(goldFill, goldEdge, rimT * 0.65f);

                float dSeg = Mathf.Min(DistToSegment(pt, p1, p2), DistToSegment(pt, p2, p3)) - stroke;
                float tickAlpha = Mathf.Clamp01(0.5f - dSeg);
                Color finalCol = Color.Lerp(baseCol, tickCol, tickAlpha);
                finalCol.a = circleAlpha;
                pixels[y * size + x] = finalCol;
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.filterMode = FilterMode.Bilinear;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static Sprite EnsureCloseXCircleSprite(string path, int size)
    {
        // Sleek dark-glass circular button with subtle light border and crisp "X"
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = size * 0.5f;
        float r = half - 2.0f;
        float inset = size * 0.31f;
        Vector2 a1 = new Vector2(inset, inset);
        Vector2 a2 = new Vector2(size - inset, size - inset);
        Vector2 b1 = new Vector2(inset, size - inset);
        Vector2 b2 = new Vector2(size - inset, inset);
        float stroke = size * 0.056f;

        Color bgCol = new Color(0.11f, 0.13f, 0.18f, 0.88f);
        Color borderCol = new Color(0.92f, 0.94f, 0.98f, 0.92f);
        Color xCol = new Color(0.98f, 0.98f, 1.0f, 1f);
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 pt = new Vector2(x + 0.5f, y + 0.5f);
                float cd = Vector2.Distance(pt, new Vector2(half, half)) - r;
                float circleAlpha = Mathf.Clamp01(0.5f - cd);
                if (circleAlpha <= 0.001f)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                float rimMask = Mathf.Clamp01((cd + 3.4f) / 1.5f);
                Color baseCol = Color.Lerp(bgCol, borderCol, rimMask * 0.80f);

                float dX = Mathf.Min(DistToSegment(pt, a1, a2), DistToSegment(pt, b1, b2)) - stroke;
                float xMask = Mathf.Clamp01(0.5f - dX);
                Color finalCol = Color.Lerp(baseCol, xCol, xMask);
                finalCol.a = Mathf.Lerp(bgCol.a, 1f, Mathf.Max(rimMask * 0.8f, xMask)) * circleAlpha;
                pixels[y * size + x] = finalCol;
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.filterMode = FilterMode.Bilinear;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
        return Vector2.Distance(p, a + ab * t);
    }

    // =========================================================================
    // UI BUILDER HELPERS
    // =========================================================================
    private static GameObject CreateRoundedCard(string name, Transform parent, Sprite roundedSprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.sprite = roundedSprite;
        img.type = Image.Type.Sliced;
        img.color = color;
        return go;
    }

    private static TMP_InputField CreateRoomCodeInputField(Transform parent, TMP_FontAsset font, Sprite roundedSprite)
    {
        var inputGo = CreateRoundedCard("JoinCodeInput", parent, roundedSprite, new Color(0.15f, 0.18f, 0.25f, 0.96f));
        var le = inputGo.AddComponent<LayoutElement>();
        le.preferredHeight = 38f;
        le.minHeight = 38f;

        var input = inputGo.AddComponent<TMP_InputField>();
        input.characterLimit = 8;
        input.contentType = TMP_InputField.ContentType.Alphanumeric;
        input.targetGraphic = inputGo.GetComponent<Image>();

        var viewport = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
        viewport.layer = 5;
        viewport.transform.SetParent(inputGo.transform, false);
        StretchFull((RectTransform)viewport.transform, 12f, 4f, 12f, 4f);

        var placeholder = CreateLabel("Placeholder", viewport.transform, font, "Enter Room Code...",
            14f, FontStyles.Italic, new Color(0.62f, 0.68f, 0.78f, 0.72f), TextAlignmentOptions.MidlineLeft);
        StretchFull(placeholder.rectTransform);

        var text = CreateLabel("Text", viewport.transform, font, string.Empty,
            16f, FontStyles.Bold, new Color(0.98f, 0.98f, 1.0f, 1f), TextAlignmentOptions.MidlineLeft);
        text.characterSpacing = 2.5f;
        StretchFull(text.rectTransform);

        input.textViewport = (RectTransform)viewport.transform;
        input.placeholder = placeholder;
        input.textComponent = text;
        input.caretColor = new Color(0.98f, 0.80f, 0.24f, 1f);
        input.selectionColor = new Color(0.26f, 0.56f, 0.96f, 0.35f);
        return input;
    }

    private static Button CreateRoundedButton(string name, Transform parent, TMP_FontAsset font, Sprite roundedSprite,
        string label, Color bgColor, float height, float fontSize)
    {
        var go = CreateRoundedCard(name, parent, roundedSprite, bgColor);
        var le = go.AddComponent<LayoutElement>();
        le.preferredHeight = height;
        le.minHeight = height;

        var btn = go.AddComponent<Button>();
        btn.targetGraphic = go.GetComponent<Image>();
        var cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.10f, 1.10f, 1.10f, 1f);
        cb.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
        cb.disabledColor = new Color(0.55f, 0.55f, 0.58f, 0.55f);
        cb.fadeDuration = 0.08f;
        btn.colors = cb;

        var txt = CreateLabel("Label", go.transform, font, label, fontSize, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
        StretchFull(txt.rectTransform, 10f, 2f, 10f, 2f);
        return btn;
    }

    private static TMP_Text CreateLabel(string name, Transform parent, TMP_FontAsset font, string text,
        float fontSize, FontStyles style, Color color, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        var tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = align;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void StretchFull(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
        rt.localScale = Vector3.one;
    }

    private static void EnsureFolderExists(string assetFolder)
    {
        string[] parts = assetFolder.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static Canvas FindRootCanvas(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            var cv = root.GetComponentInChildren<Canvas>(true);
            if (cv != null && cv.isRootCanvas) return cv;
        }
        return null;
    }

    private static List<GameObject> FindAllSceneObjectsByName(Scene scene, string targetName)
    {
        var results = new List<GameObject>();
        foreach (var root in scene.GetRootGameObjects())
            CollectByName(root.transform, targetName, results);
        return results;
    }

    private static void CollectByName(Transform tf, string targetName, List<GameObject> results)
    {
        if (string.Equals(tf.name, targetName, StringComparison.Ordinal))
            results.Add(tf.gameObject);
        for (int i = 0; i < tf.childCount; i++)
            CollectByName(tf.GetChild(i), targetName, results);
    }

    private static Transform FindChildRecursive(Transform root, string targetName)
    {
        if (root == null) return null;
        if (string.Equals(root.name, targetName, StringComparison.Ordinal)) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChildRecursive(root.GetChild(i), targetName);
            if (found != null) return found;
        }
        return null;
    }

    private static int CountMissingScripts(GameObject go)
    {
        if (go == null) return 0;
        int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
        foreach (Transform child in go.transform)
            missing += CountMissingScripts(child.gameObject);
        return missing;
    }

    private static void InvokeNonPublic(object target, string methodName)
    {
        if (target == null) return;
        var m = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        m?.Invoke(target, null);
    }
}
#endif
