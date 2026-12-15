using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

[RequireComponent(typeof(CanvasGroup))]
public class DraggableItem : MonoBehaviour,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler,
    IInitializePotentialDragHandler
{
    private Canvas canvas;
    private CanvasGroup canvasGroup;
    private ItemUI itemUI;
    private InventoryWorldDropHandler worldDropHandler;

    public static DraggableItem ActiveDrag { get; private set; }
    public ItemSlot sourceSlot { get; private set; }
    public int RemainingDragAmount => dragAmount;
    public GameObject DragGhostObject => ActiveDrag == this ? UIDragGhost.GhostObject : null;

    private int dragAmount;

    public static int GetDisplayedSlotAmount(int slotIndex, int actualAmount)
    {
        if (ActiveDrag != null && ActiveDrag.sourceSlot != null && ActiveDrag.sourceSlot.SlotIndex == slotIndex)
            return Mathf.Max(0, actualAmount - ActiveDrag.dragAmount);
        return actualAmount;
    }

    public static void SyncActiveSourceVisual()
    {
        if (ActiveDrag != null)
            ActiveDrag.SyncSourceVisual();
    }

    private void Awake()
    {
        canvas = GetComponentInParent<Canvas>();
        canvasGroup = GetComponent<CanvasGroup>();
        itemUI = GetComponentInParent<ItemUI>();
        worldDropHandler = GetComponentInParent<InventoryWorldDropHandler>();
    }

    public static void CancelActiveDrag()
    {
        if (ActiveDrag != null)
            ActiveDrag.CompleteExternalDrop();
    }

    // Start dragging immediately without Unity's default movement threshold
    public void OnInitializePotentialDrag(PointerEventData eventData)
    {
        eventData.useDragThreshold = false;
    }

    // Begin a left-button (full stack) or right-button (single item) drag when the source Slot contains an Item
    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData == null)
            return;

        bool isLeft = eventData.button == PointerEventData.InputButton.Left;
        bool isRight = eventData.button == PointerEventData.InputButton.Right;
        if (!isLeft && !isRight)
            return;

        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null || !inventory.CursorSlot.isEmpty() ||
            ActiveDrag != null ||
            EquipmentSlotUI.ActiveEquipmentDrag != null ||
            Nightfall.Crafting.FurnaceSlotDragSource.ActiveDrag != null ||
            GridCraftingDragSource.ActiveDrag != null)
            return;

        ItemSlot candidate = GetComponentInParent<ItemSlot>();
        if (candidate == null || candidate.SlotIndex < 0 || candidate.SlotIndex >= inventory.Slots.Count)
            return;

        InventorySlotData data = inventory.Slots[candidate.SlotIndex];
        if (data == null || data.isEmpty() || data.Amount <= 0)
            return;

        if (canvas == null) canvas = GetComponentInParent<Canvas>();
        if (itemUI == null) itemUI = GetComponentInParent<ItemUI>();
        if (canvas == null) return;

        sourceSlot = candidate;
        dragAmount = isRight ? 1 : data.Amount;
        worldDropHandler = GetComponentInParent<InventoryWorldDropHandler>();
        if (worldDropHandler == null) worldDropHandler = FindFirstObjectByType<InventoryWorldDropHandler>();

        GameObject createdGhost = CreateDragGhost(data, eventData.position);
        if (createdGhost == null)
        {
            sourceSlot = null;
            dragAmount = 0;
            return;
        }

        ActiveDrag = this;
        canvasGroup.blocksRaycasts = false;
        eventData.eligibleForClick = false;
        SyncSourceVisual();
        UpdateGhostAmount();
        UpdateGhostPosition(eventData);
    }

    // Follow the pointer while an active drag is in progress
    public void OnDrag(PointerEventData eventData)
    {
        if (ActiveDrag == this)
        {
            UpdateGhostPosition(eventData);
        }
    }

    // Try a world drop only if no Slot, Furnace, Equipment, or Crafting handler already completed the drag
    public void OnEndDrag(PointerEventData eventData)
    {
        // Try snapping a drop to a nearby slot inside a UI grid.
        if (ActiveDrag == this && sourceSlot != null)
        {
            DragGapSnapHandler[] handlers =
                FindObjectsByType<DragGapSnapHandler>(
                    FindObjectsSortMode.None);

            foreach (DragGapSnapHandler handler in handlers)
            {
                if (handler.TrySnapDrop(eventData))
                    break;
            }
        }

        if (ActiveDrag == this && sourceSlot != null && dragAmount > 0 &&
            eventData.button == PointerEventData.InputButton.Left && worldDropHandler != null)
        {
            worldDropHandler.TryDropOutsideUI(
                sourceSlot.SlotIndex,
                dragAmount,
                eventData.position,
                eventData.pressEventCamera);
        }

        CleanupDrag();
        sourceSlot = null;
        dragAmount = 0;
    }

    // Move the shared ghost using screen coordinates converted into the top-level overlay Canvas
    private void UpdateGhostPosition(PointerEventData eventData)
    {
        if (ActiveDrag != this || eventData == null)
            return;

        UIDragGhost.UpdatePosition(eventData.position);
    }

    // Spawn the shared DragGhost using the unified UIDragGhost overlay with exact Durability bar
    private GameObject CreateDragGhost(InventorySlotData sourceData, Vector2 screenPosition)
    {
        RectTransform selfRect = transform as RectTransform;
        float scaleFactor = canvas != null && canvas.rootCanvas != null ? Mathf.Max(0.5f, canvas.rootCanvas.scaleFactor) : 1f;
        Vector2 baseSize = selfRect != null && selfRect.rect.width > 10f
            ? new Vector2(selfRect.rect.width * Mathf.Abs(selfRect.lossyScale.x), selfRect.rect.height * Mathf.Abs(selfRect.lossyScale.y))
            : new Vector2(76f, 76f) * scaleFactor;

        int maxDur = 0;
        int curDur = 0;
        if (sourceData != null)
        {
            maxDur = sourceData.MaxDurability;
            curDur = sourceData.CurrentDurability;
            if (maxDur <= 0 && InventoryManager.Instance != null)
            {
                ItemData itemDef = InventoryManager.Instance.GetItemData(sourceData.ItemId);
                maxDur = ItemGameplayRules.GetMaxDurability(itemDef);
                curDur = maxDur;
            }
        }

        return UIDragGhost.ShowFromIconObject(gameObject, dragAmount, screenPosition, baseSize, curDur, maxDur);
    }

    // Refresh the AmountText inside the shared DragGhost
    public void UpdateGhostAmount()
    {
        if (ActiveDrag != this)
            return;

        UIDragGhost.UpdateAmount(dragAmount);
    }

    // Complete the existing full-stack Slot transfer without changing Inventory transfer rules
    public void CompleteDrop(int targetSlotIndex)
    {
        if (ActiveDrag != this || sourceSlot == null || dragAmount <= 0)
            return;

        int sourceIndex = sourceSlot.SlotIndex;
        int amount = dragAmount;
        CleanupDrag();
        sourceSlot = null;
        dragAmount = 0;

        InventoryManager inventory = InventoryManager.Instance;
        if (inventory != null)
            inventory.MoveItemAmount(sourceIndex, targetSlotIndex, amount);
    }

    // Finish a successful or safely absorbed external workstation transfer without triggering a world drop.
    public void CompleteExternalDrop()
    {
        if (ActiveDrag != this) return;
        CleanupDrag();
        sourceSlot = null;
        dragAmount = 0;
    }

    // Decrement remaining drag amount when an external panel (e.g. Furnace) consumes items via right-click mid-drag.
    public void NotifyExternalItemConsumed(int consumed)
    {
        if (ActiveDrag != this || sourceSlot == null || consumed <= 0) return;
        InventoryManager inventory = InventoryManager.Instance;
        int remainingInSlot = (inventory != null && sourceSlot.SlotIndex >= 0 && sourceSlot.SlotIndex < inventory.Slots.Count)
            ? inventory.Slots[sourceSlot.SlotIndex].Amount
            : 0;
        dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - consumed), remainingInSlot);
        UpdateGhostAmount();
        if (dragAmount <= 0)
            CompleteExternalDrop();
        else
            SyncSourceVisual();
    }

    // Transfer exactly one Item into an empty Slot, a compatible stack, or place 1 back into the source Slot.
    public bool TryPlaceOneOnSlot(int targetSlotIndex)
    {
        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null || sourceSlot == null || ActiveDrag != this ||
            dragAmount <= 0 || !inventory.CursorSlot.isEmpty())
            return false;

        int sourceIndex = sourceSlot.SlotIndex;
        if (sourceIndex < 0 || sourceIndex >= inventory.Slots.Count ||
            targetSlotIndex < 0 || targetSlotIndex >= inventory.Slots.Count)
            return false;

        InventorySlotData source = inventory.Slots[sourceIndex];
        if (source == null || source.isEmpty() || source.Amount <= 0)
            return false;

        // Placing 1 item back into the originating slot while dragging:
        // Source slot still owns the full pending stack in InventoryManager, so reducing dragAmount
        // leaves 1 more item in the source slot without mutating network/inventory state prematurely.
        // If the remaining dragged stack is later dropped on an invalid UI spot, CleanupDrag()
        // merges everything back cleanly into sourceIndex with zero item loss or duplication.
        if (sourceIndex == targetSlotIndex)
        {
            dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - 1), source.Amount);
            UpdateGhostAmount();
            if (dragAmount <= 0)
                CompleteExternalDrop();
            else
                SyncSourceVisual();
            return true;
        }

        InventorySlotData target = inventory.Slots[targetSlotIndex];
        if (target == null)
            return false;

        if (!target.isEmpty() &&
            (target.ItemId != source.ItemId || target.Amount >= target.MaxStack))
            return false;

        if (!inventory.MoveItemAmount(sourceIndex, targetSlotIndex, 1))
            return false;

        dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - 1), inventory.Slots[sourceIndex].Amount);
        UpdateGhostAmount();
        if (dragAmount <= 0)
            CompleteExternalDrop();
        else
            SyncSourceVisual();
        return true;
    }

    // Transfer exactly one Item from Inventory or Hotbar to the selected Crafting Cell
    public bool TryPlaceOneOnCraftCell(GridCraftingController controller, int gridIndex)
    {
        InventoryManager inventory = InventoryManager.Instance;
        if (controller == null || inventory == null || sourceSlot == null ||
            ActiveDrag != this || dragAmount <= 0 || !inventory.CursorSlot.isEmpty())
            return false;

        int sourceIndex = sourceSlot.SlotIndex;
        if (sourceIndex < 0 || sourceIndex >= inventory.Slots.Count)
            return false;

        InventorySlotData source = inventory.Slots[sourceIndex];
        if (source == null || source.isEmpty())
            return false;

        int transferred = controller.TryMoveAmountFromInventory(sourceIndex, gridIndex, 1);
        if (transferred != 1)
            return false;

        dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - 1), inventory.Slots[sourceIndex].Amount);
        UpdateGhostAmount();
        if (dragAmount <= 0)
            CompleteExternalDrop();
        else
            SyncSourceVisual();
        return true;
    }

    // Keep source slot visual strictly synchronized with (actualSlotAmount - dragAmount) during an active drag.
    private void SyncSourceVisual()
    {
        if (ActiveDrag != this || sourceSlot == null)
            return;

        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null || sourceSlot.SlotIndex < 0 || sourceSlot.SlotIndex >= inventory.Slots.Count)
        {
            CompleteExternalDrop();
            return;
        }

        InventorySlotData slot = inventory.Slots[sourceSlot.SlotIndex];
        if (slot == null || slot.isEmpty() || slot.Amount <= 0)
        {
            CompleteExternalDrop();
            return;
        }

        if (dragAmount > slot.Amount)
        {
            dragAmount = slot.Amount;
            UpdateGhostAmount();
        }

        int shownInSource = Mathf.Max(0, slot.Amount - dragAmount);
        bool hideSource = shownInSource <= 0;

        if (canvasGroup != null)
        {
            canvasGroup.alpha = hideSource ? 0f : 1f;
            canvasGroup.blocksRaycasts = false;
        }

        if (itemUI != null)
        {
            itemUI.SetDragHidden(hideSource);
            if (!hideSource)
                itemUI.SetAmount(shownInSource);
        }
    }

    // Restore the original Icon, exact stack count & Durability bar and remove its ghost without affecting Inventory data
    private void CleanupDrag()
    {
        ItemSlot restoredSlot = sourceSlot;

        if (ActiveDrag == this)
        {
            ActiveDrag = null;
            UIDragGhost.Hide();
        }

        if (canvasGroup != null)
        {
            canvasGroup.blocksRaycasts = true;
            canvasGroup.alpha = 1f;
        }

        if (itemUI != null)
        {
            itemUI.SetDragHidden(false);
            InventoryManager inventory = InventoryManager.Instance;
            if (inventory != null && restoredSlot != null &&
                restoredSlot.SlotIndex >= 0 && restoredSlot.SlotIndex < inventory.Slots.Count)
            {
                InventorySlotData slot = inventory.Slots[restoredSlot.SlotIndex];
                if (slot == null || slot.isEmpty() || slot.Amount <= 0)
                {
                    itemUI.ClearItem();
                }
                else
                {
                    ItemData itemData = inventory.GetItemData(slot.ItemId);
                    if (itemData != null)
                        itemUI.SetItem(itemData, slot.Amount, slot.CurrentDurability, slot.MaxDurability);
                    else
                        itemUI.SetAmount(slot.Amount);
                }
            }
        }
    }

    private void OnDisable()
    {
        CleanupDrag();
        sourceSlot = null;
        dragAmount = 0;
    }
}
