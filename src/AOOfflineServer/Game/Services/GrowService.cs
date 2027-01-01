using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class GrowService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly EquipmentService _equipment;
    private readonly DegreeService _degree;

    public GrowService(PlayerStateStore store, IMasterDataRepository master, EquipmentService equipment, DegreeService degree)
    {
        _store = store;
        _master = master;
        _equipment = equipment;
        _degree = degree;
    }

    internal FormulaData BuildHomeExpCoef()
    {
        var g = _store.Config.Global;
        return new FormulaData
        {
            G = g.HomeExpCoefG,
            M = g.HomeExpCoefM,
            R = g.HomeExpCoefR,
            B = g.HomeExpCoefB
        };
    }

    internal static PartyMemberData ResolveMemberLocked(PlayerGameState s, int charaDf) =>
        s.Party.MMB?.FirstOrDefault(m => m.DF == (charaDf > 0 ? charaDf : 1)) ?? s.Party.MMB![0];

    internal bool EnsureBlazeArtsInitializedLocked(PartyMemberData mmb)
    {
        mmb.BAL ??= [];
        var lookup = _master.GetCharaMasterLookup();
        if (!lookup.CharasByDf.TryGetValue(mmb.DF, out var master) || master.BlazeArts.Length == 0)
        {
            if (mmb.BAL.Count == 0) return false;
            mmb.BAL.Clear();
            return true;
        }

        var eligible = new List<(MasterCharaBlazeEntry Entry, MasterBlazeArtsEntry BaMaster)>();
        foreach (var baEntry in master.BlazeArts)
        {
            // OG master/chara.json unlocks BA at Lv 100 (Hero/Bergamot/etc.) or Lv 70 (Atelier guests)
            if (mmb.LV < baEntry.Lv) continue;
            if (!lookup.BlazeArtsByDf.TryGetValue(baEntry.BlazeDf, out var baMaster)) continue;
            if (baMaster.Levels.Length == 0 || baMaster.Levels[0].SkillDf <= 0) continue;
            // OG BattleArea_MultiPlay.IsLoadCinemaAssets hangs on FadeI_B_Wait if SkillCinema bundle is absent from version.dat
            if (_store.HasVersionAsset is not null && !_store.HasVersionAsset($"Direction/Skill/skillcinema_{baMaster.Levels[0].SkillDf}")) continue;
            eligible.Add((baEntry, baMaster));
        }

        var eligibleDfs = eligible.Select(x => x.Entry.BlazeDf).ToHashSet();
        var removedCount = mmb.BAL.RemoveAll(b =>
            !eligibleDfs.Contains(b.DF)
            || b.SKILLDF <= 0
            || (_store.HasVersionAsset is not null && !_store.HasVersionAsset($"Direction/Skill/skillcinema_{b.SKILLDF}")));
        var changed = removedCount > 0;

        foreach (var (baEntry, baMaster) in eligible)
        {
            if (mmb.BAL.Any(x => x.DF == baEntry.BlazeDf)) continue;
            var lvCap = baMaster.Levels.Length;
            var skillDf = baMaster.Levels[0].SkillDf;
            mmb.BAL.Add(new BlazeArtsStatusData
            {
                DF = baEntry.BlazeDf,
                EXP = 0,
                LV = 1,
                LVCAP = lvCap,
                SKILLDF = skillDf
            });
            changed = true;
        }
        return changed;
    }

    internal bool EnsureAllMembersBlazeArtsLocked(PlayerGameState s)
    {
        var changed = false;
        foreach (var mmb in s.Party.MMB ?? [])
        {
            if (EnsureBlazeArtsInitializedLocked(mmb)) changed = true;
        }
        return changed;
    }

    internal int ResolveMaxGrade(MasterCharaEntry? master)
    {
        var masterMax = master?.MaxGrade ?? 8;
        var cfgMax = Math.Clamp(_store.Config.Global.HomeLvLimitMax, 1, 12);
        return Math.Max(masterMax, cfgMax);
    }

    internal GrowLevelLimit BuildGrowLevelLimit(int charaDf)
    {
        _master.GetCharaMasterLookup().CharasByDf.TryGetValue(charaDf, out var m);
        return new GrowLevelLimit { MIN_LV = 1, MAX_LV = ResolveMaxGrade(m) };
    }

    internal GrowCharaData BuildGrowCharaDataLocked(PlayerGameState s, PartyMemberData mmb)
    {
        EnsureBlazeArtsInitializedLocked(mmb);
        var excDf = _master.GetCharaMasterLookup().CharasByDf.TryGetValue(mmb.DF, out var m) ? m.ExcWealthDf : 6;
        return new GrowCharaData
        {
            CH = _equipment.ToCharaDetailExact(s, mmb),
            INFO = new GrowCharaInfo { EXC = new GrowCharaPowerupInfo { DF = excDf } },
            EXP_COEF = BuildHomeExpCoef(),
            LV_LIMIT = BuildGrowLevelLimit(mmb.DF)
        };
    }

    internal GrowFoodInfoInner BuildFoodInfoInnerLocked(PlayerGameState s, PartyMemberData mmb)
    {
        var nextNo = mmb.FDM + 1;
        var rq = new List<GrowFoodRequestInfo>();
        if (_master.GetCharaMasterLookup().CharasByDf.TryGetValue(mmb.DF, out var master))
        {
            var step = master.FoodSteps.FirstOrDefault(f => f.No == nextNo);
            if (step is not null)
            {
                foreach (var req in step.Reqs)
                {
                    var unlocked = s.Recipes.Any(r => r.DF == req.ItemDf) ? 1 : 0;
                    rq.Add(new GrowFoodRequestInfo { DF = req.ItemDf, QTY = req.MinQty, IS_UNLOCK_RCP = unlocked });
                }
            }
        }
        return new GrowFoodInfoInner
        {
            NO = nextNo,
            RQ = rq
        };
    }

    public (PartyInfoData Party, WealthListData Wealth, InventoryListData Inventory) GetGrowInfo(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (EnsureAllMembersBlazeArtsLocked(s))
            {
                _store.SaveLocked(acc.Id, s);
            }
            return (_store.BuildLocalizedParty(s.Party), s.Wealth, s.Inventory);
        }
    }

    public (GrowCharaData Data, PartyInfoData Party, WealthListData Wealth, InventoryListData Inventory) ShowGrowChara(PlayerAccount acc, int charaDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var mmb = ResolveMemberLocked(s, charaDf);
            _store.SyncInventoryCounts(s.Inventory);
            return (BuildGrowCharaDataLocked(s, mmb), _store.BuildLocalizedParty(s.Party), s.Wealth, s.Inventory);
        }
    }

    public (GrowPotionData Data, InventoryListData Inventory) GetGrowPotionInfo(PlayerAccount acc, int charaDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var mmb = ResolveMemberLocked(s, charaDf);
            StarterStateBuilder.SyncLevelFromExp(mmb, _store.Config);
            var data = new GrowPotionData
            {
                CH = new GrowPotionInfoInner
                {
                    LV = new GrowLvStatusData { LV = mmb.LV, EXP = mmb.EXP, LVCAP = mmb.LVCAP }
                }
            };
            return (data, BuildGrowFilteredInventoryLocked(s, it => it.CATEG == (int)AOOfflineServer.Config.AoItemCategory.ExpPotion));
        }
    }

    public (GrowPotionResultData? Data, PartyInfoData Party, InventoryListData Inventory, int Err) ApplyGrowPotion(
        PlayerAccount acc,
        int charaDf,
        long[] useIds)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var snap = _store.Config;
            var s = _store.GetOrLoadLocked(acc);
            var mmb = ResolveMemberLocked(s, charaDf);
            StarterStateBuilder.SyncLevelFromExp(mmb, snap);

            var bfBounds = StarterStateBuilder.GetExpBounds(mmb.EXP_LV, mmb.LV, snap);
            var bf = new GrowPotionParamData
            {
                LV = mmb.LV,
                EXP = mmb.EXP,
                LVCAP = mmb.LVCAP,
                THR_L = bfBounds.Min,
                THR_H = bfBounds.Max
            };

            var targetSet = useIds.Where(id => id > 0).ToHashSet();
            if (targetSet.Count == 0)
            {
                return (null, _store.BuildLocalizedParty(s.Party), s.Inventory, 1);
            }

            var lookup = _master.GetCharaMasterLookup();
            var usedItems = (s.Inventory.RCK ?? [])
                .Concat(s.Inventory.CON ?? [])
                .Where(it => targetSet.Contains(it.ID) && (it.CATEG == 50 || lookup.GetPotionExp(it.DF) > 0))
                .ToList();

            if (usedItems.Count == 0)
            {
                return (null, _store.BuildLocalizedParty(s.Party), s.Inventory, 1);
            }

            var totalExp = 0;
            var mult = Math.Max(0.0, snap.CharacterGrowth.ExpPotionMultiplier);
            foreach (var it in usedItems)
            {
                var baseExp = lookup.GetPotionExp(it.DF);
                if (baseExp <= 0) baseExp = 10;
                totalExp += Math.Max(1, (int)Math.Round(baseExp * mult));
            }

            var removeIds = usedItems.Select(x => x.ID).ToHashSet();
            s.Inventory.RCK?.RemoveAll(it => removeIds.Contains(it.ID));
            s.Inventory.CON?.RemoveAll(it => removeIds.Contains(it.ID));

            var cap = snap.CharacterGrowth.EnableMaxLvOverflow ? 100 : Math.Max(1, mmb.LVCAP);
            mmb.EXP += totalExp;
            while (mmb.LV < cap)
            {
                var curBounds = StarterStateBuilder.GetExpBounds(mmb.EXP_LV, mmb.LV, snap);
                if (mmb.EXP < curBounds.Max) break;
                mmb.LV++;
            }
            EnsureBlazeArtsInitializedLocked(mmb);

            var afBounds = StarterStateBuilder.GetExpBounds(mmb.EXP_LV, mmb.LV, snap);
            var af = new GrowPotionParamData
            {
                LV = mmb.LV,
                EXP = mmb.EXP,
                LVCAP = mmb.LVCAP,
                THR_L = afBounds.Min,
                THR_H = afBounds.Max
            };

            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SaveLocked(acc.Id, s);
            var data = new GrowPotionResultData
            {
                INFO = new GrowPotionResultInfo { EXP = totalExp, BF = bf, AF = af },
                CH = _equipment.ToCharaDetailExact(s, mmb)
            };
            return (data, _store.BuildLocalizedParty(s.Party), BuildGrowFilteredInventoryLocked(s, it => it.CATEG == (int)AOOfflineServer.Config.AoItemCategory.ExpPotion), 0);
        }
    }

    public (GrowFoodInfoData Data, InventoryListData Inventory) GetGrowFoodInfo(PlayerAccount acc, int charaDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var mmb = ResolveMemberLocked(s, charaDf);
            var info = BuildFoodInfoInnerLocked(s, mmb);
            return (new GrowFoodInfoData { FDM = info }, BuildGrowFoodFilteredInventoryLocked(s, info));
        }
    }

    public (GrowFoodResultData? Data, PartyInfoData Party, InventoryListData Inventory, int Err) ApplyGrowFood(
        PlayerAccount acc,
        int charaDf,
        long[] foodIds)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var mmb = ResolveMemberLocked(s, charaDf);
            if (!_master.GetCharaMasterLookup().CharasByDf.TryGetValue(mmb.DF, out var master))
            {
                return (null, _store.BuildLocalizedParty(s.Party), s.Inventory, 1);
            }

            var nextNo = mmb.FDM + 1;
            var step = master.FoodSteps.FirstOrDefault(f => f.No == nextNo);
            if (step is null || step.Reqs.Length == 0 || mmb.GRD < step.Grade)
            {
                return (null, _store.BuildLocalizedParty(s.Party), s.Inventory, 1);
            }

            var idSet = foodIds.Where(id => id > 0).ToHashSet();
            var equippedIds = (s.Inventory.EQU ?? []).Select(x => x.ID).ToHashSet();
            var pool = (s.Inventory.RCK ?? [])
                .Concat(s.Inventory.CON ?? [])
                .Where(it => !equippedIds.Contains(it.ID) && idSet.Contains(it.ID))
                .ToList();

            var toConsume = new HashSet<long>();
            foreach (var req in step.Reqs)
            {
                var matched = pool.FirstOrDefault(it =>
                    !toConsume.Contains(it.ID)
                    && it.DF == req.ItemDf
                    && (req.MinQty <= 0 || it.QTY >= req.MinQty));
                if (matched is null)
                {
                    return (null, _store.BuildLocalizedParty(s.Party), s.Inventory, 1);
                }
                toConsume.Add(matched.ID);
            }

            s.Inventory.RCK?.RemoveAll(it => toConsume.Contains(it.ID));
            s.Inventory.CON?.RemoveAll(it => toConsume.Contains(it.ID));
            mmb.FDM = nextNo;

            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SaveLocked(acc.Id, s);
            var info = BuildFoodInfoInnerLocked(s, mmb);
            var data = new GrowFoodResultData
            {
                FDM = info,
                INFO = new GrowFoodResultInner { SUC = 1 },
                CH = _equipment.ToCharaDetailExact(s, mmb)
            };
            return (data, _store.BuildLocalizedParty(s.Party), BuildGrowFoodFilteredInventoryLocked(s, info), 0);
        }
    }

    public (GrowExceedPriceData Data, WealthListData Wealth) GetGrowExceedInfo(PlayerAccount acc, int charaDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var mmb = ResolveMemberLocked(s, charaDf);
            var data = new GrowExceedPriceData
            {
                EXP_COEF = BuildHomeExpCoef(),
                LV_LIMIT = BuildGrowLevelLimit(mmb.DF)
            };
            return (data, s.Wealth);
        }
    }

    public (GrowExceedResultData? Data, PartyInfoData Party, WealthListData Wealth, List<PopupInfoData>? Pop, int Err) ApplyGrowExceed(
        PlayerAccount acc,
        int charaDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var snap = _store.Config;
            var s = _store.GetOrLoadLocked(acc);
            var mmb = ResolveMemberLocked(s, charaDf);
            var lookup = _master.GetCharaMasterLookup();
            lookup.CharasByDf.TryGetValue(mmb.DF, out var master);
            var maxGrd = ResolveMaxGrade(master);
            if (mmb.GRD >= maxGrd)
            {
                return (null, _store.BuildLocalizedParty(s.Party), s.Wealth, [new PopupInfoData { TYPE = 1, CAP = _store.L("SRV_TTL_LIMIT_BREAK", "限界突破"), MSG = _store.L("SRV_MSG_LB_MAX", "これ以上限界突破できません。"), BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }], 1);
            }

            var excDf = master?.ExcWealthDf ?? 6;
            var rawStones = master?.GetNeedLimitBreakCount(mmb.GRD) ?? 10;
            var needStones = Math.Max(1, (int)Math.Round(rawStones * Math.Max(0.0, snap.CharacterGrowth.ExceedStoneCostMultiplier)));
            var needCole = Math.Max(0, snap.CharacterGrowth.ExceedColeCost);

            if (PlayerStateStore.GetWealthAmountLocked(s, excDf) < needStones || (needCole > 0 && PlayerStateStore.GetWealthAmountLocked(s, 1) < needCole))
            {
                return (null, _store.BuildLocalizedParty(s.Party), s.Wealth, [new PopupInfoData { TYPE = 1, CAP = _store.L("SRV_TTL_LIMIT_BREAK", "限界突破"), MSG = _store.L("SRV_MSG_LB_NO_MAT", "必要なアイテムまたはコールが不足しています。"), BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }], 1);
            }

            PlayerStateStore.TrySpendWealthLocked(s, excDf, needStones);
            if (needCole > 0) PlayerStateStore.TrySpendWealthLocked(s, 1, needCole);

            mmb.GRD++;
            mmb.LVCAP = Math.Min(maxGrd * 10, Math.Max(mmb.LVCAP + 10, mmb.GRD * 10));
            _degree.EvaluateAndGrantDegreeRewardsLocked(s);
            _store.SaveLocked(acc.Id, s);

            var data = new GrowExceedResultData
            {
                CH = _equipment.ToCharaDetailExact(s, mmb),
                INFO = new GrowCharaInfo { EXC = new GrowCharaPowerupInfo { DF = excDf } },
                EXP_COEF = BuildHomeExpCoef(),
                LV_LIMIT = BuildGrowLevelLimit(mmb.DF),
                SUC = 1
            };
            return (data, _store.BuildLocalizedParty(s.Party), s.Wealth, null, 0);
        }
    }

    public (GrowBlazeData Data, InventoryListData Inventory) GetGrowBlazeInfo(PlayerAccount acc, int charaDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var mmb = ResolveMemberLocked(s, charaDf);
            if (EnsureBlazeArtsInitializedLocked(mmb))
            {
                _store.SaveLocked(acc.Id, s);
            }
            var data = new GrowBlazeData
            {
                CH = new GrowBlazeInfoInner
                {
                    LV = new GrowLvStatusData { LV = mmb.LV, EXP = mmb.EXP, LVCAP = mmb.LVCAP },
                    BA = mmb.BAL ?? []
                }
            };
            return (data, BuildGrowFilteredInventoryLocked(s, it => it.CATEG == (int)AOOfflineServer.Config.AoItemCategory.BlazeMateria));
        }
    }

    public (GrowBlazeResultData? Data, PartyInfoData Party, WealthListData Wealth, InventoryListData Inventory, int Err) ApplyGrowBlaze(
        PlayerAccount acc,
        int charaDf,
        long[] useIds,
        int blazeArtsDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var snap = _store.Config;
            var s = _store.GetOrLoadLocked(acc);
            var mmb = ResolveMemberLocked(s, charaDf);
            EnsureBlazeArtsInitializedLocked(mmb);
            if (mmb.BAL is null || mmb.BAL.Count == 0)
            {
                return (null, _store.BuildLocalizedParty(s.Party), s.Wealth, s.Inventory, 1);
            }

            var targetBa = (blazeArtsDf > 0 ? mmb.BAL.FirstOrDefault(b => b.DF == blazeArtsDf) : null) ?? mmb.BAL[0];
            var idSet = useIds.Where(id => id > 0).ToHashSet();
            if (idSet.Count == 0)
            {
                return (null, _store.BuildLocalizedParty(s.Party), s.Wealth, s.Inventory, 1);
            }

            var lookup = _master.GetCharaMasterLookup();
            var usedItems = (s.Inventory.RCK ?? [])
                .Concat(s.Inventory.CON ?? [])
                .Where(it => idSet.Contains(it.ID) && (it.CATEG == 56 || lookup.GetBlazeMateriaExp(it.DF) > 0))
                .ToList();
            if (usedItems.Count == 0)
            {
                return (null, _store.BuildLocalizedParty(s.Party), s.Wealth, s.Inventory, 1);
            }

            var addedExp = 0;
            var mult = Math.Max(0.0, snap.CharacterGrowth.BlazeMateriaMultiplier);
            foreach (var it in usedItems)
            {
                var baseExp = lookup.GetBlazeMateriaExp(it.DF);
                if (baseExp <= 0) baseExp = 50;
                addedExp += Math.Max(1, (int)Math.Round(baseExp * mult));
            }

            var removeIds = usedItems.Select(x => x.ID).ToHashSet();
            s.Inventory.RCK?.RemoveAll(it => removeIds.Contains(it.ID));
            s.Inventory.CON?.RemoveAll(it => removeIds.Contains(it.ID));

            lookup.BlazeArtsByDf.TryGetValue(targetBa.DF, out var baMaster);
            targetBa.EXP += addedExp;
            if (baMaster is { Levels.Length: > 0 })
            {
                targetBa.LVCAP = baMaster.Levels.Length;
                while (targetBa.LV < targetBa.LVCAP)
                {
                    var reqExp = baMaster.Levels[targetBa.LV - 1].ExpPt;
                    if (reqExp <= 0 || targetBa.EXP < reqExp) break;
                    targetBa.EXP -= reqExp;
                    targetBa.LV++;
                    targetBa.SKILLDF = baMaster.Levels[targetBa.LV - 1].SkillDf;
                }
                if (targetBa.LV >= targetBa.LVCAP)
                {
                    targetBa.EXP = 0;
                }
            }

            _store.SaveLocked(acc.Id, s);
            var data = new GrowBlazeResultData
            {
                CH = new GrowBlazeInfoInner
                {
                    LV = new GrowLvStatusData { LV = mmb.LV, EXP = mmb.EXP, LVCAP = mmb.LVCAP },
                    BA = mmb.BAL
                }
            };
            return (data, _store.BuildLocalizedParty(s.Party), s.Wealth, BuildGrowFilteredInventoryLocked(s, it => it.CATEG == (int)AOOfflineServer.Config.AoItemCategory.BlazeMateria), 0);
        }
    }

    internal InventoryListData BuildGrowFoodFilteredInventoryLocked(PlayerGameState s, GrowFoodInfoInner fdm)
    {
        var reqDfs = (fdm.RQ ?? []).Select(r => r.DF).ToHashSet();
        var eqIds = (s.Inventory.EQU ?? []).Select(x => x.ID).ToHashSet();
        return BuildGrowFilteredInventoryLocked(s, it => !eqIds.Contains(it.ID) && reqDfs.Contains(it.DF));
    }

    internal InventoryListData BuildGrowFilteredInventoryLocked(PlayerGameState s, Func<InventoryInfoData, bool> predicate)
    {
        var con = (s.Inventory.CON ?? []).Where(predicate).Select(it => PlayerStateStore.CloneWithNewFlag(it, 0)).ToList();
        var rck = (s.Inventory.RCK ?? []).Where(predicate).Select(it => PlayerStateStore.CloneWithNewFlag(it, 0)).ToList();
        return new InventoryListData
        {
            INFO = new InventoryListInfoData
            {
                CON = new InventoryListHaveData { CNT = con.Count, SZ = _store.GetEffectiveContainerSize(s) },
                RCK = new InventoryListHaveData { CNT = rck.Count, SZ = _store.GetEffectiveRucksackSize(s) }
            },
            CON = con,
            RCK = rck,
            EQU = [],
            CD_EQU = []
        };
    }

    internal bool ReconcileOnLoadLocked(PlayerAccount acc, PlayerGameState loaded)
    {
        var changed = EnsureAllMembersBlazeArtsLocked(loaded);
        loaded.AppliedMigrations ??= [];
        if (!loaded.AppliedMigrations.Contains("chara_lvcap_sync_v1"))
        {
            var lookup = _master.GetCharaMasterLookup();
            var minCap = _store.Config.Global.DefaultHeroLvCap;
            foreach (var mmb in loaded.Party.MMB ?? [])
            {
                if (mmb is null) continue;
                lookup.CharasByDf.TryGetValue(mmb.DF, out var master);
                var maxGrd = ResolveMaxGrade(master);
                var syncedCap = Math.Clamp(mmb.GRD * 10, minCap, maxGrd * 10);
                if (mmb.LVCAP < syncedCap)
                {
                    mmb.LVCAP = syncedCap;
                    changed = true;
                }
            }
            loaded.AppliedMigrations.Add("chara_lvcap_sync_v1");
            changed = true;
        }
        return changed;
    }
}
