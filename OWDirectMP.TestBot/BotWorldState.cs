using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using OWDirectMP.Shared;

namespace OWDirectMP.TestBot
{
    internal sealed class RemotePlayerSnapshot
    {
        public uint PlayerId { get; set; }
        public string Name { get; set; } = string.Empty;
        public int RefBodyId { get; set; }
        public NetVec3 Position { get; set; }
        public NetVec3 Velocity { get; set; }
        public NetQuat Rotation { get; set; } = NetQuat.Identity;
        public PlayerStateFlags Flags { get; set; }
        public DateTime LastSeenUtc { get; set; } = DateTime.UtcNow;

        public bool InShip => (Flags & (PlayerStateFlags.InShip | PlayerStateFlags.AtFlightConsole)) != 0;
        public bool AtFlightConsole => (Flags & PlayerStateFlags.AtFlightConsole) != 0;
        public bool WearingSuit => (Flags & PlayerStateFlags.WearingSuit) != 0;
        public bool FlashlightOn => (Flags & PlayerStateFlags.FlashlightOn) != 0;
        public bool LanternFocused => (Flags & PlayerStateFlags.LanternFocused) != 0;
        public bool OnRaft => !InShip && (Flags & PlayerStateFlags.OnRaft) != 0;
        public bool IsDead => (Flags & PlayerStateFlags.IsDead) != 0;
        public bool JetpackOn => (Flags & PlayerStateFlags.JetpackOn) != 0;
    }

    internal sealed class BotEventEntry
    {
        public long EventId { get; set; }
        public string TimestampUtc { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public uint PlayerId { get; set; }
        public string PlayerName { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public string? Detail { get; set; }
        public bool HighPriority { get; set; }
    }

    internal sealed class BotWorldState
    {
        private const int MaxEvents = 120;

        private readonly object _sync = new object();
        private readonly ConcurrentDictionary<uint, RemotePlayerSnapshot> _players = new ConcurrentDictionary<uint, RemotePlayerSnapshot>();
        private readonly LinkedList<BotEventEntry> _events = new LinkedList<BotEventEntry>();
        private readonly List<TaskCompletionSource<bool>> _waiters = new List<TaskCompletionSource<bool>>();

        private long _nextEventId = 1;

        public DateTime StartedUtc { get; } = DateTime.UtcNow;
        public bool Joined { get; set; }
        public uint LocalPlayerId { get; set; }
        public string BotName { get; set; } = "AntigravityBot";

        public float LoopElapsedSeconds { get; set; }
        public int LoopCount { get; set; } = 1;
        public DateTime LastLoopSyncUtc { get; set; } = DateTime.UtcNow;

        public string LastAgentThought { get; set; } = string.Empty;
        public DateTime LastAgentActionUtc { get; set; } = DateTime.MinValue;

        public static string GetBodyName(int refBodyId) => refBodyId switch
        {
            0 => "None",
            1 => "Custom",
            2 => "Sun",
            3 => "EmberTwin",
            4 => "AshTwin",
            5 => "TimberHearth",
            6 => "BrittleHollow",
            7 => "GiantsDeep",
            8 => "DarkBramble",
            9 => "Interloper",
            10 => "WhiteHole",
            11 => "WhiteHoleStation",
            12 => "QuantumMoon",
            13 => "TheStranger",
            14 => "OrbitalProbeCannon",
            15 => "Attlerock",
            16 => "HollowsLantern",
            17 => "EyeOfTheUniverse",
            18 => "HourglassTwins",
            19 => "SunStation",
            20 => "DreamWorld",
            21 => "DeepSpaceSatellite",
            _ => $"Body#{refBodyId}"
        };

        public static string FormatLoopTime(float elapsedSeconds)
        {
            int total = Math.Max(0, (int)Math.Floor(elapsedSeconds));
            return $"{total / 60:00}:{total % 60:00}";
        }

        public void UpsertPlayerInfo(uint playerId, string name)
        {
            if (playerId == 0 || playerId == LocalPlayerId)
                return;

            _players.AddOrUpdate(
                playerId,
                id => new RemotePlayerSnapshot { PlayerId = id, Name = name, LastSeenUtc = DateTime.UtcNow },
                (_, existing) =>
                {
                    if (!string.IsNullOrWhiteSpace(name))
                        existing.Name = name;
                    return existing;
                });
        }

        public void RemovePlayer(uint playerId, string reason)
        {
            if (_players.TryRemove(playerId, out var removed))
            {
                AddEvent("PlayerLeft", playerId, removed.Name, $"{removed.Name} left ({reason})", highPriority: true);
            }
        }

        public RemotePlayerSnapshot? GetPlayer(uint playerId)
        {
            return _players.TryGetValue(playerId, out var snap) ? snap : null;
        }

        public IReadOnlyList<RemotePlayerSnapshot> GetAllPlayers()
        {
            var list = new List<RemotePlayerSnapshot>(_players.Values);
            list.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
            return list;
        }

        public RemotePlayerSnapshot? FindAnyLivingPlayer()
        {
            RemotePlayerSnapshot? fallback = null;
            foreach (var p in GetAllPlayers())
            {
                if (!p.IsDead)
                    return p;
                fallback ??= p;
            }
            return fallback;
        }

        public RemotePlayerSnapshot? FindAnyDeadPlayer()
        {
            foreach (var p in GetAllPlayers())
            {
                if (p.IsDead)
                    return p;
            }
            return null;
        }

        public long AddEvent(string type, uint playerId, string playerName, string summary, string? detail = null, bool highPriority = false)
        {
            List<TaskCompletionSource<bool>> toWake;
            long id;
            lock (_sync)
            {
                id = _nextEventId++;
                _events.AddLast(new BotEventEntry
                {
                    EventId = id,
                    TimestampUtc = DateTime.UtcNow.ToString("O"),
                    Type = type,
                    PlayerId = playerId,
                    PlayerName = playerName,
                    Summary = summary,
                    Detail = detail,
                    HighPriority = highPriority
                });

                while (_events.Count > MaxEvents)
                    _events.RemoveFirst();

                toWake = new List<TaskCompletionSource<bool>>(_waiters);
                _waiters.Clear();
            }

            foreach (var w in toWake)
                w.TrySetResult(true);

            return id;
        }

        public List<BotEventEntry> GetEventsSince(long sinceEventId)
        {
            lock (_sync)
            {
                var result = new List<BotEventEntry>();
                foreach (var ev in _events)
                {
                    if (ev.EventId > sinceEventId)
                        result.Add(ev);
                }
                return result;
            }
        }

        public long GetLatestEventId()
        {
            lock (_sync)
            {
                return _events.Last != null ? _events.Last.Value.EventId : 0;
            }
        }

        public async Task<List<BotEventEntry>> WaitForEventsAsync(long sinceEventId, int waitMs, CancellationToken ct)
        {
            TaskCompletionSource<bool>? waiter = null;
            lock (_sync)
            {
                var immediate = new List<BotEventEntry>();
                foreach (var ev in _events)
                {
                    if (ev.EventId > sinceEventId)
                        immediate.Add(ev);
                }
                if (immediate.Count > 0 || waitMs <= 0)
                    return immediate;

                waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiters.Add(waiter);
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(Math.Clamp(waitMs, 100, 30000));
            try
            {
                await waiter.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                lock (_sync)
                {
                    _waiters.Remove(waiter);
                }
            }

            return GetEventsSince(sinceEventId);
        }
    }
}
