using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using OWDirectMP.Shared;

namespace OWDirectMP.TestBot
{
    internal static class Program
    {
        private enum BotMode { Follow, Patrol, Orbit, Stay }

        private static readonly object _sendLock = new object();
        private static uint _localId;
        private static uint _targetPlayerId;
        private static int _targetRefBodyId = 2; // Timber Hearth default
        private static NetVec3 _playerPos = new NetVec3(0f, 190f, 0f);
        private static NetVec3 _playerVel = new NetVec3(0f, 0f, 0f);
        private static NetQuat _playerRot = NetQuat.Identity;
        private static NetVec3 _targetPos = new NetVec3(0f, 190f, 0f);
        private static NetVec3 _botPos = new NetVec3(0f, 190f, 0f);
        private static NetQuat _targetRot = NetQuat.Identity;
        private static bool _hasTargetPlayer;
        private static bool _playerWearingSuit;
        private static bool? _suitOverride;
        private static bool _playerOnRaft;
        private static NetVec3 _playerRaftLocalPos = new NetVec3(0f, 1.0f, 0f);
        private static NetVec3 _botRaftLocalPos = new NetVec3(0.85f, 1.0f, -0.35f);
        private static bool _manualShipAttach;
        private static bool _isAttachedToShip;
        private static bool _flashlightOn = true;
        private static bool _jetpackOn;
        private static bool _probeLaunched;
        private static BotMode _mode = BotMode.Follow;
        private static float _jumpVelY;
        private static float _jumpHeight;

        public static async Task<int> Main(string[] args)
        {
            string host = args.Length > 0 ? args[0] : "51.255.167.150";
            int port = args.Length > 1 && int.TryParse(args[1], out int p) ? p : ProtocolConstants.DefaultPort;
            string name = args.Length > 2 ? args[2] : "AntigravityBot";

            Console.WriteLine($"[TestBot] Connecting to {host}:{port} as '{name}'...");
            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

            using var tcp = new TcpClient { NoDelay = true };
            await tcp.ConnectAsync(host, port, cts.Token);
            using var stream = tcp.GetStream();
            Console.WriteLine("[TestBot] TCP connected. Sending JoinRequest...");

            byte[] joinBytes = PacketSerializer.SerializeJoinRequest(new JoinRequestPacket
            {
                ProtocolVersion = ProtocolConstants.ProtocolVersion,
                ModVersion = ProtocolConstants.ModVersion,
                PlayerName = name
            });
            await stream.WriteAsync(joinBytes, 0, joinBytes.Length, cts.Token);

            // Reader loop
            var readTask = Task.Run(async () =>
            {
                try
                {
                    while (!cts.IsCancellationRequested)
                    {
                        var frame = await PacketSerializer.ReadFrameAsync(stream, cts.Token);
                        if (frame == null)
                        {
                            Console.WriteLine("[TestBot] Server closed connection.");
                            cts.Cancel();
                            break;
                        }

                        var f = frame.Value;
                        switch (f.Type)
                        {
                            case PacketType.JoinResponse:
                                var jr = PacketSerializer.DeserializeJoinResponse(f.Payload);
                                _localId = jr.AssignedPlayerId;
                                Console.WriteLine($"[TestBot] Joined! Accepted={jr.Accepted}, PlayerId=#{_localId}, ExistingPlayers={jr.ExistingPlayers?.Count ?? 0}");
                                if (!jr.Accepted)
                                {
                                    Console.WriteLine($"[TestBot] Rejected: {jr.RejectReason}");
                                    cts.Cancel();
                                }
                                else
                                {
                                    SendChat(stream, "Salam! AntigravityBot connected and ready to test.");
                                }
                                break;

                            case PacketType.PlayerJoined:
                                var pj = PacketSerializer.DeserializePlayerJoined(f.Payload);
                                Console.WriteLine($"[TestBot] Player joined: #{pj.PlayerId} {pj.PlayerName}");
                                break;

                            case PacketType.PlayerLeft:
                                var pl = PacketSerializer.DeserializePlayerLeft(f.Payload);
                                Console.WriteLine($"[TestBot] Player left: #{pl.PlayerId} ({pl.Reason})");
                                break;

                            case PacketType.PlayerState:
                                var ps = PacketSerializer.DeserializePlayerState(f.Payload);
                                if (ps.PlayerId != _localId)
                                {
                                    _targetPlayerId = ps.PlayerId;
                                    _playerWearingSuit = (ps.Flags & PlayerStateFlags.WearingSuit) != 0;
                                    bool targetInShip = (ps.Flags & (PlayerStateFlags.InShip | PlayerStateFlags.AtFlightConsole)) != 0;
                                    bool targetOnRaft = !targetInShip && (ps.Flags & PlayerStateFlags.OnRaft) != 0;
                                    _playerOnRaft = targetOnRaft;

                                    if (_mode != BotMode.Stay || !_hasTargetPlayer || _targetRefBodyId == 0)
                                    {
                                        _targetRefBodyId = ps.RefBodyId;
                                        _playerPos = ps.Position;
                                        _playerVel = (targetOnRaft || targetInShip) ? new NetVec3(0f, 0f, 0f) : ps.Velocity;
                                        _playerRot = ps.Rotation;
                                        _targetRot = ps.Rotation;
                                    }
                                    if (targetOnRaft)
                                        _playerRaftLocalPos = ps.Velocity;

                                    if (_mode == BotMode.Follow || _isAttachedToShip)
                                    {
                                        GetSurfaceBasis(ps.Rotation, out var right, out var up, out var forward);
                                        _targetPos = targetInShip
                                            ? OffsetPos(ps.Position, right, 0.45f, up, 0f, forward, -1.15f)
                                            : OffsetPos(ps.Position, right, 1.15f, up, 0f, forward, -0.35f);
                                    }

                                    if (targetInShip && !_isAttachedToShip)
                                    {
                                        _isAttachedToShip = true;
                                        SendRaw(stream, PacketSerializer.SerializePassengerSync(new PassengerSyncPacket
                                        {
                                            PassengerPlayerId = _localId,
                                            HostShipPlayerId = _targetPlayerId,
                                            IsPassenger = true,
                                            LocalSeatPos = new NetVec3(0.45f, 0.85f, -1.15f)
                                        }));
                                        Console.WriteLine($"[TestBot] Target #{_targetPlayerId} entered ship -> attached to ship floor!");
                                    }
                                    else if (!targetInShip && _isAttachedToShip && !_manualShipAttach)
                                    {
                                        _isAttachedToShip = false;
                                        SendRaw(stream, PacketSerializer.SerializePassengerSync(new PassengerSyncPacket
                                        {
                                            PassengerPlayerId = _localId,
                                            HostShipPlayerId = 0,
                                            IsPassenger = false
                                        }));
                                        Console.WriteLine($"[TestBot] Target #{_targetPlayerId} exited ship -> unbuckled!");
                                    }

                                    if (!_hasTargetPlayer)
                                    {
                                        _hasTargetPlayer = true;
                                        _botPos = _targetPos;
                                        Console.WriteLine($"[TestBot] Locked onto player #{ps.PlayerId} at RefBody={ps.RefBodyId} ({ps.Position.X:F1}, {ps.Position.Y:F1}, {ps.Position.Z:F1})");
                                    }
                                }
                                break;

                            case PacketType.ChatMessage:
                                var chat = PacketSerializer.DeserializeChatMessage(f.Payload);
                                Console.WriteLine($"[Chat] {chat.SenderName}: {chat.Text}");
                                if (chat.PlayerId != _localId)
                                {
                                    HandleChatCommand(stream, chat.Text);
                                }
                                break;

                            case PacketType.Ping:
                                var ping = PacketSerializer.DeserializePingPong(f.Payload);
                                byte[] pong = PacketSerializer.SerializePong(ping);
                                SendRaw(stream, pong);
                                break;
                        }
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Console.WriteLine($"[TestBot] Read error: {ex.Message}");
                    cts.Cancel();
                }
            }, cts.Token);

            // 20Hz autonomous movement & state sender loop
            double phase = 0;
            const float dt = 0.05f;
            while (!cts.IsCancellationRequested)
            {
                if (_localId != 0)
                {
                    phase += dt;

                    GetSurfaceBasis(_targetRot, out var right, out var up, out var forward);

                    NetVec3 desiredPos = _targetPos;
                    if (!_isAttachedToShip)
                    {
                        if (_mode == BotMode.Patrol)
                        {
                            float ox = (float)Math.Cos(phase * 0.8) * 3.5f;
                            float oz = (float)Math.Sin(phase * 0.8) * 3.5f;
                            desiredPos = OffsetPos(_playerPos, right, ox, up, 0.25f, forward, oz);
                        }
                        else if (_mode == BotMode.Orbit)
                        {
                            float ox = (float)Math.Cos(phase * 1.6) * 3.8f;
                            float oz = (float)Math.Sin(phase * 1.6) * 3.8f;
                            float oy = 1.8f + (float)Math.Sin(phase * 2.0) * 0.4f;
                            desiredPos = OffsetPos(_playerPos, right, ox, up, oy, forward, oz);
                        }
                    }

                    // Decompose delta into surface normal & tangent components to prevent cutting under curved planets
                    float dx = desiredPos.X - _botPos.X;
                    float dy = desiredPos.Y - _botPos.Y;
                    float dz = desiredPos.Z - _botPos.Z;
                    float distSq = dx * dx + dy * dy + dz * dz;

                    NetVec3 vel;
                    if (_isAttachedToShip || distSq > 2500f)
                    {
                        _botPos = desiredPos;
                        vel = new NetVec3(0f, 0f, 0f);
                    }
                    else
                    {
                        var delta = new NetVec3(dx, dy, dz);
                        float normalDelta = Dot(delta, up);

                        // In ground-following modes, snap upward along surface normal immediately so curved ground is never clipped
                        if (!_isAttachedToShip && (_mode == BotMode.Follow || _mode == BotMode.Patrol))
                        {
                            if (normalDelta > 0f)
                            {
                                _botPos = OffsetPos(_botPos, right, 0f, up, normalDelta, forward, 0f);
                                normalDelta = 0f;
                            }
                            else if (normalDelta < 0f)
                            {
                                float stepN = normalDelta * Math.Min(1f, dt * 12f);
                                _botPos = OffsetPos(_botPos, right, 0f, up, stepN, forward, 0f);
                                normalDelta -= stepN;
                            }
                        }

                        var tangentDelta = new NetVec3(
                            delta.X - up.X * normalDelta,
                            delta.Y - up.Y * normalDelta,
                            delta.Z - up.Z * normalDelta);
                        float tanDistSq = tangentDelta.X * tangentDelta.X + tangentDelta.Y * tangentDelta.Y + tangentDelta.Z * tangentDelta.Z;
                        float moveDistSq = (_mode == BotMode.Orbit) ? distSq : tanDistSq;
                        NetVec3 moveVec = (_mode == BotMode.Orbit) ? delta : tangentDelta;

                        float dist = (float)Math.Sqrt(moveDistSq);
                        float speed = _mode == BotMode.Orbit
                            ? 6.5f
                            : Math.Min(14f, Math.Max(2.2f, dist * 4.5f));
                        if (dist > 0.02f)
                        {
                            float step = Math.Min(dist, speed * dt);
                            float actualSpeed = dist > 0.08f ? (step / dt) : 0f;
                            vel = new NetVec3((moveVec.X / dist) * actualSpeed, (moveVec.Y / dist) * actualSpeed, (moveVec.Z / dist) * actualSpeed);
                            _botPos = new NetVec3(
                                _botPos.X + (moveVec.X / dist) * step,
                                _botPos.Y + (moveVec.Y / dist) * step,
                                _botPos.Z + (moveVec.Z / dist) * step);
                        }
                        else
                        {
                            vel = new NetVec3(0f, 0f, 0f);
                        }
                    }

                    // Apply simple jump arc along true surface up normal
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

                    bool wearingSuit = _suitOverride ?? (_playerWearingSuit || _jetpackOn || _mode == BotMode.Orbit);
                    var flags = wearingSuit ? PlayerStateFlags.WearingSuit : PlayerStateFlags.None;
                    if (_flashlightOn) flags |= PlayerStateFlags.FlashlightOn;
                    if (wearingSuit && (_jetpackOn || (!_isAttachedToShip && !_playerOnRaft && (_mode == BotMode.Orbit || distSq > 25f))))
                        flags |= PlayerStateFlags.JetpackOn;
                    if (_isAttachedToShip)
                    {
                        flags |= PlayerStateFlags.InShip;
                        vel = new NetVec3(0.45f, 0.85f, -1.15f);
                    }
                    else if (_playerOnRaft && _mode != BotMode.Stay)
                    {
                        flags |= PlayerStateFlags.OnRaft;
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
                        vel = _botRaftLocalPos;
                    }

                    NetVec3 sentPos = _jumpHeight > 0f
                        ? OffsetPos(_botPos, right, 0f, up, _jumpHeight, forward, 0f)
                        : _botPos;

                    byte[] pkt = PacketSerializer.SerializePlayerState(new PlayerStatePacket
                    {
                        PlayerId = _localId,
                        RefBodyId = _targetRefBodyId,
                        Position = sentPos,
                        Rotation = _targetRot,
                        Velocity = vel,
                        Flags = flags
                    });
                    SendRaw(stream, pkt);

                    if (_probeLaunched)
                    {
                        var probePos = OffsetPos(_botPos,
                            right, (float)Math.Cos(phase * 2.2) * 3.2f,
                            up, 3.0f,
                            forward, (float)Math.Sin(phase * 2.2) * 3.2f);
                        SendRaw(stream, PacketSerializer.SerializeProbeState(new ProbeStatePacket
                        {
                            PlayerId = _localId,
                            IsLaunched = true,
                            IsAnchored = false,
                            RefBodyId = _targetRefBodyId,
                            Position = probePos,
                            Rotation = NetQuat.Identity
                        }));
                    }
                }

                try { await Task.Delay(50, cts.Token); }
                catch (OperationCanceledException) { break; }
            }

            await readTask;
            return 0;
        }

        private static void HandleChatCommand(NetworkStream stream, string rawText)
        {
            string cmd = (rawText ?? string.Empty).Trim().ToLowerInvariant();
            if (cmd.Contains("flashlight off") || cmd.Contains("flashhlight") && cmd.Contains("off") || cmd.Contains("light off") || cmd.Contains("turn off"))
            {
                _flashlightOn = false;
                SendChat(stream, "Flashlight turned OFF.");
            }
            else if (cmd.Contains("flashlight on") || cmd.Contains("light on") || cmd.Contains("turn on"))
            {
                _flashlightOn = true;
                SendChat(stream, "Flashlight turned ON.");
            }
            else if (cmd.Contains("jetpack on"))
            {
                _jetpackOn = true;
                SendChat(stream, "Jetpack flames ON.");
            }
            else if (cmd.Contains("jetpack off"))
            {
                _jetpackOn = false;
                SendChat(stream, "Jetpack flames OFF.");
            }
            else if (cmd.Contains("suit on"))
            {
                _suitOverride = true;
                SendChat(stream, "Spacesuit ON.");
            }
            else if (cmd.Contains("suit off"))
            {
                _suitOverride = false;
                SendChat(stream, "Spacesuit OFF.");
            }
            else if (cmd.Contains("suit auto"))
            {
                _suitOverride = null;
                SendChat(stream, "Spacesuit synced with you (AUTO).");
            }
            else if (cmd.Contains("attach") || cmd.Contains("buckle"))
            {
                _manualShipAttach = true;
                _isAttachedToShip = true;
                SendRaw(stream, PacketSerializer.SerializePassengerSync(new PassengerSyncPacket
                {
                    PassengerPlayerId = _localId,
                    HostShipPlayerId = _targetPlayerId,
                    IsPassenger = true,
                    LocalSeatPos = new NetVec3(0.45f, 0.85f, -1.15f)
                }));
                SendChat(stream, "Attached to ship floor.");
            }
            else if (cmd.Contains("detach") || cmd.Contains("unbuckle"))
            {
                _manualShipAttach = false;
                _isAttachedToShip = false;
                SendRaw(stream, PacketSerializer.SerializePassengerSync(new PassengerSyncPacket
                {
                    PassengerPlayerId = _localId,
                    HostShipPlayerId = 0,
                    IsPassenger = false
                }));
                SendChat(stream, "Detached from ship.");
            }
            else if (cmd.Contains("stay") || cmd.Contains("stop"))
            {
                _mode = BotMode.Stay;
                SendChat(stream, "Staying at current position.");
            }
            else if (cmd.Contains("come") || cmd.Contains("tp") || cmd.Contains("follow"))
            {
                _mode = BotMode.Follow;
                if (!_isAttachedToShip || cmd.Contains("come") || cmd.Contains("tp"))
                    _manualShipAttach = false;
                if (cmd.Contains("come") || cmd.Contains("tp"))
                {
                    _botPos = _targetPos;
                }
                SendChat(stream, "Following you!");
            }
            else if (cmd.Contains("where"))
            {
                SendChat(stream, $"Bot at RefBody={_targetRefBodyId}, Pos=({_botPos.X:F1}, {_botPos.Y:F1}, {_botPos.Z:F1}), Mode={_mode}");
            }
            else if (cmd.Contains("patrol") || cmd.Contains("explore") || cmd.Contains("wander"))
            {
                _mode = BotMode.Patrol;
                SendChat(stream, "Patrolling around this area!");
            }
            else if (cmd.Contains("orbit") || cmd.Contains("circle"))
            {
                _mode = BotMode.Orbit;
                SendChat(stream, "Orbiting around you with jetpack!");
            }
            else if (cmd.Contains("jump"))
            {
                _jumpVelY = 6.5f;
                SendChat(stream, "Jumping!");
            }
            else if (cmd.Contains("probe on") || cmd.Contains("launch probe"))
            {
                _probeLaunched = true;
                SendChat(stream, "Launched Little Scout probe!");
            }
            else if (cmd.Contains("probe off") || cmd.Contains("recall probe"))
            {
                _probeLaunched = false;
                SendRaw(stream, PacketSerializer.SerializeProbeState(new ProbeStatePacket
                {
                    PlayerId = _localId,
                    IsLaunched = false
                }));
                SendChat(stream, "Recalled Little Scout probe.");
            }
            else if (cmd.Contains("oxygen") || cmd.Contains("o2") || cmd.Contains("fuel") || cmd.Contains("aid") || cmd.Contains("heal") || cmd.Contains("refill") || cmd.Contains("medkit"))
            {
                if (_targetPlayerId != 0)
                {
                    SendRaw(stream, PacketSerializer.SerializePlayerAction(new PlayerActionPacket
                    {
                        SourcePlayerId = _localId,
                        TargetPlayerId = _targetPlayerId,
                        ActionType = PlayerActionType.ShareAid,
                        Message = "AntigravityBot"
                    }));
                    SendChat(stream, "Refilled your O2, Fuel & Health!");
                }
                else
                {
                    SendChat(stream, "No target player found yet.");
                }
            }
            else if (cmd.Contains("help"))
            {
                SendChat(stream, "Commands: light on/off, jetpack on/off, attach, detach, stay, follow, o2/fuel/heal");
            }
            else
            {
                SendChat(stream, $"Heard: '{rawText}' (type 'help' for commands)");
            }
        }

        private static void SendChat(NetworkStream stream, string text)
        {
            byte[] bytes = PacketSerializer.SerializeChatMessage(new ChatMessagePacket
            {
                PlayerId = _localId,
                SenderName = "AntigravityBot",
                Text = text
            });
            SendRaw(stream, bytes);
        }

        private static void SendRaw(NetworkStream stream, byte[] bytes)
        {
            lock (_sendLock)
            {
                stream.Write(bytes, 0, bytes.Length);
            }
        }

        private static void GetSurfaceBasis(NetQuat q, out NetVec3 right, out NetVec3 up, out NetVec3 forward)
        {
            right = RotateVector(q, 1f, 0f, 0f);
            up = RotateVector(q, 0f, 1f, 0f);
            forward = RotateVector(q, 0f, 0f, 1f);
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
