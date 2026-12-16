using System;
using System.Collections.Generic;
using UnityEngine;

public class LootExtra : MonoBehaviour
{
	public static void CheckDrop(int fromClient, HitableResource hitable)
	{
		if (hitable == null || ItemManager.Instance == null)
		{
			return;
		}
		if (hitable.dropTable == null && hitable.dropItem == null)
		{
			return;
		}
		Vector3 pos = hitable.transform.position + Vector3.up * 0.8f;
		Collider componentInChildren = hitable.GetComponentInChildren<Collider>();
		if ((bool)componentInChildren)
		{
			pos = componentInChildren.bounds.center;
			pos.y = Mathf.Clamp(pos.y, hitable.transform.position.y + 0.5f, hitable.transform.position.y + 1.5f);
		}
		LootDrop dropTable = hitable.dropTable;
		List<InventoryItem> list = (dropTable != null && !dropTable.dropOne) ? dropTable.GetLoot() : new List<InventoryItem>();
		int[] playerPowerups = (Server.clients != null && Server.clients.ContainsKey(fromClient) && Server.clients[fromClient].player != null)
			? Server.clients[fromClient].player.powerups
			: null;
		float num = PowerupInventory.Instance != null ? PowerupInventory.Instance.GetLootMultiplier(playerPowerups) : 1f;
		if ((dropTable == null || dropTable.dropOne || list.Count == 0) && hitable.dropItem != null)
		{
			list = new List<InventoryItem>();
			InventoryItem inventoryItem = UnityEngine.Object.Instantiate(hitable.dropItem);
			inventoryItem.amount = hitable.amount > 0 ? hitable.amount : 1;
			if (dropTable != null && dropTable.dropOne)
			{
				num = 1f;
			}
			list.Add(inventoryItem);
		}
		foreach (InventoryItem item in list)
		{
			if (item == null) continue;
			int nextId = ItemManager.Instance.GetNextId();
			int id = ItemManager.Instance.ResolveOrRegisterItemId(item);
			int finalAmount = Mathf.Max(1, Mathf.RoundToInt((float)Mathf.Max(1, item.amount) * num));
			if (item.max > 0 && finalAmount > item.max)
			{
				finalAmount = item.max;
			}
			item.amount = finalAmount;
			float extY = item.mesh != null ? item.mesh.bounds.extents.y * 2f : 0.5f;
			pos += Vector3.up * Mathf.Max(0.35f, Mathf.Min(extY, 0.8f));
			ItemManager.Instance.DropItemAtPosition(id, item.amount, pos, nextId);
			if (Server.clients != null && LocalClient.instance != null && ClientSend.IsOnline())
			{
				ServerSend.DropItemAtPosition(id, item.amount, nextId, pos);
			}
		}
	}

	private static int ResolveItemId(InventoryItem item)
	{
		if (ItemManager.Instance == null || ItemManager.Instance.allItems == null)
		{
			return item.id;
		}
		var allItems = ItemManager.Instance.allItems;
		string itemName = item.name.Replace("(Clone)", "").Trim();
		if (allItems.ContainsKey(item.id) && allItems[item.id] != null && allItems[item.id].name == itemName)
		{
			return item.id;
		}
		foreach (var kvp in allItems)
		{
			if (kvp.Value != null && kvp.Value.name == itemName)
			{
				return kvp.Key;
			}
		}
		int newId = allItems.Count;
		while (allItems.ContainsKey(newId))
		{
			newId++;
		}
		item.id = newId;
		allItems.Add(newId, item);
		return newId;
	}

	public static void DropMobLoot(Transform dropTransform, LootDrop lootTable, int fromClient, float buffMultiplier)
	{
		if (lootTable == null || dropTransform == null)
		{
			return;
		}
		Vector3 pos = dropTransform.position;
		Collider component = dropTransform.GetComponent<Collider>();
		if ((bool)component)
		{
			pos = component.bounds.center;
		}
		List<InventoryItem> loot = lootTable.GetLoot();
		Player serverPlayer = (Server.clients != null && Server.clients.ContainsKey(fromClient)) ? Server.clients[fromClient].player : null;
		float lootMultiplier = PowerupInventory.Instance != null ? PowerupInventory.Instance.GetLootMultiplier(serverPlayer != null ? serverPlayer.powerups : null) : 1f;
		lootMultiplier *= buffMultiplier;
		foreach (InventoryItem item in loot)
		{
			if (item.rarity == InventoryItem.ItemRarity.Rare)
			{
				string username = serverPlayer != null ? serverPlayer.username : "Player";
				ServerSend.SendChatMessage(-1, "", "<color=orange>" + username + " received rare drop: <color=red>" + item.name);
			}
			int nextId = ItemManager.Instance.GetNextId();
			int id = ItemManager.Instance.ResolveOrRegisterItemId(item);
			int finalAmount = Mathf.Max(1, Mathf.RoundToInt((float)Mathf.Max(1, item.amount) * lootMultiplier));
			if (item.max > 0 && finalAmount > item.max)
			{
				finalAmount = item.max;
			}
			item.amount = finalAmount;
			float extY = item.mesh != null ? item.mesh.bounds.extents.y * 2f : 0.5f;
			pos += Vector3.up * Mathf.Max(0.35f, Mathf.Min(extY, 0.8f));
			ItemManager.Instance.DropItemAtPosition(id, item.amount, pos, nextId);
			if (Server.clients != null && LocalClient.instance != null && ClientSend.IsOnline())
			{
				ServerSend.DropItemAtPosition(id, item.amount, nextId, pos);
			}
			if (item.name == "Coin" && serverPlayer != null && serverPlayer.stats != null && serverPlayer.stats.ContainsKey("Gold collected"))
			{
				serverPlayer.stats["Gold collected"] += item.amount;
			}
		}
	}

	public static void BossLoot(Transform dropPos, Mob.BossType mobType)
	{
		if (dropPos == null || ItemManager.Instance == null)
		{
			return;
		}
		Powerup randomPowerup = ItemManager.Instance.GetRandomPowerup(0f, 0.8f, 0.2f);
		if (randomPowerup == null)
		{
			return;
		}
		int id = randomPowerup.id;
		Vector3 position = dropPos.position;
		int nextId = ItemManager.Instance.GetNextId();
		ItemManager.Instance.DropPowerupAtPosition(id, position, nextId);
		if (ClientSend.IsOnline())
		{
			ServerSend.DropPowerupAtPosition(id, nextId, dropPos.position);
		}
	}

	private static Vector3 RandomCircle(Vector3 center, float radius, float angle)
	{
		Vector3 vector = center;
		vector.x = center.x + radius * Mathf.Sin(angle * ((float)Math.PI / 180f));
		vector.z = center.z + radius * Mathf.Cos(angle * ((float)Math.PI / 180f));
		if (Physics.Raycast(vector + Vector3.up * 20f, Vector3.down, out var hitInfo, 50f, GameManager.instance.whatIsGround))
		{
			vector = hitInfo.point;
		}
		return vector + Vector3.up * 1.5f;
	}
}
