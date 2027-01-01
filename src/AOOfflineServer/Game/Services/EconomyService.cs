using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class EconomyService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly WorldRuleService _worldRule;
    private readonly QuestService _quest;
    private readonly RecipeService _recipe;
    private readonly DegreeService _degree;
    private readonly DailyMissionService _dailyMission;
    private readonly FieldService _field;

    public EconomyService(PlayerStateStore store, IMasterDataRepository master, WorldRuleService worldRule, QuestService quest, RecipeService recipe, DegreeService degree, DailyMissionService dailyMission, FieldService field)
    {
        _store = store;
        _master = master;
        _worldRule = worldRule;
        _quest = quest;
        _recipe = recipe;
        _degree = degree;
        _dailyMission = dailyMission;
        _field = field;
    }

    internal (LoginBonusResponseData Response, bool Awarded) EvaluateLoginBonusLocked(PlayerAccount acc, PlayerGameState s)
    {
        var empty = new LoginBonusResponseData { loginBonusList = [] };
        var inTutorial = !_store.Db.GetCompletedTutorialDfs(acc.Id).Contains(44) && !s.ClearedQuestDfs.Contains(_store.Config.Global.TutorialCompleteQuestDf);
        if (inTutorial) return (empty, false);

        var rows = _store.Config.LoginBonusCatalog.Where(r => r.Enabled).ToList();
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
        var (_, knownWealthDfs) = _master.GetWealthNameLookup();
        s.Presents ??= [];
        foreach (var r in todayRewards)
        {
            if (r.RewardType == AoRewardType.Wealth && r.RewardDf > 0 && r.RewardCnt > 0)
            {
                var nextId = Math.Max(++s.NextItemId, (s.Presents.Count > 0 ? s.Presents.Max(p => p.ID) : 0) + 1);
                s.NextItemId = nextId;
                s.Presents.Add(new PresentInfoData
                {
                    ID = nextId,
                    TTL = _store.L("SRV_TTL_LOGIN", "ログインボーナス"),
                    MSG = _store.LF("SRV_MSG_LOGIN_DAY_FMT", "{0}日目のログインボーナスです。", nextDay),
                    ICON = knownWealthDfs.Contains(r.RewardDf) ? r.RewardDf : 0,
                    EPR = "2099-12-31 23:59:59",
                    SND = PlayerStateStore.NowJstString(),
                    ITEM = null,
                    WTH = [new PresentWealthInfoData { DF = r.RewardDf, CNT = r.RewardCnt }],
                    CHR = null
                });
            }
            else if (r.RewardType == AoRewardType.Item && r.RewardDf > 0 && r.RewardCnt > 0)
            {
                var nextId = Math.Max(++s.NextItemId, (s.Presents.Count > 0 ? s.Presents.Max(p => p.ID) : 0) + 1);
                s.NextItemId = nextId;
                s.Presents.Add(new PresentInfoData
                {
                    ID = nextId,
                    TTL = _store.L("SRV_TTL_LOGIN", "ログインボーナス"),
                    MSG = _store.LF("SRV_MSG_LOGIN_DAY_FMT", "{0}日目のログインボーナスです。", nextDay),
                    ICON = 0, // PresentListItem.Init treats ICON != 0 strictly as wealth.json DF; 0 renders default gift box
                    EPR = "2099-12-31 23:59:59",
                    SND = PlayerStateStore.NowJstString(),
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
                                DESC = _store.L($"SRV_LOGIN_{r.BonusId}_{r.DayCnt}_DESC", r.Desc)
                            }).ToList()
                        };
                    }).ToList()
            }).ToList();

        // OG LoginBonus.InitNextBonus looks up sheetIdNow + 1 & dayCntNow + 1 on Day 7 when isRepeat == 1;
        // without the preview sheet, the attendance dialog silently aborts and hangs forever.
        if (first.IsRepeat && nextDay % 7 == 0 && !sheetInfos.Any(sh => sh.sheetId == first.SheetId + 1))
        {
            var templateSheet = sheetInfos.FirstOrDefault(sh => sh.sheetId == first.SheetId) ?? sheetInfos[0];
            var previewDays = templateSheet.dailyInfos
                .OrderBy(d => d.dayCnt)
                .Take(7)
                .Select((d, idx) => new LoginBonusDailyInfoData
                {
                    dayCnt = nextDay + idx + 1,
                    adv = d.adv,
                    // ObserveNextpage loads LG_{tomorrow.charaDf:D4}_003.asset; APK ships only 3 and 1002.
                    charaDf = d.charaDf is 3 or 1002 ? d.charaDf : 3,
                    rewards = d.rewards.Select(r => new RewardInfoExtData
                    {
                        TYPE = r.TYPE,
                        DF = r.DF,
                        CNT = r.CNT,
                        QTY = r.QTY,
                        TRT = r.TRT,
                        LV = r.LV,
                        PRC = r.PRC,
                        DESC = r.DESC
                    }).ToList()
                }).ToList();

            sheetInfos.Add(new LoginBonusSheetInfoData
            {
                sheetId = first.SheetId + 1,
                dailyInfos = previewDays
            });
        }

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

    public FairyItemInfoData[] GetFairyAreas(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var unlockedAreas = (s.Areas.LIST ?? []).Select(a => a.DF).ToHashSet();
            var clearedCh = _store.GetHighestClearedMainChapterLocked(s);
            return _store.Config.FairyPickConfigs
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
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var unlockedAreas = (s.Areas.LIST ?? []).Select(a => a.DF).ToHashSet();
            var enabledAreas = _store.Config.FairyPickConfigs
                .Where(c => c.Enabled && c.AreaId > 0 && c.AreaId != 99)
                .Select(c => c.AreaId)
                .ToHashSet();

            var match = _store.Config.GatherDropPools.FirstOrDefault(r => r.ItemDf == itemDf && enabledAreas.Contains(r.AreaId));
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
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var fld = req?.FLD ?? 0;
            var cnt = Math.Clamp(req?.CNT ?? 1, 1, 10);
            var unlockedAreas = (s.Areas.LIST ?? []).Select(a => a.DF).ToHashSet();
            var fpCfg = _store.Config.FairyPickConfigs.FirstOrDefault(c => c.Enabled && c.AreaId == fld && c.DungeonId == (req?.DGN ?? 0));
            if (fpCfg is null || !unlockedAreas.Contains(fpCfg.AreaId))
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_FAIRY", "妖精さんのお手伝い"), _store.L("SRV_MSG_FAIRY_BAD_AREA", "指定されたエリアは選択できません。")), [], null, s.Inventory, s.Wealth, null, null);
            }

            var cost = cnt * Math.Max(1, _store.Config.Global.FairyPickTicketCost);
            if (PlayerStateStore.GetWealthAmountLocked(s, (int)AoWealthType.FairyTicket) < cost)
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_FAIRY", "妖精さんのお手伝い"), _store.L("SRV_MSG_FAIRY_NO_TKT", "妖精チケットが不足しています。")), [], null, s.Inventory, s.Wealth, null, null);
            }

            PlayerStateStore.TrySpendWealthLocked(s, (int)AoWealthType.FairyTicket, cost);

            var pool = _store.Config.GatherDropPools.Where(r => r.AreaId == fpCfg.AreaId && r.PoolMode == AoGatherPoolMode.Normal).ToList();
            if (pool.Count == 0)
            {
                pool = _store.Config.GatherDropPools.Where(r => r.AreaId == 1 && r.PoolMode == AoGatherPoolMode.Normal).ToList();
            }
            var weighted = pool.Select((p, idx) => (idx, Math.Max(1, p.Weight))).ToArray();
            var areaLv = _master.GetAreaLevel(fpCfg.AreaId);
            var ruleKey = string.IsNullOrWhiteSpace(fpCfg.QualityRuleKey) ? "GatherUnbuffed" : fpCfg.QualityRuleKey;

            var results = new List<FairyPickResultData>(cnt);
            var added = new List<InventoryInfoData>();
            var changedQuests = new List<QuestDetailData>();

            for (var no = 1; no <= cnt; no++)
            {
                var got = new List<FairyPickGetItemData>(fpCfg.ItemsPerTicket);
                for (var k = 0; k < fpCfg.ItemsPerTicket; k++)
                {
                    var row = pool[PlayerStateStore.PickWeightedId(weighted, fallback: 0)];
                    var (qty, rawTrtLv) = _worldRule.RollByQualityRule(ruleKey, 10, 39);
                    var trtId = 0;
                    if (rawTrtLv > 0)
                    {
                        var fam = _worldRule.ResolveGatherTraitFamilyForItem(areaLv, row.ItemDf);
                        trtId = _master.ResolveTraitId(fam, rawTrtLv);
                    }
                    var item = _store.CreateInventoryItem(++s.NextItemId, row.ItemDf, _store.GetItemCategory(row.ItemDf), qty: qty, plc: (int)AoInventoryPlace.Rucksack, trt: trtId);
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
                _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.Gather, added.Count);
                foreach (var it in added.ToList())
                {
                    _field.TryAdvanceGatherQuestLocked(acc, s, it.DF, changedQuests, added);
                }
            }
            var alcUnlocked = added.Count > 0 && _recipe.UnlockRecipesForObtainedItemsLocked(s, added.Select(x => x.DF));
            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SyncInventoryCounts(s.Inventory, s);
            _store.SaveLocked(acc.Id, s);

            return (
                0,
                null,
                [.. results],
                _store.MakeInvAdd([.. added]),
                s.Inventory,
                s.Wealth,
                alcUnlocked ? s.Alchemy : null,
                changedQuests.Count > 0 ? _store.BuildLocalizedQuestSummary(changedQuests) : null);
        }
    }

    public (int Err, List<PopupInfoData>? Pop, RestoreData Data, InventoryListData? InvAdd, InventoryListData FullInv, WealthListData Wealth)
        ExecuteInventoryRestore(PlayerAccount acc, InventoryRestoreRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var ids = req?.LIST?.Select(x => x.ID).Where(id => id > 0).Distinct().ToList() ?? [];
            if (ids.Count == 0)
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_RESTORE_ERR", "還元エラー"), _store.L("SRV_MSG_RESTORE_EMPTY", "還元するアイテムを選択してください。")), new RestoreData(), null, s.Inventory, s.Wealth);
            }

            var itemMasters = _master.GetItemMasterLookup().ByDf;
            var rules = _store.Config.RestoreRules.Where(r => r.Enabled).ToList();
            var mult = _store.Config.Global.RestoreEtherMultiplier > 0 ? _store.Config.Global.RestoreEtherMultiplier : 1.0;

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
                            var retItem = _store.CreateInventoryItem(++s.NextItemId, rule.ReturnItemDf, _store.GetItemCategory(rule.ReturnItemDf), qty: Math.Max(1, rule.ReturnItemQty), plc: (int)AoInventoryPlace.Rucksack);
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
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_RESTORE_ERR", "還元エラー"), _store.L("SRV_MSG_RESTORE_NONE", "還元できるアイテムがありません。")), new RestoreData(), null, s.Inventory, s.Wealth);
            }

            PlayerStateStore.AddWealthLocked(s, (int)AoWealthType.Ether, totalEther);
            if (added.Count > 0)
            {
                _recipe.UnlockRecipesForObtainedItemsLocked(s, added.Select(x => x.DF));
            }
            _store.SyncInventoryCounts(s.Inventory, s);
            _store.SaveLocked(acc.Id, s);

            return (0, null, new RestoreData { GET = [.. getItems] }, _store.MakeInvAdd([.. added]), s.Inventory, s.Wealth);
        }
    }

    public (int Err, List<PopupInfoData>? Pop, WealthListData Wealth, InventoryListData Inv)
        ExecuteBattleRevive(PlayerAccount acc, int useDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var isTicket = useDf == (int)AoWealthType.ReviveTicket;
            var wthDf = isTicket ? (int)AoWealthType.ReviveTicket : (int)AoWealthType.Cole;
            var cost = isTicket
                ? Math.Max(1, _store.Config.Global.BattleReviveTicketCost)
                : Math.Max(1, _store.Config.Global.BattleReviveColeCost);

            if (!PlayerStateStore.TrySpendWealthLocked(s, wthDf, cost))
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_REVIVE_ERR", "コンティニューエラー"), _store.L("SRV_MSG_REVIVE_NO_CUR", "復活チケットまたはコールが不足しています。")), s.Wealth, s.Inventory);
            }

            _store.SaveLocked(acc.Id, s);
            return (0, null, s.Wealth, s.Inventory);
        }
    }

    internal DegreeInfoData[] BuildUnlockedProfileTitlesLocked(PlayerGameState s)
    {
        var list = new List<DegreeInfoData> { new() { DF = 1, STP = 1 } };
        var seen = new HashSet<(int, int)> { (1, 1) };
        var hardUnlocked = _store.GetHighestClearedMainChapterLocked(s) >= _store.Config.QuestChapterPolicy.HardModeUnlockChapter;

        foreach (var r in _store.Config.DegreeMissionRules)
        {
            if (r.DegreeDf == 1001 && !hardUnlocked) continue;
            if (_degree.EvaluateMetricLocked(s, r) >= r.Border && seen.Add((r.DegreeDf, r.Step)))
            {
                list.Add(new DegreeInfoData { DF = r.DegreeDf, STP = r.Step });
            }
        }
        return [.. list];
    }

    public PlayerInfoData GetPlayerInfo(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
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
                LAT = PlayerStateStore.NowJstString(),
                LLT = PlayerStateStore.NowJstString(),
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
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var maxLen = Math.Max(1, _store.Config.Global.ProfileCommentMaxLength);
            var cleaned = (comment ?? string.Empty).Replace("\r", string.Empty).Replace("\n", " ").Trim();
            if (cleaned.Length > maxLen)
            {
                cleaned = cleaned[..maxLen];
            }
            s.ProfileComment = cleaned;
            _store.SaveLocked(acc.Id, s);
            return (0, null);
        }
    }

    public (int Err, List<PopupInfoData>? Pop) UpdateProfileTitle(PlayerAccount acc, DegreeInfoData? title)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (title is null || title.DF <= 0)
            {
                s.EquippedTitle = new DegreeInfoData { DF = 0, STP = 0 };
                _store.SaveLocked(acc.Id, s);
                return (0, null);
            }

            var unlocked = BuildUnlockedProfileTitlesLocked(s);
            if (!unlocked.Any(t => t.DF == title.DF && t.STP == title.STP))
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_TITLE_ERR", "称号エラー"), _store.L("SRV_MSG_TITLE_LOCKED", "未獲得の称号は設定できません。")));
            }

            s.EquippedTitle = new DegreeInfoData { DF = title.DF, STP = title.STP };
            _store.SaveLocked(acc.Id, s);
            return (0, null);
        }
    }
}
