using System.Collections.Generic;
using UnityEngine;

public class Chest : MonoBehaviour
{
	public InventoryItem[] cells;

	public int chestSize = 21;

	public bool inUse;

	public bool[] locked;

	private Animator animator;

	public int id { get; set; }

	private void Awake()
	{
		EnsureInitialized();
	}

	private void Start()
	{
		EnsureInitialized();
		animator = GetComponent<Animator>();
	}

	public void EnsureInitialized()
	{
		if (locked == null || locked.Length < chestSize)
		{
			locked = new bool[chestSize];
		}
		if (cells == null || cells.Length < chestSize)
		{
			cells = new InventoryItem[chestSize];
		}
	}

	public void Use(bool b)
	{
		if ((bool)animator)
		{
			animator.SetBool("Use", b);
		}
		if (b != inUse)
		{
			ChestSfx sfx = GetComponentInChildren<ChestSfx>();
			if (sfx != null)
			{
				if (b)
				{
					sfx.OpenChest();
				}
				else
				{
					sfx.CloseChest();
				}
			}
		}
		inUse = b;
	}

	public bool IsUsed()
	{
		return inUse;
	}

	public virtual void UpdateCraftables()
	{
	}

	public void InitChest(List<InventoryItem> items, ConsistentRandom rand)
	{
		cells = new InventoryItem[chestSize];
		locked = new bool[chestSize];
		List<int> list = new List<int>();
		for (int i = 0; i < chestSize; i++)
		{
			list.Add(i);
		}
		foreach (InventoryItem item in items)
		{
			if (list.Count == 0)
			{
				break;
			}
			int idx = rand.Next(0, list.Count);
			int slot = list[idx];
			list.RemoveAt(idx);
			cells[slot] = item;
		}
	}
}
