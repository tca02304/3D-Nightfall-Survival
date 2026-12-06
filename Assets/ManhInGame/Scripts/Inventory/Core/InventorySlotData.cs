using System;
using UnityEngine;

[Serializable]
public class InventorySlotData
{
    public int ItemId;
    public string ItemCode;
    public string ItemName;

    public int Amount;
    public int MaxStack;

    public int CurrentDurability;
    public int MaxDurability;

    public bool HasDurability => MaxDurability > 0;

    public float Durability01 => MaxDurability > 0
        ? Mathf.Clamp01((float)CurrentDurability / MaxDurability)
        : 1f;

    public void InitializeDurability(ItemData item, int savedDurability = -1)
    {
        int max = ItemGameplayRules.GetMaxDurability(item);
        MaxDurability = max;
        if (max <= 0)
        {
            CurrentDurability = 0;
            return;
        }
        // Legacy saves without durability serialize 0 or -1; treat <= 0 as full durability since 0-durability items are destroyed.
        CurrentDurability = savedDurability > 0 ? Mathf.Clamp(savedDurability, 1, max) : max;
    }

    public bool isEmpty()
    {
        return Amount <= 0 || string.IsNullOrEmpty(ItemCode);
    }

    public void Clear()
    {
        ItemId = 0;
        ItemCode = null;
        ItemName = null;
        Amount = 0;
        MaxStack = 0;
        CurrentDurability = 0;
        MaxDurability = 0;
    }
}
