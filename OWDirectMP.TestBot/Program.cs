using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using OWDirectMP.Shared;

namespace OWDirectMP.TestBot
{
    internal static class Program
    {
        public static async Task<int> Main(string[] args)
        {
            ParseArgs(args, out string host, out int port, out string name, out int bridgePort, out bool enableBridge, out bool autoReflexes);

            Console.WriteLine($"[TestBot] Connecting to {host}:{port} as '{name}' (Tick={ProtocolConstants.TickRateHz}Hz, AutoReflex={autoReflexes})...");
            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

            using var tcp = new TcpClient { NoDelay = true };
            await tcp.ConnectAsync(host, port, cts.Token);
            using var stream = tcp.GetStream();
            Console.WriteLine("[TestBot] TCP connected. Sending JoinRequest...");

            var world = new BotWorldState { BotName = name };
            var brain = new BotBrain(world, stream, autoReflexes);

            using var bridge = enableBridge
                ? new AgentBridgeServer(bridgePort, world, brain, () => cts.Cancel())
                : null;
            bridge?.Start();

            byte[] joinBytes = PacketSerializer.SerializeJoinRequest(new JoinRequestPacket
            {
                ProtocolVersion = ProtocolConstants.ProtocolVersion,
                ModVersion = ProtocolConstants.ModVersion,
                PlayerName = name,
                IsHeadlessBot = true,
                WorldHash = string.Empty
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

                        brain.HandlePacket(frame.Value.Type, frame.Value.Payload, () => cts.Cancel());
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Console.WriteLine($"[TestBot] Read error: {ex.Message}");
                    cts.Cancel();
                }
            }, cts.Token);

            // Optional stdin command loop when input is not closed
            if (!Console.IsInputRedirected)
            {
                _ = Task.Run(() =>
                {
                    try
                    {
                        while (!cts.IsCancellationRequested)
                        {
                            string? line = Console.ReadLine();
                            if (line == null) break;
                            HandleConsoleLine(line, brain, cts);
                        }
                    }
                    catch { }
                }, cts.Token);
            }

            // 50Hz autonomous movement & state sender loop (matches ProtocolConstants.TickRateHz)
            int tickMs = Math.Max(10, 1000 / ProtocolConstants.TickRateHz);
            float dt = tickMs / 1000f;
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    brain.Tick(dt);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[TestBot] Tick error: {ex.Message}");
                    cts.Cancel();
                    break;
                }

                try { await Task.Delay(tickMs, cts.Token); }
                catch (OperationCanceledException) { break; }
            }

            await readTask;
            return 0;
        }

        private static void ParseArgs(
            string[] args,
            out string host,
            out int port,
            out string name,
            out int bridgePort,
            out bool enableBridge,
            out bool autoReflexes)
        {
            host = "51.255.167.150";
            port = ProtocolConstants.DefaultPort;
            name = "AntigravityBot";
            bridgePort = 7788;
            enableBridge = true;
            autoReflexes = true;

            var positional = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.Equals("--no-bridge", StringComparison.OrdinalIgnoreCase))
                {
                    enableBridge = false;
                }
                else if (a.Equals("--no-reflex", StringComparison.OrdinalIgnoreCase))
                {
                    autoReflexes = false;
                }
                else if (a.Equals("--bridge-port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[++i], out int bp))
                {
                    bridgePort = bp;
                }
                else if (a.Equals("--host", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    host = args[++i];
                }
                else if (a.Equals("--port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[++i], out int pFlag))
                {
                    port = pFlag;
                }
                else if (a.Equals("--name", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    name = args[++i];
                }
                else
                {
                    positional.Add(a);
                }
            }

            if (positional.Count > 0) host = positional[0];
            if (positional.Count > 1 && int.TryParse(positional[1], out int pPos)) port = pPos;
            if (positional.Count > 2) name = positional[2];
        }

        private static void HandleConsoleLine(string raw, BotBrain brain, CancellationTokenSource cts)
        {
            string line = raw.Trim();
            if (line.Length == 0) return;

            if (line.Equals("quit", StringComparison.OrdinalIgnoreCase) || line.Equals("exit", StringComparison.OrdinalIgnoreCase))
            {
                cts.Cancel();
                return;
            }

            if (line.StartsWith("say ", StringComparison.OrdinalIgnoreCase))
            {
                brain.ApplyAgentAction(new AgentActionRequest { Chat = line.Substring(4) });
                return;
            }

            if (line.StartsWith("mode ", StringComparison.OrdinalIgnoreCase))
            {
                brain.ApplyAgentAction(new AgentActionRequest { Mode = line.Substring(5) });
                return;
            }

            if (line.Equals("aid", StringComparison.OrdinalIgnoreCase))
            {
                brain.ApplyAgentAction(new AgentActionRequest { SendAid = true });
                return;
            }

            if (line.Equals("spawn", StringComparison.OrdinalIgnoreCase))
            {
                brain.ApplyAgentAction(new AgentActionRequest { SpawnFriend = true });
                return;
            }

            if (line.Equals("state", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(brain.BuildStateSnapshotObject()));
                return;
            }

            brain.ApplyAgentAction(new AgentActionRequest { Chat = line });
        }
    }
}
