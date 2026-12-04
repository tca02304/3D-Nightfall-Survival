using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UiSettings : MonoBehaviour
{
	public GameObject settingButton;

	private TextMeshProUGUI[] texts;

	private Color selected = Color.white;

	private Color deselected = Color.gray;

	public int setting { get; private set; }

	public void AddSettings(int defaultValue, string[] enumNames)
	{
		setting = defaultValue;
		texts = new TextMeshProUGUI[enumNames.Length];
		for (int i = 0; i < enumNames.Length; i++)
		{
			int index = i;
			GameObject buttonObj = settingButton != null
				? Object.Instantiate(settingButton, base.transform)
				: CreateFallbackButton();
			Button component = buttonObj.GetComponent<Button>();
			if (component != null)
			{
				component.onClick.AddListener(() =>
				{
					UpdateSetting(index);
				});
			}
			texts[i] = buttonObj.GetComponentInChildren<TextMeshProUGUI>();
			if (texts[i] != null)
			{
				texts[i].text = enumNames[i];
			}
		}
		UpdateSelection();
	}

	private GameObject CreateFallbackButton()
	{
		GameObject btnObj = new GameObject("SettingButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
		btnObj.transform.SetParent(base.transform, worldPositionStays: false);

		Image img = btnObj.GetComponent<Image>();
		img.color = new Color(0f, 0f, 0f, 0.35f);

		LayoutElement layout = btnObj.GetComponent<LayoutElement>();
		layout.minWidth = 100f;
		layout.minHeight = 36f;
		layout.flexibleWidth = 1f;

		GameObject textObj = new GameObject("Text (TMP)", typeof(RectTransform), typeof(TextMeshProUGUI));
		textObj.transform.SetParent(btnObj.transform, worldPositionStays: false);

		RectTransform textRect = textObj.GetComponent<RectTransform>();
		textRect.anchorMin = Vector2.zero;
		textRect.anchorMax = Vector2.one;
		textRect.offsetMin = Vector2.zero;
		textRect.offsetMax = Vector2.zero;

		TextMeshProUGUI tmp = textObj.GetComponent<TextMeshProUGUI>();
		tmp.alignment = TextAlignmentOptions.Center;
		tmp.fontSize = 20f;
		tmp.color = Color.white;

		return btnObj;
	}

	private void UpdateSelection()
	{
		if (texts == null)
		{
			return;
		}
		for (int i = 0; i < texts.Length; i++)
		{
			if (texts[i] == null)
			{
				continue;
			}
			texts[i].color = (i == setting) ? selected : deselected;
		}
	}

	private void UpdateSetting(int i)
	{
		setting = i;
		UpdateSelection();
	}
}
