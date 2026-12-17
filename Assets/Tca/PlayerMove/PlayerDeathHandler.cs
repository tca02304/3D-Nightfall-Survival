using System.Collections;
using System.Collections.Generic;
using Nightfall.Multiplayer;
using UnityEngine;
using UnityEngine.AI;

namespace DucThanh
{
    [RequireComponent(typeof(PlayerStats))]
    public class PlayerDeathHandler : MonoBehaviour
    {
        [Header("Death Settings")]
        [Tooltip("Thời gian chạy animation Die trước khi đóng băng")]
        [SerializeField] private float dieAnimPlayDuration = 0.2f;

        [Tooltip("Tổng thời gian từ lúc chết tới lúc hiện màn hình Death / Destroy Player")]
        [SerializeField] private float destroyDelayAfterDeath = 2.0f;

        private PlayerStats playerStats;
        private PlayerController playerController;
        private FirstPersonCamera firstPersonCamera;
        private Coroutine activeDeathRoutine;
        private readonly List<Collider> disabledColliders = new List<Collider>();
        private string originalTag = "Player";
        private string originalName = "Player";
        private bool isNetworkDriven;
        private bool hasLocalInputAuthority = true;

        public bool HasLocalInputAuthority => hasLocalInputAuthority;

        private void Awake()
        {
            playerStats = GetComponent<PlayerStats>();
            playerController = GetComponent<PlayerController>();
            firstPersonCamera = GetComponent<FirstPersonCamera>();
            originalTag = string.IsNullOrEmpty(gameObject.tag) ? "Player" : gameObject.tag;
            originalName = gameObject.name;
        }

        public void ConfigureNetworkAuthority(bool networkDriven, bool inputAuthority)
        {
            isNetworkDriven = networkDriven;
            hasLocalInputAuthority = inputAuthority;
        }

        private void OnEnable()
        {
            if (playerStats != null)
            {
                playerStats.OnPlayerDied -= HandlePlayerDeath;
                playerStats.OnPlayerDied += HandlePlayerDeath;
            }
        }

        private void OnDisable()
        {
            if (playerStats != null)
                playerStats.OnPlayerDied -= HandlePlayerDeath;
        }

        private void HandlePlayerDeath()
        {
            GameObject rootObj = gameObject;

            if (!string.Equals(rootObj.tag, "Untagged", System.StringComparison.Ordinal))
                originalTag = rootObj.tag;
            if (!rootObj.name.EndsWith("_Dead", System.StringComparison.Ordinal))
                originalName = rootObj.name;

            // 1. Đổi tag và tên để AI quái mất dấu mục tiêu này
            rootObj.tag = "Untagged";
            rootObj.name = originalName + "_Dead";

            // 2. Tắt điều khiển và va chạm trên object bị chết
            if (!isNetworkDriven && playerController != null)
                playerController.enabled = false;

            var cc = rootObj.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            disabledColliders.Clear();
            foreach (var col in rootObj.GetComponentsInChildren<Collider>(true))
            {
                if (col == null || col is CharacterController || !col.enabled) continue;
                col.enabled = false;
                disabledColliders.Add(col);
            }

            // 3. Chỉ dừng quái đang nhắm vào nhân vật này (trong Single-player dừng toàn bộ)
            StopMonstersTargetingThisPlayer(rootObj.transform, stopAllRegardlessOfTarget: !isNetworkDriven);

            // 4. Trong Single-player tách Camera trước khi Destroy; trong Multiplayer giữ nguyên hierarchy để hồi sinh qua mạng!
            if (!isNetworkDriven)
            {
                var cam = rootObj.GetComponentInChildren<Camera>();
                if (cam != null)
                    cam.transform.SetParent(null);
            }
            else if (hasLocalInputAuthority)
            {
                var netPlayer = rootObj.GetComponent<FusionPlayerNetworkBehaviour>();
                if (netPlayer != null)
                    netPlayer.NotifyLocalDeathStateChanged(true);
            }

            // 5. Chạy animation Die và hiển thị màn hình Death chỉ trên đúng máy có HasInputAuthority
            if (activeDeathRoutine != null)
                StopCoroutine(activeDeathRoutine);
            activeDeathRoutine = StartCoroutine(DeathSequenceRoutine(rootObj));
        }

        /// <summary>
        /// Hồi sinh và khôi phục hoàn chỉnh trạng thái Player tại điểm Spawn (đồng bộ cho cả Host & Client).
        /// </summary>
        public void RestoreFromRespawn(Vector3 spawnPos, Quaternion spawnRot, bool enableCharacterController)
        {
            if (activeDeathRoutine != null)
            {
                StopCoroutine(activeDeathRoutine);
                activeDeathRoutine = null;
            }

            gameObject.tag = string.IsNullOrEmpty(originalTag) || originalTag == "Untagged" ? "Player" : originalTag;
            gameObject.name = string.IsNullOrEmpty(originalName) ? "Player" : originalName;

            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            transform.SetPositionAndRotation(spawnPos, spawnRot);
            Physics.SyncTransforms();

            for (int i = 0; i < disabledColliders.Count; i++)
            {
                if (disabledColliders[i] != null)
                    disabledColliders[i].enabled = true;
            }
            disabledColliders.Clear();

            if (cc != null)
                cc.enabled = enableCharacterController;

            if (playerStats != null)
                playerStats.ReviveFull();

            if (playerController != null)
            {
                playerController.enabled = !isNetworkDriven || hasLocalInputAuthority || enableCharacterController;
                playerController.ResetMotionState();
            }

            if (firstPersonCamera != null && hasLocalInputAuthority)
            {
                firstPersonCamera.ResetViewAngles(spawnRot.eulerAngles.y, 0f);
            }

            Animator anim = GetComponent<Animator>() ?? GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                anim.speed = 1f;
                anim.Rebind();
                if (anim.runtimeAnimatorController != null)
                {
                    try { anim.Play("Locomotion", 0, 0f); } catch { }
                    anim.Update(0.01f);
                }
            }
        }

        private void StopMonstersTargetingThisPlayer(Transform dyingPlayerTransform, bool stopAllRegardlessOfTarget)
        {
            bool MatchesTarget(Transform candidate)
            {
                if (stopAllRegardlessOfTarget) return true;
                if (candidate == null || dyingPlayerTransform == null) return false;
                return candidate == dyingPlayerTransform || candidate.IsChildOf(dyingPlayerTransform);
            }

            try
            {
                foreach (var enemy in Object.FindObjectsByType<NavMeshEnemyAI>(FindObjectsSortMode.None))
                {
                    if (enemy == null || !MatchesTarget(enemy.playerTarget)) continue;
                    enemy.playerTarget = null;
                    enemy.currentState = NavMeshEnemyAI.AIState.Patrol;
                    StopAgent(enemy.GetComponent<NavMeshAgent>());
                }

                foreach (var goblin in Object.FindObjectsByType<NavMeshGoblinAI>(FindObjectsSortMode.None))
                {
                    if (goblin == null || !MatchesTarget(goblin.playerTarget)) continue;
                    goblin.playerTarget = null;
                    goblin.currentState = NavMeshGoblinAI.AIState.Patrol;
                    StopAgent(goblin.GetComponent<NavMeshAgent>());
                }

                foreach (var wolf in Object.FindObjectsByType<WolfAI>(FindObjectsSortMode.None))
                {
                    if (wolf == null || !MatchesTarget(wolf.playerTarget)) continue;
                    wolf.playerTarget = null;
                    StopAgent(wolf.GetComponent<NavMeshAgent>());
                }

                foreach (var goblin in Object.FindObjectsByType<GoblinAI>(FindObjectsSortMode.None))
                {
                    if (goblin == null || !MatchesTarget(goblin.playerTarget)) continue;
                    goblin.playerTarget = null;
                    StopAgent(goblin.GetComponent<NavMeshAgent>());
                }

                // Quét thêm các script quái khác (Boss, Gronk...)
                foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                {
                    if (mb == null) continue;
                    var t = mb.GetType();
                    string typeName = t.Name;
                    if (typeName.Contains("Enemy") || typeName.Contains("Goblin") || typeName.Contains("Wolf") || typeName.Contains("Boss") || typeName.Contains("Gronk"))
                    {
                        var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                        var targetField = t.GetField("playerTarget", flags);
                        if (targetField == null) continue;

                        Transform currentTarget = targetField.GetValue(mb) as Transform;
                        if (!MatchesTarget(currentTarget)) continue;

                        targetField.SetValue(mb, null);

                        if (t.GetField("agent", flags)?.GetValue(mb) is NavMeshAgent ag)
                            StopAgent(ag);

                        if (t.GetField("animator", flags)?.GetValue(mb) is Animator a)
                        {
                            try { a.ResetTrigger("Attack"); } catch { }
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[PlayerDeathHandler] Lỗi khi dừng quái: {ex.Message}");
            }
        }

        private void StopAgent(NavMeshAgent agent)
        {
            if (agent != null && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }

        private IEnumerator DeathSequenceRoutine(GameObject rootObj)
        {
            Animator anim = rootObj.GetComponent<Animator>() ?? rootObj.GetComponentInChildren<Animator>();
            if (anim != null)
            {
                if (anim.layerCount > 1)
                    anim.SetLayerWeight(1, 0f);

                anim.speed = 1f;
                try { anim.Play("Die", 0, 0f); } catch { }
                try { anim.SetTrigger("Die"); } catch { }
            }

            // Chạy animation Die trong 0.2s rồi đóng băng
            if (isNetworkDriven)
                yield return new WaitForSecondsRealtime(dieAnimPlayDuration);
            else
                yield return new WaitForSeconds(dieAnimPlayDuration);

            if (anim != null)
                anim.speed = 0f;

            float remaining = Mathf.Max(0f, destroyDelayAfterDeath - dieAnimPlayDuration);
            if (isNetworkDriven)
                yield return new WaitForSecondsRealtime(remaining);
            else
                yield return new WaitForSeconds(remaining);

            activeDeathRoutine = null;

            // Chỉ hiển thị màn hình Death / Nút Restart trên máy sở hữu nhân vật (HasInputAuthority)
            if (!isNetworkDriven || hasLocalInputAuthority)
            {
                try { GameEvents.OnPlayerDied?.Invoke(); } catch { }
            }

            // Trong Single-player hủy object như cũ; trong Multiplayer giữ NetworkObject để Restart hồi sinh chuẩn qua mạng
            if (!isNetworkDriven)
            {
                Destroy(rootObj);
            }
        }
    }
}
