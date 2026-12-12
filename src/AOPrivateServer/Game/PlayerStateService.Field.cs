using System.Collections.Concurrent;
using System.Text.Json;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed partial class PlayerStateService
{
    #region Room & Field & Gate

    public ExploreRoomCreateData CreateRoom(PlayerAccount acc, string? pho, int areaId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var rid = ++s.NextRoomId;
            var actualArea = areaId > 0 ? areaId : 1;
            _roomToArea[rid] = actualArea;
            // New field excursion respawns spots/gimmicks/enemies freshly
            _fieldSessions[(acc.Id, actualArea)] = new FieldSessionState();
            SaveLocked(acc.Id, s);
            return new ExploreRoomCreateData
            {
                RID = rid,
                PHO = string.IsNullOrEmpty(pho) ? $"room_{rid}" : pho
            };
        }
    }

    public int ResolveRoomArea(long rid) => _roomToArea.TryGetValue(rid, out var areaId) ? areaId : 1;

    private string ResolveFairyPowderExpr(long playerId) =>
        _fairyPowderExpiryUtc.TryGetValue(playerId, out var expiryUtc) && expiryUtc > DateTime.UtcNow
            ? ToJstString(expiryUtc)
            : string.Empty;

    public FieldDataPayload BuildFieldData(int areaId, long playerId = 0)
    {
        var key = areaId > 0 ? areaId : 1;
        var cached = _spawnTemplateCache.GetOrAdd(key, ParseSpawnListForArea);
        FieldSessionState? fs = null;
        if (playerId > 0)
        {
            _fieldSessions.TryGetValue((playerId, key), out fs);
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

        var gim = cached.GIM.Select(g =>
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
        }).ToArray();

        var ens = cached.ENS.Select(e => new EnemySpotData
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
        }).ToArray();

        return new FieldDataPayload
        {
            SPT = spt,
            GIM = gim,
            ENS = ens,
            NPC = cached.NPC,
            EXPR = playerId > 0 ? ResolveFairyPowderExpr(playerId) : string.Empty
        };
    }



    private static int ResolveEnemyDf(int pos, int eKind, int sub)
    {
        var (validDfs, byKindCat, byKind, _) = EnemyLookup.Value;
        if (pos >= 1_000_000 && validDfs.Contains(pos)) return pos;
        var simpleDf = eKind * 100 + sub;
        if (validDfs.Contains(simpleDf)) return simpleDf;
        if (byKindCat.TryGetValue((eKind, sub), out var kcDf)) return kcDf;
        if (byKind.TryGetValue(eKind, out var kDf)) return kDf;
        return validDfs.Contains(3101) || validDfs.Count == 0 ? 3101 : simpleDf;
    }

    private static int ResolveFieldEnemyLevel(int areaId, int spotNo, int enemyDf, string? fallbackLevelStr)
    {
        if (areaId == 99)
        {
            return (enemyDf is >= 300 and < 400) ? 3 : 1;
        }
        if (areaId == 1)
        {
            // OG MapArea_01_001 level zoning matching Game_Spawner_Manager.ResolveFieldEnemyLevel:
            // Academy gate Puni (12001) = Lv.1, Oregano/east meadow (12002..12007) = Lv.2, mid-north = Lv.3..5
            if (spotNo == 12001) return 1;
            if (spotNo is >= 12002 and <= 12007) return 2;
            if (spotNo is >= 12009 and <= 12014) return 3;
            if (spotNo is >= 12015 and <= 12019) return 4;
            if (spotNo is >= 12020 and <= 12026) return 5;
            return 2;
        }
        return int.TryParse(fallbackLevelStr, out var lv) ? Math.Clamp(lv, 1, 20) : 2;
    }

    private static int[] ResolveTimeMaskArray(int areaId, int enemyDf, string timeBitsStr)
    {
        var bits = new int[12];
        var hasRestrictive = false;
        if (!string.IsNullOrEmpty(timeBitsStr) && timeBitsStr.Length >= 12)
        {
            for (var i = 0; i < 12; i++)
            {
                bits[i] = timeBitsStr[i] == '1' ? 1 : 0;
                if (bits[i] == 0) hasRestrictive = true;
            }
            if (hasRestrictive && bits.Any(b => b == 1))
            {
                return bits;
            }
        }
        if (areaId != 99)
        {
            if (enemyDf == 301) // Wolf: night-only 18:00-06:00 (00,02,04,18,20,22)
                return [1, 1, 1, 0, 0, 0, 0, 0, 0, 1, 1, 1];
            if (enemyDf == 401) // Grey Ooze: daytime-only 06:00-18:00 (06..16)
                return [0, 0, 0, 1, 1, 1, 1, 1, 1, 0, 0, 0];
        }
        return [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
    }

    private static int[] ResolveWeatherMaskArray(string weatherBitsStr)
    {
        if (!string.IsNullOrEmpty(weatherBitsStr) && weatherBitsStr.Length >= 5)
        {
            var w = new int[5];
            for (var i = 0; i < 5; i++) w[i] = weatherBitsStr[i] == '1' ? 1 : 0;
            if (w.Any(x => x == 1)) return w;
        }
        return [1, 1, 1, 1, 1];
    }

    private static PickupToolData[] ResolveSpotTools(int areaId, int spotKind)
    {
        if (areaId == 99) return [];
        return spotKind switch
        {
            3 or 17 => [new PickupToolData { DF = 10440002 }],                    // 妖精のピッケル (Stone/StoneN)
            5 or 20 => [new PickupToolData { DF = 10460002 }],                    // 妖精のつりざお (Fishing/ShiningFishing)
            1 or 2 or 4 or 9 or 15 or 16 => [new PickupToolData { DF = 10470001 }], // 妖精の軍手 (Kinoko/Grass/Flower/Tree)
            _ => []
        };
    }

    private FieldDataPayload ParseSpawnListForArea(int areaId)
    {
        var spt = new List<PickupSpotData>();
        var gim = new List<GimmickSpotData>();
        var ens = new List<EnemySpotData>();
        var npc = new List<NpcSpotData>();
        var seenPos = new HashSet<int>();

        var path = Path.Combine(SpawnListDir, $"SpawnList_{areaId:D2}_001.txt");
        if (File.Exists(path))
        {
            foreach (var raw in File.ReadLines(path))
            {
                var line = raw.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                var cols = line.Split(',');
                if (cols.Length < 10) continue;
                if (!int.TryParse(cols[0].Trim(), out var pos)) continue;
                if (!int.TryParse(cols[1].Trim(), out var spotType)) continue;
                if (!seenPos.Add(pos)) continue;

                var meta = cols[9].Trim();
                switch (spotType)
                {
                    case 4: // PickupSpot: eSpawnItemKind/min/max/...
                    {
                        var segs = meta.Split('/');
                        var kind = segs.Length > 0 && int.TryParse(segs[0], out var kv) ? kv : 2;
                        _spotKinds[(areaId, pos)] = kind;
                        spt.Add(new PickupSpotData
                        {
                            NO = pos,
                            POS = pos,
                            ICON = string.Empty,
                            TL = ResolveSpotTools(areaId, kind),
                            PK = string.Empty
                        });
                        break;
                    }

                    case 3: // EnemySpot: eKind/sub/aiType/12bits/5bits/level?/scale?/dummy?/dropRatio/isQuestOnly/...
                    {
                        // Skip inactive event/quest-specific boss spawns (pos >= 100_000) so they do not pile up at gates
                        if (pos >= 100_000) break;
                        var segs = meta.Split('/');
                        var isQuestOnly = segs.Length > 9 && int.TryParse(segs[9], out var qo) && qo != 0;
                        if (isQuestOnly) break;

                        var eKind = segs.Length > 0 && int.TryParse(segs[0], out var ek) ? ek : 31;
                        var sub = segs.Length > 1 && int.TryParse(segs[1], out var sb) ? sb : 1;
                        var df = ResolveEnemyDf(pos, eKind, sub);
                        // Rare Gold Puni (3112: spots 12024/12025) shouldn't spawn unconditionally right outside gates
                        if (df == 3112 && areaId == 1) break;

                        var lv = ResolveFieldEnemyLevel(areaId, pos, df, segs.Length > 5 ? segs[5] : null);
                        var oc = ResolveTimeMaskArray(areaId, df, segs.Length > 3 ? segs[3] : string.Empty);
                        var wea = ResolveWeatherMaskArray(segs.Length > 4 ? segs[4] : string.Empty);
                        ens.Add(new EnemySpotData
                        {
                            NO = pos,
                            POS = pos,
                            OC_00 = oc[0], OC_02 = oc[1], OC_04 = oc[2], OC_06 = oc[3], OC_08 = oc[4], OC_10 = oc[5],
                            OC_12 = oc[6], OC_14 = oc[7], OC_16 = oc[8], OC_18 = oc[9], OC_20 = oc[10], OC_22 = oc[11],
                            WEA_FIN = wea[0], WEA_CLO = wea[1], WEA_RAI = wea[2], WEA_SNO = wea[3], WEA_AFR = wea[4],
                            DF = df,
                            LV = lv,
                            RP = string.Empty
                        });
                        break;
                    }

                    case 9: // GimmickSpot
                    {
                        var slashIdx = meta.IndexOf('\\');
                        var dfStr = slashIdx >= 0 ? meta[..slashIdx] : meta.Split('/')[0];
                        var dfVal = int.TryParse(dfStr, out var gdf) ? gdf : 0;
                        _gimmickPrefabs[(areaId, pos)] = meta;
                        gim.Add(new GimmickSpotData
                        {
                            NO = pos,
                            POS = pos,
                            DF = dfVal,
                            STA = 0
                        });
                        break;
                    }

                    case 11: // NPCSpot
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
        }

        // Guarantee valid fallback tutorial spots if SpawnList was absent
        if (areaId == 99 && spt.Count == 0)
        {
            spt.Add(new PickupSpotData { NO = 1, POS = 1 });
            spt.Add(new PickupSpotData { NO = 2, POS = 2 });
            spt.Add(new PickupSpotData { NO = 3, POS = 3 });
            spt.Add(new PickupSpotData { NO = 4, POS = 4 });
        }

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
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            _playerCurrentArea[acc.Id] = targetArea;
            if (!isReload)
            {
                _fieldSessions.TryAdd((acc.Id, targetArea), new FieldSessionState());
            }

            var areas = (s.Areas.LIST ?? []).ToList();
            if (!areas.Any(a => a.DF == targetArea))
            {
                areas.Add(new UnlockAreaInfoData { DF = targetArea });
                s.Areas.LIST = [.. areas];
            }

            var changedQuests = new List<QuestDetailData>();

            // Chapter 1 Main Quest 100001001 ("オルビュースの探索") completes upon entering Area 1
            if (targetArea == 1)
            {
                var ch1 = s.Quests.FirstOrDefault(q => q.DF == 100001001);
                if (ch1 is not null && ch1.STT == 3)
                {
                    if (ch1.REG is null || ch1.REG.Length == 0)
                    {
                        ch1.REG = [new QuestConditionsData { DF = 1, BDR = 1, NOW = 1, QTY = 0, kind = 0 }];
                    }
                    else
                    {
                        ch1.REG[0].NOW = Math.Max(1, ch1.REG[0].BDR);
                    }
                    ch1.STT = 4; // EQuestSTT.Acheive
                    ch1.STP = 3; // EQuestSTP.OnAcheive
                    ch1.CLR = 1;
                    changedQuests.Add(ch1);

                    GrantChapter1ClearRewardsAndUnlockCh2Locked(acc, s, invAddItems: null, changedQuests: null);
                }
            }

            SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = changedQuests.Count > 0
                ? new QuestSummaryData { LIST = [.. changedQuests] }
                : null;
            return (BuildFieldData(targetArea, acc.Id), questDelta, s.Areas);
        }
    }

    private static int PickWeightedItem((int Df, int Weight)[] pool)
    {
        if (pool.Length == 0) return 10710001;
        var total = pool.Sum(p => Math.Max(1, p.Weight));
        var roll = Random.Shared.Next(total);
        var acc = 0;
        foreach (var entry in pool)
        {
            acc += Math.Max(1, entry.Weight);
            if (roll < acc) return entry.Df;
        }
        return pool[0].Df;
    }

    private static (int Df, int Weight)[] ResolveGatherPool(int areaId, int spotKind)
    {
        if (areaId == 1)
        {
            return spotKind switch
            {
                2 => [(10710001, 35), (10900001, 20), (10710006, 20), (10200001, 15), (10920001, 10)],       // Grass: ヒース草, 小麦, リーキ, うに, 朝露の雫
                4 or 16 => [(10090005, 45), (10710001, 30), (10920001, 25)],                                 // Flower/FlowerN: 睡蓮花, ヒース草, 朝露の雫
                9 => [(10220001, 40), (10220002, 20), (10050002, 25), (10200001, 15)],                       // Tree: 青リンゴ, 完熟リンゴ, はちみつ, うに
                15 => [(10100001, 35), (10730001, 25), (10210002, 20), (10200001, 10), (10270001, 10)],      // TreeS: トネリコの枝, 木の蔓, ウォールナッツ, うに, 絹糸
                3 or 17 => [(10010002, 50), (10010003, 30), (10020002, 20)],                                 // Stone/StoneN: 鉄鉱石, 黒曜石, 水晶
                1 => [(10140001, 65), (10140006, 35)],                                                       // Kinoko: マッシュルーム, 消臭ゴケ
                5 or 20 => [(10180001, 55), (10170002, 45)],                                                 // Fishing: 魚のウロコ, サーモン
                8 => [(10920001, 55), (10170002, 20), (10090005, 25)],                                       // RainWater: 朝露の雫, サーモン, 睡蓮花
                10 => [(10910001, 60), (10130002, 40)],                                                      // FrogOil: ガマの油, カエルのタマゴ
                12 => [(10150001, 100)],                                                                     // Bird: ふわふわの羽毛
                13 => [(10310001, 100)],                                                                     // Rabbits: まるいフン
                14 => [(10900001, 30), (10220001, 30), (10050002, 20), (10710001, 20)],                      // Carriage
                _ => AreaDropsLookup.Value.TryGetValue(1, out var a1) && a1.Length > 0
                    ? a1.Select(df => (df, 10)).ToArray()
                    : [(10710001, 40), (10920001, 30), (10010002, 30)]
            };
        }

        if (AreaDropsLookup.Value.TryGetValue(areaId, out var areaDrops) && areaDrops.Length > 0)
        {
            return areaDrops.Select(df => (df, 10)).ToArray();
        }
        return ResolveGatherPool(1, spotKind);
    }

    private static (int Qty, int Trt) RollGatherQualityAndTrait(bool hasTool, bool hasPowder)
    {
        int qty;
        if (!hasTool && !hasPowder)
        {
            // Unbuffed OG: predominantly 1★ (10..29) with small chance of low 2★ (30..34)
            qty = Random.Shared.Next(100) < 85
                ? Random.Shared.Next(10, 30)
                : Random.Shared.Next(30, 35);
        }
        else if (hasTool && hasPowder)
        {
            qty = Random.Shared.Next(60, 86); // 3★..4★
        }
        else if (hasPowder)
        {
            qty = Random.Shared.Next(40, 73); // 2★..3★
        }
        else
        {
            qty = Random.Shared.Next(35, 65); // 2★..3★
        }

        var traits = MaterialTraitLookup.Value;
        var trt = 0;
        var buffed = hasTool || hasPowder;
        if (Random.Shared.Next(100) < (buffed ? 65 : 35))
        {
            if (buffed && traits.Lv2.Length > 0 && Random.Shared.Next(100) < 40)
                trt = traits.Lv2[Random.Shared.Next(traits.Lv2.Length)];
            else if (traits.Lv1.Length > 0)
                trt = traits.Lv1[Random.Shared.Next(traits.Lv1.Length)];
        }
        return (qty, trt);
    }

    private static void DecrementOrRemoveToolLocked(PlayerGameState s, long useItemId)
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
            }
            return;
        }
    }

    private static void TryAdvanceGatherQuestLocked(PlayerGameState s, int itemDf, HashSet<int> changedQuestDfs)
    {
        foreach (var q in s.Quests)
        {
            if (q.STT != 3) continue;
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
            var getDone = q.GET is null || q.GET.All(c => c.NOW >= c.BDR);
            var picDone = q.PIC is null || q.PIC.All(c => c.NOW >= c.BDR);
            if (getDone && picDone)
            {
                q.STT = 4;
                q.STP = 3;
                q.CLR = 1;
            }
            changedQuestDfs.Add(q.DF);
        }
    }

    public (SpotPickData Data, InventoryListData InvAdd, InventoryListData FullInv, QuestSummaryData? QuestDelta) PickSpot(PlayerAccount acc, int spotNo, long useItemId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            DecrementOrRemoveToolLocked(s, useItemId);

            var areaId = _playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99;
            var fs = _fieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
            fs.PickedSpots.Add(spotNo);

            var dropped = new List<InventoryInfoData>();
            var changedQuestDfs = new HashSet<int>();
            var hasTool = useItemId > 0;
            var hasPowder = _fairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;

            if (areaId == 99)
            {
                // Deterministic tutorial pick so crafting & quest steps always have Herb / Morning Dew
                var itemDf = (spotNo % 2 == 1) ? 10710001 : 10920001;
                var qty = Random.Shared.Next(20, 31);
                var picked = CreateInventoryItem(++s.NextItemId, itemDf, GetItemCategory(itemDf), qty: qty, plc: 2);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(picked);
                dropped.Add(picked);
                TryAdvanceGatherQuestLocked(s, itemDf, changedQuestDfs);
            }
            else
            {
                if (!_spotKinds.ContainsKey((areaId, spotNo)))
                {
                    _spawnTemplateCache.GetOrAdd(areaId, ParseSpawnListForArea);
                }
                var spotKind = _spotKinds.TryGetValue((areaId, spotNo), out var sk) ? sk : 2;
                var pool = ResolveGatherPool(areaId, spotKind);

                var cntRoll = Random.Shared.Next(100);
                var dropCount = (hasTool || hasPowder)
                    ? (cntRoll < 15 ? 1 : cntRoll < 65 ? 2 : 3)
                    : (cntRoll < 45 ? 1 : cntRoll < 85 ? 2 : 3);

                s.Inventory.RCK ??= [];
                for (var i = 0; i < dropCount; i++)
                {
                    var itemDf = PickWeightedItem(pool);
                    var (qty, trt) = RollGatherQualityAndTrait(hasTool, hasPowder);
                    var item = CreateInventoryItem(++s.NextItemId, itemDf, GetItemCategory(itemDf), qty: qty, plc: 2, trt: trt);
                    s.Inventory.RCK.Add(item);
                    dropped.Add(item);
                    TryAdvanceGatherQuestLocked(s, itemDf, changedQuestDfs);
                }
            }

            SaveLocked(acc.Id, s);
            var qstDelta = changedQuestDfs.Count > 0
                ? new QuestSummaryData { LIST = [.. s.Quests.Where(q => changedQuestDfs.Contains(q.DF))] }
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
            return (data, MakeInvAdd([.. dropped]), s.Inventory, qstDelta);
        }
    }

    public (GimmickActivateData Data, InventoryListData InvAdd, QuestSummaryData? QuestDelta) ActivateGimmick(PlayerAccount acc, int gimmickNo, long useItemId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            DecrementOrRemoveToolLocked(s, useItemId);

            var areaId = _playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 1;
            var fs = _fieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
            fs.ActivatedGimmicks.Add(gimmickNo);

            if (!_gimmickPrefabs.ContainsKey((areaId, gimmickNo)))
            {
                _spawnTemplateCache.GetOrAdd(areaId, ParseSpawnListForArea);
            }
            var meta = _gimmickPrefabs.TryGetValue((areaId, gimmickNo), out var m) ? m : string.Empty;
            (int Df, int Weight)[] pool;
            if (meta.Contains("tree", StringComparison.OrdinalIgnoreCase))
                pool = ResolveGatherPool(areaId, 9);
            else if (meta.Contains("IceBomb", StringComparison.OrdinalIgnoreCase))
                pool = [(10020002, 45), (10920001, 30), (10010002, 25)];
            else
                pool = [(10900001, 30), (10220001, 30), (10050002, 20), (10920001, 20)];

            var hasTool = useItemId > 0;
            var hasPowder = _fairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;
            var cntRoll = Random.Shared.Next(100);
            var dropCount = cntRoll < 40 ? 1 : cntRoll < 85 ? 2 : 3;

            var dropped = new List<InventoryInfoData>();
            var changedQuestDfs = new HashSet<int>();
            s.Inventory.RCK ??= [];
            for (var i = 0; i < dropCount; i++)
            {
                var itemDf = PickWeightedItem(pool);
                var (qty, trt) = RollGatherQualityAndTrait(hasTool, hasPowder);
                var item = CreateInventoryItem(++s.NextItemId, itemDf, GetItemCategory(itemDf), qty: qty, plc: 2, trt: trt);
                s.Inventory.RCK.Add(item);
                dropped.Add(item);
                TryAdvanceGatherQuestLocked(s, itemDf, changedQuestDfs);
            }

            SaveLocked(acc.Id, s);
            var qstDelta = changedQuestDfs.Count > 0
                ? new QuestSummaryData { LIST = [.. s.Quests.Where(q => changedQuestDfs.Contains(q.DF))] }
                : null;
            return (new GimmickActivateData { ACT = true }, MakeInvAdd([.. dropped]), qstDelta);
        }
    }

    public InventoryListData UseFieldHealOrCure(PlayerAccount acc, long[] itemIds)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID));
                s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID));
            }
            SaveLocked(acc.Id, s);
            return s.Inventory;
        }
    }

    public (ItemSprinkleData Data, InventoryListData Inventory) UseFieldSprinkle(PlayerAccount acc, long[] itemIds)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID));
                s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID));
            }
            var expiryUtc = DateTime.UtcNow.AddHours(1);
            _fairyPowderExpiryUtc[acc.Id] = expiryUtc;
            SaveLocked(acc.Id, s);
            return (new ItemSprinkleData { EXPR = ToJstString(expiryUtc) }, s.Inventory);
        }
    }

    public InventoryListData DropInventoryItems(PlayerAccount acc, long[] itemIds)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID));
                s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID));
                s.Inventory.EQU?.RemoveAll(x => set.Contains(x.ID));
            }
            SaveLocked(acc.Id, s);
            return s.Inventory;
        }
    }

    public (QuestTalkData Data, QuestSummaryData? QuestDelta) NpcQuestTalk(PlayerAccount acc, int npcDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var q = s.Quests.FirstOrDefault(x => x.STT == 3 && x.TALK is { Length: > 0 } && x.TALK.Any(t => t.DF == npcDf))
                ?? s.Quests.FirstOrDefault(x => x.STT == 3 && x.TALK is { Length: > 0 } && x.TALK.Any(t => t.DF == 0));
            if (q is null)
            {
                return (
                    new QuestTalkData
                    {
                        QST = null,
                        PNT = new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }
                    },
                    null
                );
            }

            foreach (var cond in q.TALK!)
            {
                cond.NOW = Math.Max(1, cond.BDR);
            }
            q.STT = 4; // EQuestSTT.Acheive
            q.STP = 3; // EQuestSTP.OnAcheive
            q.CLR = 1;
            SaveLocked(acc.Id, s);

            return (
                new QuestTalkData
                {
                    QST = q,
                    PNT = new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }
                },
                new QuestSummaryData { LIST = [q] }
            );
        }
    }

    public GateOpenInfoData GetGateInfo(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            return new GateOpenInfoData
            {
                GT = s.Gates,
                UNM = 0
            };
        }
    }

    public UnlockGateListData StampGate(PlayerAccount acc, int gateId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var list = (s.Gates.LIST ?? []).ToList();
            if (gateId > 0 && !list.Any(g => g.DF == gateId))
            {
                var gateName = GateNameLookup.Value.TryGetValue(gateId, out var nm) && !string.IsNullOrEmpty(nm)
                    ? nm
                    : $"ゲート {gateId}";
                list.Add(new UnlockGateData { DF = gateId, NA = gateName });
                s.Gates.LIST = [.. list];
                SaveLocked(acc.Id, s);
            }
            return s.Gates;
        }
    }

    public InventoryListData HoldInventoryItem(PlayerAccount acc, long itemId, bool hold)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var item = FindItemById(s, itemId);
            if (item is not null)
            {
                item.HLD = hold ? 1 : 0;
                SaveLocked(acc.Id, s);
            }
            return s.Inventory;
        }
    }

    public InventoryListData MoveInventoryItems(PlayerAccount acc, long[] itemIds, bool toRucksack)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                s.Inventory.CON ??= [];
                s.Inventory.RCK ??= [];
                var set = itemIds.ToHashSet();
                var src = toRucksack ? s.Inventory.CON : s.Inventory.RCK;
                var dst = toRucksack ? s.Inventory.RCK : s.Inventory.CON;
                var moving = src.Where(x => set.Contains(x.ID)).ToList();
                foreach (var it in moving)
                {
                    src.Remove(it);
                    it.PLC = toRucksack ? 2 : 1;
                    dst.Add(it);
                }
                SaveLocked(acc.Id, s);
            }
            return s.Inventory;
        }
    }

    public (InventoryListData Inv, WealthListData Wealth) DisposeInventoryItems(PlayerAccount acc, long[] itemIds)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                var removed = 0;
                removed += s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID)) ?? 0;
                removed += s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID)) ?? 0;
                if (removed > 0) AddWealthLocked(s, df: 1, delta: 20 * removed);
                SaveLocked(acc.Id, s);
            }
            return (s.Inventory, s.Wealth);
        }
    }

    #endregion


    #region Dungeon & Village

    public DungeonInfoData GetDungeonInfo(PlayerAccount acc, int dungeonId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var unlocked = s.Quests.Any(q => q.DF == 100001001 && q.CLR == 1) ? 1 : 0;
            return new DungeonInfoData
            {
                DTY =
                [
                    new DungeonDifficultyData { NO = 1, NAME = "初級", ULK = 1, QST = [] },
                    new DungeonDifficultyData { NO = 2, NAME = "中級", ULK = unlocked, QST = [] }
                ],
                WPT = [new DungeonWayPointData { FLR = 1, DTY = 1 }],
                REACH_FLR_MAX = 1
            };
        }
    }

    public void CreateDungeon(PlayerAccount acc, int dungeonId)
    {
        var did = dungeonId > 0 ? dungeonId : 10002;
        _activeDungeon[acc.Id] = (did, 1);
    }

    public void LeaveDungeon(PlayerAccount acc)
    {
        _activeDungeon.TryRemove(acc.Id, out _);
    }

    public DungeonFloorInfoData GetDungeonFloorInfo(PlayerAccount acc, int dungeonId, int floorNo)
    {
        return new DungeonFloorInfoData { OPN = 1, AET = 0 };
    }

    public void CreateDungeonFloor(PlayerAccount acc, DungeonFloorCreateRequest? req)
    {
        var did = req?.DF > 0 ? req.DF : 10002;
        var flr = req?.NO > 0 ? req.NO : 1;
        _activeDungeon[acc.Id] = (did, flr);

        var parentArea = DungeonMasterLookup.Value.TryGetValue(did, out var dinfo) ? dinfo.ReturnArea : 1;
        var spt = new List<PickupSpotData>();
        var gim = new List<GimmickSpotData>();
        var ens = new List<EnemySpotData>();

        var idx = 1;
        foreach (var p in req?.PI?.SPT ?? [])
        {
            var cnt = Math.Max(1, p.CNT);
            for (var i = 0; i < cnt; i++)
                spt.Add(new PickupSpotData { NO = idx++, POS = p.POS, ICON = string.Empty, TL = [], PK = string.Empty });
        }
        idx = 1;
        foreach (var g in req?.PI?.GIM ?? [])
        {
            var cnt = Math.Max(1, g.CNT);
            for (var i = 0; i < cnt; i++)
                gim.Add(new GimmickSpotData { NO = idx++, POS = g.POS, DF = 1, STA = 0 });
        }
        idx = 1;
        int[] dgnEnemies = [3101, 401, 301];
        foreach (var e in req?.PI?.ENS ?? [])
        {
            var cnt = Math.Max(1, e.CNT);
            for (var i = 0; i < cnt; i++)
            {
                var df = dgnEnemies[(idx - 1) % dgnEnemies.Length];
                ens.Add(new EnemySpotData { NO = idx, POS = e.POS, DF = df, LV = Math.Clamp(flr + 1, 1, 5), RP = string.Empty });
                idx++;
            }
        }
        if (ens.Count == 0)
        {
            ens.Add(new EnemySpotData { NO = 1, POS = 1, DF = 3101, LV = Math.Clamp(flr + 1, 1, 5), RP = string.Empty });
        }
        _ = parentArea;
        _dungeonFloorCache[(acc.Id, did, flr)] = new FieldDataPayload
        {
            SPT = [.. spt],
            GIM = [.. gim],
            ENS = [.. ens],
            NPC = [],
            EXPR = ResolveFairyPowderExpr(acc.Id)
        };
    }

    public DungeonFieldData EnterDungeonFloor(PlayerAccount acc, int dungeonId, int floorNo)
    {
        var did = dungeonId > 0 ? dungeonId : 10002;
        var flr = floorNo > 0 ? floorNo : 1;
        _activeDungeon[acc.Id] = (did, flr);
        if (!_dungeonFloorCache.TryGetValue((acc.Id, did, flr), out var payload))
        {
            CreateDungeonFloor(acc, new DungeonFloorCreateRequest { DF = did, NO = flr });
            payload = _dungeonFloorCache[(acc.Id, did, flr)];
        }
        return new DungeonFieldData
        {
            DGN = payload,
            DTY = 1,
            ULK = [new DungeonUnlockData { DTY = 1 }],
            REACH_FLR_MAX = Math.Max(1, flr)
        };
    }

    public FieldDataPayload LeaveDungeonFloor(PlayerAccount acc, int dungeonId)
    {
        var parentArea = DungeonMasterLookup.Value.TryGetValue(dungeonId, out var dinfo) ? dinfo.ReturnArea : 1;
        _activeDungeon.TryRemove(acc.Id, out _);
        _playerCurrentArea[acc.Id] = parentArea;
        return BuildFieldData(parentArea, acc.Id);
    }

    #endregion
}
