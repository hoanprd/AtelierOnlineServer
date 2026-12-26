using MessagePack;

namespace AOOfflineServer.Protocol;

#region Requests (home/grow/*)

[MessagePackObject]
public class GrowCharaRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class GrowItemIdData
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class GrowPotionApplyRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public GrowItemIdData[]? USE { get; set; }
}

[MessagePackObject]
public class GrowFoodApplyRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public GrowItemIdData[]? FOOD { get; set; }
}

[MessagePackObject]
public class GrowBlazeApplyRequest
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public GrowItemIdData[]? USE { get; set; }
    [Key(2)] public int BA { get; set; }
}

#endregion

#region Responses (home/grow/chara/* & home/grow/exceed/*)

[MessagePackObject]
public class GrowCharaPowerupInfo
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class GrowCharaInfo
{
    [Key(0)] public GrowCharaPowerupInfo EXC { get; set; } = new();
}

[MessagePackObject]
public class GrowLevelLimit
{
    [Key(0)] public int MIN_LV { get; set; } = 1;
    [Key(1)] public int MAX_LV { get; set; } = 8;
}

/// <summary>
/// GrowCharaData (verified 4-element array 0..3 in GrowCharaDataFormatter__Serialize).
/// </summary>
[MessagePackObject]
public class GrowCharaData
{
    [Key(0)] public CharaDetailExactData CH { get; set; } = new();
    [Key(1)] public GrowCharaInfo INFO { get; set; } = new();
    [Key(2)] public FormulaData EXP_COEF { get; set; } = new();
    [Key(3)] public GrowLevelLimit LV_LIMIT { get; set; } = new();
}

[MessagePackObject]
public class GrowCharaShowResponse : ResponseData<GrowCharaData>
{
}

[MessagePackObject]
public class GrowExceedPriceData
{
    [Key(0)] public FormulaData EXP_COEF { get; set; } = new();
    [Key(1)] public GrowLevelLimit LV_LIMIT { get; set; } = new();
}

[MessagePackObject]
public class GrowExceedInfoResponse : ResponseData<GrowExceedPriceData>
{
}

/// <summary>
/// ExceedResult : GrowCharaData (verified 5-element array 0..4 in ExceedResultFormatter__Serialize).
/// </summary>
[MessagePackObject]
public class GrowExceedResultData : GrowCharaData
{
    [Key(4)] public int SUC { get; set; }
}

[MessagePackObject]
public class GrowExceedResultResponse : ResponseData<GrowExceedResultData>
{
}

#endregion

#region Responses (home/grow/potion/*)

[MessagePackObject]
public class GrowLvStatusData
{
    [Key(0)] public int LV { get; set; } = 1;
    [Key(1)] public int EXP { get; set; }
    [Key(2)] public int LVCAP { get; set; } = 20;
}

[MessagePackObject]
public class GrowPotionInfoInner
{
    [Key(0)] public GrowLvStatusData LV { get; set; } = new();
}

[MessagePackObject]
public class GrowPotionData
{
    [Key(0)] public GrowPotionInfoInner CH { get; set; } = new();
}

[MessagePackObject]
public class GrowPotionInfoResponse : ResponseData<GrowPotionData>
{
}

[MessagePackObject]
public class GrowPotionParamData
{
    [Key(0)] public int LV { get; set; } = 1;
    [Key(1)] public int EXP { get; set; }
    [Key(2)] public int LVCAP { get; set; } = 20;
    [Key(3)] public int THR_L { get; set; }
    [Key(4)] public int THR_H { get; set; }
}

[MessagePackObject]
public class GrowPotionResultInfo
{
    [Key(0)] public int EXP { get; set; }
    [Key(1)] public GrowPotionParamData BF { get; set; } = new();
    [Key(2)] public GrowPotionParamData AF { get; set; } = new();
}

[MessagePackObject]
public class GrowPotionResultData
{
    [Key(0)] public GrowPotionResultInfo INFO { get; set; } = new();
    [Key(1)] public CharaDetailExactData CH { get; set; } = new();
}

[MessagePackObject]
public class GrowPotionResultResponse : ResponseData<GrowPotionResultData>
{
}

#endregion

#region Responses (home/grow/food/*)

[MessagePackObject]
public class GrowFoodRequestInfo
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int QTY { get; set; }
    [Key(2)] public int IS_UNLOCK_RCP { get; set; }
}

[MessagePackObject]
public class GrowFoodInfoInner
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public List<GrowFoodRequestInfo> RQ { get; set; } = [];
}

[MessagePackObject]
public class GrowFoodInfoData
{
    [Key(0)] public GrowFoodInfoInner FDM { get; set; } = new();
}

[MessagePackObject]
public class GrowFoodInfoResponse : ResponseData<GrowFoodInfoData>
{
}

[MessagePackObject]
public class GrowFoodResultInner
{
    [Key(0)] public int SUC { get; set; }
}

/// <summary>
/// FoodResult : FoodInfo (verified 3-element array 0..2 in FoodResultFormatter__Serialize).
/// </summary>
[MessagePackObject]
public class GrowFoodResultData : GrowFoodInfoData
{
    [Key(1)] public GrowFoodResultInner INFO { get; set; } = new();
    [Key(2)] public CharaDetailExactData CH { get; set; } = new();
}

[MessagePackObject]
public class GrowFoodResultResponse : ResponseData<GrowFoodResultData>
{
}

#endregion

#region Responses (home/grow/blazeartsmateria/*)

[MessagePackObject]
public class GrowBlazeInfoInner
{
    [Key(0)] public GrowLvStatusData LV { get; set; } = new();
    [Key(1)] public List<BlazeArtsStatusData> BA { get; set; } = [];
}

[MessagePackObject]
public class GrowBlazeData
{
    [Key(0)] public GrowBlazeInfoInner CH { get; set; } = new();
}

[MessagePackObject]
public class GrowBlazeInfoResponse : ResponseData<GrowBlazeData>
{
}

[MessagePackObject]
public class GrowBlazeResultData
{
    [Key(0)] public GrowBlazeInfoInner CH { get; set; } = new();
}

[MessagePackObject]
public class GrowBlazeResultResponse : ResponseData<GrowBlazeResultData>
{
}

#endregion
