using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class EnhanceService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly DailyMissionService _dailyMission;

    public EnhanceService(PlayerStateStore store, IMasterDataRepository master, DailyMissionService dailyMission)
    {
        _store = store;
        _master = master;
        _dailyMission = dailyMission;
    }

    // Exact OG Level EXP intervals for Lv 60..99 from ARM64 libil2cpp.so (CompositeEquipInfo.Init).
    // Lv 60 starts at 20000 and ends at 27723, matching Formula(3.0, 20000, 60, 10) at Lv 60.
    private static readonly int[] EquipLv60To99Bounds =
    [
        20000, 27723, 41693, 56829, 73147,
        90660, 109380, 129315, 150469, 172844,
        196437, 221243, 247254, 274457, 302834,
        332366, 363027, 394788, 427615, 461471,
        496313, 532091, 568755, 606246, 644500,
        683449, 723020, 763132, 803700, 844632,
        885831, 927194, 968609, 1009961, 1051127,
        1091976, 1132372, 1172172, 1211223, 1249368,
        1286442
    ];

    // Exact OG Quality EXP intervals for QTY 101..120 from ARM64 libil2cpp.so (CompositeEquipInfo.Init).
    private static readonly int[] Quality101To120Bounds =
    [
        2625599, 2751565, 2877657, 3003832, 3130048,
        3256265, 3382440, 3508532, 3634499, 3760299,
        3885891, 4011232, 4136282, 4260998, 4385339,
        4509262, 4632727, 4755692, 4878114, 4999953,
        5172378
    ];

    private static readonly (int MinQty, int MaxQty, int Star, int LvCap, int LvBrk, bool ReqFlood)[] DefaultQualityTiers =
    [
        (1, 29, 1, 20, 0, false),
        (30, 59, 2, 30, 1, false),
        (60, 79, 3, 40, 2, false),
        (80, 89, 4, 50, 3, false),
        (90, 100, 5, 60, 4, false),
        (101, 109, 6, 60, 4, true),
        (110, 119, 6, 70, 5, true),
        (120, 120, 7, 80, 6, true)
    ];

    public static int EvalFormula(double g, double m, double r, double b, int lv)
    {
        if (lv <= 0) return 0;
        if (r <= 0.0) return Math.Max(0, (int)Math.Floor(b));
        var value = b + (m - b) * Math.Pow((double)lv / r, g);
        return Math.Max(0, (int)Math.Floor(value));
    }

    public static int GetEquipLevelMinExp(int lv, GameConfigSnapshot cfg)
    {
        if (lv <= 1) return 0;
        if (lv >= 60)
        {
            var idx = Math.Clamp(lv - 60, 0, EquipLv60To99Bounds.Length - 1);
            return EquipLv60To99Bounds[idx];
        }
        var g = cfg.Global;
        return EnhanceService.EvalFormula(g.ForgeExpCoefG, g.ForgeExpCoefM, g.ForgeExpCoefR, g.ForgeExpCoefB, lv);
    }

    public static int ComputeEquipLevelFromExp(int exp, int lvCap, GameConfigSnapshot cfg)
    {
        var snap = cfg;
        var cap = Math.Clamp(lvCap, 1, 99);
        var lv = 1;
        while (lv < cap && exp >= EnhanceService.GetEquipLevelMinExp(lv + 1, snap))
        {
            lv++;
        }
        return lv;
    }

    public static int ComputeQualityExp(int qty, GameConfigSnapshot cfg)
    {
        if (qty <= 0) return 0;
        var clamped = Math.Clamp(qty, 1, 120);
        if (clamped >= 101)
        {
            return Quality101To120Bounds[clamped - 101];
        }
        var g = cfg.Global;
        return EnhanceService.EvalFormula(g.QualityExpCoefG, g.QualityExpCoefM, g.QualityExpCoefR, g.QualityExpCoefB, clamped);
    }

    public static int ComputeQualityFromExp(int qtExp, int qtyLimit, GameConfigSnapshot cfg)
    {
        var snap = cfg;
        var cap = Math.Clamp(qtyLimit > 0 ? qtyLimit : snap.Global.DefaultQualityLimit, 1, 120);
        var qty = 1;
        while (qty < cap && qtExp >= EnhanceService.ComputeQualityExp(qty + 1, snap))
        {
            qty++;
        }
        return qty;
    }

    public static (int LvCap, int LvBrk, int StarCount) ResolveEquipQualityTier(int qty, int qtyLimit, GameConfigSnapshot cfg)
    {
        var snap = cfg;
        var hasFlood = qtyLimit > snap.Global.DefaultQualityLimit;
        var effectiveQty = Math.Clamp(qty, 1, hasFlood ? Math.Max(snap.Global.DefaultQualityLimit, qtyLimit) : snap.Global.DefaultQualityLimit);

        if (snap.EquipQualityTiers.Count > 0)
        {
            EquipQualityTierRow? best = null;
            foreach (var row in snap.EquipQualityTiers)
            {
                if (row.RequiresLimitFlood && !hasFlood) continue;
                if (effectiveQty >= row.MinQty && effectiveQty <= row.MaxQty)
                {
                    best = row;
                    break;
                }
                if (effectiveQty >= row.MinQty)
                {
                    best = row;
                }
            }
            best ??= snap.EquipQualityTiers[0];
            return (Math.Max(snap.Global.DefaultEquipLvCap, best.EquipLvCap), best.LvBreakIndex, best.StarCount);
        }

        var fallback = DefaultQualityTiers[0];
        foreach (var row in DefaultQualityTiers)
        {
            if (row.ReqFlood && !hasFlood) continue;
            if (effectiveQty >= row.MinQty) fallback = row;
        }
        return (Math.Max(snap.Global.DefaultEquipLvCap, fallback.LvCap), fallback.LvBrk, fallback.Star);
    }

    internal static bool IsRespireMaterialCategory(int categ) => categ is 11 or 12 or 13 or 14 or 16;

    internal static bool IsEnhanceOilCategory(int categ) => categ is 51 or 52 or 53 or 55;

    internal static int ResolveItemQtExp(InventoryInfoData item, GameConfigSnapshot snap)
    {
        var minForQty = EnhanceService.ComputeQualityExp(item.QTY, snap);
        return Math.Max(minForQty, item.QTEXP);
    }

    internal static RespireForgeResultExpData ToEnhanceExpSnapshot(InventoryInfoData item, int fallbackLvCap) => new()
    {
        LV = item.STT?.LV ?? 0,
        EXP = item.STT?.EXP ?? 0,
        LVCAP = Math.Max(fallbackLvCap, item.STT?.LVCAP ?? 0),
        LVBRK = item.STT?.LVBRK ?? 0,
        QTEXP = item.QTEXP,
        QTY = item.QTY
    };

    internal bool IsCompatibleEnhanceOil(InventoryInfoData target, InventoryInfoData mat)
    {
        if (!IsEnhanceOilCategory(mat.CATEG)) return false;
        if (mat.CATEG == (int)AoItemCategory.UniversalOil) return true;
        if (mat.CATEG == (int)AoItemCategory.AccessoryOil) return target.CATEG == (int)AoItemCategory.Accessory;

        var items = _master.GetItemMasterLookup().ByDf;
        if (mat.CATEG == (int)AoItemCategory.ArmorOil)
        {
            var oilGen = items.TryGetValue(mat.DF, out var om) ? om.Gen : mat.DF / 10000;
            return oilGen switch
            {
                5201 => target.CATEG == (int)AoItemCategory.Head,
                5202 => target.CATEG == (int)AoItemCategory.Body,
                _ => target.CATEG is (int)AoItemCategory.Head or (int)AoItemCategory.Body
            };
        }

        if (mat.CATEG == (int)AoItemCategory.WeaponOil)
        {
            if (target.CATEG is not ((int)AoItemCategory.WeaponRight or (int)AoItemCategory.ShieldLeft)) return false;
            var oilKind = items.TryGetValue(mat.DF, out var om) ? om.Gen % 100 : (mat.DF / 10000) % 100;
            var tarKind = items.TryGetValue(target.DF, out var tm) ? tm.Gen % 100 : (target.DF / 10000) % 100;
            return oilKind <= 0 || tarKind <= 0 || oilKind == tarKind;
        }

        return false;
    }

    internal int ComputeForgeFeedExp(InventoryInfoData target, InventoryInfoData mat, GameConfigSnapshot snap)
    {
        if (IsEnhanceOilCategory(mat.CATEG))
        {
            var sizeTier = Math.Clamp(mat.DF % 10, 1, 3);
            var row = snap.EquipEnhanceFeeds.FirstOrDefault(r =>
                r.FeedKind == AoEnhanceFeedKind.Oil
                && (int)r.ItemCateg == mat.CATEG
                && r.SizeTier == sizeTier)
                ?? snap.EquipEnhanceFeeds.FirstOrDefault(r => r.FeedKind == AoEnhanceFeedKind.Oil && r.SizeTier == sizeTier);

            var baseExp = row?.BaseExp ?? (sizeTier switch { 1 => 200, 2 => 800, _ => 3000 });
            var mult = mat.CATEG != (int)AoItemCategory.UniversalOil && row is not null ? row.MatchBonusMultiplier : 1.0;
            return Math.Max(1, (int)Math.Round(baseExp * mult));
        }

        var eqRow = snap.EquipEnhanceFeeds.FirstOrDefault(r => r.FeedKind == AoEnhanceFeedKind.Equip);
        var eqBase = eqRow?.BaseExp ?? snap.Global.ForgeExpPerMaterial;
        var eqPerLv = eqRow?.ExpPerLv ?? 15;
        var matLv = Math.Max(1, mat.STT?.LV ?? 1);
        var raw = eqBase + (matLv - 1) * eqPerLv;
        var eqMult = (mat.DF == target.DF || mat.CATEG == target.CATEG) ? (eqRow?.MatchBonusMultiplier ?? 1.25) : 1.0;
        return Math.Max(1, (int)Math.Round(raw * eqMult));
    }

    internal void NormalizeEnhanceEquipLocked(InventoryInfoData tar, GameConfigSnapshot snap)
    {
        var g = snap.Global;
        var defaultLimit = Math.Max(1, g.DefaultQualityLimit);
        var maxLimit = Math.Max(defaultLimit, g.LimitFloodTargetQualityLimit);
        tar.QTYLM = tar.QTYLM > 0 ? tar.QTYLM : defaultLimit;
        if (PlayerStateStore.IsEquipCategory(tar.CATEG))
        {
            if (tar.QTY > tar.QTYLM)
            {
                tar.QTYLM = Math.Max(tar.QTY, maxLimit);
            }
            tar.QTY = Math.Clamp(tar.QTY, 1, Math.Max(tar.QTYLM, maxLimit));
            tar.QTEXP = ResolveItemQtExp(tar, snap);
            tar.STT ??= new InventoryStatusData { LV = 1 };
            tar.STT.LV = Math.Max(1, tar.STT.LV);
            var (tierCap, tierBrk, _) = EnhanceService.ResolveEquipQualityTier(tar.QTY, tar.QTYLM, snap);
            tar.STT.LVCAP = Math.Max(tar.STT.LVCAP, tierCap);
            tar.STT.LVBRK = Math.Max(tar.STT.LVBRK, tierBrk);
            tar.STT.EXP = Math.Max(tar.STT.EXP, EnhanceService.GetEquipLevelMinExp(tar.STT.LV, snap));
        }
        else
        {
            if (tar.QTY > defaultLimit) tar.QTY = defaultLimit;
            tar.QTYLM = defaultLimit;
            tar.QTEXP = ResolveItemQtExp(tar, snap);
        }
    }

    internal CompositeTargetData BuildCompositeTargetData(InventoryInfoData tar, GameConfigSnapshot snap, bool isRespire)
    {
        var g = snap.Global;
        var lvCoef = new FormulaData { G = g.ForgeExpCoefG, M = g.ForgeExpCoefM, R = g.ForgeExpCoefR, B = g.ForgeExpCoefB };
        var qtyCoef = new FormulaData { G = g.QualityExpCoefG, M = g.QualityExpCoefM, R = g.QualityExpCoefR, B = g.QualityExpCoefB };
        var tarStt = tar.STT ?? new InventoryStatusData();
        var qtyLimit = tar.QTYLM > 0 ? tar.QTYLM : g.DefaultQualityLimit;
        var lvLimit = isRespire
            ? new ForgeLevelInfoData { MIN_LV = 1, MAX_LV = 100 }
            : new ForgeLevelInfoData { MIN_LV = 1, MAX_LV = Math.Max(g.ForgeMaxLv, tarStt.LVCAP) };
        var qtyLvLimit = new ForgeLevelInfoData { MIN_LV = 1, MAX_LV = Math.Max(g.DefaultQualityLimit, isRespire ? 100 : qtyLimit) };

        return new CompositeTargetData
        {
            ID = tar.ID,
            DF = tar.DF,
            CATEG = tar.CATEG,
            QTY = tar.QTY,
            QTYLM = qtyLimit,
            QUA = tar.QUA,
            STT = new CompositeInventoryStatusData
            {
                LV = tarStt.LV,
                LVCAP = isRespire ? 100 : Math.Max(g.DefaultEquipLvCap, tarStt.LVCAP),
                LVBRK = tarStt.LVBRK,
                EXP = tarStt.EXP
            },
            TRT = tar.TRT,
            HLD = tar.HLD,
            EC = tar.EC,
            PLC = tar.PLC,
            NEW = tar.NEW,
            QTEXP = ResolveItemQtExp(tar, snap),
            LV_LIMIT = lvLimit,
            EXP_COEF = isRespire ? qtyCoef : lvCoef,
            LV_LIMIT_FORGE_QTY = qtyLvLimit,
            EXP_COEF_FORGE_QTY = qtyCoef
        };
    }

    internal (bool Allowed, string Reason) CheckLimitFloodEligibilityLocked(PlayerGameState s, InventoryInfoData item, GameConfigSnapshot snap)
    {
        var g = snap.Global;
        if (!PlayerStateStore.IsEquipCategory(item.CATEG)) return (false, _store.L("SRV_MSG_LF_EQUIP_ONLY", "装備品のみ上限突破できます。"));
        var qtyLm = item.QTYLM > 0 ? item.QTYLM : g.DefaultQualityLimit;
        if (qtyLm >= g.LimitFloodTargetQualityLimit) return (false, _store.L("SRV_MSG_LF_MAX", "品質上限はすでに最大です。"));
        if (item.QTY < g.LimitFloodMinQty) return (false, _store.LF("SRV_MSG_LF_MIN_QTY_FMT", "品質{0}以上の装備が必要です。", g.LimitFloodMinQty));
        if ((item.STT?.LV ?? 1) < g.LimitFloodMinLv) return (false, _store.LF("SRV_MSG_LF_MIN_LV_FMT", "装備Lv{0}以上が必要です。", g.LimitFloodMinLv));
        if (item.EC > 0)
        {
            var owner = s.Party.MMB?.FirstOrDefault(m => m.DF == item.EC);
            if (owner is not null && owner.LV < g.LimitFloodMinEquipCharaLv)
            {
                return (false, _store.LF("SRV_MSG_LF_MIN_CLV_FMT", "装備中のキャラがLv{0}未満のため上限突破できません。", g.LimitFloodMinEquipCharaLv));
            }
        }
        return (true, string.Empty);
    }

    internal (int EtherCost, int SpoonCost) ComputeOverwriteCost(int traitId, GameConfigSnapshot snap)
    {
        var g = snap.Global;
        var (metaById, _) = _master.GetTraitMetaLookup();
        var (skillLv, rarity, _, _) = metaById.TryGetValue(traitId, out var m)
            ? m
            : (1, 1, 0, false);
        var points = Math.Max(1, skillLv * rarity);
        var spoon = Math.Max(1, points * g.OverwriteSpoonMultiplier);
        var ether = Math.Max(0, g.OverwriteEtherBase + points * g.OverwriteEtherPerPoint);
        return (ether, spoon);
    }

    public (InventoryListData Inv, WealthListData Wealth) GetForgeSummary(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var inv = _store.BuildFilteredInventoryViewLocked(s,
                it => PlayerStateStore.IsEquipCategory(it.CATEG),
                it => PlayerStateStore.IsEquipCategory(it.CATEG),
                it => PlayerStateStore.IsEquipCategory(it.CATEG));
            return (inv, s.Wealth);
        }
    }

    public CompositeInfoResponseData GetForgeInfo(PlayerAccount acc, long targetId)
    {
        var snap = _store.Config;
        var g = snap.Global;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var tar = (targetId > 0 ? PlayerStateStore.FindItemById(s, targetId) : null)
                ?? s.Inventory.EQU?.FirstOrDefault(x => PlayerStateStore.IsEquipCategory(x.CATEG))
                ?? s.Inventory.RCK?.FirstOrDefault(x => PlayerStateStore.IsEquipCategory(x.CATEG))
                ?? _store.CreateInventoryItem(22, g.DefaultHeroWeaponDf, 20, qty: 60, plc: 3, ec: 1);

            NormalizeEnhanceEquipLocked(tar, snap);

            var mats = new List<CompositeMaterialData>();
            foreach (var item in (s.Inventory.RCK ?? []).Concat(s.Inventory.CON ?? []))
            {
                if (item.ID == tar.ID || item.EC != 0) continue;
                var isEq = PlayerStateStore.IsEquipCategory(item.CATEG);
                if (!isEq && !IsCompatibleEnhanceOil(tar, item)) continue;

                var itemLv = isEq ? Math.Max(1, item.STT?.LV ?? 1) : 1;
                var (itemCap, itemBrk, _) = isEq ? EnhanceService.ResolveEquipQualityTier(item.QTY, item.QTYLM, snap) : (1, 0, 1);
                mats.Add(new CompositeMaterialData
                {
                    DF = item.DF,
                    ID = item.ID,
                    QTY = item.QTY,
                    EXP = ComputeForgeFeedExp(tar, item, snap),
                    BRK = item.DF == tar.DF ? 1 : 0,
                    HLD = item.HLD,
                    STT = new CompositeInventoryStatusData
                    {
                        LV = itemLv,
                        LVCAP = Math.Max(item.STT?.LVCAP ?? 0, itemCap),
                        LVBRK = Math.Max(item.STT?.LVBRK ?? 0, itemBrk),
                        EXP = item.STT?.EXP ?? 0
                    },
                    TRT = item.TRT,
                    QTEXP = ResolveItemQtExp(item, snap),
                    PLC = item.PLC,
                    QTYLM = item.QTYLM > 0 ? item.QTYLM : g.DefaultQualityLimit
                });
            }

            return new CompositeInfoResponseData
            {
                INFO = new CompositeInfoData { MAG = g.ForgeMag, QTLM = g.LimitFloodCost },
                TAR = BuildCompositeTargetData(tar, snap, isRespire: false),
                MAT = mats
            };
        }
    }

    public (int Err, List<PopupInfoData>? Pop, RespireResultData? Result, WealthListData Wealth, InventoryListData Inventory)
        ExecuteForgeEnforce(PlayerAccount acc, ForgeEnforceRequest? req)
    {
        var snap = _store.Config;
        var g = snap.Global;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var tarId = req?.TAR ?? 22;
            var tar = PlayerStateStore.FindItemById(s, tarId);
            if (tar is null || !PlayerStateStore.IsEquipCategory(tar.CATEG))
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_EQUIP", "装備強化"), _store.L("SRV_MSG_ENH_EQUIP_404", "対象の装備が見つかりません。")), null, s.Wealth, s.Inventory);
            }

            NormalizeEnhanceEquipLocked(tar, snap);
            var bf = ToEnhanceExpSnapshot(tar, g.DefaultEquipLvCap);

            var feeds = new List<InventoryInfoData>();
            var seen = new HashSet<long>();
            foreach (var f in req?.EXP ?? [])
            {
                if (f.ID <= 0 || f.ID == tar.ID || !seen.Add(f.ID)) continue;
                var mat = PlayerStateStore.FindItemById(s, f.ID);
                if (mat is null || mat.EC != 0 || mat.HLD != 0) continue;
                if (!PlayerStateStore.IsEquipCategory(mat.CATEG) && !IsCompatibleEnhanceOil(tar, mat)) continue;
                feeds.Add(mat);
            }

            var etherCost = feeds.Sum(m => Math.Clamp(m.STT?.LV ?? 1, 1, 100) * g.ForgeEtherPerFeedLv);
            if (!PlayerStateStore.TrySpendWealthLocked(s, (int)AoWealthType.Ether, etherCost))
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_EQUIP", "装備強化"), _store.L("SRV_MSG_NO_ETHER", "エーテルが不足しています。")), null, s.Wealth, s.Inventory);
            }

            if (feeds.Count > 0)
            {
                var qtyLm = Math.Clamp(tar.QTYLM > 0 ? tar.QTYLM : g.DefaultQualityLimit, 1, 120);
                var addedQtExp = feeds
                    .Where(m => m.DF == tar.DF)
                    .Sum(m => ResolveItemQtExp(m, snap));
                if (addedQtExp > 0)
                {
                    var maxQtExp = EnhanceService.ComputeQualityExp(qtyLm, snap);
                    tar.QTEXP = Math.Min(maxQtExp, Math.Max(tar.QTEXP, EnhanceService.ComputeQualityExp(tar.QTY, snap)) + addedQtExp);
                    tar.QTY = Math.Max(tar.QTY, EnhanceService.ComputeQualityFromExp(tar.QTEXP, qtyLm, snap));
                    var (newCap, newBrk, _) = EnhanceService.ResolveEquipQualityTier(tar.QTY, qtyLm, snap);
                    tar.STT!.LVCAP = Math.Max(tar.STT.LVCAP, newCap);
                    tar.STT.LVBRK = Math.Max(tar.STT.LVBRK, newBrk);
                }

                var addedExp = feeds.Sum(m => ComputeForgeFeedExp(tar, m, snap));
                if (addedExp > 0)
                {
                    var capExp = EnhanceService.GetEquipLevelMinExp(tar.STT!.LVCAP, snap);
                    tar.STT.EXP = Math.Min(capExp, tar.STT.EXP + addedExp);
                    tar.STT.LV = Math.Max(tar.STT.LV, EnhanceService.ComputeEquipLevelFromExp(tar.STT.EXP, tar.STT.LVCAP, snap));
                }

                var feedIds = feeds.Select(x => x.ID).ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => feedIds.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => feedIds.Contains(i.ID));
                _store.SyncInventoryCounts(s.Inventory, s);
            }

            _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.EquipEnhance, 1);
            if (req?.TUTO is { DF: > 0 })
            {
                _store.Db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
            }
            _store.SaveLocked(acc.Id, s);

            var af = ToEnhanceExpSnapshot(tar, g.DefaultEquipLvCap);
            var result = new RespireResultData
            {
                GET = new RespireResultItemData { ID = tar.ID, DF = tar.DF, QTY = tar.QTY, TRT = tar.TRT },
                INFO = new RespireForgeResultData { SUC = 1, MN = etherCost, BF = bf, AF = af }
            };
            return (0, null, result, s.Wealth, s.Inventory);
        }
    }

    public (InventoryListData Inv, WealthListData Wealth) GetRespireSummary(PlayerAccount acc)
    {
        var maxQty = _store.Config.Global.DefaultQualityLimit;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var inv = _store.BuildFilteredInventoryViewLocked(s,
                null,
                it => IsRespireMaterialCategory(it.CATEG) && it.QTY < maxQty,
                it => IsRespireMaterialCategory(it.CATEG) && it.QTY < maxQty);
            return (inv, s.Wealth);
        }
    }

    public CompositeInfoResponseData GetRespireInfo(PlayerAccount acc, long targetId)
    {
        var snap = _store.Config;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var tar = (targetId > 0 ? PlayerStateStore.FindItemById(s, targetId) : null)
                ?? s.Inventory.RCK?.FirstOrDefault(x => IsRespireMaterialCategory(x.CATEG))
                ?? _store.CreateInventoryItem(1, 10490001, 12, qty: 50, plc: 2);

            tar.QTYLM = 100;
            tar.QTEXP = ResolveItemQtExp(tar, snap);

            var mats = new List<CompositeMaterialData>();
            foreach (var item in (s.Inventory.RCK ?? []).Concat(s.Inventory.CON ?? []))
            {
                if (item.ID == tar.ID || item.EC != 0 || item.DF != tar.DF) continue;
                var qte = ResolveItemQtExp(item, snap);
                mats.Add(new CompositeMaterialData
                {
                    DF = item.DF,
                    ID = item.ID,
                    QTY = item.QTY,
                    EXP = qte,
                    BRK = 0,
                    HLD = item.HLD,
                    STT = new CompositeInventoryStatusData { LV = 1, LVCAP = 100, LVBRK = 0, EXP = 0 },
                    TRT = item.TRT,
                    QTEXP = qte,
                    PLC = item.PLC,
                    QTYLM = 100
                });
            }

            return new CompositeInfoResponseData
            {
                INFO = new CompositeInfoData { MAG = 1.0, QTLM = 100 },
                TAR = BuildCompositeTargetData(tar, snap, isRespire: true),
                MAT = mats
            };
        }
    }

    public (int Err, List<PopupInfoData>? Pop, RespireResultData? Result, WealthListData Wealth, InventoryListData Inventory)
        ExecuteRespireFusion(PlayerAccount acc, RespireFusionRequest? req)
    {
        var snap = _store.Config;
        var g = snap.Global;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var tar = req is { BASE: > 0 } ? PlayerStateStore.FindItemById(s, req.BASE) : null;
            if (tar is null || !IsRespireMaterialCategory(tar.CATEG))
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_MAT", "材料強化"), _store.L("SRV_MSG_ENH_ITEM_404", "対象のアイテムが見つかりません。")), null, s.Wealth, s.Inventory);
            }
            if (tar.QTY >= g.DefaultQualityLimit)
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_MAT", "材料強化"), _store.L("SRV_MSG_ENH_QTY_MAX", "品質はすでに上限です。")), null, s.Wealth, s.Inventory);
            }

            tar.QTYLM = g.DefaultQualityLimit;
            tar.QTEXP = ResolveItemQtExp(tar, snap);
            var bf = ToEnhanceExpSnapshot(tar, 0);

            var feeds = new List<InventoryInfoData>();
            var seen = new HashSet<long>();
            foreach (var f in req?.MAT ?? [])
            {
                if (f.ID <= 0 || f.ID == tar.ID || !seen.Add(f.ID)) continue;
                var mat = PlayerStateStore.FindItemById(s, f.ID);
                if (mat is null || mat.DF != tar.DF || mat.EC != 0 || mat.HLD != 0) continue;
                feeds.Add(mat);
            }
            if (feeds.Count == 0)
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_MAT", "材料強化"), _store.L("SRV_MSG_ENH_NO_MAT", "強化素材が選択されていません。")), null, s.Wealth, s.Inventory);
            }

            var addedQtExp = feeds.Sum(m => ResolveItemQtExp(m, snap));
            var etherCost = (addedQtExp / Math.Max(1, g.RespireEtherDivisor)) + g.RespireEtherBase;
            if (!PlayerStateStore.TrySpendWealthLocked(s, (int)AoWealthType.Ether, etherCost))
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_MAT", "材料強化"), _store.L("SRV_MSG_NO_ETHER", "エーテルが不足しています。")), null, s.Wealth, s.Inventory);
            }

            var maxQtExp = EnhanceService.ComputeQualityExp(g.DefaultQualityLimit, snap);
            tar.QTEXP = Math.Min(maxQtExp, tar.QTEXP + addedQtExp);
            tar.QTY = Math.Max(tar.QTY, EnhanceService.ComputeQualityFromExp(tar.QTEXP, g.DefaultQualityLimit, snap));
            tar.QUA = PlayerStateStore.ResolveFairyToolMaxUses(tar.DF, tar.QTY, snap);

            var feedIds = feeds.Select(x => x.ID).ToHashSet();
            s.Inventory.RCK?.RemoveAll(i => feedIds.Contains(i.ID));
            s.Inventory.CON?.RemoveAll(i => feedIds.Contains(i.ID));
            _store.SyncInventoryCounts(s.Inventory, s);
            _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.EquipEnhance, 1);
            _store.SaveLocked(acc.Id, s);

            var af = ToEnhanceExpSnapshot(tar, 0);
            var result = new RespireResultData
            {
                GET = new RespireResultItemData { ID = tar.ID, DF = tar.DF, QTY = tar.QTY, TRT = tar.TRT },
                INFO = new RespireForgeResultData { SUC = 1, MN = etherCost, BF = bf, AF = af }
            };
            return (0, null, result, s.Wealth, s.Inventory);
        }
    }

    public (InventoryListData Inv, WealthListData Wealth) GetOverwriteSummary(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var inv = _store.BuildFilteredInventoryViewLocked(s,
                it => PlayerStateStore.IsEquipCategory(it.CATEG),
                it => PlayerStateStore.IsEquipCategory(it.CATEG),
                it => PlayerStateStore.IsEquipCategory(it.CATEG));
            return (inv, s.Wealth);
        }
    }

    public (OverwritePickTraitData Data, InventoryListData Inv, WealthListData Wealth) PickOverwriteTrait(PlayerAccount acc, long targetId)
    {
        var snap = _store.Config;
        var (_, equipValidIds) = _master.GetTraitMetaLookup();
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            bool IsTraitFeed(InventoryInfoData it) => it.ID != targetId && it.TRT > 0 && it.EC == 0;
            var traitInv = _store.BuildFilteredInventoryViewLocked(s, null, IsTraitFeed, IsTraitFeed);

            var costs = new Dictionary<string, List<OverwriteWealthAmountData>>();
            foreach (var it in (traitInv.RCK ?? []).Concat(traitInv.CON ?? []))
            {
                var (etherCost, spoonCost) = ComputeOverwriteCost(it.TRT, snap);
                costs[it.ID.ToString()] =
                [
                    new OverwriteWealthAmountData { TYPE = (int)AoWealthType.Ether, AMOUNT = etherCost },
                    new OverwriteWealthAmountData { TYPE = (int)AoWealthType.FairySpoon, AMOUNT = spoonCost }
                ];
            }

            var data = new OverwritePickTraitData
            {
                WTH_COSTS = costs,
                ENABLED_TRT = [.. equipValidIds]
            };
            return (data, traitInv, s.Wealth);
        }
    }

    public (int Err, List<PopupInfoData>? Pop, OverwriteExecuteData? Data, WealthListData Wealth, InventoryListData Inv)
        ExecuteOverwrite(PlayerAccount acc, OverwriteExecuteRequest? req)
    {
        var snap = _store.Config;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var baseItem = req is { BASE: > 0 } ? PlayerStateStore.FindItemById(s, req.BASE) : null;
            var matItem = req is { MAT: > 0 } ? PlayerStateStore.FindItemById(s, req.MAT) : null;
            if (baseItem is null || !PlayerStateStore.IsEquipCategory(baseItem.CATEG))
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_TRAIT", "特性変更"), _store.L("SRV_MSG_ENH_EQUIP_404", "対象の装備が見つかりません。")), null, s.Wealth, s.Inventory);
            }
            if (matItem is null || matItem.ID == baseItem.ID || matItem.TRT <= 0 || matItem.EC != 0 || matItem.HLD != 0)
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_TRAIT", "特性変更"), _store.L("SRV_MSG_ENH_NO_USABLE_MAT", "使用できる素材が見つかりません。")), null, s.Wealth, s.Inventory);
            }

            var (etherCost, spoonCost) = ComputeOverwriteCost(matItem.TRT, snap);
            if (PlayerStateStore.GetWealthAmountLocked(s, (int)AoWealthType.Ether) < etherCost)
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_TRAIT", "特性変更"), _store.L("SRV_MSG_NO_ETHER", "エーテルが不足しています。")), null, s.Wealth, s.Inventory);
            }
            if (PlayerStateStore.GetWealthAmountLocked(s, (int)AoWealthType.FairySpoon) < spoonCost)
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_TRAIT", "特性変更"), _store.L("SRV_MSG_NO_SPOON", "妖精スプーンが不足しています。")), null, s.Wealth, s.Inventory);
            }

            PlayerStateStore.TrySpendWealthLocked(s, (int)AoWealthType.Ether, etherCost);
            PlayerStateStore.TrySpendWealthLocked(s, (int)AoWealthType.FairySpoon, spoonCost);

            baseItem.TRT = matItem.TRT;
            s.Inventory.RCK?.RemoveAll(i => i.ID == matItem.ID);
            s.Inventory.CON?.RemoveAll(i => i.ID == matItem.ID);
            _store.SyncInventoryCounts(s.Inventory, s);
            _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.EquipEnhance, 1);
            _store.SaveLocked(acc.Id, s);

            return (0, null, new OverwriteExecuteData { OVERWRITTEN = baseItem }, s.Wealth, s.Inventory);
        }
    }

    public (InventoryListData Inv, WealthListData Wealth) GetForgeQualitySummary(PlayerAccount acc)
    {
        var snap = _store.Config;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            bool Eligible(InventoryInfoData it) => CheckLimitFloodEligibilityLocked(s, it, snap).Allowed;
            var inv = _store.BuildFilteredInventoryViewLocked(s, Eligible, Eligible, Eligible);
            return (inv, s.Wealth);
        }
    }

    public CompositeInfoResponseData GetForgeQualityInfo(PlayerAccount acc, long targetId)
    {
        var snap = _store.Config;
        var g = snap.Global;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var tar = (targetId > 0 ? PlayerStateStore.FindItemById(s, targetId) : null)
                ?? s.Inventory.EQU?.FirstOrDefault(x => PlayerStateStore.IsEquipCategory(x.CATEG))
                ?? s.Inventory.RCK?.FirstOrDefault(x => PlayerStateStore.IsEquipCategory(x.CATEG))
                ?? _store.CreateInventoryItem(22, g.DefaultHeroWeaponDf, 20, qty: 100, plc: 3, ec: 1);

            NormalizeEnhanceEquipLocked(tar, snap);
            return new CompositeInfoResponseData
            {
                INFO = new CompositeInfoData { MAG = g.ForgeMag, QTLM = g.LimitFloodCost },
                TAR = BuildCompositeTargetData(tar, snap, isRespire: false),
                MAT = []
            };
        }
    }

    public (int Err, List<PopupInfoData>? Pop, RespireResultData? Result, WealthListData Wealth, InventoryListData Inventory)
        ExecuteForgeQualityEnforce(PlayerAccount acc, long targetId)
    {
        var snap = _store.Config;
        var g = snap.Global;
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var tar = targetId > 0 ? PlayerStateStore.FindItemById(s, targetId) : null;
            if (tar is null)
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_LIMIT", "品質上限突破"), _store.L("SRV_MSG_ENH_EQUIP_404", "対象の装備が見つかりません。")), null, s.Wealth, s.Inventory);
            }

            var (allowed, reason) = CheckLimitFloodEligibilityLocked(s, tar, snap);
            if (!allowed)
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_LIMIT", "品質上限突破"), reason), null, s.Wealth, s.Inventory);
            }
            if (!PlayerStateStore.TrySpendWealthLocked(s, (int)AoWealthType.LimitFlood, g.LimitFloodCost))
            {
                return (1, PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_ENH_LIMIT", "品質上限突破"), _store.L("SRV_MSG_ENH_NO_LF", "リミットフラッドが不足しています。")), null, s.Wealth, s.Inventory);
            }

            NormalizeEnhanceEquipLocked(tar, snap);
            var bf = ToEnhanceExpSnapshot(tar, g.DefaultEquipLvCap);
            tar.QTYLM = g.LimitFloodTargetQualityLimit;
            _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.EquipEnhance, 1);
            _store.SaveLocked(acc.Id, s);

            var af = ToEnhanceExpSnapshot(tar, g.DefaultEquipLvCap);
            var result = new RespireResultData
            {
                GET = new RespireResultItemData { ID = tar.ID, DF = tar.DF, QTY = tar.QTY, TRT = tar.TRT },
                INFO = new RespireForgeResultData { SUC = 1, MN = g.LimitFloodCost, BF = bf, AF = af }
            };
            return (0, null, result, s.Wealth, s.Inventory);
        }
    }
}
