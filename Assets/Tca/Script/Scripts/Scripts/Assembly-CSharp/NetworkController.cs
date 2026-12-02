using UnityEngine;
using UnityEngine.SceneManagement;

public class NetworkController : MonoBehaviour
{
    public enum NetworkType
    {
        Steam = 0,
        Classic = 1
    }

    public NetworkType networkType = NetworkType.Classic;

    public GameObject steam;

    public GameObject classic;

    public int nPlayers;

    public static int maxPlayers = 10;

    public string[] playerNames;

    public static NetworkController Instance;

    public bool loading { get; set; }

    private void Awake()
    {
        if ((bool)Instance)
        {
            Object.Destroy(base.gameObject);
            return;
        }
        Instance = this;
        networkType = NetworkType.Classic;
        Object.DontDestroyOnLoad(base.gameObject);
    }

    public void LoadGame(string[] names)
    {
        loading = true;
        playerNames = names;
        LoadingScreen.Instance.Show();
        Invoke("StartLoadingScene", LoadingScreen.Instance.totalFadeTime);
    }

    private void StartLoadingScene()
    {
        SceneManager.LoadScene("GameAfterLobby");
    }
}