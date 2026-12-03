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
        [SerializeField, Min(0.5f)] private float reach = 3f;
        [SerializeField] private PlayerStatProvider player;
        [Header("Nearby [E] prompt (Player/HUDCanvas/HUD)")]
        [SerializeField] private TMP_Text interactionPrompt;
        [SerializeField, Min(0.05f)] private float scanInterval = 0.15f;
        private float nextScan;
        private FurnaceController nearestFurnace;
        private ChestPowerupReward nearestChest;
        private PowerupPickup nearestPowerup;

        // Resolve local player and clear the prompt before game input starts.
        private void Awake()
        {
            if (player == null) player = GetComponent<PlayerStatProvider>();
            SetPrompt(null);
        }

        // Scan nearby world stations periodically; only the one closest interaction consumes E.
        private void Update()
        {
            if (UIManager.Instance == null || player == null || UIManager.Instance.IsGameplayInputBlocked)
            {
                nearestFurnace = null;
                nearestChest = null;
                nearestPowerup = null;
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
        private void OnDisable() => SetPrompt(null);

        // Pick the nearest active, unopened chest or active furnace within reach.
        private void FindNearest()
        {
            float best = reach * reach;
            nearestFurnace = null;
            nearestChest = null;
            nearestPowerup = null;
            foreach (var candidate in FindObjectsByType<ChestPowerupReward>(FindObjectsSortMode.None))
            {
                if (!candidate.isActiveAndEnabled || candidate.IsOpened) continue;
                float d = (candidate.transform.position - transform.position).sqrMagnitude;
                if (d > best) continue;
                best = d;
                nearestChest = candidate;
                nearestFurnace = null;
                nearestPowerup = null;
            }
            foreach (var candidate in FindObjectsByType<FurnaceController>(FindObjectsSortMode.None))
            {
                if (!candidate.isActiveAndEnabled) continue;
                float d = (candidate.transform.position - transform.position).sqrMagnitude;
                if (d > best) continue;
                best = d;
                nearestFurnace = candidate;
                nearestChest = null;
                nearestPowerup = null;
            }
            foreach (var candidate in FindObjectsByType<PowerupPickup>(FindObjectsSortMode.None))
            {
                if (!candidate.IsAvailable || player.Powerups == null ||
                    !player.Powerups.CanAdd(candidate.Definition.Code, candidate.Stacks)) continue;
                float d = (candidate.transform.position - transform.position).sqrMagnitude;
                if (d > best) continue;
                best = d;
                nearestPowerup = candidate;
                nearestFurnace = null;
                nearestChest = null;
            }
            SetPrompt(nearestPowerup != null ? "[E] Pick up " + nearestPowerup.PickupDisplayName :
                nearestFurnace != null ? "[E] Open Furnace" : nearestChest != null ? "[E] Open Chest" : null);
        }

        // Execute the nearest station action, rechecking proximity at the instant E is pressed.
        public void InteractNearest()
        {
            if (UIManager.Instance == null || UIManager.Instance.IsGameplayInputBlocked || player == null) return;
            FindNearest();
            if (nearestPowerup != null)
            {
                nearestPowerup.TryCollect(player);
                FindNearest();
            }
            else if (nearestFurnace != null)
            {
                UIManager.Instance.OpenFurnace(nearestFurnace);
                SetPrompt(null);
            }
            else if (nearestChest != null)
            {
                var result = nearestChest.TryOpen(player);
                if (result != ChestOpenResult.Success)
                    Debug.LogWarning($"[Chest] Cannot open {nearestChest.name}: {result}; cost: {nearestChest.GoldCost}", nearestChest);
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
