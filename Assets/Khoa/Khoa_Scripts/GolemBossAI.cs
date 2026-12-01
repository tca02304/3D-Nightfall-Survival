using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Boss StoneGolem:
///  Spawn  : khi xuất hiện chạy anim Spawn (trồi lên từ đất), đứng yên tới khi xong.
///  Chase  : đuổi theo Player gần nhất (Blend Tree Idle/Walk theo tham số Speed).
///  Melee  : Player trong meleeRange (tầm tay đập tới) -> anim Attack. Animation Event SpawnFx (t=0.75s):
///           bật hitbox ở tay + spawn sóng chấn động TitanGroundAttack ở mặt đất dưới tay (gây sát thương vùng).
///  Ranged : Player ngoài meleeRange (trong rangedMaxDistance) -> anim GoelmRangedAttack. Tảng đá xuất hiện giữa 2 tay,
///           Animation Event SpawnProjectilePredictionTrajectory (t=1.03s) ném theo quỹ đạo cong tới vị trí dự đoán của Player.
/// Mọi đòn: chạy hết animation, sau đó chờ attackCooldown (3s) mới được ra đòn tiếp.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class GolemBossAI : MonoBehaviour
{
    public enum State { Spawn, Chase, Melee, Ranged }

    [Header("Target")]
    [Tooltip("Để trống: tự tìm GameObject có tag Player")]
    public Transform player;
    public string playerTag = "Player";
    public float retargetInterval = 1f;

    [Header("Tầm đánh")]
    [Tooltip("Tầm đánh gần (m, tính phẳng từ tâm golem). 0 = tự tính = khoảng cách tới AttackSpawnPos + bán kính hitbox tay")]
    public float meleeRange = 0f;
    [Tooltip("Ngoài tầm đánh gần nhưng trong khoảng này thì ném đá")]
    public float rangedMaxDistance = 35f;

    [Header("Hồi chiêu & di chuyển")]
    [Tooltip("Giây chờ sau khi animation đòn trước KẾT THÚC")]
    public float attackCooldown = 3f;
    public float moveSpeed = 3.5f;
    public float turnSpeed = 180f;

    [Header("Animator")]
    public string spawnState = "Spawn";
    public string locomotionState = "Blend Tree";
    public string speedParameter = "Speed";
    public float blendDamp = 0.1f;
    public string meleeState = "Attack";
    public string rangedState = "GoelmRangedAttack";
    public float crossFade = 0.15f;

    [Header("Tham chiếu (để trống sẽ tự tìm theo tên)")]
    public GolemHandHitbox handHitbox;      // Arm.R_end
    public Transform attackSpawnPos;        // "AttackSpawnPos"
    public Transform leftHand;              // "Arm.L_end"
    public Transform rightHand;             // "Arm.R_end"
    public ParticleSystem attackFx;         // "GolemAttack (1)"
    public ParticleSystem holdRockFx;       // "SpawnRock"

    [Header("Đánh gần: hitbox tay + sóng chấn động mặt đất")]
    public float meleeHitWindow = 0.25f;
    [Tooltip("FX đập đất (TitanGroundAttack). Spawn ở mặt đất ngay dưới tay lúc tay đập xuống")]
    public GameObject groundAttackPrefab;
    [Tooltip("Sát thương vùng của sóng chấn động, dùng SphereCollider 'Hitbox' trong prefab FX làm vùng trúng")]
    public float groundAttackDamage = 20f;
    [Tooltip("Bán kính dự phòng (m) nếu prefab FX không có SphereCollider")]
    public float groundAttackRadius = 20f;
    public float groundAttackLifetime = 6f;

    [Header("Đánh xa: tảng đá khổng lồ")]
    public float boulderSize = 2.5f;
    public float boulderDamage = 40f;
    public float boulderSpeed = 22f;
    public float boulderGravity = 25f;
    [Tooltip("Thời gian bay tối đa của tảng đá (giây) - ném xa thì bay lâu hơn, tới giới hạn này")]
    public float maxFlightTime = 2f;
    [Tooltip("Ném về vị trí Player dự đoán theo vận tốc hiện tại")]
    public bool leadTarget = true;
    [Tooltip("Ném vào độ cao này so với chân Player (ngang ngực)")]
    public float aimHeight = 1f;
    [Tooltip("Chạm đất thì lăn tiếp (TitanRockRoll) thay vì vỡ ngay")]
    public bool boulderRollOnLand = true;
    public float boulderRollSpeed = 25f;
    public float boulderRollDistance = 60f;

    [Header("Tảng đá (để trống = dùng khối Cube)")]
    public GameObject boulderPrefab;
    public Material stoneMaterial;
    public GameObject breakFx;

    [Header("Debug (chỉ đọc)")]
    [SerializeField] State state = State.Spawn;
    [SerializeField] float cooldownLeft;
    [SerializeField] float playerDistance;
    [SerializeField] string status;

    public State CurrentState => state;

    NavMeshAgent agent;
    Animator animator;
    bool hasSpeedParam, started;
    float nextAttackTime, nextRetargetTime;
    Coroutine routine;
    GolemStone heldBoulder;
    Vector3 lastPlayerPos, playerVelocity;
    readonly HashSet<string> warned = new HashSet<string>();

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();

        if (!handHitbox) handHitbox = GetComponentInChildren<GolemHandHitbox>(true);
        if (!attackSpawnPos) attackSpawnPos = FindDeep(transform, "AttackSpawnPos");
        if (!leftHand) leftHand = FindDeep(transform, "Arm.L_end");
        if (!rightHand) rightHand = FindDeep(transform, "Arm.R_end");
        if (!attackFx) attackFx = FindDeep(transform, "GolemAttack (1)")?.GetComponent<ParticleSystem>();
        if (!holdRockFx) holdRockFx = FindDeep(transform, "SpawnRock")?.GetComponent<ParticleSystem>();

        // FX đánh / đá trên tay không được tự chạy lúc spawn
        if (attackFx) attackFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (holdRockFx) holdRockFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    void Start()
    {
        agent.speed = moveSpeed;
        agent.angularSpeed = turnSpeed;
        if (meleeRange <= 0f) meleeRange = AutoMeleeRange();
        agent.stoppingDistance = Mathf.Max(0.5f, meleeRange * 0.7f);

        if (animator)
            foreach (var p in animator.parameters)
                if (p.name == speedParameter && p.type == AnimatorControllerParameterType.Float) hasSpeedParam = true;

        FindPlayer();
        started = true;
        routine = StartCoroutine(SpawnRoutine());
    }

    float AutoMeleeRange()
    {
        float reach = attackSpawnPos ? FlatDistance(attackSpawnPos.position) : 3.5f;
        float radius = handHitbox ? handHitbox.WorldRadius : 1f;
        return reach + radius;
    }

    // ================= Spawn =================
    IEnumerator SpawnRoutine()
    {
        state = State.Spawn;
        status = "Đang trồi lên";
        StopAgent();
        SetSpeed(0f, true);

        int layer = 0;
        int hash = Animator.StringToHash(spawnState);
        if (animator && animator.HasState(layer, hash))
        {
            animator.Play(hash, layer, 0f);
            yield return null;
            for (float t = 1f; t > 0f && !IsIn(hash, layer); t -= Time.deltaTime) yield return null;
            while (IsIn(hash, layer) && StateInfo(layer).normalizedTime < 1f) yield return null;
        }
        else WarnOnce("nospawn", $"Không có state '{spawnState}' trong Animator.");

        state = State.Chase;
        routine = null;
    }

    // ================= Main loop =================
    void Update()
    {
        cooldownLeft = Mathf.Max(0f, nextAttackTime - Time.time);
        TrackPlayerVelocity();
        if (state != State.Chase) return;

        if (!player || Time.time >= nextRetargetTime) FindPlayer();
        if (!player) { status = $"Không tìm thấy '{playerTag}'"; StopAgent(); SetSpeed(0f); return; }

        float dist = playerDistance = FlatDistance(player.position);
        if (Time.time >= nextAttackTime)
        {
            if (dist <= meleeRange) { routine = StartCoroutine(Attack(State.Melee, meleeState)); return; }
            if (dist <= rangedMaxDistance) { routine = StartCoroutine(Attack(State.Ranged, rangedState)); return; }
        }
        Chase(dist);
    }

    // Sau khi Animator cập nhật xương tay: tảng đá đang cầm bám theo giữa 2 tay
    void LateUpdate()
    {
        if (heldBoulder && !heldBoulder.launched) heldBoulder.transform.position = HandsMidpoint();
    }

    void Chase(float dist)
    {
        if (!agent.enabled || !agent.isOnNavMesh)
        {
            if (agent.enabled && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 10f, NavMesh.AllAreas)) agent.Warp(hit.position);
            else WarnOnce("nonavmesh", "StoneGolem không đứng trên NavMesh (chưa Bake hoặc Agent Type không khớp).");
            FacePlayer();
            SetSpeed(0f);
            return;
        }

        if (dist <= meleeRange)
        {
            // trong tầm nhưng đang hồi chiêu: đứng yên, quay mặt về Player
            status = $"Hồi chiêu ({cooldownLeft:0.0}s)";
            StopAgent();
            FacePlayer();
            SetSpeed(0f);
            return;
        }

        agent.isStopped = false;
        agent.updateRotation = true;
        agent.SetDestination(player.position);
        status = cooldownLeft > 0f ? $"Đuổi theo, hồi chiêu {cooldownLeft:0.0}s" : "Đuổi theo";
        SetSpeed(agent.velocity.magnitude);
    }

    // ================= Attack =================
    IEnumerator Attack(State attackState, string animState)
    {
        state = attackState;
        status = attackState == State.Melee ? "Đánh gần" : "Ném đá";
        StopAgent();
        SetSpeed(0f, true);

        for (float t = 0f; t < 0.15f; t += Time.deltaTime) { FacePlayer(); yield return null; }

        int layer = 0;
        int hash = Animator.StringToHash(animState);
        if (!animator || !animator.HasState(layer, hash))
        {
            WarnOnce("no" + animState, $"Không có state '{animState}' trong Animator.");
        }
        else
        {
            if (attackState == State.Ranged) PickUpBoulder();

            animator.CrossFadeInFixedTime(hash, crossFade, layer);
            yield return null;
            for (float t = 1f; t > 0f && !IsIn(hash, layer); t -= Time.deltaTime) yield return null;

            // chạy HẾT animation (đợi đủ thời lượng clip)
            float length = IsIn(hash, layer) ? StateInfo(layer).length : 0f;
            for (float t = 0f; t < length; t += Time.deltaTime)
            {
                if (attackState == State.Melee || (heldBoulder && !heldBoulder.launched)) FacePlayer();
                yield return null;
            }
        }

        // event ném không chạy (anim bị cắt...) -> vẫn ném để không kẹt đá trên tay
        if (heldBoulder && !heldBoulder.launched) ThrowBoulder();
        if (holdRockFx) holdRockFx.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        // hồi chiêu tính từ lúc animation kết thúc
        nextAttackTime = Time.time + attackCooldown;
        state = State.Chase;
        routine = null;
    }

    // ---------- Animation Event: Attack.anim (t = 0.75s) ----------
    public void SpawnFx()
    {
        if (state != State.Melee) return;

        Vector3 hand = handHitbox ? handHitbox.Center : (rightHand ? rightHand.position : transform.position);
        if (handHitbox) handHitbox.Open(meleeHitWindow);
        if (attackFx)
        {
            attackFx.transform.position = hand;
            attackFx.Play(true);
        }
        SpawnGroundAttack(hand);
    }

    /// Sóng chấn động khi tay đập đất: spawn TitanGroundAttack tại mặt đất dưới tay và gây sát thương vùng 1 lần.
    void SpawnGroundAttack(Vector3 hand)
    {
        Vector3 at = GroundBelow(hand);
        Vector3 center = at; float radius = groundAttackRadius;

        if (groundAttackPrefab)
        {
            // giữ góc xoay gốc của prefab FX, chỉ xoay theo hướng mặt golem
            Quaternion rot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * groundAttackPrefab.transform.rotation;
            GameObject fx = Instantiate(groundAttackPrefab, at, rot);
            Destroy(fx, groundAttackLifetime);

            var zone = fx.GetComponentInChildren<SphereCollider>();
            if (zone)
            {
                Vector3 s = zone.transform.lossyScale;
                center = zone.transform.TransformPoint(zone.center);
                radius = zone.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                zone.enabled = false; // chỉ dùng làm vùng trúng, không để trigger va chạm vật khác
            }
        }
        else WarnOnce("nogroundfx", "Chưa gán Ground Attack Prefab (TitanGroundAttack).");

        var hit = new HashSet<GameObject>();
        foreach (var c in Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Collide))
        {
            if (c.transform.IsChildOf(transform)) continue;
            GameObject go = c.attachedRigidbody ? c.attachedRigidbody.gameObject : c.gameObject;
            if (!go.CompareTag(playerTag) && !c.CompareTag(playerTag)) continue;
            if (hit.Add(go)) GronkDamage.Apply(go, groundAttackDamage);
        }
    }

    /// Điểm mặt đất ngay dưới p (bỏ qua collider của golem, trigger và Player).
    Vector3 GroundBelow(Vector3 p)
    {
        float best = float.MaxValue; Vector3 result = new Vector3(p.x, transform.position.y, p.z);
        foreach (var h in Physics.RaycastAll(p + Vector3.up * 5f, Vector3.down, 100f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform) || h.collider.CompareTag(playerTag)) continue;
            if (h.distance < best) { best = h.distance; result = h.point; }
        }
        return result;
    }

    // ---------- Animation Event: GoelmRangedAttack.anim (t = 1.03s) ----------
    public void SpawnProjectilePredictionTrajectory()
    {
        if (state != State.Ranged) return;
        ThrowBoulder();
    }

    void PickUpBoulder()
    {
        if (heldBoulder) Destroy(heldBoulder.gameObject);
        heldBoulder = GolemStone.Spawn(boulderPrefab, HandsMidpoint(), boulderSize, transform, stoneMaterial);
        heldBoulder.launched = false;
        heldBoulder.damage = boulderDamage;
        heldBoulder.maxRange = 0f;
        heldBoulder.rollOnLand = boulderRollOnLand;
        heldBoulder.rollSpeed = boulderRollSpeed;
        heldBoulder.rollDistance = boulderRollDistance;
        heldBoulder.targetTag = playerTag;
        heldBoulder.breakFx = breakFx;
        if (holdRockFx) holdRockFx.Play(true);
    }

    void ThrowBoulder()
    {
        if (!heldBoulder || heldBoulder.launched) return;
        if (holdRockFx) holdRockFx.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        Vector3 start = heldBoulder.transform.position;
        Vector3 target = player ? player.position + Vector3.up * aimHeight : start + transform.forward * 15f;
        float flightTime = Mathf.Clamp(Vector3.Distance(start, target) / Mathf.Max(1f, boulderSpeed), 0.6f, Mathf.Max(0.6f, maxFlightTime));
        if (leadTarget && player) target += new Vector3(playerVelocity.x, 0f, playerVelocity.z) * flightTime;

        // vận tốc ballistic: start + v*t + 0.5*g*t^2 = target (g hướng xuống)
        Vector3 v = (target - start) / flightTime + Vector3.up * (0.5f * boulderGravity * flightTime);
        heldBoulder.maxLifetime = flightTime + 4f + (boulderRollOnLand ? boulderRollDistance / Mathf.Max(1f, boulderRollSpeed) : 0f);
        heldBoulder.Launch(v, boulderGravity);
        heldBoulder = null;
    }

    Vector3 HandsMidpoint()
    {
        if (leftHand && rightHand) return (leftHand.position + rightHand.position) * 0.5f;
        if (rightHand) return rightHand.position;
        return transform.position + Vector3.up * 4f + transform.forward * 2f;
    }

    // ================= Helpers =================
    void FindPlayer()
    {
        nextRetargetTime = Time.time + retargetInterval;
        GameObject[] all;
        try { all = GameObject.FindGameObjectsWithTag(playerTag); }
        catch (UnityException) { WarnOnce("tag", $"Tag '{playerTag}' chưa được khai báo."); return; }

        Transform best = null; float bestD = float.MaxValue;
        foreach (var go in all)
        {
            if (!go.activeInHierarchy || go.transform.IsChildOf(transform)) continue;
            float d = FlatDistance(go.transform.position);
            if (d < bestD) { bestD = d; best = go.transform; }
        }
        if (best && best != player) { player = best; lastPlayerPos = best.position; playerVelocity = Vector3.zero; }
    }

    void TrackPlayerVelocity()
    {
        if (!player || Time.deltaTime <= 0f) return;
        Vector3 v = (player.position - lastPlayerPos) / Time.deltaTime;
        playerVelocity = Vector3.Lerp(playerVelocity, v, 0.2f);
        lastPlayerPos = player.position;
    }

    void StopAgent()
    {
        if (agent.enabled && agent.isOnNavMesh) { agent.isStopped = true; agent.ResetPath(); }
        agent.updateRotation = false;
    }

    void SetSpeed(float value, bool instant = false)
    {
        if (!hasSpeedParam) return;
        if (instant) animator.SetFloat(speedParameter, value);
        else animator.SetFloat(speedParameter, value, blendDamp, Time.deltaTime);
    }

    void FacePlayer()
    {
        if (!player) return;
        Vector3 dir = player.position - transform.position; dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - transform.position; d.y = 0f;
        return d.magnitude;
    }

    AnimatorStateInfo StateInfo(int layer) =>
        animator.IsInTransition(layer) ? animator.GetNextAnimatorStateInfo(layer) : animator.GetCurrentAnimatorStateInfo(layer);

    bool IsIn(int hash, int layer) => animator && StateInfo(layer).shortNameHash == hash;

    void WarnOnce(string key, string msg)
    {
        status = msg;
        if (warned.Add(key)) Debug.LogWarning("[GolemBossAI] " + msg, this);
    }

    static Transform FindDeep(Transform p, string name)
    {
        if (p.name == name) return p;
        foreach (Transform c in p) { var r = FindDeep(c, name); if (r) return r; }
        return null;
    }

    void OnDisable()
    {
        if (routine != null) StopCoroutine(routine);
        routine = null;
        if (heldBoulder) Destroy(heldBoulder.gameObject);
        heldBoulder = null;
        if (handHitbox) handHitbox.Close();
        if (holdRockFx) holdRockFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        state = State.Spawn;
    }

    void OnEnable()
    {
        // bật lại sau khi bị tắt (pooling): chạy lại anim trồi lên. Lần đầu do Start() xử lý.
        if (started && routine == null) routine = StartCoroutine(SpawnRoutine());
    }

    void OnDrawGizmosSelected()
    {
        float r = meleeRange > 0f ? meleeRange : (attackSpawnPos ? FlatDistance(attackSpawnPos.position) + 1f : 4.5f);
        Gizmos.color = Color.red; Gizmos.DrawWireSphere(transform.position, r);
        Gizmos.color = Color.cyan; Gizmos.DrawWireSphere(transform.position, rangedMaxDistance);
    }
}
