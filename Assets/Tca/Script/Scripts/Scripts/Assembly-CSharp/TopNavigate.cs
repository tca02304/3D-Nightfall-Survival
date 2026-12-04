using TMPro;
using UnityEngine;

public class TopNavigate : MonoBehaviour
{
	public GameObject[] settingMenus;

	public TextMeshProUGUI[] texts;

	public Color selectedColor;

	public Color idleColor;

	private void OnEnable()
	{
		Select(0);
	}

	public void Select(int selected)
	{
		if (settingMenus == null)
		{
			return;
		}
		for (int i = 0; i < settingMenus.Length; i++)
		{
			bool isSelected = i == selected;
			if (settingMenus[i] != null)
			{
				settingMenus[i].SetActive(value: isSelected);
			}
			if (texts != null && i < texts.Length && texts[i] != null)
			{
				texts[i].color = isSelected ? selectedColor : idleColor;
			}
		}
	}
}
