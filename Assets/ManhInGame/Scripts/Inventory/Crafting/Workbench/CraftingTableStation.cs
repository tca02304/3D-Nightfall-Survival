using UnityEngine;

namespace Nightfall.Crafting
{
    /// <summary>
    /// Placed world Crafting Table (Workbench) station.
    /// Interacting with [E] via PlayerWorldInteraction opens the existing 3x3 Crafting UI.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CraftingTableStation : MonoBehaviour
    {
        [SerializeField] private string displayName = "Crafting Table";

        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? "Crafting Table" : displayName;

        public void OpenCrafting()
        {
            if (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked)
                return;

            GameEvents.OnRequestCraftingUI?.Invoke();
        }
    }
}
