using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Single shared DragGhost overlay used by Inventory, Hotbar, Furnace, Equipment, and Crafting UIs.
/// Guarantees only one ghost exists at any time, renders above all panels (ScreenSpaceOverlay, sortingOrder 32767),
/// never blocks raycasts, and tracks the pointer 1:1 in screen space.
/// </summary>
public static class UIDragGhost
{
    private static GameObject overlayRoot;
    private static RectTransform overlayRect;
    private static GameObject ghostObject;
    private static RectTransform ghostRect;
    private static TMP_Text amountLabel;

    public static bool IsActive => ghostObject != null && ghostObject.activeSelf;
    public static GameObject GhostObject => ghostObject;
    public static GameObject OverlayRoot => overlayRoot;

    private static void EnsureOverlay()
    {
        if (overlayRoot != null && overlayRect != null) return;

        overlayRoot = new GameObject("SharedDragGhostOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        var canvas = overlayRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32767;

        var group = overlayRoot.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        overlayRect = overlayRoot.transform as RectTransform;
        if (Application.isPlaying)
            Object.DontDestroyOnLoad(overlayRoot);
    }

    public static GameObject Show(
        Sprite sprite,
        int amount,
        Vector2 screenPosition,
        Vector2 size,
        int currentDurability = 0,
        int maxDurability = 0,
        string fallbackLabel = null)
    {
        Hide();
        EnsureOverlay();

        ghostObject = new GameObject("DragGhost", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        ghostObject.transform.SetParent(overlayRoot.transform, false);
        ghostObject.transform.SetAsLastSibling();

        ghostRect = ghostObject.GetComponent<RectTransform>();
        ghostRect.anchorMin = ghostRect.anchorMax = new Vector2(0.5f, 0.5f);
        ghostRect.pivot = new Vector2(0.5f, 0.5f);
        ghostRect.sizeDelta = new Vector2(Mathf.Clamp(size.x, 48f, 128f), Mathf.Clamp(size.y, 48f, 128f));
        ghostRect.localScale = Vector3.one;

        var cg = ghostObject.GetComponent<CanvasGroup>();
        cg.alpha = 1f;
        cg.blocksRaycasts = false;
        cg.interactable = false;

        var img = ghostObject.GetComponent<Image>();
        img.sprite = sprite;
        img.color = sprite != null ? Color.white : Color.clear;
        img.preserveAspect = true;
        img.raycastTarget = false;

        if (sprite == null && !string.IsNullOrEmpty(fallbackLabel))
        {
            var labelGo = new GameObject("FallbackLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(ghostObject.transform, false);
            var lrt = (RectTransform)labelGo.transform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            var lbl = labelGo.GetComponent<TextMeshProUGUI>();
            lbl.text = fallbackLabel;
            lbl.fontSize = 14f;
            lbl.alignment = TextAlignmentOptions.Center;
            lbl.color = Color.white;
            lbl.raycastTarget = false;
        }

        // Amount text in bottom-right corner
        var amountGo = new GameObject("AmountText", typeof(RectTransform), typeof(TextMeshProUGUI));
        amountGo.transform.SetParent(ghostObject.transform, false);
        var art = (RectTransform)amountGo.transform;
        art.anchorMin = new Vector2(0f, 0f);
        art.anchorMax = new Vector2(1f, 0f);
        art.pivot = new Vector2(1f, 0f);
        art.offsetMin = new Vector2(2f, 2f);
        art.offsetMax = new Vector2(-4f, 26f);
        amountLabel = amountGo.GetComponent<TextMeshProUGUI>();
        amountLabel.fontSize = 18f;
        amountLabel.fontStyle = FontStyles.Bold;
        amountLabel.alignment = TextAlignmentOptions.BottomRight;
        amountLabel.color = new Color(1f, 0.96f, 0.82f, 1f);
        amountLabel.raycastTarget = false;
        amountLabel.textWrappingMode = TextWrappingModes.NoWrap;
        amountLabel.text = amount > 1 ? amount.ToString() : string.Empty;

        if (maxDurability > 0)
            ItemUI.CreateOrUpdateDurabilityBar(ghostRect, currentDurability, maxDurability, 6f);

        DisableRaycastsRecursive(ghostObject);
        Canvas.ForceUpdateCanvases();
        UpdatePosition(screenPosition);
        return ghostObject;
    }

    public static GameObject ShowFromIconObject(
        GameObject sourceIconGo,
        int amount,
        Vector2 screenPosition,
        Vector2 size,
        int currentDurability = 0,
        int maxDurability = 0)
    {
        if (sourceIconGo == null) return null;

        Hide();
        EnsureOverlay();

        ghostObject = Object.Instantiate(sourceIconGo, overlayRoot.transform);
        ghostObject.name = "DragGhost";
        ghostObject.transform.SetAsLastSibling();

        ghostRect = ghostObject.GetComponent<RectTransform>();
        ghostRect.anchorMin = ghostRect.anchorMax = new Vector2(0.5f, 0.5f);
        ghostRect.pivot = new Vector2(0.5f, 0.5f);
        ghostRect.sizeDelta = new Vector2(Mathf.Clamp(size.x, 48f, 128f), Mathf.Clamp(size.y, 48f, 128f));
        ghostRect.localScale = Vector3.one;

        var ghostDraggable = ghostObject.GetComponent<DraggableItem>();
        if (ghostDraggable != null)
        {
            ghostDraggable.enabled = false;
            if (Application.isPlaying) Object.Destroy(ghostDraggable);
            else Object.DestroyImmediate(ghostDraggable);
        }

        var ghostGroup = ghostObject.GetComponent<CanvasGroup>();
        if (ghostGroup == null) ghostGroup = ghostObject.AddComponent<CanvasGroup>();
        ghostGroup.alpha = 1f;
        ghostGroup.interactable = false;
        ghostGroup.blocksRaycasts = false;

        amountLabel = ghostObject.GetComponentInChildren<TMP_Text>(true);
        if (amountLabel != null)
            amountLabel.text = amount > 1 ? amount.ToString() : string.Empty;

        if (maxDurability > 0)
            ItemUI.CreateOrUpdateDurabilityBar(ghostRect, currentDurability, maxDurability, 6f);

        DisableRaycastsRecursive(ghostObject);
        Canvas.ForceUpdateCanvases();
        UpdatePosition(screenPosition);
        return ghostObject;
    }

    public static void UpdatePosition(Vector2 screenPosition)
    {
        if (ghostRect == null || overlayRect == null) return;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRect, screenPosition, null, out Vector2 localPoint))
            ghostRect.anchoredPosition = localPoint;
    }

    public static void UpdateAmount(int amount)
    {
        if (ghostObject == null) return;
        if (amountLabel == null) amountLabel = ghostObject.GetComponentInChildren<TMP_Text>(true);
        if (amountLabel != null)
            amountLabel.text = amount > 1 ? amount.ToString() : string.Empty;
        if (amount <= 0)
            ghostObject.SetActive(false);
    }

    public static void Hide()
    {
        if (ghostObject != null)
        {
            ghostObject.SetActive(false);
            if (Application.isPlaying) Object.Destroy(ghostObject);
            else Object.DestroyImmediate(ghostObject);
        }
        ghostObject = null;
        ghostRect = null;
        amountLabel = null;
    }

    public static void DestroyOverlay()
    {
        Hide();
        if (overlayRoot != null)
        {
            if (Application.isPlaying) Object.Destroy(overlayRoot);
            else Object.DestroyImmediate(overlayRoot);
        }
        overlayRoot = null;
        overlayRect = null;
    }

    private static void DisableRaycastsRecursive(GameObject root)
    {
        foreach (Graphic g in root.GetComponentsInChildren<Graphic>(true))
            g.raycastTarget = false;
    }
}
