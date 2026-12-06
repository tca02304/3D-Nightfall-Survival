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
    }

    [Header("Terrain & Prefabs")]
    public Terrain terrain;
    public GameObject[] treePrefabs;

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
    private float timer;
    private bool didInitialRefresh;
    private Camera mainCam;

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

        // Never instant-delete resources that have TreeHealths; PlayerController handles multi-hit HP gathering.
        if (hitTree.GetComponentInChildren<TreeHealths>(true) != null)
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
        else if (treeInstance.GetComponentInChildren<TreeHealths>(true) == null)
        {
            MarkTreeDepleted(treeInstance);
        }
    }

    private void EnsurePool(GameObject prefab)
    {
        if (prefab != null && !pools.ContainsKey(prefab))
        {
            pools[prefab] = new Queue<GameObject>();
        }
    }

    private void PrewarmAllPools()
    {
        if (treePrefabs == null || prewarmPerPrefab <= 0) return;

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

    private void GenerateTreeSpots()
    {
        spots.Clear();

        int targetCount = ResolveTargetCount();
        if (terrain == null || terrain.terrainData == null || treePrefabs == null || treePrefabs.Length == 0 || targetCount <= 0)
            return;

        Vector3 terrainOrigin = terrain.transform.position;
        Vector3 terrainSize = terrain.terrainData.size;
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : terrainOrigin + new Vector3(terrainSize.x * 0.5f, 0f, terrainSize.z * 0.5f);

        float minDistSqr = minTreeDistance * minTreeDistance;
        int spawnedCount = 0;
        int maxAttempts = targetCount * 12;
        int attempts = 0;

        while (spawnedCount < targetCount && attempts < maxAttempts)
        {
            attempts++;

            Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
            float randomX = spawnCenter.x + randomCircle.x;
            float randomZ = spawnCenter.z + randomCircle.y;

            if (randomX < terrainOrigin.x + 2f || randomX > terrainOrigin.x + terrainSize.x - 2f ||
                randomZ < terrainOrigin.z + 2f || randomZ > terrainOrigin.z + terrainSize.z - 2f)
                continue;

            float rayOriginY = terrainOrigin.y + terrainSize.y + 100f;
            Vector3 rayOrigin = new Vector3(randomX, rayOriginY, randomZ);

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, Mathf.Infinity, groundLayers))
            {
                if (Vector3.Angle(hit.normal, Vector3.up) < 30f)
                {
                    Vector3 spawnPos = hit.point + new Vector3(0f, spawnOffsetY, 0f);

                    if (obstacleLayers.value != 0 && obstacleCheckRadius > 0f &&
                        Physics.CheckSphere(spawnPos + Vector3.up * 1f, obstacleCheckRadius, obstacleLayers))
                        continue;

                    if (IsTooCloseToExistingSpot(spawnPos, minDistSqr))
                        continue;

                    GameObject selectedTree = treePrefabs[Random.Range(0, treePrefabs.Length)];
                    if (selectedTree == null) continue;

                    EnsurePool(selectedTree);

                    Quaternion randomRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    spots.Add(new TreeSpot
                    {
                        position = spawnPos,
                        rotation = randomRotation,
                        prefab = selectedTree
                    });

                    spawnedCount++;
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
