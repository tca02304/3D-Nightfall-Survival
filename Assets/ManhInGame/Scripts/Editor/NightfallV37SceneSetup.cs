#if UNITY_EDITOR
using System.Collections.Generic;
using Nightfall.Stats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>One-time repair for scene references after the post-merge integration.</summary>
public static class NightfallV37SceneSetup
{
    [MenuItem("Tools/Nightfall/V37/Fix Player Spawner and Chest Tables in Open Scenes")]
    private static void FixOpenScenes()
    {
        ChestDropTableSO basic = FindTable("ChestDrop_Basic");
        ChestDropTableSO wooden = FindTable("ChestDrop_Wooden");
        ChestDropTableSO iron = FindTable("ChestDrop_Iron");
        ChestDropTableSO crystal = FindTable("ChestDrop_Crystal");
        ChestDropTableSO aether = FindTable("ChestDrop_Aether");

        int managersFixed = 0;
        int spawnersDisabled = 0;
        var managers = Object.FindObjectsByType<ChestManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (ChestManager manager in managers)
        {
            SerializedObject so = new SerializedObject(manager);
            Assign(so, "beginningDropTable", basic);
            Assign(so, "freeDropTable", wooden);
            Assign(so, "goldDropTable", iron);
            Assign(so, "mediumDropTable", crystal);
            Assign(so, "aetherDropTable", aether);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(manager);
            MarkSceneDirty(manager.gameObject.scene);
            managersFixed++;
        }

        var randomManagers = Object.FindObjectsByType<RandomMapManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var spawners = Object.FindObjectsByType<PlayerSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (PlayerSpawner spawner in spawners)
        {
            bool hasRuntimeSpawner = false;
            foreach (RandomMapManager randomManager in randomManagers)
            {
                if (randomManager.gameObject.scene == spawner.gameObject.scene)
                {
                    hasRuntimeSpawner = true;
                    break;
                }
            }

            if (hasRuntimeSpawner && spawner.enabled)
            {
                Undo.RecordObject(spawner, "Disable legacy PlayerSpawner");
                spawner.enabled = false;
                EditorUtility.SetDirty(spawner);
                MarkSceneDirty(spawner.gameObject.scene);
                spawnersDisabled++;
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[Nightfall V37] ChestManager configured: {managersFixed}; legacy PlayerSpawner disabled beside RandomMapManager: {spawnersDisabled}. Save the modified Scene(s).");

        if (managersFixed == 0)
            Debug.LogWarning("[Nightfall V37] Không tìm thấy ChestManager trong các Scene đang mở. Mở Scene gameplay chứa ChestManager rồi chạy lại menu này.");
        if (basic == null || wooden == null || iron == null || crystal == null || aether == null)
            Debug.LogError("[Nightfall V37] Thiếu một hoặc nhiều ChestDropTable assets. Kiểm tra Assets/ManhInGame/Data/Powerups/Chests.");
    }

    private static ChestDropTableSO FindTable(string assetName)
    {
        string[] guids = AssetDatabase.FindAssets(assetName + " t:ChestDropTableSO");
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(path) != assetName) continue;
            return AssetDatabase.LoadAssetAtPath<ChestDropTableSO>(path);
        }
        Debug.LogError("[Nightfall V37] Không tìm thấy asset " + assetName);
        return null;
    }

    private static void Assign(SerializedObject so, string propertyName, Object value)
    {
        SerializedProperty property = so.FindProperty(propertyName);
        if (property == null)
        {
            Debug.LogError("[Nightfall V37] ChestManager thiếu serialized field: " + propertyName, so.targetObject);
            return;
        }
        if (value != null) property.objectReferenceValue = value;
    }

    private static void MarkSceneDirty(Scene scene)
    {
        if (scene.IsValid() && scene.isLoaded)
            EditorSceneManager.MarkSceneDirty(scene);
    }
}
#endif
