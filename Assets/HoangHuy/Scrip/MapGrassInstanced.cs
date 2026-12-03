using System;
using System.Collections.Generic;
using UnityEngine;

public class MapGrassPrefabPool : MonoBehaviour
{
    [Serializable]
    public class GrassPrefabVariant
    {
        public string name = "GrassPrefab";
        public GameObject prefab;
        [Range(0.1f, 10f)]
        public float minScale = 0.8f;
        [Range(0.1f, 10f)]
        public float maxScale = 1.4f;
    }

    [Header("Nguồn cỏ & Mục tiêu")]
    [SerializeField] private Terrain targetTerrain;
    [SerializeField] private Transform player;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private bool fallbackToMainCamera = true;
    [SerializeField] private List<GrassPrefabVariant> grassVariants = new List<GrassPrefabVariant>();

    [Header("Vùng rải & Mật độ")]
    [SerializeField] private bool useTerrainBounds = true;
    [SerializeField] private bool followTargetArea = false;
    [SerializeField] private Vector2 customAreaCenter = Vector2.zero;
    [SerializeField] private Vector2 customAreaSize = new Vector2(200f, 200f);
    [SerializeField] private float yOffset = 0f;
    [SerializeField, Min(50)] private int totalGrassPoints = 15000;
    [SerializeField] private int randomSeed = 12345;

    [Header("Tối ưu Prefab Pool theo khoảng cách")]
    [SerializeField, Min(5f)] private float drawDistance = 40f;
    [SerializeField, Min(50)] private int maxActivePrefabs = 600;
    [SerializeField, Range(0.05f, 1f)] private float updateInterval = 0.15f;
    [SerializeField] private Transform poolParent;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLog = true;

    private struct GrassPoint
    {
        public int variantIndex;
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 scale;
    }

    private readonly List<GrassPoint> _allPoints = new List<GrassPoint>();
    private readonly List<Queue<GameObject>> _inactivePools = new List<Queue<GameObject>>();
    private readonly List<GameObject> _activeInstances = new List<GameObject>();
    private readonly List<int> _activeInstanceVariantIndices = new List<int>();

    private Transform _activeTarget;
    private Transform _poolRoot;
    private Vector2 _lastFollowCenter;
    private bool _hasLastFollowCenter;
    private float _nextUpdateTime;

    private void Awake()
    {
        if (targetTerrain == null)
        {
            targetTerrain = FindFirstObjectByType<Terrain>();
        }

        if (poolParent != null)
        {
            _poolRoot = poolParent;
        }
        else
        {
            GameObject container = new GameObject("GrassPrefabPool");
            container.transform.SetParent(transform);
            container.transform.localPosition = Vector3.zero;
            _poolRoot = container.transform;
        }

        InitPools();
        ResolveActiveTarget();
    }

    private void Start()
    {
        GenerateGrassPoints();
        RefreshNearbyGrass(forceLog: true);
    }

    private void Update()
    {
        if (grassVariants.Count == 0)
        {
            return;
        }

        if (Time.time >= _nextUpdateTime)
        {
            _nextUpdateTime = Time.time + updateInterval;

            Transform target = ResolveActiveTarget();
            if (followTargetArea && !useTerrainBounds && target != null)
            {
                Vector2 currentXZ = new Vector2(target.position.x, target.position.z);
                if (!_hasLastFollowCenter || Vector2.Distance(_lastFollowCenter, currentXZ) >= customAreaSize.x * 0.25f)
                {
                    customAreaCenter = currentXZ;
                    _lastFollowCenter = currentXZ;
                    _hasLastFollowCenter = true;
                    GenerateGrassPoints();
                }
            }

            RefreshNearbyGrass(forceLog: false);
        }
    }

    private void InitPools()
    {
        _inactivePools.Clear();
        for (int i = 0; i < grassVariants.Count; i++)
        {
            _inactivePools.Add(new Queue<GameObject>());
        }
    }

    private Transform ResolveActiveTarget()
    {
        if (player == null || !player.gameObject.activeInHierarchy)
        {
            player = null;
            TryFindSpawnedPlayerByTag();
        }

        if (player != null)
        {
            _activeTarget = player;
            return _activeTarget;
        }

        if (fallbackToMainCamera && Camera.main != null)
        {
            _activeTarget = Camera.main.transform;
            return _activeTarget;
        }

        _activeTarget = null;
        return null;
    }

    private void TryFindSpawnedPlayerByTag()
    {
        if (string.IsNullOrWhiteSpace(playerTag))
        {
            return;
        }

        try
        {
            GameObject[] candidates = GameObject.FindGameObjectsWithTag(playerTag);
            for (int i = 0; i < candidates.Length; i++)
            {
                GameObject obj = candidates[i];
                if (obj != null && obj.activeInHierarchy)
                {
                    player = obj.transform;
                    return;
                }
            }
        }
        catch (UnityException)
        {
            // Tránh lỗi nếu tag chưa được tạo trong Tag Manager
        }
    }

    private void GenerateGrassPoints()
    {
        ClearAllActiveToPool();
        _allPoints.Clear();

        if (targetTerrain == null || targetTerrain.terrainData == null || grassVariants.Count == 0)
        {
            return;
        }

        List<int> validIndices = new List<int>();
        for (int i = 0; i < grassVariants.Count; i++)
        {
            GrassPrefabVariant v = grassVariants[i];
            if (v != null && v.prefab != null)
            {
                validIndices.Add(i);
            }
        }

        if (validIndices.Count == 0)
        {
            return;
        }

        Vector3 terrainPos = targetTerrain.transform.position;
        Vector3 terrainSize = targetTerrain.terrainData.size;

        float minX, maxX, minZ, maxZ;
        if (useTerrainBounds)
        {
            minX = terrainPos.x;
            maxX = terrainPos.x + terrainSize.x;
            minZ = terrainPos.z;
            maxZ = terrainPos.z + terrainSize.z;
        }
        else
        {
            minX = customAreaCenter.x - customAreaSize.x * 0.5f;
            maxX = customAreaCenter.x + customAreaSize.x * 0.5f;
            minZ = customAreaCenter.y - customAreaSize.y * 0.5f;
            maxZ = customAreaCenter.y + customAreaSize.y * 0.5f;
        }

        System.Random rng = new System.Random(randomSeed);

        for (int i = 0; i < totalGrassPoints; i++)
        {
            float x = Mathf.Lerp(minX, maxX, (float)rng.NextDouble());
            float z = Mathf.Lerp(minZ, maxZ, (float)rng.NextDouble());

            if (useTerrainBounds &&
                (x < terrainPos.x || x > terrainPos.x + terrainSize.x ||
                 z < terrainPos.z || z > terrainPos.z + terrainSize.z))
            {
                continue;
            }

            float y = targetTerrain.SampleHeight(new Vector3(x, 0f, z)) + terrainPos.y + yOffset;
            int variantIdx = validIndices[rng.Next(validIndices.Count)];
            GrassPrefabVariant variant = grassVariants[variantIdx];

            float yaw = (float)rng.NextDouble() * 360f;
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);

            float sMin = Mathf.Min(variant.minScale, variant.maxScale);
            float sMax = Mathf.Max(variant.minScale, variant.maxScale);
            float uniformScale = Mathf.Lerp(sMin, sMax, (float)rng.NextDouble());

            _allPoints.Add(new GrassPoint
            {
                variantIndex = variantIdx,
                position = new Vector3(x, y, z),
                rotation = rot,
                scale = Vector3.one * uniformScale
            });
        }

        if (enableDebugLog)
        {
            Debug.Log($"[MapGrassPrefabPool] GeneratedPoints={_allPoints.Count}/{totalGrassPoints}");
        }
    }

    private void RefreshNearbyGrass(bool forceLog)
    {
        Transform target = ResolveActiveTarget();
        if (target == null)
        {
            return;
        }

        ClearAllActiveToPool();

        Vector3 centerPos = target.position;
        float sqrDrawDist = drawDistance * drawDistance;
        int spawnedCount = 0;

        for (int i = 0; i < _allPoints.Count && spawnedCount < maxActivePrefabs; i++)
        {
            GrassPoint pt = _allPoints[i];
            Vector3 diff = pt.position - centerPos;
            diff.y = 0f;

            if (diff.sqrMagnitude <= sqrDrawDist)
            {
                GameObject instance = GetFromPool(pt.variantIndex);
                if (instance == null)
                {
                    continue;
                }

                Transform tr = instance.transform;
                tr.SetPositionAndRotation(pt.position, pt.rotation);
                tr.localScale = pt.scale;
                instance.SetActive(true);

                _activeInstances.Add(instance);
                _activeInstanceVariantIndices.Add(pt.variantIndex);
                spawnedCount++;
            }
        }

        if (enableDebugLog && forceLog)
        {
            Debug.Log($"[MapGrassPrefabPool] Target={target.name} | ActivePrefabs={spawnedCount}");
        }
    }

    private GameObject GetFromPool(int variantIndex)
    {
        while (_inactivePools.Count <= variantIndex)
        {
            _inactivePools.Add(new Queue<GameObject>());
        }

        Queue<GameObject> queue = _inactivePools[variantIndex];
        while (queue.Count > 0)
        {
            GameObject pooled = queue.Dequeue();
            if (pooled != null)
            {
                return pooled;
            }
        }

        if (variantIndex < 0 || variantIndex >= grassVariants.Count || grassVariants[variantIndex].prefab == null)
        {
            return null;
        }

        GameObject created = Instantiate(grassVariants[variantIndex].prefab, _poolRoot);
        created.SetActive(false);
        return created;
    }

    private void ClearAllActiveToPool()
    {
        for (int i = 0; i < _activeInstances.Count; i++)
        {
            GameObject obj = _activeInstances[i];
            int variantIdx = _activeInstanceVariantIndices[i];
            if (obj != null)
            {
                obj.SetActive(false);
                while (_inactivePools.Count <= variantIdx)
                {
                    _inactivePools.Add(new Queue<GameObject>());
                }
                _inactivePools[variantIdx].Enqueue(obj);
            }
        }

        _activeInstances.Clear();
        _activeInstanceVariantIndices.Clear();
    }

    [ContextMenu("Regenerate Grass Now")]
    public void RegenerateGrassNow()
    {
        InitPools();
        GenerateGrassPoints();
        RefreshNearbyGrass(forceLog: true);
    }

    private void OnDrawGizmosSelected()
    {
        Transform gizmoTarget = _activeTarget != null ? _activeTarget : player;
        if (gizmoTarget != null)
        {
            Gizmos.color = new Color(0.2f, 0.9f, 0.3f, 0.35f);
            Gizmos.DrawWireSphere(gizmoTarget.position, drawDistance);
        }
    }
}