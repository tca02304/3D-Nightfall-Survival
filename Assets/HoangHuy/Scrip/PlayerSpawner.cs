using System.Collections;
using UnityEngine;

/// <summary>
/// Legacy scene spawner. RandomMapManager is the authoritative spawner in the
/// current Nightfall flow; this component becomes a no-op when that manager exists.
/// It remains available for legacy scenes that place a Player directly in the scene.
/// </summary>
public class PlayerSpawner : MonoBehaviour
{
    [Header("Cấu hình Vùng Spawn Player")]
    public Terrain terrain;
    public Transform centerPoint;
    public float spawnRadius = 20f;
    public float spawnOffsetY = 1.0f;

    [Header("Legacy fallback")]
    [SerializeField, Min(0.1f)] private float playerSearchTimeout = 10f;

    private IEnumerator Start()
    {
        // RandomMapManager creates the selected map and instantiates playerPrefab.
        // Do not race it with this older tag-based spawner.
        if (FindFirstObjectByType<RandomMapManager>() != null)
        {
            Debug.Log("[PlayerSpawner] Đã phát hiện RandomMapManager; bỏ qua legacy PlayerSpawner vì RandomMapManager là nguồn spawn chính.", this);
            yield break;
        }

        float deadline = Time.realtimeSinceStartup + playerSearchTimeout;
        GameObject player = null;
        while (Time.realtimeSinceStartup < deadline)
        {
            player = GameObject.FindGameObjectWithTag("Player");
            if (player != null) break;
            yield return null;
        }

        if (player == null)
        {
            Debug.LogWarning("[PlayerSpawner] Không tìm thấy Player có Tag 'Player' sau thời gian chờ. Nếu dùng RandomMapManager, hãy giữ component này disabled hoặc đặt RandomMapManager trong Scene.", this);
            yield break;
        }

        if (terrain == null)
        {
            Debug.LogWarning("[PlayerSpawner] Chưa gán Terrain; bỏ qua legacy spawn.", this);
            yield break;
        }

        Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : transform.position;
        float randomX = spawnCenter.x + randomCircle.x;
        float randomZ = spawnCenter.z + randomCircle.y;

        TerrainCollider terrainCollider = terrain.GetComponent<TerrainCollider>();
        if (terrainCollider == null)
            terrainCollider = terrain.GetComponentInChildren<TerrainCollider>();

        float rayOriginY = terrain.transform.position.y + terrain.terrainData.size.y + 100f;
        Vector3 rayOrigin = new Vector3(randomX, rayOriginY, randomZ);
        RaycastHit hit = default;

        bool hitGround = terrainCollider != null && terrainCollider.Raycast(
            new Ray(rayOrigin, Vector3.down),
            out hit,
            terrain.terrainData.size.y + 200f
        );

        if (!hitGround)
        {
            Debug.LogWarning("[PlayerSpawner] Không raycast được Terrain tại vị trí spawn; không di chuyển Player.", this);
            yield break;
        }

        Vector3 spawnPosition = hit.point + Vector3.up * spawnOffsetY;
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.SetPositionAndRotation(spawnPosition, player.transform.rotation);
        if (cc != null) cc.enabled = true;
        Physics.SyncTransforms();
        Debug.Log("[PlayerSpawner] Legacy Player spawn thành công tại: " + spawnPosition, player);
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 spawnCenter = centerPoint != null ? centerPoint.position : transform.position;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(spawnCenter, spawnRadius);
    }
}
