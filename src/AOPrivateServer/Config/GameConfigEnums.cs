namespace AOPrivateServer.Config;

public enum AoGender
{
    UnsetOrAll = 0,
    Male = 1,
    Female = 2
}

public enum AoItemCategory
{
    Material = 11,
    SupportItem = 12,
    AttackItem = 13,
    BattleItem14 = 14,
    BattleItem15 = 15,
    BattleItem16 = 16,
    WeaponRight = 20,
    ShieldLeft = 21,
    Head = 31,
    Body = 32,
    Accessory = 40,
    ExpPotion = 50
}

public enum AoInventoryPlace
{
    Container = 1,
    Rucksack = 2,
    Equipped = 3
}

public enum AoSpotKind
{
    Kinoko = 1,
    Grass = 2,
    Stone = 3,
    Flower = 4,
    Fishing = 5,
    RainWater = 8,
    Tree = 9,
    FrogOil = 10,
    Bird = 12,
    Rabbits = 13,
    Carriage = 14,
    TreeS = 15,
    FlowerN = 16,
    StoneN = 17,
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
    AcademyPoint = 9999
}

public enum AoQuestCategory
{
    Main = 1,
    Sub = 2,
    Bulletin = 3
}

public enum AoQuestState
{
    CanOrder = 2,
    Ordering = 3,
    Achieve = 4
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
    PIC = 6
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
