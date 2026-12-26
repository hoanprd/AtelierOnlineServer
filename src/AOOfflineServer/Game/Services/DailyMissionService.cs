using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class DailyMissionService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;

    public DailyMissionService(PlayerStateStore store, IMasterDataRepository master)
    {
        _store = store;
        _master = master;
    }

    internal static string ResolveDailyResetDayKey(int resetHourJst, out int dayOfWeekDf, out string deadlineJstStr)
    {
        var clampedHour = Math.Clamp(resetHourJst, 0, 23);
        var jstNow = DateTime.UtcNow.AddHours(9);
        var logicalDate = jstNow.Hour < clampedHour ? jstNow.Date.AddDays(-1) : jstNow.Date;
        dayOfWeekDf = (int)logicalDate.DayOfWeek + 1; // Sunday=1 .. Saturday=7 (matches OG degree.json)
        deadlineJstStr = logicalDate.AddDays(1).AddHours(clampedHour).ToString("yyyy-MM-dd HH:mm:ss");
        return logicalDate.ToString("yyyy-MM-dd");
    }

    internal bool EnsureDailyMissionCurrentLocked(PlayerGameState s)
    {
        var dayKey = ResolveDailyResetDayKey(_store.Config.QuestChapterPolicy.DailyResetHourJst, out var dayDf, out _);
        s.DailyMission ??= new DailyMissionState();
        s.DailyMission.ProgressByNo ??= [];

        if (string.Equals(s.DailyMission.ResetDayKey, dayKey, StringComparison.Ordinal)
            && s.DailyMission.DayOfWeekDf == dayDf)
        {
            return false;
        }

        s.DailyMission.ResetDayKey = dayKey;
        s.DailyMission.DayOfWeekDf = dayDf;
        s.DailyMission.ProgressByNo.Clear();
        return true;
    }

    internal bool RecordDailyProgressLocked(PlayerGameState s, AoDailyMissionMetricKind metric, int delta = 1)
    {
        if (metric is AoDailyMissionMetricKind.None or AoDailyMissionMetricKind.DailyAllComplete || delta <= 0)
        {
            return false;
        }
        if (!s.ClearedQuestDfs.Contains(_store.Config.Global.TutorialCompleteQuestDf))
        {
            return false;
        }

        EnsureDailyMissionCurrentLocked(s);
        var dayDf = s.DailyMission.DayOfWeekDf;
        var todayRows = _store.Config.DailyMissionCatalog
            .Where(r => r.Enabled && r.DayOfWeekDf == dayDf)
            .OrderBy(r => r.MissionNo)
            .ToList();
        if (todayRows.Count == 0)
        {
            return false;
        }

        var rewardedAny = false;
        foreach (var row in todayRows)
        {
            if (row.MissionNo <= 0 || row.MetricKind != metric) continue;

            if (!s.DailyMission.ProgressByNo.TryGetValue(row.MissionNo, out var prog))
            {
                prog = new DailyMissionProgressState();
                s.DailyMission.ProgressByNo[row.MissionNo] = prog;
            }

            var border = Math.Max(1, row.Border);
            if (prog.Now < border)
            {
                prog.Now = Math.Min(border, prog.Now + delta);
            }

            if (prog.Now >= border && !prog.Granted)
            {
                prog.Granted = true;
                DeliverDailyMissionRewardToPresentBoxLocked(s, row);
                rewardedAny = true;
            }
        }

        var allCompleteRow = todayRows.FirstOrDefault(r =>
            r.MissionNo == 0 || r.MetricKind == AoDailyMissionMetricKind.DailyAllComplete);
        if (allCompleteRow is not null)
        {
            var subRows = todayRows.Where(r => r.MissionNo > 0).ToList();
            var completedCount = subRows.Count(r =>
                s.DailyMission.ProgressByNo.TryGetValue(r.MissionNo, out var p)
                && p.Now >= Math.Max(1, r.Border));
            var border0 = Math.Max(1, allCompleteRow.Border > 0 ? allCompleteRow.Border : subRows.Count);

            if (!s.DailyMission.ProgressByNo.TryGetValue(allCompleteRow.MissionNo, out var prog0))
            {
                prog0 = new DailyMissionProgressState();
                s.DailyMission.ProgressByNo[allCompleteRow.MissionNo] = prog0;
            }

            prog0.Now = Math.Min(border0, completedCount);
            if (prog0.Now >= border0 && !prog0.Granted)
            {
                prog0.Granted = true;
                DeliverDailyMissionRewardToPresentBoxLocked(s, allCompleteRow);
                rewardedAny = true;
            }
        }

        return rewardedAny;
    }

    internal void DeliverDailyMissionRewardToPresentBoxLocked(PlayerGameState s, DailyMissionRuleRow row)
    {
        if (row.RewardItems.Length == 0 && row.RewardWealth.Length == 0)
        {
            return;
        }

        s.Presents ??= [];
        var (itemLookup, _) = _master.GetItemMasterLookup();
        var (wealthNames, knownWealthDfs) = _master.GetWealthNameLookup();
        var epr = PlayerStateStore.ToJstString(DateTime.UtcNow.AddDays(30));
        var snd = PlayerStateStore.NowJstString();
        var msg = _store.LF("SRV_MSG_DAILY_DESC_FMT", "「{0}」の達成報酬です。", _store.L($"SRV_DAILY_{row.DayOfWeekDf}_{row.MissionNo}_NAME", row.Name));

        // OG PresentListItem.Init sums ITEM.CNT + WTH.CNT and dereferences CHR[0] whenever CHR != null,
        // so emit one PresentInfoData per reward entry with non-target arrays kept strictly null.
        foreach (var x in row.RewardItems)
        {
            if (x.Df <= 0 || x.Cnt <= 0) continue;
            var maxExistingPresentId = s.Presents.Count > 0 ? s.Presents.Max(p => p.ID) : 0;
            var nextId = Math.Max(++s.NextItemId, maxExistingPresentId + 1);
            s.NextItemId = nextId;

            var title = itemLookup.TryGetValue(x.Df, out var itemMeta) && !string.IsNullOrWhiteSpace(itemMeta.Name)
                ? _store.L($"MST_item_{x.Df}_NAME", itemMeta.Name)
                : _store.L("SRV_TTL_DAILY_REWARD", "デイリーミッション報酬");

            s.Presents.Add(new PresentInfoData
            {
                ID = nextId,
                TTL = title,
                MSG = msg,
                ICON = 0,
                EPR = epr,
                SND = snd,
                ITEM =
                [
                    new PresentItemInfoData
                    {
                        DF = x.Df,
                        CNT = x.Cnt,
                        QTY = Math.Max(1, x.Qty),
                        TRT = x.Trt
                    }
                ],
                WTH = null,
                CHR = null
            });
        }

        foreach (var x in row.RewardWealth)
        {
            if (x.Df <= 0 || x.Amt <= 0) continue;
            var maxExistingPresentId = s.Presents.Count > 0 ? s.Presents.Max(p => p.ID) : 0;
            var nextId = Math.Max(++s.NextItemId, maxExistingPresentId + 1);
            s.NextItemId = nextId;

            var title = wealthNames.TryGetValue(x.Df, out var wName) && !string.IsNullOrWhiteSpace(wName)
                ? _store.L($"MST_wealth_{x.Df}_NAME", wName)
                : _store.L("SRV_TTL_DAILY_REWARD", "デイリーミッション報酬");

            s.Presents.Add(new PresentInfoData
            {
                ID = nextId,
                TTL = title,
                MSG = msg,
                ICON = knownWealthDfs.Contains(x.Df) ? x.Df : 0,
                EPR = epr,
                SND = snd,
                ITEM = null,
                WTH =
                [
                    new PresentWealthInfoData
                    {
                        DF = x.Df,
                        CNT = x.Amt
                    }
                ],
                CHR = null
            });
        }
    }

    internal DailyMissionInfoData BuildDailyMissionLocked(PlayerGameState s)
    {
        ResolveDailyResetDayKey(_store.Config.QuestChapterPolicy.DailyResetHourJst, out var dayDf, out var deadlineJst);
        EnsureDailyMissionCurrentLocked(s);

        var rows = _store.Config.DailyMissionCatalog
            .Where(r => r.Enabled && r.DayOfWeekDf == s.DailyMission.DayOfWeekDf)
            .OrderBy(r => r.MissionNo)
            .ToList();

        var list = new List<DailyMissionItemData>(rows.Count);
        foreach (var r in rows)
        {
            var border = Math.Max(1, r.Border);
            s.DailyMission.ProgressByNo.TryGetValue(r.MissionNo, out var prog);
            var nowVal = Math.Clamp(prog?.Now ?? 0, 0, border);
            var granted = prog?.Granted == true && nowVal >= border ? 1 : 0;

            list.Add(new DailyMissionItemData
            {
                NO = r.MissionNo,
                BDR = border,
                NAME = _store.L($"SRV_DAILY_{r.DayOfWeekDf}_{r.MissionNo}_NAME", r.Name),
                DESC = _store.L($"SRV_DAILY_{r.DayOfWeekDf}_{r.MissionNo}_DESC", r.Desc),
                RWD_ITM = r.RewardItems
                    .Where(x => x.Df > 0 && x.Cnt > 0)
                    .Select(x => new RewardItemData
                    {
                        DF = x.Df,
                        CNT = x.Cnt,
                        QTY = Math.Max(1, x.Qty),
                        TRT = x.Trt
                    })
                    .ToArray(),
                RWD_WTH = r.RewardWealth
                    .Where(x => x.Df > 0 && x.Amt > 0)
                    .Select(x => new RewardWorthData
                    {
                        DF = x.Df,
                        CNT = x.Amt
                    })
                    .ToArray(),
                NOW = nowVal,
                GVN = granted,
                DLN = deadlineJst
            });
        }

        return new DailyMissionInfoData
        {
            DF = s.DailyMission.DayOfWeekDf > 0 ? s.DailyMission.DayOfWeekDf : dayDf,
            LST = list
        };
    }

    public DailyMissionInfoData BuildDailyMission(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (EnsureDailyMissionCurrentLocked(s))
            {
                _store.SaveLocked(acc.Id, s);
            }
            return BuildDailyMissionLocked(s);
        }
    }

    public (DailyMissionInfoData Dms, PresentListData Pnt, UnlockAreaListData Reg, UnlockGateListData Gt) GetCommonSyncState(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (_store.NormalizePresentsLocked(s))
            {
                _store.SaveLocked(acc.Id, s);
            }
            return (
                BuildDailyMissionLocked(s),
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                s.Areas,
                _store.BuildLocalizedGates(s.Gates)
            );
        }
    }

    internal bool ReconcileOnLoadLocked(PlayerAccount acc, PlayerGameState loaded) =>
        EnsureDailyMissionCurrentLocked(loaded);
}
