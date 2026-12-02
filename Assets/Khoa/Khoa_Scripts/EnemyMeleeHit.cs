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

    private static readonly Collider[] overlapBuffer = new Collider[32];

    private EnemyStats enemyStats;
    private Transform playerTransform;
    private PlayerStats playerStats;

    [Tooltip("Sát thương mỗi đòn ở NGÀY 1 (> 0 thì dùng giá trị này, bỏ qua EnemyStats). NavMeshEnemyAI.meleeDamage gán vào đây.")]
    public float damageOverride = 0f;

    [Tooltip("Tăng sát thương mỗi ngày, tính từ ngày 2 (0.1 = +10% sát thương ngày 1 cho mỗi ngày). NavMeshEnemyAI.meleeDamageGrowthPerDay gán vào đây.")]
    public float damageGrowthPerDay = 0.1f;

    /// <summary>Ngày hiện tại theo DayNightController (không có thì coi là ngày 1).</summary>
    private static int CurrentDay => DayNightController.Instance != null ? Mathf.Max(1, DayNightController.Instance.CurrentDay) : 1;

    /// <summary>Ngày 1 = damageOverride; từ ngày 2 mỗi ngày cộng thêm damageGrowthPerDay * damageOverride (tuyến tính).</summary>
    private float DayScaledDamage => Mathf.Round(damageOverride * (1f + (CurrentDay - 1) * damageGrowthPerDay) * 10f) / 10f;

    public float CurrentDamage => damageOverride > 0f ? DayScaledDamage
        : enemyStats != null ? enemyStats.CurrentDamage : fallbackDamage;

    private string DamageSource => damageOverride > 0f
        ? $"NavMeshEnemyAI.meleeDamage = {damageOverride} (ngày 1), ngày {CurrentDay} x{1f + (CurrentDay - 1) * damageGrowthPerDay:F2} (meleeDamageGrowthPerDay)"
        : enemyStats != null
            ? "EnemyStats.CurrentDamage (DucThanh/EnemyStats trên prefab quái)"
            : "EnemyMeleeHit.fallbackDamage (Inspector của EnemyMeleeHit)";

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
        if (enemyStats != null && enemyStats.IsDead) return Miss("quái đã chết (EnemyStats.IsDead)");

        if (playerTransform == null || playerStats == null) FindPlayer();
        if (playerTransform == null) return Miss($"không tìm thấy object tag '{playerTag}'");
        if (playerStats == null) return Miss($"'{playerTransform.name}' (tag {playerTag}) không có DucThanh.PlayerStats ở cha/con");
        if (playerStats.IsDead || playerStats.CurrentHealth <= 0f) return Miss("Player đã chết / hết máu");

        int count = Physics.OverlapSphereNonAlloc(origin, radius, overlapBuffer, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            Collider col = overlapBuffer[i];
            if (col == null) continue;
            if (col.transform == playerTransform || col.transform.IsChildOf(playerTransform) || col.CompareTag(playerTag))
            {
                float damage = Mathf.Max(1f, CurrentDamage);
                playerStats.ModifyHealth(-damage);
                Debug.Log($"[ENEMY DMG] {name} đánh cận chiến Player: -{damage:F1} HP | chỉnh tại: {DamageSource} | code: EnemyMeleeHit.TryHitAt", this);
                return true;
            }
        }

        var names = new System.Text.StringBuilder();
        for (int i = 0; i < count; i++) if (overlapBuffer[i]) names.Append(overlapBuffer[i].name).Append(", ");
        return Miss($"vùng đánh (tâm {origin}, bán kính {radius:F2}) không chạm collider nào của '{playerTransform.name}'. " +
                    $"Chạm {count} collider: [{names}] -> tăng attackHitRadius / chỉnh AttackPos trên NavMeshEnemyAI");
    }

    /// <summary>
    /// Trừ máu Player khi bên gọi đã tự xác định là trúng (VD NavMeshEnemyAI đo khoảng cách AttackPos -> bề mặt collider Player,
    /// cùng phép đo dùng để quyết định ra đòn). Trả về true nếu đã trừ máu.
    /// </summary>
    public bool HitPlayer(string context)
    {
        if (enemyStats != null && enemyStats.IsDead) return Miss("quái đã chết (EnemyStats.IsDead)");

        if (playerTransform == null || playerStats == null) FindPlayer();
        if (playerTransform == null) return Miss($"không tìm thấy object tag '{playerTag}'");
        if (playerStats == null) return Miss($"'{playerTransform.name}' (tag {playerTag}) không có DucThanh.PlayerStats ở cha/con");
        if (playerStats.IsDead || playerStats.CurrentHealth <= 0f) return Miss("Player đã chết / hết máu");

        float damage = Mathf.Max(1f, CurrentDamage);
        playerStats.ModifyHealth(-damage);
        Debug.Log($"[ENEMY DMG] {name} đánh cận chiến Player: -{damage:F1} HP | {context} | chỉnh sát thương tại: {DamageSource}", this);
        return true;
    }

    public void LogMiss(string reason) => Miss(reason);

    private bool Miss(string reason)
    {
        Debug.LogWarning($"[ENEMY DMG] {name} ra đòn nhưng KHÔNG gây sát thương: {reason}", this);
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
