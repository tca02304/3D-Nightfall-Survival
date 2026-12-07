using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ChatBox : MonoBehaviour
{
	public Image overlay;

	public TMP_InputField inputField;

	public TextMeshProUGUI messages;

	public Color localPlayer;

	public Color onlinePlayer;

	public Color deadPlayer;

	private Color console = Color.cyan;

	private int maxMsgLength = 120;

	private int maxChars = 800;

	private int purgeAmount = 400;

	public static ChatBox Instance;

	public TextAsset profanityList;

	private List<string> profanity;

	public string[] commands = new string[5] { "seed", "ping", "debug", "kill", "kick" };

	public bool typing { get; set; }

	private void Awake()
	{
		Instance = this;
		HideChat();
		profanity = new List<string>();
		if (profanityList != null)
		{
			string[] array = profanityList.text.Split('\n');
			foreach (string input in array)
			{
				profanity.Add(RemoveWhitespace(input));
			}
		}
	}

	public static string RemoveWhitespace(string input)
	{
		return new string((from c in input.ToCharArray()
			where !char.IsWhiteSpace(c)
			select c).ToArray());
	}

	public void AppendMessage(int fromUser, string message, string fromUsername)
	{
		string text = TrimMessage(message);
		string text2 = "\n";
		int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
		if (fromUser != -1)
		{
			string text3 = "<color=";
			bool isDead = GameManager.players != null && GameManager.players.ContainsKey(fromUser) && GameManager.players[fromUser].dead;
			text3 = ((fromUser == localId) ? (text3 + "#" + ColorUtility.ToHtmlStringRGB(localPlayer) + ">") : (!isDead ? (text3 + "#" + ColorUtility.ToHtmlStringRGB(onlinePlayer) + ">") : (text3 + "#" + ColorUtility.ToHtmlStringRGB(deadPlayer) + ">")));
			text2 += text3;
		}
		bool isVersus = GameManager.gameSettings != null && GameManager.gameSettings.gameMode == GameSettings.GameMode.Versus;
		bool senderDead = GameManager.players != null && GameManager.players.ContainsKey(fromUser) && GameManager.players[fromUser].dead;
		bool localDead = PlayerStatus.Instance != null && PlayerStatus.Instance.IsPlayerDead();
		if (!isVersus || fromUser == -1 || !senderDead || localDead)
		{
			if (fromUser != -1 || (fromUser == -1 && fromUsername != ""))
			{
				text2 = text2 + fromUsername + ": ";
			}
			text2 += text;
			messages.text += text2;
			int length = messages.text.Length;
			if (length > maxChars)
			{
				int startIndex = length - purgeAmount;
				messages.text = messages.text.Substring(startIndex);
			}
			ShowChat();
			if (!typing)
			{
				CancelInvoke("HideChat");
				Invoke("HideChat", 5f);
			}
		}
	}

	public new void SendMessage(string message)
	{
		typing = false;
		message = TrimMessage(message);
		if (message == "")
		{
			return;
		}
		if (message[0] == '/')
		{
			ChatCommand(message);
			return;
		}
		foreach (string item in profanity)
		{
			message = Regex.Replace(message, item, "muck");
		}
		int localId = LocalClient.instance != null ? LocalClient.instance.myId : 0;
		string senderName = (GameManager.players != null && GameManager.players.ContainsKey(localId) && GameManager.players[localId] != null) ? GameManager.players[localId].username : "Player";
		AppendMessage(0, message, senderName);
		ClientSend.SendChatMessage(message);
		ClearMessage();
	}

	private void ClearMessage()
	{
		inputField.text = "";
		inputField.interactable = false;
	}

	private void ChatCommand(string message)
	{
		if (message.Length <= 0)
		{
			return;
		}
		string text = message.Split(' ')[0].Substring(1);
		ClearMessage();
		string text2 = "#" + ColorUtility.ToHtmlStringRGB(console);
		switch (text)
		{
		case "seed":
		{
			int seed = GameManager.gameSettings.Seed;
			AppendMessage(-1, "<color=" + text2 + ">Seed: " + seed + " (copied to clipboard)<color=white>", "");
			GUIUtility.systemCopyBuffer = string.Concat(seed);
			break;
		}
		case "ping":
			AppendMessage(-1, "<color=" + text2 + ">pong<color=white>", "");
			break;
		case "debug":
			DebugNet.Instance.ToggleConsole();
			break;
		case "kill":
			PlayerStatus.Instance.Damage(0, 0, ignoreProtection: true);
			break;
		case "give":
			HandleGiveCommand(message, text2);
			break;
		case "kick":
		{
			int startIndex = message.IndexOf(" ", StringComparison.Ordinal) + 1;
			string username = message.Substring(startIndex);
			if (!GameManager.instance.KickPlayer(username))
			{
				AppendMessage(0, "Failed to kick player...", GameManager.players[LocalClient.instance.myId].username);
			}
			break;
		}
		}
	}

	private void HandleGiveCommand(string message, string consoleColor)
	{
		if (ItemManager.Instance == null || InventoryUI.Instance == null)
		{
			return;
		}
		string rest = message.Length > 5 ? message.Substring(5).Trim() : "";
		if (string.IsNullOrEmpty(rest))
		{
			AppendMessage(-1, "<color=" + consoleColor + ">Dung: /give <ten vat pham | id> [so luong]<color=white>", "");
			return;
		}
		int amount = 1;
		string query = rest;
		int lastSpace = rest.LastIndexOf(' ');
		if (lastSpace > 0 && int.TryParse(rest.Substring(lastSpace + 1), out int parsedAmount))
		{
			amount = Mathf.Max(1, parsedAmount);
			query = rest.Substring(0, lastSpace).Trim();
		}
		InventoryItem found = null;
		if (int.TryParse(query, out int itemId) && ItemManager.Instance.allItems.TryGetValue(itemId, out InventoryItem byId))
		{
			found = byId;
		}
		else
		{
			foreach (InventoryItem candidate in ItemManager.Instance.allItems.Values)
			{
				if (candidate != null && (string.Equals(candidate.name, query, StringComparison.OrdinalIgnoreCase) || candidate.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
				{
					found = candidate;
					if (string.Equals(candidate.name, query, StringComparison.OrdinalIgnoreCase))
					{
						break;
					}
				}
			}
		}
		if (found == null)
		{
			AppendMessage(-1, "<color=" + consoleColor + ">Khong tim thay vat pham: " + query + "<color=white>", "");
			return;
		}
		InventoryItem copy = ScriptableObject.CreateInstance<InventoryItem>();
		copy.Copy(found, found.stackable ? Mathf.Min(amount, found.max) : 1);
		InventoryUI.Instance.AddItemToInventory(copy);
		if (Hotbar.Instance != null)
		{
			Hotbar.Instance.UpdateHotbar();
		}
		AppendMessage(-1, "<color=" + consoleColor + ">Da them " + copy.amount + "x " + found.name + " (id " + found.id + ")<color=white>", "");
	}

	private string TrimMessage(string message)
	{
		if (string.IsNullOrEmpty(message))
		{
			return "";
		}
		return message.Substring(0, Mathf.Min(message.Length, maxMsgLength));
	}

	private void UserInput()
	{
		if (inputField == null)
		{
			return;
		}
		if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
		{
			if (typing)
			{
				SendMessage(inputField.text);
			}
			else
			{
				inputField.gameObject.SetActive(value: true);
				ShowChat();
				inputField.interactable = true;
				inputField.Select();
				inputField.ActivateInputField();
				typing = true;
			}
		}
		if (typing && !inputField.isFocused)
		{
			inputField.Select();
			inputField.ActivateInputField();
		}
		if (Input.GetKeyDown(KeyCode.Escape) && typing)
		{
			ClearMessage();
			typing = false;
			CancelInvoke("HideChat");
			Invoke("HideChat", 5f);
		}
	}

	private void Update()
	{
		UserInput();
	}

	private void HideChat()
	{
		if (!typing)
		{
			typing = false;
			if (overlay != null) overlay.CrossFadeAlpha(0f, 1f, ignoreTimeScale: true);
			if (messages != null) messages.CrossFadeAlpha(0f, 1f, ignoreTimeScale: true);
			if (inputField != null)
			{
				Image img = inputField.GetComponent<Image>();
				if (img != null) img.CrossFadeAlpha(0f, 1f, ignoreTimeScale: true);
				if (inputField.textComponent != null) inputField.textComponent.CrossFadeAlpha(0f, 1f, ignoreTimeScale: true);
				TextMeshProUGUI placeholder = inputField.placeholder as TextMeshProUGUI;
				if (placeholder != null) placeholder.CrossFadeAlpha(0f, 1f, ignoreTimeScale: true);
			}
		}
	}

	private void ShowChat()
	{
		if (overlay != null) overlay.CrossFadeAlpha(1f, 0.2f, ignoreTimeScale: true);
		if (messages != null) messages.CrossFadeAlpha(1f, 0.2f, ignoreTimeScale: true);
		if (inputField != null)
		{
			inputField.gameObject.SetActive(value: true);
			Image img = inputField.GetComponent<Image>();
			if (img != null) img.CrossFadeAlpha(0.8f, 0.2f, ignoreTimeScale: true);
			if (inputField.textComponent != null) inputField.textComponent.CrossFadeAlpha(1f, 0.2f, ignoreTimeScale: true);
			TextMeshProUGUI placeholder = inputField.placeholder as TextMeshProUGUI;
			if (placeholder != null) placeholder.CrossFadeAlpha(0.5f, 0.2f, ignoreTimeScale: true);
		}
	}
}
