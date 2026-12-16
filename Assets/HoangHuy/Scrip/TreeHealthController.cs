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
        if (player == null || dead || player.HeldItem == null) return GatherHitOutcome.Ignored;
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

    [Header("Thời gian tự ẩn & Vệt máu trắng")]
    public float hideDelay = 3f; // Sau 3 giây không tương tác sẽ tự ẩn
    [SerializeField, Min(0f)] private float delayedWaitTime = CombatHitFeedback.DefaultDelayedWaitTime;
    [SerializeField, Min(0.1f)] private float delayedShrinkSpeed = CombatHitFeedback.DefaultDelayedShrinkSpeed;

    private float hideTimer;
    private bool isInteractActive = false;
    private bool healthInitialized = false;
    private Image delayedFillImage;
    private float currentRatio = 1f;
    private float delayedRatio = 1f;
    private float delayedTimer = 0f;

    private void Awake()
    {
        EnsureHealthReferences();
        if (!healthInitialized)
        {
            currentHealth = Mathf.Max(1f, maxHealth);
            healthInitialized = true;
        }
    }

    void Start()
    {
        EnsureHealthReferences();
        if (!healthInitialized)
        {
            currentHealth = Mathf.Max(1f, maxHealth);
            healthInitialized = true;
        }
        if (healthSlider != null)
        {
            healthSlider.minValue = 0f;
            healthSlider.maxValue = Mathf.Max(1f, maxHealth);
            healthSlider.value = currentHealth;
        }

        // Chỉ ẩn thanh máu lúc mới khởi tạo nếu chưa bị đánh ở frame đầu
        if (!isInteractActive && healthCanvasObject != null)
            healthCanvasObject.SetActive(false);
    }

    private void EnsureHealthReferences()
    {
        if (healthCanvasObject == null)
        {
            var canvas = GetComponentInChildren<Canvas>(true);
            if (canvas != null) healthCanvasObject = canvas.gameObject;
        }
        if (healthSlider == null && healthCanvasObject != null)
        {
            healthSlider = healthCanvasObject.GetComponentInChildren<Slider>(true);
        }
        if (delayedFillImage == null && healthSlider != null && healthSlider.fillRect != null)
        {
            Transform parent = healthSlider.fillRect.parent;
            if (parent != null)
            {
                Transform existing = parent.Find("DelayedHealthFill");
                if (existing != null)
                {
                    delayedFillImage = existing.GetComponent<Image>();
                }
                else
                {
                    var go = new GameObject("DelayedHealthFill", typeof(RectTransform), typeof(Image));
                    go.layer = healthSlider.fillRect.gameObject.layer;
                    go.transform.SetParent(parent, false);
                    go.transform.SetSiblingIndex(healthSlider.fillRect.GetSiblingIndex());
                    var rt = (RectTransform)go.transform;
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;
                    delayedFillImage = go.GetComponent<Image>();
                }
                CombatHitFeedback.EnforcePureWhiteFill(delayedFillImage);
            }
        }
    }

    void Update()
    {
        if (isInteractActive)
        {
            if (delayedFillImage != null)
            {
                if (delayedRatio > currentRatio)
                {
                    if (delayedTimer > 0f) delayedTimer -= Time.unscaledDeltaTime;
                    else delayedRatio = Mathf.MoveTowards(delayedRatio, currentRatio, delayedShrinkSpeed * Time.unscaledDeltaTime);
                }
                else
                {
                    delayedRatio = currentRatio;
                }
                RectTransform drt = delayedFillImage.rectTransform;
                drt.anchorMin = Vector2.zero;
                drt.anchorMax = new Vector2(Mathf.Clamp01(delayedRatio), 1f);
                drt.offsetMin = Vector2.zero;
                drt.offsetMax = Vector2.zero;
            }

            // Đếm ngược thời gian để ẩn thanh máu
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
        EnsureHealthReferences();

        float safeMax = Mathf.Max(1f, maxHealth);
        if (!healthInitialized)
        {
            currentHealth = safeMax;
            healthInitialized = true;
        }

        float prevRatio = Mathf.Clamp01(currentHealth / safeMax);
        currentHealth = Mathf.Clamp(currentHealth - damageAmount, 0f, safeMax);
        float nextRatio = Mathf.Clamp01(currentHealth / safeMax);

        if (nextRatio < prevRatio - 0.0001f)
        {
            delayedRatio = Mathf.Max(delayedRatio, prevRatio);
            delayedTimer = Mathf.Max(0.45f, delayedWaitTime);
        }
        currentRatio = nextRatio;

        // Hiện thanh máu TRƯỚC khi cập nhật slider để hiển thị ngay từ phát đánh đầu tiên
        ShowHealthBar();

        if (healthSlider != null)
        {
            healthSlider.minValue = 0f;
            healthSlider.maxValue = safeMax;
            healthSlider.value = currentHealth;
        }
        if (delayedFillImage != null)
        {
            CombatHitFeedback.EnforcePureWhiteFill(delayedFillImage);
            RectTransform drt = delayedFillImage.rectTransform;
            drt.anchorMin = Vector2.zero;
            drt.anchorMax = new Vector2(Mathf.Clamp01(delayedRatio), 1f);
            drt.offsetMin = Vector2.zero;
            drt.offsetMax = Vector2.zero;
        }

        if (currentHealth <= 0f)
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
