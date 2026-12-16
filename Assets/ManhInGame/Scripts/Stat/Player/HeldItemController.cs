using System;
using UnityEngine;

namespace Nightfall.Stats
{
    [Serializable]
    public struct HeldItemPose
    {
        public string itemCode;
        public Vector3 localPosition;
        public Vector3 localEuler;
        [Min(.01f)] public float size;
    }

    [DisallowMultipleComponent]
    public sealed class HeldItemController : MonoBehaviour
    {
        [SerializeField] private PlayerStatProvider stats;
        [Header("Assign a dedicated grip or leave empty for an automatic camera socket")]
        [SerializeField] private Transform handSocket;
        [SerializeField] private Vector3 cameraSocketPosition = new Vector3(.45f, -.32f, .85f);
        [SerializeField] private Vector3 defaultEuler = new Vector3(10f, 30f, -15f);
        [SerializeField, Min(.01f)] private float defaultSize = .55f;
        [SerializeField] private HeldItemPose[] poses = Array.Empty<HeldItemPose>();
        [SerializeField] private bool showVisual = true;

        [Header("First-person viewmodel (local player only)")]
        [SerializeField] private Camera firstPersonCamera;
        [SerializeField] private string viewModelLayerName = "ViewModel";
        [SerializeField] private bool renderForLocalPlayer = true;
        [SerializeField] private bool centerWorldPrefabGeometry = true;

        [Header("Category pose fallback (individual poses take priority)")]
        [SerializeField] private Vector3 axeEuler = new Vector3(346.9f, 312.8f, 331.5f);
        [SerializeField] private Vector3 pickaxeEuler = new Vector3(346.9f, 312.8f, 331.5f);
        [SerializeField] private Vector3 swordEuler = new Vector3(352f, 324f, 336f);
        [Header("Phase 6 - Weapon & Tool ViewModel Scale (Benchmarked to adamantite_pickaxe)")]
        [SerializeField, Min(0.1f)] private float weaponCameraSize = 0.86f;
        [SerializeField, Min(0.1f)] private float toolCameraSize = 0.80f;
        [SerializeField] private Vector3 weaponCameraPosition = new Vector3(-0.045f, -0.02f, -0.105f);
        [SerializeField] private Vector3 swordCameraPosition = new Vector3(-0.045f, 0.14f, -0.06f);
        [SerializeField] private Vector3 toolCameraPosition = new Vector3(-0.056f, -0.012f, -0.122f);
        [SerializeField, Range(0.5f, 1.8f)] private float weaponToolScaleMultiplier = 1f;
        [SerializeField, Min(0.1f)] private float weaponWorldSize = 0.96f;
        [SerializeField, Min(0.1f)] private float toolWorldSize = 0.92f;
        [Header("Third-person hand model (animated by Player Animator)")]
        [SerializeField] private bool showWorldModel = true;
        [SerializeField] private Transform worldHandSocket;
        [SerializeField] private string worldModelLayerName = "PlayerHeldItem";
        [SerializeField, Min(.01f)] private float worldDefaultSize = .65f;
        [SerializeField, Min(.01f)] private float armorCameraSize = .36f;
        [SerializeField, Min(.01f)] private float armorHandSize = .45f;
        [Header("V35 - Armor size limits (world units)")]
        [SerializeField, Min(.01f)] private float maxArmorCameraSize = .36f;
        [SerializeField, Min(.01f)] private float maxArmorHandSize = .55f;
        [SerializeField] private Vector3 worldDefaultEuler = new Vector3(40f, 90f, 90f);
        [SerializeField] private Vector3 worldDefaultOffset = new Vector3(0f, -0.02f, 0.04f);
        [Header("Phase 9C - Forward-aligned third-person weapon/tool grip axes")]
        [SerializeField] private Vector3 worldAxeEuler = new Vector3(55f, 90f, 90f);
        [SerializeField] private Vector3 worldPickaxeEuler = new Vector3(55f, 90f, 90f);
        [SerializeField] private Vector3 worldSwordEuler = new Vector3(45f, 90f, 90f);
        [SerializeField] private bool gripWeaponsAndToolsAtHandle = true;
        [SerializeField, Range(0.05f, 0.35f)] private float handleGripRatio = 0.18f;
        [SerializeField] private HeldItemPose[] worldPoses = Array.Empty<HeldItemPose>();
        [Header("V32 - Per-item camera swing")]
        [SerializeField] private HeldItemSwingProfile[] swingProfiles = Array.Empty<HeldItemSwingProfile>();
        private bool remoteProxyMode;
        private int remoteItemId = -1;
        public HeldItemSwingProfile FindSwingProfile(string code)
        {
            foreach (var p in swingProfiles ?? Array.Empty<HeldItemSwingProfile>())
                if (p != null && string.Equals(p.itemCode, code, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }
        public void StoreSwingProfile(HeldItemSwingProfile profile)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.itemCode)) return;
            var list = new System.Collections.Generic.List<HeldItemSwingProfile>(swingProfiles ?? Array.Empty<HeldItemSwingProfile>());
            int i = list.FindIndex(p => p != null && string.Equals(p.itemCode, profile.itemCode, StringComparison.OrdinalIgnoreCase));
            var copy = JsonUtility.FromJson<HeldItemSwingProfile>(JsonUtility.ToJson(profile));
            if (i < 0) list.Add(copy); else list[i] = copy;
            swingProfiles = list.ToArray();
        }
        private float lastCameraSize, lastHandSize;
        private GameObject worldVisual;
        private ItemDatabase visualDatabase;
        private HotbarManager bound;
        private GameObject visual;
        private Transform autoSocket;
        private ItemData displayedItem;
        public ItemData CurrentItem => displayedItem;
        public Transform CameraPoseTransform => visual != null ? visual.transform : null;
        public Transform HandPoseTransform => worldVisual != null ? worldVisual.transform : null;
        public void RebuildPosePreview() => RebuildVisual();
        public HeldItemPose CapturePose(bool world)
        {
            var target = world ? HandPoseTransform : CameraPoseTransform;
            if (target == null || displayedItem == null) throw new InvalidOperationException("Select an item in Play Mode first.");
            float size = (world ? lastHandSize : lastCameraSize) * Mathf.Abs(target.localScale.x);
            return new HeldItemPose { itemCode = displayedItem.itemCode, localPosition = target.localPosition, localEuler = target.localEulerAngles, size = Mathf.Max(.01f, size) };
        }
        public void StorePose(HeldItemPose pose, bool world)
        {
            if (string.IsNullOrWhiteSpace(pose.itemCode) || pose.size <= 0) return;
            var list = new System.Collections.Generic.List<HeldItemPose>(world ? worldPoses : poses);
            int index = list.FindIndex(x => x.itemCode == pose.itemCode);
            if (index < 0) list.Add(pose); else list[index] = pose;
            if (world) worldPoses = list.ToArray(); else poses = list.ToArray();
            if (Application.isPlaying) RebuildVisual();
        }

        // Find the provider on the same Player root without adding or modifying teammate scripts.
        private void Awake()
        {
            if (stats == null) stats = GetComponent<PlayerStatProvider>();
        }

        // Subscribe and refresh on enable, even if this player is instantiated after persistent Managers.
        private void OnEnable() { Bind(); Refresh(); }

        // Rebind only if HotbarManager changes, and retry initial readiness without rebuilding each frame.
        private void LateUpdate()
        {
            if (remoteProxyMode)
            {
                if (displayedItem != null && visualDatabase != ItemDatabase.Instance && ItemDatabase.Instance != null)
                    RebuildVisual();
                return;
            }
            if (bound != HotbarManager.Instance) Bind();
            if (bound != null && !ReferenceEquals(displayedItem, bound.GetSelectedItem())) Refresh();
            if (displayedItem != null && visualDatabase != ItemDatabase.Instance && ItemDatabase.Instance != null) RebuildVisual();
            if (handSocket == null && autoSocket == null && displayedItem != null && showVisual && renderForLocalPlayer && TryGetSocket() != null) RebuildVisual();
        }

        // Bind exactly once to the existing selection and inventory-change event.
        private void Bind()
        {
            if (remoteProxyMode) return;
            if (bound == HotbarManager.Instance) return;
            if (bound != null) bound.OnSelectedItemChanged -= OnSelectedItemChanged;
            bound = HotbarManager.Instance;
            if (bound != null) bound.OnSelectedItemChanged += OnSelectedItemChanged;
            Refresh();
        }

        /// <summary>
        /// Drives this HeldItemController as a remote multiplayer avatar proxy (world hand visual only, never reads local HotbarManager).
        /// </summary>
        public void SetRemoteHeldItem(int itemId)
        {
            remoteProxyMode = true;
            if (bound != null)
            {
                bound.OnSelectedItemChanged -= OnSelectedItemChanged;
                bound = null;
            }
            SetLocalViewEnabled(false);
            if (remoteItemId == itemId && visualDatabase == ItemDatabase.Instance)
                return;
            remoteItemId = itemId;
            ItemData item = itemId > 0 && ItemDatabase.Instance != null
                ? ItemDatabase.Instance.GetItemById(itemId)
                : null;
            SetSelected(item);
        }

        // Stop observing stale Managers and remove the presentation object.
        private void OnDisable()
        {
            if (bound != null) bound.OnSelectedItemChanged -= OnSelectedItemChanged;
            bound = null; displayedItem = null;
            if (stats != null) stats.SetHeldItem(null);
            ClearVisual();
            ClearWorldVisual();
            visualDatabase = null;
        }

        // Release an automatically created socket; an assigned teammate socket is never destroyed.
        private void OnDestroy() { if (autoSocket != null) Destroy(autoSocket.gameObject); }

        // Consume the manager event without changing inventory amount or selecting another slot.
        private void OnSelectedItemChanged(ItemData item) => SetSelected(item);

        // Read the selection directly, including an empty slot.
        public void Refresh() => SetSelected(bound != null ? bound.GetSelectedItem() : null);

        // Update stat data and render only when the selected item actually changes.
        private void SetSelected(ItemData item)
        {
            if (ReferenceEquals(displayedItem, item)) return;
            displayedItem = item;
            if (stats != null) stats.SetHeldItem(item);
            RebuildVisual();
        }

        // Enable the first-person presentation only for the locally controlled character.
        public void SetLocalViewEnabled(bool enabled)
        {
            if (renderForLocalPlayer == enabled) return;
            renderForLocalPlayer = enabled;
            if (!enabled) ClearVisual();
            else RebuildFirstPersonVisual();
        }

        // Hide or show only the mesh; the held item remains selected when the inventory UI opens.
        public void SetVisualVisible(bool visible)
        {
            showVisual = visible;
            if (visual != null) visual.SetActive(visible);
            else if (visible) RebuildFirstPersonVisual();
        }

        // Prefer an explicitly assigned hand grip; use the player's Camera for a first-person fallback.
        private Transform TryGetSocket()
        {
            if (handSocket != null) return handSocket;
            if (autoSocket != null) return autoSocket;
            Camera playerCamera = firstPersonCamera;
            if (playerCamera == null)
            {
                // Use the main camera when it belongs to this player, not an overlay camera.
                Camera main = Camera.main;
                if (main != null && main.transform.IsChildOf(transform)) playerCamera = main;
                else playerCamera = GetComponentInChildren<Camera>(true);
            }
            if (playerCamera == null) return null;
            var socket = new GameObject("HeldItemSocket"); autoSocket = socket.transform;
            autoSocket.SetParent(playerCamera.transform, false); autoSocket.localPosition = cameraSocketPosition;
            return autoSocket;
        }

        // Build pure render geometry; never instantiate WorldItem logic, physics, pickup, or enemy scripts into the hand.
        private void RebuildVisual()
        {
            visualDatabase = ItemDatabase.Instance;
            RebuildFirstPersonVisual();
            RebuildWorldVisual();
        }

        private void RebuildFirstPersonVisual()
        {
            ClearVisual();
            if (!renderForLocalPlayer || !showVisual || displayedItem == null || ItemDatabase.Instance == null) return;
            int layer = LayerMask.NameToLayer(viewModelLayerName);
            if (layer < 0)
            {
                Debug.LogError($"[HeldItemController] Create Unity layer '{viewModelLayerName}' before enabling the first-person visual.", this);
                return;
            }
            Transform socket = TryGetSocket(); if (socket == null) return;
            if (firstPersonCamera != null && (firstPersonCamera.cullingMask & (1 << layer)) != 0)
                Debug.LogWarning("[HeldItemController] World camera still renders the ViewModel layer. Remove it from the world camera Culling Mask.", this);
            var definition = ItemDatabase.Instance.GetDefinitionById(displayedItem.id);
            if (definition == null) return;
            visual = new GameObject("Held_" + definition.ItemCode); visual.transform.SetParent(socket, false);
            visual.layer = layer;
            var content = new GameObject("Visual"); content.layer = layer; content.transform.SetParent(visual.transform, false);
            Transform source = definition.HeldVisualPrefab != null ? definition.HeldVisualPrefab.transform : definition.WorldPrefab != null ? definition.WorldPrefab.transform : null;
            int copied = source != null ? CopyRenderTree(source, content.transform, true, layer) : 0;
            if (copied == 0 && definition.WorldPrefab != null && source != definition.WorldPrefab.transform)
                copied = CopyRenderTree(definition.WorldPrefab.transform, content.transform, false, layer);
            if (copied == 0)
            {
                Debug.LogWarning("[Held 3D] Missing mesh: " + definition.ItemCode, this);
                ClearVisual(); return;
            }
            bool armor = string.Equals(definition.ItemType, "Armor", StringComparison.OrdinalIgnoreCase);
            bool isWeapon = string.Equals(definition.ItemType, "Weapon", StringComparison.OrdinalIgnoreCase);
            bool isTool = string.Equals(definition.ItemType, "Tool", StringComparison.OrdinalIgnoreCase);
            bool isSword = IsSwordCode(definition.ItemCode);
            float size = armor ? armorCameraSize : isWeapon ? weaponCameraSize : isTool ? toolCameraSize : defaultSize;
            Vector3 offset = isSword ? swordCameraPosition : isWeapon ? weaponCameraPosition : isTool ? toolCameraPosition : Vector3.zero;
            Vector3 euler = GetCategoryEuler(definition.ItemCode);
            foreach (var pose in poses) if (pose.itemCode == definition.ItemCode)
            { size = Mathf.Max(.01f, pose.size); offset = pose.localPosition; euler = pose.localEuler; break; }
            if (isWeapon || isTool) size *= Mathf.Max(0.1f, weaponToolScaleMultiplier);
            if (armor) size = Mathf.Min(size, Mathf.Max(.01f, maxArmorCameraSize));
            lastCameraSize = size;
            if (armor) visual.transform.localRotation = Quaternion.Euler(euler);
            FitSize(content.transform, size, armor || (centerWorldPrefabGeometry && definition.HeldVisualPrefab == null), armor);
            visual.transform.localPosition = offset; visual.transform.localRotation = Quaternion.Euler(euler);
        }

        // One selected item, two independent presentations. The hand bone supplies world animation.
        private void RebuildWorldVisual()
        {
            ClearWorldVisual();
            if (!showWorldModel || displayedItem == null || ItemDatabase.Instance == null) return;
            if (worldHandSocket == null)
            {
                Debug.LogWarning("[HeldItemController] Assign World Hand Socket under the animated right hand.", this);
                return;
            }
            if (worldHandSocket == handSocket || (handSocket != null && worldHandSocket.IsChildOf(handSocket)))
            {
                Debug.LogError("[HeldItemController] World Hand Socket must not be the camera socket.", this);
                return;
            }
            int layer = LayerMask.NameToLayer(worldModelLayerName);
            if (layer < 0 || layer == LayerMask.NameToLayer(viewModelLayerName))
            {
                Debug.LogError("[HeldItemController] Create a separate PlayerHeldItem layer for the world model.", this);
                return;
            }
            var definition = ItemDatabase.Instance.GetDefinitionById(displayedItem.id);
            if (definition == null) return;
            Transform source = definition.HeldVisualPrefab != null ? definition.HeldVisualPrefab.transform :
                definition.WorldPrefab != null ? definition.WorldPrefab.transform : null;
            if (source == null) return; // no new fallback model for Black Shard or other missing assets
            worldVisual = new GameObject("WorldHeld_" + definition.ItemCode);
            worldVisual.layer = layer;
            worldVisual.transform.SetParent(worldHandSocket, false);
            var content = new GameObject("Visual");
            content.layer = layer;
            content.transform.SetParent(worldVisual.transform, false);
            int copied = CopyRenderTree(source, content.transform, true, layer);
            if (copied == 0 && definition.WorldPrefab != null && source != definition.WorldPrefab.transform)
                copied = CopyRenderTree(definition.WorldPrefab.transform, content.transform, false, layer);
            if (copied == 0) { ClearWorldVisual(); return; }
            bool armor = string.Equals(definition.ItemType, "Armor", StringComparison.OrdinalIgnoreCase);
            bool isWeapon = string.Equals(definition.ItemType, "Weapon", StringComparison.OrdinalIgnoreCase);
            bool isTool = string.Equals(definition.ItemType, "Tool", StringComparison.OrdinalIgnoreCase);
            float size = armor ? armorHandSize : isWeapon ? weaponWorldSize : isTool ? toolWorldSize : worldDefaultSize;
            Vector3 offset = worldDefaultOffset;
            Vector3 euler = GetWorldCategoryEuler(definition.ItemCode);
            foreach (var pose in worldPoses)
                if (pose.itemCode == definition.ItemCode)
                {
                    size = Mathf.Max(.01f, pose.size);
                    offset = pose.localPosition;
                    euler = pose.localEuler;
                    break;
                }
            if (isWeapon || isTool) size *= Mathf.Max(0.1f, weaponToolScaleMultiplier);
            // Grip orientation and scale are independent of the camera viewmodel.
            worldVisual.transform.localRotation = Quaternion.Euler(euler);
            if (armor) size = Mathf.Min(size, Mathf.Max(.01f, maxArmorHandSize));
            lastHandSize = size;
            FitSize(content.transform, size, armor || (centerWorldPrefabGeometry && definition.HeldVisualPrefab == null), armor);
            AlignWorldVisualGrip(content.transform, definition.ItemCode, isWeapon, isTool, armor, gripWeaponsAndToolsAtHandle, handleGripRatio);
            worldVisual.transform.localPosition = offset;
            foreach (var renderer in worldVisual.GetComponentsInChildren<MeshRenderer>())
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        private void ClearWorldVisual()
        {
            if (worldVisual != null)
            {
                worldVisual.SetActive(false);
                Destroy(worldVisual);
                worldVisual = null;
            }
        }

        private static bool IsSwordCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return false;
            string lower = code.ToLowerInvariant();
            return lower.Contains("sword") || lower.Contains("blade");
        }

        // Pick a reasonable class pose before applying any exact per-item pose override.
        private Vector3 GetCategoryEuler(string code)
        {
            if (string.IsNullOrEmpty(code)) return defaultEuler;
            code = code.ToLowerInvariant();
            if (code.Contains("pickaxe")) return pickaxeEuler;
            if (code.Contains("axe")) return axeEuler;
            if (code.Contains("sword") || code.Contains("blade")) return swordEuler;
            return defaultEuler;
        }

        private Vector3 GetWorldCategoryEuler(string code)
        {
            if (string.IsNullOrEmpty(code)) return worldDefaultEuler;
            code = code.ToLowerInvariant();
            if (code.Contains("pickaxe")) return worldPickaxeEuler;
            if (code.Contains("axe")) return worldAxeEuler;
            if (code.Contains("sword") || code.Contains("blade")) return worldSwordEuler;
            return worldDefaultEuler;
        }

        // Copy only static meshes and sprites while preserving relative hierarchy and shared materials.
        private int CopyRenderTree(Transform source, Transform target, bool root, int layer)
        {
            if (!source.gameObject.activeSelf) return 0;
            Transform dst = target;
            if (!root)
            {
                var go = new GameObject(source.name); go.layer = layer; dst = go.transform; dst.SetParent(target, false);
                dst.localPosition = source.localPosition; dst.localRotation = source.localRotation; dst.localScale = source.localScale;
            }
            else dst.localScale = source.localScale;
            int count = 0;
            var mf = source.GetComponent<MeshFilter>(); var mr = source.GetComponent<MeshRenderer>();
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name != "Quad" && mf.sharedMesh.name != "Plane" && mr != null && mr.enabled)
            {
                dst.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = dst.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterials = mr.sharedMaterials;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; count++;
            }
            var skinned = source.GetComponent<SkinnedMeshRenderer>();
            if (skinned != null && skinned.enabled && skinned.sharedMesh != null && skinned.sharedMesh.name != "Quad" && skinned.sharedMesh.name != "Plane" && dst.GetComponent<Renderer>() == null)
            {
                dst.gameObject.AddComponent<MeshFilter>().sharedMesh = skinned.sharedMesh;
                dst.gameObject.AddComponent<MeshRenderer>().sharedMaterials = skinned.sharedMaterials;
                count++;
            }
            foreach (Transform child in source) count += CopyRenderTree(child, dst, false, layer);
            return count;
        }

        // Normalize model dimensions and optionally remove world-prefab mesh offsets.
        private void FitSize(Transform content, float desired, bool centerGeometry, bool armor)
        {
            if (armor)
            {
                if (!ArmorGeometry.TryBounds(content, out var b))
                    return;

                float armorLargest = Mathf.Max(
                    b.size.x,
                    Mathf.Max(b.size.y, b.size.z));

                if (armorLargest > .00001f)
                    content.localScale *= desired / armorLargest;

                if (centerGeometry &&
                    ArmorGeometry.TryBounds(content, out b) &&
                    content.parent != null)
                {
                    content.localPosition -=
                        content.parent.InverseTransformVector(
                            b.center - content.parent.position);
                }

                return;
            }
            // Use transform-derived local mesh bounds (never stale Renderer.bounds right after localScale changes).
            if (!ArmorGeometry.TryBounds(content, out Bounds bounds))
            {
                var renderers = content.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) return;
                bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            }
            float largest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (largest > .0001f) content.localScale *= desired / largest;
            if (!centerGeometry) return;
            if (ArmorGeometry.TryBounds(content, out bounds) && content.parent != null)
            {
                content.localPosition -= content.parent.InverseTransformVector(bounds.center - content.parent.position);
            }
        }

        // Place the exact handle/hilt of weapons & tools (or palm center of all other items) directly at WorldHandSocket (0,0,0),
        // regardless of where the source prefab's pivot lies or whether HeldVisualPrefab skipped FitSize centering.
        private static void AlignWorldVisualGrip(Transform content, string itemCode, bool isWeapon, bool isTool, bool armor, bool gripAtHandle, float gripRatio)
        {
            if (content == null || content.parent == null) return;

            if (!armor && gripAtHandle && (isWeapon || isTool))
            {
                var mf = content.GetComponentInChildren<MeshFilter>(true);
                if (mf != null && mf.sharedMesh != null)
                {
                    Mesh mesh = mf.sharedMesh;
                    Bounds mb = mesh.bounds;
                    Vector3 sz = mb.size;
                    int longest = 0;
                    if (sz.y > sz.x && sz.y >= sz.z) longest = 1;
                    else if (sz.z > sz.x && sz.z > sz.y) longest = 2;

                    float majorLen = longest == 0 ? sz.x : (longest == 1 ? sz.y : sz.z);
                    float minorLen = longest == 0 ? Mathf.Max(sz.y, sz.z) : (longest == 1 ? Mathf.Max(sz.x, sz.z) : Mathf.Max(sz.x, sz.y));
                    if (majorLen >= 0.0001f && majorLen >= minorLen * 1.15f)
                    {
                        Vector3 axisLocal = longest == 0 ? Vector3.right : (longest == 1 ? Vector3.up : Vector3.forward);
                        Vector3[] verts = mesh.vertices;
                        float minProj = float.MaxValue, maxProj = float.MinValue;
                        for (int i = 0; i < verts.Length; i++)
                        {
                            float d = Vector3.Dot(verts[i], axisLocal);
                            if (d < minProj) minProj = d;
                            if (d > maxProj) maxProj = d;
                        }
                        float span = Mathf.Max(0.0001f, maxProj - minProj);
                        float minSpread = 0f, maxSpread = 0f;
                        int minCnt = 0, maxCnt = 0;
                        for (int i = 0; i < verts.Length; i++)
                        {
                            float proj = Vector3.Dot(verts[i], axisLocal);
                            float t = (proj - minProj) / span;
                            float perp = (verts[i] - axisLocal * proj).magnitude;
                            if (t < 0.22f) { minSpread += perp; minCnt++; }
                            else if (t > 0.78f) { maxSpread += perp; maxCnt++; }
                        }
                        float avgMin = minCnt > 0 ? minSpread / minCnt : 0f;
                        float avgMax = maxCnt > 0 ? maxSpread / maxCnt : 0f;

                        string lower = string.IsNullOrEmpty(itemCode) ? string.Empty : itemCode.ToLowerInvariant();
                        bool isBow = lower.Contains("bow");
                        bool isSword = IsSwordCode(itemCode);
                        // Swords taper to a narrow tip (wider hilt/guard); axes & pickaxes are narrow at the wooden handle.
                        bool handleAtMin = isSword ? (avgMin >= avgMax) : (avgMin <= avgMax);
                        float effectiveRatio = isBow ? 0.50f : Mathf.Clamp(gripRatio, 0.05f, 0.35f);

                        float gripProj = handleAtMin
                            ? Mathf.Lerp(minProj, maxProj, effectiveRatio)
                            : Mathf.Lerp(maxProj, minProj, effectiveRatio);

                        // Exact grip point in mesh-local space (centered on minor axes, positioned at handle along major axis)
                        Vector3 gripPointMesh = mb.center + axisLocal * (gripProj - Vector3.Dot(mb.center, axisLocal));
                        Vector3 gripWorld = mf.transform.TransformPoint(gripPointMesh);
                        Vector3 gripInParent = content.parent.InverseTransformPoint(gripWorld);
                        content.localPosition -= gripInParent;
                        return;
                    }
                }
            }

            // All other items (food, materials, blocks, armor, etc.): center geometry cleanly in the right hand palm.
            if (ArmorGeometry.TryBounds(content, out Bounds bounds))
            {
                content.localPosition -= content.parent.InverseTransformVector(bounds.center - content.parent.position);
            }
        }

        // Hide immediately before destroying the old geometry at the end of the frame.
        private void ClearVisual()
        {
            if (visual != null) { visual.SetActive(false); Destroy(visual); visual = null; }
        }
    }
}
