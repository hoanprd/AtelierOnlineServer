using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Assets;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Endpoints;
using AOOfflineServer.Game;
using AOOfflineServer.Game.Services;
using AOOfflineServer.Protocol;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;

namespace AOOfflineServer.SmokeTest;

internal static partial class Program
{
    private static async Task RunGmToolStudioAuditSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 22: Atelier GM Console Backend (/admin/gm/*, Icon Pack, Backups, Security) ---");

        var repoRoot = AoPathResolver.FindRepoRoot();
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_gm_suite22_{Guid.NewGuid():N}");
        var tempCfg = Path.Combine(tempRoot, "config");
        var tempDb = Path.Combine(tempRoot, "gm_test.db");

        // Clone repo config/ into isolated temp dir so repo CSVs & config/backups/ are NEVER touched.
        Directory.CreateDirectory(tempCfg);
        foreach (var sub in new[] { "table", "banners", "master_override" })
        {
            var srcDir = Path.Combine(repoRoot, "config", sub);
            var dstDir = Path.Combine(tempCfg, sub);
            if (!Directory.Exists(srcDir)) continue;
            Directory.CreateDirectory(dstDir);
            foreach (var f in Directory.EnumerateFiles(srcDir))
            {
                File.Copy(f, Path.Combine(dstDir, Path.GetFileName(f)), overwrite: true);
            }
        }
        var srcReadme = Path.Combine(repoRoot, "config", "README.md");
        if (File.Exists(srcReadme)) File.Copy(srcReadme, Path.Combine(tempCfg, "README.md"), overwrite: true);

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, configDirOverride: tempCfg, autoReloadConfig: true);
        try
        {
            // Seed 2 player accounts (1 active, 1 idle/uncached)
            var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create1 = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/title/user/Create", anon,
                new CreateUserRequest { GUID = "gm-s22-p1", PLAT = 2, CV = 31503 });
            var p1 = create1.API!.USER.ID;
            var ses1 = new SessionData { ID = (int)p1, CNT = 2, CV = 31503 };
            await PostAoAsync<SalonChooseResponse>(
                http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses1,
                new SalonChooseRequest
                {
                    DF = 1,
                    MAKE = new AppearanceInfoData { NAME = "GMHero1", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                });
            foreach (var df in Ch1TutorialDfs)
            {
                await PostAoAsync<TutorialFinishResponse>(http, baseUrl, "/aoserver/nat/api/com/tuto/Finish", ses1, new TutorialFinishRequest { DF = df });
            }

            var p2Acc = ctx.Db.CreateAccount("Alt", "GMAlt2", setActive: false);
            var p2 = p2Acc.Id;

            // --- 22A: AC-01 Loopback-only guard helper & non-loopback 403 rejection ---
            var hcLoop4 = new DefaultHttpContext { Connection = { RemoteIpAddress = IPAddress.Loopback } };
            var hcLoop6 = new DefaultHttpContext { Connection = { RemoteIpAddress = IPAddress.IPv6Loopback } };
            var hcNull = new DefaultHttpContext();
            var hcLan = new DefaultHttpContext { Connection = { RemoteIpAddress = IPAddress.Parse("192.168.1.50") } };
            var hcWan = new DefaultHttpContext { Connection = { RemoteIpAddress = IPAddress.Parse("10.0.0.2") } };
            var forbiddenRes = AoEndpointContext.LoopbackForbidden();
            var statusProp = (forbiddenRes as IStatusCodeHttpResult)?.StatusCode;
            var accRespLoop = await http.GetAsync($"{baseUrl}/admin/accounts");
            var gmRespLoop = await http.GetAsync($"{baseUrl}/admin/gm/overview");
            Check("22A (AC-01) Loopback-only filter accepts 127.0.0.1/::1/null & rejects LAN/WAN IPs with 403 Forbidden",
                AoEndpointContext.IsLoopbackRequest(hcLoop4)
                && AoEndpointContext.IsLoopbackRequest(hcLoop6)
                && AoEndpointContext.IsLoopbackRequest(hcNull)
                && !AoEndpointContext.IsLoopbackRequest(hcLan)
                && !AoEndpointContext.IsLoopbackRequest(hcWan)
                && statusProp == StatusCodes.Status403Forbidden
                && accRespLoop.StatusCode == HttpStatusCode.OK
                && gmRespLoop.StatusCode == HttpStatusCode.OK,
                $"status={statusProp}, acc={accRespLoop.StatusCode}, gm={gmRespLoop.StatusCode}");

            // --- 22B: AC-02 Icon Pack serving, 20050001==20050018 override & server/gm priority ---
            var ic20050001 = await http.GetAsync($"{baseUrl}/admin/gm/icons/item/20050001.png");
            var ic20050018 = await http.GetAsync($"{baseUrl}/admin/gm/icons/item/20050018.png");
            var b001 = await ic20050001.Content.ReadAsByteArrayAsync();
            var b018 = await ic20050018.Content.ReadAsByteArrayAsync();
            var icW1 = await http.GetAsync($"{baseUrl}/admin/gm/icons/wealth/1.png");
            var icW19 = await http.GetAsync($"{baseUrl}/admin/gm/icons/wealth/19.png");
            var icW9999 = await http.GetAsync($"{baseUrl}/admin/gm/icons/wealth/9999.png");
            var icC1 = await http.GetAsync($"{baseUrl}/admin/gm/icons/chara/1.png");
            var icC3 = await http.GetAsync($"{baseUrl}/admin/gm/icons/chara/3.png");
            var icC5006 = await http.GetAsync($"{baseUrl}/admin/gm/icons/chara/5006.png");
            var icMiss = await http.GetAsync($"{baseUrl}/admin/gm/icons/item/99999999.png");

            // Priority check: server/gm/gm_icons.zip wins over config/gm/gm_icons.zip
            var prioRoot = Path.Combine(tempRoot, "icon_prio");
            var prioServerZip = Path.Combine(prioRoot, "server", "gm", "gm_icons.zip");
            var prioCfgDir = Path.Combine(prioRoot, "config");
            var prioCfgZip = Path.Combine(prioCfgDir, "gm", "gm_icons.zip");
            Directory.CreateDirectory(Path.GetDirectoryName(prioServerZip)!);
            Directory.CreateDirectory(Path.GetDirectoryName(prioCfgZip)!);
            CreateTinyTestIconZip(prioServerZip, "SERVER_ZIP");
            CreateTinyTestIconZip(prioCfgZip, "CONFIG_ZIP");
            using var prioSvc = new GmIconPackService(prioCfgDir, prioRoot);
            var prioOk = prioSvc.TryGetIconPng("item", 1, out var prioBytes)
                         && Encoding.ASCII.GetString(prioBytes) == "SERVER_ZIP"
                         && string.Equals(prioSvc.ResolvedPath, Path.GetFullPath(prioServerZip), StringComparison.OrdinalIgnoreCase);

            Check("22B (AC-02) GM icon pack serves item/wealth/chara PNGs, 20050001==20050018, 404 on missing & server/gm priority",
                ic20050001.StatusCode == HttpStatusCode.OK
                && ic20050001.Content.Headers.ContentType?.MediaType == "image/png"
                && b001.Length > 100
                && b001.SequenceEqual(b018)
                && icW1.IsSuccessStatusCode && icW19.IsSuccessStatusCode && icW9999.IsSuccessStatusCode
                && icC1.IsSuccessStatusCode && icC3.IsSuccessStatusCode && icC5006.IsSuccessStatusCode
                && icMiss.StatusCode == HttpStatusCode.NotFound
                && prioOk,
                $"001={b001.Length}B, eq={b001.SequenceEqual(b018)}, miss={icMiss.StatusCode}, prio={prioOk}");

            // --- 22C: AC-03 Overview, Presence Purity & Ring Buffer Cap (200) ---
            ctx.GmPresence.ClearAll();
            var rawAccP2Before = ctx.Db.GetStateJson(p2);
            var hashP2Before = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawAccP2Before)));
            _ = await http.GetStringAsync($"{baseUrl}/admin/gm/accounts");
            var accP2Json = await http.GetStringAsync($"{baseUrl}/admin/gm/accounts/{p2}");
            var rawAccP2After = ctx.Db.GetStateJson(p2);
            var hashP2After = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawAccP2After)));
            using var accP2Doc = JsonDocument.Parse(accP2Json);
            var p2PresenceAfterInspect = accP2Doc.RootElement.GetProperty("account").GetProperty("presence").GetString();
            var reqsAfterAdmin = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/requests?limit=200"));
            var adminLeakInFeed = reqsAfterAdmin.RootElement.GetProperty("items").GetArrayLength() != 0;

            await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses1);
            var ovDoc = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/overview"));
            var ov = ovDoc.RootElement;
            var p1Online = ov.GetProperty("accountsOnline").GetInt32();
            var reqsAfterGame = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/requests?limit=200"));
            var hasHomeEnter = reqsAfterGame.RootElement.GetProperty("items").EnumerateArray()
                .Any(e => e.GetProperty("path").GetString() == "/aoserver/nat/api/home/Enter");

            var now = DateTime.UtcNow;
            var clsOk = GmPresenceService.ClassifyPresence(now.AddMinutes(-2), now) == "Online"
                        && GmPresenceService.ClassifyPresence(now.AddMinutes(-5), now) == "Idle"
                        && GmPresenceService.ClassifyPresence(now.AddMinutes(-20), now) == "Offline"
                        && GmPresenceService.ClassifyPresence(null, now) == "Offline";

            for (var i = 0; i < 250; i++)
            {
                ctx.GmPresence.RecordRequest("POST", $"/aoserver/nat/api/test/{i}", 0, "", 200, 1, false, false);
            }
            var ringCapped = ctx.GmPresence.GetRecentRequests(500).Count == GmPresenceService.MaxRingSize;

            Check("22C (AC-03/05) Overview, Read-Only Account Inspector, Presence Purity, Thresholds & Ring Cap=200",
                ov.GetProperty("ok").GetBoolean()
                && ov.GetProperty("schemaVersion").GetInt32() == 1
                && ov.GetProperty("journalMode").GetString() == "wal"
                && ov.GetProperty("dbSizeBytes").GetInt64() > 0
                && ov.GetProperty("loadedTables").GetInt32() == 49
                && ov.GetProperty("gmIconsPackReady").GetBoolean()
                && ov.GetProperty("gmIconsCount").GetInt32() == 1736
                && p1Online == 1
                && hasHomeEnter
                && !adminLeakInFeed
                && p2PresenceAfterInspect == "Offline"
                && hashP2Before == hashP2After
                && clsOk
                && ringCapped,
                $"icons={ov.GetProperty("gmIconsCount").GetInt32()}, online={p1Online}, p2Pres={p2PresenceAfterInspect}, hashEq={hashP2Before == hashP2After}, adminLeak={adminLeakInFeed}, ringCap={ringCapped}");

            // --- 22D: AC-04/AC-03/AC-07/AC-10 Bilingual MasterData Catalog ---
            var catItem = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=item&limit=2000")).RootElement;
            var catEquip = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=item&equipOnly=true&limit=2000")).RootElement;
            var catWth = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=wealth&limit=500")).RootElement;
            var catChr = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=chara&limit=100")).RootElement;
            var catChrGacha = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=chara&gachaOnly=true&limit=100")).RootElement;
            var catTrt = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog/trait?limit=2000")).RootElement;
            var catTrtEq = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=trait&traitScope=equip&limit=2000")).RootElement;
            var catTrtIt = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=trait&traitScope=item&limit=2000")).RootElement;
            var qEn = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=item&q=Healing+Salve")).RootElement;
            var qJp = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=item&q=%E3%83%92%E3%83%BC%E3%83%AA%E3%83%B3%E3%82%B0%E3%82%B5%E3%83%AB%E3%83%96")).RootElement;
            var qDf = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=item&q=10490001")).RootElement;
            var qTrt = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=trait&q=100104")).RootElement;
            var qTrt101 = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=trait&q=100101")).RootElement;
            var catAll10k = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/catalog?kind=all&limit=10000")).RootElement;
            var trt101EnOk = qTrt101.GetProperty("items").EnumerateArray().Any(x =>
                x.GetProperty("df").GetInt32() == 100101
                && x.GetProperty("nameEn").GetString() == "Quality Up Lv.1"
                && x.GetProperty("nameJp").GetString() == "品質上昇　Lv1");
            var allTotal = catAll10k.GetProperty("total").GetInt32();
            var allCount = catAll10k.GetProperty("items").GetArrayLength();
            var salveHasBoth = qDf.GetProperty("items").EnumerateArray().Any(x =>
                x.GetProperty("df").GetInt32() == 10490001
                && !string.IsNullOrWhiteSpace(x.GetProperty("nameEn").GetString())
                && x.GetProperty("nameJp").GetString() == "ヒーリングサルブ");

            Check("22D (AC-03/04/07/10) Bilingual catalog (1568/743eq, 127w, 39/37c, 585=375+210 traits, full 2319) & MST_skill_100101 EN",
                catItem.GetProperty("total").GetInt32() == 1568
                && catEquip.GetProperty("total").GetInt32() == 743
                && catWth.GetProperty("total").GetInt32() == 127
                && catChr.GetProperty("total").GetInt32() == 39
                && catChrGacha.GetProperty("total").GetInt32() == 37
                && catTrt.GetProperty("total").GetInt32() == 585
                && catTrtEq.GetProperty("total").GetInt32() == 375
                && catTrtIt.GetProperty("total").GetInt32() == 210
                && allCount == allTotal
                && allTotal == 1568 + 127 + 39 + 585
                && qEn.GetProperty("total").GetInt32() >= 1
                && qJp.GetProperty("total").GetInt32() >= 1
                && salveHasBoth
                && qTrt.GetProperty("total").GetInt32() >= 1
                && trt101EnOk,
                $"it={catItem.GetProperty("total").GetInt32()}, eq={catEquip.GetProperty("total").GetInt32()}, w={catWth.GetProperty("total").GetInt32()}, c={catChr.GetProperty("total").GetInt32()}/{catChrGacha.GetProperty("total").GetInt32()}, t={catTrt.GetProperty("total").GetInt32()}({catTrtEq.GetProperty("total").GetInt32()}+{catTrtIt.GetProperty("total").GetInt32()}), all={allCount}/{allTotal}, trt101En={trt101EnOk}");

            // --- 22E-AC (DEF-1): Verify equipped.ac emits ordered JSON integer IDs (List<long>), never objects ---
            var p1JsonForAc = ctx.Db.GetStateJson(p1);
            var p1StateAc = JsonSerializer.Deserialize<PlayerGameState>(p1JsonForAc)!;
            p1StateAc.Party.MMB![0].EQU ??= new EquipDataModel();
            p1StateAc.Party.MMB[0].EQU!.AC = [new EquipAccessoryData { NO = 2, ID = 99002 }, new EquipAccessoryData { NO = 1, ID = 99001 }];
            ctx.Db.SaveStateJson(p1, JsonSerializer.Serialize(p1StateAc));
            ctx.StateSvc.EvictPlayerState(p1);
            using var p1DetailAcDoc = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/accounts/{p1}"));
            var acEls = p1DetailAcDoc.RootElement.GetProperty("characters")[0].GetProperty("equipped").GetProperty("ac").EnumerateArray().ToList();
            var acIdsOk = acEls.Count == 2
                          && acEls.All(e => e.ValueKind == JsonValueKind.Number)
                          && acEls[0].GetInt64() == 99001
                          && acEls[1].GetInt64() == 99002;
            Check("22E (DEF-1) Account inspector equipped.ac emits ordered JSON integer IDs (List<long>)",
                acIdsOk,
                $"ac=[{string.Join(",", acEls.Select(e => e.GetRawText()))}]");

            // --- 22E/22F: AC-06 & AC-07 Mail Send (6x 400 guards + 1:1 split + TRT NRE guard) & History/Withdraw ---
            var badTrt = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = "Bad", message = "TRT",
                expireDays = 30, attachments = new[] { new { kind = "item", df = 10490001, cnt = 1, qty = 50, trt = 999999 } }
            });
            var badChara = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = "Bad", message = "Chara",
                expireDays = 30, attachments = new[] { new { kind = "chara", df = 3, cnt = 1, qty = 0, trt = 0 } }
            });
            var badTitle = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = new string('A', 61), message = "Too long",
                expireDays = 30, attachments = new[] { new { kind = "wealth", df = 1, cnt = 10 } }
            });
            var badMsg = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = "Bad Msg", message = new string('M', 161),
                expireDays = 30, attachments = new[] { new { kind = "wealth", df = 1, cnt = 10 } }
            });
            var badItem = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = "Bad Item", message = "x",
                expireDays = 30, attachments = new[] { new { kind = "item", df = 99999999, cnt = 1, qty = 50, trt = 0 } }
            });
            var badWealth = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = "Bad Wealth", message = "x",
                expireDays = 30, attachments = new[] { new { kind = "wealth", df = 999999, cnt = 10 } }
            });

            var coleBeforeMail = await GetColeAsync(http, baseUrl, ses1);
            var sendOk = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single",
                playerIds = new[] { p1 },
                title = "GM Gift",
                message = "Thank you for testing!",
                expireDays = 30,
                attachments = new object[]
                {
                    new { kind = "item", df = 10490001, cnt = 2, qty = 80, trt = 100104 },
                    new { kind = "wealth", df = 1, cnt = 500 }
                }
            });
            var sendDoc = JsonDocument.Parse(await sendOk.Content.ReadAsStringAsync()).RootElement;
            var batchId = sendDoc.GetProperty("batchId").GetString()!;
            var createdIds = sendDoc.GetProperty("results")[0].GetProperty("presentIds").EnumerateArray().Select(e => e.GetInt64()).ToList();

            var pntSum = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/present/Summary", ses1);
            var gmP1 = (pntSum.PNT?.LIST ?? []).FirstOrDefault(p => p.ID == createdIds[0]);
            var gmP2 = (pntSum.PNT?.LIST ?? []).FirstOrDefault(p => p.ID == createdIds[1]);
            var splitOk = createdIds.Count == 2
                          && gmP1 is { ICON: 0, WTH: null, CHR: null } && gmP1.ITEM is [{ DF: 10490001, CNT: 2, QTY: 80, TRT: 100104 }]
                          && gmP2 is { ICON: 1, ITEM: null, CHR: null } && gmP2.WTH is [{ DF: 1, CNT: 500 }];

            // Claim the Wealth present only; then withdraw the batch (should remove the unclaimed item present without touching Cole).
            _ = await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", ses1,
                new PresentReceiveRequest { LIST = [new PresentIdRequest { ID = createdIds[1] }] });
            var coleAfterClaim = await GetColeAsync(http, baseUrl, ses1);
            var histMid = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/mail/history?playerId={p1}")).RootElement;
            var midStatus = histMid.GetProperty("entries").EnumerateArray()
                .FirstOrDefault(e => e.GetProperty("batchId").GetString() == batchId)
                .GetProperty("status").GetString();

            var wdResp = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/withdraw", new { batchId });
            var wdDoc = JsonDocument.Parse(await wdResp.Content.ReadAsStringAsync()).RootElement;
            var pntAfterWd = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/present/Summary", ses1);
            var itemStillPending = (pntAfterWd.PNT?.LIST ?? []).Any(p => p.ID == createdIds[0]);
            var coleAfterWd = await GetColeAsync(http, baseUrl, ses1);

            // Send-all broadcast test
            var sendAll = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "all",
                title = "All Gift",
                message = "Hi all",
                expireDays = 7,
                attachments = new[] { new { kind = "wealth", df = 2, cnt = 100 } }
            });
            var sendAllDoc = JsonDocument.Parse(await sendAll.Content.ReadAsStringAsync()).RootElement;

            // Verify NormalizePresentsLocked strips invalid TRT on real server load (via SQLite state_json seed + home/Enter)
            var ses2 = new SessionData { ID = (int)p2, CNT = 2, CV = 31503 };
            _ = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses2);
            var p2StateJson = ctx.Db.GetStateJson(p2);
            var p2State = JsonSerializer.Deserialize<PlayerGameState>(p2StateJson)!;
            p2State.Presents.Add(new PresentInfoData
            {
                ID = 888888, TTL = "Corrupt", MSG = "", ICON = 0, SND = "2027-01-01 00:00:00", EPR = "2099-01-01 00:00:00",
                ITEM = [new PresentItemInfoData { DF = 10490001, CNT = 1, QTY = 50, TRT = 999999 }]
            });
            ctx.Db.SaveStateJson(p2, JsonSerializer.Serialize(p2State));
            ctx.StateSvc.EvictPlayerState(p2);
            var p2HomeFixed = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses2);
            var badTrtFixOk = (p2HomeFixed.PNT?.LIST ?? []).FirstOrDefault(p => p.ID == 888888)?.ITEM?[0].TRT == 0;

            Check("22F (AC-06/07) Mail Send (6x400 guards, 1:1 split, user_version=1, send-all), History, Withdraw & TRT auto-repair",
                badTrt.StatusCode == HttpStatusCode.BadRequest
                && badChara.StatusCode == HttpStatusCode.BadRequest
                && badTitle.StatusCode == HttpStatusCode.BadRequest
                && badMsg.StatusCode == HttpStatusCode.BadRequest
                && badItem.StatusCode == HttpStatusCode.BadRequest
                && badWealth.StatusCode == HttpStatusCode.BadRequest
                && sendOk.StatusCode == HttpStatusCode.OK
                && splitOk
                && ctx.Db.GetSchemaVersion() == 1
                && ctx.Db.ListGmMailLogs(p1).Count >= 1
                && coleAfterClaim == coleBeforeMail + 500
                && midStatus == "PartiallyClaimed"
                && wdDoc.GetProperty("removedCount").GetInt32() == 1
                && wdDoc.GetProperty("alreadyClaimedCount").GetInt32() == 1
                && !itemStillPending
                && coleAfterWd == coleAfterClaim
                && sendAllDoc.GetProperty("recipientsCount").GetInt32() == 2
                && badTrtFixOk,
                $"guards=6x400, split={splitOk}, cole={coleBeforeMail}->{coleAfterClaim}->{coleAfterWd}, mid={midStatus}, wd={wdDoc.GetProperty("removedCount").GetInt32()}/{wdDoc.GetProperty("alreadyClaimedCount").GetInt32()}, all={sendAllDoc.GetProperty("recipientsCount").GetInt32()}, trtFix={badTrtFixOk}");

            // --- 22G: AC-08 Events & Advent Seasons ---
            var evDoc = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/events")).RootElement;
            var evCount = evDoc.GetProperty("events").GetArrayLength();
            var advCount = evDoc.GetProperty("adventSeasons").GetArrayLength();
            var bnrCount = evDoc.GetProperty("availableBannerFiles").GetArrayLength();
            var noQueryPreview = evDoc.GetProperty("events").EnumerateArray().All(e => !(e.GetProperty("bannerPreviewUrl").GetString() ?? "").Contains('?'));

            var badMetaRuntime = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/update", new { eventId = 68, enabled = true, priority = 77, persistCsv = false });
            var rtToggle = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/update", new { eventId = 68, enabled = true, persistCsv = false });
            var rtOn = ctx.StateSvc.Event.IsEventActiveNow(68);
            var rtReset = await http.PostAsync($"{baseUrl}/admin/gm/events/reset-overrides", new StringContent("{}", Encoding.UTF8, "application/json"));
            var rtOff = !ctx.StateSvc.Event.IsEventActiveNow(68);

            var persistEv = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/update", new { eventId = 68, enabled = true, priority = 123, persistCsv = true });
            var persistEvOk = persistEv.IsSuccessStatusCode && ctx.ConfigStore.Current.EventSchedules.First(e => e.EventId == 68).Priority == 123;
            var advOn = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/advent", new { eventId = 1001, persistCsv = true });
            var adv1001 = ctx.StateSvc.Event.GetActiveAdventEventId() == 1001;
            var advOff = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/advent", new { eventId = 0, persistCsv = true });
            var adv0 = ctx.StateSvc.Event.GetActiveAdventEventId() == 0;

            Check("22G (AC-08) Events (89/19/90 queryless banners), runtime toggle/reset, persist CSV & Advent 1001->0",
                evCount == 89 && advCount == 19 && bnrCount >= 90 && noQueryPreview
                && badMetaRuntime.StatusCode == HttpStatusCode.BadRequest
                && rtToggle.IsSuccessStatusCode && rtOn && rtReset.IsSuccessStatusCode && rtOff
                && persistEvOk && advOn.IsSuccessStatusCode && adv1001 && advOff.IsSuccessStatusCode && adv0,
                $"ev={evCount}, adv={advCount}, bnr={bnrCount}, rt={rtOn}->{!rtOff}, pEv={persistEvOk}, advSw={adv1001}->{adv0}");

            // --- 22H: AC-09 Shop Catalog Editor (12 tabs, qtExp=-1 blank CSV, live Buy) ---
            var shopDoc = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/shop")).RootElement;
            var badShopCat = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/save", new
            {
                isNew = true, shopDf = 9905, categNo = 13, itemDf = 10470001, icon = 0, name = "", kana = "", desc = "",
                count = 1, qty = 80, qtExp = -1, priceWealthDf = 1, priceAmount = 150, rewardKind = "Item",
                rewardWealthDf = 0, rewardWealthCnt = 0, limitKind = "None", limitNum = 0, enabled = true, requiredEventId = 0
            });
            var dupShop = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/save", new
            {
                isNew = true, shopDf = 101, categNo = 1, itemDf = 20010002, icon = 0, name = "", kana = "", desc = "",
                count = 1, qty = 50, qtExp = -1, priceWealthDf = 1, priceAmount = 100, rewardKind = "Item",
                rewardWealthDf = 0, rewardWealthCnt = 0, limitKind = "None", limitNum = 0, enabled = true, requiredEventId = 0
            });
            var saveShop = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/save", new
            {
                isNew = true, shopDf = 9905, categNo = 2, itemDf = 10470001, icon = 0, name = "", kana = "", desc = "",
                count = 1, qty = 80, qtExp = -1, priceWealthDf = 1, priceAmount = 150, rewardKind = "Item",
                rewardWealthDf = 0, rewardWealthCnt = 0, limitKind = "None", limitNum = 0, enabled = true, requiredEventId = 0
            });
            var shopCsvPath = Path.Combine(tempCfg, "table", "ShopCatalog.csv");
            var shopBytes = File.ReadAllBytes(shopCsvPath);
            var hasSingleBom = shopBytes.Length >= 3 && shopBytes[0] == 0xEF && shopBytes[1] == 0xBB && shopBytes[2] == 0xBF && !(shopBytes.Length >= 6 && shopBytes[3] == 0xEF);
            var csvLines = CsvBackupService.ReadCsvPhysicalLines(shopCsvPath);
            var headers = CsvBackupService.SplitCsvLine(csvLines[0]).ToArray();
            var shopDfCol = Array.FindIndex(headers, h => h == "ShopDF");
            var qtExpCol = Array.FindIndex(headers, h => h == "QtExp");
            var row9905 = csvLines.Skip(2).Select(CsvBackupService.SplitCsvLine).FirstOrDefault(c => c.Count > qtExpCol && c[shopDfCol] == "9905");
            var qtExpBlank = row9905 is not null && row9905[qtExpCol] == string.Empty;

            var shopInfo = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses1);
            var found9905 = shopInfo.API!.CTG.First(c => c.NO == 2).LIST.Any(x => x.DF == 9905);
            var buy9905 = ctx.StateSvc.BuyShopComItem(ctx.Db.GetById(p1)!, 9905, 9905);
            var boughtItem = buy9905.InvAdd?.RCK?.FirstOrDefault(i => i.DF == 10470001);
            var expectedQtExp = EnhanceService.ComputeQualityExp(80, ctx.ConfigStore.Current);
            var del9905 = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/delete", new { shopDf = 9905 });

            Check("22H (AC-09) Shop editor (12 tabs, reject cat=13 & dup, blank QtExp CSV auto-fill, live Buy QTEXP, delete)",
                shopDoc.GetProperty("categories").GetArrayLength() == 12
                && badShopCat.StatusCode == HttpStatusCode.BadRequest
                && dupShop.StatusCode == HttpStatusCode.BadRequest
                && saveShop.IsSuccessStatusCode
                && hasSingleBom
                && qtExpBlank
                && found9905
                && buy9905.Err == 0
                && boughtItem is { QTY: 80 } && boughtItem.QTEXP == expectedQtExp
                && del9905.IsSuccessStatusCode
                && !ctx.ConfigStore.Current.ShopCatalog.Any(x => x.ShopDf == 9905),
                $"bom={hasSingleBom}, blankQtExp={qtExpBlank}, liveFound={found9905}, buyErr={buy9905.Err}, qtExp={boughtItem?.QTEXP}/{expectedQtExp}");

            // --- 22I: AC-10 Gacha Banner & Pool Editor + Tutorial 10000 Protection ---
            var realCustomStore = new AoAssetStore(string.Empty, Path.Combine(repoRoot, "CustomBundles"));
            var realAvail = realCustomStore.GetGachaBannerCatalog();
            var tutServable = realAvail.Any(a => a.Name == "banner_gacha_event_tutorial" && a.Servable);
            var b001Unserved = realAvail.Any(a => a.Name == "banner_gacha_event_00001" && !a.Servable);
            var gachaDoc = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/gacha")).RootElement;
            var apiAvail = gachaDoc.GetProperty("availableBanners").EnumerateArray().ToList();
            var apiHas13Slots = apiAvail.Count >= 13;

            var protDisable = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/save", new
            {
                isNew = false, categoryNo = 1, categoryName = "N", gachaDf = 10000, categ = 1, icon = 1, img = "x",
                name = "Tut", desc = "Tut", bannerImg = "banner_gacha_event_tutorial", priceWealthDf = 1,
                price1 = 0, price10 = 0, priceP = 10, sellId = 1, sellGrpId = 1, lotCount = 1, dispOrder = "1",
                sellOptions = new[] { new { sellId = 1, sellGrpId = 1, wealthDf = 1, wealthCnt = 0, lotCount = 1 } },
                tutorialOnly = true, enabled = false, guaranteedMinGrade = 2
            });
            var protNoTut = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/save", new
            {
                isNew = false, categoryNo = 1, categoryName = "N", gachaDf = 10000, categ = 1, icon = 1, img = "x",
                name = "Tut", desc = "Tut", bannerImg = "banner_gacha_event_tutorial", priceWealthDf = 1,
                price1 = 0, price10 = 0, priceP = 10, sellId = 1, sellGrpId = 1, lotCount = 1, dispOrder = "1",
                sellOptions = new[] { new { sellId = 1, sellGrpId = 1, wealthDf = 1, wealthCnt = 0, lotCount = 1 } },
                tutorialOnly = false, enabled = true, guaranteedMinGrade = 2
            });
            var protDel = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/delete", new { gachaDf = 10000, deletePool = false });
            var protEmptyPool = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/pool/save", new { gachaDf = 10000, entries = Array.Empty<object>() });
            var badQueryUrl = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/save", new
            {
                isNew = true, categoryNo = 1, categoryName = "N", gachaDf = 29999, categ = 1, icon = 1, img = "x",
                name = "BadUrl", desc = "BadUrl", bannerImg = "http://127.0.0.1:18180/banners/en_banner_ev_14.png?lang=en", priceWealthDf = 1,
                price1 = 100, price10 = 1000, priceP = 1, sellId = 299991, sellGrpId = 29999, lotCount = 1, dispOrder = "99",
                sellOptions = new[] { new { sellId = 299991, sellGrpId = 29999, wealthDf = 1, wealthCnt = 100, lotCount = 1 } },
                tutorialOnly = false, enabled = true, guaranteedMinGrade = 3
            });
            var saveBanner = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/save", new
            {
                isNew = true, categoryNo = 1, categoryName = "Test", gachaDf = 29999, categ = 1, icon = 1, img = "banner_shop_event_S_00004",
                name = "GM Banner", desc = "Test", bannerImg = "banner_gacha_event_00001", priceWealthDf = 1,
                price1 = 100, price10 = 1000, priceP = 1, sellId = 299991, sellGrpId = 29999, lotCount = 1, dispOrder = "99",
                sellOptions = new[] { new { sellId = 299991, sellGrpId = 29999, wealthDf = 1, wealthCnt = 100, lotCount = 1 } },
                tutorialOnly = false, enabled = true, guaranteedMinGrade = 3
            });
            var saveBannerDoc = JsonDocument.Parse(await saveBanner.Content.ReadAsStringAsync()).RootElement;
            var hasUnservedWarn = saveBannerDoc.GetProperty("warnings").GetArrayLength() > 0;
            var savePool = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/pool/save", new
            {
                gachaDf = 29999,
                entries = new object[]
                {
                    new { itemDf = 20090001, weight = 70, qty = 60, qtExp = 90358, grade = 2, lv = 1, traitId = 0, isPickup = true, entryKind = "Item" },
                    new { itemDf = 3, weight = 30, qty = 0, qtExp = 0, grade = 3, lv = 1, traitId = 0, isPickup = true, entryKind = "Chara" }
                }
            });
            var lot29999 = ctx.StateSvc.ExecuteGachaLot(ctx.Db.GetById(p1)!, 29999, 299991, 1);
            var delBanner = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/delete", new { gachaDf = 29999, deletePool = true });

            Check("22I (AC-10) Gacha editor (4x Tutorial 10000 protections, unserved warning, queryless URL guard, save+roll+delete)",
                tutServable && b001Unserved && apiHas13Slots
                && protDisable.StatusCode == HttpStatusCode.BadRequest
                && protNoTut.StatusCode == HttpStatusCode.BadRequest
                && protDel.StatusCode == HttpStatusCode.BadRequest
                && protEmptyPool.StatusCode == HttpStatusCode.BadRequest
                && badQueryUrl.StatusCode == HttpStatusCode.BadRequest
                && saveBanner.IsSuccessStatusCode && hasUnservedWarn
                && savePool.IsSuccessStatusCode
                && lot29999.Err == 0
                && delBanner.IsSuccessStatusCode
                && !ctx.ConfigStore.Current.GachaBanners.Any(b => b.GachaDf == 29999)
                && !ctx.ConfigStore.Current.GachaPools.Any(p => p.GachaDf == 29999),
                $"tut={tutServable}, unserved={b001Unserved}, warn={hasUnservedWarn}, lotErr={lot29999.Err}");

            // --- 22J: AC-11 CSV Backups, 20-Rotation, Watcher Ignore & Rollback ---
            // Let any watcher debounce queued by 22I's atomic table move settle before snapshotting ReloadCount.
            await Task.Delay(750);
            var reloadsBeforeWatcher = ctx.ConfigStore.ReloadCount;
            var dummyBackupPath = Path.Combine(ctx.CsvBackups.BackupDir, "ShopCatalog_20270101_000000_000.csv");
            Directory.CreateDirectory(ctx.CsvBackups.BackupDir);
            File.WriteAllText(dummyBackupPath, File.ReadAllText(shopCsvPath), Encoding.UTF8);
            File.WriteAllText(shopCsvPath + ".gm.tmp", "temp", Encoding.UTF8);
            await Task.Delay(750);
            var watcherIgnored = ctx.ConfigStore.ReloadCount == reloadsBeforeWatcher;
            if (File.Exists(shopCsvPath + ".gm.tmp")) File.Delete(shopCsvPath + ".gm.tmp");

            // Rollback on invalid CSV write
            var rollbackRes = ctx.CsvBackups.WriteTableAtomic("ShopCatalog", lines => [lines[0], lines[1], ",BAD,NOT_INT,ROW"]);
            var rollbackOk = !rollbackRes.Ok && ctx.ConfigStore.Current.ShopCatalog.Count > 0;

            // Rotation: write 22 times -> keep <= 20 backups for ShopCatalog
            for (var i = 0; i < 22; i++)
            {
                _ = ctx.CsvBackups.WriteTableAtomic("ShopCatalog", lines => [.. lines]);
            }
            var shopBackups = ctx.CsvBackups.ListBackups("ShopCatalog");
            var rotOk = shopBackups.Count == CsvBackupService.MaxBackupsPerTable;

            var badTrav = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/backups/restore", new { fileName = "../ShopCatalog.csv" });
            var restoreOk = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/backups/restore", new { fileName = shopBackups[0].FileName });

            Check("22J (AC-11) CSV Backup rotation (22->20), Watcher ignores backups/ & *.gm.tmp, auto-rollback & restore traversal guard",
                watcherIgnored && rollbackOk && rotOk
                && badTrav.StatusCode == HttpStatusCode.BadRequest
                && restoreOk.IsSuccessStatusCode,
                $"watcherIgnored={watcherIgnored}, rollback={rollbackOk}, rotCount={shopBackups.Count}, badTrav={badTrav.StatusCode}, restore={restoreOk.StatusCode}");

            // --- 22K: AC-01 & AC-02 Equip QTY 101..120, Disassemble <=100, Legacy ID=1619 Auto-Heal & Choice A (Lv>=50) ---
            InventoryInfoData CreateInv(long id, int df, int categ, int qty, int plc = 2, int ec = 0) =>
                ctx.StateSvc.Store.CreateInventoryItem(id, df, categ, qty, plc, ec, -1, 0);
            (bool IsNew, int ExcWealthDf) RecruitChara(PlayerGameState st, int df, int grd) =>
                ctx.StateSvc.AlchemyAndShop.RecruitPlayableCharaLocked(st, df, grd);

            var eq50 = CreateInv(1, 20010002, 20, qty: 50);
            var eq100 = CreateInv(2, 20010002, 20, qty: 100);
            var eq105 = CreateInv(3, 20010002, 20, qty: 105);
            var eq115 = CreateInv(4, 20010002, 20, qty: 115);
            var eq120 = CreateInv(5, 20010002, 20, qty: 120);
            var mat120 = CreateInv(6, 10490001, 12, qty: 120);
            var createOk = eq50.QTYLM == 100 && eq100.QTYLM == 100
                           && eq105.QTYLM == 120 && eq115.QTYLM == 120 && eq120.QTYLM == 120
                           && eq115.STT is { LVCAP: 70, LVBRK: 5 }
                           && eq120.STT is { LVCAP: 80, LVBRK: 6 }
                           && mat120 is { QTY: 100, QTYLM: 100 };

            var badNonEqQtyMail = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = "Bad", message = "q120",
                expireDays = 7, attachments = new[] { new { kind = "item", df = 10490001, cnt = 1, qty = 120, trt = 0 } }
            });
            var okCertTraitMail = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = "Cert", message = "10950010",
                expireDays = 7, attachments = new[] { new { kind = "item", df = 10950010, cnt = 1, qty = 80, trt = 102108 } }
            });

            // Legacy Face Veil ID=1619 + Disassemble QTY=120 clamp on fresh account p3
            var p3Acc = ctx.Db.CreateAccount("Legacy1619", "Hero1619", setActive: false);
            var p3 = p3Acc.Id;
            var ses3 = new SessionData { ID = (int)p3, CNT = 2, CV = 31503 };
            _ = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses3);
            var st3 = JsonSerializer.Deserialize<PlayerGameState>(ctx.Db.GetStateJson(p3))!;
            st3.AppliedMigrations.Remove("equip_qtylm_sync_v1");
            var hero3 = st3.Party.MMB!.First(m => m.DF == 1);
            hero3.EXP = StarterStateBuilder.GetExpBounds(hero3.EXP_LV, 15, ctx.ConfigStore.Current).Min;
            StarterStateBuilder.SyncLevelFromExp(hero3, ctx.ConfigStore.Current);
            hero3.EQU ??= new EquipDataModel();
            hero3.EQU.AC = [new EquipAccessoryData { NO = 1, ID = 1619 }];
            st3.Inventory.EQU ??= [];
            st3.Inventory.EQU.Add(new InventoryInfoData
            {
                ID = 1619, DF = 40010022, CATEG = 40, QTY = 120, QTYLM = 100, QUA = 1,
                STT = new InventoryStatusData { LV = 1, LVCAP = 60, LVBRK = 4, EXP = 0 },
                EC = 1, PLC = 3, QTEXP = 1000000
            });
            var disEq120 = CreateInv(1620, 20010002, 20, qty: 120, plc: 2, ec: 0);
            var altWr1621 = CreateInv(1621, 20010002, 20, qty: 20, plc: 2, ec: 0);
            st3.Inventory.RCK ??= [];
            st3.Inventory.RCK.Add(disEq120);
            st3.Inventory.RCK.Add(altWr1621);
            ctx.Db.SaveStateJson(p3, JsonSerializer.Serialize(st3));
            ctx.StateSvc.EvictPlayerState(p3);

            var home3First = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses3);
            var f1619 = home3First.INV?.EQU?.FirstOrDefault(i => i.ID == 1619);
            var keptOnLoad1 = (home3First.PTY?.MMB?.First(m => m.DF == 1).EQU?.AC ?? []).Any(a => a.ID == 1619);
            var healed1619 = f1619 is { QTY: 120, QTYLM: 120, STT: { LVCAP: 80, LVBRK: 6 } };

            // Reload #2 idempotency
            ctx.StateSvc.EvictPlayerState(p3);
            var home3Second = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses3);
            var keptOnLoad2 = (home3Second.PTY?.MMB?.First(m => m.DF == 1).EQU?.AC ?? []).Any(a => a.ID == 1619);

            // Disassemble QTY=120 equip -> material QTY must clamp <= 100
            var dis3 = ctx.StateSvc.ExecuteGachaDisassemble(p3Acc, new GachaDisassembleRequest
            {
                DF = 20003,
                LOT = [new GachaDisassembleLotRequest { NO = 1, ID = 1620 }]
            });
            var disMatsClamped = (dis3.InvAdd?.RCK?.Count ?? 0) > 0
                                 && dis3.InvAdd!.RCK!.All(i => i.QTY == 100 && i.QTYLM == 100);

            // Swapping WR to a different weapon (1621) on Hero Lv 15 must KEEP already-equipped ID=1619
            var curWrId = home3Second.PTY!.MMB!.First(m => m.DF == 1).EQU!.WR;
            var curBdId = home3Second.PTY!.MMB!.First(m => m.DF == 1).EQU!.BD;
            var eqSwapRes = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/equip/Choose", ses3,
                new PartyEquipChooseRequest
                {
                    DF = 1,
                    EQU = new EquipSlotData
                    {
                        WR = 1621,
                        BD = curBdId,
                        AC = [new EquipAccessorySlotData { NO = 1, ID = 1619 }]
                    }
                });
            var heroAfterSwap = eqSwapRes.PTY?.MMB?.First(m => m.DF == 1);
            var keptAfterSwap = heroAfterSwap?.EQU?.WR == 1621
                                && (heroAfterSwap?.EQU?.AC ?? []).Any(a => a.ID == 1619);

            // Unequip ID=1619 -> re-equip attempt on Hero Lv 15 must be BLOCKED (Choice A)
            _ = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/equip/Choose", ses3,
                new PartyEquipChooseRequest
                {
                    DF = 1,
                    EQU = new EquipSlotData
                    {
                        WR = curWrId,
                        BD = curBdId,
                        AC = []
                    }
                });
            var reEquipLv15 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/equip/Choose", ses3,
                new PartyEquipChooseRequest
                {
                    DF = 1,
                    EQU = new EquipSlotData
                    {
                        WR = curWrId,
                        BD = curBdId,
                        AC = [new EquipAccessorySlotData { NO = 1, ID = 1619 }]
                    }
                });
            var blockedLv15 = !(reEquipLv15.PTY?.MMB?.First(m => m.DF == 1).EQU?.AC ?? []).Any(a => a.ID == 1619);

            // Raise Hero to Lv 50 -> re-equip succeeds
            var st3Lv50 = JsonSerializer.Deserialize<PlayerGameState>(ctx.Db.GetStateJson(p3))!;
            var h3Lv50 = st3Lv50.Party.MMB!.First(m => m.DF == 1);
            h3Lv50.GRD = 5;
            h3Lv50.LVCAP = 50;
            h3Lv50.EXP = StarterStateBuilder.GetExpBounds(h3Lv50.EXP_LV, 50, ctx.ConfigStore.Current).Min;
            StarterStateBuilder.SyncLevelFromExp(h3Lv50, ctx.ConfigStore.Current);
            ctx.Db.SaveStateJson(p3, JsonSerializer.Serialize(st3Lv50));
            ctx.StateSvc.EvictPlayerState(p3);
            var reEquipLv50 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/equip/Choose", ses3,
                new PartyEquipChooseRequest
                {
                    DF = 1,
                    EQU = new EquipSlotData
                    {
                        WR = curWrId,
                        BD = curBdId,
                        AC = [new EquipAccessorySlotData { NO = 1, ID = 1619 }]
                    }
                });
            var allowedLv50 = (reEquipLv50.PTY?.MMB?.First(m => m.DF == 1).EQU?.AC ?? []).Any(a => a.ID == 1619);

            Check("22K (AC-01/02) Equip QTY 101..120, non-equip <=100, Disassemble clamp, legacy ID=1619 heal & Choice A (Lv15 vs Lv50)",
                createOk
                && badNonEqQtyMail.StatusCode == HttpStatusCode.BadRequest
                && okCertTraitMail.IsSuccessStatusCode
                && healed1619 && keptOnLoad1 && keptOnLoad2 && disMatsClamped
                && keptAfterSwap && blockedLv15 && allowedLv50,
                $"create={createOk}, heal={healed1619}, keep={keptOnLoad1}/{keptOnLoad2}/{keptAfterSwap}, disClamp={disMatsClamped}, lv15Blk={blockedLv15}, lv50Ok={allowedLv50}");

            // --- 22L: AC-03, AC-07, AC-10, AC-11 GachaPool guards + Recruit guard + QTEXP=0 auto-compute ---
            var repoGachaPool = CsvBackupService.ReadCsvPhysicalLines(Path.Combine(repoRoot, "config", "table", "GachaPool.csv"))
                .Skip(2)
                .Select(CsvBackupService.SplitCsvLine)
                .ToList();
            var repoHasBadCharas = repoGachaPool.Any(r => r.Count >= 11 && r[10] == "Chara" && r[2] is "1" or "2" or "8" or "9");
            var gpNonEquip = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/pool/save", new
            {
                gachaDf = 20003,
                entries = new[] { new { itemDf = 10490001, weight = 10, qty = 50, qtExp = 0, grade = 2, lv = 1, traitId = 0, isPickup = false, entryKind = "Item" } }
            });
            var gpBadChara8 = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/pool/save", new
            {
                gachaDf = 20001,
                entries = new[] { new { itemDf = 8, weight = 10, qty = 0, qtExp = 0, grade = 4, lv = 1, traitId = 0, isPickup = false, entryKind = "Chara" } }
            });
            var gpBadChara1 = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/pool/save", new
            {
                gachaDf = 20001,
                entries = new[] { new { itemDf = 1, weight = 10, qty = 0, qtExp = 0, grade = 4, lv = 1, traitId = 0, isPickup = false, entryKind = "Chara" } }
            });
            var combatSkillId = ctx.StateSvc.Master.GetSkillMasterLookup().ById.Values.First(sk => sk.SkillLv > 0 && sk.InventoryKind == -1).Id;
            var mailCombatTrt = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = "Bad", message = "combat",
                expireDays = 7, attachments = new[] { new { kind = "item", df = 20090001, cnt = 1, qty = 50, trt = combatSkillId } }
            });
            var mailMismatchEq = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = "Bad", message = "mismatchEq",
                expireDays = 7, attachments = new[] { new { kind = "item", df = 20090001, cnt = 1, qty = 50, trt = 100101 } }
            });
            var mailMismatchIt = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p1 }, title = "Bad", message = "mismatchIt",
                expireDays = 7, attachments = new[] { new { kind = "item", df = 10490001, cnt = 1, qty = 50, trt = 102107 } }
            });
            var recruitGuardOk = false;
            var stCheck = JsonSerializer.Deserialize<PlayerGameState>(ctx.Db.GetStateJson(p3))!;
            var mmbBefore = stCheck.Party.MMB!.Count;
            var r1 = RecruitChara(stCheck, 1, 3);
            var r2 = RecruitChara(stCheck, 2, 3);
            var r8 = RecruitChara(stCheck, 8, 3);
            recruitGuardOk = !r1.IsNew && r1.ExcWealthDf == 6 && !r2.IsNew && r2.ExcWealthDf == 6 && !r8.IsNew && stCheck.Party.MMB.Count == mmbBefore;

            // QTEXP=0 auto-compute on SaveGachaPool + ExecuteGachaLot when CSV QtExp=0
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/save", new
            {
                isNew = true, categoryNo = 1, categoryName = "QtTest", gachaDf = 29998, categ = 1, icon = 1, img = "banner_shop_event_S_00004",
                name = "Qt0", desc = "Qt0", bannerImg = "banner_gacha_event_tutorial", priceWealthDf = 1,
                price1 = 0, price10 = 0, priceP = 1, sellId = 299981, sellGrpId = 29998, lotCount = 1, dispOrder = "98",
                sellOptions = new[] { new { sellId = 299981, sellGrpId = 29998, wealthDf = 1, wealthCnt = 0, lotCount = 1 } },
                tutorialOnly = false, enabled = true, guaranteedMinGrade = 2
            });
            var savePool0 = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/pool/save", new
            {
                gachaDf = 29998,
                entries = new[] { new { itemDf = 20090001, weight = 100, qty = 80, qtExp = 0, grade = 2, lv = 1, traitId = 0, isPickup = true, entryKind = "Item" } }
            });
            var expQt80 = EnhanceService.ComputeQualityExp(80, ctx.ConfigStore.Current);
            var storedQt80 = ctx.ConfigStore.Current.GachaPools.FirstOrDefault(x => x.GachaDf == 29998)?.QtExp ?? 0;
            // Force raw CSV QtExp=0 and roll via ExecuteGachaLot
            _ = ctx.CsvBackups.WriteTableAtomic("GachaPool", lines =>
                lines.Select(l => l.StartsWith(",29998,", StringComparison.Ordinal) ? ",29998,20090001,100,80,0,2,1,0,1,Item" : l).ToList());
            var rollQt0 = ctx.StateSvc.ExecuteGachaLot(p3Acc, 29998, 299981, 1);
            var rolledItemQtExp = rollQt0.InvAdd?.RCK?.FirstOrDefault()?.QTEXP ?? 0;
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/delete", new { gachaDf = 29998, deletePool = true });

            Check("22L (AC-03/07/10/11) GachaPool equip/chara/trait guards, Recruit 1/2/8 block & QTEXP=0 auto-compute",
                !repoHasBadCharas
                && gpNonEquip.StatusCode == HttpStatusCode.BadRequest
                && gpBadChara8.StatusCode == HttpStatusCode.BadRequest
                && gpBadChara1.StatusCode == HttpStatusCode.BadRequest
                && mailCombatTrt.StatusCode == HttpStatusCode.BadRequest
                && mailMismatchEq.StatusCode == HttpStatusCode.BadRequest
                && mailMismatchIt.StatusCode == HttpStatusCode.BadRequest
                && recruitGuardOk
                && savePool0.IsSuccessStatusCode
                && storedQt80 == expQt80
                && rolledItemQtExp == expQt80,
                $"badCsv={repoHasBadCharas}, gp={gpNonEquip.StatusCode}/{gpBadChara8.StatusCode}, trt={mailCombatTrt.StatusCode}/{mailMismatchEq.StatusCode}/{mailMismatchIt.StatusCode}, rec={recruitGuardOk}, qt80={storedQt80}/{rolledItemQtExp}/{expQt80}");

            // --- 22M: AC-04 & AC-12 Shop mutual exclusion, LimitKind/Icon/Count guards & Empty Shop GetShopComDetail ---
            var shLim0 = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/save", new
            {
                isNew = true, shopDf = 9910, categNo = 2, itemDf = 10470001, icon = 0, name = "", kana = "", desc = "",
                count = 1, qty = 50, qtExp = -1, priceWealthDf = 1, priceAmount = 10, rewardKind = "Item",
                rewardWealthDf = 0, rewardWealthCnt = 0, limitKind = "Daily", limitNum = 0, enabled = true, requiredEventId = 0
            });
            var shBadIcon = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/save", new
            {
                isNew = true, shopDf = 9910, categNo = 2, itemDf = 10470001, icon = 99999999, name = "", kana = "", desc = "",
                count = 1, qty = 50, qtExp = -1, priceWealthDf = 1, priceAmount = 10, rewardKind = "Item",
                rewardWealthDf = 0, rewardWealthCnt = 0, limitKind = "None", limitNum = 0, enabled = true, requiredEventId = 0
            });
            var shCnt100 = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/save", new
            {
                isNew = true, shopDf = 9910, categNo = 2, itemDf = 10470001, icon = 0, name = "", kana = "", desc = "",
                count = 100, qty = 50, qtExp = -1, priceWealthDf = 1, priceAmount = 10, rewardKind = "Item",
                rewardWealthDf = 0, rewardWealthCnt = 0, limitKind = "None", limitNum = 0, enabled = true, requiredEventId = 0
            });
            var shWthClean = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/save", new
            {
                isNew = true, shopDf = 9911, categNo = 9, itemDf = 10470001, icon = 0, name = "", kana = "", desc = "",
                count = 5, qty = 80, qtExp = 999, priceWealthDf = 1, priceAmount = 10, rewardKind = "Wealth",
                rewardWealthDf = 55, rewardWealthCnt = 1, limitKind = "None", limitNum = 7, enabled = true, requiredEventId = 0
            });
            var shItClean = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/save", new
            {
                isNew = true, shopDf = 9912, categNo = 2, itemDf = 10470001, icon = 0, name = "", kana = "", desc = "",
                count = 1, qty = 50, qtExp = -1, priceWealthDf = 1, priceAmount = 10, rewardKind = "Item",
                rewardWealthDf = 55, rewardWealthCnt = 5, limitKind = "None", limitNum = 9, enabled = true, requiredEventId = 0
            });
            var wRow = ctx.ConfigStore.Current.ShopCatalog.FirstOrDefault(x => x.ShopDf == 9911);
            var iRow = ctx.ConfigStore.Current.ShopCatalog.FirstOrDefault(x => x.ShopDf == 9912);
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/delete", new { shopDf = 9911 });
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/delete", new { shopDf = 9912 });

            // Empty Shop Detail (AC-04): temporarily disable all rows, call Detail HTTP, then restore backup
            var emptyShopRes = ctx.CsvBackups.WriteTableAtomic("ShopCatalog", lines =>
            {
                var hdrs = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
                var enCol = Array.FindIndex(hdrs, h => h == "Enabled");
                var outLines = new List<string> { lines[0], lines[1] };
                foreach (var l in lines.Skip(2))
                {
                    if (string.IsNullOrWhiteSpace(l)) continue;
                    var cols = CsvBackupService.SplitCsvLine(l);
                    if (cols.Count > enCol && !cols[0].StartsWith("//", StringComparison.Ordinal)) cols[enCol] = "0";
                    outLines.Add(CsvBackupService.JoinCsvLine(cols));
                }
                return outLines;
            });
            var emptyDetailResp = await PostAoAsync<ShopComShowResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Show", ses1, new ShopComShowRequest { DF = 101 });
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/backups/restore", new { fileName = emptyShopRes.BackupFiles[0] });

            Check("22M (AC-04/12) Shop mutual exclusion, Limit/Icon/Count guards & empty shop Detail returns 200 (no 500)",
                shLim0.StatusCode == HttpStatusCode.BadRequest
                && shBadIcon.StatusCode == HttpStatusCode.BadRequest
                && shCnt100.StatusCode == HttpStatusCode.BadRequest
                && shWthClean.IsSuccessStatusCode && wRow is { ItemDf: 0, Count: 0, Qty: 50, QtExp: 0, LimitNum: 0 }
                && shItClean.IsSuccessStatusCode && iRow is { RewardWealthDf: 0, RewardWealthCnt: 0, LimitNum: 0 }
                && emptyDetailResp.ERR == 0 && (emptyDetailResp.API?.ITM.Length ?? -1) == 0,
                $"lim0={shLim0.StatusCode}, icon={shBadIcon.StatusCode}, cnt100={shCnt100.StatusCode}, emptyErr={emptyDetailResp.ERR}");

            // --- 22N: AC-06 int32 Wealth Overflow Guard ---
            var p4Acc = ctx.Db.CreateAccount("WealthCap", "WealthHero", setActive: false);
            var p4 = p4Acc.Id;
            var ses4 = new SessionData { ID = (int)p4, CNT = 2, CV = 31503 };
            _ = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses4);
            var mCap1 = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p4 }, title = "Cap1", message = "Max",
                expireDays = 7, attachments = new[] { new { kind = "wealth", df = 1, cnt = 999_999_999 } }
            });
            var mCap2 = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p4 }, title = "Cap2", message = "Max",
                expireDays = 7, attachments = new[] { new { kind = "wealth", df = 1, cnt = 999_999_999 } }
            });
            _ = await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", ses4, new PresentReceiveRequest { LIST = [] });
            var coleAtCap = await GetColeAsync(http, baseUrl, ses4);
            var spendAtCap = ctx.StateSvc.BuyShopComItem(p4Acc, 201, 201);
            var coleAfterSpend = await GetColeAsync(http, baseUrl, ses4);

            Check("22N (AC-06) int32 Wealth overflow guard clamps 2x 999,999,999 to 999,999,999 & spends cleanly",
                mCap1.IsSuccessStatusCode && mCap2.IsSuccessStatusCode
                && coleAtCap == 999_999_999
                && spendAtCap.Err == 0
                && coleAfterSpend < coleAtCap && coleAfterSpend > 999_000_000,
                $"cap={coleAtCap}, after={coleAfterSpend}, buyErr={spendAtCap.Err}");

            // --- 22O: AC-08 Rucksack Capacity Guard (PresentReceive OG PRD=113 & BuyShopComItem ERR=1) ---
            var p5Acc = ctx.Db.CreateAccount("FullRuck", "RuckHero", setActive: false);
            var p5 = p5Acc.Id;
            var ses5 = new SessionData { ID = (int)p5, CNT = 2, CV = 31503 };
            _ = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses5);
            var st5 = JsonSerializer.Deserialize<PlayerGameState>(ctx.Db.GetStateJson(p5))!;
            st5.Presents.Clear();
            st5.Inventory.RCK ??= [];
            var rckCap = ctx.ConfigStore.Current.Global.RucksackSize;
            while (st5.Inventory.RCK.Count < rckCap)
            {
                st5.Inventory.RCK.Add(CreateInv(++st5.NextItemId, 10010001, 11, qty: 20, plc: 2));
            }
            ctx.Db.SaveStateJson(p5, JsonSerializer.Serialize(st5));
            ctx.StateSvc.EvictPlayerState(p5);

            var rckSend = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single", playerIds = new[] { p5 }, title = "Full", message = "Test",
                expireDays = 7,
                attachments = new object[]
                {
                    new { kind = "wealth", df = 1, cnt = 500 },
                    new { kind = "item", df = 10490001, cnt = 2, qty = 50, trt = 0 }
                }
            });
            var rckSendDoc = JsonDocument.Parse(await rckSend.Content.ReadAsStringAsync()).RootElement;
            var rckPids = rckSendDoc.GetProperty("results")[0].GetProperty("presentIds").EnumerateArray().Select(e => e.GetInt64()).ToList();
            var wthPid = rckPids[0];
            var itmPid = rckPids[1];
            var cole5Before = await GetColeAsync(http, baseUrl, ses5);

            // Partial claim (Wealth succeeds, Item returns PRD REASON=113, ERR=0, POP=null)
            var recvPartial = await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", ses5, new PresentReceiveRequest { LIST = [] });
            var cole5After = await GetColeAsync(http, baseUrl, ses5);
            // All-blocked claim (Item still remains in PNT)
            var recvAllBlocked = await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", ses5, new PresentReceiveRequest { LIST = [] });

            // Shop Item blocked (ERR=1, no deduction) vs Wealth-only allowed (ShopDF=9913)
            var buyFullItem = ctx.StateSvc.BuyShopComItem(p5Acc, 201, 201);
            var cole5AfterBlockedBuy = await GetColeAsync(http, baseUrl, ses5);
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/save", new
            {
                isNew = true, shopDf = 9913, categNo = 9, itemDf = 0, icon = 0, name = "", kana = "", desc = "",
                count = 0, qty = 50, qtExp = -1, priceWealthDf = 1, priceAmount = 10, rewardKind = "Wealth",
                rewardWealthDf = 55, rewardWealthCnt = 1, limitKind = "None", limitNum = 0, enabled = true, requiredEventId = 0
            });
            var buyFullWth = ctx.StateSvc.BuyShopComItem(p5Acc, 9913, 9913);
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/delete", new { shopDf = 9913 });

            Check("22O (AC-08) Rucksack guard: PresentReceive ERR=0/POP=null/PRD=113 (partial+full-block) & Shop Item ERR=1 vs Wealth ERR=0",
                recvPartial.ERR == 0 && recvPartial.POP is null
                && recvPartial.API!.PRD.Any(x => x.ID == itmPid && x.REASON == 113)
                && cole5After == cole5Before + 500
                && !(recvPartial.PNT?.LIST ?? []).Any(x => x.ID == wthPid)
                && (recvPartial.PNT?.LIST ?? []).Any(x => x.ID == itmPid)
                && recvAllBlocked.ERR == 0 && recvAllBlocked.POP is null
                && recvAllBlocked.API!.PRD.Any(x => x.ID == itmPid && x.REASON == 113)
                && buyFullItem.Err == 1 && (buyFullItem.Pop?.Count ?? 0) > 0
                && cole5AfterBlockedBuy == cole5After
                && buyFullWth.Err == 0,
                $"partPrd={recvPartial.API?.PRD.Count}, blkPrd={recvAllBlocked.API?.PRD.Count}, shopItem={buyFullItem.Err}, shopWth={buyFullWth.Err}");

            // --- 22P: AC-09 & AC-13 GetGachaInfo no-fallback, Banner LotCount/Price sync, Chara Grade>=2 & GetGachaShow isolation ---
            var badLot5 = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/save", new
            {
                isNew = true, categoryNo = 1, categoryName = "Bad", gachaDf = 29997, categ = 1, icon = 1, img = "x",
                name = "Lot5", desc = "Lot5", bannerImg = "banner_gacha_event_tutorial", priceWealthDf = 1,
                price1 = 100, price10 = 1000, priceP = 1, sellId = 299971, sellGrpId = 29997, lotCount = 5, dispOrder = "97",
                sellOptions = new[] { new { sellId = 299971, sellGrpId = 29997, wealthDf = 1, wealthCnt = 500, lotCount = 5 } },
                tutorialOnly = false, enabled = true, guaranteedMinGrade = 3
            });
            var emptyPoolBanner = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/save", new
            {
                isNew = true, categoryNo = 1, categoryName = "Emp", gachaDf = 29997, categ = 1, icon = 1, img = "x",
                name = "Empty", desc = "Empty", bannerImg = "banner_gacha_event_tutorial", priceWealthDf = 1,
                price1 = 99, price10 = 999, priceP = 1, sellId = 299971, sellGrpId = 29997, lotCount = 1, dispOrder = "97",
                sellOptions = new[]
                {
                    new { sellId = 299971, sellGrpId = 29997, wealthDf = 1, wealthCnt = 111, lotCount = 1 },
                    new { sellId = 299972, sellGrpId = 29997, wealthDf = 1, wealthCnt = 1110, lotCount = 10 }
                },
                tutorialOnly = false, enabled = true, guaranteedMinGrade = 3
            });
            var emptyPoolDoc = JsonDocument.Parse(await emptyPoolBanner.Content.ReadAsStringAsync()).RootElement;
            var emptyPoolWarn = emptyPoolDoc.GetProperty("warnings").EnumerateArray().Any(w => (w.GetString() ?? "").Contains("empty pool", StringComparison.OrdinalIgnoreCase));
            var syncedBanner = ctx.ConfigStore.Current.GachaBanners.FirstOrDefault(b => b.GachaDf == 29997);
            var priceSynced = syncedBanner is { Price1: 111, Price10: 1110 };
            var badCharaGrd1 = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/pool/save", new
            {
                gachaDf = 29997,
                entries = new[] { new { itemDf = 3, weight = 10, qty = 0, qtExp = 0, grade = 1, lv = 1, traitId = 0, isPickup = true, entryKind = "Chara" } }
            });
            var showEmpty = ctx.StateSvc.GetGachaShow(29997);
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/delete", new { gachaDf = 29997, deletePool = false });

            // Disable all non-tutorial banners temporarily -> post-tutorial account must see CTG=[] (no 10000!)
            var disGachaRes = ctx.CsvBackups.WriteTableAtomic("GachaBanner", lines =>
            {
                var hdrs = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
                var tutCol = Array.FindIndex(hdrs, h => h == "TutorialOnly");
                var enCol = Array.FindIndex(hdrs, h => h == "Enabled");
                var outLines = new List<string> { lines[0], lines[1] };
                foreach (var l in lines.Skip(2))
                {
                    if (string.IsNullOrWhiteSpace(l)) continue;
                    var cols = CsvBackupService.SplitCsvLine(l);
                    if (cols.Count > Math.Max(tutCol, enCol) && !cols[0].StartsWith("//", StringComparison.Ordinal) && cols[tutCol] != "1")
                        cols[enCol] = "0";
                    outLines.Add(CsvBackupService.JoinCsvLine(cols));
                }
                return outLines;
            });
            var postTutoInfo = ctx.StateSvc.AlchemyAndShop.GetGachaInfo(ctx.Db.GetById(p1)!);
            var inTutoAcc = ctx.Db.CreateAccount("InTuto", "TutoG", setActive: false);
            var inTutoInfo = ctx.StateSvc.AlchemyAndShop.GetGachaInfo(inTutoAcc);
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/backups/restore", new { fileName = disGachaRes.BackupFiles[0] });

            Check("22P (AC-09/13) Gacha post-tutorial CTG=[] (no 10000 leak), LotCount/Price sync, Grade>=2 & empty GetGachaShow isolation",
                badLot5.StatusCode == HttpStatusCode.BadRequest
                && emptyPoolBanner.IsSuccessStatusCode && emptyPoolWarn && priceSynced
                && badCharaGrd1.StatusCode == HttpStatusCode.BadRequest
                && (showEmpty.PKU?.CHR?.Count ?? -1) == 0 && (showEmpty.PKU?.ITM?.Count ?? -1) == 0
                && postTutoInfo.CTG.Count == 0
                && inTutoInfo.CTG.SelectMany(c => c.LIST).Any(b => b.DF == 10000),
                $"lot5={badLot5.StatusCode}, warn={emptyPoolWarn}, sync={priceSynced}, grd1={badCharaGrd1.StatusCode}, postCtg={postTutoInfo.CTG.Count}");

            // --- 22Q: AC-14 Events Advent ShowHomeBanner/ShowGateMapBanner sync, BuildHomeBanners & warnings ---
            var advPersist = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/advent", new { eventId = 1001, persistCsv = true });
            var advRow = ctx.ConfigStore.Current.EventSchedules.First(e => e.EventId == 1001);
            var advFlagsOk = advRow is { Enabled: true, ShowHomeBanner: true, ShowGateMapBanner: true }
                             && ctx.ConfigStore.Current.AdventSeasons.Any(a => a.EventId == 1001 && a.Active);
            var homeBannersWithAdv = ctx.StateSvc.BuildHomeBanners("http://127.0.0.1:18180");
            var advInHome = homeBannersWithAdv.Any(b => (b.ATTRS ?? []).Any(a => a.TYPE == (int)AoBannerAttributeType.Area && a.ID == 90));
            // Force ShowHomeBanner=0 on active Advent 1001 -> BuildHomeBanners must STILL include it!
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/update", new { eventId = 1001, enabled = true, showHomeBanner = false, persistCsv = true });
            var advStillInHome = ctx.StateSvc.BuildHomeBanners("http://127.0.0.1:18180")
                .Any(b => (b.ATTRS ?? []).Any(a => a.TYPE == (int)AoBannerAttributeType.Area && a.ID == 90));
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/advent", new { eventId = 0, persistCsv = true });

            var rerunRow = ctx.ConfigStore.Current.EventSchedules.First(e => e.IsRerun && e.CanonicalEventId > 0);
            _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/update", new { eventId = rerunRow.CanonicalEventId, enabled = true, persistCsv = false });
            var rerunWarnResp = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/update", new { eventId = rerunRow.EventId, enabled = true, persistCsv = false });
            var rerunWarnDoc = JsonDocument.Parse(await rerunWarnResp.Content.ReadAsStringAsync()).RootElement;
            var hasOverlapWarn = rerunWarnDoc.GetProperty("warnings").GetArrayLength() > 0;
            var ev28WarnResp = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/update", new { eventId = 28, enabled = false, persistCsv = false });
            var ev28WarnDoc = JsonDocument.Parse(await ev28WarnResp.Content.ReadAsStringAsync()).RootElement;
            var hasEv28Warn = ev28WarnDoc.GetProperty("warnings").EnumerateArray().Any(w => (w.GetString() ?? "").Contains("131"));
            _ = await http.PostAsync($"{baseUrl}/admin/gm/events/reset-overrides", new StringContent("{}", Encoding.UTF8, "application/json"));

            Check("22Q (AC-14) Advent syncs Home/Gate flags, BuildHomeBanners includes active Advent & Rerun/EV=28 warnings",
                advPersist.IsSuccessStatusCode && advFlagsOk && advInHome && advStillInHome
                && rerunWarnResp.IsSuccessStatusCode && hasOverlapWarn
                && ev28WarnResp.IsSuccessStatusCode && hasEv28Warn,
                $"flags={advFlagsOk}, home={advInHome}/{advStillInHome}, rerunWarn={hasOverlapWarn} (ev={rerunRow.EventId}/{rerunRow.CanonicalEventId}), ev28Warn={hasEv28Warn}");

            // --- 22R: GMTool DTO alignment (GachaBanner DispOrder string, MailWithdraw nullables, AdventSeasons bilingual fields) ---
            var gachaDocR = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/gacha")).RootElement;
            var b20004 = gachaDocR.GetProperty("banners").EnumerateArray().First(b => b.GetProperty("gachaDf").GetInt32() == 20004);
            var sellOpts20004 = b20004.GetProperty("sellOptions").EnumerateArray().Select(s => new
            {
                sellId = s.GetProperty("sellId").GetInt32(),
                sellGrpId = s.GetProperty("sellGrpId").GetInt32(),
                wealthDf = s.GetProperty("wealthDf").GetInt32(),
                wealthCnt = s.GetProperty("wealthCnt").GetInt32(),
                lotCount = s.GetProperty("lotCount").GetInt32()
            }).ToList();
            var saveBanner20004Resp = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/save", new
            {
                isNew = false,
                categoryNo = b20004.GetProperty("categoryNo").GetInt32(),
                categoryName = b20004.GetProperty("categoryName").GetString() ?? string.Empty,
                gachaDf = 20004,
                categ = b20004.GetProperty("categ").GetInt32(),
                icon = b20004.GetProperty("icon").GetInt32(),
                img = b20004.GetProperty("img").GetString() ?? string.Empty,
                name = b20004.GetProperty("name").GetString() ?? string.Empty,
                desc = b20004.GetProperty("desc").GetString() ?? string.Empty,
                bannerImg = b20004.GetProperty("bannerImg").GetString() ?? string.Empty,
                priceWealthDf = b20004.GetProperty("priceWealthDf").GetInt32(),
                price1 = b20004.GetProperty("price1").GetInt32(),
                price10 = b20004.GetProperty("price10").GetInt32(),
                priceP = b20004.GetProperty("priceP").GetInt32(),
                sellId = b20004.GetProperty("sellId").GetInt32(),
                sellGrpId = b20004.GetProperty("sellGrpId").GetInt32(),
                lotCount = b20004.GetProperty("lotCount").GetInt32(),
                dispOrder = b20004.GetProperty("dispOrder").GetString() ?? "40",
                sellOptions = sellOpts20004,
                tutorialOnly = b20004.GetProperty("tutorialOnly").GetBoolean(),
                enabled = b20004.GetProperty("enabled").GetBoolean(),
                guaranteedMinGrade = b20004.GetProperty("guaranteedMinGrade").GetInt32()
            });
            var saveBanner20004Doc = JsonDocument.Parse(await saveBanner20004Resp.Content.ReadAsStringAsync()).RootElement;
            var banner20004Ok = saveBanner20004Resp.IsSuccessStatusCode
                                && saveBanner20004Doc.GetProperty("ok").GetBoolean()
                                && saveBanner20004Doc.GetProperty("gachaDf").GetInt32() == 20004;
            if (banner20004Ok && saveBanner20004Doc.TryGetProperty("backupFile", out var bkpEl) && bkpEl.ValueKind == JsonValueKind.String)
            {
                _ = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/backups/restore", new { fileName = bkpEl.GetString() });
            }

            var wdSendResp = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/mail/send", new
            {
                targetMode = "single",
                playerIds = new[] { p1 },
                title = "DTO Withdraw Test",
                message = "Testing nullable playerId/presentId",
                expireDays = 7,
                attachments = new[] { new { kind = "wealth", df = 1, cnt = 10 } }
            });
            var wdSendDoc = JsonDocument.Parse(await wdSendResp.Content.ReadAsStringAsync()).RootElement;
            var wdBatchId = wdSendDoc.GetProperty("batchId").GetString()!;
            using var wdNullContent = new StringContent(
                $"{{\"playerId\":null,\"presentId\":null,\"batchId\":\"{wdBatchId}\"}}",
                Encoding.UTF8,
                "application/json");
            var wdNullResp = await http.PostAsync($"{baseUrl}/admin/gm/mail/withdraw", wdNullContent);
            var wdNullDoc = JsonDocument.Parse(await wdNullResp.Content.ReadAsStringAsync()).RootElement;
            var wdNullOk = wdNullResp.IsSuccessStatusCode
                           && wdNullDoc.GetProperty("ok").GetBoolean()
                           && wdNullDoc.GetProperty("removedCount").GetInt32() == 1;

            var evDocR = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/events")).RootElement;
            var advListR = evDocR.GetProperty("adventSeasons").EnumerateArray().ToList();
            var advBilingualOk = advListR.Count > 0 && advListR.All(a =>
                !string.IsNullOrWhiteSpace(a.GetProperty("nameEn").GetString())
                && !string.IsNullOrWhiteSpace(a.GetProperty("nameJp").GetString()));

            Check("22R GMTool DTO alignment (Gacha DispOrder string save, MailWithdraw nullables, AdventSeasons bilingual fields)",
                banner20004Ok && wdNullOk && advBilingualOk,
                $"banner20004={saveBanner20004Resp.StatusCode}/{banner20004Ok}, wdNull={wdNullResp.StatusCode}/{wdNullOk}, advBilingual={advBilingualOk} (n={advListR.Count})");

            // --- 22S: Zero-diff byte-for-byte CSV round-trip across all 5 GMTool-writable tables ---
            var tblDir = Path.Combine(tempCfg, "table");
            var gachaBannerFile = Path.Combine(tblDir, "GachaBanner.csv");
            var shopCatalogFile = Path.Combine(tblDir, "ShopCatalog.csv");
            var gachaPoolFile = Path.Combine(tblDir, "GachaPool.csv");
            var eventScheduleFile = Path.Combine(tblDir, "EventSchedule.csv");
            var adventSeasonFile = Path.Combine(tblDir, "AdventSeason.csv");

            // 1) GachaBanner.csv: 20002 (PriceWealthDF=21, Price10=0) & 20004 (PriceWealthDF=1, SellGrpID=20004)
            var gbBefore = await File.ReadAllBytesAsync(gachaBannerFile);
            var gachaDocS = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/gacha")).RootElement;
            bool gb20002Ok = false, gb20004Ok = false;
            foreach (var targetDf in new[] { 20002, 20004 })
            {
                var b = gachaDocS.GetProperty("banners").EnumerateArray().First(x => x.GetProperty("gachaDf").GetInt32() == targetDf);
                var opts = b.GetProperty("sellOptions").EnumerateArray().Select(s => new
                {
                    sellId = s.GetProperty("sellId").GetInt32(),
                    sellGrpId = s.GetProperty("sellGrpId").GetInt32(),
                    wealthDf = s.GetProperty("wealthDf").GetInt32(),
                    wealthCnt = s.GetProperty("wealthCnt").GetInt32(),
                    lotCount = s.GetProperty("lotCount").GetInt32()
                }).ToList();
                var resp = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/banner/save", new
                {
                    isNew = false,
                    categoryNo = b.GetProperty("categoryNo").GetInt32(),
                    categoryName = b.GetProperty("categoryName").GetString() ?? string.Empty,
                    gachaDf = targetDf,
                    categ = b.GetProperty("categ").GetInt32(),
                    icon = b.GetProperty("icon").GetInt32(),
                    img = b.GetProperty("img").GetString() ?? string.Empty,
                    name = b.GetProperty("name").GetString() ?? string.Empty,
                    desc = b.GetProperty("desc").GetString() ?? string.Empty,
                    bannerImg = b.GetProperty("bannerImg").GetString() ?? string.Empty,
                    priceWealthDf = b.GetProperty("priceWealthDf").GetInt32(),
                    price1 = b.GetProperty("price1").GetInt32(),
                    price10 = b.GetProperty("price10").GetInt32(),
                    priceP = b.GetProperty("priceP").GetInt32(),
                    sellId = b.GetProperty("sellId").GetInt32(),
                    sellGrpId = b.GetProperty("sellGrpId").GetInt32(),
                    lotCount = b.GetProperty("lotCount").GetInt32(),
                    dispOrder = b.GetProperty("dispOrder").GetString() ?? "1",
                    sellOptions = opts,
                    tutorialOnly = b.GetProperty("tutorialOnly").GetBoolean(),
                    enabled = b.GetProperty("enabled").GetBoolean(),
                    guaranteedMinGrade = b.GetProperty("guaranteedMinGrade").GetInt32()
                });
                if (targetDf == 20002) gb20002Ok = resp.IsSuccessStatusCode;
                else gb20004Ok = resp.IsSuccessStatusCode;
            }
            var gbAfter = await File.ReadAllBytesAsync(gachaBannerFile);
            var gbZeroDiff = gb20002Ok && gb20004Ok && gbBefore.SequenceEqual(gbAfter);

            // 2) ShopCatalog.csv: Wealth 404 (QtExp=0) & Item 101
            var shBefore = await File.ReadAllBytesAsync(shopCatalogFile);
            var shopDocS = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/shop")).RootElement;
            bool sh404Ok = false, sh101Ok = false;
            foreach (var targetShop in new[] { 404, 101 })
            {
                var it = shopDocS.GetProperty("items").EnumerateArray().First(x => x.GetProperty("shopDf").GetInt32() == targetShop);
                var resp = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/shop/save", new
                {
                    isNew = false,
                    shopDf = targetShop,
                    categNo = it.GetProperty("categNo").GetInt32(),
                    itemDf = it.GetProperty("itemDf").GetInt32(),
                    icon = it.GetProperty("icon").GetInt32(),
                    name = it.GetProperty("name").GetString() ?? string.Empty,
                    kana = it.GetProperty("kana").GetString() ?? string.Empty,
                    desc = it.GetProperty("desc").GetString() ?? string.Empty,
                    count = it.GetProperty("count").GetInt32(),
                    qty = it.GetProperty("qty").GetInt32(),
                    qtExp = it.GetProperty("qtExp").GetInt32(),
                    priceWealthDf = it.GetProperty("priceWealthDf").GetInt32(),
                    priceAmount = it.GetProperty("priceAmount").GetInt32(),
                    rewardKind = it.GetProperty("rewardKind").GetString() ?? "Item",
                    rewardWealthDf = it.GetProperty("rewardWealthDf").GetInt32(),
                    rewardWealthCnt = it.GetProperty("rewardWealthCnt").GetInt32(),
                    limitKind = it.GetProperty("limitKind").GetString() ?? "None",
                    limitNum = it.GetProperty("limitNum").GetInt32(),
                    enabled = it.GetProperty("enabled").GetBoolean(),
                    requiredEventId = it.GetProperty("requiredEventId").GetInt32()
                });
                if (targetShop == 404) sh404Ok = resp.IsSuccessStatusCode;
                else sh101Ok = resp.IsSuccessStatusCode;
            }
            var shAfter = await File.ReadAllBytesAsync(shopCatalogFile);
            var shZeroDiff = sh404Ok && sh101Ok && shBefore.SequenceEqual(shAfter);

            // 3) GachaPool.csv: 10000 (top) & 20001 (in-place position check)
            var gpBefore = await File.ReadAllBytesAsync(gachaPoolFile);
            bool gp10000Ok = false, gp20001Ok = false;
            var poolsS = gachaDocS.GetProperty("poolsByGachaDf");
            foreach (var targetDf in new[] { 10000, 20001 })
            {
                var entries = poolsS.GetProperty(targetDf.ToString()).EnumerateArray().Select(p => new
                {
                    itemDf = p.GetProperty("itemDf").GetInt32(),
                    weight = p.GetProperty("weight").GetInt32(),
                    qty = p.GetProperty("qty").GetInt32(),
                    qtExp = p.GetProperty("qtExp").GetInt32(),
                    grade = p.GetProperty("grade").GetInt32(),
                    lv = p.GetProperty("lv").GetInt32(),
                    traitId = p.GetProperty("traitId").GetInt32(),
                    isPickup = p.GetProperty("isPickup").GetBoolean(),
                    entryKind = p.GetProperty("entryKind").GetString() ?? "Item"
                }).ToList();
                var resp = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/gacha/pool/save", new
                {
                    gachaDf = targetDf,
                    entries
                });
                if (targetDf == 10000) gp10000Ok = resp.IsSuccessStatusCode;
                else gp20001Ok = resp.IsSuccessStatusCode;
            }
            var gpAfter = await File.ReadAllBytesAsync(gachaPoolFile);
            var gpZeroDiff = gp10000Ok && gp20001Ok && gpBefore.SequenceEqual(gpAfter);

            // 4) EventSchedule.csv: EV=14
            var evBefore = await File.ReadAllBytesAsync(eventScheduleFile);
            var evDocS = JsonDocument.Parse(await http.GetStringAsync($"{baseUrl}/admin/gm/events")).RootElement;
            var ev14 = evDocS.GetProperty("events").EnumerateArray().First(e => e.GetProperty("eventId").GetInt32() == 14);
            var ev14Resp = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/update", new
            {
                eventId = 14,
                enabled = ev14.GetProperty("csvEnabled").GetBoolean(),
                startJst = ev14.GetProperty("startJst").GetString(),
                endJst = ev14.GetProperty("endJst").GetString(),
                priority = ev14.GetProperty("priority").GetInt32(),
                showHomeBanner = ev14.GetProperty("showHomeBanner").GetBoolean(),
                showGateMapBanner = ev14.GetProperty("showGateMapBanner").GetBoolean(),
                bannerFile = ev14.GetProperty("bannerFile").GetString(),
                persistCsv = true
            });
            var evAfter = await File.ReadAllBytesAsync(eventScheduleFile);
            var evZeroDiff = ev14Resp.IsSuccessStatusCode && evBefore.SequenceEqual(evAfter);

            // 5) AdventSeason.csv: active season (0 or active EventId)
            var advBefore = await File.ReadAllBytesAsync(adventSeasonFile);
            var activeAdvId = evDocS.GetProperty("activeAdventEventId").GetInt32();
            var advSaveResp = await http.PostAsJsonAsync($"{baseUrl}/admin/gm/events/advent", new
            {
                eventId = activeAdvId,
                persistCsv = true
            });
            var advAfter = await File.ReadAllBytesAsync(adventSeasonFile);
            var advZeroDiff = advSaveResp.IsSuccessStatusCode && advBefore.SequenceEqual(advAfter);

            Check("22S Zero-diff byte-for-byte CSV round-trip (GachaBanner 20002/20004, ShopCatalog 404/101, GachaPool 10000/20001 in-place, EventSchedule 14, AdventSeason)",
                gbZeroDiff && shZeroDiff && gpZeroDiff && evZeroDiff && advZeroDiff,
                $"gb={gbZeroDiff}, sh={shZeroDiff}, gp={gpZeroDiff}, ev={evZeroDiff}, adv={advZeroDiff} (active={activeAdvId})");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static async Task<int> GetColeAsync(HttpClient http, string baseUrl, SessionData ses)
    {
        var info = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
        var entry = info.WTH?.LIST?.FirstOrDefault(w => w.DF == 1);
        return (entry?.CHG.GVN ?? 0) + (entry?.CHG.PRC ?? 0);
    }

    private static void CreateTinyTestIconZip(string zipPath, string marker)
    {
        using var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write);
        using var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create);
        var entry = zip.CreateEntry("items/1.png");
        using var es = entry.Open();
        var bytes = Encoding.ASCII.GetBytes(marker);
        es.Write(bytes, 0, bytes.Length);
    }
}
