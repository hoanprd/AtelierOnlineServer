using System.Collections.Concurrent;
using AOPrivateServer.Config;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed partial class PlayerStateService
{
    #region Village (TownMap) & Dungeon (PartsProcedural + FieldDungeon)

    private sealed record DungeonSpotMeta(int SpotKind, int GatherAreaId, int QualityBonus);

    private readonly ConcurrentDictionary<(long PlayerId, int DungeonId, int FloorNo, int SpotNo), DungeonSpotMeta> _dungeonSpotMeta = new();
    private readonly ConcurrentDictionary<(long PlayerId, int DungeonId, int FloorNo, int GimmickNo), int> _dungeonGimmickPos = new();

    private VillageConfigRow ResolveVillageConfig(int townId)
    {
        if (Config.Villages.TryGetValue(townId, out var cfg)) return cfg;
        return new VillageConfigRow(townId > 0 ? townId : 1, $"村{townId}", 1, 0, 0, Enabled: true);
    }

    public (VillageInfoData Info, QuestSummaryData? QuestDelta, InventoryListData? InvAdd, WealthListData Wealth, AlchemyUserInfoData? Alc, PartyInfoData? Party)
        OnEnterVillage(PlayerAccount acc, int townId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            var cfg = ResolveVillageConfig(townId);
            var changedQuests = new List<QuestDetailData>();
            var invAdded = new List<InventoryInfoData>();
            var anyPartyChanged = false;

            foreach (var q in s.Quests.ToList())
            {
                if (q.STT != (int)AoQuestState.Ordering || q.VIL is null || q.VIL.Length == 0) continue;
                var hit = false;
                foreach (var cond in q.VIL)
                {
                    if (cond.NOW >= cond.BDR) continue;
                    if (cond.DF != townId && cond.DF != 0) continue;
                    cond.NOW = Math.Min(cond.BDR, cond.NOW + 1);
                    hit = true;
                }
                if (!hit) continue;
                if (MasterQuestCatalog.AreAllConditionsSatisfied(q))
                {
                    foreach (var d in CompleteQuestLocked(acc, s, q, invAdded, out var pChg))
                    {
                        if (changedQuests.All(x => x.DF != d.DF)) changedQuests.Add(d);
                        if (pChg) anyPartyChanged = true;
                    }
                }
                else if (changedQuests.All(x => x.DF != q.DF))
                {
                    changedQuests.Add(q);
                }
            }

            if (changedQuests.Count > 0 || invAdded.Count > 0)
            {
                SaveLocked(acc.Id, s);
            }

            var info = new VillageInfoData
            {
                DF = townId > 0 ? townId : 1,
                CNT = Math.Max(0, cfg.InnCostCole)
            };
            return (
                info,
                changedQuests.Count > 0 ? new QuestSummaryData { LIST = [.. changedQuests] } : null,
                invAdded.Count > 0 ? MakeInvAdd([.. invAdded]) : null,
                s.Wealth,
                s.Recipes.Count != recipesBefore ? s.Alchemy : null,
                anyPartyChanged ? s.Party : null);
        }
    }

    public (int Err, List<PopupInfoData>? Pop, PartyInfoData Party, WealthListData Wealth, VillageHealData Heal)
        HealAtVillage(PlayerAccount acc, int townId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var cfg = ResolveVillageConfig(townId);
            var cost = Math.Max(0, cfg.InnCostCole);
            if (cost > 0 && GetWealthAmountLocked(s, (int)AoWealthType.Cole) < cost)
            {
                return (
                    1,
                    [new PopupInfoData { TYPE = 1, CAP = "宿屋", MSG = "コールが不足しています。", BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                    s.Party,
                    s.Wealth,
                    new VillageHealData { HEAL = 0 });
            }

            if (cost > 0)
            {
                TrySpendWealthLocked(s, (int)AoWealthType.Cole, cost);
            }

            // PartyMemberData does not store runtime HP; client restores party HP/status on HEAL == 1.
            SaveLocked(acc.Id, s);
            return (0, null, s.Party, s.Wealth, new VillageHealData { HEAL = 1 });
        }
    }

    private DungeonProgressState GetOrCreateDungeonProgressLocked(PlayerGameState s, int dungeonId)
    {
        s.DungeonProgress ??= [];
        if (!s.DungeonProgress.TryGetValue(dungeonId, out var prog))
        {
            prog = new DungeonProgressState { ReachedFloorMax = 1, UnlockedWayPoints = [1], UnlockedDifficulties = [1] };
            s.DungeonProgress[dungeonId] = prog;
        }
        prog.UnlockedWayPoints ??= [1];
        prog.UnlockedDifficulties ??= [1];
        if (!prog.UnlockedWayPoints.Contains(1)) prog.UnlockedWayPoints.Add(1);
        if (!prog.UnlockedDifficulties.Contains(1)) prog.UnlockedDifficulties.Add(1);
        if (prog.ReachedFloorMax < 1) prog.ReachedFloorMax = 1;
        return prog;
    }

    private static bool EvaluateQuestUnlockLocked(PlayerGameState s, int questDf, AoDungeonUnlockMode mode)
    {
        if (questDf <= 0 || mode == AoDungeonUnlockMode.None) return true;
        if (s.ClearedQuestDfs.Contains(questDf)) return true;
        if (mode == AoDungeonUnlockMode.QuestOrderedOrCleared)
        {
            return s.Quests.Any(q => q.DF == questDf && (q.CLR == 1 || q.STT == (int)AoQuestState.Ordering));
        }
        return s.Quests.Any(q => q.DF == questDf && q.CLR == 1);
    }

    private (bool Allowed, DungeonConfigRow? Cfg, int Err, List<PopupInfoData>? Pop, string Reason)
        EvaluateDungeonAccessLocked(PlayerGameState s, int dungeonId)
    {
        if (!Config.Dungeons.TryGetValue(dungeonId, out var dCfg))
        {
            return (
                false,
                null,
                1,
                [new PopupInfoData { TYPE = 1, CAP = "ダンジョン", MSG = "このダンジョンはまだ解放されていません（現在準備中）。", BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                "Unlisted");
        }

        var questUnlocked = EvaluateQuestUnlockLocked(s, dCfg.UnlockQuestDf, dCfg.UnlockMode);
        if (!dCfg.Enabled || !questUnlocked)
        {
            var cap = !string.IsNullOrWhiteSpace(dCfg.Name) ? dCfg.Name : "ダンジョン";
            var msg = !string.IsNullOrWhiteSpace(dCfg.LockedMessage)
                ? dCfg.LockedMessage
                : "このダンジョンはまだ解放されていません。";
            var reason = !dCfg.Enabled ? "Disabled" : "QuestLocked";
            return (
                false,
                dCfg,
                1,
                [new PopupInfoData { TYPE = 1, CAP = cap, MSG = msg, BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                reason);
        }

        return (true, dCfg, 0, null, "Allowed");
    }

    private (DungeonDifficultyData[] Tiers, int MaxUnlockedFloor, List<DungeonFloorRuleRow> Rules)
        EvaluateDungeonTiersLocked(PlayerGameState s, DungeonConfigRow dCfg)
    {
        var rules = Config.DungeonFloorRules
            .Where(r => r.DungeonId == dCfg.DungeonId)
            .OrderBy(r => r.FloorMin)
            .ToList();

        if (rules.Count == 0)
        {
            var fallbackNames = dCfg.DifficultyNames is { Length: > 0 } ? dCfg.DifficultyNames : ["初級"];
            var tiers = fallbackNames
                .Select((nm, i) => new DungeonDifficultyData { NO = i + 1, NAME = nm, ULK = 1, QST = [] })
                .ToArray();
            return (tiers, Math.Max(1, dCfg.MaxFloor), []);
        }

        var resultTiers = new List<DungeonDifficultyData>();
        var maxUnlockedFloor = 1;
        foreach (var grp in rules.GroupBy(r => r.DifficultyNo).OrderBy(g => g.Key))
        {
            var first = grp.First();
            var unlocked = EvaluateQuestUnlockLocked(s, first.UnlockQuestDf, first.TierUnlockMode);
            var tierMaxFloor = grp.Max(r => r.FloorMax);
            if (unlocked && tierMaxFloor > maxUnlockedFloor)
            {
                maxUnlockedFloor = tierMaxFloor;
            }
            var reqQsts = !unlocked && first.UnlockQuestDf > 0
                ? new[] { new DungeonDifficultyQuestData { DF = first.UnlockQuestDf } }
                : [];
            resultTiers.Add(new DungeonDifficultyData
            {
                NO = grp.Key,
                NAME = string.IsNullOrWhiteSpace(first.DifficultyName) ? $"Tier{grp.Key}" : first.DifficultyName,
                ULK = unlocked ? 1 : 0,
                QST = reqQsts
            });
        }
        return ([.. resultTiers], Math.Clamp(maxUnlockedFloor, 1, Math.Max(1, dCfg.MaxFloor)), rules);
    }

    private static DungeonFloorRuleRow? FindFloorRule(IReadOnlyList<DungeonFloorRuleRow> rules, int floorNo) =>
        rules.FirstOrDefault(r => floorNo >= r.FloorMin && floorNo <= r.FloorMax) ?? rules.LastOrDefault();

    private static int ComputeDungeonEnemyLevel(DungeonFloorRuleRow? rule, int floorNo)
    {
        if (rule is null) return Math.Clamp(floorNo + 1, 1, 99);
        var span = Math.Max(1, rule.FloorMax - rule.FloorMin);
        var t = Math.Clamp((double)(floorNo - rule.FloorMin) / span, 0.0, 1.0);
        return Math.Clamp((int)Math.Round(rule.EnemyLvMin + t * (rule.EnemyLvMax - rule.EnemyLvMin)), 1, 99);
    }

    public (DungeonInfoData? Data, int Err, List<PopupInfoData>? Pop, string Reason) TryGetDungeonInfo(PlayerAccount acc, int dungeonId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var (allowed, dCfg, err, pop, reason) = EvaluateDungeonAccessLocked(s, dungeonId);
            if (!allowed || dCfg is null) return (null, err, pop, reason);

            var prog = GetOrCreateDungeonProgressLocked(s, dungeonId);
            var (tiers, _, rules) = EvaluateDungeonTiersLocked(s, dCfg);
            var wayPoints = prog.UnlockedWayPoints
                .OrderBy(f => f)
                .Select(f =>
                {
                    var r = FindFloorRule(rules, f);
                    return new DungeonWayPointData { FLR = f, DTY = r?.DifficultyNo ?? 1 };
                })
                .ToArray();

            var data = new DungeonInfoData
            {
                DTY = tiers,
                WPT = wayPoints,
                REACH_FLR_MAX = prog.ReachedFloorMax
            };
            return (data, 0, null, "Allowed");
        }
    }

    public (int Err, List<PopupInfoData>? Pop, string Reason) CreateDungeon(PlayerAccount acc, int dungeonId)
    {
        var (_, err, pop, reason) = TryGetDungeonInfo(acc, dungeonId);
        if (err != 0) return (err, pop, reason);
        _activeDungeon[acc.Id] = (dungeonId, 1);
        return (0, null, reason);
    }

    public void LeaveDungeon(PlayerAccount acc)
    {
        _activeDungeon.TryRemove(acc.Id, out _);
    }

    public DungeonFloorInfoData GetDungeonFloorInfo(PlayerAccount acc, int dungeonId, int floorNo)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var prog = GetOrCreateDungeonProgressLocked(s, dungeonId);
            var cost = Config.Dungeons.TryGetValue(dungeonId, out var dCfg) ? Math.Max(0, dCfg.WayPointEtherCost) : 0;
            return new DungeonFloorInfoData
            {
                OPN = prog.UnlockedWayPoints.Contains(floorNo) ? 1 : 0,
                AET = cost
            };
        }
    }

    public (int Err, List<PopupInfoData>? Pop, WealthListData Wealth, DungeonFloorInfoData Info) StampDungeonFloor(PlayerAccount acc, int dungeonId, int floorNo)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var flr = Math.Max(1, floorNo);
            var cost = Config.Dungeons.TryGetValue(dungeonId, out var dCfg) ? Math.Max(0, dCfg.WayPointEtherCost) : 0;
            var prog = GetOrCreateDungeonProgressLocked(s, dungeonId);
            if (!prog.UnlockedWayPoints.Contains(flr))
            {
                if (cost > 0 && GetWealthAmountLocked(s, (int)AoWealthType.Ether) < cost)
                {
                    return (
                        1,
                        [new PopupInfoData { TYPE = 1, CAP = "ウェイポイント", MSG = "エーテルが不足しています。", BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                        s.Wealth,
                        new DungeonFloorInfoData { OPN = 0, AET = cost });
                }
                if (cost > 0) TrySpendWealthLocked(s, (int)AoWealthType.Ether, cost);
                prog.UnlockedWayPoints.Add(flr);
                SaveLocked(acc.Id, s);
            }
            return (0, null, s.Wealth, new DungeonFloorInfoData { OPN = 1, AET = cost });
        }
    }

    private static int MapDungeonSpotPosToKind(int pos) => pos switch
    {
        1001 => (int)AoSpotKind.Stone,
        1002 => (int)AoSpotKind.Grass,
        1003 => (int)AoSpotKind.Tree,
        _ => (int)AoSpotKind.Grass
    };

    private string? ResolveFieldDungeonSpawnListName(int dungeonId, int floorNo) => dungeonId switch
    {
        100002 => $"SpawnList_10_10{floorNo}_Dun.txt",
        100003 => $"SpawnList_10_20{floorNo}_Dun.txt",
        _ => null
    };

    private FieldDataPayload BuildFieldDungeonPayloadLocked(
        PlayerAccount acc,
        PlayerGameState s,
        DungeonConfigRow dCfg,
        int floorNo,
        DungeonFloorRuleRow? rule)
    {
        var gatherArea = rule?.GatherAreaId > 0 ? rule.GatherAreaId : dCfg.ReturnArea;
        var qBonus = rule is { GatherQualityBonusPerFloor: > 0 } ? (floorNo / 2) * rule.GatherQualityBonusPerFloor : 0;
        var activeQuestDfs = s.Quests.Where(q => q.STT == (int)AoQuestState.Ordering).Select(q => q.DF).ToHashSet();

        var spt = new List<PickupSpotData>();
        var gim = new List<GimmickSpotData>();
        var ens = new List<EnemySpotData>();

        var slName = ResolveFieldDungeonSpawnListName(dCfg.DungeonId, floorNo);
        if (!string.IsNullOrEmpty(slName) && !string.IsNullOrEmpty(_spawnListDir))
        {
            var slPath = Path.Combine(_spawnListDir, slName);
            if (File.Exists(slPath))
            {
                foreach (var raw in File.ReadAllLines(slPath))
                {
                    var line = raw.Trim();
                    if (string.IsNullOrEmpty(line)) continue;
                    var cols = line.Split(',');
                    if (cols.Length < 11) continue;
                    if (!int.TryParse(cols[0], out var posId) || !int.TryParse(cols[1], out var typeId)) continue;
                    var payload = cols[10].Trim();
                    if (typeId == 4) // Gather spot
                    {
                        var kindPart = payload.Split('/')[0];
                        var spotKind = int.TryParse(kindPart, out var sk) ? sk : (int)AoSpotKind.Grass;
                        var no = spt.Count + 1;
                        spt.Add(new PickupSpotData
                        {
                            NO = no, POS = posId,
                            OC_00 = 1, OC_02 = 1, OC_04 = 1, OC_06 = 1, OC_08 = 1, OC_10 = 1,
                            OC_12 = 1, OC_14 = 1, OC_16 = 1, OC_18 = 1, OC_20 = 1, OC_22 = 1,
                            WEA_FIN = 1, WEA_CLO = 1, WEA_RAI = 1, WEA_SNO = 1, WEA_AFR = 1,
                            ICON = string.Empty, TL = [], PK = string.Empty
                        });
                        _dungeonSpotMeta[(acc.Id, dCfg.DungeonId, floorNo, no)] = new DungeonSpotMeta(spotKind, gatherArea, qBonus);
                    }
                    else if (typeId == 3) // Enemy (quest-gated when posId >= 100_000_000)
                    {
                        if (posId >= 100_000_000 && !activeQuestDfs.Contains(posId)) continue;
                        var qSp = Config.QuestEnemySpawns.FirstOrDefault(x => x.QuestDf == posId || x.EnemyDf == posId);
                        var lv = qSp is { Level: > 0 } ? qSp.Level : ComputeDungeonEnemyLevel(rule, floorNo);
                        var parts = payload.Split('/');
                        var eKind = parts.Length > 0 && int.TryParse(parts[0], out var ek) ? ek : 31;
                        var eSub = parts.Length > 1 && int.TryParse(parts[1], out var es) ? es : 1;
                        var enemyDf = posId >= 100_000_000 ? posId : ResolveEnemyDf(posId, eKind, eSub);
                        ens.Add(new EnemySpotData
                        {
                            NO = ens.Count + 1, POS = posId,
                            OC_00 = 1, OC_02 = 1, OC_04 = 1, OC_06 = 1, OC_08 = 1, OC_10 = 1,
                            OC_12 = 1, OC_14 = 1, OC_16 = 1, OC_18 = 1, OC_20 = 1, OC_22 = 1,
                            WEA_FIN = 1, WEA_CLO = 1, WEA_RAI = 1, WEA_SNO = 1, WEA_AFR = 1,
                            DF = enemyDf, LV = lv, RP = string.Empty
                        });
                    }
                }
            }
        }

        // Fallback: if an active ticket quest belongs to this FieldDungeon and wasn't in SpawnList
        foreach (var qSp in Config.QuestEnemySpawns)
        {
            var isForThis = (dCfg.DungeonId == 100002 && qSp.QuestDf is >= 900000013 and <= 900000039)
                || (dCfg.DungeonId == 100003 && qSp.QuestDf is >= 900000040 and <= 900000042);
            if (!isForThis || !activeQuestDfs.Contains(qSp.QuestDf)) continue;
            if (ens.Any(e => e.DF == qSp.EnemyDf)) continue;
            ens.Add(new EnemySpotData
            {
                NO = ens.Count + 1, POS = qSp.SpotPosId > 0 ? qSp.SpotPosId : qSp.QuestDf,
                OC_00 = 1, OC_02 = 1, OC_04 = 1, OC_06 = 1, OC_08 = 1, OC_10 = 1,
                OC_12 = 1, OC_14 = 1, OC_16 = 1, OC_18 = 1, OC_20 = 1, OC_22 = 1,
                WEA_FIN = 1, WEA_CLO = 1, WEA_RAI = 1, WEA_SNO = 1, WEA_AFR = 1,
                DF = qSp.EnemyDf, LV = Math.Clamp(qSp.Level, 1, 99), RP = string.Empty
            });
        }

        if (ens.Count == 0)
        {
            var fallbackDfs = rule?.NormalEnemyDfs is { Length: > 0 } ? rule.NormalEnemyDfs : dCfg.EnemyPoolDfs;
            var df = fallbackDfs.Length > 0 ? fallbackDfs[0] : 3101;
            ens.Add(new EnemySpotData
            {
                NO = 1, POS = 1,
                OC_00 = 1, OC_02 = 1, OC_04 = 1, OC_06 = 1, OC_08 = 1, OC_10 = 1,
                OC_12 = 1, OC_14 = 1, OC_16 = 1, OC_18 = 1, OC_20 = 1, OC_22 = 1,
                WEA_FIN = 1, WEA_CLO = 1, WEA_RAI = 1, WEA_SNO = 1, WEA_AFR = 1,
                DF = df, LV = ComputeDungeonEnemyLevel(rule, floorNo), RP = string.Empty
            });
        }

        return new FieldDataPayload
        {
            SPT = [.. spt],
            GIM = [.. gim],
            ENS = [.. ens],
            NPC = [],
            EXPR = ResolveFairyPowderExpr(acc.Id)
        };
    }

    public (int Err, List<PopupInfoData>? Pop, string Reason) CreateDungeonFloor(PlayerAccount acc, DungeonFloorCreateRequest? req)
    {
        var did = req?.DF ?? 0;
        var flr = req?.NO > 0 ? req.NO : 1;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var access = EvaluateDungeonAccessLocked(s, did);
            if (!access.Allowed || access.Cfg is null) return (access.Err, access.Pop, access.Reason);

            var dCfg = access.Cfg;
            var (tiers, maxUnlockedFloor, rules) = EvaluateDungeonTiersLocked(s, dCfg);
            if (flr > maxUnlockedFloor)
            {
                var nextLocked = tiers.FirstOrDefault(t => t.ULK == 0);
                var qName = nextLocked?.QST is { Length: > 0 } && GetMasterQuestCatalog().QuestsByDf.TryGetValue(nextLocked.QST[0].DF, out var mq)
                    ? mq.Name
                    : "試練クエスト";
                return (
                    1,
                    [new PopupInfoData { TYPE = 1, CAP = dCfg.Name, MSG = $"クエスト「{qName}」をクリアすると解放されます。", BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                    "FloorTierLocked");
            }

            var rule = FindFloorRule(rules, flr);
            _activeDungeon[acc.Id] = (did, flr);

            FieldDataPayload payload;
            if (dCfg.Kind == AoDungeonKind.FieldDungeon)
            {
                payload = BuildFieldDungeonPayloadLocked(acc, s, dCfg, flr, rule);
            }
            else
            {
                var gatherArea = rule?.GatherAreaId > 0 ? rule.GatherAreaId : dCfg.ReturnArea;
                var qBonus = rule is { GatherQualityBonusPerFloor: > 0 } ? (flr / 2) * rule.GatherQualityBonusPerFloor : 0;
                var activeQuestDfs = s.Quests.Where(q => q.STT == (int)AoQuestState.Ordering).Select(q => q.DF).ToHashSet();
                var catalog = GetMasterQuestCatalog();
                var activeQuestAreaMatches = s.Quests
                    .Where(q => q.STT == (int)AoQuestState.Ordering && q.ARA is { Length: > 0 })
                    .Any(q => q.ARA!.Any(a => a.DF == 4001 && a.NOW < a.BDR)
                        && catalog.QuestsByDf.TryGetValue(q.DF, out var mq)
                        && mq.Ara.Any(ma => ma.Df == 4001 && (ma.Area == 0 || ma.Area == dCfg.ReturnArea)));

                var spt = new List<PickupSpotData>();
                var gim = new List<GimmickSpotData>();
                var ens = new List<EnemySpotData>();

                var idx = 1;
                foreach (var p in req?.PI?.SPT ?? [])
                {
                    var cnt = Math.Max(1, p.CNT);
                    var sk = MapDungeonSpotPosToKind(p.POS);
                    for (var i = 0; i < cnt; i++)
                    {
                        spt.Add(new PickupSpotData { NO = idx, POS = p.POS, ICON = string.Empty, TL = [], PK = string.Empty });
                        _dungeonSpotMeta[(acc.Id, did, flr, idx)] = new DungeonSpotMeta(sk, gatherArea, qBonus);
                        idx++;
                    }
                }

                idx = 1;
                foreach (var g in req?.PI?.GIM ?? [])
                {
                    var cnt = Math.Max(1, g.CNT);
                    for (var i = 0; i < cnt; i++)
                    {
                        // POS=4001 is Game_Spawner_QuestArea on Flow 2 (5F)
                        var isQa = g.POS == 4001;
                        var sta = isQa && !activeQuestAreaMatches ? 1 : 0;
                        gim.Add(new GimmickSpotData { NO = idx, POS = g.POS, DF = isQa ? 4001 : 1, STA = sta, KILL = sta });
                        _dungeonGimmickPos[(acc.Id, did, flr, idx)] = g.POS;
                        idx++;
                    }
                }

                idx = 1;
                var normalPool = rule?.NormalEnemyDfs is { Length: > 0 }
                    ? rule.NormalEnemyDfs
                    : (dCfg.EnemyPoolDfs.Length > 0 ? dCfg.EnemyPoolDfs : [201, 3101, 1701]);
                var normalLv = ComputeDungeonEnemyLevel(rule, flr);
                var isFloorBossFloor = rule is { BossEnemyDf: > 0 } && flr == rule.FloorMax;
                var bossAnchors = new List<int>();
                var hasQuestBoss = false;

                foreach (var e in req?.PI?.ENS ?? [])
                {
                    var cnt = Math.Max(1, e.CNT);
                    if (e.POS >= 100_000_000)
                    {
                        // Quest boss: spawn ONLY while matching quest is Ordering
                        if (!activeQuestDfs.Contains(e.POS)) continue;
                        var qSp = Config.QuestEnemySpawns.FirstOrDefault(x => x.QuestDf == e.POS || x.EnemyDf == e.POS);
                        var qDf = qSp?.EnemyDf ?? e.POS;
                        var qLv = qSp is { Level: > 0 } ? qSp.Level : normalLv;
                        ens.Add(new EnemySpotData { NO = idx++, POS = e.POS, DF = qDf, LV = qLv, RP = string.Empty });
                        hasQuestBoss = true;
                    }
                    else if (e.POS is >= 2997 and <= 2999)
                    {
                        // Collect boss room anchor spawners (2997..2999); emit at most 1 floor boss only on actual boss floor.
                        if (!bossAnchors.Contains(e.POS)) bossAnchors.Add(e.POS);
                    }
                    else
                    {
                        for (var i = 0; i < cnt; i++)
                        {
                            var df = normalPool[(idx - 1) % normalPool.Length];
                            ens.Add(new EnemySpotData { NO = idx++, POS = e.POS, DF = df, LV = normalLv, RP = string.Empty });
                        }
                    }
                }

                // Emit exactly ONE floor boss only on the tier's actual boss floor (10F/20F/30F/35F/50F).
                if (isFloorBossFloor)
                {
                    var bossPos = hasQuestBoss && bossAnchors.Contains(2999)
                        ? 2999
                        : bossAnchors.Contains(2997)
                            ? 2997
                            : bossAnchors.Count > 0
                                ? bossAnchors[0]
                                : 2999;
                    var bLv = rule!.BossLevel > 0 ? rule.BossLevel : normalLv;
                    ens.Add(new EnemySpotData { NO = idx++, POS = bossPos, DF = rule.BossEnemyDf, LV = bLv, RP = string.Empty });
                }

                // Inject active 1F/5F quest bosses if client PI didn't report them
                payload = new FieldDataPayload
                {
                    SPT = [.. spt],
                    GIM = [.. gim],
                    ENS = [.. ens],
                    NPC = [],
                    EXPR = ResolveFairyPowderExpr(acc.Id)
                };
                EnsureActiveDungeonQuestBossesLocked(s, dCfg, did, flr, payload);
            }

            _dungeonFloorCache[(acc.Id, did, flr)] = payload;
            return (0, null, "Allowed");
        }
    }

    private void EnsureActiveDungeonQuestBossesLocked(
        PlayerGameState s,
        DungeonConfigRow dCfg,
        int dungeonId,
        int floorNo,
        FieldDataPayload payload)
    {
        if (dCfg.Kind == AoDungeonKind.FieldDungeon) return;
        var activeQuestDfs = s.Quests
            .Where(q => q.STT == (int)AoQuestState.Ordering)
            .Select(q => q.DF)
            .ToHashSet();
        var ens = (payload.ENS ?? []).ToList();
        var nextNo = ens.Count > 0 ? ens.Max(x => x.NO) + 1 : 1;
        var added = false;
        foreach (var qSp in Config.QuestEnemySpawns)
        {
            if (qSp.AreaId != dCfg.ReturnArea || !activeQuestDfs.Contains(qSp.QuestDf)) continue;
            var isThisFloor = (dungeonId == 10001 && floorNo == 5 && qSp.QuestDf is 100004005 or 200004005 or 400004001)
                || (dungeonId == 100001 && floorNo == 1 && qSp.QuestDf == 100005004)
                || (dungeonId == 100001 && floorNo == 5 && qSp.QuestDf == 400005001);
            if (!isThisFloor || ens.Any(x => x.DF == qSp.EnemyDf)) continue;
            ens.Add(new EnemySpotData
            {
                NO = nextNo++,
                POS = qSp.SpotPosId > 0 ? qSp.SpotPosId : qSp.QuestDf,
                DF = qSp.EnemyDf,
                LV = Math.Clamp(qSp.Level, 1, 99),
                RP = string.Empty
            });
            added = true;
        }
        if (added) payload.ENS = [.. ens];
    }

    public (DungeonFieldData? Data, QuestSummaryData? QuestDelta, InventoryListData? InvAdd, int Err, List<PopupInfoData>? Pop, string Reason)
        EnterDungeonFloor(PlayerAccount acc, int dungeonId, int floorNo)
    {
        var flr = floorNo > 0 ? floorNo : 1;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var access = EvaluateDungeonAccessLocked(s, dungeonId);
            if (!access.Allowed || access.Cfg is null) return (null, null, null, access.Err, access.Pop, access.Reason);

            var dCfg = access.Cfg;
            var (tiers, maxUnlockedFloor, rules) = EvaluateDungeonTiersLocked(s, dCfg);
            if (flr > maxUnlockedFloor)
            {
                var nextLocked = tiers.FirstOrDefault(t => t.ULK == 0);
                var qName = nextLocked?.QST is { Length: > 0 } && GetMasterQuestCatalog().QuestsByDf.TryGetValue(nextLocked.QST[0].DF, out var mq)
                    ? mq.Name
                    : "試練クエスト";
                return (
                    null, null, null, 1,
                    [new PopupInfoData { TYPE = 1, CAP = dCfg.Name, MSG = $"クエスト「{qName}」をクリアすると解放されます。", BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                    "FloorTierLocked");
            }

            _activeDungeon[acc.Id] = (dungeonId, flr);
            if (!_dungeonFloorCache.TryGetValue((acc.Id, dungeonId, flr), out var payload))
            {
                var createRes = CreateDungeonFloor(acc, new DungeonFloorCreateRequest { DF = dungeonId, NO = flr });
                if (createRes.Err != 0) return (null, null, null, createRes.Err, createRes.Pop, createRes.Reason);
                payload = _dungeonFloorCache[(acc.Id, dungeonId, flr)];
            }

            var prog = GetOrCreateDungeonProgressLocked(s, dungeonId);
            var stateChanged = false;
            if (flr > prog.ReachedFloorMax)
            {
                prog.ReachedFloorMax = flr;
                stateChanged = true;
            }

            var newlyUnlocked = new List<DungeonUnlockData>();
            foreach (var t in tiers.Where(t => t.ULK == 1))
            {
                if (prog.UnlockedDifficulties.Add(t.NO))
                {
                    newlyUnlocked.Add(new DungeonUnlockData { DTY = t.NO });
                    stateChanged = true;
                }
            }

            var changedQuests = new List<QuestDetailData>();
            var invAdded = new List<InventoryInfoData>();
            foreach (var q in s.Quests.ToList())
            {
                if (q.STT != (int)AoQuestState.Ordering) continue;
                var hit = false;
                if (q.DUN is { Length: > 0 })
                {
                    foreach (var cond in q.DUN)
                    {
                        if (cond.NOW >= cond.BDR) continue;
                        if (cond.DF != dungeonId && cond.DF != 0) continue;
                        cond.NOW = Math.Min(cond.BDR, cond.NOW + 1);
                        hit = true;
                    }
                }
                if (!hit) continue;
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
                stateChanged = true;
            }

            // Refresh active quest bosses after quest completions/auto-starts (e.g. 100005003->100005004 on 1F,
            // or floor/Reload after 100004004->100004005 on 5F).
            EnsureActiveDungeonQuestBossesLocked(s, dCfg, dungeonId, flr, payload);

            if (stateChanged) SaveLocked(acc.Id, s);

            var currentRule = FindFloorRule(rules, flr);
            var data = new DungeonFieldData
            {
                DGN = payload,
                DTY = currentRule?.DifficultyNo ?? 1,
                ULK = [.. newlyUnlocked],
                REACH_FLR_MAX = prog.ReachedFloorMax
            };
            return (
                data,
                changedQuests.Count > 0 ? new QuestSummaryData { LIST = [.. changedQuests] } : null,
                invAdded.Count > 0 ? MakeInvAdd([.. invAdded]) : null,
                0,
                null,
                "Allowed");
        }
    }

    public FieldDataPayload LeaveDungeonFloor(PlayerAccount acc, int dungeonId)
    {
        var parentArea = GetDungeonMasterLookup().TryGetValue(dungeonId, out var dinfo)
            ? dinfo.ReturnArea
            : (Config.Dungeons.TryGetValue(dungeonId, out var dCfg) ? dCfg.ReturnArea : 1);
        _activeDungeon.TryRemove(acc.Id, out _);
        _playerCurrentArea[acc.Id] = parentArea;
        return BuildFieldData(parentArea, acc.Id);
    }

    public (SpotPickData Data, InventoryListData InvAdd, InventoryListData FullInv, QuestSummaryData? QuestDelta, AlchemyUserInfoData? Alc, WealthListData Wealth)
        PickDungeonSpot(PlayerAccount acc, int spotNo, long useItemId)
    {
        lock (_lock)
        {
            var g = Config.Global;
            var s = GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            s.Stats.TotalGatherCount++;
            RecordDailyProgressLocked(s, AoDailyMissionMetricKind.Gather, 1);
            DecrementOrRemoveToolLocked(s, useItemId);

            var (did, flr) = _activeDungeon.TryGetValue(acc.Id, out var d) ? d : (10001, 1);
            if (_dungeonFloorCache.TryGetValue((acc.Id, did, flr), out var floorPayload))
            {
                var sp = floorPayload.SPT.FirstOrDefault(x => x.NO == spotNo);
                if (sp is not null) sp.KILL = 1;
            }

            var meta = _dungeonSpotMeta.TryGetValue((acc.Id, did, flr, spotNo), out var m)
                ? m
                : new DungeonSpotMeta((int)AoSpotKind.Stone, Config.Dungeons.TryGetValue(did, out var dc) ? dc.ReturnArea : 1, flr / 2);

            var hasTool = useItemId > 0;
            var hasPowder = _fairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;
            var poolRows = ResolveGatherRows(meta.GatherAreaId, meta.SpotKind, hasTool);
            var baseCount = PickWeightedId(g.GatherDropCountWeights, fallback: 1);
            var extraPerTool = hasTool ? g.FairyToolExtraDropCount : 0;
            var dropCount = baseCount + extraPerTool;

            var poolPairs = poolRows.Select(r => (r.ItemDf, r.Weight)).ToArray();
            var dropped = new List<InventoryInfoData>();
            var changedQuests = new List<QuestDetailData>();
            s.Inventory.RCK ??= [];
            for (var i = 0; i < dropCount; i++)
            {
                var itemDf = PickWeightedId(poolPairs, fallback: 10010002);
                var chosenRow = poolRows.FirstOrDefault(r => r.ItemDf == itemDf) ?? poolRows[0];
                var (qty, trt) = RollGatherQualityAndTrait(meta.GatherAreaId, chosenRow, hasTool, hasPowder);
                qty = Math.Clamp(qty + meta.QualityBonus, 1, 100);
                var item = CreateInventoryItem(++s.NextItemId, itemDf, GetItemCategory(itemDf), qty: qty, plc: 2, trt: trt);
                s.Inventory.RCK.Add(item);
                dropped.Add(item);
                TryAdvanceGatherQuestLocked(acc, s, itemDf, changedQuests, dropped);
            }

            UnlockRecipesForObtainedItemsLocked(s, dropped.Select(i => i.DF));
            SyncInventoryCounts(s.Inventory);
            SaveLocked(acc.Id, s);

            var data = new SpotPickData
            {
                SPT_UP = [new PickupSpotData { NO = spotNo, POS = spotNo, KILL = 1, ICON = string.Empty, TL = [], PK = string.Empty }]
            };
            return (
                data,
                MakeInvAdd([.. dropped]),
                s.Inventory,
                changedQuests.Count > 0 ? new QuestSummaryData { LIST = [.. changedQuests] } : null,
                s.Recipes.Count != recipesBefore ? s.Alchemy : null,
                s.Wealth);
        }
    }

    public (GimmickActivateData Data, InventoryListData InvAdd, QuestSummaryData? QuestDelta, AlchemyUserInfoData? Alc, WealthListData Wealth)
        ActivateDungeonGimmick(PlayerAccount acc, int gimmickNo, long useItemId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            DecrementOrRemoveToolLocked(s, useItemId);

            var (did, flr) = _activeDungeon.TryGetValue(acc.Id, out var d) ? d : (10001, 1);
            var dArea = Config.Dungeons.TryGetValue(did, out var dCfg) ? dCfg.ReturnArea : 1;
            var pos = _dungeonGimmickPos.TryGetValue((acc.Id, did, flr, gimmickNo), out var gp) ? gp : 0;
            if (_dungeonFloorCache.TryGetValue((acc.Id, did, flr), out var floorPayload))
            {
                var gSpot = floorPayload.GIM.FirstOrDefault(x => x.NO == gimmickNo);
                if (gSpot is not null) { gSpot.STA = 1; gSpot.KILL = 1; }
            }

            var dropped = new List<InventoryInfoData>();
            var changedQuests = new List<QuestDetailData>();

            // QuestArea (POS=4001) on 5F advances 100004004 / 100005005
            if (pos == 4001 || gimmickNo == 4001)
            {
                var catalog = GetMasterQuestCatalog();
                foreach (var q in s.Quests.ToList())
                {
                    if (q.STT != (int)AoQuestState.Ordering || q.ARA is null || q.ARA.Length == 0) continue;
                    var areaMatches = catalog.QuestsByDf.TryGetValue(q.DF, out var mq)
                        && mq.Ara.Any(ma => ma.Df == 4001 && (ma.Area == 0 || ma.Area == dArea));
                    if (!areaMatches) continue;
                    var hit = false;
                    foreach (var cond in q.ARA)
                    {
                        if (cond.NOW >= cond.BDR) continue;
                        if (cond.DF != 4001) continue;
                        cond.NOW = Math.Min(cond.BDR, cond.NOW + 1);
                        hit = true;
                    }
                    if (!hit) continue;
                    if (MasterQuestCatalog.AreAllConditionsSatisfied(q))
                    {
                        foreach (var cd in CompleteQuestLocked(acc, s, q, dropped, out _))
                        {
                            if (changedQuests.All(x => x.DF != cd.DF)) changedQuests.Add(cd);
                        }
                    }
                    else if (changedQuests.All(x => x.DF != q.DF))
                    {
                        changedQuests.Add(q);
                    }
                }
            }
            else
            {
                // Breakable stone / gimmick drop from GatherArea stone pool
                var rows = ResolveGatherRows(dArea, (int)AoSpotKind.Stone, useItemId > 0);
                var pairs = rows.Select(r => (r.ItemDf, r.Weight)).ToArray();
                var itemDf = PickWeightedId(pairs, fallback: 10010002);
                var qty = Math.Clamp(Random.Shared.Next(20, 55) + flr / 2, 1, 100);
                var item = CreateInventoryItem(++s.NextItemId, itemDf, GetItemCategory(itemDf), qty: qty, plc: 2);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(item);
                dropped.Add(item);
                TryAdvanceGatherQuestLocked(acc, s, itemDf, changedQuests, dropped);
                UnlockRecipesForObtainedItemsLocked(s, [itemDf]);
                SyncInventoryCounts(s.Inventory);
            }

            SaveLocked(acc.Id, s);
            return (
                new GimmickActivateData { ACT = true },
                MakeInvAdd([.. dropped]),
                changedQuests.Count > 0 ? new QuestSummaryData { LIST = [.. changedQuests] } : null,
                s.Recipes.Count != recipesBefore ? s.Alchemy : null,
                s.Wealth);
        }
    }

    #endregion
}
