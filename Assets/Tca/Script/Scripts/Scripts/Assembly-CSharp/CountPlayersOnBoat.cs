using System.Collections.Generic;
using UnityEngine;

public class CountPlayersOnBoat : MonoBehaviour
{
	public List<PlayerManager> players;

	private void OnTriggerEnter(Collider other)
	{
		if (players == null)
		{
			players = new List<PlayerManager>();
		}
		GameObject gameObject = other.gameObject;
		if (gameObject.layer == LayerMask.NameToLayer("Player"))
		{
			PlayerManager component = gameObject.GetComponent<PlayerManager>();
			if ((bool)component && !players.Contains(component))
			{
				players.Add(component);
			}
		}
	}

	private void OnTriggerExit(Collider other)
	{
		if (players == null)
		{
			return;
		}
		GameObject gameObject = other.gameObject;
		if (gameObject.layer == LayerMask.NameToLayer("Player"))
		{
			PlayerManager component = gameObject.GetComponent<PlayerManager>();
			if ((bool)component)
			{
				players.Remove(component);
			}
		}
	}
}
