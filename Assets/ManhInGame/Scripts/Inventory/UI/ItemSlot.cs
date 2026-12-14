using UnityEngine;
using UnityEngine.EventSystems;

public class ItemSlot : MonoBehaviour, IDropHandler, IPointerClickHandler, IPointerDownHandler
{
    private bool suppressRightClick;
    public int SlotIndex { get; private set; }

    public void SetIndex(int index)
    {
        SlotIndex = index;
    }

    public void OnDrop(PointerEventData eventData)
    {
        if (eventData == null)
            return;

        Nightfall.Crafting.FurnaceSlotDragSource furnaceDrag =
            eventData.pointerDrag?.GetComponent<Nightfall.Crafting.FurnaceSlotDragSource>();
        if (furnaceDrag != null && Nightfall.Crafting.FurnaceSlotDragSource.ActiveDrag == furnaceDrag)
        {
            furnaceDrag.DropOnInventorySlot(SlotIndex);
            return;
        }

        EquipmentSlotUI equipDrag = eventData.pointerDrag?.GetComponent<EquipmentSlotUI>();
        if (equipDrag != null && EquipmentSlotUI.ActiveEquipmentDrag == equipDrag)
        {
            equipDrag.DropOnInventorySlot(SlotIndex);
            return;
        }

        GridCraftingDragSource craftingDrag =
            eventData.pointerDrag?.GetComponent<GridCraftingDragSource>();

        if (craftingDrag != null)
        {
            craftingDrag.DropOnInventory(SlotIndex);
            return;
        }

        DraggableItem draggedItem = eventData.pointerDrag?.GetComponent<DraggableItem>();
        if (draggedItem != null && draggedItem.sourceSlot != null)
        {
            draggedItem.CompleteDrop(SlotIndex);
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (InventoryManager.Instance == null ||
            EquipmentSlotUI.ActiveEquipmentDrag != null ||
            Nightfall.Crafting.FurnaceSlotDragSource.ActiveDrag != null ||
            GridCraftingDragSource.ActiveDrag != null)
            return;

        if (eventData.button == PointerEventData.InputButton.Right)
        {
            if (suppressRightClick)
            {
                suppressRightClick = false;
                return;
            }

            if (DraggableItem.ActiveDrag != null)
                return;
        }

        if (eventData.button == PointerEventData.InputButton.Right)
        {
            InventoryManager.Instance.HandleRightClick(SlotIndex);
        }
        else if (eventData.button == PointerEventData.InputButton.Left)
        {
            InventoryManager.Instance.HandleLeftClick(SlotIndex);
        }
    }


    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Right)
            return;

        DraggableItem drag = DraggableItem.ActiveDrag;
        if (drag != null)
        {
            // Không thực hiện HandleRightClick trong lúc đang kéo.
            suppressRightClick = true;

            bool success = drag.TryPlaceOneOnSlot(SlotIndex);
            if (success)
                Debug.Log($"[Inventory] Placed one item into slot {SlotIndex}");
            return;
        }

        GridCraftingDragSource craftDrag = GridCraftingDragSource.ActiveDrag;
        if (craftDrag != null && !craftDrag.IsResult)
        {
            suppressRightClick = true;
            craftDrag.TryPlaceOneOnInventory(SlotIndex);
            return;
        }

        Nightfall.Crafting.FurnaceSlotDragSource furnaceDrag = Nightfall.Crafting.FurnaceSlotDragSource.ActiveDrag;
        if (furnaceDrag != null && furnaceDrag.IsDragging)
        {
            suppressRightClick = true;
            furnaceDrag.TryPlaceOneOnInventorySlot(SlotIndex);
        }
    }

}
