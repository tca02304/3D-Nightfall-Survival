using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class InventoryUI : MonoBehaviour
{
    [SerializeField] private Transform inventoryGrid;

    [Header("Cursor UI (Item dính theo chuột)")]
    [SerializeField] private GameObject cursorObj;
    [SerializeField] private ItemUI cursorUI;

    private RectTransform cursorRect;
    private Canvas canvas;
    private readonly List<ItemSlot> inventorySlots = new();
    private bool isSubscribed;
    private GameObject ownerPlayer;

    public GameObject OwnerPlayer => ownerPlayer;

    /// <summary>
    /// Assigns the authoritative local Player (Object.HasInputAuthority) to this InventoryUI
    /// and all embedded Equipment / Stats / 3D Preview binders so remote proxies never hijack local UI.
    /// </summary>
    public void BindLocalPlayerOwner(GameObject localPlayer)
    {
        ownerPlayer = localPlayer;
        if (localPlayer != null)
        {
            var equip = localPlayer.GetComponent<PlayerEquipment>();
            var statProvider = localPlayer.GetComponent<Nightfall.Stats.PlayerStatProvider>();
            var playerStats = localPlayer.GetComponent<DucThanh.PlayerStats>();
            var wallet = localPlayer.GetComponent<Nightfall.Stats.GoldWallet>();

            foreach (var eqSlot in GetComponentsInChildren<EquipmentSlotUI>(true))
            {
                if (eqSlot != null) eqSlot.BindOwner(equip);
            }
            foreach (var statsUi in GetComponentsInChildren<InventoryFullStatsUI>(true))
            {
                if (statsUi != null) statsUi.BindOwner(statProvider, playerStats, wallet);
            }
            foreach (var previewCtrl in GetComponentsInChildren<InventoryPlayerPreviewController>(true))
            {
                if (previewCtrl != null) previewCtrl.BindOwner(localPlayer);
            }
            foreach (var previewStage in GetComponentsInChildren<InventoryPlayerPreviewStage>(true))
            {
                if (previewStage != null) previewStage.BindOwner(equip);
            }
        }

        SubscribeInventoryEvent();
        RefreshInventory();
    }

    private void Awake()
    {
        canvas = GetComponentInParent<Canvas>();
        if (cursorObj != null)
        {
            cursorRect = cursorObj.GetComponent<RectTransform>();

            // 1. Tự động thêm CanvasGroup và khóa Raycast
            CanvasGroup cg = cursorObj.GetComponent<CanvasGroup>();
            if (cg == null) cg = cursorObj.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            // Ensure CursorItem always renders above Inventory, Furnace, Crafting, and Help Drawer
            Canvas cursorCanvas = cursorObj.GetComponent<Canvas>();
            if (cursorCanvas == null) cursorCanvas = cursorObj.AddComponent<Canvas>();
            cursorCanvas.overrideSorting = true;
            cursorCanvas.sortingOrder = 500;

            // 2. Dùng code quét tất cả Text/Image bên trong con trỏ và TẮT CHẶN CLICK
            UnityEngine.UI.Graphic[] graphics = cursorObj.GetComponentsInChildren<UnityEngine.UI.Graphic>(true);
            foreach (var g in graphics)
            {
                g.raycastTarget = false;
            }
        }
        CacheInventorySlots();
        NormalizeEquipmentPlaceholderLabels();
    }

    private void NormalizeEquipmentPlaceholderLabels()
    {
        Transform equipRoot = transform.Find("EquipmentSlots");
        if (equipRoot == null) return;
        foreach (var tmp in equipRoot.GetComponentsInChildren<TMP_Text>(true))
        {
            if (tmp == null || tmp.name != "PlaceholderText") continue;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.margin = Vector4.zero;
            RectTransform rt = tmp.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
        }
    }

    void Start()
    {
        SubscribeInventoryEvent();
        RefreshInventory();
    }

    private void OnEnable()
    {
        SubscribeInventoryEvent();

        if(InventoryManager.Instance != null)
        {
            RefreshInventory();
        }
    }

    private void OnDisable()
    {
        DraggableItem.CancelActiveDrag();
        EquipmentSlotUI.CancelActiveDrag();
        Nightfall.Crafting.FurnaceSlotDragSource.CancelActiveDrag();
        GridCraftingDragSource.CancelActiveDrag();
        UIDragGhost.Hide();
        if (InventoryManager.Instance != null && !InventoryManager.Instance.CursorSlot.isEmpty())
            InventoryManager.Instance.TryReturnCursorToInventory();

        UnsubscribeInventoryEvent();
        if (cursorObj != null && cursorObj.activeSelf)
            cursorObj.SetActive(false);
    }

    private void CacheInventorySlots()
    {
        inventorySlots.Clear();

        for (int i = 0; i < inventoryGrid.childCount; i++)
        {
            Transform child = inventoryGrid.GetChild(i);

            ItemSlot itemSlot = child.GetComponent<ItemSlot>();

            if (itemSlot == null)
                continue;

            int slotIndex = inventorySlots.Count;

            itemSlot.SetIndex(slotIndex);

            inventorySlots.Add(itemSlot);
        }

        Debug.Log("Inventory UI found: " + inventorySlots.Count + "slot");
    }

    private void SubscribeInventoryEvent()
    {
        if (InventoryManager.Instance == null || isSubscribed)
            return;

        InventoryManager.Instance.OnInventoryChanged += RefreshInventory;

        isSubscribed = true;
    }

    private void UnsubscribeInventoryEvent()
    {
        if (InventoryManager.Instance == null || !isSubscribed)
            return;

        InventoryManager.Instance.OnInventoryChanged -= RefreshInventory;

        isSubscribed = false;
    }

    private void Update()
    {
        if (cursorObj == null || !cursorObj.activeInHierarchy)
            return;

        UpdateCursorPosition();
    }

    private void UpdateCursorPosition()
    {
        if (cursorRect == null)
            return;

        RectTransform parentRect = cursorRect.parent as RectTransform;
        if (parentRect == null)
            return;

        Canvas parentCanvas = parentRect.GetComponentInParent<Canvas>();
        if (parentCanvas == null)
            return;

        Canvas rootCanvas = parentCanvas.rootCanvas;
        Camera uiCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : rootCanvas.worldCamera;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            Input.mousePosition,
            uiCamera,
            out Vector2 localPoint))
        {
            cursorRect.localPosition = localPoint;
        }
    }


    private void RefreshInventory()
    {
        InventoryManager inventory = InventoryManager.Instance;

        if (inventory == null)
            return;

        for (int i = 0; i < inventorySlots.Count; i++)
        {
            ItemSlot slot = inventorySlots[i];

            if (slot == null)
                continue;

            // [FIX] ItemUI is on InvSlot.
            ItemUI itemUI =
                slot.GetComponent<ItemUI>();

            if (itemUI == null)
            {
                Debug.LogWarning(
                    $"[InventoryUI] Missing ItemUI: {slot.name}",
                    slot);
                continue;
            }

            // [FIX] Never disable InvSlot itself.
            if (i >= inventory.InventorySize ||
                i >= inventory.Slots.Count)
            {
                itemUI.ClearItem();
                continue;
            }

            InventorySlotData data = inventory.Slots[i];

            if (data == null || data.isEmpty())
            {
                // ClearItem hides the icon, not the slot.
                itemUI.ClearItem();
                continue;
            }

            ItemData itemData =
                inventory.GetItemData(data.ItemId);

            if (itemData == null)
            {
                Debug.LogWarning(
                    $"[InventoryUI] ItemId={data.ItemId} not found",
                    slot);

                itemUI.ClearItem();
                continue;
            }

            // [FIX] Show sprite, amount (respecting any active split-1 drag), and durability bar.
            int displayAmount = DraggableItem.GetDisplayedSlotAmount(i, data.Amount);
            itemUI.SetItem(itemData, displayAmount > 0 ? displayAmount : data.Amount, data.CurrentDurability, data.MaxDurability);
            if (DraggableItem.ActiveDrag != null &&
                DraggableItem.ActiveDrag.sourceSlot != null &&
                DraggableItem.ActiveDrag.sourceSlot.SlotIndex == i)
            {
                DraggableItem.SyncActiveSourceVisual();
            }
        }

        // [KEEP] Existing shared CursorSlot UI logic.
        if (cursorObj != null && cursorUI != null)
        {
            InventorySlotData cursorData =
                inventory.CursorSlot;

            if (cursorData == null || cursorData.isEmpty())
            {
                cursorUI.ClearItem();
                cursorObj.SetActive(false);
            }
            else
            {
                ItemData itemData =
                    inventory.GetItemData(cursorData.ItemId);

                if (itemData != null)
                {
                    cursorObj.SetActive(true);
                    Canvas cursorCanvas = cursorObj.GetComponent<Canvas>();
                    if (cursorCanvas != null)
                    {
                        cursorCanvas.overrideSorting = true;
                        cursorCanvas.sortingOrder = 500;
                    }
                    cursorUI.SetItem(
                        itemData,
                        cursorData.Amount,
                        cursorData.CurrentDurability,
                        cursorData.MaxDurability);
                    UpdateCursorPosition();
                }
                else
                {
                    cursorUI.ClearItem();
                    cursorObj.SetActive(false);
                }
            }
        }
    }

}
