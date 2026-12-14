using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class InventoryItemService : InventoryServiceBase
{
    internal InventoryItemService(InventoryManager owner) : base(owner) { }

    public int AddItem(ItemData item, int amount = 1, int initialDurability = -1)
    {
        return AddItemCore(item, amount, initialDurability, notifyItemAdded: true);
    }

    public int ReturnItem(ItemData item, int amount = 1, int initialDurability = -1)
    {
        return AddItemCore(item, amount, initialDurability, notifyItemAdded: false);
    }

    private int AddItemCore(ItemData item, int amount, int initialDurability, bool notifyItemAdded)
    {
        if (amount <= 0)
            return 0;

        if (!IsValidItem(item))
            return amount;

        int remainingAmount = AddItemInternal(item, amount, initialDurability);
        int addedAmount = amount - remainingAmount;

        if (addedAmount > 0)
        {
            if (notifyItemAdded)
                Owner.NotifyAdded(item.id, addedAmount);
            Owner.NotifyChanged();
        }

        return remainingAmount;
    }

    internal static bool IsValidItem(ItemData item)
    {
        return item != null
            && item.id > 0
            && !string.IsNullOrEmpty(item.itemCode)
            && item.maxStack > 0;
    }

    internal int AddItemInternal(ItemData item, int amount, int initialDurability = -1)
    {
        int remainingAmount = amount;
        int inventoryLimit = Mathf.Min(inventorySize, Slots.Count);
        int totalLimit = Slots.Count;

        // 1. Merge into matching stacks in Inventory first, then 2. Hotbar (only for stackable non-durable items).
        if (item.maxStack > 1 && initialDurability < 0 && ItemGameplayRules.GetMaxDurability(item) <= 0)
        {
            remainingAmount = MergeIntoRange(item, remainingAmount, 0, inventoryLimit);
            if (remainingAmount <= 0)
                return 0;

            remainingAmount = MergeIntoRange(item, remainingAmount, inventoryLimit, totalLimit);
            if (remainingAmount <= 0)
                return 0;
        }

        // 3. Fill empty Inventory slots, then 4. empty Hotbar slots.
        remainingAmount = FillEmptyRange(item, remainingAmount, initialDurability, 0, inventoryLimit);
        if (remainingAmount <= 0)
            return 0;

        remainingAmount = FillEmptyRange(item, remainingAmount, initialDurability, inventoryLimit, totalLimit);
        return remainingAmount;
    }

    private int MergeIntoRange(ItemData item, int remainingAmount, int start, int end)
    {
        for (int i = start; i < end && remainingAmount > 0; i++)
        {
            InventorySlotData slot = Slots[i];
            if (slot == null || slot.isEmpty() || slot.ItemId != item.id ||
                slot.MaxStack <= 1 || slot.MaxDurability > 0 || slot.Amount >= slot.MaxStack)
                continue;

            int availableSpace = slot.MaxStack - slot.Amount;
            int amountToAdd = Mathf.Min(remainingAmount, availableSpace);
            slot.Amount += amountToAdd;
            remainingAmount -= amountToAdd;
        }

        return remainingAmount;
    }

    private int FillEmptyRange(ItemData item, int remainingAmount, int initialDurability, int start, int end)
    {
        for (int i = start; i < end && remainingAmount > 0; i++)
        {
            InventorySlotData slot = Slots[i];
            if (slot == null || !slot.isEmpty())
                continue;

            int amountToAdd = Mathf.Min(remainingAmount, item.maxStack);
            slot.ItemId = item.id;
            slot.ItemCode = item.itemCode;
            slot.ItemName = item.name;
            slot.Amount = amountToAdd;
            slot.MaxStack = item.maxStack;
            slot.InitializeDurability(item, initialDurability);

            remainingAmount -= amountToAdd;
        }

        return remainingAmount;
    }

    public bool DamageItemAt(int slotIndex, int loss, out bool broken, out string brokenItemName)
    {
        broken = false;
        brokenItemName = null;
        if (slotIndex < 0 || slotIndex >= Slots.Count || loss <= 0)
            return false;

        InventorySlotData slot = Slots[slotIndex];
        if (slot == null || slot.isEmpty())
            return false;

        if (slot.MaxDurability <= 0)
        {
            ItemData item = GetItemData(slot.ItemId);
            slot.InitializeDurability(item);
            if (slot.MaxDurability <= 0)
                return false;
        }

        slot.CurrentDurability = Mathf.Max(0, slot.CurrentDurability - loss);
        if (slot.CurrentDurability <= 0)
        {
            broken = true;
            brokenItemName = !string.IsNullOrWhiteSpace(slot.ItemName) ? slot.ItemName : slot.ItemCode;
            RemoveItemAt(slotIndex, 1);
            return true;
        }

        Owner.NotifyChanged();
        return true;
    }

    public bool RemoveItemAt(int slotIndex, int amount = 1)
    {
        if (slotIndex < 0 || slotIndex >= Slots.Count)
            return false;

        if (amount <= 0)
            return false;

        InventorySlotData slot = Slots[slotIndex];

        if (slot.isEmpty())
            return false;

        int itemId = slot.ItemId;

        int removedAmount = Mathf.Min(amount, slot.Amount);

        slot.Amount -= removedAmount;

        if (slot.Amount <= 0)
        {
            slot.Clear();
        }

        Owner.NotifyRemoved(itemId, removedAmount);
        Owner.NotifyChanged();

        return true;
    }

    public InventorySlotData DropItem(int slotIndex, int amount = 1)
    {
        if (slotIndex < 0 || slotIndex >= Slots.Count)
            return null;

        InventorySlotData slot = Slots[slotIndex];

        if (slot.isEmpty())
            return null;

        if (amount <= 0 || amount > slot.Amount)
            return null;

        InventorySlotData droppedItem = new InventorySlotData
        {
            ItemId = slot.ItemId,
            ItemCode = slot.ItemCode,
            ItemName = slot.ItemName,
            Amount = amount,
            MaxStack = slot.MaxStack,
            CurrentDurability = slot.CurrentDurability,
            MaxDurability = slot.MaxDurability
        };

        slot.Amount -= amount;

        if (slot.Amount <= 0)
        {
            slot.Clear();
        }

        Owner.NotifyRemoved(droppedItem.ItemId, amount);
        Owner.NotifyChanged();

        return droppedItem;
    }

    public int FindItem(int itemId)
    {
        for (int i = 0; i < Slots.Count; i++)
        {
            if (!Slots[i].isEmpty() && Slots[i].ItemId == itemId)
            {
                return i;
            }
        }

        return -1;
    }

    public bool CheckItem(int itemId)
    {
        return FindItem(itemId) != -1;
    }

    public int CountItem(int itemId)
    {
        int total = 0;

        for (int i = 0; i < Slots.Count; i++)
        {
            if (!Slots[i].isEmpty() && Slots[i].ItemId == itemId)
            {
                total += Slots[i].Amount;
            }
        }

        return total;
    }

    public ItemData GetItemData(int itemId)
    {
        if (ItemDatabase.Instance == null)
            return null;

        return ItemDatabase.Instance.GetItemById(itemId);
    }
}
