using System.Collections.Generic;
using UnityEngine;

public class ChestManager : MonoBehaviour
{
    private class ChestSpot
    {
        public Vector3 position;
        public Quaternion rotation;
        public GameObject prefab;
        public GameObject activeObj;
        public bool opened;
    }

    [Header("Terrain & Cấu hình vùng")]
    public Terrain terrain;
    [Tooltip("Tâm khu vực spawn rương (Nếu trống sẽ lấy vị trí của GameObject này)")]
    public Transform centerPoint;
    public float spawnRadius = 100f; // Bán kính khu vực rương xuất hiện
    public LayerMask groundLayers;   // Layer của Terrain hoặc mặt đất

    [Header("Kiểm tra va chạm tránh Làng")]
    public LayerMask obstacleLayers; // Chọn Layer "Village" ở đây trên Inspector để rương né ra
    public float checkOverlapRadius = 2.0f; // Bán kính kiểm tra xung quanh rương tránh đè nhà cửa

    [Header("Độ cao bù trừ để rương không bị chìm")]
    public float spawnOffsetY = 0.3f; // Tăng giảm giá trị này nếu rương vẫn hơi lún hoặc lơ lửng

    [Header("Danh sách Prefab Rương & Số lượng")]
    public GameObject chestBeginningPrefab;
    public int countBeginning = 50;

    public GameObject chestFreePrefab;
    public int countFree = 50;

    public GameObject chestGoldPrefab;
    public int countGold = 20;

    public GameObject chestMediumPrefab;
    public int countMedium = 35;

    [Header("Pool & Ẩn/Hiện theo khoảng cách Player")]
    [SerializeField] private Transform player;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private float visibleSpawnRadius = 35f;
    [SerializeField] private float visibleDespawnRadius = 45f;
    [SerializeField] private float checkInterval = 0.25f;
    [SerializeField] private int prewarmPerType = 4;

    private readonly List<ChestSpot> spots = new List<ChestSpot>();
    private readonly Dictionary<GameObject, Queue<GameObject>> pools = new Dictionary<GameObject, Queue<GameObject>>();
    private readonly Dictionary<GameObject, ChestSpot> objToSpot = new Dictionary<GameObject, ChestSpot>();
    private float timer;

    private void Start()
    {
        if (visibleDespawnRadius < visibleSpawnRadius)
        {
            visibleDespawnRadius = visibleSpawnRadius + 8f;
        }

        PrewarmAllPools();
        GenerateAllChestSpots();
    }

    private void Update()
    {
        if (spots.Count == 0) return;
        if (!EnsurePlayer()) return;

        timer += Time.deltaTime;
        if (timer >= checkInterval)
        {
            timer = 0f;
            RefreshChests();
        }
    }

    private void EnsurePool(GameObject prefab)
    {
        if (prefab != null && !pools.ContainsKey(prefab))
        {
            pools[prefab] = new Queue<GameObject>();
        }
    }

    private void PrewarmType(GameObject prefab, int count)
    {
        if (prefab == null || prewarmPerType <= 0 || count <= 0) return;
        EnsurePool(prefab);

        int toCreate = Mathf.Min(prewarmPerType, count);
        for (int i = 0; i < toCreate; i++)
        {
            GameObject obj = Instantiate(prefab, transform);
            obj.SetActive(false);
            pools[prefab].Enqueue(obj);
        }
    }

    private void PrewarmAllPools()
    {
        PrewarmType(chestBeginningPrefab, countBeginning);
        PrewarmType(chestFreePrefab, countFree);
        PrewarmType(chestGoldPrefab, countGold);
        PrewarmType(chestMediumPrefab, countMedium);
    }

    private void GenerateAllChestSpots()
    {
        spots.Clear();

        if (terrain == null)
        {
            Debug.LogError("Chưa gán Terrain vào ChestManager!");
            return;
        }

        GenerateChestSpotsForType(chestBeginningPrefab, countBeginning);
        GenerateChestSpotsForType(chestFreePrefab, countFree);
        GenerateChestSpotsForType(chestGoldPrefab, countGold);
        GenerateChestSpotsForType(chestMediumPrefab, countMedium);
    }

    private void GenerateChestSpotsForType(GameObject prefab, int totalCount)
    {
        if (prefab == null || totalCount <= 0) return;

        EnsurePool(prefab);
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : transform.position;
        int created = 0;
        int maxAttempts = totalCount * 10;
        int attempts = 0;

        while (created < totalCount && attempts < maxAttempts)
        {
            attempts++;

            // 1. Tạo tọa độ X, Z ngẫu nhiên hình tròn quanh tâm
            Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
            float randomX = spawnCenter.x + randomCircle.x;
            float randomZ = spawnCenter.z + randomCircle.y;

            // 2. Bắn Raycast từ trên cao xuống để bắt đúng độ cao mặt đất của Terrain
            float rayOriginY = terrain.transform.position.y + terrain.terrainData.size.y + 100f;
            Vector3 rayOrigin = new Vector3(randomX, rayOriginY, randomZ);

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, Mathf.Infinity, groundLayers))
            {
                // Chỉ nhận điểm nếu mặt đất không quá dốc (góc nhỏ hơn 30 độ)
                if (Vector3.Angle(hit.normal, Vector3.up) < 30f)
                {
                    Vector3 spawnPosition = hit.point + new Vector3(0f, spawnOffsetY, 0f);

                    // 3. KIỂM TRA: Nếu vị trí này không bị vướng nhà cửa/làng (Layer Village) thì mới nhận điểm
                    if (!Physics.CheckSphere(spawnPosition, checkOverlapRadius, obstacleLayers))
                    {
                        Quaternion randomRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                        spots.Add(new ChestSpot
                        {
                            position = spawnPosition,
                            rotation = randomRotation,
                            prefab = prefab
                        });

                        created++;
                    }
                }
            }
        }

        Debug.Log($"Đã tạo thành công {created}/{totalCount} điểm rương loại: {prefab.name}");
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

    private void RefreshChests()
    {
        float spawnSqr = visibleSpawnRadius * visibleSpawnRadius;
        float despawnSqr = visibleDespawnRadius * visibleDespawnRadius;
        Vector3 pPos = player.position;

        foreach (ChestSpot spot in spots)
        {
            if (spot.opened) continue;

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

    private void ReleaseSpot(ChestSpot spot)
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

    public void MarkChestOpened(GameObject chestInstance)
    {
        if (chestInstance != null && objToSpot.TryGetValue(chestInstance, out ChestSpot spot))
        {
            spot.opened = true;
            ReleaseSpot(spot);
        }
    }

    // Vẽ vòng tròn khu vực spawn trên Scene View để dễ nhận biết
    private void OnDrawGizmosSelected()
    {
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : transform.position;
        Gizmos.color = Color.yellow; // Vòng tròn màu vàng biểu thị vùng rương xuất hiện
        Gizmos.DrawWireSphere(spawnCenter, spawnRadius);
    }
}