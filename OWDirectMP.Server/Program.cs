using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using OWDirectMP.Shared;

namespace OWDirectMP.Server;

public static class Program
{
    public static async Task Main(string[] args)
    {
        int port = ResolvePort(args);

        if (!Console.IsOutputRedirected)
        {
            try { Console.Title = $"OWDirectMP Server - Port {port}"; } catch { }
        }
        Console.WriteLine("============================================================");
        Console.WriteLine("   OWDirectMP Standalone Server (Pure TCP / No Steam/EOS)   ");
        Console.WriteLine("============================================================");
        Console.WriteLine($"Version : {ProtocolConstants.ModVersion} (Protocol v{ProtocolConstants.ProtocolVersion})");
        Console.WriteLine($"Port    : {port}");
        PrintLocalAddresses(port);
        Console.WriteLine("Type 'help' for server console commands.");
        Console.WriteLine("------------------------------------------------------------");

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };
        using var sigTermReg = PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx =>
        {
            ctx.Cancel = true;
            cts.Cancel();
        });
        using var sigIntReg = PosixSignalRegistration.Create(PosixSignal.SIGINT, ctx =>
        {
            ctx.Cancel = true;
            cts.Cancel();
        });
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { cts.Cancel(); } catch { }
        };

        var server = new GameServer(port);
        Task serverTask = server.RunAsync(cts.Token);

        _ = Task.Run(() => ConsoleCommandLoopAsync(server, cts), CancellationToken.None);

        try
        {
            await serverTask;
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            server.Stop();
            GameServer.Log("Server stopped.");
        }
    }

    private static int ResolvePort(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if ((args[i] == "--port" || args[i] == "-p") && i + 1 < args.Length && int.TryParse(args[i + 1], out int p))
                return ClampPort(p);

            if (int.TryParse(args[i], out int positional))
                return ClampPort(positional);
        }

        string? envPort = Environment.GetEnvironmentVariable("OWMP_PORT");
        if (int.TryParse(envPort, out int envVal))
            return ClampPort(envVal);

        return ProtocolConstants.DefaultPort;
    }

    private static int ClampPort(int p) => (p is >= 1 and <= 65535) ? p : ProtocolConstants.DefaultPort;

    private static void PrintLocalAddresses(int port)
    {
        try
        {
            var ips = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => (Name: n.Name, IP: a.Address.ToString())))
                .ToList();

            if (ips.Count == 0)
            {
                Console.WriteLine($"Connect : 127.0.0.1:{port}");
                return;
            }

            Console.WriteLine("Available IPv4 endpoints to share with friends:");
            foreach (var (name, ip) in ips)
            {
                Console.WriteLine($"  - {ip}:{port}  ({name})");
            }
        }
        catch
        {
            Console.WriteLine($"Connect : <your-ip>:{port}");
        }
    }

    private static async Task ConsoleCommandLoopAsync(GameServer server, CancellationTokenSource cts)
    {
        while (!cts.IsCancellationRequested)
        {
            string? line;
            try
            {
                line = await Task.Run(Console.ReadLine, cts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (line == null)
                break;

            string trimmed = line.Trim();
            if (trimmed.Length == 0)
                continue;

            string[] parts = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            string cmd = parts[0].ToLowerInvariant();
            string arg = parts.Length > 1 ? parts[1] : string.Empty;

            switch (cmd)
            {
                case "help":
                    Console.WriteLine("Commands: help | list | say <msg> | kick <id|name> | loop | resetloop | quit");
                    break;

                case "list":
                {
                    var players = server.GetJoinedSessions();
                    Console.WriteLine($"Connected players ({players.Count}):");
                    foreach (var p in players)
                    {
                        double idle = (DateTime.UtcNow - p.LastSeenUtc).TotalSeconds;
                        Console.WriteLine($"  #{p.PlayerId} {p.PlayerName} ({p.RemoteEndPoint}) idle={idle:0.0}s");
                    }
                    break;
                }

                case "say":
                    server.BroadcastServerChat(arg);
                    break;

                case "kick":
                    if (string.IsNullOrWhiteSpace(arg))
                    {
                        Console.WriteLine("Usage: kick <id|name>");
                    }
                    else
                    {
                        bool ok = await server.KickPlayerAsync(arg);
                        Console.WriteLine(ok ? "Player kicked." : "Player not found.");
                    }
                    break;

                case "loop":
                {
                    var (elapsed, count, _) = server.GetLoopState();
                    float rem = Math.Max(0f, ProtocolConstants.LoopDurationSeconds - elapsed);
                    Console.WriteLine($"Loop #{count}: elapsed={elapsed:0.1}s, remaining={rem:0.1}s");
                    break;
                }

                case "resetloop":
                    server.ResetLoop(broadcast: true);
                    break;

                case "quit":
                case "exit":
                    cts.Cancel();
                    return;

                default:
                    Console.WriteLine($"Unknown command '{cmd}'. Type 'help'.");
                    break;
            }
        }
    }
}
