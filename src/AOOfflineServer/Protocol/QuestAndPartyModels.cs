using MessagePack;

namespace AOOfflineServer.Protocol;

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
