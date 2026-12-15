using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace DucThanh
{
    /// <summary>
    /// Hệ thống sinh quái vật ban đêm (Night Monster Spawner) cho DucThanh.
    /// Tính năng nổi bật:
    /// 1. Tự động random khung giờ bắt đầu mỗi đêm (trong khoảng 8h tối - 12h đêm, tức 20h00 - 24h00).
    /// 2. Tự động random khung giờ kết thúc sinh quái (trong khoảng 3h sáng - 5h sáng hôm sau).
    /// 3. Tùy biến phân bổ quái bằng thuật toán Roulette-Wheel Selection (Weighted Random Selection) dựa trên NightSpawnerConfigSO.
    /// 4. Quản lý lượng quái theo Ngân sách đêm (Night Budget System) và kiểm soát số lượng quái sống tối đa (Cap) tránh tụt FPS.
    /// 5. Tính toán vị trí sinh quái xung quanh người chơi trên NavMesh hoặc Raycast mặt đất có kiểm tra tầm nhìn để không spawn lộ liễu.
    /// 6. Tích hợp sẵn với EnemyStats, DayNightController và EnemyPoolManager.
    /// </summary>
    [DisallowMultipleComponent]
    public class NightMonsterSpawner : MonoBehaviour
    {
        [Header("Configuration Reference")]
        [Tooltip("ScriptableObject chứa toàn bộ thông số cân bằng sinh quái")]
        [SerializeField] private NightSpawnerConfigSO config;

        [Header("Scene Dependencies")]
        [Tooltip("DayNightController để đồng bộ đồng hồ và ngày trong game. Nếu để trống sẽ tự động tìm.")]
        [SerializeField] private DayNightController dayNightController;

        [Tooltip("Transform của Player để tính tâm sinh quái. Nếu để trống sẽ tự động tìm Player.")]
        [SerializeField] private Transform playerTransform;

        [Header("Spawn Position Settings")]
        [Tooltip("Tầng lớp Layer của mặt đất (Terrain / Ground) để thả quái xuống đúng độ cao nếu không dùng NavMesh")]
        [SerializeField] private LayerMask groundLayer = ~0;

        [Tooltip("Ưu tiên lấy vị trí trên NavMesh nếu có")]
        [SerializeField] private bool useNavMeshIfAvailable = true;

        [Tooltip("Số lần thử tìm vị trí hợp lệ tối đa mỗi lần spawn")]
        [SerializeField] private int maxPlacementAttempts = 10;

        [Header("Scene Overrides (Tùy chọn ghi đè cấu hình quái tại Scene)")]
        [Tooltip("Bật nếu muốn tự chỉnh danh sách quái và số lượng ngay trên Inspector của GameObject này mà không cần sửa file ScriptableObject")]
        [SerializeField] private bool overrideConfigOnThisSpawner = false;

        [Tooltip("Danh sách cấu hình quái riêng của Spawner này (chỉ hoạt động khi overrideConfigOnThisSpawner = true)")]
        [SerializeField] private List<EnemySpawnEntry> customEnemyEntries = new List<EnemySpawnEntry>();

        [Header("Tonight Spawning Quotas (Tiến độ sinh từng loại quái đêm nay)")]
        [Tooltip("Danh sách số lượng từng loại quái được lập lịch đêm nay và số lượng đã sinh (Cập nhật thời gian thực khi chơi)")]
        [SerializeField] private List<MonsterNightTracker> tonightMonsterTrackers = new List<MonsterNightTracker>();

        [Header("Debug & Monitor (Runtime State - Chỉ hiển thị trạng thái)")]
        [SerializeField] private bool isNightSpawningActive = false;
        [SerializeField] private bool isCurrentNightBloodMoon = false;
        [Range(0f, 1f)]
        [SerializeField] private float currentNightProgress = 0f;
        [SerializeField] private int currentNight = 1;
        [SerializeField] private float scheduledStartHour = 21f;
        [SerializeField] private float scheduledEndHour = 4f;
        [SerializeField] private int currentNightTotalBudget = 0;
        [SerializeField] private int remainingBudget = 0;
        [SerializeField] private int currentAliveEnemies = 0;
        [SerializeField] private int currentNightMaxAliveAllowed = 10;

        private float nextSpawnTimeReal = 0f;
        private int lastEvaluatedNight = -1;
        private readonly List<GameObject> activeEnemiesList = new List<GameObject>();

        public bool IsNightSpawningActive => isNightSpawningActive;
        public bool IsCurrentNightBloodMoon => isCurrentNightBloodMoon;
        public float CurrentNightProgress => currentNightProgress;
        public int CurrentNight => currentNight;
        public float ScheduledStartHour => scheduledStartHour;
        public float ScheduledEndHour => scheduledEndHour;
        public int RemainingBudget => remainingBudget;
        public int CurrentAliveEnemies => currentAliveEnemies;
        public int CurrentNightMaxAliveAllowed => currentNightMaxAliveAllowed;
        public int EffectiveMaxAliveMonsters => config != null ? config.CalculateMaxAliveForNight(currentNight, isCurrentNightBloodMoon) : 10;

        private void Awake()
        {
            if (dayNightController == null)
            {
                dayNightController = FindFirstObjectByType<DayNightController>();
            }

            FindPlayerIfMissing();
        }

        private void Start()
        {
            if (dayNightController == null)
            {
                dayNightController = FindFirstObjectByType<DayNightController>();
            }

            if (dayNightController != null)
            {
                currentNight = GetEffectiveNight(dayNightController.CurrentDay, dayNightController.CurrentHour);
                lastEvaluatedNight = currentNight;
                ScheduleNightHoursForDay(currentNight);
            }
            else
            {
                Debug.LogWarning("[NightMonsterSpawner] Không tìm thấy DayNightController trong Scene!");
            }
        }

        /// <summary>
        /// Gộp khung giờ 20:00–23:59 của ngày N và 00:00–05:59 của ngày N+1 thành cùng Đêm N
        /// để tránh việc qua 00:00 bị lập lịch lại giữa đêm.
        /// </summary>
        private static int GetEffectiveNight(int day, float currentHour)
        {
            return (currentHour < 6f) ? Mathf.Max(1, day - 1) : Mathf.Max(1, day);
        }

        private void Update()
        {
            if (dayNightController == null || config == null) return;

            CleanDeadEnemiesFromList();

            float currentHour = dayNightController.CurrentHour;
            int effectiveNight = GetEffectiveNight(dayNightController.CurrentDay, currentHour);

            // Chỉ lập lịch lại khi sang chu kỳ ngày mới (từ 06:00 trở đi hoặc bấm N qua ngày)
            if (effectiveNight != lastEvaluatedNight)
            {
                currentNight = effectiveNight;
                ScheduleNightHoursForDay(currentNight);
                lastEvaluatedNight = effectiveNight;
            }

            // Kiểm tra trạng thái hiện tại có đang nằm trong khung giờ sinh quái không
            // Quy tắc nghiêm ngặt: KHÔNG ĐƯỢC sinh quái sau thời gian lập lịch (sau scheduledEndHour)
            bool isTimeInWindow = CheckIfWithinSpawnWindow(currentHour);

            // Chỉ sinh quái khi đang trong khung giờ và vẫn còn ngân sách
            bool shouldSpawn = isTimeInWindow && remainingBudget > 0;

            if (shouldSpawn && !isNightSpawningActive)
            {
                // Bắt đầu đêm sinh quái
                isNightSpawningActive = true;
                Debug.Log($"<color=orange>[NightMonsterSpawner] BẮT ĐẦU ĐÊM {currentNight} SINH QUÁI! (Giờ game: {currentHour:F1}h | Bắt đầu lúc: {scheduledStartHour:F1}h | Hết lúc: {scheduledEndHour:F1}h | Tổng ngân sách: {currentNightTotalBudget})</color>");
            }
            else if (!shouldSpawn && isNightSpawningActive)
            {
                // Kết thúc đêm sinh quái khi đã hết ngân sách hoặc đồng hồ chạm mốc kết thúc lập lịch
                // (Không xóa quái đang sống ở đây — chỉ dọn quái thường khi thực sự tới bình minh 06:00)
                isNightSpawningActive = false;
                Debug.Log($"<color=yellow>[NightMonsterSpawner] KẾT THÚC ĐÊM {currentNight} SINH QUÁI! (Đã sinh: {currentNightTotalBudget - remainingBudget}/{currentNightTotalBudget} quái | Giờ game: {currentHour:F1}h | Hạn chót kết thúc: {scheduledEndHour:F1}h)</color>");
            }

            // Quá trình sinh quái định kỳ
            if (isNightSpawningActive)
            {
                HandleNightSpawning(currentHour);
            }
            else
            {
                // Cảnh báo nếu chưa đến giờ để dev dễ theo dõi
                // (Chỉ log mỗi khi cần debug hoặc nhìn qua Inspector)
            }
        }

        /// <summary>
        /// Tạo ngẫu nhiên giờ bắt đầu (8h - 12h tối) và giờ kết thúc (3h - 5h sáng) cho đêm chỉ định,
        /// đồng thời nạp danh sách số lượng của từng loại quái cần sinh trong đêm nay.
        /// </summary>
        public void ScheduleNightHoursForDay(int night)
        {
            if (config == null && !overrideConfigOnThisSpawner) return;

            float minStart = config != null ? config.MinStartHour : 20f;
            float maxStart = config != null ? config.MaxStartHour : 24f;
            float minEnd = config != null ? config.MinEndHour : 3f;
            float maxEnd = config != null ? config.MaxEndHour : 5f;

            // Random từ 20h00 đến 24h00 (8h - 12h tối)
            scheduledStartHour = UnityEngine.Random.Range(minStart, maxStart);

            // Random từ 3h00 đến 5h00 sáng hôm sau
            scheduledEndHour = UnityEngine.Random.Range(minEnd, maxEnd);
            currentNightProgress = 0f;
            isCurrentNightBloodMoon = config != null && config.IsBloodMoonNight(night);

            // Thu thập danh sách entries (từ Scene override hoặc từ ScriptableObject Config)
            IEnumerable<EnemySpawnEntry> activeEntries = null;
            if (overrideConfigOnThisSpawner && customEnemyEntries != null && customEnemyEntries.Count > 0)
            {
                activeEntries = customEnemyEntries;
            }
            else if (config != null && config.EnemyEntries != null)
            {
                activeEntries = config.EnemyEntries;
            }

            tonightMonsterTrackers.Clear();
            int totalMonstersTonight = 0;

            if (activeEntries != null)
            {
                foreach (var entry in activeEntries)
                {
                    if (entry == null || entry.prefab == null) continue;
                    int count = entry.GetSpawnCountForNight(night);
                    if (count > 0 && isCurrentNightBloodMoon && config != null)
                    {
                        bool isBossEntry = entry.typeConfig != null && entry.typeConfig.IsBoss;
                        if (!isBossEntry)
                        {
                            count = Mathf.Max(1, Mathf.RoundToInt(count * config.BloodMoonSpawnMultiplier));
                        }
                    }

                    if (count > 0)
                    {
                        var tracker = new MonsterNightTracker
                        {
                            label = !string.IsNullOrEmpty(entry.label) ? entry.label : entry.prefab.name,
                            totalQuota = count,
                            spawnedCount = 0,
                            entry = entry
                        };
                        tonightMonsterTrackers.Add(tracker);
                        totalMonstersTonight += count;
                    }
                }
            }

            // Nếu chưa có quota nào từ entries, fallback theo công thức tính tổng ngân sách cũ
            if (totalMonstersTonight == 0 && config != null)
            {
                totalMonstersTonight = config.CalculateBudgetForNight(night);
                if (isCurrentNightBloodMoon)
                {
                    totalMonstersTonight = Mathf.Max(1, Mathf.RoundToInt(totalMonstersTonight * config.BloodMoonSpawnMultiplier));
                }
            }

            currentNightTotalBudget = totalMonstersTonight;
            remainingBudget = totalMonstersTonight;
            currentNightMaxAliveAllowed = EffectiveMaxAliveMonsters;

            // Log chi tiết danh sách từng loại quái cho đêm này
            System.Text.StringBuilder quotaSummary = new System.Text.StringBuilder();
            foreach (var t in tonightMonsterTrackers)
            {
                if (quotaSummary.Length > 0) quotaSummary.Append(", ");
                quotaSummary.Append($"{t.label}: {t.totalQuota} con");
            }

            string quotaInfo = quotaSummary.Length > 0 ? quotaSummary.ToString() : "Mặc định";
            string bloodMoonTag = isCurrentNightBloodMoon ? " [BLOOD MOON]" : "";
            Debug.Log($"<color=cyan>[NightMonsterSpawner] Lập lịch Đêm {night}{bloodMoonTag}: Spawn từ {FormatHour(scheduledStartHour)} -> {FormatHour(scheduledEndHour)} (Tổng {currentNightTotalBudget} quái | Chi tiết: [{quotaInfo}] | Tối đa sống: {currentNightMaxAliveAllowed})</color>");
        }

        /// <summary>
        /// Kiểm tra giờ hiện tại có nằm trong khoảng thời gian [scheduledStartHour -> 24h] hoặc [0h -> scheduledEndHour]
        /// </summary>
        private bool CheckIfWithinSpawnWindow(float currentHour)
        {
            // Khoảng thời gian span qua nửa đêm (20h-24h và 0h-5h)
            if (currentHour >= scheduledStartHour || currentHour < scheduledEndHour)
            {
                return true;
            }
            return false;
        }

        /// <summary>
        /// Xử lý việc sinh quái theo nhịp điệu và thuật toán phân bổ tối ưu theo từng loại quái
        /// </summary>
        private void HandleNightSpawning(float currentHour)
        {
            // 1. Kiểm tra ngân sách quái còn lại
            if (remainingBudget <= 0) return;

            // 2. Kiểm tra giới hạn số lượng quái còn sống trên sàn đấu (tránh giật lag)
            int maxAllowed = EffectiveMaxAliveMonsters;
            if (activeEnemiesList.Count >= maxAllowed) return;

            // 3. Tính toán chính xác thời gian game còn lại từ giờ hiện tại đến scheduledEndHour
            float remainingGameHours = 0f;
            if (currentHour >= scheduledStartHour)
            {
                remainingGameHours = (24f - currentHour) + scheduledEndHour;
            }
            else if (currentHour < scheduledEndHour)
            {
                remainingGameHours = scheduledEndHour - currentHour;
            }

            // Nếu bằng cách nào đó đã vượt mốc kết thúc, dừng sinh quái ngay lập tức
            if (remainingGameHours <= 0.01f)
            {
                currentNightProgress = 1f;
                return;
            }

            float totalNightHours = Mathf.Max(0.1f, (24f - scheduledStartHour) + scheduledEndHour);
            currentNightProgress = Mathf.Clamp01(1f - (remainingGameHours / totalNightHours));

            // Tính số giây thực tế còn lại trước khi hết đêm
            float realSecondsPerHour = dayNightController != null ? dayNightController.RealSecondsPerInGameHour : 60f;
            float speedMult = (dayNightController != null && dayNightController.IsFastForwardActive) ? dayNightController.FastForwardMultiplier : 1f;
            float remainingRealSeconds = (remainingGameHours * realSecondsPerHour) / Mathf.Max(1f, speedMult);

            // Kiểm tra nhịp thời gian giữa các lần spawn
            if (Time.time < nextSpawnTimeReal) return;

            // 4. Chọn tracker quái tiếp theo cần sinh dựa trên quota còn lại và trọng số
            MonsterNightTracker selectedTracker = SelectNextMonsterTracker(currentNight);
            EnemySpawnEntry selectedEntry = (selectedTracker != null) ? selectedTracker.entry : SelectEnemyByWeightedRoulette(currentNight, remainingBudget);

            if (selectedEntry == null || selectedEntry.prefab == null) return;

            // Xác định thời gian giãn cách lý tưởng để xả hết số quái trong quỹ thời gian còn lại
            float targetDuration = Mathf.Max(1f, remainingRealSeconds * 0.8f);
            float targetInterval = targetDuration / Mathf.Max(1, remainingBudget);

            // Số lượng quái tối đa trong một đợt sinh (không vượt quá số lượng còn lại của quái này)
            int maxAllowedPerBatch = config != null ? Mathf.Max(1, config.MaxEnemiesPerSingleSpawn) : 3;
            int remainingQuotaForEntry = (selectedTracker != null) ? selectedTracker.Remaining : remainingBudget;
            int countToSpawn = Mathf.Clamp(selectedEntry.countPerSpawn, 1, Mathf.Min(maxAllowedPerBatch, remainingQuotaForEntry));

            // Nếu thời gian còn lại gấp hoặc số lượng quái còn nhiều, tăng quy mô đợt spawn để kịp xả hết
            if (targetInterval < 1.0f && remainingBudget > 1)
            {
                int boostCluster = Mathf.CeilToInt(1.0f / Mathf.Max(0.05f, targetInterval));
                countToSpawn = Mathf.Clamp(Mathf.Max(countToSpawn, boostCluster), 1, Mathf.Min(maxAllowedPerBatch, remainingQuotaForEntry));
                targetInterval = 0.5f;
            }

            // Giới hạn trong khoảng an toàn (0.2s - 4.0s)
            targetInterval = Mathf.Clamp(targetInterval, 0.2f, 4.0f);

            int actuallySpawnedCount = 0;
            for (int i = 0; i < countToSpawn; i++)
            {
                if (selectedTracker != null && selectedTracker.Remaining <= 0) break;
                if (remainingBudget <= 0) break;
                if (activeEnemiesList.Count >= maxAllowed) break;

                if (TryGetValidSpawnPosition(out Vector3 spawnPos))
                {
                    SpawnSingleEnemy(selectedEntry, spawnPos);
                    if (selectedTracker != null)
                    {
                        selectedTracker.spawnedCount++;
                    }
                    remainingBudget--;
                    actuallySpawnedCount++;
                }
            }

            // Nếu lượt này không sinh được con nào (do activeEnemiesList kịch trần hoặc raycast trượt), kiểm tra lại sau 0.5s
            if (actuallySpawnedCount == 0)
            {
                nextSpawnTimeReal = Time.time + 0.5f;
            }
            else
            {
                nextSpawnTimeReal = Time.time + targetInterval;
            }
        }

        /// <summary>
        /// Lựa chọn loại quái tiếp theo để sinh dựa trên số lượng còn lại (Remaining quota) và trọng số xuất hiện
        /// </summary>
        private MonsterNightTracker SelectNextMonsterTracker(int night)
        {
            if (tonightMonsterTrackers == null || tonightMonsterTrackers.Count == 0) return null;

            int totalWeight = 0;
            List<KeyValuePair<MonsterNightTracker, int>> eligible = new List<KeyValuePair<MonsterNightTracker, int>>();

            foreach (var tracker in tonightMonsterTrackers)
            {
                if (tracker == null || tracker.Remaining <= 0 || tracker.entry == null || tracker.entry.prefab == null) continue;

                int weight = tracker.entry.GetWeightForNight(night);
                if (weight > 0)
                {
                    totalWeight += weight;
                    eligible.Add(new KeyValuePair<MonsterNightTracker, int>(tracker, weight));
                }
            }

            if (eligible.Count == 0)
            {
                // Fallback tracker đầu tiên còn Remaining > 0
                foreach (var tracker in tonightMonsterTrackers)
                {
                    if (tracker != null && tracker.Remaining > 0 && tracker.entry != null && tracker.entry.prefab != null)
                    {
                        return tracker;
                    }
                }
                return null;
            }

            int rnd = UnityEngine.Random.Range(0, totalWeight);
            int cumulative = 0;
            foreach (var pair in eligible)
            {
                cumulative += pair.Value;
                if (rnd < cumulative)
                {
                    return pair.Key;
                }
            }

            return eligible[eligible.Count - 1].Key;
        }

        /// <summary>
        /// Thuật toán Roulette-Wheel Selection (chọn theo xác suất trọng số)
        /// Phân bổ chính xác tỷ lệ các loại quái xuất hiện tùy theo cấp độ đêm hiện tại.
        /// </summary>
        private EnemySpawnEntry SelectEnemyByWeightedRoulette(int night, int currentBudget)
        {
            if (config.EnemyEntries == null || config.EnemyEntries.Length == 0) return null;

            int totalWeight = 0;
            List<KeyValuePair<EnemySpawnEntry, int>> eligibleEntries = new List<KeyValuePair<EnemySpawnEntry, int>>();

            foreach (var entry in config.EnemyEntries)
            {
                if (entry == null || entry.prefab == null) continue;
                int entryCost = Mathf.Max(1, entry.cost);
                int reqNight = Mathf.Max(1, entry.unlockNight);

                if (reqNight > night) continue;
                if (entryCost > currentBudget) continue;

                int weight = entry.GetWeightForNight(night);
                if (weight > 0)
                {
                    totalWeight += weight;
                    eligibleEntries.Add(new KeyValuePair<EnemySpawnEntry, int>(entry, weight));
                }
            }

            if (eligibleEntries.Count == 0 || totalWeight <= 0)
            {
                // Fallback cứu hộ: nếu không lọt bộ lọc (do cấu hình unlockNight hoặc cost), chọn entry hợp lệ đầu tiên có prefab
                foreach (var entry in config.EnemyEntries)
                {
                    if (entry != null && entry.prefab != null)
                    {
                        return entry;
                    }
                }
                return null;
            }

            int randomValue = UnityEngine.Random.Range(0, totalWeight);
            int cumulative = 0;

            foreach (var pair in eligibleEntries)
            {
                cumulative += pair.Value;
                if (randomValue < cumulative)
                {
                    return pair.Key;
                }
            }

            return eligibleEntries[eligibleEntries.Count - 1].Key;
        }

        /// <summary>
        /// Tạo một cá thể quái và thiết lập cấu hình chỉ số cho nó
        /// </summary>
        private void SpawnSingleEnemy(EnemySpawnEntry entry, Vector3 position)
        {
            Quaternion rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            GameObject enemyObj = null;

            // Sử dụng Pool nếu có, ngược lại Instantiate thông thường
            if (EnemyPoolManager.Instance != null)
            {
                enemyObj = EnemyPoolManager.Instance.Spawn(entry.prefab, position, rotation);
            }
            else
            {
                enemyObj = Instantiate(entry.prefab, position, rotation);
            }

            if (enemyObj == null) return;

            // Ensure NavMeshAgent starts cleanly anchored on NavMesh (prevents Day 4 Gronk / Bosses stalling off-mesh)
            NavMeshAgent spawnedAgent = enemyObj.GetComponent<NavMeshAgent>();
            if (spawnedAgent != null)
            {
                if (!spawnedAgent.enabled) spawnedAgent.enabled = true;
                if (NavMesh.SamplePosition(position, out NavMeshHit navHit, 18f, NavMesh.AllAreas))
                {
                    spawnedAgent.Warp(navHit.position);
                }
            }

            // Đảm bảo quái sinh ra luôn có tag "Enemy"
            if (!enemyObj.CompareTag("Enemy"))
            {
                enemyObj.tag = "Enemy";
            }

            // Thiết lập hoặc cập nhật chỉ số theo Ngày, Tiến trình đêm, Blood Moon & Elite (GDD 12, 12.1, 23)
            EnemyStats stats = enemyObj.GetComponent<EnemyStats>();
            if (stats != null)
            {
                EnemyTypeConfigSO targetConfig = entry.typeConfig != null ? entry.typeConfig : stats.TypeConfig;
                bool canRollElite = targetConfig == null || (!targetConfig.IsBoss && targetConfig.CanBeElite);
                bool rollElite = false;
                EnemyEliteModifier modifier = EnemyEliteModifier.None;

                if (canRollElite && config != null)
                {
                    float eliteChance = config.CalculateEliteChance(currentNight, currentNightProgress, isCurrentNightBloodMoon);
                    if (eliteChance > 0f && UnityEngine.Random.value < eliteChance)
                    {
                        rollElite = true;
                        int modIndex = UnityEngine.Random.Range(1, 4); // Giant, Berserker, Swift
                        modifier = (EnemyEliteModifier)modIndex;
                    }
                }

                if (targetConfig != null)
                {
                    stats.SetTypeConfig(targetConfig, currentNight, currentNightProgress, isCurrentNightBloodMoon, rollElite, modifier);
                }
                else
                {
                    stats.ApplyStatsForDay(currentNight, isInitialSetup: true, currentNightProgress, isCurrentNightBloodMoon, rollElite, modifier);
                }
            }

            activeEnemiesList.Add(enemyObj);
            currentAliveEnemies = activeEnemiesList.Count;
        }

        /// <summary>
        /// Tìm vị trí ngẫu nhiên xung quanh Player, kiểm tra NavMesh và độ cao địa hình
        /// </summary>
        private bool TryGetValidSpawnPosition(out Vector3 result)
        {
            result = Vector3.zero;
            FindPlayerIfMissing();

            Vector3 center = playerTransform != null ? playerTransform.position : transform.position;

            Vector3 lastCandidate = center;

            for (int attempt = 0; attempt < maxPlacementAttempts; attempt++)
            {
                // Chọn một góc ngẫu nhiên và bán kính ngẫu nhiên trong vành đai [minRadius, maxRadius]
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float distance = UnityEngine.Random.Range(config.MinSpawnRadius, config.MaxSpawnRadius);

                Vector3 candidate = center + new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
                lastCandidate = candidate;

                // 1. Ưu tiên chiếu vị trí lên NavMesh nếu có dữ liệu NavMesh
                if (useNavMeshIfAvailable && NavMesh.SamplePosition(candidate, out NavMeshHit hit, 8f, NavMesh.AllAreas))
                {
                    result = hit.position;
                    return true;
                }

                // 2. Chiếu Raycast từ trên cao xuống để tìm mặt đất (Terrain / Mesh Collider)
                float rayOriginY = center.y + 40f;
                Ray ray = new Ray(new Vector3(candidate.x, rayOriginY, candidate.z), Vector3.down);
                if (Physics.Raycast(ray, out RaycastHit groundHit, 100f, groundLayer))
                {
                    result = groundHit.point;
                    return true;
                }
            }

            // 3. Fallback dự phòng: Chỉ dùng khi đã thử hết maxPlacementAttempts mà không tìm được NavMesh/mặt đất
            result = new Vector3(lastCandidate.x, center.y, lastCandidate.z);
            return true;
        }

        private void CleanDeadEnemiesFromList()
        {
            for (int i = activeEnemiesList.Count - 1; i >= 0; i--)
            {
                GameObject enemy = activeEnemiesList[i];
                if (enemy == null || !enemy.activeInHierarchy)
                {
                    activeEnemiesList.RemoveAt(i);
                }
            }
            currentAliveEnemies = activeEnemiesList.Count;
        }

        private void ClearRemainingEnemies()
        {
            for (int i = activeEnemiesList.Count - 1; i >= 0; i--)
            {
                GameObject enemy = activeEnemiesList[i];
                if (enemy == null)
                {
                    activeEnemiesList.RemoveAt(i);
                    continue;
                }

                // GDD 3.4: Chỉ quái thông thường biến mất lúc Dawn, giữ lại Boss nếu đang giao chiến
                EnemyStats stats = enemy.GetComponent<EnemyStats>();
                if (stats != null && stats.IsBoss)
                {
                    continue;
                }

                if (EnemyPoolManager.Instance != null)
                {
                    EnemyPoolManager.Instance.Despawn(enemy);
                }
                else
                {
                    Destroy(enemy);
                }
                activeEnemiesList.RemoveAt(i);
            }
            currentAliveEnemies = activeEnemiesList.Count;
        }

        private void FindPlayerIfMissing()
        {
            if (playerTransform == null)
            {
                PlayerController pc = FindFirstObjectByType<PlayerController>();
                if (pc != null)
                {
                    playerTransform = pc.transform;
                }
            }
        }

        private string FormatHour(float hour)
        {
            int h = Mathf.FloorToInt(hour) % 24;
            int m = Mathf.FloorToInt((hour - Mathf.Floor(hour)) * 60f);
            return $"{h:D2}:{m:D2}";
        }

        private void OnDrawGizmosSelected()
        {
            if (config == null) return;
            Vector3 center = playerTransform != null ? playerTransform.position : transform.position;

            Gizmos.color = new Color(0f, 1f, 0f, 0.3f);
            Gizmos.DrawWireSphere(center, config.MinSpawnRadius);

            Gizmos.color = new Color(1f, 0f, 0f, 0.3f);
            Gizmos.DrawWireSphere(center, config.MaxSpawnRadius);
        }
    }

    /// <summary>
    /// Đối tượng theo dõi số lượng và tiến độ sinh của từng loại quái trong đêm hiện tại
    /// </summary>
    [System.Serializable]
    public class MonsterNightTracker
    {
        [Tooltip("Tên loại quái")]
        public string label;

        [Tooltip("Tổng số lượng cần sinh trong đêm nay")]
        public int totalQuota;

        [Tooltip("Số lượng đã sinh ra")]
        public int spawnedCount;

        [HideInInspector]
        public EnemySpawnEntry entry;

        public int Remaining => Mathf.Max(0, totalQuota - spawnedCount);
    }
}
