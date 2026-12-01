using UnityEngine;

[DisallowMultipleComponent]
public sealed class ManhPanelAdapter : UiBase
{
    // Open the existing ManhInGame panel; InventoryUI and GridCraftingUI manage their own listeners.
    public override void Show()
    {
        if (!gameObject.activeSelf) gameObject.SetActive(true);
    }

    // Close only the existing presentation GameObject, preserving the single inventory runtime.
    public override void Hide()
    {
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }
}
