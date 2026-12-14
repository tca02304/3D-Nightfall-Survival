using System.Collections.Generic;
using UnityEngine;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Deterministic world pickup registry for multiplayer synchronization.
    /// Computes stable spatial keys for ground pickups (CollectableRock) so when any peer
    /// collects a mushroom/stone/ore/wheat node, remote peers deplete the exact same node
    /// without duplicating items or replacing the existing pickup system.
    /// </summary>
    public static class NetworkWorldPickupRegistry
    {
        private static readonly Dictionary<string, CollectableRock> ActiveNodes = new Dictionary<string, CollectableRock>();
        private static readonly HashSet<string> ClaimedKeys = new HashSet<string>();
        private static readonly HashSet<string> PendingLocalClaims = new HashSet<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveNodes.Clear();
            ClaimedKeys.Clear();
            PendingLocalClaims.Clear();
        }

        public static void Clear()
        {
            ActiveNodes.Clear();
            ClaimedKeys.Clear();
            PendingLocalClaims.Clear();
        }

        public static string ComputeKey(string itemCode, Vector3 worldPos)
        {
            int qx = Mathf.RoundToInt(worldPos.x * 2f);
            int qy = Mathf.RoundToInt(worldPos.y * 2f);
            int qz = Mathf.RoundToInt(worldPos.z * 2f);
            string code = string.IsNullOrEmpty(itemCode) ? "item" : itemCode.Trim().ToLowerInvariant();
            return $"{code}:{qx},{qy},{qz}";
        }

        public static bool RegisterNode(CollectableRock node, out string key)
        {
            key = string.Empty;
            if (node == null) return false;
            key = ComputeKey(node.ResolvedItemCode, node.transform.position);
            if (ClaimedKeys.Contains(key))
                return false;
            ActiveNodes[key] = node;
            return true;
        }

        public static void UnregisterNode(string key, CollectableRock node)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (ActiveNodes.TryGetValue(key, out var existing) && existing == node)
                ActiveNodes.Remove(key);
        }

        /// <summary>
        /// Called on the authoritative Host to atomically claim a world pickup node.
        /// Prevents two players from collecting the exact same world item.
        /// </summary>
        public static bool TryAuthoritativeClaim(string key)
        {
            if (string.IsNullOrEmpty(key) || ClaimedKeys.Contains(key))
                return false;
            ClaimedKeys.Add(key);
            return true;
        }

        /// <summary>
        /// Initiates a local pickup claim in multiplayer.
        /// For Host, claims immediately and broadcasts. For Client, sends RPC to Host and waits for approval.
        /// </summary>
        public static bool RequestLocalCollect(string key)
        {
            if (string.IsNullOrEmpty(key) || ClaimedKeys.Contains(key) || PendingLocalClaims.Contains(key))
                return false;

            PendingLocalClaims.Add(key);
            if (NightfallMultiplayerManager.Instance != null && NightfallMultiplayerManager.Instance.IsMultiplayerActive)
                NightfallMultiplayerManager.Instance.NotifyLocalPickupClaimed(key);
            return true;
        }

        public static void CompleteApprovedLocalClaim(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            PendingLocalClaims.Remove(key);
            ClaimedKeys.Add(key);
            if (ActiveNodes.TryGetValue(key, out CollectableRock node) && node != null)
            {
                ActiveNodes.Remove(key);
                node.CompleteAuthoritativeNetworkPickup();
            }
        }

        public static void NotifyLocalCollected(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            PendingLocalClaims.Remove(key);
            ClaimedKeys.Add(key);
            ActiveNodes.Remove(key);
            if (NightfallMultiplayerManager.Instance != null && NightfallMultiplayerManager.Instance.IsMultiplayerActive)
                NightfallMultiplayerManager.Instance.NotifyLocalPickupClaimed(key);
        }

        public static bool ApplyRemoteClaim(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            PendingLocalClaims.Remove(key);
            ClaimedKeys.Add(key);
            if (ActiveNodes.TryGetValue(key, out CollectableRock node) && node != null)
            {
                ActiveNodes.Remove(key);
                node.ForceRemoteDeplete();
                return true;
            }
            return false;
        }
    }
}
