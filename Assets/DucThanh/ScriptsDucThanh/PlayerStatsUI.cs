using Nightfall.Stats;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace DucThanh
{
    public class PlayerStatsUI : MonoBehaviour
    {
        [Header("Target Player")]
        [Tooltip("Tham chiếu đến PlayerStats. Nếu để trống sẽ tự tìm")]
        [SerializeField] private PlayerStats playerStats;

        [Header("Health UI")]
        [SerializeField] private Image healthBarFill;
        [SerializeField] private Image delayedHealthFill;
        [SerializeField] private Slider healthSlider;
        [SerializeField] private TextMeshProUGUI healthText;

        [Header("Shield UI (Auto-hidden when MaxShield <= 0)")]
        [SerializeField] private GameObject shieldBarContainer;
        [SerializeField] private Image shieldBarFill;
        [SerializeField] private Image delayedShieldFill;
        [SerializeField] private TextMeshProUGUI shieldText;

        [Header("White Damage Trail (#FFFFFF)")]
        [SerializeField] private Color delayedFillColor = Color.white;
        [SerializeField, Min(0f)] private float delayedWaitTime = CombatHitFeedback.DefaultDelayedWaitTime;
        [SerializeField, Min(0.1f)] private float delayedShrinkSpeed = CombatHitFeedback.DefaultDelayedShrinkSpeed;

        [Header("Hunger UI")]
        [SerializeField] private Image hungerBarFill;
        [SerializeField] private Slider hungerSlider;
        [SerializeField] private TextMeshProUGUI hungerText;

        [Header("Stamina UI")]
        [SerializeField] private Image staminaBarFill;
        [SerializeField] private Slider staminaSlider;
        [SerializeField] private TextMeshProUGUI staminaText;

        [Header("Optional Smooth Animation")]
        [SerializeField] private bool smoothTransition = true;
        [SerializeField] private float smoothSpeed = 10f;

        private float currentHealthRatio = 1f;
        private float delayedHealthRatio = 1f;
        private float delayedWaitTimer = 0f;
        private float currentShieldRatio = 1f;
        private float delayedShieldRatio = 1f;
        private float delayedShieldTimer = 0f;
        private float currentHungerRatio = 1f;
        private float currentStaminaRatio = 1f;

        private float EffectiveWaitTime => Mathf.Max(0.45f, delayedWaitTime);
        private float EffectiveShrinkSpeed => Mathf.Clamp(delayedShrinkSpeed, 0.25f, 0.75f);

        private void Start()
        {
            if (playerStats == null)
            {
                playerStats = Object.FindFirstObjectByType<PlayerStats>();
            }

            EnsureDelayedHealthFill();

            if (playerStats != null)
            {
                currentHealthRatio = playerStats.HealthPercent;
                delayedHealthRatio = currentHealthRatio;
                currentHungerRatio = playerStats.HungerPercent;
                currentStaminaRatio = playerStats.StaminaPercent;
                UpdateUI(true);
            }
        }

        private void EnsureDelayedHealthFill()
        {
            if (healthBarFill == null) return;
            if (delayedHealthFill == null && healthBarFill.transform.parent != null)
            {
                Transform existing = healthBarFill.transform.parent.Find("DelayedHealthFill");
                if (existing != null)
                {
                    delayedHealthFill = existing.GetComponent<Image>();
                }
                else
                {
                    var go = new GameObject("DelayedHealthFill", typeof(RectTransform), typeof(Image));
                    go.layer = healthBarFill.gameObject.layer;
                    go.transform.SetParent(healthBarFill.transform.parent, false);
                    go.transform.SetSiblingIndex(healthBarFill.transform.GetSiblingIndex());
                    RectTransform srcRt = healthBarFill.rectTransform;
                    RectTransform dstRt = go.GetComponent<RectTransform>();
                    dstRt.anchorMin = srcRt.anchorMin;
                    dstRt.anchorMax = srcRt.anchorMax;
                    dstRt.pivot = srcRt.pivot;
                    dstRt.anchoredPosition = srcRt.anchoredPosition;
                    dstRt.sizeDelta = srcRt.sizeDelta;
                    delayedHealthFill = go.GetComponent<Image>();
                    delayedHealthFill.sprite = healthBarFill.sprite;
                    delayedHealthFill.type = Image.Type.Filled;
                    delayedHealthFill.fillMethod = healthBarFill.fillMethod;
                    delayedHealthFill.fillOrigin = healthBarFill.fillOrigin;
                }
            }
            if (delayedHealthFill != null)
            {
                CombatHitFeedback.EnforcePureWhiteFill(delayedHealthFill);
                delayedHealthFill.type = Image.Type.Filled;
                delayedHealthFill.fillMethod = Image.FillMethod.Horizontal;
                delayedHealthFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            }
            if (delayedShieldFill != null)
            {
                CombatHitFeedback.EnforcePureWhiteFill(delayedShieldFill);
                delayedShieldFill.type = Image.Type.Filled;
                delayedShieldFill.fillMethod = Image.FillMethod.Horizontal;
                delayedShieldFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            }
        }

        private void Update()
        {
            if (playerStats == null)
            {
                playerStats = Object.FindFirstObjectByType<PlayerStats>();
                if (playerStats == null) return;
            }

            UpdateUI(!smoothTransition);
        }

        private void UpdateUI(bool instant)
        {
            float targetHealth = playerStats.HealthPercent;
            float targetHunger = playerStats.HungerPercent;
            float targetStamina = playerStats.StaminaPercent;

            if (instant)
            {
                currentHealthRatio = targetHealth;
                delayedHealthRatio = targetHealth;
                delayedWaitTimer = 0f;
                currentShieldRatio = playerStats.ShieldPercent;
                delayedShieldRatio = currentShieldRatio;
                delayedShieldTimer = 0f;
                currentHungerRatio = targetHunger;
                currentStaminaRatio = targetStamina;
            }
            else
            {
                if (targetHealth < currentHealthRatio - 0.0001f)
                {
                    delayedHealthRatio = Mathf.Max(delayedHealthRatio, currentHealthRatio);
                    delayedWaitTimer = EffectiveWaitTime;
                    currentHealthRatio = targetHealth;
                }
                else
                {
                    currentHealthRatio = Mathf.Lerp(currentHealthRatio, targetHealth, smoothSpeed * Time.deltaTime);
                    if (currentHealthRatio > delayedHealthRatio) delayedHealthRatio = currentHealthRatio;
                }

                if (delayedHealthRatio > targetHealth)
                {
                    if (delayedWaitTimer > 0f) delayedWaitTimer -= Time.unscaledDeltaTime;
                    else delayedHealthRatio = Mathf.MoveTowards(delayedHealthRatio, targetHealth, EffectiveShrinkSpeed * Time.unscaledDeltaTime);
                }
                else
                {
                    delayedHealthRatio = targetHealth;
                }

                float targetShield = playerStats.ShieldPercent;
                if (targetShield < currentShieldRatio - 0.0001f)
                {
                    delayedShieldRatio = Mathf.Max(delayedShieldRatio, currentShieldRatio);
                    delayedShieldTimer = EffectiveWaitTime;
                    currentShieldRatio = targetShield;
                }
                else
                {
                    currentShieldRatio = Mathf.Lerp(currentShieldRatio, targetShield, smoothSpeed * Time.deltaTime);
                    if (currentShieldRatio > delayedShieldRatio) delayedShieldRatio = currentShieldRatio;
                }

                if (delayedShieldRatio > targetShield)
                {
                    if (delayedShieldTimer > 0f) delayedShieldTimer -= Time.unscaledDeltaTime;
                    else delayedShieldRatio = Mathf.MoveTowards(delayedShieldRatio, targetShield, EffectiveShrinkSpeed * Time.unscaledDeltaTime);
                }
                else
                {
                    delayedShieldRatio = targetShield;
                }

                currentHungerRatio = Mathf.Lerp(currentHungerRatio, targetHunger, smoothSpeed * Time.deltaTime);
                currentStaminaRatio = Mathf.Lerp(currentStaminaRatio, targetStamina, smoothSpeed * Time.deltaTime);
            }

            // Cập nhật thanh Shield (tự ẩn khi MaxShield == 0)
            bool hasShield = playerStats.MaxShield > 0.01f;
            if (shieldBarContainer != null && shieldBarContainer.activeSelf != hasShield)
                shieldBarContainer.SetActive(hasShield);
            if (hasShield)
            {
                if (delayedShieldFill != null) { delayedShieldFill.type = Image.Type.Filled; delayedShieldFill.fillAmount = delayedShieldRatio; }
                if (shieldBarFill != null) { shieldBarFill.type = Image.Type.Filled; shieldBarFill.fillAmount = currentShieldRatio; }
                if (shieldText != null) shieldText.text = $"{Mathf.CeilToInt(playerStats.CurrentShield)} / {Mathf.CeilToInt(playerStats.MaxShield)}";
            }

            // Cập nhật thanh Máu (Health) + vệt trắng tụt máu phía sau
            if (delayedHealthFill != null)
            {
                if (delayedHealthFill.type != Image.Type.Filled) delayedHealthFill.type = Image.Type.Filled;
                delayedHealthFill.fillAmount = delayedHealthRatio;
            }
            if (healthBarFill != null)
            {
                if (healthBarFill.type != Image.Type.Filled) healthBarFill.type = Image.Type.Filled;
                healthBarFill.fillAmount = currentHealthRatio;
            }
            if (healthSlider != null) healthSlider.value = currentHealthRatio;
            if (healthText != null) healthText.text = $"{Mathf.CeilToInt(playerStats.CurrentHealth)} / {Mathf.CeilToInt(playerStats.MaxHealth)}";

            // Cập nhật thanh Đói (Hunger)
            if (hungerBarFill != null)
            {
                if (hungerBarFill.type != Image.Type.Filled) hungerBarFill.type = Image.Type.Filled;
                hungerBarFill.fillAmount = currentHungerRatio;
            }
            if (hungerSlider != null) hungerSlider.value = currentHungerRatio;
            if (hungerText != null) hungerText.text = $"{Mathf.CeilToInt(playerStats.CurrentHunger)} / {Mathf.CeilToInt(playerStats.MaxHunger)}";

            // Cập nhật thanh Thể lực (Stamina)
            if (staminaBarFill != null)
            {
                if (staminaBarFill.type != Image.Type.Filled) staminaBarFill.type = Image.Type.Filled;
                staminaBarFill.fillAmount = currentStaminaRatio;
            }
            if (staminaSlider != null) staminaSlider.value = currentStaminaRatio;
            if (staminaText != null) staminaText.text = $"{Mathf.CeilToInt(playerStats.CurrentStamina)} / {Mathf.CeilToInt(playerStats.MaxStamina)}";
        }

        public void SetPlayerStats(PlayerStats stats)
        {
            playerStats = stats;
        }
    }
}
