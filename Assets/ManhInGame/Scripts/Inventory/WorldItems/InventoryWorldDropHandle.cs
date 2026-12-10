using UnityEngine;

public sealed class InventoryWorldDropHandler : MonoBehaviour
{
    [Header("Drop System")]
    [SerializeField] private ItemDropper itemDropper;

    [Header("UI Areas Where World Drop Is Forbidden")]
    [Tooltip("Inventory, Hotbar, Equipment, Crafting, and other protected panels.")]
    [SerializeField] private RectTransform[] protectedAreas;
    [Header("V35 - custom drop boundary")]
    [Tooltip("World drop is allowed only outside this rectangle. Assign a child RectTransform, not the full InventoryPanel.")]
    [SerializeField] private RectTransform customDropBoundary;
    [Tooltip("Optional additional boundaries, e.g. a separate crafting or furnace window.")]
    [SerializeField] private RectTransform[] additionalDropBoundaries;
    [SerializeField] private bool useCustomDropBoundary = true;

    private void OnEnable()
    {
        ResolveDropper();
    }

    // Find the persistent ItemDropper without requiring a cross-Scene Inspector reference.
    private bool ResolveDropper()
    {
        if (itemDropper == null)
            itemDropper = FindFirstObjectByType<ItemDropper>();

        return itemDropper != null;
    }

    // Drop only when the pointer is outside all protected UI areas.
    public bool TryDropOutsideUI(int sourceSlotIndex, int amount, Vector2 screenPosition, Camera uiCamera)
    {
        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null || !ResolveDropper())
        {
            Debug.LogWarning("[WorldDrop] Missing InventoryManager or ItemDropper.", this);
            return false;
        }

        if (sourceSlotIndex < 0 || sourceSlotIndex >= inventory.Slots.Count || amount <= 0)
            return false;

        if (!inventory.CursorSlot.isEmpty())
            return false;

        if (IsProtected(screenPosition, uiCamera)) return false;

        InventorySlotData slot = inventory.Slots[sourceSlotIndex];
        if (slot == null || slot.isEmpty())
            return false;

        return itemDropper.DropFromSlot(sourceSlotIndex, Mathf.Min(amount, slot.Amount));
    }

    public bool IsProtected(Vector2 point, Camera fallback)
    {
        if (useCustomDropBoundary && customDropBoundary != null)
        {
            if (!customDropBoundary.gameObject.activeInHierarchy) return true;
            if (RectTransformUtility.RectangleContainsScreenPoint(customDropBoundary, point, GetAreaCamera(customDropBoundary, fallback))) return true;
            if (additionalDropBoundaries != null) foreach (var area in additionalDropBoundaries)
                if (area != null && area.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(area, point, GetAreaCamera(area, fallback))) return true;
            // Explicit interactive slots and auxiliary windows (Furnace, Crafting, Help Drawer) stay protected
            // even when customDropBoundary is active so invalid drops never accidentally throw items to the world.
            foreach (var area in FindObjectsByType<RectTransform>(FindObjectsSortMode.None))
            {
                if (!area.gameObject.activeInHierarchy) continue;
                bool isProtectedWidget =
                    area.GetComponent<ItemSlot>() != null ||
                    area.GetComponent<EquipmentSlotUI>() != null ||
                    area.GetComponent<Nightfall.Crafting.FurnacePanelUI>() != null ||
                    area.GetComponent<Nightfall.Crafting.FurnaceDropTarget>() != null ||
                    area.GetComponent<Nightfall.Crafting.FurnaceOutputClick>() != null ||
                    area.name.Trim().StartsWith("EquipSlot", System.StringComparison.OrdinalIgnoreCase) ||
                    area.name.Equals("CraftingHelpDrawer", System.StringComparison.OrdinalIgnoreCase) ||
                    area.name.Equals("FurnacePanel", System.StringComparison.OrdinalIgnoreCase) ||
                    area.name.Equals("CraftingPanel", System.StringComparison.OrdinalIgnoreCase);
                if (!isProtectedWidget) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(area, point, GetAreaCamera(area, fallback))) return true;
            }
            return false;
        }
        bool configured = false;
        if (protectedAreas != null) foreach (var area in protectedAreas)
        {
            if (area == null || !area.gameObject.activeInHierarchy) continue;
            configured = true;
            if (RectTransformUtility.RectangleContainsScreenPoint(area, point, GetAreaCamera(area, fallback))) return true;
        }
        // Include actual inventory/equipment/crafting regions, even when their background has Raycast Target disabled.
        foreach (var area in FindObjectsByType<RectTransform>(FindObjectsSortMode.None))
        {
            string n = area.name.Trim().ToLowerInvariant();
            if (!(n.Contains("inventorypanel") || n.Contains("inventorygrid") || n.Contains("inventoryhotbar") || n.Contains("equipmentslots") || n.StartsWith("equipslot") || n.Contains("craftingpanel") || n.Contains("furnacepanel") || n.Contains("hotbarcontainer") || n == "statscontainer" || area.GetComponent<ItemSlot>() != null || area.GetComponent<EquipmentSlotUI>() != null)) continue;
            configured = true;
            if (RectTransformUtility.RectangleContainsScreenPoint(area, point, GetAreaCamera(area, fallback))) return true;
        }
        // Fail closed if the UI has no identifiable protected regions.
        return !configured;
    }

    public bool TryDropEquipment(PlayerEquipment owner, ArmorSlot slot, int expectedId, Vector2 point, Camera camera)
    {
        return owner != null && !IsProtected(point, camera) && ResolveDropper() && itemDropper.DropEquipped(owner, slot, expectedId);
    }

    // Use the correct camera for each protected Canvas, including Screen Space Overlay.
    private Camera GetAreaCamera(RectTransform area, Camera fallback)
    {
        Canvas areaCanvas = area.GetComponentInParent<Canvas>();
        if (areaCanvas == null)
            return fallback;

        Canvas rootCanvas = areaCanvas.rootCanvas;
        return rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : rootCanvas.worldCamera != null ? rootCanvas.worldCamera : fallback;
    }
}
