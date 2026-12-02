using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public sealed class EquipmentSlotUI : MonoBehaviour, IDropHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [SerializeField] private ArmorSlot slot;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text placeholder;
    private PlayerEquipment owner;
    private RectTransform ghost;
    private Canvas dragCanvas;
    private int dragId;
    public static EquipmentSlotUI ActiveEquipmentDrag { get; private set; }
    public void Configure(ArmorSlot value) { slot = value; }
    private void OnEnable() { Bind(); }
    private void Update() { if (owner == null) Bind(); }
    private void OnDisable() { CancelDrag(); if (owner != null) owner.Changed -= Render; owner = null; }
    private void Bind()
    {
        if (owner != null) return;
        owner = FindFirstObjectByType<PlayerEquipment>();
        if (icon == null) { var child = transform.Find("ItemIcon"); if (child != null) icon = child.GetComponent<Image>(); }
        if (placeholder == null) { var child = transform.Find("PlaceholderText"); if (child != null) placeholder = child.GetComponent<TMP_Text>(); }
        if (owner != null) { owner.Changed += Render; Render(); }
    }
    private void Render()
    {
        var d = owner == null ? null : owner.GetDefinition(slot);
        if (icon != null) { icon.sprite = d == null ? null : d.Icon; icon.gameObject.SetActive(icon.sprite != null); icon.enabled = icon.sprite != null; icon.preserveAspect = true; icon.raycastTarget = false; }
        if (placeholder != null) { placeholder.gameObject.SetActive(d == null || d.Icon == null); placeholder.text = d == null ? slot.ToString() : d.DisplayName; placeholder.raycastTarget = false; }
    }
    public void OnDrop(PointerEventData data)
    {
        var drag = data.pointerDrag != null ? data.pointerDrag.GetComponent<DraggableItem>() : null;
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
    public void OnBeginDrag(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left || owner == null || ActiveEquipmentDrag != null || DraggableItem.ActiveDrag != null || InventoryManager.Instance == null || !InventoryManager.Instance.CursorSlot.isEmpty()) return;
        var d = owner.GetDefinition(slot); var canvas = GetComponentInParent<Canvas>();
        if (d == null || canvas == null) return;
        dragCanvas = canvas.rootCanvas; dragId = d.ItemId;
        var go = new GameObject("EquipmentDragGhost", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        ghost = go.GetComponent<RectTransform>(); ghost.SetParent(dragCanvas.transform, false); ghost.SetAsLastSibling();
        ghost.sizeDelta = new Vector2(48, 48); ghost.anchorMin = ghost.anchorMax = new Vector2(.5f, .5f);
        var img = go.GetComponent<Image>(); img.sprite = d.Icon; img.preserveAspect = true; img.raycastTarget = false;
        go.GetComponent<CanvasGroup>().blocksRaycasts = false;
        if (d.Icon == null) { var label = new GameObject("Name", typeof(RectTransform), typeof(TextMeshProUGUI)); label.transform.SetParent(ghost, false); var text = label.GetComponent<TextMeshProUGUI>(); text.text = d.DisplayName; text.fontSize = 10; text.raycastTarget = false; }
        ActiveEquipmentDrag = this; data.eligibleForClick = false; OnDrag(data);
    }
    public void OnDrag(PointerEventData data)
    {
        if (ActiveEquipmentDrag != this || ghost == null) return;
        var cam = dragCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : dragCanvas.worldCamera ?? data.pressEventCamera;
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)dragCanvas.transform, data.position, cam, out var p)) ghost.position = p;
    }
    public void OnEndDrag(PointerEventData data)
    {
        if (ActiveEquipmentDrag != this) return;
        // Resolve the actual hovered inventory slot, including its icon children.
        var target = data.pointerCurrentRaycast.gameObject;
        var invSlot = target == null ? null : target.GetComponentInParent<ItemSlot>();
        if (invSlot != null && owner != null) owner.TryMoveToInventorySlot(slot, invSlot.SlotIndex, dragId);
        CancelDrag();
    }
    private void CancelDrag()
    {
        if (ActiveEquipmentDrag == this) ActiveEquipmentDrag = null;
        if (ghost != null) Destroy(ghost.gameObject);
        ghost = null; dragId = 0;
    }
}
