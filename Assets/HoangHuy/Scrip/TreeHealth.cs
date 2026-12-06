using Nightfall.Stats;
using System.Collections;
using UnityEngine;

public class TreeHealths : MonoBehaviour
{
    [Header("Dữ liệu cấu hình cây (ScriptableObject)")]
    public TreeData treeData; // Kéo file asset TreeData vào đây

    [Header("Chỉ số hiện tại")]
    public float currentHealth;

    [Header("Tham chiếu UI HUD")]
    public TargetHPFollower hpUI;
    public Transform dropSpawnPoint; // Điểm văng vật phẩm (tùy chọn)

    private Vector3 originalPosition;
    private bool isShaking = false;
    [Header("Gathering (Nightfall core)")]
    [SerializeField] private string resourceItemCode;
    private bool dead;
    private float lootMultiplier = 1f;

    public void TakeGatherHit(PlayerStatProvider player)
    {
        if (player == null || dead) return;
        string code = ResolveResourceCode();
        if (string.IsNullOrEmpty(code)) { Debug.LogWarning("[Gather] Assign resourceItemCode on " + name, this); return; }
        var roll = player.RollGatherHit(code);
        if (roll.damage <= 0) return;
        lootMultiplier = player.GetStat(StatType.LootMultiplier);
        TakeDamage(roll.damage);
    }
    private string ResolveResourceCode()
    {
        if (!string.IsNullOrWhiteSpace(resourceItemCode)) return resourceItemCode;
        if (treeData != null && treeData.woodPrefab != null && ItemDatabase.Instance != null)
        {
            var item = treeData.woodPrefab.GetComponent<WorldItem>();
            var d = item == null ? null : ItemDatabase.Instance.GetDefinitionById(item.ItemId);
            if (d != null && ItemGameplayRules.TryGetResource(d.ItemCode, out _, out _)) return d.ItemCode;
        }
        // TreeData names verified in the shared source; ambiguous names need explicit Inspector assignment.
        string n = treeData == null ? "" : treeData.name.ToLowerInvariant().Replace(" ", "");
        switch (n)
        {
            case "birch": return "wood_birch";
            case "oak": return "wood_oak";
            case "poplar": return "wood";
            case "ironore": return "iron_ore";
            case "goldore": return "gold_ore";
            case "mithrore": case "mithrilore": return "mithril_ore";
            case "adamatiteore": case "adamantiteore": return "adamantite_ore";
            case "obamiumore": return "obamium_ore";
            case "coalore": return "coal";
            case "rock1": case "rock2": case "rock3": return "stone";
            default: return null;
        }
    }

    void Start()
    {
        // Khởi tạo máu dựa vào ScriptableObject
        if (treeData != null)
        {
            currentHealth = treeData.maxHealth;
        }
        else
        {
            currentHealth = 100f; // Giá trị mặc định phòng hờ
        }

        // Tự tìm UI nếu chưa gán
        if (hpUI == null)
        {
            hpUI = FindFirstObjectByType<TargetHPFollower>(FindObjectsInactive.Include);
        }
    }

    void Update()
    {
        // Phím test nhanh (Bấm Space để trừ máu cây)

    }

    public void TakeDamage(float damage)
    {
        if (dead || !(damage > 0f)) return;
        currentHealth -= damage;
        float maxHp = treeData != null ? treeData.maxHealth : 100f;
        currentHealth = Mathf.Clamp(currentHealth, 0, maxHp);

        // Kích hoạt hiệu ứng rung theo thông số trong ScriptableObject
        if (!isShaking && treeData != null)
        {
            StartCoroutine(ShakeTree());
        }

        // Cập nhật giao diện thanh máu
        if (hpUI != null)
        {
            hpUI.ShowHP(transform, currentHealth, maxHp);
        }

        if (currentHealth <= 0)
        {
            Die();
        }
    }

    IEnumerator ShakeTree()
    {
        isShaking = true;
        originalPosition = transform.localPosition;
        float elapsed = 0.0f;

        float duration = treeData != null ? treeData.shakeDuration : 0.15f;
        float magnitude = treeData != null ? treeData.shakeMagnitude : 0.1f;

        while (elapsed < duration)
        {
            float offsetX = Random.Range(-1f, 1f) * magnitude;
            float offsetZ = Random.Range(-1f, 1f) * magnitude;

            transform.localPosition = new Vector3(originalPosition.x + offsetX, originalPosition.y, originalPosition.z + offsetZ);

            elapsed += Time.deltaTime;
            yield return null;
        }

        transform.localPosition = originalPosition;
        isShaking = false;
    }

    void Die()
    {
        if (dead) return;
        dead = true;
        if (hpUI != null) hpUI.Hide();
        SpawnLoot();
        Destroy(gameObject);
    }

    void SpawnLoot()
    {
        if (treeData != null)
        {
            string resourceCode = ResolveResourceCode();
            var definition = ItemDatabase.Instance != null && !string.IsNullOrEmpty(resourceCode) ? ItemDatabase.Instance.Catalog.GetByCode(resourceCode) : null;
            int baseCount = Random.Range(treeData.minWoodCount, treeData.maxWoodCount + 1);
            float expected = Mathf.Max(0f, baseCount * lootMultiplier);
            int dropCount = Mathf.FloorToInt(expected);
            if (Random.value < expected - dropCount) dropCount++;
            Vector3 spawnPos = dropSpawnPoint != null ? dropSpawnPoint.position : transform.position + Vector3.up * 2f;

            for (int i = 0; i < dropCount; i++)
            {
                Vector3 randomOffset = new Vector3(Random.Range(-1f, 1f), 0.5f, Random.Range(-1f, 1f));
                if (definition != null && definition.WorldPrefab != null)
                {
                    RewardWorldDrop.Spawn(definition, 1, spawnPos + randomOffset);
                    continue;
                }
                if (treeData.woodPrefab == null) { Debug.LogWarning("[Gather] Missing drop prefab for " + resourceCode, this); break; }
                GameObject droppedItem = Instantiate(treeData.woodPrefab, spawnPos + randomOffset, Quaternion.identity);

                Rigidbody rb = droppedItem.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    Vector3 randomForce = new Vector3(Random.Range(-2f, 2f), Random.Range(3f, 5f), Random.Range(-2f, 2f));
                    rb.AddForce(randomForce, ForceMode.Impulse);
                }
            }
        }
    }
}