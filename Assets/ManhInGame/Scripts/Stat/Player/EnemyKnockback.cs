using DucThanh;
using UnityEngine;
using UnityEngine.AI;
namespace Nightfall.Stats
{
    public static class EnemyKnockback
    {
        public static void Apply(EnemyStats enemy, Vector3 attacker)
        {
            if (enemy == null || enemy.IsDead) return;
            Vector3 dir = enemy.transform.position - attacker; dir.y = 0;
            if (dir.sqrMagnitude < .001f) return;
            dir.Normalize();
            var agent = enemy.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                Vector3 target = enemy.transform.position + dir * 1.5f;
                if (agent.Raycast(target, out NavMeshHit hit)) target = hit.position;
                agent.Move(target - enemy.transform.position);
                return;
            }
            var body = enemy.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic) { body.AddForce(dir * 4f, ForceMode.VelocityChange); return; }
            var cc = enemy.GetComponent<CharacterController>();
            if (cc != null && cc.enabled) { cc.Move(dir * 1.5f); return; }
            // Do not teleport unknown AI/boss controllers through obstacles.
            Debug.LogWarning("[Bulldozer] Unsupported enemy motor: " + enemy.name, enemy);
        }
    }
}
