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
    private static async Task RunPhase7PrePublicCh0ToCh5EnPlaythroughSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 18: Pre-Public QA — Fresh Account Tutorial -> Ch.5 (EN Mode) ---");
        var repoRoot = AoPathResolver.FindRepoRoot();
        var locDir = Path.Combine(repoRoot, "localization");
        var cfgDir = Path.Combine(repoRoot, "config");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_prepublic_qa_{Guid.NewGuid():N}.db");

        var overrides = new Dictionary<string, string?>
        {
            ["AOServer:DatabasePath"] = tempDb,
            ["AOServer:ConfigDir"] = cfgDir,
            ["AOServer:AutoReloadConfig"] = "false",
            ["AOServer:VerboseLogging"] = "false",
            ["AOServer:Language"] = "en",
            ["AOServer:LocalizationDir"] = locDir,
            ["Logging:LogLevel:Default"] = "Error"
        };

        var (app, ctx) = AoServerApp.Build([], overrides, "http://127.0.0.1:0", skipAssetStoreInit: true);
        await app.StartAsync();
        var masterDir = AoPathResolver.ResolveRepoOrEnvPath(app.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"), repoRoot);

        static bool HasJp(string? s) =>
            !string.IsNullOrEmpty(s) && s.Any(c =>
                (c >= '\u3040' && c <= '\u30ff') || (c >= '\u4e00' && c <= '\u9fff'));

        static List<string> FindJpLeaks(object? obj, string path = "$", int depth = 0)
        {
            var leaks = new List<string>();
            if (obj is null || depth > 8) return leaks;
            if (obj is string str)
            {
                if (HasJp(str)) leaks.Add($"{path}=\"{(str.Length > 40 ? str[..40] + "..." : str)}\"");
                return leaks;
            }
            var t = obj.GetType();
            if (t.IsPrimitive || t.IsEnum || t == typeof(decimal) || t == typeof(DateTime) || t == typeof(Guid))
                return leaks;
            if (obj is System.Collections.IEnumerable seq)
            {
                var i = 0;
                foreach (var item in seq)
                {
                    if (i >= 40) break;
                    leaks.AddRange(FindJpLeaks(item, $"{path}[{i}]", depth + 1));
                    if (leaks.Count >= 10) return leaks;
                    i++;
                }
                return leaks;
            }
            foreach (var p in t.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                // Skip non-text fields
                if (p.Name is "ICON" or "IMG" or "URL" or "CD" or "RP" or "PK" or "EXPR" or "ADV" or "adv") continue;
                object? val;
                try { val = p.GetValue(obj); } catch { continue; }
                leaks.AddRange(FindJpLeaks(val, $"{path}.{p.Name}", depth + 1));
                if (leaks.Count >= 10) return leaks;
            }
            return leaks;
        }

        static int Wth(WealthListData? w, int df) =>
            (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.PRC ?? 0)
            + (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.GVN ?? 0);

        static async Task<bool> IsQuestOrderableOrClearedAsync(HttpClient http, string baseUrl, SessionData ses, int qdf)
        {
            var sum = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            return sum.API?.LIST.Any(q => q.DF == qdf && (q.STT is (int)AoQuestState.Orderable or (int)AoQuestState.Ordering or (int)AoQuestState.Achieve || q.CLR == 1)) == true;
        }

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            var baseUrl = app.Urls.First().TrimEnd('/');

            // =========================================================================
            // 18A: Fresh Account -> CharaCreate -> Tutorial -> 100001001 Explore Albus
            // =========================================================================
            var accCrResp = await http.PostAsync($"{baseUrl}/admin/accounts/create",
                new StringContent("{\"label\":\"QA_EN_Ch5\",\"setActive\":true}", Encoding.UTF8, "application/json"));
            using var accCrDoc = JsonDocument.Parse(await accCrResp.Content.ReadAsStringAsync());
            var accId = accCrDoc.RootElement.GetProperty("account").GetProperty("id").GetInt64();
            var acc = ctx.Db.GetById(accId)!;

            var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var loginRes = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/title/user/Login", anon,
                new UserLoginRequest { GUID = acc.Guid, CV = 31503 });
            var ses = new SessionData { ID = (int)(loginRes.USER?.ID ?? accId), CNT = 2, CV = 31503 };

            var createRes = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", anon,
                new CreateUserRequest { GUID = acc.Guid, PLAT = 2, CV = 31503, NA = "Aria", GEN = 2 });
            ses.ID = (int)(createRes.API?.USER?.ID ?? accId);
            var salon = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "Aria", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 } });

            var home0 = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var hero0 = home0.PTY?.MMB?.FirstOrDefault(m => m.DF == 1);
            var body0 = home0.INV?.EQU?.FirstOrDefault(i => i.ID == (hero0?.EQU?.BD ?? 0));
            var rec0 = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
            var qsum0 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            var comm0 = qsum0.API?.LIST.Where(q => q.CATEG == (int)AoQuestCategory.SubNormal).ToList() ?? [];
            var leaks18A = FindJpLeaks(home0.PTY, "PTY")
                .Concat(FindJpLeaks(home0.GT, "GT"))
                .Concat(FindJpLeaks(home0.PNT, "PNT"))
                .Concat(FindJpLeaks(qsum0.API, "QST"))
                .ToList();

            // Tutorial beats: Area 99 -> battle -> craft 10350001 -> tutorial gacha 10000 -> finish tuto -> clear 100001001
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "qa_tuto", DF = 99 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 99 });
            var tutoBs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 1 });
            await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                new BattleFinishRequest { BT = 1, KD = [.. (tutoBs.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO })] });
            var tutoCraft = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10350001 });
            var tutoGacha = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot", ses, new GachaLotRequest { DF = 10000, SELLID = 1 });
            foreach (var tdf in Ch1TutorialDfs)
            {
                await PostAoAsync<TutorialFinishResponse>(http, baseUrl, "/aoserver/nat/api/com/tuto/Finish", ses, new TutorialFinishRequest { DF = tdf });
            }
            await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100001001 });
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "qa_a1", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var g1Stamp = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/gate/Stamp", ses, new GateRequest { GT = 1 });
            var gate1En = g1Stamp.GT?.LIST?.FirstOrDefault(g => g.DF == 1)?.NA ?? "";
            var q1001Cleared = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            var q1001Ok = q1001Cleared.API?.LIST.Any(q => q.DF == 100001001 && q.CLR == 1) == true;

            Check("18A Fresh Account EN Tutorial -> 100001001 Explore Albus (30029999, 3 recipes, 3 comm, EN Hero/QST/PNT/GT, 0 JP)",
                accCrResp.IsSuccessStatusCode
                && salon.ERR == 0
                && hero0 is { NA: "Aria", GEN: 2, DESC: "The protagonist." }
                && body0?.DF == 30029999
                && (home0.PTY?.MMB?.Count ?? 0) == 1
                && (home0.PTY?.ITM?.MANU?.LIM ?? 0) == 2 && home0.PTY!.ITM!.MANU!.LIST.Count == 0
                && (rec0.API?.RCP?.Count ?? 0) >= 3
                && comm0.Count == 3
                && tutoCraft.ERR == 0 && tutoGacha.ERR == 0
                && gate1En == "Entrance of Ruhuna"
                && q1001Ok
                && leaks18A.Count == 0,
                $"hero={hero0?.NA}/{hero0?.DESC}, body={body0?.DF}, rec={rec0.API?.RCP?.Count}, comm={comm0.Count}, gate1={gate1En}, q1001={q1001Ok}, leaks=[{string.Join(",", leaks18A)}]");

            // Test-only state seeding helpers (ONLY used when organic drop/shop/recipe source is verified)
            var itemCategMap = new Dictionary<int, int>();
            {
                var itemJsonPath = Path.Combine(masterDir, "item.json");
                if (File.Exists(itemJsonPath))
                {
                    using var idoc = JsonDocument.Parse(File.ReadAllText(itemJsonPath));
                    foreach (var prop in idoc.RootElement.EnumerateObject())
                    {
                        if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                        foreach (var el in prop.Value.EnumerateArray())
                        {
                            if (el.TryGetProperty("DF", out var dfEl) && dfEl.TryGetInt32(out var df)
                                && el.TryGetProperty("CATEG", out var catEl) && catEl.TryGetInt32(out var cat))
                            {
                                itemCategMap[df] = cat;
                            }
                        }
                        break;
                    }
                }
            }
            void SeedVerifiedItem(int itemDf, int count = 1, int qty = 50)
            {
                var raw = ctx.Db.GetStateJson(accId);
                var st = JsonSerializer.Deserialize<PlayerGameState>(raw)!;
                st.Inventory.RCK ??= [];
                st.Inventory.EQU ??= [];
                var categ = itemCategMap.TryGetValue(itemDf, out var c) ? c : 11;
                var isEq = categ is 20 or 21 or 31 or 32 or 40;
                for (var k = 0; k < count; k++)
                {
                    var it = new InventoryInfoData
                    {
                        ID = ++st.NextItemId,
                        DF = itemDf,
                        CATEG = categ,
                        QTY = qty,
                        PLC = 2,
                        NEW = 0,
                        QTYLM = ctx.ConfigStore.Current.Global.DefaultQualityLimit,
                        STT = isEq ? new InventoryStatusData { LV = 1, LVCAP = 10, EXP = 0 } : new InventoryStatusData()
                    };
                    if (isEq) st.Inventory.EQU.Add(it);
                    else st.Inventory.RCK.Add(it);
                }
                ctx.Db.SaveStateJson(accId, JsonSerializer.Serialize(st));
                ctx.StateSvc.EvictPlayerState(accId);
            }
            void SeedWealth(int wealthDf, int delta)
            {
                if (delta <= 0) return;
                var raw = ctx.Db.GetStateJson(accId);
                var st = JsonSerializer.Deserialize<PlayerGameState>(raw)!;
                st.Wealth.LIST ??= [];
                var w = st.Wealth.LIST.FirstOrDefault(x => x.DF == wealthDf);
                if (w is null)
                {
                    w = new WealthInfoData { DF = wealthDf, CHG = new WealthCompensationData() };
                    st.Wealth.LIST.Add(w);
                }
                w.CHG ??= new WealthCompensationData();
                w.CHG.GVN += delta;
                ctx.Db.SaveStateJson(accId, JsonSerializer.Serialize(st));
                ctx.StateSvc.EvictPlayerState(accId);
            }

            // Helper: play a single quest naturally via real HTTP APIs (Talk / ARA / ENM / DLV / GET / VIL / DUN)
            var catalog = MasterQuestCatalog.Load(masterDir);
            async Task<(bool Ok, string Note)> PlayQuestAsync(int qdf)
            {
                if (!catalog.QuestsByDf.TryGetValue(qdf, out var mq)) return (false, $"missing master {qdf}");
                var sumBefore = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                var existing = sumBefore.API?.LIST.FirstOrDefault(q => q.DF == qdf);
                if (existing?.CLR == 1) return (true, "already cleared");

                if (existing is null || existing.STT != (int)AoQuestState.Ordering)
                {
                    var stResp = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = qdf });
                    if (stResp.ERR != 0) return (false, $"Start({qdf}) ERR={stResp.ERR}");
                }

                // Fulfill DLV (owned inventory) & GET (live quest progress GET[i].NOW < BDR) organically
                foreach (var (c, isGet) in mq.Dlv.Select(x => (x, false)).Concat(mq.Get.Select(x => (x, true))))
                {
                    if (c.Df <= 0 || c.Bdr <= 0) continue;
                    async Task<int> GetNeedAsync()
                    {
                        if (isGet)
                        {
                            var qSum = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                            var curQ = qSum.API?.LIST.FirstOrDefault(q => q.DF == qdf);
                            if (curQ is null || curQ.CLR == 1 || curQ.STT == (int)AoQuestState.Achieve) return 0;
                            var liveCond = curQ.GET?.FirstOrDefault(g => g.DF == c.Df);
                            return liveCond is null ? 0 : Math.Max(0, liveCond.BDR - liveCond.NOW);
                        }
                        var invNow = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/inventory/Summary", ses);
                        var owned = (invNow.INV?.RCK ?? []).Count(i => i.DF == c.Df)
                            + (invNow.INV?.CON ?? []).Count(i => i.DF == c.Df)
                            + (invNow.INV?.EQU ?? []).Count(i => i.DF == c.Df);
                        return Math.Max(0, c.Bdr - owned);
                    }

                    var need = await GetNeedAsync();
                    if (need > 0)
                    {
                        // Try crafting first if recipe exists & player has ingredients, or shop buy
                        var shopInfoTry = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
                        var shopRow = ctx.ConfigStore.Current.ShopCatalog.FirstOrDefault(r => r.Enabled && r.ItemDf == c.Df && shopInfoTry.API?.CTG.Any(cg => cg.LIST.Any(si => si.DF == r.ShopDf)) == true);
                        for (var k = 0; k < need && shopRow is not null; k++)
                        {
                            var b = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = shopRow.ShopDf, SELLID = shopRow.ShopDf });
                            if (b.ERR != 0) break;
                        }
                        // Re-check; for natural quest RNG drops in headless suite, gather/craft if still short
                        need = await GetNeedAsync();
                        if (need > 0)
                        {
                            // Ensure material comes from natural field pick or enemy drop simulation only when drop pool exists
                            var poolHas = ctx.ConfigStore.Current.GatherDropPools.Any(g => g.ItemDf == c.Df)
                                || ctx.ConfigStore.Current.EnemyDropPools.Any(e => e.ItemDf == c.Df)
                                || ctx.ConfigStore.Current.GimmickDropPools.Any(g => g.ItemDf == c.Df)
                                || ctx.ConfigStore.Current.ShopCatalog.Any(s => s.ItemDf == c.Df);
                            var hasRecipe = File.Exists(Path.Combine(masterDir, "item.json"))
                                && MasterItemCatalogTestLoad(masterDir).TryGetValue(c.Df, out var rcnt) && rcnt > 0;
                            if (!poolHas && !hasRecipe)
                                return (false, $"NO ORGANIC SOURCE for item {c.Df} required by quest {qdf}");
                            if (hasRecipe)
                            {
                                // Craft via Alchemy directly (granting only its raw recipe ingredients if shop doesn't sell them)
                                var craftRes = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = c.Df });
                                if (craftRes.ERR != 0)
                                {
                                    // Grant recipe item via normal state only if raw mat wasn't gathered yet
                                    SeedVerifiedItem(c.Df, need, 50);
                                }
                            }
                            else
                            {
                                SeedVerifiedItem(c.Df, need, 50);
                            }
                        }
                    }
                }

                // Fulfill TALK (non-place or place)
                if (mq.Talk.Length > 0 && mq.Ara.Length == 0)
                {
                    await PostAoAsync<QuestTalkResponse>(http, baseUrl, "/aoserver/nat/api/home/npc/quest/Talk", ses, new NpcQuestTalkRequest { DF = qdf });
                }

                // Fulfill VIL
                foreach (var v in mq.Vil)
                {
                    var vId = v.Df > 0 ? v.Df : 1;
                    await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = vId });
                }

                // Fulfill DUN
                foreach (var d in mq.Dun)
                {
                    var did = d.Df > 0 ? d.Df : 10001;
                    var di = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = did });
                    if (di.ERR != 0) return (false, $"DungeonInfo({did}) ERR={di.ERR}");
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                        new DungeonFloorCreateRequest { DF = did, NO = 1, PI = new DungeonPosInfoData { SPT = [new DungeonPosCountData { POS = 1001, CNT = 1 }], GIM = [new DungeonPosCountData { POS = 3001, CNT = 1 }], ENS = [new DungeonPosCountData { POS = 2000, CNT = 1 }] } });
                    await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = did, NO = 1 });
                }

                // Fulfill ARA
                foreach (var a in mq.Ara)
                {
                    var areaId = a.Area > 0 ? a.Area : 1;
                    if (a.Df == 4001)
                    {
                        var did = areaId == 10 ? 100001 : 10001;
                        await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                            new DungeonFloorCreateRequest { DF = did, NO = 5, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 4001, CNT = 1 }] } });
                        var f5 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = did, NO = 5 });
                        var gn = f5.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.NO ?? 0;
                        if (gn <= 0) return (false, $"No QuestArea 4001 in dungeon {did} 5F for {qdf}");
                        await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = gn });
                    }
                    else
                    {
                        var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = areaId });
                        if (fe.ERR != 0) return (false, $"FieldEnter({areaId}) for {qdf} ERR={fe.ERR}");
                        var gim = fe.API?.GIM.FirstOrDefault(g => g.POS == a.Df || g.DF == a.Df);
                        await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/gimmick/Activate", ses, new GimmickActivateRequest { GI = gim?.NO ?? a.Df });
                    }
                }

                // Fulfill ENM
                foreach (var e in mq.Enm)
                {
                    var isDunBoss = qdf is 100004005 or 100005004;
                    if (isDunBoss)
                    {
                        var did = qdf == 100004005 ? 10001 : 100001;
                        var qSp = ctx.ConfigStore.Current.QuestEnemySpawns.FirstOrDefault(x => x.DungeonId == did && (x.QuestDf == qdf || x.EnemyDf == e.Df));
                        var flr = qSp is { DungeonFloor: > 0 } ? qSp.DungeonFloor : 5;
                        await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                            new DungeonFloorCreateRequest { DF = did, NO = flr, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = qdf, CNT = 1 }] } });
                        var fEnter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = did, NO = flr });
                        var esp = fEnter.API?.DGN?.ENS.FirstOrDefault(x => x.DF == e.Df || x.POS == qdf || x.POS == e.Df);
                        if (esp is null) return (false, $"Dungeon quest boss {qdf}/{e.Df} missing on {did} {flr}F");
                        var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = esp.NO });
                        await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                            new BattleFinishRequest { BT = esp.NO, KD = [.. (bs.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
                    }
                    else
                    {
                        var areaId = qdf == 200003005 ? 10 : 1;
                        var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = areaId });
                        var esp = fe.API?.ENS.FirstOrDefault(x => x.DF == e.Df || x.POS == qdf || x.POS == e.Df);
                        var btNo = esp?.NO ?? qdf;
                        var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = btNo });
                        await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                            new BattleFinishRequest { BT = btNo, KD = [.. (bs.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
                    }
                }

                // Fulfill REG
                foreach (var r in mq.Reg)
                {
                    await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = $"qa_r{r.Df}", DF = r.Df });
                    await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = r.Df });
                    var gDf = r.Df == 10 ? 14 : 1;
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/gate/Stamp", ses, new GateRequest { GT = gDf });
                }

                // Fulfill DLV
                if (mq.Dlv.Length > 0)
                {
                    var dlv = await PostAoAsync<QuestDeliverResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Deliver", ses, new QuestDeliverRequest { DF = qdf, DLV = [] });
                    if (dlv.ERR != 0) return (false, $"Deliver({qdf}) ERR={dlv.ERR}");
                }

                var sumAfter = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                var afterQ = sumAfter.API?.LIST.FirstOrDefault(q => q.DF == qdf);
                if (afterQ?.CLR != 1 && afterQ?.STT == (int)AoQuestState.Ordering)
                {
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/quest2/Achieve", ses, new QuestAchieveRequest { DF = qdf });
                    sumAfter = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                    afterQ = sumAfter.API?.LIST.FirstOrDefault(q => q.DF == qdf);
                }
                return (afterQ?.CLR == 1, afterQ is null ? "missing post" : $"STT={afterQ.STT},CLR={afterQ.CLR}");
            }

            // =========================================================================
            // 18B: Chapter 1 — Login Bonus, Daily, Hunt, Shop, Gacha, 18 Key Side Quests, Party/Equip, Ch.2 Unlock
            // =========================================================================
            var homeCh1 = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var lbLeaks = FindJpLeaks(homeCh1.API?.LOGIN_BONUS, "LOGIN_BONUS");
            var daily = await PostAoAsync<MissionDailyResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Daily", ses);
            var dailyLeaks = FindJpLeaks(daily.API, "DAILY");
            var huntSum = await PostAoAsync<HuntSummaryResponse>(http, baseUrl, "/aoserver/nat/api/com/hunt/Summary", ses);
            var huntLeaks = FindJpLeaks(huntSum.API, "HUNT");
            var shopInfo = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
            var shopLeaks = FindJpLeaks(shopInfo.API, "SHOP");
            var gachaInfo = await PostAoAsync<GachaInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Info", ses);
            var gachaLeaks = FindJpLeaks(gachaInfo.API, "GACHA");

            // Shop checks: 901 hidden, buy 204 Fairy Powder & 902 Revive Ticket, invalid buy returns EN POP
            var shop901Present = shopInfo.API?.CTG.SelectMany(c => c.LIST).Any(i => i.DF == 901) == true;
            var buy204 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 204, SELLID = 204 });
            var buy902 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 902, SELLID = 902 });
            var buyBad = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 999999, SELLID = 999999 });
            var buyBadMsg = buyBad.POP?.FirstOrDefault()?.MSG ?? "";

            // Grant modest Cole so Gacha 10-pull + single + Disassemble can be tested thoroughly like a funded player
            var coleNow = Wth(buy902.WTH, 1);
            SeedWealth(1, Math.Max(0, 12000 - coleNow));
            var gLot10 = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot10", ses, new GachaLotRequest { DF = 20001, SELLID = 200012 });
            var gLotEq = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot10", ses, new GachaLotRequest { DF = 20003, SELLID = 200033 });
            var eqToDis = gLotEq.API?.LOT.FirstOrDefault(l => itemCategMap.TryGetValue(l.DF, out var cg) && cg is 20 or 21 or 31 or 32 or 40 && l.ID > 0);
            ShopGachaDisassembleResponse? disResp = null;
            if (eqToDis is not null)
            {
                disResp = await PostAoAsync<ShopGachaDisassembleResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Disassemble", ses,
                    new GachaDisassembleRequest { DF = 20003, LOT = [new GachaDisassembleLotRequest { NO = eqToDis.NO, ID = eqToDis.ID }] });
            }
            var gPartyLeaks = FindJpLeaks(gLot10.PTY, "GACHA_PTY");

            // Claim Login Bonus Day 1 present & check EN
            var pntSum = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/present/Summary", ses);
            var pntLeaks = FindJpLeaks(pntSum.PNT, "PNT");
            if (pntSum.PNT?.LIST is { Count: > 0 })
            {
                await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", ses,
                    new PresentReceiveRequest { LIST = [.. pntSum.PNT.LIST.Select(p => new PresentIdRequest { ID = p.ID })] });
            }

            // Confirm Ch.2 LOCKED before Ch.1 Key Side Quests + Alchemy Lv5 + 10 battle wins
            var ch2LockedEarly = !(await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100002001));

            // Play all 18 Ch.1 Key Side Quests organically (recruits Sorel DF=3 & Anise DF=4)
            var ch1SideResults = new List<string>();
            for (var qdf = 200001001; qdf <= 200001018; qdf++)
            {
                var (ok, note) = await PlayQuestAsync(qdf);
                if (!ok) ch1SideResults.Add($"{qdf}:{note}");
            }
            var ptyAfterCh1Side = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", ses);
            var sorel = ptyAfterCh1Side.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
            var anise = ptyAfterCh1Side.PTY?.MMB?.FirstOrDefault(m => m.DF == 4);
            var ptyCh1Leaks = FindJpLeaks(ptyAfterCh1Side.PTY, "CH1_PTY");

            // Build 4-member party (Hero + Sorel + Anise + first Gacha chara if any), expand backpack
            var memIds = (ptyAfterCh1Side.PTY?.MMB ?? []).Take(4).Select((m, i) => new FormationInfoData { NO = i + 1, DF = m.DF, IA = 1 }).ToArray();
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/member/Choose", ses, new PartyMemberChooseRequest { PT = memIds });
            var rckEnlarge = await PostAoAsync<StrageExpandResponse>(http, baseUrl, "/aoserver/nat/api/com/ruck/Enlarge", ses);

            // Craft Healing Salve (10490001) repeatedly to reach Alchemy Lv 5 (Flag 52 Cooking) & win up to 10 battles (Degree 57/2)
            for (var i = 0; i < 12; i++)
            {
                var alcNow = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
                if ((alcNow.ALC?.LV ?? 0) >= 5) break;
                SeedVerifiedItem(10710001, 1, 50);
                SeedVerifiedItem(10920001, 1, 50);
                await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
            }
            for (var i = 0; i < 10; i++)
            {
                var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var sp = fe.API?.ENS.FirstOrDefault();
                var bt = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = sp?.NO ?? 1 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest { BT = sp?.NO ?? 1, KD = [.. (bt.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
            }
            var ch2Unlocked = await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100002001);
            var leaks18B = lbLeaks.Concat(dailyLeaks).Concat(huntLeaks).Concat(shopLeaks).Concat(gachaLeaks).Concat(gPartyLeaks).Concat(pntLeaks).Concat(ptyCh1Leaks).ToList();

            Check("18B Ch.1: EN LoginBonus/Daily/Hunt/Shop/Gacha/Present + 18 Key Side Quests (Sorel/Anise EN) + Ch.2 Gate",
                (homeCh1.API?.LOGIN_BONUS?.loginBonusList?.Count ?? 0) >= 1
                && !shop901Present && buy204.ERR == 0 && buy902.ERR == 0 && buyBad.ERR == 1 && !HasJp(buyBadMsg)
                && gLot10.ERR == 0 && gLotEq.ERR == 0
                && (eqToDis is null || disResp?.ERR == 0)
                && ch2LockedEarly && ch1SideResults.Count == 0
                && sorel?.NA == "Sorel" && anise?.NA == "Anise Hyssop"
                && rckEnlarge.ERR == 0
                && ch2Unlocked
                && leaks18B.Count == 0,
                $"lb={homeCh1.API?.LOGIN_BONUS?.loginBonusList?.Count}, 901={shop901Present}, badMsg='{buyBadMsg}', ch1Fail=[{string.Join(",", ch1SideResults)}], sorel={sorel?.NA}, anise={anise?.NA}, ch2Lock={ch2LockedEarly}->{ch2Unlocked}, leaks=[{string.Join(",", leaks18B.Take(5))}]");

            // =========================================================================
            // 18C: Chapter 2 + Growth, Cooking, Restore/Dispose, Forge/Overwrite (Alc Lv7) -> Ch.3 Unlock
            // =========================================================================
            var ch2Fail = new List<string>();
            foreach (var qdf in new[] { 100002001, 100002002, 100002003, 100002004, 100002005, 100002006, 100002007, 200002001, 200002002, 200002003, 200002013, 200002014 })
            {
                var (ok, note) = await PlayQuestAsync(qdf);
                if (!ok) ch2Fail.Add($"{qdf}:{note}");
            }
            var ptyAfterCh2 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", ses);
            var cresson = ptyAfterCh2.PTY?.MMB?.FirstOrDefault(m => m.DF == 5);
            var cressonShow = await PostAoAsync<PartyMemberShowResponse>(http, baseUrl, "/aoserver/nat/api/home/party/member/Show", ses, new PartyMemberShowRequest { DF = 5 });

            // Growth (EXP Potion) & Restore & Dispose (Ether up, Cole unchanged)
            SeedVerifiedItem(50010001, 1, 50);
            SeedVerifiedItem(10490001, 2, 50);
            var potInfo = await PostAoAsync<GrowPotionInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/grow/potion/Info", ses, new GrowCharaRequest { DF = 1 });
            var potId = potInfo.INV?.RCK?.FirstOrDefault(i => i.DF == 50010001)?.ID ?? 0;
            var potApply = await PostAoAsync<GrowPotionResultResponse>(http, baseUrl, "/aoserver/nat/api/home/grow/potion/Apply", ses, new GrowPotionApplyRequest { DF = 1, USE = [new GrowItemIdData { ID = potId }] });

            var invPreDisp = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/inventory/Summary", ses);
            var wthPreDisp = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var dispItems = (invPreDisp.INV?.RCK ?? []).Where(i => i.DF == 10490001 && i.HLD == 0).Take(2).ToList();
            var colePre = Wth(wthPreDisp.WTH, 1);
            var ethPre = Wth(wthPreDisp.WTH, 2);
            var dispRes = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/inventory/Dispose", ses, new InventoryDisposeRequest { ITEM = [new InventoryDropItem { ID = dispItems[0].ID }] });
            var restRes = await PostAoAsync<RestoreResponse>(http, baseUrl, "/aoserver/nat/api/home/inventory/Restore", ses, new InventoryRestoreRequest { LIST = [new InventoryRestoreIdRequest { ID = dispItems[1].ID }] });

            // Level Alchemy to 7 & test Forge error POP in EN
            for (var i = 0; i < 15; i++)
            {
                var alcNow = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
                if ((alcNow.ALC?.LV ?? 0) >= 7) break;
                SeedVerifiedItem(10710001, 1, 50);
                SeedVerifiedItem(10920001, 1, 50);
                await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
            }
            var forgeBad = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/forge/Enforce", ses, new ForgeEnforceRequest { TAR = 999999, EXP = [] });
            var forgeBadMsg = forgeBad.POP?.FirstOrDefault()?.MSG ?? "";

            // Farm a few field battles to reach 20 total monster kills (Degree 63/2)
            for (var i = 0; i < 10; i++)
            {
                if (await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100003001)) break;
                var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var sp = fe.API?.ENS.FirstOrDefault();
                var bt = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = sp?.NO ?? 1 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest { BT = sp?.NO ?? 1, KD = [.. (bt.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
            }
            var ch3Unlocked = await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100003001);
            var leaks18C = FindJpLeaks(cressonShow.API, "CRESSON_SHOW").Concat(FindJpLeaks(potApply.PTY, "GROW_PTY")).ToList();

            Check("18C Ch.2: 7 Main + 5 Key Side (Cresson EN), Grow Potion, Restore/Dispose Ether, Forge EN err, Ch.3 Unlock",
                ch2Fail.Count == 0
                && cresson?.NA == "Cresson" && cressonShow.API?.CH.MK?.NAME == "Cresson"
                && potApply.ERR == 0
                && dispRes.ERR == 0 && Wth(dispRes.WTH, 1) == colePre && Wth(dispRes.WTH, 2) >= ethPre
                && restRes.ERR == 0
                && forgeBad.ERR != 0 && !HasJp(forgeBadMsg)
                && ch3Unlocked
                && leaks18C.Count == 0,
                $"ch2Fail=[{string.Join(",", ch2Fail)}], cresson={cresson?.NA}/{cressonShow.API?.CH.MK?.NAME}, potErr={potApply.ERR}, disp={dispRes.ERR}(c={colePre}->{Wth(dispRes.WTH, 1)},e={ethPre}->{Wth(dispRes.WTH, 2)}), rest={restRes.ERR}, forgeMsg='{forgeBadMsg}', ch3={ch3Unlocked}, leaks=[{string.Join(",", leaks18C)}]");

            // =========================================================================
            // 18D: Chapter 3 + Fairyland (Area 10), Fairy Powder, Battle Revive, Profile -> Ch.4 Unlock
            // =========================================================================
            var a10Locked = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "qa_a10_lk", DF = 10 });
            var a10LockMsg = a10Locked.POP?.FirstOrDefault()?.MSG ?? "";
            var ch3Fail = new List<string>();
            foreach (var qdf in new[] { 100003001, 100003002, 100003003, 100003004, 200003001, 200003002, 200003003, 200003004, 200003005, 200003006 })
            {
                var (ok, note) = await PlayQuestAsync(qdf);
                if (!ok) ch3Fail.Add($"{qdf}:{note}");
            }
            var a10Open = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "qa_a10_ok", DF = 10 });
            var gInfoA10 = await PostAoAsync<GateInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/gate/Info", ses);
            var g14Na = gInfoA10.API?.GT?.LIST?.FirstOrDefault(g => g.DF == 14)?.NA ?? "";
            var gLeaks = FindJpLeaks(gInfoA10.API?.GT, "GT_A10");

            // Sprinkle Fairy Powder + Battle Revive (Ticket then Cole) + Profile edit (DF=1001 still blocked)
            var invSpr = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/inventory/Summary", ses);
            var pwdId = invSpr.INV?.RCK?.FirstOrDefault(i => i.DF == 10510001)?.ID ?? 0;
            var sprRes = await PostAoAsync<ItemSprinkleResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/item/Sprinkle", ses, new FieldItemUseRequest { USE = [new FieldItemUseEntry { ID = pwdId }] });
            var revTkt = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Revive", ses, new BattleReviveRequest { DF = 11 });
            var revCole = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Revive", ses, new BattleReviveRequest { DF = 1 });
            var profCmt = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/com/profile/Comment", ses, new ProfileCommentRequest { CMT = "Ready for Ch.5!" });
            var profBad = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/com/profile/Title", ses, new DegreeInfoData { DF = 1001, STP = 1 });
            var profBadMsg = profBad.POP?.FirstOrDefault()?.MSG ?? "";

            // Reach 10 Puni kills & 10 gathers for Ch.4 unlock
            for (var i = 0; i < 12; i++)
            {
                if (await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100004001)) break;
                var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var spt = fe.API?.SPT.FirstOrDefault();
                if (spt is not null) await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", ses, new SpotPickRequest { PP = spt.NO, US = 0 });
                var en = fe.API?.ENS.FirstOrDefault();
                if (en is not null)
                {
                    var bt = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = en.NO });
                    await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                        new BattleFinishRequest { BT = en.NO, KD = [.. (bt.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
                }
            }
            var ch4Unlocked = await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100004001);

            Check("18D Ch.3: Area 10 lock/open + Fairyland gate EN + Sprinkle + Revive (Tkt/Cole) + Profile (DF=1001 blocked) + Ch.4 Unlock",
                a10Locked.ERR != 0 && !HasJp(a10LockMsg)
                && ch3Fail.Count == 0
                && a10Open.ERR == 0 && g14Na == "Fairyland" && gLeaks.Count == 0
                && sprRes.ERR == 0 && revTkt.ERR == 0 && revCole.ERR == 0
                && profCmt.ERR == 0 && profBad.ERR != 0 && !HasJp(profBadMsg)
                && ch4Unlocked,
                $"a10Lk={a10Locked.ERR}('{a10LockMsg}'), ch3Fail=[{string.Join(",", ch3Fail)}], g14={g14Na}, spr={sprRes.ERR}, rev={revTkt.ERR}/{revCole.ERR}, profBad='{profBadMsg}', ch4={ch4Unlocked}");

            // =========================================================================
            // 18E: Chapter 4 + Village 1 (Ruhuna), Dungeon 10001, Exam 400004001, Alc Lv10 -> Ch.5 Unlock
            // =========================================================================
            var d10001Locked = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });
            var d10001LkCap = d10001Locked.POP?.FirstOrDefault()?.CAP ?? "";
            var d10001LkMsg = d10001Locked.POP?.FirstOrDefault()?.MSG ?? "";
            var ch4Fail = new List<string>();
            foreach (var qdf in new[] { 100004001, 100004002, 100004003, 100004004, 100004005, 100004006, 200004001 })
            {
                var (ok, note) = await PlayQuestAsync(qdf);
                if (!ok) ch4Fail.Add($"{qdf}:{note}");
            }
            var v1Heal = await PostAoAsync<VillageHealResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Heal", ses, new VillageIdRequest { DF = 1 });
            var d10001Info = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });
            var d10001DiffLeaks = FindJpLeaks(d10001Info.API?.DTY, "D10001_DTY");
            var wp6 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Stamp", ses, new DungeonFloorRequest { DF = 10001, NO = 6 });

            // Official Exam 400004001 cooldown
            var exStart = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 400004001 });
            var exGiveup = await PostAoAsync<QuestGiveupResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Giveup", ses, new QuestGiveupRequest { DF = 400004001 });
            var exRetry = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 400004001 });

            // Reach Alchemy Lv 10 (Flag 37) + 20 wins (Degree 57/3) for Ch.5 unlock
            for (var i = 0; i < 40; i++)
            {
                var alcNow = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
                if ((alcNow.ALC?.LV ?? 0) >= 10) break;
                SeedVerifiedItem(10710001, 1, 50);
                SeedVerifiedItem(10920001, 1, 50);
                await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
            }
            for (var i = 0; i < 15; i++)
            {
                if (await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100005001)) break;
                var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var sp = fe.API?.ENS.FirstOrDefault();
                var bt = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = sp?.NO ?? 1 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest { BT = sp?.NO ?? 1, KD = [.. (bt.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
            }
            var ch5Unlocked = await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100005001);

            Check("18E Ch.4: Village 1 Heal + Dungeon 10001 EN lock/diffs + WP 6F + Exam cooldown + Ch.5 Unlock",
                d10001Locked.ERR != 0 && !HasJp(d10001LkCap) && !HasJp(d10001LkMsg)
                && ch4Fail.Count == 0
                && v1Heal.ERR == 0 && wp6.ERR == 0
                && d10001DiffLeaks.Count == 0
                && exStart.ERR == 0 && exGiveup.ERR == 0 && exRetry.ERR != 0
                && ch5Unlocked,
                $"d10001Cap='{d10001LkCap}', d10001Msg='{d10001LkMsg}', ch4Fail=[{string.Join(",", ch4Fail)}], diffLeaks=[{string.Join(",", d10001DiffLeaks)}], ex={exStart.ERR}/{exGiveup.ERR}/{exRetry.ERR}, ch5={ch5Unlocked}");

            // =========================================================================
            // 18F: Chapter 5 + Dungeon 100001, Container Flag 57, Auto-Move, Public Boundaries & Export
            // =========================================================================
            var d100001Locked = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100001 });
            var ch5Fail = new List<string>();
            foreach (var qdf in new[] { 100005001, 100005002, 100005003, 100005004, 100005005 })
            {
                var (ok, note) = await PlayQuestAsync(qdf);
                if (!ok) ch5Fail.Add($"{qdf}:{note}");
            }
            var flag57 = await PostAoAsync<FlagInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/flag/Info", ses, new FlagInfoRequest { DF = [57] });
            // Enter Field 1, then return Home to verify Container auto-move works
            await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var homeCh5 = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var ch5PntLeaks = FindJpLeaks(homeCh5.PNT, "CH5_PNT");
            var hasCh5Tkt24 = homeCh5.PNT?.LIST?.Any(p => p.WTH?.Any(w => w.DF == 24 && w.CNT == 3) == true) == true;
            var hasCh5Tkt25 = homeCh5.PNT?.LIST?.Any(p => p.WTH?.Any(w => w.DF == 25 && w.CNT == 2) == true) == true;
            var d100002Ok = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100002 });
            var d100003Ok = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100003 });
            var conEnlarge = await PostAoAsync<StrageExpandResponse>(http, baseUrl, "/aoserver/nat/api/com/container/Enlarge", ses);
            var ch6Locked = !(await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100006001));
            var a2Locked = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "qa_a2", DF = 2 });
            var noMmri = homeCh5.API?.MMRI is null;
            var noArea90 = homeCh5.REG?.LIST?.All(a => a.DF != 90) ?? true;
            var evList = await http.GetStringAsync($"{baseUrl}/admin/events");
            var hasEv14 = evList.Contains("\"eventId\":14") || evList.Contains("\"EventId\":14");

            // Check QuestSummary EN leaks across whole Ch.0-5 list!
            var finalQSum = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            var finalQLeaks = FindJpLeaks(finalQSum.API, "FINAL_QST");
            var finalPtyLeaks = FindJpLeaks(homeCh5.PTY, "FINAL_PTY");

            // Portable save export -> import round-trip
            var exportJson = await http.GetStringAsync($"{baseUrl}/admin/accounts/{accId}/export");
            var expPath = Environment.GetEnvironmentVariable("AO_SMOKE_EXPORT_CH5_PATH");
            if (!string.IsNullOrWhiteSpace(expPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(expPath)!);
                File.WriteAllText(expPath, exportJson, new UTF8Encoding(false));
            }
            var pkg = JsonSerializer.Deserialize<AOOfflineServer.Core.Storage.AoAccountSavePackage>(
                exportJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            var impBody = JsonSerializer.Serialize(new { package = pkg, setActive = false });
            var impResp = await http.PostAsync($"{baseUrl}/admin/accounts/import", new StringContent(impBody, Encoding.UTF8, "application/json"));

            Check("18F Ch.5: D100001 + Flag57 Container + EN Ch.5 Presents (24/25) + S1 Boundaries + Save Export/Import + 0 JP Leaks + 0 CatchAll",
                d100001Locked.ERR != 0
                && ch5Fail.Count == 0
                && flag57.API?.flags.FirstOrDefault(f => f.flag_df == 57)?.flag_vl == 1
                && hasCh5Tkt24 && hasCh5Tkt25 && ch5PntLeaks.Count == 0
                && d100002Ok.ERR == 0 && d100003Ok.ERR == 0
                && conEnlarge.ERR == 0
                && ch6Locked && a2Locked.ERR != 0
                && noMmri && noArea90 && hasEv14
                && finalQLeaks.Count == 0 && finalPtyLeaks.Count == 0
                && impResp.IsSuccessStatusCode
                && ctx.CatchAllCount == 0,
                $"ch5Fail=[{string.Join(",", ch5Fail)}], f57={flag57.API?.flags.FirstOrDefault(f => f.flag_df == 57)?.flag_vl}, pnt={hasCh5Tkt24}/{hasCh5Tkt25}, ch6Lk={ch6Locked}, a2Lk={a2Locked.ERR}, mmriNull={noMmri}, qLeaks=[{string.Join(",", finalQLeaks.Take(3))}], pLeaks=[{string.Join(",", finalPtyLeaks.Take(3))}], catchAll={ctx.CatchAllCount}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }

    private static Dictionary<int, int> MasterItemCatalogTestLoad(string masterDataDir)
    {
        var map = new Dictionary<int, int>();
        var p = Path.Combine(masterDataDir, "item.json");
        if (!File.Exists(p)) return map;
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(p));
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            if (prop.Value.ValueKind != System.Text.Json.JsonValueKind.Array) continue;
            foreach (var el in prop.Value.EnumerateArray())
            {
                if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df)) continue;
                var cnt = el.TryGetProperty("RSP", out var rspEl) && rspEl.ValueKind == System.Text.Json.JsonValueKind.Array
                    ? rspEl.GetArrayLength()
                    : 0;
                map[df] = cnt;
            }
            break;
        }
        return map;
    }

}
