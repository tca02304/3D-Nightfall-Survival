using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Viên đá bay của StoneGolem (dùng chung cho vòng đá khi đánh gần và tảng đá ném xa).
/// Bay theo velocity (+ trọng lực tùy chọn), tự xoay, gây sát thương mục tiêu có tag khi va chạm (mỗi mục tiêu 1 lần),
/// vỡ khi chạm mặt đất (bỏ qua collider của chính golem) hoặc hết maxLifetime.
/// Tạo bằng GolemStone.Spawn(...): nếu không có prefab đá thì dùng khối Cube thay thế.
/// </summary>
public class GolemStone : MonoBehaviour
{
    public Vector3 velocity;
    public float gravity;
    public float damage = 10f;
    public float hitRadius = 0.5f;
    public float maxRange = 12f;     // quãng đường tối đa (0 = không giới hạn)
    public float maxLifetime = 6f;
    public string targetTag = "Player";
    public Transform owner;          // collider con của owner bị bỏ qua
    public GameObject breakFx;
    public bool launched = true;     // false = đang được golem cầm, chưa bay

    Vector3 spinAxis;
    float spinSpeed, travelled, life;
    readonly HashSet<GameObject> hitOnce = new HashSet<GameObject>();

    /// Tạo một viên đá. prefab null -> Cube primitive.
    public static GolemStone Spawn(GameObject prefab, Vector3 position, float size, Transform owner, Material fallbackMaterial = null)
    {
        GameObject go;
        if (prefab)
        {
            go = Instantiate(prefab, position, Random.rotation);
            go.transform.localScale = prefab.transform.localScale * size;
        }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.SetPositionAndRotation(position, Random.rotation);
            go.transform.localScale = Vector3.one * size;
            if (fallbackMaterial) go.GetComponent<Renderer>().sharedMaterial = fallbackMaterial;
        }
        go.name = "GolemStone";
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);       // tự xử lý va chạm bằng SphereCast
        foreach (var rb in go.GetComponentsInChildren<Rigidbody>()) Destroy(rb);

        var stone = go.AddComponent<GolemStone>();
        stone.owner = owner;
        stone.hitRadius = size * 0.5f;
        return stone;
    }

    public void Launch(Vector3 vel, float grav)
    {
        velocity = vel;
        gravity = grav;
        launched = true;
        life = 0f;
        travelled = 0f;
    }

    void Start()
    {
        spinAxis = Random.onUnitSphere;
        spinSpeed = Random.Range(180f, 540f);
    }

    void Update()
    {
        if (!launched) return; // đang được cầm: golem tự đặt vị trí

        float dt = Time.deltaTime;
        life += dt;
        if (life >= maxLifetime) { Break(transform.position, Vector3.up); return; }

        velocity += Vector3.down * gravity * dt;
        Vector3 from = transform.position;
        Vector3 step = velocity * dt;
        float len = step.magnitude;

        if (len > 0.0001f)
        {
            Vector3 dir = step / len;
            float nearestGround = float.MaxValue; RaycastHit groundHit = default;
            foreach (var h in Physics.SphereCastAll(from, hitRadius, dir, len, ~0, QueryTriggerInteraction.Collide))
            {
                if (owner && h.collider.transform.IsChildOf(owner)) continue;
                GameObject go = h.collider.attachedRigidbody ? h.collider.attachedRigidbody.gameObject : h.collider.gameObject;
                if (!string.IsNullOrEmpty(targetTag) && (go.CompareTag(targetTag) || h.collider.CompareTag(targetTag)))
                {
                    if (hitOnce.Add(go)) GronkDamage.Apply(go, damage);
                    continue; // xuyên qua Player, tiếp tục bay
                }
                if (h.collider.isTrigger) continue;
                if (h.distance <= 0f) continue; // đang chồng lấn sẵn lúc xuất phát (vd. tay chạm đất) -> bỏ qua
                if (h.distance < nearestGround) { nearestGround = h.distance; groundHit = h; }
            }
            if (nearestGround < float.MaxValue)
            {
                Break(groundHit.point, groundHit.normal);
                return;
            }
        }

        transform.position = from + step;
        transform.Rotate(spinAxis, spinSpeed * dt, Space.World);

        travelled += len;
        if (maxRange > 0f && travelled >= maxRange) Break(transform.position, Vector3.up);
    }

    void Break(Vector3 at, Vector3 normal)
    {
        if (breakFx) Destroy(Instantiate(breakFx, at, Quaternion.LookRotation(normal)), 3f);
        Destroy(gameObject);
    }
}
