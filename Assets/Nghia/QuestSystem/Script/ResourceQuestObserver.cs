
using UnityEngine;

public class ResourceQuestObserver : MonoBehaviour
{
    private ResourceInventory legacyInventory;
    private bool usingInventoryManager;

    private int previousWood;
    private int previousStone;

    private void Start()
    {
        if (InventoryManager.Instance != null)
        {
            usingInventoryManager = true;
            previousWood = CountFromInventoryManager(ResourceType.Wood);
            previousStone = CountFromInventoryManager(ResourceType.Stone);
            InventoryManager.Instance.OnInventoryChanged += HandleInventoryManagerChanged;
            Debug.Log("[Quest] Resource Observer đã đăng ký với InventoryManager.");
            return;
        }

        legacyInventory = ResourceInventory.Instance;

        if (legacyInventory == null)
        {
            Debug.LogWarning(
                "[Quest] Không tìm thấy InventoryManager hoặc ResourceInventory!"
            );
            return;
        }

        // Lấy số lượng hiện tại làm mốc ban đầu.
        previousWood = legacyInventory.GetAmount(ResourceType.Wood);
        previousStone = legacyInventory.GetAmount(ResourceType.Stone);

        // Đăng ký lắng nghe sự kiện.
        legacyInventory.OnResourceChanged += HandleResourceChanged;

        Debug.Log("[Quest] Resource Observer đã đăng ký với ResourceInventory (fallback).");
    }

    private void OnDestroy()
    {
        if (usingInventoryManager && InventoryManager.Instance != null)
        {
            InventoryManager.Instance.OnInventoryChanged -= HandleInventoryManagerChanged;
        }
        if (legacyInventory != null)
        {
            legacyInventory.OnResourceChanged -= HandleResourceChanged;
        }
    }

    private static int CountFromInventoryManager(ResourceType type)
    {
        var inv = InventoryManager.Instance;
        if (inv == null) return 0;
        int total = 0;
        var slots = inv.Slots;
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (slot == null || slot.isEmpty() || slot.Amount <= 0) continue;
            string code = slot.ItemCode;
            if (string.IsNullOrEmpty(code) && ItemDatabase.Instance != null)
            {
                var def = ItemDatabase.Instance.GetDefinitionById(slot.ItemId);
                if (def != null) code = def.ItemCode;
            }
            if (type == ResourceType.Stone &&
                (slot.ItemId == 6 || string.Equals(code, "stone", System.StringComparison.OrdinalIgnoreCase)))
            {
                total += slot.Amount;
            }
            else if (type == ResourceType.Wood &&
                (slot.ItemId == 1 || (!string.IsNullOrEmpty(code) && code.StartsWith("wood", System.StringComparison.OrdinalIgnoreCase))))
            {
                total += slot.Amount;
            }
        }
        return total;
    }

    private void HandleInventoryManagerChanged()
    {
        HandleResourceChanged(ResourceType.Wood, CountFromInventoryManager(ResourceType.Wood));
        HandleResourceChanged(ResourceType.Stone, CountFromInventoryManager(ResourceType.Stone));
    }

    private void HandleResourceChanged(
        ResourceType type,
        int currentAmount)
    {
        int amountCollected = 0;

        switch (type)
        {
            case ResourceType.Wood:
                amountCollected = currentAmount - previousWood;
                previousWood = currentAmount;
                break;

            case ResourceType.Stone:
                amountCollected = currentAmount - previousStone;
                previousStone = currentAmount;
                break;
        }

        if (amountCollected <= 0)
            return;

        string targetId = type == ResourceType.Wood
            ? "1"
            : "6";

        QuestEvents.Raise(
            QuestObjectiveType.CollectResource,
            targetId,
            amountCollected
        );

        Debug.Log(
            $"[Quest] Collected {type}: +{amountCollected}"
        );
    }
}
