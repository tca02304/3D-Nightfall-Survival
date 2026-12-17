using UnityEngine;
using System;

[DisallowMultipleComponent]
public sealed class PlayerArmorVisuals : MonoBehaviour
{
    [SerializeField] private SkinnedMeshRenderer helmet, pants, torso, boots;
    [Serializable] public class MaterialOverride { public string itemCode; public Material[] materials; }
    [SerializeField] private MaterialOverride[] overrides = Array.Empty<MaterialOverride>();
    [SerializeField] private bool useLocalPlayerEquipment;
    [Header("V35 - world body visibility")]
    [SerializeField] private SkinnedMeshRenderer bodyRenderer;
    [SerializeField] private bool matchBodyRenderLayer = true;
    private PlayerEquipment equipment;
    private readonly int[] lastIds = { -1, -1, -1, -1 };
    private bool useRemoteOverride;
    private readonly int[] remoteIds = { 0, 0, 0, 0 };

    public void SetRemoteEquipmentIds(int helmetId, int torsoId, int pantsId, int bootsId)
    {
        EnsurePartsBound();
        useRemoteOverride = true;
        remoteIds[(int)ArmorSlot.Helmet] = helmetId;
        remoteIds[(int)ArmorSlot.Torso] = torsoId;
        remoteIds[(int)ArmorSlot.Pants] = pantsId;
        remoteIds[(int)ArmorSlot.Boots] = bootsId;
        Refresh();
    }

    private void EnsurePartsBound()
    {
        if (bodyRenderer == null) bodyRenderer = FindPart("Cube", false);
        if (helmet == null) helmet = FindPart("Helmet", false);
        if (pants == null) pants = FindPart("Pants", false);
        if (torso == null) torso = FindPart("Torso", false);
        if (boots == null) boots = FindPart("Shoes", false) ?? FindPart("Boots", false);
    }

    private int GetSlotItemId(ArmorSlot slot)
    {
        if (useRemoteOverride) return remoteIds[(int)slot];
        return equipment != null ? equipment.GetId(slot) : 0;
    }

    private ItemDefinitionSO GetSlotDefinition(ArmorSlot slot)
    {
        if (useRemoteOverride)
        {
            int id = remoteIds[(int)slot];
            return id > 0 && ItemDatabase.Instance != null ? ItemDatabase.Instance.GetDefinitionById(id) : null;
        }
        return equipment != null ? equipment.GetDefinition(slot) : null;
    }

    private void LateUpdate()
    {
        if (!useRemoteOverride && equipment == null) { Bind(); if (equipment == null) return; }
        for (int i = 0; i < 4; i++) if (lastIds[i] != GetSlotItemId((ArmorSlot)i)) { Refresh(); break; }
        EnsureVisible(helmet, ArmorSlot.Helmet); EnsureVisible(pants, ArmorSlot.Pants); EnsureVisible(torso, ArmorSlot.Torso); EnsureVisible(boots, ArmorSlot.Boots);
    }
    private void EnsureVisible(SkinnedMeshRenderer part, ArmorSlot slot)
    {
        if (part == null || (!useRemoteOverride && equipment == null)) return;
        bool worn = GetSlotDefinition(slot) != null;
        if (part.gameObject.activeSelf != worn) part.gameObject.SetActive(worn);
        if (worn)
        {
            if (!part.enabled) part.enabled = true;
            part.forceRenderingOff = false;
            if (matchBodyRenderLayer && bodyRenderer != null && bodyRenderer != part)
            {
                part.gameObject.layer = bodyRenderer.gameObject.layer;
                // Body may be ShadowsOnly for FPS; world armor needs visible geometry on external cameras.
                if (part.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                    part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }
    }
    private void OnEnable()
    {
        if (bodyRenderer == null) bodyRenderer = FindPart("Cube", false);
        if (helmet == null) helmet = FindPart("Helmet");
        if (pants == null) pants = FindPart("Pants");
        if (torso == null) torso = FindPart("Torso");
        if (boots == null) boots = FindPart("Shoes") ?? FindPart("Boots");
        Bind();
    }
    private void Bind()
    {
        if (equipment != null) return;
        equipment = GetComponentInParent<PlayerEquipment>();
        if (equipment == null && useLocalPlayerEquipment)
            equipment = Nightfall.Multiplayer.NetworkPlayerAuthorityBridge.ResolveLocalPlayerComponent<PlayerEquipment>(this);
        if (equipment == null) return;
        equipment.Changed += Refresh; Refresh();
    }
    private void OnDisable() { if (equipment != null) equipment.Changed -= Refresh; equipment = null; }
    private SkinnedMeshRenderer FindPart(string part, bool warn = true)
    {
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name == part) return r;
        if (warn) Debug.LogWarning("[ARMOR VISUAL] Missing rig part: " + part, this); return null;
    }
    [ContextMenu("V35 - Audit armor visibility")]
    private void AuditVisibility()
    {
        foreach (var r in new[] { helmet, pants, torso, boots })
            if (r == null) Debug.LogWarning("[V35 Armor] Missing renderer reference", this);
            else Debug.Log($"[V35 Armor] {r.name}: active={r.gameObject.activeInHierarchy}, enabled={r.enabled}, layer={LayerMask.LayerToName(r.gameObject.layer)}, bones={r.bones.Length}, mesh={r.sharedMesh}, shadow={r.shadowCastingMode}, forceOff={r.forceRenderingOff}", r);
    }
    private void Refresh()
    {
        Apply(helmet, ArmorSlot.Helmet); Apply(pants, ArmorSlot.Pants); Apply(torso, ArmorSlot.Torso); Apply(boots, ArmorSlot.Boots);
    }
    private void Apply(SkinnedMeshRenderer renderer, ArmorSlot slot)
    {
        lastIds[(int)slot] = GetSlotItemId(slot);
        if (renderer == null) { Debug.LogWarning("[ARMOR VISUAL] Missing renderer for " + slot, this); return; }
        var d = GetSlotDefinition(slot);
        if (d == null) { renderer.gameObject.SetActive(false); return; }
        Material[] mats = null;
        foreach (var entry in overrides) if (entry != null && entry.itemCode == d.ItemCode && entry.materials != null && entry.materials.Length > 0) { mats = entry.materials; break; }
        if (mats == null)
        {
            var model = d.HeldVisualPrefab != null ? d.HeldVisualPrefab : d.WorldPrefab != null ? d.WorldPrefab.gameObject : null;
            if (model != null) foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                if (r.sharedMaterials.Length > 0 && r.sharedMaterial != null) { mats = r.sharedMaterials; break; }
            }
        }
        if (mats != null && mats.Length > 0)
        {
            int n = renderer.sharedMesh != null ? renderer.sharedMesh.subMeshCount : renderer.sharedMaterials.Length;
            if (n > 0) { var fitted = new Material[n]; for (int i = 0; i < n; i++) fitted[i] = mats[Mathf.Min(i, mats.Length - 1)]; renderer.sharedMaterials = fitted; }
        }
        else Debug.LogWarning("[ARMOR VISUAL] Missing material: " + d.ItemCode, this);
        renderer.gameObject.SetActive(true); renderer.enabled = true; renderer.updateWhenOffscreen = true; EnsureVisible(renderer, slot);
        if (!renderer.gameObject.activeInHierarchy) Debug.LogWarning("[ARMOR VISUAL] Parent inactive: " + renderer.name, this);
        if (renderer.sharedMesh == null || renderer.bones.Length == 0) Debug.LogWarning("[ARMOR VISUAL] Missing rig/mesh: " + renderer.name, this);
        Debug.Log("<color=#80FFB0>[ARMOR VISUAL]</color> " + d.ItemCode + " -> " + renderer.name, this);
    }
}
