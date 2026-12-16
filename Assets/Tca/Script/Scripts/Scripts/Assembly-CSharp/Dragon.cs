using UnityEngine;

public class Dragon : MonoBehaviour
{
	public RandomSfx wingFlap;

	public GameObject roar;

	public static Dragon Instance;

	private void Awake()
	{
		Instance = this;
		base.transform.rotation = Quaternion.LookRotation(Vector3.up);
	}

	private void Start()
	{
		if (MusicController.Instance != null)
		{
			MusicController.Instance.FinalBoss();
		}
	}

	public void PlayWingFlap()
	{
		if (wingFlap != null)
		{
			wingFlap.Randomize(0f);
		}
	}

	private void OnDestroy()
	{
		if (!Application.isPlaying || GameManager.instance == null)
		{
			return;
		}
		Hitable hitable = GetComponent<Hitable>();
		if (hitable != null && hitable.hp > 0)
		{
			return;
		}
		Debug.Log("Dragon defeated - Victory!");
		if (roar != null)
		{
			Object.Instantiate(roar, base.transform.position, Quaternion.identity);
		}
		if (LocalClient.serverOwner || !ClientSend.IsOnline())
		{
			GameManager.instance.GameOver(-3, 8f);
			if (ClientSend.IsOnline())
			{
				ServerSend.GameOver(-3);
			}
		}
	}
}
