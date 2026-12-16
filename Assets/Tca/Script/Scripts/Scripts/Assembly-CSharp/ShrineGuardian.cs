using UnityEngine;

public class ShrineGuardian : MonoBehaviour, SharedObject, Interactable
{
	public Guardian.GuardianType type;

	private bool started;

	private int id;

	public MobType boss;

	public GameObject destroyShrineFx;

	public MeshRenderer gemRend;

	public Material[] gemMats;

	private void Start()
	{
		int matIdx = (int)type - 1;
		if (gemRend != null && gemMats != null && matIdx >= 0 && matIdx < gemMats.Length && gemMats[matIdx] != null)
		{
			gemRend.material = gemMats[matIdx];
		}
		if (Boat.Instance != null && Boat.Instance.guardians != null && !Boat.Instance.guardians.Contains(this))
		{
			Boat.Instance.guardians.Add(this);
		}
	}

	public void Interact()
	{
		if (!started)
		{
			ClientSend.Interact(id);
		}
	}

	public void LocalExecute()
	{
	}

	public void AllExecute()
	{
		started = true;
		if (destroyShrineFx != null)
		{
			Object.Instantiate(destroyShrineFx, base.transform.position, destroyShrineFx.transform.rotation);
		}
		Invoke("RemoveFromResources", 1.6f);
	}

	public void ServerExecute(int fromClient)
	{
		started = true;
		Invoke("SpawnBoss", 1.25f);
		string username = "Player";
		if (GameManager.players != null && GameManager.players.TryGetValue(fromClient, out PlayerManager pm) && pm != null && !string.IsNullOrEmpty(pm.username))
		{
			username = pm.username;
		}
		string bossName = boss != null ? boss.name : "Guardian";
		string msg = "<color=orange>" + username + " summoned <color=red>" + bossName;
		if (ClientSend.IsOnline())
		{
			ServerSend.SendChatMessage(-1, "", msg);
		}
		else if (ChatBox.Instance != null)
		{
			ChatBox.Instance.AppendMessage(-1, msg, "");
		}
	}

	private void SpawnBoss()
	{
		if (boss == null || MobSpawner.Instance == null || MobManager.Instance == null)
		{
			return;
		}
		int nextId = MobManager.Instance.GetNextId();
		int aliveCount = GameManager.instance != null ? Mathf.Max(1, GameManager.instance.GetPlayersAlive()) : 1;
		float bossMultiplier = 0.9f + 0.1f * (float)aliveCount;
		float multiplier = 1.5f;
		Vector3 position = base.transform.position;
		int groundMask = LayerMask.GetMask("Ground");
		if (groundMask != 0 && Physics.Raycast(position + Vector3.up * 10f, Vector3.down, out RaycastHit hit, 30f, groundMask, QueryTriggerInteraction.Ignore))
		{
			position = hit.point + Vector3.up * 0.2f;
		}
		int mobTypeId = MobSpawner.Instance.ResolveMobTypeId(boss);
		if (mobTypeId >= 0)
		{
			MobSpawner.Instance.ServerSpawnNewMob(nextId, mobTypeId, position, multiplier, bossMultiplier, Mob.BossType.BossShrine, (int)type);
		}
		else if (boss.mobPrefab != null)
		{
			MobSpawner.Instance.SpawnMobPrefab(position, boss.mobPrefab, nextId, multiplier, bossMultiplier, Mob.BossType.BossShrine, (int)type);
		}
	}

	private void RemoveFromResources()
	{
		ResourceManager.Instance.RemoveInteractItem(id);
		Object.Destroy(base.gameObject.transform.root.gameObject);
	}

	public void RemoveObject()
	{
		Object.Destroy(base.gameObject);
	}

	public string GetName()
	{
		return "Challenge " + boss.name;
	}

	public bool IsStarted()
	{
		return started;
	}

	public void SetId(int id)
	{
		this.id = id;
	}

	public int GetId()
	{
		return id;
	}
}
