using System.Collections;
using DucThanh;
using Nightfall.Multiplayer;
using UnityEngine;
using UnityEngine.UI;

namespace Nightfall.Stats
{
    /// <summary>
    /// Coordinates tactile combat feedback:
    /// - Heavy realtime hitstop (~0.08s - 0.11s) freezing weapon swing + struck enemy Animator (+ safe Time.timeScale slow-freeze in Single-player).
    /// - Short punchy Camera Shake (~0.12s - 0.15s) on Enemy hits, subtle ~35% shake on Gather hits, and hurt feedback on Player Shield/HP hits.
    /// - Shared pure-white (#FFFFFF, alpha 1.0) sprite + unified timing helpers for DelayedHealthFill across all health bars.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatHitFeedback : MonoBehaviour
    {
        public const float DefaultDelayedWaitTime = 0.50f;
        public const float DefaultDelayedShrinkSpeed = 0.50f;

        private static CombatHitFeedback instance;
        private static Sprite cachedPureWhiteSprite;
        private static Texture2D cachedPureWhiteTexture;
        private static FirstPersonCamera cachedPlayerCamera;

        [Header("Hitstop Settings")]
        [SerializeField, Range(0.05f, 0.15f)] private float defaultHitstopDuration = 0.095f;
        [SerializeField, Range(0.01f, 0.15f)] private float singlePlayerTimeScale = 0.02f;

        [Header("Camera Shake Settings")]
        [SerializeField, Range(0.05f, 0.25f)] private float enemyHitShakeDuration = 0.135f;
        [SerializeField, Range(0.01f, 0.25f)] private float enemyHitShakeMagnitude = 0.085f;
        [SerializeField, Range(0f, 5f)] private float enemyHitShakeRotationDeg = 1.65f;
        [SerializeField, Range(0.05f, 0.20f)] private float gatherShakeDuration = 0.095f;
        [SerializeField, Range(0.005f, 0.10f)] private float gatherShakeMagnitude = 0.030f;

        private Coroutine globalHitstopRoutine;
        private float savedTimeScale = 1f;
        private bool globalHitstopActive;
        private float globalHitstopUntilRealtime;

        public static bool IsHitstopActive => instance != null && instance.globalHitstopActive;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            cachedPlayerCamera = null;
            cachedPureWhiteSprite = null;
            cachedPureWhiteTexture = null;
        }

        /// <summary>
        /// Returns a pure solid white (#FFFFFF, alpha 1.0) Sprite so Image.Type.Filled DelayedHealthFill
        /// bars never inherit tint from colored health bar sprites.
        /// </summary>
        public static Sprite GetPureWhiteSprite()
        {
            if (cachedPureWhiteSprite != null) return cachedPureWhiteSprite;

            if (cachedPureWhiteTexture == null)
            {
                cachedPureWhiteTexture = new Texture2D(4, 4, TextureFormat.RGBA32, false)
                {
                    name = "NightfallPureWhiteBarTex",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave
                };
                var pixels = new Color32[16];
                var white32 = new Color32(255, 255, 255, 255);
                for (int i = 0; i < pixels.Length; i++) pixels[i] = white32;
                cachedPureWhiteTexture.SetPixels32(pixels);
                cachedPureWhiteTexture.Apply(false, true);
            }

            cachedPureWhiteSprite = Sprite.Create(
                cachedPureWhiteTexture,
                new Rect(0f, 0f, 4f, 4f),
                new Vector2(0.5f, 0.5f),
                100f);
            cachedPureWhiteSprite.name = "NightfallPureWhiteBarSprite";
            cachedPureWhiteSprite.hideFlags = HideFlags.DontSave;
            return cachedPureWhiteSprite;
        }

        /// <summary>
        /// Enforces pure solid white (#FFFFFF, full alpha 1.0, untinted sprite & default UI material) on any delayed trail Image.
        /// </summary>
        public static void EnforcePureWhiteFill(Image img)
        {
            if (img == null) return;
            img.sprite = GetPureWhiteSprite();
            img.color = Color.white;
            img.material = null;
            img.raycastTarget = false;
        }

        private static CombatHitFeedback EnsureInstance()
        {
            if (instance != null) return instance;
            instance = FindFirstObjectByType<CombatHitFeedback>();
            if (instance != null) return instance;

            var go = new GameObject("CombatHitFeedback");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            instance = go.AddComponent<CombatHitFeedback>();
            return instance;
        }

        public static void BindLocalPlayerCamera(FirstPersonCamera cam)
        {
            cachedPlayerCamera = cam;
        }

        private static FirstPersonCamera ResolvePlayerCamera()
        {
            if (cachedPlayerCamera != null && cachedPlayerCamera.isActiveAndEnabled && cachedPlayerCamera.HasLocalInputAuthority)
                return cachedPlayerCamera;

            cachedPlayerCamera = NetworkPlayerAuthorityBridge.ResolveLocalPlayerComponent<FirstPersonCamera>();
            return cachedPlayerCamera;
        }

        public static void TriggerCameraShake(float duration, float magnitude, float rotationDegrees = -1f)
        {
            if (!Application.isPlaying || duration <= 0f || magnitude <= 0f) return;

            var fpc = ResolvePlayerCamera();
            if (fpc != null)
            {
                float rot = rotationDegrees >= 0f ? rotationDegrees : magnitude * 16f;
                fpc.ShakeCamera(duration, magnitude, rot);
            }
        }

        public static void TriggerEnemyHitstop(HeldItemSwing swing, EnemyStats hitEnemy, float duration = 0.095f, bool isCrit = false)
        {
            if (!Application.isPlaying) return;
            var mgr = EnsureInstance();

            float requested = duration > 0f ? duration : mgr.defaultHitstopDuration;
            if (isCrit) requested = Mathf.Max(requested, 0.11f);
            float clampedDur = Mathf.Clamp(requested, 0.06f, 0.13f);

            // Immediate camera punch (~0.135s normal, ~0.15s crit) running on unscaled time.
            float shakeDur = isCrit ? Mathf.Min(0.15f, mgr.enemyHitShakeDuration + 0.015f) : mgr.enemyHitShakeDuration;
            float shakeMag = isCrit ? mgr.enemyHitShakeMagnitude * 1.35f : mgr.enemyHitShakeMagnitude;
            float shakeRot = isCrit ? mgr.enemyHitShakeRotationDeg * 1.35f : mgr.enemyHitShakeRotationDeg;
            TriggerCameraShake(shakeDur, shakeMag, shakeRot);

            bool isMultiplayer = NightfallMultiplayerManager.Instance != null &&
                                 NightfallMultiplayerManager.Instance.IsMultiplayerActive;

            // Always freeze weapon swing + struck enemy Animator for crisp physical contact feel.
            mgr.StartCoroutine(mgr.LocalImpactFreezeRoutine(swing, hitEnemy, clampedDur));

            if (!isMultiplayer)
            {
                mgr.TriggerSinglePlayerHitstop(clampedDur);
            }
        }

        public static void TriggerGatherHitShake(bool isRock)
        {
            if (!Application.isPlaying) return;
            var mgr = EnsureInstance();
            float mag = isRock ? mgr.gatherShakeMagnitude * 1.15f : mgr.gatherShakeMagnitude;
            TriggerCameraShake(mgr.gatherShakeDuration, mag, mag * 14f);
        }

        public static void TriggerPlayerHurtShake(float healthLost, float shieldLost)
        {
            if (!Application.isPlaying) return;
            if (healthLost <= 0f && shieldLost <= 0f) return;

            bool hitHealth = healthLost > 0f;
            float dur = hitHealth ? 0.14f : 0.11f;
            float mag = hitHealth ? 0.085f : 0.055f;
            float rot = hitHealth ? 1.8f : 1.1f;
            TriggerCameraShake(dur, mag, rot);
        }

        private void TriggerSinglePlayerHitstop(float duration)
        {
            // Never fight Pause / GameOver (Time.timeScale == 0).
            if (!globalHitstopActive && Time.timeScale <= 0.001f)
                return;

            float targetEnd = Time.realtimeSinceStartup + duration;
            if (globalHitstopActive)
            {
                if (targetEnd > globalHitstopUntilRealtime)
                    globalHitstopUntilRealtime = targetEnd;
                return;
            }

            savedTimeScale = Time.timeScale > 0.001f ? Time.timeScale : 1f;
            globalHitstopUntilRealtime = targetEnd;
            globalHitstopRoutine = StartCoroutine(SinglePlayerHitstopRoutine());
        }

        private IEnumerator SinglePlayerHitstopRoutine()
        {
            globalHitstopActive = true;
            Time.timeScale = singlePlayerTimeScale;

            while (Time.realtimeSinceStartup < globalHitstopUntilRealtime)
            {
                // If UIManager paused the game during hitstop, yield immediately without overriding Time.timeScale = 0.
                if (Time.timeScale <= 0.0001f)
                {
                    globalHitstopActive = false;
                    globalHitstopRoutine = null;
                    yield break;
                }
                yield return null;
            }

            RestoreTimeScaleIfNeeded();
            globalHitstopRoutine = null;
        }

        private IEnumerator LocalImpactFreezeRoutine(HeldItemSwing swing, EnemyStats hitEnemy, float duration)
        {
            if (swing != null) swing.SetHitstopPaused(true);

            Animator enemyAnim = hitEnemy != null ? hitEnemy.GetComponentInChildren<Animator>() : null;
            float prevAnimSpeed = 1f;
            bool pausedAnim = false;
            if (enemyAnim != null && enemyAnim.speed > 0.01f)
            {
                prevAnimSpeed = enemyAnim.speed;
                enemyAnim.speed = 0f;
                pausedAnim = true;
            }

            yield return new WaitForSecondsRealtime(duration);

            if (swing != null) swing.SetHitstopPaused(false);
            if (pausedAnim && enemyAnim != null && (hitEnemy == null || !hitEnemy.IsDead))
                enemyAnim.speed = prevAnimSpeed;
        }

        private void RestoreTimeScaleIfNeeded()
        {
            if (!globalHitstopActive) return;
            globalHitstopActive = false;
            if (Time.timeScale > 0.0001f)
                Time.timeScale = savedTimeScale > 0.001f ? savedTimeScale : 1f;
        }

        private void OnDisable()
        {
            if (globalHitstopRoutine != null)
            {
                StopCoroutine(globalHitstopRoutine);
                globalHitstopRoutine = null;
            }
            RestoreTimeScaleIfNeeded();
        }

        private void OnDestroy()
        {
            RestoreTimeScaleIfNeeded();
            if (instance == this) instance = null;
        }
    }
}
