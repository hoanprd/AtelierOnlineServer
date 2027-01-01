using AOOfflineServer.Core.Storage;

namespace AOOfflineServer.Game.Services;

public sealed record GmRequestFeedItem(
    long Seq,
    string TimestampJst,
    string Method,
    string Path,
    long PlayerId,
    string PlayerName,
    int StatusCode,
    long ElapsedMs,
    bool IsCatchAll);

public sealed record GmPresenceSnapshot(
    string Status,
    string LastSeenJst,
    string LastEndpoint,
    long RequestCount,
    DateTime? LastSeenUtc);

/// <summary>
/// Thread-safe server traffic ring buffer (200 entries) and player presence tracker.
/// Presence Purity invariant: ONLY real game API calls (/aoserver/nat/api/*) update
/// player LastSeenUtc / Online state. Admin/GM endpoints never touch presence or the feed.
/// </summary>
public sealed class GmPresenceService
{
    public const int MaxRingSize = 200;
    public static readonly TimeSpan OnlineThreshold = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan IdleThreshold = TimeSpan.FromMinutes(15);

    private readonly object _lock = new();
    private readonly LinkedList<GmRequestFeedItem> _ring = new();
    private readonly Dictionary<long, PlayerPresenceEntry> _presenceByPlayer = new();
    private long _nextSeq = 1;

    private sealed class PlayerPresenceEntry
    {
        public DateTime LastSeenUtc { get; set; }
        public string LastSeenJst { get; set; } = string.Empty;
        public string LastEndpoint { get; set; } = string.Empty;
        public long RequestCount { get; set; }
    }

    public DateTime StartedAtUtc { get; } = DateTime.UtcNow;

    public long GetUptimeSeconds(DateTime? nowUtc = null) =>
        Math.Max(0, (long)((nowUtc ?? DateTime.UtcNow) - StartedAtUtc).TotalSeconds);

    public static string ToJstString(DateTime utc) => utc.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");

    public static string ClassifyPresence(DateTime? lastSeenUtc, DateTime nowUtc)
    {
        if (!lastSeenUtc.HasValue) return "Offline";
        var elapsed = nowUtc - lastSeenUtc.Value;
        if (elapsed <= OnlineThreshold) return "Online";
        if (elapsed <= IdleThreshold) return "Idle";
        return "Offline";
    }

    public void RecordRequest(
        string method,
        string path,
        long playerId,
        string playerName,
        int statusCode,
        long elapsedMs,
        bool isCatchAll,
        bool updatePlayerPresence,
        DateTime? nowUtc = null)
    {
        var utc = nowUtc ?? DateTime.UtcNow;
        var jst = ToJstString(utc);

        lock (_lock)
        {
            var item = new GmRequestFeedItem(
                _nextSeq++,
                jst,
                method,
                path,
                playerId,
                playerName,
                statusCode,
                Math.Max(0, elapsedMs),
                isCatchAll);

            _ring.AddFirst(item);
            while (_ring.Count > MaxRingSize)
            {
                _ring.RemoveLast();
            }

            if (updatePlayerPresence && playerId > 0)
            {
                if (!_presenceByPlayer.TryGetValue(playerId, out var entry))
                {
                    entry = new PlayerPresenceEntry();
                    _presenceByPlayer[playerId] = entry;
                }
                entry.LastSeenUtc = utc;
                entry.LastSeenJst = jst;
                entry.LastEndpoint = path;
                entry.RequestCount++;
            }
        }
    }

    public List<GmRequestFeedItem> GetRecentRequests(int limit = 100)
    {
        var safeLimit = Math.Clamp(limit, 1, MaxRingSize);
        lock (_lock)
        {
            return _ring.Take(safeLimit).ToList();
        }
    }

    public GmPresenceSnapshot GetPresence(long playerId, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        lock (_lock)
        {
            if (!_presenceByPlayer.TryGetValue(playerId, out var entry))
            {
                return new GmPresenceSnapshot("Offline", string.Empty, string.Empty, 0, null);
            }
            return new GmPresenceSnapshot(
                ClassifyPresence(entry.LastSeenUtc, now),
                entry.LastSeenJst,
                entry.LastEndpoint,
                entry.RequestCount,
                entry.LastSeenUtc);
        }
    }

    public (int Online, int Idle) CountPresence(IEnumerable<PlayerAccountSummary> accounts, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var online = 0;
        var idle = 0;
        lock (_lock)
        {
            foreach (var acc in accounts)
            {
                if (!_presenceByPlayer.TryGetValue(acc.Id, out var entry)) continue;
                var st = ClassifyPresence(entry.LastSeenUtc, now);
                if (st == "Online") online++;
                else if (st == "Idle") idle++;
            }
        }
        return (online, idle);
    }

    public void RemovePlayerPresence(long playerId)
    {
        lock (_lock)
        {
            _presenceByPlayer.Remove(playerId);
        }
    }

    public void ClearAll()
    {
        lock (_lock)
        {
            _ring.Clear();
            _presenceByPlayer.Clear();
        }
    }
}
