using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AOOfflineServer;
using AOOfflineServer.Assets;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Crypto;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Endpoints;
using AOOfflineServer.Game;
using AOOfflineServer.Protocol;
using MessagePack;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;

namespace AOOfflineServer.SmokeTest;

internal static partial class Program
{
    private static async Task RunPhase9EconomyTestsAsync()
    {
        Console.WriteLine("\n--- Suite 9: Phase 1 Economy (Shop 12 Tabs, Gacha/41 Charas/Candy/Disassemble, LoginBonus, FairyPick, Restore, Revive, Profile Edit) ---");

        static int Wth(WealthListData? w, int df) => w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.GVN is int g && w.LIST.First(x => x.DF == df).CHG is { } c ? g + c.PRC : 0;

        var repoRoot = AoPathResolver.FindRepoRoot();
        var repoConfigDir = GameConfigStore.ResolveConfigDir(null);

        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_phase9_{Guid.NewGuid():N}");
        var p9Db = Path.Combine(tempRoot, "phase9.db");
        var tempCfgDir = Path.Combine(tempRoot, "config");
        CopyDirectoryRecursive(repoConfigDir, tempCfgDir);

        try
        {
            // Phase 9A/9C(tuto)/9B(real)/9D/9E/9F/9G on real repo config (isolated DB)
            var (app, ctx, baseUrl, _) = await StartTestServerAsync(p9Db, repoConfigDir);
            var masterDataDir = AoPathResolver.ResolveRepoOrEnvPath(app.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"), repoRoot);
            var charaLookup = CharaMasterLookup.Load(masterDataDir);
            var playableCharas = charaLookup.CharasByDf.Values.Where(c => c.IsGachaRecruitable).ToList();
            var poolCharaDfs = ctx.ConfigStore.Current.GachaPools
                .Where(p => p.EntryKind == AoGachaEntryKind.Chara)
                .Select(p => p.ItemDf)
                .ToHashSet();
            var missingCharas = playableCharas
                .Where(c => !poolCharaDfs.Contains(c.Df))
                .Select(c => c.Df)
                .ToList();
            var forbiddenPoolCharas = new[] { 1, 2, 8, 9 }.Where(df => poolCharaDfs.Contains(df)).ToList();
            var invalidExcCharas = playableCharas.Where(c => c.ExcWealthDf <= 0).Select(c => c.Df).ToList();
            long playerId;
            SessionData ses;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var create = await PostAoAsync<TitleUserCreateResponse>(
                    http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                    new CreateUserRequest { GUID = "phase9-econ-guid", PLAT = 2, CV = 31503 });
                playerId = create.API!.USER.ID;
                ses = new SessionData { ID = (int)playerId, CNT = 2, CV = 31503 };

                // 9C (Part 1): Tutorial player must receive empty LOGIN_BONUS
                var homeTuto = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
                Check("9C-1 LoginBonus empty during Tutorial",
                    homeTuto.ERR == 0 && (homeTuto.API?.LOGIN_BONUS?.loginBonusList?.Count ?? -1) == 0);

                // 9B (Part 1): Tutorial banner 10000 rolls 20090001
                var gInfoTuto = await PostAoAsync<GachaInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Info", ses);
                var gTutoLot = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 10000, SELLID = 1 });
                Check("9B-1 Tutorial Gacha 10000 visible & rolls 20090001",
                    gInfoTuto.API?.CTG.SelectMany(c => c.LIST).Any(b => b.DF == 10000) == true
                    && gTutoLot.ERR == 0 && gTutoLot.API?.LOT.Count == 1 && gTutoLot.API.LOT[0].DF == 20090001);

                // 9A: Shop 12 tabs, balance check, WTH, Pack, Once/Daily/Monthly limits
                var shopInfo = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
                var buyFailPoor = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 905, SELLID = 905 }); // 2200 Cole (wait: starter has 10000 Cole -> check low balance in Phase B)
                var wthBefore = buyFailPoor.WTH;
                var buyPack1 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 403, SELLID = 403 }); // Once=1, 300 Cole -> 10490001 x3 + Spoon x3
                var buyPack2 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 403, SELLID = 403 }); // Must fail Once limit
                var buySpoon1 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 404, SELLID = 404 }); // Daily=3 (1/3)
                var buySpoon2 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 404, SELLID = 404 }); // (2/3)
                var buySpoon3 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 404, SELLID = 404 }); // (3/3)
                var buySpoon4 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 404, SELLID = 404 }); // Must fail Daily limit
                var buyCandy = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 501, SELLID = 501 }); // Wealth DF=6
                var buyFairyTkt = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 901, SELLID = 901 }); // Disabled per JP v3.15.3 (8B) -> must reject
                var buyStar3Tkt = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 907, SELLID = 907 }); // Wealth DF=34 (user bug #8 repro)

                var badShopIcons = ctx.ConfigStore.Current.ShopCatalog
                    .Where(x => x.Icon > 0
                        && ((x.RewardKind == AoShopRewardKind.Wealth && x.RewardWealthDf > 0 && x.Icon != x.RewardWealthDf)
                            || (x.RewardKind is AoShopRewardKind.Item or AoShopRewardKind.Pack && x.ItemDf > 0 && x.Icon != x.ItemDf)))
                    .Select(x => $"{x.ShopDf}:{x.Icon}")
                    .ToList();
                var tab2Dfs = shopInfo.API?.CTG.FirstOrDefault(c => c.NO == 2)?.LIST.Select(x => x.DF).ToHashSet() ?? [];
                var tab4Dfs = shopInfo.API?.CTG.FirstOrDefault(c => c.NO == 4)?.LIST.Select(x => x.DF).ToHashSet() ?? [];
                var tab2HasAll4Tools = new[] { 204, 402, 205, 206 }.All(tab2Dfs.Contains);
                var tab4Clean = !tab4Dfs.Contains(402) && tab4Dfs.Count >= 5;
                var shopUniqueDfs = ctx.ConfigStore.Current.ShopCatalog.Select(x => x.ShopDf).Distinct().Count() == ctx.ConfigStore.Current.ShopCatalog.Count;
                var dupGachaSellGrps = ctx.ConfigStore.Current.GachaBanners
                    .Where(b => b.SellOptions is { Length: > 1 } && b.SellOptions.Select(o => o.SellGrpId).Distinct().Count() != b.SellOptions.Length)
                    .Select(b => b.GachaDf)
                    .ToList();
                var oversizedGachaBanners = ctx.ConfigStore.Current.GachaBanners
                    .Where(b => (b.SellOptions?.Length ?? 0) > 3)
                    .Select(b => b.GachaDf)
                    .ToList();
                var badGachaStarTiers = ctx.ConfigStore.Current.GachaPools
                    .Where(p => p.EntryKind == AoGachaEntryKind.Item && p.GachaDf != 10000
                        && PlayerStateService.ResolveEquipQualityTier(p.Qty, ctx.ConfigStore.Current.Global.DefaultQualityLimit, ctx.ConfigStore.Current).StarCount != p.Grade)
                    .Select(p => $"{p.GachaDf}:{p.ItemDf}:G{p.Grade}/Q{p.Qty}")
                    .ToList();
                Check("9A-1 Shop 12 tabs + Tab2 4 Fairy Tools (204/402/205/206) + Pack (Item+WTH) + Once/Daily limits + WTH candy/ticket + icon parity + Gacha SellGrpId <=3 + StarTier parity",
                    shopInfo.ERR == 0
                    && shopInfo.API?.CTG.Count == 12
                    && tab2HasAll4Tools
                    && tab4Clean
                    && shopUniqueDfs
                    && badShopIcons.Count == 0
                    && dupGachaSellGrps.Count == 0
                    && oversizedGachaBanners.Count == 0
                    && badGachaStarTiers.Count == 0
                    && buyPack1.ERR == 0 && buyPack1.INV_ADD?.RCK?.Count(x => x.DF == 10490001) == 3
                    && buyPack2.ERR == 1 && (buyPack2.POP?.Count ?? 0) > 0
                    && buySpoon1.ERR == 0 && buySpoon2.ERR == 0 && buySpoon3.ERR == 0
                    && buySpoon4.ERR == 1 && (buySpoon4.POP?.Count ?? 0) > 0
                    && buyCandy.ERR == 0 && buyCandy.INV_ADD is not null && Wth(buyCandy.WTH, 6) >= 1
                    && buyFairyTkt.ERR == 1 && (buyFairyTkt.POP?.Count ?? 0) > 0
                    && buyStar3Tkt.ERR == 0 && buyStar3Tkt.INV_ADD is not null && Wth(buyStar3Tkt.WTH, 34) >= 1
                    && ctx.CatchAllCount == 0,
                    $"tabs={shopInfo.API?.CTG.Count}, tab2Tools={tab2HasAll4Tools}, tab4Clean={tab4Clean}, uniqDf={shopUniqueDfs}, badIcons={badShopIcons.Count}, pack1Err={buyPack1.ERR}, pack2Err={buyPack2.ERR}, spoon4Err={buySpoon4.ERR}, candy={Wth(buyCandy.WTH, 6)}, fairy901Err={buyFairyTkt.ERR}, t34={Wth(buyStar3Tkt.WTH, 34)}");

                // 9A-3: Buy Fairy Fishing Rod (205 -> 10460002) & Gloves (206 -> 10470001) and use on Area 1 Field spots (QUA 3->2, +2 extra drops)
                var toolCr = await PostAoAsync<TitleUserCreateResponse>(
                    http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                    new CreateUserRequest { GUID = "phase9-fairy-tools-guid", PLAT = 2, CV = 31503 });
                var sesTool = new SessionData { ID = (int)toolCr.API!.USER.ID, CNT = 2, CV = 31503 };
                var homeToolInit = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", sesTool);
                var coleBefore205 = Wth(homeToolInit.WTH, 1);
                var buy205 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", sesTool,
                    new ShopComBuyRequest { DF = 205, SELLID = 205 });
                var coleAfter205 = Wth(buy205.WTH, 1);
                var buy206 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", sesTool,
                    new ShopComBuyRequest { DF = 206, SELLID = 206 });
                var coleAfter206 = Wth(buy206.WTH, 1);
                var rodItem = buy205.INV_ADD?.RCK?.FirstOrDefault(x => x.DF == 10460002);
                var gloveItem = buy206.INV_ADD?.RCK?.FirstOrDefault(x => x.DF == 10470001);

                await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", sesTool, new ExploreRoomCreateRequest { PHO = "p9_tools", DF = 1 });
                await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", sesTool, new ExploreFieldEnterRequest { DF = 1 });
                var fishPick = await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", sesTool,
                    new SpotPickRequest { PP = 11012, US = rodItem?.ID ?? 0 }); // SpotKind=5 Fishing
                var grassPick = await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", sesTool,
                    new SpotPickRequest { PP = 11001, US = gloveItem?.ID ?? 0 }); // SpotKind=2 Grass
                var partyAfterTools = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", sesTool);
                var rodAfter = partyAfterTools.INV?.RCK?.FirstOrDefault(x => x.ID == rodItem?.ID);
                var gloveAfter = partyAfterTools.INV?.RCK?.FirstOrDefault(x => x.ID == gloveItem?.ID);
                Check("9A-3 Buy 205/206 (CATEG=15, QTY=50, QUA=3, -200 Cole each) & Field Pick uses QUA 3->2 with +2 extra drops",
                    buy205.ERR == 0 && coleBefore205 - coleAfter205 == 200
                    && rodItem is { CATEG: 15, QTY: 50, QUA: 3 }
                    && buy206.ERR == 0 && coleAfter205 - coleAfter206 == 200
                    && gloveItem is { CATEG: 15, QTY: 50, QUA: 3 }
                    && (fishPick.INV_ADD?.RCK?.Count ?? 0) is >= 3 and <= 5 && rodAfter?.QUA == 2
                    && (grassPick.INV_ADD?.RCK?.Count ?? 0) is >= 3 and <= 5 && gloveAfter?.QUA == 2
                    && ctx.CatchAllCount == 0,
                    $"cole={coleBefore205}->{coleAfter205}->{coleAfter206}, rod=({rodItem?.CATEG},Q{rodItem?.QTY},U{rodItem?.QUA}->{rodAfter?.QUA},cnt={fishPick.INV_ADD?.RCK?.Count}), glove=({gloveItem?.CATEG},Q{gloveItem?.QTY},U{gloveItem?.QUA}->{gloveAfter?.QUA},cnt={grassPick.INV_ADD?.RCK?.Count})");
            }
            finally
            {
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // Mutate DB for Phase B: clear tutorial 100001001 + Flag 44, set exact Wealth/Items for balance/limit/fairy/restore/revive tests
            {
                var dbMut = new PlayerDatabase(p9Db);
                dbMut.MarkTutorialFinished(playerId, 44);
                var st = JsonSerializer.Deserialize<PlayerGameState>(dbMut.GetStateJson(playerId))!;
                st.ClearedQuestDfs.Add(100001001);
                var areaList = (st.Areas.LIST ?? []).ToList();
                if (!areaList.Any(a => a.DF == 1))
                {
                    areaList.Add(new UnlockAreaInfoData { DF = 1 });
                }
                st.Areas.LIST = [.. areaList];

                void SetWealth(int df, int val)
                {
                    st.Wealth.LIST ??= [];
                    var existing = st.Wealth.LIST.FirstOrDefault(w => w.DF == df);
                    if (existing is null)
                    {
                        existing = new WealthInfoData { DF = df, CHG = new WealthCompensationData() };
                        st.Wealth.LIST.Add(existing);
                    }
                    existing.CHG ??= new WealthCompensationData();
                    existing.CHG.GVN = val;
                    existing.CHG.PRC = 0;
                }

                SetWealth((int)AoWealthType.Cole, 100); // Intentionally poor for 9A-2 / 9B-2 balance checks first
                SetWealth((int)AoWealthType.Ether, 7000); // Enough for 2x Limit Flood (6000) but not 3x
                SetWealth((int)AoWealthType.FairyTicket, 1);
                SetWealth((int)AoWealthType.ReviveTicket, 1);
                SetWealth((int)AoWealthType.GachaTicket, 1);
                SetWealth((int)AoWealthType.GachaTicket10, 1);
                SetWealth((int)AoWealthType.GachaTicketStar4, 1);
                SetWealth((int)AoWealthType.GachaTicketSpecial, 1);

                // Ensure an unlocked material for Restore (10200001 うに) + held item
                st.Inventory.RCK ??= [];
                st.Inventory.RCK.Add(new InventoryInfoData { ID = ++st.NextItemId, DF = 10200001, CATEG = 21, QTY = 30, PLC = 1, HLD = 0, EC = 0 });
                var heldId = ++st.NextItemId;
                st.Inventory.RCK.Add(new InventoryInfoData { ID = heldId, DF = 10200001, CATEG = 21, QTY = 30, PLC = 1, HLD = 1, EC = 0 });

                dbMut.SaveStateJson(playerId, JsonSerializer.Serialize(st));
            }

            // Phase B: real config post-tutorial
            var (appB, ctxB, baseUrlB, _) = await StartTestServerAsync(p9Db, repoConfigDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

                // 9C-2 Login Bonus: 1st Enter gives 7-day bonus & 1:1 Present; 2nd Enter same JST day returns empty
                var home1 = await PostAoAsync<HomeEnterResponse>(http, baseUrlB, "/aoserver/nat/api/home/Enter", ses);
                var pntAfterLogin = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/home/present/Summary", ses);
                var lbPresent = pntAfterLogin.PNT?.LIST?.FirstOrDefault(p => p.TTL == "ログインボーナス");
                var home2 = await PostAoAsync<HomeEnterResponse>(http, baseUrlB, "/aoserver/nat/api/home/Enter", ses);
                var lb0 = home1.API?.LOGIN_BONUS?.loginBonusList?.FirstOrDefault();
                var lbBannerOk = lb0?.banner?.IMG is { Length: > 0 } bImg && bImg.StartsWith("Banner/", StringComparison.Ordinal);
                var lbDailyOk = lb0?.sheetInfos?.SelectMany(sh => sh.dailyInfos).All(d =>
                    d.adv is "LG_0003_001" or "LG_0003_002"
                    && !d.adv.Contains(".asset", StringComparison.OrdinalIgnoreCase)
                    && d.charaDf == 3) == true;
                Check("9C-2 LoginBonus post-tutorial grants Day 1 Present (CHR=null) once per JST day + valid banner/ADV",
                    home1.ERR == 0
                    && home1.API?.LOGIN_BONUS?.loginBonusList?.Count == 1
                    && home1.API.LOGIN_BONUS.loginBonusList[0].dayCntNow == 1
                    && lbBannerOk
                    && lbDailyOk
                    && lbPresent is not null && lbPresent.CHR is null && lbPresent.ITEM is null && lbPresent.WTH is { Length: 1 }
                    && home2.ERR == 0 && (home2.API?.LOGIN_BONUS?.loginBonusList?.Count ?? -1) == 0,
                    $"day1Count={home1.API?.LOGIN_BONUS?.loginBonusList?.Count}, banner={lb0?.banner?.IMG}, dailyOk={lbDailyOk}, lbPnt={lbPresent?.WTH?[0].DF}x{lbPresent?.WTH?[0].CNT}, day2Count={home2.API?.LOGIN_BONUS?.loginBonusList?.Count}");

                // 9A-2: Insufficient Cole rejected + Monthly=2 Limit Flood enforced
                var poorBuy = await PostAoAsync<ShopBuyResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 905, SELLID = 905 }); // 2200 Cole > 100
                var lfBuy1 = await PostAoAsync<ShopBuyResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 908, SELLID = 908 }); // 3000 Ether (1/2)
                var lfBuy2 = await PostAoAsync<ShopBuyResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 908, SELLID = 908 }); // 3000 Ether (2/2)
                var lfBuy3 = await PostAoAsync<ShopBuyResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 908, SELLID = 908 }); // Must fail Monthly limit
                Check("9A-2 Shop rejects insufficient balance & enforces Monthly=2 limit (Limit Flood DF=86)",
                    poorBuy.ERR == 1 && (poorBuy.POP?.Count ?? 0) > 0
                    && lfBuy1.ERR == 0 && lfBuy1.INV_ADD is not null
                    && lfBuy2.ERR == 0 && lfBuy2.INV_ADD is not null
                    && lfBuy3.ERR == 1 && (lfBuy3.POP?.Count ?? 0) > 0
                    && Wth(lfBuy2.WTH, 86) == 2,
                    $"poorErr={poorBuy.ERR}, lf=({lfBuy1.ERR},{lfBuy2.ERR},{lfBuy3.ERR}), w86={Wth(lfBuy2.WTH, 86)}");

                // 9B-2: Permanent Gacha banners + insufficient Cole + Tickets 19/20/21/34 + Disassemble + all 41 playable charas
                var gInfoPerm = await PostAoAsync<GachaInfoResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Info", ses);
                var gShow20001 = await PostAoAsync<ShopGachaShowResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Show", ses,
                    new GachaShowRequest { DF = 20001 });
                var gPoor = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 20001, SELLID = 200011 }); // 300 Cole > 100
                var gTkt19 = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 20001, SELLID = 200013 }); // Ticket 19 x1
                var gTkt20 = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 20002, SELLID = 200023 }); // Ticket 20 x10
                var gTkt21 = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 20002, SELLID = 200021 }); // Ticket 21 x1
                var gTkt34 = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 20003, SELLID = 200031 }); // Ticket 34 x1 (equip pickup)
                var disItem = gTkt34.API?.LOT.FirstOrDefault(l => l.ID > 0);
                var ethBeforeDis = Wth(gTkt34.WTH, 2);
                var disRes = disItem is not null
                    ? await PostAoAsync<ShopGachaDisassembleResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Disassemble", ses,
                        new GachaDisassembleRequest { DF = 20003, LOT = [new GachaDisassembleLotRequest { NO = disItem.NO, ID = disItem.ID }] })
                    : null;
                Check("9B-2 Gacha 37 recruitable charas verified (0 rows of 1/2/8/9) + Ticket 19/20/21/34 deductions + 10x guarantee + Disassemble",
                    playableCharas.Count == 37 && missingCharas.Count == 0 && forbiddenPoolCharas.Count == 0 && invalidExcCharas.Count == 0
                    && gInfoPerm.API?.CTG.SelectMany(c => c.LIST).Any(b => b.DF == 20001) == true
                    && gInfoPerm.API!.CTG.SelectMany(c => c.LIST).All(b => b.DF != 10000)
                    && (gShow20001.API?.PKU?.CHR?.Count ?? 0) + (gShow20001.API?.PKU?.ITM?.Count ?? 0) > 0
                    && gPoor.ERR == 1 && (gPoor.POP?.Count ?? 0) > 0
                    && gTkt19.ERR == 0 && Wth(gTkt19.WTH, 19) == 0 && gTkt19.API?.LOT.Count == 1
                    && gTkt20.ERR == 0 && Wth(gTkt20.WTH, 20) == 0 && gTkt20.API?.LOT.Count == 10
                    && gTkt20.API!.LOT.Any(l => l.ID == 0 || l.GRD >= 4)
                    && gTkt21.ERR == 0 && Wth(gTkt21.WTH, 21) == 0 && gTkt21.API!.LOT.All(l => l.ID == 0 || l.GRD >= 4)
                    && gTkt34.ERR == 0 && Wth(gTkt34.WTH, 34) == 0 && disItem is not null
                    && disRes is { ERR: 0 } && (disRes.API?.Length ?? 0) == 1 && Wth(disRes.WTH, 2) > ethBeforeDis
                    && (disRes.INV_ADD?.RCK?.Count ?? 0) >= 1,
                    $"charas={playableCharas.Count}, miss={missingCharas.Count}, badPool={forbiddenPoolCharas.Count}, badExc={invalidExcCharas.Count}, lot20={gTkt20.API?.LOT.Count}, disEth={ethBeforeDis}->{Wth(disRes?.WTH, 2)}");

                // 9D: Fairy Pick (com/fairy/Area, Item, Pick + reject when out of tickets)
                var fArea = await PostAoAsync<FairyAreaResponse>(http, baseUrlB, "/aoserver/nat/api/com/fairy/Area", ses);
                var sampleArea1Item = ctxB.ConfigStore.Current.GatherDropPools.First(r => r.AreaId == 1).ItemDf;
                var fItem = await PostAoAsync<FairyItemResponse>(http, baseUrlB, "/aoserver/nat/api/com/fairy/Item", ses,
                    new FairyItemRequest { DF = sampleArea1Item });
                var fPickOk = await PostAoAsync<FairyPickResponse>(http, baseUrlB, "/aoserver/nat/api/com/fairy/Pick", ses,
                    new FairyPickRequest { FLD = 1, DGN = 0, CNT = 1 });
                var fPickFail = await PostAoAsync<FairyPickResponse>(http, baseUrlB, "/aoserver/nat/api/com/fairy/Pick", ses,
                    new FairyPickRequest { FLD = 1, DGN = 0, CNT = 1 });
                Check("9D Fairy Pick Area/Item/Pick deducts DF=3 & rejects when out of tickets",
                    fArea.ERR == 0 && (fArea.API?.Any(a => a.FLD == 1 && a.ABL == 1) ?? false)
                    && fItem.ERR == 0 && fItem.API?.FLD == 1 && fItem.API.ABL == 1
                    && fPickOk.ERR == 0 && fPickOk.INV_ADD is not null && Wth(fPickOk.WTH, 3) == 0 && fPickOk.API?.Length == 1 && fPickOk.API[0].ITM.Length == 5
                    && (fPickOk.INV_ADD?.RCK?.Count ?? 0) == 5
                    && fPickFail.ERR == 1 && (fPickFail.POP?.Count ?? 0) > 0,
                    $"areas={fArea.API?.Length}, pickErr=({fPickOk.ERR},{fPickFail.ERR}), got={fPickOk.INV_ADD?.RCK?.Count}");

                // 9E: Restore removes unlocked item, adds Ether, skips HLD=1 / EC!=0
                var partyInfoForRestore = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/home/party/Info", ses);
                var unlockedUni = partyInfoForRestore.INV?.RCK?.FirstOrDefault(x => x.DF == 10200001 && x.HLD == 0 && x.EC == 0);
                var heldUni = partyInfoForRestore.INV?.RCK?.FirstOrDefault(x => x.DF == 10200001 && x.HLD == 1);
                var equipBody = partyInfoForRestore.INV?.EQU?.FirstOrDefault(x => x.EC != 0);
                var ethBeforeRestore = Wth(fPickOk.WTH, 2);
                var rstSkip = await PostAoAsync<RestoreResponse>(http, baseUrlB, "/aoserver/nat/api/home/inventory/Restore", ses,
                    new InventoryRestoreRequest
                    {
                        LIST = [
                            new InventoryRestoreIdRequest { ID = heldUni?.ID ?? 0 },
                            new InventoryRestoreIdRequest { ID = equipBody?.ID ?? 0 }
                        ]
                    });
                var rstOk = await PostAoAsync<RestoreResponse>(http, baseUrlB, "/aoserver/nat/api/home/inventory/Restore", ses,
                    new InventoryRestoreRequest { LIST = [new InventoryRestoreIdRequest { ID = unlockedUni?.ID ?? 0 }] });
                Check("9E Restore removes unlocked item, grants Ether, skips HLD=1/EC!=0",
                    unlockedUni is not null && heldUni is not null
                    && rstSkip.ERR == 1 && (rstSkip.POP?.Count ?? 0) > 0
                    && rstOk.ERR == 0 && rstOk.INV_ADD is not null && Wth(rstOk.WTH, 2) > ethBeforeRestore
                    && (rstOk.INV?.RCK?.All(x => x.ID != unlockedUni.ID) ?? false),
                    $"skipErr={rstSkip.ERR}, okErr={rstOk.ERR}, eth={ethBeforeRestore}->{Wth(rstOk.WTH, 2)}");

                // 9F: Battle Revive deducts DF=11 (1 ticket) and DF=1 (10 Cole), rejects when short
                var revTktOk = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/explore/field/battle/Revive", ses,
                    new BattleReviveRequest { DF = 11 });
                var revTktFail = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/explore/field/battle/Revive", ses,
                    new BattleReviveRequest { DF = 11 });
                var revColeOk = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/explore/field/battle/Revive", ses,
                    new BattleReviveRequest { DF = 1 }); // 100 -> 90 Cole
                Check("9F Battle Revive deducts DF=11 (1) & DF=1 (10 Cole), rejects when short",
                    revTktOk.ERR == 0 && Wth(revTktOk.WTH, 11) == 0
                    && revTktFail.ERR == 1 && (revTktFail.POP?.Count ?? 0) > 0
                    && revColeOk.ERR == 0 && Wth(revColeOk.WTH, 1) == 90,
                    $"tkt=({revTktOk.ERR},{revTktFail.ERR}), coleAfter={Wth(revColeOk.WTH, 1)}");

                // 9G: Profile Edit (Comment, Title, Info, HomeEnter.TTL, DF=1001 hard-mode guard)
                var setCmt = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/com/profile/Comment", ses,
                    new ProfileCommentRequest { CMT = "テストコメント！" });
                var setTitleBad = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/com/profile/Title", ses,
                    new DegreeInfoData { DF = 1001, STP = 1 });
                var setTitleOk = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/com/profile/Title", ses,
                    new DegreeInfoData { DF = 1, STP = 1 });
                var profInfo = await PostAoAsync<ProfileInfoResponse>(http, baseUrlB, "/aoserver/nat/api/com/profile/Info", ses);
                var homeAfterProf = await PostAoAsync<HomeEnterResponse>(http, baseUrlB, "/aoserver/nat/api/home/Enter", ses);
                Check("9G Profile Edit persists Comment/Title, syncs HomeEnter.TTL & guards DF=1001",
                    setCmt.ERR == 0
                    && setTitleBad.ERR == 1 && (setTitleBad.POP?.Count ?? 0) > 0
                    && setTitleOk.ERR == 0
                    && profInfo.ERR == 0 && profInfo.API?.CMT == "テストコメント！"
                    && profInfo.API.TTL is { DF: 1, STP: 1 }
                    && !profInfo.API.TTLS.Any(t => t.DF == 1001)
                    && homeAfterProf.API?.TTL is { DF: 1, STP: 1 }
                    && ctxB.CatchAllCount == 0,
                    $"cmt={profInfo.API?.CMT}, badTitleErr={setTitleBad.ERR}, ttls={profInfo.API?.TTLS.Length}, catchAll={ctxB.CatchAllCount}");
            }
            finally
            {
                await appB.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // 9B-3: Deterministic Chara pull (NEW -> DUPLICATE Limit Candy) using temp config with 1-chara banner 20004
            var gachaPoolPath = Path.Combine(tempCfgDir, "table", "GachaPool.csv");
            var poolHeader = string.Join("\n", (await File.ReadAllLinesAsync(gachaPoolPath, Encoding.UTF8)).Take(2));
            await File.WriteAllTextAsync(
                gachaPoolPath,
                poolHeader + "\n,20004,3,100,1,0,4,1,0,1,Chara\n",
                new UTF8Encoding(true));
            var detDb = Path.Combine(tempRoot, "phase9_det.db");
            var (appC, ctxC, baseUrlC, _) = await StartTestServerAsync(detDb, tempCfgDir);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var cr = await PostAoAsync<TitleUserCreateResponse>(
                    http, baseUrlC, "/aoserver/nat/api/title/user/Create", anonSes,
                    new CreateUserRequest { GUID = "phase9-det-chara-guid", PLAT = 2, CV = 31503 });
                var sesC = new SessionData { ID = (int)cr.API!.USER.ID, CNT = 2, CV = 31503 };
                var pullNew = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlC, "/aoserver/nat/api/home/shop/gacha/Lot", sesC,
                    new GachaLotRequest { DF = 20004, SELLID = 200041 });
                var pullDup = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlC, "/aoserver/nat/api/home/shop/gacha/Lot", sesC,
                    new GachaLotRequest { DF = 20004, SELLID = 200041 });
                var newLot = pullNew.API?.LOT.FirstOrDefault();
                var dupLot = pullDup.API?.LOT.FirstOrDefault();
                var sorel = pullNew.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
                var sorelNotInFrm = !(pullNew.PTY?.FRM?.Any(f => f.DF == 3) ?? false);
                var sorelBody = pullNew.INV?.EQU?.FirstOrDefault(e => e.ID == sorel?.EQU?.BD);
                Check("9B-3 Deterministic Chara pull: NEW (ID=0,NEW=1,WTH=0,not in FRM,rookie body) & DUP (NEW=0,WTH=10,EXC candy DF=7)",
                    pullNew.ERR == 0 && pullNew.INV_ADD is not null && newLot is { ID: 0, DF: 3, NEW: 1, WTH: 0 }
                    && sorel is not null && sorel.ROLE?.ROLETYPE == 0 && sorelNotInFrm && sorelBody?.DF == 30029999
                    && pullDup.ERR == 0 && pullDup.INV_ADD is not null && dupLot is { ID: 0, DF: 3, NEW: 0, WTH: 10 }
                    && Wth(pullDup.WTH, 7) == 10
                    && ctxC.CatchAllCount == 0,
                    $"new=({newLot?.DF},N{newLot?.NEW},W{newLot?.WTH}), dup=({dupLot?.DF},N{dupLot?.NEW},W{dupLot?.WTH}), candy7={Wth(pullDup.WTH, 7)}, notInFrm={sorelNotInFrm}, body={sorelBody?.DF}");

                // 9B-3b: 10-pull new+dup (+90 candy) and double-dup all-owned (+100 candy)
                var cr10 = await PostAoAsync<TitleUserCreateResponse>(
                    http, baseUrlC, "/aoserver/nat/api/title/user/Create", anonSes,
                    new CreateUserRequest { GUID = "phase9-det-chara-10pull-guid", PLAT = 2, CV = 31503 });
                var sesC10 = new SessionData { ID = (int)cr10.API!.USER.ID, CNT = 2, CV = 31503 };
                var pull10New = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlC, "/aoserver/nat/api/home/shop/gacha/Lot10", sesC10,
                    new GachaLotRequest { DF = 20004, SELLID = 200042 });
                var pull10Dup = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlC, "/aoserver/nat/api/home/shop/gacha/Lot10", sesC10,
                    new GachaLotRequest { DF = 20004, SELLID = 200042 });
                var lots10New = pull10New.API?.LOT ?? [];
                var lots10Dup = pull10Dup.API?.LOT ?? [];
                Check("9B-3b 10-pull Chara New+Dup (+90 candy) & All-Dup (+100 candy)",
                    pull10New.ERR == 0 && lots10New.Count == 10
                    && lots10New[0] is { ID: 0, DF: 3, NEW: 1, WTH: 0 }
                    && lots10New.Skip(1).All(l => l is { ID: 0, DF: 3, NEW: 0, WTH: 10 })
                    && Wth(pull10New.WTH, 7) == 90
                    && pull10Dup.ERR == 0 && lots10Dup.Count == 10
                    && lots10Dup.All(l => l is { ID: 0, DF: 3, NEW: 0, WTH: 10 })
                    && Wth(pull10Dup.WTH, 7) == 190
                    && ctxC.CatchAllCount == 0,
                    $"new10=({lots10New.Count},c7={Wth(pull10New.WTH, 7)}), dup10=({lots10Dup.Count},c7={Wth(pull10Dup.WTH, 7)})");
            }
            finally
            {
                await appC.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // 9H: Phase 1 Follow-up regressions (Gacha RSP!=[] 100%, Shop 901 hidden & 204 Fairy Powder,
            // LoginBonus Day 3 = 10510001x2, Disassemble inherits QTY/QTEXP/TRT#0/NC, ALC returned & craftable in Alchemy,
            // UnlockGachaEquipRecipeOnKeep=1, Shop 902 -> immediate Revive DF=11 without touching Cole)
            var origPoolLines = (await File.ReadAllLinesAsync(Path.Combine(repoConfigDir, "table", "GachaPool.csv"), Encoding.UTF8)).Take(2);
            var hPoolHeader = string.Join("\n", origPoolLines);
            await File.WriteAllTextAsync(
                gachaPoolPath,
                hPoolHeader
                + "\n,20004,30010006,100,60,90358,3,1,300102,1,Item\n", // 30010006 = 10150001x4 + 10270001x2, QTY=60, TRT=300102
                new UTF8Encoding(true));
            var hDb = Path.Combine(tempRoot, "phase9h_followup.db");
            long hUserId;
            SessionData sesD;
            {
                var (appD0, _, baseUrlD0, _) = await StartTestServerAsync(hDb, tempCfgDir);
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                    var cr = await PostAoAsync<TitleUserCreateResponse>(
                        http, baseUrlD0, "/aoserver/nat/api/title/user/Create", anonSes,
                        new CreateUserRequest { GUID = "phase9h-followup-guid", PLAT = 2, CV = 31503 });
                    hUserId = cr.API!.USER.ID;
                    sesD = new SessionData { ID = (int)hUserId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(http, baseUrlD0, "/aoserver/nat/api/home/Enter", sesD);
                }
                finally
                {
                    await appD0.StopAsync();
                    SqliteConnection.ClearAllPools();
                }

                // Seed Ether for Alchemy craft & mark tutorial quest cleared so non-tutorial recipes unlock
                var dbD = new PlayerDatabase(hDb);
                var stD = JsonSerializer.Deserialize<PlayerGameState>(dbD.GetStateJson(hUserId))!;
                stD.ClearedQuestDfs.Add(100001001);
                var etherD = stD.Wealth.LIST!.FirstOrDefault(w => w.DF == 2);
                if (etherD is null) stD.Wealth.LIST!.Add(new WealthInfoData { DF = 2, CHG = new WealthCompensationData { GVN = 5000 } });
                else etherD.CHG!.GVN = 5000;
                dbD.SaveStateJson(hUserId, JsonSerializer.Serialize(stD));
                SqliteConnection.ClearAllPools();
            }
            var (appD, ctxD, baseUrlD, _) = await StartTestServerAsync(hDb, tempCfgDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var realCfg = ctx.ConfigStore.Current;
                var realItemMasters = MasterItemCatalogTestLoad(masterDataDir);
                var rspEmptyPool = realCfg.GachaPools
                    .Where(p => p.EntryKind == AoGachaEntryKind.Item)
                    .Select(p => p.ItemDf)
                    .Distinct()
                    .Where(df => !realItemMasters.TryGetValue(df, out var rlen) || rlen == 0)
                    .ToList();
                var day3 = realCfg.LoginBonusCatalog.FirstOrDefault(r => r.DayCnt == 3 && r.Enabled);

                var shopInfoD = await PostAoAsync<ShopComInfoResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/com/Info", sesD);
                var allShopItems = shopInfoD.API?.CTG.SelectMany(c => c.LIST).ToList() ?? [];
                var has901 = allShopItems.Any(i => i.DF == 901);
                var has204 = allShopItems.Any(i => i.DF == 204 && i.CATEG == 2);
                var buy204 = await PostAoAsync<ShopBuyResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/com/Buy", sesD,
                    new ShopComBuyRequest { DF = 204, SELLID = 204 });
                var hasPowder = buy204.INV_ADD?.RCK?.Any(i => i.DF == 10510001) == true;
                var spOk = await PostAoAsync<ItemSprinkleResponse>(http, baseUrlD, "/aoserver/nat/api/explore/field/item/Sprinkle", sesD,
                    new FieldItemUseRequest { USE = [new FieldItemUseEntry { ID = buy204.INV_ADD?.RCK?.FirstOrDefault(i => i.DF == 10510001)?.ID ?? 0 }] });

                // Verify Gacha Keep unlocks craftable recipe immediately (UnlockGachaEquipRecipeOnKeep=1) & Disassemble preserves QTY=60/NC/TRT#0 & returns ALC
                var pullEq = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/gacha/Lot", sesD,
                    new GachaLotRequest { DF = 20004, SELLID = 200041 });
                var eqLot = pullEq.API?.LOT.FirstOrDefault();
                var keepUnlocked30010006 = pullEq.ALC?.ULRCP?.Contains(30010006) == true;
                var disEq = await PostAoAsync<ShopGachaDisassembleResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/gacha/Disassemble", sesD,
                    new GachaDisassembleRequest { DF = 20004, LOT = [new GachaDisassembleLotRequest { NO = eqLot?.NO ?? 1, ID = eqLot?.ID ?? 0 }] });
                var disAdded = disEq.INV_ADD?.RCK ?? [];
                var mat1015Cnt = disAdded.Count(x => x.DF == 10150001);
                var mat1027Cnt = disAdded.Count(x => x.DF == 10270001);
                var noPebble = disAdded.All(x => x.DF != 10010001);
                var allQty60 = disAdded.Count > 0 && disAdded.All(x => x.QTY == 60 && x.QTEXP > 0);
                var trtOnlyFirst = disAdded.Count >= 2 && disAdded[0].TRT == 300102 && disAdded.Skip(1).All(x => x.TRT == 0);

                // Downstream Alchemy craft using the exact disassembled materials!
                var matIdsForCraft = disAdded.Select(x => new AlchemyUseItemRequest { ID = x.ID }).ToArray();
                var alcConfirm = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrlD, "/aoserver/nat/api/home/alchemy/Confirm", sesD,
                    new AlchemyConfirmRequest { DF = 30010006, MAT = matIdsForCraft, FREE = 0 });
                var alcAlter = await PostAoAsync<AlchemyAlterResponse>(http, baseUrlD, "/aoserver/nat/api/home/alchemy/Alter", sesD,
                    new AlchemyAlterRequest { DF = 30010006, MAT = matIdsForCraft, FREE = 0 });

                // Verify Shop 902 -> immediate WTH[11] >= 1 -> Revive(DF=11) deducts ticket without touching Cole
                var coleBefore902 = Wth(alcAlter.WTH, 1);
                var buy902 = await PostAoAsync<ShopBuyResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/com/Buy", sesD,
                    new ShopComBuyRequest { DF = 902, SELLID = 902 });
                var coleAfter902 = Wth(buy902.WTH, 1);
                var tktAfter902 = Wth(buy902.WTH, 11);
                var rev902 = await PostAoAsync<ResponseDataCommon>(http, baseUrlD, "/aoserver/nat/api/explore/field/battle/Revive", sesD,
                    new BattleReviveRequest { DF = 11 });

                // Verify Disassemble alone returns non-null ALC when recipe isn't unlocked yet (toggle UnlockGachaEquipRecipeOnKeep=0 & switch 20004 -> 30010010)
                var globalCsvPath = Path.Combine(tempCfgDir, "table", "GlobalConfig.csv");
                await File.WriteAllTextAsync(
                    globalCsvPath,
                    (await File.ReadAllTextAsync(globalCsvPath, Encoding.UTF8))
                        .Replace(",1\r\nEconomy,BattleReviveTicketCost", ",0\r\nEconomy,BattleReviveTicketCost")
                        .Replace(",1\nEconomy,BattleReviveTicketCost", ",0\nEconomy,BattleReviveTicketCost"),
                    new UTF8Encoding(true));
                await File.WriteAllTextAsync(
                    gachaPoolPath,
                    hPoolHeader + "\n,20004,30010010,100,90,1260427,5,1,0,1,Item\n",
                    new UTF8Encoding(true));
                await http.PostAsync($"{baseUrlD}/admin/reload-config", null);
                var pullNoKeep = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/gacha/Lot", sesD,
                    new GachaLotRequest { DF = 20004, SELLID = 200041 });
                var disNoKeepLot = pullNoKeep.API?.LOT.FirstOrDefault();
                var disWithAlc = await PostAoAsync<ShopGachaDisassembleResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/gacha/Disassemble", sesD,
                    new GachaDisassembleRequest { DF = 20004, LOT = [new GachaDisassembleLotRequest { NO = disNoKeepLot?.NO ?? 1, ID = disNoKeepLot?.ID ?? 0 }] });

                Check("9H Phase 1 Follow-up: GachaPool RSP!=[] 100%, Shop 901 hidden & 204/902 work, LoginBonus Day 3=10510001x2, Disassemble QTY=60/NC/TRT#0 + ALC + Alchemy craft",
                    rspEmptyPool.Count == 0
                    && day3 is { RewardType: AoRewardType.Item, RewardDf: 10510001, RewardCnt: 2 }
                    && !has901 && has204 && buy204.ERR == 0 && hasPowder && spOk.ERR == 0
                    && pullEq.ERR == 0 && eqLot?.MAT?.Count == 6 && eqLot.MAT[0].TRT == 300102 && eqLot.MAT.Skip(1).All(m => m.TRT == 0)
                    && keepUnlocked30010006
                    && disEq.ERR == 0 && mat1015Cnt == 4 && mat1027Cnt == 2 && noPebble && allQty60 && trtOnlyFirst
                    && alcConfirm.ERR == 0 && alcAlter.ERR == 0 && (alcAlter.INV_ADD?.RCK?.Any(e => e.DF == 30010006) == true)
                    && buy902.ERR == 0 && tktAfter902 == 1 && rev902.ERR == 0 && Wth(rev902.WTH, 11) == 0 && Wth(rev902.WTH, 1) == coleAfter902
                    && coleAfter902 == coleBefore902 - 100
                    && pullNoKeep.ERR == 0 && pullNoKeep.ALC is null
                    && disWithAlc.ERR == 0 && disWithAlc.ALC?.ULRCP?.Contains(30010010) == true
                    && ctxD.CatchAllCount == 0,
                    $"rspEmpty={rspEmptyPool.Count}, day3={day3?.RewardType}:{day3?.RewardDf}x{day3?.RewardCnt}, 901={has901}, 204={has204}, sp={spOk.ERR}, mat=({mat1015Cnt},{mat1027Cnt}), q60={allQty60}, trt0={trtOnlyFirst}, keepRcp={keepUnlocked30010006}, alcErr={alcAlter.ERR}, disAlc={disWithAlc.ALC?.ULRCP?.Contains(30010010)}, tkt902={tktAfter902}->{Wth(rev902.WTH, 11)}, cole={coleBefore902}->{coleAfter902}->{Wth(rev902.WTH, 1)}");
            }
            finally
            {
                await appD.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // 9C-3: LoginBonus Day 3 Item (10510001) ICON==0 + NormalizePresentsLocked auto-repair of legacy ICON=itemDf + Receive RCK.CNT sync
            var pntFixDb = Path.Combine(tempRoot, "present_icon_fix.db");
            var (appPnt, _, baseUrlPnt, _) = await StartTestServerAsync(pntFixDb, repoConfigDir);
            long pntPlayerId;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var create = await PostAoAsync<TitleUserCreateResponse>(http, baseUrlPnt, "/aoserver/nat/api/title/user/Create", anonSes,
                    new CreateUserRequest { GUID = "present-icon-fix-guid", PLAT = 2, CV = 31503 });
                pntPlayerId = create.API!.USER.ID;
                var initSes = new SessionData { ID = (int)pntPlayerId, CNT = 2, CV = 31503 };
                _ = await PostAoAsync<HomeEnterResponse>(http, baseUrlPnt, "/aoserver/nat/api/home/Enter", initSes);
            }
            finally
            {
                await appPnt.StopAsync();
                SqliteConnection.ClearAllPools();
            }
            int baseRckCount;
            {
                var dbMut = new PlayerDatabase(pntFixDb);
                dbMut.MarkTutorialFinished(pntPlayerId, 44);
                var st = JsonSerializer.Deserialize<PlayerGameState>(dbMut.GetStateJson(pntPlayerId))!;
                st.ClearedQuestDfs.Add(100001001);
                st.LoginBonus = new LoginBonusProgressState { LastClaimedJstDate = "2020-01-01", CurrentSheetId = 1, CurrentDayCnt = 2 };
                st.Presents =
                [
                    new PresentInfoData
                    {
                        ID = 999991,
                        TTL = "ログインボーナス",
                        MSG = "Legacy corrupted ICON test",
                        ICON = 10510001,
                        EPR = "2099-12-31 23:59:59",
                        SND = "2026-12-22 01:23:20",
                        ITEM = [new PresentItemInfoData { DF = 10510001, CNT = 2, QTY = 50, TRT = 0 }],
                        WTH = null,
                        CHR = null
                    }
                ];
                baseRckCount = st.Inventory.RCK?.Count ?? 0;
                dbMut.SaveStateJson(pntPlayerId, JsonSerializer.Serialize(st));
            }
            var (appPnt2, ctxPnt2, baseUrlPnt2, _) = await StartTestServerAsync(pntFixDb, repoConfigDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var sesPnt = new SessionData { ID = (int)pntPlayerId, CNT = 2, CV = 31503 };
                var homePnt = await PostAoAsync<HomeEnterResponse>(http, baseUrlPnt2, "/aoserver/nat/api/home/Enter", sesPnt);
                var sumPnt = await PostAoAsync<ResponseDataCommon>(http, baseUrlPnt2, "/aoserver/nat/api/home/present/Summary", sesPnt);
                var pntList = sumPnt.PNT?.LIST ?? [];
                var day3Pnt = pntList.FirstOrDefault(p => p.ID != 999991 && p.TTL == "ログインボーナス");
                var legacyPnt = pntList.FirstOrDefault(p => p.ID == 999991);
                var recvAll = await PostAoAsync<PresentReceiveResponse>(http, baseUrlPnt2, "/aoserver/nat/api/home/present/Receive", sesPnt,
                    new PresentReceiveRequest { LIST = [] });
                var homeAfter = await PostAoAsync<HomeEnterResponse>(http, baseUrlPnt2, "/aoserver/nat/api/home/Enter", sesPnt);
                var afterRck = homeAfter.INV?.RCK?.Count ?? 0;
                var afterRckCnt = homeAfter.INV?.INFO?.RCK?.CNT ?? -1;
                Check("9C-3 LoginBonus Day 3 Item ICON==0, legacy ICON=10510001 auto-repaired, Receive syncs RCK.CNT",
                    homePnt.ERR == 0
                    && day3Pnt is { ICON: 0, WTH: null, CHR: null } && day3Pnt.ITEM is [{ DF: 10510001, CNT: 2 }]
                    && legacyPnt is { ICON: 0, WTH: null, CHR: null }
                    && recvAll.ERR == 0 && recvAll.PNT?.CNT == 0
                    && afterRck == baseRckCount + 4 && afterRckCnt == afterRck
                    && ctxPnt2.CatchAllCount == 0,
                    $"day3Icon={day3Pnt?.ICON}, legIcon={legacyPnt?.ICON}, rem={recvAll.PNT?.CNT}, rck={baseRckCount}->{afterRck}(CNT={afterRckCnt})");
            }
            finally
            {
                await appPnt2.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // 9C-4: Day 7 repeating LoginBonus emits preview Sheet 2 (dayCnt 8..14, safe charaDf 3/1002),
            // and the following day wraps cleanly back to Day 1 / Sheet 1 (sheetInfos.Count == 1).
            {
                var dbMut7 = new PlayerDatabase(pntFixDb);
                var st7 = JsonSerializer.Deserialize<PlayerGameState>(dbMut7.GetStateJson(pntPlayerId))!;
                st7.LoginBonus = new LoginBonusProgressState { LastClaimedJstDate = "2020-01-01", CurrentSheetId = 1, CurrentDayCnt = 6 };
                st7.Presents = [];
                dbMut7.SaveStateJson(pntPlayerId, JsonSerializer.Serialize(st7));
            }
            var (appLb7, ctxLb7, baseUrlLb7, _) = await StartTestServerAsync(pntFixDb, repoConfigDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var sesLb7 = new SessionData { ID = (int)pntPlayerId, CNT = 2, CV = 31503 };
                var homeDay7 = await PostAoAsync<HomeEnterResponse>(http, baseUrlLb7, "/aoserver/nat/api/home/Enter", sesLb7);
                var lb7 = homeDay7.API?.LOGIN_BONUS?.loginBonusList?.FirstOrDefault();
                var sh1 = lb7?.sheetInfos?.ElementAtOrDefault(0);
                var sh2 = lb7?.sheetInfos?.ElementAtOrDefault(1);
                var day8 = sh2?.dailyInfos?.FirstOrDefault();
                var day7Pnt = homeDay7.PNT?.LIST?.FirstOrDefault(p => p.TTL == "ログインボーナス");

                var day7Ok = homeDay7.ERR == 0
                    && lb7 is { dayCntNow: 7, sheetIdNow: 1, isRepeat: 1 }
                    && day7Pnt is { CHR: null, ITEM: null, WTH: [{ DF: 19, CNT: 1 }], ICON: 19 }
                    && lb7.sheetInfos?.Count == 2
                    && sh1 is { sheetId: 1 } && sh1.dailyInfos.Select(d => d.dayCnt).SequenceEqual(Enumerable.Range(1, 7))
                    && sh2 is { sheetId: 2 } && sh2.dailyInfos.Select(d => d.dayCnt).SequenceEqual(Enumerable.Range(8, 7))
                    && sh2.dailyInfos.All(d => d.charaDf is 3 or 1002 && d.rewards.Count > 0)
                    && day8 is { dayCnt: 8 } && day8.rewards.Any(r => r.TYPE == (int)AoRewardType.Wealth && r.DF == 1 && r.CNT == 300);

                // Simulate next JST day after Day 7 -> must wrap to Day 1 / Sheet 1 with single sheet
                var stWrap = JsonSerializer.Deserialize<PlayerGameState>(ctxLb7.Db.GetStateJson(pntPlayerId))!;
                stWrap.LoginBonus = new LoginBonusProgressState { LastClaimedJstDate = "2020-01-01", CurrentSheetId = 1, CurrentDayCnt = 7 };
                stWrap.Presents = [];
                ctxLb7.Db.SaveStateJson(pntPlayerId, JsonSerializer.Serialize(stWrap));
                ctxLb7.StateSvc.EvictPlayerState(pntPlayerId);

                var homeWrap = await PostAoAsync<HomeEnterResponse>(http, baseUrlLb7, "/aoserver/nat/api/home/Enter", sesLb7);
                var lbWrap = homeWrap.API?.LOGIN_BONUS?.loginBonusList?.FirstOrDefault();
                var day1Pnt = homeWrap.PNT?.LIST?.FirstOrDefault(p => p.TTL == "ログインボーナス");
                var wrapOk = homeWrap.ERR == 0
                    && lbWrap is { dayCntNow: 1, sheetIdNow: 1, isRepeat: 1 }
                    && lbWrap.sheetInfos?.Count == 1
                    && day1Pnt is { CHR: null, ITEM: null, WTH: [{ DF: 1, CNT: 300 }], ICON: 1 }
                    && ctxLb7.CatchAllCount == 0;

                Check("9C-4 LoginBonus Day 7 emits preview Sheet 2 (dayCnt 8..14, safe charaDf) & wraps to Day 1 Sheet 1 next day",
                    day7Ok && wrapOk,
                    $"d7=(now={lb7?.dayCntNow},sh={lb7?.sheetInfos?.Count},s2={sh2?.sheetId},d8={day8?.dayCnt},pnt={day7Pnt?.WTH?[0].DF}x{day7Pnt?.WTH?[0].CNT}), wrap=(now={lbWrap?.dayCntNow},sh={lbWrap?.sheetInfos?.Count},pnt={day1Pnt?.WTH?[0].DF}x{day1Pnt?.WTH?[0].CNT})");
            }
            finally
            {
                await appLb7.StopAsync();
                SqliteConnection.ClearAllPools();
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
            }
            catch { }
        }
    }


}
