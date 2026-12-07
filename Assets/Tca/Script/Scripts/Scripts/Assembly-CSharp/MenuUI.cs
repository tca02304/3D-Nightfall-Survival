using TMPro;
using UnityEngine;

public class MenuUI : MonoBehaviour
{
	public GameObject startBtn;

	public GameObject lobbyUi;

	public GameObject mainUi;

	public TextMeshProUGUI version;

	public MenuCamera menuCam;

	private void Start()
	{
		if (lobbyUi != null) lobbyUi.SetActive(value: false);
		Cursor.visible = true;
		Cursor.lockState = CursorLockMode.None;
		if (PPController.Instance != null) PPController.Instance.Reset();
		if (version != null) version.text = "Version" + Application.version;
	}

	public void StartLobby()
	{
		LocalClient.serverOwner = true;
		Server.clients = new System.Collections.Generic.Dictionary<int, Client>();
		for (int i = 0; i < 10; i++)
		{
			Server.clients[i] = new Client(i);
		}
		Server.clients[0].inLobby = true;
		Server.clients[0].player = new Player(0, "Player", Color.black, 0);
		if (LobbySettings.Instance != null && LobbySettings.Instance.startButton != null)
		{
			LobbySettings.Instance.startButton.SetActive(value: true);
		}
		if (LobbyVisuals.Instance != null)
		{
			LobbyVisuals.Instance.OpenLobby();
		}
	}

	public void JoinLobby()
	{
		lobbyUi.SetActive(value: true);
		mainUi.SetActive(value: false);
		menuCam.Lobby();
	}

	public void LeaveLobby()
	{
		lobbyUi.SetActive(value: false);
		mainUi.SetActive(value: true);
		menuCam.Menu();
	}

	public void LeaveGame()
	{
		if (!GameManager.instance && LobbyVisuals.Instance != null)
		{
			LobbyVisuals.Instance.CloseLobby();
		}
		if (startBtn != null)
		{
			startBtn.SetActive(value: false);
		}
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
		string[] names = new string[1] { Server.clients != null && Server.clients.ContainsKey(0) && Server.clients[0].player != null ? Server.clients[0].player.username : "Player" };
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
		if (string.IsNullOrEmpty(text))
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
