using System;
using System.Collections.Generic;
using Nightfall.Stats;
using UnityEngine;

[Serializable]
public sealed class EquipmentSnapshot
{
    public int[] armorIds = new int[4];
    public int[] armorDurabilities = new int[4];
}

// One equipped item per body slot; owns item transfers atomically with InventoryManager.
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerStatProvider))]
public sealed class PlayerEquipment : MonoBehaviour
{
    private readonly int[] ids = new int[4];
    private readonly int[] durabilities = new int[4];
    private readonly int[] maxDurabilities = new int[4];
    private PlayerStatProvider stats;
    public event Action Changed;

    private void Awake() => stats = GetComponent<PlayerStatProvider>();

    public int GetId(ArmorSlot slot) => ids[(int)slot];

    public ItemDefinitionSO GetDefinition(ArmorSlot slot) =>
        ItemDatabase.Instance != null ? ItemDatabase.Instance.GetDefinitionById(GetId(slot)) : null;

    public void GetDurability(ArmorSlot slot, out int current, out int max)
    {
        int idx = (int)slot;
        current = durabilities[idx];
        max = maxDurabilities[idx];
    }

    private static ItemDefinitionSO Resolve(int id) =>
        ItemDatabase.Instance != null ? ItemDatabase.Instance.GetDefinitionById(id) : null;

    private static bool Valid(ItemDefinitionSO d, ArmorSlot slot) =>
        d != null && d.IsActive && d.MaxStack == 1 &&
        string.Equals(d.ItemType, "Armor", StringComparison.OrdinalIgnoreCase) &&
        d.Armor != null && d.Armor.slot == slot;

    private static void Write(InventorySlotData dst, ItemDefinitionSO d, int currentDurability, int maxDurability)
    {
        dst.Clear();
        if (d == null) return;
        dst.ItemId = d.ItemId;
        dst.ItemCode = d.ItemCode;
        dst.ItemName = d.DisplayName;
        dst.Amount = 1;
        dst.MaxStack = 1;
        ItemData itemData = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(d.ItemId) : null;
        int resolvedMax = maxDurability > 0 ? maxDurability : ItemGameplayRules.GetMaxDurability(itemData);
        if (resolvedMax > 0)
        {
            dst.MaxDurability = resolvedMax;
            dst.CurrentDurability = currentDurability > 0 ? Mathf.Clamp(currentDurability, 1, resolvedMax) : resolvedMax;
        }
        else
        {
            dst.MaxDurability = 0;
            dst.CurrentDurability = 0;
        }
    }

    private void SetEquipped(ArmorSlot slot, ItemDefinitionSO d, int currentDurability, int maxDurability)
    {
        int idx = (int)slot;
        if (d == null)
        {
            ids[idx] = 0;
            durabilities[idx] = 0;
            maxDurabilities[idx] = 0;
            return;
        }

        ids[idx] = d.ItemId;
        ItemData itemData = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(d.ItemId) : null;
        int resolvedMax = maxDurability > 0 ? maxDurability : ItemGameplayRules.GetMaxDurability(itemData);
        if (resolvedMax > 0)
        {
            maxDurabilities[idx] = resolvedMax;
            durabilities[idx] = currentDurability > 0 ? Mathf.Clamp(currentDurability, 1, resolvedMax) : resolvedMax;
        }
        else
        {
            maxDurabilities[idx] = 0;
            durabilities[idx] = 0;
        }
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
        var old = GetDefinition(slot);
        if (old == null) return false;
        GetDurability(slot, out int oldCur, out int oldMax);
        Write(inv.CursorSlot, old, oldCur, oldMax);
        SetEquipped(slot, null, 0, 0);
        Publish(inv);
        return true;
    }

    private bool Swap(InventorySlotData source, ArmorSlot slot, InventoryManager inv)
    {
        if (source == null || source.isEmpty() || source.Amount != 1) return false;
        var next = Resolve(source.ItemId);
        if (!Valid(next, slot)) return false;
        var previous = GetDefinition(slot);
        if (GetId(slot) != 0 && previous == null) return false;

        int nextCur = source.CurrentDurability;
        int nextMax = source.MaxDurability;
        GetDurability(slot, out int prevCur, out int prevMax);

        SetEquipped(slot, next, nextCur, nextMax);
        Write(source, previous, prevCur, prevMax);
        Publish(inv);
        return true;
    }

    public bool TryUnequipToInventory(ArmorSlot slot)
    {
        var inv = InventoryManager.Instance;
        var old = GetDefinition(slot);
        if (inv == null || old == null || !inv.CursorSlot.isEmpty() || DraggableItem.ActiveDrag != null) return false;
        for (int i = 0; i < inv.InventorySize && i < inv.Slots.Count; i++)
        {
            if (!inv.Slots[i].isEmpty()) continue;
            GetDurability(slot, out int oldCur, out int oldMax);
            Write(inv.Slots[i], old, oldCur, oldMax);
            SetEquipped(slot, null, 0, 0);
            Publish(inv);
            return true;
        }
        return false;
    }

    // Keep equipment unchanged until a valid destination is released.
    public bool TryMoveToInventorySlot(ArmorSlot slot, int index, int expectedId)
    {
        var inv = InventoryManager.Instance;
        if (inv == null || !inv.CursorSlot.isEmpty() || DraggableItem.ActiveDrag != null ||
            index < 0 || index >= inv.Slots.Count || GetId(slot) != expectedId) return false;
        var old = GetDefinition(slot);
        var target = inv.Slots[index];
        if (old == null || target == null) return false;
        if (target.isEmpty())
        {
            GetDurability(slot, out int oldCur, out int oldMax);
            Write(target, old, oldCur, oldMax);
            SetEquipped(slot, null, 0, 0);
            Publish(inv);
            return true;
        }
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

        SetEquipped(slot, null, 0, 0);
        Publish(inv);
        return true;
    }

    public EquipmentSnapshot Capture()
    {
        var snap = new EquipmentSnapshot
        {
            armorIds = new int[ids.Length],
            armorDurabilities = new int[durabilities.Length]
        };
        for (int i = 0; i < ids.Length; i++)
        {
            snap.armorIds[i] = ids[i];
            snap.armorDurabilities[i] = maxDurabilities[i] > 0 ? durabilities[i] : -1;
        }
        return snap;
    }

    public bool TryRestore(EquipmentSnapshot snapshot)
    {
        if (snapshot == null || snapshot.armorIds == null || snapshot.armorIds.Length != ids.Length)
            return false;

        var resolvedDefs = new ItemDefinitionSO[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            int id = snapshot.armorIds[i];
            if (id == 0) continue;
            var d = Resolve(id);
            if (!Valid(d, (ArmorSlot)i)) return false;
            resolvedDefs[i] = d;
        }

        for (int i = 0; i < ids.Length; i++)
        {
            int savedDur = (snapshot.armorDurabilities != null && i < snapshot.armorDurabilities.Length)
                ? snapshot.armorDurabilities[i]
                : -1;
            SetEquipped((ArmorSlot)i, resolvedDefs[i], savedDur, 0);
        }

        Recalculate();
        Changed?.Invoke();
        return true;
    }

    private void Publish(InventoryManager inv)
    {
        Recalculate();
        inv.NotifyChanged();
        Changed?.Invoke();
    }

    private void Recalculate()
    {
        if (stats == null) stats = GetComponent<PlayerStatProvider>();
        if (stats == null) return;
        var mods = new List<StatModifier>();
        ArmorTier tier = default;
        bool full = true;
        float defense = 0;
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
