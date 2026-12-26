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
    private static readonly int[] Ch1TutorialDfs = [1, 5, 16, 17, 18, 19, 20, 24, 25, 26, 44];
    private static int _passCount;
    private static int _failCount;

    private static void Check(string name, bool condition, string? detail = null)
    {
        if (condition)
        {
            _passCount++;
            Console.WriteLine($"[PASS] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" :: {detail}"));
        }
        else
        {
            _failCount++;
            Console.WriteLine($"[FAIL] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" :: {detail}"));
        }
    }

    private static async Task<(WebApplication App, AoEndpointContext Ctx, string BaseUrl, string DbPath)> StartTestServerAsync(
        string dbPath,
        string? configDirOverride = null,
        bool autoReloadConfig = false,
        bool deleteExisting = true)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (deleteExisting && File.Exists(dbPath)) File.Delete(dbPath);

        var overrides = new Dictionary<string, string?>
        {
            ["AOServer:DatabasePath"] = dbPath,
            ["AOServer:AutoReloadConfig"] = autoReloadConfig ? "true" : "false",
            ["AOServer:VerboseLogging"] = "false",
            ["Logging:LogLevel:Default"] = "Error"
        };
        if (!string.IsNullOrEmpty(configDirOverride))
        {
            overrides["AOServer:ConfigDir"] = configDirOverride;
        }

        var (app, ctx) = AoServerApp.Build(
            args: [],
            configOverrides: overrides,
            listenUrlOverride: "http://127.0.0.1:0",
            skipAssetStoreInit: true);

        await app.StartAsync();
        var baseUrl = app.Urls.First().TrimEnd('/');
        return (app, ctx, baseUrl, dbPath);
    }

    private static async Task<TResp> PostAoAsync<TResp>(HttpClient http, string baseUrl, string path, SessionData ses, object? reqPayload = null)
    {
        using var form = new MultipartFormDataContent();
        var sesBytes = MessagePackSerializer.Serialize(ses);
        form.Add(new ByteArrayContent(sesBytes), "ses", "ses.bin");
        if (reqPayload is not null)
        {
            var reqBytes = MessagePackSerializer.Serialize(reqPayload.GetType(), reqPayload);
            form.Add(new ByteArrayContent(reqBytes), "req", "req.bin");
        }
        else
        {
            form.Add(new ByteArrayContent([]), "req", "req.bin");
        }

        using var resp = await http.PostAsync($"{baseUrl}{path}", form);
        resp.EnsureSuccessStatusCode();
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        return MessagePackSerializer.Deserialize<TResp>(bytes);
    }

    private static async Task GenerateCheckpointsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        Console.WriteLine($"Generating AO E2E Checkpoints into: {outDir}");

        // 0) 00_fresh_newgame.db: Empty initialized SQLite DB (0 players -> opens CharaCreate + 00_Field_Title)
        var p0 = Path.Combine(outDir, "00_fresh_newgame.db");
        if (File.Exists(p0)) File.Delete(p0);
        _ = new PlayerDatabase(p0);
        SqliteConnection.ClearAllPools();
        Console.WriteLine($"  [OK] 00_fresh_newgame.db ({new FileInfo(p0).Length:N0} B)");

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        // Helper to build player checkpoint #1, #2, #3 cleanly via real server HTTP APIs
        async Task BuildPlayerCheckpointAsync(string fileName, string name, int gen, bool postCh1)
        {
            var dest = Path.Combine(outDir, fileName);
            var (app, _, baseUrl, _) = await StartTestServerAsync(dest);
            try
            {
                var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var create = await PostAoAsync<TitleUserCreateResponse>(
                    http, baseUrl, "/aoserver/nat/api/title/user/Create", anon,
                    new CreateUserRequest { GUID = "0c64939c8d5f4ff29f6ff3e46500fc77", PLAT = 2, CV = 31503 });
                var ses = new SessionData { ID = (int)create.API!.USER.ID, CNT = 2, CV = 31503 };

                await PostAoAsync<SalonChooseResponse>(
                    http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = name, GEN = gen, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                    });

                if (!postCh1)
                {
                    await PostAoAsync<TutorialFinishResponse>(http, baseUrl, "/aoserver/nat/api/com/tuto/Finish", ses, new TutorialFinishRequest { DF = 1 });
                }
                else
                {
                    foreach (var df in Ch1TutorialDfs)
                    {
                        await PostAoAsync<TutorialFinishResponse>(http, baseUrl, "/aoserver/nat/api/com/tuto/Finish", ses, new TutorialFinishRequest { DF = df });
                    }
                    // Craft 1 Healing Salve & 2x 妖精の粉, buy Academy Wizard Hat, draw 1 Gacha, enter Area 1, stamp Gate 1
                    await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
                    await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10510001 });
                    await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10510001 });
                    await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 102, SELLID = 102 });
                    await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot", ses);
                    await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "chk1", DF = 1 });
                    await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/gate/Stamp", ses, new GateRequest { GT = 1 });
                    await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
                }
            }
            finally
            {
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
            }
            Console.WriteLine($"  [OK] {fileName} ({new FileInfo(dest).Length:N0} B)");
        }

        await BuildPlayerCheckpointAsync("01_field_tutorial_area99.db", "ムース", gen: 1, postCh1: false);
        await BuildPlayerCheckpointAsync("02_post_ch1_albus.db", "ムース", gen: 1, postCh1: true);
        await BuildPlayerCheckpointAsync("03_female_newgame.db", "アトリエ", gen: 2, postCh1: false);
    }

    private static (string CacheDir, string EnObbDir, string SpawnListDir) ResolveSmokeAssetDirs(string repoRoot)
    {
        string? cache = Environment.GetEnvironmentVariable("AO_ASSET_CACHE_DIR");
        string? enObb = Environment.GetEnvironmentVariable("AO_EN_OBB_ASSETS_PATH");
        string? spawn = Environment.GetEnvironmentVariable("AO_SPAWN_LIST_DIR");
        foreach (var cand in AoPathResolver.GetLocalSettingsCandidates(repoRoot, repoRoot))
        {
            if (!File.Exists(cand)) continue;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(cand));
                if (doc.RootElement.TryGetProperty("AOServer", out var ao))
                {
                    if (string.IsNullOrWhiteSpace(cache) && ao.TryGetProperty("AssetCacheDir", out var cEl)) cache = cEl.GetString();
                    if (string.IsNullOrWhiteSpace(enObb) && ao.TryGetProperty("EnObbAssetsPath", out var eEl)) enObb = eEl.GetString();
                    if (string.IsNullOrWhiteSpace(spawn) && ao.TryGetProperty("SpawnListDir", out var sEl)) spawn = sEl.GetString();
                }
            }
            catch (Exception ex) { Console.WriteLine($"[WARN] SmokeTest local settings read failed: {ex.Message}"); }
        }
        return (
            string.IsNullOrWhiteSpace(cache) ? Path.Combine(repoRoot, "data", "Caches") : cache,
            string.IsNullOrWhiteSpace(enObb) ? Path.Combine(repoRoot, "data", "EnObb") : enObb,
            string.IsNullOrWhiteSpace(spawn) ? Path.Combine(repoRoot, "data", "SpawnList") : spawn
        );
    }

}
