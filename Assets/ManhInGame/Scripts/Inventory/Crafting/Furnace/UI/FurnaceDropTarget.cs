using UnityEngine;
using UnityEngine.EventSystems;

namespace Nightfall.Crafting
{
    [DisallowMultipleComponent]
    public sealed class FurnaceDropTarget : MonoBehaviour, IDropHandler
    {
        public enum FurnaceInput { Ore, Fuel }
        [SerializeField] private FurnacePanelUI panel;
        [SerializeField] private FurnaceInput input;
        [SerializeField, Min(0)] private int quantityPerDrop = 0; // 0 = transfer the entire dragged stack.

        // Transfer a validated item from ManhInGame Inventory into the correct furnace input slot.
        public void OnDrop(PointerEventData eventData)
        {
            if (eventData.pointerDrag == null || panel == null) return;
            var drag = eventData.pointerDrag.GetComponent<DraggableItem>();
            if (drag == null || drag.sourceSlot == null || DraggableItem.ActiveDrag != drag) return;
            int index = drag.sourceSlot.SlotIndex;
            var inventory = InventoryManager.Instance;
            if (inventory == null || index < 0 || index >= inventory.Slots.Count) return;
            int amount = quantityPerDrop == 0 ? inventory.Slots[index].Amount : quantityPerDrop;
            bool success = input == FurnaceInput.Ore
                ? panel.InsertOreFromSlot(index, amount)
                : panel.InsertFuelFromSlot(index, amount);
            if (success) drag.CompleteExternalDrop();
        }
    }
}
