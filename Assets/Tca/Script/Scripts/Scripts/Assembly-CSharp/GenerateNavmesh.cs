using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

public class GenerateNavmesh : MonoBehaviour
{
    public NavMeshSurface surface;

    public void GenerateNavMesh()
    {
        if (surface != null)
        {
            surface.BuildNavMesh();
        }
    }
}