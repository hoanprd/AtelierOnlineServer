using MessagePack;

namespace AOOfflineServer.Protocol;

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
