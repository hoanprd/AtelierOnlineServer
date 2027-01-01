using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game;

public sealed class PlayerQuestStats
{
    public int BattleWinCount { get; set; }
    public int TotalKillCount { get; set; }
    public int TotalGatherCount { get; set; }
    public int TotalAlchemyCount { get; set; }
    public Dictionary<int, int> KillsByEnemyKind { get; set; } = [];
    public Dictionary<int, int> KillsByEnemyDf { get; set; } = [];
}

public sealed class DailyMissionProgressState
{
    public int Now { get; set; }
    public bool Granted { get; set; }
}

public sealed class DailyMissionState
{
    public string ResetDayKey { get; set; } = string.Empty;
    public int DayOfWeekDf { get; set; } = 1;
    public Dictionary<int, DailyMissionProgressState> ProgressByNo { get; set; } = [];
}

public sealed class TreasureSlotState
{
    public int Fid { get; set; }
    public int HuntId { get; set; }
    public int Status { get; set; }
    public List<FormationInfoData> Members { get; set; } = [];
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompleteAtUtc { get; set; }
}

public sealed class ShopPurchaseCounter
{
    public int TotalUsed { get; set; }
    public string DailyKey { get; set; } = string.Empty;
    public int DailyUsed { get; set; }
    public string MonthlyKey { get; set; } = string.Empty;
    public int MonthlyUsed { get; set; }
}

public sealed class LoginBonusProgressState
{
    public string LastClaimedJstDate { get; set; } = string.Empty;
    public int CurrentSheetId { get; set; } = 1;
    public int CurrentDayCnt { get; set; }
}

public sealed class DungeonProgressState
{
    public int ReachedFloorMax { get; set; } = 1;
    public HashSet<int> UnlockedWayPoints { get; set; } = [1];
    public HashSet<int> UnlockedDifficulties { get; set; } = [1];
}

public sealed class PlayerGameState
{
    public long NextItemId { get; set; } = 1000;
    public long NextRoomId { get; set; } = 10000;
    public long LastRoomId { get; set; }
    public int LastAreaId { get; set; }
    public PartyInfoData Party { get; set; } = new();
    public InventoryListData Inventory { get; set; } = new();
    public WealthListData Wealth { get; set; } = new();
    public UnlockGateListData Gates { get; set; } = new();
    public UnlockAreaListData Areas { get; set; } = new();
    public AlchemyUserInfoData Alchemy { get; set; } = new();
    public List<RecipeInfoData> Recipes { get; set; } = [];
    public List<PresentInfoData> Presents { get; set; } = [];
    public List<QuestDetailData> Quests { get; set; } = [];
    public List<EquipFavoInfoData> EquipFavs { get; set; } = [];
    public Dictionary<int, List<SubEquipData>> SubEquips { get; set; } = new();
    public List<EquipFavoInfoData> EquipFavCd { get; set; } = [];
    public List<EquipFavoSubInfoData> EquipFavSub { get; set; } = [];
    public HashSet<int> ClearedQuestDfs { get; set; } = [];
    public HashSet<string> GrantedDegreeSteps { get; set; } = [];
    public Dictionary<int, int> QuestClearCounts { get; set; } = new();
    public Dictionary<int, string> QuestLastClearedJst { get; set; } = new();
    public Dictionary<int, int> UnlockedFlags { get; set; } = new();
    public HashSet<int> ObtainedItemDfs { get; set; } = [];
    public HashSet<string> AppliedMigrations { get; set; } = [];
    public int RuckExpandCount { get; set; }
    public int ContainerExpandCount { get; set; }
    public PlayerQuestStats Stats { get; set; } = new();
    public DailyMissionState DailyMission { get; set; } = new();
    public List<TreasureSlotState> TreasureSlots { get; set; } = [];
    public Dictionary<int, ShopPurchaseCounter> ShopPurchases { get; set; } = [];
    public LoginBonusProgressState LoginBonus { get; set; } = new();
    public string ProfileComment { get; set; } = string.Empty;
    public DegreeInfoData EquippedTitle { get; set; } = new() { DF = 1, STP = 1 };
    public Dictionary<int, DungeonProgressState> DungeonProgress { get; set; } = [];
    public Dictionary<int, string> ExamLastAttemptJst { get; set; } = [];
    public Dictionary<int, string> EventQuestLastClearedJst { get; set; } = [];
    public Dictionary<int, long> AdventBestScores { get; set; } = [];
    public HashSet<string> ClaimedRankingScoreMilestones { get; set; } = [];
    public Dictionary<int, int> MiniRankingScores { get; set; } = [];
}

public sealed record FormulaCurve(double G, double M, double R, double B)
{
    public int Eval(int lv)
    {
        if (R <= 0.0) return (int)Math.Floor(B);
        var t = Math.Max(0.0, lv / R);
        return (int)Math.Max(0, Math.Floor(B + Math.Pow(t, G) * (M - B)));
    }
}

public sealed record ItemMasterData(
    int Df,
    int Categ,
    int Gen,
    int WpnKind,
    int Rar,
    string Name,
    Dictionary<int, int> EquipGenderFlags,
    Dictionary<string, FormulaCurve> EquCurves,
    int Fire, int Water, int Wind, int Earth, int Light, int Dark,
    int AltCst, int AltLv, int AltExp,
    (int Df, int NeedCount)[] RecipeMaterials,
    (int Thr, int[] SkillDfs)[] SpcSkills,
    int RstMn = 0,
    int GroupDf = 0,
    string Kana = "",
    string Desc = "");

public sealed record WealthMasterData(int Df, int Categ, int Icon, string Name, string Desc);

public sealed record SkillMasterMeta(
    int Id,
    int Effect,
    double EffectValue,
    int SkillLv,
    int Rarity,
    int Category,
    int InventoryKind,
    int OverrideId,
    string Name);

public sealed record ComboTraitRule(int ResultFamily, int[] RequiredComponentFamilies);

public sealed record SkillMasterLookup(
    Dictionary<int, SkillMasterMeta> ById,
    Dictionary<(int Family, int Lv), int> ByFamilyLv,
    int[] EquipValidIds,
    List<ComboTraitRule> ComboRules);

public sealed record EnemyMasterData(
    int Df,
    int Kind,
    int Category,
    bool IsBoss,
    int Size,
    string Desc,
    Dictionary<string, FormulaCurve> Spec,
    int Fire, int Water, int Wind, int Earth, int Light, int Dark);

internal sealed record ActiveBattleEnemy(int No, int EnemyDf, int Level, int DropTier);

internal sealed record ActiveBattleSession(int SpotNo, int AreaId, bool IsDungeon, List<ActiveBattleEnemy> Enemies);

internal sealed class FieldSessionState
{
    public HashSet<int> PickedSpots { get; } = [];
    public HashSet<int> ActivatedGimmicks { get; } = [];
    public HashSet<int> KilledEnemies { get; } = [];
    public HashSet<int> HiddenByChanceEnemies { get; } = [];
    public bool ChanceRolled { get; set; }
}

internal sealed record DungeonSpotMeta(int SpotKind, int GatherAreaId, int QualityBonus);
