namespace AOOfflineServer.Core.GmContracts;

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
    public int MainChapter { get; set; }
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
    public int Hld { get; set; }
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
