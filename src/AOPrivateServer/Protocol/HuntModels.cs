using MessagePack;

namespace AOPrivateServer.Protocol;

// ============================================================
// Treasure Hunt (com/hunt/*) — Exact OG v3.15.3 0-based schemas
// Verified via exportAOJP.c & dump.cs
// ============================================================

[MessagePackObject]
public class HuntRateData
{
    [Key(0)] public int SCS { get; set; }
    [Key(1)] public int RATE { get; set; }
}

[MessagePackObject]
public class HuntFormData
{
    [Key(0)] public int FID { get; set; }
    [Key(1)] public List<FormationInfoData> FRM { get; set; } = [];
}

[MessagePackObject]
public class JoinConditionData
{
    [Key(0)] public int CNDID { get; set; }
    [Key(1)] public int ESS { get; set; }
    [Key(2)] public int RATEBNS { get; set; }
    [Key(3)] public int TYPE { get; set; }
    [Key(4)] public List<int> VALS { get; set; } = [];
    [Key(5)] public int ACVBNS { get; set; }
}

[MessagePackObject]
public class EventInfoData
{
    [Key(0)] public int SALE { get; set; }
    [Key(1)] public int EVE { get; set; }
}

[MessagePackObject]
public class HuntRewardData
{
    [Key(0)] public List<PresentItemInfoData> TRS { get; set; } = [];
    [Key(1)] public List<PresentItemInfoData> ITM { get; set; } = [];
    [Key(2)] public int EXP { get; set; }
    [Key(3)] public List<DfCntInfoData> WTH { get; set; } = [];
}

[MessagePackObject]
public class HuntInfoData
{
    [Key(0)] public int AREADF { get; set; }
    [Key(1)] public int HUNTID { get; set; }
    [Key(2)] public int DTY { get; set; }
    [Key(3)] public string NAME { get; set; } = string.Empty;
    [Key(4)] public string ICON { get; set; } = "none";
    [Key(5)] public int TM { get; set; }
    [Key(6)] public DfCntInfoData? DEPWTH { get; set; }
    [Key(7)] public List<DfCntInfoData> INSWTH { get; set; } = [];
    [Key(8)] public string DESC { get; set; } = string.Empty;
    [Key(9)] public EventInfoData MRK { get; set; } = new();
    [Key(10)] public List<JoinConditionData> JCND { get; set; } = [];
    [Key(11)] public HuntRewardData RWD { get; set; } = new();
    [Key(12)] public int STS { get; set; }
    [Key(13)] public int LEFTTM { get; set; }
    [Key(14)] public string CMPDT { get; set; } = string.Empty;
    [Key(15)] public HuntFormData HFM { get; set; } = new();
    [Key(16)] public List<HuntRateData> HRT { get; set; } = [];
}

[MessagePackObject]
public class HuntStatusData
{
    [Key(0)] public List<HuntInfoData> STS { get; set; } = [];
}

[MessagePackObject]
public class HuntStatusResponse : ResponseData<HuntStatusData>
{
}

[MessagePackObject]
public class HuntSummaryData
{
    [Key(0)] public List<HuntInfoData> SUMMARY { get; set; } = [];
}

[MessagePackObject]
public class HuntSummaryResponse : ResponseData<HuntSummaryData>
{
}

[MessagePackObject]
public class HuntMemberChooseRequest
{
    [Key(0)] public int HUNTID { get; set; }
    [Key(1)] public HuntFormData? HFM { get; set; }
}

[MessagePackObject]
public class HuntMemberChooseData
{
    [Key(0)] public HuntInfoData HUNT { get; set; } = new();
}

[MessagePackObject]
public class HuntMemberChooseResponse : ResponseData<HuntMemberChooseData>
{
}

[MessagePackObject]
public class HuntRecommendRequest
{
    [Key(0)] public int HUNTID { get; set; }
    [Key(1)] public HuntFormData? HFM { get; set; }
}

[MessagePackObject]
public class HuntRecommendData
{
    [Key(0)] public HuntInfoData HUNT { get; set; } = new();
}

[MessagePackObject]
public class HuntRecommendResponse : ResponseData<HuntRecommendData>
{
}

[MessagePackObject]
public class HuntStartRequest
{
    [Key(0)] public int HUNTID { get; set; }
    [Key(1)] public int FID { get; set; }
    [Key(2)] public int RTN { get; set; }
    [Key(3)] public int WTHDF { get; set; }
}

[MessagePackObject]
public class HuntResultData
{
    [Key(0)] public int SCS { get; set; }
    [Key(1)] public HuntRewardData RWD { get; set; } = new();
    [Key(2)] public List<BattleResultCharaInfoData> PT { get; set; } = [];
}

[MessagePackObject]
public class HuntStartData
{
    [Key(0)] public HuntInfoData HUNT { get; set; } = new();
    [Key(1)] public HuntResultData? RSLT { get; set; }
}

[MessagePackObject]
public class HuntStartResponse : ResponseData<HuntStartData>
{
}

[MessagePackObject]
public class HuntResultRequest
{
    [Key(0)] public int FID { get; set; }
    [Key(1)] public int RTN { get; set; }
    [Key(2)] public int WTHDF { get; set; }
}

[MessagePackObject]
public class HuntResultInfoData
{
    [Key(0)] public HuntResultData? RSLT { get; set; }
}

[MessagePackObject]
public class HuntResultResponse : ResponseData<HuntResultInfoData>
{
}
