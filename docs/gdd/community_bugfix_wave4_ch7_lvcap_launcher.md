# GDD — Community Bugfix Wave 4 (Ch.7 `ARA.DF` Area Scoping & Restart Room Persistence, Gacha `LVCAP` Sync & 10★/Lv100 Limit Break, Launcher `dumpsys` Live Activity Guard)

- **Status:** `Approved` *(user đã chốt trọn gói **`7A [SKIP] + 8A + 9A + No.10 + P-A`** — dừng sau khi QA `GO` trên nhánh local `Develop`, chưa build patch / commit / push)*
- **Version:** `v1.1`
- **Scale:** `M`
- **Owner:** `prd-online-gd` (Game Designer & OG Systems Analyst)
- **Date:** `2026-12-31`
- **Impacted Roles (Recommended):**
  - `prd-online-dev-server` *(Server C#: `PlayerStateModels.cs`, `FieldService.cs`, `FieldAndDungeonEndpoints.cs`, `DungeonAndVillageService.cs`, `GrowService.cs`, `AlchemyAndShopService.cs`, `PlayerStateStore.cs`; Core C#: `src/AOOfflineServer.Core/Adb/AdbActivityParser.cs`; Launcher Backend: `UniversalEmulatorService.cs`; `SmokeTest` Suites `04/09/20` + Unit tests `AdbActivityParser`)*
  - `prd-online-tester` *(Tier-1 Build/SmokeTest/Unit tests `AdbActivityParser`/Bundle/Updater + Tier-2 Live MuMu E2E cho No.8 Ch.7 `100007004` + No.9 `LVCAP`/10★/SubEquip + No.10 4-state `dumpsys` & real Launcher click-#1 / Recents guard / `WM_CLOSE` + SHA-256 4 file bảo vệ)*
  - `prd-online-qa` *(Thẩm định chéo `GDD ↔ Diff ↔ Bằng chứng Tester`)*
  - *Roles ngủ (`0` token):* `prd-online-dev-client`, `prd-online-artist`, `prd-online-tech-artist`.

---

## 1. Problem / Feature Summary & Scope

### 1.1. Tóm tắt 3 Nhóm Lỗi Cộng đồng Đã Chốt (`8A + 9A + No.10`) & 1 Mục Ngoài Phạm vi (`7A`)
Đợt vá **Community Bugfix Wave 4** xử lý dứt điểm 3 lỗi người chơi báo cáo (Sheet No.8, No.9, No.10) sau khi xác minh chéo đầy đủ 5+3 nguồn OG `v3.15.3`:

1. **Sheet No.7 — Tự động chuyển nguyên liệu từ Túi đồ (`RCK`) về Kho (`CON`) khi về Học viện (`7A` — OUT OF SCOPE / SKIP):**
   - Giữ nguyên hành vi chuẩn OG (`ContainerAutoMoveMinChapter = 5`), **không** chỉnh sửa bất kỳ code hay CSV nào liên quan tới Container/Synthesis.
2. **Sheet No.8 — Sự cố điểm kích hoạt `QuestArea` Ch.7 (`100007004` / `POS=15007`) & rò rỉ `ARA.DF` chéo Area (`8A`):**
   - **Lỗi server #1 (Field `ARA.DF` thiếu lọc Area):** [FieldService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/FieldService.cs#L120-L150) thu thập `activeQuestAreaSpots.Add(a.DF)` cho mọi quest đang `Ordering` mà **không kiểm tra `Area`** từ `MasterQuestCatalog`. Trong `master/quest.json`, cả `248/248` quest có `ARA` đều có `AREA > 0` và có tới **`9` mã `POS` bị tái sử dụng chéo giữa nhiều Area** (điển hình `15003` & `15005` trùng giữa Area 1 `オルビュース` và Area 2 `リブルム` Ch.7 `100007001`/`100007002`). Khi server bơm `GimmickSpotData` sai Area, client (`Game_Gimmick_QuestArea` kế thừa `Game_Gimmick_Base.IsEnable() == true`) kích hoạt collider rỗng với `QuestDFList = null`.
   - **Lỗi server #2 (Nhánh anh em `FieldDungeon` thiếu lọc Area):** [DungeonAndVillageService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/DungeonAndVillageService.cs#L358-L370) (`BuildFieldDungeonPayloadLocked`) có cùng lỗi gom `activeQuestAreaSpots.Add(a.DF)` không đối chiếu `dCfg.ReturnArea` (khác với `PartsProcedural` vốn đã lọc trong `HasActiveDungeonQuestAreaLocked` tại dòng `537`).
   - **Lỗi server #3 (`RoomToArea` mất sau khi restart server):** [PlayerStateStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/PlayerStateStore.cs#L41) lưu `RoomToArea` thuần trong RAM; khi server khởi động lại trong lúc người chơi đang ở Area 2 (`リブルム`), `FieldService.ResolveRoomArea(rid)` (`L52`) không tìm thấy `rid` và âm thầm rơi về **`Area 1`** → `POST /explore/field/Reload` (hoặc `Enter2`) trả `SpawnList_01_001` cho client đang đứng trên Area 2, khiến vòng sáng `POS=15007` (`100007004` tại `SpawnList_02_003.txt:L57` `(274, 0, 10)`) **biến mất hoàn toàn**!
   - **Quirk OG trên APK (Chỉ ghi nhận, KHÔNG sửa APK đợt này):** Khi người chơi hủy quest ngay ngoài Field (`QuestDetailWindow__OnCancelConfirm`, `exportAOJP.c:3988920–3988960`), APK gọi `QuestAcheiveManager__AutoUpdateQuest(false)` nếu `System_MenuManager__IsField() == 1`. Nếu tái hiện độc lập khi test Field `Giveup`, chỉ ghi nhận bằng chứng vào backlog build lại APK tương lai — **không** patch/rebuild APK IL2CPP trong Wave 4.
3. **Sheet No.9 — Nhân vật quay Gacha (`3★/4★/5★`) bị khóa cứng `LVCAP = 20` & Giới hạn Đột phá bị cắt ở `8★ (Lv 80)` (`9A`):**
   - **Lỗi server #1 (`RecruitPlayableCharaLocked`):** Trong [AlchemyAndShopService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/AlchemyAndShopService.cs#L718-L810), cả 2 nhánh đều sai: (a) nhánh nhân vật Gacha thường gán cứng `LVCAP = g.DefaultHeroLvCap` (`20`) dù quay ra `4★/5★`; (b) nhánh nhân vật thuộc `CompanionJoin.csv` khi quay từ Gacha đi thẳng qua `CreateCompanionJoinData` cũng giữ `GRD=2, LVCAP=20` thay vì nhận đúng `initGrade` (`3★/4★`) và `LVCAP = GRD * 10`.
   - **Lỗi server #2 (Lệch trần Limit Break `8★` vs `10★ / Lv 100`):** `master/chara.json` `GROW` chỉ ghi đến `STAR 7` (`CharaMasterLookup.MaxGrade = 8`), nên [GrowService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/GrowService.cs#L100) (`BuildGrowLevelLimit` & `ApplyGrowExceed`) chặn ở `8★ (Lv 80)`, trong khi `HomeEnter` đã gửi `GlobalConfig.HomeLvLimitMax = 10` (`APIHomeEnter__PostProcess` đặt `iLEVEL_CAP = 100`), `ExpTable.csv` có đủ `Lv 1..100`, `chara.json` có **`9` Blaze Arts mở ở `Lv 100`** (`Hero M/F`, `Bergamot`, `Marjoram`, `Hazel`...), và client `GameUtil__GetNeedLimitBreakCount` trả sẵn `10` viên kẹo cho `GRD >= 8`!
   - **Quyết định chốt (`9A`):** Đồng bộ `LVCAP = GRD * 10` cho mọi nhân vật quay từ Gacha (gồm cả Companion quay từ Gacha, đồng thời **bảo toàn Story Companion Join `2★/20`** qua `QuestService.RecruitCompanionForQuestLocked`); mở trần Limit Break lên `10★ (Lv 100)` theo `GlobalConfig.HomeLvLimitMax` qua `GrowService.ResolveMaxGrade(master)` (kẹp an toàn `<= 12` theo trần sprite/animation OG); và bổ sung migration một lần idempotent **`"chara_lvcap_sync_v1"`** chỉ nâng `LVCAP` lên `GRD * 10`, tuyệt đối không bao giờ hạ `LVCAP` cao hơn đã có trên save cũ.
4. **Sheet No.10 — Launcher báo nhầm `"Game is already running (PID xxxx)"` chặn nút PLAY click #1 (`No.10`):**
   - APK gốc (`AndroidManifest.xml`) đăng ký `BOOT_COMPLETED` + `ScheduledNotificationsRestorer`, khiến Android tự khởi chạy tiến trình nền không giao diện (`cch-empty`, có PID trong `pidof`/`ps` nhưng `0` `ActivityRecord`) ngay sau khi khởi động giả lập hoặc sau khi người chơi vuốt đóng game khỏi Recents.
   - [UniversalEmulatorService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/Services/UniversalEmulatorService.cs#L670-L716) (`IsGameRunningAsync`) hiện chỉ kiểm tra `pidof` / `ps`, nên nhận nhầm tiến trình zombie `cch-empty` là game đang mở.
   - **Quyết định chốt (`No.10`):** Tạo parser tĩnh thuần **`AdbActivityParser.HasLiveActivityInDumpsys`** trong `AOOfflineServer.Core` để xác minh `ActivityRecord` còn sống từ `adb shell dumpsys activity activities` (xử lý đủ biến thể Android 7–14), tích hợp vào `UniversalEmulatorService.IsGameRunningAsync` kèm fallback an toàn về `pidof`/`ps` nếu `dumpsys` lỗi hoặc quá giờ.

### 1.2. Phạm vi (In-Scope / Out-of-Scope theo Quyết định `7A + P-A`)
- **In-Scope:** Server C# (`8A`, `9A`), `AOOfflineServer.Core` (`AdbActivityParser`), Launcher Backend (`UniversalEmulatorService`), `SmokeTest` & Unit Test, Live MuMu Tier-2 E2E + Real Launcher test.
- **Out-of-Scope (`7A + P-A`):**
  - **KHÔNG** đụng Container / Auto-Move / Synthesis (`7A`).
  - **KHÔNG** patch hay rebuild APK (`AO_JP_v3.15.3_Offline.apk`, `AO_EN_v3.15.3_Offline.apk`), **KHÔNG** sửa `CustomBundles/`, `Localization.csv`, `GlobalConfig.csv` (`HomeLvLimitMax = 10` đã có sẵn!), hay `CompanionJoin.csv`.
  - **KHÔNG** chạy `build_patch.py` / `build_release.py`, **KHÔNG** `git commit` / `git push` (dừng ngay sau QA `GO` trên `Develop`).

---

## 2. Verified Client-Server Flow & Exact Routes / 0-Based MessagePack Schemas

### 2.1. Exact HTTP Routes (Giữ nguyên 100% chuẩn OG)
| Nhóm | Route OG | Handler |
|---|---|---|
| No.8 Field Room & Reload | `POST /aoserver/nat/api/explore/room/Create`, `/explore/field/Enter`, `/explore/field/Enter2`, `/explore/field/Reload`, `/explore/field/quest2/Giveup` | [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/FieldAndDungeonEndpoints.cs), [QuestAndPartyEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/QuestAndPartyEndpoints.cs) |
| No.8 FieldDungeon | `POST /aoserver/nat/api/explore/dungeon/floor/Create`, `/explore/dungeon/Enter` | [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/FieldAndDungeonEndpoints.cs) |
| No.9 Gacha & Grow | `POST /aoserver/nat/api/home/Enter`, `/home/shop/gacha/{Lot,Lot10,lot/P}`, `/home/grow/chara/Show`, `/home/grow/exceed/{Info,Apply}`, `/home/party/equip/sub/{Info,Choose}` | [AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/AuthAndHomeEndpoints.cs), [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/AlchemyAndShopEndpoints.cs), [GrowEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/GrowEndpoints.cs) |

### 2.2. MessagePack 0-Based Schemas (Khớp 1:1 `dump.cs` / `exportAOJP.c` — KHÔNG đổi Wire Schema)
1. **`ExploreFieldEnter2Request`** (`dump.cs` TypeDefIndex `7443`, [FieldAndDungeonModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/FieldAndDungeonModels.cs#L51-L55)):
   `[Key(0)] long RID`, `[Key(1)] int RNO`.
2. **`ExploreFieldReloadRequest`** (`dump.cs` TypeDefIndex `7450`, [FieldAndDungeonModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/FieldAndDungeonModels.cs#L58-L61)):
   `[Key(0)] long RID`.
3. **`QuestConditionsData`** (`QuestConditions`, `dump.cs` TypeDefIndex `7854`):
   `[Key(0)] int DF`, `[Key(1)] int BDR`, `[Key(2)] int NOW`, `[Key(3)] int QTY`, `[Key(4)] int kind`. *(Lưu ý: `AREA` không truyền trên wire ở `QuestConditions`; `AREA` nằm trong `master/quest.json` và được nạp sẵn tại `MasterQuestCatalog.MasterConditionDef.Area` & `MasterQuestDef.Area`.)*
4. **`GrowExceedResultData : GrowCharaData`** (`dump.cs`, [GrowModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/GrowModels.cs#L66-L100)):
   Lớp cha `GrowCharaData`: `[Key(0)] CharaDetailExactData CH`, `[Key(1)] GrowCharaInfo INFO`, `[Key(2)] FormulaData EXP_COEF`, `[Key(3)] GrowLevelLimit LV_LIMIT` (`[0] MIN_LV`, `[1] MAX_LV`); lớp con `GrowExceedResultData`: `[Key(4)] int SUC`.
5. **`CharaStatusData`** (`CharaStatus`, `dump.cs` TypeDefIndex `7930`):
   `[Key(0)] LV`, `[Key(1)] EXP`, `[Key(2)] GRD`, `[Key(3)] FDM`, `[Key(4)] LVCAP`, `[Key(5)] SEL`.

### 2.3. Bằng chứng Client Flow Gốc (`exportAOJP.c`)
1. **No.8 (`Game_Spawner_Manager__UpdateLatestQuest`, `exportAOJP.c:3717935–3717982`):**
   - Với quest `TYPE == 0x1394 (5012 = AoQuestType.Place)` có `ARA.Length > 0`: client lấy `pos = masterQuest.ARA[0].DF`, kiểm tra `GetGimmickSpot_Pos(pos) != null` (từ `FieldDataPayload.GIM` server trả) **VÀ** `MasterQuestInfo__IsArea(masterQuest, Game_Manager.AreaID) == 1`, rồi mới khởi tạo `QuestArea(POS = pos, questDFs = [quest.DF])`.
   - Khi server bơm `POS` của Area khác vào `GIM` (do lỗi thiếu lọc Area) hoặc rơi về `Area 1` sau restart (do mất `RoomToArea`):
     - Trường hợp bơm nhầm `POS`: `Game_Gimmick_QuestArea` (kế thừa `Game_Gimmick_Base.IsEnable() == true`) kích hoạt collider nhưng `m_clsArea == null` (`GetQuestDFList()` rỗng).
     - Trường hợp mất `RoomToArea` sau restart khi đang ở Area 2: `FieldReload` gửi `GIM` của Area 1 (không có `15007`), khiến `GetGimmickSpot_Pos(15007) == null` → vòng sáng `100007004` hoàn toàn không hiện.
   - **Field `Giveup` Quirk (`QuestDetailWindow__OnCancelConfirm`, `exportAOJP.c:3988920–3988960`):** Trước khi gọi `NetworkManager__QuestGiveup`, nếu `System_MenuManager__IsField() == 1`, client gọi `QuestAcheiveManager__AutoUpdateQuest(false)` (ghi thẳng `m_bAutoUpdateQuest = 0`, `L3976942`).
2. **No.9 (`APIHomeEnter__PostProcess`, `LimitbreakWindow__Init`, `GameUtil__GetNeedLimitBreakCount`):**
   - `APIHomeEnter__PostProcess` (`exportAOJP.c:3441983–3442022`): lưu `GameStateManager.sLimitbreakLimit = API.LV_LIMIT` và đặt **`GameStateManager.iLEVEL_CAP = API.LV_LIMIT.MAX_LV * 10`** (`10 * 10 = 100`).
   - `GameUtil__IsEnableLimitbreak` (`L3566807–3566887`): kiểm tra `TutorialManager.GetFlag(0x33 / 51) == 1` và **`curGrade < GameStateManager.sLimitbreakLimit.MAX_LV`** (`< 10`).
   - `LimitbreakWindow__Init` (`L3840235–3840388`): hiển thị `before` (`curLvCap`) và `after` (`curLvCap + 10`), gọi `TrainingLimitbreakMark__Init` cho sao hiện tại và sao tiếp theo, và gọi `MasterChara__GetParam(master, lvCap, fdm)` (`L3806185–3806380`) — tính theo đường cong liên tục `Formula__GetValue(G, M, R, B, lv)` không hề giới hạn mảng ở Lv 80!
   - `LimitbreakWindow__OnConfirm` (`L3840411–3840478`) & `TrainingStatus` (`L3858654`): gọi **`GameUtil__GetNeedLimitBreakCount(0, charaDf, curGrade)`** (`L3566923–3566976`), hàm duyệt `master.GROW` theo `STAR == curGrade` và có sẵn nhánh mặc định **`return 10;`** cho `curGrade >= 8` (`8→9★` và `9→10★`)!

---

## 3. MasterData / Data-Driven CSV Config, Enum & Implementation Design

### 3.1. CSV Config & Enums (Không cần thay đổi CSV hiện có)
- `config/table/GlobalConfig.csv` **đã có sẵn** `Home,HomeLvLimitMax,10` (`L10`) và `Inventory,SubEquipBaseSlots,5` / `SubEquipBaseGrade,2` (`L29–30`).
- `config/table/CompanionJoin.csv` **giữ nguyên** `InitLv=1, LvCap=20, Grade=2` cho cả `7` đồng đội cốt truyện (`3, 4, 5, 6, 7, 3012, 3013`).
- `config/table/ExpTable.csv` **đã có đủ `Lv 1..100`** (`Lv 100: Min=1,287,541, Max=1,326,487`).
- Không cần thêm bảng CSV hay enum mới (`LoadedTableCount` giữ nguyên `49`).

### 3.2. Server Logic — Sheet No.8 (`ARA.DF` Scoping + Sibling FieldDungeon + Persistent Room/Area)
1. **Shared Helper lọc `ARA.DF` theo Area (`MasterQuestCatalog`):**
   - Trong [FieldService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/FieldService.cs#L120-L150) (`BuildFieldData`):
     - Lấy `var catalog = _master.GetMasterQuestCatalog();`.
     - Khi duyệt `q` (`STT == Ordering`) và từng `a` trong `q.ARA` (`a.DF > 0 && a.NOW < a.BDR`): chỉ thêm `a.DF` vào `activeQuestAreaSpots` nếu khớp Area đích `key`:
       - Tra `catalog.QuestsByDf.TryGetValue(q.DF, out var mq)`:
       - Nếu tìm thấy `mq`: yêu cầu khớp ít nhất một `ma` trong `mq.Ara` có `ma.Df == a.DF && (ma.Area == key || (ma.Area == 0 && (mq.Area == 0 || mq.Area == key)))`, HOẶC (fallback khi `mq.Ara` không chứa `a.DF`) `mq.Area == 0 || mq.Area == key`.
       - Nếu không tìm thấy `mq` trong catalog (quest custom/test): cho qua để không phá test nhân tạo.
     - Hiệu quả: chặn sạch toàn bộ `9` mã `POS` trùng chéo Area (`4001`, `15001`, `15003`, `15004`, `15005`, `15006`, `207001`, `100038002`, `200038002`), đồng thời giữ nguyên `100%` `15007` trên Area 2 (`Ch.7 100007004`), `15003`/`15005` trên Area 2 (`100007001`/`100007002`), và `4001` trên Area 10 (`Ch.5 100005005`).
2. **Sibling Fix trong `FieldDungeon` ([DungeonAndVillageService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/DungeonAndVillageService.cs#L358-L370)):**
   - Trong `BuildFieldDungeonPayloadLocked`: áp dụng đúng cùng quy tắc lọc `a.DF` theo `dCfg.ReturnArea` bằng `catalog = _master.GetMasterQuestCatalog()` (nhất quán `100%` với `HasActiveDungeonQuestAreaLocked` của nhánh `PartsProcedural`).
3. **Bền vững `LastRoomId` & `LastAreaId` qua Server Restart:**
   - **[PlayerStateModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/PlayerStateModels.cs#L61-L99):** Thêm 2 trường persisted lên `PlayerGameState` (mặc định `0`, tương thích hoàn toàn với save cũ chưa có 2 trường này):
     ```csharp
     public long LastRoomId { get; set; }
     public int LastAreaId { get; set; }
     ```
   - **[FieldService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/FieldService.cs#L33-L55):**
     - Trong `CreateRoom(acc, pho, areaId)`: lưu `s.LastRoomId = rid; s.LastAreaId = actualArea;` trước `SaveLocked(acc.Id, s)` (cùng với `_store.RoomToArea[rid] = actualArea;`).
     - Trong `OnEnterField(acc, areaId, isReload)`: khi `!isReload && targetArea > 0`, cập nhật `s.LastAreaId = targetArea;` (để trường hợp đi qua `/explore/field/Enter` không tạo room cũng nhớ Area hiện hành).
     - Nâng cấp `ResolveRoomArea`:
       - Giữ overload `ResolveRoomArea(long rid)` cho tương thích ngược, và thêm **`ResolveRoomArea(PlayerAccount acc, long rid)`** (được gọi từ `FieldAndDungeonEndpoints.cs:156,167` qua `PlayerStateService.ResolveRoomArea(account, parsed?.RID ?? 0)`):
         1. Nếu `rid > 0 && _store.RoomToArea.TryGetValue(rid, out var cachedArea) && cachedArea > 0` → trả `cachedArea`.
         2. Nếu miss RAM (sau restart server): khóa `GetPlayerLock(acc.Id)` → nạp `s = _store.GetOrLoadLocked(acc)`:
            - Nếu `rid > 0 && s.LastRoomId == rid && s.LastAreaId > 0`: hồi phục cache `_store.RoomToArea[rid] = s.LastAreaId` và trả `s.LastAreaId`.
            - Nếu `rid > 0 && s.LastAreaId > 0` (client giữ room ID từ phiên cũ hơn trước khi nâng cấp): hồi phục cache `_store.RoomToArea[rid] = s.LastAreaId` và trả `s.LastAreaId`.
         3. Nếu `rid <= 0` hoặc chưa từng lưu `LastAreaId > 0` → fallback về `1` (giữ nguyên hành vi cho các test gọi `FieldEnter2(RID=0)`).

### 3.3. Server Logic — Sheet No.9 (`LVCAP = GRD * 10`, `10★ / Lv 100` Limit Break & Migration `"chara_lvcap_sync_v1"`)
1. **`GrowService.ResolveMaxGrade` & Ceiling `10★ (Lv 100)` ([GrowService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/GrowService.cs)):**
   - Thêm helper:
     ```csharp
     internal int ResolveMaxGrade(MasterCharaEntry? master)
     {
         var masterMax = master?.MaxGrade ?? 8;
         var cfgMax = Math.Clamp(_store.Config.Global.HomeLvLimitMax, 1, 12);
         return Math.Max(masterMax, cfgMax);
     }
     ```
     *(Kẹp trần cấu hình `<= 12` theo kết quả Gate #1: atlas `Limit_Break_Mark_02/03` và `LimitbreakDirectionStar` 6+6 hỗ trợ tối đa `12★`; `>= 13` sẽ sinh tên sprite thiếu `Limit_Break_Mark_04`.)*
   - Cập nhật `BuildGrowLevelLimit(int charaDf)` dùng `ResolveMaxGrade(m)` → trả `MIN_LV = 1, MAX_LV = 10` (khi `HomeLvLimitMax = 10`), khớp hoàn toàn với `home/Enter` `LV_LIMIT.MAX_LV = 10`.
   - Cập nhật `ApplyGrowExceed(PlayerAccount acc, int charaDf)`:
     - Dùng `var maxGrd = ResolveMaxGrade(master);`.
     - Khi `mmb.GRD >= maxGrd` → từ chối `ERR = 1` + `POP` (`SRV_MSG_LB_MAX`).
     - Khi đủ điều kiện (`needStones` từ `master?.GetNeedLimitBreakCount(mmb.GRD) ?? 10` = `10` cho `GRD 7, 8, 9`):
       ```csharp
       mmb.GRD++;
       mmb.LVCAP = Math.Min(maxGrd * 10, Math.Max(mmb.LVCAP + 10, mmb.GRD * 10));
       ```
       *(Ví dụ: `7★/70 → 8★/80 → 9★/90 → 10★/100`; đồng đội cũ `2★/30 → 3★/40` vẫn tăng `+10` hợp lý và không vượt `maxGrd * 10`.)*
   - Cập nhật `Suite04_LegacyMigrationAndGrow.cs:183,193`: sửa kỳ vọng `LV_LIMIT.MAX_LV == 8` → **`10`**.
2. **Đồng bộ `LVCAP = GRD * 10` khi quay Gacha ([AlchemyAndShopService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/AlchemyAndShopService.cs#L710-L815)):**
   - Trong `RecruitPlayableCharaLocked(PlayerGameState s, int charaDf, int initGrade)`:
     - Tính chung `var maxGrd = _grow.ResolveMaxGrade(master);` và `var gachaGrade = Math.Clamp(initGrade > 0 ? initGrade : g.DefaultHeroGrade, 2, maxGrd);`.
     - **Nhánh Companion (`snap.CompanionJoins.ContainsKey(charaDf)`):** Vẫn gọi `StarterStateBuilder.CreateCompanionJoinData(...)` để lấy đúng trang bị tân thủ `30029999` + vũ khí riêng từ `CompanionJoin.csv`, sau đó nâng theo kết quả Gacha:
       ```csharp
       joined.Value.Member.GRD = Math.Max(joined.Value.Member.GRD, gachaGrade);
       joined.Value.Member.LVCAP = Math.Clamp(
           Math.Max(joined.Value.Member.LVCAP, joined.Value.Member.GRD * 10),
           g.DefaultHeroLvCap,
           maxGrd * 10);
       ```
       *(Trong khi đó `QuestService.RecruitCompanionForQuestLocked` khi đồng đội gia nhập qua cốt truyện KHÔNG đi qua hàm này → giữ nguyên chuẩn OG `2★ / LVCAP 20`!)*
     - **Nhánh Gacha thường (không có trong `CompanionJoin.csv`):**
       - `GRD = gachaGrade`,
       - `LVCAP = Math.Clamp(gachaGrade * 10, g.DefaultHeroLvCap, maxGrd * 10)` (`3★ → 30`, `4★ → 40`, `5★ → 50`).
3. **Migration một lần idempotent `"chara_lvcap_sync_v1"`:**
   - Trong [PlayerStateStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/PlayerStateStore.cs#L321-L325) (`CreateInitialState`): thêm `starter.AppliedMigrations.Add("chara_lvcap_sync_v1");`.
   - Trong [GrowService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/GrowService.cs#L519-L522) (`ReconcileOnLoadLocked`):
     ```csharp
     internal bool ReconcileOnLoadLocked(PlayerAccount acc, PlayerGameState loaded)
     {
         var changed = EnsureAllMembersBlazeArtsLocked(loaded);
         loaded.AppliedMigrations ??= [];
         if (!loaded.AppliedMigrations.Contains("chara_lvcap_sync_v1"))
         {
             var lookup = _master.GetCharaMasterLookup();
             foreach (var mmb in loaded.Party.MMB ?? [])
             {
                 if (mmb is null) continue;
                 lookup.CharasByDf.TryGetValue(mmb.DF, out var master);
                 var maxGrd = ResolveMaxGrade(master);
                 var syncedCap = Math.Clamp(mmb.GRD * 10, _store.Config.Global.DefaultHeroLvCap, maxGrd * 10);
                 if (mmb.LVCAP < syncedCap)
                 {
                     mmb.LVCAP = syncedCap;
                     changed = true;
                 }
             }
             loaded.AppliedMigrations.Add("chara_lvcap_sync_v1");
             changed = true;
         }
         return changed;
     }
     ```
     - **Bất biến bắt buộc:** Chỉ nâng (`if (mmb.LVCAP < syncedCap)`), **TUYỆT ĐỐI không hạ `LVCAP`** (bảo vệ Sorel/Cresson `2★/30` hoặc acc test `LVCAP=99`), và **KHÔNG gọi `SyncLevelFromExp`** trong migration (tránh làm tụt `LV` trên các save có `EXP` thủ công).
     - **Lưu ý thứ tự Reconcile sẵn có:** `EquipmentService.ReconcileOnLoadLocked` (`EquipmentService.cs:820`) chạy `StarterStateBuilder.SyncLevelFromExp(mmb, snap)` trước `GrowService.ReconcileOnLoadLocked` trên mọi lần load (khớp `Suite04_LegacyMigrationAndGrow.cs:79` khi seed `EXP = minExp(LV)` cho save cấp cao); `GrowService` giữ nguyên `LV/EXP` mà **không** chỉnh sửa `EquipmentService.cs:820`.
4. **Xác nhận `GetSubSlotLimit(grade)` (Gate #1):** Giữ nguyên `5 + Math.Max(0, grade - 2)` (`GRD 8→11, 9→12, 10→13`) — client hỗ trợ native lên tới `20` ô có cuộn dọc (chi tiết §4.1).

### 3.4. Core & Launcher Logic — Sheet No.10 (`AdbActivityParser` & `IsGameRunningAsync`)
1. **Pure Static Parser trong `AOOfflineServer.Core` (`src/AOOfflineServer.Core/Adb/AdbActivityParser.cs`):**
   - Namespace: `AOOfflineServer.Core.Adb` (để cả `AOOfflineServer.Launcher` lẫn `AOOfflineServer.SmokeTest` tham chiếu trực tiếp mà không phụ thuộc WinForms).
   - Chữ ký công khai:
     - `public static bool HasLiveActivityInDumpsys(string? dumpsysOutput, string packageName)`
     - `public static bool LooksLikeValidActivitiesDump(string? dumpsysOutput)` *(xác nhận output `dumpsys` hợp lệ để phân biệt với lỗi lệnh/timeout cần fallback `pidof`/`ps`)*
   - **Quy tắc phân tích chính xác cho Android 7–14:**
     1. Nếu `string.IsNullOrWhiteSpace(dumpsysOutput)` hoặc `string.IsNullOrWhiteSpace(packageName)` → trả `false`.
     2. Tạo token định danh gói chặt: `var pkgToken = " " + packageName.Trim() + "/";` (khoảng trắng đứng trước + `/` ngay sau → chặn hoàn toàn khớp nhầm tiền tố/hậu tố như `jp.nhnpa.SJAO2/` hoặc `com.test.jp.nhnpa.SJAO/`).
     3. Duyệt từng dòng (`\n`, `Trim()`):
        - Bỏ qua dòng không chứa `"ActivityRecord{"` (`Ordinal`) hoặc không chứa `pkgToken` (`Ordinal`).
        - **Bỏ qua dòng con trỏ lịch sử không bảo đảm còn sống:** các dòng sau khi `TrimStart()` bắt đầu bằng `"mLastPausedActivity"`, `"mLastReportedActivity"`, `"mPreviousProcess"` (`OrdinalIgnoreCase`).
        - **Loại bỏ Activity đang đóng / đã hủy (`finishing=true`):** bất kỳ dòng nào chứa `" f}"` hoặc `" f}}"` (`Ordinal`, ví dụ `ActivityRecord{abc u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t42 f}}`).
        - Nếu còn lại ít nhất 1 dòng khớp (gồm cả `* Hist #0: ActivityRecord{...}` Android 7–10, `* Hist  #0: ActivityRecord{...}` hai dấu cách Android 11–14, `mResumedActivity: ActivityRecord{...}`, `topResumedActivity=ActivityRecord{...}`, `ResumedActivity: ActivityRecord{...}`): trả **`true`**.
     4. Hết toàn bộ các dòng không có `ActivityRecord` còn sống nào → trả **`false`**.
   - `LooksLikeValidActivitiesDump(string? dumpsysOutput)`: trả `true` nếu không rỗng và chứa ít nhất một dấu hiệu của `dumpsys activity activities` (`"ACTIVITY MANAGER"`, `"Display #"`, `"Stack #"`, `"Task{"`, `"TaskRecord{"`, `"Hist "`, `"mResumedActivity"`, `"topResumedActivity"`, `"ResumedActivity"`).
2. **Nâng cấp `UniversalEmulatorService.IsGameRunningAsync` ([UniversalEmulatorService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/Services/UniversalEmulatorService.cs#L670-L716)):**
   - **Bước 1 (Nhanh):** Dùng `pidof` (fallback `ps` cho Android 6) lấy `pid`. Nếu không tìm thấy `pid > 0` → trả ngay `(false, 0)` (không tốn lệnh `dumpsys`).
   - **Bước 2 (Xác minh Activity sống):** Khi có `pid > 0`, gọi `adb -s {serial} shell dumpsys activity activities` (`timeoutMs: 4000`, `attachToJob: IsBundledAdb(adbPath)`):
     - Nếu `dumpRes.ExitCode == 0 && AdbActivityParser.LooksLikeValidActivitiesDump(dumpRes.StdOut)`:
       - Nếu `AdbActivityParser.HasLiveActivityInDumpsys(dumpRes.StdOut, packageName)` == `true` → trả **`(true, pid)`** (game thật sự đang mở foreground hoặc đang thu nhỏ trong Recents).
       - Ngược lại → trả **`(false, 0)`** (tiến trình nền `BOOT_COMPLETED` / `cch-empty` không có Activity, cho phép Launcher khởi chạy game ngay cú click #1!).
     - **Safe Fallback:** Nếu `dumpsys` lỗi (`ExitCode != 0`), timeout, hoặc trả output không hợp lệ → trả **`(true, pid)`** (fallback an toàn về kết quả `pidof`/`ps` cũ).

---

## 4. Client Caller, NGUI Buffer, Gate #1 UI-Bound Audit & OG Quirk Check

### 4.1. CRITICAL Gate #1 Audit — `GRD = 9..10` Stars & `SEL` Sub-Equip Cap (`PASS — 100% NATIVE, ZERO CLIENT CRASH`)

| Hạng mục kiểm chứng Gate #1 | Kết quả Xác minh từ `exportAOJP.c` + `AssetRipperExportFinal` | Kết luận |
|---|---|---|
| **1. Sprite Atlas Sao Limit Break (`01_Common.prefab`, `UI_Chara_LimitBreak_Root.prefab`)** | Tồn tại đủ 3 sprite: `Limit_Break_Mark_01` (item), **`Limit_Break_Mark_02`** (sao nhân vật Bậc 1: `1★–6★`), và **`Limit_Break_Mark_03`** (sao nhân vật Bậc 2: `7★–12★`). | **AN TOÀN tới `12★`** (`>= 13★` mới vượt sang `Limit_Break_Mark_04` không tồn tại → server kẹp `HomeLvLimitMax <= 12`). |
| **2. Công thức chọn Sprite `GameUtil__GetLimitBreakSpriteName` (`exportAOJP.c:3566891–3566919`)** | `id = Max(0, CeilToInt(((grd - 1) - idx) / 6)) + 2` (chia nguyên). Tại `GRD=9`: `idx 0..2 → 03`, `3..5 → 02`; tại `GRD=10`: `idx 0..3 → 03`, `4..5 → 02`; hợp lệ đến `GRD=12`. | **AN TOÀN 100% (`9★` & `10★`).** |
| **3. Màn hình Limit Break & Status (`TrainingLimitbreakMark__Create`, `L3856640–3856760`)** | Chỉ tạo tối đa `Min(6, grd)` icon vào lưới 6 ô, rồi dùng `i % 6` phủ sao Bậc 2 (`03`) đè lên sao Bậc 1 (`02`) từ trái sang phải. | **AN TOÀN 100%** — luôn gọn đúng 6 ô, 0 tràn khung, 0 tràn mảng. |
| **4. Animation Đột phá (`LimitbreakDirectionManager__Init/Play/OnAddStar`, `L3839166–3839588`, `UI_Chara_LimitBreak_Root.prefab`)** | Prefab có **2 lưới sao động** (`Limit_Break_Mark_Grid_Anm` cho `1..6★` + `Limit_Break_Mark_Grid_7_Anm` cho `7..12★`), đều gọi `Init(6)` (`6 + 6 = 12★`). `Play` & `OnAddStar` truyền `grd` cho hàng 1 và `grd - 6` cho hàng 2 (`8→2, 9→3, 10→4 <= 6`). | **AN TOÀN 100% (`7→8→9→10★`)** — thiết kế gốc của OG vốn dành cho tối đa `12★`. |
| **5. Màn Đội hình & Thám hiểm (`PartyEditFormationChara__SetLimitbreak` `L3662836`, `TreasureMemberInfo__SetLimitbreak` `L3866556`, `LimitBreakMark__InitChara` `L3840089`)** | `PartyEdit` & `Treasure` dùng `Max(grd, 6)` + `i % 6` + `GetLimitBreakSpriteName`; `LimitBreakMark__InitChara` (`L3582567`) được gọi cố định với `starNum = 6` và truyền `iLEVEL_CAP / 10` (`= 10`). | **AN TOÀN 100%.** |
| **6. Chỉ số nhân vật tại `Lv 90 / Lv 100` (`MasterChara__GetParam`, `L3806185–3806380` & `Formula__GetValue`, `L3362209`)** | Tính toán bằng công thức liên tục `floor(B + (lv / R)^G * (M - B))` trên `SPEC` (`chara.json`), không tra bảng cố định; `ExpTable.csv` đã có sẵn `Lv 1..100`; `9` Blaze Arts mở tại `Lv 100`. | **AN TOÀN 100%.** |
| **7. Ô Trang bị Phụ `CharaStatusData.SEL` (`EquipmentList__InitSub`, `L3634885–3635085`; `EquipmentFavDetailSub__Init`, `L3630990`; `UI_Equipment_Root.prefab`)** | `EquipmentList__InitSub` gán `m_sSubEquipMaxNum.text = SEL.ToString()` và duyệt `0..SEL-1`, tự gọi `Util.InstantiateInChildren(m_sSubPrefab, m_sSubGrid)` động vào `UIGrid (maxPerLine=2)` trong **`Sub_Scroll_View` (Vertical ScrollView)**! Prefab gốc đặt mẫu `Sub_Num_Lab` (`ShrinkContent`, `mText="20"`) và `Sub_Total_Num_Lab` (`ResizeFreely`, `mText="20"`). | **AN TOÀN 100% tới ít nhất `20` ô** → `GetSubSlotLimit(grade)` (`GRD 8→11, 9→12, 10→13`) chạy native hoàn hảo, **KHÔNG cần cap giả**! |

- **Ghi chú OG Quirk nhỏ trên badge Limit Break (`GameUtil__IsEnableLimitbreak`, `exportAOJP.c:3566862–3566883`):** Client kiểm badge bằng `Formula.GetValue(HomeEnter.EXP_COEF, grd) - Formula.GetValue(EXP_COEF, grd-1) <= ownedCandies`, còn màn xác nhận & tiêu hao thực tế (`LimitbreakWindow__OnConfirm`, `L3840452`) gọi đúng `GameUtil__GetNeedLimitBreakCount` (`10` viên/mốc). Giữ nguyên `HomeExpCoef` hiện hành, không can thiệp ngoài phạm vi Wave 4.

### 4.2. Client Caller `null` vs `[]`, Cache & Packaging Check
- **`FieldEnterResponse` / `FieldReloadResponse`:** `API.SPT`, `API.GIM`, `API.ENS`, `API.NPC` luôn non-null (`[]`), `API.EXPR` non-null (`""`).
- **`GrowExceedResultResponse`:** Khi `ERR == 0`, `API`, `API.CH`, `API.CH.STT`, `API.LV_LIMIT`, `WTH`, `PTY` luôn non-null; khi `ERR == 1` (từ chối vượt trần `11★` hoặc thiếu kẹo), trả `API = null` + `POP` không rỗng (`ACT="CLOSE"`).
- **`Relaunch #2` & Cache:** Không đụng APK, `CustomBundles/`, `version.dat`, Banner URL, hay `Localization.csv`. Cả 4 file bảo vệ giữ nguyên SHA-256 tuyệt đối (`P-A`).

---

## 5. OG Data Provenance Matrix (Zero Fabrication)

### 5.1. `[Xác minh OG]` — Dữ liệu & Logic Trích xuất Trực tiếp từ 5+3 Nguồn Gốc

| Hạng mục | Nội dung Xác minh OG | Nguồn Trích dẫn |
|---|---|---|
| `ARA` quests có `AREA > 0` & 9 `POS` trùng chéo Area | `248/248` quest có `ARA` đều có `AREA > 0`; 9 `POS` trùng chéo Area: `4001` (`[1,2,10]`), `15001` (`[1,2,10]`), `15003` (`[1,2]` gồm Ch.7 `100007002`), `15004` (`[1,2]`), `15005` (`[1,2]` gồm Ch.7 `100007001`), `15006` (`[1,2]`), `207001` (`[5,6]`), `100038002` (`[2,107]`), `200038002` (`[7,107]`) | `atelier_online_data_unpack/public/jp/export/master/quest.json` (`2,471` quests), `SpawnList_{01_001,02_002,02_003}.txt` (`15007` tại `SpawnList_02_003.txt:L57` `(274,0,10)`) |
| Client lọc `QuestArea` theo Area & Field `Giveup` quirk | `Game_Spawner_Manager__UpdateLatestQuest` (`L3717935–3717982`) kiểm `GetGimmickSpot_Pos(ARA[0].DF)` + `MasterQuestInfo__IsArea(mq, AreaID)`; `Game_Gimmick_Base__IsEnable` (`script.json 0x16851E0`); `QuestDetailWindow__OnCancelConfirm` (`L3988920–3988960`) gọi `QuestAcheiveManager__AutoUpdateQuest(false)` khi `IsField() == 1` | `E:\ProjectAO\GhỉraExport\exportAOJP.c`, `tools/dump_arm64/script.json`, `dump.cs` (`Game_Gimmick_QuestArea` TypeDefIndex `4457`) |
| `APIHomeEnter__PostProcess` & Limit Break `10★ / Lv 100` | `iLEVEL_CAP = LV_LIMIT.MAX_LV * 10` (`L3442021`); `GetNeedLimitBreakCount` trả `GROW.STONE` và fallback `return 10;` (`L3566961`); `chara.json` có `9` Blaze Arts mở tại `Lv 100` (`DF=1,2,1002,1003,3006...`) | `exportAOJP.c` (`L3441942`, `L3566923`, `L3840235`), `master/chara.json` |
| Gate #1: Sao `7..12★` & SubEquip `SEL` tới `20` ô | `Limit_Break_Mark_02/03` + `GetLimitBreakSpriteName` (`(grd-1-idx)/6`) + `TrainingLimitbreakMark__Create` (`i % 6`) + `LimitbreakDirectionStar` `6+6=12★`; `EquipmentList__InitSub` (`L3634885–3635085`) + `UI_Equipment_Root.prefab` (`Sub_Scroll_View`, `mText="20"`) | `exportAOJP.c`, `AssetRipperExportFinal/.../{01_Common,UI_CharaTraining_Root,UI_Chara_LimitBreak_Root,UI_Equipment_Root}.prefab` |
| APK `BOOT_COMPLETED` / `ScheduledNotificationsRestorer` | OG APK `AndroidManifest.xml` chứa `BOOT_COMPLETED` & `ScheduledNotificationsRestorer` sinh tiến trình nền `cch-empty` không có `ActivityRecord` | `E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk` (`AndroidManifest.xml`) |

### 5.2. `[Thiếu Data OG / Server-Only]` — Đã Chốt bởi Người dùng (`7A + 8A + 9A + No.10 + P-A`)

| Hạng mục Server / Launcher | Quyết định Đã Chốt | Chi tiết Ràng buộc |
|---|---|---|
| **No.7 Container Auto-Move** | **✅ `7A` (SKIP / OUT OF SCOPE)** | Giữ nguyên chuẩn OG (`ContainerAutoMoveMinChapter = 5`). |
| **No.8 Ch.7 `ARA.DF` & Restart Persistence** | **✅ `8A` (ĐÃ CHỐT)** | Lọc `ARA.DF` theo Area trên cả Field lẫn sibling FieldDungeon + lưu bền vững `LastRoomId`/`LastAreaId` qua restart; **KHÔNG** patch APK IL2CPP nếu Field `Giveup` `AutoUpdateQuest(false)` tái hiện. |
| **No.9 Gacha `LVCAP` & `10★/Lv100` & Migration** | **✅ `9A` (ĐÃ CHỐT)** | `LVCAP = GRD * 10` cho Gacha thường & Companion từ Gacha (giữ Story Join `2★/20`); `ResolveMaxGrade(master)` mở trần `10★ (Lv 100)` qua `HomeLvLimitMax` (kẹp `<= 12`); migration một lần `"chara_lvcap_sync_v1"` chỉ nâng, không hạ `LVCAP`, không đụng `LV/EXP`; giữ `GetSubSlotLimit` native (`13` ô ở `10★`). |
| **No.10 Launcher `dumpsys` Activity Check** | **✅ `No.10` (ĐÃ CHỐT)** | `AdbActivityParser.HasLiveActivityInDumpsys` trong `AOOfflineServer.Core` + nâng cấp `UniversalEmulatorService.IsGameRunningAsync` với fallback an toàn về `pidof`/`ps`. |
| **Phạm vi phát hành** | **✅ `P-A` (ĐÃ CHỐT)** | Dừng sau QA `GO` trên `Develop`; không `build_patch.py`, không `git commit`/`git push`. |

---

## 6. Acceptance Criteria (`AC-01..AC-12`) & Verification Matrix

| ID | Hạng mục | Điều kiện Nghiệm thu Cụ thể | Tầng & Bằng chứng Bắt buộc từ `prd-online-tester` |
|---|---|---|---|
| **AC-01** | **No.8 — Field `ARA.DF` Area Scoping** | Khi người chơi đang nhận Ch.7 `100007001` (`POS=15005, AREA=2`) và `100007002` (`POS=15003, AREA=2`): vào **Area 1** (`オルビュース`) thì `GIM` **KHÔNG** chứa `15003`/`15005`; vào **Area 2** (`リブルム`) thì `GIM` chứa đúng `15003`/`15005`; khi nhận `100007004` (`POS=15007, AREA=2`) vào Area 2 thì `GIM` chứa `15007`; khi nhận Ch.5 `100005005` (`POS=4001, AREA=10`) vào Area 10 vẫn có `4001`, vào Area 1 không rò `4001`. | **Tier 1 (`SmokeTest`):** Assert đủ 4 trường hợp chéo Area (`15003/15005` Area 1 vs Area 2, `15007` Area 2, `4001` Area 10 vs Area 1). |
| **AC-02** | **No.8 — Sibling FieldDungeon `ARA.DF` Scoping** | Trong `DungeonAndVillageService.BuildFieldDungeonPayloadLocked`: khi người chơi nhận quest `ARA` thuộc Area 1 (`15003`/`15005`, `AREA=1`) rồi vào FieldDungeon của Area 2 (`20101`/`20102`, `ReturnArea=2`) thì `GIM` **KHÔNG** chứa `15003`/`15005`; khi nhận quest `ARA` của Area 2 vào đúng FieldDungeon Area 2 thì hiện bình thường. | **Tier 1 (`SmokeTest`):** Gọi `CreateDungeonFloor` + `EnterDungeon` trên FieldDungeon có `SpawnList_*_Dun.txt` chứa `15003`/`15005` với quest Area 1 vs Area 2, assert lọc đúng `ReturnArea`. |
| **AC-03** | **No.8 — Persistent `LastRoomId`/`LastAreaId` qua Server Restart** | Tạo room trên Area 2 (`CreateRoom(areaId=2)` → `rid`), dừng hoàn toàn instance server #1 (xóa sạch RAM `RoomToArea`), khởi động lại server #2 trên cùng DB, gọi `POST /explore/field/Reload` (và `Enter2`) với `RID = rid`: server phục hồi đúng **`Area 2`** (`リブルム`) và trả đầy đủ `GIM` chứa `POS=15007` (khi `100007004` đang `Ordering`), KHÔNG rơi về Area 1. | **Tier 1 (`SmokeTest` 2-instance restart test):** Dừng `app1`, mở `app2` cùng file SQLite, gửi `FieldReload(RID=rid)` & `FieldEnter2(RID=rid)`, assert `SPT/GIM` thuộc Area 2 và có `POS == 15007`. |
| **AC-04** | **No.8 — Live MuMu Tier-2 E2E Ch.7 `100007004` & Field `Giveup`** | Trên MuMu 12 (DB clone cô lập): **(a)** Luồng bình thường vào Area 2 `リブルム` → vòng sáng `15007` hiện tại `(274, 0, 10)`, kích hoạt & hoàn thành `100007004`; **(b)** Luồng restart server giữa Field → `FieldReload` vẫn giữ Area 2 & `15007`; **(c)** Quan sát thực tế luồng Field `Giveup` (`AutoUpdateQuest(false)` OG quirk) và ghi nhận kết quả trung thực (KHÔNG patch APK). | **Tier 2 (MuMu Live E2E):** Chuỗi PNG chứng minh `15007` & clear `100007004` (normal + post-restart reload), log server xác nhận `FieldReload` trả Area 2 `GIM` chứa `15007`, ghi chú quan sát Field `Giveup`, `AUDIT_EXIT=0`. |
| **AC-05** | **No.9 — Gacha `LVCAP = GRD * 10` (Thường & Companion) + Bảo toàn Story Join** | Quay Gacha ra nhân vật thường ở `4★` / `5★` → `GRD=4, LVCAP=40` / `GRD=5, LVCAP=50`; quay Gacha ra Companion trong `CompanionJoin.csv` (vd Sorel `DF=3` ở `3★` hoặc `4★`) → `GRD=3, LVCAP=30` (hoặc `4★/40`) kèm đồ tân thủ `30029999`; trong khi Companion gia nhập qua Story Quest (`200001009` Sorel / `200002003` Cresson) vẫn giữ đúng **`GRD=2, LVCAP=20`**. | **Tier 1 (`SmokeTest` `Suite09` / `Suite20`):** Test deterministically cả 3 nhánh: Gacha non-companion `4★`/`5★`, Gacha companion `3★`, và Story Quest companion join `2★/20`. |
| **AC-06** | **No.9 — Limit Break Ceiling `10★ (Lv 100)` & Reject `11★`** | `home/Enter`, `home/grow/chara/Show`, `home/grow/exceed/Info`, và `home/grow/exceed/Apply` đều trả `LV_LIMIT.MAX_LV == 10`. Nhân vật đột phá liên tiếp `7→8★ (LVCAP=80, SEL=11)`, `8→9★ (LVCAP=90, SEL=12)`, `9→10★ (LVCAP=100, SEL=13)` đều thành công (`SUC=1`, trừ `10` kẹo/lần); gọi tiếp ở `10★` bị từ chối `ERR == 1` kèm `POP` (`これ以上限界突破できません。`); `Suite04` PASS với `MAX_LV == 10`. | **Tier 1 (`SmokeTest` `Suite04` + `Suite20`):** Assert đủ chuỗi `7→8→9→10★` (`LVCAP=80/90/100`, `SEL=11/12/13`, trừ `10` kẹo/mốc) và từ chối `10→11★` (`ERR=1`, `POP != null`). |
| **AC-07** | **No.9 — Legacy Save Migration `"chara_lvcap_sync_v1"`** | Nạp save cũ có: (a) Gacha `4★/LVCAP 20` & `5★/LVCAP 20` → tự nâng thành `40` & `50`; (b) Sorel/Cresson `2★/LVCAP 30` → **giữ nguyên `30`** (KHÔNG hạ); (c) nhân vật `GRD=7, LV=70, EXP=minExp(70), LVCAP=70` *(khớp `Suite04_LegacyMigrationAndGrow.cs:79` và save người chơi thực tế)* → giữ nguyên `LV=70, EXP=minExp(70), LVCAP=70` mà không sửa `EquipmentService.cs:820`; (d) `AppliedMigrations` được gắn `"chara_lvcap_sync_v1"` và reload lần 2 idempotent; acc New Game có sẵn token này. | **Tier 1 (`SmokeTest`):** Seed DB cũ mô phỏng đủ 4 case (a–d), kiểm kết quả sau lần load #1 & #2, kiểm acc New Game có `"chara_lvcap_sync_v1"`. |
| **AC-08** | **No.9 — Live MuMu Tier-2 E2E (`LVCAP=40/100`, 10★ Stars & SubEquip `SEL=13`)** | Trên MuMu 12 (DB clone cô lập): **(a)** Nhân vật Gacha `4★` / save migrate hiển thị đúng `Lv .../40`; **(b)** Đột phá thực tế trên UI `8→9★` & `9→10★` (`Lv .../100`), sao 2 bậc (`Limit_Break_Mark_03/02`) và animation `6+6` hiển thị sắc nét `0` lỗi/tràn; **(c)** Màn Sub-Equip (`UI_Equipment_Root`) ở `10★` hiển thị đủ `13` ô có cuộn, lắp & tháo thành công ở ô #13 (`0` NRE/freeze). | **Tier 2 (MuMu Live E2E):** Chuỗi PNG rõ nét (`Lv .../40`, Limit Break `8→9→10★` + `Lv .../100`, SubEquip `13` ô & trang bị ô #13), `AUDIT_EXIT=0`. |
| **AC-09** | **No.10 — `AdbActivityParser.HasLiveActivityInDumpsys` Unit Edge Cases** | Unit test đầy đủ cho `AdbActivityParser` trong `AOOfflineServer.Core`: null/empty (`false`), `cch-empty`/`BOOT_COMPLETED` 0 record (`false`), Android 7–10 `* Hist #0:` (`true`), Android 11–14 double-space `* Hist  #0:` (`true`), `mResumedActivity`/`topResumedActivity` (`true`), finishing `" f}"` / `" f}}"` (`false`), `mLastPausedActivity` only (`false`), partial package prefix/suffix `jp.nhnpa.SJAO2/` & `com.foo.jp.nhnpa.SJAO/` (`false`), minimized-in-Recents live `ActivityRecord` (`true`), và `LooksLikeValidActivitiesDump` (`true`/`false`). | **Tier 1 (Unit Test / SmokeTest):** Chạy toàn bộ matrix edge cases trên `AdbActivityParser`, `FAIL == 0`. |
| **AC-10** | **No.10 — Real MuMu 12 `dumpsys` 4-State Check & Safe Fallback** | Kiểm chứng thực tế `UniversalEmulatorService.IsGameRunningAsync` trên MuMu 12 qua 4 trạng thái: **(1)** Force-stopped (`false, 0`); **(2)** Headless background process (`pid > 0`, 0 live `ActivityRecord` → `false, 0`); **(3)** Game đang foreground (`true, pid`); **(4)** Game bấm Home thu nhỏ vào Recents (`true, pid`); kèm kiểm nhánh fallback trả `(true, pid)` khi `dumpsys` lỗi/output không hợp lệ. | **Tier 1/2 (Live MuMu ADB + Harness Test):** Log đầy đủ 4 trạng thái thật trên MuMu 12 kèm mẫu output `dumpsys` thực tế và kết quả fallback. |
| **AC-11** | **No.10 — Real Launcher Click-#1 Launch, Recents Guard & `WM_CLOSE` Cleanup** | Mở Launcher thật trên MuMu 12: **(a)** Click #1 nút `PLAY` khởi chạy game thành công ngay cả khi có tiến trình nền headless (hoặc sau swipe khỏi Recents); **(b)** Khi game đang chạy hoặc thu nhỏ vào Recents, guard chặn mở trùng vẫn hoạt động đúng; **(c)** Đóng Launcher bằng `WM_CLOSE` → **`0` tiến trình sót** (kể cả `adb.exe` nội bộ). | **Tier 2 (Real Launcher Lifecycle Test):** Log & bằng chứng click-#1 launch, Recents active-game guard, và bảng process sau `WM_CLOSE` xác nhận `0` leftover process. |
| **AC-12** | **Build, Full SmokeTest, Adjacent Regressions & `4/4` SHA-256 (`P-A`)** | `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); toàn bộ `AOOfflineServer.SmokeTest` PASS 100% (`FAIL=0, CatchAllCount=0`); hồi quy lân cận sạch (New Game/Tutorial `30029999`/3 công thức/3 ủy thác/Hero `2★/20`, Ch.5 `100005005` `POS=4001`, Gacha dup candy `×10`, Shop/PresentBox/Container không đổi theo `7A`, Field↔Village↔Dungeon); `verify_bundle.py` & `test_hybrid_updater.py` PASS; **`4/4` file bảo vệ giữ nguyên SHA-256** (`ao_private.db`, `base_snapshot_v1.0.0.json.gz`, `AO_JP_v3.15.3_Offline.apk`, `AO_EN_v3.15.3_Offline.apk`); không build patch, không commit/push (`P-A`). | **Tier 1 + Integrity Check:** Output đầy đủ `dotnet build`, `SmokeTest`, `verify_bundle.py`, `test_hybrid_updater.py`, và đối chiếu SHA-256 `4/4` file bảo vệ khớp tuyệt đối. |

---

### Change History
- `2026-12-31` (`v1.0` — `Approved`): Khởi tạo GDD bản đã phê duyệt cho Community Bugfix Wave 4 (`7A [SKIP] + 8A + 9A + No.10 + P-A`) kèm kết quả kiểm toán Gate #1 (`GRD=9..10` sao 2 bậc 6+6 & `SEL` SubEquip động tới 20 ô).
- `2026-12-31` (`v1.1` — `Approved`): Hiệu chỉnh `AC-07 (c)` (`EXP=minExp(70)` khớp `Suite04_LegacyMigrationAndGrow.cs:79` và save thực tế) và bổ sung ghi chú §3.3 về thứ tự chạy sẵn có `EquipmentService.ReconcileOnLoadLocked` (`EquipmentService.cs:820`) chạy `SyncLevelFromExp` trước `GrowService.ReconcileOnLoadLocked`.
