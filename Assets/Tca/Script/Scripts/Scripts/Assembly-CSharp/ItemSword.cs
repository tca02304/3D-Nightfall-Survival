using UnityEngine;

/// <summary>
/// Shared component for sword items (e.g. Sword_Steel, Sword_Gold, etc.).
/// Syncs the sword mesh/material from its InventoryItem and allows the player
/// to pick up, equip, and swing it via UseInventory/HitBox.
/// </summary>
public class ItemSword : MonoBehaviour, Interactable, SharedObject
{
	[Header("Sword Configuration")]
	public InventoryItem swordItem;

	public int amount = 1;

	public bool autoEquipOnPickup = true;

	private int id = -1;

	private bool pickedUp;

	private void Awake()
	{
		ApplySwordVisuals();
	}

	private void OnValidate()
	{
		ApplySwordVisuals();
	}

	/// <summary>
	/// Applies the mesh and material from swordItem to this object's MeshFilter/MeshRenderer.
	/// </summary>
	public void ApplySwordVisuals()
	{
		if (swordItem == null)
		{
			return;
		}
		MeshFilter mf = GetComponent<MeshFilter>();
		if (mf != null && swordItem.mesh != null)
		{
			mf.sharedMesh = swordItem.mesh;
		}
		MeshRenderer mr = GetComponent<MeshRenderer>();
		if (mr != null && swordItem.material != null)
		{
			mr.sharedMaterial = swordItem.material;
		}
	}

	public void Interact()
	{
		if (pickedUp || swordItem == null)
		{
			return;
		}
		pickedUp = true;
		if (id != -1 && ResourceManager.Instance != null && ResourceManager.Instance.list.ContainsKey(id))
		{
			ClientSend.PickupInteract(id);
			return;
		}
		LocalExecute();
		AllExecute();
	}

	public void LocalExecute()
	{
		GrantToPlayer();
	}

	public void AllExecute()
	{
		RemoveObject();
	}

	public void ServerExecute(int fromClient)
	{
	}

	public void RemoveObject()
	{
		if (id != -1 && ResourceManager.Instance != null)
		{
			ResourceManager.Instance.RemoveInteractItem(id);
		}
		if (gameObject != null)
		{
			Destroy(gameObject);
		}
	}

	public string GetName()
	{
		string displayName = swordItem != null ? swordItem.name : "Sword";
		return displayName + "\n<size=50%>(Press \"" + InputManager.interact + "\" to pickup)";
	}

	public bool IsStarted()
	{
		return pickedUp;
	}

	public void SetId(int id)
	{
		this.id = id;
	}

	public int GetId()
	{
		return id;
	}

	/// <summary>
	/// Adds this sword to the player's inventory/hotbar and equips it if requested.
	/// </summary>
	public bool GrantToPlayer()
	{
		if (swordItem == null || InventoryUI.Instance == null)
		{
			return false;
		}
		InventoryItem instanceItem = ScriptableObject.CreateInstance<InventoryItem>();
		instanceItem.Copy(swordItem, Mathf.Max(1, amount));
		InventoryUI.Instance.AddItemToInventory(instanceItem);
		if (autoEquipOnPickup)
		{
			EquipSword();
		}
		return true;
	}

	/// <summary>
	/// Selects the matching sword slot in the hotbar (or equips it directly on UseInventory).
	/// </summary>
	public void EquipSword()
	{
		if (swordItem == null)
		{
			return;
		}
		if (Hotbar.Instance != null && Hotbar.Instance.EquipItemById(swordItem.id))
		{
			return;
		}
		if (UseInventory.Instance != null)
		{
			UseInventory.Instance.SetWeapon(swordItem);
		}
	}
}
