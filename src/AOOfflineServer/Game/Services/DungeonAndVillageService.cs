using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class DungeonAndVillageService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly WorldRuleService _worldRule;
    private readonly FieldService _field;
    private readonly QuestService _quest;
    private readonly RecipeService _recipe;
    private readonly DailyMissionService _dailyMission;
    private readonly DegreeService _degree;

    public DungeonAndVillageService(PlayerStateStore store, IMasterDataRepository master, WorldRuleService worldRule, FieldService field, QuestService quest, RecipeService recipe, DailyMissionService dailyMission, DegreeService degree)
    {
        _store = store;
        _master = master;
        _worldRule = worldRule;
        _field = field;
        _quest = quest;
        _recipe = recipe;
        _dailyMission = dailyMission;
        _degree = degree;
    }

    internal VillageConfigRow ResolveVillageConfig(int townId)
    {
        if (_store.Config.Villages.TryGetValue(townId, out var cfg)) return cfg;
        return new VillageConfigRow(townId > 0 ? townId : 1, _store.LF("SRV_VILLAGE_FMT", "村{0}", townId), 1, 0, 0, Enabled: true);
    }

    public (VillageInfoData Info, QuestSummaryData? QuestDelta, InventoryListData? InvAdd, WealthListData Wealth, AlchemyUserInfoData? Alc, PartyInfoData? Party)
        OnEnterVillage(PlayerAccount acc, int townId)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            var cfg = ResolveVillageConfig(townId);
            var changedQuests = new List<QuestDetailData>();
            var invAdded = new List<InventoryInfoData>();
            var anyPartyChanged = false;
            var villageStateChanged = false;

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
                villageStateChanged = true;
                if (MasterQuestCatalog.AreAllConditionsSatisfied(q))
                {
                    foreach (var d in _quest.CompleteQuestLocked(acc, s, q, invAdded, out var pChg))
                    {
                        if (changedQuests.All(x => x.DF != d.DF)) changedQuests.Add(d);
                        if (pChg) anyPartyChanged = true;
                    }
                }
            }

            if (villageStateChanged || changedQuests.Count > 0 || invAdded.Count > 0)
            {
                _store.SaveLocked(acc.Id, s);
            }

            var info = new VillageInfoData
            {
                DF = townId > 0 ? townId : 1,
                CNT = Math.Max(0, cfg.InnCostCole)
            };
            return (
                info,
                changedQuests.Count > 0 ? _store.BuildLocalizedQuestSummary(changedQuests) : null,
                invAdded.Count > 0 ? _store.MakeInvAdd([.. invAdded]) : null,
                s.Wealth,
                s.Recipes.Count != recipesBefore ? s.Alchemy : null,
                anyPartyChanged ? _store.BuildLocalizedParty(s.Party) : null);
        }
    }

    public (int Err, List<PopupInfoData>? Pop, PartyInfoData Party, WealthListData Wealth, VillageHealData Heal)
        HealAtVillage(PlayerAccount acc, int townId)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var cfg = ResolveVillageConfig(townId);
            var cost = Math.Max(0, cfg.InnCostCole);
            if (cost > 0 && PlayerStateStore.GetWealthAmountLocked(s, (int)AoWealthType.Cole) < cost)
            {
                return (
                    1,
                    [new PopupInfoData { TYPE = 1, CAP = _store.L("SRV_TTL_INN", "宿屋"), MSG = _store.L("SRV_MSG_NO_COLE", "コールが不足しています。"), BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                    _store.BuildLocalizedParty(s.Party),
                    s.Wealth,
                    new VillageHealData { HEAL = 0 });
            }

            if (cost > 0)
            {
                PlayerStateStore.TrySpendWealthLocked(s, (int)AoWealthType.Cole, cost);
            }

            // PartyMemberData does not store runtime HP; client restores party HP/status on HEAL == 1.
            _store.SaveLocked(acc.Id, s);
            return (0, null, _store.BuildLocalizedParty(s.Party), s.Wealth, new VillageHealData { HEAL = 1 });
        }
    }

    internal DungeonProgressState GetOrCreateDungeonProgressLocked(PlayerGameState s, int dungeonId)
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

    internal (bool Allowed, DungeonConfigRow? Cfg, int Err, List<PopupInfoData>? Pop, string Reason)
        EvaluateDungeonAccessLocked(PlayerGameState s, int dungeonId)
    {
        if (!_store.Config.Dungeons.TryGetValue(dungeonId, out var dCfg))
        {
            return (
                false,
                null,
                1,
                [new PopupInfoData { TYPE = 1, CAP = _store.L("SRV_TTL_DUNGEON", "ダンジョン"), MSG = _store.L("SRV_MSG_DUN_LOCKED_SOON", "このダンジョンはまだ解放されていません（現在準備中）。"), BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                "Unlisted");
        }

        var questUnlocked = WorldRuleService.EvaluateQuestUnlockLocked(s, dCfg.UnlockQuestDf, dCfg.UnlockMode);
        if (!dCfg.Enabled || !questUnlocked)
        {
            var cap = !string.IsNullOrWhiteSpace(dCfg.Name) ? _store.L($"SRV_DUN_{dCfg.DungeonId}_NAME", dCfg.Name) : _store.L("SRV_TTL_DUNGEON", "ダンジョン");
            var msg = !string.IsNullOrWhiteSpace(dCfg.LockedMessage)
                ? _store.L($"SRV_DUN_{dCfg.DungeonId}_LOCK", dCfg.LockedMessage)
                : _store.L("SRV_MSG_DUN_LOCKED", "このダンジョンはまだ解放されていません。");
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

    internal (DungeonDifficultyData[] Tiers, int MaxUnlockedFloor, List<DungeonFloorRuleRow> Rules)
        EvaluateDungeonTiersLocked(PlayerGameState s, DungeonConfigRow dCfg)
    {
        var rules = _store.Config.DungeonFloorRules
            .Where(r => r.DungeonId == dCfg.DungeonId)
            .OrderBy(r => r.FloorMin)
            .ToList();

        if (rules.Count == 0)
        {
            var fallbackNames = dCfg.DifficultyNames is { Length: > 0 }
                ? _store.L($"SRV_DUN_{dCfg.DungeonId}_DIFFS", string.Join("|", dCfg.DifficultyNames)).Split('|')
                : [_store.L("SRV_DIFF_EASY", "初級")];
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
            var unlocked = WorldRuleService.EvaluateQuestUnlockLocked(s, first.UnlockQuestDf, first.TierUnlockMode);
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
                NAME = string.IsNullOrWhiteSpace(first.DifficultyName)
                    ? $"Tier{grp.Key}"
                    : first.DifficultyName switch
                    {
                        "初級" => _store.L("SRV_DIFF_EASY", first.DifficultyName),
                        "中級" => _store.L("SRV_DIFF_NORMAL", first.DifficultyName),
                        "上級" => _store.L("SRV_DIFF_HARD", first.DifficultyName),
                        "超級" => _store.L("SRV_DIFF_EXPERT", first.DifficultyName),
                        "鏡界" => _store.L("SRV_DIFF_MIRROR", first.DifficultyName),
                        _ => first.DifficultyName
                    },
                ULK = unlocked ? 1 : 0,
                QST = reqQsts
            });
        }
        return ([.. resultTiers], Math.Clamp(maxUnlockedFloor, 1, Math.Max(1, dCfg.MaxFloor)), rules);
    }

    internal static DungeonFloorRuleRow? FindFloorRule(IReadOnlyList<DungeonFloorRuleRow> rules, int floorNo) =>
        rules.FirstOrDefault(r => floorNo >= r.FloorMin && floorNo <= r.FloorMax) ?? rules.LastOrDefault();

    internal static int ComputeDungeonEnemyLevel(DungeonFloorRuleRow? rule, int floorNo)
    {
        if (rule is null) return Math.Clamp(floorNo + 1, 1, 99);
        var span = Math.Max(1, rule.FloorMax - rule.FloorMin);
        var t = Math.Clamp((double)(floorNo - rule.FloorMin) / span, 0.0, 1.0);
        return Math.Clamp((int)Math.Round(rule.EnemyLvMin + t * (rule.EnemyLvMax - rule.EnemyLvMin)), 1, 99);
    }

    public (DungeonInfoData? Data, int Err, List<PopupInfoData>? Pop, string Reason) TryGetDungeonInfo(PlayerAccount acc, int dungeonId)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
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
        _store.ActiveDungeon[acc.Id] = (dungeonId, 1);
        return (0, null, reason);
    }

    public void LeaveDungeon(PlayerAccount acc)
    {
        _store.ActiveDungeon.TryRemove(acc.Id, out _);
    }

    public DungeonFloorInfoData GetDungeonFloorInfo(PlayerAccount acc, int dungeonId, int floorNo)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var prog = GetOrCreateDungeonProgressLocked(s, dungeonId);
            var cost = _store.Config.Dungeons.TryGetValue(dungeonId, out var dCfg) ? Math.Max(0, dCfg.WayPointEtherCost) : 0;
            return new DungeonFloorInfoData
            {
                OPN = prog.UnlockedWayPoints.Contains(floorNo) ? 1 : 0,
                AET = cost
            };
        }
    }

    public (int Err, List<PopupInfoData>? Pop, WealthListData Wealth, DungeonFloorInfoData Info) StampDungeonFloor(PlayerAccount acc, int dungeonId, int floorNo)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var flr = Math.Max(1, floorNo);
            var cost = _store.Config.Dungeons.TryGetValue(dungeonId, out var dCfg) ? Math.Max(0, dCfg.WayPointEtherCost) : 0;
            var prog = GetOrCreateDungeonProgressLocked(s, dungeonId);
            if (!prog.UnlockedWayPoints.Contains(flr))
            {
                if (cost > 0 && PlayerStateStore.GetWealthAmountLocked(s, (int)AoWealthType.Ether) < cost)
                {
                    return (
                        1,
                        [new PopupInfoData { TYPE = 1, CAP = _store.L("SRV_TTL_WAYPOINT", "ウェイポイント"), MSG = _store.L("SRV_MSG_NO_ETHER", "エーテルが不足しています。"), BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                        s.Wealth,
                        new DungeonFloorInfoData { OPN = 0, AET = cost });
                }
                if (cost > 0) PlayerStateStore.TrySpendWealthLocked(s, (int)AoWealthType.Ether, cost);
                prog.UnlockedWayPoints.Add(flr);
                _store.SaveLocked(acc.Id, s);
            }
            return (0, null, s.Wealth, new DungeonFloorInfoData { OPN = 1, AET = cost });
        }
    }

    internal static int MapDungeonSpotPosToKind(int pos) => pos switch
    {
        1001 => (int)AoSpotKind.Stone,
        1002 => (int)AoSpotKind.Grass,
        1003 => (int)AoSpotKind.Tree,
        _ => (int)AoSpotKind.Grass
    };

    internal string? ResolveFieldDungeonSpawnListName(int dungeonId, int floorNo)
    {
        var flrKey = floorNo > 0 ? floorNo : 1;
        if (_master.GetMapInfoLookup().FieldDungeonStageMap.TryGetValue((dungeonId, flrKey), out var mapped))
        {
            var dunFile = $"SpawnList_{mapped.AreaId:D2}_{mapped.StageId:D3}_Dun.txt";
            if (!string.IsNullOrEmpty(_store.SpawnListDir) && File.Exists(Path.Combine(_store.SpawnListDir, dunFile)))
            {
                return dunFile;
            }
            var baseFile = $"SpawnList_{mapped.AreaId:D2}_{mapped.StageId:D3}.txt";
            if (!string.IsNullOrEmpty(_store.SpawnListDir) && File.Exists(Path.Combine(_store.SpawnListDir, baseFile)))
            {
                return baseFile;
            }
        }
        return null;
    }

    internal FieldDataPayload BuildFieldDungeonPayloadLocked(
        PlayerAccount acc,
        PlayerGameState s,
        DungeonConfigRow dCfg,
        int floorNo,
        DungeonFloorRuleRow? rule)
    {
        var gatherArea = rule?.GatherAreaId > 0 ? rule.GatherAreaId : dCfg.ReturnArea;
        var qBonus = rule is { GatherQualityBonusPerFloor: > 0 } ? (floorNo / 2) * rule.GatherQualityBonusPerFloor : 0;
        var activeQuestDfs = new HashSet<int>();
        var activeEnemyDfs = new HashSet<int>();
        var activeQuestAreaSpots = new HashSet<int>();
        var catalog = _master.GetMasterQuestCatalog();
        foreach (var q in s.Quests)
        {
            if (q.STT != (int)AoQuestState.Ordering) continue;
            activeQuestDfs.Add(q.DF);
            foreach (var c in q.ENM ?? [])
            {
                if (c.DF > 0 && c.NOW < c.BDR) activeEnemyDfs.Add(c.DF);
            }
            if (q.ARA is { Length: > 0 } araArr)
            {
                for (var ai = 0; ai < araArr.Length; ai++)
                {
                    var a = araArr[ai];
                    if (a.DF > 0 && a.NOW < a.BDR
                        && MasterQuestCatalog.IsAraConditionMatchingArea(catalog, q.DF, ai, a.DF, dCfg.ReturnArea))
                    {
                        activeQuestAreaSpots.Add(a.DF);
                    }
                }
            }
        }

        var spt = new List<PickupSpotData>();
        var gim = new List<GimmickSpotData>();
        var ens = new List<EnemySpotData>();

        var slName = ResolveFieldDungeonSpawnListName(dCfg.DungeonId, floorNo);
        if (!string.IsNullOrEmpty(slName) && !string.IsNullOrEmpty(_store.SpawnListDir))
        {
            var slPath = Path.Combine(_store.SpawnListDir, slName);
            if (File.Exists(slPath))
            {
                foreach (var raw in File.ReadAllText(slPath).Split('\n'))
                {
                    var line = raw.Trim();
                    if (string.IsNullOrEmpty(line)) continue;
                    var cols = line.Split(',');
                    if (cols.Length < 10) continue;
                    if (!int.TryParse(cols[0].Trim(), out var posId) || !int.TryParse(cols[1].Trim(), out var typeId)) continue;
                    var payload = cols[9].Trim();
                    if (typeId == 4) // Gather spot
                    {
                        var kindPart = payload.Split('/')[0];
                        var spotKind = int.TryParse(kindPart, out var sk) ? sk : (int)AoSpotKind.Grass;
                        var (wFin, wClo, wRai, wSno, wAfr) = _field.ResolvePickupWeather(gatherArea, spotKind);
                        var no = spt.Count + 1;
                        spt.Add(new PickupSpotData
                        {
                            NO = no, POS = posId,
                            OC_00 = 1, OC_02 = 1, OC_04 = 1, OC_06 = 1, OC_08 = 1, OC_10 = 1,
                            OC_12 = 1, OC_14 = 1, OC_16 = 1, OC_18 = 1, OC_20 = 1, OC_22 = 1,
                            WEA_FIN = wFin, WEA_CLO = wClo, WEA_RAI = wRai, WEA_SNO = wSno, WEA_AFR = wAfr,
                            ICON = string.Empty, TL = _field.ResolveSpotTools(gatherArea, spotKind), PK = string.Empty
                        });
                        _store.DungeonSpotMeta[(acc.Id, dCfg.DungeonId, floorNo, no)] = new DungeonSpotMeta(spotKind, gatherArea, qBonus);
                    }
                    else if (typeId == 3) // Enemy (quest-gated when posId >= 100_000_000 or segs[9] != 0)
                    {
                        var parts = payload.Split('/');
                        var isQuestOnly = posId >= 100_000_000 || (parts.Length > 9 && int.TryParse(parts[9], out var qo) && qo != 0);
                        if (isQuestOnly && !activeQuestDfs.Contains(posId) && !activeEnemyDfs.Contains(posId)) continue;
                        QuestEnemySpawnRow? qSp = isQuestOnly
                            ? (_store.Config.QuestEnemySpawns.FirstOrDefault(x =>
                                x.DungeonId == dCfg.DungeonId && (x.QuestDf == posId || x.SpotPosId == posId || x.EnemyDf == posId))
                                ?? _store.Config.QuestEnemySpawns.FirstOrDefault(x => x.QuestDf == posId || x.EnemyDf == posId))
                            : null;
                        var lv = qSp is { Level: > 0 } ? qSp.Level : ComputeDungeonEnemyLevel(rule, floorNo);
                        var eKind = parts.Length > 0 && int.TryParse(parts[0], out var ek) ? ek : 31;
                        var eSub = parts.Length > 1 && int.TryParse(parts[1], out var es) ? es : 1;
                        var enemyDf = qSp is { EnemyDf: > 0 }
                            ? qSp.EnemyDf
                            : (isQuestOnly ? posId : _field.ResolveEnemyDf(posId, eKind, eSub, dCfg.ReturnArea));
                        var oc = _worldRule.ResolveTimeMaskArray(dCfg.ReturnArea, posId, enemyDf, parts.Length > 3 ? parts[3] : string.Empty);
                        var wea = WorldRuleService.ResolveWeatherMaskArray(parts.Length > 4 ? parts[4] : string.Empty);
                        ens.Add(new EnemySpotData
                        {
                            NO = ens.Count + 1, POS = posId,
                            OC_00 = oc[0], OC_02 = oc[1], OC_04 = oc[2], OC_06 = oc[3], OC_08 = oc[4], OC_10 = oc[5],
                            OC_12 = oc[6], OC_14 = oc[7], OC_16 = oc[8], OC_18 = oc[9], OC_20 = oc[10], OC_22 = oc[11],
                            WEA_FIN = wea[0], WEA_CLO = wea[1], WEA_RAI = wea[2], WEA_SNO = wea[3], WEA_AFR = wea[4],
                            DF = enemyDf, LV = lv, RP = string.Empty
                        });
                    }
                    else if (typeId == 9) // Gimmick
                    {
                        var slashIdx = payload.IndexOf('\\');
                        var dfStr = slashIdx >= 0 ? payload[..slashIdx] : payload.Split('/')[0];
                        var dfVal = int.TryParse(dfStr, out var gdf) ? gdf : 0;
                        _store.GimmickPrefabs[(gatherArea, posId)] = payload;
                        var no = gim.Count + 1;
                        gim.Add(new GimmickSpotData { NO = no, POS = posId, DF = dfVal, STA = 0, KILL = 0 });
                        _store.DungeonGimmickPos[(acc.Id, dCfg.DungeonId, floorNo, no)] = posId;
                    }
                    else if (typeId == 12) // QuestArea
                    {
                        if (!activeQuestAreaSpots.Contains(posId)) continue;
                        var no = gim.Count + 1;
                        gim.Add(new GimmickSpotData { NO = no, POS = posId, DF = posId, STA = 0, KILL = 0 });
                        _store.DungeonGimmickPos[(acc.Id, dCfg.DungeonId, floorNo, no)] = posId;
                    }
                }
            }
        }

        // Data-driven fallback: inject any active QuestEnemySpawn mapped to this FieldDungeon/floor not already in SpawnList.
        foreach (var qSp in _store.Config.QuestEnemySpawns)
        {
            if (qSp.DungeonId != dCfg.DungeonId) continue;
            if (qSp.DungeonFloor > 0 && qSp.DungeonFloor != floorNo) continue;
            if (!activeQuestDfs.Contains(qSp.QuestDf)) continue;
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
            EXPR = _field.ResolveFairyPowderExpr(acc.Id)
        };
    }

    internal int ResolveDungeonAnchorAlias(int dungeonId, int logicalPos, AoDungeonAnchorKind kind)
    {
        if (logicalPos <= 0) return logicalPos;
        foreach (var a in _store.Config.DungeonAnchorAliases)
        {
            if (a.DungeonId == dungeonId && a.Kind == kind && a.LogicalPos == logicalPos)
                return a.PrefabAnchorPos;
        }
        return logicalPos;
    }

    internal static bool IsDungeonQuestAreaPos(int pos) => pos >= 4000;

    internal bool IsDungeonQuestAllowedOnFloor(int dungeonId, int prefabPos, int questDf, int floorNo)
    {
        var gates = _store.Config.DungeonAnchorAliases
            .Where(a => a.Kind == AoDungeonAnchorKind.FloorQuestGate
                && a.DungeonId == dungeonId
                && a.PrefabAnchorPos == prefabPos
                && a.LogicalPos == questDf)
            .ToList();
        if (gates.Count == 0) return true; // Ungated per-quest (e.g. F-A 100028003/100027004, 100048002)
        return gates.Any(g => g.FloorNo == 0 || g.FloorNo == floorNo);
    }

    internal bool HasActiveDungeonQuestAreaLocked(
        PlayerGameState s,
        DungeonConfigRow dCfg,
        int dungeonId,
        int floorNo,
        int prefabPos,
        MasterQuestCatalog catalog)
    {
        return s.Quests
            .Where(q => q.STT == (int)AoQuestState.Ordering && q.ARA is { Length: > 0 })
            .Any(q => IsDungeonQuestAllowedOnFloor(dungeonId, prefabPos, q.DF, floorNo)
                && q.ARA!.Any(a => a.NOW < a.BDR
                    && (a.DF == prefabPos || ResolveDungeonAnchorAlias(dungeonId, a.DF, AoDungeonAnchorKind.QuestArea) == prefabPos))
                && catalog.QuestsByDf.TryGetValue(q.DF, out var mq)
                && mq.Ara.Any(ma =>
                    (ma.Df == prefabPos || ResolveDungeonAnchorAlias(dungeonId, ma.Df, AoDungeonAnchorKind.QuestArea) == prefabPos)
                    && (ma.Area == 0 || ma.Area == dCfg.ReturnArea)));
    }

    internal void RefreshActiveDungeonQuestAreasLocked(
        long playerId,
        PlayerGameState s,
        DungeonConfigRow dCfg,
        int dungeonId,
        int floorNo,
        FieldDataPayload payload)
    {
        // Do NOT early-return when payload.GIM is empty: floors whose only QuestArea was omitted on Create
        // (e.g. 10002 1F before 800014006 completes) must dynamically inject it here from cached anchors.
        if (dCfg.Kind == AoDungeonKind.FieldDungeon) return;
        var catalog = _master.GetMasterQuestCatalog();
        var gimList = (payload.GIM ?? []).ToList();
        var changed = false;

        for (var i = gimList.Count - 1; i >= 0; i--)
        {
            var g = gimList[i];
            if (!IsDungeonQuestAreaPos(g.POS)) continue;
            var active = HasActiveDungeonQuestAreaLocked(s, dCfg, dungeonId, floorNo, g.POS, catalog);
            if (!active)
            {
                gimList.RemoveAt(i);
                _store.DungeonGimmickPos.TryRemove((playerId, dungeonId, floorNo, g.NO), out _);
                changed = true;
            }
            else
            {
                g.DF = g.POS;
                g.STA = 0;
                g.KILL = 0;
            }
        }

        if (_store.DungeonFloorQuestAreaAnchors.TryGetValue((playerId, dungeonId, floorNo), out var qaAnchors)
            && qaAnchors.Count > 0)
        {
            var nextNo = gimList.Count > 0 ? gimList.Max(x => x.NO) + 1 : 1;
            foreach (var (pos, cnt) in qaAnchors)
            {
                if (!HasActiveDungeonQuestAreaLocked(s, dCfg, dungeonId, floorNo, pos, catalog)) continue;
                var existing = gimList.Count(x => x.POS == pos);
                for (var i = existing; i < cnt; i++)
                {
                    gimList.Add(new GimmickSpotData { NO = nextNo, POS = pos, DF = pos, STA = 0, KILL = 0 });
                    _store.DungeonGimmickPos[(playerId, dungeonId, floorNo, nextNo)] = pos;
                    nextNo++;
                    changed = true;
                }
            }
        }

        if (changed) payload.GIM = [.. gimList];
    }

    public (int Err, List<PopupInfoData>? Pop, string Reason) CreateDungeonFloor(PlayerAccount acc, DungeonFloorCreateRequest? req)
    {
        var did = req?.DF ?? 0;
        var flr = req?.NO > 0 ? req.NO : 1;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var access = EvaluateDungeonAccessLocked(s, did);
            if (!access.Allowed || access.Cfg is null) return (access.Err, access.Pop, access.Reason);

            var dCfg = access.Cfg;
            var (tiers, maxUnlockedFloor, rules) = EvaluateDungeonTiersLocked(s, dCfg);
            if (flr > maxUnlockedFloor)
            {
                var nextLocked = tiers.FirstOrDefault(t => t.ULK == 0);
                var qName = nextLocked?.QST is { Length: > 0 } && _master.GetMasterQuestCatalog().QuestsByDf.TryGetValue(nextLocked.QST[0].DF, out var mq)
                    ? _store.L($"MST_quest_{nextLocked.QST[0].DF}_NAME", mq.Name)
                    : _store.L("SRV_TTL_TRIAL", "試練クエスト");
                return (
                    1,
                    [new PopupInfoData { TYPE = 1, CAP = _store.L($"SRV_DUN_{dCfg.DungeonId}_NAME", dCfg.Name), MSG = _store.LF("SRV_MSG_TRIAL_LOCKED_FMT", "クエスト「{0}」をクリアすると解放されます。", qName), BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                    "FloorTierLocked");
            }

            var rule = FindFloorRule(rules, flr);
            _store.ActiveDungeon[acc.Id] = (did, flr);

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
                var catalog = _master.GetMasterQuestCatalog();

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
                        _store.DungeonSpotMeta[(acc.Id, did, flr, idx)] = new DungeonSpotMeta(sk, gatherArea, qBonus);
                        idx++;
                    }
                }

                foreach (var k in _store.DungeonGimmickPos.Keys
                    .Where(x => x.PlayerId == acc.Id && x.DungeonId == did && x.FloorNo == flr).ToList())
                    _store.DungeonGimmickPos.TryRemove(k, out _);

                var qaAnchors = new List<(int Pos, int Cnt)>();
                idx = 1;
                foreach (var g in req?.PI?.GIM ?? [])
                {
                    var cnt = Math.Max(1, g.CNT);
                    var isQa = IsDungeonQuestAreaPos(g.POS);
                    if (isQa)
                    {
                        qaAnchors.Add((g.POS, cnt));
                    }
                    var isQaActive = isQa && HasActiveDungeonQuestAreaLocked(s, dCfg, did, flr, g.POS, catalog);
                    // OG client ignores STA/KILL on QuestArea and only checks presence in DGN.GIM.
                    if (isQa && !isQaActive)
                    {
                        continue;
                    }
                    for (var i = 0; i < cnt; i++)
                    {
                        gim.Add(new GimmickSpotData { NO = idx, POS = g.POS, DF = isQa ? g.POS : 1, STA = 0, KILL = 0 });
                        _store.DungeonGimmickPos[(acc.Id, did, flr, idx)] = g.POS;
                        idx++;
                    }
                }
                _store.DungeonFloorQuestAreaAnchors[(acc.Id, did, flr)] = qaAnchors;

                idx = 1;
                var normalPool = rule?.NormalEnemyDfs is { Length: > 0 }
                    ? rule.NormalEnemyDfs
                    : (dCfg.EnemyPoolDfs.Length > 0 ? dCfg.EnemyPoolDfs : [201, 3101, 1701]);
                var normalLv = ComputeDungeonEnemyLevel(rule, flr);
                var isFloorBossFloor = rule is { BossEnemyDf: > 0 } && flr == rule.FloorMax;
                var bossAnchors = new List<int>();
                var rareAnchorSet = _store.Config.DungeonAnchorAliases
                    .Where(a => a.Kind == AoDungeonAnchorKind.RareEnemyAnchor
                        && a.DungeonId == did
                        && (a.FloorNo == 0 || a.FloorNo == flr))
                    .Select(a => a.PrefabAnchorPos)
                    .ToHashSet();
                var presentRareAnchors = new List<(int Pos, int Cnt)>();

                foreach (var e in req?.PI?.ENS ?? [])
                {
                    var cnt = Math.Max(1, e.CNT);
                    if (_store.Config.DungeonAnchorAliases.Any(a =>
                        a.Kind == AoDungeonAnchorKind.ExtraBossAnchor
                        && a.DungeonId == did
                        && a.PrefabAnchorPos == e.POS
                        && (a.FloorNo == 0 || a.FloorNo == flr)))
                    {
                        // Extra/template boss anchors skipped here and injected by EnsureActiveDungeonQuestBossesLocked.
                        continue;
                    }
                    if (rareAnchorSet.Contains(e.POS))
                    {
                        presentRareAnchors.Add((e.POS, cnt));
                        continue;
                    }
                    if ((e.POS is >= 2997 and <= 2999) || (dCfg.BossAnchorPos > 0 && e.POS == dCfg.BossAnchorPos))
                    {
                        // Collect boss room anchor spawners (2997..2999 or custom BossAnchorPOS like 2006/402007/502007).
                        if (!bossAnchors.Contains(e.POS)) bossAnchors.Add(e.POS);
                    }
                    else if (e.POS >= 100_000_000)
                    {
                        // Quest boss: spawn ONLY while matching quest is Ordering and (if configured) on the right floor.
                        if (!activeQuestDfs.Contains(e.POS)) continue;
                        var qSp = _store.Config.QuestEnemySpawns.FirstOrDefault(x =>
                            x.DungeonId == did && (x.QuestDf == e.POS || x.SpotPosId == e.POS || x.EnemyDf == e.POS))
                            ?? _store.Config.QuestEnemySpawns.FirstOrDefault(x => x.QuestDf == e.POS || x.EnemyDf == e.POS);
                        if (qSp is { DungeonFloor: > 0 } && qSp.DungeonFloor != flr) continue;
                        var qDf = qSp?.EnemyDf ?? e.POS;
                        var qLv = qSp is { Level: > 0 } ? qSp.Level : normalLv;
                        ens.Add(new EnemySpotData { NO = idx++, POS = e.POS, DF = qDf, LV = qLv, RP = string.Empty });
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

                // Emit exactly ONE floor boss only on the tier's actual boss floor (10F/20F/30F/35F/40F/50F).
                if (isFloorBossFloor)
                {
                    var bossPos = dCfg.BossAnchorPos > 0
                        ? dCfg.BossAnchorPos
                        : bossAnchors.Contains(2999)
                            ? 2999
                            : bossAnchors.Contains(2998)
                                ? 2998
                                : bossAnchors.Contains(2997)
                                    ? 2997
                                    : bossAnchors.Count > 0
                                        ? bossAnchors[0]
                                        : 2999;
                    var bLv = rule!.BossLevel > 0 ? rule.BossLevel : normalLv;
                    ens.Add(new EnemySpotData { NO = idx++, POS = bossPos, DF = rule.BossEnemyDf, LV = bLv, RP = string.Empty });
                }

                // Rare Metal Puni triad spawn (config/table/DungeonFloorRule.csv + DungeonAnchorAlias.csv)
                if (rule is { RareEnemyDf: > 0, RareSpawnChancePct: > 0, RareMaxPerFloor: > 0 }
                    && Random.Shared.Next(100) < rule.RareSpawnChancePct)
                {
                    if (rareAnchorSet.Count > 0)
                    {
                        if (presentRareAnchors.Count > 0)
                        {
                            var availableSlots = new List<int>();
                            foreach (var (rPos, rCnt) in presentRareAnchors)
                            {
                                for (var i = 0; i < rCnt; i++) availableSlots.Add(rPos);
                            }
                            var spawnCount = Math.Min(rule.RareMaxPerFloor, availableSlots.Count);
                            for (var i = 0; i < spawnCount; i++)
                            {
                                var pickIdx = Random.Shared.Next(availableSlots.Count);
                                var chosenPos = availableSlots[pickIdx];
                                availableSlots.RemoveAt(pickIdx);
                                ens.Add(new EnemySpotData { NO = idx++, POS = chosenPos, DF = rule.RareEnemyDf, LV = normalLv, RP = string.Empty });
                            }
                        }
                    }
                    else
                    {
                        var eligible = new List<int>();
                        for (var i = 0; i < ens.Count; i++)
                        {
                            var x = ens[i];
                            if (x.POS < 100_000_000
                                && x.POS is not (>= 2997 and <= 2999)
                                && (dCfg.BossAnchorPos <= 0 || x.POS != dCfg.BossAnchorPos)
                                && (rule.BossEnemyDf <= 0 || x.DF != rule.BossEnemyDf))
                            {
                                eligible.Add(i);
                            }
                        }
                        var replaceCount = Math.Min(rule.RareMaxPerFloor, eligible.Count);
                        for (var i = 0; i < replaceCount; i++)
                        {
                            var pickIdx = Random.Shared.Next(eligible.Count);
                            var spotIdx = eligible[pickIdx];
                            eligible.RemoveAt(pickIdx);
                            ens[spotIdx].DF = rule.RareEnemyDf;
                        }
                    }
                }

                // Inject active 1F/5F quest bosses if client PI didn't report them
                payload = new FieldDataPayload
                {
                    SPT = [.. spt],
                    GIM = [.. gim],
                    ENS = [.. ens],
                    NPC = [],
                    EXPR = _field.ResolveFairyPowderExpr(acc.Id)
                };
                EnsureActiveDungeonQuestBossesLocked(s, dCfg, did, flr, payload);
            }

            _store.DungeonFloorCache[(acc.Id, did, flr)] = payload;
            return (0, null, "Allowed");
        }
    }

    internal void EnsureActiveDungeonQuestBossesLocked(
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
        foreach (var qSp in _store.Config.QuestEnemySpawns)
        {
            if (qSp.DungeonId != dungeonId) continue;
            if (qSp.DungeonFloor > 0 && qSp.DungeonFloor != floorNo) continue;
            if (!activeQuestDfs.Contains(qSp.QuestDf)) continue;
            var logicalPos = qSp.SpotPosId > 0 ? qSp.SpotPosId : qSp.QuestDf;
            var resolvedPos = ResolveDungeonAnchorAlias(dungeonId, logicalPos, AoDungeonAnchorKind.Boss);
            if (ens.Any(x => x.DF == qSp.EnemyDf && x.POS == resolvedPos)) continue;
            // Active quest boss wins over a floor boss occupying the exact same prefab anchor (Game_Spawner_Manager__SetSpawnerNO).
            if (ens.RemoveAll(x => x.POS == resolvedPos && x.DF != qSp.EnemyDf) > 0) added = true;
            ens.Add(new EnemySpotData
            {
                NO = nextNo++,
                POS = resolvedPos,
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
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var access = EvaluateDungeonAccessLocked(s, dungeonId);
            if (!access.Allowed || access.Cfg is null) return (null, null, null, access.Err, access.Pop, access.Reason);

            var dCfg = access.Cfg;
            var (tiers, maxUnlockedFloor, rules) = EvaluateDungeonTiersLocked(s, dCfg);
            if (flr > maxUnlockedFloor)
            {
                var nextLocked = tiers.FirstOrDefault(t => t.ULK == 0);
                var qName = nextLocked?.QST is { Length: > 0 } && _master.GetMasterQuestCatalog().QuestsByDf.TryGetValue(nextLocked.QST[0].DF, out var mq)
                    ? _store.L($"MST_quest_{nextLocked.QST[0].DF}_NAME", mq.Name)
                    : _store.L("SRV_TTL_TRIAL", "試練クエスト");
                return (
                    null, null, null, 1,
                    [new PopupInfoData { TYPE = 1, CAP = _store.L($"SRV_DUN_{dCfg.DungeonId}_NAME", dCfg.Name), MSG = _store.LF("SRV_MSG_TRIAL_LOCKED_FMT", "クエスト「{0}」をクリアすると解放されます。", qName), BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                    "FloorTierLocked");
            }

            _store.ActiveDungeon[acc.Id] = (dungeonId, flr);
            if (!_store.DungeonFloorCache.TryGetValue((acc.Id, dungeonId, flr), out var payload))
            {
                var createRes = CreateDungeonFloor(acc, new DungeonFloorCreateRequest { DF = dungeonId, NO = flr });
                if (createRes.Err != 0) return (null, null, null, createRes.Err, createRes.Pop, createRes.Reason);
                payload = _store.DungeonFloorCache[(acc.Id, dungeonId, flr)];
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
                    foreach (var d in _quest.CompleteQuestLocked(acc, s, q, invAdded, out _))
                    {
                        if (changedQuests.All(x => x.DF != d.DF)) changedQuests.Add(d);
                    }
                }
                stateChanged = true;
            }

            // Refresh active quest bosses & QuestAreas after quest completions/auto-starts.
            EnsureActiveDungeonQuestBossesLocked(s, dCfg, dungeonId, flr, payload);
            RefreshActiveDungeonQuestAreasLocked(acc.Id, s, dCfg, dungeonId, flr, payload);

            if (stateChanged) _store.SaveLocked(acc.Id, s);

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
                changedQuests.Count > 0 ? _store.BuildLocalizedQuestSummary(changedQuests) : null,
                invAdded.Count > 0 ? _store.MakeInvAdd([.. invAdded]) : null,
                0,
                null,
                "Allowed");
        }
    }

    public FieldDataPayload LeaveDungeonFloor(PlayerAccount acc, int dungeonId)
    {
        var parentArea = _master.GetDungeonMasterLookup().TryGetValue(dungeonId, out var dinfo)
            ? dinfo.ReturnArea
            : (_store.Config.Dungeons.TryGetValue(dungeonId, out var dCfg) ? dCfg.ReturnArea : 1);
        _store.ActiveDungeon.TryRemove(acc.Id, out _);
        _store.PlayerCurrentArea[acc.Id] = parentArea;
        return _field.BuildFieldData(parentArea, acc.Id);
    }

    public (SpotPickData Data, InventoryListData InvAdd, InventoryListData FullInv, QuestSummaryData? QuestDelta, AlchemyUserInfoData? Alc, WealthListData Wealth)
        PickDungeonSpot(PlayerAccount acc, int spotNo, long useItemId)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var g = _store.Config.Global;
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            s.Stats.TotalGatherCount++;
            _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.Gather, 1);
            _field.DecrementOrRemoveToolLocked(s, useItemId);

            var (did, flr) = _store.ActiveDungeon.TryGetValue(acc.Id, out var d) ? d : (_store.Config.Global.DefaultFallbackDungeonId, 1);
            if (_store.DungeonFloorCache.TryGetValue((acc.Id, did, flr), out var floorPayload))
            {
                var sp = floorPayload.SPT.FirstOrDefault(x => x.NO == spotNo);
                if (sp is not null) sp.KILL = 1;
            }

            var meta = _store.DungeonSpotMeta.TryGetValue((acc.Id, did, flr, spotNo), out var m)
                ? m
                : new DungeonSpotMeta((int)AoSpotKind.Stone, _store.Config.Dungeons.TryGetValue(did, out var dc) ? dc.ReturnArea : 1, flr / 2);

            var hasTool = useItemId > 0;
            var hasPowder = _store.FairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;
            var poolRows = _field.ResolveGatherRows(meta.GatherAreaId, meta.SpotKind, hasTool);
            var baseCount = PlayerStateStore.PickWeightedId(g.GatherDropCountWeights, fallback: 1);
            var extraPerTool = hasTool ? g.FairyToolExtraDropCount : 0;
            var dropCount = baseCount + extraPerTool;

            var poolPairs = poolRows.Select(r => (r.ItemDf, r.Weight)).ToArray();
            var dropped = new List<InventoryInfoData>();
            var changedQuests = new List<QuestDetailData>();
            s.Inventory.RCK ??= [];
            for (var i = 0; i < dropCount; i++)
            {
                var itemDf = PlayerStateStore.PickWeightedId(poolPairs, fallback: g.DefaultFallbackGatherItemDf);
                var chosenRow = poolRows.FirstOrDefault(r => r.ItemDf == itemDf) ?? poolRows[0];
                var (qty, trt) = _field.RollGatherQualityAndTrait(meta.GatherAreaId, chosenRow, hasTool, hasPowder);
                qty = Math.Clamp(qty + meta.QualityBonus, 1, 100);
                var item = _store.CreateInventoryItem(++s.NextItemId, itemDf, _store.GetItemCategory(itemDf), qty: qty, plc: 2, trt: trt);
                s.Inventory.RCK.Add(item);
                dropped.Add(item);
                _field.TryAdvanceGatherQuestLocked(acc, s, itemDf, changedQuests, dropped);
            }

            _recipe.UnlockRecipesForObtainedItemsLocked(s, dropped.Select(i => i.DF));
            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SyncInventoryCounts(s.Inventory);
            _store.SaveLocked(acc.Id, s);

            var data = new SpotPickData
            {
                SPT_UP = [new PickupSpotData { NO = spotNo, POS = spotNo, KILL = 1, ICON = string.Empty, TL = [], PK = string.Empty }]
            };
            return (
                data,
                _store.MakeInvAdd([.. dropped]),
                s.Inventory,
                changedQuests.Count > 0 ? _store.BuildLocalizedQuestSummary(changedQuests) : null,
                s.Recipes.Count != recipesBefore ? s.Alchemy : null,
                s.Wealth);
        }
    }

    public (GimmickActivateData Data, InventoryListData InvAdd, QuestSummaryData? QuestDelta, AlchemyUserInfoData? Alc, WealthListData Wealth)
        ActivateDungeonGimmick(PlayerAccount acc, int gimmickNo, long useItemId)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            _field.DecrementOrRemoveToolLocked(s, useItemId);

            var (did, flr) = _store.ActiveDungeon.TryGetValue(acc.Id, out var d) ? d : (_store.Config.Global.DefaultFallbackDungeonId, 1);
            var dCfg = _store.Config.Dungeons.TryGetValue(did, out var dCfgTmp) ? dCfgTmp : null;
            var dArea = dCfg?.ReturnArea ?? 1;
            var pos = _store.DungeonGimmickPos.TryGetValue((acc.Id, did, flr, gimmickNo), out var gp) ? gp : 0;
            if (_store.DungeonFloorCache.TryGetValue((acc.Id, did, flr), out var floorPayload))
            {
                var gSpot = floorPayload.GIM.FirstOrDefault(x => x.NO == gimmickNo);
                if (gSpot is not null) { gSpot.STA = 1; gSpot.KILL = 1; }
            }

            var dropped = new List<InventoryInfoData>();
            var changedQuests = new List<QuestDetailData>();

            // QuestArea (PartsProcedural POS >= 4000 or FieldDungeon typeId=12 QuestArea POS, incl. EN OBB aliases)
            var targetAraDf = pos > 0 ? pos : gimmickNo;
            var isMatchingQuestArea = IsDungeonQuestAreaPos(targetAraDf)
                || IsDungeonQuestAreaPos(gimmickNo)
                || s.Quests.Any(q => q.STT == (int)AoQuestState.Ordering
                    && q.ARA is { Length: > 0 }
                    && q.ARA.Any(a => a.NOW < a.BDR
                        && (a.DF == targetAraDf || ResolveDungeonAnchorAlias(did, a.DF, AoDungeonAnchorKind.QuestArea) == targetAraDf)));
            if (isMatchingQuestArea)
            {
                var catalog = _master.GetMasterQuestCatalog();
                foreach (var q in s.Quests.ToList())
                {
                    if (q.STT != (int)AoQuestState.Ordering || q.ARA is null || q.ARA.Length == 0) continue;
                    var matchDf = IsDungeonQuestAreaPos(targetAraDf) ? targetAraDf : gimmickNo;
                    var areaMatches = catalog.QuestsByDf.TryGetValue(q.DF, out var mq)
                        && mq.Ara.Any(ma =>
                            (ma.Df == matchDf || ResolveDungeonAnchorAlias(did, ma.Df, AoDungeonAnchorKind.QuestArea) == matchDf)
                            && (ma.Area == 0 || ma.Area == dArea));
                    if (!areaMatches) continue;
                    if (!IsDungeonQuestAllowedOnFloor(did, matchDf, q.DF, flr)) continue;
                    var hit = false;
                    foreach (var cond in q.ARA)
                    {
                        if (cond.NOW >= cond.BDR) continue;
                        if (cond.DF != matchDf && ResolveDungeonAnchorAlias(did, cond.DF, AoDungeonAnchorKind.QuestArea) != matchDf) continue;
                        cond.NOW = Math.Min(cond.BDR, cond.NOW + 1);
                        hit = true;
                    }
                    if (!hit) continue;
                    if (q.TYPE == (int)AoQuestType.Place && q.TALK is { Length: > 0 })
                    {
                        foreach (var t in q.TALK)
                        {
                            if (t.DF == 0 && t.NOW < t.BDR) t.NOW = t.BDR;
                        }
                    }
                    if (MasterQuestCatalog.AreAllConditionsSatisfied(q))
                    {
                        foreach (var cd in _quest.CompleteQuestLocked(acc, s, q, dropped, out _))
                        {
                            if (changedQuests.All(x => x.DF != cd.DF)) changedQuests.Add(cd);
                        }
                    }
                }
                if (dCfg is not null && floorPayload is not null)
                {
                    RefreshActiveDungeonQuestAreasLocked(acc.Id, s, dCfg, did, flr, floorPayload);
                }
            }
            else
            {
                // Breakable stone / gimmick drop from GatherArea stone pool
                var floorRule = _store.Config.DungeonFloorRules.FirstOrDefault(r =>
                    r.DungeonId == did && flr >= r.FloorMin && flr <= r.FloorMax);
                var gatherArea = floorRule is { GatherAreaId: > 0 } ? floorRule.GatherAreaId : dArea;
                var qBonus = floorRule is { GatherQualityBonusPerFloor: > 0 } ? (flr / 2) * floorRule.GatherQualityBonusPerFloor : 0;
                var hasTool = useItemId > 0;
                var hasPowder = _store.FairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;
                var rows = _field.ResolveGatherRows(gatherArea, (int)AoSpotKind.Stone, hasTool);
                var pairs = rows.Select(r => (r.ItemDf, r.Weight)).ToArray();
                var itemDf = PlayerStateStore.PickWeightedId(pairs, fallback: _store.Config.Global.DefaultFallbackGatherItemDf);
                var chosenRow = rows.FirstOrDefault(r => r.ItemDf == itemDf)
                    ?? (rows.Count > 0 ? rows[0] : new GatherDropRow(gatherArea, (int)AoSpotKind.Stone, AoGatherPoolMode.Normal, itemDf, 10, 0, 0, 0));
                var (qty, trt) = _field.RollGatherQualityAndTrait(gatherArea, chosenRow, hasTool, hasPowder);
                qty = Math.Clamp(qty + qBonus, 1, 100);
                var item = _store.CreateInventoryItem(++s.NextItemId, itemDf, _store.GetItemCategory(itemDf), qty: qty, plc: 2, trt: trt);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(item);
                dropped.Add(item);
                _field.TryAdvanceGatherQuestLocked(acc, s, itemDf, changedQuests, dropped);
                _recipe.UnlockRecipesForObtainedItemsLocked(s, [itemDf]);
                _store.SyncInventoryCounts(s.Inventory);
            }

            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SaveLocked(acc.Id, s);
            return (
                new GimmickActivateData { ACT = true },
                _store.MakeInvAdd([.. dropped]),
                changedQuests.Count > 0 ? _store.BuildLocalizedQuestSummary(changedQuests) : null,
                s.Recipes.Count != recipesBefore ? s.Alchemy : null,
                s.Wealth);
        }
    }
}
