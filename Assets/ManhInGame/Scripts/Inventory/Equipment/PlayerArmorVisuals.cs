using UnityEngine;
using System;

[RequireComponent(typeof(PlayerEquipment))]
public sealed class PlayerArmorVisuals : MonoBehaviour
{
    [SerializeField] private SkinnedMeshRenderer helmet, pants, torso, boots;
    [Serializable] public class MaterialOverride { public string itemCode; public Material[] materials; }
    [SerializeField] private MaterialOverride[] overrides = Array.Empty<MaterialOverride>();
    private PlayerEquipment equipment;
    private void OnEnable()
    {
        equipment = GetComponent<PlayerEquipment>();
        if (helmet == null) helmet = FindPart("Helmet");
        if (pants == null) pants = FindPart("Pants");
        if (torso == null) torso = FindPart("Torso");
        if (boots == null) boots = FindPart("Shoes");
        equipment.Changed += Refresh; Refresh();
    }
    private void OnDisable() { if (equipment != null) equipment.Changed -= Refresh; }
    private SkinnedMeshRenderer FindPart(string part)
    {
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name == part) return r;
        Debug.LogWarning("[ARMOR VISUAL] Missing rig part: " + part, this); return null;
    }
    private void Refresh()
    {
        Apply(helmet, ArmorSlot.Helmet); Apply(pants, ArmorSlot.Pants); Apply(torso, ArmorSlot.Torso); Apply(boots, ArmorSlot.Boots);
    }
    private void Apply(SkinnedMeshRenderer renderer, ArmorSlot slot)
    {
        if (renderer == null) return;
        var d = equipment.GetDefinition(slot);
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
        renderer.gameObject.SetActive(true); renderer.enabled = true;
    }
}
