using Nightfall.Crafting;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Nightfall.Stats
{
    [DisallowMultipleComponent]
    public sealed class PlayerWorldInteraction : MonoBehaviour
    {
        [SerializeField] private Key interactKey = Key.E;
        [SerializeField, Min(0.5f)] private float reach = 3.5f;
        [SerializeField] private PlayerStatProvider player;
        [Header("Camera look-at detection")]
        [SerializeField] private Camera interactionCamera;
        [SerializeField] private bool requireLookAtChest = true;
        [SerializeField, Range(10f, 120f)] private float maxLookAngle = 55f;
        [SerializeField] private LayerMask raycastMask = ~0;
        [SerializeField, Min(0.25f)] private float feedbackMessageDuration = 1.5f;
        [Header("Nearby [E] prompt (Player/HUDCanvas/HUD)")]
        [SerializeField] private TMP_Text interactionPrompt;
        [SerializeField, Min(0.05f)] private float scanInterval = 0.1f;
        private float nextScan;
        private float feedbackUntil;
        private string feedbackMessage;
        private FurnaceController nearestFurnace;
        private CraftingTableStation nearestCraftingTable;
        private ChestPowerupReward nearestChest;
        private PowerupPickup nearestPowerup;
        private CollectableRock nearestWorldPickup;
        private readonly Collider[] pickupScanBuffer = new Collider[48];

        public string CurrentPromptText => interactionPrompt != null && interactionPrompt.gameObject.activeSelf ? interactionPrompt.text : string.Empty;

        // Resolve local player and clear the prompt before game input starts.
        private void Awake()
        {
            if (player == null) player = GetComponent<PlayerStatProvider>();
            ResolveCamera();
            SetPrompt(null);
        }

        private Camera ResolveCamera()
        {
            if (interactionCamera != null && interactionCamera.isActiveAndEnabled) return interactionCamera;
            foreach (var cam in GetComponentsInChildren<Camera>(true))
            {
                if (cam.isActiveAndEnabled && cam.CompareTag("MainCamera"))
                {
                    interactionCamera = cam;
                    return interactionCamera;
                }
            }
            if (Camera.main != null) interactionCamera = Camera.main;
            return interactionCamera;
        }

        private bool IsInputBlocked()
        {
            if (player == null || Time.timeScale == 0f) return true;
            if (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked) return true;
            return false;
        }

        // Scan nearby world stations periodically; only the one closest interaction consumes E.
        private void Update()
        {
            if (IsInputBlocked())
            {
                nearestFurnace = null;
                nearestCraftingTable = null;
                nearestChest = null;
                nearestPowerup = null;
                nearestWorldPickup = null;
                SetPrompt(null);
                return;
            }
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + scanInterval;
                FindNearest();
            }
            if (Keyboard.current != null && Keyboard.current[interactKey].wasPressedThisFrame)
                InteractNearest();
        }

        // Drop prompt visibility immediately when the player object or component is disabled.
        private void OnDisable()
        {
            feedbackUntil = 0f;
            feedbackMessage = null;
            SetPrompt(null);
        }

        private float GetSurfaceDistanceSqr(Component target, Vector3 origin, out Vector3 targetCenter)
        {
            targetCenter = target.transform.position;
            if (target == null) return float.PositiveInfinity;
            var cols = target.GetComponentsInChildren<Collider>(false);
            float best = float.PositiveInfinity;
            bool foundCollider = false;
            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                if (c == null || !c.enabled || c.isTrigger) continue;
                foundCollider = true;
                Vector3 closest = (c is MeshCollider mc && !mc.convex)
                    ? c.bounds.ClosestPoint(origin)
                    : c.ClosestPoint(origin);
                float d = (closest - origin).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    targetCenter = c.bounds.center;
                }
            }
            if (foundCollider) return best;
            return (target.transform.position - origin).sqrMagnitude;
        }

        private bool IsWithinView(Camera cam, Vector3 targetPoint)
        {
            if (cam == null) return true;
            Vector3 toTarget = targetPoint - cam.transform.position;
            if (toTarget.sqrMagnitude < 0.0001f) return true;
            float angle = Vector3.Angle(cam.transform.forward, toTarget);
            return angle <= maxLookAngle;
        }

        private int BuildEffectiveRaycastMask()
        {
            int mask = raycastMask.value;
            int ignoreRaycast = LayerMask.NameToLayer("Ignore Raycast");
            int playerBody = LayerMask.NameToLayer("PlayerBody");
            int viewModel = LayerMask.NameToLayer("ViewModel");
            int heldItem = LayerMask.NameToLayer("PlayerHeldItem");
            if (ignoreRaycast >= 0) mask &= ~(1 << ignoreRaycast);
            if (playerBody >= 0) mask &= ~(1 << playerBody);
            if (viewModel >= 0) mask &= ~(1 << viewModel);
            if (heldItem >= 0) mask &= ~(1 << heldItem);
            return mask;
        }

        // Pick the looked-at or nearest active, unopened chest, furnace, or powerup within reach.
        private void FindNearest()
        {
            Camera cam = ResolveCamera();
            Vector3 origin = cam != null ? cam.transform.position : transform.position;
            float effectiveReach = Mathf.Max(reach, 3.25f);
            float maxDistSqr = effectiveReach * effectiveReach;

            nearestFurnace = null;
            nearestCraftingTable = null;
            nearestChest = null;
            nearestPowerup = null;
            nearestWorldPickup = null;

            // 1. Prioritize direct camera crosshair raycast hits within reach.
            if (cam != null)
            {
                Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                if (Physics.Raycast(ray, out RaycastHit hit, effectiveReach + 1.5f, BuildEffectiveRaycastMask(), QueryTriggerInteraction.Collide))
                {
                    var pickup = hit.collider.GetComponentInParent<PowerupPickup>();
                    if (pickup != null && pickup.IsAvailable && player.Powerups != null &&
                        player.Powerups.CanAdd(pickup.Definition.Code, pickup.Stacks) &&
                        hit.distance <= effectiveReach)
                    {
                        nearestPowerup = pickup;
                    }
                    else
                    {
                        var furnace = hit.collider.GetComponentInParent<FurnaceController>();
                        if (furnace != null && furnace.isActiveAndEnabled && hit.distance <= effectiveReach)
                        {
                            nearestFurnace = furnace;
                        }
                        else
                        {
                            var craftingTable = hit.collider.GetComponentInParent<CraftingTableStation>();
                            if (craftingTable != null && craftingTable.isActiveAndEnabled && hit.distance <= effectiveReach)
                            {
                                nearestCraftingTable = craftingTable;
                            }
                            else
                            {
                                var chest = hit.collider.GetComponentInParent<ChestPowerupReward>();
                                if (chest != null && chest.isActiveAndEnabled && !chest.IsOpened && hit.distance <= effectiveReach)
                                {
                                    nearestChest = chest;
                                }
                                else
                                {
                                    var worldPickup = hit.collider.GetComponentInParent<CollectableRock>();
                                    if (worldPickup != null && worldPickup.CanPickup && worldPickup.AllowInteractKeyPickup &&
                                        hit.distance <= Mathf.Min(effectiveReach, Mathf.Max(2.0f, worldPickup.interactDistance)))
                                    {
                                        nearestWorldPickup = worldPickup;
                                    }
                                }
                            }
                        }
                    }
                }
            }

            // 2. Fallback to nearest interactable by collider surface distance (respecting look angle).
            if (nearestPowerup == null && nearestFurnace == null && nearestCraftingTable == null && nearestChest == null && nearestWorldPickup == null)
            {
                float best = maxDistSqr;
                foreach (var candidate in FindObjectsByType<ChestPowerupReward>(FindObjectsSortMode.None))
                {
                    if (!candidate.isActiveAndEnabled || candidate.IsOpened) continue;
                    float d = GetSurfaceDistanceSqr(candidate, origin, out Vector3 center);
                    if (d > best) continue;
                    if (requireLookAtChest && !IsWithinView(cam, center)) continue;
                    best = d;
                    nearestChest = candidate;
                    nearestFurnace = null;
                    nearestCraftingTable = null;
                    nearestPowerup = null;
                }
                foreach (var candidate in FindObjectsByType<FurnaceController>(FindObjectsSortMode.None))
                {
                    if (!candidate.isActiveAndEnabled) continue;
                    float d = GetSurfaceDistanceSqr(candidate, origin, out Vector3 center);
                    if (d > best) continue;
                    if (cam != null && !IsWithinView(cam, center)) continue;
                    best = d;
                    nearestFurnace = candidate;
                    nearestCraftingTable = null;
                    nearestChest = null;
                    nearestPowerup = null;
                }
                foreach (var candidate in FindObjectsByType<CraftingTableStation>(FindObjectsSortMode.None))
                {
                    if (!candidate.isActiveAndEnabled) continue;
                    float d = GetSurfaceDistanceSqr(candidate, origin, out Vector3 center);
                    if (d > best) continue;
                    if (cam != null && !IsWithinView(cam, center)) continue;
                    best = d;
                    nearestCraftingTable = candidate;
                    nearestFurnace = null;
                    nearestChest = null;
                    nearestPowerup = null;
                }
                foreach (var candidate in FindObjectsByType<PowerupPickup>(FindObjectsSortMode.None))
                {
                    if (!candidate.IsAvailable || player.Powerups == null ||
                        !player.Powerups.CanAdd(candidate.Definition.Code, candidate.Stacks)) continue;
                    float d = GetSurfaceDistanceSqr(candidate, origin, out _);
                    if (d > best) continue;
                    best = d;
                    nearestPowerup = candidate;
                    nearestFurnace = null;
                    nearestCraftingTable = null;
                    nearestChest = null;
                }

                // Scan nearby ground pickups (Small Stone, Wheat, Coal) within look cone for [E] Pick up prompt.
                if (nearestPowerup == null && nearestFurnace == null && nearestCraftingTable == null && nearestChest == null)
                {
                    int hitCount = Physics.OverlapSphereNonAlloc(origin, effectiveReach, pickupScanBuffer, BuildEffectiveRaycastMask(), QueryTriggerInteraction.Collide);
                    float bestScore = float.PositiveInfinity;
                    for (int i = 0; i < hitCount; i++)
                    {
                        Collider col = pickupScanBuffer[i];
                        if (col == null) continue;
                        var candidate = col.GetComponentInParent<CollectableRock>();
                        if (candidate == null || !candidate.CanPickup || !candidate.AllowInteractKeyPickup) continue;
                        float allowed = Mathf.Min(effectiveReach, Mathf.Max(2.0f, candidate.interactDistance));
                        Vector3 toTarget = candidate.transform.position - origin;
                        float distSqr = toTarget.sqrMagnitude;
                        if (distSqr > allowed * allowed) continue;
                        if (cam != null && !IsWithinView(cam, candidate.transform.position)) continue;
                        // Prefer item closest to crosshair angle and distance.
                        float angleWeight = cam != null ? Vector3.Angle(cam.transform.forward, toTarget) * 0.08f : 0f;
                        float score = Mathf.Sqrt(distSqr) + angleWeight;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            nearestWorldPickup = candidate;
                        }
                    }
                }
            }

            if (Time.unscaledTime < feedbackUntil && !string.IsNullOrEmpty(feedbackMessage))
            {
                SetPrompt(feedbackMessage);
                return;
            }

            string prompt = null;
            if (nearestPowerup != null)
            {
                prompt = "[E] Pick up " + nearestPowerup.PickupDisplayName;
            }
            else if (nearestFurnace != null)
            {
                prompt = "[E] Open Furnace";
            }
            else if (nearestCraftingTable != null)
            {
                prompt = "[E] Open " + nearestCraftingTable.DisplayName;
            }
            else if (nearestChest != null)
            {
                int cost = nearestChest.GoldCost;
                prompt = cost > 0 ? $"[E] Open Chest ({cost}G)" : "[E] Open Chest";
            }
            else if (nearestWorldPickup != null)
            {
                prompt = "[E] Pick up " + nearestWorldPickup.PickupDisplayName;
            }
            else if (HotbarManager.Instance != null)
            {
                var held = HotbarManager.Instance.GetSelectedItem();
                if (held != null && FurnacePlacement.IsPlaceableStationCode(held.itemCode))
                    prompt = $"[F / Right-Click] Place {held.name}";
            }
            SetPrompt(prompt);
        }

        // Execute the nearest station action, rechecking proximity at the instant E is pressed.
        public void InteractNearest()
        {
            if (IsInputBlocked()) return;
            FindNearest();
            if (nearestPowerup != null)
            {
                nearestPowerup.TryCollect(player);
                FindNearest();
            }
            else if (nearestFurnace != null)
            {
                if (UIManager.Instance != null)
                    UIManager.Instance.OpenFurnace(nearestFurnace);
                SetPrompt(null);
            }
            else if (nearestCraftingTable != null)
            {
                nearestCraftingTable.OpenCrafting();
                SetPrompt(null);
            }
            else if (nearestChest != null)
            {
                var result = nearestChest.TryOpen(player);
                if (result == ChestOpenResult.Success)
                {
                    nearestChest = null;
                    FindNearest();
                }
                else if (result == ChestOpenResult.InsufficientGold)
                {
                    feedbackMessage = $"Not enough Gold ({nearestChest.GoldCost}G required)";
                    feedbackUntil = Time.unscaledTime + feedbackMessageDuration;
                    SetPrompt(feedbackMessage);
                }
                else
                {
                    Debug.LogWarning($"[Chest] Cannot open {nearestChest.name}: {result}; cost: {nearestChest.GoldCost}", nearestChest);
                }
            }
            else if (nearestWorldPickup != null)
            {
                if (!nearestWorldPickup.TryPickup(out bool inventoryFull) && inventoryFull)
                {
                    feedbackMessage = "Inventory full!";
                    feedbackUntil = Time.unscaledTime + feedbackMessageDuration;
                    SetPrompt(feedbackMessage);
                    return;
                }
                nearestWorldPickup = null;
                FindNearest();
            }
        }

        // Toggle only this HUD label, without disabling the surrounding gameplay canvas.
        private void SetPrompt(string message)
        {
            if (interactionPrompt == null) return;
            bool show = !string.IsNullOrEmpty(message);
            if (show && interactionPrompt.text != message) interactionPrompt.text = message;
            if (interactionPrompt.gameObject.activeSelf != show) interactionPrompt.gameObject.SetActive(show);
        }
    }
}
