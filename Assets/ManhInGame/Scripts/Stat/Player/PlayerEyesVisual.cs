using UnityEngine;

namespace Nightfall.Stats
{
    /// <summary>
    /// Attaches and maintains properly aligned stylized eyes on the character's Head bone.
    /// Places eyes cleanly on the front surface of the head mesh (never floating or clipping into the helmet),
    /// and matches the body renderer's layer on the world player so the local FPS camera never sees its own eyes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerEyesVisual : MonoBehaviour
    {
        public const string LeftEyeName = "PlayerEye_L";
        public const string RightEyeName = "PlayerEye_R";

        [Header("Materials")]
        [SerializeField] private Material scleraMaterial;
        [SerializeField] private Material pupilMaterial;

        [Header("Calibration (Relative to Head Bone Height)")]
        [SerializeField, Range(0.25f, 0.85f)] private float eyeHeightRatio = 0.54f;
        [SerializeField, Range(0.20f, 0.70f)] private float eyeForwardRatio = 0.41f;
        [SerializeField, Range(0.10f, 0.35f)] private float eyeHalfSpacingRatio = 0.21f;
        [SerializeField, Range(0.10f, 0.35f)] private float eyeDiameterRatio = 0.21f;
        [SerializeField, Range(0.35f, 1.0f)] private float eyeDepthFlatten = 0.65f;

        [Header("Layer Sync")]
        [SerializeField] private SkinnedMeshRenderer bodyRenderer;
        [SerializeField] private bool matchBodyLayer = true;
        [SerializeField] private bool castShadows = false;

        private Transform headBone;
        private GameObject leftEye;
        private GameObject rightEye;

        public bool HasEyesAttached => leftEye != null && rightEye != null;
        public Transform HeadBone => headBone;
        public Material ScleraMaterial => scleraMaterial;
        public Material PupilMaterial => pupilMaterial;

        private void Awake()
        {
            EnsureEyes();
        }

        private void OnEnable()
        {
            EnsureEyes();
            SyncLayer();
        }

        private void LateUpdate()
        {
            if (matchBodyLayer)
                SyncLayer();
        }

        public void ConfigureMaterials(Material sclera, Material pupil)
        {
            if (sclera != null) scleraMaterial = sclera;
            if (pupil != null) pupilMaterial = pupil;
            ApplyMaterials();
        }

        public void SetMatchBodyLayer(bool match)
        {
            matchBodyLayer = match;
            if (matchBodyLayer) SyncLayer();
        }

        public void SetLayerImmediate(int layer)
        {
            if (leftEye != null) SetLayerRecursive(leftEye, layer);
            if (rightEye != null) SetLayerRecursive(rightEye, layer);
        }

        public bool EnsureEyes()
        {
            if (bodyRenderer == null)
                bodyRenderer = FindBodyRenderer(transform);

            if (headBone == null)
                headBone = FindChildRecursive(transform, "Head");

            if (headBone == null)
                return false;

            Transform existingL = headBone.Find(LeftEyeName) ?? headBone.Find("PreviewEye_L");
            Transform existingR = headBone.Find(RightEyeName) ?? headBone.Find("PreviewEye_R");
            if (existingL != null && existingR != null)
            {
                leftEye = existingL.gameObject;
                rightEye = existingR.gameObject;
                ApplyMaterials();
                SyncLayer();
                return true;
            }

            if (TryFindNativeVisualEyes(headBone, out Transform nativeL, out Transform nativeR))
            {
                leftEye = nativeL.gameObject;
                rightEye = nativeR.gameObject;
                SyncLayer();
                return true;
            }

            // Clean up any partial eye state before rebuilding cleanly.
            RemoveExistingEyes(headBone);

            Transform referenceRoot = ResolveCharacterRoot();
            BuildEyesOnHead(
                headBone,
                referenceRoot,
                scleraMaterial,
                pupilMaterial,
                eyeHeightRatio,
                eyeForwardRatio,
                eyeHalfSpacingRatio,
                eyeDiameterRatio,
                eyeDepthFlatten,
                castShadows,
                out leftEye,
                out rightEye);

            SyncLayer();
            return HasEyesAttached;
        }

        /// <summary>
        /// Finds the native eye meshes imported with NewPlayerVisual.prefab ("Eye" and "Eye (1)")
        /// without modifying their materials or spawning duplicate spheres on top of them.
        /// </summary>
        public static bool TryFindNativeVisualEyes(Transform head, out Transform left, out Transform right)
        {
            left = null;
            right = null;
            if (head == null) return false;

            Transform first = null;
            Transform second = null;
            for (int i = 0; i < head.childCount; i++)
            {
                Transform c = head.GetChild(i);
                if (c.name == "Eye" || c.name.StartsWith("Eye (", System.StringComparison.OrdinalIgnoreCase))
                {
                    if (first == null) first = c;
                    else if (second == null) { second = c; break; }
                }
            }
            if (first == null || second == null) return false;

            if (first.localPosition.x <= second.localPosition.x)
            {
                left = first;
                right = second;
            }
            else
            {
                left = second;
                right = first;
            }
            return true;
        }

        public static void BuildEyesOnHead(
            Transform head,
            Transform characterForwardRef,
            Material scleraMat,
            Material pupilMat,
            float heightRatio,
            float forwardRatio,
            float halfSpacingRatio,
            float diameterRatio,
            float depthFlatten,
            bool castShadows,
            out GameObject createdLeft,
            out GameObject createdRight)
        {
            createdLeft = null;
            createdRight = null;
            if (head == null || characterForwardRef == null) return;

            Transform headEnd = FindChildRecursive(head, "Head_end");
            Vector3 headBaseWorld = head.position;
            Vector3 upDir = characterForwardRef.up;
            Vector3 fwdDir = characterForwardRef.forward;
            Vector3 rightDir = characterForwardRef.right;

            Vector3 headTopWorld = headEnd != null ? headEnd.position : headBaseWorld + upDir * 0.48f;
            float headHeight = Mathf.Clamp(Vector3.Distance(headBaseWorld, headTopWorld), 0.25f, 0.75f);

            // If Head_end points roughly along character up, use the actual head axis for vertical placement.
            Vector3 headAxis = headTopWorld - headBaseWorld;
            if (headAxis.sqrMagnitude > 0.0001f && Vector3.Dot(headAxis.normalized, upDir) > 0.5f)
                upDir = headAxis.normalized;

            Vector3 eyeUp = upDir * (headHeight * heightRatio);
            Vector3 eyeFwd = fwdDir * (headHeight * forwardRatio);
            Vector3 eyeHalfSpan = rightDir * (headHeight * halfSpacingRatio);
            float eyeDiameter = headHeight * diameterRatio;

            Vector3 faceCenterWorld = headBaseWorld + eyeUp + eyeFwd;
            Vector3 leftWorld = faceCenterWorld - eyeHalfSpan;
            Vector3 rightWorld = faceCenterWorld + eyeHalfSpan;

            Material resolvedSclera = ResolveSclera(scleraMat);
            Material resolvedPupil = ResolvePupil(pupilMat);
            Quaternion faceRotation = Quaternion.LookRotation(fwdDir, upDir);

            createdLeft = CreateSingleEye(LeftEyeName, head, leftWorld, faceRotation, eyeDiameter, depthFlatten, resolvedSclera, resolvedPupil, castShadows);
            createdRight = CreateSingleEye(RightEyeName, head, rightWorld, faceRotation, eyeDiameter, depthFlatten, resolvedSclera, resolvedPupil, castShadows);
        }

        private static GameObject CreateSingleEye(
            string eyeName,
            Transform head,
            Vector3 worldPos,
            Quaternion worldRot,
            float diameter,
            float depthFlatten,
            Material scleraMat,
            Material pupilMat,
            bool castShadows)
        {
            var eyeGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eyeGo.name = eyeName;
            StripCollider(eyeGo);

            eyeGo.transform.position = worldPos;
            eyeGo.transform.rotation = worldRot;
            eyeGo.transform.SetParent(head, true);

            Vector3 lossy = head.lossyScale;
            float invX = Mathf.Abs(lossy.x) > 0.001f ? 1f / Mathf.Abs(lossy.x) : 1f;
            float invY = Mathf.Abs(lossy.y) > 0.001f ? 1f / Mathf.Abs(lossy.y) : 1f;
            float invZ = Mathf.Abs(lossy.z) > 0.001f ? 1f / Mathf.Abs(lossy.z) : 1f;
            eyeGo.transform.localScale = new Vector3(
                diameter * invX,
                diameter * invY,
                diameter * depthFlatten * invZ);

            var mr = eyeGo.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = scleraMat;
                mr.shadowCastingMode = castShadows
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            var pupilGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pupilGo.name = "Pupil";
            StripCollider(pupilGo);
            pupilGo.transform.SetParent(eyeGo.transform, false);
            pupilGo.transform.localPosition = new Vector3(0f, 0f, 0.36f);
            pupilGo.transform.localScale = new Vector3(0.48f, 0.48f, 0.42f);

            var pmr = pupilGo.GetComponent<MeshRenderer>();
            if (pmr != null)
            {
                pmr.sharedMaterial = pupilMat;
                pmr.shadowCastingMode = castShadows
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                pmr.receiveShadows = false;
            }

            return eyeGo;
        }

        private Transform ResolveCharacterRoot()
        {
            if (bodyRenderer != null && bodyRenderer.transform.parent != null)
                return bodyRenderer.transform.parent;
            return transform;
        }

        private void SyncLayer()
        {
            if (!matchBodyLayer || bodyRenderer == null) return;
            int targetLayer = bodyRenderer.gameObject.layer;
            if (leftEye != null && leftEye.layer != targetLayer)
                SetLayerRecursive(leftEye, targetLayer);
            if (rightEye != null && rightEye.layer != targetLayer)
                SetLayerRecursive(rightEye, targetLayer);
        }

        private void ApplyMaterials()
        {
            if (leftEye == null && rightEye == null) return;
            Material sclera = ResolveSclera(scleraMaterial);
            Material pupil = ResolvePupil(pupilMaterial);
            ApplyMaterialsToEye(leftEye, sclera, pupil);
            ApplyMaterialsToEye(rightEye, sclera, pupil);
        }

        private static void ApplyMaterialsToEye(GameObject eye, Material sclera, Material pupil)
        {
            if (eye == null) return;
            var mr = eye.GetComponent<MeshRenderer>();
            if (mr != null && sclera != null) mr.sharedMaterial = sclera;
            Transform pupilTf = eye.transform.Find("Pupil");
            if (pupilTf != null)
            {
                var pmr = pupilTf.GetComponent<MeshRenderer>();
                if (pmr != null && pupil != null) pmr.sharedMaterial = pupil;
            }
        }

        private static Material ResolveSclera(Material provided)
        {
            if (provided != null) return provided;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            mat.color = new Color(0.96f, 0.97f, 1.0f, 1f);
            return mat;
        }

        private static Material ResolvePupil(Material provided)
        {
            if (provided != null) return provided;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            mat.color = new Color(0.06f, 0.06f, 0.08f, 1f);
            return mat;
        }

        private static void RemoveExistingEyes(Transform head)
        {
            string[] names = { LeftEyeName, RightEyeName, "PreviewEye_L", "PreviewEye_R" };
            foreach (string n in names)
            {
                Transform t = head.Find(n);
                if (t == null) continue;
                if (Application.isPlaying) Destroy(t.gameObject);
                else DestroyImmediate(t.gameObject);
            }
        }

        private static void StripCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col == null) return;
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
        }

        private static SkinnedMeshRenderer FindBodyRenderer(Transform root)
        {
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.name == "Cube") return smr;
            return null;
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent == null) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (c.name == targetName) return c;
                Transform found = FindChildRecursive(c, targetName);
                if (found != null) return found;
            }
            return null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            foreach (Transform c in go.transform)
                SetLayerRecursive(c.gameObject, layer);
        }
    }
}
