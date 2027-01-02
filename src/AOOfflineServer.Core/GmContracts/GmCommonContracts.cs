using System.Text.Json.Serialization;

namespace AOOfflineServer.Core.GmContracts;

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
    public long DbSizeBytes { get; set; }
    public int SchemaVersion { get; set; }
    public string JournalMode { get; set; } = string.Empty;
    public string ConfigMode { get; set; } = "CSV";
    public int LoadedTables { get; set; }
    public int ConfigReloadCount { get; set; }
    public string? ConfigLastError { get; set; }
    public int BackupCount { get; set; }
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
    public int Offset { get; set; }
    public int Limit { get; set; }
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
    public int IconId { get; set; }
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
    public string? FileName { get; set; }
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
