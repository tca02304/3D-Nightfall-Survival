using System.Collections.Generic;
using UnityEngine;

public class Boat : MonoBehaviour
{
	public enum BoatStatus
	{
		Hidden = 0,
		Marked = 1,
		Found = 2,
		LeftIsland = 3
	}

	public enum BoatPackets
	{
		MarkShip = 0,
		FindShip = 1,
		MarkGems = 2,
		FinishBoat = 3
	}

	public BoatStatus status;

	public static Boat Instance;

	public InventoryItem mapItem;

	public InventoryItem gemMap;

	public GameObject objectivePing;

	public ObjectivePing boatPing;

	private ConsistentRandom rand;

	public SpawnChestsInLocations chestSpawner;

	public GameObject[] holes;

	public Texture gemTexture;

	public Texture boatTexture;

	private bool gemsDiscovered;

	public List<ShrineGuardian> guardians;

	public CountPlayersOnBoat countPlayers;

	private float heightUnderWater = 3f;

	private Rigidbody rb;

	public Transform dragonSpawnPos;

	public Camera cinematicCamera;

	public MobType dragonBoss;

	public Transform rbTransform;

	public GameObject waterSfx;

	public Transform dragonLandingPosition;

	public Transform[] landingNodes;

	public GameObject wheel;

	private bool sinking;


	private FinishGameInteract wheelInteract;

	public ObjectivePing wheelPing;

	private Component[] repairs;

	public Map.MapMarker boatMapMarker;

	public float waterHeight { get; set; }

	private void Start()
	{
		rb = GetComponentInChildren<Rigidbody>();
		guardians = new List<ShrineGuardian>();
		rand = new ConsistentRandom(GameManager.GetSeed());
		Instance = this;
		InvokeRepeating("CheckFound", 0.5f, 1f);
		if (objectivePing != null)
		{
			boatPing = Object.Instantiate(objectivePing, base.transform.position, Quaternion.identity).GetComponent<ObjectivePing>();
			if (boatPing != null)
			{
				boatPing.SetText("?");
				boatPing.gameObject.SetActive(value: false);
			}
		}
		List<GameObject> activeHoles = new List<GameObject>();
		HashSet<GameObject> removedHoles = new HashSet<GameObject>();
		for (int i = 0; i < holes.Length; i++)
		{
			if (holes[i] == null)
			{
				continue;
			}
			if (rand.NextDouble() > 0.5)
			{
				removedHoles.Add(holes[i]);
				Object.Destroy(holes[i]);
				continue;
			}
			Vector3 position = holes[i].transform.position;
			float y = position.y;
			if (GameManager.instance != null && Physics.Raycast(position + Vector3.up * 10f, Vector3.down, out var hitInfo, 50f, GameManager.instance.whatIsGround) && hitInfo.point.y > y)
			{
				removedHoles.Add(holes[i]);
				Object.Destroy(holes[i]);
				continue;
			}
			activeHoles.Add(holes[i]);
		}
		holes = activeHoles.ToArray();

		Component[] allRepairs = base.gameObject.GetComponentsInChildren(typeof(RepairInteract), includeInactive: true);
		List<Component> activeRepairs = new List<Component>();
		for (int j = 0; j < allRepairs.Length; j++)
		{
			RepairInteract repairInteract = (RepairInteract)allRepairs[j];
			if (repairInteract == null || removedHoles.Contains(repairInteract.gameObject))
			{
				continue;
			}
			int nextId = ResourceManager.Instance.GetNextId();
			repairInteract.SetId(nextId);
			ResourceManager.Instance.AddObject(nextId, repairInteract.gameObject);
			activeRepairs.Add(repairInteract);
		}
		repairs = activeRepairs.ToArray();
		if (LocalClient.serverOwner || !ClientSend.IsOnline())
		{
			InvokeRepeating("SlowUpdate", 1f, 1f);
		}
		base.gameObject.name = "Boat";
	}

	private void SlowUpdate()
	{
		if (CheckBoatFullyRepaired())
		{
			SendBoatFinished();
			CancelInvoke("SlowUpdate");
		}
	}

	private void SendMarkShip()
	{
		MarkShip();
		ClientSend.SendShipStatus(BoatPackets.MarkShip);
	}

	private void SendShipFound()
	{
		Debug.Log("Found ship.");
		FindShip();
		ClientSend.SendShipStatus(BoatPackets.FindShip);
	}

	private void SendMarkGems()
	{
		MarkGems();
		ClientSend.SendShipStatus(BoatPackets.MarkGems);
	}

	private void SendBoatFinished()
	{
		int nextId = ResourceManager.Instance.GetNextId();
		BoatFinished(nextId);
		ClientSend.SendShipStatus(BoatPackets.FinishBoat, nextId);
	}

	public void UpdateShipStatus(BoatPackets p, int interactId)
	{
		switch (p)
		{
		case BoatPackets.MarkShip:
			MarkShip();
			break;
		case BoatPackets.FindShip:
			FindShip();
			break;
		case BoatPackets.MarkGems:
			MarkGems();
			break;
		case BoatPackets.FinishBoat:
			BoatFinished(interactId);
			break;
		}
	}

	public void LeaveIsland()
	{
		if (status != BoatStatus.LeftIsland)
		{
			status = BoatStatus.LeftIsland;
			GameManager.instance.boatLeft = true;
			sinking = true;
			if (wheelInteract != null)
			{
				Object.Destroy(wheelInteract.gameObject);
			}
			if (wheelPing != null)
			{
				Object.Destroy(wheelPing.gameObject);
			}
			if (PlayerStatus.Instance != null)
			{
				PlayerStatus.Instance.EnterOcean();
			}
			if (AchievementManager.Instance != null)
			{
				AchievementManager.Instance.LeaveMuck();
			}
		}
	}

	private void FixedUpdate()
	{
		if (sinking)
		{
			MoveBoat();
		}
	}

	private Transform cachedWaterTransform;
	private float fallbackWaterY = 6.1f;

	private void MoveBoat()
	{
		float num = 2f;
		Vector3 vector = Vector3.up * num * Time.deltaTime;
		if (cachedWaterTransform == null)
		{
			if (World.Instance != null && World.Instance.water != null)
			{
				cachedWaterTransform = World.Instance.water;
			}
			else
			{
				DayCycle dayCycle = Object.FindFirstObjectByType<DayCycle>();
				if (dayCycle != null && dayCycle.water != null)
				{
					cachedWaterTransform = dayCycle.water.transform;
				}
			}
		}
		float y;
		if (cachedWaterTransform != null)
		{
			cachedWaterTransform.position += vector;
			y = cachedWaterTransform.position.y;
		}
		else
		{
			fallbackWaterY += vector.y;
			y = fallbackWaterY;
		}
		if (rb != null && rb.position.y < y - heightUnderWater)
		{
			if (waterSfx != null && !waterSfx.activeInHierarchy)
			{
				waterSfx.SetActive(value: true);
			}
			rb.MovePosition(new Vector3(base.transform.position.x, y - heightUnderWater, base.transform.position.z));
		}
		if (!(y > 85f))
		{
			return;
		}
		sinking = false;
		if (!LocalClient.serverOwner && ClientSend.IsOnline())
		{
			return;
		}
		// Clear remaining island mobs BEFORE spawning Bob the Dragon so Bob does not kill himself!
		if (MobManager.Instance != null && MobManager.Instance.mobs != null)
		{
			List<Mob> list = new List<Mob>();
			foreach (Mob value in MobManager.Instance.mobs.Values)
			{
				if (value != null && value.GetComponent<Dragon>() == null)
				{
					list.Add(value);
				}
			}
			for (int i = 0; i < list.Count; i++)
			{
				if (list[i] != null && list[i].hitable != null)
				{
					list[i].hitable.Hit(list[i].hitable.maxHp * 10, 100f, 2, list[i].transform.position, -1);
				}
			}
		}
		if (MobManager.Instance != null && MobSpawner.Instance != null && dragonBoss != null && dragonSpawnPos != null)
		{
			float bossMultiplier = GameManager.instance != null ? (0.85f + 0.15f * (float)Mathf.Max(1, GameManager.instance.GetPlayersAlive())) : 1f;
			int nextId = MobManager.Instance.GetNextId();
			int dragonTypeId = MobSpawner.Instance.ResolveMobTypeId(dragonBoss);
			if (dragonTypeId >= 0)
			{
				MobSpawner.Instance.ServerSpawnNewMob(nextId, dragonTypeId, dragonSpawnPos.position, 1f, bossMultiplier);
			}
			else if (dragonBoss.mobPrefab != null)
			{
				MobSpawner.Instance.SpawnMobPrefab(dragonSpawnPos.position, dragonBoss.mobPrefab, nextId, 1f, bossMultiplier);
			}
		}
	}

	public void BoatFinished(int interactId)
	{
		if (wheel == null)
		{
			return;
		}
		wheel.SetActive(value: true);
		if (objectivePing != null)
		{
			wheelPing = Object.Instantiate(objectivePing, wheel.transform.position, Quaternion.identity).GetComponent<ObjectivePing>();
			if (wheelPing != null)
			{
				wheelPing.SetText("");
			}
		}
		wheelInteract = wheel.GetComponent<FinishGameInteract>();
		if (wheelInteract == null)
		{
			wheelInteract = wheel.AddComponent<FinishGameInteract>();
		}
		wheelInteract.SetId(interactId);
		if (ResourceManager.Instance != null)
		{
			ResourceManager.Instance.AddObject(interactId, wheelInteract.gameObject);
		}
	}

	public bool CheckBoatFullyRepaired()
	{
		Component[] array = repairs;
		for (int i = 0; i < array.Length; i++)
		{
			if (!(array[i] == null))
			{
				return false;
			}
		}
		return true;
	}

	public void CheckForMap()
	{
		if (status == BoatStatus.Hidden)
		{
			foreach (InventoryCell cell in InventoryUI.Instance.cells)
			{
				if (!(cell.currentItem == null) && cell.currentItem.id == mapItem.id)
				{
					SendMarkShip();
				}
			}
		}
		if (gemsDiscovered)
		{
			return;
		}
		foreach (InventoryCell cell2 in InventoryUI.Instance.cells)
		{
			if (!(cell2.currentItem == null) && cell2.currentItem.id == gemMap.id)
			{
				SendMarkGems();
			}
		}
	}

	private void MarkGems()
	{
		gemsDiscovered = true;
		foreach (ShrineGuardian guardian in guardians)
		{
			if (guardian != null)
			{
				Map.Instance.AddMarker(guardian.transform, Map.MarkerType.Gem, gemTexture, Guardian.TypeToColor(guardian.type), "?");
				Map.Instance.AddMarker(guardian.transform, Map.MarkerType.Gem, gemTexture, Guardian.TypeToColor(guardian.type), "?");
			}
		}
		ChatBox.Instance.AppendMessage(-1, $"<color=orange>Guardians <color=white>have been located  (\"{InputManager.map}\" to open map)", "");
	}

	private void CheckFound()
	{
		if ((status == BoatStatus.Hidden || status == BoatStatus.Marked) && (bool)PlayerMovement.Instance && Vector3.Distance(PlayerMovement.Instance.transform.position, base.transform.position) < 40f)
		{
			SendShipFound();
		}
	}

	public void FindShip()
	{
		status = BoatStatus.Found;
		Object.Destroy(boatPing.gameObject);
		Map.Instance.AddMarker(base.transform, Map.MarkerType.Other, boatTexture, Color.white, "Shipwreck");
		ChatBox.Instance.AppendMessage(-1, $"<color=orange>Broken Ship <color=white>has been located (\"{InputManager.map}\" to open map)", "");
	}

	public void MarkShip()
	{
		status = BoatStatus.Marked;
		boatPing.gameObject.SetActive(value: true);
		ChatBox.Instance.AppendMessage(-1, $"Something has been marked on your map...  (\"{InputManager.map}\" to open map)", "");
		Map.Instance.AddMarker(base.transform, Map.MarkerType.Other, null, Color.white);
	}
}
