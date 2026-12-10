using System.Collections.Generic;
using UnityEngine;

public interface ITreeInteractable
{
    void OnTreeClicked(TreeSpawner spawner, GameObject treeInstance);
}

public class TreeSpawner : MonoBehaviour
{
    private class TreeSpot
    {
        public Vector3 position;
        public Quaternion rotation;
        public GameObject prefab;
        public GameObject activeObj;
        public bool depleted;
        public int entryIndex = -1;
        public float scaleMultiplier = 1f;
    }

    [Header("Terrain & Prefabs")]
    public Terrain terrain;
    public GameObject[] treePrefabs;

    [Header("Tiered Probability Spawn (Optional — ScriptableObject or Inline)")]
    [Tooltip("Optional ScriptableObject defining per-tier spawn weights and per-type spacing. Overrides uniform treePrefabs when assigned.")]
    [SerializeField] private ResourceTierSpawnProfileSO tierSpawnProfile;
    [Tooltip("Optional inline weighted entries if no tierSpawnProfile asset is assigned.")]
    [SerializeField] private WeightedResourceEntry[] weightedPrefabs;
    [Tooltip("Apply minGuaranteedCount from the weighted entries on this spawner.")]
    [SerializeField] private bool applyGuaranteedCounts = true;
    [SerializeField, Range(5f, 60f)] private float maxSlopeAngle = 30f;
    [Tooltip("Clearance radius registered in WorldSpawnPlacementRegistry to prevent overlapping with other spawners (trees/rocks/ores).")]
    [SerializeField, Min(0f)] private float crossSpawnerClearance = 2.2f;
    [SerializeField] private bool useCrossSpawnerRegistry = true;

    [Header("Cluster Spawn Settings (Optional — e.g. Rock Clusters)")]
    [SerializeField] private bool allowClusterSpawn = false;
    [SerializeField, Min(1)] private int clusterMinSize = 2;
    [SerializeField, Min(1)] private int clusterMaxSize = 4;
    [SerializeField, Min(0.5f)] private float clusterSpreadRadius = 7.5f;
    [SerializeField, Min(0.5f)] private float clusterMemberMinDistance = 2.6f;
    [Tooltip("Subtle ground-slope tilt (recommended for rocks/boulders; keep false for trees).")]
    [SerializeField] private bool alignSubtleSlopeTilt = false;

    [Header("Spawn Area Settings")]
    [Tooltip("Tâm khu vực spawn. Nếu để trống, sẽ lấy vị trí của chính GameObject chứa script này.")]
    public Transform centerPoint;
    public float spawnRadius = 300f;

    [Header("Spawn Settings & Forest Density (Inspector Configurable)")]
    public int numberOfTrees = 120;
    [Tooltip("Optional Min/Max override when both > 0.")]
    [SerializeField, Min(0)] private int minTreeCount = 0;
    [SerializeField, Min(0)] private int maxTreeCount = 0;
    [SerializeField, Range(0.25f, 3f)] private float densityMultiplier = 1f;
    [Tooltip("Minimum horizontal distance between spawned trees so forests are navigable.")]
    [SerializeField, Min(0f)] private float minTreeDistance = 6f;
    public LayerMask groundLayers;
    [Tooltip("Avoid spawning trees inside Village buildings, paths, chests, or other obstacles.")]
    [SerializeField] private LayerMask obstacleLayers = 1 << 8;
    [SerializeField, Min(0f)] private float obstacleCheckRadius = 3.5f;
    public float spawnOffsetY = 0f;

    [Header("Pool & Ẩn/Hiện theo khoảng cách Player")]
    [SerializeField] private Transform player;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private float visibleSpawnRadius = 190f;
    [SerializeField] private float visibleDespawnRadius = 220f;
    [SerializeField] private float checkInterval = 0.25f;
    [SerializeField] private int prewarmPerPrefab = 8;

    [Header("Tương tác chuột trái (Tắt mặc định: PlayerController xử lý chặt/đào theo HP)")]
    [SerializeField] private bool enableLeftClickInteract = false;
    [SerializeField] private float interactDistance = 3.5f;
    [SerializeField] private LayerMask interactLayers = ~0;
    [SerializeField] private bool rayFromScreenCenter = false;

    private readonly List<TreeSpot> spots = new List<TreeSpot>();
    private readonly Dictionary<GameObject, Queue<GameObject>> pools = new Dictionary<GameObject, Queue<GameObject>>();
    private readonly Dictionary<GameObject, TreeSpot> objToSpot = new Dictionary<GameObject, TreeSpot>();
    private readonly Dictionary<GameObject, Vector3> prefabBaseScales = new Dictionary<GameObject, Vector3>();
    private float timer;
    private bool didInitialRefresh;
    private Camera mainCam;

    public int TotalSpotCount => spots.Count;
    public ResourceTierSpawnProfileSO TierSpawnProfile => tierSpawnProfile;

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

    public WeightedResourceEntry[] ResolveWeightedEntries()
    {
        if (tierSpawnProfile != null && tierSpawnProfile.entries != null && tierSpawnProfile.entries.Length > 0)
            return tierSpawnProfile.entries;
        if (weightedPrefabs != null && weightedPrefabs.Length > 0)
            return weightedPrefabs;
        return null;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : transform.position;
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(spawnCenter, spawnRadius);
    }

    private void Start()
    {
        mainCam = Camera.main;

        if (visibleDespawnRadius < visibleSpawnRadius + 10f)
        {
            visibleDespawnRadius = visibleSpawnRadius + 25f;
        }

        if (terrain == null)
        {
            terrain = GetComponentInParent<Terrain>() ?? Terrain.activeTerrain;
        }

        PrewarmAllPools();
        GenerateTreeSpots();
    }

    private void Update()
    {
        if (spots.Count == 0) return;
        if (!EnsurePlayer()) return;

        if (!didInitialRefresh)
        {
            didInitialRefresh = true;
            timer = 0f;
            RefreshTrees();
        }
        else
        {
            timer += Time.deltaTime;
            if (timer >= checkInterval)
            {
                timer = 0f;
                RefreshTrees();
            }
        }

        if (enableLeftClickInteract && Input.GetMouseButtonDown(0))
        {
            HandleLeftClickInteract();
        }
    }

    private void HandleLeftClickInteract()
    {
        if (mainCam == null)
        {
            mainCam = Camera.main;
            if (mainCam == null) return;
        }

        Vector3 rayOrigin = rayFromScreenCenter
            ? new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f)
            : Input.mousePosition;

        Ray ray = mainCam.ScreenPointToRay(rayOrigin);
        if (!Physics.Raycast(ray, out RaycastHit hit, 100f, interactLayers))
        {
            return;
        }

        GameObject hitTree = FindRegisteredTreeObject(hit.collider.transform);
        if (hitTree == null || !objToSpot.TryGetValue(hitTree, out TreeSpot spot) || spot.depleted)
        {
            return;
        }

        // Never instant-delete resources that have TreeHealths or Pickup-only CollectableRock.
        if (hitTree.GetComponentInChildren<TreeHealths>(true) != null ||
            hitTree.GetComponentInChildren<CollectableRock>(true) != null)
        {
            return;
        }

        float distSqr = (spot.position - player.position).sqrMagnitude;
        float maxDistSqr = interactDistance * interactDistance;
        if (distSqr > maxDistSqr)
        {
            return;
        }

        InteractWithTree(hitTree, spot);
    }

    private GameObject FindRegisteredTreeObject(Transform current)
    {
        while (current != null)
        {
            if (objToSpot.ContainsKey(current.gameObject))
            {
                return current.gameObject;
            }
            if (current == transform) break;
            current = current.parent;
        }
        return null;
    }

    private void InteractWithTree(GameObject treeInstance, TreeSpot spot)
    {
        ITreeInteractable interactable = treeInstance.GetComponent<ITreeInteractable>();
        if (interactable == null)
        {
            interactable = treeInstance.GetComponentInChildren<ITreeInteractable>();
        }

        if (interactable != null)
        {
            interactable.OnTreeClicked(this, treeInstance);
        }
        else if (treeInstance.GetComponentInChildren<TreeHealths>(true) == null &&
                 treeInstance.GetComponentInChildren<CollectableRock>(true) == null)
        {
            MarkTreeDepleted(treeInstance);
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
        if (prewarmPerPrefab <= 0) return;

        WeightedResourceEntry[] entries = ResolveWeightedEntries();
        if (entries != null && entries.Length > 0)
        {
            var prewarmed = new HashSet<GameObject>();
            for (int i = 0; i < entries.Length; i++)
            {
                WeightedResourceEntry entry = entries[i];
                if (entry == null || !entry.IsValid || !prewarmed.Add(entry.prefab)) continue;
                EnsurePool(entry.prefab);
                int count = Mathf.Max(1, prewarmPerPrefab);
                for (int k = 0; k < count; k++)
                {
                    GameObject obj = Instantiate(entry.prefab, transform);
                    obj.SetActive(false);
                    pools[entry.prefab].Enqueue(obj);
                }
            }
            return;
        }

        if (treePrefabs == null) return;

        foreach (GameObject prefab in treePrefabs)
        {
            if (prefab == null) continue;
            EnsurePool(prefab);

            for (int i = 0; i < prewarmPerPrefab; i++)
            {
                GameObject obj = Instantiate(prefab, transform);
                obj.SetActive(false);
                pools[prefab].Enqueue(obj);
            }
        }
    }

    private int ResolveTargetCount()
    {
        int baseCount = (minTreeCount > 0 && maxTreeCount >= minTreeCount)
            ? Random.Range(minTreeCount, maxTreeCount + 1)
            : numberOfTrees;
        return Mathf.Max(0, Mathf.RoundToInt(baseCount * Mathf.Max(0.25f, densityMultiplier)));
    }

    private bool IsTooCloseToExistingSpot(Vector3 candidate, float minDistSqr)
    {
        if (minDistSqr <= 0.0001f) return false;
        for (int i = 0; i < spots.Count; i++)
        {
            Vector3 delta = spots[i].position - candidate;
            delta.y = 0f;
            if (delta.sqrMagnitude < minDistSqr) return true;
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
            Vector3 delta = spots[i].position - candidate;
            delta.y = 0f;
            if (delta.sqrMagnitude < minDistSqr) return true;
        }
        return false;
    }

    private bool TrySampleValidGround(
        float x,
        float z,
        Vector3 terrainOrigin,
        Vector3 terrainSize,
        out Vector3 spawnPos,
        out Vector3 surfaceNormal)
    {
        spawnPos = Vector3.zero;
        surfaceNormal = Vector3.up;

        if (x < terrainOrigin.x + 2f || x > terrainOrigin.x + terrainSize.x - 2f ||
            z < terrainOrigin.z + 2f || z > terrainOrigin.z + terrainSize.z - 2f)
            return false;

        float rayOriginY = terrainOrigin.y + terrainSize.y + 100f;
        Vector3 rayOrigin = new Vector3(x, rayOriginY, z);

        if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, Mathf.Infinity, groundLayers))
        {
            if (Vector3.Angle(hit.normal, Vector3.up) < maxSlopeAngle)
            {
                spawnPos = hit.point + new Vector3(0f, spawnOffsetY, 0f);
                surfaceNormal = hit.normal;
                return true;
            }
        }
        return false;
    }

    private Quaternion BuildSpawnRotation(Vector3 surfaceNormal)
    {
        Quaternion yaw = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        if (!alignSubtleSlopeTilt) return yaw;
        Quaternion slopeAlign = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, surfaceNormal, 0.35f));
        return slopeAlign * yaw;
    }

    private void RegisterSpot(Vector3 spawnPos, Vector3 surfaceNormal, GameObject prefab, int entryIndex, float scaleMult)
    {
        EnsurePool(prefab);
        spots.Add(new TreeSpot
        {
            position = spawnPos,
            rotation = BuildSpawnRotation(surfaceNormal),
            prefab = prefab,
            entryIndex = entryIndex,
            scaleMultiplier = scaleMult
        });

        if (useCrossSpawnerRegistry && crossSpawnerClearance > 0.01f)
        {
            WorldSpawnPlacementRegistry.Register(spawnPos, crossSpawnerClearance * Mathf.Clamp(scaleMult, 0.75f, 2.25f));
        }
    }

    public void GenerateTreeSpots()
    {
        spots.Clear();

        int targetCount = ResolveTargetCount();
        if (terrain == null || terrain.terrainData == null || targetCount <= 0)
            return;

        WeightedResourceEntry[] entries = ResolveWeightedEntries();
        bool useWeighted = entries != null && entries.Length > 0 && ResourceTierSpawnProfileSO.GetTotalWeight(entries) > 0f;
        if (!useWeighted && (treePrefabs == null || treePrefabs.Length == 0))
            return;

        Vector3 terrainOrigin = terrain.transform.position;
        Vector3 terrainSize = terrain.terrainData.size;
        Vector3 spawnCenter = centerPoint != null
            ? centerPoint.position
            : terrainOrigin + new Vector3(terrainSize.x * 0.5f, 0f, terrainSize.z * 0.5f);

        float minDistSqr = minTreeDistance * minTreeDistance;
        int spawnedCount = 0;
        int maxAttempts = targetCount * 20;
        int attempts = 0;
        int[] entrySpawnCounts = useWeighted ? new int[entries.Length] : null;

        while (spawnedCount < targetCount && attempts < maxAttempts)
        {
            attempts++;

            int chosenIndex = -1;
            GameObject selectedPrefab = null;
            float sameTypeDist = 0f;
            float scaleMult = 1f;

            if (useWeighted)
            {
                if (applyGuaranteedCounts)
                    chosenIndex = ResourceTierSpawnProfileSO.FindNextGuaranteedIndex(entries, entrySpawnCounts);
                if (chosenIndex < 0)
                    chosenIndex = ResourceTierSpawnProfileSO.PickWeightedIndex(entries, entrySpawnCounts);
                if (chosenIndex < 0) break;

                WeightedResourceEntry entry = entries[chosenIndex];
                selectedPrefab = entry.prefab;
                sameTypeDist = entry.minSameTypeDistance;
                scaleMult = entry.RollScale();
            }
            else
            {
                selectedPrefab = treePrefabs[Random.Range(0, treePrefabs.Length)];
            }

            if (selectedPrefab == null) continue;

            Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
            float randomX = spawnCenter.x + randomCircle.x;
            float randomZ = spawnCenter.z + randomCircle.y;

            if (!TrySampleValidGround(randomX, randomZ, terrainOrigin, terrainSize, out Vector3 spawnPos, out Vector3 surfaceNormal))
                continue;

            float effectiveObstacleRadius = obstacleCheckRadius * Mathf.Clamp(scaleMult, 1f, 2f);
            if (obstacleLayers.value != 0 && effectiveObstacleRadius > 0f &&
                Physics.CheckSphere(spawnPos + Vector3.up * 1f, effectiveObstacleRadius, obstacleLayers))
                continue;

            if (IsTooCloseToExistingSpot(spawnPos, minDistSqr))
                continue;

            if (sameTypeDist > 0.01f && IsTooCloseToSamePrefab(spawnPos, selectedPrefab, sameTypeDist))
                continue;

            if (useCrossSpawnerRegistry && crossSpawnerClearance > 0.01f &&
                WorldSpawnPlacementRegistry.HasOverlap(spawnPos, crossSpawnerClearance * Mathf.Clamp(scaleMult, 0.75f, 2.25f)))
                continue;

            int registryCountBeforeCluster = WorldSpawnPlacementRegistry.Count;
            RegisterSpot(spawnPos, surfaceNormal, selectedPrefab, chosenIndex, scaleMult);
            if (useWeighted && chosenIndex >= 0) entrySpawnCounts[chosenIndex]++;
            spawnedCount++;

            // Optional natural cluster generation (e.g. boulder outcrops) using the same pooled spawner.
            if (allowClusterSpawn && spawnedCount < targetCount)
            {
                int clusterTotal = Random.Range(
                    Mathf.Max(1, clusterMinSize),
                    Mathf.Max(Mathf.Max(1, clusterMinSize), clusterMaxSize) + 1);
                int extras = clusterTotal - 1;
                float memberMinDistSqr = clusterMemberMinDistance * clusterMemberMinDistance;

                for (int m = 0; m < extras && spawnedCount < targetCount; m++)
                {
                    int memberIndex = chosenIndex;
                    GameObject memberPrefab = selectedPrefab;
                    float memberScale = scaleMult;

                    if (useWeighted)
                    {
                        int rolled = ResourceTierSpawnProfileSO.PickWeightedIndex(entries, entrySpawnCounts);
                        if (rolled >= 0)
                        {
                            memberIndex = rolled;
                            memberPrefab = entries[rolled].prefab;
                            memberScale = entries[rolled].RollScale();
                        }
                    }
                    else if (treePrefabs != null && treePrefabs.Length > 0)
                    {
                        memberPrefab = treePrefabs[Random.Range(0, treePrefabs.Length)];
                    }

                    if (memberPrefab == null) continue;

                    bool placedMember = false;
                    for (int tryIdx = 0; tryIdx < 8 && !placedMember; tryIdx++)
                    {
                        float angle = Random.Range(0f, Mathf.PI * 2f);
                        float dist = Random.Range(clusterMemberMinDistance, Mathf.Max(clusterMemberMinDistance + 0.5f, clusterSpreadRadius));
                        float mx = spawnPos.x + Mathf.Cos(angle) * dist;
                        float mz = spawnPos.z + Mathf.Sin(angle) * dist;

                        if (!TrySampleValidGround(mx, mz, terrainOrigin, terrainSize, out Vector3 mPos, out Vector3 mNormal))
                            continue;

                        float mObstacleRadius = obstacleCheckRadius * Mathf.Clamp(memberScale, 1f, 2f);
                        if (obstacleLayers.value != 0 && mObstacleRadius > 0f &&
                            Physics.CheckSphere(mPos + Vector3.up * 1f, mObstacleRadius, obstacleLayers))
                            continue;

                        if (IsTooCloseToExistingSpot(mPos, memberMinDistSqr))
                            continue;

                        // Avoid overlapping other spawners (trees/ores) while allowing siblings within the same rock cluster.
                        if (useCrossSpawnerRegistry && crossSpawnerClearance > 0.01f &&
                            WorldSpawnPlacementRegistry.HasOverlap(mPos, crossSpawnerClearance * Mathf.Clamp(memberScale, 0.75f, 1.75f), registryCountBeforeCluster))
                            continue;

                        RegisterSpot(mPos, mNormal, memberPrefab, memberIndex, memberScale);
                        if (useWeighted && memberIndex >= 0) entrySpawnCounts[memberIndex]++;
                        spawnedCount++;
                        placedMember = true;
                    }
                }
            }
        }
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

    private void RefreshTrees()
    {
        float spawnSqr = visibleSpawnRadius * visibleSpawnRadius;
        float despawnSqr = visibleDespawnRadius * visibleDespawnRadius;
        Vector3 pPos = player.position;

        foreach (TreeSpot spot in spots)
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

            Vector3 delta = spot.position - pPos;
            delta.y = 0f;
            float distSqr = delta.sqrMagnitude;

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

    private void ReleaseSpot(TreeSpot spot)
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

    public bool MarkTreeDepleted(GameObject treeInstance)
    {
        if (treeInstance == null) return false;
        Transform current = treeInstance.transform;
        while (current != null && current != transform)
        {
            if (objToSpot.TryGetValue(current.gameObject, out TreeSpot spot))
            {
                spot.depleted = true;
                ReleaseSpot(spot);
                return true;
            }
            current = current.parent;
        }
        return false;
    }
}
