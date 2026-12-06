using Nightfall.Stats;
using UnityEngine;
using UnityEngine.UI;

// World Space Health Bar for harvestable Resources (Trees & Rocks/Ores).
// Positions trees at trunk height (never canopy) and rocks just above the rock bounds,
// compensates non-uniform parent scale, and faces the player camera via WorldSpaceBillboardManager.
public class TargetHPFollower : MonoBehaviour, IWorldSpaceBillboard
{
    public enum ResourceBarPlacement
    {
        Auto,
        TreeTrunk,
        AboveRock
    }

    [Header("UI Component")]
    public Slider hpSlider;
    [SerializeField] private Image fillImage;
    [SerializeField] private Canvas worldCanvas;

    [Header("World Space Positioning (Inspector Configurable)")]
    [SerializeField] private ResourceBarPlacement placementMode = ResourceBarPlacement.Auto;
    [Tooltip("Legacy offset kept for prefab compatibility; used if customOffsetOverride is enabled.")]
    public Vector3 worldOffset = new Vector3(0f, 2.0f, 0f);
    [SerializeField] private bool useCustomWorldOffset = false;
    [Tooltip("World-space height from tree base for Tree Trunk health bars (eye/chest level, not canopy).")]
    [SerializeField, Min(0.3f)] private float treeTrunkHeight = 2.1f;
    [Tooltip("World-space height above rock/ore collider top.")]
    [SerializeField, Min(0.05f)] private float rockTopOffset = 0.45f;
    [Tooltip("Pulls tree health bars slightly toward the player camera so they never clip inside a thick trunk.")]
    [SerializeField, Min(0f)] private float towardCameraOffset = 0.75f;
    [Tooltip("Pulls rock/ore health bars slightly toward the player camera so they stay readable above the rock.")]
    [SerializeField, Min(0f)] private float rockTowardCameraOffset = 0.35f;
    [Tooltip("Consistent physical width/height in meters, independent of parent Tree/Rock scale.")]
    [SerializeField] private Vector2 worldBarSizeMeters = new Vector2(1.45f, 0.22f);
    [SerializeField] private bool lockYRotationOnly = false;

    [Header("Auto-Hide")]
    public float hideDelay = 4f;
    [SerializeField] private Color highHealthColor = new Color(0.22f, 0.85f, 0.30f, 1f);
    [SerializeField] private Color lowHealthColor = new Color(0.92f, 0.24f, 0.18f, 1f);

    private const float NormalizedCanvasWidth = 160f;
    private const float NormalizedCanvasHeight = 22f;
    private const string NormalizedBarRootName = "NormalizedResourceBar";

    private Transform targetTransform;
    private Collider cachedTargetCollider;
    private Renderer cachedTargetRenderer;
    private bool resolvedIsTree;
    private float hideTimer;
    private bool isActive;
    private bool registered;
    private bool barNormalized;

    public Transform BillboardTransform => transform;
    public bool LockYRotationOnly => lockYRotationOnly;
    public bool IsBillboardActive => isActive && gameObject.activeInHierarchy;

    private void Awake()
    {
        EnsureComponents();
        isActive = false;
        gameObject.SetActive(false);
    }

    private void OnEnable()
    {
        if (isActive) RegisterBillboard();
    }

    private void OnDisable()
    {
        UnregisterBillboard();
    }

    private void OnDestroy()
    {
        UnregisterBillboard();
    }

    private void EnsureComponents()
    {
        // Keep World Space health bars on Layer 0 (Default) so MainCamera always renders them (fixes Iron hpRock Layer 5 inconsistency).
        if (gameObject.layer != 0)
            SetLayerRecursive(gameObject, 0);

        if (worldCanvas == null) worldCanvas = GetComponent<Canvas>();
        if (worldCanvas == null) worldCanvas = GetComponentInParent<Canvas>();
        if (worldCanvas == null) worldCanvas = gameObject.AddComponent<Canvas>();
        worldCanvas.renderMode = RenderMode.WorldSpace;
        worldCanvas.overrideSorting = false;
        worldCanvas.sortingOrder = 10;

        // Disable legacy prefab CanvasScaler which interferes with physical world-space sizing.
        var scaler = GetComponent<CanvasScaler>();
        if (scaler != null && scaler.enabled) scaler.enabled = false;

        if (!barNormalized)
        {
            NormalizeBarVisuals();
            barNormalized = true;
        }
    }

    private static void SetLayerRecursive(GameObject obj, int layer)
    {
        if (obj == null) return;
        obj.layer = layer;
        Transform t = obj.transform;
        for (int i = 0; i < t.childCount; i++)
            SetLayerRecursive(t.GetChild(i).gameObject, layer);
    }

    // Legacy rock/tree prefab canvases contain negative-width Fill Areas (-20 inside 1.5..3.29 width)
    // or 1920x1078 canvases with 0.05 slider scale. Rebuild a crisp 160x22 bar uniformly at runtime.
    private void NormalizeBarVisuals()
    {
        var rootRt = transform as RectTransform;
        if (rootRt != null)
        {
            rootRt.anchorMin = new Vector2(0.5f, 0.5f);
            rootRt.anchorMax = new Vector2(0.5f, 0.5f);
            rootRt.pivot = new Vector2(0.5f, 0.5f);
            rootRt.sizeDelta = new Vector2(NormalizedCanvasWidth, NormalizedCanvasHeight);
        }

        // Disable broken legacy child UI trees (keep our normalized bar if already built).
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child != null && child.name != NormalizedBarRootName)
                child.gameObject.SetActive(false);
        }

        Transform barRoot = transform.Find(NormalizedBarRootName);
        if (barRoot == null)
        {
            var barGo = new GameObject(NormalizedBarRootName, typeof(RectTransform));
            barGo.layer = gameObject.layer;
            barRoot = barGo.transform;
            barRoot.SetParent(transform, false);
            var barRt = (RectTransform)barRoot;
            barRt.anchorMin = Vector2.zero;
            barRt.anchorMax = Vector2.one;
            barRt.offsetMin = Vector2.zero;
            barRt.offsetMax = Vector2.zero;

            // Dark outer frame
            var borderGo = new GameObject("Border", typeof(RectTransform), typeof(Image));
            borderGo.layer = gameObject.layer;
            borderGo.transform.SetParent(barRoot, false);
            var borderRt = (RectTransform)borderGo.transform;
            borderRt.anchorMin = Vector2.zero;
            borderRt.anchorMax = Vector2.one;
            borderRt.offsetMin = Vector2.zero;
            borderRt.offsetMax = Vector2.zero;
            var borderImg = borderGo.GetComponent<Image>();
            borderImg.color = new Color(0.05f, 0.06f, 0.08f, 0.92f);
            borderImg.raycastTarget = false;

            // Inner track
            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            trackGo.layer = gameObject.layer;
            trackGo.transform.SetParent(barRoot, false);
            var trackRt = (RectTransform)trackGo.transform;
            trackRt.anchorMin = Vector2.zero;
            trackRt.anchorMax = Vector2.one;
            trackRt.offsetMin = new Vector2(2f, 2f);
            trackRt.offsetMax = new Vector2(-2f, -2f);
            var trackImg = trackGo.GetComponent<Image>();
            trackImg.color = new Color(0.18f, 0.19f, 0.22f, 0.92f);
            trackImg.raycastTarget = false;

            // Fill area + Fill image
            var fillAreaGo = new GameObject("FillArea", typeof(RectTransform));
            fillAreaGo.layer = gameObject.layer;
            fillAreaGo.transform.SetParent(barRoot, false);
            var fillAreaRt = (RectTransform)fillAreaGo.transform;
            fillAreaRt.anchorMin = Vector2.zero;
            fillAreaRt.anchorMax = Vector2.one;
            fillAreaRt.offsetMin = new Vector2(2f, 2f);
            fillAreaRt.offsetMax = new Vector2(-2f, -2f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.layer = gameObject.layer;
            fillGo.transform.SetParent(fillAreaRt, false);
            var fillRt = (RectTransform)fillGo.transform;
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.color = highHealthColor;
            fillImg.raycastTarget = false;

            var slider = barGo.AddComponent<Slider>();
            slider.interactable = false;
            slider.transition = Selectable.Transition.None;
            slider.direction = Slider.Direction.LeftToRight;
            slider.fillRect = fillRt;
            slider.targetGraphic = fillImg;
            slider.minValue = 0f;
            slider.maxValue = 100f;
            slider.value = 100f;

            hpSlider = slider;
            fillImage = fillImg;
        }
        else
        {
            barRoot.gameObject.SetActive(true);
            hpSlider = barRoot.GetComponent<Slider>();
            fillImage = hpSlider != null && hpSlider.fillRect != null
                ? hpSlider.fillRect.GetComponent<Image>()
                : barRoot.GetComponentInChildren<Image>(true);
        }
    }

    public void ConfigureForResource(TreeHealths resource)
    {
        if (resource == null) return;
        targetTransform = resource.transform;
        CacheTargetBoundsSources(targetTransform);
        resolvedIsTree = DetectIsTree(resource);
        ApplyConsistentWorldScale();
    }

    private void CacheTargetBoundsSources(Transform target)
    {
        if (target == null) return;
        cachedTargetCollider = target.GetComponent<Collider>();
        if (cachedTargetCollider == null)
        {
            var cols = target.GetComponentsInChildren<Collider>(false);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null && !cols[i].isTrigger) { cachedTargetCollider = cols[i]; break; }
            }
        }
        cachedTargetRenderer = target.GetComponent<Renderer>();
        if (cachedTargetRenderer == null)
            cachedTargetRenderer = target.GetComponentInChildren<Renderer>(false);
    }

    private bool DetectIsTree(TreeHealths resource)
    {
        if (placementMode == ResourceBarPlacement.TreeTrunk) return true;
        if (placementMode == ResourceBarPlacement.AboveRock) return false;

        // Strictly check Ore/Rock first so large 4.5m-5.6m boulders (Obamium, Mithr, Adamatite)
        // are NEVER misclassified as trees and buried inside the rock mesh.
        if (resource != null && resource.IsOreOrRockResource()) return false;
        if (resource != null && resource.IsTreeResource()) return true;
        if (cachedTargetCollider != null && cachedTargetCollider.bounds.size.y >= 8.0f) return true;
        if (cachedTargetRenderer != null && cachedTargetRenderer.bounds.size.y >= 8.0f) return true;
        return false;
    }

    private void ApplyConsistentWorldScale()
    {
        var rect = transform as RectTransform;
        if (rect == null) return;

        // Always use the normalized pixel dimensions (160x22) instead of stale rect.rect.width on inactive canvases.
        rect.sizeDelta = new Vector2(NormalizedCanvasWidth, NormalizedCanvasHeight);

        // Normalize parent scale so huge non-uniform tree/ore scales like (3.5, 2.5, 3) never distort the bar.
        Vector3 parentLossy = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        float px = Mathf.Abs(parentLossy.x) > 0.0001f ? Mathf.Abs(parentLossy.x) : 1f;
        float py = Mathf.Abs(parentLossy.y) > 0.0001f ? Mathf.Abs(parentLossy.y) : 1f;
        float pz = Mathf.Abs(parentLossy.z) > 0.0001f ? Mathf.Abs(parentLossy.z) : 1f;

        float targetScaleX = worldBarSizeMeters.x / NormalizedCanvasWidth;
        float targetScaleY = worldBarSizeMeters.y / NormalizedCanvasHeight;
        float uniform = Mathf.Min(targetScaleX, targetScaleY);

        transform.localScale = new Vector3(
            targetScaleX / px,
            targetScaleY / py,
            uniform / pz
        );
    }

    private Vector3 ComputeWorldAnchor(Camera cam)
    {
        if (targetTransform == null) return transform.position;

        if (useCustomWorldOffset)
            return targetTransform.position + worldOffset;

        Vector3 basePos = targetTransform.position;
        Bounds bounds = default;
        bool hasBounds = false;

        if (cachedTargetCollider != null && cachedTargetCollider.enabled)
        {
            bounds = cachedTargetCollider.bounds;
            hasBounds = true;
        }
        else if (cachedTargetRenderer != null && cachedTargetRenderer.enabled)
        {
            bounds = cachedTargetRenderer.bounds;
            hasBounds = true;
        }

        Vector3 anchor;
        if (resolvedIsTree)
        {
            // Place at trunk level (not canopy/treetop!).
            float groundY = hasBounds ? bounds.min.y : basePos.y;
            float trunkY = groundY + treeTrunkHeight;
            if (hasBounds) trunkY = Mathf.Min(trunkY, bounds.max.y - 0.5f);
            anchor = new Vector3(hasBounds ? bounds.center.x : basePos.x, trunkY, hasBounds ? bounds.center.z : basePos.z);
        }
        else
        {
            // For normal rocks/ores, place cleanly above the rock; for giant tall boulders (Mithr/Adamatite/Obamium > 2.4m),
            // clamp Y to eye-to-upper-face height so it stays inside the player's camera view while mining up close.
            if (hasBounds)
            {
                float topY = bounds.max.y + rockTopOffset;
                float clampedY = bounds.size.y > 2.4f ? Mathf.Min(topY, bounds.min.y + 2.35f) : topY;
                anchor = new Vector3(bounds.center.x, clampedY, bounds.center.z);
            }
            else
            {
                anchor = basePos + Vector3.up * (1.25f + rockTopOffset);
            }
        }

        // Offset toward the camera horizontally past the mesh radius so the bar NEVER clips inside thick trunks or giant ore boulders.
        float camPull = resolvedIsTree ? towardCameraOffset : rockTowardCameraOffset;
        if (cam != null && camPull > 0f)
        {
            Vector3 toCam = cam.transform.position - anchor;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 0.001f)
            {
                float radiusBias = 0f;
                if (hasBounds)
                {
                    if (resolvedIsTree)
                        radiusBias = Mathf.Clamp(Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.25f, 0.30f, 1.15f);
                    else if (bounds.size.y > 2.4f)
                        radiusBias = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z) + 0.15f, 0.45f, 3.25f);
                }
                anchor += toCam.normalized * (camPull + radiusBias);
            }
        }

        return anchor;
    }

    public void OnBillboardUpdated(Camera cam)
    {
        if (!isActive || targetTransform == null)
        {
            Hide();
            return;
        }

        if (worldCanvas != null && worldCanvas.worldCamera != cam)
            worldCanvas.worldCamera = cam;

        transform.position = ComputeWorldAnchor(cam);

        hideTimer -= Time.deltaTime;
        if (hideTimer <= 0f)
            Hide();
    }

    // Called whenever a tree, rock, or ore receives gather damage.
    public void ShowHP(Transform treeTransform, float currentHP, float maxHP)
    {
        if (treeTransform == null) return;
        EnsureComponents();

        if (targetTransform != treeTransform)
        {
            targetTransform = treeTransform;
            CacheTargetBoundsSources(targetTransform);
            var res = treeTransform.GetComponent<TreeHealths>();
            resolvedIsTree = DetectIsTree(res);
        }

        float safeMax = Mathf.Max(1f, maxHP);
        float clamped = Mathf.Clamp(currentHP, 0f, safeMax);
        float ratio = clamped / safeMax;

        // Activate BEFORE updating Slider/Fill/Scale so UI RectTransforms are live immediately.
        hideTimer = hideDelay;
        isActive = true;
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        RegisterBillboard();

        if (hpSlider != null)
        {
            hpSlider.minValue = 0f;
            hpSlider.maxValue = safeMax;
            hpSlider.value = clamped;
            if (hpSlider.fillRect != null)
            {
                hpSlider.fillRect.anchorMin = Vector2.zero;
                hpSlider.fillRect.anchorMax = new Vector2(ratio, 1f);
                hpSlider.fillRect.offsetMin = Vector2.zero;
                hpSlider.fillRect.offsetMax = Vector2.zero;
            }
        }
        if (fillImage != null)
        {
            fillImage.color = Color.Lerp(lowHealthColor, highHealthColor, ratio);
            if (fillImage.type == Image.Type.Filled)
                fillImage.fillAmount = ratio;
        }

        ApplyConsistentWorldScale();

        Camera cam = WorldSpaceBillboardManager.GetActiveCamera();
        if (cam != null)
        {
            if (worldCanvas != null && worldCanvas.worldCamera != cam)
                worldCanvas.worldCamera = cam;
            transform.position = ComputeWorldAnchor(cam);
            transform.rotation = lockYRotationOnly
                ? Quaternion.LookRotation(new Vector3(cam.transform.forward.x, 0f, cam.transform.forward.z).normalized, Vector3.up)
                : cam.transform.rotation;
        }
    }

    public void Hide()
    {
        isActive = false;
        UnregisterBillboard();
        if (gameObject != null && gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    private void RegisterBillboard()
    {
        if (registered) return;
        WorldSpaceBillboardManager.Register(this);
        registered = true;
    }

    private void UnregisterBillboard()
    {
        if (!registered) return;
        WorldSpaceBillboardManager.Unregister(this);
        registered = false;
    }

    // Helper for resources whose prefab lacked a child world-space HP bar (e.g. Spruce_008).
    // Relies on Awake -> EnsureComponents -> NormalizeBarVisuals so hpSlider/fillImage always point to the active normalized widgets.
    public static TargetHPFollower CreateRuntimeBar(TreeHealths owner)
    {
        var root = new GameObject("ResourceHealthBar", typeof(RectTransform), typeof(Canvas));
        root.layer = 0;
        root.transform.SetParent(owner.transform, false);

        var follower = root.AddComponent<TargetHPFollower>();
        follower.ConfigureForResource(owner);
        return follower;
    }
}
