using System.Collections.Generic;
using UnityEngine;

public class PooledResourceSpawner : MonoBehaviour
{
    [System.Serializable]
    public class SpawnSlot
    {
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public GameObject prefab;
        [HideInInspector] public GameObject activeInstance;
        [HideInInspector] public bool isDepleted;
        [HideInInspector] public bool heightAligned;
    }

    [Header("References")]
    [SerializeField] private Transform player;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private List<SpawnSlot> slots = new List<SpawnSlot>();

    [Header("Ground Alignment")]
    [SerializeField] private Terrain targetTerrain;
    [SerializeField] private LayerMask groundLayer = ~0;
    [SerializeField] private float raycastStartHeight = 50f;
    [SerializeField] private float raycastMaxDistance = 200f;
    [SerializeField] private float yOffset = 0f;

    [Header("Distance & Interval")]
    [SerializeField] private float spawnRadius = 35f;
    [SerializeField] private float despawnRadius = 42f;
    [SerializeField] private float checkInterval = 0.3f;

    private readonly Dictionary<GameObject, Queue<GameObject>> pools = new Dictionary<GameObject, Queue<GameObject>>();
    private readonly Dictionary<GameObject, SpawnSlot> instanceToSlot = new Dictionary<GameObject, SpawnSlot>();
    private float timer;

    private void Awake()
    {
        if (despawnRadius < spawnRadius)
        {
            despawnRadius = spawnRadius + 5f;
        }

        if (targetTerrain == null)
        {
            targetTerrain = Terrain.activeTerrain;
        }

        foreach (var slot in slots)
        {
            if (slot == null) continue;
            EnsurePoolExists(slot.prefab);
            AlignSlotToGround(slot);
        }
    }

    private void Update()
    {
        if (!EnsurePlayerReference()) return;

        timer += Time.deltaTime;
        if (timer >= checkInterval)
        {
            timer = 0f;
            UpdateNearbyResources();
        }
    }

    public void SetPlayer(Transform spawnedPlayer)
    {
        player = spawnedPlayer;
    }

    private bool EnsurePlayerReference()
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

    private void EnsurePoolExists(GameObject prefab)
    {
        if (prefab != null && !pools.ContainsKey(prefab))
        {
            pools[prefab] = new Queue<GameObject>();
        }
    }

    private void AlignSlotToGround(SpawnSlot slot)
    {
        if (slot == null) return;

        float groundY;
        if (TryGetGroundY(slot.position, out groundY))
        {
            slot.position = new Vector3(slot.position.x, groundY + yOffset, slot.position.z);
            slot.heightAligned = true;
        }
    }

    private bool TryGetGroundY(Vector3 worldPos, out float groundY)
    {
        if (targetTerrain != null)
        {
            groundY = targetTerrain.SampleHeight(worldPos) + targetTerrain.transform.position.y;
            return true;
        }

        Vector3 origin = new Vector3(worldPos.x, worldPos.y + raycastStartHeight, worldPos.z);
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, raycastMaxDistance, groundLayer, QueryTriggerInteraction.Ignore))
        {
            groundY = hit.point.y;
            return true;
        }

        groundY = worldPos.y;
        return false;
    }

    private void UpdateNearbyResources()
    {
        float spawnSqr = spawnRadius * spawnRadius;
        float despawnSqr = despawnRadius * despawnRadius;
        Vector3 playerPos = player.position;

        foreach (var slot in slots)
        {
            if (slot == null || slot.prefab == null) continue;
            EnsurePoolExists(slot.prefab);

            if (!slot.heightAligned)
            {
                AlignSlotToGround(slot);
            }

            if (slot.activeInstance == null && instanceToSlot.ContainsValue(slot))
            {
                CleanupSlotReference(slot);
            }

            float distSqr = (slot.position - playerPos).sqrMagnitude;

            if (slot.activeInstance == null && !slot.isDepleted && distSqr <= spawnSqr)
            {
                GameObject obj = GetFromPool(slot.prefab);
                obj.transform.SetPositionAndRotation(slot.position, slot.rotation);
                obj.SetActive(true);

                slot.activeInstance = obj;
                instanceToSlot[obj] = slot;
            }
            else if (slot.activeInstance != null && distSqr > despawnSqr)
            {
                ReturnToPool(slot);
            }
        }
    }

    private GameObject GetFromPool(GameObject prefab)
    {
        Queue<GameObject> queue = pools[prefab];
        while (queue.Count > 0)
        {
            GameObject item = queue.Dequeue();
            if (item != null)
            {
                return item;
            }
        }

        return Instantiate(prefab, transform);
    }

    private void ReturnToPool(SpawnSlot slot)
    {
        if (slot == null) return;

        GameObject instance = slot.activeInstance;
        if (instance != null)
        {
            instance.SetActive(false);
            EnsurePoolExists(slot.prefab);
            pools[slot.prefab].Enqueue(instance);
            instanceToSlot.Remove(instance);
        }

        slot.activeInstance = null;
    }

    private void CleanupSlotReference(SpawnSlot slot)
    {
        slot.activeInstance = null;
    }

    public void MarkSlotDepleted(SpawnSlot slot)
    {
        if (slot == null) return;
        slot.isDepleted = true;
        ReturnToPool(slot);
    }

    public bool MarkInstanceDepleted(GameObject instance)
    {
        if (instance == null) return false;
        if (instanceToSlot.TryGetValue(instance, out SpawnSlot slot))
        {
            MarkSlotDepleted(slot);
            return true;
        }
        return false;
    }
}
