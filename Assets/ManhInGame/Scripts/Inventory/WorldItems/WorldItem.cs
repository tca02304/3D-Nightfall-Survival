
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
        sphere.radius = pickupRadius;
        sphere.enabled = true;

        return sphere;
    }

    // Initialize the spawned world item with its ItemId and stack amount.
    public void Setup(int newItemId, int newAmount)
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
               other.transform.root.CompareTag("Player");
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
                inventory.AddItem(item, previous);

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
            }

            if (amount == 0)
            {
                Destroy(gameObject);
                return;
            }

            nextPickupAttemptTime =
                Time.time + retryInterval;
        }
        finally
        {
            isBeingPickedUp = false;
        }
    }
}
