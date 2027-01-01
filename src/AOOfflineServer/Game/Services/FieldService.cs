using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class FieldService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly WorldRuleService _worldRule;
    private readonly QuestService _quest;
    private readonly RecipeService _recipe;
    private readonly RankingService _ranking;
    private readonly DailyMissionService _dailyMission;
    private readonly DegreeService _degree;

    public FieldService(PlayerStateStore store, IMasterDataRepository master, WorldRuleService worldRule, QuestService quest, RecipeService recipe, RankingService ranking, DailyMissionService dailyMission, DegreeService degree)
    {
        _store = store;
        _master = master;
        _worldRule = worldRule;
        _quest = quest;
        _recipe = recipe;
        _ranking = ranking;
        _dailyMission = dailyMission;
        _degree = degree;
    }

    public ExploreRoomCreateData CreateRoom(PlayerAccount acc, string? pho, int areaId)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var rid = ++s.NextRoomId;
            var actualArea = areaId > 0 ? areaId : 1;
            s.LastRoomId = rid;
            s.LastAreaId = actualArea;
            _store.RoomToArea[rid] = actualArea;
            _store.ActiveDungeon.TryRemove(acc.Id, out _);
            _store.FieldSessions[(acc.Id, actualArea)] = new FieldSessionState();
            _store.SaveLocked(acc.Id, s);
            return new ExploreRoomCreateData
            {
                RID = rid,
                PHO = string.IsNullOrEmpty(pho) ? $"room_{rid}" : pho
            };
        }
    }

    public int ResolveRoomArea(long rid, PlayerAccount? acc = null)
    {
        if (rid > 0 && _store.RoomToArea.TryGetValue(rid, out var areaId) && areaId > 0)
        {
            return areaId;
        }
        if (acc is not null)
        {
            lock (_store.GetPlayerLock(acc.Id))
            {
                var s = _store.GetOrLoadLocked(acc);
                if (rid > 0 && s.LastRoomId == rid && s.LastAreaId > 0)
                {
                    _store.RoomToArea[rid] = s.LastAreaId;
                    return s.LastAreaId;
                }
                if (rid > 0 && s.LastAreaId > 0)
                {
                    _store.RoomToArea[rid] = s.LastAreaId;
                    return s.LastAreaId;
                }
            }
        }
        return 1;
    }

    internal string ResolveFairyPowderExpr(long playerId) =>
        _store.FairyPowderExpiryUtc.TryGetValue(playerId, out var expiryUtc) && expiryUtc > DateTime.UtcNow
            ? PlayerStateStore.ToJstString(expiryUtc)
            : string.Empty;

    public FieldDataPayload BuildFieldData(int areaId, long playerId = 0)
    {
        var key = areaId > 0 ? areaId : 1;
        var cached = _store.SpawnTemplateCache.GetOrAdd(key, ParseSpawnListForArea);
        FieldSessionState? fs = null;
        HashSet<int>? hiddenByChance = null;
        if (playerId > 0)
        {
            fs = _store.FieldSessions.GetOrAdd((playerId, key), _ => new FieldSessionState());
            lock (fs)
            {
                if (!fs.ChanceRolled)
                {
                    foreach (var e in cached.ENS)
                    {
                        var zone = _worldRule.FindMatchingEnemyZone(key, e.NO, e.DF);
                        if (zone is { SpawnChancePct: < 100 } && Random.Shared.Next(100) >= zone.SpawnChancePct)
                        {
                            fs.HiddenByChanceEnemies.Add(e.NO);
                        }
                    }
                    fs.ChanceRolled = true;
                }
                if (fs.HiddenByChanceEnemies.Count > 0)
                {
                    hiddenByChance = [.. fs.HiddenByChanceEnemies];
                }
            }
        }

        var spt = cached.SPT.Select(p => new PickupSpotData
        {
            NO = p.NO,
            POS = p.POS,
            OC_00 = p.OC_00, OC_02 = p.OC_02, OC_04 = p.OC_04, OC_06 = p.OC_06, OC_08 = p.OC_08, OC_10 = p.OC_10,
            OC_12 = p.OC_12, OC_14 = p.OC_14, OC_16 = p.OC_16, OC_18 = p.OC_18, OC_20 = p.OC_20, OC_22 = p.OC_22,
            WEA_FIN = p.WEA_FIN, WEA_CLO = p.WEA_CLO, WEA_RAI = p.WEA_RAI, WEA_SNO = p.WEA_SNO, WEA_AFR = p.WEA_AFR,
            KILL = fs is not null && fs.PickedSpots.Contains(p.NO) ? 1 : 0,
            ICON = p.ICON,
            TL = p.TL,
            PK = p.PK
        }).ToArray();

        var gimList = cached.GIM.Select(g =>
        {
            var act = fs is not null && fs.ActivatedGimmicks.Contains(g.NO);
            return new GimmickSpotData
            {
                NO = g.NO,
                POS = g.POS,
                OC_00 = g.OC_00, OC_02 = g.OC_02, OC_04 = g.OC_04, OC_06 = g.OC_06, OC_08 = g.OC_08, OC_10 = g.OC_10,
                OC_12 = g.OC_12, OC_14 = g.OC_14, OC_16 = g.OC_16, OC_18 = g.OC_18, OC_20 = g.OC_20, OC_22 = g.OC_22,
                WEA_FIN = g.WEA_FIN, WEA_CLO = g.WEA_CLO, WEA_RAI = g.WEA_RAI, WEA_SNO = g.WEA_SNO, WEA_AFR = g.WEA_AFR,
                DF = g.DF,
                STA = act ? 1 : g.STA,
                KILL = act ? 1 : 0
            };
        }).ToList();

        var activeEnemyDfs = new HashSet<int>();
        var activeQuestDfs = new HashSet<int>();
        var activeQuestAreaSpots = new HashSet<int>();
        if (playerId > 0)
        {
            var catalog = _master.GetMasterQuestCatalog();
            lock (_store.GetPlayerLock(playerId))
            {
                if (_store.TryGetState(playerId, out var st))
                {
                    foreach (var q in st.Quests)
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
                                    && MasterQuestCatalog.IsAraConditionMatchingArea(catalog, q.DF, ai, a.DF, key))
                                {
                                    activeQuestAreaSpots.Add(a.DF);
                                }
                            }
                        }
                    }
                }
            }
        }

        if (activeQuestAreaSpots.Count > 0 && _store.QuestAreaTemplateCache.TryGetValue(key, out var qaTemplates))
        {
            foreach (var qa in qaTemplates)
            {
                if (!activeQuestAreaSpots.Contains(qa.POS)) continue;
                if (gimList.Any(g => g.NO == qa.NO)) continue;
                var act = fs is not null && fs.ActivatedGimmicks.Contains(qa.NO);
                gimList.Add(new GimmickSpotData
                {
                    NO = qa.NO,
                    POS = qa.POS,
                    OC_00 = qa.OC_00, OC_02 = qa.OC_02, OC_04 = qa.OC_04, OC_06 = qa.OC_06, OC_08 = qa.OC_08, OC_10 = qa.OC_10,
                    OC_12 = qa.OC_12, OC_14 = qa.OC_14, OC_16 = qa.OC_16, OC_18 = qa.OC_18, OC_20 = qa.OC_20, OC_22 = qa.OC_22,
                    WEA_FIN = qa.WEA_FIN, WEA_CLO = qa.WEA_CLO, WEA_RAI = qa.WEA_RAI, WEA_SNO = qa.WEA_SNO, WEA_AFR = qa.WEA_AFR,
                    DF = qa.DF,
                    STA = act ? 1 : qa.STA,
                    KILL = act ? 1 : 0
                });
            }
        }
        var gim = gimList.ToArray();

        var ensList = cached.ENS
            .Where(e => hiddenByChance is null || !hiddenByChance.Contains(e.NO))
            .Select(e => new EnemySpotData
        {
            NO = e.NO,
            POS = e.POS,
            OC_00 = e.OC_00, OC_02 = e.OC_02, OC_04 = e.OC_04, OC_06 = e.OC_06, OC_08 = e.OC_08, OC_10 = e.OC_10,
            OC_12 = e.OC_12, OC_14 = e.OC_14, OC_16 = e.OC_16, OC_18 = e.OC_18, OC_20 = e.OC_20, OC_22 = e.OC_22,
            WEA_FIN = e.WEA_FIN, WEA_CLO = e.WEA_CLO, WEA_RAI = e.WEA_RAI, WEA_SNO = e.WEA_SNO, WEA_AFR = e.WEA_AFR,
            DF = e.DF,
            LV = e.LV,
            RP = e.RP,
            KILL = fs is not null && fs.KilledEnemies.Contains(e.NO) ? 1 : 0
        }).ToList();

        var replacedQuestPosSet = new HashSet<int>();
        if (activeEnemyDfs.Count > 0 || activeQuestDfs.Count > 0)
        {
            if (_store.QuestEnemyTemplateCache.TryGetValue(key, out var qTemplates))
            {
                foreach (var t in qTemplates)
                {
                    var qSp = _store.Config.QuestEnemySpawns.FirstOrDefault(sp =>
                        sp.AreaId == key && sp.DungeonId == 0 && (sp.SpotPosId == t.NO || sp.QuestDf == t.NO));
                    var effDf = qSp is { EnemyDf: > 0 } ? qSp.EnemyDf : t.DF;
                    if (!activeEnemyDfs.Contains(effDf) && !activeEnemyDfs.Contains(t.DF) && !activeQuestDfs.Contains(t.NO)) continue;
                    if (ensList.Any(x => x.NO == t.NO)) continue;
                    if (t.POS < 100_000_000) replacedQuestPosSet.Add(t.POS);
                    var lv = qSp is { Level: > 0 } ? Math.Clamp(qSp.Level, 1, 99) : ResolveQuestEnemyLevel(key, t.NO, effDf, t.LV.ToString());
                    ensList.Add(new EnemySpotData
                    {
                        NO = t.NO,
                        POS = t.POS,
                        OC_00 = t.OC_00, OC_02 = t.OC_02, OC_04 = t.OC_04, OC_06 = t.OC_06, OC_08 = t.OC_08, OC_10 = t.OC_10,
                        OC_12 = t.OC_12, OC_14 = t.OC_14, OC_16 = t.OC_16, OC_18 = t.OC_18, OC_20 = t.OC_20, OC_22 = t.OC_22,
                        WEA_FIN = t.WEA_FIN, WEA_CLO = t.WEA_CLO, WEA_RAI = t.WEA_RAI, WEA_SNO = t.WEA_SNO, WEA_AFR = t.WEA_AFR,
                        DF = effDf,
                        LV = lv,
                        RP = t.RP,
                        KILL = fs is not null && fs.KilledEnemies.Contains(t.NO) ? 1 : 0
                    });
                }
            }

            foreach (var sp in _store.Config.QuestEnemySpawns)
            {
                if (sp.AreaId != key) continue;
                // Dungeon-scoped quest enemies stay inside their PartsProcedural / FieldDungeon instances.
                if (sp.DungeonId > 0) continue;
                if (!activeQuestDfs.Contains(sp.QuestDf) && !activeEnemyDfs.Contains(sp.EnemyDf)) continue;
                var spotPos = sp.SpotPosId > 0 ? sp.SpotPosId : (sp.QuestDf > 0 ? sp.QuestDf : sp.EnemyDf);
                if (spotPos <= 0) continue;
                if (spotPos < 100_000_000) replacedQuestPosSet.Add(spotPos);
                var lv = sp.Level > 0 ? Math.Clamp(sp.Level, 1, 99) : ResolveQuestEnemyLevel(key, spotPos, sp.EnemyDf, null);
                var existingIdx = ensList.FindIndex(x => x.NO == spotPos);
                if (existingIdx >= 0)
                {
                    if (ensList[existingIdx].DF == sp.EnemyDf) continue;
                    // Replace matching normal field spawner (e.g. SpawnList_02_002 POS=1..5 for 200008002 / 200010010).
                    ensList[existingIdx] = new EnemySpotData
                    {
                        NO = spotPos,
                        POS = spotPos,
                        OC_00 = 1, OC_02 = 1, OC_04 = 1, OC_06 = 1, OC_08 = 1, OC_10 = 1,
                        OC_12 = 1, OC_14 = 1, OC_16 = 1, OC_18 = 1, OC_20 = 1, OC_22 = 1,
                        WEA_FIN = 1, WEA_CLO = 1, WEA_RAI = 1, WEA_SNO = 1, WEA_AFR = 1,
                        DF = sp.EnemyDf,
                        LV = lv,
                        RP = string.Empty,
                        KILL = fs is not null && fs.KilledEnemies.Contains(spotPos) ? 1 : 0
                    };
                    continue;
                }
                ensList.Add(new EnemySpotData
                {
                    NO = spotPos,
                    POS = spotPos,
                    OC_00 = 1, OC_02 = 1, OC_04 = 1, OC_06 = 1, OC_08 = 1, OC_10 = 1,
                    OC_12 = 1, OC_14 = 1, OC_16 = 1, OC_18 = 1, OC_20 = 1, OC_22 = 1,
                    WEA_FIN = 1, WEA_CLO = 1, WEA_RAI = 1, WEA_SNO = 1, WEA_AFR = 1,
                    DF = sp.EnemyDf,
                    LV = lv,
                    RP = string.Empty,
                    KILL = fs is not null && fs.KilledEnemies.Contains(spotPos) ? 1 : 0
                });
            }
        }

        // Hide normal enemy spots standing directly under/overlapping active Quest Bosses (GlobalConfig.QuestBossOverlapHideRadius).
        var bossHideRadius = _store.Config.Global.QuestBossOverlapHideRadius;
        if (key != 90 && bossHideRadius > 0)
        {
            var activeQuestBossCoords = new List<(double X, double Z)>();
            foreach (var e in ensList)
            {
                if (e.POS < 100_000_000 || e.KILL != 0) continue;
                if (_store.EnemySpotCoords.TryGetValue((key, e.POS), out var bCoord))
                {
                    activeQuestBossCoords.Add(bCoord);
                }
                else
                {
                    var qSp = _store.Config.QuestEnemySpawns.FirstOrDefault(sp =>
                        sp.AreaId == key && sp.DungeonId == 0
                        && (sp.SpotPosId == e.POS || sp.QuestDf == e.POS)
                        && (sp.X != 0 || sp.Z != 0));
                    if (qSp is not null)
                    {
                        activeQuestBossCoords.Add((qSp.X, qSp.Z));
                    }
                }
            }

            if (activeQuestBossCoords.Count > 0)
            {
                var radiusSq = bossHideRadius * bossHideRadius;
                ensList.RemoveAll(e =>
                {
                    if (e.POS >= 100_000_000 || replacedQuestPosSet.Contains(e.POS)) return false;
                    if (!_store.EnemySpotCoords.TryGetValue((key, e.POS), out var nCoord)) return false;
                    foreach (var bCoord in activeQuestBossCoords)
                    {
                        var dx = nCoord.X - bCoord.X;
                        var dz = nCoord.Z - bCoord.Z;
                        if (dx * dx + dz * dz <= radiusSq) return true;
                    }
                    return false;
                });
            }
        }

        if (key == 90)
        {
            // Area 90 (降臨バトル): strip debug/test spawns from SpawnList_90_001 and bind the active
            // Advent season bosses onto anchors AdventBossAnchorBasePos..+4 with WEA_*=1 (OG file has 00000 mask!).
            var baseAnchor = _store.Config.Global.AdventBossAnchorBasePos;
            var legacyNos = _store.Config.Global.AdventAreaLegacyEnemyNos.ToHashSet();
            ensList.RemoveAll(e => legacyNos.Contains(e.NO) || (e.POS >= baseAnchor && e.POS <= baseAnchor + 4));
            var season = _ranking.TryGetActiveAdventSeasonRow();
            if (season is not null)
            {
                var slots = new List<(int QuestDf, int EnemyDf, int Level)>();
                var totalBosses = Math.Min(season.BossQuestDfs.Length, season.BossEnemyDfs.Length);
                for (var i = 0; i < totalBosses; i++)
                {
                    var lv = i < season.BossLevels.Length ? season.BossLevels[i] : 50;
                    slots.Add((season.BossQuestDfs[i], season.BossEnemyDfs[i], lv));
                }
                var orderedSlots = activeQuestDfs.Count > 0
                    ? slots.Where(sl => activeQuestDfs.Contains(sl.QuestDf)).ToList()
                    : [];
                var toEmit = orderedSlots.Count > 0 ? orderedSlots : slots.Take(5).ToList();
                for (var i = 0; i < Math.Min(5, toEmit.Count); i++)
                {
                    var anchor = baseAnchor + i;
                    var sl = toEmit[i];
                    ensList.Add(new EnemySpotData
                    {
                        NO = anchor,
                        POS = anchor,
                        OC_00 = 1, OC_02 = 1, OC_04 = 1, OC_06 = 1, OC_08 = 1, OC_10 = 1,
                        OC_12 = 1, OC_14 = 1, OC_16 = 1, OC_18 = 1, OC_20 = 1, OC_22 = 1,
                        WEA_FIN = 1, WEA_CLO = 1, WEA_RAI = 1, WEA_SNO = 1, WEA_AFR = 1,
                        DF = sl.EnemyDf,
                        LV = Math.Clamp(sl.Level, 1, 99),
                        RP = string.Empty,
                        KILL = fs is not null && fs.KilledEnemies.Contains(anchor) ? 1 : 0
                    });
                }
            }
        }

        return new FieldDataPayload
        {
            SPT = spt,
            GIM = gim,
            ENS = [.. ensList],
            NPC = cached.NPC,
            EXPR = playerId > 0 ? ResolveFairyPowderExpr(playerId) : string.Empty
        };
    }

    internal int ResolveEnemyDf(int pos, int eKind, int sub, int areaId = 0)
    {
        var (validDfs, byKindCat, byKind, _) = _master.GetEnemyLookup();
        if (pos >= 1_000_000 && validDfs.Contains(pos)) return pos;
        var simpleDf = eKind * 100 + sub;
        int baseDf;
        if (validDfs.Contains(simpleDf)) baseDf = simpleDf;
        else if (byKindCat.TryGetValue((eKind, sub), out var kcDf)) baseDf = kcDf;
        else if (byKind.TryGetValue(eKind, out var kDf)) baseDf = kDf;
        else baseDf = validDfs.Contains(3101) || validDfs.Count == 0 ? 3101 : simpleDf;

        if (areaId >= 100 && baseDf > 0 && baseDf < 1_000_000 && validDfs.Contains(1_000_000 + baseDf))
        {
            return 1_000_000 + baseDf;
        }
        return baseDf;
    }

    internal int ResolveQuestEnemyLevel(int areaId, int spotNo, int enemyDf, string? fallbackLevelStr)
    {
        var sp = _worldRule.ResolveQuestEnemySpawn(areaId, spotNo, enemyDf);
        if (sp is not null && sp.Level > 0)
        {
            return Math.Clamp(sp.Level, 1, 99);
        }
        var zone = _worldRule.FindMatchingEnemyZone(areaId, spotNo, enemyDf);
        if (zone is not null && zone.Level > 0)
        {
            return Math.Clamp(zone.Level, 1, 99);
        }
        if (spotNo >= 100_000_000)
        {
            return Math.Clamp(_master.GetAreaLevel(areaId), 1, 99);
        }
        return int.TryParse(fallbackLevelStr, out var lv) ? Math.Clamp(lv, 1, 99) : Math.Clamp(_master.GetAreaLevel(areaId), 1, 99);
    }

    internal int ResolveFieldEnemyLevel(int areaId, int spotNo, int enemyDf, string? fallbackLevelStr)
    {
        var zones = _store.Config.FieldEnemyZones
            .Where(z => z.AreaId == areaId && !z.Disabled && spotNo >= z.SpotNoMin && spotNo <= z.SpotNoMax && z.Level > 0)
            .OrderBy(z => z.SpotNoMax - z.SpotNoMin)
            .ToList();
        var exact = zones.FirstOrDefault(z => z.EnemyDf == enemyDf) ?? zones.FirstOrDefault(z => z.EnemyDf == 0);
        if (exact is not null)
        {
            return Math.Clamp(exact.Level, 1, 99);
        }
        return int.TryParse(fallbackLevelStr, out var lv) ? Math.Clamp(lv, 1, 99) : 2;
    }

    internal (int Fin, int Clo, int Rai, int Sno, int Afr) ResolvePickupWeather(int areaId, int spotKind)
    {
        var rule = _store.Config.SpotWeatherRules.FirstOrDefault(r => r.AreaId == areaId && r.SpotKind == spotKind)
            ?? _store.Config.SpotWeatherRules.FirstOrDefault(r => r.AreaId == 0 && r.SpotKind == spotKind);
        if (rule is null) return (1, 1, 1, 1, 1);
        var fin = rule.Sun ? 1 : 0;
        var rai = rule.Rain ? 1 : 0;
        var afr = rule.AfterRain ? 1 : 0;
        var sno = rule.Snow ? 1 : 0;
        return (fin, fin, rai, sno, afr);
    }

    internal GatherToolRuleRow? FindSpotToolRule(int areaId, int spotKind) =>
        _store.Config.GatherToolRules
            .Where(r => r.RuleType == AoGatherToolRuleType.SpotTool
                && (r.AreaId == areaId || r.AreaId == 0)
                && r.TargetKey == spotKind)
            .OrderByDescending(r => r.AreaId == areaId ? 1 : 0)
            .FirstOrDefault();

    internal PickupToolData[] ResolveSpotTools(int areaId, int spotKind)
    {
        if (areaId == 99) return [];
        var rule = FindSpotToolRule(areaId, spotKind);
        return rule is not null && rule.ToolItemDf > 0
            ? [new PickupToolData { DF = rule.ToolItemDf }]
            : [];
    }

    internal IEnumerable<string> LoadEffectiveSpawnLines(int areaId)
    {
        var lines = new List<string>();
        var stages = _master.GetMapInfoLookup().GroundStagesByArea.TryGetValue(areaId, out var foundStages) && foundStages.Count > 0
            ? foundStages
            : [1];
        foreach (var stageId in stages)
        {
            var path = Path.Combine(_store.SpawnListDir, $"SpawnList_{areaId:D2}_{stageId:D3}.txt");
            if (File.Exists(path))
            {
                lines.AddRange(File.ReadAllText(path).Split('\n'));
            }
        }
        if (lines.Count == 0)
        {
            var fallbackPath = Path.Combine(_store.SpawnListDir, $"SpawnList_{areaId:D2}_001.txt");
            if (File.Exists(fallbackPath))
            {
                lines.AddRange(File.ReadAllText(fallbackPath).Split('\n'));
            }
        }

        var overrides = _store.Config.SpawnListOverrides.Where(o => o.AreaId == areaId).ToList();
        if (overrides.Count == 0)
        {
            return lines;
        }

        foreach (var ov in overrides)
        {
            var act = ov.Action;
            var idx = lines.FindIndex(ln =>
            {
                var t = ln.Trim();
                if (string.IsNullOrEmpty(t)) return false;
                var comma = t.IndexOf(',');
                return comma > 0 && int.TryParse(t[..comma].Trim(), out var p) && p == ov.PosNo;
            });

            if (act == AoSpawnOverrideAction.Disable)
            {
                if (idx >= 0) lines.RemoveAt(idx);
                continue;
            }

            if (act == AoSpawnOverrideAction.Edit && idx >= 0)
            {
                var cols = lines[idx].Split(',').ToList();
                while (cols.Count < 10) cols.Add(string.Empty);
                var flagSplit = cols[8].Split('\\');
                var oldFlag = flagSplit.Length > 0 && !string.IsNullOrEmpty(flagSplit[0]) ? cols[8] : "0\\0";
                if (ov.SpotType > 0) cols[1] = ov.SpotType.ToString();
                if (!string.IsNullOrEmpty(ov.X)) cols[2] = ov.X;
                if (!string.IsNullOrEmpty(ov.Y)) cols[3] = ov.Y;
                if (!string.IsNullOrEmpty(ov.Z)) cols[4] = ov.Z;
                if (!string.IsNullOrEmpty(ov.Rx)) cols[5] = ov.Rx;
                if (!string.IsNullOrEmpty(ov.Ry)) cols[6] = ov.Ry;
                if (!string.IsNullOrEmpty(ov.Rz)) cols[7] = ov.Rz;
                cols[8] = !string.IsNullOrEmpty(ov.Flag) ? ov.Flag : oldFlag;
                if (!string.IsNullOrEmpty(ov.Meta)) cols[9] = ov.Meta;
                lines[idx] = string.Join(',', cols);
            }
            else if (act == AoSpawnOverrideAction.Add || idx < 0)
            {
                var line = $"{ov.PosNo},{(ov.SpotType > 0 ? ov.SpotType : 4)},{(string.IsNullOrEmpty(ov.X) ? "0" : ov.X)},{(string.IsNullOrEmpty(ov.Y) ? "0" : ov.Y)},{(string.IsNullOrEmpty(ov.Z) ? "0" : ov.Z)},{(string.IsNullOrEmpty(ov.Rx) ? "0" : ov.Rx)},{(string.IsNullOrEmpty(ov.Ry) ? "0" : ov.Ry)},{(string.IsNullOrEmpty(ov.Rz) ? "0" : ov.Rz)},{(string.IsNullOrEmpty(ov.Flag) ? "0\\0" : ov.Flag)},{ov.Meta},";
                lines.Add(line);
            }
        }
        return lines;
    }

    internal FieldDataPayload ParseSpawnListForArea(int areaId)
    {
        var spt = new List<PickupSpotData>();
        var gim = new List<GimmickSpotData>();
        var questAreas = new List<GimmickSpotData>();
        var ens = new List<EnemySpotData>();
        var questEns = new List<EnemySpotData>();
        var npc = new List<NpcSpotData>();
        var seenSpotKey = new HashSet<(int SpotType, int Pos)>();
        var disabledEnemies = _store.Config.FieldEnemyZones
            .Where(z => z.AreaId == areaId && z.Disabled && z.EnemyDf > 0)
            .Select(z => z.EnemyDf)
            .ToHashSet();

        foreach (var raw in LoadEffectiveSpawnLines(areaId))
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line)) continue;
            var cols = line.Split(',');
            if (cols.Length < 10) continue;
            if (!int.TryParse(cols[0].Trim(), out var pos)) continue;
            if (!int.TryParse(cols[1].Trim(), out var spotType)) continue;
            if (!seenSpotKey.Add((spotType, pos))) continue;

            var meta = cols[9].Trim();
            switch (spotType)
            {
                case 4:
                {
                    var segs = meta.Split('/');
                    var kind = segs.Length > 0 && int.TryParse(segs[0], out var kv) ? kv : 2;
                    var (wFin, wClo, wRai, wSno, wAfr) = ResolvePickupWeather(areaId, kind);
                    _store.SpotKinds[(areaId, pos)] = kind;
                    spt.Add(new PickupSpotData
                    {
                        NO = pos,
                        POS = pos,
                        WEA_FIN = wFin,
                        WEA_CLO = wClo,
                        WEA_RAI = wRai,
                        WEA_SNO = wSno,
                        WEA_AFR = wAfr,
                        ICON = string.Empty,
                        TL = ResolveSpotTools(areaId, kind),
                        PK = string.Empty
                    });
                    break;
                }

                case 3:
                {
                    if (double.TryParse(cols[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sx)
                        && double.TryParse(cols[4].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sz))
                    {
                        _store.EnemySpotCoords[(areaId, pos)] = (sx, sz);
                    }
                    var segs = meta.Split('/');
                    // Area 10+ normal spawners use 102001+ (or 90010025 in event areas); quest/special spawners use segs[9] != 0 or 9-digit quest/boss IDs (>= 100_000_000).
                    var isQuestOnly = pos >= 100_000_000 || (segs.Length > 9 && int.TryParse(segs[9], out var qo) && qo != 0);
                    var eKind = segs.Length > 0 && int.TryParse(segs[0], out var ek) ? ek : 31;
                    var sub = segs.Length > 1 && int.TryParse(segs[1], out var sb) ? sb : 1;
                    int df;
                    if (isQuestOnly)
                    {
                        var qSp = _store.Config.QuestEnemySpawns.FirstOrDefault(x =>
                            x.AreaId == areaId && x.DungeonId == 0 && (x.SpotPosId == pos || x.QuestDf == pos));
                        df = qSp is { EnemyDf: > 0 } ? qSp.EnemyDf : ResolveEnemyDf(pos, eKind, sub, areaId);
                    }
                    else
                    {
                        df = ResolveEnemyDf(pos, eKind, sub, areaId);
                    }
                    if (!isQuestOnly)
                    {
                        var ovZone = _store.Config.FieldEnemyZones
                            .Where(z => z.AreaId == areaId && !z.Disabled && z.OverrideEnemyDf > 0
                                && pos >= z.SpotNoMin && pos <= z.SpotNoMax
                                && (z.EnemyDf == 0 || z.EnemyDf == df))
                            .OrderByDescending(z => z.EnemyDf == df ? 1 : 0)
                            .ThenBy(z => z.SpotNoMax - z.SpotNoMin)
                            .FirstOrDefault();
                        if (ovZone is not null)
                        {
                            df = ovZone.OverrideEnemyDf;
                        }
                    }
                    if (disabledEnemies.Contains(df)) break;

                    var lv = isQuestOnly
                        ? ResolveQuestEnemyLevel(areaId, pos, df, segs.Length > 5 ? segs[5] : null)
                        : ResolveFieldEnemyLevel(areaId, pos, df, segs.Length > 5 ? segs[5] : null);
                    var oc = _worldRule.ResolveTimeMaskArray(areaId, pos, df, segs.Length > 3 ? segs[3] : string.Empty);
                    var wea = WorldRuleService.ResolveWeatherMaskArray(segs.Length > 4 ? segs[4] : string.Empty);
                    var spotObj = new EnemySpotData
                    {
                        NO = pos,
                        POS = pos,
                        OC_00 = oc[0], OC_02 = oc[1], OC_04 = oc[2], OC_06 = oc[3], OC_08 = oc[4], OC_10 = oc[5],
                        OC_12 = oc[6], OC_14 = oc[7], OC_16 = oc[8], OC_18 = oc[9], OC_20 = oc[10], OC_22 = oc[11],
                        WEA_FIN = wea[0], WEA_CLO = wea[1], WEA_RAI = wea[2], WEA_SNO = wea[3], WEA_AFR = wea[4],
                        DF = df,
                        LV = lv,
                        RP = string.Empty
                    };
                    if (isQuestOnly)
                    {
                        if (pos >= 100_000_000) questEns.Add(spotObj);
                    }
                    else
                    {
                        ens.Add(spotObj);
                    }
                    break;
                }

                case 9:
                {
                    var slashIdx = meta.IndexOf('\\');
                    var dfStr = slashIdx >= 0 ? meta[..slashIdx] : meta.Split('/')[0];
                    var dfVal = int.TryParse(dfStr, out var gdf) ? gdf : 0;
                    _store.GimmickPrefabs[(areaId, pos)] = meta;
                    gim.Add(new GimmickSpotData
                    {
                        NO = pos,
                        POS = pos,
                        DF = dfVal,
                        STA = 0
                    });
                    break;
                }

                case 12:
                {
                    // Type 12 = eSpawnerKind.QuestArea (blue event trigger circle on field).
                    // Store separately in _questAreaTemplateCache and emit only when player has an Ordering quest targeting this ARA.DF.
                    questAreas.Add(new GimmickSpotData
                    {
                        NO = pos,
                        POS = pos,
                        DF = 0,
                        STA = 0
                    });
                    break;
                }

                case 11:
                {
                    var segs = meta.Split('/');
                    var dfVal = segs.Length > 0 && int.TryParse(segs[0], out var ndf) ? ndf : 1010;
                    npc.Add(new NpcSpotData
                    {
                        NO = pos,
                        POS = pos,
                        DF = dfVal
                    });
                    break;
                }
            }
        }

        if (areaId == 99 && spt.Count == 0)
        {
            spt.Add(new PickupSpotData { NO = 1, POS = 1 });
            spt.Add(new PickupSpotData { NO = 2, POS = 2 });
            spt.Add(new PickupSpotData { NO = 3, POS = 3 });
            spt.Add(new PickupSpotData { NO = 4, POS = 4 });
        }

        _store.QuestEnemyTemplateCache[areaId] = questEns;
        _store.QuestAreaTemplateCache[areaId] = questAreas;
        return new FieldDataPayload
        {
            SPT = [.. spt],
            GIM = [.. gim],
            ENS = [.. ens],
            NPC = [.. npc],
            EXPR = string.Empty
        };
    }

    public (FieldDataPayload Field, QuestSummaryData? QuestDelta, UnlockAreaListData Areas) OnEnterField(
        PlayerAccount acc,
        int areaId,
        bool isReload = false)
    {
        var targetArea = areaId > 0 ? areaId : 1;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            _store.PlayerCurrentArea[acc.Id] = targetArea;
            if (!isReload)
            {
                _store.ActiveDungeon.TryRemove(acc.Id, out _);
                _store.FieldSessions.TryAdd((acc.Id, targetArea), new FieldSessionState());
                if (targetArea > 0)
                {
                    s.LastAreaId = targetArea;
                }
            }

            if (_worldRule.EvaluateAreaAccessLocked(s, targetArea).Allowed)
            {
                var areas = (s.Areas.LIST ?? []).ToList();
                if (!areas.Any(a => a.DF == targetArea))
                {
                    areas.Add(new UnlockAreaInfoData { DF = targetArea });
                    s.Areas.LIST = [.. areas];
                }
            }

            var changedQuests = new List<QuestDetailData>();
            foreach (var q in s.Quests.ToList())
            {
                if (q.STT != (int)AoQuestState.Ordering || q.REG is not { Length: > 0 }) continue;
                var hit = false;
                foreach (var cond in q.REG)
                {
                    if (cond.NOW >= cond.BDR) continue;
                    if (cond.DF != targetArea && cond.DF != 0) continue;
                    cond.NOW = Math.Max(1, cond.BDR);
                    hit = true;
                }
                if (!hit) continue;

                if (MasterQuestCatalog.AreAllConditionsSatisfied(q))
                {
                    foreach (var d in _quest.CompleteQuestLocked(acc, s, q, invAddItems: null, out _))
                    {
                        if (changedQuests.All(x => x.DF != d.DF)) changedQuests.Add(d);
                    }
                }
            }

            foreach (var reconciled in _quest.ReconcileQuestsAndDegreesLocked(s))
            {
                if (changedQuests.All(x => x.DF != reconciled.DF)) changedQuests.Add(reconciled);
            }

            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = changedQuests.Count > 0
                ? _store.BuildLocalizedQuestSummary(changedQuests)
                : null;
            return (BuildFieldData(targetArea, acc.Id), questDelta, s.Areas);
        }
    }

    internal static int GetSpotKindAlias(int spotKind) => spotKind switch
    {
        (int)AoSpotKind.Stone => (int)AoSpotKind.StoneN,
        (int)AoSpotKind.StoneN => (int)AoSpotKind.Stone,
        (int)AoSpotKind.Tree => (int)AoSpotKind.TreeS,
        (int)AoSpotKind.TreeS => (int)AoSpotKind.Tree,
        (int)AoSpotKind.Flower => (int)AoSpotKind.FlowerN,
        (int)AoSpotKind.FlowerN => (int)AoSpotKind.Flower,
        (int)AoSpotKind.Fishing => (int)AoSpotKind.ShiningFishing,
        (int)AoSpotKind.ShiningFishing => (int)AoSpotKind.Fishing,
        _ => 0
    };

    internal List<GatherDropRow> ResolveGatherRows(int areaId, int spotKind, bool rareBoost)
    {
        var allForArea = _store.Config.GatherDropPools.Where(r => r.AreaId == areaId && r.SpotKind == spotKind).ToList();
        if (allForArea.Count == 0)
        {
            var aliasKind = GetSpotKindAlias(spotKind);
            if (aliasKind > 0)
            {
                allForArea = _store.Config.GatherDropPools.Where(r => r.AreaId == areaId && r.SpotKind == aliasKind).ToList();
            }
        }
        if (allForArea.Count > 0)
        {
            if (rareBoost)
            {
                var rare = allForArea.Where(r => r.PoolMode == AoGatherPoolMode.Rare).ToList();
                if (rare.Count > 0) return rare;
            }
            var norm = allForArea.Where(r => r.PoolMode == AoGatherPoolMode.Normal).ToList();
            if (norm.Count > 0) return norm;
            return allForArea;
        }

        var areaDrops = _master.GetAreaDrops(areaId);
        if (areaDrops.Length > 0)
        {
            return areaDrops.Select(df => new GatherDropRow(areaId, spotKind, AoGatherPoolMode.Normal, df, 10, 0, 0, 0)).ToList();
        }

        if (areaId != 1)
        {
            var area1Fallback = ResolveGatherRows(1, spotKind, rareBoost);
            if (area1Fallback.Count > 0) return area1Fallback;
        }

        var fbItem = _store.Config.Global.DefaultFallbackGatherItemDf;
        return
        [
            new GatherDropRow(areaId, spotKind, AoGatherPoolMode.Normal, 10710001, 40, 0, 0, 0),
            new GatherDropRow(areaId, spotKind, AoGatherPoolMode.Normal, 10900001, 30, 0, 0, 0),
            new GatherDropRow(areaId, spotKind, AoGatherPoolMode.Normal, fbItem, 30, 0, 0, 0)
        ];
    }

    internal int ApplyFairyPowderQualityBonus(int baseQty)
    {
        var g = _store.Config.Global;
        var bonus = baseQty <= 79 ? g.FairyPowderBonusLe79
            : baseQty <= 89 ? g.FairyPowderBonusLe89
            : baseQty <= 99 ? g.FairyPowderBonusLe99
            : 0;
        return Math.Clamp(baseQty + bonus, 1, 100);
    }

    internal (int Qty, int Trt) RollGatherQualityAndTrait(
        int areaId,
        GatherDropRow pickedRow,
        bool hasTool,
        bool hasPowder)
    {
        var g = _store.Config.Global;
        var areaLevel = _master.GetAreaLevel(areaId);
        var family = _worldRule.ResolveGatherTraitFamilyForItem(areaLevel, pickedRow.ItemDf);
        var lvBonus = Math.Clamp((areaLevel - 1) / 10, 0, 5);

        if (pickedRow.FixedQty > 0)
        {
            var fixedQty = hasPowder ? ApplyFairyPowderQualityBonus(pickedRow.FixedQty) : pickedRow.FixedQty;
            var fixedLv = pickedRow.FixedTraitLv > 0 ? pickedRow.FixedTraitLv : g.CarriageFixedTraitLv;
            return (fixedQty, _master.ResolveTraitId(family, fixedLv + lvBonus));
        }

        var (qty, _) = hasTool
            ? _worldRule.RollByQualityRule("Gather_Tool", 35, 74)
            : _worldRule.RollByQualityRule("Gather_Unbuffed", 10, 64);

        if (hasPowder)
        {
            qty = ApplyFairyPowderQualityBonus(qty);
        }

        var traitChance = (hasTool && hasPowder) ? g.GatherTraitChanceBothBuff
            : (hasTool || hasPowder) ? g.GatherTraitChanceOneBuff
            : g.GatherTraitChanceNone;
        if (Random.Shared.Next(100) >= traitChance)
        {
            return (qty, 0);
        }

        var lvRuleKey = (hasTool && hasPowder) ? "Gather_TraitLv_BothBuff"
            : (hasTool || hasPowder) ? "Gather_TraitLv_OneBuff"
            : qty < 30 ? "Gather_TraitLv_QtyLt30"
            : qty < 60 ? "Gather_TraitLv_QtyLt60"
            : "Gather_TraitLv_QtyGe60";

        var baseLv = _worldRule.RollTraitLevelFromRule(lvRuleKey, traitChance, fallbackLv: 1);
        return (qty, _master.ResolveTraitId(family, baseLv + lvBonus));
    }

    internal void DecrementOrRemoveToolLocked(PlayerGameState s, long useItemId)
    {
        if (useItemId <= 0) return;
        foreach (var list in new[] { s.Inventory.RCK, s.Inventory.CON })
        {
            if (list is null) continue;
            var it = list.FirstOrDefault(x => x.ID == useItemId);
            if (it is null) continue;
            it.QUA -= 1;
            if (it.QUA <= 0)
            {
                list.Remove(it);
                _store.SyncInventoryCounts(s.Inventory);
            }
            return;
        }
    }

    internal void TryAdvanceGatherQuestLocked(
        PlayerAccount acc,
        PlayerGameState s,
        int itemDf,
        List<QuestDetailData> changedQuests,
        List<InventoryInfoData>? invAdded = null)
    {
        foreach (var q in s.Quests.ToList())
        {
            if (q.STT != (int)AoQuestState.Ordering) continue;
            var hit = false;
            foreach (var arr in new[] { q.GET, q.PIC })
            {
                if (arr is null) continue;
                foreach (var cond in arr)
                {
                    if (cond.NOW >= cond.BDR) continue;
                    if (cond.DF != itemDf && cond.DF != 0) continue;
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
        }
    }

    public (SpotPickData Data, InventoryListData InvAdd, InventoryListData FullInv, QuestSummaryData? QuestDelta, AlchemyUserInfoData? Alc, WealthListData Wealth) PickSpot(PlayerAccount acc, int spotNo, long useItemId)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var g = _store.Config.Global;
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            s.Stats.TotalGatherCount++;
            _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.Gather, 1);
            DecrementOrRemoveToolLocked(s, useItemId);

            var areaId = _store.PlayerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99;
            var fs = _store.FieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
            fs.PickedSpots.Add(spotNo);

            var dropped = new List<InventoryInfoData>();
            var changedQuests = new List<QuestDetailData>();
            var hasTool = useItemId > 0;
            var hasPowder = _store.FairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;

            if (areaId == 99)
            {
                var tutKind = spotNo % 2 == 1 ? 1 : 2;
                var tutRows = ResolveGatherRows(99, tutKind, rareBoost: false);
                var tutPairs = tutRows.Select(r => (r.ItemDf, r.Weight)).ToArray();
                var itemDf = PlayerStateStore.PickWeightedId(tutPairs, fallback: (spotNo % 2 == 1) ? 10710001 : 10920001);
                var (qty, _) = _worldRule.RollByQualityRule("Gather_Tutorial99", 20, 30);
                var picked = _store.CreateInventoryItem(++s.NextItemId, itemDf, _store.GetItemCategory(itemDf), qty: qty, plc: 2);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(picked);
                dropped.Add(picked);
                TryAdvanceGatherQuestLocked(acc, s, itemDf, changedQuests, dropped);
            }
            else
            {
                if (!_store.SpotKinds.ContainsKey((areaId, spotNo)))
                {
                    _store.SpawnTemplateCache.GetOrAdd(areaId, ParseSpawnListForArea);
                }
                var spotKind = _store.SpotKinds.TryGetValue((areaId, spotNo), out var sk) ? sk : 2;
                var poolRows = ResolveGatherRows(areaId, spotKind, hasTool);
                var fixedCount = poolRows.FirstOrDefault(r => r.FixedCount > 0)?.FixedCount ?? 0;

                var baseCount = fixedCount > 0
                    ? fixedCount
                    : PlayerStateStore.PickWeightedId(g.GatherDropCountWeights, fallback: 1);
                var extraPerTool = hasTool
                    ? (FindSpotToolRule(areaId, spotKind)?.ExtraDropCount is int ex and > 0 ? ex : g.FairyToolExtraDropCount)
                    : 0;
                var dropCount = baseCount + extraPerTool;

                var poolPairs = poolRows.Select(r => (r.ItemDf, r.Weight)).ToArray();
                s.Inventory.RCK ??= [];
                for (var i = 0; i < dropCount; i++)
                {
                    var itemDf = PlayerStateStore.PickWeightedId(poolPairs, fallback: 10710001);
                    var chosenRow = poolRows.FirstOrDefault(r => r.ItemDf == itemDf) ?? poolRows[0];
                    var (qty, trt) = RollGatherQualityAndTrait(areaId, chosenRow, hasTool, hasPowder);
                    var item = _store.CreateInventoryItem(++s.NextItemId, itemDf, _store.GetItemCategory(itemDf), qty: qty, plc: 2, trt: trt);
                    s.Inventory.RCK.Add(item);
                    dropped.Add(item);
                    TryAdvanceGatherQuestLocked(acc, s, itemDf, changedQuests, dropped);
                }
            }

            _recipe.UnlockRecipesForObtainedItemsLocked(s, dropped.Select(i => i.DF));
            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SyncInventoryCounts(s.Inventory);
            _store.SaveLocked(acc.Id, s);
            var qstDelta = changedQuests.Count > 0
                ? _store.BuildLocalizedQuestSummary(changedQuests)
                : null;

            var data = new SpotPickData
            {
                SPT_UP =
                [
                    new PickupSpotData
                    {
                        NO = spotNo,
                        POS = spotNo,
                        KILL = 1,
                        ICON = string.Empty,
                        TL = [],
                        PK = string.Empty
                    }
                ]
            };
            return (data, _store.MakeInvAdd([.. dropped]), s.Inventory, qstDelta, s.Recipes.Count != recipesBefore ? s.Alchemy : null, s.Wealth);
        }
    }

    public (GimmickActivateData Data, InventoryListData InvAdd, QuestSummaryData? QuestDelta, AlchemyUserInfoData? Alc, WealthListData Wealth) ActivateGimmick(PlayerAccount acc, int gimmickNo, long useItemId)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            DecrementOrRemoveToolLocked(s, useItemId);

            var areaId = _store.PlayerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 1;
            var fs = _store.FieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
            fs.ActivatedGimmicks.Add(gimmickNo);

            if (!_store.GimmickPrefabs.ContainsKey((areaId, gimmickNo)))
            {
                _store.SpawnTemplateCache.GetOrAdd(areaId, ParseSpawnListForArea);
            }
            var meta = _store.GimmickPrefabs.TryGetValue((areaId, gimmickNo), out var m) ? m : string.Empty;
            var hasTool = useItemId > 0;
            var hasPowder = _store.FairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;

            var allGim = _store.Config.GimmickDropPools
                .Where(g => g.AreaId == areaId || g.AreaId == 0)
                .OrderByDescending(g => g.AreaId == areaId ? 1 : 0)
                .ToList();

            var keywords = allGim.Select(g => g.PrefabKeyword).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var matchedKeyword = keywords.FirstOrDefault(k => !k.Equals("Taru", StringComparison.OrdinalIgnoreCase) && meta.Contains(k, StringComparison.OrdinalIgnoreCase))
                ?? (keywords.FirstOrDefault(k => k.Equals("Taru", StringComparison.OrdinalIgnoreCase)) ?? keywords.FirstOrDefault() ?? "Taru");

            var rows = allGim.Where(g => g.PrefabKeyword.Equals(matchedKeyword, StringComparison.OrdinalIgnoreCase)).ToList();
            var poolPairs = rows.Count > 0
                ? rows.Select(g => (g.ItemDf, g.Weight)).ToArray()
                : _store.Config.Global.DefaultFallbackGimmickDropPool;
            var countWeights = rows.FirstOrDefault(r => r.CountWeights.Length > 0)?.CountWeights ?? [(1, 55), (2, 45)];
            var effKind = rows.FirstOrDefault()?.EffectiveSpotKind ?? 2;
            var dropCount = PlayerStateStore.PickWeightedId(countWeights, fallback: 1);

            var dropped = new List<InventoryInfoData>();
            var changedQuests = new List<QuestDetailData>();
            s.Inventory.RCK ??= [];
            for (var i = 0; i < dropCount; i++)
            {
                var itemDf = PlayerStateStore.PickWeightedId(poolPairs, fallback: 10900001);
                var pseudoRow = new GatherDropRow(areaId, effKind, AoGatherPoolMode.Normal, itemDf, 10, 0, 0, 0);
                var (qty, trt) = RollGatherQualityAndTrait(areaId, pseudoRow, hasTool, hasPowder);
                var item = _store.CreateInventoryItem(++s.NextItemId, itemDf, _store.GetItemCategory(itemDf), qty: qty, plc: 2, trt: trt);
                s.Inventory.RCK.Add(item);
                dropped.Add(item);
                TryAdvanceGatherQuestLocked(acc, s, itemDf, changedQuests, dropped);
            }

            _recipe.UnlockRecipesForObtainedItemsLocked(s, dropped.Select(i => i.DF));
            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SyncInventoryCounts(s.Inventory);
            _store.SaveLocked(acc.Id, s);
            var qstDelta = changedQuests.Count > 0
                ? _store.BuildLocalizedQuestSummary(changedQuests)
                : null;
            return (new GimmickActivateData { ACT = true }, _store.MakeInvAdd([.. dropped]), qstDelta, s.Recipes.Count != recipesBefore ? s.Alchemy : null, s.Wealth);
        }
    }

    public InventoryListData UseFieldHealOrCure(PlayerAccount acc, long[] itemIds)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID));
                s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID));
                _store.SyncInventoryCounts(s.Inventory);
            }
            _store.SaveLocked(acc.Id, s);
            return s.Inventory;
        }
    }

    public (ItemSprinkleData Data, InventoryListData Inventory) UseFieldSprinkle(PlayerAccount acc, long[] itemIds)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var powderQty = 50;
            var powderDf = _store.Config.Global.FairyPowderItemDf;
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                var usedItem = s.Inventory.RCK?.FirstOrDefault(x => set.Contains(x.ID))
                    ?? s.Inventory.CON?.FirstOrDefault(x => set.Contains(x.ID));
                if (usedItem is not null)
                {
                    if (usedItem.QTY > 0) powderQty = usedItem.QTY;
                    if (usedItem.DF > 0) powderDf = usedItem.DF;
                }
                s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID));
                s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID));
                _store.SyncInventoryCounts(s.Inventory);
            }

            var durRule = _store.Config.GatherToolRules
                .FirstOrDefault(r => r.RuleType == AoGatherToolRuleType.PowderDuration
                    && (r.ToolItemDf == powderDf || r.ToolItemDf == 0)
                    && powderQty >= r.MinQty && powderQty <= r.MaxQty);
            var durationMinutes = durRule is not null && durRule.Value > 0
                ? durRule.Value
                : powderQty switch { >= 80 => 20, >= 60 => 10, >= 30 => 5, _ => 3 };

            var expiryUtc = DateTime.UtcNow.AddMinutes(durationMinutes);
            _store.FairyPowderExpiryUtc[acc.Id] = expiryUtc;
            _store.SaveLocked(acc.Id, s);
            return (new ItemSprinkleData { EXPR = PlayerStateStore.ToJstString(expiryUtc) }, s.Inventory);
        }
    }

    public InventoryListData DropInventoryItems(PlayerAccount acc, long[] itemIds)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID) && x.HLD == 0 && x.EC == 0);
                s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID) && x.HLD == 0 && x.EC == 0);
                _store.SyncInventoryCounts(s.Inventory, s);
            }
            _store.SaveLocked(acc.Id, s);
            return s.Inventory;
        }
    }

    public (QuestTalkData Data, QuestSummaryData? QuestDelta, InventoryListData? Inv, InventoryListData InvAdd, WealthListData Wealth, PartyInfoData? Party, AlchemyUserInfoData? Alc)
        NpcQuestTalk(PlayerAccount acc, int questDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            var q = questDf > 0
                ? s.Quests.FirstOrDefault(x => x.STT == (int)AoQuestState.Ordering && x.DF == questDf)
                : s.Quests.FirstOrDefault(x => x.STT == (int)AoQuestState.Ordering && x.TALK is { Length: > 0 });
            if (q is null)
            {
                return (
                    new QuestTalkData
                    {
                        QST = null,
                        PNT = new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }
                    },
                    null,
                    null,
                    _store.MakeInvAdd([]),
                    s.Wealth,
                    null,
                    null
                );
            }

            if (q.TALK is { Length: > 0 })
            {
                foreach (var cond in q.TALK)
                {
                    cond.NOW = Math.Max(1, cond.BDR);
                }
            }
            var invAdded = new List<InventoryInfoData>();
            var changed = _quest.CompleteQuestLocked(acc, s, q, invAdded, out var partyChanged);
            _store.SaveLocked(acc.Id, s);

            return (
                new QuestTalkData
                {
                    QST = _store.BuildLocalizedQuest(q),
                    PNT = new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }
                },
                changed.Count > 0 ? _store.BuildLocalizedQuestSummary(changed) : null,
                partyChanged ? s.Inventory : null,
                _store.MakeInvAdd([.. invAdded]),
                s.Wealth,
                partyChanged ? _store.BuildLocalizedParty(s.Party) : null,
                s.Recipes.Count != recipesBefore ? s.Alchemy : null
            );
        }
    }

    public GateOpenInfoData GetGateInfo(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            return new GateOpenInfoData
            {
                GT = _store.BuildLocalizedGates(s.Gates),
                UNM = 0
            };
        }
    }

    public (GateOpenInfoData Info, InventoryListData Inv) GetGateInfoWithInventory(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            _store.SyncInventoryCounts(s.Inventory, s);
            return (
                new GateOpenInfoData
                {
                    GT = _store.BuildLocalizedGates(s.Gates),
                    UNM = 0
                },
                s.Inventory);
        }
    }

    internal StrageExpandDetailData BuildStorageExpandDetailLocked(PlayerGameState s, AoStorageKind kind)
    {
        var g = _store.Config.Global;
        var isRuck = kind == AoStorageKind.Rucksack;
        var baseSz = isRuck ? g.RucksackSize : g.ContainerSize;
        var step = Math.Max(1, isRuck ? g.RuckExpandStep : g.ContainerExpandStep);
        var max = Math.Max(0, isRuck ? g.RuckExpandMaxCount : g.ContainerExpandMaxCount);
        var cost = Math.Max(0, isRuck ? g.RuckExpandCostCole : g.ContainerExpandCostCole);
        var cnt = Math.Clamp(isRuck ? s.RuckExpandCount : s.ContainerExpandCount, 0, max);
        var now = baseSz + cnt * step;
        var next = cnt < max ? now + step : now;
        var prc = cnt < max ? cost : 0;
        return new StrageExpandDetailData
        {
            CNT = cnt,
            MAX = max,
            NOW = now,
            NEXT = next,
            PRC = prc
        };
    }

    public StrageExpandDetailData GetStorageExpandStatus(PlayerAccount acc, AoStorageKind kind)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            return BuildStorageExpandDetailLocked(s, kind);
        }
    }

    public (int Err, List<PopupInfoData>? Pop, StrageExpandDetailData Enl, WealthListData Wealth, InventoryListData Inv)
        EnlargeStorage(PlayerAccount acc, AoStorageKind kind)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var detail = BuildStorageExpandDetailLocked(s, kind);
            var label = kind == AoStorageKind.Rucksack ? _store.L("SRV_MSG_BAG_RUCK", "リュック") : _store.L("SRV_MSG_BAG_CONT", "コンテナ");
            if (detail.CNT >= detail.MAX)
            {
                return (
                    1,
                    [new PopupInfoData { TYPE = 1, CAP = label, MSG = _store.LF("SRV_MSG_BAG_MAX_FMT", "{0}の拡張上限に達しています。", label), BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                    detail,
                    s.Wealth,
                    s.Inventory);
            }

            if (detail.PRC > 0 && PlayerStateStore.GetWealthAmountLocked(s, (int)AoWealthType.Cole) < detail.PRC)
            {
                return (
                    1,
                    [new PopupInfoData { TYPE = 1, CAP = label, MSG = _store.L("SRV_MSG_NO_COLE", "コールが不足しています。"), BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                    detail,
                    s.Wealth,
                    s.Inventory);
            }

            if (detail.PRC > 0)
            {
                PlayerStateStore.TrySpendWealthLocked(s, (int)AoWealthType.Cole, detail.PRC);
            }
            if (kind == AoStorageKind.Rucksack)
            {
                s.RuckExpandCount = detail.CNT + 1;
            }
            else
            {
                s.ContainerExpandCount = detail.CNT + 1;
            }

            _store.SyncInventoryCounts(s.Inventory, s);
            var updatedDetail = BuildStorageExpandDetailLocked(s, kind);
            _store.SaveLocked(acc.Id, s);
            return (0, null, updatedDetail, s.Wealth, s.Inventory);
        }
    }

    public UnlockGateListData StampGate(PlayerAccount acc, int gateId)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var list = (s.Gates.LIST ?? []).ToList();
            if (gateId > 0 && !list.Any(g => g.DF == gateId))
            {
                var gateName = _master.GetGateNameLookup().TryGetValue(gateId, out var nm) && !string.IsNullOrEmpty(nm)
                    ? nm
                    : _store.LF("SRV_GATE_FMT", "ゲート {0}", gateId);
                list.Add(new UnlockGateData { DF = gateId, NA = gateName });
                s.Gates.LIST = [.. list];
                _store.SaveLocked(acc.Id, s);
            }
            return _store.BuildLocalizedGates(s.Gates);
        }
    }

    public InventoryListData HoldInventoryItem(PlayerAccount acc, long itemId, bool hold)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var item = PlayerStateStore.FindItemById(s, itemId);
            if (item is not null)
            {
                item.HLD = hold ? 1 : 0;
                _store.SaveLocked(acc.Id, s);
            }
            return s.Inventory;
        }
    }

    public InventoryListData MoveInventoryItems(PlayerAccount acc, long[] itemIds, bool toRucksack)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                s.Inventory.CON ??= [];
                s.Inventory.RCK ??= [];
                var set = itemIds.ToHashSet();
                var src = toRucksack ? s.Inventory.CON : s.Inventory.RCK;
                var dst = toRucksack ? s.Inventory.RCK : s.Inventory.CON;
                var moving = src.Where(x => set.Contains(x.ID) && x.EC == 0).ToList();
                foreach (var it in moving)
                {
                    src.Remove(it);
                    it.PLC = toRucksack ? 2 : 1;
                    dst.Add(it);
                }
                _store.SyncInventoryCounts(s.Inventory, s);
                _store.SaveLocked(acc.Id, s);
            }
            return s.Inventory;
        }
    }

    public (InventoryListData Inv, WealthListData Wealth) DisposeInventoryItems(PlayerAccount acc, long[] itemIds)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                var itemMasters = _master.GetItemMasterLookup().ByDf;
                var mult = _store.Config.Global.RestoreEtherMultiplier > 0 ? _store.Config.Global.RestoreEtherMultiplier : 1.0;
                var removedItems = new List<InventoryInfoData>();

                if (s.Inventory.RCK is not null)
                {
                    removedItems.AddRange(s.Inventory.RCK.Where(x => set.Contains(x.ID) && x.HLD == 0 && x.EC == 0));
                    s.Inventory.RCK.RemoveAll(x => set.Contains(x.ID) && x.HLD == 0 && x.EC == 0);
                }
                if (s.Inventory.CON is not null)
                {
                    removedItems.AddRange(s.Inventory.CON.Where(x => set.Contains(x.ID) && x.HLD == 0 && x.EC == 0));
                    s.Inventory.CON.RemoveAll(x => set.Contains(x.ID) && x.HLD == 0 && x.EC == 0);
                }

                var totalEther = 0;
                foreach (var target in removedItems)
                {
                    itemMasters.TryGetValue(target.DF, out var master);
                    var baseMn = master is { RstMn: > 0 } ? master.RstMn : 10;
                    totalEther += Math.Max(1, (int)Math.Round(baseMn * mult));
                }

                if (totalEther > 0) PlayerStateStore.AddWealthLocked(s, (int)AoWealthType.Ether, totalEther);
                _store.SyncInventoryCounts(s.Inventory, s);
                _store.SaveLocked(acc.Id, s);
            }
            return (s.Inventory, s.Wealth);
        }
    }
}
