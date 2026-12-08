using MessagePack;

namespace AOPrivateServer.Protocol;

/// <summary>
/// Core MessagePack protocol models matching Atelier Online JP v3.15.3.
/// Verified against MessagePack_Formatters_*__Deserialize in exportAOJP.c and tools/dump_arm64/dump.cs:
/// ALL AO models use 0-based integer MessagePack array keys ([Key(0)], [Key(1)], ...)
/// in exact field declaration order!
/// </summary>
[MessagePackObject]
public class SessionData
{
    [Key(0)] public int ID { get; set; }
    [Key(1)] public int CNT { get; set; }
    [Key(2)] public int CV { get; set; }
}

[MessagePackObject]
public class ServerInfoData
{
    [Key(0)] public int MODE { get; set; }
    [Key(1)] public string TIME { get; set; } = DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");
    [Key(2)] public List<NoticeInfoData>? NTC { get; set; }
}

[MessagePackObject]
public class NoticeInfoData
{
    [Key(0)] public int ID { get; set; }
    [Key(1)] public string MSG { get; set; } = string.Empty;
    [Key(2)] public string ICO { get; set; } = string.Empty;
    [Key(3)] public string STRT { get; set; } = string.Empty;
    [Key(4)] public string END { get; set; } = string.Empty;
    [Key(5)] public int PRIO { get; set; }
    [Key(6)] public int CNT { get; set; }
}

[MessagePackObject]
public class PopupButtonInfo
{
    [Key(0)] public string ACT { get; set; } = string.Empty;
    [Key(1)] public string NA { get; set; } = string.Empty;
}

[MessagePackObject]
public class PopupInfoData
{
    [Key(0)] public int TYPE { get; set; }
    [Key(1)] public string CAP { get; set; } = string.Empty;
    [Key(2)] public string MSG { get; set; } = string.Empty;
    [Key(3)] public PopupButtonInfo[]? BTN { get; set; }
    [Key(4)] public int[]? RSN { get; set; }
}

[MessagePackObject]
public class UserInfoData
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public string CD { get; set; } = string.Empty;
    [Key(2)] public string NA { get; set; } = string.Empty;
    [Key(3)] public string PASS { get; set; } = string.Empty;
    /// <summary>
    /// MUST be "" (empty string, NOT null!): Menu_Title.<MenuUpdate>m__7 checks `USER.URL != ""`
    /// and opens the End-of-Service Refund window if non-empty or null!
    /// </summary>
    [Key(4)] public string URL { get; set; } = string.Empty;
}

[MessagePackObject]
public class TutorialStatusData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public string NAME { get; set; } = string.Empty;
    [Key(2)] public int FIN { get; set; }
}

[MessagePackObject]
public class TutorialStatusListData
{
    [Key(0)] public TutorialStatusData[] LIST { get; set; } = [];
}

[MessagePackObject]
public class ResponseDataCommon
{
    [Key(0)] public int ERR { get; set; }
    [Key(1)] public List<PopupInfoData>? POP { get; set; }
    [Key(2)] public ServerInfoData? SVR { get; set; }
    [Key(3)] public SessionData? SES { get; set; }
    [Key(4)] public UserInfoData? USER { get; set; }
    [Key(5)] public PartyInfoData? PTY { get; set; }
    [Key(6)] public QuestSummaryData? QST { get; set; }
    [Key(7)] public WealthListData? WTH { get; set; }
    [Key(8)] public UnlockGateListData? GT { get; set; }
    [Key(9)] public PresentListData? PNT { get; set; }
    [Key(10)] public AlchemyUserInfoData? ALC { get; set; }
    [Key(11)] public TutorialStatusListData? TUTO { get; set; }
    [Key(12)] public UnlockAreaListData? REG { get; set; }
    [Key(13)] public InventoryListData? INV { get; set; }
    [Key(14)] public InventoryListData? INV_ADD { get; set; }
    [Key(15)] public DailyMissionInfoData? DMS { get; set; }
}

[MessagePackObject]
public class ResponseData<T> : ResponseDataCommon
{
    [Key(16)] public T? API { get; set; }
}

// --- Title / ServerInfo ---
[MessagePackObject]
public class TitleServerInfoUrl
{
    [Key(0)] public string API { get; set; } = string.Empty;
}

[MessagePackObject]
public class TitleServerInfoData
{
    [Key(0)] public TitleServerInfoUrl URL { get; set; } = new();
    [Key(1)] public int SFG { get; set; }
}

[MessagePackObject]
public class ServerInfoResponse : ResponseData<TitleServerInfoData>
{
}

// --- Title / ServerStatus ---
[MessagePackObject]
public class ServerStatusUrlInfo
{
    [Key(0)] public string API { get; set; } = string.Empty;
    [Key(1)] public string WEB { get; set; } = string.Empty;
    [Key(2)] public string ASS { get; set; } = string.Empty;
}

[MessagePackObject]
public class ServerStatusBody
{
    [Key(0)] public ServerStatusUrlInfo URL { get; set; } = new();
}

[MessagePackObject]
public class ServerStatusResponse : ResponseData<ServerStatusBody>
{
}

// --- Title / UserCreate ---
[MessagePackObject]
public class CreateUserRequest
{
    [Key(0)] public string GUID { get; set; } = string.Empty;
    [Key(1)] public int PLAT { get; set; }
    [Key(2)] public int CV { get; set; }
    [Key(3)] public string NA { get; set; } = string.Empty;
    [Key(4)] public int GEN { get; set; }
    [Key(5)] public int OAUTH { get; set; }
}

[MessagePackObject]
public class CreateUserInfo
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public string CD { get; set; } = string.Empty;
    [Key(2)] public string GUID { get; set; } = string.Empty;
}

[MessagePackObject]
public class CreateUserBody
{
    [Key(0)] public CreateUserInfo USER { get; set; } = new();
}

[MessagePackObject]
public class TitleUserCreateResponse : ResponseData<CreateUserBody>
{
}

// --- Title / UserExchange ---
[MessagePackObject]
public class UserExchangeRequest
{
    [Key(0)] public long USER_ID { get; set; }
}

// --- Title / UserResearch ---
[MessagePackObject]
public class UserResearchRequest
{
    [Key(0)] public long USER_ID { get; set; }
    [Key(1)] public string GUID { get; set; } = string.Empty;
    [Key(2)] public string TKN { get; set; } = string.Empty;
    [Key(3)] public int TYPE { get; set; }
}

// --- Title / UserOauth ---
[MessagePackObject]
public class UserOauthRequest
{
    [Key(0)] public long USER_ID { get; set; }
    [Key(1)] public string TKN { get; set; } = string.Empty;
    [Key(2)] public int TYPE { get; set; }
    [Key(3)] public int PLATFORM { get; set; }
}

// --- Title / UserLogin ---
[MessagePackObject]
public class UserLoginRequest
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public string GUID { get; set; } = string.Empty;
    [Key(2)] public int CV { get; set; }
}

// --- Home / SalonInfo & SalonChoose ---
[MessagePackObject]
public class AppearanceInfoData
{
    [Key(0)] public string NAME { get; set; } = string.Empty;
    [Key(1)] public int GEN { get; set; }
    [Key(2)] public int HAI { get; set; }
    [Key(3)] public int HAI_C { get; set; }
    [Key(4)] public int SKI { get; set; }
    [Key(5)] public int FAC { get; set; }
    [Key(6)] public int EYE { get; set; }
}

[MessagePackObject]
public class SalonAppearanceDatabase
{
    [Key(0)] public int[] GEN { get; set; } = [1, 2];
    [Key(1)] public int[] HAI { get; set; } = [1, 2, 3];
    [Key(2)] public int[] HAI_C { get; set; } = [1, 2, 3];
    [Key(3)] public int[] SKI { get; set; } = [1, 2, 3];
    [Key(4)] public int[] FAC { get; set; } = [1, 2, 3];
    [Key(5)] public int[] EYE { get; set; } = [1, 2, 3];
}

[MessagePackObject]
public class SalonInfoData
{
    [Key(0)] public AppearanceInfoData MAKE { get; set; } = new();
    [Key(1)] public SalonAppearanceDatabase PARTS { get; set; } = new();
}

[MessagePackObject]
public class SalonInfoResponse : ResponseData<SalonInfoData>
{
}

[MessagePackObject]
public class SalonChooseRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public AppearanceInfoData MAKE { get; set; } = new();
}

[MessagePackObject]
public class CharaDetailData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public string ICON { get; set; } = string.Empty;
    [Key(2)] public object? EQU { get; set; }
    [Key(3)] public object? SUB { get; set; }
    [Key(4)] public object? ELM { get; set; }
    [Key(5)] public AppearanceInfoData? MK { get; set; }
    [Key(6)] public object? STT { get; set; }
    [Key(7)] public object? CD_EQU { get; set; }
    [Key(8)] public int[]? CD_V { get; set; }
    [Key(9)] public object? BAL { get; set; }
}

[MessagePackObject]
public class SalonChooseData
{
    [Key(0)] public CharaDetailData CH { get; set; } = new();
}

[MessagePackObject]
public class SalonChooseResponse : ResponseData<SalonChooseData>
{
}

// --- Home / Enter ---
[MessagePackObject]
public class HomeEnableState
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public string NA { get; set; } = string.Empty;
}

[MessagePackObject]
public class HomePresentInfo
{
    [Key(0)] public int CNT { get; set; }
}

[MessagePackObject]
public class FormulaData
{
    [Key(0)] public double G { get; set; } = 1.0;
    [Key(1)] public int M { get; set; } = 1;
    [Key(2)] public int R { get; set; } = 1;
    [Key(3)] public int B { get; set; } = 100;
}

[MessagePackObject]
public class HomeLevelLimit
{
    [Key(0)] public int MIN_LV { get; set; } = 1;
    [Key(1)] public int MAX_LV { get; set; } = 100;
}

[MessagePackObject]
public class HomeGachaBadgeInfo
{
    [Key(0)] public int IS_UPDT { get; set; }
    /// <summary>
    /// MUST be non-null (empty dict): AcademyLauncher.Init iterates GI.Values without null-check when IS_UPDT <= 0!
    /// </summary>
    [Key(1)] public Dictionary<string, List<object>> GI { get; set; } = new();
}

[MessagePackObject]
public class HomeEnterData
{
    [Key(0)] public List<HomeEnableState>? MIN { get; set; }
    [Key(1)] public HomePresentInfo? PNT { get; set; }
    [Key(2)] public int MVD { get; set; }
    [Key(3)] public FormulaData? EXP_COEF { get; set; }
    [Key(4)] public HomeLevelLimit? LV_LIMIT { get; set; }
    [Key(5)] public LoginBonusResponseData? LOGIN_BONUS { get; set; }
    [Key(6)] public List<ShopBannerData>? BNRS { get; set; }
    [Key(7)] public HomeGachaBadgeInfo? GB { get; set; }
    [Key(8)] public object? GACHA_RESULT { get; set; }
    [Key(9)] public object? MMRI { get; set; }
    [Key(10)] public DegreeInfoData? TTL { get; set; }
}

[MessagePackObject]
public class HomeEnterResponse : ResponseData<HomeEnterData>
{
}
