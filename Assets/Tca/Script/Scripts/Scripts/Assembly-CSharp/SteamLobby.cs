using System.Collections.Generic;
using UnityEngine;

public class SteamLobby : MonoBehaviour
{
    public static Dictionary<ulong, int> steamIdToClientId = new Dictionary<ulong, int>();

    public GameObject startButton;

    public static int lobbySize = 10;

    private bool started;

    public static SteamLobby Instance;

    private void Awake()
    {
        if ((bool)Instance)
        {
            Object.Destroy(base.gameObject);
            return;
        }
        Instance = this;
        Object.DontDestroyOnLoad(base.gameObject);
    }

    public void StartLobby()
    {
        InitLobbyClients();
        steamIdToClientId = new Dictionary<ulong, int>();
        if (LobbySettings.Instance != null && LobbySettings.Instance.startButton != null)
        {
            LobbySettings.Instance.startButton.SetActive(value: true);
        }
        string playerName = (SteamManager.Instance != null && !string.IsNullOrEmpty(SteamManager.Instance.PlayerName))
            ? SteamManager.Instance.PlayerName
            : "Player";
        AddPlayerToLobby(0, playerName);
        started = false;
    }

    public void CloseLobby()
    {
        steamIdToClientId = new Dictionary<ulong, int>();
        if (startButton != null)
        {
            startButton.SetActive(value: false);
        }
        started = false;
    }

    public void AddPlayerToLobby(ulong playerId, string playerName)
    {
        int num = FindAvailableLobbyId();
        if (num != -1)
        {
            steamIdToClientId[playerId] = num;
            Client client = Server.clients[num];
            client.inLobby = true;
            Player player = new Player(num, playerName, Color.black, playerId);
            client.player = player;
        }
    }

    public void RemovePlayerFromLobby(ulong playerId)
    {
        if (steamIdToClientId.TryGetValue(playerId, out int num))
        {
            Server.clients[num] = new Client(num);
            steamIdToClientId.Remove(playerId);
            if (started && (bool)GameManager.instance)
            {
                ServerSend.DisconnectPlayer(num);
            }
        }
    }

    private void InitLobbyClients()
    {
        Server.clients = new Dictionary<int, Client>();
        for (int i = 0; i < lobbySize; i++)
        {
            Server.clients[i] = new Client(i);
        }
    }

    private int FindAvailableLobbyId()
    {
        for (int i = 0; i < lobbySize; i++)
        {
            if (!Server.clients[i].inLobby)
            {
                return i;
            }
        }
        return -1;
    }

    public void StartGame()
    {
        if (Server.clients == null || Server.clients.Count == 0)
        {
            StartLobby();
        }

        GameSettings gameSettings = MakeSettings();
        if (gameSettings.gameMode == GameSettings.GameMode.Versus)
        {
            if (StatusMessage.Instance != null)
            {
                StatusMessage.Instance.DisplayMessage("Need at least 2 players to play versus.");
            }
            return;
        }

        GameManager.gameSettings = gameSettings;
        LocalClient.serverOwner = true;
        if (LocalClient.instance != null)
        {
            LocalClient.instance.myId = 0;
            LocalClient.instance.serverHost = 0;
        }

        string[] names = new string[1] { Server.clients[0]?.player?.username ?? "Player" };
        started = true;

        if (NetworkController.Instance != null)
        {
            NetworkController.Instance.LoadGame(names);
        }
    }

    private int FindSeed()
    {
        if (LobbySettings.Instance == null || LobbySettings.Instance.seed == null)
        {
            return Random.Range(int.MinValue, int.MaxValue);
        }
        string text = LobbySettings.Instance.seed.text;
        if (text == "")
        {
            return Random.Range(int.MinValue, int.MaxValue);
        }
        if (int.TryParse(text, out var result))
        {
            return result;
        }
        return text.GetHashCode();
    }

    private GameSettings MakeSettings()
    {
        GameSettings gameSettings = new GameSettings(FindSeed());
        if (LobbySettings.Instance != null)
        {
            gameSettings.difficulty = (GameSettings.Difficulty)LobbySettings.Instance.difficultySetting.setting;
            gameSettings.friendlyFire = (GameSettings.FriendlyFire)LobbySettings.Instance.friendlyFireSetting.setting;
            gameSettings.gameMode = (GameSettings.GameMode)LobbySettings.Instance.gamemodeSetting.setting;
        }
        gameSettings.multiplayer = GameSettings.Multiplayer.Off;
        return gameSettings;
    }
}