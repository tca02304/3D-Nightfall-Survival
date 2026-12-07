using UnityEngine;

[CreateAssetMenu]
public class Powerup : ScriptableObject
{
	public enum PowerTier
	{
		White = 0,
		Blue = 1,
		Orange = 2
	}

	public new string name;

	public string description;

	public int id;

	public PowerTier tier;

	public Mesh mesh;

	public Material material;

	public Sprite sprite;

	public Color GetOutlineColor()
	{
		switch (tier)
		{
		case PowerTier.White:
			return Color.white;
		case PowerTier.Blue:
			return new Color(0f, 0.78f, 1f, 1f);
		case PowerTier.Orange:
			return new Color(1f, 0.76f, 0f, 1f);
		default:
			return Color.white;
		}
	}

	public string GetColorName()
	{
		switch (tier)
		{
		case PowerTier.White:
			return "white";
		case PowerTier.Blue:
			return "#00C0FF";
		case PowerTier.Orange:
			return "orange";
		default:
			return "white";
		}
	}
}
