namespace AOOfflineServer.Config;

public sealed record GlobalConfigValues
{
    public int[] ForceTutorialDfs { get; init; } =
    [
        1, 2, 3, 43, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14,
        50, 15, 51, 52, 16,
        17, 18, 19, 42, 20, 22, 23, 24,
        25, 26, 44
    ];

    public string DefaultHeroName { get; init; } = "アトリエ";
    public string DefaultHeroIcon { get; init; } = "./hero.png";
    public string DefaultHeroDesc { get; init; } = "主人公である";
    public int DefaultHeroLvCap { get; init; } = 20;
    public int DefaultHeroGrade { get; init; } = 2;
    public int DefaultHeroWeaponDf { get; init; } = 20090001;
    public int DefaultHeroBodyDf { get; init; } = 30029999;

    public int HomeLvLimitMin { get; init; } = 1;
    public int HomeLvLimitMax { get; init; } = 10;
    public double HomeExpCoefG { get; init; } = 1.0;
    public int HomeExpCoefM { get; init; } = 1;
    public int HomeExpCoefR { get; init; } = 1;
    public int HomeExpCoefB { get; init; } = 100;

    public int ContainerSize { get; init; } = 500;
    public int RucksackSize { get; init; } = 100;
    public int RuckExpandStep { get; init; } = 50;
    public int RuckExpandCostCole { get; init; } = 10;
    public int RuckExpandMaxCount { get; init; } = 28;
    public int ContainerExpandStep { get; init; } = 100;
    public int ContainerExpandCostCole { get; init; } = 100;
    public int ContainerExpandMaxCount { get; init; } = 25;
    public int ContainerAutoMoveMinChapter { get; init; } = 5;
    public bool AllowDeliverFromContainerAtHome { get; init; } = true;
    public bool RetroactiveGetQuestCheck { get; init; } = false;
    public double QuestBossOverlapHideRadius { get; init; } = 5.0;
    public int ManualItemSlotLimit { get; init; } = 2;
    public int EquipFavMax { get; init; } = 10;
    public int SubEquipBaseSlots { get; init; } = 5;
    public int SubEquipBaseGrade { get; init; } = 2;
    public int DefaultQualityLimit { get; init; } = 100;
    public int DefaultEquipLvCap { get; init; } = 20;
    public int MaxFriends { get; init; } = 50;
    public int MaxIgnore { get; init; } = 50;
    public int MaxRecent { get; init; } = 30;
    public int DisposeColePerItem { get; init; } = 20;

    public int InitAlchemyLv { get; init; } = 1;
    public int InitAlchemyExn { get; init; } = 20;
    public int AlchemyExpPerCraft { get; init; } = 2;
    public int AlchemyNextExpMultiplier { get; init; } = 20;
    public int AlchemyDefaultQty { get; init; } = 50;
    public int AlchemyDefaultConfirmSkill { get; init; } = 300102;
    public AoRecipeUnlockMode RecipeUnlockMode { get; init; } = AoRecipeUnlockMode.AllMaterials;
    public int AlchemySpoonMultiplier { get; init; } = 1;
    public int AlchemyMaxQuality { get; init; } = 100;
    public bool AlchemyUseMasterExp { get; init; } = true;
    public bool AlchemyUseMasterEtherCost { get; init; } = true;
    public int AlchemyGreatSuccessRate { get; init; } = 20;
    public int AlchemyGreatSuccessBonusLe59 { get; init; } = 15;
    public int AlchemyGreatSuccessBonusLe79 { get; init; } = 10;
    public int AlchemyGreatSuccessBonusGe80 { get; init; } = 5;
    public bool AlchemyEnableTraitRankUp { get; init; } = true;
    public int AlchemyRankUp3MatMinLv { get; init; } = 13;
    public bool AlchemyEnableTraitCombo { get; init; } = true;

    public double ForgeMag { get; init; } = 1.0;
    public int ForgeExpPerMaterial { get; init; } = 30;
    public int ForgeDefaultLvCap { get; init; } = 25;
    public int ForgeMaxLv { get; init; } = 60;
    public int ForgeColeCost { get; init; } = 100;
    public int ForgeQualityStep { get; init; } = 5;
    public int ForgeQualityExpStep { get; init; } = 50;
    public double ForgeExpCoefG { get; init; } = 3.0;
    public int ForgeExpCoefM { get; init; } = 20000;
    public int ForgeExpCoefR { get; init; } = 60;
    public int ForgeExpCoefB { get; init; } = 10;
    public double QualityExpCoefG { get; init; } = 6.5;
    public int QualityExpCoefM { get; init; } = 2500000;
    public int QualityExpCoefR { get; init; } = 100;
    public int QualityExpCoefB { get; init; } = 10;
    public int ForgeEtherPerFeedLv { get; init; } = 100;
    public int RespireEtherDivisor { get; init; } = 16;
    public int RespireEtherBase { get; init; } = 100;
    public int OverwriteColeCost { get; init; } = 100;
    public int OverwriteSpoonMultiplier { get; init; } = 2;
    public int OverwriteEtherBase { get; init; } = 0;
    public int OverwriteEtherPerPoint { get; init; } = 500;
    public int[] OverwriteEnabledTraits { get; init; } = [300102];
    public int LimitFloodCost { get; init; } = 1;
    public int LimitFloodTargetQualityLimit { get; init; } = 120;
    public int LimitFloodMinQty { get; init; } = 100;
    public int LimitFloodMinLv { get; init; } = 60;
    public int LimitFloodMinEquipCharaLv { get; init; } = 50;

    public int FairyPowderBonusLe79 { get; init; } = 15;
    public int FairyPowderBonusLe89 { get; init; } = 10;
    public int FairyPowderBonusLe99 { get; init; } = 5;
    public int FairyToolExtraDropCount { get; init; } = 2;
    public (int Count, int Weight)[] GatherDropCountWeights { get; init; } = [(1, 45), (2, 40), (3, 15)];
    public int GatherTraitChanceNone { get; init; } = 35;
    public int GatherTraitChanceOneBuff { get; init; } = 55;
    public int GatherTraitChanceBothBuff { get; init; } = 75;
    public int CarriageDropCount { get; init; } = 3;
    public int CarriageBaseQuality { get; init; } = 70;
    public int CarriageFixedTraitLv { get; init; } = 3;

    public int ChestTierRareRate { get; init; } = 12;
    public int ChestTierWoodRate { get; init; } = 63;
    public int CompanionMixChance { get; init; } = 30;
    public int BattleEtherBase { get; init; } = 10;
    public int BattleEtherPerLv { get; init; } = 10;
    public int EnemyWoodChestTraitChance { get; init; } = 30;
    public int EnemyWoodChestTraitChancePowder { get; init; } = 50;
    public int EnemyGoldChestTraitChance { get; init; } = 65;
    public int EnemyGoldChestTraitChancePowder { get; init; } = 80;
    public int EnemyWoodChestPowderBonus { get; init; } = 20;
    public int EnemyGoldChestPowderBonus { get; init; } = 15;
    public double BattleExpUpMaxBonusRate { get; init; } = 2.0;
    public int BattleExpUpMinBonus { get; init; } = 0;
    public double StealEtherRate { get; init; } = 0.5;
    public int StealEtherMinAmount { get; init; } = 5;

    public int TreasureMaxSlots { get; init; } = 3;
    public double TreasureTimeScale { get; init; } = 1.0;

    public int GachaDuplicateCandyCount { get; init; } = 10;
    public bool UnlockGachaEquipRecipeOnKeep { get; init; } = true;
    public int BattleReviveTicketCost { get; init; } = 1;
    public int BattleReviveColeCost { get; init; } = 10;
    public int FairyPickTicketCost { get; init; } = 1;
    public double RestoreEtherMultiplier { get; init; } = 1.0;
    public int ProfileCommentMaxLength { get; init; } = 60;

    public string EventDefaultTimeLimitJst { get; init; } = string.Empty;
    public bool EnableHomeEventBanners { get; init; } = true;
    public bool EnableMiniRanking { get; init; } = true;

    public int TutorialCompleteQuestDf { get; init; } = 100001001;
    public int StarterPuniQuestDf { get; init; } = 300001003;
    public int[] ForceSoloEnemyDfs { get; init; } = [3112, 1003112];
    public int FairyPowderItemDf { get; init; } = 10510001;
    public int DefaultFallbackRecipeDf { get; init; } = 10490001;
    public int DefaultFallbackDungeonId { get; init; } = 10001;
    public int DefaultFallbackGatherItemDf { get; init; } = 10010002;
    public (int ItemDf, int Weight)[] DefaultFallbackBattleDropPool { get; init; } = [(10060001, 70), (10060002, 30)];
    public (int ItemDf, int Weight)[] DefaultFallbackGimmickDropPool { get; init; } = [(10900001, 25), (10220001, 20), (10050002, 20), (10730001, 20), (10010002, 15)];
    public int AdventBossAnchorBasePos { get; init; } = 810010001;
    public int[] AdventAreaLegacyEnemyNos { get; init; } = [1103, 1503, 11504, 10409, 10306];
}

public sealed record ExpTableRow(int Lv, int DeltaExp, int MinExp, int MaxExp);

public sealed record GatherDropRow(
    int AreaId,
    int SpotKind,
    AoGatherPoolMode PoolMode,
    int ItemDf,
    int Weight,
    int FixedCount,
    int FixedQty,
    int FixedTraitLv);

public sealed record GatherToolRuleRow(
    AoGatherToolRuleType RuleType,
    int AreaId,
    int TargetKey,
    int ToolItemDf,
    int MinQty,
    int MaxQty,
    int Value,
    int ExtraDropCount);

public sealed record DropQualityRuleRow(
    string RuleKey,
    int TierOrder,
    int Weight,
    int MinQty,
    int MaxQty,
    int TraitChance,
    int Lv1Weight,
    int Lv2Weight,
    int Lv3Weight);

public sealed record ItemTraitPoolRow(
    AoTraitScope Scope,
    int AreaLvMin,
    int AreaLvMax,
    int ItemDf,
    int TraitFamily,
    int Weight);

public sealed record GimmickDropRow(
    int AreaId,
    string PrefabKeyword,
    int EffectiveSpotKind,
    (int Count, int Weight)[] CountWeights,
    int ItemDf,
    int Weight);

public sealed record EnemyDropRow(
    int AreaId,
    int EnemyDf,
    int ItemDf,
    int Weight,
    bool IsRare,
    bool ForceRareChest = false);

public sealed record FieldEnemyZoneRow(
    int AreaId,
    int SpotNoMin,
    int SpotNoMax,
    int EnemyDf,
    int Level,
    (int Count, int Weight)[] WaveWeights,
    bool ForceSolo,
    int[] CompanionMixDfs,
    string TimeMask12,
    bool Disabled,
    int OverrideEnemyDf = 0,
    int SpawnChancePct = 100);

public sealed record StarterInventoryRow(
    AoInventoryPlace Place,
    long SlotId,
    int ItemDf,
    AoItemCategory Categ,
    int Qty,
    int QtExp,
    int EquipCharaDf,
    AoGender GenderFilter);

public sealed record StarterWealthRow(AoWealthType WealthDf, int Amount);

public sealed record StarterRecipeRow(int RecipeDf, int VisibilityLv, bool UnlockOnStart);

public sealed record CharaStarterWeaponRow(
    int CharaDf,
    int WeaponGen,
    int WeaponDf,
    int InitQty,
    string Note);

public sealed record CompanionJoinRow(
    int CharaDf,
    string Name,
    string Icon,
    AoGender Gender,
    string Desc,
    int JoinQuestDf,
    int HeadDf,
    int WeaponDf,
    int BodyDf,
    int AccDf,
    int HeadVisible,
    int InitLv,
    int LvCap,
    int Grade,
    int InitQty);

public sealed record QuestConfigRow(
    int QuestDf,
    string Name,
    string Desc,
    AoQuestCategory Categ,
    int Type,
    string QuestNo,
    bool IsStarter,
    AoQuestState InitStt,
    AoQuestStep InitStp,
    AoQuestCondKind CondKind,
    int CondTargetDf,
    int CondBdr,
    (int Df, int Cnt, int Qty, int Trt)[] RewardItems,
    (int Df, int Amt)[] RewardWealth,
    int UnlockQuestDf,
    long GrantPresentId,
    string TriggerEvent);

public sealed record PresentTemplateRow(
    long PresentId,
    AoPresentTrigger TriggerKey,
    string Title,
    string Message,
    int Icon,
    string ExpireDate,
    (int Df, int Cnt, int Qty, int Trt)[] Items,
    (int Df, int Amt)[] Wealth);

public sealed record ShopCategoryRow(int No, string Name);

public sealed record ShopCatalogRow(
    int ShopDf,
    int CategNo,
    int ItemDf,
    int Icon,
    string Name,
    string Kana,
    string Desc,
    int Count,
    int Qty,
    int QtExp,
    AoWealthType PriceWealthDf,
    int PriceAmount,
    AoShopRewardKind RewardKind = AoShopRewardKind.Item,
    int RewardWealthDf = 0,
    int RewardWealthCnt = 0,
    AoShopLimitKind LimitKind = AoShopLimitKind.None,
    int LimitNum = 0,
    bool Enabled = true,
    int RequiredEventId = 0);

public sealed record GachaSellOptionRow(
    int SellId,
    int SellGrpId,
    int WealthDf,
    int WealthCnt,
    int LotCount);

public sealed record GachaBannerRow(
    int CategoryNo,
    string CategoryName,
    int GachaDf,
    int Categ,
    int Icon,
    string Img,
    string Name,
    string Desc,
    string BannerImg,
    AoWealthType PriceWealthDf,
    int Price1,
    int Price10,
    int PriceP,
    int SellId,
    int SellGrpId,
    int LotCount,
    string DispOrder,
    GachaSellOptionRow[]? SellOptions = null,
    bool TutorialOnly = false,
    bool Enabled = true,
    int GuaranteedMinGrade = 4);

public sealed record GachaPoolRow(
    int GachaDf,
    int ItemDf,
    int Weight,
    int Qty,
    int QtExp,
    int Grade,
    int Lv,
    int TraitId,
    bool IsPickup,
    AoGachaEntryKind EntryKind = AoGachaEntryKind.Item);

public sealed record LoginBonusRow(
    int BonusId,
    AoLoginBonusType BonusType,
    int SheetId,
    int DayCnt,
    bool IsRepeat,
    string OpenDate,
    string CloseDate,
    int CharaDf,
    string Adv,
    AoRewardType RewardType,
    int RewardDf,
    int RewardCnt,
    int RewardQty,
    int RewardTrt,
    string Desc,
    bool Enabled = true);

public sealed record FairyPickConfigRow(
    int AreaId,
    int DungeonId,
    int ItemsPerTicket,
    string QualityRuleKey,
    int MinAreaUnlockChapter,
    bool Enabled = true);

public sealed record RestoreRuleRow(
    int ItemDf,
    int ItemCateg,
    int BonusEther,
    int ReturnItemDf,
    int ReturnItemCnt,
    int ReturnItemQty,
    bool Enabled = true);

public sealed record VillageConfigRow(
    int TownId,
    string Name,
    int AreaId,
    int InnCostCole,
    int ShopCategMask,
    bool Enabled = true);

public sealed record DungeonFloorRuleRow(
    int DungeonId,
    int FloorMin,
    int FloorMax,
    int DifficultyNo,
    string DifficultyName,
    int UnlockQuestDf,
    AoDungeonUnlockMode TierUnlockMode,
    int EnemyLvMin,
    int EnemyLvMax,
    int[] NormalEnemyDfs,
    int BossEnemyDf,
    int BossLevel,
    int GatherAreaId,
    int GatherQualityBonusPerFloor,
    bool IsWayPointFloor = false,
    int RareEnemyDf = 0,
    int RareSpawnChancePct = 0,
    int RareMaxPerFloor = 0);

public sealed record DungeonAnchorAliasRow(
    int DungeonId,
    int LogicalPos,
    int PrefabAnchorPos,
    AoDungeonAnchorKind Kind,
    int FloorNo = 0);

public sealed record QuestBonusRewardRow(
    int QuestDf,
    string MigrationToken,
    int UnlockFlagDf,
    AoRewardType RewardKind,
    int RewardDf,
    int Quantity,
    string TitleLocKey,
    string TitleJp,
    string MsgLocKey,
    string MsgJp,
    string ExpireJst);

public sealed record QuestMasterOverrideRow(
    int QuestDf,
    int? AraDf);

public sealed record DungeonConfigRow(
    int DungeonId,
    string Name,
    int ReturnArea,
    int MaxFloor,
    int UnlockQuestDf,
    int[] EnemyPoolDfs,
    string[] DifficultyNames,
    bool Enabled = true,
    string LockedMessage = "",
    AoDungeonUnlockMode UnlockMode = AoDungeonUnlockMode.QuestCleared,
    AoDungeonKind Kind = AoDungeonKind.PartsProcedural,
    int WayPointEtherCost = 0,
    int[]? WayPointFloors = null,
    int BossAnchorPos = 0);

public sealed record EnemyMasterOverrideRow(
    int EnemyDf,
    string? Name,
    string? Desc,
    int? IsBoss,
    int? OnlyOnline,
    Dictionary<string, (double? B, double? M)> StatOverrides);

public sealed record QuestChapterPolicyValues
{
    public int MaxImplementedMainChapter { get; init; } = 2;
    public int MaxImplementedSideChapter { get; init; } = 2;
    public bool EnableCharaQuests { get; init; } = true;
    public int MaxActiveCommissions { get; init; } = 5;
    public bool AllowSoloOnlineBoss { get; init; } = true;
    public bool EnableOfficialExams { get; init; } = false;
    public int DailyResetHourJst { get; init; } = 0;
    public int HardModeUnlockChapter { get; init; } = 31;
}

public sealed record CharacterGrowthConfigValues
{
    public bool UnlockFoodTutorialEarly { get; init; } = false;
    public double ExpPotionMultiplier { get; init; } = 1.0;
    public double BlazeMateriaMultiplier { get; init; } = 1.0;
    public double ExceedStoneCostMultiplier { get; init; } = 1.0;
    public int ExceedColeCost { get; init; } = 0;
    public bool EnableMaxLvOverflow { get; init; } = false;
}

public sealed record DegreeMissionRuleRow(
    int DegreeDf,
    int Step,
    AoDegreeMissionType MissionType,
    int Rarity,
    AoDegreeMetricKind MetricKind,
    int TargetParam,
    int Border,
    string NameOverride,
    string DescOverride,
    (int Df, int Cnt, int Qty, int Trt)[] RewardItems,
    (int Df, int Amt)[] RewardWealth);

public sealed record CommissionPoolRow(
    int QuestDf,
    AoQuestGroup Group,
    AoCommissionCycle Cycle,
    int UnlockMainChapter,
    int UnlockQuestDf,
    bool Repeatable,
    int SortOrder,
    bool Enabled);

public sealed record QuestEnemySpawnRow(
    int QuestDf,
    int EnemyDf,
    int AreaId,
    int SpotPosId,
    double X,
    double Y,
    double Z,
    double RotY,
    int GuaranteedDropItemDf,
    int GuaranteedDropQty,
    int GuaranteedDropCount,
    bool OnlyOnlineInOg,
    int Level = 1,
    int WaveCount = 1,
    int DungeonId = 0,
    int DungeonFloor = 0);

public sealed record AreaUnlockRuleRow(
    int AreaId,
    string Name,
    AoAreaUnlockMode UnlockMode,
    int UnlockQuestDf,
    bool Enabled,
    string LockedMessage);

public sealed record SpotWeatherRuleRow(
    int AreaId,
    int SpotKind,
    bool Sun,
    bool Rain,
    bool AfterRain,
    bool Snow);

public sealed record SideQuestPrerequisiteRow(
    int QuestDf,
    int[] RequiredQuestDfs);

public sealed record ItemMasterOverrideRow(
    int ItemDf,
    string? Name,
    string? Desc,
    int? Rar,
    Dictionary<string, (double? B, double? M)> EquOverrides);

public sealed record SkillMasterOverrideRow(
    int SkillId,
    string? Name,
    string? Desc,
    string? IconPath);

public sealed record AreaDetailOverrideRow(
    int AreaId,
    int? Level,
    int[]? ItemIds,
    int[]? EnemyIds);

public sealed record SpawnListOverrideRow(
    int AreaId,
    int PosNo,
    AoSpawnOverrideAction Action,
    int SpotType,
    string X,
    string Y,
    string Z,
    string Rx,
    string Ry,
    string Rz,
    string Flag,
    string Meta);

public sealed record DailyMissionRuleRow(
    int DayOfWeekDf,
    int MissionNo,
    AoDailyMissionMetricKind MetricKind,
    int Border,
    string Name,
    string Desc,
    (int Df, int Cnt, int Qty, int Trt)[] RewardItems,
    (int Df, int Amt)[] RewardWealth,
    bool Enabled = true);

public sealed record TreasureHuntConditionSpec(
    int CndId,
    bool Essential,
    int RateBonus,
    AoHuntConditionType Type,
    int[] Vals);

public sealed record TreasureHuntRewardItemSpec(
    int Df,
    int Cnt,
    int Qty,
    int Trt);

public sealed record TreasureHuntCatalogRow(
    int HuntId,
    int AreaDf,
    int Difficulty,
    string Name,
    string Icon,
    int DurationSec,
    int DepWealthDf,
    int DepWealthCnt,
    (int Df, int Cnt)[] InstantCosts,
    string Desc,
    TreasureHuntConditionSpec[] Conditions,
    int ExpReward,
    (int Df, int Cnt)[] WealthRewards,
    TreasureHuntRewardItemSpec[] TreasurePool,
    TreasureHuntRewardItemSpec[] ItemPool,
    bool IsEvent,
    bool Enabled = true,
    int EventId = 0);

public sealed record EventScheduleRow(
    int EventId,
    string Name,
    AoEventKind Kind,
    bool Enabled,
    int Priority,
    string StartJst,
    string EndJst,
    bool ShowHomeBanner,
    bool ShowGateMapBanner,
    string BannerFile,
    int ShopCategNo,
    int MinMainChapter,
    int LinkedDungeonId,
    int LinkedAreaId,
    bool IsRerun,
    int CanonicalEventId,
    string Note = "");

public sealed record AdventSeasonRow(
    int EventId,
    int SeasonNo,
    int FactorId,
    string Name,
    bool Active,
    int[] BossQuestDfs,
    int[] BossEnemyDfs,
    int[] BossLevels,
    int[] BonusCharaDfs,
    string Note = "");

public sealed record RankingRewardRow(
    int FactorId,
    string RewardKind,
    int RankMin,
    int RankMax,
    long ScoreThreshold,
    AoRewardType RewardType,
    int RewardDf,
    int RewardCnt,
    int RewardQty,
    string NpcName,
    long NpcScore,
    int NpcCharaDf,
    int NpcTitleDf,
    string Note = "");

public sealed record EquipQualityTierRow(
    int Tier,
    int MinQty,
    int MaxQty,
    int StarCount,
    int EquipLvCap,
    int LvBreakIndex,
    bool RequiresLimitFlood);

public sealed record EquipEnhanceFeedRow(
    AoEnhanceFeedKind FeedKind,
    AoItemCategory ItemCateg,
    int SizeTier,
    int BaseExp,
    int ExpPerLv,
    double MatchBonusMultiplier);

public sealed class GameConfigSnapshot
{
    public required GlobalConfigValues Global { get; init; }
    public required IReadOnlyList<ExpTableRow> ExpTable { get; init; }
    public required IReadOnlyList<GatherDropRow> GatherDropPools { get; init; }
    public required IReadOnlyList<GatherToolRuleRow> GatherToolRules { get; init; }
    public required IReadOnlyList<DropQualityRuleRow> DropQualityRules { get; init; }
    public required IReadOnlyList<ItemTraitPoolRow> ItemTraitPools { get; init; }
    public required IReadOnlyList<GimmickDropRow> GimmickDropPools { get; init; }
    public required IReadOnlyList<EnemyDropRow> EnemyDropPools { get; init; }
    public required IReadOnlyList<FieldEnemyZoneRow> FieldEnemyZones { get; init; }
    public required IReadOnlyList<StarterInventoryRow> StarterInventory { get; init; }
    public required IReadOnlyList<StarterWealthRow> StarterWealth { get; init; }
    public required IReadOnlyList<StarterRecipeRow> StarterRecipes { get; init; }
    public required IReadOnlyDictionary<int, CompanionJoinRow> CompanionJoins { get; init; }
    public IReadOnlyList<CharaStarterWeaponRow> CharaStarterWeapons { get; init; } = [];
    public required IReadOnlyList<QuestConfigRow> Quests { get; init; }
    public required IReadOnlyList<PresentTemplateRow> Presents { get; init; }
    public required IReadOnlyList<ShopCategoryRow> ShopCategories { get; init; }
    public required IReadOnlyList<ShopCatalogRow> ShopCatalog { get; init; }
    public required IReadOnlyList<GachaBannerRow> GachaBanners { get; init; }
    public required IReadOnlyList<GachaPoolRow> GachaPools { get; init; }
    public required IReadOnlyDictionary<int, DungeonConfigRow> Dungeons { get; init; }

    public QuestChapterPolicyValues QuestChapterPolicy { get; init; } = new();
    public CharacterGrowthConfigValues CharacterGrowth { get; init; } = new();
    public IReadOnlyList<DegreeMissionRuleRow> DegreeMissionRules { get; init; } = [];
    public IReadOnlyList<CommissionPoolRow> CommissionPool { get; init; } = [];
    public IReadOnlyList<QuestEnemySpawnRow> QuestEnemySpawns { get; init; } = [];
    public IReadOnlyDictionary<int, int[]> SideQuestPrerequisites { get; init; } = new Dictionary<int, int[]>();
    public IReadOnlyList<DailyMissionRuleRow> DailyMissionCatalog { get; init; } = [];
    public IReadOnlyList<TreasureHuntCatalogRow> TreasureHuntCatalog { get; init; } = [];
    public IReadOnlyList<EquipQualityTierRow> EquipQualityTiers { get; init; } = [];
    public IReadOnlyList<EquipEnhanceFeedRow> EquipEnhanceFeeds { get; init; } = [];
    public IReadOnlyList<LoginBonusRow> LoginBonusCatalog { get; init; } = [];
    public IReadOnlyList<FairyPickConfigRow> FairyPickConfigs { get; init; } = [];
    public IReadOnlyList<RestoreRuleRow> RestoreRules { get; init; } = [];
    public IReadOnlyDictionary<int, VillageConfigRow> Villages { get; init; } = new Dictionary<int, VillageConfigRow>();
    public IReadOnlyList<DungeonFloorRuleRow> DungeonFloorRules { get; init; } = [];
    public IReadOnlyList<DungeonAnchorAliasRow> DungeonAnchorAliases { get; init; } = [];
    public IReadOnlyList<QuestBonusRewardRow> QuestBonusRewards { get; init; } = [];
    public IReadOnlyDictionary<int, AreaUnlockRuleRow> AreaUnlockRules { get; init; } = new Dictionary<int, AreaUnlockRuleRow>();
    public IReadOnlyList<SpotWeatherRuleRow> SpotWeatherRules { get; init; } = [];
    public IReadOnlyList<EventScheduleRow> EventSchedules { get; init; } = [];
    public IReadOnlyList<AdventSeasonRow> AdventSeasons { get; init; } = [];
    public IReadOnlyList<RankingRewardRow> RankingRewards { get; init; } = [];

    public required IReadOnlyDictionary<int, EnemyMasterOverrideRow> EnemyOverrides { get; init; }
    public required IReadOnlyDictionary<int, ItemMasterOverrideRow> ItemOverrides { get; init; }
    public IReadOnlyDictionary<int, SkillMasterOverrideRow> SkillOverrides { get; init; } = new Dictionary<int, SkillMasterOverrideRow>();
    public IReadOnlyDictionary<int, QuestMasterOverrideRow> QuestOverrides { get; init; } = new Dictionary<int, QuestMasterOverrideRow>();
    public required IReadOnlyDictionary<int, AreaDetailOverrideRow> AreaDetailOverrides { get; init; }
    public required IReadOnlyList<SpawnListOverrideRow> SpawnListOverrides { get; init; }

    public int LoadedTableCount { get; init; }
    public string SourceMode { get; init; } = "CSV";
}

public sealed record ConfigReloadResult(
    bool Ok,
    int ReloadCount,
    DateTime LoadedUtc,
    int TableCount,
    IReadOnlyList<string> Warnings,
    string? Error);
