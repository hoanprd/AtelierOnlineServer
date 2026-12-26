using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class RecipeService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;

    public RecipeService(PlayerStateStore store, IMasterDataRepository master)
    {
        _store = store;
        _master = master;
    }

    internal static bool RecordObtainedItemsFromInventoryLocked(PlayerGameState s)
    {
        var changed = false;
        s.ObtainedItemDfs ??= [];
        foreach (var list in new[] { s.Inventory.RCK, s.Inventory.CON, s.Inventory.EQU })
        {
            if (list is null) continue;
            foreach (var it in list)
            {
                if (it.DF > 0 && s.ObtainedItemDfs.Add(it.DF))
                {
                    changed = true;
                }
            }
        }
        return changed;
    }

    internal static bool SyncAlchemyRecipesLocked(PlayerGameState s)
    {
        s.Recipes.Sort((a, b) => a.DF.CompareTo(b.DF));
        var expectedUlrcp = s.Recipes.Select(r => r.DF).ToList();
        var expectedNrc = s.Recipes.Count(r => r.NEW > 0);
        var currentUlrcp = s.Alchemy.ULRCP ?? [];
        var sameList = currentUlrcp.Count == expectedUlrcp.Count && currentUlrcp.SequenceEqual(expectedUlrcp);
        if (sameList && s.Alchemy.NRC == expectedNrc) return false;

        s.Alchemy.ULRCP = expectedUlrcp;
        s.Alchemy.NRC = expectedNrc;
        return true;
    }

    internal bool DoesRecipeSatisfyUnlockLocked(PlayerGameState s, MasterRecipeEntry entry)
    {
        var mode = _store.Config.Global.RecipeUnlockMode;
        if (mode == AoRecipeUnlockMode.Disabled || entry.RequiredMaterialDfs.Length == 0) return false;
        if (entry.StoryGated && !s.ClearedQuestDfs.Contains(_store.Config.Global.TutorialCompleteQuestDf)) return false;

        if (entry.RcpType == 1 && entry.LrcpCharaDfs.Length > 0)
        {
            var ownedCharas = (s.Party.MMB ?? []).Select(m => m.DF).ToHashSet();
            if (!entry.LrcpCharaDfs.Any(c => ownedCharas.Contains(c))) return false;
        }

        return mode == AoRecipeUnlockMode.AnyMaterial
            ? entry.RequiredMaterialDfs.Any(d => s.ObtainedItemDfs.Contains(d))
            : entry.RequiredMaterialDfs.All(d => s.ObtainedItemDfs.Contains(d));
    }

    internal bool UnlockRecipesForObtainedItemsLocked(PlayerGameState s, IEnumerable<int> itemDfs)
    {
        s.ObtainedItemDfs ??= [];
        var newlyAddedDfs = new List<int>();
        foreach (var df in itemDfs)
        {
            if (df > 0 && s.ObtainedItemDfs.Add(df))
            {
                newlyAddedDfs.Add(df);
            }
            else if (df > 0)
            {
                newlyAddedDfs.Add(df);
            }
        }

        if (newlyAddedDfs.Count == 0 || _store.Config.Global.RecipeUnlockMode == AoRecipeUnlockMode.Disabled)
        {
            return false;
        }

        var catalog = _master.GetMasterRecipeCatalog();
        if (catalog.AllRecipes.Count == 0) return false;

        var existingDfs = s.Recipes.Select(r => r.DF).ToHashSet();
        var candidates = new Dictionary<int, MasterRecipeEntry>();
        foreach (var matDf in newlyAddedDfs.Distinct())
        {
            if (!catalog.RecipesByMaterialDf.TryGetValue(matDf, out var list)) continue;
            foreach (var entry in list)
            {
                if (!existingDfs.Contains(entry.Df))
                {
                    candidates[entry.Df] = entry;
                }
            }
        }

        var unlockedAny = false;
        foreach (var entry in candidates.Values.OrderBy(e => e.Df))
        {
            if (!DoesRecipeSatisfyUnlockLocked(s, entry)) continue;
            s.Recipes.Add(new RecipeInfoData
            {
                DF = entry.Df,
                VL = 1,
                NEW = 1,
                NUM = 0,
                GFDT = PlayerStateStore.NowJstString()
            });
            unlockedAny = true;
        }

        if (unlockedAny)
        {
            SyncAlchemyRecipesLocked(s);
        }
        return unlockedAny;
    }

    internal bool UnlockCraftableEquipRecipesLocked(PlayerGameState s, IEnumerable<int> equipDfs)
    {
        var catalog = _master.GetMasterRecipeCatalog();
        if (catalog.AllRecipes.Count == 0) return false;

        var existingDfs = s.Recipes.Select(r => r.DF).ToHashSet();
        var unlockedAny = false;
        foreach (var df in equipDfs.Distinct())
        {
            if (df <= 0 || existingDfs.Contains(df)) continue;
            if (!catalog.RecipesByDf.TryGetValue(df, out var entry)) continue;
            if (entry.RequiredMaterialDfs.Length == 0) continue;
            if (entry.StoryGated && !s.ClearedQuestDfs.Contains(_store.Config.Global.TutorialCompleteQuestDf)) continue;
            if (entry.RcpType == 1 && entry.LrcpCharaDfs.Length > 0)
            {
                var ownedCharas = (s.Party.MMB ?? []).Select(m => m.DF).ToHashSet();
                if (!entry.LrcpCharaDfs.Any(c => ownedCharas.Contains(c))) continue;
            }

            s.Recipes.Add(new RecipeInfoData
            {
                DF = entry.Df,
                VL = 1,
                NEW = 1,
                NUM = 0,
                GFDT = PlayerStateStore.NowJstString()
            });
            existingDfs.Add(entry.Df);
            unlockedAny = true;
        }

        if (unlockedAny)
        {
            SyncAlchemyRecipesLocked(s);
        }
        return unlockedAny;
    }

    internal bool ReconcileRecipesLocked(PlayerGameState s)
    {
        var changed = RecordObtainedItemsFromInventoryLocked(s);
        var starterMap = _store.Config.StarterRecipes
            .Where(r => r.UnlockOnStart)
            .GroupBy(r => r.RecipeDf)
            .ToDictionary(g => g.Key, g => g.First());

        var catalog = _master.GetMasterRecipeCatalog();
        var removed = s.Recipes.RemoveAll(r =>
            r.VL != 1
            && r.NUM == 0
            && !starterMap.ContainsKey(r.DF)
            && !(catalog.RecipesByDf.TryGetValue(r.DF, out var entry) && DoesRecipeSatisfyUnlockLocked(s, entry)));
        if (removed > 0) changed = true;

        foreach (var sr in starterMap.Values.OrderBy(r => r.RecipeDf))
        {
            var existing = s.Recipes.FirstOrDefault(r => r.DF == sr.RecipeDf);
            if (existing is null)
            {
                s.Recipes.Add(new RecipeInfoData
                {
                    DF = sr.RecipeDf,
                    VL = sr.VisibilityLv,
                    NEW = 1,
                    NUM = 0,
                    GFDT = string.Empty
                });
                changed = true;
            }
            else if (existing.VL != sr.VisibilityLv)
            {
                existing.VL = sr.VisibilityLv;
                changed = true;
            }
        }

        if (UnlockRecipesForObtainedItemsLocked(s, [.. s.ObtainedItemDfs]))
        {
            changed = true;
        }

        if (SyncAlchemyRecipesLocked(s))
        {
            changed = true;
        }

        return changed;
    }

    internal bool ReconcileOnLoadLocked(PlayerAccount acc, PlayerGameState loaded)
    {
        var changed = false;
        var snap = _store.Config;
        if (!loaded.AppliedMigrations.Contains("alchemy_exn_v1"))
        {
            loaded.Alchemy ??= StarterStateBuilder.BuildAlchemy(snap);
            loaded.Alchemy.LV = Math.Max(1, loaded.Alchemy.LV);
            var expectedExn = Math.Max(1, loaded.Alchemy.LV * Math.Max(1, snap.Global.AlchemyNextExpMultiplier));
            loaded.Alchemy.EXN = expectedExn;
            loaded.Alchemy.EXB = 0;
            loaded.Alchemy.EXP = Math.Clamp(loaded.Alchemy.EXP, 0, Math.Max(0, expectedExn - 1));
            loaded.AppliedMigrations.Add("alchemy_exn_v1");
            changed = true;
        }
        if (RecordObtainedItemsFromInventoryLocked(loaded)) changed = true;
        if (SyncAlchemyRecipesLocked(loaded)) changed = true;
        return changed;
    }
}
