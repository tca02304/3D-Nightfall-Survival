using System;
using System.Collections.Generic;
using Nightfall.Crafting;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Responsive, high-readability slide-out Crafting & Survival Help panel attached to CraftingPanel.
// Reads live 3x3 recipes from GridCraftingController.Recipes and Furnace recipes from SmeltingRecipes.csv (zero hardcoding),
// plus includes a concise Gameplay Guide tab (Controls, Resource Tiers, Durability, Furnace, Powerups).
[DisallowMultipleComponent]
public sealed class CraftingHelpPanelUI : MonoBehaviour
{
    private enum HelpCategory
    {
        All,
        Weapons,
        Tools,
        Armor,
        Consumables,
        Materials,
        Furnace,
        Guide
    }

    [Header("References")]
    [SerializeField] private GridCraftingController controller;
    [SerializeField] private TextAsset smeltingRecipesCsv;
    [SerializeField] private Button helpButton;
    [SerializeField] private TMP_Text helpButtonLabel;

    [Header("Responsive Slide-Out Drawer Layout (Inspector Configurable)")]
    [SerializeField, Min(420f)] private float preferredPanelWidth = 560f;
    [SerializeField, Min(500f)] private float preferredPanelHeight = 940f;
    [SerializeField] private float gapFromCraftingPanel = 12f;
    [SerializeField, Min(12f)] private float screenEdgePadding = 16f;
    [SerializeField, Min(0.05f)] private float slideDuration = 0.22f;
    [SerializeField, Min(1f)] private float scrollSensitivity = 44f;
    [SerializeField] private int drawerSortingOrder = 220;

    [Header("Theme")]
    [SerializeField] private Color panelBackgroundColor = new Color(0.09f, 0.09f, 0.12f, 0.97f);
    [SerializeField] private Color headerColor = new Color(0.16f, 0.13f, 0.11f, 0.99f);
    [SerializeField] private Color cardBackgroundColor = new Color(0.15f, 0.15f, 0.19f, 0.98f);
    [SerializeField] private Color miniCellEmptyColor = new Color(0.08f, 0.08f, 0.11f, 0.95f);
    [SerializeField] private Color miniCellFilledColor = new Color(0.24f, 0.23f, 0.28f, 0.98f);
    [SerializeField] private Color accentColor = new Color(0.96f, 0.68f, 0.26f, 1f);
    [SerializeField] private Color tabNormalColor = new Color(0.19f, 0.19f, 0.24f, 0.96f);
    [SerializeField] private Color tabSelectedColor = new Color(0.86f, 0.52f, 0.18f, 1f);

    private RectTransform drawerRect;
    private Canvas drawerCanvas;
    private CanvasGroup drawerCanvasGroup;
    private RectTransform tabBarContainer;
    private RectTransform contentContainer;
    private ScrollRect scrollRect;
    private TMP_FontAsset sharedFont;

    private bool isOpen;
    private float slideProgress;
    private bool uiBuilt;
    private bool buttonHooked;
    private int lastRecipeCount = -1;
    private Vector2 lastCanvasSize;
    private float resolvedOpenX;
    private float resolvedClosedX;
    private HelpCategory activeCategory = HelpCategory.All;
    private readonly Dictionary<HelpCategory, Image> tabBackgrounds = new Dictionary<HelpCategory, Image>();

    public bool IsOpen => isOpen;
    public int DrawerSortingOrder => drawerSortingOrder;
    public Canvas DrawerCanvas => drawerCanvas;

    public void Bind(GridCraftingController craftingController, Button triggerButton = null)
    {
        if (craftingController != null) controller = craftingController;
        if (triggerButton != null) helpButton = triggerButton;
        ResolveReferences();
        HookHelpButton();
        EnsureBuilt();
        UpdateResponsiveLayout(true);
        RebuildRecipeList();
    }

    private void Awake()
    {
        ResolveReferences();
        HookHelpButton();
    }

    private void Start()
    {
        ResolveReferences();
        HookHelpButton();
        EnsureBuilt();
        UpdateResponsiveLayout(true);
        RebuildRecipeList();
        ApplySlideImmediate(false);
    }

    private void OnEnable()
    {
        ResolveReferences();
        HookHelpButton();
        if (uiBuilt)
        {
            UpdateResponsiveLayout(true);
            if (isOpen) RebuildRecipeListIfNeeded();
        }
    }

    private void OnDisable()
    {
        ApplySlideImmediate(false);
    }

    private void OnDestroy()
    {
        if (helpButton != null)
            helpButton.onClick.RemoveListener(Toggle);
    }

    private void Update()
    {
        if (!uiBuilt || drawerRect == null) return;

        UpdateResponsiveLayout(false);

        float target = isOpen ? 1f : 0f;
        if (!Mathf.Approximately(slideProgress, target))
        {
            float step = slideDuration > 0.001f ? Time.unscaledDeltaTime / slideDuration : 1f;
            slideProgress = Mathf.MoveTowards(slideProgress, target, step);
            ApplySlideVisual(slideProgress);
        }

        if (isOpen)
            RebuildRecipeListIfNeeded();
    }

    public void Toggle()
    {
        if (isOpen) Close();
        else Open();
    }

    public void Open()
    {
        ResolveReferences();
        EnsureBuilt();
        UpdateResponsiveLayout(true);
        RebuildRecipeList();
        isOpen = true;
        if (drawerRect != null && !drawerRect.gameObject.activeSelf)
            drawerRect.gameObject.SetActive(true);
        EnsureDrawerSorting();
    }

    private void EnsureDrawerSorting()
    {
        if (drawerRect == null) return;
        if (drawerCanvas == null)
        {
            drawerCanvas = drawerRect.GetComponent<Canvas>();
            if (drawerCanvas == null) drawerCanvas = drawerRect.gameObject.AddComponent<Canvas>();
        }
        if (drawerRect.GetComponent<GraphicRaycaster>() == null)
            drawerRect.gameObject.AddComponent<GraphicRaycaster>();
        drawerCanvas.overrideSorting = true;
        drawerCanvas.sortingOrder = drawerSortingOrder;
    }

    public void Close()
    {
        isOpen = false;
    }

    // Adapts panel width/height and slide position to ANY aspect ratio (4:3, 16:10, 16:9, ultrawide)
    // so content is never clipped off-screen.
    private void UpdateResponsiveLayout(bool force)
    {
        if (drawerRect == null) return;
        var rootCanvas = GetComponentInParent<Canvas>();
        var canvasRt = rootCanvas != null ? rootCanvas.rootCanvas.transform as RectTransform : null;
        var selfRt = transform as RectTransform;
        if (canvasRt == null || selfRt == null) return;

        Vector2 canvasSize = canvasRt.rect.size;
        if (!force && (canvasSize - lastCanvasSize).sqrMagnitude < 1f) return;
        lastCanvasSize = canvasSize;

        float maxHeight = Mathf.Max(520f, canvasSize.y - screenEdgePadding * 2f);
        float height = Mathf.Min(preferredPanelHeight, maxHeight);

        // Compute available space to the right of CraftingPanel in canvas space.
        float halfCanvasW = canvasSize.x * 0.5f;
        float panelRightEdgeFromCenter = selfRt.anchoredPosition.x + selfRt.rect.width * (1f - selfRt.pivot.x);
        float spaceRight = halfCanvasW - panelRightEdgeFromCenter - screenEdgePadding;

        float width;
        if (spaceRight >= 440f)
        {
            width = Mathf.Min(preferredPanelWidth, spaceRight - gapFromCraftingPanel);
            resolvedOpenX = gapFromCraftingPanel;
        }
        else
        {
            // Narrow / 4:3 aspect ratio fallback: keep comfortable readable width and pull inward so right edge stays inside viewport.
            width = Mathf.Clamp(preferredPanelWidth, 440f, canvasSize.x - screenEdgePadding * 2f);
            float overflow = (panelRightEdgeFromCenter + gapFromCraftingPanel + width) - (halfCanvasW - screenEdgePadding);
            resolvedOpenX = gapFromCraftingPanel - Mathf.Max(0f, overflow);
        }

        resolvedClosedX = resolvedOpenX - width * 0.22f;
        drawerRect.sizeDelta = new Vector2(width, height);
        ApplySlideVisual(slideProgress);
    }

    private void ApplySlideImmediate(bool open)
    {
        isOpen = open;
        slideProgress = open ? 1f : 0f;
        if (drawerRect != null)
            ApplySlideVisual(slideProgress);
    }

    private void ApplySlideVisual(float t)
    {
        if (drawerRect == null) return;
        float smooth = t * t * (3f - 2f * t);
        drawerRect.anchoredPosition = new Vector2(Mathf.Lerp(resolvedClosedX, resolvedOpenX, smooth), 0f);
        if (drawerCanvasGroup != null)
        {
            drawerCanvasGroup.alpha = smooth;
            drawerCanvasGroup.interactable = t > 0.15f;
            drawerCanvasGroup.blocksRaycasts = t > 0.15f;
        }
        if (t <= 0.001f && !isOpen && drawerRect.gameObject.activeSelf)
            drawerRect.gameObject.SetActive(false);
    }

    private void ResolveReferences()
    {
        if (controller == null)
            controller = FindFirstObjectByType<GridCraftingController>(FindObjectsInactive.Include);

        if (smeltingRecipesCsv == null)
        {
            var furnace = FindFirstObjectByType<FurnaceController>(FindObjectsInactive.Include);
            if (furnace != null && furnace.SmeltingRecipesCsv != null)
                smeltingRecipesCsv = furnace.SmeltingRecipesCsv;
        }

        if (helpButton == null)
        {
            Transform btnTf = FindChildRecursive(transform, "Button_Recipe") ??
                              FindChildRecursive(transform, "Button_Help");
            if (btnTf != null) helpButton = btnTf.GetComponent<Button>();
        }

        if (helpButton != null && helpButtonLabel == null)
            helpButtonLabel = helpButton.GetComponentInChildren<TMP_Text>(true);

        if (helpButtonLabel != null)
        {
            helpButtonLabel.text = "Help";
            if (sharedFont == null) sharedFont = helpButtonLabel.font;
        }

        if (sharedFont == null)
        {
            var anyTmp = GetComponentInChildren<TMP_Text>(true);
            if (anyTmp != null) sharedFont = anyTmp.font;
        }
    }

    private void HookHelpButton()
    {
        if (helpButton == null || buttonHooked) return;
        helpButton.onClick.RemoveListener(Toggle);
        helpButton.onClick.AddListener(Toggle);
        buttonHooked = true;
    }

    private void EnsureBuilt()
    {
        if (uiBuilt && drawerRect != null) return;

        Transform existing = transform.Find("CraftingHelpDrawer");
        if (existing != null)
            Destroy(existing.gameObject);

        var drawerGo = new GameObject("CraftingHelpDrawer", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(CanvasGroup), typeof(Image));
        drawerGo.layer = gameObject.layer;
        drawerGo.transform.SetParent(transform, false);
        drawerGo.transform.SetAsLastSibling();

        drawerCanvas = drawerGo.GetComponent<Canvas>();
        drawerCanvas.overrideSorting = true;
        drawerCanvas.sortingOrder = drawerSortingOrder;

        drawerRect = (RectTransform)drawerGo.transform;
        drawerRect.anchorMin = new Vector2(1f, 0.5f);
        drawerRect.anchorMax = new Vector2(1f, 0.5f);
        drawerRect.pivot = new Vector2(0f, 0.5f);
        drawerRect.sizeDelta = new Vector2(preferredPanelWidth, preferredPanelHeight);
        resolvedOpenX = gapFromCraftingPanel;
        resolvedClosedX = -preferredPanelWidth * 0.22f;
        drawerRect.anchoredPosition = new Vector2(resolvedOpenX, 0f);

        drawerCanvasGroup = drawerGo.GetComponent<CanvasGroup>();
        drawerGo.GetComponent<Image>().color = panelBackgroundColor;

        var outline = drawerGo.AddComponent<Outline>();
        outline.effectColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.72f);
        outline.effectDistance = new Vector2(2f, -2f);

        // Header bar
        var headerGo = new GameObject("Header", typeof(RectTransform), typeof(Image));
        headerGo.layer = gameObject.layer;
        headerGo.transform.SetParent(drawerRect, false);
        var headerRt = (RectTransform)headerGo.transform;
        headerRt.anchorMin = new Vector2(0f, 1f);
        headerRt.anchorMax = new Vector2(1f, 1f);
        headerRt.pivot = new Vector2(0.5f, 1f);
        headerRt.sizeDelta = new Vector2(0f, 64f);
        headerRt.anchoredPosition = Vector2.zero;
        headerGo.GetComponent<Image>().color = headerColor;

        TMP_Text titleText = CreateLabel(headerRt, "Title", "CRAFTING & SURVIVAL HELP", 26, FontStyles.Bold, accentColor, TextAlignmentOptions.MidlineLeft);
        var titleRt = titleText.rectTransform;
        titleRt.anchorMin = Vector2.zero;
        titleRt.anchorMax = Vector2.one;
        titleRt.offsetMin = new Vector2(20f, 0f);
        titleRt.offsetMax = new Vector2(-72f, 0f);

        // Explicit Close (X) Button
        var closeGo = new GameObject("Button_CloseHelp", typeof(RectTransform), typeof(Image), typeof(Button));
        closeGo.layer = gameObject.layer;
        closeGo.transform.SetParent(headerRt, false);
        var closeRt = (RectTransform)closeGo.transform;
        closeRt.anchorMin = new Vector2(1f, 0.5f);
        closeRt.anchorMax = new Vector2(1f, 0.5f);
        closeRt.pivot = new Vector2(1f, 0.5f);
        closeRt.sizeDelta = new Vector2(46f, 42f);
        closeRt.anchoredPosition = new Vector2(-12f, 0f);
        var closeImg = closeGo.GetComponent<Image>();
        closeImg.color = new Color(0.74f, 0.22f, 0.20f, 0.98f);
        var closeBtn = closeGo.GetComponent<Button>();
        closeBtn.targetGraphic = closeImg;
        closeBtn.onClick.AddListener(Close);

        TMP_Text closeLabel = CreateLabel(closeRt, "X", "X", 22, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
        StretchFull(closeLabel.rectTransform);

        // Two-row-capable Grid tab bar so tabs NEVER squish or truncate with ellipsis
        var tabsGo = new GameObject("CategoryTabs", typeof(RectTransform), typeof(GridLayoutGroup));
        tabsGo.layer = gameObject.layer;
        tabsGo.transform.SetParent(drawerRect, false);
        tabBarContainer = (RectTransform)tabsGo.transform;
        tabBarContainer.anchorMin = new Vector2(0f, 1f);
        tabBarContainer.anchorMax = new Vector2(1f, 1f);
        tabBarContainer.pivot = new Vector2(0.5f, 1f);
        tabBarContainer.sizeDelta = new Vector2(-24f, 88f);
        tabBarContainer.anchoredPosition = new Vector2(0f, -72f);
        var tabGrid = tabsGo.GetComponent<GridLayoutGroup>();
        tabGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        tabGrid.constraintCount = 4;
        tabGrid.cellSize = new Vector2(126f, 40f);
        tabGrid.spacing = new Vector2(6f, 6f);
        tabGrid.childAlignment = TextAnchor.MiddleCenter;

        // ScrollView
        var scrollGo = new GameObject("RecipeScrollView", typeof(RectTransform), typeof(ScrollRect), typeof(Image));
        scrollGo.layer = gameObject.layer;
        scrollGo.transform.SetParent(drawerRect, false);
        var scrollRt = (RectTransform)scrollGo.transform;
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = new Vector2(12f, 14f);
        scrollRt.offsetMax = new Vector2(-12f, -168f);
        scrollGo.GetComponent<Image>().color = new Color(0.06f, 0.06f, 0.09f, 0.78f);

        scrollRect = scrollGo.GetComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = scrollSensitivity;

        var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        viewportGo.layer = gameObject.layer;
        viewportGo.transform.SetParent(scrollRt, false);
        var viewportRt = (RectTransform)viewportGo.transform;
        viewportRt.anchorMin = Vector2.zero;
        viewportRt.anchorMax = Vector2.one;
        viewportRt.offsetMin = new Vector2(6f, 6f);
        viewportRt.offsetMax = new Vector2(-20f, -6f);

        var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGo.layer = gameObject.layer;
        contentGo.transform.SetParent(viewportRt, false);
        contentContainer = (RectTransform)contentGo.transform;
        contentContainer.anchorMin = new Vector2(0f, 1f);
        contentContainer.anchorMax = new Vector2(1f, 1f);
        contentContainer.pivot = new Vector2(0.5f, 1f);
        contentContainer.sizeDelta = Vector2.zero;
        contentContainer.anchoredPosition = Vector2.zero;

        var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(6, 6, 8, 14);
        vlg.spacing = 10f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var csf = contentGo.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Vertical scrollbar
        var sbGo = new GameObject("ScrollbarVertical", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
        sbGo.layer = gameObject.layer;
        sbGo.transform.SetParent(scrollRt, false);
        var sbRt = (RectTransform)sbGo.transform;
        sbRt.anchorMin = new Vector2(1f, 0f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.sizeDelta = new Vector2(12f, -10f);
        sbRt.anchoredPosition = new Vector2(-4f, 0f);
        sbGo.GetComponent<Image>().color = new Color(0.14f, 0.14f, 0.18f, 0.92f);

        var handleArea = new GameObject("SlidingArea", typeof(RectTransform));
        handleArea.layer = gameObject.layer;
        handleArea.transform.SetParent(sbRt, false);
        StretchFull((RectTransform)handleArea.transform);

        var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handleGo.layer = gameObject.layer;
        handleGo.transform.SetParent(handleArea.transform, false);
        var handleRt = (RectTransform)handleGo.transform;
        StretchFull(handleRt);
        var handleImg = handleGo.GetComponent<Image>();
        handleImg.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.90f);

        var scrollbar = sbGo.GetComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.handleRect = handleRt;
        scrollbar.targetGraphic = handleImg;

        scrollRect.viewport = viewportRt;
        scrollRect.content = contentContainer;
        scrollRect.verticalScrollbar = scrollbar;
        scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;

        uiBuilt = true;
        ApplySlideImmediate(false);
    }

    private void RebuildRecipeListIfNeeded()
    {
        int count = controller != null && controller.Recipes != null ? controller.Recipes.Count : 0;
        if (count != lastRecipeCount)
            RebuildRecipeList();
    }

    public void RebuildRecipeList()
    {
        if (!uiBuilt || contentContainer == null) return;
        ResolveReferences();

        IReadOnlyList<GridRecipe> allRecipes = controller != null ? controller.Recipes : null;
        lastRecipeCount = allRecipes != null ? allRecipes.Count : 0;

        var grouped = new Dictionary<HelpCategory, List<GridRecipe>>
        {
            { HelpCategory.Weapons, new List<GridRecipe>() },
            { HelpCategory.Tools, new List<GridRecipe>() },
            { HelpCategory.Armor, new List<GridRecipe>() },
            { HelpCategory.Consumables, new List<GridRecipe>() },
            { HelpCategory.Materials, new List<GridRecipe>() }
        };

        if (allRecipes != null)
        {
            for (int i = 0; i < allRecipes.Count; i++)
            {
                GridRecipe r = allRecipes[i];
                if (r == null) continue;
                grouped[ClassifyRecipe(r)].Add(r);
            }
        }

        List<SmeltingRecipeInfo> furnaceRecipes = ResolveFurnaceRecipes();
        RebuildCategoryTabs(grouped, furnaceRecipes.Count > 0);
        ClearChildren(contentContainer);

        if (activeCategory == HelpCategory.Guide)
        {
            BuildGameplayGuideContent();
        }
        else if (activeCategory == HelpCategory.Furnace)
        {
            BuildFurnaceSection(furnaceRecipes);
        }
        else
        {
            if (allRecipes == null || allRecipes.Count == 0)
            {
                TMP_Text empty = CreateLabel(contentContainer, "EmptyNotice", "No crafting recipes loaded from CSV.", 18, FontStyles.Italic, new Color(0.85f, 0.85f, 0.9f, 1f), TextAlignmentOptions.Center);
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;
            }
            else
            {
                HelpCategory[] displayOrder =
                {
                    HelpCategory.Weapons,
                    HelpCategory.Tools,
                    HelpCategory.Armor,
                    HelpCategory.Consumables,
                    HelpCategory.Materials
                };

                for (int c = 0; c < displayOrder.Length; c++)
                {
                    HelpCategory cat = displayOrder[c];
                    if (activeCategory != HelpCategory.All && activeCategory != cat) continue;
                    List<GridRecipe> list = grouped[cat];
                    if (list.Count == 0) continue;

                    BuildCategorySectionHeader(GetCategoryTitle(cat), list.Count);
                    for (int i = 0; i < list.Count; i++)
                        BuildRecipeCard(list[i]);
                }

                if (activeCategory == HelpCategory.All && furnaceRecipes.Count > 0)
                    BuildFurnaceSection(furnaceRecipes);
            }
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(contentContainer);
        if (scrollRect != null) scrollRect.verticalNormalizedPosition = 1f;
    }

    private List<SmeltingRecipeInfo> ResolveFurnaceRecipes()
    {
        var furnace = FindFirstObjectByType<FurnaceController>(FindObjectsInactive.Include);
        if (furnace != null && furnace.IsReady && furnace.RecipeInfos != null && furnace.RecipeInfos.Count > 0)
            return new List<SmeltingRecipeInfo>(furnace.RecipeInfos);
        return FurnaceController.ParseRecipesForDisplay(smeltingRecipesCsv);
    }

    private void RebuildCategoryTabs(Dictionary<HelpCategory, List<GridRecipe>> grouped, bool hasFurnace)
    {
        if (tabBarContainer == null) return;
        ClearChildren(tabBarContainer);
        tabBackgrounds.Clear();

        // Adapt tab cell width cleanly to current drawer width
        var tabGrid = tabBarContainer.GetComponent<GridLayoutGroup>();
        if (tabGrid != null && drawerRect != null)
        {
            float usableW = Mathf.Max(360f, drawerRect.sizeDelta.x - 24f);
            float cellW = (usableW - 3f * 6f) / 4f;
            tabGrid.cellSize = new Vector2(cellW, 40f);
        }

        CreateTabButton(HelpCategory.All, "All");
        if (grouped[HelpCategory.Weapons].Count > 0) CreateTabButton(HelpCategory.Weapons, "Weapons");
        if (grouped[HelpCategory.Tools].Count > 0) CreateTabButton(HelpCategory.Tools, "Tools");
        if (grouped[HelpCategory.Armor].Count > 0) CreateTabButton(HelpCategory.Armor, "Armor");
        if (grouped[HelpCategory.Consumables].Count > 0) CreateTabButton(HelpCategory.Consumables, "Food");
        if (grouped[HelpCategory.Materials].Count > 0) CreateTabButton(HelpCategory.Materials, "Materials");
        if (hasFurnace) CreateTabButton(HelpCategory.Furnace, "Furnace");
        CreateTabButton(HelpCategory.Guide, "Guide");

        UpdateTabHighlight();
    }

    private void CreateTabButton(HelpCategory category, string label)
    {
        var go = new GameObject("Tab_" + category, typeof(RectTransform), typeof(Image), typeof(Button));
        go.layer = gameObject.layer;
        go.transform.SetParent(tabBarContainer, false);

        var img = go.GetComponent<Image>();
        img.color = category == activeCategory ? tabSelectedColor : tabNormalColor;
        tabBackgrounds[category] = img;

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() =>
        {
            activeCategory = category;
            RebuildRecipeList();
        });

        TMP_Text txt = CreateLabel((RectTransform)go.transform, "Label", label, 15, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
        StretchFull(txt.rectTransform);
    }

    private void UpdateTabHighlight()
    {
        foreach (var kv in tabBackgrounds)
        {
            if (kv.Value != null)
                kv.Value.color = kv.Key == activeCategory ? tabSelectedColor : tabNormalColor;
        }
    }

    private void BuildCategorySectionHeader(string title, int count)
    {
        var go = new GameObject("Section_" + title, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        go.layer = gameObject.layer;
        go.transform.SetParent(contentContainer, false);
        go.GetComponent<Image>().color = new Color(0.24f, 0.17f, 0.11f, 0.96f);
        go.GetComponent<LayoutElement>().preferredHeight = 40f;

        TMP_Text txt = CreateLabel((RectTransform)go.transform, "Label", $"{title} ({count})", 20, FontStyles.Bold, accentColor, TextAlignmentOptions.MidlineLeft);
        txt.rectTransform.anchorMin = Vector2.zero;
        txt.rectTransform.anchorMax = Vector2.one;
        txt.rectTransform.offsetMin = new Vector2(12f, 0f);
        txt.rectTransform.offsetMax = new Vector2(-12f, 0f);
    }

    private void BuildRecipeCard(GridRecipe recipe)
    {
        var cardGo = new GameObject("Recipe_" + recipe.id, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        cardGo.layer = gameObject.layer;
        cardGo.transform.SetParent(contentContainer, false);
        cardGo.GetComponent<Image>().color = cardBackgroundColor;
        cardGo.GetComponent<LayoutElement>().minHeight = 132f;

        var hlg = cardGo.GetComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(10, 10, 10, 10);
        hlg.spacing = 12f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        // Left: Large readable 3x3 pattern mini-grid (114x114)
        BuildMiniPatternGrid((RectTransform)cardGo.transform, recipe);

        // Right: Product header + aggregated ingredients list
        var infoGo = new GameObject("Info", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
        infoGo.layer = gameObject.layer;
        infoGo.transform.SetParent(cardGo.transform, false);
        var infoLe = infoGo.GetComponent<LayoutElement>();
        infoLe.flexibleWidth = 1f;
        infoLe.minWidth = 220f;

        var infoVlg = infoGo.GetComponent<VerticalLayoutGroup>();
        infoVlg.spacing = 6f;
        infoVlg.childControlWidth = true;
        infoVlg.childControlHeight = true;
        infoVlg.childForceExpandWidth = true;
        infoVlg.childForceExpandHeight = false;

        // Product row: 46px Icon + 20pt Bold Name + Output Qty
        var prodRow = new GameObject("ProductRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        prodRow.layer = gameObject.layer;
        prodRow.transform.SetParent(infoGo.transform, false);
        prodRow.GetComponent<LayoutElement>().minHeight = 46f;
        var prodHlg = prodRow.GetComponent<HorizontalLayoutGroup>();
        prodHlg.spacing = 10f;
        prodHlg.childAlignment = TextAnchor.MiddleLeft;
        prodHlg.childControlWidth = true;
        prodHlg.childControlHeight = true;
        prodHlg.childForceExpandWidth = false;
        prodHlg.childForceExpandHeight = false;

        BuildIconBadge((RectTransform)prodRow.transform, recipe.outputId, 46f);

        string productName = ResolveItemDisplayName(recipe.outputId, recipe.displayName);
        TMP_Text prodText = CreateLabel((RectTransform)prodRow.transform, "ProductName",
            $"{productName}  <color=#FFD266>x{recipe.outputAmount}</color>",
            20, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft, true);
        var prodTextLe = prodText.gameObject.AddComponent<LayoutElement>();
        prodTextLe.flexibleWidth = 1f;
        prodTextLe.minHeight = 42f;

        // Ingredients list (30px icons + 16pt readable text)
        var totals = AggregateIngredients(recipe.cells);
        for (int i = 0; i < totals.Count; i++)
        {
            var entry = totals[i];
            var ingRow = new GameObject("Ingredient_" + i, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            ingRow.layer = gameObject.layer;
            ingRow.transform.SetParent(infoGo.transform, false);
            ingRow.GetComponent<LayoutElement>().minHeight = 32f;
            var ingHlg = ingRow.GetComponent<HorizontalLayoutGroup>();
            ingHlg.spacing = 8f;
            ingHlg.childAlignment = TextAnchor.MiddleLeft;
            ingHlg.childControlWidth = true;
            ingHlg.childControlHeight = true;
            ingHlg.childForceExpandWidth = false;
            ingHlg.childForceExpandHeight = false;

            BuildIconBadge((RectTransform)ingRow.transform, entry.itemId, 30f);

            string ingName = ResolveItemDisplayName(entry.itemId, $"Item #{entry.itemId}");
            TMP_Text ingText = CreateLabel((RectTransform)ingRow.transform, "IngredientText",
                $"{ingName}  <color=#B8D4FF>x{entry.amount}</color>",
                16, FontStyles.Normal, new Color(0.92f, 0.94f, 0.98f, 1f), TextAlignmentOptions.MidlineLeft, true);
            var ingTextLe = ingText.gameObject.AddComponent<LayoutElement>();
            ingTextLe.flexibleWidth = 1f;
            ingTextLe.minHeight = 30f;
        }
    }

    private void BuildFurnaceSection(List<SmeltingRecipeInfo> list)
    {
        BuildCategorySectionHeader("Furnace Smelting & Cooking", list.Count);
        for (int i = 0; i < list.Count; i++)
        {
            var r = list[i];
            var cardGo = new GameObject("Furnace_" + r.inputCode, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            cardGo.layer = gameObject.layer;
            cardGo.transform.SetParent(contentContainer, false);
            cardGo.GetComponent<Image>().color = cardBackgroundColor;
            cardGo.GetComponent<LayoutElement>().minHeight = 68f;

            var hlg = cardGo.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(12, 12, 8, 8);
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            BuildIconBadge((RectTransform)cardGo.transform, r.inputId, 44f);
            string inName = ResolveItemDisplayName(r.inputId, r.inputCode);
            string outName = ResolveItemDisplayName(r.outputId, r.outputCode);

            TMP_Text label = CreateLabel((RectTransform)cardGo.transform, "Flow",
                $"{inName}  <color=#FFB84D>-></color>  <b>{outName}</b>\n<size=14><color=#B4C2D8>Fuel: Wood (1x) or Coal (2x)  |  Time: {r.seconds:0.#}s</color></size>",
                17, FontStyles.Normal, Color.white, TextAlignmentOptions.MidlineLeft, true);
            var le = label.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minHeight = 46f;

            BuildIconBadge((RectTransform)cardGo.transform, r.outputId, 44f);
        }
    }

    private void BuildGameplayGuideContent()
    {
        BuildGuideCard("Controls & Combat",
            "• <b>WASD / Space / Shift</b>: Move, Jump (midair jumps with Frog), Sprint.\n" +
            "• <b>Left Click (Hold/Tap)</b>: Alternating diagonal swings, ranged Bow attacks, & resource gathering.\n" +
            "• <b>Hold Right Click (with Food)</b>: Hold to eat & restore HP / Hunger / Stamina.\n" +
            "• <b>E</b>: Open Chests, Pick up Powerups, Open placed Furnace.\n" +
            "• <b>F (holding Furnace)</b>: Place crafted Furnace on flat ground.\n" +
            "• <b>P</b>: Toggle Powerup Drawer (hover/click icons for details).\n" +
            "• <b>Tab / I / Esc</b>: Inventory, Crafting & Pause Menu.");

        BuildGuideCard("Resource Tiers (Tool Tier + 1 Rule)",
            "• <b>1-Hit Pickups</b>: Wheat & small surface Rocks collect straight into Inventory in 1 hit.\n" +
            "• <b>Bare Hand / Stone (Tier 0)</b>: Basic Wood (Poplar & Bush only).\n" +
            "• <b>Wood Tools (Tier 1)</b>: Birch Wood | Stone Boulders, Coal & Iron Ore.\n" +
            "• <b>Steel Tools (Tier 2)</b>: Fir/Spruce Wood | Gold Ore.\n" +
            "• <b>Gold Tools (Tier 3)</b>: Oak Wood | Mithril Ore.\n" +
            "• <b>Mithril Tools (Tier 4)</b>: Dark Oak | Adamantite Ore.\n" +
            "• <b>Adamantite Tools (Tier 5)</b>: Obamium & Chunkium Ore.");

        BuildGuideCard("Tool & Weapon Durability",
            "• Every Pickaxe, Axe, Melee Weapon, and Bow has finite durability shown by the bar under its icon.\n" +
            "• Valid enemy & resource hits consume 1 durability per swing/shot (air misses & blocked hits do not).\n" +
            "• At 0 durability the item breaks and is destroyed — craft upgrades before it breaks!");

        BuildGuideCard("Furnace & Powerups",
            "• <b>Furnace</b>: Craft with 8 Stone in a ring, hold it and press <b>F</b> to place, then press <b>E</b> to smelt Ores into Bars, cook Raw Meat, or burn Wood into Coal.\n" +
            "• <b>Powerups</b>: Common (White), Rare (Blue), Legendary (Gold). Orange Juice boosts Melee Weapons, Juice does not affect Bow, Sniper Scope can proc Chunky Damage on Enemies/Trees/Ores (after tier check), and Piggy Bank increases loot quantity.");
    }

    private void BuildGuideCard(string title, string body)
    {
        var cardGo = new GameObject("Guide_" + title, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
        cardGo.layer = gameObject.layer;
        cardGo.transform.SetParent(contentContainer, false);
        cardGo.GetComponent<Image>().color = cardBackgroundColor;

        var vlg = cardGo.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(14, 14, 12, 12);
        vlg.spacing = 6f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        TMP_Text h = CreateLabel((RectTransform)cardGo.transform, "Title", title, 20, FontStyles.Bold, accentColor, TextAlignmentOptions.MidlineLeft, true);
        h.gameObject.AddComponent<LayoutElement>().minHeight = 28f;

        TMP_Text b = CreateLabel((RectTransform)cardGo.transform, "Body", body, 16, FontStyles.Normal, new Color(0.92f, 0.94f, 0.98f, 1f), TextAlignmentOptions.TopLeft, true);
        b.lineSpacing = 4f;
    }

    private void BuildMiniPatternGrid(RectTransform parent, GridRecipe recipe)
    {
        var gridGo = new GameObject("MiniGrid3x3", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
        gridGo.layer = gameObject.layer;
        gridGo.transform.SetParent(parent, false);
        var gridLe = gridGo.GetComponent<LayoutElement>();
        gridLe.preferredWidth = 114f;
        gridLe.preferredHeight = 114f;
        gridLe.minWidth = 114f;
        gridLe.minHeight = 114f;

        var glg = gridGo.GetComponent<GridLayoutGroup>();
        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount = 3;
        glg.cellSize = new Vector2(36f, 36f);
        glg.spacing = new Vector2(3f, 3f);
        glg.childAlignment = TextAnchor.MiddleCenter;

        for (int i = 0; i < 9; i++)
        {
            GridIngredient cell = recipe.cells != null && i < recipe.cells.Length ? recipe.cells[i] : default;
            bool occupied = cell.itemId > 0 && cell.amount > 0;

            var cellGo = new GameObject("C" + i, typeof(RectTransform), typeof(Image));
            cellGo.layer = gameObject.layer;
            cellGo.transform.SetParent(gridGo.transform, false);
            cellGo.GetComponent<Image>().color = occupied ? miniCellFilledColor : miniCellEmptyColor;

            if (!occupied) continue;

            Sprite sprite = ResolveItemIcon(cell.itemId);
            if (sprite != null)
            {
                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.layer = gameObject.layer;
                iconGo.transform.SetParent(cellGo.transform, false);
                var iconRt = (RectTransform)iconGo.transform;
                iconRt.anchorMin = Vector2.zero;
                iconRt.anchorMax = Vector2.one;
                iconRt.offsetMin = new Vector2(3f, 3f);
                iconRt.offsetMax = new Vector2(-3f, -3f);
                var img = iconGo.GetComponent<Image>();
                img.sprite = sprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
            }

            if (cell.amount > 1)
            {
                TMP_Text qty = CreateLabel((RectTransform)cellGo.transform, "Qty", cell.amount.ToString(), 13, FontStyles.Bold, new Color(1f, 0.95f, 0.65f, 1f), TextAlignmentOptions.BottomRight);
                qty.rectTransform.anchorMin = Vector2.zero;
                qty.rectTransform.anchorMax = Vector2.one;
                qty.rectTransform.offsetMin = Vector2.zero;
                qty.rectTransform.offsetMax = new Vector2(-2f, 0f);
            }
        }
    }

    private void BuildIconBadge(RectTransform parent, int itemId, float size)
    {
        var bgGo = new GameObject("IconBg", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        bgGo.layer = gameObject.layer;
        bgGo.transform.SetParent(parent, false);
        bgGo.GetComponent<Image>().color = new Color(0.08f, 0.08f, 0.11f, 0.95f);
        var le = bgGo.GetComponent<LayoutElement>();
        le.preferredWidth = size;
        le.preferredHeight = size;
        le.minWidth = size;
        le.minHeight = size;

        Sprite sprite = ResolveItemIcon(itemId);
        var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        iconGo.layer = gameObject.layer;
        iconGo.transform.SetParent(bgGo.transform, false);
        var iconRt = (RectTransform)iconGo.transform;
        iconRt.anchorMin = Vector2.zero;
        iconRt.anchorMax = Vector2.one;
        iconRt.offsetMin = new Vector2(3f, 3f);
        iconRt.offsetMax = new Vector2(-3f, -3f);
        var img = iconGo.GetComponent<Image>();
        img.sprite = sprite;
        img.enabled = sprite != null;
        img.preserveAspect = true;
        img.raycastTarget = false;
    }

    private static List<GridIngredient> AggregateIngredients(GridIngredient[] cells)
    {
        var order = new List<int>();
        var sums = new Dictionary<int, int>();
        if (cells != null)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i].itemId <= 0 || cells[i].amount <= 0) continue;
                if (!sums.ContainsKey(cells[i].itemId))
                {
                    order.Add(cells[i].itemId);
                    sums[cells[i].itemId] = 0;
                }
                sums[cells[i].itemId] += cells[i].amount;
            }
        }

        var result = new List<GridIngredient>(order.Count);
        for (int i = 0; i < order.Count; i++)
            result.Add(new GridIngredient(order[i], sums[order[i]]));
        return result;
    }

    private static HelpCategory ClassifyRecipe(GridRecipe recipe)
    {
        string type = null;
        if (ItemDatabase.Instance != null)
        {
            var def = ItemDatabase.Instance.GetDefinitionById(recipe.outputId);
            if (def != null && !string.IsNullOrWhiteSpace(def.ItemType))
                type = def.ItemType;
        }
        if (string.IsNullOrWhiteSpace(type) && InventoryManager.Instance != null)
        {
            var data = InventoryManager.Instance.GetItemData(recipe.outputId);
            if (data != null && !string.IsNullOrWhiteSpace(data.type))
                type = data.type;
        }

        if (!string.IsNullOrWhiteSpace(type))
        {
            string lower = type.Trim().ToLowerInvariant();
            if (lower.Contains("weapon")) return HelpCategory.Weapons;
            if (lower.Contains("tool")) return HelpCategory.Tools;
            if (lower.Contains("armor") || lower.Contains("equip")) return HelpCategory.Armor;
            if (lower.Contains("consum") || lower.Contains("food")) return HelpCategory.Consumables;
            if (lower.Contains("mat")) return HelpCategory.Materials;
        }

        string code = (recipe.outputCode ?? string.Empty).ToLowerInvariant();
        if (code.Contains("sword") || (code.Contains("blade") && code.Contains("night")) || code.Contains("bow"))
            return HelpCategory.Weapons;
        if (code.Contains("axe") || code.Contains("pickaxe"))
            return HelpCategory.Tools;
        if (code.Contains("helmet") || code.Contains("pants") || code.Contains("torso") || code.Contains("boots"))
            return HelpCategory.Armor;
        if (code.Contains("meat") || code.Contains("soup") || code.Contains("apple") || code.Contains("mushroom"))
            return HelpCategory.Consumables;
        return HelpCategory.Materials;
    }

    private static string GetCategoryTitle(HelpCategory category)
    {
        switch (category)
        {
            case HelpCategory.Weapons: return "Weapons";
            case HelpCategory.Tools: return "Tools";
            case HelpCategory.Armor: return "Armor / Equipment";
            case HelpCategory.Consumables: return "Consumables / Food";
            default: return "Materials";
        }
    }

    private static Sprite ResolveItemIcon(int itemId)
    {
        if (itemId <= 0) return null;
        var db = ItemDatabase.Instance;
        if (db != null)
        {
            var def = db.GetDefinitionById(itemId);
            if (def != null && def.Icon != null) return def.Icon;
        }
        var inv = InventoryManager.Instance;
        if (inv != null && db != null)
        {
            var data = inv.GetItemData(itemId);
            if (data != null) return db.GetIconByKey(data.iconKey);
        }
        return null;
    }

    private static string ResolveItemDisplayName(int itemId, string fallback)
    {
        if (itemId > 0)
        {
            if (ItemDatabase.Instance != null)
            {
                var def = ItemDatabase.Instance.GetDefinitionById(itemId);
                if (def != null && !string.IsNullOrWhiteSpace(def.DisplayName))
                    return def.DisplayName;
            }
            if (InventoryManager.Instance != null)
            {
                var data = InventoryManager.Instance.GetItemData(itemId);
                if (data != null && !string.IsNullOrWhiteSpace(data.name))
                    return data.name;
            }
        }
        return string.IsNullOrWhiteSpace(fallback) ? $"Item #{itemId}" : fallback;
    }

    private TMP_Text CreateLabel(RectTransform parent, string objName, string text, float fontSize, FontStyles style, Color color, TextAlignmentOptions align, bool wrap = false)
    {
        var go = new GameObject(objName, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        var tmp = go.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) tmp.font = sharedFont;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = align;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        tmp.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
        return tmp;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
            Destroy(parent.GetChild(i).gameObject);
    }

    private static Transform FindChildRecursive(Transform parent, string targetName)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == targetName) return child;
            Transform nested = FindChildRecursive(child, targetName);
            if (nested != null) return nested;
        }
        return null;
    }
}
