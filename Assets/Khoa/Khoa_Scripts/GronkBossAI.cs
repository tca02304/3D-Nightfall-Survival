using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Hành vi boss Gronk:
///  Chase       : đuổi theo Player gần nhất (Blend Tree -> Run_Hogoblin).
///  MeleeAttack : Player trong meleeRange (5)                          -> Attack1_hogblin.
///  GroundSlash : Player trong khoảng (meleeRange, groundSlashMaxDistance] -> Ranged_Hogoblin1
///                (tụ lực + chém bổ rẽ đất, FX/sát thương do GronkGroundSlash xử lý qua Animation Event).
///  RangedAttack: Player xa hơn rangedMinDistance (20) VÀ đã đánh gần >= meleeCountToUnlockRanged lần
///                -> Ranged_Hogoblin (ném 2 kiếm, do GronkSwordThrower xử lý).
/// Thứ tự ưu tiên: Melee > Ranged > GroundSlash > Chase.
/// Mỗi đòn chạy hết animation rồi mới quay lại Chase; hồi chiêu tính từ lúc animation kết thúc.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class GronkBossAI : MonoBehaviour
{
    public enum State { Chase, MeleeAttack, RangedAttack, GroundSlash }

    [Header("Target")]
    [Tooltip("Để trống: tự tìm GameObject có tag Player")]
    public Transform player;
    public string playerTag = "Player";
    [Tooltip("Mỗi bao nhiêu giây tìm lại Player gần nhất")]
    public float retargetInterval = 1f;

    [Header("Khoảng cách")]
    public float meleeRange = 5f;
    public float rangedMinDistance = 20f;
    [Tooltip("Chém bổ đất khi Player ở giữa meleeRange và giá trị này")]
    public float groundSlashMaxDistance = 16f;

    [Header("Điều kiện tấn công xa")]
    public int meleeCountToUnlockRanged = 2;
    [Tooltip("Bật: sau mỗi lần tấn công xa phải đánh gần đủ số lần lại mới được bắn tiếp")]
    public bool resetMeleeCountAfterRanged = false;

    [Header("Hồi chiêu (giây, tính từ lúc animation đánh kết thúc)")]
    [Tooltip("Hồi chiêu chung: sau BẤT KỲ đòn nào phải chờ chừng này mới được ra đòn tiếp")]
    public float attackCooldown = 1.5f;
    public float meleeCooldown = 2f;
    public float rangedCooldown = 5f;
    public float groundSlashCooldown = 8f;
    public float turnSpeed = 540f;

    [Header("Animator - di chuyển")]
    public string locomotionState = "Blend Tree";
    [Tooltip("Tham số float điều khiển blend tree (Idle -> Run_Hogoblin)")]
    public string speedParameter = "Speed";
    [Tooltip("Giá trị tham số ứng với Run_Hogoblin trong blend tree")]
    public float runBlendValue = 1f;
    public float blendDamp = 0.1f;

    [Header("Animator - tấn công (layer được tự dò)")]
    public string meleeState = "Attack1_hogblin";
    public string rangedState = "Ranged_Hogoblin";
    public string groundSlashState = "Ranged_Hogoblin1";
    public float crossFade = 0.1f;

    [Header("Debug (chỉ đọc)")]
    [SerializeField] State state = State.Chase;
    [SerializeField] int meleeCount;
    [SerializeField] float cooldownLeft;
    [Tooltip("Lý do Gronk đang làm gì / vì sao đứng im")]
    [SerializeField] string status;
    [SerializeField] float playerDistance;

    public State CurrentState => state;
    public int MeleeCount => meleeCount;

    NavMeshAgent agent;
    Animator animator;
    GronkSwordThrower swordThrower;
    bool hasSpeedParam;
    int meleeLayer = -1, rangedLayer = -1, groundSlashLayer = -1;
    float nextAttackTime, nextMeleeTime, nextRangedTime, nextGroundSlashTime;
    float nextRetargetTime;
    Coroutine attackRoutine;
    readonly HashSet<string> warned = new HashSet<string>();

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();
        swordThrower = GetComponent<GronkSwordThrower>();
    }

    void OnEnable()
    {
        TryEnsureAgentOnNavMesh(30f);
    }

    void Start()
    {
        // stoppingDistance gốc của prefab là 7 > meleeRange 5 -> Gronk sẽ dừng trước khi vào tầm đánh.
        agent.stoppingDistance = Mathf.Min(agent.stoppingDistance, meleeRange * 0.8f);
        TryEnsureAgentOnNavMesh(30f);
        ValidateAnimator();
        FindPlayer();
    }

    public bool TryEnsureAgentOnNavMesh(float maxSampleDistance = 30f)
    {
        if (agent == null) agent = GetComponent<NavMeshAgent>();
        if (agent == null) return false;
        if (!agent.enabled) agent.enabled = true;
        if (agent.isOnNavMesh) return true;

        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, maxSampleDistance, NavMesh.AllAreas))
        {
            if (!agent.Warp(hit.position))
                transform.position = hit.position;
            return Application.isPlaying ? agent.isOnNavMesh : true;
        }
        return false;
    }

    // ================= Main loop =================
    void Update()
    {
        cooldownLeft = Mathf.Max(0f, nextAttackTime - Time.time);
        if (state != State.Chase) return; // đang ra đòn: coroutine điều khiển cho tới khi animation xong

        if (!player || Time.time >= nextRetargetTime) FindPlayer();
        if (!player)
        {
            WarnOnce("noplayer", $"Không tìm thấy GameObject nào đang bật có tag '{playerTag}'. Gắn tag đó cho Player hoặc kéo Player vào ô Player.");
            SetRunBlend(false);
            return;
        }

        float dist = playerDistance = FlatDistance(player.position);
        if (TryStartAttack(dist)) return;
        Chase(dist);
    }

    /// Chọn đòn theo thứ tự ưu tiên. Trả về true nếu đã ra đòn.
    bool TryStartAttack(float dist)
    {
        float now = Time.time;
        if (now < nextAttackTime) return false;

        if (dist <= meleeRange)
        {
            if (meleeLayer < 0) { WarnOnce("nomelee", $"Player trong tầm đánh nhưng không có state '{meleeState}' trong Animator."); return false; }
            return now >= nextMeleeTime && StartAttack(State.MeleeAttack, meleeState, meleeLayer, "Đánh gần");
        }
        if (dist > rangedMinDistance && meleeCount >= meleeCountToUnlockRanged && now >= nextRangedTime && rangedLayer >= 0)
            return StartAttack(State.RangedAttack, rangedState, rangedLayer, "Tấn công xa");
        if (dist <= groundSlashMaxDistance && now >= nextGroundSlashTime && groundSlashLayer >= 0)
            return StartAttack(State.GroundSlash, groundSlashState, groundSlashLayer, "Chém bổ đất");
        return false;
    }

    bool StartAttack(State s, string animState, int layer, string label)
    {
        status = label;
        attackRoutine = StartCoroutine(Attack(s, animState, layer));
        return true;
    }

    // ================= Chase =================
    void Chase(float dist)
    {
        if (!agent.enabled)
            agent.enabled = true;

        if (!agent.isOnNavMesh)
        {
            if (!TryEnsureAgentOnNavMesh(30f))
            {
                // Fallback ground-following chase if NavMesh is temporarily absent so Gronk never freezes in place
                FallbackGroundChase(dist);
                return;
            }
        }

        if (dist <= meleeRange)
        {
            // trong tầm đánh nhưng đang hồi chiêu: đứng yên, quay mặt về Player
            if (meleeLayer >= 0) status = $"Trong tầm đánh, đang hồi chiêu ({cooldownLeft:0.0}s)";
            agent.isStopped = true;
            agent.updateRotation = false;
            FacePlayer();
            SetRunBlend(false);
            return;
        }

        agent.isStopped = false;
        agent.updateRotation = true;
        if (!agent.SetDestination(player.position))
        {
            WarnOnce("nopath", "SetDestination thất bại: fallback sang di chuyển trực tiếp về Player.");
            FallbackGroundChase(dist);
            return;
        }
        status = agent.pathPending ? "Đang tính đường" : $"Đuổi theo {player.name} ({dist:0.0}m)";
        SetRunBlend(agent.velocity.sqrMagnitude > 0.01f || (agent.hasPath && agent.remainingDistance > meleeRange));
    }

    void FallbackGroundChase(float dist)
    {
        FacePlayer();
        if (dist <= meleeRange)
        {
            SetRunBlend(false);
            return;
        }
        Vector3 dir = player.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) { SetRunBlend(false); return; }
        float moveSpeed = agent != null && agent.speed > 0.1f ? agent.speed : 4.5f;
        Vector3 next = transform.position + dir.normalized * (moveSpeed * Time.deltaTime);
        if (Terrain.activeTerrain != null)
            next.y = Terrain.activeTerrain.SampleHeight(next) + Terrain.activeTerrain.transform.position.y;
        transform.position = next;
        status = $"Đuổi theo (ground fallback) {player.name} ({dist:0.0}m)";
        SetRunBlend(true);
    }

    // ================= Attack (Melee / Ranged / GroundSlash) =================
    IEnumerator Attack(State attackState, string animState, int layer)
    {
        state = attackState;
        if (attackState == State.MeleeAttack) meleeCount++;

        if (agent.isOnNavMesh) { agent.isStopped = true; agent.ResetPath(); }
        agent.updateRotation = false;
        SetRunBlend(false, true);

        // quay mặt về Player trước khi ra đòn
        for (float t = 0f; t < 0.15f; t += Time.deltaTime) { FacePlayer(); yield return null; }

        int hash = Animator.StringToHash(animState);
        animator.CrossFadeInFixedTime(hash, crossFade, layer);
        yield return null;

        // chờ Animator vào state (tối đa 1s)
        for (float timeout = 1f; timeout > 0f && !IsIn(hash, layer); timeout -= Time.deltaTime) yield return null;

        // chạy HẾT animation: đợi đủ thời lượng clip, kể cả khi controller có transition thoát sớm
        float length = IsIn(hash, layer) ? StateInfo(layer).length : 0f;
        bool throwing = attackState == State.RangedAttack && swordThrower;
        if (throwing) swordThrower.BeginThrowSequence(length, playerDistance);
        for (float elapsed = 0f; elapsed < length; elapsed += Time.deltaTime)
        {
            FacePlayer(); // kiếm ném / vết nứt đi theo hướng mặt boss -> luôn hướng về Player
            yield return null;
        }
        if (throwing) swordThrower.EndThrowSequence();

        StartCooldown(attackState);

        // nếu controller không tự thoát khỏi state đánh thì đưa layer đó về Blend Tree
        if (IsIn(hash, layer) && animator.HasState(layer, Animator.StringToHash(locomotionState)))
            animator.CrossFadeInFixedTime(locomotionState, crossFade, layer);

        agent.updateRotation = true;
        state = State.Chase;
        attackRoutine = null;
    }

    void StartCooldown(State attackState)
    {
        float now = Time.time;
        nextAttackTime = now + attackCooldown;
        switch (attackState)
        {
            case State.MeleeAttack: nextMeleeTime = now + meleeCooldown; break;
            case State.GroundSlash: nextGroundSlashTime = now + groundSlashCooldown; break;
            case State.RangedAttack:
                nextRangedTime = now + rangedCooldown;
                if (resetMeleeCountAfterRanged) meleeCount = 0;
                break;
        }
    }

    // ================= Animator setup =================
    void ValidateAnimator()
    {
        if (!animator) { Debug.LogError("[GronkBossAI] Không tìm thấy Animator.", this); return; }

        foreach (var p in animator.parameters)
            if (p.name == speedParameter && p.type == AnimatorControllerParameterType.Float) hasSpeedParam = true;
        if (!hasSpeedParam)
        {
            var names = string.Join(", ", System.Array.ConvertAll(animator.parameters, p => p.name + "(" + p.type + ")"));
            Debug.LogWarning($"[GronkBossAI] Animator không có tham số float '{speedParameter}'. Các tham số hiện có: {names}.", this);
        }

        meleeLayer = FindLayerOf(meleeState);
        rangedLayer = FindLayerOf(rangedState);
        groundSlashLayer = FindLayerOf(groundSlashState);
        if (FindLayerOf(locomotionState) < 0)
            Debug.LogWarning($"[GronkBossAI] Không có state '{locomotionState}' ở layer nào của Animator.", this);
    }

    /// Trả về layer đầu tiên chứa state, -1 nếu không có (kèm cảnh báo).
    int FindLayerOf(string stateName)
    {
        if (string.IsNullOrEmpty(stateName) || !animator) return -1;
        int hash = Animator.StringToHash(stateName);
        for (int l = 0; l < animator.layerCount; l++)
        {
            if (!animator.HasState(l, hash)) continue;
            if (l > 0 && animator.GetLayerWeight(l) <= 0f)
                Debug.LogWarning($"[GronkBossAI] State '{stateName}' nằm ở layer '{animator.GetLayerName(l)}' nhưng layer này có Weight = 0 nên sẽ không thấy animation.", this);
            return l;
        }
        if (stateName != locomotionState)
            Debug.LogWarning($"[GronkBossAI] Không tìm thấy state '{stateName}' ở layer nào (kiểm tra lại chính tả, phân biệt hoa/thường).", this);
        return -1;
    }

    AnimatorStateInfo StateInfo(int layer) =>
        animator.IsInTransition(layer) ? animator.GetNextAnimatorStateInfo(layer)
                                       : animator.GetCurrentAnimatorStateInfo(layer);

    bool IsIn(int hash, int layer) => StateInfo(layer).shortNameHash == hash;

    // ================= Helpers =================
    /// Chọn Player gần nhất có tag playerTag (hỗ trợ nhiều Player / Player spawn sau).
    void FindPlayer()
    {
        nextRetargetTime = Time.time + retargetInterval;
        GameObject[] all;
        try { all = GameObject.FindGameObjectsWithTag(playerTag); }
        catch (UnityException) { WarnOnce("tag", $"Tag '{playerTag}' chưa được khai báo trong Tags & Layers."); return; }

        Transform best = null; float bestD = float.MaxValue;
        foreach (var go in all)
        {
            if (!go.activeInHierarchy || go.transform.IsChildOf(transform)) continue;
            float d = FlatDistance(go.transform.position);
            if (d < bestD) { bestD = d; best = go.transform; }
        }
        if (best) player = best;
    }

    void SetRunBlend(bool running, bool instant = false)
    {
        if (!hasSpeedParam) return;
        float target = running ? runBlendValue : 0f;
        if (instant) animator.SetFloat(speedParameter, target);
        else animator.SetFloat(speedParameter, target, blendDamp, Time.deltaTime);
    }

    void FacePlayer()
    {
        if (!player) return; // Player có thể bị Destroy giữa đòn
        Vector3 dir = player.position - transform.position; dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - transform.position; d.y = 0f;
        return d.magnitude;
    }

    void WarnOnce(string key, string msg)
    {
        status = msg;
        if (warned.Add(key)) Debug.LogWarning("[GronkBossAI] " + msg, this);
    }

    void OnDisable()
    {
        if (attackRoutine != null) StopCoroutine(attackRoutine);
        attackRoutine = null;
        if (state == State.RangedAttack && swordThrower) swordThrower.EndThrowSequence(false);
        state = State.Chase;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red; Gizmos.DrawWireSphere(transform.position, meleeRange);
        Gizmos.color = new Color(1f, 0.5f, 0.1f); Gizmos.DrawWireSphere(transform.position, groundSlashMaxDistance);
        Gizmos.color = Color.cyan; Gizmos.DrawWireSphere(transform.position, rangedMinDistance);
    }
}
