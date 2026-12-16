using UnityEngine;

public class MobSpawner : MonoBehaviour
{
	public MobType[] mobsInspector;

	public MobType[] allMobs;

	public static MobSpawner Instance;

	private void Awake()
	{
		Instance = this;
		FillList();
	}

	private void FillList()
	{
		if (mobsInspector == null)
		{
			allMobs = new MobType[0];
			return;
		}
		allMobs = new MobType[mobsInspector.Length];
		for (int i = 0; i < mobsInspector.Length; i++)
		{
			allMobs[i] = mobsInspector[i];
			if (allMobs[i] != null)
			{
				allMobs[i].id = i;
			}
		}
	}

	public int ResolveMobTypeId(MobType mobType)
	{
		if (mobType == null || allMobs == null)
		{
			return -1;
		}
		if (mobType.id >= 0 && mobType.id < allMobs.Length && allMobs[mobType.id] == mobType)
		{
			return mobType.id;
		}
		for (int i = 0; i < allMobs.Length; i++)
		{
			if (allMobs[i] == mobType || (allMobs[i] != null && allMobs[i].name == mobType.name))
			{
				mobType.id = i;
				return i;
			}
		}
		return -1;
	}

	public void ServerSpawnNewMob(int mobId, int mobType, Vector3 pos, float multiplier, float bossMultiplier, Mob.BossType bossType = Mob.BossType.None, int guardianType = -1)
	{
		SpawnMob(pos, mobType, mobId, multiplier, bossMultiplier, bossType, guardianType);
		if (ClientSend.IsOnline())
		{
			ServerSend.MobSpawn(pos, mobType, mobId, multiplier, bossMultiplier, guardianType);
		}
	}

	public void SpawnMob(Vector3 pos, int mobType, int mobId, float multiplier, float bossMultiplier, Mob.BossType bossType = Mob.BossType.None, int guardianType = -1)
	{
		if (allMobs == null || mobType < 0 || mobType >= allMobs.Length || allMobs[mobType] == null || allMobs[mobType].mobPrefab == null)
		{
			Debug.LogWarning($"[MobSpawner] Invalid mobType {mobType}, cannot spawn.");
			return;
		}
		SpawnMobPrefab(pos, allMobs[mobType].mobPrefab, mobId, multiplier, bossMultiplier, bossType, guardianType);
	}

	public void SpawnMobPrefab(Vector3 pos, GameObject mobPrefab, int mobId, float multiplier, float bossMultiplier, Mob.BossType bossType = Mob.BossType.None, int guardianType = -1)
	{
		if (mobPrefab == null || MobManager.Instance == null)
		{
			return;
		}
		Mob component = Object.Instantiate(mobPrefab, pos, Quaternion.identity).GetComponent<Mob>();
		if (component == null)
		{
			return;
		}
		MobManager.Instance.AddMob(component, mobId);
		component.multiplier = multiplier;
		component.bossMultiplier = bossMultiplier;
		if (component.bossType != Mob.BossType.BossShrine || bossType != Mob.BossType.None)
		{
			component.bossType = bossType;
		}
		if (guardianType != -1)
		{
			Guardian guardian = component.GetComponent<Guardian>();
			if (guardian != null)
			{
				guardian.type = (Guardian.GuardianType)guardianType;
			}
		}
		MonoBehaviour.print("spawned new mob with id: " + mobId);
	}
}
