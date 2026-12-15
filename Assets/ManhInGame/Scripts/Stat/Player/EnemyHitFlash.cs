using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Nightfall.Stats
{
    /// <summary>
    /// Lightweight white hit flash on enemy/boss Renderers using MaterialPropertyBlock.
    /// Zero material instantiation, GPU-instancing friendly, and safe for pooled enemies.
    /// Works on both URP Lit/SimpleLit/Unlit (_BaseColor) and Standard (_Color/_EmissionColor) shaders.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyHitFlash : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField, Range(0.03f, 0.25f)] private float defaultFlashDuration = 0.09f;
        [SerializeField] private Color flashHdrColor = new Color(2.4f, 2.4f, 2.4f, 1f);
        [SerializeField] private Color flashEmissionColor = new Color(1.45f, 1.45f, 1.45f, 1f);

        private readonly List<Renderer> cachedRenderers = new List<Renderer>();
        private MaterialPropertyBlock flashBlock;
        private Coroutine flashRoutine;
        private bool renderersCached;
        private bool isFlashing;

        public bool IsFlashing => isFlashing;

        public static void TriggerFor(Component target, float duration = -1f)
        {
            if (target == null || !target.gameObject.activeInHierarchy) return;
            var flash = target.GetComponent<EnemyHitFlash>();
            if (flash == null) flash = target.gameObject.AddComponent<EnemyHitFlash>();
            flash.Flash(duration > 0f ? duration : flash.defaultFlashDuration);
        }

        private void CacheRenderers()
        {
            if (renderersCached) return;
            renderersCached = true;
            cachedRenderers.Clear();

            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r.GetComponentInParent<Canvas>() != null) continue;
                cachedRenderers.Add(r);
            }
        }

        public void Flash(float duration = -1f)
        {
            if (!gameObject.activeInHierarchy) return;
            CacheRenderers();
            if (cachedRenderers.Count == 0) return;

            float finalDuration = duration > 0f ? duration : defaultFlashDuration;
            if (flashRoutine != null) StopCoroutine(flashRoutine);
            flashRoutine = StartCoroutine(FlashCoroutine(finalDuration));
        }

        private IEnumerator FlashCoroutine(float duration)
        {
            isFlashing = true;
            ApplyFlash(1f);

            float elapsed = 0f;
            float holdPhase = duration * 0.55f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                if (elapsed > holdPhase)
                {
                    float fadeT = 1f - Mathf.Clamp01((elapsed - holdPhase) / Mathf.Max(0.001f, duration - holdPhase));
                    ApplyFlash(fadeT);
                }
                yield return null;
            }

            ClearFlash();
            flashRoutine = null;
        }

        private void ApplyFlash(float intensity)
        {
            if (flashBlock == null) flashBlock = new MaterialPropertyBlock();

            Color baseTint = Color.Lerp(Color.white, flashHdrColor, intensity);
            Color emission = Color.Lerp(Color.black, flashEmissionColor, intensity);

            for (int i = 0; i < cachedRenderers.Count; i++)
            {
                Renderer r = cachedRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(flashBlock);
                flashBlock.SetColor(BaseColorId, baseTint);
                flashBlock.SetColor(ColorId, baseTint);
                flashBlock.SetColor(EmissionColorId, emission);
                r.SetPropertyBlock(flashBlock);
            }
        }

        private void ClearFlash()
        {
            isFlashing = false;
            for (int i = 0; i < cachedRenderers.Count; i++)
            {
                Renderer r = cachedRenderers[i];
                if (r != null) r.SetPropertyBlock(null);
            }
        }

        private void OnDisable()
        {
            if (flashRoutine != null)
            {
                StopCoroutine(flashRoutine);
                flashRoutine = null;
            }
            if (isFlashing)
                ClearFlash();
        }
    }
}
