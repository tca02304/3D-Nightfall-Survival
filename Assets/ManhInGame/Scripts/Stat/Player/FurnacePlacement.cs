using Nightfall.Crafting;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Nightfall.Stats
{
    [DisallowMultipleComponent]
    public sealed class FurnacePlacement : MonoBehaviour
    {
        [SerializeField] private FurnaceController stationPrefab;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private LayerMask groundMask;
        [SerializeField, Min(1)] private float reach = 5f;
        [SerializeField, Range(0, 60)] private float maxSlope = 25f;
        [SerializeField] private Key placeKey = Key.F;
        private void Update()
        {
            if (Keyboard.current == null || !Keyboard.current[placeKey].wasPressedThisFrame) return;
            TryPlace();
        }
        [ContextMenu("Debug / Give Furnace (Play Mode)")]
        private void GiveFurnace()
        {
            if (!Application.isPlaying || ItemDatabase.Instance == null || InventoryManager.Instance == null) return;
            var definition = ItemDatabase.Instance.Catalog.GetByCode("furnace");
            if (definition == null) { Debug.LogWarning("[Furnace] Item definition missing.", this); return; }
            var data = ItemDatabase.Instance.GetItemById(definition.ItemId);
            if (data != null) InventoryManager.Instance.AddItem(data, 1);
        }
        public bool TryPlace()
        {
            var hotbar = HotbarManager.Instance; var inv = InventoryManager.Instance;
            if (hotbar == null || inv == null || stationPrefab == null) return false;
            if (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked) return false;
            var item = hotbar.GetSelectedItem();
            if (item == null || item.itemCode != "furnace") return false;
            if (viewCamera == null) viewCamera = Camera.main;
            if (groundMask.value == 0) groundMask = LayerMask.GetMask("Default", "Ground");
            if (viewCamera == null || groundMask.value == 0) { Debug.LogWarning("[Furnace] Assign camera and Ground Mask.", this); return false; }
            if (!Physics.Raycast(viewCamera.transform.position, viewCamera.transform.forward, out var hit, reach, groundMask, QueryTriggerInteraction.Ignore) || Vector3.Angle(hit.normal, Vector3.up) > maxSlope)
            {
                GameplayFeedbackToastUI.ShowWarning("Aim at flat ground within range to place Furnace.");
                return false;
            }
            int index = hotbar.SelectedInventoryIndex;
            if (index < 0 || index >= inv.Slots.Count || inv.Slots[index].ItemId != item.id || inv.Slots[index].Amount < 1) return false;
            var yaw = Quaternion.Euler(0, viewCamera.transform.eulerAngles.y, 0);
            var station = Instantiate(stationPrefab, hit.point, yaw);
            // Align the bottom of the authored station collider to ground.
            var box = station.GetComponent<BoxCollider>();
            Physics.SyncTransforms();
            if (box == null) { Destroy(station.gameObject); return false; }
            station.transform.position += Vector3.up * (hit.point.y - box.bounds.min.y + .03f);
            Physics.SyncTransforms();
            var bounds = box.bounds;
            foreach (var other in Physics.OverlapBox(bounds.center, bounds.extents * .93f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                if (other == hit.collider || other.transform.IsChildOf(station.transform)) continue;
                Destroy(station.gameObject);
                GameplayFeedbackToastUI.ShowWarning("Not enough clear space here — step back slightly to place Furnace.");
                return false;
            }
            if (!station.Initialize() || !inv.RemoveItemAt(index, 1)) { Destroy(station.gameObject); return false; }
            GameplayFeedbackToastUI.ShowHighlight("Furnace placed! Press [E] to smelt.", 2f);
            Debug.Log("[Furnace] Placed one station.", station); return true;
        }
    }
}
