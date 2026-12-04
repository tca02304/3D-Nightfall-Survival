using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public sealed class EquipmentSlotUI : MonoBehaviour, IDropHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IInitializePotentialDragHandler
{
    [SerializeField] private ArmorSlot slot;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text placeholder;
    private PlayerEquipment owner;
    private RectTransform ghost;
    private Canvas dragCanvas;
    private GameObject ghostRoot;
    [SerializeField, Min(16)] private float dragGhostSize = 80f;
    private int dragId;
    public static EquipmentSlotUI ActiveEquipmentDrag { get; private set; }
    public void Configure(ArmorSlot value) { slot = value; }
    private void OnEnable() { EnsureRaycast(); Bind(); }
    private void EnsureRaycast()
    {
        var image = GetComponent<Graphic>();
        if (image == null) { image = gameObject.AddComponent<Image>(); image.color = Color.clear; }
        image.raycastTarget = true;
        foreach (var graphic in GetComponentsInChildren<Graphic>(true))
            if (graphic != image) graphic.raycastTarget = false;
    }
    private void Update() { if (owner == null) Bind(); }
    private void OnDisable() { CancelDrag(); if (owner != null) owner.Changed -= Render; owner = null; }
    private void Bind()
    {
        if (owner != null) return;
        owner = FindFirstObjectByType<PlayerEquipment>();
        if (icon == null) { var child = transform.Find("ItemIcon"); if (child != null) icon = child.GetComponent<Image>(); }
        if (placeholder == null) { var child = transform.Find("PlaceholderText"); if (child != null) placeholder = child.GetComponent<TMP_Text>(); }
        if (icon == null)
        {
            var go = new GameObject("ItemIcon", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform; rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = new Vector2(3, 3); rect.offsetMax = new Vector2(-3, -3);
            icon = go.GetComponent<Image>(); icon.raycastTarget = false;
        }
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
    public void OnInitializePotentialDrag(PointerEventData data) { data.useDragThreshold = false; }
    public void OnBeginDrag(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left || owner == null || ActiveEquipmentDrag != null || DraggableItem.ActiveDrag != null || InventoryManager.Instance == null || !InventoryManager.Instance.CursorSlot.isEmpty()) return;
        var d = owner.GetDefinition(slot); var canvas = GetComponentInParent<Canvas>();
        if (d == null || canvas == null) return;
        dragCanvas = canvas.rootCanvas; dragId = d.ItemId;
        // Independent overlay: no parent mask, CanvasGroup, nested sorting or layout can hide the ghost.
        ghostRoot = new GameObject("EquipmentDragOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        var overlay = ghostRoot.GetComponent<Canvas>(); overlay.renderMode = RenderMode.ScreenSpaceOverlay; overlay.sortingOrder = 32767;
        var group = ghostRoot.GetComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false;
        var go = new GameObject("EquipmentDragGhost", typeof(RectTransform), typeof(Image));
        ghost = go.GetComponent<RectTransform>(); ghost.SetParent(ghostRoot.transform, false);
        ghost.anchorMin = ghost.anchorMax = new Vector2(.5f, .5f); ghost.pivot = new Vector2(.5f, .5f);
        ghost.sizeDelta = Vector2.one * dragGhostSize * Mathf.Max(.5f, dragCanvas.scaleFactor);
        var img = go.GetComponent<Image>(); img.color = Color.white; img.sprite = d.Icon; img.preserveAspect = true; img.raycastTarget = false;
        if (d.Icon == null) { img.color = Color.clear; var label = new GameObject("Name", typeof(RectTransform), typeof(TextMeshProUGUI)); var rect = (RectTransform)label.transform; rect.SetParent(ghost, false); rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; var text = label.GetComponent<TextMeshProUGUI>(); text.text = d.DisplayName; text.fontSize = 14; text.alignment = TextAlignmentOptions.Center; text.raycastTarget = false; }
        Canvas.ForceUpdateCanvases();
        ActiveEquipmentDrag = this; data.eligibleForClick = false; OnDrag(data);
    }
    public void OnDrag(PointerEventData data)
    {
        if (ActiveEquipmentDrag != this || ghost == null) return;
        if (ghostRoot != null && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)ghostRoot.transform, data.position, null, out var p)) ghost.anchoredPosition = p;
    }
    public void DropOnInventorySlot(int index)
    {
        if (ActiveEquipmentDrag != this) return;
        if (owner != null) owner.TryMoveToInventorySlot(slot, index, dragId);
        CancelDrag();
    }
    public void OnEndDrag(PointerEventData data)
    {
        if (ActiveEquipmentDrag != this) return;
        // Resolve the actual hovered inventory slot, including its icon children.
        var target = data.pointerCurrentRaycast.gameObject;
        var invSlot = target == null ? null : target.GetComponentInParent<ItemSlot>();
        if (invSlot != null && owner != null) owner.TryMoveToInventorySlot(slot, invSlot.SlotIndex, dragId);
        else if (owner != null && !IsEquipmentTarget(target))
        {
            var handler = GetComponentInParent<InventoryWorldDropHandler>();
            if (handler == null) handler = FindFirstObjectByType<InventoryWorldDropHandler>();
            if (handler != null) handler.TryDropEquipment(owner, slot, dragId, data.position, data.pressEventCamera);
        }
        CancelDrag();
    }
    private static bool IsEquipmentTarget(GameObject target)
    {
        for (var t = target != null ? target.transform : null; t != null; t = t.parent)
            if (t.GetComponent<EquipmentSlotUI>() != null || t.name.Trim().StartsWith("EquipSlot", System.StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
    private void CancelDrag()
    {
        if (ActiveEquipmentDrag == this) ActiveEquipmentDrag = null;
        if (ghostRoot != null) { ghostRoot.SetActive(false); Destroy(ghostRoot); }
        ghostRoot = null;
        ghost = null; dragId = 0;
    }
}
