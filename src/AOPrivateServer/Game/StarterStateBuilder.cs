using AOPrivateServer.Config;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

/// <summary>
/// Builds authentic Atelier Online JP v3.15.3 starter player data driven by CSV configuration tables
/// (ExpTable, GlobalConfig, StarterInventory, StarterWealth, StarterRecipe, CompanionJoin, QuestConfig).
/// </summary>
public static class StarterStateBuilder
{
    public static int[] ForceTutorialDfs => GameConfigStore.Default.Current.Global.ForceTutorialDfs;

    public static AppearanceInfoData BuildAppearance(PlayerAccount acc, GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
        return new AppearanceInfoData
        {
            NAME = string.IsNullOrWhiteSpace(acc.Name) ? snap.Global.DefaultHeroName : acc.Name,
            GEN = acc.Gender > 0 ? acc.Gender : 2,
            HAI = acc.Hair > 0 ? acc.Hair : 1,
            HAI_C = acc.HairColor > 0 ? acc.HairColor : 1,
            SKI = acc.Skin > 0 ? acc.Skin : 1,
            FAC = acc.Face > 0 ? acc.Face : 1,
            EYE = acc.Eye > 0 ? acc.Eye : 2
        };
    }

    public static List<ExpTableData> BuildExpTable(int maxLv = 100, GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
        var list = snap.ExpTable
            .Where(r => r.Lv <= maxLv)
            .Select(r => new ExpTableData { LV = r.Lv, MIN = r.MinExp, MAX = r.MaxExp })
            .ToList();

        if (list.Count < maxLv)
        {
            var nextLv = list.Count == 0 ? 1 : list[^1].LV + 1;
            var cum = list.Count == 0 ? 0 : (int)list[^1].MAX;
            for (var lv = nextLv; lv <= maxLv; lv++)
            {
                var delta = lv switch
                {
                    1 => 5,
                    2 => 10,
                    3 => 18,
                    4 => 28,
                    5 => 42,
                    _ => (int)Math.Round(5.0 * Math.Pow(lv - 1, 1.95))
                };
                list.Add(new ExpTableData { LV = lv, MIN = cum, MAX = cum + delta });
                cum += delta;
            }
        }
        return list;
    }

    public static (int Min, int Max) GetExpBounds(List<ExpTableData>? table, int lv, GameConfigSnapshot? cfg = null)
    {
        var clampedLv = Math.Max(1, lv);
        var entry = table?.FirstOrDefault(e => e.LV == clampedLv);
        if (entry is not null)
        {
            return ((int)entry.MIN, (int)entry.MAX);
        }
        var fallback = BuildExpTable(Math.Max(100, clampedLv), cfg);
        var fb = fallback.FirstOrDefault(e => e.LV == clampedLv) ?? fallback[^1];
        return ((int)fb.MIN, (int)fb.MAX);
    }

    public static bool SyncLevelFromExp(PartyMemberData m, GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
        var changed = false;
        var firstMax = snap.ExpTable.Count > 0 ? snap.ExpTable[0].MaxExp : 5;
        if (m.EXP_LV is null || m.EXP_LV.Count < snap.ExpTable.Count || m.EXP_LV[0].MAX != firstMax)
        {
            m.EXP_LV = BuildExpTable(100, snap);
            changed = true;
        }

        var cap = Math.Max(1, m.LVCAP > 0 ? m.LVCAP : snap.Global.DefaultHeroLvCap);
        var targetLv = 1;
        while (targetLv < cap)
        {
            var bounds = GetExpBounds(m.EXP_LV, targetLv, snap);
            if (m.EXP < bounds.Max) break;
            targetLv++;
        }
        if (m.LV != targetLv)
        {
            m.LV = targetLv;
            changed = true;
        }
        return changed;
    }

    public static PartyInfoData BuildParty(PlayerAccount acc, GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
        var g = snap.Global;
        var heroMk = BuildAppearance(acc, snap);
        var expLv = BuildExpTable(100, snap);

        var heroEquRows = snap.StarterInventory
            .Where(x => x.Place == AoInventoryPlace.Equipped
                && x.EquipCharaDf == 1
                && (x.GenderFilter == AoGender.UnsetOrAll || (int)x.GenderFilter == heroMk.GEN))
            .ToList();
        var wrId = heroEquRows.FirstOrDefault(x => x.Categ == AoItemCategory.WeaponRight)?.SlotId ?? 22;
        var wlId = heroEquRows.FirstOrDefault(x => x.Categ == AoItemCategory.ShieldLeft)?.SlotId ?? 0;
        var hdId = heroEquRows.FirstOrDefault(x => x.Categ == AoItemCategory.Head)?.SlotId ?? 0;
        var bdId = heroEquRows.FirstOrDefault(x => x.Categ == AoItemCategory.Body)?.SlotId ?? 23;
        var acList = heroEquRows
            .Where(x => x.Categ == AoItemCategory.Accessory)
            .Select((x, idx) => new EquipAccessoryData { NO = idx + 1, ID = x.SlotId })
            .ToList();

        var enbList = snap.StarterInventory
            .Where(x => x.Place != AoInventoryPlace.Equipped && (int)x.Categ is 12 or 13 or 14 or 15 or 16)
            .GroupBy(x => (x.ItemDf, Categ: (int)x.Categ))
            .Select(grp => grp.Key)
            .OrderBy(k => k.ItemDf)
            .Select(k => new PartyItemEnableData { DF = k.ItemDf, CATEG = k.Categ })
            .ToList();

        return new PartyInfoData
        {
            ITM = new PartyItemInfoData
            {
                MANU = new PartyItemManualInfoData
                {
                    LIM = g.ManualItemSlotLimit,
                    LIST = []
                },
                AUTO = [],
                ENB = enbList
            },
            FRM =
            [
                new() { NO = 1, DF = 1, IA = 1 }
            ],
            MMB =
            [
                new PartyMemberData
                {
                    DF = 1,
                    GEN = heroMk.GEN,
                    NA = heroMk.NAME,
                    ICON = g.DefaultHeroIcon,
                    DESC = g.DefaultHeroDesc,
                    CTG = 1,
                    LV = 1,
                    EXP = 0,
                    EQU = new EquipDataModel { HD = hdId, WR = wrId, WL = wlId, BD = bdId, AC = acList, HD_V = 0, SD_V = 0 },
                    FAV = [],
                    MK = heroMk,
                    GRD = g.DefaultHeroGrade,
                    FDM = 0,
                    LVCAP = g.DefaultHeroLvCap,
                    CD_EQU = new EquipDataModel { AC = [] },
                    CD_V = [0, 0, 0, 0, 0, 0, 0, 0, 0],
                    EXP_LV = expLv,
                    ROLE = new MemberRoleData { ROLETYPE = 1, FID = 0, ROLETM = string.Empty },
                    BAL = []
                }
            ],
            BA_USG_CNT = 0
        };
    }

    public static (PartyMemberData Member, List<InventoryInfoData> Equips)? CreateCompanionJoinData(
        int charaDf,
        Func<long> nextItemId,
        GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
        if (!snap.CompanionJoins.TryGetValue(charaDf, out var row))
        {
            return null;
        }

        var g = snap.Global;
        var expLv = BuildExpTable(100, snap);
        var eqs = new List<InventoryInfoData>();

        InventoryInfoData MakeEq(long id, int df, int categ)
        {
            var tier = PlayerStateService.ResolveEquipQualityTier(row.InitQty, g.DefaultQualityLimit, snap);
            return new()
            {
                ID = id,
                DF = df,
                CATEG = categ,
                QTY = row.InitQty,
                QTYLM = g.DefaultQualityLimit,
                QUA = 1,
                STT = new InventoryStatusData { LV = 1, LVCAP = tier.LvCap, LVBRK = tier.LvBrk, EXP = 0 },
                TRT = 0,
                HLD = 0,
                EC = row.CharaDf,
                PLC = 3,
                NEW = 0,
                QTEXP = PlayerStateService.ComputeQualityExp(row.InitQty, snap)
            };
        }

        long hdId = 0, wrId = 0, bdId = 0;
        if (row.HeadDf > 0) { hdId = nextItemId(); eqs.Add(MakeEq(hdId, row.HeadDf, 31)); }
        if (row.WeaponDf > 0) { wrId = nextItemId(); eqs.Add(MakeEq(wrId, row.WeaponDf, 20)); }
        if (row.BodyDf > 0) { bdId = nextItemId(); eqs.Add(MakeEq(bdId, row.BodyDf, 32)); }
        var acList = new List<EquipAccessoryData>();
        if (row.AccDf > 0)
        {
            var acId = nextItemId();
            eqs.Add(MakeEq(acId, row.AccDf, 40));
            acList.Add(new EquipAccessoryData { NO = 1, ID = acId });
        }

        var member = new PartyMemberData
        {
            DF = row.CharaDf,
            GEN = (int)row.Gender,
            NA = row.Name,
            ICON = row.Icon,
            DESC = row.Desc,
            CTG = 2,
            LV = row.InitLv,
            EXP = 0,
            EQU = new EquipDataModel { HD = hdId, WR = wrId, WL = 0, BD = bdId, AC = acList, HD_V = row.HeadVisible, SD_V = 0 },
            FAV = [],
            MK = new AppearanceInfoData { NAME = row.Name, GEN = (int)row.Gender, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 },
            GRD = row.Grade,
            FDM = 0,
            LVCAP = row.LvCap,
            CD_EQU = new EquipDataModel { AC = [] },
            CD_V = [0, 0, 0, 0, 0, 0, 0, 0, 0],
            EXP_LV = expLv,
            ROLE = new MemberRoleData { ROLETYPE = 1, FID = 0, ROLETM = string.Empty },
            BAL = []
        };
        return (member, eqs);
    }

    private static InventoryInfoData CreateFromStarterRow(StarterInventoryRow row, int plc, GameConfigSnapshot snap)
    {
        var g = snap.Global;
        var categInt = (int)row.Categ;
        var isEquip = categInt is >= 20 and <= 49;
        var tier = isEquip ? PlayerStateService.ResolveEquipQualityTier(row.Qty, g.DefaultQualityLimit, snap) : (LvCap: 0, LvBrk: 0, StarCount: 1);
        return new InventoryInfoData
        {
            ID = row.SlotId,
            DF = row.ItemDf,
            CATEG = categInt,
            QTY = row.Qty,
            QTYLM = g.DefaultQualityLimit,
            QUA = 1,
            STT = isEquip
                ? new InventoryStatusData { LV = 1, LVCAP = tier.LvCap, LVBRK = tier.LvBrk, EXP = 0 }
                : new InventoryStatusData { LV = 0, LVCAP = 0, LVBRK = 0, EXP = 0 },
            TRT = 0,
            HLD = 0,
            EC = row.EquipCharaDf,
            PLC = plc,
            NEW = 0,
            QTEXP = row.QtExp >= 0 ? row.QtExp : PlayerStateService.ComputeQualityExp(row.Qty, snap)
        };
    }

    public static InventoryListData BuildInventory(int heroGender = 2, GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
        var g = snap.Global;
        var filtered = snap.StarterInventory
            .Where(x => x.GenderFilter == AoGender.UnsetOrAll || (int)x.GenderFilter == heroGender);

        var con = filtered
            .Where(x => x.Place == AoInventoryPlace.Container)
            .Select(x => CreateFromStarterRow(x, (int)AoInventoryPlace.Container, snap))
            .ToList();
        var rck = filtered
            .Where(x => x.Place == AoInventoryPlace.Rucksack)
            .Select(x => CreateFromStarterRow(x, (int)AoInventoryPlace.Rucksack, snap))
            .ToList();
        var equ = filtered
            .Where(x => x.Place == AoInventoryPlace.Equipped)
            .Select(x => CreateFromStarterRow(x, (int)AoInventoryPlace.Equipped, snap))
            .ToList();

        return new InventoryListData
        {
            INFO = new InventoryListInfoData
            {
                CON = new InventoryListHaveData { CNT = con.Count, SZ = g.ContainerSize },
                RCK = new InventoryListHaveData { CNT = rck.Count, SZ = g.RucksackSize }
            },
            CON = con,
            RCK = rck,
            EQU = equ,
            CD_EQU = []
        };
    }

    public static WealthListData BuildWealth(GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
        return new WealthListData
        {
            LIST = snap.StarterWealth
                .Select(w => new WealthInfoData
                {
                    DF = (int)w.WealthDf,
                    CHG = new WealthCompensationData { PRC = 0, GVN = w.Amount }
                })
                .ToList(),
            WTH_ADD = []
        };
    }

    public static UnlockGateListData BuildUnlockGates() => new()
    {
        LIST = []
    };

    public static UnlockAreaListData BuildUnlockAreas() => new()
    {
        LIST =
        [
            new() { DF = 99 }
        ]
    };

    public static AlchemyUserInfoData BuildAlchemy(GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
        var g = snap.Global;
        var ulrcp = snap.StarterRecipes
            .Where(r => r.UnlockOnStart)
            .Select(r => r.RecipeDf)
            .ToList();

        return new AlchemyUserInfoData
        {
            LV = g.InitAlchemyLv,
            EXP = 0,
            EXN = g.InitAlchemyExn,
            EXB = 0,
            NRC = ulrcp.Count,
            ULRCP = ulrcp
        };
    }

    public static PresentListData BuildPresentList() => new()
    {
        CNT = 0,
        LIST = []
    };

    public static QuestDetailData MakeQuestFromConfig(QuestConfigRow q)
    {
        var cond = new QuestConditionsData { DF = q.CondTargetDf, BDR = q.CondBdr, NOW = 0, QTY = 0, kind = 0 };
        var kind = q.CondKind;
        return new QuestDetailData
        {
            DF = q.QuestDf,
            NAME = q.Name,
            DESC = q.Desc,
            STT = (int)q.InitStt,
            TL = string.Empty,
            CHA_ICON = string.Empty,
            QUEST_NO = q.QuestNo,
            CATEG = (int)q.Categ,
            TYPE = q.Type,
            INT_VAL = 0,
            LAST_ON = 0,
            CST = null,
            ENM = kind == AoQuestCondKind.ENM ? [cond] : [],
            BTL = [],
            MIX = [],
            SKL = [],
            ACTSKL = [],
            DLV = kind == AoQuestCondKind.DLV ? [cond] : [],
            GET = kind == AoQuestCondKind.GET ? [cond] : [],
            PIC = kind == AoQuestCondKind.PIC ? [cond] : [],
            REG = kind == AoQuestCondKind.REG ? [cond] : [],
            ARA = [],
            VIL = [],
            DUN = [],
            ARR = [],
            SPE = [],
            TALK = kind == AoQuestCondKind.TALK ? [cond] : [],
            CLR = 0,
            ALT = 0,
            STP = (int)q.InitStp,
            UL = string.Empty,
            CT = 0,
            CC = 0,
            LT = string.Empty,
            LC = string.Empty
        };
    }

    public static QuestSummaryData BuildQuestSummary(GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
        return new QuestSummaryData
        {
            LIST = snap.Quests
                .Where(q => q.IsStarter && q.Categ == AoQuestCategory.Main)
                .Select(MakeQuestFromConfig)
                .ToArray()
        };
    }

    public static TutorialStatusListData BuildTutorialStatusList(
        IEnumerable<int> savedCompletedDfs,
        bool skipForceTutorials,
        GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
        var completed = new HashSet<int>(savedCompletedDfs);
        if (skipForceTutorials)
        {
            foreach (var df in snap.Global.ForceTutorialDfs)
            {
                completed.Add(df);
            }
        }
        if (snap.CharacterGrowth.UnlockFoodTutorialEarly)
        {
            completed.Add(52);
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
