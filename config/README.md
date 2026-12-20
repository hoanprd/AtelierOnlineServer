# Hệ thống Config `.csv` & Biên dịch JSON của AOPrivateServer

Thư mục này chứa toàn bộ bảng dữ liệu gameplay dạng `.csv` (**UTF-8 with BOM + dấu phẩy `,`**) lấy cảm hứng từ chuẩn config MMORPG `D:\OT\csv_2\csv\table`, kết hợp với Enum định danh trong source code và cơ chế tự động biên dịch ra JSON.

---

## 1. Cấu trúc chuẩn mỗi file `.csv`

- **Dòng 1 (Row 0):** Tên cột kỹ thuật (không đổi tên cột).
- **Dòng 2 (Row 1):** Mô tả tiếng Việt chi tiết tác dụng từng cột, kiểu dữ liệu và gợi ý Enum.
- **Dòng 3+ (Row 2+):** Dữ liệu thực tế.

### Quy ước ký hiệu & Enum trong Source Code
- Toàn bộ Enum định danh nằm tập trung tại [src/AOPrivateServer/Config/GameConfigEnums.cs](../src/AOPrivateServer/Config/GameConfigEnums.cs) (`AoGender`, `AoItemCategory`, `AoEnhanceFeedKind`, `AoInventoryPlace`, `AoStorageKind`, `AoSkillEffectKind`, `AoDungeonUnlockMode`, `AoShopLimitKind`, `AoShopRewardKind`, `AoGachaEntryKind`, `AoRewardType`, `AoLoginBonusType`, `AoSpotKind`, `AoGatherPoolMode`, `AoDropTier`, `AoWealthType`, `AoQuestCategory`, `AoQuestGroup`, `AoQuestType`, `AoQuestState`, `AoQuestStep`, `AoQuestCondKind`, `AoDegreeMissionType`, `AoDegreeMetricKind`, `AoCommissionCycle`, `AoTraitScope`, `AoGatherToolRuleType`, `AoSpawnOverrideAction`, `AoPresentTrigger`, `AoRecipeUnlockMode`, `AoGrowTabKind`, `AoDailyMissionMetricKind`, `AoHuntStatus`, `AoHuntReturnType`, `AoHuntConditionType`, `AoHuntSuccessTier`).
- Ngoài `QuestConfig.csv` (starter override), hệ thống nhiệm vụ Ch.1–3, nhân vật, ủy thác và danh hiệu dùng thêm 5 bảng: `table/QuestChapterPolicy.csv` (`MaxImplementedMainChapter=3`, `MaxImplementedSideChapter=3`), `table/DegreeMissionRules.csv` (bao gồm `DF=63 生態学入門`, `DF=1 新人ぷに狩人`, `DF=51 採取学入門`, `DF=2002..2004`), `table/SideQuestPrerequisite.csv` (khóa thứ tự mở chuỗi Side Quest Ch.1–3 chuẩn OG), `table/CommissionPool.csv` (20 ủy thác Ch.1–2 + 2 ủy thác Ch.3 + Special `900000001..002`), `table/QuestEnemySpawn.csv` (gồm boss Ch.3 & Area 10 `100003003`, `200003005`, `200003008` kèm cột `Level` & `WaveCount` chuẩn OG).
- Hệ thống **Túi đồ (`RCK`) & Kho Học viện (`CON`)** cấu hình qua `table/GlobalConfig.csv` (`RucksackSize=100`, `RuckExpandStep=50`, `RuckExpandCostCole=10`, `RuckExpandMaxCount=28` mở tới 1.500; `ContainerSize=500`, `ContainerExpandStep=100`, `ContainerExpandCostCole=100`, `ContainerExpandMaxCount=25` mở tới 3.000; `ContainerAutoMoveMinChapter=5` tự chuyển nguyên liệu `CATEG=11` về `CON` khi về Học viện sau Chương 5).
- Hệ thống **Quái ngoài map** trong `table/FieldEnemyZone.csv` hỗ trợ cột `OverrideEnemyDF` để ánh xạ các điểm placeholder trong `SpawnList_*.txt` sang đúng chủng loại quái chuẩn OG `areaDetail.json` (vd Area 10 `妖精郷`: `501` インプ, `204` シェリーコート, `1203` アーヴァンク, `13106` でかぷに `上層の主`).
- Hệ thống **Nhiệm vụ Ngày (`デイリー` / Daily Mission)** cấu hình qua `table/DailyMissionCatalog.csv` (`DayOfWeekDF=1..7` Chủ Nhật..Thứ Bảy JST, `MissionNo=0..5`, `AoDailyMissionMetricKind`, `Border`, thưởng tự động gửi vào Hộp Quà `ギフト` khi đạt `NOW >= BDR`).
- Hệ thống **Thám hiểm (`トレジャー` / Treasure Hunt, 6 API `com/hunt/*`)** cấu hình qua `table/TreasureHuntCatalog.csv` (9 tuyến thường trực `101..303` bật sẵn + 10 tuyến Event Suối nước nóng `1001..1010` tắt mặc định `Enabled=false`) cùng `TreasureMaxSlots` & `TreasureTimeScale` trong `table/GlobalConfig.csv`.
- Hệ thống **Tăng trưởng Nhân vật (`キャラ育成`, 10 API `home/grow/*`)** cấu hình qua `table/CharacterGrowthConfig.csv` (`UnlockFoodTutorialEarly=0` giữ đúng khóa OG theo `TutorialManager.GetFlag(52)`, `ExpPotionMultiplier`, `BlazeMateriaMultiplier`, `ExceedStoneCostMultiplier`, `ExceedColeCost`, `EnableMaxLvOverflow`).
- Hệ thống **Cường hóa Trang bị & Nguyên liệu (`強化メニュー`: `装備強化`, `材料強化`, `特性変更`, `品質上限突破`)** cấu hình qua `table/EquipQualityTier.csv` (bậc sao & `LVCAP` 20/30/40/50/60/70/80 chuẩn OG), `table/EquipEnhanceFeed.csv` (EXP dầu cường hóa `51/52/53/55` & phôi trang bị), cùng các tham số trong `table/GlobalConfig.csv` (`QualityExpCoef*`, `ForgeEtherPerFeedLv`, `RespireEtherDivisor/Base`, `OverwriteSpoonMultiplier`, `OverwriteEtherBase/PerPoint`, `LimitFlood*` dùng `WealthDF=86 リミットフラッド`).
- Hệ thống **Kinh tế, Gacha 41 Playable Charas, Login Bonus, Fairy Pick, Restore, Battle Revive & Profile Edit (GĐ 1)** cấu hình qua `table/ShopCategory.csv` (12 tab OG `master/shop.json`), `table/ShopCatalog.csv` (`Item`/`Wealth`/`Pack`, kiểm tiền & giới hạn `Once`/`Daily`/`Monthly`; đã ẩn `ShopDF=901 妖精チケット` theo JP `v3.15.3` và mở bán `ShopDF=204 10510001 妖精の粉` ở tab `2 アイテム`), `table/GachaBanner.csv` (`10000` tutorial + 4 banner thường trực), `table/GachaPool.csv` (đủ 39 đồng đội Playable + Hero `1/2` = **41/41 Playable Charas** + toàn bộ trang bị chế tạo được `RSP != []` chuẩn OG; trùng nhân vật đổi thành Kẹo Giới hạn `chara.EXC`; cờ `UnlockGachaEquipRecipeOnKeep=1` trong `table/GlobalConfig.csv` tự mở công thức khi quay ra trang bị có `RSP != []`), `table/LoginBonus.csv` (chu kỳ 7 ngày tự gửi quà 1:1 vào Hộp Quà sau Tutorial; Ngày 3 thưởng `10510001 妖精の粉×2`), `table/FairyPickConfig.csv` (lưu ý `妖精にお願い` bị tắt trong APK JP `v3.15.3`), `table/RestoreRule.csv` (ghi đè tùy chọn trên `item.json RST.MN`), và `HardModeUnlockChapter=21` trong `table/QuestChapterPolicy.csv` (khóa danh hiệu `DF=1001` trên `Profile.TTLS`).
- Hệ thống **Drop quái & Dungeon**: `table/EnemyDropPool.csv` dùng cột `ForceRareChest` (`0/1`) tách biệt Boss thực sự (`3112`, `200002012`, `900000001..002`) khỏi quái biến thể quest (`bBoss=1`); `table/DungeonConfig.csv` áp dụng **Default-Deny** (mọi `DungeonID` chưa khai báo đều bị chặn `ERR=1 + POP`) và dùng `Enabled` + `UnlockMode` (`AoDungeonUnlockMode`: `None=0`, `QuestCleared=1`, `QuestOrderedOrCleared=2`) + `UnlockQuestDF` + `LockedMessage` để chặn sạch cả Albus (`10001 ゴブリンの巣穴`, `10002 花の妖精郷`) lẫn Fairy Land (`100001 煌めく小山`, `100002 黄金の果樹園`, `100003 キノコの大地`) cho đến khi hoàn thiện hệ thống sinh map Dungeon / Event.
- Hệ thống công thức giả kim khởi đầu với 3 công thức gốc trong `table/StarterRecipe.csv` (`10350001` `ぷにボール`, `10490001` `ヒーリングサルブ`, `20090001` `ウッドメイス`), các công thức còn lại trong `item.json` tự động mở khóa khi thu thập đủ nguyên liệu thành phần (`RecipeUnlockMode` trong `table/GlobalConfig.csv`). Các tham số Điều chế (`調合` — `AlchemyNextExpMultiplier=20`, `AlchemyUseMasterExp/EtherCost`, `AlchemySpoonMultiplier=1`, `AlchemyGreatSuccessRate=20` & mốc thưởng `+15/+10/+5`, `AlchemyEnableTraitRankUp/Combo`) và hiệu ứng bị động cuối trận `AoSkillEffectKind` (`BattleExpUp=181`, `StealEther=117`, `TreasureAdd=118`) cấu hình trong `table/GlobalConfig.csv`.
- Bạn có thể nhập **tên Enum** (vd `Normal`, `Rare`, `WeaponRight`, `Main`, `Ordering`, `Container`/`CON`) hoặc **mã số** tương ứng trong file `.csv` — parser đều nhận và kiểm lỗi ngay khi reload.
- Tra cứu nhanh toàn bộ bảng quy chiếu Enum trong Excel tại [`table/EnumReference.csv`](./table/EnumReference.csv).
- **Cột `//` (ẩn/tắt dòng tạm thời):** Gõ `//`, `#`, `x` vào ô đầu tiên (`//`) để tắt dòng mà không cần xóa dữ liệu.
- **Danh sách (`|`) & Cặp giá trị (`=`):** Ví dụ `3101|401|301`, `1=35|2=45|3=20`, `50010001=1=50=0`.

---

## 2. Quy trình CSV -> Auto-Compile `game_config.json` -> Runtime & Hot-Reload

1. **Khi khởi động / Reload:** Nếu `config/table/` tồn tại, Server đọc `.csv`, kiểm tra hợp lệ bằng Enum trong C#, rồi **tự động biên dịch ra `config/compiled/game_config.json`** (đã `.gitignore`, có đủ tên Enum dễ đọc).
2. **Khi deploy chỉ kèm JSON (tùy chọn):** Nếu không mang theo `config/table/`, Server tự động nạp trực tiếp từ `config/compiled/game_config.json`. Còn nếu deploy kèm thư mục `config/table/` như mặc định, người dùng vẫn sửa CSV trực tiếp được.
3. **Auto Hot-Reload:** Khi `AutoReloadConfig=true`, bấm Save (Ctrl+S) một file `.csv` -> `FileSystemWatcher` (debounce 500ms) tự reload và biên dịch lại `game_config.json`. Nếu file CSV có lỗi (sai kiểu số hoặc sai Enum), server báo lỗi trong log và **giữ nguyên snapshot hợp lệ trước đó**.
4. **Thủ công:** Bấm **`Reload CSV`** trên Launcher hoặc gọi `POST /admin/reload-config`.

---

## 3. Đồng bộ MasterData Client + Server (`master_override/`) & Đường dẫn Đa Máy

- Sửa `config/master_override/*.csv` (bỏ `//` ở dòng cần sửa) rồi bấm **`Sync Master -> Client`** trên Launcher (hoặc chạy `python scripts/sync_master_csv.py --reload-url http://127.0.0.1:18180/admin/reload-config`) để đóng gói vào `CustomBundles/`.
- **Đường dẫn chạy trên máy khác:** `appsettings.json` chỉ dùng đường dẫn tương đối (`config`, `CustomBundles`, `data/...`). Để trỏ kho `Caches` / `atelier_online_data_unpack` ở ổ đĩa khác trên máy bạn, copy `src/AOPrivateServer/appsettings.Local.example.json` thành **`appsettings.Local.json`** (tự động ignore khỏi Git) rồi điền đường dẫn máy đó.
