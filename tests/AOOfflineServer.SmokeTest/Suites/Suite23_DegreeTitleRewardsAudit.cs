using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Endpoints;
using AOOfflineServer.Game;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.SmokeTest;

internal static partial class Program
{
    private static async Task RunDegreeTitleRewardsAuditSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 23: Degree / Title Mission Rewards (CSV R-A, Auto-Grant, Pitfalls #24/#33, M-C Migration, PNT, EN Loc) ---");

        var repoRoot = AoPathResolver.FindRepoRoot();
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_deg_suite23_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        static string NowJstStr() => DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");

        static bool ContainsCjk(string? s) =>
            !string.IsNullOrEmpty(s) && Regex.IsMatch(s, @"[\u3000-\u303F\u3040-\u309F\u30A0-\u30FF\u4E00-\u9FFF\uFF00-\uFFEF]");

        static PlayerGameState LoadDbState(AoEndpointContext ctx, long playerId)
        {
            var json = ctx.Db.GetStateJson(playerId);
            return string.IsNullOrWhiteSpace(json)
                ? new PlayerGameState()
                : (JsonSerializer.Deserialize<PlayerGameState>(json) ?? new PlayerGameState());
        }

        static void SaveDbState(AoEndpointContext ctx, long playerId, PlayerGameState s)
        {
            ctx.Db.SaveStateJson(playerId, JsonSerializer.Serialize(s));
            ctx.StateSvc.EvictPlayerState(playerId);
        }

        static void MutateDbState(AoEndpointContext ctx, long playerId, Action<PlayerGameState> mutate)
        {
            var s = LoadDbState(ctx, playerId);
            mutate(s);
            SaveDbState(ctx, playerId, s);
        }

        static void AddWealth(PlayerGameState s, int df, int delta)
        {
            s.Wealth.LIST ??= [];
            var w = s.Wealth.LIST.FirstOrDefault(x => x.DF == df);
            if (w is null)
            {
                w = new WealthInfoData { DF = df, CHG = new WealthCompensationData { GVN = 0, PRC = 0 } };
                s.Wealth.LIST.Add(w);
            }
            w.CHG.GVN = (int)Math.Max(0, Math.Min(999_999_999L, (long)w.CHG.GVN + delta));
        }

        static InventoryInfoData MakeInvItem(long id, int df, int categ, int qty = 50, int plc = 2, int trt = 0) =>
            new()
            {
                ID = id,
                DF = df,
                CATEG = categ,
                QTY = qty,
                QTYLM = 100,
                TRT = trt,
                PLC = plc
            };

        static bool IsValidPresentSplit(PresentInfoData p, HashSet<int> knownWealthDfs)
        {
            var hasItem = p.ITEM is { Length: > 0 };
            var hasWth = p.WTH is { Length: > 0 };
            if (hasItem == hasWth) return false;
            if (p.CHR is not null) return false;
            if (string.IsNullOrWhiteSpace(p.SND) || p.EPR != "2099-12-31 23:59:59") return false;
            if (hasItem)
            {
                return p.ICON == 0 && p.WTH is null && p.ITEM!.Length == 1 && p.ITEM[0].CNT >= 1;
            }
            var w = p.WTH![0];
            var expectedIcon = knownWealthDfs.Contains(w.DF) ? w.DF : 0;
            return p.ICON == expectedIcon && p.ITEM is null && p.WTH.Length == 1 && w.CNT >= 1;
        }

        static async Task<SessionData> CreateSalonHeroAsync(HttpClient http, string baseUrl, string guid, string name)
        {
            var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/title/user/Create", anon,
                new CreateUserRequest { GUID = guid, PLAT = 2, CV = 31503 });
            var ses = new SessionData { ID = (int)create.API!.USER.ID, CNT = 2, CV = 31503 };
            await PostAoAsync<SalonChooseResponse>(
                http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest
                {
                    DF = 1,
                    MAKE = new AppearanceInfoData { NAME = name, GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                });
            return ses;
        }

        static async Task FinishCh1TutorialAsync(HttpClient http, string baseUrl, SessionData ses)
        {
            foreach (var df in Ch1TutorialDfs)
            {
                await PostAoAsync<TutorialFinishResponse>(http, baseUrl, "/aoserver/nat/api/com/tuto/Finish", ses, new TutorialFinishRequest { DF = df });
            }
        }

        static void CopyConfigDir(string srcConfig, string dstConfig)
        {
            Directory.CreateDirectory(dstConfig);
            foreach (var sub in new[] { "table", "banners", "master_override" })
            {
                var srcDir = Path.Combine(srcConfig, sub);
                var dstDir = Path.Combine(dstConfig, sub);
                if (!Directory.Exists(srcDir)) continue;
                Directory.CreateDirectory(dstDir);
                foreach (var f in Directory.EnumerateFiles(srcDir))
                {
                    File.Copy(f, Path.Combine(dstDir, Path.GetFileName(f)), overwrite: true);
                }
            }
            var readme = Path.Combine(srcConfig, "README.md");
            if (File.Exists(readme)) File.Copy(readme, Path.Combine(dstConfig, "README.md"), overwrite: true);
        }

        static async Task<(Microsoft.AspNetCore.Builder.WebApplication App, AoEndpointContext Ctx, string BaseUrl)>
            StartLangServerAsync(string dbPath, string? cfgDir, string lang, bool autoReload = false, bool deleteExisting = true)
        {
            var dir = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (deleteExisting && File.Exists(dbPath)) File.Delete(dbPath);

            var overrides = new Dictionary<string, string?>
            {
                ["AOServer:DatabasePath"] = dbPath,
                ["AOServer:AutoReloadConfig"] = autoReload ? "true" : "false",
                ["AOServer:VerboseLogging"] = "false",
                ["AOServer:Language"] = lang,
                ["Logging:LogLevel:Default"] = "Error"
            };
            if (!string.IsNullOrEmpty(cfgDir)) overrides["AOServer:ConfigDir"] = cfgDir;

            var (app, ctx) = AoServerApp.Build(
                args: [],
                configOverrides: overrides,
                listenUrlOverride: "http://127.0.0.1:0",
                skipAssetStoreInit: true);
            await app.StartAsync();
            return (app, ctx, app.Urls.First().TrimEnd('/'));
        }

        static void InjectActiveBattle(PlayerStateStore store, long playerId, int spotNo, int areaId, int enemyDf, int lv)
        {
            var prop = typeof(PlayerStateStore).GetProperty("ActiveBattleSessions", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
            var dict = prop.GetValue(store)!;
            var asm = typeof(PlayerStateStore).Assembly;
            var enemyType = asm.GetType("AOOfflineServer.Game.ActiveBattleEnemy")!;
            var sessType = asm.GetType("AOOfflineServer.Game.ActiveBattleSession")!;
            var enemy = Activator.CreateInstance(enemyType, [0, enemyDf, lv, 1])!;
            var listType = typeof(List<>).MakeGenericType(enemyType);
            var list = Activator.CreateInstance(listType)!;
            listType.GetMethod("Add")!.Invoke(list, [enemy]);
            var sess = Activator.CreateInstance(sessType, [spotNo, areaId, false, list])!;
            dict.GetType().GetProperty("Item")!.SetValue(dict, sess, [playerId]);
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var dbPath = Path.Combine(tempRoot, "s23_main.db");
        var repoCfgDir = GameConfigStore.ResolveConfigDir(null);

        try
        {
            // --- 23A (AC-01): CSV Integrity, 5-Slot Guard, Master Validation & Exact R-A Totals ---
            var csvPath = Path.Combine(repoCfgDir, "table", "DegreeMissionRules.csv");
            var rawBytes = File.ReadAllBytes(csvPath);
            var hasBom = rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF;
            var hasOnlyCrlf = rawBytes.Length > 0 && !Encoding.UTF8.GetString(rawBytes).Replace("\r\n", "").Contains('\n');

            var (app, ctx, baseUrl, _) = await StartTestServerAsync(dbPath);
            try
            {
                var rules = ctx.ConfigStore.Current.DegreeMissionRules;
                var itemsByDf = ctx.StateSvc.Master.GetItemMasterLookup().ByDf;
                var skillsById = ctx.StateSvc.Master.GetSkillMasterLookup().ById;
                var (_, knownWealthDfs) = ctx.StateSvc.Master.GetWealthNameLookup();

                var r11_0 = rules.FirstOrDefault(r => r.DegreeDf == 11 && r.Step == 0);
                var blank11_0 = r11_0 is not null && r11_0.RewardItems.Length == 0 && r11_0.RewardWealth.Length == 0;
                var badRows = new List<string>();
                long totalEth = 0, totalCole = 0;
                int totalWEnt = 0, totalIEnt = 0, maxSlots = 0, populated = 0;

                foreach (var r in rules)
                {
                    var slots = r.RewardItems.Length + r.RewardWealth.Length;
                    maxSlots = Math.Max(maxSlots, slots);
                    if (slots > 4) badRows.Add($"{r.DegreeDf}:{r.Step} slots={slots}");
                    if (r.DegreeDf == 11 && r.Step == 0) continue;
                    if (slots == 0) badRows.Add($"{r.DegreeDf}:{r.Step} empty");
                    else populated++;

                    foreach (var it in r.RewardItems)
                    {
                        totalIEnt++;
                        if (!itemsByDf.ContainsKey(it.Df) || it.Cnt < 1 || it.Qty is < 1 or > 100 || (it.Trt != 0 && !skillsById.ContainsKey(it.Trt)))
                            badRows.Add($"{r.DegreeDf}:{r.Step} badItem={it.Df}");
                    }
                    foreach (var w in r.RewardWealth)
                    {
                        totalWEnt++;
                        if (!knownWealthDfs.Contains(w.Df) || w.Amt < 1)
                            badRows.Add($"{r.DegreeDf}:{r.Step} badWth={w.Df}");
                        if (w.Df == 2) totalEth += w.Amt;
                        if (w.Df == 1) totalCole += w.Amt;
                    }
                }

                Check("23A (AC-01) DegreeMissionRules.csv BOM/CRLF, 809/810 populated, 11:0 blank, max<=4 slots, valid Master IDs & R-A totals",
                    hasBom && hasOnlyCrlf && rules.Count == 810 && blank11_0 && populated == 809
                    && maxSlots == 4 && badRows.Count == 0
                    && totalEth == 1_100_350 && totalCole == 80_020 && totalWEnt == 1_839 && totalIEnt == 56,
                    $"bom={hasBom}, crlf={hasOnlyCrlf}, rules={rules.Count}, pop={populated}, maxSlots={maxSlots}, eth={totalEth}, cole={totalCole}, wEnt={totalWEnt}, iEnt={totalIEnt}, bad={string.Join(",", badRows.Take(5))}");

                // --- 23B (AC-06): New Game & Tutorial Safety + HardMode DF=1001 Guard ---
                var sesNew = await CreateSalonHeroAsync(http, baseUrl, "s23-newgame", "DegHero");
                var newPid = sesNew.ID;
                var initState = LoadDbState(ctx, newPid);
                var starterPresentCount = initState.Presents.Count;
                var initTokenPresent = initState.AppliedMigrations.Contains("degree_rewards_init_v1")
                    && initState.GrantedDegreeSteps.Count == 0;
                var hero = initState.Party.MMB?.FirstOrDefault(m => m.DF == 1);
                var newGameInvariantsOk = hero is not null
                    && hero.EQU?.BD == initState.Inventory.EQU?.FirstOrDefault(e => e.DF == 30029999)?.ID
                    && hero.GRD == 2 && hero.LVCAP == 20
                    && initState.Recipes.Count == 3
                    && initState.Party.ITM?.MANU?.LIM == 2
                    && initState.Quests.Count(q => q.DF is 300001001 or 300001002 or 300001003) == 3;

                // Push metrics BEFORE clearing tutorial — must NOT grant any reward!
                MutateDbState(ctx, newPid, s =>
                {
                    s.Stats.TotalGatherCount = 5;
                    s.Stats.BattleWinCount = 5;
                });

                var preTutTitle = await PostAoAsync<MissionTitleResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Title", sesNew);
                var preTut11 = preTutTitle.API!.FirstOrDefault(d => d.DF == 11);
                var preTut51 = preTutTitle.API!.FirstOrDefault(d => d.DF == 51);
                var preTut1001 = preTutTitle.API!.FirstOrDefault(d => d.DF == 1001);

                // Clear Tutorial (100001001) — Ch.1 complete, still < Ch.31
                MutateDbState(ctx, newPid, s => s.ClearedQuestDfs.Add(ctx.ConfigStore.Current.Global.TutorialCompleteQuestDf));
                var postCh1Title = await PostAoAsync<MissionTitleResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Title", sesNew);
                var postCh1_51 = postCh1Title.API!.FirstOrDefault(d => d.DF == 51);
                var postCh1_1001 = postCh1Title.API!.FirstOrDefault(d => d.DF == 1001);
                var postCh1PntCnt = postCh1Title.PNT?.CNT ?? -1;
                var ch1State = LoadDbState(ctx, newPid);
                var ch1No1001 = !ch1State.GrantedDegreeSteps.Contains("1001:1")
                    && ch1State.GrantedDegreeSteps.Contains("51:1")
                    && ch1State.GrantedDegreeSteps.Contains("57:1");

                // Clear ALL Ch.31 main quests -> DF=1001 must unlock & grant 4 Wealth mails
                var ch31MainDfs = ctx.StateSvc.Master.GetMasterQuestCatalog().AllQuests
                    .Where(q => q.Categ == (int)AoQuestCategory.Main && !q.Invisible && q.Chapter == ctx.ConfigStore.Current.QuestChapterPolicy.HardModeUnlockChapter)
                    .Select(q => q.Df)
                    .ToList();
                MutateDbState(ctx, newPid, s =>
                {
                    foreach (var qdf in ch31MainDfs) s.ClearedQuestDfs.Add(qdf);
                });
                var postCh31Title = await PostAoAsync<MissionTitleResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Title", sesNew);
                var postCh31_1001 = postCh31Title.API!.FirstOrDefault(d => d.DF == 1001);
                var ch31State = LoadDbState(ctx, newPid);
                var ch31Granted1001 = ch31State.GrantedDegreeSteps.Contains("1001:1")
                    && ch31State.Presents.Any(p => p.WTH is { Length: 1 } w && w[0].DF == 86 && w[0].CNT == 1)
                    && ch31State.Presents.Any(p => p.WTH is { Length: 1 } w && w[0].DF == 21 && w[0].CNT == 1);

                Check("23B (AC-06) New Game invariants intact, Tutorial blocks degree grants, HardMode DF=1001 gated until Ch.31+",
                    initTokenPresent && newGameInvariantsOk
                    && preTutTitle.PNT is not null && preTutTitle.PNT.CNT == starterPresentCount && preTutTitle.PNT.LIST?.Count == starterPresentCount
                    && preTut11?.STPS.FirstOrDefault(x => x.STP == 0) is { CLR: 1, GVN: 1 }
                    && preTut51?.STPS.FirstOrDefault(x => x.STP == 1) is { CLR: 1, GVN: 0 }
                    && preTut1001 is null
                    && postCh1_1001 is null && ch1No1001 && postCh1PntCnt == starterPresentCount + 5
                    && postCh1_51?.STPS.FirstOrDefault(x => x.STP == 1) is { CLR: 1, GVN: 1 }
                    && postCh31_1001 is not null && ch31Granted1001,
                    $"init={initTokenPresent}, inv={newGameInvariantsOk}, starterPnt={starterPresentCount}, prePnt={preTutTitle.PNT?.CNT}, ch1Pnt={postCh1PntCnt}, ch1No1001={ch1No1001}, ch31_1001={ch31Granted1001}");

                // --- 23C (AC-02): Mission/Title Protocol, Mid-Step Transition & allDone (NOW == NXT) ---
                var d51Mid = postCh1_51!;
                var midOk = d51Mid.NOW == 1 && d51Mid.NXT == 2
                    && d51Mid.RWD_ITM.Length == 0
                    && d51Mid.RWD_WTH.Length == 2
                    && d51Mid.STPS[0] is { CLR: 1, GVN: 1 }
                    && d51Mid.STPS[1] is { CLR: 0, GVN: 0 };

                MutateDbState(ctx, newPid, s => s.Stats.TotalGatherCount = 40);
                var allDoneTitle = await PostAoAsync<MissionTitleResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Title", sesNew);
                var d51Done = allDoneTitle.API!.First(d => d.DF == 51);
                var allDoneOk = d51Done.NOW == 5 && d51Done.NXT == 5
                    && d51Done.RWD_ITM.Length == 1 && d51Done.RWD_ITM[0].DF == 10510001
                    && d51Done.STPS.All(x => x.CLR == 1 && x.GVN == 1);

                Check("23C (AC-02) com/mission/Title mid-step GVN/RWD transition & allDone (NOW == NXT)",
                    allDoneTitle.ERR == 0 && allDoneTitle.PNT is { LIST: not null } && allDoneTitle.PNT.CNT == allDoneTitle.PNT.LIST.Count
                    && midOk && allDoneOk,
                    $"mid=(now={d51Mid.NOW},nxt={d51Mid.NXT}), done=(now={d51Done.NOW},nxt={d51Done.NXT},stpsClr={d51Done.STPS.Count(x => x.GVN == 1)})");

                // --- 23D (AC-03 & AC-08): Real HTTP Multi-Branch Triggers + PNT != null Across All 6 Endpoints ---
                var sesTrg = await CreateSalonHeroAsync(http, baseUrl, "s23-triggers", "TrgHero");
                var trgPid = sesTrg.ID;
                await FinishCh1TutorialAsync(http, baseUrl, sesTrg);
                long expPotId = 0;
                int talkQuestDf = 0;
                long apMailId = 0;
                var recItem = itemsByDf[10350001];
                MutateDbState(ctx, trgPid, s =>
                {
                    s.ClearedQuestDfs.Add(ctx.ConfigStore.Current.Global.TutorialCompleteQuestDf);
                    s.Presents.Clear();
                    s.GrantedDegreeSteps.Clear();
                    s.Stats.TotalGatherCount = 0;
                    s.Stats.BattleWinCount = 0;
                    s.Stats.TotalKillCount = 0;
                    s.Stats.KillsByEnemyKind.Clear();
                    s.Stats.KillsByEnemyDf.Clear();
                    s.Alchemy.LV = 4;
                    s.Alchemy.EXP = Math.Max(0, s.Alchemy.EXN - 1);
                    AddWealth(s, 1, 10000);
                    AddWealth(s, 2, 10000);
                    AddWealth(s, 10, 5);
                    s.Inventory.RCK ??= [];
                    foreach (var (matDf, needCnt) in recItem.RecipeMaterials)
                    {
                        var cat = itemsByDf.TryGetValue(matDf, out var mm) ? mm.Categ : 11;
                        for (var i = 0; i < needCnt; i++)
                            s.Inventory.RCK.Add(MakeInvItem(++s.NextItemId, matDf, cat, 50, 2));
                    }
                    var pot = MakeInvItem(++s.NextItemId, 50010003, 50, 50, 2);
                    expPotId = pot.ID;
                    s.Inventory.RCK.Add(pot);
                    var tq = s.Quests.FirstOrDefault(q => q.TALK is { Length: > 0 } && q.STT == (int)AoQuestState.Ordering);
                    if (tq is null)
                    {
                        var tm = ctx.StateSvc.Master.GetMasterQuestCatalog().AllQuests.First(q => q.Talk.Length > 0 && !q.Invisible);
                        tq = MasterQuestCatalog.BuildQuestDetail(tm, (int)AoQuestState.Ordering, (int)AoQuestStep.TryTarget);
                        s.Quests.Add(tq);
                    }
                    talkQuestDf = tq.DF;
                    AddWealth(s, 9999, 250);
                    apMailId = ++s.NextItemId;
                    s.Presents.Add(new PresentInfoData
                    {
                        ID = apMailId,
                        TTL = "AP",
                        MSG = "AP",
                        ICON = 0,
                        EPR = "2099-12-31 23:59:59",
                        SND = NowJstStr(),
                        ITEM = null,
                        WTH = [new PresentWealthInfoData { DF = 9999, CNT = 100 }],
                        CHR = null
                    });
                });

                // 1) home/alchemy/Alter -> AlchemyLevel 4 -> 5 triggers 11:1
                var altResp = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", sesTrg,
                    new AlchemyAlterRequest { DF = 10350001, FREE = 0 });
                var altOk = altResp.ERR == 0 && altResp.PNT is { LIST: not null } && altResp.PNT.CNT == altResp.PNT.LIST.Count;

                // 2) home/shop/gacha/Lot -> PNT != null even when BEN is empty
                var gachaResp = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot", sesTrg,
                    new GachaLotRequest { DF = 10000, SELLID = 1 });
                var gachaOk = gachaResp.ERR == 0 && gachaResp.PNT is { LIST: not null } && gachaResp.PNT.CNT == gachaResp.PNT.LIST.Count;

                // 3) home/grow/potion/Apply -> PNT != null
                var potResp = await PostAoAsync<GrowPotionResultResponse>(http, baseUrl, "/aoserver/nat/api/home/grow/potion/Apply", sesTrg,
                    new GrowPotionApplyRequest { DF = 1, USE = [new GrowItemIdData { ID = expPotId }] });
                var potOk = potResp.ERR == 0 && potResp.PNT is { LIST: not null } && potResp.PNT.CNT == potResp.PNT.LIST.Count;

                // 4) home/grow/food/Apply -> PNT != null
                var foodResp = await PostAoAsync<GrowFoodResultResponse>(http, baseUrl, "/aoserver/nat/api/home/grow/food/Apply", sesTrg,
                    new GrowFoodApplyRequest { DF = 1, FOOD = [] });
                var foodOk = foodResp.PNT is { LIST: not null } && foodResp.PNT.CNT == foodResp.PNT.LIST.Count;

                // 5) home/grow/exceed/Apply -> PNT != null
                var excResp = await PostAoAsync<GrowExceedResultResponse>(http, baseUrl, "/aoserver/nat/api/home/grow/exceed/Apply", sesTrg,
                    new GrowCharaRequest { DF = 1 });
                var excOk = excResp.PNT is { LIST: not null } && excResp.PNT.CNT == excResp.PNT.LIST.Count;

                // 6) home/npc/quest/Talk -> PNT != null
                var talkResp = await PostAoAsync<QuestTalkResponse>(http, baseUrl, "/aoserver/nat/api/home/npc/quest/Talk", sesTrg,
                    new NpcQuestTalkRequest { DF = talkQuestDf });
                var talkOk = talkResp.ERR == 0 && talkResp.PNT is { LIST: not null } && talkResp.PNT.CNT == talkResp.PNT.LIST.Count;

                // 7) explore/field/spot/Pick -> GatherCount 0 -> 1 triggers 51:1
                await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", sesTrg,
                    new ExploreRoomCreateRequest { DF = 1 });
                var pickResp = await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", sesTrg,
                    new SpotPickRequest { PP = 1, US = 0 });

                // 8) battle/Finish -> BattleWinCount / EnemyKillCount / EnemyKind / Boss DF 10210 (9 -> 10 triggers 81:1)
                MutateDbState(ctx, trgPid, s => s.Stats.KillsByEnemyDf[10210] = 9);
                InjectActiveBattle(ctx.StateSvc.Store, trgPid, spotNo: 99, areaId: 1, enemyDf: 10210, lv: 5);
                var btlResp = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", sesTrg,
                    new BattleFinishRequest { BT = 99, KD = [new BattleKillEnemyRequest { NO = 0 }] });

                // 9) PresentReceive AP 100 -> 250+100=350 triggers 71:1!
                var rcvApResp = await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", sesTrg,
                    new PresentReceiveRequest { LIST = [new PresentIdRequest { ID = apMailId }] });

                var trgStateAfter = LoadDbState(ctx, trgPid);
                var allTriggeredGranted = trgStateAfter.GrantedDegreeSteps.Contains("11:1")
                    && trgStateAfter.GrantedDegreeSteps.Contains("51:1")
                    && trgStateAfter.GrantedDegreeSteps.Contains("57:1")
                    && trgStateAfter.GrantedDegreeSteps.Contains("81:1")
                    && trgStateAfter.GrantedDegreeSteps.Contains("71:1");

                Check("23D (AC-03 & AC-08) Multi-branch HTTP triggers grant rewards & all 6 endpoints return non-null PNT",
                    altOk && gachaOk && potOk && foodOk && excOk && talkOk
                    && pickResp.ERR == 0 && btlResp.ERR == 0 && rcvApResp.ERR == 0
                    && allTriggeredGranted,
                    $"alt={altOk}(err={altResp.ERR}), gacha={gachaOk}, pot={potOk}(err={potResp.ERR}), food={foodOk}, exc={excOk}, talk={talkOk}, pick={pickResp.ERR}, btl={btlResp.ERR}, ap={rcvApResp.ERR}, steps={string.Join(",", trgStateAfter.GrantedDegreeSteps)}");

                // --- 23E (AC-04): Pitfalls #24/#33 1:1 Split & Full-Rucksack REASON=113 ---
                var trgPresents = trgStateAfter.Presents.ToList();
                var degPresents = trgPresents.Where(p => p.MSG.Contains("称号「")).ToList();
                var itemMailId = degPresents.First(p => p.ITEM is { Length: 1 }).ID;
                var badSplits = degPresents.Where(p => !IsValidPresentSplit(p, knownWealthDfs))
                    .Select(p => $"ttl={p.TTL}|epr={p.EPR}|icon={p.ICON}|itm={p.ITEM?.Length ?? -1}|wth={p.WTH?.Length ?? -1}|chr={p.CHR?.Length ?? -1}")
                    .ToList();
                var splitsOk = degPresents.Count > 0 && badSplits.Count == 0;
                var savedRck = (trgStateAfter.Inventory.RCK ?? []).ToList();
                MutateDbState(ctx, trgPid, s =>
                {
                    s.Inventory.RCK ??= [];
                    var rckCap = Math.Max(100, s.Inventory.INFO?.RCK?.SZ ?? 100);
                    while (s.Inventory.RCK.Count < rckCap)
                        s.Inventory.RCK.Add(MakeInvItem(++s.NextItemId, 10710001, 11, 50, 2));
                });
                var fullClaim = await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", sesTrg,
                    new PresentReceiveRequest { LIST = [new PresentIdRequest { ID = itemMailId }] });
                var rckFullOk = fullClaim.ERR == 0 && fullClaim.POP is null
                    && fullClaim.API!.PRD.Any(x => x.ID == itemMailId && x.REASON == 113)
                    && (fullClaim.PNT?.LIST?.Any(p => p.ID == itemMailId) ?? false);
                MutateDbState(ctx, trgPid, s => s.Inventory.RCK = savedRck);
                var realClaim = await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", sesTrg,
                    new PresentReceiveRequest { LIST = [new PresentIdRequest { ID = itemMailId }] });
                var claimedOk = realClaim.ERR == 0 && realClaim.API!.PRD.Count == 0 && realClaim.INV_ADD!.RCK!.Count >= 1;

                Check("23E (AC-04) Pitfalls #24/#33 1:1 split, JST dates, icons, RCK-full REASON=113 & claim OK",
                    splitsOk && rckFullOk && claimedOk,
                    $"degPresents={degPresents.Count}/{trgPresents.Count}, splits={splitsOk}, bad=[{string.Join(";", badSplits)}], full113={rckFullOk}, claimed={claimedOk}");

                // --- 23F (AC-05): Idempotency Across Repeat Calls & home/Enter (after Login Bonus already claimed) ---
                var homeEnterInit = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", sesTrg);
                var pntBeforeRepeat = homeEnterInit.PNT!.CNT;
                await PostAoAsync<MissionTitleResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Title", sesTrg);
                var homeEnter = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", sesTrg);
                var pntAfterRepeat = homeEnter.PNT!.CNT;
                var grantedBeforeRestart = LoadDbState(ctx, trgPid).GrantedDegreeSteps.Count;
                var catchAllMain = ctx.CatchAllCount;
                await app.StopAsync();
                await app.DisposeAsync();

                var (appR, ctxR, baseUrlR, _) = await StartTestServerAsync(dbPath, deleteExisting: false);
                try
                {
                    var afterRestartTitle = await PostAoAsync<MissionTitleResponse>(http, baseUrlR, "/aoserver/nat/api/com/mission/Title", sesTrg);
                    var grantedAfterRestart = LoadDbState(ctxR, trgPid).GrantedDegreeSteps.Count;
                    Check("23F (AC-05) 100% idempotency across Title, home/Enter & SQLite restart",
                        pntBeforeRepeat == pntAfterRepeat
                        && afterRestartTitle.PNT!.CNT == pntAfterRepeat
                        && grantedBeforeRestart == grantedAfterRestart
                        && catchAllMain == 0 && ctxR.CatchAllCount == 0,
                        $"before={pntBeforeRepeat}, home={pntAfterRepeat}, restart={afterRestartTitle.PNT?.CNT}, steps={grantedBeforeRestart}->{grantedAfterRestart}, catchAll={catchAllMain}/{ctxR.CatchAllCount}");
                }
                finally
                {
                    await appR.StopAsync();
                    await appR.DisposeAsync();
                }
            }
            catch
            {
                try { await app.StopAsync(); } catch { }
                try { await app.DisposeAsync(); } catch { }
                throw;
            }

            // --- 23G (AC-07): Legacy Save Migration (D2 = M-C Aggregated Catch-Up + Pre-Tutorial Skip) ---
            var migDb = Path.Combine(tempRoot, "s23_legacy_mc.db");
            long legPlayerId, preTutLegPlayerId;
            SessionData legSes;
            var (appSeed, ctxSeed, baseUrlSeed, _) = await StartTestServerAsync(migDb);
            try
            {
                legSes = await CreateSalonHeroAsync(http, baseUrlSeed, "s23-legacy-mc", "LegHero");
                legPlayerId = legSes.ID;
                MutateDbState(ctxSeed, legPlayerId, s =>
                {
                    s.AppliedMigrations.Remove("degree_rewards_init_v1");
                    s.GrantedDegreeSteps.Clear();
                    s.Presents.Clear();
                    s.ClearedQuestDfs.Add(ctxSeed.ConfigStore.Current.Global.TutorialCompleteQuestDf);
                    // Trigger 50010001 sum = 5 (CharaOwned 3..7) + 1 (57:5 win 40) + 1 (63:5 kill 50) + 1 (1:5 puni 40) = 8 -> chunks [5, 3]
                    foreach (var cid in new[] { 3, 4, 5, 6, 7 })
                    {
                        if ((s.Party.MMB ?? []).All(m => m.DF != cid))
                            s.Party.MMB!.Add(new PartyMemberData { DF = cid, LV = 1, GRD = 2, LVCAP = 20 });
                    }
                    s.Stats.BattleWinCount = 40;
                    s.Stats.TotalKillCount = 50;
                    s.Stats.KillsByEnemyKind[31] = 40;
                    s.Stats.TotalGatherCount = 50;
                });

                var preTutLegSes = await CreateSalonHeroAsync(http, baseUrlSeed, "s23-legacy-pretut", "PreLeg");
                preTutLegPlayerId = preTutLegSes.ID;
                MutateDbState(ctxSeed, preTutLegPlayerId, s =>
                {
                    s.AppliedMigrations.Remove("degree_rewards_init_v1");
                    s.GrantedDegreeSteps.Clear();
                    s.Presents.Clear();
                    s.Stats.TotalGatherCount = 5;
                });
            }
            finally
            {
                await appSeed.StopAsync();
                await appSeed.DisposeAsync();
            }

            // Load #1 on legacy DB (runs M-C migration when accessed via HTTP)
            var (appM1, ctxM1, baseUrlM1, _) = await StartTestServerAsync(migDb, deleteExisting: false);
            int load1MailCount, load1ClearedCount;
            long expectedSumEth = 0, expectedSumCole = 0;
            int expected50010001 = 0;
            bool mcChunksOk, mcDistinctWealthOk, preTutCleanOk, mcPostNew1to1Ok;
            try
            {
                // Access both accounts through API so post-load migration executes & saves to SQLite
                await PostAoAsync<MissionTitleResponse>(http, baseUrlM1, "/aoserver/nat/api/com/mission/Title", legSes);
                var preSesTmp = new SessionData { ID = (int)preTutLegPlayerId, CNT = 3, CV = 31503 };
                await PostAoAsync<MissionTitleResponse>(http, baseUrlM1, "/aoserver/nat/api/com/mission/Title", preSesTmp);

                var knownW = ctxM1.StateSvc.Master.GetWealthNameLookup().KnownWealthDfs;
                var s = LoadDbState(ctxM1, legPlayerId);
                load1MailCount = s.Presents.Count;
                load1ClearedCount = s.GrantedDegreeSteps.Count;
                var wMailGroups = s.Presents.Where(p => p.WTH is { Length: 1 }).GroupBy(p => p.WTH![0].DF).ToList();
                mcDistinctWealthOk = wMailGroups.All(g => g.Count() == 1) && s.Presents.All(p => IsValidPresentSplit(p, knownW));

                var pot5001Mails = s.Presents.Where(p => p.ITEM is { Length: 1 } it && it[0].DF == 50010001).Select(p => p.ITEM![0].CNT).OrderByDescending(x => x).ToList();
                expected50010001 = pot5001Mails.Sum();
                mcChunksOk = expected50010001 == 8 && pot5001Mails.SequenceEqual([5, 3]);

                foreach (var r in ctxM1.ConfigStore.Current.DegreeMissionRules)
                {
                    if (!s.GrantedDegreeSteps.Contains($"{r.DegreeDf}:{r.Step}")) continue;
                    foreach (var w in r.RewardWealth)
                    {
                        if (w.Df == 2) expectedSumEth += w.Amt;
                        if (w.Df == 1) expectedSumCole += w.Amt;
                    }
                }
                var mailEth = s.Presents.Where(p => p.WTH is { Length: 1 } w && w[0].DF == 2).Sum(p => (long)p.WTH![0].CNT);
                var mailCole = s.Presents.Where(p => p.WTH is { Length: 1 } w && w[0].DF == 1).Sum(p => (long)p.WTH![0].CNT);
                mcDistinctWealthOk &= mailEth == expectedSumEth && mailCole == expectedSumCole
                    && s.AppliedMigrations.Contains("degree_rewards_init_v1")
                    && s.Presents.All(p => p.MSG.Contains(load1ClearedCount.ToString()));

                var ps = LoadDbState(ctxM1, preTutLegPlayerId);
                preTutCleanOk = ps.AppliedMigrations.Contains("degree_rewards_init_v1") && ps.Presents.Count == 0 && ps.GrantedDegreeSteps.Count == 0;

                // Trigger 1 NEW milestone after M-C (Gather 50 -> 60 -> 52:2) -> must send 1:1 individual mail (NOT catch-up)
                MutateDbState(ctxM1, legPlayerId, st => st.Stats.TotalGatherCount = 60);
                await PostAoAsync<MissionTitleResponse>(http, baseUrlM1, "/aoserver/nat/api/com/mission/Title", legSes);
                var sAfterNew = LoadDbState(ctxM1, legPlayerId);
                var newMails = sAfterNew.Presents.Skip(load1MailCount).ToList();
                mcPostNew1to1Ok = newMails.Count == 2
                    && newMails.All(p => p.MSG.Contains("の達成報酬です。") && !p.MSG.Contains(load1ClearedCount.ToString()));
            }
            finally
            {
                await appM1.StopAsync();
                await appM1.DisposeAsync();
            }

            // Load #2 on same migrated DB — must add 0 extra mails
            var (appM2, ctxM2, baseUrlM2, _) = await StartTestServerAsync(migDb, deleteExisting: false);
            bool load2NoDupOk;
            try
            {
                await PostAoAsync<MissionTitleResponse>(http, baseUrlM2, "/aoserver/nat/api/com/mission/Title", legSes);
                var s2 = LoadDbState(ctxM2, legPlayerId);
                load2NoDupOk = s2.Presents.Count == load1MailCount + 2 && s2.GrantedDegreeSteps.Count == load1ClearedCount + 1;
            }
            finally
            {
                await appM2.StopAsync();
                await appM2.DisposeAsync();
            }

            Check("23G (AC-07) M-C Aggregated Catch-Up (1 mail/WealthDF, Item CNT<=5 chunks [5,3], pre-tut skip, load#2 no-dup, post-new 1:1)",
                mcDistinctWealthOk && mcChunksOk && preTutCleanOk && mcPostNew1to1Ok && load2NoDupOk,
                $"mails={load1MailCount}, cleared={load1ClearedCount}, 50010001={expected50010001}, chunksOk={mcChunksOk}, wOk={mcDistinctWealthOk}, preTut={preTutCleanOk}, new1to1={mcPostNew1to1Ok}, load2={load2NoDupOk}");

            // --- 23H (AC-09): EN Mode 0 CJK Leak (1:1 Single + M-C Catch-Up in CSV Mode; BIN check if compiled) ---
            var enDb = Path.Combine(tempRoot, "s23_en.db");
            var (appEnSeed, ctxEnSeed, baseUrlEnSeed) = await StartLangServerAsync(enDb, null, "en");
            long enSingleId, enCatchUpId;
            SessionData sesS, sesC;
            try
            {
                sesS = await CreateSalonHeroAsync(http, baseUrlEnSeed, "s23-en-single", "EnSingle");
                enSingleId = sesS.ID;
                MutateDbState(ctxEnSeed, enSingleId, s =>
                {
                    s.ClearedQuestDfs.Add(ctxEnSeed.ConfigStore.Current.Global.TutorialCompleteQuestDf);
                    s.Alchemy.LV = 5; // triggers 11:1 ("Fledgling Alchemist")
                });
                await PostAoAsync<MissionTitleResponse>(http, baseUrlEnSeed, "/aoserver/nat/api/com/mission/Title", sesS);

                sesC = await CreateSalonHeroAsync(http, baseUrlEnSeed, "s23-en-catchup", "EnCatch");
                enCatchUpId = sesC.ID;
                MutateDbState(ctxEnSeed, enCatchUpId, s =>
                {
                    s.AppliedMigrations.Remove("degree_rewards_init_v1");
                    s.GrantedDegreeSteps.Clear();
                    s.Presents.Clear();
                    s.ClearedQuestDfs.Add(ctxEnSeed.ConfigStore.Current.Global.TutorialCompleteQuestDf);
                    s.Stats.TotalGatherCount = 10;
                    s.Stats.BattleWinCount = 10;
                });
            }
            finally
            {
                await appEnSeed.StopAsync();
                await appEnSeed.DisposeAsync();
            }

            var (appEn, ctxEn, baseUrlEn) = await StartLangServerAsync(enDb, null, "en", deleteExisting: false);
            bool enSingleOk, enCatchUpOk, enBinOk = true;
            string enSingleSample = "", enCatchSample = "";
            try
            {
                await PostAoAsync<MissionTitleResponse>(http, baseUrlEn, "/aoserver/nat/api/com/mission/Title", sesC);
                var sSingle = LoadDbState(ctxEn, enSingleId);
                var sCatch = LoadDbState(ctxEn, enCatchUpId);
                var singleDegMail = sSingle.Presents.FirstOrDefault(p => p.MSG.Contains("Fledgling Alchemist", StringComparison.Ordinal));
                enSingleSample = singleDegMail?.MSG ?? (sSingle.Presents.FirstOrDefault()?.MSG ?? "");
                enCatchSample = sCatch.Presents.FirstOrDefault()?.MSG ?? "";
                enSingleOk = singleDegMail is not null
                    && sSingle.Presents.All(p => !ContainsCjk(p.TTL) && !ContainsCjk(p.MSG));
                enCatchUpOk = sCatch.Presents.Count > 0
                    && sCatch.Presents.All(p => !ContainsCjk(p.TTL) && !ContainsCjk(p.MSG))
                    && enCatchSample.Contains("Catch-up rewards for", StringComparison.Ordinal);

                var srcBin = Path.Combine(repoRoot, "localization", "compiled", "loc_table.bin");
                if (File.Exists(srcBin))
                {
                    var binOnlyLocDir = Path.Combine(tempRoot, "loc_bin_only");
                    Directory.CreateDirectory(Path.Combine(binOnlyLocDir, "compiled"));
                    File.Copy(srcBin, Path.Combine(binOnlyLocDir, "compiled", "loc_table.bin"), overwrite: true);
                    var binStore = new LocalizationStore(binOnlyLocDir, "en");
                    if (binStore.TryT("SRV_TTL_DEGREE_REWARD", out _))
                    {
                        enBinOk = binStore.SourceMode == "BIN"
                            && binStore.TryT("MST_degree_11_r43_NAME", out var degEn) && degEn == "Fledgling Alchemist"
                            && binStore.TryT("SRV_TTL_DEGREE_CATCHUP", out var cTtl) && !ContainsCjk(cTtl)
                            && binStore.TryT("SRV_MSG_DEGREE_CATCHUP_FMT", out var cMsg) && !ContainsCjk(cMsg);
                    }
                    else
                    {
                        Console.WriteLine("  [NOTE] loc_table.bin does not yet contain SRV_TTL_DEGREE_REWARD (dev-client recompile pending).");
                    }
                }
            }
            finally
            {
                await appEn.StopAsync();
                await appEn.DisposeAsync();
            }

            Check("23H (AC-09) EN Localization (CSV + BIN when compiled): 0 CJK leak & composite key 'Fledgling Alchemist'",
                enSingleOk && enCatchUpOk && enBinOk,
                $"single='{enSingleSample}', catch='{enCatchSample}', binOk={enBinOk}");

            // --- 23I (AC-10): Hot-Reload DegreeMissionRules.csv on Isolated Temp Config ---
            var tempCfg = Path.Combine(tempRoot, "cfg_reload");
            CopyConfigDir(repoCfgDir, tempCfg);
            var reloadDb = Path.Combine(tempRoot, "s23_reload.db");
            var (appHr, ctxHr, baseUrlHr, _) = await StartTestServerAsync(reloadDb, configDirOverride: tempCfg, autoReloadConfig: false);
            try
            {
                var sesHr = await CreateSalonHeroAsync(http, baseUrlHr, "s23-hr", "HrHero");
                var tempCsv = Path.Combine(tempCfg, "table", "DegreeMissionRules.csv");
                var lines = await File.ReadAllLinesAsync(tempCsv, new UTF8Encoding(true));
                var mutated = false;
                for (var i = 2; i < lines.Length; i++)
                {
                    if (lines[i].StartsWith(",51,2,", StringComparison.Ordinal))
                    {
                        lines[i] = lines[i].Replace("2=300|1=40", "2=9999|1=40");
                        mutated = true;
                        break;
                    }
                }
                await File.WriteAllLinesAsync(tempCsv, lines, new UTF8Encoding(true));
                ctxHr.ConfigStore.Reload();
                var hrTitle = await PostAoAsync<MissionTitleResponse>(http, baseUrlHr, "/aoserver/nat/api/com/mission/Title", sesHr);
                var step2 = hrTitle.API!.First(d => d.DF == 51).STPS.First(st => st.STP == 2);
                Check("23I (AC-10) CSV hot-reload reflects updated DegreeMissionRules reward immediately",
                    mutated && step2.RWD_WTH.Any(w => w.DF == 2 && w.CNT == 9999),
                    $"mutated={mutated}, wth={string.Join(",", step2.RWD_WTH.Select(w => $"{w.DF}:{w.CNT}"))}");
            }
            finally
            {
                await appHr.StopAsync();
                await appHr.DisposeAsync();
            }
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }
}
