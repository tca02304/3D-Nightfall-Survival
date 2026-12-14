using DucThanh;
using UnityEngine;

/// <summary>
/// Gây sát thương cận chiến của quái lên Player.
/// Không tự đánh theo thời gian và không gây sát thương khi va chạm:
/// chỉ trừ máu khi NavMeshEnemyAI gọi TryHitAt() đúng khung ra đòn của animation tấn công.
/// Sát thương lấy từ EnemyStats.CurrentDamage (nếu có), không thì dùng fallbackDamage.
/// </summary>
[DisallowMultipleComponent]
public class EnemyMeleeHit : MonoBehaviour
{
    [Tooltip("Sát thương dùng khi quái không có EnemyStats.")]
    public float fallbackDamage = 15f;

    [Tooltip("Tag của Player.")]
    public string playerTag = "Player";

    [Tooltip("Ghi log mỗi lần đánh trúng (để kiểm tra).")]
    public bool logHits = false;

    private static readonly Collider[] overlapBuffer = new Collider[32];

    private EnemyStats enemyStats;
    private Transform playerTransform;
    private PlayerStats playerStats;
    private Collider playerBody;

    public float CurrentDamage => enemyStats != null ? enemyStats.CurrentDamage : fallbackDamage;

    private void Awake()
    {
        enemyStats = GetComponent<EnemyStats>();
    }

    /// <summary>
    /// Kiểm tra Player có nằm trong hình cầu (origin, radius) quanh điểm tấn công (mõm / tay) không.
    /// Nếu có thì trừ máu Player đúng một lần và trả về true.
    /// </summary>
    public bool TryHitAt(Vector3 origin, float radius)
    {
        if (!isActiveAndEnabled || radius <= 0f) return false;
        if (enemyStats != null && enemyStats.IsDead) return false;

        if (playerTransform == null || playerStats == null || !playerTransform.gameObject.activeInHierarchy)
            FindPlayer();
        if (playerTransform == null || playerStats == null) return false;
        if (playerStats.IsDead || playerStats.CurrentHealth <= 0f) return false;

        // Primary check: exact distance from attack origin to Player body capsule/collider surface
        // (avoids OverlapSphereNonAlloc buffer saturation from terrain/triggers/enemy colliders while strictly enforcing range).
        if (IsPlayerBodyWithinRadius(origin, radius))
        {
            ApplyHitDamage();
            return true;
        }

        // Fallback physics check when body collider is not directly on player root.
        int count = Physics.OverlapSphereNonAlloc(origin, radius, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider col = overlapBuffer[i];
            if (col == null) continue;
            if (col.transform == playerTransform || col.transform.IsChildOf(playerTransform) || col.CompareTag(playerTag))
            {
                ApplyHitDamage();
                return true;
            }
        }
        return false;
    }

    private void ApplyHitDamage()
    {
        float damage = Mathf.Max(1f, CurrentDamage);
        playerStats.TakeDamage(damage);
        if (logHits) Debug.Log($"[EnemyMeleeHit] {name} đánh trúng Player: -{damage:F1} HP", this);
    }

    private bool IsPlayerBodyWithinRadius(Vector3 origin, float radius)
    {
        if (playerBody == null || !playerBody.transform.IsChildOf(playerTransform))
            playerBody = playerTransform.GetComponent<Collider>();
        if (playerBody == null || !playerBody.enabled)
            return false;

        CharacterController cc = playerBody as CharacterController;
        if (cc != null)
        {
            Vector3 sc = cc.transform.lossyScale;
            float ccRadius = cc.radius * Mathf.Max(Mathf.Abs(sc.x), Mathf.Abs(sc.z));
            float ccHeight = Mathf.Max(cc.height * Mathf.Abs(sc.y), ccRadius * 2f);
            Vector3 center = cc.transform.TransformPoint(cc.center);
            float half = ccHeight * 0.5f - ccRadius;
            Vector3 a = center + Vector3.up * half;
            Vector3 b = center - Vector3.up * half;
            Vector3 ab = a - b;
            float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(origin - b, ab) / ab.sqrMagnitude) : 0f;
            Vector3 closest = b + ab * t;
            return Vector3.Distance(origin, closest) - ccRadius <= radius;
        }

        return Vector3.Distance(origin, playerBody.ClosestPoint(origin)) <= radius;
    }

    private void FindPlayer()
    {
        GameObject pObj = GameObject.FindGameObjectWithTag(playerTag);
        if (pObj == null)
        {
            playerTransform = null;
            playerStats = null;
            playerBody = null;
            return;
        }

        playerTransform = pObj.transform;
        playerStats = pObj.GetComponentInParent<PlayerStats>();
        if (playerStats == null) playerStats = pObj.GetComponentInChildren<PlayerStats>();
        playerBody = pObj.GetComponent<Collider>();
    }
}
