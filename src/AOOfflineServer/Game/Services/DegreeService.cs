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

    private const string DegreeRewardsInitMigrationToken = "degree_rewards_init_v1";
    private const string PresentExpireJst = "2099-12-31 23:59:59";
    private const int CatchUpMaxItemsPerMail = 5;

    public DegreeMissionInfoData[] BuildTitleMissions(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (EvaluateAndGrantDegreeRewardsLocked(s))
            {
                _store.SaveLocked(acc.Id, s);
            }
            var catalog = _master.GetMasterQuestCatalog();
            var rules = _store.Config.DegreeMissionRules;
            if (rules.Count == 0) return [];

            var hardUnlocked = _store.GetHighestClearedMainChapterLocked(s) >= _store.Config.QuestChapterPolicy.HardModeUnlockChapter;
            var granted = s.GrantedDegreeSteps ??= [];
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

                    var hasReward = r.RewardItems.Length > 0 || r.RewardWealth.Length > 0;
                    var isGiven = hasReward
                        ? granted.Contains(DegreeStepKey(r.DegreeDf, r.Step))
                        : cleared;

                    stepDtos[i] = new DegreeMissionStepData
                    {
                        STP = r.Step,
                        RTY = r.Rarity > 0 ? r.Rarity : (mStep?.Rty ?? 1),
                        BDR = r.Border,
                        NAME = sName,
                        DESC = sDesc,
                        CLR = cleared ? 1 : 0,
                        GVN = isGiven ? 1 : 0,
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

    internal void InitNewAccountLocked(PlayerGameState s)
    {
        s.AppliedMigrations ??= [];
        s.AppliedMigrations.Add(DegreeRewardsInitMigrationToken);
    }

    internal bool ReconcileOnLoadLocked(PlayerAccount acc, PlayerGameState s)
    {
        s.AppliedMigrations ??= [];
        if (s.AppliedMigrations.Contains(DegreeRewardsInitMigrationToken))
        {
            return false;
        }

        s.GrantedDegreeSteps ??= [];
        if (!s.ClearedQuestDfs.Contains(_store.Config.Global.TutorialCompleteQuestDf))
        {
            s.AppliedMigrations.Add(DegreeRewardsInitMigrationToken);
            return true;
        }

        var rules = _store.Config.DegreeMissionRules;
        var hardUnlocked = _store.GetHighestClearedMainChapterLocked(s) >= _store.Config.QuestChapterPolicy.HardModeUnlockChapter;
        var skillsById = _master.GetSkillMasterLookup().ById;
        var itemsByDf = _master.GetItemMasterLookup().ByDf;
        var (wealthNames, knownWealthDfs) = _master.GetWealthNameLookup();

        var wealthTotals = new Dictionary<int, long>();
        var itemTotals = new Dictionary<(int Df, int Qty, int Trt), int>();
        var clearedCount = 0;

        foreach (var r in rules.OrderBy(x => x.DegreeDf).ThenBy(x => x.Step))
        {
            if (r.RewardItems.Length == 0 && r.RewardWealth.Length == 0) continue;
            if (r.DegreeDf == 1001 && !hardUnlocked) continue;
            var key = DegreeStepKey(r.DegreeDf, r.Step);
            if (s.GrantedDegreeSteps.Contains(key)) continue;
            if (EvaluateMetricLocked(s, r) < r.Border) continue;

            s.GrantedDegreeSteps.Add(key);
            clearedCount++;

            foreach (var w in r.RewardWealth)
            {
                if (w.Df <= 0 || w.Amt <= 0) continue;
                wealthTotals[w.Df] = wealthTotals.GetValueOrDefault(w.Df, 0L) + w.Amt;
            }
            foreach (var x in r.RewardItems)
            {
                if (x.Df <= 0 || x.Cnt <= 0) continue;
                var validTrt = x.Trt > 0 && skillsById.ContainsKey(x.Trt) ? x.Trt : 0;
                var safeQty = Math.Max(1, x.Qty);
                var itemKey = (x.Df, safeQty, validTrt);
                itemTotals[itemKey] = itemTotals.GetValueOrDefault(itemKey, 0) + x.Cnt;
            }
        }

        if (clearedCount > 0)
        {
            s.Presents ??= [];
            var snd = PlayerStateStore.NowJstString();
            var fallbackTtl = _store.L("SRV_TTL_DEGREE_CATCHUP", "称号報酬（一括付与）");
            var msg = _store.LF("SRV_MSG_DEGREE_CATCHUP_FMT", "達成済みの称号 {0} 件分の報酬です。", clearedCount);

            foreach (var kv in wealthTotals.OrderBy(k => k.Key))
            {
                var amt = (int)Math.Min(PlayerStateStore.MaxWealthAmount, kv.Value);
                if (amt <= 0) continue;
                wealthNames.TryGetValue(kv.Key, out var wn);
                var ttl = _store.L($"MST_wealth_{kv.Key}_NAME", !string.IsNullOrEmpty(wn) ? wn : fallbackTtl);
                s.Presents.Add(new PresentInfoData
                {
                    ID = NextPresentIdLocked(s),
                    TTL = ttl,
                    MSG = msg,
                    ICON = knownWealthDfs.Contains(kv.Key) ? kv.Key : 0,
                    EPR = PresentExpireJst,
                    SND = snd,
                    ITEM = null,
                    WTH = [new PresentWealthInfoData { DF = kv.Key, CNT = amt }],
                    CHR = null
                });
            }

            foreach (var kv in itemTotals.OrderBy(k => k.Key.Df).ThenBy(k => k.Key.Qty).ThenBy(k => k.Key.Trt))
            {
                var (df, qty, trt) = kv.Key;
                var remaining = kv.Value;
                itemsByDf.TryGetValue(df, out var im);
                var ttl = _store.L($"MST_item_{df}_NAME", !string.IsNullOrEmpty(im?.Name) ? im.Name : fallbackTtl);
                while (remaining > 0)
                {
                    var chunk = Math.Min(CatchUpMaxItemsPerMail, remaining);
                    remaining -= chunk;
                    s.Presents.Add(new PresentInfoData
                    {
                        ID = NextPresentIdLocked(s),
                        TTL = ttl,
                        MSG = msg,
                        ICON = 0,
                        EPR = PresentExpireJst,
                        SND = snd,
                        ITEM = [new PresentItemInfoData { DF = df, CNT = chunk, QTY = qty, TRT = trt }],
                        WTH = null,
                        CHR = null
                    });
                }
            }
        }

        s.AppliedMigrations.Add(DegreeRewardsInitMigrationToken);
        return true;
    }

    internal bool EvaluateAndGrantDegreeRewardsLocked(PlayerGameState s)
    {
        if (!s.ClearedQuestDfs.Contains(_store.Config.Global.TutorialCompleteQuestDf))
        {
            return false;
        }
        var rules = _store.Config.DegreeMissionRules;
        if (rules.Count == 0)
        {
            return false;
        }

        s.GrantedDegreeSteps ??= [];
        var hardUnlocked = _store.GetHighestClearedMainChapterLocked(s) >= _store.Config.QuestChapterPolicy.HardModeUnlockChapter;
        var changed = false;

        MasterQuestCatalog? catalog = null;
        Dictionary<int, SkillMasterMeta>? skillsById = null;
        Dictionary<int, ItemMasterData>? itemsByDf = null;
        Dictionary<int, string>? wealthNames = null;
        HashSet<int>? knownWealthDfs = null;

        foreach (var r in rules.OrderBy(x => x.DegreeDf).ThenBy(x => x.Step))
        {
            if (r.RewardItems.Length == 0 && r.RewardWealth.Length == 0) continue;
            if (r.DegreeDf == 1001 && !hardUnlocked) continue;
            var key = DegreeStepKey(r.DegreeDf, r.Step);
            if (s.GrantedDegreeSteps.Contains(key)) continue;
            if (EvaluateMetricLocked(s, r) < r.Border) continue;

            // Mark granted BEFORE appending presents for idempotency.
            s.GrantedDegreeSteps.Add(key);

            catalog ??= _master.GetMasterQuestCatalog();
            skillsById ??= _master.GetSkillMasterLookup().ById;
            itemsByDf ??= _master.GetItemMasterLookup().ByDf;
            if (wealthNames is null || knownWealthDfs is null)
            {
                (wealthNames, knownWealthDfs) = _master.GetWealthNameLookup();
            }

            DeliverDegreeRewardToPresentBoxLocked(s, r, catalog, skillsById, itemsByDf, wealthNames, knownWealthDfs);
            changed = true;
        }

        return changed;
    }

    private void DeliverDegreeRewardToPresentBoxLocked(
        PlayerGameState s,
        DegreeMissionRuleRow r,
        MasterQuestCatalog catalog,
        Dictionary<int, SkillMasterMeta> skillsById,
        Dictionary<int, ItemMasterData> itemsByDf,
        Dictionary<int, string> wealthNames,
        HashSet<int> knownWealthDfs)
    {
        s.Presents ??= [];
        catalog.DegreesByKey.TryGetValue((r.DegreeDf, r.Step), out var mStep);
        var titleName = ResolveDegreeDisplayName(r, mStep);
        var msg = _store.LF("SRV_MSG_DEGREE_DESC_FMT", "称号「{0}」の達成報酬です。", titleName);
        var fallbackTtl = _store.L("SRV_TTL_DEGREE_REWARD", "称号ミッション報酬");
        var snd = PlayerStateStore.NowJstString();

        // OG Pitfalls #24/#33: strictly 1:1 split per reward entry; unused arrays MUST be null.
        foreach (var x in r.RewardItems)
        {
            if (x.Df <= 0 || x.Cnt <= 0) continue;
            var validTrt = x.Trt > 0 && skillsById.ContainsKey(x.Trt) ? x.Trt : 0;
            itemsByDf.TryGetValue(x.Df, out var im);
            var ttl = _store.L($"MST_item_{x.Df}_NAME", !string.IsNullOrEmpty(im?.Name) ? im.Name : fallbackTtl);
            s.Presents.Add(new PresentInfoData
            {
                ID = NextPresentIdLocked(s),
                TTL = ttl,
                MSG = msg,
                ICON = 0,
                EPR = PresentExpireJst,
                SND = snd,
                ITEM = [new PresentItemInfoData { DF = x.Df, CNT = x.Cnt, QTY = Math.Max(1, x.Qty), TRT = validTrt }],
                WTH = null,
                CHR = null
            });
        }

        foreach (var w in r.RewardWealth)
        {
            if (w.Df <= 0 || w.Amt <= 0) continue;
            wealthNames.TryGetValue(w.Df, out var wn);
            var ttl = _store.L($"MST_wealth_{w.Df}_NAME", !string.IsNullOrEmpty(wn) ? wn : fallbackTtl);
            s.Presents.Add(new PresentInfoData
            {
                ID = NextPresentIdLocked(s),
                TTL = ttl,
                MSG = msg,
                ICON = knownWealthDfs.Contains(w.Df) ? w.Df : 0,
                EPR = PresentExpireJst,
                SND = snd,
                ITEM = null,
                WTH = [new PresentWealthInfoData { DF = w.Df, CNT = w.Amt }],
                CHR = null
            });
        }
    }

    private string ResolveDegreeDisplayName(DegreeMissionRuleRow r, MasterDegreeEntry? mStep)
    {
        if (!string.IsNullOrEmpty(r.NameOverride))
        {
            return r.NameOverride;
        }
        if (mStep is not null)
        {
            var locKey = mStep.IsMultiRow
                ? $"MST_degree_{mStep.Df}_r{mStep.RowIndex}_NAME"
                : $"MST_degree_{mStep.Df}_NAME";
            var fallback = string.IsNullOrEmpty(mStep.Name) ? $"Degree {r.DegreeDf}" : mStep.Name;
            return _store.L(locKey, fallback);
        }
        return $"Degree {r.DegreeDf}";
    }

    private static string DegreeStepKey(int degreeDf, int step) => $"{degreeDf}:{step}";

    private static long NextPresentIdLocked(PlayerGameState s)
    {
        s.Presents ??= [];
        var maxExisting = s.Presents.Count > 0 ? s.Presents.Max(p => p.ID) : 0;
        var nextId = Math.Max(++s.NextItemId, maxExisting + 1);
        s.NextItemId = nextId;
        return nextId;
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
