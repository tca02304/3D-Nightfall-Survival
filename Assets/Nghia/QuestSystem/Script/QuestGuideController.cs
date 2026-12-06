
using UnityEngine;

public class QuestGuideController : MonoBehaviour
{
    [Header("Targets")]
    [SerializeField] private Transform playerTarget;
    [SerializeField] private Transform stoneTarget;
    [SerializeField] private Transform woodTarget;

    [Header("Visuals")]
    [SerializeField] private StoneMarker stoneMarkerUI;
    [SerializeField] private DirectionIndicator directionIndicator;

    private ResourceType currentGuideType;
    private bool isGuiding;
    private bool subscribedToInventoryManager;
    private bool subscribedToLegacyInventory;

    private void Awake()
    {
        // Ẩn toàn bộ hướng dẫn khi bắt đầu
        HideGuide();
    }

    private void Start()
    {
        if (playerTarget == null)
        {
            var playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null) playerTarget = playerObj.transform;
        }

        // Ưu tiên tích hợp với InventoryManager hiện tại của project; giữ tương thích ResourceInventory cũ nếu có.
        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.OnInventoryChanged += HandleInventoryManagerChanged;
            subscribedToInventoryManager = true;
        }
        if (ResourceInventory.Instance != null)
        {
            ResourceInventory.Instance.OnResourceChanged += HandleResourceChanged;
            subscribedToLegacyInventory = true;
        }
        if (!subscribedToInventoryManager && !subscribedToLegacyInventory)
        {
            Debug.LogWarning("[Quest Guide] Không tìm thấy InventoryManager hoặc ResourceInventory lúc Start.");
        }
    }

    private void OnDestroy()
    {
        if (subscribedToInventoryManager && InventoryManager.Instance != null)
        {
            InventoryManager.Instance.OnInventoryChanged -= HandleInventoryManagerChanged;
        }
        if (subscribedToLegacyInventory && ResourceInventory.Instance != null)
        {
            ResourceInventory.Instance.OnResourceChanged -= HandleResourceChanged;
        }
    }

    private int GetResourceAmount(ResourceType type)
    {
        if (InventoryManager.Instance != null)
        {
            int total = 0;
            var slots = InventoryManager.Instance.Slots;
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
        return ResourceInventory.Instance != null ? ResourceInventory.Instance.GetAmount(type) : 0;
    }

    private void HandleInventoryManagerChanged()
    {
        if (!isGuiding) return;
        int amount = GetResourceAmount(currentGuideType);
        if (amount > 0) HandleResourceChanged(currentGuideType, amount);
    }

    // ==========================================
    // BẮT ĐẦU HƯỚNG DẪN
    // ==========================================

    public void ShowStoneGuide()
    {
        ShowResourceGuide(ResourceType.Stone, stoneTarget);
    }

    public void ShowWoodGuide()
    {
        ShowResourceGuide(ResourceType.Wood, woodTarget);
    }

    private void ShowResourceGuide(ResourceType type, Transform target)
    {
        // Kiểm tra mục tiêu
        if (target == null)
        {
            Debug.LogWarning(
                "[Quest Guide] Chưa gán mục tiêu " + type
            );
            return;
        }

        if (InventoryManager.Instance == null && ResourceInventory.Instance == null)
        {
            Debug.LogWarning(
                "[Quest Guide] InventoryManager và ResourceInventory đều chưa được khởi tạo!"
            );
            return;
        }

        // Không hướng dẫn nếu đã có tài nguyên
        if (GetResourceAmount(type) > 0)
        {
            HideGuide();
            return;
        }

        currentGuideType = type;
        isGuiding = true;

        // Hiển thị vòng tròn chỉ đường
        if (directionIndicator != null)
        {
            directionIndicator.ShowGuide(target);
        }

        // Hiển thị Marker trên tài nguyên
        if (stoneMarkerUI != null)
        {
            string resourceName = type == ResourceType.Stone
                ? "STONE"
                : "WOOD";

            stoneMarkerUI.ShowMarker(target, resourceName);
        }

        Debug.Log(
            "[Quest Guide] Đang chỉ đường đến " + type
        );
    }

    // ==========================================
    // OBSERVER - THEO DÕI TÀI NGUYÊN
    // ==========================================

    private void HandleResourceChanged(
        ResourceType type,
        int totalAmount
    )
    {
        if (!isGuiding || totalAmount <= 0)
            return;

        // Người chơi nhặt Stone đầu tiên
        if (currentGuideType == ResourceType.Stone &&
            type == ResourceType.Stone)
        {
            Debug.Log(
                "[Quest Guide] Đã nhặt Stone đầu tiên!"
            );

            HideGuide();

            // Chuyển sang hướng dẫn Wood
            if (GetResourceAmount(ResourceType.Wood) == 0)
            {
                ShowWoodGuide();
            }
            else
            {
                Debug.Log(
                    "[Quest Guide] Người chơi đã có Wood."
                );
            }
        }

        // Người chơi nhặt Wood đầu tiên
        else if (currentGuideType == ResourceType.Wood &&
                 type == ResourceType.Wood)
        {
            Debug.Log(
                "[Quest Guide] Đã nhặt Wood đầu tiên!"
            );

            HideGuide();

            Debug.Log(
                "[Quest Guide] Hoàn thành hướng dẫn tài nguyên!"
            );
        }
    }

    // ==========================================
    // ẨN HƯỚNG DẪN
    // ==========================================

    public void HideGuide()
    {
        isGuiding = false;

        if (directionIndicator != null)
        {
            directionIndicator.HideGuide();
        }

        if (stoneMarkerUI != null)
        {
            stoneMarkerUI.HideMarker();
        }
    }
}
