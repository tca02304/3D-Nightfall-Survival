using System.Collections;
using UnityEngine;

public class RandomMapManager : MonoBehaviour
{
    [Header("Cài đặt Map")]
    public GameObject[] mapPrefabs;

    [Header("Cài đặt Player")]
    public GameObject playerPrefab;

    [Header("Rương - ChestManager đặt sẵn trong Scene")]
    [SerializeField] private ChestManager chestManager;
    [SerializeField, Min(0.1f)] private float terrainWaitSeconds = 5f;

    // Tạo map, player và yêu cầu ChestManager chờ nhận Terrain của map vừa tạo.
    private void Start()
    {
        SetupGame();
    }

    // Spawn map trước, sau đó gán Terrain tự động cho ChestManager mà không tạo Manager thứ hai.
    private void SetupGame()
    {
        if (mapPrefabs == null || mapPrefabs.Length == 0)
        {
            Debug.LogError("[RandomMapManager] Chưa gán Map Prefabs.", this);
            return;
        }

        int randomIndex = Random.Range(0, mapPrefabs.Length);
        GameObject spawnedMap = Instantiate(mapPrefabs[randomIndex], Vector3.zero, Quaternion.identity);

        Transform spawnPoint = FindPlayerSpawnPoint(spawnedMap.transform);
        if (spawnPoint != null && playerPrefab != null)
        {
            Instantiate(playerPrefab, spawnPoint.position, spawnPoint.rotation);
            Debug.Log("[RandomMapManager] Đã tạo Map và Player.", this);
        }
        else
        {
            Debug.LogError("[RandomMapManager] Map không có PlayerSpawnPoint hoặc thiếu Player Prefab.", this);
        }

        StartCoroutine(BindChestTerrain(spawnedMap));
    }

    // Chỉ tìm PlayerSpawnPoint bên trong map vừa spawn để tránh nhầm object của scene khác.
    private static Transform FindPlayerSpawnPoint(Transform mapRoot)
    {
        foreach (Transform child in mapRoot.GetComponentsInChildren<Transform>(true))
        {
            if (child.CompareTag("PlayerSpawnPoint")) return child;
        }
        return null;
    }

    // Chờ Terrain thuộc map runtime sẵn sàng rồi mới khởi tạo spawn rương.
    private IEnumerator BindChestTerrain(GameObject spawnedMap)
    {
        if (chestManager == null)
            chestManager = FindFirstObjectByType<ChestManager>();

        if (chestManager == null)
        {
            Debug.LogError("[RandomMapManager] Không tìm thấy ChestManager trong Scene. Hãy tạo trước khi Play.", this);
            yield break;
        }

        float elapsed = 0f;
        Terrain runtimeTerrain = null;
        while (spawnedMap != null && elapsed < terrainWaitSeconds)
        {
            runtimeTerrain = spawnedMap.GetComponentInChildren<Terrain>(true);
            if (runtimeTerrain != null && runtimeTerrain.terrainData != null)
                break;

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (runtimeTerrain == null || runtimeTerrain.terrainData == null)
        {
            Debug.LogError("[RandomMapManager] Map runtime không có Unity Terrain. Chest chưa spawn; cần kiểm tra cấu trúc map.", this);
            yield break;
        }

        chestManager.Initialize(runtimeTerrain);
    }
}
