using UnityEngine;
using UnityEngine.EventSystems;

namespace Nightfall.Crafting
{
    [DisallowMultipleComponent]
    public sealed class FurnaceOutputClick : MonoBehaviour, IPointerClickHandler, IPointerDownHandler, IDropHandler
    {
        [SerializeField] private FurnacePanelUI panel;

        // Right-click on the Output slot while dragging from Output places 1 item back into Output.
        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData == null || eventData.button != PointerEventData.InputButton.Right || panel == null)
                return;

            var furnaceDrag = FurnaceSlotDragSource.ActiveDrag;
            if (furnaceDrag != null && furnaceDrag.IsDragging && furnaceDrag.SlotKind == FurnaceSlotKind.Output)
            {
                furnaceDrag.TryPlaceOneOnFurnaceSlot(FurnaceSlotKind.Output);
            }
        }

        // Collect completed products on a left click; empty output, active drag, or full inventory remains unchanged.
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData == null || eventData.button != PointerEventData.InputButton.Left || panel == null)
                return;
            if (DraggableItem.ActiveDrag != null ||
                EquipmentSlotUI.ActiveEquipmentDrag != null ||
                FurnaceSlotDragSource.ActiveDrag != null ||
                GridCraftingDragSource.ActiveDrag != null)
                return;
            if (InventoryManager.Instance != null && !InventoryManager.Instance.CursorSlot.isEmpty())
                return;
            panel.TakeAllOutput();
        }

        // Safely absorb invalid drops on Output slot so items return to their source slot instead of dropping to world.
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
    }
}
