using AOOfflineServer.Core.Diagnostics;
using System.Text.Json;

namespace AOOfflineServer.Game;

public sealed record MasterRecipeEntry(
    int Df,
    int Categ,
    string Name,
    int RcpType,
    int[] LrcpCharaDfs,
    int[] RequiredMaterialDfs,
    bool StoryGated);

/// <summary>
/// Loads craftable item recipe definitions (RSP, RCP_TYPE, LRCP_CHARA) from OG item.json
/// and builds reverse indexes by material ItemDF and character CharaDF for dynamic recipe inspiration.
/// </summary>
public sealed class MasterRecipeCatalog
{
    private const string StoryUnlockMarker = "ストーリー進行でレシピ解放";

    public IReadOnlyList<MasterRecipeEntry> AllRecipes { get; }
    public IReadOnlyDictionary<int, MasterRecipeEntry> RecipesByDf { get; }
    public IReadOnlyDictionary<int, List<MasterRecipeEntry>> RecipesByMaterialDf { get; }
    public IReadOnlyDictionary<int, List<MasterRecipeEntry>> RecipesByCharaDf { get; }

    private MasterRecipeCatalog(
        IReadOnlyList<MasterRecipeEntry> allRecipes,
        IReadOnlyDictionary<int, MasterRecipeEntry> recipesByDf,
        IReadOnlyDictionary<int, List<MasterRecipeEntry>> recipesByMaterialDf,
        IReadOnlyDictionary<int, List<MasterRecipeEntry>> recipesByCharaDf)
    {
        AllRecipes = allRecipes;
        RecipesByDf = recipesByDf;
        RecipesByMaterialDf = recipesByMaterialDf;
        RecipesByCharaDf = recipesByCharaDf;
    }

    public static MasterRecipeCatalog Load(string masterDataDir)
    {
        var path = Path.Combine(masterDataDir, "item.json");
        var all = new List<MasterRecipeEntry>();
        var byDf = new Dictionary<int, MasterRecipeEntry>();
        var byMat = new Dictionary<int, List<MasterRecipeEntry>>();
        var byChara = new Dictionary<int, List<MasterRecipeEntry>>();

        if (!File.Exists(path))
        {
            return new MasterRecipeCatalog(all, byDf, byMat, byChara);
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!TryGetListArray(doc.RootElement, out var arr))
            {
                return new MasterRecipeCatalog(all, byDf, byMat, byChara);
            }

            foreach (var el in arr.EnumerateArray())
            {
                if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;

                var mats = ParseRequiredMaterialDfs(el);
                if (mats.Length == 0) continue;

                var categ = el.TryGetProperty("CATEG", out var catEl) && catEl.TryGetInt32(out var cv) ? cv : 11;
                var name = el.TryGetProperty("NAME", out var nmEl) ? (nmEl.GetString() ?? string.Empty) : string.Empty;
                var desc = el.TryGetProperty("DESC", out var dscEl) ? (dscEl.GetString() ?? string.Empty) : string.Empty;
                var rcpType = el.TryGetProperty("RCP_TYPE", out var rtEl) && rtEl.TryGetInt32(out var rtv) ? rtv : 0;
                var charas = ParseLrcpCharaDfs(el);
                var storyGated = desc.Contains(StoryUnlockMarker, StringComparison.Ordinal);

                var entry = new MasterRecipeEntry(df, categ, name, rcpType, charas, mats, storyGated);
                all.Add(entry);
                byDf[df] = entry;

                foreach (var matDf in mats)
                {
                    if (!byMat.TryGetValue(matDf, out var mList))
                    {
                        mList = [];
                        byMat[matDf] = mList;
                    }
                    mList.Add(entry);
                }

                foreach (var charaDf in charas)
                {
                    if (!byChara.TryGetValue(charaDf, out var cList))
                    {
                        cList = [];
                        byChara[charaDf] = cList;
                    }
                    cList.Add(entry);
                }
            }
        }
        catch (Exception ex) { AoDiag.Warn("MasterRecipeCatalog", "Ignored non-fatal error", ex); }

        return new MasterRecipeCatalog(all, byDf, byMat, byChara);
    }

    private static int[] ParseRequiredMaterialDfs(JsonElement el)
    {
        if (!el.TryGetProperty("RSP", out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        var list = new List<int>();
        var seen = new HashSet<int>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.TryGetProperty("DF", out var dfEl) && dfEl.TryGetInt32(out var df) && df > 0 && seen.Add(df))
            {
                list.Add(df);
            }
        }
        return [.. list];
    }

    private static int[] ParseLrcpCharaDfs(JsonElement el)
    {
        if (!el.TryGetProperty("LRCP_CHARA", out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        var list = new List<int>();
        var seen = new HashSet<int>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.TryGetProperty("DF", out var dfEl) && dfEl.TryGetInt32(out var df) && df > 0 && seen.Add(df))
            {
                list.Add(df);
            }
        }
        return [.. list];
    }

    private static bool TryGetListArray(JsonElement root, out JsonElement arr)
    {
        if (root.TryGetProperty("m_vList", out arr) && arr.ValueKind == JsonValueKind.Array) return true;
        if (root.TryGetProperty("List", out arr) && arr.ValueKind == JsonValueKind.Array) return true;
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
}
