using AOPrivateServer.Config;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed partial class PlayerStateService
{
    #region Quests, Party, Presents

    public (QuestStartData Data, QuestSummaryData? QuestDelta) StartQuest(PlayerAccount acc, int questDf, int tutoDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            if (q is not null && q.STT < 3)
            {
                q.STT = 3;
                q.STP = 2;
            }
            if (tutoDf > 0)
            {
                _db.MarkTutorialFinished(acc.Id, tutoDf);
            }
            SaveLocked(acc.Id, s);

            var chosen = q ?? s.Quests[0];
            var startData = new QuestStartData
            {
                QST = new QuestInfoData
                {
                    DF = chosen.DF,
                    NAME = chosen.NAME,
                    DESC = chosen.DESC,
                    ST = NowJstString(),
                    LT = string.Empty
                }
            };
            QuestSummaryData? questDelta = q is not null ? new QuestSummaryData { LIST = [q] } : null;
            return (startData, questDelta);
        }
    }

    public (QuestDeliverData Data, QuestSummaryData QuestDelta, WealthListData Wealth, InventoryListData Inventory)
        DeliverQuest(PlayerAccount acc, int questDf, long[] itemIds)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => set.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => set.Contains(i.ID));
            }
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf) ?? s.Quests[0];
            if (q.DLV is { Length: > 0 })
            {
                q.DLV[0].NOW = q.DLV[0].BDR;
            }
            var alreadyCleared = q.CLR == 1;
            q.STT = 4;
            q.STP = 3;
            q.CLR = 1;
            if (!alreadyCleared)
            {
                GrantQuestClearRewardsLocked(acc, s, q.DF, invAddItems: null, changedQuests: null);
            }
            RecruitCompanionForQuestLocked(s, q.DF);
            SaveLocked(acc.Id, s);

            var data = new QuestDeliverData
            {
                QST = new QuestInfoData { DF = q.DF, NAME = q.NAME, DESC = q.DESC, ST = NowJstString(), LT = string.Empty },
                PNT = new QuestDeliverPresentData { CNT = s.Presents.Count }
            };
            return (data, new QuestSummaryData { LIST = [q] }, s.Wealth, s.Inventory);
        }
    }

    public (QuestSummaryData? QuestDelta, InventoryListData InvAdd, WealthListData Wealth, PresentListData Presents)
        AchieveQuest(PlayerAccount acc, int questDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            var invAddItems = new List<InventoryInfoData>();
            var changed = new List<QuestDetailData>();
            var alreadyCleared = q?.CLR == 1;

            if (q is not null)
            {
                q.STT = 4;
                q.STP = 3;
                q.CLR = 1;
                if (!alreadyCleared)
                {
                    changed.Add(q);
                }
            }

            if (!alreadyCleared)
            {
                GrantQuestClearRewardsLocked(acc, s, questDf, invAddItems, changed);
            }
            RecruitCompanionForQuestLocked(s, questDf);

            SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = changed.Count > 0 ? new QuestSummaryData { LIST = [.. changed] } : null;
            return (
                questDelta,
                MakeInvAdd([.. invAddItems]),
                s.Wealth,
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }
            );
        }
    }

    private void RecruitCompanionForQuestLocked(PlayerGameState s, int questDf)
    {
        var snap = Config;
        var joinCfg = snap.CompanionJoins.Values.FirstOrDefault(c => c.JoinQuestDf == questDf);
        if (joinCfg is null)
        {
            return;
        }
        var charaDf = joinCfg.CharaDf;
        s.Party.MMB ??= [];
        if (s.Party.MMB.Any(m => m.DF == charaDf))
        {
            return;
        }
        var joined = StarterStateBuilder.CreateCompanionJoinData(charaDf, () => ++s.NextItemId, snap);
        if (joined is null)
        {
            return;
        }
        s.Party.MMB.Add(joined.Value.Member);
        s.Inventory.EQU ??= [];
        s.Inventory.EQU.AddRange(joined.Value.Equips);
        s.Party.FRM ??= [];
        if (s.Party.FRM.Count < 4 && !s.Party.FRM.Any(f => f.DF == charaDf))
        {
            s.Party.FRM.Add(new FormationInfoData { NO = s.Party.FRM.Count + 1, DF = charaDf, IA = 1 });
        }
    }

    private void GrantQuestClearRewardsLocked(
        PlayerAccount acc,
        PlayerGameState s,
        int questDf,
        List<InventoryInfoData>? invAddItems,
        List<QuestDetailData>? changedQuests)
    {
        var snap = Config;
        var qCfg = snap.Quests.FirstOrDefault(q => q.QuestDf == questDf);
        if (qCfg is null) return;

        // Idempotency guard for Ch1 quest unlock/rewards
        if (qCfg.UnlockQuestDf > 0 && s.Quests.Any(x => x.DF == qCfg.UnlockQuestDf))
        {
            return;
        }

        s.Inventory.RCK ??= [];
        foreach (var (df, cnt, qty, trt) in qCfg.RewardItems)
        {
            var n = Math.Max(1, cnt);
            for (var i = 0; i < n; i++)
            {
                var item = CreateInventoryItem(++s.NextItemId, df, GetItemCategory(df), qty: Math.Max(1, qty), plc: 2, trt: trt);
                s.Inventory.RCK.Add(item);
                invAddItems?.Add(item);
            }
        }
        foreach (var (wDf, amt) in qCfg.RewardWealth)
        {
            AddWealthLocked(s, wDf, amt);
        }

        if (qCfg.UnlockQuestDf > 0 && !s.Quests.Any(x => x.DF == qCfg.UnlockQuestDf))
        {
            var nextCfg = snap.Quests.FirstOrDefault(q => q.QuestDf == qCfg.UnlockQuestDf);
            if (nextCfg is not null)
            {
                var unlocked = StarterStateBuilder.MakeQuestFromConfig(nextCfg);
                s.Quests.Insert(0, unlocked);
                changedQuests?.Add(unlocked);
            }
        }

        if (qCfg.GrantPresentId > 0 && s.Presents.Count == 0 && !_db.GetCompletedTutorialDfs(acc.Id).Contains(44))
        {
            var pTpl = snap.Presents.FirstOrDefault(p => p.PresentId == qCfg.GrantPresentId);
            if (pTpl is not null)
            {
                s.Presents.Add(ToPresentInfoData(pTpl));
            }
        }
    }

    public (QuestGiveupData Data, QuestSummaryData? QuestDelta) GiveupQuest(PlayerAccount acc, int questDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            if (q is not null && q.CATEG != 1)
            {
                q.STT = 2;
                q.STP = 1;
            }
            SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = q is not null ? new QuestSummaryData { LIST = [q] } : null;
            return (new QuestGiveupData { GV = 1 }, questDelta);
        }
    }

    public (PresentReceiveData Data, PresentListData Presents, InventoryListData InvAdd, WealthListData Wealth, InventoryListData FullInv)
        ReceivePresents(PlayerAccount acc, long[] ids)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var targetSet = ids.Length > 0 ? ids.ToHashSet() : s.Presents.Select(p => p.ID).ToHashSet();
            var prd = new List<PresentReceiveItemResultData>();
            var added = new List<InventoryInfoData>();

            var toReceive = s.Presents.Where(p => targetSet.Contains(p.ID)).ToList();
            foreach (var p in toReceive)
            {
                foreach (var it in p.ITEM ?? [])
                {
                    var cnt = Math.Max(1, it.CNT);
                    for (var c = 0; c < cnt; c++)
                    {
                        var created = CreateInventoryItem(++s.NextItemId, it.DF, GetItemCategory(it.DF), qty: Math.Max(1, it.QTY), plc: 2, trt: it.TRT);
                        s.Inventory.RCK ??= [];
                        s.Inventory.RCK.Add(created);
                        added.Add(created);
                    }
                }
                foreach (var w in p.WTH ?? [])
                {
                    AddWealthLocked(s, w.DF, w.CNT);
                }
                s.Presents.Remove(p);
            }

            SaveLocked(acc.Id, s);
            return (
                new PresentReceiveData { PRD = prd, SORECE = 0 },
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                MakeInvAdd([.. added]),
                s.Wealth,
                s.Inventory
            );
        }
    }

    public PlayerInfoData GetPlayerInfo(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == 1) ?? s.Party.MMB![0];
            var cdv = new int[9];
            if (mmb.CD_V is { Length: > 0 })
            {
                Array.Copy(mmb.CD_V, cdv, Math.Min(9, mmb.CD_V.Length));
            }

            return new PlayerInfoData
            {
                UID = acc.Id,
                UCD = acc.Code,
                NA = acc.Name,
                TTL = new DegreeInfoData { DF = 1, STP = 1 },
                CMT = string.Empty,
                LAR = 1,
                LAT = NowJstString(),
                LLT = NowJstString(),
                LV = mmb.LV,
                LVCAP = mmb.LVCAP,
                DF = mmb.DF,
                MK = mmb.MK ?? new AppearanceInfoData(),
                GRD = mmb.GRD,
                EXP = mmb.EXP,
                FDM = mmb.FDM,
                EQU = mmb.EQU ?? new EquipDataModel(),
                SUB = [],
                INV = s.Inventory.EQU ?? [],
                CD_EQU = mmb.CD_EQU ?? new EquipDataModel(),
                CD_V = cdv,
                TTLS = []
            };
        }
    }

    public (PartyInfoData Party, WealthListData Wealth) HealParty(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            return (s.Party, s.Wealth);
        }
    }

    #endregion
}
