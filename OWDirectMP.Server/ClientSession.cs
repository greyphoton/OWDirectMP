using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using OWDirectMP.Shared;

namespace OWDirectMP.Server;

public sealed class ClientSession : IAsyncDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly Channel<byte[]> _sendQueue;
    private readonly CancellationTokenSource _cts = new();
    private Task? _sendTask;
    private int _disposed;

    public uint PlayerId { get; }
    public string PlayerName { get; private set; } = string.Empty;
    public bool IsJoined { get; private set; }
    public bool IsDead { get; private set; }
    public bool IsReady { get; private set; }
    public string SceneName { get; private set; } = string.Empty;
    public bool IsHeadlessBot { get; private set; }
    public string WorldHash { get; private set; } = string.Empty;
    public EndPoint? RemoteEndPoint => _client.Client.RemoteEndPoint;
    public DateTime LastSeenUtc { get; private set; } = DateTime.UtcNow;
    public int LastRefBodyId { get; set; } = -1;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<uint, long> _lastSpatialSendTicks = new();

    public bool ShouldSendSpatialUpdate(uint targetPlayerId, int targetRefBodyId, bool forceHighRate)
    {
        if (forceHighRate || LastRefBodyId <= 0 || targetRefBodyId <= 0 || LastRefBodyId == targetRefBodyId)
            return true;

        // Adaptive tick rate (10 Hz = 100ms) for targets located in distant/different sectors or celestial bodies
        long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        long lastTicks = _lastSpatialSendTicks.GetOrAdd(targetPlayerId, 0);
        double elapsedMs = (nowTicks - lastTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (elapsedMs >= 100.0)
        {
            _lastSpatialSendTicks[targetPlayerId] = nowTicks;
            return true;
        }
        return false;
    }

    public ClientSession(uint playerId, TcpClient client)
    {
        PlayerId = playerId;
        _client = client;
        _client.NoDelay = true;
        _stream = _client.GetStream();
        _sendQueue = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(256)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public void MarkJoined(string playerName, bool isHeadlessBot = false, string worldHash = "")
    {
        PlayerName = playerName;
        IsJoined = true;
        IsDead = false;
        IsHeadlessBot = isHeadlessBot;
        WorldHash = worldHash ?? string.Empty;
        Touch();
    }

    public void SetReadyState(bool isReady, string sceneName)
    {
        IsReady = isReady;
        SceneName = sceneName ?? string.Empty;
        Touch();
    }

    public void SetDead(bool isDead) => IsDead = isDead;

    public void Touch() => LastSeenUtc = DateTime.UtcNow;

    public void StartSendLoop()
    {
        _sendTask = Task.Run(SendLoopAsync);
    }

    public void EnqueueSend(byte[] framedPacket)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        _sendQueue.Writer.TryWrite(framedPacket);
    }

    public Task<FramedPacket?> ReadFrameAsync(CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
        return PacketSerializer.ReadFrameAsync(_stream, linked.Token);
    }

    private async Task SendLoopAsync()
    {
        try
        {
            await foreach (byte[] packet in _sendQueue.Reader.ReadAllAsync(_cts.Token))
            {
                await _stream.WriteAsync(packet, _cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            // Connection dropped during send; receive loop / timeout handles cleanup.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _sendQueue.Writer.TryComplete();
        _cts.Cancel();

        try { _client.Close(); } catch { }

        if (_sendTask != null)
        {
            try { await _sendTask; } catch { }
        }

        _cts.Dispose();
    }
}
