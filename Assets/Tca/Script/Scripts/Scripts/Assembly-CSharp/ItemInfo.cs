using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ItemInfo : MonoBehaviour
{
	public TextMeshProUGUI text;

	public RawImage image;

	public float padding;

	private Vector3 defaultTextPos;

	public static ItemInfo Instance;

	private bool leftCorner;

	private void Awake()
	{
		Instance = this;
		if (text != null)
		{
			defaultTextPos = text.transform.localPosition;
			text.raycastTarget = false;
			text.color = Color.white;
			text.enableAutoSizing = false;
			text.fontSize = 18f;
		}
		if (image != null)
		{
			image.raycastTarget = false;
			image.color = new Color(0.08f, 0.09f, 0.12f, 0.92f);
		}
		padding = 14f;
		Canvas tooltipCanvas = GetComponent<Canvas>();
		if (tooltipCanvas == null)
		{
			tooltipCanvas = gameObject.AddComponent<Canvas>();
		}
		tooltipCanvas.overrideSorting = true;
		tooltipCanvas.sortingOrder = 500;
	}

	private void Update()
	{
		Vector3 offset = leftCorner ? new Vector3(-6f, 14f, 0f) : new Vector3(0f, 16f, 0f);
		base.transform.position = Input.mousePosition + offset;
		FitToText();
	}

	private void OnEnable()
	{
		SetText("");
	}

	public void FitToText()
	{
		if (text == null || image == null)
		{
			return;
		}
		if (string.IsNullOrEmpty(text.text))
		{
			image.rectTransform.sizeDelta = Vector2.zero;
			return;
		}
		text.ForceMeshUpdate();
		Vector2 preferred = text.GetPreferredValues(text.text, 200f, 0f);
		Vector2 sizeDelta = new Vector2(Mathf.Clamp(preferred.x + padding, 48f, 220f), preferred.y + padding * 0.7f);
		text.rectTransform.sizeDelta = new Vector2(sizeDelta.x - padding, sizeDelta.y - padding * 0.4f);
		if (leftCorner)
		{
			text.transform.localPosition = new Vector3(-sizeDelta.x * 0.5f, sizeDelta.y * 0.5f, 0f);
		}
		else
		{
			text.transform.localPosition = new Vector3(0f, sizeDelta.y * 0.5f, 0f);
		}
		image.rectTransform.sizeDelta = sizeDelta;
		image.rectTransform.localPosition = text.transform.localPosition;
	}

	public void SetText(string t, bool leftCorner = false)
	{
		transform.SetAsLastSibling();
		text.text = t;
		if (t == "")
		{
			Fade(0f);
		}
		else
		{
			Fade(1f);
		}
		FitToText();
		if (leftCorner)
		{
			this.leftCorner = true;
		}
		else
		{
			this.leftCorner = false;
		}
	}

	public void Fade(float opacity, float time = 0.2f)
	{
		text.CrossFadeAlpha(opacity, time, ignoreTimeScale: true);
		image.CrossFadeAlpha(opacity, time, ignoreTimeScale: true);
	}
}
