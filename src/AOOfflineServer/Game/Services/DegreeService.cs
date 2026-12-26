using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class DegreeService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;

    public DegreeService(PlayerStateStore store, IMasterDataRepository master)
    {
        _store = store;
        _master = master;
    }

    public DegreeMissionInfoData[] BuildTitleMissions(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var catalog = _master.GetMasterQuestCatalog();
            var rules = _store.Config.DegreeMissionRules;
            if (rules.Count == 0) return [];

            var hardUnlocked = _store.GetHighestClearedMainChapterLocked(s) >= _store.Config.QuestChapterPolicy.HardModeUnlockChapter;
            var list = new List<DegreeMissionInfoData>();
            foreach (var grp in rules.GroupBy(r => r.DegreeDf).OrderBy(g => g.Key))
            {
                var df = grp.Key;
                if (df == 1001 && !hardUnlocked) continue;
                var ordered = grp.OrderBy(r => r.Step).ToList();

                var stepDtos = new DegreeMissionStepData[ordered.Count];
                DegreeMissionRuleRow? currentRule = null;
                var achievedStep = 0;

                for (var i = 0; i < ordered.Count; i++)
                {
                    var r = ordered[i];
                    var stepNow = EvaluateMetricLocked(s, r);
                    var cleared = stepNow >= r.Border;
                    if (cleared)
                    {
                        achievedStep = Math.Max(achievedStep, r.Step);
                    }
                    else
                    {
                        currentRule ??= r;
                    }

                    catalog.DegreesByKey.TryGetValue((r.DegreeDf, r.Step), out var mStep);
                    var sName = !string.IsNullOrEmpty(r.NameOverride) ? r.NameOverride : mStep?.Name ?? $"Degree {r.DegreeDf}";
                    var sDesc = !string.IsNullOrEmpty(r.DescOverride) ? r.DescOverride : mStep?.Desc ?? string.Empty;

                    stepDtos[i] = new DegreeMissionStepData
                    {
                        STP = r.Step,
                        RTY = r.Rarity > 0 ? r.Rarity : (mStep?.Rty ?? 1),
                        BDR = r.Border,
                        NAME = sName,
                        DESC = sDesc,
                        CLR = cleared ? 1 : 0,
                        GVN = cleared ? 1 : 0,
                        RWD_ITM = ToRewardItems(r.RewardItems),
                        RWD_WTH = ToRewardWealth(r.RewardWealth)
                    };
                }

                var activeRule = currentRule ?? ordered[^1];
                var activeIdx = ordered.IndexOf(activeRule);
                var prevBorder = activeIdx > 0 ? ordered[activeIdx - 1].Border : 0;
                var allDone = currentRule is null;
                var activeNow = EvaluateMetricLocked(s, activeRule);
                var displayCnt = allDone ? activeRule.Border : activeNow;
                var cmpPct = activeRule.Border > 0
                    ? Math.Clamp(activeNow * 100 / activeRule.Border, 0, 100)
                    : (allDone ? 100 : 0);

                catalog.DegreesByKey.TryGetValue((activeRule.DegreeDf, activeRule.Step), out var mTop);
                var topName = !string.IsNullOrEmpty(activeRule.NameOverride) ? activeRule.NameOverride : mTop?.Name ?? $"Degree {df}";
                var topDesc = !string.IsNullOrEmpty(activeRule.DescOverride) ? activeRule.DescOverride : mTop?.Desc ?? string.Empty;

                // Client contract (verified in exportAOJP.c):
                // NOW = achieved step index (checked against UNLOCK[].STP in QuestUnlockCondition__Init & MissionDifficultyMarkList__SetStep)
                // NXT = active/next step index (passed to MasterDegree__Find(DF, NXT); DegreeMissionInfo__IsAchieve checks NOW == NXT)
                // CNT = current progress count displayed in "{CNT}/{BDR}" and progress bar; CMP = percentage fallback when BDR <= 0.
                list.Add(new DegreeMissionInfoData
                {
                    DF = df,
                    NOW = achievedStep,
                    NXT = activeRule.Step,
                    BAS = prevBorder,
                    BDR = activeRule.Border,
                    CMP = cmpPct,
                    CNT = displayCnt,
                    TYP = mTop is not null && mTop.Typ > 0 ? mTop.Typ : (int)activeRule.MissionType,
                    RTY = activeRule.Rarity > 0 ? activeRule.Rarity : (mTop?.Rty ?? 1),
                    NAME = topName,
                    DESC = topDesc,
                    RWD_ITM = ToRewardItems(activeRule.RewardItems),
                    RWD_WTH = ToRewardWealth(activeRule.RewardWealth),
                    STPS = stepDtos
                });
            }

            return list.ToArray();
        }
    }

    public FlagInfoData GetFlags(PlayerAccount acc, int[]? filterDfs)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var list = new List<UnlockFlagData>();
            if (filterDfs is { Length: > 0 })
            {
                foreach (var df in filterDfs.Distinct())
                {
                    list.Add(new UnlockFlagData
                    {
                        flag_df = df,
                        flag_vl = s.UnlockedFlags.GetValueOrDefault(df, 0)
                    });
                }
            }
            else
            {
                foreach (var kv in s.UnlockedFlags.OrderBy(k => k.Key))
                {
                    if (kv.Value <= 0) continue;
                    list.Add(new UnlockFlagData
                    {
                        flag_df = kv.Key,
                        flag_vl = kv.Value
                    });
                }
            }

            return new FlagInfoData { flags = list };
        }
    }

    internal bool IsDegreeSatisfiedLocked(PlayerGameState s, int degreeDf, int requiredStep)
    {
        var rulesForDeg = _store.Config.DegreeMissionRules
            .Where(r => r.DegreeDf == degreeDf)
            .OrderBy(r => r.Step)
            .ToList();
        if (rulesForDeg.Count == 0) return false;

        var exact = rulesForDeg.Where(r => r.Step == requiredStep).ToList();
        var toCheck = exact.Count > 0
            ? exact
            : rulesForDeg.Where(r => r.Step <= requiredStep).ToList();
        if (toCheck.Count == 0) return false;

        return toCheck.All(r => EvaluateMetricLocked(s, r) >= r.Border);
    }

    internal int EvaluateMetricLocked(PlayerGameState s, DegreeMissionRuleRow rule) =>
        rule.MetricKind switch
        {
            AoDegreeMetricKind.KeySideQuestsCleared => CountKeySideQuestsClearedLocked(s, rule.TargetParam),
            AoDegreeMetricKind.BattleWinCount => s.Stats.BattleWinCount,
            AoDegreeMetricKind.AlchemyLevel => Math.Max(1, s.Alchemy.LV),
            AoDegreeMetricKind.OwnedCharaLevel => s.Party.MMB?.FirstOrDefault(m => m.DF == rule.TargetParam)?.LV ?? 0,
            AoDegreeMetricKind.CharaOwned => (s.Party.MMB?.Any(m => m.DF == rule.TargetParam) ?? false) ? 1 : 0,
            AoDegreeMetricKind.ClearedQuestCount => s.ClearedQuestDfs.Count,
            AoDegreeMetricKind.EnemyKillCount => s.Stats.TotalKillCount,
            AoDegreeMetricKind.GatherCount => s.Stats.TotalGatherCount,
            AoDegreeMetricKind.AlchemyCraftCount => s.Stats.TotalAlchemyCount,
            AoDegreeMetricKind.SpecificQuestCleared => s.ClearedQuestDfs.Contains(rule.TargetParam) ? 1 : 0,
            AoDegreeMetricKind.FlagSet => s.UnlockedFlags.GetValueOrDefault(rule.TargetParam, 0) > 0 ? 1 : 0,
            AoDegreeMetricKind.EnemyKindKillCount => s.Stats.KillsByEnemyKind.GetValueOrDefault(rule.TargetParam, 0),
            AoDegreeMetricKind.AcademyPoints => PlayerStateStore.GetWealthAmountLocked(s, (int)AoWealthType.AcademyPoint),
            AoDegreeMetricKind.SpecificEnemyKillCount => s.Stats.KillsByEnemyDf?.GetValueOrDefault(rule.TargetParam, 0) ?? 0,
            _ => 0
        };

    internal int CountKeySideQuestsClearedLocked(PlayerGameState s, int keyQuestValue)
    {
        var catalog = _master.GetMasterQuestCatalog();
        var count = 0;
        foreach (var q in catalog.AllQuests)
        {
            if (q.KeyQuest == keyQuestValue && s.ClearedQuestDfs.Contains(q.Df))
            {
                count++;
            }
        }
        return count;
    }

    internal static RewardItemData[] ToRewardItems((int Df, int Cnt, int Qty, int Trt)[] items) =>
        items.Length == 0
            ? []
            : items.Select(x => new RewardItemData { DF = x.Df, CNT = x.Cnt, QTY = x.Qty, TRT = x.Trt }).ToArray();

    internal static RewardWorthData[] ToRewardWealth((int Df, int Amt)[] wth) =>
        wth.Length == 0
            ? []
            : wth.Select(x => new RewardWorthData { DF = x.Df, CNT = x.Amt }).ToArray();
}
