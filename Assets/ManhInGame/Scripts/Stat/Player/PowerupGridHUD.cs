using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Nightfall.Stats
{
    // High-contrast Powerup Grid HUD with distinct Common/Rare/Legendary cards, dark stack pills,
    // LIVE active state indicators (for timed & conditional powerups), and hover/click info footer.
    public sealed class PowerupGridHUD : MonoBehaviour
    {
        [SerializeField] private Vector2 cellSize = new Vector2(90, 90);
        [SerializeField] private Vector2 spacing = new Vector2(10, 10);
        [SerializeField] private PlayerStatProvider provider;
        [SerializeField] private PowerupSlotUI slotTemplate;
        [SerializeField] private int columns = 5;
        [SerializeField, Min(16)] private float iconSize = 90f;
        [SerializeField, Min(48)] private float minIconSize = 74f;
        [SerializeField] private bool fitToPanel = true;
        [SerializeField] private bool showStack = true;

        [Header("High-Contrast Rarity Styling (Inspector Configurable)")]
        [SerializeField] private Color commonBorderColor = new Color(0.86f, 0.90f, 0.96f, 1.0f);
        [SerializeField] private Color commonBgColor = new Color(0.14f, 0.16f, 0.21f, 0.98f);
        [SerializeField] private Color rareBorderColor = new Color(0.22f, 0.68f, 1.0f, 1.0f);
        [SerializeField] private Color rareBgColor = new Color(0.08f, 0.17f, 0.30f, 0.98f);
        [SerializeField] private Color legendaryBorderColor = new Color(1.0f, 0.80f, 0.18f, 1.0f);
        [SerializeField] private Color legendaryBgColor = new Color(0.26f, 0.18f, 0.05f, 0.98f);
        [SerializeField] private Color activeBuffBadgeColor = new Color(0.26f, 1.0f, 0.56f, 1.0f);
        [SerializeField] private Color stackPillBgColor = new Color(0.04f, 0.05f, 0.08f, 0.94f);
        [SerializeField] private Color stackTextColor = new Color(1.0f, 0.94f, 0.62f, 1.0f);

        private PowerupRuntime bound;
        private TimedBuffRuntime boundBuffs;
        private readonly List<GameObject> cells = new List<GameObject>();
        private readonly Dictionary<string, TextMeshProUGUI> buffTimerLabels = new Dictionary<string, TextMeshProUGUI>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Image> buffActiveGlows = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PowerupDefinitionSO> ownedDefs = new Dictionary<string, PowerupDefinitionSO>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> missingIcons = new HashSet<string>();

        private TMP_Text detailTitleLabel;
        private TMP_Text detailDescLabel;
        private Image detailAccentStrip;
        private GameObject emptyStateLabel;

        private float previousSize;
        private int previousColumns;
        private Vector2 previousSpacing;
        private bool previousFit, previousStack;
        private float nextBuffTimerRefresh;

        public int DistinctPowerupCount { get; private set; }
        public int TotalPowerupStacks { get; private set; }
        public int ActiveTimedBuffCount { get; private set; }
        public Vector2 CurrentCellSize { get; private set; }
        public float ConfiguredIconSize => iconSize;
        public event Action OnGridRendered;

        private void Awake()
        {
            if (slotTemplate == null) slotTemplate = GetComponentInChildren<PowerupSlotUI>(true);
            if (slotTemplate != null && slotTemplate.transform.IsChildOf(transform))
                slotTemplate.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            Bind();
            RefreshActiveBuffBadges();
        }

        private void Update()
        {
            if (provider == null || bound != provider.Powerups) Bind();
            if (previousSize != iconSize || previousColumns != columns || previousSpacing != spacing || previousFit != fitToPanel || previousStack != showStack)
                Render();

            if (Time.unscaledTime >= nextBuffTimerRefresh)
            {
                nextBuffTimerRefresh = Time.unscaledTime + 0.15f;
                RefreshActiveBuffBadges();
            }
        }

        private void OnDisable()
        {
            Unbind();
        }

        public void AttachDetailFooter(RectTransform drawerPanel)
        {
            if (drawerPanel == null || detailTitleLabel != null) return;
            Transform existing = drawerPanel.Find("PowerupDetailFooter");
            GameObject footerGo = existing != null
                ? existing.gameObject
                : new GameObject("PowerupDetailFooter", typeof(RectTransform), typeof(Image));
            footerGo.layer = gameObject.layer;
            if (footerGo.transform.parent != drawerPanel) footerGo.transform.SetParent(drawerPanel, false);

            var rt = (RectTransform)footerGo.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 66f);
            footerGo.GetComponent<Image>().color = new Color(0.09f, 0.11f, 0.16f, 0.98f);

            var accentGo = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            accentGo.layer = gameObject.layer;
            accentGo.transform.SetParent(footerGo.transform, false);
            var aRt = (RectTransform)accentGo.transform;
            aRt.anchorMin = new Vector2(0f, 0f);
            aRt.anchorMax = new Vector2(0f, 1f);
            aRt.pivot = new Vector2(0f, 0.5f);
            aRt.sizeDelta = new Vector2(4f, 0f);
            aRt.anchoredPosition = Vector2.zero;
            detailAccentStrip = accentGo.GetComponent<Image>();
            detailAccentStrip.color = commonBorderColor;
            detailAccentStrip.raycastTarget = false;

            var titleGo = new GameObject("DetailTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.layer = gameObject.layer;
            titleGo.transform.SetParent(footerGo.transform, false);
            var tRt = (RectTransform)titleGo.transform;
            tRt.anchorMin = new Vector2(0f, 0.52f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.offsetMin = new Vector2(12f, 0f);
            tRt.offsetMax = new Vector2(-10f, -2f);
            detailTitleLabel = titleGo.GetComponent<TextMeshProUGUI>();
            detailTitleLabel.fontSize = 15f;
            detailTitleLabel.fontStyle = FontStyles.Bold;
            detailTitleLabel.color = Color.white;
            detailTitleLabel.alignment = TextAlignmentOptions.MidlineLeft;
            detailTitleLabel.raycastTarget = false;

            var descGo = new GameObject("DetailDesc", typeof(RectTransform), typeof(TextMeshProUGUI));
            descGo.layer = gameObject.layer;
            descGo.transform.SetParent(footerGo.transform, false);
            var dRt = (RectTransform)descGo.transform;
            dRt.anchorMin = new Vector2(0f, 0f);
            dRt.anchorMax = new Vector2(1f, 0.55f);
            dRt.offsetMin = new Vector2(12f, 2f);
            dRt.offsetMax = new Vector2(-10f, 0f);
            detailDescLabel = descGo.GetComponent<TextMeshProUGUI>();
            detailDescLabel.fontSize = 13f;
            detailDescLabel.color = new Color(0.84f, 0.89f, 0.96f, 1f);
            detailDescLabel.alignment = TextAlignmentOptions.TopLeft;
            detailDescLabel.textWrappingMode = TextWrappingModes.Normal;
            detailDescLabel.overflowMode = TextOverflowModes.Ellipsis;
            detailDescLabel.raycastTarget = false;

            ShowDefaultDetail();
        }

        private void ShowDefaultDetail()
        {
            if (detailTitleLabel == null || detailDescLabel == null) return;
            if (DistinctPowerupCount == 0)
            {
                detailTitleLabel.text = "No Powerups Owned Yet";
                detailTitleLabel.color = new Color(0.82f, 0.86f, 0.94f, 1f);
                detailDescLabel.text = "Open chests around the map [E] to collect passive & combat powerups.";
                if (detailAccentStrip != null) detailAccentStrip.color = commonBorderColor;
            }
            else
            {
                detailTitleLabel.text = $"Owned: {DistinctPowerupCount} types ({TotalPowerupStacks} total stacks)";
                detailTitleLabel.color = Color.white;
                detailDescLabel.text = "Hover or click any powerup icon to inspect its rarity and effect.";
                if (detailAccentStrip != null) detailAccentStrip.color = rareBorderColor;
            }
        }

        private void ShowPowerupDetail(PowerupDefinitionSO def, int stacks)
        {
            if (def == null || detailTitleLabel == null || detailDescLabel == null) return;
            Color rColor = GetRarityBorderColor(def.Rarity);
            string rarityTag = def.Rarity.ToString().ToUpperInvariant();
            string hex = ColorUtility.ToHtmlStringRGB(rColor);
            detailTitleLabel.text = $"{def.DisplayName}  <color=#{hex}>[{rarityTag}]</color>  <color=#FFE680>x{stacks}</color>";
            detailTitleLabel.color = Color.white;
            detailDescLabel.text = !string.IsNullOrWhiteSpace(def.Description) ? def.Description : def.Code;
            if (detailAccentStrip != null) detailAccentStrip.color = rColor;
        }

        public void BindOwner(PlayerStatProvider localProvider)
        {
            provider = localProvider;
            Bind();
        }

        private void Bind()
        {
            if (provider == null || !Nightfall.Multiplayer.NetworkPlayerAuthorityBridge.IsObjectLocalAuthority(provider))
                provider = Nightfall.Multiplayer.NetworkPlayerAuthorityBridge.ResolveLocalPlayerComponent<PlayerStatProvider>(this);
            var runtime = provider == null ? null : provider.Powerups;
            var buffs = provider == null ? null : provider.Buffs;
            if (runtime == bound && buffs == boundBuffs) return;

            Unbind();
            bound = runtime;
            boundBuffs = buffs;
            if (bound != null) bound.Changed += Render;
            if (boundBuffs != null) boundBuffs.Changed += RefreshActiveBuffBadges;
            Render();
        }

        private void Unbind()
        {
            if (bound != null) bound.Changed -= Render;
            if (boundBuffs != null) boundBuffs.Changed -= RefreshActiveBuffBadges;
            bound = null;
            boundBuffs = null;
        }

        private Color GetRarityBorderColor(PowerupRarity rarity)
        {
            switch (rarity)
            {
                case PowerupRarity.Rare: return rareBorderColor;
                case PowerupRarity.Legendary: return legendaryBorderColor;
                default: return commonBorderColor;
            }
        }

        private Color GetRarityBackgroundColor(PowerupRarity rarity)
        {
            switch (rarity)
            {
                case PowerupRarity.Rare: return rareBgColor;
                case PowerupRarity.Legendary: return legendaryBgColor;
                default: return commonBgColor;
            }
        }

        private void Render()
        {
            previousSize = iconSize;
            previousColumns = columns;
            previousSpacing = spacing;
            previousFit = fitToPanel;
            previousStack = showStack;

            foreach (var go in cells)
            {
                if (go != null)
                {
                    go.SetActive(false);
                    Destroy(go);
                }
            }
            cells.Clear();
            buffTimerLabels.Clear();
            buffActiveGlows.Clear();
            ownedDefs.Clear();
            DistinctPowerupCount = 0;
            TotalPowerupStacks = 0;

            if (bound == null)
            {
                ShowDefaultDetail();
                OnGridRendered?.Invoke();
                return;
            }

            var grid = GetComponent<GridLayoutGroup>() ?? gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = Vector2.one * iconSize;
            grid.spacing = spacing;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = Mathf.Max(1, columns);
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.padding = new RectOffset(6, 6, 6, 6);

            var rt = (RectTransform)transform;
            int countAll = 0;

            foreach (var record in bound.Capture())
            {
                var def = bound.Catalog.Find(record.code);
                if (def == null) continue;
                int count = record.stacks;
                countAll++;
                DistinctPowerupCount++;
                TotalPowerupStacks += count;
                ownedDefs[def.Code] = def;

                if (def.Icon == null && missingIcons.Add(def.Code))
                    Debug.LogWarning($"<color=#FFB347>[POWERUP ICON MISSING]</color> {def.Code} x{count}", def);

                GameObject cell = BuildHighContrastCell(def, count);
                AttachActiveBuffOverlay(cell.transform, def.Code);
                AttachHoverInspect(cell, def, count);
                cells.Add(cell);
            }

            UpdateEmptyState(countAll == 0);

            float minCell = Mathf.Clamp(minIconSize, 56f, iconSize);
            float width = rt.rect.width - grid.padding.left - grid.padding.right;
            if (fitToPanel && width > 0f)
                grid.cellSize = Vector2.one * Mathf.Clamp((width - (grid.constraintCount - 1) * spacing.x) / grid.constraintCount, minCell, iconSize);

            bool insideScrollView = GetComponentInParent<ScrollRect>() != null;
            int rows = Mathf.CeilToInt((float)countAll / grid.constraintCount);
            float availHeight = rt.rect.height - grid.padding.top - grid.padding.bottom;
            if (!insideScrollView && fitToPanel && rows > 0 && availHeight > 0f && availHeight < rows * grid.cellSize.y + (rows - 1) * spacing.y)
                grid.cellSize = Vector2.one * Mathf.Max(minCell, Mathf.Min(grid.cellSize.x, (availHeight - (rows - 1) * spacing.y) / rows));

            CurrentCellSize = grid.cellSize;
            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            ShowDefaultDetail();
            RefreshActiveBuffBadges();
            OnGridRendered?.Invoke();
        }

        private void UpdateEmptyState(bool isEmpty)
        {
            if (emptyStateLabel == null && isEmpty)
            {
                emptyStateLabel = new GameObject("EmptyNotice", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
                emptyStateLabel.layer = gameObject.layer;
                emptyStateLabel.transform.SetParent(transform, false);
                var le = emptyStateLabel.GetComponent<LayoutElement>();
                le.ignoreLayout = true;
                var r = (RectTransform)emptyStateLabel.transform;
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.offsetMin = new Vector2(12f, 12f);
                r.offsetMax = new Vector2(-12f, -12f);
                var t = emptyStateLabel.GetComponent<TextMeshProUGUI>();
                t.text = "No Powerups Collected";
                t.fontSize = 18f;
                t.fontStyle = FontStyles.Bold;
                t.color = new Color(0.68f, 0.74f, 0.84f, 0.85f);
                t.alignment = TextAlignmentOptions.Center;
                t.raycastTarget = false;
            }
            if (emptyStateLabel != null) emptyStateLabel.SetActive(isEmpty);
        }

        private GameObject BuildHighContrastCell(PowerupDefinitionSO def, int count)
        {
            Color borderColor = GetRarityBorderColor(def.Rarity);
            Color bgColor = GetRarityBackgroundColor(def.Rarity);

            var cell = new GameObject(def.Code, typeof(RectTransform), typeof(Image));
            cell.layer = gameObject.layer;
            cell.transform.SetParent(transform, false);
            var borderImg = cell.GetComponent<Image>();
            borderImg.color = borderColor;
            borderImg.raycastTarget = true;

            // Inner high-contrast rarity-tinted card backdrop
            var innerGo = new GameObject("CardBg", typeof(RectTransform), typeof(Image));
            innerGo.layer = gameObject.layer;
            innerGo.transform.SetParent(cell.transform, false);
            var innerRt = (RectTransform)innerGo.transform;
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(3f, 3f);
            innerRt.offsetMax = new Vector2(-3f, -3f);
            var innerImg = innerGo.GetComponent<Image>();
            innerImg.color = bgColor;
            innerImg.raycastTarget = false;

            // Crisp icon filling card comfortably
            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.layer = gameObject.layer;
            iconGo.transform.SetParent(innerGo.transform, false);
            var iconRt = (RectTransform)iconGo.transform;
            iconRt.anchorMin = Vector2.zero;
            iconRt.anchorMax = Vector2.one;
            iconRt.offsetMin = new Vector2(4f, 4f);
            iconRt.offsetMax = new Vector2(-4f, -4f);
            var image = iconGo.GetComponent<Image>();
            image.sprite = def.Icon;
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.color = def.Icon != null ? Color.white : new Color(0.35f, 0.35f, 0.40f, 0.75f);

            // High-contrast bottom-right stack badge pill
            if (showStack)
            {
                var pillGo = new GameObject("StackPill", typeof(RectTransform), typeof(Image));
                pillGo.layer = gameObject.layer;
                pillGo.transform.SetParent(cell.transform, false);
                var pillRt = (RectTransform)pillGo.transform;
                pillRt.anchorMin = new Vector2(1f, 0f);
                pillRt.anchorMax = new Vector2(1f, 0f);
                pillRt.pivot = new Vector2(1f, 0f);
                pillRt.anchoredPosition = new Vector2(-3f, 3f);
                pillRt.sizeDelta = new Vector2(count >= 10 ? 38f : 30f, 22f);
                var pillImg = pillGo.GetComponent<Image>();
                pillImg.color = stackPillBgColor;
                pillImg.raycastTarget = false;

                var labelGo = new GameObject("Count", typeof(RectTransform), typeof(TextMeshProUGUI));
                labelGo.layer = gameObject.layer;
                labelGo.transform.SetParent(pillGo.transform, false);
                var r = (RectTransform)labelGo.transform;
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.offsetMin = Vector2.zero;
                r.offsetMax = Vector2.zero;
                var text = labelGo.GetComponent<TextMeshProUGUI>();
                text.raycastTarget = false;
                text.fontSize = 14f;
                text.fontStyle = FontStyles.Bold;
                text.color = stackTextColor;
                text.alignment = TextAlignmentOptions.Center;
                text.text = "x" + count;
            }
            return cell;
        }

        private void AttachHoverInspect(GameObject cell, PowerupDefinitionSO def, int count)
        {
            var trigger = cell.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => ShowPowerupDetail(def, count));
            trigger.triggers.Add(enter);

            var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            click.callback.AddListener(_ => ShowPowerupDetail(def, count));
            trigger.triggers.Add(click);
        }

        private void AttachActiveBuffOverlay(Transform cellRoot, string powerupCode)
        {
            var glowGo = new GameObject("ActiveBuffIndicator", typeof(RectTransform), typeof(Image));
            glowGo.layer = gameObject.layer;
            glowGo.transform.SetParent(cellRoot, false);
            var glowRt = (RectTransform)glowGo.transform;
            glowRt.anchorMin = new Vector2(0f, 1f);
            glowRt.anchorMax = new Vector2(1f, 1f);
            glowRt.pivot = new Vector2(0.5f, 1f);
            glowRt.anchoredPosition = Vector2.zero;
            glowRt.sizeDelta = new Vector2(0f, 6f);
            var glowImg = glowGo.GetComponent<Image>();
            glowImg.color = activeBuffBadgeColor;
            glowImg.raycastTarget = false;
            glowGo.SetActive(false);
            buffActiveGlows[powerupCode] = glowImg;

            var badgeBgGo = new GameObject("BuffTimerBg", typeof(RectTransform), typeof(Image));
            badgeBgGo.layer = gameObject.layer;
            badgeBgGo.transform.SetParent(cellRoot, false);
            var bgRt = (RectTransform)badgeBgGo.transform;
            bgRt.anchorMin = new Vector2(0f, 1f);
            bgRt.anchorMax = new Vector2(0f, 1f);
            bgRt.pivot = new Vector2(0f, 1f);
            bgRt.anchoredPosition = new Vector2(2f, -6f);
            bgRt.sizeDelta = new Vector2(38f, 16f);
            badgeBgGo.GetComponent<Image>().color = new Color(0.03f, 0.08f, 0.05f, 0.92f);
            badgeBgGo.GetComponent<Image>().raycastTarget = false;

            var timerGo = new GameObject("BuffTimer", typeof(RectTransform), typeof(TextMeshProUGUI));
            timerGo.layer = gameObject.layer;
            timerGo.transform.SetParent(badgeBgGo.transform, false);
            var timerRt = (RectTransform)timerGo.transform;
            timerRt.anchorMin = Vector2.zero;
            timerRt.anchorMax = Vector2.one;
            timerRt.offsetMin = Vector2.zero;
            timerRt.offsetMax = Vector2.zero;
            var timerText = timerGo.GetComponent<TextMeshProUGUI>();
            timerText.raycastTarget = false;
            timerText.fontSize = 11f;
            timerText.fontStyle = FontStyles.Bold;
            timerText.color = activeBuffBadgeColor;
            timerText.alignment = TextAlignmentOptions.Center;
            timerText.text = string.Empty;
            badgeBgGo.SetActive(false);
            buffTimerLabels[powerupCode] = timerText;
        }

        private bool IsConditionalPowerupCurrentlyActive(PowerupDefinitionSO def)
        {
            if (def == null || provider == null || def.RuntimeEffects == null) return false;
            for (int i = 0; i < def.RuntimeEffects.Length; i++)
            {
                var r = def.RuntimeEffects[i];
                switch (r.condition)
                {
                    case PowerupCondition.LowHealth:
                        if (provider.Health01 <= Mathf.Clamp01(r.healthThreshold <= 0f ? 0.3f : r.healthThreshold)) return true;
                        break;
                    case PowerupCondition.MissingHealth:
                        if (provider.Health01 < 0.99f) return true;
                        break;
                    case PowerupCondition.Moving:
                        if (provider.Movement01 > 0.05f) return true;
                        break;
                    case PowerupCondition.Falling:
                        if (provider.IsFalling) return true;
                        break;
                }
            }
            return false;
        }

        private void RefreshActiveBuffBadges()
        {
            ActiveTimedBuffCount = 0;
            if (buffTimerLabels.Count == 0) return;

            var activeByCode = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            if (boundBuffs != null)
            {
                var snapshot = boundBuffs.Capture();
                ActiveTimedBuffCount = snapshot.Count;
                for (int i = 0; i < snapshot.Count; i++)
                {
                    var rec = snapshot[i];
                    if (string.IsNullOrEmpty(rec.key) || rec.remainingSeconds <= 0f) continue;
                    int sep = rec.key.IndexOf(':');
                    string code = sep > 0 ? rec.key.Substring(0, sep) : rec.key;
                    if (!activeByCode.TryGetValue(code, out float best) || rec.remainingSeconds > best)
                        activeByCode[code] = rec.remainingSeconds;
                }
            }

            foreach (var kv in buffTimerLabels)
            {
                bool hasTimed = activeByCode.TryGetValue(kv.Key, out float remaining) && remaining > 0f;
                bool hasCond = !hasTimed && ownedDefs.TryGetValue(kv.Key, out var def) && IsConditionalPowerupCurrentlyActive(def);
                bool show = hasTimed || hasCond;

                if (kv.Value != null && kv.Value.transform.parent != null)
                {
                    GameObject badgeRoot = kv.Value.transform.parent.gameObject;
                    if (badgeRoot.activeSelf != show) badgeRoot.SetActive(show);
                    if (hasTimed)
                        kv.Value.text = remaining >= 10f ? $"{Mathf.CeilToInt(remaining)}s" : $"{remaining:0.0}s";
                    else if (hasCond)
                        kv.Value.text = "LIVE";
                }
                if (buffActiveGlows.TryGetValue(kv.Key, out var glow) && glow != null)
                {
                    if (glow.gameObject.activeSelf != show) glow.gameObject.SetActive(show);
                }
            }
        }

        [ContextMenu("Audit Acquired Powerup Icons")]
        public void AuditIcons()
        {
            if (bound == null) { Debug.LogWarning("[POWERUP ICON] Runtime not bound.", this); return; }
            foreach (var record in bound.Capture())
            {
                var d = bound.Catalog.Find(record.code);
                Debug.Log($"<color={(d != null && d.Icon != null ? "#80FFB0" : "#FFB347")}>[POWERUP ICON]</color> {record.code} x{record.stacks}: {(d != null && d.Icon != null ? d.Icon.name : "MISSING")}", this);
            }
        }
    }
}
