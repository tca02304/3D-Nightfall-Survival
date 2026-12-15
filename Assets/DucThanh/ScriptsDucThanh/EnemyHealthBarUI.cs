using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Nightfall.Stats;

namespace DucThanh
{
    /// <summary>
    /// Controller cập nhật UI thanh máu World-Space cho quái vật từ EnemyStats và xoay mặt về phía Camera (Billboard).
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyHealthBarUI : MonoBehaviour, IWorldSpaceBillboard
    {
        [Header("References")]
        [SerializeField] private EnemyStats enemyStats;
        [SerializeField] private Canvas targetCanvas;
        [SerializeField] private RectTransform barContainer;
        [SerializeField] private Image healthFillImage;
        [SerializeField] private Image delayedFillImage;
        [SerializeField] private Image hitFlashImage;
        [SerializeField] private TMP_Text hpText;

        [Header("Billboard Settings")]
        [SerializeField] private bool billboardToCamera = true;
        [SerializeField] private bool lockYRotationOnly = false;

        [Header("Fill Animation & Hit Feedback")]
        [SerializeField] private bool smoothFill = false;
        [SerializeField] private float fillSmoothSpeed = 12f;
        [SerializeField] private float delayedFillSpeed = CombatHitFeedback.DefaultDelayedShrinkSpeed;
        [SerializeField] private float delayedFillWaitTime = CombatHitFeedback.DefaultDelayedWaitTime;
        [SerializeField] private Color delayedFillColor = Color.white;
        [SerializeField] private float hitFlashDuration = 0.14f;
        [SerializeField] private float hitPunchScale = 1.07f;
        [SerializeField] private float hitPunchRecoverSpeed = 10f;

        [Header("Colors")]
        [SerializeField] private bool useHealthColorGradient = false;
        [SerializeField] private Color fullHealthColor = new Color(0.92f, 0.15f, 0.20f, 1f);
        [SerializeField] private Color bossHealthColor = new Color(0.92f, 0.14f, 0.22f, 1f);
        [SerializeField] private Color eliteHealthColor = new Color(0.75f, 0.18f, 0.92f, 1f);
        [SerializeField] private Color midHealthColor = new Color(0.95f, 0.55f, 0.10f, 1f);
        [SerializeField] private Color lowHealthColor = new Color(0.65f, 0.05f, 0.05f, 1f);

        [Header("Visibility & Display")]
        [SerializeField] private bool hideForBoss = true;
        [SerializeField] private bool hideWhenFullHealth = false;
        [SerializeField] private bool hideOnDeath = true;
        [SerializeField] private float maxVisibleDistance = 0f;
        [SerializeField] private bool showHealthNumbers = true;

        private bool ShouldHideForBoss => hideForBoss && enemyStats != null && enemyStats.IsBoss;

        private Camera targetCamera;
        private bool isSubscribed = false;
        private float targetRatio = 1f;
        private float currentFillRatio = 1f;
        private float delayedFillRatio = 1f;
        private float delayTimer = 0f;
        private float hitFlashTimer = 0f;
        private float currentPunchScale = 1f;
        private bool hasInitializedStats = false;
        private bool registeredBillboard = false;

        public Transform BillboardTransform => transform;
        public bool LockYRotationOnly => lockYRotationOnly;
        public bool IsBillboardActive => billboardToCamera && !ShouldHideForBoss && isActiveAndEnabled && (targetCanvas == null || targetCanvas.enabled);

        public void OnBillboardUpdated(Camera cam)
        {
            if (cam != null) targetCamera = cam;
        }

        private void Awake()
        {
            if (enemyStats == null)
            {
                enemyStats = GetComponentInParent<EnemyStats>();
            }

            if (targetCanvas == null)
            {
                targetCanvas = GetComponent<Canvas>();
            }

            targetCamera = Camera.main;
            EnsureDelayedFillImage();
            SetHitFlashAlpha(0f);

            if (ShouldHideForBoss && targetCanvas != null)
            {
                targetCanvas.enabled = false;
            }
        }

        private void OnEnable()
        {
            SubscribeToStats();
            if (billboardToCamera && !registeredBillboard)
            {
                WorldSpaceBillboardManager.Register(this);
                registeredBillboard = true;
            }

            if (targetCanvas != null)
            {
                targetCanvas.enabled = !ShouldHideForBoss && (enemyStats == null || !enemyStats.IsDead);
            }

            if (enemyStats != null && enemyStats.MaxHealth > 0f)
            {
                SyncImmediate(enemyStats.CurrentHealth, enemyStats.MaxHealth);
            }
        }

        private void Start()
        {
            if (enemyStats == null)
            {
                enemyStats = GetComponentInParent<EnemyStats>();
                SubscribeToStats();
            }

            if (enemyStats != null && enemyStats.MaxHealth > 0f)
            {
                SyncImmediate(enemyStats.CurrentHealth, enemyStats.MaxHealth);
            }
        }

        private void OnDisable()
        {
            UnsubscribeFromStats();
            if (registeredBillboard)
            {
                WorldSpaceBillboardManager.Unregister(this);
                registeredBillboard = false;
            }
        }

        private void SubscribeToStats()
        {
            if (enemyStats == null || isSubscribed) return;

            enemyStats.OnHealthChanged += HandleHealthChanged;
            enemyStats.OnDeath += HandleDeath;
            isSubscribed = true;
        }

        private void UnsubscribeFromStats()
        {
            if (enemyStats == null || !isSubscribed) return;

            enemyStats.OnHealthChanged -= HandleHealthChanged;
            enemyStats.OnDeath -= HandleDeath;
            isSubscribed = false;
        }

        private void SyncImmediate(float current, float max)
        {
            float ratio = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            targetRatio = ratio;
            currentFillRatio = ratio;
            delayedFillRatio = ratio;
            delayTimer = 0f;
            hitFlashTimer = 0f;
            currentPunchScale = 1f;
            hasInitializedStats = true;

            if (barContainer != null)
            {
                barContainer.localScale = Vector3.one;
            }
            SetHitFlashAlpha(0f);

            ApplyFill(healthFillImage, currentFillRatio);
            ApplyFill(delayedFillImage, delayedFillRatio);
            UpdateFillColor(currentFillRatio);
            UpdateHealthText(current, max);
            UpdateVisibility();
        }

        private void HandleHealthChanged(float current, float max)
        {
            float newRatio = max > 0f ? Mathf.Clamp01(current / max) : 0f;

            if (!hasInitializedStats || (enemyStats != null && !enemyStats.IsDead && newRatio >= targetRatio && Mathf.Approximately(targetRatio, 0f)))
            {
                SyncImmediate(current, max);
                return;
            }

            if (newRatio < targetRatio)
            {
                // Snap primary HP bar immediately while holding pure-white trail at previous HP level.
                delayedFillRatio = Mathf.Max(delayedFillRatio, targetRatio);
                delayTimer = Mathf.Max(0.45f, delayedFillWaitTime);
                hitFlashTimer = hitFlashDuration;
                currentPunchScale = Mathf.Max(1f, hitPunchScale);
                currentFillRatio = newRatio;
                ApplyFill(healthFillImage, currentFillRatio);
                ApplyFill(delayedFillImage, delayedFillRatio);
            }
            else if (newRatio > delayedFillRatio)
            {
                delayedFillRatio = newRatio;
            }

            targetRatio = newRatio;
            if (!smoothFill || newRatio < currentFillRatio)
            {
                currentFillRatio = targetRatio;
                ApplyFill(healthFillImage, currentFillRatio);
            }

            UpdateFillColor(currentFillRatio);
            UpdateHealthText(current, max);
            UpdateVisibility();
        }

        private void HandleDeath()
        {
            targetRatio = 0f;
            currentFillRatio = 0f;
            delayedFillRatio = 0f;
            delayTimer = 0f;
            hitFlashTimer = 0f;
            currentPunchScale = 1f;

            SetHitFlashAlpha(0f);
            if (barContainer != null)
            {
                barContainer.localScale = Vector3.one;
            }

            ApplyFill(healthFillImage, 0f);
            ApplyFill(delayedFillImage, 0f);
            UpdateFillColor(0f);

            float max = enemyStats != null ? enemyStats.MaxHealth : 100f;
            UpdateHealthText(0f, max);
            UpdateVisibility();
        }

        private void LateUpdate()
        {
            if (ShouldHideForBoss)
            {
                if (targetCanvas != null && targetCanvas.enabled)
                {
                    targetCanvas.enabled = false;
                }
                return;
            }

            if (targetCamera == null)
            {
                targetCamera = WorldSpaceBillboardManager.GetActiveCamera();
            }

            if (billboardToCamera && !registeredBillboard && targetCamera != null)
            {
                if (!lockYRotationOnly)
                {
                    transform.rotation = targetCamera.transform.rotation;
                }
                else
                {
                    Vector3 forward = targetCamera.transform.forward;
                    forward.y = 0f;
                    if (forward.sqrMagnitude > 0.0001f)
                    {
                        transform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
                    }
                }
            }

            UpdateVisibility();

            if (smoothFill)
            {
                currentFillRatio = Mathf.MoveTowards(currentFillRatio, targetRatio, fillSmoothSpeed * Time.deltaTime);
            }
            else
            {
                currentFillRatio = targetRatio;
            }

            if (delayTimer > 0f)
            {
                delayTimer -= Time.unscaledDeltaTime;
            }
            else
            {
                float shrinkRate = Mathf.Clamp(delayedFillSpeed, 0.25f, 0.75f);
                delayedFillRatio = Mathf.MoveTowards(delayedFillRatio, targetRatio, shrinkRate * Time.unscaledDeltaTime);
            }

            if (hitFlashTimer > 0f)
            {
                hitFlashTimer = Mathf.Max(0f, hitFlashTimer - Time.deltaTime);
                float alpha = hitFlashDuration > 0f ? (hitFlashTimer / hitFlashDuration) * 0.65f : 0f;
                SetHitFlashAlpha(alpha);
            }
            else
            {
                SetHitFlashAlpha(0f);
            }

            if (barContainer != null)
            {
                if (Mathf.Abs(currentPunchScale - 1f) > 0.001f)
                {
                    currentPunchScale = Mathf.Lerp(currentPunchScale, 1f, hitPunchRecoverSpeed * Time.deltaTime);
                    barContainer.localScale = new Vector3(currentPunchScale, currentPunchScale, 1f);
                }
                else if (barContainer.localScale != Vector3.one)
                {
                    barContainer.localScale = Vector3.one;
                }
            }

            ApplyFill(healthFillImage, currentFillRatio);
            ApplyFill(delayedFillImage, delayedFillRatio);
            UpdateFillColor(currentFillRatio);
        }

        private void UpdateVisibility()
        {
            if (targetCanvas == null) return;

            bool shouldShow = true;

            if (ShouldHideForBoss)
            {
                shouldShow = false;
            }
            else if (enemyStats != null)
            {
                if (hideOnDeath && enemyStats.IsDead)
                {
                    shouldShow = false;
                }
                else if (hideWhenFullHealth && enemyStats.CurrentHealth >= enemyStats.MaxHealth)
                {
                    shouldShow = false;
                }
            }

            if (shouldShow && maxVisibleDistance > 0f && targetCamera != null)
            {
                float sqrDist = (transform.position - targetCamera.transform.position).sqrMagnitude;
                if (sqrDist > maxVisibleDistance * maxVisibleDistance)
                {
                    shouldShow = false;
                }
            }

            if (targetCanvas.enabled != shouldShow)
            {
                targetCanvas.enabled = shouldShow;
            }
        }

        private void UpdateHealthText(float current, float max)
        {
            if (hpText == null) return;

            if (!showHealthNumbers)
            {
                if (hpText.gameObject.activeSelf) hpText.gameObject.SetActive(false);
                return;
            }

            if (!hpText.gameObject.activeSelf) hpText.gameObject.SetActive(true);

            hpText.text = $"{Mathf.CeilToInt(Mathf.Max(0f, current))} / {Mathf.CeilToInt(Mathf.Max(1f, max))}";
        }

        private void UpdateFillColor(float ratio)
        {
            if (healthFillImage == null) return;

            if (!useHealthColorGradient)
            {
                if (enemyStats != null && enemyStats.IsElite)
                {
                    healthFillImage.color = eliteHealthColor;
                }
                else if (enemyStats != null && enemyStats.IsBoss)
                {
                    healthFillImage.color = bossHealthColor;
                }
                else
                {
                    healthFillImage.color = fullHealthColor;
                }
                return;
            }

            if (ratio > 0.5f)
            {
                healthFillImage.color = Color.Lerp(midHealthColor, fullHealthColor, (ratio - 0.5f) * 2f);
            }
            else
            {
                healthFillImage.color = Color.Lerp(lowHealthColor, midHealthColor, ratio * 2f);
            }
        }

        private void SetHitFlashAlpha(float alpha)
        {
            if (hitFlashImage == null) return;
            Color c = hitFlashImage.color;
            if (!Mathf.Approximately(c.a, alpha))
            {
                c.a = alpha;
                hitFlashImage.color = c;
            }
        }

        private void EnsureDelayedFillImage()
        {
            if (healthFillImage == null) return;

            if (delayedFillImage == null && healthFillImage.transform.parent != null)
            {
                Transform parent = healthFillImage.transform.parent;
                Transform existing = parent.Find("DelayedFill");
                if (existing != null)
                {
                    delayedFillImage = existing.GetComponent<Image>();
                }
                else
                {
                    var go = new GameObject("DelayedFill", typeof(RectTransform), typeof(Image));
                    go.layer = healthFillImage.gameObject.layer;
                    go.transform.SetParent(parent, false);
                    go.transform.SetSiblingIndex(healthFillImage.transform.GetSiblingIndex());
                    RectTransform srcRt = healthFillImage.rectTransform;
                    RectTransform dstRt = go.GetComponent<RectTransform>();
                    dstRt.anchorMin = srcRt.anchorMin;
                    dstRt.anchorMax = srcRt.anchorMax;
                    dstRt.pivot = srcRt.pivot;
                    dstRt.anchoredPosition = srcRt.anchoredPosition;
                    dstRt.sizeDelta = srcRt.sizeDelta;
                    dstRt.offsetMin = srcRt.offsetMin;
                    dstRt.offsetMax = srcRt.offsetMax;

                    delayedFillImage = go.GetComponent<Image>();
                    delayedFillImage.sprite = healthFillImage.sprite;
                    delayedFillImage.type = healthFillImage.type;
                    delayedFillImage.fillMethod = healthFillImage.fillMethod;
                    delayedFillImage.fillOrigin = healthFillImage.fillOrigin;
                }
            }

            if (delayedFillImage != null)
            {
                CombatHitFeedback.EnforcePureWhiteFill(delayedFillImage);
                if (delayedFillImage.transform.parent == healthFillImage.transform.parent &&
                    delayedFillImage.transform.GetSiblingIndex() > healthFillImage.transform.GetSiblingIndex())
                {
                    delayedFillImage.transform.SetSiblingIndex(healthFillImage.transform.GetSiblingIndex());
                }
            }
        }

        private static void ApplyFill(Image img, float ratio)
        {
            if (img == null) return;

            ratio = Mathf.Clamp01(ratio);
            if (img.type == Image.Type.Filled && img.sprite != null)
            {
                img.fillAmount = ratio;
            }
            else
            {
                RectTransform rt = img.rectTransform;
                rt.anchorMax = new Vector2(ratio, 1f);
                rt.offsetMax = Vector2.zero;
            }
        }
    }
}
