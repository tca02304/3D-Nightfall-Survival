using DucThanh;
using UnityEngine;

/// <summary>
/// Di chuyển cho quái bay (Wyvern). Không dùng NavMesh.
/// - Player ở xa: bay vòng tròn quanh chỗ xuất hiện.
/// - Player trong tầm đuổi: bay theo và luôn giữ cao hơn Player heightAbovePlayer mét.
/// - Hết máu (EnemyStats): rơi xuống đất.
/// Không có đòn cận chiến; việc khạc WindBall do DaveSpit đảm nhận.
/// </summary>
public class WyvernAI : MonoBehaviour
{
    [Header("Đuổi theo Player")]
    [Tooltip("Player trong khoảng cách ngang này (m) thì Wyvern đuổi theo.")]
    public float chaseDistance = 49f;
    [Tooltip("Luôn bay cao hơn Player bấy nhiêu mét.")]
    public float heightAbovePlayer = 10f;
    [Tooltip("Tới gần Player cỡ này (m, tính theo phương ngang) thì dừng lại lơ lửng để khạc.")]
    public float keepDistance = 10f;
    public float chaseSpeed = 7f;
    public string playerTag = "Player";

    [Header("Tuần tra")]
    public float patrolRadius = 8f;
    public float patrolSpeed = 4f;
    [Tooltip("Độ cao so với mặt đất khi tuần tra (m).")]
    public float patrolHeight = 10f;

    [Header("Bay")]
    [Tooltip("Độ mượt khi tăng / giảm tốc.")]
    public float acceleration = 12f;
    [Tooltip("Tốc độ lên / xuống (m/s). Phải nhanh hơn Player rơi hoặc leo để luôn giữ đúng độ cao.")]
    public float climbSpeed = 10f;
    [Tooltip("Tốc độ quay (độ/giây).")]
    public float turnSpeed = 180f;
    [Tooltip("Khoảng cách tối thiểu tới mặt đất, để không bay xuyên qua đồi núi.")]
    public float minGroundClearance = 3f;
    [Tooltip("Khi chết, xác nằm cao hơn mặt đất bấy nhiêu mét để không bị lún.")]
    public float corpseHeight = 0.6f;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");

    private Animator animator;
    private EnemyStats stats;
    private Transform player;
    private Vector3 spawnPosition;
    private Vector3 velocity;       // vận tốc ngang
    private float fallSpeed;
    private float patrolAngle;
    private bool landed;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        stats = GetComponent<EnemyStats>();

        // Quái tự di chuyển bằng script nên cần Rigidbody kinematic để va chạm ổn định
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
    }

    private void Start()
    {
        spawnPosition = transform.position;
    }

    private void Update()
    {
        if (stats != null && stats.IsDead)
        {
            Fall();
            return;
        }

        if (player == null)
        {
            GameObject obj = GameObject.FindGameObjectWithTag(playerTag);
            if (obj != null) player = obj.transform;
        }

        Vector3 toPlayer = player != null ? player.position - transform.position : Vector3.zero;
        toPlayer.y = 0f;

        if (player != null && toPlayer.magnitude <= chaseDistance) Chase(toPlayer);
        else Patrol();

        if (animator != null) animator.SetFloat(SpeedHash, velocity.magnitude / chaseSpeed, 0.1f, Time.deltaTime);
    }

    /// <summary>Bay theo Player, tới đủ gần thì lơ lửng tại chỗ.</summary>
    private void Chase(Vector3 toPlayer)
    {
        Vector3 wanted = toPlayer.magnitude > keepDistance ? toPlayer.normalized * chaseSpeed : Vector3.zero;
        Fly(wanted, player.position.y + heightAbovePlayer, toPlayer);
    }

    /// <summary>Bay vòng tròn quanh chỗ xuất hiện.</summary>
    private void Patrol()
    {
        patrolAngle += patrolSpeed / Mathf.Max(0.1f, patrolRadius) * Time.deltaTime;
        Vector3 target = spawnPosition + new Vector3(Mathf.Cos(patrolAngle), 0f, Mathf.Sin(patrolAngle)) * patrolRadius;

        Vector3 toTarget = target - transform.position;
        toTarget.y = 0f;
        Vector3 wanted = Vector3.ClampMagnitude(toTarget, 1f) * patrolSpeed;
        Fly(wanted, GroundHeight(transform.position, spawnPosition.y) + patrolHeight, wanted);
    }

    /// <summary>Di chuyển theo vận tốc ngang, giữ độ cao height và quay mặt về hướng look.</summary>
    private void Fly(Vector3 wantedVelocity, float height, Vector3 look)
    {
        velocity = Vector3.MoveTowards(velocity, wantedVelocity, acceleration * Time.deltaTime);
        Vector3 next = transform.position + velocity * Time.deltaTime;

        // Gặp đồi cao thì bay vượt lên trên
        height = Mathf.Max(height, GroundHeight(next, height - minGroundClearance) + minGroundClearance);
        next.y = Mathf.MoveTowards(transform.position.y, height, climbSpeed * Time.deltaTime);
        transform.position = next;

        if (look.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), turnSpeed * Time.deltaTime);
        }
    }

    /// <summary>Chết: ngừng vỗ cánh, chúi người rơi xuống đất rồi nằm im.</summary>
    private void Fall()
    {
        if (landed) return;
        if (animator != null) animator.speed = 0f;

        fallSpeed -= Physics.gravity.y * Time.deltaTime;
        float ground = GroundHeight(transform.position, float.NegativeInfinity) + corpseHeight;
        Vector3 next = transform.position + (velocity + Vector3.down * fallSpeed) * Time.deltaTime;
        if (next.y <= ground)
        {
            next.y = ground;
            landed = true;
        }
        transform.position = next;

        // Thân Wyvern dựng đứng khi bay, chúi 80 độ thì nằm sấp
        Quaternion prone = Quaternion.Euler(80f, transform.eulerAngles.y, 0f);
        transform.rotation = landed ? prone : Quaternion.RotateTowards(transform.rotation, prone, 90f * Time.deltaTime);
    }

    /// <summary>Độ cao mặt đất dưới điểm p. Không tìm thấy thì trả về fallback.</summary>
    private static float GroundHeight(Vector3 p, float fallback)
    {
        foreach (Terrain t in Terrain.activeTerrains)
        {
            if (t.terrainData == null) continue;
            Vector3 local = p - t.transform.position;
            Vector3 size = t.terrainData.size;
            if (local.x >= 0f && local.z >= 0f && local.x <= size.x && local.z <= size.z)
                return t.SampleHeight(p) + t.transform.position.y;
        }

        // Map không dùng Terrain: dò thẳng xuống dưới
        return Physics.Raycast(p, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : fallback;
    }
}
