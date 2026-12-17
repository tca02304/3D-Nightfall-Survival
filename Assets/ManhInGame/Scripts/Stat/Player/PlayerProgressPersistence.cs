using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Nightfall.Stats
{
    [Serializable]
    public sealed class PlayerProgressSnapshot
    {
        public int version = 1;
        public int gold;
        public PlayerStatSnapshot stats;
        public EquipmentSnapshot equipment;
    }

    [DisallowMultipleComponent]
    public sealed class PlayerProgressPersistence : MonoBehaviour
    {
        [SerializeField, Min(1)] private int playerId = 1;
        [SerializeField, Min(0.5f)] private float saveDelay = 2f;
        [SerializeField] private GoldWallet wallet;
        [SerializeField] private PlayerStatProvider stats;
        [SerializeField] private PlayerEquipment equipment;
        private bool initialized, dirty, saving;
        private float nextSaveTime;
        private string SavePath => Path.Combine(Application.persistentDataPath, $"nightfall_player_{playerId}_progress_v1.json");

        private bool IsMultiplayerOrRemoteProxy(out bool isRemoteProxy)
        {
            var bridge = GetComponent<Nightfall.Multiplayer.NetworkPlayerAuthorityBridge>();
            isRemoteProxy = bridge != null && !bridge.IsLocalAuthority;
            if (isRemoteProxy)
                return true;

            if (bridge != null && bridge.IsNetworkSpawned)
                return true;

            if (Nightfall.Multiplayer.NightfallMultiplayerManager.Instance != null &&
                Nightfall.Multiplayer.NightfallMultiplayerManager.Instance.IsMultiplayerActive)
                return true;

            var runner = FindFirstObjectByType<Fusion.NetworkRunner>();
            return runner != null && runner.IsRunning;
        }

        // Resolve the authoritative player-data components without creating extra state.
        private void Awake()
        {
            if (wallet == null) wallet = GetComponent<GoldWallet>();
            if (stats == null) stats = GetComponent<PlayerStatProvider>();
            if (equipment == null) equipment = GetComponent<PlayerEquipment>();
        }

        // Restore the Player's progress after all Awake/Spawned methods have initialized their runtimes.
        private IEnumerator Start()
        {
            yield return null;
            if (IsMultiplayerOrRemoteProxy(out bool isRemote))
            {
                dirty = false;
                initialized = false;
                if (!isRemote)
                {
                    // Multiplayer RAM-only isolation: start clean in RAM without reading or overwriting Single-player JSON save.
                    if (wallet != null) wallet.TryRestore(0);
                    if (stats != null) stats.TryRestore(new PlayerStatSnapshot());
                    if (equipment != null) equipment.TryRestore(new EquipmentSnapshot());
                }
                yield break;
            }

            if (wallet == null || stats == null || stats.Powerups == null)
            { Debug.LogError("[PlayerProgress] Missing wallet or powerup catalog.", this); yield break; }
            Load();
            wallet.GoldChanged += OnGoldChanged;
            stats.Powerups.Changed += MarkDirty;
            stats.Buffs.Changed += MarkDirty;
            if (equipment != null) equipment.Changed += MarkDirty;
            initialized = true;
        }

        // Coalesce rapid gold and powerup changes into a single local disk write.
        private void Update()
        {
            if (initialized && dirty && Time.unscaledTime >= nextSaveTime) Save();
        }

        // Mark a valid wallet change without writing a file for every individual reward.
        private void OnGoldChanged(int _) => MarkDirty();

        // Schedule a deferred save after a persistent-state change.
        private void MarkDirty()
        {
            if (!initialized || saving) return;
            dirty = true;
            nextSaveTime = Time.unscaledTime + saveDelay;
        }

        // Load and validate a matching player snapshot without modifying current state on parse errors.
        public bool Load()
        {
            if (IsMultiplayerOrRemoteProxy(out _)) return false;
            if (wallet == null || stats == null || !File.Exists(SavePath)) return false;
            try
            {
                var snapshot = JsonUtility.FromJson<PlayerProgressSnapshot>(File.ReadAllText(SavePath));
                if (snapshot == null || snapshot.version != 1 || snapshot.gold < 0 || snapshot.stats == null) return false;
                if (!stats.TryRestore(snapshot.stats)) return false;
                if (equipment != null && snapshot.equipment != null && snapshot.equipment.armorIds != null && snapshot.equipment.armorIds.Length == 4)
                    equipment.TryRestore(snapshot.equipment);
                return wallet.TryRestore(snapshot.gold);
            }
            catch (Exception e) { Debug.LogError("[PlayerProgress] Load failed: " + e.Message, this); return false; }
        }

        // Store the current wallet and powerup/buff state; inventory keeps its own existing persistence.
        public bool Save()
        {
            if (IsMultiplayerOrRemoteProxy(out _)) return false;
            if (!initialized || wallet == null || stats == null) return false;
            string temp = SavePath + ".tmp";
            saving = true;
            try
            {
                var snapshot = new PlayerProgressSnapshot
                {
                    gold = wallet.CurrentGold,
                    stats = stats.Capture(),
                    equipment = equipment != null ? equipment.Capture() : null
                };
                Directory.CreateDirectory(Application.persistentDataPath);
                File.WriteAllText(temp, JsonUtility.ToJson(snapshot, true));
                if (File.Exists(SavePath))
                {
                    try { File.Replace(temp, SavePath, null); }
                    catch (PlatformNotSupportedException) { File.Copy(temp, SavePath, true); File.Delete(temp); }
                }
                else File.Move(temp, SavePath);
                dirty = false;
                return true;
            }
            catch (Exception e) { Debug.LogError("[PlayerProgress] Save failed: " + e.Message, this); return false; }
            finally { saving = false; }
        }

        // Allow a manual Inspector context-menu save during Play Mode.
        [ContextMenu("Save Player Progress Now")]
        private void SaveFromInspector() => Save();

        // Flush the last pending change and release all observers on scene/player teardown.
        private void OnDisable()
        {
            if (!initialized) return;
            if (wallet != null) wallet.GoldChanged -= OnGoldChanged;
            if (stats != null && stats.Powerups != null) stats.Powerups.Changed -= MarkDirty;
            if (stats != null) stats.Buffs.Changed -= MarkDirty;
            if (equipment != null) equipment.Changed -= MarkDirty;
            if (dirty) Save();
            initialized = false;
        }

        // Persist data when the application is suspended or closed without waiting for debounce.
        private void OnApplicationPause(bool paused) { if (paused && dirty) Save(); }

        // Persist pending progress before runtime shutdown.
        private void OnApplicationQuit() { if (dirty) Save(); }
    }
}
