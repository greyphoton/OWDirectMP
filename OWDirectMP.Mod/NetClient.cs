using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using OWDirectMP.Shared;

namespace OWDirectMP.Mod
{
    public enum NetEventType
    {
        ConnectedTcp,
        JoinResponse,
        PlayerJoined,
        PlayerLeft,
        PlayerState,
        ShipState,
        TimeLoopSync,
        ChatMessage,
        Pong,
        Disconnected,
        ShipLogFactRevealed,
        WorldObjectState,
        WorldStateSnapshot,
        ProbeState,
        PlayerAction,
        RaftSync,
        ItemSocketSync,
        PassengerSync,
        GhostSync,
        ReadyState,
        TimeScaleSync,
        WorldHashCheck,
        AuthorityLease,
        ItemCarryState,
        ShipDamageState,
        HazardEvent,
        QuantumState,
        EyePhase,
        AddonCustomMessage
    }

    public sealed class NetEvent
    {
        public NetEventType Type { get; set; }
        public object? Payload { get; set; }
        public string? Text { get; set; }
    }

    public sealed class NetClient : IDisposable
    {
        private readonly ConcurrentQueue<NetEvent> _incoming = new ConcurrentQueue<NetEvent>();
        private readonly ConcurrentQueue<byte[]> _outgoing = new ConcurrentQueue<byte[]>();
        private readonly AutoResetEvent _sendSignal = new AutoResetEvent(false);

        private TcpClient? _tcp;
        private NetworkStream? _stream;
        private Thread? _workerThread;
        private Thread? _sendThread;
        private volatile bool _running;
        private volatile bool _joined;
        private long _lastPingSentMs;
        private int _pingMs;

        public bool IsConnected => _running && _tcp != null && _tcp.Connected;
        public bool IsJoined => IsConnected && _joined;
        public uint LocalPlayerId { get; private set; }
        public int PingMs => _pingMs;
        public string TargetEndpoint { get; private set; } = string.Empty;

        public void Connect(string ip, int port, string playerName)
        {
            Disconnect("Reconnecting");

            TargetEndpoint = $"{ip}:{port}";
            _running = true;
            _joined = false;
            LocalPlayerId = 0;

            // Drain stale queues
            while (_incoming.TryDequeue(out _)) { }
            while (_outgoing.TryDequeue(out _)) { }

            _workerThread = new Thread(() => RunClientLoop(ip, port, playerName))
            {
                IsBackground = true,
                Name = "OWDirectMP_Recv"
            };
            _workerThread.Start();
        }

        public void Disconnect(string reason = "Client disconnected")
        {
            bool wasRunning = _running;
            _running = false;
            _joined = false;

            if (wasRunning && _stream != null)
            {
                try
                {
                    byte[] pkt = PacketSerializer.SerializeDisconnect(new DisconnectPacket { Reason = reason });
                    _stream.Write(pkt, 0, pkt.Length);
                    _stream.Flush();
                }
                catch { }
            }

            _sendSignal.Set();

            try { _tcp?.Close(); } catch { }
            _tcp = null;
            _stream = null;
        }

        public void Send(byte[] framedPacket)
        {
            if (!_running)
                return;

            // Prevent unbounded growth if socket stalls
            if (_outgoing.Count > 512)
            {
                _outgoing.TryDequeue(out _);
            }
            _outgoing.Enqueue(framedPacket);
            _sendSignal.Set();
        }

        public void SendPingIfDue(long nowMs)
        {
            if (!IsJoined)
                return;

            long last = Interlocked.Read(ref _lastPingSentMs);
            if (nowMs - last >= ProtocolConstants.HeartbeatIntervalMs)
            {
                Interlocked.Exchange(ref _lastPingSentMs, nowMs);
                Send(PacketSerializer.SerializePing(new PingPongPacket { TimestampMs = nowMs }));
            }
        }

        public bool TryDequeueEvent(out NetEvent ev) => _incoming.TryDequeue(out ev);

        private void RunClientLoop(string ip, int port, string playerName)
        {
            string disconnectReason = "Disconnected";
            try
            {
                _tcp = new TcpClient { NoDelay = true };
                try
                {
                    _tcp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
                }
                catch { }
                IAsyncResult ar = _tcp.BeginConnect(ip, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException($"Connection timed out ({ip}:{port})");
                }
                _tcp.EndConnect(ar);
                _stream = _tcp.GetStream();
                Interlocked.Exchange(ref _lastPingSentMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

                _incoming.Enqueue(new NetEvent { Type = NetEventType.ConnectedTcp });

                _sendThread = new Thread(RunSendLoop)
                {
                    IsBackground = true,
                    Name = "OWDirectMP_Send"
                };
                _sendThread.Start();

                // Immediately send JoinRequest
                Send(PacketSerializer.SerializeJoinRequest(new JoinRequestPacket
                {
                    ProtocolVersion = ProtocolConstants.ProtocolVersion,
                    ModVersion = ProtocolConstants.ModVersion,
                    PlayerName = playerName,
                    IsHeadlessBot = false,
                    WorldHash = string.Empty
                }));

                while (_running && _stream != null)
                {
                    FramedPacket? frame = PacketSerializer.ReadFrameSync(_stream);
                    if (frame == null)
                    {
                        disconnectReason = "Server closed connection";
                        break;
                    }

                    HandleFrame(frame.Value);
                }
            }
            catch (IOException ex)
            {
                disconnectReason = $"Connection lost: {ex.Message}";
            }
            catch (SocketException ex)
            {
                disconnectReason = $"Socket error: {ex.Message}";
            }
            catch (Exception ex)
            {
                disconnectReason = ex.Message;
            }
            finally
            {
                _running = false;
                _joined = false;
                _sendSignal.Set();
                try { _tcp?.Close(); } catch { }
                _tcp = null;
                _stream = null;

                _incoming.Enqueue(new NetEvent
                {
                    Type = NetEventType.Disconnected,
                    Text = disconnectReason
                });
            }
        }

        private void RunSendLoop()
        {
            try
            {
                while (_running)
                {
                    if (_joined && _running)
                    {
                        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        long last = Interlocked.Read(ref _lastPingSentMs);
                        if (nowMs - last >= ProtocolConstants.HeartbeatIntervalMs)
                        {
                            Interlocked.Exchange(ref _lastPingSentMs, nowMs);
                            byte[] pingFrame = PacketSerializer.SerializePing(new PingPongPacket { TimestampMs = nowMs });
                            _outgoing.Enqueue(pingFrame);
                        }
                    }

                    while (_outgoing.TryDequeue(out byte[] data))
                    {
                        NetworkStream? s = _stream;
                        if (s == null || !_running)
                            return;
                        s.Write(data, 0, data.Length);
                    }

                    _sendSignal.WaitOne(250);
                }
            }
            catch
            {
                // Recv loop handles disconnect reporting.
            }
        }

        private void HandleFrame(FramedPacket frame)
        {
            switch (frame.Type)
            {
                case PacketType.JoinResponse:
                {
                    var resp = PacketSerializer.DeserializeJoinResponse(frame.Payload);
                    if (resp.Accepted)
                    {
                        LocalPlayerId = resp.AssignedPlayerId;
                        _joined = true;
                    }
                    _incoming.Enqueue(new NetEvent { Type = NetEventType.JoinResponse, Payload = resp });
                    break;
                }

                case PacketType.PlayerJoined:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.PlayerJoined,
                        Payload = PacketSerializer.DeserializePlayerJoined(frame.Payload)
                    });
                    break;

                case PacketType.PlayerLeft:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.PlayerLeft,
                        Payload = PacketSerializer.DeserializePlayerLeft(frame.Payload)
                    });
                    break;

                case PacketType.PlayerState:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.PlayerState,
                        Payload = PacketSerializer.DeserializePlayerState(frame.Payload)
                    });
                    break;

                case PacketType.ShipState:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.ShipState,
                        Payload = PacketSerializer.DeserializeShipState(frame.Payload)
                    });
                    break;

                case PacketType.TimeLoopSync:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.TimeLoopSync,
                        Payload = PacketSerializer.DeserializeTimeLoopSync(frame.Payload)
                    });
                    break;

                case PacketType.ChatMessage:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.ChatMessage,
                        Payload = PacketSerializer.DeserializeChatMessage(frame.Payload)
                    });
                    break;

                case PacketType.ShipLogFactRevealed:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.ShipLogFactRevealed,
                        Payload = PacketSerializer.DeserializeShipLogFactRevealed(frame.Payload)
                    });
                    break;

                case PacketType.WorldObjectState:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.WorldObjectState,
                        Payload = PacketSerializer.DeserializeWorldObjectState(frame.Payload)
                    });
                    break;

                case PacketType.WorldStateSnapshot:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.WorldStateSnapshot,
                        Payload = PacketSerializer.DeserializeWorldStateSnapshot(frame.Payload)
                    });
                    break;

                case PacketType.ProbeState:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.ProbeState,
                        Payload = PacketSerializer.DeserializeProbeState(frame.Payload)
                    });
                    break;

                case PacketType.PlayerAction:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.PlayerAction,
                        Payload = PacketSerializer.DeserializePlayerAction(frame.Payload)
                    });
                    break;

                case PacketType.RaftSync:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.RaftSync,
                        Payload = PacketSerializer.DeserializeRaftSync(frame.Payload)
                    });
                    break;

                case PacketType.ItemSocketSync:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.ItemSocketSync,
                        Payload = PacketSerializer.DeserializeItemSocketSync(frame.Payload)
                    });
                    break;

                case PacketType.PassengerSync:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.PassengerSync,
                        Payload = PacketSerializer.DeserializePassengerSync(frame.Payload)
                    });
                    break;

                case PacketType.GhostSync:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.GhostSync,
                        Payload = PacketSerializer.DeserializeGhostSync(frame.Payload)
                    });
                    break;

                case PacketType.ReadyState:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.ReadyState,
                        Payload = PacketSerializer.DeserializeReadyState(frame.Payload)
                    });
                    break;

                case PacketType.TimeScaleSync:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.TimeScaleSync,
                        Payload = PacketSerializer.DeserializeTimeScaleSync(frame.Payload)
                    });
                    break;

                case PacketType.WorldHashCheck:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.WorldHashCheck,
                        Payload = PacketSerializer.DeserializeWorldHashCheck(frame.Payload)
                    });
                    break;

                case PacketType.AuthorityLease:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.AuthorityLease,
                        Payload = PacketSerializer.DeserializeAuthorityLease(frame.Payload)
                    });
                    break;

                case PacketType.ItemCarryState:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.ItemCarryState,
                        Payload = PacketSerializer.DeserializeItemCarryState(frame.Payload)
                    });
                    break;

                case PacketType.ShipDamageState:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.ShipDamageState,
                        Payload = PacketSerializer.DeserializeShipDamageState(frame.Payload)
                    });
                    break;

                case PacketType.HazardEvent:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.HazardEvent,
                        Payload = PacketSerializer.DeserializeHazardEvent(frame.Payload)
                    });
                    break;

                case PacketType.QuantumState:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.QuantumState,
                        Payload = PacketSerializer.DeserializeQuantumState(frame.Payload)
                    });
                    break;

                case PacketType.EyePhase:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.EyePhase,
                        Payload = PacketSerializer.DeserializeEyePhase(frame.Payload)
                    });
                    break;

                case PacketType.AddonCustomMessage:
                    _incoming.Enqueue(new NetEvent
                    {
                        Type = NetEventType.AddonCustomMessage,
                        Payload = PacketSerializer.DeserializeAddonCustomMessage(frame.Payload)
                    });
                    break;

                case PacketType.Pong:
                {
                    var pong = PacketSerializer.DeserializePingPong(frame.Payload);
                    long rtt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - pong.TimestampMs;
                    if (rtt >= 0 && rtt < 60000)
                        _pingMs = (int)rtt;
                    _incoming.Enqueue(new NetEvent { Type = NetEventType.Pong, Payload = pong });
                    break;
                }
            }
        }

        public void Dispose()
        {
            Disconnect("Mod unloaded");
            _sendSignal.Dispose();
        }
    }
}
