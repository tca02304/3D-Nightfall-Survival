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
    public float spawnRadius = 50f; // Bán kính khu vực muốn spawn

    [Header("Spawn Settings")]
    public int numberOfTrees = 100;
    public LayerMask groundLayers;
    public float spawnOffsetY = 0f;

    [Header("Pool & Ẩn/Hiện theo khoảng cách Player")]
    [SerializeField] private Transform player;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private float visibleSpawnRadius = 35f;
    [SerializeField] private float visibleDespawnRadius = 45f;
    [SerializeField] private float checkInterval = 0.25f;
    [SerializeField] private int prewarmPerPrefab = 5;

    [Header("Tương tác chuột trái")]
    [SerializeField] private bool enableLeftClickInteract = true;
    [SerializeField] private float interactDistance = 3.5f;
    [SerializeField] private LayerMask interactLayers = ~0;
    [SerializeField] private bool rayFromScreenCenter = false;

    private readonly List<TreeSpot> spots = new List<TreeSpot>();
    private readonly Dictionary<GameObject, Queue<GameObject>> pools = new Dictionary<GameObject, Queue<GameObject>>();
    private readonly Dictionary<GameObject, TreeSpot> objToSpot = new Dictionary<GameObject, TreeSpot>();
    private float timer;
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

        if (visibleDespawnRadius < visibleSpawnRadius)
        {
            visibleDespawnRadius = visibleSpawnRadius + 8f;
        }

        PrewarmAllPools();
        GenerateTreeSpots();
    }

    private void Update()
    {
        if (spots.Count == 0) return;
        if (!EnsurePlayer()) return;

        timer += Time.deltaTime;
        if (timer >= checkInterval)
        {
            timer = 0f;
            RefreshTrees();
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

        // Tìm object cây/đá (hoặc cha của mesh con bị hit) nằm trong objToSpot
        GameObject hitTree = FindRegisteredTreeObject(hit.collider.transform);
        if (hitTree == null || !objToSpot.TryGetValue(hitTree, out TreeSpot spot) || spot.depleted)
        {
            return;
        }

        // Kiểm tra khoảng cách từ Player tới cây/điểm đặt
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
        else
        {
            // Mặc định nếu cây chưa có script riêng: tương tác 1 lần là thu hoạch & trả về pool
            Debug.Log($"Đã tương tác với cây: {treeInstance.name}");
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

    private void GenerateTreeSpots()
    {
        spots.Clear();

        if (terrain == null || treePrefabs == null || treePrefabs.Length == 0 || numberOfTrees <= 0)
            return;

        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : transform.position;

        int spawnedCount = 0;
        int maxAttempts = numberOfTrees * 5;
        int attempts = 0;

        while (spawnedCount < numberOfTrees && attempts < maxAttempts)
        {
            attempts++;

            Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
            float randomX = spawnCenter.x + randomCircle.x;
            float randomZ = spawnCenter.z + randomCircle.y;

            float rayOriginY = terrain.transform.position.y + terrain.terrainData.size.y + 100f;
            Vector3 rayOrigin = new Vector3(randomX, rayOriginY, randomZ);

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, Mathf.Infinity, groundLayers))
            {
                if (Vector3.Angle(hit.normal, Vector3.up) < 30f)
                {
                    GameObject selectedTree = treePrefabs[Random.Range(0, treePrefabs.Length)];
                    if (selectedTree == null) continue;

                    EnsurePool(selectedTree);

                    Quaternion randomRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    Vector3 spawnPos = hit.point + new Vector3(0f, spawnOffsetY, 0f);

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

            float distSqr = (spot.position - pPos).sqrMagnitude;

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

    public void MarkTreeDepleted(GameObject treeInstance)
    {
        if (treeInstance != null && objToSpot.TryGetValue(treeInstance, out TreeSpot spot))
        {
            spot.depleted = true;
            ReleaseSpot(spot);
        }
    }
}