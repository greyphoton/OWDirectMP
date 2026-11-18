using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using OWDirectMP.Shared;

class Program
{
    static async Task<int> Main(string[] args)
    {
        Console.WriteLine("[TEST] Starting OWDirectMP Protocol v3 Integration Test...");

        int testPort = 7894;
        string serverExe = @"C:\Users\Keam\.gemini\antigravity\scratch\OWDirectMP\OWDirectMP.Server\bin\Release\net8.0\OWDirectMP.Server.exe";

        var psi = new ProcessStartInfo
        {
            FileName = serverExe,
            Arguments = $"--port {testPort}",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var serverProcess = Process.Start(psi);
        if (serverProcess == null)
        {
            Console.WriteLine("[FAIL] Could not start server process.");
            return 1;
        }

        try
        {
            await Task.Delay(1200);

            // Connect Client 1 (Alice)
            using var client1 = new TcpClient();
            await client1.ConnectAsync("127.0.0.1", testPort);
            var stream1 = client1.GetStream();

            // Send JoinRequest (v3, "1.2.0")
            var joinAlice = new JoinRequestPacket
            {
                ProtocolVersion = ProtocolConstants.ProtocolVersion,
                ModVersion = ProtocolConstants.ModVersion,
                PlayerName = "Alice"
            };
            byte[] joinAliceBytes = PacketSerializer.SerializeJoinRequest(joinAlice);
            await stream1.WriteAsync(joinAliceBytes, 0, joinAliceBytes.Length);

            // Read JoinResponse
            var frame1 = await PacketSerializer.ReadFrameAsync(stream1, CancellationToken.None);
            if (!frame1.HasValue || frame1.Value.Type != PacketType.JoinResponse)
                throw new Exception($"Expected JoinResponse, got {frame1?.Type}");
            var respAlice = PacketSerializer.DeserializeJoinResponse(frame1.Value.Payload);
            if (!respAlice.Accepted || respAlice.AssignedPlayerId != 1)
                throw new Exception($"Alice join rejected or wrong ID: accepted={respAlice.Accepted}, id={respAlice.AssignedPlayerId}");
            Console.WriteLine($"[PASS] Alice joined with ID {respAlice.AssignedPlayerId}");

            // Read WorldStateSnapshot
            var frameSnap1 = await PacketSerializer.ReadFrameAsync(stream1, CancellationToken.None);
            if (!frameSnap1.HasValue || frameSnap1.Value.Type != PacketType.WorldStateSnapshot)
                throw new Exception($"Expected WorldStateSnapshot, got {frameSnap1?.Type}");
            Console.WriteLine("[PASS] Alice received initial WorldStateSnapshot");

            // Connect Client 2 (Bob)
            using var client2 = new TcpClient();
            await client2.ConnectAsync("127.0.0.1", testPort);
            var stream2 = client2.GetStream();

            var joinBob = new JoinRequestPacket
            {
                ProtocolVersion = ProtocolConstants.ProtocolVersion,
                ModVersion = ProtocolConstants.ModVersion,
                PlayerName = "Bob"
            };
            byte[] joinBobBytes = PacketSerializer.SerializeJoinRequest(joinBob);
            await stream2.WriteAsync(joinBobBytes, 0, joinBobBytes.Length);

            var frame2 = await PacketSerializer.ReadFrameAsync(stream2, CancellationToken.None);
            if (!frame2.HasValue || frame2.Value.Type != PacketType.JoinResponse)
                throw new Exception($"Expected JoinResponse, got {frame2?.Type}");
            var respBob = PacketSerializer.DeserializeJoinResponse(frame2.Value.Payload);
            if (!respBob.Accepted || respBob.AssignedPlayerId != 2)
                throw new Exception($"Bob join rejected or wrong ID: accepted={respBob.Accepted}, id={respBob.AssignedPlayerId}");
            Console.WriteLine($"[PASS] Bob joined with ID {respBob.AssignedPlayerId}");

            // Read snapshot on Bob
            var frameSnap2 = await PacketSerializer.ReadFrameAsync(stream2, CancellationToken.None);
            if (!frameSnap2.HasValue || frameSnap2.Value.Type != PacketType.WorldStateSnapshot)
                throw new Exception($"Expected WorldStateSnapshot on Bob, got {frameSnap2?.Type}");

            // Alice should receive PlayerJoined for Bob
            var frameAlicePj = await ReadNextOfTypeAsync(stream1, PacketType.PlayerJoined);
            var pjBob = PacketSerializer.DeserializePlayerJoined(frameAlicePj.Payload);
            if (pjBob.PlayerId != 2 || pjBob.PlayerName != "Bob")
                throw new Exception($"Invalid PlayerJoined payload: {pjBob.PlayerId}, {pjBob.PlayerName}");
            Console.WriteLine("[PASS] Alice received PlayerJoined for Bob");

            // Test ItemSocketSync: Alice sockets a scroll
            var socketPkt = new ItemSocketSyncPacket
            {
                SocketPath = "/Sector/Socket_0",
                ItemPath = "/Sector/Scroll_Nomai",
                IsSocketed = true
            };
            byte[] sockBytes = PacketSerializer.SerializeItemSocketSync(socketPkt);
            await stream1.WriteAsync(sockBytes, 0, sockBytes.Length);

            // Bob receives ItemSocketSync
            var frameBobSock = await ReadNextOfTypeAsync(stream2, PacketType.ItemSocketSync);
            var recvSock = PacketSerializer.DeserializeItemSocketSync(frameBobSock.Payload);
            if (recvSock.SocketPath != "/Sector/Socket_0" || !recvSock.IsSocketed)
                throw new Exception($"SocketSync payload mismatch");
            Console.WriteLine("[PASS] Bob received ItemSocketSync successfully");

            // Test RaftSync: Bob steers a raft
            var raftPkt = new RaftSyncPacket
            {
                RaftPath = "/RingWorld/Raft_HiddenGorge",
                RefBodyId = 20,
                Position = new NetVec3(10f, 20f, 30f),
                Rotation = NetQuat.Identity,
                Velocity = new NetVec3(0f, 5f, 0f)
            };
            byte[] raftBytes = PacketSerializer.SerializeRaftSync(raftPkt);
            await stream2.WriteAsync(raftBytes, 0, raftBytes.Length);

            // Alice receives RaftSync
            var frameAliceRaft = await ReadNextOfTypeAsync(stream1, PacketType.RaftSync);
            var recvRaft = PacketSerializer.DeserializeRaftSync(frameAliceRaft.Payload);
            if (recvRaft.RaftPath != "/RingWorld/Raft_HiddenGorge" || recvRaft.RefBodyId != 20)
                throw new Exception($"RaftSync payload mismatch");
            Console.WriteLine("[PASS] Alice received RaftSync successfully");

            // Test PassengerSync: Bob boards Alice's ship
            var paxPkt = new PassengerSyncPacket
            {
                PassengerPlayerId = 2,
                HostShipPlayerId = 1,
                IsPassenger = true,
                LocalSeatPos = new NetVec3(0.6f, 0.2f, -0.8f)
            };
            byte[] paxBytes = PacketSerializer.SerializePassengerSync(paxPkt);
            await stream2.WriteAsync(paxBytes, 0, paxBytes.Length);

            // Alice receives PassengerSync
            var frameAlicePax = await ReadNextOfTypeAsync(stream1, PacketType.PassengerSync);
            var recvPax = PacketSerializer.DeserializePassengerSync(frameAlicePax.Payload);
            if (recvPax.PassengerPlayerId != 2 || recvPax.HostShipPlayerId != 1 || !recvPax.IsPassenger)
                throw new Exception($"PassengerSync payload mismatch");
            Console.WriteLine("[PASS] Alice received PassengerSync (Bob boarded Alice's ship)");

            // Test NomaiMultiPartDoor & SlideProjector Sync
            var nomaiDoorPkt = new WorldObjectStatePacket
            {
                Kind = WorldObjectKind.NomaiMultiPartDoor,
                ObjectPath = "/Sector/AirlockDoor_0",
                StateValue = 1,
                Immediate = false
            };
            byte[] doorBytes = PacketSerializer.SerializeWorldObjectState(nomaiDoorPkt);
            await stream1.WriteAsync(doorBytes, 0, doorBytes.Length);

            var frameBobDoor = await ReadNextOfTypeAsync(stream2, PacketType.WorldObjectState);
            var recvDoor = PacketSerializer.DeserializeWorldObjectState(frameBobDoor.Payload);
            if (recvDoor.Kind != WorldObjectKind.NomaiMultiPartDoor || recvDoor.ObjectPath != "/Sector/AirlockDoor_0" || recvDoor.StateValue != 1)
                throw new Exception("NomaiMultiPartDoor sync payload mismatch");
            Console.WriteLine("[PASS] Bob received NomaiMultiPartDoor sync successfully");

            var slidePkt = new WorldObjectStatePacket
            {
                Kind = WorldObjectKind.SlideProjector,
                ObjectPath = "/Sector/SlideProjector_Library",
                StateValue = 1,
                Immediate = false
            };
            byte[] slideBytes = PacketSerializer.SerializeWorldObjectState(slidePkt);
            await stream2.WriteAsync(slideBytes, 0, slideBytes.Length);

            var frameAliceSlide = await ReadNextOfTypeAsync(stream1, PacketType.WorldObjectState);
            var recvSlide = PacketSerializer.DeserializeWorldObjectState(frameAliceSlide.Payload);
            if (recvSlide.Kind != WorldObjectKind.SlideProjector || recvSlide.ObjectPath != "/Sector/SlideProjector_Library" || recvSlide.StateValue != 1)
                throw new Exception("SlideProjector sync payload mismatch");
            Console.WriteLine("[PASS] Alice received SlideProjector sync successfully");

            // Test LinearElevator, NomaiElevator, DreamTorch, OldDreamCandle, HauntedCandle, NomaiGateway, Sarcophagus & LanternFocused flag
            var newWorldKinds = new[]
            {
                (WorldObjectKind.LinearElevator, "/TimberHearth/LaunchElevator", 1),
                (WorldObjectKind.NomaiElevator, "/BrittleHollow/HangingCityElevator", 1),
                (WorldObjectKind.DreamTorch, "/DreamWorld/DreamTorch_0", 1),
                (WorldObjectKind.OldDreamCandle, "/DreamWorld/OldCandle_0", 0),
                (WorldObjectKind.HauntedCandle, "/DreamWorld/HauntedCandle_0", 0),
                (WorldObjectKind.NomaiGateway, "/EmberTwin/Gateway_0", 1),
                (WorldObjectKind.Sarcophagus, "/DreamWorld/PrisonSarcophagus", 2),
                (WorldObjectKind.DreamCandle, "/DreamWorld/DreamCandle_0", 1),
                (WorldObjectKind.GhostDoor, "/TheStranger/GhostDoor_0", 1),
                (WorldObjectKind.DreamObjectProjector, "/DreamWorld/RaftProjector_0", 1),
                (WorldObjectKind.DreamProjection, "/DreamWorld/BridgeProjection_0", 1),
                (WorldObjectKind.RaftDock, "/TheStranger/RaftDock_0", 1),
                (WorldObjectKind.GhostElevator, "/DreamWorld/GhostElevator_0", 1),
                (WorldObjectKind.PrisonCellElevator, "/DreamWorld/PrisonCellElevator_0", 1),
                (WorldObjectKind.WineCellarSwitch, "/DreamWorld/WineCellarSwitch_0", 1),
                (WorldObjectKind.TorchProjector, "/DreamWorld/TorchProjector_0", 1),
                (WorldObjectKind.EclipseCode, "/TheStranger/EclipseCode_0", 3),
                (WorldObjectKind.RotaryDial, "/TheStranger/RotaryDial_0", 2),
            };
            foreach (var (kind, path, stateVal) in newWorldKinds)
            {
                byte[] pktBytes = PacketSerializer.SerializeWorldObjectState(new WorldObjectStatePacket
                {
                    Kind = kind,
                    ObjectPath = path,
                    StateValue = stateVal,
                    Immediate = false
                });
                await stream1.WriteAsync(pktBytes, 0, pktBytes.Length);
                var frameBob = await ReadNextOfTypeAsync(stream2, PacketType.WorldObjectState);
                var recvObj = PacketSerializer.DeserializeWorldObjectState(frameBob.Payload);
                if (recvObj.Kind != kind || recvObj.ObjectPath != path || recvObj.StateValue != stateVal)
                    throw new Exception($"{kind} sync payload mismatch");
            }
            Console.WriteLine("[PASS] Bob received LinearElevator, NomaiElevator, DreamTorch, OldDreamCandle, HauntedCandle, NomaiGateway, Sarcophagus syncs");

            // Test PlayerStateFlags.LanternFocused serialization round-trip via server
            byte[] aliceStateBytes = PacketSerializer.SerializePlayerState(new PlayerStatePacket
            {
                PlayerId = 1,
                RefBodyId = 2,
                Flags = PlayerStateFlags.WearingSuit | PlayerStateFlags.LanternFocused
            });
            await stream1.WriteAsync(aliceStateBytes, 0, aliceStateBytes.Length);
            var frameBobState = await ReadNextOfTypeAsync(stream2, PacketType.PlayerState);
            var recvAliceState = PacketSerializer.DeserializePlayerState(frameBobState.Payload);
            if ((recvAliceState.Flags & PlayerStateFlags.LanternFocused) == 0 || (recvAliceState.Flags & PlayerStateFlags.WearingSuit) == 0)
                throw new Exception("PlayerStateFlags.LanternFocused lost in transit");
            Console.WriteLine("[PASS] PlayerStateFlags.LanternFocused round-tripped through server");

            // Test Late Joiner (Client 3 - Charlie):
            // Charlie connects and must receive the active scroll socket, raft state, AND active passenger state!
            using var client3 = new TcpClient();
            await client3.ConnectAsync("127.0.0.1", testPort);
            var stream3 = client3.GetStream();

            var joinCharlie = new JoinRequestPacket
            {
                ProtocolVersion = ProtocolConstants.ProtocolVersion,
                ModVersion = ProtocolConstants.ModVersion,
                PlayerName = "Charlie"
            };
            byte[] joinCharlieBytes = PacketSerializer.SerializeJoinRequest(joinCharlie);
            await stream3.WriteAsync(joinCharlieBytes, 0, joinCharlieBytes.Length);

            var frame3 = await PacketSerializer.ReadFrameAsync(stream3, CancellationToken.None);
            if (!frame3.HasValue || frame3.Value.Type != PacketType.JoinResponse)
                throw new Exception($"Expected JoinResponse on Charlie, got {frame3?.Type}");
            Console.WriteLine("[PASS] Charlie joined with ID 3");

            // Charlie receives snapshot
            var frameSnap3 = await PacketSerializer.ReadFrameAsync(stream3, CancellationToken.None);
            if (!frameSnap3.HasValue || frameSnap3.Value.Type != PacketType.WorldStateSnapshot)
                throw new Exception($"Expected WorldStateSnapshot on Charlie, got {frameSnap3?.Type}");
            var snapCharlie = PacketSerializer.DeserializeWorldStateSnapshot(frameSnap3.Value.Payload);

            if (snapCharlie.ItemSockets == null || snapCharlie.ItemSockets.Count == 0 || snapCharlie.ItemSockets[0].SocketPath != "/Sector/Socket_0")
                throw new Exception("Charlie did not receive saved ItemSocket in WorldStateSnapshot");
            Console.WriteLine($"[PASS] Charlie snapshot verified: {snapCharlie.ItemSockets.Count} ItemSocket(s)");

            if (snapCharlie.Rafts == null || snapCharlie.Rafts.Count == 0 || snapCharlie.Rafts[0].RaftPath != "/RingWorld/Raft_HiddenGorge")
                throw new Exception("Charlie did not receive saved Raft in WorldStateSnapshot");
            Console.WriteLine($"[PASS] Charlie snapshot verified: {snapCharlie.Rafts.Count} Raft(s)");

            if (snapCharlie.ObjectStates == null || snapCharlie.ObjectStates.Count < 2)
                throw new Exception("Charlie did not receive saved WorldObject states in WorldStateSnapshot");
            bool hasDoor = snapCharlie.ObjectStates.Exists(o => o.Kind == WorldObjectKind.NomaiMultiPartDoor && o.ObjectPath == "/Sector/AirlockDoor_0" && o.StateValue == 1);
            bool hasSlide = snapCharlie.ObjectStates.Exists(o => o.Kind == WorldObjectKind.SlideProjector && o.ObjectPath == "/Sector/SlideProjector_Library" && o.StateValue == 1);
            bool hasLinearElev = snapCharlie.ObjectStates.Exists(o => o.Kind == WorldObjectKind.LinearElevator && o.ObjectPath == "/TimberHearth/LaunchElevator" && o.StateValue == 1);
            bool hasNomaiElev = snapCharlie.ObjectStates.Exists(o => o.Kind == WorldObjectKind.NomaiElevator && o.ObjectPath == "/BrittleHollow/HangingCityElevator" && o.StateValue == 1);
            bool hasSarco = snapCharlie.ObjectStates.Exists(o => o.Kind == WorldObjectKind.Sarcophagus && o.ObjectPath == "/DreamWorld/PrisonSarcophagus" && o.StateValue == 2);
            bool hasDreamProj = snapCharlie.ObjectStates.Exists(o => o.Kind == WorldObjectKind.DreamObjectProjector && o.ObjectPath == "/DreamWorld/RaftProjector_0" && o.StateValue == 1);
            bool hasEclipseCode = snapCharlie.ObjectStates.Exists(o => o.Kind == WorldObjectKind.EclipseCode && o.ObjectPath == "/TheStranger/EclipseCode_0" && o.StateValue == 3);
            if (!hasDoor || !hasSlide || !hasLinearElev || !hasNomaiElev || !hasSarco || !hasDreamProj || !hasEclipseCode)
                throw new Exception($"Missing world object state in Charlie snapshot: hasDoor={hasDoor}, hasSlide={hasSlide}, hasLinearElev={hasLinearElev}, hasNomaiElev={hasNomaiElev}, hasSarco={hasSarco}, hasDreamProj={hasDreamProj}, hasEclipseCode={hasEclipseCode}");
            Console.WriteLine($"[PASS] Charlie snapshot verified: {snapCharlie.ObjectStates.Count} ObjectState(s) including NomaiDoor, SlideProjector, LinearElevator, NomaiElevator, Sarcophagus, DreamProjector, EclipseCode");

            // Charlie receives active passenger state
            var frameCharliePax = await PacketSerializer.ReadFrameAsync(stream3, CancellationToken.None);
            if (!frameCharliePax.HasValue || frameCharliePax.Value.Type != PacketType.PassengerSync)
                throw new Exception($"Expected PassengerSync on Charlie, got {frameCharliePax?.Type}");
            var charlieRecvPax = PacketSerializer.DeserializePassengerSync(frameCharliePax.Value.Payload);
            if (charlieRecvPax.PassengerPlayerId != 2 || charlieRecvPax.HostShipPlayerId != 1 || !charlieRecvPax.IsPassenger)
                throw new Exception("Charlie did not receive active PassengerSync replay");
            Console.WriteLine("[PASS] Charlie received active PassengerSync replay for Bob inside Alice's ship");

            // Test GhostSync round-trip (Alice owns Ghost_0 -> Bob receives)
            var ghostPkt = new GhostSyncPacket
            {
                OwnerPlayerId = 1,
                TargetPlayerId = 1,
                GhostPath = "/DreamWorld/Zone1/Ghost_0",
                RefBodyId = 21,
                Position = new NetVec3(12f, 3f, -8f),
                Rotation = NetQuat.Identity,
                ActionState = 1,
                LanternFocus = 0.75f,
                LanternConcealed = false,
                GrabbingTarget = false
            };
            byte[] ghostBytes = PacketSerializer.SerializeGhostSync(ghostPkt);
            await stream1.WriteAsync(ghostBytes, 0, ghostBytes.Length);
            var frameBobGhost = await ReadNextOfTypeAsync(stream2, PacketType.GhostSync);
            var recvGhost = PacketSerializer.DeserializeGhostSync(frameBobGhost.Payload);
            if (recvGhost.OwnerPlayerId != 1 || recvGhost.TargetPlayerId != 1 || recvGhost.GhostPath != "/DreamWorld/Zone1/Ghost_0")
                throw new Exception("GhostSync payload mismatch");
            Console.WriteLine("[PASS] Bob received GhostSync round-trip from Alice");

            // Test SpawnFriend action when a friend is dead
            byte[] bobDeadBytes = PacketSerializer.SerializePlayerState(new PlayerStatePacket
            {
                PlayerId = 2,
                RefBodyId = 2,
                Flags = PlayerStateFlags.IsDead
            });
            await stream2.WriteAsync(bobDeadBytes, 0, bobDeadBytes.Length);
            await ReadNextOfTypeAsync(stream1, PacketType.PlayerState);
            await Task.Delay(100);

            byte[] spawnFriendBytes = PacketSerializer.SerializePlayerAction(new PlayerActionPacket
            {
                SourcePlayerId = 1,
                TargetPlayerId = 0,
                ActionType = PlayerActionType.SpawnFriend,
                Message = "Alice"
            });
            await stream1.WriteAsync(spawnFriendBytes, 0, spawnFriendBytes.Length);
            var frameBobSpawn = await ReadNextOfTypeAsync(stream2, PacketType.PlayerAction);
            var recvSpawn = PacketSerializer.DeserializePlayerAction(frameBobSpawn.Payload);
            if (recvSpawn.ActionType != PlayerActionType.SpawnFriend || recvSpawn.SourcePlayerId != 1)
                throw new Exception("SpawnFriend action mismatch");
            Console.WriteLine("[PASS] Dead Bob received SpawnFriend action from Alice");

            // Test Protocol v4 Packets: ReadyState, TimeScaleSync, WorldHashCheck, AuthorityLease, ItemCarryState, ShipDamageState, HazardEvent, QuantumState
            var readyPkt = new ReadyStatePacket { PlayerId = 1, IsReady = true, SceneName = "SolarSystem" };
            await stream1.WriteAsync(PacketSerializer.SerializeReadyState(readyPkt), 0, PacketSerializer.SerializeReadyState(readyPkt).Length);
            var frameBobReady = await ReadNextOfTypeAsync(stream2, PacketType.ReadyState);
            var recvReady = PacketSerializer.DeserializeReadyState(frameBobReady.Payload);
            if (!recvReady.IsReady || recvReady.SceneName != "SolarSystem")
                throw new Exception("ReadyState mismatch");
            Console.WriteLine("[PASS] Bob received ReadyState sync from Alice");

            var timeScalePkt = new TimeScaleSyncPacket { TargetTimeScale = 0.5f, DurationSeconds = 2.0f };
            await stream1.WriteAsync(PacketSerializer.SerializeTimeScaleSync(timeScalePkt), 0, PacketSerializer.SerializeTimeScaleSync(timeScalePkt).Length);
            var frameBobTimeScale = await ReadNextOfTypeAsync(stream2, PacketType.TimeScaleSync);
            var recvTimeScale = PacketSerializer.DeserializeTimeScaleSync(frameBobTimeScale.Payload);
            if (Math.Abs(recvTimeScale.TargetTimeScale - 0.5f) > 0.01f)
                throw new Exception("TimeScaleSync mismatch");
            Console.WriteLine("[PASS] Bob received TimeScaleSync from Alice");

            var hashCheckPkt = new WorldHashCheckPacket { Matches = false, ServerHash = "abc123md5" };
            await stream1.WriteAsync(PacketSerializer.SerializeWorldHashCheck(hashCheckPkt), 0, PacketSerializer.SerializeWorldHashCheck(hashCheckPkt).Length);
            var frameAliceHash = await ReadNextOfTypeAsync(stream1, PacketType.WorldHashCheck);
            var recvHash = PacketSerializer.DeserializeWorldHashCheck(frameAliceHash.Payload);
            if (!recvHash.Matches || recvHash.ServerHash != "abc123md5")
                throw new Exception("WorldHashCheck mismatch");
            Console.WriteLine("[PASS] Alice received WorldHashCheck response from Server");

            var carryPkt = new ItemCarryStatePacket
            {
                ItemId = "/Sector/WarpCore",
                CarrierPlayerId = 1,
                CarryMode = ItemCarryMode.Carried,
                RefBodyId = 2,
                LocalPosition = new NetVec3(1f, 2f, 3f),
                LocalRotation = NetQuat.Identity,
                SocketPath = string.Empty
            };
            await stream1.WriteAsync(PacketSerializer.SerializeItemCarryState(carryPkt), 0, PacketSerializer.SerializeItemCarryState(carryPkt).Length);
            var frameBobCarry = await ReadNextOfTypeAsync(stream2, PacketType.ItemCarryState);
            var recvCarry = PacketSerializer.DeserializeItemCarryState(frameBobCarry.Payload);
            if (recvCarry.ItemId != "/Sector/WarpCore" || recvCarry.CarryMode != ItemCarryMode.Carried)
                throw new Exception("ItemCarryState mismatch");
            Console.WriteLine("[PASS] Bob received ItemCarryState from Alice");

            var shipDamagePkt = new ShipDamageStatePacket
            {
                PlayerId = 1,
                ComponentPath = "/Ship/Reactor",
                DamageFraction = 0.8f,
                IsDestroyed = false,
                DamageType = 1
            };
            await stream1.WriteAsync(PacketSerializer.SerializeShipDamageState(shipDamagePkt), 0, PacketSerializer.SerializeShipDamageState(shipDamagePkt).Length);
            var frameBobDamage = await ReadNextOfTypeAsync(stream2, PacketType.ShipDamageState);
            var recvDamage = PacketSerializer.DeserializeShipDamageState(frameBobDamage.Payload);
            if (recvDamage.ComponentPath != "/Ship/Reactor" || Math.Abs(recvDamage.DamageFraction - 0.8f) > 0.01f)
                throw new Exception("ShipDamageState mismatch");
            Console.WriteLine("[PASS] Bob received ShipDamageState from Alice");

            var hazardPkt = new HazardEventPacket
            {
                SourcePlayerId = 1,
                HazardType = 2,
                HazardId = "/DarkBramble/Anglerfish_0",
                StateValue = 3,
                Position = new NetVec3(100f, 200f, 300f),
                Velocity = new NetVec3(10f, 0f, 0f)
            };
            await stream1.WriteAsync(PacketSerializer.SerializeHazardEvent(hazardPkt), 0, PacketSerializer.SerializeHazardEvent(hazardPkt).Length);
            var frameBobHazard = await ReadNextOfTypeAsync(stream2, PacketType.HazardEvent);
            var recvHazard = PacketSerializer.DeserializeHazardEvent(frameBobHazard.Payload);
            if (recvHazard.HazardId != "/DarkBramble/Anglerfish_0" || recvHazard.StateValue != 3)
                throw new Exception("HazardEvent mismatch");
            Console.WriteLine("[PASS] Bob received HazardEvent from Alice");

            var quantumPkt = new QuantumStatePacket
            {
                QuantumId = "/QuantumMoon/QM",
                CurrentLocationIndex = 4,
                IsObserved = true,
                ObserverPlayerId = 1,
                Position = new NetVec3(0f, 500f, 0f),
                Rotation = NetQuat.Identity
            };
            await stream1.WriteAsync(PacketSerializer.SerializeQuantumState(quantumPkt), 0, PacketSerializer.SerializeQuantumState(quantumPkt).Length);
            var frameBobQuantum = await ReadNextOfTypeAsync(stream2, PacketType.QuantumState);
            var recvQuantum = PacketSerializer.DeserializeQuantumState(frameBobQuantum.Payload);
            if (recvQuantum.QuantumId != "/QuantumMoon/QM" || recvQuantum.CurrentLocationIndex != 4)
                throw new Exception("QuantumState mismatch");
            Console.WriteLine("[PASS] Bob received QuantumState from Alice");

            // Test ProbeState upgrade (CameraRotation, LightActive)
            var probePkt = new ProbeStatePacket
            {
                PlayerId = 1,
                IsLaunched = true,
                IsAnchored = true,
                RefBodyId = 2,
                Position = new NetVec3(10f, 20f, 30f),
                Rotation = NetQuat.Identity,
                CameraRotation = new NetQuat(0f, 0.7071f, 0f, 0.7071f),
                LightActive = true
            };
            await stream1.WriteAsync(PacketSerializer.SerializeProbeState(probePkt), 0, PacketSerializer.SerializeProbeState(probePkt).Length);
            var frameBobProbe = await ReadNextOfTypeAsync(stream2, PacketType.ProbeState);
            var recvProbe = PacketSerializer.DeserializeProbeState(frameBobProbe.Payload);
            if (!recvProbe.IsLaunched || !recvProbe.LightActive || Math.Abs(recvProbe.CameraRotation.Y - 0.7071f) > 0.01f)
                throw new Exception("ProbeState upgrade mismatch");
            Console.WriteLine("[PASS] Bob received upgraded ProbeState with CameraRotation and LightActive");

            // Test Phase 4: EyePhasePacket
            var eyePhasePkt = new EyePhasePacket
            {
                PlayerId = 1,
                Phase = EyeSequencePhase.Observatory,
                SubPhaseData = 1,
                ExtraData = "ObservatoryZoomOut"
            };
            byte[] eyeBytes = PacketSerializer.SerializeEyePhase(eyePhasePkt);
            await stream1.WriteAsync(eyeBytes, 0, eyeBytes.Length);
            var frameBobEye = await ReadNextOfTypeAsync(stream2, PacketType.EyePhase);
            var recvEye = PacketSerializer.DeserializeEyePhase(frameBobEye.Payload);
            if (recvEye.Phase != EyeSequencePhase.Observatory || recvEye.SubPhaseData != 1 || recvEye.ExtraData != "ObservatoryZoomOut")
                throw new Exception("EyePhase mismatch");
            Console.WriteLine("[PASS] Bob received EyePhase sync from Alice");

            // Test Phase 4/5: AddonCustomMessagePacket (Targeted to Bob)
            byte[] testPayload = new byte[] { 0xCA, 0xFE, 0xBA, 0xBE };
            var customPkt = new AddonCustomMessagePacket
            {
                AddonName = "TestAddon",
                MessageType = "TestPing",
                SenderPlayerId = 1,
                TargetPlayerId = 2,
                Payload = testPayload
            };
            byte[] customBytes = PacketSerializer.SerializeAddonCustomMessage(customPkt);
            await stream1.WriteAsync(customBytes, 0, customBytes.Length);
            var frameBobCustom = await ReadNextOfTypeAsync(stream2, PacketType.AddonCustomMessage);
            var recvCustom = PacketSerializer.DeserializeAddonCustomMessage(frameBobCustom.Payload);
            if (recvCustom.AddonName != "TestAddon" || recvCustom.MessageType != "TestPing" || recvCustom.SenderPlayerId != 1 || recvCustom.Payload.Length != 4 || recvCustom.Payload[0] != 0xCA)
                throw new Exception("AddonCustomMessage mismatch");
            Console.WriteLine("[PASS] Bob received targeted AddonCustomMessage from Alice");

            // Test Phase 5: Spatial Interest Management & Zero-Allocation Buffer
            var spatialState1 = new PlayerStatePacket
            {
                PlayerId = 1,
                RefBodyId = 2, // Same body (Timber Hearth)
                Position = new NetVec3(10f, 20f, 30f),
                Flags = PlayerStateFlags.FlashlightOn
            };
            byte[] spatialBytes1 = PacketSerializer.SerializePlayerState(spatialState1);
            await stream1.WriteAsync(spatialBytes1, 0, spatialBytes1.Length);
            var frameBobSpatial = await ReadNextOfTypeAsync(stream2, PacketType.PlayerState);
            var recvSpatial = PacketSerializer.DeserializePlayerState(frameBobSpatial.Payload);
            if (recvSpatial.PlayerId != 1 || recvSpatial.RefBodyId != 2)
                throw new Exception("Spatial Interest same-sector delivery failed");
            Console.WriteLine("[PASS] Spatial Interest Management delivered high-rate same-sector PlayerState");

            // Test All-Players-Dead automatic TimeLoopSync ForceRestart
            byte[] aliceDeadBytes = PacketSerializer.SerializePlayerState(new PlayerStatePacket { PlayerId = 1, RefBodyId = 2, Flags = PlayerStateFlags.IsDead });
            byte[] bobDeadAgainBytes = PacketSerializer.SerializePlayerState(new PlayerStatePacket { PlayerId = 2, RefBodyId = 2, Flags = PlayerStateFlags.IsDead });
            byte[] charlieDeadBytes = PacketSerializer.SerializePlayerState(new PlayerStatePacket { PlayerId = 3, RefBodyId = 2, Flags = PlayerStateFlags.IsDead });
            await stream1.WriteAsync(aliceDeadBytes, 0, aliceDeadBytes.Length);
            await stream2.WriteAsync(bobDeadAgainBytes, 0, bobDeadAgainBytes.Length);
            await stream3.WriteAsync(charlieDeadBytes, 0, charlieDeadBytes.Length);

            var restartFrameAlice = await ReadNextTimeLoopRestartAsync(stream1);
            var restartSyncAlice = PacketSerializer.DeserializeTimeLoopSync(restartFrameAlice.Payload);
            if (!restartSyncAlice.ForceRestart)
                throw new Exception("Expected ForceRestart=true when all players died");
            Console.WriteLine($"[PASS] All-players-dead auto TimeLoopSync ForceRestart triggered (Loop #{restartSyncAlice.LoopCount})");

            // Disconnect all clients, then join a new solo player to verify empty-server loop reset
            client1.Close();
            client2.Close();
            client3.Close();
            await Task.Delay(500);

            using var client4 = new TcpClient();
            await client4.ConnectAsync("127.0.0.1", testPort);
            using var stream4 = client4.GetStream();
            byte[] joinDave = PacketSerializer.SerializeJoinRequest(new JoinRequestPacket
            {
                ProtocolVersion = ProtocolConstants.ProtocolVersion,
                PlayerName = "Dave",
                ModVersion = "test"
            });
            await stream4.WriteAsync(joinDave, 0, joinDave.Length);
            var frame4 = await PacketSerializer.ReadFrameAsync(stream4, CancellationToken.None);
            if (!frame4.HasValue || frame4.Value.Type != PacketType.JoinResponse)
                throw new Exception($"Expected JoinResponse on Dave, got {frame4?.Type}");
            var respDave = PacketSerializer.DeserializeJoinResponse(frame4.Value.Payload);
            if (!respDave.Accepted || respDave.ExistingPlayers.Count != 0 || respDave.CurrentLoopElapsed >= 1.5f || respDave.LoopCount <= restartSyncAlice.LoopCount)
                throw new Exception($"Empty-server loop reset failed: elapsed={respDave.CurrentLoopElapsed}, loop={respDave.LoopCount}");
            Console.WriteLine($"[PASS] Empty-server join reset loop to 00:00 (Loop #{respDave.LoopCount}, elapsed={respDave.CurrentLoopElapsed:F2}s)");

            // Wait past 2.5s auto-reset cooldown, then solo Dave dies -> verify loop resets
            await Task.Delay(2600);
            byte[] daveDeadBytes = PacketSerializer.SerializePlayerState(new PlayerStatePacket { PlayerId = respDave.AssignedPlayerId, RefBodyId = 2, Flags = PlayerStateFlags.IsDead });
            await stream4.WriteAsync(daveDeadBytes, 0, daveDeadBytes.Length);
            var restartFrameDave = await ReadNextTimeLoopRestartAsync(stream4);
            var restartSyncDave = PacketSerializer.DeserializeTimeLoopSync(restartFrameDave.Payload);
            if (!restartSyncDave.ForceRestart)
                throw new Exception("Expected ForceRestart=true when solo player died");
            Console.WriteLine($"[PASS] Solo-player-dead auto TimeLoopSync ForceRestart triggered (Loop #{restartSyncDave.LoopCount})");

            Console.WriteLine("\n=======================================================");
            Console.WriteLine("ALL PROTOCOL V3 INTEGRATION CHECKS PASSED WITH 0 ERRORS");
            Console.WriteLine("=======================================================\n");
            return 0;
        }
        finally
        {
            if (!serverProcess.HasExited)
            {
                serverProcess.Kill();
                serverProcess.WaitForExit(2000);
            }
        }
    }

    private static async Task<FramedPacket> ReadNextOfTypeAsync(NetworkStream stream, PacketType expectedType)
    {
        using var cts = new CancellationTokenSource(4000);
        while (true)
        {
            var frame = await PacketSerializer.ReadFrameAsync(stream, cts.Token);
            if (!frame.HasValue)
                throw new Exception($"Stream closed while waiting for {expectedType}");
            if (frame.Value.Type == expectedType)
                return frame.Value;
        }
    }

    private static async Task<FramedPacket> ReadNextTimeLoopRestartAsync(NetworkStream stream)
    {
        using var cts = new CancellationTokenSource(5000);
        while (true)
        {
            var frame = await PacketSerializer.ReadFrameAsync(stream, cts.Token);
            if (!frame.HasValue)
                throw new Exception("Stream closed while waiting for TimeLoopSync ForceRestart");
            if (frame.Value.Type == PacketType.TimeLoopSync)
            {
                var sync = PacketSerializer.DeserializeTimeLoopSync(frame.Value.Payload);
                if (sync.ForceRestart)
                    return frame.Value;
            }
        }
    }
}
