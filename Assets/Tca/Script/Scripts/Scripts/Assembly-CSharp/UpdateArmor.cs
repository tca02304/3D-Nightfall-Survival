using UnityEngine;
using UnityEngine.EventSystems;

public class UpdateArmor : MonoBehaviour, IPointerDownHandler, IDropHandler, IEventSystemHandler
{
	private InventoryCell cell;

	private int lastItemId = -1;

	private void Awake()
	{
		cell = GetComponent<InventoryCell>();
		if (cell != null && cell.currentItem != null)
		{
			lastItemId = cell.currentItem.id;
		}
	}

	public void OnPointerDown(PointerEventData eventData)
	{
		SyncArmor(forcePlaySfx: true);
	}

	public void OnDrop(PointerEventData eventData)
	{
		SyncArmor(forcePlaySfx: true);
	}

	private void LateUpdate()
	{
		SyncArmor(forcePlaySfx: false);
	}

	private void SyncArmor(bool forcePlaySfx)
	{
		if (cell == null)
		{
			return;
		}
		int itemId = cell.currentItem != null ? cell.currentItem.id : -1;
		if (itemId != lastItemId)
		{
			lastItemId = itemId;
			if (PlayerStatus.Instance != null)
			{
				PlayerStatus.Instance.UpdateArmor(base.transform.GetSiblingIndex(), itemId);
			}
			if (UiSfx.Instance != null)
			{
				UiSfx.Instance.PlayArmor();
			}
		}
		else if (forcePlaySfx && itemId >= 0 && UiSfx.Instance != null)
		{
			UiSfx.Instance.PlayArmor();
		}
	}
}
