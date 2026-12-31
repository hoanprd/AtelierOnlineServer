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
    private static async Task RunPhase6LocalizationSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 17: Multi-Language Localization (JP / EN / VI) ---");
        var repoRoot = AoPathResolver.FindRepoRoot();
        var locDir = Path.Combine(repoRoot, "localization");

        // 17A: LocalizationStore loads CSV in both jp and en, with safe fallback to JP when EN is empty
        var storeJp = new LocalizationStore(locDir, "jp");
        var storeEn = new LocalizationStore(locDir, "en");
        var tab1Jp = storeJp.T("SRV_SHOP_TAB_1", "装備");
        var tab1En = storeEn.T("SRV_SHOP_TAB_1", "装備");
        var missingFallback = storeEn.T("SRV_NONEXISTENT_KEY", "フォールバック");
        Check("17A LocalizationStore CSV load & JP/EN/fallback",
            storeJp.SourceMode == "CSV" && storeJp.EntryCount >= 200
            && tab1Jp == "装備" && tab1En == "Equipment"
            && missingFallback == "フォールバック",
            $"mode={storeJp.SourceMode}, count={storeJp.EntryCount}, jp={tab1Jp}, en={tab1En}");

        // 17B: AoAssetStore EN Tier-0 overlay changes lastupdate & bundle hash vs JP, and reverts cleanly
        var cacheDir = AoPathResolver.ResolveRepoOrEnvPath(null, "AO_ASSET_CACHE_DIR", Path.Combine("data", "Caches"), repoRoot);
        var cfgLocal = Path.Combine(repoRoot, "src", "AOOfflineServer", "appsettings.Local.json");
        if (File.Exists(cfgLocal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(cfgLocal));
            if (doc.RootElement.TryGetProperty("AOServer", out var ao) && ao.TryGetProperty("AssetCacheDir", out var cd))
                cacheDir = cd.GetString() ?? cacheDir;
        }
        var customDir = Path.Combine(repoRoot, "CustomBundles");
        var locBundlesDir = Path.Combine(locDir, "compiled", "bundles");
        if (Directory.Exists(cacheDir) && File.Exists(Path.Combine(locBundlesDir, "en", "loc_manifest.json")))
        {
            var asJp = new AoAssetStore(cacheDir, customDir, null, null, locBundlesDir, "jp");
            var asEn = new AoAssetStore(cacheDir, customDir, null, null, locBundlesDir, "en");
            var resJp = asJp.Resolve("Master/Item/item.dat");
            var resEn = asEn.Resolve("Master/Item/item.dat");
            var resAdvEn = asEn.Resolve("ADV/mq_01_020.dat");
            var resTutJp = asJp.Resolve("Tutorial/_Texture/tutorial_tex_t01_01.dat");
            var resTutEn = asEn.Resolve("Tutorial/_Texture/tutorial_tex_t01_01.dat");
            var resSp01Jp = asJp.Resolve("Game/Field/MapArea/Data/spawnlist_01_001.dat");
            var resSp01En = asEn.Resolve("Game/Field/MapArea/Data/spawnlist_01_001.dat");
            Check("17B AoAssetStore EN Tier-0 overlay shadows Master, ADV, Tutorial/_Texture (42) & SpawnList (23) & bumps lastupdate",
                asJp.LocalizedBundleCount == 0 && asEn.LocalizedBundleCount >= 1600
                && asJp.HeaderLastUpdate != asEn.HeaderLastUpdate
                && resEn is not null && resEn.MatchMode.StartsWith("loc:en:")
                && (resJp is null || !resJp.MatchMode.StartsWith("loc:en:"))
                && resAdvEn is not null && resAdvEn.MatchMode.StartsWith("loc:en:")
                && resTutEn is not null && resTutEn.MatchMode.StartsWith("loc:en:")
                && (resTutJp is null || !resTutJp.MatchMode.StartsWith("loc:en:"))
                && resSp01En is not null && resSp01En.MatchMode.StartsWith("loc:en:")
                && (resSp01Jp is null || !resSp01Jp.MatchMode.StartsWith("loc:en:")),
                $"jpLU={asJp.HeaderLastUpdate}, enLU={asEn.HeaderLastUpdate}, enCnt={asEn.LocalizedBundleCount}, itemMode={resEn?.MatchMode}, tutMode={resTutEn?.MatchMode}, sp01Mode={resSp01En?.MatchMode}");
        }
        else
        {
            Check("17B AoAssetStore EN overlay skipped (loc_manifest not compiled yet)", true, "pre-compile");
        }

        // 17C: In-process HTTP Server with AOServer:Language="en" serves EN /health, Shop, Gacha, and Error POP
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_loc_en_{Guid.NewGuid():N}.db");
        var overrides = new Dictionary<string, string?>
        {
            ["AOServer:DatabasePath"] = tempDb,
            ["AOServer:AutoReloadConfig"] = "false",
            ["AOServer:VerboseLogging"] = "false",
            ["AOServer:Language"] = "en",
            ["AOServer:LocalizationDir"] = locDir,
            ["Logging:LogLevel:Default"] = "Error"
        };
        var (app, ctx) = AoServerApp.Build([], overrides, "http://127.0.0.1:0", skipAssetStoreInit: true);
        await app.StartAsync();
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var baseUrl = app.Urls.First().TrimEnd('/');
            var health = await http.GetStringAsync($"{baseUrl}/health");
            var shopInfo = ctx.StateSvc.GetShopComInfo();
            var gachaInfo = ctx.StateSvc.GetGachaInfo();
            var firstTab = shopInfo.CTG.FirstOrDefault()?.NAME ?? "";
            var firstGacha = gachaInfo.CTG.SelectMany(c => c.LIST).FirstOrDefault()?.NAME ?? "";

            // Create fresh account and verify New Game/Tutorial invariants intact under EN
            var acc = ctx.Db.GetOrCreateByGuid("loc-en-test-guid", "LocTest", 2);
            var (_, buyPop, _, _, _, _, _, _) = ctx.StateSvc.BuyShopComItem(acc, 999999, 999999);
            var buyMsg = buyPop?.FirstOrDefault()?.MSG ?? "";
            var recipes = ctx.StateSvc.GetRecipes(acc);
            var party = ctx.StateSvc.GetParty(acc);
            var favResp = await http.GetAsync($"{baseUrl}/favicon.ico");
            var daily = ctx.StateSvc.BuildDailyMission(acc);
            var dailyHasCjk = daily.LST?.Any(d =>
                (d.NAME?.Any(c => c >= '\u3040' && c <= '\u9fff') ?? false)
                || (d.DESC?.Any(c => c >= '\u3040' && c <= '\u9fff') ?? false)) == true;
            var stamped = ctx.StateSvc.StampGate(acc, 1);
            var gate1Na = stamped.LIST?.FirstOrDefault(g => g.DF == 1)?.NA ?? "";
            var gateInfo = ctx.StateSvc.GetGateInfo(acc);
            var gateInfo1Na = gateInfo.GT?.LIST?.FirstOrDefault(g => g.DF == 1)?.NA ?? "";
            var (gateInfoInv, _) = ctx.StateSvc.GetGateInfoWithInventory(acc);
            var gateInfoInv1Na = gateInfoInv.GT?.LIST?.FirstOrDefault(g => g.DF == 1)?.NA ?? "";

            var enBanners = ctx.StateSvc.BuildHomeBanners(baseUrl);
            var expectedEnBnrSuffixes = new[] { "/banners/en_banner_ev_14.png", "/banners/en_banner_ev_32.png", "/banners/en_banner_ev_63.png" };
            var enBnrUrl = enBanners.FirstOrDefault()?.IMG ?? "";
            var enBnrResp = await http.GetAsync($"{baseUrl}/banners/en_banner_ev_14.png");
            var jpBnrResp = await http.GetAsync($"{baseUrl}/banners/jp_banner_ev_14.png");
            var enBnrBytes = await enBnrResp.Content.ReadAsByteArrayAsync();
            var jpBnrBytes = await jpBnrResp.Content.ReadAsByteArrayAsync();
            var en32Resp = await http.GetAsync($"{baseUrl}/banners/en_banner_ev_32.png");
            var jp32Resp = await http.GetAsync($"{baseUrl}/banners/jp_banner_ev_32.png");
            var en32Bytes = await en32Resp.Content.ReadAsByteArrayAsync();
            var jp32Bytes = await jp32Resp.Content.ReadAsByteArrayAsync();
            var en63Resp = await http.GetAsync($"{baseUrl}/banners/en_banner_ev_63.png");
            var jp63Resp = await http.GetAsync($"{baseUrl}/banners/jp_banner_ev_63.png");
            var en63Bytes = await en63Resp.Content.ReadAsByteArrayAsync();
            var jp63Bytes = await jp63Resp.Content.ReadAsByteArrayAsync();
            static bool PairDistinctPng(HttpResponseMessage enR, byte[] enB, HttpResponseMessage jpR, byte[] jpB) =>
                enR.StatusCode == System.Net.HttpStatusCode.OK
                && jpR.StatusCode == System.Net.HttpStatusCode.OK
                && enR.Content.Headers.ContentType?.MediaType == "image/png"
                && jpR.Content.Headers.ContentType?.MediaType == "image/png"
                && enB.Length > 1000 && jpB.Length > 1000
                && !enB.SequenceEqual(jpB);
            var bnrDistinctOk = enBanners.Count == 3
                && Enumerable.Range(0, 3).All(i =>
                    enBanners[i].IMG.EndsWith(expectedEnBnrSuffixes[i])
                    && !enBanners[i].IMG.Contains('?'))
                && PairDistinctPng(enBnrResp, enBnrBytes, jpBnrResp, jpBnrBytes)
                && PairDistinctPng(en32Resp, en32Bytes, jp32Resp, jp32Bytes)
                && PairDistinctPng(en63Resp, en63Bytes, jp63Resp, jp63Bytes);

            var shopItems = shopInfo.CTG.SelectMany(c => c.LIST).ToDictionary(x => x.DF, x => x.NAME);
            var w69En = ctx.Localization.T("MST_wealth_69_NAME", "メルルの限界キャンディ");
            var g33En = ctx.Localization.T("MST_gateInfo_33_strName", "ロルカ山脈麓");
            var shopFixOk = shopItems.GetValueOrDefault(205) == "Fairy's Fishing Rod"
                && shopItems.GetValueOrDefault(206) == "Fairy's Gloves"
                && shopItems.GetValueOrDefault(403) == "Adventure Support Pack"
                && shopItems.GetValueOrDefault(533) == "Lulua's Limit Candy"
                && shopItems.GetValueOrDefault(534) == "Adult Rorona's Limit Candy"
                && shopItems.GetValueOrDefault(535) == "Meruru's Limit Candy"
                && shopItems.GetValueOrDefault(536) == "Auseil's Limit Candy"
                && shopItems.GetValueOrDefault(537) == "Phonic's Limit Candy"
                && w69En == "Meruru's Limit Candy"
                && g33En == "Foot of Mt. Lorca";

            Check("17C HTTP /health server=AOOfflineServer language=en + favicon 204 + queryless EN/JP banners + EN Shop/Wealth/Gate/Gacha/Daily/Tutorial intact",
                health.Contains("\"server\":\"AOOfflineServer\"")
                && health.Contains("\"language\":\"en\"")
                && favResp.StatusCode == System.Net.HttpStatusCode.NoContent
                && bnrDistinctOk
                && firstTab == "Equipment"
                && shopFixOk
                && !string.IsNullOrEmpty(firstGacha) && !firstGacha.Any(c => c >= '\u3040' && c <= '\u9fff')
                && buyMsg == "Selected product was not found."
                && (daily.LST?.Count ?? 0) > 0 && !dailyHasCjk
                && gate1Na == "Entrance of Ruhuna"
                && gateInfo1Na == "Entrance of Ruhuna"
                && gateInfoInv1Na == "Entrance of Ruhuna"
                && recipes.RCP.Count >= 3
                && party.MMB is { Count: > 0 }
                && ctx.CatchAllCount == 0,
                $"tab={firstTab}, s403={shopItems.GetValueOrDefault(403)}, s535={shopItems.GetValueOrDefault(535)}, w69={w69En}, g33={g33En}, gacha={firstGacha}, buyErr={buyMsg}, fav={(int)favResp.StatusCode}, bnr={enBnrUrl} (en={enBnrBytes.Length}B, jp={jpBnrBytes.Length}B), dailyCjk={dailyHasCjk}, gate1={gate1Na}, gi={gateInfo1Na}/{gateInfoInv1Na}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }

        // 17D: BIN-only LocalizationStore (loc_table.bin without Localization.csv) exposes MST_item/wealth NAME & DESC
        var binOnlyDir = Path.Combine(Path.GetTempPath(), $"ao_loc_bin_{Guid.NewGuid():N}");
        try
        {
            var srcBin = Path.Combine(locDir, "compiled", "loc_table.bin");
            Directory.CreateDirectory(Path.Combine(binOnlyDir, "compiled"));
            if (File.Exists(srcBin))
            {
                File.Copy(srcBin, Path.Combine(binOnlyDir, "compiled", "loc_table.bin"), overwrite: true);
            }
            var binStore = new LocalizationStore(binOnlyDir, "en");
            static bool HasCjk(string s) => s.Any(c => c >= '\u3040' && c <= '\u9fff');
            var okItemN = binStore.TryT("MST_item_10470001_NAME", out var itN) && itN == "Fairy's Gloves";
            var okItemD = binStore.TryT("MST_item_10470001_DESC", out var itD) && !string.IsNullOrWhiteSpace(itD) && !HasCjk(itD);
            var okWthN = binStore.TryT("MST_wealth_55_NAME", out var wN) && wN == "Recall Ticket";
            var okWthD = binStore.TryT("MST_wealth_55_DESC", out var wD) && !string.IsNullOrWhiteSpace(wD) && !HasCjk(wD);
            Check("17D BIN-only LocalizationStore exposes MST_item_10470001 & MST_wealth_55 NAME/DESC in EN (0 CJK)",
                binStore.SourceMode == "BIN" && okItemN && okItemD && okWthN && okWthD,
                $"mode={binStore.SourceMode}, count={binStore.EntryCount}, itN={itN}, itD_len={itD.Length}, wN={wN}, wD_len={wD.Length}");
        }
        finally
        {
            try { if (Directory.Exists(binOnlyDir)) Directory.Delete(binOnlyDir, recursive: true); } catch { }
        }
    }

}
