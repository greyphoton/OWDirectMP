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
        private static NetVec3 _targetPos = new NetVec3(0f, 190f, 0f);
        private static NetVec3 _botPos = new NetVec3(0f, 190f, 0f);
        private static NetQuat _targetRot = NetQuat.Identity;
        private static bool _hasTargetPlayer;
        private static bool _isAttachedToShip;
        private static bool _flashlightOn = true;
        private static bool _jetpackOn;
        private static bool _probeLaunched;
        private static BotMode _mode = BotMode.Follow;
        private static float _jumpVelY;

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
                                    if (_mode != BotMode.Stay || _targetRefBodyId == 0)
                                    {
                                        _targetRefBodyId = ps.RefBodyId;
                                    }
                                    bool targetInShip = (ps.Flags & PlayerStateFlags.InShip) != 0;
                                    if (_mode == BotMode.Follow || _isAttachedToShip)
                                    {
                                        _targetPos = targetInShip
                                            ? new NetVec3(ps.Position.X + 0.6f, ps.Position.Y, ps.Position.Z - 0.6f)
                                            : new NetVec3(ps.Position.X + 2.5f, ps.Position.Y, ps.Position.Z);
                                        _targetRot = ps.Rotation;
                                    }
                                    else if (_mode == BotMode.Orbit)
                                    {
                                        _targetPos = ps.Position;
                                    }

                                    if (targetInShip && !_isAttachedToShip)
                                    {
                                        _isAttachedToShip = true;
                                        SendRaw(stream, PacketSerializer.SerializePassengerSync(new PassengerSyncPacket
                                        {
                                            PassengerPlayerId = _localId,
                                            HostShipPlayerId = _targetPlayerId,
                                            IsPassenger = true,
                                            LocalSeatPos = new NetVec3(0f, 0.85f, -1.25f)
                                        }));
                                        Console.WriteLine($"[TestBot] Target #{_targetPlayerId} entered ship -> attached to ship floor!");
                                    }
                                    else if (!targetInShip && _isAttachedToShip)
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

                    NetVec3 desiredPos = _targetPos;
                    if (!_isAttachedToShip)
                    {
                        if (_mode == BotMode.Patrol)
                        {
                            desiredPos = new NetVec3(
                                _targetPos.X + (float)Math.Cos(phase * 0.8) * 6f,
                                _targetPos.Y,
                                _targetPos.Z + (float)Math.Sin(phase * 0.8) * 6f);
                        }
                        else if (_mode == BotMode.Orbit)
                        {
                            desiredPos = new NetVec3(
                                _targetPos.X + (float)Math.Cos(phase * 1.6) * 4f,
                                _targetPos.Y + 1.2f + (float)Math.Sin(phase * 2.0) * 0.6f,
                                _targetPos.Z + (float)Math.Sin(phase * 1.6) * 4f);
                        }
                    }

                    // Smoothly move _botPos toward desiredPos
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
                        float speed = _mode == BotMode.Orbit ? 6.5f : 4.2f;
                        float dist = (float)Math.Sqrt(distSq);
                        if (dist > 0.15f)
                        {
                            float step = Math.Min(dist, speed * dt);
                            vel = new NetVec3((dx / dist) * speed, (dy / dist) * speed, (dz / dist) * speed);
                            _botPos = new NetVec3(
                                _botPos.X + (dx / dist) * step,
                                _botPos.Y + (dy / dist) * step,
                                _botPos.Z + (dz / dist) * step);
                        }
                        else
                        {
                            vel = new NetVec3(0f, 0f, 0f);
                        }
                    }

                    // Apply simple jump arc only when actively jumping
                    if (_jumpVelY != 0f)
                    {
                        _botPos.Y += _jumpVelY * dt;
                        _jumpVelY -= 9.8f * dt;
                        if (_botPos.Y <= desiredPos.Y)
                        {
                            _botPos.Y = desiredPos.Y;
                            _jumpVelY = 0f;
                        }
                    }

                    var flags = PlayerStateFlags.WearingSuit;
                    if (_flashlightOn) flags |= PlayerStateFlags.FlashlightOn;
                    if (_jetpackOn || (!_isAttachedToShip && (_mode == BotMode.Orbit || distSq > 25f)))
                        flags |= PlayerStateFlags.JetpackOn;
                    if (_isAttachedToShip) flags |= PlayerStateFlags.InShip;

                    byte[] pkt = PacketSerializer.SerializePlayerState(new PlayerStatePacket
                    {
                        PlayerId = _localId,
                        RefBodyId = _targetRefBodyId,
                        Position = _botPos,
                        Rotation = _targetRot,
                        Velocity = vel,
                        Flags = flags
                    });
                    SendRaw(stream, pkt);

                    if (_probeLaunched)
                    {
                        var probePos = new NetVec3(
                            _botPos.X + (float)Math.Cos(phase * 2.2) * 3.5f,
                            _botPos.Y + 4.0f,
                            _botPos.Z + (float)Math.Sin(phase * 2.2) * 3.5f);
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
            else if (cmd.Contains("attach") || cmd.Contains("buckle"))
            {
                _isAttachedToShip = true;
                SendRaw(stream, PacketSerializer.SerializePassengerSync(new PassengerSyncPacket
                {
                    PassengerPlayerId = _localId,
                    HostShipPlayerId = _targetPlayerId,
                    IsPassenger = true,
                    LocalSeatPos = new NetVec3(0f, 0.85f, -1.25f)
                }));
                SendChat(stream, "Attached to ship floor.");
            }
            else if (cmd.Contains("detach") || cmd.Contains("unbuckle"))
            {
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
    }
}
