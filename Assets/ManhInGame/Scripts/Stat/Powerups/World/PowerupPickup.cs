using System;
using System.Text;
using UnityEngine;

namespace Nightfall.Stats
{
    [DisallowMultipleComponent]
    public sealed class PowerupPickup : MonoBehaviour
    {
        [SerializeField] private PowerupDefinitionSO definition;
        [SerializeField, Min(1)] private int stacks = 1;
        [SerializeField] private SpriteRenderer iconRenderer;
        [SerializeField, Min(.1f)] private float pickupRadius = .8f;
        private bool claimed;
        public PowerupDefinitionSO Definition => definition;

        public bool IsAvailable => !claimed && isActiveAndEnabled && definition != null;
        public int Stacks => stacks;
        public string PickupDisplayName => definition != null && !string.IsNullOrWhiteSpace(definition.DisplayName)
            ? definition.DisplayName : (definition != null ? definition.Code : "Powerup");

        // Install a dedicated trigger on the root Rigidbody so inherited solid colliders never prevent pickup.
        private void Awake()
        {
            SphereCollider trigger = null;
            foreach (var c in GetComponents<SphereCollider>())
                if (c.isTrigger) { trigger = c; break; }
            if (trigger == null) trigger = gameObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = pickupRadius;
            var rb = GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        // Initialize a spawned pickup with an approved catalog definition.
        public void Setup(PowerupDefinitionSO powerup, int amount = 1)
        {
            definition = powerup; stacks = Mathf.Max(1, amount); claimed = false;
            if (iconRenderer != null) iconRenderer.sprite = powerup != null ? powerup.Icon : null;
            RefreshRarityVisual();
        }

        // Collect only on E and print the actual before/after derived stats and conditional effects.
        public bool TryCollect(PlayerStatProvider player)
        {
            if (claimed || definition == null || player == null || player.Powerups == null ||
                !player.Powerups.CanAdd(definition.Code, stacks)) return false;

            StatType[] types = (StatType[])Enum.GetValues(typeof(StatType));
            float[] before = new float[types.Length];
            for (int i = 0; i < types.Length; i++) before[i] = player.GetStat(types[i]);
            int oldStacks = player.Powerups.GetStacks(definition.Code);

            claimed = true;
            if (!player.TryGrantPowerup(definition, stacks)) { claimed = false; return false; }

            var log = new StringBuilder();
            log.Append($"[Powerup] PICKED {PickupDisplayName} ({definition.Code}) x{stacks}; " +
                       $"stack {oldStacks} -> {player.Powerups.GetStacks(definition.Code)}; rarity={definition.Rarity}");
            int changed = 0;
            for (int i = 0; i < types.Length; i++)
            {
                float after = player.GetStat(types[i]);
                if (Mathf.Abs(after - before[i]) < 0.0001f) continue;
                log.Append($"\n  + {types[i]}: {before[i]:0.###} -> {after:0.###} ({after - before[i]:+0.###;-0.###;0})");
                changed++;
            }
            if (changed == 0) log.Append("\n  No immediate stat change under current gameplay conditions.");
            foreach (var rule in definition.RuntimeEffects)
                if (rule.condition == PowerupCondition.OnCrit || rule.condition == PowerupCondition.OnKill ||
                    rule.condition == PowerupCondition.LowHealth || rule.condition == PowerupCondition.MissingHealth ||
                    rule.condition == PowerupCondition.Moving || rule.condition == PowerupCondition.Falling)
                    log.Append($"\n  Conditional: {rule.condition} -> {rule.stat} ({rule.mode}), " +
                               $"current-stack magnitude {rule.Evaluate(player.Powerups.GetStacks(definition.Code)):0.###}");

            Debug.Log(log.ToString(), this);
            gameObject.SetActive(false);
            Destroy(gameObject);
            return true;
        }

        // Configure the floating icon, rarity-colored outline and rotating aura for a scene or prefab pickup.
        private void RefreshRarityVisual()
        {
            if (definition == null) return;
            PowerupRarityVisual visual = GetComponent<PowerupRarityVisual>();
            if (visual == null) visual = gameObject.AddComponent<PowerupRarityVisual>();
            visual.Configure(definition);
        }

        // Validate an actual 3D mesh source so chests never charge gold for an invisible reward.
        public static bool CanSpawnWorldVisual(PowerupDefinitionSO powerup, PowerupPickup prefab = null)
        {
            if (powerup == null) return false;
            if (powerup.WorldVisualPrefab != null)
                return powerup.WorldVisualPrefab.GetComponentInChildren<MeshRenderer>(true) != null ||
                       powerup.WorldVisualPrefab.GetComponentInChildren<SkinnedMeshRenderer>(true) != null;
            if (prefab == null) return false;
            return prefab.GetComponentInChildren<MeshRenderer>(true) != null ||
                   prefab.GetComponentInChildren<SkinnedMeshRenderer>(true) != null;
        }

        // Spawn a pickup containing a real mesh prefab, not a generated primitive or 2D sprite.
        public static PowerupPickup Spawn(PowerupDefinitionSO powerup, Vector3 position, int amount = 1, PowerupPickup prefab = null)
        {
            if (powerup == null || amount <= 0 || !CanSpawnWorldVisual(powerup, prefab))
            {
                Debug.LogError($"[Powerup] Missing 3D World Visual Prefab for '{(powerup != null ? powerup.Code : "null")}'. " +
                               "Assign a mesh-only prefab on PowerupDefinitionSO.World Visual Prefab, " +
                               "or supply a Pickup Prefab with a 3D MeshRenderer.");
                return null;
            }

            GameObject root = prefab != null ? Instantiate(prefab.gameObject, position, Quaternion.identity)
                                             : new GameObject("Powerup_" + powerup.Code);
            root.transform.position = position;
            var pickup = root.GetComponent<PowerupPickup>();
            if (pickup == null) pickup = root.AddComponent<PowerupPickup>();

            if (powerup.WorldVisualPrefab != null)
            {
                // A per-definition mesh takes precedence over any shared placeholder visual in the pickup shell.
                Transform oldVisual = root.transform.Find("Visual");
                if (oldVisual != null) { oldVisual.gameObject.SetActive(false); Destroy(oldVisual.gameObject); }
                var visual = Instantiate(powerup.WorldVisualPrefab, root.transform);
                visual.name = "Visual";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                // Child geometry must not interfere with the dedicated root interaction trigger.
                foreach (var col in visual.GetComponentsInChildren<Collider>(true)) col.enabled = false;
                foreach (var body in visual.GetComponentsInChildren<Rigidbody>(true))
                { body.isKinematic = true; body.useGravity = false; }
            }
            pickup.Setup(powerup, amount);
            if (pickup.iconRenderer != null) pickup.iconRenderer.enabled = false;
            return pickup;
        }
    }
}
