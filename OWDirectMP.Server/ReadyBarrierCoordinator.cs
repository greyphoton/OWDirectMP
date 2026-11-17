using System.Collections.Concurrent;
using OWDirectMP.Shared;

namespace OWDirectMP.Server;

public sealed class ReadyBarrierCoordinator
{
    private readonly Func<IEnumerable<ClientSession>> _getSessions;
    private readonly Action<string> _logger;
    private readonly Action<byte[], uint?> _broadcast;
    private readonly object _barrierLock = new();
    private bool _isPaused;

    public bool IsLoopPaused
    {
        get
        {
            lock (_barrierLock)
                return _isPaused;
        }
    }

    public ReadyBarrierCoordinator(Func<IEnumerable<ClientSession>> getSessions, Action<byte[], uint?> broadcast, Action<string> logger)
    {
        _getSessions = getSessions;
        _broadcast = broadcast;
        _logger = logger;
    }

    public void OnLoopReset()
    {
        lock (_barrierLock)
        {
            var humanSessions = _getSessions().Where(s => s.IsJoined && !s.IsHeadlessBot).ToList();
            if (humanSessions.Count > 0)
            {
                foreach (var s in humanSessions)
                {
                    s.SetReadyState(false, s.SceneName);
                }
                _isPaused = true;
                _logger($"[ReadyBarrier] Loop reset -> Loop physics paused waiting for {humanSessions.Count} player(s) to report ready");
                _broadcast(PacketSerializer.SerializeTimeScaleSync(new TimeScaleSyncPacket
                {
                    TargetTimeScale = 0f,
                    DurationSeconds = 0f
                }), null);
            }
            else
            {
                _isPaused = false;
            }
        }
    }

    public void UpdatePlayerReady(ClientSession session, bool isReady, string sceneName)
    {
        session.SetReadyState(isReady, sceneName);

        lock (_barrierLock)
        {
            var humanSessions = _getSessions().Where(s => s.IsJoined && !s.IsHeadlessBot).ToList();
            if (humanSessions.Count == 0)
            {
                if (_isPaused)
                {
                    _isPaused = false;
                    ResumeLoop();
                }
                return;
            }

            int readyCount = humanSessions.Count(s => s.IsReady);
            string? firstScene = humanSessions.FirstOrDefault()?.SceneName;
            bool sameScene = humanSessions.All(s => !string.IsNullOrEmpty(s.SceneName) && s.SceneName == firstScene);

            _logger($"[ReadyBarrier] Player #{session.PlayerId} ready={isReady} scene='{sceneName}' ({readyCount}/{humanSessions.Count} ready, sameScene={sameScene})");

            if (_isPaused)
            {
                if (readyCount >= humanSessions.Count && sameScene)
                {
                    _isPaused = false;
                    _logger($"[ReadyBarrier] All {humanSessions.Count} player(s) ready in '{firstScene}' -> resuming loop physics!");
                    ResumeLoop();
                }
            }
        }
    }

    public void CheckParticipantLeft()
    {
        lock (_barrierLock)
        {
            if (!_isPaused)
                return;

            var humanSessions = _getSessions().Where(s => s.IsJoined && !s.IsHeadlessBot).ToList();
            if (humanSessions.Count == 0)
            {
                _isPaused = false;
                ResumeLoop();
                return;
            }

            int readyCount = humanSessions.Count(s => s.IsReady);
            string? firstScene = humanSessions.FirstOrDefault()?.SceneName;
            bool sameScene = humanSessions.All(s => !string.IsNullOrEmpty(s.SceneName) && s.SceneName == firstScene);

            if (readyCount >= humanSessions.Count && sameScene)
            {
                _isPaused = false;
                _logger($"[ReadyBarrier] Remaining {humanSessions.Count} player(s) ready -> resuming loop physics!");
                ResumeLoop();
            }
        }
    }

    private void ResumeLoop()
    {
        _broadcast(PacketSerializer.SerializeTimeScaleSync(new TimeScaleSyncPacket
        {
            TargetTimeScale = 1.0f,
            DurationSeconds = 0f
        }), null);
    }
}
