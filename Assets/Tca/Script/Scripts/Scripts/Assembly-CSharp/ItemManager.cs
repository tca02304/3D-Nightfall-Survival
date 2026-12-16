using System.Collections.Generic;
using UnityEngine;

public class ItemManager : MonoBehaviour
{
	public GameObject dropItem;

	public Dictionary<int, GameObject> list;

	public GameObject debug;

	public InventoryItem[] allScriptableItems;

	public LootDrop[] allScriptableDropTables;

	public Powerup[] powerupsWhite;

	public Powerup[] powerupsBlue;

	public Powerup[] powerupsOrange;

	public Dictionary<int, InventoryItem> allItems;

	public Dictionary<int, Powerup> allPowerups;

	public Dictionary<int, LootDrop> allDropTables;

	public Dictionary<string, int> stringToPowerupId;

	private ConsistentRandom random;

	public bool attatchDebug;

	public static ItemManager Instance;

	public static int currentId;

	private void Awake()
	{
		if (Instance != null && Instance != this)
		{
			return;
		}
		Instance = this;
		list = new Dictionary<int, GameObject>();
		allItems = new Dictionary<int, InventoryItem>();
		allPowerups = new Dictionary<int, Powerup>();
		stringToPowerupId = new Dictionary<string, int>();
		random = new ConsistentRandom();
		InitAllItems();
		InitAllPowerups();
		InitAllDropTables();
	}

	public void ResetWorldItems()
	{
		if (list == null)
		{
			list = new Dictionary<int, GameObject>();
		}
		else
		{
			list.Clear();
		}
		currentId = 0;
	}

	private void InitAllItems()
	{
		if (allScriptableItems == null)
		{
			return;
		}
		for (int i = 0; i < allScriptableItems.Length; i++)
		{
			if (allScriptableItems[i] == null)
			{
				continue;
			}
			allScriptableItems[i].id = i;
			allItems[i] = allScriptableItems[i];
		}
	}

	private void InitAllDropTables()
	{
		allDropTables = new Dictionary<int, LootDrop>();
		if (allScriptableDropTables == null)
		{
			return;
		}
		for (int i = 0; i < allScriptableDropTables.Length; i++)
		{
			if (allScriptableDropTables[i] == null)
			{
				continue;
			}
			allScriptableDropTables[i].id = i;
			allDropTables[i] = allScriptableDropTables[i];
		}
	}

	private void InitAllPowerups()
	{
		int id = 0;
		id = AddPowerupsToList(powerupsWhite, id);
		id = AddPowerupsToList(powerupsBlue, id);
		id = AddPowerupsToList(powerupsOrange, id);
	}

	private int AddPowerupsToList(Powerup[] powerups, int id)
	{
		if (powerups == null)
		{
			return id;
		}
		foreach (Powerup powerup in powerups)
		{
			if (powerup == null)
			{
				continue;
			}
			allPowerups[id] = powerup;
			stringToPowerupId[powerup.name] = id;
			powerup.id = id;
			id++;
		}
		return id;
	}

	public InventoryItem GetItemByName(string name)
	{
		foreach (InventoryItem value in allItems.Values)
		{
			if (value.name == name)
			{
				return value;
			}
		}
		return null;
	}

	public int GetNextId()
	{
		return currentId++;
	}

	public int ResolveOrRegisterItemId(InventoryItem item)
	{
		if (item == null)
		{
			return -1;
		}
		if (allItems == null)
		{
			return item.id;
		}
		string cleanName = string.IsNullOrEmpty(item.name) ? "" : item.name.Replace("(Clone)", "").Trim();
		if (allItems.TryGetValue(item.id, out InventoryItem existing) && existing != null)
		{
			string existingName = string.IsNullOrEmpty(existing.name) ? "" : existing.name.Replace("(Clone)", "").Trim();
			if (string.IsNullOrEmpty(cleanName) || existingName == cleanName)
			{
				return item.id;
			}
		}
		if (!string.IsNullOrEmpty(cleanName))
		{
			foreach (var kvp in allItems)
			{
				if (kvp.Value != null && kvp.Value.name == cleanName)
				{
					return kvp.Key;
				}
			}
		}
		int newId = allItems.Count;
		while (allItems.ContainsKey(newId))
		{
			newId++;
		}
		InventoryItem registered = ScriptableObject.CreateInstance<InventoryItem>();
		registered.Copy(item, Mathf.Max(1, item.amount));
		registered.id = newId;
		allItems[newId] = registered;
		return newId;
	}

	private Vector3 EnsureAboveGround(Vector3 pos, float minClearance = 0.6f)
	{
		int groundMask = LayerMask.GetMask("Ground");
		if (groundMask == 0)
		{
			groundMask = 1 << 3;
		}
		if (Physics.Raycast(new Vector3(pos.x, pos.y + 8f, pos.z), Vector3.down, out RaycastHit hit, 30f, groundMask, QueryTriggerInteraction.Ignore))
		{
			if (pos.y < hit.point.y + minClearance)
			{
				pos.y = hit.point.y + minClearance;
			}
			return pos;
		}
		if (Physics.Raycast(new Vector3(pos.x, pos.y + 120f, pos.z), Vector3.down, out hit, 300f, groundMask, QueryTriggerInteraction.Ignore))
		{
			if (pos.y < hit.point.y + minClearance)
			{
				pos.y = hit.point.y + minClearance;
			}
		}
		return pos;
	}

	private void EnsureSafeBoxCollider(GameObject go)
	{
		BoxCollider bc = go.GetComponent<BoxCollider>();
		if (bc == null)
		{
			bc = go.AddComponent<BoxCollider>();
		}
		Vector3 sz = bc.size;
		bc.size = new Vector3(
			Mathf.Max(sz.x, 0.28f),
			Mathf.Max(sz.y, 0.28f),
			Mathf.Max(sz.z, 0.28f)
		);
	}

	public void DropItem(int fromClient, int itemId, int amount, int objectID)
	{
		if (dropItem == null || allItems == null || !allItems.ContainsKey(itemId) || allItems[itemId] == null)
		{
			Debug.LogWarning($"[ItemManager] Missing itemId {itemId} or dropItem prefab, cannot drop.");
			return;
		}
		Vector3 origin = Vector3.zero;
		Vector3 forward = Vector3.forward;
		int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
		if (fromClient == localId && PlayerMovement.Instance != null)
		{
			Transform cam = PlayerMovement.Instance.playerCam != null ? PlayerMovement.Instance.playerCam : PlayerMovement.Instance.transform;
			origin = cam.position;
			forward = cam.forward;
		}
		else if (GameManager.players != null && GameManager.players.ContainsKey(fromClient) && GameManager.players[fromClient] != null)
		{
			Transform pTransform = GameManager.players[fromClient].transform;
			origin = pTransform.position + Vector3.up * 1.2f;
			Transform dirTransform = (fromClient == localId && pTransform.childCount > 0) ? pTransform.GetChild(0) : pTransform;
			forward = dirTransform.forward;
		}

		Vector3 position = origin + forward * 1.0f;
		int obstacleMask = LayerMask.GetMask("Ground", "Object");
		if (obstacleMask != 0 && Physics.Raycast(origin, forward, out RaycastHit hit, 1.15f, obstacleMask, QueryTriggerInteraction.Ignore))
		{
			position = hit.point - forward * 0.3f + Vector3.up * 0.25f;
		}
		position = EnsureAboveGround(position, 0.55f);

		GameObject gameObject = Object.Instantiate(dropItem, position, Quaternion.identity);
		InventoryItem inventoryItem = ScriptableObject.CreateInstance<InventoryItem>();
		inventoryItem.Copy(allItems[itemId], amount);
		Item component = gameObject.GetComponent<Item>();
		component.item = inventoryItem;
		component.UpdateMesh();
		EnsureSafeBoxCollider(gameObject);

		Vector3 normalized = (forward + Vector3.up * 0.3f).normalized;
		gameObject.transform.position = position;
		Rigidbody rb = gameObject.GetComponent<Rigidbody>();
		if (rb != null)
		{
			rb.position = position;
			rb.linearVelocity = Vector3.zero;
			rb.angularVelocity = Vector3.zero;
			Physics.SyncTransforms();
			rb.AddForce(normalized * 7.5f, ForceMode.VelocityChange);
		}
		if (attatchDebug)
		{
			GameObject obj = Object.Instantiate(debug, gameObject.transform);
			obj.GetComponent<DebugObject>().text = string.Concat(objectID);
			obj.transform.localPosition = Vector3.up * 1.25f;
		}
		component.objectID = objectID;
		list[objectID] = gameObject;
	}

	public void DropItemAtPosition(int itemId, int amount, Vector3 pos, int objectID)
	{
		if (dropItem == null || allItems == null || !allItems.ContainsKey(itemId) || allItems[itemId] == null)
		{
			Debug.LogWarning($"[ItemManager] Missing itemId {itemId} or dropItem prefab in allItems, cannot drop.");
			return;
		}
		pos = EnsureAboveGround(pos, 0.65f);
		GameObject gameObject = Object.Instantiate(dropItem, pos, Quaternion.identity);
		InventoryItem inventoryItem = ScriptableObject.CreateInstance<InventoryItem>();
		inventoryItem.Copy(allItems[itemId], amount);
		Item component = gameObject.GetComponent<Item>();
		component.item = inventoryItem;
		component.UpdateMesh();
		EnsureSafeBoxCollider(gameObject);
		gameObject.transform.position = pos;
		Rigidbody rb = gameObject.GetComponent<Rigidbody>();
		if (rb != null)
		{
			rb.position = pos;
			rb.linearVelocity = Vector3.zero;
			rb.angularVelocity = Vector3.zero;
			Physics.SyncTransforms();
			Vector3 popVel = new Vector3(Random.Range(-1.5f, 1.5f), 3.4f, Random.Range(-1.5f, 1.5f));
			rb.AddForce(popVel, ForceMode.VelocityChange);
		}
		if (attatchDebug)
		{
			GameObject obj = Object.Instantiate(debug, gameObject.transform);
			obj.GetComponent<DebugObject>().text = string.Concat(objectID);
			obj.transform.localPosition = Vector3.up * 1.25f;
		}
		component.objectID = objectID;
		list[objectID] = gameObject;
	}

	public void DropResource(int fromClient, int dropTableId, int droppedObjectID)
	{
		if (dropItem == null)
		{
			return;
		}
		GameObject gameObject = Object.Instantiate(dropItem, Vector3.zero, Quaternion.identity);
		InventoryItem item = ScriptableObject.CreateInstance<InventoryItem>();
		Item component = gameObject.GetComponent<Item>();
		component.item = item;
		component.UpdateMesh();
		EnsureSafeBoxCollider(gameObject);
		if (attatchDebug)
		{
			GameObject obj = Object.Instantiate(debug, gameObject.transform);
			obj.GetComponent<DebugObject>().text = string.Concat(droppedObjectID);
			obj.transform.localPosition = Vector3.up * 1.25f;
		}
		component.objectID = droppedObjectID;
		list[droppedObjectID] = gameObject;
	}

	public void DropPowerupAtPosition(int powerupId, Vector3 pos, int objectID)
	{
		if (dropItem == null || allPowerups == null || !allPowerups.ContainsKey(powerupId))
		{
			return;
		}
		pos = EnsureAboveGround(pos, 0.5f);
		GameObject gameObject = Object.Instantiate(dropItem, pos, Quaternion.identity);
		Powerup powerup = Object.Instantiate(allPowerups[powerupId]);
		Item component = gameObject.GetComponent<Item>();
		component.powerup = powerup;
		component.UpdateMesh();
		EnsureSafeBoxCollider(gameObject);
		gameObject.transform.position = pos;
		if (attatchDebug)
		{
			GameObject obj = Object.Instantiate(debug, gameObject.transform);
			obj.GetComponent<DebugObject>().text = string.Concat(objectID);
			obj.transform.localPosition = Vector3.up * 1.25f;
		}
		component.objectID = objectID;
		list[objectID] = gameObject;
	}

	public Powerup GetRandomPowerup(float whiteWeight, float blueWeight, float orangeWeight)
	{
		float num = whiteWeight + blueWeight + orangeWeight;
		float num2 = (float)random.NextDouble();
		if (num2 < whiteWeight / num)
		{
			return powerupsWhite[Random.Range(0, powerupsWhite.Length)];
		}
		if (num2 < (whiteWeight + blueWeight) / num)
		{
			return powerupsBlue[Random.Range(0, powerupsBlue.Length)];
		}
		return powerupsOrange[Random.Range(0, powerupsOrange.Length)];
	}

	public bool PickupItem(int objectID)
	{
		if (list != null && list.TryGetValue(objectID, out GameObject obj))
		{
			if (obj != null)
			{
				Object.Destroy(obj);
			}
			list.Remove(objectID);
		}
		return true;
	}
}
