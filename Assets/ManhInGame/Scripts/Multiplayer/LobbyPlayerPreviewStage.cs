using System.Collections.Generic;
using Nightfall.Stats;
using UnityEngine;
using UnityEngine.UI;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Full-screen shared 3D Multiplayer Lobby Stage (4 standing spots in a horizontal row, Party Animals style).
    /// Renders all 4 players standing naturally facing forward on a warm Nightfall Survival cabin/camp stage via ONE high-res
    /// 4x MSAA RenderTexture camera, with live PlayerColorCustomization (synced via Photon Fusion),
    /// and exact screen-space head projection for overhead names & golden Ready checkmarks.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyPlayerPreviewStage : MonoBehaviour
    {
        public const int MaxSlots = 4;

        [Header("Player Visual Source")]
        [SerializeField] private GameObject playerPrefab;
        [Tooltip("Optional override. When empty, the Animator Controller of the Player prefab root is reused (Generic rig, Avatar = None).")]
        [SerializeField] private RuntimeAnimatorController lobbyAnimatorController;

        [Header("Shared 3D Stage Render Quality")]
        [SerializeField, Range(640, 2560)] private int renderWidth = 1600;
        [SerializeField, Range(360, 1440)] private int renderHeight = 900;
        [SerializeField] private int msaaSamples = 4;
        [SerializeField] private Color studioBackgroundColor = new Color(0.11f, 0.12f, 0.16f, 1f);

        private sealed class SlotRig
        {
            public bool active;
            public int colorIndex = -1;
            public Transform spotRoot;
            public Transform turntable;
            public GameObject characterGo;
            public Renderer padGlowRenderer;
            public float characterHeight = 2.0f;
        }

        private GameObject stageRoot;
        private Camera stageCamera;
        private RenderTexture stageRenderTexture;
        private RawImage stageRawImage;
        private readonly SlotRig[] slots = new SlotRig[MaxSlots];
        private readonly List<Material> runtimeMaterials = new List<Material>();
        private float stageCharHeight = 2.0f;
        private bool built;

        private static readonly int PlayerIdleStateHash = Animator.StringToHash("Player_Idle");
        private static readonly int IdleStateHash = Animator.StringToHash("Idle");
        private static readonly int LocomotionStateHash = Animator.StringToHash("Locomotion");

        public bool IsBuilt => built && stageRoot != null && stageCamera != null;
        public bool HasPlayerPrefab => playerPrefab != null;
        public int ActiveRenderWidth => renderWidth;
        public int ActiveRenderHeight => renderHeight;
        public int ActiveMsaaSamples => msaaSamples;
        public Camera StageCamera => stageCamera;
        public RenderTexture StageRenderTexture => stageRenderTexture;

        public void SetPlayerPrefab(GameObject prefab)
        {
            if (prefab != null) playerPrefab = prefab;
        }

        public void BindStageTarget(RawImage rawImage)
        {
            stageRawImage = rawImage;
            if (stageRawImage != null)
            {
                stageRawImage.color = Color.white;
                stageRawImage.raycastTarget = false;
                if (stageRenderTexture != null)
                    stageRawImage.texture = stageRenderTexture;
            }
        }

        // Kept for compatibility if any legacy caller binds per-slot RawImage
        public void BindSlotTarget(int index, RawImage rawImage)
        {
            if (index == 0 && stageRawImage == null && rawImage != null)
                BindStageTarget(rawImage);
        }

        public void EnsureBuilt()
        {
            if (built && stageRoot != null) return;

            if (playerPrefab == null && NightfallMultiplayerManager.Instance != null)
                playerPrefab = NightfallMultiplayerManager.Instance.PlayerPrefab;

            stageRoot = new GameObject("NightfallLobby3DStage");
            stageRoot.transform.position = new Vector3(0f, -520f, 0f);
            stageRoot.hideFlags = HideFlags.DontSave;

            int safeMsaa = Mathf.Max(1, msaaSamples);
            if (safeMsaa != 1 && safeMsaa != 2 && safeMsaa != 4 && safeMsaa != 8) safeMsaa = 4;

            stageRenderTexture = new RenderTexture(renderWidth, renderHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "NightfallLobbyStageRT",
                antiAliasing = safeMsaa,
                filterMode = FilterMode.Bilinear,
                useMipMap = false,
                autoGenerateMips = false
            };
            stageRenderTexture.Create();

            // 1. Build 4 character rigs first so we know exact real-world character height for proportional staging
            for (int i = 0; i < MaxSlots; i++)
            {
                EnsureSlotEntry(i);
                BuildCharacterSlot(i);
            }

            // 2. Position the 4 standing spots cleanly left-to-right, all facing straight forward (yaw = 0)
            float h = Mathf.Max(1.6f, stageCharHeight);
            float spacing = h * 0.78f;
            float[] xFactors = { 1.5f, 0.5f, -0.5f, -1.5f };

            for (int i = 0; i < MaxSlots; i++)
            {
                SlotRig s = slots[i];
                if (s.spotRoot != null)
                    s.spotRoot.localPosition = new Vector3(xFactors[i] * spacing, 0f, 0f);
                if (s.turntable != null)
                    s.turntable.localRotation = Quaternion.identity;
            }

            // 3. Build warm Nightfall Survival 3D cabin/camp backdrop & lighting scaled cleanly to character height
            BuildSurvivalCabinBackdrop(h, spacing, xFactors);
            BuildStageCameraAndLights(h);

            if (stageRawImage != null)
            {
                stageRawImage.texture = stageRenderTexture;
                stageRawImage.color = Color.white;
                stageRawImage.enabled = true;
            }

            built = true;
        }

        public void SetSlotState(int index, bool occupied, int colorIndex)
        {
            if (index < 0 || index >= MaxSlots) return;
            EnsureBuilt();

            SlotRig s = slots[index];
            s.active = occupied;

            bool becameActive = s.characterGo != null && !s.characterGo.activeSelf && occupied;
            if (s.characterGo != null && s.characterGo.activeSelf != occupied)
                s.characterGo.SetActive(occupied);

            if (occupied && s.characterGo != null)
            {
                var anim = s.characterGo.GetComponentInChildren<Animator>(true);
                if (anim != null && anim.runtimeAnimatorController != null && becameActive)
                {
                    ForcePlayLobbyIdleState(anim, index);
                }
            }

            int clamped = PlayerColorCustomization.ClampIndex(colorIndex);
            if (occupied && s.characterGo != null)
            {
                if (s.colorIndex != clamped)
                {
                    s.colorIndex = clamped;
                    PlayerColorCustomization.ApplyColorToCharacter(s.characterGo, clamped);
                }
            }
            else if (!occupied)
            {
                s.colorIndex = -1;
            }

            if (s.padGlowRenderer != null)
            {
                Color padColor = occupied
                    ? Color.Lerp(PlayerColorCustomization.GetColor(clamped), new Color(1f, 0.88f, 0.55f, 1f), 0.35f)
                    : new Color(0.24f, 0.21f, 0.19f, 1f);
                ApplyColorToRenderer(s.padGlowRenderer, padColor, occupied ? 0.35f : 0f);
            }
        }

        public bool TryGetSlotHeadViewportPoint(int index, out Vector2 viewportPos)
        {
            viewportPos = new Vector2(0.18f + index * 0.213f, 0.72f);
            if (!IsBuilt || index < 0 || index >= MaxSlots || slots[index] == null || slots[index].spotRoot == null)
                return false;

            SlotRig s = slots[index];
            float h = Mathf.Max(1.6f, s.characterHeight);
            Vector3 worldTop = s.spotRoot.position + new Vector3(0f, h * 1.13f, 0f);
            Vector3 vp = stageCamera.WorldToViewportPoint(worldTop);
            if (vp.z <= 0.01f) return false;

            viewportPos = new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y));
            return true;
        }

        public int GetSlotColorIndex(int index)
        {
            if (index < 0 || index >= MaxSlots || slots[index] == null) return -1;
            return slots[index].colorIndex;
        }

        public bool IsSlotActive(int index)
        {
            return index >= 0 && index < MaxSlots && slots[index] != null && slots[index].active;
        }

        public GameObject GetSlotCharacter(int index)
        {
            return (index >= 0 && index < MaxSlots && slots[index] != null) ? slots[index].characterGo : null;
        }

        public void AddUserYaw(int index, float deltaYaw)
        {
            // Intentionally disabled: lobby characters stand naturally facing straight forward.
        }

        public void ResetUserYaw(int index)
        {
            if (index < 0 || index >= MaxSlots || slots[index] == null || slots[index].turntable == null) return;
            slots[index].turntable.localRotation = Quaternion.identity;
        }

        public RenderTexture GetSlotRenderTexture(int index) => stageRenderTexture;

        public bool HasSlotHeadAndEyes(int index)
        {
            if (index < 0 || index >= MaxSlots || slots[index] == null || slots[index].characterGo == null)
                return false;
            Transform head = FindChildRecursive(slots[index].characterGo.transform, "Head");
            if (head == null) return false;
            for (int i = 0; i < head.childCount; i++)
            {
                Transform c = head.GetChild(i);
                if (c != null && c.name.IndexOf("Eye", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return head.Find(PlayerEyesVisual.LeftEyeName) != null;
        }

        public void RenderStageNow()
        {
            if (IsBuilt && stageCamera != null)
                stageCamera.Render();
        }

        private void EnsureSlotEntry(int index)
        {
            if (slots[index] == null)
                slots[index] = new SlotRig();
        }

        private void BuildCharacterSlot(int index)
        {
            SlotRig s = slots[index];

            var spotGo = new GameObject($"LobbySpot_{index}");
            spotGo.transform.SetParent(stageRoot.transform, false);
            spotGo.transform.localPosition = Vector3.zero;
            s.spotRoot = spotGo.transform;

            var turnGo = new GameObject("Turntable");
            turnGo.transform.SetParent(s.spotRoot, false);
            turnGo.transform.localPosition = Vector3.zero;
            turnGo.transform.localRotation = Quaternion.identity;
            s.turntable = turnGo.transform;

            if (playerPrefab != null)
            {
                Transform srcVisual = FindChildRecursive(playerPrefab.transform, "NewPlayerVisual")
                                      ?? FindChildRecursive(playerPrefab.transform, "newPlayer")
                                      ?? playerPrefab.transform;

                // Mirror the Player.prefab hierarchy (Animator root -> "GameObject" -> "NewPlayerVisual" -> Armature)
                // so the Generic clips (paths "GameObject/NewPlayerVisual/Armature/...") bind identically in the Lobby.
                s.characterGo = new GameObject($"LobbyCharacter_{index}");
                s.characterGo.transform.SetParent(s.turntable, false);
                s.characterGo.transform.localPosition = Vector3.zero;
                s.characterGo.transform.localRotation = Quaternion.identity;
                s.characterGo.transform.localScale = Vector3.one;

                var pathHolder = new GameObject("GameObject");
                pathHolder.transform.SetParent(s.characterGo.transform, false);
                Transform srcHolder = playerPrefab.transform.Find("GameObject");
                pathHolder.transform.localScale = srcHolder != null ? srcHolder.localScale : Vector3.one;

                GameObject visual = Instantiate(srcVisual.gameObject, pathHolder.transform);
                visual.name = "NewPlayerVisual";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;

                // Any Animator copied with the visual would fight the holder Animator; only the holder animates.
                foreach (var stray in visual.GetComponentsInChildren<Animator>(true))
                    DestroyImmediate(stray);

                StripNonVisualComponents(s.characterGo);
                SetLayerRecursive(s.characterGo, 0);
                HideUnassignedArmorMeshes(s.characterGo);
                EnsurePreviewEyes(s.characterGo, playerPrefab);

                var anim = ConfigureLobbyAnimator(s.characterGo, playerPrefab, index);
                if (anim != null)
                {
                    anim.enabled = true;
                    anim.avatar = null; // Generic rig: Avatar MUST be None
                    anim.applyRootMotion = false;
                    anim.updateMode = AnimatorUpdateMode.UnscaledTime;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    anim.Rebind();
                    ForcePlayLobbyIdleState(anim, index);
                }

                // Ground character cleanly at y = 0 using actual main body ("Cube") SkinnedMeshRenderer bounds
                Physics.SyncTransforms();
                if (TryGetBodyBounds(s.characterGo, out Bounds bodyBounds))
                {
                    float minLocalY = bodyBounds.min.y - stageRoot.transform.position.y;
                    s.characterGo.transform.position -= new Vector3(0f, minLocalY, 0f);
                    s.characterHeight = Mathf.Max(1.6f, bodyBounds.size.y);
                    if (index == 0) stageCharHeight = s.characterHeight;
                }

                s.characterGo.SetActive(false);
            }
        }

        private void BuildSurvivalCabinBackdrop(float h, float spacing, float[] xFactors)
        {
            var envRoot = new GameObject("CabinBackdrop").transform;
            envRoot.SetParent(stageRoot.transform, false);

            Material matFloorWood = CreateStageMaterial("LobbyFloorWood", new Color(0.36f, 0.27f, 0.19f, 1f), 0.18f);
            Material matFloorTrim = CreateStageMaterial("LobbyFloorTrim", new Color(0.24f, 0.17f, 0.12f, 1f), 0.15f);
            Material matBackWall = CreateStageMaterial("LobbyBackWall", new Color(0.20f, 0.22f, 0.26f, 1f), 0.12f);
            Material matWainscot = CreateStageMaterial("LobbyWainscot", new Color(0.26f, 0.20f, 0.16f, 1f), 0.16f);
            Material matBeamWood = CreateStageMaterial("LobbyBeamWood", new Color(0.22f, 0.15f, 0.10f, 1f), 0.14f);
            Material matLockerSteel = CreateStageMaterial("LobbyLockerSteel", new Color(0.30f, 0.37f, 0.44f, 1f), 0.36f);
            Material matLockerTrim = CreateStageMaterial("LobbyLockerTrim", new Color(0.22f, 0.27f, 0.33f, 1f), 0.32f);
            Material matCrateWood = CreateStageMaterial("LobbyCrateWood", new Color(0.42f, 0.29f, 0.18f, 1f), 0.18f);
            Material matMetalDark = CreateStageMaterial("LobbyMetalDark", new Color(0.16f, 0.17f, 0.20f, 1f), 0.45f);
            Material matLanternGlow = CreateStageMaterial("LobbyLanternGlow", new Color(1.0f, 0.78f, 0.36f, 1f), 0.6f, emission: new Color(1.0f, 0.68f, 0.22f) * 2.2f);
            Material matPadBase = CreateStageMaterial("LobbyPadBase", new Color(0.23f, 0.18f, 0.14f, 1f), 0.22f);

            float stageW = h * 7.8f;
            float wallZ = -h * 0.95f;

            // Main warm wooden lodge floor
            CreateStageBox(envRoot, "FloorMain", new Vector3(0f, -h * 0.06f, h * 0.6f), new Vector3(stageW, h * 0.12f, h * 4.2f), matFloorWood);
            // Subtle floor plank accent strips
            for (int p = -2; p <= 2; p++)
            {
                CreateStageBox(envRoot, $"FloorPlankStrip_{p}", new Vector3(0f, 0.002f, p * h * 0.52f), new Vector3(stageW, h * 0.008f, h * 0.025f), matFloorTrim);
            }

            // Back cabin wall + warm lower wood wainscot + top timber cornice
            CreateStageBox(envRoot, "BackWall", new Vector3(0f, h * 1.15f, wallZ), new Vector3(stageW, h * 2.6f, h * 0.14f), matBackWall);
            CreateStageBox(envRoot, "WallWainscot", new Vector3(0f, h * 0.34f, wallZ + h * 0.06f), new Vector3(stageW, h * 0.68f, h * 0.06f), matWainscot);
            CreateStageBox(envRoot, "WallTopBeam", new Vector3(0f, h * 1.62f, wallZ + h * 0.10f), new Vector3(stageW, h * 0.14f, h * 0.18f), matBeamWood);

            // Vertical structural timber beams
            float[] beamXs = { -h * 2.75f, -h * 1.38f, 0f, h * 1.38f, h * 2.75f };
            for (int i = 0; i < beamXs.Length; i++)
            {
                CreateStageBox(envRoot, $"TimberPillar_{i}", new Vector3(beamXs[i], h * 0.85f, wallZ + h * 0.10f), new Vector3(h * 0.13f, h * 1.75f, h * 0.16f), matBeamWood);
            }

            // 4 Survival Gear Lockers behind the 4 standing spots (warm nod to Ảnh 3's locker wall!)
            for (int i = 0; i < MaxSlots; i++)
            {
                float lx = xFactors[i] * spacing;
                CreateStageBox(envRoot, $"GearLocker_{i}", new Vector3(lx, h * 0.64f, wallZ + h * 0.24f), new Vector3(h * 0.60f, h * 1.28f, h * 0.26f), matLockerSteel);
                CreateStageBox(envRoot, $"GearLockerDoor_{i}", new Vector3(lx, h * 0.64f, wallZ + h * 0.38f), new Vector3(h * 0.50f, h * 1.12f, h * 0.03f), matLockerTrim);
                CreateStageBox(envRoot, $"GearLockerVent_{i}", new Vector3(lx, h * 1.04f, wallZ + h * 0.40f), new Vector3(h * 0.30f, h * 0.08f, h * 0.02f), matMetalDark);
                CreateStageBox(envRoot, $"GearLockerHandle_{i}", new Vector3(lx + h * 0.17f, h * 0.64f, wallZ + h * 0.41f), new Vector3(h * 0.03f, h * 0.12f, h * 0.03f), matMetalDark);
            }

            // Cozy survival camp props on left & right wings (wooden crates + warm camp lanterns)
            CreateStageBox(envRoot, "LeftCrateBottom", new Vector3(-h * 2.28f, h * 0.22f, wallZ + h * 0.45f), new Vector3(h * 0.46f, h * 0.44f, h * 0.46f), matCrateWood);
            CreateStageBox(envRoot, "LeftCrateTop", new Vector3(-h * 2.22f, h * 0.58f, wallZ + h * 0.40f), new Vector3(h * 0.32f, h * 0.28f, h * 0.32f), matFloorTrim);
            CreateStageBox(envRoot, "RightCrateBottom", new Vector3(h * 2.28f, h * 0.24f, wallZ + h * 0.44f), new Vector3(h * 0.48f, h * 0.48f, h * 0.48f), matCrateWood);
            CreateStageBox(envRoot, "RightSupplyBox", new Vector3(h * 2.18f, h * 0.60f, wallZ + h * 0.38f), new Vector3(h * 0.34f, h * 0.24f, h * 0.30f), matLockerSteel);

            // Two warm hanging camp lanterns on the left & right pillars
            float[] lanternXs = { -h * 1.92f, h * 1.92f };
            for (int i = 0; i < lanternXs.Length; i++)
            {
                float x = lanternXs[i];
                CreateStageBox(envRoot, $"LanternBracket_{i}", new Vector3(x, h * 1.28f, wallZ + h * 0.26f), new Vector3(h * 0.05f, h * 0.05f, h * 0.30f), matMetalDark);
                CreateStageBox(envRoot, $"LanternCap_{i}", new Vector3(x, h * 1.22f, wallZ + h * 0.38f), new Vector3(h * 0.14f, h * 0.05f, h * 0.14f), matMetalDark);
                CreateStageBox(envRoot, $"LanternGlass_{i}", new Vector3(x, h * 1.11f, wallZ + h * 0.38f), new Vector3(h * 0.11f, h * 0.17f, h * 0.11f), matLanternGlow);
                CreateStageBox(envRoot, $"LanternBase_{i}", new Vector3(x, h * 1.00f, wallZ + h * 0.38f), new Vector3(h * 0.14f, h * 0.04f, h * 0.14f), matMetalDark);
            }

            // 4 Circular standing pads on the wooden floor under each player
            for (int i = 0; i < MaxSlots; i++)
            {
                float px = xFactors[i] * spacing;
                CreateStageCylinder(envRoot, $"StandPadBase_{i}", new Vector3(px, 0.005f, 0f), new Vector3(h * 0.56f, h * 0.014f, h * 0.56f), matPadBase);

                Material padRingMat = CreateStageMaterial($"LobbyPadGlow_{i}", new Color(0.24f, 0.21f, 0.19f, 1f), 0.35f);
                GameObject ring = CreateStageCylinder(envRoot, $"StandPadRing_{i}", new Vector3(px, 0.013f, 0f), new Vector3(h * 0.48f, h * 0.009f, h * 0.48f), padRingMat);
                slots[i].padGlowRenderer = ring.GetComponent<Renderer>();
            }
        }

        private void BuildStageCameraAndLights(float h)
        {
            var camGo = new GameObject("LobbyStageCamera", typeof(Camera));
            camGo.transform.SetParent(stageRoot.transform, false);
            stageCamera = camGo.GetComponent<Camera>();
            stageCamera.targetTexture = stageRenderTexture;
            stageCamera.clearFlags = CameraClearFlags.SolidColor;
            stageCamera.backgroundColor = studioBackgroundColor;
            stageCamera.fieldOfView = 34f;
            stageCamera.nearClipPlane = 0.1f;
            stageCamera.farClipPlane = Mathf.Max(32f, h * 12f);
            stageCamera.allowMSAA = true;
            stageCamera.allowHDR = false;
            stageCamera.cullingMask = 1 << 0; // Default layer only
            stageCamera.depth = -20;

            // Wide composition matching Ảnh 3: 4 characters centered slightly above middle, leaving clean floor below for color row & READY button
            Vector3 lookTarget = new Vector3(0f, h * 0.43f, 0f);
            Vector3 camPos = new Vector3(0f, h * 0.58f, h * 3.85f);
            stageCamera.transform.localPosition = camPos;
            stageCamera.transform.LookAt(stageRoot.transform.TransformPoint(lookTarget), Vector3.up);

            // Warm balanced studio/cabin lighting (scaled cleanly to character height, isolated at y = -520)
            float lightRange = Mathf.Max(16f, h * 6.5f);
            float intensityScale = Mathf.Max(1f, (h * h) * 0.35f);

            CreateStagePointLight("WarmKeyLight", new Vector3(h * 1.4f, h * 1.95f, h * 2.55f), new Color(1.0f, 0.94f, 0.85f), 22f * intensityScale, lightRange);
            CreateStagePointLight("SoftFillLight", new Vector3(-h * 1.65f, h * 1.55f, h * 2.40f), new Color(0.84f, 0.90f, 1.0f), 14f * intensityScale, lightRange);
            CreateStagePointLight("BackRimLight", new Vector3(0f, h * 1.75f, -h * 0.35f), new Color(0.70f, 0.84f, 1.0f), 9f * intensityScale, lightRange * 0.85f);
            CreateStagePointLight("LanternLightL", new Vector3(-h * 1.92f, h * 1.12f, -h * 0.45f), new Color(1.0f, 0.72f, 0.34f), 8f * intensityScale, lightRange * 0.55f);
            CreateStagePointLight("LanternLightR", new Vector3(h * 1.92f, h * 1.12f, -h * 0.45f), new Color(1.0f, 0.72f, 0.34f), 8f * intensityScale, lightRange * 0.55f);
        }

        private void CreateStagePointLight(string name, Vector3 localPos, Color color, float intensity, float range)
        {
            var go = new GameObject(name, typeof(Light));
            go.transform.SetParent(stageRoot.transform, false);
            go.transform.localPosition = localPos;
            var l = go.GetComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            l.cullingMask = 1 << 0;
        }

        private Material CreateStageMaterial(string name, Color albedo, float smoothness, Color? emission = null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                            ?? Shader.Find("Standard")
                            ?? Shader.Find("Sprites/Default");
            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", albedo);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", albedo);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            runtimeMaterials.Add(mat);
            return mat;
        }

        private static GameObject CreateStageBox(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var col = go.GetComponent<Collider>();
            if (col != null) DestroyImmediate(col);
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return go;
        }

        private static GameObject CreateStageCylinder(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var col = go.GetComponent<Collider>();
            if (col != null) DestroyImmediate(col);
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return go;
        }

        private static void ApplyColorToRenderer(Renderer r, Color color, float emissionStrength)
        {
            if (r == null) return;
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", color);
            mpb.SetColor("_Color", color);
            if (emissionStrength > 0f)
                mpb.SetColor("_EmissionColor", color * emissionStrength);
            r.SetPropertyBlock(mpb);
        }

        private Animator ConfigureLobbyAnimator(GameObject characterGo, GameObject sourcePrefab, int slotIndex)
        {
            if (characterGo == null) return null;

            Animator srcAnim = sourcePrefab != null
                ? (sourcePrefab.GetComponent<Animator>() ?? sourcePrefab.GetComponentInChildren<Animator>(true))
                : null;

            Animator anim = characterGo.GetComponent<Animator>();
            if (anim == null)
                anim = characterGo.AddComponent<Animator>();

            RuntimeAnimatorController targetCtrl = lobbyAnimatorController != null
                ? lobbyAnimatorController
                : (srcAnim != null ? srcAnim.runtimeAnimatorController : anim.runtimeAnimatorController);

            // Generic rig: Avatar must stay None so clips drive the real bone localRotations without retargeting.
            anim.avatar = null;
            if (targetCtrl != null)
                anim.runtimeAnimatorController = targetCtrl;

            return anim;
        }

        private static void ForcePlayLobbyIdleState(Animator anim, int slotIndex)
        {
            if (anim == null || anim.runtimeAnimatorController == null) return;

            anim.avatar = null; // Generic Rig: Avatar = None
            anim.speed = 1f;
            for (int layer = 1; layer < anim.layerCount; layer++)
                anim.SetLayerWeight(layer, 0f);

            ApplyIdleAnimatorParameters(anim);

            float phase = (slotIndex * 0.23f) % 1f;
            if (anim.HasState(0, PlayerIdleStateHash))
                anim.Play(PlayerIdleStateHash, 0, phase);
            else if (anim.HasState(0, IdleStateHash))
                anim.Play(IdleStateHash, 0, phase);
            else if (anim.HasState(0, LocomotionStateHash))
                anim.Play(LocomotionStateHash, 0, phase);

            anim.Update(0.03f);
        }

        private static void ApplyIdleAnimatorParameters(Animator anim)
        {
            if (anim == null || anim.runtimeAnimatorController == null) return;
            foreach (var p in anim.parameters)
            {
                if (p.name == "Speed" && p.type == AnimatorControllerParameterType.Float)
                    anim.SetFloat(p.nameHash, 0f);
                else if (p.name == "Grounded" && p.type == AnimatorControllerParameterType.Bool)
                    anim.SetBool(p.nameHash, true);
                else if (p.name == "Jumping" && p.type == AnimatorControllerParameterType.Bool)
                    anim.SetBool(p.nameHash, false);
                else if (p.name == "Eating" && p.type == AnimatorControllerParameterType.Bool)
                    anim.SetBool(p.nameHash, false);
                else if (p.name == "Charging" && p.type == AnimatorControllerParameterType.Bool)
                    anim.SetBool(p.nameHash, false);
                else if (p.name == "AnimationSpeed" && p.type == AnimatorControllerParameterType.Float)
                    anim.SetFloat(p.nameHash, 1f);
            }
        }

        private static bool TryGetBodyBounds(GameObject characterGo, out Bounds bounds)
        {
            bounds = default;
            if (characterGo == null) return false;

            foreach (var smr in characterGo.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr != null && smr.enabled && smr.name == "Cube" && smr.bounds.size.sqrMagnitude > 0.01f)
                {
                    bounds = smr.bounds;
                    return true;
                }
            }

            bool has = false;
            foreach (var r in characterGo.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled) continue;
                if (r.bounds.size.sqrMagnitude < 0.001f) continue;
                if (!has) { bounds = r.bounds; has = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return has;
        }

        private static void EnsurePreviewEyes(GameObject characterGo, GameObject sourcePrefab)
        {
            Transform head = FindChildRecursive(characterGo.transform, "Head");
            if (head == null) return;

            // If the model already has built-in eye meshes (e.g., NewPlayerVisual.prefab), keep ALL of them on layer 0.
            bool foundNativeEye = false;
            for (int i = 0; i < head.childCount; i++)
            {
                Transform child = head.GetChild(i);
                if (child != null && child.name.IndexOf("Eye", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    SetLayerRecursive(child.gameObject, 0);
                    foundNativeEye = true;
                }
            }
            if (foundNativeEye) return;

            Transform existingL = head.Find(PlayerEyesVisual.LeftEyeName);
            Transform existingR = head.Find(PlayerEyesVisual.RightEyeName);
            if (existingL != null && existingR != null)
            {
                SetLayerRecursive(existingL.gameObject, 0);
                SetLayerRecursive(existingR.gameObject, 0);
                return;
            }

            Material sclera = null;
            Material pupil = null;
            var srcEyes = sourcePrefab != null ? sourcePrefab.GetComponent<PlayerEyesVisual>() : null;
            if (srcEyes != null)
            {
                sclera = srcEyes.ScleraMaterial;
                pupil = srcEyes.PupilMaterial;
            }

            PlayerEyesVisual.BuildEyesOnHead(
                head,
                characterGo.transform,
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
                    if (mbs[i] != null)
                        DestroyImmediate(mbs[i]);
                }
                if (root.GetComponentsInChildren<MonoBehaviour>(true).Length >= before)
                    break;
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
                string n = smr.name;
                bool isArmor = n.IndexOf("Helmet", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                               n.IndexOf("Torso", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                               n.IndexOf("Chest", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                               n.IndexOf("Pants", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                               n.IndexOf("Leg", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                               n.IndexOf("Boot", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (isArmor)
                    smr.gameObject.SetActive(false);
            }
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            if (string.Equals(root.name, targetName, System.StringComparison.OrdinalIgnoreCase))
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        private void OnEnable()
        {
            if (stageRoot != null)
                stageRoot.SetActive(true);
            if (stageCamera != null)
                stageCamera.enabled = true;

            for (int i = 0; i < MaxSlots; i++)
            {
                if (slots[i] != null && slots[i].active && slots[i].characterGo != null && slots[i].characterGo.activeInHierarchy)
                {
                    var anim = slots[i].characterGo.GetComponentInChildren<Animator>(true);
                    ForcePlayLobbyIdleState(anim, i);
                }
            }
        }

        private void OnDisable()
        {
            if (stageCamera != null)
                stageCamera.enabled = false;
            if (stageRoot != null)
                stageRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            if (stageCamera != null)
                stageCamera.targetTexture = null;

            if (stageRenderTexture != null)
            {
                if (stageRenderTexture.IsCreated())
                    stageRenderTexture.Release();
                DestroyImmediate(stageRenderTexture);
                stageRenderTexture = null;
            }

            for (int i = 0; i < runtimeMaterials.Count; i++)
            {
                if (runtimeMaterials[i] != null)
                    DestroyImmediate(runtimeMaterials[i]);
            }
            runtimeMaterials.Clear();

            if (stageRoot != null)
            {
                DestroyImmediate(stageRoot);
                stageRoot = null;
            }
            built = false;
        }
    }
}
