using Nightfall.Stats;
using System.Collections;
using UnityEngine;

public enum GatherHitOutcome
{
    Ignored,
    Blocked,
    DamagedWood,
    DamagedRock
}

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
    private bool healthInitialized;
    private float lootMultiplier = 1f;
    private int lastDamageFrame = -1;

    public event System.Action<float, float> OnHealthChanged;
    public event System.Action OnDeath;
    public float MaxHealth => treeData != null && treeData.maxHealth > 0f ? treeData.maxHealth : 100f;

    public bool IsOreOrRockResource()
    {
        string code = ResolveResourceCode();
        if (!string.IsNullOrEmpty(code) &&
            ItemGameplayRules.TryGetResource(code, out GatheringKind kind, out _))
        {
            return kind == GatheringKind.Pickaxe;
        }
        string lowerName = (treeData != null ? treeData.name : name).ToLowerInvariant();
        return lowerName.Contains("ore") || lowerName.Contains("rock") || lowerName.Contains("coal") ||
               lowerName.Contains("iron") || lowerName.Contains("gold") || lowerName.Contains("mithr") ||
               lowerName.Contains("adam") || lowerName.Contains("obam") || lowerName.Contains("stone");
    }

    public bool IsTreeResource()
    {
        if (IsOreOrRockResource()) return false;
        string code = ResolveResourceCode();
        if (!string.IsNullOrEmpty(code) && code.StartsWith("wood", System.StringComparison.OrdinalIgnoreCase))
            return true;
        string lowerName = (treeData != null ? treeData.name : name).ToLowerInvariant();
        return lowerName.Contains("birch") || lowerName.Contains("oak") || lowerName.Contains("poplar") ||
               lowerName.Contains("tree") || lowerName.Contains("bush") || lowerName.Contains("fir") ||
               lowerName.Contains("pine") || lowerName.Contains("spruce");
    }

    public GatherHitOutcome TakeGatherHit(PlayerStatProvider player)
    {
        return TakeGatherHit(player, out _);
    }

    public GatherHitOutcome TakeGatherHit(PlayerStatProvider player, out bool wasChunky)
    {
        wasChunky = false;
        if (player == null || dead || player.HeldItem == null) return GatherHitOutcome.Ignored;
        // Strict Pickup vs Harvest separation: never allow attacking a Pickup-only resource.
        if (GetComponentInParent<CollectableRock>() != null) return GatherHitOutcome.Ignored;
        string code = ResolveResourceCode();
        if (string.IsNullOrEmpty(code))
        {
            Debug.LogWarning("[Gather] Assign resourceItemCode on " + name, this);
            return GatherHitOutcome.Ignored;
        }

        if (!player.TryRollGatherHit(code, out AttackRoll roll, out GatherValidationStatus status, out GatheringKind requiredKind, out int requiredMinTier))
        {
            if (status == GatherValidationStatus.WrongToolType || status == GatherValidationStatus.UnderTier)
            {
                string verb = requiredKind == GatheringKind.Pickaxe ? "mine" : "chop";
                string resName = ItemGameplayRules.GetResourceDisplayName(code);
                string reqTool = ItemGameplayRules.GetRequiredToolDisplay(requiredKind, requiredMinTier);
                GameplayFeedbackToastUI.ShowWarning($"Need {reqTool} to {verb} {resName}!");
                return GatherHitOutcome.Blocked;
            }
            return GatherHitOutcome.Ignored;
        }

        wasChunky = roll.chunky;
        lootMultiplier = player.GetStat(StatType.LootMultiplier);
        TakeDamage(roll.damage);
        return requiredKind == GatheringKind.Pickaxe ? GatherHitOutcome.DamagedRock : GatherHitOutcome.DamagedWood;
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
            case "darkoak": case "wooddarkoak": return "wood_dark_oak";
            case "poplar": return "wood";
            case "bush": return "wood";
            case "spruce": case "spruce008": case "fir": return "wood_fir";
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

    private void OnEnable()
    {
        dead = false;
        isShaking = false;
        lastDamageFrame = -1;
        currentHealth = MaxHealth;
        healthInitialized = true;
        if (hpUI == null)
            hpUI = GetComponentInChildren<TargetHPFollower>(true);
        if (hpUI != null)
        {
            hpUI.ConfigureForResource(this);
            hpUI.Hide();
        }
    }

    void Start()
    {
        if (!healthInitialized)
        {
            currentHealth = MaxHealth;
            healthInitialized = true;
        }

        // Chỉ bind UI nội bộ trên chính prefab này (không dùng FindFirstObjectByType toàn scene gây cướp UI).
        if (hpUI == null)
        {
            hpUI = GetComponentInChildren<TargetHPFollower>(true);
        }
        if (hpUI == null)
        {
            hpUI = TargetHPFollower.CreateRuntimeBar(this);
        }
        if (hpUI != null)
        {
            hpUI.ConfigureForResource(this);
        }
    }

    public void TakeDamage(float damage)
    {
        if (dead || !(damage > 0f) || lastDamageFrame == Time.frameCount) return;
        lastDamageFrame = Time.frameCount;

        float maxHp = MaxHealth;
        if (!healthInitialized || currentHealth <= 0f)
        {
            currentHealth = maxHp;
            healthInitialized = true;
        }
        currentHealth = Mathf.Clamp(currentHealth - damage, 0f, maxHp);

        // Kích hoạt hiệu ứng rung theo thông số trong ScriptableObject
        if (!isShaking && treeData != null && gameObject.activeInHierarchy)
        {
            StartCoroutine(ShakeTree());
        }

        // Cập nhật giao diện thanh máu ngay lập tức ở phát đánh đầu tiên
        if (hpUI == null)
        {
            hpUI = GetComponentInChildren<TargetHPFollower>(true) ?? TargetHPFollower.CreateRuntimeBar(this);
            if (hpUI != null) hpUI.ConfigureForResource(this);
        }
        if (hpUI != null)
        {
            hpUI.ShowHP(transform, currentHealth, maxHp);
        }
        OnHealthChanged?.Invoke(currentHealth, maxHp);

        if (currentHealth <= 0f)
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
        StopAllCoroutines();
        isShaking = false;
        if (hpUI != null) hpUI.Hide();
        OnDeath?.Invoke();
        SpawnLoot();

        // Notify pooled spawner if this resource is pool-managed so the spot stays depleted cleanly.
        var treeSpawner = GetComponentInParent<TreeSpawner>();
        if (treeSpawner != null && treeSpawner.MarkTreeDepleted(gameObject)) return;

        var oreManager = GetComponentInParent<OreManager>();
        if (oreManager != null && oreManager.MarkOreDepleted(gameObject)) return;

        var zoneSpawner = GetComponentInParent<PooledManagerZone>();
        if (zoneSpawner != null && zoneSpawner.MarkDepleted(gameObject)) return;

        var pooledSpawner = GetComponentInParent<PooledResourceSpawner>();
        if (pooledSpawner != null && pooledSpawner.MarkInstanceDepleted(gameObject)) return;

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
