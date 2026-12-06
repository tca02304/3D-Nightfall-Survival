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

    [Header("Danh sách tất cả các loại Quặng")]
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
    private float timer;
    private bool didInitialRefresh;

    private void Start()
    {
        if (visibleDespawnRadius < visibleSpawnRadius)
        {
            visibleDespawnRadius = visibleSpawnRadius + 8f;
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
        if (prefab != null && !pools.ContainsKey(prefab))
        {
            pools[prefab] = new Queue<GameObject>();
        }
    }

    private void PrewarmAllPools()
    {
        if (oreList == null || prewarmPerType <= 0) return;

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

    private void GenerateAllOreSpots()
    {
        spots.Clear();

        if (terrain == null)
        {
            Debug.LogError("Chưa gán Terrain vào OreManager!");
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

    private void GenerateOreSpotsForType(GameObject prefab, int totalCount)
    {
        EnsurePool(prefab);
        int created = 0;
        int maxAttempts = totalCount * 10;
        int attempts = 0;
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : transform.position;

        while (created < totalCount && attempts < maxAttempts)
        {
            attempts++;

            // 1. Random tọa độ X, Z hình tròn quanh tâm
            Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
            float randomX = spawnCenter.x + randomCircle.x;
            float randomZ = spawnCenter.z + randomCircle.y;

            // 2. Bắn Raycast lấy độ cao mặt đất
            float rayOriginY = terrain.transform.position.y + terrain.terrainData.size.y + 100f;
            Vector3 rayOrigin = new Vector3(randomX, rayOriginY, randomZ);

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, Mathf.Infinity, groundLayers))
            {
                // Độ dốc dưới 25 độ
                if (Vector3.Angle(hit.normal, Vector3.up) < 25f)
                {
                    Vector3 spawnPosition = hit.point + new Vector3(0f, spawnOffsetY, 0f);

                    // 3. Né khu vực làng mạc
                    if (!Physics.CheckSphere(spawnPosition, checkOverlapRadius, obstacleLayers))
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
                            prefab = prefab
                        });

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