using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Put on the child Icon image of an ingredient or on ResultProductIcon.
/// Works with the EXISTING Inventory ItemSlot.OnDrop via a small bridge patch.
/// </summary>
[RequireComponent(typeof(Image))]
[RequireComponent(typeof(CanvasGroup))]
public sealed class GridCraftingDragSource : MonoBehaviour,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IInitializePotentialDragHandler
{
    private GridCraftingController controller;
    private int cellIndex;
    private bool isResult;
    private bool dragging;
    private int dragAmount;
    private Canvas canvas;
    private CanvasGroup canvasGroup;
    private GridCraftingUI ownerUi;

    public static GridCraftingDragSource ActiveDrag { get; private set; }
    public int CellIndex => cellIndex;
    public bool IsResult => isResult;
    public int DragAmount => dragAmount;

    public static int GetDisplayedCellAmount(int index, int actualAmount)
    {
        if (ActiveDrag != null && !ActiveDrag.isResult && ActiveDrag.dragging && ActiveDrag.cellIndex == index)
            return Mathf.Max(0, actualAmount - ActiveDrag.dragAmount);
        return actualAmount;
    }

    public static void CancelActiveDrag()
    {
        if (ActiveDrag != null)
            ActiveDrag.Cleanup();
    }

    public void Configure(GridCraftingController target, int index, bool result)
    {
        controller = target;
        cellIndex = index;
        isResult = result;
        GetComponent<Image>().raycastTarget = true;
    }

    private void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        canvas = GetComponentInParent<Canvas>();
        ownerUi = GetComponentInParent<GridCraftingUI>();
    }

    public void OnInitializePotentialDrag(PointerEventData eventData)
    {
        eventData.useDragThreshold = false;
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData == null || controller == null)
            return;

        bool isLeft = eventData.button == PointerEventData.InputButton.Left;
        bool isRight = eventData.button == PointerEventData.InputButton.Right;
        if (!isLeft && (!isRight || isResult))
            return;

        InventoryManager inv = InventoryManager.Instance;
        if (inv != null && !inv.CursorSlot.isEmpty())
            return;

        if (DraggableItem.ActiveDrag != null ||
            EquipmentSlotUI.ActiveEquipmentDrag != null ||
            Nightfall.Crafting.FurnaceSlotDragSource.ActiveDrag != null ||
            ActiveDrag != null)
            return;

        int availableAmount;
        if (isResult)
        {
            if (!controller.CanCraft(out _)) return;
            availableAmount = controller.MatchedRecipe.outputAmount;
        }
        else
        {
            GridIngredient cell = controller.GetCell(cellIndex);
            if (cell.itemId <= 0 || cell.amount <= 0) return;
            availableAmount = cell.amount;
        }

        var image = GetComponent<Image>();
        if (image.sprite == null || !image.enabled)
        {
            Debug.LogWarning($"[GridCraftingDragSource] Missing visible icon at {(isResult ? "Result" : $"Cell {cellIndex}")}", this);
            return;
        }

        if (canvas == null) canvas = GetComponentInParent<Canvas>();
        Canvas rootCanvas = canvas != null ? canvas.rootCanvas : null;
        if (rootCanvas == null) return;

        int amount = isResult ? availableAmount : (isRight ? 1 : availableAmount);
        RectTransform selfRect = transform as RectTransform;
        float scaleFactor = Mathf.Max(0.5f, rootCanvas.scaleFactor);
        Vector2 size = selfRect != null && selfRect.rect.width > 10f
            ? new Vector2(selfRect.rect.width * Mathf.Abs(selfRect.lossyScale.x), selfRect.rect.height * Mathf.Abs(selfRect.lossyScale.y))
            : new Vector2(76f, 76f) * scaleFactor;

        if (ownerUi == null) ownerUi = GetComponentInParent<GridCraftingUI>();
        UIDragGhost.Show(image.sprite, amount, eventData.position, size);
        ActiveDrag = this;
        dragging = true;
        dragAmount = amount;
        canvasGroup.blocksRaycasts = false;
        eventData.eligibleForClick = false;
        SyncSourceVisual();
        UpdateGhost(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (dragging && ActiveDrag == this) UpdateGhost(eventData);
    }

    private void UpdateGhost(PointerEventData eventData)
    {
        if (eventData != null)
            UIDragGhost.UpdatePosition(eventData.position);
    }

    public bool TryPlaceOneOnCell(int targetCell)
    {
        if (!dragging || ActiveDrag != this || isResult || controller == null || dragAmount <= 0)
            return false;

        // Right-clicking the originating crafting cell while dragging places 1 item back into that cell.
        if (targetCell == cellIndex)
        {
            GridIngredient current = controller.GetCell(cellIndex);
            if (current.itemId <= 0 || current.amount <= 0)
            {
                Cleanup();
                return false;
            }

            dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - 1), current.amount);
            UIDragGhost.UpdateAmount(dragAmount);
            if (dragAmount <= 0)
                Cleanup();
            else
                SyncSourceVisual();
            return true;
        }

        int moved = controller.TryMoveAmountBetweenCells(cellIndex, targetCell, 1);
        if (moved <= 0)
            return false;

        dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - moved), controller.GetCell(cellIndex).amount);
        UIDragGhost.UpdateAmount(dragAmount);
        if (dragAmount <= 0)
            Cleanup();
        else
            SyncSourceVisual();
        return true;
    }

    public bool TryPlaceOneOnInventory(int targetSlotIndex)
    {
        if (!dragging || ActiveDrag != this || isResult || controller == null || dragAmount <= 0)
            return false;

        int moved = controller.TryReturnCellAmountToInventory(cellIndex, targetSlotIndex, 1);
        if (moved <= 0)
            return false;

        dragAmount = Mathf.Min(Mathf.Max(0, dragAmount - moved), controller.GetCell(cellIndex).amount);
        UIDragGhost.UpdateAmount(dragAmount);
        if (dragAmount <= 0)
            Cleanup();
        else
            SyncSourceVisual();
        return true;
    }

    private void SyncSourceVisual()
    {
        if (!dragging || ActiveDrag != this || controller == null)
            return;

        if (isResult)
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.blocksRaycasts = false;
            }
            return;
        }

        GridIngredient cell = controller.GetCell(cellIndex);
        if (cell.itemId <= 0 || cell.amount <= 0)
        {
            Cleanup();
            return;
        }

        if (dragAmount > cell.amount)
        {
            dragAmount = cell.amount;
            UIDragGhost.UpdateAmount(dragAmount);
        }

        int shown = Mathf.Max(0, cell.amount - dragAmount);
        if (canvasGroup != null)
        {
            canvasGroup.alpha = shown <= 0 ? 0f : 1f;
            canvasGroup.blocksRaycasts = false;
        }

        ownerUi?.Refresh();
    }

    public bool DropOnInventory(int targetSlotIndex)
    {
        if (!dragging || controller == null) return false;
        bool success;
        if (isResult)
        {
            success = controller.TryTakeResultToInventory(targetSlotIndex, out string msg);
            if (!success) Debug.LogWarning("[GridCrafting] " + msg);
        }
        else
        {
            success = controller.TryReturnCellAmountToInventory(cellIndex, targetSlotIndex, dragAmount) > 0;
        }
        Cleanup();
        return success;
    }

    public void CancelExternalDrop()
    {
        if (ActiveDrag == this)
            Cleanup();
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (dragging && ActiveDrag == this && eventData != null)
        {
            DragGapSnapHandler[] handlers = FindObjectsByType<DragGapSnapHandler>(FindObjectsSortMode.None);
            foreach (DragGapSnapHandler handler in handlers)
            {
                if (handler.TrySnapDrop(eventData))
                    break;
            }
        }
        Cleanup();
    }
    private void OnDisable() => Cleanup();

    private void Cleanup()
    {
        bool wasActive = dragging || ActiveDrag == this;
        dragging = false;
        dragAmount = 0;
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.blocksRaycasts = true;
        }
        if (ActiveDrag == this)
        {
            ActiveDrag = null;
            UIDragGhost.Hide();
        }
        if (wasActive && ownerUi != null && ownerUi.isActiveAndEnabled)
            ownerUi.Refresh();
    }
}
