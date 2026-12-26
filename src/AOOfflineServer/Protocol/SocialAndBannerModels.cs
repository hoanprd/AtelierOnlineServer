using MessagePack;

namespace AOOfflineServer.Protocol;

#region Friend / Banner / Daily Mission / Login Bonus

[MessagePackObject]
public class DegreeInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int STP { get; set; }
}

[MessagePackObject]
public class FriendData
{
    [Key(0)] public long UID { get; set; }
    [Key(1)] public string UCD { get; set; } = string.Empty;
    [Key(2)] public string NA { get; set; } = string.Empty;
    [Key(3)] public DegreeInfoData? TTL { get; set; }
    [Key(4)] public string CMT { get; set; } = string.Empty;
    [Key(5)] public string LAP { get; set; } = string.Empty;
    [Key(6)] public int LAA { get; set; }
    [Key(7)] public string LAD { get; set; } = string.Empty;
    [Key(8)] public string LLD { get; set; } = string.Empty;
    [Key(9)] public int LV { get; set; }
    [Key(10)] public int FRD { get; set; }
    [Key(11)] public int IGN { get; set; }
}

[MessagePackObject]
public class FriendLimitData
{
    [Key(0)] public int FRND { get; set; } = 50;
    [Key(1)] public int IGNR { get; set; } = 50;
    [Key(2)] public int RCNT { get; set; } = 30;
}

[MessagePackObject]
public class FriendListData
{
    [Key(0)] public List<FriendData> FRND { get; set; } = [];
    [Key(1)] public List<FriendData> APLI { get; set; } = [];
    [Key(2)] public List<FriendData> APLD { get; set; } = [];
    [Key(3)] public List<FriendData> IGNR { get; set; } = [];
    [Key(4)] public List<FriendData> RCNT { get; set; } = [];
    [Key(5)] public FriendLimitData MAX { get; set; } = new();
}

[MessagePackObject]
public class FriendInfoResponse : ResponseData<FriendListData>
{
}

[MessagePackObject]
public class ShopBannerAttributeData
{
    [Key(0)] public int TYPE { get; set; }
    [Key(1)] public int ID { get; set; }
}

[MessagePackObject]
public class ShopBannerData
{
    [Key(0)] public string IMG { get; set; } = string.Empty;
    [Key(1)] public string URL { get; set; } = string.Empty;
    [Key(2)] public ShopBannerAttributeData[]? ATTRS { get; set; }
}

[MessagePackObject]
public class BannerInfoData
{
    [Key(0)] public List<ShopBannerData> bannerList { get; set; } = [];
}

[MessagePackObject]
public class BannerInfoRequest
{
    [Key(0)] public int category { get; set; }
}

[MessagePackObject]
public class BannerInfoResponse : ResponseData<BannerInfoData>
{
}

[MessagePackObject]
public class RewardItemData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT { get; set; }
    [Key(2)] public int QTY { get; set; }
    [Key(3)] public int TRT { get; set; }
}

[MessagePackObject]
public class RewardWorthData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT { get; set; }
}

[MessagePackObject]
public class DailyMissionItemData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int BDR { get; set; }
    [Key(2)] public string NAME { get; set; } = string.Empty;
    [Key(3)] public string DESC { get; set; } = string.Empty;
    [Key(4)] public RewardItemData[] RWD_ITM { get; set; } = [];
    [Key(5)] public RewardWorthData[] RWD_WTH { get; set; } = [];
    [Key(6)] public int NOW { get; set; }
    [Key(7)] public int GVN { get; set; }
    [Key(8)] public string DLN { get; set; } = string.Empty;
}

[MessagePackObject]
public class MissionDailyResponse : ResponseData<DailyMissionInfoData>
{
}

[MessagePackObject]
public class RewardInfoExtData
{
    // Base RewardInfo [0..5]
    [Key(0)] public int TYPE { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int CNT { get; set; }
    [Key(3)] public int QTY { get; set; }
    [Key(4)] public int TRT { get; set; }
    [Key(5)] public int LV { get; set; }
    // Derived RewardInfoExt [6..7]
    [Key(6)] public int PRC { get; set; }
    [Key(7)] public string DESC { get; set; } = string.Empty;
}

[MessagePackObject]
public class LoginBonusDailyInfoData
{
    [Key(0)] public int dayCnt { get; set; }
    [Key(1)] public List<RewardInfoExtData> rewards { get; set; } = [];
    [Key(2)] public string adv { get; set; } = string.Empty;
    [Key(3)] public int charaDf { get; set; }
}

[MessagePackObject]
public class LoginBonusSheetInfoData
{
    [Key(0)] public int sheetId { get; set; }
    [Key(1)] public List<LoginBonusDailyInfoData> dailyInfos { get; set; } = [];
}

[MessagePackObject]
public class LoginBonusData
{
    [Key(0)] public int bonusId { get; set; }
    [Key(1)] public int type { get; set; }
    [Key(2)] public int isRepeat { get; set; }
    [Key(3)] public string open { get; set; } = string.Empty;
    [Key(4)] public string close { get; set; } = string.Empty;
    [Key(5)] public List<LoginBonusSheetInfoData> sheetInfos { get; set; } = [];
    [Key(6)] public int sheetIdNow { get; set; }
    [Key(7)] public int dayCntNow { get; set; }
    [Key(8)] public ShopBannerData? banner { get; set; }
}

[MessagePackObject]
public class LoginBonusResponseData
{
    [Key(0)] public List<LoginBonusData> loginBonusList { get; set; } = [];
}

#endregion
