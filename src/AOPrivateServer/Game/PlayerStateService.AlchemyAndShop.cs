using System.Globalization;
using AOPrivateServer.Config;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed partial class PlayerStateService
{
    #region Alchemy & Forge

    public RecipeListData GetRecipes(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            return new RecipeListData { RCP = [.. s.Recipes.OrderBy(r => r.DF)] };
        }
    }

    public AlchemyUserInfoData MarkRecipeViewed(PlayerAccount acc, int recipeDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var changed = false;
            var rcp = recipeDf > 0 ? s.Recipes.FirstOrDefault(r => r.DF == recipeDf) : null;
            if (rcp is not null && rcp.NEW != 0)
            {
                rcp.NEW = 0;
                changed = true;
            }
            if (SyncAlchemyRecipesLocked(s) || changed)
            {
                SaveLocked(acc.Id, s);
            }
            return s.Alchemy;
        }
    }

    private static bool RecordObtainedItemsFromInventoryLocked(PlayerGameState s)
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

    private static bool SyncAlchemyRecipesLocked(PlayerGameState s)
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

    private bool DoesRecipeSatisfyUnlockLocked(PlayerGameState s, MasterRecipeEntry entry)
    {
        var mode = Config.Global.RecipeUnlockMode;
        if (mode == AoRecipeUnlockMode.Disabled || entry.RequiredMaterialDfs.Length == 0) return false;
        if (entry.StoryGated && !s.ClearedQuestDfs.Contains(100001001)) return false;

        if (entry.RcpType == 1 && entry.LrcpCharaDfs.Length > 0)
        {
            var ownedCharas = (s.Party.MMB ?? []).Select(m => m.DF).ToHashSet();
            if (!entry.LrcpCharaDfs.Any(c => ownedCharas.Contains(c))) return false;
        }

        return mode == AoRecipeUnlockMode.AnyMaterial
            ? entry.RequiredMaterialDfs.Any(d => s.ObtainedItemDfs.Contains(d))
            : entry.RequiredMaterialDfs.All(d => s.ObtainedItemDfs.Contains(d));
    }

    private bool UnlockRecipesForObtainedItemsLocked(PlayerGameState s, IEnumerable<int> itemDfs)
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

        if (newlyAddedDfs.Count == 0 || Config.Global.RecipeUnlockMode == AoRecipeUnlockMode.Disabled)
        {
            return false;
        }

        var catalog = GetMasterRecipeCatalog();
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
                GFDT = NowJstString()
            });
            unlockedAny = true;
        }

        if (unlockedAny)
        {
            SyncAlchemyRecipesLocked(s);
        }
        return unlockedAny;
    }

    private bool UnlockCraftableEquipRecipesLocked(PlayerGameState s, IEnumerable<int> equipDfs)
    {
        var catalog = GetMasterRecipeCatalog();
        if (catalog.AllRecipes.Count == 0) return false;

        var existingDfs = s.Recipes.Select(r => r.DF).ToHashSet();
        var unlockedAny = false;
        foreach (var df in equipDfs.Distinct())
        {
            if (df <= 0 || existingDfs.Contains(df)) continue;
            if (!catalog.RecipesByDf.TryGetValue(df, out var entry)) continue;
            if (entry.RequiredMaterialDfs.Length == 0) continue;
            if (entry.StoryGated && !s.ClearedQuestDfs.Contains(100001001)) continue;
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
                GFDT = NowJstString()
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

    private bool ReconcileRecipesLocked(PlayerGameState s)
    {
        var changed = RecordObtainedItemsFromInventoryLocked(s);
        var starterMap = Config.StarterRecipes
            .Where(r => r.UnlockOnStart)
            .GroupBy(r => r.RecipeDf)
            .ToDictionary(g => g.Key, g => g.First());

        var catalog = GetMasterRecipeCatalog();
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

    public (InventoryListData Inv, WealthListData Wealth) PickAlchemyTrait(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var inv = BuildFilteredInventoryViewLocked(
                s,
                equPred: null,
                rckPred: it => it.TRT > 0 && it.EC == 0,
                conPred: it => it.TRT > 0 && it.EC == 0);
            return (inv, s.Wealth);
        }
    }

    private static bool IsTraitCompatibleForRecipe(SkillMasterMeta meta, int recipeCateg)
    {
        if (meta.SkillLv <= 0) return false;
        if (IsEquipCategory(recipeCateg)) return meta.InventoryKind == 0;
        if (recipeCateg is >= 12 and <= 16) return meta.InventoryKind == 1 && meta.Category != 33;
        return meta.InventoryKind is 0 or 1;
    }

    private sealed record AlchemyEvaluation(
        int ExpectedQty,
        CandidateSkillData[]? Trc,
        (int TraitId, double Weight)[] WeightedTraits,
        ItemParamData Equ,
        List<InventoryInfoData> MatItems,
        InventoryInfoData? FreeItem,
        int EtherCost,
        int SpoonCost,
        ItemMasterData? RecipeMaster,
        int RecipeCategory);

    private AlchemyEvaluation EvaluateAlchemyLocked(
        PlayerGameState s,
        int recipeDf,
        long[] matIds,
        long freeId,
        GameConfigSnapshot snap)
    {
        var g = snap.Global;
        var itemMasters = GetItemMasterLookup().ByDf;
        itemMasters.TryGetValue(recipeDf, out var master);
        var recipeCateg = master?.Categ ?? GetItemCategory(recipeDf);
        var skillLookup = GetSkillMasterLookup();

        var rckOrConById = new Dictionary<long, InventoryInfoData>();
        foreach (var it in (s.Inventory.RCK ?? []).Concat(s.Inventory.CON ?? []))
        {
            if (it.ID > 0 && it.EC == 0)
            {
                rckOrConById[it.ID] = it;
            }
        }

        var matItems = new List<InventoryInfoData>();
        var seenMatIds = new HashSet<long>();
        foreach (var id in matIds)
        {
            if (id <= 0 || !seenMatIds.Add(id)) continue;
            if (rckOrConById.TryGetValue(id, out var matItem))
            {
                matItems.Add(matItem);
            }
        }

        InventoryInfoData? freeItem = null;
        if (freeId > 0 && !seenMatIds.Contains(freeId) && rckOrConById.TryGetValue(freeId, out var resolvedFree))
        {
            freeItem = resolvedFree;
        }

        int expectedQty;
        if (matItems.Count == 0)
        {
            expectedQty = Math.Clamp(g.AlchemyDefaultQty, 1, Math.Max(1, g.AlchemyMaxQuality));
        }
        else
        {
            var avgQty = (int)Math.Floor(matItems.Average(i => (double)i.QTY));
            var qualityUpBonus = 0;
            // OG 品質上昇 (127) boosts quality ONLY from MAT slots, never from FREE slot.
            foreach (var m in matItems)
            {
                if (m.TRT > 0
                    && skillLookup.ById.TryGetValue(m.TRT, out var msk)
                    && msk.Effect == (int)AoSkillEffectKind.QualityUp)
                {
                    qualityUpBonus += (int)Math.Round(msk.EffectValue);
                }

                if (itemMasters.TryGetValue(m.DF, out var mm) && mm.SpcSkills.Length > 0)
                {
                    var bestTier = mm.SpcSkills
                        .Where(t => t.Thr <= m.QTY)
                        .OrderByDescending(t => t.Thr)
                        .FirstOrDefault();
                    if (bestTier.SkillDfs is { Length: > 0 })
                    {
                        foreach (var sdf in bestTier.SkillDfs)
                        {
                            if (skillLookup.ById.TryGetValue(sdf, out var spcSk)
                                && spcSk.Effect == (int)AoSkillEffectKind.QualityUp)
                            {
                                qualityUpBonus += (int)Math.Round(spcSk.EffectValue);
                            }
                        }
                    }
                }
            }
            expectedQty = Math.Clamp(avgQty + qualityUpBonus, 1, Math.Max(1, g.AlchemyMaxQuality));
        }

        var matCompat = new List<(InventoryInfoData Item, SkillMasterMeta Meta)>();
        foreach (var m in matItems)
        {
            if (m.TRT > 0
                && skillLookup.ById.TryGetValue(m.TRT, out var mMeta)
                && IsTraitCompatibleForRecipe(mMeta, recipeCateg))
            {
                matCompat.Add((m, mMeta));
            }
        }

        var rawEntries = new List<(int TraitId, double Weight, int Ev)>();
        var mergedEntries = new List<(int TraitId, double Weight, int Ev)>();
        var mergedIndex = new Dictionary<int, int>();

        void AddCandidate(int traitId, double weight, int ev)
        {
            if (traitId <= 0 || weight <= 0.0) return;
            rawEntries.Add((traitId, weight, ev));
            if (mergedIndex.TryGetValue(traitId, out var idx))
            {
                var cur = mergedEntries[idx];
                mergedEntries[idx] = (traitId, cur.Weight + weight, Math.Max(cur.Ev, ev));
            }
            else
            {
                mergedIndex[traitId] = mergedEntries.Count;
                mergedEntries.Add((traitId, weight, ev));
            }
        }

        if (freeItem is { TRT: > 0 }
            && skillLookup.ById.TryGetValue(freeItem.TRT, out var freeMeta)
            && IsTraitCompatibleForRecipe(freeMeta, recipeCateg))
        {
            var freeFam = freeMeta.Id / 100;
            AddCandidate(freeMeta.Id, 1.0, 0);

            if (g.AlchemyEnableTraitRankUp && freeMeta.SkillLv < 15)
            {
                var sameCount = 1 + matCompat.Count(x => x.Meta.Id == freeMeta.Id);
                var needCount = freeMeta.SkillLv >= g.AlchemyRankUp3MatMinLv ? 3 : 2;
                if (sameCount >= needCount)
                {
                    var nextId = ResolveTraitId(freeFam, freeMeta.SkillLv + 1);
                    if (nextId > 0
                        && skillLookup.ById.TryGetValue(nextId, out var nextMeta)
                        && IsTraitCompatibleForRecipe(nextMeta, recipeCateg))
                    {
                        AddCandidate(nextId, 1.0, 1);
                    }
                }
            }

            if (g.AlchemyEnableTraitCombo)
            {
                var maxLvByFam = new Dictionary<int, int> { [freeFam] = freeMeta.SkillLv };
                foreach (var (_, mMeta) in matCompat)
                {
                    var fam = mMeta.Id / 100;
                    maxLvByFam[fam] = Math.Max(maxLvByFam.GetValueOrDefault(fam, 0), mMeta.SkillLv);
                }

                foreach (var rule in skillLookup.ComboRules)
                {
                    if (!rule.RequiredComponentFamilies.Contains(freeFam)
                        || !rule.RequiredComponentFamilies.All(maxLvByFam.ContainsKey))
                    {
                        continue;
                    }
                    var comboLv = Math.Clamp(rule.RequiredComponentFamilies.Min(f => maxLvByFam[f]), 1, 15);
                    var comboId = ResolveTraitId(rule.ResultFamily, comboLv);
                    if (comboId > 0
                        && !mergedIndex.ContainsKey(comboId)
                        && skillLookup.ById.TryGetValue(comboId, out var cm)
                        && IsTraitCompatibleForRecipe(cm, recipeCateg))
                    {
                        AddCandidate(comboId, 1.0, 1);
                    }
                }
            }
        }
        else
        {
            foreach (var grp in matCompat.GroupBy(x => x.Meta.Id))
            {
                var trtId = grp.Key;
                var firstMeta = grp.First().Meta;
                var count = grp.Count();
                var needCount = firstMeta.SkillLv >= g.AlchemyRankUp3MatMinLv ? 3 : 2;
                var nextId = (g.AlchemyEnableTraitRankUp && firstMeta.SkillLv < 15 && count >= needCount)
                    ? ResolveTraitId(trtId / 100, firstMeta.SkillLv + 1)
                    : 0;
                if (nextId > 0
                    && skillLookup.ById.TryGetValue(nextId, out var nextMeta)
                    && IsTraitCompatibleForRecipe(nextMeta, recipeCateg))
                {
                    AddCandidate(trtId, count * (2.0 / 3.0), 0);
                    AddCandidate(nextId, count * (1.0 / 3.0), 1);
                }
                else
                {
                    AddCandidate(trtId, count, 0);
                }
            }

            if (g.AlchemyEnableTraitCombo && matCompat.Count >= 2)
            {
                var maxLvByFam = new Dictionary<int, int>();
                foreach (var (_, mMeta) in matCompat)
                {
                    var fam = mMeta.Id / 100;
                    maxLvByFam[fam] = Math.Max(maxLvByFam.GetValueOrDefault(fam, 0), mMeta.SkillLv);
                }

                foreach (var rule in skillLookup.ComboRules)
                {
                    if (!rule.RequiredComponentFamilies.All(maxLvByFam.ContainsKey)) continue;
                    var comboLv = Math.Clamp(rule.RequiredComponentFamilies.Min(f => maxLvByFam[f]), 1, 15);
                    var comboId = ResolveTraitId(rule.ResultFamily, comboLv);
                    if (comboId > 0
                        && !mergedIndex.ContainsKey(comboId)
                        && skillLookup.ById.TryGetValue(comboId, out var cm)
                        && IsTraitCompatibleForRecipe(cm, recipeCateg))
                    {
                        AddCandidate(comboId, 1.0, 1);
                    }
                }
            }
        }

        CandidateSkillData[]? trc = null;
        (int TraitId, double Weight)[] weightedTraits = [];
        if (mergedEntries.Count > 0)
        {
            var totalW = mergedEntries.Sum(e => e.Weight);
            var isGuaranteed = mergedEntries.Count == 1;
            trc = mergedEntries
                .Select(e => new CandidateSkillData
                {
                    DF = e.TraitId,
                    LW = isGuaranteed ? 1 : 0,
                    EV = e.Ev,
                    LWP = Math.Round(e.Weight / totalW, 3).ToString("0.###", CultureInfo.InvariantCulture)
                })
                .ToArray();
            weightedTraits = mergedEntries.Select(e => (e.TraitId, e.Weight)).ToArray();
        }

        var equ = new ItemParamData();
        if (IsEquipCategory(recipeCateg) && master is not null)
        {
            var qtyScale = 0.5 + Math.Clamp(expectedQty, 1, 120) / 100.0;
            int Stat(string k) => master.EquCurves.TryGetValue(k, out var c)
                ? (int)Math.Floor(c.Eval(1) * qtyScale)
                : 0;
            equ = new ItemParamData
            {
                SATK = Stat("SATK"),
                SDEF = Stat("SDEF"),
                MATK = Stat("MATK"),
                MDEF = Stat("MDEF"),
                SPD = Stat("SPD"),
                SDA = Stat("SDA"),
                LDA = Stat("LDA"),
                QTH = Stat("QTH"),
                DDG = Stat("DDG"),
                SADD = Stat("SADD"),
                RST_SLP = Stat("RST_SLP"),
                RST_PSN = Stat("RST_PSN"),
                RST_BRN = Stat("RST_BRN"),
                RST_FRZ = Stat("RST_FRZ"),
                RST_CUS = Stat("RST_CUS"),
                RST_DRK = Stat("RST_DRK"),
                RST_PRZ = Stat("RST_PRZ"),
                RST_SLN = Stat("RST_SLN"),
                RST_SLW = Stat("RST_SLW"),
                RST_STN = Stat("RST_STN"),
                EB = Stat("EB"),
                ELM = new ElementPowerData
                {
                    FIRE = master.Fire,
                    WATER = master.Water,
                    WIND = master.Wind,
                    EARTH = master.Earth,
                    LIGHT = master.Light,
                    DARK = master.Dark
                }
            };
        }

        var etherCost = g.AlchemyUseMasterEtherCost && master is not null ? Math.Max(0, master.AltCst) : 0;
        var spoonCost = 0;
        if (freeItem is { TRT: > 0 } && skillLookup.ById.TryGetValue(freeItem.TRT, out var fsk))
        {
            spoonCost = Math.Max(1, Math.Max(1, fsk.SkillLv) * Math.Max(1, fsk.Rarity) * Math.Max(1, g.AlchemySpoonMultiplier));
        }

        return new AlchemyEvaluation(
            expectedQty, trc, weightedTraits, equ, matItems, freeItem, etherCost, spoonCost, master, recipeCateg);
    }

    private static int PickWeightedTrait((int TraitId, double Weight)[] pool)
    {
        if (pool.Length == 0) return 0;
        if (pool.Length == 1) return pool[0].TraitId;
        var totalWeight = pool.Sum(p => Math.Max(0.0, p.Weight));
        if (totalWeight <= 0.0) return pool[0].TraitId;
        var roll = Random.Shared.NextDouble() * totalWeight;
        var acc = 0.0;
        foreach (var (traitId, weight) in pool)
        {
            acc += Math.Max(0.0, weight);
            if (roll <= acc) return traitId;
        }
        return pool[^1].TraitId;
    }

    public AlchemyConfirmData ConfirmAlchemy(PlayerAccount acc, AlchemyConfirmRequest? req)
    {
        var recipeDf = req?.DF > 0 ? req.DF : 10490001;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var matIds = req?.MAT?.Select(m => m.ID).ToArray() ?? [];
            var eval = EvaluateAlchemyLocked(s, recipeDf, matIds, req?.FREE ?? 0, Config);
            return new AlchemyConfirmData
            {
                GET = new AlchemyConfirmItemData
                {
                    ID = 0,
                    DF = recipeDf,
                    QTY = eval.ExpectedQty,
                    TRC = eval.Trc,
                    EQU = eval.Equ
                }
            };
        }
    }

    public (int Err, List<PopupInfoData>? Pop, AlchemyAlterData Data, AlchemyUserInfoData Alc, InventoryListData InvAdd, InventoryListData FullInv, QuestSummaryData? QuestDelta, WealthListData Wealth)
        ExecuteAlchemy(PlayerAccount acc, AlchemyAlterRequest? req)
    {
        var recipeDf = req?.DF > 0 ? req.DF : 10490001;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var snap = Config;
            var g = snap.Global;
            var isTutorial = req?.TUTO is { DF: > 0 };

            var itemById = BuildItemLookupLocked(s);
            if ((req?.MAT is { Length: > 0 } && req.MAT.Any(m => m.ID > 0 && itemById.TryGetValue(m.ID, out var it) && (it.HLD != 0 || it.EC != 0)))
                || (req?.FREE > 0 && itemById.TryGetValue(req.FREE, out var fit) && (fit.HLD != 0 || fit.EC != 0)))
            {
                return (
                    1,
                    MakeEnhanceErrorPop(L("SRV_TTL_ALCHEMY_ERR", "調合エラー"), L("SRV_MSG_MAT_LOCKED", "保護中または装備中のアイテムは材料にできません。")),
                    new AlchemyAlterData(),
                    s.Alchemy,
                    MakeInvAdd(),
                    s.Inventory,
                    null,
                    s.Wealth);
            }

            var matIds = req?.MAT?.Select(m => m.ID).ToArray() ?? [];
            var eval = EvaluateAlchemyLocked(s, recipeDf, matIds, req?.FREE ?? 0, snap);
            if (!isTutorial)
            {
                if (eval.EtherCost > 0 && GetWealthAmountLocked(s, (int)AoWealthType.Ether) < eval.EtherCost)
                {
                    return (
                        1,
                        MakeEnhanceErrorPop(L("SRV_TTL_ALCHEMY_ERR", "調合エラー"), L("SRV_MSG_NO_ETHER", "エーテルが不足しています。")),
                        new AlchemyAlterData(),
                        s.Alchemy,
                        MakeInvAdd(),
                        s.Inventory,
                        null,
                        s.Wealth);
                }
                if (eval.SpoonCost > 0 && GetWealthAmountLocked(s, (int)AoWealthType.FairySpoon) < eval.SpoonCost)
                {
                    return (
                        1,
                        MakeEnhanceErrorPop(L("SRV_TTL_ALCHEMY_ERR", "調合エラー"), L("SRV_MSG_NO_SPOON", "妖精スプーンが不足しています。")),
                        new AlchemyAlterData(),
                        s.Alchemy,
                        MakeInvAdd(),
                        s.Inventory,
                        null,
                        s.Wealth);
                }
            }

            if (eval.EtherCost > 0 && (!isTutorial || GetWealthAmountLocked(s, (int)AoWealthType.Ether) >= eval.EtherCost))
            {
                TrySpendWealthLocked(s, (int)AoWealthType.Ether, eval.EtherCost);
            }
            if (eval.SpoonCost > 0 && (!isTutorial || GetWealthAmountLocked(s, (int)AoWealthType.FairySpoon) >= eval.SpoonCost))
            {
                TrySpendWealthLocked(s, (int)AoWealthType.FairySpoon, eval.SpoonCost);
            }

            var grt = !isTutorial && g.AlchemyGreatSuccessRate > 0 && Random.Shared.Next(100) < g.AlchemyGreatSuccessRate
                ? 1
                : 0;
            var finalQty = eval.ExpectedQty;
            if (grt == 1)
            {
                var grtBonus = finalQty <= 59
                    ? g.AlchemyGreatSuccessBonusLe59
                    : (finalQty <= 79 ? g.AlchemyGreatSuccessBonusLe79 : g.AlchemyGreatSuccessBonusGe80);
                finalQty += grtBonus;
            }
            finalQty = Math.Clamp(finalQty, 1, Math.Max(1, g.AlchemyMaxQuality));
            var finalTrt = PickWeightedTrait(eval.WeightedTraits);

            var consumeIds = eval.MatItems.Select(i => i.ID).ToHashSet();
            if (eval.FreeItem is not null) consumeIds.Add(eval.FreeItem.ID);
            if (consumeIds.Count > 0)
            {
                s.Inventory.CON?.RemoveAll(i => consumeIds.Contains(i.ID));
                s.Inventory.RCK?.RemoveAll(i => consumeIds.Contains(i.ID));
            }

            var categ = eval.RecipeCategory;
            var crafted = CreateInventoryItem(++s.NextItemId, recipeDf, categ, qty: finalQty, plc: 2, trt: finalTrt);
            s.Inventory.RCK ??= [];
            s.Inventory.RCK.Add(crafted);
            SyncInventoryCounts(s.Inventory, s);

            s.Stats.TotalAlchemyCount++;
            RecordDailyProgressLocked(s, AoDailyMissionMetricKind.AlchemyCraft, 1);
            if (categ == (int)AoItemCategory.AttackItem)
            {
                RecordDailyProgressLocked(s, AoDailyMissionMetricKind.CraftAttackItem, 1);
            }
            else if (categ == (int)AoItemCategory.FoodItem)
            {
                RecordDailyProgressLocked(s, AoDailyMissionMetricKind.CraftFoodItem, 1);
            }

            var alcExp = g.AlchemyUseMasterExp && eval.RecipeMaster is { AltExp: > 0 }
                ? eval.RecipeMaster.AltExp
                : g.AlchemyExpPerCraft;
            s.Alchemy.EXP += alcExp;
            while (s.Alchemy.EXP >= s.Alchemy.EXN)
            {
                s.Alchemy.EXP -= s.Alchemy.EXN;
                s.Alchemy.LV++;
                s.Alchemy.EXN = Math.Max(1, s.Alchemy.LV * g.AlchemyNextExpMultiplier);
            }

            var rcp = s.Recipes.FirstOrDefault(r => r.DF == recipeDf);
            if (rcp is not null)
            {
                rcp.NUM++;
                rcp.NEW = 0;
            }

            if (req?.TUTO is { DF: > 0 })
            {
                _db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
            }

            var invAdded = new List<InventoryInfoData> { crafted };
            var changedQuests = new List<QuestDetailData>();
            foreach (var q in s.Quests.ToList())
            {
                if (q.STT != (int)AoQuestState.Ordering) continue;
                var hit = false;
                foreach (var arr in new[] { q.GET, q.MIX })
                {
                    if (arr is null) continue;
                    foreach (var cond in arr)
                    {
                        if (cond.NOW >= cond.BDR) continue;
                        if (cond.DF != recipeDf && cond.DF != 0) continue;
                        cond.NOW = Math.Min(cond.BDR, cond.NOW + 1);
                        hit = true;
                    }
                }
                if (!hit) continue;
                if (MasterQuestCatalog.AreAllConditionsSatisfied(q))
                {
                    foreach (var d in CompleteQuestLocked(acc, s, q, invAdded, out _))
                    {
                        if (changedQuests.All(x => x.DF != d.DF)) changedQuests.Add(d);
                    }
                }
            }

            foreach (var reconciled in ReconcileQuestsAndDegreesLocked(s))
            {
                if (changedQuests.All(x => x.DF != reconciled.DF)) changedQuests.Add(reconciled);
            }

            UnlockRecipesForObtainedItemsLocked(s, invAdded.Select(i => i.DF));
            SyncAlchemyRecipesLocked(s);
            SaveLocked(acc.Id, s);
            return (
                0,
                null,
                new AlchemyAlterData { GRT = grt, RNK_PT = 0 },
                s.Alchemy,
                MakeInvAdd([.. invAdded]),
                s.Inventory,
                changedQuests.Count > 0 ? BuildLocalizedQuestSummary(changedQuests) : null,
                s.Wealth
            );
        }
    }

    #endregion

    #region Gacha

    private static GachaSellOptionRow[] ResolveGachaSellOptions(GachaBannerRow b)
    {
        if (b.SellOptions is { Length: > 0 })
        {
            return b.SellOptions;
        }
        return [new GachaSellOptionRow(b.SellId, b.SellGrpId, (int)b.PriceWealthDf, b.Price1, Math.Max(1, b.LotCount))];
    }

    private static GachaPriceInfoData[] BuildGachaPriceInfos(GachaBannerRow b, GachaSellOptionRow[] sells)
    {
        var list = new List<GachaPriceInfoData>();
        foreach (var grp in sells.GroupBy(s => s.WealthDf))
        {
            var cnt1 = grp.FirstOrDefault(s => s.LotCount == 1)?.WealthCnt ?? 0;
            var cnt10 = grp.FirstOrDefault(s => s.LotCount >= 10)?.WealthCnt ?? 0;
            var cntP = grp.Key == (int)b.PriceWealthDf ? b.PriceP : cnt1;
            list.Add(new GachaPriceInfoData { DF = grp.Key, CNT_1 = cnt1, CNT_10 = cnt10, CNT_P = cntP });
        }
        if (list.Count == 0)
        {
            list.Add(new GachaPriceInfoData { DF = (int)b.PriceWealthDf, CNT_1 = b.Price1, CNT_10 = b.Price10, CNT_P = b.PriceP });
        }
        return [.. list];
    }

    public GachaInfoListData GetGachaInfo(PlayerAccount? acc = null)
    {
        var enabled = Config.GachaBanners.Where(b => b.Enabled).ToList();
        List<GachaBannerRow> banners;
        if (acc is not null)
        {
            bool inTutorial;
            lock (_lock)
            {
                var s = GetOrLoadLocked(acc);
                inTutorial = !_db.GetCompletedTutorialDfs(acc.Id).Contains(44) && !s.ClearedQuestDfs.Contains(100001001);
            }
            banners = enabled.Where(b => inTutorial ? b.TutorialOnly : !b.TutorialOnly).ToList();
            if (banners.Count == 0) banners = enabled;
        }
        else
        {
            banners = enabled;
        }

        return new GachaInfoListData
        {
            CTG = banners
                .GroupBy(b => (b.CategoryNo, b.CategoryName))
                .OrderBy(grp => grp.Key.CategoryNo)
                .Select(grp => new GachaInfoData
                {
                    NO = grp.Key.CategoryNo,
                    NAME = L($"SRV_GACHA_{grp.First().GachaDf}_CAT", grp.Key.CategoryName),
                    LIST = grp.Select(b =>
                    {
                        var sells = ResolveGachaSellOptions(b);
                        return new GachaDataItem
                        {
                            DF = b.GachaDf,
                            CATEG = b.Categ,
                            ICON = b.Icon,
                            IMG = b.Img,
                            NAME = L($"SRV_GACHA_{b.GachaDf}_NAME", b.Name),
                            DESC = L($"SRV_GACHA_{b.GachaDf}_DESC", b.Desc),
                            BNR = new ShopBannerData { IMG = b.BannerImg, URL = string.Empty, ATTRS = [] },
                            BNR_L = new ShopBannerData { IMG = b.BannerImg, URL = string.Empty, ATTRS = [] },
                            MRK = new GachaEventInfoData { SALE = 0, EVE = 0 },
                            PRD = new GachaProductionInfoData { STA = string.Empty, END = string.Empty },
                            LMT = new GachaLimitInfoData(),
                            PRC = BuildGachaPriceInfos(b, sells),
                            SELL = sells.Select(opt => new GachaSellInfoData
                            {
                                SELLID = opt.SellId,
                                SELLGRPID = opt.SellGrpId,
                                WTHDF = opt.WealthDf,
                                PAYONLY = 0,
                                WTHCNT = opt.WealthCnt,
                                LOTCNT = opt.LotCount
                            }).ToList(),
                            DISPORDER = b.DispOrder
                        };
                    }).ToArray()
                }).ToList()
        };
    }

    public ShopGachaShowData GetGachaShow(int gachaDf = 10000)
    {
        var bannerPool = Config.GachaPools.Where(p => p.GachaDf == gachaDf).ToList();
        if (bannerPool.Count == 0) bannerPool = [.. Config.GachaPools];

        var pickups = bannerPool.Where(p => p.IsPickup).ToList();
        if (pickups.Count == 0 && bannerPool.Count > 0)
        {
            pickups = bannerPool.Take(3).ToList();
        }
        return new ShopGachaShowData
        {
            PKU = new GachaShowPickupInfoData
            {
                CRD = [],
                CHR = pickups
                    .Where(p => p.EntryKind == AoGachaEntryKind.Chara)
                    .Select(p => new GachaShowCharaData { DF = p.ItemDf })
                    .ToList(),
                ITM = pickups
                    .Where(p => p.EntryKind == AoGachaEntryKind.Item)
                    .Select(p => new GachaShowItemData
                    {
                        DF = p.ItemDf,
                        QTY = p.Qty,
                        TRT = p.TraitId > 0 ? [p.TraitId] : [],
                        LV = p.Lv
                    })
                    .ToList()
            },
            BENEINFO = []
        };
    }

    private (bool IsNew, int ExcWealthDf) RecruitPlayableCharaLocked(PlayerGameState s, int charaDf, int initGrade)
    {
        var lookup = GetCharaMasterLookup();
        lookup.CharasByDf.TryGetValue(charaDf, out var master);
        var excWealthDf = master is { ExcWealthDf: > 0 } ? master.ExcWealthDf : (int)AoWealthType.LimitCandyFragment;

        s.Party.MMB ??= [];
        if (s.Party.MMB.Any(m => m.DF == charaDf))
        {
            return (false, excWealthDf);
        }

        var snap = Config;
        var g = snap.Global;
        if (snap.CompanionJoins.ContainsKey(charaDf))
        {
            var joined = StarterStateBuilder.CreateCompanionJoinData(charaDf, () => ++s.NextItemId, snap);
            if (joined is not null)
            {
                joined.Value.Member.ROLE = new MemberRoleData { ROLETYPE = 0, FID = 0, ROLETM = string.Empty };
                s.Party.MMB.Add(joined.Value.Member);
                EnsureBlazeArtsInitializedLocked(joined.Value.Member);
                s.Inventory.EQU ??= [];
                s.Inventory.EQU.AddRange(joined.Value.Equips);
                SyncEquipOwnershipLocked(s);
                SyncInventoryCounts(s.Inventory, s);
                return (true, excWealthDf);
            }
        }

        var gender = master is { Gender: > 0 } ? master.Gender : 2;
        var name = !string.IsNullOrEmpty(master?.Name) ? master.Name : LF("SRV_CHARA_FMT", "キャラ{0}", charaDf);
        var desc = master?.Desc ?? string.Empty;
        var grade = Math.Clamp(initGrade > 0 ? initGrade : g.DefaultHeroGrade, 2, 7);
        var expLv = StarterStateBuilder.BuildExpTable(100, snap);
        var itemMasters = GetItemMasterLookup().ByDf;

        var weaponDf = g.DefaultHeroWeaponDf;
        if (master?.WeaponGens is { Length: > 0 } wgens && !wgens.Contains(0))
        {
            var matched = itemMasters.Values
                .Where(it => it.Categ == (int)AoItemCategory.WeaponRight && wgens.Contains(it.Gen))
                .OrderBy(it => it.Df)
                .FirstOrDefault();
            if (matched is not null) weaponDf = matched.Df;
        }

        var equList = new List<InventoryInfoData>();
        var wrItem = CreateInventoryItem(++s.NextItemId, weaponDf, (int)AoItemCategory.WeaponRight, qty: 20, plc: (int)AoInventoryPlace.Equipped, ec: charaDf);
        equList.Add(wrItem);
        var bdItem = CreateInventoryItem(++s.NextItemId, g.DefaultHeroBodyDf, (int)AoItemCategory.Body, qty: 20, plc: (int)AoInventoryPlace.Equipped, ec: charaDf);
        equList.Add(bdItem);

        var member = new PartyMemberData
        {
            DF = charaDf,
            GEN = gender,
            NA = name,
            ICON = "./chara.png",
            DESC = desc,
            CTG = 2,
            LV = 1,
            EXP = 0,
            EQU = new EquipDataModel { HD = 0, WR = wrItem.ID, WL = 0, BD = bdItem.ID, AC = [], HD_V = 0, SD_V = 0 },
            FAV = [],
            MK = new AppearanceInfoData { NAME = name, GEN = gender, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 },
            GRD = grade,
            FDM = 0,
            LVCAP = g.DefaultHeroLvCap,
            CD_EQU = new EquipDataModel { AC = [] },
            CD_V = new int[9],
            EXP_LV = expLv,
            ROLE = new MemberRoleData { ROLETYPE = 0, FID = 0, ROLETM = string.Empty },
            BAL = []
        };

        s.Party.MMB.Add(member);
        EnsureBlazeArtsInitializedLocked(member);
        s.Inventory.EQU ??= [];
        s.Inventory.EQU.AddRange(equList);
        SyncEquipOwnershipLocked(s);
        SyncInventoryCounts(s.Inventory, s);
        return (true, excWealthDf);
    }

    private List<GachaLotGetItemData> BuildDisassemblePreviewMats(int itemDf, int equipTraitId = 0)
    {
        if (!GetItemMasterLookup().ByDf.TryGetValue(itemDf, out var master) || master.RecipeMaterials.Length == 0)
        {
            return [];
        }

        var list = new List<GachaLotGetItemData>();
        foreach (var m in master.RecipeMaterials)
        {
            if (m.Df <= 0) continue;
            var need = Math.Max(1, m.NeedCount);
            for (var i = 0; i < need; i++)
            {
                list.Add(new GachaLotGetItemData { DF = m.Df, TRT = list.Count == 0 ? equipTraitId : 0 });
            }
        }
        return list;
    }

    public (int Err, List<PopupInfoData>? Pop, ShopGachaLotData Lot, InventoryListData? InvAdd, WealthListData Wealth, InventoryListData FullInv, PartyInfoData? Party, AlchemyUserInfoData? Alc, QuestSummaryData? QuestDelta)
        ExecuteGachaLot(PlayerAccount acc, int gachaDf = 10000, int sellId = 0, int fallbackCount = 1)
    {
        var snap = Config;
        var resolvedDf = gachaDf > 0 ? gachaDf : 10000;
        var banner = snap.GachaBanners.FirstOrDefault(b => b.Enabled && b.GachaDf == resolvedDf)
            ?? snap.GachaBanners.FirstOrDefault(b => b.GachaDf == resolvedDf)
            ?? snap.GachaBanners.FirstOrDefault();

        var effectiveDf = banner?.GachaDf ?? resolvedDf;
        var sells = banner is not null ? ResolveGachaSellOptions(banner) : [];
        var sellOpt = (sellId > 0 ? sells.FirstOrDefault(o => o.SellId == sellId) : null)
            ?? (fallbackCount >= 10 ? sells.FirstOrDefault(o => o.LotCount >= 10) : null)
            ?? sells.FirstOrDefault()
            ?? new GachaSellOptionRow(1, 1, (int)(banner?.PriceWealthDf ?? AoWealthType.Cole), fallbackCount >= 10 ? (banner?.Price10 ?? 0) : (banner?.Price1 ?? 0), Math.Clamp(fallbackCount, 1, 10));

        var pool = snap.GachaPools.Where(p => p.GachaDf == effectiveDf || p.GachaDf == 0).ToList();
        if (pool.Count == 0)
        {
            pool = [new GachaPoolRow(10000, snap.Global.DefaultHeroWeaponDf, 100, 60, 90358, 2, 1, 0, true, AoGachaEntryKind.Item)];
        }
        var guaranteedMinGrade = banner?.GuaranteedMinGrade ?? 4;
        var guaranteedPool = pool.Where(p => p.EntryKind == AoGachaEntryKind.Chara || p.Grade >= guaranteedMinGrade).ToList();
        var weightedPool = pool.Select((p, idx) => (idx, p.Weight)).ToArray();
        var weightedGuaranteed = guaranteedPool.Select((p, idx) => (idx, p.Weight)).ToArray();

        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (sellOpt.WealthCnt > 0 && GetWealthAmountLocked(s, sellOpt.WealthDf) < sellOpt.WealthCnt)
            {
                return (
                    1,
                    MakeEnhanceErrorPop(L("SRV_TTL_GACHA_ERR", "ガチャエラー"), L("SRV_MSG_GACHA_NO_CUR", "通貨またはチケットが不足しています。")),
                    new ShopGachaLotData(),
                    null,
                    s.Wealth,
                    s.Inventory,
                    null,
                    null,
                    null);
            }

            if (sellOpt.WealthCnt > 0)
            {
                TrySpendWealthLocked(s, sellOpt.WealthDf, sellOpt.WealthCnt);
            }

            var n = Math.Clamp(sellOpt.LotCount, 1, 10);
            var lots = new List<GachaLotResultData>(n);
            var added = new List<InventoryInfoData>();
            var partyChanged = false;
            var gotHighTier = false;
            var candyCnt = Math.Max(1, snap.Global.GachaDuplicateCandyCount);

            for (var i = 1; i <= n; i++)
            {
                GachaPoolRow entry;
                if (n >= 10 && i == n && !gotHighTier && guaranteedPool.Count > 0)
                {
                    entry = guaranteedPool[PickWeightedId(weightedGuaranteed, fallback: 0)];
                }
                else
                {
                    entry = pool[PickWeightedId(weightedPool, fallback: 0)];
                }

                if (entry.EntryKind == AoGachaEntryKind.Chara || entry.Grade >= guaranteedMinGrade)
                {
                    gotHighTier = true;
                }

                if (entry.EntryKind == AoGachaEntryKind.Chara)
                {
                    var (isNew, excWealthDf) = RecruitPlayableCharaLocked(s, entry.ItemDf, entry.Grade);
                    if (isNew)
                    {
                        partyChanged = true;
                        lots.Add(new GachaLotResultData
                        {
                            NO = i,
                            DF = entry.ItemDf,
                            NEW = 1,
                            GRD = entry.Grade,
                            WTH = 0,
                            ID = 0,
                            QTY = 0,
                            TRT = 0,
                            LV = 1,
                            MAT = []
                        });
                    }
                    else
                    {
                        AddWealthLocked(s, excWealthDf, candyCnt);
                        lots.Add(new GachaLotResultData
                        {
                            NO = i,
                            DF = entry.ItemDf,
                            NEW = 0,
                            GRD = entry.Grade,
                            WTH = candyCnt, // Client GachaDirMultiItem__Init prints "×{WTH}"
                            ID = 0,
                            QTY = 0,
                            TRT = 0,
                            LV = 1,
                            MAT = []
                        });
                    }
                }
                else
                {
                    var isNewItem = !s.ObtainedItemDfs.Contains(entry.ItemDf);
                    var item = CreateInventoryItem(
                        ++s.NextItemId,
                        entry.ItemDf,
                        GetItemCategory(entry.ItemDf),
                        qty: entry.Qty,
                        plc: (int)AoInventoryPlace.Rucksack,
                        qtExp: entry.QtExp,
                        trt: entry.TraitId);
                    s.Inventory.RCK ??= [];
                    s.Inventory.RCK.Add(item);
                    added.Add(item);
                    lots.Add(new GachaLotResultData
                    {
                        NO = i,
                        DF = entry.ItemDf,
                        NEW = isNewItem ? 1 : 0,
                        GRD = entry.Grade,
                        WTH = 0,
                        ID = item.ID,
                        QTY = entry.Qty,
                        TRT = entry.TraitId,
                        LV = entry.Lv,
                        MAT = BuildDisassemblePreviewMats(entry.ItemDf, entry.TraitId)
                    });
                }
            }

            var alcUnlocked = added.Count > 0 && UnlockRecipesForObtainedItemsLocked(s, added.Select(x => x.DF));
            if (added.Count > 0 && snap.Global.UnlockGachaEquipRecipeOnKeep)
            {
                alcUnlocked |= UnlockCraftableEquipRecipesLocked(s, added.Select(x => x.DF));
            }
            List<QuestDetailData> questChanges = [];
            if (partyChanged)
            {
                questChanges = ReconcileQuestsAndDegreesLocked(s);
            }
            RecordDailyProgressLocked(s, AoDailyMissionMetricKind.GachaDraw, Math.Max(1, lots.Count));
            SyncInventoryCounts(s.Inventory, s);
            SaveLocked(acc.Id, s);

            var data = new ShopGachaLotData
            {
                PRC = [new GachaLotPriceInfoData { DF = sellOpt.WealthDf, CNT = sellOpt.WealthCnt }],
                LOT = lots,
                BEN = []
            };
            return (
                0,
                null,
                data,
                added.Count > 0 ? MakeInvAdd([.. added]) : MakeInvAdd(),
                s.Wealth,
                s.Inventory,
                partyChanged ? BuildLocalizedParty(s.Party) : null,
                alcUnlocked ? s.Alchemy : null,
                questChanges.Count > 0 ? BuildLocalizedQuestSummary(questChanges) : null);
        }
    }

    public (ShopGachaDisassembleData[] Results, InventoryListData? InvAdd, InventoryListData FullInv, WealthListData Wealth, AlchemyUserInfoData? Alc)
        ExecuteGachaDisassemble(PlayerAccount acc, GachaDisassembleRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var itemMasters = GetItemMasterLookup().ByDf;
            var results = new List<ShopGachaDisassembleData>();
            var added = new List<InventoryInfoData>();
            var disassembledEquipDfs = new List<int>();
            var totalEther = 0;

            foreach (var lot in req?.LOT ?? [])
            {
                if (lot.ID <= 0) continue;
                var target = s.Inventory.RCK?.FirstOrDefault(x => x.ID == lot.ID)
                    ?? s.Inventory.CON?.FirstOrDefault(x => x.ID == lot.ID);
                if (target is null || target.EC != 0 || target.HLD != 0) continue;

                s.Inventory.RCK?.RemoveAll(x => x.ID == target.ID);
                s.Inventory.CON?.RemoveAll(x => x.ID == target.ID);
                disassembledEquipDfs.Add(target.DF);

                itemMasters.TryGetValue(target.DF, out var master);
                totalEther += master is { RstMn: > 0 } ? master.RstMn : 10;

                var inheritQty = Math.Clamp(target.QTY, 1, Math.Max(100, target.QTYLM));
                var createdItems = new List<GachaDisassembleItemData>();
                var mats = BuildDisassemblePreviewMats(target.DF, target.TRT);
                foreach (var m in mats)
                {
                    var matItem = CreateInventoryItem(
                        ++s.NextItemId,
                        m.DF,
                        GetItemCategory(m.DF),
                        qty: inheritQty,
                        plc: (int)AoInventoryPlace.Rucksack,
                        qtExp: -1,
                        trt: m.TRT);
                    s.Inventory.RCK ??= [];
                    s.Inventory.RCK.Add(matItem);
                    added.Add(matItem);
                    createdItems.Add(new GachaDisassembleItemData { ID = matItem.ID });
                }

                results.Add(new ShopGachaDisassembleData { NO = lot.NO, GET = createdItems });
            }

            if (totalEther > 0)
            {
                AddWealthLocked(s, (int)AoWealthType.Ether, totalEther);
            }
            var alcUnlocked = false;
            if (added.Count > 0)
            {
                alcUnlocked |= UnlockRecipesForObtainedItemsLocked(s, added.Select(x => x.DF));
            }
            if (disassembledEquipDfs.Count > 0 && Config.Global.UnlockGachaEquipRecipeOnKeep)
            {
                alcUnlocked |= UnlockCraftableEquipRecipesLocked(s, disassembledEquipDfs);
            }
            SyncInventoryCounts(s.Inventory, s);
            SaveLocked(acc.Id, s);
            return ([.. results], MakeInvAdd([.. added]), s.Inventory, s.Wealth, alcUnlocked ? s.Alchemy : null);
        }
    }

    #endregion

    private static int GetShopLimitUsedLocked(PlayerGameState s, ShopCatalogRow e, DateTime jstNow)
    {
        if (e.LimitKind == AoShopLimitKind.None || e.LimitNum <= 0) return 0;
        if (!s.ShopPurchases.TryGetValue(e.ShopDf, out var ctr)) return 0;
        return e.LimitKind switch
        {
            AoShopLimitKind.Once => ctr.TotalUsed,
            AoShopLimitKind.Daily => ctr.DailyKey == jstNow.ToString("yyyy-MM-dd") ? ctr.DailyUsed : 0,
            AoShopLimitKind.Monthly => ctr.MonthlyKey == jstNow.ToString("yyyy-MM") ? ctr.MonthlyUsed : 0,
            _ => 0
        };
    }

    private static void RecordShopPurchaseLocked(PlayerGameState s, ShopCatalogRow e, DateTime jstNow)
    {
        if (!s.ShopPurchases.TryGetValue(e.ShopDf, out var ctr))
        {
            ctr = new ShopPurchaseCounter();
            s.ShopPurchases[e.ShopDf] = ctr;
        }
        var dayKey = jstNow.ToString("yyyy-MM-dd");
        var monthKey = jstNow.ToString("yyyy-MM");
        ctr.TotalUsed++;
        if (ctr.DailyKey != dayKey)
        {
            ctr.DailyKey = dayKey;
            ctr.DailyUsed = 1;
        }
        else
        {
            ctr.DailyUsed++;
        }
        if (ctr.MonthlyKey != monthKey)
        {
            ctr.MonthlyKey = monthKey;
            ctr.MonthlyUsed = 1;
        }
        else
        {
            ctr.MonthlyUsed++;
        }
    }

    private ShopComItemInfoData ToShopItemData(ShopCatalogRow e, int used = 0)
    {
        var icon = e.Icon > 0 ? e.Icon : (e.RewardKind == AoShopRewardKind.Wealth ? e.RewardWealthDf : e.ItemDf);
        var lmt = new ShopLimitInfoData { NUM = e.LimitNum, USD = used };
        return new()
        {
            DF = e.ShopDf,
            CATEG = e.CategNo,
            ICON = icon,
            IMG = string.Empty,
            NAME = L($"SRV_SHOP_ITEM_{e.ShopDf}_NAME", e.Name),
            KANA = _loc.IsEnglish ? L($"SRV_SHOP_ITEM_{e.ShopDf}_NAME", e.Name) : e.Kana,
            DESC = L($"SRV_SHOP_ITEM_{e.ShopDf}_DESC", e.Desc),
            BNR = new ShopBannerData { ATTRS = [] },
            BNR_L = new ShopBannerData { ATTRS = [] },
            MRK = new ShopEventInfoData(),
            PRD = new ShopProductionInfoData(),
            LMT = lmt,
            PRC = [new ShopPriceInfoData { DF = (int)e.PriceWealthDf, CNT = e.PriceAmount }],
            SELL =
            [
                new ShopSellInfoData
                {
                    SELLID = e.ShopDf,
                    SELLGRPID = e.ShopDf,
                    WTHDF = (int)e.PriceWealthDf,
                    PAYONLY = 0,
                    WTHCNT = e.PriceAmount,
                    LMT = [new ShopLimitTypeInfoData { TYPE = (int)e.LimitKind, INFO = lmt }]
                }
            ]
        };
    }

    private static ShopComDetailData ToShopDetailData(ShopCatalogRow e) => new()
    {
        ITM = e.ItemDf > 0
            ? [new ShopComDetailItemData { DF = e.ItemDf, CNT = Math.Max(1, e.Count), QTY = e.Qty, TRT = 0, LV = 1 }]
            : [],
        WTH = e.RewardWealthDf > 0 && e.RewardWealthCnt > 0
            ? [new PresentWealthInfoData { DF = e.RewardWealthDf, CNT = e.RewardWealthCnt }]
            : []
    };

    private bool IsShopEntryAvailable(ShopCatalogRow x) =>
        x.Enabled && (x.RequiredEventId <= 0 || IsEventActiveNow(x.RequiredEventId));

    public ShopComInfoListData GetShopComInfo(PlayerAccount? acc = null)
    {
        var snap = Config;
        var jstNow = DateTime.UtcNow.AddHours(9);
        var enabled = snap.ShopCatalog.Where(IsShopEntryAvailable).ToList();

        if (acc is not null)
        {
            lock (_lock)
            {
                var s = GetOrLoadLocked(acc);
                return new()
                {
                    CTG = snap.ShopCategories.Select(c => new ShopComInfoData
                    {
                        NO = c.No,
                        NAME = L($"SRV_SHOP_TAB_{c.No}", c.Name),
                        LIST = enabled.Where(x => x.CategNo == c.No)
                            .Select(x => ToShopItemData(x, GetShopLimitUsedLocked(s, x, jstNow)))
                            .ToArray()
                    }).ToList()
                };
            }
        }

        return new()
        {
            CTG = snap.ShopCategories.Select(c => new ShopComInfoData
            {
                NO = c.No,
                NAME = L($"SRV_SHOP_TAB_{c.No}", c.Name),
                LIST = enabled.Where(x => x.CategNo == c.No).Select(x => ToShopItemData(x, 0)).ToArray()
            }).ToList()
        };
    }

    public ShopComDetailData GetShopComDetail(int shopDf)
    {
        var catalog = Config.ShopCatalog.Where(x => x.Enabled).ToList();
        var entry = catalog.FirstOrDefault(x => x.ShopDf == shopDf) ?? catalog[0];
        return ToShopDetailData(entry);
    }

    public ShopComDetailInfoListData GetShopComSummary(List<int>? shopDfs)
    {
        var catalog = Config.ShopCatalog.Where(x => x.Enabled).ToList();
        var entries = shopDfs is { Count: > 0 }
            ? shopDfs.Select(df => catalog.FirstOrDefault(x => x.ShopDf == df)).Where(x => x is not null).Cast<ShopCatalogRow>()
            : catalog;
        return new ShopComDetailInfoListData
        {
            SDIL = entries.Select(e => new ShopComDetailInfoEntryData { DF = e.ShopDf, SCD = ToShopDetailData(e) }).ToList()
        };
    }

    public (int Err, List<PopupInfoData>? Pop, ShopBuyData Data, InventoryListData? InvAdd, InventoryListData FullInv, WealthListData Wealth, AlchemyUserInfoData? Alc)
        BuyShopComItem(PlayerAccount acc, int shopDf, int sellId)
    {
        var catalog = Config.ShopCatalog;
        var entry = catalog.FirstOrDefault(x => IsShopEntryAvailable(x) && x.ShopDf == shopDf)
            ?? catalog.FirstOrDefault(x => IsShopEntryAvailable(x) && x.ShopDf == sellId);
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (entry is null)
            {
                return (1, MakeEnhanceErrorPop(L("SRV_TTL_BUY_ERR", "購入エラー"), L("SRV_MSG_SHOP_NOT_FOUND", "対象の商品が見つかりません。")), new ShopBuyData(), null, s.Inventory, s.Wealth, null);
            }

            var jstNow = DateTime.UtcNow.AddHours(9);
            if (entry.LimitKind != AoShopLimitKind.None && entry.LimitNum > 0)
            {
                var used = GetShopLimitUsedLocked(s, entry, jstNow);
                if (used >= entry.LimitNum)
                {
                    return (1, MakeEnhanceErrorPop(L("SRV_TTL_BUY_ERR", "購入エラー"), L("SRV_MSG_SHOP_LIMIT", "購入上限に達しています。")), new ShopBuyData(), null, s.Inventory, s.Wealth, null);
                }
            }

            var priceWthDf = (int)entry.PriceWealthDf;
            if (entry.PriceAmount > 0 && GetWealthAmountLocked(s, priceWthDf) < entry.PriceAmount)
            {
                return (1, MakeEnhanceErrorPop(L("SRV_TTL_BUY_ERR", "購入エラー"), L("SRV_MSG_NO_COLE", "通貨が不足しています。")), new ShopBuyData(), null, s.Inventory, s.Wealth, null);
            }

            if (entry.PriceAmount > 0)
            {
                TrySpendWealthLocked(s, priceWthDf, entry.PriceAmount);
            }
            RecordShopPurchaseLocked(s, entry, jstNow);

            var added = new List<InventoryInfoData>();
            var getItems = new List<ShopBuyGetItemData>();
            if (entry.ItemDf > 0)
            {
                for (var i = 0; i < Math.Max(1, entry.Count); i++)
                {
                    var item = CreateInventoryItem(++s.NextItemId, entry.ItemDf, GetItemCategory(entry.ItemDf), qty: entry.Qty, plc: (int)AoInventoryPlace.Rucksack, qtExp: entry.QtExp);
                    s.Inventory.RCK ??= [];
                    s.Inventory.RCK.Add(item);
                    added.Add(item);
                    getItems.Add(new ShopBuyGetItemData { ID = item.ID, DF = item.DF, QTY = item.QTY, TRT = item.TRT, CNT = 1 });
                }
            }

            if (entry.RewardWealthDf > 0 && entry.RewardWealthCnt > 0)
            {
                AddWealthLocked(s, entry.RewardWealthDf, entry.RewardWealthCnt);
            }

            var alcUnlocked = added.Count > 0 && UnlockRecipesForObtainedItemsLocked(s, added.Select(i => i.DF));
            SyncInventoryCounts(s.Inventory, s);
            SaveLocked(acc.Id, s);
            return (0, null, new ShopBuyData { GET = [.. getItems] }, MakeInvAdd([.. added]), s.Inventory, s.Wealth, alcUnlocked ? s.Alchemy : null);
        }
    }
}
