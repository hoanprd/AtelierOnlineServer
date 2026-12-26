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
    private static void RunAssetOverlayVersionTagRegressionTest()
    {
        Console.WriteLine("\n--- Suite 19: AoAssetStore EN Loc Manifest versionTag Regression ---");
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_ver_tag_{Guid.NewGuid():N}");
        try
        {
            var cacheDir = Path.Combine(tempRoot, "Caches");
            var customDir = Path.Combine(tempRoot, "CustomBundles");
            var locRoot = Path.Combine(tempRoot, "loc_bundles");
            var locEnDir = Path.Combine(locRoot, "en");
            Directory.CreateDirectory(cacheDir);
            Directory.CreateDirectory(customDir);
            Directory.CreateDirectory(locEnDir);

            var vlRelPath = "AssetVersion/version.dat";
            var headerJson = JsonSerializer.Serialize(new
            {
                list = new[]
                {
                    new { path = vlRelPath, lastupdate = "2/21/2022 3:35:36 PM" }
                }
            });
            var vlJson = JsonSerializer.Serialize(new
            {
                count = 1,
                lastupdate = "2/21/2022 3:35:36 PM",
                list = new[]
                {
                    new
                    {
                        download = false,
                        raw = false,
                        timing = 0,
                        path = "Master/Item/item",
                        hash = "11111111111111111111111111111111",
                        required = 1,
                        split_num = 0,
                        size = 100,
                        update = false
                    }
                }
            });
            File.WriteAllBytes(Path.Combine(cacheDir, AoFileCrypto.Md5Hex("assetHeader.dat")), AoFileCrypto.EncryptString(headerJson));
            File.WriteAllBytes(Path.Combine(cacheDir, AoFileCrypto.Md5Hex(vlRelPath)), AoFileCrypto.EncryptString(vlJson));

            File.WriteAllText(Path.Combine(customDir, "custom_manifest.json"), JsonSerializer.Serialize(new
            {
                versionTag = "20261223151630",
                count = 1,
                entries = new Dictionary<string, object>
                {
                    ["Master/Item/item"] = new { md5File = "aaa", contentHash = "bbb", size = 123, timing = 0, required = 1 }
                }
            }));
            File.WriteAllText(Path.Combine(locEnDir, "loc_manifest.json"), JsonSerializer.Serialize(new
            {
                versionTag = "20261226090000",
                count = 1,
                entries = new Dictionary<string, object>
                {
                    ["Master/Item/item"] = new { md5File = "ccc", contentHash = "ddd", size = 145, timing = 0, required = 1 }
                }
            }));

            var storeJp = new AoAssetStore(cacheDir, customDir, null, null, locRoot, "jp");
            var storeEn = new AoAssetStore(cacheDir, customDir, null, null, locRoot, "en");

            Check("19A AoAssetStore JP keeps custom_manifest.versionTag",
                storeJp.HeaderLastUpdate == "12/23/2026 3:16:30 PM",
                $"actual='{storeJp.HeaderLastUpdate}'");
            Check("19B AoAssetStore EN advances to newer loc_manifest.versionTag (+100s lang offset)",
                storeEn.HeaderLastUpdate == "12/26/2026 9:01:40 AM",
                $"actual='{storeEn.HeaderLastUpdate}'");
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private readonly record struct QuestAchieveResponseWrapper(ResponseDataCommon Resp);
}
