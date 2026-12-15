using System;
using System.Collections.Generic;
using UnityEngine;

public enum GameplayItemKind { Unknown, Material, Weapon, Tool, Consumable, Armor }
public enum GatheringKind { None, Axe, Pickaxe }

public enum GatherValidationStatus
{
    Allowed,
    UnknownResource,
    WrongToolType,
    UnderTier
}

public static class ItemGameplayRules
{
    // 1-based resource tiers aligned with the 5 tool tiers (Wood=1, Steel=2, Gold=3, Mithril=4, Adamantite=5).
    // Progression rule: a tool of tier T can harvest resources with resourceTier <= T + 1.
    // Example: Wood Pickaxe (Tier 1) harvests up to Iron Ore (Tier 2), blocked on Gold Ore (Tier 3).
    private static readonly Dictionary<string, int> OreTiers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        { "stone", 1 },
        { "coal", 1 },
        { "iron_ore", 2 },
        { "gold_ore", 3 },
        { "mithril_ore", 4 },
        { "adamantite_ore", 5 },
        { "obamium_ore", 6 },
        { "chunkium_ore", 6 }
    };

    private static readonly Dictionary<string, int> WoodTiers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        { "wood", 1 },
        { "wood_birch", 2 },
        { "wood_fir", 3 },
        { "wood_oak", 4 },
        { "wood_dark_oak", 5 }
    };

    private static readonly string[] TierPrefixes = { "wood", "steel", "gold", "mithril", "adamantite" };
    private static readonly string[] TierDisplayNames = { "Bare Hand", "Wood", "Steel", "Gold", "Mithril", "Adamantite" };

    // Map the existing string-based catalog type to a strict gameplay enum.
    public static GameplayItemKind GetKind(ItemData item)
    {
        if (item == null || !Enum.TryParse(item.type, true, out GameplayItemKind kind) || !Enum.IsDefined(typeof(GameplayItemKind), kind)) return GameplayItemKind.Unknown;
        return kind;
    }

    // Identify ranged bows vs melee weapons so powerups (Orange Juice, Juice) apply accurately.
    public static bool IsBow(ItemData item)
    {
        if (GetKind(item) != GameplayItemKind.Weapon || item == null) return false;
        return !string.IsNullOrEmpty(item.itemCode) &&
               item.itemCode.IndexOf("bow", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static bool IsMeleeWeapon(ItemData item)
    {
        return GetKind(item) == GameplayItemKind.Weapon && !IsBow(item);
    }

    // Identify the matching tool category without accidentally treating a weapon as a tool.
    public static GatheringKind GetToolKind(ItemData item)
    {
        if (GetKind(item) != GameplayItemKind.Tool || item.toolStat == null) return GatheringKind.None;
        if (string.Equals(item.toolStat.toolType, "Axe", StringComparison.OrdinalIgnoreCase)) return GatheringKind.Axe;
        if (string.Equals(item.toolStat.toolType, "Pickaxe", StringComparison.OrdinalIgnoreCase)) return GatheringKind.Pickaxe;
        return GatheringKind.None;
    }

    // Read the catalog tier (1..5), with a stable ItemCode fallback for old assets.
    public static int GetToolTier(ItemData item)
    {
        if (GetToolKind(item) == GatheringKind.None) return 0;
        if (item.toolStat.toolTier > 0) return item.toolStat.toolTier;
        for (int i = 0; i < TierPrefixes.Length; i++)
            if (item.itemCode != null && item.itemCode.StartsWith(TierPrefixes[i] + "_", StringComparison.OrdinalIgnoreCase)) return i + 1;
        return 0;
    }

    // Authoritative max durability from existing ToolStatData / WeaponStatData assets. Returns 0 for non-durable items.
    public static int GetMaxDurability(ItemData item)
    {
        if (item == null) return 0;
        var kind = GetKind(item);
        if (kind == GameplayItemKind.Tool && item.toolStat != null)
            return Mathf.Max(0, item.toolStat.durability);
        if (kind == GameplayItemKind.Weapon && item.weaponStat != null)
            return Mathf.Max(0, item.weaponStat.durability);
        return 0;
    }

    public static bool HasDurability(ItemData item) => GetMaxDurability(item) > 0;

    // Resolve the resource family and 1-based resource tier.
    public static bool TryGetResource(string code, out GatheringKind kind, out int resourceTier)
    {
        kind = GatheringKind.None;
        resourceTier = 0;
        if (string.IsNullOrWhiteSpace(code)) return false;
        string trimmed = code.Trim();
        if (OreTiers.TryGetValue(trimmed, out resourceTier)) { kind = GatheringKind.Pickaxe; return true; }
        if (WoodTiers.TryGetValue(trimmed, out resourceTier)) { kind = GatheringKind.Axe; return true; }
        resourceTier = 0;
        return false;
    }

    // Minimum tool tier needed so that resourceTier <= toolTier + 1.
    // Tier 1 basic wood allows bare hand / stone (tier 0) so players can never softlock;
    // all ores (including Coal/Boulder) require at least a Tier 1 Wood Pickaxe.
    public static int GetMinimumToolTier(GatheringKind kind, int resourceTier)
    {
        if (resourceTier <= 0) return 0;
        if (kind == GatheringKind.Axe && resourceTier <= 1) return 0;
        return Mathf.Max(1, resourceTier - 1);
    }

    public static GatherValidationStatus EvaluateGather(
        ItemData held,
        string resourceCode,
        out GatheringKind requiredKind,
        out int resourceTier,
        out int requiredMinToolTier,
        out int heldToolTier)
    {
        requiredKind = GatheringKind.None;
        resourceTier = 0;
        requiredMinToolTier = 0;
        heldToolTier = 0;

        if (!TryGetResource(resourceCode, out requiredKind, out resourceTier))
            return GatherValidationStatus.UnknownResource;

        requiredMinToolTier = GetMinimumToolTier(requiredKind, resourceTier);

        // Tier 1 basic wood (Poplar/Bush) can be harvested with a picked-up Stone to avoid early-game deadlock,
        // while bare hand (held == null) is strictly forbidden from chopping trees or mining rocks.
        if (requiredKind == GatheringKind.Axe && resourceTier <= 1)
        {
            if (held != null && string.Equals(held.itemCode, "stone", StringComparison.OrdinalIgnoreCase))
                return GatherValidationStatus.Allowed;
        }

        GatheringKind heldKind = GetToolKind(held);
        if (heldKind != requiredKind)
            return GatherValidationStatus.WrongToolType;

        heldToolTier = GetToolTier(held);
        if (heldToolTier <= 0 || resourceTier > heldToolTier + 1)
            return GatherValidationStatus.UnderTier;

        return GatherValidationStatus.Allowed;
    }

    // Strict check: rejects wrong tool category or resourceTier > toolTier + 1 before any damage/proc.
    public static bool CanGather(ItemData held, string resourceCode)
    {
        return EvaluateGather(held, resourceCode, out _, out _, out _, out _) == GatherValidationStatus.Allowed;
    }

    // Return raw gathering power; invalid/under-tier tools always yield strictly zero.
    public static float GetBaseGatherDamage(ItemData held, string resourceCode)
    {
        if (EvaluateGather(held, resourceCode, out var requiredKind, out int resourceTier, out _, out _) != GatherValidationStatus.Allowed)
            return 0f;

        if (held != null && string.Equals(held.itemCode, "stone", StringComparison.OrdinalIgnoreCase))
            return (requiredKind == GatheringKind.Axe && resourceTier <= 1) ? 1f : 0f;

        return held.toolStat != null ? Mathf.Max(0, held.toolStat.toolPower) : 0f;
    }

    public static string GetTierName(int tier)
    {
        if (tier >= 0 && tier < TierDisplayNames.Length)
            return TierDisplayNames[tier];
        return "Tier " + tier;
    }

    public static string GetRequiredToolDisplay(GatheringKind kind, int minToolTier)
    {
        string toolLabel = kind == GatheringKind.Pickaxe ? "Pickaxe" : "Axe";
        if (minToolTier <= 0)
            return kind == GatheringKind.Axe ? "Stone or Wood Axe" : toolLabel;
        return $"{GetTierName(minToolTier)} {toolLabel} (Tier {minToolTier}+)";
    }

    public static string GetResourceDisplayName(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "Resource";
        if (ItemDatabase.Instance != null && ItemDatabase.Instance.Catalog != null)
        {
            var def = ItemDatabase.Instance.Catalog.GetByCode(code);
            if (def != null && !string.IsNullOrWhiteSpace(def.DisplayName))
                return def.DisplayName;
        }
        return code.Replace("_", " ");
    }
}
