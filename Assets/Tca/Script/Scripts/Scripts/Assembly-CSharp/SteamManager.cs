using System.Threading.Tasks;
using UnityEngine;

public class SteamManager : MonoBehaviour
{
    public static SteamManager Instance;

    private string playerSteamIdString = "0";

    private bool connectedToSteam = false;

    public string PlayerName { get; set; } = "Player";

    public ulong PlayerSteamId { get; set; } = 0;

    public string PlayerSteamIdString => playerSteamIdString;

    public ulong lobbyOwnerSteamId { get; set; } = 0;

    public bool LobbyPartnerDisconnected { get; set; }

    public void Awake()
    {
        if (Instance == null)
        {
            Object.DontDestroyOnLoad(base.gameObject);
            Instance = this;
            PlayerName = "Player";
            PlayerSteamId = 0;
            playerSteamIdString = "0";
            connectedToSteam = false;
            return;
        }
        if (Instance != this)
        {
            Object.Destroy(base.gameObject);
        }
    }

    public bool TryToReconnectToSteam()
    {
        return false;
    }

    public bool ConnectedToSteam()
    {
        return false;
    }

    public void StartLobby()
    {
        LocalClient.serverOwner = true;
        lobbyOwnerSteamId = PlayerSteamId;
        if (SteamLobby.Instance != null)
        {
            SteamLobby.Instance.StartLobby();
        }
        if (LobbyVisuals.Instance != null)
        {
            LobbyVisuals.Instance.OpenLobby();
        }
    }

    public void StopLobby()
    {
        leaveLobby();
    }

    public void LeaveLobby()
    {
        leaveLobby();
    }

    public void leaveLobby()
    {
        if (SteamLobby.Instance != null)
        {
            SteamLobby.Instance.CloseLobby();
        }
        if (!GameManager.instance && LobbyVisuals.Instance != null)
        {
            LobbyVisuals.Instance.CloseLobby();
        }
    }

    public async Task<bool> CreateFriendLobby()
    {
        StartLobby();
        return await Task.FromResult(true);
    }

    public async Task<bool> CreateLobby(int lobbyParameters)
    {
        StartLobby();
        return await Task.FromResult(true);
    }

    public void OpenFriendOverlayForGameInvite()
    {
        if (StatusMessage.Instance != null)
        {
            StatusMessage.Instance.DisplayMessage("Offline mode: Invites are disabled.");
        }
    }

    public void UpdateRichPresenceStatus(string SceneName)
    {
    }
}