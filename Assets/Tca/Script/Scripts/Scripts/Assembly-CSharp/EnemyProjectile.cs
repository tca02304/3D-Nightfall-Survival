using UnityEngine;

public class EnemyProjectile : MonoBehaviour
{
	public GameObject hitFx;

	private bool done;

	public bool collideWithPlayerAndBuildOnly;

	public bool ignoreGround;

	public Transform spawnPos;

	public float hideFxDistance = 40f;

	public int damage { get; set; }

	private void Awake()
	{
		Invoke("DestroySelf", 10f);
	}

	public void DisableCollider(float time)
	{
		if ((bool)GetComponent<Collider>())
		{
			GetComponent<Collider>().enabled = false;
			Invoke("ActivateCollider", time);
		}
	}

	private void ActivateCollider()
	{
		GetComponent<Collider>().enabled = true;
	}

	private void OnCollisionEnter(Collision other)
	{
		int layer = other.gameObject.layer;
		if ((ignoreGround && other.collider.gameObject.layer == LayerMask.NameToLayer("Ground")) || (collideWithPlayerAndBuildOnly && layer != LayerMask.NameToLayer("Player") && layer != LayerMask.NameToLayer("Object")) || done)
		{
			return;
		}
		done = true;
		bool hitPlayer = layer == LayerMask.NameToLayer("Player") && other.gameObject.CompareTag("Local");
		if (LocalClient.serverOwner && layer == LayerMask.NameToLayer("Object"))
		{
			other.gameObject.CompareTag("Build");
		}
		StopAllAudio();
		Object.Destroy(base.gameObject);
		if (hitFx != null && PlayerMovement.Instance != null && PlayerMovement.Instance.playerCam != null && Vector3.Distance(base.transform.position, PlayerMovement.Instance.playerCam.position) < hideFxDistance)
		{
			GameObject gameObject = Object.Instantiate(hitFx, base.transform.position, Quaternion.LookRotation(other.GetContact(0).normal));
			gameObject.transform.rotation = Quaternion.LookRotation(other.GetContact(0).normal);
			ImpactDamage componentInChildren = gameObject.GetComponentInChildren<ImpactDamage>();
			if (componentInChildren != null)
			{
				componentInChildren.SetDamage(damage);
				componentInChildren.hitPlayer = hitPlayer;
			}
			if ((bool)spawnPos)
			{
				gameObject.transform.position = spawnPos.position;
			}
		}
	}

	private void DestroySelf()
	{
		StopAllAudio();
		Object.Destroy(base.gameObject);
	}

	private void OnDestroy()
	{
		StopAllAudio();
	}

	private void StopAllAudio()
	{
		AudioSource[] sources = GetComponentsInChildren<AudioSource>(includeInactive: true);
		for (int i = 0; i < sources.Length; i++)
		{
			if (sources[i] != null)
			{
				sources[i].Stop();
			}
		}
	}
}
