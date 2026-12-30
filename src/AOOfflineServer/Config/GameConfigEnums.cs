namespace AOOfflineServer.Config;

public enum AoGender
{
    UnsetOrAll = 0,
    Male = 1,
    Female = 2
}

public enum AoItemCategory
{
    None = 0,
    Material = 11,
    SupportItem = 12,
    AttackItem = 13,
    BattleItem14 = 14,
    BuffItem = 14,
    BattleItem15 = 15,
    ExploreTool = 15,
    BattleItem16 = 16,
    FoodItem = 16,
    WeaponRight = 20,
    ShieldLeft = 21,
    Head = 31,
    Body = 32,
    Accessory = 40,
    ExpPotion = 50,
    WeaponOil = 51,
    ArmorOil = 52,
    AccessoryOil = 53,
    LimitStar = 54,
    UniversalOil = 55,
    BlazeMateria = 56
}

public enum AoEnhanceFeedKind
{
    Equip = 1,
    Oil = 2
}

public enum AoInventoryPlace
{
    Container = 1,
    Rucksack = 2,
    Equipped = 3
}

public enum AoSpotKind
{
    Egg = 0,
    Kinoko = 1,
    Grass = 2,
    Stone = 3,
    Flower = 4,
    Fishing = 5,
    CatchNet = 6,
    Quest = 7,
    RainWater = 8,
    Tree = 9,
    FrogOil = 10,
    Grape = 11,
    Bird = 12,
    Rabbits = 13,
    Carriage = 14,
    TreeS = 15,
    FlowerN = 16,
    StoneN = 17,
    Mouse = 18,
    Gull = 19,
    ShiningFishing = 20
}

public enum AoGatherPoolMode
{
    Normal = 0,
    Rare = 1
}

public enum AoDropTier
{
    NoChest = 0,
    WoodChest = 1,
    GoldChest = 3
}

public enum AoWealthType
{
    Cole = 1,
    Ether = 2,
    FairyTicket = 3,
    FairySpoon = 4,
    LimitCandyHero = 6,
    LimitCandySorel = 7,
    LimitCandyAnise = 8,
    LimitCandyCresson = 9,
    LimitCandyAngelica = 10,
    ReviveTicket = 11,
    LimitCandyValerian = 12,
    LimitCandyCatnip = 13,
    LimitCandyTandorion = 14,
    LimitCandyRorona = 15,
    LimitCandyMarie = 16,
    LimitCandyBergamot = 17,
    LimitCandyMarjoram = 18,
    GachaTicket = 19,
    GachaTicket10 = 20,
    GachaTicketStar4 = 21,
    ReleaseGachaTicket = 22,
    ReleaseGachaTicket10 = 23,
    EnhanceQuestTicket = 24,
    SpoonQuestTicket = 25,
    EventTicketSwordsmen = 26,
    EventTicketAutumnTrent = 27,
    HalloweenPoint = 28,
    HalloweenGachaTicket = 29,
    HalloweenTicket = 30,
    LimitCandyTotori = 31,
    LimitCandyFragment = 32,
    LimitCandyHazel = 33,
    GachaTicketSpecial = 34,
    LimitCandyAyesha = 35,
    LimitCandyWilbell = 36,
    LimitCandyRue = 37,
    XmasGachaTicket = 38,
    XmasPoint = 39,
    LimitCandyEscha = 40,
    LimitCandyLogy = 41,
    LimitCandyRadiata = 42,
    LimitCandyLycoris = 43,
    FlowerFairyTicket = 44,
    NewYearSpGachaTicket = 45,
    EschaLogyGachaTicket = 46,
    LimitCandyShunran = 47,
    LimitCandyUme = 48,
    MonsterSubjugationPoint = 49,
    LimitCandySterk = 50,
    LimitCandyMimi = 51,
    DragonTicket = 52,
    ValentineTicket = 53,
    ValentinePoint = 54,
    InstantReturnTicket = 55,
    LimitCandyLydie = 56,
    LimitCandySuelle = 57,
    LimitCandyNelke = 58,
    AdventChallengeTicket = 59,
    LimitCandyAmaryllis = 60,
    LimitCandyVerbena = 61,
    LimitCandySophie = 62,
    LimitCandyRyza = 63,
    SecretBasePoint = 64,
    RyzaCoin = 65,
    VipGachaTicket10 = 66,
    LimitCandyLulua = 67,
    LimitCandyAdultRorona = 68,
    LimitCandyMeruru = 69,
    LimitCandyOseille = 70,
    WhiteDayTicket = 71,
    LimitCandyPhonic = 72,
    DeliciousPoint = 73,
    LimitCandyAurel = 74,
    ApQuestTicket = 75,
    BresailEmblem = 76,
    RankingEntryApr = 77,
    RankingTicket = 78,
    RankingPoint = 79,
    OrientationProof = 80,
    OrientationTicket = 81,
    CoopPoint = 82,
    FruitFestTicket = 83,
    RankingEntryJun = 84,
    RankingPointJun = 85,
    LimitFlood = 86,
    CoopPointJul = 87,
    SummerFestTicket = 88,
    FireworksTicket = 89,
    RankingEntryAug = 90,
    RankingPointAug = 91,
    FashionMedal = 92,
    BresailCoupon = 93,
    CoopPointSep = 94,
    UniFestTicket = 95,
    ThistleStamp = 96,
    ThistleTicket = 97,
    KaleidoscopeTicket = 98,
    DemonTimeCrystal = 99,
    DemonGeneralTicket = 100,
    RankingEntryOct = 101,
    RankingPointOct = 102,
    TerrorMedal = 103,
    EternalFlower = 104,
    CoopPointNov = 105,
    PieFestTicket = 106,
    RankingEntryNov = 107,
    RankingPointNov = 108,
    BattleMedal = 109,
    MiningMedal = 110,
    ReiziaInvitation = 111,
    CoopPointDec = 112,
    Xmas2020Ticket = 113,
    RankingEntryJan = 114,
    RankingPointJan = 115,
    EmperorMedal = 116,
    LuckySymbol = 117,
    MysterySurveyProof = 118,
    MysterySurveyTicket = 119,
    RankingEntryMar = 120,
    RankingPointMar = 121,
    EntaMedal = 122,
    HotSpringMemo = 123,
    LuckyBagGachaTicket = 124,
    Anniv3GachaTicket10 = 125,
    NewYearGachaTicket10 = 126,
    AdventMedal = 9000,
    AcademyPoint = 9999
}

public enum AoQuestCategory
{
    None = 0,
    Main = 1,
    Side = 2,
    Sub = 2,
    SubNormal = 3,
    Bulletin = 3,
    SubExtra = 4,
    Chara = 5,
    EventSpecial = 6,
    EventNormal = 7,
    EventExtra = 8
}

public enum AoQuestGroup
{
    None = 0,
    Main = 1,
    Chara = 2,
    Side = 3,
    Event = 4,
    Normal = 5,
    Ticket = 6,
    Extra = 7
}

public enum AoQuestType
{
    Subjugation = 5001,
    Battle = 5002,
    Quest = 5003,
    Alter = 5004,
    SkillChain = 5005,
    ActiveSkill = 5006,
    Delivery = 5007,
    Alchemy = 5008,
    Item = 5009,
    Pickup = 5010,
    Area = 5011,
    Place = 5012,
    Town = 5013,
    Dungeon = 5014,
    Touch = 5015,
    TalkItem = 5016,
    Talk = 5017,
    TalkDelivery = 5018
}

public enum AoQuestState
{
    Impossible = 1,
    Orderable = 2,
    CanOrder = 2,
    Ordering = 3,
    Achieve = 4,
    Discard = 5
}

public enum AoQuestStep
{
    BeforeOrder = 1,
    TryTarget = 2,
    OnAchieve = 3
}

public enum AoQuestCondKind
{
    None = 0,
    REG = 1,
    ENM = 2,
    DLV = 3,
    TALK = 4,
    GET = 5,
    PIC = 6,
    ALC = 7,
    MIX = 8,
    BTL = 9,
    ARA = 10
}

public enum AoDegreeMissionType
{
    None = 0,
    Subjugation = 1,
    Alter = 2,
    Explore = 4,
    Other = 5,
    Ranking = 6
}

public enum AoDegreeMetricKind
{
    None = 0,
    KeySideQuestsCleared = 1,
    BattleWinCount = 2,
    AlchemyLevel = 3,
    OwnedCharaLevel = 4,
    CharaOwned = 5,
    ClearedQuestCount = 6,
    EnemyKillCount = 7,
    GatherCount = 8,
    AlchemyCraftCount = 9,
    SpecificQuestCleared = 10,
    FlagSet = 11,
    EnemyKindKillCount = 12,
    AcademyPoints = 13,
    SpecificEnemyKillCount = 14
}

public enum AoCommissionCycle
{
    None = 0,
    Anytime = 1,
    Daily = 2,
    Weekly = 3,
    Once = 4
}

public enum AoTraitScope
{
    Gather = 1,
    GatherExtra = 2,
    Enemy = 3
}

public enum AoGatherToolRuleType
{
    SpotTool = 1,
    ToolDurability = 2,
    PowderDuration = 3
}

public enum AoSpawnOverrideAction
{
    Edit = 1,
    Add = 2,
    Disable = 3
}

public enum AoPresentTrigger
{
    Manual = 0,
    Starter = 1,
    Ch1Clear = 2
}

public enum AoRecipeUnlockMode
{
    Disabled = 0,
    AllMaterials = 1,
    AnyMaterial = 2
}

public enum AoGrowTabKind
{
    None = 0,
    Exceed = 1,
    Food = 2,
    ExpPotion = 3,
    BlazeMateria = 4
}

public enum AoDailyMissionMetricKind
{
    None = 0,
    DailyAllComplete = 1,
    EnemyKill = 2,
    BattleWin = 3,
    BattleSkillUseWin = 4,
    Gather = 5,
    AlchemyCraft = 6,
    CraftAttackItem = 7,
    CraftFoodItem = 8,
    EquipEnhance = 9,
    DeliveryQuestClear = 10,
    TreasureHuntStart = 11,
    GachaDraw = 12
}

public enum AoHuntStatus
{
    Idle = 0,
    Running = 1,
    Completed = 2
}

public enum AoHuntReturnType
{
    None = -1,
    TimeElapsed = 0,
    Immediate = 1,
    Retire = 2
}

public enum AoHuntConditionType
{
    None = 0,
    TotalLv = 1,
    CharaCnt = 2,
    TargetChara = 3,
    MinLv = 4,
    EquipOrItem = 8
}

public enum AoHuntSuccessTier
{
    None = 0,
    Success = 1,
    GreatSuccess = 2,
    SuperSuccess = 3
}

public enum AoStorageKind
{
    Rucksack = 1,
    Container = 2
}

public enum AoSkillEffectKind
{
    None = 0,
    StatusFix = 101,
    StatusRate = 102,
    DamageRate = 103,
    StealEther = 117,
    TreasureAdd = 118,
    QualityUp = 127,
    BattleExpUp = 181,
    Composite = 201
}

public enum AoDungeonUnlockMode
{
    None = 0,
    QuestCleared = 1,
    QuestOrderedOrCleared = 2
}

public enum AoAreaUnlockMode
{
    None = 0,
    QuestCleared = 1,
    QuestOrderedOrCleared = 2,
    HardModeTitle = 3
}

public enum AoDungeonKind
{
    PartsProcedural = 1,
    FieldDungeon = 2
}

public enum AoDungeonSpotRole
{
    Gather = 1,
    Gimmick = 2,
    NormalEnemy = 3,
    FloorBoss = 4,
    QuestBoss = 5,
    QuestArea = 6,
    ExitPortal = 7
}

public enum AoDungeonAnchorKind
{
    Boss = 1,
    QuestArea = 2,
    FloorQuestGate = 3,
    ExtraBossAnchor = 4,
    RareEnemyAnchor = 5
}

public enum AoShopLimitKind
{
    None = 0,
    Once = 1,
    Daily = 2,
    Monthly = 3
}

public enum AoShopRewardKind
{
    Item = 1,
    Wealth = 2,
    Pack = 3
}

public enum AoGachaEntryKind
{
    Item = 1,
    Chara = 2
}

public enum AoRewardType
{
    None = 0,
    Item = 1,
    Wealth = 2,
    Chara = 3
}

public enum AoLoginBonusType
{
    None = 0,
    Normal = 1,
    Event = 2,
    Special = 3
}

public enum AoEventKind
{
    None = 0,
    Permanent = 1,
    Featured = 2,
    Seasonal = 3,
    Collab = 4,
    Rerun = 5,
    Advent = 6,
    MirrorStory = 7
}

public enum AoBannerCategory
{
    None = 0,
    Home = 1,
    Gacha = 2,
    EventList = 3,
    GateMap = 4
}

public enum AoBannerAttributeType
{
    None = 0,
    Event = 1,
    Gacha = 2,
    Area = 3
}

public enum AoRankingType
{
    None = 0,
    Event = 1,
    Challenge = 2,
    Advent = 3
}

public enum AoRankingState
{
    None = 0,
    Coming = 1,
    Active = 2,
    Totalizing = 3,
    Ended = 4
}
