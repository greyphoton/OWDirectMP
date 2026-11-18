using System;
using System.Collections.Generic;

namespace OWDirectMP.Shared
{
    public struct NetVec3
    {
        public static readonly NetVec3 Zero = new NetVec3(0f, 0f, 0f);

        public float X;
        public float Y;
        public float Z;

        public NetVec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    public struct NetQuat
    {
        public float X;
        public float Y;
        public float Z;
        public float W;

        public NetQuat(float x, float y, float z, float w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }

        public static NetQuat Identity => new NetQuat(0f, 0f, 0f, 1f);
    }

    [Flags]
    public enum PlayerStateFlags : byte
    {
        None = 0,
        JetpackOn = 1 << 0,
        FlashlightOn = 1 << 1,
        IsDead = 1 << 2,
        InShip = 1 << 3,
        AtFlightConsole = 1 << 4,
        WearingSuit = 1 << 5,
        OnRaft = 1 << 6,
        LanternFocused = 1 << 7
    }

    public enum WorldObjectKind : byte
    {
        Door = 1,
        NomaiSlot = 2,
        Campfire = 3,
        Elevator = 4,
        DreamCandle = 5,
        GhostDoor = 6,
        RaftCarrier = 7,
        DreamObjectProjector = 8,
        DreamProjection = 9,
        RaftDock = 10,
        ShipHatch = 11,
        ShipTractorBeam = 12,
        GhostElevator = 13,
        PrisonCellElevator = 14,
        WineCellarSwitch = 15,
        TorchProjector = 16,
        NomaiMultiPartDoor = 17,
        SlideProjector = 18,
        LinearElevator = 19,
        NomaiElevator = 20,
        DreamTorch = 21,
        OldDreamCandle = 22,
        HauntedCandle = 23,
        NomaiGateway = 24,
        Sarcophagus = 25,
        EclipseCode = 26,
        RotaryDial = 27
    }

    public enum PlayerActionType : byte
    {
        ShareAid = 1,
        SharedLoopRestart = 2,
        SpawnFriend = 3
    }

    public sealed class PlayerInfo
    {
        public uint PlayerId { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public sealed class JoinRequestPacket
    {
        public ushort ProtocolVersion { get; set; } = ProtocolConstants.ProtocolVersion;
        public string ModVersion { get; set; } = ProtocolConstants.ModVersion;
        public string PlayerName { get; set; } = "Hatchling";
        public bool IsHeadlessBot { get; set; }
        public string WorldHash { get; set; } = string.Empty;
    }

    public sealed class JoinResponsePacket
    {
        public bool Accepted { get; set; }
        public uint AssignedPlayerId { get; set; }
        public string RejectReason { get; set; } = string.Empty;
        public float CurrentLoopElapsed { get; set; }
        public int LoopCount { get; set; }
        public List<PlayerInfo> ExistingPlayers { get; set; } = new List<PlayerInfo>();
    }

    public sealed class PlayerJoinedPacket
    {
        public uint PlayerId { get; set; }
        public string PlayerName { get; set; } = string.Empty;
    }

    public sealed class PlayerLeftPacket
    {
        public uint PlayerId { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    public sealed class PlayerStatePacket
    {
        public uint PlayerId { get; set; }
        public int RefBodyId { get; set; } = -1;
        public NetVec3 Position { get; set; }
        public NetQuat Rotation { get; set; } = NetQuat.Identity;
        public NetVec3 Velocity { get; set; }
        public PlayerStateFlags Flags { get; set; }
        public float CameraPitch { get; set; }
        public NetVec3 AngularVelocity { get; set; }
    }

    public sealed class ShipStatePacket
    {
        public uint PlayerId { get; set; }
        public int RefBodyId { get; set; } = -1;
        public NetVec3 Position { get; set; }
        public NetQuat Rotation { get; set; } = NetQuat.Identity;
        public NetVec3 Velocity { get; set; }
        public bool ThrustersActive { get; set; }
        public NetVec3 AngularVelocity { get; set; }
    }

    public sealed class TimeLoopSyncPacket
    {
        public float ElapsedSeconds { get; set; }
        public int LoopCount { get; set; }
        public bool ForceRestart { get; set; }
    }

    public sealed class ChatMessagePacket
    {
        public uint PlayerId { get; set; }
        public string SenderName { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
    }

    public sealed class PingPongPacket
    {
        public long TimestampMs { get; set; }
    }

    public sealed class DisconnectPacket
    {
        public string Reason { get; set; } = string.Empty;
    }

    public sealed class ShipLogFactRevealedPacket
    {
        public List<string> FactIds { get; set; } = new List<string>();
        public bool ShowNotification { get; set; } = true;
    }

    public sealed class WorldObjectStatePacket
    {
        public WorldObjectKind Kind { get; set; }
        public string ObjectPath { get; set; } = string.Empty;
        public string TargetPath { get; set; } = string.Empty;
        public int StateValue { get; set; }
        public bool Immediate { get; set; }
    }

    public sealed class RaftSyncPacket
    {
        public string RaftPath { get; set; } = string.Empty;
        public int RefBodyId { get; set; } = -1;
        public NetVec3 Position { get; set; }
        public NetQuat Rotation { get; set; } = NetQuat.Identity;
        public NetVec3 Velocity { get; set; }
        public NetVec3 AngularVelocity { get; set; }
    }

    public sealed class ItemSocketSyncPacket
    {
        public string SocketPath { get; set; } = string.Empty;
        public string ItemPath { get; set; } = string.Empty;
        public bool IsSocketed { get; set; }
    }

    public sealed class PassengerSyncPacket
    {
        public uint PassengerPlayerId { get; set; }
        public uint HostShipPlayerId { get; set; }
        public bool IsPassenger { get; set; }
        public NetVec3 LocalSeatPos { get; set; }
    }

    public sealed class WorldStateSnapshotPacket
    {
        public List<string> RevealedFacts { get; set; } = new List<string>();
        public List<WorldObjectStatePacket> ObjectStates { get; set; } = new List<WorldObjectStatePacket>();
        public List<ItemSocketSyncPacket> ItemSockets { get; set; } = new List<ItemSocketSyncPacket>();
        public List<RaftSyncPacket> Rafts { get; set; } = new List<RaftSyncPacket>();
        public List<ShipDamageStatePacket> ShipDamageStates { get; set; } = new List<ShipDamageStatePacket>();
    }

    public sealed class ProbeStatePacket
    {
        public uint PlayerId { get; set; }
        public bool IsLaunched { get; set; }
        public bool IsAnchored { get; set; }
        public int RefBodyId { get; set; } = -1;
        public NetVec3 Position { get; set; }
        public NetQuat Rotation { get; set; } = NetQuat.Identity;
        public NetQuat CameraRotation { get; set; } = NetQuat.Identity;
        public bool LightActive { get; set; } = true;
    }

    public sealed class PlayerActionPacket
    {
        public uint SourcePlayerId { get; set; }
        public uint TargetPlayerId { get; set; }
        public PlayerActionType ActionType { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public sealed class GhostSyncPacket
    {
        public uint OwnerPlayerId { get; set; }
        public uint TargetPlayerId { get; set; }
        public string GhostPath { get; set; } = string.Empty;
        public int RefBodyId { get; set; } = -1;
        public NetVec3 Position { get; set; }
        public NetQuat Rotation { get; set; } = NetQuat.Identity;
        public byte ActionState { get; set; }
        public float LanternFocus { get; set; }
        public bool LanternConcealed { get; set; }
        public bool GrabbingTarget { get; set; }
    }

    public sealed class ReadyStatePacket
    {
        public uint PlayerId { get; set; }
        public bool IsReady { get; set; }
        public string SceneName { get; set; } = string.Empty;
    }

    public sealed class TimeScaleSyncPacket
    {
        public float TargetTimeScale { get; set; } = 1.0f;
        public float DurationSeconds { get; set; }
    }

    public sealed class WorldHashCheckPacket
    {
        public bool Matches { get; set; }
        public string ServerHash { get; set; } = string.Empty;
    }

    public enum AuthorityDomain : byte
    {
        World = 0,
        Hazards = 1,
        Quantum = 2,
        Ship = 3,
        Sector = 4
    }

    public sealed class AuthorityLeasePacket
    {
        public uint AuthorityPlayerId { get; set; }
        public byte DomainType { get; set; }
        public string TargetId { get; set; } = string.Empty;
    }

    public enum ItemCarryMode : byte
    {
        Dropped = 0,
        Carried = 1,
        Socketed = 2
    }

    public sealed class ItemCarryStatePacket
    {
        public string ItemId { get; set; } = string.Empty;
        public uint CarrierPlayerId { get; set; }
        public ItemCarryMode CarryMode { get; set; }
        public int RefBodyId { get; set; } = -1;
        public NetVec3 LocalPosition { get; set; }
        public NetQuat LocalRotation { get; set; } = NetQuat.Identity;
        public string SocketPath { get; set; } = string.Empty;
    }

    public sealed class ShipDamageStatePacket
    {
        public uint PlayerId { get; set; }
        public string ComponentPath { get; set; } = string.Empty;
        public float DamageFraction { get; set; }
        public bool IsDestroyed { get; set; }
        public byte DamageType { get; set; }
    }

    public sealed class HazardEventPacket
    {
        public uint SourcePlayerId { get; set; }
        public byte HazardType { get; set; }
        public string HazardId { get; set; } = string.Empty;
        public int StateValue { get; set; }
        public NetVec3 Position { get; set; }
        public NetVec3 Velocity { get; set; }
    }

    public sealed class QuantumStatePacket
    {
        public string QuantumId { get; set; } = string.Empty;
        public int CurrentLocationIndex { get; set; }
        public bool IsObserved { get; set; }
        public uint ObserverPlayerId { get; set; }
        public NetVec3 Position { get; set; }
        public NetQuat Rotation { get; set; } = NetQuat.Identity;
    }

    public enum EyeSequencePhase : byte
    {
        AboardVessel = 0,
        WarpedToSurface = 1,
        Observatory = 2,
        ForestOfGalaxies = 3,
        ForestIsDark = 4,
        InstrumentHunt = 5,
        JamSession = 6
    }

    public sealed class EyePhasePacket
    {
        public uint PlayerId { get; set; }
        public EyeSequencePhase Phase { get; set; }
        public int SubPhaseData { get; set; }
        public string ExtraData { get; set; } = string.Empty;
    }

    public sealed class AddonCustomMessagePacket
    {
        public string AddonName { get; set; } = string.Empty;
        public string MessageType { get; set; } = string.Empty;
        public uint SenderPlayerId { get; set; }
        public uint TargetPlayerId { get; set; }
        public byte[] Payload { get; set; } = Array.Empty<byte>();
    }
}
