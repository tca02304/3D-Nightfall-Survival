using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Lightweight runtime placement registry shared by map resource spawners (Trees, Rocks, Ores)
/// during initial spot generation so distinct spawners do not stack large rocks inside tree trunks or ores.
/// Does not modify ChestManager or Village spawners.
/// </summary>
public static class WorldSpawnPlacementRegistry
{
    private struct PlacedFootprint
    {
        public float x;
        public float z;
        public float radius;
    }

    private static readonly List<PlacedFootprint> footprints = new List<PlacedFootprint>(1024);
    private static bool hookedSceneEvents;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnDomainReload()
    {
        footprints.Clear();
        hookedSceneEvents = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void EnsureSceneHooks()
    {
        if (hookedSceneEvents) return;
        hookedSceneEvents = true;
        SceneManager.sceneUnloaded += HandleSceneUnloaded;
    }

    private static void HandleSceneUnloaded(Scene scene)
    {
        footprints.Clear();
    }

    public static void Clear()
    {
        footprints.Clear();
    }

    public static int Count => footprints.Count;

    public static bool HasOverlap(Vector3 position, float clearanceRadius, int maxIndexExclusive = -1)
    {
        if (clearanceRadius <= 0.01f || footprints.Count == 0) return false;
        int limit = (maxIndexExclusive >= 0 && maxIndexExclusive < footprints.Count) ? maxIndexExclusive : footprints.Count;
        float x = position.x;
        float z = position.z;

        for (int i = 0; i < limit; i++)
        {
            PlacedFootprint fp = footprints[i];
            float minDist = clearanceRadius + fp.radius;
            float dx = x - fp.x;
            float dz = z - fp.z;
            if (dx * dx + dz * dz < minDist * minDist)
                return true;
        }
        return false;
    }

    public static void Register(Vector3 position, float clearanceRadius)
    {
        if (clearanceRadius <= 0.01f) return;
        EnsureSceneHooks();
        footprints.Add(new PlacedFootprint
        {
            x = position.x,
            z = position.z,
            radius = clearanceRadius
        });
    }
}
