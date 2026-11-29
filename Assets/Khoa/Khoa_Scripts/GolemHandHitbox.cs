using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hitbox ở tay StoneGolem. Đặt cùng một SphereCollider (isTrigger) trên xương tay.
/// GolemBossAI gọi Open(duration) đúng lúc tay đập xuống (Animation Event SpawnFx);
/// trong cửa sổ đó, mỗi frame kiểm tra OverlapSphere theo vị trí/bán kính thật của collider,
/// Player trúng tối đa 1 lần mỗi đòn. Không phụ thuộc Rigidbody/OnTriggerEnter.
/// </summary>
[RequireComponent(typeof(SphereCollider))]
public class GolemHandHitbox : MonoBehaviour
{
    public string targetTag = "Player";
    public float damage = 30f;

    SphereCollider sphere;
    Transform owner;
    float closeTime = -1f;
    readonly HashSet<GameObject> hitThisSwing = new HashSet<GameObject>();

    public bool IsOpen => Time.time < closeTime;

    /// Tâm hitbox trong world space.
    public Vector3 Center => sphere ? transform.TransformPoint(sphere.center) : transform.position;

    /// Bán kính hitbox trong world space.
    public float WorldRadius
    {
        get
        {
            if (!sphere) return 0.5f;
            Vector3 s = transform.lossyScale;
            return sphere.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        }
    }

    void Awake()
    {
        sphere = GetComponent<SphereCollider>();
        sphere.isTrigger = true; // không chặn Player / NavMesh, chỉ dùng làm vùng đánh
        owner = transform.root;
    }

    public void Open(float duration)
    {
        hitThisSwing.Clear();
        closeTime = Time.time + duration;
        CheckHits();
    }

    public void Close() => closeTime = -1f;

    void Update()
    {
        if (IsOpen) CheckHits();
    }

    void CheckHits()
    {
        foreach (var c in Physics.OverlapSphere(Center, WorldRadius, ~0, QueryTriggerInteraction.Collide))
        {
            if (c.transform.IsChildOf(owner)) continue;
            GameObject go = c.attachedRigidbody ? c.attachedRigidbody.gameObject : c.gameObject;
            if (!go.CompareTag(targetTag) && !c.CompareTag(targetTag)) continue;
            if (hitThisSwing.Add(go)) GronkDamage.Apply(go, damage);
        }
    }

    void OnDisable() => Close();

    void OnDrawGizmosSelected()
    {
        if (!sphere) sphere = GetComponent<SphereCollider>();
        Gizmos.color = IsOpen ? Color.red : new Color(1f, 0.6f, 0f);
        Gizmos.DrawWireSphere(Center, WorldRadius);
    }
}
