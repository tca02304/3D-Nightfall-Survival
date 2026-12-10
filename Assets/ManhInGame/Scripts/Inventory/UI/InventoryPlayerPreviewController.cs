using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Renders the real Player character model (with live equipped armor, stylized eyes/face,
/// dedicated preview lighting, and mouse-tracking head rotation) into Inventory's RawImage.
/// Fully isolated from gameplay camera, PlayerMovement, physics, and world lighting.
/// </summary>
[DisallowMultipleComponent]
public sealed class InventoryPlayerPreviewController : MonoBehaviour
{
    private const int PreviewLayer = 30;
    private static readonly Vector3 StageOrigin = new Vector3(5000f, 4000f, 0f);

    [Header("UI & Render Target")]
    [SerializeField] private RawImage previewRawImage;
    [SerializeField] private RenderTexture targetTexture;
    [SerializeField, Min(128)] private int fallbackTextureSize = 512;

    [Header("Character & Face Assets (Reuse Existing Project Assets)")]
    [SerializeField] private GameObject playerPrefabSource;
    [SerializeField] private Material eyeScleraMaterial;
    [SerializeField] private Material eyePupilMaterial;

    [Header("Camera Framing & Lighting")]
    [SerializeField] private float cameraFov = 32f;
    [SerializeField] private float cameraDistanceMultiplier = 1.55f;
    [SerializeField] private float cameraHeightOffset = 0.05f;
    [SerializeField] private float characterTurnYaw = 180f; // Face toward preview camera

    [Header("Head Mouse Tracking (Preview Only)")]
    [SerializeField] private bool enableHeadMouseTracking = true;
    [SerializeField, Range(5f, 60f)] private float maxHeadYaw = 36f;
    [SerializeField, Range(5f, 35f)] private float maxHeadPitch = 20f;
    [SerializeField, Min(1f)] private float headTrackSpeed = 10f;
    [SerializeField, Range(0f, 1.5f)] private float trackingPaddingMultiplier = 1.25f;

    private GameObject stageRoot;
    private Transform characterRoot;
    private Transform headBone;
    private Quaternion baseHeadLocalRotation;
    private bool hasBaseHeadRotation;
    private Camera previewCamera;
    private PlayerArmorVisuals previewArmorVisuals;
    private RenderTexture ownedRuntimeTexture;
    private float currentYaw;
    private float currentPitch;
    private bool initialized;

    public GameObject StageRoot => stageRoot;
    public Transform HeadBone => headBone;
    public Camera PreviewCamera => previewCamera;
    public PlayerArmorVisuals PreviewArmorVisuals => previewArmorVisuals;
    public float CurrentHeadYaw => currentYaw;
    public float CurrentHeadPitch => currentPitch;
    public bool HasEyesAttached { get; private set; }

    private void Awake()
    {
        ResolveRawImage();
    }

    private void OnEnable()
    {
        ResolveRawImage();
        EnsurePreviewStage();
        SetStageRenderingActive(true);
        currentYaw = 0f;
        currentPitch = 0f;
    }

    private void OnDisable()
    {
        SetStageRenderingActive(false);
    }

    private void OnDestroy()
    {
        if (stageRoot != null)
        {
            if (Application.isPlaying) Destroy(stageRoot);
            else DestroyImmediate(stageRoot);
            stageRoot = null;
        }
        if (ownedRuntimeTexture != null)
        {
            ownedRuntimeTexture.Release();
            if (Application.isPlaying) Destroy(ownedRuntimeTexture);
            else DestroyImmediate(ownedRuntimeTexture);
            ownedRuntimeTexture = null;
        }
    }

    private void ResolveRawImage()
    {
        if (previewRawImage != null) return;
        Transform tf = transform.Find("RawImage");
        if (tf != null) previewRawImage = tf.GetComponent<RawImage>();
        if (previewRawImage == null) previewRawImage = GetComponentInChildren<RawImage>(true);
    }

    public void EnsurePreviewStage()
    {
        if (initialized && stageRoot != null && previewCamera != null) return;

        // Clean up any legacy non-persistent SPLASH dummy stage so nothing conflicts.
        var legacyStage = GameObject.Find("PlayerPreviewContainer");
        if (legacyStage != null && legacyStage != stageRoot)
            legacyStage.SetActive(false);
        var legacyCam = GameObject.Find("InventoryCamera");
        if (legacyCam != null && (previewCamera == null || legacyCam != previewCamera.gameObject))
            legacyCam.SetActive(false);

        if (stageRoot != null)
        {
            if (Application.isPlaying) Destroy(stageRoot);
            else DestroyImmediate(stageRoot);
        }

        stageRoot = new GameObject("InventoryPlayerPreviewStage");
        stageRoot.transform.position = StageOrigin;
        stageRoot.transform.rotation = Quaternion.identity;
        if (Application.isPlaying)
            DontDestroyOnLoad(stageRoot);

        // 1. Build RenderTexture (prefer assigned asset, else crisp 512x512 ARGB32 runtime RT)
        RenderTexture rt = targetTexture;
        if (rt == null && previewRawImage != null && previewRawImage.texture is RenderTexture existingRt)
            rt = existingRt;
        if (rt == null)
        {
            ownedRuntimeTexture = new RenderTexture(fallbackTextureSize, fallbackTextureSize, 24, RenderTextureFormat.ARGB32)
            {
                name = "InventoryPlayerPreviewRT",
                antiAliasing = 4
            };
            ownedRuntimeTexture.Create();
            rt = ownedRuntimeTexture;
        }
        targetTexture = rt;
        if (previewRawImage != null)
        {
            previewRawImage.texture = targetTexture;
            previewRawImage.color = Color.white;
            previewRawImage.enabled = true;
            previewRawImage.gameObject.SetActive(true);
        }

        // 2. Build real Player character visual rig (never touching gameplay Player)
        BuildCharacterRig();

        // 3. Compute accurate visual bounds so camera frames full body cleanly from boots to helmet
        Bounds charBounds = ComputeCharacterBounds();
        float halfH = Mathf.Max(0.45f, charBounds.extents.y);
        float halfW = Mathf.Max(0.35f, charBounds.extents.x);
        float verticalDist = halfH / Mathf.Tan(cameraFov * 0.5f * Mathf.Deg2Rad);
        float dist = Mathf.Max(verticalDist * cameraDistanceMultiplier, halfW * 3.2f);

        // 4. Dedicated Preview Camera (PreviewLayer only, transparent background, no post-processing)
        var camGo = new GameObject("PreviewCamera", typeof(Camera));
        camGo.transform.SetParent(stageRoot.transform, false);
        Vector3 targetPoint = charBounds.center + Vector3.up * cameraHeightOffset;
        camGo.transform.position = targetPoint + new Vector3(0f, 0.08f, -dist);
        camGo.transform.LookAt(targetPoint, Vector3.up);

        previewCamera = camGo.GetComponent<Camera>();
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        previewCamera.cullingMask = 1 << PreviewLayer;
        previewCamera.fieldOfView = cameraFov;
        previewCamera.nearClipPlane = 0.05f;
        previewCamera.farClipPlane = 30f;
        previewCamera.depth = -10f;
        previewCamera.allowHDR = false;
        previewCamera.allowMSAA = true;
        previewCamera.targetTexture = targetTexture;

        var urpCam = camGo.GetComponent<UniversalAdditionalCameraData>();
        if (urpCam == null) urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
        urpCam.renderPostProcessing = false;
        urpCam.renderShadows = false;
        urpCam.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

        // 5. Dedicated Preview-Only Studio Lighting (cullingMask = PreviewLayer only, zero world bleed!)
        CreateStudioLight("PreviewKeyLight", LightType.Directional, new Color(1.0f, 0.97f, 0.92f), 1.45f,
            Quaternion.Euler(24f, -28f, 0f), Vector3.zero, 0f);
        CreateStudioLight("PreviewFillLight", LightType.Directional, new Color(0.76f, 0.85f, 1.0f), 0.72f,
            Quaternion.Euler(-12f, 145f, 0f), Vector3.zero, 0f);

        initialized = true;
    }

    private void BuildCharacterRig()
    {
        GameObject source = playerPrefabSource;
        if (source == null)
        {
            var livePlayer = FindFirstObjectByType<PlayerEquipment>();
            if (livePlayer != null) source = livePlayer.gameObject;
        }

        var rigHolder = new GameObject("PreviewCharacter");
        rigHolder.transform.SetParent(stageRoot.transform, false);
        rigHolder.transform.localPosition = Vector3.zero;
        rigHolder.transform.localRotation = Quaternion.Euler(0f, characterTurnYaw, 0f);
        characterRoot = rigHolder.transform;

        if (source == null)
        {
            Debug.LogWarning("[InventoryPlayerPreview] Missing playerPrefabSource; cannot spawn character model.", this);
            return;
        }

        // Clone ONLY the visual sub-hierarchy (GameObject/newPlayer) from Player.prefab!
        Transform visualSource = source.transform.Find("GameObject");
        if (visualSource == null) visualSource = FindChildRecursive(source.transform, "newPlayer");

        GameObject visualClone;
        if (visualSource != null)
        {
            visualClone = Instantiate(visualSource.gameObject, characterRoot);
            visualClone.name = "CharacterVisual";
            visualClone.transform.localPosition = Vector3.zero;
            visualClone.transform.localRotation = Quaternion.identity;
        }
        else
        {
            visualClone = Instantiate(source, characterRoot);
            visualClone.name = "CharacterVisual";
            visualClone.transform.localPosition = Vector3.zero;
            visualClone.transform.localRotation = Quaternion.identity;
        }

        // Strip ALL gameplay, physics, audio, and UI components from the preview clone.
        StripNonVisualComponents(visualClone);

        // Ensure body & armor SkinnedMeshRenderers render on PreviewLayer with ShadowsOnly turned off.
        foreach (var smr in visualClone.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            smr.updateWhenOffscreen = true;
            smr.forceRenderingOff = false;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smr.receiveShadows = false;
        }
        foreach (var mr in visualClone.GetComponentsInChildren<MeshRenderer>(true))
        {
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // Attach Animator from source Player so the character stands in an idle pose (not T-pose).
        Animator sourceAnim = source.GetComponent<Animator>();
        if (sourceAnim != null && sourceAnim.runtimeAnimatorController != null)
        {
            Animator anim = rigHolder.GetComponent<Animator>();
            if (anim == null) anim = rigHolder.AddComponent<Animator>();
            anim.runtimeAnimatorController = sourceAnim.runtimeAnimatorController;
            anim.avatar = sourceAnim.avatar;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.updateMode = AnimatorUpdateMode.UnscaledTime;
        }

        // Attach PlayerArmorVisuals syncing live with the player's PlayerEquipment!
        previewArmorVisuals = rigHolder.GetComponent<PlayerArmorVisuals>();
        if (previewArmorVisuals == null) previewArmorVisuals = rigHolder.AddComponent<PlayerArmorVisuals>();
        CopyArmorVisualConfig(source.GetComponentInChildren<PlayerArmorVisuals>(true), previewArmorVisuals);

        // Locate Head bone and attach stylized eyes reusing existing project materials.
        headBone = FindChildRecursive(visualClone.transform, "Head");
        AttachStylizedEyes();

        // Put ENTIRE preview character hierarchy on PreviewLayer (30).
        SetLayerRecursive(rigHolder, PreviewLayer);

        // Force an initial bounds & animation update so transforms are accurate immediately.
        var animator = rigHolder.GetComponent<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null)
            animator.Update(0.01f);

        if (headBone != null)
        {
            baseHeadLocalRotation = headBone.localRotation;
            hasBaseHeadRotation = true;
        }
    }

    private void AttachStylizedEyes()
    {
        HasEyesAttached = false;
        if (headBone == null || characterRoot == null) return;

        // Determine head visual center & size in characterRoot space from Cube/Helmet bounds or Head->Head_end bone length.
        Transform headEnd = FindChildRecursive(headBone, "Head_end");
        Vector3 headBaseWorld = headBone.position;
        Vector3 headTopWorld = headEnd != null ? headEnd.position : headBaseWorld + characterRoot.up * 0.48f;
        float headHeight = Mathf.Clamp(Vector3.Distance(headBaseWorld, headTopWorld), 0.25f, 0.75f);

        // Measure actual front face depth along characterRoot.forward around the head height.
        float eyeHeightOffset = headHeight * 0.56f;
        float eyeForwardOffset = headHeight * 0.42f;
        float eyeHalfSpacing = headHeight * 0.22f;
        float eyeRadius = headHeight * 0.22f;

        Vector3 faceCenterWorld = headBaseWorld + characterRoot.up * eyeHeightOffset + characterRoot.forward * eyeForwardOffset;
        Vector3 leftEyeWorld = faceCenterWorld - characterRoot.right * eyeHalfSpacing;
        Vector3 rightEyeWorld = faceCenterWorld + characterRoot.right * eyeHalfSpacing;

        Material scleraMat = eyeScleraMaterial;
        if (scleraMat == null)
        {
            scleraMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            scleraMat.color = new Color(0.96f, 0.97f, 1.0f, 1f);
        }

        Material pupilMat = eyePupilMaterial;
        if (pupilMat == null)
        {
            pupilMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            pupilMat.color = new Color(0.06f, 0.06f, 0.08f, 1f);
        }

        CreateEye("PreviewEye_L", leftEyeWorld, eyeRadius, scleraMat, pupilMat);
        CreateEye("PreviewEye_R", rightEyeWorld, eyeRadius, scleraMat, pupilMat);
        HasEyesAttached = true;
    }

    private void CreateEye(string eyeName, Vector3 worldPos, float diameter, Material scleraMat, Material pupilMat)
    {
        var eyeGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        eyeGo.name = eyeName;
        var col = eyeGo.GetComponent<Collider>();
        if (col != null)
        {
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
        }

        eyeGo.transform.position = worldPos;
        eyeGo.transform.rotation = characterRoot.rotation;
        eyeGo.transform.SetParent(headBone, true);
        // Slightly flattened sphere so eyes hug the stylized face cleanly.
        Vector3 lossy = headBone.lossyScale;
        float invX = Mathf.Abs(lossy.x) > 0.001f ? 1f / Mathf.Abs(lossy.x) : 1f;
        float invY = Mathf.Abs(lossy.y) > 0.001f ? 1f / Mathf.Abs(lossy.y) : 1f;
        float invZ = Mathf.Abs(lossy.z) > 0.001f ? 1f / Mathf.Abs(lossy.z) : 1f;
        eyeGo.transform.localScale = new Vector3(diameter * invX, diameter * invY, diameter * 0.72f * invZ);

        var mr = eyeGo.GetComponent<MeshRenderer>();
        mr.sharedMaterial = scleraMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        // Pupil positioned cleanly on the front surface of the sclera.
        var pupilGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        pupilGo.name = "Pupil";
        var pCol = pupilGo.GetComponent<Collider>();
        if (pCol != null)
        {
            if (Application.isPlaying) Destroy(pCol);
            else DestroyImmediate(pCol);
        }
        pupilGo.transform.SetParent(eyeGo.transform, false);
        pupilGo.transform.localPosition = new Vector3(0f, 0f, 0.36f);
        pupilGo.transform.localScale = new Vector3(0.48f, 0.48f, 0.42f);
        var pmr = pupilGo.GetComponent<MeshRenderer>();
        pmr.sharedMaterial = pupilMat;
        pmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pmr.receiveShadows = false;
    }

    private static void CopyArmorVisualConfig(PlayerArmorVisuals src, PlayerArmorVisuals dst)
    {
        if (dst == null) return;
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var useLocalField = typeof(PlayerArmorVisuals).GetField("useLocalPlayerEquipment", flags);
        if (useLocalField != null) useLocalField.SetValue(dst, true);
        var matchLayerField = typeof(PlayerArmorVisuals).GetField("matchBodyRenderLayer", flags);
        if (matchLayerField != null) matchLayerField.SetValue(dst, false);

        if (src != null)
        {
            var overridesField = typeof(PlayerArmorVisuals).GetField("overrides", flags);
            if (overridesField != null)
                overridesField.SetValue(dst, overridesField.GetValue(src));
        }
    }

    private Bounds ComputeCharacterBounds()
    {
        Bounds bounds = new Bounds(StageOrigin + Vector3.up * 0.9f, new Vector3(0.9f, 1.8f, 0.7f));
        if (characterRoot == null) return bounds;

        bool hasAny = false;
        foreach (var r in characterRoot.GetComponentsInChildren<Renderer>(false))
        {
            if (r == null || !r.enabled) continue;
            if (!hasAny) { bounds = r.bounds; hasAny = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return bounds;
    }

    private void CreateStudioLight(string lightName, LightType type, Color color, float intensity, Quaternion rot, Vector3 localPos, float range)
    {
        var go = new GameObject(lightName, typeof(Light));
        go.layer = PreviewLayer;
        go.transform.SetParent(stageRoot.transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = rot;
        var l = go.GetComponent<Light>();
        l.type = type;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        l.cullingMask = 1 << PreviewLayer;
    }

    private void SetStageRenderingActive(bool active)
    {
        if (stageRoot != null && stageRoot.activeSelf != active)
            stageRoot.SetActive(active);
        if (previewCamera != null)
            previewCamera.enabled = active;
    }

    private void LateUpdate()
    {
        if (!initialized || stageRoot == null || !stageRoot.activeInHierarchy) return;

        // Re-ensure PreviewLayer in case PlayerArmorVisuals activated a newly equipped armor piece.
        if (characterRoot != null)
            EnsurePreviewLayerOnActiveRenderers();

        if (!enableHeadMouseTracking || headBone == null || previewRawImage == null)
            return;

        UpdateHeadTracking(GetPointerScreenPosition(), Time.unscaledDeltaTime);
    }

    /// <summary>
    /// Rotates ONLY the preview model's head toward the given screen-space mouse position.
    /// Exposed publicly for deterministic automated verification.
    /// </summary>
    public void UpdateHeadTracking(Vector2 screenPosition, float deltaTime)
    {
        if (headBone == null || previewRawImage == null || characterRoot == null) return;

        float targetYaw = 0f;
        float targetPitch = 0f;

        RectTransform rect = previewRawImage.rectTransform;
        Canvas rootCanvas = previewRawImage.canvas != null ? previewRawImage.canvas.rootCanvas : null;
        Camera uiCam = (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? rootCanvas.worldCamera
            : null;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPosition, uiCam, out Vector2 localPt))
        {
            float halfW = Mathf.Max(1f, rect.rect.width * 0.5f);
            float halfH = Mathf.Max(1f, rect.rect.height * 0.5f);
            float nx = (localPt.x - rect.rect.center.x) / halfW;
            float ny = (localPt.y - rect.rect.center.y) / halfH;

            if (Mathf.Abs(nx) <= trackingPaddingMultiplier && Mathf.Abs(ny) <= trackingPaddingMultiplier)
            {
                nx = Mathf.Clamp(nx, -1f, 1f);
                ny = Mathf.Clamp(ny, -1f, 1f);
                // Character faces -Z toward PreviewCamera:
                // Screen Right (+nx) -> rotate head toward +X -> negative rotation around +Y.
                // Screen Up (+ny) -> tilt head up -> positive rotation around +X.
                targetYaw = -nx * maxHeadYaw;
                targetPitch = ny * maxHeadPitch;
            }
        }

        float t = deltaTime <= 0f ? 1f : 1f - Mathf.Exp(-headTrackSpeed * deltaTime);
        currentYaw = Mathf.Lerp(currentYaw, targetYaw, t);
        currentPitch = Mathf.Lerp(currentPitch, targetPitch, t);

        if (hasBaseHeadRotation)
            headBone.localRotation = baseHeadLocalRotation;

        Quaternion worldDelta = Quaternion.AngleAxis(currentYaw, Vector3.up) *
                                Quaternion.AngleAxis(currentPitch, Vector3.right);
        headBone.rotation = worldDelta * headBone.rotation;
    }

    private void EnsurePreviewLayerOnActiveRenderers()
    {
        foreach (var r in characterRoot.GetComponentsInChildren<Renderer>(false))
        {
            if (r.gameObject.layer != PreviewLayer)
                r.gameObject.layer = PreviewLayer;
        }
    }

    private static Vector2 GetPointerScreenPosition()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
            return Mouse.current.position.ReadValue();
#endif
        return Input.mousePosition;
    }

    private static void StripNonVisualComponents(GameObject root)
    {
        foreach (var col in root.GetComponentsInChildren<Collider>(true))
        {
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
        }
        foreach (var rb in root.GetComponentsInChildren<Rigidbody>(true))
        {
            if (Application.isPlaying) Destroy(rb);
            else DestroyImmediate(rb);
        }
        foreach (var audio in root.GetComponentsInChildren<AudioSource>(true))
        {
            if (Application.isPlaying) Destroy(audio);
            else DestroyImmediate(audio);
        }
        foreach (var cam in root.GetComponentsInChildren<Camera>(true))
        {
            if (Application.isPlaying) Destroy(cam);
            else DestroyImmediate(cam);
        }
        foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null) continue;
            if (Application.isPlaying) Destroy(mb);
            else DestroyImmediate(mb);
        }
    }

    private static Transform FindChildRecursive(Transform parent, string targetName)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (string.Equals(child.name, targetName, StringComparison.OrdinalIgnoreCase))
                return child;
            Transform nested = FindChildRecursive(child, targetName);
            if (nested != null) return nested;
        }
        return null;
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        if (go == null) return;
        go.layer = layer;
        foreach (Transform child in go.transform)
            SetLayerRecursive(child.gameObject, layer);
    }
}
