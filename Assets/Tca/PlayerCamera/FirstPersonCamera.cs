using UnityEngine;
using UnityEngine.EventSystems;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DefaultExecutionOrder(-100)]
public class FirstPersonCamera : MonoBehaviour
{
    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    [SerializeField] private Transform cameraPivot;
    [SerializeField] private Transform cameraEffects;
    [SerializeField] private Camera playerCamera;
    [SerializeField] private CharacterController controller;

    // =========================================================
    // MOUSE LOOK
    // =========================================================

    [Header("Mouse Look")]
    [SerializeField] private float mouseSensitivity = 2f;
    [SerializeField] private float minPitch = -85f;
    [SerializeField] private float maxPitch = 85f;
    [SerializeField] private bool invertMouseY = false;

    [Tooltip("Hệ số chuyển đổi Mouse Delta của New Input System")]
    [SerializeField] private float inputSystemMouseScale = 0.02f;

    // =========================================================
    // FIELD OF VIEW
    // =========================================================

    [Header("Field Of View")]
    [SerializeField] private float fieldOfView = 85f;

    // =========================================================
    // CAMERA BOBBING
    // =========================================================

    [Header("Camera Bobbing")]
    [SerializeField] private bool enableBobbing = true;
    [SerializeField] private float walkFrequency = 8f;
    [SerializeField] private float runFrequency = 12f;
    [SerializeField] private float walkAmount = 0.025f;
    [SerializeField] private float runAmount = 0.045f;
    [SerializeField] private float runThreshold = 5f;
    [SerializeField] private float bobSmooth = 8f;

    // =========================================================
    // CAMERA SHAKE
    // =========================================================

    [Header("Camera Shake")]
    [SerializeField] private bool enableShake = true;
    [SerializeField] private float shakeRecoverySpeed = 15f;

    // =========================================================
    // INTERNAL STATE
    // =========================================================

    private float pitch;
    private float yaw;
    private float bobTimer;
    private bool isNetworkDriven;
    private bool hasLocalInputAuthority = true;

    private Vector3 startPosition;
    private Quaternion startRotation = Quaternion.identity;
    private Vector3 bobOffset;
    private Vector3 shakeOffset;
    private Vector3 shakeEulerOffset;

    private float shakeTimer;
    private float shakeDuration;
    private float shakeMagnitude;
    private float shakeRotMagnitude;

    public float MouseX { get; private set; }
    public float MouseY { get; private set; }
    public float CurrentYaw => yaw;
    public float CurrentPitch => pitch;
    public bool HasLocalInputAuthority => hasLocalInputAuthority;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        yaw = transform.eulerAngles.y;

        if (cameraEffects != null)
        {
            startPosition = cameraEffects.localPosition;
            startRotation = cameraEffects.localRotation;
        }

        if (cameraPivot != null)
            pitch = Mathf.DeltaAngle(
                0f,
                cameraPivot.localEulerAngles.x
            );
    }

    public void ConfigureNetworkAuthority(bool networkDriven, bool inputAuthority)
    {
        isNetworkDriven = networkDriven;
        hasLocalInputAuthority = inputAuthority;
        yaw = transform.eulerAngles.y;

        if (!hasLocalInputAuthority)
        {
            MouseX = 0f;
            MouseY = 0f;
            enabled = false;
        }
        else
        {
            enabled = true;
            SetFOV(fieldOfView);
        }
    }

    public void ResetViewAngles(float yawDegrees, float pitchDegrees = 0f)
    {
        yaw = Mathf.Repeat(yawDegrees, 360f);
        pitch = Mathf.Clamp(pitchDegrees, minPitch, maxPitch);
        MouseX = 0f;
        MouseY = 0f;
        if (hasLocalInputAuthority)
        {
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (cameraPivot != null)
                cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }
    }

    private void Start()
    {
        if (!hasLocalInputAuthority)
            return;

        yaw = transform.eulerAngles.y;
        SetFOV(fieldOfView);
        // UIManager is the sole cursor owner when it is present.
        if (UIManager.Instance != null && UIManager.Instance.OwnsGameplayCursor) return;
        if (Time.timeScale > 0f)
        {
            LockCursor();
        }
        else
        {
            UnlockCursor();
        }
    }

    // =========================================================
    // UPDATE / FUSION RENDER
    // =========================================================

    private void Update()
    {
        if (!hasLocalInputAuthority)
            return;

        HandleCursor();

        // In Fusion Multiplayer, local look & camera effects run inside RenderLocalCamera()
        // ordered right after NetworkTransform.Render() so NetworkTransform never overwrites local yaw.
        if (isNetworkDriven)
            return;

        StepLocalCameraFrame();
    }

    private void LateUpdate()
    {
        if (!hasLocalInputAuthority || isNetworkDriven)
            return;

        ApplyCameraEffects();
    }

    /// <summary>
    /// Invoked from FusionPlayerNetworkBehaviour.Render() ONLY when Object.HasInputAuthority is true.
    /// </summary>
    public void RenderLocalCamera()
    {
        if (!hasLocalInputAuthority)
            return;

        StepLocalCameraFrame();
        ApplyCameraEffects();
    }

    private void StepLocalCameraFrame()
    {
        bool blocked = (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked);
        // Chỉ quay camera khi game không pause, không mở UI và chuột đang bị khóa điều khiển game
        if (!blocked && Time.timeScale > 0f && Cursor.lockState == CursorLockMode.Locked)
        {
            HandleMouseLook();
            HandleBobbing();
            HandleShake();
        }
        else
        {
            MouseX = 0f;
            MouseY = 0f;
            if (isNetworkDriven)
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            bobOffset = Vector3.Lerp(
                bobOffset,
                Vector3.zero,
                Time.unscaledDeltaTime * bobSmooth
            );
            HandleShake();
        }
    }

    // =========================================================
    // INPUT
    // =========================================================

    private Vector2 ReadMouseDelta()
    {
#if ENABLE_INPUT_SYSTEM

        Mouse mouse = Mouse.current;

        if (mouse == null)
            return Vector2.zero;

        return mouse.delta.ReadValue() * inputSystemMouseScale;

#elif ENABLE_LEGACY_INPUT_MANAGER

        return new Vector2(
            Input.GetAxisRaw("Mouse X"),
            Input.GetAxisRaw("Mouse Y")
        );

#else

        return Vector2.zero;

#endif
    }

    private void HandleMouseLook()
    {
        if (!hasLocalInputAuthority)
            return;

        Vector2 delta = ReadMouseDelta() * mouseSensitivity;

        MouseX = delta.x;
        MouseY = invertMouseY ? -delta.y : delta.y;

        yaw = Mathf.Repeat(yaw + MouseX, 360f);

        // Xoay ngang Player
        if (isNetworkDriven)
        {
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
        else
        {
            transform.Rotate(
                Vector3.up * MouseX,
                Space.Self
            );
            yaw = transform.eulerAngles.y;
        }

        // Xoay dọc Camera
        pitch -= MouseY;

        pitch = Mathf.Clamp(
            pitch,
            minPitch,
            maxPitch
        );

        if (cameraPivot != null)
        {
            cameraPivot.localRotation =
                Quaternion.Euler(pitch, 0f, 0f);
        }
    }

    // =========================================================
    // CAMERA BOBBING
    // =========================================================

    private void HandleBobbing()
    {
        if (!enableBobbing || controller == null)
        {
            bobOffset = Vector3.zero;
            return;
        }

        Vector3 velocity = controller.velocity;
        velocity.y = 0f;

        float speed = velocity.magnitude;

        bool moving = controller.isGrounded && speed > 0.1f;

        if (!moving)
        {
            bobOffset = Vector3.Lerp(
                bobOffset,
                Vector3.zero,
                Time.deltaTime * bobSmooth
            );

            return;
        }

        bool running = speed > runThreshold;

        float frequency = running
            ? runFrequency
            : walkFrequency;

        float amount = running
            ? runAmount
            : walkAmount;

        bobTimer += Time.deltaTime * frequency;

        float x = Mathf.Cos(bobTimer * 0.5f) * amount * 0.5f;

        float y = Mathf.Abs(Mathf.Sin(bobTimer)) * amount;

        Vector3 target = new Vector3(x, y, 0f);

        bobOffset = Vector3.Lerp(
            bobOffset,
            target,
            Time.deltaTime * bobSmooth
        );
    }

    // =========================================================
    // CAMERA SHAKE
    // =========================================================

    private void HandleShake()
    {
        // Use unscaledDeltaTime (only while Time.timeScale > 0) so combat screen shake punches
        // immediately even during single-player hitstop slow-freeze, while pausing cleanly in menus.
        float dt = Time.timeScale > 0f ? Time.unscaledDeltaTime : 0f;
        if (!enableShake || shakeTimer <= 0f)
        {
            shakeOffset = Vector3.Lerp(
                shakeOffset,
                Vector3.zero,
                dt * shakeRecoverySpeed
            );
            shakeEulerOffset = Vector3.Lerp(
                shakeEulerOffset,
                Vector3.zero,
                dt * shakeRecoverySpeed
            );

            return;
        }

        shakeTimer = Mathf.Max(0f, shakeTimer - dt);

        float fade = shakeDuration > 0f
            ? Mathf.Clamp01(shakeTimer / shakeDuration)
            : 0f;
        float smoothFade = fade * fade;

        shakeOffset =
            Random.insideUnitSphere *
            shakeMagnitude *
            smoothFade;

        if (shakeRotMagnitude > 0.001f)
        {
            shakeEulerOffset = new Vector3(
                Random.Range(-1f, 1f) * shakeRotMagnitude * 0.7f * smoothFade,
                Random.Range(-1f, 1f) * shakeRotMagnitude * 0.45f * smoothFade,
                Random.Range(-1f, 1f) * shakeRotMagnitude * smoothFade
            );
        }
        else
        {
            shakeEulerOffset = Vector3.zero;
        }
    }

    public void ShakeCamera(float duration, float magnitude)
    {
        ShakeCamera(duration, magnitude, magnitude * 14f);
    }

    public void ShakeCamera(float duration, float magnitude, float rotationDegrees)
    {
        if (!enableShake || duration <= 0f || magnitude <= 0f)
            return;

        // Keep stronger ongoing shake if active; extend timer smoothly.
        if (shakeTimer > 0f && shakeMagnitude > magnitude)
        {
            shakeTimer = Mathf.Max(shakeTimer, duration);
            shakeDuration = Mathf.Max(shakeDuration, shakeTimer);
            return;
        }

        shakeDuration = duration;
        shakeTimer = duration;
        shakeMagnitude = magnitude;
        shakeRotMagnitude = Mathf.Max(0f, rotationDegrees);
    }

    // =========================================================
    // APPLY CAMERA EFFECTS
    // =========================================================

    private void ApplyCameraEffects()
    {
        if (cameraEffects == null)
            return;

        cameraEffects.localPosition =
            startPosition + bobOffset + shakeOffset;
        cameraEffects.localRotation =
            startRotation * Quaternion.Euler(shakeEulerOffset);
    }

    // =========================================================
    // CURSOR
    // =========================================================

    private void HandleCursor()
    {
        // The click-to-lock fallback is disabled while the central UI controller exists.
        if (UIManager.Instance != null && UIManager.Instance.OwnsGameplayCursor) return;
        // 1. Khi game đang pause (Time.timeScale == 0), LUÔN LUÔN mở khóa chuột và không can thiệp
        if (Time.timeScale == 0f)
        {
            if (Cursor.lockState != CursorLockMode.None)
            {
                Cursor.lockState = CursorLockMode.None;
            }
            if (!Cursor.visible)
            {
                Cursor.visible = true;
            }
            return;
        }

        bool unlockPressed = false;
        bool lockPressed = false;

#if ENABLE_INPUT_SYSTEM

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;

        if (keyboard != null)
            unlockPressed = keyboard.escapeKey.wasPressedThisFrame;

        if (mouse != null)
            lockPressed = mouse.leftButton.wasPressedThisFrame;

#elif ENABLE_LEGACY_INPUT_MANAGER

        unlockPressed = Input.GetKeyDown(KeyCode.Escape);
        lockPressed = Input.GetMouseButtonDown(0);

#endif

        if (unlockPressed)
        {
            UnlockCursor();
        }
        else if (lockPressed)
        {
            // Nếu con trỏ chuột đang nằm trên UI (Button, Panel, Menu...), click này là để tương tác UI -> KHÔNG KHÓA CHUỘT
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            LockCursor();
        }
    }

    public void LockCursor()
    {
        if (!hasLocalInputAuthority) return;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    public void UnlockCursor()
    {
        if (!hasLocalInputAuthority) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    // =========================================================
    // SETTINGS API
    // =========================================================

    public void SetSensitivity(float value)
    {
        mouseSensitivity = Mathf.Max(0f, value);
    }

    public void SetFOV(float value)
    {
        fieldOfView = Mathf.Clamp(value, 60f, 110f);

        if (playerCamera != null)
            playerCamera.fieldOfView = fieldOfView;
    }

    public void SetInvertMouseY(bool value)
    {
        invertMouseY = value;
    }

    public void SetBobbing(bool value)
    {
        enableBobbing = value;

        if (!value)
            bobOffset = Vector3.zero;
    }

    public void SetCameraShake(bool value)
    {
        enableShake = value;

        if (!value)
        {
            shakeTimer = 0f;
            shakeOffset = Vector3.zero;
        }
    }
}
