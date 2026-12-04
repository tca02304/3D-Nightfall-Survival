using JetBrains.Annotations;
using UnityEngine;

public class PowerupInventory : MonoBehaviour
{
	private int[] powerups;

	public GameObject powerupFx;

	public AudioClip goodPowerupSfx;

	private float juiceSpeed = 1f;

	public static PowerupInventory Instance;

	private int maxStacksPerDracula = 40;

	private void Awake()
	{
		Instance = this;
		EnsureInitialized();
	}

	private void Start()
	{
		EnsureInitialized();
	}

	private void EnsureInitialized()
	{
		if (powerups == null && ItemManager.Instance != null && ItemManager.Instance.allPowerups != null)
		{
			powerups = new int[ItemManager.Instance.allPowerups.Count];
		}
	}

	private int GetCount(int[] playerPowerups, string powerupName)
	{
		if (playerPowerups == null)
		{
			EnsureInitialized();
			playerPowerups = powerups;
		}
		if (playerPowerups == null || ItemManager.Instance == null || ItemManager.Instance.stringToPowerupId == null)
		{
			return 0;
		}
		if (!ItemManager.Instance.stringToPowerupId.TryGetValue(powerupName, out int id))
		{
			return 0;
		}
		if (id < 0 || id >= playerPowerups.Length)
		{
			return 0;
		}
		return playerPowerups[id];
	}

	public void AddPowerup(string name, int powerupId, int objectId)
	{
		EnsureInitialized();
		if (powerups == null || ItemManager.Instance == null || powerupId < 0 || powerupId >= powerups.Length)
		{
			return;
		}
		powerups[powerupId]++;
		if (UiEvents.Instance != null) UiEvents.Instance.AddPowerup(ItemManager.Instance.allPowerups[powerupId]);
		if (PlayerStatus.Instance != null) PlayerStatus.Instance.UpdateStats();
		if (PowerupUI.Instance != null) PowerupUI.Instance.AddPowerup(powerupId);
		string colorName = ItemManager.Instance.allPowerups[powerupId].GetColorName();
		string message = "Picked up <color=" + colorName + ">(" + name + ")<color=white>";
		if (ChatBox.Instance != null) ChatBox.Instance.SendMessage(message);
		if (ItemManager.Instance.list.ContainsKey(objectId) && ItemManager.Instance.list[objectId] != null && powerupFx != null)
		{
			Vector3 position = ItemManager.Instance.list[objectId].transform.position;
			ParticleSystem component = Object.Instantiate(powerupFx, position, Quaternion.identity).GetComponent<ParticleSystem>();
			ParticleSystem.MainModule main = component.main;
			main.startColor = ItemManager.Instance.allPowerups[powerupId].GetOutlineColor();
			if (ItemManager.Instance.allPowerups[powerupId].tier == Powerup.PowerTier.Orange)
			{
				component.gameObject.GetComponent<RandomSfx>().sounds = new AudioClip[1] { goodPowerupSfx };
				component.GetComponent<RandomSfx>().Randomize(0f);
			}
		}
		if (AchievementManager.Instance != null) AchievementManager.Instance.PickupPowerup(name);
	}

	public float GetDefenseMultiplier([CanBeNull] int[] playerPowerups)
	{
		return CumulativeDistribution(GetCount(playerPowerups, "Danis Milk"), 0.1f, 40f);
	}

	public static float CumulativeDistribution(int amount, float scaleSpeed, float maxValue)
	{
		float f = 2.71828f;
		return (1f - Mathf.Pow(f, (float)(-amount) * scaleSpeed)) * maxValue;
	}

	public float GetStrengthMultiplier([CanBeNull] int[] playerPowerups)
	{
		int num = GetCount(playerPowerups, "Dumbbell");
		float num2 = 0.1f;
		int num3 = GetCount(playerPowerups, "Berserk");
		float num4 = 0f;
		if (num3 > 0 && PlayerStatus.Instance != null && PlayerStatus.Instance.maxHp > 0)
		{
			num4 = ((float)PlayerStatus.Instance.maxHp - PlayerStatus.Instance.hp) / (float)PlayerStatus.Instance.maxHp;
		}
		MonoBehaviour.print("berserk multiplier: " + num4);
		return 1f + (float)num * num2 + (float)num3 * num4;
	}

	public int GetExtraDamage([CanBeNull] int[] playerPowerups)
	{
		return 0;
	}

	public float GetAttackSpeedMultiplier([CanBeNull] int[] playerPowerups)
	{
		float num = CumulativeDistribution(GetCount(playerPowerups, "Orange Juice"), 0.12f, 1f);
		float num2 = 1f;
		if (PlayerStatus.Instance != null && PlayerStatus.Instance.adrenalineBoost)
		{
			num2 = GetAdrenalineBoost(null);
		}
		return (1f + num) * num2 * juiceSpeed;
	}

	public float GetStaminaMultiplier([CanBeNull] int[] playerPowerups)
	{
		int num = GetCount(playerPowerups, "Peanut Butter");
		float num2 = 0.15f;
		float num3 = 1f;
		if (PlayerStatus.Instance != null && PlayerStatus.Instance.adrenalineBoost)
		{
			num3 = GetAdrenalineBoost(null);
		}
		return (1f + (float)num * num2) * num3;
	}

	public float GetHealingMultiplier([CanBeNull] int[] playerPowerups)
	{
		int num = GetCount(playerPowerups, "Broccoli");
		float num2 = 0.05f;
		return (float)num * num2;
	}

	public float GetResourceMultiplier([CanBeNull] int[] playerPowerups)
	{
		float num = 0f;
		if (GameManager.gameSettings != null && GameManager.gameSettings.gameMode == GameSettings.GameMode.Versus)
		{
			num = 1.75f;
		}
		int amount = GetCount(playerPowerups, "Checkered Shirt");
		return 1f + CumulativeDistribution(amount, 0.3f, 4f) + num;
	}

	public float GetLootMultiplier([CanBeNull] int[] playerPowerups)
	{
		int amount = GetCount(playerPowerups, "Piggybank");
		return 1f + CumulativeDistribution(amount, 0.15f, 1.25f);
	}

	public float GetSniperScopeMultiplier([CanBeNull] int[] playerPowerups)
	{
		int amount = GetCount(playerPowerups, "Sniper Scope");
		float num = CumulativeDistribution(amount, 0.14f, 0.15f);
		float result = CumulativeDistribution(amount, 0.25f, 50f);
		if (num > Random.Range(0f, 1f))
		{
			return result;
		}
		return 1f;
	}

	public float GetSniperScopeDamageMultiplier([CanBeNull] int[] playerPowerups)
	{
		float num = CumulativeDistribution(GetCount(playerPowerups, "Sniper Scope"), 0.3f, 70f);
		return 1f + num;
	}

	public float GetLightningMultiplier([CanBeNull] int[] playerPowerups)
	{
		int num = GetCount(playerPowerups, "Knuts Hammer");
		if (num <= 0)
		{
			return -1f;
		}
		float num2 = CumulativeDistribution(num, 0.12f, 0.4f);
		float num3 = CumulativeDistribution(num, 0.12f, 1f);
		if (num2 > Random.Range(0f, 1f))
		{
			return 2f + num3;
		}
		return -1f;
	}

	public int GetHpMultiplier([CanBeNull] int[] playerPowerups)
	{
		int num = GetCount(playerPowerups, "Red Pill");
		int num2 = 10;
		return num * num2;
	}

	public int GetHpIncreasePerKill([CanBeNull] int[] playerPowerups)
	{
		return GetCount(playerPowerups, "Dracula");
	}

	public int GetShield([CanBeNull] int[] playerPowerups)
	{
		int num = GetCount(playerPowerups, "Blue Pill");
		int num2 = 10;
		return num * num2;
	}

	public float GetHungerMultiplier([CanBeNull] int[] playerPowerups)
	{
		float num = CumulativeDistribution(GetCount(playerPowerups, "Spooo Bean"), 0.2f, 0.5f);
		return 1f - num;
	}

	public float GetJuiceMultiplier([CanBeNull] int[] playerPowerups)
	{
		float num = CumulativeDistribution(GetCount(playerPowerups, "Juice"), 0.3f, 1f);
		return 1f + num;
	}

	public float GetRobinMultiplier([CanBeNull] int[] playerPowerups)
	{
		float num = CumulativeDistribution(GetCount(playerPowerups, "Robin Hood Hat"), 0.06f, 2f);
		return 1f + num;
	}

	public float GetEnforcerMultiplier([CanBeNull] int[] playerPowerups, float speed = -1f)
	{
		int num = GetCount(playerPowerups, "Enforcer");
		if (num < 1)
		{
			return 1f;
		}
		float num2 = CumulativeDistribution(num, 0.4f, 2f);
		float num3 = PlayerMovement.Instance != null ? PlayerMovement.Instance.GetVelocity().magnitude / 20f : 0f;
		if (speed != -1f)
		{
			num3 = speed / 20f;
		}
		float num4 = num2 * num3;
		return 1f + num4;
	}

	public float GetSpeedMultiplier([CanBeNull] int[] playerPowerups)
	{
		float num = CumulativeDistribution(GetCount(playerPowerups, "Sneaker"), 0.08f, 1.75f);
		float num2 = 1f;
		if (PlayerStatus.Instance != null && PlayerStatus.Instance.adrenalineBoost)
		{
			num2 = GetAdrenalineBoost(null);
		}
		float speedArmor = PlayerStatus.Instance != null ? PlayerStatus.Instance.currentSpeedArmorMultiplier : 1f;
		return (1f + num) * num2 * speedArmor;
	}

	public float GetAdrenalineBoost([CanBeNull] int[] playerPowerups)
	{
		float num = CumulativeDistribution(GetCount(playerPowerups, "Adrenaline"), 1f, 2f);
		return 1f + num;
	}

	public int GetMaxHpAndShield(int[] playerPowerups = null)
	{
		return 100 + GetHpMultiplier(playerPowerups) + GetShield(playerPowerups);
	}

	public float GetCritChance(int[] playerPowerups = null)
	{
		float num = CumulativeDistribution(GetCount(playerPowerups, "Horseshoe"), 0.08f, 0.9f);
		return 0.1f + num;
	}

	public float GetJumpMultiplier(int[] playerPowerups = null)
	{
		float num = CumulativeDistribution(GetCount(playerPowerups, "Jetpack"), 0.075f, 2.5f);
		return 1f + num;
	}

	public int GetExtraJumps(int[] playerPowerups = null)
	{
		return GetCount(playerPowerups, "Janniks Frog");
	}

	public float GetFallWingsMultiplier(int[] playerPowerups = null)
	{
		int num = GetCount(playerPowerups, "Wings of Glory");
		if (num == 0)
		{
			return 1f;
		}
		float num2 = CumulativeDistribution(num, 0.45f, 2.5f);
		return 1f + num2;
	}

	public float GetKnockbackMultiplier(int[] playerPowerups = null)
	{
		if (CumulativeDistribution(GetCount(playerPowerups, "Bulldozer"), 0.15f, 1f) > Random.Range(0f, 1f))
		{
			return 1f;
		}
		return 0f;
	}

	public float GetLifestealMultiplier(int[] playerPowerups = null)
	{
		return CumulativeDistribution(GetCount(playerPowerups, "Crimson Dagger"), 0.1f, 0.5f);
	}

	public float GetDamageMultiplier()
	{
		return 1f;
	}

	public void StartJuice()
	{
		if (GetCount(null, "Juice") >= 1)
		{
			juiceSpeed = GetJuiceMultiplier(null);
			CancelInvoke("StopJuice");
			Invoke("StopJuice", 2f);
		}
	}

	private void StopJuice()
	{
		juiceSpeed = 1f;
	}

	public int GetAmount(string powerup)
	{
		return GetCount(null, powerup);
	}

	public int GetMaxDraculaStacks()
	{
		return GetCount(null, "Dracula") * maxStacksPerDracula;
	}
}
