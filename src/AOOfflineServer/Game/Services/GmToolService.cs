using System.Globalization;
using System.Text.Json;
using AOOfflineServer.Assets;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed record GmMailAttachmentRequest(string Kind, int Df, int Cnt = 1, int Qty = 50, int Trt = 0);

public sealed record GmMailSendRequest(
    string? TargetMode,
    long[]? PlayerIds,
    string? Title,
    string? Message,
    int? ExpireDays,
    List<GmMailAttachmentRequest>? Attachments);

public sealed record GmMailWithdrawRequest(long? PlayerId = null, long? PresentId = null, string? BatchId = null);

public sealed record GmEventUpdateRequest(
    int EventId,
    bool Enabled,
    string? StartJst = null,
    string? EndJst = null,
    int? Priority = null,
    bool? ShowHomeBanner = null,
    bool? ShowGateMapBanner = null,
    string? BannerFile = null,
    bool PersistCsv = true);

public sealed record GmAdventUpdateRequest(int EventId, bool PersistCsv = true);

public sealed record GmShopSaveRequest(
    bool IsNew,
    int ShopDf,
    int CategNo,
    int ItemDf,
    int Icon,
    string? Name,
    string? Kana,
    string? Desc,
    int Count,
    int Qty,
    int QtExp,
    int PriceWealthDf,
    int PriceAmount,
    string? RewardKind,
    int RewardWealthDf,
    int RewardWealthCnt,
    string? LimitKind,
    int LimitNum,
    bool Enabled,
    int RequiredEventId);

public sealed record GmShopDeleteRequest(int ShopDf);

public sealed record GmGachaSellOptionDto(int SellId, int SellGrpId, int WealthDf, int WealthCnt, int LotCount);

public sealed record GmGachaBannerSaveRequest(
    bool IsNew,
    int CategoryNo,
    string? CategoryName,
    int GachaDf,
    int Categ,
    int Icon,
    string? Img,
    string? Name,
    string? Desc,
    string? BannerImg,
    int PriceWealthDf,
    int Price1,
    int Price10,
    int PriceP,
    int SellId,
    int SellGrpId,
    int LotCount,
    string? DispOrder,
    List<GmGachaSellOptionDto>? SellOptions,
    bool TutorialOnly,
    bool Enabled,
    int GuaranteedMinGrade);

public sealed record GmGachaBannerDeleteRequest(int GachaDf, bool DeletePool = false);

public sealed record GmGachaPoolEntryDto(
    int ItemDf,
    int Weight,
    int Qty,
    int QtExp,
    int Grade,
    int Lv,
    int TraitId,
    bool IsPickup,
    string? EntryKind);

public sealed record GmGachaPoolSaveRequest(int GachaDf, List<GmGachaPoolEntryDto>? Entries);

public sealed record GmBackupRestoreRequest(string? FileName);

/// <summary>
/// Domain orchestration service backing all 22 loopback-only /admin/gm/* routes.
/// Strictly enforces D3=P1 (read-only Account Inspector + Present Box mail only),
/// OG pitfalls #24/#33/#42, TRT validation against skill.json, Tutorial Banner 10000 protection,
/// Presence Purity, and atomic CSV mutations with 20-backup rotation &amp; auto-rollback.
/// </summary>
public sealed class GmToolService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly HashSet<int> ValidShopCategories = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];

    private readonly PlayerDatabase _db;
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly ILocalizationProvider _loc;
    private readonly AoAssetStore _assets;
    private readonly EventService _event;
    private readonly AlchemyAndShopService _shop;
    private readonly GmPresenceService _presence;
    private readonly GmIconPackService _icons;
    private readonly CsvBackupService _backups;
    private readonly int _clientVersion;

    public GmToolService(
        PlayerDatabase db,
        PlayerStateStore store,
        IMasterDataRepository master,
        ILocalizationProvider loc,
        AoAssetStore assets,
        EventService @event,
        AlchemyAndShopService shop,
        GmPresenceService presence,
        GmIconPackService icons,
        CsvBackupService backups,
        int clientVersion)
    {
        _db = db;
        _store = store;
        _master = master;
        _loc = loc;
        _assets = assets;
        _event = @event;
        _shop = shop;
        _presence = presence;
        _icons = icons;
        _backups = backups;
        _clientVersion = clientVersion;
    }

    public object GetOverview(string listenUrl, int catchAllCount)
    {
        var accounts = _db.ListAccounts();
        var (online, idle) = _presence.CountPresence(accounts);
        var activeEvents = _event.GetActiveEvents();

        return new
        {
            ok = true,
            serverTimeJst = GmPresenceService.ToJstString(DateTime.UtcNow),
            uptimeSeconds = _presence.GetUptimeSeconds(),
            listenUrl,
            language = _loc.ActiveLanguage,
            clientVersion = _clientVersion,
            dbPath = Path.GetFileName(_db.DbPath),
            dbSizeBytes = _db.GetDatabaseFileSizeBytes(),
            schemaVersion = _db.GetSchemaVersion(),
            journalMode = _db.GetJournalMode(),
            configMode = _store.Config.SourceMode,
            loadedTables = _store.Config.LoadedTableCount,
            configReloadCount = _store.ConfigStore.ReloadCount,
            configLastError = _store.ConfigStore.LastError,
            backupCount = _backups.CountBackups(),
            catchAllCount,
            assetCacheFiles = _assets.LocalCacheFileCount,
            customBundles = _assets.CustomBundleCount,
            enObbBundles = _assets.EnObbWhitelistCount,
            accountsTotal = accounts.Count,
            accountsOnline = online,
            accountsIdle = idle,
            activeAccountId = _db.GetActivePlayerId(),
            activeEventsCount = activeEvents.Count,
            activeAdventEventId = _event.GetActiveAdventEventId(),
            gmIconsPackReady = _icons.IsReady,
            gmIconsCount = _icons.IconCount
        };
    }

    public object GetRequests(int limit = 100) => new
    {
        ok = true,
        items = _presence.GetRecentRequests(limit)
    };

    private (string En, string Jp) Bilingual(string locKey, string fallbackJp)
    {
        var jp = fallbackJp ?? string.Empty;
        if (_loc.TryGetEntry(locKey, out var rowJp, out var rowEn))
        {
            if (string.IsNullOrEmpty(jp)) jp = rowJp;
            var en = !string.IsNullOrEmpty(rowEn) ? rowEn : jp;
            return (en, jp);
        }
        return (jp, jp);
    }

    private static string ItemCategoryLabel(int categ) => categ switch
    {
        11 => "Material",
        12 => "Support/Heal",
        13 => "Attack",
        14 => "Buff",
        15 => "ExploreTool",
        16 => "Food",
        20 => "Weapon",
        21 => "Shield",
        31 => "Head",
        32 => "Body",
        40 => "Accessory",
        50 => "ExpPotion",
        51 => "WeaponOil",
        52 => "ArmorOil",
        53 => "AccessoryOil",
        54 => "LimitStar",
        55 => "UniversalOil",
        56 => "BlazeMateria",
        _ => $"Categ{categ}"
    };

    private static string WealthCategoryLabel(int categ) => categ switch
    {
        0 => "Currency/Candy/Ticket",
        4 => "ApQuestTicket",
        9 => "EventQuestTicket",
        _ => $"Categ{categ}"
    };

    private static string RoleLabel(int roleType) => roleType switch
    {
        1 => "BattleParty",
        2 => "TreasureHunt",
        _ => "Idle"
    };

    public object GetCatalog(
        string kind = "all",
        string? q = null,
        string? categ = null,
        int limit = 500,
        int offset = 0,
        bool? equipOnly = null,
        bool? gachaOnly = null,
        string? traitScope = null)
    {
        var normKind = string.IsNullOrWhiteSpace(kind) ? "all" : kind.Trim().ToLowerInvariant();
        if (normKind is not ("all" or "item" or "wealth" or "chara" or "trait"))
            normKind = "all";

        var query = (q ?? string.Empty).Trim();
        var categFilter = (categ ?? string.Empty).Trim();
        var normTraitScope = (traitScope ?? "all").Trim().ToLowerInvariant();
        var safeLimit = Math.Clamp(limit, 1, 10000);
        var safeOffset = Math.Max(0, offset);
        var defaultQtyLimit = _store.Config.Global.DefaultQualityLimit;
        var maxQtyLimit = Math.Max(defaultQtyLimit, _store.Config.Global.LimitFloodTargetQualityLimit);

        var rows = new List<object>();
        if (normKind is "all" or "item")
        {
            var items = _master.GetItemMasterLookup().ByDf.Values.OrderBy(x => x.Df);
            foreach (var it in items)
            {
                var isEquip = PlayerStateStore.IsEquipCategory(it.Categ);
                if (equipOnly == true && !isEquip) continue;

                var catName = ItemCategoryLabel(it.Categ);
                if (!string.IsNullOrEmpty(categFilter)
                    && !it.Categ.ToString(CultureInfo.InvariantCulture).Equals(categFilter, StringComparison.OrdinalIgnoreCase)
                    && !catName.Contains(categFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                var (nameEn, nameJp) = Bilingual($"MST_item_{it.Df}_NAME", it.Name);
                var (descEn, descJp) = Bilingual($"MST_item_{it.Df}_DESC", it.Desc);
                if (!MatchesQuery(query, it.Df, nameEn, nameJp, it.Kana)) continue;

                rows.Add(new
                {
                    kind = "item",
                    df = it.Df,
                    categ = it.Categ,
                    categName = catName,
                    nameEn,
                    nameJp,
                    descEn,
                    descJp,
                    iconUrl = $"/admin/gm/icons/item/{it.Df}.png",
                    extra = new
                    {
                        craftable = it.RecipeMaterials.Length > 0,
                        isEquip,
                        maxQty = isEquip ? maxQtyLimit : defaultQtyLimit,
                        rarity = it.Rar,
                        equipValid = false,
                        excWealthDf = 0
                    }
                });
            }
        }

        if (normKind is "all" or "wealth")
        {
            var wealths = _master.GetWealthMasterLookup().Values.OrderBy(x => x.Df);
            foreach (var w in wealths)
            {
                var catName = WealthCategoryLabel(w.Categ);
                if (!string.IsNullOrEmpty(categFilter)
                    && !w.Categ.ToString(CultureInfo.InvariantCulture).Equals(categFilter, StringComparison.OrdinalIgnoreCase)
                    && !catName.Contains(categFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                var (nameEn, nameJp) = Bilingual($"MST_wealth_{w.Df}_NAME", w.Name);
                var (descEn, descJp) = Bilingual($"MST_wealth_{w.Df}_DESC", w.Desc);
                if (!MatchesQuery(query, w.Df, nameEn, nameJp, string.Empty)) continue;

                rows.Add(new
                {
                    kind = "wealth",
                    df = w.Df,
                    categ = w.Categ,
                    categName = catName,
                    nameEn,
                    nameJp,
                    descEn,
                    descJp,
                    iconUrl = $"/admin/gm/icons/wealth/{w.Df}.png",
                    extra = new
                    {
                        craftable = false,
                        maxQty = 0,
                        rarity = 0,
                        equipValid = false,
                        excWealthDf = 0,
                        iconId = w.Icon
                    }
                });
            }
        }

        if (normKind is "all" or "chara")
        {
            var charas = _master.GetCharaMasterLookup().CharasByDf.Values
                .Where(c => gachaOnly == true ? c.IsGachaRecruitable : c.IsCatalogPlayable)
                .OrderBy(c => c.Df);
            foreach (var c in charas)
            {
                var catName = c.Gender == 1 ? "Male" : "Female";
                if (!string.IsNullOrEmpty(categFilter)
                    && !catName.Contains(categFilter, StringComparison.OrdinalIgnoreCase)
                    && !c.Categ.ToString(CultureInfo.InvariantCulture).Equals(categFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                var (nameEn, nameJp) = Bilingual($"MST_chara_{c.Df}_NAME", c.Name);
                var (descEn, descJp) = Bilingual($"MST_chara_{c.Df}_DESC", c.Desc);
                if (!MatchesQuery(query, c.Df, nameEn, nameJp, string.Empty)) continue;

                rows.Add(new
                {
                    kind = "chara",
                    df = c.Df,
                    categ = c.Categ,
                    categName = catName,
                    nameEn,
                    nameJp,
                    descEn,
                    descJp,
                    iconUrl = $"/admin/gm/icons/chara/{c.Df}.png",
                    extra = new
                    {
                        craftable = false,
                        maxQty = 0,
                        rarity = c.MaxGrade,
                        equipValid = false,
                        excWealthDf = c.ExcWealthDf,
                        gachaRecruitable = c.IsGachaRecruitable
                    }
                });
            }
        }

        if (normKind is "all" or "trait")
        {
            var skills = _master.GetSkillMasterLookup();
            foreach (var sk in skills.ById.Values
                .Where(s => s.SkillLv > 0 && s.InventoryKind is 0 or 1 && !string.IsNullOrWhiteSpace(s.Name))
                .OrderBy(s => s.Id))
            {
                if (normTraitScope == "equip" && sk.InventoryKind != 0) continue;
                if (normTraitScope == "item" && sk.InventoryKind != 1) continue;

                var equipValid = sk.InventoryKind == 0;
                var catName = equipValid ? "EquipTrait" : "ItemTrait";
                if (!string.IsNullOrEmpty(categFilter)
                    && !sk.Category.ToString(CultureInfo.InvariantCulture).Equals(categFilter, StringComparison.OrdinalIgnoreCase)
                    && !catName.Contains(categFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                var (nameEn, nameJp) = Bilingual($"MST_skill_{sk.Id}_name", sk.Name);
                var (descEn, descJp) = Bilingual($"MST_skill_{sk.Id}_detail", string.Empty);
                if (!MatchesQuery(query, sk.Id, nameEn, nameJp, string.Empty)) continue;

                rows.Add(new
                {
                    kind = "trait",
                    df = sk.Id,
                    categ = sk.Category,
                    categName = catName,
                    nameEn,
                    nameJp,
                    descEn,
                    descJp,
                    iconUrl = string.Empty,
                    extra = new
                    {
                        craftable = false,
                        maxQty = 0,
                        rarity = sk.Rarity,
                        equipValid,
                        inventoryKind = sk.InventoryKind,
                        excWealthDf = 0,
                        skillLv = sk.SkillLv
                    }
                });
            }
        }

        var total = rows.Count;
        var page = rows.Skip(safeOffset).Take(safeLimit).ToList();
        return new
        {
            ok = true,
            kind = normKind,
            total,
            offset = safeOffset,
            limit = safeLimit,
            items = page
        };
    }

    private static bool MatchesQuery(string query, int df, string nameEn, string nameJp, string kana)
    {
        if (string.IsNullOrEmpty(query)) return true;
        if (df.ToString(CultureInfo.InvariantCulture).Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.IsNullOrEmpty(nameEn) && nameEn.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.IsNullOrEmpty(nameJp) && nameJp.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.IsNullOrEmpty(kana) && kana.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public object ListAccounts()
    {
        var activeId = _db.GetActivePlayerId();
        var summaries = _db.ListAccounts();
        var results = new List<object>(summaries.Count);
        foreach (var sum in summaries)
        {
            var presence = _presence.GetPresence(sum.Id);
            var acc = _db.GetById(sum.Id);
            int cole = 0, ether = 0, alchemyLv = 1, charaCnt = 0, presentCnt = 0, cleared = 0;
            if (acc is not null)
            {
                lock (_store.GetPlayerLock(acc.Id))
                {
                    var s = _store.TryReadStateReadOnlyLocked(acc);
                    if (s is not null)
                    {
                        cole = PlayerStateStore.GetWealthAmountLocked(s, 1);
                        ether = PlayerStateStore.GetWealthAmountLocked(s, 2);
                        alchemyLv = s.Alchemy?.LV ?? 1;
                        charaCnt = s.Party?.MMB?.Count ?? 0;
                        presentCnt = s.Presents?.Count ?? 0;
                        cleared = s.ClearedQuestDfs?.Count ?? 0;
                    }
                }
            }
            results.Add(new
            {
                id = sum.Id,
                code = sum.Code,
                label = sum.Label,
                name = sum.Name,
                gender = sum.Gender,
                isActive = sum.Id == activeId,
                presence = presence.Status,
                lastSeenJst = presence.LastSeenJst,
                lastEndpoint = presence.LastEndpoint,
                cole,
                ether,
                alchemyLv,
                charaCount = charaCnt,
                presentCount = presentCnt,
                clearedQuests = cleared,
                mainChapter = sum.MainChapter,
                updatedAt = sum.UpdatedAt
            });
        }

        return new
        {
            ok = true,
            activeAccountId = activeId,
            accounts = results
        };
    }

    public object? GetAccountDetail(long id)
    {
        var acc = _db.GetById(id);
        if (acc is null) return null;

        var activeId = _db.GetActivePlayerId();
        var presence = _presence.GetPresence(acc.Id);
        var itemsByDf = _master.GetItemMasterLookup().ByDf;
        var wealthByDf = _master.GetWealthMasterLookup();
        var charasByDf = _master.GetCharaMasterLookup().CharasByDf;
        var skillsById = _master.GetSkillMasterLookup().ById;

        (string En, string Jp) ItemNames(int df)
        {
            var fb = itemsByDf.TryGetValue(df, out var im) ? im.Name : $"Item {df}";
            return Bilingual($"MST_item_{df}_NAME", fb);
        }

        (string En, string Jp) WealthNames(int df)
        {
            var fb = wealthByDf.TryGetValue(df, out var wm) ? wm.Name : $"Wealth {df}";
            return Bilingual($"MST_wealth_{df}_NAME", fb);
        }

        (string En, string Jp) CharaNames(int df, string fallback)
        {
            var fb = !string.IsNullOrWhiteSpace(fallback)
                ? fallback
                : (charasByDf.TryGetValue(df, out var cm) ? cm.Name : $"Chara {df}");
            return Bilingual($"MST_chara_{df}_NAME", fb);
        }

        (string En, string Jp) TraitNames(int trt)
        {
            if (trt <= 0) return (string.Empty, string.Empty);
            var fb = skillsById.TryGetValue(trt, out var sk) ? sk.Name : $"Trait {trt}";
            return Bilingual($"MST_skill_{trt}_name", fb);
        }

        object MapInvItem(InventoryInfoData it)
        {
            var (en, jp) = ItemNames(it.DF);
            var (ten, tjp) = TraitNames(it.TRT);
            return new
            {
                id = it.ID,
                df = it.DF,
                categ = it.CATEG,
                nameEn = en,
                nameJp = jp,
                qty = it.QTY,
                qua = it.QUA,
                lv = it.STT?.LV ?? 1,
                trt = it.TRT,
                traitEn = ten,
                traitJp = tjp,
                ec = it.EC,
                hld = it.HLD
            };
        }

        lock (_store.GetPlayerLock(acc.Id))
        {
            // Strict read-only snapshot (never mutates DB or triggers migrations/Presence updates).
            var s = _store.TryReadStateReadOnlyLocked(acc);
            if (s is null)
            {
                return new
                {
                    ok = true,
                    account = new
                    {
                        id = acc.Id,
                        code = acc.Code,
                        label = acc.Label,
                        name = acc.Name,
                        gender = acc.Gender,
                        isActive = acc.Id == activeId,
                        presence = presence.Status,
                        lastSeenJst = presence.LastSeenJst,
                        createdAt = acc.CreatedAt,
                        updatedAt = acc.UpdatedAt
                    },
                    summary = new
                    {
                        alchemyLv = 1,
                        alchemyExp = 0,
                        rckCount = 0,
                        rckMax = _store.Config.Global.RucksackSize,
                        conCount = 0,
                        conMax = _store.Config.Global.ContainerSize,
                        clearedQuests = 0,
                        activeQuests = 0,
                        unlockedRecipes = 0,
                        battleWins = 0,
                        totalKills = 0
                    },
                    wealth = Array.Empty<object>(),
                    partyFormation = Array.Empty<object>(),
                    characters = Array.Empty<object>(),
                    inventory = new { rck = Array.Empty<object>(), con = Array.Empty<object>(), equ = Array.Empty<object>(), cos = Array.Empty<object>() },
                    presents = Array.Empty<object>()
                };
            }

            var wealthRows = (s.Wealth?.LIST ?? [])
                .OrderBy(w => w.DF)
                .Select(w =>
                {
                    var (en, jp) = WealthNames(w.DF);
                    var free = w.CHG?.GVN ?? 0;
                    var paid = w.CHG?.PRC ?? 0;
                    return new { df = w.DF, nameEn = en, nameJp = jp, free, paid, total = free + paid };
                })
                .ToList();

            var mmbList = s.Party?.MMB ?? [];
            var frmRows = (s.Party?.FRM ?? [])
                .OrderBy(f => f.NO)
                .Select(f =>
                {
                    var mmb = mmbList.FirstOrDefault(m => m.DF == f.DF);
                    var (en, jp) = CharaNames(f.DF, mmb?.NA ?? string.Empty);
                    return new { no = f.NO, df = f.DF, nameEn = en, nameJp = jp };
                })
                .ToList();

            var charRows = mmbList
                .OrderBy(m => m.DF)
                .Select(m =>
                {
                    var (en, jp) = CharaNames(m.DF, m.NA);
                    var rt = m.ROLE?.ROLETYPE ?? 0;
                    return new
                    {
                        df = m.DF,
                        nameEn = en,
                        nameJp = jp,
                        lv = m.LV,
                        lvCap = m.LVCAP,
                        grd = m.GRD,
                        exp = m.EXP,
                        roleType = rt,
                        roleLabel = RoleLabel(rt),
                        huntFid = m.ROLE?.FID ?? 0,
                        equipped = new
                        {
                            wr = m.EQU?.WR ?? 0,
                            wl = m.EQU?.WL ?? 0,
                            hd = m.EQU?.HD ?? 0,
                            bd = m.EQU?.BD ?? 0,
                            ac = (m.EQU?.AC ?? []).OrderBy(a => a.NO).Select(a => a.ID).ToList()
                        }
                    };
                })
                .ToList();

            var presents = (s.Presents ?? [])
                .OrderByDescending(p => p.ID)
                .Select(p =>
                {
                    var hasItem = p.ITEM is { Length: > 0 };
                    var hasWth = p.WTH is { Length: > 0 };
                    if (hasItem)
                    {
                        var it = p.ITEM![0];
                        var (en, jp) = ItemNames(it.DF);
                        var (ten, tjp) = TraitNames(it.TRT);
                        return (object)new
                        {
                            id = p.ID, ttl = p.TTL, msg = p.MSG, icon = p.ICON, snd = p.SND, epr = p.EPR,
                            kind = "item", df = it.DF, nameEn = en, nameJp = jp, cnt = it.CNT, qty = it.QTY,
                            trt = it.TRT, traitEn = ten, traitJp = tjp
                        };
                    }
                    if (hasWth)
                    {
                        var w = p.WTH![0];
                        var (en, jp) = WealthNames(w.DF);
                        return (object)new
                        {
                            id = p.ID, ttl = p.TTL, msg = p.MSG, icon = p.ICON, snd = p.SND, epr = p.EPR,
                            kind = "wealth", df = w.DF, nameEn = en, nameJp = jp, cnt = w.CNT, qty = 0,
                            trt = 0, traitEn = string.Empty, traitJp = string.Empty
                        };
                    }
                    return new
                    {
                        id = p.ID, ttl = p.TTL, msg = p.MSG, icon = p.ICON, snd = p.SND, epr = p.EPR,
                        kind = "unknown", df = 0, nameEn = p.TTL, nameJp = p.TTL, cnt = 0, qty = 0,
                        trt = 0, traitEn = string.Empty, traitJp = string.Empty
                    };
                })
                .ToList();

            var rck = (s.Inventory?.RCK ?? []).Select(MapInvItem).ToList();
            var con = (s.Inventory?.CON ?? []).Select(MapInvItem).ToList();
            var equ = (s.Inventory?.EQU ?? []).Select(MapInvItem).ToList();
            var cos = (s.Inventory?.CD_EQU ?? []).Select(c =>
            {
                var (en, jp) = ItemNames(c.DF);
                return new { id = c.ID, df = c.DF, categ = c.CATEG, nameEn = en, nameJp = jp };
            }).ToList();

            return new
            {
                ok = true,
                account = new
                {
                    id = acc.Id,
                    code = acc.Code,
                    label = acc.Label,
                    name = acc.Name,
                    gender = acc.Gender,
                    isActive = acc.Id == activeId,
                    presence = presence.Status,
                    lastSeenJst = presence.LastSeenJst,
                    createdAt = acc.CreatedAt,
                    updatedAt = acc.UpdatedAt
                },
                summary = new
                {
                    alchemyLv = s.Alchemy?.LV ?? 1,
                    alchemyExp = s.Alchemy?.EXN ?? 0,
                    rckCount = rck.Count,
                    rckMax = _store.GetEffectiveRucksackSize(s),
                    conCount = con.Count,
                    conMax = _store.GetEffectiveContainerSize(s),
                    clearedQuests = s.ClearedQuestDfs?.Count ?? 0,
                    activeQuests = (s.Quests ?? []).Count(q => q.STT is 2 or 3),
                    unlockedRecipes = s.Recipes?.Count ?? 0,
                    battleWins = s.Stats?.BattleWinCount ?? 0,
                    totalKills = s.Stats?.TotalKillCount ?? 0
                },
                wealth = wealthRows,
                partyFormation = frmRows,
                characters = charRows,
                inventory = new { rck, con, equ, cos },
                presents
            };
        }
    }

    public (bool Ok, object Body) SendMail(GmMailSendRequest? req)
    {
        if (req is null) return (false, new { ok = false, error = "Request body is required." });

        var mode = (req.TargetMode ?? "single").Trim().ToLowerInvariant();
        if (mode is not ("single" or "all"))
            return (false, new { ok = false, error = "targetMode must be 'single' or 'all'." });

        var title = (req.Title ?? string.Empty).Trim();
        if (title.Length is < 1 or > 60)
            return (false, new { ok = false, error = "title must be between 1 and 60 characters." });

        var message = (req.Message ?? string.Empty).Trim();
        if (message.Length > 160)
            return (false, new { ok = false, error = "message must not exceed 160 characters." });

        var expireDays = req.ExpireDays ?? 30;
        if (expireDays is < 1 or > 3650)
            return (false, new { ok = false, error = "expireDays must be between 1 and 3650." });

        var attachments = req.Attachments ?? [];
        if (attachments.Count is < 1 or > 20)
            return (false, new { ok = false, error = "attachments must contain 1 to 20 entries." });

        var itemsByDf = _master.GetItemMasterLookup().ByDf;
        var wealthByDf = _master.GetWealthMasterLookup();
        var (_, knownWealthDfs) = _master.GetWealthNameLookup();

        var normalizedAtts = new List<GmMailAttachmentRequest>(attachments.Count);
        foreach (var att in attachments)
        {
            if (att is null) return (false, new { ok = false, error = "Null attachment entry." });
            var kind = (att.Kind ?? string.Empty).Trim().ToLowerInvariant();
            if (kind == "chara")
                return (false, new { ok = false, error = "Character attachments (kind='chara') are not supported via Present Box mail (D3=P1)." });

            if (kind == "item")
            {
                if (!itemsByDf.TryGetValue(att.Df, out var im))
                    return (false, new { ok = false, error = $"Invalid item DF: {att.Df}" });
                if (att.Cnt is < 1 or > 99)
                    return (false, new { ok = false, error = $"Item count must be 1..99 (got {att.Cnt} for DF {att.Df})." });
                var defaultQtyLimit = _store.Config.Global.DefaultQualityLimit;
                var maxQtyLimit = PlayerStateStore.IsEquipCategory(im.Categ)
                    ? Math.Max(defaultQtyLimit, _store.Config.Global.LimitFloodTargetQualityLimit)
                    : defaultQtyLimit;
                var qty = att.Qty <= 0 ? 50 : att.Qty;
                if (qty < 1 || qty > maxQtyLimit)
                    return (false, new { ok = false, error = PlayerStateStore.IsEquipCategory(im.Categ)
                        ? $"Equipment qty must be 1..{maxQtyLimit} (got {qty} for DF {att.Df})."
                        : $"Non-equipment items cannot exceed Quality {defaultQtyLimit} (got {qty} for DF {att.Df})." });
                if (att.Trt != 0 && !_master.IsValidTraitForItem(att.Trt, im.Categ, im.Df))
                    return (false, new { ok = false, error = $"Invalid or incompatible trait ID (TRT={att.Trt}) for item DF={att.Df} (CATEG={im.Categ})." });
                normalizedAtts.Add(new GmMailAttachmentRequest("item", att.Df, att.Cnt, qty, att.Trt));
            }
            else if (kind == "wealth")
            {
                if (!wealthByDf.ContainsKey(att.Df))
                    return (false, new { ok = false, error = $"Invalid wealth DF: {att.Df}" });
                if (att.Cnt is < 1 or > 999_999_999)
                    return (false, new { ok = false, error = $"Wealth count must be 1..999,999,999 (got {att.Cnt} for DF {att.Df})." });
                normalizedAtts.Add(new GmMailAttachmentRequest("wealth", att.Df, att.Cnt, 0, 0));
            }
            else
            {
                return (false, new { ok = false, error = $"Unsupported attachment kind '{att.Kind}'. Allowed: 'item', 'wealth'." });
            }
        }

        List<PlayerAccount> recipients;
        if (mode == "all")
        {
            recipients = _db.ListAccounts()
                .Select(a => _db.GetById(a.Id))
                .Where(a => a is not null)
                .Cast<PlayerAccount>()
                .ToList();
            if (recipients.Count == 0)
                return (false, new { ok = false, error = "No player accounts exist." });
        }
        else
        {
            var ids = (req.PlayerIds ?? []).Where(id => id > 0).Distinct().ToList();
            if (ids.Count == 0)
                return (false, new { ok = false, error = "playerIds must contain at least one existing account ID for targetMode='single'." });
            recipients = [];
            foreach (var pid in ids)
            {
                var found = _db.GetById(pid);
                if (found is null)
                    return (false, new { ok = false, error = $"Player account ID={pid} not found." });
                recipients.Add(found);
            }
        }

        var nowJstDt = DateTime.UtcNow.AddHours(9);
        var snd = nowJstDt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var epr = nowJstDt.AddDays(expireDays).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var batchId = $"gm_{nowJstDt:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N")[..6]}";
        var attJson = JsonSerializer.Serialize(normalizedAtts, JsonOpts);
        var results = new List<object>(recipients.Count);
        var totalCreated = 0;

        foreach (var acc in recipients)
        {
            var createdIds = new List<long>(normalizedAtts.Count);
            lock (_store.GetPlayerLock(acc.Id))
            {
                var s = _store.GetOrLoadLocked(acc);
                s.Presents ??= [];
                foreach (var att in normalizedAtts)
                {
                    var nextId = Math.Max(++s.NextItemId, (s.Presents.Count > 0 ? s.Presents.Max(p => p.ID) : 0) + 1);
                    s.NextItemId = nextId;

                    // Pitfall #24 (1:1 split, unused arrays null) & Pitfall #33 (Item ICON=0, Wealth ICON=df if known else 0)
                    var present = att.Kind == "item"
                        ? new PresentInfoData
                        {
                            ID = nextId,
                            TTL = title,
                            MSG = message,
                            ICON = 0,
                            SND = snd,
                            EPR = epr,
                            ITEM = [new PresentItemInfoData { DF = att.Df, CNT = att.Cnt, QTY = att.Qty, TRT = att.Trt }],
                            WTH = null,
                            CHR = null
                        }
                        : new PresentInfoData
                        {
                            ID = nextId,
                            TTL = title,
                            MSG = message,
                            ICON = knownWealthDfs.Contains(att.Df) ? att.Df : 0,
                            SND = snd,
                            EPR = epr,
                            ITEM = null,
                            WTH = [new PresentWealthInfoData { DF = att.Df, CNT = att.Cnt }],
                            CHR = null
                        };

                    s.Presents.Add(present);
                    createdIds.Add(nextId);
                    totalCreated++;
                }
                _store.SaveLocked(acc.Id, s);
            }

            _db.InsertGmMailLog(
                batchId,
                acc.Id,
                title,
                message,
                epr,
                attJson,
                JsonSerializer.Serialize(createdIds),
                snd);

            results.Add(new { playerId = acc.Id, presentIds = createdIds });
        }

        return (true, new
        {
            ok = true,
            batchId,
            recipientsCount = recipients.Count,
            presentsCreated = totalCreated,
            results
        });
    }

    public object GetMailHistory(long playerId = 0, int limit = 100)
    {
        var logs = _db.ListGmMailLogs(playerId, limit);
        var accountNames = _db.ListAccounts().ToDictionary(a => a.Id, a => string.IsNullOrWhiteSpace(a.Name) ? a.Label : a.Name);
        var pendingByPlayer = new Dictionary<long, HashSet<long>>();

        HashSet<long> GetPendingSet(long pid)
        {
            if (pendingByPlayer.TryGetValue(pid, out var cached)) return cached;
            var acc = _db.GetById(pid);
            HashSet<long> set = [];
            if (acc is not null)
            {
                lock (_store.GetPlayerLock(acc.Id))
                {
                    var s = _store.TryReadStateReadOnlyLocked(acc);
                    if (s?.Presents is not null)
                        set = s.Presents.Select(p => p.ID).ToHashSet();
                }
            }
            pendingByPlayer[pid] = set;
            return set;
        }

        var entries = new List<object>(logs.Count);
        foreach (var log in logs)
        {
            List<long> presentIds;
            try { presentIds = JsonSerializer.Deserialize<List<long>>(log.PresentIdsJson) ?? []; }
            catch { presentIds = []; }

            JsonElement attsEl;
            try { attsEl = JsonSerializer.Deserialize<JsonElement>(log.AttachmentsJson); }
            catch { attsEl = JsonSerializer.Deserialize<JsonElement>("[]"); }

            var pendingSet = GetPendingSet(log.PlayerId);
            var pendingCount = presentIds.Count(id => pendingSet.Contains(id));
            var status = !string.IsNullOrEmpty(log.WithdrawnAtJst)
                ? "Withdrawn"
                : (pendingCount == presentIds.Count && presentIds.Count > 0
                    ? "Pending"
                    : (pendingCount == 0 ? "Claimed" : "PartiallyClaimed"));

            entries.Add(new
            {
                logId = log.Id,
                batchId = log.BatchId,
                sentAtJst = log.SentAtJst,
                playerId = log.PlayerId,
                playerName = accountNames.TryGetValue(log.PlayerId, out var nm) ? nm : $"#{log.PlayerId}",
                title = log.Title,
                message = log.Message,
                expireAtJst = log.ExpireAtJst,
                attachments = attsEl,
                presentIds,
                pendingCount,
                status,
                withdrawnAtJst = string.IsNullOrEmpty(log.WithdrawnAtJst) ? null : log.WithdrawnAtJst
            });
        }

        return new { ok = true, entries };
    }

    public (bool Ok, object Body) WithdrawMail(GmMailWithdrawRequest? req)
    {
        if (req is null) return (false, new { ok = false, error = "Request body is required." });

        var nowJst = GmPresenceService.ToJstString(DateTime.UtcNow);
        if (!string.IsNullOrWhiteSpace(req.BatchId))
        {
            var batch = req.BatchId.Trim();
            var logs = _db.ListGmMailLogs(0, 500).Where(l => string.Equals(l.BatchId, batch, StringComparison.Ordinal)).ToList();
            if (logs.Count == 0)
                return (false, new { ok = false, error = $"Batch '{batch}' not found in gm_mail_log." });

            var removed = 0;
            var alreadyClaimed = 0;
            foreach (var log in logs)
            {
                List<long> pids;
                try { pids = JsonSerializer.Deserialize<List<long>>(log.PresentIdsJson) ?? []; }
                catch { pids = []; }
                if (pids.Count == 0) continue;

                var acc = _db.GetById(log.PlayerId);
                if (acc is null) continue;
                lock (_store.GetPlayerLock(acc.Id))
                {
                    var s = _store.GetOrLoadLocked(acc);
                    s.Presents ??= [];
                    var targetSet = pids.ToHashSet();
                    var before = s.Presents.Count;
                    s.Presents.RemoveAll(p => targetSet.Contains(p.ID));
                    var remThis = before - s.Presents.Count;
                    removed += remThis;
                    alreadyClaimed += Math.Max(0, targetSet.Count - remThis);
                    if (remThis > 0) _store.SaveLocked(acc.Id, s);
                }
            }
            _db.MarkGmMailWithdrawn(batch, 0, 0, nowJst);
            return (true, new { ok = true, removedCount = removed, alreadyClaimedCount = alreadyClaimed });
        }

        var playerId = req.PlayerId ?? 0;
        var presentId = req.PresentId ?? 0;
        if (playerId <= 0 || presentId <= 0)
            return (false, new { ok = false, error = "Provide either batchId, or both playerId (>0) and presentId (>0)." });

        var targetAcc = _db.GetById(playerId);
        if (targetAcc is null)
            return (false, new { ok = false, error = $"Player ID={playerId} not found." });

        int singleRemoved;
        lock (_store.GetPlayerLock(targetAcc.Id))
        {
            var s = _store.GetOrLoadLocked(targetAcc);
            s.Presents ??= [];
            singleRemoved = s.Presents.RemoveAll(p => p.ID == presentId);
            if (singleRemoved > 0) _store.SaveLocked(targetAcc.Id, s);
        }

        if (singleRemoved > 0)
        {
            _db.MarkGmMailWithdrawn(null, playerId, presentId, nowJst);
        }
        return (true, new { ok = true, removedCount = singleRemoved, alreadyClaimedCount = singleRemoved == 0 ? 1 : 0 });
    }

    public object GetEvents()
    {
        var now = EventService.CurrentJstDateTime();
        var activeAdvent = _event.GetActiveAdventEventId();
        var bannerPrefix = _loc.IsEnglish ? "en_" : "jp_";

        var events = _store.Config.EventSchedules
            .OrderBy(r => r.Priority)
            .ThenBy(r => r.EventId)
            .Select(r =>
            {
                var eff = _event.IsEventEnabledEffective(r);
                var inWin = _event.IsEventWithinWindow(r, now);
                var (nameEn, nameJp) = Bilingual($"SRV_EVENT_{r.EventId}_NAME", r.Name);
                var hasOverride = _event._runtimeEventEnabledOverrides.TryGetValue(r.EventId, out var ov);
                return new
                {
                    eventId = r.EventId,
                    name = r.Name,
                    nameEn,
                    nameJp,
                    kind = r.Kind.ToString(),
                    csvEnabled = r.Enabled,
                    runtimeOverride = hasOverride ? (bool?)ov : null,
                    effectiveEnabled = eff,
                    inWindow = inWin,
                    activeNow = eff && inWin,
                    priority = r.Priority,
                    startJst = r.StartJst,
                    endJst = r.EndJst,
                    showHomeBanner = r.ShowHomeBanner,
                    showGateMapBanner = r.ShowGateMapBanner,
                    bannerFile = r.BannerFile,
                    bannerPreviewUrl = string.IsNullOrWhiteSpace(r.BannerFile) ? string.Empty : $"/banners/{bannerPrefix}{r.BannerFile}",
                    shopCategNo = r.ShopCategNo,
                    minMainChapter = r.MinMainChapter,
                    linkedDungeonId = r.LinkedDungeonId,
                    linkedAreaId = r.LinkedAreaId,
                    isRerun = r.IsRerun,
                    canonicalEventId = r.CanonicalEventId,
                    note = r.Note
                };
            })
            .ToList();

        var adventSeasons = _store.Config.AdventSeasons
            .OrderBy(a => a.SeasonNo)
            .Select(a =>
            {
                var (advEn, advJp) = Bilingual($"SRV_EVENT_{a.EventId}_NAME", a.Name);
                return new
                {
                    eventId = a.EventId,
                    seasonNo = a.SeasonNo,
                    factorId = a.FactorId,
                    name = a.Name,
                    nameEn = advEn,
                    nameJp = advJp,
                    active = a.EventId == activeAdvent,
                    enabled = a.Active,
                    csvActive = a.Active,
                    effectiveActive = a.EventId == activeAdvent,
                    bossLevels = a.BossLevels,
                    bonusCharaDfs = a.BonusCharaDfs,
                    note = a.Note
                };
            })
            .ToList();

        var bannerFiles = new List<string>();
        if (!string.IsNullOrEmpty(_event._bannerDir) && Directory.Exists(_event._bannerDir))
        {
            bannerFiles = Directory.EnumerateFiles(_event._bannerDir, "*.png")
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Cast<string>()
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        return new
        {
            ok = true,
            nowJst = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            activeAdventEventId = activeAdvent,
            events,
            adventSeasons,
            availableBannerFiles = bannerFiles
        };
    }

    public (bool Ok, object Body) UpdateEvent(GmEventUpdateRequest? req)
    {
        if (req is null || req.EventId <= 0)
            return (false, new { ok = false, error = "eventId (>0) is required." });

        var row = _store.Config.EventSchedules.FirstOrDefault(e => e.EventId == req.EventId);
        if (row is null)
            return (false, new { ok = false, error = $"EventID {req.EventId} not found in EventSchedule.csv." });

        var wantsMetadataChange =
            req.StartJst is not null
            || req.EndJst is not null
            || req.Priority.HasValue
            || req.ShowHomeBanner.HasValue
            || req.ShowGateMapBanner.HasValue
            || req.BannerFile is not null;

        var warnings = BuildEventWarnings(row, req.Enabled);

        if (!req.PersistCsv)
        {
            if (wantsMetadataChange)
                return (false, new { ok = false, error = "Editing schedule/priority/banner metadata requires persistCsv=true." });
            var (ok, msg) = _event.SetEventEnabled(req.EventId, req.Enabled, persistCsv: false);
            return (ok, new { ok, message = msg, warnings, backupFile = (string?)null, reloadCount = _store.ConfigStore.ReloadCount });
        }

        var nextStart = string.IsNullOrWhiteSpace(req.StartJst) ? row.StartJst : req.StartJst.Trim();
        var nextEnd = string.IsNullOrWhiteSpace(req.EndJst) ? row.EndJst : req.EndJst.Trim();
        if (!EventService.TryParseJst(nextStart, out var startDt))
            return (false, new { ok = false, error = $"Invalid startJst '{nextStart}'." });
        if (!EventService.TryParseJst(nextEnd, out var endDt))
            return (false, new { ok = false, error = $"Invalid endJst '{nextEnd}'." });
        if (startDt > endDt)
            return (false, new { ok = false, error = "startJst must be less than or equal to endJst." });

        var nextPriority = req.Priority ?? row.Priority;
        var nextHome = req.ShowHomeBanner ?? row.ShowHomeBanner;
        var nextGate = req.ShowGateMapBanner ?? row.ShowGateMapBanner;
        var nextBanner = req.BannerFile is null ? row.BannerFile : req.BannerFile.Trim();
        if (!string.IsNullOrEmpty(nextBanner) && (nextBanner.Contains('/') || nextBanner.Contains('\\') || nextBanner.Contains("..", StringComparison.Ordinal) || nextBanner.Contains('?')))
            return (false, new { ok = false, error = $"Invalid bannerFile '{nextBanner}'." });

        var res = _backups.WriteTableAtomic("EventSchedule", lines =>
        {
            var headers = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
            int Col(string name) => Array.FindIndex(headers, h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
            int evIdx = Col("EventID"), enIdx = Col("Enabled"), prioIdx = Col("Priority"),
                sIdx = Col("StartJst"), eIdx = Col("EndJst"), hIdx = Col("ShowHomeBanner"),
                gIdx = Col("ShowGateMapBanner"), bIdx = Col("BannerFile");

            var output = new List<string>(lines.Count) { lines[0], lines[1] };
            for (var i = 2; i < lines.Count; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
                var cols = CsvBackupService.SplitCsvLine(line);
                if (cols.Count > evIdx && !cols[0].StartsWith("//", StringComparison.Ordinal) && !cols[0].StartsWith("#", StringComparison.Ordinal)
                    && int.TryParse(cols[evIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var evId)
                    && evId == req.EventId)
                {
                    if (enIdx >= 0 && cols.Count > enIdx) cols[enIdx] = req.Enabled ? "1" : "0";
                    if (prioIdx >= 0 && cols.Count > prioIdx) cols[prioIdx] = nextPriority.ToString(CultureInfo.InvariantCulture);
                    if (sIdx >= 0 && cols.Count > sIdx) cols[sIdx] = nextStart;
                    if (eIdx >= 0 && cols.Count > eIdx) cols[eIdx] = nextEnd;
                    if (hIdx >= 0 && cols.Count > hIdx) cols[hIdx] = nextHome ? "1" : "0";
                    if (gIdx >= 0 && cols.Count > gIdx) cols[gIdx] = nextGate ? "1" : "0";
                    if (bIdx >= 0 && cols.Count > bIdx) cols[bIdx] = nextBanner;
                    output.Add(CsvBackupService.JoinCsvLine(cols));
                }
                else
                {
                    output.Add(line);
                }
            }
            return output;
        });

        if (!res.Ok)
            return (false, new { ok = false, error = res.Error ?? "Failed writing EventSchedule.csv." });

        _event.ClearRuntimeOverride(req.EventId);
        return (true, new
        {
            ok = true,
            message = $"Event {req.EventId} updated & persisted to EventSchedule.csv.",
            warnings,
            backupFile = res.BackupFiles.FirstOrDefault(),
            reloadCount = res.ReloadCount
        });
    }

    private List<string> BuildEventWarnings(EventScheduleRow row, bool nextEnabled)
    {
        var warnings = new List<string>();
        if (!nextEnabled && row.EventId == 28)
        {
            warnings.Add("Disabling Event 28 (Mirror Story / Hard Mode) hides 131 Hard Mode story quests.");
        }
        if (nextEnabled)
        {
            if (row.IsRerun && row.CanonicalEventId > 0)
            {
                var canon = _store.Config.EventSchedules.FirstOrDefault(e => e.EventId == row.CanonicalEventId);
                if (canon is not null && _event.IsEventEnabledEffective(canon))
                {
                    warnings.Add($"Event {row.EventId} overlaps with canonical/rerun Event {canon.EventId} — both will run simultaneously.");
                }
            }
            else if (!row.IsRerun)
            {
                foreach (var rerun in _store.Config.EventSchedules.Where(e => e.IsRerun && e.CanonicalEventId == row.EventId && e.EventId != row.EventId))
                {
                    if (_event.IsEventEnabledEffective(rerun))
                    {
                        warnings.Add($"Event {row.EventId} overlaps with canonical/rerun Event {rerun.EventId} — both will run simultaneously.");
                    }
                }
            }
        }
        return warnings;
    }

    public (bool Ok, object Body) SetAdventSeason(GmAdventUpdateRequest? req)
    {
        if (req is null || req.EventId < 0)
            return (false, new { ok = false, error = "eventId (0 to disable, or 1001..1019) is required." });

        if (req.EventId > 0 && !_store.Config.EventSchedules.Any(e => e.EventId == req.EventId && e.Kind == AoEventKind.Advent))
            return (false, new { ok = false, error = $"Advent EventID {req.EventId} not found." });

        if (!req.PersistCsv)
        {
            var (ok, msg) = _event.SetActiveAdventSeason(req.EventId, persistCsv: false);
            return (ok, new { ok, activeAdventEventId = _event.GetActiveAdventEventId(), message = msg, backupFiles = Array.Empty<string>() });
        }

        var adventIds = _store.Config.EventSchedules
            .Where(e => e.Kind == AoEventKind.Advent)
            .Select(e => e.EventId)
            .ToHashSet();

        var res = _backups.WriteTablesAtomic([
            ("EventSchedule", lines =>
            {
                var headers = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
                var evIdx = Array.FindIndex(headers, h => h.Equals("EventID", StringComparison.OrdinalIgnoreCase));
                var enIdx = Array.FindIndex(headers, h => h.Equals("Enabled", StringComparison.OrdinalIgnoreCase));
                var homeIdx = Array.FindIndex(headers, h => h.Equals("ShowHomeBanner", StringComparison.OrdinalIgnoreCase));
                var gateIdx = Array.FindIndex(headers, h => h.Equals("ShowGateMapBanner", StringComparison.OrdinalIgnoreCase));
                var output = new List<string>(lines.Count) { lines[0], lines[1] };
                for (var i = 2; i < lines.Count; i++)
                {
                    var line = lines[i];
                    if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
                    var cols = CsvBackupService.SplitCsvLine(line);
                    if (cols.Count > Math.Max(evIdx, enIdx) && !cols[0].StartsWith("//", StringComparison.Ordinal) && !cols[0].StartsWith("#", StringComparison.Ordinal)
                        && int.TryParse(cols[evIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var evId)
                        && adventIds.Contains(evId))
                    {
                        var flag = (req.EventId > 0 && evId == req.EventId) ? "1" : "0";
                        cols[enIdx] = flag;
                        if (homeIdx >= 0 && cols.Count > homeIdx) cols[homeIdx] = flag;
                        if (gateIdx >= 0 && cols.Count > gateIdx) cols[gateIdx] = flag;
                        output.Add(CsvBackupService.JoinCsvLine(cols));
                    }
                    else
                    {
                        output.Add(line);
                    }
                }
                return output;
            }),
            ("AdventSeason", lines =>
            {
                var headers = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
                var evIdx = Array.FindIndex(headers, h => h.Equals("EventID", StringComparison.OrdinalIgnoreCase));
                var actIdx = Array.FindIndex(headers, h => h.Equals("Active", StringComparison.OrdinalIgnoreCase));
                var output = new List<string>(lines.Count) { lines[0], lines[1] };
                for (var i = 2; i < lines.Count; i++)
                {
                    var line = lines[i];
                    if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
                    var cols = CsvBackupService.SplitCsvLine(line);
                    if (cols.Count > Math.Max(evIdx, actIdx) && !cols[0].StartsWith("//", StringComparison.Ordinal) && !cols[0].StartsWith("#", StringComparison.Ordinal)
                        && int.TryParse(cols[evIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var evId))
                    {
                        cols[actIdx] = (req.EventId > 0 && evId == req.EventId) ? "1" : "0";
                        output.Add(CsvBackupService.JoinCsvLine(cols));
                    }
                    else
                    {
                        output.Add(line);
                    }
                }
                return output;
            })
        ]);

        if (!res.Ok)
            return (false, new { ok = false, error = res.Error ?? "Failed switching Advent season." });

        _event.ClearRuntimeAdventOverride();
        return (true, new
        {
            ok = true,
            activeAdventEventId = _event.GetActiveAdventEventId(),
            message = req.EventId == 0 ? "All Advent seasons disabled [persisted]." : $"Advent season {req.EventId} enabled [persisted].",
            backupFiles = res.BackupFiles,
            reloadCount = res.ReloadCount
        });
    }

    public object ResetEventOverrides()
    {
        _event.ResetEventOverrides();
        return new { ok = true, message = "All runtime event overrides cleared." };
    }

    public object GetShop()
    {
        var itemsByDf = _master.GetItemMasterLookup().ByDf;
        var wealthByDf = _master.GetWealthMasterLookup();
        var activeEvents = _event.GetActiveEventIds();

        var cats = _store.Config.ShopCategories
            .OrderBy(c => c.No)
            .Select(c =>
            {
                var (en, jp) = Bilingual($"SRV_SHOP_CAT_{c.No}", c.Name);
                return new
                {
                    no = c.No,
                    nameJp = jp,
                    nameEn = en,
                    itemCount = _store.Config.ShopCatalog.Count(x => x.CategNo == c.No)
                };
            })
            .ToList();

        var items = _store.Config.ShopCatalog
            .OrderBy(x => x.CategNo)
            .ThenBy(x => x.ShopDf)
            .Select(e =>
            {
                var isWealthOnly = e.RewardKind == AoShopRewardKind.Wealth || (e.ItemDf <= 0 && e.RewardWealthDf > 0);
                var iconDf = e.Icon > 0 ? e.Icon : (isWealthOnly ? e.RewardWealthDf : e.ItemDf);
                var iconKind = isWealthOnly ? "wealth" : "item";

                string resolvedJp = e.Name;
                string resolvedEn = e.Name;
                if (isWealthOnly && e.RewardWealthDf > 0)
                {
                    var fb = wealthByDf.TryGetValue(e.RewardWealthDf, out var wm) ? wm.Name : $"Wealth {e.RewardWealthDf}";
                    var (mEn, mJp) = Bilingual($"MST_wealth_{e.RewardWealthDf}_NAME", fb);
                    if (string.IsNullOrWhiteSpace(resolvedJp)) resolvedJp = mJp;
                    if (_loc.TryGetEntry($"SRV_SHOP_ITEM_{e.ShopDf}_NAME", out _, out var sEn) && !string.IsNullOrWhiteSpace(sEn))
                        resolvedEn = sEn;
                    else if (string.IsNullOrWhiteSpace(e.Name) || string.Equals(e.Name, fb, StringComparison.Ordinal))
                        resolvedEn = mEn;
                    else
                        resolvedEn = e.Name;
                }
                else if (e.ItemDf > 0)
                {
                    var fb = itemsByDf.TryGetValue(e.ItemDf, out var im) ? im.Name : $"Item {e.ItemDf}";
                    var (mEn, mJp) = Bilingual($"MST_item_{e.ItemDf}_NAME", fb);
                    if (string.IsNullOrWhiteSpace(resolvedJp)) resolvedJp = mJp;
                    if (_loc.TryGetEntry($"SRV_SHOP_ITEM_{e.ShopDf}_NAME", out _, out var sEn) && !string.IsNullOrWhiteSpace(sEn))
                        resolvedEn = sEn;
                    else if (string.IsNullOrWhiteSpace(e.Name) || string.Equals(e.Name, fb, StringComparison.Ordinal))
                        resolvedEn = mEn;
                    else
                        resolvedEn = e.Name;
                }

                return new
                {
                    shopDf = e.ShopDf,
                    categNo = e.CategNo,
                    itemDf = e.ItemDf,
                    icon = e.Icon,
                    name = e.Name,
                    kana = e.Kana,
                    desc = e.Desc,
                    count = e.Count,
                    qty = e.Qty,
                    qtExp = e.QtExp,
                    priceWealthDf = (int)e.PriceWealthDf,
                    priceAmount = e.PriceAmount,
                    rewardKind = e.RewardKind.ToString(),
                    rewardWealthDf = e.RewardWealthDf,
                    rewardWealthCnt = e.RewardWealthCnt,
                    limitKind = e.LimitKind.ToString(),
                    limitNum = e.LimitNum,
                    enabled = e.Enabled,
                    requiredEventId = e.RequiredEventId,
                    isAutoIcon = e.Icon <= 0,
                    isAutoName = string.IsNullOrWhiteSpace(e.Name),
                    isAutoQtExp = e.QtExp < 0,
                    isAvailableNow = e.Enabled && (e.RequiredEventId <= 0 || activeEvents.Contains(e.RequiredEventId)),
                    resolvedNameEn = resolvedEn,
                    resolvedNameJp = resolvedJp,
                    resolvedIconKind = iconKind,
                    resolvedIconDf = iconDf
                };
            })
            .ToList();

        return new { ok = true, categories = cats, items };
    }

    public (bool Ok, object Body) SaveShopItem(GmShopSaveRequest? req)
    {
        if (req is null || req.ShopDf <= 0)
            return (false, new { ok = false, error = "shopDf (>0) is required." });

        if (!ValidShopCategories.Contains(req.CategNo))
            return (false, new { ok = false, error = "categNo must be in 1..12 (locked by master/shop.json)." });

        var exists = _store.Config.ShopCatalog.Any(x => x.ShopDf == req.ShopDf);
        if (req.IsNew && exists)
            return (false, new { ok = false, error = $"Duplicate ShopDF {req.ShopDf}." });

        var rawKind = (req.RewardKind ?? "Item").Trim();
        if (rawKind.Equals("Bundle", StringComparison.OrdinalIgnoreCase)) rawKind = "Pack";
        if (!Enum.TryParse<AoShopRewardKind>(rawKind, ignoreCase: true, out var rewardKind))
            return (false, new { ok = false, error = $"Invalid rewardKind '{req.RewardKind}'. Allowed: Item, Wealth, Pack." });

        if (!Enum.TryParse<AoShopLimitKind>(req.LimitKind ?? "None", ignoreCase: true, out var limitKind))
            return (false, new { ok = false, error = $"Invalid limitKind '{req.LimitKind}'. Allowed: None, Once, Daily, Monthly." });

        var itemsByDf = _master.GetItemMasterLookup().ByDf;
        var wealthByDf = _master.GetWealthMasterLookup();
        var defaultQtyLimit = _store.Config.Global.DefaultQualityLimit;
        var maxQtyLimit = Math.Max(defaultQtyLimit, _store.Config.Global.LimitFloodTargetQualityLimit);

        int effectiveItemDf = req.ItemDf;
        int effectiveCount = req.Count;
        int effectiveQty = req.Qty;
        int effectiveQtExp = req.QtExp;
        int effectiveRewardWealthDf = req.RewardWealthDf;
        int effectiveRewardWealthCnt = req.RewardWealthCnt;

        if (rewardKind == AoShopRewardKind.Wealth)
        {
            if (req.RewardWealthDf <= 0 || !wealthByDf.ContainsKey(req.RewardWealthDf))
                return (false, new { ok = false, error = $"Invalid rewardWealthDf {req.RewardWealthDf}." });
            if (req.RewardWealthCnt < 1)
                return (false, new { ok = false, error = "rewardWealthCnt must be >= 1 for Wealth rewards." });
            effectiveItemDf = 0;
            effectiveCount = 0;
            effectiveQty = 50;
            effectiveQtExp = -1;
        }
        else
        {
            if (req.ItemDf <= 0 || !itemsByDf.TryGetValue(req.ItemDf, out var im))
                return (false, new { ok = false, error = $"Invalid itemDf {req.ItemDf}." });
            if (req.Count is < 1 or > 99)
                return (false, new { ok = false, error = $"count must be in 1..99 for Item/Pack rewards (got {req.Count})." });
            var itemMaxQty = PlayerStateStore.IsEquipCategory(im.Categ) ? maxQtyLimit : defaultQtyLimit;
            if (req.Qty < 1 || req.Qty > itemMaxQty)
                return (false, new { ok = false, error = PlayerStateStore.IsEquipCategory(im.Categ)
                    ? $"Equipment qty must be in 1..{itemMaxQty} (got {req.Qty})."
                    : $"Non-equipment qty must be in 1..{defaultQtyLimit} (got {req.Qty})." });

            if (rewardKind == AoShopRewardKind.Item)
            {
                effectiveRewardWealthDf = 0;
                effectiveRewardWealthCnt = 0;
            }
            else
            {
                if (req.RewardWealthDf <= 0 || !wealthByDf.ContainsKey(req.RewardWealthDf))
                    return (false, new { ok = false, error = $"Invalid rewardWealthDf {req.RewardWealthDf}." });
                if (req.RewardWealthCnt < 1)
                    return (false, new { ok = false, error = "rewardWealthCnt must be >= 1 for Pack rewards." });
            }
        }

        if (req.Icon > 0)
        {
            var iconValid = rewardKind == AoShopRewardKind.Wealth
                ? wealthByDf.ContainsKey(req.Icon)
                : (itemsByDf.ContainsKey(req.Icon) || wealthByDf.ContainsKey(req.Icon));
            if (!iconValid)
                return (false, new { ok = false, error = $"Invalid icon ID {req.Icon} (does not exist in master {(rewardKind == AoShopRewardKind.Wealth ? "wealth" : "item/wealth")})." });
        }

        if (!wealthByDf.ContainsKey(req.PriceWealthDf))
            return (false, new { ok = false, error = $"Invalid priceWealthDf {req.PriceWealthDf}." });
        if (req.PriceAmount < 0)
            return (false, new { ok = false, error = "priceAmount must be >= 0." });
        if (effectiveQtExp < -1)
            return (false, new { ok = false, error = "qtExp must be -1 (auto-compute) or >= 0." });

        int effectiveLimitNum;
        if (limitKind == AoShopLimitKind.None)
        {
            effectiveLimitNum = 0;
        }
        else
        {
            if (req.LimitNum < 1)
                return (false, new { ok = false, error = $"limitNum must be >= 1 when limitKind is {limitKind}." });
            effectiveLimitNum = req.LimitNum;
        }

        if (req.RequiredEventId != 0 && !_store.Config.EventSchedules.Any(e => e.EventId == req.RequiredEventId))
            return (false, new { ok = false, error = $"requiredEventId {req.RequiredEventId} not found in EventSchedule.csv." });

        // Serialize qtExp == -1 as blank "" so LoadShopCatalog auto-computes from Qty!
        var qtExpStr = effectiveQtExp == -1 ? string.Empty : effectiveQtExp.ToString(CultureInfo.InvariantCulture);
        var iconStr = req.Icon <= 0 ? string.Empty : req.Icon.ToString(CultureInfo.InvariantCulture);

        var rowValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["//"] = string.Empty,
            ["ShopDF"] = req.ShopDf.ToString(CultureInfo.InvariantCulture),
            ["CategNo"] = req.CategNo.ToString(CultureInfo.InvariantCulture),
            ["ItemDF"] = effectiveItemDf.ToString(CultureInfo.InvariantCulture),
            ["Icon"] = iconStr,
            ["Name"] = req.Name?.Trim() ?? string.Empty,
            ["Kana"] = req.Kana?.Trim() ?? string.Empty,
            ["Desc"] = req.Desc?.Trim() ?? string.Empty,
            ["Count"] = effectiveCount.ToString(CultureInfo.InvariantCulture),
            ["Qty"] = effectiveQty.ToString(CultureInfo.InvariantCulture),
            ["QtExp"] = qtExpStr,
            ["PriceWealthDF"] = req.PriceWealthDf.ToString(CultureInfo.InvariantCulture),
            ["PriceAmount"] = req.PriceAmount.ToString(CultureInfo.InvariantCulture),
            ["RewardKind"] = rewardKind.ToString(),
            ["RewardWealthDF"] = effectiveRewardWealthDf.ToString(CultureInfo.InvariantCulture),
            ["RewardWealthCnt"] = effectiveRewardWealthCnt.ToString(CultureInfo.InvariantCulture),
            ["LimitKind"] = limitKind.ToString(),
            ["LimitNum"] = effectiveLimitNum.ToString(CultureInfo.InvariantCulture),
            ["Enabled"] = req.Enabled ? "1" : "0",
            ["RequiredEventID"] = req.RequiredEventId.ToString(CultureInfo.InvariantCulture)
        };

        var res = _backups.WriteTableAtomic("ShopCatalog", lines =>
        {
            var headers = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
            var dfIdx = Array.FindIndex(headers, h => h.Equals("ShopDF", StringComparison.OrdinalIgnoreCase));
            var newLine = CsvBackupService.JoinCsvLine(headers.Select(h => rowValues.TryGetValue(h, out var v) ? v : string.Empty));

            var output = new List<string>(lines.Count + 1) { lines[0], lines[1] };
            var replaced = false;
            for (var i = 2; i < lines.Count; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
                var cols = CsvBackupService.SplitCsvLine(line);
                if (dfIdx >= 0 && cols.Count > dfIdx && !cols[0].StartsWith("//", StringComparison.Ordinal) && !cols[0].StartsWith("#", StringComparison.Ordinal)
                    && int.TryParse(cols[dfIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var df)
                    && df == req.ShopDf)
                {
                    output.Add(newLine);
                    replaced = true;
                }
                else
                {
                    output.Add(line);
                }
            }
            if (!replaced) output.Add(newLine);
            return output;
        });

        if (!res.Ok)
            return (false, new { ok = false, error = res.Error ?? "Failed saving ShopCatalog.csv." });

        return (true, new
        {
            ok = true,
            shopDf = req.ShopDf,
            backupFile = res.BackupFiles.FirstOrDefault(),
            reloadCount = res.ReloadCount
        });
    }

    public (bool Ok, object Body) DeleteShopItem(GmShopDeleteRequest? req)
    {
        if (req is null || req.ShopDf <= 0)
            return (false, new { ok = false, error = "shopDf (>0) is required." });

        var found = false;
        var res = _backups.WriteTableAtomic("ShopCatalog", lines =>
        {
            var headers = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
            var dfIdx = Array.FindIndex(headers, h => h.Equals("ShopDF", StringComparison.OrdinalIgnoreCase));
            var output = new List<string>(lines.Count) { lines[0], lines[1] };
            for (var i = 2; i < lines.Count; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
                var cols = CsvBackupService.SplitCsvLine(line);
                if (dfIdx >= 0 && cols.Count > dfIdx && !cols[0].StartsWith("//", StringComparison.Ordinal) && !cols[0].StartsWith("#", StringComparison.Ordinal)
                    && int.TryParse(cols[dfIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var df)
                    && df == req.ShopDf)
                {
                    found = true;
                    continue;
                }
                output.Add(line);
            }
            return output;
        });

        if (!res.Ok)
            return (false, new { ok = false, error = res.Error ?? "Failed deleting from ShopCatalog.csv." });
        if (!found)
            return (false, new { ok = false, error = $"ShopDF {req.ShopDf} not found." });

        return (true, new
        {
            ok = true,
            shopDf = req.ShopDf,
            backupFile = res.BackupFiles.FirstOrDefault(),
            reloadCount = res.ReloadCount
        });
    }

    public object GetGacha()
    {
        var itemsByDf = _master.GetItemMasterLookup().ByDf;
        var charasByDf = _master.GetCharaMasterLookup().CharasByDf;
        var skillsById = _master.GetSkillMasterLookup().ById;

        var banners = _store.Config.GachaBanners
            .OrderBy(b => b.CategoryNo)
            .ThenBy(b => b.GachaDf)
            .Select(b =>
            {
                var sells = AlchemyAndShopService.ResolveGachaSellOptions(b);
                var isUrl = b.BannerImg.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                            || b.BannerImg.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                var servable = isUrl ? !b.BannerImg.Contains('?') : _assets.HasServableGachaBanner(b.BannerImg);
                var (nameEn, nameJp) = Bilingual($"SRV_GACHA_{b.GachaDf}_NAME", b.Name);
                var (descEn, descJp) = Bilingual($"SRV_GACHA_{b.GachaDf}_DESC", b.Desc);
                return new
                {
                    categoryNo = b.CategoryNo,
                    categoryName = b.CategoryName,
                    gachaDf = b.GachaDf,
                    categ = b.Categ,
                    icon = b.Icon,
                    img = b.Img,
                    name = b.Name,
                    nameEn,
                    nameJp,
                    desc = b.Desc,
                    descEn,
                    descJp,
                    bannerImg = b.BannerImg,
                    bannerServable = servable,
                    priceWealthDf = (int)b.PriceWealthDf,
                    price1 = b.Price1,
                    price10 = b.Price10,
                    priceP = b.PriceP,
                    sellId = b.SellId,
                    sellGrpId = b.SellGrpId,
                    lotCount = b.LotCount,
                    dispOrder = b.DispOrder,
                    sellOptions = sells.Select(s => new
                    {
                        sellId = s.SellId,
                        sellGrpId = s.SellGrpId,
                        wealthDf = s.WealthDf,
                        wealthCnt = s.WealthCnt,
                        lotCount = s.LotCount
                    }).ToList(),
                    tutorialOnly = b.TutorialOnly,
                    enabled = b.Enabled,
                    guaranteedMinGrade = b.GuaranteedMinGrade,
                    isProtectedTutorial = b.GachaDf == 10000
                };
            })
            .ToList();

        var poolsByGacha = new Dictionary<string, object>();
        foreach (var grp in _store.Config.GachaPools.GroupBy(p => p.GachaDf).OrderBy(g => g.Key))
        {
            var totalWeight = grp.Sum(p => Math.Max(0, p.Weight));
            poolsByGacha[grp.Key.ToString(CultureInfo.InvariantCulture)] = grp.Select(p =>
            {
                string en, jp;
                if (p.EntryKind == AoGachaEntryKind.Chara)
                {
                    var fb = charasByDf.TryGetValue(p.ItemDf, out var cm) ? cm.Name : $"Chara {p.ItemDf}";
                    (en, jp) = Bilingual($"MST_chara_{p.ItemDf}_NAME", fb);
                }
                else
                {
                    var fb = itemsByDf.TryGetValue(p.ItemDf, out var im) ? im.Name : $"Item {p.ItemDf}";
                    (en, jp) = Bilingual($"MST_item_{p.ItemDf}_NAME", fb);
                }
                var trtEn = string.Empty;
                var trtJp = string.Empty;
                if (p.TraitId > 0)
                {
                    var skFb = skillsById.TryGetValue(p.TraitId, out var sk) ? sk.Name : $"Trait {p.TraitId}";
                    (trtEn, trtJp) = Bilingual($"MST_skill_{p.TraitId}_name", skFb);
                }
                return new
                {
                    gachaDf = p.GachaDf,
                    itemDf = p.ItemDf,
                    entryKind = p.EntryKind.ToString(),
                    nameEn = en,
                    nameJp = jp,
                    weight = p.Weight,
                    ratePct = totalWeight > 0 ? Math.Round(p.Weight * 100.0 / totalWeight, 3) : 0.0,
                    qty = p.Qty,
                    qtExp = p.QtExp,
                    grade = p.Grade,
                    lv = p.Lv,
                    traitId = p.TraitId,
                    traitEn = trtEn,
                    traitJp = trtJp,
                    isPickup = p.IsPickup
                };
            }).ToList();
        }

        var availableBanners = _assets.GetGachaBannerCatalog()
            .Select(x => new { name = x.Name, source = x.Source, servable = x.Servable })
            .ToList();

        return new
        {
            ok = true,
            banners,
            poolsByGachaDf = poolsByGacha,
            availableBanners
        };
    }

    public (bool Ok, object Body) SaveGachaBanner(GmGachaBannerSaveRequest? req)
    {
        if (req is null || req.GachaDf <= 0)
            return (false, new { ok = false, error = "gachaDf (>0) is required." });

        // Protect Tutorial Banner 10000
        if (req.GachaDf == 10000 && (!req.Enabled || !req.TutorialOnly))
            return (false, new { ok = false, error = "Tutorial banner GachaDF=10000 is protected: enabled and tutorialOnly must remain true." });

        var exists = _store.Config.GachaBanners.Any(b => b.GachaDf == req.GachaDf);
        if (req.IsNew && exists)
            return (false, new { ok = false, error = $"Duplicate GachaDF {req.GachaDf}." });

        if (req.GuaranteedMinGrade is < 1 or > 5)
            return (false, new { ok = false, error = "guaranteedMinGrade must be in 1..5." });

        var wealthByDf = _master.GetWealthMasterLookup();
        if (!wealthByDf.ContainsKey(req.PriceWealthDf))
            return (false, new { ok = false, error = $"Invalid priceWealthDf {req.PriceWealthDf}." });

        var sells = req.SellOptions ?? [];
        if (sells.Count == 0)
            return (false, new { ok = false, error = "sellOptions must contain at least 1 valid entry." });

        foreach (var opt in sells)
        {
            if (opt.SellId <= 0)
                return (false, new { ok = false, error = "Every sellOption requires sellId > 0." });
            if (!wealthByDf.ContainsKey(opt.WealthDf))
                return (false, new { ok = false, error = $"Invalid sellOption wealthDf {opt.WealthDf}." });
            if (opt.WealthCnt < 0)
                return (false, new { ok = false, error = "sellOption wealthCnt must be >= 0." });
            if (opt.LotCount is not (1 or 10))
                return (false, new { ok = false, error = $"sellOption lotCount must be 1 or 10 (got {opt.LotCount})." });
        }

        var bannerImg = (req.BannerImg ?? string.Empty).Trim();
        var warnings = new List<string>();
        var isUrl = bannerImg.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || bannerImg.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (isUrl && bannerImg.Contains('?'))
            return (false, new { ok = false, error = "bannerImg HTTP URL must not contain query strings ('?') per Pitfall #42." });
        if (!isUrl && !_assets.HasServableGachaBanner(bannerImg))
            warnings.Add($"BannerImg '{bannerImg}' is not currently served in CustomBundles/Caches and will display a blank spinner on client.");
        if (!_store.Config.GachaPools.Any(p => p.GachaDf == req.GachaDf))
            warnings.Add("Banner has an empty pool — add at least 1 pool entry before enabling.");

        var sellsSpec = string.Join("|", sells.Select(s => $"{s.SellId}:{s.SellGrpId}:{s.WealthDf}:{s.WealthCnt}:{s.LotCount}"));
        var priceWealthEnum = ((AoWealthType)req.PriceWealthDf).ToString();
        var firstSell = sells[0];
        var opt1 = sells.FirstOrDefault(s => s.LotCount == 1);
        var opt10 = sells.FirstOrDefault(s => s.LotCount == 10);
        var syncedPrice1 = opt1?.WealthCnt ?? Math.Max(0, req.Price1);
        var syncedPrice10 = opt10?.WealthCnt ?? Math.Max(0, req.Price10);

        var rowValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["//"] = string.Empty,
            ["CategoryNo"] = Math.Max(1, req.CategoryNo).ToString(CultureInfo.InvariantCulture),
            ["CategoryName"] = req.CategoryName?.Trim() ?? string.Empty,
            ["GachaDF"] = req.GachaDf.ToString(CultureInfo.InvariantCulture),
            ["Categ"] = Math.Max(1, req.Categ).ToString(CultureInfo.InvariantCulture),
            ["Icon"] = Math.Max(1, req.Icon).ToString(CultureInfo.InvariantCulture),
            ["Img"] = req.Img?.Trim() ?? string.Empty,
            ["Name"] = req.Name?.Trim() ?? string.Empty,
            ["Desc"] = req.Desc?.Trim() ?? string.Empty,
            ["BannerImg"] = bannerImg,
            ["PriceWealthDF"] = priceWealthEnum,
            ["Price1"] = syncedPrice1.ToString(CultureInfo.InvariantCulture),
            ["Price10"] = syncedPrice10.ToString(CultureInfo.InvariantCulture),
            ["PriceP"] = Math.Max(0, req.PriceP).ToString(CultureInfo.InvariantCulture),
            ["SellID"] = (req.SellId > 0 ? req.SellId : firstSell.SellId).ToString(CultureInfo.InvariantCulture),
            ["SellGrpID"] = (req.SellGrpId > 0 ? req.SellGrpId : firstSell.SellGrpId).ToString(CultureInfo.InvariantCulture),
            ["LotCount"] = (firstSell.LotCount is 1 or 10 ? firstSell.LotCount : 1).ToString(CultureInfo.InvariantCulture),
            ["DispOrder"] = string.IsNullOrWhiteSpace(req.DispOrder) ? "1" : req.DispOrder.Trim(),
            ["SellOptions"] = sellsSpec,
            ["TutorialOnly"] = req.TutorialOnly ? "1" : "0",
            ["Enabled"] = req.Enabled ? "1" : "0",
            ["GuaranteedMinGrade"] = req.GuaranteedMinGrade.ToString(CultureInfo.InvariantCulture)
        };

        var res = _backups.WriteTableAtomic("GachaBanner", lines =>
        {
            var headers = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
            var dfIdx = Array.FindIndex(headers, h => h.Equals("GachaDF", StringComparison.OrdinalIgnoreCase));
            var newLine = CsvBackupService.JoinCsvLine(headers.Select(h => rowValues.TryGetValue(h, out var v) ? v : string.Empty));

            var output = new List<string>(lines.Count + 1) { lines[0], lines[1] };
            var replaced = false;
            for (var i = 2; i < lines.Count; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
                var cols = CsvBackupService.SplitCsvLine(line);
                if (dfIdx >= 0 && cols.Count > dfIdx && !cols[0].StartsWith("//", StringComparison.Ordinal) && !cols[0].StartsWith("#", StringComparison.Ordinal)
                    && int.TryParse(cols[dfIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var df)
                    && df == req.GachaDf)
                {
                    output.Add(newLine);
                    replaced = true;
                }
                else
                {
                    output.Add(line);
                }
            }
            if (!replaced) output.Add(newLine);
            return output;
        });

        if (!res.Ok)
            return (false, new { ok = false, error = res.Error ?? "Failed saving GachaBanner.csv." });

        return (true, new
        {
            ok = true,
            gachaDf = req.GachaDf,
            warnings,
            backupFile = res.BackupFiles.FirstOrDefault(),
            reloadCount = res.ReloadCount
        });
    }

    public (bool Ok, object Body) DeleteGachaBanner(GmGachaBannerDeleteRequest? req)
    {
        if (req is null || req.GachaDf <= 0)
            return (false, new { ok = false, error = "gachaDf (>0) is required." });
        if (req.GachaDf == 10000)
            return (false, new { ok = false, error = "Tutorial banner 10000 is protected and cannot be deleted." });

        var mutations = new List<(string Stem, Func<List<string>, List<string>> Build)>
        {
            ("GachaBanner", lines =>
            {
                var headers = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
                var dfIdx = Array.FindIndex(headers, h => h.Equals("GachaDF", StringComparison.OrdinalIgnoreCase));
                var output = new List<string>(lines.Count) { lines[0], lines[1] };
                for (var i = 2; i < lines.Count; i++)
                {
                    var line = lines[i];
                    if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
                    var cols = CsvBackupService.SplitCsvLine(line);
                    if (dfIdx >= 0 && cols.Count > dfIdx && !cols[0].StartsWith("//", StringComparison.Ordinal) && !cols[0].StartsWith("#", StringComparison.Ordinal)
                        && int.TryParse(cols[dfIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var df)
                        && df == req.GachaDf)
                    {
                        continue;
                    }
                    output.Add(line);
                }
                return output;
            })
        };

        if (req.DeletePool)
        {
            mutations.Add(("GachaPool", lines =>
            {
                var headers = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
                var dfIdx = Array.FindIndex(headers, h => h.Equals("GachaDF", StringComparison.OrdinalIgnoreCase));
                var output = new List<string>(lines.Count) { lines[0], lines[1] };
                for (var i = 2; i < lines.Count; i++)
                {
                    var line = lines[i];
                    if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
                    var cols = CsvBackupService.SplitCsvLine(line);
                    if (dfIdx >= 0 && cols.Count > dfIdx && !cols[0].StartsWith("//", StringComparison.Ordinal) && !cols[0].StartsWith("#", StringComparison.Ordinal)
                        && int.TryParse(cols[dfIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var df)
                        && df == req.GachaDf)
                    {
                        continue;
                    }
                    output.Add(line);
                }
                return output;
            }));
        }

        if (!_store.Config.GachaBanners.Any(b => b.GachaDf == req.GachaDf))
            return (false, new { ok = false, error = $"GachaDF {req.GachaDf} not found." });

        var res = _backups.WriteTablesAtomic(mutations);
        if (!res.Ok)
            return (false, new { ok = false, error = res.Error ?? "Failed deleting Gacha banner." });

        return (true, new
        {
            ok = true,
            gachaDf = req.GachaDf,
            backupFiles = res.BackupFiles,
            reloadCount = res.ReloadCount
        });
    }

    public (bool Ok, object Body) SaveGachaPool(GmGachaPoolSaveRequest? req)
    {
        if (req is null || req.GachaDf <= 0)
            return (false, new { ok = false, error = "gachaDf (>0) is required." });

        if (!_store.Config.GachaBanners.Any(b => b.GachaDf == req.GachaDf))
            return (false, new { ok = false, error = $"GachaDF {req.GachaDf} does not exist in GachaBanner.csv." });

        var entries = req.Entries ?? [];
        if (entries.Count == 0)
            return (false, new { ok = false, error = "Pool entries cannot be empty (protects banner / Tutorial 10000 from empty rolls)." });

        var itemsByDf = _master.GetItemMasterLookup().ByDf;
        var charasByDf = _master.GetCharaMasterLookup().CharasByDf;
        var maxQtyLimit = Math.Max(_store.Config.Global.DefaultQualityLimit, _store.Config.Global.LimitFloodTargetQualityLimit);

        var totalWeight = 0;
        var normalized = new List<GachaPoolRow>(entries.Count);
        foreach (var e in entries)
        {
            if (e is null) return (false, new { ok = false, error = "Null pool entry." });
            if (e.Weight <= 0)
                return (false, new { ok = false, error = $"Every pool entry requires weight > 0 (got {e.Weight} for DF {e.ItemDf})." });
            if (!Enum.TryParse<AoGachaEntryKind>(e.EntryKind ?? "Item", ignoreCase: true, out var entryKind))
                return (false, new { ok = false, error = $"Invalid entryKind '{e.EntryKind}'. Allowed: Item, Chara." });

            if (entryKind == AoGachaEntryKind.Chara)
            {
                if (!charasByDf.TryGetValue(e.ItemDf, out var cm) || !cm.IsGachaRecruitable)
                    return (false, new { ok = false, error = $"Character DF {e.ItemDf} is not Gacha-recruitable (DF=1,2,8,9 and NPCs are blocked)." });
                if (e.Grade is < 2 or > 5)
                    return (false, new { ok = false, error = $"Character grade must be in 2..5 (got {e.Grade} for DF {e.ItemDf})." });
                if (e.Lv is < 1 or > 100)
                    return (false, new { ok = false, error = $"Character lv must be in 1..100 (got {e.Lv} for DF {e.ItemDf})." });
                normalized.Add(new GachaPoolRow(req.GachaDf, e.ItemDf, e.Weight, 0, 0, e.Grade, e.Lv, 0, e.IsPickup, entryKind));
            }
            else
            {
                if (e.Grade is < 1 or > 5)
                    return (false, new { ok = false, error = $"grade must be in 1..5 (got {e.Grade})." });
                if (e.Lv < 1)
                    return (false, new { ok = false, error = $"lv must be >= 1 (got {e.Lv})." });
                if (!itemsByDf.TryGetValue(e.ItemDf, out var im))
                    return (false, new { ok = false, error = $"Invalid item DF {e.ItemDf}." });
                if (!PlayerStateStore.IsEquipCategory(im.Categ))
                    return (false, new { ok = false, error = $"GachaPool Item entries must be equipment (CATEG 20..49); DF {e.ItemDf} has CATEG={im.Categ}." });
                var qty = e.Qty <= 0 ? 50 : e.Qty;
                if (qty < 1 || qty > maxQtyLimit)
                    return (false, new { ok = false, error = $"Item qty must be in 1..{maxQtyLimit} (got {qty})." });
                if (e.TraitId != 0 && !_master.IsValidTraitForItem(e.TraitId, im.Categ, im.Df))
                    return (false, new { ok = false, error = $"Invalid or incompatible traitId {e.TraitId} for equipment DF {im.Df}." });
                var resolvedQtExp = e.QtExp > 0 ? e.QtExp : EnhanceService.ComputeQualityExp(qty, _store.Config);
                normalized.Add(new GachaPoolRow(req.GachaDf, e.ItemDf, e.Weight, qty, resolvedQtExp, e.Grade, e.Lv, e.TraitId, e.IsPickup, entryKind));
            }
            totalWeight += e.Weight;
        }

        if (totalWeight <= 0)
            return (false, new { ok = false, error = "Total pool weight must be > 0." });

        var res = _backups.WriteTableAtomic("GachaPool", lines =>
        {
            var headers = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
            var dfIdx = Array.FindIndex(headers, h => h.Equals("GachaDF", StringComparison.OrdinalIgnoreCase));
            var output = new List<string>(lines.Count + normalized.Count) { lines[0], lines[1] };

            for (var i = 2; i < lines.Count; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
                var cols = CsvBackupService.SplitCsvLine(line);
                if (dfIdx >= 0 && cols.Count > dfIdx && !cols[0].StartsWith("//", StringComparison.Ordinal) && !cols[0].StartsWith("#", StringComparison.Ordinal)
                    && int.TryParse(cols[dfIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var df)
                    && df == req.GachaDf)
                {
                    continue;
                }
                output.Add(line);
            }

            foreach (var p in normalized)
            {
                var vals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["//"] = string.Empty,
                    ["GachaDF"] = p.GachaDf.ToString(CultureInfo.InvariantCulture),
                    ["ItemDF"] = p.ItemDf.ToString(CultureInfo.InvariantCulture),
                    ["Weight"] = p.Weight.ToString(CultureInfo.InvariantCulture),
                    ["Qty"] = p.Qty.ToString(CultureInfo.InvariantCulture),
                    ["QtExp"] = p.QtExp.ToString(CultureInfo.InvariantCulture),
                    ["Grade"] = p.Grade.ToString(CultureInfo.InvariantCulture),
                    ["Lv"] = p.Lv.ToString(CultureInfo.InvariantCulture),
                    ["TraitID"] = p.TraitId.ToString(CultureInfo.InvariantCulture),
                    ["IsPickup"] = p.IsPickup ? "1" : "0",
                    ["EntryKind"] = p.EntryKind.ToString()
                };
                output.Add(CsvBackupService.JoinCsvLine(headers.Select(h => vals.TryGetValue(h, out var v) ? v : string.Empty)));
            }
            return output;
        });

        if (!res.Ok)
            return (false, new { ok = false, error = res.Error ?? "Failed saving GachaPool.csv." });

        return (true, new
        {
            ok = true,
            gachaDf = req.GachaDf,
            entryCount = normalized.Count,
            totalWeight,
            backupFile = res.BackupFiles.FirstOrDefault(),
            reloadCount = res.ReloadCount
        });
    }

    public object GetBackups(string? table = null) => new
    {
        ok = true,
        backupDir = "config/backups",
        backups = _backups.ListBackups(table).Select(b => new
        {
            fileName = b.FileName,
            tableName = b.TableName,
            createdUtc = b.CreatedUtc,
            sizeBytes = b.SizeBytes
        }).ToList()
    };

    public (bool Ok, object Body) RestoreBackup(GmBackupRestoreRequest? req)
    {
        var (ok, tableName, preRestoreBackup, reloadCount, error) = _backups.RestoreBackup(req?.FileName);
        if (!ok)
            return (false, new { ok = false, error = error ?? "Restore failed." });
        return (true, new
        {
            ok = true,
            tableName,
            restoredFrom = req!.FileName!.Trim(),
            preRestoreBackup,
            reloadCount
        });
    }
}
