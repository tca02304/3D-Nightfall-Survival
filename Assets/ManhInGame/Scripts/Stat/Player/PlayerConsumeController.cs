using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Nightfall.Stats
{
    // Hold-right-click to consume selected food items (1.5s hold with Minecraft-style bobbing animation).
    // Strictly mutually exclusive with combat attacks; releasing early cancels without losing any item.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(900)]
    public sealed class PlayerConsumeController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private DucThanh.PlayerController playerController;
        [SerializeField] private DucThanh.PlayerStats playerStats;
        [SerializeField] private PlayerStatProvider statProvider;
        [SerializeField] private HeldItemSwing heldItemSwing;
        [SerializeField] private Animator animator;
        [SerializeField] private ParticleSystem eatParticles;
        [SerializeField] private AudioSource eatAudioSource;

        [Header("Consume Timing (Inspector Configurable)")]
        [SerializeField, Min(0.1f)] private float consumeDuration = 1.5f;
        [SerializeField] private bool requireReleaseForNextConsume = true;
        [SerializeField, Min(0.05f)] private float poseBlendDuration = 0.14f;

        [Header("Minecraft-Style Eating Animation (Camera ViewModel Socket Offset)")]
        [Tooltip("Moves the held food from right hand to lower-center screen in front of the camera.")]
        [SerializeField] private Vector3 lowerCenterPosOffset = new Vector3(-0.32f, -0.06f, -0.18f);
        [SerializeField] private Vector3 lowerCenterEulerOffset = new Vector3(12f, -38f, 18f);
        [SerializeField, Min(0f)] private float bobAmplitudeY = 0.045f;
        [SerializeField, Min(0f)] private float bobAmplitudeZ = 0.025f;
        [SerializeField, Min(0.5f)] private float bobFrequency = 5.5f;
        [SerializeField] private float bobPitchDegrees = 10f;
        [SerializeField] private float bobRollDegrees = 6f;

        private static readonly int EatingHash = Animator.StringToHash("Eating");

        private bool isConsuming;
        private bool waitingForRelease;
        private float consumeElapsed;
        private int startedSlotIndex = -1;
        private int startedItemId = -1;
        private bool hasAnimatorEatingBool;

        public bool IsConsuming => isConsuming;
        public float ConsumeProgress => isConsuming ? Mathf.Clamp01(consumeElapsed / Mathf.Max(0.1f, consumeDuration)) : 0f;
        public event Action<ItemData, int, int, int> OnItemConsumed;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();
        }

        private void OnDisable()
        {
            CancelConsume();
        }

        private void ResolveReferences()
        {
            if (playerController == null) playerController = GetComponent<DucThanh.PlayerController>();
            if (playerStats == null) playerStats = GetComponent<DucThanh.PlayerStats>();
            if (statProvider == null) statProvider = GetComponent<PlayerStatProvider>();
            if (heldItemSwing == null) heldItemSwing = GetComponentInChildren<HeldItemSwing>(true);
            if (animator == null) animator = playerController != null ? playerController.Animator : GetComponentInChildren<Animator>(true);

            if (eatParticles == null)
            {
                foreach (var ps in GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (ps.name.IndexOf("Eat", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        eatParticles = ps;
                        break;
                    }
                }
            }

            if (eatAudioSource == null)
            {
                foreach (var src in GetComponentsInChildren<AudioSource>(true))
                {
                    if (src.name.IndexOf("Eat", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        eatAudioSource = src;
                        break;
                    }
                }
            }

            hasAnimatorEatingBool = false;
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                var parameters = animator.parameters;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (parameters[i].nameHash == EatingHash && parameters[i].type == AnimatorControllerParameterType.Bool)
                    {
                        hasAnimatorEatingBool = true;
                        break;
                    }
                }
            }
        }

        private static bool IsRightMouseHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.rightButton.isPressed;
#else
            return Input.GetMouseButton(1);
#endif
        }

        private bool IsGameplayBlocked()
        {
            if (Time.timeScale == 0f || Cursor.lockState != CursorLockMode.Locked) return true;
            if (playerStats != null && playerStats.IsDead) return true;
            if (UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked) return true;
            return false;
        }

        private void Update()
        {
            bool rmbHeld = IsRightMouseHeld();
            if (!rmbHeld)
            {
                waitingForRelease = false;
                if (isConsuming) CancelConsume();
                return;
            }

            if (IsGameplayBlocked())
            {
                if (isConsuming) CancelConsume();
                return;
            }

            if (!isConsuming)
            {
                if (waitingForRelease) return;
                TryBeginConsume();
                return;
            }

            // Validate the same food item is still selected in the same slot throughout the 1.5s hold.
            var hotbar = HotbarManager.Instance;
            var currentItem = hotbar != null ? hotbar.GetSelectedItem() : null;
            if (hotbar == null || currentItem == null ||
                hotbar.SelectedInventoryIndex != startedSlotIndex ||
                currentItem.id != startedItemId ||
                statProvider == null || !statProvider.IsSelectedItemConsumable())
            {
                CancelConsume();
                return;
            }

            consumeElapsed += Time.deltaTime;
            if (consumeElapsed >= consumeDuration)
            {
                CompleteConsume(currentItem);
            }
        }

        private void LateUpdate()
        {
            if (!isConsuming || heldItemSwing == null) return;

            Transform socket = heldItemSwing.GetSocketTransform();
            if (socket == null) return;

            Vector3 restPos = heldItemSwing.RestingPosition;
            Quaternion restRot = heldItemSwing.RestingRotation;

            float blend = Mathf.Clamp01(consumeElapsed / Mathf.Max(0.02f, poseBlendDuration));
            float smoothBlend = blend * blend * (3f - 2f * blend);

            // Continuous Minecraft-style up/down & slight nibble bobbing in lower-center screen
            float phase = consumeElapsed * bobFrequency * Mathf.PI * 2f;
            float bobSin = Mathf.Sin(phase);
            float bobCos = Mathf.Cos(phase);

            Vector3 bobPos = new Vector3(
                0f,
                bobSin * bobAmplitudeY * smoothBlend,
                bobCos * bobAmplitudeZ * smoothBlend
            );

            Vector3 targetEuler = lowerCenterEulerOffset * smoothBlend + new Vector3(
                bobSin * bobPitchDegrees * smoothBlend,
                0f,
                bobCos * bobRollDegrees * smoothBlend
            );

            socket.localPosition = restPos + lowerCenterPosOffset * smoothBlend + bobPos;
            socket.localRotation = Quaternion.Euler(targetEuler) * restRot;
        }

        private void TryBeginConsume()
        {
            if (isConsuming) return;
            if (statProvider == null || !statProvider.IsSelectedItemConsumable()) return;
            if (playerController != null && playerController.IsAttacking) return;

            var hotbar = HotbarManager.Instance;
            var selected = hotbar != null ? hotbar.GetSelectedItem() : null;
            if (hotbar == null || selected == null) return;

            isConsuming = true;
            consumeElapsed = 0f;
            startedSlotIndex = hotbar.SelectedInventoryIndex;
            startedItemId = selected.id;

            if (playerController != null) playerController.IsConsuming = true;
            if (heldItemSwing != null) heldItemSwing.ExternalOverrideActive = true;
            if (hasAnimatorEatingBool && animator != null) animator.SetBool(EatingHash, true);

            if (eatParticles != null && !eatParticles.isPlaying) eatParticles.Play();
            if (eatAudioSource != null && eatAudioSource.clip != null && !eatAudioSource.isPlaying)
            {
                eatAudioSource.loop = true;
                eatAudioSource.Play();
            }
        }

        private void CompleteConsume(ItemData consumedItem)
        {
            int heal = 0, stamina = 0, hunger = 0;
            bool consumed = statProvider != null && statProvider.TryConsumeSelected(out heal, out stamina, out hunger);
            EndConsumeVisuals();

            if (requireReleaseForNextConsume) waitingForRelease = true;

            if (!consumed) return;

            if (playerStats != null)
            {
                if (heal > 0) playerStats.ApplyHealing(heal);
                if (stamina > 0) playerStats.ModifyStamina(stamina);
                if (hunger > 0) playerStats.ModifyHunger(hunger);
            }

            OnItemConsumed?.Invoke(consumedItem, heal, stamina, hunger);
        }

        public void CancelConsume()
        {
            if (!isConsuming) return;
            EndConsumeVisuals();
        }

        private void EndConsumeVisuals()
        {
            isConsuming = false;
            consumeElapsed = 0f;
            startedSlotIndex = -1;
            startedItemId = -1;

            if (heldItemSwing != null)
            {
                Transform socket = heldItemSwing.GetSocketTransform();
                if (socket != null)
                {
                    socket.localPosition = heldItemSwing.RestingPosition;
                    socket.localRotation = heldItemSwing.RestingRotation;
                }
                heldItemSwing.ExternalOverrideActive = false;
            }

            if (playerController != null) playerController.IsConsuming = false;
            if (hasAnimatorEatingBool && animator != null) animator.SetBool(EatingHash, false);
            if (eatParticles != null && eatParticles.isPlaying) eatParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (eatAudioSource != null && eatAudioSource.isPlaying) eatAudioSource.Stop();
        }
    }
}
