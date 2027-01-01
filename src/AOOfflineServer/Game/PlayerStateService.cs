using AOOfflineServer.Config;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Game.Services;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game;

/// <summary>
/// Clean Facade over the layered, acyclic Domain Services architecture:
///   Layer 0: PlayerStateModels, IMasterDataRepository / MasterDataRepository, PlayerStateStore (per-player lock + post-load hooks)
///   Layer 1: EquipmentService, DailyMissionService, DegreeService, RecipeService, WorldRuleService, EnhanceService, GrowService, EventService
///   Layer 2: RankingService, QuestService, TreasureService
///   Layer 3: AlchemyAndShopService, FieldService, DungeonAndVillageService, BattleService, EconomyService
/// </summary>
public sealed class PlayerStateService
{
    public PlayerStateStore Store { get; }
    public IMasterDataRepository Master { get; }
    public EquipmentService Equipment { get; }
    public DailyMissionService DailyMission { get; }
    public DegreeService Degree { get; }
    public RecipeService Recipe { get; }
    public WorldRuleService WorldRule { get; }
    public EnhanceService Enhance { get; }
    public GrowService Grow { get; }
    public EventService Event { get; }
    public RankingService Ranking { get; }
    public QuestService Quest { get; }
    public TreasureService Treasure { get; }
    public AlchemyAndShopService AlchemyAndShop { get; }
    public FieldService Field { get; }
    public DungeonAndVillageService Dungeon { get; }
    public BattleService Battle { get; }
    public EconomyService Economy { get; }

    public PlayerStateService(
        PlayerStateStore store,
        IMasterDataRepository master,
        EquipmentService equipment,
        DailyMissionService dailyMission,
        DegreeService degree,
        RecipeService recipe,
        WorldRuleService worldRule,
        EnhanceService enhance,
        GrowService grow,
        EventService @event,
        RankingService ranking,
        QuestService quest,
        TreasureService treasure,
        AlchemyAndShopService alchemyAndShop,
        FieldService field,
        DungeonAndVillageService dungeon,
        BattleService battle,
        EconomyService economy)
    {
        Store = store;
        Master = master;
        Equipment = equipment;
        DailyMission = dailyMission;
        Degree = degree;
        Recipe = recipe;
        WorldRule = worldRule;
        Enhance = enhance;
        Grow = grow;
        Event = @event;
        Ranking = ranking;
        Quest = quest;
        Treasure = treasure;
        AlchemyAndShop = alchemyAndShop;
        Field = field;
        Dungeon = dungeon;
        Battle = battle;
        Economy = economy;

        // Register post-load migration/reconcile pipeline in exact OG-safe order
        store.RegisterPostLoadHook(equipment.ReconcileOnLoadLocked);
        store.RegisterPostLoadHook(grow.ReconcileOnLoadLocked);
        store.RegisterPostLoadHook(recipe.ReconcileOnLoadLocked);
        store.RegisterPostLoadHook(dailyMission.ReconcileOnLoadLocked);
        store.RegisterPostLoadHook(treasure.ReconcileOnLoadLocked);
        store.RegisterPostLoadHook(quest.ReconcileOnLoadLocked);
        store.RegisterPostLoadHook(degree.ReconcileOnLoadLocked);
        store.RegisterBlazeArtsInitHook(grow.EnsureBlazeArtsInitializedLocked);
        store.RegisterPostCreateHook(starter =>
        {
            RecipeService.RecordObtainedItemsFromInventoryLocked(starter);
            grow.EnsureAllMembersBlazeArtsLocked(starter);
            RecipeService.SyncAlchemyRecipesLocked(starter);
            quest.ReconcileQuestsAndDegreesLocked(starter);
            degree.InitNewAccountLocked(starter);
        });
    }

    public (PartyInfoData Party, InventoryListData Inventory, WealthListData Wealth, UnlockGateListData Gates, UnlockAreaListData Areas, AlchemyUserInfoData Alchemy, PresentListData Presents, QuestSummaryData Quests)
        GetHomeSnapshot(PlayerAccount acc)
    {
        lock (Store.GetPlayerLock(acc.Id))
        {
            var s = Store.GetOrLoadLocked(acc);
            var countBefore = s.Quests.Count;
            var presentFixed = Store.NormalizePresentsLocked(s);
            if (Quest.ReconcileQuestsAndDegreesLocked(s).Count > 0 || s.Quests.Count != countBefore || presentFixed)
                Store.SaveLocked(acc.Id, s);
            return (
                Store.BuildLocalizedParty(s.Party),
                s.Inventory,
                s.Wealth,
                Store.BuildLocalizedGates(s.Gates),
                s.Areas,
                s.Alchemy,
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                Store.BuildLocalizedQuestSummary(s.Quests)
            );
        }
    }

    public (PartyInfoData Party, InventoryListData Inventory, WealthListData Wealth, UnlockGateListData Gates, UnlockAreaListData Areas, AlchemyUserInfoData Alchemy, PresentListData Presents, QuestSummaryData Quests, int MovedMaterialCount, LoginBonusResponseData LoginBonus, DegreeInfoData EquippedTitle)
        EnterHome(PlayerAccount acc)
    {
        lock (Store.GetPlayerLock(acc.Id))
        {
            var s = Store.GetOrLoadLocked(acc);
            var countBefore = s.Quests.Count;
            var presentFixed = Store.NormalizePresentsLocked(s);
            var changed = Quest.ReconcileQuestsAndDegreesLocked(s).Count > 0 || s.Quests.Count != countBefore || presentFixed;

            var (loginBonus, lbAwarded) = Economy.EvaluateLoginBonusLocked(acc, s);
            if (lbAwarded) changed = true;

            var movedCount = 0;
            var returningFromField = Store.PlayerCurrentArea.TryRemove(acc.Id, out var prevArea) && prevArea > 0 && prevArea != 99;
            var returningFromDungeon = Store.ActiveDungeon.TryRemove(acc.Id, out _);
            var minCh = Store.Config.Global.ContainerAutoMoveMinChapter;
            if ((returningFromField || returningFromDungeon) && minCh >= 0 && Store.GetHighestClearedMainChapterLocked(s) >= minCh)
            {
                s.Inventory.RCK ??= [];
                s.Inventory.CON ??= [];
                var conCap = Store.GetEffectiveContainerSize(s);
                for (var i = 0; i < s.Inventory.RCK.Count && s.Inventory.CON.Count < conCap;)
                {
                    var it = s.Inventory.RCK[i];
                    if (it.CATEG == (int)AoItemCategory.Material && it.HLD == 0 && it.EC == 0)
                    {
                        s.Inventory.RCK.RemoveAt(i);
                        it.PLC = (int)AoInventoryPlace.Container;
                        it.NEW = 0;
                        s.Inventory.CON.Add(it);
                        movedCount++;
                        continue;
                    }
                    i++;
                }
                if (movedCount > 0)
                {
                    Store.SyncInventoryCounts(s.Inventory, s);
                    changed = true;
                }
            }

            if (changed) Store.SaveLocked(acc.Id, s);
            return (
                Store.BuildLocalizedParty(s.Party),
                s.Inventory,
                s.Wealth,
                Store.BuildLocalizedGates(s.Gates),
                s.Areas,
                s.Alchemy,
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                Store.BuildLocalizedQuestSummary(s.Quests),
                movedCount,
                loginBonus,
                s.EquippedTitle ?? new DegreeInfoData { DF = 1, STP = 1 }
            );
        }
    }

    public CharaDetailExactData GetCharaDetail(PlayerAccount acc, int charaDf)
    {
        lock (Store.GetPlayerLock(acc.Id))
        {
            var s = Store.GetOrLoadLocked(acc);
            var targetDf = charaDf > 0 ? charaDf : 1;
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == targetDf) ?? s.Party.MMB![0];
            return Equipment.ToCharaDetailExact(s, mmb);
        }
    }

    public QuestSummaryData GetQuestSummary(PlayerAccount acc)
    {
        lock (Store.GetPlayerLock(acc.Id))
        {
            var s = Store.GetOrLoadLocked(acc);
            var countBefore = s.Quests.Count;
            if (Quest.ReconcileQuestsAndDegreesLocked(s).Count > 0 || s.Quests.Count != countBefore)
                Store.SaveLocked(acc.Id, s);
            return Store.BuildLocalizedQuestSummary(s.Quests);
        }
    }

    internal static int ResolveFairyToolMaxUses(int itemDf, int qty, GameConfigSnapshot cfg) => PlayerStateStore.ResolveFairyToolMaxUses(itemDf, qty, cfg);
    public void EvictPlayerState(long playerId) => Store.EvictPlayerState(playerId);
    public void ResetState(long playerId) => Store.ResetState(playerId);
    public void ResetAll() => Store.ResetAll();
    public void SyncAppearance(PlayerAccount acc) => Store.SyncAppearance(acc);
    public PartyInfoData GetParty(PlayerAccount acc) => Store.GetParty(acc);
    public InventoryListData GetInventory(PlayerAccount acc) => Store.GetInventory(acc);
    public WealthListData GetWealth(PlayerAccount acc) => Store.GetWealth(acc);
    public PresentListData GetPresentList(PlayerAccount acc) => Store.GetPresentList(acc);
    public QuestDetailData GetQuest(PlayerAccount acc, int df) => Store.GetQuest(acc, df);
    public FriendListData BuildFriendList() => Store.BuildFriendList();
    public (PartyItemInfoData Itm, PartyInfoData Party, InventoryListData Inv) GetPartyItemInfo(PlayerAccount acc) => Equipment.GetPartyItemInfo(acc);
    public (PartyItemInfoData Itm, PartyInfoData Party) ChoosePartyItems(PlayerAccount acc, PartyItemChooseRequest? req) => Equipment.ChoosePartyItems(acc, req);
    public (PartyInfoData Party, InventoryListData Inventory, int Err) ChoosePartyMembers(PlayerAccount acc, FormationInfoData[]? pt) => Equipment.ChoosePartyMembers(acc, pt);
    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) GetEquipFavList(PlayerAccount acc, int charaDf) => Equipment.GetEquipFavList(acc, charaDf);
    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) RegisterEquipFav(PlayerAccount acc, PartyEquipFavRegisterRequest? req) => Equipment.RegisterEquipFav(acc, req);
    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) EraseEquipFav(PlayerAccount acc, PartyEquipFavEraseRequest? req) => Equipment.EraseEquipFav(acc, req);
    public (PartyInfoData Party, InventoryListData Inv) GetEquipInfo(PlayerAccount acc, PartyEquipInfoRequest? req) => Equipment.GetEquipInfo(acc, req);
    public (PartyInfoData Party, InventoryListData Inv) ChoosePartyEquip(PlayerAccount acc, PartyEquipChooseRequest? req) => Equipment.ChoosePartyEquip(acc, req);
    public (SubEquipInfoData Data, PartyInfoData Party, InventoryListData Inv) GetSubEquipInfo(PlayerAccount acc, int charaDf) => Equipment.GetSubEquipInfo(acc, charaDf);
    public (PartyInfoData Party, InventoryListData Inv) ChooseSubEquip(PlayerAccount acc, PartyEquipSubChooseRequest? req) => Equipment.ChooseSubEquip(acc, req);
    public (PartyMemberShowData Data, PartyInfoData Party, InventoryListData Inv) ShowPartyMember(PlayerAccount acc, int charaDf) => Equipment.ShowPartyMember(acc, charaDf);
    public DailyMissionInfoData BuildDailyMission(PlayerAccount acc) => DailyMission.BuildDailyMission(acc);
    public (DailyMissionInfoData Dms, PresentListData Pnt, UnlockAreaListData Reg, UnlockGateListData Gt) GetCommonSyncState(PlayerAccount acc) => DailyMission.GetCommonSyncState(acc);
    public DegreeMissionInfoData[] BuildTitleMissions(PlayerAccount acc) => Degree.BuildTitleMissions(acc);
    public FlagInfoData GetFlags(PlayerAccount acc, int[]? filterDfs) => Degree.GetFlags(acc, filterDfs);
    public (bool Allowed, int Err, List<PopupInfoData>? Pop, string Reason) TryCheckAreaAccess(PlayerAccount acc, int areaId) => WorldRule.TryCheckAreaAccess(acc, areaId);
    public static int EvalFormula(double g, double m, double r, double b, int lv) => EnhanceService.EvalFormula(g, m, r, b, lv);
    public static int GetEquipLevelMinExp(int lv, GameConfigSnapshot cfg) => EnhanceService.GetEquipLevelMinExp(lv, cfg);
    public static int ComputeEquipLevelFromExp(int exp, int lvCap, GameConfigSnapshot cfg) => EnhanceService.ComputeEquipLevelFromExp(exp, lvCap, cfg);
    public static int ComputeQualityExp(int qty, GameConfigSnapshot cfg) => EnhanceService.ComputeQualityExp(qty, cfg);
    public static int ComputeQualityFromExp(int qtExp, int qtyLimit, GameConfigSnapshot cfg) => EnhanceService.ComputeQualityFromExp(qtExp, qtyLimit, cfg);
    public static (int LvCap, int LvBrk, int StarCount) ResolveEquipQualityTier(int qty, int qtyLimit, GameConfigSnapshot cfg) => EnhanceService.ResolveEquipQualityTier(qty, qtyLimit, cfg);
    public (InventoryListData Inv, WealthListData Wealth) GetForgeSummary(PlayerAccount acc) => Enhance.GetForgeSummary(acc);
    public CompositeInfoResponseData GetForgeInfo(PlayerAccount acc, long targetId) => Enhance.GetForgeInfo(acc, targetId);
    public (InventoryListData Inv, WealthListData Wealth) GetRespireSummary(PlayerAccount acc) => Enhance.GetRespireSummary(acc);
    public CompositeInfoResponseData GetRespireInfo(PlayerAccount acc, long targetId) => Enhance.GetRespireInfo(acc, targetId);
    public (InventoryListData Inv, WealthListData Wealth) GetOverwriteSummary(PlayerAccount acc) => Enhance.GetOverwriteSummary(acc);
    public (OverwritePickTraitData Data, InventoryListData Inv, WealthListData Wealth) PickOverwriteTrait(PlayerAccount acc, long targetId) => Enhance.PickOverwriteTrait(acc, targetId);
    public (InventoryListData Inv, WealthListData Wealth) GetForgeQualitySummary(PlayerAccount acc) => Enhance.GetForgeQualitySummary(acc);
    public CompositeInfoResponseData GetForgeQualityInfo(PlayerAccount acc, long targetId) => Enhance.GetForgeQualityInfo(acc, targetId);
    public (PartyInfoData Party, WealthListData Wealth, InventoryListData Inventory) GetGrowInfo(PlayerAccount acc) => Grow.GetGrowInfo(acc);
    public (GrowCharaData Data, PartyInfoData Party, WealthListData Wealth, InventoryListData Inventory) ShowGrowChara(PlayerAccount acc, int charaDf) => Grow.ShowGrowChara(acc, charaDf);
    public (GrowPotionData Data, InventoryListData Inventory) GetGrowPotionInfo(PlayerAccount acc, int charaDf) => Grow.GetGrowPotionInfo(acc, charaDf);
    public (GrowFoodInfoData Data, InventoryListData Inventory) GetGrowFoodInfo(PlayerAccount acc, int charaDf) => Grow.GetGrowFoodInfo(acc, charaDf);
    public (GrowExceedPriceData Data, WealthListData Wealth) GetGrowExceedInfo(PlayerAccount acc, int charaDf) => Grow.GetGrowExceedInfo(acc, charaDf);
    public (GrowBlazeData Data, InventoryListData Inventory) GetGrowBlazeInfo(PlayerAccount acc, int charaDf) => Grow.GetGrowBlazeInfo(acc, charaDf);
    public string? ResolveBannerFilePath(string? fileName) => Event.ResolveBannerFilePath(fileName);
    public object GetEventStatusSnapshot() => Event.GetEventStatusSnapshot();
    public (bool Ok, string Message) SetEventEnabled(int eventId, bool enabled, bool persistCsv = false) => Event.SetEventEnabled(eventId, enabled, persistCsv);
    public (bool Ok, string Message) SetActiveAdventSeason(int eventId, bool persistCsv = false) => Event.SetActiveAdventSeason(eventId, persistCsv);
    public void ResetEventOverrides() => Event.ResetEventOverrides();
    public List<ShopBannerData> BuildHomeBanners(string baseOrigin) => Event.BuildHomeBanners(baseOrigin);
    public BannerInfoData BuildBannerInfo(int category, string baseOrigin) => Event.BuildBannerInfo(category, baseOrigin);
    public AdventSeasonRow? TryGetActiveAdventSeasonRow() => Ranking.TryGetActiveAdventSeasonRow();
    public MiniRankingInfoData? BuildMiniRankingInfo(PlayerAccount acc) => Ranking.BuildMiniRankingInfo(acc);
    public RankingInfoListData BuildRankingSummary(PlayerAccount acc) => Ranking.BuildRankingSummary(acc);
    public TopRankingDataModel BuildTopRanking(PlayerAccount acc, int type, int cyc) => Ranking.BuildTopRanking(acc, type, cyc);
    public FriendRankingDataModel BuildFriendRanking(PlayerAccount acc, int type, int cyc) => Ranking.BuildFriendRanking(acc, type, cyc);
    public RankingTopRewardDataModel BuildRankingTopRewards(PlayerAccount acc, int type, int cyc) => Ranking.BuildRankingTopRewards(acc, type, cyc);
    public RankingScoreRewardDataModel BuildRankingScoreRewards(PlayerAccount acc, int type, int cyc) => Ranking.BuildRankingScoreRewards(acc, type, cyc);
    public RankingPartyInfoDataModel BuildRankingPartyInfo(PlayerAccount acc, long targetId, int factor) => Ranking.BuildRankingPartyInfo(acc, targetId, factor);
    public InventoryListData? BuildDeliverableInventory(PlayerAccount acc, int questDf, bool includeContainer = false) => Quest.BuildDeliverableInventory(acc, questDf, includeContainer);
    public (QuestGiveupData Data, QuestSummaryData? QuestDelta) GiveupQuest(PlayerAccount acc, int questDf) => Quest.GiveupQuest(acc, questDf);
    public (HuntStatusData Status, PartyInfoData Party) BuildHuntStatus(PlayerAccount acc) => Treasure.BuildHuntStatus(acc);
    public HuntSummaryData BuildHuntSummary(PlayerAccount acc) => Treasure.BuildHuntSummary(acc);
    public (HuntMemberChooseData? Data, int Err) ChooseHuntMembers(PlayerAccount acc, HuntMemberChooseRequest? req) => Treasure.ChooseHuntMembers(acc, req);
    public (HuntRecommendData? Data, int Err) RecommendHuntMembers(PlayerAccount acc, HuntRecommendRequest? req) => Treasure.RecommendHuntMembers(acc, req);
    public RecipeListData GetRecipes(PlayerAccount acc) => AlchemyAndShop.GetRecipes(acc);
    public AlchemyUserInfoData MarkRecipeViewed(PlayerAccount acc, int recipeDf) => AlchemyAndShop.MarkRecipeViewed(acc, recipeDf);
    public (InventoryListData Inv, WealthListData Wealth) PickAlchemyTrait(PlayerAccount acc) => AlchemyAndShop.PickAlchemyTrait(acc);
    public AlchemyConfirmData ConfirmAlchemy(PlayerAccount acc, AlchemyConfirmRequest? req) => AlchemyAndShop.ConfirmAlchemy(acc, req);
    public GachaInfoListData GetGachaInfo(PlayerAccount? acc = null) => AlchemyAndShop.GetGachaInfo(acc);
    public ShopGachaShowData GetGachaShow(int gachaDf = 10000) => AlchemyAndShop.GetGachaShow(gachaDf);
    public ShopComInfoListData GetShopComInfo(PlayerAccount? acc = null) => AlchemyAndShop.GetShopComInfo(acc);
    public ShopComDetailData GetShopComDetail(int shopDf) => AlchemyAndShop.GetShopComDetail(shopDf);
    public ShopComDetailInfoListData GetShopComSummary(List<int>? shopDfs) => AlchemyAndShop.GetShopComSummary(shopDfs);
    public ExploreRoomCreateData CreateRoom(PlayerAccount acc, string? pho, int areaId) => Field.CreateRoom(acc, pho, areaId);
    public int ResolveRoomArea(long rid, PlayerAccount? acc = null) => Field.ResolveRoomArea(rid, acc);
    public FieldDataPayload BuildFieldData(int areaId, long playerId = 0) => Field.BuildFieldData(areaId, playerId);
    public (SpotPickData Data, InventoryListData InvAdd, InventoryListData FullInv, QuestSummaryData? QuestDelta, AlchemyUserInfoData? Alc, WealthListData Wealth) PickSpot(PlayerAccount acc, int spotNo, long useItemId) => Field.PickSpot(acc, spotNo, useItemId);
    public (GimmickActivateData Data, InventoryListData InvAdd, QuestSummaryData? QuestDelta, AlchemyUserInfoData? Alc, WealthListData Wealth) ActivateGimmick(PlayerAccount acc, int gimmickNo, long useItemId) => Field.ActivateGimmick(acc, gimmickNo, useItemId);
    public InventoryListData UseFieldHealOrCure(PlayerAccount acc, long[] itemIds) => Field.UseFieldHealOrCure(acc, itemIds);
    public (ItemSprinkleData Data, InventoryListData Inventory) UseFieldSprinkle(PlayerAccount acc, long[] itemIds) => Field.UseFieldSprinkle(acc, itemIds);
    public InventoryListData DropInventoryItems(PlayerAccount acc, long[] itemIds) => Field.DropInventoryItems(acc, itemIds);
    public GateOpenInfoData GetGateInfo(PlayerAccount acc) => Field.GetGateInfo(acc);
    public (GateOpenInfoData Info, InventoryListData Inv) GetGateInfoWithInventory(PlayerAccount acc) => Field.GetGateInfoWithInventory(acc);
    public StrageExpandDetailData GetStorageExpandStatus(PlayerAccount acc, AoStorageKind kind) => Field.GetStorageExpandStatus(acc, kind);
    public UnlockGateListData StampGate(PlayerAccount acc, int gateId) => Field.StampGate(acc, gateId);
    public InventoryListData HoldInventoryItem(PlayerAccount acc, long itemId, bool hold) => Field.HoldInventoryItem(acc, itemId, hold);
    public InventoryListData MoveInventoryItems(PlayerAccount acc, long[] itemIds, bool toRucksack) => Field.MoveInventoryItems(acc, itemIds, toRucksack);
    public (InventoryListData Inv, WealthListData Wealth) DisposeInventoryItems(PlayerAccount acc, long[] itemIds) => Field.DisposeInventoryItems(acc, itemIds);
    public (DungeonInfoData? Data, int Err, List<PopupInfoData>? Pop, string Reason) TryGetDungeonInfo(PlayerAccount acc, int dungeonId) => Dungeon.TryGetDungeonInfo(acc, dungeonId);
    public (int Err, List<PopupInfoData>? Pop, string Reason) CreateDungeon(PlayerAccount acc, int dungeonId) => Dungeon.CreateDungeon(acc, dungeonId);
    public void LeaveDungeon(PlayerAccount acc) => Dungeon.LeaveDungeon(acc);
    public DungeonFloorInfoData GetDungeonFloorInfo(PlayerAccount acc, int dungeonId, int floorNo) => Dungeon.GetDungeonFloorInfo(acc, dungeonId, floorNo);
    public (int Err, List<PopupInfoData>? Pop, WealthListData Wealth, DungeonFloorInfoData Info) StampDungeonFloor(PlayerAccount acc, int dungeonId, int floorNo) => Dungeon.StampDungeonFloor(acc, dungeonId, floorNo);
    public (int Err, List<PopupInfoData>? Pop, string Reason) CreateDungeonFloor(PlayerAccount acc, DungeonFloorCreateRequest? req) => Dungeon.CreateDungeonFloor(acc, req);
    public FieldDataPayload LeaveDungeonFloor(PlayerAccount acc, int dungeonId) => Dungeon.LeaveDungeonFloor(acc, dungeonId);
    public BattleStartData StartBattle(PlayerAccount acc, int battleSpotNo, bool isDungeon = false) => Battle.StartBattle(acc, battleSpotNo, isDungeon);
    public BattleJoinData BuildBattleJoin(PlayerAccount acc, int battleSpotNo) => Battle.BuildBattleJoin(acc, battleSpotNo);
    public InventoryListData ConsumeBattleItems(PlayerAccount acc, BattleUseItemRequest[]? used) => Battle.ConsumeBattleItems(acc, used);
    public FairyItemInfoData[] GetFairyAreas(PlayerAccount acc) => Economy.GetFairyAreas(acc);
    public FairyItemInfoData GetFairyItemArea(PlayerAccount acc, int itemDf) => Economy.GetFairyItemArea(acc, itemDf);
    public PlayerInfoData GetPlayerInfo(PlayerAccount acc) => Economy.GetPlayerInfo(acc);
    public (int Err, List<PopupInfoData>? Pop) UpdateProfileComment(PlayerAccount acc, string? comment) => Economy.UpdateProfileComment(acc, comment);
    public (int Err, List<PopupInfoData>? Pop) UpdateProfileTitle(PlayerAccount acc, DegreeInfoData? title) => Economy.UpdateProfileTitle(acc, title);

    // Multi-line tuple-return forwarding methods across Domain Services
    public (PartyEquipRecommendData Data, PartyInfoData Party, InventoryListData Inv) RecommendPartyEquip(PlayerAccount acc, PartyEquipRecommendRequest? req) => Equipment.RecommendPartyEquip(acc, req);
    public (int Err, List<PopupInfoData>? Pop, RespireResultData? Result, WealthListData Wealth, InventoryListData Inventory) ExecuteForgeEnforce(PlayerAccount acc, ForgeEnforceRequest? req) => Enhance.ExecuteForgeEnforce(acc, req);
    public (int Err, List<PopupInfoData>? Pop, RespireResultData? Result, WealthListData Wealth, InventoryListData Inventory) ExecuteRespireFusion(PlayerAccount acc, RespireFusionRequest? req) => Enhance.ExecuteRespireFusion(acc, req);
    public (int Err, List<PopupInfoData>? Pop, OverwriteExecuteData? Data, WealthListData Wealth, InventoryListData Inv) ExecuteOverwrite(PlayerAccount acc, OverwriteExecuteRequest? req) => Enhance.ExecuteOverwrite(acc, req);
    public (int Err, List<PopupInfoData>? Pop, RespireResultData? Result, WealthListData Wealth, InventoryListData Inventory) ExecuteForgeQualityEnforce(PlayerAccount acc, long targetId) => Enhance.ExecuteForgeQualityEnforce(acc, targetId);
    public (GrowPotionResultData? Data, PartyInfoData Party, InventoryListData Inventory, int Err) ApplyGrowPotion(PlayerAccount acc, int charaDf, long[] useIds) => Grow.ApplyGrowPotion(acc, charaDf, useIds);
    public (GrowFoodResultData? Data, PartyInfoData Party, InventoryListData Inventory, int Err) ApplyGrowFood(PlayerAccount acc, int charaDf, long[] foodIds) => Grow.ApplyGrowFood(acc, charaDf, foodIds);
    public (GrowExceedResultData? Data, PartyInfoData Party, WealthListData Wealth, List<PopupInfoData>? Pop, int Err) ApplyGrowExceed(PlayerAccount acc, int charaDf) => Grow.ApplyGrowExceed(acc, charaDf);
    public (GrowBlazeResultData? Data, PartyInfoData Party, WealthListData Wealth, InventoryListData Inventory, int Err) ApplyGrowBlaze(PlayerAccount acc, int charaDf, long[] useIds, int blazeArtsDf) => Grow.ApplyGrowBlaze(acc, charaDf, useIds, blazeArtsDf);
    public (QuestStartData? Data, QuestSummaryData? QuestDelta, WealthListData Wealth, InventoryListData? InvAdd, int Err) StartQuest(PlayerAccount acc, int questDf, int tutoDf) => Quest.StartQuest(acc, questDf, tutoDf);
    public (QuestDeliverData? Data, QuestSummaryData? QuestDelta, WealthListData Wealth, InventoryListData Inventory, InventoryListData InvAdd, PartyInfoData? Party, PresentListData Presents, AlchemyUserInfoData? Alc, int Err) DeliverQuest(PlayerAccount acc, int questDf, long[] itemIds, bool allowContainer = true) => Quest.DeliverQuest(acc, questDf, itemIds, allowContainer);
    public (QuestSummaryData? QuestDelta, InventoryListData? Inv, InventoryListData InvAdd, WealthListData Wealth, PresentListData Presents, PartyInfoData? Party, AlchemyUserInfoData? Alc) AchieveQuest(PlayerAccount acc, int questDf) => Quest.AchieveQuest(acc, questDf);
    public (QuestSummaryData? QuestDelta, InventoryListData? Inv, InventoryListData InvAdd, WealthListData Wealth, PartyInfoData? Party, AlchemyUserInfoData? Alc) CompleteExtraQuest(PlayerAccount acc, int questDf, int keyCharaNum) => Quest.CompleteExtraQuest(acc, questDf, keyCharaNum);
    public (PresentReceiveData Data, PresentListData Presents, InventoryListData InvAdd, WealthListData Wealth, InventoryListData FullInv, AlchemyUserInfoData? Alc) ReceivePresents(PlayerAccount acc, long[] ids) => Quest.ReceivePresents(acc, ids);
    public (HuntStartData? Data, WealthListData Wealth, PartyInfoData? Party, InventoryListData? InvAdd, int Err) StartHunt(PlayerAccount acc, HuntStartRequest? req) => Treasure.StartHunt(acc, req);
    public (HuntResultInfoData? Data, WealthListData Wealth, PartyInfoData? Party, InventoryListData? InvAdd, int Err) CompleteOrCancelHunt(PlayerAccount acc, HuntResultRequest? req) => Treasure.CompleteOrCancelHunt(acc, req);
    public (int Err, List<PopupInfoData>? Pop, AlchemyAlterData Data, AlchemyUserInfoData Alc, InventoryListData InvAdd, InventoryListData FullInv, QuestSummaryData? QuestDelta, WealthListData Wealth) ExecuteAlchemy(PlayerAccount acc, AlchemyAlterRequest? req) => AlchemyAndShop.ExecuteAlchemy(acc, req);
    public (int Err, List<PopupInfoData>? Pop, ShopGachaLotData Lot, InventoryListData? InvAdd, WealthListData Wealth, InventoryListData FullInv, PartyInfoData? Party, AlchemyUserInfoData? Alc, QuestSummaryData? QuestDelta) ExecuteGachaLot(PlayerAccount acc, int gachaDf = 10000, int sellId = 0, int fallbackCount = 1) => AlchemyAndShop.ExecuteGachaLot(acc, gachaDf, sellId, fallbackCount);
    public (ShopGachaDisassembleData[] Results, InventoryListData? InvAdd, InventoryListData FullInv, WealthListData Wealth, AlchemyUserInfoData? Alc) ExecuteGachaDisassemble(PlayerAccount acc, GachaDisassembleRequest? req) => AlchemyAndShop.ExecuteGachaDisassemble(acc, req);
    public (int Err, List<PopupInfoData>? Pop, ShopBuyData Data, InventoryListData? InvAdd, InventoryListData FullInv, WealthListData Wealth, AlchemyUserInfoData? Alc, QuestSummaryData? QuestDelta) BuyShopComItem(PlayerAccount acc, int shopDf, int sellId) => AlchemyAndShop.BuyShopComItem(acc, shopDf, sellId);
    public (FieldDataPayload Field, QuestSummaryData? QuestDelta, UnlockAreaListData Areas) OnEnterField(PlayerAccount acc, int areaId, bool isReload = false) => Field.OnEnterField(acc, areaId, isReload);
    public (QuestTalkData Data, QuestSummaryData? QuestDelta, InventoryListData? Inv, InventoryListData InvAdd, WealthListData Wealth, PartyInfoData? Party, AlchemyUserInfoData? Alc) NpcQuestTalk(PlayerAccount acc, int questDf) => Field.NpcQuestTalk(acc, questDf);
    public (int Err, List<PopupInfoData>? Pop, StrageExpandDetailData Enl, WealthListData Wealth, InventoryListData Inv) EnlargeStorage(PlayerAccount acc, AoStorageKind kind) => Field.EnlargeStorage(acc, kind);
    public (VillageInfoData Info, QuestSummaryData? QuestDelta, InventoryListData? InvAdd, WealthListData Wealth, AlchemyUserInfoData? Alc, PartyInfoData? Party) OnEnterVillage(PlayerAccount acc, int townId) => Dungeon.OnEnterVillage(acc, townId);
    public (int Err, List<PopupInfoData>? Pop, PartyInfoData Party, WealthListData Wealth, VillageHealData Heal) HealAtVillage(PlayerAccount acc, int townId) => Dungeon.HealAtVillage(acc, townId);
    public (DungeonFieldData? Data, QuestSummaryData? QuestDelta, InventoryListData? InvAdd, int Err, List<PopupInfoData>? Pop, string Reason) EnterDungeonFloor(PlayerAccount acc, int dungeonId, int floorNo) => Dungeon.EnterDungeonFloor(acc, dungeonId, floorNo);
    public (SpotPickData Data, InventoryListData InvAdd, InventoryListData FullInv, QuestSummaryData? QuestDelta, AlchemyUserInfoData? Alc, WealthListData Wealth) PickDungeonSpot(PlayerAccount acc, int spotNo, long useItemId) => Dungeon.PickDungeonSpot(acc, spotNo, useItemId);
    public (GimmickActivateData Data, InventoryListData InvAdd, QuestSummaryData? QuestDelta, AlchemyUserInfoData? Alc, WealthListData Wealth) ActivateDungeonGimmick(PlayerAccount acc, int gimmickNo, long useItemId) => Dungeon.ActivateDungeonGimmick(acc, gimmickNo, useItemId);
    public (BattleFinishData Data, InventoryListData InvAdd, InventoryListData? Inv, PartyInfoData Party, QuestSummaryData? QuestDelta, WealthListData Wealth, AlchemyUserInfoData? Alc) FinishBattle(PlayerAccount acc, BattleFinishRequest? req) => Battle.FinishBattle(acc, req);
    public (int Err, List<PopupInfoData>? Pop, FairyPickResultData[] Results, InventoryListData? InvAdd, InventoryListData FullInv, WealthListData Wealth, AlchemyUserInfoData? Alc, QuestSummaryData? QuestDelta) ExecuteFairyPick(PlayerAccount acc, FairyPickRequest? req) => Economy.ExecuteFairyPick(acc, req);
    public (int Err, List<PopupInfoData>? Pop, RestoreData Data, InventoryListData? InvAdd, InventoryListData FullInv, WealthListData Wealth) ExecuteInventoryRestore(PlayerAccount acc, InventoryRestoreRequest? req) => Economy.ExecuteInventoryRestore(acc, req);
    public (int Err, List<PopupInfoData>? Pop, WealthListData Wealth, InventoryListData Inv) ExecuteBattleRevive(PlayerAccount acc, int useDf) => Economy.ExecuteBattleRevive(acc, useDf);
}
