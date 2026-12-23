using MessagePack;

namespace AOPrivateServer.Protocol;

#region MiniRanking & Ranking / Advent Battle DTOs (0-based OG v3.15.3)

[MessagePackObject]
public class MiniRankingBoostInfoData
{
    [Key(0)] public string eneo { get; set; } = string.Empty;
    [Key(1)] public string enec { get; set; } = string.Empty;
}

[MessagePackObject]
public class MiniRankingInfoData
{
    [Key(0)] public int df { get; set; }
    [Key(1)] public string NA { get; set; } = string.Empty;
    [Key(2)] public int type { get; set; }
    [Key(3)] public int wealth_df { get; set; }
    [Key(4)] public string eneo { get; set; } = string.Empty;
    [Key(5)] public string enec { get; set; } = string.Empty;
    [Key(6)] public int[] charaDf { get; set; } = [];
    [Key(7)] public MiniRankingBoostInfoData[] boostTime { get; set; } = [];
    [Key(8)] public double reversal { get; set; } = 1.0;
    [Key(9)] public int score { get; set; }
}

[MessagePackObject]
public class RankingMngInfoData
{
    [Key(0)] public int TYPE { get; set; }
    [Key(1)] public int CYC { get; set; }
    [Key(2)] public string NA { get; set; } = string.Empty;
    [Key(3)] public int STATE { get; set; }
    [Key(4)] public string START_DT { get; set; } = string.Empty;
    [Key(5)] public string END_DT { get; set; } = string.Empty;
    [Key(6)] public string LAST_UPDATE_DT { get; set; } = string.Empty;
    [Key(7)] public int FACTOR { get; set; }
}

[MessagePackObject]
public class RankingUserDataModel
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public string NA { get; set; } = string.Empty;
    [Key(2)] public int RANK { get; set; }
    [Key(3)] public long SCORE { get; set; }
    [Key(4)] public int CH { get; set; }
    [Key(5)] public int TTL_DF { get; set; }
    [Key(6)] public int TTL_ST { get; set; }
}

[MessagePackObject]
public class RankingRewardItemData
{
    [Key(0)] public int TYPE { get; set; }
    [Key(1)] public int DF { get; set; }
    [Key(2)] public int CNT { get; set; }
    [Key(3)] public int QTY { get; set; }
    [Key(4)] public int TRT { get; set; }
    [Key(5)] public int LV { get; set; }
}

[MessagePackObject]
public class RankingRewardInfoData
{
    [Key(0)] public int RANK_MIN { get; set; }
    [Key(1)] public int RANK_MAX { get; set; }
    [Key(2)] public RankingRewardItemData[] REW { get; set; } = [];
    [Key(3)] public long BD_SCORE { get; set; }
}

[MessagePackObject]
public class RankingScoreRewardInfoData
{
    [Key(0)] public long SCORE { get; set; }
    [Key(1)] public RankingRewardItemData[] REW { get; set; } = [];
}

[MessagePackObject]
public class RankingInfoListData
{
    [Key(0)] public List<RankingMngInfoData> LIST { get; set; } = [];
}

[MessagePackObject]
public class TopRankingDataModel
{
    [Key(0)] public RankingMngInfoData INFO { get; set; } = new();
    [Key(1)] public RankingUserDataModel SELF { get; set; } = new();
    [Key(2)] public RankingUserDataModel[] LIST { get; set; } = [];
}

[MessagePackObject]
public class FriendRankingDataModel
{
    [Key(0)] public RankingMngInfoData INFO { get; set; } = new();
    [Key(1)] public RankingUserDataModel SELF { get; set; } = new();
    [Key(2)] public RankingUserDataModel[] LIST { get; set; } = [];
}

[MessagePackObject]
public class RankingTopRewardDataModel
{
    [Key(0)] public RankingUserDataModel SELF { get; set; } = new();
    [Key(1)] public RankingRewardInfoData[] REW { get; set; } = [];
}

[MessagePackObject]
public class RankingScoreRewardDataModel
{
    [Key(0)] public RankingScoreRewardInfoData[] REW_SCORE { get; set; } = [];
}

[MessagePackObject]
public class UserDetailBaseData
{
    [Key(0)] public long UID { get; set; }
    [Key(1)] public string UCD { get; set; } = string.Empty;
    [Key(2)] public string NA { get; set; } = string.Empty;
    [Key(3)] public DegreeInfoData TTL { get; set; } = new();
    [Key(4)] public string CMT { get; set; } = string.Empty;
    [Key(5)] public int LAR { get; set; }
    [Key(6)] public string LAT { get; set; } = string.Empty;
    [Key(7)] public string LLT { get; set; } = string.Empty;
}

[MessagePackObject]
public class PartyCharaInfoData
{
    [Key(0)] public int LV { get; set; }
    [Key(1)] public int LVCAP { get; set; }
    [Key(2)] public int DF { get; set; }
    [Key(3)] public AppearanceInfoData MK { get; set; } = new();
    [Key(4)] public int GRD { get; set; }
    [Key(5)] public int EXP { get; set; }
    [Key(6)] public int FDM { get; set; }
    [Key(7)] public EquipDataModel EQU { get; set; } = new();
    [Key(8)] public List<SubEquipData> SUB { get; set; } = [];
    [Key(9)] public List<InventoryInfoData> INV { get; set; } = [];
    [Key(10)] public EquipDataModel CD_EQU { get; set; } = new();
    [Key(11)] public int[] CD_V { get; set; } = new int[9];
}

[MessagePackObject]
public class RankingPartyInfoDataModel
{
    [Key(0)] public UserDetailBaseData RANKING_PROFILE { get; set; } = new();
    [Key(1)] public PartyCharaInfoData[] RANK_PARTY_INFO { get; set; } = [];
}

// --- Requests ---
[MessagePackObject]
public class RankingShowRequest
{
    [Key(0)] public int TYPE { get; set; }
    [Key(1)] public int CYC { get; set; }
}

[MessagePackObject]
public class RankingPartyInfoRequest
{
    [Key(0)] public long TARGET_ID { get; set; }
    [Key(1)] public int FACTOR { get; set; }
}

// --- Responses ---
[MessagePackObject] public class RankingSummaryResponse : ResponseData<RankingInfoListData> { }
[MessagePackObject] public class RankingTopShowResponse : ResponseData<TopRankingDataModel> { }
[MessagePackObject] public class RankingFriendShowResponse : ResponseData<FriendRankingDataModel> { }
[MessagePackObject] public class RankingTopRewardShowResponse : ResponseData<RankingTopRewardDataModel> { }
[MessagePackObject] public class RankingScoreRewardShowResponse : ResponseData<RankingScoreRewardDataModel> { }
[MessagePackObject] public class RankingPartyInfoShowResponse : ResponseData<RankingPartyInfoDataModel> { }

#endregion
