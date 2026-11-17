using System;
using System.Collections.Generic;
using System.Net.Sockets;
using OWDirectMP.Shared;

namespace OWDirectMP.TestBot
{
    internal enum BotMode
    {
        Follow,
        Patrol,
        Orbit,
        Stay,
        Explore,
        GoTo
    }

    internal sealed class AgentActionRequest
    {
        public string? Chat { get; set; }
        public string? Mode { get; set; }
        public uint? TargetPlayerId { get; set; }
        public int? GotoRefBodyId { get; set; }
        public NetVec3Dto? GotoPos { get; set; }
        public NetVec3Dto? GotoOffset { get; set; }
        public bool? Flashlight { get; set; }
        public bool? LanternFocus { get; set; }
        public bool? Jetpack { get; set; }
        public string? Suit { get; set; }
        public bool? AttachToShip { get; set; }
        public bool? Probe { get; set; }
        public bool? Jump { get; set; }
        public bool? SendAid { get; set; }
        public uint? AidTargetPlayerId { get; set; }
        public bool? SpawnFriend { get; set; }
        public bool? HatchOpen { get; set; }
        public NetVec3Dto? LookAt { get; set; }
        public NetVec3Dto? AimDir { get; set; }
        public bool? ClearAim { get; set; }
        public bool? AutoReflexes { get; set; }
        public string? Thought { get; set; }
        public float? TimeLoopElapsed { get; set; }
        public bool? TimeLoopReset { get; set; }
    }

    internal sealed class NetVec3Dto
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
    }

    internal sealed class BotBrain
    {
        private readonly object _stateLock = new object();
        private readonly object _sendLock = new object();
        private readonly BotWorldState _world;
        private readonly NetworkStream _stream;

        private uint _targetPlayerId;
        private int _botRefBodyId = 5; // Timber Hearth default
        private NetVec3 _botPos = new NetVec3(0f, 190f, 0f);
        private NetVec3 _botVel = new NetVec3(0f, 0f, 0f);
        private NetQuat _targetRot = NetQuat.Identity;
        private NetVec3 _targetAnchorPos = new NetVec3(0f, 190f, 0f);
        private NetVec3 _followPos = new NetVec3(0f, 190f, 0f);
        private bool _hasTargetState;

        private bool _playerWearingSuit;
        private bool _playerOnRaft;
        private bool _targetInDreamWorld;
        private NetVec3 _playerRaftLocalPos = new NetVec3(0f, 1.0f, 0f);
        private NetVec3 _botRaftLocalPos = new NetVec3(0.85f, 1.0f, -0.35f);

        private bool _manualShipAttach;
        private bool _manualShipDetach;
        private bool _isAttachedToShip;
        private uint _hostShipPlayerId;

        private bool _flashlightOn = true;
        private bool? _flashlightOverride;
        private bool _lanternFocused;
        private bool? _lanternFocusOverride;
        private bool _jetpackOn;
        private bool _jetpackCurrentlyFiring;
        private bool? _suitOverride;
        private bool _probeLaunched;
        private bool _autoReflexes = true;

        private BotMode _mode = BotMode.Follow;
        private int _gotoRefBodyId = 5;
        private NetVec3 _gotoPos = new NetVec3(0f, 190f, 0f);
        private double _phase;
        private float _jumpVelY;
        private float _jumpHeight;
        private float _jetpackFuel = 1.0f;
        private DateTime _jetpackCooldownUntilUtc = DateTime.MinValue;

        private DateTime _pendingAutoSpawnDeadlineUtc = DateTime.MaxValue;
        private uint _pendingAutoSpawnTargetId;
        private readonly Dictionary<uint, DateTime> _lastAutoSpawnTargetUtc = new Dictionary<uint, DateTime>();
        private DateTime _lastAutoAidUtc = DateTime.MinValue;
        private string? _lastShipHatchPath;
        private string? _lastTractorBeamPath;

        private NetVec3 _prevTargetPos;
        private int _prevTargetRefBodyId = -1;
        private DateTime _prevTargetSampleUtc = DateTime.MinValue;
        private NetVec3 _targetDerivedVel;

        private NetVec3? _lookAtPos;
        private NetVec3? _aimDir;

        public BotBrain(BotWorldState world, NetworkStream stream, bool autoReflexes = true)
        {
            _world = world;
            _stream = stream;
            _autoReflexes = autoReflexes;
        }

        public void HandlePacket(PacketType type, byte[] payload, Action requestShutdown)
        {
            switch (type)
            {
                case PacketType.JoinResponse:
                {
                    var jr = PacketSerializer.DeserializeJoinResponse(payload);
                    _world.LocalPlayerId = jr.AssignedPlayerId;
                    _world.Joined = jr.Accepted;
                    Console.WriteLine($"[TestBot] Joined! Accepted={jr.Accepted}, PlayerId=#{jr.AssignedPlayerId}, ExistingPlayers={jr.ExistingPlayers?.Count ?? 0}");

                    if (!jr.Accepted)
                    {
                        Console.WriteLine($"[TestBot] Rejected: {jr.RejectReason}");
                        _world.AddEvent("JoinRejected", 0, "Server", $"Join rejected: {jr.RejectReason}", highPriority: true);
                        requestShutdown();
                        return;
                    }

                    if (jr.ExistingPlayers != null)
                    {
                        foreach (var ep in jr.ExistingPlayers)
                        {
                            _world.UpsertPlayerInfo(ep.PlayerId, ep.Name);
                        }
                    }

                    _world.AddEvent("Joined", jr.AssignedPlayerId, _world.BotName, $"Bot joined server as #{jr.AssignedPlayerId}", highPriority: true);
                    SendChat($"Salam! {_world.BotName} (Antigravity AI Agent) connected and ready.");
                    break;
                }

                case PacketType.PlayerJoined:
                {
                    var pj = PacketSerializer.DeserializePlayerJoined(payload);
                    _world.UpsertPlayerInfo(pj.PlayerId, pj.PlayerName);
                    Console.WriteLine($"[TestBot] Player joined: #{pj.PlayerId} {pj.PlayerName}");
                    _world.AddEvent("PlayerJoined", pj.PlayerId, pj.PlayerName, $"{pj.PlayerName} (#{pj.PlayerId}) joined", highPriority: true);
                    break;
                }

                case PacketType.PlayerLeft:
                {
                    var pl = PacketSerializer.DeserializePlayerLeft(payload);
                    Console.WriteLine($"[TestBot] Player left: #{pl.PlayerId} ({pl.Reason})");
                    _world.RemovePlayer(pl.PlayerId, pl.Reason);
                    lock (_stateLock)
                    {
                        if (_targetPlayerId == pl.PlayerId)
                        {
                            var next = _world.FindAnyLivingPlayer();
                            _targetPlayerId = next?.PlayerId ?? 0;
                            if (_hostShipPlayerId == pl.PlayerId)
                            {
                                _isAttachedToShip = false;
                                _manualShipAttach = false;
                                _manualShipDetach = false;
                                _hostShipPlayerId = 0;
                            }
                        }
                    }
                    break;
                }

                case PacketType.PlayerState:
                    HandlePlayerState(PacketSerializer.DeserializePlayerState(payload));
                    break;

                case PacketType.ChatMessage:
                {
                    var chat = PacketSerializer.DeserializeChatMessage(payload);
                    Console.WriteLine($"[Chat] {chat.SenderName}: {chat.Text}");
                    if (chat.PlayerId != _world.LocalPlayerId)
                    {
                        _world.AddEvent("ChatMessage", chat.PlayerId, chat.SenderName,
                            $"{chat.SenderName}: {chat.Text}", detail: chat.Text, highPriority: true);
                        HandleReflexChatCommand(chat.PlayerId, chat.SenderName, chat.Text);
                    }
                    break;
                }

                case PacketType.WorldStateSnapshot:
                {
                    var snap = PacketSerializer.DeserializeWorldStateSnapshot(payload);
                    if (snap.ObjectStates != null)
                    {
                        foreach (var obj in snap.ObjectStates)
                        {
                            if (obj.Kind == WorldObjectKind.ShipHatch && !string.IsNullOrEmpty(obj.ObjectPath))
                                _lastShipHatchPath = obj.ObjectPath;
                        }
                    }
                    break;
                }

                case PacketType.TimeLoopSync:
                {
                    var tls = PacketSerializer.DeserializeTimeLoopSync(payload);
                    _world.LoopElapsedSeconds = tls.ElapsedSeconds;
                    _world.LoopCount = tls.LoopCount;
                    _world.LastLoopSyncUtc = DateTime.UtcNow;

                    if (tls.ForceRestart)
                    {
                        lock (_stateLock)
                        {
                            _isAttachedToShip = false;
                            _manualShipAttach = false;
                            _hostShipPlayerId = 0;
                            _probeLaunched = false;
                            _jumpHeight = 0f;
                            _jumpVelY = 0f;
                            _pendingAutoSpawnDeadlineUtc = DateTime.MaxValue;
                            _pendingAutoSpawnTargetId = 0;
                        }
                        Console.WriteLine($"[TestBot] TimeLoop ForceRestart -> Loop #{tls.LoopCount}");
                        _world.AddEvent("LoopRestarted", 0, "TimeLoop", $"Loop restarted -> Loop #{tls.LoopCount}", highPriority: true);
                        if (_autoReflexes)
                            SendChat($"Loop #{tls.LoopCount} started! I'm ready.");
                    }
                    break;
                }

                case PacketType.PlayerAction:
                {
                    var pa = PacketSerializer.DeserializePlayerAction(payload);
                    if (pa.SourcePlayerId != _world.LocalPlayerId)
                    {
                        var src = _world.GetPlayer(pa.SourcePlayerId);
                        string srcName = src?.Name ?? $"#{pa.SourcePlayerId}";
                        _world.AddEvent("PlayerAction", pa.SourcePlayerId, srcName,
                            $"{srcName} triggered {pa.ActionType}", detail: pa.Message, highPriority: true);
                    }
                    break;
                }

                case PacketType.WorldObjectState:
                {
                    var wo = PacketSerializer.DeserializeWorldObjectState(payload);
                    if (wo.Kind == WorldObjectKind.ShipHatch && !string.IsNullOrEmpty(wo.ObjectPath))
                        _lastShipHatchPath = wo.ObjectPath;
                    else if (wo.Kind == WorldObjectKind.ShipTractorBeam && !string.IsNullOrEmpty(wo.ObjectPath))
                        _lastTractorBeamPath = wo.ObjectPath;
                    if (!wo.Immediate)
                    {
                        _world.AddEvent("WorldObjectState", 0, "World",
                            $"{wo.Kind} '{wo.ObjectPath}' -> {wo.StateValue}", highPriority: false);
                    }
                    break;
                }

                case PacketType.GhostSync:
                {
                    var gs = PacketSerializer.DeserializeGhostSync(payload);
                    if (gs.TargetPlayerId != 0)
                    {
                        var tgt = _world.GetPlayer(gs.TargetPlayerId);
                        string tgtName = tgt?.Name ?? $"#{gs.TargetPlayerId}";
                        _world.AddEvent("GhostAlert", gs.TargetPlayerId, tgtName,
                            $"DreamWorld Ghost '{gs.GhostPath}' targeting {tgtName} (Grab={gs.GrabbingTarget})",
                            highPriority: gs.GrabbingTarget);
                    }
                    break;
                }

                case PacketType.Ping:
                {
                    var ping = PacketSerializer.DeserializePingPong(payload);
                    SendRaw(PacketSerializer.SerializePong(ping));
                    break;
                }
            }
        }

        private void HandlePlayerState(PlayerStatePacket ps)
        {
            if (ps.PlayerId == _world.LocalPlayerId)
                return;

            var snap = _world.GetPlayer(ps.PlayerId);
            bool wasDead = snap?.IsDead ?? false;
            bool wasInShip = snap?.InShip ?? false;
            int prevBodyId = snap?.RefBodyId ?? -1;

            _world.UpsertPlayerInfo(ps.PlayerId, snap?.Name ?? $"Player#{ps.PlayerId}");
            snap = _world.GetPlayer(ps.PlayerId)!;
            snap.RefBodyId = ps.RefBodyId;
            snap.Position = ps.Position;
            snap.Velocity = ps.Velocity;
            snap.Rotation = ps.Rotation;
            snap.Flags = ps.Flags;
            snap.LastSeenUtc = DateTime.UtcNow;

            bool isDead = snap.IsDead;
            bool inShip = snap.InShip;
            bool inDream = ps.RefBodyId == 20 && !inShip;

            if (!wasDead && isDead)
            {
                _world.AddEvent("PlayerDied", snap.PlayerId, snap.Name,
                    $"{snap.Name} died at {BotWorldState.GetBodyName(ps.RefBodyId)}!", highPriority: true);
            }
            else if (wasDead && !isDead)
            {
                _world.AddEvent("PlayerRevived", snap.PlayerId, snap.Name,
                    $"{snap.Name} is alive again at {BotWorldState.GetBodyName(ps.RefBodyId)}!", highPriority: true);
            }

            if (!wasInShip && inShip)
            {
                _world.AddEvent("PlayerEnteredShip", snap.PlayerId, snap.Name,
                    $"{snap.Name} entered the ship.", highPriority: true);
            }
            else if (wasInShip && !inShip)
            {
                _world.AddEvent("PlayerExitedShip", snap.PlayerId, snap.Name,
                    $"{snap.Name} exited the ship.", highPriority: false);
            }

            if (prevBodyId != -1 && prevBodyId != ps.RefBodyId && inDream)
            {
                _world.AddEvent("PlayerEnteredDreamWorld", snap.PlayerId, snap.Name,
                    $"{snap.Name} entered the DreamWorld!", highPriority: true);
            }

            lock (_stateLock)
            {
                if (_targetPlayerId == 0 || (_world.GetPlayer(_targetPlayerId)?.IsDead == true && !isDead))
                {
                    _targetPlayerId = ps.PlayerId;
                }

                if (ps.PlayerId != _targetPlayerId)
                    return;

                _playerWearingSuit = snap.WearingSuit;
                bool targetOnRaft = snap.OnRaft;
                _playerOnRaft = targetOnRaft;
                _targetInDreamWorld = inDream;

                DateTime nowUtc = DateTime.UtcNow;
                if (_prevTargetRefBodyId == ps.RefBodyId && _prevTargetSampleUtc != DateTime.MinValue)
                {
                    double sampleDt = (nowUtc - _prevTargetSampleUtc).TotalSeconds;
                    if (sampleDt > 0.008 && sampleDt < 0.5)
                    {
                        float invDt = (float)(1.0 / sampleDt);
                        _targetDerivedVel = new NetVec3(
                            (ps.Position.X - _prevTargetPos.X) * invDt,
                            (ps.Position.Y - _prevTargetPos.Y) * invDt,
                            (ps.Position.Z - _prevTargetPos.Z) * invDt);
                    }
                    else if (sampleDt >= 0.5)
                    {
                        _targetDerivedVel = default;
                    }
                }
                else
                {
                    _targetDerivedVel = default;
                }
                _prevTargetPos = ps.Position;
                _prevTargetRefBodyId = ps.RefBodyId;
                _prevTargetSampleUtc = nowUtc;

                if (_mode != BotMode.Stay && _mode != BotMode.GoTo || !_hasTargetState || _botRefBodyId == 0)
                {
                    _botRefBodyId = ps.RefBodyId;
                    _targetAnchorPos = ps.Position;
                    _targetRot = ps.Rotation;
                }
                if (targetOnRaft)
                    _playerRaftLocalPos = ps.Velocity;

                if (_mode == BotMode.Follow || _isAttachedToShip)
                {
                    GetSurfaceBasis(ps.Rotation, out var right, out var up, out var forward);
                    _followPos = inShip
                        ? OffsetPos(ps.Position, right, 0.45f, up, 0f, forward, -1.15f)
                        : OffsetPos(ps.Position, right, 1.15f, up, 0f, forward, -0.35f);
                }

                if (_autoReflexes)
                {
                    if (!inShip)
                        _manualShipDetach = false;

                    if (inShip && !_isAttachedToShip && !_manualShipDetach && !isDead)
                    {
                        _isAttachedToShip = true;
                        _hostShipPlayerId = _targetPlayerId;
                        SendPassengerSync(true, _hostShipPlayerId);
                        Console.WriteLine($"[TestBot] Target #{_targetPlayerId} entered ship -> attached to ship floor!");
                    }
                    else if (!inShip && _isAttachedToShip && (!_manualShipAttach || _mode == BotMode.Follow))
                    {
                        _manualShipAttach = false;
                        _isAttachedToShip = false;
                        _hostShipPlayerId = 0;
                        SendPassengerSync(false, 0);
                        Console.WriteLine($"[TestBot] Target #{_targetPlayerId} exited ship -> unbuckled!");
                    }

                    // If bot is inside ship and any friend died, schedule automatic SpawnFriend reflex (15s cooldown per player)
                    if (_isAttachedToShip && !wasDead && isDead)
                    {
                        if (!_lastAutoSpawnTargetUtc.TryGetValue(snap.PlayerId, out var lastUtc) ||
                            (DateTime.UtcNow - lastUtc).TotalSeconds >= 15.0)
                        {
                            _pendingAutoSpawnTargetId = snap.PlayerId;
                            _pendingAutoSpawnDeadlineUtc = DateTime.UtcNow.AddSeconds(1.8);
                        }
                    }
                    else if (_isAttachedToShip && _pendingAutoSpawnDeadlineUtc == DateTime.MaxValue)
                    {
                        var deadFriend = _world.FindAnyDeadPlayer();
                        if (deadFriend != null &&
                            (!_lastAutoSpawnTargetUtc.TryGetValue(deadFriend.PlayerId, out var lastUtc) ||
                             (DateTime.UtcNow - lastUtc).TotalSeconds >= 15.0))
                        {
                            _pendingAutoSpawnTargetId = deadFriend.PlayerId;
                            _pendingAutoSpawnDeadlineUtc = DateTime.UtcNow.AddSeconds(1.8);
                        }
                    }
                }

                if (!_hasTargetState)
                {
                    _hasTargetState = true;
                    _botPos = _followPos;
                    Console.WriteLine($"[TestBot] Locked onto player #{ps.PlayerId} ({snap.Name}) at {BotWorldState.GetBodyName(ps.RefBodyId)} ({ps.Position.X:F1}, {ps.Position.Y:F1}, {ps.Position.Z:F1})");
                }
            }
        }

        public void Tick(float dt)
        {
            if (!_world.Joined || _world.LocalPlayerId == 0)
                return;

            // Advance local elapsed clock between server syncs
            _world.LoopElapsedSeconds += dt;

            NetVec3 sentPos;
            NetQuat sentRot;
            NetVec3 sentVel;
            int sentRefBodyId;
            PlayerStateFlags sentFlags;
            bool sendProbe;
            NetVec3 probePos = default;

            lock (_stateLock)
            {
                _phase += dt;

                // Execute reflexive SpawnFriend if pending
                if (_autoReflexes && _isAttachedToShip && _pendingAutoSpawnDeadlineUtc != DateTime.MaxValue &&
                    DateTime.UtcNow >= _pendingAutoSpawnDeadlineUtc)
                {
                    _pendingAutoSpawnDeadlineUtc = DateTime.MaxValue;
                    var dead = _world.FindAnyDeadPlayer();
                    if (dead != null)
                    {
                        _lastAutoSpawnTargetUtc[dead.PlayerId] = DateTime.UtcNow;
                        SendSpawnFriendInternal(dead.PlayerId);
                        SendChat($"Respawning {dead.Name} inside our ship!");
                    }
                }

                GetSurfaceBasis(_targetRot, out var right, out var up, out var forward);

                if (_mode == BotMode.Follow || _isAttachedToShip || _playerOnRaft)
                {
                    _followPos = new NetVec3(
                        _followPos.X + _targetDerivedVel.X * dt,
                        _followPos.Y + _targetDerivedVel.Y * dt,
                        _followPos.Z + _targetDerivedVel.Z * dt);
                }

                NetVec3 desiredPos = _followPos;
                int desiredRefBody = _botRefBodyId;

                if (!_isAttachedToShip)
                {
                    switch (_mode)
                    {
                        case BotMode.Patrol:
                        {
                            float ox = (float)Math.Cos(_phase * 0.8) * 3.5f;
                            float oz = (float)Math.Sin(_phase * 0.8) * 3.5f;
                            desiredPos = OffsetPos(_targetAnchorPos, right, ox, up, 0.25f, forward, oz);
                            break;
                        }
                        case BotMode.Explore:
                        {
                            float ox = (float)Math.Cos(_phase * 0.45) * 9.5f;
                            float oz = (float)Math.Sin(_phase * 0.45) * 9.5f;
                            desiredPos = OffsetPos(_targetAnchorPos, right, ox, up, 0.4f, forward, oz);
                            break;
                        }
                        case BotMode.Orbit:
                        {
                            float ox = (float)Math.Cos(_phase * 1.6) * 3.8f;
                            float oz = (float)Math.Sin(_phase * 1.6) * 3.8f;
                            float oy = 1.8f + (float)Math.Sin(_phase * 2.0) * 0.4f;
                            desiredPos = OffsetPos(_targetAnchorPos, right, ox, up, oy, forward, oz);
                            break;
                        }
                        case BotMode.Stay:
                            desiredPos = _botPos;
                            break;
                        case BotMode.GoTo:
                            desiredRefBody = _gotoRefBodyId;
                            desiredPos = _gotoPos;
                            break;
                    }
                }

                if (desiredRefBody != _botRefBodyId)
                {
                    _botRefBodyId = desiredRefBody;
                    float jumpDx = desiredPos.X - _botPos.X;
                    float jumpDy = desiredPos.Y - _botPos.Y;
                    float jumpDz = desiredPos.Z - _botPos.Z;
                    // Only snap on massive cross-planet reference frame switches (> 500m)
                    if (jumpDx * jumpDx + jumpDy * jumpDy + jumpDz * jumpDz > 250000f)
                        _botPos = desiredPos;
                }

                float dx = desiredPos.X - _botPos.X;
                float dy = desiredPos.Y - _botPos.Y;
                float dz = desiredPos.Z - _botPos.Z;
                float distSq = dx * dx + dy * dy + dz * dz;

                bool inDreamWorld = _botRefBodyId == 20;
                bool wearingSuit = _suitOverride ?? (!inDreamWorld && (_playerWearingSuit || _jetpackOn || _mode == BotMode.Orbit));
                bool jetpackReady = !inDreamWorld && wearingSuit && _jetpackFuel > 0f && DateTime.UtcNow >= _jetpackCooldownUntilUtc;
                bool wantsJetpack = !inDreamWorld && wearingSuit && (_jetpackOn || (!_isAttachedToShip && !_playerOnRaft && (_mode == BotMode.Orbit || distSq > 20f)));
                bool jetpackFiring = wantsJetpack && jetpackReady;

                if (jetpackFiring)
                {
                    _jetpackFuel = Math.Max(0f, _jetpackFuel - 0.11f * dt);
                    if (_jetpackFuel <= 0.001f)
                    {
                        _jetpackFuel = 0f;
                        _jetpackCooldownUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        jetpackFiring = false;
                    }
                }
                else
                {
                    _jetpackFuel = Math.Min(1f, _jetpackFuel + 0.22f * dt);
                }
                _jetpackCurrentlyFiring = jetpackFiring;

                if (_isAttachedToShip || (_playerOnRaft && _mode != BotMode.Stay))
                {
                    _botPos = desiredPos;
                    _botVel = _playerOnRaft ? _targetDerivedVel : new NetVec3(0f, 0f, 0f);
                }
                else
                {
                    var delta = new NetVec3(dx, dy, dz);
                    float normalDelta = Dot(delta, up);

                    // Smoothly climb/descend instead of snapping vertically
                    if (_mode == BotMode.Follow || _mode == BotMode.Patrol || _mode == BotMode.Explore)
                    {
                        float vertRate = jetpackFiring ? 7.5f : 4.5f;
                        float stepN = normalDelta * Math.Min(1f, dt * vertRate);
                        _botPos = OffsetPos(_botPos, right, 0f, up, stepN, forward, 0f);
                        normalDelta -= stepN;
                    }

                    var tangentDelta = new NetVec3(
                        delta.X - up.X * normalDelta,
                        delta.Y - up.Y * normalDelta,
                        delta.Z - up.Z * normalDelta);
                    float tanDistSq = tangentDelta.X * tangentDelta.X + tangentDelta.Y * tangentDelta.Y + tangentDelta.Z * tangentDelta.Z;
                    float moveDistSq = (_mode == BotMode.Orbit || _mode == BotMode.GoTo) ? distSq : tanDistSq;
                    NetVec3 moveVec = (_mode == BotMode.Orbit || _mode == BotMode.GoTo) ? delta : tangentDelta;

                    float dist = (float)Math.Sqrt(moveDistSq);
                    float maxSpeed = jetpackFiring
                        ? (dist > 40f ? 32f : 16f)
                        : 6.2f;
                    float speed = _mode == BotMode.Orbit
                        ? (jetpackFiring ? 6.5f : 4.5f)
                        : Math.Min(maxSpeed, Math.Max(1.8f, dist * 3.5f));
                    if (dist > 0.02f)
                    {
                        float step = Math.Min(dist, speed * dt);
                        float actualSpeed = dist > 0.08f ? (step / dt) : 0f;
                        _botVel = new NetVec3((moveVec.X / dist) * actualSpeed, (moveVec.Y / dist) * actualSpeed, (moveVec.Z / dist) * actualSpeed);
                        _botPos = new NetVec3(
                            _botPos.X + (moveVec.X / dist) * step,
                            _botPos.Y + (moveVec.Y / dist) * step,
                            _botPos.Z + (moveVec.Z / dist) * step);
                    }
                    else
                    {
                        _botVel = new NetVec3(0f, 0f, 0f);
                    }
                }

                if (_jumpVelY != 0f || _jumpHeight > 0f)
                {
                    _jumpHeight += _jumpVelY * dt;
                    _jumpVelY -= 9.8f * dt;
                    if (_jumpHeight <= 0f)
                    {
                        _jumpHeight = 0f;
                        _jumpVelY = 0f;
                    }
                }

                bool flashOn = _flashlightOverride ?? (_targetInDreamWorld ? true : _flashlightOn);
                bool lanternFocused = _lanternFocusOverride ?? (_targetInDreamWorld && _lanternFocused);

                sentFlags = wearingSuit ? PlayerStateFlags.WearingSuit : PlayerStateFlags.None;
                if (flashOn) sentFlags |= PlayerStateFlags.FlashlightOn;
                if (lanternFocused) sentFlags |= PlayerStateFlags.LanternFocused;
                if (jetpackFiring)
                    sentFlags |= PlayerStateFlags.JetpackOn;

                if (_isAttachedToShip)
                {
                    sentFlags |= PlayerStateFlags.InShip;
                    sentVel = new NetVec3(0.45f, 0.85f, -1.15f);
                }
                else if (_playerOnRaft && _mode != BotMode.Stay)
                {
                    sentFlags |= PlayerStateFlags.OnRaft;
                    float targetRx = Math.Clamp(_playerRaftLocalPos.X + 0.85f, -1.4f, 1.4f);
                    if (Math.Abs(targetRx - _playerRaftLocalPos.X) < 0.45f)
                        targetRx = Math.Clamp(_playerRaftLocalPos.X - 0.85f, -1.4f, 1.4f);
                    float targetRz = Math.Clamp(_playerRaftLocalPos.Z - 0.35f, -1.4f, 1.4f);
                    float targetRy = Math.Clamp(_playerRaftLocalPos.Y, 0.75f, 1.6f) + _jumpHeight;
                    float rLerp = Math.Min(1f, dt * 10f);
                    _botRaftLocalPos = new NetVec3(
                        _botRaftLocalPos.X + (targetRx - _botRaftLocalPos.X) * rLerp,
                        _botRaftLocalPos.Y + (targetRy - _botRaftLocalPos.Y) * rLerp,
                        _botRaftLocalPos.Z + (targetRz - _botRaftLocalPos.Z) * rLerp);
                    sentVel = _botRaftLocalPos;
                }
                else
                {
                    sentVel = _botVel;
                }

                sentPos = _jumpHeight > 0f
                    ? OffsetPos(_botPos, right, 0f, up, _jumpHeight, forward, 0f)
                    : _botPos;
                sentRot = _targetRot;
                if (_lookAtPos.HasValue)
                {
                    var lookDir = new NetVec3(
                        _lookAtPos.Value.X - sentPos.X,
                        _lookAtPos.Value.Y - sentPos.Y,
                        _lookAtPos.Value.Z - sentPos.Z);
                    sentRot = LookRotation(lookDir, up, _targetRot);
                }
                else if (_aimDir.HasValue)
                {
                    sentRot = LookRotation(_aimDir.Value, up, _targetRot);
                }
                sentRefBodyId = _botRefBodyId;

                sendProbe = _probeLaunched;
                if (sendProbe)
                {
                    probePos = OffsetPos(_botPos,
                        right, (float)Math.Cos(_phase * 2.2) * 3.2f,
                        up, 3.0f,
                        forward, (float)Math.Sin(_phase * 2.2) * 3.2f);
                }
            }

            SendRaw(PacketSerializer.SerializePlayerState(new PlayerStatePacket
            {
                PlayerId = _world.LocalPlayerId,
                RefBodyId = sentRefBodyId,
                Position = sentPos,
                Rotation = sentRot,
                Velocity = sentVel,
                Flags = sentFlags,
                CameraPitch = 0f,
                AngularVelocity = new NetVec3(0f, 0f, 0f)
            }));

            if (sendProbe)
            {
                SendRaw(PacketSerializer.SerializeProbeState(new ProbeStatePacket
                {
                    PlayerId = _world.LocalPlayerId,
                    IsLaunched = true,
                    IsAnchored = false,
                    RefBodyId = sentRefBodyId,
                    Position = probePos,
                    Rotation = NetQuat.Identity
                }));
            }
        }

        public List<string> ApplyAgentAction(AgentActionRequest req)
        {
            var applied = new List<string>();
            _world.LastAgentActionUtc = DateTime.UtcNow;

            if (!string.IsNullOrWhiteSpace(req.Thought))
            {
                _world.LastAgentThought = req.Thought.Trim();
                Console.WriteLine($"[AgentThought] {_world.LastAgentThought}");
                applied.Add("thought");
            }

            lock (_stateLock)
            {
                if (req.AutoReflexes.HasValue)
                {
                    _autoReflexes = req.AutoReflexes.Value;
                    applied.Add($"autoReflexes={_autoReflexes}");
                }

                if (req.TargetPlayerId.HasValue && req.TargetPlayerId.Value != 0)
                {
                    _targetPlayerId = req.TargetPlayerId.Value;
                    applied.Add($"targetPlayerId={_targetPlayerId}");
                }

                if (!string.IsNullOrWhiteSpace(req.Mode) && Enum.TryParse<BotMode>(req.Mode.Trim(), true, out var parsedMode))
                {
                    _mode = parsedMode;
                    if (_mode == BotMode.Follow)
                    {
                        _manualShipAttach = false;
                        var targetSnap = _world.GetPlayer(_targetPlayerId);
                        if (_isAttachedToShip && (targetSnap == null || !targetSnap.InShip))
                        {
                            _isAttachedToShip = false;
                            _hostShipPlayerId = 0;
                            SendPassengerSync(false, 0);
                        }
                    }
                    applied.Add($"mode={_mode}");
                }

                if (req.GotoPos != null)
                {
                    _gotoRefBodyId = req.GotoRefBodyId ?? _botRefBodyId;
                    _gotoPos = new NetVec3(req.GotoPos.X, req.GotoPos.Y, req.GotoPos.Z);
                    _mode = BotMode.GoTo;
                    applied.Add($"gotoPos=({req.GotoPos.X:F1},{req.GotoPos.Y:F1},{req.GotoPos.Z:F1})@Body#{_gotoRefBodyId}");
                }
                else if (req.GotoOffset != null)
                {
                    GetSurfaceBasis(_targetRot, out var right, out var up, out var forward);
                    _gotoRefBodyId = _botRefBodyId;
                    _gotoPos = OffsetPos(_targetAnchorPos, right, req.GotoOffset.X, up, req.GotoOffset.Y, forward, req.GotoOffset.Z);
                    _mode = BotMode.GoTo;
                    applied.Add($"gotoOffset=({req.GotoOffset.X:F1},{req.GotoOffset.Y:F1},{req.GotoOffset.Z:F1})");
                }

                if (req.Flashlight.HasValue)
                {
                    _flashlightOverride = req.Flashlight.Value;
                    _flashlightOn = req.Flashlight.Value;
                    applied.Add($"flashlight={req.Flashlight.Value}");
                }

                if (req.LanternFocus.HasValue)
                {
                    _lanternFocusOverride = req.LanternFocus.Value;
                    _lanternFocused = req.LanternFocus.Value;
                    applied.Add($"lanternFocus={req.LanternFocus.Value}");
                }

                if (req.Jetpack.HasValue)
                {
                    _jetpackOn = req.Jetpack.Value;
                    applied.Add($"jetpack={_jetpackOn}");
                }

                if (!string.IsNullOrWhiteSpace(req.Suit))
                {
                    string s = req.Suit.Trim().ToLowerInvariant();
                    if (s == "on") _suitOverride = true;
                    else if (s == "off") _suitOverride = false;
                    else _suitOverride = null;
                    applied.Add($"suit={s}");
                }

                if (req.AttachToShip.HasValue)
                {
                    _manualShipAttach = req.AttachToShip.Value;
                    _manualShipDetach = !req.AttachToShip.Value;
                    _isAttachedToShip = req.AttachToShip.Value;
                    _hostShipPlayerId = _isAttachedToShip ? _targetPlayerId : 0;
                    SendPassengerSync(_isAttachedToShip, _hostShipPlayerId);
                    applied.Add($"attachToShip={_isAttachedToShip}");
                }

                if (req.Probe.HasValue)
                {
                    _probeLaunched = req.Probe.Value;
                    if (!_probeLaunched)
                    {
                        SendRaw(PacketSerializer.SerializeProbeState(new ProbeStatePacket
                        {
                            PlayerId = _world.LocalPlayerId,
                            IsLaunched = false
                        }));
                    }
                    applied.Add($"probe={_probeLaunched}");
                }

                if (req.Jump == true)
                {
                    _jumpVelY = 6.5f;
                    applied.Add("jump");
                }

                if (req.TimeLoopReset == true)
                {
                    SendRaw(PacketSerializer.SerializeTimeLoopSync(new TimeLoopSyncPacket
                    {
                        ElapsedSeconds = 0f,
                        LoopCount = _world.LoopCount + 1,
                        ForceRestart = true
                    }));
                    applied.Add("timeLoopReset=true");
                }
                else if (req.TimeLoopElapsed.HasValue)
                {
                    SendRaw(PacketSerializer.SerializeTimeLoopSync(new TimeLoopSyncPacket
                    {
                        ElapsedSeconds = req.TimeLoopElapsed.Value,
                        LoopCount = _world.LoopCount,
                        ForceRestart = false
                    }));
                    applied.Add($"timeLoopElapsed={req.TimeLoopElapsed.Value:F1}");
                }
            }

            if (req.SendAid == true)
            {
                uint aidTarget = req.AidTargetPlayerId ?? _targetPlayerId;
                if (aidTarget != 0)
                {
                    SendRaw(PacketSerializer.SerializePlayerAction(new PlayerActionPacket
                    {
                        SourcePlayerId = _world.LocalPlayerId,
                        TargetPlayerId = aidTarget,
                        ActionType = PlayerActionType.ShareAid,
                        Message = _world.BotName
                    }));
                    applied.Add($"sendAid->{aidTarget}");
                }
            }

            if (req.SpawnFriend == true)
            {
                var dead = _world.FindAnyDeadPlayer();
                uint spawnTarget = dead?.PlayerId ?? _targetPlayerId;
                if (spawnTarget != 0)
                {
                    _lastAutoSpawnTargetUtc[spawnTarget] = DateTime.UtcNow;
                    SendSpawnFriendInternal(spawnTarget);
                    applied.Add($"spawnFriend->{spawnTarget}");
                }
            }

            if (req.ClearAim == true)
            {
                lock (_stateLock)
                {
                    _lookAtPos = null;
                    _aimDir = null;
                }
                applied.Add("clearAim");
            }

            if (req.LookAt != null)
            {
                lock (_stateLock)
                {
                    _lookAtPos = new NetVec3(req.LookAt.X, req.LookAt.Y, req.LookAt.Z);
                    _aimDir = null;
                }
                applied.Add($"lookAt=({req.LookAt.X:F1},{req.LookAt.Y:F1},{req.LookAt.Z:F1})");
            }
            else if (req.AimDir != null)
            {
                lock (_stateLock)
                {
                    _aimDir = new NetVec3(req.AimDir.X, req.AimDir.Y, req.AimDir.Z);
                    _lookAtPos = null;
                }
                applied.Add($"aimDir=({req.AimDir.X:F2},{req.AimDir.Y:F2},{req.AimDir.Z:F2})");
            }

            if (req.HatchOpen.HasValue)
            {
                if (!string.IsNullOrEmpty(_lastShipHatchPath))
                {
                    SendRaw(PacketSerializer.SerializeWorldObjectState(new WorldObjectStatePacket
                    {
                        Kind = WorldObjectKind.ShipHatch,
                        ObjectPath = _lastShipHatchPath,
                        TargetPath = string.Empty,
                        StateValue = req.HatchOpen.Value ? 1 : 0,
                        Immediate = false
                    }));
                    if (!req.HatchOpen.Value && !string.IsNullOrEmpty(_lastTractorBeamPath))
                    {
                        SendRaw(PacketSerializer.SerializeWorldObjectState(new WorldObjectStatePacket
                        {
                            Kind = WorldObjectKind.ShipTractorBeam,
                            ObjectPath = _lastTractorBeamPath,
                            TargetPath = string.Empty,
                            StateValue = 0,
                            Immediate = false
                        }));
                    }
                    applied.Add($"hatchOpen={req.HatchOpen.Value}");
                }
                else
                {
                    applied.Add("hatchOpen=ignored(noHatchPathYet)");
                }
            }

            if (!string.IsNullOrWhiteSpace(req.Chat))
            {
                SendChat(req.Chat.Trim());
                applied.Add("chat");
            }

            return applied;
        }

        public object BuildStateSnapshotObject()
        {
            lock (_stateLock)
            {
                var players = _world.GetAllPlayers();
                var playerDtos = new List<object>(players.Count);
                foreach (var p in players)
                {
                    float dx = p.Position.X - _botPos.X;
                    float dy = p.Position.Y - _botPos.Y;
                    float dz = p.Position.Z - _botPos.Z;
                    float dist = (p.RefBodyId == _botRefBodyId) ? (float)Math.Sqrt(dx * dx + dy * dy + dz * dz) : -1f;

                    playerDtos.Add(new
                    {
                        playerId = p.PlayerId,
                        name = p.Name,
                        refBodyId = p.RefBodyId,
                        refBodyName = BotWorldState.GetBodyName(p.RefBodyId),
                        position = new { x = p.Position.X, y = p.Position.Y, z = p.Position.Z },
                        distanceToBot = dist,
                        inShip = p.InShip,
                        atFlightConsole = p.AtFlightConsole,
                        wearingSuit = p.WearingSuit,
                        flashlightOn = p.FlashlightOn,
                        lanternFocused = p.LanternFocused,
                        onRaft = p.OnRaft,
                        isDead = p.IsDead,
                        jetpackOn = p.JetpackOn,
                        lastSeenSecondsAgo = Math.Round((DateTime.UtcNow - p.LastSeenUtc).TotalSeconds, 1)
                    });
                }

                return new
                {
                    joined = _world.Joined,
                    localPlayerId = _world.LocalPlayerId,
                    botName = _world.BotName,
                    uptimeSeconds = Math.Round((DateTime.UtcNow - _world.StartedUtc).TotalSeconds, 1),
                    loop = new
                    {
                        elapsedSeconds = Math.Round(_world.LoopElapsedSeconds, 1),
                        formattedTime = BotWorldState.FormatLoopTime(_world.LoopElapsedSeconds),
                        loopCount = _world.LoopCount
                    },
                    bot = new
                    {
                        mode = _mode.ToString(),
                        targetPlayerId = _targetPlayerId,
                        refBodyId = _botRefBodyId,
                        refBodyName = BotWorldState.GetBodyName(_botRefBodyId),
                        position = new { x = _botPos.X, y = _botPos.Y, z = _botPos.Z },
                        attachedToShip = _isAttachedToShip,
                        hostShipPlayerId = _hostShipPlayerId,
                        wearingSuit = _suitOverride ?? (_botRefBodyId != 20 && (_playerWearingSuit || _jetpackOn || _mode == BotMode.Orbit)),
                        flashlightOn = _flashlightOverride ?? (_targetInDreamWorld ? true : _flashlightOn),
                        lanternFocused = _lanternFocusOverride ?? (_targetInDreamWorld && _lanternFocused),
                        jetpackOn = _jetpackCurrentlyFiring,
                        jetpackFuel = Math.Round(_jetpackFuel, 2),
                        jetpackCooldownSec = Math.Round(Math.Max(0.0, (_jetpackCooldownUntilUtc - DateTime.UtcNow).TotalSeconds), 1),
                        probeLaunched = _probeLaunched,
                        autoReflexes = _autoReflexes,
                        lastThought = _world.LastAgentThought
                    },
                    players = playerDtos,
                    latestEventId = _world.GetLatestEventId()
                };
            }
        }

        private void HandleReflexChatCommand(uint senderId, string senderName, string rawText)
        {
            if (!_autoReflexes)
                return;

            // Never react to other automated bots so two bots cannot trigger an infinite chat loop.
            if (senderName.StartsWith("AntigravityBot", StringComparison.OrdinalIgnoreCase) ||
                senderName.StartsWith("TestBot", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string cmd = (rawText ?? string.Empty).Trim().ToLowerInvariant();
            if (cmd.Length == 0)
                return;

            if (cmd.Contains("flashlight off") || (cmd.Contains("light") && cmd.Contains("off")) || cmd.Contains("چراغ خاموش"))
            {
                ApplyAgentAction(new AgentActionRequest { Flashlight = false, Chat = "Flashlight OFF." });
            }
            else if (cmd.Contains("flashlight on") || (cmd.Contains("light") && cmd.Contains("on")) || cmd.Contains("چراغ روشن"))
            {
                ApplyAgentAction(new AgentActionRequest { Flashlight = true, Chat = "Flashlight ON." });
            }
            else if (cmd.Contains("jetpack on") || cmd.Contains("جت‌پک روشن"))
            {
                ApplyAgentAction(new AgentActionRequest { Jetpack = true, Chat = "Jetpack ON." });
            }
            else if (cmd.Contains("jetpack off") || cmd.Contains("جت‌پک خاموش"))
            {
                ApplyAgentAction(new AgentActionRequest { Jetpack = false, Chat = "Jetpack OFF." });
            }
            else if (cmd.Contains("suit on"))
            {
                ApplyAgentAction(new AgentActionRequest { Suit = "on", Chat = "Spacesuit ON." });
            }
            else if (cmd.Contains("suit off"))
            {
                ApplyAgentAction(new AgentActionRequest { Suit = "off", Chat = "Spacesuit OFF." });
            }
            else if (cmd.Contains("suit auto"))
            {
                ApplyAgentAction(new AgentActionRequest { Suit = "auto", Chat = "Spacesuit synced (AUTO)." });
            }
            else if (cmd.Contains("close hatch") || cmd.Contains("close door") || cmd.Contains("daro beband") || cmd.Contains("در رو ببند"))
            {
                ApplyAgentAction(new AgentActionRequest { HatchOpen = false, Chat = "Closing ship hatch." });
            }
            else if (cmd.Contains("open hatch") || cmd.Contains("open door") || cmd.Contains("daro baz") || cmd.Contains("در رو باز"))
            {
                ApplyAgentAction(new AgentActionRequest { HatchOpen = true, Chat = "Opening ship hatch." });
            }
            else if (cmd.Contains("attach") || cmd.Contains("buckle") || cmd.Contains("بیا سفینه"))
            {
                ApplyAgentAction(new AgentActionRequest { TargetPlayerId = senderId, AttachToShip = true, Chat = "Boarded your ship." });
            }
            else if (cmd.Contains("detach") || cmd.Contains("unbuckle") || cmd.Contains("پیاده شو"))
            {
                ApplyAgentAction(new AgentActionRequest { AttachToShip = false, Chat = "Detached from ship." });
            }
            else if (cmd.Contains("stay") || cmd.Contains("stop") || cmd.Contains("بمون") || cmd.Contains("وایسا"))
            {
                ApplyAgentAction(new AgentActionRequest { Mode = "Stay", Chat = "Staying here." });
            }
            else if (cmd.Contains("come") || System.Text.RegularExpressions.Regex.IsMatch(cmd, @"\btp\b") || cmd.Contains("follow") || cmd.Contains("بیا") || cmd.Contains("دنبال"))
            {
                lock (_stateLock)
                {
                    _targetPlayerId = senderId;
                }
                ApplyAgentAction(new AgentActionRequest { TargetPlayerId = senderId, Mode = "Follow", Chat = $"Following {senderName}!" });
            }
            else if (cmd.Contains("patrol") || cmd.Contains("wander") || cmd.Contains("گشت"))
            {
                ApplyAgentAction(new AgentActionRequest { TargetPlayerId = senderId, Mode = "Patrol", Chat = "Patrolling the area!" });
            }
            else if (cmd.Contains("explore") || cmd.Contains("کاوش"))
            {
                ApplyAgentAction(new AgentActionRequest { TargetPlayerId = senderId, Mode = "Explore", Chat = "Exploring around!" });
            }
            else if (cmd.Contains("orbit") || cmd.Contains("circle") || cmd.Contains("دور بزن"))
            {
                ApplyAgentAction(new AgentActionRequest { TargetPlayerId = senderId, Mode = "Orbit", Chat = "Orbiting around you!" });
            }
            else if (cmd.Contains("jump") || cmd.Contains("بپر"))
            {
                ApplyAgentAction(new AgentActionRequest { Jump = true, Chat = "Jumping!" });
            }
            else if (cmd.Contains("probe on") || cmd.Contains("launch probe") || cmd.Contains("پروب"))
            {
                ApplyAgentAction(new AgentActionRequest { Probe = true, Chat = "Launched Little Scout probe!" });
            }
            else if (cmd.Contains("probe off") || cmd.Contains("recall probe"))
            {
                ApplyAgentAction(new AgentActionRequest { Probe = false, Chat = "Recalled Little Scout probe." });
            }
            else if (cmd.Contains("oxygen") || cmd.Contains("o2") || cmd.Contains("fuel") || cmd.Contains("aid") ||
                     cmd.Contains("heal") || cmd.Contains("refill") || cmd.Contains("اکسیژن") || cmd.Contains("سوخت") || cmd.Contains("کمک"))
            {
                if ((DateTime.UtcNow - _lastAutoAidUtc).TotalSeconds > 1.5)
                {
                    _lastAutoAidUtc = DateTime.UtcNow;
                    ApplyAgentAction(new AgentActionRequest
                    {
                        SendAid = true,
                        AidTargetPlayerId = senderId,
                        Chat = $"Refilled O2, Fuel & Health for {senderName}!"
                    });
                }
            }
            else if (cmd.Contains("spawn") || cmd.Contains("revive") || cmd.Contains("اسپاون") || cmd.Contains("زند"))
            {
                ApplyAgentAction(new AgentActionRequest { SpawnFriend = true, Chat = "Triggering Spawn Friend!" });
            }
            else if (cmd.Contains("supernova") || cmd.Contains("reset loop") || cmd.Contains("ابرنواختر") || cmd.Contains("ریست لوپ") || cmd.Contains("لوپ"))
            {
                ApplyAgentAction(new AgentActionRequest { TimeLoopReset = true, Chat = "Supernova detected! Resetting time loop." });
            }
        }

        public void SendChat(string text)
        {
            byte[] bytes = PacketSerializer.SerializeChatMessage(new ChatMessagePacket
            {
                PlayerId = _world.LocalPlayerId,
                SenderName = _world.BotName,
                Text = text
            });
            SendRaw(bytes);
        }

        private void SendPassengerSync(bool isPassenger, uint hostShipId)
        {
            SendRaw(PacketSerializer.SerializePassengerSync(new PassengerSyncPacket
            {
                PassengerPlayerId = _world.LocalPlayerId,
                HostShipPlayerId = hostShipId,
                IsPassenger = isPassenger,
                LocalSeatPos = isPassenger ? new NetVec3(0.45f, 0.85f, -1.15f) : default
            }));
        }

        private void SendSpawnFriendInternal(uint targetId)
        {
            SendRaw(PacketSerializer.SerializePlayerAction(new PlayerActionPacket
            {
                SourcePlayerId = _world.LocalPlayerId,
                TargetPlayerId = targetId,
                ActionType = PlayerActionType.SpawnFriend,
                Message = _world.BotName
            }));
        }

        private void SendRaw(byte[] bytes)
        {
            lock (_sendLock)
            {
                _stream.Write(bytes, 0, bytes.Length);
            }
        }

        private static void GetSurfaceBasis(NetQuat q, out NetVec3 right, out NetVec3 up, out NetVec3 forward)
        {
            right = RotateVector(q, 1f, 0f, 0f);
            up = RotateVector(q, 0f, 1f, 0f);
            forward = RotateVector(q, 0f, 0f, 1f);
        }

        private static NetQuat LookRotation(NetVec3 forwardIn, NetVec3 upHint, NetQuat fallback)
        {
            float fLen = (float)Math.Sqrt(forwardIn.X * forwardIn.X + forwardIn.Y * forwardIn.Y + forwardIn.Z * forwardIn.Z);
            if (fLen < 0.0001f)
                return fallback;
            float fx = forwardIn.X / fLen, fy = forwardIn.Y / fLen, fz = forwardIn.Z / fLen;

            // right = normalize(cross(upHint, forward))
            float rx = upHint.Y * fz - upHint.Z * fy;
            float ry = upHint.Z * fx - upHint.X * fz;
            float rz = upHint.X * fy - upHint.Y * fx;
            float rLen = (float)Math.Sqrt(rx * rx + ry * ry + rz * rz);
            if (rLen < 0.0001f)
                return fallback;
            rx /= rLen; ry /= rLen; rz /= rLen;

            // up = cross(forward, right)
            float ux = fy * rz - fz * ry;
            float uy = fz * rx - fx * rz;
            float uz = fx * ry - fy * rx;

            float m00 = rx, m01 = ux, m02 = fx;
            float m10 = ry, m11 = uy, m12 = fy;
            float m20 = rz, m21 = uz, m22 = fz;

            float trace = m00 + m11 + m22;
            float qw, qx, qy, qz;
            if (trace > 0f)
            {
                float s = (float)Math.Sqrt(trace + 1f) * 2f;
                qw = 0.25f * s;
                qx = (m21 - m12) / s;
                qy = (m02 - m20) / s;
                qz = (m10 - m01) / s;
            }
            else if (m00 > m11 && m00 > m22)
            {
                float s = (float)Math.Sqrt(1f + m00 - m11 - m22) * 2f;
                qw = (m21 - m12) / s;
                qx = 0.25f * s;
                qy = (m01 + m10) / s;
                qz = (m02 + m20) / s;
            }
            else if (m11 > m22)
            {
                float s = (float)Math.Sqrt(1f + m11 - m00 - m22) * 2f;
                qw = (m02 - m20) / s;
                qx = (m01 + m10) / s;
                qy = 0.25f * s;
                qz = (m12 + m21) / s;
            }
            else
            {
                float s = (float)Math.Sqrt(1f + m22 - m00 - m11) * 2f;
                qw = (m10 - m01) / s;
                qx = (m02 + m20) / s;
                qy = (m12 + m21) / s;
                qz = 0.25f * s;
            }
            return new NetQuat(qx, qy, qz, qw);
        }

        private static NetVec3 RotateVector(NetQuat q, float vx, float vy, float vz)
        {
            float lenSq = q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W;
            if (lenSq < 1e-6f)
                return new NetVec3(vx, vy, vz);

            float invLen = 1f / (float)Math.Sqrt(lenSq);
            float qx = q.X * invLen, qy = q.Y * invLen, qz = q.Z * invLen, qw = q.W * invLen;

            float tx = 2f * (qy * vz - qz * vy);
            float ty = 2f * (qz * vx - qx * vz);
            float tz = 2f * (qx * vy - qy * vx);

            float cx = qy * tz - qz * ty;
            float cy = qz * tx - qx * tz;
            float cz = qx * ty - qy * tx;

            return new NetVec3(
                vx + qw * tx + cx,
                vy + qw * ty + cy,
                vz + qw * tz + cz);
        }

        private static NetVec3 OffsetPos(NetVec3 origin, NetVec3 right, float r, NetVec3 up, float u, NetVec3 forward, float f)
        {
            return new NetVec3(
                origin.X + right.X * r + up.X * u + forward.X * f,
                origin.Y + right.Y * r + up.Y * u + forward.Y * f,
                origin.Z + right.Z * r + up.Z * u + forward.Z * f);
        }

        private static float Dot(NetVec3 a, NetVec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    }
}
