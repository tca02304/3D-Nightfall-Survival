using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class ControlSetting : Setting, IPointerClickHandler
{
	public TextMeshProUGUI keyText;

	public KeyCode currentKey;

	private string actionName;

	private bool listenerBound;

	private void Awake()
	{
		EnsureKeyText();
		BindButton();
	}

	private void EnsureKeyText()
	{
		if (keyText != null)
		{
			return;
		}
		TextMeshProUGUI[] tmps = GetComponentsInChildren<TextMeshProUGUI>(true);
		if (tmps != null && tmps.Length > 0)
		{
			keyText = tmps[tmps.Length - 1];
		}
	}

	private void BindButton()
	{
		if (listenerBound)
		{
			return;
		}
		Button btn = GetComponentInChildren<Button>(true);
		if (btn != null)
		{
			bool hasPersistent = false;
			int count = btn.onClick.GetPersistentEventCount();
			for (int i = 0; i < count; i++)
			{
				if (btn.onClick.GetPersistentMethodName(i) == nameof(StartListening))
				{
					hasPersistent = true;
					break;
				}
			}
			if (!hasPersistent)
			{
				btn.onClick.AddListener(StartListening);
			}
			listenerBound = true;
			return;
		}

		// Ensure this object can receive pointer clicks if no Button component exists
		if (GetComponent<Graphic>() == null && GetComponentInChildren<Graphic>(true) == null)
		{
			Image img = gameObject.AddComponent<Image>();
			img.color = new Color(1f, 1f, 1f, 0f);
			img.raycastTarget = true;
		}
		listenerBound = true;
	}

	public void OnPointerClick(PointerEventData eventData)
	{
		if (GetComponentInChildren<Button>(true) == null)
		{
			StartListening();
		}
	}

	public void SetSetting(KeyCode k, string actionName)
	{
		EnsureKeyText();
		BindButton();
		currentKey = k;
		MonoBehaviour.print("key: " + k);
		this.actionName = actionName;
		UpdateSetting();
	}

	private void UpdateSetting()
	{
		EnsureKeyText();
		if (keyText != null)
		{
			keyText.text = currentKey.ToString() ?? "";
		}
	}

	public void SetKey(KeyCode k)
	{
		currentKey = k;
		base.onClick.Invoke();
		UpdateSetting();
	}

	public void StartListening()
	{
		if (KeyListener.Instance == null)
		{
			KeyListener existing = Object.FindFirstObjectByType<KeyListener>(FindObjectsInactive.Include);
			if (existing != null)
			{
				KeyListener.Instance = existing;
			}
			else
			{
				GameObject go = new GameObject("RuntimeKeyListener");
				KeyListener.Instance = go.AddComponent<KeyListener>();
			}
		}
		KeyListener.Instance.ListenForKey(this, actionName);
	}
}
