using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class KeyListener : MonoBehaviour
{
	public ControlSetting currentlyChanging;

	public TextMeshProUGUI alertText;

	public GameObject overlay;

	public static KeyListener Instance;

	private int openFrame = -1;

	private void Awake()
	{
		Instance = this;
		EnsureOverlayUI();
		if (overlay != null)
		{
			overlay.SetActive(value: false);
		}
	}

	private void EnsureOverlayUI()
	{
		if (overlay == null)
		{
			Canvas canvas = gameObject.GetComponent<Canvas>();
			if (canvas == null)
			{
				canvas = gameObject.AddComponent<Canvas>();
			}
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.sortingOrder = 600;
			if (gameObject.GetComponent<CanvasScaler>() == null)
			{
				CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
				scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
				scaler.referenceResolution = new Vector2(1920f, 1080f);
			}
			if (gameObject.GetComponent<GraphicRaycaster>() == null)
			{
				gameObject.AddComponent<GraphicRaycaster>();
			}

			overlay = new GameObject("KeyListenerOverlay");
			overlay.transform.SetParent(transform, false);
			RectTransform overlayRect = overlay.AddComponent<RectTransform>();
			overlayRect.anchorMin = Vector2.zero;
			overlayRect.anchorMax = Vector2.one;
			overlayRect.offsetMin = Vector2.zero;
			overlayRect.offsetMax = Vector2.zero;
			Image bg = overlay.AddComponent<Image>();
			bg.color = new Color(0f, 0f, 0f, 0.72f);

			GameObject panel = new GameObject("Panel");
			panel.transform.SetParent(overlay.transform, false);
			RectTransform panelRect = panel.AddComponent<RectTransform>();
			panelRect.anchorMin = new Vector2(0.5f, 0.5f);
			panelRect.anchorMax = new Vector2(0.5f, 0.5f);
			panelRect.sizeDelta = new Vector2(560f, 240f);
			Image panelImg = panel.AddComponent<Image>();
			panelImg.color = new Color(0.14f, 0.11f, 0.09f, 0.96f);
		}

		if (alertText == null && overlay != null)
		{
			alertText = overlay.GetComponentInChildren<TextMeshProUGUI>(true);
		}
		if (alertText == null && overlay != null)
		{
			GameObject textGo = new GameObject("AlertText");
			Transform parentTf = overlay.transform.childCount > 0 ? overlay.transform.GetChild(0) : overlay.transform;
			textGo.transform.SetParent(parentTf, false);
			RectTransform rt = textGo.AddComponent<RectTransform>();
			rt.anchorMin = Vector2.zero;
			rt.anchorMax = Vector2.one;
			rt.offsetMin = new Vector2(24f, 24f);
			rt.offsetMax = new Vector2(-24f, -24f);
			alertText = textGo.AddComponent<TextMeshProUGUI>();
			alertText.alignment = TextAlignmentOptions.Center;
			alertText.fontSize = 32f;
			alertText.color = Color.white;
		}
	}

	public void ListenForKey(ControlSetting listener, string actionName)
	{
		EnsureOverlayUI();
		if (overlay != null)
		{
			overlay.SetActive(value: true);
			if (!overlay.activeInHierarchy)
			{
				overlay = null;
				alertText = null;
				EnsureOverlayUI();
				overlay.SetActive(value: true);
			}
		}
		if (alertText != null)
		{
			alertText.text = "Press any key for\n\"" + actionName + "\"\n\n<i><size=60%>...escape to go back";
		}
		currentlyChanging = listener;
		openFrame = Time.frameCount;
	}

	private void Update()
	{
		if (overlay == null || !overlay.activeInHierarchy || currentlyChanging == null)
		{
			return;
		}
		if (Time.frameCount <= openFrame)
		{
			return;
		}
		if (Input.GetKeyDown(KeyCode.Escape))
		{
			CloseListener();
			return;
		}
		foreach (KeyCode value in Enum.GetValues(typeof(KeyCode)))
		{
			if (value == KeyCode.None)
			{
				continue;
			}
			if (Input.GetKeyDown(value))
			{
				currentlyChanging.SetKey(value);
				CloseListener();
				break;
			}
		}
	}

	private void CloseListener()
	{
		if (overlay != null)
		{
			overlay.SetActive(value: false);
		}
		currentlyChanging = null;
		if (UiSfx.Instance != null)
		{
			UiSfx.Instance.PlayClick();
		}
	}
}
