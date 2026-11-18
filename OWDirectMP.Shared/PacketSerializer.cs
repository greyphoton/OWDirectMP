using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OWDirectMP.Shared
{
    public readonly struct FramedPacket
    {
        public PacketType Type { get; }
        public byte[] Payload { get; }

        public FramedPacket(PacketType type, byte[] payload)
        {
            Type = type;
            Payload = payload;
        }
    }

    public static class PacketSerializer
    {
        public static byte[] SerializeJoinRequest(JoinRequestPacket pkt) => Frame(PacketType.JoinRequest, w =>
        {
            w.Write(pkt.ProtocolVersion);
            WriteString(w, pkt.ModVersion, 32);
            WriteString(w, pkt.PlayerName, ProtocolConstants.MaxNameLength);
            w.Write(pkt.IsHeadlessBot);
            WriteString(w, pkt.WorldHash, 64);
        });

        public static JoinRequestPacket DeserializeJoinRequest(byte[] payload) => Read(payload, r =>
        {
            var pkt = new JoinRequestPacket
            {
                ProtocolVersion = r.ReadUInt16(),
                ModVersion = ReadString(r, 32),
                PlayerName = ReadString(r, ProtocolConstants.MaxNameLength)
            };
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                pkt.IsHeadlessBot = r.ReadBoolean();
            }
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                pkt.WorldHash = ReadString(r, 64);
            }
            return pkt;
        });

        public static byte[] SerializeJoinResponse(JoinResponsePacket pkt) => Frame(PacketType.JoinResponse, w =>
        {
            w.Write(pkt.Accepted);
            w.Write(pkt.AssignedPlayerId);
            WriteString(w, pkt.RejectReason, 128);
            w.Write(pkt.CurrentLoopElapsed);
            w.Write(pkt.LoopCount);
            int count = pkt.ExistingPlayers?.Count ?? 0;
            w.Write((ushort)Math.Min(count, 256));
            if (pkt.ExistingPlayers != null)
            {
                for (int i = 0; i < Math.Min(count, 256); i++)
                {
                    w.Write(pkt.ExistingPlayers[i].PlayerId);
                    WriteString(w, pkt.ExistingPlayers[i].Name, ProtocolConstants.MaxNameLength);
                }
            }
        });

        public static JoinResponsePacket DeserializeJoinResponse(byte[] payload) => Read(payload, r =>
        {
            var pkt = new JoinResponsePacket
            {
                Accepted = r.ReadBoolean(),
                AssignedPlayerId = r.ReadUInt32(),
                RejectReason = ReadString(r, 128),
                CurrentLoopElapsed = r.ReadSingle(),
                LoopCount = r.ReadInt32()
            };
            ushort count = r.ReadUInt16();
            pkt.ExistingPlayers = new List<PlayerInfo>(count);
            for (int i = 0; i < count; i++)
            {
                pkt.ExistingPlayers.Add(new PlayerInfo
                {
                    PlayerId = r.ReadUInt32(),
                    Name = ReadString(r, ProtocolConstants.MaxNameLength)
                });
            }
            return pkt;
        });

        public static byte[] SerializePlayerJoined(PlayerJoinedPacket pkt) => Frame(PacketType.PlayerJoined, w =>
        {
            w.Write(pkt.PlayerId);
            WriteString(w, pkt.PlayerName, ProtocolConstants.MaxNameLength);
        });

        public static PlayerJoinedPacket DeserializePlayerJoined(byte[] payload) => Read(payload, r => new PlayerJoinedPacket
        {
            PlayerId = r.ReadUInt32(),
            PlayerName = ReadString(r, ProtocolConstants.MaxNameLength)
        });

        public static byte[] SerializePlayerLeft(PlayerLeftPacket pkt) => Frame(PacketType.PlayerLeft, w =>
        {
            w.Write(pkt.PlayerId);
            WriteString(w, pkt.Reason, 128);
        });

        public static PlayerLeftPacket DeserializePlayerLeft(byte[] payload) => Read(payload, r => new PlayerLeftPacket
        {
            PlayerId = r.ReadUInt32(),
            Reason = ReadString(r, 128)
        });

        public static byte[] SerializePlayerState(PlayerStatePacket pkt) => Frame(PacketType.PlayerState, w =>
        {
            w.Write(pkt.PlayerId);
            w.Write(pkt.RefBodyId);
            WriteVec3(w, pkt.Position);
            WriteQuat(w, pkt.Rotation);
            WriteVec3(w, pkt.Velocity);
            w.Write((byte)pkt.Flags);
            w.Write(pkt.CameraPitch);
            WriteVec3(w, pkt.AngularVelocity);
        });

        public static PlayerStatePacket DeserializePlayerState(byte[] payload) => Read(payload, r =>
        {
            var pkt = new PlayerStatePacket
            {
                PlayerId = r.ReadUInt32(),
                RefBodyId = r.ReadInt32(),
                Position = ReadVec3(r),
                Rotation = ReadQuat(r),
                Velocity = ReadVec3(r),
                Flags = (PlayerStateFlags)r.ReadByte()
            };
            if (r.BaseStream.Position + sizeof(float) <= r.BaseStream.Length)
            {
                pkt.CameraPitch = r.ReadSingle();
            }
            if (r.BaseStream.Position + sizeof(float) * 3 <= r.BaseStream.Length)
            {
                pkt.AngularVelocity = ReadVec3(r);
            }
            return pkt;
        });

        public static byte[] SerializeShipState(ShipStatePacket pkt) => Frame(PacketType.ShipState, w =>
        {
            w.Write(pkt.PlayerId);
            w.Write(pkt.RefBodyId);
            WriteVec3(w, pkt.Position);
            WriteQuat(w, pkt.Rotation);
            WriteVec3(w, pkt.Velocity);
            w.Write(pkt.ThrustersActive);
            WriteVec3(w, pkt.AngularVelocity);
        });

        public static ShipStatePacket DeserializeShipState(byte[] payload) => Read(payload, r =>
        {
            var pkt = new ShipStatePacket
            {
                PlayerId = r.ReadUInt32(),
                RefBodyId = r.ReadInt32(),
                Position = ReadVec3(r),
                Rotation = ReadQuat(r),
                Velocity = ReadVec3(r),
                ThrustersActive = r.ReadBoolean()
            };
            if (r.BaseStream.Position + sizeof(float) * 3 <= r.BaseStream.Length)
            {
                pkt.AngularVelocity = ReadVec3(r);
            }
            return pkt;
        });

        public static byte[] SerializeTimeLoopSync(TimeLoopSyncPacket pkt) => Frame(PacketType.TimeLoopSync, w =>
        {
            w.Write(pkt.ElapsedSeconds);
            w.Write(pkt.LoopCount);
            w.Write(pkt.ForceRestart);
        });

        public static TimeLoopSyncPacket DeserializeTimeLoopSync(byte[] payload) => Read(payload, r => new TimeLoopSyncPacket
        {
            ElapsedSeconds = r.ReadSingle(),
            LoopCount = r.ReadInt32(),
            ForceRestart = r.ReadBoolean()
        });

        public static byte[] SerializeChatMessage(ChatMessagePacket pkt) => Frame(PacketType.ChatMessage, w =>
        {
            w.Write(pkt.PlayerId);
            WriteString(w, pkt.SenderName, ProtocolConstants.MaxNameLength);
            WriteString(w, pkt.Text, ProtocolConstants.MaxChatLength);
        });

        public static ChatMessagePacket DeserializeChatMessage(byte[] payload) => Read(payload, r => new ChatMessagePacket
        {
            PlayerId = r.ReadUInt32(),
            SenderName = ReadString(r, ProtocolConstants.MaxNameLength),
            Text = ReadString(r, ProtocolConstants.MaxChatLength)
        });

        public static byte[] SerializePing(PingPongPacket pkt) => Frame(PacketType.Ping, w =>
        {
            w.Write(pkt.TimestampMs);
        });

        public static byte[] SerializePong(PingPongPacket pkt) => Frame(PacketType.Pong, w =>
        {
            w.Write(pkt.TimestampMs);
        });

        public static PingPongPacket DeserializePingPong(byte[] payload) => Read(payload, r => new PingPongPacket
        {
            TimestampMs = r.ReadInt64()
        });

        public static byte[] SerializeDisconnect(DisconnectPacket pkt) => Frame(PacketType.Disconnect, w =>
        {
            WriteString(w, pkt.Reason, 128);
        });

        public static DisconnectPacket DeserializeDisconnect(byte[] payload) => Read(payload, r => new DisconnectPacket
        {
            Reason = ReadString(r, 128)
        });

        public static byte[] SerializeShipLogFactRevealed(ShipLogFactRevealedPacket pkt) => Frame(PacketType.ShipLogFactRevealed, w =>
        {
            w.Write(pkt.ShowNotification);
            int count = pkt.FactIds?.Count ?? 0;
            w.Write((ushort)Math.Min(count, 4096));
            if (pkt.FactIds != null)
            {
                for (int i = 0; i < Math.Min(count, 4096); i++)
                    WriteString(w, pkt.FactIds[i], 128);
            }
        });

        public static ShipLogFactRevealedPacket DeserializeShipLogFactRevealed(byte[] payload) => Read(payload, r =>
        {
            var pkt = new ShipLogFactRevealedPacket
            {
                ShowNotification = r.ReadBoolean()
            };
            ushort count = r.ReadUInt16();
            pkt.FactIds = new List<string>(count);
            for (int i = 0; i < count; i++)
                pkt.FactIds.Add(ReadString(r, 128));
            return pkt;
        });

        public static byte[] SerializeWorldObjectState(WorldObjectStatePacket pkt) => Frame(PacketType.WorldObjectState, w =>
        {
            WriteWorldObject(w, pkt);
        });

        public static WorldObjectStatePacket DeserializeWorldObjectState(byte[] payload) => Read(payload, ReadWorldObject);

        public static byte[] SerializeWorldStateSnapshot(WorldStateSnapshotPacket pkt) => Frame(PacketType.WorldStateSnapshot, w =>
        {
            int factCount = pkt.RevealedFacts?.Count ?? 0;
            w.Write((ushort)Math.Min(factCount, 4096));
            if (pkt.RevealedFacts != null)
            {
                for (int i = 0; i < Math.Min(factCount, 4096); i++)
                    WriteString(w, pkt.RevealedFacts[i], 128);
            }

            int objCount = pkt.ObjectStates?.Count ?? 0;
            w.Write((ushort)Math.Min(objCount, 2048));
            if (pkt.ObjectStates != null)
            {
                for (int i = 0; i < Math.Min(objCount, 2048); i++)
                    WriteWorldObject(w, pkt.ObjectStates[i]);
            }

            int sockCount = pkt.ItemSockets?.Count ?? 0;
            w.Write((ushort)Math.Min(sockCount, 1024));
            if (pkt.ItemSockets != null)
            {
                for (int i = 0; i < Math.Min(sockCount, 1024); i++)
                    WriteItemSocket(w, pkt.ItemSockets[i]);
            }

            int raftCount = pkt.Rafts?.Count ?? 0;
            w.Write((ushort)Math.Min(raftCount, 256));
            if (pkt.Rafts != null)
            {
                for (int i = 0; i < Math.Min(raftCount, 256); i++)
                    WriteRaft(w, pkt.Rafts[i]);
            }

            int dmgCount = pkt.ShipDamageStates?.Count ?? 0;
            w.Write((ushort)Math.Min(dmgCount, 256));
            if (pkt.ShipDamageStates != null)
            {
                for (int i = 0; i < Math.Min(dmgCount, 256); i++)
                    WriteShipDamage(w, pkt.ShipDamageStates[i]);
            }
        });

        public static WorldStateSnapshotPacket DeserializeWorldStateSnapshot(byte[] payload) => Read(payload, r =>
        {
            var pkt = new WorldStateSnapshotPacket();
            ushort factCount = r.ReadUInt16();
            pkt.RevealedFacts = new List<string>(factCount);
            for (int i = 0; i < factCount; i++)
                pkt.RevealedFacts.Add(ReadString(r, 128));

            ushort objCount = r.ReadUInt16();
            pkt.ObjectStates = new List<WorldObjectStatePacket>(objCount);
            for (int i = 0; i < objCount; i++)
                pkt.ObjectStates.Add(ReadWorldObject(r));

            ushort sockCount = r.ReadUInt16();
            pkt.ItemSockets = new List<ItemSocketSyncPacket>(sockCount);
            for (int i = 0; i < sockCount; i++)
                pkt.ItemSockets.Add(ReadItemSocket(r));

            ushort raftCount = r.ReadUInt16();
            pkt.Rafts = new List<RaftSyncPacket>(raftCount);
            for (int i = 0; i < raftCount; i++)
                pkt.Rafts.Add(ReadRaft(r));

            if (r.BaseStream.Position + sizeof(ushort) <= r.BaseStream.Length)
            {
                ushort dmgCount = r.ReadUInt16();
                pkt.ShipDamageStates = new List<ShipDamageStatePacket>(dmgCount);
                for (int i = 0; i < dmgCount; i++)
                    pkt.ShipDamageStates.Add(ReadShipDamage(r));
            }

            return pkt;
        });

        public static byte[] SerializeRaftSync(RaftSyncPacket pkt) => Frame(PacketType.RaftSync, w => WriteRaft(w, pkt));

        public static RaftSyncPacket DeserializeRaftSync(byte[] payload) => Read(payload, ReadRaft);

        public static byte[] SerializeItemSocketSync(ItemSocketSyncPacket pkt) => Frame(PacketType.ItemSocketSync, w => WriteItemSocket(w, pkt));

        public static ItemSocketSyncPacket DeserializeItemSocketSync(byte[] payload) => Read(payload, ReadItemSocket);

        public static byte[] SerializePassengerSync(PassengerSyncPacket pkt) => Frame(PacketType.PassengerSync, w =>
        {
            w.Write(pkt.PassengerPlayerId);
            w.Write(pkt.HostShipPlayerId);
            w.Write(pkt.IsPassenger);
            WriteVec3(w, pkt.LocalSeatPos);
        });

        public static PassengerSyncPacket DeserializePassengerSync(byte[] payload) => Read(payload, r => new PassengerSyncPacket
        {
            PassengerPlayerId = r.ReadUInt32(),
            HostShipPlayerId = r.ReadUInt32(),
            IsPassenger = r.ReadBoolean(),
            LocalSeatPos = ReadVec3(r)
        });

        private static void WriteRaft(BinaryWriter w, RaftSyncPacket pkt)
        {
            WriteString(w, pkt.RaftPath, ProtocolConstants.MaxPathLength);
            w.Write(pkt.RefBodyId);
            WriteVec3(w, pkt.Position);
            WriteQuat(w, pkt.Rotation);
            WriteVec3(w, pkt.Velocity);
            WriteVec3(w, pkt.AngularVelocity);
        }

        private static RaftSyncPacket ReadRaft(BinaryReader r)
        {
            var pkt = new RaftSyncPacket
            {
                RaftPath = ReadString(r, ProtocolConstants.MaxPathLength),
                RefBodyId = r.ReadInt32(),
                Position = ReadVec3(r),
                Rotation = ReadQuat(r),
                Velocity = ReadVec3(r)
            };
            if (r.BaseStream.Position + sizeof(float) * 3 <= r.BaseStream.Length)
            {
                pkt.AngularVelocity = ReadVec3(r);
            }
            return pkt;
        }

        private static void WriteItemSocket(BinaryWriter w, ItemSocketSyncPacket pkt)
        {
            WriteString(w, pkt.SocketPath, ProtocolConstants.MaxPathLength);
            WriteString(w, pkt.ItemPath, ProtocolConstants.MaxPathLength);
            w.Write(pkt.IsSocketed);
        }

        private static ItemSocketSyncPacket ReadItemSocket(BinaryReader r) => new ItemSocketSyncPacket
        {
            SocketPath = ReadString(r, ProtocolConstants.MaxPathLength),
            ItemPath = ReadString(r, ProtocolConstants.MaxPathLength),
            IsSocketed = r.ReadBoolean()
        };

        private static void WriteShipDamage(BinaryWriter w, ShipDamageStatePacket pkt)
        {
            w.Write(pkt.PlayerId);
            WriteString(w, pkt.ComponentPath, ProtocolConstants.MaxPathLength);
            w.Write(pkt.DamageFraction);
            w.Write(pkt.IsDestroyed);
            w.Write(pkt.DamageType);
        }

        private static ShipDamageStatePacket ReadShipDamage(BinaryReader r)
        {
            return new ShipDamageStatePacket
            {
                PlayerId = r.ReadUInt32(),
                ComponentPath = ReadString(r, ProtocolConstants.MaxPathLength),
                DamageFraction = r.ReadSingle(),
                IsDestroyed = r.ReadBoolean(),
                DamageType = r.ReadByte()
            };
        }

        public static byte[] SerializeProbeState(ProbeStatePacket pkt) => Frame(PacketType.ProbeState, w =>
        {
            w.Write(pkt.PlayerId);
            w.Write(pkt.IsLaunched);
            w.Write(pkt.IsAnchored);
            w.Write(pkt.RefBodyId);
            WriteVec3(w, pkt.Position);
            WriteQuat(w, pkt.Rotation);
            WriteQuat(w, pkt.CameraRotation);
            w.Write(pkt.LightActive);
        });

        public static ProbeStatePacket DeserializeProbeState(byte[] payload) => Read(payload, r =>
        {
            var pkt = new ProbeStatePacket
            {
                PlayerId = r.ReadUInt32(),
                IsLaunched = r.ReadBoolean(),
                IsAnchored = r.ReadBoolean(),
                RefBodyId = r.ReadInt32(),
                Position = ReadVec3(r),
                Rotation = ReadQuat(r)
            };
            if (r.BaseStream.Position + sizeof(float) * 4 <= r.BaseStream.Length)
            {
                pkt.CameraRotation = ReadQuat(r);
            }
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                pkt.LightActive = r.ReadBoolean();
            }
            return pkt;
        });

        public static byte[] SerializePlayerAction(PlayerActionPacket pkt) => Frame(PacketType.PlayerAction, w =>
        {
            w.Write(pkt.SourcePlayerId);
            w.Write(pkt.TargetPlayerId);
            w.Write((byte)pkt.ActionType);
            WriteString(w, pkt.Message, 128);
        });

        public static PlayerActionPacket DeserializePlayerAction(byte[] payload) => Read(payload, r => new PlayerActionPacket
        {
            SourcePlayerId = r.ReadUInt32(),
            TargetPlayerId = r.ReadUInt32(),
            ActionType = (PlayerActionType)r.ReadByte(),
            Message = ReadString(r, 128)
        });

        public static byte[] SerializeGhostSync(GhostSyncPacket pkt) => Frame(PacketType.GhostSync, w =>
        {
            w.Write(pkt.OwnerPlayerId);
            w.Write(pkt.TargetPlayerId);
            WriteString(w, pkt.GhostPath, ProtocolConstants.MaxPathLength);
            w.Write(pkt.RefBodyId);
            WriteVec3(w, pkt.Position);
            WriteQuat(w, pkt.Rotation);
            w.Write(pkt.ActionState);
            w.Write(pkt.LanternFocus);
            w.Write(pkt.LanternConcealed);
            w.Write(pkt.GrabbingTarget);
        });

        public static GhostSyncPacket DeserializeGhostSync(byte[] payload) => Read(payload, r => new GhostSyncPacket
        {
            OwnerPlayerId = r.ReadUInt32(),
            TargetPlayerId = r.ReadUInt32(),
            GhostPath = ReadString(r, ProtocolConstants.MaxPathLength),
            RefBodyId = r.ReadInt32(),
            Position = ReadVec3(r),
            Rotation = ReadQuat(r),
            ActionState = r.ReadByte(),
            LanternFocus = r.ReadSingle(),
            LanternConcealed = r.ReadBoolean(),
            GrabbingTarget = r.ReadBoolean()
        });

        public static byte[] SerializeReadyState(ReadyStatePacket pkt) => Frame(PacketType.ReadyState, w =>
        {
            w.Write(pkt.PlayerId);
            w.Write(pkt.IsReady);
            WriteString(w, pkt.SceneName, 64);
        });

        public static ReadyStatePacket DeserializeReadyState(byte[] payload) => Read(payload, r => new ReadyStatePacket
        {
            PlayerId = r.ReadUInt32(),
            IsReady = r.ReadBoolean(),
            SceneName = ReadString(r, 64)
        });

        public static byte[] SerializeTimeScaleSync(TimeScaleSyncPacket pkt) => Frame(PacketType.TimeScaleSync, w =>
        {
            w.Write(pkt.TargetTimeScale);
            w.Write(pkt.DurationSeconds);
        });

        public static TimeScaleSyncPacket DeserializeTimeScaleSync(byte[] payload) => Read(payload, r => new TimeScaleSyncPacket
        {
            TargetTimeScale = r.ReadSingle(),
            DurationSeconds = r.ReadSingle()
        });

        public static byte[] SerializeWorldHashCheck(WorldHashCheckPacket pkt) => Frame(PacketType.WorldHashCheck, w =>
        {
            w.Write(pkt.Matches);
            WriteString(w, pkt.ServerHash, 64);
        });

        public static WorldHashCheckPacket DeserializeWorldHashCheck(byte[] payload) => Read(payload, r => new WorldHashCheckPacket
        {
            Matches = r.ReadBoolean(),
            ServerHash = ReadString(r, 64)
        });

        public static byte[] SerializeAuthorityLease(AuthorityLeasePacket pkt) => Frame(PacketType.AuthorityLease, w =>
        {
            w.Write(pkt.AuthorityPlayerId);
            w.Write(pkt.DomainType);
            WriteString(w, pkt.TargetId, 128);
        });

        public static AuthorityLeasePacket DeserializeAuthorityLease(byte[] payload) => Read(payload, r => new AuthorityLeasePacket
        {
            AuthorityPlayerId = r.ReadUInt32(),
            DomainType = r.ReadByte(),
            TargetId = ReadString(r, 128)
        });

        public static byte[] SerializeItemCarryState(ItemCarryStatePacket pkt) => Frame(PacketType.ItemCarryState, w =>
        {
            WriteString(w, pkt.ItemId, ProtocolConstants.MaxPathLength);
            w.Write(pkt.CarrierPlayerId);
            w.Write((byte)pkt.CarryMode);
            w.Write(pkt.RefBodyId);
            WriteVec3(w, pkt.LocalPosition);
            WriteQuat(w, pkt.LocalRotation);
            WriteString(w, pkt.SocketPath, ProtocolConstants.MaxPathLength);
        });

        public static ItemCarryStatePacket DeserializeItemCarryState(byte[] payload) => Read(payload, r => new ItemCarryStatePacket
        {
            ItemId = ReadString(r, ProtocolConstants.MaxPathLength),
            CarrierPlayerId = r.ReadUInt32(),
            CarryMode = (ItemCarryMode)r.ReadByte(),
            RefBodyId = r.ReadInt32(),
            LocalPosition = ReadVec3(r),
            LocalRotation = ReadQuat(r),
            SocketPath = ReadString(r, ProtocolConstants.MaxPathLength)
        });

        public static byte[] SerializeShipDamageState(ShipDamageStatePacket pkt) => Frame(PacketType.ShipDamageState, w =>
        {
            w.Write(pkt.PlayerId);
            WriteString(w, pkt.ComponentPath, ProtocolConstants.MaxPathLength);
            w.Write(pkt.DamageFraction);
            w.Write(pkt.IsDestroyed);
            w.Write(pkt.DamageType);
        });

        public static ShipDamageStatePacket DeserializeShipDamageState(byte[] payload) => Read(payload, r => new ShipDamageStatePacket
        {
            PlayerId = r.ReadUInt32(),
            ComponentPath = ReadString(r, ProtocolConstants.MaxPathLength),
            DamageFraction = r.ReadSingle(),
            IsDestroyed = r.ReadBoolean(),
            DamageType = r.ReadByte()
        });

        public static byte[] SerializeHazardEvent(HazardEventPacket pkt) => Frame(PacketType.HazardEvent, w =>
        {
            w.Write(pkt.SourcePlayerId);
            w.Write(pkt.HazardType);
            WriteString(w, pkt.HazardId, 128);
            w.Write(pkt.StateValue);
            WriteVec3(w, pkt.Position);
            WriteVec3(w, pkt.Velocity);
        });

        public static HazardEventPacket DeserializeHazardEvent(byte[] payload) => Read(payload, r => new HazardEventPacket
        {
            SourcePlayerId = r.ReadUInt32(),
            HazardType = r.ReadByte(),
            HazardId = ReadString(r, 128),
            StateValue = r.ReadInt32(),
            Position = ReadVec3(r),
            Velocity = ReadVec3(r)
        });

        public static byte[] SerializeQuantumState(QuantumStatePacket pkt) => Frame(PacketType.QuantumState, w =>
        {
            WriteString(w, pkt.QuantumId, 128);
            w.Write(pkt.CurrentLocationIndex);
            w.Write(pkt.IsObserved);
            w.Write(pkt.ObserverPlayerId);
            WriteVec3(w, pkt.Position);
            WriteQuat(w, pkt.Rotation);
        });

        public static QuantumStatePacket DeserializeQuantumState(byte[] payload) => Read(payload, r => new QuantumStatePacket
        {
            QuantumId = ReadString(r, 128),
            CurrentLocationIndex = r.ReadInt32(),
            IsObserved = r.ReadBoolean(),
            ObserverPlayerId = r.ReadUInt32(),
            Position = ReadVec3(r),
            Rotation = ReadQuat(r)
        });

        public static byte[] SerializeEyePhase(EyePhasePacket pkt) => Frame(PacketType.EyePhase, w =>
        {
            w.Write(pkt.PlayerId);
            w.Write((byte)pkt.Phase);
            w.Write(pkt.SubPhaseData);
            WriteString(w, pkt.ExtraData, 128);
        });

        public static EyePhasePacket DeserializeEyePhase(byte[] payload) => Read(payload, r => new EyePhasePacket
        {
            PlayerId = r.ReadUInt32(),
            Phase = (EyeSequencePhase)r.ReadByte(),
            SubPhaseData = r.ReadInt32(),
            ExtraData = ReadString(r, 128)
        });

        public static byte[] SerializeAddonCustomMessage(AddonCustomMessagePacket pkt) => Frame(PacketType.AddonCustomMessage, w =>
        {
            WriteString(w, pkt.AddonName, 64);
            WriteString(w, pkt.MessageType, 64);
            w.Write(pkt.SenderPlayerId);
            w.Write(pkt.TargetPlayerId);
            int len = pkt.Payload?.Length ?? 0;
            w.Write(len);
            if (len > 0)
                w.Write(pkt.Payload!, 0, len);
        });

        public static AddonCustomMessagePacket DeserializeAddonCustomMessage(byte[] payload) => Read(payload, r =>
        {
            var pkt = new AddonCustomMessagePacket
            {
                AddonName = ReadString(r, 64),
                MessageType = ReadString(r, 64),
                SenderPlayerId = r.ReadUInt32(),
                TargetPlayerId = r.ReadUInt32()
            };
            int len = r.ReadInt32();
            if (len > 0)
            {
                pkt.Payload = r.ReadBytes(len);
            }
            return pkt;
        });

        private static void WriteWorldObject(BinaryWriter w, WorldObjectStatePacket obj)
        {
            w.Write((byte)obj.Kind);
            WriteString(w, obj.ObjectPath, ProtocolConstants.MaxPathLength);
            WriteString(w, obj.TargetPath, ProtocolConstants.MaxPathLength);
            w.Write(obj.StateValue);
            w.Write(obj.Immediate);
        }

        private static WorldObjectStatePacket ReadWorldObject(BinaryReader r) => new WorldObjectStatePacket
        {
            Kind = (WorldObjectKind)r.ReadByte(),
            ObjectPath = ReadString(r, ProtocolConstants.MaxPathLength),
            TargetPath = ReadString(r, ProtocolConstants.MaxPathLength),
            StateValue = r.ReadInt32(),
            Immediate = r.ReadBoolean()
        };

        // ── Framing ────────────────────────────────────────────────────────────

        [ThreadStatic]
        private static MemoryStream? s_cachedWriteStream;
        [ThreadStatic]
        private static BinaryWriter? s_cachedBinaryWriter;

        public static byte[] Frame(PacketType type, Action<BinaryWriter> writePayload)
        {
            var ms = s_cachedWriteStream;
            if (ms == null)
            {
                ms = new MemoryStream(512);
                s_cachedWriteStream = ms;
            }
            else
            {
                ms.SetLength(0);
            }

            // Reserve 4 bytes for length prefix
            ms.Position = 4;
            var writer = s_cachedBinaryWriter;
            if (writer == null)
            {
                writer = new BinaryWriter(ms, Encoding.UTF8);
                s_cachedBinaryWriter = writer;
            }

            writer.Write((byte)type);
            writePayload(writer);
            writer.Flush();

            int totalLen = (int)ms.Length;
            int bodyLength = totalLen - 4;
            byte[] buffer = new byte[totalLen];
            Buffer.BlockCopy(ms.GetBuffer(), 0, buffer, 0, totalLen);
            WriteInt32LittleEndian(buffer, 0, bodyLength);
            return buffer;
        }

        public static async Task<FramedPacket?> ReadFrameAsync(Stream stream, CancellationToken ct)
        {
            byte[] lenBuf = new byte[4];
            if (!await ReadExactAsync(stream, lenBuf, 4, ct).ConfigureAwait(false))
                return null;

            int bodyLength = ReadInt32LittleEndian(lenBuf, 0);
            if (bodyLength < 1 || bodyLength > ProtocolConstants.MaxPacketSize)
                throw new InvalidDataException($"Invalid packet length: {bodyLength}");

            byte[] body = new byte[bodyLength];
            if (!await ReadExactAsync(stream, body, bodyLength, ct).ConfigureAwait(false))
                return null;

            PacketType type = (PacketType)body[0];
            byte[] payload = new byte[bodyLength - 1];
            if (payload.Length > 0)
                Buffer.BlockCopy(body, 1, payload, 0, payload.Length);

            return new FramedPacket(type, payload);
        }

        public static FramedPacket? ReadFrameSync(Stream stream)
        {
            byte[] lenBuf = new byte[4];
            if (!ReadExactSync(stream, lenBuf, 4))
                return null;

            int bodyLength = ReadInt32LittleEndian(lenBuf, 0);
            if (bodyLength < 1 || bodyLength > ProtocolConstants.MaxPacketSize)
                throw new InvalidDataException($"Invalid packet length: {bodyLength}");

            byte[] body = new byte[bodyLength];
            if (!ReadExactSync(stream, body, bodyLength))
                return null;

            PacketType type = (PacketType)body[0];
            byte[] payload = new byte[bodyLength - 1];
            if (payload.Length > 0)
                Buffer.BlockCopy(body, 1, payload, 0, payload.Length);

            return new FramedPacket(type, payload);
        }

        // ── Helpers ────────────────────────────────────────────────────────────

        private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, int count, CancellationToken ct)
        {
            int offset = 0;
            while (offset < count)
            {
                int read = await stream.ReadAsync(buffer, offset, count - offset, ct).ConfigureAwait(false);
                if (read == 0)
                    return false;
                offset += read;
            }
            return true;
        }

        private static bool ReadExactSync(Stream stream, byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read == 0)
                    return false;
                offset += read;
            }
            return true;
        }

        private static T Read<T>(byte[] payload, Func<BinaryReader, T> readerFunc)
        {
            using var ms = new MemoryStream(payload, 0, payload.Length, writable: false, publiclyVisible: true);
            using var br = new BinaryReader(ms, Encoding.UTF8);
            return readerFunc(br);
        }

        private static void WriteVec3(BinaryWriter w, NetVec3 v)
        {
            w.Write(v.X);
            w.Write(v.Y);
            w.Write(v.Z);
        }

        private static NetVec3 ReadVec3(BinaryReader r) => new NetVec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        private static void WriteQuat(BinaryWriter w, NetQuat q)
        {
            w.Write(q.X);
            w.Write(q.Y);
            w.Write(q.Z);
            w.Write(q.W);
        }

        private static NetQuat ReadQuat(BinaryReader r) => new NetQuat(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        private static void WriteString(BinaryWriter w, string? value, int maxChars)
        {
            string clean = string.IsNullOrEmpty(value) ? string.Empty : value!;
            if (clean.Length > maxChars)
                clean = clean.Substring(0, maxChars);

            byte[] bytes = Encoding.UTF8.GetBytes(clean);
            w.Write((ushort)bytes.Length);
            w.Write(bytes);
        }

        private static string ReadString(BinaryReader r, int maxChars)
        {
            ushort byteLen = r.ReadUInt16();
            if (byteLen == 0)
                return string.Empty;

            int clampedLen = Math.Min((int)byteLen, maxChars * 4);
            byte[] bytes = r.ReadBytes(clampedLen);
            if (byteLen > clampedLen)
                r.ReadBytes(byteLen - clampedLen);

            string str = Encoding.UTF8.GetString(bytes);
            return str.Length > maxChars ? str.Substring(0, maxChars) : str;
        }

        private static void WriteInt32LittleEndian(byte[] buf, int offset, int value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
            buf[offset + 2] = (byte)((value >> 16) & 0xFF);
            buf[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private static int ReadInt32LittleEndian(byte[] buf, int offset)
        {
            return buf[offset]
                | (buf[offset + 1] << 8)
                | (buf[offset + 2] << 16)
                | (buf[offset + 3] << 24);
        }
    }
}
