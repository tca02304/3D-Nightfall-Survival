using UnityEditor;
using UnityEngine;
using Nightfall.Stats;

public static class NightfallV29Audit
{
    [MenuItem("Tools/Nightfall/V29/Audit Powerup Sprites")]
    public static void Audit()
    {
        int total = 0, missing = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:PowerupDefinitionSO", new[] { "Assets/ManhInGame/Data/Powerups" }))
        {
            var d = AssetDatabase.LoadAssetAtPath<PowerupDefinitionSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (d == null) continue;
            total++;
            if (d.Icon == null) { missing++; Debug.LogWarning("<color=#FFB347>[POWERUP ICON MISSING]</color> " + d.Code, d); }
            else Debug.Log("<color=#80FFB0>[POWERUP ICON OK]</color> " + d.Code + " -> " + d.Icon.name, d);
        }
        Debug.Log($"[V29] Powerup sprites: {total - missing}/{total}; missing: {missing}");
    }
}
