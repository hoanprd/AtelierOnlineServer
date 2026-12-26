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
    private static async Task RunPhase5PackagingAndAccountSuiteAsync()
    {
        Console.WriteLine("\n=== Suite 16: Multi-Account DB, Portable Save Export/Import & Release Portability ===");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_smoke_p5_{Guid.NewGuid():N}.db");
        var tempReleaseRoot = Path.Combine(Path.GetTempPath(), $"ao_smoke_rel_{Guid.NewGuid():N}");
        var baseUrl = "http://127.0.0.1:18285";
        var (app, ctx) = AoServerApp.Build(
            Array.Empty<string>(),
            configOverrides: new Dictionary<string, string?>
            {
                ["AOServer:DatabasePath"] = tempDb,
                ["AOServer:VerboseLogging"] = "false",
                ["AOServer:AutoReloadConfig"] = "false"
            },
            listenUrlOverride: baseUrl,
            skipAssetStoreInit: true);

        await app.StartAsync();
        try
        {
            using var http = new HttpClient();

            // 16A: Backward compatibility when active_player_id == 0 (existing GUID routing preserved)
            var emptySes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var health0 = await http.GetStringAsync($"{baseUrl}/health");
            var legacyGuidA = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", emptySes, new CreateUserRequest { GUID = "p5-legacy-a" });
            var legacyGuidB = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", emptySes, new CreateUserRequest { GUID = "p5-legacy-b" });
            Check("16A ActivePlayerId=0 keeps legacy multi-GUID routing & /health exposes account metrics",
                health0.Contains("\"activeAccountId\":0")
                && legacyGuidA.API?.USER?.ID != legacyGuidB.API?.USER?.ID,
                $"idA={legacyGuidA.API?.USER?.ID}, idB={legacyGuidB.API?.USER?.ID}");

            // 16B: Multi-account CRUD & active-account routing on title/user/{Create,Login,Oauth}
            var create1 = await http.PostAsync($"{baseUrl}/admin/accounts/create",
                new StringContent("{\"label\":\"AccOne\",\"setActive\":true}", Encoding.UTF8, "application/json"));
            using var c1Doc = System.Text.Json.JsonDocument.Parse(await create1.Content.ReadAsStringAsync());
            var acc1Id = c1Doc.RootElement.GetProperty("account").GetProperty("id").GetInt64();
            var acc1Login = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/title/user/Login", emptySes, new UserLoginRequest { GUID = "completely-different-device-guid" });
            var acc1Create = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", emptySes, new CreateUserRequest { GUID = "another-guid" });

            var create2 = await http.PostAsync($"{baseUrl}/admin/accounts/create",
                new StringContent("{\"label\":\"AccTwo\",\"setActive\":true}", Encoding.UTF8, "application/json"));
            using var c2Doc = System.Text.Json.JsonDocument.Parse(await create2.Content.ReadAsStringAsync());
            var acc2Id = c2Doc.RootElement.GetProperty("account").GetProperty("id").GetInt64();
            var acc2Login = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/title/user/Login", emptySes, new UserLoginRequest { GUID = "completely-different-device-guid" });

            // Give Acc1 distinct appearance & state (Lv.5, tutorial flag, renamed)
            ctx.Db.UpdateAppearance(acc1Id, "アリス", 2, 3, 2, 1, 2, 3);
            ctx.Db.MarkTutorialFinished(acc1Id, 1);
            ctx.Db.MarkTutorialFinished(acc1Id, 2);
            var acc1Obj = ctx.Db.GetById(acc1Id)!;
            ctx.StateSvc.GetHomeSnapshot(acc1Obj);
            ctx.StateSvc.UpdateProfileComment(acc1Obj, "Hello Save Port!");

            await http.PostAsync($"{baseUrl}/admin/accounts/rename",
                new StringContent($"{{\"id\":{acc1Id},\"label\":\"AliceMain\"}}", Encoding.UTF8, "application/json"));
            var listJson = await http.GetStringAsync($"{baseUrl}/admin/accounts");

            Check("16B Multi-account Create/Rename/Select forces title/user/{Create,Login} onto active account",
                acc1Id > 0 && acc2Id != acc1Id
                && acc1Login.USER?.ID == acc1Id
                && acc1Create.API?.USER?.ID == acc1Id
                && acc2Login.USER?.ID == acc2Id
                && listJson.Contains("AliceMain"),
                $"acc1={acc1Id}(login={acc1Login.USER?.ID},create={acc1Create.API?.USER?.ID}), acc2={acc2Id}(login={acc2Login.USER?.ID})");

            // 16C: Lossless JSON Export -> Pretty-Print Re-serialize -> Import into new account slot + corrupt SHA-256 rejection
            var exportJson = await http.GetStringAsync($"{baseUrl}/admin/accounts/{acc1Id}/export");
            var pkg = System.Text.Json.JsonSerializer.Deserialize<AOOfflineServer.Core.Storage.AoAccountSavePackage>(
                exportJson, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            var prettyReJson = System.Text.Json.JsonSerializer.Serialize(pkg, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            var pkgPretty = System.Text.Json.JsonSerializer.Deserialize<AOOfflineServer.Core.Storage.AoAccountSavePackage>(
                prettyReJson, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

            var impBody = System.Text.Json.JsonSerializer.Serialize(new { package = pkgPretty, setActive = true });
            var impResp = await http.PostAsync($"{baseUrl}/admin/accounts/import", new StringContent(impBody, Encoding.UTF8, "application/json"));
            using var impDoc = System.Text.Json.JsonDocument.Parse(await impResp.Content.ReadAsStringAsync());
            var impId = impDoc.RootElement.GetProperty("account").GetProperty("id").GetInt64();
            var impAcc = ctx.Db.GetById(impId)!;
            var impTutos = ctx.Db.GetCompletedTutorialDfs(impId);
            var impComment = ctx.StateSvc.GetPlayerInfo(impAcc).CMT;

            // Corrupt SHA-256 must be rejected with 400
            pkg.Sha256 = "deadbeef" + pkg.Sha256[8..];
            var badBody = System.Text.Json.JsonSerializer.Serialize(new { package = pkg, setActive = false });
            var badResp = await http.PostAsync($"{baseUrl}/admin/accounts/import", new StringContent(badBody, Encoding.UTF8, "application/json"));

            // Reset Acc2 & Delete imported Acc3 (must switch active safely + evict cache)
            var delResp = await http.PostAsync($"{baseUrl}/admin/accounts/delete",
                new StringContent($"{{\"id\":{impId}}}", Encoding.UTF8, "application/json"));
            var resetResp = await http.PostAsync($"{baseUrl}/admin/accounts/reset",
                new StringContent($"{{\"id\":{acc2Id}}}", Encoding.UTF8, "application/json"));

            Check("16C Export->Import preserves profile/tutorials/comment lossless, rejects bad SHA-256, Delete/Reset clean",
                impResp.IsSuccessStatusCode
                && impId != acc1Id
                && impAcc.Name == "アリス"
                && impAcc.Gender == 2
                && impTutos.SequenceEqual([1, 2])
                && impComment == "Hello Save Port!"
                && badResp.StatusCode == System.Net.HttpStatusCode.BadRequest
                && delResp.IsSuccessStatusCode
                && resetResp.IsSuccessStatusCode
                && ctx.Db.GetById(impId) is null,
                $"impId={impId}, name={impAcc.Name}, tutos={impTutos.Count}, cmt={impComment}, bad={(int)badResp.StatusCode}");

            // 16D: Release-mode AoAssetStore loads purely from relative folders with EN blacklist enforced
            var mockCaches = Path.Combine(tempReleaseRoot, "data", "Caches");
            var mockCustom = Path.Combine(tempReleaseRoot, "CustomBundles");
            var mockEnObb = Path.Combine(tempReleaseRoot, "data", "EnObb");
            Directory.CreateDirectory(mockCaches);
            Directory.CreateDirectory(mockCustom);
            Directory.CreateDirectory(Path.Combine(mockEnObb, "Dungeon"));
            Directory.CreateDirectory(Path.Combine(mockEnObb, "Master"));
            var enGood = AOOfflineServer.Assets.AoAssetStore.IsEnObbAllowedRelativePath("Dungeon/Dungeon_00010001");
            var enBadMaster = AOOfflineServer.Assets.AoAssetStore.IsEnObbAllowedRelativePath("Master/Quest/quest");
            var enBadAdv = AOOfflineServer.Assets.AoAssetStore.IsEnObbAllowedRelativePath("ADV/ev_001");
            var relIsDevFalse = !AOOfflineServer.Core.Paths.AoPathResolver.IsDevRepo(tempReleaseRoot);
            var portStore = new AOOfflineServer.Assets.AoAssetStore(mockCaches, mockCustom, mockEnObb);
            Check("16D Release layout portability: IsDevRepo==false, AoAssetStore initializes cleanly, EN blacklist intact",
                relIsDevFalse && enGood && !enBadMaster && !enBadAdv && portStore.Exists && ctx.CatchAllCount == 0,
                $"isDev={relIsDevFalse}, enGood={enGood}, enBadM={enBadMaster}, enBadA={enBadAdv}, exists={portStore.Exists}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
            try { if (Directory.Exists(tempReleaseRoot)) Directory.Delete(tempReleaseRoot, true); } catch { }
        }
    }

}
