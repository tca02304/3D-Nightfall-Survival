using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public sealed class EquipmentSlotUI : MonoBehaviour, IDropHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IInitializePotentialDragHandler
{
    [SerializeField] private ArmorSlot slot;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text placeholder;
    [SerializeField, Min(16)] private float dragGhostSize = 80f;

    private PlayerEquipment owner;
    private RectTransform ghost;
    private Canvas dragCanvas;
    private GameObject ghostRoot;
    private int dragId;
    private bool isDraggingThisSlot;
    private string defaultPlaceholderLabel;

    public static EquipmentSlotUI ActiveEquipmentDrag { get; private set; }
    public ArmorSlot Slot => slot;
    public bool IsDraggingThisSlot => isDraggingThisSlot;
    public Image IconImage => icon;
    public GameObject GhostRoot => ghostRoot;

    public void Configure(ArmorSlot value) { slot = value; }

    public static void CancelActiveDrag()
    {
        if (ActiveEquipmentDrag != null)
            ActiveEquipmentDrag.CancelDrag();
    }

    private void Awake()
    {
        CacheChildRefs();
    }

    private void OnEnable()
    {
        EnsureRaycast();
        Bind();
    }

    private void CacheChildRefs()
    {
        if (icon == null)
        {
            var child = transform.Find("ItemIcon");
            if (child != null) icon = child.GetComponent<Image>();
        }
        if (placeholder == null)
        {
            var child = transform.Find("PlaceholderText");
            if (child != null) placeholder = child.GetComponent<TMP_Text>();
        }
        if (string.IsNullOrEmpty(defaultPlaceholderLabel) && placeholder != null && !string.IsNullOrWhiteSpace(placeholder.text))
            defaultPlaceholderLabel = placeholder.text;
    }

    private void EnsureRaycast()
    {
        var image = GetComponent<Graphic>();
        if (image == null)
        {
            image = gameObject.AddComponent<Image>();
            image.color = Color.clear;
        }
        image.raycastTarget = true;
        foreach (var graphic in GetComponentsInChildren<Graphic>(true))
            if (graphic != image) graphic.raycastTarget = false;
    }

    private void Update()
    {
        if (owner == null) Bind();
    }

    private void OnDisable()
    {
        CancelDrag();
        if (owner != null) owner.Changed -= Render;
        owner = null;
    }

    private void Bind()
    {
        if (owner != null) return;
        CacheChildRefs();
        owner = FindFirstObjectByType<PlayerEquipment>();
        if (icon == null)
        {
            var go = new GameObject("ItemIcon", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(6, 6);
            rect.offsetMax = new Vector2(-6, -6);
            icon = go.GetComponent<Image>();
            icon.raycastTarget = false;
        }
        if (owner != null)
        {
            owner.Changed += Render;
            Render();
        }
    }

    public void Render()
    {
        var d = owner == null ? null : owner.GetDefinition(slot);
        bool showItem = !isDraggingThisSlot && d != null;
        string emptyLabel = !string.IsNullOrEmpty(defaultPlaceholderLabel) ? defaultPlaceholderLabel : slot.ToString();

        if (icon != null)
        {
            icon.sprite = showItem ? d.Icon : null;
            bool hasSprite = showItem && d.Icon != null;
            icon.gameObject.SetActive(hasSprite);
            icon.enabled = hasSprite;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
        }

        if (placeholder != null)
        {
            bool showPlaceholder = !showItem || d.Icon == null;
            placeholder.gameObject.SetActive(showPlaceholder);
            placeholder.text = showItem ? d.DisplayName : emptyLabel;
            placeholder.raycastTarget = false;
        }

        // Sync durability bar on the equipment slot itself (hidden while actively dragging out).
        var selfRt = transform as RectTransform;
        if (selfRt != null)
        {
            if (showItem && owner != null)
            {
                owner.GetDurability(slot, out int curDur, out int maxDur);
                ItemUI.CreateOrUpdateDurabilityBar(selfRt, curDur, maxDur, 5f);
            }
            else
            {
                ItemUI.CreateOrUpdateDurabilityBar(selfRt, 0, 0, 5f);
            }
        }
    }

    public void OnDrop(PointerEventData data)
    {
        if (ActiveEquipmentDrag != null)
        {
            // Dropping armor onto another equipment slot safely cancels without world-drop.
            ActiveEquipmentDrag.CancelExternalDrop();
            return;
        }

        var drag = data != null && data.pointerDrag != null ? data.pointerDrag.GetComponent<DraggableItem>() : null;
        if (owner == null || drag == null || drag.sourceSlot == null || DraggableItem.ActiveDrag != drag) return;
        // A rejected drop must not fall through to the inventory/world drop logic.
        int index = drag.sourceSlot.SlotIndex;
        owner.TryEquipFromInventory(index, slot);
        drag.CompleteExternalDrop();
    }

    public void OnPointerClick(PointerEventData data)
    {
        if (owner == null || DraggableItem.ActiveDrag != null || ActiveEquipmentDrag != null) return;
        if (data.button == PointerEventData.InputButton.Right) owner.TryUnequipToInventory(slot);
        else if (data.button == PointerEventData.InputButton.Left && InventoryManager.Instance != null && !InventoryManager.Instance.CursorSlot.isEmpty()) owner.TryUseCursor(slot);
    }

    public void OnInitializePotentialDrag(PointerEventData data) { data.useDragThreshold = false; }

    public void OnBeginDrag(PointerEventData data)
    {
        if (data == null || data.button != PointerEventData.InputButton.Left ||
            owner == null || ActiveEquipmentDrag != null || DraggableItem.ActiveDrag != null ||
            InventoryManager.Instance == null || !InventoryManager.Instance.CursorSlot.isEmpty())
            return;

        var d = owner.GetDefinition(slot);
        var canvas = GetComponentInParent<Canvas>();
        if (d == null || canvas == null) return;

        dragCanvas = canvas.rootCanvas;
        dragId = d.ItemId;

        // Independent overlay: no parent mask, CanvasGroup, nested sorting or layout can hide the ghost.
        ghostRoot = new GameObject("EquipmentDragOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        var overlay = ghostRoot.GetComponent<Canvas>();
        overlay.renderMode = RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder = 32767;
        var group = ghostRoot.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        var go = new GameObject("EquipmentDragGhost", typeof(RectTransform), typeof(Image));
        ghost = go.GetComponent<RectTransform>();
        ghost.SetParent(ghostRoot.transform, false);
        ghost.anchorMin = ghost.anchorMax = new Vector2(.5f, .5f);
        ghost.pivot = new Vector2(.5f, .5f);
        ghost.sizeDelta = Vector2.one * dragGhostSize * Mathf.Max(.5f, dragCanvas.scaleFactor);

        var img = go.GetComponent<Image>();
        img.color = Color.white;
        img.sprite = d.Icon;
        img.preserveAspect = true;
        img.raycastTarget = false;
        if (d.Icon == null)
        {
            img.color = Color.clear;
            var label = new GameObject("Name", typeof(RectTransform), typeof(TextMeshProUGUI));
            var rect = (RectTransform)label.transform;
            rect.SetParent(ghost, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var text = label.GetComponent<TextMeshProUGUI>();
            text.text = d.DisplayName;
            text.fontSize = 14;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
        }

        // Display Durability bar on EquipmentDragGhost if this armor has durability.
        owner.GetDurability(slot, out int curDur, out int maxDur);
        if (maxDur > 0)
            ItemUI.CreateOrUpdateDurabilityBar(ghost, curDur, maxDur, 6f);

        Canvas.ForceUpdateCanvases();
        ActiveEquipmentDrag = this;
        isDraggingThisSlot = true;
        // Hide the source Equipment slot icon visually while keeping PlayerEquipment data intact until drop succeeds.
        Render();

        data.eligibleForClick = false;
        OnDrag(data);
    }

    public void OnDrag(PointerEventData data)
    {
        if (ActiveEquipmentDrag != this || ghost == null || data == null) return;
        if (ghostRoot != null && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)ghostRoot.transform, data.position, null, out var p))
            ghost.anchoredPosition = p;
    }

    public void DropOnInventorySlot(int index)
    {
        if (ActiveEquipmentDrag != this) return;
        if (owner != null) owner.TryMoveToInventorySlot(slot, index, dragId);
        CancelDrag();
    }

    public void CancelExternalDrop()
    {
        if (ActiveEquipmentDrag != this) return;
        CancelDrag();
    }

    public void OnEndDrag(PointerEventData data)
    {
        if (ActiveEquipmentDrag != this) return;

        // 1. Try grid-gap snap first in case pointer landed in the thin gap between Inventory/Hotbar slots.
        if (data != null)
        {
            var snapHandlers = FindObjectsByType<DragGapSnapHandler>(FindObjectsSortMode.None);
            foreach (var snap in snapHandlers)
            {
                if (snap.TrySnapDrop(data))
                    break;
            }
        }

        // If ItemSlot.OnDrop already handled and cleared ActiveEquipmentDrag, stop here.
        if (ActiveEquipmentDrag != this) return;

        // 2. Fallback raycast lookup for Inventory or Hotbar slot.
        var target = data != null ? data.pointerCurrentRaycast.gameObject : null;
        var invSlot = target == null ? null : target.GetComponentInParent<ItemSlot>();
        if (invSlot != null && owner != null)
        {
            owner.TryMoveToInventorySlot(slot, invSlot.SlotIndex, dragId);
        }
        else if (owner != null && data != null && !IsEquipmentTarget(target))
        {
            var handler = GetComponentInParent<InventoryWorldDropHandler>();
            if (handler == null) handler = FindFirstObjectByType<InventoryWorldDropHandler>();
            if (handler != null) handler.TryDropEquipment(owner, slot, dragId, data.position, data.pressEventCamera);
        }

        // 3. Always clean up ghost and restore source slot visuals cleanly (re-showing original item if drop failed).
        CancelDrag();
    }

    private static bool IsEquipmentTarget(GameObject target)
    {
        for (var t = target != null ? target.transform : null; t != null; t = t.parent)
            if (t.GetComponent<EquipmentSlotUI>() != null || t.name.Trim().StartsWith("EquipSlot", System.StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private void CancelDrag()
    {
        bool wasDragging = isDraggingThisSlot || ActiveEquipmentDrag == this;
        if (ActiveEquipmentDrag == this) ActiveEquipmentDrag = null;
        isDraggingThisSlot = false;
        if (ghostRoot != null)
        {
            ghostRoot.SetActive(false);
            if (Application.isPlaying) Destroy(ghostRoot);
            else DestroyImmediate(ghostRoot);
        }
        ghostRoot = null;
        ghost = null;
        dragId = 0;

        if (wasDragging)
            Render();
    }
}
