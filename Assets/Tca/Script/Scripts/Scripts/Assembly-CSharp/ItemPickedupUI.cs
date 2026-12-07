using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ItemPickedupUI : MonoBehaviour
{
	public Image icon;

	public TextMeshProUGUI item;

	private HorizontalLayoutGroup layout;

	private float desiredPad;

	private float fadeStart = 6f;

	private float fadeTime = 1f;

	private float padLeft;

	private void Awake()
	{
		if (item == null)
		{
			item = GetComponentInChildren<TextMeshProUGUI>(includeInactive: true);
		}
		layout = GetComponent<HorizontalLayoutGroup>();
		if (layout != null)
		{
			desiredPad = layout.padding.left;
			layout.padding.left = -300;
			padLeft = layout.padding.left;
		}
		Invoke("StartFade", fadeStart);
	}

	private void StartFade()
	{
		if (icon != null) icon.CrossFadeAlpha(0f, fadeTime, ignoreTimeScale: true);
		if (item != null) item.CrossFadeAlpha(0f, fadeTime, ignoreTimeScale: true);
		Invoke("DestroySelf", fadeTime);
	}

	private void DestroySelf()
	{
		Object.Destroy(base.gameObject);
	}

	public void SetItem(InventoryItem i)
	{
		if (i == null)
		{
			return;
		}
		if (i.amount < 1)
		{
			if (icon != null) icon.sprite = null;
			if (item != null) item.text = "Inventory full";
		}
		else
		{
			if (icon != null) icon.sprite = i.sprite;
			if (item != null) item.text = $"{i.amount}x {i.name}";
		}
	}

	public void SetPowerup(Powerup i)
	{
		if (i == null)
		{
			return;
		}
		if (icon != null) icon.sprite = i.sprite;
		if (item != null) item.text = i.name + "\n<size=75%>" + i.description;
	}

	public void Update()
	{
		padLeft = Mathf.Lerp(padLeft, desiredPad, Time.deltaTime * 7f);
		RectOffset rectOffset = new RectOffset(layout.padding.left, layout.padding.right, layout.padding.top, layout.padding.bottom);
		rectOffset.left = (int)padLeft;
		layout.padding = rectOffset;
		layout.padding.left = (int)padLeft;
	}
}
