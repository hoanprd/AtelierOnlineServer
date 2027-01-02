namespace AOOfflineServer.Core.GmContracts;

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
    public string Name { get; set; } = string.Empty;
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
    public string Note { get; set; } = string.Empty;
}

public sealed class GmAdventSeasonEntry
{
    public int EventId { get; set; }
    public int SeasonNo { get; set; }
    public int FactorId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public bool Active { get; set; }
    public bool Enabled { get; set; }
    public bool CsvActive { get; set; }
    public bool EffectiveActive { get; set; }
    public int[] BossLevels { get; set; } = [];
    public int[] BonusCharaDfs { get; set; } = [];
    public string Note { get; set; } = string.Empty;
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
    public bool PersistCsv { get; set; } = true;
}

public sealed class GmEventAdventRequest
{
    public int EventId { get; set; }
    public bool PersistCsv { get; set; } = true;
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
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public string Desc { get; set; } = string.Empty;
    public string DescEn { get; set; } = string.Empty;
    public string DescJp { get; set; } = string.Empty;
    public string BannerImg { get; set; } = string.Empty;
    public bool BannerServable { get; set; }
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
    public bool IsProtectedTutorial { get; set; }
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
    public int GachaDf { get; set; }
    public int ItemDf { get; set; }
    public int Weight { get; set; } = 10;
    public int Qty { get; set; }
    public int QtExp { get; set; }
    public int Grade { get; set; } = 3;
    public int Lv { get; set; } = 1;
    public int TraitId { get; set; }
    public string TraitEn { get; set; } = string.Empty;
    public string TraitJp { get; set; } = string.Empty;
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
