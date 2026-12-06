#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using Nightfall.Stats;
[CustomEditor(typeof(HeldItemController))]
public sealed class HeldItemPoseEditor : Editor
{
    [Serializable] private class ClipboardPose { public string format = "NightfallPoseV31"; public bool world; public HeldItemPose pose; }
    [Serializable] private class ClipboardSwing { public string format = "NightfallSwingV32"; public HeldItemSwingProfile swing; public bool hasPose; public HeldItemPose pose; }
    private float scrub;
    private void OnEnable() { EditorApplication.update += RefreshPreview; }
    private void OnDisable() { EditorApplication.update -= RefreshPreview; }
    private void RefreshPreview() { if (Application.isPlaying && target != null) Repaint(); }
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector(); var c = (HeldItemController)target;
        EditorGUILayout.Space(); EditorGUILayout.LabelField("V33 - Pose & Swing", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Play: select a hotbar item, adjust its pose and swing. Copy pose & swing, stop Play, open Player prefab, then paste and save. Swing preview is visual only.", MessageType.Info);
        if (Application.isPlaying)
        {
            var swing = c.GetComponentInChildren<HeldItemSwing>(true);
            DrawTarget(c, swing, false); DrawTarget(c, swing, true);
            if (GUILayout.Button("Rebuild pose preview")) { if (swing != null) swing.StopMotion(); c.RebuildPosePreview(); }
            if (swing == null) { EditorGUILayout.HelpBox("No HeldItemSwing found in Player children. Add it to the camera (only once).", MessageType.Warning); return; }
            var p = swing.GetEffectiveProfile();
            if (p == null) { EditorGUILayout.HelpBox("Select an item in Hotbar.", MessageType.Info); return; }
            EditorGUILayout.LabelField("Selected item", p.itemCode);
            // Edit a copy, not the controller's serialized object, until a change is made.
            var edit = JsonUtility.FromJson<HeldItemSwingProfile>(JsonUtility.ToJson(p));
            EditorGUI.BeginChangeCheck();
            edit.enabled = EditorGUILayout.Toggle("Enable Swing", edit.enabled);
            edit.scaleWithAttackSpeed = EditorGUILayout.Toggle("Scale with Attack Speed", edit.scaleWithAttackSpeed);
            edit.duration = Mathf.Max(.05f, EditorGUILayout.FloatField("Duration (s)", edit.duration));
            edit.pivot = EditorGUILayout.Vector3Field("Swing Pivot (socket local)", edit.pivot);
            edit.position = EditorGUILayout.Vector3Field("Swing Position", edit.position);
            edit.euler = EditorGUILayout.Vector3Field("Swing Rotation", edit.euler);
            edit.translationCurve = EditorGUILayout.CurveField("Position Curve", edit.translationCurve ?? HeldItemSwingProfile.DefaultCurve());
            edit.rotationCurve = EditorGUILayout.CurveField("Rotation Curve", edit.rotationCurve ?? HeldItemSwingProfile.DefaultCurve());
            if (EditorGUI.EndChangeCheck()) { swing.StopMotion(); c.StoreSwingProfile(edit); EditorUtility.SetDirty(c); }
            scrub = swing.Progress; EditorGUI.BeginChangeCheck(); scrub = EditorGUILayout.Slider("Preview progress", scrub, 0, 1);
            if (EditorGUI.EndChangeCheck()) swing.PreviewAt(scrub);
            if (GUILayout.Button("Apply impact hold curves")) { swing.StopMotion(); edit.translationCurve = HeldItemSwingProfile.DefaultCurve(); edit.rotationCurve = HeldItemSwingProfile.DefaultCurve(); c.StoreSwingProfile(edit); EditorUtility.SetDirty(c); }
            if (GUILayout.Button("Preview Swing")) swing.PreviewSwing();
            if (GUILayout.Button("Stop Preview / Restore Idle")) { swing.StopMotion(); scrub = 0; }
            if (GUILayout.Button("Reset Swing Curves and Offsets")) { swing.StopMotion(); c.StoreSwingProfile(new HeldItemSwingProfile { itemCode = p.itemCode, enabled = p.enabled }); }
            if (GUILayout.Button("Copy Swing")) CopySwing(c, swing, false);
            if (GUILayout.Button("Copy Camera Pose & Swing")) CopySwing(c, swing, true);
        }
        else
        {
            if (GUILayout.Button("Paste copied pose / swing into this Player")) Paste(c);
        }
    }
    static void DrawTarget(HeldItemController c, HeldItemSwing swing, bool world)
    {
        var t = world ? c.HandPoseTransform : c.CameraPoseTransform; if (t == null) return;
        string label = world ? "Hand" : "Camera";
        if (GUILayout.Button("Select " + label + " transform")) { if (swing != null) swing.StopMotion(); Selection.activeGameObject = t.gameObject; }
        if (GUILayout.Button("Copy " + label + " pose")) { if (swing != null) swing.StopMotion(); EditorGUIUtility.systemCopyBuffer = JsonUtility.ToJson(new ClipboardPose { world = world, pose = c.CapturePose(world) }); }
    }
    static void CopySwing(HeldItemController c, HeldItemSwing swing, bool includePose)
    {
        swing.StopMotion(); var p = swing.GetEffectiveProfile(); if (p == null) return;
        if (includePose && c.CameraPoseTransform == null) { Debug.LogWarning("[V32] No camera model to capture."); return; }
        var data = new ClipboardSwing { swing = p, hasPose = includePose };
        if (includePose) data.pose = c.CapturePose(false);
        EditorGUIUtility.systemCopyBuffer = JsonUtility.ToJson(data);
        Debug.Log("[V32] Copied " + p.itemCode + (includePose ? " pose + swing" : " swing"));
    }
    static void Paste(HeldItemController c)
    {
        try
        {
            string json = EditorGUIUtility.systemCopyBuffer;
            var s = JsonUtility.FromJson<ClipboardSwing>(json);
            if (s != null && s.format == "NightfallSwingV32" && s.swing != null && !string.IsNullOrWhiteSpace(s.swing.itemCode))
            {
                if (s.hasPose && (s.pose.itemCode != s.swing.itemCode || !(s.pose.size > 0))) throw new Exception("Invalid combined pose");
                Undo.RecordObject(c, "Paste swing profile"); c.StoreSwingProfile(s.swing); if (s.hasPose) c.StorePose(s.pose, false);
            }
            else
            {
                var p = JsonUtility.FromJson<ClipboardPose>(json);
                if (p == null || p.format != "NightfallPoseV31" || string.IsNullOrWhiteSpace(p.pose.itemCode) || !(p.pose.size > 0)) throw new Exception("Invalid pose/swing clipboard");
                Undo.RecordObject(c, "Paste held pose"); c.StorePose(p.pose, p.world);
            }
            EditorUtility.SetDirty(c); PrefabUtility.RecordPrefabInstancePropertyModifications(c); Debug.Log("[V32] Paste complete. Save Player prefab.");
        }
        catch (Exception e) { Debug.LogWarning("[V32] " + e.Message); }
    }
}
#endif
