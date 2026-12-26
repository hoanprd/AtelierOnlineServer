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
    private static void RunUnitInvariantsSuite()
    {
        Console.WriteLine("\n--- Suite 1: Starter State & MessagePack 0-Based Invariants ---");
        var testCfg = new GameConfigStore(GameConfigStore.ResolveConfigDir(null), autoReload: false).Current;

        foreach (var gen in new[] { 1, 2 })
        {
            var acc = new PlayerAccount(
                Id: 1,
                Code: "AO000001",
                Guid: $"unit-guid-{gen}",
                Name: gen == 1 ? "ヒーロー" : "アトリエ",
                Gender: gen,
                SessionId: 1001,
                SessionCount: 1);

            var party = StarterStateBuilder.BuildParty(acc, testCfg);
            var inv = StarterStateBuilder.BuildInventory(gen, testCfg);

            Check($"Starter Party GEN={gen} single hero", party.MMB is { Count: 1 } && party.MMB[0].DF == 1 && party.MMB[0].GEN == gen);
            Check($"Starter Party GEN={gen} ROLE non-null", party.MMB![0].ROLE is not null && party.MMB[0].ROLE!.ROLETYPE == 1);
            Check($"Starter Party GEN={gen} CD_V length 9", party.MMB[0].CD_V is { Length: 9 });
            Check($"Starter Party GEN={gen} Manual Item tray LIM=2 empty", party.ITM?.MANU?.LIM == 2 && party.ITM.MANU.LIST.Count == 0);

            var starterBody = inv.EQU?.FirstOrDefault(e => e.ID == 23);
            Check($"Starter Inventory GEN={gen} Rookie Body 30029999", starterBody is not null && starterBody.DF == 30029999 && starterBody.EC == 1);
        }

        // MessagePack round-trip sanity on complex response wrappers
        var home = new HomeEnterResponse
        {
            ERR = 0,
            SVR = new ServerInfoData { MODE = 0, TIME = "2026-12-12 00:00:00" },
            SES = new SessionData { ID = 1, CNT = 2, CV = 31503 },
            USER = new UserInfoData { ID = 1, CD = "AO123", NA = "Test", URL = "" },
            PTY = StarterStateBuilder.BuildParty(new PlayerAccount(1, "AO123", "g", "Test", 1, 1001, 1), testCfg),
            INV = StarterStateBuilder.BuildInventory(1, testCfg),
            API = new HomeEnterData { GB = new HomeGachaBadgeInfo { IS_UPDT = 0, GI = new() } }
        };
        var homeRt = MessagePackSerializer.Deserialize<HomeEnterResponse>(MessagePackSerializer.Serialize(home));
        Check("MsgPack RoundTrip HomeEnterResponse", homeRt.ERR == 0 && homeRt.USER?.URL == "" && homeRt.PTY?.MMB?[0].ROLE?.ROLETYPE == 1);

        var subResp = new SubEquipInfoResponse
        {
            ERR = 0,
            API = new SubEquipInfoData { SUB = [new SubEquipData { NO = 1, ID = 9 }] }
        };
        var subRt = MessagePackSerializer.Deserialize<SubEquipInfoResponse>(MessagePackSerializer.Serialize(subResp));
        Check("MsgPack RoundTrip SubEquipInfoResponse", subRt.API?.SUB.Length == 1 && subRt.API.SUB[0].ID == 9);

        var recResp = new ResponseData<PartyEquipRecommendData>
        {
            ERR = 0,
            API = new PartyEquipRecommendData
            {
                CH = new CharaDetailExactData
                {
                    DF = 1,
                    EQU = new EquipSlotData { WR = 22, BD = 23 },
                    SUB = [new SubEquipData { NO = 1, ID = 9 }],
                    CD_V = new int[9]
                }
            }
        };
        var recRt = MessagePackSerializer.Deserialize<ResponseData<PartyEquipRecommendData>>(MessagePackSerializer.Serialize(recResp));
        Check("MsgPack RoundTrip PartyEquipRecommendResponse", recRt.API?.CH.SUB.Count == 1 && recRt.API.CH.CD_V.Length == 9);
    }

}
