using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Nightfall.Crafting;
using Nightfall.Multiplayer;

/// <summary>
/// Coordinates gameplay overlays, pause state and cursor visibility.
/// Does not own player input or inventory data.
/// </summary>
public class UIManager : MonoBehaviour
{
    public static UIManager Instance { get; private set; }

    [Header("UI Panels")]
    public UiBase uiSetting;
    public UiBase uiInventory;
    public UiPauseGame uiPause;
    public UiGameOver uiGameOver;
    public UiBase uiCrafting;

    [Header("Furnace (ManhInGame Core)")]
    [SerializeField] private FurnacePanelUI furnacePanel;

    [Header("Powerup Drawer (ManhInGame Core)")]
    [SerializeField] private Nightfall.Stats.PowerupDrawerUI powerupDrawer;

    [Header("In-game hotbar only")]
    [Tooltip("HUDCanvas/HUD/HotbarContainer on the spawned Player. Do not assign inventory's embedded hotbar.")]
    [SerializeField] private GameObject gameplayHotbarRoot;
    private FurnaceController activeFurnace;

    public bool OwnsGameplayCursor => manageGameplayCursor && IsGameplayScene();
    public bool IsPowerupDrawerOpen => ResolvePowerupDrawer() != null && powerupDrawer.IsOpen;
    public bool IsInventoryOrModalOpen => IsOpen(uiInventory) || IsOpen(uiCrafting) || IsFurnaceOpen ||
        IsOpen(uiPause) || IsOpen(uiSetting) || IsOpen(uiGameOver);
    public bool IsGameplayInputBlocked => !IsGameplayScene() || isChangingScene || Time.timeScale <= 0f ||
        IsPowerupDrawerOpen || IsInventoryOrModalOpen;
    public bool IsFurnaceOpen => furnacePanel != null && furnacePanel.gameObject.activeInHierarchy;

    private Nightfall.Stats.PowerupDrawerUI ResolvePowerupDrawer()
    {
        if (powerupDrawer != null && !NetworkPlayerAuthorityBridge.IsObjectLocalAuthority(powerupDrawer))
            powerupDrawer = null;

        if (powerupDrawer == null)
        {
            foreach (var drawer in FindObjectsByType<Nightfall.Stats.PowerupDrawerUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (drawer != null && NetworkPlayerAuthorityBridge.IsObjectLocalAuthority(drawer))
                {
                    powerupDrawer = drawer;
                    break;
                }
            }
        }
        return powerupDrawer;
    }

    private static bool IsMultiplayerSessionActive()
    {
        if (NightfallMultiplayerManager.Instance != null && NightfallMultiplayerManager.Instance.IsMultiplayerActive)
            return true;
        var runner = FindFirstObjectByType<Fusion.NetworkRunner>();
        return runner != null && runner.IsRunning;
    }

    public void BindLocalPlayerHud(Transform localHudCanvas)
    {
        gameplayHudRoot = null;
        gameplayHotbarRoot = null;
        powerupDrawer = null;
        if (localHudCanvas != null)
        {
            Transform hud = localHudCanvas.Find("HUD");
            if (hud != null)
            {
                gameplayHudRoot = hud.gameObject;
                Transform hb = hud.Find("HotbarContainer");
                if (hb != null)
                    gameplayHotbarRoot = hb.gameObject;
            }
            powerupDrawer = localHudCanvas.GetComponentInChildren<Nightfall.Stats.PowerupDrawerUI>(true);
        }
        UpdateHotbarVisibility();
        RefreshCursor();
    }

    public bool CanOpenPowerupDrawer()
    {
        return IsGameplayScene() && !isChangingScene && Time.timeScale > 0f && !IsInventoryOrModalOpen;
    }

    [Header("Scene / Cursor")]
    [SerializeField] private string gameplaySceneName = "GamePlay";
    [SerializeField] private bool manageGameplayCursor = true;

    // Kept public for compatibility with existing menu scripts.
    public string previousSceneName = "";

    [Header("Gameplay HUD (hide during Pause / Settings / Game Over)")]
    [Tooltip("Assign the HUD child under Player/HUDCanvas when possible. If Player is spawned, it is found automatically.")]
    [SerializeField] private GameObject gameplayHudRoot;

    private bool isChangingScene;
    private bool hudHiddenByUIManager;
    private float nextPanelDiscovery;

    // Keep a single UIManager across scenes.
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // Subscribe once per enabled lifecycle; avoid orphan event subscriptions.
    private void OnEnable()
    {
        GameEvents.OnPlayerDied += ShowGameOver;
        GameEvents.OnRestartGame += HandleRestartGame;
        GameEvents.OnReturnToMainMenu += LoadHomeScene;
        GameEvents.OnPauseGame += ShowPauseMenu;
        GameEvents.OnResumeGame += HidePauseMenu;
        GameEvents.OnRequestCraftingUI += ShowCrafting;
        GameEvents.OnRequestInventoryUI += ShowInventory;
        GameEvents.OnToggleInventoryUI += ToggleInventory;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    // Remove all subscriptions when the manager is disabled or destroyed.
    private void OnDisable()
    {
        GameEvents.OnPlayerDied -= ShowGameOver;
        GameEvents.OnRestartGame -= HandleRestartGame;
        GameEvents.OnReturnToMainMenu -= LoadHomeScene;
        GameEvents.OnPauseGame -= ShowPauseMenu;
        GameEvents.OnResumeGame -= HidePauseMenu;
        GameEvents.OnRequestCraftingUI -= ShowCrafting;
        GameEvents.OnRequestInventoryUI -= ShowInventory;
        GameEvents.OnToggleInventoryUI -= ToggleInventory;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    // Release the singleton reference when this instance is destroyed.
    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // Route keyboard shortcuts through one mutually exclusive UI state.
    private void Update()
    {
        if (!IsGameplayScene() || isChangingScene || IsOpen(uiGameOver))
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (IsOpen(uiSetting))
            {
                HideSetting();
            }
            else if (IsOpen(uiPause))
            {
                ResumeFromPause();
            }
            else if (IsFurnaceOpen)
            {
                CloseFurnace();
            }
            else if (IsPowerupDrawerOpen)
            {
                powerupDrawer.SetOpen(false);
            }
            else
            {
                ShowPauseMenu();
            }
            return;
        }

        if (IsOpen(uiPause) || IsOpen(uiSetting))
            return;

        // ESC must close an active furnace or powerup drawer before opening the pause menu.
        // Inventory and Powerup Drawer are strictly mutually exclusive: ignore Inventory key while Powerup Drawer is open.
        if (Input.GetKeyDown(KeyCode.I) || Input.GetKeyDown(KeyCode.Tab))
        {
            if (IsPowerupDrawerOpen) return;
            ToggleInventory();
        }
    }

    // Restore gameplay HUD if a Resume button closes Pause without raising OnResumeGame.
    private void LateUpdate()
    {
        if (IsGameplayScene() && (uiInventory == null || uiCrafting == null || uiPause == null || furnacePanel == null) &&
            Time.unscaledTime >= nextPanelDiscovery)
        {
            nextPanelDiscovery = Time.unscaledTime + 1f;
            BindScenePanels();
        }
        if (hudHiddenByUIManager && IsGameplayScene() && !isChangingScene &&
            Time.timeScale > 0f && !IsOpen(uiPause) && !IsOpen(uiSetting) &&
            !IsOpen(uiGameOver))
        {
            SetGameplayHudVisible(true);
        }

        UpdateHotbarVisibility();
        RefreshCursor();
    }

    // Detect whether the active scene is the gameplay scene.
    private bool IsGameplayScene()
    {
        return SceneManager.GetActiveScene().name == gameplaySceneName;
    }

    // Read actual UI visibility rather than relying on a stale boolean.
    private static bool IsOpen(Component panel)
    {
        return panel != null && panel.gameObject.activeInHierarchy;
    }

    // Explicitly show or fully deactivate a panel, even when Hide only animates.
    private static void SetPanel(UiBase panel, bool show)
    {
        if (panel == null)
            return;

        if (show)
        {
            panel.gameObject.SetActive(true);
            panel.Show();
        }
        else
        {
            if (panel.gameObject.activeSelf)
                panel.Hide();
            panel.gameObject.SetActive(false);
        }
    }

    // Explicitly hide pause without relying on UiPauseGame inheriting UiBase.
    private void SetPausePanel(bool show)
    {
        if (uiPause == null)
            return;

        if (show)
        {
            uiPause.gameObject.SetActive(true);
            uiPause.Show();
        }
        else
        {
            if (uiPause.gameObject.activeSelf)
                uiPause.Hide();
            uiPause.gameObject.SetActive(false);
        }
    }

    // Hide gameplay panels to prevent them surviving pause/settings/game-over.
    private void CloseGameplayPanels()
    {
        FlushActiveDragAndCursor();
        SetPanel(uiInventory, false);
        SetPanel(uiCrafting, false);
        CloseFurnaceInternal();
        if (powerupDrawer != null && powerupDrawer.IsOpen)
            powerupDrawer.ForceCloseWithoutCursorRefresh();
        UpdateHotbarVisibility();
    }

    // Safely cancel any active drag ghost and return held CursorSlot items to Inventory before closing UIs.
    private static void FlushActiveDragAndCursor()
    {
        DraggableItem.CancelActiveDrag();
        EquipmentSlotUI.CancelActiveDrag();
        FurnaceSlotDragSource.CancelActiveDrag();
        GridCraftingDragSource.CancelActiveDrag();
        UIDragGhost.Hide();
        if (InventoryManager.Instance != null)
            InventoryManager.Instance.TryReturnCursorToInventory();
    }

    // Resolve the HUD nested under HUDCanvas of the LOCAL player only (never a remote proxy).
    private GameObject ResolveGameplayHud()
    {
        if (gameplayHudRoot != null && !NetworkPlayerAuthorityBridge.IsObjectLocalAuthority(gameplayHudRoot.transform))
            gameplayHudRoot = null;

        if (gameplayHudRoot != null)
            return gameplayHudRoot;

        if (NetworkPlayerAuthorityBridge.LocalInstance != null)
        {
            Transform localHud = NetworkPlayerAuthorityBridge.LocalInstance.transform.Find("HUDCanvas/HUD");
            if (localHud != null)
            {
                gameplayHudRoot = localHud.gameObject;
                return gameplayHudRoot;
            }
        }

        // Search once at the moment visibility is changed; filter strictly by local authority.
        Canvas[] canvases = FindObjectsByType<Canvas>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (Canvas canvas in canvases)
        {
            if (canvas == null || !NetworkPlayerAuthorityBridge.IsObjectLocalAuthority(canvas))
                continue;

            Transform current = canvas.transform;
            while (current != null)
            {
                if (current.name == "HUDCanvas")
                {
                    Transform hud = current.Find("HUD");
                    if (hud != null)
                    {
                        gameplayHudRoot = hud.gameObject;
                        return gameplayHudRoot;
                    }
                    break;
                }
                current = current.parent;
            }
        }

        return null;
    }

    // Hide or restore gameplay-only HUD without disabling the pause/menu canvas.
    private void SetGameplayHudVisible(bool visible)
    {
        GameObject hud = ResolveGameplayHud();
        if (hud == null)
            return;

        if (hud.activeSelf != visible)
            hud.SetActive(visible);

        hudHiddenByUIManager = !visible;
    }

    // Locate only the in-game hotbar, preserving hotbar slots embedded in Inventory UI.
    private GameObject ResolveGameplayHotbar()
    {
        if (gameplayHotbarRoot != null) return gameplayHotbarRoot;
        var hud = ResolveGameplayHud();
        if (hud == null) return null;
        var t = hud.transform.Find("HotbarContainer");
        if (t != null) gameplayHotbarRoot = t.gameObject;
        return gameplayHotbarRoot;
    }

    // Hide only the gameplay hotbar while interacting with Inventory, Crafting or Furnace.
    private void UpdateHotbarVisibility()
    {
        var hotbar = ResolveGameplayHotbar();
        if (hotbar == null) return;
        bool visible = !IsOpen(uiInventory) && !IsOpen(uiCrafting) && !IsFurnaceOpen &&
                       !IsOpen(uiPause) && !IsOpen(uiSetting) && !IsOpen(uiGameOver);
        if (hotbar.activeSelf != visible) hotbar.SetActive(visible);
    }

    // Only the UI manager determines whether the gameplay cursor is visible.
    public void RefreshGameplayCursor() => RefreshCursor();

    // Apply mouse focus consistently for gameplay, panels and pause menus.
    private void RefreshCursor()
    {
        if (!manageGameplayCursor || !IsGameplayScene() || isChangingScene)
            return;

        bool needPointer = IsPowerupDrawerOpen || IsFurnaceOpen || IsOpen(uiInventory) || IsOpen(uiCrafting) ||
                           IsOpen(uiPause) || IsOpen(uiSetting) || IsOpen(uiGameOver) ||
                           Time.timeScale == 0f;

        CursorLockMode targetLock = needPointer
            ? CursorLockMode.None
            : CursorLockMode.Locked;

        if (Cursor.lockState != targetLock)
            Cursor.lockState = targetLock;

        if (Cursor.visible != needPointer)
            Cursor.visible = needPointer;
    }

    // Show settings without leaving a pause overlay in front of it.
    public void ShowSetting()
    {
        if (previousSceneName == "")
            previousSceneName = SceneManager.GetActiveScene().name;

        CloseGameplayPanels();
        SetGameplayHudVisible(false);
        SetPausePanel(false);
        SetPanel(uiSetting, true);
        if (IsGameplayScene() && !IsMultiplayerSessionActive())
            Time.timeScale = 0f;
        RefreshCursor();
    }

    // Return from settings to the originating menu or gameplay pause state.
    public void HideSetting()
    {
        SetPanel(uiSetting, false);
        string origin = previousSceneName;
        previousSceneName = "";

        if (origin == "Home" && SceneManager.GetActiveScene().name != "Home")
        {
            _ = ShutdownMultiplayerAndLoadSceneAsync("Home");
            return;
        }

        if (origin == gameplaySceneName && IsGameplayScene())
        {
            ShowPauseMenu();
            return;
        }

        if (IsGameplayScene() && !IsOpen(uiGameOver))
        {
            Time.timeScale = 1f;
            SetGameplayHudVisible(true);
        }
        RefreshCursor();
    }

    // Show game over overlay on the dying player's screen without freezing Time.timeScale in Multiplayer.
    private void ShowGameOver()
    {
        SetGameplayHudVisible(false);
        CloseGameplayPanels();
        SetPausePanel(false);
        SetPanel(uiSetting, false);
        if (uiGameOver != null)
        {
            uiGameOver.gameObject.SetActive(true);
            uiGameOver.Show();
        }
        if (!IsMultiplayerSessionActive())
            Time.timeScale = 0f;
        RefreshCursor();
    }

    // Handle Restart button on UiGameOver: respawn local player over network in Multiplayer, or reload scene in Single-player.
    private void HandleRestartGame()
    {
        if (isChangingScene)
            return;

        if (uiGameOver != null)
        {
            if (uiGameOver.gameObject.activeSelf)
                uiGameOver.Hide();
            uiGameOver.gameObject.SetActive(false);
        }

        if (IsMultiplayerSessionActive() && FusionPlayerNetworkBehaviour.LocalInstance != null)
        {
            Time.timeScale = 1f;
            SetGameplayHudVisible(true);
            UpdateHotbarVisibility();
            FusionPlayerNetworkBehaviour.LocalInstance.RequestNetworkRespawn();
            RefreshCursor();
            return;
        }

        LoadSceneSafely(gameplaySceneName);
    }

    // Open crafting only when gameplay is not paused, game-over, or showing Powerup Drawer.
    private void ShowCrafting()
    {
        if (!CanOpenGameplayPanel() || IsPowerupDrawerOpen)
            return;

        FlushActiveDragAndCursor();
        SetPanel(uiInventory, false);
        SetPanel(uiCrafting, true);
        UpdateHotbarVisibility();
        RefreshCursor();
    }

    // Open inventory and close crafting first; strictly blocked while Powerup Drawer is open.
    private void ShowInventory()
    {
        if (!CanOpenGameplayPanel() || IsPowerupDrawerOpen)
            return;

        FlushActiveDragAndCursor();
        SetPanel(uiCrafting, false);
        SetPanel(uiInventory, true);
        UpdateHotbarVisibility();
        RefreshCursor();
    }

    // Toggle inventory with no duplicate I/Tab event or overlap with Powerup Drawer.
    private void ToggleInventory()
    {
        if (!CanOpenGameplayPanel() || IsPowerupDrawerOpen)
            return;

        if (IsFurnaceOpen || IsOpen(uiInventory))
            CloseGameplayPanels();
        else
            ShowInventory();
        UpdateHotbarVisibility();
        RefreshCursor();
    }

    // Guard gameplay panels against pause, settings, game-over and transition.
    private bool CanOpenGameplayPanel()
    {
        return IsGameplayScene() && !isChangingScene && Time.timeScale > 0f &&
               !IsOpen(uiPause) && !IsOpen(uiSetting) && !IsOpen(uiGameOver);
    }

    // Switch to Home cleanly: await NetworkRunner.Shutdown() first so no stale Photon room remains active.
    private void LoadHomeScene()
    {
        if (isChangingScene)
            return;

        SetGameplayHudVisible(false);
        CloseGameplayPanels();
        SetPausePanel(false);
        SetPanel(uiSetting, false);
        if (uiGameOver != null)
        {
            uiGameOver.Hide();
            uiGameOver.gameObject.SetActive(false);
        }
        previousSceneName = "";
        _ = ShutdownMultiplayerAndLoadSceneAsync("Home");
    }

    private async Task ShutdownMultiplayerAndLoadSceneAsync(string sceneName)
    {
        isChangingScene = true;
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (NightfallMultiplayerManager.Instance != null)
        {
            try
            {
                await NightfallMultiplayerManager.Instance.LeaveRoomAsync();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[UIManager] ShutdownMultiplayer before {sceneName} warning: {ex.Message}");
            }
        }

        if (this == null) return;
        LoadSceneSafely(sceneName);
    }

    // Pause gameplay locally (without freezing Time.timeScale in Multiplayer) and close inventory/crafting panels first.
    private void ShowPauseMenu()
    {
        if (!IsGameplayScene() || isChangingScene || IsOpen(uiGameOver) || IsOpen(uiSetting))
            return;

        CloseGameplayPanels();
        SetGameplayHudVisible(false);
        SetPausePanel(true);
        if (!IsMultiplayerSessionActive())
            Time.timeScale = 0f;
        RefreshCursor();
    }

    // Hide the pause overlay without calling ResumeGame again from its event.
    public void HidePauseMenu()
    {
        SetPausePanel(false);
        if (IsGameplayScene() && !IsOpen(uiSetting) && !IsOpen(uiGameOver))
        {
            Time.timeScale = 1f;
            SetGameplayHudVisible(true);
        }
        RefreshCursor();
    }

    // Resume from the Pause button or Escape, and always restore HUD even if no event fires.
    public void ResumeFromPause()
    {
        if (uiPause != null && IsOpen(uiPause))
            uiPause.ResumeGame();

        // UiPauseGame.ResumeGame may or may not raise OnResumeGame; either path is safe.
        HidePauseMenu();
    }

    // Normalize time scale before a synchronous scene transition.
    private void LoadSceneSafely(string sceneName)
    {
        isChangingScene = true;
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        SceneManager.LoadScene(sceneName);
    }

    // Rebind persistent UIManager references after entering a gameplay scene.
    private void BindScenePanels()
    {
        if (uiPause == null) uiPause = FindFirstObjectByType<UiPauseGame>(FindObjectsInactive.Include);
        if (uiSetting == null) uiSetting = FindFirstObjectByType<UiSetting>(FindObjectsInactive.Include);
        if (uiGameOver == null) uiGameOver = FindFirstObjectByType<UiGameOver>(FindObjectsInactive.Include);
        if (furnacePanel == null) furnacePanel = FindFirstObjectByType<FurnacePanelUI>(FindObjectsInactive.Include);
        if (powerupDrawer == null) powerupDrawer = FindFirstObjectByType<Nightfall.Stats.PowerupDrawerUI>(FindObjectsInactive.Include);
        foreach (var panel in FindObjectsByType<ManhPanelAdapter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (uiInventory == null && panel.name.StartsWith("InventoryPanel")) uiInventory = panel;
            if (uiCrafting == null && panel.name.StartsWith("CraftingPanel")) uiCrafting = panel;
        }
        if (uiInventory == null) uiInventory = FindFirstObjectByType<UiInventory>(FindObjectsInactive.Include);
        if (uiCrafting == null) uiCrafting = FindFirstObjectByType<UiCraftingManager>(FindObjectsInactive.Include);
    }

    // Reset transient state after a new scene loads; gameplay panels need valid references.
    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        isChangingScene = false;
        gameplayHudRoot = null; // Any cached HUD from the previous scene may have been destroyed.
        gameplayHotbarRoot = null;
        powerupDrawer = null;
        activeFurnace = null;
        hudHiddenByUIManager = false;
        Time.timeScale = 1f;
        BindScenePanels();
        UpdateHotbarVisibility();
        RefreshCursor();
    }

    // Open a particular world furnace as a standalone panel (with embedded Inventory & Hotbar when available).
    public void OpenFurnace(FurnaceController furnace)
    {
        if (furnace == null || furnacePanel == null || !CanOpenGameplayPanel()) return;
        if (!furnace.Initialize()) { Debug.LogWarning("[Furnace] ItemDatabase or recipes are not ready.", furnace); return; }
        CloseGameplayPanels();
        activeFurnace = furnace;
        furnacePanel.Bind(furnace);
        // Only open UiInventory behind FurnacePanel if FurnacePanel does NOT embed its own Inventory & Hotbar.
        if (!furnacePanel.HasEmbeddedInventory)
            SetPanel(uiInventory, true);
        furnacePanel.gameObject.SetActive(true);
        UpdateHotbarVisibility();
        RefreshCursor();
    }

    // Close the furnace without removing any materials or stopping world simulation.
    public void CloseFurnace()
    {
        FlushActiveDragAndCursor();
        CloseFurnaceInternal();
        SetPanel(uiInventory, false);
        UpdateHotbarVisibility();
        RefreshCursor();
    }

    // Hide the furnace panel and clear the active workstation reference.
    private void CloseFurnaceInternal()
    {
        if (furnacePanel != null) furnacePanel.gameObject.SetActive(false);
        activeFurnace = null;
    }
}
