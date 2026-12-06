using System;
using System.Collections;
using UnityEngine;

namespace Nightfall.Stats
{
    public enum ChestOpenResult { Success, AlreadyOpened, MissingConfiguration, InsufficientGold, NoEligibleReward, GrantFailed }

    [DisallowMultipleComponent]
    public sealed class ChestPowerupReward : MonoBehaviour
    {
        [SerializeField] private ChestDropTableSO dropTable;
        [SerializeField] private Transform rewardPoint;
        [SerializeField] private PowerupPickup pickupPrefab;
        [SerializeField] private bool spawnPickup = true;
        [SerializeField, Min(0f)] private float pickupSpawnDelay = 0.22f;
        [SerializeField, Min(0f)] private float spawnAboveBoundsOffset = 0.10f;
        private readonly System.Random rng = new System.Random(Guid.NewGuid().GetHashCode());
        private bool opening, opened;
        public bool IsOpened => opened;
        public int GoldCost => dropTable != null ? dropTable.GoldCost : -1;
        public ChestDropTableSO Table => dropTable;
        public event Action<PowerupDefinitionSO> Opened;

        // Configure the table when the existing teammate spawner already knows the chest tier.
        public void Configure(ChestDropTableSO table) { if (!opening && !opened) dropTable = table; }

        // Validate reward and player, charge once, then grant or spawn one pickup; keep original chest spawning unchanged.
        public ChestOpenResult TryOpen(PlayerStatProvider player)
        {
            if (opening || opened) return ChestOpenResult.AlreadyOpened;
            if (dropTable == null || player == null || player.Powerups == null) return ChestOpenResult.MissingConfiguration;
            var wallet = player.GetComponent<GoldWallet>();
            if (dropTable.GoldCost > 0 && wallet == null) return ChestOpenResult.MissingConfiguration;
            if (dropTable.GoldCost > 0 && !wallet.CanSpend(dropTable.GoldCost)) return ChestOpenResult.InsufficientGold;
            opening = true;
            try
            {
                PowerupDefinitionSO reward;
                try { reward = ChestLootRoller.RollPowerup(dropTable, rng, player.Powerups); }
                catch (ArgumentException e) { Debug.LogError("[ChestReward] " + e.Message, this); return ChestOpenResult.MissingConfiguration; }
                if (reward == null || !player.Powerups.CanAdd(reward.Code)) return ChestOpenResult.NoEligibleReward;
                if (spawnPickup && !PowerupPickup.CanSpawnWorldVisual(reward, pickupPrefab))
                {
                    Debug.LogError($"[ChestReward] Cannot open '{name}': '{reward.Code}' has no 3D world visual. " +
                                   "Assign World Visual Prefab in its PowerupDefinitionSO or a 3D Pickup Prefab.", this);
                    return ChestOpenResult.MissingConfiguration;
                }
                int cost = dropTable.GoldCost;
                if (cost > 0 && !wallet.TrySpendGold(cost)) return ChestOpenResult.InsufficientGold;
                // When not spawning a world pickup, grant immediately and refund on failure.
                if (!spawnPickup && !player.TryGrantPowerup(reward))
                {
                    if (cost > 0) wallet.TryAddGold(cost);
                    return ChestOpenResult.GrantFailed;
                }
                opened = true;
                Opened?.Invoke(reward); // Trigger chest opening before the pickup appears.
                if (spawnPickup) StartCoroutine(SpawnPickupAfterOpen(reward, player, wallet, cost));
                return ChestOpenResult.Success;
            }
            finally { opening = false; }
        }

        // Wait for the lid animation, then spawn a single pickup outside the moving lid hierarchy.
        private IEnumerator SpawnPickupAfterOpen(PowerupDefinitionSO reward, PlayerStatProvider player, GoldWallet wallet, int paidGold)
        {
            if (pickupSpawnDelay > 0f) yield return new WaitForSeconds(pickupSpawnDelay);
            Vector3 position = ResolveRewardSpawnPosition();
            PowerupPickup spawned = PowerupPickup.Spawn(reward, position, 1, pickupPrefab);
            if (spawned != null) yield break;
            Debug.LogError("[ChestReward] Failed to spawn powerup; refunding gold and unlocking chest.", this);
            if (paidGold > 0 && wallet != null) wallet.TryAddGold(paidGold);
            opened = false;
        }

        private Vector3 ResolveRewardSpawnPosition()
        {
            if (rewardPoint != null) return rewardPoint.position;
            var cols = GetComponentsInChildren<Collider>(false);
            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                if (c == null || !c.enabled || c.isTrigger) continue;
                Bounds b = c.bounds;
                return new Vector3(b.center.x, b.max.y + spawnAboveBoundsOffset, b.center.z);
            }
            var rend = GetComponentInChildren<Renderer>(false);
            if (rend != null)
            {
                Bounds b = rend.bounds;
                return new Vector3(b.center.x, b.max.y + spawnAboveBoundsOffset, b.center.z);
            }
            return transform.position + Vector3.up * 0.75f;
        }

        // Reset only for a deliberately new pooled chest spawn, never on a regular UI close/open.
        public void ResetForNewSpawn() { if (!opening) opened = false; }

        // Restore an explicitly saved state for a chest with a stable world identity managed by the spawner.
        public void RestoreOpenedState(bool wasOpened) { if (!opening) opened = wasOpened; }
    }
}
