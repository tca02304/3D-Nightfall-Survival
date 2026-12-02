#if UNITY_EDITOR
using DucThanh;
using Nightfall.Stats;
using UnityEditor;
using UnityEngine;

public static class NightfallIntegrationValidator
{
    // Validate integration references without changing or overwriting any team-owned prefabs.
    [MenuItem("Nightfall/Validation/Check Player Integration")]
    public static void ValidatePlayer()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tca/Player.prefab");
        if (prefab == null) { Debug.LogError("[Nightfall] Missing Assets/Tca/Player.prefab"); return; }
        Check<PlayerStatProvider>(prefab);
        Check<GoldWallet>(prefab);
        Check<HeldItemController>(prefab);
        Check<PlayerStats>(prefab);
        Check<PlayerController>(prefab);
        Check<PlayerGameplayStatLink>(prefab);
        Check<PlayerWorldInteraction>(prefab);
        if (prefab.GetComponent<PlayerStatBridge>() != null)
            Debug.LogWarning("[Nightfall] PlayerStatBridge is present: avoid binding duplicate HP/move stats alongside PlayerGameplayStatLink.");
        Debug.Log("[Nightfall] Validation finished. Review warnings; run Play Mode tests as well.");
    }

    // Report a required component missing from the existing Player prefab.
    private static void Check<T>(GameObject prefab) where T : Component
    {
        if (prefab.GetComponent<T>() == null) Debug.LogWarning($"[Nightfall] Player.prefab requires {typeof(T).Name}.");
        else Debug.Log($"[Nightfall] OK: {typeof(T).Name}");
    }
}
#endif
