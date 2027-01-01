using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game.Services;

public sealed class EquipmentService
{
    private readonly PlayerStateStore _store;
    private readonly IMasterDataRepository _master;

    public EquipmentService(PlayerStateStore store, IMasterDataRepository master)
    {
        _store = store;
        _master = master;
    }

    /// <summary>
    /// Ensures <c>s.Party.ITM</c> is non-null with valid <c>MANU</c>, <c>AUTO</c>, and <c>ENB</c>
    /// populated from battle-usable items in the player's inventory.
    /// </summary>
    internal PartyItemInfoData EnsurePartyItemInfoLocked(PlayerGameState s)
    {
        var g = _store.Config.Global;
        s.Party.ITM ??= new PartyItemInfoData();
        s.Party.ITM.MANU ??= new PartyItemManualInfoData();
        s.Party.ITM.MANU.LIM = s.Party.ITM.MANU.LIM > 0 ? s.Party.ITM.MANU.LIM : g.ManualItemSlotLimit;
        s.Party.ITM.MANU.LIST ??= [];
        s.Party.ITM.AUTO ??= [];

        s.Party.ITM.ENB = (s.Inventory.RCK ?? [])
            .Concat(s.Inventory.CON ?? [])
            .Where(x => x.CATEG is 12 or 13 or 14 or 15 or 16)
            .GroupBy(x => (x.DF, x.CATEG))
            .Select(g => g.Key)
            .OrderBy(k => k.DF)
            .Select(k => new PartyItemEnableData { DF = k.DF, CATEG = k.CATEG })
            .ToList();

        return s.Party.ITM;
    }

    public (PartyItemInfoData Itm, PartyInfoData Party, InventoryListData Inv) GetPartyItemInfo(PlayerAccount acc)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var itm = EnsurePartyItemInfoLocked(s);
            return (itm, _store.BuildLocalizedParty(s.Party), s.Inventory);
        }
    }

    public (PartyItemInfoData Itm, PartyInfoData Party) ChoosePartyItems(PlayerAccount acc, PartyItemChooseRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var itm = EnsurePartyItemInfoLocked(s);

            if (req?.ITEM is not null)
            {
                itm.MANU!.LIST = req.ITEM
                    .Where(x => x.DF > 0)
                    .Select(x => new PartyItemData { NO = x.NO, DF = x.DF, CNT = Math.Max(1, x.CNT) })
                    .ToList();
            }
            if (req?.AI is not null)
            {
                itm.AUTO = req.AI
                    .Where(x => x.DF > 0)
                    .Select(x => new PartyItemData { NO = x.NO, DF = x.DF, CNT = Math.Max(1, x.CNT) })
                    .ToList();
            }
            if (req?.TUTO is { DF: > 0 })
            {
                _store.Db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
            }

            _store.SaveLocked(acc.Id, s);
            return (itm, _store.BuildLocalizedParty(s.Party));
        }
    }

    public (PartyInfoData Party, InventoryListData Inventory, int Err) ChoosePartyMembers(PlayerAccount acc, FormationInfoData[]? pt)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var ownedSet = (s.Party.MMB ?? []).Select(m => m.DF).ToHashSet();
            var activeHuntDfs = (s.TreasureSlots ?? [])
                .Where(sl => sl.Status != (int)AoHuntStatus.Idle)
                .SelectMany(sl => sl.Members ?? [])
                .Where(m => m is not null && m.DF > 0)
                .Select(m => m.DF)
                .ToHashSet();

            if (pt is { Length: > 0 })
            {
                if (pt.Any(f => f is not null && f.DF > 0 && activeHuntDfs.Contains(f.DF)))
                {
                    PlayerStateStore.SyncMemberRolesLocked(s);
                    return (_store.BuildLocalizedParty(s.Party), s.Inventory, 1);
                }

                var seen = new HashSet<int>();
                var nextFrm = pt
                    .Where(f => f is not null && f.DF > 0 && ownedSet.Contains(f.DF) && seen.Add(f.DF))
                    .OrderBy(f => f.NO)
                    .Select(f => new FormationInfoData { NO = f.NO, DF = f.DF, IA = f.IA })
                    .ToList();
                if (nextFrm.Count > 0)
                {
                    s.Party.FRM = nextFrm;
                    var newBattleDfs = nextFrm.Select(f => f.DF).ToHashSet();
                    foreach (var slot in s.TreasureSlots ?? [])
                    {
                        if (slot.Status != (int)AoHuntStatus.Idle || slot.Members is null) continue;
                        slot.Members.RemoveAll(m => m is null || m.DF == 1 || newBattleDfs.Contains(m.DF));
                    }
                    PlayerStateStore.SyncMemberRolesLocked(s);
                    _store.SaveLocked(acc.Id, s);
                    return (_store.BuildLocalizedParty(s.Party), s.Inventory, 0);
                }
            }
            PlayerStateStore.SyncMemberRolesLocked(s);
            return (_store.BuildLocalizedParty(s.Party), s.Inventory, 0);
        }
    }

    internal EquipFavoListData BuildEquipFavListLocked(PlayerGameState s, int df) => new()
    {
        MAX = _store.Config.Global.EquipFavMax,
        FAV = [.. s.EquipFavs.Where(f => f.CHARA_DF == df).OrderBy(f => f.NO)],
        CD = [.. s.EquipFavCd.Where(f => f.CHARA_DF == df).OrderBy(f => f.NO)],
        SUB = [.. s.EquipFavSub.Where(f => f.CHARA_DF == df).OrderBy(f => f.NO)]
    };

    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) GetEquipFavList(PlayerAccount acc, int charaDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var df = charaDf > 0 ? charaDf : 1;
            return (BuildEquipFavListLocked(s, df), _store.BuildLocalizedParty(s.Party), s.Inventory);
        }
    }

    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) RegisterEquipFav(PlayerAccount acc, PartyEquipFavRegisterRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var df = req?.DF > 0 ? req.DF : 1;
            var no = req?.NO > 0 ? req.NO : 1;
            var kind = req?.KIND ?? 0;
            var name = string.IsNullOrEmpty(req?.NAME) ? _store.LF("SRV_EQUIP_SET_FMT", "セット{0}", no) : req.NAME;

            static EquipDataModel CloneModel(EquipDataModel? e) => new()
            {
                HD = e?.HD ?? 0,
                WR = e?.WR ?? 0,
                WL = e?.WL ?? 0,
                BD = e?.BD ?? 0,
                AC = e?.AC?.Where(a => a.ID > 0).Select(a => new EquipAccessoryData { NO = a.NO, ID = a.ID }).ToList() ?? [],
                HD_V = e?.HD_V ?? 0,
                SD_V = e?.SD_V ?? 0
            };

            if (kind == 1)
            {
                s.EquipFavSub.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
                s.EquipFavSub.Add(new EquipFavoSubInfoData
                {
                    FAV_NAME = name,
                    CHARA_DF = df,
                    NO = no,
                    FAV_SUB = req?.SUB?.Where(x => x.ID > 0).Select(x => new SubEquipData { ID = x.ID, NO = x.NO }).ToList() ?? []
                });
            }
            else if (kind == 2)
            {
                s.EquipFavCd.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
                s.EquipFavCd.Add(new EquipFavoInfoData
                {
                    FAV_NAME = name,
                    CHARA_DF = df,
                    NO = no,
                    FAV_EQUIP = CloneModel(req?.EQU)
                });
            }
            else
            {
                s.EquipFavs.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
                s.EquipFavs.Add(new EquipFavoInfoData
                {
                    FAV_NAME = name,
                    CHARA_DF = df,
                    NO = no,
                    FAV_EQUIP = CloneModel(req?.EQU)
                });
            }

            _store.SaveLocked(acc.Id, s);
            return (BuildEquipFavListLocked(s, df), _store.BuildLocalizedParty(s.Party), s.Inventory);
        }
    }

    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) EraseEquipFav(PlayerAccount acc, PartyEquipFavEraseRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var df = req?.DF > 0 ? req.DF : 1;
            var no = req?.NO ?? 1;
            var kind = req?.KIND ?? 0;

            if (kind == 1)
                s.EquipFavSub.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
            else if (kind == 2)
                s.EquipFavCd.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
            else
                s.EquipFavs.RemoveAll(f => f.CHARA_DF == df && f.NO == no);

            _store.SaveLocked(acc.Id, s);
            return (BuildEquipFavListLocked(s, df), _store.BuildLocalizedParty(s.Party), s.Inventory);
        }
    }

    internal static Dictionary<long, int> BuildEquippedOwnerMapLocked(PlayerGameState s)
    {
        var ownerByItemId = new Dictionary<long, int>();
        foreach (var mmb in s.Party.MMB ?? [])
        {
            if (mmb.EQU is not null)
            {
                if (mmb.EQU.HD > 0) ownerByItemId[mmb.EQU.HD] = mmb.DF;
                if (mmb.EQU.WR > 0) ownerByItemId[mmb.EQU.WR] = mmb.DF;
                if (mmb.EQU.WL > 0) ownerByItemId[mmb.EQU.WL] = mmb.DF;
                if (mmb.EQU.BD > 0) ownerByItemId[mmb.EQU.BD] = mmb.DF;
                foreach (var a in mmb.EQU.AC ?? [])
                {
                    if (a.ID > 0) ownerByItemId[a.ID] = mmb.DF;
                }
            }
            if (s.SubEquips.TryGetValue(mmb.DF, out var subs))
            {
                foreach (var sub in subs)
                {
                    if (sub.ID > 0 && !ownerByItemId.ContainsKey(sub.ID))
                    {
                        ownerByItemId[sub.ID] = mmb.DF;
                    }
                }
            }
        }
        return ownerByItemId;
    }

    internal static bool HasEquipInventoryMismatchLocked(PlayerGameState s)
    {
        var ownerByItemId = BuildEquippedOwnerMapLocked(s);
        foreach (var it in (s.Inventory.CON ?? []).Concat(s.Inventory.RCK ?? []).Concat(s.Inventory.CD_EQU ?? []))
        {
            if (ownerByItemId.ContainsKey(it.ID)) return true;
        }
        foreach (var it in s.Inventory.EQU ?? [])
        {
            if (!ownerByItemId.TryGetValue(it.ID, out var ec) || it.EC != ec || it.PLC != 3) return true;
        }
        return false;
    }

    internal void SyncEquipOwnershipLocked(PlayerGameState s)
    {
        s.Inventory.CON ??= [];
        s.Inventory.RCK ??= [];
        s.Inventory.EQU ??= [];
        s.Inventory.CD_EQU ??= [];

        var ownerByItemId = BuildEquippedOwnerMapLocked(s);
        var nextEqu = new List<InventoryInfoData>();
        var seenEquIds = new HashSet<long>();
        var demotedToRck = new List<InventoryInfoData>();

        foreach (var it in s.Inventory.EQU)
        {
            if (ownerByItemId.TryGetValue(it.ID, out var ec))
            {
                if (seenEquIds.Add(it.ID))
                {
                    it.EC = ec;
                    it.PLC = 3;
                    nextEqu.Add(it);
                }
            }
            else
            {
                it.EC = 0;
                it.PLC = 2;
                demotedToRck.Add(it);
            }
        }

        // Promote equipped items from Container (CON), Rucksack (RCK), and CD_EQU into EQU so client GameUtil.GetSkillList finds them
        void PromoteFrom(List<InventoryInfoData> list, int nonEquipPlc)
        {
            for (var i = list.Count - 1; i >= 0; i--)
            {
                var it = list[i];
                if (ownerByItemId.TryGetValue(it.ID, out var ec))
                {
                    list.RemoveAt(i);
                    if (seenEquIds.Add(it.ID))
                    {
                        it.EC = ec;
                        it.PLC = 3;
                        nextEqu.Add(it);
                    }
                }
                else
                {
                    it.EC = 0;
                    it.PLC = nonEquipPlc;
                }
            }
        }

        PromoteFrom(s.Inventory.CON, 1);
        PromoteFrom(s.Inventory.RCK, 2);
        PromoteFrom(s.Inventory.CD_EQU, 3);

        var existingNonEquIds = s.Inventory.CON.Select(x => x.ID)
            .Concat(s.Inventory.RCK.Select(x => x.ID))
            .Concat(seenEquIds)
            .ToHashSet();
        foreach (var it in demotedToRck)
        {
            if (existingNonEquIds.Add(it.ID))
            {
                s.Inventory.RCK.Add(it);
            }
        }

        s.Inventory.EQU = nextEqu;
        _store.SyncInventoryCounts(s.Inventory, s);
    }

    internal InventoryListData BuildFilteredEquipInventoryLocked(
        PlayerGameState s,
        PartyMemberData? mmb,
        int charaDf,
        int categFilter)
    {
        bool Matches(InventoryInfoData it) =>
            PlayerStateStore.IsEquipCategory(it.CATEG)
            && (categFilter <= 0 || it.CATEG == categFilter)
            && (it.EC == 0 || it.EC == charaDf)
            && (mmb is null || CanCharacterEquip(mmb, it));

        return new InventoryListData
        {
            INFO = new InventoryListInfoData
            {
                CON = new InventoryListHaveData
                {
                    CNT = s.Inventory.INFO?.CON?.CNT ?? s.Inventory.CON?.Count ?? 0,
                    SZ = _store.GetEffectiveContainerSize(s)
                },
                RCK = new InventoryListHaveData
                {
                    CNT = s.Inventory.INFO?.RCK?.CNT ?? s.Inventory.RCK?.Count ?? 0,
                    SZ = _store.GetEffectiveRucksackSize(s)
                }
            },
            CON = (s.Inventory.CON ?? []).Where(Matches).ToList(),
            RCK = (s.Inventory.RCK ?? []).Where(Matches).ToList(),
            EQU = (s.Inventory.EQU ?? []).Where(Matches).ToList(),
            CD_EQU = (s.Inventory.CD_EQU ?? []).Where(Matches).ToList()
        };
    }

    public (PartyInfoData Party, InventoryListData Inv) GetEquipInfo(PlayerAccount acc, PartyEquipInfoRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var charaDf = req?.DF > 0 ? req.DF : 1;
            var ct = req?.CT ?? 0;
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == charaDf);
            return (_store.BuildLocalizedParty(s.Party), BuildFilteredEquipInventoryLocked(s, mmb, charaDf, ct));
        }
    }

    internal static EquipDataModel ConvertSlotToModel(EquipSlotData? slot) => new()
    {
        HD = slot?.HD ?? 0,
        WR = slot?.WR ?? 0,
        WL = slot?.WL ?? 0,
        BD = slot?.BD ?? 0,
        AC = slot?.AC?.Where(a => a.ID > 0).Select(a => new EquipAccessoryData { NO = a.NO, ID = a.ID }).ToList() ?? [],
        HD_V = slot?.HD_V ?? 0,
        SD_V = slot?.SD_V ?? 0
    };

    internal static Dictionary<long, InventoryInfoData> BuildItemLookupLocked(PlayerGameState s)
    {
        var byId = new Dictionary<long, InventoryInfoData>();
        foreach (var it in (s.Inventory.EQU ?? [])
            .Concat(s.Inventory.RCK ?? [])
            .Concat(s.Inventory.CON ?? [])
            .Concat(s.Inventory.CD_EQU ?? []))
        {
            if (it.ID > 0) byId.TryAdd(it.ID, it);
        }
        return byId;
    }

    internal static bool EquipModelsEqual(EquipDataModel? a, EquipDataModel b)
    {
        if (a is null) return false;
        if (a.HD != b.HD || a.WR != b.WR || a.WL != b.WL || a.BD != b.BD || a.HD_V != b.HD_V || a.SD_V != b.SD_V)
            return false;
        var aAc = a.AC ?? [];
        var bAc = b.AC ?? [];
        if (aAc.Count != bAc.Count) return false;
        for (var i = 0; i < aAc.Count; i++)
        {
            if (aAc[i].NO != bAc[i].NO || aAc[i].ID != bAc[i].ID) return false;
        }
        return true;
    }

    private static HashSet<long> CollectEquipModelIds(EquipDataModel? model)
    {
        var ids = new HashSet<long>();
        if (model is null) return ids;
        if (model.HD > 0) ids.Add(model.HD);
        if (model.WR > 0) ids.Add(model.WR);
        if (model.WL > 0) ids.Add(model.WL);
        if (model.BD > 0) ids.Add(model.BD);
        foreach (var a in model.AC ?? [])
        {
            if (a.ID > 0) ids.Add(a.ID);
        }
        return ids;
    }

    internal EquipDataModel SanitizeEquipModelLocked(
        PlayerGameState s,
        PartyMemberData mmb,
        EquipDataModel? candidate,
        EquipDataModel? fallback,
        bool isVisual,
        HashSet<long>? alreadyEquippedIds = null,
        bool allowAlreadyOwnedLimitFlood = false)
    {
        var byId = BuildItemLookupLocked(s);

        bool IsValidForSlot(long id, int expectedCateg)
        {
            if (id <= 0 || !byId.TryGetValue(id, out var it)) return false;
            var allowFlood = (alreadyEquippedIds?.Contains(id) == true)
                || (allowAlreadyOwnedLimitFlood && (isVisual || it.EC == mmb.DF));
            return it.CATEG == expectedCateg
                && CanCharacterEquip(mmb, it, allowAlreadyEquippedLimitFlood: allowFlood)
                && (isVisual || it.EC == 0 || it.EC == mmb.DF);
        }

        long ValidateSlot(long id, int expectedCateg, long fallbackId)
        {
            if (id <= 0) return 0;
            if (IsValidForSlot(id, expectedCateg)) return id;
            return fallbackId > 0 && IsValidForSlot(fallbackId, expectedCateg) ? fallbackId : 0;
        }

        var cand = candidate ?? new EquipDataModel();
        var cleanAc = new List<EquipAccessoryData>();
        var seenAc = new HashSet<long>();
        var seenAcNo = new HashSet<int>();
        foreach (var a in cand.AC ?? [])
        {
            if (a.ID <= 0 || a.NO <= 0) continue;
            if (!IsValidForSlot(a.ID, 40) || !seenAc.Add(a.ID) || !seenAcNo.Add(a.NO)) continue;
            cleanAc.Add(new EquipAccessoryData { NO = a.NO, ID = a.ID });
            if (cleanAc.Count >= 3) break;
        }

        var wr = ValidateSlot(cand.WR, 20, fallback?.WR ?? 0);
        var wl = ValidateSlot(cand.WL, 21, fallback?.WL ?? 0);
        if (!isVisual && wr > 0 && byId.TryGetValue(wr, out var wrIt) && IsTwoHandWeaponItem(wrIt))
        {
            wl = 0;
        }

        return new EquipDataModel
        {
            HD = ValidateSlot(cand.HD, 31, fallback?.HD ?? 0),
            WR = wr,
            WL = wl,
            BD = ValidateSlot(cand.BD, 32, fallback?.BD ?? 0),
            AC = cleanAc,
            HD_V = cand.HD_V,
            SD_V = cand.SD_V
        };
    }

    public (PartyInfoData Party, InventoryListData Inv) ChoosePartyEquip(PlayerAccount acc, PartyEquipChooseRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (req is not null)
            {
                var charaDf = req.DF > 0 ? req.DF : 1;
                var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == charaDf);
                if (mmb is not null)
                {
                    var isVisual = req.CD_V is { Length: 9 };
                    var rawModel = ConvertSlotToModel(req.EQU);
                    if (isVisual)
                    {
                        var existingVisualIds = CollectEquipModelIds(mmb.CD_EQU);
                        mmb.CD_EQU = SanitizeEquipModelLocked(s, mmb, rawModel, mmb.CD_EQU, isVisual: true, alreadyEquippedIds: existingVisualIds);
                        mmb.CD_V = [.. req.CD_V!];
                    }
                    else
                    {
                        var existingMainIds = CollectEquipModelIds(mmb.EQU);
                        var model = SanitizeEquipModelLocked(s, mmb, rawModel, mmb.EQU, isVisual: false, alreadyEquippedIds: existingMainIds);
                        mmb.EQU = model;
                        var mainIds = new HashSet<long> { model.HD, model.WR, model.WL, model.BD };
                        foreach (var a in model.AC ?? []) mainIds.Add(a.ID);
                        mainIds.Remove(0);
                        if (s.SubEquips.TryGetValue(charaDf, out var subs))
                        {
                            subs.RemoveAll(x => mainIds.Contains(x.ID));
                        }
                        SyncEquipOwnershipLocked(s);
                    }
                }
                if (req.TUTO is { DF: > 0 })
                {
                    _store.Db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
                }
                _store.SaveLocked(acc.Id, s);
            }
            return (_store.BuildLocalizedParty(s.Party), s.Inventory);
        }
    }

    public (SubEquipInfoData Data, PartyInfoData Party, InventoryListData Inv) GetSubEquipInfo(PlayerAccount acc, int charaDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var df = charaDf > 0 ? charaDf : 1;
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == df);
            var list = s.SubEquips.TryGetValue(df, out var subs)
                ? subs.Where(x => x.ID > 0).OrderBy(x => x.NO).ToArray()
                : [];
            return (new SubEquipInfoData { SUB = list }, _store.BuildLocalizedParty(s.Party), BuildFilteredEquipInventoryLocked(s, mmb, df, categFilter: 0));
        }
    }

    public (PartyInfoData Party, InventoryListData Inv) ChooseSubEquip(PlayerAccount acc, PartyEquipSubChooseRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            if (req is not null)
            {
                var charaDf = req.DF > 0 ? req.DF : 1;
                var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == charaDf);
                var mainIds = new HashSet<long>();
                if (mmb?.EQU is not null)
                {
                    if (mmb.EQU.HD > 0) mainIds.Add(mmb.EQU.HD);
                    if (mmb.EQU.WR > 0) mainIds.Add(mmb.EQU.WR);
                    if (mmb.EQU.WL > 0) mainIds.Add(mmb.EQU.WL);
                    if (mmb.EQU.BD > 0) mainIds.Add(mmb.EQU.BD);
                    foreach (var a in mmb.EQU.AC ?? []) if (a.ID > 0) mainIds.Add(a.ID);
                }

                var existingSubIds = s.SubEquips.TryGetValue(charaDf, out var curSubs)
                    ? curSubs.Where(x => x.ID > 0).Select(x => x.ID).ToHashSet()
                    : [];

                var validOwnIds = (s.Inventory.EQU ?? [])
                    .Concat(s.Inventory.RCK ?? [])
                    .Concat(s.Inventory.CON ?? [])
                    .Where(it => PlayerStateStore.IsEquipCategory(it.CATEG)
                        && (it.EC == 0 || it.EC == charaDf)
                        && (mmb is null || CanCharacterEquip(mmb, it, allowAlreadyEquippedLimitFlood: existingSubIds.Contains(it.ID))))
                    .Select(it => it.ID)
                    .ToHashSet();

                var limit = _store.GetSubSlotLimit(mmb?.GRD ?? 2);
                var seenIds = new HashSet<long>();
                var seenNos = new HashSet<int>();
                var cleaned = new List<SubEquipData>();
                foreach (var entry in (req.SUB ?? []).OrderBy(x => x.NO))
                {
                    if (entry.ID <= 0 || entry.NO <= 0 || entry.NO > limit) continue;
                    if (mainIds.Contains(entry.ID) || !validOwnIds.Contains(entry.ID)) continue;
                    if (!seenIds.Add(entry.ID) || !seenNos.Add(entry.NO)) continue;
                    cleaned.Add(new SubEquipData { ID = entry.ID, NO = entry.NO });
                }

                s.SubEquips[charaDf] = cleaned;
                SyncEquipOwnershipLocked(s);
                _store.SaveLocked(acc.Id, s);
            }
            return (_store.BuildLocalizedParty(s.Party), s.Inventory);
        }
    }

    internal CharaDetailExactData ToCharaDetailExact(PlayerGameState s, PartyMemberData mmb)
    {
        static EquipSlotData ToSlot(EquipDataModel? e) => new()
        {
            HD = e?.HD ?? 0,
            WR = e?.WR ?? 0,
            WL = e?.WL ?? 0,
            BD = e?.BD ?? 0,
            AC = e?.AC?.Select(a => new EquipAccessorySlotData { NO = a.NO, ID = a.ID }).ToList() ?? [],
            HD_V = e?.HD_V ?? 0,
            SD_V = e?.SD_V ?? 0
        };
        var cdv = new int[9];
        if (mmb.CD_V is { Length: > 0 }) Array.Copy(mmb.CD_V, cdv, Math.Min(9, mmb.CD_V.Length));
        var subs = s.SubEquips.TryGetValue(mmb.DF, out var list)
            ? list.Where(x => x.ID > 0).OrderBy(x => x.NO).Select(x => new SubEquipData { NO = x.NO, ID = x.ID }).ToList()
            : [];

        return new CharaDetailExactData
        {
            DF = mmb.DF,
            ICON = mmb.ICON,
            EQU = ToSlot(mmb.EQU),
            SUB = subs,
            ELM =
            [
                new ElementInfoData { DF = 1, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 2, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 3, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 4, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 5, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 6, ATK = 10, DEF = 10 }
            ],
            MK = _store.BuildLocalizedAppearance(mmb.DF, mmb.MK) ?? new AppearanceInfoData
            {
                NAME = string.IsNullOrEmpty(mmb.NA) ? _store.L("SRV_DEF_HERO_NAME", "主人公") : (mmb.DF == 1 ? mmb.NA : _store.L($"MST_chara_{mmb.DF}_NAME", mmb.NA)),
                GEN = mmb.GEN > 0 ? mmb.GEN : 2,
                HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2
            },
            STT = new CharaStatusData { LV = mmb.LV, EXP = mmb.EXP, GRD = mmb.GRD, FDM = mmb.FDM, LVCAP = mmb.LVCAP, SEL = _store.GetSubSlotLimit(mmb.GRD) },
            CD_EQU = ToSlot(mmb.CD_EQU),
            CD_V = cdv,
            BAL = mmb.BAL ?? []
        };
    }

    public (PartyMemberShowData Data, PartyInfoData Party, InventoryListData Inv) ShowPartyMember(PlayerAccount acc, int charaDf)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == (charaDf > 0 ? charaDf : 1)) ?? s.Party.MMB![0];
            return (new PartyMemberShowData { CH = ToCharaDetailExact(s, mmb) }, _store.BuildLocalizedParty(s.Party), s.Inventory);
        }
    }

    // Matches ARM64 MasterItem.Is2HandWeapon() lookup table:
    // 2=Hammer, 3=Lance, 4=Bow, 6=Dual, 7=Blade, 10=Knuckle are 2-handed (cannot equip shield).
    // 1=Sword, 5=Rod/Staff, 8=Book, 9=Mace, 11=Gun are 1-handed (can equip shield).
    internal static bool IsTwoHandWeaponKind(int wpnKind) => wpnKind is 2 or 3 or 4 or 6 or 7 or 10;

    internal bool IsTwoHandWeaponItem(InventoryInfoData? item) =>
        item is not null
        && item.CATEG == 20
        && _master.GetItemMasterLookup().ByDf.TryGetValue(item.DF, out var m)
        && IsTwoHandWeaponKind(m.WpnKind);

    internal bool CanCharacterEquip(PartyMemberData mmb, InventoryInfoData invItem, bool allowAlreadyEquippedLimitFlood = false)
    {
        if (!PlayerStateStore.IsEquipCategory(invItem.CATEG)) return false;
        if (!allowAlreadyEquippedLimitFlood && invItem.QTYLM > _store.Config.Global.DefaultQualityLimit && mmb.LV < _store.Config.Global.LimitFloodMinEquipCharaLv)
        {
            return false;
        }
        if (!_master.GetItemMasterLookup().ByDf.TryGetValue(invItem.DF, out var master)) return true;

        if (master.GroupDf > 0 && master.GroupDf != mmb.DF)
        {
            return false;
        }

        var charaGen = mmb.GEN > 0 ? mmb.GEN : 2;
        if (invItem.DF != _store.Config.Global.DefaultHeroBodyDf
            && master.EquipGenderFlags.TryGetValue(charaGen, out var enb)
            && enb <= 0)
        {
            return false;
        }
        if (invItem.CATEG == 20 && mmb.DF > 2 && _master.GetCharaWeaponLookup().TryGetValue(mmb.DF, out var cm))
        {
            if (cm.WeaponGens.Count > 0 && !cm.WeaponGens.Contains(0) && !cm.WeaponGens.Contains(master.Gen))
            {
                return false;
            }
        }
        return true;
    }

    internal double ScoreEquipItem(InventoryInfoData invItem, int statusPriority)
    {
        var qtyScale = 0.5 + Math.Clamp(invItem.QTY, 1, 120) / 100.0;
        var lv = Math.Max(1, invItem.STT?.LV ?? 1);
        if (!_master.GetItemMasterLookup().ByDf.TryGetValue(invItem.DF, out var master))
        {
            return invItem.QTY * 2.0 + lv * 10.0;
        }

        double Stat(string k) => master.EquCurves.TryGetValue(k, out var c) ? c.Eval(lv) * qtyScale : 0.0;
        var satk = Stat("SATK");
        var matk = Stat("MATK");
        var sdef = Stat("SDEF");
        var mdef = Stat("MDEF");
        var spd = Stat("SPD");
        var baseScore = satk + matk + sdef + mdef + spd * 2.0 + master.Rar * 20.0 + invItem.QTY * 0.5;

        var priorityBoost = statusPriority switch
        {
            2 => (satk + matk) * 3.0,
            4 => sdef * 3.0,
            5 => mdef * 3.0,
            6 => spd * 4.0,
            21 => Math.Max(0, master.Fire) * 10.0,
            22 => Math.Max(0, master.Water) * 10.0,
            23 => Math.Max(0, master.Earth) * 10.0,
            24 => Math.Max(0, master.Wind) * 10.0,
            25 => Math.Max(0, master.Light) * 10.0,
            26 => Math.Max(0, master.Dark) * 10.0,
            _ => 0.0
        };
        return baseScore + priorityBoost;
    }

    public (PartyEquipRecommendData Data, PartyInfoData Party, InventoryListData Inv) RecommendPartyEquip(
        PlayerAccount acc, PartyEquipRecommendRequest? req)
    {
        lock (_store.GetPlayerLock(acc.Id))
        {
            var s = _store.GetOrLoadLocked(acc);
            var charaDf = req?.DF > 0 ? req.DF : 1;
            var equipFrame = req?.EQUIP_FRAME ?? 0; // 0 = Main, 1 = Sub
            var priority = req?.STATUS_PRIORITY ?? 0;
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == charaDf) ?? s.Party.MMB![0];

            var candidates = (s.Inventory.EQU ?? [])
                .Concat(s.Inventory.RCK ?? [])
                .Where(it => PlayerStateStore.IsEquipCategory(it.CATEG) && (it.EC == 0 || it.EC == mmb.DF) && CanCharacterEquip(mmb, it))
                .OrderByDescending(it => ScoreEquipItem(it, priority))
                .ThenByDescending(it => it.QTY)
                .ThenBy(it => it.ID)
                .ToList();

            if (equipFrame == 1)
            {
                var mainIds = new HashSet<long>();
                if (mmb.EQU is not null)
                {
                    if (mmb.EQU.HD > 0) mainIds.Add(mmb.EQU.HD);
                    if (mmb.EQU.WR > 0) mainIds.Add(mmb.EQU.WR);
                    if (mmb.EQU.WL > 0) mainIds.Add(mmb.EQU.WL);
                    if (mmb.EQU.BD > 0) mainIds.Add(mmb.EQU.BD);
                    foreach (var a in mmb.EQU.AC ?? []) if (a.ID > 0) mainIds.Add(a.ID);
                }
                var sel = _store.GetSubSlotLimit(mmb.GRD);
                var pickedSubs = candidates
                    .Where(it => !mainIds.Contains(it.ID))
                    .Take(sel)
                    .Select((it, idx) => new SubEquipData { NO = idx + 1, ID = it.ID })
                    .ToList();
                s.SubEquips[mmb.DF] = pickedSubs;
            }
            else
            {
                mmb.EQU ??= new EquipDataModel { AC = [] };
                var wr = candidates.FirstOrDefault(it => it.CATEG == 20)?.ID ?? mmb.EQU.WR;
                var byId = BuildItemLookupLocked(s);
                var is2Hand = wr > 0 && byId.TryGetValue(wr, out var wrItem) && IsTwoHandWeaponItem(wrItem);
                var wl = is2Hand ? 0 : (candidates.FirstOrDefault(it => it.CATEG == 21)?.ID ?? mmb.EQU.WL);
                var hd = candidates.FirstOrDefault(it => it.CATEG == 31)?.ID ?? mmb.EQU.HD;
                var bd = candidates.FirstOrDefault(it => it.CATEG == 32)?.ID ?? mmb.EQU.BD;
                var accs = candidates
                    .Where(it => it.CATEG == 40)
                    .Take(3)
                    .Select((it, idx) => new EquipAccessoryData { NO = idx + 1, ID = it.ID })
                    .ToList();
                mmb.EQU = new EquipDataModel
                {
                    WR = wr,
                    WL = wl,
                    HD = hd,
                    BD = bd,
                    AC = accs,
                    HD_V = mmb.EQU.HD_V,
                    SD_V = mmb.EQU.SD_V
                };
                var mainIds = new HashSet<long> { wr, wl, hd, bd };
                foreach (var a in accs) mainIds.Add(a.ID);
                mainIds.Remove(0);
                if (s.SubEquips.TryGetValue(mmb.DF, out var subs))
                {
                    subs.RemoveAll(x => mainIds.Contains(x.ID));
                }
            }

            SyncEquipOwnershipLocked(s);
            _store.SaveLocked(acc.Id, s);
            return (new PartyEquipRecommendData { CH = ToCharaDetailExact(s, mmb) }, _store.BuildLocalizedParty(s.Party), s.Inventory);
        }
    }

    private static bool HasQualityLimitMismatchLocked(PlayerGameState loaded, GameConfigSnapshot snap)
    {
        var defaultLimit = Math.Max(1, snap.Global.DefaultQualityLimit);
        var maxLimit = Math.Max(defaultLimit, snap.Global.LimitFloodTargetQualityLimit);
        foreach (var it in (loaded.Inventory.CON ?? [])
            .Concat(loaded.Inventory.RCK ?? [])
            .Concat(loaded.Inventory.EQU ?? [])
            .Concat(loaded.Inventory.CD_EQU ?? []))
        {
            if (PlayerStateStore.IsEquipCategory(it.CATEG))
            {
                if (it.QTY > defaultLimit)
                {
                    var expectedQty = Math.Min(it.QTY, maxLimit);
                    var expectedLimit = Math.Max(it.QTYLM, maxLimit);
                    var (lvCap, lvBrk, _) = EnhanceService.ResolveEquipQualityTier(expectedQty, expectedLimit, snap);
                    if (it.QTY != expectedQty || it.QTYLM < maxLimit || (it.STT?.LVCAP ?? 0) < lvCap || (it.STT?.LVBRK ?? 0) < lvBrk)
                        return true;
                }
            }
            else if (it.QTY > defaultLimit || it.QTYLM > defaultLimit)
            {
                return true;
            }
        }
        return false;
    }

    internal bool ReconcileOnLoadLocked(PlayerAccount acc, PlayerGameState loaded)
    {
        var snap = _store.Config;
        var invNewPatched = false;
        foreach (var it in (loaded.Inventory.CON ?? [])
            .Concat(loaded.Inventory.RCK ?? [])
            .Concat(loaded.Inventory.EQU ?? [])
            .Concat(loaded.Inventory.CD_EQU ?? []))
        {
            if (it.NEW != 0)
            {
                it.NEW = 0;
                invNewPatched = true;
            }
        }

        var missingRole = (loaded.Party.MMB ?? []).Any(m => m.ROLE is null);
        var equipOrExpPatched = invNewPatched;

        // Must run BEFORE SanitizeEquipModelLocked so legacy limit-flood items (e.g. ID=1619) heal cleanly first.
        if (!loaded.AppliedMigrations.Contains("equip_qtylm_sync_v1") || HasQualityLimitMismatchLocked(loaded, snap))
        {
            var defaultLimit = Math.Max(1, snap.Global.DefaultQualityLimit);
            var maxLimit = Math.Max(defaultLimit, snap.Global.LimitFloodTargetQualityLimit);
            foreach (var it in (loaded.Inventory.CON ?? [])
                .Concat(loaded.Inventory.RCK ?? [])
                .Concat(loaded.Inventory.EQU ?? [])
                .Concat(loaded.Inventory.CD_EQU ?? []))
            {
                if (PlayerStateStore.IsEquipCategory(it.CATEG))
                {
                    if (it.QTY > defaultLimit)
                    {
                        it.QTY = Math.Min(it.QTY, maxLimit);
                        it.QTYLM = Math.Max(it.QTYLM, maxLimit);
                        it.QTEXP = Math.Max(it.QTEXP, EnhanceService.ComputeQualityExp(it.QTY, snap));
                        it.STT ??= new InventoryStatusData { LV = 1 };
                        it.STT.LV = Math.Max(1, it.STT.LV);
                        var (lvCap, lvBrk, _) = EnhanceService.ResolveEquipQualityTier(it.QTY, it.QTYLM, snap);
                        it.STT.LVCAP = Math.Max(it.STT.LVCAP, lvCap);
                        it.STT.LVBRK = Math.Max(it.STT.LVBRK, lvBrk);
                    }
                }
                else if (it.QTY > defaultLimit || it.QTYLM > defaultLimit)
                {
                    it.QTY = Math.Min(it.QTY, defaultLimit);
                    it.QTYLM = defaultLimit;
                    it.QTEXP = EnhanceService.ComputeQualityExp(it.QTY, snap);
                }
            }
            loaded.AppliedMigrations.Add("equip_qtylm_sync_v1");
            equipOrExpPatched = true;
        }

        var byId = BuildItemLookupLocked(loaded);
        foreach (var mmb in loaded.Party.MMB ?? [])
        {
            // Choice A: preserve already-equipped limit-flood items (e.g. ID=1619) on characters < Lv 50.
            var cleanEqu = SanitizeEquipModelLocked(loaded, mmb, mmb.EQU, null, isVisual: false, allowAlreadyOwnedLimitFlood: true);
            if (!EquipModelsEqual(mmb.EQU, cleanEqu))
            {
                mmb.EQU = cleanEqu;
                equipOrExpPatched = true;
            }
            var cleanCd = SanitizeEquipModelLocked(loaded, mmb, mmb.CD_EQU, null, isVisual: true, allowAlreadyOwnedLimitFlood: true);
            if (!EquipModelsEqual(mmb.CD_EQU, cleanCd))
            {
                mmb.CD_EQU = cleanCd;
                equipOrExpPatched = true;
            }
            if (loaded.SubEquips.TryGetValue(mmb.DF, out var subs) && subs.Count > 0)
            {
                var origCount = subs.Count;
                subs.RemoveAll(sub => sub.ID <= 0 || !byId.TryGetValue(sub.ID, out var it)
                    || !PlayerStateStore.IsEquipCategory(it.CATEG)
                    || (it.EC != 0 && it.EC != mmb.DF)
                    || !CanCharacterEquip(mmb, it, allowAlreadyEquippedLimitFlood: it.EC == mmb.DF));
                if (subs.Count != origCount) equipOrExpPatched = true;
            }
            if (StarterStateBuilder.SyncLevelFromExp(mmb, snap))
            {
                equipOrExpPatched = true;
            }
        }
        if (!loaded.AppliedMigrations.Contains("companion_rookie_v1"))
        {
            loaded.Inventory.EQU ??= [];
            var legacyBodyDfs = new HashSet<int> { 30020003, 30020004 };
            foreach (var mmb in loaded.Party.MMB ?? [])
            {
                if (mmb.DF is not (3 or 4)) continue;
                mmb.EQU ??= new EquipDataModel { AC = [] };
                var equById = loaded.Inventory.EQU.ToDictionary(x => x.ID);
                var hasOldBody = mmb.EQU.BD > 0 && equById.TryGetValue(mmb.EQU.BD, out var oldBd) && legacyBodyDfs.Contains(oldBd.DF);
                var hasOldHead = mmb.EQU.HD > 0 && equById.TryGetValue(mmb.EQU.HD, out var oldHd) && oldHd.DF == 30010003;
                var hasOldAcc = (mmb.EQU.AC ?? []).Any(a => a.ID > 0 && equById.TryGetValue(a.ID, out var oldAc) && oldAc.DF == 40010016);
                if (hasOldBody || hasOldHead || hasOldAcc)
                {
                    var obsoleteIds = new HashSet<long>();
                    if (hasOldHead) obsoleteIds.Add(mmb.EQU.HD);
                    if (hasOldBody) obsoleteIds.Add(mmb.EQU.BD);
                    foreach (var a in mmb.EQU.AC ?? [])
                    {
                        if (a.ID > 0 && equById.TryGetValue(a.ID, out var oldAc) && oldAc.DF == 40010016)
                            obsoleteIds.Add(a.ID);
                    }
                    if (hasOldHead) mmb.EQU.HD = 0;
                    if (hasOldAcc) mmb.EQU.AC = (mmb.EQU.AC ?? []).Where(a => !obsoleteIds.Contains(a.ID)).ToList();
                    mmb.EQU.HD_V = 0;
                    if (hasOldBody || mmb.EQU.BD == 0)
                    {
                        var rookieBody = _store.CreateInventoryItem(++loaded.NextItemId, 30029999, 32, qty: 20, plc: 3, ec: mmb.DF, qtExp: 81);
                        loaded.Inventory.EQU.Add(rookieBody);
                        mmb.EQU.BD = rookieBody.ID;
                    }
                    if (obsoleteIds.Count > 0)
                    {
                        loaded.Inventory.EQU.RemoveAll(it => obsoleteIds.Contains(it.ID));
                        if (mmb.CD_EQU is not null)
                        {
                            if (obsoleteIds.Contains(mmb.CD_EQU.HD)) mmb.CD_EQU.HD = 0;
                            if (obsoleteIds.Contains(mmb.CD_EQU.BD)) mmb.CD_EQU.BD = 0;
                            mmb.CD_EQU.AC = (mmb.CD_EQU.AC ?? []).Where(a => !obsoleteIds.Contains(a.ID)).ToList();
                        }
                    }
                }
            }
            loaded.AppliedMigrations.Add("companion_rookie_v1");
            equipOrExpPatched = true;
        }
        if (!loaded.AppliedMigrations.Contains("enhance_qtexp_lvcap_v1"))
        {
            foreach (var it in (loaded.Inventory.CON ?? [])
                .Concat(loaded.Inventory.RCK ?? [])
                .Concat(loaded.Inventory.EQU ?? [])
                .Concat(loaded.Inventory.CD_EQU ?? []))
            {
                if (it.QTYLM <= 0) it.QTYLM = snap.Global.DefaultQualityLimit;
                var minQtExp = EnhanceService.ComputeQualityExp(it.QTY, snap);
                var nextQtExp = it.QTY < it.QTYLM ? EnhanceService.ComputeQualityExp(it.QTY + 1, snap) : minQtExp;
                if (it.QTEXP < minQtExp
                    || (it.QTY < it.QTYLM && it.QTEXP >= nextQtExp)
                    || (it.QTY > 0 && it.QTEXP == it.QTY * 100 && it.QTEXP != minQtExp))
                {
                    it.QTEXP = minQtExp;
                }
                if (PlayerStateStore.IsEquipCategory(it.CATEG))
                {
                    it.STT ??= new InventoryStatusData { LV = 1 };
                    it.STT.LV = Math.Max(1, it.STT.LV);
                    var (lvCap, lvBrk, _) = EnhanceService.ResolveEquipQualityTier(it.QTY, it.QTYLM, snap);
                    it.STT.LVCAP = Math.Max(lvCap, it.STT.LV);
                    it.STT.LVBRK = Math.Max(it.STT.LVBRK, lvBrk);
                    it.STT.EXP = Math.Max(it.STT.EXP, EnhanceService.GetEquipLevelMinExp(it.STT.LV, snap));
                }
            }
            loaded.AppliedMigrations.Add("enhance_qtexp_lvcap_v1");
            equipOrExpPatched = true;
        }
        if (!loaded.AppliedMigrations.Contains("equip_rck_to_equ_v1") || HasEquipInventoryMismatchLocked(loaded))
        {
            loaded.AppliedMigrations.Add("equip_rck_to_equ_v1");
            equipOrExpPatched = true;
        }
        if (equipOrExpPatched) SyncEquipOwnershipLocked(loaded);
        return missingRole || equipOrExpPatched;
    }
}
