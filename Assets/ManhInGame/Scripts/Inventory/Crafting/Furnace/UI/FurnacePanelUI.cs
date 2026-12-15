using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Nightfall.Crafting
{
    public sealed class FurnacePanelUI : MonoBehaviour, IDropHandler
    {
        [Header("Core References")]
        [SerializeField] private FurnaceController furnace;
        [SerializeField] private Image oreIcon, fuelIcon, outputIcon;
        [SerializeField] private TMP_Text oreCount, fuelCount, outputCount, remainingFuelLabel;
        [SerializeField] private Slider progress;
        [SerializeField] private TMP_Text statusLabel;

        [Header("Visual Feedback & Sorting (Inspector Configurable)")]
        [SerializeField] private int panelSortingOrder = 115;
        [SerializeField] private Image flameIndicator;
        [SerializeField] private TMP_Text progressPercentLabel;
        [SerializeField] private TMP_Text collectHintLabel;
        [SerializeField] private Color flameActiveColor = new Color(0.88f, 0.44f, 0.10f, 1f);
        [SerializeField] private Color flameIdleColor = new Color(0.32f, 0.21f, 0.14f, 0.90f);
        [SerializeField] private Color statusSmeltingColor = new Color(1.0f, 0.90f, 0.52f, 1f);
        [SerializeField] private Color statusIdleColor = new Color(0.20f, 0.11f, 0.06f, 0.95f);
        [SerializeField] private Color statusWarningColor = new Color(0.68f, 0.14f, 0.10f, 1f);

        private FurnaceController subscribed;
        private Canvas panelCanvas;
        private Vector2 lastParentSize;
        private bool hasEmbeddedInventory;
        private readonly int[] slotDragHiddenAmount = new int[3];
        private bool isRefreshing;

        public int PanelSortingOrder => panelSortingOrder;
        public Canvas PanelCanvas => panelCanvas;
        public FurnaceController BoundFurnace => furnace;
        public bool HasEmbeddedInventory => hasEmbeddedInventory || GetComponentInChildren<InventoryUI>(true) != null;

        // Subscribe the panel to the selected furnace only when the panel is active.
        private void OnEnable()
        {
            hasEmbeddedInventory = GetComponentInChildren<InventoryUI>(true) != null;
            EnsureCanvasSorting();
            EnsureVisualSubElements();
            EnsureNonOverlappingPosition(true);
            Subscribe();
            Refresh();
        }

        private void LateUpdate()
        {
            EnsureNonOverlappingPosition(false);
        }

        private void EnsureCanvasSorting()
        {
            if (panelCanvas == null)
            {
                panelCanvas = GetComponent<Canvas>();
                if (panelCanvas == null) panelCanvas = gameObject.AddComponent<Canvas>();
            }
            if (GetComponent<GraphicRaycaster>() == null)
                gameObject.AddComponent<GraphicRaycaster>();
            panelCanvas.overrideSorting = true;
            panelCanvas.sortingOrder = panelSortingOrder;
        }

        private void EnsureNonOverlappingPosition(bool force)
        {
            var rt = transform as RectTransform;
            var parentRt = transform.parent as RectTransform;
            if (rt == null || parentRt == null) return;

            // Standalone FurnacePanel (with embedded Inventory & Hotbar) centers cleanly via ResponsivePanelScaler.
            if (hasEmbeddedInventory || GetComponent<ResponsivePanelScaler>() != null)
            {
                if (force)
                    rt.anchoredPosition = Vector2.zero;
                return;
            }

            Vector2 parentSize = parentRt.rect.size;
            if (parentSize.x <= 1f || parentSize.y <= 1f) return;
            if (!force && (parentSize - lastParentSize).sqrMagnitude < 1f) return;
            lastParentSize = parentSize;

            // Legacy compact FurnacePanel fallback when no embedded Inventory exists.
            float scale = Mathf.Min(
                1f,
                (parentSize.x - 40f) / Mathf.Max(1f, rt.rect.width),
                (parentSize.y * 0.40f) / Mathf.Max(1f, rt.rect.height));
            scale = Mathf.Clamp(scale, 0.50f, 1f);
            rt.localScale = new Vector3(scale, scale, 1f);
            float halfPanelH = rt.rect.height * 0.5f * scale;
            float topY = (parentSize.y * 0.5f) - halfPanelH - 16f;
            rt.anchoredPosition = new Vector2(0f, Mathf.Max(68f, topY));
        }

        // Closing the UI unsubscribes presentation without stopping furnace processing.
        private void OnDisable()
        {
            slotDragHiddenAmount[0] = slotDragHiddenAmount[1] = slotDragHiddenAmount[2] = 0;
            FurnaceSlotDragSource.CancelActiveDrag();
            DraggableItem.CancelActiveDrag();
            EquipmentSlotUI.CancelActiveDrag();
            GridCraftingDragSource.CancelActiveDrag();
            UIDragGhost.Hide();
            if (InventoryManager.Instance != null && !InventoryManager.Instance.CursorSlot.isEmpty())
                InventoryManager.Instance.TryReturnCursorToInventory();
            if (subscribed != null) subscribed.OnFurnaceChanged -= Refresh;
            subscribed = null;
        }

        public void SetSlotDragHidden(FurnaceSlotKind kind, bool hidden)
        {
            SetSlotDragHiddenAmount(kind, hidden ? int.MaxValue : 0);
        }

        public void SetSlotDragHiddenAmount(FurnaceSlotKind kind, int draggedAmount)
        {
            int idx = (int)kind;
            if (idx < 0 || idx >= slotDragHiddenAmount.Length) return;
            int clamped = Mathf.Max(0, draggedAmount);
            if (slotDragHiddenAmount[idx] == clamped) return;
            slotDragHiddenAmount[idx] = clamped;
            if (!isRefreshing)
                Refresh();
        }

        // Bind a dynamically placed furnace when the existing interact system opens the panel.
        public void Bind(FurnaceController target)
        {
            furnace = target;
            if (isActiveAndEnabled) Subscribe();
            Refresh();
        }

        private void EnsureVisualSubElements()
        {
            if (statusLabel == null)
            {
                var existing = transform.Find("StatusLabel");
                if (existing != null) statusLabel = existing.GetComponent<TMP_Text>();
            }
            if (flameIndicator == null)
            {
                var existing = transform.Find("FlameBadge");
                if (existing != null) flameIndicator = existing.GetComponent<Image>();
            }
            if (progressPercentLabel == null)
            {
                var existing = transform.Find("ProgressPercent");
                if (existing != null) progressPercentLabel = existing.GetComponent<TMP_Text>();
            }
            if (collectHintLabel == null)
            {
                var existing = transform.Find("CollectHint");
                if (existing != null) collectHintLabel = existing.GetComponent<TMP_Text>();
            }
        }

        // Keep only one subscription even when the same furnace is opened repeatedly.
        private void Subscribe()
        {
            if (subscribed == furnace) return;
            if (subscribed != null) subscribed.OnFurnaceChanged -= Refresh;
            subscribed = furnace;
            if (subscribed != null) subscribed.OnFurnaceChanged += Refresh;
        }

        // Refresh material icons, exact amounts, burn credits, flame state, and progress using existing item data.
        public void Refresh()
        {
            if (isRefreshing) return;
            isRefreshing = true;
            try
            {
                if (FurnaceSlotDragSource.ActiveDrag != null && FurnaceSlotDragSource.ActiveDrag.Panel == this)
                    FurnaceSlotDragSource.ActiveDrag.ClampToCurrentSlotAmount();

                int oreActual = furnace != null ? furnace.OreAmount : 0;
                int fuelActual = furnace != null ? furnace.FuelAmount : 0;
                int outActual = furnace != null ? furnace.OutputAmount : 0;

                int oreShown = ComputeShownSlotAmount(FurnaceSlotKind.Ore, oreActual);
                int fuelShown = ComputeShownSlotAmount(FurnaceSlotKind.Fuel, fuelActual);
                int outShown = ComputeShownSlotAmount(FurnaceSlotKind.Output, outActual);

                RenderSlot(oreIcon, oreCount, furnace != null ? furnace.OreId : 0, oreShown);
                RenderSlot(fuelIcon, fuelCount, furnace != null ? furnace.FuelId : 0, fuelShown);
                RenderSlot(outputIcon, outputCount, furnace != null ? furnace.OutputId : 0, outShown);

                string status = furnace != null ? furnace.Status : "No furnace";
                float pct = furnace != null ? furnace.Progress01 : 0f;
                int fuelUses = furnace != null ? furnace.RemainingFuelUses : 0;
                bool isSmelting = string.Equals(status, "Smelting", System.StringComparison.OrdinalIgnoreCase);

                if (statusLabel != null)
                {
                    statusLabel.text = status;
                    if (isSmelting) statusLabel.color = statusSmeltingColor;
                    else if (status.Contains("full") || status.Contains("Invalid") || status.Contains("Collect")) statusLabel.color = statusWarningColor;
                    else statusLabel.color = statusIdleColor;
                }

                if (progress != null)
                    progress.normalizedValue = pct;

                if (progressPercentLabel != null)
                    progressPercentLabel.text = isSmelting ? $"{Mathf.RoundToInt(pct * 100f)}%" : (pct > 0.001f ? $"{Mathf.RoundToInt(pct * 100f)}% (Paused)" : "IDLE");

                if (remainingFuelLabel != null)
                    remainingFuelLabel.text = $"Fuel credits: {fuelUses}";

                if (flameIndicator != null)
                    flameIndicator.color = (isSmelting || fuelUses > 0) ? flameActiveColor : flameIdleColor;

                if (collectHintLabel != null)
                {
                    bool hasOutput = furnace != null && furnace.OutputAmount > 0;
                    collectHintLabel.gameObject.SetActive(hasOutput);
                }
            }
            finally
            {
                isRefreshing = false;
            }
        }

        private int ComputeShownSlotAmount(FurnaceSlotKind kind, int actualAmount)
        {
            int hidden = slotDragHiddenAmount[(int)kind];
            if (hidden <= 0) return actualAmount;
            if (hidden >= actualAmount) return 0;
            return actualAmount - hidden;
        }

        // Render only the item image, never disable the entire furnace slot object.
        private static void RenderSlot(Image icon, TMP_Text text, int id, int shownAmount)
        {
            var d = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetDefinitionById(id) : null;
            bool visible = shownAmount > 0;
            if (icon != null)
            {
                icon.sprite = d != null ? d.Icon : null;
                icon.color = Color.white;
                icon.enabled = visible && icon.sprite != null;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }
            if (text != null)
            {
                text.text = visible && shownAmount > 1 ? shownAmount.ToString() : string.Empty;
                text.raycastTarget = false;
            }
        }

        // Catch drops released anywhere on the Furnace panel background so items safely return instead of dropping into the world.
        public void OnDrop(PointerEventData eventData)
        {
            if (FurnaceSlotDragSource.ActiveDrag != null)
            {
                FurnaceSlotDragSource.ActiveDrag.CancelExternalDrop();
                return;
            }
            if (EquipmentSlotUI.ActiveEquipmentDrag != null)
            {
                EquipmentSlotUI.ActiveEquipmentDrag.CancelExternalDrop();
                return;
            }
            if (GridCraftingDragSource.ActiveDrag != null)
            {
                GridCraftingDragSource.ActiveDrag.CancelExternalDrop();
                return;
            }
            if (eventData != null && eventData.pointerDrag != null)
            {
                var drag = eventData.pointerDrag.GetComponent<DraggableItem>();
                if (drag != null && DraggableItem.ActiveDrag == drag)
                    drag.CompleteExternalDrop();
            }
        }

        // Unified Furnace <-> Inventory/Hotbar transfer helpers.
        public bool DropInventorySlotToFurnace(int slotIndex, FurnaceSlotKind kind, int amount) =>
            furnace != null && furnace.TryDropInventorySlotToFurnace(slotIndex, kind, amount);

        public bool TransferFurnaceSlotToInventorySlot(FurnaceSlotKind kind, int targetSlotIndex, int amount) =>
            furnace != null && furnace.TryTransferFurnaceSlotToInventorySlot(kind, targetSlotIndex, amount);

        public bool TransferBetweenFurnaceSlots(FurnaceSlotKind fromKind, FurnaceSlotKind toKind, int amount = int.MaxValue) =>
            furnace != null && furnace.TryTransferBetweenFurnaceSlots(fromKind, toKind, amount);

        // Support inventory drag-drop handlers without introducing a second inventory manager.
        public bool InsertOreFromSlot(int slotIndex, int amount) => furnace != null && furnace.TryInsertOreFromSlot(slotIndex, amount);

        // Support inventory drag-drop handlers for the fuel slot.
        public bool InsertFuelFromSlot(int slotIndex, int amount) => furnace != null && furnace.TryInsertFuelFromSlot(slotIndex, amount);

        // Support CursorSlot click deposits (full stack or single item) for partial stacks.
        public bool InsertOreFromCursor(int amount) => furnace != null && furnace.TryInsertOreFromCursor(amount);
        public bool InsertFuelFromCursor(int amount) => furnace != null && furnace.TryInsertFuelFromCursor(amount);

        // Collect finished products with one click on the output slot; no Start or Refund buttons.
        public void TakeAllOutput() { if (furnace != null) furnace.TakeOutput(); }

        // Close the panel through UIManager so cursor and in-game hotbar are restored together.
        public void ClosePanel()
        {
            if (UIManager.Instance != null) UIManager.Instance.CloseFurnace();
            else gameObject.SetActive(false);
        }
    }
}
