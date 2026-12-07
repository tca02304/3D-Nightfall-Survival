using UnityEngine;

// Khi chạy thẳng scene GameAfterLobby (không qua Menu) sẽ không có =====DONTDESTROY=====,
// nên ItemManager.Instance == null -> khai thác không rơi đồ. Script này bật ItemManager dự phòng.
[DefaultExecutionOrder(-10000)]
public class OfflineManagersBootstrap : MonoBehaviour
{
	public GameObject fallbackItemManager;

	private void Awake()
	{
		if (fallbackItemManager == null)
		{
			return;
		}
		if (ItemManager.Instance != null)
		{
			Object.Destroy(fallbackItemManager);
			return;
		}
		fallbackItemManager.SetActive(true);
	}
}
