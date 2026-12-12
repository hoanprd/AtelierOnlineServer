using System.Collections.Concurrent;
using System.Text.Json;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed partial class PlayerStateService
{
    /// <summary>
    /// Ensures <c>s.Party.ITM</c> is non-null with valid <c>MANU</c>, <c>AUTO</c>, and <c>ENB</c>
    /// populated from battle-usable items in the player's inventory.
    /// </summary>
    private static PartyItemInfoData EnsurePartyItemInfoLocked(PlayerGameState s)
    {
        s.Party.ITM ??= new PartyItemInfoData();
        s.Party.ITM.MANU ??= new PartyItemManualInfoData();
        s.Party.ITM.MANU.LIM = s.Party.ITM.MANU.LIM > 0 ? s.Party.ITM.MANU.LIM : 2;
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
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var itm = EnsurePartyItemInfoLocked(s);
            return (itm, s.Party, s.Inventory);
        }
    }

    public (PartyItemInfoData Itm, PartyInfoData Party) ChoosePartyItems(PlayerAccount acc, PartyItemChooseRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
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
                _db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
            }

            SaveLocked(acc.Id, s);
            return (itm, s.Party);
        }
    }

    public (PartyInfoData Party, InventoryListData Inventory) ChoosePartyMembers(PlayerAccount acc, FormationInfoData[]? pt)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (pt is { Length: > 0 })
            {
                s.Party.FRM = pt
                    .Where(f => f.DF > 0)
                    .OrderBy(f => f.NO)
                    .Select(f => new FormationInfoData { NO = f.NO, DF = f.DF, IA = f.IA })
                    .ToList();
                SaveLocked(acc.Id, s);
            }
            return (s.Party, s.Inventory);
        }
    }

    private static EquipFavoListData BuildEquipFavListLocked(PlayerGameState s, int df) => new()
    {
        MAX = 10,
        FAV = [.. s.EquipFavs.Where(f => f.CHARA_DF == df).OrderBy(f => f.NO)],
        CD = [.. s.EquipFavCd.Where(f => f.CHARA_DF == df).OrderBy(f => f.NO)],
        SUB = [.. s.EquipFavSub.Where(f => f.CHARA_DF == df).OrderBy(f => f.NO)]
    };

    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) GetEquipFavList(PlayerAccount acc, int charaDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var df = charaDf > 0 ? charaDf : 1;
            return (BuildEquipFavListLocked(s, df), s.Party, s.Inventory);
        }
    }

    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) RegisterEquipFav(PlayerAccount acc, PartyEquipFavRegisterRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var df = req?.DF > 0 ? req.DF : 1;
            var no = req?.NO > 0 ? req.NO : 1;
            var kind = req?.KIND ?? 0;
            var name = string.IsNullOrEmpty(req?.NAME) ? $"セット{no}" : req.NAME;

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

            SaveLocked(acc.Id, s);
            return (BuildEquipFavListLocked(s, df), s.Party, s.Inventory);
        }
    }

    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) EraseEquipFav(PlayerAccount acc, PartyEquipFavEraseRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var df = req?.DF > 0 ? req.DF : 1;
            var no = req?.NO ?? 1;
            var kind = req?.KIND ?? 0;

            if (kind == 1)
                s.EquipFavSub.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
            else if (kind == 2)
                s.EquipFavCd.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
            else
                s.EquipFavs.RemoveAll(f => f.CHARA_DF == df && f.NO == no);

            SaveLocked(acc.Id, s);
            return (BuildEquipFavListLocked(s, df), s.Party, s.Inventory);
        }
    }


    private static void SyncEquipOwnershipLocked(PlayerGameState s)
    {
        s.Inventory.CON ??= [];
        s.Inventory.RCK ??= [];
        s.Inventory.EQU ??= [];
        s.Inventory.CD_EQU ??= [];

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

        // Promote equipped items from Container (CON) into EQU so client InventoryList.All includes them
        var promoted = new List<InventoryInfoData>();
        for (var i = s.Inventory.CON.Count - 1; i >= 0; i--)
        {
            var it = s.Inventory.CON[i];
            if (ownerByItemId.TryGetValue(it.ID, out var ec))
            {
                it.EC = ec;
                it.PLC = 3;
                s.Inventory.CON.RemoveAt(i);
                promoted.Add(it);
            }
            else
            {
                it.EC = 0;
            }
        }
        if (promoted.Count > 0)
        {
            promoted.Reverse();
            s.Inventory.EQU.AddRange(promoted);
        }

        foreach (var it in s.Inventory.EQU.Concat(s.Inventory.RCK))
        {
            it.EC = ownerByItemId.TryGetValue(it.ID, out var ec) ? ec : 0;
        }
        SyncInventoryCounts(s.Inventory);
    }

    private static EquipDataModel ConvertSlotToModel(EquipSlotData? slot) => new()
    {
        HD = slot?.HD ?? 0,
        WR = slot?.WR ?? 0,
        WL = slot?.WL ?? 0,
        BD = slot?.BD ?? 0,
        AC = slot?.AC?.Where(a => a.ID > 0).Select(a => new EquipAccessoryData { NO = a.NO, ID = a.ID }).ToList() ?? [],
        HD_V = slot?.HD_V ?? 0,
        SD_V = slot?.SD_V ?? 0
    };

    public (PartyInfoData Party, InventoryListData Inv) ChoosePartyEquip(PlayerAccount acc, PartyEquipChooseRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (req is not null)
            {
                var charaDf = req.DF > 0 ? req.DF : 1;
                var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == charaDf);
                if (mmb is not null)
                {
                    var isVisual = req.CD_V is { Length: 9 };
                    var model = ConvertSlotToModel(req.EQU);
                    if (isVisual)
                    {
                        mmb.CD_EQU = model;
                        mmb.CD_V = [.. req.CD_V!];
                    }
                    else
                    {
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
                    _db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
                }
                SaveLocked(acc.Id, s);
            }
            return (s.Party, s.Inventory);
        }
    }

    public (SubEquipInfoData Data, PartyInfoData Party, InventoryListData Inv) GetSubEquipInfo(PlayerAccount acc, int charaDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var df = charaDf > 0 ? charaDf : 1;
            var list = s.SubEquips.TryGetValue(df, out var subs)
                ? subs.Where(x => x.ID > 0).OrderBy(x => x.NO).ToArray()
                : [];
            return (new SubEquipInfoData { SUB = list }, s.Party, s.Inventory);
        }
    }

    public (PartyInfoData Party, InventoryListData Inv) ChooseSubEquip(PlayerAccount acc, PartyEquipSubChooseRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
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

                var validOwnIds = (s.Inventory.EQU ?? [])
                    .Concat(s.Inventory.RCK ?? [])
                    .Concat(s.Inventory.CON ?? [])
                    .Where(it => IsEquipCategory(it.CATEG) && (it.EC == 0 || it.EC == charaDf))
                    .Select(it => it.ID)
                    .ToHashSet();

                var limit = GetSubSlotLimit(mmb?.GRD ?? 2);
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
                SaveLocked(acc.Id, s);
            }
            return (s.Party, s.Inventory);
        }
    }

    private static CharaDetailExactData ToCharaDetailExact(PlayerGameState s, PartyMemberData mmb)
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
            MK = mmb.MK ?? new AppearanceInfoData
            {
                NAME = string.IsNullOrEmpty(mmb.NA) ? "主人公" : mmb.NA,
                GEN = mmb.GEN > 0 ? mmb.GEN : 2,
                HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2
            },
            STT = new CharaStatusData { LV = mmb.LV, EXP = mmb.EXP, GRD = mmb.GRD, FDM = mmb.FDM, LVCAP = mmb.LVCAP, SEL = GetSubSlotLimit(mmb.GRD) },
            CD_EQU = ToSlot(mmb.CD_EQU),
            CD_V = cdv,
            BAL = mmb.BAL ?? []
        };
    }

    public (PartyMemberShowData Data, PartyInfoData Party, InventoryListData Inv) ShowPartyMember(PlayerAccount acc, int charaDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == (charaDf > 0 ? charaDf : 1)) ?? s.Party.MMB![0];
            return (new PartyMemberShowData { CH = ToCharaDetailExact(s, mmb) }, s.Party, s.Inventory);
        }
    }

    private static bool CanCharacterEquip(PartyMemberData mmb, InventoryInfoData invItem)
    {
        if (!IsEquipCategory(invItem.CATEG)) return false;
        if (!ItemMasterLookup.Value.ByDf.TryGetValue(invItem.DF, out var master)) return true;

        var charaGen = mmb.GEN > 0 ? mmb.GEN : 2;
        if (master.AllowedGenders.Count > 0 && invItem.DF != 30029999 && !master.AllowedGenders.Contains(charaGen))
        {
            return false;
        }
        if (invItem.CATEG == 20 && mmb.DF > 2 && CharaWeaponLookup.Value.TryGetValue(mmb.DF, out var cm))
        {
            if (cm.WeaponGens.Count > 0 && !cm.WeaponGens.Contains(0) && !cm.WeaponGens.Contains(master.Gen))
            {
                return false;
            }
        }
        return true;
    }

    private static double ScoreEquipItem(InventoryInfoData invItem, int statusPriority)
    {
        var qtyScale = 0.5 + Math.Clamp(invItem.QTY, 1, 120) / 100.0;
        var lv = Math.Max(1, invItem.STT?.LV ?? 1);
        if (!ItemMasterLookup.Value.ByDf.TryGetValue(invItem.DF, out var master))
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
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var charaDf = req?.DF > 0 ? req.DF : 1;
            var equipFrame = req?.EQUIP_FRAME ?? 0; // 0 = Main, 1 = Sub
            var priority = req?.STATUS_PRIORITY ?? 0;
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == charaDf) ?? s.Party.MMB![0];

            var candidates = (s.Inventory.EQU ?? [])
                .Concat(s.Inventory.RCK ?? [])
                .Where(it => IsEquipCategory(it.CATEG) && (it.EC == 0 || it.EC == mmb.DF) && CanCharacterEquip(mmb, it))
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
                var sel = GetSubSlotLimit(mmb.GRD);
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
                var wl = candidates.FirstOrDefault(it => it.CATEG == 21)?.ID ?? mmb.EQU.WL;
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
            SaveLocked(acc.Id, s);
            return (new PartyEquipRecommendData { CH = ToCharaDetailExact(s, mmb) }, s.Party, s.Inventory);
        }
    }
}
