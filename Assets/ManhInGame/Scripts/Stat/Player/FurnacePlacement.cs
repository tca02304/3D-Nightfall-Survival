using System;
using Nightfall.Crafting;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Nightfall.Stats
{
    [DisallowMultipleComponent]
    public sealed class FurnacePlacement : MonoBehaviour
    {
        private const string FurnaceCode = "furnace";
        private const string CraftingTableCode = "crafting_table";

        [Header("Placeable Station Prefabs")]
        [SerializeField] private FurnaceController stationPrefab;
        [SerializeField] private GameObject craftingTablePrefab;

        [Header("Placement Settings")]
        [SerializeField] private Camera viewCamera;
        [SerializeField] private LayerMask groundMask;
        [SerializeField, Min(1f)] private float reach = 6.5f;
        [SerializeField, Range(0f, 60f)] private float maxSlope = 35f;
        [SerializeField] private Key placeKey = Key.F;
        [SerializeField] private bool allowRightClickToPlace = true;
        [SerializeField, Min(0.3f)] private float minDistanceFromPlayer = 1.0f;

        private readonly RaycastHit[] raycastBuffer = new RaycastHit[24];
        private readonly Collider[] overlapBuffer = new Collider[32];

        public FurnaceController FurnaceStationPrefab => stationPrefab;
        public GameObject CraftingTablePrefab => craftingTablePrefab;

        private void Update()
        {
            if (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked) return;

            bool pressedKey = Keyboard.current != null && Keyboard.current[placeKey].wasPressedThisFrame;
            bool pressedRightClick = allowRightClickToPlace && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
            if (!pressedKey && !pressedRightClick) return;

            TryPlace();
        }

        [ContextMenu("Debug / Give Furnace (Play Mode)")]
        private void GiveFurnace() => GiveItemByCode(FurnaceCode);

        [ContextMenu("Debug / Give Crafting Table (Play Mode)")]
        private void GiveCraftingTable() => GiveItemByCode(CraftingTableCode);

        private void GiveItemByCode(string code)
        {
            if (!Application.isPlaying || ItemDatabase.Instance == null || InventoryManager.Instance == null) return;
            var definition = ItemDatabase.Instance.Catalog.GetByCode(code);
            if (definition == null) { Debug.LogWarning($"[StationPlacement] Item definition missing: {code}", this); return; }
            var data = ItemDatabase.Instance.GetItemById(definition.ItemId);
            if (data != null) InventoryManager.Instance.AddItem(data, 1);
        }

        public static bool IsPlaceableStationCode(string itemCode)
        {
            return string.Equals(itemCode, FurnaceCode, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(itemCode, CraftingTableCode, StringComparison.OrdinalIgnoreCase);
        }

        private Camera ResolveCamera()
        {
            if (viewCamera != null && viewCamera.isActiveAndEnabled) return viewCamera;
            foreach (var cam in GetComponentsInChildren<Camera>(true))
            {
                if (cam.isActiveAndEnabled && cam.CompareTag("MainCamera"))
                {
                    viewCamera = cam;
                    return viewCamera;
                }
            }
            if (Camera.main != null) viewCamera = Camera.main;
            return viewCamera;
        }

        private int BuildGroundRaycastMask()
        {
            int mask = groundMask.value;
            if (mask == 0)
            {
                mask = LayerMask.GetMask("Default", "Ground", "Village");
                if (mask == 0) mask = ~0;
            }
            // Always include Village/Ground/Default so terrain and village floors are valid ground surfaces.
            int defaultLayer = LayerMask.NameToLayer("Default");
            int groundLayer = LayerMask.NameToLayer("Ground");
            int villageLayer = LayerMask.NameToLayer("Village");
            if (defaultLayer >= 0) mask |= (1 << defaultLayer);
            if (groundLayer >= 0) mask |= (1 << groundLayer);
            if (villageLayer >= 0) mask |= (1 << villageLayer);

            // Never raycast into local player body, viewmodels, held items, UI, water, or ignore-raycast.
            StripLayer(ref mask, "Ignore Raycast");
            StripLayer(ref mask, "PlayerBody");
            StripLayer(ref mask, "ViewModel");
            StripLayer(ref mask, "PlayerHeldItem");
            StripLayer(ref mask, "UI");
            StripLayer(ref mask, "Water");
            return mask;
        }

        private int BuildObstacleMask()
        {
            int mask = ~0;
            StripLayer(ref mask, "Ignore Raycast");
            StripLayer(ref mask, "PlayerBody");
            StripLayer(ref mask, "ViewModel");
            StripLayer(ref mask, "PlayerHeldItem");
            StripLayer(ref mask, "UI");
            StripLayer(ref mask, "Water");
            return mask;
        }

        private static void StripLayer(ref int mask, string layerName)
        {
            int layer = LayerMask.NameToLayer(layerName);
            if (layer >= 0) mask &= ~(1 << layer);
        }

        private bool TryFindGroundHit(Camera cam, out RaycastHit bestHit)
        {
            bestHit = default;
            int mask = BuildGroundRaycastMask();
            int count = Physics.RaycastNonAlloc(
                cam.transform.position,
                cam.transform.forward,
                raycastBuffer,
                reach,
                mask,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = raycastBuffer[i];
                if (h.collider == null) continue;
                if (h.collider.transform.IsChildOf(transform) || h.collider.transform == transform) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestHit = h;
                    found = true;
                }
            }
            return found;
        }

        public bool TryPlace()
        {
            var hotbar = HotbarManager.Instance;
            var inv = InventoryManager.Instance;
            if (hotbar == null || inv == null) return false;
            if (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked) return false;

            var item = hotbar.GetSelectedItem();
            if (item == null || !IsPlaceableStationCode(item.itemCode)) return false;

            bool isFurnace = string.Equals(item.itemCode, FurnaceCode, StringComparison.OrdinalIgnoreCase);
            bool isCraftingTable = string.Equals(item.itemCode, CraftingTableCode, StringComparison.OrdinalIgnoreCase);
            string displayName = isCraftingTable ? "Crafting Table" : "Furnace";

            GameObject prefabToSpawn = isFurnace
                ? (stationPrefab != null ? stationPrefab.gameObject : null)
                : craftingTablePrefab;

            if (prefabToSpawn == null)
            {
                Debug.LogError($"[StationPlacement] Missing prefab reference for '{item.itemCode}'.", this);
                ShowWarningToast($"Cannot place {displayName}: prefab missing.");
                return false;
            }

            Camera cam = ResolveCamera();
            if (cam == null)
            {
                Debug.LogWarning("[StationPlacement] Missing camera reference.", this);
                return false;
            }

            int index = hotbar.SelectedInventoryIndex;
            if (index < 0 || index >= inv.Slots.Count || inv.Slots[index].ItemId != item.id || inv.Slots[index].Amount < 1)
                return false;

            if (!TryFindGroundHit(cam, out RaycastHit hit))
            {
                ShowWarningToast($"Aim at ground within range to place {displayName}.");
                return false;
            }

            if (Vector3.Angle(hit.normal, Vector3.up) > maxSlope)
            {
                ShowWarningToast($"Ground is too steep to place {displayName}.");
                return false;
            }

            // Ensure player is not placing directly inside their own feet.
            Vector3 flatDelta = hit.point - transform.position;
            flatDelta.y = 0f;
            if (flatDelta.magnitude < minDistanceFromPlayer)
            {
                ShowWarningToast($"Step back slightly to place {displayName}.");
                return false;
            }

            Quaternion yaw = Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f);
            GameObject spawned = Instantiate(prefabToSpawn, hit.point, yaw);
            spawned.transform.position = hit.point;
            spawned.transform.rotation = yaw;
            SetLayerRecursive(spawned, LayerMask.NameToLayer("Default"));
            Physics.SyncTransforms();

            if (!TryGetSolidBounds(spawned, out Bounds bounds))
            {
                DestroySafe(spawned);
                return false;
            }

            // Align bottom of the station collider cleanly flush with ground surface.
            float liftY = (hit.point.y - bounds.min.y) + 0.02f;
            spawned.transform.position += Vector3.up * liftY;
            Physics.SyncTransforms();

            if (!TryGetSolidBounds(spawned, out bounds))
            {
                DestroySafe(spawned);
                return false;
            }

            // Check clearance against real world obstacles (ignoring ground surface hit, self, player, and pickup triggers).
            Vector3 checkHalfExtents = new Vector3(
                Mathf.Max(0.15f, bounds.extents.x * 0.85f),
                Mathf.Max(0.15f, bounds.extents.y * 0.85f),
                Mathf.Max(0.15f, bounds.extents.z * 0.85f));
            Vector3 checkCenter = bounds.center + Vector3.up * 0.08f;

            int overlapCount = Physics.OverlapBoxNonAlloc(
                checkCenter,
                checkHalfExtents,
                overlapBuffer,
                Quaternion.identity,
                BuildObstacleMask(),
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < overlapCount; i++)
            {
                Collider other = overlapBuffer[i];
                if (other == null) continue;
                if (other == hit.collider) continue;
                if (other.transform.IsChildOf(spawned.transform) || other.transform == spawned.transform) continue;
                if (other.transform.IsChildOf(transform) || other.transform == transform) continue;
                if (other is TerrainCollider) continue;

                DestroySafe(spawned);
                ShowWarningToast($"Not enough clear space here to place {displayName}.");
                return false;
            }

            if (isFurnace)
            {
                var fc = spawned.GetComponent<FurnaceController>();
                if (fc == null || !fc.Initialize())
                {
                    DestroySafe(spawned);
                    ShowWarningToast("Failed to initialize Furnace.");
                    return false;
                }
            }
            else if (isCraftingTable)
            {
                if (spawned.GetComponent<CraftingTableStation>() == null)
                    spawned.AddComponent<CraftingTableStation>();
            }

            // Atomic item consumption: only deduct after placement fully succeeds.
            if (!inv.RemoveItemAt(index, 1))
            {
                DestroySafe(spawned);
                return false;
            }

            string actionHint = isCraftingTable ? "Press [E] to craft." : "Press [E] to smelt.";
            ShowHighlightToast($"{displayName} placed! {actionHint}", 2f);
            Debug.Log($"[StationPlacement] Placed {displayName} at {spawned.transform.position}.", spawned);
            return true;
        }

        private static void ShowWarningToast(string msg)
        {
            if (Application.isPlaying) GameplayFeedbackToastUI.ShowWarning(msg);
        }

        private static void ShowHighlightToast(string msg, float duration)
        {
            if (Application.isPlaying) GameplayFeedbackToastUI.ShowHighlight(msg, duration);
        }

        private static bool TryGetSolidBounds(GameObject root, out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;
            var box = root.GetComponent<BoxCollider>();
            if (box != null && box.enabled && !box.isTrigger)
            {
                bounds = box.bounds;
                return bounds.size.sqrMagnitude > 0.0001f;
            }

            foreach (var col in root.GetComponentsInChildren<Collider>(false))
            {
                if (col == null || !col.enabled || col.isTrigger) continue;
                if (!hasBounds) { bounds = col.bounds; hasBounds = true; }
                else bounds.Encapsulate(col.bounds);
            }
            if (hasBounds) return true;

            foreach (var rend in root.GetComponentsInChildren<Renderer>(false))
            {
                if (rend == null || !rend.enabled) continue;
                if (!hasBounds) { bounds = rend.bounds; hasBounds = true; }
                else bounds.Encapsulate(rend.bounds);
            }
            return hasBounds;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null || layer < 0) return;
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        private static void DestroySafe(GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
    }
}
