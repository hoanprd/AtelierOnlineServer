using System.Collections.Concurrent;
using System.Text.Json;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed partial class PlayerStateService
{
    #region Battle

    private static BattlePlayerInfoData ToBattlePlayer(PlayerGameState s, int formationNo, int ia, PartyMemberData mmb)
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
                SEL = GetSubSlotLimit(mmb.GRD)
            },
            CD_EQU = ConvertEquip(mmb.CD_EQU),
            CD_V = cdv,
            BAL = mmb.BAL ?? [],
            NO = formationNo,
            IA = ia
        };
    }

    private static (int Df, int Weight, bool Rare)[] GetEnemyDropPool(int enemyDf, int areaId)
    {
        switch (enemyDf)
        {
            case 3101: // ぷにぷに
                return [(10060001, 70, false), (10060002, 30, true)];
            case 3102: // 赤ぷに
                return [(10060005, 70, false), (10060002, 30, true)];
            case 3112: // ぷにぷに？ (Golden Rare)
                return [(10330002, 100, true)];
            case 301: // ウォルフ
                return [(10190001, 50, false), (10250005, 35, false), (10190004, 15, true)];
            case 401: // グレイウーズ
                return [(10370007, 60, false), (10290001, 40, false)];
            case 201: // ゴブリン
                return [(10370007, 65, false), (10050003, 35, true)];
        }

        // Fallback: parse JP 「item」 references in enemy.json strDesc against item.json
        if (EnemyLookup.Value.ByDf.TryGetValue(enemyDf, out var em) && !string.IsNullOrEmpty(em.Desc))
        {
            var matched = new List<(int Df, int Weight, bool Rare)>();
            var desc = em.Desc;
            var nameToDf = ItemMasterLookup.Value.NameToDf;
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
            if (matched.Count > 0) return [.. matched];
        }

        if (AreaDropsLookup.Value.TryGetValue(areaId, out var areaDrops) && areaDrops.Length > 0)
        {
            return areaDrops.Select((df, i) => (df, 20, i == areaDrops.Length - 1)).ToArray();
        }
        return [(10060001, 70, false), (10060002, 30, true)];
    }

    private static int PickEnemyChestItemDf(int enemyDf, int areaId, int dropTier)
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

    private static CharaSpecData BuildEnemySpec(int enemyDf, int lv)
    {
        var scale = Math.Max(1, lv);
        if (EnemyLookup.Value.ByDf.TryGetValue(enemyDf, out var master))
        {
            int Stat(string key, int fallback) =>
                master.Spec.TryGetValue(key, out var curve) ? curve.Eval(scale) : fallback;

            return new CharaSpecData
            {
                HP = Math.Max(10, Stat("HP", 65)),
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

    private static int RollCompanionEnemyDf(int leadDf, int areaId)
    {
        if (areaId == 1 && Random.Shared.Next(100) < 30)
        {
            return leadDf switch
            {
                3101 => 401,  // Daytime meadow can mix Grey Ooze
                401 => 3101,
                301 => 3101,  // Night Wolf can mix 24h Puni
                201 => 3101,
                _ => leadDf
            };
        }
        return leadDf;
    }

    private static int RollChestTier(int areaId, int enemyDf, EnemyMasterData? master)
    {
        if (areaId == 99) return 1;
        if (enemyDf == 3112 || (master is not null && master.IsBoss)) return 3;
        var r = Random.Shared.Next(100);
        if (r < 12) return 3; // Rare Gold Chest (binary checks DR == 3.0)
        if (r < 75) return 1; // Normal Wood Chest
        return 0;             // No Chest
    }

    public BattleStartData StartBattle(PlayerAccount acc, int battleSpotNo, bool isDungeon = false)
    {
        var areaId = _playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99;
        EnemySpotData? spot = null;
        if (isDungeon && _activeDungeon.TryGetValue(acc.Id, out var dun)
            && _dungeonFloorCache.TryGetValue((acc.Id, dun.DungeonId, dun.FloorNo), out var dgnField))
        {
            spot = dgnField.ENS.FirstOrDefault(e => e.NO == battleSpotNo);
            if (DungeonMasterLookup.Value.TryGetValue(dun.DungeonId, out var dm))
            {
                areaId = dm.ReturnArea;
            }
        }
        else
        {
            var field = BuildFieldData(areaId);
            spot = field.ENS.FirstOrDefault(e => e.NO == battleSpotNo);
        }
        var leadDf = spot?.DF > 0 ? spot.DF : (battleSpotNo == 102 ? 301 : 3101);
        var leadLv = spot?.LV > 0 ? spot.LV : 1;

        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var mmbs = s.Party.MMB ?? [];
            var frmList = s.Party.FRM ?? [];
            var heroLv = mmbs.FirstOrDefault(m => m.DF == 1)?.LV ?? 1;
            var starterPuniQuestActive = s.Quests.Any(q => q.DF == 300001003 && q.STT == 3);
            EnemyLookup.Value.ByDf.TryGetValue(leadDf, out var leadMaster);

            var forceSolo = areaId == 99
                || (leadMaster is not null && (leadMaster.IsBoss || leadMaster.Size >= 2))
                || leadDf == 3112
                || (areaId == 1 && battleSpotNo == 12001 && (heroLv <= 1 || starterPuniQuestActive));

            int waveCount;
            if (forceSolo)
            {
                waveCount = 1;
            }
            else if (areaId == 1 && battleSpotNo is >= 12002 and <= 12007 && !isDungeon)
            {
                var wRoll = Random.Shared.Next(100);
                waveCount = wRoll < 35 ? 1 : wRoll < 80 ? 2 : 3;
            }
            else
            {
                var wRoll = Random.Shared.Next(100);
                waveCount = wRoll < 25 ? 1 : wRoll < 70 ? 2 : 3;
            }

            var waveEnemies = new List<ActiveBattleEnemy>(waveCount);
            for (var i = 0; i < waveCount; i++)
            {
                var eDf = i == 0 ? leadDf : RollCompanionEnemyDf(leadDf, areaId);
                var eLv = i == 0 ? leadLv : Math.Clamp(leadLv + Random.Shared.Next(-1, 1), 1, 20);
                EnemyLookup.Value.ByDf.TryGetValue(eDf, out var eMaster);
                var dr = RollChestTier(areaId, eDf, eMaster);
                waveEnemies.Add(new ActiveBattleEnemy(i + 1, eDf, eLv, dr));
            }
            if (waveEnemies.Count > 0 && waveEnemies.All(x => x.DropTier == 0))
            {
                var pick = Random.Shared.Next(waveEnemies.Count);
                var chosen = waveEnemies[pick];
                waveEnemies[pick] = chosen with { DropTier = 1 };
            }

            _activeBattleSessions[acc.Id] = new ActiveBattleSession(battleSpotNo, areaId, isDungeon, waveEnemies);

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

    public (BattleFinishData Data, InventoryListData InvAdd, PartyInfoData Party, QuestSummaryData? QuestDelta, WealthListData Wealth)
        FinishBattle(PlayerAccount acc, BattleFinishRequest? req)
    {
        var hasSession = _activeBattleSessions.TryRemove(acc.Id, out var session);
        var spotNo = hasSession ? session!.SpotNo : (req?.BT ?? 0);
        var areaId = hasSession ? session!.AreaId : (_playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99);
        var waveEnemies = hasSession && session!.Enemies.Count > 0
            ? session.Enemies
            : [new ActiveBattleEnemy(1, spotNo == 102 ? 301 : 3101, 1, 1)];

        var kdNos = req?.KD is { Length: > 0 }
            ? req.KD.Select(k => (int)k.NO).ToHashSet()
            : [];
        var killedEnemies = kdNos.Count > 0
            ? waveEnemies.Where(e => kdNos.Contains(e.No)).ToList()
            : waveEnemies;
        if (killedEnemies.Count == 0) killedEnemies = waveEnemies;

        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (req?.US is { Length: > 0 })
            {
                var usedIds = req.US.Select(u => u.ID).ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => usedIds.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => usedIds.Contains(i.ID));
            }

            if (spotNo > 0)
            {
                var fs = _fieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
                fs.KilledEnemies.Add(spotNo);
            }

            var hasPowder = _fairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;
            var traits = MaterialTraitLookup.Value;
            s.Inventory.RCK ??= [];

            var addedItems = new List<InventoryInfoData>();
            var dropRefs = new List<DropItemInfoData>();
            var changedQuestDfs = new HashSet<int>();
            var gainedExp = 0;
            var gainedEther = 0;

            foreach (var killed in killedEnemies)
            {
                var perExp = EnemyLookup.Value.ByDf.TryGetValue(killed.EnemyDf, out var em) && em.Spec.TryGetValue("EXP", out var expCurve)
                    ? Math.Max(5, expCurve.Eval(killed.Level) * 10)
                    : Math.Max(15, 10 + killed.Level * 10);
                gainedExp += perExp;
                gainedEther += Math.Max(15, 20 + killed.Level * 10);

                if (killed.DropTier > 0)
                {
                    var dropDf = PickEnemyChestItemDf(killed.EnemyDf, areaId, killed.DropTier);
                    int qty;
                    if (killed.DropTier == 3)
                    {
                        qty = Math.Clamp(Random.Shared.Next(45, 76) + (hasPowder ? 15 : 0), 45, 95);
                    }
                    else
                    {
                        qty = Math.Clamp(Random.Shared.Next(15, 39) + (hasPowder ? 20 : 0), 10, 75);
                    }

                    var trt = 0;
                    var traitChance = killed.DropTier == 3 ? 70 : 35;
                    if (Random.Shared.Next(100) < traitChance)
                    {
                        if (killed.DropTier == 3 && traits.Lv2.Length > 0 && Random.Shared.Next(100) < 50)
                            trt = traits.Lv2[Random.Shared.Next(traits.Lv2.Length)];
                        else if (traits.Lv1.Length > 0)
                            trt = traits.Lv1[Random.Shared.Next(traits.Lv1.Length)];
                    }

                    var dropItem = CreateInventoryItem(++s.NextItemId, dropDf, GetItemCategory(dropDf), qty: qty, plc: 2, trt: trt);
                    s.Inventory.RCK.Add(dropItem);
                    addedItems.Add(dropItem);
                    dropRefs.Add(new DropItemInfoData { NO = killed.No, ID = dropItem.ID });
                    TryAdvanceGatherQuestLocked(s, dropDf, changedQuestDfs);
                }
            }

            AddWealthLocked(s, df: 2, delta: gainedEther);

            // Also mark enemy killed in active dungeon floor cache if in dungeon
            if (_activeDungeon.TryGetValue(acc.Id, out var dun)
                && _dungeonFloorCache.TryGetValue((acc.Id, dun.DungeonId, dun.FloorNo), out var dgnField))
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
                var bf = new BattleResultExpData
                {
                    LV = m.LV,
                    LVCAP = m.LVCAP,
                    EXP = m.EXP,
                    THR_H = m.LV * 100,
                    THR_L = (m.LV - 1) * 100
                };
                m.EXP += gainedExp;
                while (m.EXP >= m.LV * 100 && m.LV < m.LVCAP)
                {
                    m.LV++;
                }
                var af = new BattleResultExpData
                {
                    LV = m.LV,
                    LVCAP = m.LVCAP,
                    EXP = m.EXP,
                    THR_H = m.LV * 100,
                    THR_L = (m.LV - 1) * 100
                };
                ptResults.Add(new BattleResultCharaInfoData { NO = f.NO, BF = bf, AF = af });
            }

            var achieves = new List<BattleFinishAchieveData>();
            foreach (var q in s.Quests)
            {
                if (q.STT != 3 || q.ENM is not { Length: > 0 }) continue;
                var qChanged = false;
                foreach (var killed in killedEnemies)
                {
                    var isWolf = killed.EnemyDf is >= 300 and < 400;
                    foreach (var cond in q.ENM)
                    {
                        if (cond.NOW >= cond.BDR) continue;
                        var matches = cond.DF == killed.EnemyDf
                            || (q.DF == 300001003 && (!isWolf || areaId == 1));
                        if (!matches) continue;
                        cond.NOW = Math.Min(cond.BDR, cond.NOW + 1);
                        qChanged = true;
                    }
                }

                if (!qChanged) continue;
                if (q.ENM.All(e => e.NOW >= e.BDR))
                {
                    q.STT = 4; // EQuestSTT.Acheive
                    q.STP = 3;
                    q.CLR = 1;
                    if (q.DF == 300001003)
                    {
                        AddWealthLocked(s, df: 2, delta: 200);
                    }
                    RecruitCompanionForQuestLocked(s, q.DF);
                    achieves.Add(new BattleFinishAchieveData { NAME = q.NAME });
                }
                changedQuestDfs.Add(q.DF);
            }

            SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = changedQuestDfs.Count > 0
                ? new QuestSummaryData { LIST = [.. s.Quests.Where(q => changedQuestDfs.Contains(q.DF))] }
                : null;

            var data = new BattleFinishData
            {
                EXP = gainedExp,
                AET = gainedEther,
                DR = [.. dropRefs],
                PT = [.. ptResults],
                ENS_UP = spotNo > 0 ? [new BattleFinishEnemySpotData { NO = spotNo, RP = string.Empty, KILL = 1 }] : [],
                QST = new BattleFinishUpdateQuestData { ACH = [.. achieves] },
                SKL = [],
                MRS = new BattleFinishMiniRankingScoreData()
            };
            return (data, MakeInvAdd([.. addedItems]), s.Party, questDelta, s.Wealth);
        }
    }

    public InventoryListData ConsumeBattleItems(PlayerAccount acc, BattleUseItemRequest[]? used)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (used is { Length: > 0 })
            {
                var usedIds = used.Select(u => u.ID).ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => usedIds.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => usedIds.Contains(i.ID));
                SaveLocked(acc.Id, s);
            }
            return s.Inventory;
        }
    }

    #endregion
}
