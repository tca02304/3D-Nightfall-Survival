using UnityEngine;

public static class TextureGenerator
{
	public static Texture2D textureFromColorMap(Color[] colorMap, int width, int height)
	{
		Texture2D texture2D = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false);
		texture2D.filterMode = FilterMode.Point;
		texture2D.wrapMode = TextureWrapMode.Clamp;
		texture2D.SetPixels(colorMap);
		texture2D.Apply();
		return texture2D;
	}

	public static Texture2D TextureFromHeightMap(float[,] heightMap)
	{
		int length = heightMap.GetLength(0);
		int length2 = heightMap.GetLength(1);
		Color[] array = new Color[length * length2];
		for (int i = 0; i < length2; i++)
		{
			for (int j = 0; j < length; j++)
			{
				array[i * length + j] = Color.Lerp(Color.black, Color.white, heightMap[j, i]);
			}
		}
		return textureFromColorMap(array, length, length2);
	}

	public static Texture2D ColorTextureFromHeightMap(float[,] heightMap, TextureData textureData)
	{
		TerrainData td = MapGenerator.Instance != null ? MapGenerator.Instance.terrainData : null;
		float waterLevel = 6.1f;
		if (World.Instance != null && World.Instance.water != null)
		{
			waterLevel = World.Instance.water.position.y;
		}
		float terrainBaseY = 0f;
		float terrainScaleY = 1f;
		float terrainScaleXZ = MapGenerator.worldScale;
		MapDisplay display = Object.FindFirstObjectByType<MapDisplay>();
		if (display != null && display.meshFilter != null)
		{
			terrainBaseY = display.meshFilter.transform.position.y;
			terrainScaleY = display.meshFilter.transform.lossyScale.y;
			terrainScaleXZ = Mathf.Abs(display.meshFilter.transform.lossyScale.x);
		}
		return ColorTextureFromTerrain(heightMap, td, textureData, waterLevel, terrainBaseY, terrainScaleY, terrainScaleXZ);
	}

	public static Texture2D ColorTextureFromTerrain(float[,] heightMap, TerrainData terrainData, TextureData textureData, float waterLevel, float terrainBaseY, float terrainScaleY, float terrainScaleXZ)
	{
		int width = heightMap.GetLength(0);
		int height = heightMap.GetLength(1);
		float[,] worldHeights = new float[width, height];

		for (int i = 0; i < height; i++)
		{
			for (int j = 0; j < width; j++)
			{
				float raw = heightMap[j, i];
				float y = raw * 100f;
				if (terrainData != null)
				{
					float curved = terrainData.heightCurve != null ? terrainData.heightCurve.Evaluate(raw) : raw;
					y = curved * terrainData.heightMultiplier;
				}
				worldHeights[j, i] = terrainBaseY + y * terrainScaleY;
			}
		}

		// Match StylizedTerrain.shader colors & thresholds so M map matches 3D world 1:1
		Color deepWater = new Color(0.06f, 0.30f, 0.58f, 1f);
		Color shallowWater = new Color(0.14f, 0.56f, 0.78f, 1f);
		Color sandColor = new Color(0.86f, 0.78f, 0.56f, 1f);
		Color grassLow = new Color(0.25f, 0.52f, 0.19f, 1f);
		Color grassHigh = new Color(0.36f, 0.62f, 0.23f, 1f);
		Color rockColor = new Color(0.45f, 0.46f, 0.48f, 1f);
		Color snowColor = new Color(0.85f, 0.88f, 0.90f, 1f);

		float step = Mathf.Max(terrainScaleXZ, 1f);
		Vector3 sunDir = new Vector3(-0.55f, 0.75f, 0.38f).normalized;

		Color[] pixels = new Color[width * height];
		for (int py = 0; py < height; py++)
		{
			int i = (height - 1) - py;
			int iPrev = Mathf.Max(0, i - 1);
			int iNext = Mathf.Min(height - 1, i + 1);
			for (int j = 0; j < width; j++)
			{
				int jPrev = Mathf.Max(0, j - 1);
				int jNext = Mathf.Min(width - 1, j + 1);

				float wy = worldHeights[j, i];
				Color c;

				if (wy <= waterLevel)
				{
					float depth = Mathf.Clamp01((waterLevel - wy) / 14f);
					c = Color.Lerp(shallowWater, deepWater, depth);
				}
				else
				{
					float hL = worldHeights[jPrev, i];
					float hR = worldHeights[jNext, i];
					float hU = worldHeights[j, iPrev];
					float hD = worldHeights[j, iNext];
					Vector3 normal = new Vector3((hL - hR) / (2f * step), 1f, (hD - hU) / (2f * step)).normalized;

					float aboveWater = wy - waterLevel;
					float grassT = Mathf.Clamp01((aboveWater - 0.85f) / 0.65f);
					float elevT = Mathf.Clamp01((wy - waterLevel) / 55f);
					Color grass = Color.Lerp(grassLow, grassHigh, elevT);
					c = Color.Lerp(sandColor, grass, grassT);

					// Steep slopes & high mountain peaks -> rock/snow
					float slopeRock = Mathf.Clamp01((0.76f - normal.y) / 0.14f);
					float heightRock = Mathf.Clamp01((wy - 85f) / 18f);
					float rockMask = Mathf.Max(slopeRock, heightRock);
					c = Color.Lerp(c, rockColor, rockMask);

					float snowMask = Mathf.Clamp01((wy - 115f) / 12f);
					c = Color.Lerp(c, snowColor, snowMask);

					// Subtle hillshading so hills/valleys match 3D topography
					float shade = Mathf.Lerp(0.76f, 1.12f, Mathf.Clamp01(Vector3.Dot(normal, sunDir) * 0.5f + 0.5f));
					c.r = Mathf.Clamp01(c.r * shade);
					c.g = Mathf.Clamp01(c.g * shade);
					c.b = Mathf.Clamp01(c.b * shade);
				}

				c.a = 1f;
				pixels[py * width + j] = c;
			}
		}

		Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false);
		tex.filterMode = FilterMode.Bilinear;
		tex.wrapMode = TextureWrapMode.Clamp;
		tex.SetPixels(pixels);
		tex.Apply();
		return tex;
	}

	public static Color GetColor(float height, TextureData textureData)
	{
		Color c = textureData.layers[0].tint;
		for (int num = textureData.layers.Length - 1; num >= 0; num--)
		{
			if (height - 0.1f > textureData.layers[num].startHeight)
			{
				c = textureData.layers[num].tint;
				break;
			}
		}
		c.a = 1f;
		return c;
	}
}
