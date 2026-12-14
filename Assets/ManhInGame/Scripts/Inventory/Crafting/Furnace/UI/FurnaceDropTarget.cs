using UnityEngine;
using UnityEngine.EventSystems;

namespace Nightfall.Crafting
{
    [DisallowMultipleComponent]
    public sealed class FurnaceDropTarget : MonoBehaviour, IDropHandler, IPointerDownHandler, IPointerClickHandler
    {
        public enum FurnaceInput { Ore, Fuel }
        [SerializeField] private FurnacePanelUI panel;
        [SerializeField] private FurnaceInput input;
        [SerializeField, Min(0)] private int quantityPerDrop = 0; // 0 = transfer the entire dragged stack.

        private bool suppressRightClick;

        public FurnaceInput InputKind => input;

        // Transfer a validated item from ManhInGame Inventory into the correct furnace input slot.
        // Always consumes the external drop event even when rejected so items never fall through to world-drop.
        public void OnDrop(PointerEventData eventData)
        {
            if (panel == null) return;

            if (FurnaceSlotDragSource.ActiveDrag != null)
            {
                FurnaceSlotKind targetKind = input == FurnaceInput.Ore ? FurnaceSlotKind.Ore : FurnaceSlotKind.Fuel;
                FurnaceSlotDragSource.ActiveDrag.DropOnFurnaceSlot(targetKind);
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

            if (eventData == null || eventData.pointerDrag == null) return;
            var drag = eventData.pointerDrag.GetComponent<DraggableItem>();
            if (drag == null || drag.sourceSlot == null || DraggableItem.ActiveDrag != drag) return;

            int index = drag.sourceSlot.SlotIndex;
            var inventory = InventoryManager.Instance;
            if (inventory == null || index < 0 || index >= inventory.Slots.Count)
            {
                drag.CompleteExternalDrop();
                return;
            }

            int available = Mathf.Min(drag.RemainingDragAmount, inventory.Slots[index].Amount);
            int amount = quantityPerDrop == 0 ? available : Mathf.Min(quantityPerDrop, available);
            if (amount > 0)
            {
                FurnaceSlotKind targetKind = input == FurnaceInput.Ore ? FurnaceSlotKind.Ore : FurnaceSlotKind.Fuel;
                panel.DropInventorySlotToFurnace(index, targetKind, amount);
            }

            // Always finalize the drag cleanly inside Furnace UI (rejected items remain untouched in their source slot).
            drag.CompleteExternalDrop();
        }

        // Right-click while dragging places exactly 1 item into Ore or Fuel and updates DragGhost live.
        public void OnPointerDown(PointerEventData eventData)
        {
            if (panel == null || eventData == null || eventData.button != PointerEventData.InputButton.Right)
                return;

            var furnaceDrag = FurnaceSlotDragSource.ActiveDrag;
            if (furnaceDrag != null && furnaceDrag.IsDragging && furnaceDrag.DragAmount > 0)
            {
                suppressRightClick = true;
                FurnaceSlotKind targetKind = input == FurnaceInput.Ore ? FurnaceSlotKind.Ore : FurnaceSlotKind.Fuel;
                furnaceDrag.TryPlaceOneOnFurnaceSlot(targetKind);
                return;
            }

            var drag = DraggableItem.ActiveDrag;
            if (drag == null || drag.sourceSlot == null || drag.RemainingDragAmount <= 0)
                return;

            suppressRightClick = true;
            int index = drag.sourceSlot.SlotIndex;
            bool ok = input == FurnaceInput.Ore
                ? panel.InsertOreFromSlot(index, 1)
                : panel.InsertFuelFromSlot(index, 1);
            if (ok)
                drag.NotifyExternalItemConsumed(1);
        }

        // Support depositing CursorSlot items (full stack on Left-Click, 1 item on Right-Click).
        public void OnPointerClick(PointerEventData eventData)
        {
            if (panel == null || eventData == null) return;

            if (eventData.button == PointerEventData.InputButton.Right && suppressRightClick)
            {
                suppressRightClick = false;
                return;
            }

            if (DraggableItem.ActiveDrag != null ||
                EquipmentSlotUI.ActiveEquipmentDrag != null ||
                FurnaceSlotDragSource.ActiveDrag != null ||
                GridCraftingDragSource.ActiveDrag != null)
                return;

            var inv = InventoryManager.Instance;
            if (inv == null || inv.CursorSlot.isEmpty()) return;

            if (eventData.button == PointerEventData.InputButton.Left)
            {
                if (input == FurnaceInput.Ore) panel.InsertOreFromCursor(int.MaxValue);
                else panel.InsertFuelFromCursor(int.MaxValue);
            }
            else if (eventData.button == PointerEventData.InputButton.Right)
            {
                if (input == FurnaceInput.Ore) panel.InsertOreFromCursor(1);
                else panel.InsertFuelFromCursor(1);
            }
        }
    }
}
