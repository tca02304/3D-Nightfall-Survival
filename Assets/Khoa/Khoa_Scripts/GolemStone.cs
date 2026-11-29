using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Đá của StoneGolem (tảng đá ném xa). Bay theo velocity (+ trọng lực), tự xoay,
/// gây sát thương mục tiêu có tag khi va chạm (mỗi mục tiêu 1 lần).
/// Khi chạm đất: nếu rollOnLand thì LĂN tiếp dọc mặt đất (bám địa hình, cuốn bụi) tới rollDistance rồi vỡ;
/// ngược lại vỡ ngay. Vỡ cả khi đâm vào vách dốc hoặc hết maxLifetime.
/// Tạo bằng GolemStone.Spawn(...): prefab (vd. TitanRockRoll) hoặc khối Cube thay thế.
/// </summary>
public class GolemStone : MonoBehaviour
{
    public Vector3 velocity;
    public float gravity;
    public float damage = 10f;
    public float hitRadius = 0.5f;
    public float maxRange = 0f;      // quãng đường bay tối đa (0 = không giới hạn)
    public float maxLifetime = 8f;
    public string targetTag = "Player";
    public Transform owner;          // collider con của owner bị bỏ qua
    public GameObject breakFx;
    public bool launched = true;     // false = đang được golem cầm, chưa bay

    [Header("Lăn sau khi chạm đất")]
    public bool rollOnLand;
    public float rollSpeed = 25f;
    public float rollDistance = 60f;

    Transform spinTarget;            // phần mesh tự xoay (particle bụi trên root không bị xoay theo)
    Vector3 spinAxis, rollDir;
    float spinSpeed, travelled, life, rolled;
    bool rolling;
    ParticleSystem[] particles;
    TrailRenderer[] trails;
    AudioSource[] sounds;
    readonly HashSet<GameObject> hitOnce = new HashSet<GameObject>();

    const float WalkableNormalY = 0.5f; // mặt có normal.y nhỏ hơn = vách dốc -> vỡ

    /// Tạo tảng đá có đường kính ~size (m). prefab null -> Cube primitive.
    public static GolemStone Spawn(GameObject prefab, Vector3 position, float size, Transform owner, Material fallbackMaterial = null)
    {
        GameObject go;
        if (prefab)
        {
            go = Instantiate(prefab, position, Quaternion.identity);
            // chuẩn hoá theo collider của prefab để đường kính thật = size
            float diameter = ColliderDiameter(prefab.GetComponentInChildren<Collider>(true));
            go.transform.localScale = prefab.transform.localScale * (size / Mathf.Max(0.01f, diameter));
        }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.position = position;
            go.transform.localScale = Vector3.one * size;
            if (fallbackMaterial) go.GetComponent<Renderer>().sharedMaterial = fallbackMaterial;
        }
        go.name = "GolemStone";
        foreach (var c in go.GetComponentsInChildren<Collider>()) { c.enabled = false; Destroy(c); } // tự xử lý va chạm bằng SphereCast
        foreach (var rb in go.GetComponentsInChildren<Rigidbody>()) { rb.isKinematic = true; rb.useGravity = false; Destroy(rb); }

        var stone = go.AddComponent<GolemStone>();
        stone.owner = owner;
        stone.hitRadius = size * 0.5f;
        return stone;
    }

    /// Đường kính (m, world) của collider: Sphere / Box / Capsule. Không có collider -> 1.
    static float ColliderDiameter(Collider c)
    {
        if (!c) return 1f;
        Vector3 s = c.transform.lossyScale; s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        float maxS = Mathf.Max(s.x, s.y, s.z);
        switch (c)
        {
            case SphereCollider sc: return 2f * sc.radius * maxS;
            case BoxCollider bc: return Mathf.Max(bc.size.x * s.x, bc.size.y * s.y, bc.size.z * s.z);
            case CapsuleCollider cc: return Mathf.Max(cc.height, 2f * cc.radius) * maxS;
            default: return 1f;
        }
    }

    void Awake()
    {
        particles = GetComponentsInChildren<ParticleSystem>(true);
        trails = GetComponentsInChildren<TrailRenderer>(true);
        sounds = GetComponentsInChildren<AudioSource>(true);
        spinTarget = transform;
        foreach (var r in GetComponentsInChildren<Renderer>(true))
            if (!(r is ParticleSystemRenderer)) { spinTarget = r.transform; break; }
        spinTarget.rotation = Random.rotation;
        spinAxis = Random.onUnitSphere;
        spinSpeed = Random.Range(180f, 540f);
    }

    void Start()
    {
        // đang được cầm: chưa có FX bay / âm thanh ném / vệt trail
        if (!launched)
        {
            SetParticles(false);
            SetTrails(false);
            foreach (var a in sounds) if (a) a.Stop();
        }
    }

    public void Launch(Vector3 vel, float grav)
    {
        velocity = vel;
        gravity = grav;
        launched = true;
        rolling = false;
        life = travelled = rolled = 0f;

        foreach (var a in sounds) if (a && a.clip) a.Play();
        SetTrails(true);
        if (!rollOnLand) SetParticles(true); // đá lăn: bụi bật khi chạm đất
    }

    void SetTrails(bool on)
    {
        foreach (var tr in trails)
        {
            if (!tr) continue;
            if (on) tr.Clear();
            tr.emitting = on;
        }
    }

    void Update()
    {
        if (!launched) return; // đang được cầm: golem tự đặt vị trí

        float dt = Time.deltaTime;
        life += dt;
        if (life >= maxLifetime) { Break(transform.position, Vector3.up); return; }

        if (rolling) Roll(dt);
        else Fly(dt);
    }

    // ---------- Bay ----------
    void Fly(float dt)
    {
        velocity += Vector3.down * gravity * dt;
        Vector3 from = transform.position;
        Vector3 step = velocity * dt;
        float len = step.magnitude;

        if (len > 0.0001f && Sweep(from, step / len, len, hitRadius, out RaycastHit hit))
        {
            if (rollOnLand && hit.normal.y >= WalkableNormalY) StartRolling(hit);
            else Break(hit.point, hit.normal);
            return;
        }

        transform.position = from + step;
        spinTarget.Rotate(spinAxis, spinSpeed * dt, Space.World);

        travelled += len;
        if (maxRange > 0f && travelled >= maxRange) Break(transform.position, Vector3.up);
    }

    // ---------- Lăn ----------
    void StartRolling(RaycastHit ground)
    {
        rolling = true;
        rolled = 0f;
        rollDir = new Vector3(velocity.x, 0f, velocity.z);
        rollDir = rollDir.sqrMagnitude > 0.0001f ? rollDir.normalized : transform.forward;
        transform.position = ground.point + ground.normal * hitRadius;
        transform.rotation = Quaternion.LookRotation(rollDir); // bụi phía sau theo hướng lăn
        if (breakFx) Destroy(Instantiate(breakFx, ground.point, Quaternion.LookRotation(ground.normal)), 3f);
        SetParticles(true);
    }

    void Roll(float dt)
    {
        Vector3 from = transform.position;
        float len = rollSpeed * dt;

        // đâm vách dốc -> vỡ; Player trên đường lăn -> trúng (xử lý trong Sweep)
        if (Sweep(from, rollDir, len, hitRadius * 0.9f, out RaycastHit wall) && wall.normal.y < WalkableNormalY)
        {
            Break(wall.point, wall.normal);
            return;
        }

        Vector3 next = from + rollDir * len;
        if (GroundAt(next, out RaycastHit ground))
        {
            next = ground.point + ground.normal * hitRadius;
        }
        else
        {
            // lăn khỏi mép -> rơi tiếp
            rolling = false;
            velocity = rollDir * rollSpeed;
            if (gravity <= 0f) gravity = 20f;
        }
        transform.position = next;

        // xoay mesh đúng theo quãng đường lăn
        Vector3 axis = Vector3.Cross(Vector3.up, rollDir);
        spinTarget.Rotate(axis, len / Mathf.Max(0.01f, hitRadius) * Mathf.Rad2Deg, Space.World);

        rolled += len;
        if (rolled >= rollDistance) Break(transform.position, Vector3.up);
    }

    // ---------- Va chạm ----------
    /// SphereCast: gây sát thương mục tiêu (xuyên qua), trả về vật cản gần nhất (không phải owner/trigger).
    bool Sweep(Vector3 from, Vector3 dir, float len, float radius, out RaycastHit nearest)
    {
        nearest = default;
        float best = float.MaxValue;
        foreach (var h in Physics.SphereCastAll(from, radius, dir, len, ~0, QueryTriggerInteraction.Collide))
        {
            if (owner && h.collider.transform.IsChildOf(owner)) continue;
            GameObject go = h.collider.attachedRigidbody ? h.collider.attachedRigidbody.gameObject : h.collider.gameObject;
            if (!string.IsNullOrEmpty(targetTag) && (go.CompareTag(targetTag) || h.collider.CompareTag(targetTag)))
            {
                if (hitOnce.Add(go)) GronkDamage.Apply(go, damage);
                continue;
            }
            if (h.collider.isTrigger) continue;
            if (h.distance <= 0f) continue; // chồng lấn sẵn lúc xuất phát
            if (h.distance < best) { best = h.distance; nearest = h; }
        }
        return best < float.MaxValue;
    }

    bool GroundAt(Vector3 p, out RaycastHit ground)
    {
        ground = default;
        float best = float.MaxValue;
        float up = hitRadius * 2f;
        foreach (var h in Physics.RaycastAll(p + Vector3.up * up, Vector3.down, up + hitRadius * 3f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (owner && h.collider.transform.IsChildOf(owner)) continue;
            if (!string.IsNullOrEmpty(targetTag) && h.collider.CompareTag(targetTag)) continue;
            if (h.distance < best) { best = h.distance; ground = h; }
        }
        return best < float.MaxValue;
    }

    void SetParticles(bool on)
    {
        foreach (var ps in particles)
        {
            if (!ps) continue;
            if (on) ps.Play(false);
            else ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    void Break(Vector3 at, Vector3 normal)
    {
        if (breakFx) Destroy(Instantiate(breakFx, at, Quaternion.LookRotation(normal)), 3f);
        // tách bụi ra để hạt còn lại mờ dần tự nhiên thay vì biến mất đột ngột
        foreach (var ps in particles)
        {
            if (!ps || ps.transform == transform) continue;
            ps.transform.SetParent(null, true);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(ps.gameObject, 4f);
        }
        // vệt trail cũng tách ra để mờ hết rồi mới xoá
        foreach (var tr in trails)
        {
            if (!tr || tr.transform == transform) continue;
            tr.transform.SetParent(null, true);
            tr.emitting = false;
            Destroy(tr.gameObject, tr.time + 0.1f);
        }
        Destroy(gameObject);
    }
}
