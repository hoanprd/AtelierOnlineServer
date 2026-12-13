using MessagePack;

namespace AOPrivateServer.Protocol;

/// <summary>
/// Strongly-typed 0-based MessagePack models for Academy, Party, Inventory, Wealth,
/// Quest, Gate, Area, Alchemy, Present, Hunt, and Tutorial responses.
/// Every [Key(n)] index and array length has been verified directly against
/// MessagePack_Formatters_*__Serialize/__Deserialize in exportAOJP.c (JP v3.15.3)
/// and AssetRipperExportFinal/ExportedProject/Assets/Scripts/Assembly-CSharp.
/// </summary>

// ============================================================
// Party (ResponseDataCommon.PTY)
// ============================================================

[MessagePackObject]
public class PartyInfoData
{
    [Key(0)] public PartyItemInfoData? ITM { get; set; }
    [Key(1)] public List<FormationInfoData>? FRM { get; set; }
    [Key(2)] public List<PartyMemberData>? MMB { get; set; }
    [Key(3)] public int BA_USG_CNT { get; set; }
}

[MessagePackObject]
public class PartyItemInfoData
{
    [Key(0)] public PartyItemManualInfoData? MANU { get; set; }
    [Key(1)] public List<PartyItemData>? AUTO { get; set; }
    [Key(2)] public List<PartyItemEnableData>? ENB { get; set; }
}

[MessagePackObject]
public class PartyItemManualInfoData
{
    [Key(0)] public int LIM { get; set; } = 4;
    [Key(1)] public List<PartyItemData> LIST { get; set; } = [];
}

[MessagePackObject]
public class PartyItemData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int CNT { get; set; }
}

/// <summary>
/// PartyItemInfo.EnableItem : ResponseBase (verified 2-element array: [0]=DF, [1]=CATEG).
/// </summary>
[MessagePackObject]
public class PartyItemEnableData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CATEG { get; set; }
}

[MessagePackObject]
public class FormationInfoData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int IA { get; set; }
}

/// <summary>
/// PartyMember (verified 19-element array 0..18 in PartyMemberFormatter__Serialize).
/// </summary>
[MessagePackObject]
public class PartyMemberData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int GEN { get; set; }
    [Key(2)] public string NA { get; set; } = string.Empty;
    [Key(3)] public string ICON { get; set; } = "./hero.png";
    [Key(4)] public string DESC { get; set; } = string.Empty;
    [Key(5)] public int CTG { get; set; } = 1;
    [Key(6)] public int LV { get; set; } = 1;
    [Key(7)] public int EXP { get; set; }
    [Key(8)] public EquipDataModel? EQU { get; set; }
    [Key(9)] public EquipFavoriteData[]? FAV { get; set; }
    [Key(10)] public AppearanceInfoData? MK { get; set; }
    [Key(11)] public int GRD { get; set; } = 2;
    [Key(12)] public int FDM { get; set; }
    [Key(13)] public int LVCAP { get; set; } = 20;
    [Key(14)] public EquipDataModel? CD_EQU { get; set; }
    [Key(15)] public int[]? CD_V { get; set; }
    [Key(16)] public List<ExpTableData>? EXP_LV { get; set; }
    [Key(17)] public MemberRoleData? ROLE { get; set; }
    [Key(18)] public List<BlazeArtsStatusData>? BAL { get; set; }
}

[MessagePackObject]
public class EquipAccessoryData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public long ID { get; set; }
}

/// <summary>
/// EquipData (7-element array 0..6).
/// </summary>
[MessagePackObject]
public class EquipDataModel
{
    [Key(0)] public long HD { get; set; }
    [Key(1)] public long WR { get; set; }
    [Key(2)] public long WL { get; set; }
    [Key(3)] public long BD { get; set; }
    [Key(4)] public List<EquipAccessoryData>? AC { get; set; }
    [Key(5)] public int HD_V { get; set; }
    [Key(6)] public int SD_V { get; set; }
}

/// <summary>
/// EquipFavorite : EquipData (verified 8-element array 0..7 in EquipFavoriteFormatter__Serialize).
/// </summary>
[MessagePackObject]
public class EquipFavoriteData : EquipDataModel
{
    [Key(7)] public int ID { get; set; }
}

[MessagePackObject]
public class SubEquipData
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public int NO { get; set; }
}

[MessagePackObject]
public class ElementInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int ATK { get; set; }
    [Key(2)] public int DEF { get; set; }
}

[MessagePackObject]
public class CharaStatusData
{
    [Key(0)] public int LV { get; set; } = 1;
    [Key(1)] public int EXP { get; set; }
    [Key(2)] public int GRD { get; set; } = 2;
    [Key(3)] public int FDM { get; set; }
    [Key(4)] public int LVCAP { get; set; } = 20;
    [Key(5)] public int SEL { get; set; }
}

[MessagePackObject]
public class BlazeArtsStatusData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int EXP { get; set; }
    [Key(2)] public int LV { get; set; } = 1;
    [Key(3)] public int LVCAP { get; set; } = 10;
    [Key(4)] public int SKILLDF { get; set; }
}

[MessagePackObject]
public class ExpTableData
{
    [Key(0)] public int LV { get; set; }
    [Key(1)] public long MIN { get; set; }
    [Key(2)] public long MAX { get; set; }
}

[MessagePackObject]
public class MemberRoleData
{
    [Key(0)] public int ROLETYPE { get; set; }
    [Key(1)] public int FID { get; set; }
    [Key(2)] public string ROLETM { get; set; } = string.Empty;
}

// ============================================================
// Inventory (ResponseDataCommon.INV & INV_ADD)
// ============================================================

[MessagePackObject]
public class InventoryListHaveData
{
    [Key(0)] public int CNT { get; set; }
    [Key(1)] public int SZ { get; set; }
}

[MessagePackObject]
public class InventoryListInfoData
{
    [Key(0)] public InventoryListHaveData CON { get; set; } = new() { CNT = 0, SZ = 500 };
    [Key(1)] public InventoryListHaveData RCK { get; set; } = new() { CNT = 0, SZ = 100 };
}

[MessagePackObject]
public class InventoryStatusData
{
    [Key(0)] public int LV { get; set; }
    [Key(1)] public int LVCAP { get; set; }
    [Key(2)] public int LVBRK { get; set; }
    [Key(3)] public int EXP { get; set; }
}

/// <summary>
/// InventoryInfo (verified 13-element array 0..12 in InventoryInfoFormatter__Serialize).
/// </summary>
[MessagePackObject]
public class InventoryInfoData
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int CATEG { get; set; }
    [Key(3)] public int QTY { get; set; }
    [Key(4)] public int QTYLM { get; set; }
    [Key(5)] public int QUA { get; set; } = 1;
    [Key(6)] public InventoryStatusData? STT { get; set; }
    [Key(7)] public int TRT { get; set; }
    [Key(8)] public int HLD { get; set; }
    [Key(9)] public int EC { get; set; }
    [Key(10)] public int PLC { get; set; }
    [Key(11)] public int NEW { get; set; }
    [Key(12)] public int QTEXP { get; set; }
}

/// <summary>
/// InventoryList (verified 5-element array 0..4 in InventoryListFormatter__Serialize).
/// </summary>
[MessagePackObject]
public class InventoryListData
{
    [Key(0)] public InventoryListInfoData? INFO { get; set; }
    [Key(1)] public List<InventoryInfoData>? CON { get; set; }
    [Key(2)] public List<InventoryInfoData>? RCK { get; set; }
    [Key(3)] public List<InventoryInfoData>? EQU { get; set; }
    [Key(4)] public List<InventoryInfoData>? CD_EQU { get; set; }
}

// ============================================================
// Wealth (ResponseDataCommon.WTH)
// ============================================================

[MessagePackObject]
public class WealthCompensationData
{
    [Key(0)] public int PRC { get; set; }
    [Key(1)] public int GVN { get; set; }
}

/// <summary>
/// WealthInfo : PossessionInfo (verified 2-element array in WealthInfoFormatter__Serialize:
/// [0]=DF, [1]=CHG; PossessionInfo.CNT is [IgnoreMember]!).
/// </summary>
[MessagePackObject]
public class WealthInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public WealthCompensationData CHG { get; set; } = new();
}

[MessagePackObject]
public class PresentWealthInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT { get; set; }
}

[MessagePackObject]
public class WealthListData
{
    [Key(0)] public List<WealthInfoData>? LIST { get; set; }
    [Key(1)] public List<PresentWealthInfoData>? WTH_ADD { get; set; }
}

// ============================================================
// Gates, Areas, Alchemy, Presents, Daily Missions
// ============================================================

[MessagePackObject]
public class UnlockGateData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public string NA { get; set; } = string.Empty;
}

[MessagePackObject]
public class UnlockGateListData
{
    [Key(0)] public UnlockGateData[]? LIST { get; set; }
}

[MessagePackObject]
public class UnlockAreaInfoData
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class UnlockAreaListData
{
    [Key(0)] public UnlockAreaInfoData[]? LIST { get; set; }
}

[MessagePackObject]
public class AlchemyUserInfoData
{
    [Key(0)] public int LV { get; set; } = 1;
    [Key(1)] public int EXP { get; set; }
    [Key(2)] public int EXN { get; set; } = 3;
    [Key(3)] public int EXB { get; set; }
    [Key(4)] public int NRC { get; set; }
    [Key(5)] public List<int>? ULRCP { get; set; }
}

[MessagePackObject]
public class PresentItemInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT { get; set; }
    [Key(2)] public int QTY { get; set; }
    [Key(3)] public int TRT { get; set; }
}

[MessagePackObject]
public class PresentDetailData
{
    [Key(0)] public PresentItemInfoData[]? ITEM { get; set; }
    [Key(1)] public PresentWealthInfoData[]? WTH { get; set; }
}

[MessagePackObject]
public class PresentCharaInfoData
{
    [Key(0)] public int CHARA_DF { get; set; }
    [Key(1)] public int GRD { get; set; }
}

[MessagePackObject]
public class PresentInfoData
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public string TTL { get; set; } = string.Empty;
    [Key(2)] public string MSG { get; set; } = string.Empty;
    [Key(3)] public int ICON { get; set; }
    [Key(4)] public string EPR { get; set; } = string.Empty;
    [Key(5)] public string SND { get; set; } = string.Empty;
    [Key(6)] public PresentItemInfoData[]? ITEM { get; set; }
    [Key(7)] public PresentWealthInfoData[]? WTH { get; set; }
    [Key(8)] public PresentCharaInfoData[]? CHR { get; set; }
}

[MessagePackObject]
public class PresentListData
{
    [Key(0)] public int CNT { get; set; }
    [Key(1)] public List<PresentInfoData>? LIST { get; set; } = [];
}

[MessagePackObject]
public class DailyMissionInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public List<DailyMissionItemData>? LST { get; set; } = [];
}

// ============================================================
// Quests (home/quest2/Summary & ResponseDataCommon.QST)
// ============================================================

[MessagePackObject]
public class DfCntInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int CNT { get; set; }
}

[MessagePackObject]
public class CostInfoData
{
    [Key(0)] public DfCntInfoData? WTH { get; set; }
}

[MessagePackObject]
public class QuestConditionsData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int BDR { get; set; }
    [Key(2)] public int NOW { get; set; }
    [Key(3)] public int QTY { get; set; }
    [Key(4)] public int kind { get; set; }
}

/// <summary>
/// QuestDetail : QuestBase : ResponseDetailBase
/// Verified 35-element array (0x23, keys 0..34) in QuestDetailFormatter__Serialize.
/// </summary>
[MessagePackObject]
public class QuestDetailData
{
    // ResponseDetailBase (0..2)
    [Key(0)] public int DF { get; set; }
    [Key(1)] public string NAME { get; set; } = string.Empty;
    [Key(2)] public string DESC { get; set; } = string.Empty;

    // QuestBase (3..26)
    [Key(3)] public int STT { get; set; }
    [Key(4)] public string TL { get; set; } = string.Empty;
    [Key(5)] public string CHA_ICON { get; set; } = string.Empty;
    [Key(6)] public string QUEST_NO { get; set; } = string.Empty;
    [Key(7)] public int CATEG { get; set; }
    [Key(8)] public int TYPE { get; set; }
    [Key(9)] public long INT_VAL { get; set; }
    [Key(10)] public int LAST_ON { get; set; }
    [Key(11)] public CostInfoData? CST { get; set; }
    [Key(12)] public QuestConditionsData[]? ENM { get; set; }
    [Key(13)] public QuestConditionsData[]? BTL { get; set; }
    [Key(14)] public QuestConditionsData[]? MIX { get; set; }
    [Key(15)] public QuestConditionsData[]? SKL { get; set; }
    [Key(16)] public QuestConditionsData[]? ACTSKL { get; set; }
    [Key(17)] public QuestConditionsData[]? DLV { get; set; }
    [Key(18)] public QuestConditionsData[]? GET { get; set; }
    [Key(19)] public QuestConditionsData[]? PIC { get; set; }
    [Key(20)] public QuestConditionsData[]? REG { get; set; }
    [Key(21)] public QuestConditionsData[]? ARA { get; set; }
    [Key(22)] public QuestConditionsData[]? VIL { get; set; }
    [Key(23)] public QuestConditionsData[]? DUN { get; set; }
    [Key(24)] public QuestConditionsData[]? ARR { get; set; }
    [Key(25)] public QuestConditionsData[]? SPE { get; set; }
    [Key(26)] public QuestConditionsData[]? TALK { get; set; }

    // QuestDetail (27..34)
    [Key(27)] public int CLR { get; set; }
    [Key(28)] public int ALT { get; set; }
    [Key(29)] public int STP { get; set; }
    [Key(30)] public string UL { get; set; } = string.Empty;
    [Key(31)] public int CT { get; set; }
    [Key(32)] public int CC { get; set; }
    [Key(33)] public string LT { get; set; } = string.Empty;
    [Key(34)] public string LC { get; set; } = string.Empty;
}

[MessagePackObject]
public class QuestSummaryData
{
    [Key(0)] public QuestDetailData[] LIST { get; set; } = [];
}

[MessagePackObject]
public class QuestSummaryResponse : ResponseData<QuestSummaryData>
{
}

[MessagePackObject]
public class QuestShowRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class QuestShowData
{
    [Key(0)] public QuestDetailData QST { get; set; } = new();
}

[MessagePackObject]
public class QuestShowResponse : ResponseData<QuestShowData>
{
}

// ============================================================
// Hunt / Treasure Status (com/hunt/Status)
// ============================================================

[MessagePackObject]
public class HuntInfoData
{
    [Key(0)] public int AREADF { get; set; }
    [Key(1)] public int HUNTID { get; set; }
    [Key(2)] public int DTY { get; set; }
    [Key(3)] public string NAME { get; set; } = string.Empty;
    [Key(4)] public string ICON { get; set; } = string.Empty;
    [Key(5)] public int TM { get; set; }
    [Key(6)] public DfCntInfoData? DEPWTH { get; set; }
    [Key(7)] public List<DfCntInfoData>? INSWTH { get; set; }
    [Key(8)] public string DESC { get; set; } = string.Empty;
    [Key(9)] public object? MRK { get; set; }
    [Key(10)] public List<object>? JCND { get; set; }
    [Key(11)] public object? RWD { get; set; }
    [Key(12)] public int STS { get; set; }
    [Key(13)] public int LEFTTM { get; set; }
    [Key(14)] public string CMPDT { get; set; } = string.Empty;
    [Key(15)] public object? HFM { get; set; }
    [Key(16)] public List<object>? HRT { get; set; }
}

[MessagePackObject]
public class HuntStatusData
{
    /// <summary>
    /// MUST be non-null (AcademyLauncher.UpdateTreasureBadge accesses STS.Count without null-check!).
    /// </summary>
    [Key(0)] public List<HuntInfoData> STS { get; set; } = [];
}

[MessagePackObject]
public class HuntStatusResponse : ResponseData<HuntStatusData>
{
}

// ============================================================
// Tutorial Finish (com/tuto/Finish)
// ============================================================

[MessagePackObject]
public class TutorialFinishRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class TutorialFinishData
{
    [Key(0)] public PresentDetailData? RWD { get; set; }
}

[MessagePackObject]
public class TutorialFinishResponse : ResponseData<TutorialFinishData>
{
}

// ============================================================
// Title Missions (com/mission/Title) & Unlock Flags (com/flag/Info)
// (Reuses RewardItemData / RewardWorthData from TutorialAndFieldModels.cs)
// ============================================================

[MessagePackObject]
public class DegreeMissionStepData
{
    [Key(0)] public int STP { get; set; }
    [Key(1)] public int RTY { get; set; }
    [Key(2)] public int BDR { get; set; }
    [Key(3)] public string NAME { get; set; } = string.Empty;
    [Key(4)] public string DESC { get; set; } = string.Empty;
    [Key(5)] public int CLR { get; set; }
    [Key(6)] public int GVN { get; set; }
    [Key(7)] public RewardItemData[] RWD_ITM { get; set; } = Array.Empty<RewardItemData>();
    [Key(8)] public RewardWorthData[] RWD_WTH { get; set; } = Array.Empty<RewardWorthData>();
}

[MessagePackObject]
public class DegreeMissionInfoData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int NOW { get; set; }
    [Key(2)] public int NXT { get; set; }
    [Key(3)] public int BAS { get; set; }
    [Key(4)] public int BDR { get; set; }
    [Key(5)] public int CMP { get; set; }
    [Key(6)] public int CNT { get; set; }
    [Key(7)] public int TYP { get; set; }
    [Key(8)] public int RTY { get; set; }
    [Key(9)] public string NAME { get; set; } = string.Empty;
    [Key(10)] public string DESC { get; set; } = string.Empty;
    [Key(11)] public RewardItemData[] RWD_ITM { get; set; } = Array.Empty<RewardItemData>();
    [Key(12)] public RewardWorthData[] RWD_WTH { get; set; } = Array.Empty<RewardWorthData>();
    [Key(13)] public DegreeMissionStepData[] STPS { get; set; } = Array.Empty<DegreeMissionStepData>();
}

[MessagePackObject]
public class MissionTitleResponse : ResponseData<DegreeMissionInfoData[]>
{
}

[MessagePackObject]
public class UnlockFlagData
{
    [Key(0)] public int flag_df { get; set; }
    [Key(1)] public int flag_vl { get; set; }
}

[MessagePackObject]
public class FlagInfoData
{
    [Key(0)] public List<UnlockFlagData> flags { get; set; } = new();
}

[MessagePackObject]
public class FlagInfoRequest
{
    [Key(0)] public int[]? DF { get; set; }
}

[MessagePackObject]
public class FlagInfoResponse : ResponseData<FlagInfoData>
{
}

[MessagePackObject]
public class ExtraQuestFinishRequest
{
    [Key(0)] public int QUEST_DF { get; set; }
    [Key(1)] public int KEY_CHARA_NUM { get; set; }
}
