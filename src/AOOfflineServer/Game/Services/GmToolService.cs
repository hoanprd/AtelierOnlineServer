using System.Globalization;
using System.Text.Json;
using AOOfflineServer.Assets;
using AOOfflineServer.Config;
using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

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

    public GmOverviewResponse GetOverview(string listenUrl, int catchAllCount)
    {
        var accounts = _db.ListAccounts();
        var (online, idle) = _presence.CountPresence(accounts);
        var activeEvents = _event.GetActiveEvents();

        return new GmOverviewResponse
        {
            Ok = true,
            ServerTimeJst = GmPresenceService.ToJstString(DateTime.UtcNow),
            UptimeSeconds = _presence.GetUptimeSeconds(),
            ListenUrl = listenUrl,
            Language = _loc.ActiveLanguage,
            ClientVersion = _clientVersion,
            DbPath = Path.GetFileName(_db.DbPath),
            DbSizeBytes = _db.GetDatabaseFileSizeBytes(),
            SchemaVersion = _db.GetSchemaVersion(),
            JournalMode = _db.GetJournalMode(),
            ConfigMode = _store.Config.SourceMode,
            LoadedTables = _store.Config.LoadedTableCount,
            ConfigReloadCount = _store.ConfigStore.ReloadCount,
            ConfigLastError = _store.ConfigStore.LastError,
            BackupCount = _backups.CountBackups(),
            CatchAllCount = catchAllCount,
            AssetCacheFiles = _assets.LocalCacheFileCount,
            CustomBundles = _assets.CustomBundleCount,
            EnObbBundles = _assets.EnObbWhitelistCount,
            AccountsTotal = accounts.Count,
            AccountsOnline = online,
            AccountsIdle = idle,
            ActiveAccountId = _db.GetActivePlayerId(),
            ActiveEventsCount = activeEvents.Count,
            ActiveAdventEventId = _event.GetActiveAdventEventId(),
            GmIconsPackReady = _icons.IsReady,
            GmIconsCount = _icons.IconCount
        };
    }

    public GmRequestsResponse GetRequests(int limit = 100) => new()
    {
        Ok = true,
        Items = _presence.GetRecentRequests(limit).Select(r => new GmRequestLogEntry
        {
            Seq = r.Seq,
            TimestampJst = r.TimestampJst,
            Method = r.Method,
            Path = r.Path,
            PlayerId = r.PlayerId,
            PlayerName = r.PlayerName,
            StatusCode = r.StatusCode,
            ElapsedMs = r.ElapsedMs,
            IsCatchAll = r.IsCatchAll
        }).ToList()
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

    public GmCatalogResponse GetCatalog(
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

        var rows = new List<GmCatalogItem>();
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

                rows.Add(new GmCatalogItem
                {
                    Kind = "item",
                    Df = it.Df,
                    Categ = it.Categ,
                    CategName = catName,
                    NameEn = nameEn,
                    NameJp = nameJp,
                    DescEn = descEn,
                    DescJp = descJp,
                    IconUrl = $"/admin/gm/icons/item/{it.Df}.png",
                    Extra = new GmCatalogExtra
                    {
                        Craftable = it.RecipeMaterials.Length > 0,
                        IsEquip = isEquip,
                        MaxQty = isEquip ? maxQtyLimit : defaultQtyLimit,
                        Rarity = it.Rar,
                        EquipValid = false,
                        ExcWealthDf = 0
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

                rows.Add(new GmCatalogItem
                {
                    Kind = "wealth",
                    Df = w.Df,
                    Categ = w.Categ,
                    CategName = catName,
                    NameEn = nameEn,
                    NameJp = nameJp,
                    DescEn = descEn,
                    DescJp = descJp,
                    IconUrl = $"/admin/gm/icons/wealth/{w.Df}.png",
                    Extra = new GmCatalogExtra
                    {
                        Craftable = false,
                        MaxQty = 0,
                        Rarity = 0,
                        EquipValid = false,
                        ExcWealthDf = 0,
                        IconId = w.Icon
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

                rows.Add(new GmCatalogItem
                {
                    Kind = "chara",
                    Df = c.Df,
                    Categ = c.Categ,
                    CategName = catName,
                    NameEn = nameEn,
                    NameJp = nameJp,
                    DescEn = descEn,
                    DescJp = descJp,
                    IconUrl = $"/admin/gm/icons/chara/{c.Df}.png",
                    Extra = new GmCatalogExtra
                    {
                        Craftable = false,
                        MaxQty = 0,
                        Rarity = c.MaxGrade,
                        EquipValid = false,
                        ExcWealthDf = c.ExcWealthDf,
                        GachaRecruitable = c.IsGachaRecruitable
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

                rows.Add(new GmCatalogItem
                {
                    Kind = "trait",
                    Df = sk.Id,
                    Categ = sk.Category,
                    CategName = catName,
                    NameEn = nameEn,
                    NameJp = nameJp,
                    DescEn = descEn,
                    DescJp = descJp,
                    IconUrl = string.Empty,
                    Extra = new GmCatalogExtra
                    {
                        Craftable = false,
                        MaxQty = 0,
                        Rarity = sk.Rarity,
                        EquipValid = equipValid,
                        InventoryKind = sk.InventoryKind,
                        ExcWealthDf = 0,
                        SkillLv = sk.SkillLv
                    }
                });
            }
        }

        var total = rows.Count;
        var page = rows.Skip(safeOffset).Take(safeLimit).ToList();
        return new GmCatalogResponse
        {
            Ok = true,
            Kind = normKind,
            Total = total,
            Offset = safeOffset,
            Limit = safeLimit,
            Items = page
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

    public GmAccountsResponse ListAccounts()
    {
        var activeId = _db.GetActivePlayerId();
        var summaries = _db.ListAccounts();
        var results = new List<GmAccountListItem>(summaries.Count);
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
            results.Add(new GmAccountListItem
            {
                Id = sum.Id,
                Code = sum.Code,
                Label = sum.Label,
                Name = sum.Name,
                Gender = sum.Gender,
                IsActive = sum.Id == activeId,
                Presence = presence.Status,
                LastSeenJst = presence.LastSeenJst,
                LastEndpoint = presence.LastEndpoint,
                Cole = cole,
                Ether = ether,
                AlchemyLv = alchemyLv,
                CharaCount = charaCnt,
                PresentCount = presentCnt,
                ClearedQuests = cleared,
                MainChapter = sum.MainChapter,
                UpdatedAt = sum.UpdatedAt
            });
        }

        return new GmAccountsResponse
        {
            Ok = true,
            ActiveAccountId = activeId,
            Accounts = results
        };
    }

    public GmAccountDetailResponse? GetAccountDetail(long id)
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

        GmInventoryItem MapInvItem(InventoryInfoData it)
        {
            var (en, jp) = ItemNames(it.DF);
            var (ten, tjp) = TraitNames(it.TRT);
            return new GmInventoryItem
            {
                Id = it.ID,
                Df = it.DF,
                Categ = it.CATEG,
                NameEn = en,
                NameJp = jp,
                Qty = it.QTY,
                Qua = it.QUA,
                Lv = it.STT?.LV ?? 1,
                Trt = it.TRT,
                TraitEn = ten,
                TraitJp = tjp,
                Ec = it.EC,
                Hld = it.HLD
            };
        }

        lock (_store.GetPlayerLock(acc.Id))
        {
            // Strict read-only snapshot (never mutates DB or triggers migrations/Presence updates).
            var s = _store.TryReadStateReadOnlyLocked(acc);
            if (s is null)
            {
                return new GmAccountDetailResponse
                {
                    Ok = true,
                    Account = new GmAccountDetailHeader
                    {
                        Id = acc.Id,
                        Code = acc.Code,
                        Label = acc.Label,
                        Name = acc.Name,
                        Gender = acc.Gender,
                        IsActive = acc.Id == activeId,
                        Presence = presence.Status,
                        LastSeenJst = presence.LastSeenJst,
                        CreatedAt = acc.CreatedAt,
                        UpdatedAt = acc.UpdatedAt
                    },
                    Summary = new GmAccountSummary
                    {
                        AlchemyLv = 1,
                        AlchemyExp = 0,
                        RckCount = 0,
                        RckMax = _store.Config.Global.RucksackSize,
                        ConCount = 0,
                        ConMax = _store.Config.Global.ContainerSize,
                        ClearedQuests = 0,
                        ActiveQuests = 0,
                        UnlockedRecipes = 0,
                        BattleWins = 0,
                        TotalKills = 0
                    },
                    Wealth = [],
                    PartyFormation = [],
                    Characters = [],
                    Inventory = new GmInventorySnapshot(),
                    Presents = []
                };
            }

            var wealthRows = (s.Wealth?.LIST ?? [])
                .OrderBy(w => w.DF)
                .Select(w =>
                {
                    var (en, jp) = WealthNames(w.DF);
                    var free = w.CHG?.GVN ?? 0;
                    var paid = w.CHG?.PRC ?? 0;
                    return new GmWealthEntry { Df = w.DF, NameEn = en, NameJp = jp, Free = free, Paid = paid, Total = free + paid };
                })
                .ToList();

            var mmbList = s.Party?.MMB ?? [];
            var frmRows = (s.Party?.FRM ?? [])
                .OrderBy(f => f.NO)
                .Select(f =>
                {
                    var mmb = mmbList.FirstOrDefault(m => m.DF == f.DF);
                    var (en, jp) = CharaNames(f.DF, mmb?.NA ?? string.Empty);
                    return new GmPartyFormationEntry { No = f.NO, Df = f.DF, NameEn = en, NameJp = jp };
                })
                .ToList();

            var charRows = mmbList
                .OrderBy(m => m.DF)
                .Select(m =>
                {
                    var (en, jp) = CharaNames(m.DF, m.NA);
                    var rt = m.ROLE?.ROLETYPE ?? 0;
                    return new GmCharacterEntry
                    {
                        Df = m.DF,
                        NameEn = en,
                        NameJp = jp,
                        Lv = m.LV,
                        LvCap = m.LVCAP,
                        Grd = m.GRD,
                        Exp = m.EXP,
                        RoleType = rt,
                        RoleLabel = RoleLabel(rt),
                        HuntFid = m.ROLE?.FID ?? 0,
                        Equipped = new GmEquippedInfo
                        {
                            Wr = m.EQU?.WR ?? 0,
                            Wl = m.EQU?.WL ?? 0,
                            Hd = m.EQU?.HD ?? 0,
                            Bd = m.EQU?.BD ?? 0,
                            Ac = (m.EQU?.AC ?? []).OrderBy(a => a.NO).Select(a => a.ID).ToList()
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
                        return new GmPresentEntry
                        {
                            Id = p.ID, Ttl = p.TTL, Msg = p.MSG, Icon = p.ICON, Snd = p.SND, Epr = p.EPR,
                            Kind = "item", Df = it.DF, NameEn = en, NameJp = jp, Cnt = it.CNT, Qty = it.QTY,
                            Trt = it.TRT, TraitEn = ten, TraitJp = tjp
                        };
                    }
                    if (hasWth)
                    {
                        var w = p.WTH![0];
                        var (en, jp) = WealthNames(w.DF);
                        return new GmPresentEntry
                        {
                            Id = p.ID, Ttl = p.TTL, Msg = p.MSG, Icon = p.ICON, Snd = p.SND, Epr = p.EPR,
                            Kind = "wealth", Df = w.DF, NameEn = en, NameJp = jp, Cnt = w.CNT, Qty = 0,
                            Trt = 0, TraitEn = string.Empty, TraitJp = string.Empty
                        };
                    }
                    return new GmPresentEntry
                    {
                        Id = p.ID, Ttl = p.TTL, Msg = p.MSG, Icon = p.ICON, Snd = p.SND, Epr = p.EPR,
                        Kind = "unknown", Df = 0, NameEn = p.TTL, NameJp = p.TTL, Cnt = 0, Qty = 0,
                        Trt = 0, TraitEn = string.Empty, TraitJp = string.Empty
                    };
                })
                .ToList();

            var rck = (s.Inventory?.RCK ?? []).Select(MapInvItem).ToList();
            var con = (s.Inventory?.CON ?? []).Select(MapInvItem).ToList();
            var equ = (s.Inventory?.EQU ?? []).Select(MapInvItem).ToList();
            var cos = (s.Inventory?.CD_EQU ?? []).Select(c =>
            {
                var (en, jp) = ItemNames(c.DF);
                return new GmInventoryItem { Id = c.ID, Df = c.DF, Categ = c.CATEG, NameEn = en, NameJp = jp };
            }).ToList();

            return new GmAccountDetailResponse
            {
                Ok = true,
                Account = new GmAccountDetailHeader
                {
                    Id = acc.Id,
                    Code = acc.Code,
                    Label = acc.Label,
                    Name = acc.Name,
                    Gender = acc.Gender,
                    IsActive = acc.Id == activeId,
                    Presence = presence.Status,
                    LastSeenJst = presence.LastSeenJst,
                    CreatedAt = acc.CreatedAt,
                    UpdatedAt = acc.UpdatedAt
                },
                Summary = new GmAccountSummary
                {
                    AlchemyLv = s.Alchemy?.LV ?? 1,
                    AlchemyExp = s.Alchemy?.EXN ?? 0,
                    RckCount = rck.Count,
                    RckMax = _store.GetEffectiveRucksackSize(s),
                    ConCount = con.Count,
                    ConMax = _store.GetEffectiveContainerSize(s),
                    ClearedQuests = s.ClearedQuestDfs?.Count ?? 0,
                    ActiveQuests = (s.Quests ?? []).Count(q => q.STT is 2 or 3),
                    UnlockedRecipes = s.Recipes?.Count ?? 0,
                    BattleWins = s.Stats?.BattleWinCount ?? 0,
                    TotalKills = s.Stats?.TotalKillCount ?? 0
                },
                Wealth = wealthRows,
                PartyFormation = frmRows,
                Characters = charRows,
                Inventory = new GmInventorySnapshot { Rck = rck, Con = con, Equ = equ, Cos = cos },
                Presents = presents
            };
        }
    }

    public (bool Ok, GmMailSendResponse Body) SendMail(GmMailSendRequest? req)
    {
        static (bool, GmMailSendResponse) Fail(string err) => (false, new GmMailSendResponse { Ok = false, Error = err });

        if (req is null) return Fail("Request body is required.");

        var mode = (req.TargetMode ?? "single").Trim().ToLowerInvariant();
        if (mode is not ("single" or "all"))
            return Fail("targetMode must be 'single' or 'all'.");

        var title = (req.Title ?? string.Empty).Trim();
        if (title.Length is < 1 or > 60)
            return Fail("title must be between 1 and 60 characters.");

        var message = (req.Message ?? string.Empty).Trim();
        if (message.Length > 160)
            return Fail("message must not exceed 160 characters.");

        var expireDays = Math.Clamp(req.ExpireDays, 1, 365);

        var attachments = req.Attachments ?? [];
        if (attachments.Count is < 1 or > 20)
            return Fail("attachments must contain 1 to 20 entries.");

        var itemsByDf = _master.GetItemMasterLookup().ByDf;
        var wealthByDf = _master.GetWealthMasterLookup();
        var (_, knownWealthDfs) = _master.GetWealthNameLookup();

        var normalizedAtts = new List<GmMailAttachmentRequest>(attachments.Count);
        foreach (var att in attachments)
        {
            if (att is null) return Fail("Null attachment entry.");
            var kind = (att.Kind ?? string.Empty).Trim().ToLowerInvariant();
            if (kind == "chara")
                return Fail("Character attachments (kind='chara') are not supported via Present Box mail (D3=P1).");

            if (kind == "item")
            {
                if (!itemsByDf.TryGetValue(att.Df, out var im))
                    return Fail($"Invalid item DF: {att.Df}");
                if (att.Cnt is < 1 or > 99)
                    return Fail($"Item count must be 1..99 (got {att.Cnt} for DF {att.Df}).");
                var defaultQtyLimit = _store.Config.Global.DefaultQualityLimit;
                var maxQtyLimit = PlayerStateStore.IsEquipCategory(im.Categ)
                    ? Math.Max(defaultQtyLimit, _store.Config.Global.LimitFloodTargetQualityLimit)
                    : defaultQtyLimit;
                var qty = att.Qty <= 0 ? 50 : att.Qty;
                if (qty < 1 || qty > maxQtyLimit)
                    return Fail(PlayerStateStore.IsEquipCategory(im.Categ)
                        ? $"Equipment qty must be 1..{maxQtyLimit} (got {qty} for DF {att.Df})."
                        : $"Non-equipment items cannot exceed Quality {defaultQtyLimit} (got {qty} for DF {att.Df}).");
                if (att.Trt != 0 && !_master.IsValidTraitForItem(att.Trt, im.Categ, im.Df))
                    return Fail($"Invalid or incompatible trait ID (TRT={att.Trt}) for item DF={att.Df} (CATEG={im.Categ}).");
                normalizedAtts.Add(new GmMailAttachmentRequest { Kind = "item", Df = att.Df, Cnt = att.Cnt, Qty = qty, Trt = att.Trt });
            }
            else if (kind == "wealth")
            {
                if (!wealthByDf.ContainsKey(att.Df))
                    return Fail($"Invalid wealth DF: {att.Df}");
                if (att.Cnt is < 1 or > 999_999_999)
                    return Fail($"Wealth count must be 1..999,999,999 (got {att.Cnt} for DF {att.Df}).");
                normalizedAtts.Add(new GmMailAttachmentRequest { Kind = "wealth", Df = att.Df, Cnt = att.Cnt, Qty = 0, Trt = 0 });
            }
            else
            {
                return Fail($"Unsupported attachment kind '{att.Kind}'. Allowed: 'item', 'wealth'.");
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
                return Fail("No player accounts exist.");
        }
        else
        {
            var ids = (req.PlayerIds ?? []).Where(id => id > 0).Distinct().ToList();
            if (ids.Count == 0)
                return Fail("playerIds must contain at least one existing account ID for targetMode='single'.");
            recipients = [];
            foreach (var pid in ids)
            {
                var found = _db.GetById(pid);
                if (found is null)
                    return Fail($"Player account ID={pid} not found.");
                recipients.Add(found);
            }
        }

        var nowJstDt = DateTime.UtcNow.AddHours(9);
        var snd = nowJstDt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var epr = nowJstDt.AddDays(expireDays).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var batchId = $"gm_{nowJstDt:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N")[..6]}";
        var attJson = JsonSerializer.Serialize(normalizedAtts, JsonOpts);
        var results = new List<GmMailSendResultItem>(recipients.Count);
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

            results.Add(new GmMailSendResultItem { PlayerId = acc.Id, PresentIds = createdIds });
        }

        return (true, new GmMailSendResponse
        {
            Ok = true,
            BatchId = batchId,
            RecipientsCount = recipients.Count,
            PresentsCreated = totalCreated,
            Results = results
        });
    }

    public GmMailHistoryResponse GetMailHistory(long playerId = 0, int limit = 100)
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

        var entries = new List<GmMailHistoryEntry>(logs.Count);
        foreach (var log in logs)
        {
            List<long> presentIds;
            try { presentIds = JsonSerializer.Deserialize<List<long>>(log.PresentIdsJson) ?? []; }
            catch (JsonException) { presentIds = []; }

            List<GmMailAttachmentRequest> atts;
            try { atts = JsonSerializer.Deserialize<List<GmMailAttachmentRequest>>(log.AttachmentsJson, JsonOpts) ?? []; }
            catch (JsonException) { atts = []; }

            var pendingSet = GetPendingSet(log.PlayerId);
            var pendingCount = presentIds.Count(id => pendingSet.Contains(id));
            var status = !string.IsNullOrEmpty(log.WithdrawnAtJst)
                ? "Withdrawn"
                : (pendingCount == presentIds.Count && presentIds.Count > 0
                    ? "Pending"
                    : (pendingCount == 0 ? "Claimed" : "PartiallyClaimed"));

            entries.Add(new GmMailHistoryEntry
            {
                LogId = log.Id,
                BatchId = log.BatchId,
                SentAtJst = log.SentAtJst,
                PlayerId = log.PlayerId,
                PlayerName = accountNames.TryGetValue(log.PlayerId, out var nm) ? nm : $"#{log.PlayerId}",
                Title = log.Title,
                Message = log.Message,
                ExpireAtJst = log.ExpireAtJst,
                Attachments = atts,
                PresentIds = presentIds,
                PendingCount = pendingCount,
                Status = status,
                WithdrawnAtJst = string.IsNullOrEmpty(log.WithdrawnAtJst) ? null : log.WithdrawnAtJst
            });
        }

        return new GmMailHistoryResponse { Ok = true, Entries = entries };
    }

    public (bool Ok, GmMailWithdrawResponse Body) WithdrawMail(GmMailWithdrawRequest? req)
    {
        static (bool, GmMailWithdrawResponse) Fail(string err) => (false, new GmMailWithdrawResponse { Ok = false, Error = err });

        if (req is null) return Fail("Request body is required.");

        var nowJst = GmPresenceService.ToJstString(DateTime.UtcNow);
        if (!string.IsNullOrWhiteSpace(req.BatchId))
        {
            var batch = req.BatchId.Trim();
            var logs = _db.ListGmMailLogs(0, 500).Where(l => string.Equals(l.BatchId, batch, StringComparison.Ordinal)).ToList();
            if (logs.Count == 0)
                return Fail($"Batch '{batch}' not found in gm_mail_log.");

            var removed = 0;
            var alreadyClaimed = 0;
            foreach (var log in logs)
            {
                List<long> pids;
                try { pids = JsonSerializer.Deserialize<List<long>>(log.PresentIdsJson) ?? []; }
                catch (JsonException) { pids = []; }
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
            return (true, new GmMailWithdrawResponse { Ok = true, RemovedCount = removed, AlreadyClaimedCount = alreadyClaimed });
        }

        var playerId = req.PlayerId ?? 0;
        var presentId = req.PresentId ?? 0;
        if (playerId <= 0 || presentId <= 0)
            return Fail("Provide either batchId, or both playerId (>0) and presentId (>0).");

        var targetAcc = _db.GetById(playerId);
        if (targetAcc is null)
            return Fail($"Player ID={playerId} not found.");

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
        return (true, new GmMailWithdrawResponse { Ok = true, RemovedCount = singleRemoved, AlreadyClaimedCount = singleRemoved == 0 ? 1 : 0 });
    }

    public GmEventsResponse GetEvents()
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
                return new GmEventEntry
                {
                    EventId = r.EventId,
                    Name = r.Name,
                    NameEn = nameEn,
                    NameJp = nameJp,
                    Kind = r.Kind.ToString(),
                    CsvEnabled = r.Enabled,
                    RuntimeOverride = hasOverride ? ov : null,
                    EffectiveEnabled = eff,
                    InWindow = inWin,
                    ActiveNow = eff && inWin,
                    Priority = r.Priority,
                    StartJst = r.StartJst,
                    EndJst = r.EndJst,
                    ShowHomeBanner = r.ShowHomeBanner,
                    ShowGateMapBanner = r.ShowGateMapBanner,
                    BannerFile = r.BannerFile,
                    BannerPreviewUrl = string.IsNullOrWhiteSpace(r.BannerFile) ? string.Empty : $"/banners/{bannerPrefix}{r.BannerFile}",
                    ShopCategNo = r.ShopCategNo,
                    MinMainChapter = r.MinMainChapter,
                    LinkedDungeonId = r.LinkedDungeonId,
                    LinkedAreaId = r.LinkedAreaId,
                    IsRerun = r.IsRerun,
                    CanonicalEventId = r.CanonicalEventId,
                    Note = r.Note
                };
            })
            .ToList();

        var adventSeasons = _store.Config.AdventSeasons
            .OrderBy(a => a.SeasonNo)
            .Select(a =>
            {
                var (advEn, advJp) = Bilingual($"SRV_EVENT_{a.EventId}_NAME", a.Name);
                return new GmAdventSeasonEntry
                {
                    EventId = a.EventId,
                    SeasonNo = a.SeasonNo,
                    FactorId = a.FactorId,
                    Name = a.Name,
                    NameEn = advEn,
                    NameJp = advJp,
                    Active = a.EventId == activeAdvent,
                    Enabled = a.Active,
                    CsvActive = a.Active,
                    EffectiveActive = a.EventId == activeAdvent,
                    BossLevels = a.BossLevels,
                    BonusCharaDfs = a.BonusCharaDfs,
                    Note = a.Note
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

        return new GmEventsResponse
        {
            Ok = true,
            NowJst = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            ActiveAdventEventId = activeAdvent,
            Events = events,
            AdventSeasons = adventSeasons,
            AvailableBannerFiles = bannerFiles
        };
    }

    public (bool Ok, GmSimpleActionResponse Body) UpdateEvent(GmEventUpdateRequest? req)
    {
        static (bool, GmSimpleActionResponse) Fail(string err) => (false, new GmSimpleActionResponse { Ok = false, Error = err });

        if (req is null || req.EventId <= 0)
            return Fail("eventId (>0) is required.");

        var row = _store.Config.EventSchedules.FirstOrDefault(e => e.EventId == req.EventId);
        if (row is null)
            return Fail($"EventID {req.EventId} not found in EventSchedule.csv.");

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
                return Fail("Editing schedule/priority/banner metadata requires persistCsv=true.");
            var (ok, msg) = _event.SetEventEnabled(req.EventId, req.Enabled, persistCsv: false);
            return (ok, new GmSimpleActionResponse
            {
                Ok = ok,
                Message = msg,
                Error = ok ? null : msg,
                Warnings = warnings,
                BackupFile = null,
                ReloadCount = _store.ConfigStore.ReloadCount
            });
        }

        var nextStart = string.IsNullOrWhiteSpace(req.StartJst) ? row.StartJst : req.StartJst.Trim();
        var nextEnd = string.IsNullOrWhiteSpace(req.EndJst) ? row.EndJst : req.EndJst.Trim();
        if (!EventService.TryParseJst(nextStart, out var startDt))
            return Fail($"Invalid startJst '{nextStart}'.");
        if (!EventService.TryParseJst(nextEnd, out var endDt))
            return Fail($"Invalid endJst '{nextEnd}'.");
        if (startDt > endDt)
            return Fail("startJst must be less than or equal to endJst.");

        var nextPriority = req.Priority ?? row.Priority;
        var nextHome = req.ShowHomeBanner ?? row.ShowHomeBanner;
        var nextGate = req.ShowGateMapBanner ?? row.ShowGateMapBanner;
        var nextBanner = req.BannerFile is null ? row.BannerFile : req.BannerFile.Trim();
        if (!string.IsNullOrEmpty(nextBanner) && (nextBanner.Contains('/') || nextBanner.Contains('\\') || nextBanner.Contains("..", StringComparison.Ordinal) || nextBanner.Contains('?')))
            return Fail($"Invalid bannerFile '{nextBanner}'.");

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
            return Fail(res.Error ?? "Failed writing EventSchedule.csv.");

        _event.ClearRuntimeOverride(req.EventId);
        return (true, new GmSimpleActionResponse
        {
            Ok = true,
            Message = $"Event {req.EventId} updated & persisted to EventSchedule.csv.",
            Warnings = warnings,
            BackupFile = res.BackupFiles.FirstOrDefault(),
            ReloadCount = res.ReloadCount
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

    public (bool Ok, GmSimpleActionResponse Body) SetAdventSeason(GmEventAdventRequest? req)
    {
        static (bool, GmSimpleActionResponse) Fail(string err) => (false, new GmSimpleActionResponse { Ok = false, Error = err });

        if (req is null || req.EventId < 0)
            return Fail("eventId (0 to disable, or 1001..1019) is required.");

        if (req.EventId > 0 && !_store.Config.EventSchedules.Any(e => e.EventId == req.EventId && e.Kind == AoEventKind.Advent))
            return Fail($"Advent EventID {req.EventId} not found.");

        if (!req.PersistCsv)
        {
            var (ok, msg) = _event.SetActiveAdventSeason(req.EventId, persistCsv: false);
            return (ok, new GmSimpleActionResponse
            {
                Ok = ok,
                ActiveAdventEventId = _event.GetActiveAdventEventId(),
                Message = msg,
                Error = ok ? null : msg,
                BackupFiles = []
            });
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
            return Fail(res.Error ?? "Failed switching Advent season.");

        _event.ClearRuntimeAdventOverride();
        return (true, new GmSimpleActionResponse
        {
            Ok = true,
            ActiveAdventEventId = _event.GetActiveAdventEventId(),
            Message = req.EventId == 0 ? "All Advent seasons disabled [persisted]." : $"Advent season {req.EventId} enabled [persisted].",
            BackupFiles = res.BackupFiles.ToList(),
            ReloadCount = res.ReloadCount
        });
    }

    public GmSimpleActionResponse ResetEventOverrides()
    {
        _event.ResetEventOverrides();
        return new GmSimpleActionResponse { Ok = true, Message = "All runtime event overrides cleared." };
    }

    public GmShopResponse GetShop()
    {
        var itemsByDf = _master.GetItemMasterLookup().ByDf;
        var wealthByDf = _master.GetWealthMasterLookup();
        var activeEvents = _event.GetActiveEventIds();

        var cats = _store.Config.ShopCategories
            .OrderBy(c => c.No)
            .Select(c =>
            {
                var (en, jp) = Bilingual($"SRV_SHOP_CAT_{c.No}", c.Name);
                return new GmShopCategory
                {
                    No = c.No,
                    NameJp = jp,
                    NameEn = en,
                    ItemCount = _store.Config.ShopCatalog.Count(x => x.CategNo == c.No)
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

                return new GmShopItem
                {
                    ShopDf = e.ShopDf,
                    CategNo = e.CategNo,
                    ItemDf = e.ItemDf,
                    Icon = e.Icon,
                    Name = e.Name,
                    Kana = e.Kana,
                    Desc = e.Desc,
                    Count = e.Count,
                    Qty = e.Qty,
                    QtExp = e.QtExp,
                    PriceWealthDf = (int)e.PriceWealthDf,
                    PriceAmount = e.PriceAmount,
                    RewardKind = e.RewardKind.ToString(),
                    RewardWealthDf = e.RewardWealthDf,
                    RewardWealthCnt = e.RewardWealthCnt,
                    LimitKind = e.LimitKind.ToString(),
                    LimitNum = e.LimitNum,
                    Enabled = e.Enabled,
                    RequiredEventId = e.RequiredEventId,
                    IsAutoIcon = e.Icon <= 0,
                    IsAutoName = string.IsNullOrWhiteSpace(e.Name),
                    IsAutoQtExp = e.QtExp < 0,
                    IsAvailableNow = e.Enabled && (e.RequiredEventId <= 0 || activeEvents.Contains(e.RequiredEventId)),
                    ResolvedNameEn = resolvedEn,
                    ResolvedNameJp = resolvedJp,
                    ResolvedIconKind = iconKind,
                    ResolvedIconDf = iconDf
                };
            })
            .ToList();

        return new GmShopResponse { Ok = true, Categories = cats, Items = items };
    }

    public (bool Ok, GmSimpleActionResponse Body) SaveShopItem(GmShopSaveRequest? req)
    {
        static (bool, GmSimpleActionResponse) Fail(string err) => (false, new GmSimpleActionResponse { Ok = false, Error = err });

        if (req is null || req.ShopDf <= 0)
            return Fail("shopDf (>0) is required.");

        if (!ValidShopCategories.Contains(req.CategNo))
            return Fail("categNo must be in 1..12 (locked by master/shop.json).");

        var exists = _store.Config.ShopCatalog.Any(x => x.ShopDf == req.ShopDf);
        if (req.IsNew && exists)
            return Fail($"Duplicate ShopDF {req.ShopDf}.");

        var rawKind = (req.RewardKind ?? "Item").Trim();
        if (rawKind.Equals("Bundle", StringComparison.OrdinalIgnoreCase)) rawKind = "Pack";
        if (!Enum.TryParse<AoShopRewardKind>(rawKind, ignoreCase: true, out var rewardKind))
            return Fail($"Invalid rewardKind '{req.RewardKind}'. Allowed: Item, Wealth, Pack.");

        if (!Enum.TryParse<AoShopLimitKind>(req.LimitKind ?? "None", ignoreCase: true, out var limitKind))
            return Fail($"Invalid limitKind '{req.LimitKind}'. Allowed: None, Once, Daily, Monthly.");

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
                return Fail($"Invalid rewardWealthDf {req.RewardWealthDf}.");
            if (req.RewardWealthCnt < 1)
                return Fail("rewardWealthCnt must be >= 1 for Wealth rewards.");
            effectiveItemDf = 0;
            effectiveCount = 0;
            effectiveQty = 50;
            effectiveQtExp = 0;
        }
        else
        {
            if (req.ItemDf <= 0 || !itemsByDf.TryGetValue(req.ItemDf, out var im))
                return Fail($"Invalid itemDf {req.ItemDf}.");
            if (req.Count is < 1 or > 99)
                return Fail($"count must be in 1..99 for Item/Pack rewards (got {req.Count}).");
            var itemMaxQty = PlayerStateStore.IsEquipCategory(im.Categ) ? maxQtyLimit : defaultQtyLimit;
            if (req.Qty < 1 || req.Qty > itemMaxQty)
                return Fail(PlayerStateStore.IsEquipCategory(im.Categ)
                    ? $"Equipment qty must be in 1..{itemMaxQty} (got {req.Qty})."
                    : $"Non-equipment qty must be in 1..{defaultQtyLimit} (got {req.Qty}).");

            if (rewardKind == AoShopRewardKind.Item)
            {
                effectiveRewardWealthDf = 0;
                effectiveRewardWealthCnt = 0;
            }
            else
            {
                if (req.RewardWealthDf <= 0 || !wealthByDf.ContainsKey(req.RewardWealthDf))
                    return Fail($"Invalid rewardWealthDf {req.RewardWealthDf}.");
                if (req.RewardWealthCnt < 1)
                    return Fail("rewardWealthCnt must be >= 1 for Pack rewards.");
            }
        }

        if (req.Icon > 0)
        {
            var iconValid = rewardKind == AoShopRewardKind.Wealth
                ? wealthByDf.ContainsKey(req.Icon)
                : (itemsByDf.ContainsKey(req.Icon) || wealthByDf.ContainsKey(req.Icon));
            if (!iconValid)
                return Fail($"Invalid icon ID {req.Icon} (does not exist in master {(rewardKind == AoShopRewardKind.Wealth ? "wealth" : "item/wealth")}).");
        }

        if (!wealthByDf.ContainsKey(req.PriceWealthDf))
            return Fail($"Invalid priceWealthDf {req.PriceWealthDf}.");
        if (req.PriceAmount < 0)
            return Fail("priceAmount must be >= 0.");
        if (effectiveQtExp < -1)
            return Fail("qtExp must be -1 (auto-compute) or >= 0.");

        int effectiveLimitNum;
        if (limitKind == AoShopLimitKind.None)
        {
            effectiveLimitNum = 0;
        }
        else
        {
            if (req.LimitNum < 1)
                return Fail($"limitNum must be >= 1 when limitKind is {limitKind}.");
            effectiveLimitNum = req.LimitNum;
        }

        if (req.RequiredEventId != 0 && !_store.Config.EventSchedules.Any(e => e.EventId == req.RequiredEventId))
            return Fail($"requiredEventId {req.RequiredEventId} not found in EventSchedule.csv.");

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
            return Fail(res.Error ?? "Failed saving ShopCatalog.csv.");

        return (true, new GmSimpleActionResponse
        {
            Ok = true,
            ShopDf = req.ShopDf,
            BackupFile = res.BackupFiles.FirstOrDefault(),
            ReloadCount = res.ReloadCount
        });
    }

    public (bool Ok, GmSimpleActionResponse Body) DeleteShopItem(GmShopDeleteRequest? req)
    {
        static (bool, GmSimpleActionResponse) Fail(string err) => (false, new GmSimpleActionResponse { Ok = false, Error = err });

        if (req is null || req.ShopDf <= 0)
            return Fail("shopDf (>0) is required.");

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
            return Fail(res.Error ?? "Failed deleting from ShopCatalog.csv.");
        if (!found)
            return Fail($"ShopDF {req.ShopDf} not found.");

        return (true, new GmSimpleActionResponse
        {
            Ok = true,
            ShopDf = req.ShopDf,
            BackupFile = res.BackupFiles.FirstOrDefault(),
            ReloadCount = res.ReloadCount
        });
    }

    public GmGachaResponse GetGacha()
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
                return new GmGachaBanner
                {
                    CategoryNo = b.CategoryNo,
                    CategoryName = b.CategoryName,
                    GachaDf = b.GachaDf,
                    Categ = b.Categ,
                    Icon = b.Icon,
                    Img = b.Img,
                    Name = b.Name,
                    NameEn = nameEn,
                    NameJp = nameJp,
                    Desc = b.Desc,
                    DescEn = descEn,
                    DescJp = descJp,
                    BannerImg = b.BannerImg,
                    BannerServable = servable,
                    PriceWealthDf = (int)b.PriceWealthDf,
                    Price1 = b.Price1,
                    Price10 = b.Price10,
                    PriceP = b.PriceP,
                    SellId = b.SellId,
                    SellGrpId = b.SellGrpId,
                    LotCount = b.LotCount,
                    DispOrder = b.DispOrder,
                    SellOptions = sells.Select(s => new GmGachaSellOption
                    {
                        SellId = s.SellId,
                        SellGrpId = s.SellGrpId,
                        WealthDf = s.WealthDf,
                        WealthCnt = s.WealthCnt,
                        LotCount = s.LotCount
                    }).ToList(),
                    TutorialOnly = b.TutorialOnly,
                    Enabled = b.Enabled,
                    GuaranteedMinGrade = b.GuaranteedMinGrade,
                    IsProtectedTutorial = b.GachaDf == 10000
                };
            })
            .ToList();

        var poolsByGacha = new Dictionary<string, List<GmGachaPoolEntry>>(StringComparer.Ordinal);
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
                return new GmGachaPoolEntry
                {
                    GachaDf = p.GachaDf,
                    ItemDf = p.ItemDf,
                    EntryKind = p.EntryKind.ToString(),
                    NameEn = en,
                    NameJp = jp,
                    Weight = p.Weight,
                    RatePct = totalWeight > 0 ? Math.Round(p.Weight * 100.0 / totalWeight, 3) : 0.0,
                    Qty = p.Qty,
                    QtExp = p.QtExp,
                    Grade = p.Grade,
                    Lv = p.Lv,
                    TraitId = p.TraitId,
                    TraitEn = trtEn,
                    TraitJp = trtJp,
                    IsPickup = p.IsPickup
                };
            }).ToList();
        }

        var availableBanners = _assets.GetGachaBannerCatalog()
            .Select(x => new GmGachaAvailableBanner { Name = x.Name, Source = x.Source, Servable = x.Servable })
            .ToList();

        return new GmGachaResponse
        {
            Ok = true,
            Banners = banners,
            PoolsByGachaDf = poolsByGacha,
            AvailableBanners = availableBanners
        };
    }

    public (bool Ok, GmSimpleActionResponse Body) SaveGachaBanner(GmGachaBannerSaveRequest? req)
    {
        static (bool, GmSimpleActionResponse) Fail(string err) => (false, new GmSimpleActionResponse { Ok = false, Error = err });

        if (req is null || req.GachaDf <= 0)
            return Fail("gachaDf (>0) is required.");

        // Protect Tutorial Banner 10000
        if (req.GachaDf == 10000 && (!req.Enabled || !req.TutorialOnly))
            return Fail("Tutorial banner GachaDF=10000 is protected: enabled and tutorialOnly must remain true.");

        var exists = _store.Config.GachaBanners.Any(b => b.GachaDf == req.GachaDf);
        if (req.IsNew && exists)
            return Fail($"Duplicate GachaDF {req.GachaDf}.");

        if (req.GuaranteedMinGrade is < 1 or > 5)
            return Fail("guaranteedMinGrade must be in 1..5.");

        var wealthByDf = _master.GetWealthMasterLookup();
        if (!wealthByDf.ContainsKey(req.PriceWealthDf))
            return Fail($"Invalid priceWealthDf {req.PriceWealthDf}.");

        var sells = req.SellOptions ?? [];
        if (sells.Count == 0)
            return Fail("sellOptions must contain at least 1 valid entry.");

        foreach (var opt in sells)
        {
            if (opt.SellId <= 0)
                return Fail("Every sellOption requires sellId > 0.");
            if (!wealthByDf.ContainsKey(opt.WealthDf))
                return Fail($"Invalid sellOption wealthDf {opt.WealthDf}.");
            if (opt.WealthCnt < 0)
                return Fail("sellOption wealthCnt must be >= 0.");
            if (opt.LotCount is not (1 or 10))
                return Fail($"sellOption lotCount must be 1 or 10 (got {opt.LotCount}).");
        }

        var bannerImg = (req.BannerImg ?? string.Empty).Trim();
        var warnings = new List<string>();
        var isUrl = bannerImg.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || bannerImg.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (isUrl && bannerImg.Contains('?'))
            return Fail("bannerImg HTTP URL must not contain query strings ('?') per Pitfall #42.");
        if (!isUrl && !_assets.HasServableGachaBanner(bannerImg))
            warnings.Add($"BannerImg '{bannerImg}' is not currently served in CustomBundles/Caches and will display a blank spinner on client.");
        if (!_store.Config.GachaPools.Any(p => p.GachaDf == req.GachaDf))
            warnings.Add("Banner has an empty pool — add at least 1 pool entry before enabling.");

        var sellsSpec = string.Join("|", sells.Select(s => $"{s.SellId}:{s.SellGrpId}:{s.WealthDf}:{s.WealthCnt}:{s.LotCount}"));
        var firstSell = sells[0];
        var opt1 = sells.FirstOrDefault(s => s.LotCount == 1 && s.WealthDf == req.PriceWealthDf);
        var opt10 = sells.FirstOrDefault(s => s.LotCount == 10 && s.WealthDf == req.PriceWealthDf);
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
            ["PriceWealthDF"] = req.PriceWealthDf.ToString(CultureInfo.InvariantCulture),
            ["Price1"] = syncedPrice1.ToString(CultureInfo.InvariantCulture),
            ["Price10"] = syncedPrice10.ToString(CultureInfo.InvariantCulture),
            ["PriceP"] = Math.Max(0, req.PriceP).ToString(CultureInfo.InvariantCulture),
            ["SellID"] = (req.SellId > 0 ? req.SellId : firstSell.SellId).ToString(CultureInfo.InvariantCulture),
            ["SellGrpID"] = (req.SellGrpId > 0 ? req.SellGrpId : firstSell.SellGrpId).ToString(CultureInfo.InvariantCulture),
            ["LotCount"] = (req.LotCount is 1 or 10 ? req.LotCount : (firstSell.LotCount is 1 or 10 ? firstSell.LotCount : 1)).ToString(CultureInfo.InvariantCulture),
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
            return Fail(res.Error ?? "Failed saving GachaBanner.csv.");

        return (true, new GmSimpleActionResponse
        {
            Ok = true,
            GachaDf = req.GachaDf,
            Warnings = warnings,
            BackupFile = res.BackupFiles.FirstOrDefault(),
            ReloadCount = res.ReloadCount
        });
    }

    public (bool Ok, GmSimpleActionResponse Body) DeleteGachaBanner(GmGachaBannerDeleteRequest? req)
    {
        static (bool, GmSimpleActionResponse) Fail(string err) => (false, new GmSimpleActionResponse { Ok = false, Error = err });

        if (req is null || req.GachaDf <= 0)
            return Fail("gachaDf (>0) is required.");
        if (req.GachaDf == 10000)
            return Fail("Tutorial banner 10000 is protected and cannot be deleted.");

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
            return Fail($"GachaDF {req.GachaDf} not found.");

        var res = _backups.WriteTablesAtomic(mutations);
        if (!res.Ok)
            return Fail(res.Error ?? "Failed deleting Gacha banner.");

        return (true, new GmSimpleActionResponse
        {
            Ok = true,
            GachaDf = req.GachaDf,
            BackupFiles = res.BackupFiles.ToList(),
            ReloadCount = res.ReloadCount
        });
    }

    public (bool Ok, GmSimpleActionResponse Body) SaveGachaPool(GmGachaPoolSaveRequest? req)
    {
        static (bool, GmSimpleActionResponse) Fail(string err) => (false, new GmSimpleActionResponse { Ok = false, Error = err });

        if (req is null || req.GachaDf <= 0)
            return Fail("gachaDf (>0) is required.");

        if (!_store.Config.GachaBanners.Any(b => b.GachaDf == req.GachaDf))
            return Fail($"GachaDF {req.GachaDf} does not exist in GachaBanner.csv.");

        var entries = req.Entries ?? [];
        if (entries.Count == 0)
            return Fail("Pool entries cannot be empty (protects banner / Tutorial 10000 from empty rolls).");

        var itemsByDf = _master.GetItemMasterLookup().ByDf;
        var charasByDf = _master.GetCharaMasterLookup().CharasByDf;
        var maxQtyLimit = Math.Max(_store.Config.Global.DefaultQualityLimit, _store.Config.Global.LimitFloodTargetQualityLimit);

        var totalWeight = 0;
        var normalized = new List<GachaPoolRow>(entries.Count);
        foreach (var e in entries)
        {
            if (e is null) return Fail("Null pool entry.");
            if (e.Weight <= 0)
                return Fail($"Every pool entry requires weight > 0 (got {e.Weight} for DF {e.ItemDf}).");
            if (!Enum.TryParse<AoGachaEntryKind>(e.EntryKind ?? "Item", ignoreCase: true, out var entryKind))
                return Fail($"Invalid entryKind '{e.EntryKind}'. Allowed: Item, Chara.");

            if (entryKind == AoGachaEntryKind.Chara)
            {
                if (!charasByDf.TryGetValue(e.ItemDf, out var cm) || !cm.IsGachaRecruitable)
                    return Fail($"Character DF {e.ItemDf} is not Gacha-recruitable (DF=1,2,8,9 and NPCs are blocked).");
                if (e.Grade is < 2 or > 5)
                    return Fail($"Character grade must be in 2..5 (got {e.Grade} for DF {e.ItemDf}).");
                if (e.Lv is < 1 or > 100)
                    return Fail($"Character lv must be in 1..100 (got {e.Lv} for DF {e.ItemDf}).");
                normalized.Add(new GachaPoolRow(req.GachaDf, e.ItemDf, e.Weight, 0, 0, e.Grade, e.Lv, 0, e.IsPickup, entryKind));
            }
            else
            {
                if (e.Grade is < 1 or > 5)
                    return Fail($"grade must be in 1..5 (got {e.Grade}).");
                if (e.Lv < 1)
                    return Fail($"lv must be >= 1 (got {e.Lv}).");
                if (!itemsByDf.TryGetValue(e.ItemDf, out var im))
                    return Fail($"Invalid item DF {e.ItemDf}.");
                if (!PlayerStateStore.IsEquipCategory(im.Categ))
                    return Fail($"GachaPool Item entries must be equipment (CATEG 20..49); DF {e.ItemDf} has CATEG={im.Categ}.");
                var qty = e.Qty <= 0 ? 50 : e.Qty;
                if (qty < 1 || qty > maxQtyLimit)
                    return Fail($"Item qty must be in 1..{maxQtyLimit} (got {qty}).");
                if (e.TraitId != 0 && !_master.IsValidTraitForItem(e.TraitId, im.Categ, im.Df))
                    return Fail($"Invalid or incompatible traitId {e.TraitId} for equipment DF {im.Df}.");
                var resolvedQtExp = e.QtExp > 0 ? e.QtExp : EnhanceService.ComputeQualityExp(qty, _store.Config);
                normalized.Add(new GachaPoolRow(req.GachaDf, e.ItemDf, e.Weight, qty, resolvedQtExp, e.Grade, e.Lv, e.TraitId, e.IsPickup, entryKind));
            }
            totalWeight += e.Weight;
        }

        if (totalWeight <= 0)
            return Fail("Total pool weight must be > 0.");

        var res = _backups.WriteTableAtomic("GachaPool", lines =>
        {
            var headers = CsvBackupService.SplitCsvLine(lines[0]).ToArray();
            var dfIdx = Array.FindIndex(headers, h => h.Equals("GachaDF", StringComparison.OrdinalIgnoreCase));
            var output = new List<string>(lines.Count + normalized.Count) { lines[0], lines[1] };
            var insertAt = -1;

            for (var i = 2; i < lines.Count; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
                var cols = CsvBackupService.SplitCsvLine(line);
                if (dfIdx >= 0 && cols.Count > dfIdx && !cols[0].StartsWith("//", StringComparison.Ordinal) && !cols[0].StartsWith("#", StringComparison.Ordinal)
                    && int.TryParse(cols[dfIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out var df)
                    && df == req.GachaDf)
                {
                    if (insertAt < 0) insertAt = output.Count;
                    continue;
                }
                output.Add(line);
            }

            var newRows = new List<string>(normalized.Count);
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
                newRows.Add(CsvBackupService.JoinCsvLine(headers.Select(h => vals.TryGetValue(h, out var v) ? v : string.Empty)));
            }
            if (insertAt >= 0) output.InsertRange(insertAt, newRows);
            else output.AddRange(newRows);
            return output;
        });

        if (!res.Ok)
            return Fail(res.Error ?? "Failed saving GachaPool.csv.");

        return (true, new GmSimpleActionResponse
        {
            Ok = true,
            GachaDf = req.GachaDf,
            EntryCount = normalized.Count,
            TotalWeight = totalWeight,
            BackupFile = res.BackupFiles.FirstOrDefault(),
            ReloadCount = res.ReloadCount
        });
    }

    public GmBackupsResponse GetBackups(string? table = null) => new()
    {
        Ok = true,
        BackupDir = "config/backups",
        Backups = _backups.ListBackups(table).Select(b => new GmBackupEntry
        {
            FileName = b.FileName,
            TableName = b.TableName,
            CreatedUtc = b.CreatedUtc,
            SizeBytes = b.SizeBytes
        }).ToList()
    };

    public (bool Ok, GmBackupRestoreResponse Body) RestoreBackup(GmBackupRestoreRequest? req)
    {
        var (ok, tableName, preRestoreBackup, reloadCount, error) = _backups.RestoreBackup(req?.FileName);
        if (!ok)
            return (false, new GmBackupRestoreResponse { Ok = false, Error = error ?? "Restore failed." });
        return (true, new GmBackupRestoreResponse
        {
            Ok = true,
            TableName = tableName,
            RestoredFrom = req!.FileName!.Trim(),
            PreRestoreBackup = preRestoreBackup,
            ReloadCount = reloadCount
        });
    }
}
