using AOOfflineServer.Core.Diagnostics;
using System.Text.Json;

namespace AOOfflineServer.Game;

public sealed record MasterCharaGrowStar(int Star, int Stone);
public sealed record MasterCharaFoodReq(int ItemDf, int MinQty);
public sealed record MasterCharaFoodStep(int No, int Grade, MasterCharaFoodReq[] Reqs);
public sealed record MasterCharaBlazeEntry(int Lv, int BlazeDf);

public sealed record MasterCharaEntry(
    int Df,
    int ExcWealthDf,
    MasterCharaGrowStar[] GrowStars,
    MasterCharaFoodStep[] FoodSteps,
    MasterCharaBlazeEntry[] BlazeArts,
    int Categ = 1,
    string Name = "",
    string Desc = "",
    int Gender = 2,
    int[]? WeaponGens = null)
{
    public int GetNeedLimitBreakCount(int currentGrade)
    {
        foreach (var g in GrowStars)
        {
            if (g.Star == currentGrade) return Math.Max(1, g.Stone);
        }
        return 10;
    }

    public int MaxGrade => Math.Max(7, GrowStars.Length + 1);

    public bool IsCatalogPlayable => Categ == 1 && ExcWealthDf > 0 && Df is not (8 or 9);

    public bool IsGachaRecruitable => Categ == 1 && ExcWealthDf > 0 && Df is not (1 or 2 or 8 or 9) && GrowStars.Length > 0;
}

public sealed record MasterBlazeLevelDef(int SkillDf, int ExpPt);
public sealed record MasterBlazeArtsEntry(int Df, MasterBlazeLevelDef[] Levels);

/// <summary>
/// Loads MasterData growth definitions from <c>chara.json</c>, <c>blaze_arts.json</c>,
/// and growth consumable values from <c>item.json</c> (EXP Potions &amp; Blaze Materia).
/// </summary>
public sealed class CharaMasterLookup
{
    public IReadOnlyDictionary<int, MasterCharaEntry> CharasByDf { get; }
    public IReadOnlyDictionary<int, MasterBlazeArtsEntry> BlazeArtsByDf { get; }
    public IReadOnlyDictionary<int, int> PotionExpByItemDf { get; }
    public IReadOnlyDictionary<int, int> BlazeMateriaExpByItemDf { get; }

    private CharaMasterLookup(
        IReadOnlyDictionary<int, MasterCharaEntry> charasByDf,
        IReadOnlyDictionary<int, MasterBlazeArtsEntry> blazeArtsByDf,
        IReadOnlyDictionary<int, int> potionExpByItemDf,
        IReadOnlyDictionary<int, int> blazeMateriaExpByItemDf)
    {
        CharasByDf = charasByDf;
        BlazeArtsByDf = blazeArtsByDf;
        PotionExpByItemDf = potionExpByItemDf;
        BlazeMateriaExpByItemDf = blazeMateriaExpByItemDf;
    }

    public int GetPotionExp(int itemDf) => PotionExpByItemDf.TryGetValue(itemDf, out var v) ? v : 0;
    public int GetBlazeMateriaExp(int itemDf) => BlazeMateriaExpByItemDf.TryGetValue(itemDf, out var v) ? v : 0;

    public static CharaMasterLookup Load(string masterDataDir)
    {
        var charas = LoadCharas(Path.Combine(masterDataDir, "chara.json"));
        var blazes = LoadBlazeArts(Path.Combine(masterDataDir, "blaze_arts.json"));
        var (potions, materias) = LoadGrowConsumables(Path.Combine(masterDataDir, "item.json"));
        return new CharaMasterLookup(charas, blazes, potions, materias);
    }

    private static Dictionary<int, MasterCharaEntry> LoadCharas(string path)
    {
        var map = new Dictionary<int, MasterCharaEntry>();
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("m_vList", out var list)) return map;
            foreach (var el in list.EnumerateArray())
            {
                if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                var exc = el.TryGetProperty("EXC", out var excEl) && excEl.TryGetInt32(out var exv) ? exv : 6;

                var stars = new List<MasterCharaGrowStar>();
                if (el.TryGetProperty("GROW", out var growArr) && growArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var g in growArr.EnumerateArray())
                    {
                        var st = g.TryGetProperty("STAR", out var stEl) && stEl.TryGetInt32(out var stv) ? stv : 0;
                        var stone = g.TryGetProperty("STONE", out var snEl) && snEl.TryGetInt32(out var snv) ? snv : 10;
                        if (st > 0) stars.Add(new MasterCharaGrowStar(st, stone));
                    }
                }

                var fdm = new List<MasterCharaFoodStep>();
                if (el.TryGetProperty("FDM", out var fdmArr) && fdmArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var f in fdmArr.EnumerateArray())
                    {
                        var no = f.TryGetProperty("NO", out var noEl) && noEl.TryGetInt32(out var nov) ? nov : 0;
                        var grd = f.TryGetProperty("GRD", out var grdEl) && grdEl.TryGetInt32(out var grdv) ? grdv : 1;
                        var reqs = new List<MasterCharaFoodReq>();
                        if (f.TryGetProperty("FD", out var fdArr) && fdArr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var r in fdArr.EnumerateArray())
                            {
                                var rdf = r.TryGetProperty("DF", out var rdfEl) && rdfEl.TryGetInt32(out var rdfv) ? rdfv : 0;
                                var rqty = r.TryGetProperty("QTY", out var rqtyEl) && rqtyEl.TryGetInt32(out var rqtyv) ? rqtyv : 0;
                                if (rdf > 0) reqs.Add(new MasterCharaFoodReq(rdf, rqty));
                            }
                        }
                        if (no > 0) fdm.Add(new MasterCharaFoodStep(no, grd, [.. reqs]));
                    }
                }

                var bas = new List<MasterCharaBlazeEntry>();
                if (el.TryGetProperty("BA", out var baArr) && baArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var b in baArr.EnumerateArray())
                    {
                        var bLv = b.TryGetProperty("LV", out var blEl) && blEl.TryGetInt32(out var blv) ? blv : 1;
                        var bDf = b.TryGetProperty("DF", out var bdfEl) && bdfEl.TryGetInt32(out var bdfv) ? bdfv : 0;
                        if (bDf > 0) bas.Add(new MasterCharaBlazeEntry(bLv, bDf));
                    }
                }

                var categ = el.TryGetProperty("CATEG", out var cEl) && cEl.TryGetInt32(out var cv) ? cv : 0;
                var name = el.TryGetProperty("NAME", out var nEl) ? (nEl.GetString() ?? string.Empty) : string.Empty;
                var desc = el.TryGetProperty("DESC", out var dEl) ? (dEl.GetString() ?? string.Empty) : string.Empty;
                var gender = el.TryGetProperty("GEN", out var gEl) && gEl.TryGetInt32(out var gv) ? gv : 2;
                var wpnGens = new List<int>();
                if (el.TryGetProperty("WEAPON", out var wArr) && wArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var w in wArr.EnumerateArray())
                    {
                        if (w.TryGetProperty("GEN", out var wgEl) && wgEl.TryGetInt32(out var wgv))
                        {
                            wpnGens.Add(wgv);
                        }
                    }
                }

                map[df] = new MasterCharaEntry(df, exc, [.. stars], [.. fdm], [.. bas], categ, name, desc, gender, [.. wpnGens]);
            }
        }
        catch (Exception ex) { AoDiag.Warn("CharaMasterLookup", "Ignored non-fatal error", ex); }
        return map;
    }

    private static Dictionary<int, MasterBlazeArtsEntry> LoadBlazeArts(string path)
    {
        var map = new Dictionary<int, MasterBlazeArtsEntry>();
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("m_vList", out var list)) return map;
            foreach (var el in list.EnumerateArray())
            {
                if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                var lvs = new List<MasterBlazeLevelDef>();
                if (el.TryGetProperty("LV", out var lvArr) && lvArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var lv in lvArr.EnumerateArray())
                    {
                        var skillDf = lv.TryGetProperty("SKILL_DF", out var skEl) && skEl.TryGetInt32(out var skv) ? skv : 0;
                        var expPt = lv.TryGetProperty("EXP_PT", out var epEl) && epEl.TryGetInt32(out var epv) ? epv : 0;
                        lvs.Add(new MasterBlazeLevelDef(skillDf, expPt));
                    }
                }
                map[df] = new MasterBlazeArtsEntry(df, [.. lvs]);
            }
        }
        catch (Exception ex) { AoDiag.Warn("CharaMasterLookup", "Ignored non-fatal error", ex); }
        return map;
    }

    private static (Dictionary<int, int> Potions, Dictionary<int, int> Materias) LoadGrowConsumables(string path)
    {
        var potions = new Dictionary<int, int>();
        var materias = new Dictionary<int, int>();
        if (!File.Exists(path)) return (potions, materias);
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("m_vList", out var list)) return (potions, materias);
            foreach (var el in list.EnumerateArray())
            {
                if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                var categ = el.TryGetProperty("CATEG", out var catEl) && catEl.TryGetInt32(out var cv) ? cv : 0;
                if (categ is not (50 or 56)) continue;

                var val = 0;
                if (el.TryGetProperty("SPC", out var spcArr) && spcArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var sp in spcArr.EnumerateArray())
                    {
                        if (sp.TryGetProperty("SKILL", out var skArr) && skArr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var sk in skArr.EnumerateArray())
                            {
                                if (sk.TryGetProperty("VAL", out var valEl) && valEl.TryGetInt32(out var vv) && vv > 0)
                                {
                                    val += vv;
                                }
                            }
                        }
                    }
                }
                if (val <= 0) continue;
                if (categ == 50) potions[df] = val;
                else materias[df] = val;
            }
        }
        catch (Exception ex) { AoDiag.Warn("CharaMasterLookup", "Ignored non-fatal error", ex); }
        return (potions, materias);
    }
}
