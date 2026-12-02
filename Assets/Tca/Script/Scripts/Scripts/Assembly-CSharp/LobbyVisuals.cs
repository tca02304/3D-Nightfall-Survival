using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class LobbyVisuals : MonoBehaviour
{
    private Dictionary<ulong, int> steamToLobbyId = new Dictionary<ulong, int>();

    public GameObject[] lobbyPlayers;

    public TextMeshProUGUI[] playerNames;

    public TextMeshProUGUI lobbyId;

    public MenuUI menuUi;

    public static LobbyVisuals Instance;

    public OnlyActivateForHost[] lobbyPlayerNames;

    private void Awake()
    {
        Instance = this;
        for (int i = 0; i < lobbyPlayers.Length; i++)
        {
            lobbyPlayers[i].SetActive(value: false);
            lobbyPlayerNames[i].gameObject.SetActive(value: false);
            playerNames[i].text = "";
        }
    }

    private void Start()
    {
        if (MusicController.Instance != null)
        {
            MusicController.Instance.PlaySong(MusicController.SongType.Day, chanceToSkip: false);
        }
    }

    public void CopyLobbyId()
    {
        GUIUtility.systemCopyBuffer = "OFFLINE";
    }

    public void CloseLobby()
    {
        for (int i = 0; i < lobbyPlayers.Length; i++)
        {
            lobbyPlayerNames[i].gameObject.SetActive(value: false);
            playerNames[i].text = "";
            lobbyPlayers[i].SetActive(value: false);
        }
        if (menuUi != null)
        {
            menuUi.LeaveLobby();
        }
    }

    public void OpenLobby()
    {
        steamToLobbyId = new Dictionary<ulong, int>();
        if (LocalClient.instance != null)
        {
            LocalClient.instance.serverHost = 0;
        }
        if (lobbyId != null)
        {
            lobbyId.text = "Lobby: Offline Mode";
        }
        if (LobbySettings.Instance != null && LobbySettings.Instance.startButton != null)
        {
            LobbySettings.Instance.startButton.SetActive(value: true);
        }

        string localName = (SteamManager.Instance != null && !string.IsNullOrEmpty(SteamManager.Instance.PlayerName))
            ? SteamManager.Instance.PlayerName
            : "Player";
        SpawnLobbyPlayer(0, localName);

        if (menuUi != null)
        {
            menuUi.JoinLobby();
        }
        OnlyActivateForHost[] array = lobbyPlayerNames;
        for (int i = 0; i < array.Length; i++)
        {
            if (array[i] != null && array[i].kickBtn != null)
            {
                array[i].kickBtn.SetActive(false);
            }
        }
    }

    public void SpawnLobbyPlayer(ulong playerId, string playerName)
    {
        int nextId = GetNextId();
        if (nextId == -1)
        {
            return;
        }
        steamToLobbyId[playerId] = nextId;
        lobbyPlayers[nextId].SetActive(value: true);
        lobbyPlayers[nextId].GetComponentInChildren<TextMeshProUGUI>().text = playerName;
        playerNames[nextId].text = playerName;
        lobbyPlayerNames[nextId].gameObject.SetActive(value: true);
        lobbyPlayerNames[nextId].steamId = playerId;
    }

    public void DespawnLobbyPlayer(ulong playerId)
    {
        if (steamToLobbyId.TryGetValue(playerId, out int num))
        {
            lobbyPlayers[num].SetActive(value: false);
            playerNames[num].text = "";
            steamToLobbyId.Remove(playerId);
            lobbyPlayerNames[num].gameObject.SetActive(value: false);
        }
    }

    private int GetNextId()
    {
        for (int i = 0; i < lobbyPlayers.Length; i++)
        {
            if (!lobbyPlayers[i].activeInHierarchy)
            {
                return i;
            }
        }
        return -1;
    }

    public void ExitGame()
    {
        Application.Quit(0);
    }
}