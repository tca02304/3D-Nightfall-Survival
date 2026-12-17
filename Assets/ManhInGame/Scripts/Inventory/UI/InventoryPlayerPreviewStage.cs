using Nightfall.Multiplayer;
using Nightfall.Stats;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Offscreen 3D studio preview for the Inventory panel (above "INVENTORY").
/// Renders the real Player.prefab 3D character into a 4x MSAA RenderTexture with:
/// - Real-time Player color sync (PlayerColorCustomization)
/// - Real-time Equipped Armor sync (Helmet, Torso, Pants, Boots via PlayerArmorVisuals)
/// - Gentle smooth idle sway rotation (no mouse drag needed)
/// - Zero GPU cost when InventoryPanel is closed (stage & camera disable automatically).
/// </summary>
[DisallowMultipleComponent]
public sealed class InventoryPlayerPreviewStage : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private RawImage targetRawImage;

    [Header("Render Quality (4x MSAA)")]
    [SerializeField, Range(256, 1024)] private int renderWidth = 512;
    [SerializeField, Range(256, 1024)] private int renderHeight = 560;
    [SerializeField] private int msaaSamples = 4;
    [SerializeField] private Color studioBackgroundColor = new Color(0f, 0f, 0f, 0f);

    [Header("Showcase Sway")]
    [SerializeField, Range(0f, 45f)] private float swayAmplitudeDegrees = 18f;
    [SerializeField, Range(0f, 2f)] private float swaySpeed = 0.75f;
    [SerializeField] private float baseYawDegrees = -12f;

    private GameObject stageRoot;
    private Camera previewCamera;
    private RenderTexture renderTexture;
    private Transform turntable;
    private GameObject characterGo;
    private PlayerArmorVisuals armorVisuals;
    private PlayerEquipment cachedEquipment;

    private int lastColorIndex = -1;
    private readonly int[] lastArmorIds = { -1, -1, -1, -1 };
    private float swayPhase;
    private bool built;

    public bool IsBuilt => built && stageRoot != null;
    public RenderTexture PreviewRenderTexture => renderTexture;
    public RawImage TargetRawImage => targetRawImage;

    public Camera PreviewCamera => previewCamera;
    public GameObject CharacterInstance => characterGo;

    public void Configure(GameObject prefab, RawImage rawImage)
    {
        if (prefab != null) playerPrefab = prefab;
        if (rawImage != null) targetRawImage = rawImage;
    }

    public void BindOwner(PlayerEquipment localEquipment)
    {
        cachedEquipment = localEquipment;
    }

    private void OnEnable()
    {
        EnsureBuilt();
        if (stageRoot != null) stageRoot.SetActive(true);
        if (targetRawImage != null && renderTexture != null)
        {
            targetRawImage.texture = renderTexture;
            targetRawImage.color = Color.white;
            targetRawImage.enabled = true;
        }
        SyncPlayerAppearance(force: true);
    }

    private void OnDisable()
    {
        if (stageRoot != null) stageRoot.SetActive(false);
    }

    private void LateUpdate()
    {
        if (!built || stageRoot == null || !stageRoot.activeSelf) return;

        SyncPlayerAppearance(force: false);

        if (turntable != null)
        {
            swayPhase += Time.unscaledDeltaTime * swaySpeed;
            float yaw = baseYawDegrees + Mathf.Sin(swayPhase) * swayAmplitudeDegrees;
            turntable.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }

    public void EnsureBuilt()
    {
        if (built && stageRoot != null) return;

        if (targetRawImage == null)
        {
            Transform rawTf = transform.Find("RawImage");
            if (rawTf != null) targetRawImage = rawTf.GetComponent<RawImage>();
            if (targetRawImage == null) targetRawImage = GetComponentInChildren<RawImage>(true);
        }

        if (playerPrefab == null && NightfallMultiplayerManager.Instance != null)
            playerPrefab = NightfallMultiplayerManager.Instance.PlayerPrefab;

        stageRoot = new GameObject("NightfallInventory3DStage");
        stageRoot.transform.position = new Vector3(140f, -520f, 0f);
        stageRoot.hideFlags = HideFlags.DontSave;

        int safeMsaa = Mathf.Max(1, msaaSamples);
        if (safeMsaa != 1 && safeMsaa != 2 && safeMsaa != 4 && safeMsaa != 8) safeMsaa = 4;

        renderTexture = new RenderTexture(renderWidth, renderHeight, 24, RenderTextureFormat.ARGB32)
        {
            name = "InventoryPlayerPreviewRT",
            antiAliasing = safeMsaa,
            filterMode = FilterMode.Bilinear,
            useMipMap = false,
            autoGenerateMips = false
        };
        renderTexture.Create();

        var turnGo = new GameObject("Turntable");
        turnGo.transform.SetParent(stageRoot.transform, false);
        turnGo.transform.localPosition = Vector3.zero;
        turnGo.transform.localRotation = Quaternion.Euler(0f, baseYawDegrees, 0f);
        turntable = turnGo.transform;

        if (playerPrefab != null)
        {
            // Search for NewPlayerVisual first (replaced visual), falling back to legacy newPlayer
            Transform srcVisual = FindChildRecursive(playerPrefab.transform, "NewPlayerVisual")
                                  ?? FindChildRecursive(playerPrefab.transform, "newPlayer")
                                  ?? playerPrefab.transform;
            characterGo = Instantiate(srcVisual.gameObject, turntable);
            characterGo.name = "InventoryPreviewCharacter";
            characterGo.transform.localPosition = Vector3.zero;
            characterGo.transform.localRotation = Quaternion.identity;
            characterGo.transform.localScale = Vector3.one;

            StripNonVisualComponents(characterGo);
            SetLayerRecursive(characterGo, 0);

            // Ensure body mesh renders visibly (never ShadowsOnly)
            foreach (var smr in characterGo.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null) continue;
                smr.shadowCastingMode = ShadowCastingMode.On;
                smr.forceRenderingOff = false;
                smr.updateWhenOffscreen = true;
            }

            HideUnassignedArmorMeshes(characterGo);
            EnsurePreviewEyes(characterGo, playerPrefab);

            // Attach PlayerArmorVisuals on preview clone to mirror equipped Helmet/Torso/Pants/Boots cleanly
            armorVisuals = characterGo.AddComponent<PlayerArmorVisuals>();

            var anim = characterGo.GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                anim.enabled = true;
                anim.updateMode = AnimatorUpdateMode.UnscaledTime;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.Rebind();
                anim.Update(0f);
            }
        }

        // Studio camera framed cleanly for full-body portrait
        var camGo = new GameObject("InventoryPreviewCamera", typeof(Camera));
        camGo.transform.SetParent(stageRoot.transform, false);
        previewCamera = camGo.GetComponent<Camera>();
        previewCamera.targetTexture = renderTexture;
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = studioBackgroundColor;
        previewCamera.fieldOfView = 28f;
        previewCamera.nearClipPlane = 0.1f;
        previewCamera.farClipPlane = 16f;
        previewCamera.allowMSAA = true;
        previewCamera.allowHDR = false;
        previewCamera.cullingMask = 1 << 0;
        previewCamera.depth = -22;

        // Strong self-contained 3-point local studio lights so character is always bright & crisp (even at midnight!)
        CreatePointLight(stageRoot.transform, "KeyLight", new Vector3(1.6f, 2.2f, 2.8f), new Color(1.0f, 0.97f, 0.92f), 15.0f, 12f);
        CreatePointLight(stageRoot.transform, "FillLight", new Vector3(-1.8f, 1.4f, 2.4f), new Color(0.86f, 0.92f, 1.0f), 8.5f, 11f);
        CreatePointLight(stageRoot.transform, "RimLight", new Vector3(-1.4f, 2.2f, -2.2f), new Color(0.65f, 0.85f, 1.0f), 7.5f, 10f);

        FrameCameraToCharacter();

        if (targetRawImage != null)
        {
            targetRawImage.texture = renderTexture;
            targetRawImage.color = Color.white;
            targetRawImage.raycastTarget = false;
        }

        built = true;
        SyncPlayerAppearance(force: true);
    }

    public void SyncPlayerAppearance(bool force)
    {
        if (characterGo == null) return;

        int colorIdx = NightfallMultiplayerManager.Instance != null
            ? NightfallMultiplayerManager.Instance.LocalColorIndex
            : PlayerColorCustomization.GetSavedColorIndex();

        if (force || colorIdx != lastColorIndex)
        {
            lastColorIndex = colorIdx;
            PlayerColorCustomization.ApplyColorToCharacter(characterGo, colorIdx);
        }

        if (cachedEquipment == null || !Nightfall.Multiplayer.NetworkPlayerAuthorityBridge.IsObjectLocalAuthority(cachedEquipment))
        {
            cachedEquipment = Nightfall.Multiplayer.NetworkPlayerAuthorityBridge.ResolveLocalPlayerComponent<PlayerEquipment>(this);
        }

        int h = cachedEquipment != null ? cachedEquipment.GetId(ArmorSlot.Helmet) : 0;
        int t = cachedEquipment != null ? cachedEquipment.GetId(ArmorSlot.Torso) : 0;
        int p = cachedEquipment != null ? cachedEquipment.GetId(ArmorSlot.Pants) : 0;
        int b = cachedEquipment != null ? cachedEquipment.GetId(ArmorSlot.Boots) : 0;

        if (force || h != lastArmorIds[0] || t != lastArmorIds[1] || p != lastArmorIds[2] || b != lastArmorIds[3])
        {
            lastArmorIds[0] = h;
            lastArmorIds[1] = t;
            lastArmorIds[2] = p;
            lastArmorIds[3] = b;
            if (armorVisuals != null)
            {
                armorVisuals.SetRemoteEquipmentIds(h, t, p, b);
            }
            SetLayerRecursive(characterGo, 0);
        }
    }

    private void FrameCameraToCharacter()
    {
        if (previewCamera == null) return;

        // Sync transforms before measuring world-space bounds so camera framing is always exact
        Physics.SyncTransforms();

        Bounds b = new Bounds(turntable.position + new Vector3(0f, 1.0f, 0f), new Vector3(1.0f, 2.0f, 0.8f));
        if (characterGo != null)
        {
            // Prefer main body SkinnedMeshRenderer ("Cube") so small eye spheres never dictate camera framing!
            SkinnedMeshRenderer bodySmr = null;
            foreach (var smr in characterGo.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr != null && smr.enabled && smr.gameObject.activeInHierarchy && smr.name == "Cube")
                {
                    bodySmr = smr;
                    break;
                }
            }

            bool hasBounds = false;
            if (bodySmr != null && bodySmr.bounds.size.sqrMagnitude > 0.01f)
            {
                b = bodySmr.bounds;
                hasBounds = true;
            }
            else
            {
                foreach (var r in characterGo.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    Bounds rb = r.bounds;
                    if (rb.size.sqrMagnitude < 0.001f) continue;
                    if (!hasBounds) { b = rb; hasBounds = true; }
                    else b.Encapsulate(rb);
                }
            }

            if (hasBounds)
            {
                float minLocalY = b.min.y - stageRoot.transform.position.y;
                characterGo.transform.position -= new Vector3(0f, minLocalY, 0f);
                b.center -= new Vector3(0f, minLocalY, 0f);
            }
        }

        float height = Mathf.Max(1.6f, b.size.y);
        float halfFovRad = previewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float dist = (height * 0.58f) / Mathf.Max(0.1f, Mathf.Tan(halfFovRad));

        Vector3 lookTarget = new Vector3(b.center.x, stageRoot.transform.position.y + height * 0.50f, b.center.z);
        Vector3 camPos = lookTarget + new Vector3(0f, height * 0.03f, dist);
        previewCamera.farClipPlane = Mathf.Max(24f, dist * 3.0f);
        previewCamera.transform.position = camPos;
        previewCamera.transform.LookAt(lookTarget, Vector3.up);

        // Scale studio light positions/ranges proportionally to character height so full body is brightly lit
        Transform key = stageRoot.transform.Find("KeyLight");
        if (key != null) { key.localPosition = new Vector3(height * 0.85f, height * 1.05f, dist * 0.72f); var l = key.GetComponent<Light>(); if (l) { l.range = Mathf.Max(12f, dist * 2.5f); l.intensity = Mathf.Max(15f, dist * 4.0f); } }
        Transform fill = stageRoot.transform.Find("FillLight");
        if (fill != null) { fill.localPosition = new Vector3(-height * 0.90f, height * 0.65f, dist * 0.65f); var l = fill.GetComponent<Light>(); if (l) { l.range = Mathf.Max(11f, dist * 2.4f); l.intensity = Mathf.Max(8.5f, dist * 2.2f); } }
        Transform rim = stageRoot.transform.Find("RimLight");
        if (rim != null) { rim.localPosition = new Vector3(-height * 0.70f, height * 1.05f, -dist * 0.55f); var l = rim.GetComponent<Light>(); if (l) { l.range = Mathf.Max(10f, dist * 2.2f); l.intensity = Mathf.Max(7.5f, dist * 2.0f); } }
    }

    private static void EnsurePreviewEyes(GameObject charGo, GameObject srcPrefab)
    {
        Transform head = FindChildRecursive(charGo.transform, "Head");
        if (head == null) return;

        Transform existingL = head.Find(PlayerEyesVisual.LeftEyeName);
        Transform existingR = head.Find(PlayerEyesVisual.RightEyeName);
        if (existingL != null && existingR != null)
        {
            SetLayerRecursive(existingL.gameObject, 0);
            SetLayerRecursive(existingR.gameObject, 0);
            return;
        }

        if (PlayerEyesVisual.TryFindNativeVisualEyes(head, out Transform nativeL, out Transform nativeR))
        {
            SetLayerRecursive(nativeL.gameObject, 0);
            SetLayerRecursive(nativeR.gameObject, 0);
            return;
        }

        Material sclera = null;
        Material pupil = null;
        var srcEyes = srcPrefab != null ? srcPrefab.GetComponent<PlayerEyesVisual>() : null;
        if (srcEyes != null)
        {
            sclera = srcEyes.ScleraMaterial;
            pupil = srcEyes.PupilMaterial;
        }

        PlayerEyesVisual.BuildEyesOnHead(
            head,
            charGo.transform,
            sclera,
            pupil,
            0.54f, 0.41f, 0.21f, 0.21f, 0.65f,
            false,
            out GameObject left,
            out GameObject right);

        if (left != null) SetLayerRecursive(left, 0);
        if (right != null) SetLayerRecursive(right, 0);
    }

    private static void StripNonVisualComponents(GameObject root)
    {
        for (int pass = 0; pass < 6; pass++)
        {
            var mbs = root.GetComponentsInChildren<MonoBehaviour>(true);
            if (mbs.Length == 0) break;
            int before = mbs.Length;
            for (int i = mbs.Length - 1; i >= 0; i--)
            {
                if (mbs[i] != null) DestroyImmediate(mbs[i]);
            }
            if (root.GetComponentsInChildren<MonoBehaviour>(true).Length >= before) break;
        }
        foreach (var col in root.GetComponentsInChildren<Collider>(true)) DestroyImmediate(col);
        foreach (var rb in root.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
        foreach (var src in root.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(src);
        foreach (var cam in root.GetComponentsInChildren<Camera>(true)) DestroyImmediate(cam);
        foreach (var al in root.GetComponentsInChildren<AudioListener>(true)) DestroyImmediate(al);
    }

    private static void HideUnassignedArmorMeshes(GameObject root)
    {
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr == null) continue;
            var mats = smr.sharedMaterials;
            bool hasAny = false;
            if (mats != null)
            {
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null) { hasAny = true; break; }
            }
            if (!hasAny) smr.enabled = false;
        }
    }

    private static void CreatePointLight(Transform parent, string name, Vector3 localPos, Color color, float intensity, float range)
    {
        var go = new GameObject(name, typeof(Light));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var l = go.GetComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        l.cullingMask = 1 << 0;
    }

    private static Transform FindChildRecursive(Transform parent, string name)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform c = parent.GetChild(i);
            if (c.name == name) return c;
            Transform nested = FindChildRecursive(c, name);
            if (nested != null) return nested;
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

    private static void SafeDestroy(Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }

    private void OnDestroy()
    {
        DisposeStage();
    }

    public void DisposeStage()
    {
        if (previewCamera != null)
            previewCamera.targetTexture = null;
        if (targetRawImage != null && targetRawImage.texture == renderTexture)
            targetRawImage.texture = null;
        if (renderTexture != null)
        {
            renderTexture.Release();
            SafeDestroy(renderTexture);
            renderTexture = null;
        }
        if (stageRoot != null)
        {
            SafeDestroy(stageRoot);
            stageRoot = null;
        }
        built = false;
    }
}
