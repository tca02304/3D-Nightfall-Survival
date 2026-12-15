using System.Collections.Generic;
using UnityEngine;

namespace Nightfall.Environment
{
    /// <summary>
    /// Marks a lake/water basin with exact water surface elevation and submersion depth calculation.
    /// Ready for both shallow wading feedback (water splash audio) and future Swimming state integration.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class WaterVolume : MonoBehaviour
    {
        private static readonly List<WaterVolume> activeVolumes = new List<WaterVolume>();

        [Header("Water Geometry & Submersion")]
        [Tooltip("World-space Y elevation of the water surface. Auto-synced with waterSurfaceTransform when assigned.")]
        [SerializeField] private float waterSurfaceWorldY = 5.0f;
        [SerializeField] private Transform waterSurfaceTransform;
        [Tooltip("Horizontal elliptical basin radii (X, Z) in local/world space for accurate organic lake shore detection.")]
        [SerializeField] private Vector2 basinRadiiXZ = new Vector2(24f, 19f);
        [Tooltip("Submersion depth (meters above feet) at which a character is considered in deep swim water.")]
        [SerializeField, Min(0.2f)] private float swimDepthThreshold = 1.05f;

        [Header("Optional Water Entry Splash Audio")]
        [SerializeField] private AudioClip[] splashClips;
        [SerializeField, Range(0f, 1f)] private float splashVolume = 0.55f;
        [SerializeField, Min(0.1f)] private float splashCooldown = 0.45f;

        private BoxCollider triggerCollider;
        private AudioSource splashSource;
        private float lastSplashTime = -10f;

        public static IReadOnlyList<WaterVolume> ActiveVolumes => activeVolumes;
        public float WaterSurfaceY => waterSurfaceTransform != null ? waterSurfaceTransform.position.y : waterSurfaceWorldY;
        public float SwimDepthThreshold => swimDepthThreshold;
        public Vector2 BasinRadiiXZ => basinRadiiXZ;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            activeVolumes.Clear();
        }

        private void Awake()
        {
            triggerCollider = GetComponent<BoxCollider>();
            if (triggerCollider != null)
                triggerCollider.isTrigger = true;
        }

        private void OnEnable()
        {
            if (!activeVolumes.Contains(this))
                activeVolumes.Add(this);
        }

        private void OnDisable()
        {
            activeVolumes.Remove(this);
        }

        public bool ContainsPointXZ(Vector3 worldPos)
        {
            Vector3 center = waterSurfaceTransform != null ? waterSurfaceTransform.position : transform.position;
            float rx = Mathf.Max(0.5f, basinRadiiXZ.x);
            float rz = Mathf.Max(0.5f, basinRadiiXZ.y);
            float dx = (worldPos.x - center.x) / rx;
            float dz = (worldPos.z - center.z) / rz;
            return (dx * dx + dz * dz) <= 1.0f;
        }

        /// <summary>
        /// Returns positive submersion depth in meters (WaterSurfaceY - feetWorldPos.y) if inside this lake, else 0.
        /// </summary>
        public float GetSubmersionDepth(Vector3 feetWorldPos)
        {
            if (!ContainsPointXZ(feetWorldPos)) return 0f;
            float depth = WaterSurfaceY - feetWorldPos.y;
            return depth > 0f ? depth : 0f;
        }

        /// <summary>
        /// Returns normalized [0..1] submersion ratio for a character collider (0 = dry, 1 = completely underwater).
        /// </summary>
        public float GetSubmersionRatio(Collider characterCollider)
        {
            if (characterCollider == null) return 0f;
            Bounds b = characterCollider.bounds;
            float depth = GetSubmersionDepth(new Vector3(b.center.x, b.min.y, b.center.z));
            if (depth <= 0f) return 0f;
            return Mathf.Clamp01(depth / Mathf.Max(0.1f, b.size.y));
        }

        public bool IsAtSwimDepth(Vector3 feetWorldPos)
        {
            return GetSubmersionDepth(feetWorldPos) >= swimDepthThreshold;
        }

        /// <summary>
        /// Queries all active WaterVolumes for the deepest water covering a world-space feet position.
        /// </summary>
        public static bool TryGetWaterAt(Vector3 feetWorldPos, out WaterVolume bestVolume, out float depth)
        {
            bestVolume = null;
            depth = 0f;
            for (int i = 0; i < activeVolumes.Count; i++)
            {
                WaterVolume vol = activeVolumes[i];
                if (vol == null || !vol.isActiveAndEnabled) continue;
                float d = vol.GetSubmersionDepth(feetWorldPos);
                if (d > depth)
                {
                    depth = d;
                    bestVolume = vol;
                }
            }
            return bestVolume != null && depth > 0f;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == null) return;
            if (!other.CompareTag("Player") && other.GetComponentInParent<DucThanh.PlayerController>() == null)
                return;

            PlaySplashAt(other.transform.position);
        }

        private void PlaySplashAt(Vector3 worldPos)
        {
            if (splashClips == null || splashClips.Length == 0) return;
            if (Time.unscaledTime - lastSplashTime < splashCooldown) return;

            AudioClip clip = splashClips[Random.Range(0, splashClips.Length)];
            if (clip == null) return;

            if (splashSource == null)
            {
                var go = new GameObject("WaterSplashAudio");
                go.transform.SetParent(transform, false);
                splashSource = go.AddComponent<AudioSource>();
                splashSource.playOnAwake = false;
                splashSource.loop = false;
                splashSource.spatialBlend = 0.65f;
                splashSource.minDistance = 4f;
                splashSource.maxDistance = 30f;
            }

            splashSource.transform.position = worldPos;
            splashSource.pitch = Random.Range(0.92f, 1.08f);
            splashSource.PlayOneShot(clip, splashVolume);
            lastSplashTime = Time.unscaledTime;
        }
    }
}
