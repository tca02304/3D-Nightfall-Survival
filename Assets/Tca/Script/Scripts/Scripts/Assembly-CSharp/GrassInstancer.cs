using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class GrassInstancer : MonoBehaviour
{
	public Material grassMaterial;

	public float renderRadius = 115f;

	public float cellSize = 1.45f;

	public float minSlopeNormalY = 0.72f;

	public float minHeightAboveWater = 1.4f;

	public float maxGrassHeight = 120f;

	private Mesh grassMesh;

	private readonly List<Matrix4x4[]> batches = new List<Matrix4x4[]>();

	private readonly List<int> batchCounts = new List<int>();

	private readonly Dictionary<long, Matrix4x4?> cellCache = new Dictionary<long, Matrix4x4?>();

	private Vector3 lastRefreshPos = new Vector3(99999f, 0f, 99999f);

	private int groundMask;

	private float nextRetryTime;

	private Bounds boatBounds;

	private bool hasBoatBounds;

	private void Awake()
	{
		groundMask = LayerMask.GetMask("Ground");
		if (groundMask == 0)
		{
			groundMask = ~LayerMask.GetMask("Water");
		}
		grassMesh = BuildTuftMesh();
		if (grassMaterial == null)
		{
			Shader s = Shader.Find("Custom/URP/StylizedGrass");
			if (s != null)
			{
				grassMaterial = new Material(s) { enableInstancing = true };
			}
		}
		else
		{
			grassMaterial.enableInstancing = true;
		}
	}

	private void OnDestroy()
	{
		if (grassMesh != null)
		{
			Destroy(grassMesh);
		}
	}

	private void Update()
	{
		if (!CurrentSettings.grass || grassMesh == null || grassMaterial == null)
		{
			return;
		}
		Transform target = GetTargetTransform();
		if (target == null)
		{
			return;
		}
		Vector3 pos = target.position;
		float sqrDist = (new Vector2(pos.x, pos.z) - new Vector2(lastRefreshPos.x, lastRefreshPos.z)).sqrMagnitude;
		if (sqrDist >= 36f || (batches.Count == 0 && Time.time >= nextRetryTime))
		{
			RebuildVisibleBatches(pos);
			lastRefreshPos = pos;
			if (batches.Count == 0)
			{
				nextRetryTime = Time.time + 0.5f;
			}
		}
		for (int i = 0; i < batches.Count; i++)
		{
			Graphics.DrawMeshInstanced(grassMesh, 0, grassMaterial, batches[i], batchCounts[i], null, ShadowCastingMode.Off, false, 0);
		}
	}

	private Transform GetTargetTransform()
	{
		if (PlayerMovement.Instance != null)
		{
			return PlayerMovement.Instance.transform;
		}
		Camera cam = Camera.main;
		return cam != null ? cam.transform : null;
	}

	private void RebuildVisibleBatches(Vector3 center)
	{
		batches.Clear();
		batchCounts.Clear();

		float waterY = (World.Instance != null && World.Instance.water != null) ? World.Instance.water.position.y : 6.1f;
		CacheBoatBounds();
		int minX = Mathf.FloorToInt((center.x - renderRadius) / cellSize);
		int maxX = Mathf.CeilToInt((center.x + renderRadius) / cellSize);
		int minZ = Mathf.FloorToInt((center.z - renderRadius) / cellSize);
		int maxZ = Mathf.CeilToInt((center.z + renderRadius) / cellSize);
		float maxSqrRadius = renderRadius * renderRadius;

		Matrix4x4[] currentBatch = new Matrix4x4[1023];
		int count = 0;

		for (int gx = minX; gx <= maxX; gx++)
		{
			for (int gz = minZ; gz <= maxZ; gz++)
			{
				float wx = (gx + 0.5f) * cellSize;
				float wz = (gz + 0.5f) * cellSize;
				float dx = wx - center.x;
				float dz = wz - center.z;
				if (dx * dx + dz * dz > maxSqrRadius)
				{
					continue;
				}
				long key = ((long)gx << 32) ^ (uint)gz;
				if (!cellCache.TryGetValue(key, out Matrix4x4? cached))
				{
					cached = SampleGrassMatrix(gx, gz, waterY);
					if (cellCache.Count < 120000)
					{
						cellCache[key] = cached;
					}
				}
				if (!cached.HasValue)
				{
					continue;
				}
				currentBatch[count++] = cached.Value;
				if (count == 1023)
				{
					batches.Add(currentBatch);
					batchCounts.Add(count);
					currentBatch = new Matrix4x4[1023];
					count = 0;
				}
			}
		}

		if (count > 0)
		{
			batches.Add(currentBatch);
			batchCounts.Add(count);
		}
	}

	private Matrix4x4? SampleGrassMatrix(int gx, int gz, float waterY)
	{
		float h1 = Hash(gx, gz, 17);
		if (h1 < 0.05f)
		{
			return null;
		}
		float h2 = Hash(gx, gz, 53);
		float h3 = Hash(gx, gz, 97);
		float ox = (h1 - 0.5f) * cellSize * 0.9f;
		float oz = (h2 - 0.5f) * cellSize * 0.9f;
		Vector3 origin = new Vector3((gx + 0.5f) * cellSize + ox, 150f, (gz + 0.5f) * cellSize + oz);

		if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 300f, groundMask))
		{
			return null;
		}
		if (!hit.collider.CompareTag("Terrain")
			|| hit.collider.GetComponentInParent<Cave>() != null
			|| hit.collider.GetComponentInParent<Boat>() != null
			|| hit.collider.GetComponentInParent<BuildInfo>() != null
			|| hit.collider.name.Contains("Cave")
			|| hit.collider.name.Contains("Boat"))
		{
			return null;
		}
		if (IsInsideBoatArea(hit.point))
		{
			return null;
		}
		if (hit.normal.y < minSlopeNormalY)
		{
			return null;
		}
		if (hit.point.y < waterY + minHeightAboveWater || hit.point.y > maxGrassHeight)
		{
			return null;
		}

		Quaternion rot = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, h3 * 360f, 0f);
		float scaleXZ = Mathf.Lerp(0.9f, 1.35f, h2);
		float scaleY = Mathf.Lerp(0.75f, 1.35f, h1);
		Vector3 pos = hit.point - Vector3.up * 0.05f;
		return Matrix4x4.TRS(pos, rot, new Vector3(scaleXZ, scaleY, scaleXZ));
	}

	private void CacheBoatBounds()
	{
		if (hasBoatBounds || Boat.Instance == null)
		{
			return;
		}
		Collider[] cols = Boat.Instance.GetComponentsInChildren<Collider>(includeInactive: true);
		bool initialized = false;
		Bounds b = default;
		for (int i = 0; i < cols.Length; i++)
		{
			if (cols[i] == null || cols[i].isTrigger)
			{
				continue;
			}
			if (!initialized)
			{
				b = cols[i].bounds;
				initialized = true;
			}
			else
			{
				b.Encapsulate(cols[i].bounds);
			}
		}
		if (initialized)
		{
			b.Expand(new Vector3(3f, 20f, 3f));
			boatBounds = b;
			hasBoatBounds = true;
		}
	}

	private bool IsInsideBoatArea(Vector3 point)
	{
		if (!hasBoatBounds)
		{
			return false;
		}
		return point.x >= boatBounds.min.x && point.x <= boatBounds.max.x
			&& point.z >= boatBounds.min.z && point.z <= boatBounds.max.z;
	}

	private static float Hash(int x, int z, int seed)
	{
		unchecked
		{
			int h = x * 374761393 + z * 668265263 + seed * 1442695041;
			h = (h ^ (h >> 13)) * 1274126177;
			h ^= h >> 16;
			return (h & 0x7FFFFFFF) / (float)int.MaxValue;
		}
	}

	private static Mesh BuildTuftMesh()
	{
		Mesh mesh = new Mesh { name = "ProceduralGrassCluster" };
		List<Vector3> verts = new List<Vector3>();
		List<Vector2> uvs = new List<Vector2>();
		List<int> tris = new List<int>();

		// 9 sharp triangular blades spread in a wider dense cluster
		for (int b = 0; b < 9; b++)
		{
			float offsetAngle = b * 40f * Mathf.Deg2Rad;
			float offsetDist = (b == 0) ? 0f : (0.28f + (b % 3) * 0.18f);
			Vector3 center = new Vector3(Mathf.Cos(offsetAngle) * offsetDist, 0f, Mathf.Sin(offsetAngle) * offsetDist);

			float bladeAngle = (b * 53f + 15f) * Mathf.Deg2Rad;
			float c = Mathf.Cos(bladeAngle);
			float s = Mathf.Sin(bladeAngle);
			float halfW = 0.22f;
			float height = 0.65f + (b % 3) * 0.15f;
			float lean = 0.18f;

			int baseIdx = verts.Count;
			verts.Add(center + new Vector3(-halfW * c, 0f, -halfW * s));
			verts.Add(center + new Vector3(halfW * c, 0f, halfW * s));
			verts.Add(center + new Vector3(lean * s, height, -lean * c));

			uvs.Add(new Vector2(0f, 0f));
			uvs.Add(new Vector2(1f, 0f));
			uvs.Add(new Vector2(0.5f, 1f));

			tris.Add(baseIdx);
			tris.Add(baseIdx + 2);
			tris.Add(baseIdx + 1);
		}

		mesh.SetVertices(verts);
		mesh.SetUVs(0, uvs);
		mesh.SetTriangles(tris, 0);
		mesh.RecalculateNormals();
		mesh.RecalculateBounds();
		return mesh;
	}
}
