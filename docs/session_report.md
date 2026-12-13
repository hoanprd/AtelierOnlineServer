# Báo Cáo Phiên Làm Việc — Fix 5 Lỗi Side Quest (`SQ_03_010`), Ẩn Chapter 3, Ổ Khóa OG & Kiểm Toán Hồi Quy (`/learn`)

> **Cập nhật lúc:** 2026-12-13  
> **Trạng thái:** **HOÀN TẤT 5/5 MỤC & ĐÃ KIỂM CHỨNG THỰC TẾ TRÊN MUMU PLAYER 12 (`EXIT=0`, `0` lỗi Unity/Catch-All) + TẦNG 1 (`0` Warning/Error, `SmokeTest PASS=64, FAIL=0`).**

---

## 1. Điều Tra Nguyên Nhân Gốc & Giải Pháp (Theo 5 Nguồn OG)

1. **Treo hội thoại khi chọn option (`SQ_03_010` — Sorel Side Quest `200001001`):**
   - **Nguyên nhân:** Script ADV [SQ_03_010.json](file:///e:/PostGitHub/atelier_online_data_unpack/public/jp/export/adv/SQ_03_010.json) có `[015] eSELECTION` và ngay sau đó gọi `[018] eVOICE_ADV_PLAYER` (`hero_m_017`/`heroine_m_017`, `wait=1`). Trước đây [build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py) bỏ qua các thư mục `sq_*` và `cq_*`, nên `Sound/Vo/ADV/SQ_03_010/*` bị `AoAssetStore` đánh dấu omitted trong `version.dat`. Khi client gọi `Sound_Manager__DownloadVoice`, `AssetBundleManager__Get == null` ném `NullReferenceException` trước khi reset `m_sLoadADVVoice = 0`, khiến `IsPlayADVVoice() == true` vĩnh viễn và làm đứng `ADV_ScriptVoiceADVPlayer__Exec()`.
   - **Xử lý:** Cập nhật `_collect_ch12_quest_adv_folders` trong [build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py) và build `--only voice`: đóng gói đủ `906` bundle voice ADV Ch.1–2 thật từ kho JP (gồm toàn bộ `26` voice của `SQ_03_010`, Side `SQ_03_*..08_*`, `SQ_SUB_*`, và `CQ_HER/SOL/ANS/CRE`).
2. **Đơ màn hình Học viện sau khi Skip (`>>Skip` / không hiện Menu):**
   - **Nguyên nhân:** Hệ quả trực tiếp từ kẹt `m_sLoadADVVoice` kết hợp `eWINDOW_INOUT "1"` + `eORDER 98` chờ voice khiến game kẹt giữa màn hình Học viện. Đồng thời bổ sung map route `/aoserver/nat/api/home/npc/quest/Talk` cạnh `/aoserver/nat/api/explore/field/npc/quest/Talk` trong [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs).
3. **Side Quest mất ổ khóa OG (hiển thị mở hết cùng lúc):**
   - **Nguyên nhân:** `QuestListView__Init` và `QuestBar__InitUnlockInfo` trên client vẽ ổ khóa cho chuỗi nhiệm vụ khi quest đầu chuỗi bị **ẩn** khỏi `home/quest2/Summary`.
   - **Xử lý Data-Driven CSV:** Tạo [SideQuestPrerequisite.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/SideQuestPrerequisite.csv) (`UTF-8 with BOM`, `18` dòng), nạp qua `SideQuestPrerequisiteRow` & `LoadSideQuestPrerequisites` trong [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs) và [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs), đồng bộ tài liệu [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md), và lọc trong `ReconcileQuestsAndDegreesLocked` tại [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs).
4. **Kiểm toán phần thưởng Quest & đồng bộ rương/túi:**
   - Rà toàn bộ Ch.1–2 `master/quest.json`: bổ sung cộng `master.RnkPt` (`RNK_PT`) vào Wealth `DF=9999` (`アカデミーポイント`) trong `CompleteQuestLocked`, gọi `SyncInventoryCounts(s.Inventory)` sau khi phát vật phẩm thưởng, và trả `INV_ADD` trong [QuestAndPartyEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/QuestAndPartyEndpoints.cs) khi `StartQuest` auto-complete nhiệm vụ `GET`.
5. **Chapter 3 (`目覚めぬ少女`) bị lộ khi chưa mở Chapter 2:**
   - **Nguyên nhân:** `QuestMainListView__Init` trên client lấy `Max(CHAPTER)` của các Main Quest trong `quest2/Summary` rồi cộng thêm `+1` để xác định chương đang chờ (`activeChapter`). Vì server trả trước `100002001` (`CHAPTER=2, STT=1`), client đẩy `Max([1, 2]) + 1 = 3` làm lộ Chapter 3.
   - **Xử lý:** Thêm `PruneIfLockedMain` trong [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs) để không gửi Main Quest đang khóa; client tự hiển thị Ch.2 khóa (kèm 3 huy hiệu Degree) và giữ Ch.3 thành `??????`.

---

## 2. Kiểm Toán Hồi Quy Chéo & Bổ Sung Rules / Skills (`/learn`)

- **Kiểm tra không đụng hỏng fix Tutorial trước đó:**
  - `3` công thức tân thủ (`10350001` `ぷにボール`, `10490001` `ヒーリングサルブ`, `20090001` `ウッドメイス`) vẫn giữ nguyên trong `StarterRecipe.csv` và kiểm chứng ở `SmokeTest` `2D`.
  - `3` ủy thác đầu (`300001001..003`) trước khi xong `100001001`, đồ tân thủ `30029999`, party `1` nhân vật chính, và khay trận `LIM=2` rỗng tiếp tục pass 100%.
- **Cập nhật Rules & Skills:**
  - [AGENTS.md](file:///e:/PostGitHub/AOPrivateServer/AGENTS.md) (§4 mục 8), [ao-og-research/SKILL.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-og-research/SKILL.md), [ao-server-implement/SKILL.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/SKILL.md): bổ sung **Mandatory Cross-System Regression Audit** khi sửa các hệ thống dùng chung.
  - [protocol_pitfalls.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md) (mục `11–14`): ghi nhận 4 cạm bẫy client OG mới xác thực (`QuestMainListView` chapter leak, `QuestListView` omission padlocks, `DownloadVoice` NRE hang trên `eVOICE_ADV_PLAYER`, `RNK_PT -> 9999` + `SyncInventoryCounts` + `INV_ADD`).
  - [ao-mumu-e2e-test/SKILL.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-mumu-e2e-test/SKILL.md): bổ sung kịch bản `side_quest_verify`, ghi chú `First_UnlockChapter` (`finishedDF=45`), và chạy gộp trong 1 tiến trình `ao_e2e.py run`.

---

## 3. Kết Quả Kiểm Chứng

### Tầng 2 — Live MuMu Player 12 + Frida ([ao_e2e.py](file:///e:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py) `run side_quest_verify`)
- **Audit:** `EXIT=0`, `Server lines: 171`, `Logcat lines: 0`, `[CATCH-ALL]: 0`, `HTTP 5xx: 0`, `Server Ex: 0`, `Unity/Fatal Err: 0`.
- **Xác nhận trực quan trên màn hình:**
  - `side_quest_verify_02_main_tab.png`: Tab `メイン` khóa `2章 出会い` với 3 huy hiệu và ẩn `3章` thành `??????`.
  - `side_quest_verify_03_side_tab.png`: Tab `サイド` mở `魔法・錬金術論争` và `賢者アニス`, các chuỗi còn lại (`ソレルのお願い`, `アカデミー流度胸試し`, `学園長の頼み`, `羽根のお手入れ`) khóa đúng ổ khóa OG.
  - `side_quest_verify_04c_selection.png` → `04d_after_choice.png`: Chọn phương án `「いや、錬金術の方がすごいよ」` (`480, 173`) đi qua `[018] eVOICE_ADV_PLAYER` (`SQ_03_010`) mượt mà không cần Skip.
  - `side_quest_verify_05_post_talk.png` → `06_side_after_clear.png`: Sau `Quest CLEAR`, Ether Gem tăng `3,100 → 3,200`, giao diện Học viện phản hồi bình thường không đơ, `魔法・錬金術論争` tự chuyển tiếp sang `魔法・錬金術論争2` (`DF=200001002`, `STT=2`).
- **Save người dùng:** Tự backup `ao_private.db.pre_e2e.bak` và khôi phục sạch về `ao_private.db` sau kiểm thử.

---

## 4. Cập Nhật Bổ Sung (2026-12-13) — Fix `✓ CLEAR` Giả Điều Kiện Mở Chapter 2 & Field `QuestArea` (`15001`)

### Nguyên nhân gốc (Đối chiếu `exportAOJP.c`, `master/*.json`, `SpawnList_01_001.txt`)
1. **`✓ CLEAR` giả trên tab `メイン` (`2章`):** Theo `QuestUnlockCondition__Init`, `DegreeMissionInfo__IsAchieve` và `MissionBar__Init` trong `exportAOJP.c`, `DegreeMissionInfo.NOW` (`+0x0C`) là **chỉ số step đã đạt** (`0, 1, 2...` dùng để so `UNLOCK[].STP <= NOW` -> hiện dấu đỏ `✓ CLEAR`), `NXT` (`+0x10`) là **step kế tiếp** tìm trong `MasterDegree`, còn `CNT` (`+0x20`) mới là số đếm tiến độ thô (`"{CNT}/{BDR}"`). Trước đây `BuildTitleMissions` gán nhầm raw count vào `NOW` (`>= 1`) khiến `2章の鍵`, `戦闘学入門Lv2` (10 trận) và `駆け出し錬金術士` (Lv5) bị đóng `✓ CLEAR` giả dù chưa đạt. Ngoài ra thiếu các dòng Degree `3001..3003` cho Hero/Peppermint.
2. **Mất vòng sáng xanh `QuestArea` ở Albus (`200001002` `魔法・錬金術論争2`):** Theo `Game_Spawner_Manager__UpdateLatestQuest` & `Game_Spawner_QuestArea__SetSpawnObjectParam`, quest `TYPE=5012` (`Place`) tra `ARA[0].DF` (`15001`, loại Spawner `12` = `eSpawnerKind.QuestArea`) trong `FieldData.GIM`. Trước đây `ParseSpawnListForArea` bỏ qua `case 12:`, nên client không dựng `Game_Gimmick_QuestArea` trên bản đồ.

### Thay đổi đã triển khai
- [PlayerStateService.Degree.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Degree.cs): Sửa `BuildTitleMissions` phát `NOW = achievedStep`, `NXT = activeRule.Step`, `CNT = allDone ? activeRule.Border : activeNow`, `CMP = cmpPct`, `TYP` chuẩn `MasterDegree.Typ`.
- [DegreeMissionRules.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DegreeMissionRules.csv): Thêm Hero/Peppermint Chara Quest Degrees `3001` (`1..5`), `3002` (`1..5`), `3003` (`1..4`) khớp `master/degree.json`.
- [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs) & [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs): Thêm `case 12:` vào `ParseSpawnListForArea` (`GimmickSpotData { NO = pos, POS = pos, DF = 0, STA = 0 }`, `OC_*=1`, `WEA_*=1`, `KILL=0`) và trả kèm `WTH` trong `SpotPickResponse`/`GimmickActivateResponse`.
- [tests/AOPrivateServer.SmokeTest/Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs) & [scripts/ao_e2e.py](file:///e:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py): Bổ sung assertion hồi quy cho `com/mission/Title` & `GIM` Type 12 (`15001`, `15003..15006`), fix `wait_for_log_pattern` theo byte offset và cập nhật kịch bản đi đến `15001` nhấn Action Button `(890, 445)`.
- [protocol_pitfalls.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md): Ghi nhận cạm bẫy `15` (`DegreeMissionInfo.NOW/NXT/CNT`) & `16` (`FieldData.GIM` Type 12 `QuestArea`).

### Kiểm chứng sau sửa lỗi
- **Tầng 1:** `dotnet build AOPrivateServer.sln --no-restore` (`0` Warning, `0` Error); `AOPrivateServer.SmokeTest` **`PASS=65, FAIL=0`** (`CatchAllCount == 0`, `enums=116, tables=29`); tái tạo 4 file DB trong [tests/checkpoints/](file:///e:/PostGitHub/AOPrivateServer/tests/checkpoints/).
- **Tầng 2 Live MuMu 12 (`python scripts\ao_e2e.py run side_quest_verify`):** **`EXIT=0`**, `Server lines: 271`, `Logcat lines: 0`, `[CATCH-ALL]: 0`, `HTTP 5xx: 0`, `Server Ex: 0`, `Unity/Fatal Err: 0`:
  - `side_quest_verify_02_main_tab.png`: Tab `メイン` hiển thị đúng nút `詳細情報` trên cả 3 điều kiện mở Ch.2 (`2章の鍵`, `戦闘学入門Lv2`, `駆け出し錬金術士`), không còn `✓ CLEAR` giả.
  - `side_quest_verify_07_field_quest_area.png` → `07b_after_walk.png` → `08_quest_area_clear.png`: Vòng sáng xanh `QuestArea 15001` & icon `!` hiện đúng trước cây táo (`(-17, 0, -98)`), nhấn Action Button gửi `explore/field/quest2/Achieve (DF=200001002)` -> `deltaQuests=200001002:4,200001003:2` và kích hoạt đầy đủ ADV `SQ_03_020` với Sorel cùng voice/BGM/still bundle.
