
using UnityEngine;

public class CraftingQuestObserver : MonoBehaviour
{
    private bool subscribedLegacy;

    private void Start()
    {
        GridCraftingController.OnItemCrafted += HandleGridCrafted;

        if (CraftingManager.Instance != null)
        {
            CraftingManager.Instance.OnCrafted += HandleCrafted;
            subscribedLegacy = true;
        }

        Debug.Log("[Quest] Crafting Observer đã đăng ký với GridCraftingController.");
    }

    private void OnDestroy()
    {
        GridCraftingController.OnItemCrafted -= HandleGridCrafted;

        if (subscribedLegacy && CraftingManager.Instance != null)
        {
            CraftingManager.Instance.OnCrafted -= HandleCrafted;
        }
    }

    private void HandleGridCrafted(int outputItemId, int outputAmount)
    {
        if (outputItemId <= 0 || outputAmount <= 0) return;

        QuestEvents.Raise(
            QuestObjectiveType.CraftItem,
            outputItemId.ToString(),
            outputAmount
        );

        Debug.Log($"[Quest] Crafted Item ID (Grid): {outputItemId}, Amount: {outputAmount}");
    }

    private void HandleCrafted(RecipeData recipe)
    {
        if (recipe == null) return;

        QuestEvents.Raise(
            QuestObjectiveType.CraftItem,
            recipe.outputItemId.ToString(),
            recipe.outputAmount
        );

        Debug.Log(
            $"[Quest] Crafted Item ID: {recipe.outputItemId}, Amount: {recipe.outputAmount}"
        );
    }
}
