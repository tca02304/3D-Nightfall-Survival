/// <summary>Transport-neutral snapshot from a persistence adapter.</summary>
public readonly struct InventorySlotRecord
{
    public int SlotIndex { get; }
    public int ItemId { get; }
    public int Amount { get; }
    public int CurrentDurability { get; }

    public InventorySlotRecord(int slotIndex, int itemId, int amount, int currentDurability = -1)
    {
        SlotIndex = slotIndex;
        ItemId = itemId;
        Amount = amount;
        CurrentDurability = currentDurability;
    }
}
