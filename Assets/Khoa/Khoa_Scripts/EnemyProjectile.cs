using UnityEngine;

/// <summary>
/// Đạn của quái (cầu lửa, cầu sét, cầu nước...).
/// Bay bằng Rigidbody. Khi va chạm: trừ máu Player (nếu trúng), tạo hiệu ứng nổ rồi tự hủy.
/// Prefab đạn cần có Collider (không bật Is Trigger) và Rigidbody (không bật Is Kinematic).
/// </summary>
public class EnemyProjectile : MonoBehaviour
{
    [Header("Sát thương")]
    [Tooltip("Lượng máu Player mất khi trúng đạn. Script bắn có thể gán lại theo chỉ số của quái.")]
    public float damage = 10f;
    [Tooltip("Con quái bắn ra viên đạn. Đạn sẽ bay xuyên qua nó, không tự nổ trên người nó.")]
    public Transform owner;

    [Header("Va chạm")]
    [Tooltip("Bật = chỉ nổ khi trúng Player hoặc công trình (tag Build), bay xuyên qua mọi thứ khác.")]
    public bool collideWithPlayerAndBuildOnly;
    [Tooltip("Bật = bay xuyên qua mặt đất (Terrain, hoặc vật có layer / tag Ground).")]
    public bool ignoreGround;
    [Tooltip("Sau bao nhiêu giây thì đạn tự hủy nếu không trúng gì.")]
    public float lifeTime = 10f;

    [Header("Hiệu ứng nổ")]
    [Tooltip("Prefab hiệu ứng tạo ra tại điểm va chạm. Có thể để trống.")]
    public GameObject hitFx;
    [Tooltip("Vị trí đặt hiệu ứng. Để trống = ngay tại viên đạn.")]
    public Transform spawnPos;
    [Tooltip("Camera ở xa hơn khoảng cách này (m) thì không tạo hiệu ứng, cho đỡ nặng máy.")]
    public float hideFxDistance = 40f;
    [Tooltip("Hiệu ứng tồn tại bao nhiêu giây rồi bị xóa.")]
    public float hitFxLifeTime = 3f;

    private bool done;             // true = đạn đã nổ, không xử lý va chạm thêm lần nào nữa
    private Rigidbody rb;          // dùng để đọc và trả lại vận tốc của đạn
    private Collider col;          // collider của viên đạn
    private Vector3 lastVelocity;  // vận tốc ngay trước va chạm

    private void Awake()
    {
        // Lấy sẵn component để không phải tìm lại nhiều lần
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();

        // Đạn bay nhanh: kiểm tra va chạm liên tục để không lọt qua vật mỏng
        if (rb != null) rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // Hẹn giờ tự hủy để đạn bắn trượt không tồn tại mãi
        Destroy(gameObject, lifeTime);
    }

    private void FixedUpdate()
    {
        // Ghi lại vận tốc trước mỗi bước vật lý, để trả lại khi đạn chạm vật cần bay xuyên qua
        if (rb != null) lastVelocity = rb.linearVelocity;
    }

    /// <summary>Tắt va chạm của đạn trong "time" giây (VD: lúc đạn vừa ra khỏi miệng quái).</summary>
    public void DisableCollider(float time)
    {
        if (col == null) return;
        col.enabled = false;
        Invoke(nameof(ActivateCollider), time); // hết giờ thì bật lại
    }

    private void ActivateCollider()
    {
        col.enabled = true;
    }

    // Unity tự gọi khi đạn chạm vào một collider khác
    private void OnCollisionEnter(Collision other)
    {
        // Đã nổ rồi thì bỏ qua (một viên đạn có thể chạm nhiều vật cùng lúc)
        if (done) return;

        Transform target = other.collider.transform;
        bool hitPlayer = HasTagInParents(target, "Player");

        // Vật không cần va chạm: cho đạn bay xuyên qua
        if (ShouldPassThrough(other.collider, hitPlayer))
        {
            PassThrough(other.collider);
            return;
        }

        done = true;

        // Trúng Player thì trừ máu (không phụ thuộc vào việc có hiệu ứng nổ hay không)
        if (hitPlayer) GronkDamage.Apply(other.collider.gameObject, damage);

        SpawnHitFx(other.GetContact(0).normal);
        Destroy(gameObject);
    }

    /// <summary>Trả về true nếu đạn phải bay xuyên qua vật này.</summary>
    private bool ShouldPassThrough(Collider hit, bool hitPlayer)
    {
        // Chính con quái đã bắn viên đạn
        if (owner != null && hit.transform.IsChildOf(owner)) return true;

        // Mặt đất, khi bật ignoreGround
        if (ignoreGround && IsGround(hit)) return true;

        // Không phải Player cũng không phải công trình, khi bật collideWithPlayerAndBuildOnly
        return collideWithPlayerAndBuildOnly && !hitPlayer && !HasTagInParents(hit.transform, "Build");
    }

    /// <summary>Bỏ qua va chạm với vật này và giữ nguyên hướng bay của đạn.</summary>
    private void PassThrough(Collider hit)
    {
        if (col != null) Physics.IgnoreCollision(col, hit);

        // Cú chạm vừa rồi đã làm đạn bật lại hoặc chậm đi -> trả lại vận tốc cũ
        if (rb != null) rb.linearVelocity = lastVelocity;
    }

    /// <summary>Tạo hiệu ứng nổ, quay mặt ra ngoài bề mặt bị trúng.</summary>
    private void SpawnHitFx(Vector3 normal)
    {
        if (hitFx == null) return;

        // Camera ở quá xa thì không cần hiệu ứng
        Camera cam = Camera.main;
        if (cam != null && Vector3.Distance(transform.position, cam.transform.position) > hideFxDistance) return;

        Vector3 position = spawnPos != null ? spawnPos.position : transform.position;
        GameObject fx = Instantiate(hitFx, position, Quaternion.LookRotation(normal));
        Destroy(fx, hitFxLifeTime); // dọn hiệu ứng sau khi chạy xong
    }

    /// <summary>Mặt đất = Terrain, hoặc vật có layer / tag "Ground".</summary>
    private static bool IsGround(Collider hit)
    {
        return hit is TerrainCollider
            || hit.gameObject.layer == LayerMask.NameToLayer("Ground")
            || hit.CompareTag("Ground");
    }

    /// <summary>Kiểm tra vật này hoặc các object cha của nó có mang tag cần tìm không.</summary>
    private static bool HasTagInParents(Transform t, string tagName)
    {
        for (; t != null; t = t.parent)
        {
            if (t.CompareTag(tagName)) return true;
        }
        return false;
    }
}
