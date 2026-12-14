# Kế Hoạch Bước Kế Tiếp — 12 Mục Fix Lỗi & Hoàn Thiện Tính Năng Chuẩn OG `v3.15.3`

> **Cập nhật lúc:** 2026-12-13  
> **Trạng thái:** **ĐÃ CHỐT KẾ HOẠCH 12 MỤC + 4 QUYẾT ĐỊNH CỦA NGƯỜI DÙNG (CHƯA THỰC THI CODE — DÀNH CHO PHIÊN LÀM VIỆC KẾ TIẾP).**  
> **Save user hiện tại (`ao_private.db`):** `サイファ` (`GEN=2`, Lv 3, Sorel & Anise đã chiêu mộ, đang làm `200001018` `学園長の頼み2` / `迷いの森`, `Field_Fairy DF=32` đã kích hoạt) — **nguyên vẹn, chưa chỉnh sửa**.  
> **Tư liệu RE đã đối chiếu & lưu cache:** Đã kiểm tra đủ **5 nguồn OG JP `v3.15.3`** + lịch sử source `AO`; toàn bộ dữ liệu RE thô nằm sẵn tại `C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/scratch/` (`re_final_1.txt`..`re_final_20.txt`, `re_grow_schemas.txt`, `re_grow_keys.txt`) — phiên kế tiếp đọc lại là có thể bắt tay triển khai ngay.

---

## 4 Quyết định đã chốt (LOCKED BY USER — Bắt buộc tuân thủ 100%)

1. **Mục 6 — Migrate Save cũ `ao_private.db` (`Sorel` & `Anise`):**
   - Tự động migrate Sorel (`DF=3`) & Anise (`DF=4`) đang có trong save `サイファ` sang mặc đồ tân thủ `30029999` (`Tシャツ`) + gỡ mũ/phụ kiện (`HD=0, AC=0, HD_V=0`), **giữ nguyên** đội hình `FRM` hiện tại nếu đã xếp.
   - Mọi đồng đội chiêu mộ mới từ nay trở đi **không** tự gắn vào `FRM` (chỉ thêm vào `MMB` để người chơi tự xếp thủ công).
2. **Mục 5 — Nhãn `"New"` trong Túi đồ & Cống nạp:**
   - Đồng bộ `NEW = 0` trong `INV` (cả vật phẩm tạo mới và auto-migrate `44` item đang dính `NEW = 1` trong `ao_private.db`) giống `tutorialserverdata/PartyInv.json`.
   - **Chỉ đặt `NEW = 1` ở delta `INV_ADD` lúc vừa nhặt** (dùng shallow clone riêng cho `INV_ADD` để **không** làm bẩn `NEW = 0` trên object lưu trong `s.Inventory`), còn `INV` tổng & màn cống nạp `home/quest2/Show` luôn trả `NEW = 0`.
3. **Mục 10 — `キャラ育成` (`home/grow/*`):**
   - Triển khai **đủ 100% 10 API & 4 tab** (`EXP Potion`, `Food`, `Limit Break`, `Blaze Arts`).
   - Giữ đúng khóa OG của tab Food (`TutorialManager.GetFlag(52)` = `0x34` mở theo tiến trình OG) kèm cờ CSV `UnlockFoodTutorialEarly=0` trong `config/table/CharacterGrowthConfig.csv` (chỉ cần đổi sang `1` nếu muốn mở thử sớm).
4. **Mục 12 — Chặn cửa Dungeon `10001` (`ゴブリンの巣穴`):**
   - Áp dụng đồng thời điều kiện mở khóa chuẩn OG (**Chapter 4 Main Quest `100004003` `夢への兆し3`**) + cột CSV `Enabled=0` trong [DungeonConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonConfig.csv).
   - Trả `ERR != 0` kèm `POP` thông báo sạch để chặn vào cho đến khi xây dựng hệ thống sinh map Dungeon.

---

## Bản Thiết kế Thực thi Chi tiết (12 Mục)

---

### Mục 1 — Drop Quái thuộc Nhiệm vụ (Sói cứu Sorel & toàn bộ quái Quest)

- **Nguyên nhân gốc (đối chiếu `enemy.json`, [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs#L66-L131), [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv)):**
  - Các biến thể quái nhiệm vụ (`200001003` sói cứu Sorel, `200001008`, `200001013` sói Anise, `200001016`, `100002003/006`, `100002003/011`, `500003009/011`, `500004005`, `500005003/007/014`...) trong `enemy.json` có `bBoss=1` và để trống `strDesc` (không chứa chuỗi `「...」`).
  - `GetEnemyDropPool(enemyDf, areaId)` chỉ tra `ExactEnemyDf` -> `strDesc` `「...」` -> fallback `GetAreaDrops(areaId)`, làm quái quest rơi thẳng về pool chung của Area 1 (`10310002 折れた棒`).
  - `RollChestTier` ép Rương Vàng (`tier=3`, Q45–75) cho mọi `bBoss == 1`, kể cả quái cốt truyện thường.
- **Thay đổi cần thực thi:**
  - [EnemyMasterLookup.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/EnemyMasterLookup.cs): Thêm bảng `ByKindCat` ánh xạ `(em.Kind, em.Category)` sang loài gốc field tương ứng (`Kind=3, Cat=1` -> `3101`/`3118`, `Kind=1, Cat=1` -> `1101`, `Kind=5` -> `501`, `Kind=19` -> `1901`).
  - [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv) + [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs) + [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs) + [EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv) + [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md):
    - Bổ sung loài gốc còn thiếu (`3118`, `501`, `1901`, `3116`) và chỉnh nhãn chú thích loài khớp `enemy.json`.
    - Thêm cột CSV `ForceRareChest` (`0/1`): đặt `1` **chỉ** cho Boss Field/Raid thực sự (`3112`, `200002012`, `900000001..002`), đặt `0` cho quái biến thể quest cốt truyện (`200001003`, `200001013`...).
  - [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs): Đổi thứ tự tra cứu trong `GetEnemyDropPool`: `ExactEnemyDf` -> `ByKindCat(em.Kind, em.Category)` -> `strDesc` -> `GetAreaDrops`; dùng `ForceRareChest` thay vì `em.IsBoss` trong `RollChestTier`.

---

### Mục 2 — Đơ UI sau Thay đổi Ngoại hình (`キャラエディット`)

- **Nguyên nhân gốc (đối chiếu `CharaEditManager___SendCharaData_m__1` trong `exportAOJP.c`, [AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AuthAndHomeEndpoints.cs#L297-L304)):**
  - `CharaEditManager___SendCharaData_m__1` khóa nút, đóng panel bên rồi đọc `res.API.CH.EQU` và toàn bộ `CharaDetail`.
  - Hiện `home/salon/Choose` chỉ gán `CH.DF` và `CH.MK`, để `EQU`, `SUB`, `ELM`, `STT`, `CD_EQU`, `CD_V`, `BAL` = `null` -> `NullReferenceException` -> treo màn hình Salon.
- **Thay đổi cần thực thi:**
  - [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs): Tạo helper dùng chung `BuildCharaDetailData(PartyMemberData member)` điền đầy đủ các trường non-null chuẩn OG (`DF`, `EQU`, `SUB`, `ELM`, `MK`, `STT`, `CD_EQU`, `CD_V` dài `9`, `BAL`).
  - [AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AuthAndHomeEndpoints.cs): Trong `home/salon/Choose`, trả `API = new SalonChooseApiData { CH = BuildCharaDetailData(hero) }` **kèm** `PTY = s.Party`.

---

### Mục 3 — Triệt để Lỗi Đơ UI Academy (Quest Sorel `200001005` & Mọi Quest Tương tự)

- **Nguyên nhân gốc (đã kiểm toán 55 caller `Util__SetEnableButton(..., false)`, `Academy_Manager`, `QuestTalker`, `Academy_CharaManager`, ADV `SQ_03..08` có `0` voice thiếu cho Ch.1–2):**
  1. [ao_frida_hook.js](file:///e:/PostGitHub/AOPrivateServer/hooks/ao_frida_hook.js) dùng `Memory.writeU32` thô mà không dùng `Memory.patchCode`, nên trình dịch ARM64 `libtcb.so` trên MuMu có thể giữ block cache cũ chứa lệnh `0x1481e1c` (`bl Util__SetEnableButton(Academy, false)`). Đồng thời `Academy_Manager.MenuUpdate` tại `Adventure_End (27)` (`0x147f5d0`) không tự phục hồi `SetEnableButton(Academy, true)`.
  2. Khi đồng đội gia nhập sau trả quest (`200001009` Sorel join), `Academy_CharaManager.CreateModel` (`L3522512`) gọi `GameUtil.ConvertFromCharaDetail(..., Inventory.All)`; thiếu `INV` chứa trang bị mới gây NRE khi `InitLocation(true)` dựng model 3D.
  3. Thiếu tự mở quest phần kế tiếp (Mục 8) gây chu kỳ `UpdateNPC()` hủy/tạo NPC thừa.
- **Thay đổi cần thực thi:**
  - [ao_frida_hook.js](file:///e:/PostGitHub/AOPrivateServer/hooks/ao_frida_hook.js): Chuyển vá bytecode `libil2cpp.so` sang `Memory.patchCode` (fallback `Memory.protect` + `writeU32`) để flush icache/translator cache; **NOP luôn `0x1481e1c`** (`bl Util__SetEnableButton`) trong `Academy_Manager__OnTalkStart`; thêm guard tự phục hồi tại `Academy_Manager__MenuUpdate` (khi rời `Adventure_End` về `Wait` gọi lại `SetEnableButton(Academy, true)` + gỡ cover nếu kẹt) và ghi log xác nhận patch.
  - Phối hợp Mục 8 (auto-start chuỗi quest) và Mục 9 (luôn trả `INV` khi `partyChanged`).
  - **Tầng 2 bắt buộc:** Tái hiện live chuỗi `200001005` (`SQ_04_010` + chọn đáp án) -> `200001006` -> `200001009` trên MuMu 12, kiểm tra `Academy_Manager.m_mainStep` & toàn bộ `34` `UIButton.m_Enabled`.

---

### Mục 4 — Icon Nhặt / Mũi tên trắng + Nút `調べる` ma trước Cổng Học viện

- **Nguyên nhân gốc (đối chiếu `SpawnList_01_001.txt`, `Game_Gimmick_QuestArea`, [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs#L407-L419)):**
  - Điểm `pos=15002` tại `(-74, 0, 15)` ngay trước cổng Học viện là `spotType=12` (`eSpawnerKind.QuestArea`). `ParseSpawnListForArea` đang phát vô điều kiện toàn bộ `26` điểm `QuestArea` vào `FieldData.GIM` -> `Game_Gimmick_QuestArea` tạo collider với `GetQuestDFList()` rỗng -> hiện mũi tên trắng + bàn tay + `調べる` ma. *(Xe ngựa `pos=11052` `kind=14` đã xác minh vô hại).*
- **Thay đổi cần thực thi:**
  - [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs): Tách `spotType == 12` vào `_questAreaTemplateCache[areaId]`; trong `BuildFieldData(areaId, accountId)`, chỉ phát một `GimmickSpotData` `QuestArea` khi người chơi có quest đang chạy (`STT == 3 Ordering`) trỏ đúng tới `ARA.DF` (`pos`) đó trong `areaId` (ví dụ `15001` cho `200001002`, `15004` cho `200001018`).

---

### Mục 5 — Nhãn `"New"` trong Túi đồ & Cống nạp *(THEO QUYẾT ĐỊNH #2)*

- **Nguyên nhân gốc (đối chiếu `ItemBarSubInfo__Init`, `tutorialserverdata/PartyInv.json`, [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs#L543)):**
  - Client hiển thị `"New"` khi `InventoryInfo.NEW > 0` (`[Key(11)]`, `+0x38`) và không tự xóa cờ này; `CreateInventoryItem` đang gán cứng `NEW = 1` (`44` item trong `ao_private.db`).
- **Thay đổi cần thực thi:**
  - [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs):
    - Đổi mặc định `CreateInventoryItem` thành `NEW = 0`.
    - Tạo helper `CloneWithNewFlag(InventoryInfo item, int newFlag = 1)` dùng riêng khi tạo delta `INV_ADD` lúc vừa nhặt / nhận thưởng, bảo đảm object gốc lưu trong `s.Inventory` luôn giữ `NEW = 0` để `INV` tổng và màn cống nạp `home/quest2/Show` luôn trả `NEW = 0`.
    - Trong `GetOrLoadLocked` / `ReconcileStateLocked`: auto-migrate toàn bộ item hiện có trong `ao_private.db` về `NEW = 0`.

---

### Mục 6 — Đồng đội Mới gia nhập *(THEO QUYẾT ĐỊNH #1)*

- **Nguyên nhân gốc (đối chiếu [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs#L677-L681), [CompanionJoin.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/CompanionJoin.csv), `item.json`, `Caches`):**
  - `RecruitCompanionForQuestLocked` đang tự chèn đồng đội mới vào `s.Party.FRM`, và `CompanionJoin.csv` mặc sẵn đồng phục + mũ Học viện thay vì đồ tân thủ `30029999` (`Tシャツ`, `Game/Chara/Body/body9999` có sẵn trong `Caches` `required=1`).
- **Thay đổi cần thực thi:**
  - [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs): Xóa đoạn auto-insert `s.Party.FRM` trong `RecruitCompanionForQuestLocked` (chỉ thêm vào `s.Party.MMB`); bỏ qua tạo item mũ/phụ kiện khi `HeadDf == 0` / `AccessoryDf == 0`, gán `EQU.HD = 0, EQU.AC = 0, HD_V = 0`, `EQU.BD = <uid 30029999>`, giữ nguyên `EQU.WR`.
  - [CompanionJoin.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/CompanionJoin.csv): Cập nhật `HeadDf=0`, `BodyDf=30029999`, `AccessoryDf=0`, `HeadVisible=0` cho các đồng đội (`Sorel`, `Anise`, `Cresson`, `Angelica`...), giữ `WeaponDf` (`20050017`, `20050018`, `20010023`, `20040018`).
  - **Auto-Migrate Save cũ (`GetOrLoadLocked` / `ReconcileStateLocked`):** Với Sorel (`DF=3`) & Anise (`DF=4`) đang có trong `s.Party.MMB` nếu đang mặc đồng phục khởi đầu (`BD` là `30020017`/`30020018` hoặc `HD` là `30010017`/`30010018`), chuyển `EQU.BD` sang item tân thủ `30029999` (`NEW=0`) + đặt `HD=0, AC=0, HD_V=0` (đánh dấu migration một lần để không ghi đè nếu sau này user tự thay đồ khác) và **giữ nguyên `FRM` hiện tại**.

---

### Mục 7 — Quest Cống nạp Đá cho Anise (`200001011`) Tự chọn Nhầm 1 `鉄鉱石` + 1 `うに`

- **Nguyên nhân gốc (đối chiếu `QuestTalker___Delivery_m__1` `L3781474`, `ItemSelectWindow__InitDelivery` `L3833330`, `GameStateManager__ModifyResponseData` `L3555722`, [QuestAndPartyEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/QuestAndPartyEndpoints.cs#L71-L91)):**
  - `QuestTalker` truyền thẳng `InventoryList.get_All(res.INV)` từ `home/quest2/Show` vào `InitDelivery`, hàm này tự chọn sẵn `selectMin` item đầu tiên mà không lọc lại theo `material_id`. Client kỳ vọng **chỉ các item hợp lệ được server trả về trong `INV` của `home/quest2/Show`**, và `ModifyResponseData` dùng `InventoryList.Add` (merge, không ghi đè mất túi).
- **Thay đổi cần thực thi:**
  - [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs): Thêm `BuildDeliverableInventory(string accountId, int questDf)` lọc đúng item thỏa điều kiện `DLV` (`dlv.DF` hoặc `dlv.CATEG` khi `DF==0`, điều kiện phẩm/trait nếu có, `QTY > 0`, `NEW = 0`), trả `null` nếu quest không có `DLV`.
  - [QuestAndPartyEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/QuestAndPartyEndpoints.cs): Trong `HandleQuestShow`, thay `INV = s.Inventory` bằng `INV = stateSvc.BuildDeliverableInventory(account, questDf)`.

---

### Mục 8 — Tự động Mở Popup Nhận Quest Kế tiếp cho Chuỗi nhiều Part

- **Nguyên nhân gốc (đối chiếu `QuestAcheiveManager__QuestPerform_c__Iterator1`, `QuestStartPerform_c__Iterator3`, [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs)):**
  - Client tự bật popup `"Quest START"` ngay sau `"Quest CLEAR"` nếu `ResponseDataCommon.QST` trả quest mới ở `STT == 3 (Ordering), STP == 2 (TryTarget)`.
- **Thay đổi cần thực thi:**
  - [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs): Trong `CompleteQuestLocked`, kiểm tra quest kế tiếp **cùng chuỗi trực tiếp** (`CATEG 2/5`: cùng `(CATEG, CHAPTER, CHARA, QUEST_NO)` và `QUEST_SUB_NO == cur + 1`; `CATEG 1`: cùng `CHAPTER` và `QUEST_NO == cur + 1`). Nếu đủ điều kiện mở khóa, tự chuyển sang `STT = 3, STP = 2`, khởi tạo `COND` + gọi `UpdateGetConditionsFromInventoryLocked`, và đưa vào `changedQuests` (`QST` delta). Giữ `STT = 2 (Orderable)` cho chuỗi độc lập (`QUEST_SUB_NO == 1`), chuyển Chương (`CHAPTER + 1`), và Ủy thác (`CATEG 3/4`).

---

### Mục 9 — Treo Màn Đen khi Mở `パーティ` ngay sau Quest Nhận Anise (`200001016`)

- **Nguyên nhân gốc (đối chiếu `PartyEditMemberInfo__Init`, [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs#L565), [BattleEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/BattleEndpoints.cs)):**
  - `200001016` (`PARTY_IN=4`) hoàn thành trong `FinishBattle`, tạo Anise + trang bị (`1046..1048`) và trả `PTY`, nhưng thiếu `INV` -> `PartyEditMemberInfo__Init` tra ID trang bị trong `Inventory.All` trả `null` -> NRE -> màn đen treo.
- **Thay đổi cần thực thi:**
  - [BattleEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/BattleEndpoints.cs), [QuestAndPartyEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/QuestAndPartyEndpoints.cs), [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs): Luôn trả `INV = s.Inventory` (`NEW = 0`) + `INV_ADD` (clone item mới với `NEW = 1`) + `PTY = s.Party` mỗi khi `partyChanged == true` ở `FinishBattle`, `AchieveQuest`, `DeliverQuest`, `NpcQuestTalk`, và `CompleteExtraQuest`.

---

### Mục 10 — Hoàn thiện Full Hệ thống Tăng trưởng Nhân vật (`キャラ育成` — 10 API `home/grow/*`) *(THEO QUYẾT ĐỊNH #3)*

- **10 API & Schema MessagePack 0-based chuẩn xác (đối chiếu `dump.cs` + `exportAOJP.c` Formatters trong `re_grow_keys.txt`):**
  1. `POST /aoserver/nat/api/home/grow/Info` (`APISimple` -> `ResponseDataCommon`: `PTY`, `WTH`, `INV`)
  2. `POST /aoserver/nat/api/home/grow/chara/Show`:
     - Req: `[0] int DF`
     - Resp `GrowCharaData`: `[0] CharaDetail CH`, `[1] Info{ [0] PowerupInfo EXC{ [0] int DF } } INFO`, `[2] Formula{ [0] double G, [1] int M, [2] int R, [3] int B } EXP_COEF`, `[3] LevelLimit{ [0] int MIN_LV, [1] int MAX_LV } LV_LIMIT`
  3. `POST /aoserver/nat/api/home/grow/potion/Info`:
     - Req: `[0] int DF`
     - Resp `GrowPotion`: `[0] Info{ [0] Status{ [0] int LV, [1] int EXP, [2] int LVCAP } LV } CH`, kèm `INV`
  4. `POST /aoserver/nat/api/home/grow/potion/Apply`:
     - Req: `[0] int DF`, `[1] ItemID[]{ [0] long ID } USE`
     - Resp `PotionResult`: `[0] Data{ [0] int EXP, [1] Param BF, [2] Param AF } INFO` (`Param`: `[0] LV, [1] EXP, [2] LVCAP, [3] THR_L, [4] THR_H`), `[1] CharaDetail CH`, kèm `PTY`, `INV` *(lưu ý: `APIHomeGrowPotionApply.PostProcess` tự xóa các ID trong `USE` khỏi túi cục bộ)*
  5. `POST /aoserver/nat/api/home/grow/food/Info`:
     - Req: `[0] int DF`
     - Resp `FoodInfo`: `[0] Food{ [0] int NO, [1] List<RequestInfo{ [0] int DF, [1] int QTY, [2] int IS_UNLOCK_RCP }> RQ } FDM`, kèm `INV` *(tab Food khóa sau `TutorialManager.GetFlag(52)` = `0x34`)*
  6. `POST /aoserver/nat/api/home/grow/food/Apply`:
     - Req: `[0] int DF`, `[1] ItemID[]{ [0] long ID } FOOD`
     - Resp `FoodResult : FoodInfo` (kế thừa cha trước con): `[0] Food FDM`, `[1] Result{ [0] int SUC } INFO`, `[2] CharaDetail CH`, kèm `PTY`, `INV`
  7. `POST /aoserver/nat/api/home/grow/exceed/Info`:
     - Req: `[0] int DF`
     - Resp `ExceedPrice`: `[0] Formula EXP_COEF`, `[1] LevelLimit{ [0] int MIN_LV, [1] int MAX_LV } LV_LIMIT`
  8. `POST /aoserver/nat/api/home/grow/exceed/Apply`:
     - Req: `[0] int DF`
     - Resp `ExceedResult : GrowCharaData` (kế thừa cha trước con): `[0..3]` base `GrowCharaData`, `[4] int SUC`, kèm `PTY`, `WTH` (trừ Đá giới hạn)
  9. `POST /aoserver/nat/api/home/grow/blazeartsmateria/Info`:
     - Req: `[0] int DF`
     - Resp `GrowBlazeArtsMateria`: `[0] Info{ [0] Status{ [0] int LV, [1] int EXP, [2] int LVCAP } LV, [1] List<BlazeArtsStatus{ [0] DF, [1] EXP, [2] LV, [3] LVCAP, [4] SKILLDF }> BA } CH`, kèm `INV`
  10. `POST /aoserver/nat/api/home/grow/blazeartsmateria/Apply`:
      - Req: `[0] int DF`, `[1] ItemID[]{ [0] long ID } USE`, `[2] int BA`
      - Resp `BlazeMateriaResult`: `[0] GrowBlazeArtsMateria.Info CH`, kèm `PTY`, `WTH`, `INV`
- **File C# Modular & CSV Config cần thêm/cập nhật:**
  - `src/AOPrivateServer/Protocol/GrowModels.cs`
  - `src/AOPrivateServer/Endpoints/GrowEndpoints.cs` + đăng ký vào [AoServerApp.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/AoServerApp.cs)
  - `src/AOPrivateServer/Game/CharaMasterLookup.cs` & `src/AOPrivateServer/Game/PlayerStateService.Grow.cs`: Nạp `master/chara.json` (`FDM` 80 bậc, `GROW` 7 mốc `STONE=10`, `EXC` wealth `6..10`, `SPEC` `Formula` = `Math.Floor(B + Math.Pow((double)lv / R, G) * (M - B))`, `BA`), `master/blaze_arts.json` (`EXP_PT = 100/400/1200/3600`), `master/item.json` (EXP Potions `50010001..003` `VAL=10/100/1000`, Blaze Materia `56010001..003` `VAL=50/125/200`); lưu bền vững `FDM`, `GRW`/`GRD`, `EXC`, `BAL` và auto-migrate save cũ.
  - `config/table/CharacterGrowthConfig.csv` (UTF-8 with BOM, 2 dòng header, cột `//`, gồm `UnlockFoodTutorialEarly=0`, `ExpPotionMultiplier`, `BlazeMateriaMultiplier`, `ExceedStoneCostMultiplier`, `ExceedColeCost`, `EnableMaxLvOverflow`) + cập nhật [GameConfigEnums.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs), [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs), [EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv), [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md).

---

### Mục 11 — Mê cung Rừng Mất Tích (`迷いの森` — Quest `200001018` `学園長の頼み2`)

- **Nguyên nhân gốc (đối chiếu `MapArea_01_001.unity`, `fairyRoute.json`, `Game_MA_MazeHintColl__HitHint` `L3892545`, `version.dat`):**
  - Logic mê cung, `Master/Field/fairyroute`, `Lost_Woods_Map` (`Field_Fairy DF=32`, `ResetDir 1..3`, `Hint 1..10`, 13 `Warp` collider về `ReturnPoint (41.25, 0, 56.175)`), và audio `field_047` đều đã có sẵn.
  - Tuy nhiên 4 bundle FX **`Effect/Particle/fx_field002`**, **`Effect/Particle/fx_field002_2`**, **`Effect/Particle/fx_fairy001`**, **`Effect/Particle/fx_tutorial_fairy`** đều thiếu trong cả `Caches` lẫn `CustomBundles` -> quả cầu sáng của Peppermint tàng hình.
- **Thay đổi cần thực thi:**
  - [build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py): Mở rộng `--only fx` để build 4 bundle UnityFS chuẩn từ prefab particle chạy ổn trong `Caches` (`fx_field005`/`fx_pick001`) với màu sắc vàng-ngọc đặc trưng Peppermint, đúng `m_Name` và `AssetBundle` container path.
  - Chạy `python scripts\build_tutorial_bundles.py --only fx` và `verify_bundle.py --manifest --check-known`.

---

### Mục 12 — Chặn Cửa Dungeon Rừng Albus (`ゴブリンの巣穴` `10001`) *(THEO QUYẾT ĐỊNH #4)*

- **Nguyên nhân gốc (đối chiếu `quest.json`, `dungeonInfo.json`, `Game_Chara_MA_Player_SubDungeonEnter__OnAPI_DungeonInfo` `L3961644`, [DungeonConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonConfig.csv), [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs#L461-L476)):**
  - `ゴブリンの巣穴` (`10001`) mở ở **Main Quest Chapter 4 (`100004003` `夢への兆し3`, `TYPE=5014`)**, hiện chưa có trong `DungeonConfig.csv`.
- **Thay đổi cần thực thi:**
  - [DungeonConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonConfig.csv) + [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs) + [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs) + [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md): Thêm dòng `10001` với `UnlockQuestDf=100004003`, `Enabled=0`, `LockedMessage`.
  - [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs) & [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs): Trong `explore/dungeon/Info`, kiểm tra đồng thời `Enabled == 1` VÀ (`UnlockQuestDf == 0` hoặc đã mở/xong `UnlockQuestDf`). Nếu bị chặn -> trả `ERR != 0` + `POP = [PopupInfo { MSG = ... }]` để `OnAPI_DungeonInfo` hiện thông báo và thoát sạch, không treo.

---

## Kiểm toán Tác động Chéo & Chống Thoái lui (`AGENTS.md §4.8`)

| Khu vực dùng chung | Rủi ro / Tác động tiềm ẩn | Cơ chế Bảo vệ & Hồi quy |
|---|---|---|
| **New Game & Tutorial** | Đổi `NEW=0` mặc định, lọc `QuestArea` Type 12, auto-start chuỗi quest, sửa `CompanionJoin`, thêm `ForceRareChest` | Giữ nguyên `3` công thức tân thủ (`10350001`, `10490001`, `20090001`), `3` ủy thác đầu (`300001001..003`), trang phục tân thủ `30029999`, party `1` người chơi, khay vật phẩm trận `LIM=2` rỗng, và vẫn bật `QuestArea` của các quest đang `Ordering`. |
| **Save cũ `ao_private.db` (`サイファ`)** | Đang ở `200001018`, đã chiêu mộ `Sorel` & `Anise`, `44` item dính `NEW=1`, thiếu trường `BAL/FDM/GRW` | Backup DB trước mọi test; `GetOrLoadLocked`/`Reconcile*` tự đặt `NEW=0`, khởi tạo `BAL` mặc định từ `chara.json`, migrate một lần áo Sorel/Anise sang `30029999` + `HD=0, AC=0, HD_V=0` và **giữ nguyên `FRM`**. |
| **`CustomBundles` & `version.dat`** | Thêm 4 bundle `Effect/Particle/fx_field002`, `fx_field002_2`, `fx_fairy001`, `fx_tutorial_fairy` | Build gia tăng `--only fx` không ảnh hưởng `00_Field_Title`, `fx_aura_*`, ADV voices, SpawnList/MapArea; verify `verify_bundle.py --manifest --check-known` `0` lỗi và toàn bộ voice Ch.1–2 giữ nguyên. |
| **Portable Paths & Hot-Reload CSV** | Thêm `CharacterGrowthConfig.csv`, cập nhật 3 CSV & `GameConfigEnums.cs` | Dùng `AoPathResolver`, compile ra `config/compiled/game_config.json`, hot-reload đầy đủ, không hardcode đường dẫn ổ đĩa. |

---

## Kế hoạch Kiểm chứng 2 Tầng (Chạy ở Phiên Kế tiếp)

1. **Tầng 1 (<5 giây, PASS 100%, `0` Warning/Error):**
   - `dotnet build AOPrivateServer.sln --no-restore`
   - `dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build` (giữ toàn bộ case cũ + thêm assertion cho đủ cả **12 mục**, `CatchAllCount == 0`, gồm cả kiểm tra `INV_ADD` `NEW==1` trong khi `s.Inventory` & `home/quest2/Show` `NEW==0`).
   - `python scripts\build_tutorial_bundles.py --only fx`
   - `python .agents\skills\ao-bundle-builder\scripts\verify_bundle.py --manifest --check-known`
2. **Tầng 2 — Live MuMu Player 12 ([ao_e2e.py](file:///e:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py) + DB Checkpoint tách biệt, luôn backup & khôi phục `ao_private.db`):**
   - **Scenario A:** Salon Edit -> `200001005` (`SQ_04_010` chọn đáp án) -> auto-popup `200001006` -> nhận Sorel (`30029999`, không mũ, không auto-`FRM`) -> cống nạp `200001011` (`2 鉄鉱石`, không `うに`, không `New`) -> mở `パーティ` mượt (không màn đen).
   - **Scenario B:** Mở `キャラ育成` -> test EXP Potion, Limit Break, Blaze Arts, xác nhận tab Food khóa đúng OG (`GetFlag(52)`) khi `UnlockFoodTutorialEarly=0` và `CatchAllCount == 0`.
   - **Scenario C (trên bản sao save `サイファ` `200001018`):** Cổng Học viện mất mũi tên/icon nhặt ma; vào `迷いの森` thấy ánh sáng Peppermint `fx_field002` + warp khi rẽ sai; chạm cổng `10001` hiện popup chặn gọn.
