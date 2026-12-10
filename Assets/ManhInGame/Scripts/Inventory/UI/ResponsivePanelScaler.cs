using UnityEngine;

// Uniformly scales a centered UI panel to fit comfortably inside its parent Canvas across any resolution
// (1920x1080, 1600x900, 1280x720, 16:10, 4:3) without clipping or distorting child slot layouts.
[DisallowMultipleComponent]
public sealed class ResponsivePanelScaler : MonoBehaviour
{
    [SerializeField, Min(0f)] private float horizontalPadding = 24f;
    [SerializeField, Min(0f)] private float verticalPadding = 20f;
    [SerializeField, Range(0.35f, 1f)] private float minScale = 0.45f;
    [SerializeField, Range(0.5f, 1.5f)] private float maxScale = 1f;

    private Vector2 lastParentSize;
    private Vector2 lastPanelSize;

    private void OnEnable()
    {
        ApplyScale(true);
    }

    private void LateUpdate()
    {
        ApplyScale(false);
    }

    public float ApplyScale(bool force)
    {
        var rt = transform as RectTransform;
        var rootCanvas = GetComponentInParent<Canvas>();
        var canvasRt = rootCanvas != null ? rootCanvas.rootCanvas.transform as RectTransform : transform.parent as RectTransform;
        if (rt == null || canvasRt == null) return 1f;

        Vector2 parentSize = canvasRt.rect.size;
        Vector2 panelSize = rt.rect.size;
        if (parentSize.x <= 1f || parentSize.y <= 1f || panelSize.x <= 1f || panelSize.y <= 1f)
            return rt.localScale.x;

        if (!force && (parentSize - lastParentSize).sqrMagnitude < 1f && (panelSize - lastPanelSize).sqrMagnitude < 1f)
            return rt.localScale.x;

        lastParentSize = parentSize;
        lastPanelSize = panelSize;

        float scaleX = (parentSize.x - horizontalPadding * 2f) / panelSize.x;
        float scaleY = (parentSize.y - verticalPadding * 2f) / panelSize.y;
        float scale = Mathf.Clamp(Mathf.Min(maxScale, scaleX, scaleY), minScale, maxScale);
        rt.localScale = new Vector3(scale, scale, 1f);
        return scale;
    }
}
