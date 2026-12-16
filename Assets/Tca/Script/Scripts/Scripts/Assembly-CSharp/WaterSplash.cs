using UnityEngine;

public class WaterSplash : MonoBehaviour
{
	public GameObject splashFx;

	private Rigidbody rb;

	private Vector3 lastPos;

	private void Awake()
	{
		InvokeRepeating("SlowUpdate", 0.15f, 0.15f);
	}

	private void SlowUpdate()
	{
		if (splashFx == null || World.Instance == null || World.Instance.water == null)
		{
			return;
		}
		float y = World.Instance.water.transform.position.y;
		Vector3 position = base.transform.position;
		if (lastPos.y < y)
		{
			if (position.y > y)
			{
				Vector3 forward = position - lastPos;
				Quaternion rot = forward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
				Object.Instantiate(splashFx, base.transform.position, rot);
			}
		}
		else if (position.y < y)
		{
			Vector3 forward2 = position - lastPos;
			Quaternion rot2 = forward2.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward2) : Quaternion.identity;
			Object.Instantiate(splashFx, base.transform.position, rot2);
		}
		lastPos = position;
	}
}
