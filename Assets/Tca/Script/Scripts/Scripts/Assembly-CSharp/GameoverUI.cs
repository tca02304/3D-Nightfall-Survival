using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class GameoverUI : MonoBehaviour
{
	public TextMeshProUGUI header;

	public TextMeshProUGUI nameText;

	public GameObject statPrefab;

	public List<StatPrefab> statPrefabs;

	public Transform statsParent;

	private int page;

	private void Awake()
	{
		HeaderText();
		InitStats();
		FillStats();
	}

	private void InitStats()
	{
		if (statPrefab == null || statsParent == null)
		{
			return;
		}
		if (statPrefabs == null)
		{
			statPrefabs = new List<StatPrefab>();
		}
		for (int i = 0; i < Player.allStats.Length; i++)
		{
			StatPrefab sp = Object.Instantiate(statPrefab, statsParent).GetComponent<StatPrefab>();
			if (sp != null)
			{
				statPrefabs.Add(sp);
			}
		}
	}

	private void FillStats()
	{
		if (GameManager.instance == null || GameManager.instance.stats == null || page < 0 || page >= GameManager.instance.stats.Length)
		{
			return;
		}
		Dictionary<string, int> obj = GameManager.instance.stats[page];
		if (obj == null)
		{
			return;
		}
		int num2 = 0;
		foreach (KeyValuePair<string, int> item in obj)
		{
			if (num2 == 0)
			{
				if (nameText != null)
				{
					nameText.text = (GameManager.players.TryGetValue(item.Value, out PlayerManager pm) && pm != null && pm.username != null) ? pm.username : "Player";
				}
			}
			else if (statPrefabs != null && num2 - 1 < statPrefabs.Count && statPrefabs[num2 - 1] != null)
			{
				statPrefabs[num2 - 1].SetStat(item);
			}
			num2++;
		}
	}

	public void FlipPage(int dir)
	{
		if ((dir >= 0 || page > 0) && (dir <= 0 || page < GameManager.instance.nStatsPlayers - 1))
		{
			page += dir;
			FillStats();
		}
	}

	private void HeaderText()
	{
		if (header == null || GameManager.instance == null)
		{
			return;
		}
		int winnerId = GameManager.instance.winnerId;
		switch (winnerId)
		{
		case -3:
			header.text = "Victory!";
			return;
		case -2:
			header.text = "Defeat..";
			return;
		case -1:
			header.text = "Draw...";
			return;
		}
		string username = (GameManager.players.TryGetValue(winnerId, out PlayerManager pm) && pm != null) ? pm.username : "Player";
		username = Truncate(username, 10);
		header.text = username + " won!";
	}

	public static string Truncate(string value, int maxLength)
	{
		if (string.IsNullOrEmpty(value))
		{
			return value;
		}
		if (value.Length > maxLength)
		{
			return value.Substring(0, maxLength);
		}
		return value;
	}
}
