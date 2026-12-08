using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

/// <summary>
/// Builds authentic Atelier Online JP v3.15.3 starter player data cross-checked against:
///   - AssetRipperExportFinal/ExportedProject/Assets/Resources/tutorialserverdata/PartyInfo.json & PartyInv.json & AlchemyInfo.json
///   - atelier_online_data_unpack/public/jp/export/master/{chara,wealth,gateInfo,areaInfo,quest}.json
///   - exportAOJP.c (Tutorial_Define..cctor, AcademyLauncher.Init, GameStateManager.ModifyResponseData)
/// </summary>
public static class StarterStateBuilder
{
    /// <summary>
    /// Forced tutorial DF IDs (eTutorial 0..30: Main01_Academy001 through Main14_Present)
    /// extracted directly from Tutorial_Define..cctor in exportAOJP.c (JP v3.15.3).
    /// </summary>
    public static readonly int[] ForceTutorialDfs =
    [
        1, 2, 3, 43, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14,
        50, 15, 51, 52, 16, // 0..19 (End_FieldTutorial)
        17, 18, 19, 42, 20, 22, 23, 24, // 20..27 (End_AcademyTutorial)
        25, // 28 (End_ForceTutorial: unlocks Academy_CharaManager.InitLocation!)
        26, // 29 (Main13_ManualItem)
        44  // 30 (Main14_Present)
    ];

    public static AppearanceInfoData BuildAppearance(PlayerAccount acc) => new()
    {
        NAME = string.IsNullOrWhiteSpace(acc.Name) ? "アトリエ" : acc.Name,
        GEN = acc.Gender > 0 ? acc.Gender : 2,
        HAI = acc.Hair > 0 ? acc.Hair : 1,
        HAI_C = acc.HairColor > 0 ? acc.HairColor : 1,
        SKI = acc.Skin > 0 ? acc.Skin : 1,
        FAC = acc.Face > 0 ? acc.Face : 1,
        EYE = acc.Eye > 0 ? acc.Eye : 2
    };

    private static List<ExpTableData> BuildStarterExpTable() =>
    [
        new() { LV = 1, MIN = 0, MAX = 100 },
        new() { LV = 2, MIN = 100, MAX = 250 },
        new() { LV = 3, MIN = 250, MAX = 450 },
        new() { LV = 4, MIN = 450, MAX = 700 },
        new() { LV = 5, MIN = 700, MAX = 1000 }
    ];

    public static PartyInfoData BuildParty(PlayerAccount acc)
    {
        var heroMk = BuildAppearance(acc);
        var expLv = BuildStarterExpTable();

        return new PartyInfoData
        {
            ITM = new PartyItemInfoData
            {
                MANU = new PartyItemManualInfoData
                {
                    LIM = 4,
                    LIST =
                    [
                        new() { NO = 1, DF = 10350001, CNT = 3 }
                    ]
                },
                AUTO = [],
                ENB =
                [
                    new() { DF = 10350001, CATEG = 13 },
                    new() { DF = 10490001, CATEG = 12 }
                ]
            },
            FRM =
            [
                new() { NO = 1, DF = 1, IA = 1 },
                new() { NO = 2, DF = 3, IA = 1 },
                new() { NO = 3, DF = 4, IA = 1 },
                new() { NO = 4, DF = 5, IA = 1 }
            ],
            MMB =
            [
                // DF=1: Protagonist (REQUIRED by AcademyLauncher.<Init>m__0: x => x.DF == 1!)
                new PartyMemberData
                {
                    DF = 1,
                    GEN = heroMk.GEN,
                    NA = heroMk.NAME,
                    ICON = "./hero.png",
                    DESC = "主人公である",
                    CTG = 1,
                    LV = 1,
                    EXP = 0,
                    EQU = new EquipDataModel { HD = 0, WR = 22, WL = 0, BD = 23, AC = [], HD_V = 0, SD_V = 0 },
                    FAV = [],
                    MK = heroMk,
                    GRD = 2,
                    FDM = 0,
                    LVCAP = 20,
                    CD_EQU = new EquipDataModel { AC = [] },
                    CD_V = [0, 0, 0, 0, 0, 0, 0, 0, 0],
                    EXP_LV = expLv,
                    BAL = []
                },
                // DF=3: Sorel (ソレル)
                new PartyMemberData
                {
                    DF = 3,
                    GEN = 2,
                    NA = "ソレル",
                    ICON = "./chara.png",
                    DESC = "ソレルの説明。",
                    CTG = 2,
                    LV = 1,
                    EXP = 0,
                    EQU = new EquipDataModel { HD = 11, WR = 12, WL = 0, BD = 13, AC = [], HD_V = 1, SD_V = 0 },
                    FAV = [],
                    MK = new AppearanceInfoData { NAME = "ソレル", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 },
                    GRD = 2,
                    FDM = 0,
                    LVCAP = 20,
                    CD_EQU = new EquipDataModel { AC = [] },
                    CD_V = [0, 0, 0, 0, 0, 0, 0, 0, 0],
                    EXP_LV = expLv,
                    BAL = []
                },
                // DF=4: Anise Hyssop (アニスヒソップ)
                new PartyMemberData
                {
                    DF = 4,
                    GEN = 2,
                    NA = "アニスヒソップ",
                    ICON = "./chara.png",
                    DESC = "アニスヒソップの説明。",
                    CTG = 2,
                    LV = 1,
                    EXP = 0,
                    EQU = new EquipDataModel
                    {
                        HD = 0, WR = 14, WL = 0, BD = 15,
                        AC = [new EquipAccessoryData { NO = 1, ID = 16 }],
                        HD_V = 0, SD_V = 0
                    },
                    FAV = [],
                    MK = new AppearanceInfoData { NAME = "アニスヒソップ", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 },
                    GRD = 2,
                    FDM = 0,
                    LVCAP = 20,
                    CD_EQU = new EquipDataModel { AC = [] },
                    CD_V = [0, 0, 0, 0, 0, 0, 0, 0, 0],
                    EXP_LV = expLv,
                    BAL = []
                },
                // DF=5: Cresson (クレソン)
                new PartyMemberData
                {
                    DF = 5,
                    GEN = 1,
                    NA = "クレソン",
                    ICON = "./chara.png",
                    DESC = "クレソンの説明。",
                    CTG = 2,
                    LV = 1,
                    EXP = 0,
                    EQU = new EquipDataModel { HD = 0, WR = 17, WL = 0, BD = 18, AC = [], HD_V = 0, SD_V = 0 },
                    FAV = [],
                    MK = new AppearanceInfoData { NAME = "クレソン", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 },
                    GRD = 2,
                    FDM = 0,
                    LVCAP = 20,
                    CD_EQU = new EquipDataModel { AC = [] },
                    CD_V = [0, 0, 0, 0, 0, 0, 0, 0, 0],
                    EXP_LV = expLv,
                    BAL = []
                },
                // DF=6: Angelica (アンゼリカ)
                new PartyMemberData
                {
                    DF = 6,
                    GEN = 2,
                    NA = "アンゼリカ",
                    ICON = "./chara.png",
                    DESC = "アンゼリカの説明。",
                    CTG = 2,
                    LV = 1,
                    EXP = 0,
                    EQU = new EquipDataModel { HD = 19, WR = 20, WL = 0, BD = 21, AC = [], HD_V = 0, SD_V = 0 },
                    FAV = [],
                    MK = new AppearanceInfoData { NAME = "アンゼリカ", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 },
                    GRD = 2,
                    FDM = 0,
                    LVCAP = 20,
                    CD_EQU = new EquipDataModel { AC = [] },
                    CD_V = [0, 0, 0, 0, 0, 0, 0, 0, 0],
                    EXP_LV = expLv,
                    BAL = []
                }
            ],
            BA_USG_CNT = 0
        };
    }

    private static InventoryInfoData MakeRckItem(long id, int df, int categ, int qty = 50, int qtExp = 27631, bool isEquip = false) => new()
    {
        ID = id,
        DF = df,
        CATEG = categ,
        QTY = qty,
        QTYLM = 100,
        QUA = 1,
        STT = isEquip
            ? new InventoryStatusData { LV = 1, LVCAP = 10, LVBRK = 0, EXP = 0 }
            : new InventoryStatusData { LV = 0, LVCAP = 0, LVBRK = 0, EXP = 0 },
        TRT = 0,
        HLD = 0,
        EC = 0,
        PLC = 2,
        NEW = 0,
        QTEXP = qtExp
    };

    private static InventoryInfoData MakeEquipItem(long id, int df, int categ, int ec) => new()
    {
        ID = id,
        DF = df,
        CATEG = categ,
        QTY = 20,
        QTYLM = 100,
        QUA = 1,
        STT = new InventoryStatusData { LV = 1, LVCAP = 10, LVBRK = 0, EXP = 0 },
        TRT = 0,
        HLD = 0,
        EC = ec,
        PLC = 3,
        NEW = 0,
        QTEXP = 81
    };

    public static InventoryListData BuildInventory(int heroGender = 2) => new()
    {
        INFO = new InventoryListInfoData
        {
            CON = new InventoryListHaveData { CNT = 0, SZ = 500 },
            RCK = new InventoryListHaveData { CNT = 10, SZ = 100 }
        },
        CON = [],
        RCK =
        [
            MakeRckItem(1, 10490001, 12), // ヒーリングサルヴ
            MakeRckItem(2, 10490001, 12),
            MakeRckItem(3, 10490001, 12),
            MakeRckItem(4, 10350001, 13), // ぷにボール
            MakeRckItem(5, 10350001, 13),
            MakeRckItem(6, 10350001, 13),
            MakeRckItem(7, 10710001, 11), // 素材
            MakeRckItem(8, 10920001, 11),
            MakeRckItem(9, 20090001, 20, qty: 60, qtExp: 90358, isEquip: true),
            MakeRckItem(10, 20090001, 20, qty: 30, qtExp: 1008, isEquip: true)
        ],
        EQU =
        [
            // Sorel (DF=3)
            MakeEquipItem(11, 30010003, 31, ec: 3),
            MakeEquipItem(12, 20050017, 20, ec: 3),
            MakeEquipItem(13, 30020003, 32, ec: 3),
            // Anise Hyssop (DF=4)
            MakeEquipItem(14, 20050018, 20, ec: 4),
            MakeEquipItem(15, 30020004, 32, ec: 4),
            MakeEquipItem(16, 40010016, 40, ec: 4),
            // Cresson (DF=5)
            MakeEquipItem(17, 20010023, 20, ec: 5),
            MakeEquipItem(18, 30020005, 32, ec: 5),
            // Angelica (DF=6)
            MakeEquipItem(19, 30010006, 31, ec: 6),
            MakeEquipItem(20, 20040018, 20, ec: 6),
            MakeEquipItem(21, 30020006, 32, ec: 6),
            // Protagonist (DF=1): Starter Staff + Real Royal Academy Alchemist Uniform (30020001 Male / 30020002 Female)
            MakeEquipItem(22, 20090001, 20, ec: 1),
            MakeEquipItem(23, heroGender == 1 ? 30020001 : 30020002, 32, ec: 1)
        ],
        CD_EQU = []
    };

    public static WealthListData BuildWealth() => new()
    {
        LIST =
        [
            new() { DF = 1, CHG = new WealthCompensationData { PRC = 0, GVN = 10000 } },    // コール (Cole)
            new() { DF = 2, CHG = new WealthCompensationData { PRC = 0, GVN = 3000 } },     // エーテル (Ether)
            new() { DF = 3, CHG = new WealthCompensationData { PRC = 0, GVN = 5 } },        // 妖精チケット
            new() { DF = 4, CHG = new WealthCompensationData { PRC = 0, GVN = 5 } },        // 妖精スプーン
            new() { DF = 9999, CHG = new WealthCompensationData { PRC = 0, GVN = 100 } }    // アカデミーポイント
        ],
        WTH_ADD = []
    };

    public static UnlockGateListData BuildUnlockGates() => new()
    {
        LIST =
        [
            new() { DF = -1, NA = "アカデミー" },
            new() { DF = -2, NA = "アカデミー正門前" },
            new() { DF = 1, NA = "ルフナ前" }
        ]
    };

    public static UnlockAreaListData BuildUnlockAreas() => new()
    {
        LIST =
        [
            new() { DF = 1 },
            new() { DF = 99 }
        ]
    };

    public static AlchemyUserInfoData BuildAlchemy() => new()
    {
        LV = 1,
        EXP = 0,
        EXN = 3,
        EXB = 0,
        NRC = 0,
        ULRCP = [10340001, 10350001, 10490001, 20090001, 30020001]
    };

    public static PresentListData BuildPresentList() => new()
    {
        CNT = 0,
        LIST = []
    };

    public static QuestSummaryData BuildQuestSummary() => new()
    {
        LIST =
        [
            new QuestDetailData
            {
                DF = 100001001,
                NAME = "オルビュースの探索",
                DESC = "オルビュースの探索をしに行こう",
                STT = 3, // EQuestSTT.Ordering (Active in Quest Guide & Quest Board!)
                TL = string.Empty,
                CHA_ICON = string.Empty,
                QUEST_NO = "1",
                CATEG = 1,
                TYPE = 5011,
                INT_VAL = 0,
                LAST_ON = 0,
                CST = null,
                ENM = [],
                BTL = [],
                MIX = [],
                SKL = [],
                ACTSKL = [],
                DLV = [],
                GET = [],
                PIC = [],
                REG = [new QuestConditionsData { DF = 1, BDR = 1, NOW = 0, QTY = 0, kind = 0 }],
                ARA = [],
                VIL = [],
                DUN = [],
                ARR = [],
                SPE = [],
                TALK = [],
                CLR = 0,
                ALT = 0,
                STP = 2, // EQuestSTP.TryTarget
                UL = string.Empty,
                CT = 0,
                CC = 0,
                LT = string.Empty,
                LC = string.Empty
            }
        ]
    };

    public static TutorialStatusListData BuildTutorialStatusList(IEnumerable<int> savedCompletedDfs, bool skipForceTutorials)
    {
        var completed = new HashSet<int>(savedCompletedDfs);
        if (skipForceTutorials)
        {
            foreach (var df in ForceTutorialDfs)
            {
                completed.Add(df);
            }
        }

        return new TutorialStatusListData
        {
            LIST = completed
                .OrderBy(df => df)
                .Select(df => new TutorialStatusData { DF = df, NAME = string.Empty, FIN = 1 })
                .ToArray()
        };
    }
}
