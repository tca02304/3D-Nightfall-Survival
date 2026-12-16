using System.IO;
using System.Xml.Serialization;
using UnityEngine;

public class SaveManager : MonoBehaviour
{
	public PlayerSave state;

	public static SaveManager Instance { get; set; }

	private void Awake()
	{
		if (Instance != null && Instance != this)
		{
			Object.Destroy(base.gameObject);
			return;
		}
		Instance = this;
		Load();
	}

	public void Save()
	{
		PlayerPrefs.SetString("save", Serialize(state));
		PlayerPrefs.Save();
	}

	public void Load()
	{
		if (PlayerPrefs.HasKey("save"))
		{
			try
			{
				state = Deserialize<PlayerSave>(PlayerPrefs.GetString("save"));
				if (state == null)
				{
					NewSave();
				}
			}
			catch (System.Exception ex)
			{
				Debug.LogWarning("[SaveManager] Corrupted save data, recreating default save: " + ex.Message);
				NewSave();
			}
		}
		else
		{
			NewSave();
		}
	}

	public void NewSave()
	{
		state = new PlayerSave();
		Save();
		MonoBehaviour.print("Creating new save file");
	}

	public string Serialize<T>(T toSerialize)
	{
		XmlSerializer xmlSerializer = new XmlSerializer(typeof(T));
		StringWriter stringWriter = new StringWriter();
		xmlSerializer.Serialize(stringWriter, toSerialize);
		return stringWriter.ToString();
	}

	public T Deserialize<T>(string toDeserialize)
	{
		XmlSerializer xmlSerializer = new XmlSerializer(typeof(T));
		StringReader textReader = new StringReader(toDeserialize);
		return (T)xmlSerializer.Deserialize(textReader);
	}
}
