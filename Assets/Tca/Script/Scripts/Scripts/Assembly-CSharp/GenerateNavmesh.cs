using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

public class GenerateNavmesh : MonoBehaviour
{
    public NavMeshSurface surface;

    private NavMeshModifierVolume underwaterBlocker;

    public void GenerateNavMesh()
    {
        if (surface == null)
        {
            return;
        }

        DisableExtraSurfaces();
        EnsureUnderwaterNotWalkable();
        surface.RemoveData();
        surface.BuildNavMesh();
    }

    private void DisableExtraSurfaces()
    {
        NavMeshSurface[] surfaces = transform.root.GetComponentsInChildren<NavMeshSurface>(true);
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] != null && surfaces[i] != surface)
            {
                surfaces[i].RemoveData();
                surfaces[i].enabled = false;
            }
        }
    }

    private void EnsureUnderwaterNotWalkable()
    {
        if (underwaterBlocker == null)
        {
            underwaterBlocker = GetComponent<NavMeshModifierVolume>();
            if (underwaterBlocker == null)
            {
                underwaterBlocker = gameObject.AddComponent<NavMeshModifierVolume>();
            }
        }

        float waterWorldY = 6.1f;
        if (World.Instance != null && World.Instance.water != null)
        {
            waterWorldY = World.Instance.water.position.y;
        }

        float topWorldY = waterWorldY + 0.25f;
        float volumeHeight = 500f;
        float centerLocalY = transform.InverseTransformPoint(new Vector3(0f, topWorldY - volumeHeight * 0.5f, 0f)).y;

        underwaterBlocker.area = 1; // Not Walkable
        underwaterBlocker.center = new Vector3(0f, centerLocalY, 0f);
        underwaterBlocker.size = new Vector3(4000f, volumeHeight, 4000f);
    }
}