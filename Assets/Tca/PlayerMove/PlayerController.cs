
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Nightfall.Multiplayer;
using Nightfall.Stats;
using DucThanh;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DucThanh
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        // =========================================================
        // MOVEMENT SETTINGS
        // =========================================================

        [Header("Movement")]
        [SerializeField] private float walkSpeed = 5f;
        [SerializeField] private float sprintSpeed = 8f;
        [SerializeField] private float groundAcceleration = 45f;
        [SerializeField] private float groundDeceleration = 55f;
        [SerializeField] private float airAcceleration = 12f;

        [Range(0f, 1f)]
        [SerializeField] private float moveSpeedWhileAttacking = 1f;

        // =========================================================
        // JUMP & GRAVITY
        // =========================================================

        [Header("Jump & Gravity")]
        [SerializeField] private float jumpHeight = 1.5f;
        [SerializeField] private float gravity = -19.62f;
        [SerializeField] private float coyoteTime = 0.12f;
        [SerializeField] private float jumpBufferTime = 0.12f;
        [SerializeField] private float jumpStaminaCost = 15f;
        [SerializeField] private float groundStickForce = 2f;

        // =========================================================
        // ANIMATION
        // =========================================================

        [Header("Animation")]
        [SerializeField] private Animator animator;
        [SerializeField] private bool freezeAnimationOnDeath = true;

        // =========================================================
        // COMBAT
        // =========================================================

        [Header("Combat")]
        [SerializeField, Min(0.05f)] private float baseAttackCooldown = 0.55f;
        [SerializeField] private float attackStaminaCost = 0f;
        [SerializeField] private float attackDamage = 25f;
        [SerializeField] private float attackRange = 2.4f;
        [SerializeField] private float attackRadius = 1.2f;
        [SerializeField] private float attackOriginHeight = 1f;
        [SerializeField, Range(20f, 160f)] private float attackArcAngle = 95f;
        [SerializeField] private bool autoAttackWhileHeld = true;
        [SerializeField, Min(0.2f)] private float comboResetDelay = 1.25f;
        [SerializeField] private bool blockAttackThroughObstacles = true;
        [SerializeField] private LayerMask attackObstacleMask = (1 << 0) | (1 << 3) | (1 << 8);
        [SerializeField] private LayerMask targetLayer = ~0;

        [SerializeField] private bool useAnimationEventForHit = false;
        [SerializeField] private float attackHitDelay = 0.2f;

        [Header("Durability & Procs (Inspector Configurable)")]
        [Tooltip("Deduct durability on air swings/misses. Default false: only valid enemy or resource hits consume durability.")]
        [SerializeField] private bool consumeDurabilityOnMiss = false;
        [SerializeField, Min(1)] private int durabilityLossPerUse = 1;
        [Tooltip("AoE radius for Knut's Hammer lightning proc splash damage.")]
        [SerializeField, Min(1f)] private float lightningAoeRadius = 5f;
        [Tooltip("Tactile hitstop duration (seconds, realtime) when Player hits an enemy.")]
        [SerializeField, Range(0.05f, 0.14f)] private float enemyHitstopDuration = 0.095f;
        [SerializeField] private CombatAudioController combatAudio;

        // =========================================================
        // WEAPON
        // =========================================================

        [Header("Weapon")]
        [SerializeField] private bool hasWeapon = false;
        [SerializeField] private bool requireWeapon = false;
        [SerializeField] private bool autoSetupKatana = true;

        // =========================================================
        // COMPONENTS
        // =========================================================

        private CharacterController characterController;
        private PlayerStats playerStats;
        private PlayerStatProvider statProvider;
        private float moveSpeedMultiplier = 1f;
        private float jumpPowerMultiplier = 1f;
        private int airJumpsUsed;

        // =========================================================
        // MOVEMENT STATE
        // =========================================================

        private Vector2 moveInput;
        private Vector3 horizontalVelocity;

        private float verticalVelocity;
        private float lastGroundedTime = -999f;
        private float lastJumpPressedTime = -999f;

        private Vector3 groundNormal = Vector3.up;

        private bool isSprinting;

        // =========================================================
        // PHOTON FUSION NETWORK AUTHORITY & INPUT LATCH
        // =========================================================
        private bool isNetworkDriven;
        private bool hasLocalInputAuthority = true;
        private bool hasNetworkStateAuthority = true;
        private Vector2 polledLocalMoveInput;
        private bool polledLocalSprintHeld;
        private bool latchedLocalJumpPressed;

        public bool IsNetworkDriven => isNetworkDriven;
        public bool HasLocalInputAuthority => hasLocalInputAuthority;

        // =========================================================
        // COMBAT STATE
        // =========================================================

        private float attackEndTime;
        private int nextAttackIndex;
        private int currentAttackIndex;
        private float lastAttackTime = -999f;
        private bool isConsuming;
        private Camera combatCamera;

        private Coroutine pendingCoreHit;
        private bool coreHitPending;
        private HeldItemSwing coreSwing;
        private int swingSequence;
        private int swingSlotIndex = -1;
        private int swingItemId;
        private bool UsesCoreCombat => statProvider != null && statProvider.Powerups != null;

        private readonly HashSet<GameObject> hitThisSwing = new();

        private readonly Collider[] hitBuffer = new Collider[32];
        private readonly Collider[] lightningBuffer = new Collider[16];

        // =========================================================
        // ANIMATOR HASHES
        // =========================================================

        private static readonly int SpeedHash =
            Animator.StringToHash("Speed");

        private static readonly int GroundedHash =
            Animator.StringToHash("Grounded");

        private static readonly int JumpingHash =
            Animator.StringToHash("Jumping");

        private static readonly int FallSpeedHash =
            Animator.StringToHash("FallSpeed");

        private static readonly int AnimationSpeedHash =
            Animator.StringToHash("AnimationSpeed");

        private static readonly int AttackHash =
            Animator.StringToHash("Attack");

        // =========================================================
        // PUBLIC API
        // =========================================================

        public CharacterController CharacterController => characterController;

        public bool IsGrounded =>
            characterController != null && characterController.isGrounded;

        public Vector3 Velocity =>
            characterController != null ? characterController.velocity : Vector3.zero;

        public bool IsMoving => moveInput.sqrMagnitude > 0.01f;

        public bool IsSprinting => isSprinting;

        public bool IsAttacking => Time.time < attackEndTime;

        public bool IsConsuming
        {
            get => isConsuming;
            set
            {
                isConsuming = value;
                if (isConsuming) CancelPendingAttackHit();
            }
        }

        public int CurrentAttackIndex => currentAttackIndex;

        public bool HasWeapon => hasWeapon;

        public Animator Animator => animator;

        public event Action OnAttack;
        public event Action<int> OnAttackCombo;
        public event Action<float> OnLanded;

        public bool IsCharacterGrounded => characterController != null && characterController.isGrounded;
        public float VerticalVelocity => verticalVelocity;
        public float NormalizedAnimSpeed => Mathf.Clamp(horizontalVelocity.magnitude / Mathf.Max(0.01f, walkSpeed), 0f, 1.5f);

        private bool wasGroundedForLanding = true;
        private float airborneTimeForLanding;
        private float peakFallSpeedForLanding;
        private float spawnGraceUntil;

        private bool IsDead =>
            playerStats != null && playerStats.IsDead;

        // Receive multiplicative movement and jump values from the ManhInGame stat bridge.
        public void ApplyStatMultipliers(float moveMultiplier, float jumpMultiplier)
        {
            moveSpeedMultiplier = Mathf.Max(0.05f, moveMultiplier);
            jumpPowerMultiplier = Mathf.Max(0.05f, jumpMultiplier);
        }

        public void SetHasWeapon(bool value)
        {
            hasWeapon = value;
        }

        // =========================================================
        // UNITY LIFECYCLE
        // =========================================================

        private void Awake()
        {
            characterController = GetComponent<CharacterController>();
            playerStats = GetComponent<PlayerStats>();
            statProvider = GetComponent<PlayerStatProvider>();

            if (animator == null)
                animator = GetComponentInChildren<Animator>();

            coreSwing = GetComponentInChildren<HeldItemSwing>(true);
            if (combatAudio == null) combatAudio = GetComponent<CombatAudioController>();
            ResolveCombatCamera();
        }

        private Camera ResolveCombatCamera()
        {
            if (isNetworkDriven && !hasLocalInputAuthority)
                return null;
            if (combatCamera != null && combatCamera.isActiveAndEnabled) return combatCamera;
            foreach (var cam in GetComponentsInChildren<Camera>(true))
            {
                if (cam.isActiveAndEnabled && cam.CompareTag("MainCamera"))
                {
                    combatCamera = cam;
                    return combatCamera;
                }
            }
            if (!isNetworkDriven && Camera.main != null) combatCamera = Camera.main;
            return combatCamera;
        }

        public void ConfigureNetworkAuthority(bool networkDriven, bool inputAuthority, bool stateAuthority)
        {
            isNetworkDriven = networkDriven;
            hasLocalInputAuthority = inputAuthority;
            hasNetworkStateAuthority = stateAuthority;
            polledLocalMoveInput = Vector2.zero;
            polledLocalSprintHeld = false;
            latchedLocalJumpPressed = false;
            if (!inputAuthority)
            {
                CancelPendingAttackHit();
                combatCamera = null;
            }
        }

        public void GetNetworkMotionState(out Vector3 horizVel, out float vertVel, out int airJumps)
        {
            horizVel = horizontalVelocity;
            vertVel = verticalVelocity;
            airJumps = airJumpsUsed;
        }

        public void SetNetworkMotionState(Vector3 horizVel, float vertVel, int airJumps)
        {
            horizontalVelocity = horizVel;
            verticalVelocity = vertVel;
            airJumpsUsed = airJumps;
        }

        public void ResetMotionState()
        {
            moveInput = Vector2.zero;
            polledLocalMoveInput = Vector2.zero;
            polledLocalSprintHeld = false;
            latchedLocalJumpPressed = false;
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            airJumpsUsed = 0;
            isSprinting = false;
            isConsuming = false;
            lastGroundedTime = Time.time;
            lastJumpPressedTime = -999f;
            spawnGraceUntil = Time.time + 0.35f;
            wasGroundedForLanding = true;
            airborneTimeForLanding = 0f;
            peakFallSpeedForLanding = 0f;
            CancelPendingAttackHit();
            if (animator != null)
            {
                animator.speed = 1f;
            }
        }

        private void OnEnable()
        {
            spawnGraceUntil = Time.time + 0.35f;
            wasGroundedForLanding = true;
            airborneTimeForLanding = 0f;
            peakFallSpeedForLanding = 0f;
            if (playerStats != null)
                playerStats.OnPlayerDied += HandlePlayerDied;
            if (coreSwing != null)
                coreSwing.OnSwingImpact += HandleCoreSwingImpact;
        }

        private void OnDisable()
        {
            CancelPendingAttackHit();
            isConsuming = false;
            if (coreSwing != null)
                coreSwing.OnSwingImpact -= HandleCoreSwingImpact;
            if (playerStats != null)
                playerStats.OnPlayerDied -= HandlePlayerDied;
        }

        public void CancelPendingAttackHit()
        {
            if (pendingCoreHit != null) StopCoroutine(pendingCoreHit);
            pendingCoreHit = null;
            coreHitPending = false;
        }



        private void Update()
        {
            if (isNetworkDriven)
            {
                // Strictly isolate input gathering to the local owner (Object.HasInputAuthority).
                // Movement is NEVER executed in Update() when network-driven; it runs in FixedUpdateNetwork().
                if (!hasLocalInputAuthority)
                    return;

                GatherLocalNetworkFrameInput();
                UpdateAnimation();
                return;
            }

            GatherInput();
            HandleMovement(Time.deltaTime);
            UpdateAnimation();
        }

        /// <summary>
        /// Samples local keyboard/mouse ONLY on the HasInputAuthority client, latching transient jump presses
        /// for Fusion's OnInput callback and handling local-only combat swings.
        /// </summary>
        private void GatherLocalNetworkFrameInput()
        {
            if (!hasLocalInputAuthority)
                return;

            polledLocalMoveInput = Vector2.zero;
            polledLocalSprintHeld = false;

            if (IsDead || Time.timeScale == 0f || Cursor.lockState != CursorLockMode.Locked ||
                (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked))
            {
                latchedLocalJumpPressed = false;
                return;
            }

            ReadRawLocalControls(
                out Vector2 rawMove,
                out bool sprintHeld,
                out bool jumpPressed,
                out bool attackPressed,
                out bool attackHeld);

            polledLocalMoveInput = rawMove;
            polledLocalSprintHeld = sprintHeld;
            if (jumpPressed)
                latchedLocalJumpPressed = true;

            if (!isConsuming && (attackPressed || (autoAttackWhileHeld && attackHeld)))
                TryAttack(attackHeld && !attackPressed);
        }

        /// <summary>
        /// Builds the Fusion NetworkInput payload ONLY for the local player (HasInputAuthority).
        /// Consumes any latched jump press so quick Space taps between network ticks are never dropped.
        /// </summary>
        public bool TryCollectFusionInput(FirstPersonCamera localCamera, out PlayerNetworkInputData inputData)
        {
            inputData = default;
            if (!hasLocalInputAuthority)
                return false;

            bool blocked = IsDead || Time.timeScale == 0f || Cursor.lockState != CursorLockMode.Locked ||
                           (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked);

            float yaw = localCamera != null ? localCamera.CurrentYaw : transform.eulerAngles.y;
            float pitch = localCamera != null ? localCamera.CurrentPitch : 0f;

            inputData.lookYaw = yaw;
            inputData.lookPitch = pitch;

            if (blocked)
            {
                inputData.moveInput = Vector2.zero;
                latchedLocalJumpPressed = false;
                return true;
            }

            inputData.moveInput = polledLocalMoveInput;
            inputData.buttons.Set((int)PlayerInputButton.Sprint, polledLocalSprintHeld);
            inputData.buttons.Set((int)PlayerInputButton.Jump, latchedLocalJumpPressed);
            latchedLocalJumpPressed = false;
            return true;
        }

        /// <summary>
        /// Authoritative tick movement executed strictly inside FusionPlayerNetworkBehaviour.FixedUpdateNetwork()
        /// using ONLY this player's NetworkInput. Host and Client can never drive each other's bodies.
        /// </summary>
        public void SimulateNetworkTick(PlayerNetworkInputData netInput, float tickDeltaTime)
        {
            if (characterController == null || !characterController.enabled)
                return;

            if (IsDead)
            {
                moveInput = Vector2.zero;
                isSprinting = false;
                horizontalVelocity = Vector3.zero;
                return;
            }

            transform.rotation = Quaternion.Euler(0f, netInput.lookYaw, 0f);

            moveInput = netInput.moveInput;
            if (moveInput.sqrMagnitude > 1f)
                moveInput.Normalize();

            bool sprintHeld = netInput.buttons.IsSet((int)PlayerInputButton.Sprint);
            bool jumpPressed = netInput.buttons.IsSet((int)PlayerInputButton.Jump);

            isSprinting =
                sprintHeld &&
                IsMoving &&
                (playerStats == null || playerStats.CanSprint);

            if (jumpPressed)
                lastJumpPressedTime = Time.time;

            HandleMovement(tickDeltaTime);
        }

        // =========================================================
        // INPUT
        // =========================================================

        private static void ReadRawLocalControls(
            out Vector2 rawMove,
            out bool sprintHeld,
            out bool jumpPressed,
            out bool attackPressed,
            out bool attackHeld)
        {
            float horizontal = 0f;
            float vertical = 0f;
            sprintHeld = false;
            jumpPressed = false;
            attackPressed = false;
            attackHeld = false;

#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed)
                    vertical += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed)
                    vertical -= 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed)
                    horizontal -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed)
                    horizontal += 1f;

                sprintHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                jumpPressed = kb.spaceKey.wasPressedThisFrame;
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                attackPressed = mouse.leftButton.wasPressedThisFrame;
                attackHeld = mouse.leftButton.isPressed;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            horizontal = Input.GetAxisRaw("Horizontal");
            vertical = Input.GetAxisRaw("Vertical");
            sprintHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            jumpPressed = Input.GetButtonDown("Jump");
            attackPressed = Input.GetMouseButtonDown(0);
            attackHeld = Input.GetMouseButton(0);
#endif

            rawMove = new Vector2(horizontal, vertical);
            if (rawMove.sqrMagnitude > 1f)
                rawMove.Normalize();
        }

        private void GatherInput()
        {
            if (isNetworkDriven && !hasLocalInputAuthority)
                return;

            moveInput = Vector2.zero;
            isSprinting = false;
            if (IsDead || Time.timeScale == 0f || Cursor.lockState != CursorLockMode.Locked ||
                (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked))
                return;

            ReadRawLocalControls(
                out Vector2 rawMove,
                out bool sprintHeld,
                out bool jumpPressed,
                out bool attackPressed,
                out bool attackHeld);

            moveInput = rawMove;

            isSprinting =
                sprintHeld &&
                IsMoving &&
                (playerStats == null || playerStats.CanSprint);

            if (jumpPressed)
                lastJumpPressedTime = Time.time;

            if (!isConsuming && (attackPressed || (autoAttackWhileHeld && attackHeld)))
                TryAttack(attackHeld && !attackPressed);
        }

        // =========================================================
        // MOVEMENT
        // =========================================================


        private void HandleMovement(float dt)
        {
            if (characterController == null || !characterController.enabled)
                return;

            bool grounded = characterController.isGrounded;

            if (grounded && verticalVelocity <= 0f)
                lastGroundedTime = Time.time;

            grounded = HandleJump(grounded);

            Vector3 wishDir =
                transform.right * moveInput.x +
                transform.forward * moveInput.y;

            if (wishDir.sqrMagnitude > 1f)
                wishDir.Normalize();

            float speed = (isSprinting ? sprintSpeed : walkSpeed) * moveSpeedMultiplier;

            if (IsAttacking)
                speed *= moveSpeedWhileAttacking;

            Vector3 targetVelocity = wishDir * speed;

            float acceleration = !grounded
                ? airAcceleration
                : targetVelocity.sqrMagnitude > 0.0001f
                    ? groundAcceleration
                    : groundDeceleration;

            horizontalVelocity = Vector3.MoveTowards(
                horizontalVelocity,
                targetVelocity,
                acceleration * dt
            );

            HandleGravity(grounded, dt);
        }

        private bool HandleJump(bool grounded)
        {
            if (grounded && verticalVelocity <= 0f) airJumpsUsed = 0;
            bool buffered = Time.time - lastJumpPressedTime <= jumpBufferTime;
            bool groundJump = grounded && verticalVelocity <= 0f || Time.time - lastGroundedTime <= coyoteTime;
            int allowedAir = statProvider == null ? 0 : Mathf.FloorToInt(statProvider.GetStat(StatType.ExtraJumps));
            if (!buffered || IsDead || (!groundJump && airJumpsUsed >= allowedAir)) return grounded;
            if (jumpStaminaCost > 0f && playerStats != null && !playerStats.ConsumeStamina(jumpStaminaCost)) return grounded;
            if (!groundJump) airJumpsUsed++;
            verticalVelocity = Mathf.Sqrt(Mathf.Max(0f, jumpHeight * jumpPowerMultiplier * -2f * gravity));
            lastJumpPressedTime = -999f;
            lastGroundedTime = -999f;
            return false;
        }

        private void HandleGravity(bool grounded, float dt)
        {
            float motionY;

            if (grounded && verticalVelocity <= 0f)
            {
                verticalVelocity = -groundStickForce;
                motionY = verticalVelocity;

                Vector3 normal = groundNormal;

                if (normal.y > 0.01f)
                {
                    float slopeY =
                        -(normal.x * horizontalVelocity.x +
                          normal.z * horizontalVelocity.z) / normal.y;

                    if (slopeY < 0f)
                        motionY += slopeY;
                }
            }
            else
            {
                float previousVelocity = verticalVelocity;

                verticalVelocity += gravity * dt;

                motionY = (previousVelocity + verticalVelocity) * 0.5f;
            }

            groundNormal = Vector3.up;

            Vector3 motion = new Vector3(
                horizontalVelocity.x,
                motionY,
                horizontalVelocity.z
            ) * dt;

            CollisionFlags flags = characterController.Move(motion);

            bool isGroundedAfterMove = (flags & CollisionFlags.Below) != 0 || characterController.isGrounded;
            UpdateLandingState(isGroundedAfterMove, dt);

            if ((flags & CollisionFlags.Sides) != 0)
            {
                Vector3 actual = characterController.velocity;

                horizontalVelocity = new Vector3(
                    actual.x, 0f, actual.z
                );
            }

            if ((flags & CollisionFlags.Above) != 0 &&
                verticalVelocity > 0f)
            {
                verticalVelocity = 0f;
            }
        }

        private void UpdateLandingState(bool isGroundedNow, float dt)
        {
            if (!isGroundedNow)
            {
                airborneTimeForLanding += dt;
                float downwardSpeed = -verticalVelocity;
                if (downwardSpeed > peakFallSpeedForLanding)
                    peakFallSpeedForLanding = downwardSpeed;
            }
            else if (!wasGroundedForLanding)
            {
                // Fire landing ONLY on a genuine airborne -> grounded transition (never while standing still or spawning).
                if (Time.time >= spawnGraceUntil &&
                    (airborneTimeForLanding >= 0.14f || peakFallSpeedForLanding >= 2.8f))
                {
                    float impactSpeed = Mathf.Max(peakFallSpeedForLanding, -verticalVelocity);
                    OnLanded?.Invoke(impactSpeed);
                }
                airborneTimeForLanding = 0f;
                peakFallSpeedForLanding = 0f;
            }
            else
            {
                airborneTimeForLanding = 0f;
                peakFallSpeedForLanding = 0f;
            }

            wasGroundedForLanding = isGroundedNow;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y > 0.2f)
                groundNormal = hit.normal;
        }

        // =========================================================
        // ANIMATION
        // =========================================================

        private void UpdateAnimation()
        {
            if (animator == null)
                return;

            if (IsDead && freezeAnimationOnDeath)
            {
                animator.speed = 0f;
                return;
            }

            if (animator.speed == 0f)
                animator.speed = 1f;

            float animSpeed = Mathf.Clamp(
                horizontalVelocity.magnitude /
                Mathf.Max(0.01f, walkSpeed),
                0f,
                1.5f
            );

            bool grounded = Time.time - lastGroundedTime <= 0.08f;

            animator.SetFloat(
                SpeedHash, animSpeed, 0.05f, Time.deltaTime
            );

            animator.SetBool(GroundedHash, grounded);

            animator.SetBool(
                JumpingHash,
                !grounded && verticalVelocity > 0f
            );

            animator.SetFloat(FallSpeedHash, verticalVelocity);

            animator.SetFloat(
                AnimationSpeedHash,
                isSprinting ? 1.3f : 1f
            );
        }

        private void HandlePlayerDied()
        {
            if (animator != null && freezeAnimationOnDeath)
                animator.speed = 0f;
        }

        // =========================================================
        // COMBAT
        // =========================================================

        private void TryAttack(bool fromHold = false)
        {
            if (isNetworkDriven && !hasLocalInputAuthority)
                return;

            // Strict bare-hand block: left-click with empty hand does not swing, deal damage, or play any sound.
            if (IsDead || IsAttacking || isConsuming || IsBareHanded() || (requireWeapon && !hasWeapon))
                return;

            // attackEndTime gates accepted swings; cooldown comes from the existing limiter.

            if (attackStaminaCost > 0f &&
                playerStats != null &&
                !playerStats.ConsumeStamina(attackStaminaCost))
                return;

            float attackSpeedMultiplier = statProvider != null
                ? Mathf.Max(0.05f, statProvider.GetStat(StatType.AttackSpeed))
                : 1f;

            float swingMinDuration = 0f;
            if (coreSwing != null)
            {
                swingMinDuration = coreSwing.GetEffectiveDuration(attackSpeedMultiplier);
            }

            float cooldown = Mathf.Max(
                0.08f,
                Mathf.Max(swingMinDuration, baseAttackCooldown / attackSpeedMultiplier)
            );

            if (!fromHold && Time.time - lastAttackTime > comboResetDelay)
                nextAttackIndex = 0;

            currentAttackIndex = nextAttackIndex;
            nextAttackIndex = 1 - nextAttackIndex;
            lastAttackTime = Time.time;

            attackEndTime = Time.time + cooldown;

            hitThisSwing.Clear();
            swingSequence++;
            // Snapshot the attacking hotbar slot & item so switching slots mid-swing cannot damage a different item.
            var hotbarSnap = HotbarManager.Instance;
            swingSlotIndex = hotbarSnap != null ? hotbarSnap.SelectedInventoryIndex : -1;
            var snapItem = hotbarSnap != null ? hotbarSnap.GetSelectedItem() : null;
            swingItemId = snapItem != null ? snapItem.id : 0;
            if (combatAudio != null) combatAudio.BeginSwing(swingSequence);

            if (animator != null && HasAnimatorTrigger(animator, AttackHash))
            {
                animator.ResetTrigger(AttackHash);
                animator.SetTrigger(AttackHash);
            }

            if (UsesCoreCombat)
            {
                if (pendingCoreHit != null) StopCoroutine(pendingCoreHit);
                pendingCoreHit = null;
                coreHitPending = true;

                // When coreSwing is active, it drives the exact Impact event synchronized with the animation.
                // Fallback timer only runs if coreSwing is unavailable or disabled.
                if (coreSwing == null || !coreSwing.isActiveAndEnabled)
                {
                    float delay = Mathf.Clamp(attackHitDelay / attackSpeedMultiplier, 0.02f, cooldown * 0.85f);
                    pendingCoreHit = StartCoroutine(CoreHitAfterDelay(delay));
                }
            }
            else if (!useAnimationEventForHit)
                StartCoroutine(HitAfterDelay());

            OnAttackCombo?.Invoke(currentAttackIndex);
            OnAttack?.Invoke();
        }

        private static bool HasAnimatorTrigger(Animator anim, int hash)
        {
            if (anim == null || anim.runtimeAnimatorController == null) return false;
            var parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == hash && parameters[i].type == AnimatorControllerParameterType.Trigger)
                    return true;
            }
            return false;
        }

        private void HandleCoreSwingImpact()
        {
            if (!coreHitPending) return;
            coreHitPending = false;
            if (pendingCoreHit != null)
            {
                StopCoroutine(pendingCoreHit);
                pendingCoreHit = null;
            }
            CheckHitAndDamageEnemies();
        }

        private IEnumerator HitAfterDelay()
        {
            if (attackHitDelay > 0f)
                yield return new WaitForSeconds(attackHitDelay);

            CheckHitAndDamageEnemies();
        }

        private IEnumerator CoreHitAfterDelay(float delay)
        {
            yield return new WaitForSeconds(delay);
            pendingCoreHit = null;
            if (!coreHitPending) yield break;
            coreHitPending = false;
            CheckHitAndDamageEnemies();
        }

        private static Vector3 SafeClosestPoint(Collider col, Vector3 origin)
        {
            if (col is MeshCollider mc && !mc.convex)
                return col.bounds.ClosestPoint(origin);
            return col.ClosestPoint(origin);
        }

        private bool IsBareHanded()
        {
            if (statProvider != null)
                return statProvider.HeldItem == null;
            if (HotbarManager.Instance != null)
                return HotbarManager.Instance.GetSelectedItem() == null;
            return !hasWeapon;
        }

        private void CheckHitAndDamageEnemies()
        {
            if (isNetworkDriven && !hasLocalInputAuthority)
                return;

            if (IsDead || isConsuming || Time.timeScale == 0f || Cursor.lockState != CursorLockMode.Locked ||
                (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked))
                return;

            // Bare-hand rule: completely silent no-op when HeldItem == null (only [E] ground pickup is allowed).
            if (IsBareHanded())
                return;

            float effectiveRange = attackRange;
            if (statProvider != null)
            {
                var held = statProvider.HeldItem;
                float baseRange = Mathf.Max(0.1f, statProvider.GetBase(StatType.AttackRange));
                float statRange = statProvider.GetStat(StatType.AttackRange);
                effectiveRange = held != null && ItemGameplayRules.GetKind(held) == GameplayItemKind.Weapon && held.weaponStat != null && held.weaponStat.attackRange > 0f
                    ? Mathf.Max(0.1f, statRange) : Mathf.Max(0.1f, attackRange * statRange / baseRange);
            }

            Camera cam = ResolveCombatCamera();
            Vector3 origin = cam != null ? cam.transform.position : transform.position + Vector3.up * attackOriginHeight;
            Vector3 aimForward = cam != null ? cam.transform.forward : transform.forward;
            Vector3 bodyForward = transform.forward;
            bodyForward.y = 0f;
            if (bodyForward.sqrMagnitude > 0.0001f) bodyForward.Normalize();
            else bodyForward = Vector3.forward;

            float reachDistance = Mathf.Max(0.5f, effectiveRange + attackRadius * 0.5f);
            float gatherReachDistance = Mathf.Max(0.5f, attackRange + attackRadius * 0.5f);
            bool holdingBow = statProvider != null && ItemGameplayRules.IsBow(statProvider.HeldItem);
            float minCosHalfAngle = Mathf.Cos(attackArcAngle * 0.5f * Mathf.Deg2Rad);
            Vector3 broadCenter = origin + aimForward * (reachDistance * 0.5f);
            float broadRadius = reachDistance * 0.65f + attackRadius * 0.35f;

            int count = Physics.OverlapSphereNonAlloc(
                broadCenter,
                broadRadius,
                hitBuffer,
                targetLayer,
                QueryTriggerInteraction.Collide
            );

            bool hitEnemy = false;
            EnemyStats firstHitEnemy = null;
            bool hitCrit = false;
            bool hitLightning = false;
            bool hitChunky = false;
            bool hitWood = false;
            bool hitRock = false;
            bool hitBlocked = false;
            bool validDurabilityHit = false;

            for (int i = 0; i < count; i++)
            {
                Collider col = hitBuffer[i];

                if (col == null || col.transform.IsChildOf(transform))
                    continue;

                // Pickup-only resources (Small Stone, Wheat, Small Coal) are NEVER hit/harvested by left-click attacks.
                if (col.isTrigger || col.GetComponentInParent<CollectableRock>() != null)
                    continue;

                var resource = col.GetComponentInParent<TreeHealths>();
                if (resource != null && !resource.isActiveAndEnabled)
                    resource = null;
                var legacyResource = resource == null ? col.GetComponentInParent<TreeHealthController>() : null;
                var enemy = (resource == null && legacyResource == null) ? col.GetComponentInParent<EnemyStats>() : null;
                var fallbackEnemy = (resource == null && legacyResource == null && enemy == null) ? col.GetComponentInParent<EnemyTest>() : null;

                // Only evaluate valid combat or multi-hit gatherable targets.
                if (resource == null && legacyResource == null && enemy == null && fallbackEnemy == null)
                    continue;

                Vector3 hitPoint = SafeClosestPoint(col, origin);
                Vector3 toTarget = hitPoint - origin;
                float dist = toTarget.magnitude;
                if (dist > reachDistance)
                    continue;

                // Strictly enforce forward attack arc; never hit targets behind the player.
                if (dist > 0.05f)
                {
                    Vector3 dir = toTarget / dist;
                    if (Vector3.Dot(dir, aimForward) < minCosHalfAngle)
                        continue;

                    Vector3 horizToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
                    if (horizToTarget.sqrMagnitude > 0.01f && Vector3.Dot(horizToTarget.normalized, bodyForward) < 0f)
                        continue;

                    // Block hits through walls / terrain / village obstacles when configured.
                    if (blockAttackThroughObstacles && dist > 0.25f)
                    {
                        Transform targetRoot = resource != null ? resource.transform :
                            legacyResource != null ? legacyResource.transform :
                            enemy != null ? enemy.transform : fallbackEnemy.transform;

                        if (Physics.Raycast(origin, dir, out RaycastHit obstacleHit, dist - 0.12f, attackObstacleMask, QueryTriggerInteraction.Ignore))
                        {
                            if (obstacleHit.collider != null &&
                                obstacleHit.collider != col &&
                                !obstacleHit.collider.transform.IsChildOf(transform) &&
                                !obstacleHit.collider.transform.IsChildOf(targetRoot))
                                continue;
                        }
                    }
                }

                if (resource != null && statProvider != null)
                {
                    if (holdingBow && dist > gatherReachDistance)
                        continue;
                    if (hitThisSwing.Add(resource.gameObject))
                    {
                        GatherHitOutcome outcome = resource.TakeGatherHit(statProvider, out bool gatherChunky);
                        if (outcome == GatherHitOutcome.DamagedWood) { hitWood = true; validDurabilityHit = true; if (gatherChunky) hitChunky = true; }
                        else if (outcome == GatherHitOutcome.DamagedRock) { hitRock = true; validDurabilityHit = true; if (gatherChunky) hitChunky = true; }
                        else if (outcome == GatherHitOutcome.Blocked) { hitBlocked = true; }
                    }
                    continue;
                }
                if (legacyResource != null && statProvider != null)
                {
                    if (hitThisSwing.Add(legacyResource.gameObject))
                    {
                        GatherHitOutcome legacyOutcome = legacyResource.TakeGatherHitWithOutcome(statProvider, out bool legacyChunky);
                        if (legacyOutcome == GatherHitOutcome.DamagedWood) { hitWood = true; validDurabilityHit = true; if (legacyChunky) hitChunky = true; }
                        else if (legacyOutcome == GatherHitOutcome.DamagedRock) { hitRock = true; validDurabilityHit = true; if (legacyChunky) hitChunky = true; }
                        else if (legacyOutcome == GatherHitOutcome.Blocked) { hitBlocked = true; }
                    }
                    continue;
                }

                GameObject key = enemy != null ? enemy.gameObject : fallbackEnemy.gameObject;
                if (!hitThisSwing.Add(key))
                    continue;

                // Roll one final hit using held weapon, buffs and critical modifiers.
                AttackRoll roll = statProvider != null ? statProvider.RollCombatHit() : new AttackRoll { damage = attackDamage };
                if (ApplyDamage(col, roll))
                {
                    hitEnemy = true;
                    if (firstHitEnemy == null && enemy != null) firstHitEnemy = enemy;
                    validDurabilityHit = true;
                    if (roll.critical) hitCrit = true;
                    if (roll.lightning) hitLightning = true;
                    if (roll.chunky) hitChunky = true;
                }
            }

            if (hitEnemy)
            {
                CombatHitFeedback.TriggerEnemyHitstop(coreSwing, firstHitEnemy, Mathf.Max(0.08f, enemyHitstopDuration), hitCrit);
            }
            else if (hitWood || hitRock)
            {
                CombatHitFeedback.TriggerGatherHitShake(hitRock);
            }

            // Dispatch combat & gathering SFX strictly once per swing at exact impact time.
            if (combatAudio != null)
            {
                if (hitEnemy)
                    combatAudio.Play(hitCrit ? CombatSoundEvent.EnemyCrit : CombatSoundEvent.EnemyHit, swingSequence);
                if (hitLightning)
                    combatAudio.Play(CombatSoundEvent.LightningProc, swingSequence);
                if (hitChunky)
                    combatAudio.Play(CombatSoundEvent.ChunkyProc, swingSequence);
                if (hitWood)
                    combatAudio.Play(CombatSoundEvent.WoodImpact, swingSequence);
                if (hitRock)
                    combatAudio.Play(CombatSoundEvent.RockImpact, swingSequence);
                if (!hitEnemy && !hitWood && !hitRock)
                {
                    combatAudio.Play(hitBlocked ? CombatSoundEvent.BlockedTier : CombatSoundEvent.AirWhoosh, swingSequence);
                }
            }

            if (hitChunky)
                GameplayFeedbackToastUI.ShowHighlight("CHUNKY HIT!", 1.2f);
            else if (hitLightning)
                GameplayFeedbackToastUI.ShowHighlight("LIGHTNING CHAIN!", 1.2f);

            // Deduct tool/weapon durability strictly once per swing (never multiple times across multi-collider hits).
            if (validDurabilityHit || consumeDurabilityOnMiss)
            {
                ConsumeHeldDurabilityOnce();
            }
        }

        private void ConsumeHeldDurabilityOnce()
        {
            var inv = InventoryManager.Instance;
            var hotbar = HotbarManager.Instance;
            if (inv == null || hotbar == null) return;

            int slotIndex = swingSlotIndex >= 0 ? swingSlotIndex : hotbar.SelectedInventoryIndex;
            if (slotIndex < 0 || slotIndex >= inv.Slots.Count) return;

            // Ensure mid-swing hotbar switch never deducts durability from an unrelated item.
            if (swingItemId > 0 && inv.Slots[slotIndex].ItemId != swingItemId)
                return;

            if (inv.DamageItemAt(slotIndex, durabilityLossPerUse, out bool broken, out string brokenItemName) && broken)
            {
                if (combatAudio != null) combatAudio.Play(CombatSoundEvent.ToolBreak);
                GameplayFeedbackToastUI.ShowError($"{brokenItemName} broke!");
            }
        }

        // Route combat through the existing enemy HP owner and reward only confirmed kills.
        private bool ApplyDamage(Collider target, AttackRoll roll)
        {
            if (roll.damage <= 0f) return false;
            EnemyStats enemy = target.GetComponentInParent<EnemyStats>();
            if (enemy != null)
            {
                if (enemy.IsDead) return false;
                var reward = EnemyLootAutoBinder.EnsureFor(enemy);
                float before = enemy.CurrentHealth;
                enemy.TakeDamage(roll.damage);
                float applied = Mathf.Max(0f, before - enemy.CurrentHealth);
                if (applied > 0f && statProvider != null)
                {
                    statProvider.NotifyHitApplied(roll, applied);
                    if (roll.knockback && !enemy.IsDead) EnemyKnockback.Apply(enemy, transform.position);
                    if (roll.lightning) ApplyLightningChainSplash(enemy, roll);
                }
                if (enemy.IsDead && statProvider != null)
                {
                    if (reward == null || !reward.TryRewardDeath(statProvider))
                    {
                        if (reward == null) Debug.LogWarning("[Loot] No table for " + enemy.name, enemy);
                        if (reward == null || !reward.Rewarded) statProvider.NotifyEnemyKilled();
                    }
                }
                return applied > 0f;
            }
            // Other teammate health implementations remain supported without altering their API.
            target.SendMessageUpwards("TakeDamage", roll.damage, SendMessageOptions.DontRequireReceiver);
            EnemyHitFlash.TriggerFor(target.transform.root);
            return true;
        }

        // Knut's Hammer AoE electric splash to nearby enemies around the struck target.
        private void ApplyLightningChainSplash(EnemyStats primaryTarget, AttackRoll roll)
        {
            if (primaryTarget == null || statProvider == null || lightningAoeRadius <= 0.1f) return;
            float baseAtk = Mathf.Max(1f, statProvider.GetStat(StatType.Attack));
            float splashDamage = baseAtk * Mathf.Max(0.25f, statProvider.GetStat(StatType.LightningDamageMultiplier));
            if (splashDamage <= 0f) return;

            int nearbyCount = Physics.OverlapSphereNonAlloc(
                primaryTarget.transform.position,
                lightningAoeRadius,
                lightningBuffer,
                targetLayer,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < nearbyCount; i++)
            {
                Collider c = lightningBuffer[i];
                if (c == null) continue;
                EnemyStats secondary = c.GetComponentInParent<EnemyStats>();
                if (secondary == null || secondary == primaryTarget || secondary.IsDead) continue;
                if (!hitThisSwing.Add(secondary.gameObject)) continue;

                var reward = EnemyLootAutoBinder.EnsureFor(secondary);
                secondary.TakeDamage(splashDamage);
                if (secondary.IsDead)
                {
                    if (reward == null || !reward.TryRewardDeath(statProvider))
                    {
                        if (reward == null || !reward.Rewarded) statProvider.NotifyEnemyKilled();
                    }
                }
            }
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 origin = transform.position + Vector3.up * attackOriginHeight;
            float reachDistance = Mathf.Max(0.5f, attackRange + attackRadius * 0.5f);
            float halfAngle = attackArcAngle * 0.5f;
            Vector3 leftRay = Quaternion.Euler(0f, -halfAngle, 0f) * transform.forward * reachDistance;
            Vector3 rightRay = Quaternion.Euler(0f, halfAngle, 0f) * transform.forward * reachDistance;

            Gizmos.color = Color.red;
            Gizmos.DrawLine(origin, origin + leftRay);
            Gizmos.DrawLine(origin, origin + rightRay);
            Gizmos.DrawLine(origin, origin + transform.forward * reachDistance);
            Gizmos.DrawWireSphere(origin + transform.forward * (reachDistance * 0.5f), reachDistance * 0.5f);
        }



        // =========================================================
        // ANIMATION EVENTS
        // =========================================================

        public void SpawnSmoke() { }

        public void SpawnFx() { }

        public void LeftStep() { }

        public void RightStep() { }

        public void UseHitbox()
        {
            if (!UsesCoreCombat && useAnimationEventForHit)
                CheckHitAndDamageEnemies();
        }
    }
}
