using System.Text.Json.Serialization;

namespace AOOfflineServer.Launcher.GmTool;

public sealed record GmHostContext(
    string AppRoot,
    Func<int> GetServerPort,
    Func<bool> IsServerRunning,
    Func<Task<bool>> StartServerAsync,
    Func<Task<bool>> RestartServerAsync,
    Func<Task<(bool Ok, string Detail)>> ReloadConfigAsync,
    Action BackupDb,
    Action RefreshLauncherAccounts,
    Func<string> GetLanguage);

public sealed class GmSimpleActionResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string? Message { get; set; }
    public string? BackupFile { get; set; }
    public List<string> BackupFiles { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    public int ReloadCount { get; set; }
    public int ActiveAdventEventId { get; set; }
    public int ShopDf { get; set; }
    public int GachaDf { get; set; }
    public int EntryCount { get; set; }
    public int TotalWeight { get; set; }
}

public sealed class GmOverviewResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string ServerTimeJst { get; set; } = string.Empty;
    public long UptimeSeconds { get; set; }
    public string ListenUrl { get; set; } = string.Empty;
    public string Language { get; set; } = "jp";
    public int ClientVersion { get; set; }
    public string DbPath { get; set; } = string.Empty;
    public int SchemaVersion { get; set; }
    public string JournalMode { get; set; } = string.Empty;
    public string ConfigMode { get; set; } = "CSV";
    public int LoadedTables { get; set; }
    public int ConfigReloadCount { get; set; }
    public string? ConfigLastError { get; set; }
    public int CatchAllCount { get; set; }
    public int AssetCacheFiles { get; set; }
    public int CustomBundles { get; set; }
    public int EnObbBundles { get; set; }
    public int AccountsTotal { get; set; }
    public int AccountsOnline { get; set; }
    public int AccountsIdle { get; set; }
    public long ActiveAccountId { get; set; }
    public int ActiveEventsCount { get; set; }
    public int ActiveAdventEventId { get; set; }
    public bool GmIconsPackReady { get; set; }
    public int GmIconsCount { get; set; }
}

public sealed class GmRequestsResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public List<GmRequestLogEntry> Items { get; set; } = [];
}

public sealed class GmRequestLogEntry
{
    public long Seq { get; set; }
    public string TimestampJst { get; set; } = string.Empty;
    public string Method { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public long PlayerId { get; set; }
    public string PlayerName { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public long ElapsedMs { get; set; }
    public bool IsCatchAll { get; set; }
}

public sealed class GmCatalogResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string Kind { get; set; } = "all";
    public int Total { get; set; }
    public List<GmCatalogItem> Items { get; set; } = [];
}

public sealed class GmCatalogItem
{
    public string Kind { get; set; } = string.Empty;
    public int Df { get; set; }
    public int Categ { get; set; }
    public string CategName { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public string DescEn { get; set; } = string.Empty;
    public string DescJp { get; set; } = string.Empty;
    public string IconUrl { get; set; } = string.Empty;
    public GmCatalogExtra? Extra { get; set; }

    [JsonIgnore]
    public string BilingualName =>
        string.IsNullOrWhiteSpace(NameEn) ? NameJp
        : string.IsNullOrWhiteSpace(NameJp) || string.Equals(NameEn, NameJp, StringComparison.Ordinal) ? NameEn
        : $"{NameEn}  ({NameJp})";
}

public sealed class GmCatalogExtra
{
    public bool Craftable { get; set; }
    public int MaxQty { get; set; }
    public int Rarity { get; set; }
    public bool EquipValid { get; set; }
    public int ExcWealthDf { get; set; }
    public int SkillLv { get; set; }
    public bool IsEquip { get; set; }
    public bool GachaRecruitable { get; set; }
    public int InventoryKind { get; set; }
}

public sealed class GmAccountsResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public long ActiveAccountId { get; set; }
    public List<GmAccountListItem> Accounts { get; set; } = [];
}

public sealed class GmAccountListItem
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Gender { get; set; }
    public bool IsActive { get; set; }
    public string Presence { get; set; } = "Offline";
    public string LastSeenJst { get; set; } = string.Empty;
    public string LastEndpoint { get; set; } = string.Empty;
    public long Cole { get; set; }
    public long Ether { get; set; }
    public int AlchemyLv { get; set; }
    public int CharaCount { get; set; }
    public int PresentCount { get; set; }
    public int ClearedQuests { get; set; }
    public string UpdatedAt { get; set; } = string.Empty;
}

public sealed class GmAccountDetailResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public GmAccountDetailHeader? Account { get; set; }
    public GmAccountSummary? Summary { get; set; }
    public List<GmWealthEntry> Wealth { get; set; } = [];
    public List<GmPartyFormationEntry> PartyFormation { get; set; } = [];
    public List<GmCharacterEntry> Characters { get; set; } = [];
    public GmInventorySnapshot? Inventory { get; set; }
    public List<GmPresentEntry> Presents { get; set; } = [];
}

public sealed class GmAccountDetailHeader
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Gender { get; set; }
    public bool IsActive { get; set; }
    public string Presence { get; set; } = "Offline";
    public string LastSeenJst { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
}

public sealed class GmAccountSummary
{
    public int AlchemyLv { get; set; }
    public int AlchemyExp { get; set; }
    public int RckCount { get; set; }
    public int RckMax { get; set; }
    public int ConCount { get; set; }
    public int ConMax { get; set; }
    public int ClearedQuests { get; set; }
    public int ActiveQuests { get; set; }
    public int UnlockedRecipes { get; set; }
    public int BattleWins { get; set; }
    public int TotalKills { get; set; }
}

public sealed class GmWealthEntry
{
    public int Df { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public long Free { get; set; }
    public long Paid { get; set; }
    public long Total { get; set; }
}

public sealed class GmPartyFormationEntry
{
    public int No { get; set; }
    public int Df { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
}

public sealed class GmCharacterEntry
{
    public int Df { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public int Lv { get; set; }
    public int LvCap { get; set; }
    public int Grd { get; set; }
    public long Exp { get; set; }
    public int RoleType { get; set; }
    public string RoleLabel { get; set; } = string.Empty;
    public int HuntFid { get; set; }
    public GmEquippedInfo? Equipped { get; set; }
}

public sealed class GmEquippedInfo
{
    public long Wr { get; set; }
    public long Wl { get; set; }
    public long Hd { get; set; }
    public long Bd { get; set; }
    public List<long> Ac { get; set; } = [];
}

public sealed class GmInventorySnapshot
{
    public List<GmInventoryItem> Rck { get; set; } = [];
    public List<GmInventoryItem> Con { get; set; } = [];
    public List<GmInventoryItem> Equ { get; set; } = [];
    public List<GmInventoryItem> Cos { get; set; } = [];
}

public sealed class GmInventoryItem
{
    public long Id { get; set; }
    public int Df { get; set; }
    public int Categ { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public int Qty { get; set; }
    public int Qua { get; set; }
    public int Lv { get; set; }
    public int Trt { get; set; }
    public string TraitEn { get; set; } = string.Empty;
    public string TraitJp { get; set; } = string.Empty;
    public int Ec { get; set; }
}

public sealed class GmPresentEntry
{
    public long Id { get; set; }
    public string Ttl { get; set; } = string.Empty;
    public string Msg { get; set; } = string.Empty;
    public int Icon { get; set; }
    public string Snd { get; set; } = string.Empty;
    public string Epr { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public int Df { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public int Cnt { get; set; }
    public int Qty { get; set; }
    public int Trt { get; set; }
    public string TraitEn { get; set; } = string.Empty;
    public string TraitJp { get; set; } = string.Empty;
}

public sealed class GmMailSendRequest
{
    public string TargetMode { get; set; } = "single";
    public List<long> PlayerIds { get; set; } = [];
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public int ExpireDays { get; set; } = 30;
    public List<GmMailAttachmentRequest> Attachments { get; set; } = [];
}

public sealed class GmMailAttachmentRequest
{
    public string Kind { get; set; } = "item";
    public int Df { get; set; }
    public int Cnt { get; set; } = 1;
    public int Qty { get; set; } = 50;
    public int Trt { get; set; }
}

public sealed class GmMailSendResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string BatchId { get; set; } = string.Empty;
    public int RecipientsCount { get; set; }
    public int PresentsCreated { get; set; }
    public List<GmMailSendResultItem> Results { get; set; } = [];
}

public sealed class GmMailSendResultItem
{
    public long PlayerId { get; set; }
    public List<long> PresentIds { get; set; } = [];
}

public sealed class GmMailHistoryResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public List<GmMailHistoryEntry> Entries { get; set; } = [];
}

public sealed class GmMailHistoryEntry
{
    public long LogId { get; set; }
    public string BatchId { get; set; } = string.Empty;
    public string SentAtJst { get; set; } = string.Empty;
    public long PlayerId { get; set; }
    public string PlayerName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string ExpireAtJst { get; set; } = string.Empty;
    public List<GmMailAttachmentRequest> Attachments { get; set; } = [];
    public List<long> PresentIds { get; set; } = [];
    public int PendingCount { get; set; }
    public string Status { get; set; } = "Pending";
    public string? WithdrawnAtJst { get; set; }
}

public sealed class GmMailWithdrawRequest
{
    public long? PlayerId { get; set; }
    public long? PresentId { get; set; }
    public string? BatchId { get; set; }
}

public sealed class GmMailWithdrawResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public int RemovedCount { get; set; }
    public int AlreadyClaimedCount { get; set; }
}

public sealed class GmEventsResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string NowJst { get; set; } = string.Empty;
    public int ActiveAdventEventId { get; set; }
    public List<GmEventEntry> Events { get; set; } = [];
    public List<GmAdventSeasonEntry> AdventSeasons { get; set; } = [];
    public List<string> AvailableBannerFiles { get; set; } = [];
}

public sealed class GmEventEntry
{
    public int EventId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public bool CsvEnabled { get; set; }
    public bool? RuntimeOverride { get; set; }
    public bool EffectiveEnabled { get; set; }
    public bool InWindow { get; set; }
    public bool ActiveNow { get; set; }
    public string StartJst { get; set; } = string.Empty;
    public string EndJst { get; set; } = string.Empty;
    public int Priority { get; set; }
    public bool ShowHomeBanner { get; set; }
    public bool ShowGateMapBanner { get; set; }
    public string BannerFile { get; set; } = string.Empty;
    public string BannerPreviewUrl { get; set; } = string.Empty;
    public int ShopCategNo { get; set; }
    public int MinMainChapter { get; set; }
    public int LinkedDungeonId { get; set; }
    public int LinkedAreaId { get; set; }
    public bool IsRerun { get; set; }
    public int CanonicalEventId { get; set; }
}

public sealed class GmAdventSeasonEntry
{
    public int EventId { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public int FactorId { get; set; }
    public bool Active { get; set; }
    public bool Enabled { get; set; }
}

public sealed class GmEventUpdateRequest
{
    public int EventId { get; set; }
    public bool Enabled { get; set; }
    public string? StartJst { get; set; }
    public string? EndJst { get; set; }
    public int? Priority { get; set; }
    public bool? ShowHomeBanner { get; set; }
    public bool? ShowGateMapBanner { get; set; }
    public string? BannerFile { get; set; }
    public bool PersistCsv { get; set; }
}

public sealed class GmEventAdventRequest
{
    public int EventId { get; set; }
    public bool PersistCsv { get; set; }
}

public sealed class GmShopResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public List<GmShopCategory> Categories { get; set; } = [];
    public List<GmShopItem> Items { get; set; } = [];
}

public sealed class GmShopCategory
{
    public int No { get; set; }
    public string NameJp { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public int ItemCount { get; set; }
}

public sealed class GmShopItem
{
    public int ShopDf { get; set; }
    public int CategNo { get; set; }
    public int ItemDf { get; set; }
    public int Icon { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Kana { get; set; } = string.Empty;
    public string Desc { get; set; } = string.Empty;
    public int Count { get; set; } = 1;
    public int Qty { get; set; } = 50;
    public int QtExp { get; set; } = -1;
    public int PriceWealthDf { get; set; } = 1;
    public int PriceAmount { get; set; }
    public string RewardKind { get; set; } = "Item";
    public int RewardWealthDf { get; set; }
    public int RewardWealthCnt { get; set; }
    public string LimitKind { get; set; } = "None";
    public int LimitNum { get; set; }
    public bool Enabled { get; set; } = true;
    public int RequiredEventId { get; set; }
    public string ResolvedNameEn { get; set; } = string.Empty;
    public string ResolvedNameJp { get; set; } = string.Empty;
    public string ResolvedIconKind { get; set; } = "item";
    public int ResolvedIconDf { get; set; }
    public bool IsAutoIcon { get; set; }
    public bool IsAutoName { get; set; }
    public bool IsAutoQtExp { get; set; }
    public bool IsAvailableNow { get; set; } = true;
}

public sealed class GmShopSaveRequest
{
    public bool IsNew { get; set; }
    public int ShopDf { get; set; }
    public int CategNo { get; set; }
    public int ItemDf { get; set; }
    public int Icon { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Kana { get; set; } = string.Empty;
    public string Desc { get; set; } = string.Empty;
    public int Count { get; set; } = 1;
    public int Qty { get; set; } = 50;
    public int QtExp { get; set; } = -1;
    public int PriceWealthDf { get; set; } = 1;
    public int PriceAmount { get; set; }
    public string RewardKind { get; set; } = "Item";
    public int RewardWealthDf { get; set; }
    public int RewardWealthCnt { get; set; }
    public string LimitKind { get; set; } = "None";
    public int LimitNum { get; set; }
    public bool Enabled { get; set; } = true;
    public int RequiredEventId { get; set; }
}

public sealed class GmShopDeleteRequest
{
    public int ShopDf { get; set; }
}

public sealed class GmGachaResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public List<GmGachaBanner> Banners { get; set; } = [];
    public Dictionary<string, List<GmGachaPoolEntry>> PoolsByGachaDf { get; set; } = new(StringComparer.Ordinal);
    public List<GmGachaAvailableBanner> AvailableBanners { get; set; } = [];
}

public sealed class GmGachaBanner
{
    public int CategoryNo { get; set; } = 1;
    public string CategoryName { get; set; } = string.Empty;
    public int GachaDf { get; set; }
    public int Categ { get; set; } = 1;
    public int Icon { get; set; } = 1;
    public string Img { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Desc { get; set; } = string.Empty;
    public string BannerImg { get; set; } = string.Empty;
    public int PriceWealthDf { get; set; } = 1;
    public int Price1 { get; set; }
    public int Price10 { get; set; }
    public int PriceP { get; set; }
    public int SellId { get; set; }
    public int SellGrpId { get; set; }
    public int LotCount { get; set; } = 1;
    public string DispOrder { get; set; } = "1";
    public List<GmGachaSellOption> SellOptions { get; set; } = [];
    public bool TutorialOnly { get; set; }
    public bool Enabled { get; set; } = true;
    public int GuaranteedMinGrade { get; set; } = 4;
}

public sealed class GmGachaSellOption
{
    public int SellId { get; set; }
    public int SellGrpId { get; set; }
    public int WealthDf { get; set; } = 1;
    public int WealthCnt { get; set; }
    public int LotCount { get; set; } = 1;
}

public sealed class GmGachaPoolEntry
{
    public int ItemDf { get; set; }
    public int Weight { get; set; } = 10;
    public int Qty { get; set; }
    public int QtExp { get; set; }
    public int Grade { get; set; } = 3;
    public int Lv { get; set; } = 1;
    public int TraitId { get; set; }
    public bool IsPickup { get; set; }
    public string EntryKind { get; set; } = "Chara";
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public double RatePct { get; set; }
}

public sealed class GmGachaAvailableBanner
{
    public string Name { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public bool Servable { get; set; }
    public string PreviewUrl { get; set; } = string.Empty;
}

public sealed class GmGachaBannerSaveRequest
{
    public bool IsNew { get; set; }
    public int CategoryNo { get; set; } = 1;
    public string CategoryName { get; set; } = string.Empty;
    public int GachaDf { get; set; }
    public int Categ { get; set; } = 1;
    public int Icon { get; set; } = 1;
    public string Img { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Desc { get; set; } = string.Empty;
    public string BannerImg { get; set; } = string.Empty;
    public int PriceWealthDf { get; set; } = 1;
    public int Price1 { get; set; }
    public int Price10 { get; set; }
    public int PriceP { get; set; }
    public int SellId { get; set; }
    public int SellGrpId { get; set; }
    public int LotCount { get; set; } = 1;
    public string DispOrder { get; set; } = "1";
    public List<GmGachaSellOption> SellOptions { get; set; } = [];
    public bool TutorialOnly { get; set; }
    public bool Enabled { get; set; } = true;
    public int GuaranteedMinGrade { get; set; } = 4;
}

public sealed class GmGachaBannerDeleteRequest
{
    public int GachaDf { get; set; }
    public bool DeletePool { get; set; }
}

public sealed class GmGachaPoolSaveRequest
{
    public int GachaDf { get; set; }
    public List<GmGachaPoolEntryDto> Entries { get; set; } = [];
}

public sealed class GmGachaPoolEntryDto
{
    public int ItemDf { get; set; }
    public int Weight { get; set; }
    public int Qty { get; set; }
    public int QtExp { get; set; }
    public int Grade { get; set; }
    public int Lv { get; set; }
    public int TraitId { get; set; }
    public bool IsPickup { get; set; }
    public string EntryKind { get; set; } = "Chara";
}

public sealed class GmBackupsResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string BackupDir { get; set; } = string.Empty;
    public List<GmBackupEntry> Backups { get; set; } = [];
}

public sealed class GmBackupEntry
{
    public string FileName { get; set; } = string.Empty;
    public string TableName { get; set; } = string.Empty;
    public string CreatedUtc { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
}

public sealed class GmBackupRestoreRequest
{
    public string FileName { get; set; } = string.Empty;
}

public sealed class GmBackupRestoreResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string TableName { get; set; } = string.Empty;
    public string RestoredFrom { get; set; } = string.Empty;
    public string PreRestoreBackup { get; set; } = string.Empty;
    public int ReloadCount { get; set; }
}

/// <summary>Lightweight client-side draft item passed across GM Studio tabs.</summary>
public sealed class GmMailDraftAttachment
{
    public string Kind { get; set; } = "item";
    public int Df { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public int Cnt { get; set; } = 1;
    public int Qty { get; set; } = 50;
    public int Trt { get; set; }
    public string TraitLabel { get; set; } = string.Empty;
    public bool IsEquip { get; set; }
}
