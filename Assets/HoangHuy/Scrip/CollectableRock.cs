using Nightfall.Stats;
using UnityEngine;

/// <summary>
/// Pickup-ONLY world resource (Small Stone, Wheat, Small Coal chunk).
/// Players look at the item in range and press [E] via PlayerWorldInteraction to pick it up.
/// Never auto-picked up on walk-up, never harvested by left-click attacks/mining, and never consumes tool durability.
/// </summary>
[DisallowMultipleComponent]
public class CollectableRock : MonoBehaviour
{
    [Header("Pickup Configuration")]
    public float interactDistance = 3.5f;
    public string itemGivenName = "Stone";
    [Min(1)] public int quantity = 1;

    [Header("Nightfall Inventory Mapping")]
    [Tooltip("Exact ItemCode in ItemCatalog (e.g. 'wheat', 'stone', 'coal'). Leave empty to infer from itemGivenName.")]
    [SerializeField] private string itemCode;

    [Header("Interact Pickup ([E] Key Only)")]
    [Tooltip("Disabled by default: players must press [E] to pick up rather than auto-collecting on walk-up.")]
    [SerializeField] private bool autoPickupOnApproach = false;
    [Tooltip("World-space radius for raycast/interact trigger collider around small ground items.")]
    [SerializeField, Min(0.25f)] private float autoPickupRadius = 0.75f;
    [Tooltip("Allow picking up via PlayerWorldInteraction [E] prompt when looking at this item.")]
    [SerializeField] private bool allowInteractKeyPickup = true;
    [SerializeField, Min(0.05f)] private float retryInterval = 0.25f;

    // Preserved serialized field for backward compatibility with older prefab YAML.
#pragma warning disable 0414
    [HideInInspector]
    [SerializeField] private bool allowLegacyKeyPickup = false;
#pragma warning restore 0414

    private const string PickupTriggerChildName = "PickupTrigger";
    private static float lastFullBagToastTime = -10f;

    public static event System.Action<ItemData, int> OnItemPickedUp;

    private bool collected;
    private int remainingQuantity;
    private float nextAttemptTime;
    private SphereCollider pickupTrigger;
    private string networkPickupKey;

    public bool CanPickup => !collected && isActiveAndEnabled && remainingQuantity > 0;
    public bool AutoPickupOnApproach => autoPickupOnApproach;
    public bool AllowInteractKeyPickup => allowInteractKeyPickup;
    public string ResolvedItemCode => ResolveItemCode();

    public string PickupDisplayName
    {
        get
        {
            string code = ResolveItemCode();
            if (!string.IsNullOrEmpty(code))
            {
                string display = ItemGameplayRules.GetResourceDisplayName(code);
                if (!string.IsNullOrWhiteSpace(display))
                    return display;
            }
            return string.IsNullOrWhiteSpace(itemGivenName) ? name : itemGivenName;
        }
    }

    private void Awake()
    {
        // Enforce strict separation: a Pickup-only resource must never also have an active Harvest/Mining TreeHealths.
        TreeHealths[] legacyHealths = GetComponentsInChildren<TreeHealths>(true);
        for (int i = 0; i < legacyHealths.Length; i++)
        {
            if (legacyHealths[i] != null && legacyHealths[i].enabled)
            {
                legacyHealths[i].enabled = false;
                Debug.LogWarning($"[WorldPickup] Disabled conflicting TreeHealths on pickup resource '{name}'.", this);
            }
        }

        EnsurePickupPhysics();
    }

    private void OnEnable()
    {
        collected = false;
        remainingQuantity = Mathf.Max(1, quantity);
        nextAttemptTime = 0f;
        UpdatePickupTriggerRadius();

        if (!Nightfall.Multiplayer.NetworkWorldPickupRegistry.RegisterNode(this, out networkPickupKey))
        {
            // Already claimed by a remote peer in an active multiplayer session.
            collected = true;
            remainingQuantity = 0;
            DepleteOrDestroy();
        }
    }

    private void OnDisable()
    {
        Nightfall.Multiplayer.NetworkWorldPickupRegistry.UnregisterNode(networkPickupKey, this);
    }

    public void CompleteAuthoritativeNetworkPickup()
    {
        if (collected || !isActiveAndEnabled) return;
        string resolvedCode = ResolveItemCode();
        ItemDatabase database = ItemDatabase.Instance;
        InventoryManager inventory = InventoryManager.Instance;
        ItemDefinitionSO def = database != null && database.Catalog != null && !string.IsNullOrEmpty(resolvedCode)
            ? database.Catalog.GetByCode(resolvedCode)
            : null;
        ItemData itemData = def != null
            ? (inventory != null ? inventory.GetItemData(def.ItemId) : null) ?? database?.GetItemById(def.ItemId)
            : null;

        if (inventory != null && itemData != null)
        {
            int before = Mathf.Max(1, remainingQuantity);
            int remaining = inventory.AddItem(itemData, before);
            int picked = before - Mathf.Clamp(remaining, 0, before);
            if (picked > 0)
                OnItemPickedUp?.Invoke(itemData, picked);
            if (remaining > 0)
            {
                ItemDropper dropper = FindFirstObjectByType<ItemDropper>();
                if (dropper != null)
                    dropper.DropDirectItem(itemData.id, remaining);
            }
        }

        collected = true;
        remainingQuantity = 0;
        DepleteOrDestroy();
    }

    public void ForceRemoteDeplete()
    {
        if (collected) return;
        collected = true;
        remainingQuantity = 0;
        DepleteOrDestroy();
    }

    private void EnsurePickupPhysics()
    {
        // Player uses CharacterController without a Rigidbody; a kinematic Rigidbody on the pickup root
        // ensures Unity PhysX reliably dispatches OnTriggerEnter/OnTriggerStay to this component.
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb == null)
        {
            rb = gameObject.AddComponent<Rigidbody>();
        }
        rb.isKinematic = true;
        rb.useGravity = false;

        Transform child = transform.Find(PickupTriggerChildName);
        if (child == null)
        {
            var triggerGo = new GameObject(PickupTriggerChildName);
            triggerGo.layer = gameObject.layer;
            triggerGo.transform.SetParent(transform, false);
            child = triggerGo.transform;
        }

        pickupTrigger = child.GetComponent<SphereCollider>();
        if (pickupTrigger == null)
        {
            pickupTrigger = child.gameObject.AddComponent<SphereCollider>();
        }
        pickupTrigger.isTrigger = true;
        pickupTrigger.enabled = true;
        child.gameObject.SetActive(true);
        UpdatePickupTriggerRadius();
    }

    private void UpdatePickupTriggerRadius()
    {
        if (pickupTrigger == null) return;
        Vector3 lossy = pickupTrigger.transform.lossyScale;
        float maxAxis = Mathf.Max(0.001f, Mathf.Max(Mathf.Abs(lossy.x), Mathf.Max(Mathf.Abs(lossy.y), Mathf.Abs(lossy.z))));
        pickupTrigger.radius = autoPickupRadius / maxAxis;
    }

    private static bool IsPlayer(Collider other)
    {
        if (other == null) return false;
        return other.CompareTag("Player") ||
               other.transform.root.CompareTag("Player") ||
               other.GetComponentInParent<PlayerEquipment>() != null;
    }

    private void OnTriggerEnter(Collider other)
    {
        HandleApproach(other);
    }

    private void OnTriggerStay(Collider other)
    {
        HandleApproach(other);
    }

    private void HandleApproach(Collider other)
    {
        if (!autoPickupOnApproach || collected || !isActiveAndEnabled) return;
        if (!IsPlayer(other)) return;
        if (Time.time < nextAttemptTime) return;
        TryPickup();
    }

    /// <summary>
    /// Transfers this ground pickup resource directly into InventoryManager.
    /// Preserves ItemId and ItemCode, handles partial/full inventory safely, and depletes its pooled spawner spot.
    /// </summary>
    public bool TryPickup() => TryPickup(out _);

    public bool TryPickup(out bool inventoryFull)
    {
        inventoryFull = false;
        if (collected || !isActiveAndEnabled) return false;
        if (remainingQuantity <= 0) remainingQuantity = Mathf.Max(1, quantity);

        string resolvedCode = ResolveItemCode();
        ItemDatabase database = ItemDatabase.Instance;
        InventoryManager inventory = InventoryManager.Instance;

        ItemDefinitionSO def = null;
        if (database != null && database.Catalog != null && !string.IsNullOrEmpty(resolvedCode))
        {
            def = database.Catalog.GetByCode(resolvedCode);
        }

        ItemData itemData = null;
        if (def != null)
        {
            if (inventory != null) itemData = inventory.GetItemData(def.ItemId);
            if (itemData == null && database != null) itemData = database.GetItemById(def.ItemId);
        }

        if (inventory == null || itemData == null)
        {
            nextAttemptTime = Time.time + retryInterval;
            Debug.LogWarning($"[WorldPickup] Could not resolve Inventory/ItemData for ItemCode '{resolvedCode}' on '{name}'.", this);
            return false;
        }

        var mp = Nightfall.Multiplayer.NightfallMultiplayerManager.Instance;
        if (mp != null && mp.IsMultiplayerActive && !mp.IsHostAuthority)
        {
            if (inventory == null || itemData == null)
            {
                nextAttemptTime = Time.time + retryInterval;
                return false;
            }
            // Ask authoritative Host to claim this node before adding to Client inventory.
            bool requested = Nightfall.Multiplayer.NetworkWorldPickupRegistry.RequestLocalCollect(networkPickupKey);
            if (!requested)
            {
                nextAttemptTime = Time.time + retryInterval;
                return false;
            }
            nextAttemptTime = Time.time + retryInterval;
            return true;
        }

        int before = remainingQuantity;
        int remaining = inventory.AddItem(itemData, before);
        if (remaining < 0 || remaining > before)
        {
            nextAttemptTime = Time.time + retryInterval;
            Debug.LogError($"[WorldPickup] Invalid AddItem remainder ({remaining}) for '{resolvedCode}'.", this);
            return false;
        }

        int picked = before - remaining;
        remainingQuantity = remaining;

        if (picked <= 0)
        {
            inventoryFull = true;
            nextAttemptTime = Time.time + retryInterval;
            if (Application.isPlaying && Time.unscaledTime - lastFullBagToastTime >= 2f)
            {
                lastFullBagToastTime = Time.unscaledTime;
                GameplayFeedbackToastUI.ShowWarning("Inventory full!");
            }
            return false;
        }

        Debug.Log($"[WorldPickup] Picked up {itemData.name} ({itemData.itemCode}, id={itemData.id}) x{picked}" +
                  (remainingQuantity > 0 ? $" ({remainingQuantity} left on ground)." : "."), this);

        OnItemPickedUp?.Invoke(itemData, picked);

        if (remainingQuantity == 0)
        {
            collected = true;
            Nightfall.Multiplayer.NetworkWorldPickupRegistry.NotifyLocalCollected(networkPickupKey);
            DepleteOrDestroy();
        }
        else
        {
            nextAttemptTime = Time.time + retryInterval;
        }

        return true;
    }

    private string ResolveItemCode()
    {
        if (!string.IsNullOrWhiteSpace(itemCode))
            return itemCode.Trim().ToLowerInvariant();

        string hint = string.IsNullOrWhiteSpace(itemGivenName) ? name : itemGivenName;
        string lower = hint.Trim().ToLowerInvariant();
        if (lower.Contains("wheat")) return "wheat";
        if (lower.Contains("coal")) return "coal";
        if (lower.Contains("stone") || lower.Contains("rock")) return "stone";
        if (lower.Contains("apple")) return "apple";
        if (lower.Contains("wood")) return "wood";
        return lower.Replace(" ", "_");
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
