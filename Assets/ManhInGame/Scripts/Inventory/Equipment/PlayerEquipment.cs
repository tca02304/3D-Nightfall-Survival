using System;
using System.Collections.Generic;
using Nightfall.Stats;
using UnityEngine;

// One equipped item per body slot; owns item transfers atomically with InventoryManager.
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerStatProvider))]
public sealed class PlayerEquipment : MonoBehaviour
{
    private readonly int[] ids = new int[4];
    private PlayerStatProvider stats;
    public event Action Changed;
    private void Awake() => stats = GetComponent<PlayerStatProvider>();
    public int GetId(ArmorSlot slot) => ids[(int)slot];
    public ItemDefinitionSO GetDefinition(ArmorSlot slot) => ItemDatabase.Instance != null ? ItemDatabase.Instance.GetDefinitionById(GetId(slot)) : null;
    private static ItemDefinitionSO Resolve(int id) => ItemDatabase.Instance != null ? ItemDatabase.Instance.GetDefinitionById(id) : null;
    private static bool Valid(ItemDefinitionSO d, ArmorSlot slot) => d != null && d.IsActive && d.MaxStack == 1 && string.Equals(d.ItemType, "Armor", StringComparison.OrdinalIgnoreCase) && d.Armor != null && d.Armor.slot == slot;
    private static void Write(InventorySlotData dst, ItemDefinitionSO d)
    {
        dst.Clear(); if (d == null) return;
        dst.ItemId = d.ItemId; dst.ItemCode = d.ItemCode; dst.ItemName = d.DisplayName; dst.Amount = 1; dst.MaxStack = 1;
    }
    public bool TryEquipFromInventory(int index, ArmorSlot slot)
    {
        var inv = InventoryManager.Instance;
        if (inv == null || index < 0 || index >= inv.Slots.Count || !inv.CursorSlot.isEmpty()) return false;
        return Swap(inv.Slots[index], slot, inv);
    }
    public bool TryUseCursor(ArmorSlot slot)
    {
        var inv = InventoryManager.Instance;
        if (inv == null || DraggableItem.ActiveDrag != null) return false;
        if (!inv.CursorSlot.isEmpty()) return Swap(inv.CursorSlot, slot, inv);
        var old = GetDefinition(slot); if (old == null) return false;
        Write(inv.CursorSlot, old); ids[(int)slot] = 0; Publish(inv); return true;
    }
    private bool Swap(InventorySlotData source, ArmorSlot slot, InventoryManager inv)
    {
        if (source == null || source.isEmpty() || source.Amount != 1) return false;
        var next = Resolve(source.ItemId); if (!Valid(next, slot)) return false;
        var previous = GetDefinition(slot);
        if (GetId(slot) != 0 && previous == null) return false;
        ids[(int)slot] = next.ItemId; Write(source, previous); Publish(inv); return true;
    }
    public bool TryUnequipToInventory(ArmorSlot slot)
    {
        var inv = InventoryManager.Instance; var old = GetDefinition(slot);
        if (inv == null || old == null || !inv.CursorSlot.isEmpty() || DraggableItem.ActiveDrag != null) return false;
        for (int i = 0; i < inv.InventorySize && i < inv.Slots.Count; i++)
        {
            if (!inv.Slots[i].isEmpty()) continue;
            Write(inv.Slots[i], old); ids[(int)slot] = 0; Publish(inv); return true;
        }
        return false;
    }
    // Keep equipment unchanged until a valid destination is released.
    public bool TryMoveToInventorySlot(ArmorSlot slot, int index, int expectedId)
    {
        var inv = InventoryManager.Instance;
        if (inv == null || !inv.CursorSlot.isEmpty() || DraggableItem.ActiveDrag != null ||
            index < 0 || index >= inv.Slots.Count || GetId(slot) != expectedId) return false;
        var old = GetDefinition(slot); var target = inv.Slots[index];
        if (old == null || target == null) return false;
        if (target.isEmpty()) { Write(target, old); ids[(int)slot] = 0; Publish(inv); return true; }
        return Swap(target, slot, inv); // only valid matching armor can swap
    }

    public bool TryRemoveForWorldDrop(ArmorSlot slot, int expectedId)
    {
        var inv = InventoryManager.Instance;

        if (inv == null ||
            !inv.CursorSlot.isEmpty() ||
            expectedId <= 0 ||
            GetId(slot) != expectedId ||
            GetDefinition(slot) == null)
        {
            return false;
        }

        ids[(int)slot] = 0;

        Publish(inv);

        return true;
    }
    private void Publish(InventoryManager inv)
    {
        Recalculate(); inv.NotifyChanged(); Changed?.Invoke();
    }
    private void Recalculate()
    {
        if (stats == null) stats = GetComponent<PlayerStatProvider>();
        var mods = new List<StatModifier>();
        ArmorTier tier = default; bool full = true; float defense = 0;
        for (int i = 0; i < ids.Length; i++)
        {
            var d = Resolve(ids[i]);
            if (!Valid(d, (ArmorSlot)i)) { full = false; continue; }
            defense += d.Armor.defense;
            if (i == 0) tier = d.Armor.tier;
            else if (tier != d.Armor.tier) full = false;
        }
        mods.Add(new StatModifier(StatType.Defense, StatModifierMode.Flat, defense));
        if (full && tier == ArmorTier.Wolf) mods.Add(new StatModifier(StatType.MoveSpeed, StatModifierMode.MultiplicativePercent, .5f));
        if (full && tier == ArmorTier.Chunkium) mods.Add(new StatModifier(StatType.AttackRange, StatModifierMode.MultiplicativePercent, .6f));
        stats.SetEquipmentModifiers(mods);
    }
    private void OnDisable() { if (stats != null) stats.SetEquipmentModifiers(null); }
    private void OnEnable() { if (stats != null) Recalculate(); }
}
