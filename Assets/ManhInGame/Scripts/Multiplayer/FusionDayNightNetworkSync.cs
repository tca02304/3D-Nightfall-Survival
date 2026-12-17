using System.Collections.Generic;
using DucThanh;
using Fusion;
using UnityEngine;

namespace Nightfall.Multiplayer
{
    /// <summary>
    /// Scene NetworkBehaviour attached alongside DayNightController in GamePlay.unity.
    /// Stores authoritative Time of Day & Day count in [Networked] properties on StateAuthority (Host),
    /// accepts [Rpc(RpcSources.All, RpcTargets.StateAuthority)] when ANY player (Host or Client) holds/releases key M,
    /// and drives synchronized clock UI + Sun/Moon/Skybox rotation smoothly across all screens.
    /// Completely dormant in Single-player (when Object == null).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class FusionDayNightNetworkSync : NetworkBehaviour
    {
        [Networked] public float NetTimeOfDay { get; set; }
        [Networked] public int NetCurrentDay { get; set; }
        [Networked] public float NetTotalElapsedHours { get; set; }
        [Networked] public NetworkBool NetIsFastForwardActive { get; set; }

        private DayNightController dayNightController;
        private readonly Dictionary<PlayerRef, double> activeHoldExpirations = new Dictionary<PlayerRef, double>();
        private readonly List<PlayerRef> expiredPlayersScratch = new List<PlayerRef>();

        private bool lastSentHoldState;
        private float nextHoldHeartbeatTime;
        private float smoothedTotalHours = -1f;

        public bool IsNetworkActive => Object != null && Object.IsValid && Runner != null && Runner.IsRunning;

        public override void Spawned()
        {
            ResolveDayNightController();
            activeHoldExpirations.Clear();
            lastSentHoldState = false;
            nextHoldHeartbeatTime = 0f;

            if (dayNightController != null)
                dayNightController.AttachNetworkSync(this);

            if (Object.HasStateAuthority)
            {
                int initDay = dayNightController != null ? Mathf.Max(1, dayNightController.CurrentDay) : 1;
                float initHour = dayNightController != null ? Mathf.Clamp(dayNightController.CurrentHour, 0f, 23.9999f) : 8f;
                NetCurrentDay = initDay;
                NetTimeOfDay = initHour;
                NetTotalElapsedHours = (initDay - 1) * 24f + initHour;
                NetIsFastForwardActive = false;
                smoothedTotalHours = NetTotalElapsedHours;
            }
            else
            {
                smoothedTotalHours = NetTotalElapsedHours;
                if (dayNightController != null)
                    dayNightController.ApplyNetworkedTime(NetTimeOfDay, Mathf.Max(1, NetCurrentDay), NetIsFastForwardActive);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            activeHoldExpirations.Clear();
            lastSentHoldState = false;
            if (dayNightController != null)
                dayNightController.DetachNetworkSync(this);
        }

        private void ResolveDayNightController()
        {
            if (dayNightController == null)
                dayNightController = GetComponent<DayNightController>() ?? DayNightController.Instance ?? FindFirstObjectByType<DayNightController>();
        }

        private void Update()
        {
            if (!IsNetworkActive)
                return;

            ResolveDayNightController();
            if (dayNightController == null)
                return;

            bool uiBlocked = UIManager.Instance != null && UIManager.Instance.IsGameplayInputBlocked;
            dayNightController.ReadLocalTimeInputKeys(uiBlocked, out bool holdFastForward, out bool skipToNextDayPressed);

            if (holdFastForward != lastSentHoldState || (holdFastForward && Time.unscaledTime >= nextHoldHeartbeatTime))
            {
                lastSentHoldState = holdFastForward;
                nextHoldHeartbeatTime = Time.unscaledTime + 0.45f;
                RPC_SetFastForwardHold(Runner.LocalPlayer, holdFastForward);
            }

            if (skipToNextDayPressed)
            {
                RPC_SkipToNextDay();
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (!IsNetworkActive || !Object.HasStateAuthority)
                return;

            ResolveDayNightController();
            if (dayNightController == null)
                return;

            PruneFastForwardHolders();
            bool fastForward = dayNightController.IsFastForwardEnabled && activeHoldExpirations.Count > 0;
            NetIsFastForwardActive = fastForward;

            if (!dayNightController.IsTimePaused && dayNightController.RealSecondsPerInGameHour > 0f)
            {
                float speedMultiplier = fastForward ? Mathf.Max(1f, dayNightController.FastForwardMultiplier) : 1f;
                float hoursElapsed = (Runner.DeltaTime / dayNightController.RealSecondsPerInGameHour) * speedMultiplier;
                AdvanceAuthoritativeHours(NetTotalElapsedHours + hoursElapsed);
            }
        }

        public override void Render()
        {
            if (!IsNetworkActive)
                return;

            ResolveDayNightController();
            if (dayNightController == null)
                return;

            float targetTotal = NetTotalElapsedHours;
            if (smoothedTotalHours < 0f || Mathf.Abs(targetTotal - smoothedTotalHours) > 0.45f)
            {
                smoothedTotalHours = targetTotal;
            }
            else
            {
                float rate = dayNightController.RealSecondsPerInGameHour > 0f
                    ? (1f / dayNightController.RealSecondsPerInGameHour) * (NetIsFastForwardActive ? Mathf.Max(1f, dayNightController.FastForwardMultiplier) : 1f)
                    : 0f;
                float predicted = smoothedTotalHours + rate * Time.deltaTime;
                smoothedTotalHours = Mathf.Lerp(predicted, targetTotal, 1f - Mathf.Exp(-14f * Time.deltaTime));
            }

            int displayDay = Mathf.Max(1, 1 + Mathf.FloorToInt(smoothedTotalHours / 24f));
            float displayHour = Mathf.Repeat(smoothedTotalHours, 24f);
            dayNightController.ApplyNetworkedTime(displayHour, displayDay, NetIsFastForwardActive);
        }

        private void AdvanceAuthoritativeHours(float newTotalHours)
        {
            NetTotalElapsedHours = Mathf.Max(0f, newTotalHours);
            int day = 1 + Mathf.FloorToInt(NetTotalElapsedHours / 24f);
            float hour = NetTotalElapsedHours - (day - 1) * 24f;
            NetCurrentDay = Mathf.Max(1, day);
            NetTimeOfDay = Mathf.Clamp(hour, 0f, 23.9999f);
        }

        private void PruneFastForwardHolders()
        {
            if (activeHoldExpirations.Count == 0)
                return;

            double now = Time.unscaledTimeAsDouble;
            expiredPlayersScratch.Clear();
            foreach (var kvp in activeHoldExpirations)
            {
                bool stillConnected = false;
                if (Runner != null)
                {
                    foreach (PlayerRef active in Runner.ActivePlayers)
                    {
                        if (active == kvp.Key) { stillConnected = true; break; }
                    }
                }
                if (!stillConnected || now > kvp.Value)
                    expiredPlayersScratch.Add(kvp.Key);
            }

            for (int i = 0; i < expiredPlayersScratch.Count; i++)
                activeHoldExpirations.Remove(expiredPlayersScratch[i]);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_SetFastForwardHold(PlayerRef requester, NetworkBool isHolding)
        {
            if (!Object.HasStateAuthority)
                return;

            if (isHolding)
                activeHoldExpirations[requester] = Time.unscaledTimeAsDouble + 1.25;
            else
                activeHoldExpirations.Remove(requester);

            NetIsFastForwardActive = dayNightController != null &&
                                     dayNightController.IsFastForwardEnabled &&
                                     activeHoldExpirations.Count > 0;
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_SkipToNextDay()
        {
            if (!Object.HasStateAuthority)
                return;

            ResolveDayNightController();
            if (dayNightController != null && !dayNightController.AreDebugKeysEnabled)
                return;

            int nextDay = Mathf.Max(1, NetCurrentDay) + 1;
            float targetTotal = (nextDay - 1) * 24f + 6f;
            AdvanceAuthoritativeHours(targetTotal);
        }
    }
}
