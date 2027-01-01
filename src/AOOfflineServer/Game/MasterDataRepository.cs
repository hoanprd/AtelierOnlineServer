using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;

namespace AOOfflineServer.Game;

public sealed class MasterDataRepository : IMasterDataRepository
{
    private readonly IGameConfigProvider _configStore;

    private readonly ILocalizationProvider _loc;

    private readonly string _masterDataDir;

    private readonly object _masterLock = new();

    private CharaMasterLookup? _charaMasterLookup;

    private readonly Action? _onInvalidateExtra;

    public string MasterDataDir => _masterDataDir;

    private GameConfigSnapshot Config => _configStore.Current;

    private string L(string idText, string fallbackJp) => _loc.T(idText, fallbackJp);

    private (HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind, Dictionary<int, EnemyMasterData> ByDf)? _enemyLookupCache;

    private Dictionary<int, (int Level, int[] Items)>? _areaDetailLookupCache;

    private (Dictionary<int, ItemMasterData> ByDf, Dictionary<string, int> NameToDf)? _itemMasterLookupCache;

    private Dictionary<int, (int Gen, HashSet<int> WeaponGens)>? _charaWeaponLookupCache;

    private Dictionary<int, (int SkillDf, int UnlockLv)[]>? _charaSkillLookupCache;

    private SkillMasterLookup? _skillMasterLookupCache;

    private (Dictionary<int, (int SkillLv, int Rarity, int Category, bool IsEquipValid)> ById, int[] EquipValidIds)? _traitMetaCache;

    private Dictionary<int, string>? _gateNameLookupCache;

    private Dictionary<int, string>? _wealthNameLookupCache;

    private HashSet<int>? _knownWealthDfsCache;

    private Dictionary<int, WealthMasterData>? _wealthMasterLookupCache;

    private Dictionary<int, (int ReturnArea, int MaxFloor)>? _dungeonMasterLookupCache;

    private (Dictionary<int, List<int>> GroundStagesByArea, Dictionary<(int DungeonId, int FloorNo), (int AreaId, int StageId)> FieldDungeonStageMap)? _mapInfoLookupCache;

    private MasterQuestCatalog? _masterQuestCatalog;

    private MasterRecipeCatalog? _masterRecipeCatalog;


    public MasterDataRepository(
        IGameConfigProvider configStore,
        ILocalizationProvider loc,
        string masterDataDir,
        Action? onInvalidateExtra = null)
    {
        _configStore = configStore;
        _loc = loc;
        _masterDataDir = masterDataDir;
        _onInvalidateExtra = onInvalidateExtra;
        _configStore.OnReloaded += InvalidateMasterCaches;
    }

    private string MasterFile(string name) => Path.Combine(_masterDataDir, name);

    public void InvalidateMasterCaches()
    {
        lock (_masterLock)
        {
            _enemyLookupCache = null;
            _areaDetailLookupCache = null;
            _itemMasterLookupCache = null;
            _gateNameLookupCache = null;
            _wealthNameLookupCache = null;
            _knownWealthDfsCache = null;
            _wealthMasterLookupCache = null;
            _dungeonMasterLookupCache = null;
            _mapInfoLookupCache = null;
            _masterQuestCatalog = null;
            _masterRecipeCatalog = null;
            _charaMasterLookup = null;
            _charaSkillLookupCache = null;
            _skillMasterLookupCache = null;
            _traitMetaCache = null;
        }
        _onInvalidateExtra?.Invoke();
    }

    public MasterQuestCatalog GetMasterQuestCatalog()
    {
        lock (_masterLock)
        {
            return _masterQuestCatalog ??= MasterQuestCatalog.Load(_masterDataDir, Config.QuestOverrides, Config.SideQuestPrerequisites);
        }
    }

    public MasterRecipeCatalog GetMasterRecipeCatalog()
    {
        lock (_masterLock)
        {
            return _masterRecipeCatalog ??= MasterRecipeCatalog.Load(_masterDataDir);
        }
    }

    public Dictionary<int, (int Level, int[] Items)> GetAreaDetailLookup()
    {
        lock (_masterLock)
        {
            return _areaDetailLookupCache ??= LoadAreaDetailLookup();
        }
    }

    private Dictionary<int, (int Level, int[] Items)> LoadAreaDetailLookup()
    {
        var map = new Dictionary<int, (int Level, int[] Items)>();
        var path = MasterFile("areaDetail.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                    foreach (var el in prop.Value.EnumerateArray())
                    {
                        if (!el.TryGetProperty("iAreaID", out var idEl) || !idEl.TryGetInt32(out var areaId)) continue;
                        var level = el.TryGetProperty("iLevel", out var lvEl) && lvEl.TryGetInt32(out var lvv) ? Math.Max(1, lvv) : 1;
                        var list = el.TryGetProperty("iItemIDList", out var arrEl) && arrEl.ValueKind == JsonValueKind.Array
                            ? arrEl.EnumerateArray().Select(x => x.TryGetInt32(out var v) ? v : 0).Where(v => v > 0).ToArray()
                            : [];
                        map[areaId] = (level, list);
                    }
                    break;
                }
            }
            catch (Exception ex) { AoDiag.Warn("PlayerStateService", "Ignored non-fatal error", ex); }
        }

        foreach (var ov in Config.AreaDetailOverrides.Values)
        {
            map.TryGetValue(ov.AreaId, out var prev);
            var lv = ov.Level ?? (prev.Level > 0 ? prev.Level : 1);
            var items = ov.ItemIds ?? prev.Items ?? [];
            map[ov.AreaId] = (Math.Max(1, lv), items);
        }
        return map;
    }

    public int GetAreaLevel(int areaId) =>
        GetAreaDetailLookup().TryGetValue(areaId, out var d) && d.Level > 0 ? d.Level : 1;

    public int[] GetAreaDrops(int areaId) =>
        GetAreaDetailLookup().TryGetValue(areaId, out var d) ? d.Items : [];

    public Dictionary<int, string> GetGateNameLookup()
    {
        lock (_masterLock)
        {
            return _gateNameLookupCache ??= LoadGateNameLookup();
        }
    }

    private Dictionary<int, string> LoadGateNameLookup()
    {
        var map = new Dictionary<int, string>();
        var path = MasterFile("gateInfo.json");
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var el in prop.Value.EnumerateArray())
                {
                    if (el.TryGetProperty("iUnlockGateId", out var idEl) && idEl.TryGetInt32(out var id))
                    {
                        var isDummy = el.TryGetProperty("bDummy", out var dumEl) && dumEl.TryGetInt32(out var dum) && dum != 0;
                        if (isDummy && map.ContainsKey(id)) continue;
                        var name = el.TryGetProperty("strName", out var nmEl) ? (nmEl.GetString() ?? string.Empty) : string.Empty;
                        if (!string.IsNullOrEmpty(name) || !map.ContainsKey(id))
                        {
                            map[id] = name;
                        }
                    }
                }
                break;
            }
        }
        catch (Exception ex) { AoDiag.Warn("PlayerStateService", "Ignored non-fatal error", ex); }
        return map;
    }

    public (Dictionary<int, string> Names, HashSet<int> KnownWealthDfs) GetWealthNameLookup()
    {
        lock (_masterLock)
        {
            if (_wealthNameLookupCache is null || _knownWealthDfsCache is null)
            {
                var (names, knownDfs) = LoadWealthNameLookup();
                _wealthNameLookupCache = names;
                _knownWealthDfsCache = knownDfs;
            }
            return (_wealthNameLookupCache, _knownWealthDfsCache);
        }
    }

    private (Dictionary<int, string> Names, HashSet<int> KnownWealthDfs) LoadWealthNameLookup()
    {
        var names = new Dictionary<int, string>
        {
            [1] = L("SRV_WTH_COLE", "コール"),
            [2] = L("SRV_WTH_ETHER", "エーテル"),
            [3] = L("SRV_WTH_FAIRY_TKT", "妖精チケット"),
            [55] = L("SRV_WTH_RETURN_TKT", "即帰還チケット")
        };
        var knownDfs = new HashSet<int>();
        var path = MasterFile("wealth.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                    foreach (var el in prop.Value.EnumerateArray())
                    {
                        if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                        knownDfs.Add(df);
                        var name = el.TryGetProperty("NAME", out var nmEl) ? nmEl.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            names[df] = name;
                        }
                    }
                    break;
                }
            }
            catch (Exception ex) { AoDiag.Warn("PlayerStateService", "Ignored non-fatal error", ex); }
        }
        return (names, knownDfs);
    }

    public Dictionary<int, WealthMasterData> GetWealthMasterLookup()
    {
        lock (_masterLock)
        {
            return _wealthMasterLookupCache ??= LoadWealthMasterLookup();
        }
    }

    private Dictionary<int, WealthMasterData> LoadWealthMasterLookup()
    {
        var map = new Dictionary<int, WealthMasterData>();
        var path = MasterFile("wealth.json");
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var el in prop.Value.EnumerateArray())
                {
                    if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                    var categ = el.TryGetProperty("CATEG", out var catEl) && catEl.TryGetInt32(out var cv) ? cv : 0;
                    var icon = el.TryGetProperty("ICON", out var icEl) && icEl.TryGetInt32(out var iv) ? iv : 0;
                    var name = el.TryGetProperty("NAME", out var nmEl) ? (nmEl.GetString() ?? string.Empty) : string.Empty;
                    var desc = el.TryGetProperty("DESC", out var dsEl) ? (dsEl.GetString() ?? string.Empty) : string.Empty;
                    map[df] = new WealthMasterData(df, categ, icon, name, desc);
                }
                break;
            }
        }
        catch (Exception ex) { AoDiag.Warn("PlayerStateService", "Ignored non-fatal error", ex); }
        return map;
    }

    public Dictionary<int, (int ReturnArea, int MaxFloor)> GetDungeonMasterLookup()
    {
        lock (_masterLock)
        {
            return _dungeonMasterLookupCache ??= LoadDungeonMasterLookup();
        }
    }

    private Dictionary<int, (int ReturnArea, int MaxFloor)> LoadDungeonMasterLookup()
    {
        var map = new Dictionary<int, (int ReturnArea, int MaxFloor)>();
        var path = MasterFile("dungeonInfo.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                    foreach (var el in prop.Value.EnumerateArray())
                    {
                        if (!el.TryGetProperty("iDungeonId", out var idEl) || !idEl.TryGetInt32(out var id)) continue;
                        var retArea = el.TryGetProperty("iReturnArea", out var ra) && ra.TryGetInt32(out var rav) ? rav : 1;
                        var maxFlr = el.TryGetProperty("iMaxFloor", out var mf) && mf.TryGetInt32(out var mfv) ? mfv : 5;
                        map[id] = (retArea, maxFlr);
                    }
                    break;
                }
            }
            catch (Exception ex) { AoDiag.Warn("PlayerStateService", "Ignored non-fatal error", ex); }
        }
        foreach (var d in Config.Dungeons.Values)
        {
            map[d.DungeonId] = (d.ReturnArea, d.MaxFloor);
        }
        return map;
    }

    public (Dictionary<int, List<int>> GroundStagesByArea, Dictionary<(int DungeonId, int FloorNo), (int AreaId, int StageId)> FieldDungeonStageMap) GetMapInfoLookup()
    {
        lock (_masterLock)
        {
            return _mapInfoLookupCache ??= LoadMapInfoLookup();
        }
    }

    private (Dictionary<int, List<int>> GroundStagesByArea, Dictionary<(int DungeonId, int FloorNo), (int AreaId, int StageId)> FieldDungeonStageMap) LoadMapInfoLookup()
    {
        var groundStages = new Dictionary<int, List<int>>();
        var dunStages = new Dictionary<(int DungeonId, int FloorNo), (int AreaId, int StageId)>();
        var path = MasterFile("mapInfo.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                    foreach (var el in prop.Value.EnumerateArray())
                    {
                        var areaId = el.TryGetProperty("iAreaID", out var aEl) && aEl.TryGetInt32(out var av) ? av : 0;
                        var stageId = el.TryGetProperty("iStageID", out var sEl) && sEl.TryGetInt32(out var sv) ? sv : 0;
                        var dunId = el.TryGetProperty("iDungeonID", out var dEl) && dEl.TryGetInt32(out var dv) ? dv : 0;
                        var dunFlr = el.TryGetProperty("iDungeonFloor", out var fEl) && fEl.TryGetInt32(out var fv) ? fv : 0;
                        if (areaId <= 0 || stageId <= 0) continue;

                        if (dunId == 0)
                        {
                            if (!groundStages.TryGetValue(areaId, out var list))
                            {
                                list = [];
                                groundStages[areaId] = list;
                            }
                            if (!list.Contains(stageId)) list.Add(stageId);
                        }
                        else if (dunId > 0)
                        {
                            var flrKey = dunFlr > 0 ? dunFlr : 1;
                            dunStages.TryAdd((dunId, flrKey), (areaId, stageId));
                        }
                    }
                    break;
                }
            }
            catch (Exception ex) { AoDiag.Warn("PlayerStateService", "Ignored non-fatal error", ex); }
        }
        foreach (var list in groundStages.Values)
        {
            list.Sort();
        }
        return (groundStages, dunStages);
    }

    public (Dictionary<int, ItemMasterData> ByDf, Dictionary<string, int> NameToDf) GetItemMasterLookup()
    {
        lock (_masterLock)
        {
            return _itemMasterLookupCache ??= LoadItemMasterLookup();
        }
    }

    private (Dictionary<int, ItemMasterData> ByDf, Dictionary<string, int> NameToDf) LoadItemMasterLookup()
    {
        var byDf = new Dictionary<int, ItemMasterData>();
        var nameToDf = new Dictionary<string, int>(StringComparer.Ordinal);
        var path = MasterFile("item.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                    foreach (var el in prop.Value.EnumerateArray())
                    {
                        if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                        var categ = el.TryGetProperty("CATEG", out var catEl) && catEl.TryGetInt32(out var cv) ? cv : 11;
                        var gen = el.TryGetProperty("GEN", out var genEl) && genEl.TryGetInt32(out var gv) ? gv : 0;
                        var wpnKind = el.TryGetProperty("WPN_KIND", out var wkEl) && wkEl.TryGetInt32(out var wkv) ? wkv : 0;
                        var groupDf = el.TryGetProperty("GROUP_DF", out var grpEl) && grpEl.TryGetInt32(out var grpv) ? grpv : 0;
                        var rar = el.TryGetProperty("RAR", out var rarEl) && rarEl.TryGetInt32(out var rv) ? rv : 1;
                        var name = el.TryGetProperty("NAME", out var nmEl) ? (nmEl.GetString() ?? string.Empty) : string.Empty;
                        var kana = el.TryGetProperty("KANA", out var knEl) ? (knEl.GetString() ?? string.Empty) : string.Empty;
                        var desc = el.TryGetProperty("DESC", out var dsEl) ? (dsEl.GetString() ?? string.Empty) : string.Empty;

                        var equipGenderFlags = new Dictionary<int, int>();
                        if (el.TryGetProperty("EQU_GND", out var gndArr) && gndArr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var ge in gndArr.EnumerateArray())
                            {
                                var g = ge.TryGetProperty("GEN", out var geG) && geG.TryGetInt32(out var ggv) ? ggv : 0;
                                var enb = ge.TryGetProperty("ENB", out var geE) && geE.TryGetInt32(out var ev) ? ev : 0;
                                if (g > 0) equipGenderFlags[g] = enb;
                            }
                        }

                        var equCurves = new Dictionary<string, FormulaCurve>(StringComparer.Ordinal);
                        if (el.TryGetProperty("EQU", out var equEl) && equEl.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var ep in equEl.EnumerateObject())
                            {
                                if (ep.Value.ValueKind != JsonValueKind.Object) continue;
                                var cg = ep.Value.TryGetProperty("G", out var gEl) && gEl.TryGetDouble(out var gv2) ? gv2 : 1.0;
                                var cm = ep.Value.TryGetProperty("M", out var mEl) && mEl.TryGetDouble(out var mv2) ? mv2 : 0.0;
                                var cr = ep.Value.TryGetProperty("R", out var rEl) && rEl.TryGetDouble(out var rv2) ? rv2 : 60.0;
                                var cb = ep.Value.TryGetProperty("B", out var bEl) && bEl.TryGetDouble(out var bv2) ? bv2 : 0.0;
                                equCurves[ep.Name] = new FormulaCurve(cg, cm, cr, cb);
                            }
                        }

                        int fire = 0, water = 0, wind = 0, earth = 0, light = 0, dark = 0;
                        if (el.TryGetProperty("ELM", out var elmEl) && elmEl.ValueKind == JsonValueKind.Object)
                        {
                            if (elmEl.TryGetProperty("FIRE", out var vF) && vF.TryGetInt32(out var ivF)) fire = ivF;
                            if (elmEl.TryGetProperty("WATER", out var vWa) && vWa.TryGetInt32(out var ivWa)) water = ivWa;
                            if (elmEl.TryGetProperty("WIND", out var vWi) && vWi.TryGetInt32(out var ivWi)) wind = ivWi;
                            if (elmEl.TryGetProperty("EARTH", out var vEa) && vEa.TryGetInt32(out var ivEa)) earth = ivEa;
                            if (elmEl.TryGetProperty("LIGHT", out var vLi) && vLi.TryGetInt32(out var ivLi)) light = ivLi;
                            if (elmEl.TryGetProperty("DARK", out var vDa) && vDa.TryGetInt32(out var ivDa)) dark = ivDa;
                        }

                        int altCst = 0, altLv = 0, altExp = 0;
                        if (el.TryGetProperty("ALT", out var altEl) && altEl.ValueKind == JsonValueKind.Object)
                        {
                            if (altEl.TryGetProperty("CST", out var cEl) && cEl.TryGetInt32(out var cVal)) altCst = cVal;
                            if (altEl.TryGetProperty("LV", out var lEl) && lEl.TryGetInt32(out var lVal)) altLv = lVal;
                            if (altEl.TryGetProperty("EXP", out var eEl) && eEl.TryGetInt32(out var eVal)) altExp = eVal;
                        }

                        var rspMats = new List<(int Df, int NeedCount)>();
                        if (el.TryGetProperty("RSP", out var rspEl) && rspEl.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var re in rspEl.EnumerateArray())
                            {
                                var rDf = re.TryGetProperty("DF", out var rdfEl) && rdfEl.TryGetInt32(out var rdfVal) ? rdfVal : 0;
                                var rNc = re.TryGetProperty("NC", out var rncEl) && rncEl.TryGetInt32(out var rncVal) ? Math.Max(1, rncVal) : 1;
                                if (rDf > 0) rspMats.Add((rDf, rNc));
                            }
                        }

                        var spcList = new List<(int Thr, int[] SkillDfs)>();
                        if (el.TryGetProperty("SPC", out var spcEl) && spcEl.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var se in spcEl.EnumerateArray())
                            {
                                var thr = se.TryGetProperty("THR", out var thrEl) && thrEl.TryGetInt32(out var thrVal) ? thrVal : 0;
                                var sDfs = new List<int>();
                                if (se.TryGetProperty("SKILL", out var skArr) && skArr.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (var sk in skArr.EnumerateArray())
                                    {
                                        if (sk.TryGetProperty("DF", out var sdEl) && sdEl.TryGetInt32(out var sdVal) && sdVal > 0)
                                        {
                                            sDfs.Add(sdVal);
                                        }
                                    }
                                }
                                if (sDfs.Count > 0) spcList.Add((thr, [.. sDfs]));
                            }
                        }

                        int rstMn = 0;
                        if (el.TryGetProperty("RST", out var rstEl) && rstEl.ValueKind == JsonValueKind.Object)
                        {
                            if (rstEl.TryGetProperty("MN", out var mnEl) && mnEl.TryGetInt32(out var mnVal)) rstMn = mnVal;
                        }

                        byDf[df] = new ItemMasterData(
                            df, categ, gen, wpnKind, rar, name, equipGenderFlags, equCurves,
                            fire, water, wind, earth, light, dark,
                            altCst, altLv, altExp, [.. rspMats], [.. spcList], rstMn, groupDf, kana, desc);
                        if (!string.IsNullOrEmpty(name) && !nameToDf.ContainsKey(name))
                        {
                            nameToDf[name] = df;
                        }
                    }
                    break;
                }
            }
            catch (Exception ex) { AoDiag.Warn("PlayerStateService", "Ignored non-fatal error", ex); }
        }

        foreach (var ov in Config.ItemOverrides.Values)
        {
            if (!byDf.TryGetValue(ov.ItemDf, out var item)) continue;
            var newCurves = new Dictionary<string, FormulaCurve>(item.EquCurves, StringComparer.Ordinal);
            foreach (var (stat, (bVal, mVal)) in ov.EquOverrides)
            {
                var prev = newCurves.TryGetValue(stat, out var existing) ? existing : new FormulaCurve(1.0, 0.0, 60.0, 0.0);
                newCurves[stat] = prev with { B = bVal ?? prev.B, M = mVal ?? prev.M };
            }
            var newName = ov.Name ?? item.Name;
            byDf[ov.ItemDf] = item with { Name = newName, Rar = ov.Rar ?? item.Rar, EquCurves = newCurves };
            if (!string.IsNullOrEmpty(newName)) nameToDf[newName] = ov.ItemDf;
        }

        return (byDf, nameToDf);
    }

    public Dictionary<int, (int Gen, HashSet<int> WeaponGens)> GetCharaWeaponLookup()
    {
        lock (_masterLock)
        {
            return _charaWeaponLookupCache ??= LoadCharaWeaponLookup();
        }
    }

    private Dictionary<int, (int Gen, HashSet<int> WeaponGens)> LoadCharaWeaponLookup()
    {
        var map = new Dictionary<int, (int Gen, HashSet<int> WeaponGens)>();
        var path = MasterFile("chara.json");
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("m_vList", out var list)) return map;
            foreach (var el in list.EnumerateArray())
            {
                if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                var gen = el.TryGetProperty("GEN", out var genEl) && genEl.TryGetInt32(out var gv) ? gv : 2;
                var wpnGens = new HashSet<int>();
                if (el.TryGetProperty("WEAPON", out var wpnArr) && wpnArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var w in wpnArr.EnumerateArray())
                    {
                        if (w.TryGetProperty("GEN", out var wg) && wg.TryGetInt32(out var wgv))
                        {
                            wpnGens.Add(wgv);
                        }
                    }
                }
                map[df] = (gen, wpnGens);
            }
        }
        catch (Exception ex) { AoDiag.Warn("PlayerStateService", "Ignored non-fatal error", ex); }
        return map;
    }

    public Dictionary<int, (int SkillDf, int UnlockLv)[]> GetCharaSkillLookup()
    {
        lock (_masterLock)
        {
            return _charaSkillLookupCache ??= LoadCharaSkillLookup();
        }
    }

    private Dictionary<int, (int SkillDf, int UnlockLv)[]> LoadCharaSkillLookup()
    {
        var map = new Dictionary<int, (int SkillDf, int UnlockLv)[]>();
        var path = MasterFile("chara.json");
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("m_vList", out var list)) return map;
            foreach (var el in list.EnumerateArray())
            {
                if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                var skills = new List<(int SkillDf, int UnlockLv)>();
                if (el.TryGetProperty("SKILL", out var skArr) && skArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in skArr.EnumerateArray())
                    {
                        var sDf = s.TryGetProperty("DF", out var sdfEl) && sdfEl.TryGetInt32(out var sdfv) ? sdfv : 0;
                        var lv = s.TryGetProperty("LV", out var lvEl) && lvEl.TryGetInt32(out var lvv) ? lvv : 0;
                        if (sDf > 0) skills.Add((sDf, lv));
                    }
                }
                map[df] = [.. skills];
            }
        }
        catch (Exception ex) { AoDiag.Warn("PlayerStateService", "Ignored non-fatal error", ex); }
        return map;
    }

    public SkillMasterLookup GetSkillMasterLookup()
    {
        lock (_masterLock)
        {
            return _skillMasterLookupCache ??= LoadSkillMasterLookup();
        }
    }

    private SkillMasterLookup LoadSkillMasterLookup()
    {
        var byId = new Dictionary<int, SkillMasterMeta>();
        var byFamilyLv = new Dictionary<(int Family, int Lv), int>();
        var equipValidIds = new List<int>();
        var comboRules = new List<ComboTraitRule>();
        var seenComboFamilies = new HashSet<int>();
        var path = MasterFile("skill.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var catKind = new Dictionary<int, int>();
                if (doc.RootElement.TryGetProperty("CategoryList", out var catList) && catList.ValueKind == JsonValueKind.Array)
                {
                    foreach (var ce in catList.EnumerateArray())
                    {
                        var cid = ce.TryGetProperty("iID", out var idEl) && idEl.TryGetInt32(out var iv) ? iv : 0;
                        var kind = ce.TryGetProperty("iInventoryKind", out var kEl) && kEl.TryGetInt32(out var kv) ? kv : -1;
                        if (cid > 0) catKind[cid] = kind;
                    }
                }

                if (doc.RootElement.TryGetProperty("m_vList", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in list.EnumerateArray())
                    {
                        if (!el.TryGetProperty("id", out var idEl) || !idEl.TryGetInt32(out var id) || id <= 0) continue;
                        var effect = el.TryGetProperty("effect", out var effEl) && effEl.TryGetInt32(out var effv) ? effv : 0;
                        var effectVal = el.TryGetProperty("effectValue", out var evEl) && evEl.TryGetDouble(out var evv) ? evv : 0.0;
                        var skillLv = el.TryGetProperty("skillLV", out var lvEl) && lvEl.TryGetInt32(out var lvv) ? lvv : 0;
                        var rarity = el.TryGetProperty("rarity", out var rEl) && rEl.TryGetInt32(out var rv) ? Math.Max(1, rv) : 1;
                        var category = el.TryGetProperty("category", out var cEl) && cEl.TryGetInt32(out var cv) ? cv : 0;
                        var overrideId = el.TryGetProperty("overrideID", out var ovEl) && ovEl.TryGetInt32(out var ovv) ? ovv : 0;
                        var name = el.TryGetProperty("name", out var nmEl) ? (nmEl.GetString() ?? string.Empty) : string.Empty;
                        var invKind = category > 0 && catKind.TryGetValue(category, out var kVal) ? kVal : -1;

                        byId[id] = new SkillMasterMeta(id, effect, effectVal, skillLv, rarity, category, invKind, overrideId, name);
                        if (invKind == 0 && skillLv > 0) equipValidIds.Add(id);
                        if (id is >= 100000 and < 120000 && skillLv >= 1)
                        {
                            byFamilyLv[(id / 100, skillLv)] = id;
                        }

                        if (category == 7 && skillLv == 1
                            && el.TryGetProperty("combSkillList", out var combArr) && combArr.ValueKind == JsonValueKind.Array)
                        {
                            var compFamilies = new List<int>();
                            foreach (var ce in combArr.EnumerateArray())
                            {
                                var compId = ce.TryGetProperty("id", out var cidEl) && cidEl.TryGetInt32(out var cidv) ? cidv : 0;
                                if (compId >= 100000)
                                {
                                    var fam = compId / 100;
                                    if (!compFamilies.Contains(fam)) compFamilies.Add(fam);
                                }
                            }
                            if (compFamilies.Count >= 2 && seenComboFamilies.Add(id / 100))
                            {
                                comboRules.Add(new ComboTraitRule(id / 100, [.. compFamilies]));
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { AoDiag.Warn("PlayerStateService", "Ignored non-fatal error", ex); }
        }

        if (equipValidIds.Count == 0)
        {
            equipValidIds.AddRange(Config.Global.OverwriteEnabledTraits);
        }
        equipValidIds.Sort();
        return new SkillMasterLookup(byId, byFamilyLv, [.. equipValidIds], comboRules);
    }

    public int ResolveTraitId(int family, int lv) =>
        GetSkillMasterLookup().ByFamilyLv.TryGetValue((family, Math.Clamp(lv, 1, 15)), out var id) ? id : 0;

    public bool IsValidTraitForItem(int traitId, int itemCateg, int itemDf = 0)
    {
        if (traitId == 0) return true;
        if (!GetSkillMasterLookup().ById.TryGetValue(traitId, out var skill)) return false;
        if (skill.SkillLv <= 0 || skill.InventoryKind is not (0 or 1)) return false;
        // OG exception: 10950010 (特性継承の証, CATEG=11) carries EquipTraits 102107..102111.
        if (itemDf == 10950010) return true;
        return PlayerStateStore.IsEquipCategory(itemCateg)
            ? skill.InventoryKind == 0
            : skill.InventoryKind == 1;
    }

    public (HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind, Dictionary<int, EnemyMasterData> ByDf)
        GetEnemyLookup()
    {
        lock (_masterLock)
        {
            return _enemyLookupCache ??= LoadEnemyLookup();
        }
    }

    private (HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind, Dictionary<int, EnemyMasterData> ByDf)
        LoadEnemyLookup()
    {
        var valid = new HashSet<int>();
        var byKc = new Dictionary<(int Kind, int Category), int>();
        var byKind = new Dictionary<int, int>();
        var byDf = new Dictionary<int, EnemyMasterData>();
        var path = MasterFile("enemy.json");

        if (File.Exists(path))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.TryGetProperty("m_vList", out var list))
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (!item.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                    valid.Add(df);

                    var ek = item.TryGetProperty("eKind", out var ekEl) && ekEl.TryGetInt32(out var ekv) ? ekv : 0;
                    var cat = item.TryGetProperty("iCategory", out var catEl) && catEl.TryGetInt32(out var catv) ? catv : 0;
                    var isBoss = item.TryGetProperty("bBoss", out var bossEl) && bossEl.TryGetInt32(out var bv) && bv != 0;
                    var size = item.TryGetProperty("eSize", out var sizeEl) && sizeEl.TryGetInt32(out var sv) ? sv : 0;
                    var desc = item.TryGetProperty("strDesc", out var descEl) ? (descEl.GetString() ?? string.Empty) : string.Empty;

                    if (ek > 0)
                    {
                        if (!byKind.TryGetValue(ek, out var prevK) || df < prevK) byKind[ek] = df;
                        if (cat > 0 && (!byKc.TryGetValue((ek, cat), out var prevKc) || df < prevKc)) byKc[(ek, cat)] = df;
                    }

                    var specMap = new Dictionary<string, FormulaCurve>(StringComparer.Ordinal);
                    int fire = 10, water = 10, wind = 10, earth = 10, light = 10, dark = 10;
                    if (item.TryGetProperty("sParam", out var sp))
                    {
                        if (sp.TryGetProperty("ELM", out var elm))
                        {
                            if (elm.TryGetProperty("FIRE", out var fireEl)) fire = fireEl.GetInt32();
                            if (elm.TryGetProperty("WATER", out var waterEl)) water = waterEl.GetInt32();
                            if (elm.TryGetProperty("WIND", out var windEl)) wind = windEl.GetInt32();
                            if (elm.TryGetProperty("EARTH", out var earthEl)) earth = earthEl.GetInt32();
                            if (elm.TryGetProperty("LIGHT", out var lightEl)) light = lightEl.GetInt32();
                            if (elm.TryGetProperty("DARK", out var darkEl)) dark = darkEl.GetInt32();
                        }
                        if (sp.TryGetProperty("SPEC", out var spec))
                        {
                            foreach (var p in spec.EnumerateObject())
                            {
                                var g = p.Value.TryGetProperty("G", out var gEl) ? gEl.GetDouble() : 1.0;
                                var m = p.Value.TryGetProperty("M", out var mEl) ? mEl.GetDouble() : 0.0;
                                var r = p.Value.TryGetProperty("R", out var rEl) ? rEl.GetDouble() : 60.0;
                                var b = p.Value.TryGetProperty("B", out var bEl) ? bEl.GetDouble() : 0.0;
                                specMap[p.Name] = new FormulaCurve(g, m, r, b);
                            }
                        }
                    }
                    byDf[df] = new EnemyMasterData(df, ek, cat, isBoss, size, desc, specMap, fire, water, wind, earth, light, dark);
                }
            }
        }

        foreach (var ov in Config.EnemyOverrides.Values)
        {
            if (!byDf.TryGetValue(ov.EnemyDf, out var em)) continue;
            var newSpec = new Dictionary<string, FormulaCurve>(em.Spec, StringComparer.Ordinal);
            foreach (var (stat, (bVal, mVal)) in ov.StatOverrides)
            {
                var prev = newSpec.TryGetValue(stat, out var existing) ? existing : new FormulaCurve(1.0, 0.0, 60.0, 0.0);
                newSpec[stat] = prev with { B = bVal ?? prev.B, M = mVal ?? prev.M };
            }
            byDf[ov.EnemyDf] = em with
            {
                IsBoss = ov.IsBoss.HasValue ? ov.IsBoss.Value != 0 : em.IsBoss,
                Desc = ov.Desc ?? em.Desc,
                Spec = newSpec
            };
        }

        return (valid, byKc, byKind, byDf);
    }

    public CharaMasterLookup GetCharaMasterLookup()
    {
        lock (_masterLock)
        {
            return _charaMasterLookup ??= CharaMasterLookup.Load(_masterDataDir);
        }
    }

    public (Dictionary<int, (int SkillLv, int Rarity, int Category, bool IsEquipValid)> ById, int[] EquipValidIds) GetTraitMetaLookup()
    {
        lock (_masterLock)
        {
            return _traitMetaCache ??= LoadTraitMetaLookup();
        }
    }

    private (Dictionary<int, (int SkillLv, int Rarity, int Category, bool IsEquipValid)> ById, int[] EquipValidIds) LoadTraitMetaLookup()
    {
        var master = GetSkillMasterLookup();
        var byId = new Dictionary<int, (int SkillLv, int Rarity, int Category, bool IsEquipValid)>();
        foreach (var (id, m) in master.ById)
        {
            if (m.SkillLv <= 0) continue;
            byId[id] = (m.SkillLv, m.Rarity, m.Category, m.InventoryKind == 0);
        }
        return (byId, master.EquipValidIds);
    }
}
