
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class WorldItem : MonoBehaviour
{
    [Header("Item Data")]
    [SerializeField] private int itemId;
    [SerializeField, Min(1)] private int amount = 1;

    [Header("Pickup Detection")]
    [SerializeField, Min(0.1f)]
    private float pickupRadius = 1.2f;

    [SerializeField, Min(0f)]
    private float ownerPickupCooldown = 0.65f;

    [SerializeField, Min(0.05f)]
    private float retryInterval = 0.1f;

    private SphereCollider pickupCollider;
    private Rigidbody body;

    private Transform blockedOwner;
    private float ownerBlockUntil;
    private float nextPickupAttemptTime;

    private bool isBeingPickedUp;
    private bool preparedArmor;
    private readonly Collider[] nearby = new Collider[32];
    [SerializeField, Min(.1f)] private float armorDropSize = .55f;

    public static event System.Action<ItemData, int> OnItemPickedUp;

    public int ItemId => itemId;
    public int Amount => amount;

    // Initialize Rigidbody and automatically configure the pickup trigger.
    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        pickupCollider = ResolvePickupCollider();

        if (pickupCollider == null)
        {
            Debug.LogError(
                $"[WorldItem] Pickup trigger unavailable: {name}",
                this);
        }

        ConfigureSolidPhysics();
        body.isKinematic = false;
        body.useGravity = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        nextPickupAttemptTime = Time.time;
    }

    private void Start() { if (!preparedArmor) PrepareForDrop(); }

    // Dynamic rigidbodies require convex mesh colliders or primitive colliders.
    private void ConfigureSolidPhysics()
    {
        bool valid = false;
        foreach (var c in GetComponentsInChildren<Collider>(true))
        {
            if (!c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy || c.attachedRigidbody != body) continue;
            if (c is MeshCollider mesh)
            {
                if (!mesh.convex || mesh.sharedMesh == null)
                {
                    mesh.enabled = false;
                    Debug.LogWarning($"<color=#FFB347>[DROP PHYSICS]</color> {name}: disabled invalid dynamic MeshCollider; using solid fallback if needed.", this);
                    continue;
                }
            }
            if (c is BoxCollider || c is SphereCollider || c is CapsuleCollider || c is MeshCollider) valid = true;
        }
        if (valid) return;
        // Use local renderer bounds (including rotated child meshes), not the pickup radius.
        Bounds b = new Bounds(); bool found = false;
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            Bounds w = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = transform.InverseTransformPoint(w.center + Vector3.Scale(w.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!found) { b = new Bounds(p, Vector3.zero); found = true; } else b.Encapsulate(p);
            }
        }
        var box = gameObject.AddComponent<BoxCollider>();
        box.center = found ? b.center : Vector3.zero;
        box.size = found ? Vector3.Max(b.size, Vector3.one * .04f) : Vector3.one * .25f;
        Debug.Log($"<color=#80FFB0>[DROP PHYSICS]</color> {name}: solid BoxCollider fallback.", this);
    }

    // Find or create the dedicated pickup trigger on a child object.
    private SphereCollider ResolvePickupCollider()
    {
        Transform child = transform.Find("PickupTrigger");

        if (child == null)
        {
            GameObject triggerObject =
                new GameObject("PickupTrigger");

            triggerObject.transform.SetParent(transform, false);
            child = triggerObject.transform;
        }

        SphereCollider sphere =
            child.GetComponent<SphereCollider>();

        if (sphere == null)
        {
            sphere = child.gameObject
                .AddComponent<SphereCollider>();
        }

        sphere.isTrigger = true;
        sphere.radius = pickupRadius / Mathf.Max(.001f, Mathf.Max(Mathf.Abs(child.lossyScale.x), Mathf.Abs(child.lossyScale.y), Mathf.Abs(child.lossyScale.z)));
        child.gameObject.SetActive(true);
        sphere.enabled = true;

        return sphere;
    }

    private int currentDurability = -1;

    // Initialize the spawned world item with its ItemId, stack amount, and optional remaining durability.
    public void Setup(int newItemId, int newAmount, int durability = -1)
    {
        if (newItemId <= 0 || newAmount <= 0)
        {
            Debug.LogError(
                "[WorldItem] Invalid ItemId or Amount.",
                this);

            gameObject.SetActive(false);
            return;
        }

        itemId = newItemId;
        amount = newAmount;
        currentDurability = durability;
    }

    // Called only after the actual catalog ID has been assigned by ItemDropper.
    public void PrepareForDrop()
    {
        if (preparedArmor) return;
        var db = ItemDatabase.Instance;
        var d = db != null ? db.GetDefinitionById(itemId) : null;
        if (d == null || d.Armor == null || !string.Equals(d.ItemType, "Armor", System.StringComparison.OrdinalIgnoreCase)) return;
        preparedArmor = true;
        Physics.SyncTransforms();
        bool found = ArmorGeometry.TryBounds(transform, out var bounds);
        if (found)
        {
            float largest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (largest > .00001f) transform.localScale *= Mathf.Min(1f, armorDropSize / largest);
        }
        // Match ordinary world item physics layer; keep a pickup trigger of world-space radius.
        gameObject.layer = 0;
        foreach (var c in GetComponentsInChildren<Collider>(true)) if (c.attachedRigidbody == body) c.gameObject.layer = 0;
        pickupCollider = ResolvePickupCollider();
        Physics.SyncTransforms();
        if (found)
        {
            bool has = ArmorGeometry.TryBounds(transform, out var b);
            if (has)
            {
                // Replace inconsistent imported solid colliders with one box fitted to the scaled visible armor.
                foreach (var c in GetComponentsInChildren<Collider>(true))
                    if (!c.isTrigger && c.attachedRigidbody == body) c.enabled = false;
                var box = gameObject.AddComponent<BoxCollider>();
                Bounds local = new Bounds(transform.InverseTransformPoint(b.center), Vector3.zero);
                for (int i = 0; i < 8; i++) local.Encapsulate(transform.InverseTransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                box.center = local.center; box.size = Vector3.Max(local.size, Vector3.one * .001f);
                if (pickupCollider != null) pickupCollider.center = pickupCollider.transform.InverseTransformPoint(b.center);
                // Keep the visible geometry at the requested throw origin even if the imported model has an offset pivot.
                body.position += transform.position - b.center;
            }
        }
        body.mass = 1f; body.linearDamping = 0f; body.angularDamping = .05f; body.constraints = RigidbodyConstraints.None; body.detectCollisions = true;
        Physics.SyncTransforms();
    }

    // Temporarily block the thrower from immediately picking up the dropped item.
    public void SetDropOwner(Transform owner)
    {
        blockedOwner = owner;

        ownerBlockUntil = owner != null
            ? Time.time + ownerPickupCooldown
            : 0f;
    }

    // Check whether a collider belongs to a player.
    private bool IsPlayer(Collider other)
    {
        return other.CompareTag("Player") ||
               other.transform.root.CompareTag("Player") ||
               other.GetComponentInParent<PlayerEquipment>() != null;
    }

    // Check whether the player is still within the temporary owner cooldown.
    private bool IsBlockedOwner(Collider other)
    {
        if (blockedOwner == null)
            return false;

        if (Time.time >= ownerBlockUntil)
        {
            blockedOwner = null;
            return false;
        }

        Transform target = other.transform;

        return target == blockedOwner ||
               target.IsChildOf(blockedOwner);
    }

    // Attempt pickup immediately when a player enters the pickup trigger.
    private void OnTriggerEnter(Collider other)
    {
        HandlePlayerContact(other);
    }

    // Retry pickup while a player remains inside the pickup trigger.
    private void OnTriggerStay(Collider other)
    {
        HandlePlayerContact(other);
    }

    // Validate the pickup conditions before transferring an item.
    private void HandlePlayerContact(Collider other)
    {
        if (amount <= 0 || isBeingPickedUp)
            return;

        if (!IsPlayer(other))
            return;

        if (IsBlockedOwner(other))
            return;

        if (Time.time < nextPickupAttemptTime)
            return;

        TryPickup();
    }

    // A fallback for armor prefab trigger/layer setup: query the actual pickup volume.
    // The same pickup transaction, inventory capacity and owner cooldown remain authoritative.
    private void FixedUpdate()
    {
        if (!preparedArmor || pickupCollider == null || amount <= 0 || isBeingPickedUp || Time.time < nextPickupAttemptTime) return;
        Vector3 center = pickupCollider.transform.TransformPoint(pickupCollider.center);
        int n = Physics.OverlapSphereNonAlloc(center, pickupRadius, nearby, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var other = nearby[i];
            if (other == null || !IsPlayer(other) || IsBlockedOwner(other)) continue;
            HandlePlayerContact(other); return;
        }
        nextPickupAttemptTime = Time.time + retryInterval;
    }

    // Transfer available items to inventory and preserve any remainder.
    private void TryPickup()
    {
        InventoryManager inventory =
            InventoryManager.Instance;

        ItemDatabase database =
            ItemDatabase.Instance;

        if (inventory == null || database == null)
        {
            nextPickupAttemptTime =
                Time.time + retryInterval;
            return;
        }

        ItemData item = database.GetItemById(itemId);

        if (item == null && database.GetDefinitionById(itemId) != null)
        {
            database.LoadCatalog(); item = database.GetItemById(itemId);
        }
        if (item == null)
        {
            Debug.LogWarning(
                $"[WorldItem] Unknown ItemId={itemId}.",
                this);

            nextPickupAttemptTime =
                Time.time + retryInterval;
            return;
        }

        isBeingPickedUp = true;

        try
        {
            int previous = amount;

            int remaining =
                inventory.AddItem(item, previous, currentDurability);

            if (remaining < 0 || remaining > previous)
            {
                Debug.LogError(
                    "[WorldItem] Invalid AddItem result.",
                    this);

                nextPickupAttemptTime =
                    Time.time + retryInterval;
                return;
            }

            int picked = previous - remaining;
            amount = remaining;

            if (picked > 0)
            {
                Debug.Log(
                    $"[Pickup] +{picked} {item.name}",
                    this);
                OnItemPickedUp?.Invoke(item, picked);
            }

            if (amount == 0)
            {
                Destroy(gameObject);
                return;
            }

            if (picked == 0 && preparedArmor) Debug.LogWarning($"[ARMOR PICKUP] Inventory has no free slot for {itemId}.", this);
            nextPickupAttemptTime =
                Time.time + retryInterval;
        }
        finally
        {
            isBeingPickedUp = false;
        }
    }
}
