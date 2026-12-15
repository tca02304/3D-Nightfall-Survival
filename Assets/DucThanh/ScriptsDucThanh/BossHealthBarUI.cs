using System;
using System.Collections.Generic;
using System.Text;
using Nightfall.Stats;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DucThanh
{
    /// <summary>
    /// Thanh máu Boss ở giữa phía trên màn hình (phong cách Muck), tự khởi tạo HUD khi vào game
    /// và tự động bắt sự kiện từ các Boss đang hoạt động sử dụng EnemyStats.
    /// </summary>
    [DisallowMultipleComponent]
    public class BossHealthBarUI : MonoBehaviour
    {
        public static BossHealthBarUI Instance { get; private set; }

        [Header("Layout (Top Center)")]
        [SerializeField] private float topOffset = 88f;
        [SerializeField] private float barWidth = 760f;
        [SerializeField] private float barHeight = 42f;
        [SerializeField] private float nameSpacing = 6f;
        [SerializeField] private int canvasSortOrder = 50;

        [Header("Colors")]
        [SerializeField] private Color bossNameColor = new Color(0.05f, 0.05f, 0.05f, 1f);
        [SerializeField] private Color barFillColor = new Color(1f, 0.47f, 0.02f, 1f);
        [SerializeField] private Color delayedFillColor = Color.white;
        [SerializeField] private Color barBackgroundColor = new Color(0.08f, 0.08f, 0.10f, 0.72f);
        [SerializeField] private Color hpTextColor = Color.white;

        [Header("Animation & Visibility")]
        [SerializeField] private float fillSmoothSpeed = 10f;
        [SerializeField] private float delayedFillSpeed = CombatHitFeedback.DefaultDelayedShrinkSpeed;
        [SerializeField] private float delayedFillWaitTime = CombatHitFeedback.DefaultDelayedWaitTime;
        [SerializeField] private float fadeSpeed = 6f;
        [SerializeField] private float maxDisplayDistance = 90f;
        [SerializeField] private float combatOverrideDuration = 8f;
        [SerializeField] private bool stripBossPrefix = true;

        [Header("Optional Manual UI References")]
        [SerializeField] private Canvas targetCanvas;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform barContainer;
        [SerializeField] private Image healthFillImage;
        [SerializeField] private Image delayedFillImage;
        [SerializeField] private TMP_Text bossNameText;
        [SerializeField] private TMP_Text hpText;

        private readonly Dictionary<EnemyStats, float> lastDamagedTimes = new Dictionary<EnemyStats, float>();
        private readonly Dictionary<EnemyStats, float> lastKnownHealth = new Dictionary<EnemyStats, float>();
        private readonly List<EnemyStats> trackedBossSubscriptions = new List<EnemyStats>();

        private EnemyStats currentBoss;
        private Camera mainCamera;
        private float targetRatio = 1f;
        private float currentFillRatio = 1f;
        private float delayedFillRatio = 1f;
        private float delayTimer = 0f;
        private float targetAlpha = 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureInstance()
        {
            if (Instance != null) return;

            BossHealthBarUI existing = FindFirstObjectByType<BossHealthBarUI>();
            if (existing != null)
            {
                Instance = existing;
                return;
            }

            GameObject hudObject = new GameObject("BossHealthBarHUD");
            DontDestroyOnLoad(hudObject);
            hudObject.AddComponent<BossHealthBarUI>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            mainCamera = Camera.main;
            BuildUIIfNeeded();

            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
            }
        }

        private void OnEnable()
        {
            EnemyStats.OnBossRegistered += HandleBossRegistered;
            EnemyStats.OnBossUnregistered += HandleBossUnregistered;
            SyncBossSubscriptions();
            RefreshTargetBoss(immediate: true);
        }

        private void OnDisable()
        {
            EnemyStats.OnBossRegistered -= HandleBossRegistered;
            EnemyStats.OnBossUnregistered -= HandleBossUnregistered;
            ClearAllBossSubscriptions();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }

            RefreshTargetBoss(immediate: false);

            if (currentBoss != null)
            {
                if (targetRatio < currentFillRatio)
                    currentFillRatio = targetRatio;
                else
                    currentFillRatio = Mathf.MoveTowards(currentFillRatio, targetRatio, fillSmoothSpeed * Time.unscaledDeltaTime);

                if (delayTimer > 0f)
                {
                    delayTimer -= Time.unscaledDeltaTime;
                }
                else
                {
                    float shrinkRate = Mathf.Clamp(delayedFillSpeed, 0.25f, 0.75f);
                    delayedFillRatio = Mathf.MoveTowards(delayedFillRatio, targetRatio, shrinkRate * Time.unscaledDeltaTime);
                }

                ApplyFill(healthFillImage, currentFillRatio);
                ApplyFill(delayedFillImage, delayedFillRatio);
            }

            if (canvasGroup != null)
            {
                canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, fadeSpeed * Time.deltaTime);
                bool shouldEnableCanvas = canvasGroup.alpha > 0.001f || targetAlpha > 0f;
                if (targetCanvas != null && targetCanvas.enabled != shouldEnableCanvas)
                {
                    targetCanvas.enabled = shouldEnableCanvas;
                }
            }
        }

        private void SyncBossSubscriptions()
        {
            IReadOnlyList<EnemyStats> bosses = EnemyStats.ActiveBosses;
            for (int i = 0; i < bosses.Count; i++)
            {
                SubscribeBoss(bosses[i]);
            }
        }

        private void HandleBossRegistered(EnemyStats boss)
        {
            SubscribeBoss(boss);
            RefreshTargetBoss(immediate: currentBoss == null);
        }

        private void HandleBossUnregistered(EnemyStats boss)
        {
            UnsubscribeBoss(boss);
            lastDamagedTimes.Remove(boss);
            lastKnownHealth.Remove(boss);

            if (currentBoss == boss)
            {
                currentBoss = null;
                RefreshTargetBoss(immediate: false);
            }
        }

        private void SubscribeBoss(EnemyStats boss)
        {
            if (boss == null || trackedBossSubscriptions.Contains(boss)) return;

            trackedBossSubscriptions.Add(boss);
            lastKnownHealth[boss] = boss.CurrentHealth;
            boss.OnHealthChanged += HandleAnyBossHealthChanged;
            boss.OnDeath += HandleAnyBossDeath;
        }

        private void UnsubscribeBoss(EnemyStats boss)
        {
            if (boss == null) return;

            boss.OnHealthChanged -= HandleAnyBossHealthChanged;
            boss.OnDeath -= HandleAnyBossDeath;
            trackedBossSubscriptions.Remove(boss);
        }

        private void ClearAllBossSubscriptions()
        {
            for (int i = trackedBossSubscriptions.Count - 1; i >= 0; i--)
            {
                EnemyStats boss = trackedBossSubscriptions[i];
                if (boss != null)
                {
                    boss.OnHealthChanged -= HandleAnyBossHealthChanged;
                    boss.OnDeath -= HandleAnyBossDeath;
                }
            }

            trackedBossSubscriptions.Clear();
            lastDamagedTimes.Clear();
            lastKnownHealth.Clear();
        }

        private void HandleAnyBossHealthChanged(float current, float max)
        {
            IReadOnlyList<EnemyStats> bosses = EnemyStats.ActiveBosses;
            for (int i = 0; i < bosses.Count; i++)
            {
                EnemyStats boss = bosses[i];
                if (boss == null) continue;

                if (lastKnownHealth.TryGetValue(boss, out float prev) && boss.CurrentHealth < prev - 0.001f)
                {
                    lastDamagedTimes[boss] = Time.time;
                }
                lastKnownHealth[boss] = boss.CurrentHealth;
            }

            if (currentBoss != null && !currentBoss.IsDead)
            {
                UpdateHealthDisplay(currentBoss.CurrentHealth, currentBoss.MaxHealth, immediate: false);
            }
        }

        private void HandleAnyBossDeath()
        {
            if (currentBoss != null && currentBoss.IsDead)
            {
                UpdateHealthDisplay(0f, currentBoss.MaxHealth, immediate: false);
                currentBoss = null;
                RefreshTargetBoss(immediate: false);
            }
        }

        private void RefreshTargetBoss(bool immediate)
        {
            EnemyStats best = SelectBestBoss();
            if (best == currentBoss)
            {
                targetAlpha = best != null ? 1f : 0f;
                return;
            }

            currentBoss = best;
            if (currentBoss == null)
            {
                targetAlpha = 0f;
                return;
            }

            targetAlpha = 1f;
            if (bossNameText != null)
            {
                bossNameText.text = FormatBossName(currentBoss.DisplayName);
            }

            UpdateHealthDisplay(currentBoss.CurrentHealth, currentBoss.MaxHealth, immediate: immediate || (canvasGroup != null && canvasGroup.alpha <= 0.01f));
        }

        private EnemyStats SelectBestBoss()
        {
            IReadOnlyList<EnemyStats> bosses = EnemyStats.ActiveBosses;
            if (bosses == null || bosses.Count == 0) return null;

            EnemyStats recentCombatBoss = null;
            float mostRecentTime = float.NegativeInfinity;

            EnemyStats nearestBoss = null;
            float nearestSqrDist = float.PositiveInfinity;
            float maxSqrDist = maxDisplayDistance > 0f ? maxDisplayDistance * maxDisplayDistance : float.PositiveInfinity;

            Vector3 refPos = mainCamera != null ? mainCamera.transform.position : Vector3.zero;
            bool hasCamera = mainCamera != null;

            for (int i = 0; i < bosses.Count; i++)
            {
                EnemyStats boss = bosses[i];
                if (boss == null || boss.IsDead || !boss.gameObject.activeInHierarchy) continue;

                if (lastDamagedTimes.TryGetValue(boss, out float dmgTime) && Time.time - dmgTime <= combatOverrideDuration)
                {
                    if (dmgTime > mostRecentTime)
                    {
                        mostRecentTime = dmgTime;
                        recentCombatBoss = boss;
                    }
                }

                if (!hasCamera)
                {
                    if (nearestBoss == null) nearestBoss = boss;
                    continue;
                }

                float sqrDist = (boss.transform.position - refPos).sqrMagnitude;
                if (sqrDist <= maxSqrDist && sqrDist < nearestSqrDist)
                {
                    nearestSqrDist = sqrDist;
                    nearestBoss = boss;
                }
            }

            return recentCombatBoss != null ? recentCombatBoss : nearestBoss;
        }

        private void UpdateHealthDisplay(float current, float max, bool immediate)
        {
            float safeMax = Mathf.Max(1f, max);
            float ratio = Mathf.Clamp01(current / safeMax);

            if (immediate)
            {
                targetRatio = ratio;
                currentFillRatio = ratio;
                delayedFillRatio = ratio;
                delayTimer = 0f;
                ApplyFill(healthFillImage, currentFillRatio);
                ApplyFill(delayedFillImage, delayedFillRatio);
            }
            else
            {
                if (ratio < targetRatio)
                {
                    delayedFillRatio = Mathf.Max(delayedFillRatio, targetRatio);
                    delayTimer = Mathf.Max(0.45f, delayedFillWaitTime);
                    currentFillRatio = ratio;
                    ApplyFill(healthFillImage, currentFillRatio);
                    ApplyFill(delayedFillImage, delayedFillRatio);
                }
                else if (ratio > delayedFillRatio)
                {
                    delayedFillRatio = ratio;
                }
                targetRatio = ratio;
            }

            if (hpText != null)
            {
                int curInt = Mathf.CeilToInt(Mathf.Max(0f, current));
                int maxInt = Mathf.CeilToInt(safeMax);
                hpText.text = $"{curInt}/{maxInt}";
            }
        }

        private string FormatBossName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName)) return "BOSS";

            string cleaned = rawName.Replace("(Clone)", "").Trim();
            if (stripBossPrefix && cleaned.StartsWith("Boss ", StringComparison.OrdinalIgnoreCase))
            {
                cleaned = cleaned.Substring(5).Trim();
            }

            StringBuilder sb = new StringBuilder(cleaned.Length + 4);
            for (int i = 0; i < cleaned.Length; i++)
            {
                char c = cleaned[i];
                if (i > 0 && char.IsUpper(c) && char.IsLower(cleaned[i - 1]))
                {
                    sb.Append(' ');
                }
                sb.Append(c);
            }

            return sb.ToString().ToUpperInvariant();
        }

        private void BuildUIIfNeeded()
        {
            if (canvasGroup != null && barContainer != null && healthFillImage != null && bossNameText != null && hpText != null)
            {
                CombatHitFeedback.EnforcePureWhiteFill(delayedFillImage);
                return;
            }

            if (targetCanvas == null)
            {
                targetCanvas = GetComponent<Canvas>();
                if (targetCanvas == null) targetCanvas = gameObject.AddComponent<Canvas>();
            }
            targetCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            targetCanvas.sortingOrder = canvasSortOrder;

            CanvasScaler scaler = GetComponent<CanvasScaler>();
            if (scaler == null) scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            float nameHeight = 52f;
            float totalHeight = nameHeight + nameSpacing + barHeight;

            GameObject rootObj = new GameObject("BossBarRoot", typeof(RectTransform), typeof(CanvasGroup));
            rootObj.transform.SetParent(transform, false);
            RectTransform rootRect = rootObj.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 1f);
            rootRect.anchorMax = new Vector2(0.5f, 1f);
            rootRect.pivot = new Vector2(0.5f, 1f);
            rootRect.anchoredPosition = new Vector2(0f, -topOffset);
            rootRect.sizeDelta = new Vector2(barWidth, totalHeight);

            canvasGroup = rootObj.GetComponent<CanvasGroup>();
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            TMP_FontAsset fontAsset = TMP_Settings.defaultFontAsset;

            // Boss Name (bold dark uppercase above bar)
            GameObject nameObj = new GameObject("BossNameText", typeof(RectTransform), typeof(TextMeshProUGUI));
            nameObj.transform.SetParent(rootObj.transform, false);
            RectTransform nameRect = nameObj.GetComponent<RectTransform>();
            nameRect.anchorMin = new Vector2(0f, 1f);
            nameRect.anchorMax = new Vector2(1f, 1f);
            nameRect.pivot = new Vector2(0.5f, 1f);
            nameRect.anchoredPosition = Vector2.zero;
            nameRect.sizeDelta = new Vector2(0f, nameHeight);

            TextMeshProUGUI nameTMP = nameObj.GetComponent<TextMeshProUGUI>();
            if (fontAsset != null) nameTMP.font = fontAsset;
            nameTMP.text = "GRONK";
            nameTMP.fontSize = 44f;
            nameTMP.fontStyle = FontStyles.Bold;
            nameTMP.alignment = TextAlignmentOptions.Center;
            nameTMP.color = bossNameColor;
            nameTMP.raycastTarget = false;
            bossNameText = nameTMP;

            // Bar Frame (dark backing)
            GameObject barObj = new GameObject("BarFrame", typeof(RectTransform), typeof(Image));
            barObj.transform.SetParent(rootObj.transform, false);
            barContainer = barObj.GetComponent<RectTransform>();
            barContainer.anchorMin = new Vector2(0.5f, 0f);
            barContainer.anchorMax = new Vector2(0.5f, 0f);
            barContainer.pivot = new Vector2(0.5f, 0f);
            barContainer.anchoredPosition = Vector2.zero;
            barContainer.sizeDelta = new Vector2(barWidth, barHeight);

            Image frameImg = barObj.GetComponent<Image>();
            frameImg.color = barBackgroundColor;
            frameImg.raycastTarget = false;

            // Fill Area
            GameObject fillAreaObj = new GameObject("FillArea", typeof(RectTransform));
            fillAreaObj.transform.SetParent(barObj.transform, false);
            RectTransform fillAreaRect = fillAreaObj.GetComponent<RectTransform>();
            fillAreaRect.anchorMin = Vector2.zero;
            fillAreaRect.anchorMax = Vector2.one;
            fillAreaRect.offsetMin = new Vector2(2f, 2f);
            fillAreaRect.offsetMax = new Vector2(-2f, -2f);

            // Delayed Fill
            GameObject delayedObj = new GameObject("DelayedFill", typeof(RectTransform), typeof(Image));
            delayedObj.transform.SetParent(fillAreaObj.transform, false);
            RectTransform delayedRect = delayedObj.GetComponent<RectTransform>();
            delayedRect.anchorMin = Vector2.zero;
            delayedRect.anchorMax = Vector2.one;
            delayedRect.offsetMin = Vector2.zero;
            delayedRect.offsetMax = Vector2.zero;

            delayedFillImage = delayedObj.GetComponent<Image>();
            CombatHitFeedback.EnforcePureWhiteFill(delayedFillImage);

            // Primary Orange Fill
            GameObject fillObj = new GameObject("HealthFill", typeof(RectTransform), typeof(Image));
            fillObj.transform.SetParent(fillAreaObj.transform, false);
            RectTransform fillRect = fillObj.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            healthFillImage = fillObj.GetComponent<Image>();
            healthFillImage.color = barFillColor;
            healthFillImage.raycastTarget = false;

            // Centered HP Numbers
            GameObject hpObj = new GameObject("HPText", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            hpObj.transform.SetParent(barObj.transform, false);
            RectTransform hpRect = hpObj.GetComponent<RectTransform>();
            hpRect.anchorMin = Vector2.zero;
            hpRect.anchorMax = Vector2.one;
            hpRect.offsetMin = Vector2.zero;
            hpRect.offsetMax = Vector2.zero;

            TextMeshProUGUI hpTMP = hpObj.GetComponent<TextMeshProUGUI>();
            if (fontAsset != null) hpTMP.font = fontAsset;
            hpTMP.text = "2374/2374";
            hpTMP.fontSize = 28f;
            hpTMP.fontStyle = FontStyles.Bold;
            hpTMP.alignment = TextAlignmentOptions.Center;
            hpTMP.color = hpTextColor;
            hpTMP.raycastTarget = false;
            hpText = hpTMP;

            Shadow hpShadow = hpObj.GetComponent<Shadow>();
            hpShadow.effectColor = new Color(0f, 0f, 0f, 0.7f);
            hpShadow.effectDistance = new Vector2(1.5f, -1.5f);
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
