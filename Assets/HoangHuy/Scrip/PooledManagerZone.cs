using System.Collections.Generic;
using UnityEngine;

public class PooledManagerZone : MonoBehaviour
{
    private class Spot
    {
        public Vector3 position;
        public Quaternion rotation;
        public GameObject activeObj;
        public GameObject assignedPrefab;
        public bool depleted;
    }

    [Header("Resources & Pool")]
    [SerializeField] private List<GameObject> resourcePrefabs = new List<GameObject>();
    [SerializeField] private int prewarmPerPrefab = 8;

    [Header("SpawnZone Generation")]
    [SerializeField] private bool generateSpotsAroundSpawnZone = true;
    [SerializeField] private Transform spawnZoneCenter;
    [SerializeField] private int spotCount = 60;
    [SerializeField] private float zoneRadius = 250f;
    [SerializeField] private float minDistanceFromPlayerAtStart = 0f;

    [Header("Fallback Child Collection")]
    [SerializeField] private bool collectChildrenOnAwake = false;
    [SerializeField] private bool includeNestedChildren = true;
    [SerializeField] private bool hideInitialChildren = true;

    [Header("Player & Visibility Distance")]
    [SerializeField] private Transform player;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private float spawnRadius = 30f;
    [SerializeField] private float despawnRadius = 40f;
    [SerializeField] private float checkInterval = 0.25f;

    [Header("Ground Alignment")]
    [SerializeField] private Terrain targetTerrain;
    [SerializeField] private float yOffset = 0f;

    private readonly List<Spot> spots = new List<Spot>();
    private readonly Dictionary<GameObject, Queue<GameObject>> pools = new Dictionary<GameObject, Queue<GameObject>>();
    private readonly Dictionary<GameObject, Spot> objToSpot = new Dictionary<GameObject, Spot>();
    private float timer;

    private void Awake()
    {
        if (despawnRadius < spawnRadius)
        {
            despawnRadius = spawnRadius + 8f;
        }

        if (targetTerrain == null)
        {
            targetTerrain = Terrain.activeTerrain;
        }

        if (spawnZoneCenter == null)
        {
            spawnZoneCenter = FindSpawnZoneChild() ?? transform;
        }

        PrewarmPools();

        if (generateSpotsAroundSpawnZone)
        {
            GenerateSpotsInZone();
        }
        else if (collectChildrenOnAwake)
        {
            CollectFromChildren();
        }
    }

    private Transform FindSpawnZoneChild()
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.name.ToLower().Contains("spawnzone"))
            {
                return child;
            }
        }
        return null;
    }

    private void EnsurePool(GameObject prefab)
    {
        if (prefab != null && !pools.ContainsKey(prefab))
        {
            pools[prefab] = new Queue<GameObject>();
        }
    }

    private void PrewarmPools()
    {
        if (prewarmPerPrefab <= 0) return;

        foreach (GameObject prefab in resourcePrefabs)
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

    public void GenerateSpotsInZone()
    {
        spots.Clear();
        if (spotCount <= 0) return;

        Vector3 center = spawnZoneCenter != null ? spawnZoneCenter.position : transform.position;
        float minDistSqr = minDistanceFromPlayerAtStart * minDistanceFromPlayerAtStart;

        for (int i = 0; i < spotCount; i++)
        {
            Vector2 rnd = Random.insideUnitCircle * zoneRadius;
            float x = center.x + rnd.x;
            float z = center.z + rnd.y;
            float y = center.y;

            if (targetTerrain != null)
            {
                y = targetTerrain.SampleHeight(new Vector3(x, 0f, z)) + targetTerrain.transform.position.y + yOffset;
            }

            Vector3 pos = new Vector3(x, y, z);

            if (minDistanceFromPlayerAtStart > 0f && EnsurePlayer())
            {
                if ((pos - player.position).sqrMagnitude < minDistSqr)
                {
                    continue;
                }
            }

            spots.Add(new Spot
            {
                position = pos,
                rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f)
            });
        }
    }

    public void CollectFromChildren()
    {
        spots.Clear();
        CollectRecursive(transform);
    }

    private void CollectRecursive(Transform parent)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child == null || child == spawnZoneCenter) continue;

            if (child.childCount == 0 || !includeNestedChildren)
            {
                Vector3 pos = child.position;
                if (targetTerrain != null)
                {
                    pos.y = targetTerrain.SampleHeight(pos) + targetTerrain.transform.position.y + yOffset;
                }

                spots.Add(new Spot
                {
                    position = pos,
                    rotation = child.rotation
                });
            }

            if (includeNestedChildren && child.childCount > 0)
            {
                CollectRecursive(child);
            }

            if (hideInitialChildren)
            {
                child.gameObject.SetActive(false);
            }
        }
    }

    private void Update()
    {
        if (!HasValidPrefab()) return;
        if (!EnsurePlayer()) return;

        timer += Time.deltaTime;
        if (timer >= checkInterval)
        {
            timer = 0f;
            RefreshSpots();
        }
    }

    private bool HasValidPrefab()
    {
        for (int i = 0; i < resourcePrefabs.Count; i++)
        {
            if (resourcePrefabs[i] != null) return true;
        }
        return false;
    }

    private GameObject PickPrefabForSpot(Spot spot)
    {
        if (spot.assignedPrefab != null)
        {
            return spot.assignedPrefab;
        }

        List<GameObject> valid = new List<GameObject>();
        for (int i = 0; i < resourcePrefabs.Count; i++)
        {
            if (resourcePrefabs[i] != null)
            {
                valid.Add(resourcePrefabs[i]);
            }
        }

        if (valid.Count == 0) return null;

        GameObject chosen = valid[Random.Range(0, valid.Count)];
        spot.assignedPrefab = chosen;
        EnsurePool(chosen);
        return chosen;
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

    private void CleanupBrokenActiveObj(Spot spot)
    {
        if (spot.activeObj == null)
        {
            List<GameObject> keysToRemove = null;
            foreach (var pair in objToSpot)
            {
                if (pair.Value == spot || pair.Key == null)
                {
                    if (keysToRemove == null) keysToRemove = new List<GameObject>();
                    keysToRemove.Add(pair.Key);
                }
            }

            if (keysToRemove != null)
            {
                foreach (var key in keysToRemove)
                {
                    objToSpot.Remove(key);
                }
            }
        }
    }

    private void RefreshSpots()
    {
        float spawnSqr = spawnRadius * spawnRadius;
        float despawnSqr = despawnRadius * despawnRadius;
        Vector3 pPos = player.position;

        foreach (Spot spot in spots)
        {
            if (spot.depleted) continue;

            if (spot.activeObj == null)
            {
                CleanupBrokenActiveObj(spot);
            }

            float distSqr = (spot.position - pPos).sqrMagnitude;

            if (spot.activeObj == null && distSqr <= spawnSqr)
            {
                GameObject prefab = PickPrefabForSpot(spot);
                if (prefab == null) continue;

                GameObject obj = GetObject(prefab);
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

    private GameObject GetObject(GameObject prefab)
    {
        EnsurePool(prefab);
        Queue<GameObject> queue = pools[prefab];

        while (queue.Count > 0)
        {
            GameObject item = queue.Dequeue();
            if (item != null) return item;
        }

        return Instantiate(prefab, transform);
    }

    private void ReleaseSpot(Spot spot)
    {
        if (spot.activeObj != null)
        {
            GameObject obj = spot.activeObj;
            GameObject prefabKey = spot.assignedPrefab;

            obj.SetActive(false);
            objToSpot.Remove(obj);
            spot.activeObj = null;

            if (prefabKey != null)
            {
                EnsurePool(prefabKey);
                pools[prefabKey].Enqueue(obj);
            }
            else
            {
                Destroy(obj);
            }
        }
    }

    public bool MarkDepleted(GameObject instance)
    {
        if (instance == null) return false;
        Transform current = instance.transform;
        while (current != null && current != transform)
        {
            if (objToSpot.TryGetValue(current.gameObject, out Spot spot))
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
