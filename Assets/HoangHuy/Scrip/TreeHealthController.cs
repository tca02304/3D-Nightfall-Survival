using Nightfall.Stats;
using UnityEngine;
using UnityEngine.UI;

public class TreeHealthController : MonoBehaviour
{
    [Header("Cấu hình loại cây")]
    public float maxHealth = 100f; // Các loại cây khác nhau có thể chỉnh số này (Cây to = máu nhiều, cây nhỏ = máu ít)
    private float currentHealth;
    [SerializeField] private string resourceItemCode = "wood";
    private bool dead;
    public void TakeGatherHit(PlayerStatProvider player)
    {
        TakeGatherHitWithOutcome(player, out _);
    }

    public GatherHitOutcome TakeGatherHitWithOutcome(PlayerStatProvider player, out bool wasChunky)
    {
        wasChunky = false;
        if (player == null || dead) return GatherHitOutcome.Ignored;
        if (!player.TryRollGatherHit(resourceItemCode, out AttackRoll roll, out GatherValidationStatus status, out GatheringKind requiredKind, out int requiredMinTier))
        {
            if (status == GatherValidationStatus.WrongToolType || status == GatherValidationStatus.UnderTier)
            {
                string verb = requiredKind == GatheringKind.Pickaxe ? "mine" : "chop";
                string resName = ItemGameplayRules.GetResourceDisplayName(resourceItemCode);
                string reqTool = ItemGameplayRules.GetRequiredToolDisplay(requiredKind, requiredMinTier);
                GameplayFeedbackToastUI.ShowWarning($"Need {reqTool} to {verb} {resName}!");
                return GatherHitOutcome.Blocked;
            }
            return GatherHitOutcome.Ignored;
        }

        wasChunky = roll.chunky;
        TakeDamage(roll.damage);
        return requiredKind == GatheringKind.Pickaxe ? GatherHitOutcome.DamagedRock : GatherHitOutcome.DamagedWood;
    }

    [Header("UI References")]
    public GameObject healthCanvasObject; // Kéo Canvas chứa Slider vào đây
    public Slider healthSlider;

    [Header("Thời gian tự ẩn")]
    public float hideDelay = 3f; // Sau 3 giây không tương tác sẽ tự ẩn
    private float hideTimer;
    private bool isInteractActive = false;

    void Start()
    {
        currentHealth = maxHealth;
        if (healthSlider != null)
        {
            healthSlider.maxValue = maxHealth;
            healthSlider.value = currentHealth;
        }

        // Ban đầu ẩn thanh máu đi
        if (healthCanvasObject != null)
            healthCanvasObject.SetActive(false);
    }

    void Update()
    {
        // Đếm ngược thời gian để ẩn thanh máu
        if (isInteractActive)
        {
            hideTimer -= Time.deltaTime;
            if (hideTimer <= 0)
            {
                HideHealthBar();
            }
        }
    }

    // Hàm gọi khi MC tương tác/chặt vào cây
    public void TakeDamage(float damageAmount)
    {
        if (dead || !(damageAmount > 0f)) return;
        currentHealth -= damageAmount;
        currentHealth = Mathf.Clamp(currentHealth, 0, maxHealth);

        if (healthSlider != null)
        {
            healthSlider.value = currentHealth;
        }

        // Hiện thanh máu và reset thời gian đếm ngược
        ShowHealthBar();

        if (currentHealth <= 0)
        {
            Die();
        }
    }

    public void ShowHealthBar()
    {
        isInteractActive = true;
        hideTimer = hideDelay;
        if (healthCanvasObject != null)
            healthCanvasObject.SetActive(true);
    }

    public void HideHealthBar()
    {
        isInteractActive = false;
        if (healthCanvasObject != null)
            healthCanvasObject.SetActive(false);
    }

    void Die()
    {
        dead = true;
        // Xử lý khi cây hết máu (rơi gỗ, biến mất,...)
        Destroy(gameObject);
    }
}