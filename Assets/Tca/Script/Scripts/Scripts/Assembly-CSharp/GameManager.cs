using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    public enum GameState
    {
        Loading = 0,
        Playing = 1,
        GameOver = 2
    }

    public static GameManager instance;

    public static bool connected;

    public static bool started;

    public static Dictionary<int, PlayerManager> players = new Dictionary<int, PlayerManager>();

    public GameObject localPlayerPrefab;

    public GameObject playerPrefab;

    public GameObject playerRagdoll;

    public MapGenerator mapGenerator;

    public GenerateNavmesh generateNavmesh;

    public GameObject resourceGen;

    private bool gameOver;

    public DayUi dayUi;

    public GameObject gameoverUi;

    public ExtraUI extraUi;

    public static GameState state;

    public bool boatLeft;

    public GameObject lobbyCamera;

    public GameObject testGame;

    public GameObject zone;

    private bool winnerSent;

    public GameObject gravePrefab;

    public int winnerId;

    private float mapRadius = 1100f;

    public LayerMask whatIsGround;

    public LayerMask whatIsGroundAndObject;

    private List<Vector3> spawnPositions;

    public bool powerupsPickedup;

    public bool damageTaken;

    public bool onlyRock = true;

    public Dictionary<string, int>[] stats;

    public int nStatsPlayers;

    public static GameSettings gameSettings { get; set; }

    public int currentDay { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        connected = false;
        started = false;
        players = new Dictionary<int, PlayerManager>();
        state = GameState.Loading;
        gameSettings = null;
    }

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
        }
        else if (instance != this)
        {
            UnityEngine.Object.Destroy(this);
            return;
        }
        Time.timeScale = 1f;
        OtherInput.lockCamera = false;
        gameOver = false;
        started = false;
        players = new Dictionary<int, PlayerManager>();
        currentDay = 0;
        state = GameState.Loading;
        if (ItemManager.Instance != null)
        {
            ItemManager.Instance.ResetWorldItems();
        }
    }

    private void Start()
    {
        if (gameSettings == null)
        {
            StartCoroutine(StartStandaloneOffline());
        }
        else
        {
            StartCoroutine(GenerateWorldRoutine());
            if (LoadingScreen.Instance != null)
            {
                LoadingScreen.Instance.Show(0f);
            }
            DayCycle.dayDuration = gameSettings.DayLength();
        }
    }

    private IEnumerator StartStandaloneOffline()
    {
        Debug.Log("Starting standalone offline session");

        gameSettings = new GameSettings(44430);
        gameSettings.gameMode = GameSettings.GameMode.Survival;
        gameSettings.difficulty = GameSettings.Difficulty.Normal;

        if (gameSettings.gameMode == GameSettings.GameMode.Versus && zone != null)
        {
            UnityEngine.Object.Instantiate(zone, Vector3.zero, Quaternion.identity);
        }

        Server.InitializeServerPackets();
        LocalClient.InitializeClientData();

        if (testGame != null)
        {
            UnityEngine.Object.Instantiate(testGame);
        }

        if (LocalClient.instance == null)
        {
            LocalClient existingClient = FindAnyObjectByType<LocalClient>();
            if (existingClient == null)
            {
                new GameObject("LocalClient_Offline").AddComponent<LocalClient>();
            }
        }

        int localId = 0;
        if (LocalClient.instance != null)
        {
            LocalClient.instance.serverHost = default;
            localId = LocalClient.instance.myId;
        }

        if (!Server.clients.ContainsKey(localId))
        {
            Server.clients.Add(localId, new Client(localId));
        }
        Server.clients[localId].player = new Player(localId, "Player", Color.black);
        LocalClient.serverOwner = true;
        DayCycle.dayDuration = gameSettings.DayLength();

        if (LoadingScreen.Instance != null)
        {
            LoadingScreen.Instance.Show(0f);
            LoadingScreen.Instance.SetText("Generating World Mesh", 0.25f);
        }
        yield return null;

        if (mapGenerator != null)
        {
            mapGenerator.GenerateMap(GetSeed());
        }
        if (Map.Instance != null)
        {
            Map.Instance.GenerateMap();
        }
        yield return null;

        if (LoadingScreen.Instance != null)
        {
            LoadingScreen.Instance.SetText("Generating resources", 0.5f);
        }
        if (resourceGen != null)
        {
            resourceGen.SetActive(value: true);
        }
        yield return null;

        if (LoadingScreen.Instance != null)
        {
            LoadingScreen.Instance.SetText("Generating navmesh", 0.75f);
        }
        if (generateNavmesh != null)
        {
            generateNavmesh.GenerateNavMesh();
        }
        yield return null;

        List<Vector3> spawns = FindSurvivalSpawnPositions(1);
        Vector3 spawnPos = spawns.Count > 0 ? spawns[0] : new Vector3(0f, 50f, 0f);
        SpawnPlayer(localId, "Player", Color.black, spawnPos, 0f);

        if (LoadingScreen.Instance != null)
        {
            LoadingScreen.Instance.SetText("Finished loading", 1f);
            LoadingScreen.Instance.FinishLoading();
        }

        StartGame();
    }

    public static int GetSeed()
    {
        return gameSettings.Seed;
    }

    private IEnumerator GenerateWorldRoutine()
    {
        if (gameSettings.gameMode == GameSettings.GameMode.Versus)
        {
            UnityEngine.Object.Instantiate(zone, Vector3.zero, Quaternion.identity);
            if (LocalClient.serverOwner)
            {
                InvokeRepeating("SlowUpdate", 0.5f, 0.5f);
            }
        }
        yield return 3f;
        LoadingScreen.Instance.SetText("Generating World Mesh", 0.25f);
        mapGenerator.GenerateMap(GetSeed());
        Map.Instance.GenerateMap();
        yield return 30;
        LoadingScreen.Instance.SetText("Generating resources", 0.5f);
        resourceGen.SetActive(value: true);
        yield return 30;
        LoadingScreen.Instance.SetText("Generating resources", 0.5f);
        resourceGen.SetActive(value: true);
        yield return 30;
        LoadingScreen.Instance.SetText("Generating navmesh", 0.75f);
        generateNavmesh.GenerateNavMesh();
        yield return 60;
        LoadingScreen.Instance.SetText("Finished loading", 1f);
        bool isConnectedOnline = LocalClient.instance != null && LocalClient.instance.tcp != null && LocalClient.instance.tcp.socket != null && LocalClient.instance.tcp.socket.Connected;
        if (isConnectedOnline)
        {
            ClientSend.PlayerFinishedLoading();
            LoadingScreen.Instance.FinishLoading();
        }
        else
        {
            if (LocalClient.instance == null)
            {
                LocalClient existingClient = FindAnyObjectByType<LocalClient>();
                if (existingClient == null)
                {
                    new GameObject("LocalClient_Offline").AddComponent<LocalClient>();
                }
            }
            int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
            if (Server.clients == null)
            {
                Server.clients = new Dictionary<int, Client>();
            }
            if (!Server.clients.ContainsKey(localId))
            {
                Server.clients.Add(localId, new Client(localId));
            }
            if (Server.clients[localId].player == null || Server.clients[localId].player.dead)
            {
                Server.clients[localId].player = new Player(localId, "Player", Color.black);
            }
            LocalClient.serverOwner = true;
            List<Vector3> spawns = FindSurvivalSpawnPositions(1);
            Vector3 spawnPos = spawns.Count > 0 ? spawns[0] : new Vector3(0f, 50f, 0f);
            SpawnPlayer(localId, "Player", Color.black, spawnPos, 0f);
            if (LoadingScreen.Instance != null)
            {
                LoadingScreen.Instance.FinishLoading();
            }
            StartGame();
        }
    }

    public void UpdateDay(int day)
    {
        currentDay = day;
        if (dayUi != null)
        {
            dayUi.SetDay(day);
        }
        if (extraUi != null)
        {
            extraUi.UpdateDay(currentDay);
        }
        if (gameSettings.gameMode == GameSettings.GameMode.Versus && ZoneController.Instance != null)
        {
            ZoneController.Instance.NextDay(currentDay);
        }
        if (AchievementManager.Instance != null)
        {
            AchievementManager.Instance.NewDay(currentDay);
        }
    }

    public void SpawnPlayer(int id, string username, Color color, Vector3 position, float orientationY)
    {
        if (!players.ContainsKey(id))
        {
            MonoBehaviour.print("Spawning player");
            PlayerManager component;
            int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
            if (id == localId)
            {
                UnityEngine.Object.Instantiate(localPlayerPrefab, position, Quaternion.Euler(0f, 0f, 0f));
                component = PlayerMovement.Instance.gameObject.GetComponent<PlayerManager>();
            }
            else
            {
                component = UnityEngine.Object.Instantiate(playerPrefab, position, Quaternion.Euler(0f, orientationY, 0f)).GetComponent<PlayerManager>();
                component.SetDesiredPosition(position);
            }
            component.SetDesiredPosition(position);
            component.id = id;
            component.username = username;
            component.color = color;
            players.Add(id, component);
            if (extraUi != null && ((gameSettings.gameMode == GameSettings.GameMode.Versus && id == localId) || gameSettings.gameMode != GameSettings.GameMode.Versus))
            {
                extraUi.InitPlayerStatus(id, username, component);
            }
        }
    }

    public int CalculateDamage(float damage, float armor, float sharpness, float hardness)
    {
        armor = (100f - Mathf.Clamp(armor, 0f, 100f)) / 100f;
        if (armor < 0.02f)
        {
            armor = 0.02f;
        }
        return (int)(damage * armor);
    }

    public float MobDamageMultiplier()
    {
        float num = 0.9f;
        float num2 = 0.26f;
        float p = 1.55f;
        if (gameSettings.difficulty == GameSettings.Difficulty.Easy)
        {
            num = 0.35f;
            num2 = 0.2f;
            p = 1.33f;
        }
        else if (gameSettings.difficulty == GameSettings.Difficulty.Gamer)
        {
            num = 1.75f;
            num2 = 0.25f;
            p = 2.3f;
        }
        return num + Mathf.Pow(num2 * (float)currentDay, p);
    }

    public float ChestPriceMultiplier()
    {
        if (gameSettings.difficulty != GameSettings.Difficulty.Gamer)
        {
            _ = gameSettings.difficulty;
        }
        float chestPriceMultiplier = gameSettings.GetChestPriceMultiplier();
        float min = 1f;
        return Mathf.Clamp(1f * (1f + (float)(currentDay - 3) / chestPriceMultiplier), min, 100f);
    }

    public float MobHpMultiplier()
    {
        float num = 1.05f;
        float num2 = 0.24f;
        float p = 1.5f;
        if (gameSettings.difficulty == GameSettings.Difficulty.Easy)
        {
            num = 0.9f;
            num2 = 0.2f;
            p = 1.32f;
        }
        else if (gameSettings.difficulty == GameSettings.Difficulty.Gamer)
        {
            num = 1.3f;
            num2 = 0.3f;
            p = 1.8f;
        }
        return num + Mathf.Pow(num2 * (float)currentDay, p);
    }

    private void SlowUpdate()
    {
        if (winnerSent || gameSettings.gameMode != GameSettings.GameMode.Versus || GetPlayersAlive() > 1)
        {
            return;
        }
        int num = -1;
        foreach (PlayerManager value in players.Values)
        {
            if (value != null && !value.dead)
            {
                num = value.id;
                string text = "Nobody";
                if (players.ContainsKey(num))
                {
                    text = players[num].username;
                }
                Debug.Log("Winner is: " + num + " | with name: " + text);
                ServerSend.GameOver(num);
                GameOver(num);
                winnerSent = true;
                break;
            }
        }
    }

    public void KillPlayer(int id, Vector3 pos)
    {
        if (!players.TryGetValue(id, out PlayerManager playerManager) || playerManager == null)
        {
            return;
        }
        playerManager.dead = true;
        playerManager.gameObject.SetActive(value: false);
        pos = playerManager.transform.position;
        if (playerRagdoll != null)
        {
            UnityEngine.Object.Instantiate(playerRagdoll, pos, playerManager.transform.rotation).GetComponent<PlayerRagdoll>()?.SetRagdoll(id, -playerManager.transform.forward);
        }
    }

    public Vector3 GetGravePosition(int playerId)
    {
        try
        {
            Vector3 vector = players[playerId].transform.position;
            if (vector.y < -100f)
            {
                vector = Vector3.zero;
            }
            if (Physics.Raycast(vector + Vector3.up * 3000f, Vector3.down, out var hitInfo, 8000f, whatIsGround))
            {
                return hitInfo.point;
            }
        }
        catch (Exception)
        {
            return Vector3.zero;
        }
        return Vector3.zero;
    }

    public void SpawnGrave(Vector3 gravePos, int playerId, int graveObjectId)
    {
        PlayerManager playerManager = players[playerId];
        playerManager.deaths++;
        GraveInteract componentInChildren = UnityEngine.Object.Instantiate(gravePrefab, gravePos, Quaternion.identity).GetComponentInChildren<GraveInteract>();
        componentInChildren.username = playerManager.username.Substring(0, Mathf.Clamp(15, 0, playerManager.username.Length));
        componentInChildren.playerId = playerManager.id;
        componentInChildren.SetId(graveObjectId);
        ResourceManager.Instance.AddObject(graveObjectId, componentInChildren.transform.parent.gameObject);
        playerManager.graveId = graveObjectId;
        float value = componentInChildren.timeLeft * (float)(players[playerId].deaths - 1) * 2f;
        value = Mathf.Clamp(value, 30f, 300f);
        componentInChildren.SetTime(value);
        componentInChildren.transform.root.GetComponentInChildren<GravePing>().SetPing(playerManager.username);
    }

    public void RespawnPlayer(int id, Vector3 zero)
    {
        if (players.ContainsKey(id))
        {
            players[id].dead = false;
            Vector3 position = ResourceManager.Instance.list[players[id].graveId].transform.position;
            if (players[id].graveId != -1)
            {
                players[id].RemoveGrave();
            }
            int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
            if (localId == id)
            {
                PlayerMovement.Instance.transform.position = position + Vector3.up * 3f;
                PlayerMovement.Instance.gameObject.SetActive(value: true);
                PlayerStatus.Instance.Respawn();
            }
            else
            {
                players[id].gameObject.SetActive(value: true);
            }
        }
    }

    public void StartGame()
    {
        if (LoadingScreen.Instance != null)
        {
            LoadingScreen.Instance.Hide();
        }
        if (lobbyCamera != null)
        {
            lobbyCamera.SetActive(value: false);
        }
        state = GameState.Playing;
        Time.timeScale = 1f;
        OtherInput.lockCamera = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        if (LocalClient.serverOwner && GameLoop.Instance != null)
        {
            GameLoop.Instance.StartLoop();
        }
        if (Hotbar.Instance != null)
        {
            Hotbar.Instance.UpdateHotbar();
        }
        if (AchievementManager.Instance != null)
        {
            AchievementManager.Instance.StartGame(gameSettings.difficulty);
        }
    }

    public void DisconnectPlayer(int id)
    {
        if (players[id] != null && players[id].gameObject != null)
        {
            UnityEngine.Object.Destroy(players[id].gameObject);
            players[id].dead = true;
            players[id].disconnected = true;
        }
        players?.Remove(id);
    }

    public int GetPlayersAlive()
    {
        int num = 0;
        foreach (PlayerManager value in players.Values)
        {
            if ((bool)value && !value.dead)
            {
                num++;
            }
        }
        MonoBehaviour.print("players alive:  " + num);
        return num;
    }

    public int GetPlayersInLobby()
    {
        int num = 0;
        foreach (PlayerManager value in players.Values)
        {
            if ((bool)value && !value.disconnected)
            {
                num++;
            }
        }
        return num;
    }

    public void CheckIfGameOver()
    {
        if (GetPlayersAlive() <= 0)
        {
            GameOver(-2);
            ServerSend.GameOver();
        }
    }

    public void GameOver()
    {
        if (MusicController.Instance != null)
        {
            MusicController.Instance.StopSong();
        }
        Invoke("ShowEndScreen", 4f);
    }

    public void GameOver(int winnerId, float time = 4f)
    {
        if (gameOver)
        {
            return;
        }
        gameOver = true;
        Debug.Log("Game Over triggered, winnerId=" + winnerId);
        this.winnerId = winnerId;
        Invoke("ShowEndScreen", time);
        if (MusicController.Instance != null)
        {
            MusicController.Instance.StopSong();
        }
        if (AchievementManager.Instance != null)
        {
            AchievementManager.Instance.CheckGameOverAchievements(winnerId);
        }
    }

    public void LeaveGame()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        if (LocalClient.serverOwner)
        {
            Debug.Log("Host left game");
            HostLeftGame();
        }
        else if (NetworkController.Instance != null)
        {
            ClientSend.PlayerDisconnect();
        }
        if (LobbyVisuals.Instance != null)
        {
            LobbyVisuals.Instance.CloseLobby();
        }
        gameSettings = null;
        if (LocalClient.instance != null)
        {
            LocalClient.instance.serverHost = default;
        }
        LocalClient.serverOwner = false;
        SceneManager.LoadScene("Menu");
    }

    private void HostLeftGame()
    {
        if (Server.clients == null)
        {
            return;
        }
        int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
        foreach (Client value in Server.clients.Values)
        {
            if (value != null && value.player != null && value.player.id != localId)
            {
                ServerSend.DisconnectPlayer(value.player.id);
                MonoBehaviour.print("sending disconnect to all players");
            }
        }
    }

    private void ShowEndScreen()
    {
        state = GameState.GameOver;
        if (stats == null || nStatsPlayers <= 0)
        {
            BuildLocalStats();
        }
        if (gameoverUi != null)
        {
            gameoverUi.SetActive(value: true);
        }
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    private void BuildLocalStats()
    {
        int maxCount = Mathf.Max(NetworkController.maxPlayers, 1);
        stats = new Dictionary<string, int>[maxCount];
        int index = 0;

        if (Server.clients != null)
        {
            foreach (Client client in Server.clients.Values)
            {
                if (client?.player == null || index >= stats.Length)
                {
                    continue;
                }
                stats[index] = new Dictionary<string, int>();
                stats[index].Add("Id", client.player.id);
                foreach (string key in Player.allStats)
                {
                    int val = (client.player.stats != null && client.player.stats.TryGetValue(key, out int s)) ? s : 0;
                    stats[index].Add(key, val);
                }
                index++;
            }
        }

        if (index == 0)
        {
            foreach (var kv in players)
            {
                if (kv.Value == null || index >= stats.Length)
                {
                    continue;
                }
                stats[index] = new Dictionary<string, int>();
                stats[index].Add("Id", kv.Key);
                foreach (string key in Player.allStats)
                {
                    stats[index].Add(key, key == "Deaths" && kv.Value.dead ? 1 : 0);
                }
                index++;
            }
        }

        nStatsPlayers = index;
    }

    public void ReturnToMenu()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        gameSettings = null;
        SceneManager.LoadScene("Menu");
    }

    public List<Vector3> FindSurvivalSpawnPositions(int nPlayers)
    {
        Vector3 vector = Vector3.zero;
        List<Vector3> list = new List<Vector3>();
        for (int i = 0; i < 100; i++)
        {
            UnityEngine.Random.InitState(GetSeed());
            Vector2 vector2 = UnityEngine.Random.insideUnitCircle * mapRadius;
            if (Physics.Raycast(new Vector3(vector2.x, 200f, vector2.y), Vector3.down, out var hitInfo, 500f, whatIsGround) && WorldUtility.WorldHeightToBiome(hitInfo.point.y) != TextureData.TerrainType.Water)
            {
                vector = hitInfo.point;
                break;
            }
        }
        for (int j = 0; j < 100; j++)
        {
            Vector2 vector3 = UnityEngine.Random.insideUnitCircle * 50f;
            if (Physics.Raycast(vector + new Vector3(vector3.x, 200f, vector3.y), Vector3.down, out var hitInfo2, 500f, whatIsGround) && WorldUtility.WorldHeightToBiome(hitInfo2.point.y) != TextureData.TerrainType.Water)
            {
                list.Add(hitInfo2.point + Vector3.up);
            }
        }
        while (list.Count < nPlayers)
        {
            list.Add(new Vector3(0f, 50f, 0f));
        }
        return list;
    }

    public List<Vector3> FindVersusSpawnPositions(int nPlayers)
    {
        List<Vector3> list = new List<Vector3>();
        for (int i = 0; i < 100; i++)
        {
            Vector2 vector = UnityEngine.Random.insideUnitCircle * mapRadius;
            if (Physics.Raycast(new Vector3(vector.x, 200f, vector.y), Vector3.down, out var hitInfo, 500f, whatIsGround) && WorldUtility.WorldHeightToBiome(hitInfo.point.y) != TextureData.TerrainType.Water)
            {
                list.Add(hitInfo.point + Vector3.up);
            }
        }
        while (list.Count <= nPlayers)
        {
            Debug.LogError("Couldnt find spawn positions");
            list.Add(new Vector3(0f, 50f, 0f));
        }
        return list;
    }

    private void OnApplicationQuit()
    {
        if (LocalClient.instance != null && NetworkController.Instance != null)
        {
            ClientSend.PlayerDisconnect();
        }
    }

    public bool KickPlayer(string username)
    {
        int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
        foreach (Client value in Server.clients.Values)
        {
            if (value != null && value.player != null && value.player.id != localId && value.player.username.ToLower() == username.ToLower())
            {
                ServerHandle.KickPlayer(value.player.id);
                Debug.Log("Kicking player: " + value.player.username + " with id " + value.player.id);
                return true;
            }
        }
        return false;
    }

    public void SendPlayersIntoGame(List<Vector3> spawnPositions)
    {
        this.spawnPositions = spawnPositions;
        Invoke("SendPlayersIntoGameNow", 2f);
    }

    private void SendPlayersIntoGameNow()
    {
        int num = 0;
        foreach (Client value in Server.clients.Values)
        {
            if (value?.player == null)
            {
                continue;
            }
            foreach (Client value2 in Server.clients.Values)
            {
                if (value2?.player != null)
                {
                    ServerSend.SpawnPlayer(value.id, value2.player, spawnPositions[num] + Vector3.up);
                    num++;
                }
            }
        }
    }

    public void MakeStats(Packet packet)
    {
        stats = new Dictionary<string, int>[NetworkController.maxPlayers];
        int num = (nStatsPlayers = packet.ReadInt());
        for (int i = 0; i < num; i++)
        {
            stats[i] = new Dictionary<string, int>();
            stats[i].Add("Id", packet.ReadInt());
            string[] allStats = Player.allStats;
            foreach (string key in allStats)
            {
                stats[i].Add(key, packet.ReadInt());
            }
        }
    }
}