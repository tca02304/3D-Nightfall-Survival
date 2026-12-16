using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class InventoryStats : MonoBehaviour
{
	public TextMeshProUGUI text;

	public TextMeshProUGUI numbersText;

	private bool styled;

	private void OnEnable()
	{
		ApplyStyle();
		UpdateStats();
	}

	private void ApplyStyle()
	{
		if (styled)
		{
			return;
		}
		styled = true;
		if (text != null)
		{
			text.enableAutoSizing = false;
			text.fontSize = 18f;
			text.alignment = TextAlignmentOptions.TopLeft;
			text.textWrappingMode = TextWrappingModes.NoWrap;
			text.overflowMode = TextOverflowModes.Overflow;
			text.lineSpacing = 3f;
			text.margin = new Vector4(4f, 44f, 0f, 0f);
			LayoutElement le = text.GetComponent<LayoutElement>();
			if (le == null) le = text.gameObject.AddComponent<LayoutElement>();
			le.flexibleWidth = 2.2f;
			le.minWidth = 120f;
		}
		if (numbersText != null)
		{
			numbersText.enableAutoSizing = false;
			numbersText.fontSize = 18f;
			numbersText.alignment = TextAlignmentOptions.TopRight;
			numbersText.textWrappingMode = TextWrappingModes.NoWrap;
			numbersText.overflowMode = TextOverflowModes.Overflow;
			numbersText.lineSpacing = 3f;
			numbersText.margin = new Vector4(0f, 44f, 14f, 0f);
			LayoutElement le = numbersText.GetComponent<LayoutElement>();
			if (le == null) le = numbersText.gameObject.AddComponent<LayoutElement>();
			le.flexibleWidth = 1f;
			le.minWidth = 55f;
		}
	}

	private void UpdateStats()
	{
		if (PlayerStatus.Instance == null || PowerupInventory.Instance == null || Hotbar.Instance == null || PowerupCalculations.Instance == null)
		{
			return;
		}
		int maxHp = PlayerStatus.Instance.maxHp;
		int maxShield = PlayerStatus.Instance.maxShield;
		int num = (int)(100f * PlayerStatus.Instance.GetArmorRatio());
		int num2 = -100 + (int)(100f * PowerupInventory.Instance.GetStrengthMultiplier(null));
		float num3 = (int)(100f * PowerupInventory.Instance.GetCritChance());
		int num4 = -100 + (int)(100f * PowerupInventory.Instance.GetAttackSpeedMultiplier(null));
		int num5 = -100 + (int)(100f * PowerupInventory.Instance.GetSpeedMultiplier(null));
		int num6 = FindMaxHit();
		text.text = "HP\nShield\nArmor\nStrength\nCritical%\nAttack Speed\nSpeed\nMax Hit";
		numbersText.text = $"{maxHp}\n{maxShield}\n{num}\n{num2}\n{num3}%\n{num4}\n{num5}\n{num6}";
	}

	private int FindMaxHit()
	{
		int num = 0;
		InventoryItem currentItem = Hotbar.Instance.currentItem;
		num = ((currentItem == null) ? 1 : currentItem.attackDamage);
		return (int)((float)num * PowerupCalculations.Instance.GetMaxMultiplier().damageMultiplier);
	}
}
