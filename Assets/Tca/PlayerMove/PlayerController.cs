
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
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
        [SerializeField, Min(0.05f)] private float baseAttackCooldown = 1f;
        [SerializeField] private float attackStaminaCost = 0f;
        [SerializeField] private float attackDamage = 25f;
        [SerializeField] private float attackRange = 2.2f;
        [SerializeField] private float attackRadius = 1.2f;
        [SerializeField] private float attackOriginHeight = 1f;
        [SerializeField] private LayerMask targetLayer = ~0;

        [SerializeField] private bool useAnimationEventForHit = false;
        [SerializeField] private float attackHitDelay = 0.15f;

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
        // COMBAT STATE
        // =========================================================

        private float attackEndTime;

        private Coroutine pendingCoreHit;
        private bool coreHitPending;
        private HeldItemSwing coreSwing;
        private bool UsesCoreCombat => statProvider != null && statProvider.Powerups != null;

        private readonly HashSet<GameObject> hitThisSwing = new();

        private readonly Collider[] hitBuffer = new Collider[32];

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

        public bool HasWeapon => hasWeapon;

        public Animator Animator => animator;

        public event Action OnAttack;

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
        }

        private void OnEnable()
        {
            if (playerStats != null)
                playerStats.OnPlayerDied += HandlePlayerDied;
        }

        private void OnDisable()
        {
            if (pendingCoreHit != null) StopCoroutine(pendingCoreHit);
            pendingCoreHit = null; coreHitPending = false;
            if (playerStats != null)
                playerStats.OnPlayerDied -= HandlePlayerDied;
        }



        private void Update()
        {
            GatherInput();
            HandleMovement();
            UpdateAnimation();
        }

        // =========================================================
        // INPUT
        // =========================================================

        private void GatherInput()
        {
            moveInput = Vector2.zero;
            isSprinting = false;
            if (IsDead || Time.timeScale == 0f || Cursor.lockState != CursorLockMode.Locked ||
                (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked))
                return;

            float horizontal = 0f;
            float vertical = 0f;

            bool sprintHeld = false;
            bool jumpPressed = false;
            bool attackPressed = false;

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

                sprintHeld =
                    kb.leftShiftKey.isPressed ||
                    kb.rightShiftKey.isPressed;

                jumpPressed = kb.spaceKey.wasPressedThisFrame;
            }

            Mouse mouse = Mouse.current;

            if (mouse != null)
                attackPressed = mouse.leftButton.wasPressedThisFrame;

#elif ENABLE_LEGACY_INPUT_MANAGER

            horizontal = Input.GetAxisRaw("Horizontal");
            vertical = Input.GetAxisRaw("Vertical");

            sprintHeld =
                Input.GetKey(KeyCode.LeftShift) ||
                Input.GetKey(KeyCode.RightShift);

            jumpPressed = Input.GetButtonDown("Jump");
            attackPressed = Input.GetMouseButtonDown(0);

#endif

            moveInput = new Vector2(horizontal, vertical);

            if (moveInput.sqrMagnitude > 1f)
                moveInput.Normalize();

            isSprinting =
                sprintHeld &&
                IsMoving &&
                (playerStats == null || playerStats.CanSprint);

            if (jumpPressed)
                lastJumpPressedTime = Time.time;

            if (attackPressed)
                TryAttack();
        }

        // =========================================================
        // MOVEMENT
        // =========================================================


        private void HandleMovement()
        {
            if (characterController == null)
                return;

            float dt = Time.deltaTime;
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

        private void TryAttack()
        {
            if (IsDead || IsAttacking || (requireWeapon && !hasWeapon))
                return;

            // attackEndTime gates accepted swings; cooldown comes from the existing limiter.

            if (attackStaminaCost > 0f &&
                playerStats != null &&
                !playerStats.ConsumeStamina(attackStaminaCost))
                return;

            float attackSpeedMultiplier = statProvider != null
                ? Mathf.Max(0.05f, statProvider.GetStat(StatType.AttackSpeed))
                : 1f;

            float cooldown = Mathf.Max(
                0.05f,
                baseAttackCooldown / attackSpeedMultiplier
            );

            attackEndTime = Time.time + cooldown;

            hitThisSwing.Clear();

            if (animator != null)
                animator.SetTrigger(AttackHash);

            if (UsesCoreCombat)
            {
                if (pendingCoreHit != null) StopCoroutine(pendingCoreHit);
                coreHitPending = true;
                var profile = coreSwing != null ? coreSwing.GetEffectiveProfile() : null;
                float delay = attackHitDelay;
                if (profile != null && profile.enabled)
                {
                    float duration = Mathf.Max(.05f, profile.duration);
                    if (profile.scaleWithAttackSpeed) duration /= attackSpeedMultiplier;
                    delay = duration * .50f;
                }
                pendingCoreHit = StartCoroutine(CoreHitAfterDelay(Mathf.Clamp(delay, .001f, cooldown * .95f)));
            }
            else if (!useAnimationEventForHit)
                StartCoroutine(HitAfterDelay());


            OnAttack?.Invoke();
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

        private void CheckHitAndDamageEnemies()
        {
            if (IsDead || Time.timeScale == 0f || Cursor.lockState != CursorLockMode.Locked ||
                (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked))
                return;

            float effectiveRange = attackRange;
            if (statProvider != null)
            {
                var held = statProvider.HeldItem;
                float baseRange = Mathf.Max(.1f, statProvider.GetBase(StatType.AttackRange));
                float statRange = statProvider.GetStat(StatType.AttackRange);
                effectiveRange = held != null && ItemGameplayRules.GetKind(held) == GameplayItemKind.Weapon && held.weaponStat != null && held.weaponStat.attackRange > 0f
                    ? Mathf.Max(.1f, statRange) : Mathf.Max(.1f, attackRange * statRange / baseRange);
            }
            Vector3 origin = transform.position + Vector3.up * attackOriginHeight;
            Vector3 center = origin + transform.forward * (effectiveRange * 0.5f);

            int count = Physics.OverlapSphereNonAlloc(
                center,
                Mathf.Max(.05f, attackRadius + (effectiveRange - attackRange) * .5f),
                hitBuffer,
                targetLayer,
                QueryTriggerInteraction.Ignore
            );

            for (int i = 0; i < count; i++)
            {
                Collider col = hitBuffer[i];

                if (col == null || col.transform.IsChildOf(transform))
                    continue;

                var resource = col.GetComponentInParent<TreeHealths>();
                if (resource != null && statProvider != null)
                {
                    if (hitThisSwing.Add(resource.gameObject)) resource.TakeGatherHit(statProvider);
                    continue;
                }
                var legacyResource = col.GetComponentInParent<TreeHealthController>();
                if (legacyResource != null && statProvider != null)
                {
                    if (hitThisSwing.Add(legacyResource.gameObject)) legacyResource.TakeGatherHit(statProvider);
                    continue;
                }
                var enemy = col.GetComponentInParent<EnemyStats>();
                var fallbackEnemy = col.GetComponentInParent<EnemyTest>();
                GameObject key = enemy != null ? enemy.gameObject :
                    fallbackEnemy != null ? fallbackEnemy.gameObject :
                    col.attachedRigidbody != null ? col.attachedRigidbody.gameObject : col.gameObject;

                if (!hitThisSwing.Add(key))
                    continue;

                // Roll one final hit using held weapon, buffs and critical modifiers.
                AttackRoll roll = statProvider != null ? statProvider.RollCombatHit() : new AttackRoll { damage = attackDamage };
                ApplyDamage(col, roll);
            }
        }

        // Route combat through the existing enemy HP owner and reward only confirmed kills.
        private void ApplyDamage(Collider target, AttackRoll roll)
        {
            if (roll.damage <= 0f) return;
            EnemyStats enemy = target.GetComponentInParent<EnemyStats>();
            if (enemy != null)
            {
                if (enemy.IsDead) return;
                var reward = EnemyLootAutoBinder.EnsureFor(enemy);
                float before = enemy.CurrentHealth;
                enemy.TakeDamage(roll.damage);
                float applied = Mathf.Max(0f, before - enemy.CurrentHealth);
                if (applied > 0f && statProvider != null)
                {
                    statProvider.NotifyHitApplied(roll, applied);
                    if (roll.knockback && !enemy.IsDead) EnemyKnockback.Apply(enemy, transform.position);
                }
                if (enemy.IsDead && statProvider != null)
                {
                    if (reward == null || !reward.TryRewardDeath(statProvider))
                    {
                        if (reward == null) Debug.LogWarning("[Loot] No table for " + enemy.name, enemy);
                        if (reward == null || !reward.Rewarded) statProvider.NotifyEnemyKilled();
                    }
                }
                return;
            }
            // Other teammate health implementations remain supported without altering their API.
            target.SendMessageUpwards("TakeDamage", roll.damage, SendMessageOptions.DontRequireReceiver);
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 origin =
                transform.position +
                Vector3.up * attackOriginHeight;

            Vector3 center =
                origin +
                transform.forward * (attackRange * 0.5f);

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(center, attackRadius);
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