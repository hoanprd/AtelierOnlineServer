using System.Reflection;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Endpoints;
using AOOfflineServer.Game;
using AOOfflineServer.Protocol;
using Microsoft.Data.Sqlite;

namespace AOOfflineServer.SmokeTest;

internal static partial class Program
{
    private static async Task RunDungeonQuestAreaFloorGateAuditSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 24: PartsProcedural Dungeon QuestArea Omission & Per-Quest FloorQuestGate (Sheet No.11) ---");

        var repoRoot = AoPathResolver.FindRepoRoot();
        var repoCfgDir = GameConfigStore.ResolveConfigDir(null);
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_dun_qa_s24_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var tempDb = Path.Combine(tempRoot, "s24.db");

        static PlayerGameState LoadDbState(AoEndpointContext ctx, long pid)
        {
            var json = ctx.Db.GetStateJson(pid);
            return string.IsNullOrWhiteSpace(json)
                ? new PlayerGameState()
                : (JsonSerializer.Deserialize<PlayerGameState>(json) ?? new PlayerGameState());
        }

        static void MutateDbState(AoEndpointContext ctx, long pid, Action<PlayerGameState> mutate)
        {
            var s = LoadDbState(ctx, pid);
            mutate(s);
            ctx.Db.SaveStateJson(pid, JsonSerializer.Serialize(s));
            ctx.StateSvc.EvictPlayerState(pid);
        }

        static bool HasGimmickPosEntry(PlayerStateStore store, long pid, int did, int flr, int targetPos)
        {
            var prop = typeof(PlayerStateStore).GetProperty("DungeonGimmickPos", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
            var dict = (System.Collections.IDictionary)prop.GetValue(store)!;
            foreach (System.Collections.DictionaryEntry de in dict)
            {
                var key = ((long PlayerId, int DungeonId, int FloorNo, int GimmickNo))de.Key;
                var val = (int)de.Value!;
                if (key.PlayerId == pid && key.DungeonId == did && key.FloorNo == flr && val == targetPos)
                    return true;
            }
            return false;
        }

        static bool HasCachedQaAnchor(PlayerStateStore store, long pid, int did, int flr, int targetPos)
        {
            var prop = typeof(PlayerStateStore).GetProperty("DungeonFloorQuestAreaAnchors", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
            var dict = (System.Collections.IDictionary)prop.GetValue(store)!;
            var lookupKey = (pid, did, flr);
            if (!dict.Contains(lookupKey)) return false;
            var list = (List<(int Pos, int Cnt)>)dict[lookupKey]!;
            return list.Any(x => x.Pos == targetPos && x.Cnt >= 1);
        }

        static bool IsCachedFloorGimEmpty(PlayerStateStore store, long pid, int did, int flr)
        {
            var prop = typeof(PlayerStateStore).GetProperty("DungeonFloorCache", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
            var dict = (System.Collections.IDictionary)prop.GetValue(store)!;
            var lookupKey = (pid, did, flr);
            if (!dict.Contains(lookupKey)) return false;
            var payload = (FieldDataPayload)dict[lookupKey]!;
            return payload.GIM is { Length: 0 };
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, configDirOverride: repoCfgDir);
        try
        {
            var mCat = ctx.StateSvc.Master.GetMasterQuestCatalog();
            var cr = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/title/user/Create",
                new SessionData { ID = 0, CNT = 1, CV = 31503 },
                new CreateUserRequest { GUID = "s24-floor-qa-guid", PLAT = 2, CV = 31503 });
            var pid = cr.API!.USER.ID;
            var ses = new SessionData { ID = (int)pid, CNT = 2, CV = 31503 };
            await PostAoAsync<SalonChooseResponse>(
                http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest
                {
                    DF = 1,
                    MAKE = new AppearanceInfoData { NAME = "DunQaHero", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                });
            foreach (var df in Ch1TutorialDfs)
            {
                await PostAoAsync<TutorialFinishResponse>(http, baseUrl, "/aoserver/nat/api/com/tuto/Finish", ses, new TutorialFinishRequest { DF = df });
            }

            // Collect all quest IDs required to unlock all 8 PartsProcedural dungeons and floors up to 50F
            var unlockQuestDfs = new HashSet<int> { 800014006 };
            foreach (var dCfg in ctx.ConfigStore.Current.Dungeons.Values)
            {
                if (dCfg.UnlockQuestDf > 0) unlockQuestDfs.Add(dCfg.UnlockQuestDf);
            }
            foreach (var rule in ctx.ConfigStore.Current.DungeonFloorRules)
            {
                if (rule.UnlockQuestDf > 0) unlockQuestDfs.Add(rule.UnlockQuestDf);
            }
            foreach (var mq in mCat.AllQuests)
            {
                if (mq.Categ == (int)AoQuestCategory.Main && mq.Chapter <= 52)
                    unlockQuestDfs.Add(mq.Df);
            }

            void SetSingleOrderingQuest(Action<PlayerGameState>? extraMutate, params int[] qdfs)
            {
                MutateDbState(ctx, pid, st =>
                {
                    st.ClearedQuestDfs.Clear();
                    foreach (var q in unlockQuestDfs) st.ClearedQuestDfs.Add(q);
                    st.UnlockedFlags[57] = 1;
                    st.UnlockedFlags[59] = 1;
                    st.Areas ??= new UnlockAreaListData();
                    st.Areas.LIST = new[] { 1, 2, 3, 5, 6, 7, 10, 99, 101, 102, 106, 107 }
                        .Select(id => new UnlockAreaInfoData { DF = id }).ToArray();
                    st.Quests.Clear();
                    foreach (var qdf in qdfs)
                    {
                        st.ClearedQuestDfs.Remove(qdf);
                        var mq = mCat.QuestsByDf[qdf];
                        var qd = MasterQuestCatalog.BuildQuestDetail(mq, (int)AoQuestState.Ordering, (int)AoQuestStep.TryTarget);
                        st.Quests.Add(qd);
                    }
                    extraMutate?.Invoke(st);
                });
            }

            async Task<DungeonFieldDataResponse> CreateAndEnterAsync(int did, int floorNo, params int[] gimPositions)
            {
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = did,
                        NO = floorNo,
                        PI = new DungeonPosInfoData
                        {
                            GIM = gimPositions.Select(p => new DungeonPosCountData { POS = p, CNT = 1 }).ToArray()
                        }
                    });
                return await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses,
                    new DungeonFloorRequest { DF = did, NO = floorNo });
            }

            // --- Verify CSV Integrity (AC-08): BOM, 47 data rows (23 old + 24 new), 0 duplicates ---
            var aliasCsvPath = Path.Combine(repoCfgDir, "table", "DungeonAnchorAlias.csv");
            var aliasBytes = File.ReadAllBytes(aliasCsvPath);
            var csvHasBom = aliasBytes.Length >= 3 && aliasBytes[0] == 0xEF && aliasBytes[1] == 0xBB && aliasBytes[2] == 0xBF;
            var csvLines = File.ReadAllLines(aliasCsvPath, new UTF8Encoding(true))
                .Skip(2)
                .Where(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("//") && !l.StartsWith('#'))
                .ToList();
            var aliases = ctx.ConfigStore.Current.DungeonAnchorAliases;
            var uniqueAliasKeys = aliases.Select(a => (a.DungeonId, a.LogicalPos, a.PrefabAnchorPos, a.Kind, a.FloorNo)).ToHashSet();
            var fqgCount = aliases.Count(a => a.Kind == AoDungeonAnchorKind.FloorQuestGate);
            var csvOk = csvHasBom && csvLines.Count == 47 && aliases.Count == 47 && uniqueAliasKeys.Count == 47 && fqgCount == 27;

            // --- 24A (AC-01 & AC-02): Ward of Brambles 20001 1F early-trigger & 5F ghost-prompt ---
            SetSingleOrderingQuest(null, 100010001);
            MutateDbState(ctx, pid, st =>
            {
                // Make 100010002 Orderable so CompleteQuestLocked(100010001) auto-starts it on 1F Enter
                var mq2 = mCat.QuestsByDf[100010002];
                st.ClearedQuestDfs.Remove(100010002);
                st.Quests.Add(MasterQuestCatalog.BuildQuestDetail(mq2, (int)AoQuestState.Orderable, (int)AoQuestStep.BeforeOrder));
            });
            var f1Resp = await CreateAndEnterAsync(20001, 1, 4001);
            var f1Omitted = f1Resp.API?.DGN?.GIM?.All(g => g.POS != 4001) == true;
            var f1NoMap = !HasGimmickPosEntry(ctx.StateSvc.Store, pid, 20001, 1, 4001);
            var f1StateAfterEnter = LoadDbState(ctx, pid);
            var q100010002AutoStarted = f1StateAfterEnter.Quests.Any(q => q.DF == 100010002 && q.STT == (int)AoQuestState.Ordering);
            // Direct wrong-floor ActivateDungeonGimmick(GI=4001) on 1F must NOT advance 100010002.ARA.NOW
            await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses,
                new GimmickActivateRequest { GI = 4001 });
            var q2AfterWrongAct = LoadDbState(ctx, pid).Quests.First(q => q.DF == 100010002);
            var wrongFloorBlocked = (q2AfterWrongAct.ARA?.FirstOrDefault()?.NOW ?? -1) == 0 && q2AfterWrongAct.CLR == 0;

            // 5F Branch A: quest2/Achieve + floor/Reload omits 4001
            SetSingleOrderingQuest(null, 100010002);
            var f5RespA = await CreateAndEnterAsync(20001, 5, 4001);
            var f5ActiveA = f5RespA.API?.DGN?.GIM?.FirstOrDefault(g => g.POS == 4001) is { DF: 4001, STA: 0, KILL: 0 };
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/quest2/Achieve", ses,
                new QuestAchieveRequest { DF = 100010002 });
            var f5ReloadAfterAch = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Reload", ses,
                new DungeonFloorRequest { DF = 20001, NO = 5 });
            var f5ReloadOmittedA = f5ReloadAfterAch.API?.DGN?.GIM?.All(g => g.POS != 4001) == true
                && !HasGimmickPosEntry(ctx.StateSvc.Store, pid, 20001, 5, 4001);

            // 5F Branch B: gimmick/Activate immediately removes 4001 from cached floorPayload.GIM & DungeonGimmickPos
            SetSingleOrderingQuest(st =>
            {
                st.ClearedQuestDfs.Remove(100010003);
                st.Quests.Add(MasterQuestCatalog.BuildQuestDetail(mCat.QuestsByDf[100010003], (int)AoQuestState.Orderable, (int)AoQuestStep.BeforeOrder));
            }, 100010002);
            var f5RespB = await CreateAndEnterAsync(20001, 5, 4001);
            var f5QaNo = f5RespB.API?.DGN?.GIM?.FirstOrDefault(g => g.POS == 4001)?.NO ?? 0;
            var act5 = await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses,
                new GimmickActivateRequest { GI = f5QaNo });
            var q2DoneB = act5.QST?.LIST.Any(q => q.DF == 100010002 && q.CLR == 1) == true;
            var f5ReloadAfterAct = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Reload", ses,
                new DungeonFloorRequest { DF = 20001, NO = 5 });
            var f5ActOmittedB = f5ReloadAfterAct.API?.DGN?.GIM?.All(g => g.POS != 4001) == true
                && !HasGimmickPosEntry(ctx.StateSvc.Store, pid, 20001, 5, 4001);

            Check("24A (AC-01/02) 20001 1F omits 4001 & blocks wrong-floor Activate; 5F active then omitted after Achieve/Activate",
                csvOk && f1Omitted && f1NoMap && q100010002AutoStarted && wrongFloorBlocked
                && f5ActiveA && f5ReloadOmittedA && f5QaNo > 0 && q2DoneB && f5ActOmittedB,
                $"csv={csvOk}(rows={aliases.Count},fqg={fqgCount}), f1Omit={f1Omitted}, f1NoMap={f1NoMap}, autoStart={q100010002AutoStarted}, blk={wrongFloorBlocked}, f5A={f5ActiveA}/{f5ReloadOmittedA}, f5B={q2DoneB}/{f5ActOmittedB}");

            // --- 24B (AC-03): Dynamic same-floor DUN -> ARA injection on 10002 1F starting from empty GIM=[] ---
            SetSingleOrderingQuest(st =>
            {
                st.ClearedQuestDfs.Remove(800014007);
                st.Quests.Add(MasterQuestCatalog.BuildQuestDetail(mCat.QuestsByDf[800014007], (int)AoQuestState.Orderable, (int)AoQuestStep.BeforeOrder));
            }, 800014006);
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest
                {
                    DF = 10002,
                    NO = 1,
                    PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 800014000, CNT = 1 }] }
                });
            var cachedAnchorOk = HasCachedQaAnchor(ctx.StateSvc.Store, pid, 10002, 1, 800014000);
            var emptyAtCreate = IsCachedFloorGimEmpty(ctx.StateSvc.Store, pid, 10002, 1);
            var d10002Enter1 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses,
                new DungeonFloorRequest { DF = 10002, NO = 1 });
            var q14006Done = d10002Enter1.QST?.LIST.Any(q => q.DF == 800014006 && q.CLR == 1) == true;
            // Start 800014007 if event chain left it Orderable (non-Main CATEG=6), then Reload 1F -> must inject into empty GIM=[]!
            var st14007 = LoadDbState(ctx, pid).Quests.FirstOrDefault(q => q.DF == 800014007);
            if (st14007 is { STT: (int)AoQuestState.Orderable })
            {
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/quest2/Start", ses,
                    new QuestStartRequest { DF = 800014007 });
            }
            var d10002ReloadOn = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Reload", ses,
                new DungeonFloorRequest { DF = 10002, NO = 1 });
            var injectedOk = d10002ReloadOn.API?.DGN?.GIM?.Length == 1
                && d10002ReloadOn.API.DGN.GIM[0] is { POS: 800014000, DF: 800014000, STA: 0, KILL: 0 }
                && HasGimmickPosEntry(ctx.StateSvc.Store, pid, 10002, 1, 800014000);
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/quest2/Achieve", ses,
                new QuestAchieveRequest { DF = 800014007 });
            var d10002ReloadOff = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Reload", ses,
                new DungeonFloorRequest { DF = 10002, NO = 1 });
            var removedAfterDone = d10002ReloadOff.API?.DGN?.GIM?.Length == 0
                && !HasGimmickPosEntry(ctx.StateSvc.Store, pid, 10002, 1, 800014000);

            Check("24B (AC-03) 10002 1F caches QA on empty GIM=[], dynamically injects 800014000 & removes after Achieve",
                cachedAnchorOk && emptyAtCreate && q14006Done && injectedOk && removedAfterDone,
                $"cached={cachedAnchorOk}, emptyPre={emptyAtCreate}, q006={q14006Done}, injected={injectedOk}, removed={removedAfterDone}");

            // --- 24C (AC-04): Multi-Quest Shared (DungeonId, PrefabPos, FloorNo) ---
            var cFails = new List<string>();
            foreach (var qdf in new[] { 100004004, 100047004, 100044003 })
            {
                SetSingleOrderingQuest(null, qdf);
                var on5 = await CreateAndEnterAsync(10001, 5, 4001);
                var off15 = await CreateAndEnterAsync(10001, 15, 4001);
                if (on5.API?.DGN?.GIM?.FirstOrDefault(g => g.POS == 4001) is not { STA: 0, KILL: 0 })
                    cFails.Add($"10001:{qdf}@5F=OFF");
                if (off15.API?.DGN?.GIM?.Any(g => g.POS == 4001) == true)
                    cFails.Add($"10001:{qdf}@15F=ON");
            }
            foreach (var ev in new[] { 14, 31, 59, 69 })
            {
                foreach (var (sub, goodF) in new[] { (7, 1), (9, 3), (12, 5) })
                {
                    var qdf = 800000000 + ev * 1000 + sub;
                    SetSingleOrderingQuest(null, qdf);
                    foreach (var testF in new[] { 1, 2, 3, 4, 5 })
                    {
                        var r = await CreateAndEnterAsync(10002, testF, 800014000);
                        var has = r.API?.DGN?.GIM?.Any(g => g.POS == 800014000) == true;
                        var expect = testF == goodF;
                        if (has != expect) cFails.Add($"10002:{qdf}@{testF}F(got={has},exp={expect})");
                    }
                }
            }
            Check("24C (AC-04) Multi-quest shared anchors (10001 5F 4001 x3 & 10002 EV=14/31/59/69 1F/3F/5F)",
                cFails.Count == 0,
                $"fails={string.Join(",", cFails)}");

            // --- 24D (AC-05 & AC-06): 100001 Hardcode Removal + Mixed Gated/Ungated (F-A) ---
            var dFails = new List<string>();
            var matrixD = new (int Qdf, int Did, int Pos, int[] OnFloors, int[] OffFloors)[]
            {
                (100005005, 100001, 4001, [5], [30]),
                (800022019, 100001, 4001, [30], [5]),
                (100031002, 100001, 4002, [30], [5, 10, 20, 50]),
                (100045003, 20001, 100028003, [30], [10, 20, 35]),
                (100045005, 20001, 100028003, [35], [10, 20, 30]),
                (100028003, 20001, 100028003, [10, 20, 30, 35], []),
                (100027004, 50001, 100027004, [10, 20, 30, 35, 40], []),
            };
            foreach (var tc in matrixD)
            {
                SetSingleOrderingQuest(null, tc.Qdf);
                foreach (var flr in tc.OnFloors)
                {
                    var r = await CreateAndEnterAsync(tc.Did, flr, tc.Pos);
                    if (r.API?.DGN?.GIM?.FirstOrDefault(g => g.POS == tc.Pos) is not { STA: 0, KILL: 0 })
                        dFails.Add($"ON:{tc.Qdf}@{tc.Did}/{flr}F");
                }
                foreach (var flr in tc.OffFloors)
                {
                    var r = await CreateAndEnterAsync(tc.Did, flr, tc.Pos);
                    if (r.API?.DGN?.GIM?.Any(g => g.POS == tc.Pos) == true)
                        dFails.Add($"OFF:{tc.Qdf}@{tc.Did}/{flr}F");
                }
            }
            // Redundant Flow 3 anchor 100028003 inside 100001 (ReturnArea=10 != 2) must always be omitted even while 100028003 is Ordering
            SetSingleOrderingQuest(null, 100028003);
            var rRedun = await CreateAndEnterAsync(100001, 1, 100028003);
            if (rRedun.API?.DGN?.GIM?.Any(g => g.POS == 100028003) == true)
                dFails.Add("REDUN:100001/1F/100028003=ON");

            Check("24D (AC-05/06) 100001 hardcode removed (800022019@30F), 100031002@30F, F-A ungated 100028003/100027004 & 100045003/005",
                dFails.Count == 0,
                $"fails={string.Join(",", dFails)}");

            // --- 24E (AC-07): Sibling Gates (50001/60002/70002), 8020001 Ghost Omission & Breakable Gimmick Safety ---
            var eFails = new List<string>();
            var matrixE = new (int Qdf, int Did, int Pos, int[] OnFloors, int[] OffFloors)[]
            {
                (100020002, 50001, 607001, [1], [5]),
                (100020004, 50001, 607002, [5], [1]),
                (100034002, 60002, 100034002, [1], [10]),
                (100034004, 60002, 100034004, [10], [1]),
                (100042002, 70002, 100034002, [10], [1]),
                (200040003, 70002, 100034004, [1], [10]),
                (100048002, 70002, 100034002, [1, 10], []),
            };
            foreach (var tc in matrixE)
            {
                SetSingleOrderingQuest(null, tc.Qdf);
                foreach (var flr in tc.OnFloors)
                {
                    var r = await CreateAndEnterAsync(tc.Did, flr, tc.Pos);
                    if (r.API?.DGN?.GIM?.FirstOrDefault(g => g.POS == tc.Pos) is not { STA: 0, KILL: 0 })
                        eFails.Add($"ON:{tc.Qdf}@{tc.Did}/{flr}F");
                }
                foreach (var flr in tc.OffFloors)
                {
                    var r = await CreateAndEnterAsync(tc.Did, flr, tc.Pos);
                    if (r.API?.DGN?.GIM?.Any(g => g.POS == tc.Pos) == true)
                        eFails.Add($"OFF:{tc.Qdf}@{tc.Did}/{flr}F");
                }
            }

            // 8020001 5F omits all 3 redundant anchors (4001, 100027004, 100028003)
            SetSingleOrderingQuest(null);
            var r802 = await CreateAndEnterAsync(8020001, 5, 4001, 100027004, 100028003);
            if ((r802.API?.DGN?.GIM?.Length ?? -1) != 0)
                eFails.Add($"8020001/5F_GIM={r802.API?.DGN?.GIM?.Length}");

            // Breakable gimmick (POS=3001 < 4000) keeps DF=1, STA=0 -> 1 after Activate, never deleted by Reload
            var rBrk = await CreateAndEnterAsync(20001, 1, 3001, 4001);
            var brkSpot = rBrk.API?.DGN?.GIM?.FirstOrDefault(g => g.POS == 3001);
            if (brkSpot is not { DF: 1, STA: 0, KILL: 0 }) eFails.Add($"BRK_PRE:{brkSpot?.DF}/{brkSpot?.STA}");
            if (rBrk.API?.DGN?.GIM?.Any(g => g.POS == 4001) == true) eFails.Add("BRK_MIX_4001=ON");
            if (brkSpot is not null)
            {
                await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses,
                    new GimmickActivateRequest { GI = brkSpot.NO });
                var rBrkReload = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Reload", ses,
                    new DungeonFloorRequest { DF = 20001, NO = 1 });
                var brkAfter = rBrkReload.API?.DGN?.GIM?.FirstOrDefault(g => g.POS == 3001);
                if (brkAfter is not { DF: 1, STA: 1, KILL: 1 }) eFails.Add($"BRK_POST:{brkAfter?.DF}/{brkAfter?.STA}/{brkAfter?.KILL}");
            }

            Check("24E (AC-07) Sibling gates (50001/60002/70002 incl. ungated 100048002), 8020001 omits 3 ghosts, breakable POS=3001 preserved & CatchAll=0",
                eFails.Count == 0 && ctx.CatchAllCount == 0,
                $"fails={string.Join(",", eFails)}, catchAll={ctx.CatchAllCount}");
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }
}
