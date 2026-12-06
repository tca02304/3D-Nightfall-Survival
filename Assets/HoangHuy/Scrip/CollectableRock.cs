using UnityEngine;

// 1-hit direct-to-inventory harvestable resource (Wheat & surface Rocks).
// Struck once by PlayerController attack -> adds item directly into InventoryManager and depletes/destroys cleanly.
public class CollectableRock : MonoBehaviour
{
    [Header("Cấu hình tương tác")]
    public float interactDistance = 3f;
    public string itemGivenName = "Stone";
    [Min(1)] public int quantity = 1;

    [Header("Nightfall Inventory Mapping")]
    [Tooltip("Exact ItemCode in ItemCatalog (e.g. 'wheat' or 'stone'). Leave empty to infer from itemGivenName.")]
    [SerializeField] private string itemCode;
    [Tooltip("Optional legacy E-key pickup. Keep false so 1-hit left-click harvest is the primary interaction.")]
    [SerializeField] private bool allowLegacyKeyPickup = false;

    private bool harvested;

    public bool CanHarvest => !harvested && isActiveAndEnabled;
    public bool IsRockHarvestable => string.Equals(ResolveItemCode(), "stone", System.StringComparison.OrdinalIgnoreCase);

    private void OnEnable()
    {
        harvested = false;
    }

    private void Update()
    {
        if (!allowLegacyKeyPickup || harvested) return;
        if (Input.GetKeyDown(KeyCode.E))
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null && Vector3.Distance(transform.position, player.transform.position) <= interactDistance)
            {
                TryHarvestOneHit();
            }
        }
    }

    // Triggered once per swing by PlayerController.CheckHitAndDamageEnemies().
    public bool TryHarvestOneHit()
    {
        if (harvested || !isActiveAndEnabled) return false;
        harvested = true;

        int amount = Mathf.Max(1, quantity);
        string resolvedCode = ResolveItemCode();

        ItemDefinitionSO def = null;
        if (ItemDatabase.Instance != null && ItemDatabase.Instance.Catalog != null && !string.IsNullOrEmpty(resolvedCode))
        {
            def = ItemDatabase.Instance.Catalog.GetByCode(resolvedCode);
        }

        var inventory = InventoryManager.Instance;
        ItemData itemData = null;
        if (inventory != null)
        {
            if (def != null)
                itemData = inventory.GetItemData(def.ItemId);
            else if (!string.IsNullOrEmpty(resolvedCode))
                itemData = FindItemDataByCode(inventory, resolvedCode);
        }

        if (inventory != null && itemData != null)
        {
            int remaining = inventory.AddItem(itemData, amount);
            if (remaining > 0 && def != null && def.WorldPrefab != null)
            {
                RewardWorldDrop.Spawn(def, remaining, transform.position + Vector3.up * 0.45f);
            }
            Debug.Log($"[Harvest1Hit] Collected {itemData.name} ({itemData.itemCode}) x{amount - remaining} into Inventory" +
                      (remaining > 0 ? $" (dropped {remaining} due to full bag)." : "."), this);
        }
        else if (def != null && def.WorldPrefab != null)
        {
            RewardWorldDrop.Spawn(def, amount, transform.position + Vector3.up * 0.45f);
            Debug.LogWarning($"[Harvest1Hit] InventoryManager unavailable; spawned world drop for '{resolvedCode}' x{amount}.", this);
        }
        else
        {
            Debug.LogWarning($"[Harvest1Hit] Could not resolve ItemCode '{resolvedCode}' for '{name}'.", this);
        }

        DepleteOrDestroy();
        return true;
    }

    private string ResolveItemCode()
    {
        if (!string.IsNullOrWhiteSpace(itemCode))
            return itemCode.Trim().ToLowerInvariant();

        string hint = string.IsNullOrWhiteSpace(itemGivenName) ? name : itemGivenName;
        string lower = hint.Trim().ToLowerInvariant();
        if (lower.Contains("wheat")) return "wheat";
        if (lower.Contains("stone") || lower.Contains("rock")) return "stone";
        if (lower.Contains("apple")) return "apple";
        if (lower.Contains("wood")) return "wood";
        return lower.Replace(" ", "_");
    }

    private static ItemData FindItemDataByCode(InventoryManager inventory, string code)
    {
        if (inventory == null || string.IsNullOrEmpty(code)) return null;
        if (ItemDatabase.Instance != null && ItemDatabase.Instance.Catalog != null)
        {
            var def = ItemDatabase.Instance.Catalog.GetByCode(code);
            if (def != null) return inventory.GetItemData(def.ItemId);
        }
        return null;
    }

    private void DepleteOrDestroy()
    {
        var treeSpawner = GetComponentInParent<TreeSpawner>();
        if (treeSpawner != null && treeSpawner.MarkTreeDepleted(gameObject)) return;

        var oreManager = GetComponentInParent<OreManager>();
        if (oreManager != null && oreManager.MarkOreDepleted(gameObject)) return;

        var zoneSpawner = GetComponentInParent<PooledManagerZone>();
        if (zoneSpawner != null && zoneSpawner.MarkDepleted(gameObject)) return;

        var pooledSpawner = GetComponentInParent<PooledResourceSpawner>();
        if (pooledSpawner != null && pooledSpawner.MarkInstanceDepleted(gameObject)) return;

        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}
