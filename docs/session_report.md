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

---

## 5. Cập Nhật Bổ Sung (2026-12-13) — Fix Đơ UI Học Viện Sau Side Quest Đối Thoại Đầu Tiên Của Sorel (`200001001`)

### Nguyên nhân gốc (Xác minh từ bộ nhớ tiến trình đang đơ `PID 9586` + ARM64 RE `libil2cpp.so` + `Academy.unity`)
1. **Hiện trạng bộ nhớ khi client bị đơ ở Học viện (`サイファ`):**
   - `Academy_Manager.m_mainStep = 18` (`FrontSide_Wait`), `QuestTalker` đã hủy xong (`eStep=6`, `bComplete=1`, `targetQuest=200001001`), `GameStateManager.sNoticeCoroutine = 0`, `QuestAcheiveManager.bIsEnd = 1`, `LoadingManager.m_eStep = 0`, `ADVManager.m_iProgress = 33/33`, `UICamera.ignoreAllEvents = 0`, `UICamera.mRayHitObject = Quest_Btn`.
   - Tuy nhiên **tất cả `34/34` `UIButton` và `1/1` `UIToggle` (`Guide_Toggle_Btn`) thuộc `Academy_Manager` (cả `FrontSideUI` lẫn `UI_Home_Root`) đều có `Behaviour.m_Enabled = 0`**, nên chạm mọi nút đều vô hiệu.
2. **Cơ chế lỗi gốc của client OG `v3.15.3`:**
   - Trong toàn bộ `libil2cpp.so`, chỉ duy nhất `Academy_Manager__OnTalkStart` (`+0x1481d9c`) gọi `Util.SetEnableButton(Academy_Manager.gameObject, false)`, và chỉ duy nhất `Academy_Manager__MenuUpdate` (`Adventure_Init = 25`, `+0x147f4ac`) gọi `Util.SetEnableButton(..., true)`.
   - Khi chạm bong bóng thoại Sorel (`Btn00_Action_PaperMap`), `Adventure_First (24)` bắt đầu hiệu ứng fade-out `0.5s` (`TweenAlpha` trong [Academy.unity](file:///e:/PostGitHub/LastestAtelierOnlineDataJP/AssetRipperExportFinal/ExportedProject/Assets/Scenes/Academy.unity) `fileID: 1729`) mà chưa ẩn ngay nút bấm; ~2 frame (`32ms`) sau, `Adventure_Init (25)` lại bật toàn bộ nút (`Util.SetEnableButton(true)`), khiến bong bóng thoại vẫn bấm được trong ~470ms còn lại trước khi `SQ_03_010` che màn hình. Nếu người chơi chạm đúp/chạm nhanh thêm 1 lần ở `Adventure_Wait (26)`, `OnTalkStart` chạy lại, tắt toàn bộ 34 nút trong khi `MenuUpdate` bỏ qua `m_talkReqFlag` và xóa cờ cuối frame — dẫn đến đơ vĩnh viễn sau khi thoại/Quest CLEAR kết thúc.

### Thay đổi đã triển khai
- [hooks/ao_frida_hook.js](file:///e:/PostGitHub/AOPrivateServer/hooks/ao_frida_hook.js): Bổ sung `6` patch opcode ARM64 trong trang `0x1481000` tại `Academy_Manager__OnTalkStart` (`+0x1481dd8..+0x1481dec`), ép kiểm tra `m_mainStep == 18 (FrontSide_Wait)` hoặc `22 (BackSide_Wait)` mới nhận chạm thoại và nhảy qua lệnh `Util.SetEnableButton(..., false)` (`+0x1481e1c`).
- [scripts/ao_e2e.py](file:///e:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py): Thêm stress test chạm liên tiếp `4` lần (`0.12s/lần`) vào Sorel trong kịch bản `side_quest_verify` và đồng bộ chờ `/api/com/banner/Info` + `assetHeader.dat` trước khi đóng popup `First_MultiPlay` ở World Map.
- [protocol_pitfalls.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md): Ghi nhận cạm bẫy `17` (`Academy_Manager.OnTalkStart` UIButton lockout).

### Kiểm chứng sau sửa lỗi
- **Tầng 1:** `dotnet build AOPrivateServer.csproj --no-restore` & `AOPrivateServer.SmokeTest.csproj --no-restore` (`0` Warning, `0` Error); `AOPrivateServer.SmokeTest` **`PASS=65, FAIL=0`** (`CatchAllCount == 0`); `python -m py_compile scripts\ao_e2e.py` pass.
- **Tầng 2 Live MuMu 12 (`python scripts\ao_e2e.py run side_quest_verify`):** **`EXIT=0`**, `Server lines: 260`, `Logcat lines: 0`, `[CATCH-ALL]: 0`, `HTTP 5xx: 0`, `Server Ex: 0`, `Unity/Fatal Err: 0`:
  - `frida.log` ghi nhận đủ `6/6` dòng `Patched OnTalkStart: ...` khớp hoàn toàn byte gốc.
  - Vượt qua stress test chạm `4` lần liên tiếp vào Sorel, đi hết `SQ_03_010` không Skip, mở ngay bảng Quest tab `サイド` (`side_quest_verify_06_side_after_clear.png`), sang Albus clear `QuestArea 15001` (`side_quest_verify_08_quest_area_clear.png`).
  - Save người dùng (`サイファ`, `ao_private.db`) đã khôi phục nguyên vẹn sau test.

---

## 6. Cập Nhật Bổ Sung (2026-12-13) — Nghiệm Thu 12 Vấn Đề & Chốt Kế Hoạch Triển Khai Phiên Kế Tiếp

- **Phạm vi thực hiện phiên này:** Chỉ đọc & đối chiếu chéo toàn bộ **5 nguồn tư liệu gốc JP `v3.15.3`** (`AOPrivateServer` + `dump.cs`, `AssetRipperExportFinal`, `Caches`/`AssetStudioExport`/APK `3.15.3`, `atelier_online_data_unpack`, `exportAOJP.c` Ghidra) + lịch sử source `AO` để lập bản kế hoạch cho **12 mục** người dùng báo cáo (chưa sửa bất kỳ file code, CSV, hook, bundle hay DB nào theo yêu cầu của người dùng).
- **4 quyết định thiết kế đã được người dùng chốt dứt điểm cho phiên kế tiếp:**
  1. **Mục 6 (Đồng đội mới & Migrate save `サイファ`):** Tự động chuyển Sorel & Anise đã chiêu mộ trong `ao_private.db` sang mặc đồ tân thủ `30029999` + gỡ mũ/phụ kiện (`HD=0, AC=0, HD_V=0`), **giữ nguyên** đội hình `FRM` hiện tại nếu đã xếp; đồng đội chiêu mộ mới từ nay trở đi **không** tự gắn vào `FRM`.
  2. **Mục 5 (Nhãn `"New"`):** Đồng bộ `NEW = 0` trong `INV` (tạo mới & auto-migrate `44` item cũ trong `ao_private.db`) giống `tutorialserverdata/PartyInv.json`; chỉ đặt `NEW = 1` ở delta `INV_ADD` lúc vừa nhặt, còn `INV` tổng & `home/quest2/Show` luôn trả `NEW = 0`.
  3. **Mục 10 (`キャラ育成` `home/grow/*`):** Triển khai đủ cả 10 API & 4 tab (`EXP Potion`, `Food`, `Limit Break`, `Blaze Arts`), giữ đúng khóa OG của tab Food (`TutorialManager.GetFlag(52)`) kèm cờ CSV `UnlockFoodTutorialEarly=0`.
  4. **Mục 12 (Dungeon `10001` `ゴブリンの巣穴`):** Áp dụng đồng thời điều kiện mở khóa OG (`100004003` Ch.4) + cột CSV `Enabled=0` trong [DungeonConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonConfig.csv), trả `ERR != 0` kèm `POP` thông báo sạch cho đến khi làm hệ thống sinh map Dungeon.
- **Tài liệu bàn giao cho phiên kế tiếp:**
  - Bản kế hoạch chi tiết (gồm toàn bộ nguyên nhân gốc, file C#/CSV/hook/bundle cần sửa, 10 schema MessagePack 0-based `home/grow/*`, kiểm toán hồi quy `AGENTS.md §4.8` & kiểm chứng 2 tầng): [docs/next_session_plan.md](file:///e:/PostGitHub/AOPrivateServer/docs/next_session_plan.md) và artifact [implementation_plan.md](file:///C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/implementation_plan.md).
  - Toàn bộ cache RE đã trích xuất sẵn: `C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/scratch/` (`re_final_1.txt`..`re_final_20.txt`, `re_grow_schemas.txt`, `re_grow_keys.txt`).
  - Save người dùng (`ao_private.db`: `サイファ`, `GEN=2`, Lv 3, `200001018` `学園長の頼み2` / `迷いの森`, `Field_Fairy DF=32` đã kích hoạt) hoàn toàn nguyên vẹn.

---

## 7. Cập Nhật Triển Khai (2026-12-14) — Hoàn Thành 12 Mục Chuẩn OG & Kiểm Chứng 2 Tầng

> **Trạng thái:** **HOÀN TẤT TOÀN BỘ 12/12 MỤC ĐÃ DUYỆT** — Tầng 1 (`dotnet build` `0` Warning/Error, `SmokeTest PASS=77, FAIL=0`, `CatchAllCount=0`, `30` bảng CSV / `131` enum) và Tầng 2 Live MuMu Player 12 (`EXIT=0`, `[AUDIT] rc=0`, `0` lỗi Unity / HTTP 5xx / Catch-All). Chưa commit/push Git.

### Các hạng mục đã hoàn thiện & xác minh
1. **Drop quái Quest (`200001003` Boss Sói & quái nhiệm vụ):** Thêm bảng [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv) (`ForceRareChest`), tra bảng drop theo loài gốc trong [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs) và đồng bộ override ([MasterOverride_Enemy.csv](file:///e:/PostGitHub/AOPrivateServer/config/master_override/MasterOverride_Enemy.csv)); xác minh `200001003` rớt đúng pool Sói (`10190004`, không lẫn gậy `10310002` nhưng vẫn giữ `RWD_ITEM 50010001`).
2. **Đơ UI Salon đổi ngoại hình:** `home/salon/Choose` ([AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AuthAndHomeEndpoints.cs), [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs)) trả đủ `PTY` + `CharaDetailExactData`.
3. **Đơ UI Học viện vĩnh viễn (`Academy_Manager.OnTalkStart`):** [hooks/ao_frida_hook.js](file:///e:/PostGitHub/AOPrivateServer/hooks/ao_frida_hook.js) dùng `Memory.patchCode` vá đủ `7` lệnh ARM64 (`+0x1481dd8..+0x1481e1c`, gồm NOP `bl Util__SetEnableButton`); đã xác minh trực tiếp trên tiến trình MuMu (`patched=True`).
4. **Icon nhặt ma trước cổng Học viện:** [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs) chỉ phát spot Type 12 `QuestArea` (`15001/15002/15004...`) khi người chơi đang giữ quest `Ordering` có `ARA` trỏ đúng vào spot đó; xác minh qua `SmokeTest` và ảnh `verify_03_albus.png`.
5. **Nhãn `"New"` ở túi & cống nạp:** Giữ `NEW=0` trong `s.Inventory` & phản hồi `home/quest2/Show` (`StarterStateBuilder`, `PlayerStateService`, `PlayerStateService.Quest.cs`), tự migrate item `NEW=1 -> 0` khi nạp DB cũ, chỉ đặt `NEW=1` ở delta `INV_ADD` lúc vừa nhặt.
6. **Đồng đội mới & Migration `"companion_rookie_v1"`:** [CompanionJoin.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/CompanionJoin.csv), [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs), [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs): đồng đội mới mặc đồ tân thủ `30029999` (`HD=0, AC=[], HD_V=0`), **không** tự gắn vào `FRM`; migration `"companion_rookie_v1"` chuyển đồng đội cũ sang `30029999`, dọn `CD_EQU` liên quan và giữ nguyên đội hình `FRM` hiện tại của save.
7. **Quest cống nạp đá `200001011` (`Anise`):** `home/quest2/Show` lọc `INV` chỉ còn item khớp `DLV` (fallback `master?.Dlv`) với `NEW=0`, loại bỏ `うに` và vật phẩm không liên quan.
8. **Auto-popup chuỗi nhiệm vụ:** `CompleteQuestLocked` tự nhận tiếp sub-part trực tiếp (`QuestSubNo + 1`) hoặc Main quest kế (`QuestNo + 1`) khi đạt `Orderable`.
9. **Treo màn hình đen mở `パーティ` sau nhận đồng đội:** [BattleEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/BattleEndpoints.cs), [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs), [QuestAndPartyEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/QuestAndPartyEndpoints.cs) trả kèm `INV` cùng `PTY` mỗi khi `partyChanged`.
10. **Hoàn thiện `キャラ育成` (`home/grow/*` — 10 API & 4 tab):**
    - Triển khai [GrowModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/GrowModels.cs), [GrowEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/GrowEndpoints.cs), [PlayerStateService.Grow.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Grow.cs), [CharacterGrowthConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/CharacterGrowthConfig.csv) (`UnlockFoodTutorialEarly=0`, giữ khóa OG tab Food qua `TutorialManager.GetFlag(52)`).
    - Fix 2 lỗi NRE phát hiện trong quá trình nghiệm thu MuMu:
      - `home/grow/chara/Show` trả đủ `PTY, WTH, INV` (và `home/grow/exceed/Info` trả `WTH`).
      - Bổ sung `BuildGrowFilteredInventoryLocked` & `BuildGrowFoodFilteredInventoryLocked` trong [PlayerStateService.Grow.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Grow.cs): lọc `INV` trả về của `potion/*` (`AoItemCategory.ExpPotion = 50`), `blazeartsmateria/*` (`AoItemCategory.BlazeMateria = 56`), và `food/*` (chỉ gồm item khớp `FDM.RQ`) để `SortUtil.ComparePotion` không ném `NullReferenceException` trên nguyên liệu không có `MasterItem.GetSkill`.
11. **FX Mê cung `迷いの森` (`200001018`):** Build `--only fx` trong [scripts/build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py) tạo `fx_field002`, `fx_field002_2`, `fx_fairy001`, `fx_tutorial_fairy`; kiểm tra qua `verify_bundle.py --manifest --check-known` đạt sạch (`entries=5409, missing=0, bad_size=0, bad_hash=0`).
12. **Chặn Dungeon `10001`:** Bắt buộc đồng thời điều kiện OG Ch.4 `100004003` + `Enabled=0` trong [DungeonConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonConfig.csv) -> trả `ERR=1` kèm `POP` thông báo sạch.

- **Dọn cấu hình CSV:** Xử lý double UTF-8 BOM ở [CompanionJoin.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/CompanionJoin.csv), [DungeonConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonConfig.csv), [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv); kiểm tra `sync_master_csv.py --dry-run` (`Enemy=3, exit 0`).

### Kết quả kiểm chứng sau sửa lỗi cuối cùng
- **Tầng 1:**
  - `dotnet build AOPrivateServer.sln --no-restore`: `0 Warning(s), 0 Error(s)`.
  - `dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build`: **`PASS=77, FAIL=0` (7.46s)**, `CatchAllCount=0`, `tables=30`, `enums=131`.
  - `python scripts\ao_e2e.py checkpoints`: sinh sạch `00_fresh_newgame.db`..`03_female_newgame.db`.
- **Tầng 2 Live MuMu 12 + Frida (`verify_mumu_fixes.py`):**
  - `[FRIDA CHECK]` `0x1481e1c` (`OnTalkStart`) patch đủ `7/7` lệnh (`patched=True`).
  - `[GROW CHECK]` `info=True show=True pot=True blaze=True`; các màn hình `キャラ育成` (`verify_02_grow.png`), `LvUP` (`verify_02b_grow_potion.png`) và `アーツ強化` (`verify_02d_grow_blaze.png`) hiển thị đúng EXP Potion / Blaze Materia và giữ khóa `錬金Lv5`, không NRE.
  - `[FIELD CHECK]` `FieldEnter2 (RID=10002, RNO=1) -> Area=1, SPT=52, ENS=23, GIM=11, NPC=9`; ảnh `verify_03_albus.png` xác nhận nhân vật mặc `30029999` trước cổng Học viện và không có nút nhặt ma.
  - `[AUDIT] rc=0` (`Server lines: 148`, `Logcat lines: 0`, `[CATCH-ALL]: 0`, `HTTP 5xx: 0`, `Server Ex: 0`, `Unity/Fatal Err: 0`).
  - Save gốc `src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db` được khôi phục nguyên vẹn (`122,880 B`, không còn `.pre_e2e.bak`).

---

## 8. Cập Nhật Bổ Sung (2026-12-14) — Fix Đen Màn Hình Vào Trận Tại `白蓮池` (Puni `BT=12020`)

### Nguyên nhân gốc (Xác minh trực tiếp từ RAM tiến trình treo `PID 11127` + `exportAOJP.c` + `version.dat` gốc JP)
1. Khi Puni `12020` ở `白蓮池` (`Gate DF=2`) lao vào trigger trận đấu, `MultiPlay_Manager` (`Game_Manager`) dừng vĩnh viễn ở màn hình đen tại `m_eMainStep = 35 (ControlWait_Wait)`, `m_areaKind_Now = 1 (BattleArea)`, `m_areaStep = 4 (FadeI_B_Wait)`.
2. Đọc `Game_BattleArea_MultiPlay` & `MultiPlay_BattleData` trong RAM cho thấy `AssetLoader` (`0x98`) đang giữ 4 đường dẫn:
   `Direction/Skill/SkillCinema_600101..600401` (tương ứng `MMB[0].BAL` mà `EnsureBlazeArtsInitializedLocked` đã điền sẵn cho nhân vật chính `DF=1` mới Lv 3, bất chấp `BA.LV = 100` trong `chara.json`).
3. Đối chiếu `exportAOJP.c` & `version.dat` gốc JP `v3.15.3` (`19,249` entries):
   - `Game_BattleArea_MultiPlay__IsLoadCinemaAssets` gọi `AssetBundleManager__IsLoad("Direction/Skill/SkillCinema_" + skillId)` mà không kiểm `ExistVersionInfo`.
   - Trong `version.dat` gốc JP, `skillcinema_600101..600401` không tồn tại (chỉ `16` nhân vật Atelier khách mời `DF=5001..5027` -> `skillcinema_601201..603705`, `BA.LV = 70` hoặc `100` mới có bundle `SkillCinema` trong `Caches`/`version.dat`).
   - Do đó `AssetLoader__IsNeedLoad` thấy `ExistVersionInfo == false` nên bỏ qua và hủy `AssetLoader`, còn `IsLoadCinemaAssets` ở frame sau thấy `IsLoad == false` lại tạo `AssetLoader` mới lặp vô tận -> kẹt `FadeI_B_Wait` vĩnh viễn khi vào bất kỳ trận nào.

### Thay đổi đã triển khai
- [AoFileCrypto.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Assets/AoFileCrypto.cs): Thêm `_versionPaths` (`HashSet<string>` `OrdinalIgnoreCase`) và phương thức `HasVersionPath(string relPath)` trên `AoAssetStore`.
- [AoServerApp.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/AoServerApp.cs) & [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs): Khởi tạo `assetStore` trước `stateSvc` và truyền delegate `_hasVersionAsset` vào `PlayerStateService`.
- [PlayerStateService.Grow.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Grow.cs) & [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs):
  - `EnsureBlazeArtsInitializedLocked`: chỉ khởi tạo Blaze Arts khi `mmb.LV >= baEntry.Lv` **và** `_hasVersionAsset($"Direction/Skill/skillcinema_{skillDf}")` tồn tại (khi có manifest); đồng thời tự **prune** mọi mục `BAL` không hợp lệ/chưa đủ cấp trong save cũ (tự sửa save `サイファ` `MMB[0].BAL` về `[]`).
  - Gọi `EnsureBlazeArtsInitializedLocked` sau khi tăng cấp ở cả `ApplyGrowPotion` và `FinishBattle`.
- [tests/AOPrivateServer.SmokeTest/Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs) (`4A`/`4B`): Inject sẵn `BAL = [600101, 600201]` cho Hero Lv 1 + Rorona `DF=5001` Lv 70; xác minh prune `Hero BAL` về `[]` (kể cả sau `BattleStart`), giữ `Rorona BAL` (`601201`) và nâng cấp Blaze EXP bình thường.
- [protocol_pitfalls.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md): Bổ sung cạm bẫy mục `22`.

### Kết quả kiểm chứng sau sửa lỗi
- **Tầng 1:** `dotnet build AOPrivateServer.sln --no-restore` (`0 Warning(s), 0 Error(s)`); `AOPrivateServer.SmokeTest` **`PASS=77, FAIL=0` (8.79s)**, `CatchAllCount=0`, `tables=30`, `enums=131`; `python scripts\ao_e2e.py checkpoints` tái tạo sạch `00..03`.
- **Tầng 2 Live MuMu 12 + Frida (`verify_battle_fix.py` trên bản sao DB `サイファ`):**
  - `[DB BAL CHECK]` sau `HomeEnter`: `MMB[0].BAL` tự prune `[1,2,3,4] -> []`.
  - `[FIELD CHECK]` `FieldEnter2 (RID=10009, RNO=1)` vào thẳng khu vực `白蓮池` (`verify_04a_albus_cypha.png`).
  - `[BATTLE TRIGGERED]` chạm Puni **`BT=12020`** (`wave=2 [1:3101(Lv5/DR1), 2:3101(Lv5/DR1)], PT=3`) -> `verify_04_battle_live.png` xác nhận vào cảnh chiến đấu 3D đầy đủ Hero + Sorel + Anise đánh 2 Puni (hết hoàn toàn đen màn hình).
  - `[BATTLE-AUTO DONE]` `BattleFinish (BT=12020, KD=2) -> EXP=6, AET=120` (`verify_05_battle_finish.png` `LEVEL UP ソレル Lv2`); `[AUDIT] rc=0` (`Server lines: 125`, `Logcat lines: 0`, `[CATCH-ALL]: 0`, `HTTP 5xx: 0`, `Server Ex: 0`, `Unity/Fatal Err: 0`).
  - Save gốc `ao_private.db` (`122,880 B`) được khôi phục nguyên vẹn, sẵn sàng tự auto-prune `BAL` khi người chơi đăng nhập lại.

---

## 9. Cập Nhật Bổ Sung (2026-12-14) — Fix Dứt Điểm Đơ UI Học Viện Sau Main Quest Ch.2 (`100002007` `出会い7`)

### Nguyên nhân gốc (Xác minh trực tiếp từ RAM tiến trình treo `PID 12656` + Trace mapping `libtcb.so` khi spawn)
1. **Hiện trạng trên tiến trình đơ của người dùng (`PID 12656` sau `100002007`):**
   - `Academy_Manager.m_mainStep = 18` (`FrontSide_Wait`), `QuestTalker` đã hủy hoàn tất, nhưng toàn bộ nút UI Học viện (`Quest_Btn`, `Present_Btn`, `Mission_Btn`, `GoOut_Btn`, `Shop_Btn`, `Gacha_Btn`, `Launcher_Menu_Btn_01..07`) bị `Behaviour.m_Enabled = 0`.
   - Đọc trực tiếp RAM `libil2cpp.so` (`base = 0x76b2d9c63000`) cho thấy cả **`7/7` lệnh vá `Academy_Manager__OnTalkStart` (`+0x1481dd8..+0x1481e1c`) hoàn toàn CHƯA được vá** (`0xaa1f03e1..0x940eaafb`), trong khi `GC_unmap_old` (`+0x11fea58..+0x120019c`) đã vá sẵn trên file ổ đĩa APK.
2. **Nguyên nhân lỗi vá runtime trước đây trong `hooks/ao_frida_hook.js`:**
   - Trace memory map từng `20ms` lúc spawn cho thấy `libtcb.so` (ARM64 translator của MuMu) ánh xạ `libil2cpp.so` qua **2 giai đoạn**:
     - `t=1`: tạo vùng `ReserveAddressSpace` `r--` tạm thời ở địa chỉ cao hơn (`+0x1a92000`, ví dụ `0x76b2df148000`, size `0x256e000`), chưa tách phân đoạn `.data` `rw-`.
     - `t=2`: map lại cặp phân đoạn chính thức (`0x76b2dd6b6000` `r--` + `0x76b2df8e5000` `rw-`).
   - Trước đây `findIl2cppBase()` bắt nhầm base tạm ở `t=1`, `Memory.patchCode` ghi vào đó không bám lên vùng thực thi ở `t=2`, và `disableBoehmGcUnmap()` đặt `codePatched = true` mà không đọc lại kiểm chứng (`readU32`), dẫn đến `dataPatched` chạy trên base thực còn `OnTalkStart` trên base thực bị bỏ sót hoàn toàn.

### Thay đổi đã triển khai (Bảo vệ 2 lớp: Runtime Frida + On-Disk APK)
1. **Cứng hóa `disableBoehmGcUnmap()` trong [hooks/ao_frida_hook.js](file:///e:/PostGitHub/AOPrivateServer/hooks/ao_frida_hook.js):**
   - `findIl2cppBase()` bắt buộc kiểm tra phân đoạn `.data` tại `cand.add(0x24b5900)` phải có quyền ghi (`w`), loại bỏ triệt để việc bắt nhầm `ReserveAddressSpace` tạm.
   - Theo dõi `patchedCodeBase` để tự động vá lại nếu base `libil2cpp.so` đổi; ưu tiên `Memory.protect("rw-") -> Memory.writeU32 -> restore origProt` (fallback `Memory.patchCode`), đọc lại từng word `12/12` ngoài block (`5` GC + `7` `OnTalkStart`), chỉ khóa `codePatched = true` và in `[AO-GCFIX][VERIFY OK] 12/12 code patches verified in memory` khi đủ `12/12` word khớp, đồng thời kéo dài polling 2 pha lên `~2.5 phút`.
2. **Vá đồng bộ `OnTalkStart` (`12/12` word) trực tiếp xuống `/data/app/.../lib/arm64/libil2cpp.so` trên MuMu:**
   - Backup bản gốc ra `scratch/libil2cpp_pre_ontalk_bak.so`, kiểm đủ `5/5` GC patch & `7/7` expected `OnTalkStart` word, cài đặt lại giữ nguyên `1000:1000`, `chmod 755`, SELinux `u:object_r:apk_data_file:s0`, kiểm chứng lại `12/12` word trên thiết bị bằng `od -An -tx4`.
3. **Cập nhật [scripts/ao_e2e.py](file:///e:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py) (`run_audit`):**
   - Bắt buộc kiểm tra `Frida Patch OK` (`[AO-GCFIX][VERIFY OK]` có mặt và `0` `[AO-GCFIX][VERIFY FAIL]`) trong `frida.log` cho mọi bài chạy MuMu E2E.
4. **Cập nhật [protocol_pitfalls.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md):** Mở rộng mục `#17` ghi nhận bẫy `ReserveAddressSpace` 2 giai đoạn của MuMu `libtcb.so` và yêu cầu read-back xác minh.

### Kết quả kiểm chứng sau sửa lỗi
- **Thử nghiệm A (Trước khi vá ổ đĩa — chứng minh `ao_frida_hook.js` tự vá thành công trên file APK gốc chưa sửa `OnTalkStart`):**
  - Chạy `verify_ch2_academy_fix.py` trên bản sao DB `サイファ` tua lại `100002007` (`STT=3, STP=2`), chạm liên tiếp `4` lần vào Marjoram (`NpcQuestTalk DF=100002007` -> `MQ_02_055` -> `Quest2Show DF=100002007, STT=4`) -> qua `CLEAR 2章 出会い`:
  - `frida.log` xác nhận `[AO-GCFIX][VERIFY OK] 12/12 code patches verified in memory @ 0x76b2d61a4000` (trùng `dataPatched`), `PROBE 1` đọc RAM xác nhận `12/12` opcode khớp, `PROBE 2b` sau khi hoàn thành `100002007` ghi nhận `m_mainStep=18` và toàn bộ nút đều `m_Enabled=1`, mở mượt bảng Quest (`ch2_post_100002007_quest_open.png`), **`EXIT=0`**, `[AUDIT] rc=0`.
- **Thử nghiệm B (Sau khi vá thêm `libil2cpp.so` trên thiết bị):**
  - `python scripts\ao_e2e.py run smoke_login`: **`EXIT=0` (36s)**, `frida.log` xác nhận `Already patched` cho cả `12/12` điểm + `[AO-GCFIX][VERIFY OK] 12/12`, `Frida Patch OK : True`, `[AUDIT] rc=0`, ảnh `smoke_login_academy.png` sạch.
- **Tầng 1 & Dữ liệu người dùng:** `dotnet build AOPrivateServer.sln --no-restore` (`0` Warning/Error), `SmokeTest` (`PASS=77, FAIL=0`), `py_compile scripts\ao_e2e.py` sạch; save `ao_private.db` gốc (`159,744 B`, `100002007 STT=4`) được bảo toàn nguyên vẹn từng byte.
