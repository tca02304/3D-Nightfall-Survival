using System.Collections.Generic;
using UnityEngine;

public class ResourceGenerator : MonoBehaviour
{
	public enum SpawnType
	{
		Static = 0,
		Pickup = 1
	}

	public DrawChunks drawChunks;

	public StructureSpawner.WeightedSpawn[] resourcePrefabs;

	private float totalWeight;

	public MapGenerator mapGenerator;

	public int density = 1;

	public float minSpawnDistance = 0f;

	public float spawnThreshold = 0.45f;

	public AnimationCurve noiseDistribution;

	public AnimationCurve heightDistribution;

	private struct SpawnRecord
	{
		public Vector3 pos;

		public float radius;

		public bool isTree;
	}

	private static readonly List<SpawnRecord> globalSpawns = new List<SpawnRecord>();

	public static void ClearSpawnRegistry()
	{
		globalSpawns.Clear();
	}

	public static void RegisterExclusionZone(Vector3 center, float radius)
	{
		globalSpawns.Add(new SpawnRecord
		{
			pos = center,
			radius = radius,
			isTree = false
		});
	}

	public List<GameObject>[] resources;

	private ConsistentRandom randomGen;

	public NoiseData noiseData;

	[Header("Variety")]
	public Vector3 randomRotation;

	public Vector2 randomScale;

	public int randPos = 12;

	private int totalResources;

	public int forceSeedOffset = -1;

	public float minSpawnHeight = 0.4f;

	public float maxSpawnHeight = 0.35f;

	public int width;

	public int height;

	public bool useFalloffMap = true;

	public int minSpawnAmount = 10;

	public SpawnType type;

	public float worldScale { get; set; } = 12f;

	public float topLeftX { get; private set; }

	public float topLeftZ { get; private set; }

	private void Start()
	{
		randomGen = new ConsistentRandom(GameManager.GetSeed());
		StructureSpawner.WeightedSpawn[] array = resourcePrefabs;
		foreach (StructureSpawner.WeightedSpawn weightedSpawn in array)
		{
			totalWeight += weightedSpawn.weight;
		}
		GenerateForest();
		if ((bool)ResourceManager.Instance)
		{
			ResourceManager.Instance.AddResources(resources);
		}
	}

	private void GenerateForest()
	{
		if (mapGenerator == null)
		{
			mapGenerator = MapGenerator.Instance;
		}
		if (mapGenerator == null || drawChunks == null)
		{
			return;
		}
		int num = 0;
		num = ((forceSeedOffset == -1) ? ResourceManager.GetNextGenOffset() : forceSeedOffset);
		float[,] array = mapGenerator.GeneratePerlinNoiseMap(GameManager.GetSeed());
		float[,] array2 = mapGenerator.GeneratePerlinNoiseMap(noiseData, GameManager.GetSeed() + num, useFalloffMap);
		width = array.GetLength(0);
		height = array.GetLength(1);
		topLeftX = (float)(width - 1) / -2f;
		topLeftZ = (float)(height - 1) / 2f;
		resources = new List<GameObject>[drawChunks.nChunks];
		for (int i = 0; i < resources.Length; i++)
		{
			resources[i] = new List<GameObject>();
		}
		int num2 = density;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int groundMask = LayerMask.GetMask("Ground");
		if (groundMask == 0)
		{
			groundMask = ~LayerMask.GetMask("Water");
		}
		float waterLevel = FindWaterLevel();
		bool isTree = IsTreeGenerator();
		float footprintRadius = isTree ? 4.2f : (type == SpawnType.Pickup ? 1.8f : 3.8f);
		while (num4 < minSpawnAmount && num5 < 100)
		{
			num5++;
			for (int j = 0; j < height; j += num2)
			{
				for (int k = 0; k < width; k += num2)
				{
					if (array[k, j] < minSpawnHeight || array[k, j] > maxSpawnHeight)
					{
						continue;
					}
					float num6 = array2[k, j];
					if (num6 < spawnThreshold)
					{
						continue;
					}
					num6 = (num6 - spawnThreshold) / (1f - spawnThreshold);
					float num7 = noiseDistribution.Evaluate((float)randomGen.NextDouble());
					num3++;
					if (!(num7 > 1f - num6))
					{
						continue;
					}
					Vector3 vector = new Vector3(topLeftX + (float)k, 100f, topLeftZ - (float)j) * worldScale;
					vector += new Vector3(randomGen.Next(-randPos, randPos), 0f, randomGen.Next(-randPos, randPos));
					if (Physics.Raycast(vector, Vector3.down, out var hitInfo, 1200f, groundMask))
					{
						if (hitInfo.collider.GetComponentInParent<Cave>() != null)
						{
							continue;
						}
						vector.y = hitInfo.point.y;
						if (vector.y <= waterLevel + 0.5f || WorldUtility.WorldHeightToBiome(vector.y) == TextureData.TerrainType.Water)
						{
							continue;
						}
						if (minSpawnDistance > 0f && IsTooClose(vector, minSpawnDistance))
						{
							continue;
						}
						if (IsOverlappingGlobal(vector, footprintRadius, isTree))
						{
							continue;
						}
						num4++;
						int num8 = drawChunks.FindChunk(k, j);
						if (num8 >= drawChunks.nChunks)
						{
							num8 = drawChunks.nChunks - 1;
						}
						GameObject spawned = SpawnTree(vector);
						if (spawned != null)
						{
							resources[num8].Add(spawned);
							globalSpawns.Add(new SpawnRecord
							{
								pos = vector,
								radius = footprintRadius,
								isTree = isTree
							});
						}
					}
				}
			}
		}
		totalResources = num4;
		drawChunks.InitChunks(resources);
		drawChunks.totalTrees = totalResources;
		if (IsOreGenerator())
		{
			Debug.Log($"[OreSpawn] {gameObject.name}: {totalResources} spawned (threshold={spawnThreshold}, density={density}, minAmount={minSpawnAmount})");
		}
	}

	private bool IsOreGenerator()
	{
		string n = gameObject.name;
		return n.Contains("Iron") || n.Contains("Coal") || n.Contains("Gold") || n.Contains("Mithril") || n.Contains("Adamantite") || n.Contains("Scanium") || n.Contains("Obamium");
	}

	private float FindWaterLevel()
	{
		float level = float.NegativeInfinity;
		int waterLayer = LayerMask.NameToLayer("Water");
		GameObject waterObj = GameObject.Find("Water");
		if (waterObj != null)
		{
			Renderer r = waterObj.GetComponent<Renderer>();
			level = r != null ? r.bounds.center.y : waterObj.transform.position.y;
		}
		if (waterLayer >= 0)
		{
			foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
			{
				if (r.gameObject.layer == waterLayer && r.bounds.size.x > 50f)
				{
					level = Mathf.Max(level, r.bounds.center.y);
				}
			}
		}
		return level;
	}

	private bool IsTreeGenerator()
	{
		string n = gameObject.name;
		return n.Contains("Tree") || n.Contains("Fir") || n.Contains("Birch") || n.Contains("Oak");
	}

	private static bool IsOverlappingGlobal(Vector3 pos, float radius, bool isTree)
	{
		for (int i = 0; i < globalSpawns.Count; i++)
		{
			SpawnRecord other = globalSpawns[i];
			float minDist = (isTree && other.isTree) ? 7.5f : (radius + other.radius);
			Vector3 diff = other.pos - pos;
			diff.y = 0f;
			if (diff.sqrMagnitude < minDist * minDist)
			{
				return true;
			}
		}
		return false;
	}

	private bool IsTooClose(Vector3 pos, float minDist)
	{
		float sqrMin = minDist * minDist;
		for (int i = 0; i < resources.Length; i++)
		{
			List<GameObject> list = resources[i];
			for (int j = 0; j < list.Count; j++)
			{
				GameObject go = list[j];
				if (go == null) continue;
				Vector3 diff = go.transform.position - pos;
				diff.y = 0f;
				if (diff.sqrMagnitude < sqrMin)
				{
					return true;
				}
			}
		}
		return false;
	}

	private GameObject SpawnTree(Vector3 pos)
	{
		GameObject prefab = FindObjectToSpawn(resourcePrefabs, totalWeight);
		if (prefab == null)
		{
			return null;
		}
		Quaternion rotation = Quaternion.Euler((float)(randomGen.NextDouble() - 0.5) * randomRotation.x * 2f, (float)(randomGen.NextDouble() - 0.5) * randomRotation.y * 2f, (float)(randomGen.NextDouble() - 0.5) * randomRotation.z * 2f);
		float num = (float)randomGen.NextDouble() * (randomScale.y - randomScale.x);
		Vector3 vector = Vector3.one * (randomScale.x + num);
		GameObject obj = Object.Instantiate(prefab, pos, rotation);
		obj.transform.localScale = vector;
		SharedObject sharedObj = obj.GetComponentInChildren<SharedObject>();
		if (sharedObj != null && ResourceManager.Instance != null)
		{
			sharedObj.SetId(ResourceManager.Instance.GetNextId());
		}
		HitableResource component = obj.GetComponent<HitableResource>();
		if ((bool)component)
		{
			component.SetDefaultScale(vector);
			component.PopIn();
		}
		obj.SetActive(value: false);
		return obj;
	}

	public GameObject FindObjectToSpawn(StructureSpawner.WeightedSpawn[] structurePrefabs, float totalWeight)
	{
		float num = (float)randomGen.NextDouble();
		float num2 = 0f;
		for (int i = 0; i < structurePrefabs.Length; i++)
		{
			num2 += structurePrefabs[i].weight;
			if (num < num2 / totalWeight)
			{
				return structurePrefabs[i].prefab;
			}
		}
		return structurePrefabs[0].prefab;
	}
}
