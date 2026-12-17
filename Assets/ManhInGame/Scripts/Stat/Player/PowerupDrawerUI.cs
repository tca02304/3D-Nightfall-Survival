using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Nightfall.Stats
{
    // Compact HUD Icon Button ([P]) + smooth slide-out Powerup Drawer.
    // Integrates directly with UIManager for single cursor ownership and strict mutual exclusion with Inventory.
    [DisallowMultipleComponent]
    public sealed class PowerupDrawerUI : MonoBehaviour
    {
        [Header("References (Auto-built once if unassigned)")]
        [SerializeField] private PowerupGridHUD gridHud;
        [SerializeField] private RectTransform drawerPanel;
        [SerializeField] private CanvasGroup drawerCanvasGroup;
        [SerializeField] private Button toggleButton;
        [SerializeField] private Sprite buttonIconSprite;
        [SerializeField] private Image buttonIconImage;
        [SerializeField] private TMP_Text hotkeyLabel;
        [SerializeField] private TMP_Text countBadgeLabel;

        [Header("Slide-out Behavior (Inspector Configurable)")]
        [SerializeField] private bool startOpen = false;
        [SerializeField, Min(0.05f)] private float slideDuration = 0.24f;
        [SerializeField] private Vector2 panelSize = new Vector2(560f, 410f);
        [SerializeField] private Vector2 buttonSize = new Vector2(70f, 82f);
        [SerializeField] private Vector2 topRightMargin = new Vector2(20f, 20f);
        [SerializeField] private float slideGap = 8f;
        [SerializeField] private bool allowHotkeyToggle = true;
#if ENABLE_INPUT_SYSTEM
        [SerializeField] private Key toggleHotkey = Key.P;
#else
        [SerializeField] private KeyCode toggleHotkeyLegacy = KeyCode.P;
#endif

        [Header("Visual Styling (High Contrast - Inspector Configurable)")]
        [SerializeField] private Color panelBackgroundColor = new Color(0.05f, 0.06f, 0.09f, 0.96f);
        [SerializeField] private Color panelBorderColor = new Color(0.48f, 0.72f, 1.0f, 0.85f);
        [SerializeField] private Color buttonColor = new Color(0.09f, 0.11f, 0.16f, 0.95f);
        [SerializeField] private Color buttonHoverColor = new Color(0.18f, 0.24f, 0.36f, 0.98f);
        [SerializeField] private Color buttonPressedColor = new Color(0.06f, 0.08f, 0.12f, 1.0f);
        [SerializeField] private Color buttonActiveColor = new Color(0.16f, 0.32f, 0.56f, 0.98f);
        [SerializeField] private Color activeBorderColor = new Color(0.38f, 0.84f, 1.0f, 1.0f);
        [SerializeField] private Color idleBorderColor = new Color(0.45f, 0.52f, 0.66f, 0.85f);

        private bool initialized;
        private bool isOpen;
        private float slideProgress;
        private Vector2 closedAnchoredPos;
        private Vector2 openAnchoredPos;
        private Image buttonBgImage;
        private Image buttonBorderImage;
        private CursorLockMode fallbackPrevLock = CursorLockMode.Locked;
        private bool fallbackPrevVisible = false;
        private bool fallbackCursorApplied;

        public bool IsOpen => isOpen;
        public Vector2 PanelSize => panelSize;
        public RectTransform DrawerPanel => drawerPanel;

        private void Awake()
        {
            EnsureDrawerSetup();
        }

        private void OnEnable()
        {
            EnsureDrawerSetup();
            if (gridHud != null)
            {
                gridHud.OnGridRendered -= UpdateButtonVisuals;
                gridHud.OnGridRendered += UpdateButtonVisuals;
            }
            UpdateButtonVisuals();
        }

        private void OnDisable()
        {
            if (gridHud != null) gridHud.OnGridRendered -= UpdateButtonVisuals;
            if (isOpen)
            {
                isOpen = false;
                RestoreCursorIfFallback();
                UIManager.Instance?.RefreshGameplayCursor();
            }
        }

        private void Update()
        {
            if (!initialized) return;

            if (allowHotkeyToggle && WasHotkeyPressed())
            {
                ToggleDrawer();
            }

            float target = isOpen ? 1f : 0f;
            if (!Mathf.Approximately(slideProgress, target))
            {
                float step = Time.unscaledDeltaTime / Mathf.Max(0.05f, slideDuration);
                slideProgress = Mathf.MoveTowards(slideProgress, target, step);
                ApplySlideVisuals(slideProgress);
            }
        }

        private bool WasHotkeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current[toggleHotkey].wasPressedThisFrame;
#else
            return Input.GetKeyDown(toggleHotkeyLegacy);
#endif
        }

        private bool CanOpenNow()
        {
            if (Time.timeScale <= 0f) return false;
            if (UIManager.Instance != null)
                return UIManager.Instance.CanOpenPowerupDrawer();
            // Standalone GamePlay.unity fallback: block if InventoryUI or FurnacePanelUI is active
            var invUi = FindFirstObjectByType<InventoryUI>();
            if (invUi != null && invUi.gameObject.activeInHierarchy) return false;
            var furnaceUi = FindFirstObjectByType<Nightfall.Crafting.FurnacePanelUI>();
            if (furnaceUi != null && furnaceUi.gameObject.activeInHierarchy) return false;
            return true;
        }

        public void ToggleDrawer() => SetOpen(!isOpen);

        public void SetOpen(bool open)
        {
            EnsureDrawerSetup();
            if (isOpen == open) return;

            // Strict mutual exclusion: never open Powerup Drawer if Inventory/Crafting/Furnace/Pause is open.
            if (open && !CanOpenNow()) return;

            isOpen = open;
            UpdateButtonVisuals();

            if (drawerCanvasGroup != null)
            {
                drawerCanvasGroup.interactable = isOpen;
                drawerCanvasGroup.blocksRaycasts = isOpen;
            }

            if (UIManager.Instance != null && UIManager.Instance.OwnsGameplayCursor)
            {
                fallbackCursorApplied = false;
                UIManager.Instance.RefreshGameplayCursor();
            }
            else
            {
                ApplyFallbackCursor(isOpen);
            }
        }

        public void ForceCloseWithoutCursorRefresh()
        {
            if (!isOpen) return;
            isOpen = false;
            slideProgress = 0f;
            ApplySlideVisuals(0f);
            UpdateButtonVisuals();
            RestoreCursorIfFallback();
        }

        private void ApplyFallbackCursor(bool unlock)
        {
            if (unlock)
            {
                if (!fallbackCursorApplied)
                {
                    fallbackPrevLock = Cursor.lockState;
                    fallbackPrevVisible = Cursor.visible;
                    fallbackCursorApplied = true;
                }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                RestoreCursorIfFallback();
            }
        }

        private void RestoreCursorIfFallback()
        {
            if (!fallbackCursorApplied) return;
            fallbackCursorApplied = false;
            Cursor.lockState = fallbackPrevLock;
            Cursor.visible = fallbackPrevVisible;
        }

        private Sprite ResolveIconSprite()
        {
            if (buttonIconSprite != null) return buttonIconSprite;
            var provider = Nightfall.Multiplayer.NetworkPlayerAuthorityBridge.ResolveLocalPlayerComponent<PlayerStatProvider>(this);
            if (provider != null && provider.Powerups != null && provider.Powerups.Catalog != null)
            {
                var def = provider.Powerups.Catalog.Find("adrenaline") ?? provider.Powerups.Catalog.Find("wings_of_glory");
                if (def != null && def.Icon != null)
                {
                    buttonIconSprite = def.Icon;
                    return buttonIconSprite;
                }
            }
            return null;
        }

        private void EnsureDrawerSetup()
        {
            if (initialized) return;

            if (gridHud == null) gridHud = GetComponent<PowerupGridHUD>();
            if (gridHud == null) return;

            Transform hudParent = transform.parent;
            if (hudParent == null) return;

            Transform existingRoot = hudParent.Find("PowerupDrawerRoot");
            RectTransform rootRt;
            if (existingRoot != null)
            {
                rootRt = existingRoot as RectTransform;
            }
            else
            {
                var rootGo = new GameObject("PowerupDrawerRoot", typeof(RectTransform));
                rootGo.layer = gameObject.layer;
                rootGo.transform.SetParent(hudParent, false);
                rootRt = (RectTransform)rootGo.transform;
                rootRt.anchorMin = new Vector2(1f, 1f);
                rootRt.anchorMax = new Vector2(1f, 1f);
                rootRt.pivot = new Vector2(1f, 1f);
                rootRt.anchoredPosition = new Vector2(-topRightMargin.x, -topRightMargin.y);
                rootRt.sizeDelta = new Vector2(panelSize.x, buttonSize.y + slideGap + panelSize.y);
            }

            // 1. Compact Icon Button with [P] keybind label underneath
            if (toggleButton == null)
            {
                Transform existingBtn = rootRt.Find("PowerupToggleButton");
                GameObject btnGo = existingBtn != null
                    ? existingBtn.gameObject
                    : new GameObject("PowerupToggleButton", typeof(RectTransform), typeof(Image), typeof(Button));
                btnGo.layer = gameObject.layer;
                if (btnGo.transform.parent != rootRt) btnGo.transform.SetParent(rootRt, false);

                var btnRt = (RectTransform)btnGo.transform;
                btnRt.anchorMin = new Vector2(1f, 1f);
                btnRt.anchorMax = new Vector2(1f, 1f);
                btnRt.pivot = new Vector2(1f, 1f);
                btnRt.anchoredPosition = Vector2.zero;
                btnRt.sizeDelta = buttonSize;

                buttonBgImage = btnGo.GetComponent<Image>();
                buttonBgImage.color = buttonColor;
                buttonBgImage.raycastTarget = true;

                toggleButton = btnGo.GetComponent<Button>();
                toggleButton.targetGraphic = buttonBgImage;
                var colors = toggleButton.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = buttonHoverColor;
                colors.pressedColor = buttonPressedColor;
                colors.selectedColor = Color.white;
                colors.fadeDuration = 0.08f;
                toggleButton.colors = colors;

                // Subtle open-state border frame (top bar highlight)
                var borderGo = GetOrCreateChild(btnGo.transform, "ActiveIndicator", typeof(RectTransform), typeof(Image));
                var borderRt = (RectTransform)borderGo.transform;
                borderRt.anchorMin = new Vector2(0f, 1f);
                borderRt.anchorMax = new Vector2(1f, 1f);
                borderRt.pivot = new Vector2(0.5f, 1f);
                borderRt.anchoredPosition = Vector2.zero;
                borderRt.sizeDelta = new Vector2(0f, 4f);
                buttonBorderImage = borderGo.GetComponent<Image>();
                buttonBorderImage.color = idleBorderColor;
                buttonBorderImage.raycastTarget = false;

                // Powerup Icon Image (upper area of button)
                var iconGo = GetOrCreateChild(btnGo.transform, "Icon", typeof(RectTransform), typeof(Image));
                var iconRt = (RectTransform)iconGo.transform;
                iconRt.anchorMin = new Vector2(0.5f, 1f);
                iconRt.anchorMax = new Vector2(0.5f, 1f);
                iconRt.pivot = new Vector2(0.5f, 1f);
                iconRt.anchoredPosition = new Vector2(0f, -7f);
                iconRt.sizeDelta = new Vector2(46f, 46f);
                buttonIconImage = iconGo.GetComponent<Image>();
                buttonIconImage.preserveAspect = true;
                buttonIconImage.raycastTarget = false;

                // Stack count badge (top-right corner of button)
                var badgeGo = GetOrCreateChild(btnGo.transform, "CountBadge", typeof(RectTransform), typeof(TextMeshProUGUI));
                var badgeRt = (RectTransform)badgeGo.transform;
                badgeRt.anchorMin = new Vector2(1f, 1f);
                badgeRt.anchorMax = new Vector2(1f, 1f);
                badgeRt.pivot = new Vector2(1f, 1f);
                badgeRt.anchoredPosition = new Vector2(-3f, -5f);
                badgeRt.sizeDelta = new Vector2(26f, 18f);
                countBadgeLabel = badgeGo.GetComponent<TextMeshProUGUI>();
                countBadgeLabel.fontSize = 13f;
                countBadgeLabel.fontStyle = FontStyles.Bold;
                countBadgeLabel.alignment = TextAlignmentOptions.TopRight;
                countBadgeLabel.color = new Color(1f, 0.88f, 0.35f, 1f);
                countBadgeLabel.raycastTarget = false;

                // [P] keybind label beneath the icon
                var keyGo = GetOrCreateChild(btnGo.transform, "HotkeyLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
                var keyRt = (RectTransform)keyGo.transform;
                keyRt.anchorMin = new Vector2(0f, 0f);
                keyRt.anchorMax = new Vector2(1f, 0f);
                keyRt.pivot = new Vector2(0.5f, 0f);
                keyRt.anchoredPosition = new Vector2(0f, 3f);
                keyRt.sizeDelta = new Vector2(0f, 20f);
                hotkeyLabel = keyGo.GetComponent<TextMeshProUGUI>();
                hotkeyLabel.alignment = TextAlignmentOptions.Center;
                hotkeyLabel.fontSize = 14f;
                hotkeyLabel.fontStyle = FontStyles.Bold;
                hotkeyLabel.color = new Color(0.92f, 0.95f, 1f, 0.95f);
                hotkeyLabel.text = FormatHotkeyBadge();
                hotkeyLabel.raycastTarget = false;
            }
            else
            {
                buttonBgImage = toggleButton.GetComponent<Image>();
            }

            toggleButton.onClick.RemoveListener(ToggleDrawer);
            toggleButton.onClick.AddListener(ToggleDrawer);

            // 2. Slide-out Panel Container (slides smoothly in from the right below the button)
            if (drawerPanel == null)
            {
                Transform existingPanel = rootRt.Find("PowerupSlidePanel");
                GameObject panelGo = existingPanel != null
                    ? existingPanel.gameObject
                    : new GameObject("PowerupSlidePanel", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(RectMask2D));
                panelGo.layer = gameObject.layer;
                if (panelGo.transform.parent != rootRt) panelGo.transform.SetParent(rootRt, false);

                drawerPanel = (RectTransform)panelGo.transform;
                drawerPanel.anchorMin = new Vector2(1f, 1f);
                drawerPanel.anchorMax = new Vector2(1f, 1f);
                drawerPanel.pivot = new Vector2(1f, 1f);
                drawerPanel.sizeDelta = panelSize;

                var panelBg = panelGo.GetComponent<Image>();
                panelBg.color = panelBackgroundColor;
                panelBg.raycastTarget = true;

                var outline = panelGo.GetComponent<Outline>();
                if (outline == null) outline = panelGo.AddComponent<Outline>();
                outline.effectColor = panelBorderColor;
                outline.effectDistance = new Vector2(2f, -2f);

                // High-contrast Drawer Header bar
                var headerGo = GetOrCreateChild(panelGo.transform, "DrawerHeader", typeof(RectTransform), typeof(Image));
                var headerRt = (RectTransform)headerGo.transform;
                headerRt.anchorMin = new Vector2(0f, 1f);
                headerRt.anchorMax = new Vector2(1f, 1f);
                headerRt.pivot = new Vector2(0.5f, 1f);
                headerRt.anchoredPosition = Vector2.zero;
                headerRt.sizeDelta = new Vector2(0f, 40f);
                headerGo.GetComponent<Image>().color = new Color(0.10f, 0.13f, 0.20f, 0.98f);

                var titleGo = GetOrCreateChild(headerGo.transform, "Title", typeof(RectTransform), typeof(TextMeshProUGUI));
                var titleRt = (RectTransform)titleGo.transform;
                titleRt.anchorMin = Vector2.zero;
                titleRt.anchorMax = Vector2.one;
                titleRt.offsetMin = new Vector2(14f, 0f);
                titleRt.offsetMax = new Vector2(-14f, 0f);
                var titleTxt = titleGo.GetComponent<TextMeshProUGUI>();
                titleTxt.text = "POWERUPS  <color=#D8E4F8><size=13>Common</size></color> · <color=#4CB2FF><size=13>Rare</size></color> · <color=#FFCC33><size=13>Legendary</size></color>";
                titleTxt.fontSize = 16f;
                titleTxt.fontStyle = FontStyles.Bold;
                titleTxt.color = Color.white;
                titleTxt.alignment = TextAlignmentOptions.MidlineLeft;
                titleTxt.raycastTarget = false;

                drawerCanvasGroup = panelGo.GetComponent<CanvasGroup>();
            }

            if (drawerCanvasGroup == null)
            {
                drawerCanvasGroup = drawerPanel.GetComponent<CanvasGroup>();
                if (drawerCanvasGroup == null) drawerCanvasGroup = drawerPanel.gameObject.AddComponent<CanvasGroup>();
            }

            // Responsive clamp so the larger drawer stays comfortably inside smaller viewports.
            Vector2 effectiveSize = panelSize;
            var parentRt = hudParent as RectTransform;
            if (parentRt != null && parentRt.rect.width > 200f && parentRt.rect.height > 200f)
            {
                effectiveSize.x = Mathf.Min(panelSize.x, parentRt.rect.width - topRightMargin.x * 2f);
                effectiveSize.y = Mathf.Min(panelSize.y, parentRt.rect.height - (topRightMargin.y + buttonSize.y + slideGap + 24f));
                effectiveSize.x = Mathf.Max(360f, effectiveSize.x);
                effectiveSize.y = Mathf.Max(260f, effectiveSize.y);
            }
            drawerPanel.sizeDelta = effectiveSize;
            rootRt.sizeDelta = new Vector2(effectiveSize.x, buttonSize.y + slideGap + effectiveSize.y);

            // Wrap PowerupGridHUD inside a vertical ScrollRect so large powerup icons never shrink tiny when collecting many types.
            var scrollGo = GetOrCreateChild(drawerPanel, "PowerupScrollView", typeof(RectTransform), typeof(ScrollRect), typeof(Image));
            var scrollRt = (RectTransform)scrollGo.transform;
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.pivot = new Vector2(0.5f, 0.5f);
            scrollRt.offsetMin = new Vector2(10f, 72f);
            scrollRt.offsetMax = new Vector2(-10f, -44f);
            var scrollBg = scrollGo.GetComponent<Image>();
            scrollBg.color = new Color(0.04f, 0.05f, 0.08f, 0.45f);
            scrollBg.raycastTarget = true;

            var viewportGo = GetOrCreateChild(scrollGo.transform, "Viewport", typeof(RectTransform), typeof(RectMask2D));
            var viewportRt = (RectTransform)viewportGo.transform;
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = new Vector2(4f, 4f);
            viewportRt.offsetMax = new Vector2(-4f, -4f);

            if (transform.parent != viewportRt)
            {
                transform.SetParent(viewportRt, false);
            }
            var gridRt = (RectTransform)transform;
            gridRt.anchorMin = new Vector2(0f, 1f);
            gridRt.anchorMax = new Vector2(1f, 1f);
            gridRt.pivot = new Vector2(0.5f, 1f);
            gridRt.anchoredPosition = Vector2.zero;
            gridRt.sizeDelta = new Vector2(0f, 0f);

            var fitter = gameObject.GetComponent<ContentSizeFitter>();
            if (fitter == null) fitter = gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.viewport = viewportRt;
            scroll.content = gridRt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;

            gridHud.AttachDetailFooter(drawerPanel);

            float panelY = -(buttonSize.y + slideGap);
            openAnchoredPos = new Vector2(0f, panelY);
            closedAnchoredPos = new Vector2(effectiveSize.x + topRightMargin.x + 24f, panelY);

            isOpen = startOpen;
            slideProgress = isOpen ? 1f : 0f;
            initialized = true;
            ApplySlideVisuals(slideProgress);
            UpdateButtonVisuals();
        }

        private GameObject GetOrCreateChild(Transform parent, string childName, params System.Type[] components)
        {
            Transform existing = parent.Find(childName);
            if (existing != null) return existing.gameObject;
            var go = new GameObject(childName, components);
            go.layer = gameObject.layer;
            go.transform.SetParent(parent, false);
            return go;
        }

        private void ApplySlideVisuals(float t)
        {
            if (drawerPanel == null) return;
            float eased = t * t * (3f - 2f * t);
            drawerPanel.anchoredPosition = Vector2.LerpUnclamped(closedAnchoredPos, openAnchoredPos, eased);

            if (drawerCanvasGroup != null)
            {
                drawerCanvasGroup.alpha = Mathf.Clamp01(eased * 1.15f);
                bool interactive = isOpen && t > 0.05f;
                drawerCanvasGroup.interactable = interactive;
                drawerCanvasGroup.blocksRaycasts = interactive;
            }
        }

        private string FormatHotkeyBadge()
        {
#if ENABLE_INPUT_SYSTEM
            return "[" + toggleHotkey.ToString().ToUpperInvariant() + "]";
#else
            return "[" + toggleHotkeyLegacy.ToString().ToUpperInvariant() + "]";
#endif
        }

        private void UpdateButtonVisuals()
        {
            if (buttonIconImage != null)
            {
                Sprite icon = ResolveIconSprite();
                if (icon != null) buttonIconImage.sprite = icon;
                buttonIconImage.color = icon != null ? Color.white : new Color(0.85f, 0.9f, 1f, 0.4f);
            }
            if (hotkeyLabel != null)
            {
                hotkeyLabel.text = FormatHotkeyBadge();
                hotkeyLabel.color = isOpen ? activeBorderColor : new Color(0.92f, 0.95f, 1f, 0.95f);
            }
            if (countBadgeLabel != null)
            {
                int total = gridHud != null ? gridHud.TotalPowerupStacks : 0;
                bool show = total > 0;
                if (countBadgeLabel.gameObject.activeSelf != show) countBadgeLabel.gameObject.SetActive(show);
                if (show) countBadgeLabel.text = total.ToString();
            }
            if (buttonBgImage != null)
            {
                buttonBgImage.color = isOpen ? buttonActiveColor : buttonColor;
            }
            if (buttonBorderImage != null)
            {
                buttonBorderImage.color = isOpen ? activeBorderColor : idleBorderColor;
            }
        }
    }
}
