using UnityEngine;

namespace DucThanh
{
    /// <summary>
    /// Component gắn trên vùng va chạm (Hitbox) của vũ khí / miệng / móng quái.
    /// - Mặc định luôn TẮT Collider (enabled = false) khi quái không tấn công.
    /// - Chỉ bật khi nhận lệnh từ EnemyDamageDealer trong khung hình vung đòn của animation Attack.
    /// - Kết hợp kiểm tra giao cắt hình học trực tiếp với Capsule của Player + Overlap theo Layer Player + Trigger PhysX
    ///   để không bị sót đòn khi m_AutoSyncTransforms=0 hoặc vung nhanh qua Player.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [DisallowMultipleComponent]
    public class EnemyWeaponHitbox : MonoBehaviour
    {
        [SerializeField] private EnemyDamageDealer owner;
        [SerializeField] private Collider hitboxCollider;
        [SerializeField] private bool drawDebugGizmo = true;

        private bool isActive = false;
        private Vector3 prevWorldCenter;
        private bool hasPrevWorldCenter = false;
        private readonly Collider[] overlapBuffer = new Collider[32];

        public bool IsHitboxActive => isActive && hitboxCollider != null && hitboxCollider.enabled;

        public void SetOwner(EnemyDamageDealer damageDealer)
        {
            owner = damageDealer;
        }

        private void Awake()
        {
            if (owner == null)
            {
                owner = GetComponentInParent<EnemyDamageDealer>();
            }

            if (hitboxCollider == null)
            {
                hitboxCollider = GetComponent<Collider>();
            }

            // Đảm bảo có Rigidbody Kinematic riêng để Unity Physics gửi OnTriggerEnter/Stay trực tiếp về hitbox này
            // thay vì gộp chung vào Rigidbody ở root quái.
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = gameObject.AddComponent<Rigidbody>();
            }
            rb.isKinematic = true;
            rb.useGravity = false;

            if (hitboxCollider != null)
            {
                hitboxCollider.isTrigger = true;
                hitboxCollider.enabled = false;
            }

            isActive = false;
            hasPrevWorldCenter = false;
        }

        private void OnDisable()
        {
            SetActiveHitbox(false);
        }

        private void LateUpdate()
        {
            if (isActive && owner != null)
            {
                CheckOverlapNow();
            }
        }

        /// <summary>
        /// Bật hoặc tắt vùng va chạm vũ khí.
        /// </summary>
        public void SetActiveHitbox(bool active)
        {
            isActive = active;
            hasPrevWorldCenter = false;

            if (hitboxCollider == null)
            {
                hitboxCollider = GetComponent<Collider>();
            }

            if (hitboxCollider != null)
            {
                hitboxCollider.isTrigger = true;
                hitboxCollider.enabled = active;
            }

            if (active && owner != null)
            {
                CheckOverlapNow();
            }
        }

        /// <summary>
        /// Chủ động kiểm tra va chạm với Player:
        /// 1) Giao cắt hình học trực tiếp với Capsule thân Player (miễn nhiễm tràn buffer và m_AutoSyncTransforms=0).
        /// 2) Physics.Overlap lọc đúng Layer của Player.
        /// </summary>
        public void CheckOverlapNow()
        {
            if (!isActive || owner == null || hitboxCollider == null || owner.HasHitCurrentSwing) return;

            if (CheckDirectPlayerCapsuleIntersection())
            {
                Collider playerCol = owner.PlayerBodyCollider;
                if (playerCol != null)
                {
                    owner.NotifyWeaponHit(playerCol);
                    if (!isActive || owner.HasHitCurrentSwing) return;
                }
            }

            int layerMask = owner.PlayerLayerMask;
            int count = 0;

            if (hitboxCollider is BoxCollider box)
            {
                Vector3 worldCenter = transform.TransformPoint(box.center);
                Vector3 lossy = transform.lossyScale;
                Vector3 halfExtents = new Vector3(
                    Mathf.Abs(box.size.x * lossy.x) * 0.5f,
                    Mathf.Abs(box.size.y * lossy.y) * 0.5f,
                    Mathf.Abs(box.size.z * lossy.z) * 0.5f
                );
                count = Physics.OverlapBoxNonAlloc(worldCenter, halfExtents, overlapBuffer, transform.rotation, layerMask, QueryTriggerInteraction.Collide);
            }
            else if (hitboxCollider is SphereCollider sphere)
            {
                Vector3 worldCenter = transform.TransformPoint(sphere.center);
                Vector3 lossy = transform.lossyScale;
                float maxScale = Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));
                float worldRadius = sphere.radius * maxScale;
                count = Physics.OverlapSphereNonAlloc(worldCenter, worldRadius, overlapBuffer, layerMask, QueryTriggerInteraction.Collide);
            }
            else if (hitboxCollider is CapsuleCollider)
            {
                Bounds bounds = hitboxCollider.bounds;
                count = Physics.OverlapSphereNonAlloc(bounds.center, bounds.extents.magnitude, overlapBuffer, layerMask, QueryTriggerInteraction.Collide);
            }

            for (int i = 0; i < count; i++)
            {
                Collider col = overlapBuffer[i];
                if (col == null || col == hitboxCollider) continue;

                owner.NotifyWeaponHit(col);
                if (!isActive || owner.HasHitCurrentSwing) break;
            }
        }

        private bool CheckDirectPlayerCapsuleIntersection()
        {
            if (!owner.TryGetPlayerBodyCapsule(out Vector3 capA, out Vector3 capB, out float capRadius))
            {
                return false;
            }

            Vector3 capMid = (capA + capB) * 0.5f;
            Vector3 currentWorldCenter;
            float sweepRadius;
            bool hit = false;

            if (hitboxCollider is BoxCollider box)
            {
                currentWorldCenter = transform.TransformPoint(box.center);
                Vector3 halfSize = box.size * 0.5f;
                Vector3 lossy = transform.lossyScale;
                Vector3 worldHalf = new Vector3(
                    Mathf.Abs(halfSize.x * lossy.x),
                    Mathf.Abs(halfSize.y * lossy.y),
                    Mathf.Abs(halfSize.z * lossy.z)
                );
                sweepRadius = Mathf.Max(worldHalf.x, Mathf.Max(worldHalf.y, worldHalf.z));

                Vector3 closestToCenter = EnemyDamageDealer.ClosestPointOnSegment(capA, capB, currentWorldCenter);
                if (IsSegmentNearLocalBox(closestToCenter, capA, capB, capRadius, box.center, halfSize) ||
                    IsSegmentNearLocalBox(capMid, capA, capB, capRadius, box.center, halfSize) ||
                    IsSegmentNearLocalBox(capA, capA, capB, capRadius, box.center, halfSize) ||
                    IsSegmentNearLocalBox(capB, capA, capB, capRadius, box.center, halfSize))
                {
                    hit = true;
                }
            }
            else if (hitboxCollider is SphereCollider sphere)
            {
                currentWorldCenter = transform.TransformPoint(sphere.center);
                Vector3 lossy = transform.lossyScale;
                float maxScale = Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));
                float worldRadius = sphere.radius * maxScale;
                sweepRadius = worldRadius;

                Vector3 closest = EnemyDamageDealer.ClosestPointOnSegment(capA, capB, currentWorldCenter);
                if ((closest - currentWorldCenter).sqrMagnitude <= (worldRadius + capRadius) * (worldRadius + capRadius))
                {
                    hit = true;
                }
            }
            else
            {
                Bounds bounds = hitboxCollider.bounds;
                currentWorldCenter = bounds.center;
                sweepRadius = bounds.extents.magnitude;
                Vector3 closest = EnemyDamageDealer.ClosestPointOnSegment(capA, capB, currentWorldCenter);
                if ((closest - currentWorldCenter).sqrMagnitude <= (sweepRadius + capRadius) * (sweepRadius + capRadius))
                {
                    hit = true;
                }
            }

            if (!hit && hasPrevWorldCenter)
            {
                float sqrDist = SegmentToSegmentSqrDistance(prevWorldCenter, currentWorldCenter, capA, capB);
                float maxRange = sweepRadius + capRadius;
                if (sqrDist <= maxRange * maxRange)
                {
                    hit = true;
                }
            }

            prevWorldCenter = currentWorldCenter;
            hasPrevWorldCenter = true;
            return hit;
        }

        private bool IsSegmentNearLocalBox(Vector3 sampleWorldPoint, Vector3 capA, Vector3 capB, float capRadius, Vector3 boxCenter, Vector3 boxHalfSize)
        {
            Vector3 localPt = transform.InverseTransformPoint(sampleWorldPoint) - boxCenter;
            Vector3 clampedLocal = new Vector3(
                Mathf.Clamp(localPt.x, -boxHalfSize.x, boxHalfSize.x),
                Mathf.Clamp(localPt.y, -boxHalfSize.y, boxHalfSize.y),
                Mathf.Clamp(localPt.z, -boxHalfSize.z, boxHalfSize.z)
            ) + boxCenter;
            Vector3 closestWorldOnBox = transform.TransformPoint(clampedLocal);
            Vector3 closestOnCapsule = EnemyDamageDealer.ClosestPointOnSegment(capA, capB, closestWorldOnBox);
            return (closestOnCapsule - closestWorldOnBox).sqrMagnitude <= capRadius * capRadius;
        }

        private static float SegmentToSegmentSqrDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);

            float s;
            float t;
            if (a <= 1e-6f && e <= 1e-6f)
            {
                return (p1 - p2).sqrMagnitude;
            }
            if (a <= 1e-6f)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-6f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom != 0f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                }
            }

            Vector3 c1 = p1 + d1 * s;
            Vector3 c2 = p2 + d2 * t;
            return (c1 - c2).sqrMagnitude;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!isActive || owner == null) return;
            owner.NotifyWeaponHit(other);
        }

        private void OnTriggerStay(Collider other)
        {
            if (!isActive || owner == null) return;
            owner.NotifyWeaponHit(other);
        }

        private void OnDrawGizmos()
        {
            if (!drawDebugGizmo) return;

            Collider col = hitboxCollider != null ? hitboxCollider : GetComponent<Collider>();
            if (col == null) return;

            Gizmos.color = isActive ? new Color(1f, 0.1f, 0.1f, 0.7f) : new Color(1f, 0.85f, 0.1f, 0.25f);
            Matrix4x4 prevMatrix = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;

            if (col is BoxCollider box)
            {
                Gizmos.DrawWireCube(box.center, box.size);
            }
            else if (col is SphereCollider sphere)
            {
                Gizmos.DrawWireSphere(sphere.center, sphere.radius);
            }
            else if (col is CapsuleCollider capsule)
            {
                Gizmos.DrawWireSphere(capsule.center, capsule.radius);
            }

            Gizmos.matrix = prevMatrix;
        }
    }
}
