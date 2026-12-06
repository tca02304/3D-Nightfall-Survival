using System;
using UnityEngine;

namespace Nightfall.Stats
{
    public enum CombatSoundEvent
    {
        AirWhoosh,
        WoodImpact,
        RockImpact,
        EnemyHit,
        EnemyCrit,
        BlockedTier,
        LightningProc,
        ChunkyProc,
        ToolBreak
    }

    // Plays distinct, Inspector-configurable combat & gathering SFX once per swing at impact time.
    // Reuses existing project AudioClips from Assets/Asset3D/AudioClip/ without interfering with Footstep/Music/Eat AudioSources.
    [DisallowMultipleComponent]
    public sealed class CombatAudioController : MonoBehaviour
    {
        [Serializable]
        public sealed class SoundBank
        {
            public AudioClip[] clips;
            [Range(0f, 1.5f)] public float volume = 0.85f;
            [Range(0.5f, 1.6f)] public float pitchMin = 0.94f;
            [Range(0.5f, 1.6f)] public float pitchMax = 1.06f;
        }

        [Header("Audio Source (Auto-created child CombatSFX if unassigned)")]
        [SerializeField] private AudioSource sfxSource;

        [Header("1. Air Swing / Miss (Whoosh)")]
        [SerializeField] private SoundBank airWhoosh = new SoundBank { volume = 0.65f, pitchMin = 0.92f, pitchMax = 1.08f };

        [Header("2. Wood / Tree Impact")]
        [SerializeField] private SoundBank woodImpact = new SoundBank { volume = 0.90f, pitchMin = 0.92f, pitchMax = 1.08f };

        [Header("3. Rock / Ore Impact")]
        [SerializeField] private SoundBank rockImpact = new SoundBank { volume = 0.92f, pitchMin = 0.90f, pitchMax = 1.08f };

        [Header("4. Enemy Impact (Normal & Critical)")]
        [SerializeField] private SoundBank enemyHit = new SoundBank { volume = 0.95f, pitchMin = 0.94f, pitchMax = 1.06f };
        [SerializeField] private SoundBank enemyCrit = new SoundBank { volume = 1.0f, pitchMin = 0.96f, pitchMax = 1.08f };

        [Header("Special Feedback (Blocked Tier / Procs / Tool Break)")]
        [SerializeField] private SoundBank blockedTier = new SoundBank { volume = 0.65f, pitchMin = 0.68f, pitchMax = 0.78f };
        [SerializeField] private SoundBank lightningProc = new SoundBank { volume = 0.95f, pitchMin = 0.95f, pitchMax = 1.08f };
        [SerializeField] private SoundBank chunkyProc = new SoundBank { volume = 1.0f, pitchMin = 0.95f, pitchMax = 1.05f };
        [SerializeField] private SoundBank toolBreak = new SoundBank { volume = 1.0f, pitchMin = 0.95f, pitchMax = 1.05f };

        private int lastSwingSequence = -1;
        private int playedMaskThisSwing;

        private void Awake()
        {
            EnsureSource();
        }

        private void EnsureSource()
        {
            if (sfxSource != null) return;
            Transform existing = transform.Find("CombatSFX");
            GameObject go = existing != null ? existing.gameObject : new GameObject("CombatSFX");
            if (go.transform.parent != transform) go.transform.SetParent(transform, false);
            sfxSource = go.GetComponent<AudioSource>();
            if (sfxSource == null) sfxSource = go.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f; // Crisp first-person combat clarity
            sfxSource.volume = 1f;
        }

        // Reset per-swing de-duplication mask so each event type plays at most once per swing.
        public void BeginSwing(int swingSequence)
        {
            lastSwingSequence = swingSequence;
            playedMaskThisSwing = 0;
        }

        public void Play(CombatSoundEvent soundEvent, int swingSequence = -1)
        {
            int bit = 1 << (int)soundEvent;
            if (swingSequence >= 0)
            {
                if (swingSequence != lastSwingSequence)
                {
                    lastSwingSequence = swingSequence;
                    playedMaskThisSwing = 0;
                }
                if ((playedMaskThisSwing & bit) != 0) return;
                playedMaskThisSwing |= bit;
            }

            SoundBank bank = ResolveBank(soundEvent);
            if (bank == null || bank.clips == null || bank.clips.Length == 0) return;

            AudioClip clip = PickRandomClip(bank.clips);
            if (clip == null) return;

            EnsureSource();
            float lo = Mathf.Min(bank.pitchMin, bank.pitchMax);
            float hi = Mathf.Max(bank.pitchMin, bank.pitchMax);
            sfxSource.pitch = UnityEngine.Random.Range(lo, hi);
            sfxSource.PlayOneShot(clip, Mathf.Clamp(bank.volume, 0f, 1.5f));
        }

        private SoundBank ResolveBank(CombatSoundEvent soundEvent)
        {
            switch (soundEvent)
            {
                case CombatSoundEvent.AirWhoosh: return airWhoosh;
                case CombatSoundEvent.WoodImpact: return woodImpact;
                case CombatSoundEvent.RockImpact: return rockImpact;
                case CombatSoundEvent.EnemyHit: return enemyHit;
                case CombatSoundEvent.EnemyCrit:
                    return enemyCrit != null && enemyCrit.clips != null && enemyCrit.clips.Length > 0 ? enemyCrit : enemyHit;
                case CombatSoundEvent.BlockedTier:
                    return blockedTier != null && blockedTier.clips != null && blockedTier.clips.Length > 0 ? blockedTier : rockImpact;
                case CombatSoundEvent.LightningProc: return lightningProc;
                case CombatSoundEvent.ChunkyProc: return chunkyProc;
                case CombatSoundEvent.ToolBreak: return toolBreak;
                default: return null;
            }
        }

        private static AudioClip PickRandomClip(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0) return null;
            int start = UnityEngine.Random.Range(0, clips.Length);
            for (int i = 0; i < clips.Length; i++)
            {
                AudioClip c = clips[(start + i) % clips.Length];
                if (c != null) return c;
            }
            return null;
        }
    }
}
