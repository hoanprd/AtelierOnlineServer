using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class WorldRuleService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly DegreeService _degree;

    public WorldRuleService(PlayerStateStore store, IMasterDataRepository master, DegreeService degree)
    {
        _store = store;
        _master = master;
        _degree = degree;
    }

    internal bool IsOnlineOnlyBlockedLocked(MasterQuestEntry m, QuestChapterPolicyValues policy)
    {
        if (policy.AllowSoloOnlineBoss) return false;
        if (m.Challenge) return true;
        return _store.Config.QuestEnemySpawns.Any(sp => sp.QuestDf == m.Df && sp.OnlyOnlineInOg);
    }

    internal static bool EvaluateQuestUnlockLocked(PlayerGameState s, int questDf, AoDungeonUnlockMode mode)
    {
        if (questDf <= 0 || mode == AoDungeonUnlockMode.None) return true;
        if (s.ClearedQuestDfs.Contains(questDf)) return true;
        if (mode == AoDungeonUnlockMode.QuestOrderedOrCleared)
        {
            return s.Quests.Any(q => q.DF == questDf && (q.CLR == 1 || q.STT == (int)AoQuestState.Ordering));
        }
        return s.Quests.Any(q => q.DF == questDf && q.CLR == 1);
    }

    internal FieldEnemyZoneRow? FindMatchingEnemyZone(int areaId, int spotNo, int enemyDf)
    {
        var zones = _store.Config.FieldEnemyZones
            .Where(z => z.AreaId == areaId && !z.Disabled && spotNo >= z.SpotNoMin && spotNo <= z.SpotNoMax)
            .OrderBy(z => z.SpotNoMax - z.SpotNoMin)
            .ToList();

        return zones.FirstOrDefault(z => z.EnemyDf == enemyDf && z.Level > 0)
            ?? zones.FirstOrDefault(z => z.EnemyDf == enemyDf && z.ForceSolo)
            ?? zones.FirstOrDefault(z => z.EnemyDf == 0 && z.Level > 0)
            ?? zones.FirstOrDefault(z => z.EnemyDf == enemyDf)
            ?? zones.FirstOrDefault(z => z.EnemyDf == 0);
    }

    internal QuestEnemySpawnRow? ResolveQuestEnemySpawn(int areaId, int spotNo, int enemyDf, int dungeonId = 0) =>
        _store.Config.QuestEnemySpawns.FirstOrDefault(sp =>
            sp.AreaId == areaId && sp.DungeonId == dungeonId && spotNo > 0 && sp.SpotPosId == spotNo && enemyDf > 0 && sp.EnemyDf == enemyDf)
        ?? _store.Config.QuestEnemySpawns.FirstOrDefault(sp =>
            sp.AreaId == areaId && sp.DungeonId == dungeonId && spotNo >= 100_000_000 && sp.QuestDf == spotNo)
        ?? _store.Config.QuestEnemySpawns.FirstOrDefault(sp =>
            sp.AreaId == areaId && sp.DungeonId == dungeonId && enemyDf > 0 && sp.EnemyDf == enemyDf);

    internal int[] ResolveTimeMaskArray(int areaId, int spotNo, int enemyDf, string timeBitsStr)
    {
        var bits = new int[12];
        var hasRestrictive = false;
        if (!string.IsNullOrEmpty(timeBitsStr) && timeBitsStr.Length >= 12)
        {
            for (var i = 0; i < 12; i++)
            {
                bits[i] = timeBitsStr[i] == '1' ? 1 : 0;
                if (bits[i] == 0) hasRestrictive = true;
            }
            if (hasRestrictive && bits.Any(b => b == 1))
            {
                return bits;
            }
        }

        var zoneMask = _store.Config.FieldEnemyZones
            .Where(z => z.AreaId == areaId && !z.Disabled && z.EnemyDf == enemyDf
                && spotNo >= z.SpotNoMin && spotNo <= z.SpotNoMax && z.TimeMask12.Length >= 12)
            .OrderBy(z => z.SpotNoMax - z.SpotNoMin)
            .Select(z => z.TimeMask12)
            .FirstOrDefault();

        if (!string.IsNullOrEmpty(zoneMask))
        {
            var res = new int[12];
            for (var i = 0; i < 12; i++) res[i] = zoneMask[i] == '1' ? 1 : 0;
            return res;
        }
        return [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
    }

    internal static int[] ResolveWeatherMaskArray(string weatherBitsStr)
    {
        // Verified in exportAOJP.c SpotBase__GetWeatherArray:
        //   WEA_FIN -> res[0] (Sun), WEA_RAI -> res[1] (Rain), WEA_AFR -> res[2] (AfterRain), WEA_SNO -> res[3] (Snow).
        // SpawnList segs[4] order: [Sun(0), Rain(1), AfterRain(2), Snow(3), Wind(4)].
        // Returned array maps to [WEA_FIN, WEA_CLO, WEA_RAI, WEA_SNO, WEA_AFR].
        if (!string.IsNullOrEmpty(weatherBitsStr) && weatherBitsStr.Length >= 4)
        {
            var sun = weatherBitsStr[0] == '1' ? 1 : 0;
            var rain = weatherBitsStr[1] == '1' ? 1 : 0;
            var afr = weatherBitsStr[2] == '1' ? 1 : 0;
            var snow = weatherBitsStr[3] == '1' ? 1 : 0;
            if (sun == 1 || rain == 1 || afr == 1 || snow == 1)
            {
                return [sun, sun, rain, snow, afr];
            }
        }
        return [1, 1, 1, 1, 1];
    }

    public (bool Allowed, int Err, List<PopupInfoData>? Pop, string Reason) TryCheckAreaAccess(PlayerAccount acc, int areaId)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            return EvaluateAreaAccessLocked(s, areaId);
        }
    }

    internal (bool Allowed, int Err, List<PopupInfoData>? Pop, string Reason) EvaluateAreaAccessLocked(PlayerGameState s, int areaId)
    {
        if (areaId is 1 or 99) return (true, 0, null, "Allowed");
        if (!_store.Config.AreaUnlockRules.TryGetValue(areaId, out var rule))
        {
            return (
                false,
                1,
                [new PopupInfoData { TYPE = 1, CAP = _store.L("SRV_TTL_AREA", "エリア"), MSG = _store.L("SRV_MSG_AREA_LOCKED_SOON", "このエリアはまだ解放されていません（現在準備中）。"), BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                "Unlisted");
        }
        if (!rule.Enabled)
        {
            var cap = !string.IsNullOrWhiteSpace(rule.Name) ? _store.L($"SRV_AREA_{rule.AreaId}_NAME", rule.Name) : _store.L("SRV_TTL_AREA", "エリア");
            var msg = !string.IsNullOrWhiteSpace(rule.LockedMessage) ? _store.L($"SRV_AREA_{rule.AreaId}_LOCK", rule.LockedMessage) : _store.L("SRV_MSG_AREA_LOCKED", "このエリアはまだ解放されていません。");
            return (
                false,
                1,
                [new PopupInfoData { TYPE = 1, CAP = cap, MSG = msg, BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                "Disabled");
        }

        var alreadyInList = s.Areas.LIST?.Any(a => a.DF == areaId) ?? false;
        var unlocked = rule.UnlockMode switch
        {
            AoAreaUnlockMode.None => true,
            AoAreaUnlockMode.QuestCleared => alreadyInList || EvaluateQuestUnlockLocked(s, rule.UnlockQuestDf, AoDungeonUnlockMode.QuestCleared),
            AoAreaUnlockMode.QuestOrderedOrCleared => alreadyInList || EvaluateQuestUnlockLocked(s, rule.UnlockQuestDf, AoDungeonUnlockMode.QuestOrderedOrCleared),
            AoAreaUnlockMode.HardModeTitle => _store.GetHighestClearedMainChapterLocked(s) >= _store.Config.QuestChapterPolicy.HardModeUnlockChapter,
            _ => false
        };

        if (!unlocked)
        {
            var cap = !string.IsNullOrWhiteSpace(rule.Name) ? _store.L($"SRV_AREA_{rule.AreaId}_NAME", rule.Name) : _store.L("SRV_TTL_AREA", "エリア");
            var msg = !string.IsNullOrWhiteSpace(rule.LockedMessage) ? _store.L($"SRV_AREA_{rule.AreaId}_LOCK", rule.LockedMessage) : _store.L("SRV_MSG_AREA_COND", "条件を満たしていないため進入できません。");
            return (
                false,
                1,
                [new PopupInfoData { TYPE = 1, CAP = cap, MSG = msg, BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }] }],
                "Locked");
        }

        return (true, 0, null, "Allowed");
    }

    internal bool SyncUnlockedAreasLocked(PlayerGameState s)
    {
        var changed = false;
        var areas = (s.Areas.LIST ?? []).ToList();
        var disabledAreaIds = _store.Config.AreaUnlockRules.Values
            .Where(r => !r.Enabled && r.AreaId is not (1 or 99))
            .Select(r => r.AreaId)
            .ToHashSet();
        if (disabledAreaIds.Count > 0 && areas.RemoveAll(a => disabledAreaIds.Contains(a.DF)) > 0)
        {
            changed = true;
        }
        foreach (var rule in _store.Config.AreaUnlockRules.Values)
        {
            if (!rule.Enabled) continue;
            var questOk = rule.UnlockMode switch
            {
                AoAreaUnlockMode.QuestCleared => rule.UnlockQuestDf > 0 && s.ClearedQuestDfs.Contains(rule.UnlockQuestDf),
                AoAreaUnlockMode.QuestOrderedOrCleared => rule.UnlockQuestDf > 0 && EvaluateQuestUnlockLocked(s, rule.UnlockQuestDf, AoDungeonUnlockMode.QuestOrderedOrCleared),
                AoAreaUnlockMode.HardModeTitle => _store.GetHighestClearedMainChapterLocked(s) >= _store.Config.QuestChapterPolicy.HardModeUnlockChapter,
                _ => false
            };
            if (!questOk) continue;
            if (rule.UnlockQuestDf > 0 && s.ClearedQuestDfs.Contains(rule.UnlockQuestDf) && s.UnlockedFlags.GetValueOrDefault(rule.UnlockQuestDf, 0) <= 0)
            {
                s.UnlockedFlags[rule.UnlockQuestDf] = 1;
                changed = true;
            }
            if (!areas.Any(a => a.DF == rule.AreaId))
            {
                areas.Add(new UnlockAreaInfoData { DF = rule.AreaId });
                changed = true;
            }
        }
        if (changed) s.Areas.LIST = [.. areas];
        return changed;
    }

    internal int ResolveGatherTraitFamilyForItem(int areaLevel, int itemDf)
    {
        var itemRule = _store.Config.ItemTraitPools
            .Where(r => r.Scope == AoTraitScope.Gather
                && areaLevel >= r.AreaLvMin && areaLevel <= r.AreaLvMax
                && r.ItemDf == itemDf)
            .ToArray();

        if (itemRule.Length == 0)
        {
            itemRule = _store.Config.ItemTraitPools
                .Where(r => r.Scope == AoTraitScope.Gather
                    && areaLevel >= r.AreaLvMin && areaLevel <= r.AreaLvMax
                    && r.ItemDf == 0)
                .ToArray();
        }

        var baseFamily = itemRule.Length > 0
            ? PlayerStateStore.PickWeightedId(itemRule.Select(r => (r.TraitFamily, r.Weight)).ToArray(), fallback: 1001)
            : 1001;

        var extras = _store.Config.ItemTraitPools
            .Where(r => r.Scope == AoTraitScope.GatherExtra
                && areaLevel >= r.AreaLvMin && areaLevel <= r.AreaLvMax
                && (r.ItemDf == 0 || r.ItemDf == itemDf))
            .ToList();

        if (extras.Count == 0) return baseFamily;

        var combined = new List<(int Family, int Weight)> { (baseFamily, 60) };
        foreach (var ex in extras)
        {
            if (ex.TraitFamily != baseFamily) combined.Add((ex.TraitFamily, ex.Weight));
        }
        return PlayerStateStore.PickWeightedId([.. combined], fallback: baseFamily);
    }

    internal (int Qty, int Trt) RollByQualityRule(string ruleKey, int fallbackMin, int fallbackMax)
    {
        var tiers = _store.Config.DropQualityRules
            .Where(r => r.RuleKey.Equals(ruleKey, StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.TierOrder)
            .ToList();

        if (tiers.Count == 0)
        {
            return (Random.Shared.Next(fallbackMin, fallbackMax + 1), 0);
        }

        var pickedIdx = 0;
        if (tiers.Count > 1)
        {
            var total = tiers.Sum(t => Math.Max(1, t.Weight));
            var roll = Random.Shared.Next(total);
            var acc = 0;
            for (var i = 0; i < tiers.Count; i++)
            {
                acc += Math.Max(1, tiers[i].Weight);
                if (roll < acc) { pickedIdx = i; break; }
            }
        }

        var tier = tiers[pickedIdx];
        var minQ = Math.Clamp(tier.MinQty, 1, 100);
        var maxQ = Math.Clamp(Math.Max(minQ, tier.MaxQty), 1, 100);
        return (Random.Shared.Next(minQ, maxQ + 1), tier.TraitChance);
    }

    internal int RollTraitLevelFromRule(string ruleKey, int defaultChance, int fallbackLv = 1)
    {
        var rule = _store.Config.DropQualityRules.FirstOrDefault(r => r.RuleKey.Equals(ruleKey, StringComparison.OrdinalIgnoreCase));
        if (rule is null) return fallbackLv;
        var total = Math.Max(0, rule.Lv1Weight) + Math.Max(0, rule.Lv2Weight) + Math.Max(0, rule.Lv3Weight);
        if (total <= 0) return fallbackLv;
        var roll = Random.Shared.Next(total);
        if (roll < rule.Lv1Weight) return 1;
        if (roll < rule.Lv1Weight + rule.Lv2Weight) return 2;
        return 3;
    }
}
