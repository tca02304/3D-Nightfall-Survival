using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Nightfall.Stats
{
    // Attach to PowerupGrid, or let PlayerPowerupHUDBinder attach automatically.
    public sealed class PowerupGridHUD : MonoBehaviour
    {
        [SerializeField] private Vector2 cellSize = new Vector2(64, 64);
        [SerializeField] private Vector2 spacing = new Vector2(4, 4);
        [SerializeField] private PlayerStatProvider provider;
        private PowerupRuntime bound;
        [SerializeField] private PowerupSlotUI slotTemplate;
        private void Awake()
        {
            if (slotTemplate == null) slotTemplate = GetComponentInChildren<PowerupSlotUI>(true);
            if (slotTemplate != null && slotTemplate.transform.IsChildOf(transform)) slotTemplate.gameObject.SetActive(false);
        }
        private readonly List<GameObject> cells = new List<GameObject>();
        private void OnEnable() { Bind(); }
        private float previousSize;
        private int previousColumns;
        private Vector2 previousSpacing;
        private bool previousFit, previousStack;
        private void Update()
        {
            if (provider == null || bound != provider.Powerups) Bind();
            if (previousSize != iconSize || previousColumns != columns || previousSpacing != spacing || previousFit != fitToPanel || previousStack != showStack) Render();
        }
        private void OnDisable() { if (bound != null) bound.Changed -= Render; bound = null; }
        private void Bind()
        {
            if (provider == null) provider = GetComponentInParent<PlayerStatProvider>() ?? FindFirstObjectByType<PlayerStatProvider>();
            var runtime = provider == null ? null : provider.Powerups;
            if (runtime == bound) return;
            if (bound != null) bound.Changed -= Render;
            bound = runtime;
            if (bound != null) bound.Changed += Render;
            Render();
        }
        [SerializeField] private int columns = 8;
        [SerializeField, Min(16)] private float iconSize = 80f;
        [SerializeField] private bool fitToPanel = false;
        [SerializeField] private bool showStack = true;
        private readonly HashSet<string> missingIcons = new HashSet<string>();
        private void Render()
        {
            previousSize = iconSize; previousColumns = columns; previousSpacing = spacing; previousFit = fitToPanel; previousStack = showStack;
            foreach (var go in cells) if (go != null) { go.SetActive(false); Destroy(go); }
            cells.Clear(); if (bound == null) return;
            var grid = GetComponent<GridLayoutGroup>() ?? gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = Vector2.one * iconSize; grid.spacing = spacing;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = Mathf.Max(1, columns);
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.childAlignment = TextAnchor.UpperLeft;
            grid.padding = new RectOffset(0, 0, 0, 0);
            var rt = (RectTransform)transform;
            int countAll = 0;
            foreach (var record in bound.Capture())
            {
                var def = bound.Catalog.Find(record.code); if (def == null) continue;
                int count = record.stacks; countAll++;
                if (def.Icon == null && missingIcons.Add(def.Code)) Debug.LogWarning($"<color=#FFB347>[POWERUP ICON MISSING]</color> {def.Code} x{count}", def);
                var cell = new GameObject(def.Code, typeof(RectTransform), typeof(Image));
                cell.transform.SetParent(transform, false); cells.Add(cell);
                var image = cell.GetComponent<Image>(); image.sprite = def.Icon; image.preserveAspect = true; image.raycastTarget = false;
                image.color = def.Icon != null ? Color.white : new Color(.15f, .15f, .15f, .65f);
                if (!showStack && def.Icon != null) continue;
                var label = new GameObject("Count", typeof(RectTransform), typeof(TextMeshProUGUI)); label.transform.SetParent(cell.transform, false);
                var r = (RectTransform)label.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
                var text = label.GetComponent<TextMeshProUGUI>(); text.raycastTarget = false; text.fontSize = def.Icon != null ? 22 : 16; text.color = Color.white;
                text.alignment = def.Icon != null ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.Center;
                text.text = def.Icon != null ? (count > 1 ? count.ToString() : "") : "?\n" + count;
            }
            float width = rt.rect.width;
            if (fitToPanel && width > 0) grid.cellSize = Vector2.one * Mathf.Clamp((width - (grid.constraintCount - 1) * spacing.x) / grid.constraintCount, 8, iconSize);
            // Fit all rows vertically; do not cap number of acquired types.
            int rows = Mathf.CeilToInt((float)countAll / grid.constraintCount);
            if (fitToPanel && rows > 0 && rt.rect.height > 0 && rt.rect.height < rows * grid.cellSize.y + (rows - 1) * spacing.y)
                grid.cellSize = Vector2.one * Mathf.Max(8, Mathf.Min(grid.cellSize.x, (rt.rect.height - (rows - 1) * spacing.y) / rows));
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
