using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AOOfflineServer.Config;
using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Game;
using AOOfflineServer.Game.Services;
using AOOfflineServer.Protocol;
using Microsoft.Data.Sqlite;

namespace AOOfflineServer.SmokeTest;

internal static partial class Program
{
    private static Task RunGlobalInvariantAuditSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 25: Global Invariant Audit (CSV <-> MasterData <-> GmContracts <-> Launcher Scan) ---");

        var repoRoot = AoPathResolver.FindRepoRoot();
        var repoCfgDir = GameConfigStore.ResolveConfigDir(null);
        var jsonWeb = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        // --- 25A: DEBT-013 (B-A) GatherDropPool.csv Area 6 Grass Normal 10120001 (竹) ---
        var gatherPath = Path.Combine(repoCfgDir, "table", "GatherDropPool.csv");
        var gatherBytes = File.ReadAllBytes(gatherPath);
        var gatherBom = gatherBytes.Length >= 3 && gatherBytes[0] == 0xEF && gatherBytes[1] == 0xBB && gatherBytes[2] == 0xBF;
        var gatherCrlf = gatherBytes.Length > 0 && !Encoding.UTF8.GetString(gatherBytes).Replace("\r\n", string.Empty).Contains('\n');

        using var cfgStore = new GameConfigStore(repoCfgDir, autoReload: false);
        var snap = cfgStore.Current;
        var area6GrassNormal = snap.GatherDropPools
            .Where(r => r.AreaId == 6 && r.SpotKind == (int)AoSpotKind.Grass && r.PoolMode == AoGatherPoolMode.Normal)
            .ToList();
        var totalA6Weight = area6GrassNormal.Sum(r => r.Weight);
        var hasBamboo25 = area6GrassNormal.Any(r => r.ItemDf == 10120001 && r.Weight == 25);

        Check("25A (DEBT-013 B-A) GatherDropPool.csv BOM/CRLF & Area 6 Grass Normal includes 10120001 (竹) Weight=25 (sum=100)",
            gatherBom && gatherCrlf && area6GrassNormal.Count == 4 && hasBamboo25 && totalA6Weight == 100,
            $"bom={gatherBom}, crlf={gatherCrlf}, rows={area6GrassNormal.Count}, bamboo25={hasBamboo25}, weightSum={totalA6Weight}");

        // --- 25B: CSV <-> MasterData Cross-Table Invariants ---
        var tempDir = Path.Combine(Path.GetTempPath(), $"ao_s25_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var tempDb = Path.Combine(tempDir, "s25.db");
            using var db = new PlayerDatabase(tempDb);
            var loc = new LocalizationStore(Path.Combine(repoRoot, "localization"), "en");
            var masterDir = Path.GetFullPath(Path.Combine(repoRoot, "data", "master"));
            var spawnDir = Path.GetFullPath(Path.Combine(repoRoot, "data", "SpawnList"));
            var localCfg = Path.Combine(repoRoot, "src", "AOOfflineServer", "appsettings.Local.json");
            if (File.Exists(localCfg))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(localCfg, Encoding.UTF8));
                if (doc.RootElement.TryGetProperty("AOServer", out var ao))
                {
                    if (ao.TryGetProperty("MasterDataDir", out var md) && !string.IsNullOrWhiteSpace(md.GetString()))
                        masterDir = md.GetString()!;
                    if (ao.TryGetProperty("SpawnListDir", out var sd) && !string.IsNullOrWhiteSpace(sd.GetString()))
                        spawnDir = sd.GetString()!;
                }
            }
            var master = new MasterDataRepository(cfgStore, loc, masterDir);
            var store = new PlayerStateStore(db, cfgStore, loc, master, spawnDir);

            var itemsByDf = master.GetItemMasterLookup().ByDf;
            var charasByDf = master.GetCharaMasterLookup().CharasByDf;
            var wealthByDf = master.GetWealthMasterLookup();
            var questsByDf = master.GetMasterQuestCatalog().QuestsByDf;
            var maxEquipQty = Math.Max(snap.Global.DefaultQualityLimit, snap.Global.LimitFloodTargetQualityLimit);

            var errs = new List<string>();
            if (itemsByDf.Count == 0 || charasByDf.Count == 0 || wealthByDf.Count == 0 || questsByDf.Count == 0)
            {
                errs.Add($"MasterData incomplete: items={itemsByDf.Count}, charas={charasByDf.Count}, wealth={wealthByDf.Count}, quests={questsByDf.Count}");
            }

            // GachaPool.csv
            foreach (var p in snap.GachaPools)
            {
                if (p.Weight <= 0) errs.Add($"GachaPool {p.GachaDf}/{p.ItemDf} weight={p.Weight}");
                if (p.EntryKind == AoGachaEntryKind.Chara)
                {
                    if (p.ItemDf is 1 or 2 or 8 or 9) errs.Add($"GachaPool forbidden chara DF={p.ItemDf}");
                    if (!charasByDf.TryGetValue(p.ItemDf, out var cm) || !cm.IsGachaRecruitable)
                        errs.Add($"GachaPool non-recruitable chara DF={p.ItemDf}");
                }
                else
                {
                    if (!itemsByDf.TryGetValue(p.ItemDf, out var im))
                        errs.Add($"GachaPool unknown item DF={p.ItemDf}");
                    else
                    {
                        if (!PlayerStateStore.IsEquipCategory(im.Categ))
                            errs.Add($"GachaPool non-equip item DF={p.ItemDf} categ={im.Categ}");
                        if (p.Qty < 1 || p.Qty > maxEquipQty)
                            errs.Add($"GachaPool equip qty out of bounds {p.ItemDf}={p.Qty}");
                        if (p.TraitId != 0 && !master.IsValidTraitForItem(p.TraitId, im.Categ, im.Df))
                            errs.Add($"GachaPool invalid trait {p.TraitId} for {p.ItemDf}");
                    }
                }
            }

            // GachaBanner.csv
            foreach (var b in snap.GachaBanners)
            {
                if (string.IsNullOrWhiteSpace(b.DispOrder)) errs.Add($"GachaBanner {b.GachaDf} empty DispOrder");
                if (b.BannerImg.StartsWith("http", StringComparison.OrdinalIgnoreCase) && b.BannerImg.Contains('?'))
                    errs.Add($"GachaBanner {b.GachaDf} URL has query string");
                if (b.GuaranteedMinGrade is < 1 or > 5) errs.Add($"GachaBanner {b.GachaDf} bad minGrade={b.GuaranteedMinGrade}");
                if (AlchemyAndShopService.ResolveGachaSellOptions(b).Length == 0)
                    errs.Add($"GachaBanner {b.GachaDf} empty SellOptions");
            }

            // ShopCatalog.csv
            foreach (var sh in snap.ShopCatalog)
            {
                if (sh.CategNo is < 1 or > 12) errs.Add($"Shop {sh.ShopDf} bad categ={sh.CategNo}");
                if (!wealthByDf.ContainsKey((int)sh.PriceWealthDf)) errs.Add($"Shop {sh.ShopDf} bad priceWealth={sh.PriceWealthDf}");
                if (sh.RewardKind == AoShopRewardKind.Wealth)
                {
                    if (sh.ItemDf != 0) errs.Add($"Shop {sh.ShopDf} Wealth has ItemDf={sh.ItemDf}");
                    if (!wealthByDf.ContainsKey(sh.RewardWealthDf)) errs.Add($"Shop {sh.ShopDf} bad rewardWealth={sh.RewardWealthDf}");
                }
                else
                {
                    if (!itemsByDf.ContainsKey(sh.ItemDf)) errs.Add($"Shop {sh.ShopDf} bad item={sh.ItemDf}");
                    if (sh.RewardKind == AoShopRewardKind.Item && sh.RewardWealthDf != 0)
                        errs.Add($"Shop {sh.ShopDf} Item has RewardWealthDf={sh.RewardWealthDf}");
                }
                if (sh.Icon > 0 && !itemsByDf.ContainsKey(sh.Icon) && !wealthByDf.ContainsKey(sh.Icon))
                    errs.Add($"Shop {sh.ShopDf} bad icon={sh.Icon}");
                if (sh.LimitKind == AoShopLimitKind.None && sh.LimitNum != 0)
                    errs.Add($"Shop {sh.ShopDf} LimitKind=None but LimitNum={sh.LimitNum}");
                if (sh.LimitKind != AoShopLimitKind.None && sh.LimitNum < 1)
                    errs.Add($"Shop {sh.ShopDf} LimitKind={sh.LimitKind} but LimitNum={sh.LimitNum}");
            }

            // DungeonAnchorAlias.csv FloorQuestGate
            foreach (var a in snap.DungeonAnchorAliases.Where(x => x.Kind == AoDungeonAnchorKind.FloorQuestGate))
            {
                if (!questsByDf.ContainsKey(a.LogicalPos))
                    errs.Add($"FloorQuestGate unknown quest DF={a.LogicalPos}");
                if (a.FloorNo < 1)
                    errs.Add($"FloorQuestGate bad floor={a.FloorNo} for {a.LogicalPos}");
            }

            // QTYLM bounds check
            var eq100 = store.CreateInventoryItem(1, 20010002, 20, 100);
            var eq120 = store.CreateInventoryItem(2, 20010002, 20, 120);
            var mat120 = store.CreateInventoryItem(3, 10490001, 12, 120);
            if (eq100.QTYLM != 100 || eq120.QTYLM != maxEquipQty || mat120.QTY != 100 || mat120.QTYLM != 100)
                errs.Add($"QTYLM bounds mismatch: eq100={eq100.QTYLM}, eq120={eq120.QTYLM}, mat120={mat120.QTY}/{mat120.QTYLM}");

            Check("25B (DEBT-009) CSV <-> MasterData invariants (GachaPool/Banner, ShopCatalog, FloorQuestGate, QTYLM)",
                errs.Count == 0,
                errs.Count == 0 ? $"gacha={snap.GachaPools.Count}, shop={snap.ShopCatalog.Count}, fqg={snap.DungeonAnchorAliases.Count(x => x.Kind == AoDungeonAnchorKind.FloorQuestGate)}" : string.Join("; ", errs.Take(8)));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }

        // --- 25C: AOOfflineServer.Core.GmContracts JSON Round-Trip (camelCase Web defaults) ---
        var gachaSample = new GmGachaResponse
        {
            Ok = true,
            Banners =
            [
                new GmGachaBanner
                {
                    GachaDf = 20004,
                    DispOrder = "40",
                    SellOptions = [new GmGachaSellOption { SellId = 1, SellGrpId = 2, WealthDf = 1, WealthCnt = 300, LotCount = 1 }]
                }
            ],
            PoolsByGachaDf = new Dictionary<string, List<GmGachaPoolEntry>>
            {
                ["20004"] = [new GmGachaPoolEntry { GachaDf = 20004, ItemDf = 20090001, EntryKind = "Item", Weight = 10, Qty = 60, Grade = 3, Lv = 1 }]
            },
            AvailableBanners = [new GmGachaAvailableBanner { Name = "banner_gacha_event_tutorial", Source = "CustomBundles", Servable = true }]
        };
        var gachaJson = JsonSerializer.Serialize(gachaSample, jsonWeb);
        var gachaRt = JsonSerializer.Deserialize<GmGachaResponse>(gachaJson, jsonWeb);

        var acctSample = new GmAccountDetailResponse
        {
            Ok = true,
            Account = new GmAccountDetailHeader { Id = 1, Name = "Hero", Presence = "Online" },
            Summary = new GmAccountSummary { AlchemyLv = 5, RckMax = 100 },
            Characters = [new GmCharacterEntry { Df = 1, Equipped = new GmEquippedInfo { Wr = 10, Bd = 20, Ac = [99001, 99002] } }],
            Inventory = new GmInventorySnapshot { Cos = [new GmInventoryItem { Id = 1, Df = 30029999, Categ = 30 }] }
        };
        var acctJson = JsonSerializer.Serialize(acctSample, jsonWeb);
        var acctRt = JsonSerializer.Deserialize<GmAccountDetailResponse>(acctJson, jsonWeb);

        var evSample = new GmEventsResponse
        {
            Ok = true,
            AdventSeasons = [new GmAdventSeasonEntry { EventId = 1001, NameEn = "Season 1", NameJp = "シーズン1", EffectiveActive = true, BossLevels = [10, 20], BonusCharaDfs = [3] }]
        };
        var evRt = JsonSerializer.Deserialize<GmEventsResponse>(JsonSerializer.Serialize(evSample, jsonWeb), jsonWeb);

        var wdRt = JsonSerializer.Deserialize<GmMailWithdrawRequest>("{\"playerId\":null,\"presentId\":null,\"batchId\":\"gm_test\"}", jsonWeb);
        var advReq = new GmEventAdventRequest { EventId = 1001 };
        var evUpdReq = new GmEventUpdateRequest { EventId = 14, Enabled = true };
        var mailReq = new GmMailSendRequest { PlayerIds = [1, 2], Title = "Hi", ExpireDays = 30 };
        var mailJson = JsonSerializer.Serialize(mailReq, jsonWeb);
        var mailRt = JsonSerializer.Deserialize<GmMailSendRequest>(mailJson, jsonWeb);

        var ovRt = JsonSerializer.Deserialize<GmOverviewResponse>(JsonSerializer.Serialize(new GmOverviewResponse { Ok = true, LoadedTables = 49, GmIconsCount = 1736 }, jsonWeb), jsonWeb);
        var shopRt = JsonSerializer.Deserialize<GmShopResponse>(JsonSerializer.Serialize(new GmShopResponse { Ok = true, Categories = [new GmShopCategory { No = 1, NameEn = "Gear", NameJp = "装備" }] }, jsonWeb), jsonWeb);
        var bkpRt = JsonSerializer.Deserialize<GmBackupsResponse>(JsonSerializer.Serialize(new GmBackupsResponse { Ok = true, BackupDir = "config/backups", Backups = [new GmBackupEntry { FileName = "x.csv", TableName = "ShopCatalog", SizeBytes = 123 }] }, jsonWeb), jsonWeb);
        var simpleRt = JsonSerializer.Deserialize<GmSimpleActionResponse>(JsonSerializer.Serialize(new GmSimpleActionResponse { Ok = true, GachaDf = 20004, Warnings = ["w1"] }, jsonWeb), jsonWeb);

        var dtoOk = gachaJson.Contains("\"dispOrder\":\"40\"", StringComparison.Ordinal)
                    && gachaRt?.Banners[0].DispOrder == "40"
                    && gachaRt.Banners[0].SellOptions[0].WealthCnt == 300
                    && acctJson.Contains("\"ac\":[99001,99002]", StringComparison.Ordinal)
                    && (acctRt?.Characters[0].Equipped?.Ac.SequenceEqual([99001L, 99002L]) ?? false)
                    && evRt?.AdventSeasons[0].NameEn == "Season 1"
                    && evRt.AdventSeasons[0].NameJp == "シーズン1"
                    && wdRt is { PlayerId: null, PresentId: null, BatchId: "gm_test" }
                    && advReq.PersistCsv
                    && evUpdReq.PersistCsv
                    && mailJson.Contains("\"expireDays\":30", StringComparison.Ordinal)
                    && (mailRt?.PlayerIds.SequenceEqual([1L, 2L]) ?? false)
                    && ovRt is { Ok: true, LoadedTables: 49, GmIconsCount: 1736 }
                    && shopRt?.Categories[0].NameEn == "Gear"
                    && bkpRt?.Backups[0].SizeBytes == 123
                    && simpleRt is { Ok: true, GachaDf: 20004 } && simpleRt.Warnings is { Count: 1 };

        Check("25C (DEBT-004/009) Core.GmContracts camelCase JSON round-trip (DispOrder, Equipped.Ac, nullables, bilingual Advent, defaults)",
            dtoOk,
            $"dtoOk={dtoOk}");

        // --- 25D: Static Launcher Source Scan (0 CreateGraphics, report TableLayoutPanel without RowStyles) ---
        var launcherDir = Path.Combine(repoRoot, "src", "AOOfflineServer.Launcher");
        var createGraphicsHits = new List<string>();
        var tlpWarnings = 0;
        var rowStyleRegex = new Regex(@"\bRowStyles\b", RegexOptions.CultureInvariant);

        foreach (var file in Directory.EnumerateFiles(launcherDir, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var trimmed = lines[i].Trim();
                if (trimmed.StartsWith("//", StringComparison.Ordinal)) continue;
                if (trimmed.Contains("CreateGraphics(", StringComparison.Ordinal))
                {
                    createGraphicsHits.Add($"{Path.GetRelativePath(repoRoot, file)}:{i + 1}");
                }
                if (trimmed.Contains("new TableLayoutPanel", StringComparison.Ordinal))
                {
                    var end = Math.Min(lines.Length, i + 40);
                    var hasRowStyles = false;
                    for (var j = i; j < end; j++)
                    {
                        if (rowStyleRegex.IsMatch(lines[j]))
                        {
                            hasRowStyles = true;
                            break;
                        }
                    }
                    if (!hasRowStyles) tlpWarnings++;
                }
            }
        }
        if (tlpWarnings > 0)
        {
            Console.WriteLine($"  [WARN] Launcher scan: {tlpWarnings} TableLayoutPanel constructor(s) lack RowStyles within next 40 lines.");
        }

        Check("25D (DEBT-009) Launcher static scan: 0 CreateGraphics() calls",
            createGraphicsHits.Count == 0,
            createGraphicsHits.Count == 0 ? $"tlpWarnings={tlpWarnings}" : string.Join(", ", createGraphicsHits));

        return Task.CompletedTask;
    }
}
