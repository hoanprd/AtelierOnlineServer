using System.Collections.Concurrent;
using System.Text.Json;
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
            q.STT = 4; // EQuestSTT.Acheive
            q.STP = 3; // EQuestSTP.OnAcheive
            q.CLR = 1;
            AddWealthLocked(s, df: 2, delta: 200);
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
                q.STT = 4; // EQuestSTT.Acheive
                q.STP = 3; // EQuestSTP.OnAcheive
                q.CLR = 1;
                if (!alreadyCleared)
                {
                    changed.Add(q);
                }
            }

            if (questDf == 100001001)
            {
                GrantChapter1ClearRewardsAndUnlockCh2Locked(acc, s, invAddItems, changed);
            }
            else if (questDf == 300001003 && !alreadyCleared)
            {
                AddWealthLocked(s, df: 2, delta: 200);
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

    private static readonly Dictionary<int, int> QuestRecruitMap = new()
    {
        [200001009] = 3, // ソレル
        [200001016] = 4, // アニスヒソップ
        [200002003] = 5, // クレソン
        [200010007] = 6  // アンゼリカ
    };

    private static void RecruitCompanionForQuestLocked(PlayerGameState s, int questDf)
    {
        if (!QuestRecruitMap.TryGetValue(questDf, out var charaDf))
        {
            return;
        }
        s.Party.MMB ??= [];
        if (s.Party.MMB.Any(m => m.DF == charaDf))
        {
            return;
        }
        var joined = StarterStateBuilder.CreateCompanionJoinData(charaDf, () => ++s.NextItemId);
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

    /// <summary>
    /// Idempotently grants Chapter 1 (100001001) OG clear rewards, adds Chapter 2 (100002001) as available (STT=2)
    /// without auto-forcing it open outside the gate, and seeds Present 1002 if DF=44 is unfinished.
    /// </summary>
    private void GrantChapter1ClearRewardsAndUnlockCh2Locked(
        PlayerAccount acc,
        PlayerGameState s,
        List<InventoryInfoData>? invAddItems,
        List<QuestDetailData>? changedQuests)
    {
        if (!s.Quests.Any(x => x.DF == 100002001))
        {
            // OG Chapter 1 Clear Reward: EXP Potion Small (50010001) x1 (QTY=50) + Ether (DF=2) x100
            var rewardPotion = CreateInventoryItem(++s.NextItemId, 50010001, 50, qty: 50, plc: 2);
            s.Inventory.RCK ??= [];
            s.Inventory.RCK.Add(rewardPotion);
            invAddItems?.Add(rewardPotion);
            AddWealthLocked(s, df: 2, delta: 100);

            var ch2 = MakeQuest(
                df: 100002001,
                name: "出会い",
                desc: "「ソレル」を誘って出かけよう",
                categ: 1,
                type: 5017,
                questNo: "1",
                stt: 2,
                stp: 1,
                talk: [new QuestConditionsData { DF = 0, BDR = 1, NOW = 0, QTY = 0, kind = 0 }]);
            s.Quests.Insert(0, ch2);
            changedQuests?.Add(ch2);
        }

        if (s.Presents.Count == 0 && !_db.GetCompletedTutorialDfs(acc.Id).Contains(44))
        {
            s.Presents.Add(new PresentInfoData
            {
                ID = 1002,
                TTL = "第1章クリア記念プレゼント",
                MSG = "第1章「オルビュースの探索」クリアおめでとうございます！",
                ICON = 1,
                EPR = "2099-12-31 23:59:59",
                SND = NowJstString(),
                ITEM = [new PresentItemInfoData { DF = 50010001, CNT = 1, QTY = 50, TRT = 0 }],
                WTH = [new PresentWealthInfoData { DF = 1, CNT = 500 }],
                CHR = null
            });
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
                        var created = CreateInventoryItem(++s.NextItemId, it.DF, GetItemCategory(it.DF), qty: Math.Max(1, it.QTY), plc: 2);
                        s.Inventory.RCK ??= [];
                        s.Inventory.RCK.Add(created);
                        added.Add(created);
                    }
                }
                foreach (var w in p.WTH ?? [])
                {
                    AddWealthLocked(s, w.DF, w.CNT);
                }
                // OG PresentManager.CreateReceivedMessage treats PRD as failed items (valid REASON keys: 97, 113, 99999).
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
