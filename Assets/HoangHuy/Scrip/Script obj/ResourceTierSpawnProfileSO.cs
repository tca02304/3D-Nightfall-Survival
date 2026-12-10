using System;
using UnityEngine;

[Serializable]
public class WeightedResourceEntry
{
    [Tooltip("Readable resource label shown in the Inspector.")]
    public string resourceName;

    [Tooltip("Resource prefab to spawn.")]
    public GameObject prefab;

    [Tooltip("1-based resource tier aligned with ItemGameplayRules (1 = Common/Lowest, 6 = Highest/Rarest).")]
    [Min(1)] public int resourceTier = 1;

    [Tooltip("Relative spawn weight. Higher tier should have lower weight. Normalized automatically across all valid entries.")]
    [Min(0f)] public float spawnWeight = 10f;

    [Tooltip("Minimum horizontal distance (meters) between two instances of THIS same entry to prevent rare clustering.")]
    [Min(0f)] public float minSameTypeDistance = 8f;

    [Tooltip("Optional minimum guaranteed spawns for rare entries so a map seed never spawns 0 of a late-game tier.")]
    [Min(0)] public int minGuaranteedCount = 0;

    [Tooltip("Optional hard cap per spawner (0 = unlimited).")]
    [Min(0)] public int maxCountCap = 0;

    [Tooltip("Minimum uniform scale multiplier applied on spawn (1 = keep prefab scale).")]
    [Min(0.1f)] public float minScale = 1f;

    [Tooltip("Maximum uniform scale multiplier applied on spawn (1 = keep prefab scale).")]
    [Min(0.1f)] public float maxScale = 1f;

    public bool IsValid => prefab != null && spawnWeight > 0f;

    public float RollScale()
    {
        float lo = Mathf.Max(0.1f, Mathf.Min(minScale, maxScale));
        float hi = Mathf.Max(lo, Mathf.Max(minScale, maxScale));
        return Mathf.Approximately(lo, hi) ? lo : UnityEngine.Random.Range(lo, hi);
    }
}

[CreateAssetMenu(fileName = "ResourceTierSpawnProfile", menuName = "Scriptable Objects/Resource Tier Spawn Profile")]
public class ResourceTierSpawnProfileSO : ScriptableObject
{
    [Header("Tiered Probability Entries (Higher Tier = Lower Weight)")]
    public WeightedResourceEntry[] entries = Array.Empty<WeightedResourceEntry>();

    public static float GetTotalWeight(WeightedResourceEntry[] list)
    {
        if (list == null) return 0f;
        float total = 0f;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] != null && list[i].IsValid)
                total += list[i].spawnWeight;
        }
        return total;
    }

    public static float GetEntryProbabilityPercent(WeightedResourceEntry[] list, int index)
    {
        if (list == null || index < 0 || index >= list.Length || list[index] == null || !list[index].IsValid)
            return 0f;
        float total = GetTotalWeight(list);
        return total > 0f ? (list[index].spawnWeight / total) * 100f : 0f;
    }

    public static int FindNextGuaranteedIndex(WeightedResourceEntry[] list, int[] spawnedCounts)
    {
        if (list == null || spawnedCounts == null) return -1;
        // Place the rarest (highest tier / widest minSameTypeDistance) guaranteed entries first so they never get crowded out.
        int bestIndex = -1;
        int bestTier = -1;
        float bestSpacing = -1f;

        for (int i = 0; i < list.Length; i++)
        {
            WeightedResourceEntry entry = list[i];
            if (entry == null || !entry.IsValid) continue;
            if (entry.minGuaranteedCount <= 0) continue;
            if (spawnedCounts[i] >= entry.minGuaranteedCount) continue;
            if (entry.maxCountCap > 0 && spawnedCounts[i] >= entry.maxCountCap) continue;

            if (entry.resourceTier > bestTier ||
                (entry.resourceTier == bestTier && entry.minSameTypeDistance > bestSpacing))
            {
                bestTier = entry.resourceTier;
                bestSpacing = entry.minSameTypeDistance;
                bestIndex = i;
            }
        }
        return bestIndex;
    }

    public static int PickWeightedIndex(WeightedResourceEntry[] list, int[] spawnedCounts)
    {
        if (list == null || list.Length == 0) return -1;

        float totalWeight = 0f;
        for (int i = 0; i < list.Length; i++)
        {
            WeightedResourceEntry entry = list[i];
            if (entry == null || !entry.IsValid) continue;
            if (spawnedCounts != null && entry.maxCountCap > 0 && spawnedCounts[i] >= entry.maxCountCap) continue;
            totalWeight += entry.spawnWeight;
        }

        if (totalWeight <= 0f) return -1;

        float roll = UnityEngine.Random.value * totalWeight;
        float cumulative = 0f;
        int lastValid = -1;

        for (int i = 0; i < list.Length; i++)
        {
            WeightedResourceEntry entry = list[i];
            if (entry == null || !entry.IsValid) continue;
            if (spawnedCounts != null && entry.maxCountCap > 0 && spawnedCounts[i] >= entry.maxCountCap) continue;

            lastValid = i;
            cumulative += entry.spawnWeight;
            if (roll <= cumulative)
                return i;
        }

        return lastValid;
    }
}
