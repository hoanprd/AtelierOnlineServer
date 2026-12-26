using MessagePack;

namespace AOOfflineServer.Protocol;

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
