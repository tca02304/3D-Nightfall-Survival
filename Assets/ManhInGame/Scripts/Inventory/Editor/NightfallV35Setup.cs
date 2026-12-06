using UnityEngine;
using UnityEditor;
using Nightfall.Stats;
using System.Linq;

public static class NightfallV35Setup
{
    [MenuItem("Tools/Nightfall/V35/1 - Wire world armor and rig attack")]
    private static void Wire()
    {
        const string path = "Assets/Tca/Player.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { Debug.LogError("[V35] Player prefab not found: " + path); return; }
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var equipment = root.GetComponent<PlayerEquipment>();
            if (equipment == null) { Debug.LogError("[V35] Missing PlayerEquipment on Player root."); return; }
            var model = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "newPlayer");
            var search = model != null ? model : root.transform;
            var skins = search.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var visuals = root.GetComponent<PlayerArmorVisuals>() ?? root.AddComponent<PlayerArmorVisuals>();
            var v = new SerializedObject(visuals);
            Assign(v, "helmet", skins.FirstOrDefault(r => r.name == "Helmet"));
            Assign(v, "pants", skins.FirstOrDefault(r => r.name == "Pants"));
            Assign(v, "torso", skins.FirstOrDefault(r => r.name == "Torso"));
            Assign(v, "boots", skins.FirstOrDefault(r => r.name == "Shoes" || r.name == "Boots"));
            Assign(v, "bodyRenderer", skins.FirstOrDefault(r => r.name == "Cube"));
            v.ApplyModifiedPropertiesWithoutUndo();
            var rig = root.GetComponent<PlayerRigAttack>() ?? root.AddComponent<PlayerRigAttack>();
            var so = new SerializedObject(rig);
            Assign(so, "combatController", root.GetComponent<DucThanh.PlayerController>());
            Assign(so, "heldController", root.GetComponent<HeldItemController>());
            Assign(so, "cameraSwing", root.GetComponentInChildren<HeldItemSwing>(true));
            Assign(so, "animator", root.GetComponentInChildren<Animator>(true));
            var bones = search.GetComponentsInChildren<Transform>(true);
            Assign(so, "rightShoulder", bones.FirstOrDefault(t => t.name == "Shoulder.R"));
            Assign(so, "rightHand", bones.FirstOrDefault(t => t.name == "Hand.R"));
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log("[V35] Player armor and rig setup complete. Check missing references above and test Play Mode.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
    }
    private static void Assign(SerializedObject so, string field, Object value)
    {
        var p = so.FindProperty(field); if (p == null) return;
        if (value != null && p.objectReferenceValue == null) p.objectReferenceValue = value;
        if (p.objectReferenceValue == null) Debug.LogWarning("[V35] Missing reference: " + field);
    }
}
