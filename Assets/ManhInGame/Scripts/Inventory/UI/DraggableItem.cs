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
    private GameObject dragOverlayRoot;
    private GameObject dragGhost;
    private RectTransform dragGhostRect;
    private InventoryWorldDropHandler worldDropHandler;

    public static DraggableItem ActiveDrag { get; private set; }
    public ItemSlot sourceSlot { get; private set; }
    public int RemainingDragAmount => dragAmount;
    public GameObject DragGhostObject => dragGhost;

    private int dragAmount;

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

    // Begin a left-button drag only when the source Slot contains an Item
    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left)
            return;

        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null || !inventory.CursorSlot.isEmpty() || ActiveDrag != null || EquipmentSlotUI.ActiveEquipmentDrag != null)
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
        dragAmount = data.Amount;
        worldDropHandler = GetComponentInParent<InventoryWorldDropHandler>();
        if (worldDropHandler == null) worldDropHandler = FindFirstObjectByType<InventoryWorldDropHandler>();

        CreateDragGhost(data);
        if (dragGhost == null)
        {
            sourceSlot = null;
            dragAmount = 0;
            return;
        }

        ActiveDrag = this;
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;
        itemUI?.SetDragHidden(true);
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

    // Move the ghost using screen coordinates converted into the top-level overlay Canvas
    private void UpdateGhostPosition(PointerEventData eventData)
    {
        if (dragGhostRect == null || dragOverlayRoot == null)
            return;

        RectTransform overlayRect = dragOverlayRoot.transform as RectTransform;
        if (overlayRect != null &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                overlayRect, eventData.position, null, out Vector2 localPoint))
        {
            dragGhostRect.anchoredPosition = localPoint;
        }
    }

    // Clone ItemIcon into a dedicated top-level ScreenSpaceOverlay Canvas with exact Durability bar
    private void CreateDragGhost(InventorySlotData sourceData)
    {
        dragOverlayRoot = new GameObject("DragGhostOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        var overlay = dragOverlayRoot.GetComponent<Canvas>();
        overlay.renderMode = RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder = 32767;
        var overlayGroup = dragOverlayRoot.GetComponent<CanvasGroup>();
        overlayGroup.blocksRaycasts = false;
        overlayGroup.interactable = false;

        dragGhost = Instantiate(gameObject, dragOverlayRoot.transform);
        dragGhost.name = "DragGhost";
        dragGhostRect = dragGhost.GetComponent<RectTransform>();
        dragGhostRect.anchorMin = dragGhostRect.anchorMax = new Vector2(0.5f, 0.5f);
        dragGhostRect.pivot = new Vector2(0.5f, 0.5f);

        // Match visual screen-space size of the dragged icon regardless of parent panel scaling.
        RectTransform selfRect = transform as RectTransform;
        float scaleFactor = canvas != null && canvas.rootCanvas != null ? Mathf.Max(0.5f, canvas.rootCanvas.scaleFactor) : 1f;
        Vector2 baseSize = selfRect != null && selfRect.rect.width > 10f
            ? new Vector2(selfRect.rect.width * Mathf.Abs(selfRect.lossyScale.x), selfRect.rect.height * Mathf.Abs(selfRect.lossyScale.y))
            : new Vector2(76f, 76f) * scaleFactor;
        dragGhostRect.sizeDelta = new Vector2(Mathf.Clamp(baseSize.x, 48f, 128f), Mathf.Clamp(baseSize.y, 48f, 128f));
        dragGhostRect.localScale = Vector3.one;
        dragGhost.transform.SetAsLastSibling();

        DraggableItem ghostDraggable = dragGhost.GetComponent<DraggableItem>();
        if (ghostDraggable != null)
        {
            ghostDraggable.enabled = false;
            if (Application.isPlaying) Destroy(ghostDraggable);
            else DestroyImmediate(ghostDraggable);
        }

        CanvasGroup ghostGroup = dragGhost.GetComponent<CanvasGroup>();
        if (ghostGroup != null)
        {
            ghostGroup.alpha = 1f;
            ghostGroup.interactable = false;
            ghostGroup.blocksRaycasts = false;
        }

        // Render exact Durability bar on DragGhost when dragging durable tools/weapons/armor.
        if (sourceData != null)
        {
            int maxDur = sourceData.MaxDurability;
            int curDur = sourceData.CurrentDurability;
            if (maxDur <= 0 && InventoryManager.Instance != null)
            {
                ItemData itemDef = InventoryManager.Instance.GetItemData(sourceData.ItemId);
                maxDur = ItemGameplayRules.GetMaxDurability(itemDef);
                curDur = maxDur;
            }
            if (maxDur > 0)
            {
                ItemUI.CreateOrUpdateDurabilityBar(dragGhostRect, curDur, maxDur, 6f);
            }
        }

        foreach (UnityEngine.UI.Graphic graphic in dragGhost.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
            graphic.raycastTarget = false;
    }

    // Refresh the AmountText that lives inside the cloned ItemIcon instead of searching for ItemUI
    public void UpdateGhostAmount()
    {
        if (dragGhost == null)
            return;

        TMP_Text amountLabel = dragGhost.GetComponentInChildren<TMP_Text>(true);
        if (amountLabel != null)
            amountLabel.text = dragAmount > 1 ? dragAmount.ToString() : string.Empty;

        if (dragAmount <= 0)
            dragGhost.SetActive(false);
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
    }

    // Transfer exactly one Item into an empty Slot or a compatible stack
    public bool TryPlaceOneOnSlot(int targetSlotIndex)
    {
        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null || sourceSlot == null || ActiveDrag != this ||
            dragAmount <= 0 || !inventory.CursorSlot.isEmpty())
            return false;

        int sourceIndex = sourceSlot.SlotIndex;
        if (sourceIndex < 0 || sourceIndex >= inventory.Slots.Count ||
            targetSlotIndex < 0 || targetSlotIndex >= inventory.Slots.Count ||
            sourceIndex == targetSlotIndex)
            return false;

        InventorySlotData source = inventory.Slots[sourceIndex];
        InventorySlotData target = inventory.Slots[targetSlotIndex];
        if (source == null || target == null || source.isEmpty() || source.Amount <= 0)
            return false;

        if (!target.isEmpty() &&
            (target.ItemId != source.ItemId || target.Amount >= target.MaxStack))
            return false;

        if (!inventory.MoveItemAmount(sourceIndex, targetSlotIndex, 1))
            return false;

        dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - 1), inventory.Slots[sourceIndex].Amount);
        UpdateGhostAmount();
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
        return true;
    }

    // Restore the original Icon & Durability bar and remove its ghost without affecting Inventory data
    private void CleanupDrag()
    {
        if (canvasGroup != null)
        {
            canvasGroup.blocksRaycasts = true;
            canvasGroup.alpha = 1f;
        }

        itemUI?.SetDragHidden(false);

        if (ActiveDrag == this)
            ActiveDrag = null;

        if (dragOverlayRoot != null)
        {
            dragOverlayRoot.SetActive(false);
            if (Application.isPlaying) Destroy(dragOverlayRoot);
            else DestroyImmediate(dragOverlayRoot);
        }
        else if (dragGhost != null)
        {
            dragGhost.SetActive(false);
            if (Application.isPlaying) Destroy(dragGhost);
            else DestroyImmediate(dragGhost);
        }

        dragOverlayRoot = null;
        dragGhost = null;
        dragGhostRect = null;
    }

    private void OnDisable()
    {
        CleanupDrag();
        sourceSlot = null;
        dragAmount = 0;
    }
}
