using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Nightfall.Stats
{
    // Lightweight ScreenSpaceOverlay toast banner for gameplay feedback
    // (under-tier tool warnings, tool break alerts, legendary proc notifications).
    public sealed class GameplayFeedbackToastUI : MonoBehaviour
    {
        private static GameplayFeedbackToastUI instance;

        private CanvasGroup canvasGroup;
        private Image bgImage;
        private TMP_Text label;
        private float remainingDuration;
        private float fadeOutDuration = 0.45f;
        private string lastMessage;
        private float lastShownTime;

        public static void Show(string message, Color accentColor, float duration = 2.0f)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            EnsureInstance().ShowInternal(message, accentColor, duration);
        }

        public static void ShowWarning(string message, float duration = 2.1f)
            => Show(message, new Color(1f, 0.72f, 0.28f, 1f), duration);

        public static void ShowError(string message, float duration = 2.4f)
            => Show(message, new Color(1f, 0.38f, 0.34f, 1f), duration);

        public static void ShowHighlight(string message, float duration = 1.6f)
            => Show(message, new Color(0.45f, 0.92f, 1f, 1f), duration);

        private static GameplayFeedbackToastUI EnsureInstance()
        {
            if (instance != null) return instance;
            var go = new GameObject("GameplayFeedbackToastUI");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<GameplayFeedbackToastUI>();
            instance.BuildUI();
            return instance;
        }

        private void BuildUI()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panelGo = new GameObject("ToastBanner", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            panelGo.transform.SetParent(transform, false);
            var rt = (RectTransform)panelGo.transform;
            rt.anchorMin = new Vector2(0.5f, 0.22f);
            rt.anchorMax = new Vector2(0.5f, 0.22f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(680f, 52f);
            rt.anchoredPosition = Vector2.zero;

            bgImage = panelGo.GetComponent<Image>();
            bgImage.color = new Color(0.07f, 0.08f, 0.11f, 0.90f);
            bgImage.raycastTarget = false;

            var outline = panelGo.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.72f, 0.28f, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);

            canvasGroup = panelGo.GetComponent<CanvasGroup>();
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            var textGo = new GameObject("Message", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(panelGo.transform, false);
            var textRt = (RectTransform)textGo.transform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(16f, 4f);
            textRt.offsetMax = new Vector2(-16f, -4f);

            label = textGo.GetComponent<TextMeshProUGUI>();
            label.fontSize = 22f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        private void ShowInternal(string message, Color accentColor, float duration)
        {
            if (canvasGroup == null || label == null) BuildUI();
            if (message == lastMessage && Time.unscaledTime - lastShownTime < 0.25f)
            {
                remainingDuration = Mathf.Max(remainingDuration, duration);
                return;
            }
            lastMessage = message;
            lastShownTime = Time.unscaledTime;
            remainingDuration = Mathf.Max(0.4f, duration);
            label.text = message;
            label.color = accentColor;
            var outline = bgImage != null ? bgImage.GetComponent<Outline>() : null;
            if (outline != null) outline.effectColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.85f);
            canvasGroup.alpha = 1f;
        }

        private void Update()
        {
            if (canvasGroup == null || canvasGroup.alpha <= 0f) return;
            if (remainingDuration > 0f)
            {
                remainingDuration -= Time.unscaledDeltaTime;
                canvasGroup.alpha = 1f;
            }
            else
            {
                canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, 0f, Time.unscaledDeltaTime / Mathf.Max(0.1f, fadeOutDuration));
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
