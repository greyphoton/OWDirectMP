using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace OWDirectMP.Mod
{
    /// <summary>
    /// Optional local HTTP debug & screenshot bridge for automated Unity-client verification.
    /// Enabled only when OWDIRECTMP_DEBUG_BRIDGE=1 is set in the environment.
    /// </summary>
    internal sealed class ModDebugBridge : IDisposable
    {
        private readonly HttpListener _listener = new HttpListener();
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly ConcurrentQueue<Action> _mainThreadQueue = new ConcurrentQueue<Action>();
        private readonly Func<string> _getSceneJson;
        private readonly Func<string> _getHealthJson;
        private readonly Func<uint, string>? _spectateFn;
        private readonly Func<Camera?>? _getCameraFn;
        private readonly Func<int, float, float, float, string>? _warpFn;
        private readonly Action<string> _log;
        private bool _started;

        public ModDebugBridge(int port, Func<string> getHealthJson, Func<string> getSceneJson, Action<string> log, Func<uint, string>? spectateFn = null, Func<Camera?>? getCameraFn = null, Func<int, float, float, float, string>? warpFn = null)
        {
            _getHealthJson = getHealthJson;
            _getSceneJson = getSceneJson;
            _spectateFn = spectateFn;
            _getCameraFn = getCameraFn;
            _warpFn = warpFn;
            _log = log;
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        }

        public void Start()
        {
            if (_started) return;
            try
            {
                _listener.Start();
                _started = true;
                _ = Task.Run(() => AcceptLoopAsync(_cts.Token));
                _log("[OWDirectMP] ModDebugBridge listening on http://127.0.0.1:18080/ (/health, /scene, /screenshot)");
            }
            catch (Exception ex)
            {
                _log($"[OWDirectMP] ModDebugBridge failed to start: {ex.Message}");
            }
        }

        public void ProcessMainThreadQueue()
        {
            while (_mainThreadQueue.TryDequeue(out Action? action))
            {
                try { action(); }
                catch { }
            }
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _listener.IsListening)
            {
                try
                {
                    var ctx = await _listener.GetContextAsync().ConfigureAwait(false);
                    _ = Task.Run(() => HandleRequestAsync(ctx, ct), ct);
                }
                catch when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    if (!_listener.IsListening) break;
                }
            }
        }

        private async Task HandleRequestAsync(HttpListenerContext ctx, CancellationToken ct)
        {
            try
            {
                string path = ctx.Request.Url?.AbsolutePath ?? "/";
                if (path == "/health")
                {
                    string json = await RunOnMainThreadAsync(_getHealthJson, ct).ConfigureAwait(false);
                    await WriteJsonAsync(ctx.Response, 200, json).ConfigureAwait(false);
                    return;
                }

                if (path == "/scene")
                {
                    string json = await RunOnMainThreadAsync(_getSceneJson, ct).ConfigureAwait(false);
                    await WriteJsonAsync(ctx.Response, 200, json).ConfigureAwait(false);
                    return;
                }

                if (path == "/resume")
                {
                    string json = await RunOnMainThreadAsync(() =>
                    {
                        LoadManager.LoadScene(OWScene.SolarSystem, LoadManager.FadeType.ToBlack, 0.5f, true);
                        return "{\"ok\":true,\"action\":\"LoadScene(SolarSystem)\"}";
                    }, ct).ConfigureAwait(false);
                    await WriteJsonAsync(ctx.Response, 200, json).ConfigureAwait(false);
                    return;
                }

                if (path == "/spectate" && _spectateFn != null)
                {
                    uint pid = 0;
                    uint.TryParse(ctx.Request.QueryString["playerId"], out pid);
                    string json = await RunOnMainThreadAsync(() => _spectateFn(pid), ct).ConfigureAwait(false);
                    await WriteJsonAsync(ctx.Response, 200, json).ConfigureAwait(false);
                    return;
                }

                if (path == "/warp" && _warpFn != null)
                {
                    int refBodyId = 5;
                    float x = 0f, y = 190f, z = 0f;
                    int.TryParse(ctx.Request.QueryString["refBodyId"], out refBodyId);
                    float.TryParse(ctx.Request.QueryString["x"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x);
                    float.TryParse(ctx.Request.QueryString["y"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y);
                    float.TryParse(ctx.Request.QueryString["z"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z);
                    string json = await RunOnMainThreadAsync(() => _warpFn(refBodyId, x, y, z), ct).ConfigureAwait(false);
                    await WriteJsonAsync(ctx.Response, 200, json).ConfigureAwait(false);
                    return;
                }

                if (path == "/screenshot")
                {
                    string? targetPath = ctx.Request.QueryString["path"];
                    if (string.IsNullOrWhiteSpace(targetPath))
                        targetPath = Path.Combine(Path.GetTempPath(), "owdirectmp_shot.png");

                    string dir = Path.GetDirectoryName(targetPath) ?? Path.GetTempPath();
                    if (!Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    string resultJson = await RunOnMainThreadAsync(() =>
                    {
                        Camera? cam = _getCameraFn?.Invoke() ?? Locator.GetActiveCamera()?.mainCamera ?? Camera.main;
                        if (cam == null)
                            return "{\"ok\":false,\"error\":\"No active camera\"}";

                        int w = 800;
                        int h = 450;
                        var rt = new RenderTexture(w, h, 24);
                        var prevTarget = cam.targetTexture;
                        var prevActive = RenderTexture.active;
                        try
                        {
                            cam.targetTexture = rt;
                            cam.Render();
                            RenderTexture.active = rt;
                            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                            tex.Apply();
                            var encodeJpg = HarmonyLib.AccessTools.Method("UnityEngine.ImageConversion:EncodeToJPG", new[] { typeof(Texture2D), typeof(int) });
                            byte[]? bytes = encodeJpg != null
                                ? encodeJpg.Invoke(null, new object[] { tex, 65 }) as byte[]
                                : null;
                            if (bytes == null)
                            {
                                var encodePng = HarmonyLib.AccessTools.Method("UnityEngine.ImageConversion:EncodeToPNG", new[] { typeof(Texture2D) });
                                bytes = encodePng?.Invoke(null, new object[] { tex }) as byte[];
                            }
                            if (bytes == null)
                                return "{\"ok\":false,\"error\":\"Encode failed\"}";
                            File.WriteAllBytes(targetPath, bytes);
                            UnityEngine.Object.Destroy(tex);
                        }
                        finally
                        {
                            cam.targetTexture = prevTarget;
                            RenderTexture.active = prevActive;
                            UnityEngine.Object.Destroy(rt);
                        }
                        return $"{{\"ok\":true,\"path\":\"{EscapeJson(targetPath)}\",\"width\":{w},\"height\":{h}}}";
                    }, ct).ConfigureAwait(false);

                    await WriteJsonAsync(ctx.Response, 200, resultJson).ConfigureAwait(false);
                    return;
                }

                await WriteJsonAsync(ctx.Response, 404, "{\"ok\":false,\"error\":\"Not found\"}").ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                try
                {
                    await WriteJsonAsync(ctx.Response, 500, $"{{\"ok\":false,\"error\":\"{EscapeJson(ex.Message)}\"}}").ConfigureAwait(false);
                }
                catch { }
            }
        }

        private Task<string> RunOnMainThreadAsync(Func<string> fn, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var reg = ct.Register(() => tcs.TrySetCanceled());
            _mainThreadQueue.Enqueue(() =>
            {
                try { tcs.TrySetResult(fn()); }
                catch (Exception ex) { tcs.TrySetException(ex); }
            });
            return tcs.Task;
        }

        private static async Task WriteJsonAsync(HttpListenerResponse resp, int statusCode, string json)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            resp.StatusCode = statusCode;
            resp.ContentType = "application/json; charset=utf-8";
            resp.ContentLength64 = bytes.Length;
            await resp.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
            resp.OutputStream.Close();
        }

        private static string EscapeJson(string s)
        {
            return (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        public void Dispose()
        {
            try { _cts.Cancel(); } catch { }
            try { if (_listener.IsListening) _listener.Stop(); } catch { }
            try { _listener.Close(); } catch { }
            _cts.Dispose();
        }
    }
}
