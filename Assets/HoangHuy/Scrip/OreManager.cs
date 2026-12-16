using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class OreSpawnData
{
    public string oreName;          // Tên loại quặng (để dễ quản lý trong Inspector)
    public GameObject orePrefab;    // Prefab của quặng
    public int spawnCount = 30;     // Số lượng muốn spawn trên map
}

public class OreManager : MonoBehaviour
{
    private class OreSpot
    {
        public Vector3 position;
        public Quaternion rotation;
        public GameObject prefab;
        public GameObject activeObj;
        public bool depleted;
        public float scaleMultiplier = 1f;
    }

    [Header("Terrain & Cấu hình vùng")]
    public Terrain terrain;
    [Tooltip("Tâm khu vực spawn quặng (Nếu trống sẽ lấy vị trí của GameObject này)")]
    public Transform centerPoint;
    public float spawnRadius = 150f; // Bán kính khu vực quặng xuất hiện
    public LayerMask groundLayers;   // Layer của Terrain hoặc mặt đất

    [Header("Kiểm tra va chạm tránh Làng")]
    public LayerMask obstacleLayers; // Chọn Layer "Village" để quặng không mọc đè lên nhà cửa
    public float checkOverlapRadius = 1.5f;

    [Header("Độ cao bù trừ")]
    public float spawnOffsetY = 0.1f; // Độ cao bù trừ để quặng bám sát mặt đất

    [Header("Tiered Probability Spawn (Inspector / ScriptableObject)")]
    [Tooltip("Bật để phân phối quặng theo xác suất tier trong ResourceTierSpawnProfileSO (tier càng cao càng hiếm & giãn cách xa hơn).")]
    [SerializeField] private bool useTierProbabilitySpawn = false;
    [SerializeField] private ResourceTierSpawnProfileSO tierSpawnProfile;
    [SerializeField, Min(1)] private int totalOreSpawnCount = 220;
    [SerializeField, Min(0f)] private float minOreDistance = 5f;
    [SerializeField, Range(5f, 60f)] private float maxSlopeAngle = 25f;
    [SerializeField, Min(0f)] private float crossSpawnerClearance = 2.4f;
    [SerializeField] private bool useCrossSpawnerRegistry = true;

    [Header("Danh sách tất cả các loại Quặng (Fallback khi tắt Tiered Probability Spawn)")]
    public OreSpawnData[] oreList;   // Bạn có thể thêm/bớt và chỉnh số lượng thoải mái ở đây

    [Header("Pool & Ẩn/Hiện theo khoảng cách Player")]
    [SerializeField] private Transform player;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private float visibleSpawnRadius = 120f;
    [SerializeField] private float visibleDespawnRadius = 145f;
    [SerializeField] private float checkInterval = 0.25f;
    [SerializeField] private int prewarmPerType = 8;

    private readonly List<OreSpot> spots = new List<OreSpot>();
    private readonly Dictionary<GameObject, Queue<GameObject>> pools = new Dictionary<GameObject, Queue<GameObject>>();
    private readonly Dictionary<GameObject, OreSpot> objToSpot = new Dictionary<GameObject, OreSpot>();
    private readonly Dictionary<GameObject, Vector3> prefabBaseScales = new Dictionary<GameObject, Vector3>();
    private float timer;
    private bool didInitialRefresh;

    public int TotalSpotCount => spots.Count;
    public ResourceTierSpawnProfileSO TierSpawnProfile => tierSpawnProfile;
    public bool UsesTierProbabilitySpawn => useTierProbabilitySpawn && tierSpawnProfile != null;

    public Dictionary<GameObject, int> GetSpotCountsByPrefab()
    {
        var counts = new Dictionary<GameObject, int>();
        for (int i = 0; i < spots.Count; i++)
        {
            GameObject p = spots[i].prefab;
            if (p == null) continue;
            counts.TryGetValue(p, out int c);
            counts[p] = c + 1;
        }
        return counts;
    }

    public float GetMinimumSamePrefabDistance(GameObject prefab)
    {
        if (prefab == null) return float.PositiveInfinity;
        float minSqr = float.PositiveInfinity;
        for (int i = 0; i < spots.Count; i++)
        {
            if (spots[i].prefab != prefab) continue;
            for (int j = i + 1; j < spots.Count; j++)
            {
                if (spots[j].prefab != prefab) continue;
                Vector3 d = spots[i].position - spots[j].position;
                d.y = 0f;
                if (d.sqrMagnitude < minSqr) minSqr = d.sqrMagnitude;
            }
        }
        return float.IsPositiveInfinity(minSqr) ? float.PositiveInfinity : Mathf.Sqrt(minSqr);
    }

    private void Start()
    {
        if (visibleDespawnRadius < visibleSpawnRadius)
        {
            visibleDespawnRadius = visibleSpawnRadius + 8f;
        }

        if (terrain == null)
        {
            terrain = GetComponentInParent<Terrain>() ?? Terrain.activeTerrain;
        }

        PrewarmAllPools();
        GenerateAllOreSpots();
    }

    private void Update()
    {
        if (spots.Count == 0) return;
        if (!EnsurePlayer()) return;

        if (!didInitialRefresh)
        {
            didInitialRefresh = true;
            timer = 0f;
            RefreshOres();
            return;
        }

        timer += Time.deltaTime;
        if (timer >= checkInterval)
        {
            timer = 0f;
            RefreshOres();
        }
    }

    private void EnsurePool(GameObject prefab)
    {
        if (prefab != null)
        {
            if (!pools.ContainsKey(prefab))
                pools[prefab] = new Queue<GameObject>();
            if (!prefabBaseScales.ContainsKey(prefab))
                prefabBaseScales[prefab] = prefab.transform.localScale;
        }
    }

    private void PrewarmAllPools()
    {
        if (prewarmPerType <= 0) return;

        if (useTierProbabilitySpawn && tierSpawnProfile != null && tierSpawnProfile.entries != null && tierSpawnProfile.entries.Length > 0)
        {
            var prewarmed = new HashSet<GameObject>();
            for (int i = 0; i < tierSpawnProfile.entries.Length; i++)
            {
                WeightedResourceEntry entry = tierSpawnProfile.entries[i];
                if (entry == null || !entry.IsValid || !prewarmed.Add(entry.prefab)) continue;
                EnsurePool(entry.prefab);
                int toCreate = Mathf.Max(1, Mathf.Min(prewarmPerType, Mathf.Max(2, totalOreSpawnCount / 6)));
                for (int k = 0; k < toCreate; k++)
                {
                    GameObject obj = Instantiate(entry.prefab, transform);
                    obj.SetActive(false);
                    pools[entry.prefab].Enqueue(obj);
                }
            }
            return;
        }

        if (oreList == null) return;

        foreach (var oreData in oreList)
        {
            if (oreData == null || oreData.orePrefab == null || oreData.spawnCount <= 0) continue;
            EnsurePool(oreData.orePrefab);

            int toCreate = Mathf.Min(prewarmPerType, oreData.spawnCount);
            for (int i = 0; i < toCreate; i++)
            {
                GameObject obj = Instantiate(oreData.orePrefab, transform);
                obj.SetActive(false);
                pools[oreData.orePrefab].Enqueue(obj);
            }
        }
    }

    private bool IsTooCloseToAnySpot(Vector3 candidate, float minDistSqr)
    {
        if (minDistSqr <= 0.0001f) return false;
        for (int i = 0; i < spots.Count; i++)
        {
            Vector3 d = spots[i].position - candidate;
            d.y = 0f;
            if (d.sqrMagnitude < minDistSqr) return true;
        }
        return false;
    }

    private bool IsTooCloseToSamePrefab(Vector3 candidate, GameObject prefab, float minSameDist)
    {
        if (prefab == null || minSameDist <= 0.01f) return false;
        float minDistSqr = minSameDist * minSameDist;
        for (int i = 0; i < spots.Count; i++)
        {
            if (spots[i].prefab != prefab) continue;
            Vector3 d = spots[i].position - candidate;
            d.y = 0f;
            if (d.sqrMagnitude < minDistSqr) return true;
        }
        return false;
    }

    public void GenerateAllOreSpots()
    {
        spots.Clear();

        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("Chưa gán Terrain vào OreManager!");
            return;
        }

        if (useTierProbabilitySpawn && tierSpawnProfile != null && tierSpawnProfile.entries != null &&
            ResourceTierSpawnProfileSO.GetTotalWeight(tierSpawnProfile.entries) > 0f)
        {
            GenerateTieredOreSpots(tierSpawnProfile.entries, Mathf.Max(1, totalOreSpawnCount));
            return;
        }

        if (oreList == null || oreList.Length == 0)
        {
            Debug.LogWarning("Danh sách quặng (Ore List) đang trống!");
            return;
        }

        foreach (var oreData in oreList)
        {
            if (oreData != null && oreData.orePrefab != null && oreData.spawnCount > 0)
            {
                GenerateOreSpotsForType(oreData.orePrefab, oreData.spawnCount);
            }
        }
    }

    private void GenerateTieredOreSpots(WeightedResourceEntry[] entries, int targetCount)
    {
        Vector3 terrainOrigin = terrain.transform.position;
        Vector3 terrainSize = terrain.terrainData.size;
        Vector3 spawnCenter = centerPoint != null
            ? centerPoint.position
            : terrainOrigin + new Vector3(terrainSize.x * 0.5f, 0f, terrainSize.z * 0.5f);

        float minDistSqr = minOreDistance * minOreDistance;
        int[] spawnedCounts = new int[entries.Length];
        int created = 0;
        int maxAttempts = targetCount * 28;
        int attempts = 0;

        while (created < targetCount && attempts < maxAttempts)
        {
            attempts++;

            int chosenIndex = ResourceTierSpawnProfileSO.FindNextGuaranteedIndex(entries, spawnedCounts);
            if (chosenIndex < 0)
                chosenIndex = ResourceTierSpawnProfileSO.PickWeightedIndex(entries, spawnedCounts);
            if (chosenIndex < 0) break;

            WeightedResourceEntry entry = entries[chosenIndex];
            if (entry == null || entry.prefab == null) continue;

            Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
            float randomX = spawnCenter.x + randomCircle.x;
            float randomZ = spawnCenter.z + randomCircle.y;

            if (randomX < terrainOrigin.x + 2f || randomX > terrainOrigin.x + terrainSize.x - 2f ||
                randomZ < terrainOrigin.z + 2f || randomZ > terrainOrigin.z + terrainSize.z - 2f)
                continue;

            float rayOriginY = terrainOrigin.y + terrainSize.y + 100f;
            Vector3 rayOrigin = new Vector3(randomX, rayOriginY, randomZ);

            if (!Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, Mathf.Infinity, groundLayers))
                continue;

            if (Vector3.Angle(hit.normal, Vector3.up) >= maxSlopeAngle)
                continue;

            Vector3 spawnPosition = hit.point + new Vector3(0f, spawnOffsetY, 0f);

            if (obstacleLayers.value != 0 && checkOverlapRadius > 0f &&
                Physics.CheckSphere(spawnPosition, checkOverlapRadius, obstacleLayers))
                continue;

            if (IsTooCloseToAnySpot(spawnPosition, minDistSqr))
                continue;

            if (entry.minSameTypeDistance > 0.01f &&
                IsTooCloseToSamePrefab(spawnPosition, entry.prefab, entry.minSameTypeDistance))
                continue;

            float scaleMult = entry.RollScale();
            if (useCrossSpawnerRegistry && crossSpawnerClearance > 0.01f &&
                WorldSpawnPlacementRegistry.HasOverlap(spawnPosition, crossSpawnerClearance * Mathf.Clamp(scaleMult, 0.75f, 2f)))
                continue;

            EnsurePool(entry.prefab);
            Quaternion randomRotation = Quaternion.Euler(
                Random.Range(-5f, 5f),
                Random.Range(0f, 360f),
                Random.Range(-5f, 5f)
            );

            spots.Add(new OreSpot
            {
                position = spawnPosition,
                rotation = randomRotation,
                prefab = entry.prefab,
                scaleMultiplier = scaleMult
            });

            if (useCrossSpawnerRegistry && crossSpawnerClearance > 0.01f)
            {
                WorldSpawnPlacementRegistry.Register(spawnPosition, crossSpawnerClearance * Mathf.Clamp(scaleMult, 0.75f, 2f));
            }

            spawnedCounts[chosenIndex]++;
            created++;
        }

        Debug.Log($"[OreManager] Tiered spawn hoàn tất: {created}/{targetCount} điểm quặng trên map.");
    }

    private void GenerateOreSpotsForType(GameObject prefab, int totalCount)
    {
        EnsurePool(prefab);
        int created = 0;
        int maxAttempts = totalCount * 16;
        int attempts = 0;
        Vector3 terrainOrigin = terrain.transform.position;
        Vector3 terrainSize = terrain.terrainData.size;
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : transform.position;
        float minDistSqr = minOreDistance * minOreDistance;

        while (created < totalCount && attempts < maxAttempts)
        {
            attempts++;

            // 1. Random tọa độ X, Z hình tròn quanh tâm
            Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
            float randomX = spawnCenter.x + randomCircle.x;
            float randomZ = spawnCenter.z + randomCircle.y;

            if (randomX < terrainOrigin.x + 2f || randomX > terrainOrigin.x + terrainSize.x - 2f ||
                randomZ < terrainOrigin.z + 2f || randomZ > terrainOrigin.z + terrainSize.z - 2f)
                continue;

            // 2. Bắn Raycast lấy độ cao mặt đất
            float rayOriginY = terrainOrigin.y + terrainSize.y + 100f;
            Vector3 rayOrigin = new Vector3(randomX, rayOriginY, randomZ);

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, Mathf.Infinity, groundLayers))
            {
                // Độ dốc dưới maxSlopeAngle
                if (Vector3.Angle(hit.normal, Vector3.up) < maxSlopeAngle)
                {
                    Vector3 spawnPosition = hit.point + new Vector3(0f, spawnOffsetY, 0f);

                    // 3. Né khu vực làng mạc & chống chồng lấn
                    if ((obstacleLayers.value == 0 || !Physics.CheckSphere(spawnPosition, checkOverlapRadius, obstacleLayers)) &&
                        !IsTooCloseToAnySpot(spawnPosition, minDistSqr) &&
                        (!useCrossSpawnerRegistry || crossSpawnerClearance <= 0.01f || !WorldSpawnPlacementRegistry.HasOverlap(spawnPosition, crossSpawnerClearance)))
                    {
                        Quaternion randomRotation = Quaternion.Euler(
                            Random.Range(-5f, 5f),
                            Random.Range(0f, 360f),
                            Random.Range(-5f, 5f)
                        );

                        spots.Add(new OreSpot
                        {
                            position = spawnPosition,
                            rotation = randomRotation,
                            prefab = prefab,
                            scaleMultiplier = 1f
                        });

                        if (useCrossSpawnerRegistry && crossSpawnerClearance > 0.01f)
                            WorldSpawnPlacementRegistry.Register(spawnPosition, crossSpawnerClearance);

                        created++;
                    }
                }
            }
        }

        Debug.Log($"Đã sinh thành công {created}/{totalCount} điểm quặng: {prefab.name}");
    }

    private bool EnsurePlayer()
    {
        if (player != null && player.gameObject.activeInHierarchy)
        {
            return true;
        }

        if (!string.IsNullOrEmpty(playerTag))
        {
            GameObject found = GameObject.FindGameObjectWithTag(playerTag);
            if (found != null)
            {
                player = found.transform;
                return true;
            }
        }

        return false;
    }

    private void RefreshOres()
    {
        float spawnSqr = visibleSpawnRadius * visibleSpawnRadius;
        float despawnSqr = visibleDespawnRadius * visibleDespawnRadius;
        Vector3 pPos = player.position;

        foreach (OreSpot spot in spots)
        {
            if (spot.depleted) continue;

            if (spot.activeObj == null && objToSpot.Count > 0)
            {
                List<GameObject> staleKeys = null;
                foreach (var pair in objToSpot)
                {
                    if (pair.Value == spot || pair.Key == null)
                    {
                        if (staleKeys == null) staleKeys = new List<GameObject>();
                        staleKeys.Add(pair.Key);
                    }
                }
                if (staleKeys != null)
                {
                    foreach (var key in staleKeys) objToSpot.Remove(key);
                }
            }

            float distSqr = (spot.position - pPos).sqrMagnitude;

            if (spot.activeObj == null && distSqr <= spawnSqr)
            {
                GameObject obj = GetFromPool(spot.prefab);
                if (obj == null) continue;

                obj.transform.SetPositionAndRotation(spot.position, spot.rotation);
                Vector3 baseScale = prefabBaseScales.TryGetValue(spot.prefab, out Vector3 cachedScale)
                    ? cachedScale
                    : spot.prefab.transform.localScale;
                obj.transform.localScale = baseScale * spot.scaleMultiplier;
                obj.SetActive(true);
                spot.activeObj = obj;
                objToSpot[obj] = spot;
            }
            else if (spot.activeObj != null && distSqr > despawnSqr)
            {
                ReleaseSpot(spot);
            }
        }
    }

    private GameObject GetFromPool(GameObject prefab)
    {
        if (prefab == null) return null;
        EnsurePool(prefab);
        Queue<GameObject> queue = pools[prefab];

        while (queue.Count > 0)
        {
            GameObject item = queue.Dequeue();
            if (item != null) return item;
        }

        return Instantiate(prefab, transform);
    }

    private void ReleaseSpot(OreSpot spot)
    {
        if (spot.activeObj != null)
        {
            GameObject obj = spot.activeObj;
            obj.SetActive(false);
            objToSpot.Remove(obj);
            spot.activeObj = null;

            if (spot.prefab != null)
            {
                EnsurePool(spot.prefab);
                pools[spot.prefab].Enqueue(obj);
            }
            else
            {
                Destroy(obj);
            }
        }
    }

    public bool MarkOreDepleted(GameObject oreInstance)
    {
        if (oreInstance == null) return false;
        // Walk up parent chain so child-mounted TreeHealths (Gold, Mithr, Adamatite) resolve to the pooled root cleanly.
        Transform current = oreInstance.transform;
        while (current != null && current != transform)
        {
            if (objToSpot.TryGetValue(current.gameObject, out OreSpot spot))
            {
                spot.depleted = true;
                ReleaseSpot(spot);
                return true;
            }
            current = current.parent;
        }
        return false;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : transform.position;
        Gizmos.color = Color.gray;
        Gizmos.DrawWireSphere(spawnCenter, spawnRadius);
    }
}
