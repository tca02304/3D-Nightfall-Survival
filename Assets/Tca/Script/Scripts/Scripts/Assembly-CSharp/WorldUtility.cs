public class WorldUtility
{
	public static TextureData.TerrainType WorldHeightToBiome(float height)
	{
		MapGenerator mg = MapGenerator.Instance != null ? MapGenerator.Instance : UnityEngine.Object.FindFirstObjectByType<MapGenerator>();
		if (mg == null || mg.terrainData == null || mg.textureData == null || mg.textureData.layers == null)
		{
			return TextureData.TerrainType.Grass;
		}
		float heightMultiplier = mg.terrainData.heightMultiplier;
		if (heightMultiplier == 0f)
		{
			return TextureData.TerrainType.Grass;
		}
		height /= heightMultiplier;
		TextureData.Layer[] layers = mg.textureData.layers;
		for (int num = layers.Length - 1; num > 0; num--)
		{
			if (height >= layers[num].startHeight)
			{
				return layers[num].type;
			}
		}
		return TextureData.TerrainType.Water;
	}
}
