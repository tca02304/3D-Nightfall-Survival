using System.Collections.Generic;
using UnityEngine;

public class ChestManager : MonoBehaviour
{
    public Dictionary<int, Chest> chests;

    private int chestId;

    public static ChestManager Instance;

    [Header("Cài đặt Spawn Rương theo Terrain")]
    [Tooltip("Để trống nếu rương đã đặt sẵn trong Map Prefab hoặc do script khác spawn.")]
    [SerializeField] private GameObject[] chestPrefabs;
    [SerializeField] private int chestCount = 10;
    [SerializeField, Range(1f, 89f)] private float maxSlopeAngle = 30f;
    [SerializeField] private float edgePadding = 5f;

    private Terrain activeTerrain;

    private void Awake()
    {
        Instance = this;
        chests = new Dictionary<int, Chest>();
        chestId = (int)IdOffsets.chestIdRange.x;
    }

    /// <summary>
    /// Được RandomMapManager gọi sau khi Map và Terrain đã sẵn sàng.
    /// </summary>
    public void Initialize(Terrain targetTerrain)
    {
        if (targetTerrain == null || targetTerrain.terrainData == null)
        {
            Debug.LogWarning("[ChestManager] Terrain không hợp lệ.", this);
            return;
        }

        activeTerrain = targetTerrain;

        if (chestPrefabs == null || chestPrefabs.Length == 0)
        {
            // Không gắn prefab ở đây -> bỏ qua bước tự spawn (dùng rương có sẵn trong map hoặc spawner khác)
            return;
        }

        SpawnChestsOnTerrain(activeTerrain);
    }

    private void SpawnChestsOnTerrain(Terrain terrain)
    {
        // Ghi rõ UnityEngine.TerrainData để tránh xung đột với class TerrainData toàn cục trong project
        UnityEngine.TerrainData data = terrain.terrainData;
        Vector3 terrainPos = terrain.transform.position;

        float minX = edgePadding;
        float maxX = Mathf.Max(edgePadding, data.size.x - edgePadding);
        float minZ = edgePadding;
        float maxZ = Mathf.Max(edgePadding, data.size.z - edgePadding);

        int spawned = 0;
        int maxAttempts = chestCount * 15;

        for (int attempt = 0; attempt < maxAttempts && spawned < chestCount; attempt++)
        {
            float localX = Random.Range(minX, maxX);
            float localZ = Random.Range(minZ, maxZ);

            float nx = localX / data.size.x;
            float nz = localZ / data.size.z;
            Vector3 normal = data.GetInterpolatedNormal(nx, nz);

            if (Vector3.Angle(normal, Vector3.up) > maxSlopeAngle)
                continue;

            float worldX = terrainPos.x + localX;
            float worldZ = terrainPos.z + localZ;
            float worldY = terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + terrainPos.y;

            GameObject prefab = chestPrefabs[Random.Range(0, chestPrefabs.Length)];
            if (prefab == null) continue;

            Quaternion rot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            GameObject chestObj = Instantiate(prefab, new Vector3(worldX, worldY, worldZ), rot, terrain.transform);

            Chest chestComp = chestObj.GetComponentInChildren<Chest>();
            if (chestComp != null && !chests.ContainsKey(chestComp.id))
            {
                AddChest(chestComp, GetNextId());
            }

            spawned++;
        }
    }

    public void AddChest(Chest c, int id)
    {
        c.id = id;
        chests.Add(id, c);
    }

    public int GetNextId()
    {
        return chestId++;
    }

    public void UseChest(int chestId, bool inUse)
    {
        chests[chestId].Use(inUse);
    }

    public void SendChestUpdate(int chestId, int cellId)
    {
        chests[chestId].locked[cellId] = true;
    }

    public void UpdateChest(int chestId, int cellId, int itemId, int amount)
    {
        if (!chests.TryGetValue(chestId, out Chest targetChest) || targetChest == null)
        {
            return;
        }
        targetChest.EnsureInitialized();
        if (cellId < 0 || cellId >= targetChest.cells.Length)
        {
            return;
        }
        InventoryItem inventoryItem = null;
        if (itemId != -1 && ItemManager.Instance != null && ItemManager.Instance.allItems.TryGetValue(itemId, out InventoryItem baseItem))
        {
            inventoryItem = ScriptableObject.CreateInstance<InventoryItem>();
            inventoryItem.Copy(baseItem, amount);
        }
        targetChest.cells[cellId] = inventoryItem;
        targetChest.locked[cellId] = false;
        targetChest.UpdateCraftables();
    }

    public bool IsChestOpen(int chestId)
    {
        return chests[chestId].IsUsed();
    }

    public void RemoveChest(int chestId)
    {
        Chest chest = chests[chestId];
        chests.Remove(chestId);
        Object.Destroy(chest.transform.parent.gameObject);
        if (OtherInput.Instance.currentChest == chest)
        {
            OtherInput.Instance.ToggleInventory(OtherInput.CraftingState.Inventory);
        }
        if (LocalClient.serverOwner)
        {
            DropChest(chest);
        }
    }

    private void DropChest(Chest chest)
    {
        if (chest == null || chest.cells == null)
        {
            return;
        }
        Vector3 position = chest.transform.position;
        InventoryItem[] cells = chest.cells;
        foreach (InventoryItem inventoryItem in cells)
        {
            if (inventoryItem != null)
            {
                float lift = (inventoryItem.mesh != null) ? (inventoryItem.mesh.bounds.extents.y * 2f) : 0.5f;
                position += Vector3.up * lift;
                int nextId = ItemManager.Instance.GetNextId();
                ItemManager.Instance.DropItemAtPosition(inventoryItem.id, inventoryItem.amount, position, nextId);
                if (ClientSend.IsOnline())
                {
                    ServerSend.DropItemAtPosition(inventoryItem.id, inventoryItem.amount, nextId, position);
                }
            }
        }
    }
}