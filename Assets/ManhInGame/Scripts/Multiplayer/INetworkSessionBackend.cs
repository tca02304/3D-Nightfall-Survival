using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;

namespace Nightfall.Multiplayer
{
    public enum MultiplayerConnectionState
    {
        Offline,
        Connecting,
        InRoom,
        Disconnecting,
        Error
    }

    public enum MultiplayerSessionMode
    {
        Shared,
        Host,
        Client
    }

    public enum PlayerInputButton
    {
        Sprint = 0,
        Jump = 1,
        AttackPressed = 2,
        AttackHeld = 3
    }

    /// <summary>
    /// Authoritative per-tick input struct collected ONLY on the local HasInputAuthority machine
    /// via NetworkRunner OnInput and consumed inside FixedUpdateNetwork().
    /// </summary>
    public struct PlayerNetworkInputData : INetworkInput
    {
        public Vector2 moveInput;
        public float lookYaw;
        public float lookPitch;
        public NetworkButtons buttons;
    }

    [Serializable]
    public struct NetworkPlayerSummary
    {
        public int playerId;
        public string nickname;
        public int colorIndex;
        public bool isLocal;
        public bool isHost;
        public bool isReady;
    }

    [Serializable]
    public struct PlayerNetworkStateSnapshot
    {
        public int playerId;
        public Vector3 position;
        public float yaw;
        public float pitch;
        public float moveSpeed;
        public bool grounded;
        public bool jumping;
        public bool consuming;
        public bool isDead;
        public int heldItemId;
        public int helmetId;
        public int torsoId;
        public int pantsId;
        public int bootsId;
        public int attackSequence;
        public int attackComboIndex;
    }

    /// <summary>
    /// Transport abstraction so Nightfall's Room UI, Player Authority Bridge, and World Pickup Sync
    /// remain completely decoupled from any specific networking SDK version (no NGO/Fusion dual-control).
    /// </summary>
    public interface INetworkSessionBackend
    {
        string BackendName { get; }
        bool IsSdkInstalled { get; }
        bool HasValidAppConfiguration { get; }
        string ConfigurationWarning { get; }
        MultiplayerConnectionState State { get; }
        string CurrentRoomName { get; }
        int LocalPlayerId { get; }
        bool LocalIsReady { get; }
        int MapSeed { get; }
        IReadOnlyList<NetworkPlayerSummary> Players { get; }

        event Action<MultiplayerConnectionState, string> OnStateChanged;
        event Action<IReadOnlyList<NetworkPlayerSummary>> OnPlayersChanged;
        event Action<string> OnPickupClaimedRemote;

        void CreateOrJoinRoom(string roomName, string nickname, MultiplayerSessionMode mode, int maxPlayers);
        void LeaveRoom();
        Task LeaveRoomAsync();
        void SetLocalPlayerColor(int colorIndex);
        void SetLocalPlayerReady(bool isReady);
        void BroadcastPickupClaim(string pickupKey);
        void LoadGameplayScene(string sceneName);
    }
}
