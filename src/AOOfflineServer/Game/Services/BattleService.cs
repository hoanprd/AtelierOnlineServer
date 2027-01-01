using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class BattleService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly WorldRuleService _worldRule;
    private readonly FieldService _field;
    private readonly DungeonAndVillageService _dungeon;
    private readonly QuestService _quest;
    private readonly RecipeService _recipe;
    private readonly RankingService _ranking;
    private readonly EquipmentService _equipment;
    private readonly DailyMissionService _dailyMission;
    private readonly DegreeService _degree;

    public BattleService(PlayerStateStore store, IMasterDataRepository master, WorldRuleService worldRule, FieldService field, DungeonAndVillageService dungeon, QuestService quest, RecipeService recipe, RankingService ranking, EquipmentService equipment, DailyMissionService dailyMission, DegreeService degree)
    {
        _store = store;
        _master = master;
        _worldRule = worldRule;
        _field = field;
        _dungeon = dungeon;
        _quest = quest;
        _recipe = recipe;
        _ranking = ranking;
        _equipment = equipment;
        _dailyMission = dailyMission;
        _degree = degree;
    }

    internal BattlePlayerInfoData ToBattlePlayer(PlayerGameState s, int formationNo, int ia, PartyMemberData mmb)
    {
        EquipSlotData ConvertEquip(EquipDataModel? e) => new()
        {
            HD = e?.HD ?? 0,
            WR = e?.WR ?? 0,
            WL = e?.WL ?? 0,
            BD = e?.BD ?? 0,
            AC = e?.AC?.Select(a => new EquipAccessorySlotData { NO = a.NO, ID = a.ID }).ToList() ?? [],
            HD_V = e?.HD_V ?? 0,
            SD_V = e?.SD_V ?? 0
        };

        var cdv = new int[9];
        if (mmb.CD_V is { Length: > 0 })
        {
            Array.Copy(mmb.CD_V, cdv, Math.Min(9, mmb.CD_V.Length));
        }
        var subs = s.SubEquips.TryGetValue(mmb.DF, out var list)
            ? list.Where(x => x.ID > 0).OrderBy(x => x.NO).Select(x => new SubEquipData { NO = x.NO, ID = x.ID }).ToList()
            : [];

        return new BattlePlayerInfoData
        {
            DF = mmb.DF,
            ICON = mmb.ICON,
            EQU = ConvertEquip(mmb.EQU),
            SUB = subs,
            ELM =
            [
                new ElementInfoData { DF = 1, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 2, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 3, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 4, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 5, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 6, ATK = 10, DEF = 10 }
            ],
            MK = mmb.MK,
            STT = new CharaStatusData
            {
                LV = mmb.LV,
                EXP = mmb.EXP,
                GRD = mmb.GRD,
                FDM = mmb.FDM,
                LVCAP = mmb.LVCAP,
                SEL = _store.GetSubSlotLimit(mmb.GRD)
            },
            CD_EQU = ConvertEquip(mmb.CD_EQU),
            CD_V = cdv,
            BAL = mmb.BAL ?? [],
            NO = formationNo,
            IA = ia
        };
    }

    internal (int Df, int Weight, bool Rare)[] GetEnemyDropPool(int enemyDf, int areaId)
    {
        var areaSpecific = _store.Config.EnemyDropPools
            .Where(r => r.EnemyDf == enemyDf && r.AreaId == areaId)
            .ToArray();
        if (areaSpecific.Length > 0)
        {
            return areaSpecific.Select(r => (r.ItemDf, r.Weight, r.IsRare)).ToArray();
        }

        var globalSpecific = _store.Config.EnemyDropPools
            .Where(r => r.EnemyDf == enemyDf && r.AreaId == 0)
            .ToArray();
        if (globalSpecific.Length > 0)
        {
            return globalSpecific.Select(r => (r.ItemDf, r.Weight, r.IsRare)).ToArray();
        }

        var (_, byKc, byKind, byDf) = _master.GetEnemyLookup();
        byDf.TryGetValue(enemyDf, out var em);

        int baseDf = 0;
        if (em is not null)
        {
            if (em.Kind > 0 && em.Category > 0 && byKc.TryGetValue((em.Kind, em.Category), out var kcDf))
            {
                baseDf = kcDf;
            }
            else if (em.Kind > 0 && byKind.TryGetValue(em.Kind, out var kDf))
            {
                baseDf = kDf;
            }
        }

        if (baseDf > 0 && baseDf != enemyDf)
        {
            var baseAreaSpecific = _store.Config.EnemyDropPools
                .Where(r => r.EnemyDf == baseDf && r.AreaId == areaId)
                .ToArray();
            if (baseAreaSpecific.Length > 0)
            {
                return baseAreaSpecific.Select(r => (r.ItemDf, r.Weight, r.IsRare)).ToArray();
            }

            var baseGlobalSpecific = _store.Config.EnemyDropPools
                .Where(r => r.EnemyDf == baseDf && r.AreaId == 0)
                .ToArray();
            if (baseGlobalSpecific.Length > 0)
            {
                return baseGlobalSpecific.Select(r => (r.ItemDf, r.Weight, r.IsRare)).ToArray();
            }
        }

        (int Df, int Weight, bool Rare)[]? ParseDescPool(EnemyMasterData? src)
        {
            if (src is null || string.IsNullOrEmpty(src.Desc)) return null;
            var matched = new List<(int Df, int Weight, bool Rare)>();
            var desc = src.Desc;
            var nameToDf = _master.GetItemMasterLookup().NameToDf;
            var pos = 0;
            while (pos < desc.Length)
            {
                var open = desc.IndexOf('「', pos);
                if (open < 0) break;
                var close = desc.IndexOf('」', open + 1);
                if (close < 0) break;
                var itemName = desc[(open + 1)..close];
                if (nameToDf.TryGetValue(itemName, out var foundDf))
                {
                    matched.Add((foundDf, 50, matched.Count > 0));
                }
                pos = close + 1;
            }
            return matched.Count > 0 ? [.. matched] : null;
        }

        var descMatched = ParseDescPool(em) ?? (baseDf > 0 && byDf.TryGetValue(baseDf, out var baseEm) ? ParseDescPool(baseEm) : null);
        if (descMatched is { Length: > 0 }) return descMatched;

        var areaDrops = _master.GetAreaDrops(areaId);
        if (areaDrops.Length > 0)
        {
            return areaDrops.Select((df, i) => (df, 20, i == areaDrops.Length - 1)).ToArray();
        }
        return _store.Config.Global.DefaultFallbackBattleDropPool.Select((p, i) => (p.ItemDf, p.Weight, i == _store.Config.Global.DefaultFallbackBattleDropPool.Length - 1)).ToArray();
    }

    internal int PickEnemyChestItemDf(int enemyDf, int areaId, int dropTier)
    {
        var pool = GetEnemyDropPool(enemyDf, areaId);
        if (dropTier == 3)
        {
            var rarePool = pool.Where(x => x.Rare).ToArray();
            if (rarePool.Length > 0) pool = rarePool;
        }
        var total = pool.Sum(x => Math.Max(1, x.Weight));
        var roll = Random.Shared.Next(total);
        var acc = 0;
        foreach (var p in pool)
        {
            acc += Math.Max(1, p.Weight);
            if (roll < acc) return p.Df;
        }
        return pool[0].Df;
    }

    internal CharaSpecData BuildEnemySpec(int enemyDf, int lv)
    {
        var scale = Math.Max(1, lv);
        if (_master.GetEnemyLookup().ByDf.TryGetValue(enemyDf, out var master))
        {
            int Stat(string key, int fallback) =>
                master.Spec.TryGetValue(key, out var curve) ? curve.Eval(scale) : fallback;

            return new CharaSpecData
            {
                HP = Math.Max(1, Stat("HP", 65)),
                EXP = Math.Max(1, Stat("EXP", 1)),
                SATK = Stat("SATK", 150),
                SDEF = Stat("SDEF", 140),
                MATK = Stat("MATK", 0),
                MDEF = Stat("MDEF", 140),
                SPD = Math.Max(1, Stat("SPD", 13)),
                SDA = Stat("SDA", 100),
                LDA = Stat("LDA", 100),
                QTH = Stat("QTH", 10),
                DDG = Stat("DDG", 0),
                SADD = Stat("SADD", 100),
                ELM = new ElementPowerData
                {
                    FIRE = master.Fire,
                    WATER = master.Water,
                    WIND = master.Wind,
                    EARTH = master.Earth,
                    LIGHT = master.Light,
                    DARK = master.Dark
                }
            };
        }

        var isWolf = enemyDf is >= 300 and < 400;
        var baseHp = isWolf ? 90 : 65;
        return new CharaSpecData
        {
            HP = baseHp + (scale - 1) * 12,
            EXP = 1 + (scale - 1),
            SATK = (isWolf ? 160 : 150) + (scale - 1) * 20,
            SDEF = 140 + (scale - 1) * 20,
            MATK = 0,
            MDEF = 140 + (scale - 1) * 20,
            SPD = (isWolf ? 15 : 13) + (scale - 1) * 5,
            SDA = 100,
            LDA = 100,
            QTH = 10,
            DDG = 0,
            SADD = 100,
            ELM = new ElementPowerData { FIRE = 10, WATER = 10, WIND = 10, EARTH = 10, LIGHT = 10, DARK = 10 }
        };
    }

    internal static int[] GetSpotTimeMask12(EnemySpotData spot) =>
    [
        spot.OC_00, spot.OC_02, spot.OC_04, spot.OC_06, spot.OC_08, spot.OC_10,
        spot.OC_12, spot.OC_14, spot.OC_16, spot.OC_18, spot.OC_20, spot.OC_22
    ];

    internal bool IsCompanionTimeCompatible(int areaId, int spotNo, int leadDf, EnemySpotData? leadSpot, int companionDf)
    {
        var leadMask = leadSpot is not null
            ? GetSpotTimeMask12(leadSpot)
            : _worldRule.ResolveTimeMaskArray(areaId, spotNo, leadDf, string.Empty);
        var compMask = _worldRule.ResolveTimeMaskArray(areaId, spotNo, companionDf, string.Empty);
        var len = Math.Min(leadMask.Length, compMask.Length);
        for (var i = 0; i < len; i++)
        {
            // Never mix a companion restricted to narrower hours into a spot active at times the companion cannot spawn.
            if (leadMask[i] == 1 && compMask[i] == 0)
            {
                return false;
            }
        }
        return true;
    }

    internal int RollCompanionEnemyDf(int leadDf, int areaId, int spotNo, EnemySpotData? leadSpot)
    {
        var mixChance = _store.Config.Global.CompanionMixChance;
        if (mixChance > 0 && Random.Shared.Next(100) < mixChance)
        {
            var mixPool = _store.Config.FieldEnemyZones
                .Where(z => z.AreaId == areaId && !z.Disabled && z.EnemyDf == leadDf && z.CompanionMixDfs.Length > 0)
                .SelectMany(z => z.CompanionMixDfs)
                .Distinct()
                .Where(df => IsCompanionTimeCompatible(areaId, spotNo, leadDf, leadSpot, df))
                .ToArray();
            if (mixPool.Length > 0)
            {
                return mixPool[Random.Shared.Next(mixPool.Length)];
            }
        }
        return leadDf;
    }

    internal int RollDungeonCompanionEnemyDf(int leadDf, int dungeonId, int floorNo, FieldDataPayload? dgnField)
    {
        var mixChance = _store.Config.Global.CompanionMixChance;
        if (mixChance <= 0 || Random.Shared.Next(100) >= mixChance)
        {
            return leadDf;
        }

        var lookup = _master.GetEnemyLookup().ByDf;
        bool IsEligibleNormal(int df) =>
            df > 0 && df < 100_000_000
            && !_store.Config.Global.ForceSoloEnemyDfs.Contains(df)
            && (!lookup.TryGetValue(df, out var em) || (!em.IsBoss && em.Size < 2));

        int[] candidates = [];
        if (_store.Config.Dungeons.TryGetValue(dungeonId, out var dCfg)
            && dCfg.Kind == AoDungeonKind.FieldDungeon
            && dgnField?.ENS is { Length: > 0 })
        {
            candidates = dgnField.ENS
                .Select(e => e.DF)
                .Where(IsEligibleNormal)
                .Distinct()
                .ToArray();
        }

        if (candidates.Length == 0)
        {
            var floorRule = _store.Config.DungeonFloorRules.FirstOrDefault(r =>
                r.DungeonId == dungeonId && floorNo >= r.FloorMin && floorNo <= r.FloorMax);
            var rawPool = floorRule?.NormalEnemyDfs is { Length: > 0 }
                ? floorRule.NormalEnemyDfs
                : (dCfg?.EnemyPoolDfs ?? []);
            candidates = rawPool
                .Where(IsEligibleNormal)
                .Distinct()
                .ToArray();
        }

        var others = candidates.Where(df => df != leadDf).ToArray();
        if (others.Length > 0)
        {
            return others[Random.Shared.Next(others.Length)];
        }
        return leadDf;
    }

    internal int RollChestTier(int areaId, int enemyDf, EnemyMasterData? master)
    {
        if (areaId == 99) return 1;
        var forceRare = _store.Config.EnemyDropPools.Any(r => r.EnemyDf == enemyDf && r.ForceRareChest);
        if (!forceRare && master is not null && master.Kind > 0 && master.Category > 0)
        {
            if (_master.GetEnemyLookup().ByKindCat.TryGetValue((master.Kind, master.Category), out var baseDf)
                && _store.Config.Global.ForceSoloEnemyDfs.Contains(baseDf))
            {
                forceRare = _store.Config.EnemyDropPools.Any(r => r.EnemyDf == baseDf && r.ForceRareChest);
            }
        }
        if (forceRare) return 3;
        var g = _store.Config.Global;
        var r = Random.Shared.Next(100);
        if (r < g.ChestTierRareRate) return 3;
        if (r < g.ChestTierRareRate + g.ChestTierWoodRate) return 1;
        return 0;
    }

    public BattleStartData StartBattle(PlayerAccount acc, int battleSpotNo, bool isDungeon = false)
    {
        var areaId = _store.PlayerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var snap = _store.Config;
            var s = _store.GetOrLoadLocked(acc);
            EnemySpotData? spot = null;
            var activeDungeonId = 0;
            var activeDungeonFloor = 0;
            FieldDataPayload? activeDungeonField = null;
            if (isDungeon && _store.ActiveDungeon.TryGetValue(acc.Id, out var dun)
                && _store.DungeonFloorCache.TryGetValue((acc.Id, dun.DungeonId, dun.FloorNo), out var dgnField))
            {
                activeDungeonId = dun.DungeonId;
                activeDungeonFloor = dun.FloorNo;
                activeDungeonField = dgnField;
                spot = dgnField.ENS.FirstOrDefault(e => e.NO == battleSpotNo);
                if (_master.GetDungeonMasterLookup().TryGetValue(dun.DungeonId, out var dm))
                {
                    areaId = dm.ReturnArea;
                }
            }
            else
            {
                var field = _field.BuildFieldData(areaId, acc.Id);
                spot = field.ENS.FirstOrDefault(e => e.NO == battleSpotNo);
            }
            var leadDf = spot?.DF > 0 ? spot.DF : (battleSpotNo == 102 ? 301 : 3101);
            var leadLv = spot?.LV > 0 ? spot.LV : 1;
            var mmbs = s.Party.MMB ?? [];
            var frmList = s.Party.FRM ?? [];
            var heroLv = mmbs.FirstOrDefault(m => m.DF == 1)?.LV ?? 1;
            var starterPuniQuestActive = s.Quests.Any(q => q.DF == _store.Config.Global.StarterPuniQuestDf && q.STT == 3);
            _master.GetEnemyLookup().ByDf.TryGetValue(leadDf, out var leadMaster);

            var questSpawn = _worldRule.ResolveQuestEnemySpawn(areaId, battleSpotNo, leadDf, activeDungeonId);
            var zone = !isDungeon ? _worldRule.FindMatchingEnemyZone(areaId, battleSpotNo, leadDf) : null;
            var forceSolo = areaId is 99 or 90
                || (questSpawn is { WaveCount: <= 1 })
                || (questSpawn is null && leadMaster is not null && (leadMaster.IsBoss || leadMaster.Size >= 2))
                || _store.Config.Global.ForceSoloEnemyDfs.Contains(leadDf)
                || (zone is not null && zone.ForceSolo)
                || (areaId == 1 && battleSpotNo == 12001 && (heroLv <= 1 || starterPuniQuestActive));

            int waveCount;
            if (questSpawn is { WaveCount: > 1 })
            {
                waveCount = questSpawn.WaveCount;
            }
            else if (forceSolo)
            {
                waveCount = 1;
            }
            else if (zone is not null && zone.WaveWeights.Length > 0)
            {
                waveCount = PlayerStateStore.PickWeightedId(zone.WaveWeights, fallback: 1);
            }
            else
            {
                waveCount = PlayerStateStore.PickWeightedId([(1, 25), (2, 45), (3, 30)], fallback: 1);
            }

            var waveEnemies = new List<ActiveBattleEnemy>(waveCount);
            for (var i = 0; i < waveCount; i++)
            {
                var eDf = i == 0
                    ? leadDf
                    : (isDungeon && activeDungeonId > 0
                        ? RollDungeonCompanionEnemyDf(leadDf, activeDungeonId, activeDungeonFloor, activeDungeonField)
                        : RollCompanionEnemyDf(leadDf, areaId, battleSpotNo, spot));
                var eLv = i == 0 ? leadLv : Math.Clamp(leadLv + Random.Shared.Next(-1, 1), 1, 99);
                _master.GetEnemyLookup().ByDf.TryGetValue(eDf, out var eMaster);
                var dr = RollChestTier(areaId, eDf, eMaster);
                waveEnemies.Add(new ActiveBattleEnemy(i + 1, eDf, eLv, dr));
            }
            if (waveEnemies.Count > 0 && waveEnemies.All(x => x.DropTier == 0))
            {
                var pick = Random.Shared.Next(waveEnemies.Count);
                var chosen = waveEnemies[pick];
                waveEnemies[pick] = chosen with { DropTier = 1 };
            }

            var dCfgFloor = isDungeon && _store.ActiveDungeon.TryGetValue(acc.Id, out var dunSpot)
                ? _store.Config.Dungeons.GetValueOrDefault(dunSpot.DungeonId)
                : null;
            var spotMetaArea = isDungeon && _store.ActiveDungeon.TryGetValue(acc.Id, out var dmKey)
                && _store.Config.DungeonFloorRules.FirstOrDefault(r => r.DungeonId == dmKey.DungeonId && dmKey.FloorNo >= r.FloorMin && dmKey.FloorNo <= r.FloorMax) is { GatherAreaId: > 0 } dRule
                    ? dRule.GatherAreaId
                    : (dCfgFloor?.ReturnArea ?? areaId);
            _store.ActiveBattleSessions[acc.Id] = new ActiveBattleSession(battleSpotNo, spotMetaArea, isDungeon, waveEnemies);

            var pt = new List<BattlePlayerInfoData>();
            foreach (var f in frmList.OrderBy(x => x.NO))
            {
                var m = mmbs.FirstOrDefault(c => c.DF == f.DF);
                if (m is not null)
                {
                    pt.Add(ToBattlePlayer(s, f.NO, f.IA, m));
                }
            }

            var ptItems = (s.Party.ITM?.MANU?.LIST ?? [])
                .Select(i => new ManualItemInfoData { NO = i.NO, DF = i.DF })
                .ToArray();
            var ptAi = (s.Party.ITM?.AUTO ?? [])
                .Select(i => new AIItemInfoData { DF = i.DF })
                .ToArray();

            return new BattleStartData
            {
                ENM = waveEnemies.Select(e => new BattleEnemyInfoData
                {
                    NO = e.No,
                    DF = e.EnemyDf,
                    LV = e.Level,
                    DR = e.DropTier,
                    SPEC = BuildEnemySpec(e.EnemyDf, e.Level)
                }).ToArray(),
                PT = [.. pt],
                PT_ITEM = ptItems,
                PT_AI = ptAi
            };
        }
    }

    public BattleJoinData BuildBattleJoin(PlayerAccount acc, int battleSpotNo)
    {
        var start = StartBattle(acc, battleSpotNo);
        return new BattleJoinData
        {
            ENM = start.ENM,
            PT = start.PT,
            PT_HOST = start.PT,
            PT_ITEM = start.PT_ITEM,
            PT_AI = start.PT_AI
        };
    }

    internal int RollEnemyDropTrait(int areaId, int enemyLv, int dropDf, int dropTier, bool hasPowder)
    {
        var g = _store.Config.Global;
        var areaLevel = _master.GetAreaLevel(areaId);
        var ruleKey = dropTier == 3 ? "Enemy_TraitLv_Gold" : "Enemy_TraitLv_Wood";
        var rule = _store.Config.DropQualityRules.FirstOrDefault(r => r.RuleKey.Equals(ruleKey, StringComparison.OrdinalIgnoreCase));
        var traitChance = dropTier == 3
            ? (hasPowder ? g.EnemyGoldChestTraitChancePowder : (rule?.TraitChance ?? g.EnemyGoldChestTraitChance))
            : (hasPowder ? g.EnemyWoodChestTraitChancePowder : (rule?.TraitChance ?? g.EnemyWoodChestTraitChance));
        if (Random.Shared.Next(100) >= traitChance) return 0;

        var enemyFamilies = _store.Config.ItemTraitPools
            .Where(r => r.Scope == AoTraitScope.Enemy
                && areaLevel >= r.AreaLvMin && areaLevel <= r.AreaLvMax
                && (r.ItemDf == 0 || r.ItemDf == dropDf))
            .Select(r => (r.TraitFamily, r.Weight))
            .ToArray();

        var family = PlayerStateStore.PickWeightedId(
            enemyFamilies.Length > 0 ? enemyFamilies : [(1001, 20), (1002, 20), (1015, 10)],
            fallback: 1001);
        var baseLv = _worldRule.RollTraitLevelFromRule(ruleKey, traitChance, fallbackLv: 1);
        var lvBonus = Math.Clamp((Math.Max(enemyLv, areaLevel) - 1) / 10, 0, 5);
        return _master.ResolveTraitId(family, baseLv + lvBonus);
    }

    public (BattleFinishData Data, InventoryListData InvAdd, InventoryListData? Inv, PartyInfoData Party, QuestSummaryData? QuestDelta, WealthListData Wealth, AlchemyUserInfoData? Alc)
        FinishBattle(PlayerAccount acc, BattleFinishRequest? req)
    {
        var hasSession = _store.ActiveBattleSessions.TryRemove(acc.Id, out var session);
        var spotNo = hasSession ? session!.SpotNo : (req?.BT ?? 0);
        var areaId = hasSession ? session!.AreaId : (_store.PlayerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99);
        var waveEnemies = hasSession && session!.Enemies.Count > 0
            ? session.Enemies
            : [new ActiveBattleEnemy(1, spotNo == 102 ? 301 : 3101, 1, 1)];

        var isExplicitEmptyKill = req?.KD is not null && req.KD.Length == 0;
        var kdNos = req?.KD is { Length: > 0 }
            ? req.KD.Select(k => (int)k.NO).ToHashSet()
            : [];
        var killedEnemies = isExplicitEmptyKill
            ? []
            : (kdNos.Count > 0
                ? waveEnemies.Where(e => kdNos.Contains(e.No)).ToList()
                : waveEnemies);
        if (!isExplicitEmptyKill && killedEnemies.Count == 0) killedEnemies = waveEnemies;

        lock (_store.GetPlayerLock(acc.Id))
        {
            var snap = _store.Config;
            var g = snap.Global;
            var s = _store.GetOrLoadLocked(acc);
            var recipesBefore = s.Recipes.Count;
            if (req?.US is { Length: > 0 })
            {
                var usedIds = req.US.Select(u => u.ID).ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => usedIds.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => usedIds.Contains(i.ID));
            }

            if (!(hasSession && session!.IsDungeon) && spotNo > 0)
            {
                var fs = _store.FieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
                fs.KilledEnemies.Add(spotNo);
            }

            if (killedEnemies.Count > 0)
            {
                s.Stats.BattleWinCount++;
                s.Stats.TotalKillCount += killedEnemies.Count;
                _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.EnemyKill, killedEnemies.Count);
                _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.BattleWin, 1);
                var battleSkillCount = Math.Max(0, req?.SKL_ACT_CNT ?? 0)
                    + Math.Max(0, req?.SKL_L_CNT ?? 0)
                    + Math.Max(0, req?.BA_USG_CNT ?? 0)
                    + (req?.USSKL?.Count ?? 0);
                if (battleSkillCount > 0)
                {
                    _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.BattleSkillUseWin, battleSkillCount);
                }
            }

            var hasPowder = _store.FairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;
            s.Inventory.RCK ??= [];

            var addedItems = new List<InventoryInfoData>();
            var questRewardAdded = new List<InventoryInfoData>();
            var dropRefs = new List<DropItemInfoData>();
            var regularChestDrops = new List<(ActiveBattleEnemy Killed, InventoryInfoData Item)>();
            var enemyEtherByNo = new Dictionary<int, int>();
            var changedQuests = new List<QuestDetailData>();
            var isBossBattle = false;
            var gainedExp = 0;
            var gainedEther = 0;

            foreach (var killed in killedEnemies)
            {
                var hasEnemyMaster = _master.GetEnemyLookup().ByDf.TryGetValue(killed.EnemyDf, out var em);
                if (hasEnemyMaster && em is not null && em.IsBoss)
                {
                    isBossBattle = true;
                }
                var eKind = hasEnemyMaster && em is not null && em.Kind > 0 ? em.Kind : killed.EnemyDf / 100;
                if (eKind > 0)
                {
                    s.Stats.KillsByEnemyKind[eKind] = s.Stats.KillsByEnemyKind.GetValueOrDefault(eKind, 0) + 1;
                }
                if (killed.EnemyDf > 0)
                {
                    s.Stats.KillsByEnemyDf ??= [];
                    s.Stats.KillsByEnemyDf[killed.EnemyDf] = s.Stats.KillsByEnemyDf.GetValueOrDefault(killed.EnemyDf, 0) + 1;
                }
                var perExp = hasEnemyMaster && em is not null && em.Spec.TryGetValue("EXP", out var expCurve)
                    ? Math.Max(1, expCurve.Eval(killed.Level))
                    : Math.Max(1, killed.Level);
                var perEther = Math.Max(g.BattleEtherBase, g.BattleEtherBase + killed.Level * g.BattleEtherPerLv);
                enemyEtherByNo[killed.No] = perEther;
                gainedExp += perExp;
                gainedEther += perEther;

                var qDrop = snap.QuestEnemySpawns.FirstOrDefault(r =>
                    r.EnemyDf == killed.EnemyDf
                    && r.GuaranteedDropItemDf > 0
                    && r.GuaranteedDropCount > 0
                    && (r.QuestDf <= 0 || s.Quests.Any(q => q.DF == r.QuestDf && q.STT == (int)AoQuestState.Ordering)));
                if (qDrop is not null)
                {
                    for (var c = 0; c < qDrop.GuaranteedDropCount; c++)
                    {
                        var dropItem = _store.CreateInventoryItem(++s.NextItemId, qDrop.GuaranteedDropItemDf, _store.GetItemCategory(qDrop.GuaranteedDropItemDf), qty: Math.Max(1, qDrop.GuaranteedDropQty), plc: 2);
                        s.Inventory.RCK.Add(dropItem);
                        addedItems.Add(dropItem);
                        dropRefs.Add(new DropItemInfoData { NO = killed.No, ID = dropItem.ID });
                        _field.TryAdvanceGatherQuestLocked(acc, s, qDrop.GuaranteedDropItemDf, changedQuests, questRewardAdded);
                    }
                }
                else if (killed.DropTier > 0)
                {
                    var dropDf = PickEnemyChestItemDf(killed.EnemyDf, areaId, killed.DropTier);
                    int qty;
                    if (killed.DropTier == 3)
                    {
                        var (baseQty, _) = _worldRule.RollByQualityRule("Enemy_GoldChest", 45, 75);
                        qty = Math.Clamp(baseQty + (hasPowder ? g.EnemyGoldChestPowderBonus : 0), 45, 95);
                    }
                    else
                    {
                        var (baseQty, _) = _worldRule.RollByQualityRule("Enemy_WoodChest", 15, 38);
                        qty = Math.Clamp(baseQty + (hasPowder ? g.EnemyWoodChestPowderBonus : 0), 10, 75);
                    }

                    var trt = RollEnemyDropTrait(areaId, killed.Level, dropDf, killed.DropTier, hasPowder);
                    var dropItem = _store.CreateInventoryItem(++s.NextItemId, dropDf, _store.GetItemCategory(dropDf), qty: qty, plc: 2, trt: trt);
                    s.Inventory.RCK.Add(dropItem);
                    addedItems.Add(dropItem);
                    dropRefs.Add(new DropItemInfoData { NO = killed.No, ID = dropItem.ID });
                    regularChestDrops.Add((killed, dropItem));
                    _field.TryAdvanceGatherQuestLocked(acc, s, dropDf, changedQuests, questRewardAdded);
                }
            }

            var sklEffects = killedEnemies.Count > 0
                ? EvaluateBattleFinishPassivesLocked(
                    acc, s, req, snap,
                    isBossBattle,
                    enemyEtherByNo,
                    regularChestDrops,
                    addedItems,
                    questRewardAdded,
                    dropRefs,
                    changedQuests,
                    ref gainedExp,
                    ref gainedEther)
                : [];

            if (gainedEther > 0)
            {
                PlayerStateStore.AddWealthLocked(s, df: 2, delta: gainedEther);
            }

            if ((!hasSession || session!.IsDungeon) && _store.ActiveDungeon.TryGetValue(acc.Id, out var dun)
                && _store.DungeonFloorCache.TryGetValue((acc.Id, dun.DungeonId, dun.FloorNo), out var dgnField))
            {
                var dspot = dgnField.ENS.FirstOrDefault(e => e.NO == spotNo);
                if (dspot is not null) dspot.KILL = 1;
            }

            var ptResults = new List<BattleResultCharaInfoData>();
            var mmbs = s.Party.MMB ?? [];
            foreach (var f in (s.Party.FRM ?? []).OrderBy(x => x.NO))
            {
                var m = mmbs.FirstOrDefault(c => c.DF == f.DF);
                if (m is null) continue;
                ptResults.Add(_store.ApplyMemberExpLocked(m, f.NO, gainedExp, snap));
            }

            var achieves = new List<BattleFinishAchieveData>();
            var anyPartyChanged = false;
            if (killedEnemies.Count > 0)
            {
                foreach (var q in s.Quests.ToList())
                {
                    if (q.STT != (int)AoQuestState.Ordering) continue;
                    var qChanged = false;
                    if (q.ENM is { Length: > 0 })
                    {
                        foreach (var killed in killedEnemies)
                        {
                            foreach (var cond in q.ENM)
                            {
                                if (cond.NOW >= cond.BDR) continue;
                                if (cond.DF != killed.EnemyDf && cond.DF != 0) continue;
                                cond.NOW = Math.Min(cond.BDR, cond.NOW + 1);
                                qChanged = true;
                            }
                        }
                    }
                    if (q.BTL is { Length: > 0 })
                    {
                        foreach (var cond in q.BTL)
                        {
                            if (cond.NOW >= cond.BDR) continue;
                            cond.NOW = Math.Min(cond.BDR, cond.NOW + 1);
                            qChanged = true;
                        }
                    }

                    if (!qChanged) continue;
                    if (MasterQuestCatalog.AreAllConditionsSatisfied(q))
                    {
                        var completedList = _quest.CompleteQuestLocked(acc, s, q, questRewardAdded, out var qPartyChanged);
                        foreach (var d in completedList)
                        {
                            if (changedQuests.All(x => x.DF != d.DF)) changedQuests.Add(d);
                        }
                        if (qPartyChanged) anyPartyChanged = true;
                        achieves.Add(new BattleFinishAchieveData { NAME = q.NAME });
                    }
                    // OG QuestAcheiveManager treats any QST.LIST entry with STT=3 & STP=2 as newly started
                    // and opens the 受注 popup; partial progress stays persisted in save state only.
                }
            }

            foreach (var reconciled in _quest.ReconcileQuestsAndDegreesLocked(s))
            {
                if (changedQuests.All(x => x.DF != reconciled.DF)) changedQuests.Add(reconciled);
            }

            var mrs = killedEnemies.Count > 0
                ? _ranking.ProcessBattleScoreLocked(s, req?.SCR, areaId, killedEnemies)
                : new BattleFinishMiniRankingScoreData();
            _recipe.UnlockRecipesForObtainedItemsLocked(s, addedItems.Concat(questRewardAdded).Select(i => i.DF));
            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = changedQuests.Count > 0
                ? _store.BuildLocalizedQuestSummary(changedQuests)
                : null;

            var data = new BattleFinishData
            {
                EXP = gainedExp,
                AET = gainedEther,
                DR = [.. dropRefs],
                PT = [.. ptResults],
                ENS_UP = spotNo > 0 ? [new BattleFinishEnemySpotData { NO = spotNo, RP = string.Empty, KILL = 1 }] : [],
                QST = new BattleFinishUpdateQuestData { ACH = [.. achieves] },
                SKL = sklEffects,
                MRS = mrs
            };
            return (data, _store.MakeInvAdd([.. addedItems]), (anyPartyChanged || questRewardAdded.Count > 0) ? s.Inventory : null, _store.BuildLocalizedParty(s.Party), questDelta, s.Wealth, s.Recipes.Count != recipesBefore ? s.Alchemy : null);
        }
    }

    internal List<BattleFinishSkillEffectData> EvaluateBattleFinishPassivesLocked(
        PlayerAccount acc,
        PlayerGameState s,
        BattleFinishRequest? req,
        GameConfigSnapshot snap,
        bool isBossBattle,
        Dictionary<int, int> enemyEtherByNo,
        List<(ActiveBattleEnemy Killed, InventoryInfoData Item)> regularChestDrops,
        List<InventoryInfoData> addedItems,
        List<InventoryInfoData> questRewardAdded,
        List<DropItemInfoData> dropRefs,
        List<QuestDetailData> changedQuests,
        ref int gainedExp,
        ref int gainedEther)
    {
        var result = new List<BattleFinishSkillEffectData>();
        if (req?.USSKL is not { Count: > 0 })
        {
            return result;
        }

        var g = snap.Global;
        var skillLookup = _master.GetSkillMasterLookup();
        var itemMasters = _master.GetItemMasterLookup().ByDf;
        var charaSkills = _master.GetCharaSkillLookup();
        var itemById = EquipmentService.BuildItemLookupLocked(s);
        var activeDfs = (s.Party.FRM ?? []).Select(f => f.DF).ToHashSet();
        var mmbs = s.Party.MMB ?? [];

        // Build authoritative map: charaDf -> (skillDf -> max allowed stack count from EQU + SPC + chara passives)
        var ownedCountsByChara = new Dictionary<int, Dictionary<int, int>>();
        foreach (var mmb in mmbs)
        {
            if (!activeDfs.Contains(mmb.DF)) continue;
            var counts = new Dictionary<int, int>();

            if (mmb.EQU is not null)
            {
                var eqIds = new HashSet<long>();
                if (mmb.EQU.HD > 0) eqIds.Add(mmb.EQU.HD);
                if (mmb.EQU.WR > 0) eqIds.Add(mmb.EQU.WR);
                if (mmb.EQU.WL > 0) eqIds.Add(mmb.EQU.WL);
                if (mmb.EQU.BD > 0) eqIds.Add(mmb.EQU.BD);
                foreach (var ac in mmb.EQU.AC ?? [])
                {
                    if (ac.ID > 0) eqIds.Add(ac.ID);
                }

                foreach (var eqId in eqIds)
                {
                    if (!itemById.TryGetValue(eqId, out var eqItem)) continue;
                    if (eqItem.TRT > 0)
                    {
                        counts[eqItem.TRT] = counts.GetValueOrDefault(eqItem.TRT, 0) + 1;
                    }
                    if (itemMasters.TryGetValue(eqItem.DF, out var master) && master.SpcSkills.Length > 0)
                    {
                        var bestTier = master.SpcSkills
                            .Where(t => t.Thr <= eqItem.QTY)
                            .OrderByDescending(t => t.Thr)
                            .FirstOrDefault();
                        if (bestTier.SkillDfs is { Length: > 0 })
                        {
                            foreach (var sdf in bestTier.SkillDfs)
                            {
                                counts[sdf] = counts.GetValueOrDefault(sdf, 0) + 1;
                            }
                        }
                    }
                }
            }

            if (charaSkills.TryGetValue(mmb.DF, out var cSkills))
            {
                var unlocked = cSkills.Where(cs => mmb.LV >= cs.UnlockLv).Select(cs => cs.SkillDf).ToList();
                var overridden = new HashSet<int>();
                foreach (var sdf in unlocked)
                {
                    if (skillLookup.ById.TryGetValue(sdf, out var meta) && meta.OverrideId > 0)
                    {
                        overridden.Add(meta.OverrideId);
                    }
                }
                foreach (var sdf in unlocked)
                {
                    if (!overridden.Contains(sdf))
                    {
                        counts[sdf] = counts.GetValueOrDefault(sdf, 0) + 1;
                    }
                }
            }

            ownedCountsByChara[mmb.DF] = counts;
        }

        bool TryConsumeOwnedSkill(int charaDf, int skillDf, Dictionary<(int CharaDf, int SkillDf), int> used, bool countLimited)
        {
            if (!ownedCountsByChara.TryGetValue(charaDf, out var owned) || !owned.TryGetValue(skillDf, out var maxCount) || maxCount <= 0)
            {
                return false;
            }
            if (!countLimited) return true;
            var cur = used.GetValueOrDefault((charaDf, skillDf), 0);
            if (cur >= maxCount) return false;
            used[(charaDf, skillDf)] = cur + 1;
            return true;
        }

        // 1) 181 eBATTLE_EXP_UP
        var expUsedCounts = new Dictionary<(int CharaDf, int SkillDf), int>();
        var rawExpRate = 0.0;
        var expEntries = new List<(int CharaDf, int SkillDf)>();
        var seenExpSklKeys = new HashSet<(int CharaDf, int SkillDf)>();
        foreach (var u in req.USSKL)
        {
            if (!skillLookup.ById.TryGetValue(u.SKILLDF, out var sk) || sk.Effect != (int)AoSkillEffectKind.BattleExpUp)
            {
                continue;
            }
            if (!TryConsumeOwnedSkill(u.CHARADF, u.SKILLDF, expUsedCounts, countLimited: true))
            {
                continue;
            }
            rawExpRate += Math.Max(0.0, sk.EffectValue);
            if (seenExpSklKeys.Add((u.CHARADF, u.SKILLDF)))
            {
                expEntries.Add((u.CHARADF, u.SKILLDF));
            }
        }
        if (expEntries.Count > 0)
        {
            var baseExp = gainedExp;
            var totalRate = Math.Min(Math.Max(0.0, g.BattleExpUpMaxBonusRate), rawExpRate);
            var rawBonus = (int)Math.Floor(baseExp * totalRate);
            var expBonus = (baseExp > 0 && totalRate > 0.0)
                ? Math.Max(Math.Max(0, g.BattleExpUpMinBonus), rawBonus)
                : 0;
            gainedExp = baseExp + expBonus;
            foreach (var (charaDf, skillDf) in expEntries)
            {
                result.Add(new BattleFinishSkillEffectData
                {
                    CHARADF = charaDf,
                    SKILLDF = skillDf,
                    EFF = new BattleFinishData { EXP = expBonus }
                });
            }
        }

        // 2) 117 eSTEAL_ETHER (max 1 steal per enemy across battle)
        var stolenEnemyNos = new HashSet<int>();
        var stealDummyUsed = new Dictionary<(int CharaDf, int SkillDf), int>();
        foreach (var u in req.USSKL)
        {
            if (!skillLookup.ById.TryGetValue(u.SKILLDF, out var sk) || sk.Effect != (int)AoSkillEffectKind.StealEther)
            {
                continue;
            }
            if (!TryConsumeOwnedSkill(u.CHARADF, u.SKILLDF, stealDummyUsed, countLimited: false))
            {
                continue;
            }
            var stolenTotal = 0;
            foreach (var eno in u.ENMTGT?.NO ?? [])
            {
                if (!enemyEtherByNo.TryGetValue(eno, out var enemyEth) || !stolenEnemyNos.Add(eno))
                {
                    continue;
                }
                var amt = Math.Max(Math.Max(1, g.StealEtherMinAmount), (int)Math.Floor(enemyEth * Math.Max(0.0, g.StealEtherRate)));
                stolenTotal += amt;
            }
            if (stolenTotal > 0)
            {
                gainedEther += stolenTotal;
                result.Add(new BattleFinishSkillEffectData
                {
                    CHARADF = u.CHARADF,
                    SKILLDF = u.SKILLDF,
                    EFF = new BattleFinishData { AET = stolenTotal }
                });
            }
        }

        // 3) 118 eTREASURE_ADD (non-Boss only, non-stacking; duplicates regularChestDrops -> DR.Length == 2*N for BattleResultInfo.Init)
        if (!isBossBattle && regularChestDrops.Count > 0 && dropRefs.Count == regularChestDrops.Count)
        {
            var treasureDummyUsed = new Dictionary<(int CharaDf, int SkillDf), int>();
            foreach (var u in req.USSKL)
            {
                if (!skillLookup.ById.TryGetValue(u.SKILLDF, out var sk) || sk.Effect != (int)AoSkillEffectKind.TreasureAdd)
                {
                    continue;
                }
                if (!TryConsumeOwnedSkill(u.CHARADF, u.SKILLDF, treasureDummyUsed, countLimited: false))
                {
                    continue;
                }

                s.Inventory.RCK ??= [];
                foreach (var (killed, origItem) in regularChestDrops)
                {
                    var dupItem = _store.CreateInventoryItem(++s.NextItemId, origItem.DF, origItem.CATEG, qty: origItem.QTY, plc: 2, trt: origItem.TRT);
                    s.Inventory.RCK.Add(dupItem);
                    addedItems.Add(dupItem);
                    dropRefs.Add(new DropItemInfoData { NO = killed.No, ID = dupItem.ID });
                    _field.TryAdvanceGatherQuestLocked(acc, s, dupItem.DF, changedQuests, questRewardAdded);
                }

                result.Add(new BattleFinishSkillEffectData
                {
                    CHARADF = u.CHARADF,
                    SKILLDF = u.SKILLDF,
                    EFF = new BattleFinishData()
                });
                break; // Never stack eTREASURE_ADD
            }
        }

        return result;
    }

    public InventoryListData ConsumeBattleItems(PlayerAccount acc, BattleUseItemRequest[]? used)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (used is { Length: > 0 })
            {
                var usedIds = used.Select(u => u.ID).ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => usedIds.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => usedIds.Contains(i.ID));
                _store.SaveLocked(acc.Id, s);
            }
            return s.Inventory;
        }
    }
}
