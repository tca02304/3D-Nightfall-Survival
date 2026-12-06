
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ItemUI : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private Image itemIcon;
    [SerializeField] private TMP_Text amountText;

    [Header("Durability Bar Styling (Inspector Configurable)")]
    [SerializeField] private Color durabilityHighColor = new Color(0.24f, 0.88f, 0.34f, 1f);
    [SerializeField] private Color durabilityMidColor = new Color(0.96f, 0.78f, 0.20f, 1f);
    [SerializeField] private Color durabilityLowColor = new Color(0.94f, 0.24f, 0.20f, 1f);
    [SerializeField] private Color durabilityBgColor = new Color(0.06f, 0.07f, 0.09f, 0.90f);
    [SerializeField, Min(3f)] private float durabilityBarHeight = 6f;

    private GameObject durabilityBarRoot;
    private RectTransform durabilityFillRect;
    private Image durabilityFillImage;

    private void Awake()
    {
        // [ADD] Recover references after prefab changes.
        if (itemIcon == null)
        {
            Transform iconTransform = transform.Find("ItemIcon");

            if (iconTransform != null)
                itemIcon = iconTransform.GetComponent<Image>();
        }

        if (amountText == null && itemIcon != null)
        {
            amountText =
                itemIcon.GetComponentInChildren<TMP_Text>(true);
        }

        if (itemIcon == null || amountText == null)
        {
            Debug.LogError(
                $"[ItemUI] Missing UI references on {gameObject.name}",
                this);
        }
    }

    public void SetItem(ItemData item, int amount)
    {
        SetItem(item, amount, 0, 0);
    }

    public void SetItem(ItemData item, int amount, int currentDurability, int maxDurability)
    {
        if (item == null || amount <= 0)
        {
            ClearItem();
            return;
        }

        if (itemIcon == null)
        {
            Debug.LogError("[ItemUI] ItemIcon not assigned.", this);
            return;
        }

        ItemDatabase database = ItemDatabase.Instance;

        if (database == null)
        {
            Debug.LogWarning("[ItemUI] ItemDatabase not ready.", this);
            return;
        }

        Sprite icon = database.GetIconByKey(item.iconKey);

        if (icon == null)
        {
            Debug.LogWarning(
                $"[ItemUI] Missing icon: " +
                $"Item={item.itemCode}, IconKey={item.iconKey}",
                this);
        }

        itemIcon.sprite = icon;
        itemIcon.color = Color.white;
        itemIcon.enabled = icon != null;

        SetAmount(amount);

        int resolvedMax = maxDurability > 0 ? maxDurability : ItemGameplayRules.GetMaxDurability(item);
        int resolvedCur = resolvedMax > 0
            ? (currentDurability > 0 ? Mathf.Clamp(currentDurability, 0, resolvedMax) : resolvedMax)
            : 0;
        SetDurability(resolvedCur, resolvedMax);
    }

    public void SetDurability(int current, int max)
    {
        if (max <= 0)
        {
            if (durabilityBarRoot != null && durabilityBarRoot.activeSelf)
                durabilityBarRoot.SetActive(false);
            return;
        }

        EnsureDurabilityBar();
        if (durabilityBarRoot == null) return;

        float ratio = Mathf.Clamp01((float)current / max);
        if (!durabilityBarRoot.activeSelf) durabilityBarRoot.SetActive(true);

        if (durabilityFillRect != null)
        {
            durabilityFillRect.anchorMin = Vector2.zero;
            durabilityFillRect.anchorMax = new Vector2(ratio, 1f);
            durabilityFillRect.offsetMin = Vector2.zero;
            durabilityFillRect.offsetMax = Vector2.zero;
        }

        if (durabilityFillImage != null)
        {
            durabilityFillImage.color = ratio > 0.55f
                ? durabilityHighColor
                : (ratio > 0.25f ? durabilityMidColor : durabilityLowColor);
        }
    }

    private void EnsureDurabilityBar()
    {
        if (durabilityBarRoot != null) return;

        Transform existing = transform.Find("DurabilityBar");
        if (existing != null)
        {
            durabilityBarRoot = existing.gameObject;
            Transform fill = existing.Find("Fill");
            if (fill != null)
            {
                durabilityFillRect = fill as RectTransform;
                durabilityFillImage = fill.GetComponent<Image>();
            }
            return;
        }

        var barGo = new GameObject("DurabilityBar", typeof(RectTransform), typeof(Image));
        barGo.layer = gameObject.layer;
        barGo.transform.SetParent(transform, false);
        var bgRt = (RectTransform)barGo.transform;
        bgRt.anchorMin = new Vector2(0.08f, 0.05f);
        bgRt.anchorMax = new Vector2(0.92f, 0.05f);
        bgRt.pivot = new Vector2(0.5f, 0f);
        bgRt.anchoredPosition = Vector2.zero;
        bgRt.sizeDelta = new Vector2(0f, durabilityBarHeight);
        var bgImg = barGo.GetComponent<Image>();
        bgImg.color = durabilityBgColor;
        bgImg.raycastTarget = false;

        var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillGo.layer = gameObject.layer;
        fillGo.transform.SetParent(barGo.transform, false);
        var fillRt = (RectTransform)fillGo.transform;
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = new Vector2(1f, 1f);
        fillRt.offsetMax = new Vector2(-1f, -1f);
        var fillImg = fillGo.GetComponent<Image>();
        fillImg.color = durabilityHighColor;
        fillImg.raycastTarget = false;

        durabilityBarRoot = barGo;
        durabilityFillRect = fillRt;
        durabilityFillImage = fillImg;
    }

    public void SetAmount(int amount)
    {
        if (amountText == null)
            return;

        // Show stack count only when greater than 1.
        amountText.text = amount > 1
            ? amount.ToString()
            : string.Empty;
    }

    public void ClearItem()
    {
        if (itemIcon != null)
        {
            itemIcon.sprite = null;
            itemIcon.enabled = false;
        }

        if (amountText != null)
            amountText.text = string.Empty;

        if (durabilityBarRoot != null && durabilityBarRoot.activeSelf)
            durabilityBarRoot.SetActive(false);
    }
}
