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
        if (enemyStats != null && enemyStats.IsDead) return false;

        if (playerTransform == null || playerStats == null) FindPlayer();
        if (playerTransform == null || playerStats == null) return false;
        if (playerStats.IsDead || playerStats.CurrentHealth <= 0f) return false;

        int count = Physics.OverlapSphereNonAlloc(origin, radius, overlapBuffer, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            Collider col = overlapBuffer[i];
            if (col == null) continue;
            if (col.transform == playerTransform || col.transform.IsChildOf(playerTransform) || col.CompareTag(playerTag))
            {
                float damage = Mathf.Max(1f, CurrentDamage);
                playerStats.ModifyHealth(-damage);
                if (logHits) Debug.Log($"[EnemyMeleeHit] {name} đánh trúng Player: -{damage:F1} HP", this);
                return true;
            }
        }
        return false;
    }

    private void FindPlayer()
    {
        GameObject pObj = GameObject.FindGameObjectWithTag(playerTag);
        if (pObj == null) return;

        playerTransform = pObj.transform;
        playerStats = pObj.GetComponentInParent<PlayerStats>();
        if (playerStats == null) playerStats = pObj.GetComponentInChildren<PlayerStats>();
    }
}
