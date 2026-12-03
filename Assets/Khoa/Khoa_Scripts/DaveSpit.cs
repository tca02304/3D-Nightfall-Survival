using DucThanh;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Cho quái đánh xa (Dave lửa / sét / nước, Wyvern) khạc cầu bằng animation tấn công xa.
/// Player vào tầm -> quay mặt về Player -> chạy state attackStateName.
/// Clip tấn công có sẵn Animation Event "SpawnProjectile": đúng khung há mỏ thì cầu bay ra.
/// Mỗi loại Dave gắn một prefab cầu riêng; hiệu ứng khi trúng (HitFx) nằm trong EnemyProjectile của cầu đó.
/// </summary>
[RequireComponent(typeof(Animator))]
public class DaveSpit : MonoBehaviour
{
    [Header("Cầu bắn ra")]
    [Tooltip("Prefab cầu của con quái này: Fireball / LightningBall / WaterBall / WindBall.")]
    public EnemyProjectile projectilePrefab;
    [Tooltip("Vị trí cầu bay ra (miệng Dave).")]
    public Transform spitPoint;
    [Tooltip("Tốc độ bay của cầu (m/s).")]
    public float projectileSpeed = 20f;

    [Header("Tấn công")]
    [Tooltip("Player ở trong khoảng cách này (m) thì Dave khạc cầu.")]
    public float attackRange = 25f;
    [Tooltip("Thời gian giữa 2 lần khạc (giây).")]
    public float attackCooldown = 3f;
    [Tooltip("Tốc độ quay mặt về phía Player (độ/giây).")]
    public float turnSpeed = 240f;
    public string playerTag = "Player";
    [Tooltip("Tên state khạc trong Animator. Dave = AttackRange, Wyvern = AttackRanged.")]
    public string attackStateName = "AttackRange";

    private const float FacingAngle = 15f; // lệch ít hơn góc này mới khạc

    private Animator animator;
    private NavMeshEnemyAI ai;   // có thể không có
    private EnemyStats stats;    // có thể không có
    private NavMeshAgent agent;  // dùng để cho Dave đứng lại khi khạc
    private Transform player;
    private Collider playerBody;
    private int attackState;
    private int attackLayer = -1; // layer chứa state khạc
    private float nextAttackTime;
    private float lastSpitTime = -10f;
    private float spitEndTime;    // lúc animation khạc kết thúc
    private bool holdStill;       // đang ngắm hoặc đang khạc -> đứng yên
    private const float SpitDuration = 0.9f; // AttackRange chạy khoảng 0.9 giây rồi về Idle

    private bool IsDead => (stats != null && stats.IsDead) || (ai != null && ai.IsDead);

    private void Awake()
    {
        animator = GetComponent<Animator>();
        ai = GetComponent<NavMeshEnemyAI>();
        stats = GetComponent<EnemyStats>();
        agent = GetComponent<NavMeshAgent>();

        // Tìm layer có state khạc
        attackState = Animator.StringToHash(attackStateName);
        for (int i = 0; i < animator.layerCount; i++)
        {
            if (animator.HasState(i, attackState)) { attackLayer = i; break; }
        }
        if (attackLayer < 0) Debug.LogWarning("[DaveSpit] " + name + ": Animator không có state " + attackStateName + ".", this);
    }

    private void Update()
    {
        holdStill = false;
        if (attackLayer < 0 || IsDead) return;
        if (player == null && !FindPlayer()) return;

        // Đang cắn cận chiến thì không khạc
        if (ai != null && ai.currentState == NavMeshEnemyAI.AIState.Attack) return;

        Vector3 toPlayer = player.position - transform.position;
        if (toPlayer.magnitude > attackRange) return;

        // Chưa tới lượt khạc thì để AI tự di chuyển
        bool ready = Time.time >= nextAttackTime;
        if (!ready && Time.time >= spitEndTime) return;
        holdStill = true;

        // Quay mặt về Player (chỉ quay ngang)
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < 0.001f) return;
        Quaternion look = Quaternion.LookRotation(toPlayer);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);

        if (!ready || Quaternion.Angle(transform.rotation, look) > FacingAngle) return;

        // Chạy animation khạc; cầu được tạo trong SpawnProjectile()
        nextAttackTime = Time.time + attackCooldown;
        spitEndTime = Time.time + SpitDuration;
        if (attackLayer > 0) animator.SetLayerWeight(attackLayer, 1f);
        animator.CrossFadeInFixedTime(attackState, 0.1f, attackLayer);
    }

    private void LateUpdate()
    {
        // Chạy sau NavMeshEnemyAI để lệnh đứng lại không bị ghi đè
        if (!holdStill || IsDead || agent == null || !agent.enabled || !agent.isOnNavMesh) return;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
    }

    /// <summary>Animation Event trong clip tấn công gọi hàm này. Không đổi tên hàm.</summary>
    public void SpawnProjectile()
    {
        if (IsDead || projectilePrefab == null) return;

        // Wyvern tự chạy clip khạc lúc mới xuất hiện: chưa ra lệnh khạc thì không bắn
        if (nextAttackTime <= 0f) return;

        // Chống bắn trùng nếu event bị gọi 2 lần trong một lần khạc
        if (Time.time - lastSpitTime < 0.3f) return;
        lastSpitTime = Time.time;

        Vector3 from = spitPoint != null ? spitPoint.position : transform.position + transform.forward + Vector3.up * 1.5f;

        // Nhắm vào giữa người Player; không có Player thì bắn thẳng về trước
        Vector3 direction = transform.forward;
        if (player != null || FindPlayer())
        {
            Vector3 target = playerBody != null ? playerBody.bounds.center : player.position + Vector3.up;
            direction = (target - from).normalized;
        }

        EnemyProjectile ball = Instantiate(projectilePrefab, from, Quaternion.LookRotation(direction));
        ball.owner = transform;                              // không tự nổ trên người Dave
        if (stats != null) ball.damage = stats.CurrentDamage; // có EnemyStats thì lấy sát thương theo ngày

        Rigidbody body = ball.GetComponent<Rigidbody>();
        if (body != null) body.linearVelocity = direction * projectileSpeed;
    }

    private bool FindPlayer()
    {
        GameObject obj = GameObject.FindGameObjectWithTag(playerTag);
        if (obj == null) return false;
        player = obj.transform;
        playerBody = obj.GetComponent<Collider>();
        return true;
    }
}
