
using UnityEngine;
using UnityEditor;

public class ApplyScaleToMesh
{
    [MenuItem("Tools/Apply Scale To Mesh")]
    static void Apply()
    {
        GameObject obj = Selection.activeGameObject;

        if (obj == null) return;

        MeshFilter mf = obj.GetComponent<MeshFilter>();

        if (mf == null || mf.sharedMesh == null) return;

        Mesh mesh = UnityEngine.Object.Instantiate(mf.sharedMesh);

        Vector3 scale = new Vector3(0.1f, 0.1f, 0.1f);

        Vector3[] vertices = mesh.vertices;

        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i] = Vector3.Scale(vertices[i], scale);
        }

        mesh.vertices = vertices;
        mesh.RecalculateBounds();
        mesh.RecalculateNormals();

        string path = "Assets/Icosphere_Small.asset";

        AssetDatabase.CreateAsset(mesh, path);
        AssetDatabase.SaveAssets();

        mf.sharedMesh = mesh;
        obj.transform.localScale = Vector3.one;

        Debug.Log("Đã tạo Mesh mới: " + path);
    }
}
