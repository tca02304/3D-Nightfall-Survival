using UnityEngine;

public class Hotbar : MonoBehaviour
{
    private InventoryCell[] cells;

    private InventoryCell[] inventoryCells;

    public InventoryUI inventory;

    public InventoryItem currentItem;

    private int oldActive = -1;

    private int currentActive;

    private int max = 6;

    public static Hotbar Instance;

    private float sendDelay = 0.25f;

    private static readonly KeyCode[] primaryHotbarKeys =
    {
        KeyCode.Alpha1,
        KeyCode.Alpha2,
        KeyCode.Alpha3,
        KeyCode.Alpha4,
        KeyCode.Alpha5,
        KeyCode.Alpha6,
        KeyCode.Alpha7
    };

    private static readonly KeyCode[] numpadHotbarKeys =
    {
        KeyCode.Keypad1,
        KeyCode.Keypad2,
        KeyCode.Keypad3,
        KeyCode.Keypad4,
        KeyCode.Keypad5,
        KeyCode.Keypad6,
        KeyCode.Keypad7
    };

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        EnsureInitialized();
        if (cells != null && cells.Length > currentActive && cells[currentActive] != null && cells[currentActive].slot != null)
        {
            cells[currentActive].slot.color = cells[currentActive].hover;
        }
        UpdateHotbar();
        Invoke(nameof(UpdateHotbar), 1f);
    }

    private void EnsureInitialized()
    {
        if (Instance == null)
        {
            Instance = this;
        }

        if (inventory == null)
        {
            inventory = FindAnyObjectByType<InventoryUI>();
        }

        if ((inventoryCells == null || inventoryCells.Length == 0) && inventory != null && inventory.hotkeysTransform != null)
        {
            inventoryCells = inventory.hotkeysTransform.GetComponentsInChildren<InventoryCell>(true);
        }

        if (cells == null || cells.Length == 0)
        {
            cells = GetComponentsInChildren<InventoryCell>(true);
        }

        if (cells != null && cells.Length > 0)
        {
            max = cells.Length - 1;
        }
    }

    private void Update()
    {
        for (int i = 0; i < primaryHotbarKeys.Length; i++)
        {
            if (Input.GetKeyDown(primaryHotbarKeys[i]) || Input.GetKeyDown(numpadHotbarKeys[i]))
            {
                if (i <= max)
                {
                    currentActive = i;
                    UpdateHotbar();
                }
            }
        }

        float y = Input.mouseScrollDelta.y;
        if (y > 0.5f)
        {
            currentActive--;
            if (currentActive < 0)
            {
                currentActive = max;
            }
            UpdateHotbar();
        }
        else if (y < -0.5f)
        {
            currentActive++;
            if (currentActive > max)
            {
                currentActive = 0;
            }
            UpdateHotbar();
        }
    }

    public void UpdateHotbar()
    {
        EnsureInitialized();

        if (cells == null || inventoryCells == null || cells.Length == 0 || inventoryCells.Length == 0)
        {
            return;
        }

        currentActive = Mathf.Clamp(currentActive, 0, Mathf.Min(cells.Length, inventoryCells.Length) - 1);

        if (inventoryCells[currentActive] != null && inventoryCells[currentActive].currentItem != currentItem)
        {
            currentItem = inventoryCells[currentActive].currentItem;
            if ((bool)UseInventory.Instance)
            {
                UseInventory.Instance.SetWeapon(currentItem);
            }
            CancelInvoke(nameof(SendItemToServer));
            Invoke(nameof(SendItemToServer), sendDelay);
        }

        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i] == null || cells[i].slot == null)
            {
                continue;
            }

            cells[i].slot.color = (i == currentActive) ? cells[i].hover : cells[i].idle;
        }

        int count = Mathf.Min(cells.Length, inventoryCells.Length);
        for (int j = 0; j < count; j++)
        {
            if (cells[j] == null || inventoryCells[j] == null)
            {
                continue;
            }

            if (cells[j].itemImage != null && inventoryCells[j].itemImage != null)
            {
                cells[j].itemImage.sprite = inventoryCells[j].itemImage.sprite;
                cells[j].itemImage.color = inventoryCells[j].itemImage.color;
            }

            if (cells[j].amount != null && inventoryCells[j].amount != null)
            {
                cells[j].amount.text = inventoryCells[j].amount.text;
            }
        }
    }

    private void SendItemToServer()
    {
        if (currentItem == null)
        {
            ClientSend.WeaponInHand(-1);
            if ((bool)PreviewPlayer.Instance)
            {
                PreviewPlayer.Instance.WeaponInHand(-1);
            }
        }
        else
        {
            ClientSend.WeaponInHand(currentItem.id);
            if ((bool)PreviewPlayer.Instance)
            {
                PreviewPlayer.Instance.WeaponInHand(currentItem.id);
            }
        }
    }

    public void UseItem(int n)
    {
        if (currentItem == null)
        {
            return;
        }

        currentItem.amount -= n;
        if (currentItem.amount <= 0 && inventoryCells != null && currentActive < inventoryCells.Length && inventoryCells[currentActive] != null)
        {
            inventoryCells[currentActive].RemoveItem();
        }
        if (inventoryCells != null && currentActive < inventoryCells.Length && inventoryCells[currentActive] != null)
        {
            inventoryCells[currentActive].UpdateCell();
        }
        UpdateHotbar();
    }
}