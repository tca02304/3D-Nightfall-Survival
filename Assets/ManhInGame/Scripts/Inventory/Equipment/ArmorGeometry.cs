using UnityEngine;
public static class ArmorGeometry
{
    public static bool TryBounds(Transform root, out Bounds bounds)
    {
        bounds = default; bool found = false;
        foreach (var r in root.GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled) continue;
            Bounds local;
            if (r is SkinnedMeshRenderer skin && skin.sharedMesh != null) local = skin.localBounds;
            else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null) local = filter.sharedMesh.bounds;
            else continue;
            for (int i = 0; i < 8; i++)
            {
                var p = r.transform.TransformPoint(local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!found) { bounds = new Bounds(p, Vector3.zero); found = true; } else bounds.Encapsulate(p);
            }
        }
        return found;
    }
}
