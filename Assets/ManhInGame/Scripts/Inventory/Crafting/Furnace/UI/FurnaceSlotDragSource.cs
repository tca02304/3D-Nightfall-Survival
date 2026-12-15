using UnityEngine;
using UnityEngine.EventSystems;

namespace Nightfall.Crafting
{
    /// <summary>
    /// Allows dragging items FROM Furnace slots (Ore, Fuel, Output) back into Inventory, Hotbar,
    /// or another compatible Furnace slot using the shared UIDragGhost system.
    /// Hides the source Furnace slot visual during drag so no duplicate item image ever appears,
    /// and cleanly restores the item to its original Furnace slot when dropped on an invalid target.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FurnaceSlotDragSource : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IInitializePotentialDragHandler
    {
        [SerializeField] private FurnacePanelUI panel;
        [SerializeField] private FurnaceSlotKind slotKind;

        private bool isDragging;
        private int dragItemId;
        private int dragAmount;

        public static FurnaceSlotDragSource ActiveDrag { get; private set; }
        public FurnacePanelUI Panel => panel;
        public FurnaceSlotKind SlotKind => slotKind;
        public int DragItemId => dragItemId;
        public int DragAmount => dragAmount;
        public bool IsDragging => isDragging;

        public void Configure(FurnacePanelUI ownerPanel, FurnaceSlotKind kind)
        {
            panel = ownerPanel;
            slotKind = kind;
        }

        public static void CancelActiveDrag()
        {
            if (ActiveDrag != null)
                ActiveDrag.CleanupDrag();
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            eventData.useDragThreshold = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData == null || panel == null)
                return;

            bool isLeft = eventData.button == PointerEventData.InputButton.Left;
            bool isRight = eventData.button == PointerEventData.InputButton.Right;
            if (!isLeft && !isRight)
                return;

            if (ActiveDrag != null ||
                DraggableItem.ActiveDrag != null ||
                EquipmentSlotUI.ActiveEquipmentDrag != null ||
                GridCraftingDragSource.ActiveDrag != null)
                return;

            var inv = InventoryManager.Instance;
            if (inv != null && !inv.CursorSlot.isEmpty())
                return;

            var furnace = panel.BoundFurnace;
            if (furnace == null) return;

            furnace.GetSlot(slotKind, out int itemId, out int amount);
            if (itemId <= 0 || amount <= 0) return;

            int pickedAmount = isRight ? 1 : amount;

            var def = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetDefinitionById(itemId) : null;
            Sprite icon = def != null ? def.Icon : null;
            string fallback = def != null ? def.DisplayName : itemId.ToString();

            RectTransform selfRt = transform as RectTransform;
            Canvas canvas = GetComponentInParent<Canvas>();
            float scaleFactor = canvas != null && canvas.rootCanvas != null ? Mathf.Max(0.5f, canvas.rootCanvas.scaleFactor) : 1f;
            Vector2 size = selfRt != null && selfRt.rect.width > 10f
                ? new Vector2(selfRt.rect.width * 0.72f * Mathf.Abs(selfRt.lossyScale.x), selfRt.rect.height * 0.72f * Mathf.Abs(selfRt.lossyScale.y))
                : new Vector2(76f, 76f) * scaleFactor;

            UIDragGhost.Show(icon, pickedAmount, eventData.position, size, 0, 0, fallback);

            ActiveDrag = this;
            isDragging = true;
            dragItemId = itemId;
            dragAmount = pickedAmount;
            panel.SetSlotDragHiddenAmount(slotKind, pickedAmount);
            eventData.eligibleForClick = false;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (ActiveDrag != this || !isDragging || eventData == null) return;
            UIDragGhost.UpdatePosition(eventData.position);
        }

        public void ClampToCurrentSlotAmount()
        {
            if (ActiveDrag != this || !isDragging || panel == null) return;
            var furnace = panel.BoundFurnace;
            if (furnace == null)
            {
                CleanupDrag();
                return;
            }
            furnace.GetSlot(slotKind, out int currentId, out int currentAmt);
            if (currentId != dragItemId || currentAmt <= 0)
            {
                CleanupDrag();
                return;
            }
            if (dragAmount > currentAmt)
            {
                dragAmount = currentAmt;
                UIDragGhost.UpdateAmount(dragAmount);
                panel.SetSlotDragHiddenAmount(slotKind, dragAmount);
            }
        }

        public bool TryPlaceOneOnInventorySlot(int targetSlotIndex)
        {
            if (ActiveDrag != this || !isDragging || panel == null || dragAmount <= 0) return false;
            var furnace = panel.BoundFurnace;
            if (furnace == null) return false;

            if (!panel.TransferFurnaceSlotToInventorySlot(slotKind, targetSlotIndex, 1))
                return false;

            furnace.GetSlot(slotKind, out _, out int remainingInSlot);
            dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - 1), remainingInSlot);
            UIDragGhost.UpdateAmount(dragAmount);
            if (dragAmount <= 0)
                CleanupDrag();
            else
                panel.SetSlotDragHiddenAmount(slotKind, dragAmount);
            return true;
        }

        public bool TryPlaceOneOnFurnaceSlot(FurnaceSlotKind targetKind)
        {
            if (ActiveDrag != this || !isDragging || panel == null || dragAmount <= 0)
                return false;
            var furnace = panel.BoundFurnace;
            if (furnace == null) return false;

            // Placing 1 item back into the originating furnace slot while dragging:
            // Source furnace slot still holds the pending stack until commit, so reducing dragAmount
            // leaves 1 more item visibly back in the source slot; invalid drop merges everything back cleanly.
            if (targetKind == slotKind)
            {
                furnace.GetSlot(slotKind, out int currentId, out int currentAmt);
                if (currentId != dragItemId || currentAmt <= 0)
                {
                    CleanupDrag();
                    return false;
                }
                dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - 1), currentAmt);
                UIDragGhost.UpdateAmount(dragAmount);
                if (dragAmount <= 0)
                    CleanupDrag();
                else
                    panel.SetSlotDragHiddenAmount(slotKind, dragAmount);
                return true;
            }

            if (!panel.TransferBetweenFurnaceSlots(slotKind, targetKind, 1))
                return false;

            furnace.GetSlot(slotKind, out _, out int remainingInSlot);
            dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - 1), remainingInSlot);
            UIDragGhost.UpdateAmount(dragAmount);
            if (dragAmount <= 0)
                CleanupDrag();
            else
                panel.SetSlotDragHiddenAmount(slotKind, dragAmount);
            return true;
        }

        public bool DropOnInventorySlot(int targetSlotIndex)
        {
            if (ActiveDrag != this || !isDragging || panel == null) return false;
            bool ok = panel.TransferFurnaceSlotToInventorySlot(slotKind, targetSlotIndex, dragAmount);
            CleanupDrag();
            return ok;
        }

        public bool DropOnFurnaceSlot(FurnaceSlotKind targetKind)
        {
            if (ActiveDrag != this || !isDragging || panel == null) return false;
            bool ok = false;
            if (targetKind != slotKind)
                ok = panel.TransferBetweenFurnaceSlots(slotKind, targetKind, dragAmount);
            CleanupDrag();
            return ok;
        }

        public void CancelExternalDrop()
        {
            if (ActiveDrag != this) return;
            CleanupDrag();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (ActiveDrag == this && isDragging && eventData != null)
            {
                DragGapSnapHandler[] handlers = FindObjectsByType<DragGapSnapHandler>(FindObjectsSortMode.None);
                foreach (DragGapSnapHandler handler in handlers)
                {
                    if (handler.TrySnapDrop(eventData))
                        break;
                }
            }

            // Any drop that did not hit a valid Inventory/Hotbar/Furnace slot cleanly returns the item to its Furnace slot.
            CleanupDrag();
        }

        private void OnDisable()
        {
            CleanupDrag();
        }

        private void CleanupDrag()
        {
            bool wasActive = ActiveDrag == this || isDragging;
            isDragging = false;
            dragItemId = 0;
            dragAmount = 0;

            if (ActiveDrag == this)
            {
                ActiveDrag = null;
                UIDragGhost.Hide();
            }

            if (wasActive && panel != null)
            {
                panel.SetSlotDragHiddenAmount(slotKind, 0);
            }
        }
    }
}
