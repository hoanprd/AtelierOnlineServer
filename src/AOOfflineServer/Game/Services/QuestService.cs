using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class QuestService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly EquipmentService _equipment;
    private readonly DailyMissionService _dailyMission;
    private readonly DegreeService _degree;
    private readonly GrowService _grow;
    private readonly EventService _event;
    private readonly RecipeService _recipe;
    private readonly WorldRuleService _worldRule;

    public QuestService(PlayerStateStore store, IMasterDataRepository master, EquipmentService equipment, DailyMissionService dailyMission, DegreeService degree, GrowService grow, EventService @event, RecipeService recipe, WorldRuleService worldRule)
    {
        _store = store;
        _master = master;
        _equipment = equipment;
        _dailyMission = dailyMission;
        _degree = degree;
        _grow = grow;
        _event = @event;
        _recipe = recipe;
        _worldRule = worldRule;
    }

    internal bool BackfillQuestProgressLocked(PlayerGameState s, GameConfigSnapshot snap)
    {
        var changed = false;
        var catalog = _master.GetMasterQuestCatalog();

        if (_recipe.ReconcileRecipesLocked(s)) changed = true;

        foreach (var q in s.Quests)
        {
            if (q.STT == (int)AoQuestState.Achieve || q.CLR == 1)
            {
                if (s.ClearedQuestDfs.Add(q.DF)) changed = true;
                if (!s.QuestClearCounts.ContainsKey(q.DF))
                {
                    s.QuestClearCounts[q.DF] = Math.Max(1, q.CC);
                    changed = true;
                }
            }
            if (catalog.QuestsByDf.TryGetValue(q.DF, out var m))
            {
                var beforeDesc = q.DESC;
                var beforeTl = q.TL;
                var cc = Math.Max(q.CC, s.QuestClearCounts.GetValueOrDefault(q.DF, 0));
                var lc = string.IsNullOrEmpty(q.LC) ? s.QuestLastClearedJst.GetValueOrDefault(q.DF, string.Empty) : q.LC;
                MasterQuestCatalog.BuildQuestDetail(m, q.STT, q.STP, cc, lc, q);
                if (!string.Equals(beforeDesc, q.DESC, StringComparison.Ordinal)
                    || !string.Equals(beforeTl, q.TL, StringComparison.Ordinal))
                {
                    changed = true;
                }
            }
            else if (!string.IsNullOrEmpty(q.TL) && !DateTime.TryParse(q.TL, out _))
            {
                q.TL = string.Empty;
                changed = true;
            }
        }

        foreach (var clearedDf in s.ClearedQuestDfs)
        {
            if (catalog.QuestsByDf.TryGetValue(clearedDf, out var m))
            {
                foreach (var flg in m.FlagsOn)
                {
                    if (s.UnlockedFlags.GetValueOrDefault(flg, 0) <= 0)
                    {
                        s.UnlockedFlags[flg] = 1;
                        changed = true;
                    }
                }
            }
        }

        return changed;
    }

    internal List<QuestDetailData> ReconcileQuestsAndDegreesLocked(PlayerGameState s)
    {
        var delta = new List<QuestDetailData>();
        var catalog = _master.GetMasterQuestCatalog();
        var policy = _store.Config.QuestChapterPolicy;
        var byDf = s.Quests.ToDictionary(q => q.DF);
        _worldRule.SyncUnlockedAreasLocked(s);

        QuestDetailData? UpsertQuest(MasterQuestEntry m, int targetStt, int targetStp)
        {
            if (byDf.TryGetValue(m.Df, out var existing))
            {
                var sttBefore = existing.STT;
                var cc = Math.Max(existing.CC, s.QuestClearCounts.GetValueOrDefault(m.Df, 0));
                var lc = string.IsNullOrEmpty(existing.LC)
                    ? s.QuestLastClearedJst.GetValueOrDefault(m.Df, string.Empty)
                    : existing.LC;

                MasterQuestCatalog.BuildQuestDetail(m, existing.STT, existing.STP, cc, lc, existing);

                if (existing.STT == (int)AoQuestState.Impossible && targetStt == (int)AoQuestState.Orderable)
                {
                    existing.STT = (int)AoQuestState.Orderable;
                    existing.STP = (int)AoQuestStep.BeforeOrder;
                    existing.CLR = 0;
                    delta.Add(existing);
                }
                else if (existing.STT == (int)AoQuestState.Orderable && targetStt == (int)AoQuestState.Impossible)
                {
                    existing.STT = (int)AoQuestState.Impossible;
                    existing.STP = (int)AoQuestStep.BeforeOrder;
                    delta.Add(existing);
                }
                else if (existing.STT != sttBefore)
                {
                    delta.Add(existing);
                }
                return existing;
            }

            var isCleared = s.ClearedQuestDfs.Contains(m.Df) && !IsRepeatableQuestLocked(m.Df);
            var stt = isCleared ? (int)AoQuestState.Achieve : targetStt;
            var stp = isCleared ? (int)AoQuestStep.OnAchieve : targetStp;
            var detail = MasterQuestCatalog.BuildQuestDetail(
                m,
                stt,
                stp,
                s.QuestClearCounts.GetValueOrDefault(m.Df, 0),
                s.QuestLastClearedJst.GetValueOrDefault(m.Df, string.Empty));
            s.Quests.Add(detail);
            byDf[detail.DF] = detail;
            delta.Add(detail);
            return detail;
        }

        void PruneIfLockedOrderable(int df)
        {
            if (byDf.TryGetValue(df, out var oldQ) && oldQ.STT == (int)AoQuestState.Orderable && oldQ.CC == 0)
            {
                s.Quests.Remove(oldQ);
                byDf.Remove(oldQ.DF);
            }
        }

        void PruneIfLockedMain(int df, bool prevMissing)
        {
            if (byDf.TryGetValue(df, out var oldQ)
                && (oldQ.STT == (int)AoQuestState.Impossible
                    || (oldQ.STT == (int)AoQuestState.Orderable && oldQ.CC == 0)
                    // Auto-heal saves that prematurely started 100004005 due to OG JP master/quest.json QUEST_NO=0 typo.
                    || (df == 100004005 && prevMissing && oldQ.STT == (int)AoQuestState.Ordering && oldQ.CC == 0 && oldQ.CLR == 0)))
            {
                s.Quests.Remove(oldQ);
                byDf.Remove(oldQ.DF);
            }
        }

        // 1. Main quests (CATEG = 1): omit locked Main quests until prev + unlock Degrees are satisfied,
        // so QuestMainListView computes Clamp(Max(reachedChapters) + 1) cleanly without exposing Ch.(N+1).
        foreach (var m in catalog.AllQuests
            .Where(q => q.Categ == (int)AoQuestCategory.Main && !q.Invisible && q.Chapter >= 1 && q.Chapter <= policy.MaxImplementedMainChapter)
            .OrderBy(q => q.Chapter).ThenBy(q => q.Df))
        {
            if (m.PrevQuestDf > 0 && !s.ClearedQuestDfs.Contains(m.PrevQuestDf))
            {
                PruneIfLockedMain(m.Df, prevMissing: true);
                continue;
            }

            var degreesOk = m.Unlocks.All(u => _degree.IsDegreeSatisfiedLocked(s, u.DegreeDf, u.Step));
            var onlineOk = !_worldRule.IsOnlineOnlyBlockedLocked(m, policy);
            if (!degreesOk || !onlineOk)
            {
                PruneIfLockedMain(m.Df, prevMissing: false);
                continue;
            }
            UpsertQuest(m, (int)AoQuestState.Orderable, (int)AoQuestStep.BeforeOrder);
        }

        // 2. Side quests (CATEG = 2): enforce both intra-chain PrevQuestDf and SideQuestPrerequisite.csv
        // so locked chains remain omitted until unlocked (showing OG padlocks in QuestListView).
        foreach (var m in catalog.AllQuests
            .Where(q => q.Categ == (int)AoQuestCategory.Side && !q.Invisible && q.Chapter >= 1 && q.Chapter <= policy.MaxImplementedSideChapter)
            .OrderBy(q => q.Chapter).ThenBy(q => q.QuestNo).ThenBy(q => q.QuestSubNo).ThenBy(q => q.Df))
        {
            var prevOk = m.PrevQuestDf <= 0 || s.ClearedQuestDfs.Contains(m.PrevQuestDf);
            var sideReqsOk = !_store.Config.SideQuestPrerequisites.TryGetValue(m.Df, out var extraReqs)
                || extraReqs.All(reqDf => reqDf <= 0 || s.ClearedQuestDfs.Contains(reqDf));
            var degreesOk = m.Unlocks.All(u => _degree.IsDegreeSatisfiedLocked(s, u.DegreeDf, u.Step));
            var onlineOk = !_worldRule.IsOnlineOnlyBlockedLocked(m, policy);
            if (!prevOk || !sideReqsOk || !degreesOk || !onlineOk)
            {
                PruneIfLockedOrderable(m.Df);
                continue;
            }
            UpsertQuest(m, (int)AoQuestState.Orderable, (int)AoQuestStep.BeforeOrder);
        }

        // 3. Character quests (CATEG = 5; unlocked after tutorial clear 100001001)
        if (policy.EnableCharaQuests && s.ClearedQuestDfs.Contains(_store.Config.Global.TutorialCompleteQuestDf))
        {
            var ownedCharas = (s.Party.MMB ?? []).Select(p => p.DF).ToHashSet();
            foreach (var m in catalog.AllQuests
                .Where(q => q.Categ == (int)AoQuestCategory.Chara && !q.Invisible && ownedCharas.Contains(q.Chara))
                .OrderBy(q => q.Chara).ThenBy(q => q.QuestNo).ThenBy(q => q.QuestSubNo).ThenBy(q => q.Df))
            {
                if (m.PrevQuestDf > 0 && !s.ClearedQuestDfs.Contains(m.PrevQuestDf)) continue;

                var degreesOk = m.Unlocks.All(u => _degree.IsDegreeSatisfiedLocked(s, u.DegreeDf, u.Step));
                var onlineOk = !_worldRule.IsOnlineOnlyBlockedLocked(m, policy);
                var targetStt = (degreesOk && onlineOk) ? (int)AoQuestState.Orderable : (int)AoQuestState.Impossible;
                if (targetStt == (int)AoQuestState.Orderable || byDf.ContainsKey(m.Df))
                {
                    UpsertQuest(m, targetStt, (int)AoQuestStep.BeforeOrder);
                }
            }
        }
        else
        {
            foreach (var charaDf in s.Quests
                .Where(q => q.CATEG == (int)AoQuestCategory.Chara && q.STT == (int)AoQuestState.Orderable && q.CC == 0)
                .Select(q => q.DF)
                .ToList())
            {
                PruneIfLockedOrderable(charaDf);
            }
        }

        // 4. Commission / Special / Official Exam pool (CommissionPool.csv)
        var highestUnlockedMainCh = Math.Max(1, s.Quests
            .Where(q => q.CATEG == (int)AoQuestCategory.Main && q.STT >= (int)AoQuestState.Orderable)
            .Select(q => catalog.QuestsByDf.TryGetValue(q.DF, out var mm) ? mm.Chapter : 1)
            .DefaultIfEmpty(1)
            .Max());

        foreach (var poolRow in _store.Config.CommissionPool.OrderBy(r => r.SortOrder))
        {
            if (!poolRow.Enabled
                || !catalog.QuestsByDf.TryGetValue(poolRow.QuestDf, out var m)
                || m.Invisible
                || (m.Categ == (int)AoQuestCategory.SubExtra && !policy.EnableOfficialExams)
                || poolRow.UnlockMainChapter > highestUnlockedMainCh
                || (poolRow.UnlockQuestDf > 0 && !s.ClearedQuestDfs.Contains(poolRow.UnlockQuestDf)))
            {
                PruneIfLockedOrderable(poolRow.QuestDf);
                continue;
            }

            var todayJst = DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd");
            s.ExamLastAttemptJst ??= [];
            var examOnCooldown = poolRow.Cycle == AoCommissionCycle.Daily
                && m.Categ == (int)AoQuestCategory.SubExtra
                && s.ExamLastAttemptJst.TryGetValue(poolRow.QuestDf, out var lastExamDay)
                && lastExamDay == todayJst;
            var targetStt = (_worldRule.IsOnlineOnlyBlockedLocked(m, policy) || examOnCooldown)
                ? (int)AoQuestState.Impossible
                : (int)AoQuestState.Orderable;
            if (targetStt == (int)AoQuestState.Orderable || byDf.ContainsKey(m.Df))
            {
                UpsertQuest(m, targetStt, (int)AoQuestStep.BeforeOrder);
            }
        }

        // 5. Mirror Story & Mirror Rematches (EVENT = 28: 800028001..800028120 linear, 800028988..998 via SideQuestPrerequisite.csv)
        var hardUnlocked = _store.GetHighestClearedMainChapterLocked(s) >= policy.HardModeUnlockChapter;
        if (hardUnlocked)
        {
            foreach (var m in catalog.AllQuests
                .Where(q => q.Event == 28 && !q.Invisible)
                .OrderBy(q => q.Df))
            {
                var prevOk = m.PrevQuestDf <= 0 || s.ClearedQuestDfs.Contains(m.PrevQuestDf);
                var sideReqsOk = !_store.Config.SideQuestPrerequisites.TryGetValue(m.Df, out var extraReqs)
                    || extraReqs.All(reqDf => reqDf <= 0 || s.ClearedQuestDfs.Contains(reqDf));
                var degreesOk = m.Unlocks.All(u => _degree.IsDegreeSatisfiedLocked(s, u.DegreeDf, u.Step));
                var onlineOk = !_worldRule.IsOnlineOnlyBlockedLocked(m, policy);
                if (!prevOk || !sideReqsOk || !degreesOk || !onlineOk)
                {
                    PruneIfLockedOrderable(m.Df);
                    continue;
                }
                UpsertQuest(m, (int)AoQuestState.Orderable, (int)AoQuestStep.BeforeOrder);
            }
        }
        else
        {
            foreach (var mDf in s.Quests
                .Where(q => catalog.QuestsByDf.TryGetValue(q.DF, out var mm) && mm.Event == 28 && q.STT == (int)AoQuestState.Orderable && q.CC == 0)
                .Select(q => q.DF)
                .ToList())
            {
                PruneIfLockedOrderable(mDf);
            }
        }

        // 6. Extra Quests (GROUP = Extra, 850001001..850003001; exclude debug entries without >= 850001000)
        if (hardUnlocked)
        {
            foreach (var m in catalog.AllQuests
                .Where(q => q.Group == (int)AoQuestGroup.Extra && !q.Invisible && q.Df >= 850001000 && catalog.ExtraByQuestDf.ContainsKey(q.Df))
                .OrderBy(q => q.Df))
            {
                var onlineOk = !_worldRule.IsOnlineOnlyBlockedLocked(m, policy);
                if (!onlineOk)
                {
                    PruneIfLockedOrderable(m.Df);
                    continue;
                }
                UpsertQuest(m, (int)AoQuestState.Orderable, (int)AoQuestStep.BeforeOrder);
            }
        }
        else
        {
            foreach (var eDf in s.Quests
                .Where(q => q.DF >= 850001000 && q.DF < 860000000 && q.STT == (int)AoQuestState.Orderable && q.CC == 0)
                .Select(q => q.DF)
                .ToList())
            {
                PruneIfLockedOrderable(eDf);
            }
        }

        // 7. Scheduled Events (GROUP = Event, EV != 28; driven by EventSchedule.csv + GMTool runtime overrides)
        _event.ReconcileEventQuestsLocked(s, catalog, policy, byDf, delta, UpsertQuest, PruneIfLockedOrderable);

        return delta;
    }

    internal bool IsRepeatableQuestLocked(int questDf)
    {
        if ((questDf >= 800028988 && questDf <= 800028998)
            || (questDf >= 850001000 && questDf < 860000000)
            || _store.Config.CommissionPool.Any(c => c.QuestDf == questDf && c.Repeatable && c.Enabled))
        {
            return true;
        }
        if (_master.GetMasterQuestCatalog().QuestsByDf.TryGetValue(questDf, out var m)
            && m.Group == (int)AoQuestGroup.Event
            && m.Event != 28
            && m.Categ is (int)AoQuestCategory.EventNormal or (int)AoQuestCategory.EventExtra)
        {
            return true;
        }
        return false;
    }

    internal int GetQuestGroupLocked(int questDf)
    {
        if (_master.GetMasterQuestCatalog().QuestsByDf.TryGetValue(questDf, out var m) && m.Group > 0) return m.Group;
        var row = _store.Config.CommissionPool.FirstOrDefault(c => c.QuestDf == questDf);
        return row is not null ? (int)row.Group : 0;
    }

    internal List<QuestDetailData> CompleteQuestLocked(
        PlayerAccount? acc,
        PlayerGameState s,
        QuestDetailData q,
        List<InventoryInfoData>? invAddItems,
        out bool partyChanged,
        int? extraKeyCharaTier = null)
    {
        partyChanged = false;
        var changed = new List<QuestDetailData>();
        var catalog = _master.GetMasterQuestCatalog();
        catalog.QuestsByDf.TryGetValue(q.DF, out var master);
        var isRepeatable = IsRepeatableQuestLocked(q.DF);
        var alreadyDoneOnce = (q.STT == (int)AoQuestState.Achieve || q.CLR == 1) && !isRepeatable;

        if (!alreadyDoneOnce)
        {
            s.ClearedQuestDfs.Add(q.DF);
            var cc = s.QuestClearCounts.GetValueOrDefault(q.DF, 0) + 1;
            s.QuestClearCounts[q.DF] = cc;
            var lc = PlayerStateStore.NowJstString();
            s.QuestLastClearedJst[q.DF] = lc;
            MasterQuestCatalog.FillAllConditionsNow(q);

            s.Inventory.RCK ??= [];
            if (master is not null)
            {
                foreach (var r in master.RewardItems)
                {
                    var rDf = r.Df;
                    var rCnt = r.Cnt;
                    var rQty = r.Qty;
                    var rTrt = r.Trt;
                    if (extraKeyCharaTier.HasValue && r.ExtraTiers is { Length: > 0 })
                    {
                        var tier = r.ExtraTiers[Math.Clamp(extraKeyCharaTier.Value, 0, r.ExtraTiers.Length - 1)];
                        if (tier.Df <= 0 || tier.Cnt <= 0) continue;
                        rDf = tier.Df;
                        rCnt = tier.Cnt;
                        rQty = tier.Qty;
                        rTrt = tier.Trt;
                    }
                    var n = Math.Max(1, rCnt);
                    for (var i = 0; i < n; i++)
                    {
                        var item = _store.CreateInventoryItem(++s.NextItemId, rDf, _store.GetItemCategory(rDf), qty: Math.Max(1, rQty), plc: 2, trt: rTrt);
                        s.Inventory.RCK.Add(item);
                        invAddItems?.Add(item);
                    }
                }
                foreach (var w in master.RewardWealth)
                {
                    PlayerStateStore.AddWealthLocked(s, w.Df, w.Cnt);
                }
                if (master.RnkPt > 0)
                {
                    // RNK_PT in master quest.json is Academy Points (Wealth DF = 9999)
                    PlayerStateStore.AddWealthLocked(s, 9999, master.RnkPt);
                }
                foreach (var flg in master.FlagsOn)
                {
                    s.UnlockedFlags[flg] = 1;
                }
                _store.SyncInventoryCounts(s.Inventory, s);
            }

            _worldRule.SyncUnlockedAreasLocked(s);

            // Data-driven one-time quest bonus rewards & flag unlocks (config/table/QuestBonusReward.csv)
            var bonusRows = _store.Config.QuestBonusRewards.Where(r => r.QuestDf == q.DF).ToList();
            if (bonusRows.Count > 0)
            {
                s.AppliedMigrations ??= [];
                s.Presents ??= [];
                foreach (var flagDf in bonusRows.Select(r => r.UnlockFlagDf).Where(f => f > 0).Distinct())
                {
                    s.UnlockedFlags[flagDf] = 1;
                }
                foreach (var grp in bonusRows.GroupBy(r => r.MigrationToken, StringComparer.Ordinal))
                {
                    var token = string.IsNullOrWhiteSpace(grp.Key) ? $"quest_bonus_{q.DF}_v1" : grp.Key;
                    if (!s.AppliedMigrations.Add(token)) continue;
                    foreach (var r in grp)
                    {
                        if (r.RewardDf <= 0 || r.Quantity <= 0) continue;
                        var isItem = r.RewardKind == AoRewardType.Item;
                        s.Presents.Add(new PresentInfoData
                        {
                            ID = ++s.NextItemId,
                            TTL = _store.L(r.TitleLocKey, r.TitleJp),
                            MSG = _store.L(r.MsgLocKey, r.MsgJp),
                            ICON = isItem ? 0 : r.RewardDf,
                            EPR = string.IsNullOrWhiteSpace(r.ExpireJst) ? "2099-12-31 23:59:59" : r.ExpireJst,
                            SND = PlayerStateStore.NowJstString(),
                            ITEM = isItem ? [new PresentItemInfoData { DF = r.RewardDf, CNT = r.Quantity, QTY = 50, TRT = 0 }] : null,
                            WTH = isItem ? null : [new PresentWealthInfoData { DF = r.RewardDf, CNT = r.Quantity }],
                            CHR = null
                        });
                    }
                }
            }

            // Official Exam (CATEG=4): 1x/day JST cooldown on Clear
            if (q.CATEG == (int)AoQuestCategory.SubExtra)
            {
                s.ExamLastAttemptJst ??= [];
                s.ExamLastAttemptJst[q.DF] = DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd");
            }
            if (master is { Group: (int)AoQuestGroup.Event, Event: 14, Categ: (int)AoQuestCategory.EventExtra })
            {
                s.EventQuestLastClearedJst ??= [];
                s.EventQuestLastClearedJst[q.DF] = EventService.CurrentJstDateTime().ToString("yyyy-MM-dd");
            }

            if (q.TYPE is (int)AoQuestType.Delivery or (int)AoQuestType.TalkDelivery)
            {
                _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.DeliveryQuestClear, 1);
            }
            else
            {
                var qCfg = _store.Config.Quests.FirstOrDefault(x => x.QuestDf == q.DF);
                if (qCfg is not null)
                {
                    foreach (var (df, cnt, qty, trt) in qCfg.RewardItems)
                    {
                        var n = Math.Max(1, cnt);
                        for (var i = 0; i < n; i++)
                        {
                            var item = _store.CreateInventoryItem(++s.NextItemId, df, _store.GetItemCategory(df), qty: Math.Max(1, qty), plc: 2, trt: trt);
                            s.Inventory.RCK.Add(item);
                            invAddItems?.Add(item);
                        }
                    }
                    foreach (var (wDf, amt) in qCfg.RewardWealth)
                    {
                        PlayerStateStore.AddWealthLocked(s, wDf, amt);
                    }
                    _store.SyncInventoryCounts(s.Inventory, s);
                }
            }

            if (RecruitCompanionForQuestLocked(s, q.DF, master?.PartyIn ?? 0))
            {
                partyChanged = true;
            }

            if (acc is not null)
            {
                var qCfg = _store.Config.Quests.FirstOrDefault(x => x.QuestDf == q.DF);
                if (qCfg is { GrantPresentId: > 0 } && s.Presents.Count == 0 && !_store.Db.GetCompletedTutorialDfs(acc.Id).Contains(44))
                {
                    var pTpl = _store.Config.Presents.FirstOrDefault(p => p.PresentId == qCfg.GrantPresentId);
                    if (pTpl is not null)
                    {
                        s.Presents.Add(_store.ToPresentInfoData(pTpl));
                    }
                }
            }

            if (isRepeatable)
            {
                var todayJst = EventService.CurrentJstDateTime().ToString("yyyy-MM-dd");
                var examCooldown = q.CATEG == (int)AoQuestCategory.SubExtra
                    && s.ExamLastAttemptJst is not null
                    && s.ExamLastAttemptJst.TryGetValue(q.DF, out var exDay)
                    && exDay == todayJst;
                var evDailyCooldown = master is { Group: (int)AoQuestGroup.Event, Event: 14, Categ: (int)AoQuestCategory.EventExtra }
                    && s.EventQuestLastClearedJst is not null
                    && s.EventQuestLastClearedJst.TryGetValue(q.DF, out var evDay)
                    && evDay == todayJst;
                q.STT = (examCooldown || evDailyCooldown) ? (int)AoQuestState.Impossible : (int)AoQuestState.Orderable;
                q.STP = (int)AoQuestStep.BeforeOrder;
                q.CLR = 0;
                q.CC = cc;
                q.LC = lc;
                MasterQuestCatalog.ResetQuestConditionsNow(q);
            }
            else
            {
                q.STT = (int)AoQuestState.Achieve;
                q.STP = (int)AoQuestStep.OnAchieve;
                q.CLR = 1;
                q.CC = cc;
                q.LC = lc;
            }
            changed.Add(q);
        }

        foreach (var unlocked in ReconcileQuestsAndDegreesLocked(s))
        {
            if (changed.All(x => x.DF != unlocked.DF))
            {
                changed.Add(unlocked);
            }
        }

        // Auto-start next sub-part in direct same-chain multi-part quests so client QuestAcheiveManager
        // immediately pops up "Quest START" right after "Quest CLEAR" (OG chain quest flow).
        if (master is not null && !isRepeatable)
        {
            var nextPartMaster = catalog.AllQuests.FirstOrDefault(n =>
                n.PrevQuestDf == master.Df
                && !n.Invisible
                && ((master.Categ is (int)AoQuestCategory.Side or (int)AoQuestCategory.Chara
                        && n.Categ == master.Categ
                        && n.Chapter == master.Chapter
                        && n.Chara == master.Chara
                        && n.QuestNo == master.QuestNo
                        && n.QuestSubNo == master.QuestSubNo + 1)
                    || (master.Categ == (int)AoQuestCategory.Main
                        && n.Categ == master.Categ
                        && n.Chapter == master.Chapter)));
            if (nextPartMaster is not null)
            {
                var nextDetail = s.Quests.FirstOrDefault(x => x.DF == nextPartMaster.Df);
                if (nextDetail is { STT: (int)AoQuestState.Orderable })
                {
                    nextDetail.STT = (int)AoQuestState.Ordering;
                    nextDetail.STP = (int)AoQuestStep.TryTarget;
                    MasterQuestCatalog.ResetQuestConditionsNow(nextDetail);
                    if (_store.Config.Global.RetroactiveGetQuestCheck)
                    {
                        UpdateGetConditionsFromInventoryLocked(s, nextDetail);
                    }
                    changed.RemoveAll(x => x.DF == nextDetail.DF);
                    changed.Add(nextDetail);
                }
            }
        }

        if (invAddItems is { Count: > 0 })
        {
            _recipe.UnlockRecipesForObtainedItemsLocked(s, invAddItems.Select(i => i.DF));
        }
        if (partyChanged || q.DF == _store.Config.Global.TutorialCompleteQuestDf)
        {
            _recipe.ReconcileRecipesLocked(s);
        }
        _degree.EvaluateAndGrantDegreeRewardsLocked(s);
        return changed;
    }

    public InventoryListData? BuildDeliverableInventory(PlayerAccount acc, int questDf, bool includeContainer = false)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            var catalog = _master.GetMasterQuestCatalog();
            catalog.QuestsByDf.TryGetValue(questDf, out var master);
            var activeSpecs = new List<(int Df, int Categ, int Qty)>();
            var dlvConds = q?.DLV;
            if (dlvConds is { Length: > 0 })
            {
                for (var i = 0; i < dlvConds.Length; i++)
                {
                    var c = dlvConds[i];
                    if (c.BDR <= 0) continue;
                    var mCateg = master is not null && i < master.Dlv.Length ? master.Dlv[i].Categ : 0;
                    activeSpecs.Add((c.DF, mCateg, c.QTY));
                }
            }
            else if (master?.Dlv is { Length: > 0 })
            {
                foreach (var c in master.Dlv)
                {
                    if (c.Bdr > 0) activeSpecs.Add((c.Df, c.Categ, c.Qty));
                }
            }
            if (activeSpecs.Count == 0) return null;

            var equippedIds = (s.Inventory.EQU ?? []).Select(i => i.ID).ToHashSet();
            bool Matches(InventoryInfoData it)
            {
                if (equippedIds.Contains(it.ID)) return false;
                foreach (var spec in activeSpecs)
                {
                    var idOrCatOk = spec.Df > 0 ? it.DF == spec.Df : (spec.Categ > 0 && it.CATEG == spec.Categ);
                    if (idOrCatOk && (spec.Qty <= 0 || it.QTY >= spec.Qty)) return true;
                }
                return false;
            }

            var rck = (s.Inventory.RCK ?? []).Where(Matches).Select(it => PlayerStateStore.CloneWithNewFlag(it, 0)).ToList();
            var con = (s.Inventory.CON ?? []).Where(Matches).Select(it => PlayerStateStore.CloneWithNewFlag(it, 0)).ToList();
            if (includeContainer && _store.Config.Global.AllowDeliverFromContainerAtHome)
            {
                var seenIds = rck.Select(it => it.ID).ToHashSet();
                foreach (var it in con)
                {
                    if (seenIds.Add(it.ID))
                    {
                        rck.Add(it);
                    }
                }
            }
            return new InventoryListData
            {
                INFO = new InventoryListInfoData
                {
                    CON = new InventoryListHaveData { CNT = con.Count, SZ = _store.GetEffectiveContainerSize(s) },
                    RCK = new InventoryListHaveData { CNT = rck.Count, SZ = _store.GetEffectiveRucksackSize(s) }
                },
                CON = con,
                RCK = rck,
                EQU = [],
                CD_EQU = []
            };
        }
    }

    public (QuestStartData? Data, QuestSummaryData? QuestDelta, WealthListData Wealth, InventoryListData? InvAdd, int Err) StartQuest(
        PlayerAccount acc,
        int questDf,
        int tutoDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            ReconcileQuestsAndDegreesLocked(s);
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            if (q is null || q.STT == (int)AoQuestState.Impossible || q.STT == (int)AoQuestState.Achieve)
            {
                if (tutoDf > 0) _store.Db.MarkTutorialFinished(acc.Id, tutoDf);
                return (null, null, s.Wealth, null, 1);
            }

            var invAdded = new List<InventoryInfoData>();
            var changed = new List<QuestDetailData>();
            if (q.STT != (int)AoQuestState.Ordering)
            {
                var grp = GetQuestGroupLocked(q.DF);
                if (q.CATEG == (int)AoQuestCategory.SubNormal && grp == (int)AoQuestGroup.Normal)
                {
                    var activeCommCount = s.Quests.Count(x =>
                        x.DF != q.DF
                        && x.CATEG == (int)AoQuestCategory.SubNormal
                        && GetQuestGroupLocked(x.DF) == (int)AoQuestGroup.Normal
                        && x.STT == (int)AoQuestState.Ordering);
                    if (activeCommCount >= _store.Config.QuestChapterPolicy.MaxActiveCommissions)
                    {
                        return (null, null, s.Wealth, null, 1);
                    }
                }

                if (q.CST?.WTH is { DF: > 0, CNT: > 0 } costWth)
                {
                    if (!PlayerStateStore.TrySpendWealthLocked(s, costWth.DF, costWth.CNT))
                    {
                        return (null, null, s.Wealth, null, 1);
                    }
                }

                q.STT = (int)AoQuestState.Ordering;
                q.STP = (int)AoQuestStep.TryTarget;
                MasterQuestCatalog.ResetQuestConditionsNow(q);
                changed.Add(q);

                if (_store.Config.Global.RetroactiveGetQuestCheck)
                {
                    UpdateGetConditionsFromInventoryLocked(s, q);
                    if (q.GET is { Length: > 0 } && MasterQuestCatalog.AreAllConditionsSatisfied(q))
                    {
                        foreach (var d in CompleteQuestLocked(acc, s, q, invAdded, out _))
                        {
                            if (changed.All(x => x.DF != d.DF)) changed.Add(d);
                        }
                    }
                }
            }

            if (tutoDf > 0)
            {
                _store.Db.MarkTutorialFinished(acc.Id, tutoDf);
            }
            _store.SaveLocked(acc.Id, s);

            var startData = new QuestStartData
            {
                QST = new QuestInfoData
                {
                    DF = q.DF,
                    NAME = _store.L($"MST_quest_{q.DF}_NAME", q.NAME),
                    DESC = _store.L($"MST_quest_{q.DF}_DESC", q.DESC),
                    ST = PlayerStateStore.NowJstString(),
                    LT = string.Empty
                }
            };
            QuestSummaryData? questDelta = changed.Count > 0 ? _store.BuildLocalizedQuestSummary(changed) : null;
            var invAddPayload = invAdded.Count > 0 ? _store.MakeInvAdd([.. invAdded]) : null;
            return (startData, questDelta, s.Wealth, invAddPayload, 0);
        }
    }

    public (QuestDeliverData? Data, QuestSummaryData? QuestDelta, WealthListData Wealth, InventoryListData Inventory, InventoryListData InvAdd, PartyInfoData? Party, PresentListData Presents, AlchemyUserInfoData? Alc, int Err)
        DeliverQuest(PlayerAccount acc, int questDf, long[] itemIds, bool allowContainer = true)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            if (q is null || q.STT != (int)AoQuestState.Ordering)
            {
                return (null, null, s.Wealth, s.Inventory, _store.MakeInvAdd([]), null, new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }, null, 1);
            }

            var requestedSet = itemIds.Where(id => id > 0).ToHashSet();
            var toRemoveIds = new HashSet<long>();
            var equippedIds = (s.Inventory.EQU ?? [])
                .Select(i => i.ID)
                .ToHashSet();

            var pool = (allowContainer
                    ? (s.Inventory.RCK ?? []).Concat(s.Inventory.CON ?? [])
                    : (s.Inventory.RCK ?? []))
                .Where(i => !equippedIds.Contains(i.ID))
                .ToList();

            _master.GetMasterQuestCatalog().QuestsByDf.TryGetValue(questDf, out var master);
            var dlvArr = q.DLV ?? [];
            for (var ci = 0; ci < dlvArr.Length; ci++)
            {
                var cond = dlvArr[ci];
                if (cond.BDR <= 0) continue;
                var condCateg = master is not null && ci < master.Dlv.Length ? master.Dlv[ci].Categ : 0;
                var candidates = pool
                    .Where(i => !toRemoveIds.Contains(i.ID)
                        && (cond.DF > 0 ? i.DF == cond.DF : (condCateg > 0 && i.CATEG == condCateg))
                        && (cond.QTY <= 0 || i.QTY >= cond.QTY))
                    .ToList();

                List<InventoryInfoData> picked;
                if (requestedSet.Count > 0)
                {
                    picked = candidates.Where(i => requestedSet.Contains(i.ID)).Take(cond.BDR).ToList();
                    if (picked.Count < cond.BDR)
                    {
                        return (null, null, s.Wealth, s.Inventory, _store.MakeInvAdd([]), null, new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }, null, 1);
                    }
                }
                else
                {
                    picked = candidates.OrderBy(i => i.QTY).Take(cond.BDR).ToList();
                    if (picked.Count < cond.BDR)
                    {
                        return (null, null, s.Wealth, s.Inventory, _store.MakeInvAdd([]), null, new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }, null, 1);
                    }
                }

                foreach (var it in picked) toRemoveIds.Add(it.ID);
                cond.NOW = cond.BDR;
            }

            if (toRemoveIds.Count > 0)
            {
                s.Inventory.RCK?.RemoveAll(i => toRemoveIds.Contains(i.ID));
                if (allowContainer)
                {
                    s.Inventory.CON?.RemoveAll(i => toRemoveIds.Contains(i.ID));
                }
            }
            _store.SyncInventoryCounts(s.Inventory, s);

            var invAddItems = new List<InventoryInfoData>();
            var changed = CompleteQuestLocked(acc, s, q, invAddItems, out var partyChanged);
            _store.SaveLocked(acc.Id, s);

            var data = new QuestDeliverData
            {
                QST = new QuestInfoData { DF = q.DF, NAME = _store.L($"MST_quest_{q.DF}_NAME", q.NAME), DESC = _store.L($"MST_quest_{q.DF}_DESC", q.DESC), ST = PlayerStateStore.NowJstString(), LT = string.Empty },
                PNT = new QuestDeliverPresentData { CNT = s.Presents.Count }
            };
            return (
                data,
                _store.BuildLocalizedQuestSummary(changed),
                s.Wealth,
                s.Inventory,
                _store.MakeInvAdd([.. invAddItems]),
                partyChanged ? _store.BuildLocalizedParty(s.Party) : null,
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                s.Recipes.Count != recipesBefore ? s.Alchemy : null,
                0
            );
        }
    }

    public (QuestSummaryData? QuestDelta, InventoryListData? Inv, InventoryListData InvAdd, WealthListData Wealth, PresentListData Presents, PartyInfoData? Party, AlchemyUserInfoData? Alc)
        AchieveQuest(PlayerAccount acc, int questDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            var invAddItems = new List<InventoryInfoData>();
            var changed = new List<QuestDetailData>();
            var partyChanged = false;

            if (q is not null)
            {
                changed = CompleteQuestLocked(acc, s, q, invAddItems, out partyChanged);
            }

            _store.SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = changed.Count > 0 ? _store.BuildLocalizedQuestSummary(changed) : null;
            return (
                questDelta,
                partyChanged ? s.Inventory : null,
                _store.MakeInvAdd([.. invAddItems]),
                s.Wealth,
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                partyChanged ? _store.BuildLocalizedParty(s.Party) : null,
                s.Recipes.Count != recipesBefore ? s.Alchemy : null
            );
        }
    }

    public (QuestSummaryData? QuestDelta, InventoryListData? Inv, InventoryListData InvAdd, WealthListData Wealth, PartyInfoData? Party, AlchemyUserInfoData? Alc)
        CompleteExtraQuest(PlayerAccount acc, int questDf, int keyCharaNum)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            var invAddItems = new List<InventoryInfoData>();
            var changed = new List<QuestDetailData>();
            var partyChanged = false;

            var tier = Math.Clamp(keyCharaNum, 0, 4);
            if (q is not null)
            {
                changed = CompleteQuestLocked(acc, s, q, invAddItems, out partyChanged, extraKeyCharaTier: tier);
            }
            else if (_master.GetMasterQuestCatalog().QuestsByDf.TryGetValue(questDf, out var m))
            {
                var detail = MasterQuestCatalog.BuildQuestDetail(m, (int)AoQuestState.Ordering, (int)AoQuestStep.TryTarget);
                s.Quests.Add(detail);
                changed = CompleteQuestLocked(acc, s, detail, invAddItems, out partyChanged, extraKeyCharaTier: tier);
            }

            _store.SaveLocked(acc.Id, s);
            return (
                changed.Count > 0 ? _store.BuildLocalizedQuestSummary(changed) : null,
                partyChanged ? s.Inventory : null,
                _store.MakeInvAdd([.. invAddItems]),
                s.Wealth,
                partyChanged ? _store.BuildLocalizedParty(s.Party) : null,
                s.Recipes.Count != recipesBefore ? s.Alchemy : null
            );
        }
    }

    internal static void UpdateGetConditionsFromInventoryLocked(PlayerGameState s, QuestDetailData q)
    {
        if (q.GET is null || q.GET.Length == 0) return;
        foreach (var cond in q.GET)
        {
            if (cond.BDR <= 0) continue;
            var owned = (s.Inventory.RCK ?? []).Count(i => i.DF == cond.DF)
                      + (s.Inventory.CON ?? []).Count(i => i.DF == cond.DF)
                      + (s.Inventory.EQU ?? []).Count(i => i.DF == cond.DF);
            cond.NOW = Math.Min(cond.BDR, Math.Max(cond.NOW, owned));
        }
    }

    internal bool TryAdvanceGetConditionsLocked(
        PlayerAccount acc,
        PlayerGameState s,
        int itemDf,
        int count,
        List<QuestDetailData> changedQuests,
        List<InventoryInfoData>? invAdded = null)
    {
        if (itemDf <= 0 || count <= 0) return false;
        var anyAdvanced = false;
        var delta = Math.Max(1, count);
        foreach (var q in s.Quests.ToList())
        {
            if (q.STT != (int)AoQuestState.Ordering || q.GET is null || q.GET.Length == 0) continue;
            var hit = false;
            foreach (var cond in q.GET)
            {
                if (cond.NOW >= cond.BDR) continue;
                if (cond.DF != itemDf && cond.DF != 0) continue;
                cond.NOW = Math.Min(cond.BDR, cond.NOW + delta);
                hit = true;
            }
            if (!hit) continue;
            anyAdvanced = true;
            if (MasterQuestCatalog.AreAllConditionsSatisfied(q))
            {
                foreach (var d in CompleteQuestLocked(acc, s, q, invAdded, out _))
                {
                    if (changedQuests.All(x => x.DF != d.DF)) changedQuests.Add(d);
                }
            }
            else if (changedQuests.All(x => x.DF != q.DF))
            {
                changedQuests.Add(q);
            }
        }
        return anyAdvanced;
    }

    internal bool RecruitCompanionForQuestLocked(PlayerGameState s, int questDf, int masterPartyIn = 0)
    {
        var snap = _store.Config;
        var joinCfg = snap.CompanionJoins.Values.FirstOrDefault(c => c.JoinQuestDf == questDf);
        if (joinCfg is null && masterPartyIn > 0)
        {
            snap.CompanionJoins.TryGetValue(masterPartyIn, out joinCfg);
        }
        if (joinCfg is null) return false;

        var charaDf = joinCfg.CharaDf;
        s.Party.MMB ??= [];
        if (s.Party.MMB.Any(m => m.DF == charaDf)) return false;

        var joined = StarterStateBuilder.CreateCompanionJoinData(charaDf, () => ++s.NextItemId, snap);
        if (joined is null) return false;

        s.Party.MMB.Add(joined.Value.Member);
        _grow.EnsureBlazeArtsInitializedLocked(joined.Value.Member);
        s.Inventory.EQU ??= [];
        s.Inventory.EQU.AddRange(joined.Value.Equips);
        _equipment.SyncEquipOwnershipLocked(s);
        _store.SyncInventoryCounts(s.Inventory, s);
        return true;
    }

    public (QuestGiveupData Data, QuestSummaryData? QuestDelta) GiveupQuest(PlayerAccount acc, int questDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            if (q is not null && q.CATEG != (int)AoQuestCategory.Main && q.STT == (int)AoQuestState.Ordering)
            {
                if (q.CATEG == (int)AoQuestCategory.SubExtra)
                {
                    // Official Exam (CATEG=4): 1x/day JST cooldown also triggered on Giveup (OG DESC)
                    s.ExamLastAttemptJst ??= [];
                    s.ExamLastAttemptJst[q.DF] = DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd");
                    q.STT = (int)AoQuestState.Impossible;
                }
                else
                {
                    q.STT = (int)AoQuestState.Orderable;
                }
                q.STP = (int)AoQuestStep.BeforeOrder;
                MasterQuestCatalog.ResetQuestConditionsNow(q);
            }
            _store.SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = q is not null ? _store.BuildLocalizedQuestSummary([q]) : null;
            return (new QuestGiveupData { GV = 1 }, questDelta);
        }
    }

    public (PresentReceiveData Data, PresentListData Presents, InventoryListData InvAdd, WealthListData Wealth, InventoryListData FullInv, AlchemyUserInfoData? Alc)
        ReceivePresents(PlayerAccount acc, long[] ids)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            var targetSet = ids.Length > 0 ? ids.ToHashSet() : s.Presents.Select(p => p.ID).ToHashSet();
            var prd = new List<PresentReceiveItemResultData>();
            var added = new List<InventoryInfoData>();

            var toReceive = s.Presents.Where(p => targetSet.Contains(p.ID)).ToList();
            var rckMax = _store.GetEffectiveRucksackSize(s);
            var rckCur = s.Inventory.RCK?.Count ?? 0;
            foreach (var p in toReceive)
            {
                var needSlots = (p.ITEM ?? []).Sum(it => Math.Max(1, it.CNT));
                if (needSlots > 0 && rckCur + needSlots > rckMax)
                {
                    // OG native PresentManager.REASON_OVER_LIMIT = 113 (keep present untouched; ERR=0, POP=null).
                    prd.Add(new PresentReceiveItemResultData { ID = p.ID, REASON = 113 });
                    continue;
                }
                foreach (var it in p.ITEM ?? [])
                {
                    var cnt = Math.Max(1, it.CNT);
                    for (var c = 0; c < cnt; c++)
                    {
                        var categ = _store.GetItemCategory(it.DF);
                        var created = _store.CreateInventoryItem(++s.NextItemId, it.DF, categ, qty: Math.Max(1, it.QTY), plc: 2, trt: it.TRT);
                        s.Inventory.RCK ??= [];
                        s.Inventory.RCK.Add(created);
                        added.Add(created);
                    }
                }
                rckCur += needSlots;
                foreach (var w in p.WTH ?? [])
                {
                    PlayerStateStore.AddWealthLocked(s, w.DF, w.CNT);
                }
                s.Presents.Remove(p);
            }

            _recipe.UnlockRecipesForObtainedItemsLocked(s, added.Select(i => i.DF));
            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SyncInventoryCounts(s.Inventory, s);
            _store.SaveLocked(acc.Id, s);
            return (
                new PresentReceiveData { PRD = prd, SORECE = 0 },
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                _store.MakeInvAdd([.. added]),
                s.Wealth,
                s.Inventory,
                s.Recipes.Count != recipesBefore ? s.Alchemy : null
            );
        }
    }

    public (PartyInfoData Party, WealthListData Wealth) HealParty(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            return (_store.BuildLocalizedParty(s.Party), s.Wealth);
        }
    }

    internal void EnsureArea10UnlockedLocked(PlayerGameState s) => _worldRule.SyncUnlockedAreasLocked(s);

    internal bool ReconcileOnLoadLocked(PlayerAccount acc, PlayerGameState loaded)
    {
        var changed = BackfillQuestProgressLocked(loaded, _store.Config);
        var before = loaded.Quests.Count;
        if (ReconcileQuestsAndDegreesLocked(loaded).Count > 0 || loaded.Quests.Count != before)
            changed = true;
        if (loaded.Stats.TotalKillCount < loaded.Stats.BattleWinCount)
        {
            loaded.Stats.TotalKillCount = loaded.Stats.BattleWinCount;
            changed = true;
        }
        return changed;
    }
}
