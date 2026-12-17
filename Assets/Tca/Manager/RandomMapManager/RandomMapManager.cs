using System.Collections;
using UnityEngine;

public class RandomMapManager : MonoBehaviour
{
    [Header("Cài đặt Map")]
    public GameObject[] mapPrefabs;

    [Header("Cài đặt Player")]
    public GameObject playerPrefab;
    [SerializeField, Min(0.1f)] private float spawnClearance = 0.5f;
    [SerializeField, Min(0.1f)] private float spawnWaitSeconds = 5f;

    [Header("Rương - ChestManager đặt sẵn trong Scene")]
    [SerializeField] private ChestManager chestManager;
    [SerializeField, Min(0.1f)] private float terrainWaitSeconds = 5f;

    public Vector3 LastResolvedSpawnPosition { get; private set; }
    public Quaternion LastResolvedSpawnRotation { get; private set; } = Quaternion.identity;
    public bool HasResolvedSpawnTransform { get; private set; }
    private GameObject activeSpawnedMap;

    private IEnumerator Start()
    {
        if (mapPrefabs == null || mapPrefabs.Length == 0 || playerPrefab == null)
        {
            Debug.LogError("[SAFE SPAWN] Missing map or player prefab.", this);
            yield break;
        }

        var mp = Nightfall.Multiplayer.NightfallMultiplayerManager.Instance;
        var activeRunner = FindFirstObjectByType<Fusion.NetworkRunner>();
        bool isMultiplayerRun = (mp != null && mp.ShouldOverrideSinglePlayerSpawn) ||
                                (activeRunner != null && activeRunner.IsRunning);

        if (isMultiplayerRun && mp != null && mp.SharedMapSeed != 0)
            Random.InitState(mp.SharedMapSeed);

        int index = Random.Range(0, mapPrefabs.Length);
        if (mapPrefabs[index] == null)
        {
            Debug.LogError($"[SAFE SPAWN] Map index {index} is null.", this);
            yield break;
        }

        GameObject spawnedMap = Instantiate(mapPrefabs[index], Vector3.zero, Quaternion.identity);
        activeSpawnedMap = spawnedMap;
        Debug.Log($"<color=#00FFFF><b>[SAFE SPAWN] MAP: {spawnedMap.name} | INDEX: {index}</b></color>", spawnedMap);

        // Let the map run its initial Start/Update before testing physics.
        yield return null;
        float deadline = Time.realtimeSinceStartup + spawnWaitSeconds;
        Transform spawnPoint = null;
        TerrainCollider ground = null;
        RaycastHit groundHit = default;
        bool found = false;
        string reason = "No active spawn point or terrain collider";

        CharacterController cc = playerPrefab.GetComponent<CharacterController>();
        if (cc == null)
        {
            Debug.LogError("[SAFE SPAWN] Player prefab has no CharacterController on its root.", playerPrefab);
            yield break;
        }

        while (Time.realtimeSinceStartup < deadline)
        {
            if (spawnedMap == null) yield break;
            spawnPoint = FindPlayerSpawnPoint(spawnedMap.transform);
            if (spawnPoint != null)
            {
                Physics.SyncTransforms();
                found = TryFindGround(spawnedMap, spawnPoint.position, out ground, out groundHit, out reason);
                if (found) break;
            }
            else reason = "No active PlayerSpawnPoint tag in selected map";
            yield return null;
        }

        if (!found)
        {
            Debug.LogError($"[SAFE SPAWN] CANCELLED: {spawnedMap.name}. {reason}. SpawnPoint: {(spawnPoint != null ? spawnPoint.position.ToString() : "missing")}", spawnedMap);
            yield break;
        }

        int playerLayer = playerPrefab.layer;
        int groundLayer = ground.gameObject.layer;
        bool ignored = Physics.GetIgnoreLayerCollision(playerLayer, groundLayer);
        if (ignored)
            Debug.LogWarning($"[SAFE SPAWN] Layer matrix ignores {LayerMask.LayerToName(playerLayer)} vs {LayerMask.LayerToName(groundLayer)}. Check collision overrides too.", ground);

        // Root must be upright. Preserve spawn yaw, not pitch/roll.
        Quaternion rotation = Quaternion.Euler(0f, spawnPoint.eulerAngles.y, 0f);
        Vector3 scale = playerPrefab.transform.localScale;
        float radius = cc.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float halfHeight = Mathf.Max(cc.height * Mathf.Abs(scale.y) * 0.5f, radius);
        Vector3 centerOffset = rotation * Vector3.Scale(cc.center, scale);
        float bottomOffset = halfHeight - centerOffset.y;
        Vector3 spawnPosition = new Vector3(spawnPoint.position.x, groundHit.point.y + bottomOffset + spawnClearance, spawnPoint.position.z);

        // Ensure the capsule bottom is also clear at nearby points on sloped terrain.
        float highest = groundHit.point.y;
        Vector3 centerXZ = spawnPosition + new Vector3(centerOffset.x, 0f, centerOffset.z);
        Vector3[] offsets = { Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back,
            new Vector3(1,0,1).normalized, new Vector3(-1,0,1).normalized,
            new Vector3(1,0,-1).normalized, new Vector3(-1,0,-1).normalized };
        foreach (Vector3 offset in offsets)
        {
            if (TryFindGround(spawnedMap, centerXZ + offset * radius, out _, out RaycastHit nearby, out _))
                highest = Mathf.Max(highest, nearby.point.y);
        }
        spawnPosition.y = highest + bottomOffset + spawnClearance;

        LastResolvedSpawnPosition = spawnPosition;
        LastResolvedSpawnRotation = rotation;
        HasResolvedSpawnTransform = true;

        Debug.Log($"<color=#00FF88><b>[SAFE SPAWN] GROUND FOUND</b></color>\nMap: {spawnedMap.name}\nMarker: {spawnPoint.name} {spawnPoint.position}\nCollider: {ground.name} | Layer: {LayerMask.LayerToName(groundLayer)}\nSurface Y: {groundHit.point.y:F2} | Highest sample: {highest:F2}\nBottom offset: {bottomOffset:F2}\nActual requested spawn: {spawnPosition}", spawnedMap);

        // In active multiplayer with Photon Fusion, ONLY NetworkRunner.Spawn() on StateAuthority spawns players.
        activeRunner = FindFirstObjectByType<Fusion.NetworkRunner>();
        if ((mp != null && mp.ShouldOverrideSinglePlayerSpawn) || (activeRunner != null && activeRunner.IsRunning))
        {
            StartCoroutine(BindChestTerrain(spawnedMap));
            yield break;
        }

        GameObject player = Instantiate(playerPrefab, spawnPosition, rotation);
        Physics.SyncTransforms();
        CharacterController runtimeCC = player.GetComponent<CharacterController>();
        Debug.Log($"<color=#00FF88><b>[SAFE SPAWN] PLAYER CREATED</b></color> Root: {player.transform.position} | Capsule bottom: {runtimeCC.bounds.min.y:F2}", player);

        StartCoroutine(BindChestTerrain(spawnedMap));
        yield return null;
        if (player != null)
            Debug.Log($"<color=#FFFF00><b>[SAFE SPAWN] NEXT FRAME</b></color> Root: {player.transform.position} | Bottom: {runtimeCC.bounds.min.y:F2} | Grounded: {runtimeCC.isGrounded}", player);
    }

    /// <summary>
    /// Computes a safe terrain-grounded spawn position at a nearby cluster offset (2-3m from base spawn),
    /// ensuring the capsule bottom clears sloped terrain so co-op players spawn side-by-side cleanly.
    /// </summary>
    public Vector3 ResolveClusterGroundPosition(Vector3 desiredWorldPos)
    {
        if (!HasResolvedSpawnTransform || activeSpawnedMap == null || playerPrefab == null)
            return desiredWorldPos;

        CharacterController cc = playerPrefab.GetComponent<CharacterController>();
        if (cc == null)
            return desiredWorldPos;

        Physics.SyncTransforms();
        if (!TryFindGround(activeSpawnedMap, desiredWorldPos, out _, out RaycastHit hit, out _))
            return new Vector3(desiredWorldPos.x, LastResolvedSpawnPosition.y, desiredWorldPos.z);

        Quaternion rotation = LastResolvedSpawnRotation;
        Vector3 scale = playerPrefab.transform.localScale;
        float radius = cc.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float halfHeight = Mathf.Max(cc.height * Mathf.Abs(scale.y) * 0.5f, radius);
        Vector3 centerOffset = rotation * Vector3.Scale(cc.center, scale);
        float bottomOffset = halfHeight - centerOffset.y;

        float highest = hit.point.y;
        Vector3 centerXZ = new Vector3(desiredWorldPos.x + centerOffset.x, 0f, desiredWorldPos.z + centerOffset.z);
        Vector3[] sampleDirs =
        {
            Vector3.right, Vector3.left, Vector3.forward, Vector3.back
        };
        for (int i = 0; i < sampleDirs.Length; i++)
        {
            if (TryFindGround(activeSpawnedMap, centerXZ + sampleDirs[i] * radius, out _, out RaycastHit nearby, out _))
                highest = Mathf.Max(highest, nearby.point.y);
        }

        return new Vector3(desiredWorldPos.x, highest + bottomOffset + spawnClearance, desiredWorldPos.z);
    }

    private static Transform FindPlayerSpawnPoint(Transform mapRoot)
    {
        Transform first = null;
        foreach (Transform child in mapRoot.GetComponentsInChildren<Transform>(true))
        {
            if (!child.gameObject.activeInHierarchy || !child.CompareTag("PlayerSpawnPoint")) continue;
            if (first == null) first = child;
            else Debug.LogWarning($"[SAFE SPAWN] Multiple active markers: {first.name}, {child.name}. Using first.", mapRoot);
        }
        return first;
    }

    private static bool TryFindGround(GameObject map, Vector3 point, out TerrainCollider selected, out RaycastHit best, out string reason)
    {
        selected = null;
        best = default;
        reason = "No enabled TerrainCollider at spawn XZ, or terrain ray missed (bounds/hole).";
        foreach (TerrainCollider tc in map.GetComponentsInChildren<TerrainCollider>())
        {
            if (!tc.enabled || tc.terrainData == null) continue;
            Bounds b = tc.bounds;
            if (point.x < b.min.x || point.x > b.max.x || point.z < b.min.z || point.z > b.max.z) continue;
            Vector3 origin = new Vector3(point.x, b.max.y + 10f, point.z);
            if (tc.Raycast(new Ray(origin, Vector3.down), out RaycastHit hit, b.size.y + 20f) &&
                (selected == null || hit.point.y > best.point.y))
            {
                selected = tc;
                best = hit;
            }
        }
        return selected != null;
    }

    // Existing chest integration retained from the supplied source.
    private IEnumerator BindChestTerrain(GameObject spawnedMap)
    {
        if (chestManager == null || !chestManager.isActiveAndEnabled)
        {
            ChestManager[] managers = FindObjectsByType<ChestManager>(FindObjectsSortMode.None);
            ChestManager mapFallback = null;
            for (int i = 0; i < managers.Length; i++)
            {
                ChestManager candidate = managers[i];
                if (candidate == null || !candidate.isActiveAndEnabled) continue;
                if (spawnedMap != null && candidate.transform.IsChildOf(spawnedMap.transform))
                {
                    if (mapFallback == null) mapFallback = candidate;
                    continue;
                }
                chestManager = candidate;
                break;
            }
            if (chestManager == null) chestManager = mapFallback;
        }

        if (chestManager == null)
        {
            Debug.LogError("[RandomMapManager] Không tìm thấy ChestManager trong Scene. Hãy tạo trước khi Play.", this);
            yield break;
        }

        float elapsed = 0f;
        Terrain runtimeTerrain = null;
        while (spawnedMap != null && elapsed < terrainWaitSeconds)
        {
            runtimeTerrain = spawnedMap.GetComponentInChildren<Terrain>(true);
            if (runtimeTerrain != null && runtimeTerrain.terrainData != null)
                break;

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (runtimeTerrain == null || runtimeTerrain.terrainData == null)
        {
            Debug.LogError("[RandomMapManager] Map runtime không có Unity Terrain. Chest chưa spawn; cần kiểm tra cấu trúc map.", this);
            yield break;
        }

        chestManager.Initialize(runtimeTerrain);
    }
}
