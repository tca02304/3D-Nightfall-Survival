using System.IO;
using System.Runtime.CompilerServices;
using UnityEngine;

/// <summary>
/// Gây sát thương dùng chung cho các đòn của boss (Gronk: kiếm ném, chém bổ đất; Golem: tay, đá, đập đất).
/// Ưu tiên DucThanh.PlayerStats; nếu không có thì gửi message "TakeDamage" (MobHealthBar, EnemyTest...).
/// Lượng sát thương do script gọi truyền vào: xem log [ENEMY DMG] để biết file + dòng cần chỉnh.
/// </summary>
public static class GronkDamage
{
    public static void Apply(GameObject target, float amount,
        [CallerFilePath] string callerFile = "",
        [CallerMemberName] string callerMember = "",
        [CallerLineNumber] int callerLine = 0)
    {
        if (!target || amount <= 0f) return;

        var stats = target.GetComponentInParent<DucThanh.PlayerStats>();
        if (stats)
        {
            if (!stats.IsDead)
            {
                stats.ModifyHealth(-amount);
                Debug.Log($"[ENEMY DMG] Boss đánh Player: -{amount:F1} HP | chỉnh tại: {Path.GetFileName(callerFile)}:{callerLine} ({callerMember}) - field damage trên Inspector của script này");
            }
            return;
        }
        target.SendMessageUpwards("TakeDamage", amount, SendMessageOptions.DontRequireReceiver);
    }
}
