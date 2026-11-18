using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using OWDirectMP.Shared;

namespace OWDirectMP.Server;

public sealed class GameServer
{
    private readonly int _port;
    private readonly TcpListener _listener;
    private readonly ConcurrentDictionary<uint, ClientSession> _sessions = new();
    private readonly ConcurrentDictionary<uint, ProbeStatePacket> _activeProbes = new();
    private readonly ConcurrentDictionary<string, RaftSyncPacket> _raftStates = new();
    private readonly ConcurrentDictionary<uint, PassengerSyncPacket> _passengerStates = new();
    private readonly ConcurrentDictionary<string, GhostSyncPacket> _ghostStates = new();
    private readonly ConcurrentDictionary<uint, EyePhasePacket> _playerEyePhases = new();
    private readonly HashSet<string> _revealedFacts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WorldObjectStatePacket> _objectStates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ItemSocketSyncPacket> _itemSockets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ShipDamageStatePacket> _shipDamageStates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ItemCarryStatePacket> _activeCarriedItems = new(StringComparer.Ordinal);
    private readonly object _loopLock = new();
    private readonly object _worldLock = new();
    private readonly ReadyBarrierCoordinator _readyBarrier;
    private readonly AuthorityLeaseManager _authorityManager;

    private uint _nextPlayerId = 1;
    private double _loopElapsedSeconds;
    private int _loopCount = 1;
    private DateTime _lastTickUtc = DateTime.UtcNow;
    private DateTime _lastAutoResetUtc = DateTime.MinValue;

    public GameServer(int port)
    {
        _port = port;
        _listener = new TcpListener(IPAddress.Any, port);
        _readyBarrier = new ReadyBarrierCoordinator(() => _sessions.Values, BroadcastToAll, Log);
        _authorityManager = new AuthorityLeaseManager(() => _sessions.Values, BroadcastToAll, Log);
    }

    public async Task RunAsync(CancellationToken ct)
    {
        _listener.Start();
        _lastTickUtc = DateTime.UtcNow;

        Log($"Listening on 0.0.0.0:{_port} (TCP NoDelay, pure sockets - no Steam/EOS)");

        Task acceptTask = AcceptLoopAsync(ct);
        Task tickTask = ServerTickLoopAsync(ct);

        await Task.WhenAll(acceptTask, tickTask);
    }

    public void Stop()
    {
        try { _listener.Stop(); } catch { }
    }

    public IReadOnlyCollection<ClientSession> GetJoinedSessions()
    {
        return _sessions.Values.Where(s => s.IsJoined).OrderBy(s => s.PlayerId).ToList();
    }

    public void BroadcastServerChat(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        byte[] pkt = PacketSerializer.SerializeChatMessage(new ChatMessagePacket
        {
            PlayerId = 0,
            SenderName = "[SERVER]",
            Text = text
        });
        BroadcastToAll(pkt, excludePlayerId: null);
        Log($"[CHAT] [SERVER]: {text}");
    }

    public async Task<bool> KickPlayerAsync(string target)
    {
        ClientSession? session = null;
        if (uint.TryParse(target, out uint id))
        {
            _sessions.TryGetValue(id, out session);
        }
        else
        {
            session = _sessions.Values.FirstOrDefault(s =>
                s.IsJoined && string.Equals(s.PlayerName, target, StringComparison.OrdinalIgnoreCase));
        }

        if (session == null)
            return false;

        await RemoveSessionAsync(session, "Kicked by server admin");
        return true;
    }

    public (float Elapsed, int LoopCount, bool RolledOver) GetLoopState()
    {
        bool rolledOver;
        float elapsed;
        int loopCount;
        lock (_loopLock)
        {
            rolledOver = AdvanceLoopLocked();
            elapsed = (float)_loopElapsedSeconds;
            loopCount = _loopCount;
        }
        if (rolledOver)
            ClearTransientLoopState();
        return (elapsed, loopCount, rolledOver);
    }

    public void ResetLoop(bool broadcast)
    {
        TimeLoopSyncPacket sync;
        lock (_loopLock)
        {
            _loopElapsedSeconds = 0;
            _loopCount++;
            _lastTickUtc = DateTime.UtcNow;
            sync = new TimeLoopSyncPacket
            {
                ElapsedSeconds = 0f,
                LoopCount = _loopCount,
                ForceRestart = true
            };
        }

        ClearTransientLoopState();
        foreach (var s in _sessions.Values)
            s.SetDead(false);

        _readyBarrier.OnLoopReset();

        if (broadcast)
        {
            BroadcastToAll(PacketSerializer.SerializeTimeLoopSync(sync), null);
            Log($"Loop reset -> Loop #{sync.LoopCount}");
        }
    }

    private void ClearTransientLoopState()
    {
        lock (_worldLock)
        {
            _objectStates.Clear();
            _itemSockets.Clear();
            _shipDamageStates.Clear();
            _activeCarriedItems.Clear();
        }
        _raftStates.Clear();
        _passengerStates.Clear();
        _activeProbes.Clear();
        _ghostStates.Clear();
        _playerEyePhases.Clear();
    }

    private void CheckAllPlayersDeadAndReset()
    {
        var joined = _sessions.Values.Where(s => s.IsJoined).ToList();
        if (joined.Count == 0 || !joined.All(s => s.IsDead))
            return;

        lock (_loopLock)
        {
            if ((DateTime.UtcNow - _lastAutoResetUtc).TotalSeconds < 2.5)
                return;
            // Re-verify inside lock so near-simultaneous death packets trigger once
            joined = _sessions.Values.Where(s => s.IsJoined).ToList();
            if (joined.Count == 0 || !joined.All(s => s.IsDead))
                return;
            _lastAutoResetUtc = DateTime.UtcNow;
        }

        Log($"All {joined.Count} player(s) dead -> auto-restarting shared time loop");
        ResetLoop(broadcast: true);
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient tcpClient;
            try
            {
                tcpClient = await _listener.AcceptTcpClientAsync(ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                Log($"Accept error: {ex.Message}");
                continue;
            }

            uint playerId = Interlocked.Increment(ref _nextPlayerId) - 1;
            var session = new ClientSession(playerId, tcpClient);
            _sessions[playerId] = session;
            session.StartSendLoop();

            _ = Task.Run(() => HandleClientAsync(session, ct), CancellationToken.None);
        }
    }

    private async Task HandleClientAsync(ClientSession session, CancellationToken ct)
    {
        string disconnectReason = "Connection closed";
        try
        {
            Log($"Incoming TCP connection from {session.RemoteEndPoint} (pending id={session.PlayerId})");

            while (!ct.IsCancellationRequested)
            {
                FramedPacket? frame = await session.ReadFrameAsync(ct);
                if (frame == null)
                    break;

                session.Touch();
                FramedPacket pkt = frame.Value;

                if (!session.IsJoined)
                {
                    if (pkt.Type != PacketType.JoinRequest)
                    {
                        disconnectReason = "Expected JoinRequest first";
                        break;
                    }

                    var joinReq = PacketSerializer.DeserializeJoinRequest(pkt.Payload);
                    if (joinReq.ProtocolVersion != ProtocolConstants.ProtocolVersion)
                    {
                        var reject = PacketSerializer.SerializeJoinResponse(new JoinResponsePacket
                        {
                            Accepted = false,
                            RejectReason = $"Protocol mismatch (server={ProtocolConstants.ProtocolVersion}, client={joinReq.ProtocolVersion})"
                        });
                        session.EnqueueSend(reject);
                        await Task.Delay(100, CancellationToken.None);
                        disconnectReason = "Protocol mismatch";
                        break;
                    }

                    string uniqueName = MakeUniqueName(joinReq.PlayerName);
                    var existing = _sessions.Values
                        .Where(s => s.IsJoined && s.PlayerId != session.PlayerId)
                        .Select(s => new PlayerInfo { PlayerId = s.PlayerId, Name = s.PlayerName })
                        .ToList();

                    if (existing.Count == 0)
                    {
                        ResetLoop(broadcast: false);
                        Log($"First player '{uniqueName}' joined empty server -> reset loop to Loop #{_loopCount} (00:00)");
                    }

                    session.MarkJoined(uniqueName, joinReq.IsHeadlessBot, joinReq.WorldHash);
                    (float elapsed, int loopCount, _) = GetLoopState();

                    session.EnqueueSend(PacketSerializer.SerializeJoinResponse(new JoinResponsePacket
                    {
                        Accepted = true,
                        AssignedPlayerId = session.PlayerId,
                        CurrentLoopElapsed = elapsed,
                        LoopCount = loopCount,
                        ExistingPlayers = existing
                    }));

                    WorldStateSnapshotPacket snapshot;
                    lock (_worldLock)
                    {
                        snapshot = new WorldStateSnapshotPacket
                        {
                            RevealedFacts = _revealedFacts.ToList(),
                            ObjectStates = _objectStates.Values.Select(o => new WorldObjectStatePacket
                            {
                                Kind = o.Kind,
                                ObjectPath = o.ObjectPath,
                                TargetPath = o.TargetPath,
                                StateValue = o.StateValue,
                                Immediate = true
                            }).ToList(),
                            ItemSockets = _itemSockets.Values.ToList(),
                            Rafts = _raftStates.Values.ToList(),
                            ShipDamageStates = _shipDamageStates.Values.ToList()
                        };
                    }
                    session.EnqueueSend(PacketSerializer.SerializeWorldStateSnapshot(snapshot));

                    lock (_worldLock)
                    {
                        foreach (var itemCarry in _activeCarriedItems.Values)
                        {
                            session.EnqueueSend(PacketSerializer.SerializeItemCarryState(itemCarry));
                        }
                    }

                    foreach (var passenger in _passengerStates.Values)
                    {
                        if (passenger.IsPassenger)
                            session.EnqueueSend(PacketSerializer.SerializePassengerSync(passenger));
                    }

                    foreach (var probe in _activeProbes.Values)
                    {
                        if (probe.IsLaunched && probe.PlayerId != session.PlayerId)
                            session.EnqueueSend(PacketSerializer.SerializeProbeState(probe));
                    }

                    foreach (var ghost in _ghostStates.Values)
                    {
                        session.EnqueueSend(PacketSerializer.SerializeGhostSync(ghost));
                    }

                    foreach (var eye in _playerEyePhases.Values)
                    {
                        session.EnqueueSend(PacketSerializer.SerializeEyePhase(eye));
                    }

                    BroadcastToAll(PacketSerializer.SerializePlayerJoined(new PlayerJoinedPacket
                    {
                        PlayerId = session.PlayerId,
                        PlayerName = session.PlayerName
                    }), excludePlayerId: session.PlayerId);

                    _authorityManager.UpdateAuthorities();
                    _authorityManager.SendCurrentAuthoritiesTo(session);

                    Log($"Player #{session.PlayerId} '{session.PlayerName}' joined from {session.RemoteEndPoint} (v{joinReq.ModVersion}) [facts={snapshot.RevealedFacts.Count}, objs={snapshot.ObjectStates.Count}]");
                    continue;
                }

                switch (pkt.Type)
                {
                    case PacketType.PlayerState:
                    {
                        var state = PacketSerializer.DeserializePlayerState(pkt.Payload);
                        state.PlayerId = session.PlayerId;
                        session.LastRefBodyId = state.RefBodyId;
                        bool nowDead = (state.Flags & PlayerStateFlags.IsDead) != 0;
                        bool prevDead = session.IsDead;
                        session.SetDead(nowDead);

                        byte[] serializedPlayerState = PacketSerializer.SerializePlayerState(state);
                        bool forceHighRate = (nowDead != prevDead);

                        foreach (var kv in _sessions)
                        {
                            var target = kv.Value;
                            if (!target.IsJoined || target.PlayerId == session.PlayerId)
                                continue;

                            if (session.ShouldSendSpatialUpdate(target.PlayerId, target.LastRefBodyId, forceHighRate))
                            {
                                target.EnqueueSend(serializedPlayerState);
                            }
                        }

                        if (nowDead && !prevDead)
                            CheckAllPlayersDeadAndReset();
                        break;
                    }

                    case PacketType.ShipState:
                    {
                        var state = PacketSerializer.DeserializeShipState(pkt.Payload);
                        state.PlayerId = session.PlayerId;
                        BroadcastToAll(PacketSerializer.SerializeShipState(state), excludePlayerId: session.PlayerId);
                        break;
                    }

                    case PacketType.ProbeState:
                    {
                        var probe = PacketSerializer.DeserializeProbeState(pkt.Payload);
                        probe.PlayerId = session.PlayerId;
                        if (probe.IsLaunched)
                            _activeProbes[session.PlayerId] = probe;
                        else
                            _activeProbes.TryRemove(session.PlayerId, out _);

                        BroadcastToAll(PacketSerializer.SerializeProbeState(probe), excludePlayerId: session.PlayerId);
                        break;
                    }

                    case PacketType.ShipLogFactRevealed:
                    {
                        var factPkt = PacketSerializer.DeserializeShipLogFactRevealed(pkt.Payload);
                        var added = new List<string>();
                        lock (_worldLock)
                        {
                            foreach (string id in factPkt.FactIds)
                            {
                                if (!string.IsNullOrWhiteSpace(id) && _revealedFacts.Add(id))
                                    added.Add(id);
                            }
                        }

                        if (added.Count > 0)
                        {
                            Log($"ShipLog synced +{added.Count} fact(s) from '{session.PlayerName}' (total={_revealedFacts.Count})");
                            BroadcastToAll(PacketSerializer.SerializeShipLogFactRevealed(new ShipLogFactRevealedPacket
                            {
                                FactIds = added,
                                ShowNotification = factPkt.ShowNotification
                            }), excludePlayerId: session.PlayerId);
                        }
                        break;
                    }

                    case PacketType.WorldObjectState:
                    {
                        var obj = PacketSerializer.DeserializeWorldObjectState(pkt.Payload);
                        if (!string.IsNullOrEmpty(obj.ObjectPath))
                        {
                            string key = $"{(byte)obj.Kind}:{obj.ObjectPath}";
                            lock (_worldLock)
                            {
                                _objectStates[key] = new WorldObjectStatePacket
                                {
                                    Kind = obj.Kind,
                                    ObjectPath = obj.ObjectPath,
                                    TargetPath = obj.TargetPath,
                                    StateValue = obj.StateValue,
                                    Immediate = true
                                };
                            }
                            BroadcastToAll(PacketSerializer.SerializeWorldObjectState(obj), excludePlayerId: session.PlayerId);
                        }
                        break;
                    }

                    case PacketType.PlayerAction:
                    {
                        var action = PacketSerializer.DeserializePlayerAction(pkt.Payload);
                        action.SourcePlayerId = session.PlayerId;

                        if (action.ActionType == PlayerActionType.SharedLoopRestart)
                        {
                            ResetLoop(broadcast: false);
                            Log($"Player '{session.PlayerName}' triggered shared loop restart (Loop #{_loopCount})");
                            BroadcastToAll(PacketSerializer.SerializePlayerAction(action), excludePlayerId: session.PlayerId);
                        }
                        else if (action.ActionType == PlayerActionType.ShareAid)
                        {
                            if (action.TargetPlayerId != 0 && _sessions.TryGetValue(action.TargetPlayerId, out var target) && target.IsJoined)
                            {
                                target.EnqueueSend(PacketSerializer.SerializePlayerAction(action));
                            }
                            else
                            {
                                BroadcastToAll(PacketSerializer.SerializePlayerAction(action), excludePlayerId: session.PlayerId);
                            }
                        }
                        else if (action.ActionType == PlayerActionType.SpawnFriend)
                        {
                            byte[] spawnBytes = PacketSerializer.SerializePlayerAction(action);
                            if (action.TargetPlayerId != 0 && _sessions.TryGetValue(action.TargetPlayerId, out var target) && target.IsJoined)
                            {
                                target.SetDead(false);
                                target.EnqueueSend(spawnBytes);
                            }
                            else
                            {
                                foreach (var s in _sessions.Values)
                                {
                                    if (s.IsJoined && s.PlayerId != session.PlayerId && s.IsDead)
                                    {
                                        s.SetDead(false);
                                        s.EnqueueSend(spawnBytes);
                                    }
                                }
                            }
                            Log($"Player '{session.PlayerName}' triggered SpawnFriend inside ship");
                        }
                        break;
                    }

                    case PacketType.TimeLoopSync:
                    {
                        var sync = PacketSerializer.DeserializeTimeLoopSync(pkt.Payload);
                        uint? hostId = GetHostPlayerId();
                        if (hostId == session.PlayerId || sync.ForceRestart)
                        {
                            if (sync.ForceRestart)
                                ClearTransientLoopState();

                            lock (_loopLock)
                            {
                                _loopElapsedSeconds = Math.Clamp(sync.ElapsedSeconds, 0f, ProtocolConstants.LoopDurationSeconds);
                                if (sync.LoopCount > _loopCount)
                                    _loopCount = sync.LoopCount;
                                _lastTickUtc = DateTime.UtcNow;
                            }

                            var rebroadcast = new TimeLoopSyncPacket
                            {
                                ElapsedSeconds = sync.ElapsedSeconds,
                                LoopCount = _loopCount,
                                ForceRestart = sync.ForceRestart
                            };
                            BroadcastToAll(PacketSerializer.SerializeTimeLoopSync(rebroadcast), excludePlayerId: session.PlayerId);
                        }
                        break;
                    }

                    case PacketType.RaftSync:
                    {
                        var raft = PacketSerializer.DeserializeRaftSync(pkt.Payload);
                        if (!string.IsNullOrWhiteSpace(raft.RaftPath))
                        {
                            _raftStates[raft.RaftPath] = raft;
                            BroadcastToAll(PacketSerializer.SerializeRaftSync(raft), excludePlayerId: session.PlayerId);
                        }
                        break;
                    }

                    case PacketType.ItemSocketSync:
                    {
                        var itemSync = PacketSerializer.DeserializeItemSocketSync(pkt.Payload);
                        if (!string.IsNullOrWhiteSpace(itemSync.SocketPath))
                        {
                            lock (_worldLock)
                            {
                                _itemSockets[itemSync.SocketPath] = itemSync;
                            }
                            BroadcastToAll(PacketSerializer.SerializeItemSocketSync(itemSync), excludePlayerId: session.PlayerId);
                        }
                        break;
                    }

                    case PacketType.PassengerSync:
                    {
                        var pax = PacketSerializer.DeserializePassengerSync(pkt.Payload);
                        pax.PassengerPlayerId = session.PlayerId;
                        if (pax.IsPassenger)
                            _passengerStates[session.PlayerId] = pax;
                        else
                            _passengerStates.TryRemove(session.PlayerId, out _);
                        BroadcastToAll(PacketSerializer.SerializePassengerSync(pax), excludePlayerId: session.PlayerId);
                        break;
                    }

                    case PacketType.GhostSync:
                    {
                        var ghost = PacketSerializer.DeserializeGhostSync(pkt.Payload);
                        ghost.OwnerPlayerId = session.PlayerId;
                        if (!string.IsNullOrWhiteSpace(ghost.GhostPath))
                        {
                            _ghostStates[ghost.GhostPath] = ghost;
                            BroadcastToAll(PacketSerializer.SerializeGhostSync(ghost), excludePlayerId: session.PlayerId);
                        }
                        break;
                    }

                    case PacketType.ChatMessage:
                    {
                        var chat = PacketSerializer.DeserializeChatMessage(pkt.Payload);
                        if (!string.IsNullOrWhiteSpace(chat.Text))
                        {
                            var cleanChat = new ChatMessagePacket
                            {
                                PlayerId = session.PlayerId,
                                SenderName = session.PlayerName,
                                Text = chat.Text.Trim()
                            };
                            BroadcastToAll(PacketSerializer.SerializeChatMessage(cleanChat), excludePlayerId: null);
                            Log($"[CHAT] {cleanChat.SenderName}: {cleanChat.Text}");
                        }
                        break;
                    }

                    case PacketType.Ping:
                    {
                        var ping = PacketSerializer.DeserializePingPong(pkt.Payload);
                        session.EnqueueSend(PacketSerializer.SerializePong(ping));
                        break;
                    }

                    case PacketType.Disconnect:
                    {
                        var disc = PacketSerializer.DeserializeDisconnect(pkt.Payload);
                        disconnectReason = string.IsNullOrWhiteSpace(disc.Reason) ? "Disconnected" : disc.Reason;
                        await RemoveSessionAsync(session, disconnectReason);
                        return;
                    }

                    case PacketType.ReadyState:
                    {
                        var ready = PacketSerializer.DeserializeReadyState(pkt.Payload);
                        ready.PlayerId = session.PlayerId;
                        _readyBarrier.UpdatePlayerReady(session, ready.IsReady, ready.SceneName);
                        BroadcastToAll(PacketSerializer.SerializeReadyState(ready), excludePlayerId: session.PlayerId);
                        break;
                    }

                    case PacketType.TimeScaleSync:
                    {
                        var timeScale = PacketSerializer.DeserializeTimeScaleSync(pkt.Payload);
                        BroadcastToAll(PacketSerializer.SerializeTimeScaleSync(timeScale), excludePlayerId: session.PlayerId);
                        break;
                    }

                    case PacketType.WorldHashCheck:
                    {
                        var hashCheck = PacketSerializer.DeserializeWorldHashCheck(pkt.Payload);
                        session.EnqueueSend(PacketSerializer.SerializeWorldHashCheck(new WorldHashCheckPacket
                        {
                            Matches = true,
                            ServerHash = hashCheck.ServerHash
                        }));
                        break;
                    }

                    case PacketType.AuthorityLease:
                    {
                        var lease = PacketSerializer.DeserializeAuthorityLease(pkt.Payload);
                        if (lease.AuthorityPlayerId == session.PlayerId)
                        {
                            _authorityManager.SetDomainAuthority(lease.DomainType, lease.TargetId, lease.AuthorityPlayerId);
                        }
                        break;
                    }

                    case PacketType.ItemCarryState:
                    {
                        var itemCarry = PacketSerializer.DeserializeItemCarryState(pkt.Payload);
                        itemCarry.CarrierPlayerId = session.PlayerId;
                        lock (_worldLock)
                        {
                            if (!string.IsNullOrEmpty(itemCarry.ItemId))
                            {
                                if (itemCarry.CarryMode == ItemCarryMode.Dropped)
                                {
                                    _activeCarriedItems.Remove(itemCarry.ItemId);
                                }
                                else
                                {
                                    _activeCarriedItems[itemCarry.ItemId] = itemCarry;
                                }
                            }
                        }
                        BroadcastToAll(PacketSerializer.SerializeItemCarryState(itemCarry), excludePlayerId: session.PlayerId);
                        break;
                    }

                    case PacketType.ShipDamageState:
                    {
                        var shipDamage = PacketSerializer.DeserializeShipDamageState(pkt.Payload);
                        shipDamage.PlayerId = session.PlayerId;
                        lock (_worldLock)
                        {
                            if (!string.IsNullOrEmpty(shipDamage.ComponentPath))
                            {
                                _shipDamageStates[shipDamage.ComponentPath] = shipDamage;
                            }
                        }
                        BroadcastToAll(PacketSerializer.SerializeShipDamageState(shipDamage), excludePlayerId: session.PlayerId);
                        break;
                    }

                    case PacketType.HazardEvent:
                    {
                        var hazard = PacketSerializer.DeserializeHazardEvent(pkt.Payload);
                        hazard.SourcePlayerId = session.PlayerId;
                        BroadcastToAll(PacketSerializer.SerializeHazardEvent(hazard), excludePlayerId: session.PlayerId);
                        break;
                    }

                    case PacketType.QuantumState:
                    {
                        var quantum = PacketSerializer.DeserializeQuantumState(pkt.Payload);
                        quantum.ObserverPlayerId = session.PlayerId;
                        BroadcastToAll(PacketSerializer.SerializeQuantumState(quantum), excludePlayerId: session.PlayerId);
                        break;
                    }

                    case PacketType.EyePhase:
                    {
                        var eye = PacketSerializer.DeserializeEyePhase(pkt.Payload);
                        eye.PlayerId = session.PlayerId;
                        _playerEyePhases[session.PlayerId] = eye;
                        BroadcastToAll(PacketSerializer.SerializeEyePhase(eye), excludePlayerId: session.PlayerId);
                        Log($"[Eye] Player #{session.PlayerId} phase -> {eye.Phase} (sub={eye.SubPhaseData}, extra='{eye.ExtraData}')");
                        break;
                    }

                    case PacketType.AddonCustomMessage:
                    {
                        var custom = PacketSerializer.DeserializeAddonCustomMessage(pkt.Payload);
                        custom.SenderPlayerId = session.PlayerId;
                        byte[] payloadBytes = PacketSerializer.SerializeAddonCustomMessage(custom);
                        if (custom.TargetPlayerId != 0 && custom.TargetPlayerId != uint.MaxValue && _sessions.TryGetValue(custom.TargetPlayerId, out var target) && target.IsJoined)
                        {
                            target.EnqueueSend(payloadBytes);
                        }
                        else
                        {
                            BroadcastToAll(payloadBytes, excludePlayerId: session.PlayerId);
                        }
                        break;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            disconnectReason = "Server shutting down";
        }
        catch (Exception ex)
        {
            disconnectReason = $"Network error: {ex.Message}";
        }

        await RemoveSessionAsync(session, disconnectReason);
    }

    private async Task ServerTickLoopAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        double lastSyncBroadcast = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(1000, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            // 1. Timeout stale clients
            DateTime now = DateTime.UtcNow;
            foreach (var session in _sessions.Values)
            {
                if ((now - session.LastSeenUtc).TotalMilliseconds > ProtocolConstants.ClientTimeoutMs)
                {
                    _ = RemoveSessionAsync(session, "Timed out");
                }
            }

            // 2. Advance and periodically broadcast loop time if players are connected
            if (_sessions.Values.Any(s => s.IsJoined))
            {
                (float elapsed, int loopCount, bool rolledOver) = GetLoopState();
                if (rolledOver)
                {
                    lastSyncBroadcast = sw.Elapsed.TotalSeconds;
                    foreach (var s in _sessions.Values)
                        s.SetDead(false);
                    BroadcastToAll(PacketSerializer.SerializeTimeLoopSync(new TimeLoopSyncPacket
                    {
                        ElapsedSeconds = 0f,
                        LoopCount = loopCount,
                        ForceRestart = true
                    }), excludePlayerId: null);
                    Log($"Supernova natural loop rollover -> Loop #{loopCount}");
                }
                else if (sw.Elapsed.TotalSeconds - lastSyncBroadcast >= 2.0)
                {
                    lastSyncBroadcast = sw.Elapsed.TotalSeconds;
                    BroadcastToAll(PacketSerializer.SerializeTimeLoopSync(new TimeLoopSyncPacket
                    {
                        ElapsedSeconds = elapsed,
                        LoopCount = loopCount,
                        ForceRestart = false
                    }), excludePlayerId: null);
                }
            }
            else
            {
                lock (_loopLock)
                {
                    _lastTickUtc = DateTime.UtcNow;
                }
            }
        }
    }

    private bool AdvanceLoopLocked()
    {
        bool rolledOver = false;
        DateTime now = DateTime.UtcNow;
        if (_sessions.Values.Any(s => s.IsJoined))
        {
            if (_readyBarrier.IsLoopPaused)
            {
                _lastTickUtc = now;
                return false;
            }

            double dt = (now - _lastTickUtc).TotalSeconds;
            if (dt > 0)
            {
                _loopElapsedSeconds += dt;
                if (_loopElapsedSeconds >= ProtocolConstants.LoopDurationSeconds)
                {
                    _loopElapsedSeconds %= ProtocolConstants.LoopDurationSeconds;
                    _loopCount++;
                    rolledOver = true;
                }
            }
        }
        _lastTickUtc = now;
        return rolledOver;
    }

    private uint? GetHostPlayerId()
    {
        uint? lowest = null;
        foreach (var s in _sessions.Values)
        {
            if (s.IsJoined && (lowest == null || s.PlayerId < lowest.Value))
                lowest = s.PlayerId;
        }
        return lowest;
    }

    private string MakeUniqueName(string rawName)
    {
        string baseName = string.IsNullOrWhiteSpace(rawName) ? "Hatchling" : rawName.Trim();
        if (baseName.Length > ProtocolConstants.MaxNameLength - 5)
            baseName = baseName.Substring(0, ProtocolConstants.MaxNameLength - 5);

        string candidate = baseName;
        int suffix = 2;
        while (_sessions.Values.Any(s => s.IsJoined && string.Equals(s.PlayerName, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{baseName} ({suffix++})";
        }
        return candidate;
    }

    private void BroadcastToAll(byte[] framedPacket, uint? excludePlayerId)
    {
        foreach (var kv in _sessions)
        {
            if (!kv.Value.IsJoined)
                continue;
            if (excludePlayerId.HasValue && kv.Key == excludePlayerId.Value)
                continue;

            kv.Value.EnqueueSend(framedPacket);
        }
    }

    private async Task RemoveSessionAsync(ClientSession session, string reason)
    {
        if (!_sessions.TryRemove(session.PlayerId, out _))
            return;

        _activeProbes.TryRemove(session.PlayerId, out _);
        _playerEyePhases.TryRemove(session.PlayerId, out _);
        if (_passengerStates.TryRemove(session.PlayerId, out var removedSelf) && removedSelf.IsPassenger)
        {
            removedSelf.IsPassenger = false;
            BroadcastToAll(PacketSerializer.SerializePassengerSync(removedSelf), excludePlayerId: session.PlayerId);
        }
        foreach (var kv in _passengerStates.ToArray())
        {
            if (kv.Value.HostShipPlayerId == session.PlayerId && _passengerStates.TryRemove(kv.Key, out var evicted))
            {
                evicted.IsPassenger = false;
                BroadcastToAll(PacketSerializer.SerializePassengerSync(evicted), excludePlayerId: session.PlayerId);
            }
        }

        lock (_worldLock)
        {
            var droppedRecoveries = new List<ItemCarryStatePacket>();
            foreach (var kvp in _activeCarriedItems.ToArray())
            {
                if (kvp.Value.CarrierPlayerId == session.PlayerId)
                {
                    _activeCarriedItems.Remove(kvp.Key);
                    // Broadcast recovery: Item is dropped back safely
                    droppedRecoveries.Add(new ItemCarryStatePacket
                    {
                        ItemId = kvp.Value.ItemId,
                        CarrierPlayerId = 0,
                        CarryMode = ItemCarryMode.Dropped,
                        RefBodyId = kvp.Value.RefBodyId,
                        LocalPosition = kvp.Value.LocalPosition,
                        LocalRotation = kvp.Value.LocalRotation,
                        SocketPath = string.Empty
                    });
                }
            }
            foreach (var recovery in droppedRecoveries)
            {
                BroadcastToAll(PacketSerializer.SerializeItemCarryState(recovery), excludePlayerId: session.PlayerId);
            }
        }

        if (session.IsJoined)
        {
            Log($"Player #{session.PlayerId} '{session.PlayerName}' left ({reason})");
            BroadcastToAll(PacketSerializer.SerializePlayerLeft(new PlayerLeftPacket
            {
                PlayerId = session.PlayerId,
                Reason = reason
            }), excludePlayerId: session.PlayerId);
            _authorityManager.UpdateAuthorities();
            _readyBarrier.CheckParticipantLeft();
            CheckAllPlayersDeadAndReset();
        }

        await session.DisposeAsync();
    }

    public static void Log(string msg)
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {msg}");
    }
}
