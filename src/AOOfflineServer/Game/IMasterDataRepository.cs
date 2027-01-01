using AOOfflineServer.Config;

namespace AOOfflineServer.Game;

/// <summary>
/// Thread-safe cached repository for OG JP v3.15.3 MasterData JSON lookups.
/// Automatically invalidates caches whenever IGameConfigProvider hot-reloads CSV overrides.
/// </summary>
public interface IMasterDataRepository
{
    string MasterDataDir { get; }
    void InvalidateMasterCaches();
    MasterQuestCatalog GetMasterQuestCatalog();
    MasterRecipeCatalog GetMasterRecipeCatalog();
    CharaMasterLookup GetCharaMasterLookup();
    Dictionary<int, (int Level, int[] Items)> GetAreaDetailLookup();
    int GetAreaLevel(int areaId);
    int[] GetAreaDrops(int areaId);
    Dictionary<int, string> GetGateNameLookup();
    (Dictionary<int, string> Names, HashSet<int> KnownWealthDfs) GetWealthNameLookup();
    Dictionary<int, WealthMasterData> GetWealthMasterLookup();
    Dictionary<int, (int ReturnArea, int MaxFloor)> GetDungeonMasterLookup();
    (Dictionary<int, List<int>> GroundStagesByArea, Dictionary<(int DungeonId, int FloorNo), (int AreaId, int StageId)> FieldDungeonStageMap) GetMapInfoLookup();
    (Dictionary<int, ItemMasterData> ByDf, Dictionary<string, int> NameToDf) GetItemMasterLookup();
    Dictionary<int, (int Gen, HashSet<int> WeaponGens)> GetCharaWeaponLookup();
    Dictionary<int, (int SkillDf, int UnlockLv)[]> GetCharaSkillLookup();
    SkillMasterLookup GetSkillMasterLookup();
    (Dictionary<int, (int SkillLv, int Rarity, int Category, bool IsEquipValid)> ById, int[] EquipValidIds) GetTraitMetaLookup();
    int ResolveTraitId(int family, int lv);
    bool IsValidTraitForItem(int traitId, int itemCateg, int itemDf = 0);
    (HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind, Dictionary<int, EnemyMasterData> ByDf) GetEnemyLookup();
}
