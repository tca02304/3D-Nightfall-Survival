using System;
using UnityEngine;

namespace Nightfall.Stats
{
    /// <summary>
    /// Centralized, lightweight runtime SFX manager for Pickup and Landing audio (Phase 9D).
    /// Reuses a fixed pair of pre-allocated AudioSources (zero runtime AudioSource allocations),
    /// supports volume control, prevents duplicate/spam playback, and distinguishes item pickup categories.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameplayAudioManager : MonoBehaviour
    {
        public static GameplayAudioManager Instance { get; private set; }

        [Serializable]
        public struct SoundGroup
        {
            public AudioClip[] clips;
            [Range(0f, 1.5f)] public float volume;
            [Range(0.5f, 1.5f)] public float minPitch;
            [Range(0.5f, 1.5f)] public float maxPitch;

            public AudioClip PickRandom(ref int lastIndex)
            {
                if (clips == null || clips.Length == 0) return null;
                if (clips.Length == 1) { lastIndex = 0; return clips[0]; }
                int idx = UnityEngine.Random.Range(0, clips.Length);
                if (idx == lastIndex) idx = (idx + 1) % clips.Length;
                lastIndex = idx;
                return clips[idx];
            }
        }

        [Header("Pre-allocated AudioSources (Never Created Per-Play)")]
        [SerializeField] private AudioSource pickupSource;
        [SerializeField] private AudioSource movementSource;
        [SerializeField] private AudioSource playerHurtSource;

        [Header("Volume Settings")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;
        [SerializeField, Range(0f, 1.5f)] private float pickupVolumeScale = 0.85f;
        [SerializeField, Range(0f, 1.5f)] private float landingVolumeScale = 1f;
        [SerializeField, Range(0f, 1.5f)] private float playerHurtVolumeScale = 1f;

        [Header("Pickup Audio (Soft & Pleasant, Grouped by Item Category)")]
        [SerializeField] private SoundGroup pickupDefault = new SoundGroup { volume = 0.40f, minPitch = 0.94f, maxPitch = 1.06f };
        [SerializeField] private SoundGroup pickupConsumable = new SoundGroup { volume = 0.42f, minPitch = 0.96f, maxPitch = 1.08f };
        [SerializeField] private SoundGroup pickupEquipment = new SoundGroup { volume = 0.44f, minPitch = 0.90f, maxPitch = 1.02f };
        [SerializeField, Min(0.02f)] private float pickupCooldown = 0.07f;

        [Header("Player Hurt Audio (When Struck By Enemy)")]
        [SerializeField] private SoundGroup playerHurt = new SoundGroup { volume = 0.85f, minPitch = 0.92f, maxPitch = 1.06f };
        [SerializeField, Min(0.05f)] private float playerHurtCooldown = 0.16f;

        [Header("Landing Audio (Grounded Transition Only)")]
        [SerializeField] private SoundGroup landingSoft = new SoundGroup { volume = 0.65f, minPitch = 0.92f, maxPitch = 1.06f };
        [SerializeField] private SoundGroup landingHeavy = new SoundGroup { volume = 0.95f, minPitch = 0.84f, maxPitch = 0.96f };
        [SerializeField, Min(0.05f)] private float landingCooldown = 0.22f;
        [SerializeField, Min(0.5f)] private float minLandingFallSpeed = 2.6f;
        [SerializeField, Min(2.0f)] private float heavyLandingFallSpeed = 10.5f;

        [Header("Player References (Optional Auto-Bind)")]
        [SerializeField] private DucThanh.PlayerController playerController;
        [SerializeField] private DucThanh.PlayerStats playerStats;

        private float lastPickupPlayTime = -10f;
        private float lastLandingPlayTime = -10f;
        private float lastHurtPlayTime = -10f;
        private int lastPickupClipIdx = -1;
        private int lastLandingClipIdx = -1;
        private int lastHurtClipIdx = -1;
        private DucThanh.PlayerController subscribedPlayer;
        private DucThanh.PlayerStats subscribedPlayerStats;
        private AudioClip runtimeFallbackHurtClip;

        public float MasterVolume
        {
            get => masterVolume;
            set => masterVolume = Mathf.Clamp01(value);
        }

        public float PickupVolumeScale
        {
            get => pickupVolumeScale;
            set => pickupVolumeScale = Mathf.Clamp(value, 0f, 1.5f);
        }

        public float LandingVolumeScale
        {
            get => landingVolumeScale;
            set => landingVolumeScale = Mathf.Clamp(value, 0f, 1.5f);
        }

        public AudioSource PickupAudioSource => pickupSource;
        public AudioSource MovementAudioSource => movementSource;
        public AudioSource PlayerHurtAudioSource => playerHurtSource;
        public int PickupPlayCount { get; private set; }
        public int LandingPlayCount { get; private set; }
        public int PlayerHurtPlayCount { get; private set; }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;

            EnsureAudioSources();
            ApplySavedVolumePreference();
        }

        private void OnEnable()
        {
            EnsureAudioSources();
            CollectableRock.OnItemPickedUp += HandleItemPickedUp;
            WorldItem.OnItemPickedUp += HandleItemPickedUp;
            PowerupPickup.OnPowerupPickedUp += HandlePowerupPickedUp;
            BindPlayerController();
            BindPlayerStats();
        }

        private void OnDisable()
        {
            CollectableRock.OnItemPickedUp -= HandleItemPickedUp;
            WorldItem.OnItemPickedUp -= HandleItemPickedUp;
            PowerupPickup.OnPowerupPickedUp -= HandlePowerupPickedUp;
            UnbindPlayerController();
            UnbindPlayerStats();
        }

        private void OnDestroy()
        {
            if (runtimeFallbackHurtClip != null)
            {
                Destroy(runtimeFallbackHurtClip);
                runtimeFallbackHurtClip = null;
            }
            if (Instance == this)
                Instance = null;
        }

        private void EnsureAudioSources()
        {
            if (pickupSource == null)
                pickupSource = GetOrCreateChildSource("PickupSFX");
            if (movementSource == null)
                movementSource = GetOrCreateChildSource("LandingSFX");
            if (playerHurtSource == null)
                playerHurtSource = GetOrCreateChildSource("PlayerHurtSFX");
        }

        private AudioSource GetOrCreateChildSource(string childName)
        {
            Transform child = transform.Find(childName);
            GameObject go;
            if (child != null)
            {
                go = child.gameObject;
            }
            else
            {
                go = new GameObject(childName);
                go.transform.SetParent(transform, false);
            }

            AudioSource src = go.GetComponent<AudioSource>();
            if (src == null) src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f; // Crisp 2D local player feedback
            return src;
        }

        private void BindPlayerController()
        {
            if (playerController == null)
                playerController = GetComponentInParent<DucThanh.PlayerController>();
            if (playerController == null || subscribedPlayer == playerController) return;

            UnbindPlayerController();
            subscribedPlayer = playerController;
            subscribedPlayer.OnLanded += HandlePlayerLanded;
        }

        private void UnbindPlayerController()
        {
            if (subscribedPlayer != null)
                subscribedPlayer.OnLanded -= HandlePlayerLanded;
            subscribedPlayer = null;
        }

        private void BindPlayerStats()
        {
            if (playerStats == null)
                playerStats = GetComponentInParent<DucThanh.PlayerStats>();
            if (playerStats == null || subscribedPlayerStats == playerStats) return;

            UnbindPlayerStats();
            subscribedPlayerStats = playerStats;
            subscribedPlayerStats.OnDamaged += HandlePlayerDamaged;
        }

        private void UnbindPlayerStats()
        {
            if (subscribedPlayerStats != null)
                subscribedPlayerStats.OnDamaged -= HandlePlayerDamaged;
            subscribedPlayerStats = null;
        }

        private void HandlePlayerDamaged(float healthLost, float shieldLost)
        {
            if (healthLost <= 0f && shieldLost <= 0f) return;
            PlayPlayerHurt();
        }

        /// <summary>
        /// Plays player hurt SFX when struck by enemies/hazards, with anti-spam cooldown and procedural fallback.
        /// </summary>
        public bool PlayPlayerHurt()
        {
            float now = Time.unscaledTime;
            if (now - lastHurtPlayTime < playerHurtCooldown)
                return false;

            EnsureAudioSources();
            if (playerHurtSource == null) return false;

            AudioClip clip = playerHurt.PickRandom(ref lastHurtClipIdx);
            if (clip == null)
                clip = GetOrCreateFallbackHurtClip();
            if (clip == null) return false;

            float vol = Mathf.Clamp01((playerHurt.volume > 0f ? playerHurt.volume : 0.85f) * playerHurtVolumeScale * masterVolume);
            if (vol <= 0.001f) return false;

            float minP = playerHurt.minPitch > 0.1f ? playerHurt.minPitch : 0.92f;
            float maxP = playerHurt.maxPitch >= minP ? playerHurt.maxPitch : minP;
            playerHurtSource.pitch = UnityEngine.Random.Range(minP, maxP);
            playerHurtSource.PlayOneShot(clip, vol);

            lastHurtPlayTime = now;
            PlayerHurtPlayCount++;
            return true;
        }

        private AudioClip GetOrCreateFallbackHurtClip()
        {
            if (runtimeFallbackHurtClip != null) return runtimeFallbackHurtClip;
            const int sampleRate = 22050;
            int samples = (int)(sampleRate * 0.14f);
            float[] data = new float[samples];
            var rng = new System.Random(1337);
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-t * 28f) * Mathf.Clamp01(t / 0.004f);
                float freq = Mathf.Lerp(175f, 68f, t / 0.14f);
                float body = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.72f;
                float noise = ((float)rng.NextDouble() * 2f - 1f);
                lp = lp * 0.75f + noise * 0.25f;
                data[i] = Mathf.Clamp((body + lp * 0.35f) * env * 0.85f, -1f, 1f);
            }
            runtimeFallbackHurtClip = AudioClip.Create("ProceduralPlayerHurt", samples, 1, sampleRate, false);
            runtimeFallbackHurtClip.SetData(data, 0);
            return runtimeFallbackHurtClip;
        }

        private void ApplySavedVolumePreference()
        {
            if (PlayerPrefs.HasKey("Volume"))
            {
                float saved = Mathf.Clamp01(PlayerPrefs.GetFloat("Volume", 1f));
                AudioListener.volume = saved;
            }
        }

        public static void SetGlobalVolume(float value)
        {
            float clamped = Mathf.Clamp01(value);
            AudioListener.volume = clamped;
            if (Instance != null)
                Instance.MasterVolume = clamped;
        }

        private void HandleItemPickedUp(ItemData item, int amount)
        {
            if (amount <= 0) return;
            PlayPickup(item);
        }

        private void HandlePowerupPickedUp(PowerupDefinitionSO def, int stacks)
        {
            if (stacks <= 0) return;
            PlayPickupGroup(ref pickupConsumable);
        }

        /// <summary>
        /// Plays a category-matched pickup SFX using the pre-allocated pickup AudioSource with anti-spam protection.
        /// </summary>
        public bool PlayPickup(ItemData item)
        {
            if (IsConsumableOrForage(item))
                return PlayPickupGroup(ref pickupConsumable);

            if (IsGearOrTool(item))
                return PlayPickupGroup(ref pickupEquipment);

            return PlayPickupGroup(ref pickupDefault);
        }

        private bool PlayPickupGroup(ref SoundGroup group)
        {
            float now = Time.unscaledTime;
            if (now - lastPickupPlayTime < pickupCooldown)
                return false;

            EnsureAudioSources();
            if (pickupSource == null) return false;

            AudioClip clip = group.PickRandom(ref lastPickupClipIdx);
            if (clip == null) clip = pickupDefault.PickRandom(ref lastPickupClipIdx);
            if (clip == null) return false;

            float vol = Mathf.Clamp01(group.volume * pickupVolumeScale * masterVolume);
            if (vol <= 0.001f) return false;

            float minP = group.minPitch > 0.1f ? group.minPitch : 0.95f;
            float maxP = group.maxPitch >= minP ? group.maxPitch : minP;
            pickupSource.pitch = UnityEngine.Random.Range(minP, maxP);
            pickupSource.PlayOneShot(clip, vol);

            lastPickupPlayTime = now;
            PickupPlayCount++;
            return true;
        }

        private void HandlePlayerLanded(float fallImpactSpeed)
        {
            PlayLanding(fallImpactSpeed);
        }

        /// <summary>
        /// Plays landing SFX on airborne -> grounded transitions with speed-scaled volume and cooldown protection.
        /// </summary>
        public bool PlayLanding(float fallImpactSpeed)
        {
            if (fallImpactSpeed < minLandingFallSpeed)
                return false;

            float now = Time.unscaledTime;
            if (now - lastLandingPlayTime < landingCooldown)
                return false;

            EnsureAudioSources();
            if (movementSource == null) return false;

            bool heavy = fallImpactSpeed >= heavyLandingFallSpeed;
            SoundGroup group = heavy && landingHeavy.clips != null && landingHeavy.clips.Length > 0
                ? landingHeavy
                : landingSoft;

            AudioClip clip = group.PickRandom(ref lastLandingClipIdx);
            if (clip == null) return false;

            float intensity = Mathf.InverseLerp(minLandingFallSpeed, heavyLandingFallSpeed, fallImpactSpeed);
            float scaled = Mathf.Lerp(0.55f, 1.0f, intensity);
            float vol = Mathf.Clamp01(group.volume * scaled * landingVolumeScale * masterVolume);
            if (vol <= 0.001f) return false;

            float minP = group.minPitch > 0.1f ? group.minPitch : 0.92f;
            float maxP = group.maxPitch >= minP ? group.maxPitch : minP;
            movementSource.pitch = UnityEngine.Random.Range(minP, maxP);
            movementSource.PlayOneShot(clip, vol);

            lastLandingPlayTime = now;
            LandingPlayCount++;
            return true;
        }

        private static bool IsConsumableOrForage(ItemData item)
        {
            if (item == null) return false;
            if (string.Equals(item.type, "Consumable", StringComparison.OrdinalIgnoreCase))
                return true;
            string code = (item.itemCode ?? string.Empty).ToLowerInvariant();
            return code.Contains("mushroom") || code.Contains("wheat") || code.Contains("apple") ||
                   code.Contains("meat") || code.Contains("bread") || code.Contains("pie");
        }

        private static bool IsGearOrTool(ItemData item)
        {
            if (item == null) return false;
            return string.Equals(item.type, "Weapon", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(item.type, "Tool", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(item.type, "Armor", StringComparison.OrdinalIgnoreCase);
        }
    }
}
