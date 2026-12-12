using System.Collections.Concurrent;
using System.Text.Json;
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
        var recipeDf = req?.DF > 0 ? req.DF : 10490001;
        return new AlchemyConfirmData
        {
            GET = new AlchemyConfirmItemData
            {
                ID = 0,
                DF = recipeDf,
                QTY = 50,
                TRC = [new CandidateSkillData { DF = 300102, LW = 0, EV = 0, LWP = string.Empty }],
                EQU = new ItemParamData()
            }
        };
    }

    public (AlchemyAlterData Data, AlchemyUserInfoData Alc, InventoryListData InvAdd, InventoryListData FullInv)
        ExecuteAlchemy(PlayerAccount acc, AlchemyAlterRequest? req)
    {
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
            var crafted = CreateInventoryItem(++s.NextItemId, recipeDf, categ, qty: 50, plc: 2);
            s.Inventory.RCK ??= [];
            s.Inventory.RCK.Add(crafted);

            s.Alchemy.EXP += 2;
            while (s.Alchemy.EXP >= s.Alchemy.EXN)
            {
                s.Alchemy.EXP -= s.Alchemy.EXN;
                s.Alchemy.LV++;
                s.Alchemy.EXN = s.Alchemy.LV * 3;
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
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var tar = (targetId > 0 ? FindItemById(s, targetId) : null)
                ?? s.Inventory.EQU?.FirstOrDefault(x => x.EC == 1 && x.CATEG == 20)
                ?? s.Inventory.RCK?.FirstOrDefault(x => IsEquipCategory(x.CATEG))
                ?? CreateInventoryItem(22, 20090001, 20, qty: 60, plc: 3, ec: 1);

            var mats = new List<CompositeMaterialData>();
            foreach (var item in (s.Inventory.RCK ?? []).Concat(s.Inventory.CON ?? []))
            {
                if (item.ID == tar.ID || !IsEquipCategory(item.CATEG)) continue;
                var stt = item.STT ?? new InventoryStatusData { LV = 1, LVCAP = 10, LVBRK = 0, EXP = 0 };
                mats.Add(new CompositeMaterialData
                {
                    DF = item.DF,
                    ID = item.ID,
                    QTY = item.QTY,
                    EXP = 30,
                    BRK = 1,
                    HLD = item.HLD,
                    STT = new CompositeInventoryStatusData { LV = stt.LV, LVCAP = stt.LVCAP, LVBRK = stt.LVBRK, EXP = stt.EXP },
                    TRT = item.TRT,
                    QTEXP = item.QTEXP,
                    PLC = item.PLC,
                    QTYLM = item.QTYLM
                });
            }

            var tarStt = tar.STT ?? new InventoryStatusData { LV = 1, LVCAP = 10, LVBRK = 0, EXP = 0 };
            return new CompositeInfoResponseData
            {
                INFO = new CompositeInfoData { MAG = 1.0, QTLM = 100 },
                TAR = new CompositeTargetData
                {
                    ID = tar.ID,
                    DF = tar.DF,
                    CATEG = tar.CATEG,
                    QTY = tar.QTY,
                    QTYLM = tar.QTYLM,
                    QUA = tar.QUA,
                    STT = new CompositeInventoryStatusData { LV = tarStt.LV, LVCAP = Math.Max(25, tarStt.LVCAP), LVBRK = tarStt.LVBRK, EXP = tarStt.EXP },
                    TRT = tar.TRT,
                    HLD = tar.HLD,
                    EC = tar.EC,
                    PLC = tar.PLC,
                    NEW = tar.NEW,
                    QTEXP = tar.QTEXP,
                    LV_LIMIT = new ForgeLevelInfoData { MIN_LV = 1, MAX_LV = 60 },
                    EXP_COEF = new FormulaData { G = 3.0, M = 20000, R = 60, B = 10 },
                    LV_LIMIT_FORGE_QTY = new ForgeLevelInfoData { MIN_LV = 1, MAX_LV = 60 },
                    EXP_COEF_FORGE_QTY = new FormulaData { G = 3.0, M = 20000, R = 60, B = 10 }
                },
                MAT = mats
            };
        }
    }

    public (RespireResultData Result, WealthListData Wealth, InventoryListData Inventory)
        ExecuteForgeEnforce(PlayerAccount acc, ForgeEnforceRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var tarId = req?.TAR ?? 22;
            var tar = FindItemById(s, tarId)
                ?? s.Inventory.EQU?.FirstOrDefault()
                ?? CreateInventoryItem(22, 20090001, 20, qty: 60, plc: 3, ec: 1);

            tar.STT ??= new InventoryStatusData { LV = 1, LVCAP = 25, LVBRK = 0, EXP = 0 };
            var bf = new RespireForgeResultExpData
            {
                LV = tar.STT.LV,
                EXP = tar.STT.EXP,
                LVCAP = Math.Max(25, tar.STT.LVCAP),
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
            tar.STT.EXP += 30 * Math.Max(1, feedCount);
            tar.STT.LVCAP = Math.Max(25, tar.STT.LVCAP);
            AddWealthLocked(s, df: 1, delta: -100);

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
                INFO = new RespireForgeResultData { SUC = 1, MN = 100, BF = bf, AF = af }
            };
            return (result, s.Wealth, s.Inventory);
        }
    }

    #endregion

    #region Gacha

    public GachaInfoListData GetGachaInfo() => new()
    {
        CTG =
        [
            new GachaInfoData
            {
                NO = 1,
                NAME = "ノーマルガチャ",
                LIST =
                [
                    new GachaDataItem
                    {
                        DF = 10000,
                        CATEG = 1,
                        ICON = 1,
                        IMG = "banner_shop_event_S_00004",
                        NAME = "チュートリアルガチャ",
                        DESC = "チュートリアルガチャ",
                        BNR = new ShopBannerData { IMG = "banner_gacha_event_tutorial", URL = string.Empty, ATTRS = [] },
                        BNR_L = new ShopBannerData { IMG = "banner_gacha_event_tutorial", URL = string.Empty, ATTRS = [] },
                        MRK = new GachaEventInfoData { SALE = 0, EVE = 0 },
                        PRD = new GachaProductionInfoData { STA = string.Empty, END = string.Empty },
                        LMT = new GachaLimitInfoData(),
                        PRC = [new GachaPriceInfoData { DF = 1, CNT_1 = 0, CNT_10 = 0, CNT_P = 10 }],
                        SELL =
                        [
                            new GachaSellInfoData
                            {
                                SELLID = 1,
                                SELLGRPID = 1,
                                WTHDF = 1,
                                PAYONLY = 0,
                                WTHCNT = 0,
                                LOTCNT = 1
                            }
                        ],
                        DISPORDER = "1"
                    }
                ]
            }
        ]
    };

    public ShopGachaShowData GetGachaShow() => new()
    {
        PKU = new GachaShowPickupInfoData
        {
            CRD = [],
            CHR = [],
            ITM = [new GachaShowItemData { DF = 20090001, QTY = 60, TRT = [], LV = 1 }]
        },
        BENEINFO = []
    };

    public (ShopGachaLotData Lot, InventoryListData InvAdd, WealthListData Wealth, InventoryListData FullInv)
        ExecuteGachaLot(PlayerAccount acc, int count = 1)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var n = Math.Clamp(count, 1, 10);
            var lots = new List<GachaLotResultData>();
            var added = new List<InventoryInfoData>();

            for (var i = 1; i <= n; i++)
            {
                var item = CreateInventoryItem(++s.NextItemId, 20090001, 20, qty: 60, plc: 2, qtExp: 90358);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(item);
                added.Add(item);
                lots.Add(new GachaLotResultData
                {
                    NO = i,
                    DF = 20090001,
                    NEW = 1,
                    GRD = 2,
                    WTH = 0,
                    ID = item.ID,
                    QTY = 60,
                    TRT = 0,
                    LV = 1,
                    MAT = []
                });
            }

            SaveLocked(acc.Id, s);
            var data = new ShopGachaLotData
            {
                PRC = [new GachaLotPriceInfoData { DF = 1, CNT = 0 }],
                LOT = lots,
                BEN = []
            };
            return (data, MakeInvAdd([.. added]), s.Wealth, s.Inventory);
        }
    }

    #endregion


    public OverwritePickTraitData PickOverwriteTrait(PlayerAccount acc, long itemId) => new()
    {
        WTH_COSTS = new Dictionary<string, List<OverwriteWealthAmountData>>
        {
            ["1"] = [new OverwriteWealthAmountData { TYPE = 1, AMOUNT = 100 }]
        },
        ENABLED_TRT = [300102]
    };

    public (OverwriteExecuteData Data, WealthListData Wealth, InventoryListData Inv) ExecuteOverwrite(PlayerAccount acc, OverwriteExecuteRequest? req)
    {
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
                AddWealthLocked(s, df: 1, delta: -100);
                SaveLocked(acc.Id, s);
            }
            return (new OverwriteExecuteData { OVERWRITTEN = baseItem }, s.Wealth, s.Inventory);
        }
    }

    public (RespireResultData Result, WealthListData Wealth, InventoryListData Inventory) ExecuteForgeQualityEnforce(PlayerAccount acc, long targetId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var tar = (targetId > 0 ? FindItemById(s, targetId) : null)
                ?? s.Inventory.EQU?.FirstOrDefault()
                ?? CreateInventoryItem(22, 20090001, 20, qty: 60, plc: 3, ec: 1);
            tar.STT ??= new InventoryStatusData { LV = 1, LVCAP = 25, LVBRK = 0, EXP = 0 };
            var bf = new RespireForgeResultExpData { LV = tar.STT.LV, EXP = tar.STT.EXP, LVCAP = Math.Max(25, tar.STT.LVCAP), LVBRK = tar.STT.LVBRK, QTEXP = tar.QTEXP, QTY = tar.QTY };
            tar.QTY = Math.Min(tar.QTYLM > 0 ? tar.QTYLM : 100, tar.QTY + 5);
            tar.QTEXP += 50;
            AddWealthLocked(s, df: 1, delta: -100);
            SaveLocked(acc.Id, s);
            var af = new RespireForgeResultExpData { LV = tar.STT.LV, EXP = tar.STT.EXP, LVCAP = tar.STT.LVCAP, LVBRK = tar.STT.LVBRK, QTEXP = tar.QTEXP, QTY = tar.QTY };
            return (new RespireResultData
            {
                GET = new RespireResultItemData { ID = tar.ID, DF = tar.DF, QTY = tar.QTY, TRT = tar.TRT },
                INFO = new RespireForgeResultData { SUC = 1, MN = 100, BF = bf, AF = af }
            }, s.Wealth, s.Inventory);
        }
    }



    private sealed record ShopCatalogEntry(
        int ShopDf,
        int CategNo,
        int ItemDf,
        int Icon,
        string Name,
        string Kana,
        string Desc,
        int Count,
        int PriceCole);

    private static readonly ShopCatalogEntry[] OgShopCatalog =
    [
        // NO=1: 装備
        new(101, 1, 20010002, 2001, "騎士の剣", "キシノケン", "扱いやすい万人向けの剣。", 1, 300),
        new(102, 1, 30010003, 3001, "アカデミーの魔法使い帽", "アカデミーノマホウツカイボウ", "魔法使いを目指すアカデミー生の制帽。", 1, 250),
        // NO=2: アイテム
        new(201, 2, 10490001, 1049, "ヒーリングサルブ", "ヒーリングサルブ", "別名『妖精の塗り薬』と呼ばれる家庭用の傷薬。", 1, 100),
        new(202, 2, 10200001, 1020, "うに", "ウニ", "森などで採取できるウニのような植物。", 1, 80),
        new(203, 2, 10500001, 1050, "戦士の秘薬", "センシノヒヤク", "一時的に物理攻撃力を高める秘薬。", 1, 150),
        // NO=3: 錬金材料
        new(301, 3, 10010002, 1001, "鉄鉱石", "テッコウセキ", "オルビュースの岩などから採掘できる鉄を多く含んだ石。", 1, 60),
        new(302, 3, 10010003, 1001, "黒曜石", "コクヨウセキ", "オルビュースの岩などから採掘できる漆黒に輝く火山岩。", 1, 90),
        new(303, 3, 10340001, 1034, "ジャム", "ジャム", "リンゴを煮詰めた甘くて美味しいジャム。", 1, 120),
        // NO=4: パック (default si_StartTab = 4)
        new(401, 4, 10490001, 1049, "ヒーリングサルブ", "ヒーリングサルブ", "冒険の助けになる傷薬のセット。", 3, 100),
        new(402, 4, 10440002, 1044, "妖精のピッケル", "ヨウセイノピッケル", "妖精の力が宿る採掘用ピッケル。", 1, 200),
    ];

    private static readonly (int No, string Name)[] OgShopCategories =
    [
        (1, "装備"),
        (2, "アイテム"),
        (3, "錬金材料"),
        (4, "パック"),
    ];

    private static ShopComItemInfoData ToShopItemData(ShopCatalogEntry e) => new()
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
        PRC = [new ShopPriceInfoData { DF = 1, CNT = e.PriceCole }],
        SELL = [new ShopSellInfoData { SELLID = e.ShopDf, SELLGRPID = e.ShopDf, WTHDF = 1, PAYONLY = 0, WTHCNT = e.PriceCole, LMT = [new ShopLimitTypeInfoData { TYPE = 0, INFO = new ShopLimitInfoData() }] }]
    };

    private static ShopComDetailData ToShopDetailData(ShopCatalogEntry e) => new()
    {
        ITM = [new ShopComDetailItemData { DF = e.ItemDf, CNT = e.Count, QTY = 50, TRT = 0, LV = 1 }],
        WTH = []
    };

    public ShopComInfoListData GetShopComInfo() => new()
    {
        CTG = OgShopCategories.Select(c => new ShopComInfoData
        {
            NO = c.No,
            NAME = c.Name,
            LIST = OgShopCatalog.Where(x => x.CategNo == c.No).Select(ToShopItemData).ToArray()
        }).ToList()
    };

    public ShopComDetailData GetShopComDetail(int shopDf)
    {
        var entry = OgShopCatalog.FirstOrDefault(x => x.ShopDf == shopDf) ?? OgShopCatalog[0];
        return ToShopDetailData(entry);
    }

    public ShopComDetailInfoListData GetShopComSummary(List<int>? shopDfs)
    {
        var entries = shopDfs is { Count: > 0 }
            ? shopDfs.Select(df => OgShopCatalog.FirstOrDefault(x => x.ShopDf == df)).Where(x => x is not null).Cast<ShopCatalogEntry>()
            : OgShopCatalog;
        return new ShopComDetailInfoListData
        {
            SDIL = entries.Select(e => new ShopComDetailInfoEntryData { DF = e.ShopDf, SCD = ToShopDetailData(e) }).ToList()
        };
    }

    public (ShopBuyData Data, InventoryListData InvAdd, InventoryListData FullInv, WealthListData Wealth)
        BuyShopComItem(PlayerAccount acc, int shopDf, int sellId)
    {
        var entry = OgShopCatalog.FirstOrDefault(x => x.ShopDf == shopDf)
            ?? OgShopCatalog.FirstOrDefault(x => x.ShopDf == sellId)
            ?? OgShopCatalog[0];
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var cole = s.Wealth.LIST?.FirstOrDefault(w => w.DF == 1)?.CHG.GVN ?? 0;
            if (cole >= entry.PriceCole)
            {
                AddWealthLocked(s, df: 1, delta: -entry.PriceCole);
            }
            var added = new List<InventoryInfoData>();
            var getItems = new List<ShopBuyGetItemData>();
            for (var i = 0; i < Math.Max(1, entry.Count); i++)
            {
                var item = CreateInventoryItem(++s.NextItemId, entry.ItemDf, GetItemCategory(entry.ItemDf), qty: 50, plc: 2, qtExp: 13090);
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
