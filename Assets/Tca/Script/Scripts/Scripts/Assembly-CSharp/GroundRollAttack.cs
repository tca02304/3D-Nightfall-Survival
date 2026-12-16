using UnityEngine;

public class GroundRollAttack : MonoBehaviour
{
	public Rigidbody rb;

	public float speed = 35f;

	public LayerMask whatIsGround;

	public Transform rollRock;

	public GameObject rollPrefab;

	public float maxLifetime = 8f;

	[HideInInspector]
	public Mob ownerMob;

	[HideInInspector]
	public bool hasOwner;

	private bool child;

	private Vector3 rollAxis;

	private float rollSpeed = 10f;

	private void Start()
	{
		if (rb == null)
		{
			rb = GetComponent<Rigidbody>();
		}
		if (whatIsGround.value == 0)
		{
			whatIsGround = LayerMask.GetMask("Ground");
		}
		if (rollRock == null && base.transform.childCount > 0)
		{
			rollRock = base.transform.GetChild(0);
		}
		Object.Destroy(base.gameObject, maxLifetime);

		Vector3 forward = base.transform.forward;
		forward.y = 0f;
		if (forward.sqrMagnitude < 0.001f)
		{
			forward = Vector3.forward;
		}
		forward.Normalize();
		if (rb != null)
		{
			rb.linearVelocity = forward * speed;
			rollAxis = Vector3.Cross(rb.linearVelocity, Vector3.up);
		}
		Collider col = GetComponent<Collider>();
		if (col != null)
		{
			col.enabled = true;
		}
		if (!child && rollPrefab != null)
		{
			int num = 2;
			int num2 = 25;
			EnemyProjectile parentProj = GetComponent<EnemyProjectile>();
			for (int i = 0; i < num; i++)
			{
				GameObject clone = Object.Instantiate(rollPrefab, base.transform.position, base.transform.rotation);
				Transform tr = clone.transform;
				GroundRollAttack gra = tr.GetComponent<GroundRollAttack>();
				if (gra != null)
				{
					gra.child = true;
					gra.ownerMob = ownerMob;
					gra.hasOwner = hasOwner;
				}
				EnemyProjectile cloneProj = tr.GetComponent<EnemyProjectile>();
				if (cloneProj != null && parentProj != null)
				{
					cloneProj.damage = parentProj.damage;
				}
				tr.eulerAngles = new Vector3(tr.eulerAngles.x, tr.eulerAngles.y + (float)(num2 * 2 * i) - (float)num2, tr.eulerAngles.z);
				Collider cloneCol = tr.GetComponent<Collider>();
				if (col != null && cloneCol != null)
				{
					Physics.IgnoreCollision(col, cloneCol);
				}
			}
		}
	}

	private void Update()
	{
		if (hasOwner && (ownerMob == null || !ownerMob.gameObject.activeInHierarchy))
		{
			StopAllAudio();
			Object.Destroy(base.gameObject);
			return;
		}
		KeepRockGrounded();
		SpinRock();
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

	private void KeepRockGrounded()
	{
		if (rb != null && Physics.Raycast(base.transform.position + Vector3.up * 50f, Vector3.down, out var hitInfo, 100f, whatIsGround))
		{
			Vector3 position = rb.position;
			position.y = hitInfo.point.y;
			rb.MovePosition(position);
		}
	}

	private void SpinRock()
	{
		if (rollRock != null)
		{
			rollRock.transform.Rotate(rollAxis * rollSpeed * Time.deltaTime);
		}
	}
}
