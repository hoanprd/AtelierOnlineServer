using AOPrivateServer.Config;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed partial class PlayerStateService
{
    #region Login Bonus

    private (LoginBonusResponseData Response, bool Awarded) EvaluateLoginBonusLocked(PlayerAccount acc, PlayerGameState s)
    {
        var empty = new LoginBonusResponseData { loginBonusList = [] };
        var inTutorial = !_db.GetCompletedTutorialDfs(acc.Id).Contains(44) && !s.ClearedQuestDfs.Contains(100001001);
        if (inTutorial) return (empty, false);

        var rows = Config.LoginBonusCatalog.Where(r => r.Enabled).ToList();
        if (rows.Count == 0) return (empty, false);

        var todayJst = DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd");
        s.LoginBonus ??= new LoginBonusProgressState();
        if (s.LoginBonus.LastClaimedJstDate == todayJst) return (empty, false);

        var firstGrp = rows.GroupBy(r => r.BonusId).OrderBy(g => g.Key).First();
        var bonusRows = firstGrp.ToList();
        var first = bonusRows[0];
        var sheetRows = bonusRows.Where(r => r.SheetId == first.SheetId).ToList();
        var maxDay = Math.Max(1, sheetRows.Max(r => r.DayCnt));
        var nextDay = first.IsRepeat
            ? (s.LoginBonus.CurrentDayCnt % maxDay) + 1
            : Math.Min(maxDay, s.LoginBonus.CurrentDayCnt + 1);

        s.LoginBonus.LastClaimedJstDate = todayJst;
        s.LoginBonus.CurrentSheetId = first.SheetId;
        s.LoginBonus.CurrentDayCnt = nextDay;

        // Deliver today's login rewards 1:1 into Present Box (never emit empty arrays; protocol_pitfalls.md #24)
        var todayRewards = sheetRows.Where(r => r.DayCnt == nextDay).ToList();
        var (_, knownWealthDfs) = GetWealthNameLookup();
        s.Presents ??= [];
        foreach (var r in todayRewards)
        {
            if (r.RewardType == AoRewardType.Wealth && r.RewardDf > 0 && r.RewardCnt > 0)
            {
                s.Presents.Add(new PresentInfoData
                {
                    ID = ++s.NextItemId,
                    TTL = L("SRV_TTL_LOGIN", "ログインボーナス"),
                    MSG = LF("SRV_MSG_LOGIN_DAY_FMT", "{0}日目のログインボーナスです。", nextDay),
                    ICON = knownWealthDfs.Contains(r.RewardDf) ? r.RewardDf : 0,
                    EPR = "2099-12-31 23:59:59",
                    SND = NowJstString(),
                    ITEM = null,
                    WTH = [new PresentWealthInfoData { DF = r.RewardDf, CNT = r.RewardCnt }],
                    CHR = null
                });
            }
            else if (r.RewardType == AoRewardType.Item && r.RewardDf > 0 && r.RewardCnt > 0)
            {
                s.Presents.Add(new PresentInfoData
                {
                    ID = ++s.NextItemId,
                    TTL = L("SRV_TTL_LOGIN", "ログインボーナス"),
                    MSG = LF("SRV_MSG_LOGIN_DAY_FMT", "{0}日目のログインボーナスです。", nextDay),
                    ICON = 0, // PresentListItem.Init treats ICON != 0 strictly as wealth.json DF; 0 renders default gift box
                    EPR = "2099-12-31 23:59:59",
                    SND = NowJstString(),
                    ITEM = [new PresentItemInfoData { DF = r.RewardDf, CNT = r.RewardCnt, QTY = Math.Max(1, r.RewardQty), TRT = r.RewardTrt }],
                    WTH = null,
                    CHR = null
                });
            }
        }

        var sheetInfos = bonusRows
            .GroupBy(r => r.SheetId)
            .OrderBy(g => g.Key)
            .Select(sg => new LoginBonusSheetInfoData
            {
                sheetId = sg.Key,
                dailyInfos = sg
                    .GroupBy(r => r.DayCnt)
                    .OrderBy(dg => dg.Key)
                    .Select(dg =>
                    {
                        var sample = dg.First();
                        return new LoginBonusDailyInfoData
                        {
                            dayCnt = dg.Key,
                            adv = sample.Adv,
                            charaDf = sample.CharaDf,
                            rewards = dg.Select(r => new RewardInfoExtData
                            {
                                TYPE = (int)r.RewardType,
                                DF = r.RewardDf,
                                CNT = r.RewardCnt,
                                QTY = r.RewardQty,
                                TRT = r.RewardTrt,
                                LV = 1,
                                PRC = 0,
                                DESC = L($"SRV_LOGIN_{r.BonusId}_{r.DayCnt}_DESC", r.Desc)
                            }).ToList()
                        };
                    }).ToList()
            }).ToList();

        var data = new LoginBonusResponseData
        {
            loginBonusList =
            [
                new LoginBonusData
                {
                    bonusId = first.BonusId,
                    type = (int)first.BonusType,
                    isRepeat = first.IsRepeat ? 1 : 0,
                    open = first.OpenDate,
                    close = first.CloseDate,
                    sheetInfos = sheetInfos,
                    sheetIdNow = first.SheetId,
                    dayCntNow = nextDay,
                    banner = new ShopBannerData { IMG = "Banner/02_Gacha/banner_gacha_event_tutorial", URL = string.Empty, ATTRS = [] }
                }
            ]
        };
        return (data, true);
    }

    #endregion

    #region Fairy Pick (com/fairy/*)

    public FairyItemInfoData[] GetFairyAreas(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var unlockedAreas = (s.Areas.LIST ?? []).Select(a => a.DF).ToHashSet();
            var clearedCh = GetHighestClearedMainChapterLocked(s);
            return Config.FairyPickConfigs
                .Where(c => c.Enabled && c.AreaId > 0 && c.AreaId != 99 && unlockedAreas.Contains(c.AreaId) && clearedCh >= c.MinAreaUnlockChapter)
                .Select(c => new FairyItemInfoData
                {
                    FLD = c.AreaId,
                    DGN = c.DungeonId,
                    ABL = 1
                })
                .ToArray();
        }
    }

    public FairyItemInfoData GetFairyItemArea(PlayerAccount acc, int itemDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var unlockedAreas = (s.Areas.LIST ?? []).Select(a => a.DF).ToHashSet();
            var enabledAreas = Config.FairyPickConfigs
                .Where(c => c.Enabled && c.AreaId > 0 && c.AreaId != 99)
                .Select(c => c.AreaId)
                .ToHashSet();

            var match = Config.GatherDropPools.FirstOrDefault(r => r.ItemDf == itemDf && enabledAreas.Contains(r.AreaId));
            if (match is null)
            {
                return new FairyItemInfoData { FLD = 0, DGN = 0, ABL = 0 };
            }
            return new FairyItemInfoData
            {
                FLD = match.AreaId,
                DGN = 0,
                ABL = unlockedAreas.Contains(match.AreaId) ? 1 : 0
            };
        }
    }

    public (int Err, List<PopupInfoData>? Pop, FairyPickResultData[] Results, InventoryListData? InvAdd, InventoryListData FullInv, WealthListData Wealth, AlchemyUserInfoData? Alc, QuestSummaryData? QuestDelta)
        ExecuteFairyPick(PlayerAccount acc, FairyPickRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var fld = req?.FLD ?? 0;
            var cnt = Math.Clamp(req?.CNT ?? 1, 1, 10);
            var unlockedAreas = (s.Areas.LIST ?? []).Select(a => a.DF).ToHashSet();
            var fpCfg = Config.FairyPickConfigs.FirstOrDefault(c => c.Enabled && c.AreaId == fld && c.DungeonId == (req?.DGN ?? 0));
            if (fpCfg is null || !unlockedAreas.Contains(fpCfg.AreaId))
            {
                return (1, MakeEnhanceErrorPop(L("SRV_TTL_FAIRY", "妖精さんのお手伝い"), L("SRV_MSG_FAIRY_BAD_AREA", "指定されたエリアは選択できません。")), [], null, s.Inventory, s.Wealth, null, null);
            }

            var cost = cnt * Math.Max(1, Config.Global.FairyPickTicketCost);
            if (GetWealthAmountLocked(s, (int)AoWealthType.FairyTicket) < cost)
            {
                return (1, MakeEnhanceErrorPop(L("SRV_TTL_FAIRY", "妖精さんのお手伝い"), L("SRV_MSG_FAIRY_NO_TKT", "妖精チケットが不足しています。")), [], null, s.Inventory, s.Wealth, null, null);
            }

            TrySpendWealthLocked(s, (int)AoWealthType.FairyTicket, cost);

            var pool = Config.GatherDropPools.Where(r => r.AreaId == fpCfg.AreaId && r.PoolMode == AoGatherPoolMode.Normal).ToList();
            if (pool.Count == 0)
            {
                pool = Config.GatherDropPools.Where(r => r.AreaId == 1 && r.PoolMode == AoGatherPoolMode.Normal).ToList();
            }
            var weighted = pool.Select((p, idx) => (idx, Math.Max(1, p.Weight))).ToArray();
            var areaLv = GetAreaLevel(fpCfg.AreaId);
            var ruleKey = string.IsNullOrWhiteSpace(fpCfg.QualityRuleKey) ? "GatherUnbuffed" : fpCfg.QualityRuleKey;

            var results = new List<FairyPickResultData>(cnt);
            var added = new List<InventoryInfoData>();
            var changedQuests = new List<QuestDetailData>();

            for (var no = 1; no <= cnt; no++)
            {
                var got = new List<FairyPickGetItemData>(fpCfg.ItemsPerTicket);
                for (var k = 0; k < fpCfg.ItemsPerTicket; k++)
                {
                    var row = pool[PickWeightedId(weighted, fallback: 0)];
                    var (qty, rawTrtLv) = RollByQualityRule(ruleKey, 10, 39);
                    var trtId = 0;
                    if (rawTrtLv > 0)
                    {
                        var fam = ResolveGatherTraitFamilyForItem(areaLv, row.ItemDf);
                        trtId = ResolveTraitId(fam, rawTrtLv);
                    }
                    var item = CreateInventoryItem(++s.NextItemId, row.ItemDf, GetItemCategory(row.ItemDf), qty: qty, plc: (int)AoInventoryPlace.Rucksack, trt: trtId);
                    s.Inventory.RCK ??= [];
                    s.Inventory.RCK.Add(item);
                    added.Add(item);
                    got.Add(new FairyPickGetItemData { DF = item.DF, QTY = item.QTY, TRT = item.TRT });
                }
                results.Add(new FairyPickResultData { NO = no, ITM = [.. got] });
            }

            if (added.Count > 0)
            {
                s.Stats.TotalGatherCount += added.Count;
                RecordDailyProgressLocked(s, AoDailyMissionMetricKind.Gather, added.Count);
                foreach (var it in added.ToList())
                {
                    TryAdvanceGatherQuestLocked(acc, s, it.DF, changedQuests, added);
                }
            }
            var alcUnlocked = added.Count > 0 && UnlockRecipesForObtainedItemsLocked(s, added.Select(x => x.DF));
            SyncInventoryCounts(s.Inventory, s);
            SaveLocked(acc.Id, s);

            return (
                0,
                null,
                [.. results],
                MakeInvAdd([.. added]),
                s.Inventory,
                s.Wealth,
                alcUnlocked ? s.Alchemy : null,
                changedQuests.Count > 0 ? BuildLocalizedQuestSummary(changedQuests) : null);
        }
    }

    #endregion

    #region Inventory Restore (還元)

    public (int Err, List<PopupInfoData>? Pop, RestoreData Data, InventoryListData? InvAdd, InventoryListData FullInv, WealthListData Wealth)
        ExecuteInventoryRestore(PlayerAccount acc, InventoryRestoreRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var ids = req?.LIST?.Select(x => x.ID).Where(id => id > 0).Distinct().ToList() ?? [];
            if (ids.Count == 0)
            {
                return (1, MakeEnhanceErrorPop(L("SRV_TTL_RESTORE_ERR", "還元エラー"), L("SRV_MSG_RESTORE_EMPTY", "還元するアイテムを選択してください。")), new RestoreData(), null, s.Inventory, s.Wealth);
            }

            var itemMasters = GetItemMasterLookup().ByDf;
            var rules = Config.RestoreRules.Where(r => r.Enabled).ToList();
            var mult = Config.Global.RestoreEtherMultiplier > 0 ? Config.Global.RestoreEtherMultiplier : 1.0;

            var restoredCount = 0;
            var totalEther = 0;
            var added = new List<InventoryInfoData>();
            var getItems = new List<RestoreGetItemData>();

            foreach (var id in ids)
            {
                var target = s.Inventory.RCK?.FirstOrDefault(x => x.ID == id)
                    ?? s.Inventory.CON?.FirstOrDefault(x => x.ID == id);
                if (target is null || target.EC != 0 || target.HLD != 0) continue;

                s.Inventory.RCK?.RemoveAll(x => x.ID == id);
                s.Inventory.CON?.RemoveAll(x => x.ID == id);
                restoredCount++;

                itemMasters.TryGetValue(target.DF, out var master);
                var baseMn = master is { RstMn: > 0 } ? master.RstMn : 10;
                var ether = Math.Max(1, (int)Math.Round(baseMn * mult));

                var rule = rules.FirstOrDefault(r => r.ItemDf == target.DF)
                    ?? rules.FirstOrDefault(r => r.ItemDf == 0 && r.ItemCateg == target.CATEG);
                if (rule is not null)
                {
                    ether = Math.Max(1, ether + rule.BonusEther);
                    if (rule.ReturnItemDf > 0 && rule.ReturnItemCnt > 0)
                    {
                        for (var c = 0; c < rule.ReturnItemCnt; c++)
                        {
                            var retItem = CreateInventoryItem(++s.NextItemId, rule.ReturnItemDf, GetItemCategory(rule.ReturnItemDf), qty: Math.Max(1, rule.ReturnItemQty), plc: (int)AoInventoryPlace.Rucksack);
                            s.Inventory.RCK ??= [];
                            s.Inventory.RCK.Add(retItem);
                            added.Add(retItem);
                            getItems.Add(new RestoreGetItemData { ID = retItem.ID, DF = retItem.DF });
                        }
                    }
                }
                totalEther += ether;
            }

            if (restoredCount == 0)
            {
                return (1, MakeEnhanceErrorPop(L("SRV_TTL_RESTORE_ERR", "還元エラー"), L("SRV_MSG_RESTORE_NONE", "還元できるアイテムがありません。")), new RestoreData(), null, s.Inventory, s.Wealth);
            }

            AddWealthLocked(s, (int)AoWealthType.Ether, totalEther);
            if (added.Count > 0)
            {
                UnlockRecipesForObtainedItemsLocked(s, added.Select(x => x.DF));
            }
            SyncInventoryCounts(s.Inventory, s);
            SaveLocked(acc.Id, s);

            return (0, null, new RestoreData { GET = [.. getItems] }, MakeInvAdd([.. added]), s.Inventory, s.Wealth);
        }
    }

    #endregion

    #region Battle Revive

    public (int Err, List<PopupInfoData>? Pop, WealthListData Wealth, InventoryListData Inv)
        ExecuteBattleRevive(PlayerAccount acc, int useDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var isTicket = useDf == (int)AoWealthType.ReviveTicket;
            var wthDf = isTicket ? (int)AoWealthType.ReviveTicket : (int)AoWealthType.Cole;
            var cost = isTicket
                ? Math.Max(1, Config.Global.BattleReviveTicketCost)
                : Math.Max(1, Config.Global.BattleReviveColeCost);

            if (!TrySpendWealthLocked(s, wthDf, cost))
            {
                return (1, MakeEnhanceErrorPop(L("SRV_TTL_REVIVE_ERR", "コンティニューエラー"), L("SRV_MSG_REVIVE_NO_CUR", "復活チケットまたはコールが不足しています。")), s.Wealth, s.Inventory);
            }

            SaveLocked(acc.Id, s);
            return (0, null, s.Wealth, s.Inventory);
        }
    }

    #endregion

    #region Profile Edit (com/profile/*)

    private DegreeInfoData[] BuildUnlockedProfileTitlesLocked(PlayerGameState s)
    {
        var list = new List<DegreeInfoData> { new() { DF = 1, STP = 1 } };
        var seen = new HashSet<(int, int)> { (1, 1) };
        var hardUnlocked = GetHighestClearedMainChapterLocked(s) >= Config.QuestChapterPolicy.HardModeUnlockChapter;

        foreach (var r in Config.DegreeMissionRules)
        {
            if (r.DegreeDf == 1001 && !hardUnlocked) continue;
            if (EvaluateMetricLocked(s, r) >= r.Border && seen.Add((r.DegreeDf, r.Step)))
            {
                list.Add(new DegreeInfoData { DF = r.DegreeDf, STP = r.Step });
            }
        }
        return [.. list];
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
            var ttls = BuildUnlockedProfileTitlesLocked(s);

            return new PlayerInfoData
            {
                UID = acc.Id,
                UCD = acc.Code,
                NA = acc.Name,
                TTL = s.EquippedTitle ?? new DegreeInfoData { DF = 1, STP = 1 },
                CMT = s.ProfileComment ?? string.Empty,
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
                TTLS = ttls
            };
        }
    }

    public (int Err, List<PopupInfoData>? Pop) UpdateProfileComment(PlayerAccount acc, string? comment)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var maxLen = Math.Max(1, Config.Global.ProfileCommentMaxLength);
            var cleaned = (comment ?? string.Empty).Replace("\r", string.Empty).Replace("\n", " ").Trim();
            if (cleaned.Length > maxLen)
            {
                cleaned = cleaned[..maxLen];
            }
            s.ProfileComment = cleaned;
            SaveLocked(acc.Id, s);
            return (0, null);
        }
    }

    public (int Err, List<PopupInfoData>? Pop) UpdateProfileTitle(PlayerAccount acc, DegreeInfoData? title)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (title is null || title.DF <= 0)
            {
                s.EquippedTitle = new DegreeInfoData { DF = 0, STP = 0 };
                SaveLocked(acc.Id, s);
                return (0, null);
            }

            var unlocked = BuildUnlockedProfileTitlesLocked(s);
            if (!unlocked.Any(t => t.DF == title.DF && t.STP == title.STP))
            {
                return (1, MakeEnhanceErrorPop(L("SRV_TTL_TITLE_ERR", "称号エラー"), L("SRV_MSG_TITLE_LOCKED", "未獲得の称号は設定できません。")));
            }

            s.EquippedTitle = new DegreeInfoData { DF = title.DF, STP = title.STP };
            SaveLocked(acc.Id, s);
            return (0, null);
        }
    }

    #endregion
}
