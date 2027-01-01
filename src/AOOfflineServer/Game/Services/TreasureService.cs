using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class TreasureService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;
    private readonly RecipeService _recipe;
    private readonly DailyMissionService _dailyMission;
    private readonly EquipmentService _equipment;
    private readonly EventService _event;
    private readonly GrowService _grow;
    private readonly DegreeService _degree;

    public TreasureService(PlayerStateStore store, IMasterDataRepository master, RecipeService recipe, DailyMissionService dailyMission, EquipmentService equipment, EventService @event, GrowService grow, DegreeService degree)
    {
        _store = store;
        _master = master;
        _recipe = recipe;
        _dailyMission = dailyMission;
        _equipment = equipment;
        _event = @event;
        _grow = grow;
        _degree = degree;
    }

    private const int MaxHuntMembers = 5;

    private const int HuntBaseNormalBps = 7000;

    private const int HuntBaseGreatBps = 2000;

    private const int HuntBaseSuperBps = 1000;

    internal static List<FormationInfoData> NormalizeFormation(
        IEnumerable<FormationInfoData>? raw,
        HashSet<int>? ownedSet = null,
        HashSet<int>? busySet = null)
    {
        if (raw is null) return [];

        var seenDfs = new HashSet<int>();
        var takenSlots = new HashSet<int>();
        var placed = new List<FormationInfoData>(MaxHuntMembers);
        var overflow = new List<FormationInfoData>();

        foreach (var f in raw)
        {
            if (f is null || f.DF <= 0) continue;
            if (ownedSet is not null && !ownedSet.Contains(f.DF)) continue;
            if (busySet is not null && busySet.Contains(f.DF)) continue;
            if (!seenDfs.Add(f.DF)) continue;

            var ia = f.IA > 0 ? f.IA : 1;
            if (f.NO is >= 1 and <= MaxHuntMembers && takenSlots.Add(f.NO))
            {
                placed.Add(new FormationInfoData { NO = f.NO, DF = f.DF, IA = ia });
            }
            else
            {
                overflow.Add(new FormationInfoData { NO = f.NO, DF = f.DF, IA = ia });
            }
        }

        foreach (var f in overflow)
        {
            if (placed.Count >= MaxHuntMembers) break;
            var freeSlot = 0;
            for (var sNo = 1; sNo <= MaxHuntMembers; sNo++)
            {
                if (takenSlots.Add(sNo))
                {
                    freeSlot = sNo;
                    break;
                }
            }
            if (freeSlot <= 0) break;
            placed.Add(new FormationInfoData { NO = freeSlot, DF = f.DF, IA = f.IA });
        }

        placed.Sort((a, b) => a.NO.CompareTo(b.NO));
        return placed;
    }

    internal bool EnsureTreasureSlotsLocked(PlayerGameState s)
    {
        var maxSlots = Math.Max(1, _store.Config.Global.TreasureMaxSlots);
        s.TreasureSlots ??= [];
        var changed = false;

        if (s.TreasureSlots.Count > maxSlots)
        {
            s.TreasureSlots.RemoveAll(sl => sl.Fid < 1 || sl.Fid > maxSlots);
            changed = true;
        }

        var byFid = new Dictionary<int, TreasureSlotState>();
        foreach (var sl in s.TreasureSlots)
        {
            if (sl.Fid is >= 1 && sl.Fid <= maxSlots && !byFid.ContainsKey(sl.Fid))
            {
                sl.Members ??= [];
                byFid[sl.Fid] = sl;
            }
            else
            {
                changed = true;
            }
        }

        for (var fid = 1; fid <= maxSlots; fid++)
        {
            if (!byFid.ContainsKey(fid))
            {
                byFid[fid] = new TreasureSlotState { Fid = fid };
                changed = true;
            }
        }

        if (changed)
        {
            s.TreasureSlots = [.. byFid.OrderBy(kv => kv.Key).Select(kv => kv.Value)];
        }
        return changed;
    }

    internal static bool RefreshTreasureTimersLocked(PlayerGameState s, DateTime nowUtc)
    {
        var changed = false;
        foreach (var slot in s.TreasureSlots)
        {
            if (slot.Status == (int)AoHuntStatus.Running
                && slot.CompleteAtUtc.HasValue
                && slot.CompleteAtUtc.Value <= nowUtc)
            {
                slot.Status = (int)AoHuntStatus.Completed;
                changed = true;
            }
        }
        return changed;
    }

    internal static HashSet<int> GetIneligibleHuntMembersLocked(PlayerGameState s, int excludeFid)
    {
        var excluded = new HashSet<int> { 1 };
        foreach (var f in s.Party.FRM ?? [])
        {
            if (f is not null && f.DF > 0) excluded.Add(f.DF);
        }
        foreach (var sl in s.TreasureSlots ?? [])
        {
            if (sl.Fid == excludeFid || sl.Status == (int)AoHuntStatus.Idle) continue;
            foreach (var m in sl.Members ?? [])
            {
                if (m is not null && m.DF > 0) excluded.Add(m.DF);
            }
        }
        return excluded;
    }

    internal HashSet<int> GetBusyHuntMembersLocked(PlayerGameState s, int excludeFid) =>
        s.TreasureSlots
            .Where(sl => sl.Fid != excludeFid && sl.Status != (int)AoHuntStatus.Idle)
            .SelectMany(sl => sl.Members ?? [])
            .Select(m => m.DF)
            .ToHashSet();

    internal static List<PartyMemberData> ResolveMembersFromFormation(PlayerGameState s, IEnumerable<FormationInfoData>? frm)
    {
        var mmbs = s.Party.MMB ?? [];
        var list = new List<PartyMemberData>();
        if (frm is null) return list;

        foreach (var f in frm.OrderBy(x => x.NO))
        {
            var m = mmbs.FirstOrDefault(x => x.DF == f.DF);
            if (m is not null && list.All(x => x.DF != m.DF))
            {
                list.Add(m);
            }
        }
        return list;
    }

    internal bool EvaluateHuntCondition(
        PlayerGameState s,
        TreasureHuntConditionSpec cond,
        IReadOnlyList<PartyMemberData> members,
        Dictionary<long, InventoryInfoData> invById)
    {
        var v0 = cond.Vals.Length > 0 ? cond.Vals[0] : 0;
        var v1 = cond.Vals.Length > 1 ? cond.Vals[1] : 0;

        return cond.Type switch
        {
            AoHuntConditionType.TotalLv => members.Sum(m => m.LV) >= v0,
            AoHuntConditionType.CharaCnt => members.Count >= Math.Max(1, v0),
            AoHuntConditionType.TargetChara => members.Any(m => m.DF == v0 && (v1 <= 0 || m.LV >= v1)),
            AoHuntConditionType.MinLv => members.Count(m => m.LV >= v0) >= Math.Max(1, v1),
            AoHuntConditionType.EquipOrItem => v0 > 0 && (
                s.UnlockedFlags.GetValueOrDefault(v0, 0) > 0
                || s.ClearedQuestDfs.Contains(v0)
                || s.ObtainedItemDfs.Contains(v0)
                || members.Any(m => HasMemberEquippedOrInventoryItem(m, v0, invById))
                || (s.Inventory.RCK ?? []).Concat(s.Inventory.CON ?? []).Concat(s.Inventory.EQU ?? []).Any(it => it.DF == v0)
            ),
            _ => false
        };
    }

    internal static bool HasMemberEquippedOrInventoryItem(
        PartyMemberData m,
        int targetDf,
        Dictionary<long, InventoryInfoData> invById)
    {
        if (m.EQU is null) return false;
        long[] ids = [m.EQU.WR, m.EQU.WL, m.EQU.HD, m.EQU.BD];
        foreach (var id in ids)
        {
            if (id > 0 && invById.TryGetValue(id, out var it) && it.DF == targetDf)
            {
                return true;
            }
        }
        foreach (var ac in m.EQU.AC ?? [])
        {
            if (ac.ID > 0 && invById.TryGetValue(ac.ID, out var it) && it.DF == targetDf)
            {
                return true;
            }
        }
        return false;
    }

    internal static List<HuntRateData> ComputeHuntRates(IReadOnlyList<JoinConditionData> jconds, bool hasMembers)
    {
        if (!hasMembers || jconds.Any(c => c.ESS != 0 && c.ACVBNS == 0))
        {
            return
            [
                new HuntRateData { SCS = (int)AoHuntSuccessTier.Success, RATE = 0 },
                new HuntRateData { SCS = (int)AoHuntSuccessTier.GreatSuccess, RATE = 0 },
                new HuntRateData { SCS = (int)AoHuntSuccessTier.SuperSuccess, RATE = 0 }
            ];
        }

        var bonusBps = jconds
            .Where(c => c.ESS == 0 && c.ACVBNS != 0 && c.RATEBNS > 0)
            .Sum(c => c.RATEBNS);

        var maxShift = Math.Min(HuntBaseNormalBps, bonusBps);
        var addSuper = (int)Math.Round(maxShift * 0.30);
        var addGreat = maxShift - addSuper;

        var normal = HuntBaseNormalBps - maxShift;
        var great = HuntBaseGreatBps + addGreat;
        var super = HuntBaseSuperBps + addSuper;

        return
        [
            new HuntRateData { SCS = (int)AoHuntSuccessTier.Success, RATE = normal },
            new HuntRateData { SCS = (int)AoHuntSuccessTier.GreatSuccess, RATE = great },
            new HuntRateData { SCS = (int)AoHuntSuccessTier.SuperSuccess, RATE = super }
        ];
    }

    internal static HuntRewardData BuildHuntRewardPreview(TreasureHuntCatalogRow row)
    {
        var trs = row.TreasurePool
            .Select(x => new PresentItemInfoData { DF = x.Df, CNT = Math.Max(1, x.Cnt), QTY = Math.Max(1, x.Qty), TRT = x.Trt })
            .ToList();

        var itm = row.ItemPool
            .Select(x => new PresentItemInfoData { DF = x.Df, CNT = Math.Max(1, x.Cnt), QTY = Math.Max(1, x.Qty), TRT = x.Trt })
            .ToList();

        var wth = row.WealthRewards
            .Select(w => new DfCntInfoData { DF = w.Df, CNT = w.Cnt })
            .ToList();

        return new HuntRewardData
        {
            TRS = trs,
            ITM = itm,
            EXP = row.ExpReward,
            WTH = wth
        };
    }

    internal static int ResolveInstantCostUnitSeconds(TreasureHuntCatalogRow row, int wealthDf, int rawCnt, int scaledDurSec) =>
        wealthDf == (int)AoWealthType.InstantReturnTicket && rawCnt == row.DurationSec
            ? scaledDurSec
            : rawCnt;

    internal int GetScaledHuntDurationSeconds(TreasureHuntCatalogRow row)
    {
        var scale = _store.Config.Global.TreasureTimeScale > 0 ? _store.Config.Global.TreasureTimeScale : 1.0;
        return Math.Max(1, (int)Math.Round(row.DurationSec * scale));
    }

    internal HuntInfoData BuildHuntInfoLocked(
        PlayerGameState s,
        TreasureHuntCatalogRow row,
        TreasureSlotState? slot,
        DateTime nowUtc,
        int overrideFid = 0)
    {
        var fid = slot?.Fid ?? overrideFid;
        var frmList = slot?.Members ?? [];
        var members = ResolveMembersFromFormation(s, frmList);
        var invById = EquipmentService.BuildItemLookupLocked(s);

        var jcnd = new List<JoinConditionData>(row.Conditions.Length);
        foreach (var c in row.Conditions)
        {
            var achieved = members.Count > 0 && EvaluateHuntCondition(s, c, members, invById);
            jcnd.Add(new JoinConditionData
            {
                CNDID = c.CndId,
                ESS = c.Essential ? 1 : 0,
                RATEBNS = c.RateBonus,
                TYPE = (int)c.Type,
                VALS = [.. c.Vals],
                ACVBNS = achieved ? 1 : 0
            });
        }

        var durSec = GetScaledHuntDurationSeconds(row);
        var sts = slot?.Status ?? (int)AoHuntStatus.Idle;
        var leftTm = sts switch
        {
            (int)AoHuntStatus.Idle => durSec,
            (int)AoHuntStatus.Running when slot?.CompleteAtUtc.HasValue == true =>
                Math.Max(0, (int)Math.Ceiling((slot.CompleteAtUtc.Value - nowUtc).TotalSeconds)),
            (int)AoHuntStatus.Completed => 0,
            _ => 0
        };
        var cmpDt = sts != (int)AoHuntStatus.Idle && slot?.CompleteAtUtc.HasValue == true
            ? PlayerStateStore.ToJstString(slot.CompleteAtUtc.Value)
            : string.Empty;

        return new HuntInfoData
        {
            AREADF = row.AreaDf,
            HUNTID = row.HuntId,
            DTY = row.Difficulty,
            NAME = _store.L($"SRV_HUNT_{row.HuntId}_NAME", row.Name),
            ICON = string.IsNullOrEmpty(row.Icon) ? "none" : row.Icon,
            TM = durSec,
            DEPWTH = new DfCntInfoData { DF = row.DepWealthDf, CNT = row.DepWealthCnt },
            INSWTH = [.. row.InstantCosts.Select(c => new DfCntInfoData { DF = c.Df, CNT = ResolveInstantCostUnitSeconds(row, c.Df, c.Cnt, durSec) })],
            DESC = row.Desc,
            MRK = new EventInfoData { SALE = 0, EVE = row.IsEvent ? 1 : 0 },
            JCND = jcnd,
            RWD = BuildHuntRewardPreview(row),
            STS = sts,
            LEFTTM = leftTm,
            CMPDT = cmpDt,
            HFM = new HuntFormData
            {
                FID = fid,
                FRM = NormalizeFormation(frmList)
            },
            HRT = ComputeHuntRates(jcnd, members.Count > 0)
        };
    }

    internal static HuntInfoData BuildIdleSlotHuntInfo(TreasureSlotState slot) => new()
    {
        AREADF = 0,
        HUNTID = 0,
        DTY = 1,
        NAME = string.Empty,
        ICON = "none",
        TM = 0,
        DEPWTH = new DfCntInfoData { DF = 2, CNT = 0 },
        INSWTH = [],
        DESC = string.Empty,
        MRK = new EventInfoData(),
        JCND = [],
        RWD = new HuntRewardData(),
        STS = (int)AoHuntStatus.Idle,
        LEFTTM = 0,
        CMPDT = string.Empty,
        HFM = new HuntFormData
        {
            FID = slot.Fid,
            FRM = NormalizeFormation(slot.Members)
        },
        HRT =
        [
            new HuntRateData { SCS = (int)AoHuntSuccessTier.Success, RATE = 0 },
            new HuntRateData { SCS = (int)AoHuntSuccessTier.GreatSuccess, RATE = 0 },
            new HuntRateData { SCS = (int)AoHuntSuccessTier.SuperSuccess, RATE = 0 }
        ]
    };

    internal bool IsHuntAvailable(TreasureHuntCatalogRow r) =>
        r.Enabled && (r.EventId <= 0 || _event.IsEventActiveNow(r.EventId));

    internal TreasureHuntCatalogRow? FindHuntRow(int huntId, bool includeDisabled = false) =>
        _store.Config.TreasureHuntCatalog.FirstOrDefault(r => r.HuntId == huntId && (includeDisabled || IsHuntAvailable(r)));

    public (HuntStatusData Status, PartyInfoData Party) BuildHuntStatus(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var changed = EnsureTreasureSlotsLocked(s);
            var nowUtc = DateTime.UtcNow;
            if (RefreshTreasureTimersLocked(s, nowUtc))
            {
                changed = true;
            }
            PlayerStateStore.SyncMemberRolesLocked(s);
            if (changed)
            {
                _store.SaveLocked(acc.Id, s);
            }

            var sts = new List<HuntInfoData>(s.TreasureSlots.Count);
            foreach (var slot in s.TreasureSlots.OrderBy(x => x.Fid))
            {
                if (slot.Status != (int)AoHuntStatus.Idle && slot.HuntId > 0)
                {
                    var row = FindHuntRow(slot.HuntId, includeDisabled: true);
                    if (row is not null)
                    {
                        sts.Add(BuildHuntInfoLocked(s, row, slot, nowUtc));
                        continue;
                    }
                }
                sts.Add(BuildIdleSlotHuntInfo(slot));
            }

            return (new HuntStatusData { STS = sts }, _store.BuildLocalizedParty(s.Party));
        }
    }

    public HuntSummaryData BuildHuntSummary(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            EnsureTreasureSlotsLocked(s);
            var nowUtc = DateTime.UtcNow;
            var idleFid = s.TreasureSlots.FirstOrDefault(sl => sl.Status == (int)AoHuntStatus.Idle)?.Fid ?? 1;

            var summary = _store.Config.TreasureHuntCatalog
                .Where(IsHuntAvailable)
                .OrderBy(r => r.IsEvent ? 1 : 0)
                .ThenBy(r => r.Difficulty)
                .ThenBy(r => r.HuntId)
                .Select(r => BuildHuntInfoLocked(s, r, slot: null, nowUtc, overrideFid: idleFid))
                .ToList();

            return new HuntSummaryData { SUMMARY = summary };
        }
    }

    public (HuntMemberChooseData? Data, int Err) ChooseHuntMembers(PlayerAccount acc, HuntMemberChooseRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            EnsureTreasureSlotsLocked(s);
            var row = req is not null ? FindHuntRow(req.HUNTID) : null;
            if (row is null || req?.HFM is null)
            {
                return (null, 1);
            }

            var slot = s.TreasureSlots.FirstOrDefault(sl => sl.Fid == req.HFM.FID)
                ?? s.TreasureSlots.FirstOrDefault(sl => sl.Status == (int)AoHuntStatus.Idle);
            if (slot is null || slot.Status != (int)AoHuntStatus.Idle)
            {
                return (null, 1);
            }

            var ownedSet = (s.Party.MMB ?? []).Select(m => m.DF).ToHashSet();
            var excludedSet = GetIneligibleHuntMembersLocked(s, slot.Fid);
            var chosen = NormalizeFormation(req.HFM.FRM, ownedSet, excludedSet);

            slot.HuntId = row.HuntId;
            slot.Members = chosen;
            _store.SaveLocked(acc.Id, s);

            return (new HuntMemberChooseData { HUNT = BuildHuntInfoLocked(s, row, slot, DateTime.UtcNow) }, 0);
        }
    }

    public (HuntRecommendData? Data, int Err) RecommendHuntMembers(PlayerAccount acc, HuntRecommendRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            EnsureTreasureSlotsLocked(s);
            var row = req is not null ? FindHuntRow(req.HUNTID) : null;
            if (row is null)
            {
                return (null, 1);
            }

            var requestedFid = req?.HFM?.FID ?? 0;
            var slot = (requestedFid > 0 ? s.TreasureSlots.FirstOrDefault(sl => sl.Fid == requestedFid) : null)
                ?? s.TreasureSlots.FirstOrDefault(sl => sl.Status == (int)AoHuntStatus.Idle);
            if (slot is null || slot.Status != (int)AoHuntStatus.Idle)
            {
                return (null, 1);
            }

            var excludedSet = GetIneligibleHuntMembersLocked(s, slot.Fid);
            var targetWeights = new Dictionary<int, int>();
            foreach (var c in row.Conditions)
            {
                if (c.Type == AoHuntConditionType.TargetChara && c.Vals.Length > 0)
                {
                    var minLv = c.Vals.Length > 1 ? c.Vals[1] : 0;
                    targetWeights[c.Vals[0]] = c.Essential ? 10000 + minLv : 1000 + minLv;
                }
            }

            var candidates = (s.Party.MMB ?? [])
                .Where(m => !excludedSet.Contains(m.DF))
                .OrderByDescending(m => targetWeights.TryGetValue(m.DF, out var w) ? w : 0)
                .ThenByDescending(m => m.LV)
                .ThenBy(m => m.DF)
                .Take(MaxHuntMembers)
                .ToList();

            slot.HuntId = row.HuntId;
            slot.Members = candidates
                .Select((m, idx) => new FormationInfoData { NO = idx + 1, DF = m.DF, IA = 1 })
                .ToList();
            _store.SaveLocked(acc.Id, s);

            return (new HuntRecommendData { HUNT = BuildHuntInfoLocked(s, row, slot, DateTime.UtcNow) }, 0);
        }
    }

    public (HuntStartData? Data, WealthListData Wealth, PartyInfoData? Party, InventoryListData? InvAdd, int Err) StartHunt(
        PlayerAccount acc,
        HuntStartRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            EnsureTreasureSlotsLocked(s);
            var row = req is not null ? FindHuntRow(req.HUNTID) : null;
            var slot = req is not null
                ? s.TreasureSlots.FirstOrDefault(sl => sl.Fid == req.FID)
                : null;
            if (row is null || slot is null || slot.Status != (int)AoHuntStatus.Idle)
            {
                return (null, s.Wealth, null, null, 1);
            }

            var ownedSet = (s.Party.MMB ?? []).Select(m => m.DF).ToHashSet();
            var excludedSet = GetIneligibleHuntMembersLocked(s, slot.Fid);
            var membersToUse = NormalizeFormation(slot.Members, ownedSet, excludedSet);
            if (membersToUse.Count == 0 || slot.HuntId != row.HuntId)
            {
                var fallback = (s.Party.MMB ?? []).Where(m => !excludedSet.Contains(m.DF)).Take(MaxHuntMembers).ToList();
                if (fallback.Count == 0)
                {
                    return (null, s.Wealth, null, null, 1);
                }
                membersToUse = fallback.Select((m, idx) => new FormationInfoData { NO = idx + 1, DF = m.DF, IA = 1 }).ToList();
            }

            var nowUtc = DateTime.UtcNow;
            var previewSlot = new TreasureSlotState
            {
                Fid = slot.Fid,
                HuntId = row.HuntId,
                Status = slot.Status,
                Members = membersToUse
            };
            var previewInfo = BuildHuntInfoLocked(s, row, previewSlot, nowUtc);
            if (previewInfo.JCND.Any(c => c.ESS != 0 && c.ACVBNS == 0))
            {
                return (null, s.Wealth, null, null, 1);
            }

            if (row.DepWealthDf > 0 && row.DepWealthCnt > 0 && !PlayerStateStore.TrySpendWealthLocked(s, row.DepWealthDf, row.DepWealthCnt))
            {
                return (null, s.Wealth, null, null, 1);
            }

            var durSec = GetScaledHuntDurationSeconds(row);
            if (req!.RTN == (int)AoHuntReturnType.Immediate)
            {
                if (!TrySpendInstantCostLocked(s, row, req.WTHDF, durSec))
                {
                    if (row.DepWealthDf > 0 && row.DepWealthCnt > 0)
                    {
                        PlayerStateStore.AddWealthLocked(s, row.DepWealthDf, row.DepWealthCnt);
                    }
                    return (null, s.Wealth, null, null, 1);
                }

                slot.HuntId = row.HuntId;
                slot.Members = membersToUse;
                _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.TreasureHuntStart, 1);
                var (result, addedItems) = ResolveHuntCompletionLocked(s, row, slot, previewInfo.HRT);
                var completedMembers = slot.Members
                    .Select(m => new FormationInfoData { NO = m.NO, DF = m.DF, IA = m.IA })
                    .ToList();
                ResetHuntSlotLocked(slot);
                PlayerStateStore.SyncMemberRolesLocked(s);
                _store.SaveLocked(acc.Id, s);

                var completedSlotSnapshot = new TreasureSlotState
                {
                    Fid = slot.Fid,
                    HuntId = row.HuntId,
                    Status = (int)AoHuntStatus.Idle,
                    Members = completedMembers
                };
                var postInfo = BuildHuntInfoLocked(s, row, completedSlotSnapshot, nowUtc);
                return (
                    new HuntStartData { HUNT = postInfo, RSLT = result },
                    s.Wealth,
                    _store.BuildLocalizedParty(s.Party),
                    _store.MakeInvAdd([.. addedItems]),
                    0
                );
            }

            slot.HuntId = row.HuntId;
            slot.Members = membersToUse;
            slot.Status = (int)AoHuntStatus.Running;
            slot.StartedAtUtc = nowUtc;
            slot.CompleteAtUtc = nowUtc.AddSeconds(durSec);
            _dailyMission.RecordDailyProgressLocked(s, AoDailyMissionMetricKind.TreasureHuntStart, 1);
            PlayerStateStore.SyncMemberRolesLocked(s);
            _store.SaveLocked(acc.Id, s);

            var runningInfo = BuildHuntInfoLocked(s, row, slot, nowUtc);
            return (
                new HuntStartData { HUNT = runningInfo, RSLT = null },
                s.Wealth,
                _store.BuildLocalizedParty(s.Party),
                null,
                0
            );
        }
    }

    public (HuntResultInfoData? Data, WealthListData Wealth, PartyInfoData? Party, InventoryListData? InvAdd, int Err) CompleteOrCancelHunt(
        PlayerAccount acc,
        HuntResultRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            EnsureTreasureSlotsLocked(s);
            var nowUtc = DateTime.UtcNow;
            RefreshTreasureTimersLocked(s, nowUtc);

            var slot = req is not null ? s.TreasureSlots.FirstOrDefault(sl => sl.Fid == req.FID) : null;
            if (slot is null || slot.Status == (int)AoHuntStatus.Idle || slot.HuntId <= 0)
            {
                return (null, s.Wealth, null, null, 1);
            }

            if (req!.RTN == (int)AoHuntReturnType.Retire)
            {
                ResetHuntSlotLocked(slot);
                PlayerStateStore.SyncMemberRolesLocked(s);
                _store.SaveLocked(acc.Id, s);
                return (
                    new HuntResultInfoData { RSLT = new HuntResultData { SCS = 0, RWD = new HuntRewardData(), PT = [] } },
                    s.Wealth,
                    _store.BuildLocalizedParty(s.Party),
                    null,
                    0
                );
            }

            var row = FindHuntRow(slot.HuntId, includeDisabled: true);
            if (row is null)
            {
                ResetHuntSlotLocked(slot);
                PlayerStateStore.SyncMemberRolesLocked(s);
                _store.SaveLocked(acc.Id, s);
                return (null, s.Wealth, _store.BuildLocalizedParty(s.Party), null, 1);
            }

            var remainSec = slot.CompleteAtUtc.HasValue
                ? Math.Max(0, (int)Math.Ceiling((slot.CompleteAtUtc.Value - nowUtc).TotalSeconds))
                : 0;

            if (req.RTN == (int)AoHuntReturnType.Immediate && remainSec > 0)
            {
                if (!TrySpendInstantCostLocked(s, row, req.WTHDF, remainSec))
                {
                    return (null, s.Wealth, null, null, 1);
                }
            }
            else if (req.RTN == (int)AoHuntReturnType.TimeElapsed && slot.Status != (int)AoHuntStatus.Completed)
            {
                return (null, s.Wealth, null, null, 1);
            }

            var info = BuildHuntInfoLocked(s, row, slot, nowUtc);
            var (result, addedItems) = ResolveHuntCompletionLocked(s, row, slot, info.HRT);
            ResetHuntSlotLocked(slot);
            PlayerStateStore.SyncMemberRolesLocked(s);
            _store.SaveLocked(acc.Id, s);

            return (
                new HuntResultInfoData { RSLT = result },
                s.Wealth,
                _store.BuildLocalizedParty(s.Party),
                _store.MakeInvAdd([.. addedItems]),
                0
            );
        }
    }

    internal bool TrySpendInstantCostLocked(PlayerGameState s, TreasureHuntCatalogRow row, int wealthDf, int remainSec)
    {
        if (row.InstantCosts.Length == 0) return true;
        var spec = row.InstantCosts.FirstOrDefault(x => x.Df == wealthDf);
        if (spec.Df <= 0)
        {
            if (wealthDf > 0) return false;
            spec = row.InstantCosts[0];
        }

        var unitSec = ResolveInstantCostUnitSeconds(row, spec.Df, spec.Cnt, GetScaledHuntDurationSeconds(row));
        var cost = Math.Max(1, (int)Math.Ceiling((double)Math.Max(1, remainSec) / Math.Max(1, unitSec)));
        return PlayerStateStore.TrySpendWealthLocked(s, spec.Df, cost);
    }

    internal static void ResetHuntSlotLocked(TreasureSlotState slot)
    {
        slot.HuntId = 0;
        slot.Status = (int)AoHuntStatus.Idle;
        slot.Members = [];
        slot.StartedAtUtc = null;
        slot.CompleteAtUtc = null;
    }

    internal (HuntResultData Result, List<InventoryInfoData> AddedItems) ResolveHuntCompletionLocked(
        PlayerGameState s,
        TreasureHuntCatalogRow row,
        TreasureSlotState slot,
        IReadOnlyList<HuntRateData> rates)
    {
        var scs = RollSuccessTier(rates);
        var mult = scs switch
        {
            (int)AoHuntSuccessTier.SuperSuccess => 1.5,
            (int)AoHuntSuccessTier.GreatSuccess => 1.25,
            _ => 1.0
        };

        var snap = _store.Config;
        var addedItems = new List<InventoryInfoData>();
        var trsOut = new List<PresentItemInfoData>();
        var itmOut = new List<PresentItemInfoData>();
        var wthOut = new List<DfCntInfoData>();

        var normalRollCount = scs switch
        {
            (int)AoHuntSuccessTier.SuperSuccess => 4,
            (int)AoHuntSuccessTier.GreatSuccess => 3,
            _ => 2
        };
        if (row.ItemPool.Length > 0)
        {
            for (var i = 0; i < normalRollCount; i++)
            {
                var spec = row.ItemPool[Random.Shared.Next(row.ItemPool.Length)];
                AddHuntRewardItemLocked(s, spec, itmOut, addedItems);
            }
        }

        var treasureRollCount = scs switch
        {
            (int)AoHuntSuccessTier.SuperSuccess => 2,
            (int)AoHuntSuccessTier.GreatSuccess => 1,
            _ => 0
        };
        if (row.TreasurePool.Length > 0 && treasureRollCount > 0)
        {
            for (var i = 0; i < treasureRollCount; i++)
            {
                var spec = row.TreasurePool[Random.Shared.Next(row.TreasurePool.Length)];
                AddHuntRewardItemLocked(s, spec, trsOut, addedItems);
            }
        }

        foreach (var w in row.WealthRewards)
        {
            var amt = Math.Max(1, (int)Math.Round(w.Cnt * mult));
            PlayerStateStore.AddWealthLocked(s, w.Df, amt);
            wthOut.Add(new DfCntInfoData { DF = w.Df, CNT = amt });
        }

        var gainedExp = Math.Max(0, (int)Math.Round(row.ExpReward * mult));
        var ptResults = new List<BattleResultCharaInfoData>(slot.Members.Count);
        foreach (var f in slot.Members.OrderBy(x => x.NO))
        {
            var mmb = (s.Party.MMB ?? []).FirstOrDefault(m => m.DF == f.DF);
            if (mmb is not null)
            {
                ptResults.Add(_store.ApplyMemberExpLocked(mmb, f.NO, gainedExp, snap));
            }
        }

        if (addedItems.Count > 0)
        {
            _recipe.UnlockRecipesForObtainedItemsLocked(s, addedItems.Select(i => i.DF));
            _store.SyncInventoryCounts(s.Inventory);
        }
        _degree.EvaluateAndGrantDegreeRewardsLocked(s);

        var result = new HuntResultData
        {
            SCS = scs,
            RWD = new HuntRewardData
            {
                TRS = trsOut,
                ITM = itmOut,
                EXP = gainedExp,
                WTH = wthOut
            },
            PT = ptResults
        };
        return (result, addedItems);
    }

    internal static int RollSuccessTier(IReadOnlyList<HuntRateData> rates)
    {
        var total = rates.Sum(r => Math.Max(0, r.RATE));
        if (total <= 0) return (int)AoHuntSuccessTier.Success;
        var roll = Random.Shared.Next(total);
        var acc = 0;
        foreach (var r in rates)
        {
            acc += Math.Max(0, r.RATE);
            if (roll < acc) return r.SCS;
        }
        return (int)AoHuntSuccessTier.Success;
    }

    internal void AddHuntRewardItemLocked(
        PlayerGameState s,
        TreasureHuntRewardItemSpec spec,
        List<PresentItemInfoData> rewardList,
        List<InventoryInfoData> addedItems)
    {
        var cnt = Math.Max(1, spec.Cnt);
        var categ = _store.GetItemCategory(spec.Df);
        for (var c = 0; c < cnt; c++)
        {
            var created = _store.CreateInventoryItem(++s.NextItemId, spec.Df, categ, qty: Math.Max(1, spec.Qty), plc: 2, trt: spec.Trt);
            s.Inventory.RCK ??= [];
            s.Inventory.RCK.Add(created);
            addedItems.Add(created);
        }
        rewardList.Add(new PresentItemInfoData
        {
            DF = spec.Df,
            CNT = cnt,
            QTY = Math.Max(1, spec.Qty),
            TRT = spec.Trt
        });
    }

    internal bool ReconcileOnLoadLocked(PlayerAccount acc, PlayerGameState loaded)
    {
        var changed = EnsureTreasureSlotsLocked(loaded);
        var battleDfs = (loaded.Party.FRM ?? []).Where(f => f is not null && f.DF > 0).Select(f => f.DF).ToHashSet();
        foreach (var slot in loaded.TreasureSlots)
        {
            if (slot.Status != (int)AoHuntStatus.Idle || slot.Members is null || slot.Members.Count == 0) continue;
            var removed = slot.Members.RemoveAll(m => m is null || m.DF <= 0 || m.DF == 1 || battleDfs.Contains(m.DF));
            if (removed > 0) changed = true;
        }
        return changed;
    }
}
