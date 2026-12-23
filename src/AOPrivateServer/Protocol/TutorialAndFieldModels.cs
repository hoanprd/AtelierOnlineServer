using MessagePack;

namespace AOPrivateServer.Protocol;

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

#region Explore Room / Field / Spot / Gate

[MessagePackObject]
public class ExploreRoomCreateRequest
{
    [Key(0)] public string PHO { get; set; } = string.Empty;
    [Key(1)] public int DF { get; set; }
}

[MessagePackObject]
public class ExploreRoomCreateData
{
    [Key(0)] public long RID { get; set; }
    [Key(1)] public string PHO { get; set; } = string.Empty;
}

[MessagePackObject]
public class ExploreRoomCreateResponse : ResponseData<ExploreRoomCreateData>
{
}

[MessagePackObject]
public class ExploreRoomInfoRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class ExploreRoomSlotInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT { get; set; }
}

[MessagePackObject]
public class ExploreRoomInfoData
{
    [Key(0)] public ExploreRoomSlotInfoData[] FD { get; set; } = [];
}

[MessagePackObject]
public class ExploreRoomInfoResponse : ResponseData<ExploreRoomInfoData>
{
}

[MessagePackObject]
public class ExploreFieldEnterRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class ExploreFieldEnter2Request
{
    [Key(0)] public long RID { get; set; }
    [Key(1)] public int RNO { get; set; }
}

[MessagePackObject]
public class ExploreFieldReloadRequest
{
    [Key(0)] public long RID { get; set; }
}

[MessagePackObject]
public class SpotBaseData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int POS { get; set; }
    [Key(2)] public int OC_00 { get; set; } = 1;
    [Key(3)] public int OC_02 { get; set; } = 1;
    [Key(4)] public int OC_04 { get; set; } = 1;
    [Key(5)] public int OC_06 { get; set; } = 1;
    [Key(6)] public int OC_08 { get; set; } = 1;
    [Key(7)] public int OC_10 { get; set; } = 1;
    [Key(8)] public int OC_12 { get; set; } = 1;
    [Key(9)] public int OC_14 { get; set; } = 1;
    [Key(10)] public int OC_16 { get; set; } = 1;
    [Key(11)] public int OC_18 { get; set; } = 1;
    [Key(12)] public int OC_20 { get; set; } = 1;
    [Key(13)] public int OC_22 { get; set; } = 1;
    [Key(14)] public int WEA_FIN { get; set; } = 1;
    [Key(15)] public int WEA_CLO { get; set; } = 1;
    [Key(16)] public int WEA_RAI { get; set; } = 1;
    [Key(17)] public int WEA_SNO { get; set; } = 1;
    [Key(18)] public int WEA_AFR { get; set; } = 1;
    [Key(19)] public int KILL { get; set; }
}

[MessagePackObject]
public class PickupToolData
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class PickupSpotData
{
    // SpotBase [0..19]
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int POS { get; set; }
    [Key(2)] public int OC_00 { get; set; } = 1;
    [Key(3)] public int OC_02 { get; set; } = 1;
    [Key(4)] public int OC_04 { get; set; } = 1;
    [Key(5)] public int OC_06 { get; set; } = 1;
    [Key(6)] public int OC_08 { get; set; } = 1;
    [Key(7)] public int OC_10 { get; set; } = 1;
    [Key(8)] public int OC_12 { get; set; } = 1;
    [Key(9)] public int OC_14 { get; set; } = 1;
    [Key(10)] public int OC_16 { get; set; } = 1;
    [Key(11)] public int OC_18 { get; set; } = 1;
    [Key(12)] public int OC_20 { get; set; } = 1;
    [Key(13)] public int OC_22 { get; set; } = 1;
    [Key(14)] public int WEA_FIN { get; set; } = 1;
    [Key(15)] public int WEA_CLO { get; set; } = 1;
    [Key(16)] public int WEA_RAI { get; set; } = 1;
    [Key(17)] public int WEA_SNO { get; set; } = 1;
    [Key(18)] public int WEA_AFR { get; set; } = 1;
    [Key(19)] public int KILL { get; set; }
    // PickupSpot [20..22]
    [Key(20)] public string ICON { get; set; } = string.Empty;
    [Key(21)] public PickupToolData[] TL { get; set; } = [];
    [Key(22)] public string PK { get; set; } = string.Empty;
}

[MessagePackObject]
public class GimmickSpotData
{
    // SpotBase [0..19]
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int POS { get; set; }
    [Key(2)] public int OC_00 { get; set; } = 1;
    [Key(3)] public int OC_02 { get; set; } = 1;
    [Key(4)] public int OC_04 { get; set; } = 1;
    [Key(5)] public int OC_06 { get; set; } = 1;
    [Key(6)] public int OC_08 { get; set; } = 1;
    [Key(7)] public int OC_10 { get; set; } = 1;
    [Key(8)] public int OC_12 { get; set; } = 1;
    [Key(9)] public int OC_14 { get; set; } = 1;
    [Key(10)] public int OC_16 { get; set; } = 1;
    [Key(11)] public int OC_18 { get; set; } = 1;
    [Key(12)] public int OC_20 { get; set; } = 1;
    [Key(13)] public int OC_22 { get; set; } = 1;
    [Key(14)] public int WEA_FIN { get; set; } = 1;
    [Key(15)] public int WEA_CLO { get; set; } = 1;
    [Key(16)] public int WEA_RAI { get; set; } = 1;
    [Key(17)] public int WEA_SNO { get; set; } = 1;
    [Key(18)] public int WEA_AFR { get; set; } = 1;
    [Key(19)] public int KILL { get; set; }
    // GimmickSpot [20..21]
    [Key(20)] public int DF { get; set; }
    [Key(21)] public int STA { get; set; }
}

[MessagePackObject]
public class EnemySpotData
{
    // SpotBase [0..19]
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int POS { get; set; }
    [Key(2)] public int OC_00 { get; set; } = 1;
    [Key(3)] public int OC_02 { get; set; } = 1;
    [Key(4)] public int OC_04 { get; set; } = 1;
    [Key(5)] public int OC_06 { get; set; } = 1;
    [Key(6)] public int OC_08 { get; set; } = 1;
    [Key(7)] public int OC_10 { get; set; } = 1;
    [Key(8)] public int OC_12 { get; set; } = 1;
    [Key(9)] public int OC_14 { get; set; } = 1;
    [Key(10)] public int OC_16 { get; set; } = 1;
    [Key(11)] public int OC_18 { get; set; } = 1;
    [Key(12)] public int OC_20 { get; set; } = 1;
    [Key(13)] public int OC_22 { get; set; } = 1;
    [Key(14)] public int WEA_FIN { get; set; } = 1;
    [Key(15)] public int WEA_CLO { get; set; } = 1;
    [Key(16)] public int WEA_RAI { get; set; } = 1;
    [Key(17)] public int WEA_SNO { get; set; } = 1;
    [Key(18)] public int WEA_AFR { get; set; } = 1;
    [Key(19)] public int KILL { get; set; }
    // EnemySpot [20..22]
    [Key(20)] public int DF { get; set; }
    [Key(21)] public int LV { get; set; } = 1;
    [Key(22)] public string RP { get; set; } = string.Empty;
}

[MessagePackObject]
public class NpcSpotData
{
    // SpotBase [0..19]
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int POS { get; set; }
    [Key(2)] public int OC_00 { get; set; } = 1;
    [Key(3)] public int OC_02 { get; set; } = 1;
    [Key(4)] public int OC_04 { get; set; } = 1;
    [Key(5)] public int OC_06 { get; set; } = 1;
    [Key(6)] public int OC_08 { get; set; } = 1;
    [Key(7)] public int OC_10 { get; set; } = 1;
    [Key(8)] public int OC_12 { get; set; } = 1;
    [Key(9)] public int OC_14 { get; set; } = 1;
    [Key(10)] public int OC_16 { get; set; } = 1;
    [Key(11)] public int OC_18 { get; set; } = 1;
    [Key(12)] public int OC_20 { get; set; } = 1;
    [Key(13)] public int OC_22 { get; set; } = 1;
    [Key(14)] public int WEA_FIN { get; set; } = 1;
    [Key(15)] public int WEA_CLO { get; set; } = 1;
    [Key(16)] public int WEA_RAI { get; set; } = 1;
    [Key(17)] public int WEA_SNO { get; set; } = 1;
    [Key(18)] public int WEA_AFR { get; set; } = 1;
    [Key(19)] public int KILL { get; set; }
    // NPCSpot [20]
    [Key(20)] public int DF { get; set; }
}

[MessagePackObject]
public class FieldDataPayload
{
    [Key(0)] public PickupSpotData[] SPT { get; set; } = [];
    [Key(1)] public GimmickSpotData[] GIM { get; set; } = [];
    [Key(2)] public EnemySpotData[] ENS { get; set; } = [];
    [Key(3)] public NpcSpotData[] NPC { get; set; } = [];
    [Key(4)] public string EXPR { get; set; } = string.Empty;
}

[MessagePackObject]
public class FieldEnterResponse : ResponseData<FieldDataPayload>
{
}

[MessagePackObject]
public class SpotPickRequest
{
    [Key(0)] public int PP { get; set; }
    [Key(1)] public long US { get; set; }
}

[MessagePackObject]
public class SpotPickData
{
    [Key(0)] public PickupSpotData[] SPT_UP { get; set; } = [];
}

[MessagePackObject]
public class SpotPickResponse : ResponseData<SpotPickData>
{
}

[MessagePackObject]
public class GateRequest
{
    [Key(0)] public int GT { get; set; }
}

[MessagePackObject]
public class GateOpenInfoData
{
    [Key(0)] public UnlockGateListData GT { get; set; } = new();
    [Key(1)] public int UNM { get; set; }
}

[MessagePackObject]
public class GateInfoResponse : ResponseData<GateOpenInfoData>
{
}

[MessagePackObject]
public class StrageExpandDetailData
{
    [Key(0)] public int CNT { get; set; }
    [Key(1)] public int MAX { get; set; }
    [Key(2)] public int NOW { get; set; }
    [Key(3)] public int NEXT { get; set; }
    [Key(4)] public int PRC { get; set; }
}

[MessagePackObject]
public class StrageExpandInfoData
{
    [Key(0)] public StrageExpandDetailData ENL { get; set; } = new();
}

[MessagePackObject]
public class StrageExpandResponse : ResponseData<StrageExpandInfoData>
{
}

#endregion

#region Battle Start & Finish

[MessagePackObject]
public class BattleStartRequest
{
    [Key(0)] public int BT { get; set; }
}

[MessagePackObject]
public class ElementPowerData
{
    [Key(0)] public int FIRE { get; set; }
    [Key(1)] public int WATER { get; set; }
    [Key(2)] public int WIND { get; set; }
    [Key(3)] public int EARTH { get; set; }
    [Key(4)] public int LIGHT { get; set; }
    [Key(5)] public int DARK { get; set; }
}

[MessagePackObject]
public class ParamBaseData
{
    [Key(0)] public int SATK { get; set; }
    [Key(1)] public int SDEF { get; set; }
    [Key(2)] public int MATK { get; set; }
    [Key(3)] public int MDEF { get; set; }
    [Key(4)] public int SPD { get; set; }
    [Key(5)] public int SDA { get; set; }
    [Key(6)] public int LDA { get; set; }
    [Key(7)] public int QTH { get; set; }
    [Key(8)] public int DDG { get; set; }
    [Key(9)] public int SADD { get; set; }
    [Key(10)] public int RST_SLP { get; set; }
    [Key(11)] public int RST_PSN { get; set; }
    [Key(12)] public int RST_BRN { get; set; }
    [Key(13)] public int RST_FRZ { get; set; }
    [Key(14)] public int RST_CUS { get; set; }
    [Key(15)] public int RST_DRK { get; set; }
    [Key(16)] public int RST_PRZ { get; set; }
    [Key(17)] public int RST_SLN { get; set; }
    [Key(18)] public int RST_SLW { get; set; }
    [Key(19)] public int RST_STN { get; set; }
    [Key(20)] public ElementPowerData ELM { get; set; } = new();
}

[MessagePackObject]
public class CharaSpecData
{
    // ParamBase [0..20]
    [Key(0)] public int SATK { get; set; }
    [Key(1)] public int SDEF { get; set; }
    [Key(2)] public int MATK { get; set; }
    [Key(3)] public int MDEF { get; set; }
    [Key(4)] public int SPD { get; set; }
    [Key(5)] public int SDA { get; set; }
    [Key(6)] public int LDA { get; set; }
    [Key(7)] public int QTH { get; set; }
    [Key(8)] public int DDG { get; set; }
    [Key(9)] public int SADD { get; set; }
    [Key(10)] public int RST_SLP { get; set; }
    [Key(11)] public int RST_PSN { get; set; }
    [Key(12)] public int RST_BRN { get; set; }
    [Key(13)] public int RST_FRZ { get; set; }
    [Key(14)] public int RST_CUS { get; set; }
    [Key(15)] public int RST_DRK { get; set; }
    [Key(16)] public int RST_PRZ { get; set; }
    [Key(17)] public int RST_SLN { get; set; }
    [Key(18)] public int RST_SLW { get; set; }
    [Key(19)] public int RST_STN { get; set; }
    [Key(20)] public ElementPowerData ELM { get; set; } = new();
    // CharaSpec [21..22]
    [Key(21)] public int EXP { get; set; }
    [Key(22)] public int HP { get; set; }
}

[MessagePackObject]
public class BattleEnemyInfoData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int LV { get; set; }
    [Key(3)] public int DR { get; set; }
    [Key(4)] public CharaSpecData SPEC { get; set; } = new();
}

[MessagePackObject]
public class EquipAccessorySlotData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public long ID { get; set; }
}

[MessagePackObject]
public class EquipSlotData
{
    [Key(0)] public long HD { get; set; }
    [Key(1)] public long WR { get; set; }
    [Key(2)] public long WL { get; set; }
    [Key(3)] public long BD { get; set; }
    [Key(4)] public List<EquipAccessorySlotData> AC { get; set; } = [];
    [Key(5)] public int HD_V { get; set; }
    [Key(6)] public int SD_V { get; set; }
}

[MessagePackObject]
public class BattlePlayerInfoData
{
    // CharaDetail [0..9]
    [Key(0)] public int DF { get; set; }
    [Key(1)] public string ICON { get; set; } = string.Empty;
    [Key(2)] public EquipSlotData EQU { get; set; } = new();
    [Key(3)] public List<SubEquipData> SUB { get; set; } = [];
    [Key(4)] public ElementInfoData[] ELM { get; set; } = [];
    [Key(5)] public AppearanceInfoData? MK { get; set; }
    [Key(6)] public CharaStatusData STT { get; set; } = new();
    [Key(7)] public EquipSlotData CD_EQU { get; set; } = new();
    [Key(8)] public int[] CD_V { get; set; } = new int[9];
    [Key(9)] public List<BlazeArtsStatusData> BAL { get; set; } = [];
    // BattlePlayerInfo [10..11]
    [Key(10)] public int NO { get; set; }
    [Key(11)] public int IA { get; set; }
}

[MessagePackObject]
public class ManualItemInfoData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int DF { get; set; }
}

[MessagePackObject]
public class AIItemInfoData
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class BattleStartData
{
    [Key(0)] public BattleEnemyInfoData[] ENM { get; set; } = [];
    [Key(1)] public BattlePlayerInfoData[] PT { get; set; } = [];
    [Key(2)] public ManualItemInfoData[] PT_ITEM { get; set; } = [];
    [Key(3)] public AIItemInfoData[] PT_AI { get; set; } = [];
}

[MessagePackObject]
public class BattleStartResponse : ResponseData<BattleStartData>
{
}

[MessagePackObject]
public class BattleKillEnemyRequest
{
    [Key(0)] public long NO { get; set; }
}

[MessagePackObject]
public class BattleUseItemRequest
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class BattleTargetSkillRequest
{
    [Key(0)] public int[] NO { get; set; } = [];
}

[MessagePackObject]
public class BattleUseSkillRequest
{
    [Key(0)] public int CHARADF { get; set; }
    [Key(1)] public int SKILLDF { get; set; }
    [Key(2)] public BattleTargetSkillRequest? ENMTGT { get; set; }
}

[MessagePackObject]
public class BattleScoreRequest
{
    [Key(0)] public int FACTOR { get; set; }
    [Key(1)] public long SCORE { get; set; }
}

[MessagePackObject]
public class BattleFinishRequest
{
    [Key(0)] public int BT { get; set; }
    [Key(1)] public BattleKillEnemyRequest[] KD { get; set; } = [];
    [Key(2)] public BattleUseItemRequest[] US { get; set; } = [];
    [Key(3)] public int SKL_ACT_CNT { get; set; }
    [Key(4)] public int SKL_L_CNT { get; set; }
    [Key(5)] public List<BattleUseSkillRequest>? USSKL { get; set; }
    [Key(6)] public BattleScoreRequest? SCR { get; set; }
    [Key(7)] public int BA_USG_CNT { get; set; }
    [Key(8)] public int EXTRA_FLAG { get; set; }
}

[MessagePackObject]
public class DropItemInfoData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public long ID { get; set; }
}

[MessagePackObject]
public class BattleResultExpData
{
    [Key(0)] public int LV { get; set; }
    [Key(1)] public int LVCAP { get; set; }
    [Key(2)] public int EXP { get; set; }
    [Key(3)] public int THR_H { get; set; }
    [Key(4)] public int THR_L { get; set; }
}

[MessagePackObject]
public class BattleResultCharaInfoData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public BattleResultExpData BF { get; set; } = new();
    [Key(2)] public BattleResultExpData AF { get; set; } = new();
}

[MessagePackObject]
public class BattleFinishEnemySpotData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public string RP { get; set; } = string.Empty;
    [Key(2)] public int KILL { get; set; }
}

[MessagePackObject]
public class BattleFinishAchieveData
{
    [Key(0)] public string NAME { get; set; } = string.Empty;
}

[MessagePackObject]
public class BattleFinishUpdateQuestData
{
    [Key(0)] public BattleFinishAchieveData[] ACH { get; set; } = [];
}

[MessagePackObject]
public class BattleFinishSkillEffectData
{
    [Key(0)] public int CHARADF { get; set; }
    [Key(1)] public int SKILLDF { get; set; }
    [Key(2)] public BattleFinishData? EFF { get; set; }
}

[MessagePackObject]
public class BattleFinishMiniRankingScoreData
{
    [Key(0)] public int total { get; set; }
    [Key(1)] public int add { get; set; }
    [Key(2)] public double chara { get; set; }
    [Key(3)] public double boost { get; set; }
    [Key(4)] public double reversal { get; set; }
}

[MessagePackObject]
public class BattleFinishData
{
    [Key(0)] public int EXP { get; set; }
    [Key(1)] public int AET { get; set; }
    [Key(2)] public DropItemInfoData[] DR { get; set; } = [];
    [Key(3)] public BattleResultCharaInfoData[] PT { get; set; } = [];
    [Key(4)] public BattleFinishEnemySpotData[] ENS_UP { get; set; } = [];
    [Key(5)] public BattleFinishUpdateQuestData QST { get; set; } = new();
    [Key(6)] public List<BattleFinishSkillEffectData> SKL { get; set; } = [];
    [Key(7)] public BattleFinishMiniRankingScoreData MRS { get; set; } = new();
}

[MessagePackObject]
public class BattleFinishResponse : ResponseData<BattleFinishData>
{
}

#endregion

#region Alchemy & Forge (Composite)

[MessagePackObject]
public class RecipeInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int VL { get; set; }
    [Key(2)] public int NEW { get; set; }
    [Key(3)] public int NUM { get; set; }
    [Key(4)] public string GFDT { get; set; } = string.Empty;
}

[MessagePackObject]
public class RecipeListData
{
    [Key(0)] public List<RecipeInfoData> RCP { get; set; } = [];
}

[MessagePackObject]
public class AlchemyInfoResponse : ResponseData<RecipeListData>
{
}

[MessagePackObject]
public class AlchemyRecipeRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class AlchemyUseItemRequest
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class AlchemyConfirmRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public AlchemyUseItemRequest[] MAT { get; set; } = [];
    [Key(2)] public long FREE { get; set; }
}

[MessagePackObject]
public class TutorialFlagRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class AlchemyAlterRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public AlchemyUseItemRequest[] MAT { get; set; } = [];
    [Key(2)] public long FREE { get; set; }
    [Key(3)] public TutorialFlagRequest? TUTO { get; set; }
}

[MessagePackObject]
public class AlchemyPickTraitRequest
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class CandidateSkillData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int LW { get; set; }
    [Key(2)] public int EV { get; set; }
    [Key(3)] public string LWP { get; set; } = string.Empty;
}

[MessagePackObject]
public class ItemParamData
{
    // ParamBase [0..20]
    [Key(0)] public int SATK { get; set; }
    [Key(1)] public int SDEF { get; set; }
    [Key(2)] public int MATK { get; set; }
    [Key(3)] public int MDEF { get; set; }
    [Key(4)] public int SPD { get; set; }
    [Key(5)] public int SDA { get; set; }
    [Key(6)] public int LDA { get; set; }
    [Key(7)] public int QTH { get; set; }
    [Key(8)] public int DDG { get; set; }
    [Key(9)] public int SADD { get; set; }
    [Key(10)] public int RST_SLP { get; set; }
    [Key(11)] public int RST_PSN { get; set; }
    [Key(12)] public int RST_BRN { get; set; }
    [Key(13)] public int RST_FRZ { get; set; }
    [Key(14)] public int RST_CUS { get; set; }
    [Key(15)] public int RST_DRK { get; set; }
    [Key(16)] public int RST_PRZ { get; set; }
    [Key(17)] public int RST_SLN { get; set; }
    [Key(18)] public int RST_SLW { get; set; }
    [Key(19)] public int RST_STN { get; set; }
    [Key(20)] public ElementPowerData ELM { get; set; } = new();
    // ItemParam [21]
    [Key(21)] public int EB { get; set; }
}

[MessagePackObject]
public class AlchemyConfirmItemData
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int QTY { get; set; }
    [Key(3)] public CandidateSkillData[]? TRC { get; set; }
    [Key(4)] public ItemParamData EQU { get; set; } = new();
}

[MessagePackObject]
public class AlchemyConfirmData
{
    [Key(0)] public AlchemyConfirmItemData GET { get; set; } = new();
}

[MessagePackObject]
public class AlchemyConfirmResponse : ResponseData<AlchemyConfirmData>
{
}

[MessagePackObject]
public class AlchemyAlterData
{
    [Key(0)] public int GRT { get; set; }
    [Key(1)] public long RNK_PT { get; set; }
}

[MessagePackObject]
public class AlchemyAlterResponse : ResponseData<AlchemyAlterData>
{
}

[MessagePackObject]
public class ForgeSummaryCategoryRequest
{
    [Key(0)] public int CT { get; set; }
}

[MessagePackObject]
public class ForgeSummaryRequest
{
    [Key(0)] public List<ForgeSummaryCategoryRequest> CATEG { get; set; } = [];
}

[MessagePackObject]
public class ForgeInfoRequest
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class ForgeFeedRequest
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class ForgeEnforceRequest
{
    [Key(0)] public long TAR { get; set; }
    [Key(1)] public ForgeFeedRequest[] EXP { get; set; } = [];
    [Key(2)] public TutorialFlagRequest? TUTO { get; set; }
}

[MessagePackObject]
public class ForgeLevelInfoData
{
    [Key(0)] public int MIN_LV { get; set; }
    [Key(1)] public int MAX_LV { get; set; }
}

[MessagePackObject]
public class CompositeInfoData
{
    [Key(0)] public double MAG { get; set; }
    [Key(1)] public int QTLM { get; set; }
}

[MessagePackObject]
public class CompositeInventoryStatusData
{
    [Key(0)] public int LV { get; set; }
    [Key(1)] public int LVCAP { get; set; }
    [Key(2)] public int LVBRK { get; set; }
    [Key(3)] public int EXP { get; set; }
}

[MessagePackObject]
public class CompositeTargetData
{
    // InventoryInfo [0..12]
    [Key(0)] public long ID { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int CATEG { get; set; }
    [Key(3)] public int QTY { get; set; }
    [Key(4)] public int QTYLM { get; set; }
    [Key(5)] public int QUA { get; set; }
    [Key(6)] public CompositeInventoryStatusData STT { get; set; } = new();
    [Key(7)] public int TRT { get; set; }
    [Key(8)] public int HLD { get; set; }
    [Key(9)] public int EC { get; set; }
    [Key(10)] public int PLC { get; set; }
    [Key(11)] public int NEW { get; set; }
    [Key(12)] public int QTEXP { get; set; }
    // CompositeTarget [13..16]
    [Key(13)] public ForgeLevelInfoData LV_LIMIT { get; set; } = new();
    [Key(14)] public FormulaData EXP_COEF { get; set; } = new();
    [Key(15)] public ForgeLevelInfoData LV_LIMIT_FORGE_QTY { get; set; } = new();
    [Key(16)] public FormulaData EXP_COEF_FORGE_QTY { get; set; } = new();
}

[MessagePackObject]
public class CompositeMaterialData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public long ID { get; set; }
    [Key(2)] public int QTY { get; set; }
    [Key(3)] public int EXP { get; set; }
    [Key(4)] public int BRK { get; set; }
    [Key(5)] public int HLD { get; set; }
    [Key(6)] public CompositeInventoryStatusData STT { get; set; } = new();
    [Key(7)] public int TRT { get; set; }
    [Key(8)] public int QTEXP { get; set; }
    [Key(9)] public int PLC { get; set; }
    [Key(10)] public int QTYLM { get; set; }
}

[MessagePackObject]
public class CompositeInfoResponseData
{
    [Key(0)] public CompositeInfoData INFO { get; set; } = new();
    [Key(1)] public CompositeTargetData TAR { get; set; } = new();
    [Key(2)] public List<CompositeMaterialData> MAT { get; set; } = [];
}

[MessagePackObject]
public class ForgeInfoResponse : ResponseData<CompositeInfoResponseData>
{
}

[MessagePackObject]
public class RespireResultItemData
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int QTY { get; set; }
    [Key(3)] public int TRT { get; set; }
}

[MessagePackObject]
public class RespireForgeResultExpData
{
    [Key(0)] public int LV { get; set; }
    [Key(1)] public int EXP { get; set; }
    [Key(2)] public int LVCAP { get; set; }
    [Key(3)] public int LVBRK { get; set; }
    [Key(4)] public int QTEXP { get; set; }
    [Key(5)] public int QTY { get; set; }
}

[MessagePackObject]
public class RespireForgeResultData
{
    [Key(0)] public int SUC { get; set; }
    [Key(1)] public int MN { get; set; }
    [Key(2)] public RespireForgeResultExpData BF { get; set; } = new();
    [Key(3)] public RespireForgeResultExpData AF { get; set; } = new();
}

[MessagePackObject]
public class RespireResultData
{
    [Key(0)] public RespireResultItemData GET { get; set; } = new();
    [Key(1)] public RespireForgeResultData INFO { get; set; } = new();
}

[MessagePackObject]
public class ForgeResultResponse : ResponseData<RespireResultData>
{
}

#endregion

#region Gacha

[MessagePackObject]
public class GachaPriceInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT_1 { get; set; }
    [Key(2)] public int CNT_10 { get; set; }
    [Key(3)] public int CNT_P { get; set; }
}

[MessagePackObject]
public class GachaLimitInfoData
{
    [Key(0)] public int NUM { get; set; }
    [Key(1)] public int NUM_1 { get; set; }
    [Key(2)] public int NUM_10 { get; set; }
    [Key(3)] public int NUM_P { get; set; }
    [Key(4)] public int NOD_1 { get; set; }
    [Key(5)] public int NOD_10 { get; set; }
    [Key(6)] public int NOD_P { get; set; }
    [Key(7)] public int CNT { get; set; }
    [Key(8)] public int CNT_1 { get; set; }
    [Key(9)] public int CNT_10 { get; set; }
    [Key(10)] public int CNT_P { get; set; }
    [Key(11)] public int COD_1 { get; set; }
    [Key(12)] public int COD_10 { get; set; }
    [Key(13)] public int COD_P { get; set; }
}

[MessagePackObject]
public class GachaSellInfoData
{
    [Key(0)] public int SELLID { get; set; }
    [Key(1)] public int SELLGRPID { get; set; }
    [Key(2)] public int WTHDF { get; set; }
    [Key(3)] public int PAYONLY { get; set; }
    [Key(4)] public int WTHCNT { get; set; }
    [Key(5)] public int LOTCNT { get; set; }
    [Key(6)] public int WL_LMT { get; set; }
    [Key(7)] public int WL_CNT { get; set; }
    [Key(8)] public int DAY_LMT { get; set; }
    [Key(9)] public int DAY_CNT { get; set; }
}

[MessagePackObject]
public class GachaEventInfoData
{
    [Key(0)] public int SALE { get; set; }
    [Key(1)] public int EVE { get; set; }
}

[MessagePackObject]
public class GachaProductionInfoData
{
    [Key(0)] public string STA { get; set; } = string.Empty;
    [Key(1)] public string END { get; set; } = string.Empty;
}

[MessagePackObject]
public class GachaDataItem
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CATEG { get; set; }
    [Key(2)] public int ICON { get; set; }
    [Key(3)] public string IMG { get; set; } = string.Empty;
    [Key(4)] public string NAME { get; set; } = string.Empty;
    [Key(5)] public string DESC { get; set; } = string.Empty;
    [Key(6)] public ShopBannerData BNR { get; set; } = new();
    [Key(7)] public ShopBannerData BNR_L { get; set; } = new();
    [Key(8)] public GachaEventInfoData MRK { get; set; } = new();
    [Key(9)] public GachaProductionInfoData PRD { get; set; } = new();
    [Key(10)] public GachaLimitInfoData LMT { get; set; } = new();
    [Key(11)] public GachaPriceInfoData[] PRC { get; set; } = [];
    [Key(12)] public List<GachaSellInfoData> SELL { get; set; } = [];
    [Key(13)] public string DISPORDER { get; set; } = string.Empty;
}

[MessagePackObject]
public class GachaInfoData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public string NAME { get; set; } = string.Empty;
    [Key(2)] public GachaDataItem[] LIST { get; set; } = [];
}

[MessagePackObject]
public class GachaInfoListData
{
    [Key(0)] public List<GachaInfoData> CTG { get; set; } = [];
}

[MessagePackObject]
public class GachaInfoResponse : ResponseData<GachaInfoListData>
{
}

[MessagePackObject]
public class GachaShowRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class GachaShowAccessoryData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int DF { get; set; }
}

[MessagePackObject]
public class GachaShowCoordinateData
{
    [Key(0)] public int GEN { get; set; }
    [Key(1)] public int HD { get; set; }
    [Key(2)] public int BD { get; set; }
    [Key(3)] public int WR { get; set; }
    [Key(4)] public int WL { get; set; }
    [Key(5)] public List<GachaShowAccessoryData> AC { get; set; } = [];
}

[MessagePackObject]
public class GachaShowCharaData
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class GachaShowItemData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int QTY { get; set; }
    [Key(2)] public int[] TRT { get; set; } = [];
    [Key(3)] public int LV { get; set; }
}

[MessagePackObject]
public class GachaShowPickupInfoData
{
    [Key(0)] public List<GachaShowCoordinateData>? CRD { get; set; }
    [Key(1)] public List<GachaShowCharaData>? CHR { get; set; }
    [Key(2)] public List<GachaShowItemData>? ITM { get; set; }
}

[MessagePackObject]
public class PurchaseBenefitData
{
    [Key(0)] public int SELL_ID { get; set; }
    [Key(1)] public int PUR_CNT { get; set; }
    [Key(2)] public int REWARD_ID { get; set; }
}

[MessagePackObject]
public class GachaShowBenefitData
{
    [Key(0)] public PurchaseBenefitData BENE { get; set; } = new();
    [Key(1)] public RewardInfoExtData[] INFO { get; set; } = [];
}

[MessagePackObject]
public class ShopGachaShowData
{
    [Key(0)] public GachaShowPickupInfoData PKU { get; set; } = new();
    [Key(1)] public List<GachaShowBenefitData> BENEINFO { get; set; } = [];
}

[MessagePackObject]
public class ShopGachaShowResponse : ResponseData<ShopGachaShowData>
{
}

[MessagePackObject]
public class GachaLotRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int SELLID { get; set; }
}

[MessagePackObject]
public class GachaLotSimpleRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class GachaLotPriceInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT { get; set; }
}

[MessagePackObject]
public class GachaLotGetItemData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int TRT { get; set; }
}

[MessagePackObject]
public class GachaLotResultData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int NEW { get; set; }
    [Key(3)] public int GRD { get; set; }
    [Key(4)] public int WTH { get; set; }
    [Key(5)] public long ID { get; set; }
    [Key(6)] public int QTY { get; set; }
    [Key(7)] public int TRT { get; set; }
    [Key(8)] public int LV { get; set; }
    [Key(9)] public List<GachaLotGetItemData> MAT { get; set; } = [];
}

[MessagePackObject]
public class GachaLotBeneInfoData
{
    [Key(0)] public int SELLGRPID { get; set; }
    [Key(1)] public int GACHACNT { get; set; }
    [Key(2)] public List<long> REWARDLIST { get; set; } = [];
}

[MessagePackObject]
public class ShopGachaLotData
{
    [Key(0)] public GachaLotPriceInfoData[] PRC { get; set; } = [];
    [Key(1)] public List<GachaLotResultData> LOT { get; set; } = [];
    [Key(2)] public List<GachaLotBeneInfoData> BEN { get; set; } = [];
}

[MessagePackObject]
public class ShopGachaLotResponse : ResponseData<ShopGachaLotData>
{
}

[MessagePackObject]
public class GachaDisassembleLotRequest
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public long ID { get; set; }
}

[MessagePackObject]
public class GachaDisassembleRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public List<GachaDisassembleLotRequest> LOT { get; set; } = [];
}

[MessagePackObject]
public class GachaDisassembleItemData
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class ShopGachaDisassembleData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public List<GachaDisassembleItemData> GET { get; set; } = [];
}

[MessagePackObject]
public class ShopGachaDisassembleResponse : ResponseData<ShopGachaDisassembleData[]>
{
}

#endregion

#region Quest / Party / Present

[MessagePackObject]
public class QuestStartRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public TutorialFlagRequest? TUTO { get; set; }
}

[MessagePackObject]
public class QuestAchieveRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class QuestGiveupRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class QuestDepartureRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public TutorialFlagRequest? TUTO { get; set; }
}

[MessagePackObject]
public class QuestDeliveryItemRequest
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class QuestDeliverRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public QuestDeliveryItemRequest[] DLV { get; set; } = [];
}

[MessagePackObject]
public class QuestInfoData
{
    // ResponseDetailBase [0..2]
    [Key(0)] public int DF { get; set; }
    [Key(1)] public string NAME { get; set; } = string.Empty;
    [Key(2)] public string DESC { get; set; } = string.Empty;
    // QuestInfo [3..4]
    [Key(3)] public string ST { get; set; } = string.Empty;
    [Key(4)] public string LT { get; set; } = string.Empty;
}

[MessagePackObject]
public class QuestStartData
{
    [Key(0)] public QuestInfoData QST { get; set; } = new();
}

[MessagePackObject]
public class QuestStartResponse : ResponseData<QuestStartData>
{
}

[MessagePackObject]
public class QuestDeliverPresentData
{
    [Key(0)] public int CNT { get; set; }
}

[MessagePackObject]
public class QuestDeliverData
{
    [Key(0)] public QuestInfoData QST { get; set; } = new();
    [Key(1)] public QuestDeliverPresentData PNT { get; set; } = new();
}

[MessagePackObject]
public class QuestDeliverResponse : ResponseData<QuestDeliverData>
{
}

[MessagePackObject]
public class QuestGiveupData
{
    [Key(0)] public int GV { get; set; }
}

[MessagePackObject]
public class QuestGiveupResponse : ResponseData<QuestGiveupData>
{
}

[MessagePackObject]
public class PartyItemChooseRequest
{
    [Key(0)] public PartyItemData[] ITEM { get; set; } = [];
    [Key(1)] public PartyItemData[] AI { get; set; } = [];
    [Key(2)] public TutorialFlagRequest? TUTO { get; set; }
}

[MessagePackObject]
public class PartyItemChooseResponse : ResponseData<PartyItemInfoData>
{
}

[MessagePackObject]
public class PartyEquipInfoRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CT { get; set; }
}

[MessagePackObject]
public class PartyEquipChooseRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public EquipSlotData EQU { get; set; } = new();
    [Key(2)] public TutorialFlagRequest? TUTO { get; set; }
    [Key(3)] public int[]? CD_V { get; set; }
}

[MessagePackObject]
public class PartyEquipRecommendRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int EQUIP_FRAME { get; set; }
    [Key(2)] public int STATUS_PRIORITY { get; set; }
}

[MessagePackObject]
public class CharaDetailExactData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public string ICON { get; set; } = string.Empty;
    [Key(2)] public EquipSlotData EQU { get; set; } = new();
    [Key(3)] public List<SubEquipData> SUB { get; set; } = [];
    [Key(4)] public ElementInfoData[] ELM { get; set; } = [];
    [Key(5)] public AppearanceInfoData? MK { get; set; }
    [Key(6)] public CharaStatusData STT { get; set; } = new();
    [Key(7)] public EquipSlotData CD_EQU { get; set; } = new();
    [Key(8)] public int[] CD_V { get; set; } = new int[9];
    [Key(9)] public List<BlazeArtsStatusData> BAL { get; set; } = [];
}

[MessagePackObject]
public class PartyEquipRecommendData
{
    [Key(0)] public CharaDetailExactData CH { get; set; } = new();
}

[MessagePackObject]
public class PresentIdRequest
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class PresentReceiveRequest
{
    [Key(0)] public PresentIdRequest[] LIST { get; set; } = [];
}

[MessagePackObject]
public class PresentReceiveItemResultData
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public int REASON { get; set; }
}

[MessagePackObject]
public class PresentReceiveData
{
    [Key(0)] public List<PresentReceiveItemResultData> PRD { get; set; } = [];
    [Key(1)] public int SORECE { get; set; }
}

[MessagePackObject]
public class PresentReceiveResponse : ResponseData<PresentReceiveData>
{
}

[MessagePackObject]
public class PlayerInfoData
{
    // UserDetailBase [0..7]
    [Key(0)] public long UID { get; set; }
    [Key(1)] public string UCD { get; set; } = string.Empty;
    [Key(2)] public string NA { get; set; } = string.Empty;
    [Key(3)] public DegreeInfoData? TTL { get; set; }
    [Key(4)] public string CMT { get; set; } = string.Empty;
    [Key(5)] public int LAR { get; set; }
    [Key(6)] public string LAT { get; set; } = string.Empty;
    [Key(7)] public string LLT { get; set; } = string.Empty;

    // UserDetail [8..19]
    [Key(8)] public int LV { get; set; } = 1;
    [Key(9)] public int LVCAP { get; set; } = 20;
    [Key(10)] public int DF { get; set; } = 1;
    [Key(11)] public AppearanceInfoData MK { get; set; } = new();
    [Key(12)] public int GRD { get; set; } = 2;
    [Key(13)] public int EXP { get; set; }
    [Key(14)] public int FDM { get; set; }
    [Key(15)] public EquipDataModel EQU { get; set; } = new();
    [Key(16)] public List<SubEquipData> SUB { get; set; } = [];
    [Key(17)] public List<InventoryInfoData> INV { get; set; } = [];
    [Key(18)] public EquipDataModel CD_EQU { get; set; } = new();
    [Key(19)] public int[] CD_V { get; set; } = new int[9];

    // PlayerInfo [20]
    [Key(20)] public DegreeInfoData[] TTLS { get; set; } = [];
}

[MessagePackObject]
public class ProfileInfoResponse : ResponseData<PlayerInfoData>
{
}

#endregion

#region Extended Albus Field, Gimmick, Item, Inventory & Battle Join APIs

[MessagePackObject]
public class GimmickActivateRequest
{
    [Key(0)] public int GI { get; set; }
    [Key(1)] public long ITEM { get; set; }
}

[MessagePackObject]
public class GimmickActivateData
{
    [Key(0)] public bool ACT { get; set; }
}

[MessagePackObject]
public class GimmickActivateResponse : ResponseData<GimmickActivateData>
{
}

[MessagePackObject]
public class NpcQuestTalkRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class QuestTalkData
{
    [Key(0)] public QuestDetailData? QST { get; set; }
    [Key(1)] public PresentListData? PNT { get; set; }
}

[MessagePackObject]
public class QuestTalkResponse : ResponseData<QuestTalkData>
{
}

[MessagePackObject]
public class FieldItemUseEntry
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class FieldItemUseRequest
{
    [Key(0)] public FieldItemUseEntry[] USE { get; set; } = [];
}

[MessagePackObject]
public class ItemSprinkleData
{
    [Key(0)] public string EXPR { get; set; } = string.Empty;
}

[MessagePackObject]
public class ItemSprinkleResponse : ResponseData<ItemSprinkleData>
{
}

[MessagePackObject]
public class InventorySummaryCategory
{
    [Key(0)] public int CT { get; set; }
}

[MessagePackObject]
public class InventorySummaryRequest
{
    [Key(0)] public InventorySummaryCategory[] CATEG { get; set; } = [];
}

[MessagePackObject]
public class InventoryDropItem
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class InventoryDropRequest
{
    [Key(0)] public InventoryDropItem[] ITEM { get; set; } = [];
}

[MessagePackObject]
public class BattleJoinRequest
{
    [Key(0)] public long USR { get; set; }
}

[MessagePackObject]
public class BattleJoinData
{
    [Key(0)] public BattleEnemyInfoData[] ENM { get; set; } = [];
    [Key(1)] public BattlePlayerInfoData[] PT { get; set; } = [];
    [Key(2)] public BattlePlayerInfoData[] PT_HOST { get; set; } = [];
    [Key(3)] public ManualItemInfoData[] PT_ITEM { get; set; } = [];
    [Key(4)] public AIItemInfoData[] PT_AI { get; set; } = [];
}

[MessagePackObject]
public class BattleJoinResponse : ResponseData<BattleJoinData>
{
}

[MessagePackObject]
public class PartyMemberShowRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class PartyMemberShowData
{
    [Key(0)] public CharaDetailExactData CH { get; set; } = new();
}

[MessagePackObject]
public class PartyMemberShowResponse : ResponseData<PartyMemberShowData>
{
}

[MessagePackObject]
public class FieldDestroyRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class FieldDestroyResponse : ResponseData<FieldDataPayload>
{
}

[MessagePackObject]
public class BattleEscapeRequest
{
    [Key(0)] public int BT { get; set; }
    [Key(1)] public BattleUseItemRequest[] US { get; set; } = [];
    [Key(2)] public int BA_USG_CNT { get; set; }
}

[MessagePackObject]
public class BattleReviveRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class PartyMemberChooseRequest
{
    [Key(0)] public FormationInfoData[] PT { get; set; } = [];
}

[MessagePackObject]
public class InventoryIdRequest
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class InventoryMoveListRequest
{
    [Key(0)] public InventoryDropItem[] LIST { get; set; } = [];
}

[MessagePackObject]
public class InventoryDisposeRequest
{
    [Key(0)] public InventoryDropItem[] ITEM { get; set; } = [];
}

[MessagePackObject]
public class OverwriteWealthAmountData
{
    [Key(0)] public int TYPE { get; set; }
    [Key(1)] public int AMOUNT { get; set; }
}

[MessagePackObject]
public class OverwritePickTraitData
{
    [Key(0)] public Dictionary<string, List<OverwriteWealthAmountData>> WTH_COSTS { get; set; } = new();
    [Key(1)] public List<int> ENABLED_TRT { get; set; } = [];
}

[MessagePackObject]
public class OverwritePickTraitResponse : ResponseData<OverwritePickTraitData>
{
}

[MessagePackObject]
public class OverwriteExecuteRequest
{
    [Key(0)] public long BASE { get; set; }
    [Key(1)] public long MAT { get; set; }
}

[MessagePackObject]
public class OverwriteExecuteData
{
    [Key(0)] public InventoryInfoData? OVERWRITTEN { get; set; }
}

[MessagePackObject]
public class OverwriteExecuteResponse : ResponseData<OverwriteExecuteData>
{
}

[MessagePackObject]
public class RespireFusionRequest
{
    [Key(0)] public long BASE { get; set; }
    [Key(1)] public ForgeFeedRequest[] MAT { get; set; } = [];
}

[MessagePackObject]
public class EquipFavoInfoData
{
    [Key(0)] public string FAV_NAME { get; set; } = string.Empty;
    [Key(1)] public int CHARA_DF { get; set; }
    [Key(2)] public int NO { get; set; }
    [Key(3)] public EquipDataModel FAV_EQUIP { get; set; } = new();
}

[MessagePackObject]
public class EquipFavoSubInfoData
{
    [Key(0)] public string FAV_NAME { get; set; } = string.Empty;
    [Key(1)] public int CHARA_DF { get; set; }
    [Key(2)] public int NO { get; set; }
    [Key(3)] public List<SubEquipData> FAV_SUB { get; set; } = [];
}

[MessagePackObject]
public class EquipFavoListData
{
    [Key(0)] public int MAX { get; set; } = 10;
    [Key(1)] public List<EquipFavoInfoData> FAV { get; set; } = [];
    [Key(2)] public List<EquipFavoInfoData> CD { get; set; } = [];
    [Key(3)] public List<EquipFavoSubInfoData> SUB { get; set; } = [];
}

[MessagePackObject]
public class PartyEquipFavoListResponse : ResponseData<EquipFavoListData>
{
}

[MessagePackObject]
public class PartyEquipFavInfoRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class PartyEquipFavEraseRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int NO { get; set; }
    [Key(2)] public int KIND { get; set; }
}

[MessagePackObject]
public class PartyEquipFavRegisterRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int NO { get; set; }
    [Key(2)] public EquipDataModel? EQU { get; set; }
    [Key(3)] public string NAME { get; set; } = string.Empty;
    [Key(4)] public List<SubEquipData>? SUB { get; set; }
    [Key(5)] public int KIND { get; set; }
}

[MessagePackObject]
public class PartyEquipSubInfoRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class SubEquipInfoData
{
    [Key(0)] public SubEquipData[] SUB { get; set; } = [];
}

[MessagePackObject]
public class SubEquipInfoResponse : ResponseData<SubEquipInfoData>
{
}

[MessagePackObject]
public class PartyEquipSubChooseRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public SubEquipData[] SUB { get; set; } = [];
}

[MessagePackObject]
public class DungeonIdRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class DungeonFloorRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int NO { get; set; }
}

[MessagePackObject]
public class DungeonPosCountData
{
    [Key(0)] public int POS { get; set; }
    [Key(1)] public int CNT { get; set; }
}

[MessagePackObject]
public class DungeonPosInfoData
{
    [Key(0)] public DungeonPosCountData[] SPT { get; set; } = [];
    [Key(1)] public DungeonPosCountData[] GIM { get; set; } = [];
    [Key(2)] public DungeonPosCountData[] ENS { get; set; } = [];
}

[MessagePackObject]
public class DungeonFloorCreateRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int NO { get; set; }
    [Key(2)] public DungeonPosInfoData? PI { get; set; }
}

[MessagePackObject]
public class DungeonDifficultyQuestData
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class DungeonDifficultyData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public string NAME { get; set; } = string.Empty;
    [Key(2)] public int ULK { get; set; }
    [Key(3)] public DungeonDifficultyQuestData[] QST { get; set; } = [];
}

[MessagePackObject]
public class DungeonWayPointData
{
    [Key(0)] public int FLR { get; set; }
    [Key(1)] public int DTY { get; set; }
}

[MessagePackObject]
public class DungeonUnlockData
{
    [Key(0)] public int DTY { get; set; }
}

[MessagePackObject]
public class DungeonInfoData
{
    [Key(0)] public DungeonDifficultyData[] DTY { get; set; } = [];
    [Key(1)] public DungeonWayPointData[] WPT { get; set; } = [];
    [Key(2)] public int REACH_FLR_MAX { get; set; } = 1;
}

[MessagePackObject]
public class DungeonInfoResponse : ResponseData<DungeonInfoData>
{
}

[MessagePackObject]
public class DungeonFloorInfoData
{
    [Key(0)] public int OPN { get; set; } = 1;
    [Key(1)] public int AET { get; set; }
}

[MessagePackObject]
public class DungeonFloorInfoResponse : ResponseData<DungeonFloorInfoData>
{
}

[MessagePackObject]
public class DungeonFieldData
{
    [Key(0)] public FieldDataPayload DGN { get; set; } = new();
    [Key(1)] public int DTY { get; set; } = 1;
    [Key(2)] public DungeonUnlockData[] ULK { get; set; } = [];
    [Key(3)] public int REACH_FLR_MAX { get; set; } = 1;
}

[MessagePackObject]
public class DungeonFieldDataResponse : ResponseData<DungeonFieldData>
{
}

[MessagePackObject]
public class VillageIdRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class VillageInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT { get; set; }
}

[MessagePackObject]
public class VillageInfoResponse : ResponseData<VillageInfoData>
{
}

[MessagePackObject]
public class VillageHealData
{
    [Key(0)] public int HEAL { get; set; } = 1;
}

[MessagePackObject]
public class VillageHealResponse : ResponseData<VillageHealData>
{
}

[MessagePackObject]
public class ShopComInfoRequest
{
    [Key(0)] public int CATEG { get; set; }
}

[MessagePackObject]
public class ShopComShowRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class ShopComSummaryRequest
{
    [Key(0)] public List<int> SHPDF { get; set; } = [];
}

[MessagePackObject]
public class ShopComBuyRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int SELLID { get; set; }
}

[MessagePackObject]
public class ShopEventInfoData
{
    [Key(0)] public int SALE { get; set; }
    [Key(1)] public int EVE { get; set; }
}

[MessagePackObject]
public class ShopProductionInfoData
{
    [Key(0)] public string STA { get; set; } = string.Empty;
    [Key(1)] public string END { get; set; } = string.Empty;
}

[MessagePackObject]
public class ShopLimitInfoData
{
    [Key(0)] public int NUM { get; set; }
    [Key(1)] public int USD { get; set; }
}

[MessagePackObject]
public class ShopLimitTypeInfoData
{
    [Key(0)] public int TYPE { get; set; }
    [Key(1)] public ShopLimitInfoData INFO { get; set; } = new();
}

[MessagePackObject]
public class ShopPriceInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT { get; set; }
}

[MessagePackObject]
public class ShopSellInfoData
{
    [Key(0)] public int SELLID { get; set; }
    [Key(1)] public int SELLGRPID { get; set; }
    [Key(2)] public int WTHDF { get; set; }
    [Key(3)] public int PAYONLY { get; set; }
    [Key(4)] public int WTHCNT { get; set; }
    [Key(5)] public List<ShopLimitTypeInfoData> LMT { get; set; } = [];
}

[MessagePackObject]
public class ShopComItemInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CATEG { get; set; }
    [Key(2)] public int ICON { get; set; }
    [Key(3)] public string IMG { get; set; } = string.Empty;
    [Key(4)] public string NAME { get; set; } = string.Empty;
    [Key(5)] public string KANA { get; set; } = string.Empty;
    [Key(6)] public string DESC { get; set; } = string.Empty;
    [Key(7)] public ShopBannerData BNR { get; set; } = new();
    [Key(8)] public ShopBannerData BNR_L { get; set; } = new();
    [Key(9)] public ShopEventInfoData MRK { get; set; } = new();
    [Key(10)] public ShopProductionInfoData PRD { get; set; } = new();
    [Key(11)] public ShopLimitInfoData LMT { get; set; } = new();
    [Key(12)] public ShopPriceInfoData[] PRC { get; set; } = [];
    [Key(13)] public ShopSellInfoData[] SELL { get; set; } = [];
}

[MessagePackObject]
public class ShopComInfoData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public string NAME { get; set; } = string.Empty;
    [Key(2)] public ShopComItemInfoData[] LIST { get; set; } = [];
}

[MessagePackObject]
public class ShopComInfoListData
{
    [Key(0)] public List<ShopComInfoData> CTG { get; set; } = [];
}

[MessagePackObject]
public class ShopComInfoResponse : ResponseData<ShopComInfoListData>
{
}

[MessagePackObject]
public class ShopComDetailItemData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT { get; set; }
    [Key(2)] public int QTY { get; set; }
    [Key(3)] public int TRT { get; set; }
    [Key(4)] public int LV { get; set; }
}

[MessagePackObject]
public class ShopComDetailData
{
    [Key(0)] public ShopComDetailItemData[] ITM { get; set; } = [];
    [Key(1)] public PresentWealthInfoData[] WTH { get; set; } = [];
}

[MessagePackObject]
public class ShopComShowResponse : ResponseData<ShopComDetailData>
{
}

[MessagePackObject]
public class ShopComDetailInfoEntryData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public ShopComDetailData SCD { get; set; } = new();
}

[MessagePackObject]
public class ShopComDetailInfoListData
{
    [Key(0)] public List<ShopComDetailInfoEntryData> SDIL { get; set; } = [];
}

[MessagePackObject]
public class ShopComSummaryResponse : ResponseData<ShopComDetailInfoListData>
{
}

[MessagePackObject]
public class ShopBuyGetItemData
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int QTY { get; set; }
    [Key(3)] public int TRT { get; set; }
    [Key(4)] public int CNT { get; set; }
}

[MessagePackObject]
public class ShopBuyData
{
    [Key(0)] public ShopBuyGetItemData[] GET { get; set; } = [];
}

[MessagePackObject]
public class ShopBuyResponse : ResponseData<ShopBuyData>
{
}

#endregion
