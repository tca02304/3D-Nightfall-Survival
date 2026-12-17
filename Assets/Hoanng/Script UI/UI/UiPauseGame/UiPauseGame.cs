using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class UiPauseGame : UiBase
{
    [Header("Buttons")]
    public Button resumeButton;
    public Button settingButton;
    public Button menuButton;

    [Header("Scene Settings")]
    [Tooltip("Tên scene Home/Menu để quay về khi nhấn Back To Game/Menu")]
    public string homeSceneName = "Home";

    private void Awake()
    {
        SetupButtonListeners();
    }

    // Leave all pause and cursor state to UIManager.
    private void OnEnable() => SetupButtonListeners();

    // The panel only controls its own visibility; UIManager pauses gameplay.
    public override void Show() => base.Show();

    private void SetupButtonListeners()
    {
        if (resumeButton != null)
        {
            resumeButton.onClick.RemoveListener(ResumeGame);
            resumeButton.onClick.AddListener(ResumeGame);
        }

        if (settingButton != null)
        {
            settingButton.onClick.RemoveListener(OpenSettings);
            settingButton.onClick.AddListener(OpenSettings);
        }

        if (menuButton != null)
        {
            menuButton.onClick.RemoveListener(ReturnToMenu);
            menuButton.onClick.AddListener(ReturnToMenu);
        }
    }

    private void OnDisable()
    {
        if (resumeButton != null)
            resumeButton.onClick.RemoveListener(ResumeGame);

        if (settingButton != null)
            settingButton.onClick.RemoveListener(OpenSettings);

        if (menuButton != null)
            menuButton.onClick.RemoveListener(ReturnToMenu);
    }

    // --- Các hàm khi bấm nút ---

    /// <summary>
    /// Đóng UiPauseGame, mở lại thời gian và khóa chuột cho gameplay
    /// </summary>
    public void ResumeGame()
    {
        if (UIManager.Instance != null) UIManager.Instance.HidePauseMenu();
        else { Hide(); Time.timeScale = 1f; }
    }

    /// <summary>
    /// Mở UiSetting và tạm ẩn UiPauseGame
    /// </summary>
    public void OpenSettings()
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.previousSceneName = "GamePlay";
            UIManager.Instance.ShowSetting();
        }
        else
        {
            UiSetting settingUI = Object.FindFirstObjectByType<UiSetting>(FindObjectsInactive.Include);
            if (settingUI != null)
            {
                settingUI.gameObject.SetActive(true);
                settingUI.Show();
                Hide();
            }
        }
    }

    /// <summary>
    /// Khôi phục thời gian, ngắt kết nối phòng Multiplayer nếu đang trong trận, và quay trở lại Scene Home
    /// </summary>
    public void ReturnToMenu()
    {
        if (UIManager.Instance != null)
        {
            GameEvents.OnReturnToMainMenu?.Invoke();
        }
        else
        {
            _ = FallbackReturnToMenuAsync();
        }
    }

    private async System.Threading.Tasks.Task FallbackReturnToMenuAsync()
    {
        Time.timeScale = 1f;
        if (Nightfall.Multiplayer.NightfallMultiplayerManager.Instance != null)
        {
            try { await Nightfall.Multiplayer.NightfallMultiplayerManager.Instance.LeaveRoomAsync(); }
            catch { }
        }
        SceneManager.LoadScene(string.IsNullOrEmpty(homeSceneName) ? "Home" : homeSceneName);
    }
}
