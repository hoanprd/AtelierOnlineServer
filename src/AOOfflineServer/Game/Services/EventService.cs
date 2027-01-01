using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class EventService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly DegreeService _degree;
    private readonly WorldRuleService _worldRule;

    public EventService(PlayerStateStore store, IMasterDataRepository master, DegreeService degree, WorldRuleService worldRule)
    {
        _store = store;
        _master = master;
        _degree = degree;
        _worldRule = worldRule;
    }

    internal readonly ConcurrentDictionary<int, bool> _runtimeEventEnabledOverrides = new();

    internal int? _runtimeActiveAdventEventId;

    internal string _bannerDir = string.Empty;

    internal string _localizedBannerDir = string.Empty;

    public void SetBannerDir(string bannerDir, string? localizedBannerDir = null)
    {
        _bannerDir = string.IsNullOrWhiteSpace(bannerDir) ? string.Empty : Path.GetFullPath(bannerDir);
        _localizedBannerDir = string.IsNullOrWhiteSpace(localizedBannerDir) ? string.Empty : Path.GetFullPath(localizedBannerDir);
    }

    public string? ResolveBannerFilePath(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || string.IsNullOrWhiteSpace(_bannerDir)) return null;
        if (fileName.Contains('/') || fileName.Contains('\\') || fileName.Contains("..", StringComparison.Ordinal)) return null;
        if (!fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;

        bool wantEnglish;
        string bareFile;
        if (fileName.StartsWith("en_", StringComparison.OrdinalIgnoreCase))
        {
            wantEnglish = true;
            bareFile = fileName[3..];
        }
        else if (fileName.StartsWith("jp_", StringComparison.OrdinalIgnoreCase))
        {
            wantEnglish = false;
            bareFile = fileName[3..];
        }
        else
        {
            wantEnglish = _store.Loc.IsEnglish;
            bareFile = fileName;
        }

        if (string.IsNullOrWhiteSpace(bareFile) || !bareFile.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            return null;

        if (wantEnglish && !string.IsNullOrWhiteSpace(_localizedBannerDir) && Directory.Exists(_localizedBannerDir))
        {
            var locFull = Path.GetFullPath(Path.Combine(_localizedBannerDir, bareFile));
            if (locFull.StartsWith(_localizedBannerDir, StringComparison.OrdinalIgnoreCase) && File.Exists(locFull))
                return locFull;
            var locFallback = Path.Combine(_localizedBannerDir, "banner_ev_default.png");
            if (File.Exists(locFallback))
                return locFallback;
        }

        var full = Path.GetFullPath(Path.Combine(_bannerDir, bareFile));
        if (!full.StartsWith(_bannerDir, StringComparison.OrdinalIgnoreCase)) return null;
        if (File.Exists(full)) return full;

        var fallback = Path.Combine(_bannerDir, "banner_ev_default.png");
        return File.Exists(fallback) ? fallback : null;
    }

    internal static DateTime CurrentJstDateTime() => DateTime.UtcNow.AddHours(9);

    internal static bool TryParseJst(string? raw, out DateTime dt)
    {
        dt = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        return DateTime.TryParseExact(
                   raw.Trim(),
                   ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy/MM/dd HH:mm:ss", "yyyy/MM/dd HH:mm", "yyyy-MM-dd"],
                   CultureInfo.InvariantCulture,
                   DateTimeStyles.None,
                   out dt)
               || DateTime.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out dt);
    }

    internal bool IsEventWithinWindow(EventScheduleRow row, DateTime nowJst)
    {
        if (TryParseJst(row.StartJst, out var startDt) && nowJst < startDt) return false;
        if (TryParseJst(row.EndJst, out var endDt) && nowJst > endDt) return false;
        return true;
    }

    internal bool IsEventEnabledEffective(EventScheduleRow row)
    {
        if (row.Kind == AoEventKind.Advent && _runtimeActiveAdventEventId.HasValue)
        {
            return row.EventId == _runtimeActiveAdventEventId.Value;
        }
        if (_runtimeEventEnabledOverrides.TryGetValue(row.EventId, out var ov))
        {
            return ov;
        }
        return row.Enabled;
    }

    public bool IsEventActiveNow(int eventId, DateTime? nowJst = null)
    {
        if (eventId <= 0) return true;
        var row = _store.Config.EventSchedules.FirstOrDefault(e => e.EventId == eventId);
        if (row is null) return false;
        var now = nowJst ?? CurrentJstDateTime();
        return IsEventEnabledEffective(row) && IsEventWithinWindow(row, now);
    }

    public IReadOnlyList<EventScheduleRow> GetActiveEvents(DateTime? nowJst = null)
    {
        var now = nowJst ?? CurrentJstDateTime();
        return _store.Config.EventSchedules
            .Where(r => IsEventEnabledEffective(r) && IsEventWithinWindow(r, now))
            .OrderBy(r => r.Priority)
            .ThenBy(r => r.EventId)
            .ToList();
    }

    public HashSet<int> GetActiveEventIds(DateTime? nowJst = null) =>
        GetActiveEvents(nowJst).Select(r => r.EventId).ToHashSet();

    public int GetActiveAdventEventId()
    {
        if (_runtimeActiveAdventEventId.HasValue) return _runtimeActiveAdventEventId.Value;
        var fromSeason = _store.Config.AdventSeasons.FirstOrDefault(a => a.Active && IsEventActiveNow(a.EventId))?.EventId ?? 0;
        if (fromSeason > 0) return fromSeason;
        var fromSchedule = _store.Config.EventSchedules.FirstOrDefault(e => e.Kind == AoEventKind.Advent && IsEventActiveNow(e.EventId))?.EventId ?? 0;
        return fromSchedule;
    }

    public object GetEventStatusSnapshot()
    {
        var now = CurrentJstDateTime();
        var activeAdvent = GetActiveAdventEventId();
        var items = _store.Config.EventSchedules
            .OrderBy(r => r.Priority)
            .ThenBy(r => r.EventId)
            .Select(r => new
            {
                eventId = r.EventId,
                name = r.Name,
                kind = r.Kind.ToString(),
                csvEnabled = r.Enabled,
                runtimeOverride = _runtimeEventEnabledOverrides.TryGetValue(r.EventId, out var ov) ? (bool?)ov : null,
                effectiveEnabled = IsEventEnabledEffective(r),
                inWindow = IsEventWithinWindow(r, now),
                activeNow = IsEventEnabledEffective(r) && IsEventWithinWindow(r, now),
                startJst = r.StartJst,
                endJst = r.EndJst,
                showHomeBanner = r.ShowHomeBanner,
                showGateMapBanner = r.ShowGateMapBanner,
                bannerFile = r.BannerFile,
                shopCategNo = r.ShopCategNo,
                linkedDungeonId = r.LinkedDungeonId,
                linkedAreaId = r.LinkedAreaId,
                isRerun = r.IsRerun,
                canonicalEventId = r.CanonicalEventId
            })
            .ToList();
        return new
        {
            nowJst = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            activeAdventEventId = activeAdvent,
            totalEvents = items.Count,
            activeCount = items.Count(x => x.activeNow),
            events = items
        };
    }

    public (bool Ok, string Message) SetEventEnabled(int eventId, bool enabled, bool persistCsv = false)
    {
        var row = _store.Config.EventSchedules.FirstOrDefault(e => e.EventId == eventId);
        if (row is null) return (false, $"EventID {eventId} not found in EventSchedule.csv.");

        _runtimeEventEnabledOverrides[eventId] = enabled;
        if (row.Kind == AoEventKind.Advent && !enabled && _runtimeActiveAdventEventId == eventId)
        {
            _runtimeActiveAdventEventId = 0;
        }
        if (persistCsv)
        {
            var err = PersistEventScheduleCsv(e => e.EventId == eventId ? e with { Enabled = enabled } : e);
            if (err is not null) return (false, err);
            _store.ConfigStore.Reload();
        }
        return (true, $"Event {eventId} ({row.Name}) set to {(enabled ? "ENABLED" : "DISABLED")}{(persistCsv ? " [persisted]" : " [runtime]")}.");
    }

    public (bool Ok, string Message) SetActiveAdventSeason(int eventId, bool persistCsv = false)
    {
        if (eventId < 0) return (false, $"Invalid Advent EventID {eventId}.");
        if (eventId == 0)
        {
            _runtimeActiveAdventEventId = 0;
            foreach (var adv in _store.Config.EventSchedules.Where(e => e.Kind == AoEventKind.Advent))
            {
                _runtimeEventEnabledOverrides[adv.EventId] = false;
            }
            if (persistCsv)
            {
                var err = PersistEventScheduleCsv(e => e.Kind == AoEventKind.Advent ? e with { Enabled = false, ShowHomeBanner = false, ShowGateMapBanner = false } : e);
                if (err is not null) return (false, err);
                var advErr = PersistAdventSeasonActiveCsv(0);
                if (advErr is not null) return (false, advErr);
                _store.ConfigStore.Reload();
            }
            return (true, $"All Advent seasons disabled{(persistCsv ? " [persisted]" : " [runtime]")}.");
        }

        var row = _store.Config.EventSchedules.FirstOrDefault(e => e.EventId == eventId && e.Kind == AoEventKind.Advent);
        if (row is null) return (false, $"Advent EventID {eventId} not found.");

        _runtimeActiveAdventEventId = eventId;
        foreach (var adv in _store.Config.EventSchedules.Where(e => e.Kind == AoEventKind.Advent))
        {
            _runtimeEventEnabledOverrides[adv.EventId] = adv.EventId == eventId;
        }
        if (persistCsv)
        {
            var err = PersistEventScheduleCsv(e => e.Kind == AoEventKind.Advent
                ? e with { Enabled = e.EventId == eventId, ShowHomeBanner = e.EventId == eventId, ShowGateMapBanner = e.EventId == eventId }
                : e);
            if (err is not null) return (false, err);
            var advErr = PersistAdventSeasonActiveCsv(eventId);
            if (advErr is not null) return (false, advErr);
            _store.ConfigStore.Reload();
        }
        return (true, $"Active Advent season switched to {eventId} ({row.Name}){(persistCsv ? " [persisted]" : " [runtime]")}.");
    }

    public void ResetEventOverrides()
    {
        _runtimeEventEnabledOverrides.Clear();
        _runtimeActiveAdventEventId = null;
    }

    internal void ClearRuntimeOverride(int eventId) => _runtimeEventEnabledOverrides.TryRemove(eventId, out _);

    internal void ClearRuntimeAdventOverride()
    {
        _runtimeActiveAdventEventId = null;
        foreach (var adv in _store.Config.EventSchedules.Where(e => e.Kind == AoEventKind.Advent))
        {
            _runtimeEventEnabledOverrides.TryRemove(adv.EventId, out _);
        }
    }

    internal string? PersistEventScheduleCsv(Func<EventScheduleRow, EventScheduleRow> mutate)
    {
        try
        {
            var path = Path.Combine(_store.ConfigStore.TableDir, "EventSchedule.csv");
            if (!File.Exists(path)) return $"Missing {path}";
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 3) return "EventSchedule.csv has fewer than 3 lines.";

            var header = CsvTableReader.ReadTable(path).Headers.ToArray();
            var evIdx = Array.FindIndex(header, h => h.Equals("EventID", StringComparison.OrdinalIgnoreCase));
            var enIdx = Array.FindIndex(header, h => h.Equals("Enabled", StringComparison.OrdinalIgnoreCase));
            var homeIdx = Array.FindIndex(header, h => h.Equals("ShowHomeBanner", StringComparison.OrdinalIgnoreCase));
            var gateIdx = Array.FindIndex(header, h => h.Equals("ShowGateMapBanner", StringComparison.OrdinalIgnoreCase));
            if (evIdx < 0 || enIdx < 0) return "Missing EventID/Enabled columns.";

            var updated = new List<string>(lines.Length) { lines[0], lines[1] };
            var map = _store.Config.EventSchedules.ToDictionary(x => x.EventId, mutate);
            for (var i = 2; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line))
                {
                    updated.Add(line);
                    continue;
                }
                var cols = SplitCsvLinePreserve(line);
                if (cols.Count > Math.Max(evIdx, enIdx)
                    && !cols[0].StartsWith("//", StringComparison.Ordinal)
                    && !cols[0].StartsWith("#", StringComparison.Ordinal)
                    && int.TryParse(cols[evIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var evId)
                    && map.TryGetValue(evId, out var mutated))
                {
                    cols[enIdx] = mutated.Enabled ? "1" : "0";
                    if (homeIdx >= 0 && cols.Count > homeIdx) cols[homeIdx] = mutated.ShowHomeBanner ? "1" : "0";
                    if (gateIdx >= 0 && cols.Count > gateIdx) cols[gateIdx] = mutated.ShowGateMapBanner ? "1" : "0";
                    updated.Add(JoinCsvLine(cols));
                }
                else
                {
                    updated.Add(line);
                }
            }
            File.WriteAllLines(path, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    internal string? PersistAdventSeasonActiveCsv(int activeEventId)
    {
        try
        {
            var path = Path.Combine(_store.ConfigStore.TableDir, "AdventSeason.csv");
            if (!File.Exists(path)) return null;
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 3) return null;

            var header = CsvTableReader.ReadTable(path).Headers.ToArray();
            var evIdx = Array.FindIndex(header, h => h.Equals("EventID", StringComparison.OrdinalIgnoreCase));
            var actIdx = Array.FindIndex(header, h => h.Equals("Active", StringComparison.OrdinalIgnoreCase));
            if (evIdx < 0 || actIdx < 0) return null;

            var updated = new List<string>(lines.Length) { lines[0], lines[1] };
            for (var i = 2; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) { updated.Add(line); continue; }
                var cols = SplitCsvLinePreserve(line);
                if (cols.Count > Math.Max(evIdx, actIdx)
                    && !cols[0].StartsWith("//", StringComparison.Ordinal)
                    && !cols[0].StartsWith("#", StringComparison.Ordinal)
                    && int.TryParse(cols[evIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var evId))
                {
                    cols[actIdx] = evId == activeEventId ? "1" : "0";
                    updated.Add(JoinCsvLine(cols));
                }
                else
                {
                    updated.Add(line);
                }
            }
            File.WriteAllLines(path, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    internal static List<string> SplitCsvLinePreserve(string line)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (ch == ',' && !inQuotes)
            {
                result.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(ch);
            }
        }
        result.Add(sb.ToString());
        return result;
    }

    internal static string JoinCsvLine(IEnumerable<string> cols) =>
        string.Join(",", cols.Select(c =>
            c.Contains(',') || c.Contains('"') || c.Contains('\n')
                ? "\"" + c.Replace("\"", "\"\"") + "\""
                : c));

    internal void ReconcileEventQuestsLocked(
        PlayerGameState s,
        MasterQuestCatalog catalog,
        QuestChapterPolicyValues policy,
        Dictionary<int, QuestDetailData> byDf,
        List<QuestDetailData> delta,
        Func<MasterQuestEntry, int, int, QuestDetailData?> upsertQuest,
        Action<int> pruneIfLockedOrderable)
    {
        // Keep Tutorial / Ch.1 cleanly free of Event quests until 100001001 is cleared.
        if (!s.ClearedQuestDfs.Contains(_store.Config.Global.TutorialCompleteQuestDf))
        {
            foreach (var evDf in s.Quests
                .Where(q => catalog.QuestsByDf.TryGetValue(q.DF, out var mm)
                    && mm.Group == (int)AoQuestGroup.Event
                    && mm.Event != 28
                    && q.STT == (int)AoQuestState.Orderable
                    && q.CC == 0)
                .Select(q => q.DF)
                .ToList())
            {
                pruneIfLockedOrderable(evDf);
            }
            return;
        }

        var activeEvents = GetActiveEvents();
        var activeMap = activeEvents.ToDictionary(e => e.EventId);
        var activeAdventId = GetActiveAdventEventId();
        var highestClearedCh = _store.GetHighestClearedMainChapterLocked(s);
        var todayJst = CurrentJstDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        s.EventQuestLastClearedJst ??= [];

        // Prune unstarted orderable event quests whose event is currently disabled/inactive.
        foreach (var q in s.Quests.ToList())
        {
            if (q.STT != (int)AoQuestState.Orderable || q.CC != 0) continue;
            if (!catalog.QuestsByDf.TryGetValue(q.DF, out var mm)) continue;
            if (mm.Group != (int)AoQuestGroup.Event || mm.Event <= 0 || mm.Event == 28) continue;
            if (!activeMap.TryGetValue(mm.Event, out var evRow)
                || (evRow.Kind == AoEventKind.Advent && mm.Event != activeAdventId)
                || highestClearedCh < Math.Max(0, evRow.MinMainChapter - 1))
            {
                pruneIfLockedOrderable(q.DF);
            }
        }

        foreach (var evRow in activeEvents)
        {
            // Mirror Story (EV=28) stays governed by HardModeUnlockChapter=31 in Quest.cs step 5.
            if (evRow.EventId == 28) continue;
            if (evRow.Kind == AoEventKind.Advent && evRow.EventId != activeAdventId) continue;
            if (highestClearedCh < Math.Max(0, evRow.MinMainChapter - 1)) continue;

            var evQuests = catalog.AllQuests
                .Where(q => q.Event == evRow.EventId && q.Group == (int)AoQuestGroup.Event && !q.Invisible)
                .OrderBy(q => q.Categ == (int)AoQuestCategory.EventSpecial ? 0 : 1)
                .ThenBy(q => q.QuestNo)
                .ThenBy(q => q.QuestSubNo)
                .ThenBy(q => q.Df)
                .ToList();

            foreach (var m in evQuests)
            {
                var prevOk = m.PrevQuestDf <= 0 || s.ClearedQuestDfs.Contains(m.PrevQuestDf);
                var sideReqsOk = !_store.Config.SideQuestPrerequisites.TryGetValue(m.Df, out var extraReqs)
                    || extraReqs.All(reqDf => reqDf <= 0 || s.ClearedQuestDfs.Contains(reqDf));
                var degreesOk = m.Unlocks.All(u => _degree.IsDegreeSatisfiedLocked(s, u.DegreeDf, u.Step));
                var onlineOk = !_worldRule.IsOnlineOnlyBlockedLocked(m, policy);
                if (!prevOk || !sideReqsOk || !degreesOk || !onlineOk)
                {
                    pruneIfLockedOrderable(m.Df);
                    continue;
                }

                // Daily cooldown for Event Extra (CATEG=8) when marked repeatable & cleared today (non-Advent score attacks stay replayable!)
                var onDailyCooldown = m.Categ == (int)AoQuestCategory.EventExtra
                    && evRow.Kind != AoEventKind.Advent
                    && m.Event == 14
                    && s.EventQuestLastClearedJst.TryGetValue(m.Df, out var lastDay)
                    && lastDay == todayJst;

                var targetStt = onDailyCooldown ? (int)AoQuestState.Impossible : (int)AoQuestState.Orderable;
                if (targetStt == (int)AoQuestState.Orderable || byDf.ContainsKey(m.Df))
                {
                    var d = upsertQuest(m, targetStt, (int)AoQuestStep.BeforeOrder);
                    if (d is not null && !string.IsNullOrEmpty(_store.Config.Global.EventDefaultTimeLimitJst))
                    {
                        d.TL = _store.Config.Global.EventDefaultTimeLimitJst;
                    }
                }
            }
        }
    }

    internal string ResolveBannerUrl(string baseOrigin, EventScheduleRow row)
    {
        var file = !string.IsNullOrWhiteSpace(row.BannerFile) ? row.BannerFile.Trim() : $"banner_ev_{row.EventId}.png";
        var langTag = _store.Loc.IsEnglish ? "en" : "jp";
        var prefixed = $"{langTag}_{file}";
        if (ResolveBannerFilePath(prefixed) is null)
        {
            prefixed = $"{langTag}_banner_ev_default.png";
        }
        return $"{baseOrigin}/banners/{prefixed}";
    }

    public List<ShopBannerData> BuildHomeBanners(string baseOrigin)
    {
        if (!_store.Config.Global.EnableHomeEventBanners) return [];
        var activeAdvent = GetActiveAdventEventId();
        var active = GetActiveEvents()
            .Where(e => e.ShowHomeBanner || (e.Kind == AoEventKind.Advent && e.EventId == activeAdvent))
            .OrderBy(e => e.Priority)
            .ThenBy(e => e.EventId)
            .ToList();

        return active.Select(ev => new ShopBannerData
        {
            IMG = ResolveBannerUrl(baseOrigin, ev),
            URL = string.Empty,
            ATTRS = ev.Kind == AoEventKind.Advent
                ? [new ShopBannerAttributeData { TYPE = (int)AoBannerAttributeType.Area, ID = ev.LinkedAreaId > 0 ? ev.LinkedAreaId : 90 }]
                : [new ShopBannerAttributeData { TYPE = (int)AoBannerAttributeType.Event, ID = ev.EventId }]
        }).ToList();
    }

    public BannerInfoData BuildBannerInfo(int category, string baseOrigin)
    {
        var active = GetActiveEvents();
        var list = new List<ShopBannerData>();

        if (category == (int)AoBannerCategory.GateMap)
        {
            var adv = active.FirstOrDefault(e => e.ShowGateMapBanner || e.Kind == AoEventKind.Advent);
            if (adv is not null)
            {
                list.Add(new ShopBannerData
                {
                    IMG = ResolveBannerUrl(baseOrigin, adv),
                    URL = string.Empty,
                    ATTRS = [new ShopBannerAttributeData { TYPE = (int)AoBannerAttributeType.Area, ID = adv.LinkedAreaId > 0 ? adv.LinkedAreaId : 90 }]
                });
            }
            return new BannerInfoData { bannerList = list };
        }

        if (category == (int)AoBannerCategory.EventList)
        {
            foreach (var ev in active.Where(e => e.EventId != 28))
            {
                list.Add(new ShopBannerData
                {
                    IMG = ResolveBannerUrl(baseOrigin, ev),
                    URL = string.Empty,
                    ATTRS = [new ShopBannerAttributeData { TYPE = (int)AoBannerAttributeType.Event, ID = ev.EventId }]
                });
            }
            return new BannerInfoData { bannerList = list };
        }

        // Home (1) or default: show Home-featured banners
        if (_store.Config.Global.EnableHomeEventBanners)
        {
            list.AddRange(BuildHomeBanners(baseOrigin));
        }
        return new BannerInfoData { bannerList = list };
    }
}
