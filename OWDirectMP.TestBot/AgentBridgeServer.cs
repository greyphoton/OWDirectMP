using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace OWDirectMP.TestBot
{
    internal sealed class AgentBridgeServer : IDisposable
    {
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = false
        };

        private readonly HttpListener _listener = new HttpListener();
        private readonly BotWorldState _world;
        private readonly BotBrain _brain;
        private readonly Action _requestShutdown;
        private readonly int _port;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private Task? _acceptTask;

        public AgentBridgeServer(int port, BotWorldState world, BotBrain brain, Action requestShutdown)
        {
            _port = port;
            _world = world;
            _brain = brain;
            _requestShutdown = requestShutdown;
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        }

        public void Start()
        {
            _listener.Start();
            _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
            Console.WriteLine($"[AgentBridge] Listening on http://127.0.0.1:{_port}/ (GET /state, /events, /health; POST /act, /shutdown)");
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _listener.IsListening)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await _listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[AgentBridge] Accept error: {ex.Message}");
                    continue;
                }

                _ = Task.Run(() => HandleRequestAsync(ctx, ct), ct);
            }
        }

        private async Task HandleRequestAsync(HttpListenerContext ctx, CancellationToken ct)
        {
            string path = (ctx.Request.Url?.AbsolutePath ?? "/").TrimEnd('/').ToLowerInvariant();
            if (path.Length == 0) path = "/";

            try
            {
                if (ctx.Request.HttpMethod == "GET" && path == "/health")
                {
                    await WriteJsonAsync(ctx.Response, 200, new
                    {
                        ok = true,
                        joined = _world.Joined,
                        localPlayerId = _world.LocalPlayerId,
                        botName = _world.BotName,
                        bridgePort = _port,
                        latestEventId = _world.GetLatestEventId()
                    }).ConfigureAwait(false);
                    return;
                }

                if (ctx.Request.HttpMethod == "GET" && path == "/state")
                {
                    await WriteJsonAsync(ctx.Response, 200, _brain.BuildStateSnapshotObject()).ConfigureAwait(false);
                    return;
                }

                if (ctx.Request.HttpMethod == "GET" && path == "/events")
                {
                    long since = 0;
                    int waitMs = 0;
                    if (long.TryParse(ctx.Request.QueryString["since"], out long parsedSince))
                        since = parsedSince;
                    if (int.TryParse(ctx.Request.QueryString["waitMs"], out int parsedWait))
                        waitMs = Math.Clamp(parsedWait, 0, 30000);

                    var events = waitMs > 0
                        ? await _world.WaitForEventsAsync(since, waitMs, ct).ConfigureAwait(false)
                        : _world.GetEventsSince(since);

                    await WriteJsonAsync(ctx.Response, 200, new
                    {
                        latestEventId = _world.GetLatestEventId(),
                        count = events.Count,
                        events,
                        state = _brain.BuildStateSnapshotObject()
                    }).ConfigureAwait(false);
                    return;
                }

                if (ctx.Request.HttpMethod == "POST" && path == "/act")
                {
                    using var reader = new StreamReader(ctx.Request.InputStream, ctx.Request.ContentEncoding ?? Encoding.UTF8);
                    string body = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
                    var req = JsonSerializer.Deserialize<AgentActionRequest>(body, JsonOpts);
                    if (req == null)
                    {
                        await WriteJsonAsync(ctx.Response, 400, new { ok = false, error = "Invalid JSON body" }).ConfigureAwait(false);
                        return;
                    }

                    var applied = _brain.ApplyAgentAction(req);
                    await WriteJsonAsync(ctx.Response, 200, new
                    {
                        ok = true,
                        applied,
                        state = _brain.BuildStateSnapshotObject()
                    }).ConfigureAwait(false);
                    return;
                }

                if (ctx.Request.HttpMethod == "POST" && path == "/shutdown")
                {
                    await WriteJsonAsync(ctx.Response, 200, new { ok = true, message = "Shutting down bot" }).ConfigureAwait(false);
                    _requestShutdown();
                    return;
                }

                await WriteJsonAsync(ctx.Response, 404, new { ok = false, error = $"Unknown route: {ctx.Request.HttpMethod} {path}" }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                try
                {
                    await WriteJsonAsync(ctx.Response, 500, new { ok = false, error = ex.Message }).ConfigureAwait(false);
                }
                catch { }
            }
        }

        private static async Task WriteJsonAsync(HttpListenerResponse resp, int statusCode, object payload)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, JsonOpts));
            resp.StatusCode = statusCode;
            resp.ContentType = "application/json; charset=utf-8";
            resp.ContentEncoding = Encoding.UTF8;
            resp.ContentLength64 = bytes.Length;
            await resp.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
            resp.OutputStream.Close();
        }

        public void Dispose()
        {
            try { _cts.Cancel(); } catch { }
            try { _listener.Stop(); } catch { }
            try { _listener.Close(); } catch { }
            _cts.Dispose();
        }
    }
}
