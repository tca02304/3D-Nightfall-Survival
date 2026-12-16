using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu]
public class WoodmanTrades : ScriptableObject
{
	[Serializable]
	public class Trade : IComparable
	{
		public InventoryItem item;

		public int price;

		public int amount;

		public int CompareTo(object obj)
		{
			Trade trade = obj as Trade;
			int idA = item != null ? item.id : int.MaxValue;
			int idB = (trade != null && trade.item != null) ? trade.item.id : int.MaxValue;
			return idA.CompareTo(idB);
		}
	}

	public Trade[] trades;

	public List<Trade> GetTrades(int min, int max, ConsistentRandom rand, float priceMultiplier = 1f)
	{
		List<Trade> list = new List<Trade>();
		List<Trade> list2 = new List<Trade>();
		if (trades == null || trades.Length == 0)
		{
			return list;
		}
		Trade[] array = trades;
		foreach (Trade tradeEntry in array)
		{
			if (tradeEntry != null && tradeEntry.item != null)
			{
				list2.Add(tradeEntry);
			}
		}
		int num = rand.Next(min, max);
		for (int j = 0; j < num && list2.Count > 0; j++)
		{
			Trade trade = list2[rand.Next(0, list2.Count)];
			Trade trade2 = new Trade();
			trade2.amount = trade.amount;
			trade2.item = trade.item;
			trade2.price = trade.price;
			trade2.price = (int)(priceMultiplier * (float)trade.price);
			list.Add(trade2);
			list2.Remove(trade);
		}
		list.Sort();
		return list;
	}
}
