using MessagePack;

namespace AOOfflineServer.Protocol;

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
