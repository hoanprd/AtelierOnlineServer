using AOOfflineServer.Core.Diagnostics;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game;

public sealed record MasterConditionDef(int Df, int Categ, int Bdr, int Qty, int Area);
public sealed record MasterUnlockDef(int DegreeDf, int Step);
public sealed record MasterItemRewardTier(int Df, int Cnt, int Qty, int Trt);
public sealed record MasterItemRewardDef(int Df, int Cnt, int Qty, int Trt, MasterItemRewardTier[]? ExtraTiers = null);
public sealed record MasterWealthRewardDef(int Df, int Cnt);

public sealed record MasterQuestEntry(
    int Df,
    int Categ,
    int Group,
    int Type,
    string Name,
    string Desc,
    string ConditionDesc,
    int QuestNo,
    int QuestSubNo,
    int Chapter,
    int Chara,
    int Npc,
    int Area,
    int Event,
    int RnkPt,
    int Last,
    bool Invisible,
    int PartyIn,
    int KeyQuest,
    bool Challenge,
    int CostWealthDf,
    int CostWealthCnt,
    MasterUnlockDef[] Unlocks,
    int[] FlagsOn,
    MasterItemRewardDef[] RewardItems,
    MasterWealthRewardDef[] RewardWealth,
    MasterConditionDef[] Enm,
    MasterConditionDef[] Btl,
    MasterConditionDef[] Mix,
    MasterConditionDef[] Skl,
    MasterConditionDef[] ActSkl,
    MasterConditionDef[] Dlv,
    MasterConditionDef[] Alc,
    MasterConditionDef[] Get,
    MasterConditionDef[] Pic,
    MasterConditionDef[] Reg,
    MasterConditionDef[] Dun,
    MasterConditionDef[] Arr,
    MasterConditionDef[] Spe,
    MasterConditionDef[] Vil,
    MasterConditionDef[] Talk,
    MasterConditionDef[] Ara,
    int PrevQuestDf);

public sealed record MasterDegreeEntry(
    int Df,
    int Step,
    int Typ,
    int Rty,
    string Name,
    string Desc,
    int Prio,
    int KeySideQuest,
    int RowIndex = 0,
    bool IsMultiRow = false);

public sealed record MasterExtraQuestEntry(
    int Df,
    int PosId,
    int DungeonId,
    int FieldDf,
    int QuestDf,
    int[] KeyCharaDfs);

/// <summary>
/// Loads MasterData JSON definitions for quests, degrees, and extra quests from disk
/// with automatic chain-prerequisite computation (Main, Side, Chara).
/// </summary>
public sealed class MasterQuestCatalog
{
    public IReadOnlyDictionary<int, MasterQuestEntry> QuestsByDf { get; }
    public IReadOnlyList<MasterQuestEntry> AllQuests { get; }
    public IReadOnlyDictionary<(int Df, int Step), MasterDegreeEntry> DegreesByKey { get; }
    public IReadOnlyDictionary<int, MasterExtraQuestEntry> ExtraByQuestDf { get; }

    private MasterQuestCatalog(
        IReadOnlyDictionary<int, MasterQuestEntry> questsByDf,
        IReadOnlyList<MasterQuestEntry> allQuests,
        IReadOnlyDictionary<(int Df, int Step), MasterDegreeEntry> degreesByKey,
        IReadOnlyDictionary<int, MasterExtraQuestEntry> extraByQuestDf)
    {
        QuestsByDf = questsByDf;
        AllQuests = allQuests;
        DegreesByKey = degreesByKey;
        ExtraByQuestDf = extraByQuestDf;
    }

    public static MasterQuestCatalog Load(
        string masterDataDir,
        IReadOnlyDictionary<int, QuestMasterOverrideRow>? questOverrides = null,
        IReadOnlyDictionary<int, int[]>? sideQuestPrerequisites = null)
    {
        var rawQuests = LoadQuestsRaw(Path.Combine(masterDataDir, "quest.json"));
        var degrees = LoadDegrees(Path.Combine(masterDataDir, "degree.json"));
        var extras = LoadExtraQuests(Path.Combine(masterDataDir, "extraquest.json"));

        var prevMap = ComputePrevQuestMap(rawQuests, sideQuestPrerequisites);
        var all = new List<MasterQuestEntry>(rawQuests.Count);
        var byDf = new Dictionary<int, MasterQuestEntry>(rawQuests.Count);
        foreach (var q in rawQuests)
        {
            var ara = q.Ara;
            if (questOverrides is not null
                && questOverrides.TryGetValue(q.Df, out var ov)
                && ov.AraDf is { } newAraDf
                && newAraDf > 0
                && ara.Length > 0)
            {
                var updated = new MasterConditionDef[ara.Length];
                Array.Copy(ara, updated, ara.Length);
                updated[0] = updated[0] with { Df = newAraDf };
                ara = updated;
            }
            var resolved = q with { Ara = ara, PrevQuestDf = prevMap.TryGetValue(q.Df, out var prev) ? prev : 0 };
            all.Add(resolved);
            byDf[resolved.Df] = resolved;
        }

        return new MasterQuestCatalog(byDf, all, degrees, extras);
    }

    private static Dictionary<int, int> ComputePrevQuestMap(
        List<MasterQuestEntry> raw,
        IReadOnlyDictionary<int, int[]>? sideQuestPrerequisites = null)
    {
        var prev = new Dictionary<int, int>();

        // 1. Main quest linear chain across chapters (CATEG = 1)
        var mainOrdered = raw
            .Where(q => q.Categ == (int)AoQuestCategory.Main && !q.Invisible)
            .OrderBy(q => q.Chapter)
            .ThenBy(q => q.Df)
            .ToList();

        var lastMainByChapter = new Dictionary<int, int>();
        for (var i = 0; i < mainOrdered.Count; i++)
        {
            if (i > 0) prev[mainOrdered[i].Df] = mainOrdered[i - 1].Df;
            lastMainByChapter[mainOrdered[i].Chapter] = mainOrdered[i].Df;
        }

        // 2. Side quest chains within (Chapter, QuestNo); first step requires prior/current chapter last Main quest
        var sideGroups = raw
            .Where(q => q.Categ == (int)AoQuestCategory.Side && !q.Invisible)
            .GroupBy(q => (q.Chapter, q.QuestNo));
        foreach (var g in sideGroups)
        {
            var ordered = g.OrderBy(q => q.QuestSubNo).ThenBy(q => q.Df).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                if (i > 0)
                {
                    prev[ordered[i].Df] = ordered[i - 1].Df;
                }
                else if (lastMainByChapter.TryGetValue(ordered[i].Chapter, out var reqMain))
                {
                    prev[ordered[i].Df] = reqMain;
                }
                else
                {
                    var fallbackCh = lastMainByChapter.Keys.Where(k => k <= ordered[i].Chapter).DefaultIfEmpty(0).Max();
                    if (fallbackCh > 0)
                    {
                        prev[ordered[i].Df] = lastMainByChapter[fallbackCh];
                    }
                }
            }
        }

        // 3. Chara quest chains within (Chara, QuestNo)
        var charaGroups = raw
            .Where(q => q.Categ == (int)AoQuestCategory.Chara && !q.Invisible && q.Chara > 0)
            .GroupBy(q => (q.Chara, q.QuestNo));
        foreach (var g in charaGroups)
        {
            var ordered = g.OrderBy(q => q.QuestSubNo).ThenBy(q => q.Df).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                prev[ordered[i].Df] = ordered[i - 1].Df;
            }
        }

        // 4. Mirror Story linear chain (EVENT = 28, 800028001..800028120).
        // Rematch quests (800028988..800028998) are gated individually via SideQuestPrerequisite.csv.
        var mirrorStory = raw
            .Where(q => q.Event == 28 && !q.Invisible && q.Df is >= 800028001 and <= 800028120)
            .OrderBy(q => q.QuestNo)
            .ThenBy(q => q.Df)
            .ToList();
        for (var i = 1; i < mirrorStory.Count; i++)
        {
            prev[mirrorStory[i].Df] = mirrorStory[i - 1].Df;
        }

        // 5. Event story chains (GROUP = 4, EV != 28):
        //    Linear chain across CATEG=6 story steps NOT explicitly overridden by SideQuestPrerequisite.csv.
        //    Branches/daily repeatables (such as EV=14's 800014026 & 800014014..020) are configured purely in CSV!
        var events = raw
            .Where(q => q.Group == (int)AoQuestGroup.Event && q.Event > 0 && q.Event != 28 && !q.Invisible)
            .GroupBy(q => q.Event);
        foreach (var grp in events)
        {
            var storySteps = grp
                .Where(q => q.Categ == (int)AoQuestCategory.EventSpecial
                    && (sideQuestPrerequisites is null || !sideQuestPrerequisites.ContainsKey(q.Df)))
                .OrderBy(q => q.QuestNo)
                .ThenBy(q => q.QuestSubNo)
                .ThenBy(q => q.Df)
                .ToList();
            for (var i = 1; i < storySteps.Count; i++)
            {
                prev[storySteps[i].Df] = storySteps[i - 1].Df;
            }
        }

        return prev;
    }

    public static QuestDetailData BuildQuestDetail(
        MasterQuestEntry m,
        int stt,
        int stp,
        int cc = 0,
        string? lc = null,
        QuestDetailData? existing = null,
        string? timeLimit = null)
    {
        var detail = existing ?? new QuestDetailData();
        detail.DF = m.Df;
        detail.NAME = m.Name;
        detail.DESC = m.Desc;
        detail.STT = stt;
        // TL is Time Limit (DateTime string in QuestBar__Init), NOT title; permanent quests must stay empty.
        detail.TL = !string.IsNullOrWhiteSpace(timeLimit) && DateTime.TryParse(timeLimit, out _)
            ? timeLimit.Trim()
            : string.Empty;
        detail.CHA_ICON ??= string.Empty;
        detail.QUEST_NO = m.QuestNo.ToString();
        detail.CATEG = m.Categ;
        detail.TYPE = m.Type;
        detail.LAST_ON = m.Last;
        detail.CST = m.CostWealthCnt > 0
            ? new CostInfoData { WTH = new DfCntInfoData { DF = m.CostWealthDf, CNT = m.CostWealthCnt } }
            : null;
        detail.CLR = stt == (int)AoQuestState.Achieve ? 1 : 0;
        detail.STP = stp;
        detail.UL ??= string.Empty;
        detail.CC = cc;
        detail.LT ??= string.Empty;
        detail.LC = lc ?? string.Empty;

        detail.ENM = MergeConds(m.Enm, detail.ENM);
        detail.BTL = MergeConds(m.Btl, detail.BTL);
        detail.MIX = MergeConds(m.Mix, detail.MIX);
        detail.SKL = MergeConds(m.Skl, detail.SKL);
        detail.ACTSKL = MergeConds(m.ActSkl, detail.ACTSKL);
        detail.DLV = MergeConds(m.Dlv, detail.DLV);
        detail.GET = MergeConds(m.Get, detail.GET);
        detail.PIC = MergeConds(m.Pic, detail.PIC);
        detail.REG = MergeConds(m.Reg, detail.REG);
        detail.ARA = MergeConds(m.Ara, detail.ARA);
        detail.VIL = MergeConds(m.Vil, detail.VIL);
        detail.DUN = MergeConds(m.Dun, detail.DUN);
        detail.ARR = MergeConds(m.Arr, detail.ARR);
        detail.SPE = MergeConds(m.Spe, detail.SPE);
        detail.TALK = MergeConds(m.Talk, detail.TALK);
        return detail;
    }

    public static void ResetQuestConditionsNow(QuestDetailData q)
    {
        foreach (var arr in AllCondArrays(q))
        {
            if (arr is null) continue;
            foreach (var c in arr) c.NOW = 0;
        }
    }

    public static void FillAllConditionsNow(QuestDetailData q)
    {
        foreach (var arr in AllCondArrays(q))
        {
            if (arr is null) continue;
            foreach (var c in arr)
            {
                if (c.BDR > 0) c.NOW = c.BDR;
            }
        }
    }

    internal static bool IsAraConditionMatchingArea(
        MasterQuestCatalog catalog,
        int questDf,
        int index,
        int araDf,
        int targetArea)
    {
        if (!catalog.QuestsByDf.TryGetValue(questDf, out var mq))
        {
            return true;
        }
        if (index >= 0 && index < mq.Ara.Length && mq.Ara[index].Df == araDf)
        {
            var ma = mq.Ara[index];
            return ma.Area == targetArea || (ma.Area == 0 && (mq.Area == 0 || mq.Area == targetArea));
        }
        var hasEntry = false;
        foreach (var ma in mq.Ara)
        {
            if (ma.Df != araDf) continue;
            hasEntry = true;
            if (ma.Area == targetArea || (ma.Area == 0 && (mq.Area == 0 || mq.Area == targetArea)))
            {
                return true;
            }
        }
        return !hasEntry && (mq.Area == 0 || mq.Area == targetArea);
    }

    public static bool AreAllConditionsSatisfied(QuestDetailData q)
    {
        var hasAny = false;
        foreach (var arr in ActiveCondArrays(q))
        {
            if (arr is null || arr.Length == 0) continue;
            foreach (var c in arr)
            {
                if (c.BDR <= 0) continue;
                hasAny = true;
                if (c.NOW < c.BDR) return false;
            }
        }
        return hasAny;
    }

    private static IEnumerable<QuestConditionsData[]?> ActiveCondArrays(QuestDetailData q)
    {
        yield return q.ENM;
        yield return q.BTL;
        yield return q.MIX;
        yield return q.SKL;
        yield return q.ACTSKL;
        yield return q.DLV;
        yield return q.GET;
        yield return q.PIC;
        yield return q.REG;
        yield return q.ARA;
        yield return q.VIL;
        yield return q.DUN;
        yield return q.ARR;
        if (q.TYPE == (int)AoQuestType.Touch)
        {
            yield return q.SPE;
        }
        yield return q.TALK;
    }

    private static IEnumerable<QuestConditionsData[]?> AllCondArrays(QuestDetailData q)
    {
        yield return q.ENM;
        yield return q.BTL;
        yield return q.MIX;
        yield return q.SKL;
        yield return q.ACTSKL;
        yield return q.DLV;
        yield return q.GET;
        yield return q.PIC;
        yield return q.REG;
        yield return q.ARA;
        yield return q.VIL;
        yield return q.DUN;
        yield return q.ARR;
        yield return q.SPE;
        yield return q.TALK;
    }

    private static QuestConditionsData[]? MergeConds(MasterConditionDef[] defs, QuestConditionsData[]? existing)
    {
        if (defs.Length == 0) return null;
        var res = new QuestConditionsData[defs.Length];
        for (var i = 0; i < defs.Length; i++)
        {
            var d = defs[i];
            var now = 0;
            if (existing is not null)
            {
                var prev = existing.FirstOrDefault(e => e.DF == d.Df);
                if (prev is not null) now = prev.NOW;
            }
            res[i] = new QuestConditionsData
            {
                DF = d.Df,
                BDR = d.Bdr,
                NOW = now,
                QTY = d.Qty,
                kind = d.Categ
            };
        }
        return res;
    }

    private static List<MasterQuestEntry> LoadQuestsRaw(string path)
    {
        var list = new List<MasterQuestEntry>();
        if (!File.Exists(path)) return list;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!TryGetArrayProp(doc.RootElement, "m_vList", "List", out var arr)) return list;
            foreach (var el in arr.EnumerateArray())
            {
                var df = GetInt(el, "DF");
                if (df <= 0) continue;

                var costWthDf = 0;
                var costWthCnt = 0;
                if (el.TryGetProperty("COST", out var costEl) && costEl.ValueKind == JsonValueKind.Object
                    && costEl.TryGetProperty("WTH", out var wthEl) && wthEl.ValueKind == JsonValueKind.Object)
                {
                    costWthDf = GetInt(wthEl, "DF");
                    costWthCnt = GetInt(wthEl, "CNT");
                }

                var categ = GetInt(el, "CATEG");
                var rawQuestNo = GetInt(el, "QUEST_NO");
                // OG JP master/quest.json typo: 100004005 (夢への兆し5) has QUEST_NO=0; normalize Main QuestNo when <= 0.
                var questNo = (categ == (int)AoQuestCategory.Main && rawQuestNo <= 0 && df > 0)
                    ? (df % 1000)
                    : rawQuestNo;

                list.Add(new MasterQuestEntry(
                    Df: df,
                    Categ: categ,
                    Group: GetInt(el, "GROUP"),
                    Type: GetInt(el, "TYPE"),
                    Name: GetStr(el, "NAME"),
                    Desc: GetStr(el, "DESC"),
                    ConditionDesc: GetStr(el, "CONDITION"),
                    QuestNo: questNo,
                    QuestSubNo: GetInt(el, "QUEST_SUB_NO"),
                    Chapter: GetInt(el, "CHAPTER"),
                    Chara: GetInt(el, "CHARA"),
                    Npc: GetInt(el, "NPC"),
                    Area: GetInt(el, "AREA"),
                    Event: GetInt(el, "EVENT"),
                    RnkPt: GetInt(el, "RNK_PT"),
                    Last: GetInt(el, "LAST"),
                    Invisible: GetInt(el, "INVISIBLE") != 0,
                    PartyIn: GetInt(el, "PARTY_IN"),
                    KeyQuest: GetInt(el, "KEY_QUEST"),
                    Challenge: GetInt(el, "CHALLENGE") != 0,
                    CostWealthDf: costWthDf,
                    CostWealthCnt: costWthCnt,
                    Unlocks: ParseUnlocks(el),
                    FlagsOn: ParseFlagsOn(el),
                    RewardItems: ParseRewardItems(el),
                    RewardWealth: ParseRewardWealth(el),
                    Enm: ParseConds(el, "ENM"),
                    Btl: ParseConds(el, "BTL"),
                    Mix: ParseConds(el, "MIX"),
                    Skl: ParseConds(el, "SKL"),
                    ActSkl: ParseConds(el, "ACT_SKL"),
                    Dlv: ParseConds(el, "DLV"),
                    Alc: ParseConds(el, "ALC"),
                    Get: ParseConds(el, "GET"),
                    Pic: ParseConds(el, "PIC"),
                    Reg: ParseConds(el, "REG"),
                    Dun: ParseConds(el, "DUN"),
                    Arr: ParseConds(el, "ARR"),
                    Spe: ParseConds(el, "SPE"),
                    Vil: ParseConds(el, "VIL"),
                    Talk: ParseConds(el, "TALK"),
                    Ara: ParseConds(el, "ARA"),
                    PrevQuestDf: 0));
            }
        }
        catch (Exception ex) { AoDiag.Warn("MasterQuestCatalog", "Ignored non-fatal error", ex); }
        return list;
    }

    private static Dictionary<(int Df, int Step), MasterDegreeEntry> LoadDegrees(string path)
    {
        var map = new Dictionary<(int Df, int Step), MasterDegreeEntry>();
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!TryGetArrayProp(doc.RootElement, "List", "m_vList", out var arr)) return map;
            var dfCounts = new Dictionary<int, int>();
            foreach (var el in arr.EnumerateArray())
            {
                var cDf = GetInt(el, "DF");
                dfCounts[cDf] = dfCounts.GetValueOrDefault(cDf, 0) + 1;
            }
            var rowIdx = 0;
            foreach (var el in arr.EnumerateArray())
            {
                var currentIdx = rowIdx++;
                var df = GetInt(el, "DF");
                var stp = GetInt(el, "STP");
                if (df <= 0) continue;
                var isMultiRow = dfCounts.GetValueOrDefault(df, 0) > 1;
                map[(df, stp)] = new MasterDegreeEntry(
                    df,
                    stp,
                    GetInt(el, "TYP"),
                    GetInt(el, "RTY"),
                    GetStr(el, "NAME"),
                    GetStr(el, "DESC"),
                    GetInt(el, "PRIO"),
                    GetInt(el, "KEY_SIDE_QUEST"),
                    currentIdx,
                    isMultiRow);
            }
        }
        catch (Exception ex) { AoDiag.Warn("MasterQuestCatalog", "Ignored non-fatal error", ex); }
        return map;
    }

    private static Dictionary<int, MasterExtraQuestEntry> LoadExtraQuests(string path)
    {
        var map = new Dictionary<int, MasterExtraQuestEntry>();
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!TryGetArrayProp(doc.RootElement, "List", "m_vList", out var arr)) return map;
            foreach (var el in arr.EnumerateArray())
            {
                var qdf = GetInt(el, "iQuestDf");
                if (qdf <= 0) continue;
                var charas = new List<int>();
                if (el.TryGetProperty("arKeyCharaDf", out var cArr) && cArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var ce in cArr.EnumerateArray())
                    {
                        if (ce.TryGetInt32(out var cid) && cid > 0) charas.Add(cid);
                    }
                }
                map[qdf] = new MasterExtraQuestEntry(
                    GetInt(el, "iDf"),
                    GetInt(el, "iPosID"),
                    GetInt(el, "iDungeonID"),
                    GetInt(el, "iFieldDf"),
                    qdf,
                    charas.ToArray());
            }
        }
        catch (Exception ex) { AoDiag.Warn("MasterQuestCatalog", "Ignored non-fatal error", ex); }
        return map;
    }

    private static MasterUnlockDef[] ParseUnlocks(JsonElement el)
    {
        if (!el.TryGetProperty("UNLOCK", out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        var res = new List<MasterUnlockDef>();
        foreach (var item in arr.EnumerateArray())
        {
            var df = GetInt(item, "DF");
            if (df > 0) res.Add(new MasterUnlockDef(df, GetInt(item, "STP")));
        }
        return res.ToArray();
    }

    private static int[] ParseFlagsOn(JsonElement el)
    {
        if (!el.TryGetProperty("FLG_ON", out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        var res = new List<int>();
        foreach (var item in arr.EnumerateArray())
        {
            var df = GetInt(item, "DF");
            if (df > 0) res.Add(df);
        }
        return res.ToArray();
    }

    private static MasterItemRewardDef[] ParseRewardItems(JsonElement el)
    {
        if (!el.TryGetProperty("RWD_ITEM", out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        var res = new List<MasterItemRewardDef>();
        foreach (var item in arr.EnumerateArray())
        {
            var df = GetInt(item, "DF");
            var cnt = GetInt(item, "CNT");
            if (df > 0 && cnt > 0)
            {
                MasterItemRewardTier[]? extraTiers = null;
                if (item.TryGetProperty("EX_DF0", out _))
                {
                    extraTiers = new MasterItemRewardTier[5];
                    for (var ti = 0; ti < 5; ti++)
                    {
                        extraTiers[ti] = new MasterItemRewardTier(
                            GetInt(item, $"EX_DF{ti}", df),
                            GetInt(item, $"EX_CNT{ti}", cnt),
                            Math.Max(1, GetInt(item, $"EX_QTY{ti}", GetInt(item, "QTY", 50))),
                            GetInt(item, $"EX_TRT{ti}", GetInt(item, "TRT")));
                    }
                }
                res.Add(new MasterItemRewardDef(df, cnt, Math.Max(1, GetInt(item, "QTY", 50)), GetInt(item, "TRT"), extraTiers));
            }
        }
        return res.ToArray();
    }

    private static MasterWealthRewardDef[] ParseRewardWealth(JsonElement el)
    {
        if (!el.TryGetProperty("RWD_WTH", out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        var res = new List<MasterWealthRewardDef>();
        foreach (var item in arr.EnumerateArray())
        {
            var df = GetInt(item, "DF");
            var cnt = GetInt(item, "CNT");
            if (df > 0 && cnt > 0) res.Add(new MasterWealthRewardDef(df, cnt));
        }
        return res.ToArray();
    }

    private static MasterConditionDef[] ParseConds(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        var res = new List<MasterConditionDef>();
        foreach (var item in arr.EnumerateArray())
        {
            var df = GetInt(item, "DF");
            var bdr = GetInt(item, "BDR");
            if (df <= 0 && bdr <= 0) continue;
            res.Add(new MasterConditionDef(df, GetInt(item, "CATEG"), bdr, GetInt(item, "QTY"), GetInt(item, "AREA")));
        }
        return res.ToArray();
    }

    private static bool TryGetArrayProp(JsonElement root, string first, string second, out JsonElement arr)
    {
        if (root.TryGetProperty(first, out arr) && arr.ValueKind == JsonValueKind.Array) return true;
        if (root.TryGetProperty(second, out arr) && arr.ValueKind == JsonValueKind.Array) return true;
        foreach (var p in root.EnumerateObject())
        {
            if (p.Value.ValueKind == JsonValueKind.Array)
            {
                arr = p.Value;
                return true;
            }
        }
        arr = default;
        return false;
    }

    private static int GetInt(JsonElement el, string prop, int def = 0) =>
        el.TryGetProperty(prop, out var v) && v.TryGetInt32(out var iv) ? iv : def;

    private static string GetStr(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) ? (v.GetString() ?? string.Empty) : string.Empty;
}
