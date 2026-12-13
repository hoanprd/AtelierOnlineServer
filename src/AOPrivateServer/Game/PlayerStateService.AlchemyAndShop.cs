using AOPrivateServer.Config;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed partial class PlayerStateService
{
    #region Alchemy & Forge

    public RecipeListData GetRecipes(PlayerAccount acc)
    {
        lock (_lock) return new RecipeListData { RCP = [.. GetOrLoadLocked(acc).Recipes] };
    }

    public AlchemyConfirmData ConfirmAlchemy(AlchemyConfirmRequest? req)
    {
        var g = Config.Global;
        var recipeDf = req?.DF > 0 ? req.DF : 10490001;
        return new AlchemyConfirmData
        {
            GET = new AlchemyConfirmItemData
            {
                ID = 0,
                DF = recipeDf,
                QTY = g.AlchemyDefaultQty,
                TRC = [new CandidateSkillData { DF = g.AlchemyDefaultConfirmSkill, LW = 0, EV = 0, LWP = string.Empty }],
                EQU = new ItemParamData()
            }
        };
    }

    public (AlchemyAlterData Data, AlchemyUserInfoData Alc, InventoryListData InvAdd, InventoryListData FullInv)
        ExecuteAlchemy(PlayerAccount acc, AlchemyAlterRequest? req)
    {
        var g = Config.Global;
        var recipeDf = req?.DF > 0 ? req.DF : 10490001;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (req?.MAT is { Length: > 0 })
            {
                var matIds = req.MAT.Select(m => m.ID).ToHashSet();
                s.Inventory.CON?.RemoveAll(i => matIds.Contains(i.ID));
                s.Inventory.RCK?.RemoveAll(i => matIds.Contains(i.ID));
            }
            if (req?.FREE > 0)
            {
                s.Inventory.CON?.RemoveAll(i => i.ID == req.FREE);
                s.Inventory.RCK?.RemoveAll(i => i.ID == req.FREE);
            }

            var categ = GetItemCategory(recipeDf);
            var crafted = CreateInventoryItem(++s.NextItemId, recipeDf, categ, qty: g.AlchemyDefaultQty, plc: 2);
            s.Inventory.RCK ??= [];
            s.Inventory.RCK.Add(crafted);

            s.Alchemy.EXP += g.AlchemyExpPerCraft;
            while (s.Alchemy.EXP >= s.Alchemy.EXN)
            {
                s.Alchemy.EXP -= s.Alchemy.EXN;
                s.Alchemy.LV++;
                s.Alchemy.EXN = Math.Max(1, s.Alchemy.LV * g.AlchemyNextExpMultiplier);
            }

            var rcp = s.Recipes.FirstOrDefault(r => r.DF == recipeDf);
            if (rcp is not null)
            {
                rcp.NUM++;
                rcp.NEW = 0;
            }

            if (req?.TUTO is { DF: > 0 })
            {
                _db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
            }

            SaveLocked(acc.Id, s);
            return (
                new AlchemyAlterData { GRT = 0, RNK_PT = 0 },
                s.Alchemy,
                MakeInvAdd(crafted),
                s.Inventory
            );
        }
    }

    public CompositeInfoResponseData GetForgeInfo(PlayerAccount acc, long targetId)
    {
        var g = Config.Global;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var tar = (targetId > 0 ? FindItemById(s, targetId) : null)
                ?? s.Inventory.EQU?.FirstOrDefault(x => x.EC == 1 && x.CATEG == 20)
                ?? s.Inventory.RCK?.FirstOrDefault(x => IsEquipCategory(x.CATEG))
                ?? CreateInventoryItem(22, g.DefaultHeroWeaponDf, 20, qty: 60, plc: 3, ec: 1);

            var mats = new List<CompositeMaterialData>();
            foreach (var item in (s.Inventory.RCK ?? []).Concat(s.Inventory.CON ?? []))
            {
                if (item.ID == tar.ID || !IsEquipCategory(item.CATEG)) continue;
                var stt = item.STT ?? new InventoryStatusData { LV = 1, LVCAP = g.DefaultEquipLvCap, LVBRK = 0, EXP = 0 };
                mats.Add(new CompositeMaterialData
                {
                    DF = item.DF,
                    ID = item.ID,
                    QTY = item.QTY,
                    EXP = g.ForgeExpPerMaterial,
                    BRK = 1,
                    HLD = item.HLD,
                    STT = new CompositeInventoryStatusData { LV = stt.LV, LVCAP = stt.LVCAP, LVBRK = stt.LVBRK, EXP = stt.EXP },
                    TRT = item.TRT,
                    QTEXP = item.QTEXP,
                    PLC = item.PLC,
                    QTYLM = item.QTYLM
                });
            }

            var tarStt = tar.STT ?? new InventoryStatusData { LV = 1, LVCAP = g.DefaultEquipLvCap, LVBRK = 0, EXP = 0 };
            var expCoef = new FormulaData { G = g.ForgeExpCoefG, M = g.ForgeExpCoefM, R = g.ForgeExpCoefR, B = g.ForgeExpCoefB };
            var lvLim = new ForgeLevelInfoData { MIN_LV = 1, MAX_LV = g.ForgeMaxLv };
            return new CompositeInfoResponseData
            {
                INFO = new CompositeInfoData { MAG = g.ForgeMag, QTLM = g.DefaultQualityLimit },
                TAR = new CompositeTargetData
                {
                    ID = tar.ID,
                    DF = tar.DF,
                    CATEG = tar.CATEG,
                    QTY = tar.QTY,
                    QTYLM = tar.QTYLM,
                    QUA = tar.QUA,
                    STT = new CompositeInventoryStatusData { LV = tarStt.LV, LVCAP = Math.Max(g.ForgeDefaultLvCap, tarStt.LVCAP), LVBRK = tarStt.LVBRK, EXP = tarStt.EXP },
                    TRT = tar.TRT,
                    HLD = tar.HLD,
                    EC = tar.EC,
                    PLC = tar.PLC,
                    NEW = tar.NEW,
                    QTEXP = tar.QTEXP,
                    LV_LIMIT = lvLim,
                    EXP_COEF = expCoef,
                    LV_LIMIT_FORGE_QTY = lvLim,
                    EXP_COEF_FORGE_QTY = expCoef
                },
                MAT = mats
            };
        }
    }

    public (RespireResultData Result, WealthListData Wealth, InventoryListData Inventory)
        ExecuteForgeEnforce(PlayerAccount acc, ForgeEnforceRequest? req)
    {
        var g = Config.Global;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var tarId = req?.TAR ?? 22;
            var tar = FindItemById(s, tarId)
                ?? s.Inventory.EQU?.FirstOrDefault()
                ?? CreateInventoryItem(22, g.DefaultHeroWeaponDf, 20, qty: 60, plc: 3, ec: 1);

            tar.STT ??= new InventoryStatusData { LV = 1, LVCAP = g.ForgeDefaultLvCap, LVBRK = 0, EXP = 0 };
            var bf = new RespireForgeResultExpData
            {
                LV = tar.STT.LV,
                EXP = tar.STT.EXP,
                LVCAP = Math.Max(g.ForgeDefaultLvCap, tar.STT.LVCAP),
                LVBRK = tar.STT.LVBRK,
                QTEXP = tar.QTEXP,
                QTY = tar.QTY
            };

            var feedCount = req?.EXP?.Length ?? 0;
            if (req?.EXP is { Length: > 0 })
            {
                var feedIds = req.EXP.Select(f => f.ID).ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => feedIds.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => feedIds.Contains(i.ID));
            }

            tar.STT.LV += Math.Max(1, feedCount);
            tar.STT.EXP += g.ForgeExpPerMaterial * Math.Max(1, feedCount);
            tar.STT.LVCAP = Math.Max(g.ForgeDefaultLvCap, tar.STT.LVCAP);
            AddWealthLocked(s, df: 1, delta: -g.ForgeColeCost);

            if (req?.TUTO is { DF: > 0 })
            {
                _db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
            }

            SaveLocked(acc.Id, s);

            var af = new RespireForgeResultExpData
            {
                LV = tar.STT.LV,
                EXP = tar.STT.EXP,
                LVCAP = tar.STT.LVCAP,
                LVBRK = tar.STT.LVBRK,
                QTEXP = tar.QTEXP,
                QTY = tar.QTY
            };
            var result = new RespireResultData
            {
                GET = new RespireResultItemData { ID = tar.ID, DF = tar.DF, QTY = tar.QTY, TRT = tar.TRT },
                INFO = new RespireForgeResultData { SUC = 1, MN = g.ForgeColeCost, BF = bf, AF = af }
            };
            return (result, s.Wealth, s.Inventory);
        }
    }

    #endregion

    #region Gacha

    public GachaInfoListData GetGachaInfo()
    {
        var banners = Config.GachaBanners;
        return new GachaInfoListData
        {
            CTG = banners
                .GroupBy(b => (b.CategoryNo, b.CategoryName))
                .OrderBy(grp => grp.Key.CategoryNo)
                .Select(grp => new GachaInfoData
                {
                    NO = grp.Key.CategoryNo,
                    NAME = grp.Key.CategoryName,
                    LIST = grp.Select(b => new GachaDataItem
                    {
                        DF = b.GachaDf,
                        CATEG = b.Categ,
                        ICON = b.Icon,
                        IMG = b.Img,
                        NAME = b.Name,
                        DESC = b.Desc,
                        BNR = new ShopBannerData { IMG = b.BannerImg, URL = string.Empty, ATTRS = [] },
                        BNR_L = new ShopBannerData { IMG = b.BannerImg, URL = string.Empty, ATTRS = [] },
                        MRK = new GachaEventInfoData { SALE = 0, EVE = 0 },
                        PRD = new GachaProductionInfoData { STA = string.Empty, END = string.Empty },
                        LMT = new GachaLimitInfoData(),
                        PRC = [new GachaPriceInfoData { DF = (int)b.PriceWealthDf, CNT_1 = b.Price1, CNT_10 = b.Price10, CNT_P = b.PriceP }],
                        SELL =
                        [
                            new GachaSellInfoData
                            {
                                SELLID = b.SellId,
                                SELLGRPID = b.SellGrpId,
                                WTHDF = (int)b.PriceWealthDf,
                                PAYONLY = 0,
                                WTHCNT = b.Price1,
                                LOTCNT = b.LotCount
                            }
                        ],
                        DISPORDER = b.DispOrder
                    }).ToArray()
                }).ToList()
        };
    }

    public ShopGachaShowData GetGachaShow()
    {
        var pickups = Config.GachaPools.Where(p => p.IsPickup).ToList();
        if (pickups.Count == 0 && Config.GachaPools.Count > 0)
        {
            pickups = [Config.GachaPools[0]];
        }
        return new ShopGachaShowData
        {
            PKU = new GachaShowPickupInfoData
            {
                CRD = [],
                CHR = [],
                ITM = pickups.Select(p => new GachaShowItemData
                {
                    DF = p.ItemDf,
                    QTY = p.Qty,
                    TRT = p.TraitId > 0 ? [p.TraitId] : [],
                    LV = p.Lv
                }).ToList()
            },
            BENEINFO = []
        };
    }

    public (ShopGachaLotData Lot, InventoryListData InvAdd, WealthListData Wealth, InventoryListData FullInv)
        ExecuteGachaLot(PlayerAccount acc, int count = 1, int gachaDf = 10000)
    {
        var snap = Config;
        var banner = snap.GachaBanners.FirstOrDefault(b => b.GachaDf == gachaDf) ?? snap.GachaBanners.FirstOrDefault();
        var pool = snap.GachaPools.Where(p => p.GachaDf == (banner?.GachaDf ?? 10000) || p.GachaDf == 0).ToList();
        if (pool.Count == 0)
        {
            pool = [new GachaPoolRow(10000, snap.Global.DefaultHeroWeaponDf, 100, 60, 90358, 2, 1, 0, true)];
        }
        var weightedPool = pool.Select((p, idx) => (idx, p.Weight)).ToArray();

        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var n = Math.Clamp(count, 1, 10);
            var lots = new List<GachaLotResultData>();
            var added = new List<InventoryInfoData>();

            for (var i = 1; i <= n; i++)
            {
                var entry = pool[PickWeightedId(weightedPool, fallback: 0)];
                var item = CreateInventoryItem(
                    ++s.NextItemId,
                    entry.ItemDf,
                    GetItemCategory(entry.ItemDf),
                    qty: entry.Qty,
                    plc: 2,
                    qtExp: entry.QtExp,
                    trt: entry.TraitId);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(item);
                added.Add(item);
                lots.Add(new GachaLotResultData
                {
                    NO = i,
                    DF = entry.ItemDf,
                    NEW = 1,
                    GRD = entry.Grade,
                    WTH = 0,
                    ID = item.ID,
                    QTY = entry.Qty,
                    TRT = entry.TraitId,
                    LV = entry.Lv,
                    MAT = []
                });
            }

            SaveLocked(acc.Id, s);
            var data = new ShopGachaLotData
            {
                PRC = [new GachaLotPriceInfoData { DF = (int)(banner?.PriceWealthDf ?? AoWealthType.Cole), CNT = count >= 10 ? (banner?.Price10 ?? 0) : (banner?.Price1 ?? 0) }],
                LOT = lots,
                BEN = []
            };
            return (data, MakeInvAdd([.. added]), s.Wealth, s.Inventory);
        }
    }

    #endregion

    public OverwritePickTraitData PickOverwriteTrait(PlayerAccount acc, long itemId)
    {
        var g = Config.Global;
        return new()
        {
            WTH_COSTS = new Dictionary<string, List<OverwriteWealthAmountData>>
            {
                ["1"] = [new OverwriteWealthAmountData { TYPE = 1, AMOUNT = g.OverwriteColeCost }]
            },
            ENABLED_TRT = [.. g.OverwriteEnabledTraits]
        };
    }

    public (OverwriteExecuteData Data, WealthListData Wealth, InventoryListData Inv) ExecuteOverwrite(PlayerAccount acc, OverwriteExecuteRequest? req)
    {
        var g = Config.Global;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var baseItem = req is not null ? FindItemById(s, req.BASE) : null;
            var matItem = req is not null ? FindItemById(s, req.MAT) : null;
            if (baseItem is not null && matItem is not null)
            {
                baseItem.TRT = matItem.TRT;
                s.Inventory.RCK?.RemoveAll(i => i.ID == matItem.ID);
                s.Inventory.CON?.RemoveAll(i => i.ID == matItem.ID);
                AddWealthLocked(s, df: 1, delta: -g.OverwriteColeCost);
                SaveLocked(acc.Id, s);
            }
            return (new OverwriteExecuteData { OVERWRITTEN = baseItem }, s.Wealth, s.Inventory);
        }
    }

    public (RespireResultData Result, WealthListData Wealth, InventoryListData Inventory) ExecuteForgeQualityEnforce(PlayerAccount acc, long targetId)
    {
        var g = Config.Global;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var tar = (targetId > 0 ? FindItemById(s, targetId) : null)
                ?? s.Inventory.EQU?.FirstOrDefault()
                ?? CreateInventoryItem(22, g.DefaultHeroWeaponDf, 20, qty: 60, plc: 3, ec: 1);
            tar.STT ??= new InventoryStatusData { LV = 1, LVCAP = g.ForgeDefaultLvCap, LVBRK = 0, EXP = 0 };
            var bf = new RespireForgeResultExpData { LV = tar.STT.LV, EXP = tar.STT.EXP, LVCAP = Math.Max(g.ForgeDefaultLvCap, tar.STT.LVCAP), LVBRK = tar.STT.LVBRK, QTEXP = tar.QTEXP, QTY = tar.QTY };
            tar.QTY = Math.Min(tar.QTYLM > 0 ? tar.QTYLM : g.DefaultQualityLimit, tar.QTY + g.ForgeQualityStep);
            tar.QTEXP += g.ForgeQualityExpStep;
            AddWealthLocked(s, df: 1, delta: -g.ForgeColeCost);
            SaveLocked(acc.Id, s);
            var af = new RespireForgeResultExpData { LV = tar.STT.LV, EXP = tar.STT.EXP, LVCAP = tar.STT.LVCAP, LVBRK = tar.STT.LVBRK, QTEXP = tar.QTEXP, QTY = tar.QTY };
            return (new RespireResultData
            {
                GET = new RespireResultItemData { ID = tar.ID, DF = tar.DF, QTY = tar.QTY, TRT = tar.TRT },
                INFO = new RespireForgeResultData { SUC = 1, MN = g.ForgeColeCost, BF = bf, AF = af }
            }, s.Wealth, s.Inventory);
        }
    }

    private static ShopComItemInfoData ToShopItemData(ShopCatalogRow e) => new()
    {
        DF = e.ShopDf,
        CATEG = e.CategNo,
        ICON = e.ItemDf,
        IMG = string.Empty,
        NAME = e.Name,
        KANA = e.Kana,
        DESC = e.Desc,
        BNR = new ShopBannerData { ATTRS = [] },
        BNR_L = new ShopBannerData { ATTRS = [] },
        MRK = new ShopEventInfoData(),
        PRD = new ShopProductionInfoData(),
        LMT = new ShopLimitInfoData(),
        PRC = [new ShopPriceInfoData { DF = (int)e.PriceWealthDf, CNT = e.PriceAmount }],
        SELL = [new ShopSellInfoData { SELLID = e.ShopDf, SELLGRPID = e.ShopDf, WTHDF = (int)e.PriceWealthDf, PAYONLY = 0, WTHCNT = e.PriceAmount, LMT = [new ShopLimitTypeInfoData { TYPE = 0, INFO = new ShopLimitInfoData() }] }]
    };

    private static ShopComDetailData ToShopDetailData(ShopCatalogRow e) => new()
    {
        ITM = [new ShopComDetailItemData { DF = e.ItemDf, CNT = e.Count, QTY = e.Qty, TRT = 0, LV = 1 }],
        WTH = []
    };

    public ShopComInfoListData GetShopComInfo()
    {
        var snap = Config;
        return new()
        {
            CTG = snap.ShopCategories.Select(c => new ShopComInfoData
            {
                NO = c.No,
                NAME = c.Name,
                LIST = snap.ShopCatalog.Where(x => x.CategNo == c.No).Select(ToShopItemData).ToArray()
            }).ToList()
        };
    }

    public ShopComDetailData GetShopComDetail(int shopDf)
    {
        var catalog = Config.ShopCatalog;
        var entry = catalog.FirstOrDefault(x => x.ShopDf == shopDf) ?? catalog[0];
        return ToShopDetailData(entry);
    }

    public ShopComDetailInfoListData GetShopComSummary(List<int>? shopDfs)
    {
        var catalog = Config.ShopCatalog;
        var entries = shopDfs is { Count: > 0 }
            ? shopDfs.Select(df => catalog.FirstOrDefault(x => x.ShopDf == df)).Where(x => x is not null).Cast<ShopCatalogRow>()
            : catalog;
        return new ShopComDetailInfoListData
        {
            SDIL = entries.Select(e => new ShopComDetailInfoEntryData { DF = e.ShopDf, SCD = ToShopDetailData(e) }).ToList()
        };
    }

    public (ShopBuyData Data, InventoryListData InvAdd, InventoryListData FullInv, WealthListData Wealth)
        BuyShopComItem(PlayerAccount acc, int shopDf, int sellId)
    {
        var catalog = Config.ShopCatalog;
        var entry = catalog.FirstOrDefault(x => x.ShopDf == shopDf)
            ?? catalog.FirstOrDefault(x => x.ShopDf == sellId)
            ?? catalog[0];
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var priceWthDf = (int)entry.PriceWealthDf;
            var bal = s.Wealth.LIST?.FirstOrDefault(w => w.DF == priceWthDf)?.CHG.GVN ?? 0;
            if (bal >= entry.PriceAmount)
            {
                AddWealthLocked(s, df: priceWthDf, delta: -entry.PriceAmount);
            }
            var added = new List<InventoryInfoData>();
            var getItems = new List<ShopBuyGetItemData>();
            for (var i = 0; i < Math.Max(1, entry.Count); i++)
            {
                var item = CreateInventoryItem(++s.NextItemId, entry.ItemDf, GetItemCategory(entry.ItemDf), qty: entry.Qty, plc: 2, qtExp: entry.QtExp);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(item);
                added.Add(item);
                getItems.Add(new ShopBuyGetItemData { ID = item.ID, DF = item.DF, QTY = item.QTY, TRT = item.TRT, CNT = 1 });
            }
            SyncInventoryCounts(s.Inventory);
            SaveLocked(acc.Id, s);
            return (new ShopBuyData { GET = [.. getItems] }, MakeInvAdd([.. added]), s.Inventory, s.Wealth);
        }
    }
}
