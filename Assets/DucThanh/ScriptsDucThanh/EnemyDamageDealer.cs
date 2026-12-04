using System;
using UnityEngine;
using Nightfall.Stats;

namespace DucThanh
{
    /// <summary>
    /// Component quản lý sát thương từ Enemy lên Player thông qua Weapon Hitbox đồng bộ với Animation Attack.
    /// - Khi quái không tấn công: toàn bộ vùng va chạm vũ khí (EnemyWeaponHitbox) luôn TẮT.
    /// - Chỉ bật vùng va chạm khi Animation Event 'EnableWeaponHitbox' được gọi trong lúc quái đang ở state Attack.
    /// - Tự động tắt ngay khi gọi 'DisableWeaponHitbox', thoát animation Attack, bị ngắt đòn, chết hoặc về Pool.
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyDamageDealer : MonoBehaviour
    {
        [Header("Damage Settings (Chỉ số sát thương)")]
        [Tooltip("Lượng sát thương gây lên Player mỗi đòn đánh (sát thương chuẩn theo ngày)")]
        [SerializeField] private float baseDamage = 15f;

        [Header("Attack Timing (Nhịp đánh)")]
        [Tooltip("Thời gian giãn cách tối thiểu giữa 2 lần gây sát thương (giây)")]
        [SerializeField] private float attackInterval = 1.0f;

        [Tooltip("Giữ lại để tương thích dữ liệu cũ")]
        [SerializeField] private float hitDelay = 0.15f;

        [Header("Range & Target (Phạm vi & Mục tiêu)")]
        [Tooltip("Khoảng cách tấn công tham khảo (m)")]
        [SerializeField] private float maxAttackRange = 2.5f;

        [Tooltip("Tag của Player để nhận diện")]
        [SerializeField] private string playerTag = "Player";

        [HideInInspector]
        [SerializeField] private bool autoDealDamageInRange = false;

        [Header("Weapon Hitbox (Vùng va chạm vũ khí)")]
        [Tooltip("Danh sách hitbox trên vũ khí/mỏ/hàm quái. Để trống sẽ tự tìm trong các object con.")]
        [SerializeField] private EnemyWeaponHitbox[] weaponHitboxes;

        [Tooltip("Bật = chỉ tính va chạm vào collider thân/gốc của Player (CharacterController), bỏ qua vũ khí cầm tay của Player.")]
        [SerializeField] private bool bodyColliderOnly = true;

        [Tooltip("Mỗi lần bật hitbox (một nhát vung) chỉ trừ máu tối đa 1 lần.")]
        [SerializeField] private bool oneHitPerSwingWindow = true;

        [Tooltip("Khoảng chống trùng tối thiểu giữa 2 nhát chém (giây) khi oneHitPerSwingWindow bật.")]
        [SerializeField] private float minSwingHitDebounce = 0.15f;

        [Header("Attack Animation Sync (Đồng bộ Animation tấn công)")]
        [Tooltip("Danh sách tên state tấn công trong Animator. Ngoài các state này hitbox sẽ luôn bị ép tắt.")]
        [SerializeField] private string[] attackStateNames = {
            "Attack",
            "Attack1_hogblin",
            "Attack2_hogoblin",
            "GoblinMelee",
            "AttackMelee",
            "WolfAttack",
            "Bite",
            "AttackRange"
        };

        [Tooltip("Bắt buộc Animator phải đang ở state tấn công mới cho phép bật hitbox.")]
        [SerializeField] private bool requireAttackAnimation = true;

        [Tooltip("Dự phòng: tự bật/tắt hitbox theo normalizedTime nếu clip không có Animation Event.")]
        [SerializeField] private bool useNormalizedTimeFallback = false;

        [Range(0f, 1f)]
        [SerializeField] private float fallbackWindowStart = 0.25f;

        [Range(0f, 1f)]
        [SerializeField] private float fallbackWindowEnd = 0.60f;

        [Header("Close-Range Strike Zone (Chống đánh trượt khi áp sát)")]
        [Tooltip("Chỉ kiểm tra trong lúc hitbox đang mở (EnableWeaponHitbox -> DisableWeaponHitbox) để chống đánh trượt khi Player áp sát.")]
        [SerializeField] private bool enableCloseRangeStrikeCheck = false;

        [SerializeField] private float strikeReachPadding = 0.35f;

        [Range(15f, 180f)]
        [SerializeField] private float strikeConeAngle = 70f;

        [SerializeField] private float maxVerticalStrikeDelta = 2.5f;

        [Header("Optional Armor (Tùy chọn giáp)")]
        [Tooltip("Bật tính năng giảm sát thương qua giáp")]
        [SerializeField] private bool useArmorMitigation = false;
        [SerializeField] private float targetArmor = 0f;

        private Transform playerTransform;
        private PlayerStats playerStats;
        private Collider playerBodyCollider;
        private EnemyStats enemyStats;
        private Animator animator;
        private NavMeshEnemyAI navMeshEnemyAI;
        private int[] attackStateHashes;

        private float nextDamageAllowedTime = 0f;
        private bool isHitboxWindowOpen = false;
        private bool hasHitDuringCurrentWindow = false;

        public event Action<float> OnDamageDealt;

        public float BaseDamage => baseDamage;
        public float AttackInterval => attackInterval;
        public float MaxAttackRange => maxAttackRange;
        public bool IsWeaponHitboxActive => isHitboxWindowOpen;
        public bool HasHitCurrentSwing => hasHitDuringCurrentWindow;
        public bool IsEnemyDead => (enemyStats != null && enemyStats.IsDead) || (navMeshEnemyAI != null && navMeshEnemyAI.IsDead);

        public Collider PlayerBodyCollider
        {
            get
            {
                EnsurePlayerTarget();
                if (playerBodyCollider == null && playerTransform != null)
                {
                    playerBodyCollider = playerTransform.GetComponent<Collider>();
                }
                return playerBodyCollider;
            }
        }

        public int PlayerLayerMask
        {
            get
            {
                EnsurePlayerTarget();
                if (playerBodyCollider != null) return 1 << playerBodyCollider.gameObject.layer;
                if (playerTransform != null) return 1 << playerTransform.gameObject.layer;
                return ~0;
            }
        }

        /// <summary>
        /// Kiểm tra nhanh Player còn sống và có máu > 0 không
        /// </summary>
        public bool IsPlayerAlive => playerStats != null && !playerStats.IsDead && playerStats.CurrentHealth > 0f;

        private void Awake()
        {
            enemyStats = GetComponent<EnemyStats>();
            if (enemyStats != null && enemyStats.CurrentDamage > 0f)
            {
                baseDamage = enemyStats.CurrentDamage;
            }

            animator = GetComponent<Animator>();
            navMeshEnemyAI = GetComponent<NavMeshEnemyAI>();

            BuildAttackStateHashes();
            InitializeWeaponHitboxes();
        }

        private void OnEnable()
        {
            if (enemyStats != null)
            {
                enemyStats.OnDeath += HandleEnemyDeath;
            }

            nextDamageAllowedTime = 0f;
            hasHitDuringCurrentWindow = false;
            DisableWeaponHitbox();
        }

        private void OnDisable()
        {
            if (enemyStats != null)
            {
                enemyStats.OnDeath -= HandleEnemyDeath;
            }

            DisableWeaponHitbox();
        }

        private void Start()
        {
            if (enemyStats != null && enemyStats.CurrentDamage > 0f)
            {
                baseDamage = enemyStats.CurrentDamage;
            }

            FindPlayerTarget();
            DisableWeaponHitbox();
        }

        private void Update()
        {
            if (IsEnemyDead || !EnsurePlayerTarget() || !IsPlayerAlive)
            {
                if (isHitboxWindowOpen)
                {
                    DisableWeaponHitbox();
                }
                return;
            }

            if (animator == null) return;

            bool inAttackAnim = IsPlayingAttackAnimation(out float normalizedTime);

            // An toàn: nếu không còn ở animation tấn công (hết đòn hoặc bị ngắt bởi Knockback) thì tắt hitbox ngay
            if (requireAttackAnimation && !inAttackAnim && isHitboxWindowOpen)
            {
                DisableWeaponHitbox();
                return;
            }

            // Chế độ dự phòng theo normalizedTime (khi không dùng Animation Event)
            if (useNormalizedTimeFallback && inAttackAnim)
            {
                float t = normalizedTime % 1f;
                bool inWindow = t >= fallbackWindowStart && t <= fallbackWindowEnd;
                if (inWindow && !isHitboxWindowOpen)
                {
                    EnableWeaponHitbox();
                }
                else if (!inWindow && isHitboxWindowOpen)
                {
                    DisableWeaponHitbox();
                }
            }
        }

        private void LateUpdate()
        {
            if (isHitboxWindowOpen && enableCloseRangeStrikeCheck && !hasHitDuringCurrentWindow && !IsEnemyDead && EnsurePlayerTarget() && IsPlayerAlive)
            {
                CheckCloseRangeStrike();
            }
        }

        private void BuildAttackStateHashes()
        {
            if (attackStateNames == null || attackStateNames.Length == 0)
            {
                attackStateHashes = Array.Empty<int>();
                return;
            }

            attackStateHashes = new int[attackStateNames.Length];
            for (int i = 0; i < attackStateNames.Length; i++)
            {
                attackStateHashes[i] = string.IsNullOrEmpty(attackStateNames[i]) ? 0 : Animator.StringToHash(attackStateNames[i]);
            }
        }

        private void InitializeWeaponHitboxes()
        {
            if (weaponHitboxes == null || weaponHitboxes.Length == 0)
            {
                weaponHitboxes = GetComponentsInChildren<EnemyWeaponHitbox>(true);
            }

            if (weaponHitboxes == null) return;

            for (int i = 0; i < weaponHitboxes.Length; i++)
            {
                if (weaponHitboxes[i] != null)
                {
                    weaponHitboxes[i].SetOwner(this);
                    weaponHitboxes[i].SetActiveHitbox(false);
                }
            }

            isHitboxWindowOpen = false;
            hasHitDuringCurrentWindow = false;
        }

        private void HandleEnemyDeath()
        {
            DisableWeaponHitbox();
        }

        /// <summary>
        /// Gọi từ Animation Event "EnableWeaponHitbox" ở khung hình bắt đầu vung đòn.
        /// </summary>
        public void EnableWeaponHitbox()
        {
            if (IsEnemyDead || !EnsurePlayerTarget() || !IsPlayerAlive)
            {
                DisableWeaponHitbox();
                return;
            }

            if (requireAttackAnimation && animator != null && !IsPlayingAttackAnimation(out _))
            {
                return;
            }

            isHitboxWindowOpen = true;
            hasHitDuringCurrentWindow = false;
            SetHitboxesEnabled(true);

            if (enableCloseRangeStrikeCheck && !hasHitDuringCurrentWindow)
            {
                CheckCloseRangeStrike();
            }
        }

        /// <summary>
        /// Gọi từ Animation Event "DisableWeaponHitbox" khi kết thúc khung hình vung đòn.
        /// </summary>
        public void DisableWeaponHitbox()
        {
            isHitboxWindowOpen = false;
            SetHitboxesEnabled(false);
        }

        private void SetHitboxesEnabled(bool enabled)
        {
            if (weaponHitboxes == null) return;

            for (int i = 0; i < weaponHitboxes.Length; i++)
            {
                if (weaponHitboxes[i] != null)
                {
                    weaponHitboxes[i].SetActiveHitbox(enabled);
                }
            }
        }

        /// <summary>
        /// Được EnemyWeaponHitbox gọi khi collider vũ khí chạm vào một Collider lúc hitbox đang bật.
        /// </summary>
        public void NotifyWeaponHit(Collider other)
        {
            if (!isHitboxWindowOpen || IsEnemyDead) return;

            if (playerTransform == null || playerStats == null)
            {
                FindPlayerTarget();
                if (playerTransform == null || playerStats == null) return;
            }

            if (!IsPlayerAlive)
            {
                DisableWeaponHitbox();
                return;
            }

            if (oneHitPerSwingWindow && hasHitDuringCurrentWindow) return;
            if (Time.time < nextDamageAllowedTime) return;
            if (!IsPlayerBodyCollider(other)) return;

            ExecuteDamage();
            hasHitDuringCurrentWindow = true;
            nextDamageAllowedTime = Time.time + (oneHitPerSwingWindow ? minSwingHitDebounce : attackInterval);
        }

        private bool EnsurePlayerTarget()
        {
            if (playerTransform == null || playerStats == null)
            {
                FindPlayerTarget();
            }
            return playerTransform != null && playerStats != null;
        }

        public bool TryGetPlayerBodyCapsule(out Vector3 top, out Vector3 bottom, out float radius)
        {
            top = Vector3.zero;
            bottom = Vector3.zero;
            radius = 0.5f;

            if (!EnsurePlayerTarget() || playerTransform == null) return false;

            if (playerBodyCollider == null)
            {
                playerBodyCollider = playerTransform.GetComponent<Collider>();
            }

            if (playerBodyCollider is CharacterController cc)
            {
                Vector3 sc = cc.transform.lossyScale;
                radius = cc.radius * Mathf.Max(Mathf.Abs(sc.x), Mathf.Abs(sc.z));
                float height = Mathf.Max(cc.height * Mathf.Abs(sc.y), radius * 2f);
                Vector3 center = cc.transform.TransformPoint(cc.center);
                float half = Mathf.Max(0f, height * 0.5f - radius);
                top = center + Vector3.up * half;
                bottom = center - Vector3.up * half;
                return true;
            }

            if (playerBodyCollider != null)
            {
                Bounds b = playerBodyCollider.bounds;
                radius = Mathf.Max(b.extents.x, b.extents.z);
                float half = Mathf.Max(0f, b.extents.y - radius);
                top = b.center + Vector3.up * half;
                bottom = b.center - Vector3.up * half;
                return true;
            }

            Vector3 fallbackCenter = playerTransform.position + Vector3.up * 1f;
            top = fallbackCenter + Vector3.up * 0.5f;
            bottom = fallbackCenter - Vector3.up * 0.5f;
            return true;
        }

        private void CheckCloseRangeStrike()
        {
            if (!isHitboxWindowOpen || hasHitDuringCurrentWindow || IsEnemyDead || !IsPlayerAlive) return;
            if (!TryGetPlayerBodyCapsule(out Vector3 capA, out Vector3 capB, out float capRadius)) return;

            Vector3 origin = (navMeshEnemyAI != null && navMeshEnemyAI.attackPoint != null)
                ? navMeshEnemyAI.attackPoint.position
                : transform.position + Vector3.up * (navMeshEnemyAI != null ? navMeshEnemyAI.hitOriginHeight : 1f);

            float effectiveReach = (navMeshEnemyAI != null ? navMeshEnemyAI.attackReach : maxAttackRange) + strikeReachPadding;
            Vector3 closestOnCapsule = ClosestPointOnSegment(capA, capB, origin);
            float distToSurface = Mathf.Max(0f, Vector3.Distance(origin, closestOnCapsule) - capRadius);

            if (distToSurface > effectiveReach) return;
            if (Mathf.Abs(origin.y - closestOnCapsule.y) > maxVerticalStrikeDelta) return;

            Vector3 toPlayer = playerTransform.position - transform.position;
            toPlayer.y = 0f;
            float allowedAngle = Mathf.Max(strikeConeAngle, navMeshEnemyAI != null ? navMeshEnemyAI.attackAngle + 15f : strikeConeAngle);
            if (toPlayer.sqrMagnitude > 0.36f && Vector3.Angle(transform.forward, toPlayer) > allowedAngle)
            {
                return;
            }

            Collider targetCol = PlayerBodyCollider;
            if (targetCol != null)
            {
                NotifyWeaponHit(targetCol);
            }
        }

        public static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float lenSqr = ab.sqrMagnitude;
            if (lenSqr <= 1e-6f) return a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSqr);
            return a + ab * t;
        }

        private bool IsPlayerBodyCollider(Collider col)
        {
            if (col == null) return false;

            if (playerTransform != null)
            {
                if (bodyColliderOnly)
                {
                    if (playerBodyCollider == null)
                    {
                        playerBodyCollider = playerTransform.GetComponent<Collider>();
                    }

                    if (playerBodyCollider != null)
                    {
                        return col == playerBodyCollider || col.gameObject == playerTransform.gameObject;
                    }

                    // Dự phòng nếu collider thân không nằm trực tiếp ở root
                    return (col.transform == playerTransform || col.transform.IsChildOf(playerTransform))
                        && !col.name.ToLowerInvariant().Contains("weapon");
                }

                return col.transform == playerTransform || col.transform.IsChildOf(playerTransform);
            }

            return col.CompareTag(playerTag);
        }

        private bool IsPlayingAttackAnimation(out float normalizedTime)
        {
            normalizedTime = 0f;
            if (animator == null || attackStateHashes == null || attackStateHashes.Length == 0) return false;

            for (int layer = 0; layer < animator.layerCount; layer++)
            {
                AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(layer);
                if (IsAttackStateHash(current.shortNameHash))
                {
                    normalizedTime = current.normalizedTime;
                    return true;
                }

                if (animator.IsInTransition(layer))
                {
                    AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(layer);
                    if (IsAttackStateHash(next.shortNameHash))
                    {
                        normalizedTime = next.normalizedTime;
                        return true;
                    }
                }
            }

            return false;
        }

        private bool IsAttackStateHash(int shortNameHash)
        {
            for (int i = 0; i < attackStateHashes.Length; i++)
            {
                if (attackStateHashes[i] != 0 && attackStateHashes[i] == shortNameHash)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Cập nhật sát thương gốc (thường được gọi bởi EnemyStats khi qua ngày mới)
        /// </summary>
        public void SetBaseDamage(float newDamage)
        {
            baseDamage = Mathf.Max(1f, newDamage);
        }

        /// <summary>
        /// Hàm có thể gọi thủ công từ Animation Event hoặc trigger của quái
        /// </summary>
        public void DealDamageToPlayer()
        {
            if (IsEnemyDead || !IsPlayerAlive) return;
            if (Time.time < nextDamageAllowedTime) return;

            ExecuteDamage();
            nextDamageAllowedTime = Time.time + attackInterval;
        }

        /// <summary>
        /// Thực hiện trừ máu Player với sát thương chuẩn xác (không random)
        /// </summary>
        private void ExecuteDamage()
        {
            if (playerStats == null || !IsPlayerAlive) return;

            float calculatedDamage = CalculateDamage(baseDamage);
            playerStats.ApplyCombatDamage(calculatedDamage);

            OnDamageDealt?.Invoke(calculatedDamage);
            Debug.Log($"<color=orange>[EnemyDamageDealer] {gameObject.name} đã gây <b>{calculatedDamage:F1}</b> sát thương lên Player! (Máu Player còn: {playerStats.CurrentHealth:F0}/{playerStats.MaxHealth:F0})</color>");
        }

        /// <summary>
        /// Tính toán sát thương cố định chuẩn xác theo ngày
        /// </summary>
        public float CalculateDamage(float rawDamage)
        {
            if (useArmorMitigation && targetArmor > 0f)
            {
                float mitigation = 100f / (100f + targetArmor);
                rawDamage *= mitigation;
            }

            // Every enemy and boss using this damage dealer respects current Player defense buffs.
            if (playerStats != null)
            {
                var derived = playerStats.GetComponent<PlayerStatProvider>();
                if (derived != null) rawDamage = derived.GetDamageAfterDefense(rawDamage);
            }
            return Mathf.Max(0f, Mathf.Round(rawDamage * 10f) / 10f);
        }

        private void FindPlayerTarget()
        {
            GameObject pObj = GameObject.FindGameObjectWithTag(playerTag);
            if (pObj == null)
            {
                pObj = GameObject.Find("Player") ?? GameObject.Find("PlayerCube");
            }

            if (pObj != null)
            {
                playerTransform = pObj.transform;
                playerStats = pObj.GetComponentInParent<PlayerStats>() ?? pObj.GetComponentInChildren<PlayerStats>();
                playerBodyCollider = pObj.GetComponent<Collider>();
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = IsPlayerAlive ? Color.red : Color.gray;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 1f, maxAttackRange);
        }
    }
}
