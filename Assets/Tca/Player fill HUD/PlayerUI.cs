using Nightfall.Stats;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DucThanh
{
    public class PlayerUI : MonoBehaviour
    {
        [Header("Player Reference")]
        [SerializeField] private PlayerStats playerStats;

        [Header("Health UI")]
        [SerializeField] private Image healthFillImage;
        [SerializeField] private Image delayedHealthFillImage;
        [SerializeField] private TextMeshProUGUI healthText;

        [Header("Shield UI (Auto-hidden when MaxShield <= 0)")]
        [SerializeField] private GameObject shieldBarContainer;
        [SerializeField] private Image shieldFillImage;
        [SerializeField] private Image delayedShieldFillImage;
        [SerializeField] private TextMeshProUGUI shieldText;
        [SerializeField] private Color shieldFillColor = new Color(0.22f, 0.74f, 0.97f, 1f);

        [Header("White Damage Trail (#FFFFFF)")]
        [SerializeField] private Color delayedFillColor = Color.white;
        [SerializeField, Min(0f)] private float delayedWaitTime = CombatHitFeedback.DefaultDelayedWaitTime;
        [SerializeField, Min(0.1f)] private float delayedShrinkSpeed = CombatHitFeedback.DefaultDelayedShrinkSpeed;

        [Header("Hunger UI")]
        [SerializeField] private Image hungerFillImage;
        [SerializeField] private TextMeshProUGUI hungerText;

        [Header("Stamina UI")]
        [SerializeField] private Image staminaFillImage;
        [SerializeField] private TextMeshProUGUI staminaText;

        [Header("Settings")]
        [SerializeField] private float smoothSpeed = 10f;

        private float lastHealthRatio = 1f;
        private float delayedHealthRatio = 1f;
        private float delayedTimer = 0f;
        private bool healthInitialized = false;

        private float lastShieldRatio = 1f;
        private float delayedShieldRatio = 1f;
        private float delayedShieldTimer = 0f;
        private bool shieldInitialized = false;

        private float EffectiveWaitTime => Mathf.Max(0.45f, delayedWaitTime);
        private float EffectiveShrinkSpeed => Mathf.Clamp(delayedShrinkSpeed, 0.25f, 0.75f);

        private void Start()
        {
            if (playerStats == null)
            {
                playerStats = FindAnyObjectByType<PlayerStats>();
            }

            EnsureDelayedHealthFill();
            EnsureShieldBarUI();

            if (playerStats != null)
            {
                playerStats.OnStatsChanged += UpdateUI;
                SyncHealthImmediate(playerStats.HealthPercent);
                SyncShieldImmediate(playerStats.ShieldPercent);
                UpdateUI();
            }
            else
            {
                Debug.LogError("<color=red>[PlayerUI] Không tìm thấy PlayerStats trong Scene!</color>");
            }
        }

        private void OnDestroy()
        {
            if (playerStats != null)
            {
                playerStats.OnStatsChanged -= UpdateUI;
            }
        }

        private void EnsureDelayedHealthFill()
        {
            if (healthFillImage == null) return;

            if (delayedHealthFillImage == null)
            {
                Transform parent = healthFillImage.transform.parent;
                if (parent == null) return;

                Transform existing = parent.Find("DelayedHealthFill");
                if (existing != null)
                {
                    delayedHealthFillImage = existing.GetComponent<Image>();
                }
                else
                {
                    var go = new GameObject("DelayedHealthFill", typeof(RectTransform), typeof(Image));
                    go.layer = healthFillImage.gameObject.layer;
                    go.transform.SetParent(parent, false);
                    go.transform.SetSiblingIndex(healthFillImage.transform.GetSiblingIndex());

                    RectTransform srcRt = healthFillImage.rectTransform;
                    RectTransform dstRt = go.GetComponent<RectTransform>();
                    dstRt.anchorMin = Vector2.zero;
                    dstRt.anchorMax = Vector2.one;
                    dstRt.pivot = srcRt.pivot;
                    dstRt.offsetMin = Vector2.zero;
                    dstRt.offsetMax = Vector2.zero;
                    dstRt.localRotation = srcRt.localRotation;
                    dstRt.localScale = srcRt.localScale;

                    delayedHealthFillImage = go.GetComponent<Image>();
                }
            }

            if (delayedHealthFillImage != null)
            {
                CombatHitFeedback.EnforcePureWhiteFill(delayedHealthFillImage);
                delayedHealthFillImage.type = Image.Type.Filled;
                delayedHealthFillImage.fillMethod = Image.FillMethod.Horizontal;
                delayedHealthFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
                delayedHealthFillImage.fillClockwise = true;
                if (delayedHealthFillImage.transform.parent == healthFillImage.transform.parent &&
                    delayedHealthFillImage.transform.GetSiblingIndex() > healthFillImage.transform.GetSiblingIndex())
                {
                    delayedHealthFillImage.transform.SetSiblingIndex(healthFillImage.transform.GetSiblingIndex());
                }
            }
        }

        private void EnsureShieldBarUI()
        {
            if (shieldBarContainer == null && healthFillImage != null)
            {
                Transform bgTf = healthFillImage.transform.parent;
                Transform barRoot = bgTf != null && bgTf.parent != null ? bgTf.parent : bgTf;
                if (barRoot != null)
                {
                    Transform existing = barRoot.Find("ShieldBarContainer");
                    if (existing != null)
                    {
                        shieldBarContainer = existing.gameObject;
                        shieldFillImage = existing.Find("FillArea/ShieldFill")?.GetComponent<Image>();
                        delayedShieldFillImage = existing.Find("FillArea/DelayedShieldFill")?.GetComponent<Image>();
                        shieldText = existing.Find("ShieldText")?.GetComponent<TextMeshProUGUI>();
                    }
                    else
                    {
                        var container = new GameObject("ShieldBarContainer", typeof(RectTransform), typeof(Image));
                        container.layer = healthFillImage.gameObject.layer;
                        container.transform.SetParent(barRoot, false);
                        var cRt = (RectTransform)container.transform;
                        // Compact sky-blue Shield bar cleanly stacked right above the Health bar
                        cRt.anchorMin = new Vector2(0f, 0.79f);
                        cRt.anchorMax = new Vector2(1f, 1.15f);
                        cRt.pivot = new Vector2(0.5f, 0f);
                        cRt.offsetMin = Vector2.zero;
                        cRt.offsetMax = Vector2.zero;

                        var bgImg = container.GetComponent<Image>();
                        bgImg.sprite = CombatHitFeedback.GetPureWhiteSprite();
                        bgImg.color = new Color(0.05f, 0.09f, 0.14f, 0.90f);
                        bgImg.raycastTarget = false;

                        var fillArea = new GameObject("FillArea", typeof(RectTransform));
                        fillArea.layer = container.layer;
                        fillArea.transform.SetParent(container.transform, false);
                        var faRt = (RectTransform)fillArea.transform;
                        faRt.anchorMin = Vector2.zero;
                        faRt.anchorMax = Vector2.one;
                        faRt.offsetMin = new Vector2(2f, 2f);
                        faRt.offsetMax = new Vector2(-2f, -2f);

                        var delayedGo = new GameObject("DelayedShieldFill", typeof(RectTransform), typeof(Image));
                        delayedGo.layer = container.layer;
                        delayedGo.transform.SetParent(fillArea.transform, false);
                        var dRt = (RectTransform)delayedGo.transform;
                        dRt.anchorMin = Vector2.zero;
                        dRt.anchorMax = Vector2.one;
                        dRt.offsetMin = Vector2.zero;
                        dRt.offsetMax = Vector2.zero;
                        delayedShieldFillImage = delayedGo.GetComponent<Image>();

                        var fillGo = new GameObject("ShieldFill", typeof(RectTransform), typeof(Image));
                        fillGo.layer = container.layer;
                        fillGo.transform.SetParent(fillArea.transform, false);
                        var fRt = (RectTransform)fillGo.transform;
                        fRt.anchorMin = Vector2.zero;
                        fRt.anchorMax = Vector2.one;
                        fRt.offsetMin = Vector2.zero;
                        fRt.offsetMax = Vector2.zero;
                        shieldFillImage = fillGo.GetComponent<Image>();
                        shieldFillImage.sprite = CombatHitFeedback.GetPureWhiteSprite();
                        shieldFillImage.type = Image.Type.Filled;
                        shieldFillImage.fillMethod = Image.FillMethod.Horizontal;
                        shieldFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
                        shieldFillImage.color = shieldFillColor;
                        shieldFillImage.raycastTarget = false;

                        var txtGo = new GameObject("ShieldText", typeof(RectTransform), typeof(TextMeshProUGUI));
                        txtGo.layer = container.layer;
                        txtGo.transform.SetParent(container.transform, false);
                        var tRt = (RectTransform)txtGo.transform;
                        tRt.anchorMin = Vector2.zero;
                        tRt.anchorMax = Vector2.one;
                        tRt.offsetMin = Vector2.zero;
                        tRt.offsetMax = Vector2.zero;
                        shieldText = txtGo.GetComponent<TextMeshProUGUI>();
                        if (healthText != null && healthText.font != null) shieldText.font = healthText.font;
                        shieldText.fontSize = healthText != null ? Mathf.Clamp(healthText.fontSize * 0.72f, 13f, 20f) : 16f;
                        shieldText.fontStyle = FontStyles.Bold;
                        shieldText.color = Color.white;
                        shieldText.alignment = TextAlignmentOptions.Center;
                        shieldText.textWrappingMode = TextWrappingModes.NoWrap;
                        shieldText.raycastTarget = false;

                        shieldBarContainer = container;
                    }
                }
            }

            if (delayedShieldFillImage != null)
            {
                CombatHitFeedback.EnforcePureWhiteFill(delayedShieldFillImage);
                delayedShieldFillImage.type = Image.Type.Filled;
                delayedShieldFillImage.fillMethod = Image.FillMethod.Horizontal;
                delayedShieldFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
                delayedShieldFillImage.fillClockwise = true;
            }
            if (shieldFillImage != null)
            {
                if (shieldFillImage.sprite == null)
                    shieldFillImage.sprite = CombatHitFeedback.GetPureWhiteSprite();
                shieldFillImage.type = Image.Type.Filled;
                shieldFillImage.fillMethod = Image.FillMethod.Horizontal;
                shieldFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
                shieldFillImage.color = shieldFillColor;
                shieldFillImage.raycastTarget = false;
            }
        }

        private void SyncHealthImmediate(float ratio)
        {
            ratio = Mathf.Clamp01(ratio);
            lastHealthRatio = ratio;
            delayedHealthRatio = ratio;
            delayedTimer = 0f;
            healthInitialized = true;
            ApplyFill(healthFillImage, ratio);
            ApplyFill(delayedHealthFillImage, ratio);
        }

        private void SyncShieldImmediate(float ratio)
        {
            ratio = Mathf.Clamp01(ratio);
            lastShieldRatio = ratio;
            delayedShieldRatio = ratio;
            delayedShieldTimer = 0f;
            shieldInitialized = true;
            ApplyFill(shieldFillImage, ratio);
            ApplyFill(delayedShieldFillImage, ratio);
        }

        private void Update()
        {
            if (playerStats == null) return;

            UpdateHealthBar();
            UpdateShieldBar();

            if (hungerFillImage != null)
                hungerFillImage.fillAmount = Mathf.Lerp(hungerFillImage.fillAmount, playerStats.HungerPercent, Time.deltaTime * smoothSpeed);

            if (staminaFillImage != null)
                staminaFillImage.fillAmount = Mathf.Lerp(staminaFillImage.fillAmount, playerStats.StaminaPercent, Time.deltaTime * smoothSpeed);
        }

        private void UpdateHealthBar()
        {
            float targetHealth = playerStats.HealthPercent;
            if (!healthInitialized)
            {
                SyncHealthImmediate(targetHealth);
                return;
            }

            if (targetHealth < lastHealthRatio - 0.0001f)
            {
                delayedHealthRatio = Mathf.Max(delayedHealthRatio, lastHealthRatio);
                delayedTimer = EffectiveWaitTime;
                ApplyFill(healthFillImage, targetHealth);
            }
            else if (targetHealth > lastHealthRatio + 0.0001f)
            {
                float next = Mathf.Lerp(GetCurrentFill(healthFillImage, lastHealthRatio), targetHealth, Time.unscaledDeltaTime * smoothSpeed);
                ApplyFill(healthFillImage, next);
                if (next > delayedHealthRatio)
                    delayedHealthRatio = next;
            }
            else
            {
                ApplyFill(healthFillImage, targetHealth);
            }

            lastHealthRatio = targetHealth;

            if (delayedHealthRatio > targetHealth)
            {
                if (delayedTimer > 0f)
                {
                    delayedTimer -= Time.unscaledDeltaTime;
                }
                else
                {
                    delayedHealthRatio = Mathf.MoveTowards(delayedHealthRatio, targetHealth, EffectiveShrinkSpeed * Time.unscaledDeltaTime);
                }
            }
            else
            {
                delayedHealthRatio = targetHealth;
            }

            ApplyFill(delayedHealthFillImage, delayedHealthRatio);
        }

        private void UpdateShieldBar()
        {
            bool hasShield = playerStats.MaxShield > 0.01f;
            if (shieldBarContainer != null && shieldBarContainer.activeSelf != hasShield)
                shieldBarContainer.SetActive(hasShield);

            if (!hasShield)
            {
                shieldInitialized = false;
                return;
            }

            float targetShield = playerStats.ShieldPercent;
            if (!shieldInitialized)
            {
                SyncShieldImmediate(targetShield);
                return;
            }

            if (targetShield < lastShieldRatio - 0.0001f)
            {
                delayedShieldRatio = Mathf.Max(delayedShieldRatio, lastShieldRatio);
                delayedShieldTimer = EffectiveWaitTime;
                ApplyFill(shieldFillImage, targetShield);
            }
            else if (targetShield > lastShieldRatio + 0.0001f)
            {
                float next = Mathf.Lerp(GetCurrentFill(shieldFillImage, lastShieldRatio), targetShield, Time.unscaledDeltaTime * smoothSpeed);
                ApplyFill(shieldFillImage, next);
                if (next > delayedShieldRatio)
                    delayedShieldRatio = next;
            }
            else
            {
                ApplyFill(shieldFillImage, targetShield);
            }

            lastShieldRatio = targetShield;

            if (delayedShieldRatio > targetShield)
            {
                if (delayedShieldTimer > 0f)
                {
                    delayedShieldTimer -= Time.unscaledDeltaTime;
                }
                else
                {
                    delayedShieldRatio = Mathf.MoveTowards(delayedShieldRatio, targetShield, EffectiveShrinkSpeed * Time.unscaledDeltaTime);
                }
            }
            else
            {
                delayedShieldRatio = targetShield;
            }

            ApplyFill(delayedShieldFillImage, delayedShieldRatio);
        }

        public void UpdateUI()
        {
            if (playerStats == null) return;

            if (healthInitialized)
            {
                float targetHealth = playerStats.HealthPercent;
                if (targetHealth < lastHealthRatio - 0.0001f)
                {
                    delayedHealthRatio = Mathf.Max(delayedHealthRatio, lastHealthRatio);
                    delayedTimer = EffectiveWaitTime;
                    lastHealthRatio = targetHealth;
                    ApplyFill(healthFillImage, targetHealth);
                    ApplyFill(delayedHealthFillImage, delayedHealthRatio);
                }
            }

            bool hasShield = playerStats.MaxShield > 0.01f;
            if (shieldBarContainer != null && shieldBarContainer.activeSelf != hasShield)
                shieldBarContainer.SetActive(hasShield);

            if (hasShield)
            {
                float targetShield = playerStats.ShieldPercent;
                if (!shieldInitialized)
                {
                    SyncShieldImmediate(targetShield);
                }
                else if (targetShield < lastShieldRatio - 0.0001f)
                {
                    delayedShieldRatio = Mathf.Max(delayedShieldRatio, lastShieldRatio);
                    delayedShieldTimer = EffectiveWaitTime;
                    lastShieldRatio = targetShield;
                    ApplyFill(shieldFillImage, targetShield);
                    ApplyFill(delayedShieldFillImage, delayedShieldRatio);
                }

                if (shieldText != null)
                    shieldText.text = $"{Mathf.CeilToInt(playerStats.CurrentShield)}/{Mathf.CeilToInt(playerStats.MaxShield)}";
            }

            if (healthText != null) healthText.text = $"{Mathf.CeilToInt(playerStats.CurrentHealth)}/{Mathf.CeilToInt(playerStats.MaxHealth)}";
            if (hungerText != null) hungerText.text = $"{Mathf.CeilToInt(playerStats.CurrentHunger)}/{Mathf.CeilToInt(playerStats.MaxHunger)}";
            if (staminaText != null) staminaText.text = $"{Mathf.CeilToInt(playerStats.CurrentStamina)}/{Mathf.CeilToInt(playerStats.MaxStamina)}";
        }

        private static float GetCurrentFill(Image img, float fallback)
        {
            if (img == null) return fallback;
            return img.type == Image.Type.Filled ? img.fillAmount : img.rectTransform.anchorMax.x;
        }

        private static void ApplyFill(Image img, float ratio)
        {
            if (img == null) return;
            ratio = Mathf.Clamp01(ratio);
            if (img.type == Image.Type.Filled)
            {
                img.fillAmount = ratio;
            }
            else
            {
                RectTransform rt = img.rectTransform;
                rt.anchorMax = new Vector2(ratio, rt.anchorMax.y);
                rt.offsetMax = new Vector2(0f, rt.offsetMax.y);
            }
        }
    }
}
