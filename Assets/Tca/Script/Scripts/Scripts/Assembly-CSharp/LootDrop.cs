using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu]
public class LootDrop : ScriptableObject
{
	[Serializable]
	public class LootItems
	{
		public InventoryItem item;

		public int amountMin;

		public int amountMax;

		public float dropChance;
	}

	[Header("Loot Table")]
	public LootItems[] loot;

	public bool dropOne;

	public int id { get; set; }

	public List<InventoryItem> GetLoot()
	{
		List<InventoryItem> list = new List<InventoryItem>();
		if (loot == null)
		{
			return list;
		}
		LootItems[] array = loot;
		foreach (LootItems lootItems in array)
		{
			if (lootItems == null || lootItems.item == null)
			{
				continue;
			}
			if (UnityEngine.Random.Range(0f, 1f) < lootItems.dropChance)
			{
				int amount = Mathf.Max(1, UnityEngine.Random.Range(lootItems.amountMin, lootItems.amountMax + 1));
				InventoryItem inventoryItem = ScriptableObject.CreateInstance<InventoryItem>();
				inventoryItem.Copy(lootItems.item, amount);
				list.Add(inventoryItem);
			}
		}
		return list;
	}

	public List<InventoryItem> GetLoot(ConsistentRandom rand)
	{
		List<InventoryItem> list = new List<InventoryItem>();
		if (loot == null)
		{
			return list;
		}
		LootItems[] array = loot;
		foreach (LootItems lootItems in array)
		{
			if (lootItems == null || lootItems.item == null)
			{
				continue;
			}
			if (rand.NextDouble() < (double)lootItems.dropChance)
			{
				int amount = Mathf.Max(1, UnityEngine.Random.Range(lootItems.amountMin, lootItems.amountMax + 1));
				InventoryItem inventoryItem = ScriptableObject.CreateInstance<InventoryItem>();
				inventoryItem.Copy(lootItems.item, amount);
				list.Add(inventoryItem);
			}
		}
		return list;
	}
}
