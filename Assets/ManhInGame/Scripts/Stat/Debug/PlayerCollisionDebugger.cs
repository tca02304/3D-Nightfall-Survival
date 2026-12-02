
using UnityEngine;

public class PlayerCollisionDebugger : MonoBehaviour
{
    private CharacterController cc;

    private void Start()
    {
        cc = GetComponent<CharacterController>();
        InvokeRepeating(nameof(CheckCollision), 1f, 2f);
    }

    private void CheckCollision()
    {
        if (cc == null) return;

        int groundLayer = LayerMask.NameToLayer("Ground");
        int playerLayer = gameObject.layer;

        if (groundLayer == -1)
        {
            Debug.LogError("[Physics] Ground layer not found!");
            return;
        }

        Debug.Log(
            $"[Physics] Player Layer: {LayerMask.LayerToName(playerLayer)}" +
            $"\nGround Layer ID: {groundLayer}" +
            $"\nIgnore Ground: {Physics.GetIgnoreLayerCollision(playerLayer, groundLayer)}" +
            $"\nController Enabled: {cc.enabled}" +
            $"\nDetect Collisions: {cc.detectCollisions}" +
            $"\nGrounded: {cc.isGrounded}" +
            $"\nPosition: {transform.position}"
        );

        Vector3 origin = new Vector3(
            cc.bounds.center.x,
            cc.bounds.min.y + 0.2f,
            cc.bounds.center.z
        );

        if (Physics.Raycast(
            origin,
            Vector3.down,
            out RaycastHit hit,
            100f,
            1 << groundLayer,
            QueryTriggerInteraction.Ignore))
        {
            Debug.Log(
                $"[Ground] Hit: {hit.collider.name}" +
                $"\nDistance: {hit.distance}" +
                $"\nCollider: {hit.collider.GetType().Name}"
            );
        }
        else
        {
            Debug.LogWarning("[Ground] No Ground collider detected below player!");
        }
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        Debug.Log(
            $"[Collision] {hit.gameObject.name}" +
            $" | Layer: {LayerMask.LayerToName(hit.gameObject.layer)}" +
            $" | Normal: {hit.normal}"
        );
    }
}
