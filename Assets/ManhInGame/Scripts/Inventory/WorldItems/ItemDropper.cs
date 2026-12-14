using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class ItemDropper : MonoBehaviour
{
    [Header("Throw Position")]
    [SerializeField, Min(0.1f)] private float dropDistance = 0.8f;
    [SerializeField] private float dropHeight = 0.35f;

    [Header("Throw Physics")]
    [SerializeField, Min(0f)] private float forwardImpulse = 4.5f;
    [SerializeField, Min(0f)] private float upwardImpulse = 1.6f;

    [Header("Drop Input")]
    [SerializeField] private bool enableDropHotkey = true;

    [Header("Runtime Player Binding - Do Not Assign Across Scenes")]
    [SerializeField] private Transform playerRoot;
    [SerializeField] private Transform dropOrigin;

    // Bind the locally controlled Player and optional throw origin after spawning.
    public void BindPlayer(Transform newPlayerRoot, Transform newDropOrigin = null)
    {
        if (newPlayerRoot == null)
        {
            Debug.LogWarning("[ItemDropper] Cannot bind a null Player.", this);
            return;
        }

        playerRoot = newPlayerRoot;
        dropOrigin = newDropOrigin != null ? newDropOrigin : newPlayerRoot;
        Debug.Log($"[ItemDropper] Bound local Player: {playerRoot.name}", this);
    }

    // Clear references when the currently bound Player despawns.
    public void ClearPlayerBinding(Transform owner)
    {
        if (owner == null || playerRoot != owner)
            return;

        playerRoot = null;
        dropOrigin = null;
    }

    // Drop the selected Hotbar stack when the G key is pressed.
    private void Update()
    {
        if (enableDropHotkey && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
            DropSelectedStack();
    }

    // Spawn the thrown stack first and remove inventory items only if spawning succeeds.
    public bool DropFromSlot(int slotIndex, int amount = 1)
    {
        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null || playerRoot == null)
        {
            Debug.LogWarning("[ItemDropper] Missing InventoryManager or local Player binding.", this);
            return false;
        }

        if (slotIndex < 0 || slotIndex >= inventory.Slots.Count || amount <= 0)
            return false;

        if (!inventory.CursorSlot.isEmpty())
            return false;

        InventorySlotData slot = inventory.Slots[slotIndex];
        if (slot == null || slot.isEmpty() || slot.Amount < amount)
            return false;

        int itemId = slot.ItemId;
        int durability = slot.MaxDurability > 0 ? slot.CurrentDurability : -1;
        WorldItem spawned = SpawnWorldItem(itemId, amount, durability);
        if (spawned == null)
            return false;

        InventorySlotData dropped = inventory.DropItem(slotIndex, amount);
        if (dropped == null || dropped.ItemId != itemId || dropped.Amount != amount)
        {
            spawned.gameObject.SetActive(false);
            Destroy(spawned.gameObject);
            Debug.LogError($"[ItemDropper] Inventory drop failed for ItemId={itemId}.", this);
            return false;
        }

        LaunchWorldItem(spawned);
        Debug.Log($"[ItemDropper] Threw stack: ID={itemId}, Amount={amount}.", this);
        return true;
    }

    // Drop every item from a specified Inventory or Hotbar slot.
    public bool DropFullSlot(int slotIndex)
    {
        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null || slotIndex < 0 || slotIndex >= inventory.Slots.Count)
            return false;

        InventorySlotData slot = inventory.Slots[slotIndex];
        return slot != null && !slot.isEmpty() && DropFromSlot(slotIndex, slot.Amount);
    }

    public bool DropEquipped(
    PlayerEquipment owner,
    ArmorSlot slot,
    int expectedId)
    {
        if (owner == null ||
            playerRoot == null ||
            owner.transform != playerRoot ||
            expectedId <= 0 ||
            owner.GetId(slot) != expectedId)
        {
            return false;
        }

        owner.GetDurability(slot, out int curDur, out int maxDur);
        int durability = maxDur > 0 ? curDur : -1;
        WorldItem spawned = SpawnWorldItem(expectedId, 1, durability);

        if (spawned == null)
            return false;

        if (!owner.TryRemoveForWorldDrop(slot, expectedId))
        {
            spawned.gameObject.SetActive(false);
            Destroy(spawned.gameObject);
            return false;
        }

        LaunchWorldItem(spawned);

        return true;
    }

    // Drop a chosen amount from the selected Hotbar slot.
    public bool DropSelectedItem(int amount = 1)
    {
        HotbarManager hotbar = HotbarManager.Instance;
        InventoryManager inventory = InventoryManager.Instance;
        return hotbar != null && inventory != null &&
            DropFromSlot(inventory.InventorySize + hotbar.CurrentSlot, amount);
    }

    /// <summary>Spawns and launches an item stack directly into the world (e.g. crafting leftovers or pickup overflow).</summary>
    public bool DropDirectItem(int itemId, int amount, int durability = -1)
    {
        return DropDirectItemWithRemainder(itemId, amount, durability) < amount;
    }

    /// <summary>
    /// Spawns item stack(s) into the world respecting maxStack and returns the exact undropped remainder (0 if all dropped).
    /// </summary>
    public int DropDirectItemWithRemainder(int itemId, int amount, int durability = -1)
    {
        if (itemId <= 0 || amount <= 0)
            return Mathf.Max(0, amount);

        ItemData itemData = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(itemId) : null;
        int maxStack = itemData != null && itemData.maxStack > 0 ? itemData.maxStack : amount;

        int remaining = amount;
        while (remaining > 0)
        {
            int chunk = Mathf.Min(remaining, maxStack);
            WorldItem spawned = SpawnWorldItem(itemId, chunk, durability);
            if (spawned != null)
            {
                LaunchWorldItem(spawned);
                remaining -= chunk;
                continue;
            }

            // Fallback to RewardWorldDrop when an item has no dedicated WorldPrefab.
            Transform origin = dropOrigin != null ? dropOrigin : playerRoot;
            ItemDefinitionSO def = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetDefinitionById(itemId) : null;
            if (origin != null && def != null)
            {
                Vector3 pos = origin.position + GetThrowDirection() * dropDistance + Vector3.up * dropHeight;
                if (RewardWorldDrop.Spawn(def, chunk, pos))
                {
                    remaining -= chunk;
                    continue;
                }
            }

            break;
        }

        return remaining;
    }

    // Drop the entire selected Hotbar stack.
    public bool DropSelectedStack()
    {
        HotbarManager hotbar = HotbarManager.Instance;
        InventorySlotData slot = hotbar != null ? hotbar.GetSelectedSlotData() : null;
        return slot != null && !slot.isEmpty() && DropSelectedItem(slot.Amount);
    }

    // Instantiate a single WorldItem representing the entire stack.
    private WorldItem SpawnWorldItem(int itemId, int amount, int durability = -1)
    {
        Transform origin = dropOrigin != null ? dropOrigin : playerRoot;
        if (origin == null)
            return null;

        Vector3 direction = GetThrowDirection();
        Vector3 position = origin.position + direction * dropDistance + Vector3.up * dropHeight;

        WorldItem prefab = ItemDatabase.Instance != null
            ? ItemDatabase.Instance.GetWorldPrefab(itemId) : null;
        if (prefab == null)
        {
            Debug.LogWarning($"[ItemDropper] Missing WorldPrefab for ItemId={itemId}.", this);
            return null;
        }

        WorldItem item = null;
        try
        {
            item = Instantiate(prefab, position, Quaternion.identity);
            item.Setup(itemId, amount, durability);
            EnsureAboveTerrain(item);
            item.SetDropOwner(playerRoot);

            if (!item.gameObject.activeSelf)
            {
                Destroy(item.gameObject);
                return null;
            }

            return item;
        }
        catch (Exception ex)
        {
            if (item != null)
            {
                item.gameObject.SetActive(false);
                Destroy(item.gameObject);
            }
            Debug.LogError($"[ItemDropper] Spawn failed: {ex.Message}", this);
            return null;
        }
    }

    // Prevent a drop from starting partially underground on slopes or tall player rigs.
    private void EnsureAboveTerrain(WorldItem item)
    {
        Physics.SyncTransforms();
        Vector3 pos = item.transform.position;
        bool found = false; float surface = float.NegativeInfinity;
        foreach (var terrain in Terrain.activeTerrains)
        {
            var c = terrain.GetComponent<TerrainCollider>();
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy || c.terrainData == null) continue;
            Bounds b = c.bounds;
            if (pos.x < b.min.x || pos.x > b.max.x || pos.z < b.min.z || pos.z > b.max.z) continue;
            var ray = new Ray(new Vector3(pos.x, b.max.y + 10f, pos.z), Vector3.down);
            if (c.Raycast(ray, out RaycastHit hit, b.size.y + 20f)) { surface = Mathf.Max(surface, hit.point.y); found = true; }
        }
        if (!found) return;
        float bottom = float.PositiveInfinity;
        foreach (var c in item.GetComponentsInChildren<Collider>())
            if (c.enabled && !c.isTrigger && c.attachedRigidbody == item.GetComponent<Rigidbody>()) bottom = Mathf.Min(bottom, c.bounds.min.y);
        if (float.IsInfinity(bottom)) return;
        float lift = surface + .15f - bottom;
        if (lift <= 0) return;
        item.GetComponent<Rigidbody>().position = pos + Vector3.up * lift;
        Physics.SyncTransforms();
        Debug.Log($"<color=#80FFB0>[DROP SAFE SPAWN]</color> {item.name}: lifted {lift:F2}m", item);
    }

    // Read horizontal facing direction so a player looking down does not throw into the ground.
    private Vector3 GetThrowDirection()
    {
        Transform origin = dropOrigin != null ? dropOrigin : playerRoot;
        Vector3 forward = Vector3.ProjectOnPlane(origin.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f && playerRoot != null)
            forward = Vector3.ProjectOnPlane(playerRoot.forward, Vector3.up);

        return forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
    }

    // Apply forward and upward impulse after inventory removal succeeds.
    private void LaunchWorldItem(WorldItem worldItem)
    {
        Rigidbody rb = worldItem.GetComponent<Rigidbody>();
        if (rb == null || rb.isKinematic)
        {
            Debug.LogWarning($"[ItemDropper] Cannot throw {worldItem.name}: Rigidbody missing or kinematic.", worldItem);
            return;
        }

        Vector3 impulse = GetThrowDirection() * forwardImpulse + Vector3.up * upwardImpulse;
        rb.AddForce(impulse, ForceMode.Impulse);
    }
}
