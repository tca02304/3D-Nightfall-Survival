using Nightfall.Stats;
using UnityEngine;

public class ChestManager : MonoBehaviour
{
    [Header("Terrain & Cấu hình vùng")]
    public Terrain terrain;
    [Tooltip("Tâm khu vực spawn rương (Nếu trống sẽ lấy vị trí của GameObject này)")]
    public Transform centerPoint;
    public float spawnRadius = 100f; // Bán kính khu vực rương xuất hiện
    public LayerMask groundLayers;   // Layer của Terrain hoặc mặt đất

    [Header("Kiểm tra va chạm tránh Làng")]
    public LayerMask obstacleLayers; // Chọn Layer "Village" ở đây trên Inspector để rương né ra
    public float checkOverlapRadius = 2.0f; // Bán kính kiểm tra xung quanh rương tránh đè nhà cửa

    [Header("Độ cao bù trừ để rương không bị chìm")]
    public float spawnOffsetY = 0.3f; // Tăng giảm giá trị này nếu rương vẫn hơi lún hoặc lơ lửng

    [Header("Danh sách Prefab Rương & Số lượng")]
    [Header("Tier 1 - Basic (0 Gold)")]
    public GameObject chestBeginningPrefab;
    [Min(0)] public int countBeginning = 50;

    [Header("Tier 2 - Wooden (50 Gold)")]
    public GameObject chestFreePrefab;
    [Min(0)] public int countFree = 50;

    [Header("Tier 3 - Iron (150 Gold)")]
    public GameObject chestGoldPrefab;
    [Min(0)] public int countGold = 20;

    [Header("Tier 4 - Crystal (400 Gold)")]
    public GameObject chestMediumPrefab;
    [Min(0)] public int countMedium = 35;

    [Header("Tier 5 - Aether (1000 Gold)")]
    public GameObject chestAetherPrefab;
    [Min(0)] public int countAether = 5;

    [Header("ManhInGame - gán 5 bảng loot theo Tier")]
    [SerializeField] private ChestDropTableSO beginningDropTable;
    [SerializeField] private ChestDropTableSO freeDropTable;
    [SerializeField] private ChestDropTableSO goldDropTable;
    [SerializeField] private ChestDropTableSO mediumDropTable;
    [SerializeField] private ChestDropTableSO aetherDropTable;

    private bool hasSpawned;

    // Nhận Terrain sau khi map được tạo; chỉ spawn rương đúng một lần cho mỗi map.
    public void Initialize(Terrain runtimeTerrain)
    {
        if (runtimeTerrain == null)
        {
            Debug.LogError("[ChestManager] Initialize nhận Terrain null; bỏ qua spawn.", this);
            return;
        }

        if (hasSpawned)
        {
            Debug.LogWarning("[ChestManager] Rương đã được spawn. Không spawn lặp.", this);
            return;
        }

        terrain = runtimeTerrain;
        hasSpawned = true;
        Debug.Log($"[ChestManager] Đã tự gán Terrain: {terrain.name}", this);
        SpawnAllChests();
    }

    // Tạo từng loại rương và truyền bảng loot của ManhInGame.
    void SpawnAllChests()
    {
        if (terrain == null)
        {
            Debug.LogError("Chưa gán Terrain vào ChestManager!");
            return;
        }

        // Tiến hành spawn từng loại rương theo đúng số lượng yêu cầu
        SpawnChestType(chestBeginningPrefab, countBeginning, beginningDropTable);
        SpawnChestType(chestFreePrefab, countFree, freeDropTable);
        SpawnChestType(chestGoldPrefab, countGold, goldDropTable);
        SpawnChestType(chestMediumPrefab, countMedium, mediumDropTable);
        SpawnChestType(chestAetherPrefab, countAether, aetherDropTable);
    }

    // Spawn rương đúng bề mặt Terrain, giữ quy tắc tránh Village hiện tại.
    void SpawnChestType(GameObject prefab, int totalCount, ChestDropTableSO table)
    {
        if (totalCount <= 0) return;
        if (prefab == null)
        {
            Debug.LogWarning("[ChestManager] Thiếu Chest Prefab cho tier có Count > 0.", this);
            return;
        }
        if (table == null)
        {
            Debug.LogError($"[ChestManager] Chưa gán Drop Table cho {prefab.name}; không spawn tier này.", this);
            return;
        }

        Vector3 terrainCenter = terrain.transform.position + new Vector3(
            terrain.terrainData.size.x * 0.5f, 0f, terrain.terrainData.size.z * 0.5f);
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : terrainCenter;
        int spawned = 0;
        int maxAttempts = totalCount * 10; // Giới hạn vòng lặp tránh bị treo game
        int attempts = 0;

        while (spawned < totalCount && attempts < maxAttempts)
        {
            attempts++;

            // 1. Tạo tọa độ X, Z ngẫu nhiên hình tròn quanh tâm
            Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
            float randomX = spawnCenter.x + randomCircle.x;
            float randomZ = spawnCenter.z + randomCircle.y;

            Vector3 terrainOrigin = terrain.transform.position;
            Vector3 terrainSize = terrain.terrainData.size;
            if (randomX < terrainOrigin.x || randomX > terrainOrigin.x + terrainSize.x ||
                randomZ < terrainOrigin.z || randomZ > terrainOrigin.z + terrainSize.z)
                continue;

            // 2. Bắn Raycast từ trên cao xuống để bắt đúng độ cao mặt đất của Terrain
            float rayOriginY = terrain.transform.position.y + terrain.terrainData.size.y + 100f;
            Vector3 rayOrigin = new Vector3(randomX, rayOriginY, randomZ);

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, Mathf.Infinity, groundLayers))
            {
                // Chỉ spawn nếu mặt đất không quá dốc (góc nhỏ hơn 30 độ)
                if (Vector3.Angle(hit.normal, Vector3.up) < 30f)
                {
                    Vector3 spawnPosition = hit.point + new Vector3(0, spawnOffsetY, 0);

                    // 3. KIỂM TRA: Nếu vị trí này không bị vướng nhà cửa/làng (Layer Village) thì mới cho spawn
                    if (!Physics.CheckSphere(spawnPosition, checkOverlapRadius, obstacleLayers))
                    {
                        // Xoay ngẫu nhiên hướng của rương quanh trục Y cho tự nhiên
                        Quaternion randomRotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);

                        // Khởi tạo rương và đặt làm con của Manager này cho gọn Hierarchy
                        GameObject chest = Instantiate(prefab, spawnPosition, randomRotation, transform);
                        if (!TrySetupChest(chest, table))
                        {
                            Destroy(chest);
                            Debug.LogError($"[ChestManager] {prefab.name} thiếu bảng ChestDropTableSO. Hãy gán trong Inspector.", this);
                            return;
                        }

                        spawned++;
                    }
                }
            }
        }

        Debug.Log($"Đã sinh thành công {spawned}/{totalCount} rương loại: {prefab.name}");
    }

    // Gắn đúng ManhInGame reward runtime và nối animation của HoangHuy mà không spawn thưởng hai lần.
    private bool TrySetupChest(GameObject chest, ChestDropTableSO table)
    {
        ChestPowerupReward reward = chest.GetComponent<ChestPowerupReward>();
        if (reward == null) reward = chest.GetComponentInChildren<ChestPowerupReward>(true);
        if (reward == null) reward = chest.AddComponent<ChestPowerupReward>();
        if (table != null) reward.Configure(table);
        if (reward.Table == null) return false;

        ChestOpen openAnimation = chest.GetComponentInChildren<ChestOpen>(true);
        if (openAnimation != null) openAnimation.BindReward(reward);
        else Debug.LogWarning($"[ChestManager] {chest.name} chưa có ChestOpen (không chạy animation).", chest);
        return true;
    }

    // Vẽ vòng tròn khu vực spawn trên Scene View để dễ nhận biết
    private void OnDrawGizmosSelected()
    {
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position :
            terrain != null && terrain.terrainData != null
                ? terrain.transform.position + new Vector3(terrain.terrainData.size.x * 0.5f, 0f, terrain.terrainData.size.z * 0.5f)
                : transform.position;
        Gizmos.color = Color.yellow; // Vòng tròn màu vàng biểu thị vùng rương xuất hiện
        Gizmos.DrawWireSphere(spawnCenter, spawnRadius);
    }
}