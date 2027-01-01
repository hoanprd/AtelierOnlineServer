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

---

## 10. Cập Nhật Triển Khai (2026-12-15) — Chapter 3 + Area 10 (`妖精郷`), Daily Mission (`デイリー`) & Treasure Hunt (`com/hunt/*`)

> **Trạng thái:** **HOÀN TẤT CODE, CSV CONFIG, ASSETBUNDLES & KIỂM CHỨNG 2 TẦNG** — Tầng 1 (`dotnet build` `0` Warning/Error, `SmokeTest PASS=84, FAIL=0`, `CatchAllCount=0`, `verify_bundle.py` `10/10 [PASS]`, `entries=5591`) và Tầng 2 Live MuMu Player 12 + Frida (`0` `[CATCH-ALL]`, `0` `HTTP 5xx`, `0` lỗi Unity/crash, `Frida Patch OK: True`). Thay đổi đang ở working tree nhánh `Develop` (chưa commit/push Git); save người dùng `ao_private.db` (`163,840 B`) còn nguyên vẹn từng byte.

### Các hạng mục đã triển khai
1. **Chapter 3 & Area 10 (`妖精郷`):**
   - **Config CSV & Loader:** Cập nhật [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv), [QuestChapterPolicy.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/QuestChapterPolicy.csv) (`MaxImplementedMainChapter=3`, `MaxImplementedSideChapter=3`), [DegreeMissionRules.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DegreeMissionRules.csv) (thêm Degree `1`, `51`, `63`, `2004`), [QuestEnemySpawn.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/QuestEnemySpawn.csv) (`100003003` rớt đảm bảo `10050003`, `200003005`, `200003008`), [SideQuestPrerequisite.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/SideQuestPrerequisite.csv), [CommissionPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/CommissionPool.csv), [GatherDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GatherDropPool.csv), [FieldEnemyZone.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/FieldEnemyZone.csv), [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv), [EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv) và [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md).
   - **Logic Server:** Thêm `KillsByEnemyKind` ([PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs)), `EnemyKindKillCount` ([PlayerStateService.Degree.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Degree.cs)), `EnsureArea10UnlockedLocked` (mở Area `10`, Gate `14` `"妖精郷"`, Flag `200003003` khi hoàn thành/reconcile `200003003` trong [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs)).
   - **Bugfix SpawnList Area 10+ ([PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs#L395)):** Trong `ParseSpawnListForArea`, quái thường của Area 10 dùng ID `102001..102010` (`segs[9]=0`), từng bị lọc nhầm vào `questEns` bởi điều kiện cũ `pos >= 100_000`. Đã sửa thành `pos >= 100_000_000 || (segs.Length > 9 && int.TryParse(segs[9], out var qo) && qo != 0)` để giữ đúng toàn bộ spawner thường ở Area 10+ trong `ENS`.
   - **AssetBundles (`scripts/build_tutorial_bundles.py`):** Build bổ sung `mq_03_`, `sq_09_010`, `sq_10_010..030` (`1,468` ADV bundles gồm `mq_03_=80/80`, `sq_09_=29/29`, `sq_10_=83/83`; `1,088` voice bundles gồm `+182` voice JP Ch.3). Cache gốc Area 10 (`maparea_10_001`, `spawnlist_10_001`, `10_field_title`, `battlearea_1020001`) đã xác minh có sẵn trong `jp.nhnpa.SJAO/files/Caches`.

2. **Daily Mission (`デイリー`):**
   - Bổ sung [DailyMissionCatalog.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DailyMissionCatalog.csv) gồm đủ `42` nhiệm vụ OG (`DF=1..7` JST, `NO=0..5`) cùng enum/model/loader trong [GameConfigEnums.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs), [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs) & [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs) (`InstantReturnTicket = 55`, `FoodItem = 16`, `AoDailyMissionMetricKind`).
   - Triển khai [PlayerStateService.DailyMission.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DailyMission.cs) (reset theo giờ JST `DailyResetHourJst`, khóa tiến độ khi chưa xong `100001001` để không ảnh hưởng tutorial, tự phát thưởng vào Hộp Quà khi `NOW >= BDR && GVN == 0 -> GVN = 1`, kích hoạt `NO=0` khi đủ 5/5) và hook cập nhật `DMS/PNT/REG/GT` qua [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs), [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs), [PlayerStateService.AlchemyAndShop.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.AlchemyAndShop.cs), [AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AuthAndHomeEndpoints.cs), [QuestAndPartyEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/QuestAndPartyEndpoints.cs), [BattleEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/BattleEndpoints.cs), [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs), [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AlchemyAndShopEndpoints.cs).

3. **Treasure Hunt (`com/hunt/*`):**
   - Bổ sung [TreasureHuntCatalog.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/TreasureHuntCatalog.csv) (`9` tuyến thường trực OG `101..103, 201..203, 301..303` bật sẵn; `10` tuyến event Suối Nước Nóng `1001..1010` giữ `Enabled=false`; `TreasureTimeScale=1.0`), DTO chuẩn `dump.cs` 0-based trong [HuntModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/HuntModels.cs) (xóa stub cũ khỏi [AcademyModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/AcademyModels.cs)), logic trong [PlayerStateService.Treasure.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Treasure.cs) và route `com/hunt/{Status,Summary,MemberChoose,Recommend,Start,Result}` trong [TreasureHuntEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/TreasureHuntEndpoints.cs) + [AoServerApp.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/AoServerApp.cs).
   - Bảo đảm `3` slot `FID=1..3` luôn non-null `HFM`, hỗ trợ kiểm tra điều kiện `JCND`/`HRT`, tính `RWD`, dùng `ApplyMemberExpLocked`, và về ngay bằng `DF=55` / `ceil(remainSec / spec.Cnt)` khớp `TreasureDialogPriceItem__Init`.

### Kết quả kiểm chứng sau sửa lỗi cuối cùng
- **Build (`dotnet build AOPrivateServer.sln --no-restore`):** `0 Warning(s), 0 Error(s)`.
- **SmokeTest (`dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build`):** **`PASS=84, FAIL=0` (9.88s)** trên cả Suites 1–5 (`enums=162`, `tables=32`, `compiled=True`, `CatchAllCount=0`):
  - `5A`: Mở Ch.3 `100003001` (ẩn Ch.4), `100003003` rớt `10050003`, `200003003` mở Area `10` (`REG=10`, `GT=14`, `Flag=1`), Area `10` gather/battle/quest `200003005` (`spt=23, ens=11, p10=2, exp10=12`), theo dõi Degree `2004/1/51`.
  - `5B`: `6` nhiệm vụ theo ngày JST (`NO=0..5`, `DLN` hợp lệ), chạy `0 -> 5/5` kích hoạt `NO=0` (`6/6`) và tự phát `DF=55` vào `Presents`.
  - `5C`: Đủ `6` API `com/hunt/*`, `9` tuyến thường trực (ẩn `1001..1010`), `JCND/HRT`, về ngay bằng `DF=55` (`1->0`), `Running -> Retire -> Idle`, `CatchAllCount=0`.
- **AssetBundles (`python .agents\skills\ao-bundle-builder\scripts\verify_bundle.py --manifest --check-known`):** **`10/10 [PASS]`** (`entries=5591, missing=0, bad_size=0, bad_hash=0`).
- **Tầng 2 Live MuMu Player 12 + Frida (trên bản sao DB `サイファ` + `scripts/ao_e2e.py` audit sạch ở mọi lượt: `0 [CATCH-ALL]`, `0 HTTP 5xx`, `0 Server Ex`, `0 Unity/Fatal Err`, `Frida Patch OK: True`):**
  - **Daily Mission (`デイリー` & `ノーマル`):** Giao diện `ミッション` hiển thị badge đỏ `6`, đếm ngược `あと24時間`, bộ nhiệm vụ đúng ngày JST (`水曜の課題1..5`), phần thưởng gồm icon `即帰還チケット`, và tab `ノーマル` (`com/mission/Title`, `count=23`) không lỗi text/icon. (Đoạn test chuyển tiếp sang Academy sau khi kết thúc trận Area 10 bị chế độ `オート採取中...` tự nhặt giữ nút thoát `<`, nên mức tăng tiến độ `0->5/5` + phát `DF=55` vào Hộp Quà được xác nhận chính qua `SmokeTest 5B`).
  - **Treasure Hunt (`トレジャー` — đủ 6 API & luồng hoàn chỉnh):** `com/hunt/Status` (`slots=3`), hoàn thành `LESSON トレジャー①..③` (`com/tuto/Finish DF=58`), `com/hunt/Summary` (`9` tuyến thường trực OG, ẩn hoàn toàn `1001..1010`), bấm icon vật phẩm mở chuẩn popup `はちみつ`, `com/hunt/Recommend` (`HUNTID=101`, `members=3`, thẻ `BONUS`, bánh xe `28%`), `com/hunt/Start` (`RTN=0`, trừ `-30` Ether, slot đang chạy tự xếp xuống đáy UI với lời thoại Sorel & nút `即帰還 (425, 495)` / `途中棄権`), hộp thoại `即帰還` tính chính xác `1` Cole hoặc `1` vé (`2` sở hữu), `com/hunt/Result` (`DF=55`, `RTN=1`, `SCS=2/3`, `90` Ether + `6` rương trang bị/nguyên liệu có trait + EXP party), và thoát qua `閉じる (910, 502)` -> Học viện mở ngay `Quest2Summary` (**không** còn lỗi đơ UI Học viện).
  - **Chapter 3 & `MQ_03_010` + Voice JP:** Bảng `クエスト` mở đúng `3章 目覚めぬ少女` (`100003001`, Ch.4..7 khóa `?????`). Đối chiếu `QuestMainBar__Init` trong `exportAOJP.c` (`L3999624-3999671`) xác nhận việc ribbon `3章` giữ chữ `未開放` ngay lúc vừa nhấn `受注` là hành vi gốc của client OG (chỉ đổi sang `進行中` khi rebuild list với `STT=3`). Chạm `Marjoram (!)` tải đủ `ADV/mq_03_010.dat` + `22` voice JP thật (`custom:md5(rel)`), hoàn thành `100003001` (`STT=4`) và tự nối sang `100003002` (`STT=3`).
  - **Area 10 (`妖精郷`) Live 3D:** World Map hiện điểm `妖精郷へ`, `FieldEnter2 Area=10` (`SPT=23, ENS=10, GIM=3, NPC=4`) hiển thị 3D `妖精郷` mượt mà, `オート` thu hoạch `6` spot (`SpotPick` tại `11013, 11006, 11012, 11014, 11015, 11007`), chiến đấu đa quái `BT=102010` (wave=2 `Lv15/Lv14 ヴォルフ`, `BattleFinish EXP=8, AET=310, DR=1 [10190001]`) rồi trở lại 3D `妖精郷` không crash/freeze.
  - **Bảo toàn dữ liệu người dùng:** `src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db` (`163,840 B`, `LastWriteTime 12/15/2026 7:58:57 PM`) được khôi phục nguyên vẹn; không còn `ao_private.db.pre_e2e.bak`.

---

## 11. Cập Nhật Vá Lỗi (2026-12-15 23:36) — Fix Hộp Quà Rỗng / Đơ UI Học Viện (`PresentListItem.Init`) & `BattleResultInfo.UpdateItem` Tràn Index

> **Trạng thái:** **HOÀN TẤT VÁ LỖI, BUILD & KIỂM CHỨNG TẦNG 1 (`PASS=85, FAIL=0`, `0 Warning/Error`)** — Tiến trình `AOPrivateServer` đã được dừng sạch trước khi build; save người dùng `ao_private.db` (`188,416 B`) giữ nguyên vẹn, sẵn sàng khởi động lại server từ Launcher để nhận thư quà `水曜の課題1`.

### 1. Hiện tượng & Kết quả Điều tra Từ Logcat + DB Thực Tế (`サイファ`)
1. **Lỗi chính — Hộp Thư hiện số `1` nhưng mở ra rỗng, đóng xong vào `パーティ` bị màn đen & đơ UI:**
   - **Logcat (`23:19:24.193`):** `IndexOutOfRangeException: Array index is out of range.` tại `PresentListItem.Init (.PresentInfo info)` -> `PresentManager.InitItem` -> `UIWrapListBase.CreateList` -> `PresentManager.Init` -> `NetworkManager.<Exec>`.
   - **Dữ liệu `ao_private.db`:** Người chơi vừa hoàn thành `水曜の課題1` (5/5), thư quà `ID=1162` được tạo với `"ITEM": [...], "WTH": [...], "CHR": []`.
   - **Đối chiếu OG (`PresentListItem__Init` trong `exportAOJP.c:3382863-3382883`):** Client chỉ kiểm tra `info.CHR != null` rồi lập tức truy cập `info.CHR[0]` không kiểm độ dài; gặp mảng rỗng `[]` nên bắn ngoại lệ cắt ngang quá trình dựng danh sách (khiến hộp quà trống rỗng) và làm kẹt trạng thái modal/coroutine khi mở tiếp `パーティ`. Đồng thời OG cộng dồn `ITEM.CNT + WTH.CNT` nếu gộp chung trong 1 thư, và tra `MasterData.Wealth.Find(info.ICON)` khi `ICON != 0`.
2. **Lỗi phụ phát hiện trong cùng logcat (`23:12:24.915` lúc đánh quái đầm sen):**
   - **Logcat:** `ArgumentOutOfRangeException: Argument is out of range. Parameter name: index` tại `List<T>.get_Item` trong `BattleResultInfo+<UpdateItem>c__Iterator2.MoveNext()`.
   - **Đối chiếu OG (`BattleResultInfo__Init:3913071-3913235`, `BattleResultInfo__UpdateItem:3913758-3913840`, `ReqBattleFinish:3940615-3940631`):** Client tạo số icon rương theo `API.DR.Length` nhưng lặp mở rương theo `INV_ADD.All.Count`. Trước đây `FinishBattle` đẩy thêm vật phẩm thưởng quest (`CompleteQuestLocked`/`TryAdvanceGatherQuestLocked`, ví dụ `50010001` ở `200001003` hoặc `20090017` ở `200002012`) vào chung `addedItems` (`INV_ADD`) dù không nằm trong `API.DR`.

### 2. Thay Đổi Đã Triển Khai
1. **[PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs):**
   - Thêm `_wealthNameLookupCache` / `_knownWealthDfsCache`, `GetWealthNameLookup()`, `LoadWealthNameLookup()` đọc từ `MasterFile("wealth.json")` (`m_vList`: `DF`, `NAME`), giải phóng trong `InvalidateMasterCaches()`.
   - Tách `NormalizePresentsLocked(PlayerGameState s)` để chuẩn hóa ngày `SND`/`EPR` và chuyển mọi mảng rỗng (`Length == 0`) của `ITEM`/`WTH`/`CHR` sang `null`; gọi ở `GetOrLoadLocked`, `GetHomeSnapshot` và `GetPresentList` nhằm tự vá cả dữ liệu đã cache lẫn `ID=1162` trong `ao_private.db`.
2. **[PlayerStateService.DailyMission.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DailyMission.cs):**
   - Cập nhật `DeliverDailyMissionRewardToPresentBoxLocked` tách mỗi phần thưởng item và wealth thành một `PresentInfoData` riêng đúng chuẩn OG (`TTL` lấy từ `item.json`/`wealth.json`, `ICON = knownWealthDfs.Contains(df) ? df : 0` cho wealth và `0` cho item, luôn gán `null` các mảng còn lại và `CHR = null`).
   - Gọi `NormalizePresentsLocked(s)` trong `GetCommonSyncState`.
3. **[PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs):**
   - Tách `questRewardAdded` khỏi `addedItems` trong `FinishBattle`, truyền `questRewardAdded` vào `TryAdvanceGatherQuestLocked` và `CompleteQuestLocked`, gộp `questRewardAdded` vào `UnlockRecipesForObtainedItemsLocked`, và trả `(anyPartyChanged || questRewardAdded.Count > 0) ? s.Inventory : null` cho `INV` để `INV_ADD` luôn khớp 1:1 với `API.DR` (đã xác nhận qua `InventoryList__Add` rằng client `Remove` theo `ID` trước khi `Add` nên gửi cả `INV` và `INV_ADD` không bị trùng).
4. **[tests/AOPrivateServer.SmokeTest/Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs):**
   - Cập nhật Suite 2G (`fin2003` và `finBoss` `200002012`) xác nhận thưởng quest (`50010001`, `20090017`) đồng bộ qua `INV` trong khi `INV_ADD.RCK.Count == API.DR.Length` khi `QST.ACH.Length > 0`.
   - Thêm assertion trong Suite 5B kiểm tra mọi thư Hộp Quà Daily Mission không chứa mảng rỗng `[]`, tách riêng từng phần thưởng (`ITEM`/`WTH`/`CHR` chỉ có đúng 1 trường khác `null`), và có `SND`/`EPR` hợp lệ.

### 3. Kết Quả Kiểm Chứng Sau Sửa Lỗi Cuối Cùng
- **Dừng tiến trình:** Đã dừng `AOPrivateServer` trước khi build; `AOPrivateServer.Launcher` (`PID 23324`) và giả lập MuMu giữ nguyên.
- **Build (`dotnet build AOPrivateServer.sln --no-restore`):** **`0 Warning(s), 0 Error(s)`**.
- **SmokeTest (`dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build`):** **`PASS=85, FAIL=0` (10.97s)** (`CatchAllCount=0`, đủ Suites 1–5).
- **Save người dùng (`src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db`):** `188,416 B` (`LastWriteTime 12/15/2026 11:19:25 PM`) còn nguyên vẹn, chưa từng bị test ghi đè.

---

## 12. Cập Nhật Vá Lỗi & Hoàn Thiện Hệ Thống (2026-12-16) — 8 Hạng Mục Chung & Fairy Land Area 10 (G1–G5, S1–S3)

> **Trạng thái:** **HOÀN TẤT ĐỦ 8 HẠNG MỤC (`G1–G5` & `S1–S3`), BUILD `0 Warning/Error`, TIER-1 `PASS=94, FAIL=0`, & TIER-2 LIVE MUMU 12 (3 PASS ĐẠT CHUẨN OG)** — Lưu giữ nguyên vẹn save `サイファ` (`221,184 B`) và Android `PlayerPrefs` (`ViArea=1%2C10`), không hardcode ổ đĩa trong diff `19` file tracked, chưa commit/push Git.

### 1. Hiện tượng, Nguyên nhân Gốc & Giải pháp Chi tiết (`G1–G5` Chung + `S1–S3` Area 10)
1. **G1 — Cấp độ & số đợt quái Main/Side Quest toàn `Lv1` ([QuestEnemySpawn.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/QuestEnemySpawn.csv), [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs), [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs)):**
   - *Nguyên nhân:* `SpawnList` dựng điểm quái quest với `segs[5] = 1` và thiếu trường level/wave cấu hình theo từng quest trong CSV.
   - *Khắc phục:* Bổ sung `Level`, `WaveCount` trên `QuestEnemySpawnRow` ([GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs)) và `20` dòng quái quest trong [QuestEnemySpawn.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/QuestEnemySpawn.csv) (`100002003=4`, `100002006=5`, `100003003=8`, `200001003=3`, `200001008=3`, `200001013=4`, `200001016=4`, `200002003=5`, `200002011=6`, `200002012=5`, `200003005=12`, `200003008=15`, `500003009=12`, `500003011=14`, `500004005=8`, `500005003=5`, `500005007=8`, `500005014=14`, `900000001=5`, `900000002=10`; `WaveCount=1`); nối `ResolveQuestEnemySpawn`/`ResolveQuestEnemyLevel` vào `BuildFieldData`, `ParseSpawnListForArea` và `StartBattle` (nâng ngưỡng clamp cấp độ lên `1..99`).
2. **G2 — Vũ khí ngoài gậy tân thủ (`20090017`) hiện skill `NONE` khi vào trận ([PlayerStateService.Equipment.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Equipment.cs), [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs)):**
   - *Nguyên nhân:* Client (`GameUtil.GetSkillList`) chỉ đọc skill từ mảng `INV.EQU`, trong khi `SyncEquipOwnershipLocked` không đồng bộ 2 chiều và bỏ sót đồ đang cầm từ `RCK` sang `EQU`. Đối chiếu AssetBundles xác nhận toàn bộ **`184/184`** skill trang bị đều có sẵn `Direction/Skill/skillcinema_{id:04d}.dat` (trong `747/747` bundle `Direction/*` thuộc PC `Caches` & `version_list_base.json`).
   - *Khắc phục:* Viết lại `SyncEquipOwnershipLocked` dùng `BuildEquippedOwnerMapLocked` & `HasEquipInventoryMismatchLocked` đồng bộ 2 chiều `CON/RCK/CD_EQU <-> EQU` và khử trùng theo `ID` (đồ tháo xuống đưa về `RCK PLC=2 EC=0`); thêm auto-migrate `"equip_rck_to_equ_v1"` cho save cũ (`ao_private.db`).
3. **G3 — Đầy túi ở Học viện vẫn bấm ra map ngoài được ([PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs), [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs)):**
   - *Nguyên nhân:* API `home/gate/Info` trả thiếu danh sách `INV` nên client không kích hoạt kiểm tra tràn túi (`CNT > SZ`).
   - *Khắc phục:* Bổ sung `GetGateInfoWithInventory` trong `PlayerStateService.Field.cs` và gán `INV = inv` trong `HandleGateInfo` để client tự chặn đúng chuẩn OG khi `CNT > SZ` (`101/100` bật `ADV/full_ruck.dat` của Bergamot, `100/100` vẫn cho xuất phát).
4. **G4 — Nút `+` mở rộng Túi (`リュック`) / Kho (`コンテナ`) bị đơ UI ([FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs), [TutorialAndFieldModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/TutorialAndFieldModels.cs)):**
   - *Nguyên nhân:* Thiếu `4` endpoint `/aoserver/nat/api/com/ruck/{Show,Enlarge}` và `/aoserver/nat/api/com/container/{Show,Enlarge}`.
   - *Khắc phục:* Thêm `AoStorageKind` (`Rucksack=1, Container=2`) trong [GameConfigEnums.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs) + [EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv), `7` key cấu hình trong [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv) (`RuckExpandStep=50`, `RuckExpandCostCole=10`, `RuckExpandMaxCount=28`, `ContainerExpandStep=100`, `ContainerExpandCostCole=100`, `ContainerExpandMaxCount=25`, `ContainerAutoMoveMinChapter=5`), MessagePack model 0-based `StrageExpandDetailData`/`StrageExpandInfoData`/`StrageExpandResponse`, `GetStorageExpandStatus`/`EnlargeStorage` (`PlayerStateService.Field.cs`) và đủ `4` route.
5. **G5 — Phân tách Túi dã ngoại (`RCK`) vs Kho Học viện (`CON`) & `HomeEnterData.MVD` ([PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs), [AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AuthAndHomeEndpoints.cs)):**
   - *Cơ chế OG:* `RCK` (`100 -> 1,500`) là túi mang ra map & chứa trang bị/vật phẩm nhặt lúc đầu; `CON` (`500 -> 3,000`) là kho cất nguyên liệu tại Học viện (UI mở sau khi xong Chương 5).
   - *Khắc phục:* Thêm `RuckExpandCount`/`ContainerExpandCount`, `GetEffectiveRucksackSize`/`GetEffectiveContainerSize`, `SyncInventoryCounts(inv, s)` theo state, `GetHighestClearedMainChapterLocked`, và `EnterHome(acc)` gọi từ `home/Enter` trả `MVD` tự chuyển nguyên liệu `CATEG == 11 && HLD == 0 && EC == 0` từ `RCK -> CON` khi từ dã ngoại về Học viện và đã qua tối thiểu Chapter `ContainerAutoMoveMinChapter` (`5`); đồng bộ `EffectiveSize` trong [PlayerStateService.Grow.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Grow.cs) & [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs) và siết `DisposeInventoryItems`/`DropInventoryItems`/`MoveInventoryItems` trong `PlayerStateService.Field.cs`.
6. **S1 — Splash Art `10_Field_Title` khi vào Area 10 (`妖精郷`) lần đầu ([scripts/ao_e2e.py](file:///e:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py)):**
   - *Nguyên nhân:* Client lưu danh sách khu vực đã xem trong Android `PlayerPrefs` (`ViArea`), trước đó phiên E2E ngày `2026-12-15` đã ghi sẵn `"1%2C10"` lên giả lập.
   - *Khắc phục:* Bổ sung cơ chế backup/restore `PlayerPrefs` và lệnh `reset-area-title` / `--reset-area-title` vào [ao_e2e.py](file:///e:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py) để cô lập môi trường kiểm thử mà không làm mất `PlayerPrefs` của người dùng.
7. **S2 — Trụ Teleport Gate `14` ở Area 10 sáng sẵn khi chưa kích hoạt ([PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs)):**
   - *Khắc phục:* Gỡ lệnh cấp sẵn `GT=14` trong `EnsureArea10UnlockedLocked` đối với tiến trình mới; theo thống nhất giữ nguyên `GT=14` trên save hiện tại `サイファ`.
8. **S3 — Quái thường Area 10 (`102001..102010`) spawn sai quái Area 1 ([FieldEnemyZone.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/FieldEnemyZone.csv), [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs)):**
   - *Khắc phục:* Thêm `OverrideEnemyDF` trên `FieldEnemyZoneRow` & [FieldEnemyZone.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/FieldEnemyZone.csv), cấu hình chuẩn OG (`102001..102002 -> 501 Lv12`, `102010 -> 501 Lv13`, `102006 -> 204 Lv13`, `102003..102004 -> 204 Lv14`, `102007..102009 -> 1203 Lv15`, `102005 -> 13106 Lv15 ForceSolo=1`), áp dụng trong `ParseSpawnListForArea`.

### 2. Kết Quả Kiểm Chứng Tầng 1 & Tầng 2 (`MuMu 12`)
- **Tầng 1 ([AOPrivateServer.SmokeTest](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs) — cập nhật Suite 5A & bổ sung Suite 6 `6A..6G`):**
  - `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
  - `SmokeTest`: **`PASS=94, FAIL=0`**, `CatchAllCount=0`, config runtime `enums=164, tables=32, compiled=True`; đã tạo lại bộ [tests/checkpoints/](file:///e:/PostGitHub/AOPrivateServer/tests/checkpoints/) qua `python scripts\ao_e2e.py checkpoints`.
- **Tầng 2 Live MuMu (`127.0.0.1:16416` — 3 Pass trên bản sao DB tạm, bảo toàn save chính):**
  - *Pass 1:* `RCK 101/100` kích hoạt `home/gate/Info` + `ADV/full_ruck.dat` chặn rời Học viện.
  - *Pass 2:* Mở rộng túi `com/ruck/Show` (`CNT=0/28, NOW=100, NEXT=150, PRC=10`) -> `com/ruck/Enlarge` (`ERR=0, CNT=1/28, NOW=150`, Cole `11,350 -> 11,340`) -> mở lại `でかける` vào World Map bình thường.
  - *Pass 3:* Đặt lại tạm `ViArea` area `10` -> hiển thị chuẩn splash `10_Field_Title` (`妖精郷 ようせいきょう`), đụng `BT=102002` spawn `Lv12 インプ` (`DF=501`, rớt `10330001`), và nhân vật cầm `トネリコのメイス` (`ID=1140`, auto-migrate `RCK -> EQU`) hiện đủ lục giác Active Skill trong trận (hết lỗi `NONE`), kết thúc trận sạch.
  - Cả 3 Pass đều đạt `[CATCH-ALL]: 0`, `HTTP 5xx: 0`, `Server Ex: 0`, `Unity/Fatal Err: 0`, `Frida Patch OK: True` (Pass 3 `AUDIT RC: 0`, `Server lines: 125`).
- **Bảo toàn & An toàn Repo:** `src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db` (`221,184 B`) và MuMu `PlayerPrefs` (`<string name="ViArea">1%2C10</string>`) nguyên vẹn, không còn file `.pre_e2e.bak`/`.xml` sót; diff `19` file tracked không chứa đường dẫn ổ đĩa cứng; chưa commit/push Git.

---

## 13. Kiểm Tra & Vá Lỗi Sau Test Live (2026-12-17) — Day/Night Battle Guard, Ether `#3EFFCF`, Equip Gender & Fairy Land Area 10

> **Trạng thái:** **HOÀN TẤT ĐỦ 4 HẠNG MỤC THEO PHƯƠNG ÁN ĐÃ CHỐT, BUILD `0 Warning(s), 0 Error(s)`, TIER-1 `SmokeTest PASS=95, FAIL=0` (`CatchAllCount=0`, `compiled=True`)** — Save người dùng `ao_private.db` (`229,376 B`) nguyên vẹn; chưa commit/push Git (`Develop`).

### 1. Kết Quả Đối Chiếu 5 Nguồn OG `v3.15.3` & Nguyên Nhân
1. **Ban đêm đánh Puni bị trộn thêm `グレイウーズ` (`401` — quái ban ngày):**
   - `enemy.json` xác nhận `401 グレイウーズ` chỉ hoạt động ban ngày (`06:00–18:00`), `301 ウォルフ` chỉ ban đêm (`18:00–06:00`), còn `3101 ぷにぷに` hoạt động `24/7`.
   - Ghidra (`Game_Sunlight_TimeManager___cctor` / `MoverUpdate_Normal`) và `dump.cs` (`APIBattleStart.Request`) chứng minh đồng hồ ngày/đêm chạy cục bộ ở client (`360.0s`/ngày), request `battle/Start` chỉ gửi `[Key(0)] public int BT;` (không gửi giờ). Vì [FieldEnemyZone.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/FieldEnemyZone.csv) gán `CompanionMixDFs=401` cho `3101` và `RollCompanionEnemyDf` không đối chiếu `TimeMask12`, trận Puni ban đêm bị trộn `401` vào wave.
2. **Chữ số lượng Ether (`11,280`) chuyển màu xanh ngọc thay vì trắng (`EtherUIShowBlue.png`):**
   - Đo pixel đạt **`RGB(62, 255, 207)` = `#3EFFCF`**, khớp chính xác từng byte với `m_sAddColor` (`Color32(62, 255, 207, 255)`) trong `Game_UI_Status_Base___ctor` (`exportAOJP.c`).
   - Khi nhận Ether, `Game_UI_Status_Base__Lerp` đổi chữ sang `#3EFFCF` trong lúc nhảy số và chỉ trả trắng khi `value == target`. Nếu UI header chạy lại `Game_UI_Status__Init` đúng lúc animation chưa kết thúc, `Init()` gán `m_iDispMana = target` mà không reset màu về `Color.white` (bug nhỏ có sẵn của APK OG). Theo quyết định người dùng: giữ nguyên hành vi OG, không thêm hook Frida.
3. **Trang bị Nam/Nữ (`SexEquipWrong.png`) & Công thức Giáp trong Synthesis:**
   - Đối chiếu `item.json` cả JP & EN (`0` khác biệt): **`136/136` mũ (`CATEG=31`, gồm `30010003`) đều là Unisex** (`EQU_GND = [{1,1},{2,1}]`); `30020071 冒険者の衣服` cũng là Unisex; chỉ thân áo `CATEG=32` có `♂`/`♀` (`30020001♂` vs `30020002♀`..`30020090♀`) mới khóa giới tính qua `MasterItem__IsEnableOK`.
   - Kiểm tra `ao_private.db`: cả `5/5` công thức mũ/giáp đã mở đều là Unisex; cụm đồng phục Học viện đầu game (`30020001♂`, `30020002♀..006♀`, `30020005`, `30020070`) chưa mở vì save chưa nhặt được `10270001 絹糸`. Theo quyết định người dùng: giữ nguyên trọng số rớt `10270001` trong `GatherDropPool.csv`.
4. **Spawn Quái & Bảng Drop tại Fairy Land (`Area 10 妖精郷`):**
   - Kiểm tra xác nhận client/unpack không chứa bảng tĩnh ánh xạ per-spot → `EnemyDF`/`LV`; `1203 アーヴァンク` (*Afanc*) và `13106 でかぷに` (*Giant Puni*) thuộc Dungeon `煌めく小山` (`enemy.json`), không phải quái mặt đất Area 10.
   - Bốn loài quái mặt đất chuẩn OG tại `妖精郷`: `501 インプ` (Imp), `204 シェリーコート` (EN: *Purple Cap*), `3101 ぷにぷに` (Puni Puni), `401 グレイウーズ` (Gray Ooze).
   - Đồng thời `areaInfo.json` xác nhận Area 10 dùng **`eSunlightKind=2`** với `aFixedSunlight` cố định (ánh sáng mùa xuân `常春の七彩` vĩnh cửu) và `SpawnList_10_001.txt` để mọi spawner (`4/1`, `31/1`, `2/1`, `3/1`) là `111111111111` (24/7).

### 2. Các Thay Đổi Đã Thực Hiện
1. **[FieldEnemyZone.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/FieldEnemyZone.csv):**
   - Area 1 dòng `3101`: xóa `401` khỏi `CompanionMixDFs`.
   - Area 10 (`102001..102010`): gỡ bỏ hoàn toàn `1203` & `13106`, áp dụng Phương án 2 bám `eKind` gốc trong `SpawnList_10_001.txt`: `102001..002` (`501`, Lv `8`), `102010` (`501`, Lv `9`), `102006` (`204`, Lv `10`), `102003..005` (`3101`, Lv `10`), `102007..009` (`401`, Lv `11`, `TimeMask12=111111111111`), cập nhật `CompanionMixDFs` an toàn giữa `501|204|3101|401`.
2. **[EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv):**
   - Bổ sung `10140003 フェアリーバター` vào pool của `204 シェリーコート` (`45/30/25`).
   - Sửa pool `1203 アーヴァンク` (cho Dungeon `煌めく小山` sau này) về đúng `enemy.json`: `10710004 クローバー` (`50`), `10710003 四つ葉のクローバー` (`25`), `10080001 ジギタリスの葉` (`25`).
3. **[PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs):**
   - Thêm `GetSpotTimeMask12`, `IsCompanionTimeCompatible`, và cập nhật `RollCompanionEnemyDf(leadDf, areaId, battleSpotNo, spot)` trong `StartBattle` để lọc bỏ mọi `companion` có giờ hoạt động hẹp hơn `leadSpot`.
4. **[PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs) & [PlayerStateService.Equipment.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Equipment.cs):**
   - Thay `HashSet<int> AllowedGenders` bằng `Dictionary<int, int> EquipGenderFlags` (`GEN -> ENB`), đối chiếu khớp 1:1 `MasterItem__IsEnableOK` trong `CanCharacterEquip` (giữ ngoại lệ `DefaultHeroBodyDf = 30029999`).
5. **[tests/AOPrivateServer.SmokeTest/Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs):**
   - Cập nhật Suite `5A` & `6F` theo Area 10 Phương án 2 (`[501, 204, 3101, 401]`, `102008` `401` 24/7).
   - Bổ sung Suite `6H`: chạy `50` lần `BT=12003` (`3101` 24/7) đảm bảo `0` con `401`/`301`, `15` lần `BT=12002` (`401`) đảm bảo `0` con `301`, và kiểm tra lọc/chặn giới tính `30020001♂` vs `30020002♀` + cho phép mũ Unisex `30010003` trên `equip/Info`, `equip/Choose`, `equip/Recommend`.

### 3. Kết Quả Kiểm Chứng
- `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`** (`5.57s`).
- `dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build`: **`PASS=95, FAIL=0` (`12.79s`)**, `CatchAllCount=0`, `compiled=True` (`32` bảng CSV / `164` enum).
- `src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db` (`229,376 B`) nguyên vẹn; chưa commit/push Git.

---

## 14. Hoàn Thiện 4 Tính Năng Cường Hóa Chuẩn OG JP `v3.15.3` (`強化メニュー`) (2026-12-17)

> **Trạng thái:** **HOÀN TẤT ĐỦ 4 HỆ THỐNG CƯỜNG HÓA (`装備強化`, `材料強化`, `特性変更`, `品質上限突破`) + AUTO-MIGRATE `"enhance_qtexp_lvcap_v1"`, TIER-1 `SmokeTest PASS=101, FAIL=0` (`0` Warning/Error, `CatchAllCount=0`, `34` bảng CSV / `169` enum), TIER-2 LIVE MUMU 12 (`[AUDIT] rc=0`).** Save `ao_private.db` (`229,376 B`, `sha256: a5ea3d0d3168...`) được hoàn nguyên nguyên vẹn từng byte; chưa commit/push Git (`Develop`).

### 1. Kết Quả Đối Chiếu OG & Nguyên Nhân Gốc Từng Lỗi
1. **Bug Kẹt Nút `+` ở `特性変更` (`OverwriteSkillWindow.OnChangeFeed`):**
   - *Nguyên nhân:* `HandleOverwritePickTrait` trước đây không gắn `INV` vào `OverwritePickTraitResponse`, đồng thời `PickOverwriteTrait` gán `WTH_COSTS` dưới khóa giả `"1"` (chỉ có Cole `TYPE=1`). Trên client (`OverwriteSkillWindow.Init` & `OnChangeFeed` trong `exportAOJP.c`), lần bấm `+` đầu tiên tạo prefab `SkillSearchWindow` trống trước rồi mới gọi `m_vTraitList.AllAndContainerConditional` -> nổ `NullReferenceException` trước khi khởi tạo UI/nút đóng; các lần bấm `+` tiếp theo tái sử dụng instance chưa init nên chết vĩnh viễn.
   - *Chuẩn OG:* `WTH_COSTS` phải keyed theo `item.ID.ToString()` và chứa đủ cả Ether (`TYPE=2`, `500 * skillLV * rarity`) lẫn Muỗng Tiên (`TYPE=4`, `2 * skillLV * rarity`); `ENABLED_TRT` lấy từ `skill.json` (`CategoryList` có `iInventoryKind == 0`, gồm `375` trait hợp lệ cho trang bị như `101501` `HP強化`, loại trừ `210` trait vật phẩm như `100101` `品質上昇` để cảnh báo đúng checkbox).
2. **`品質上限突破` Trống `所持数 0` (`eFLOOD = 3`):**
   - *Nguyên nhân:* [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AlchemyAndShopEndpoints.cs) map nhầm `/forge/QualitySummary` (thiếu `/` trước `quality/`) trong khi `APIBase.GetActionName()` tách CamelCase của `APIForgeQualitySummary` thành **`/forge/quality/{Summary,Info,Enforce}`**, khiến toàn bộ lời gọi rơi vào Catch-All.
   - *Chuẩn OG (`CompositeQualityLimitDialog` & `Game_UI_Status.floodDisp`):* Hiển thị nguyên liệu `Wealth DF=86` (`リミットフラッド`), lọc trang bị thỏa `QTY >= 100`, `STT.LV >= 60`, `QTYLM < 120`, không do nhân vật `< Lv 50` mặc (`LimitFloodMinEquipCharaLv = 50`), tiêu thụ `1` `DF=86` để nâng `QTYLM = 120`.
3. **`装備強化` (`/forge/*`) & `材料強化` (`/respire/*`) Trước Đây Bị Dùng Chung Stub Sai Chuẩn:**
   - *Chuẩn OG (ARM64 `libil2cpp.so` + `CompositeEquipInfo` + `CompositeMaterialInfo` + `GameUtil`):*
     - Đường cong EXP cấp độ `1..59`: `Formula(3.0, 20000, 60, 10)` + bảng cứng 40 bậc `Lv 60..99` (`20000..1286442`).
     - Đường cong QTEXP `1..100`: `Formula(6.5, 2500000, 100, 10)` + bảng cứng 20 bậc `QTY 101..120` (`2625599..5172378`).
     - Bậc sao -> trần cấp `LVCAP`: `20` (☆1: 1..29), `30` (☆2: 30..59), `40` (☆3: 60..79), `50` (☆4: 80..89), `60` (☆5: 90..100 & ☆6: 101..109), `70` (☆6: 110..119), `80` (☆7: 120); không ghi đè trường `QUA` (số lần dùng Dụng cụ tiên).
     - Phí Ether `装備強化`: `Sum(Clamp(mat.STT.LV, 1..100) * 100)`; chỉ phôi trang bị cùng `DF` mới cộng `QTEXP` & mở `LVCAP`; hỗ trợ dầu cường hóa `CATEG 51/52/53/55`.
     - Phí Ether `材料強化` (`/respire/Fusion`): `(addedQtExp / 16) + 100`, chỉ nhận phôi cùng `DF` và tự nâng `QUA` của Dụng cụ tiên khi phẩm chất vượt ngưỡng.

### 2. Các Thay Đổi Đã Thực Hiện (Tuân Thủ Chốt 4 Ý Người Dùng)
1. **Config CSV & C# Enum ([GameConfigEnums.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs), [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs), [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md)):**
   - Thêm `AoItemCategory.None/WeaponOil(51)/ArmorOil(52)/AccessoryOil(53)/LimitStar(54)/UniversalOil(55)`, `AoWealthType.LimitFlood(86)`, `AoEnhanceFeedKind(Equip/Oil)` và đồng bộ vào [EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv).
   - Tạo [EquipQualityTier.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EquipQualityTier.csv) (`8` bậc OG `20..80`) và [EquipEnhanceFeed.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EquipEnhanceFeed.csv) (`13` dòng EXP dầu & phôi).
   - Cập nhật [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv): `DefaultEquipLvCap=20`, `QualityExpCoef*`, `ForgeEtherPerFeedLv=100`, `RespireEtherDivisor=16`, `RespireEtherBase=100`, `OverwriteSpoonMultiplier=2`, `OverwriteEtherBase=0`, `OverwriteEtherPerPoint=500`, `LimitFloodCost=1`, `LimitFloodTargetQualityLimit=120`, `LimitFloodMinQty=100`, `LimitFloodMinLv=60`, `LimitFloodMinEquipCharaLv=50` (chưa bán `DF=86` trong Shop).
2. **Modular Logic & Endpoints ([PlayerStateService.Enhance.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Enhance.cs), [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AlchemyAndShopEndpoints.cs), [PlayerStateService.AlchemyAndShop.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.AlchemyAndShop.cs), [PlayerStateService.Equipment.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Equipment.cs)):**
   - Di dời toàn bộ logic cường hóa khỏi `PlayerStateService.AlchemyAndShop.cs` sang file mới `PlayerStateService.Enhance.cs`.
   - Sửa route `/forge/quality/{Summary,Info,Enforce}` (giữ alias cũ), tách riêng `forge/*`, `respire/*`, `alchemy/overwrite/*` (`PickTrait` trả đủ `INV` + `WTH` + `WTH_COSTS[item.ID]` + `375` `ENABLED_TRT`), xử lý `ERR=1 + POP` khi thiếu Ether/Spoon/LimitFlood hoặc nhân vật `< Lv 50`, đồng bộ `PNT`/`DMS`/`TUTO`, và thêm ràng buộc `CanCharacterEquip` chặn nhân vật `< Lv 50` mặc đồ `QTYLM > 100`.
3. **Đồng Bộ Item Mới & Auto-Migrate Save Cũ ([PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs), [StarterStateBuilder.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/StarterStateBuilder.cs)):**
   - Cập nhật `CreateInventoryItem`, `CreateFromStarterRow`, `CreateCompanionJoinData` tính chuẩn `QTEXP`, `LVCAP`, `LVBRK`.
   - Bổ sung migration `"enhance_qtexp_lvcap_v1"` trong `GetOrLoadLocked` tự chuẩn hóa `QTEXP`, `LVCAP`, `LVBRK`, `STT.EXP` khi mở save `サイファ` mà không xóa đồ hay làm mất `LV`, `TRT`, `QUA` hoặc tiến độ cốt truyện.

### 3. Kết Quả Kiểm Chứng 2 Tầng
- **Tầng 1:**
  - `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
  - `dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build`: **`Summary: PASS=101, FAIL=0 (12.79s)`**, `CatchAllCount == 0` (`34` bảng CSV / `169` enum, gồm Suite `7A–7E` mới kiểm đủ 4 hệ thống cường hóa, khóa `Lv50`, oil matching, `PickTrait` + `Overwrite`, `Respire` nâng `QUA` Dụng cụ tiên `3->5`, và auto-migrate `"enhance_qtexp_lvcap_v1"`).
- **Tầng 2 Live MuMu 12 (chạy trên bản sao an toàn của DB `サイファ`, đã khôi phục nguyên bản từng byte):**
  - `特性変更`: `OverwritePickTrait (ID=1207) -> traits=23, enabledTrt=375`; mở popup `+` -> vào `アイテム/材料` hiển thị đúng toàn bộ `23` nguyên liệu có trait kèm chi phí Muỗng Tiên (`2` / `4`) -> bấm `X` đóng về `OverwriteSkillWindow` -> bấm `+` lần 2 mở lại `SkillSearchWindow` mượt mà (`0` treo, `0` lỗi Unity).
  - `品質上限突破`: Gọi `POST /aoserver/nat/api/home/forge/quality/Summary` (`HTTP 200`, `0` `[CATCH-ALL]`).
  - `装備強化`: Chọn `冒険者の衣服` (`QTY=50`) hiển thị chính xác `Lv 1/30 (あと 10)` và `品質 50 (あと 3,794)`.
  - `AO E2E AUDIT`: `Server lines=90`, `[CATCH-ALL]=0`, `HTTP 5xx=0`, `Server Ex=0`, `Unity/Fatal Err=0`, `Frida Patch OK=True`.

---

## 15. Hoàn Thiện Passive Hậu Chiến (`USSKL`/`SKL`) & Điều Chế Giả Kim Chuẩn OG JP `v3.15.3` (2026-12-18)

> **Trạng thái:** **HOÀN TẤT PASSIVE HẬU CHIẾN (`181`/`117`/`118`) + ĐIỀU CHẾ GIẢ KIM (`/alchemy/{PickTrait,Confirm,Alter}`) + AUTO-MIGRATE `"alchemy_exn_v1"`, TIER-1 `SmokeTest PASS=107, FAIL=0` (`0` Warning/Error, `CatchAllCount=0`, `34` bảng CSV), TIER-2 LIVE MUMU 12 (`[AUDIT] rc=0`).** Save `ao_private.db` (`229,376 B`, `sha256: 0A8D30DA45...CCE6E8ED`) được khôi phục nguyên vẹn từng byte; chưa commit/push Git.

### 1. Kết Quả Đối Chiếu OG & Vấn Đề Kỹ Thuật Đã Xử Lý
1. **Passive Hậu Chiến (`APIBattleFinish.Request.USSKL` -> `BattleFinish.SKL`):**
   - Đối chiếu `exportAOJP.c` & `BattleResultInfo__Init`:
     - `181 (0xb5) eBATTLE_EXP_UP`: Client hiển thị toast khi `skill.category < 1` (passive nhân vật như `413601` ネルケ / `418001` ライザ; trait trang bị `1039xx` `cat=35` vẫn cộng thưởng EXP ngầm). Áp dụng **thuần `Math.Floor`** theo chốt người dùng (`baseExp * rate < 1` -> `0`).
     - `117 (0x75) eSTEAL_ETHER`: Client chỉ lấy tối đa `1` lần trộm mỗi quái; áp dụng **50% lượng Ether quái rơi (tối thiểu 5/quái)** theo chốt người dùng.
     - `118 (0x76) eTREASURE_ADD`: Client nhân đôi hiển thị bằng `RemoveRange(DR.Length / 2, DR.Length / 2)` và gắn nhãn `x2`, do đó server chỉ nhân đôi rương rơi thường trên trận **không phải Boss (`IsBoss == false`)** khi có ít nhất 1 `118` hợp lệ (không stack), xuất đúng `2*N` item khớp `DR` & `INV_ADD`.
   - Ngăn spoofing: Server dựng map quyền sở hữu thực từ `EQU` (`TRT` + `SPC` theo ngưỡng `QTY`) & `chara.json` (`GetCharaSkillLookup()`, loại trừ skill bị `OverrideId` thay thế) trên các thành viên thuộc `FRM`, kiểm tra cả loại skill lẫn số bản sao cho phép.
2. **Hệ Thống Điều Chế (`調合` — `/alchemy/{PickTrait,Confirm,Alter}`):**
   - *Cạm bẫy chống crash (`AlterExecuteWindow__UpdateConfirm` & `AlterCandidateSkillItem__Init`):* Client kiểm `if (TRC != null && TRC.Length < 2)` rồi đọc ngay `TRC[0]` và gọi `float.Parse(LWP)`. Bắt buộc trả **`TRC = null`** (tuyệt đối không trả `[]`) khi không có trait kế thừa hợp lệ, đồng thời luôn format `LWP` dạng `"1"` / `"0.5"` / `"0.333"` theo `CultureInfo.InvariantCulture`.
   - *Phẩm chất & `品質上昇 (127)`:* Chỉ cộng hiệu ứng `127` từ các ô **`MAT`** (`※特性継承枠に設定しても品質は上がりません`), bỏ qua ô `FREE`. Đại Thành Công (`GRT = 1`) tỉ lệ `20%` (tắt trong Tutorial `TUTO.DF > 0`) cộng chuẩn OG (`<=59 -> +15`, `60..79 -> +10`, `>=80 -> +5`, trần `100`, không nhân EXP).
   - *Kế thừa, Tăng bậc & Tổ hợp Trait:* Khi dùng ô `FREE` tương thích -> `100%` (`LW=1` `確定`) hoặc `50%/50%` nếu đủ điều kiện nâng bậc/tổ hợp; khi chỉ có `MAT` -> trọng số theo số lần xuất hiện, nâng bậc `2/3` vs `1/3` (`66.7%`/`33.3%`, cần `3` phôi từ `Lv13+`), và tự kích hoạt `10` công thức tổ hợp `category=7` trong `skill.json`. Phí Muỗng Tiên trong điều chế là **`1x` (`skillLV * rarity`)** khớp `AlterExecuteWindow__OnExtraMaterialChange` (khác `2x` ở `特性変更`).
   - *Thang EXP Giả kim:* Dùng `ALT.EXP` từ `item.json` cùng thang **`EXN = LV * 20`** theo chốt người dùng, kèm migration `"alchemy_exn_v1"` nâng `EXN` của save `サイファ` từ `21 -> 140` mà giữ nguyên `LV = 7` (clamp `EXP`).
   - *Lưu ý khi kiểm thử live:* MuMu E2E cần bật sẵn `frida-server` trong container (`/data/local/tmp/frida-server -D`), đóng popup `Mission` (`908, 56`) lẫn `News WebView` (`932, 26`) trước khi mở `Menu`, và dùng đúng `スキル強化 Lv1` trên công thức trang bị nếu muốn kiểm nhánh `TRC != null` (vì trait trang bị `InventoryKind=0` bị lọc khỏi vật phẩm tiêu hao như `ぷにボール`, giúp xác nhận nhánh `TRC=null` thực tế trên client).

### 2. Các Thay Đổi Đã Thực Hiện
1. **CSV Config & Enum ([GameConfigEnums.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs), [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs), [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv), [EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv), [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md)):**
   - Thêm enum `AoSkillEffectKind` (`None=0, StatusFix=101, StatusRate=102, DamageRate=103, StealEther=117, TreasureAdd=118, QualityUp=127, BattleExpUp=181, Composite=201`).
   - Cập nhật `InitAlchemyExn=20`, `AlchemyNextExpMultiplier=20` và thêm `AlchemySpoonMultiplier=1`, `AlchemyMaxQuality=100`, `AlchemyUseMasterExp=1`, `AlchemyUseMasterEtherCost=1`, `AlchemyGreatSuccessRate=20`, `AlchemyGreatSuccessBonus*`, `AlchemyEnableTraitRankUp=1`, `AlchemyRankUp3MatMinLv=13`, `AlchemyEnableTraitCombo=1`, `BattleExpUpMaxBonusRate=2.0`, `BattleExpUpMinBonus=0`, `StealEtherRate=0.5`, `StealEtherMinAmount=5`.
2. **Master Caches, DTO & Migration ([TutorialAndFieldModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/TutorialAndFieldModels.cs), [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs), [PlayerStateService.Enhance.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Enhance.cs)):**
   - Đổi `AlchemyConfirmItemData.TRC` thành nullable `CandidateSkillData[]?`.
   - Mở rộng `ItemMasterData` (`AltCst/AltLv/AltExp/RecipeMaterials/SpcSkills`), hợp nhất `SkillMasterLookup` (`ById`, `ByFamilyLv`, `EquipValidIds`, `ComboRules`), thêm `GetCharaSkillLookup()`, và thêm migration `"alchemy_exn_v1"`.
3. **Passive Hậu Chiến & Điều Chế ([PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs), [BattleEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/BattleEndpoints.cs), [PlayerStateService.AlchemyAndShop.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.AlchemyAndShop.cs), [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AlchemyAndShopEndpoints.cs)):**
   - Triển khai `EvaluateBattleFinishPassivesLocked` và cập nhật log `HandleBattleFinish`.
   - Triển khai `PickAlchemyTrait`, `IsTraitCompatibleForRecipe`, `EvaluateAlchemyLocked`, cập nhật `ConfirmAlchemy` & `ExecuteAlchemy`, và nối đủ 3 route `/alchemy/{PickTrait,Confirm,Alter}`.
4. **Kiểm Thử ([tests/AOPrivateServer.SmokeTest/Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs)):**
   - Bổ sung Suite `8A–8F` kiểm đầy đủ `181` (floor + stack + anti-spoof), `117` (steal 1 lần/quái), `118` (nhân đôi drop thường & bỏ qua Boss), `/alchemy/PickTrait`, `/alchemy/Confirm` (`TRC=null`, `100105` `MAT` vs `FREE`, lọc consumable vs trung gian, RankUp `0.667`/`0.333` & `0.5`/`0.5`, Combo `102202`, `FREE` `確定`, `EQU`), `/alchemy/Alter` (Ether/Spoon/EXP/ERROR guards) và migration `"alchemy_exn_v1"`.

### 3. Kết Quả Kiểm Chứng 2 Tầng
- **Tầng 1:**
  - `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
  - `dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build`: **`Summary: PASS=107, FAIL=0 (13.81s)`**, `CatchAllCount == 0`.
  - `python scripts\ao_e2e.py checkpoints`: Đã cập nhật cả `4` checkpoint trong [tests/checkpoints/](file:///e:/PostGitHub/AOPrivateServer/tests/checkpoints/).
- **Tầng 2 Live MuMu 12 (bản sao `ao_private.db`, đã hoàn nguyên từng byte):**
  - `HomeEnter` -> `サイファ` (`錬金 Lv 7`, thanh EXP khớp `EXN=140`) -> `Menu -> 調合 -> アイテム -> ぷにボール`:
    - `Recipe` & `Confirm` mở `AlterExecuteWindow` với `TRC=null` (`特性: なし`, `獲得 Pt 16`, `80` Ether, `0` crash Unity).
    - `PickTrait -> アイテム／材料` chọn `折れた棒` (`スキル強化 Lv1`, `1` Muỗng) -> `Confirm` cập nhật slot `1/1` kèm `1` Muỗng -> `Alter` thực thi thành công (`ERR=0, GRT=0, QTY=31, TRT=0, ALC=Lv7(17/140)`), trừ `-1 Spoon` (`6->5`) và `-80 Ether` (`11,550->11,470`).
  - `AO E2E AUDIT`: `Server lines=107`, `[CATCH-ALL]=0`, `HTTP 5xx=0`, `Server Ex=0`, `Unity/Fatal Err=0`, `Frida Patch OK=True`.
- **Save & Git:** Save `ao_private.db` (`229,376 B`, `sha256: 0A8D30DA45B0B42235C34FCF0E82696F0B73A8F3C1ACE664D2E1ED97CCE6E8ED`) giữ nguyên vẹn; chưa `git commit`/`git push`.

---

## 16. Nghiệm Thu & Cập Nhật Rules / Skills / Hook (`/learn` — 2026-12-18 Tối)

- **Đã áp dụng theo phê duyệt của người dùng (`7` mục chính + `2` mở rộng kỹ thuật):**
  1. [AGENTS.md](file:///e:/PostGitHub/AOPrivateServer/AGENTS.md) (`11,352` bytes < `24,000` bytes): Thêm `§4 mục 9` cấm tự bịa dữ liệu Server-Only, bắt buộc phân tách `[Xác minh OG]` vs `[Thiếu Data OG / Server-Only]` trong `/plan`, và xác minh Quirk APK gốc trước khi vá/hook.
  2. [ao-og-research/SKILL.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-og-research/SKILL.md): Bổ sung quy tắc split multi-token CamelCase (`APIBase.GetActionName()`), kiểm `null` vs `[]` & `Parse` (`PresentListItem`, `AlterExecuteWindow`), kiểm bundle trước khi tải, **OG Data Provenance Matrix**, và **OG Client Quirk Check**.
  3. [ao-server-implement/SKILL.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/SKILL.md): Đồng bộ danh sách Models/Endpoints/Partials hiện hành, nhắc chuẩn Server-Only CSV và Idempotent Legacy Save Migration (`AppliedMigrations`), dẫn chiếu `#1–#32`.
  4. [protocol_pitfalls.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md): Bổ sung `10` cạm bẫy `#23–#32` (`SpawnList >= 100_000_000`, `PresentListItem.Init` `1:1`, `BattleFinish` `INV_ADD == DR`, `INV.EQU`, `home/gate/Info INV`, `TimeMask12` & gender armor, `OverwritePickTrait` anti-freeze, `/forge/quality/*` & `Lv50`, `Confirm` `TRC=null` / `品質上昇` `MAT`-only / `1x` Spoon, passive `181`/`117`/`118`).
  5. [ao-mumu-e2e-test/SKILL.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-mumu-e2e-test/SKILL.md) & [mumu_coords.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-mumu-e2e-test/references/mumu_coords.md): Gỡ đường dẫn `E:\PostGitHub\AOPrivateServer\`, chuẩn hóa quy trình test trên bản sao DB (`--checkpoint <copy>` + SHA-256), `--reset-area-title`, `Frida Patch OK`, sửa tọa độ `Menu (480, 514)`, đóng `Mission`/`News WebView`, `調合`, và lưu ý `adb` PATH.
  6. [ao_hook.py](file:///e:/PostGitHub/AOPrivateServer/.agents/hooks/ao_hook.py): Mở rộng regex tự động định tuyến cho cường hóa, điều chế, passive, trait, daily, treasure, grow, túi/kho, spawn, level, csv/config/migration.
  7. **Mở rộng kỹ thuật:** Bổ sung tự động bật `frida-server` trong [ao_e2e.py](file:///e:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py) `cmd_start`, và gỡ đường dẫn `E:\PostGitHub\AOPrivateServer\` trong [ao-bundle-builder/SKILL.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-bundle-builder/SKILL.md).
- **Kiểm chứng:** `python -m py_compile .agents\hooks\ao_hook.py scripts\ao_e2e.py` (`exit 0`), kiểm tra `ao_hook.py` cả `pre-invocation` (khớp đúng JSON skill cho `cường hóa trang bị`, `passive 181`, `thêm cột csv vào GlobalConfig`, `spawn fairy land`) lẫn `pre-tool` (`deny` xóa `Caches`), `AGENTS.md` `11,352` bytes, `0` đường dẫn `E:\PostGitHub\AOPrivateServer\` còn sót trong 3 file skill/coords; chưa `git commit`/`git push`.

---

## 17. Chặn Đồng Bộ Dungeon Fairy Land (`100001`/`100002`/`100003`), Sửa `10001`/`10002` & Default-Deny (2026-12-19)

> **Trạng thái:** **HOÀN TẤT CHẶN ĐỒNG BỘ 5 DUNGEON OG + DEFAULT-DENY + `AoDungeonUnlockMode` (`None`/`QuestCleared`/`QuestOrderedOrCleared`), TIER-1 `SmokeTest PASS=114, FAIL=0` (`0` Warning/Error, `CatchAllCount=0`), TIER-2 LIVE MUMU 12 PASS 100% CHO CẢ `DungeonEnter` (`100001`) LẪN `FieldDungeonEnter` (`100003` — `POP` rõ trên màn loading & về Học viện mượt, không treo).** Save `ao_private.db` (`sha256: 0A8D30DA45B0B42235C34FCF0E82696F0B73A8F3C1ACE664D2E1ED97CCE6E8ED`) giữ nguyên vẹn từng byte; chưa commit/push Git.

### 1. Kết Quả Đối Chiếu 5+1 Nguồn (`MapArea_10_001.dat`, `dungeonInfo.json`, `mapInfo.json`, `exportAOJP.c`)
- **3 cổng Dungeon sống (`active=True`) tại Fairy Land (`妖精郷`, Area `10`):**
  - `100001` (`煌めく小山`, `50F`, `Game_Gimmick_DungeonEnter`): gọi `POST /explore/dungeon/Info`; mốc OG là Ch.5 **`100005003 助言3`** (`DUN=100001`).
  - `100002` (`黄金の果樹園`, `2F`, `Game_MA_FieldDungeonEnter`, `bPopup=0`): gọi thẳng `POST /explore/dungeon/Create` trước khi tải `maparea_10_101_dun`; gắn chuỗi quest vé `DF=24` (*mở sau khi clear Ch.5 `100005005`*).
  - `100003` (`キノコの大地`, `2F`, `Game_MA_FieldDungeonEnter`, `bPopup=0`): gọi thẳng `POST /explore/dungeon/Create` trước khi tải `maparea_10_201_dun`; gắn chuỗi quest vé `DF=25` (*mở sau khi clear Ch.5 `100005005`*).
- **2 lỗi thiết kế cũ đã phát hiện & xử lý:**
  1. `TryGetDungeonInfo` dùng mặc định **Default-Open** (`dCfg?.Enabled ?? true`), khiến `100001`/`100002`/`100003` và `31` dungeon khác chưa khai báo đều mở toang, đồng thời các route `explore/dungeon/*` fallback ngầm `?? 10002`.
  2. `10001` (`ゴブリンの巣穴`) và `100001` (`煌めく小山`) đều có điều kiện clear `DUN=DungeonID` — kiểm `CLR == 1` sẽ gây deadlock 1 bước khi bật `Enabled=1` ở GĐ 2; dòng `10002` ghi nhầm tên `妖精の塔 / Albus Dungeon` và để `Enabled=1` (đúng OG là `花の妖精郷`, Event `800014006`).

### 2. Các Thay Đổi Đã Thực Hiện
1. **Enum, Model, Loader & CSV ([GameConfigEnums.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs), [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs), [DungeonConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonConfig.csv), [EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv), [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md)):**
   - Thêm enum `AoDungeonUnlockMode` (`None=0`, `QuestCleared=1`, `QuestOrderedOrCleared=2`), thêm cột `UnlockMode` vào `DungeonConfig.csv` (UTF-8 BOM) và khai báo đầy đủ 5 dòng OG (`Enabled=0`): `10001` (`35F`, `QuestOrderedOrCleared`, `100004003`), `10002` (`花の妖精郷`, `5F`, `QuestOrderedOrCleared`, `800014006`), `100001` (`50F`, `QuestOrderedOrCleared`, `100005003`), `100002` (`2F`, `QuestCleared`, `100005005`), `100003` (`2F`, `QuestCleared`, `100005005`).
2. **Server Guards ([PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs), [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs)):**
   - Thêm helper dùng chung `EvaluateDungeonAccessLocked` áp dụng **Default-Deny** cho mọi `DungeonID` chưa khai báo, gỡ bỏ toàn bộ fallback `?? 10002`, bảo vệ đồng bộ `explore/dungeon/{Info,Create,floor/Create,floor/Enter,floor/Reload}` và ghi log rõ lý do (`Disabled` / `QuestLocked` / `Unlisted`).
3. **SmokeTest & Roadmap ([Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs), [feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md)):**
   - Mở rộng check `2G` kiểm chặn `10001`, `10002`, `100001`, `100002`, `100003`, `20001` trên đủ 4 API `Info`/`Create`/`floor/Create`/`floor/Enter`, thêm test config cô lập cho cả 3 chế độ `AoDungeonUnlockMode` (chứng minh không deadlock khi `100005003` đang `Ordering`, vẫn chặn `100002` khi `100005005` chưa clear, và vẫn Default-Deny `20001`).

### 3. Kết Quả Kiểm Chứng 2 Tầng
- **Tầng 1:** `dotnet build AOPrivateServer.sln --no-restore` (`0 Warning(s), 0 Error(s)`); `AOPrivateServer.SmokeTest` **`PASS=114, FAIL=0 (15.21s)`**, `CatchAllCount=0`.
- **Tầng 2 Live MuMu 12 (trên bản sao DB `サイファ`, đã hoàn nguyên từng byte & khớp SHA-256):**
  - **Test A (`100001` `煌めく小山` — `Game_Gimmick_DungeonEnter`):** Đi bộ về phía Đông cổng `100001` -> server log `[RESP] DungeonInfo (DF=100001) -> ERR=1 (Disabled)` -> client hiện POP `メインクエスト第5章「助言3」進行中に解放されます（現在ダンジョン準備中）。` (`fl_08_100001_pop.png`) -> bấm `OK` quay lại đi lại bình thường tại Fairy Land (`fl_09_100001_after_ok.png`).
  - **Test B (`100003` `キノコの大地` — `Game_MA_FieldDungeonEnter`, cùng luồng với `100002`):** Leo cầu thang cây qua ngã rẽ `→：キノコの大地` (sau khi dọn `BT=102009`) -> server log `[RESP] DungeonCreate (DF=100003) -> ERR=1 (Disabled)` -> client gọi ngay `/explore/room/Leave` (không tải thiếu `maparea_10_201_dun`) -> POP `メインクエスト第5章クリア後に解放されます（現在ダンジョン準備中）。` hiển thị rõ nét **phía trên** màn `LoadingManager` đen (`fl_17_100003_pop.png`) -> bấm `OK` -> `RequestAcademy()` (`HomeEnter`/`Quest2Summary`/`HuntStatus`) về thẳng Học viện (`fl_18_100003_post_ok.png`) -> mở `Menu` phản hồi mượt (`fl_19_academy_responsive.png`, `0` treo).
  - **`AO E2E AUDIT`:** `Server lines=191`, `[CATCH-ALL]=0`, `HTTP 5xx=0`, `Server Ex=0`, `Unity/Fatal Err=0`, `Frida Patch OK=True`.
  - **Toàn vẹn DB:** `POST_E2E_DB_SHA256 = 0A8D30DA45B0B42235C34FCF0E82696F0B73A8F3C1ACE664D2E1ED97CCE6E8ED` (khớp tuyệt đối bản gốc).


---

## 18. Giai Đoạn 1 (GĐ 1) — Hoàn Thiện Vòng Lặp Kinh Tế & 41 Playable Charas (2026-12-19)

> **Trạng thái:** **HOÀN TẤT TẦNG 1 GĐ 1 (`dotnet build 0 Warning(s), 0 Error(s)`, `SmokeTest PASS=125, FAIL=0`, `CatchAllCount=0`, `37` bảng CSV, `236/283` API).** Chưa commit/push Git; giữ nguyên `ao_private.db`.

### 1. Các Thay Đổi Chính
1. **Config & Enums (`34` file `config/table/*.csv` + `3` file `master_override/*.csv` = `37` bảng load):**
   - [GameConfigEnums.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs), [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs): Bổ sung `AoWealthType` (đầy đủ kẹo/vé/huy chương), `AoShopLimitKind`, `AoShopRewardKind`, `AoGachaEntryKind`, `AoRewardType`, `AoLoginBonusType`, `HardModeUnlockChapter=21` và các khóa kinh tế trong [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv) / [QuestChapterPolicy.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/QuestChapterPolicy.csv).
   - Bảng CSV mới & mở rộng (UTF-8 BOM): [ShopCategory.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/ShopCategory.csv) (`12` tab OG), [ShopCatalog.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/ShopCatalog.csv) (`65` gói gồm `38` Kẹo Limit Break, Pack combo, Vé, Limit Flood), [GachaBanner.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GachaBanner.csv) (`5` banner), [GachaPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GachaPool.csv) (`177` mục, đủ `39` nhân vật ngoài Hero), [LoginBonus.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/LoginBonus.csv) (`7` ngày lặp), [FairyPickConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/FairyPickConfig.csv), [RestoreRule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/RestoreRule.csv), [EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv), [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md).
2. **Protocol, Service & Endpoints (`9` file Endpoint, `16` file Game):**
   - **Mới:** [EconomyModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/EconomyModels.cs), [PlayerStateService.Economy.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Economy.cs), [EconomyEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/EconomyEndpoints.cs) (đăng ký tại [AoServerApp.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/AoServerApp.cs)).
   - **Cập nhật:** [CharaMasterLookup.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/CharaMasterLookup.cs), [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs), [PlayerStateService.AlchemyAndShop.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.AlchemyAndShop.cs), [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs), [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AlchemyAndShopEndpoints.cs), [BattleEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/BattleEndpoints.cs), [AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AuthAndHomeEndpoints.cs).
   - **Route mới (`+6` API OG):** `com/fairy/{Area,Item,Pick}`, `home/inventory/Restore` (+ alias `explore/field/inventory/Restore`), `com/profile/{Comment,Title}`.

### 2. Lỗi Gặp & Cách Xử Lý Khi Kiểm Chứng SmokeTest
1. **`data/master/chara.json` không nằm trong repo root** (`DirectoryNotFoundException`): Chuyển `9B` sang dùng `AoPathResolver.ResolveRepoOrEnvPath(app.Configuration["AOServer:MasterDataDir"], ...)` + `CharaMasterLookup.Load(masterDataDir)` theo đúng kiến trúc portable (`AGENTS.md §4.5`).
2. **Sai tên kiểu / thành viên trong test mới** (`SqliteDatabase` -> `PlayerDatabase`, `MarkTutorialCompleted` -> `MarkTutorialFinished`, `AreaInfoData` -> `UnlockAreaInfoData`, `WealthValueData` -> `WealthCompensationData`, `GachaTicket10`/`Star4`/`Special`, `FormationInfoData.DF`) và 2 cảnh báo nullable `CS8602`: Đã sửa sạch (`0 Warning(s), 0 Error(s)`).
3. **Kỳ vọng `9A-2` Limit Flood `Monthly=2` (`lf=(0,1,1)`):** Do `9A-1` đã mua 1/2 (`lf1Err=0`) khiến `9A-2` chỉ còn 1 lượt trước khi chạm trần `Monthly=2` (đồng thời chứng minh bộ đếm `ShopPurchases` bền vững qua reload DB). Đã bỏ lượt mua thừa trong `9A-1` để `9A-2` kiểm trọn bộ `(0,0,1)` và `w86=2`.

### 3. Kết Quả Kiểm Chứng Tầng 1
- `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`** *(lần chạy cuối khi `AOPrivateServer.Launcher` PID `4108` đang mở khóa `Launcher.exe`, đã build riêng `AOPrivateServer.csproj` và `AOPrivateServer.SmokeTest.csproj` đạt **`0 Warning(s), 0 Error(s)`**)*.
- `dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build`: **`PASS=125, FAIL=0 (17.24s)`**, **`CatchAllCount=0`** (gồm Suite `9A–9G`, đã bổ sung guard `6B` Ether/Cole cho `Dispose`, `9A-1` kiểm icon Shop + `SellGrpId` unique + `<=3` nút/banner + `StarTier parity`, `9C-2` kiểm `banner.IMG` & `adv`).
- Đã đồng bộ [docs/feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md) & [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md).

### 4. Kiểm Chứng Tầng 2 Live MuMu 12 & 7 Lỗi Đã Khắc Phục
Toàn bộ lỗi phát hiện qua kiểm thử thực tế trên bản sao `phase1_live_copy.db` / `phase1_live_nologin_copy.db` (đã khôi phục & khớp SHA-256 `ao_private.db` gốc):
1. **Login Bonus `banner.IMG` rỗng làm crash `LoginBonusManager.Init` (`ArgumentException: Invalid path`):** Sửa `IMG = "Banner/02_Gacha/banner_gacha_event_tutorial"` trong [PlayerStateService.Economy.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Economy.cs#L120).
2. **Login Bonus treo vĩnh viễn sau khi đóng dấu `Attend` (lỗi OG nối đuôi `_001.asset` khi `adv` rỗng):** Đặt `Adv = LG_0003_001` (Ngày 1–6) & `LG_0003_002` (Ngày 7) trong [LoginBonus.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/LoginBonus.csv). **Live OK (`live_run1/2`):** Đủ 7 icon, đóng dấu, chạy ADV Sorel & về Học viện mượt.
3. **Shop sai/trống icon (`59` dòng):** Sửa `43` dòng Wealth sang `Icon = RewardWealthDF` & `16` dòng Item/Pack sang full 8 số `ItemDF` trong [ShopCatalog.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/ShopCatalog.csv). **Live OK (`live_run4`):** 12 tab load đủ, icon Pack/Kẹo/Vé sắc nét, `ShopComBuy DF=401 ERR=0` trừ Cole `20,000 -> 19,900`, nhãn `Once`/`Daily`/`Monthly` chuẩn.
4. **Gacha gộp hết nút bán thành 1 nút & tràn mép nút thứ 4:** Gán `SELLGRPID == SELLID` cho từng tùy chọn và chuyển `Ticket 20 (10x)` từ banner `20001` sang `20002` (mỗi banner `<=3` nút) trong [GachaBanner.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GachaBanner.csv). **Live OK (`live_run5`, `j_01_gacha_3btns.png`, `j_01b_gacha_banner2.png`):** Cả 2 banner hiện đủ 3 nút gọn đẹp không cắt mép.
5. **Gacha hiện popup rỗng `"ガチャの購入特典を獲得しました"`:** Đổi `PNT = lot.BEN.Count > 0 ? pnt : null` trong [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AlchemyAndShopEndpoints.cs#L571). **Live OK (`live_run5`, `j_05_restore_done.png`):** Không còn popup rỗng, 10 icon trang bị đầy đủ.
6. **Ba lô `売却` (`home/inventory/Dispose`) cộng `+20 Cole` thay vì Ether `RST.MN` (`k_03_restore_done.png`):** Client gọi `home/inventory/Dispose` (không phải `/Restore`) và hiển thị `MasterItem.RST.MN` cạnh icon Ether (`InventoryListManager__UpdateInfo` L3513533). Đã sửa `DisposeInventoryItems` trong [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs#L1260) trả Ether theo `RST.MN * RestoreEtherMultiplier` và giữ nguyên bảo vệ `HLD == 0 && EC == 0`. **Live OK (`live_run7`, `m_01_dispose_ether.png`):** Cole giữ `20,000`, Ether tăng `20,000 -> 20,080`.
7. **`GachaPool.csv` lệch cột `Grade` so với bậc sao theo phẩm chất OG (`71` dòng Item):** Bổ sung chuẩn hóa `Qty`/`QtExp` theo `DefaultQualityTiers` (`Grade 3 -> Qty 60/65`, `Grade 4 -> Qty 80/85`, `Grade 5 -> Qty 90/95`) kèm `QtExp` chính xác công thức `10 + (2500000-10)*(qty/100)^6.5` trong [GachaPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GachaPool.csv). **Live OK (`live_run7`, `m_05_gacha_10_stars.png`):** `カラスのカチューシャ` hiện đúng `★★★★` 4 sao vàng.
- **Các màn hình khác đã verify live (`live_run3/4/6/7`, tất cả `AUDIT rc=0`):** Present Box (`ログインボーナス×300`), Profile (`称号選択` 24/1647, đổi live `ComProfileTitle DF=11 -> ERR=0` `見習い錬金術士`, mở `コメント編集` dialog sạch). Lưu ý nhỏ: banner gốc `banner_gacha_event_tutorial` có sẵn chữ tiếng Anh; nút mũi tên vào phòng sau Học viện (Fairy Pick) chưa tìm đúng tọa độ bấm tự động trong `m_04_academy_back.png` (đã verify API `com/fairy/*` ở `SmokeTest 9D`).
- **`AO E2E AUDIT` (`live_run7`):** `Server lines=118`, `[CATCH-ALL]=0`, `HTTP 5xx=0`, `Server Ex=0`, `Unity/Fatal Err=0`, `Frida Patch OK=True`.
8. **Bug #8 — Mua gói chỉ có `Wealth` (`ShopDF=907`, Kẹo, Vé, Muỗng, Limit Flood) gây `NullReferenceException` tại `ShopMenuCom.BuyResult`, làm mất dialog mua & mất toàn bộ thông tin chi tiết các món sau (`media_1797696202927`, `media_1797696249365`):**
   - *Nguyên nhân gốc (Logcat MuMu live + Ghidra `exportAOJP.c` L3586454):* `ShopMenuCom__BuyResult` kiểm tra `res.INV_ADD.CON.Count > 0` mà không kiểm tra `res.INV_ADD != null`. Khi server trả `INV_ADD = null` cho gói không tạo item vật lý (`added.Count == 0`), coroutine `NetworkManager.<Exec>` nổ NRE khiến callback mua và các lần `ShopComShow` sau bị đứt.
   - *Bản vá:* Bắt buộc trả `MakeInvAdd([.. added])` (luôn non-null kể cả rỗng) ở **cả 5 điểm GĐ 1**: `BuyShopComItem`, `ExecuteGachaLot`, `ExecuteGachaDisassemble` ([PlayerStateService.AlchemyAndShop.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.AlchemyAndShop.cs)), `ExecuteFairyPick`, `ExecuteInventoryRestore` ([PlayerStateService.Economy.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Economy.cs)).
   - *Kiểm chứng hồi quy:* Bổ sung assert `INV_ADD is not null` + test mua `ShopDF=907` (`WTH DF=34`) trong [Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs) (`PASS=125, FAIL=0`, `0W/0E`, `CatchAllCount=0`).
   - *Live Run A (Shop exhaustive, `AUDIT rc=0`):* Mua `907` (`☆3キャラ確定ガチャチケット`, Cole `50,000->49,600`, **`今月あと5回 -> 4回`**, dialog `購入しました` OK), sang tab `パック` hiện đầy đủ panel phải (`冒険応援パック 403`: Spoon `×3` + Salve `★★★ ×3`), mua tiếp `403` (`Once=1`), `404` (`Spoon ×5`, Wealth), `501` (`Limit Candy`, Wealth), và `101` (`騎士の剣`, Equip) — **`0 Unity/Fatal Err`, `0 [CATCH-ALL]`, `0 HTTP 5xx`**.
   - *Live Run B (LoginBonus/Present/Gacha/Chara, `AUDIT rc=0`):* LoginBonus mở & chạy ADV Sorel; `PresentReceive` nhận `ログインボーナス×300` (Cole `50,000->50,300`, dialog `受け取りました。`); Gacha Banner `20001` vé `19` (`緋色の輝く剣 ★★★★`) + `GachaDisassemble` (`LOT=[]` an toàn) + Banner `20002` vé `20` (`10連` ra nhân vật **`スール` ★★★★ `New`** đủ model 3D + portrait splash, `湖の騎士の剣 ★★★★`, `カラスのカチューシャ ★★★★`).
- **Toàn vẹn DB live:** `src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db` giữ nguyên từng byte (`SHA-256 = 58CC4B4896622D7D2E929457AE082E28AE042E1292AD2BFD5356A7CD73133E49`). Chưa commit/push Git.

---

## 19. Hậu Kiểm GĐ 1 — Khắc Phục 9 Vấn Đề Gacha/Icon/Shop/Bột Tiên/Hồi Sinh (`1B/4A/5A/7A/8B`, 2026-12-20)

> **Trạng thái:** **HOÀN TẤT TẦNG 1 (`dotnet build 0 Warning(s), 0 Error(s)`, `SmokeTest PASS=126, FAIL=0`, `verify_bundle 5,594/5,594`) & TẦNG 2 MUMU 12 LIVE (`0 CATCH-ALL`, `0 HTTP 5xx`, `0 Server Ex`).** Không sửa `hooks/ao_frida_hook.js`; không chạm `ao_private.db` gốc (`SHA-256 = 0BEA85B605275A0C3ACF2C297FAC998CADE1D1E32AD48EFE53792263D036109B`); chưa commit/push Git.

### 1. Quyết Định & Thay Đổi Đã Thực Thi
1. **1B (Voice/SFX nhân vật Gacha) & 7A (Hồi sinh reset `x2→x1`):** Giữ nguyên hành vi APK gốc JP `v3.15.3` — **không** chỉnh sửa [ao_frida_hook.js](file:///e:/PostGitHub/AOPrivateServer/hooks/ao_frida_hook.js).
2. **2 (Icon trang bị Gacha bị mờ):** Cập nhật [build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py) (`resolve_en_obb_assets_dir` portable qua `--en-obb-dir` / `AO_EN_OBB_ASSETS_PATH` / `appsettings.Local.json` `AOServer.EnObbAssetsPath`), thêm cấu hình mẫu vào [appsettings.Local.example.json](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/appsettings.Local.example.json). Chạy `--only icon` sao chép **`1,960` bundle HD chính thức** từ EN OBB (`Icon/Item/: 1,174`, `Icon/Item_S/: 786`; `512×512` trang bị / `256×256` nguyên liệu, `TextureFormat=47`).
3. **3, 4A & 5A (Gacha Disassemble, `RSP=[]` & Mở công thức ngay):**
   - [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs), [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv): Thêm cờ `UnlockGachaEquipRecipeOnKeep = 1`.
   - [PlayerStateService.AlchemyAndShop.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.AlchemyAndShop.cs), [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AlchemyAndShopEndpoints.cs):
     - Thêm `UnlockCraftableEquipRecipesLocked` (tuân thủ khóa cốt truyện `100001001` & sở hữu nhân vật `RcpType==1`).
     - Gỡ bỏ fallback giả đá `10010001` trong `BuildDisassemblePreviewMats`; bung đúng số lượng `NeedCount` và gán `TRT` chỉ cho item `#0`.
     - `ExecuteGachaDisassemble` kế thừa đúng `QTY`, `QTEXP` chuẩn (`qtExp: -1`), `TRT#0`, và trả `ALC` trên `/home/shop/gacha/Disassemble`.
   - [GachaPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GachaPool.csv): Thay thế toàn bộ `14` trang bị `RSP=[]` (36 dòng trên banner `20001..20003`, tổng `179` dòng, `29/29` trang bị có `RSP != []` thật trong `master/item.json` & icon HD EN OBB): `20010011→20010020`, `40010015→40010022`, `20010012→20010016`, `20010013→20010017`, `20120011→20120059`, `20120012→20120042`, `30010011→30010053`, `30010012→30010042`, `20010014→20010018`, `20120013→20120044`, `20120014→20120022`, `30010004→30010044`, `40010018→40010138`, `40010019→40013014`.
4. **6 (Kiểm tra công thức trang bị Gacha):** Đối chiếu JP vs EN trên cả `29` trang bị cho `0` khác biệt `RSP` — giữ nguyên 100% `Master/item.dat` OG.
5. **8B (Thuần JP `v3.15.3` — Bột Tiên & ẩn Vé Tiên):**
   - [ShopCatalog.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/ShopCatalog.csv): Tắt `ShopDF=901` (`妖精チケット`, `Enabled=0`); thêm `ShopDF=204` (`10510001 妖精の粉`, tab `2 アイテム`, `150` Cole, Daily `5`, `Enabled=1`).
   - [LoginBonus.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/LoginBonus.csv): Đổi Ngày 3 sang `Item,10510001,2,50,0` (`妖精の粉×2`).
   - Cập nhật [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md) và [feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md).
6. **Dọn rác:** Đã xóa file rỗng `ao_private.db` (0 byte) lỡ sinh ở thư mục gốc repo.

### 2. Kết Quả Kiểm Chứng 2 Tầng
- **Tầng 1:**
  - `python scripts\build_tutorial_bundles.py --only icon` + `verify_bundle.py --manifest --check-known`: **PASS** (`entries=5594, missing=0, bad_size=0, bad_hash=0`); kiểm chứng UnityPy `30020006`/`30010053`/`40010022` = `512×512 fmt=47`, `10510001` = `256×256 fmt=47`.
  - `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
  - `AOPrivateServer.SmokeTest` (cập nhật `9A-1` & thêm **`9H`**): **`PASS=126, FAIL=0 (16.66s)`**, `CatchAllCount=0`.
- **Tầng 2 Live MuMu 12 (trên bản sao cô lập `tests\e2e_run\phase1_followup_live_copy.db`):**
  - **Run 1 (`Shop` + `Gacha` + `Disassemble` + `Backpack` + `Alchemy`):** `0 CATCH-ALL`, `0 HTTP 5xx`, `0 Server Ex`, `0 Unity/Fatal Err`, `Frida Patch OK=True`.
    - `901 妖精チケット` biến mất; `902 復活チケット` lên dòng #1 và mua thành công (`Cole 5,000→4,900`, `limit 3→2`).
    - `204 妖精の粉` hiện ở tab `アイテム` (`150` Cole, `本日あと5回購入可`, icon nét `256×256`) và mua thành công (`ERR=0`).
    - Gacha `30020006 アンゼリカの服♀` hiển thị icon HD `512×512`; preview `材料で受取` hiện đủ 3 nguyên liệu OG (`端切れ`, `絹糸`, `羽毛`) đúng **`★★★`** (0 sỏi giả); trong `リュック` các item `1337..1339` hiện đúng `★★★` (`Q=65, E=152021`); trong `調合` (không reload) mở khóa ngay công thức trang bị.
  - **Run 2 (`Field 妖精の粉` + `Battle Revive Ticket DF=11`, KHÔNG reload Học viện sau khi mua `902`/`204`):** `0 CATCH-ALL`, `0 HTTP 5xx`, `0 Server Ex`, `Frida Patch OK=True`.
    - Vào `白蓮池`, mở `Menu → 妖精の粉` → dialog xác nhận → `explore/field/item/Sprinkle` thành công (`あと04:58`).
    - Cho `8 エリカ` (solo Lv1) gục trong trận → dialog hiển thị **`「復活用アイテム」でコンティニューしますか？ 消費復活用アイテム 1 / (所持復活用アイテム 1)`** → bấm はい → **`BattleRevive (DF=11) -> ERR=0`**, `Wealth` sau hồi sinh: `Cole=4,750` (`0` Cole mất), `DF=11=0`.
    - *Ghi nhận ngoài phạm vi (minh bạch):* Phát hiện 1 `NullReferenceException` không liên quan trong `logcat.txt` tại `Game_Chara_BA_Base.AnimLoad` (`MakeCharaObject`) khi tải mô hình `8 エリカ` solo vào trận.
- **Toàn vẹn DB live:** `src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db` giữ nguyên từng byte (`SHA-256 = 0BEA85B605275A0C3ACF2C297FAC998CADE1D1E32AD48EFE53792263D036109B`).

---

## 20. Giai Đoạn 2 (`GĐ 2`): Tích Hợp EN OBB Hybrid + Village (`TownMap`) + Dungeon (`Parts` & `FieldDungeon`) → Chương 4 & Chương 5 (`2026-12-20`)

### 1. Phát Hiện Quan Trọng Chuẩn OG (`[Xác minh OG]`)
- **Nhà trọ Làng thu phí Cole thật:** `INNPopup__Init` → `GameStateManager__get_Call` đọc `VillageInfo.CNT` làm `iNeedCall` (`VillageConfig.csv`, Làng 1 `ルフナ` = `10` Cole, tăng dần ở làng sau, chỉnh về `0` tự do qua CSV).
- **Khóa tầng/bậc `DTY` của Dungeon theo nhiệm vụ Thử thách (Trial Quest):** `Game_Chara_MA_Player_SubPortalED__Update` kiểm tra `nextDty.ULK` & hiển thị tên `nextDty.QST[0].DF`:
  - `10001 ゴブリンの巣穴` (`35F`): `11F..30F` (`DTY=2/3`) mở sau **`200004002 【試練】ゴブリンの巣`** (`10F` Boss `10202`); `31F..35F` (`DTY=4`) mở ở **`200029001 ぷにの中のぷに`** (`35F` Boss `13101`).
  - `100001 煌めく小山` (`50F`): `11F..30F` (`DTY=2/3`) mở sau **`200005012 【試練】煌めく小山`** (`10F` Boss `13106`); `31F..50F` (`DTY=4`) mở ở **`200031001 苛烈なる影`** (`50F` Boss `13702`).
- **Tất cả 8 file `townmap_map_01..08.dat` trong EN OBB** đều có đúng 1 `UILabel` chữ `"leave"` trên `Btn_Lab` / `Btn_Lab (1..3)` → đã vá sang **`"出る"`**.
- **ID Shop & Enemy:** `ShopDF=908` đã là `リミットフラッド` nên thêm vé mới vào **`909` (`DF=24`)** & **`910` (`DF=25`)** với `Icon = WealthDF` (`24`/`25`). Đã kiểm `enemy.json` phát hiện `302` & `10201` không tồn tại → thay bằng ID thật `203` (`ブルーキャップ`) & `3102` (`赤ぷに`).

### 2. Thay Đổi Mã Nguồn, AssetBundles & Config CSV (`39` bảng)
- **EN OBB Hybrid (`1A`):**
  - [AoServerApp.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/AoServerApp.cs) & [AoFileCrypto.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Assets/AoFileCrypto.cs): Nạp `EnObbAssetsPath` portable (`appsettings.Local.json` / `AO_EN_OBB_ASSETS_PATH`), whitelist chỉ đọc `Dungeon/`, `Scene/MapArea/`, `Game/Field/BattleArea/`, `Game/Gimmick/`, `Effect/Particle/`, `Game/TownMap/Data/`, `Sound/Vo/ADV/`, hard-blacklist `Master/`, `ADV/`, `Banner/`, `Game/UI/MapArea/UI_Field_Title/`, `Game/TownMap/townmap_map_*`; tạo chỉ mục MD5/size bằng `Parallel.For` (~`1.15s` cold cho `7,033` bundle, cache tại `config/compiled/en_obb_index.json`), bump `lastupdate` hợp lệ (`+1s`).
  - [build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py): Vá `townmap_map_01..08.dat` (`"leave" → "出る"`) vào `CustomBundles/` và gỡ `townmap_spotdata_01` tổng hợp cũ (`acf475c674dc0ca922d4a458e6afdb51`) để phục vụ `townmap_spotdata_01..08.dat` thật từ EN OBB.
- **Enums, Models & CSV (`UTF-8 single BOM`):**
  - [GameConfigEnums.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs) (`AoDungeonKind`, `AoDungeonSpotRole`, `EnhanceQuestTicket=24`, `SpoonQuestTicket=25`), [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs).
  - Thêm mới [VillageConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/VillageConfig.csv) (`8` làng) & [DungeonFloorRule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonFloorRule.csv) (`10` dải tầng); cập nhật [DungeonConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonConfig.csv), [QuestChapterPolicy.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/QuestChapterPolicy.csv) (`MaxImplementedMainChapter=5`, `MaxImplementedSideChapter=5`, `EnableOfficialExams=true`), [DegreeMissionRules.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DegreeMissionRules.csv) (`2005/1`, `2006/1`, `12/1..5`), [SideQuestPrerequisite.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/SideQuestPrerequisite.csv), [CommissionPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/CommissionPool.csv), [QuestEnemySpawn.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/QuestEnemySpawn.csv), [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv), [ShopCatalog.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/ShopCatalog.csv) (`909`/`910`), [EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv), [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md).
- **Server Modular Logic:**
  - [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs): Thêm `DungeonProgressState`, `DungeonProgress`, `ExamLastAttemptJst`.
  - [PlayerStateService.DungeonAndVillage.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DungeonAndVillage.cs) (tách khỏi `PlayerStateService.Field.cs`): `OnEnterVillage`, `HealAtVillage`, `EvaluateDungeonTiersLocked`, `CreateDungeonFloor`/`EnterDungeonFloor` (`PartsProcedural` + `FieldDungeon` từ `SpawnList_10_101/201_Dun.txt`), `GetDungeonFloorInfo`/`StampDungeonFloor`, `PickDungeonSpot` (`+floor/2`), `ActivateDungeonGimmick` (`POS=4001`).
  - [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/FieldAndDungeonEndpoints.cs), [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs) (mở `ResolveQuestEnemySpawn` cho `isDungeon` + dùng `GatherAreaId` của tầng), [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs) (Exam `1 lần/ngày JST` trên cả **Clear & Giveup**; quà khởi động `DF=24×3` & `DF=25×2` + `Flag 57` khi xong `100005005`).
- **Quản trị & Quy tắc kiểm thử chéo:** Cập nhật [AGENTS.md](file:///e:/PostGitHub/AOPrivateServer/AGENTS.md), [ao-server-implement/SKILL.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/SKILL.md), và [ao-mumu-e2e-test/SKILL.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-mumu-e2e-test/SKILL.md) bổ sung quy định bắt buộc kiểm thử chéo các tính năng lân cận ở cả Tầng 1 và Tầng 2.

### 3. Kết Quả Kiểm Chứng 2 Tầng
- **Tầng 1:**
  - `verify_bundle.py --manifest --check-known`: **PASS** (`entries=5600, missing=0, bad_size=0, bad_hash=0`); reload cả `8/8` `townmap_map_01..08.dat` trong UnityPy xác nhận `jp=1, en=0`.
  - `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
  - `AOPrivateServer.SmokeTest` (cập nhật `3A` + thêm Suite **`10A–10F`**): **`PASS=132, FAIL=0 (19.31s)`**, `CatchAllCount=0`, `enObb=7033` indexed `1.15s`.
- **Tầng 2 Live MuMu 12 (trên bản sao cô lập `tests/e2e_run/phase2_ch45_copy.db`):**
  - HTTP live whitelist/blacklist: **9/9 PASS** (`townmap_map_01.dat`, `townmap_spotdata_01.dat`, `dungen_00010001_00000001.dat`, `dungen_00100001_00000001.dat`, `battlearea_dun0010001.dat`, `maparea_10_101_dun.dat`, `MQ_04_010/anis_m_111.dat` = `HTTP 200`; `Master/quest.dat` & `ADV/MQ_04_010.dat` = `HTTP 404`).
  - Proof trực quan xác nhận:
    - `p2_03_present_box.png`: Hộp Quà hiện đúng `第5章クリア報酬×2` (`DF=25`) & `×3` (`DF=24`) với icon OG nét.
    - `p2_04_container.png` + `p2b_05_container_open.png`: `コンテナ` (`Flag 57`) mở khóa tự nhiên, hiển thị `リュック 100/100` ↔ `コンテナ 4/500`.
    - `p2b_04_quest_main.png`: `6章 世界へのはばたき` hiện đúng điều kiện OG (`6章の鍵` + `新人ウーズ狩人Lv2` + `ペパーミントの信頼Lv2 CLEAR`), `7章..10章` khóa sạch.
    - `p2b_06_worldmap.png`: `オルビュース` hiện `アカデミー正門前`, `ルフナ前 (!)`, `ゴブリンの巣穴前`, `白蓮池`.
  - Audit cả 2 lượt: **`0 [CATCH-ALL]`, `0 HTTP 5xx`, `0 Server Ex`, `0 Unity/Fatal Err`, `Frida Patch OK : True`**.
  - *Ghi chú minh bạch ngoài phạm vi:* Trong ảnh `p2_04_container.png` phát hiện 1 popup `LESSON コンテナ①` thiếu ảnh minh họa nền (tùy chọn); trong `p2b_05_container_open.png` có 1 icon phụ kiện ở ô 2 hàng 1 trong `リュック` gốc của user hiển thị bóng xám `×`; và bước bấm trực tiếp vào trong Town `1` / Dungeon `10001` 3D (để xem shader `2017.4.30f1` trực tiếp trong cảnh) chưa thực hiện tự động do kịch bản Part 2 dừng ở màn `WorldMap` — nên nhờ người dùng/lượt sau đi vào `ルフナ前` & `ゴブリンの巣穴前` để kiểm chứng mắt trực quan thêm.
- **Toàn vẹn DB live:** `src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db` khớp từng byte baseline (`SHA-256 = DAA747EDE4672F853FACD3AC4BB4A92D4DE5E45EC46FA2D46CA82325A83D81AB`).
- **Hotfix sau kiểm thử thủ công C2 (`100004005` `QUEST_NO=0` OG typo):**
  - *Nguyên nhân gốc:* Trong `master/quest.json` bản JP gốc, `100004005` (`夢への兆し5`) là Main Quest duy nhất có `QUEST_NO=0` (thay vì `5`), khiến `MasterQuestCatalog` và `ReconcileQuestsAndDegreesLocked` xếp Ch.4 theo thứ tự `100004005 → 001 → 002 → 003 → 004 → 006`. Do đó save `サイファ` nhảy thẳng sang `夢への兆し5`, bỏ qua `夢への兆し3` (`100004003`) mở khóa `ゴブリンの巣穴 (10001)`.
  - *Đã sửa:*
    1. [MasterQuestCatalog.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/MasterQuestCatalog.cs): chuẩn hóa `QuestNo = df % 1000` cho Main Quest có `QUEST_NO <= 0`; sắp xếp `mainOrdered` theo `(Chapter, Df)`.
    2. [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs): sắp xếp Main Quest theo `(Chapter, Df)`, bỏ điều kiện `n.QuestNo == master.QuestNo + 1` khi auto-chain Main Quest, và tự động gỡ `100004005` bị nhận sớm (`STT=3, CC=0, CLR=0`) khi chưa xong `100004004` (phạm vi tối thiểu chỉ nhắm đúng `100004005` để không ảnh hưởng save test `2G`/`6F`).
    3. [PlayerStateService.DungeonAndVillage.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DungeonAndVillage.cs): tách `EnsureActiveDungeonQuestBossesLocked` và gọi lại sau `CompleteQuestLocked` trong `EnterDungeonFloor` (phủ cả `floor/Reload` sau `100004004→100004005` trên `10001 5F` lẫn `100005003→100005004` trên `100001 1F`).
  - *Kiểm chứng:* Bổ sung SmokeTest `10G` (kiểm tra `PrevQuestDf`/`QuestNo`, auto-migrate save kiểu `サイファ`, auto-chain trọn bộ `100004001..006`, `floor/Reload` inject boss `100004005`, `EnterDungeonFloor` inject boss `100005004`).

---

## 21. Cập Nhật Bổ Sung (2026-12-20) — Sửa 10 Vấn Đề Sau Kiểm Thử Thủ Công GĐ 2 (Chốt `1A / 2B / 5A / 10A`)

### 1. Tổng Hợp Thay Đổi Đã Triển Khai
1. **Vá icon `4` khiên lỗi APK gốc (`1A` — `318..321`, gồm `20120012 王の盾`):**
   - Tạo [MasterOverride_Skill.csv](file:///e:/PostGitHub/AOPrivateServer/config/master_override/MasterOverride_Skill.csv) (`UTF-8 BOM CRLF`) ghi đè `318, 319, 320, 321` → `icon_skill_07121` (khiên + `ALL`, sẵn có trong APK `Resources/icon/skill/`).
   - Mở rộng [sync_master_csv.py](file:///e:/PostGitHub/AOPrivateServer/scripts/sync_master_csv.py) (`patch_skill_bundle`, `"skill"` trong `MASTER_BUNDLES`/`active_by_key`), đồng bộ model/loader trong [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs) (`SkillMasterOverrideRow`, `SkillOverrides`) & [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs) (`LoadSkillOverrides`).
   - Build & đóng gói `CustomBundles/f6e6832be85c337da721c23b47efb929` (`116,756 B`, `versionTag=20261220141746`, `entries=5601`); read-back xác nhận `len=4282` và `317..321` đều mang `iconPath = icon_skill_07121`.
2. **Sửa 3 lỗi Equipment OG (`2H` + `3` ô `AC` + `GROUP_DF`):**
   - [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs): bổ sung `GroupDf` vào `ItemMasterData` và đọc `GROUP_DF` trong `LoadItemMasterLookup`.
   - [PlayerStateService.Equipment.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Equipment.cs): thêm `IsTwoHandWeaponKind(2|3|4|6|7|10)` & `IsTwoHandWeaponItem` (khớp bảng ARM64 `MasterItem.Is2HandWeapon()` — giữ nguyên `eROD=5` gậy phép cầm kèm khiên là chuẩn OG); nâng trần `cleanAc` `2 → 3` (kèm khử trùng `a.NO`); ép `WL = 0` khi cầm vũ khí 2 tay trong cả `SanitizeEquipModelLocked` lẫn `RecommendPartyEquip`; chặn `master.GroupDf > 0 && master.GroupDf != mmb.DF` trong `CanCharacterEquip` (`20010142/20030141/20040041/20090140`).
3. **Pool quái Dungeon (`2B`), Drop Boss tầng OG & sửa lỗi `3` Boss `POS 2997..2999`:**
   - [DungeonConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonConfig.csv) & [DungeonFloorRule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonFloorRule.csv): `10001` dùng `201/202/203/206/3101/3102/1701/1702` (bỏ `301/401`); `100001` dùng `501/502/204/203/206/3101/3102/701/702/1203/1702/403` (bỏ `401`, thêm `403 グリンウーズ`).
   - [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv): sửa 4 boss tầng (`10203/10210/13107/13110`) theo đúng mô tả OG `item.json` và bổ sung `22` dòng drop cho `202, 206, 403, 502, 701, 702, 1701, 1702`.
   - [PlayerStateService.DungeonAndVillage.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DungeonAndVillage.cs): `CreateDungeonFloor` gom `POS 2997..2999` và chỉ sinh **đúng `1` Boss tầng** khi `flr == rule.FloorMax` (không sinh floor boss ở `100001 5F`).
4. **Voice Học viện `8 エリカ` & `1004 ルー` (`5A` — thuần OG):** Giữ nguyên bundle gốc JP `ch0008_sysvoice.dat` & `ch1004_sysvoice.dat` (im lặng ở `slot[16]` giống bản gốc JP).
5. **Cống nạp từ Kho đồ tại Học viện (`10A`) & Auto-move trực tiếp từ Dungeon:**
   - Thêm `AllowDeliverFromContainerAtHome = 1` vào [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv), [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs) và [config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md).
   - [QuestAndPartyEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/QuestAndPartyEndpoints.cs) & [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs): `/home/quest2/Show` gộp các món đủ điều kiện từ `CON` vào `RCK` (`NEW=0`, khử trùng `ID`) và `/home/quest2/Deliver` cho phép trừ từ `CON`; route Field/Village giữ nguyên chỉ `RCK`. Đồng thời sửa 2 chỗ gọi `SyncInventoryCounts(s.Inventory, s)` để không reset dung lượng `RCK.SZ`/`CON.SZ` đã mở rộng.
   - [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs): `EnterHome` coi `_activeDungeon.TryRemove` là `returningFromDungeon` để kích hoạt tự chuyển nguyên liệu `CATEG=11` về `CON` khi về thẳng từ Dungeon.

### 2. Kết Quả Kiểm Chứng 2 Tầng
- **Tầng 1:**
  - `verify_bundle.py --manifest --check-known`: **PASS** (`entries=5601, missing=0, bad_size=0, bad_hash=0`).
  - `dotnet build` (`AOPrivateServer` + `AOPrivateServer.SmokeTest`): **`0 Warning(s), 0 Error(s)`**.
  - `AOPrivateServer.SmokeTest` (cập nhật `3A`: `tables=40` và thêm **Suite `10H`**): **`PASS=140, FAIL=0 (20.67s)`**, `CatchAllCount=0`.
- **Tầng 2 Live MuMu 12 (trên bản sao cô lập `tests/e2e_run/cypha_p2fixes_copy.db`, `PTY.MMB=13`):**
  - Client tự hiện popup tải gói vá `約114.0KB` (`[ASSET HIT] /assets/Android/Master/Skill/skill.dat -> f6e6832be85c337da721c23b47efb929 (custom:md5(rel))`).
  - `p2f_d_01_nelke_equip.png`: `王の盾` (`20120012`) & kỹ năng `318 オールファイア` hiện nét icon khiên `ALL` (`icon_skill_07121`), hiện đủ ô phụ kiện thứ 3 (`未設定 +`).
  - `p2f_b_01_con_deliver_picker.png` → `p2f_c_01_deliver_done.png` → `p2f_c_02_nelke_equip.png`: Ủy thác `300001002 ヒース草の納品` tự chọn `3/3` trực tiếp từ `CON` (icon rương góc trái), xác nhận và gọi `QuestDeliver [300001002,[[24],[25],[9001]]] -> ERR=0`, về sạch `所持数 0`.
  - `p2f_d_03_goblin_front.png`: Chuyển cảnh lân cận `でかける -> ゴブリンの巣穴前` (`FieldEnter2 Area=1, SPT=52, ENS=23, GIM=11, NPC=9`) mượt mà.
  - **Audit cả 3 lượt chạy trên save `サイファ`:** **`0 [CATCH-ALL]`, `0 HTTP 5xx`, `0 Server Ex`, `0 Unity/Fatal Err`, `Frida Patch OK: True`**.
  - *Ghi chú phạm vi kiểm thử trực quan:* Màn trận chiến thực tế & tầng trong của Dungeon `10001`/`100001` đã được khóa assertion đầy đủ trong `SmokeTest` Suite `10H`; trên MuMu dừng sạch tại `ゴブリンの巣穴前` để người dùng có thể tự vào test trực quan nhanh.
- **Toàn vẹn DB live:** `src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db` bảo toàn từng byte (`SHA-256 = 64D43B1B89CBB990A94CB27A540C7E676671F7AADEDC94B7F073BAFA00CD8D90`, `MATCH=True`).
- **Git:** Chưa `git commit` hay `git push`.

## 22. Cập Nhật Bổ Sung (2026-12-20) — Sửa Lỗi Quái Nhiệm Vụ Không Spawn (`200005005`, `200005009`, `500005003`)

### 1. Nguyên Nhân Gốc Đã Xác Minh
- Trong `exportAOJP.c` (`Game_Spawner_Manager__SetSpawnerNO`), client chỉ spawn `EnemySpot` khi `POS` khớp với một anchor có sẵn trong bundle `SpawnList_{area:D2}_001` của client. Các `POS` tự chế (`200005005`, `200005009`, `500005003`) bị client bỏ qua hoàn toàn.
- Bundle gốc trong JP PC Cache có sẵn các anchor quest-only (`segs[9] == 1`) đánh số nhỏ:
  - `Game/Field/MapArea/Data/spawnlist_10_001` (`791b2e1682ff8ccaf604eb07bedb59e1`): `POS = 1 (-5,2,-180)`, `2 (-20,0,-240)`, `3 (-40,2,-225)` cho `200005005` (`妖精王の憂鬱2`, `BDR = 3`).
  - `Game/Field/MapArea/Data/spawnlist_01_001` (`a60d086736bbf3e5dbb0054f2a89fba4`): `POS = 4 (170,0,-130)`, `5 (190,0,-120)`, `6 (210,0,-90)` cho `200005009` (`ホップの訓練2`, `BDR = 4`) & `500005003` (`王国一の騎士2`, `BDR = 3`).
- Hai lỗi phụ trong [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs):
  - `ParseSpawnListForArea` lưu các anchor quest-only đánh số nhỏ (`pos < 100_000_000`) vào `_questEnemyTemplateCache` dưới `DF` thường (`501/301/3112`), có nguy cơ rò rỉ khi nhận quest ủy thác đánh quái thường.
  - `ResolveQuestEnemySpawn` chưa ưu tiên khớp `(SpotPosId, EnemyDf)` trước khi dùng fallback, dễ lẫn `Level`/`WaveCount` khi `200005009` và `500005003` dùng chung `POS = 4, 5, 6`.

### 2. Thay Đổi Đã Áp Dụng & Kiểm Chứng
- [QuestEnemySpawn.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/QuestEnemySpawn.csv) (`UTF-8 BOM CRLF`): tách `200005005` → `POS = 1, 2, 3` (`LV=16, WaveCount=1`); tách `200005009` → `POS = 4, 5, 6` (`LV=15, WaveCount=2`); tách `500005003` → `POS = 4, 5, 6` (`LV=5, WaveCount=1`).
- [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs): siết `if (pos >= 100_000_000) questEns.Add(spotObj);` trong `ParseSpawnListForArea` và ưu tiên khớp `(SpotPosId, EnemyDf)` trong `ResolveQuestEnemySpawn`.
- [Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs): thêm **Suite `10I`** (`10I-1..10I-4`).
- **Kết quả Tầng 1:** `AOPrivateServer` & `AOPrivateServer.SmokeTest` build **`0 Warning(s), 0 Error(s)`**; `SmokeTest`: **`PASS=144, FAIL=0 (25.77s)`**, `CatchAllCount=0`.
- **Toàn vẹn DB live:** `ao_private.db` giữ nguyên từng byte (`SHA-256 = CA67BB8619EF908778C85BDF98537F1D8388184C7AFF4766FEFA7409ECB6915A`, `MATCH=True`).
- **Fix popup `[▶] 受注` lặp sau mỗi tiến độ dở (`NOW < BDR`):**
  - **Nguyên nhân OG (`exportAOJP.c`):** `GameStateManager__ModifyResponseData` đẩy **mọi** phần tử trong `ResponseDataCommon.QST.LIST` vào `sUpdateQuestList` → `QuestAcheiveManager.Regist` → `QuestPerform` coi `STT=3 && STP=2` là quest mới bắt đầu và tự mở popup `受注`.
  - **Khắc phục (`7` vị trí / `4` file):** Bỏ nhánh `else if (changedQuests.All(...)) changedQuests.Add(q);` khi quest chưa hoàn thành (`STT=3`) tại [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs) (`FinishBattle`), [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs) (`OnEnterField`, `TryAdvanceGatherQuestLocked`), [PlayerStateService.AlchemyAndShop.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.AlchemyAndShop.cs) (`ExecuteAlchemyAlter`), và [PlayerStateService.DungeonAndVillage.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DungeonAndVillage.cs) (`GetVillageInfo` kèm cờ `villageStateChanged` giữ lưu DB, `EnterDungeonFloor`, `ActivateDungeonGimmick`). Giữ nguyên `CompleteQuestLocked` phát `STT=4` và quest nối chuỗi `STT=3`.
  - **Kiểm chứng:** Mở rộng Suite `10I` (`10I-1` & `10I-3`) kiểm tra không rò rỉ `QST.LIST` ở các trận dở (`partialLeak=False`), `quest2/Show` vẫn giữ đúng `NOW=1/2` (`showOk=True`), và trận cuối phát `STT=4, CLR=1` (`finClear=True`). Build **`0 Warning(s), 0 Error(s)`**, `SmokeTest`: **`PASS=144, FAIL=0 (26.11s)`** (`ao_private.db` giữ nguyên `SHA-256 = E8C41EA5389A2430E668D170BBB580ACF1C3045A967AD5AA812867BCEEACCEB2`, `MATCH=True`).
- **Đồng bộ `EnemyDropPool.csv` theo đúng `enemy.json` / `item.json` JP gốc (13 mục sai + 3 `[Thiếu Data OG]` chốt Đề xuất A + 4 mục OG bổ sung):**
  - Sửa [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv) (`UTF-8 BOM CRLF`, `98` dòng, `9` cột):
    - *Quái thường (chuẩn OG):* `1701` → `端切れ` (bỏ `神秘のミルク`); `701` → `マッシュルーム` (bỏ `フェアリーバター`); `702` → `マッシュルーム + ヤドクタケ`; `202`/`203` → `端切れ + 神秘のミルク + クズ鉄` (bỏ `水晶`).
    - *Chốt Đề xuất A (`[Thiếu Data OG]`):* `1702` → `端切れ`; `206` → `端切れ + 神秘のミルク + クズ鉄`; `403` → `端切れ + 小動物の骨` (bỏ `ゼラチン`).
    - *Boss tầng & Boss Quest/Khảo thí (`ForceRareChest=1`, mọi dòng giữ `IsRare=1` để không bị lọc mất trong `PickEnemyChestItemDf`):* `10202`/`100004005`/`400004001` → `端切れ + 神秘のミルク + クズ鉄`; `10203` → `クズ鉄 + 壊れた鎧` (bỏ `水晶`); `10210` → `クズ鉄 + 壊れた鎧 + 折れた棒` (bỏ `黒曜石`); `13106`/`400005001` → `でかぷに玉`; `13107` → `でかぷに玉 + でか赤ぷに玉`; `13110` → `でかぷに玉 + でか赤ぷに玉 + でか黄ぷに玉`; `100005004` → `クローバー + 四つ葉のクローバー + ジギタリスの葉`.
    - *Bổ sung rõ ràng quái/boss OG còn thiếu:* `601` (`トレント` → `トレントの枝`), `3111` (`きんぷに` → `金ぷに玉 + 原初の灰`), `10211` (`菌愛のホブゴブリン` → `クズ鉄 + 壊れた鎧 + 折れた棒`), `10601` (`上層の主トレント` → `トレントの枝`).
  - Thêm **`10I-5`** trong [Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs) khóa purity cho cả `22` quái/boss và bất biến `ForceRareChest => IsRare`.
  - **Kết quả Tầng 1:** Build **`0 Warning(s), 0 Error(s)`**, `SmokeTest`: **`PASS=145, FAIL=0 (22.54s)`**, `mismatches=[]`, `forceRareViol=[]`, `ao_private.db` giữ nguyên (`SHA-256 = C83D8C03DAD207E87FB021487EC464AC71669AB0FD41414F52C07DF2C8213DF2`, `MATCH=True`).
- **Đổi ưu tiên anchor Floor Boss Dungeon sang `POS = 2999` (chuẩn OG prefab `BossRoom`):**
  - **Bằng chứng EN OBB prefab:** Trong `Dungeon_011_BossRoom` (Albus `10001`), `Dungeon_101_BossRoom` (Fairy Land `100001`, đã tính rotation parent), và `Dungeon_052_BossRoom`, cửa vào `WarpRoom` nằm tại `Doorway (3.0, 0.0, 7.5)`, còn `00002999_Spawner_Enemy` nằm tại `(2.99, 0.0, 5.71)` (ngay mũi nhọn tam giác trước cửa `WarpRoom`), trong khi `2997` là góc trái dưới `(-1.23, 0.0, -0.45/-1.09)` và `2998` là góc phải dưới `(4.59, 0.0, -1.09)`. Riêng `Dungeon_051_BossRoom` đặt `00002999_Boss` tại `(3.0, 0.0, 6.0)`, và `Dungeon_021_BossRoom` chỉ có `00002998` tại `(1.82, 0.0, 1.47)`.
  - **Khắc phục:** Trong [PlayerStateService.DungeonAndVillage.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DungeonAndVillage.cs) (`CreateDungeonFloor`), đổi thứ tự ưu tiên chọn `bossPos` sang `2999 → 2998 → 2997 → bossAnchors[0] → 2999` và bỏ biến thừa `hasQuestBoss`.
  - **Regression test:** Cập nhật Suite `10H` trong [Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs) kiểm tra `10001 10F` & `100001 10F` spawn tại `POS = 2999` và fallback `POS = 2998` khi prefab không có `2999`.
- **Git:** Chưa `git commit` hay `git push`.


## 23. Triển Khai Giai Đoạn 3 Lõi + Chặng 3A (2026-12-21) — Area 2 `リブルム`, Ch.6–11, Thời tiết `WEA_*`, `Angelica`, Cooking `310xxx`, Exam 3 & `24` Boss `OnlyOnline=0`

### 1. Phân Tách Nguồn Dữ Liệu (`AGENTS.md §4.9`)
- **`[Xác minh OG]`:**
  - `exportAOJP.c` (`SpotBase__GetWeatherArray`): mapping `[Sun, Rain, AfterRain, Snow, Wind]` → `[WEA_FIN, WEA_CLO, WEA_RAI, WEA_SNO, WEA_AFR]`; `mapInfo.json` cung cấp danh sách stage mặt đất & `FieldDungeon`; `SpawnList_02_001..005.txt` (`44` pickup spots duy nhất sau dedup `02_004` vs `02_003`), `SpawnList_02_001..003_Dun.txt` (`cols[9]` là cột meta); `gateInfo.json` (`3/4/5/15/17`).
  - `quest.json` (`m_vList`): `KEY_QUEST` Ch.6–11 (`2007..2012`), `200010007` chiêu mộ `Angelica`, `200007001`/`200010007` thưởng `+10` Cole, `100010002` `QuestArea 4001` tại `5F` của `20001`.
  - `enemy.json`: đúng `24` boss có `bOnlyOnline=1`; `areaDetail.json` `iAreaID=2` (`iLevel=10`, `iItemIDList` chuẩn); `93/93` ADV Ch.6–11 & `954` voice (`251` Cache/Custom + `703` EN OBB, `0` thiếu).
- **`[Thiếu Data OG / Server-Only]`:**
  - Cấp độ quái mặt đất (`Area 2: 10–17`), trọng số drop chi tiết `GatherDropPool.csv` / `GimmickDropPool.csv` / `EnemyDropPool.csv` cho boss thiếu mô tả `"落とす"` (đã gắn chú thích `[Server-Only]` trong CSV để chỉnh tự do), và quyết định `4A` cho `RainWater (8)` ở Area `1/10` (giữ `Sun+Rain+AfterRain` tránh kẹt Ch.1).

### 2. Thay Đổi Mã Nguồn, CSV & AssetBundles
- **Config (`42` bảng CSV, `262` enum):** Tạo [AreaUnlockRule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/AreaUnlockRule.csv), [SpotWeatherRule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/SpotWeatherRule.csv); cập nhật `GameConfigEnums.cs`, `GameConfigModels.cs`, `GameConfigStore.cs`, `QuestChapterPolicy.csv` (`MaxImplementedMainChapter=11`, `MaxImplementedSideChapter=11`, `HardModeUnlockChapter=31`), `DegreeMissionRules.csv` (`+51`), `SideQuestPrerequisite.csv` (`+38`), `CommissionPool.csv` (`+25`, gồm `8` Cooking `310001001..008`), `DungeonConfig.csv` (`20001`, `20101..20103`), `DungeonFloorRule.csv`, `QuestEnemySpawn.csv` (`+25`), `FieldEnemyZone.csv` (`+13`), `GatherToolRule.csv` (`Grape=11`), `GatherDropPool.csv` (`+89`), `GimmickDropPool.csv` (`+16`), `EnemyDropPool.csv` (`+42`), `MasterOverride_Enemy.csv` (`24` boss `OnlyOnline=0`), `EnumReference.csv`, `config/README.md`.
- **Server C#:** `PlayerStateService.cs` (`KillsByEnemyDf`, lazy `mapInfo.json`), `Battle.cs`, `Degree.cs` (`AcademyPoints=13`, `SpecificEnemyKillCount=14`), `Field.cs` (multi-stage dedup `(spotType, pos)`, `ResolveWeatherMaskArray`, `ResolvePickupWeather`, `TryCheckAreaAccess` Default-Deny, in-place `QuestEnemySpawn`), `Quest.cs` (`SyncUnlockedAreasLocked`), `DungeonAndVillage.cs` (`cols[9]` fix, `type 9/12`, `QuestArea 4001` scope `5F`, dynamic boss/gimmick), `FieldAndDungeonEndpoints.cs`.
- **Bundles:** [build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py) (`--only spawnlist_jp`: `+55` JP `SpawnList` bundles), [sync_master_csv.py](file:///e:/PostGitHub/AOPrivateServer/scripts/sync_master_csv.py) (`Enemy=24`, `Skill=4`). `verify_bundle.py --manifest --check-known`: **PASS (`entries=5656, missing=0, bad_size=0, bad_hash=0`)**.

### 3. Lỗi Gặp Trong Phiên Kiểm Chứng & Cách Xử Lý
1. **5 lỗi compile DTO trong Suite 11 (`Program.cs`):** `ALC.RSP -> ULRCP`, `WealthChargeData -> WealthCompensationData`, `titles.API.LIST -> titles.API`, `QuestIdRequest -> QuestAchieveRequest/QuestGiveupRequest`, `PlayerInfoResponse -> ProfileInfoResponse` và thêm helper `Wth`.
2. **Suite `3A`/`6`/`10I` fail do thay đổi Phase 3 dự kiến:** Cập nhật Suite `3A` (`LoadedTableCount=42`, `MaxImplemented*=11`, `HardModeUnlockChapter=31`, `EnemyOverrides=24`), thêm `ClearedQuestDfs.Add(200003003)` ở Suite `6` và `10I` để vượt Area Gating `Area 10`.
3. **Suite `11A`/`11E`/`11F` fail lần 1:** `SpawnList_02_001..004.txt` không có `SpotKind=8/10` (`44` unique pickup spots sau dedup `02_004` vs `02_003`, tất cả `WEA_FIN=1`); sửa route `/com/mission/Title` & `/explore/field/quest2/Achieve`; sửa kỳ vọng Cole Village 2 `5000 + 10 (200010007) + 10 (200007001) - 20 = 5000`.
4. **MuMu 12 `test_phase3a_*`:** (a) Popup `62.9KB 更新データがあります` xuất hiện ~8s sau `version.dat` -> chờ 8s rồi bấm `はい (595, 402)`; (b) Rollover JST `2026-12-22` bật Login Bonus + `火曜の課題` và bấm mù `(874, 29)` mở nhầm `プレゼントBOX` -> đặt `LastClaimedJstDate='2026-12-22'` trên clone & thử `でかける (908, 490)` trước; (c) Trên Field, `マップ` nằm ở `(858, 178)` (không phải `212`) và tự mở sẵn `エリアリスト`.

### 4. Kết Quả Kiểm Chứng 2 Tầng & Toàn Vẹn Save
- **Tầng 1:** `dotnet build AOPrivateServer.sln --no-restore` (`0 Warning(s), 0 Error(s)`); `AOPrivateServer.SmokeTest` **`PASS=150, FAIL=0 (24.36s)`**, `CatchAllCount=0`.
- **Tầng 2 Live MuMu 12 (trên `tests/e2e_run/phase3a_live_clone.db`):**
  - `discover` (`p3a_01..04.png`): Academy, `10章 未開放` (`11..14章` khóa), World Map & `エリアリスト` (`船着き場/ローサ=メイズ/茨の結界前/ウーファ前`), **`AUDIT rc=0`**.
  - `area2` (`p3a_05..09.png`): `依頼` (`公認試験1/2` + `【食材報酬】`), `コンテナ 27/100 ↔ 104/500`, JP `02_Field_Title` (`リブルム 風雅なる紅`), `MapArea_02_001` (EN OBB, zero pink shaders), **`AUDIT rc=0`**.
  - `extra` & `v2_d20001` (`p3a_13..15.png`, `p3a_02_002_thorn_front.png`): `MapArea_02_003` (`ウーファ前`, grapevines, `→：ウーファ`) và `MapArea_02_002` (`歴代のリブルム当主の墓`) đều render sắc nét zero pink shaders, `FieldReload -> Area=2`, **`AUDIT rc=0`**. *(Ghi chú: Village 2 `ウーファ` & Dungeon `20001` đã pass HTTP đầy đủ ở SmokeTest `11D/11F`; run swipe tự động dừng trước hàng rào nho/cột đình nên chưa vào thẳng cảnh 2D/1F trong run này.)*
- **Toàn vẹn `ao_private.db`:** `SHA-256 = 9D969B226512A06E3E5608B6ECB0DA33EC13F3963C38B63C20B3087D4A343D4F` (khớp từng byte trước & sau test), không còn tiến trình `AOPrivateServer.exe` chạy ngầm.
- **Git:** Chưa `git commit` / `git push` (nhánh `Develop`, baseline `a34b026`).

---

## 24. Hoàn Tất Toàn Bộ Giai Đoạn 3 (`3B–3E`) — Ch.12–52, Areas `3/5/6/7`, `29` Dungeons, `鏡界` (`101/102/106/107`), ExtraQuest, `2,547` JP Voices & Vá Lỗi Bare `\r` `SpawnList` (2026-12-21)

### 1. Phân Tách Nguồn Dữ Liệu (`AGENTS.md §4.9`)
- **`[Xác minh OG]`:**
  - `exportAOJP.c`: `Game_Spawner_Manager__MakeSpawnerList` tách `TextAsset.text` **chỉ theo `'\n'` (ASCII 10)**; `Game_UI_GateMap__OnAPI_GateInfo` lọc các cột Area List thường bằng `iUnlockGateId > 0` trong `Gates` (riêng `鏡界` có `iUnlockGateId` âm `-4/-3/-6/-5` tự hiện trên bản đồ `HARD`); `MasterHardModeInfo` kiểm `Profile.TTLS` chứa `DF=1001`.
  - `quest.json` / `extraquest.json` / `gateInfo.json` / `areaDetail.json` / `enemy.json`: trọn bộ `52` chương, chuỗi `Event == 28` (`800028001..120`, rematch `800028988..998`), `ExtraQuest` (`850001001..1006` tại `8020001 5F POS=1001/1002`, thưởng `EX_DF0..4`), `Valerian (DF=7)` qua `200016006`, `8/8` bài `公認試験`, và `2,547` file thoại JP `.m4a` thật (build từ `atelier_online_data_unpack/public/audios`, **`0` silent fallback**).
- **`[Thiếu Data OG / Server-Only]`:**
  - Cấp độ quái mặt đất (`Area 3: 18–28`, `Area 5: 28–38`, `Area 6: 38–52`, `Area 7: 52–65`, `鏡界 101/102/106/107: 60–75`), trọng số drop chi tiết & Boss thiếu mô tả `"落とす"` trong `enemy.json` đều được gắn `[Server-Only]` trong CSV để chỉnh tự do.
  - `8` scene + `2` BattleArea thiếu của `106_*`/`107_*` được **nhân bản bằng UnityPy (`5A-A`)** từ địa hình EN OBB `06_*`/`07_*` vào `CustomBundles/` (hiệu ứng lọc màu tím/đỏ hoạt động tự nhiên qua `MasterCameraFilterInfo`, nhưng chưa có hạt bụi tím riêng).
  - Duy nhất `1` texture không phải kịch bản còn thiếu trên toàn `version.dat`: **`ADV/ADV_Item_Texture/adv_item_texture_0043`** (không có trong Cache, Custom hay EN OBB).

### 2. Thay Đổi Mã Nguồn, CSV & AssetBundles (`3B–3E`)
- **C# Server:** `MasterQuestCatalog.cs` (`Event`, `ExtraTiers`, Mirror linear chain `Event==28`), `PlayerStateService.Field.cs` (`SyncUnlockedAreasLocked` hỗ trợ `HardModeTitle`, `ResolveEnemyDf` tự nâng `100xxxx` cho `areaId >= 100`, sửa `QuestDF != EnemyDF`, **tách `'\n'` thuần**), `PlayerStateService.DungeonAndVillage.cs` (`ReturnArea`, `8020001 5F POS=1001/1002`, **tách `'\n'` thuần**), `PlayerStateService.Quest.cs` (Mirror Story/Rematch + ExtraQuest + `extraKeyCharaTier`), `PlayerStateService.Degree.cs` (guard `DF=1001` khi `< HardModeUnlockChapter`), `QuestAndPartyEndpoints.cs` (`/explore/dungeon/quest2/Extra/Finish`).
- **CSV Config (`42` bảng):** `QuestChapterPolicy.csv` (`52/52/31`), `AreaUnlockRule.csv` (`3/5/6/7/101/102/106/107` bật; `4/8/9/90` giữ khóa), `CompanionJoin.csv` (`Valerian DF=7`), `DegreeMissionRules.csv` (`810` dòng, `0` thiếu UNLOCK), `SideQuestPrerequisite.csv` (`+15`), `CommissionPool.csv` (`+83`), `DungeonConfig.csv` (`29/32` bật, giữ khóa `1/10002/20002/20003/40001/40002/9990001`), `DungeonFloorRule.csv` (`+33`), `FieldEnemyZone.csv` (`+28`), `QuestEnemySpawn.csv` (`+149`), `EnemyDropPool.csv` (`+100`, `ForceRareChest => IsRare`), `GatherDropPool.csv` (`364` dòng, `119/119` nguyên liệu thô quest), `GimmickDropPool.csv` (`+20`), `config/README.md`.
- **AssetBundles ([build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py)):** `--only mirror_clone` (`10` bundle với `ext.path`/`ext.name` lowercase), `--only voice` (`2,547` JP ADV voice, skip `7,764` bundle EN OBB), và sửa `--only spawnlist_jp` + `build_spawnlist_99`.

### 3. Lỗi Nghiêm Trọng Phát Hiện Khi Test Live & Cách Xử Lý
- **Crash `IndexOutOfRangeException` tại `85.00%` khi vào Area 3 (`Game_Spawner_Manager.MakeSpawnerList`):**
  - *Nguyên nhân gốc:* `17/73` file JP `SpawnList_*.txt` chứa ký tự **bare `\r`** bên trong nội dung biển chỉ dẫn (vd `11007,5,...,アーテルトンネル\r<br>「エルレウム領への通り道」/4/3`). `build_tutorial_bundles.py` dùng `read_text(encoding="utf-8")` khiến Python universal-newlines tự biến `\r` thành `\n`, chặt đôi dòng biển chỉ dẫn! Unity chỉ tách theo `'\n'` nên ném `IndexOutOfRangeException` trên Areas `3, 5, 6, 7` (và có thể cả `1, 2, 10`).
  - *Khắc phục:* Đổi sang `read_bytes().decode("utf-8-sig")` tại [build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py#L852) & [line 1489](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py#L1489); đổi `File.ReadAllLines` sang `File.ReadAllText(...).Split('\n')` tại [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs#L386) & [PlayerStateService.DungeonAndVillage.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DungeonAndVillage.cs#L366).
  - *Xác minh:* Rebuild `--only spawnlist_jp` (`55` bundle); UnityPy audit toàn bộ `57` custom `spawnlist_*` bundles: **`checked=57, total_cr=1261, bad_lines=0`**.
- **Ghi chú nhỏ khi test trận `Mirror 101` (`p3f2_13b_mirror101_native.png`):** `logcat.txt` ghi `1` lỗi `NullReferenceException` ở `Game_Chara_BA_Base+<AnimLoad>` khi 1 đồng đội trong party clone nạp animation Blaze Arts lúc vào trận `Lv62 鏡ぷに` (`1003101`), không liên quan tới bản đồ `Mirror 101` hay `Mirror 106` (`Logcat lines : 0`).
- **Tối ưu script E2E:** Sửa `wait_home` kiểm `"/assets/Android/AssetVersion/version.dat"` thay vì `"version.dat"` (tránh khớp dòng banner startup) và thêm kiểm pixel `is_arealist_open`/`is_hard_mode`.

### 4. Kết Quả Kiểm Chứng 2 Tầng & Toàn Vẹn Save
- **Tầng 1:**
  - `verify_bundle.py --manifest --check-known`: **PASS** (`entries=8213, missing=0, bad_size=0, bad_hash=0`).
  - `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
  - `AOPrivateServer.SmokeTest` (cập nhật `3A` + thêm **Suite `12A–12E`**): **`Summary: PASS=155, FAIL=0 (29.20s)`**, `CatchAllCount=0`.
- **Tầng 2 Live MuMu 12 (trên bản sao cô lập `phase3_full_clone.db` đã stamp 5 cổng `3,6,8,24,33`):**
  - `p3_live_step2a.py` (**`AUDIT rc=0`**): **`39章 巫女チコリ`** + đủ 3 Degree khóa (`40..43章` khóa), **`【腕試し】プニ左衛門` + `公認試験1..4`**, **`特殊` (`みんなで討伐 Lv5` + `強化`)**, **`注目イベント！` (0 NRE)**, Area List đủ `2/3/5/6/7`, **`HARD` World Map + `EXクエスト` + Hard Area List (`101/102/106/107`)**.
  - `p3_live_step2b.py` (sau vá bare `\r`): **Area 3 (`ゴール・西門` + `03_Field_Title` + biển `宝石と鉱山の町「ゴール」` + `Lv20 黄ぷに`)** & **Area 6 (`茶屋きみどり前` EN OBB)** load sắc nét zero pink shaders, `logcat.txt` rỗng.
  - `p3_live_step2c.py`: **`EXクエスト` dialog OG (`「エクストラクエスト」は『みんなで』でのみ参加可能です`)**, **Mirror `101` (`鏡界白蓮池`)** vào trận `Lv62 鏡ぷに` (`1003101`) + hộp thoại `10コール でコンティニューしますか？`.
  - `p3_live_step2d.py` (**`AUDIT rc=0`**, `Logcat lines : 0`, `Frida Patch OK : True`): **UnityPy-cloned `maparea_106_003.dat` + `battlearea_1060001.dat` + `spawnlist_106_003.dat`** (`鏡界治定の道前`) render sạch **zero black screen, zero pink shaders**, filter đỏ/tím `MasterCameraFilterInfo` hoạt động, **`Lv70 鏡のレッドキャップ`** xuất hiện, mở lại `マップ` phản hồi mượt!
- **Toàn vẹn `ao_private.db`:** `stop --restore-db` hoàn nguyên chính xác từng byte (`SHA-256 = 9D969B226512A06E3E5608B6ECB0DA33EC13F3963C38B63C20B3087D4A343D4F`), khôi phục `PlayerPrefs`, `0` tiến trình `AOPrivateServer`/`frida` sót lại.
- **Git:** Chưa `git commit` / `git push` (nhánh `Develop`, baseline `a34b026`).

---

## 25. Bản Vá Nóng (2026-12-21) — Sửa Lỗi `PresentListItem.Init` NRE Khi Nhận Quà Item Login Bonus Ngày 3 (`ICON=10510001`)

### 1. Nguyên Nhân Gốc Đã Xác Minh (`logcat` + `ao_private.db` + `exportAOJP.c`)
- Trong `PresentListItem__Init`, mọi `info.ICON != 0` đều được client đưa thẳng vào `MasterWealth.Find(info.ICON)` **không kiểm tra `null`** (nếu `ICON == 0` thì dùng icon hộp quà mặc định `UIDefine.GetWealthIconPath(8)`).
- Ngày 3 của [LoginBonus.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/LoginBonus.csv) phát **Item `10510001` (`妖精の粉×2`)**, nhưng [PlayerStateService.Economy.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Economy.cs#L64) lại gán `ICON = r.RewardDf` (`10510001` — không có trong `wealth.json`), gây `NullReferenceException` trong `PresentListItem.Init` → Hộp quà hiện rỗng & thoát ra làm đơ UI Học viện.

### 2. Thay Đổi Đã Áp Dụng
- [PlayerStateService.Economy.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Economy.cs#L37-L74): Nhánh `Item` luôn đặt **`ICON = 0`**; nhánh `Wealth` kiểm tra `knownWealthDfs.Contains(r.RewardDf) ? r.RewardDf : 0`.
- [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs#L1033-L1072): `NormalizePresentsLocked` tự động sửa mọi present cũ có `ICON != 0 && !knownWealthDfs.Contains(p.ICON)` về `0` (cứu nguyên vẹn quà `ID=1536` `妖精の粉×2` trên save hiện tại của user).
- [PlayerStateService.Quest.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Quest.cs#L1003): Gọi `SyncInventoryCounts(s.Inventory, s)` sau `ReceivePresents` để đồng bộ `RCK.CNT`.
- [protocol_pitfalls.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md): Bổ sung bẫy `#33`.
- [Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs): Bổ sung test hồi quy **`9C-3`**.

### 3. Kết Quả Kiểm Chứng 2 Tầng & Toàn Vẹn Save
- **Tầng 1:** `dotnet build tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-restore` (`0 Warning(s), 0 Error(s)` — chưa rebuild `AOPrivateServer.Launcher` do cửa sổ Launcher `PID 4616` đang mở); `SmokeTest`: **`Summary: PASS=156, FAIL=0 (30.94s)`**, `CatchAllCount=0`.
- **Tầng 2 Live MuMu 12 (trên bản sao cô lập `present_fix_clone.db` từ save hiện tại):**
  - `pfix_02_present_open.png`: Hộp quà hiện rõ icon rương mặc định + **`ログインボーナス×2` / `3日目のログインボーナスです。` / `受取`** (`0` NRE).
  - `pfix_03_present_claimed.png`: **`受け取りました。`** (`CNT: 1 → 0`).
  - `pfix_04_rucksack_responsive.png` & `pfix_05_shop_responsive.png`: Quay lại Học viện mượt mà (KHÔNG đơ UI), `リュック` hiện **`所持数 29/100`** (`27 + 2`) kèm 2 lọ `妖精の粉` ngay đầu danh sách, `ショップ` mở bình thường.
  - **`AO E2E AUDIT rc=0`** (`Logcat lines=0`, `0 [CATCH-ALL]`, `0 HTTP 5xx`, `0 Server Ex`, `0 Unity/Fatal Err`, `Frida Patch OK=True`).
- **Toàn vẹn `ao_private.db`:** Khôi phục nguyên vẹn từng byte (`SHA-256 = 867BA1E22E7D303BDA0D832C8EE23F2FAE8EABA5C0843909B76FC20B79E2E35B`, `match=True`).
- **Git:** Chưa `git commit` / `git push` (sau `b5b8304` trên `Develop`).

---

## 26. Bản Vá Nhỏ (2026-12-21) — Đồng Bộ Bột Tiên (`hasPowder`), Dụng Cụ Tiên (`hasTool`) & Trait Cho Gimmick Đá Trong Hầm Ngục

### 1. Nguyên Nhân
- Tại nhánh đập đá/gimmick thường (không phải `QuestArea`) trong [PlayerStateService.DungeonAndVillage.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DungeonAndVillage.cs#L891-L905) (`ActivateDungeonGimmick`), code còn để tạm `Random.Shared.Next(20, 55) + flr / 2` và không truyền `trt`, nên bỏ sót `hasPowder` (Bột Tiên `妖精の粉`), `hasTool` (Dụng cụ tiên) và Trait — khác với `PickDungeonSpot` và `ActivateGimmick` ngoài Field.

### 2. Thay Đổi Đã Áp Dụng
- [PlayerStateService.DungeonAndVillage.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DungeonAndVillage.cs#L891-L905): Tính `hasTool`, `hasPowder`, truyền `hasTool` vào `ResolveGatherRows(...)`, gọi `RollGatherQualityAndTrait(dArea, chosenRow, hasTool, hasPowder)`, cộng `flr / 2` (kẹp `1..100`), và truyền `trt: trt` vào `CreateInventoryItem(...)`.
- [Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs#L3891-L3903): Bổ sung test hồi quy **`10C-2`** kiểm tra `/explore/dungeon/item/Sprinkle` + `/explore/dungeon/gimmick/Activate` (`POS == 3001` tại `10001 1F`) bảo đảm rớt đồ `QTY >= 25`.

### 3. Kết Quả Kiểm Chứng Tầng 1
- `dotnet build tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-restore`: **`0 Warning(s), 0 Error(s)`** (giữ nguyên cửa sổ `AOPrivateServer.Launcher` `PID 4616`).
- `AOPrivateServer.SmokeTest`: **`Summary: PASS=157, FAIL=0 (30.04s)`**, `CatchAllCount=0` (PASS `10C-2`).

---

## 27. Vá Lỗi Wave Quái Dungeon, Tách Pool Đồng Hành Hầm Ngục, Alias `Stone↔StoneN` & Kiểm Toán `QuestEnemySpawn.csv` GĐ 3 (2026-12-22)

### 1. Nguyên Nhân Gốc Đã Xác Minh
1. **Bug ép solo 1 con/đợt trong Dungeon (`ResolveQuestEnemySpawn`):** Nhánh fallback thứ 4 của `ResolveQuestEnemySpawn` khớp chỉ theo `AreaId + SpotPosId` mà bỏ qua `EnemyDf` và `DungeonId`, nên các bãi quái thường `NO=1..3` của `100001` (khớp nhầm `200005005`), `NO=4..6` của `10001` (khớp nhầm `500005003`) và `NO=1..5` của `20001` (khớp nhầm `200008002`) đều bị ép `forceSolo = true`.
2. **Trộn quái ngoài Field vào wave Dungeon (`RollCompanionEnemyDf`):** Khi `isDungeon == true`, code vẫn đọc `FieldEnemyZone.csv` của `ReturnArea` (có thể kéo nhầm `401 グレイウーズ` vào `100001`).
3. **Lệch `SpotKind` đá & `GatherAreaId` trong hầm ngục:** `100001` và các dungeon Area `5/6/7/102/106/107` chỉ có `StoneN (17)` trong `GatherDropPool.csv` nhưng `POS=1001` và gimmick đá gọi `Stone (3)`, đồng thời `ActivateDungeonGimmick` chưa dùng `floorRule.GatherAreaId` và `GatherQualityBonusPerFloor`.
4. **Lệch dữ liệu `QuestEnemySpawn.csv` của các Dungeon GĐ 3:** Một số dòng boss/quest trỏ sai `AreaID`, `DungeonID`, `DungeonFloor` hoặc `Level` so với `quest.json`, `dungeonInfo.json`, `SpawnList_*_Dun.txt` và `DungeonFloorRule.csv`.

### 2. Thay Đổi Đã Áp Dụng
- [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs):
  - `ResolveQuestEnemySpawn(areaId, spotNo, enemyDf, dungeonId = 0)`: lọc đúng `sp.DungeonId == dungeonId`, siết nhánh `QuestDf` về `spotNo >= 100_000_000`, và xóa nhánh fallback thứ 4 chỉ khớp `SpotPosId`.
  - `ResolveGatherRows(...)`: bổ sung alias `GetSpotKindAlias` (`Stone↔StoneN`, `Tree↔TreeS`, `Flower↔FlowerN`, `Fishing↔ShiningFishing`) trước khi rơi về `GetAreaDrops`.
- [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs):
  - Thêm `RollDungeonCompanionEnemyDf(...)` chỉ chọn quái thường (`!IsBoss`, `Size < 2`, `DF < 100_000_000`) từ `dgnField.ENS` (với `FieldDungeon`) hoặc `DungeonFloorRule.NormalEnemyDfs` / `EnemyPoolDfs`.
  - `StartBattle` truyền `activeDungeonId` vào `ResolveQuestEnemySpawn` và dùng `RollDungeonCompanionEnemyDf` khi `isDungeon && activeDungeonId > 0`.
- [PlayerStateService.DungeonAndVillage.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DungeonAndVillage.cs):
  - `BuildFieldDungeonPayloadLocked`: chỉ tra cứu `QuestEnemySpawn` khi `isQuestOnly == true`.
  - `ActivateDungeonGimmick`: dùng `floorRule.GatherAreaId` và `qBonus = (flr / 2) * floorRule.GatherQualityBonusPerFloor` đồng bộ với `PickDungeonSpot`.
- [QuestEnemySpawn.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/QuestEnemySpawn.csv): Cập nhật **`31` dòng** chuẩn hóa `AreaID` / `DungeonID` / `DungeonFloor` / `Level` (gồm `100035003 -> 60001 3F`, `200014005 -> Area 3`, `200017009 -> 10001 30F`, `200018007 -> 100001 20F`, `200019008 -> 20001 20F`, `200028004 -> 20001 35F Lv45`, `200030003`/`400016003`/`900000009 -> 100003 1F`, `900000010 -> 100002 1F`, `800028062` & 8 boss `800028095..115` + `800028993 -> 1070004 1F`, `800028995 -> Area 107`, cùng các mốc level boss tầng `200004002/05012/10008/15005/21014/26004/27003/29001/31001/36002`). Giữ nguyên BOM UTF-8 & CRLF.
- [Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs): Bổ sung test hồi quy **`12F`** kiểm chứng wave đa quái (`100001`/`10001`/`20001`), purity pool `100001` (0% `401`), alias `Stone↔StoneN` và toàn vẹn `QuestEnemySpawn` với `DungeonConfig`.

### 3. Kết Quả Kiểm Chứng Tầng 1
- `dotnet build tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-restore`: **`0 Warning(s), 0 Error(s)`**.
- `AOPrivateServer.SmokeTest`: **`Summary: PASS=158, FAIL=0 (43.74s)`**, `CatchAllCount=0` (`10I-1..4` và **`12F` PASS**: `maxW=(3,3,3), bad100001=[], stone=(10330001,10010003,10330001|10020002), badQ=[], exactQ=True`).
- **Git:** Chưa `git commit` / `git push` theo yêu cầu.

---

## 28. Kiểm Toán & Nghiệm Thu Toàn Diện Giai Đoạn 3 (`1A + 2A + 3A`) + Vá `UnlockGate.NA` & `bDummy=1` (`2026-12-22`)

### 1. Phát Hiện & Nguyên Nhân Gốc Đã Xác Minh
1. **3 Hầm ngục EN OBB thiếu anchor `QuestArea`/Boss (`70002`, `70003`, `10001`) + custom Boss anchor (`60002`, `8020001`):**
   - `Game_Spawner_Manager__UpdateLatestQuest` (`exportAOJP.c`) so khớp đồng thời `masterQuest.ARA[0].DF == GimmickSpotData.POS == SpawnerData.m_pos`.
   - `60002` dùng Boss anchor `2006`, `70002` dùng `402007`, `70003` dùng `502007`, và Extra Quest `8020001` dùng `850000000/850000001`.
   - Quest `200040003` (`TYPE=5012` `AoQuestType.Place`) có `TALK` phụ mang `DF == 0`.
2. **Mở rộng Whitelist EN OBB (`AoAssetStore`):**
   - `ADV/ADV_Item_Texture/` (`41`), `Game/Animal/` (`7`), `Icon/Enemy/` (`2`) là asset trung lập ngôn ngữ nhưng trước đó chưa nằm trong whitelist (bị chặn chung bởi prefix `ADV/` hoặc ngoài danh sách).
3. **Bug nhãn cổng trắng trong `エリアリスト` (`p3qa_b02_arealist.png`, `p3qa_c04_hard_arealist.png`):**
   - `Game_UI_GateMap_GateListGateBarList__MakeObject` lấy thẳng `UnlockGate.NA` từ server (`UnlockGateList.LIST`) đưa vào `UILabel.set_text` (chỉ cổng chính Area `1` và portal khởi đầu Hard Mode `-3..-6` đọc `MasterGateInfo.strName`).
   - `LoadGateNameLookup()` ghi đè `map[14]` (`bDummy=0` `"妖精郷"`) bằng dòng `bDummy=1` (`"妖精郷へ"`).
   - `GetOrLoadLocked` chưa có bước auto-backfill `UnlockGate.NA` rỗng/dummy trên save cũ/di trú.
4. **Cơ chế Thời tiết & NRE vô hại:**
   - Thời tiết động chạy client-side qua `Game_Sunlight_TimeManager__MoverUpdate_Normal` sau `Flag 29` → cập nhật roadmap sang `✅`.
   - `Game_Chara_BA_Base+<AnimLoad>` NRE là quirk OG khi `IsExistAsset==0` (đã ghi `protocol_pitfalls.md #34`, không Frida patch).

### 2. Thay Đổi Đã Áp Dụng (Chưa Commit/Push)
- **`1A` — Server-Side Dungeon Anchor Alias & MasterOverride Quest (`44` bảng CSV):**
  - [GameConfigEnums.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs), [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs): thêm `AoDungeonAnchorKind`, `DungeonConfigRow.BossAnchorPos`, `DungeonAnchorAliasRow`, `QuestMasterOverrideRow`.
  - [DungeonConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonConfig.csv) (thêm `BossAnchorPOS`: `60002=2006 / 70002=402007 / 70003=502007`), [DungeonAnchorAlias.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonAnchorAlias.csv) (mới, `5` Boss + `5` QuestArea), [MasterOverride_Quest.csv](file:///e:/PostGitHub/AOPrivateServer/config/master_override/MasterOverride_Quest.csv) (mới, `6` `ARA[0].DF`), [QuestEnemySpawn.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/QuestEnemySpawn.csv) (`100028004`, `200044001`, `850001001..006`), [EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv), [README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md).
  - [sync_master_csv.py](file:///e:/PostGitHub/AOPrivateServer/scripts/sync_master_csv.py): thêm `patch_quest_bundle` -> build `CustomBundles/a8646d309d8e551dc5df8a439fe15531` (`261,786` B, `entries=8214`, `verify_bundle.py PASS`).
  - [MasterQuestCatalog.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/MasterQuestCatalog.cs) & [PlayerStateService.DungeonAndVillage.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DungeonAndVillage.cs): áp `ARA[0].DF` overrides, `ResolveDungeonAnchorAlias`, `RefreshActiveDungeonQuestAreasLocked`, giữ `prefabPos == 4001 && floorNo != 5`, thay boss cùng `POS` và tự thỏa `TALK DF=0` trên quest `Place`.
- **`2A` — EN OBB Whitelist v2:**
  - [AoFileCrypto.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Assets/AoFileCrypto.cs): `EnObbWhitelistVersion = 2`, mở `ADV/ADV_Item_Texture/`, `Game/Animal/`, `Icon/Enemy/` (vẫn chặn cứng `ADV/` scripts, `Master/`, `Banner/`, `UI_Field_Title/`, `townmap_map_*` EN) -> **`19,205 / 19,249 (99.76%)`** (`custom=8,221`, `enObb=7,084`, `omittedMissing=47`).
- **Vá `LoadGateNameLookup` & `NormalizeGatesLocked`:**
  - [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs): bỏ qua dòng `bDummy=1` khi `map` đã có key (`DF=14 -> 妖精郷`); thêm `NormalizeGatesLocked` tự bù `UnlockGate.NA` rỗng/dummy trong `GetOrLoadLocked` (không sửa save `サイファ` vốn đã hợp lệ).
- **Hồi quy & Tài liệu:**
  - [Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs): cập nhật `3A/12C/12D` + thêm Suite **`13A–13G`** và **`13F-2`** (`UnlockGate.NA` backfill & `bDummy=1` skip).
  - Cập nhật [feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md), [protocol_pitfalls.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md) (`#34–#35`), và [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md).

### 3. Kết Quả Kiểm Chứng 2 Tầng & Toàn Vẹn Save
- **Tầng 1:**
  - `verify_bundle.py --manifest --check-known`: **PASS** (`entries=8214, missing=0, bad_size=0, bad_hash=0`).
  - `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
  - `AOPrivateServer.SmokeTest`: **`Summary: PASS=166, FAIL=0 (39.03s)`**, `CatchAllCount=0` (`13A` `native=11, alias=6`; `13B` `bossChecks=11, fieldDungeons=19`; `13C` `8/8` Villages; `13D` Weather+Powder; `13E` `24` Online Bosses/`8/8` Exams/`8/8` Cooking; `13F` NG+`サイファ` clone; `13F-2` `reload=(妖精郷,海底神殿前,鏡界ギド村前), stamp=(妖精郷,海底神殿前)`; `13G` `enCount=7084`, `HTTP 200`).
- **Tầng 2 Live MuMu 12 (`3A` trên bản sao DB cô lập `scratch/`, khôi phục `ao_private.db` sau mỗi lượt):**
  - **Run A (`runA_cypha.db`, 1:1):** client tải & parse `Master/Quest/quest.dat` custom (`255.7 KB`), `Shop チケット` (`908/909/910`), `6章 未開放` (7–10章 khóa), World Map không hiện `HARD`, `AUDIT rc=0`.
  - **Run B (`runB_ch31.db`):** đã fix `dismiss_startup_popups` không bấm nhầm `プレゼント`/`その他` và regex `Http404`; Ch.31 hiện nút `HARD`, `Area 2 リブルム` (`02_Field_Title` + cảnh rừng & WayPoint sạch, zero pink shaders, `FieldEnter2 Area=2, SPT=44, ENS=37, GIM=12, NPC=8`), `AUDIT rc=0`.
  - **Run C (`runC_ch52_mirror.db`, sau vá `UnlockGate.NA`):** Ch.52 `HARD` bản đồ tím + popup `EXクエスト` (`みんなで`), **`p3qa_c04_hard_arealist.png` hiện đủ 100% nhãn cổng tiếng Nhật dưới `鏡界フラーレス` & `鏡界カヌス` (0 nút trắng)**, `Mirror 107` (`FieldEnter2 Area=107, SPT=14, ENS=19, GIM=6`, `Lv74 鏡ぷに`, zero pink shaders), `AUDIT rc=0` (`0 [CATCH-ALL]`, `0 HTTP 5xx`, `0 Server Ex`, `0 Unity/Fatal Err`, `Frida Patch OK=True`).
- **Toàn vẹn `ao_private.db`:** Xác nhận **`SHA-256 = B08A858632F7A2561CA55087E9A74BDDB3929698AF60134240B43B55F70C8AFF`** (`450,560` B) nguyên vẹn trước và sau toàn bộ QA.
- **Git:** Chưa `git commit` / `git push` (để local trên nhánh `Develop`).

---

## 29. Hiệu Chỉnh Spawn Quái, Ngày/Đêm, Drop (`3111`/`1003112`), `Egg/Grape`, `Gimmick` & Kiểm Chứng Chiến Đấu Toàn Diện GĐ 3 (`2026-12-22`)

### 1. Các Điểm Đã Chốt & Khắc Phục (`1A-i, 2A+2C, 3A, 4A, 5A+5C, 6A`)
- **C# Engine:**
  - [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs): Sắp xếp `zones` theo khoảng `SpotNoMax - SpotNoMin` hẹp nhất trước ở `FindMatchingEnemyZone`, `ResolveFieldEnemyLevel` và `ResolveTimeMaskArray` (sửa `OrderByDescending` sai trước đó), và ưu tiên `ForceSolo` theo `EnemyDF` trước dòng `EnemyDF == 0`.
  - [PlayerStateService.Battle.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Battle.cs#L375): Mở rộng guard solo `leadDf is 3112 or 1003112`.
- **CSV Config (giữ nguyên UTF-8 BOM + CRLF):**
  - [FieldEnemyZone.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/FieldEnemyZone.csv):
    - `1A + 1A-i`: Gán đúng `4` loài tuyết OG cho Area **`7`** (`3123/1505/1902/102`, `12` bãi `52/58/64`) và Area **`107`** (`1003123/1001505/1001902/1000102`, `19` bãi `72/74/76`); `1902/1001902` **24/7**, `102/1000102` **đêm (`111000000111`)**.
    - `2A + 2C`: Area **`102`** 100% Mirror (`1..5 -> 1000801`, `20014..15/20026..27 -> 1003102`, `20018..19/20028/20030 -> 1000404` ngày) và mở rộng `SpotNoMax=99999999` (bắt thêm bug thật ở `SpawnList_102_001` `POS 90010025..90010028`!); Area **`101`** giữ `1003112` solo + `ForceRareChest`.
    - `6A`: Xóa dòng lỗi `1903` ở Area `3`, sửa dải `POS` Area `5/6` (`102001..399999`), bổ sung đủ `TimeMask12` Ngày/Đêm và `CompanionMixDFs` hợp lệ cho Areas `3, 5, 6, 7, 101, 102, 106, 107`.
  - [GatherDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GatherDropPool.csv) (`3A`): Thêm `SpotKind=12 (Bird/Egg)` cho Areas `3, 101, 102` và `SpotKind=11 (Grape)` cho Area `102`.
  - [GimmickDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GimmickDropPool.csv) (`4A`): Thêm `+36` dòng cho `break` (`Area 3/102`), `GrowthBomb` (`Area 6/7/102/106/107`), `Break_Rock` (`Area 7/107`), `IceBomb` (`Area 101/102`), `tree` (`Area 101`).
  - [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv) (`5A + 2C`): Gỡ `10040001 原初の灰` khỏi `3111 きんぷに` (`10330003 金ぷに玉`, `Weight=100, IsRare=1, ForceRareChest=1`); nâng `1003112` lên `IsRare=1, ForceRareChest=1`. Boss cốt truyện độc nhất giữ fallback `areaDetail` (`5C`).

### 2. Kết Quả Kiểm Chứng 2 Tầng & Toàn Vẹn Save
- **Tầng 1 ([Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs) cập nhật `10I-5` + thêm Suite `14A–14D`):**
  - `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
  - `AOPrivateServer.SmokeTest`: **`Summary: PASS=170, FAIL=0 (42.91s)`**, `CatchAllCount=0`:
    - `14A`: `9/9` Field Areas (`2,3,5,6,7,101,102,106,107`), **`45` trận**, **`69` drops kiểm chứng**, `0` sai lệch Day/Night/Lv/Spawn, `3` Side Quest Area `7` (`200038005`, `200039004`, `200041005`) tiến triển đúng.
    - `14B`: `10` Dungeon GĐ 3 (`30001..8020001`), **`15` trận thường & Boss**, `fails=[]`.
    - `14C`: `0` `SpotKind` thiếu toàn bộ `SpawnList` mặt đất, **`17` Gimmick** + `Egg/Grape` rớt đúng pool (`fails=[]`).
    - `14D`: `3111=[10330003]`, `1003112` rare, `badZones=[]`, `descMiss=[]`, `catchAll=0`.
- **Tầng 2 Live MuMu 12 (bản sao DB cô lập `runD_p3_battle.db` Ch.52 / Lv99 / bỏ qua `出席簿 2026-12-23`):**
  - **`Mirror 107` (`鏡界カヌス`):** `FieldEnter2 Area=107`, **`p3b_01_mirror107_snow_enemies.png`** xác nhận **`Lv72 鏡の影ぷに` (`にがて [光]`)** thay vì `鏡ぷに`, `SpotPick PP=101005 -> [10040004 寒冷カカオ×2]` (lượt trước rớt `10050001 ヤギミルク`).
  - **`Area 7` (`カヌス` NORMAL):** `FieldEnter2 Area=7`, **`SpotPick PP=101002 -> [10040004 寒冷カカオ×2]`**, **`PP=101003 -> [10020005 溶けない氷×2]`**, **`BattleStart BT=102002 -> wave=2 [1:1505 スノートロイト(Lv52/DR1), 2:1902 冬灯ランタン(Lv52/DR3)]`** (`p3b_08_area7_battle.png` — zero pink shaders), **`BattleFinish -> EXP=34, AET=1060, DR=2 [10190002 新鮮な肉, 10940001 浮かぶランタン]`**.
  - **Nhận xét trung thực:** `logcat.txt` chỉ có `1` NRE vô hại đã biết (`#34 Game_Chara_BA_Base+<AnimLoad>`), `0 [CATCH-ALL]`, `0 HTTP 5xx`, `0 Server Ex`, `Frida Patch OK=True`. `Mirror 102` chưa tap trúng `エリアリスト` trong lượt tự động (đã pass đủ `14A/14C` ở Tầng 1). **Phát hiện lỗi UI mới khi soi `p3b_07_area7_normal.png`:** `07_field_title.dat` (clone từ `01_field_title.dat` trong `build_tutorial_bundles.py`) vẫn còn chữ **`オルビュース / 白き芽吹きの地`** thay vì `カヌス` — chưa sửa vì ngoài phạm vi kế hoạch đã chốt.
- **Toàn vẹn `ao_private.db`:** **`SHA-256 = B08A858632F7A2561CA55087E9A74BDDB3929698AF60134240B43B55F70C8AFF`** (`450,560` B) nguyên vẹn.

---

## 30. Vá UI Splash `03_field_title.dat`, `06_field_title.dat`, `07_field_title.dat` Chuẩn OG JP (`2026-12-23`)

### 1. Nguyên Nhân Gốc Đã Xác Minh
- Trong [build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py), `build_field_title_bundles` trước đây clone `JP 01_field_title.dat` rồi chỉ thay `Texture2D`, giữ nguyên nhãn `UILabel` (`オルビュース / 白き芽吹きの地`) và `UIAtlas.mSprites`/`UISprite` của Area `01` (gây cắt hình & lộ map nền).
- Đối chiếu `version_list_base.json` (`11` entries): `01/02/05/10` là bản gốc JP `PC Caches` (không đụng); `04/08/09` vùng debug/chưa phát hành (skip); `00` là Academy splash (giữ nguyên `100%`).
- **`03_field_title.dat` trong EN OBB** có texture trùng khớp pixel (`mean_abs_diff = 0.00`), cùng shader/Font PathID với JP, chỉ thay font `FOT-CHIAROSTD-B` sang `Gentium Basic` (`276 KB`) và gộp text EN vào `Txt_01_Lab` / `Field_Title02_Txt_Lab` (ẩn `Txt_05` vốn vẫn chứa `'ア'`).
- **`06_field_title.dat` & `07_field_title.dat` trong EN OBB** là placeholder cũ; art thật nằm trong `atelier_online_data_unpack/public/img/field_title/Texture2D/{06,07}_Field_Title.png`. Đáng chú ý, `AnimationClip` `01_Field_Title` chứa float curve `06_Field_Tex/Field_Tex_01 [m_IsActive] = 0.0` ẩn bầu trời trăng của Area `06` nếu không gỡ.

### 2. Thay Đổi Đã Áp Dụng
- [build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py):
  - Thêm `_load_field_title_names` (đọc `areaInfo.json` + `fieldName.json`), `_extract_jp_font_patch`, `_patch_en_03_field_title_to_jp` (`03 -> アーテリア / 黒き鉱脈`, giữ nguyên `m_Texture`/`m_DefaultMaterial` của `Font`), `_compose_area_field_title_atlas` & `_configure_custom_area_field_title_scene` (`06 -> フラーレス / 金の木漏れ日`, `07 -> カヌス / 灰の絶佳`, giữ nguyên `Base` thanh nền mờ & gạch dưới xanh, solid black fade sprite `Test`).
  - Gỡ curve `06_Field_Tex/Field_Tex_01 [m_IsActive]` trên `06_field_title`; sau khi kiểm tra trực quan lượt 1, hoán đổi `Field_Tex_03` (`x=+450`) & `Field_Tex_04` (`x=-490`) trên `06_field_title` để giấu kín `2` mép cắt thẳng ra ngoài viền màn hình.
  - Không thay đổi `_compose_academy_field_title_atlas` / `_configure_academy_field_title_scene` (`00_field_title`).
- [verify_bundle.py](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-bundle-builder/scripts/verify_bundle.py): Bổ sung kiểm tra hồi quy cho `03/06/07_Field_Title` (`m_Container`, font `FOT-Chiaro Std >1MB`, đúng chuỗi JP theo thứ tự `Txt_0X`, `0` rò rỉ `オルビュース`/EN, `0` curve ẩn `06_Field_Tex/Field_Tex_01`).
- [ao_e2e.py](file:///e:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py): Mở rộng `--reset-area-title` nhận danh sách cách nhau dấu phẩy (vd `3,6,7`).

### 3. Kết Quả Kiểm Chứng 2 Tầng & Toàn Vẹn Save
- **Tầng 1:**
  - `python scripts\build_tutorial_bundles.py --only field_title`: `Built 4 FieldTitle prefab bundles.` (`3.74s`).
  - `verify_bundle.py --manifest --check-known`: **`PASS` (`entries=8214, missing=0, bad_size=0, bad_hash=0`)**, toàn bộ assertion `00/03/06/07_Field_Title` đều xanh.
  - `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
  - `AOPrivateServer.SmokeTest`: **`Summary: PASS=170, FAIL=0 (43.69s)`**, `CatchAllCount=0`.
- **Tầng 2 Live MuMu 12 (`runD_p3_battle.db` cô lập, `AUDIT rc=0` cả 3 lượt):**
  - `ft_03_arteria_b.png`: Thị trấn mỏ + **`アーテリア`** / **`黒き鉱脈`** sắc nét chuẩn OG (`0` lộ map, `0` chữ EN).
  - `ft_06_flares_b.png`: Bầu trời trăng + thung lũng tre + khung tre 2 bên không lộ mép cắt + **`フラーレス`** / **`金の木漏れ日`** sắc nét.
  - `ft_07_canus_b.png`: Trời xanh + núi tuyết + rừng thông + **`カヌス`** / **`灰の絶佳`** sắc nét (`0` chữ `オルビュース`).
- **Toàn vẹn `ao_private.db`:** **`SHA-256 = B08A858632F7A2561CA55087E9A74BDDB3929698AF60134240B43B55F70C8AFF`** (`450,560` B) nguyên vẹn.

---

## 31. Hoàn Tất & Nghiệm Thu Giai Đoạn 4 (`1A/2A/3A/4A/5A/6A` — Event Scheduler, Banners, `EV=14`/`Dungeon 10002`, `Area 90` Advent & Ranking Offline) (`2026-12-24`)

### 1. Tổng Hợp Triển Khai (`4A → 4B → 4C → 4D`)
- **Stage 4A — Event Scheduler, Banners, `EV=14` & `Dungeon 10002`:**
  - `config/table/EventSchedule.csv` (`89` ID sự kiện OG kèm `StartJst`/`EndJst`, `14` mặc định bật, `7` rerun tắt), `src/AOPrivateServer/Game/PlayerStateService.Event.cs`, `GET /banners/{fileName}` (`90` JP `512×128` PNG qua `scripts/generate_event_banners.py` + `FOT-CHIAROSTD-B.otf`), GMTool `GET /admin/events`, `POST /admin/events/{toggle,advent,reset-overrides}`.
  - Mở `Dungeon 10002` (`花の妖精郷 1..5F` gate `800014006` + `800014000` floor gate, tất cả 5 tầng prefab EN OBB đã có sẵn spawner `800014008..020`), `CompanionJoin.csv` (`3012/3013`), `GatherDropPool.csv` (`+9` dòng `10002`), `EnemyDropPool.csv` (`+21` dòng rare `EV=14`), `ADV/ev_055_007_020..ev_055_011_020` (`+13` bundle), Shop tabs `6` & `8` (`RequiredEventID`).
- **Stage 4B — `Area 90` Advent (`EV=1001..1019`) & `6` API `home/ranking/*`:**
  - `config/table/AdventSeason.csv` (`19` mùa, mặc định `1001`/`FACTOR=30001`, giữ đúng `bonusCharas` từ `adventbattle.json`), `config/table/RankingReward.csv` (`17` dòng `[Server-Only]`: `6` Score, `4` Rank, `7` NPC rival), `AreaUnlockRule.csv` (bật `Area 90` sau `100001001`).
  - `src/AOPrivateServer/Protocol/RankingModels.cs`, `Game/PlayerStateService.Ranking.cs`, `Endpoints/RankingEndpoints.cs` (`6` route `/home/ranking/*` + alias `/ranking/*`, giữ ẩn `Ranking_Btn` chuẩn APK gốc `2A`), `HomeEnter.MMRI`, `BattleFinish.MRS`, tự gửi mốc `降臨メダル (9000)` vào Hộp Quà (`no-dup`), Shop tabs `11/12` (`+19` dòng).
  - `PlayerStateService.Field.cs`: lọc bỏ spawn debug trên `Area 90` và ép `WEA_*=1` trên `810010001..005` (ghi đè mask `00000` trong `SpawnList_90_001.txt`).
- **Stage 4C — Treasure Events, Event Bosses, Shop Tab 10 & SmokeTest `15C–15F`:**
  - `TreasureHuntCatalog.csv` (`EventID` col, bật `1001..1010` `EV=68`, thêm `1011..1020` `EV=48/57/61/64/52`), `QuestEnemySpawn.csv` (`+219` dòng boss event -> `305` event boss rows `600M..850M`), `GatherDropPool.csv` (`+2` `10100003`), `EnemyDropPool.csv` (`+24` rare), `ShopCatalog.csv` Tab `10` (`+45` dòng vé/nguyên liệu chống softlock; audit Python `miss_raw=[], miss_wth=[]`).
  - Cập nhật `EnumReference.csv`, `config/README.md`, và sửa `2` assertion `TreasureHunt` cũ trong `SmokeTest` (`3A`, `5C`) + thêm Suites `15A–15F`.

### 2. Lỗi Thực Tế Phát Hiện Qua Live MuMu 12 & Cách Xử Lý
- **P0 Softlock cổng `Dungeonenter_10002` biến mất trên gốc cây `ルフナ前` `(396, 3, 122)` (`p4_r3c_01_d10002_portal.png`):**
  - *Nguyên nhân gốc:* `build_spawnlist_01_001` từ GĐ 1 trong [build_tutorial_bundles.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py#L1881) ghi đè `spawnlist_01_001.dat` gốc JP (`PC Caches`) và xóa 3 dòng `10012..10014` (`Dungeonenter_10002` + 2 FX vòng tiên), trong khi cả 3 bundle prefab và `spawnlist_01_001.dat` gốc đều đã có sẵn trong `PC Caches`.
  - *Khắc phục:* Sửa `build_spawnlist_01_001` gỡ override khỏi `custom_manifest.json` và xóa file shadow trong `CustomBundles/` (giữ nguyên `AoFileCrypto.cs` không đụng whitelist).
- **Xác minh `1,242,518` trên `p4_r2b_03_area90_finish.png`:**
  - *Bản chất:* Khi toàn diệt (`SCR=[30001, 0]`, `KD=0`), server trả đúng `MRS=[0, 0, 1.0, 1.0, 1.0]`; chuỗi `1,242,518` là `mText` placeholder có sẵn trong prefab OG `Battle_Result_Special.prefab` (2 dòng `21482`, `21646`), không phải lỗi server.
- **Lưu ý nhỏ trong quá trình test tự động:** Đồng hồ vừa qua `00:00 JST` (`2026-12-24`) làm lộ kiểm thử thực tế rollover `水曜 -> 木曜の課題` + popup Daily Mission; đã chỉnh thứ tự đóng popup trên bản sao clone và pass sạch.

### 3. Kết Quả Kiểm Chứng 2 Tầng & Toàn Vẹn Save
- **Tầng 1:**
  - `python scripts\build_tutorial_bundles.py --only spawn01` + `verify_bundle.py --manifest --check-known`: **`PASS` (`entries=8226, missing=0, bad_size=0, bad_hash=0`)**.
  - `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
  - `AOPrivateServer.SmokeTest`: **`Summary: PASS=179, FAIL=0 (46.89s)`**, `CatchAllCount=0` (`Suites 1–15F` xanh 100%, `tabs=[1..12]`, `evSpawns=305`, `LoadedTableCount=47`).
- **Tầng 2 Live MuMu 12 (trên bản sao cô lập `scratch/cypha_p4_run*.db`, tự khôi phục sau mỗi run):**
  - **Run 1 (`AUDIT rc=0`):** Carousel 6 banner tải thành công `GET /banners/banner_ev_{14,29,1001,55,41,68}.png` (`HTTP 200`), widget `MiniRanking` (`降臨バトル Vol.1 | 0`), nút `注目! イベント`, bảng `6章 未開放` (không lộ Ch.7+), World Map banner đỏ phát sáng (`cat=4`), Shop `CTG=12` tab `注目イベント！`.
  - **Run 1b (`AUDIT rc=0`):** `Shop Tab 10` (`本日あと5回購入可`, `60 Cole`), `トレジャー` badge `EVENT` (`【秘湯調査】 0:10/1:00`), bấm banner World Map mở đúng `「訓練場」に移動しますか？`, GMTool `/admin/events/{toggle,advent,reset-overrides}` hoạt động chuẩn.
  - **Run 2 & 2b (`0` lỗi mới; chỉ NRE `#34` vô hại khi vào trận):** `注目イベント！` sắc nét (`p4_r2_01_event_list.png`), **`Area 90 訓練場`** (`maparea_90_001.dat` + `battlearea_0900001.dat`, `ENS=3, NPC=2`, không treo dù thiếu `90_field_title.dat`), đánh Boss **`降臨Lv15` Wind Dragon** (`BT=810010001`, `AET=160, DR=1`).
  - **Run 3 & 3b (`0` lỗi mới; chỉ NRE `#34`):** `調合` (`錬金 Lv10`, `アイテム 3`, `装備 13`, `料理`), `コンテナ` (`近衛の剣 ★4`, `アカデミーの衛士服 ★3`), `ルフナ前` (`API.LIST=280`, `+7` quest sau `800014001..006`), trận `BT=12010` + `ミミ Lv4->5`.
  - **Run 3c (`AUDIT rc=0`, `Logcat lines=0`, sau khi gỡ override `spawn01`):** Bước lên gốc cây `(396, 3, 122)` mở đúng dialog **`花の妖精郷に入りますか？` (`1F`)**, tải `dungen_00010002_00000001.dat` + `battlearea_dun0010002.dat` từ EN OBB, render sắc nét **`花の妖精郷 1F`** (`p4_r3c_03_d10002_1f.png`, zero pink/black screen).
- **Toàn vẹn `ao_private.db`:** Xác nhận **`SHA-256 = B08A858632F7A2561CA55087E9A74BDDB3929698AF60134240B43B55F70C8AFF`** (`450,560` B) nguyên vẹn trước và sau toàn bộ QA.
- **Git:** Chưa `git commit` / `git push` (để local trên nhánh `Develop`).


---

## 32. Tắt Mặc Định `降臨バトル` (`Area 90` / `MMRI`) & Thu Gọn Event Chỉ Giữ `EV=14` (`2026-12-23`)

### 1. Thay Đổi Cấu Hình CSV (UTF-8 BOM + CRLF, giữ nguyên `ShopCatalog.csv` 12/12 tab)
- [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv): `EnableMiniRanking = 0` (giữ `EnableHomeEventBanners = 1` cho `EV=14`).
- [AreaUnlockRule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/AreaUnlockRule.csv): dòng `90` (`降臨バトル`) đổi `Enabled = 0`, `LockedMessage = 降臨バトルは現在開催されていません。`.
- [AdventSeason.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/AdventSeason.csv): dòng `1001` đổi `Active = 0` (`1001..1019` đều `0`).
- [EventSchedule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EventSchedule.csv): tắt `12` dòng (`7` Permanent: `1, 2, 18, 20, 25, 42, 2001`; `4` Featured: `29, 41, 55, 68`; `1` Advent: `1001`). Chỉ giữ `EV=14` (`花の妖精姉妹との邂逅`, `Enabled=1`, `ShowHomeBanner=1`) và `EV=28` (`鏡界戦線`, khóa Ch.31+, không hiện trong `EventList`).

### 2. Hardening Mã Nguồn C# & Cập Nhật `SmokeTest`
- [PlayerStateService.Event.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Event.cs): gỡ fallback cứng `: 1001` trong `GetActiveAdventEventId()`, honor `IsEventActiveNow`; `SetActiveAdventSeason(0)` tắt toàn bộ Advent mùa (runtime hoặc persist CSV); `SetEventEnabled` reset `_runtimeActiveAdventEventId = 0` khi tắt mùa đang chọn.
- [AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AuthAndHomeEndpoints.cs): `POST /admin/events/advent` chấp nhận `eventId >= 0`.
- [PlayerStateService.Ranking.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Ranking.cs): thêm `TryGetActiveAdventSeasonRow()`; `BuildMiniRankingInfo` trả `null` & `BuildRankingSummary` trả `[]` khi không có mùa bật.
- [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs): `BuildFieldData` (`key == 90`) trả 0 boss khi không có mùa bật; `SyncUnlockedAreasLocked` tự xóa các `Area` có `Enabled=0` (trừ `1`/`99`) khỏi save cũ.
- [Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs): cập nhật `5C` (`9` tuyến Treasure mặc định), `15A-2` (chỉ còn `EV=14` + `800014001`), thêm `15A-2b` (kiểm thử auto-prune `Area 90` + event quest cũ), tách `15B-1` (default-off trên config gốc) & `15B-2` (full Advent/Ranking regression trên bản sao config tạm + `eventId=0`), cập nhật `15C` (`9 -> 19 -> 9`).

### 3. Kết Quả Kiểm Chứng 2 Tầng
- **Tầng 1:** `dotnet build src\AOPrivateServer\AOPrivateServer.csproj --no-restore` & `SmokeTest.csproj` (`0 Warning(s), 0 Error(s)`; `AOPrivateServer.Launcher (3856)` đang mở nên chưa rebuild `Launcher.exe`). `SmokeTest`: **`Summary: PASS=181, FAIL=0 (44.66s)`**, `CatchAll=0`.
- **Tầng 2 Live MuMu 12 (bản sao `cypha_toggle_verify.db`, tự khôi phục sau mỗi lượt):**
  - Save clone tự dọn `areas=[99, 1, 10, 90] -> [99, 1, 10]` và `event_quests: 101 -> [(800014001, 2)]`.
  - Xác nhận trực quan: `toggle_01_home.png` (ẩn sạch `降臨バトル Vol.1`, 1 chấm `EV=14`), `toggle_02a_banner_event_list.png` (`cat=3 count=1`), `toggle_03_worldmap.png` (`cat=4 count=0`, không còn banner đỏ), `toggle_04b_treasure_routes.png` (`9` tuyến thường trực, không có `【秘湯調査】`), `toggle_05_shop.png` (`CTG=12`, giữ nguyên tab `11/12`).
  - `toggle_02b_special_tab.png`: không còn bất kỳ quest `GROUP=4` của 12 event đã tắt; chỉ còn `GROUP=6, EVENT=0` (`みんなで討伐 Lv5`, `【初級/中級/上級】メイスの強化`...) là các Special Quest gốc không thuộc `EventSchedule.csv`.
  - Cả 2 run: `AUDIT rc=0`, `Logcat lines=0`, `[CATCH-ALL]=0`, `HTTP 5xx=0`, `Unity/Fatal Err=0`, `Frida Patch OK=True`.
- **Toàn vẹn `ao_private.db`:** **`SHA-256 = F8D68F389E3C6A28ABF332E4DBCB79E49A7BE88058DE2A716FC02FBD28D80A4E`** khớp nguyên vẹn trước và sau test.
- **Git:** Chưa `git commit` / `git push` (chờ user yêu cầu).


---

## 33. Hoàn Tất Giai Đoạn 5 — Đặc Tả Giao Thức Online & Blueprint Multiplayer cho `Project AO` (`1A + 2A/2C + 3B`, `2026-12-23`)

### 1. Phạm Vi & Tài Liệu Đã Xuất Bản (0 Code Sửa Vào `AOPrivateServer` Offline)
- [online_protocol_reference.md](file:///e:/PostGitHub/AOPrivateServer/docs/online_protocol_reference.md) (`776` dòng, `48,540` B, SHA-256 `1C38E6B4F8A1...`):
  - **Phần 1:** Kiến trúc 2 kênh OG (`HTTP REST Control Plane` + `Realtime Sync Plane`) + `6` Mermaid `sequenceDiagram` (Field Join, Co-op ATB Battle Join/Interrupt, Dungeon Sync, `ExqRoom`, Co-op Alchemy, Heartbeat/Host Migration).
  - **Phần 2:** Đặc tả `25` leaf + `1` alias (`26`) HTTP Online Endpoints (`explore/room/*`, `Join`, `friend`, `ranking/friend/Show`, `chat`, `takeover`, `title/user/*`), `25` DTO `[Key(0..N)]` khớp `exportAOJP.c`, checklist chống NRE.
  - **Phần 3:** Tóm tắt `PhotonServerSettings.asset` (`HostType=1`, `PreferredRegion=3`, `ServerPort=5055`, `ChatAppID=""`, `VoiceAppID=""`) & liên kết chéo sang `./online_rpc_catalog.md`.
  - **Phần 4–5:** State Machine `5` chế độ multiplayer (`eExqPunStep 0..15`, `EExqRoomMode`, `EExqReadySTT`, `EPrivateRoom`, `ERoomFriendOnly`), Friend (`stateDiagram-v2`, `50/50/30`), Chat (`eChatTab`/`eChatType`/`eSystemChat`), Takeover & chiến lược bỏ NHN HSP.
  - **Phần 6:** MasterData (`roomPlan.json 7`, `roomMemberNum.json 3`, `chat.json 76`, `areaInfo.eMultiKind 16`, `24` `bOnlyOnline=1` EnemyDFs) + khảo sát repo `E:\PostGitHub\AO` (`Unity 6000.6.7f1`, `Photon3Unity3D.dll` EOL, chỉ `4` file gameplay gọi `PhotonManager`/`PhotonView_MultiPlay`).
  - **Phần 7 (`2C + 2A`):** Bảng so sánh `2A` (`.NET 9` WebSocket + MessagePack) vs `2B` (Photon) vs LiteNetLib; kiến trúc `AO.OnlineServer` + `IMultiPlayTransport` + `MultiPlayTransformInterpolator`; thiết kế `[Server-Only]` (Matchmaking, khóa nguyên tử chống gian lận, Host Migration, Moderation, Argon2id/JWT/Takeover); DDL SQLite/PostgreSQL; **Host Guide máy vật lý Windows 10** (`cloudflared` + heartbeat `20s`, Caddy/DDNS, LAN/Tailscale, Windows Service, backup WAL); lộ trình `O1–O4`.
- [online_rpc_catalog.md](file:///e:/PostGitHub/AOPrivateServer/docs/online_rpc_catalog.md) (`999` dòng, `59,785` B, SHA-256 `FA76D746899C...`): `18/18` `EPhotonHashKey`, `131/131` `RpcList` (`0..130`), `79/79` `PhotonView_MultiPlay.Send_*`, `66/66` `Rpc*` `[Key(0..N)]`, `22/22` `MultiPlay_*`.
- **Đồng bộ `3B`:** Đã sao chép nguyên bản sang `E:\PostGitHub\AO\docs\online_protocol_reference.md` và `E:\PostGitHub\AO\docs\online_rpc_catalog.md` (liên kết tương đối tự khép kín).

### 2. Kiểm Toán Kỹ Thuật (`verify_online_doc.py`)
- **`11/11` kiểm tra tài liệu & mirror PASS:** `26/26` HTTP routes, `25/25` HTTP DTO key counts, `131/131` `RpcList`, `66/66` `Rpc*` exact vs `exportAOJP.c`, `22/22` `MultiPlay_*`, `18/18` `EPhotonHashKey`, `79/79` `Send_*`, MasterData đầy đủ, `9/9` Mermaid blocks sạch cú pháp, SHA-256 khớp tuyệt đối giữa 2 repo, relative cross-links hợp lệ.
- **Lưu ý phát hiện & xử lý trong lúc trích xuất:** `dump.cs` (ARM64, header `0x10`, pointer `8B`) khác offset với `exportAOJP.c` (ARMv7, header `0x08`, pointer `4B`); đã đối chiếu trực tiếp `[KeyAttribute]` theo thứ tự kế thừa cha → con với `WriteFixedArrayHeaderUnsafe` trong `exportAOJP.c` đạt `66/66` chính xác `0` sai lệch.
- **Không sửa code Offline:** `git status -s` chỉ thêm `2` file `.md` mới (`docs/online_protocol_reference.md`, `docs/online_rpc_catalog.md`) trên nền các thay đổi default-off chưa commit của lượt trước. `ao_private.db` thay đổi lúc `22:58:18` (trước khi user gọi `/plan GĐ 5`), GĐ 5 không mở ghi DB.
- **Git:** Chưa `git commit` / `git push` (chờ user yêu cầu).

---

## 34. Đóng Gói Phát Hành Đa Giả Lập (`C1/P1/T1/S1/V1`) & Đa Tài Khoản / Save Di Động JSON (`2026-12-24`)

### 1. Sản Phẩm Đầu Ra (`dist/`, gitignored)
- `dist/AOPrivateServer_Win64_v1.0.zip`: **`191.64 MB`** (`756` files, Self-Contained `.NET 9` Server + WinForms Launcher + Google `adb.exe` + `config/` + Patched APK + `README_HUONG_DAN.txt`; `Cleanliness PASS`: `0` `appsettings.Local.json`, `0` `*.db`, `0` `compiled/`, `0` đường dẫn ổ đĩa dev).
- `dist/AO_BundlePack.zip.001` (`1,900.00 MB`) + `dist/AO_BundlePack.zip.002` (`900.20 MB`): **`19,310` files** đã khử trùng (`custom=8,228`, `cache=3,929`, `enObb=7,042` qua whitelist v2, `master=38`, `spawn=73`, `0` EN blacklist leak).
- `dist/AOPrivateServer_Release/client/AO_JP_v3.15.3_Offline.apk`: **`95,314,237` B** (`SHA-256 = 080DFAEF0CD4209B9A660471CD33A60E2D8FFA2FF357CC496978C07B8ADB9F40`), `zipalign -p 4`, ký & verify đủ `v1 + v2 + v3` (Android 6.0–15).

### 2. Kiến Trúc & Thay Đổi Mã Nguồn
- **Server (`src/AOPrivateServer/`):** `appsettings.json` (+`EnObbAssetsPath`/`BannerDir`), `AOPrivateServer.csproj` (`Content Remove`/`None Remove` khi `PublishReleasePackage=true`), `AoPathResolver.IsDevRepo`, `AoServerApp.cs` (DB Release tại `<ReleaseRoot>/data/ao_private.db`), `AccountSaveModels.cs` (`AOPrivateServer.AccountSave` v1 + Canonical SHA-256), `PlayerDatabase.cs` (`label`, `updated_at DEFAULT ''`, `server_meta.active_player_id`, multi-account CRUD, Export/Import), `AdminAccountEndpoints.cs` (`/admin/accounts/*`), `AoEndpointContext.cs` & `AuthAndHomeEndpoints.cs` (active-account routing, giữ nguyên multi-GUID khi `active_player_id == 0`), `PlayerStateService.EvictPlayerState`.
- **APK Patch Pipeline (`scripts/`):** `setup_release_tools.py`, `apk_patch_src/AoUrlRewriter.java` (origin `127.0.0.1:18180` / LAN `ao_server_url.txt`, cờ `.reset_prefs` xóa PlayerPrefs không cần Root và giữ `Caches/`), `build_patched_apk.py` (3 Smali hooks `UnityWebRequest.<init>` `p3+p5`, `CWebViewPlugin.LoadURL` `p1`, `UnityPlayerActivity.onCreate`; `13` ARM64 + `11` ARMv7 `libil2cpp.so` binary patches cho Boehm GC + `Academy_Manager.OnTalkStart`).
- **Launcher (`src/AOPrivateServer.Launcher/`):** `LauncherSettings.cs` (dual Release/Dev Mode), `UniversalEmulatorService.cs` (auto-discovery đa giả lập MuMu/LDPlayer/BlueStacks/Nox/MEmu/WSA/AVD/USB qua TCP probe, `install -r`, `adb reverse`, LAN URL, `.reset_prefs`), `BundlePackService.cs` (đọc thẳng split `.zip.001/.002` qua `ConcatenatedFileStream`, Zip-Slip guard, resume), `DatabaseManagerService.cs` (multi-account + Export/Import `.ao-save.json` & `.db`), `AccountOnboardingDialog.cs` (bắt buộc tạo mới hoặc import khi DB trống), `MainForm.cs` (ẩn nút Dev trong Release Mode, giữ tùy chọn Legacy Frida trong Dev Mode).
- **Packager:** `scripts/build_release.py` (1 lệnh xuất toàn bộ + audit cleanliness).

### 3. Lỗi Thực Tế Đã Phát Hiện & Khắc Phục
1. **`SQLite Error 1: Cannot add a column with non-constant default`** (Suite 13): `ALTER TABLE players ADD COLUMN updated_at DEFAULT CURRENT_TIMESTAMP` lỗi trên DB cũ → đổi sang `DEFAULT ''` ở cả `PlayerDatabase.cs` và `DatabaseManagerService.cs`.
2. **`appsettings.Local.json` lọt vào `publish` qua `<Content>` ngầm** (audit cleanliness): Thêm `<Content Remove="appsettings.Local.json;appsettings.Development.json" />` & `<None Remove="..." />` khi `PublishReleasePackage=true`.
3. **Pretty-Print JSON lệch SHA-256 khi import** (V1 live test): `WriteIndented = true` thay đổi khoảng trắng/xuống dòng của `JsonElement.GetRawText()` → thêm `CanonicalizeState()` (sắp xếp key, `Indented=false`, `UnsafeRelaxedJsonEscaping`) đồng bộ ở `AccountSaveModels.cs` & `DatabaseManagerService.cs` và thêm assertion Pretty-JSON round-trip vào `SmokeTest 16C`.

### 4. Kiểm Chứng 2 Tầng
- **Tầng 1:** `dotnet build AOPrivateServer.sln --no-restore` (`0 Warning(s), 0 Error(s)`); `SmokeTest PASS=185, FAIL=0 (75.34s)` (gồm `Suite 16A–16D`). Test `BundlePackService` thực tế giải nén `AO_BundlePack.zip.001/.002` vào sandbox độc lập `E:\ao_rel_verify\AOPrivateServer_Release` (`19,311` entries, `2,797.0 MB`, `IsReady=True`); server `/health` trả `manifestEntryCount=19,205`, `custom=8,226`, `cache=3,929`, `enObb=7,084`, `configTables=47`, `catchAll=0`.
- **Tầng 2 Live V1 (MuMu VM #2 sạch, `root_permission=false`, 0 Frida, 0 Python):**
  - Cài `AO_JP_v3.15.3_Offline.apk` bằng Google `adb.exe` đóng gói kèm (`Success`), `reverse tcp:18180 -> tcp:18181`.
  - Account #1 (`TestAcc1` / `チョコ`): `AO-PATCH` redirect OK → Tạo nhân vật 3D → Opening Cutscene (`HITS=72, MISS=0, CATCH=0`, `74` files vào device `Caches/`).
  - Account #2 (import pretty-printed `cypha_v2.ao-save.json` → `サイファ Lv.15 Ch.5`, từ chối file giả SHA-256 `HTTP 400`): `.reset_prefs` xóa PlayerPrefs không cần Root, giữ nguyên `Caches` (`74/74`), vào thẳng Học viện `サイファ` (`rel_02_acc2_cypha_academy.png`, `0` crash, `0` miss, `0` catch-all).
  - Switch-back Account #1 (`チョコ`): vào đúng Opening Narration của `チョコ` (`rel_04_switch_back_acc1.png`, `SERVER_P2 HITS=51, MISS=0, CATCH=0, EXC=0`).
  - Đã xóa sạch sandbox & MuMu VM #2 tạm; VM #0, VM #1 & dev `ao_private.db` giữ nguyên 100%.
- **Git:** Chưa `git commit` / `git push` (chờ user yêu cầu).


---

## 35. Hoàn Tất & Nghiệm Thu 2 Tầng — Hệ Thống Đa Ngôn Ngữ JP/EN/VI (`L2/C2/H2/P1-A`) & Rebrand `AOOfflineServer` (`2026-12-25`)

### 1. Phạm Vi & 5 Quyết Định Đã Chốt (+ Polish / Rebrand Trước Đó)
- **`L2` (Launcher & CSV 4 cột):** [localization/Localization.csv](file:///e:/PostGitHub/AOPrivateServer/localization/Localization.csv) (`UTF-8 with BOM`, RFC-4180, `\n` escaped thành 2 ký tự literal `\n`) với 4 cột `IDText,JP,EN,VI`. Launcher hỗ trợ `4` chế độ (`vi-jp` mặc định, `vi-en`, `en`, `jp`); Game Client chỉ chạy `jp` hoặc `en` vì font `FOT-CHIAROSTD-B.otf` chỉ có `19/74` dấu tiếng Việt.
- **`C2` (Dual APK):** Build cả `AO_JP_v3.15.3_Offline.apk` lẫn `AO_EN_v3.15.3_Offline.apk` ký **cùng keystore** `tools/release_tools/ao_private.keystore` để `adb install -r` chuyển đổi tại chỗ không mất save/cache.
- **`H2` (Tách thư mục `localization/` trong Release):** Ship `Localization.csv`, `README.md`, và `compiled/loc_table.bin` tại `dist/AOOfflineServer_Release/localization/` (không đặt chung `config/table/` hay thư mục gốc). Gốc Release chỉ giữ `['AOOfflineServer.Launcher.exe', 'README_HUONG_DAN.txt']`.
- **Dịch 100% EN:** Kết hợp nguồn Boltrend EN chính thức (`unpack/en` + `EN OBB`) và workflow dịch tự động toàn bộ `19,363` chuỗi JP còn thiếu (Season 2 Ch.33–52, late events, MasterData, ADV, APK) đạt `empty_EN=0`, `final_missing_or_cjk=0`.
- **`P1-A` (Bundle EN trong BundlePack):** Nhét `localization/compiled/bundles/en/` và `localization/compiled/banners/en/` trực tiếp vào `dist/AO_BundlePack.zip.001/.002`.
- **Polish/Rebrand `AOOfflineServer` (cùng working tree chưa commit):** Đổi tên binary & chuỗi hiển thị nhạy cảm `AOPrivateServer` → `AOOfflineServer`, Single-Instance Mutex cho Launcher, chặn mở chồng giả lập, gắn icon tùy chỉnh `AO_Game_Icon_2.png`, single-file publish Launcher, và sửa lỗi DPI onboarding.

### 2. Danh Mục File Mới Tạo & Chỉnh Sửa
- **Localization Pipeline (`localization/` & `scripts/`):**
  - Mới: [localization/Localization.csv](file:///e:/PostGitHub/AOPrivateServer/localization/Localization.csv) (`86,271` dòng), [localization/README.md](file:///e:/PostGitHub/AOPrivateServer/localization/README.md), [build_localization.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_localization.py) (`--extract`, `--merge-translations`, `--compile`, `--verify`), [localization_seed_lnc_srv.py](file:///e:/PostGitHub/AOPrivateServer/scripts/localization_seed_lnc_srv.py).
  - Sinh cục bộ (gitignored): `localization/compiled/loc_table.bin` (`30,176 B`, `898` runtime keys), `localization/compiled/bundles/en/` (`1,536` EN bundles), `localization/compiled/banners/en/` (`90` EN PNGs).
- **Dual-APK & Release Packager (`scripts/`):**
  - Sửa: [build_patched_apk.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_patched_apk.py) (`--lang jp|en`, `--loc-csv`, relocate `global-metadata.dat` `stringLiteralData` xuống EOF căn chỉnh 4-byte, patch `UILabel`/`DataUnit` trên `assets/bin/Data/*` kể cả file split `1,048,576 B`), [build_release.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_release.py) (`H2` copy, `P1-A` EN bundles+banners vào `AO_BundlePack.zip`, build Dual APK, audit cleanliness), [AoUrlRewriter.java](file:///e:/PostGitHub/AOPrivateServer/scripts/apk_patch_src/AoUrlRewriter.java), [setup_release_tools.py](file:///e:/PostGitHub/AOPrivateServer/scripts/setup_release_tools.py), [ao_e2e.py](file:///e:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py).
- **Server `.NET 9` (`src/AOPrivateServer/`):**
  - Mới: [LocalizationStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/LocalizationStore.cs).
  - Sửa: [AOPrivateServer.csproj](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/AOPrivateServer.csproj), [appsettings.json](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/appsettings.json), [AoServerApp.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/AoServerApp.cs), [AoFileCrypto.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Assets/AoFileCrypto.cs) (Tier-0 EN overlay, `+100s` UTC `lastupdate`), [AoEndpointContext.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AoEndpointContext.cs), [AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AuthAndHomeEndpoints.cs) (`/health`, `/admin/reload-config`), `PlayerStateService.{cs,AlchemyAndShop,DailyMission,DungeonAndVillage,Economy,Enhance,Equipment,Event,Field,Grow,Quest,Ranking}.cs`, `AccountSaveModels.cs`, `PlayerDatabase.cs`.
- **WinForms Launcher (`src/AOPrivateServer.Launcher/`):**
  - Mới: [LauncherLocalizationService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/LauncherLocalizationService.cs), [AppIconHelper.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/AppIconHelper.cs), `Assets/`.
  - Sửa: [AOPrivateServer.Launcher.csproj](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/AOPrivateServer.Launcher.csproj), [Program.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Program.cs) (`--wait-restart`, Mutex), [LauncherSettings.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Models/LauncherSettings.cs), [BundlePackService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/BundlePackService.cs), [DatabaseManagerService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/DatabaseManagerService.cs), [UniversalEmulatorService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/UniversalEmulatorService.cs) (`ao_apk_lang.txt`), [AccountOnboardingDialog.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/AccountOnboardingDialog.cs), [MainForm.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/MainForm.cs) (header Language `ComboBox`, skip dialog khi trùng, auto-restart & auto-APK sync).
- **Kiểm thử (`tests/`):**
  - Sửa: [tests/AOPrivateServer.SmokeTest/Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs) (thêm **Suite 17: `17A`, `17B`, `17C`**).

### 3. Lỗi & Cạm Bẫy Kỹ Thuật Đã Gặp (Nguyên Nhân & Cách Xử Lý)
1. **3 lỗi compile ở Suite 17 (`SmokeTest`):** Khớp sai chữ ký API (`BuyShopComItem` trả tuple `(Err, Pop, Data, ...)`, không có `BuildHomeEnter` nên dùng `GetParty`, `RecipeListData.RCP.Count` thay vì `.LIST.Count`) → đã sửa, `dotnet build 0W/0E`.
2. **`SmokeTest 17B` fail (`PASS=187, FAIL=1`):** Kiểm tra nhầm file `ADV/mq_01_010.dat` không tồn tại (chương 1 bắt đầu từ `ADV/mq_01_020.dat`) → đổi sang `mq_01_020.dat`, pass `188/188`.
3. **Lệch múi giờ `+7h` trên `lastupdate` khi bump EN overlay:** Parse chuỗi ngày thiếu `DateTimeStyles.AdjustToUniversal` → bổ sung vào [AoFileCrypto.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Assets/AoFileCrypto.cs) để giữ nguyên UTC sạch (`12/23/2026 10:16:30 PM` → `10:18:10 PM`).
4. **Xung đột `edit_file` trùng `Target` trong `MainForm.cs`:** Edit 10 & 16 trùng Target do `edit_file` thay toàn bộ bản trùng → gỡ edit trùng, hoàn tất đủ `32` edit, `0` chuỗi UI chưa localize.
5. **LLM xuất double-escape `\\n`/`\\r` trong các chunk dịch (`chunk_022`, `036..056`):** Thêm bước chuẩn hóa trong `cmd_merge_translations` của [build_localization.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_localization.py) (`if "\\n" in en and "\\n" not in jp: en = en.replace("\\n", "\n")`, tương tự `\\r`).
6. **2 dòng EN rỗng ở `UI_FTITLE_*_FURI` & 5 lỗi lệch tag `[px]` trong `ADV`:** `UI_FTITLE_01_FURI` / `UI_FTITLE_10_FURI` là furigana tiếng Nhật chủ đích bỏ trống ở bản EN → miễn trừ `UI_FTITLE_*_FURI` trong `cmd_verify`; vá trực tiếp 5 dòng `C_adv_09269`, `09905`, `10540`, `10612`, `10682` trong `Localization.csv` → `[VERIFY PASS]`, `empty_EN=0`.

### 4. Kết Quả Kiểm Chứng Tầng 1, Gói Release Cuối & Kiểm Thử Tầng 2 (`2026-12-25`, Exit `0`)
- **`build_localization.py --compile --verify`:** **`[VERIFY PASS]`** (`86,318` rows, `unique_ids=86,318`, `empty_EN=0`, `loc_table.bin = 32,112 B` / `1,000` runtime keys, `1,536` EN bundles với `miss=0, bad_size=0, bad_hash=0`, `90` EN banner PNGs).
- **`verify_ftitles_en.py`:** **`8/8`** EN `FieldTitle` (`00, 01, 02, 03, 05, 06, 07, 10`) đều `allActive=True`, `locX=0.0`, `animWorldX` khớp tuyệt đối (`266.0` cho `00`, `299.0` cho `01/02/03/05/06/07`, `-226.0` cho `10`).
- **`verify_bundle.py --manifest --check-known`:** **PASS (`8,226` CustomBundles nguyên vẹn)**.
- **`dotnet build AOPrivateServer.sln --no-restore` & `SmokeTest`:** **`0 Warning(s), 0 Error(s)`**, **`Summary: PASS=188, FAIL=0`**, `CatchAllCount=0` (`17A`, `17B`, `17C` PASS gồm `favicon 204`, EN DailyMission, `GetGateInfo` & `GetGateInfoWithInventory` trả `"Entrance of Ruhuna"`).
- **Artifacts Release Cuối & SHA-256 (`task-28353`, `task-28361`, `[AUDIT] Cleanliness PASS`):**
  - `dist/AOOfflineServer_Release/client/AO_JP_v3.15.3_Offline.apk`: **`95,314,237 B`**, `SHA-256 = 998EC3E207B5DBAD66CF7F0388B831B88C72C067D2ED5024F4A09B19EF8C9EF0` (`v1+v2+v3` PASS).
  - `dist/AOOfflineServer_Release/client/AO_EN_v3.15.3_Offline.apk`: **`95,387,965 B`**, `SHA-256 = 5C83BB1E1174BA0D6B3B004261CC9BEB1973EEB8B57A522E2F531190BB075DDA` (`v1+v2+v3` PASS; cùng keystore với bản JP).
  - `dist/AOOfflineServer_Win64_v1.0.zip`: **`292,044,175 B`** (`278.52 MB`, `489` files), `SHA-256 = E16E0506ED239EE92C25A6375F7FAFF84B528CEB3388CE288428048D76128BB9`.
  - `dist/AO_BundlePack.zip.001`: **`1,992,294,400 B`** (`1,900.00 MB`), `SHA-256 = 313E9BC0225AA8E6A1A60802D6571DF69DA6CBCB7FBF8ED5992B43B708507810`.
  - `dist/AO_BundlePack.zip.002`: **`1,104,459,539 B`** (`1,053.29 MB`), `SHA-256 = 6E675AB4F768BC378A4F7AF4D8CF8DC0A0F0110413ABA858F411949D319CE4CB` (`20,937` files: `custom=8,228, cache=3,929, enObb=7,042, master=38, spawn=73, locEn=1,627`).
  - `localization/compiled/loc_table.bin`: **`32,112 B`** (`1,000` runtime keys), `SHA-256 = 841AEA0DB1FD340DB339FD9F470BB7D087DDA17BAB6EFECCD3D5B13B636B08DC`.
- **Bảo toàn DB gốc:** `src/AOPrivateServer/bin/Debug/net9.0/data/ao_private.db` (`606,208 B`) giữ nguyên **`SHA-256 = 317E3C207A6FBC14A9D4F5B705E2AC4C761E173FBF4714E447350D537D157898`**.

### 5. Kết Quả Kiểm Thử Sandbox Launcher, Live MuMu VM #2 & 9 Lỗi Đã Bắt/Vá
- **Sandbox Launcher (125% DPI):** `root=['AOOfflineServer.Launcher.exe', 'README_HUONG_DAN.txt']`, onboarding (`loc_lnc_00_onboarding_vi.png`), Single-Instance Mutex PASS, skip dialog trùng ngôn ngữ PASS, auto-restart `vi-jp → en → jp` (`--wait-restart`), `/health` `server="AOOfflineServer"`, **`loc_lnc_v3_main_en.png`** (`Multi-Account & JSON Save`, `Total: 1 acc`), **`loc_lnc_v3_main_jp.png`** (`複数アカウント & JSONセーブ`, `合計: 1 アカウント`).
- **Live MuMu VM #2 (Zero-Root/Frida, `127.0.0.1:16448`, xóa sạch VM #2 sau test, giữ nguyên VM #0 & #1):**
  - Toàn bộ màn `EN`: `loc_en_00_boot.png`, `loc_en_00b_after_start.png`, `loc_en_00c_after_start.png`, `loc_en_01a_home_raw.png`, `loc_en_02_shop.png`, `loc_en_03_gacha.png`, `loc_en_04_quest.png`, `loc_en_05_party.png`, `loc_en_05_equip.png` (`King's Shield` giữ `icon_skill_07121`), `loc_en_06_field_title.png`, `loc_en_07_field_battle.png`, `loc_en_07b_battle_result.png`, `loc_en_07c_post_battle.png`, `loc_en_08_townmap.png` (`Leave`), `loc_en_09_adv.png` (EN text + JP voice).
  - Đổi ngược tại chỗ **`EN → JP`** (`adb install -r`): `caches_before=269`, `caches_after=269`, `loc_jp_00_boot.png`, `loc_jp_00b_after_start.png`, `loc_jp_01_academy_swapped.png` (Ether `22,437` giữ nguyên), `loc_jp_02_shop_swapped.png`.
  - Lượt re-verify cuối: `rv_01_daily_mission.png` (`Left 2h`, `Friday Task 1/2`), `rv_02_academy.png` (`Mission`), `rv_03_equip.png` (`SPD`, `Empty`), `rv_04b_jump.png` (`"Travel here?"`), `rv_06b_field_ready.png` (`Auto`), **`rv2_arealist_clean.png`** (`Entrance of the Academy`, `Entrance of Ruhuna`, `Entrance of the Goblins' Den`, `White Lotus Pool`), **`rv2_jump.png`** (`"Entrance of the Academy"? Travel here?`), **`rv2_peak_6.png`** (`Albus` + `The Land of White Sprouts` xếp dọc chuẩn xác, không cắt chữ).
  - Audit: `catch_all=0`, `asset_miss=0`, `http_5xx=0`, `srv_ex=0` (`task-28214` `unity_err=0`).
- **9 Lỗi Thực Tế Đã Bắt & Vá Trong Đợt Verify:**
  1. Ký tự `&` bị WinForms nuốt thành mnemonic trên header Launcher → `UseMnemonic = false` ([MainForm.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/MainForm.cs)).
  2. Trùng khóa 8 tham số `LNC_DB_SUMMARY_FMT` cũ làm sót chữ VI → xóa bản trùng trong [localization_seed_lnc_srv.py](file:///e:/PostGitHub/AOPrivateServer/scripts/localization_seed_lnc_srv.py) & `Localization.csv`.
  3. Chuỗi Card 3 & trạng thái APK thiết bị chưa localize → cập nhật [DatabaseManagerService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/DatabaseManagerService.cs) & [UniversalEmulatorService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/UniversalEmulatorService.cs).
  4. `24` chuỗi EN APK bị map lệch nghĩa (`Bello`→`Mission`, `Quest`→`Auto`, `L`→`SPD`, `Idle`→`Empty`, `"Travel here?"`, ...) → vá trực tiếp trong [Localization.csv](file:///e:/PostGitHub/AOPrivateServer/localization/Localization.csv).
  5. `84` khóa `SRV_DAILY_{dayDf}_{mno}_{NAME,DESC}` thiếu/sai mẫu (kèm xóa `42` khóa chết `SRV_DAILY___NAME*`) → cập nhật CSV & [PlayerStateService.DailyMission.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.DailyMission.cs).
  6. WebView gọi `GET /favicon.ico` rơi Catch-All → thêm `app.MapGet("/favicon.ico", () => Results.NoContent())` trong [AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AuthAndHomeEndpoints.cs).
  7. `GetGateInfo` & `GetGateInfoWithInventory` trong [PlayerStateService.Field.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Field.cs) trả thẳng `s.Gates` thay vì `BuildLocalizedGates(s.Gates)` (gây Area List sót JP) → đã sửa & thêm assertion trong Suite `17C`.
  8. `UI_Field_Title` (`00, 01, 06, 07`) đặt `m_IsActive=False` trên `Txt_01` và `CLIP: 01_Field_Title` khóa `localPos.x=0.0` trên label con → bật `m_IsActive=True` toàn bộ chuỗi cha & căn `Transform.m_LocalPosition.x` của node cha trong [build_localization.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_localization.py).
  9. Cảnh báo `CS8604` ở `SmokeTest/Program.cs:6956` (`daily.LST?.Any(...)`) → đã sửa, đạt `0 Warning(s), 0 Error(s)`.
- **Ghi chú nhỏ không chặn:** `banner_ev_14.png` có thể giữ cache HTTP cũ trên thiết bị khi đổi nóng `EN → JP` (tùy chọn thêm `?lang=` vào `HomeEnter.BNRS` sau), biển gỗ chỉ đường trong `maparea_01_001` là texture/text baked của prefab gốc, ~55 dòng log nội bộ `AppendLauncherLog` còn tiếng Việt.
- **Git:** Nhánh `Develop`, `HEAD = 3f96abd`, **chưa `git commit` / `git push`**.


---

## §36. Kiểm Thử Tiền Phát Hành (`1A/2A/3A`): Chơi Mới Tutorial → Ch.5 (Chế Độ EN) & Vá 14 Lỗi (Gồm P0 Crash Relaunch)

> **Ngày:** 2026-12-25 | **Nhánh:** `Develop` (`HEAD = 287c4a0`, chưa commit/push) | **Verdict:** **GO cho phát hành cộng đồng**

### 1. Mục Tiêu & Phạm Vi
- Chạy tài khoản mới hoàn toàn từ **Tutorial → Main Quest Ch.5** ở chế độ **EN** (bao gồm Shop, Gacha, Party/Equip, Growth, Fairy Powder, Revive, Village, Dungeon, Container Flag 57, Boundary Ch.6/Area 2) theo phương án **`1A` (tự vá mọi lỗi P0/P1)**, **`2A` (kiểm tra Release Launcher ở cả `en` và `vi-en`)**, **`3A` (tổng quan Live trên MuMu VM #2 Zero-Root cô lập)**.
- Bảo toàn tuyệt đối VM #0/#1, PC `Caches`, `EN OBB`, và Dev DB baseline (`SHA-256 = 317E3C207A6FBC14A9D4F5B705E2AC4C761E173FBF4714E447350D537D157898`).

### 2. Tổng Hợp 14 Lỗi Đã Phát Hiện & Vá Triệt Để
1. **#1–#10 (P1 — 10 lỗi rò JP phía Server/CSV):**
   - Bổ sung `BuildLocalizedParty`, `BuildLocalizedAppearance`, `BuildLocalizedQuest`, `BuildLocalizedQuestSummary` không làm bẩn DB (giữ tên gốc JP trong SQLite để đổi `EN ↔ JP` an toàn) và fallback Gate 14 (`MST_gateInfo_14_r19_strName`) trong [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs), áp dụng đồng bộ trên `AlchemyAndShop.cs`, `Battle.cs`, `DailyMission.cs`, `DungeonAndVillage.cs`, `Economy.cs`, `Equipment.cs`, `Field.cs`, `Grow.cs`, `Quest.cs`, `Ranking.cs`, `Treasure.cs`.
   - Sửa `ShopComItemData.KANA` (`SRV_SHOP_ITEM_*_NAME` khi `IsEnglish`), `DailyMission` Present Box `TTL` (`MST_item_*_NAME` / `MST_wealth_*_NAME` thay vì `"エーテル"/"コール"`), `SRV_DIFF_*` + tên quest khóa khảo thí, `SRV_LOGIN_*_DESC`, `SRV_ADVENT_*_NAME`, `SRV_HUNT_*_NAME` (`+29`), `SRV_VIL_1_NAME` (`Rufuna` → `Ruhuna`), và mở rộng bộ lọc `loc_table.bin` trong [LocalizationStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/LocalizationStore.cs) & [build_localization.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_localization.py) (`245,296 B`, `7,901` keys).
2. **#11 (P1 — Launcher báo vàng `Incomplete / Bundle: Missing`):** [BundlePackService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/BundlePackService.cs) quên cộng `locEnFiles` (`1,627` file `bundles/en` + `banners/en`) vào `currentTotal` (`19,310` vs `expectedTotal=20,937`). Đã thêm `LocEnFiles` để hiển thị badge xanh **`Bundle: Ready` / `EN=OK`**.
3. **#12 (P1 — Ghim Học viện `アカデミー`/`アカデミー正門前` sót JP trên WorldMap):** Regex `build_localization.py:1311` (`^(\d+(?:_r\d+)?)_(.+)$`) bỏ qua `6` ID âm `MST_gateInfo_-1..-6`. Đã đổi sang `^(-?\d+(?:_r\d+)?)_(.+)$` (`gateInfo` patched `52 → 58` fields) và thêm **Invariant 5** trong `cmd_verify`.
4. **#13 (P1 — `75` dòng `APK_SL_*`/`APK_LBL_*` bị lệch PathID):** Vá hàng loạt nhãn sai nghiêm trọng trong [Localization.csv](file:///e:/PostGitHub/AOPrivateServer/localization/Localization.csv) (`1234567890` tại Container → `Container\r`, `Add` → `Friend`, `Music`/`ON`/`OFF` ở Settings → đúng nghĩa, `8000` → `Academy Pt`, `1000` → `No items.`, `[b]E` → `Ascending↑`/`Delivery`/`In Party`/`Great Success`/`No items for sale.`, `Return to Academy` → `To Academy`), chuẩn hóa CSV về đúng `86,353` dòng (`1` header + `86,352` rows, `UTF-8 BOM`, `\n`).
5. **#14 (P0 — Crash lặp mỗi frame khi mở lại APK EN lần 2):** Xác minh từ `exportAOJP.c`, `Title.unity`, và `dump.cs`: `Menu_Title.m_sUserName.vList` chỉ có đúng **`12` ô `UILabel`** (`7` ký tự tên tối đa + `5` ký tự `"のアトリエ"`). Do `APK_SL_9609` bị dịch thành `"'s Atelier"` (`10` ký tự), mọi tên ≥`3` ký tự (như `"Aria"` hay `"Pretzel"`) gây `ArgumentException: index and count exceed length of list` mỗi frame ở `Menu_Title+UserName.Init`. Đã đổi `APK_SL_9609` thành **`"'s AO"`** (`5` ký tự) và thêm **Invariant 6** trong `build_localization.py --verify`.

### 3. Kết Quả Kiểm Chứng 3 Lớp
- **Lớp 1 (`build_localization.py --compile --verify` + `verify_bundle.py`):**
  - `CSV rows=86,352, unique_ids=86,352, empty_EN=0`, `loc_table.bin = 245,296 B` (`7,901` keys), `loc_manifest = 1,536` EN bundles (`0` miss/bad_size/bad_hash), `Skill 318..321 icon_skill_07121` preserved, `Enemy bOnlyOnline==1 = 0`, `TownMap 01=['Leave']`, `Item 10010001='Heavy Ore'`, **`GateInfo -1='Academy', -2='Entrance of the Academy'`**, **`APK_SL_9609="'s AO" (len=5 <= 5 OK)`**.
  - `verify_bundle.py --manifest --check-known`: `8,226` entries PASS.
- **Lớp 2 (`dotnet build` + `SmokeTest Suite 18A–18F`):**
  - `dotnet build AOPrivateServer.sln --no-restore`: `0 Warning(s), 0 Error(s)`.
  - `AOPrivateServer.SmokeTest`: **`PASS=194, FAIL=0 (77.06s)`**, `CatchAllCount=0` (`18A–18F` xuất `prepublic_ch5_en.ao-save.json` với `53` quest clear, `7` party canonical JP, `Flag 57`, `0` JP leaks).
- **Lớp 3 (Release Sandbox Launcher `2A` + Live MuMu VM #2 Zero-Root):**
  - **Launcher `en` & `vi-en`:** `qa_lnc_en.png` (`Bundle: Ready (19,199)`, `Ready (20,937 files | Custom=8,228, Cache=3,929, EnObb=7,042, Master=38, EN=OK)`), `qa_lnc_vien.png` (`Bundle: Sẵn sàng (19,199)`, `EN=OK`).
  - **Live Stage A & B:** Title/Terms/CharaCreate (`Pretzel`), Academy/Classroom (`Peppermint` + JP voice), Home Ch.5 (`Aria Lv5`, `EV=14` duy nhất, `0` Advent Vol.1), Gift Box, Party (`Aria/Erika/Amaryllis/Natsume` EN), Shop + ADV Skip, Gacha + EN Banner, Quest Board (`Ch.6` khóa 3 ĐK EN), WorldMap (`Friend` sau vá), Albus field (`Lv3 Puni Puni`/`Gray Ooze`), `bombadv_010` + `LESSON: Field Gimmick`, Village 1 **`Ruhuna`** (`Leave` + `Menu`), Attendance Book Day 2, `Container` (tiêu đề `Container` sau vá), **Relaunch lần 2 không `.reset_prefs` (`Aria's AO` căn giữa dải băng Title, `0` lỗi `ArgumentException`)**.
  - **Audit cuối:** `srv_lines=743, catch_all=0, asset_miss=0, http_5xx=0, srv_ex=0, ao_patch=10`, `0` lỗi Unity/AO sau bản vá `APK_SL_9609`.
  - **Dọn dẹp:** Đã xóa hẳn VM #2 (chỉ còn `0, 1`), xóa `E:\ao_prepublic_qa_sandbox`, xác nhận Dev DB SHA-256 khớp baseline.

### 4. Artifacts Cuối & SHA-256 (`Cleanliness PASS`)
- `dist/AOOfflineServer_Win64_v1.0.zip`: `293,762,638 B` | `SHA256 = BD7F5D689B44C6BD2DB8DF463392AB1F3BB53C77A9CCABB5A9BB1A8BE38A19B5`
- `dist/AO_BundlePack.zip.001`: `1,992,294,400 B` | `SHA256 = AF797AFEBE2C86D3727338861AF72EDE2AAE259BC6D45913D976BAF8FE063DDA`
- `dist/AO_BundlePack.zip.002`: `1,104,459,482 B` | `SHA256 = 7D0CED91ED0E960EB58D45AD8929392446DFA7829601AB05FA74277073D1351F`
- `dist/AOOfflineServer_Release/client/AO_JP_v3.15.3_Offline.apk`: `95,314,237 B` | `SHA256 = D6DD5E025BB17CF345F0288D4DAD37D1D4249D2360071CB9D9FC92FE8FD897DF`
- `dist/AOOfflineServer_Release/client/AO_EN_v3.15.3_Offline.apk`: `95,387,965 B` | `SHA256 = B00647DCCFFB9940F49425867EE8FB37A07EFC8859C53A97B1EF867CEB90E46F`
- `localization/compiled/loc_table.bin`: `245,296 B` | `SHA256 = 65D14F430ABBF46AB3794CAFA5F804B6FDD453B4780EB659716D1EDFC7EB3ACE`

### 5. Xác Minh Không Phải Lỗi & Ghi Chú Nhỏ Không Chặn
- **Không phải lỗi:** `icon_item01_00011` (`icon_00011.png`) là icon vé gacha kim loại màu bạc có sẵn trong OG JP `Caches`.
- **Không chặn phát hành:** Biển gỗ `↑：迷いの森 / →：ルフナ` baked trong field prefab; `tutorial_0203` custom stub; bảng xanh `LESSON` trống (`31` `Tutorial/_Texture` vắng mặt trong `version.dat`/EN OBB); nút thùng rác trong Title Menu popup ghi `Notice` (thay `Clear Cache`); `Gift Box` hiển thị `2026Year12Month25Day`; một số nút EN hơi sát lề (`Featured Event!`, `Select All`, `Switch`); thanh dưới Container ghi `Rucksack From Container Move to`; `「Entrance of Ruhuna"?`; badge Launcher ghi `19,199` (JP base) còn dòng chi tiết ghi đủ `20,937 ... EN=OK`.


---

## §37. Polish Cuối Tiền Phát Hành (`1A/2A/3A/4A`) + Launcher EN-Only + Đóng Gói & Push GitHub

> **Ngày:** 2026-12-25 | **Nhánh:** `Develop` | **Lựa chọn:** `1A, 2A, 3A, 4A` + Launcher EN-Only (chỉ đổi ngôn ngữ ingame)

### 1. Thay Đổi Đã Triển Khai
- **Launcher EN-Only & Badge Đồng Bộ (`3A`):**
  - [LauncherLocalizationService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/LauncherLocalizationService.cs): khóa UI Launcher cố định tiếng Anh (`_uiLang = "en"`), tự chuẩn hóa mã cũ `vi-en -> en` / `vi-jp -> jp`, `ModeDisplayName` trả `English` / `日本語 (Japanese)`.
  - [LauncherSettings.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Models/LauncherSettings.cs): mặc định `Language = "jp"`.
  - [MainForm.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/MainForm.cs): dropdown `["en", "jp"]`, tiêu đề **`(v3.15.3)`**, nhãn `Game Lang:`, và badge xanh dùng **`st.CurrentTotal.ToString("N0")`** (thêm `CurrentTotal` vào `BundleStatus` ở [BundlePackService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/BundlePackService.cs)).
- **[Localization.csv](file:///e:/PostGitHub/AOPrivateServer/localization/Localization.csv) (`86,418` entries, `empty_EN=0`, `UTF-8 BOM`, `\n`):**
  - Vá `53` dòng: `'男性' -> 'Boy'`, `'お知らせ' -> 'Notice'` (gỡ rò `User ID: c9f9...`), `'キャッシュクリア' -> 'Clear Cache'`, `'未連動' -> 'Unlinked'`, `End of Service Notice`, `About Refunds`, `Tallying...`, `Next update: Dec 12`, `Item Name (12 Chars)`, `Up to ¥20,000/mo`, `Up to ¥5,000/mo`, `8` dòng `[b]A`; Gift Box **`1A`** (`/`/`/`/` `); Shop tabs (`Packs`, `Fairy Shop`, `Limited Ether`, `Events`, `Tickets`, `Featured`, `Advent`); Container (`Swap`, `All`, `→`, `Transfer`); popup `」?\nTravel here?`; chuỗi `LNC_*` `(v3.15.3)` & `Game Lang:`.
  - Bổ sung **`66` dòng `SPL_<stem>_<posId>`** cho toàn bộ biển chỉ đường Field (`56` bản dịch EN OBB + `10` dịch EN Season 2, giữ nguyên bare `\r`, `0` CJK/empty).
- **[scripts/build_localization.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_localization.py):**
  - Bước `2f` (`2A`): re-key & đóng gói **`42/42` `Tutorial/_Texture/*.dat` EN-only** từ `EN_OBB/Tutorial/Texture/`.
  - Bước `2g`: vá **`23/23` `SpawnList_*.dat` EN** (`66` biển chỉ đường, riêng `spawnlist_01_001` nạp từ `PC Caches` giữ nguyên `Dungeonenter_10002`, tách `'\n'` thuần).
  - Thêm **Invariant 7** (`42/42` `Tutorial/_Texture`), **Invariant 8** (`23/23` `SpawnList` + `Dungeonenter_10002` + `bad_lines=0`), **Invariant 9** (guard `Boy`/`Clear Cache`/`Notice`/`Tickets`/`/`), và miễn trừ `APK_SL_7366` (`' '`) khỏi `empty_en`.
- **Cache-bust banner & SmokeTest:**
  - [PlayerStateService.Event.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.Event.cs): gắn `?lang=en|jp` vào `BuildBannerUrl`.
  - [tests/AOPrivateServer.SmokeTest/Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs): cập nhật `15A-2` (`?lang=jp`) và `17B` (`asEn.LocalizedBundleCount >= 1600`, verify `Tutorial/_Texture/tutorial_tex_t01_01` & `spawnlist_01_001` đều `loc:en:`).

### 2. Kiểm Chứng 2 Tầng & Artifacts Cuối
- **Tầng 1:** `build_localization.py --compile --verify` **PASS** (`1,601` EN bundles, `9/9` Invariants), `dotnet build` **`0 Warning(s), 0 Error(s)`**, `verify_bundle.py --manifest --check-known` **PASS (`8,226`)**, `SmokeTest` **`PASS=194, FAIL=0 (68.03s)`**, `CatchAll=0`.
- **Full Release (`build_release.py --apk ...`, `[AUDIT] Cleanliness PASS`, `21,002` files, `locEn=1,692`):**
  - `dist/AOOfflineServer_Win64_v1.0.zip`: `293,764,863 B` | `SHA256 = 873445242F0490BBD0A55E5CDD1C11A47A8A5AC91F4E2DF8BABA9245013D7849`
  - `dist/AO_BundlePack.zip.001`: `1,992,294,400 B` | `SHA256 = FCD40EC72EA7936F60AD914774B91C666EE757C042AA0F9728FAC3791EA7AE3F`
  - `dist/AO_BundlePack.zip.002`: `1,108,197,284 B` | `SHA256 = 6888B6080060817E5E84B57D72A69E14526F9A1850D81FC0F3CC598B532A8579`
  - `dist/AOOfflineServer_Release/client/AO_JP_v3.15.3_Offline.apk`: `95,314,237 B` | `SHA256 = 49B72C620BBD3EAF41A9BB7FD8959B6671BC15528598B4FDA55E9AC3BF106541`
  - `dist/AOOfflineServer_Release/client/AO_EN_v3.15.3_Offline.apk`: `95,387,965 B` | `SHA256 = C6C839BE5DA1B6C4A86E7CD2B1E66D7A900404FD56ED4477A33BB8BB9219B466`
  - `localization/compiled/loc_table.bin`: `245,104 B` | `SHA256 = B7C76F5FA87E9C93B1DC89ABD1D5E08ACE73C516BBBDE8D015A92273DC498B21`
- **Tầng 2 (Release Sandbox + Live MuMu VM #2 Zero-Root):**
  - Launcher `qa_final_lnc_en.png` / `qa_final_lnc_jp.png` / `qa_final_lnc_legacy_vien.png`: UI cố định EN, `Game Lang:` chỉ còn `English` / `日本語 (Japanese)` (legacy `vi-en` tự về `English`), badge **`Bundle: Ready (21,002)`**.
  - Live game: `qa_final_01_characreate.png` (`Boy — proceed?`), `qa_final_02_title_menu.png` (`Notice`, `Clear Cache`, `Aria's AO`), `qa_final_03_shop.png` (`Featured | Tickets | Packs | Limit Candy | Gear`), `qa_final_04_giftbox.png` (`2026/12/25`), `qa_final_05_lesson_img.png` (`LESSON: Enhance Gear①` với ảnh EN sắc nét), `qa_final_06_container.png` (`Container`, `Rucksack → Container Transfer`, `Swap`), `qa_final_07_worldmap.png` (`Academy`, `Entrance of the Academy`, `Friend`), `qa_final_07b_travel_confirm.png` (`「Entrance of Ruhuna」?`), `qa_final_08_albus_signpost.png` (`↑：Lost Woods / →：Ruhuna`, `Lv3 Puni Puni`/`Gray Ooze`).
  - Audit: `srv_lines=537, catch_all=0, asset_miss=0, http_5xx=0, srv_ex=0, ao_patch=7`, `0` Unity/AO error.
- **Lỗi gặp & cách xử lý:** (1) `load_source_bundle_bytes` không nhận `custom_dir=None` khi đọc `spawnlist_01_001` từ PC Caches → đọc trực tiếp `cache_dir / md5`; (2) `empty_en` bắt nhầm `APK_SL_7366` (`' '`) → thêm miễn trừ; (3) `BundleStatus` thiếu trường `CurrentTotal` → thêm optional field; (4) `adb.exe` cũ khóa thư mục Release khi rebuild → tắt `adb.exe` trước khi chạy `build_release.py`.


## §38. Hệ Thống Cập Nhật Hybrid (Hướng 3 — `1B/2A/3A/4A`) + Vá `AoAssetStore` EN `versionTag`

> **Ngày:** 2026-12-26 | **Nhánh:** `Develop` | **Lựa chọn:** `1B` (`gh` CLI + `hoanprd/AOOfflineServer-Updates`), `2A` (auto-include `Launcher.exe` khi đổi SHA-256), `3A` (baseline snapshot track Git), `4A` (check update thủ công 100%)

### 1. Thay Đổi Đã Triển Khai
- **Server (`AoAssetStore` hot-update EN):**
  - [AoFileCrypto.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Assets/AoFileCrypto.cs): `InspectAndBuildManifest()` lấy mốc mới hơn giữa `customManifest.versionTag` và `locManifest.versionTag` cho `assetHeader.dat` `lastupdate` (khắc phục lỗi bản vá chỉ sửa bundle EN không ép client tải lại).
  - [tests/AOPrivateServer.SmokeTest/Program.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs): thêm **Suite 19A/19B**.
- **Launcher Hybrid Patch Engine & UI:**
  - [PatchModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Models/PatchModels.cs) (`[NEW]`): `InstalledVersionInfo`, `UpdateFeedManifest`, `PatchArchiveManifest`, `SemVerUtil`.
  - [PatchService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/PatchService.cs) (`[NEW]`): `CheckOnlineUpdateAsync`, `DownloadPatchAsync` (static CDN URL, verify SHA-256), `InspectPatchZip` (hard whitelist/blacklist chặn `*.db*`/`appsettings*.json`/`launcher_settings.json`/`Caches`/`EnObb`/`client`/`tools`/`config/compiled`, kiểm Zip-Slip & khớp 1:1 manifest), `ApplyPatchZipAsync` (staging SHA-256, auto-backup SQLite, rollback journal, xóa `config/compiled/*`, recount `bundle_pack_manifest.json`, sinh script self-swap Launcher có retry 8 lần & rollback `.bak`).
  - [UpdateConfirmDialog.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/UpdateConfirmDialog.cs) (`[NEW]`): dialog Dark Theme DPI-safe hiển thị diff phiên bản, dung lượng, Changelog, cảnh báo APK Discord và thanh tiến trình trực tiếp.
  - [LauncherSettings.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Models/LauncherSettings.cs), [Program.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Program.cs), [MainForm.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/MainForm.cs): thêm `UpdateFeedUrl`, `--post-update <ver>`, `RequestExternalSwapOnExit(...)`, headless test flags, badge `Ver: vX.Y.Z`, nút `Check Update` & `Apply Patch (.zip)` (sửa luôn 1 warning `CS1998`).
  - [Localization.csv](file:///e:/PostGitHub/AOPrivateServer/localization/Localization.csv): thêm `+33` khóa `LNC_UPD_*` (`86,451` dòng, `empty_EN=0`, `7,934` runtime keys).
- **Packaging & Verification Scripts:**
  - [build_release.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_release.py): thêm `--version`, `--apk-version`, `--update-feed-url`, `--no-baseline`, ghi `server/version.json`, lưu `release_baselines/base_snapshot_v1.0.0.json.gz` (`10,514 files, 613.0 KB`), cập nhật `README_HUONG_DAN.txt`.
  - [build_patch.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_patch.py) (`[NEW]`): tính patch cộng dồn từ baseline (bỏ qua `.NET 9` runtime DLL không đổi, tự ghép `custom_manifest.json`/`loc_manifest.json` khi bundle đổi, hỗ trợ `--skip-launcher`, `--baseline-feed-only`, `--publish`, `find_gh_exe()` dùng `%ProgramFiles%`).
  - [test_hybrid_updater.py](file:///e:/PostGitHub/AOPrivateServer/scripts/test_hybrid_updater.py) (`[NEW]`): kiểm thử E2E Sandbox cô lập (portable `%TEMP%`, tự lấy baseline Dev DB động).

### 2. Kiểm Chứng & Lỗi Đã Xử Lý
- **Tầng 1:** `build_localization.py --compile --verify` **PASS** (`9/9` Invariant, `86,451` dòng, `empty_EN=0`), `dotnet build AOPrivateServer.sln --no-restore` **`0 Warning(s), 0 Error(s)`**, `SmokeTest` **`PASS=196, FAIL=0 (69.36s)`** (gồm `19A/19B`).
- **Release Baseline:** `build_release.py --version 1.0.0 --skip-apk --skip-bundles` **`[AUDIT] Cleanliness PASS`**, `release_baselines/base_snapshot_v1.0.0.json.gz` (`613.0 KB`), `AOOfflineServer_Win64_v1.0.zip` (`278.74 MB`, `490` files), `dist/patches/v1.0.0/latest.json`.
- **Tầng 2 Sandbox E2E (`scripts/test_hybrid_updater.py`):** **PASS 100% (exit 0)** — Case 1 Online `v1.0.0 -> v1.0.1` + `/health 200` port `18185` (DB backup OK, `appsettings.json`/`launcher_settings.json` giữ nguyên, `config/compiled/*` đã xóa), Case 3A sai SHA-256 bị chặn, Case 3B Zip-Slip/DB/`appsettings`/`launcher_settings` bị chặn, Case 3C Dev Repo Mode bị chặn, Case 5 `build_patch.py` CLI diff (`0.001 MB`, 1 file, 0 runtime DLL, 0 `appsettings.json`), Case 2 Offline `.zip` `v1.0.1 -> v1.0.2` real PE Launcher self-swap + cảnh báo APK `v1.1.0`; ảnh `updater_v102_launcher.png` đã soi UI sạch (`Ver: v1.0.2`, `Check Update`, `Apply Patch (.zip)`).
- **Lỗi gặp & xử lý:** Fixture DB ban đầu trong `test_hybrid_updater.py` dùng byte giả/schema đoán → chuyển sang khởi tạo DB SQLite thật bằng `AOOfflineServer.exe` + `/admin/accounts/create` trong sandbox.
- **GitHub CLI (`1B`) & Repo Public Live:** Đã cài `gh v2.108.0`, xác thực `hoanprd`, tạo repo Public trống `https://github.com/hoanprd/AOOfflineServer-Updates` (chỉ README + Releases, 0 mã nguồn / APK), đăng Release gốc `v1.0.0` (`https://github.com/hoanprd/AOOfflineServer-Updates/releases/tag/v1.0.0`) và xác minh `https://github.com/hoanprd/AOOfflineServer-Updates/releases/latest/download/latest.json` trả **HTTP 200** với JSON hợp lệ (`version="1.0.0"`).


## §39. Tái Thiết Kế Giao Diện WinForms Launcher Chuẩn A25 (`WinForms + B1 + M1 + A2`)

> **Ngày:** 2026-12-26 | **Nhánh:** `Develop` | **Lựa chọn:** Giữ WinForms, nền `B1` (HD 2.5D parallax từ asset OG JP `v3.15.3`), linh vật `M1` (Blue Puni), dock `A2` (`Server` + `✦ P L A Y ✦` tách riêng)

### 1. Thay Đổi Đã Triển Khai
- **Bộ Asset Theme HD Nhúng Trực Tiếp (`1.48 MB`, `11` file `<EmbeddedResource>`):**
  - [scripts/extract_launcher_theme_assets.py](file:///e:/PostGitHub/AOPrivateServer/scripts/extract_launcher_theme_assets.py): trích xuất `title_bg.jpg` (`1280×720`, `209,427 B`), `title_logo.png` (`481×246`, `162,154 B`), `chara_01_duo.png` (`620×292`, `298,991 B`), `chara_02_female.png` (`420×389`, `195,552 B`), `chara_03_male.png` (`460×377`, `137,285 B`), `chara_04_goddess.png` (`560×458`, `207,192 B`), `chara_05_rose.png` (`357×480`, `200,869 B`), `fx_fairies_back.png` (`640×376`, `45,587 B`), `fx_butterflies.png` (`97×177`, `13,216 B`), `fx_fairies_front.png` (`680×462`, `66,168 B`), và `puni_mascot.png` (`112×84`, `10,536 B`). Đã loại bỏ hoàn toàn đường dẫn cứng `E:\PostGitHub\...`, chuyển sang CLI args / env vars / `appsettings.Local.json`.
  - [AOPrivateServer.Launcher.csproj](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/AOPrivateServer.Launcher.csproj) & [Theme/ThemeAssets.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Theme/ThemeAssets.cs): nhúng resource trực tiếp & chuyển sang `32bppPArgb` pre-multiplied để vẽ GDI+ mượt.
- **4 Custom Control Double-Buffered (`src/AOPrivateServer.Launcher/Controls/`):**
  - [AtelierButton.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Controls/AtelierButton.cs): `IButtonControl`, `[DesignerSerializationVisibility(Hidden)]` (vá `WFO1000`), `7` style (`GoldHero`/`Emerald`/`Crimson`/`Glass`/`Subtle`/`Amber`/`Blue`), `10` icon vector.
  - [AtelierHeroCanvas.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Controls/AtelierHeroCanvas.cs): breathing zoom, mouse lerp parallax, glow bình giả kim, `34` hạt bụi sáng (tự tạm dừng khi minimize/game chạy), HD logo + pill phụ đề nền mờ, top nav `v1.0.0 | Updates | Logs | ─ | ×`, kéo thả cửa sổ không viền, vạch vàng champagne `──── ◇ ────`, Account Pill + Blue Puni bobbing + bóng tiếp xúc + `+ New`, và dock dưới phải `☰ | ⚙ (hover spin) | Server | ✦ P L A Y ✦` kèm hiệu ứng shimmer.
  - [SlideDrawerPanel.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Controls/SlideDrawerPanel.cs): drawer trượt bên phải (`424px` logical, cubic ease-out, tab strip gạch vàng, `UseMnemonic = false`).
  - [AccountPopoverPanel.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Controls/AccountPopoverPanel.cs): popover tài khoản (`374×308` logical, sao vàng active, `+ New | Import Save | Export JSON | Rename | Reset | Delete`, `UseMnemonic = false`).
- **Tích Hợp `MainForm` & Hộp Thoại Modal:**
  - [MainForm.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/MainForm.cs): cửa sổ bo góc không viền (`1160×660` logical, `WS_MINIMIZEBOX`), bảo toàn 100% logic cũ (`StartServerCoreAsync`, `StopServerCoreAsync`, `OnPlayHeroClickedAsync`, Single-Emulator guard, Hybrid Updater, đổi ngôn ngữ, Legacy Frida chỉ hiện ở Dev Mode), bổ sung `--capture-ui <dir>`.
  - [Program.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Program.cs): parse `--capture-ui <dir>` giữ nguyên toàn bộ cờ mutex/restart/headless updater.
  - [AccountOnboardingDialog.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/AccountOnboardingDialog.cs) & [UpdateConfirmDialog.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/UpdateConfirmDialog.cs): đồng bộ bảng màu `AtelierPalette` & `AtelierButton`.

### 2. Lỗi Đã Gặp & Cách Xử Lý
1. **`WFO1000` (`5` thuộc tính) & `CS0029` (`AtelierButton` → `IButtonControl`):** thêm `[DesignerSerializationVisibility(Hidden)]` và implement `IButtonControl`.
2. **`--capture-ui` treo với `Application.DoEvents()` + `DrawToBitmap`:** chuyển sang `Invalidate(true); Update(); Graphics.CopyFromScreen(PointToScreen(Point.Empty), Point.Empty, ClientSize)` + `TopMost = true` (chụp đủ `1450×825` px vật lý ở 125% DPI trong `<2s`).
3. **Tinh chỉnh trực quan sau đợt soi ảnh đầu:** đẩy nhân vật Nam (`0.625, 0.455`) & Nữ (`0.788, 0.545`) tách mặt rõ ràng kèm glow ở giữa (`0.688, 0.515`), đưa `fx_fairies_front` ra sau nhân vật chính (`0.60, 0.54`), thêm pill nền tối mờ dưới logo, đặt `UseMnemonic = false` để hết nuốt dấu `&`, mở rộng `AccountPopoverPanel` (`342→374`) hết cắt `Export JSON`, tăng thời gian chờ trượt drawer (`420ms → 700ms`). *(Ghi chú OG: chấm trắng nhỏ gần mắt trái nhân vật Nam là chi tiết gốc trên sprite `Title_Chara_03` trong `03_Title.png`.)*

### 3. Kiểm Chứng & Artifacts
- `dotnet build AOPrivateServer.sln --no-restore` → **`0 Warning(s), 0 Error(s)`**.
- `SmokeTest` → **`PASS=196, FAIL=0 (65.54s)`**, `CatchAll=0`.
- `build_release.py --version 1.0.0 --skip-apk --skip-bundles` → **`[AUDIT] Cleanliness PASS`**, `release_baselines/base_snapshot_v1.0.0.json.gz` (`10,514 files, 613.0 KB`), `dist/AOOfflineServer_Win64_v1.0.zip` (**`280.23 MB`**, `490` files).
- `python scripts\test_hybrid_updater.py` → **exit `0`, ALL CASES PASS (`1, 3A, 3B, 3C, 5, 2`)**; Dev DB không đổi (`SHA-256 = 4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`).
- Đã kiểm tra trực quan 8 ảnh (`ui_showcase_dev/` & `ui_showcase_rel/`): xác nhận Release Mode ẩn hoàn toàn `Dev Tools`, 4 tab sắc nét, zero cắt chữ.
- Đã quét đường dẫn cứng (`E:\`, `C:\Users\`) trên `src/AOPrivateServer.Launcher/**` (loại trừ `obj/`) và `scripts/extract_launcher_theme_assets.py` → **`0` kết quả**.

### 4. Tối Ưu V2 Sau Phản Hồi Thực Tế (Animation 60 FPS + Rounded Dropdown/Inputs + Lưới Nút Đều Nhau)
- **Tối ưu lag mở/đóng Drawer & Popover:**
  - [AtelierHeroCanvas.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Controls/AtelierHeroCanvas.cs): bổ sung `OverlayAnimMode`, `_transitionTimer (10ms)`, `_frozenScene` (`32bppPArgb`), tạm dừng `_animTimer` khi overlay đang chạy/mở (`0%` CPU nền), và blit `32bppPArgb` snapshot (`drawer-open=170ms`, `drawer-close=145ms`, `popover-open=135ms`, `popover-close=115ms`, hỗ trợ hủy chuyển cảnh khi re-enter). Ghi log đo hiệu năng `_anim_perf.txt` khi chạy `--capture-ui`.
  - [SlideDrawerPanel.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Controls/SlideDrawerPanel.cs) (`logicalWidth=440`, constructor nhận `scalePx`): bỏ `_slideTimer` cũ kéo 35 HWND con, dùng `PrepareAndCaptureSnapshotPArgb` / `CaptureVisibleSnapshotPArgb`, và tăng `topBar.Height = S(56)` để không cắt đỉnh chữ `Settings` ở 125% DPI.
  - [AccountPopoverPanel.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Controls/AccountPopoverPanel.cs) (`S(392)×S(320)`, bo góc `S(10)`): fade+slide bằng snapshot có alpha clip bo tròn, chuyển 6 nút sang lưới `TableLayoutPanel` `3×2` đồng đều.
- **Control bo tròn đồng bộ theme:**
  - [AtelierDropdown.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Controls/AtelierDropdown.cs) (`[NEW]`): thay `ComboBox` Win32 bằng dropdown bo góc dark-indigo viền vàng champagne, popup `ToolStripDropDown` bo tròn có hover pill, vạch chọn vàng, mouse-wheel scroll, debounce `180ms` chống bật lại khi bấm đóng.
  - [AtelierInputs.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Controls/AtelierInputs.cs) (`[NEW]`): `AtelierTextBox`, `AtelierNumericBox` (stepper `-`/`+` vector, không còn mũi tên trắng Win32), `AtelierCheckBox` (tick vàng đồng). Đã vá lỗi `ArgumentException` khi đặt `Minimum = 1024` trước `Maximum = 65535` (tự đẩy `_max = _min`) và warning `CS8765` (`[AllowNull]` trên `override string Text`).
  - [ThemeAssets.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Theme/ThemeAssets.cs) & [AtelierButton.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Controls/AtelierButton.cs): thêm `DrawerSolidBg` và tô nền đặc khi `BackColor != Transparent` tránh repaint cha.
- **Lưới nút đều nhau & căn pixel:**
  - [MainForm.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/MainForm.cs) & [AccountOnboardingDialog.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/AccountOnboardingDialog.cs): chuẩn hóa cột `S(380)` + `MakeUniformButtonGrid` (`2×1`, `3×1`, `2×2`, `2×3`); nâng cấp `PromptTextDialog`/`ConfigureLanModeDialogAsync`/`ShowPathsDialog`/`AccountOnboardingDialog` sang `AtelierTextBox`; thêm `Dock = DockStyle.Fill` trong `MakeGridBtn` vá lệch dọc nút `Connect` cạnh ô `ADB:`.
- **Kết quả kiểm chứng V2:**
  - `dotnet build AOPrivateServer.sln --no-restore` → **`0 Warning(s), 0 Error(s)`**; `SmokeTest` → **`PASS=196, FAIL=0 (53.42s)`**.
  - `build_release.py --version 1.0.0 --skip-apk --skip-bundles` → **`[AUDIT] Cleanliness PASS`**, `dist/AOOfflineServer_Win64_v1.0.zip` (**`280.24 MB`**, `490` files).
  - `python scripts\test_hybrid_updater.py` → **exit `0`, ALL CASES PASS**, Dev DB giữ nguyên (`4339470df112...`).
  - Hiệu năng animation (`_anim_perf.txt`): Dev `3.97–5.84 ms/frame`, Release `3.86–10.78 ms/frame` (mượt ~60 FPS trên 125% DPI `1450×825`). Đã soi toàn bộ ảnh `ui_showcase_dev_v2/` & `ui_showcase_rel_v2/`.
- **Ghi chú Dev DB:** `ao_private.db` có `LastWriteTime = 12/25/2026 11:57:43 PM` (`SHA-256 = 4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`) từ phiên user mở `Launch-AOServer.bat` trước khi triển khai updater; trong toàn bộ test updater DB được giữ nguyên byte-for-byte.

---

## 40. Tổng Kiểm Toán & Tái Cấu Trúc Toàn Diện Kiến Trúc, Portability & Release (`P3 + N1 + S1 + R1`, 2026-12-26)

### 1. Mục tiêu & Quyết định đã chốt (`P3 + N1 + S1 + R1`)
- **`P3` (Tiers A + B + C):** Tách thư viện lõi `AOOfflineServer.Core` + nâng cấp SQLite WAL/FK/online backup; gỡ sạch hardcoded local paths & bare `catch { }`; đưa dữ liệu gameplay còn hardcoded ra CSV (`48` bảng); bỏ static singletons (`GameConfigStore.Default`, `LocalizationStore.Default`); thêm `AoEndpointExtensions` & chia nhỏ monolith (`Protocol`, `MainForm`, `SmokeTest`, 4 Endpoint files); phân rã `PlayerStateService` (`15` partials, `12,656 LOC`) thành kiến trúc DAG không chu trình Layer 0–4 (`16` Domain Services + Facade).
- **`N1`:** Đổi tên nội bộ solution/projects/dirs/namespaces `AOPrivateServer → AOOfflineServer` (giữ tương thích ngược `LegacyFormat = "AOPrivateServer.AccountSave"`, `ao_private.db`, `AOPrivateServer.exe`, và cleanup/audit release; không đổi tên thư mục gốc workspace).
- **`S1`:** Xóa 2 script PoC lỗi thời `scripts/patch_mumu_libil2cpp.py` & `scripts/run_mumu_poc.ps1`.
- **`R1`:** Giữ `dist/AOOfflineServer_Release/server/` dạng split DLL (tối ưu delta patch `~1–2 MB`) và dọn sạch `createdump.exe`, `web.config`, `appsettings.Local.example.json`, `*.pdb`.

### 2. Thay đổi chính
- **Phase 1 (`S1` + `N1`):** `git rm` 2 PoC scripts; `git mv` sang `AOOfflineServer.sln`, `src/AOOfflineServer/`, `src/AOOfflineServer.Launcher/`, `tests/AOOfflineServer.SmokeTest/`; cập nhật `.gitignore`, `Launch-AOServer.bat`, `70` file `.cs`, `10` file `.py`.
- **Phase 2 (`AOOfflineServer.Core` + SQLite WAL):** Tạo `src/AOOfflineServer.Core/` (`AoDiag`, `AoFileCrypto`, `AoPathResolver`, `LocalizationBinaryCodec`, `AccountSaveModels`, `IPlayerRepository`, `PlayerDatabase` bật `WAL`, `synchronous=NORMAL`, `busy_timeout=5000`, `foreign_keys=ON`, `user_version=1`, `ON DELETE CASCADE`, `BackupDatabase`, `CheckpointAndClosePool`, `IDisposable`). Tách `IAssetStore`, `IGameConfigProvider`, `ILocalizationProvider`; chuyển Launcher services thành thin wrappers.
- **Phase 3 (Portability + CSV + `catch` + `R1` + Archive):** Tạo `scripts/_ao_paths.py`, cập nhật `appsettings.Local.example.json` (`DevPaths`), `build_tutorial_bundles.py`, `re_lookup.py`, `generate_event_banners.py`, `setup_release_tools.py`, `build_localization.py`, `ao_frida_hook.js` (`globalThis.__AO_SERVER_ORIGIN__`), `UniversalEmulatorService.cs`, `MainForm.cs` (`127.0.0.1:5555`). Mở rộng CSV (`QuestBonusReward.csv`, `DungeonAnchorAlias.csv`, `SideQuestPrerequisite.csv`, `GlobalConfig.csv` `+11` keys, `EnumReference.csv` → `48` bảng). Loại bỏ `54` khối bare `catch { }`. Lưu trữ lịch sử cũ `HANDOFF.md` vào `docs/archive/HANDOFF_history_v1.md`.
- **Phase 4 (Tier B):** Xóa `GameConfigStore.Default`/`SetDefault`; thêm `AoEndpointExtensions.cs` & rút gọn 4 file Endpoint; tách `TutorialAndFieldModels.cs` (5 files), `MainForm.cs` (6 partials), `SmokeTest/Program.cs` (`Program.cs` + `SmokeTestContext.cs` + `Suites/Suite01..Suite19`).
- **Phase 5 (Tier C — DAG Layer 0–4):**
  - Layer 0: `PlayerStateModels.cs` (public DTO records cho `IMasterDataRepository`), `IMasterDataRepository`/`MasterDataRepository.cs`, `PlayerStateStore.cs` (per-player re-entrant lock, `TryGetState`, hooks `RegisterPostLoadHook`/`RegisterPostCreateHook`/`RegisterBlazeArtsInitHook`).
  - Layer 1: `Equipment`, `DailyMission`, `Degree`, `Recipe`, `WorldRule`, `Enhance`, `Grow`, `Event`.
  - Layer 2: `Ranking`, `Quest`, `Treasure`.
  - Layer 3: `AlchemyAndShop`, `Field`, `DungeonAndVillage`, `Battle`, `Economy` (tiêm `FieldService` acyclic 3a → 3b).
  - Layer 4: `PlayerStateService.cs` Facade (`107` + `32` delegate methods đa dòng + đăng ký hooks), xóa `14` legacy partial files, cập nhật DI graph trong `AoServerApp.cs`.
- **Phase 6 (`Suite 20` & Docs):** Tạo `tests/AOOfflineServer.SmokeTest/Suites/Suite20_ArchitectureAndWalAudit.cs` (`20A..20H`) và đồng bộ `HANDOFF.md`, `docs/next_session_plan.md`, `docs/feature_roadmap.md`, `AGENTS.md`, `README.md`, `config/README.md`, `.agents/skills/*/SKILL.md`.

### 3. Lỗi gặp phải & cách xử lý (Gate 5 & Suite 20)
1. **85 lỗi biên dịch đầu Gate 5:** 4 service constructors thiếu escape từ khóa `@event` cho `EventService` + 3 dòng `internal _enhance.readonly` sinh thừa từ generator (`EventService.cs:27`, `FieldService.cs:33,35`) → đã sửa sạch.
2. **6 lỗi `CS0050`:** 6 record types trong `PlayerStateModels.cs` (`FormulaCurve`, `ItemMasterData`, `SkillMasterMeta`, `ComboTraitRule`, `SkillMasterLookup`, `EnemyMasterData`) để `internal` trong khi `IMasterDataRepository` là `public` → chuyển sang `public`.
3. **21 lỗi + 1 warning cuối Gate 5:**
   - 12 lệnh gọi static qua instance field (`CS0176`) → định danh bằng tên class (`EquipmentService.`, `EventService.`, `WorldRuleService.`, `RecipeService.`).
   - `FieldService.cs(108)` thiếu `_states` & dùng `GlobalLock` → gỡ 2 field cache trùng lặp, thêm `PlayerStateStore.TryGetState` + khóa `GetPlayerLock(playerId)`.
   - `AlchemyAndShopService.cs(626, 1158)` chuyển `GlobalLock` → `GetPlayerLock(acc.Id)`.
   - `EconomyService.cs(258)` thiếu `_field` → tiêm `FieldService` (Layer 3a → 3b).
   - `PlayerStateStore.cs` (`CreateInitialState`, `ApplyMemberExpLocked`) gọi ngược Layer 1/2 → chuyển sang `RegisterPostCreateHook` & `RegisterBlazeArtsInitHook` đăng ký tại `PlayerStateService` constructor; gọi `EnhanceService` pure static math.
   - `EquipmentService.cs(794, 797)` nullable warning `CS8604`/`CS8602` → `loaded.Party.MMB ?? []`.
4. **`Suite 20E` fail lần 1:** Seed nhầm `AoQuestState.Achieve` thay vì `AoQuestState.Ordering` (nên `CompleteQuestLocked` coi như đã xong) → đổi sang `AoQuestState.Ordering` + `RemoveAll` trước khi test.

### 4. Kết quả kiểm chứng cuối
- **Build & Tầng 1:** `dotnet build AOOfflineServer.sln --no-restore` → **`0 Warning(s), 0 Error(s)`**; `--suite 20` → **`PASS=8, FAIL=0 (2.66s)`**; Full `SmokeTest` → **`PASS=204, FAIL=0 (48.21s)`**, `CatchAll=0`.
- **Static Audit (`141` file, tracked + untracked):** `HARDCODED PATHS: 0`, `BARE CATCH (src/): 0`, `STATIC SINGLETONS: 0`, `UNEXPECTED AOPrivateServer: 0`, 2 PoC scripts đã xóa sạch.
- **Python & MasterData:** `python -m py_compile` (`15` files) OK; `python scripts\sync_master_csv.py --dry-run` exit `0`.
- **Release `R1`:** `python scripts\build_release.py --version 1.0.0 --skip-apk --skip-bundles` → **`[AUDIT] Cleanliness PASS`**; `server/AOOfflineServer.Core.dll = True`, `createdump.exe/web.config/appsettings.Local.example.json = False`, `*.pdb = 0`; `base_snapshot_v1.0.0.json.gz` (`10,513` files, `612.9 KB`), `dist/AOOfflineServer_Win64_v1.0.zip` (**`280.25 MB`**, `489` files).
- **Hybrid Updater E2E:** `python scripts\test_hybrid_updater.py` → **exit `0`, ALL CASES PASS (`1, 3A, 3B, 3C, 5, 2`)**.
- **Launcher UI (`--capture-ui`):** Dev (`ui_showcase_post_p3_dev/`, `4.46–5.91 ms/f`) & Release (`ui_showcase_post_p3_rel/`, `4.13–6.66 ms/f`) sạch 100%, Release ẩn `Dev Tools` & placeholder `127.0.0.1:5555`.
- **Dev DB Integrity:** `src/AOOfflineServer/bin/Debug/net9.0/data/ao_private.db` giữ nguyên byte-exact (`606,208 B`, `SHA-256 = 4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`). *(Chưa `git commit` / `git push`.)*


---

## 41. Kiểm Thử Toàn Hệ Thống Hậu Tái Cấu Trúc `P3 + N1 + S1 + R1` (`L1 + E1 + F1`, 2026-12-26)

### 1. Phạm vi & Nguyên tắc
- Thực thi theo cấu hình đã duyệt: **`L1`** (EN chính + Hot-Swap `EN → JP`), **`E1`** (3 mốc trên Release Sandbox + MuMu VM #2 Zero-Root `960×540`), **`F1`** (**Strict Report-Only** — không chỉnh sửa `src/`, `tests/`, `config/`, `scripts/`, `hooks/`, `localization/`).
- Báo cáo đầy đủ kèm ảnh bằng chứng: [post_p3_full_qa_report.md](file:///C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/post_p3_full_qa_report.md).

### 2. Tổng hợp kết quả kiểm chứng
- **Tầng 1 (Static/Build/Asset/Localization/Updater):** Clean build **`0W/0E`**, `304/304` HTTP routes khớp `HEAD`, `0` DAG cycle (`9` ghi chú cùng tầng acyclic), `0` hardcoded path / bare `catch` / static singleton / unexpected `AOPrivateServer` (`141` file), `verify_bundle.py --manifest --check-known` **PASS (`8,226`)**, `build_localization.py --verify` **PASS (`9/9`, `86,451` rows, `1,601` EN bundles)**, `sync_master_csv.py --dry-run` **PASS (`34`)**, `test_hybrid_updater.py` **exit `0`**.
- **Tầng 2 (`SmokeTest` + `QaDeepRunner` v5 vs Published Release server):** `SmokeTest` **`PASS=204/204 (54.80s)`**; `QaDeepRunner` **`PASS=15/16`** (`CatchAll=0, SrvErr=0`; `1` fail do seed tổng hợp `feedEq=1285` trong `OverwriteExecute`, không phải lỗi server).
- **Tầng 3 (Release Sandbox Cold-Start + MuMu VM #2 Zero-Root):**
  - Giải nén `dist/AOOfflineServer_Win64_v1.0.zip` + `AO_BundlePack.zip.001/.002` (`21,002` file), `R1` sạch clutter, Onboarding EN, Single-Instance Mutex PASS.
  - **M1:** New Game → `Ganet` (`30029999`), live SQLite WAL CRUD (`0 SQLITE_BUSY`), Area 99, Title `Ganet's AO`, audit `M1_PARTIAL` (`catch_all=0, asset_miss=0, 404=0, 5xx=0, srv_ex=0`).
  - **M2 (`QA_Aria` / `QA_Aria_M2Fit`):** Home Ch.3, Gift Box (`2026/12/26`), Daily Mission (không đơ sau claim), Shop, Gacha, Party (`4` người mặc `30029999`), Backpack/Item Detail, Synthesize, Treasure (`LESSON` + live), Enhance Menu (`Material Enhance` khóa `Alchemy Lv10`), Cultivate (`LESSON` + live), Other/Profile, bag-overweight guard (`276/100`), WorldMap (Area 2 khóa `???`), Area 1 Albus (gather 3 món + ngày/đêm + biển gỗ `↑ : Lost Woods / → : Ruhuna` + wild battle `BT=12014` WIN `40` Ether + `10060001(Q33/T100201)`).
  - **M3 (`QA_Aria_M3Fit`, End-Ch.5):** Home Ch.5 (`EV=14` Hot!, không Advent Vol.1), Quest Board khóa Ch.6 (`3` điều kiện EN + `Anise Lv.25 ✓ CLEAR`), Event Ongoing! modal, Special tab (`CATEG=3` `900000013..` thường trực OG, không rò `EV=2`), Container `Flag 57` (`45/100 ↔ 90/600`), Field Gimmick (`Bomb 0` + `LESSON`), Village 1 `Ruhuna`, Area 10 `Fairyland`, Relaunch #2 `Aria's AO` (`USER ID : 6`).
  - **Hot-Swap `EN → JP`:** `caches_before=344 == caches_after=344`, same keystore `Success`, delta `609.8 KB`, Title `Ariaのアトリエ`, Home JP giữ nguyên `Aria`, `31,869` Cole, `24,499` Ether, `12` presents.
  - **Log Audits:** `EN_FULL` (`1,104` dòng) & `JP_SWAP_FINAL2` (`94` dòng): `catch_all=0, asset_miss=0, http_404=0, http_5xx=0, srv_ex=0, Unity/AO fatal=0` (`5` dòng lỗi logcat là nhiễu GMS emulator).

### 3. Phát hiện chính (`0` P0, `2` P1, `P2` UI polish)
- **`P1-1` (`UIBanner` `?lang=en|jp` cache bug):** `EventService.ResolveBannerUrl()` trả `/banners/banner_ev_14.png?lang=en`; `UIBanner__Update` (`exportAOJP.c`) lưu file với tên có `?lang=en` rồi lần mở thứ 2 load bằng `file://` khiến Unity cắt query string → **hình dấu `?` đỏ kéo giãn** trên cả Home Featured Banner (`m2_24c_acad_fit.png`, `m3_01d_home_ch5_clean.png`) lẫn Event Ongoing! modal (`m3_02b_quest_event.png`), trong khi lần đầu JP chưa có cache vẫn vẽ nét (`m3_10d_swap_jp_home_live.png`). Đề xuất: đổi sang đường dẫn không query `/banners/en_banner_ev_14.png` và `/banners/jp_banner_ev_14.png`.
- **`P1-2` (`Master/Tips/tips.dat` `BATTLE_LIST`):** `3/3` dòng tip trận đấu còn tiếng Nhật chưa dịch (tip loading cold-start đầu dùng bản JP trong APK gốc; `LOADING_LIST` post-`assetHeader` đã EN 100%).
- **`P2`:** `13` điểm chật/đè chữ EN nhỏ (`AlchemLv 7`, `Quality85 / 100`, `Today's Tasks Complete`/`Left 11h`, `Train Character`, `ATK/DEF` subscript, Gacha `1( 0)`, `Path 1/2 of Ribrum`, v.v.), Windows Firewall prompt lần đầu (`0.0.0.0:18180`), `LESSON Cultivate` ghi `"Use Break Through to increase level!"`, và lưu ý `CATEG=3` (`900000013..`) ở tab `Special`.

### 4. Teardown & Invariants
- Xóa VM #2 tạm (`errcode=0`, chỉ còn VM `"0"` & `"1"`), xóa `E:\ao_post_p3_qa_sandbox` & `QaDeepRunner\bin,obj`, Dev DB `ao_private.db` giữ nguyên (`606,208 B`, `SHA-256 = 4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`), không chỉnh sửa file code nào. *(Chưa `git commit`/`git push`.)*


---

## 42. Vá Toàn Bộ `P1-1`, `P1-2`, `P2` + Rebuild Trọn Gói Release v1.0.0 (`GO`, 2026-12-26)

### 1. Các bản vá đã triển khai
- **`P1-1` (Queryless Banner URLs):** `EventService.cs` bỏ `?lang=`, trả `/banners/en_<file>` & `/banners/jp_<file>` (giữ tương thích ngược tên file không tiền tố). Cập nhật `Suite15` & `Suite17` xác minh EN/JP tách biệt, HTTP 200 PNG và không chứa `?`.
- **`P1-2` (`BATTLE_LIST` + Cold-Start Tips trong EN APK):** Thêm `6` dòng `MST_tips_BATTLE_*` chuẩn EN OBB vào `localization/Localization.csv`, cập nhật `scripts/build_localization.py` (`extract`/`compile`/`verify` Invariant 10), và vá trực tiếp `sharedassets0.assets` `pid=18985` trong `scripts/build_patched_apk.py` (`LOADING=39/39, BATTLE=3/3, 0 CJK`, exact byte readback `7,052/7,052 B`).
- **`P2` (13 chuỗi EN UI + 9 danh hiệu Area 7 lệch + `127.0.0.1` Default + `README`):**
  - Cập nhật `148` dòng cũ & chèn `7` dòng mới trong `Localization.csv` (`86,458` dòng, `empty_EN=0`): `Alch. Lv`, `Qual.`, `All Daily Tasks`, `Enhance`, `Cultivate`, `  Phy`/`  Mag`, `All`/`  Swap`, ` (Slay)`/`Goal`/`  Reward`/`  Qty`/`*Auto-Clear`, `Ribrum Path N`, `"`/`"\nTravel here?`, `Chapter {N} Key`, `Gifts expire after 90 days.`, padding `(Paid:`/`(Free:`, cùng `9` `MST_degree_156/157`. *(Giữ nguyên ảnh raster `tutorial_tex_t15_01.dat` và quest `CATEG=3` thường trực OG.)*
  - Thêm `AOServer:ListenHost = "127.0.0.1"` mặc định (`appsettings.json`, `AoServerApp.cs`), thêm `LauncherSettings.EnableLanBind = false` + checkbox trong `LAN / Phone` dialog (`MainForm.DialogsAndCapture.cs`, `MainForm.ServerAndEmulator.cs`) để mặc định không kích hoạt popup Windows Firewall; sửa duplicate process name `AOPrivateServer`; làm mới `README_HUONG_DAN.txt` (`scripts/build_release.py`).

### 2. Kiểm chứng & Artifacts Release v1.0.0
- **Tầng 1:** `build_localization.py --compile --verify` **PASS `10/10`** (`86,458` rows, `empty_EN=0`, `tips` `LOADING=39/39` + `BATTLE=3/3` `0 CJK`); `dotnet build AOOfflineServer.sln --no-restore` **`0W/0E`**; `SmokeTest` **`PASS=204/204 (59.61s)`**; `verify_bundle.py --manifest --check-known` **PASS (`8,226`)**; `test_hybrid_updater.py` **exit `0`**.
- **Full Release Rebuild (`build_release.py --version 1.0.0 --apk ...`):** `[AUDIT] Cleanliness PASS`, `21,002` files:
  - `AOOfflineServer_Win64_v1.0.zip`: `295,369,239 B` (`281.69 MB`), `SHA-256 = D1FA772D58A0CF70838BECF89FDCBDB57D732CDD93BC83C92F3AD913077C34BE`.
  - `AO_BundlePack.zip.001`: `1,992,294,400 B` (`1900.00 MB`), `SHA-256 = A7E573FA09C1F188D540EAD0A2C5CE7F4FE7C2056EFB466475A3622EF0CBCEF9`.
  - `AO_BundlePack.zip.002`: `1,108,197,347 B` (`1056.86 MB`), `SHA-256 = 97158A6F9D8E49131F226288BC4154B9B50BCE9FA5A31ED9B108DC37B9899A4B`.
  - `AO_EN_v3.15.3_Offline.apk`: `95,387,965 B`, `SHA-256 = E34E9F0DA869659AB7E6D6F8588DF67742A1AC7859ED33F2AC109C71A2687986`.
  - `AO_JP_v3.15.3_Offline.apk`: `95,314,237 B`, `SHA-256 = 4B977DD77924B61D6EC36AC3A10C57DBD7809320B23CB892B050120DA9410846`.
  - `base_snapshot_v1.0.0.json.gz`: `627,644 B` (`10,513` files), `SHA-256 = 44E6B7D8546AB3D1F834C5AC6EE2C91B2777AE7B14CA15BA3A9E11B8A22438C6`.
  - `loc_table.bin`: `247,136 B` (`7,934` runtime keys), `SHA-256 = 76C23BACDA86DE986AC390F85BB3C38AEB2A1959F179096C97272AF0F0C1787D`.
- **Tầng 2 Live MuMu VM #2 Zero-Root (đã dọn sạch):**
  - `ListenHost=127.0.0.1` verified; cold-start tip (`v02d_cold_tip1.png`, `FILE CHECK...94.74 %`) tiếng Anh chuẩn (`Quests~ Certification Tests~`).
  - Android `Caches/en_banner_ev_14.png` (`22,366 B`, không có `?lang=`); sau **Relaunch #2**, cả Home (`v04_r2_home.png`) lẫn `Event Ongoing!` (`v05_r2_event_modal.png`) hiển thị banner tím EN sắc nét (**`0` dấu `?` đỏ**).
  - Xác nhận trực quan `v06..v16` sạch đẹp (`Alch. Lv 10`, `All Daily Tasks`, `Enhance`, `Cultivate`, `ATK/DEF Phy/Mag`, `✓ All`/`Swap`, `Goal`/`Qty`/`(Slay)`/`*Auto-Clear`, `"Entrance of the Academy"\nTravel here?`; riêng `v15_worldmap.png` `Ribrum Path 1/2` vẫn sát mép phải nhẹ do tọa độ gốc APK).
  - Audit `401` dòng server: `catch_all=0, asset_miss=0, 404=0, 5xx=0, srv_ex=0, AO/Unity fatal=0` (`28` dòng logcat đều là nhiễu `Nearby`/`GmsIntent`/`SystemUI`).
  - Teardown: VM #2 đã xóa (`info -v all` chỉ còn `"0"`, `"1"`), `E:\ao_p1p2_verify_sandbox` đã xóa, Dev DB `ao_private.db` nguyên vẹn (`606,208 B`, `SHA-256 = 4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`). *(Chưa `git commit`/`git push`.)*

## 43. Dứt Điểm `P1-A/B/C` + `P2` + Rebuild Cuối Release v1.0.0 (`11/11` Invariants, `GO`, 2026-12-26)

### 1. Các bản vá đã triển khai
- **`P1-A` (`MST_degree` composite-key re-sync):** Sửa `cmd_extract` trong `scripts/build_localization.py` ghép `degree` theo `(DF, STP)` (+ sub-index Daily `1..7`) thay vì `en_list[row_idx]`. Chạy `scratch/apply_final_p1p2_loc.py` đồng bộ lại `2,572` trường từ EN OBB `degree.json` (giữ `MST_degree_2002..2038_NAME = Chapter {N} Key`), sửa `6` dòng Glacia Catena (`155_r628..156_r633`), `10` dòng Cherry Blossom (`8022_r1275..8023_r1284`), và `40` dòng Fruit Festival (`8024_r1285..8031_r1324`). *(Lưu ý OG: Boltrend EN `(18, 1)` chính chủ là `"Wolf Hunter"` / `"Defeat 50 Wolf monsters"`.)*
- **`P1-B` (`MST_wealth` 12 ID + `SRV_SHOP_ITEM_*`):** Bỏ lookup blind ID cho 12 ID tráo chéo (`64..72, 103..105`) trong `cmd_extract`; sửa chuẩn đủ `12` cặp `MST_wealth_*_{NAME,DESC}` + `SRV_SHOP_ITEM_403` (`Adventure Support Pack`), `533..537` (`Lulua's / Adult Rorona's / Meruru's / Auseil's / Phonic's Limit Candy`), và `1201..1205_DESC`; khóa assertion trong `Suite17_Localization.cs`.
- **`P1-C` (`MST_mapInfo` + `MST_gateInfo`):** Sửa `cmd_extract` ghép `mapInfo` theo `(iAreaID, iStageID, iDungeonID, iDungeonFloor)` và `gateInfo` theo `(iUnlockGateId, iArea, iStage, iSpawnNo)`; sửa `7` dòng `MST_mapInfo` (`3_r11..102_r52`) và `MST_gateInfo_33/35` (`Foot of Mt. Lorca` / `Midway up Mt. Lorca`).
- **`P2` (Source/UI/Docs & Invariant 11):**
  - `src/AOOfflineServer/AoServerApp.cs:164`: đổi log khởi động sang `{listenUrl}` (không còn hardcode `0.0.0.0`).
  - `scripts/localization_seed_lnc_srv.py` & `Localization.csv`: căn placeholder `LNC_UPD_APK_WARN_DEFAULT` (`{0}`) và `LNC_GUARD_OTHER_EMU` (`{0}, {1}`).
  - Tinh gọn micro-UI EN: `Alc`, ` Swap`, `  Reward`, giảm padding `(Paid:`/`(Free:`, `Ribrum Rd.1/2/3` (`Mirror Ribrum Rd.1/2/3`).
  - Đồng bộ `README.md` (`127.0.0.1` ADB Reverse) & `docs/feature_roadmap.md` (`AOOfflineServer`, `EV=14` mặc định duy nhất).
  - Cập nhật Invariant 9 & bổ sung **Invariant 11** trong `scripts/build_localization.py` (sửa `degree.dat` key sang `List` & `mapInfo` path sang `Master/Map/mapinfo`).

### 2. Kiểm chứng Tầng 1 & Artifacts Release v1.0.0
- **Tầng 1:** `build_localization.py --compile --verify` **PASS `11/11`** (`86,458` rows, `empty_EN=0`, `synced_deg_fields=2,572`, `changed_rows=1,365`); `dotnet build AOOfflineServer.sln --no-restore` **`0 Warning(s), 0 Error(s)`**; `SmokeTest` **`PASS=204/204 (58.88s)`**, `CatchAll=0`; `verify_bundle.py --manifest --check-known` **PASS (`8,226`)**; `test_hybrid_updater.py` **exit `0`**.
- **Full Release Rebuild (`build_release.py --version 1.0.0 --apk ...`):** `[AUDIT] Cleanliness PASS`, `21,002` files:
  - `dist/AOOfflineServer_Win64_v1.0.zip`: `295,369,266 B` (`281.69 MB`), `SHA-256 = D80040E4D4EC1F08D38BE03B5DC8F56623C57FE73B469BE4EF6A7F9D4D3F6030`.
  - `dist/AO_BundlePack.zip.001`: `1,992,294,400 B` (`1900.00 MB`), `SHA-256 = 21E14E4FA1E2153730FCFDB888CB3A266954A323B3C59D3E1C87707C5A862AE8`.
  - `dist/AO_BundlePack.zip.002`: `1,108,197,247 B` (`1056.86 MB`), `SHA-256 = 56692EEA461B6EE0B6AD1B225D89657FAAF430D9966C7951CCBB62EAA5693B58`.
  - `dist/AOOfflineServer_Release/client/AO_EN_v3.15.3_Offline.apk`: `95,387,965 B`, `SHA-256 = 87E3CC612A94F20DD48E9C0D975FDCB546E5931A1437E5FA61E5F6F300FB82D4`.
  - `dist/AOOfflineServer_Release/client/AO_JP_v3.15.3_Offline.apk`: `95,314,237 B`, `SHA-256 = 048FDC252C9E372FAE73D10F4C70D84E24E04EF9ABFF6320DA71FEB1FCEB9CE6`.
  - `release_baselines/base_snapshot_v1.0.0.json.gz`: `627,649 B` (`10,513` files), `SHA-256 = C63D54F6E70529001795601269E77D07C04ABFB66CF1F6DC9CD1B3A423E30A6E`.
  - `localization/compiled/loc_table.bin`: `247,024 B` (`7,934` keys), `SHA-256 = A3F353A8B49637AA7B207FF34729F524D6DF3F8B9CBD27062FEBA995897E15AE`.

### 3. Kiểm chứng trực quan Tầng 2 (`final_verify_proofs/`, MuMu VM #2 Zero-Root) & Teardown
- Startup log server xác nhận **`Listening  : http://127.0.0.1:18180`** (không còn `0.0.0.0`).
- Ảnh đã kiểm tra trực tiếp: `f01_ch6_lock.png` (`Chapter 6 Key` + `Peppermint's Trust Lv.2 — The Protagonist reaches Lv.10`), `f03_shop_packs_clean.png` (`Adventure Support Pack`), `f04b_shop_candy_final.png` (`Adult Rorona's / Meruru's / Auseil's / Phonic's / Aurel's Limit Candy`), `f06_synth_clean.png` (`Alc Lv 10`), `f07_container_final.png` (` Swap`), `f08_worldmap_final.png` (`Ribrum Rd.1`, hết chồng chữ), `f05_gacha_clean.png` (`(Paid: ) 0`). *(Ghi chú nhỏ giữ nguyên theo NGUI prefab gốc: `★Reward` chạm nhẹ sao trên `f02_quest_special_clean.png`, dấu `)` sau `31,869` trên `f05`.)*
- Audit: `455` dòng server (`catch_all=0, asset_miss=0, http_404=0, http_5xx=0, srv_ex=0, AO/Unity errors=0`; `11` dòng logcat đều là nhiễu `GmsIntent`/`Nearby`/`Finsky` của giả lập).
- Teardown & An toàn: VM #2 đã xóa sạch (`info -v all` chỉ còn `"0"`, `"1"`), `E:\ao_final_verify_sandbox` đã xóa, Dev DB `ao_private.db` giữ nguyên (`606,208 B`, `SHA-256 = 4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`). *(Chưa `git commit`/`git push`.)*

## 44. Audit & Polish Cuối `P1` (5 mục) + `P2` (5 mục) Trước Chốt Bản v1.0.0 (2026-12-26)

### 1. Các thay đổi đã triển khai (giữ mặc định In-Game `jp`)
- **`P1-1` & `P2-5` (Active game poll, Reset-Prefs & Pending APK Lang Sync):**
  - `src/AOOfflineServer.Launcher/MainForm.cs` & `MainForm.StateSync.cs`: thêm `PollActiveGameAliveAsync()` (kiểm tra mỗi `2.5s` sau `6s` khởi chạy) tự nhả nút `■ STOP` khi game/giả lập tự đóng.
  - `src/AOOfflineServer.Launcher/MainForm.AccountAndUpdates.cs`: xóa `_activeGameSerial = null` khi `SignalDeviceResetPrefsIfConnectedAsync()` force-stop game; lưu `PendingApkLangSync` khi đổi EN/JP lúc chưa gắn giả lập.
  - `src/AOOfflineServer.Launcher/MainForm.ServerAndEmulator.cs`: ghi `_gameLaunchedUtc` khi launch và tự đồng bộ + xóa `PendingApkLangSync` khi bấm `PLAY` hoặc `Install / Reinstall APK`.
  - `src/AOOfflineServer.Launcher/Models/LauncherSettings.cs`: giữ `Language = "jp"`, thêm `PendingApkLangSync`, dọn comment & fallback `AOPrivateServer_Release`.
- **`P1-5` & `P2-2` (LAN Dialog Validation & Safe Async Handlers):**
  - `src/AOOfflineServer.Launcher/MainForm.DialogsAndCapture.cs`: kiểm tra URL `http://`/`https://`, kiểm tra `serial`/`adb` tồn tại và phân biệt log xanh/vàng thực tế cho `RESET`/`PUSH`.
  - `src/AOOfflineServer.Launcher/MainForm.cs` & `MainForm.Layout.cs`: bọc `RunSafeAsync` cho các event lambda của `Popover`, `_cmbLanguage.SelectionChangeCommitted` và `_btnCheckHealth.Click`.
- **`P1-4` & `P2-4` (EN-Only Services/Core & Single-Open DB Poll):**
  - Dịch sạch `47` chuỗi tiếng Việt còn sót sang tiếng Anh (`UniversalEmulatorService`, `BundlePackService`, `MuMuAdbService`, `ManagedProcess`, `DatabaseManagerService`, `AccountSaveModels`, `PlayerDatabase`).
  - Thêm `DatabaseManagerService.InspectWithAccounts()` để `_uiTimer` chỉ mở SQLite 1 lần mỗi tick thay vì 2 lần.
- **`P1-2`, `P1-3`, `P2-1`, `P2-3` (Packager, README, `.idsig`, CSV Quotes):**
  - `scripts/build_patch.py`: bổ sung strip & blacklist cho `createdump.exe`, `web.config`, `appsettings.Local.example.json`, `*.pdb` đồng nhất với `build_release.py`.
  - `scripts/build_patched_apk.py`: thêm `--v4-signing-enabled false` và xóa file `.idsig` sau khi ký.
  - `scripts/build_release.py`: cấm `*.idsig` trong `audit_release_cleanliness()`, sửa `README_HUONG_DAN.txt` (`[✦ BUNDLES ✦]`, `Updates -> Apply Offline Patch (.zip from Discord)`, hướng dẫn sync APK khi đổi ngôn ngữ offline).
  - Bọc ngoặc kép cột ghi chú chứa dấu `,` tại `config/table/FieldEnemyZone.csv` L20 & `config/table/EnumReference.csv` L481/L483.

### 2. Kiểm chứng & Artifacts Release v1.0.0 cập nhật
- Static audit: `VI strings in Launcher/Core = 0`, `CSV column issues = 0`, `py_compile OK`.
- `dotnet build AOOfflineServer.sln --no-restore` → **`0 Warning(s), 0 Error(s)`**.
- `AOOfflineServer.SmokeTest` → **`PASS=204, FAIL=0 (58.43s)`**.
- `python scripts/build_release.py --version 1.0.0 --skip-apk --skip-bundles` → **`[AUDIT] Cleanliness PASS`**, `client/` chỉ còn 2 `.apk` (`0` `.idsig`), `Win64` zip `0` `.idsig`/`0` junk, README khớp UI:
  - `dist/AOOfflineServer_Win64_v1.0.zip`: `293,866,153 B` (`280.25 MB`, `489` files), `SHA-256 = E15BD2F6FB96EDDAD21D2FE6561BD3957A436FE78DD44FA79B6519C358620047`.
  - `release_baselines/base_snapshot_v1.0.0.json.gz`: `627,648 B` (`10,513` files), `SHA-256 = 33C3CF7FE9621A2D70F161AD6802C320E34297E3ED38E92CB3549A170126820C`.
  - *(Không đổi)* `AO_EN_v3.15.3_Offline.apk` (`87E3CC61...`), `AO_JP_v3.15.3_Offline.apk` (`048FDC25...`), `AO_BundlePack.zip.001` (`21E14E4F...`), `AO_BundlePack.zip.002` (`56692EEA...`).
- `python scripts/test_hybrid_updater.py` → **exit `0`, ALL CASES PASS**; smoke-check `build_patch.py --version 1.0.1 --skip-launcher` → **`0` file thay đổi, `1` entry `patch_manifest.json` (`358 B`), `junks=[]`** (đã xóa thư mục tạm `dist/patches/v1.0.1`).
- Release Launcher `--capture-ui` (`ui_showcase_v100_final/`): `5/5` PNG sạch đẹp, `avgPaintMs=3.54–5.10`, giữ nguyên `日本語 (Japanese)` mặc định và ẩn `Dev Tools`.
- Dev DB `ao_private.db` giữ nguyên (`606,208 B`, `SHA-256 = 4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`). *(Chưa `git commit`/`git push`.)*

## 45. Khắc Phục 3 Lỗi Launcher Trên Máy Test Thực Tế (Option `P-A`, Giữ `v1.0.0`, 2026-12-26)

### 1. Nguyên nhân gốc & Thay đổi đã triển khai
- **2 đường kẻ đen ngang trên/dưới (`topScrim` / `botScrim`):**
  - Đo pixel ảnh test user (`1436×798`): sụt sáng `37.07` @ `y=94` và `57.14` @ `y=555` do GDI+ `LinearGradientBrush` mặc định `WrapMode.Tile` bị tràn float tại biên.
  - Vá tại `ThemeAssets.cs` (`AtelierPalette.CreateVerticalGradient` / `CreateHorizontalGradient` với `WrapMode.TileFlipXY` + đệm `±0.5f`), áp dụng cho toàn bộ `AtelierButton.cs`, `AtelierDropdown.cs`, `AtelierInputs.cs`, `AtelierHeroCanvas.cs`.
- **Phải bấm `Server` / `BUNDLES` / `PLAY` 2 lần mới ăn:**
  - `OnShown()` cũ gọi `RunExclusiveAsync(ScanDevicesAsync)` khóa cứng `_opLock` 3–8s lúc ADB khởi động lạnh làm nuốt cú click đầu; `RefreshBundleStatus()` đếm `21,002` file đồng bộ trên UI thread; `_uiTimer` mở SQLite mỗi `2.5s`.
  - Tách `_scanLock` + `RunBackgroundScanAsync()` (`MainForm.cs`, `MainForm.ServerAndEmulator.cs`), `PLAY` tự chờ `_activeScanTask` trong 1 cú click; chuyển `RefreshBundleStatusAsync()` sang `Task.Run` (bỏ khỏi `finally` của `RunExclusiveAsync`); thêm cache `(DbWriteUtc, DbLen, WalWriteUtc, WalLen)` trong `MainForm.StateSync.cs`; vẽ trực quan `State.Busy` / `BusyLabel` và hủy nhanh overlay đang đóng khi bấm Dock.
- **Lag / giựt anim (nút `BUNDLES`/`PLAY`):**
  - `AtelierHeroCanvas.cs`: pre-bake `_bgBaked` (`SourceCopy`, bỏ zoom phân số), `_staticChromeLayer` (rasterize scrim, logo soft glow, subtitle pill, divider, credit, outer border 1 lần), `_flaskGlowSprite` + tái sử dụng `ImageAttributes`/`Font`/`StringFormat`/`SolidBrush`; chuyển sprite sang `DrawImageUnscaled`; `Stopwatch` real `dt` + `Interval = 32ms` (~31 FPS đồng bộ `15.625ms`); pause khi minimize/mất focus; thêm `LowCpuStaticBackground` trong `LauncherSettings.cs` & checkbox tại `MainForm.Layout.cs` (thu gọn khoảng đệm tab `Settings` → `0` scrollbar).

### 2. Kiểm chứng & Artifacts Release `v1.0.0`
- `dotnet build AOOfflineServer.sln --no-restore` → **`0 Warning(s), 0 Error(s)`**.
- `AOOfflineServer.SmokeTest` → **`PASS=204, FAIL=0 (64.82s)`**.
- `python scripts/build_release.py --version 1.0.0 --skip-apk --skip-bundles` → **`[AUDIT] Cleanliness PASS`** (`489` files, `0` `.idsig`, `0` junk):
  - `dist/AOOfflineServer_Win64_v1.0.zip`: `293,868,882 B` (`280.26 MB`), `SHA-256 = D4C0D40EEBA4F36D1C9FD85A87C55B309AADD08B01E5A06795B6E6928FAC8C79`.
  - `release_baselines/base_snapshot_v1.0.0.json.gz`: `627,659 B` (`10,513` files), `SHA-256 = 18AFF0012323B754E63CF70B0854C3722A90485D55C4820BBFBAB7082AA3E107`.
  - *(Không đổi)* `AO_EN_v3.15.3_Offline.apk` (`87E3CC61...`), `AO_JP_v3.15.3_Offline.apk` (`048FDC25...`), `dist/AOBundle.zip` (`2,929,398,373 B`, `1C8F5BCE...`).
- `python scripts/test_hybrid_updater.py` → **exit `0`, ALL CASES PASS**.
- Release `--capture-ui` (`ui_showcase_v100_perf/` & `ui_showcase_v100_perf2/`):
  - Seam pixel check: `TOP_SCRIM` & `BOT_SCRIM` sạch **`0` vạch đen** (`mid_max_drop` giảm từ `57.14` → `5.18` chỉ còn nét chữ nền giấy cũ).
  - Perf: `hero-idle avgPaintMs=10.46–11.74` (ổn định dưới budget `32ms`), `drawer-open=4.30 ms/f`, `popover-close=4.68 ms/f`.
  - Visual check `ui_new_04/05`: `Settings` vừa khít **`0` scrollbar**, mặc định `日本語 (Japanese)` giữ nguyên.
- Dev DB `ao_private.db` giữ nguyên (`606,208 B`, `SHA-256 = 4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`). *(Chưa `git commit`/`git push`.)*

## 46. Vá Dọn Tiến Trình Nền `adb.exe`, Win32 Job Object & Graceful `/admin/shutdown` (Giữ `v1.0.0`, 2026-12-26)

### 1. Nguyên nhân gốc & 4 mục vá đã triển khai
- **Nguyên nhân:** Sau khi người dùng đóng Launcher trên máy khác và xóa thư mục cũ, `tools\adb\adb.exe` (`fork-server server`) vẫn chạy ngầm và khóa thư mục do `OnFormClosing` không dọn ADB daemon nội bộ và chỉ chạy cleanup khi `_serverProcess`/`_fridaProcess` đang chạy. Ngoài ra, nếu Launcher bị End Task/crash thì `AOOfflineServer.exe` có nguy cơ mồ côi và `Kill()` thẳng bỏ qua SQLite `wal_checkpoint(TRUNCATE)`.
- **Mục 1 — Dọn `adb.exe` nội bộ đích danh theo đường dẫn:** `src/AOOfflineServer.Launcher/Services/UniversalEmulatorService.cs` thêm constructor nhận `appRoot`, `FindBundledAdbProcessIds`, `HasRunningBundledAdb`, `StopBundledAdbDaemonAsync` (`kill-server` + fallback `Kill()` chỉ cho tiến trình nằm trong `_appRoot`, tuyệt đối không đụng `adb.exe` ngoài của MuMu/Android Studio).
- **Mục 2 — Hủy sạch tác vụ nền khi đóng Form (`_closingCts`):** `MainForm.cs`, `MainForm.StateSync.cs`, `MainForm.ServerAndEmulator.cs` truyền `_closingCts.Token` vào `RunBackgroundScanAsync()` & `PollActiveGameAliveAsync()`, đợi ngắn `_activeScanTask` rồi chạy `StopAllProcessesAsync(stopGameOnAdb: false, stopBundledAdb: true)` kể cả khi chưa từng bật Server.
- **Mục 3 — Win32 Job Object (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`):** Tạo `src/AOOfflineServer.Launcher/Services/ChildProcessGuard.cs`, tích hợp vào `ManagedProcess.Start()` (`AOOfflineServer.exe`, `FridaHook`) và `ManagedProcess.RunOneShotAsync(..., attachToJob: true)` cho riêng `adb.exe` nội bộ (default `false` để không ảnh hưởng `MuMuManager.exe launch`). Không gắn Launcher vào job nên `--wait-restart` và `apply_launcher_update.cmd` không bị ảnh hưởng.
- **Mục 4 — Graceful Server Shutdown (`POST /admin/shutdown`):** Thêm `POST /admin/shutdown` trong `src/AOOfflineServer/Endpoints/AdminAccountEndpoints.cs` (giới hạn loopback, trả `403` cho remote IP), `RequestServerShutdownAsync` trong `MuMuAdbService.cs`, và `StopServerCoreAsync()` chờ Server thoát êm tối đa `2.5s` (cho `ApplicationStopping` chạy `PRAGMA wal_checkpoint(TRUNCATE)`) trước khi fallback `Kill(entireProcessTree: true)`.

### 2. Kiểm chứng & Artifacts Release `v1.0.0`
- **SmokeTest `20I` mới** (`tests/AOOfflineServer.SmokeTest/Suites/Suite20_ArchitectureAndWalAudit.cs`): dùng `appShutdown.RunAsync()` xác minh `POST /admin/shutdown` trả `200`, dừng host `<5s`, `walLen=0`.
- `dotnet build AOOfflineServer.sln --no-restore` → **`0 Warning(s), 0 Error(s)`**.
- `AOOfflineServer.SmokeTest` → **`PASS=205, FAIL=0 (62.83s)`**, `CatchAllCount=0`.
- `python scripts/build_release.py --version 1.0.0 --skip-apk --skip-bundles` → **`[AUDIT] Cleanliness PASS`** (`489` files, `0` `.idsig`, `0` junk):
  - `dist/AOOfflineServer_Win64_v1.0.zip`: `293,872,644 B` (`280.26 MB`), `SHA-256 = ACE394A5C7D706C7FE0BB9F5D5BBB591A4A7998567910388C74D99E5E1BD7C87`.
  - `release_baselines/base_snapshot_v1.0.0.json.gz`: `627,650 B` (`10,513` files), `SHA-256 = 3979E9DEA25A9F9467517D8072E30BF8262F99E1DA90A6FBB2E901B2353ADE23`.
  - *(Không đổi)* `AO_EN_v3.15.3_Offline.apk` (`87E3CC61...`), `AO_JP_v3.15.3_Offline.apk` (`048FDC25...`), `dist/AOBundle.zip` (`2,929,398,373 B`, `1C8F5BCEDFDA3E285DEAD6D4C3E1243A7AF4CF535B417063DFDF08E2CAD8B095`).
- `python scripts/test_hybrid_updater.py` → **exit `0`, ALL CASES PASS**.
- **Live Release process & folder-delete test** (2 bản sao `%TEMP%` cô lập, `ANDROID_ADB_SERVER_PORT=5049` để không chạm MuMu `adb.exe` PID `20924` trên cổng `5037`):
  - Release `POST /admin/shutdown` (cổng `18281`/`18282`): thoát êm, **`walLen=0`**.
  - **Test A (`WM_CLOSE` với `adb -L tcp:5049 fork-server server` PID `17524`):** `exitedA=True`, **`leftoverCount=0`**, xóa thư mục ngay lập tức (`exists=False`).
  - **Test B (`Stop-Process -Force` với `adb -L tcp:5049 fork-server server` PID `6420`):** Win32 Job Object tự giết daemon, **`leftoverCount=0`**, xóa thư mục ngay lập tức (`exists=False`).
  - **MuMu `adb.exe` ngoài (PID `20924`):** `alive=True` trước và sau test.
- Release `--capture-ui` (`ui_showcase_v100_cleanup/`): kiểm tra trực quan `ui_new_01_main.png` sạch đẹp, `0` vạch đen, `hero-idle avg=15.87 ms/f`, `popover-close=9.93 ms/f`, `drawer-open=8.47 ms/f`.
- Dev DB `ao_private.db` giữ nguyên (`606,208 B`, `SHA-256 = 4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`). *(Chưa `git commit`/`git push`.)*

### 3. Lỗi nhỏ trong quá trình test & xử lý
- `Suite20` `20I` lần đầu dùng `StartAsync()` + chờ `ApplicationStopped` nên timeout `5s` (vì `StartAsync()` không tự chạy vòng `StopAsync()` như `RunAsync()`). Chuyển `20I` sang `appShutdown.RunAsync()` đúng đường chạy thật của `Program.cs` → PASS ngay (`walLen=0`).
- Script test cô lập lần đầu dùng tiêu đề hộp thoại `"Import Bundle Data"` chưa khớp chuỗi đã localize (`"Import Data Bundle Pack"`), và kiểm tra `/health` `$r.ok` thay vì HTTP `200` → sửa khớp thực tế và kiểm chứng trọn vẹn cả `fork-server server` live.

## 47. Nghiệm Thu Toàn Dự Án (`/learn`) & Triển Khai Global Plugin `PRD Studio` (`2026-12-28`)

### 1. Quyết định đã chốt (`1A [Neon+Helium effort-match]`, `2A`, `3A`, `4A`, `D1`, `/prd-studio`)
- **Rút kinh nghiệm từ §1–§46:** Tổng hợp 5 cổng chất lượng bắt buộc bổ sung sau đợt `/learn` §16: (1) Pre-Code OG & NGUI Buffer, (2) Composite-Key & Sibling-Branch Audit, (3) Relaunch #2 & Cache Persistence, (4) Clean-Machine & Process Lifecycle, (5) Honest Coverage Reporting.
- **Đội hình cố định `PRD Studio`:** `Main Agent = PM` + `6` Custom Agents cố định tái sử dụng qua `conversationId` (`prd-dev-server`, `prd-dev-client`, `prd-artist`, `prd-fx-sfx`, `prd-tester` read-only, `prd-qa-og` read-only).
- **Model & Thinking Effort:** Plan / soi 5 nguồn OG / Spec Contract / nghiệm thu OG (`prd-qa-og`) → **`Gemini Neon (<Effort>)`**; Execution / code / art / FX / test (`prd-dev-*`, `prd-artist`, `prd-fx-sfx`, `prd-tester`) → **`Gemini Helium (<Effort>)`**, bám đúng effort khung chat/Orchestrator hiện hành (`XHigh`/`High`/`Medium`/`Low`), fallback `"inherit"` nếu model không khả dụng hoặc hết quota.
- **Khử trùng lặp Global Rule (`D1`):** Thu gọn bản sao trùng `C:\Users\DELL\.gemini\config\AGENTS.md` (`8,523 B → 308 B`) để giữ duy nhất `global-rules\rules\AGENTS.md` làm nguồn chuẩn.

### 2. Danh mục file tạo mới & cập nhật
- **Global Plugin mới (`C:\Users\DELL\.gemini\config\plugins\prd-studio\`):**
  - `plugin.json`, `rules/AGENTS.md` (`4,509 B`), `skills/prd-studio/SKILL.md` (lệnh `/prd-studio`).
  - `agents/{prd-dev-server,prd-dev-client,prd-artist,prd-fx-sfx,prd-tester,prd-qa-og}.md` (`prd-tester` & `prd-qa-og` không có `edit_file`/`write_file`).
- **Global Rules:**
  - `C:\Users\DELL\.gemini\config\plugins\global-rules\rules\AGENTS.md` (`9,019 B`) — cập nhật §2, §3, §4 theo chính sách `Neon`/`Helium` + `PRD Studio`.
  - `C:\Users\DELL\.gemini\config\AGENTS.md` (`308 B`) — thu gọn thành con trỏ `D1`.
- **Workspace `AOPrivateServer`:**
  - `AGENTS.md` (`17,433 B < 24,000 B`) — cập nhật §4.6 (5 Cổng Chất Lượng + PRD Studio model policy) và thêm §5 (Bản đồ phân công file).
  - `.agents/hooks.json` & `.agents/hooks/ao_hook.py` — thêm `prd-studio-session-start` (`SessionStart`) và mở rộng `SKILL_ROUTES` (`launcher`, `winforms`, `localization`, `dịch`, `release`, `build_patch`, `update`, `apk`, `adb`, `relaunch`, `job object`, `shutdown`, `clean-machine`).
  - `.agents/skills/ao-server-implement/references/protocol_pitfalls.md` (`22,856 B < 24,000 B`) — bổ sung bẫy `#40–#45`.
  - `.agents/skills/ao-mumu-e2e-test/SKILL.md` — cập nhật QA Model Rule sang PRD Studio + thêm Relaunch #2 & Clean-Machine Release Gate.

### 3. Kết quả kiểm chứng
- `plugin.json` & `.agents/hooks.json`: `VALID JSON`.
- `ao_hook.py`: `py_compile OK`; dry-run `session-start` (`injectSteps=1`), `pre-invocation` (`ao-og-research | ao-server-implement | ao-mumu-e2e-test`), `pre-tool` (`deny` cho cả `Caches` và `EN OBB`).
- Live `GetAllPlugins` RPC: xác nhận **`prd-studio`** (`disabled: false`, `isGlobal: true`), `skills: ["prd-studio"]`, `agents: [prd-artist, prd-dev-client, prd-dev-server, prd-fx-sfx, prd-qa-og, prd-tester]`, `rules: [1]`.
- Toàn bộ file rule dưới giới hạn `24,000 B` (`4,509 B` / `9,019 B` / `308 B` / `17,433 B`; `protocol_pitfalls.md` = `22,856 B`).
- **Git:** Chưa `git commit` / `git push` (chờ người dùng yêu cầu).

## 48. Xử Lý Community Bug Report Wave 1 (`1C + W2`, `2A`, `3A-CSV`) & Patch Local `v1.0.1` (`2026-12-28`)

### 1. Nguồn báo lỗi & Phân loại OG
- Google Sheet report (`2` bug người chơi kèm ảnh Gyazo + `2` lỗi phụ EN soi từ ảnh):
  - **Bug #1 (`Wrong weapon icon` — Wilbell cầm gậy nhưng icon kiếm):** `[Xác minh OG]` `20050001` (`コモンロッド` / `Common Rod`, `KANA="読み仮名"`) là item placeholder của NHN mang texture kiếm trùng byte với `20010002` trên cả JP lẫn EN OBB; trong khi `[Thiếu Data OG / Server-Only]` `chara.json` để `MDL.weaponId=0` cho `41/41` nhân vật nên `AlchemyAndShopService.RecruitPlayableCharaLocked` cũ chọn `OrderBy(Df).FirstOrDefault()` gán nhầm `20050001` cho `7/7` Mage Gacha (và gán nhầm `20030021` hệ Earth cho Mimi `5008` vốn là Water, `20040010` Fire cho Catnip `1019` vốn là Wind). **User chốt `1C + W2`**.
  - **Bug #2 (`Complete quest bug` — `[Practice] Gain Head Gear` `200002013` tự `CLEAR` khi nhận):** `[Thiếu Data OG / Server-Only]` Toàn bộ `73` quest `TYPE=5009` (`GET`) không có code server gốc; code hiện tại quét hồi tố `RCK+CON+EQU` trong `StartQuest` (`QuestService.cs`). **User chốt `2A`**.
  - **Lỗi phụ EN (`Ooze RingFilter`, `WheatDelivery`, `Strength 135` đè khung):** `[Xác minh OG]` `APK_SL_7606` (`入手`) và 2 nhãn Quest Board bị dịch nhầm `"Filter"`, `APK_SL_7601` (`納品`) thiếu khoảng trắng đầu, 6 nhãn `つよさ` dịch `"Strength"` tràn khung `mWidth=50..59`. **User chốt `3A` (chỉ sửa `Localization.csv` trước, gom rebuild APK EN đợt sau).**
  - *(Xác minh Quirk OG: icon thanh kiếm nâu nhỏ cạnh `Common Rod` trong `Gear Skill` là do `12_Equipment.png` gốc dùng chung 1 pixel sprite cho `2001/2005/2007`; dấu `./"` trong `CONDITION` là nguyên văn Boltrend EN.)*

### 2. Thay đổi đã triển khai (Đội hình `PRD Studio`, tách bạch sở hữu file)
- **`prd-dev-server` (`Gemini Helium (High)`):**
  - Tạo [CharaStarterWeapon.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/CharaStarterWeapon.csv) (`UTF-8 BOM`, `33` dòng: `28` `W2` chữ ký `1★` `QTY=20` + `5` `W1` fallback theo `WeaponGen`; `CompanionJoin.csv` giữ nguyên `7` nhân vật cốt truyện/sự kiện → phủ `39/39` nhân vật chơi được ngoài Hero).
  - Thêm `RetroactiveGetQuestCheck = 0` trong `config/table/GlobalConfig.csv`, cập nhật `config/README.md` (`49` bảng), `GameConfigModels.cs`, `GameConfigStore.cs`.
  - Cập nhật `AlchemyAndShopService.cs` (`RecruitPlayableCharaLocked` ưu tiên `W2 → W1 → itemMasters` bỏ `20050001` → `DefaultHeroWeaponDf`; `BuyShopComItem` gọi `_quest.TryAdvanceGetConditionsLocked` trả `QST` delta, `Alc` cập nhật khi mở recipe), `QuestService.cs` (guard `RetroactiveGetQuestCheck` ở `StartQuest` + nối chuỗi + thêm `TryAdvanceGetConditionsLocked`), `PlayerStateService.cs`, `AlchemyAndShopEndpoints.cs`.
  - Cập nhật `Suite03`, `Suite05`, `Suite17`, `Suite18`, và bổ sung **`20J` & `20K`** vào `Suite20_ArchitectureAndWalAudit.cs`.
- **`prd-dev-client` (`Gemini Helium (High)`):**
  - Sửa đúng `10` dòng trong `localization/Localization.csv` (`APK_SL_7606=" (Obtain)"`, `APK_SL_7601=" (Deliver)"`, `2×` `入手="Obtain"`, `6×` `つよさ="Power"`), thêm golden verification trong `scripts/build_localization.py`, compile `loc_table.bin` (`247,024 B`, `SHA-256 = 602E6C2F26556C54D2EE69FE74334A7A5B4BF1EBE2251EFA3969E7F6C65A4E3D`). Không chạy `build_patched_apk.py`.
- **`prd-artist` (`Gemini Helium (High)`):**
  - Thêm `force_overrides` trong `scripts/build_tutorial_bundles.py` (`build_icon_bundles`) ghi đè `Icon/Item/icon_item_20050001` (`512×512`, `11,222 B`, `2728cf18...`) & `Icon/Item_S/icon_item_s_20050001` (`128×128`, `7,977 B`, `730cf7be...`) bằng texture gậy xanh `20050018`, CAB riêng biệt, nâng `custom_manifest.json` `versionTag = 20261228153544` (`entries=8226`).

### 3. Patch Local `v1.0.1` & Kiểm chứng (`prd-tester` + `prd-qa-og`)
- **Patch artifact (`--skip-launcher`, chưa `--publish`):** `dist/patches/v1.0.1/AO_Patch_v1.0.1.zip` (**`4,043,383 B` / `3.86 MB`**, `13` entries, `0` `.apk`, `0` `Launcher.exe`, `0` EN bundle blob, `0` blacklisted, `SHA-256 = 124B1DBCE6A55728007D7180FB7FE19AEB23B31F4E054DA7BC85FD5BEFCE9FB0`), `minApkVersion="1.0.0"`, `base_snapshot_v1.0.0.json.gz` nguyên vẹn (`3979E9DE...`).
- **Tầng 1:** `dotnet build 0W/0E`, `SmokeTest PASS=207/207 (61.44s)` (`20J` & `20K` PASS), `verify_bundle PASS (8,226)`, `build_localization --verify 11/11`, `test_hybrid_updater` exit `0`.
- **Tầng 2 (MuMu 12, JP APK, DB cô lập):** Wilbell (`20055011` chổi phép + 3D), Mimi (`20035008` thương thủy + 3D), legacy `20050001` icon gậy xanh cả **Run #1** (`custom:md5(rel)`) & **Relaunch #2** (giữ cache), `200002013` giữ `進行中 0/1` sau khi nhận dù có sẵn `4× 30010003` và `CLEAR` khi mua Shop `102` (`Cole 500,000 → 499,760`, `Ether 501,950 → 502,050`). `audit`: `0 [CATCH-ALL]`, `0` 5xx/Ex/Unity Err, `Frida OK: True`.
- **An toàn:** `ao_private.db` giữ nguyên (`4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`); APK EN/JP giữ nguyên (`87E3CC61...` / `048FDC25...`); chưa `git commit`/`git push`/`--publish`.
- **Lưu ý độ chính xác & phạm vi chưa kiểm:** `FieldService.TryAdvanceGatherQuestLocked` đã được gọi từ `Field`, `Dungeon`, `Battle`, `FairyPick` (đã đối chiếu trực tiếp bởi `prd-qa-og`). `10` chuỗi EN APK chưa có hiệu lực trên client cho đến đợt rebuild `AO_EN_v3.15.3_Offline.apk` tiếp theo (`3A`).

### 4. Kiểm chứng thực tế bổ sung (Clean-Machine Launcher Patch `v1.0.1` & MuMu 12 Live Giả kim `30010003`)
- **Clean-Machine Release `v1.0.0 → v1.0.1`:** Giải nén `AOOfflineServer_Win64_v1.0.zip` sang `%TEMP%\ao_v101_clean_patch_test` → nạp thật `AO_Patch_v1.0.1.zip` qua Release `AOOfflineServer.Launcher.exe --apply-patch-headless` (`FilesApplied=12`, `version.json 1.0.0→1.0.1`, backup DB `data/backups/ao_offline_20261228_230929.db`, `CharaStarterWeapon.csv` `33` dòng, `RetroactiveGetQuestCheck=0`, `custom_manifest.json` `versionTag=20261228153544`). Server Release độc lập (`127.0.0.1:18299`): `/health 200` (`customBundleCount=8226, configTables=49`), `icon_item_s_20050001.dat` `7,977 B` (`md5=70a367fc91587214375ffbd281c32d19`), Gacha `20001` Wilbell → `20055011` (`QTY=20`), `200002013` giữ `STT=3 (0/1)`, `/admin/shutdown` `walLen=0`; `PrintWindow` xác nhận nhãn **`v1.0.1`** sạch seam, `WM_CLOSE` thoát sạch `0` tiến trình sót và xóa ngay thư mục `%TEMP%`.
- **MuMu 12 Live Giả kim `30010003` (`2A`):** Có sẵn `11× 30010003` → nhận `200002013` giữ **`進行中 (0/1)`** → vào màn **調合** chế tạo thật `アカデミーの魔法使い帽` (`AlchemyAlter DF=30010003, ERR=0, QTY=50`) → `Quest2Show(200002013) -> STT=4`, Ether **`500,000 → 499,940`** (`-160 +100`), ticker về `"進行中のクエストはありません。"`, `audit`: `0 [CATCH-ALL]`, `0` 5xx/Ex/Unity Err, `Frida OK: True`.
- **Giới hạn nhỏ:** Patch được nạp qua cờ CLI `--apply-patch-headless` của đúng binary Launcher Release (cùng `PatchService`), chưa bấm hộp thoại File Explorer thủ công; ảnh `launcher_v101_patched_main.png` chụp bằng `PrintWindow` thấy rõ hero canvas + `v1.0.1` nhưng không composite dải nút Dock con; ảnh cuối sau khi chế tạo dừng ở menu `調合` (đã có `Quest2Show -> STT=4` + ticker rỗng + ảnh `CLEAR` ở tab `Side` từ lượt Shop `102`).
- **Phát hành (`origin/Develop` & GitHub Releases):** Đã commit & push `532abf9` lên `origin/Develop` (giữ nguyên `main`), gắn tag `v1.0.0` (`e1841dc`) và `v1.0.1` (`532abf9`), publish `AOOfflineServer v1.0.1` (`Latest`) lên `hoanprd/AOOfflineServer-Updates` (`latest.json` HTTP `200`, `AO_Patch_v1.0.1.zip` `HEAD` HTTP `200` / `4,043,383 B`).

## 49. `/learn` — Cập Nhật `PRD Studio v1.1.0` (`TA-2`, Kiểm Thử Đến Bến & Ranh Giới `Artist` vs `Dev Client`) (`2026-12-28`)

### 1. Quyết định đã chốt (`TA-2`)
1. **Kiểm thử thực tế đến bến trong giới hạn hiệu lực:** Siết Gate #4 (`Clean-Machine, Real Patch & Process Lifecycle`) và Gate #5 (`Exhaustive Real-World Verification & Honest Reporting`) — bắt buộc chạy đúng thao tác UI người chơi báo và nạp thử thật `AO_Patch_*.zip` trên bản nền `%TEMP%` sạch; cấm dùng *"Phạm vi chưa kiểm"* để né bài test khả thi.
2. **Đổi tên `prd-fx-sfx` → `prd-tech-artist` (`PRD Technical Artist`, thuần Tech-Art theo `TA-2`):** Xóa `prd-fx-sfx.md`, tạo `prd-tech-artist.md` (`Effect/Particle`, `fx_aura_*`, VFX shaders/materials, `--only fx`). Chuyển toàn bộ **Audio/Voice/BGM/SFX (`Sound/Vo/ADV/*`, `BGM`, `SE`, `--only voice,bgm`)** sang **`prd-dev-client`**.
3. **Tách rạch ròi `prd-artist` vs `prd-dev-client`:** `prd-artist` **chỉ** tạo/chỉnh sửa/đóng gói UI art asset tĩnh & texture (`Icon/*`, `Banner/*`, ảnh nền/splash `UI_Field_Title`, `Launcher/Assets/*`, `--only icon,chara_icon,texture,still`). Mọi điều chỉnh UI hiển thị trên client (Unity/NGUI layout, label/prefab text, wrapping) **và toàn bộ WinForms Launcher UI/Controls/Theme/GDI+ (`MainForm*.cs`, `Controls/`, `Theme/`, `*Dialog.cs`, `AtelierHeroCanvas.cs`)** chuyển sang **`prd-dev-client`**.

### 2. Danh mục 12 file đã cập nhật
- **Global Plugin (`C:\Users\DELL\.gemini\config\plugins\prd-studio\`):** `plugin.json` (`1.0.0 → 1.1.0`), `rules/AGENTS.md`, `skills/prd-studio/SKILL.md`, xóa `agents/prd-fx-sfx.md`, tạo `agents/prd-tech-artist.md`, cập nhật `agents/prd-artist.md`, `agents/prd-dev-client.md`, `agents/prd-tester.md`.
- **Global Rule:** `C:\Users\DELL\.gemini\config\plugins\global-rules\rules\AGENTS.md` (§2, §4).
- **Workspace `AOPrivateServer`:** `AGENTS.md` (§4.6, §5), `.agents/hooks/ao_hook.py` (`handle_session_start`), `.agents/skills/ao-mumu-e2e-test/SKILL.md` (chưa `git commit`/`git push`).



## 50. `/learn` — Nâng Cấp `PRD Online Game Studio v2.0.0` (`N1 + G1 + M1 + S1`, Thêm Game Designer) (`2026-12-29`)

### 1. Quyết định đã chốt (`N1 + G1 + M1 + S1`)
1. **Đổi tên & cách ly Namespace Đa-Studio (`N1 + S1`):** Chuyển `prd-studio v1.1.0` → **`prd-online-game-studio v2.0.0`** (`displayName: "PRD Online Game Studio"`, slash command **`/prd-online-studio`**), 7 agent cố định mang prefix **`prd-online-*`** (`≤ 22` ký tự, tránh đụng `prd-casual-*` tương lai và tránh nhầm `og`), xóa thư mục plugin cũ `prd-studio/`. `rules/AGENTS.md` giữ gọn với **Scope Guardrail** chỉ áp dụng cho game Online / Client-Server.
2. **Bổ sung `Game Designer` (`prd-online-gd`, `G1`):** Sở hữu phân tích sâu 5+3 nguồn OG (`re_lookup.py`), thiết kế hệ thống/CSV, kiểm Quirk APK/NGUI buffer và xuất **GDD / Spec Contract + bảng `AC-01..AC-n`**. Khóa quyền ghi **`docs/gdd/*.md`** duy nhất (cấm sửa code/CSV/config/script/bundle/DB). Đóng vai trò cầu nối `PM → GD → Dev/Art/Tech-Art → Tester → QA`.
3. **Tái cấu trúc `prd-online-qa` (read-only) & Chính sách Model (`M1`):** `prd-online-qa` không còn phải đào sâu lại 5+3 nguồn OG; tập trung đối chiếu chéo **`GDD đã duyệt ↔ Diff của Dev ↔ Bằng chứng thực tế của Tester`** (chỉ spot-check OG khi thấy mâu thuẫn Spec). Model: **`prd-online-gd` + `prd-online-qa`** = **`Gemini Neon (<Effort>)`**; 5 vai trò thực thi (`prd-online-dev-server`, `prd-online-dev-client`, `prd-online-artist`, `prd-online-tech-artist`, `prd-online-tester`) = **`Gemini Helium (<Effort>)`**.
4. **Kế thừa trọn vẹn `v1.1.0`:** Giữ nguyên `TA-2` (`prd-online-tech-artist` thuần FX/VFX/shader, `prd-online-artist` chỉ static UI art/texture, `prd-online-dev-client` lo toàn bộ UI hiển thị client/Launcher GDI+ & Audio) và cổng **Exhaustive Real-World First** của `prd-online-tester`.

### 2. Danh mục file đã cập nhật / tạo / xóa
- **Global Plugin mới (`C:\Users\DELL\.gemini\config\plugins\prd-online-game-studio\`):** `plugin.json` (`2.0.0`), `rules/AGENTS.md`, `skills/prd-online-studio/SKILL.md` (gồm playbook 9 bước + template GDD/AC), và 7 agents (`prd-online-gd.md`, `prd-online-qa.md`, `prd-online-dev-server.md`, `prd-online-dev-client.md`, `prd-online-artist.md`, `prd-online-tech-artist.md`, `prd-online-tester.md`).
- **Xóa:** `C:\Users\DELL\.gemini\config\plugins\prd-studio\`.
- **Global Rules:** `C:\Users\DELL\.gemini\config\AGENTS.md`, `C:\Users\DELL\.gemini\config\plugins\global-rules\rules\AGENTS.md` (§2, §3, §4).
- **Workspace `AOPrivateServer`:** `AGENTS.md` (§4.6, §5), `.agents/hooks/ao_hook.py` (`handle_session_start` + regex `gdd|game design|thiết kế hệ thống`), `.agents/skills/ao-mumu-e2e-test/SKILL.md`, `.agents/skills/ao-og-research/SKILL.md`, `HANDOFF.md`, `docs/session_report.md` *(đã commit & push lên `origin/Develop`)*.


## 51. Khắc Phục Softlock Main Quest Chương 6 (Bergamot) — Bộ Ba Metal Puni (`3112` / `3119` / `3111`), 1-DMG & Drop `10330002` (`2026-12-29`)

### 1. Chẩn đoán 4 Nguyên nhân Gốc & GDD (`prd-online-gd`, `v1.2 — Approved`)
- **GDD:** [docs/gdd/ch6_silver_puni_spawn_drop.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/ch6_silver_puni_spawn_drop.md) (`AC-01..AC-10`).
- **Quyết định `[Thiếu Data OG / Server-Only]` đã user chốt:** **`F-A`** (`100%` Albus `12024/12025`, `Lv5` solo), **`D-A @ 35%`** (7 dungeon `PartsProcedural`: `1–10F→3112 / 11–20F→3119 / 21F+→3111`, `Max=1`), **`R-A`** (`ForceRareChest=1`, `100%` `10330002`/`10330003`), **`E-A`** (`KD=[]` strict OG → `0` EXP/Ether/Drop + `KILL=1`) + 3 Guardrails `(a/b/c)`.
- **4 Root Causes:** (1) `FieldEnemyZone.csv` dòng 5 tắt cứng `3112` (`Disabled=1`) do hiểu nhầm là Gold Puni; (2) `DungeonAndVillageService.cs` ghi đè neo Puni hiếm gốc (`2000`/`2004`/`2005`) bằng `normalPool`; (3) `BattleService.cs:210` ép `HP = Math.Max(10, ...)` lệch OG `HP=4`; (4) thiếu `3119` trong `EnemyDropPool.csv`, thiếu `3119|3111` trong `ForceSoloEnemyDfs`, `RollChestTier` hardcode `3112`, `KD=[]` fallback ăn loot oan, và `FieldSessions.KilledEnemies` chạy cả khi `isDungeon == true`.
- **Xác minh OG native APK:** `Skill 9002` (`eONE_DAMAGE = 0x89`) + `SDEF/MDEF=9999` chạy native trên client APK (Poison/Burn bỏ qua); `Skill 6001` (`eESCAPE = 4`, `effectValue = 3.0`) chạy native; `enemy031_11/12/19.dat` & `icon_item(_s)_{10330002,10330003,10950004}.dat` đủ 100% → `0` sửa Client/Bundle/Art/VFX.

### 2. Thay đổi đã triển khai (`prd-online-dev-server` — 17 file đúng phạm vi)
- **Config / Docs (7 file):** `FieldEnemyZone.csv` (`+SpawnChancePct`, mở `3112` `12024..12025` `Lv5` solo `100%`), `DungeonAnchorAlias.csv` (`+6` neo `RareEnemyAnchor`), `DungeonFloorRule.csv` (`+RareEnemyDF,RareSpawnChancePct,RareMaxPerFloor` cho 7 dungeon `PartsProcedural`), `EnemyDropPool.csv` (`+3119 → 100% 10330002`), `GlobalConfig.csv` (`ForceSoloEnemyDfs = 3112|3119|3111|1003112`), `EnumReference.csv`, `config/README.md`.
- **Server C# (7 file):** `GameConfigEnums.cs` (`RareEnemyAnchor = 5`), `GameConfigModels.cs`, `GameConfigStore.cs`, `PlayerStateModels.cs` (`HiddenByChanceEnemies`, `ChanceRolled`), `FieldService.cs` (roll 1 lần dưới `lock (fs)` chống desync), `DungeonAndVillageService.cs` (Guardrail `b`: 5 dungeon có neo chỉ spawn trên neo OG, `20001`/`70002` fallback thay tối đa 1 slot thường), `BattleService.cs` (`HP = Math.Max(1,...)`, Guardrail `a` loại `ForceSoloEnemyDfs` khỏi companion, `RollChestTier`, Guardrail `c` strict OG `KD=[]`, cô lập `!session.IsDungeon`).
- **SmokeTest (3 file):** `Suite03_CsvConfigAndReload.cs` (`17 → 23`), `Suite10b_Phase2PostTestFixes.cs` (`10001 2F` `POS==2000`), `Suite20_ArchitectureAndWalAudit.cs` (thêm `20L` & `20M`).

### 3. Kiểm chứng & Nghiệm thu (`prd-online-tester` + `prd-online-qa` — `PASS WITH MINOR NOTES`)
- **Tier 1:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); `AOOfflineServer.SmokeTest` **`PASS=209, FAIL=0` (`63.64s`/`73.80s`)**, `CatchAllCount=0`; `6/6` CSV UTF-8 BOM sạch, `0` unquoted comma.
- **Tier 2 Live MuMu Player 12 (DB cô lập `ch6_e2e.db`, 9/9 PNG proofs tại `<artifact>/ch6_silver_puni_proofs/`):**
  - `01_albus_field_silver_puni.png` (`Lv5 ぷにぷに？` chrome silver tại `POS=12024`), `02_combat_1dmg_silver_puni.png` (sát thương `1`, HP `3/4`), `03_drop_puniball_result.png` (`ぷに玉？` 3★, `Q62`).
  - `04b_dungeon_10001_6f_map_silver_puni.png`, `04_dungeon_10001_6f_silver_puni.png`, `04c_dungeon_10001_6f_drop_result.png` (`10001 6F` Flow `9`, `Lv11 ぷにぷに？` 1-DMG rớt `ぷに玉？`, `Q64`). *(Xác minh `dungeonInfo.json`: `10001 1F/2F` Flows `4/5` gốc không đặt neo `POS=2000`; `3F–35F` Flows `1/2/3/8/9` mang `5` neo.)*
  - `05_craft_magic_book.png` (`調合` `10950004` `魔法の書`, `QTY=32`), `06a_mq_06_020_adv.png` (`MQ_06_020` ADV), `06_ch6_bergamot_clear.png` (`世界へのはばたき2` `Quest CLEAR`, DB `100006002 STT=4, CLR=1`).
- **Audit & An toàn:** `server_combined.log` (`918` dòng): `0` Catch-All/404/5xx/asset-miss/exception/ERR; Dev DB `ao_private.db` giữ nguyên (`SHA-256 = 4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`).
- **Phát hiện non-blocking / Out-of-scope:** `7` NRE `Game_Chara_BA_Base+<AnimLoad>` xuất hiện ở cả `7/7` trận (gồm cả `5/5` trận thường, pre-existing); `ActiveDungeon` `dspot.KILL=1` (`BattleService.cs:683–688`) có thể guard thêm `(!hasSession || session!.IsDungeon)` cho đối xứng; **`10120001` `竹` (*Bamboo*)** thiếu nguồn lặp lại (Side Ch.34/36, Commission Ch.37) tách ticket riêng; chưa `git commit`/`git push`/build patch `v1.0.2`.

## 52. Community Bugfix Wave 2 — Sheet No.3/5/6, Sibling Gacha `lot/P` & LAN BOM (`3A + L-A + P-A`) (`2026-12-30`)

### 1. Chẩn đoán Nguyên nhân Gốc & GDD (`prd-online-gd`, `v1.0 — Approved`)
- **GDD:** [docs/gdd/community_bugfix_wave2.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/community_bugfix_wave2.md) (`AC-01..AC-12`). Quyết định user chốt: **`3A + L-A + P-A`**.
- **Sheet No.3 (Boss Quest đè quái thường — `3A`):** Quét 73 `SpawnList_*.txt` gốc xác nhận 3 cặp trùng `0.00m` X/Z (Area 1 `100003003`↔`12026` `(709,1170)`, Area 3 `200013007`↔`20030` `(100,41)` và `200016008`↔`20023` `(-230,450)`). Client `Game_Spawner_Manager__SetSpawnerNO` không tự ẩn spot trùng; giải pháp server-side `QuestBossOverlapHideRadius = 5.0` giữ nguyên `SpawnList_*.txt`.
- **Sheet No.5 (Treasure Hunt đơ UI & Sibling `lot/P` — `L-A.1`):** (1) `APIBase__GetActionName` tách `APIComHuntMemberChoose` → `/com/hunt/member/Choose` nhưng server chỉ map `/MemberChoose`, rơi Catch-All `API=null` gây NRE `TreasurePartyEdit___DecideMember_m__6` giữ cứng `TouchBlockCollision`; (2) `UI_Treasure_Root.prefab` có `5` ô (`Member_Bar`/`Icon_Face_set`, khớp `form.NO == index + 1`) nhưng `TreasureService` cắt cứng `4` và đánh lại `NO = idx + 1`; (3) audit 285 API phát hiện thêm sibling `APIHomeShopGachaLotP` → `/home/shop/gacha/lot/P` chưa được map.
- **Sheet No.6 (Launcher Scan trùng thiết bị — `L-A.2`):** MuMu Player 12 (`MuMuVMMHeadless`) mở đồng thời nhiều cổng alias (`16416`/`7555`/`5557` + `emulator-5556`) trong khi `DiscoverDevicesAsync` chỉ `.Distinct()` chuỗi serial.
- **LAN Mobile `ao_server_url.txt` UTF-8 BOM (`L-A.3`):** `UniversalEmulatorService.cs:446` dùng `Encoding.UTF8` xuất BOM `EF BB BF`, trong khi Java `String.trim()` ở `AoUrlRewriter.java` không cắt `\uFEFF` → rớt âm thầm về `127.0.0.1:18180` đòi ADB.

### 2. Thay đổi đã triển khai (`14` file sửa + `1` GDD mới — `0` file Overlap)
- **`prd-online-dev-server` (12 file):** `config/table/GlobalConfig.csv` (`+QuestBossOverlapHideRadius=5.0`), `config/README.md`, `GameConfigModels.cs`, `GameConfigStore.cs`, `PlayerStateStore.cs` (`EnemySpotCoords` + dọn ở `ClearVolatileFieldCaches()`), `FieldService.cs` (`replacedQuestPosSet` + lọc `POS < 100_000_000` quanh Quest Boss `KILL == 0` khi `key != 90`), `TreasureHuntEndpoints.cs` (`/com/hunt/member/Choose` + `/MemberChoose`), `AlchemyAndShopEndpoints.cs` (`/home/shop/gacha/lot/P` + `/LotP`), `TreasureService.cs` (`MaxHuntMembers = 5`, two-pass `NormalizeFormation` bảo toàn `NO` gốc `1..5`), `UniversalEmulatorService.cs` (`boot_id`→`android_id`→`ro.serialno`, `DeduplicateDevices` 7 bậc ưu tiên + `adb disconnect` alias `127.0.0.1:*`, `new UTF8Encoding(false)`), `Suite05_Chapter3DailyAndTreasure.cs`, `Suite20_ArchitectureAndWalAudit.cs` (`+20N`, `+20O`).
- **`prd-online-dev-client` (2 file):** `src/AOOfflineServer.Launcher/MainForm.DialogsAndCapture.cs` (`ClientSize=S(560)×S(364)`, `MaximumSize=S(520)`, gợi ý Wi-Fi `'▶ Server'`), `scripts/apk_patch_src/AoUrlRewriter.java` (vòng cắt `\uFEFF`, **source-only**).

### 3. Kiểm chứng & Nghiệm thu (`prd-online-tester` + `prd-online-qa` — `PASS WITH MINOR NOTES`, `12/12` AC)
- **Tier 1:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); `AOOfflineServer.SmokeTest` **`PASS=211, FAIL=0` (`67.86s`/`69.55s`)**, `CatchAllCount=0`; `GlobalConfig.csv` UTF-8 BOM sạch (`4` cột × `133` dòng); `javac --release 8` (`6/6` `BomCheck` PASS).
- **Tier 2A (Launcher Live trên MuMu VM #1):** Pre-connect `16416`/`7555`/`5557` + `emulator-5556` → **Scan #1, #2, #3 đều trả `Count=1` (`127.0.0.1:16416`)**; `ao_server_url.txt` kéo về raw `26 B` **`68 74 74 70 ...` (`0` BOM)** rồi xóa sạch; `00_launcher_lan_dialog.png` (live DPI `120`, dư `97px`) `'▶ Server'` sắc nét, `0` clipping.
- **Tier 2B (Live MuMu E2E — DB cô lập `wave2_e2e.db`, `wave2_bugfix_proofs/`):** `01_ch3_boss_no_overlap.png` (Boss `100003003` đứng độc lập tại `白蓮池`, `12026` đã ẩn, `ENS=25`); `02_treasure_sparse_slots.png` (`NO=2` thưa), `03_treasure_5_members.png` (tay `5/5`), `04_treasure_auto_recommend_5.png` (`Recommend 5/5`, `28%`), `05b_treasure_5_exp_result.png` (`超成功`, 5 nhân vật 3D & 5 thanh EXP), `06_academy_after_treasure_no_freeze.png` (Quest Board `目覚めぬ少女3`, `0` freeze). `server.log` (`299` dòng): `5× /com/hunt/member/Choose ERR=0`, `0` Catch-All/404/5xx/asset-miss/ERR.
- **Nguyên vẹn (`P-A`, 4/4 SHA-256 không đổi):** Dev DB `4339470D...`, Baseline `3979E9DE...`, JP APK `048FDC25...`, EN APK `87E3CC61...`. Chưa build `AO_Patch_v1.0.2.zip`, chưa rebuild APK, chưa `git commit`/`git push`.
- **Minor notes (non-blocking):** `NormalizeFormation` 2 lượt tự xếp `NO` trùng/ngoài `[1..5]` vào ô trống thấp nhất (an toàn hơn prose GDD §3.3 — đề xuất đồng bộ câu chữ nếu sửa GDD); pre-existing `AnimLoad` NRE ở trận Puni thường `12022`; icon vé `DF=55` hơi nhỏ/mosaic ngoài phạm vi Wave 2; chưa lưu `.txt` log riêng của Scan #1–#3/hex trong `wave2_bugfix_proofs/`.

### 4. Bản vá bổ sung Treasure Hunt Idle `LEFTTM = durSec` (Scale S, `2026-12-30`)
- **Nguyên nhân (`exportAOJP.c`):** `TreasureDialogDepartureConfirm__OnNext` mở `TreasureDialogImmidiate__Init` đọc thẳng `HuntInfo.LEFTTM` (không tự chép từ `TM` như `TreasureResult__OnRetry`), nên khi server trả `LEFTTM = 0` ở trạng thái `Idle (0)`, popup `即帰還` ngay lúc xuất phát hiển thị nhầm `00:00` và `0 Cole / 0 Vé` dù `StartHunt` vẫn trừ đủ theo `durSec`. `TreasureTargetInfoBase_RemainTime__Init` và `TreasureTargetInfoBase_Formation__Init` đều bỏ qua `LEFTTM` khi `STS == 0`.
- **Thay đổi (2 file, giữ nguyên `TreasureHuntCatalog.csv` & `GlobalConfig.csv` với mức `1 Cole / 10 phút`):**
  - `src/AOOfflineServer/Game/Services/TreasureService.cs` (`BuildHuntInfoLocked`, line 319): thêm `(int)AoHuntStatus.Idle => durSec,` (giữ nguyên `BuildIdleSlotHuntInfo` tại `TM=0, LEFTTM=0`).
  - `tests/AOOfflineServer.SmokeTest/Suites/Suite05_Chapter3DailyAndTreasure.cs` (Phase `5C`): thêm assertion `LEFTTM == TM` trên `Summary`/`Recommend`/`member/Choose`/`Start`, giữ `0` trên slot rỗng `Status`, và kiểm Cole-skip tuyến `101` (`600s` → `-1 Cole`, `50155 -> 50154`).
- **Kiểm chứng (`prd-online-tester` + PM soi ảnh PNG):**
  - **Tier 1:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); `AOOfflineServer.SmokeTest` **`PASS=211, FAIL=0` (`59.40s`)**, `CatchAllCount=0`, `5C` PASS (`sumLeftTmOk=True`, `cole=50155->50154(exp-1)`).
  - **Tier 2 (Live MuMu VM #1, DB cô lập `lefttm_e2e.db`, tuyến `201` `30p = 1800s`, `treasure_lefttm_proofs/01..06`):** `01_treasure_idle_routes.png` (không rò đếm ngược ở Idle), `02_immediate_dialog_from_confirm.png` (`残り時間=00:30`, `即帰還=3 Cole`, `帰還チケット=1 (5)`), `03_payment_confirm_cole.png` (`消費=3 Cole`), `04_immediate_result.png` (`成功`, `+180 Ether`, `5/5` EXP, Cole `5,000 → 4,997`, Ether `25,000 → 25,090`), `05_running_wait_and_skip.png` (wait hunt `STS=1` đếm ngược & mid-hunt skip `00:30 / 3 Cole / 1 Vé`), `06_academy_after_close.png` (ticket skip `5 → 4`, `4,997 Cole`, `25,180 Ether`, `0` freeze). `ao_e2e.py audit`: `AUDIT_EXIT=0` (`140` dòng server, `0` lỗi/Catch-All/404/5xx/asset-miss/ERR). Dev DB `ao_private.db` giữ nguyên (`4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`). Chưa commit/push/build patch `v1.0.2`.

### 5. Pre-`v1.0.2` Cross-Team Audit & 5 bản vá `P1-1..P1-5` (`QA: GO FOR v1.0.2`, `2026-12-30`)
- **Phạm vi audit:** Toàn bộ `git diff v1.0.1` (`33` file + `docs/gdd/community_bugfix_wave2.md`), gồm `GD` (`284/284` OG API = `0` route lệch), `Dev Server`, `Dev Client` (`minApkVersion="1.0.0"`), `Tester` (dry-run tích lũy `%TEMP%` `50.13 MB` Path A & Path B) và `QA`. Vòng 1 phát hiện **`0 × P0, 5 × P1, 10 × P2`** (`OPS-1`: phát hành qua GitHub Releases vì > 10 MB Discord).
- **5 bản vá `P1` đã triển khai (`8` file, chưa đụng `P2`):**
  1. **`P1-1` (`Program.cs`, `MainForm.cs`, `PatchService.cs`):** Reset `Environment.CurrentDirectory = appRoot` trước `CleanupStaging` (retry `5×250ms`), đặt `cmd.exe` `WorkingDirectory = appRoot`, thêm `/D "{appRoot}"` cho lệnh relaunch `start ""` (sửa triệt để lỗi khóa thư mục `_patch_staging\` khi tự cập nhật Launcher từ `v1.0.0`/`v1.0.1`).
  2. **`P1-2` (`PatchService.cs`):** Đảo bước staging `.new`/`.cmd` lên trước `WriteInstalledVersion` và đăng ký `server/version.json` + `.new`/`.cmd` vào `appliedCopies` rollback journal.
  3. **`P1-3` (`MainForm.ServerAndEmulator.cs`, `UniversalEmulatorService.cs`):** Truyền `protectedSerial: _activeGameSerial` (`priority = 0` + skip `adb disconnect`) để `Scan` không làm rớt game đang chạy trên alias.
  4. **`P1-4` (`UniversalEmulatorService.cs`):** Mở `ComputeDeviceIdentity` `public static` và siết `IsUsable` loại `< 4` ký tự, whitespace, `"null"/"unknown"/"none"/"emulator"/"localhost"/"error*"`, dummy hex (`0123456789abcdef`, `0000000000000000`, `1234567890abcdef`), và all-zero.
  5. **`P1-5` (`BattleService.cs:683`, `FieldService.cs`, `Suite20` `20P`):** Guard `(!hasSession || session!.IsDungeon)` và `ActiveDungeon.TryRemove` ở `CreateRoom`/`OnEnterField` (`!isReload`).
- **Kiểm chứng & Nghiệm thu (`prd-online-tester` + `prd-online-qa` — **`GO FOR v1.0.2`**, `g1..g5 = PASS`):**
  - `dotnet build AOOfflineServer.sln --no-restore`: `0W/0E`; `AOOfflineServer.SmokeTest`: **`PASS=212, FAIL=0` (`85.42s`)**, `CatchAllCount=0`, `20P` PASS (`clrCreate=True, clrEnter=True, dspotKill=0`).
  - `python scripts/test_hybrid_updater.py`: exit `0`; DLL unit harness (`P1-3`/`P1-4`): **`31/31` PASS** (`TOTAL_FAILS=0`).
  - **Real non-skip self-swap `v1.0.0 → v1.0.2` (`AO_SKIP_POST_SWAP_RELAUNCH` bỏ trống):** `AO_Patch_v1.0.2.zip` (`50.13 MB`, `18` file, `0` blacklist, `includesLauncher=true`, Launcher SHA `5ACFFCD3...`) → GUI `v1.0.2` tự relaunch (PID `3484`), **`_patch_staging` = `False`**, `.bak` = `False`, `version.json = 1.0.2`, `WM_CLOSE` → `EXIT_CODE=0`, `LEFTOVER_COUNT=0`, `%TEMP%` xóa sạch.
  - `4/4` SHA-256 bảo vệ không đổi (`ao_private.db`, `base_snapshot_v1.0.0.json.gz`, JP APK, EN APK). Chưa `git commit`/`git push`, chưa ghi `dist/patches/v1.0.2/`.
- **Bổ sung 5 mục `P2` Nhóm A (`P2-1, P2-2, P2-3, P2-7, P2-10`, `2026-12-30`):**
  - `P2-1`: Đồng bộ [community_bugfix_wave2.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/community_bugfix_wave2.md) lên `v1.1` (hai lượt `NormalizeFormation` + `Idle LEFTTM = durSec`).
  - `P2-2`: `TreasureService.StartHunt` dùng `previewSlot`/`membersToUse` cục bộ, chỉ gán `slot.HuntId`/`slot.Members` sau khi qua `JCND`, `DepWealth` và `TrySpendInstantCostLocked`.
  - `P2-3`: Thêm `ResolveInstantCostUnitSeconds` dùng chung trong `BuildHuntInfoLocked` & `TrySpendInstantCostLocked` (đồng bộ `DF=55` theo `scaledDurSec` khi `TreasureTimeScale > 1.0`).
  - `P2-7`: `AoUrlRewriter.java` (source-only) chuyển check `http://`/`https://` sang `Locale.ROOT` lowercase, cắt `/`, chặn host rỗng hoặc chứa khoảng trắng/tab.
  - `P2-10`: Xóa ví dụ `D:\OT\csv_2\csv\table` tại `config/README.md:3`.
  - **Kiểm chứng (`prd-online-tester`):** `dotnet build 0W/0E`, **`SmokeTest PASS=212, FAIL=0` (`67.12s`)**, `CatchAllCount=0`, `javac --release 8` exit `0` + JVM unit harness **`9/9` PASS**, `4/4` SHA-256 bảo vệ giữ nguyên. *(5 mục `P2` Nhóm B giữ dời sang `v1.0.3+`; chưa đóng gói/phát hành `v1.0.2`.)*

## 53. Community Bugfix Wave 3 — Gacha Dup `×10`, 4 Dụng cụ Tiên Tab 2, `ItemReference.csv` & Auto-Fill `ShopCatalog.csv` (`1A + 2A + 3A`) (`2026-12-31`)

### 1. Bối cảnh OG & GDD (`prd-online-gd`, `v1.1 — Approved`)
- **GDD:** [docs/gdd/community_bugfix_wave3_gacha_shop_itemref.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/community_bugfix_wave3_gacha_shop_itemref.md) (`AC-01..AC-10`). Quyết định user chốt: **`1A + 2A + 3A`** (gộp chung `v1.0.2`, chưa commit/push/tag/build `dist/patches/v1.0.2/`).
- **Xác minh OG:**
  - `1A`: `Dir_Gacha.unity` (`Iten_Num_Lab mText="×10"`, `CandyNumLab mText="×100"`, `ShrinkContent` không tràn chữ); `master/chara.json GROW` (`7` nhân vật cốt truyện `[10×7]`, `33` Gacha `[2,6,10,10,10,10,10]` nhưng khởi điểm `GRD=3..5` → mỗi mốc đột phá cần `10` viên); `GameUtil__GetNeedLimitBreakCount` fallback `return 10`.
  - `2A`: Toàn bộ `1,568` item chỉ có đúng `4` vật phẩm `CATEG=15` (`10440002`, `10460002`, `10470001`, `10510001`), tất cả đều `RSP=[]` (không chế tạo được). `master/shop.json` chỉ chứa 12 Tab, cả Shop Học viện & Làng dùng chung `ShopManager`.
  - `3A`: Wealth `55` (`即帰還チケット`) có tên EN chuẩn là `"Recall Ticket"` trong `Localization.csv`; `LoadSnapshotStrict` nạp tường minh theo tên (`LoadedTableCount=49`) nên `ItemReference.csv` không ảnh hưởng startup/JSON compile.

### 2. Thay đổi đã triển khai (`17` file sửa + `3` file mới)
- **`prd-online-dev-server` (Server/CSV/Tool/SmokeTest — `17` file):**
  - `config/table/GlobalConfig.csv` (`Economy,GachaDuplicateCandyCount = 10`) & `src/AOOfflineServer/Config/GameConfigModels.cs` (default `= 10`).
  - `config/table/ShopCatalog.csv`: giữ `204` (`10510001`), chuyển `402` (`10440002`, giữ `ShopDF=402`) từ `CategNo=4 → 2` (Tab 4 còn `401, 403..406`), thêm `205` (`10460002 妖精のつりざお`) và `206` (`10470001 妖精の軍手`) tại `CategNo=2` (`200 Cole, QTY=50, QUA=3, Limit=None`), cập nhật chú thích auto-fill ở header dòng 2.
  - `scripts/generate_item_reference.py` (NEW, portable qua `_ao_paths.py`, `0` drive path) → `config/table/ItemReference.csv` (NEW, `287,779 B`, `UTF-8 BOM + CRLF`, `1,695` dòng = `1,568 Item + 127 Wealth`, `0` duplicate `(Kind,DF)`).
  - `GameConfigEnums.cs` (`+BuffItem = 14`, `+ExploreTool = 15`), `config/table/EnumReference.csv` (sửa `12`, thêm `14/15`), `config/README.md`.
  - `GameConfigStore.cs`: watcher bỏ qua `*Reference.csv`; `LoadShopCatalog` đổi default `QtExp` `-1` và suy luận `RewardKind` khi trống.
  - `LocalizationStore.cs` (`+TryT`, chỉ trả `true` khi `IsEnglish && !empty En`), `PlayerStateModels.cs` (`ItemMasterData` `+Kana/+Desc`, `+WealthMasterData`), `IMasterDataRepository.cs` / `MasterDataRepository.cs` (`+GetWealthMasterLookup()`), `AlchemyAndShopService.cs` (`ToShopItemData` auto-fill `Icon/Name/Kana/Desc` từ MasterData + `MST_item_*`/`MST_wealth_*` ở cả `CSV` lẫn `BIN`, bảo toàn `403/404/533..537`).
  - `SmokeTest`: `Suite03_CsvConfigAndReload.cs` (`3A`, `3G` watcher ignore, `3H` auto-fill `JP-CSV`/`EN-CSV`/`EN-BIN` + `Qty=80 → QUA=7`), `Suite09_Phase1Economy.cs` (`badShopIcons` `x.Icon > 0`, `9A-1` Tab 2/4, `9A-3` mua `205/206` & Field `Pick`, `9B-3` `WTH=10`, `9B-3b` 10-pull new+dup `+90` & all-dup `+100`), `Suite17_Localization.cs` (`17C` `205/206`, `17D` BIN-only `MST_item_10470001`/`MST_wealth_55`).
- **`prd-online-dev-client` (`Localization` — `3` file):**
  - `localization/Localization.csv` (`+SRV_SHOP_ITEM_205/206_{NAME,DESC}`, `86,462` dòng, `UTF-8 BOM`).
  - `scripts/build_localization.py`: đưa `MST_item_*_DESC` + `MST_wealth_*_DESC` vào `loc_table.bin`, thêm `--only-table`, thêm Invariant 11 guards `205/206` & kiểm `MST_item_10470001_DESC`/`MST_wealth_55_DESC`.
  - `localization/compiled/loc_table.bin` (gitignored): **`334,400 B` / `9,633` runtime keys** (`0` diff ở `bundles/en/` và `banners/en/`).

### 3. Kiểm chứng & Nghiệm thu (`prd-online-tester` + `prd-online-qa` — **`GO`**, `0 × P0, 0 × P1`)
- **Tier 1 (QA re-run độc lập):** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); `AOOfflineServer.SmokeTest` **`PASS=217, FAIL=0` (`86.92s`)**, `CatchAllCount=0`; `build_localization.py --verify` **`[VERIFY PASS]`** (`86,462` rows, `empty_EN=0`, `9,633` keys, `1,601` manifest entries); `verify_bundle.py --manifest --check-known` (`8,226` PASS); `test_hybrid_updater.py` exit `0`.
- **Tier 2 Live MuMu E2E (DB clone cô lập, `7/7` PNG duyệt trực tiếp tại `<artifact>/wave3_gacha_shop_proofs/`):**
  - `01_gacha_dup_x10.png`: 10-pull Banner `20001` nổ **5 chara dup**, hiện sắc nét **`×10`**, DB cộng `{8:+10, 72:+10, 14:+10, 35:+10, 70:+10}`.
  - `02b_shop_tab2_scrolled.png` / `02c_shop_tab4_no_402.png`: Tab `2 アイテム` đủ `4/4` Dụng cụ Tiên; Tab `4 パック` sạch `402` (5 mục).
  - `03b_shop_buy_2.png` / `03_shop_buy_gloves_ok.png`: mua UI `205` (`10460002`) & `206` (`10470001`), `-200 Cole` mỗi món (`CATEG=15, QTY=50, QUA=3`).
  - `04_field_gloves_equipped.png` / `04_field_gather_gloves.png`: Albus `PP=11006` dùng `妖精の軍手` (`US=1962`), badge `3 → 2`, rớt `4` nguyên liệu.
  - `ao_e2e.py audit` (`server.log` `990` dòng + `logcat*.txt`): **`AUDIT_EXIT=0`**, `0` Catch-All/404/5xx/Exception/asset-miss.
- **Dry-run `v1.0.2` cumulative patch (`%TEMP%`, đã xóa):** `AO_Patch_v1.0.2.zip` **`50.29 MB` (`20` files, `includesLauncher=True`, `0` blacklist, `0` hardcoded dev paths, `0` Wave-3 EN bundle diff)**; `dist/patches/` vẫn chỉ có `v1.0.0`/`v1.0.1`. `4/4` SHA-256 bảo vệ không đổi (`ao_private.db`, `base_snapshot_v1.0.0.json.gz`, JP APK, EN APK).
- **2 ghi chú P2 nhỏ (non-blocking):** `build_localization.py` chưa có assert `has_cjk` riêng từng dòng cho `205_DESC`/`206_DESC` (global `empty_EN=0` & QA đã kiểm trực tiếp `loc_table.bin` sạch EN); `AlchemyAndShopService.cs:1159` fallback cuối cho ID không tồn tại dùng `$"Shop {e.ShopDf}"` thay vì `$"Item #{e.ItemDf}"`. Chưa commit/push/đóng gói/phát hành `v1.0.2`.

## 54. Community Bugfix Wave 4 — Ch.7 `ARA.DF` Area Scoping & Restart Persistence, Gacha `LVCAP` + `10★/Lv100` Limit Break, Launcher `dumpsys` Activity Guard (`7A + 8A + 9A + No.10 + P-A`) (`2026-12-31`)

### 1. Bối cảnh OG, Quyết định Chốt & GDD (`prd-online-gd`, `v1.1 — Approved`)
- **GDD:** [docs/gdd/community_bugfix_wave4_ch7_lvcap_launcher.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/community_bugfix_wave4_ch7_lvcap_launcher.md) (`AC-01..AC-12`). Quyết định người dùng: **`7A` (bỏ qua No.7 Container), `8A` (vá Server, không patch APK), `9A` (`LVCAP=GRD*10`, trần `10★/Lv100`, auto-migrate `"chara_lvcap_sync_v1"`), `No.10` (`AdbActivityParser` + `dumpsys`), `P-A` (dừng trên local `Develop`, chưa build `v1.0.3` / chưa commit / chưa push)**.
- **Kiểm toán Cổng #1 (UI Bounds `GRD=9..10` & `SEL`):** Client gốc hỗ trợ native tối đa **`12★`** (`Limit_Break_Mark_02/03`, `GameUtil__GetLimitBreakSpriteName`, 2 lưới `6+6`) và tối thiểu **`20` ô SubEquip** (`EquipmentList__InitSub`, `Sub_Scroll_View`) → `ResolveMaxGrade` kẹp `HomeLvLimitMax` vào `1..12`, giữ nguyên `GetSubSlotLimit(grade)` (`10★ → SEL=13`).
- **Sửa đổi GDD `v1.0 → v1.1`:** `prd-online-dev-server` phát hiện `EquipmentService.cs:820` gọi sẵn `StarterStateBuilder.SyncLevelFromExp` khi nạp save nên case tổng hợp `LV=70, EXP=0` bị kẹp `LV=1`. PM chốt Phương án A giữ nguyên `EquipmentService.cs`, `prd-online-gd` cập nhật `AC-07 (c)` dùng `EXP = minExp(70)` khớp `Suite04_LegacyMigrationAndGrow.cs:79`.

### 2. Thay đổi đã triển khai (`prd-online-dev-server` — `12` file sửa + `3` file mới)
- **Bug No.8 (`AC-01..AC-03`):**
  - `src/AOOfflineServer/Game/MasterQuestCatalog.cs`: thêm `IsAraConditionMatchingArea(catalog, questDf, index, araDf, targetArea)`.
  - `src/AOOfflineServer/Game/PlayerStateModels.cs`: thêm `LastRoomId` (`long`) & `LastAreaId` (`int`) vào `PlayerGameState`.
  - `src/AOOfflineServer/Game/Services/FieldService.cs`: lưu `LastRoomId`/`LastAreaId` trong `CreateRoom` & `LastAreaId` trong `OnEnterField` (`!isReload`); `ResolveRoomArea(rid, acc)` khôi phục `LastAreaId` khi miss RAM (giữ `RID=0 → 1`); lọc `q.ARA` qua `IsAraConditionMatchingArea` trong `BuildFieldData`.
  - `src/AOOfflineServer/Game/Services/DungeonAndVillageService.cs` (sibling branch): lọc `q.ARA` theo `dCfg.ReturnArea` trong `BuildFieldDungeonPayloadLocked`.
  - `src/AOOfflineServer/Game/PlayerStateService.cs` & `src/AOOfflineServer/Endpoints/FieldAndDungeonEndpoints.cs`: truyền `account` vào `ResolveRoomArea` tại `/explore/field/Enter2` và `/explore/field/Reload`.
- **Bug No.9 (`AC-05..AC-07`):**
  - `src/AOOfflineServer/Game/Services/GrowService.cs`: thêm `ResolveMaxGrade(master)`, wire vào `BuildGrowLevelLimit` & `ApplyGrowExceed` (`LVCAP = Math.Min(maxGrd * 10, Math.Max(mmb.LVCAP + 10, mmb.GRD * 10))`), và thêm migration idempotent chỉ-nâng `"chara_lvcap_sync_v1"` trong `ReconcileOnLoadLocked` (không hạ `LVCAP`, không gọi `SyncLevelFromExp`).
  - `src/AOOfflineServer/Game/Services/AlchemyAndShopService.cs`: đồng bộ `GRD` & `LVCAP = GRD * 10` cho cả Gacha thường lẫn Companion quay ra từ Gacha (giữ Story Companion Join `2★/20` ở `QuestService.cs` nguyên vẹn).
  - `src/AOOfflineServer/Game/PlayerStateStore.cs`: pre-mark `"chara_lvcap_sync_v1"` trong `CreateInitialState`.
- **Bug No.10 (`AC-09..AC-10`):**
  - `src/AOOfflineServer.Core/Adb/AdbActivityParser.cs` *(NEW)*: `LooksLikeValidActivitiesDump` & `HasLiveActivityInDumpsys` (Android 7–14 gồm `* Hist  #0:`, biên gói `" pkg/"`/`"{pkg/"`, loại `" f}"`/`" f}}"`/`finishing=true`/`state=DESTROYED`, bỏ qua `mLastPausedActivity`/`mLastReportedActivity`/`mPreviousProcess`/`FinishingActivities`/`LastPaused`).
  - `src/AOOfflineServer.Launcher/Services/UniversalEmulatorService.cs`: thêm wrapper `HasLiveActivityInDumpsys` và nâng cấp `IsGameRunningAsync` gọi `dumpsys activity activities` sau `pidof`/`ps`, fallback an toàn `(true, pid)` khi `dumpsys` lỗi/không hợp lệ.
- **Kiểm thử tự động:** `tests/AOOfflineServer.SmokeTest/Suites/Suite04_LegacyMigrationAndGrow.cs` (`MAX_LV: 8 → 10`), `Program.cs` (đăng ký `Suite 21`), `tests/AOOfflineServer.SmokeTest/Suites/Suite21_CommunityWave4Audit.cs` *(NEW, `21A..21H`)*.

### 3. Kiểm chứng & Nghiệm thu (`prd-online-tester` + `prd-online-qa` — **`GO WITH MINOR NOTES`**, `0 × P0, 0 × P1`)
- **Tier 1 (QA re-run độc lập):** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); `AOOfflineServer.SmokeTest` **`PASS=225, FAIL=0` (`75.13s`)**, `CatchAllCount=0`; `verify_bundle.py --manifest --check-known` (`8,226` PASS); `scripts/test_hybrid_updater.py` exit `0`.
- **Tier 2 Live MuMu 12 & Real Debug Launcher (`<artifact>/wave4_proofs/`):**
  - **No.8 (`AC-04`):** `15007` hiện đúng tại `ローズヒップ邸` (Area 2), restart server giữa Field vẫn clear `100007004` (`STT=4`, đủ voice `MQ_07_040`); thử chấp nhận & `Giveup` `200005007` ngay ngoài Field vẫn clear `15007` bình thường (`m_bAutoUpdateQuest` chỉ chặn `UpdateQuestGuide()` trên cùng, không cần vá APK).
  - **No.9 (`AC-08`):** Gacha 10-pull (`4★ アマリリス`, dup candy `×10`), Erika migrate `12/20 → 12/40`, Nelke đột phá `8→9→10★ (Lv90→100, 限界突破 disabled)`, SubEquip `13` ô (gắn ô `#13` bền vững qua restart rồi tháo sạch).
  - **No.10 (`AC-10/11`):** `dumpsys` 4 trạng thái MuMu 12 (`false, false, true, true`) + fallback `(true, 4242)`; real Debug Launcher trong sandbox `%TEMP%` mở game ngay click #1 khi có tiến trình nền headless, chặn đúng `Game Session Active` cả Foreground lẫn Recents, `WM_CLOSE` → `0` tiến trình sót.
  - **Logcat `22/22` file = `0 B`**, `AUDIT_EXIT=0`, `4/4` SHA-256 bảo vệ không đổi (`ao_private.db`, `base_snapshot_v1.0.0.json.gz`, JP APK, EN APK), `dist/patches/` chỉ có `v1.0.0..v1.0.2`.
- **2 ghi chú test không chặn:** `N1` đứng yên trên MuMu không tự bắn `POST /explore/field/Reload` thụ động (wire contract 2-instance đã PASS tại `21C`); `N2` ảnh chụp Win32 popup cắt cạnh phải ở DPI 125% (nội dung `Game Session Active` đọc programmatic đủ chữ). Chưa build `v1.0.3`, chưa `git commit`/`git push`.

## 55. Fix Treasure Hunt Repeat-Instant Black Screen (`StartHunt Immediate` `HFM.FRM` Preservation, gộp chung `v1.0.3`) (`2027-01-01`)

### 1. Điều tra Nguyên nhân gốc (`[Xác minh OG]` — `exportAOJP.c`, `dump.cs`, `Treasure_Result.unity`)
- Trong `TreasureService.StartHunt` nhánh `AoHuntReturnType.Immediate (1)`, server gọi `ResetHuntSlotLocked(slot)` xóa `slot.Members = []` **trước** khi gọi `BuildHuntInfoLocked(s, row, slot, nowUtc)` để trả `HuntStartData.HUNT`.
- Khi người chơi bấm **Repeat → Ngay lập tức** (`TreasureResult__OnRetry` → `AnonStorey6` → `RetryStart` gọi `Summary → member/Choose → Start(RTN=1)`), hàm `TreasureResult__RetryStart_c__AnonStorey7____m__0` chạy lại màn kết quả bằng `res.API.HUNT` mới (`StopAllCoroutines(); StartCoroutine(Play(res.API.HUNT, res.API.RSLT));`).
- Bên trong `TreasureResult__Play_c__Iterator0__MoveNext`: Case 0 gọi `LoadingManager.Enable(0.5f)` bật màn đen; Case 1 gọi `Init(HUNT, RSLT)` tạo `0` `GachaModel` do `HFM.FRM = []`, ngay sau đó đọc `m_vModel[0]` để lấy `CharaDF` tải voice → ném `ArgumentOutOfRangeException`, làm coroutine chết trước `LoadingManager.Disable(0.5f)` ở Case 2 → **kẹt màn đen vĩnh viễn**. (Quà/Ether/EXP đã cộng và lưu SQLite trước đó nên không mất.)
- Lần 1 từ `TreasurePreparation` không bị vì giữ `m_sInfo` cục bộ; Repeat bình thường (`RTN=0`) không bị vì không gọi `Play(res.API.HUNT, ...)`. `Treasure_Result.unity` xác nhận `m_atrCharaRoot` hỗ trợ đủ `5` slot.

### 2. Thay đổi đã triển khai (`Scale S`, `prd-online-dev-server` — `3` file)
- [TreasureService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/TreasureService.cs) (`StartHunt`): chuẩn hóa `membersToUse` qua `NormalizeFormation(slot.Members, ownedSet, busySet)` (bỏ biến `busySet` lồng trùng); ở nhánh `Immediate`, sao chép `completedMembers` từ `slot.Members` sau `ResolveHuntCompletionLocked`, giữ nguyên `ResetHuntSlotLocked(slot)` + `_store.SaveLocked(acc.Id, s)` để DB slot vẫn `Idle` (`Members = []`), và truyền `completedSlotSnapshot` tạm (`Status = Idle, Members = completedMembers`) vào `BuildHuntInfoLocked` để `postInfo` trả `STS = 0`, `TM = LEFTTM = durSec`, `HFM.FID = slot.Fid`, `HFM.FRM` khớp 1:1 `RSLT.PT`.
- [Suite05_Chapter3DailyAndTreasure.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite05_Chapter3DailyAndTreasure.cs) (`5C`): thêm assert giữ `HFM.FID`/`HFM.FRM` trên `hStartImm`/`hStartCole`, mô phỏng 2 vòng Repeat-Instant liên tiếp (`Summary → member/Choose → Start(RTN=1, WTHDF=1)`), kiểm `Status` reset `0/0`, và Repeat-Normal (`RTN=0 → RTN=2`).
- [Suite20_ArchitectureAndWalAudit.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite20_ArchitectureAndWalAudit.cs) (`20O`): mở rộng `sparsePtOk` assert `HFM.FID == 1` và `HFM.FRM` giữ đúng `[1, 3, 5]`.

### 3. Kiểm chứng (`prd-online-tester` — `3/3` AC PASS)
- **Tier 1:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); `AOOfflineServer.SmokeTest` **`PASS=225, FAIL=0` (`85.06s`)**, `CatchAllCount=0` (`5C: immFrmOk=True, repeatOk=True, slot1Clr=0/0`, `20O: spPt=True`); `verify_bundle.py --manifest --check-known` (`entries=8226, missing=0, bad_size=0, bad_hash=0`).
- **Tier 2 Live MuMu 12 (`PatchedApk`, DB cô lập `--AOServer:DatabasePath`, `<artifact>/treasure_repeat_instant_proofs/`):**
  - Chạy đúng 6 bước: Auto-Fill `5/5` (`01_autofill.png`) → Instant đầu bằng Cole (`02_first_instant_result.png`) → Repeat-Instant `#1` (`03_repeat_instant_1_result.png`) → Repeat-Instant `#2` (`04_repeat_instant_2_result.png`, kích hoạt live Level Up `04a_sorel_levelup.png` `ソレル Lv10→11` & `トトリ Lv12→13`) → Repeat-Normal `RTN=0` (`05_repeat_normal_running.png`) → Retire `RTN=2` → Pre-Exit Instant + Repeat-Instant `#3` (`05a_repeat_instant_3_before_exit.png`) → Exit về `TreasureManager` `3/3` ô `未設定` (`05b_idle_after_exit.png`) → Học viện phản hồi mượt (`06_exit_to_academy.png`).
  - Delta DB qua 8 Instant + 1 Normal/Retire: `Cole -8`, `Ether +345`, `RCK +34 stacks / +2,075 qty`, `EXP +310` cho cả 5 thành viên (0 mất thưởng).
  - `ao_e2e.py audit --log-dir`: **`AUDIT_EXIT=0`**, `0` `[CATCH-ALL]` / HTTP 5xx / Exception / logcat errors (`5/5` file logcat `0 B`), **`4/4` SHA-256 bảo vệ không đổi**. Đã đẩy lên `origin/Develop` chờ cắt gói `AO_Patch_v1.0.3.zip` cùng Wave 4 (§54).

## 56. Mở 2 Sự kiện Năm Mới (`EV=32`, `EV=63`) cho Bản vá `v1.0.3` & Kiểm nhanh Học viện (`2027-01-01`)

### 1. Nguồn đối chiếu & Thay đổi (`Scale S`, `prd-online-dev-server` — `3` file)
- Hai sự kiện Năm Mới thống nhất từ chat `Trợ lý AOPrivateServer` (`279db2a4-4d2e-4e4e-b488-1b0bee5b1f66`): **`EV=32` `新春イベント`** (21 quest `800032001..800032021`, `banner_ev_32.png` sẵn có JP/EN) và **`EV=63` `新春王座決定戦、開幕！`** (17 quest `800063001..800063032`, `banner_ev_63.png` sẵn có JP/EN, tự mở `ShopDF=1020` `１月ランキング参加券`).
- [EventSchedule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EventSchedule.csv) (giữ UTF-8 BOM `EF BB BF`, CRLF, `2` header rows): đổi `Enabled` `0 → 1` và `ShowHomeBanner` `0 → 1` cho dòng `32` (`Priority=232`) và `63` (`Priority=263`); giữ `ShowGateMapBanner=0` (chỉ dành cho Advent Area 90) và giữ `EV=14` ở `Priority=10`.
- [Suite15_Phase4EventAndRanking.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite15_Phase4EventAndRanking.cs) (`15A-2`/`15A-2b`): kiểm đủ 3 event mặc định (`14, 32, 63`), `Home.BNRS=3`, `cat=3=3` (`TYPE=1, ID=[14,32,63]`), PNG JP `200 OK` không query (`19,993 B`, `11,179 B`, `17,270 B`), khóa `800014002/800032002/800063002`, giữ `EV=14/32/63` trên legacy save khi dọn event tắt & Area 90.
- [Suite17_Localization.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite17_Localization.cs) (`17C`): kiểm `enBanners.Count == 3` và 3 cặp PNG `en_/jp_banner_ev_{14,32,63}.png` không query, khác byte nhau.

### 2. Kiểm chứng (`prd-online-tester` — `3/3` AC PASS, chế độ kiểm nhanh theo yêu cầu user)
- **Tier 1:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); full `AOOfflineServer.SmokeTest` **`PASS=225, FAIL=0` (`83.17s`)**, `CatchAllCount=0` (`Suite 15: 11/11`, `Suite 17: 4/4`); `verify_bundle.py --manifest --check-known` (`entries=8226, missing=0, bad_size=0, bad_hash=0`).
- **Tier 2 Live MuMu 12 (`PatchedApk`, DB cô lập `--AOServer:DatabasePath`, `<artifact>/newyear_events_proofs/`):**
  - `01_academy_home_banner.png`: Khung banner Học viện hiển thị `期間限定 新春イベント EVENT #32` với **`3` chấm carousel**.
  - `02_event_banner_list.png`: `注目イベント！` hiển thị sạch **`3/3` banner** (`花の妖精姉妹との邂逅`, `New 期間限定 新春イベント EVENT #32`, `New 期間限定 新春王座決定戦、開幕！ EVENT #63`).
  - `03_event_quests_list.png` & `03b_event63_quests_list.png`: chạm banner `EV=32`/`EV=63` mở đúng danh sách quest (`新春近ければ……？` + 4 `挑戦状`; `新春王座決定戦、開幕！` + các `ランキングボス`).
  - `ao_e2e.py audit --log-dir`: **`AUDIT_EXIT=0`**, `0` `[CATCH-ALL]` / 404 / 5xx / Exception / logcat error (`2/2` file logcat `0 B`), **`4/4` SHA-256 bảo vệ không đổi**.
- **Phạm vi chưa kiểm (user chủ động hoãn do kiểm nhanh):** chưa chơi thử 38 quest bên trong `EV=32`/`EV=63`; chưa kiểm giao diện EN live cho 2 banner mới (đã pass Tier-1 `17C`).

### 3. Đóng gói, Kiểm thử Gate #4 & Phát hành `v1.0.3` (`2027-01-01`, `origin/Develop @ ad353fe`)
- **GitHub Releases (`Latest`):** `https://github.com/hoanprd/AOOfflineServer-Updates/releases/tag/v1.0.3` (`published: 2026-12-31T18:15:08Z`, assets: `AO_Patch_v1.0.3.zip` + `latest.json`).
- **Tích lũy (`minBaseVersion="1.0.0"`, `minApkVersion="1.0.0"`, `v1.0.1` + `v1.0.2` + §54 + §55 + §56):** `dist/patches/v1.0.3/AO_Patch_v1.0.3.zip` (**`52,737,571 B` / `50.29 MB`**, `21` file, `0` deletes, `0` blacklisted, `0` hardcoded drive paths, `includesLauncher=true`, Launcher SHA-256 `60087D27BA8B8B97D2DE02EDA017EA13643AB61AE7E5C4DBAFA027FCB7EE5938`), **`SHA-256 = 9f5fe1a952aabd344caed038023779152d3ae6cf1c7ef96a3370fedc72ad0ccb`**.
- **Gate #4 Clean-Machine Real Patch (`prd-online-tester` — `PASS — GO FOR RELEASE`, `<artifact>/v103_patch_gate4_proofs/`):**
  - `test_hybrid_updater.py` exit `0`; `EventSchedule.csv` bên trong ZIP có UTF-8 BOM `EFBBBF` và bật `EV=32/63`.
  - Giải nén `AOOfflineServer_Win64_v1.0.zip` ra `%TEMP%` sạch → chạy `--apply-patch-headless AO_Patch_v1.0.3.zip` (không skip relaunch, `ANDROID_ADB_SERVER_PORT=5051`) → GUI `v1.0.3` tự relaunch (`version.json = 1.0.3`, `_patch_staging`/`.bak`/`.new`/`.cmd` sạch bóng, ảnh `launcher_v103_relaunch.png` & `ui_new_01_main.png` rõ badge **`v1.0.3`**, `0` vạch đen).
  - Server Release độc lập (`18193`): `/health` `200 OK` (`tables=49, customBundleCount=8226`), `/admin/events` (`EV=14/32/63 activeNow=True`), `home/Enter` `BNRS=3`, `AdbActivityParser` reflection PASS, `StartHunt(Immediate)` `huntNos=[1,2] ptNos=[1,2] match=True` + `Status 0/0`, `/admin/shutdown walLen=0`, `0` `[CATCH-ALL]`/`Exception`.
  - Vòng đời tiến trình: `WM_CLOSE` (`POSTED=True, EXITED=True, LEFTOVERS=0`) & `Stop-Process -Force` (`LEFTOVERS=0`) → xóa thư mục `%TEMP%` thành công ngay lần #1; **`4/4` SHA-256 bảo vệ không đổi**.
  - **Ghi chú `P1-A` (không chặn):** `localization/compiled/banners/en/` cố ý nằm ngoài `AO_Patch_*.zip` (`build_release.py:352,510`), nên trên folder release chưa kèm `AO_BundlePack.zip` mới, `GET /banners/en_banner_ev_{32,63}.png` fallback sạch `200 OK` về bytes PNG bản JP (`11,179 B` / `17,270 B`). Người chơi EN muốn artwork EN riêng cho `EV=32`/`EV=63` cần bản `AO_BundlePack.zip` có sẵn thư mục EN banners mới.

---

## 57. Treasure Hunt `v1.0.4` — OG Full Audit, 4 Core Bugfixes (`R1`), Deep Audit (`A1-all/A2/A3`) & Endgame `8h` Routes (`T-C`) (`2027-01-01`)

### 1. GDD & Quyết định Thiết kế Đã Chốt
- **GDD:** [docs/gdd/treasure_hunt_og_audit_and_fixes.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/treasure_hunt_og_audit_and_fixes.md) (`v1.1 — Approved`, `AC-01..AC-12`).
- **Quyết định User:** `D1 = T-C` (giữ 100% mốc thời gian OG trên `101..303` & `1001..1010`, giữ chỉnh sửa CSV, thêm 3 tuyến Endgame `8h` `401..403`), `D2 = A1-all + A2 + A3`, `D3 = R1` (`HRT=[0,0,0]` khi trống hoặc thiếu `ESS=1`; giữ `7000/2000/1000 + RATEBNS 70/30` khi đạt `ESS=1`), `D4 = Bảo toàn chuyến cũ`.
- **Giải mã hiện tượng "Tất cả mục Hunt đều 10 phút" (`[Xác minh OG]`):** Không có bug server/client ép về 10 phút. `TreasureHuntCatalog.csv` đang chạy đúng 100% capture OG (`101..103 = 0:10`, `201 = 0:30`, `202 = 1:00`, `203 = 2:00`, `301..303 = 5:00`); danh sách sắp xếp `HUNTID asc` chỉ vừa `2.3` thẻ ở khung chưa cuộn nên màn đầu chỉ thấy `101..103` (`0:10`), cộng thêm `INSWTH` tính `1 Cole / 600s` (`10p`). Mốc tối đa trong capture OG `JP/EN/TW` là `5h (18000s)`; `TimeSpan.Hours` của client hỗ trợ sạch `8:00` (`28800s`, cấm `>= 86400s`).

### 2. Thay đổi Đã Triển khai (`13` file sửa + `1` GDD mới; `0` sửa APK / `CustomBundles/` / `version.dat` / `bundles/en/` / `banners/en/` / DB schema)
- [PlayerStateStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/PlayerStateStore.cs): Viết lại `SyncMemberRolesLocked` từ nguồn duy nhất (`Party.FRM` + non-`Idle` `TreasureSlots`), ưu tiên `BattleParty (ROLETYPE=1, FID=0, ROLETM="") > ActiveHunt (ROLETYPE=2, FID, ROLETM=cmpDt JST) > Idle (ROLETYPE=0, FID=0, ROLETM="")`.
- [TreasureService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/TreasureService.cs):
  - Thêm `GetIneligibleHuntMembersLocked` (loại `{ DF=1 } ∪ Party.FRM ∪ OtherActiveHunts`) và áp dụng đồng nhất ở `ChooseHuntMembers`, `RecommendHuntMembers` (`0` NV rảnh → `ERR=0, FRM=[], HRT=[0,0,0]`), và `StartHunt` (`NormalizeFormation` + fallback; rỗng/thiếu `ESS` → `ERR=1`, 0 trừ Ether).
  - `StartHunt` (`RTN=0 & 1`) và `CompleteOrCancelHunt` (`RTN=0, 1, 2`) gọi `SyncMemberRolesLocked` trước `_store.SaveLocked` và đều trả `PTY != null` (giữ §55 `completedSlotSnapshot` khi `Immediate`).
  - `BuildHuntStatus` (`A3`) trả `(Status, Party)` đã sync sau `RefreshTreasureTimersLocked`.
  - `ReconcileOnLoadLocked` (`D4`) chỉ dọn `DF<=0 / 1 / battleDfs` khỏi slot nháp `Idle`, bảo toàn slot `Running/Completed` cũ.
  - `ComputeHuntRates` & `BuildIdleSlotHuntInfo` (`R1`) trả `0/0/0` khi trống hoặc chưa đạt `ESS=1`.
  - `BuildHuntRewardPreview` (`A2`) bỏ `.GroupBy(x => x.Df).Select(g => g.First())` trên cả `TreasurePool` lẫn `ItemPool`.
  - `AddHuntRewardItemLocked` (`A1`) luôn đưa trang bị mới chưa mặc (`EC=0`, vd `40030089`) vào `s.Inventory.RCK` (không vào `EQU`).
- [TreasureHuntEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/TreasureHuntEndpoints.cs) & [PlayerStateService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/PlayerStateService.cs): Nối `BuildHuntStatus` trả `PTY` (`A3`) và `ChoosePartyMembers` `(Party, Inv, Err)`.
- [EquipmentService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/EquipmentService.cs) & [QuestAndPartyEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/QuestAndPartyEndpoints.cs): `ChoosePartyMembers` (chung cả **4 route** `home/field/dungeon/village`) từ chối `Err=1` + `PTY` synced nếu request chứa NV đang đi Hunt; khi đổi hợp lệ thì dọn NV mới vào Battle Party khỏi mọi slot nháp `Idle` và gọi `SyncMemberRolesLocked`.
- [QuestService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/QuestService.cs) (`A1-all`): `ReceivePresents` đưa trang bị mới (`EC=0`) vào `s.Inventory.RCK` (không vào `EQU`).
- [TreasureHuntCatalog.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/TreasureHuntCatalog.csv) (UTF-8 BOM `EF BB BF`, CRLF): Làm rõ chú thích dòng 2 (`DurationSec < 86400s`, `InstantCosts 1=600|55=TM`); giữ `101..303` & `1001..1020`; thêm 3 tuyến Endgame `8h` (`28800s`) `401, 402, 403` (`AreaDF=0, DTY=5, Dep=2:1800, Ins=1=600|55=28800, Exp=1000, Wth=2=3600, MinLv 70×3 / 80×1 / TotalLv 300 / CharaCnt 5`, NL Area 6–7 + `10950010` Trait `102108..102111`).
- [Localization.csv](file:///e:/PostGitHub/AOPrivateServer/localization/Localization.csv) (UTF-8 BOM `EF BB BF`, LF giữ nguyên diff `+3/-0`): Thêm `SRV_HUNT_401..403_NAME`, biên dịch `--compile --only-table` (`loc_table.bin` `334,464 B`, `9,636` runtime keys, `0` đổi bundle).
- SmokeTest: [Suite03](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite03_CsvConfigAndReload.cs) (`32/12`), [Suite05](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite05_Chapter3DailyAndTreasure.cs) (`5B/5C`), [Suite15](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite15_Phase4EventAndRanking.cs) (`12/22/12`), [Suite20](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite20_ArchitectureAndWalAudit.cs) (`20O`, `20Q` khóa `AC-01..AC-10`).

### 3. Kiểm chứng & Thẩm định (`prd-online-tester` + `prd-online-qa` — **`GO`**, `0 × P0, 0 × P1`, `12/12` AC)
- **Tier 1:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); full `AOOfflineServer.SmokeTest` **`PASS=226, FAIL=0`** (`CatchAllCount=0`, độc lập bởi cả Tester `79.65s` và QA `74.00s`); `verify_bundle.py --manifest --check-known` (`entries=8226, missing=0`); `build_localization.py --verify` (`86,465` rows, `empty_EN=0`, `9,636` runtime keys; QA giải mã trực tiếp `loc_table.bin` khớp `SRV_HUNT_401..403_NAME`).
- **Tier 2 Live MuMu 12 (`<artifact>/treasure_v104_proofs/`, DB clone cô lập `127.0.0.1:16417`):**
  - Scenario A (Đủ đội hình dự bị): `01_route101_empty_wheel.png` / `02_route101_unmet_ess_wheel.png` / `04_route101_after_remove_0pct.png` (bánh xám `0%` & ẩn `%`), `03_route101_auto_party.png` (`5` NV rảnh `Lv80..35`, `0` Hero, `0` Battle Party, `28%`), `06_battle_party_locked_searching.png` (`探索中` khóa chọn không relog), `07_equip_list_hides_hunting.png` (`1/8` chỉnh được), `09_battle_party_unlocked_after_retire.png` (mở khóa ngay sau Retire không relog), `10_route_list_bottom_8h.png` (`401..403` `8:00`), `11_route401_conditions_8h.png` (`TotalLv 300`, `1,800` Ether, `8:00`), `11b/11d` (`48` Cole skip, `40030089` vào `RCK`), `12/12b` (`お宝詳細` đủ `Ski 7..11` / `8..11`), `13_repeat_instant_result.png` (`Repeat-Instant` + `Repeat-Normal`), `08d_real_battle_result.png` (trận Field thật lúc Hunt `Running`), `14/15` (badge đỏ Học viện `STS=2` bật→tắt).
  - Scenario B (`0` NV rảnh): `16_zero_idle_recommend_dialog.png` (dialog OK OG `設定できるキャラクターがいませんでした`, `0` crash).
  - `ao_e2e.py audit`: **`AUDIT_EXIT=0`**, `0` `[CATCH-ALL]` / 404 / 5xx / Exception / logcat error. **`4/4` SHA-256 bảo vệ khớp tuyệt đối.**
- **Ghi chú `P2` không chặn (từ QA):** `GetBusyHuntMembersLocked` không còn caller (`TreasureService.cs:167`); `SyncInventoryCounts` khác nhẹ tham số `state` giữa `TreasureService` (`null`) vs `QuestService` (`s`); legacy save còn chuyến `Running` chứa `DF=1`/Battle Party chặn `ChoosePartyMembers` tới khi chuyến đó kết thúc.
- **Phạm vi chưa kiểm:** Chưa đóng gói / kiểm Gate #4 Patch `v1.0.4` (hoãn theo yêu cầu user); chưa chụp live EN APK cho `401..403` (đã verify Tier-1 `loc_table.bin` + `Suite17/18B` `leaks=[]`); chưa treo chờ 8 giờ thật (verify UI `8:00`, skip `48` Cole / `1` Ticket, và expiry badge/claim bằng timestamp cô lập).

---

## §58 — `Atelier GM Console` (WinForms GMTool, `D1=A1, D2=I1, D3=P1, D4=L1`, `QA: GO`, `16/16` AC — Chưa Commit/Push, Chưa Đóng gói `v1.0.4`)

**Thời gian:** 2027-01-01 | **Quy trình:** `PRD Online Game Studio` (`Scale L`: `prd-online-gd` → `prd-online-qa` pre-dev sanity check → `prd-online-dev-server` + `prd-online-dev-client` song song → `prd-online-tester` R1 & R2 → `prd-online-qa` final **`GO`**).  
**GDD:** [docs/gdd/gm_tool_winforms_studio.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/gm_tool_winforms_studio.md) (`v1.1 — Approved`, `AC-01..AC-16`).

### 1. Quyết định Người dùng & Kiến trúc Nguyên bản
- **`D1 = A1`:** Tích hợp modeless `GmToolForm` ngay trong `AOOfflineServer.Launcher` (`HeroHotspot.GmToolLink` cạnh `Updates`/`Logs`, `--gm-tool`, `--capture-gm-ui <dir>`, `--gm-port <port>`).
- **`D2 = I1`:** Sinh gói icon nén **`config/gm/gm_icons.zip`** (`3,092,324 B` = **`2.95 MB`**, `1,736` PNG `64×64` `FASTOCTREE` giữ alpha: `1,568` Items [`20050001 == 20050018`], `127` Wealth, `41` Playable Charas, `19` item thiếu dùng placeholder). Theo phát hiện sớm pre-dev của `prd-online-qa`, `build_release.py` & `build_patch.py` ánh xạ sang **`server/gm/gm_icons.zip`** để tương thích ngược với allowlist `server/` của Launcher `v1.0.0..v1.0.3`.
- **`D3 = P1`:** Tab `Accounts` chỉ đọc (`TryReadStateReadOnlyLocked`) + quản lý cơ bản (`Set Active`, `Rename`, `Export JSON`, `Reset` typed confirm, `Send Gift`); **mọi** thao tác cấp vật phẩm/tiền tệ đều đi qua Hộp Quà (`POST /admin/gm/mail/send`).
- **`D4 = L1`:** Giao diện English đồng bộ `AOOfflineServer.Launcher`, tên dữ liệu song ngữ **EN + JP** xuyên suốt (`5,311/5,311` mục).
- **UI Nguyên bản (khác hoàn toàn Resleriana):** **Top Horizontal Atelier Command Ribbon** 6 tab (`Server`, `Accounts`, `Mail & Gifts`, `Encyclopedia`, `Events`, `Shop & Gacha`) + Split Master-Detail + Footer JST + `AtelierItemPickerDialog` + `Ctrl+K` Quick Jump; `TileFlipXY` gradients, `AutoScaleMode.None` + `S(px)`.

### 2. Thay đổi Chính (`20` file sửa + `10` cụm file/thư mục mới; `0` sửa `config/table/*.csv` hay `ao_private.db`)
- **Server / Core / Packaging (`prd-online-dev-server`):**
  - Mới: `GmPresenceService.cs`, `GmIconPackService.cs`, `CsvBackupService.cs`, `GmToolService.cs`, `AdminGmEndpoints.cs` (`22` route `/admin/gm/*` + alias `/catalog/{kind}`, loopback-only `403`), `scripts/build_gm_icons.py` + `config/gm/gm_icons.zip`, `tests/AOOfflineServer.SmokeTest/Suites/Suite22_GmToolStudioAudit.cs`.
  - Sửa: `IPlayerRepository.cs` & `PlayerDatabase.cs` (`gm_mail_log`, giữ `CurrentSchemaVersion=1`), `GameConfigStore.cs` (`SetupWatcher` bỏ qua `config/backups/` & `*.gm.tmp`), `LocalizationStore.cs` (`TryGetEntry` + bổ sung `MST_skill_` vào `IsRuntimeCsvLine`), `AoAssetStore.cs` (`GetGachaBannerCatalog`), `EventService.cs` (`ClearRuntimeOverride`), `PlayerStateStore.cs` (`NormalizePresentsLocked` dọn `TRT > 0` sai ID, `TryReadStateReadOnlyLocked`), `AdminAccountEndpoints.cs` (khóa loopback `403`), `AoEndpointContext.cs`, `AoServerApp.cs`, `PatchService.cs`, `build_release.py`, `build_patch.py`, `.gitignore` (`config/backups/`), `test_hybrid_updater.py` (`< 10.0 MB`), `tests/.../Program.cs`.
- **WinForms Launcher (`prd-online-dev-client`):**
  - Sửa: `Program.cs`, `Controls/AtelierHeroCanvas.cs`, `MainForm.cs`, `MainForm.DialogsAndCapture.cs`.
  - Mới (`src/AOOfflineServer.Launcher/GmTool/`): `GmModels.cs`, `GmApiClient.cs`, `GmIconCache.cs` (LRU `256`, `server/gm/gm_icons.zip → config/gm/gm_icons.zip → HTTP`), `GmToolForm.cs`, `Controls/GmThemeControls.cs`, `Controls/GmDarkTabControl.cs`, `Views/Gm{ServerDashboard,Accounts,MailSender,Catalog,Events,ShopGacha}View.cs`.

### 3. Lỗi Phát hiện & Đã Sửa trong Round 1 → Round 2 (`DEF-1..DEF-6`)
- **`DEF-1` (Critical):** `GmToolService.cs:650` trả `equipped.ac` dạng object `{no,id}` thay vì `List<long>` → sửa thành `.OrderBy(a => a.NO).Select(a => a.ID).ToList()`, khóa bằng `Suite 22E`.
- **`DEF-2` (High):** `GmMailSenderView.cs` có các `TableLayoutPanel` 1 hàng (`rTarget`, `expWrap`, `footBar`) thiếu `RowCount = 1` + `RowStyles`, nên tự giãn `~100px` rồi cắt mất toàn bộ chữ ở giữa khung `32–40px` → sửa đồng loạt ở mọi View & Dialog + nới nút Qty `100`/`120`.
- **`DEF-3` (High):** `gachaSplit.SplitterDistance` chạy khi `tpGacha` đang ẩn bị bóp còn `~40px` → dùng guarded `EnsureSplitters()` + `Panel1MinSize = S(250)`.
- **`DEF-4` (Medium):** Giới hạn catalog `5,000` cắt mất `311` traits trong `5,311` → nâng `10,000` + bổ sung `MST_skill_` vào `LocalizationStore.IsRuntimeCsvLine` (`100101` → `"Quality Up Lv.1"`).
- **`DEF-5` (Medium):** `GmDarkTabControl` loại viền trắng `TCM_ADJUSTRECT` + nâng tương phản tab active (`GoldLight` trên nền tối viền vàng), `UseMnemonic=false`, nới các cột/label `•/Alc/Mail`, `Method`, `EV-14`, `None`, `Enabled`, `WthDF`, `Pickup`, và sửa splitter `AtelierItemPickerDialog`.
- **`DEF-6` (Low):** Cập nhật ngưỡng `scripts/test_hybrid_updater.py:363` từ `< 5.0 MB` lên `< 10.0 MB` (phù hợp giới hạn Discord sau khi thêm `server/gm/gm_icons.zip` `2.95 MB`, patch thực `5.981 MB`).

### 4. Kiểm chứng & Nghiệm thu (`prd-online-tester` + `prd-online-qa` — **`GO`**, `16/16` AC)
- **Tier 1:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`, độc lập cả Tester & QA); full **`SmokeTest PASS=236, FAIL=0`** (`CatchAllCount=0`, `Suite 22`: `10/10`); `build_gm_icons.py --verify` (`2.95 MB`, `20050001 == 20050018`); `verify_bundle.py` (`8,226` PASS); `build_localization.py --verify` PASS; **`test_hybrid_updater.py EXIT=0`** (`1, 2, 3A–3C, 5` = `5.981 MB`).
- **Tier 2 WinForms & Live MuMu 12:**
  - `gm_tool_v104_proofs_r2/`: **`10/10` PNG** (`launcher_with_gm_link.png`, `gm_01..gm_09`) sạch đẹp, `0` seam, `0` viền trắng, `WM_CLOSE ExitCode=0`, `0` tiến trình sót, `GM_ICONS_LOCKED=False`.
  - `gm_tool_v104_proofs/` (MuMu 12 cô lập `127.0.0.1:16417`, `AUDIT_EXIT=0`, `ZERO_ANOMALIES`): Presence `Online/Academy→Field` + purity; Mail `GM Salve(品質上昇 Lv1)×1` + `GM Cole×5,000` + `Withdraw Ether` + nhận Hộp Quà mượt (`830→5,830`, `0` freeze); Hot-Reload không restart (`EV=63` ẩn live, Shop `9991` auto-fill & mua thật, Gacha `29999` & 1-pull thật).
  - **`4/4` SHA-256 bảo vệ khớp tuyệt đối** (`ao_private.db`, `base_snapshot_v1.0.0.json.gz`, JP APK `048FDC25...`, EN APK `87E3CC61...`).
- **Ghi chú `P2` không chặn:** cột `O...` (`On`) hơi hẹp ở `gm_07_gacha.png`; `Catch-All: 2` trên ảnh R2 là do script thăm dò sai URL của Tester (`GmApiClient` gọi đúng endpoint); `19` item không có texture gốc dùng placeholder.
- **Phạm vi chưa kiểm:** Chưa rebuild Release / đóng gói `AO_Patch_v1.0.4.zip` (hoãn theo chỉ đạo user); chưa test live LAN `403` đa thiết bị (đã kiểm xác định trong `Suite 22A`); chưa chụp DPI `125%/150%`.

---

## §59 — GMTool & Client-Server Hardening Batch (13 Issues + Face Veil `ID=1619` Auto-Heal + `P2-1`, `Choice A`, `QA: GO`, `16/16` AC — Đã Commit/Push `origin/Develop`, Chưa Đóng gói `v1.0.4`)

**Thời gian:** 2027-01-01 | **Quy trình:** `PRD Online Game Studio` (`Scale L`: `prd-online-gd` → `prd-online-dev-server` + `prd-online-dev-client` song song → `prd-online-tester` → `prd-online-qa` final **`GO`**).  
**GDD:** [docs/gdd/gm_tool_hardening_v104.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/gm_tool_hardening_v104.md) (`v1.0 — Approved`, `AC-01..AC-16`).

### 1. Nguyên nhân Gốc & 2 Guardrail Sống Còn Từ `prd-online-gd`
- **Crash `装備強化` trên `ID=1619` (`DF=40010022 フェイスヴェール`):** GMTool cho gửi `QTY=101..120`, nhưng `PlayerStateStore.CreateInventoryItem` khóa cứng `QTYLM=100` → `CompositeEquipInfo.Init` (`exportAOJP.c:3686416–3687432`) tạo `vEXPTable = [101..120]` thiếu mốc `100`, nên `SetEXP(..., maxLV=100)` (`L3688803–3688817`) ném `NullReferenceException`. *(Sao `5★ hồng + 2★ vàng` là hiển thị 7★ OG bình thường; ô #3 dấu `×` xám là đồ thời trang thật `40013014 顔墨罰点`.)*
- **Guardrail #1 (`#7` `APIHomePresentReceive`):** `PresentManager__OnReceiveReceive` (`exportAOJP.c:3383220–3383841, L3384446–3384478`, `dump.cs:294929–294932`) dùng cơ chế native **`ERR=0, POP=null, PNT=remaining (non-null), API.PRD=[{ ID, REASON=113 }]`** (`REASON_OVER_LIMIT = 0x71`, EN `APK_SL_7368 = "Exceeds inventory limit"`). Trả `ERR=1` khiến client không cập nhật `PNT`; trả cả `PRD` lẫn `POP` gây bật 2 popup liên tiếp. *(Trong khi `BuyShopComItem` giữ `ERR=1 + POP`.)*
- **Guardrail #2 (`#1` `Choice A` `ID=1619`):** `EquipmentService.ReconcileOnLoadLocked` chạy `SanitizeEquipModelLocked` & `subs.RemoveAll` qua `CanCharacterEquip`; nếu không thêm `bool allowAlreadyEquippedLimitFlood = false`, nâng `ID=1619.QTYLM=120` sẽ tự động tháo `ID=1619` khỏi Hero `Lv 15`. Ngoài ra GD phát hiện ngoại lệ OG `10950010` (`特性継承の証`, `InventoryKind 0 or 1`) và `ShopGachaPriceItem__Init` (`L3583958`) khóa `LotCount ∈ {1, 10}`.

### 2. Tổng hợp 13 Hạng mục Đã Vá (`4 P0 + 4 P1 + 5 P2`)
- **Server / CSV / SmokeTest (`15` file sửa, `prd-online-dev-server`):**
  - [PlayerStateStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/PlayerStateStore.cs): `#1` `CreateInventoryItem` đặt `QTYLM=120, LVCAP=70/80, LVBRK=5/6` cho trang bị `QTY 101..120` & clamp non-equip `<=100`, pre-mark `"equip_qtylm_sync_v1"`; `#5` `MaxWealthAmount=999_999_999` với phép cộng/so sánh `long` (`AddWealthLocked`, `GetWealthAmountLocked`, `TrySpendWealthLocked`).
  - [EquipmentService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/EquipmentService.cs) & [EnhanceService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/EnhanceService.cs): `#1` `Choice A` `allowAlreadyEquippedLimitFlood` trên `CanCharacterEquip`, `SanitizeEquipModelLocked`, `ChoosePartyEquip`, `ChooseSubEquip`, và `ReconcileOnLoadLocked` (`"equip_qtylm_sync_v1"` + `HasQualityLimitMismatchLocked` chạy **trước** sanitize; `BuildFilteredEquipInventoryLocked` & `RecommendPartyEquip` giữ chặt `false`); `NormalizeEnhanceEquipLocked`.
  - [CharaMasterLookup.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/CharaMasterLookup.cs), [IMasterDataRepository.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/IMasterDataRepository.cs), [MasterDataRepository.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/MasterDataRepository.cs): `#6` `IsCatalogPlayable` (`39`) & `IsGachaRecruitable` (`37`, loại `DF=1,2,8,9`); `#9` `IsValidTraitForItem(traitId, itemCateg, itemDf=0)` (`0=equip 375`, `1=item 210`, ngoại lệ `10950010`, loại combat `-1`).
  - [QuestService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/QuestService.cs) & [AuthAndHomeEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/AuthAndHomeEndpoints.cs): `#7` `ReceivePresents` kiểm `rckCur + needSlots > rckMax`, giữ thư tràn trong `s.Presents`, trả `ERR=0, POP=null, PNT=remaining, PRD=[{ ID, REASON=113 }]`.
  - [AlchemyAndShopService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/AlchemyAndShopService.cs): `#1` `ExecuteGachaDisassemble` clamp `<=100`; `#3` `GetShopComDetail` rỗng trả `ShopComDetailData { ITM=[], WTH=[] }`; `#6` `RecruitPlayableCharaLocked` guard `1/2` & `!IsGachaRecruitable`; `#7` `BuyShopComItem` chặn tràn RCK (`ERR=1` + `SRV_MSG_SHOP_RCK_FULL`, không trừ tiền/lượt); `#8` bỏ fallback `10000` hậu Tutorial; `#10` `ExecuteGachaLot` `qtExp: entry.QtExp > 0 ? entry.QtExp : -1`; `#12` bỏ fallback cross-banner ở `GetGachaShow`.
  - [EventService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/EventService.cs): `#13` `BuildHomeBanners` luôn kèm Advent đang bật; `SetActiveAdventSeason(persistCsv:true)` & `PersistEventScheduleCsv` đồng bộ `Enabled`, `ShowHomeBanner`, `ShowGateMapBanner`.
  - [GmToolService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/GmToolService.cs) & [AdminGmEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/AdminGmEndpoints.cs): `#1/#2/#6/#9` query `equipOnly`/`gachaOnly`/`traitScope` & validation `400`; `#10` `QTEXP<=0` auto-compute; `#11` loại trừ `RewardKind`, `LimitKind` (`None=>0`, else `>=1`), `Count 1..99`, `Icon>0`; `#12` `LotCount ∈ {1,10}`, `Price1/Price10` sync, cảnh báo pool rỗng, Chara `Grade 2..5`; `#13` `warnings` không chặn (`EV=28` & trùng Rerun).
  - [GachaPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GachaPool.csv): xóa `4` dòng lỗi `20001,8`, `20001,9`, `20004,8`, `20004,9` (`175` dòng UTF-8 BOM + CRLF, `0` chara lỗi).
  - SmokeTest: [Suite09_Phase1Economy.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite09_Phase1Economy.cs) (`9B-2`: `37` charas) & [Suite22_GmToolStudioAudit.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite22_GmToolStudioAudit.cs) (`22D` + `22K..22Q` phủ `AC-01..AC-14`).
- **WinForms GMTool & Localization (`6` file sửa + `loc_table.bin`, `prd-online-dev-client`):**
  - [GmModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/GmTool/GmModels.cs), [GmMailSenderView.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/GmTool/Views/GmMailSenderView.cs) (`SetNumSafe`, dynamic `120/100`, `_lblMailWarning` `Qty>100` & `Cnt>50`, filtered `PickTraitForSelected` + `Clr`), [GmShopGachaView.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/GmTool/Views/GmShopGachaView.cs) (`63` `SetNumSafe`, `_numShopQtExp.Maximum=5_000_000`, `Count 1..99`, `RewardKind`/`LimitKind`, gắn `_numPriceWthG`, inline `SellOptions` `W:/C:/L:["1","10"]`, Chara `Grade 2..5`, `Qty` reset `QtExp=0`), [GmCatalogView.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/GmTool/Views/GmCatalogView.cs) (gating `_btnGacha` & metadata), [GmEventsView.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/GmTool/Views/GmEventsView.cs) (`YesNo` cảnh báo `EV=28` & trùng Rerun, hiển thị `res.Warnings`).
  - [Localization.csv](file:///e:/PostGitHub/AOPrivateServer/localization/Localization.csv) (`+3/-0` LF): `SRV_TTL_PRESENT`, `SRV_MSG_RCK_FULL`, `SRV_MSG_SHOP_RCK_FULL` → biên dịch `--compile --only-table` (`loc_table.bin` `334,592 B`, `9,639` keys, `SHA-256: A29A60CF73438093E28D17E983BB4D916C871E1ABC5554BB48067B974093A3A9`, `0` diff `bundles/en/` & `banners/en/`).

### 3. Kiểm chứng & Nghiệm thu (`prd-online-tester` + `prd-online-qa` — **`GO`**, `0 × P0, 0 × P1`, `16/16` AC)
- **Tier 1:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`, độc lập cả Tester & QA); full **`SmokeTest PASS=243, FAIL=0`** (`125.09s`, `CatchAllCount=0`); `build_localization.py --verify` (`86,468` rows, `empty_EN=0`, `9,639` keys; QA giải mã trực tiếp `loc_table.bin` khớp 3 khóa); `verify_bundle.py --manifest --check-known` (`8,226` PASS); `scripts/test_hybrid_updater.py EXIT=0` (`5.982 MB < 10.0 MB`, `21` files); HTTP preset (`salve`, Shop `Wealth count=0` & `QTEXP=4,999,953`) `200 OK`, `9` negative HTTP checks `400`, `equipOnly=743`, `chara=39/37`, `trait=585 (375+210)`, `EV=28` warning OK.
- **Tier 2 WinForms & Live MuMu 12 (`<artifact>/gm_hardening_proofs/`):**
  - **WinForms `10/10` PNG (`winforms/`):** `launcher_with_gm_link.png`, `gm_01..gm_09` sạch đẹp, `0` seam/clipping, `_numPriceWthG` + `SellOptions` inline editor + `Trt.../Clr` hiển thị rõ.
  - **Live MuMu 12 (clone cô lập của save thật `ao_private.db`):** `mumu_01_faceveil_1619_enhance.png` (`ID=1619 フェイスヴェール` 6★ **`Lv 1/80 • 品質 120`**, `スキル超強化 Lv15`, **0 crash**), `mumu_01b_hero_equip_with_1619.png` (`E` trên Hero `Lv 15`), `mumu_03_present_prd113_dialog.png` (dialog OG `プレゼントを1件受け取りました。 / ※受け取れなかったプレゼントが 1件あります。 / 所持上限を超過するもの：1件`, Cole `830→1,330`), `mumu_04_present_after_prd113.png` (thư Item giữ lại trong `PNT`, `RCK=100`), `mumu_04b_academy_responsive.png` (badge `1`), `mumu_05_gacha_20001_banner_tap.png` & `mumu_06_gacha_20004_banner_tap.png`.
  - `ao_e2e.py audit`: **`AUDIT_EXIT=0`, `ZERO_ANOMALIES`** (`Catch-All: 0`, `HTTP 5xx: 0`, `Server Ex: 0`, `Unity/Fatal Err: 0`, `LEFTOVER_AO_FRIDA=0`).
  - **`4/4` SHA-256 bảo vệ giữ nguyên:** Dev DB `ao_private.db` (`A856E7E1...` — **vẫn còn `ID=1619 QTY=120/QTYLM=100/LVCAP=60`, sẽ tự chữa ở lần mở server mới kế tiếp**), `base_snapshot_v1.0.0.json.gz` (`3979E9DE...`), JP APK (`048FDC25...`), EN APK (`87E3CC61...`). `0` `config/backups/`, `0` dirty bundle/git commit.
- **Ghi chú `P2` (đã xử lý `P2-1` trước khi push):**
  - `P2-1` (**Đã vá & kiểm chứng PNG** — `GmShopGachaView.cs`): nới cột `"On"` của cả `_gridShop` (L136, `S(36) → S(46)`) và `_gridBanners` (L254, `S(34) → S(46)`) kèm `SortMode = DataGridViewColumnSortMode.NotSortable`; kiểm chứng lại `dotnet build 0W/0E`, `SmokeTest PASS=243/243` (`92.24s`, `CatchAllCount=0`), ảnh `gm_p2_1_proofs/gm_06_shop.png` & `gm_07_gacha.png` hiển thị trọn vẹn `"On"`, `0` tiến trình sót, `4/4` SHA-256 bảo vệ khớp tuyệt đối.
  - `P2-2` (Doc/Code alignment, `Dev Server`, không chặn): với `RewardKind == Wealth`, `GmToolService.cs:1494–1497` chuẩn hóa `effectiveCount = 0, effectiveQty = 50` (khớp `GmShopGachaView.cs:534–535`), khác nhẹ câu mô tả GDD #11 (`Count = 1, Qty = 1`).
- **Phạm vi chưa kiểm:** Chưa đóng gói/kiểm Gate #4 `AO_Patch_v1.0.4.zip` (hoãn theo yêu cầu user); chưa mở live EN APK chụp `SRV_MSG_SHOP_RCK_FULL` / `APK_SL_7368` (đã verify `loc_table.bin` + `--verify`); chưa chụp động các tương tác click `9996`, cảnh báo mail `>50` item, và Gacha WebView stub.

---

## §60 — GMTool UI Performance & Repaint Optimization (`Pkg 1 + Pkg 2`, `QA: GO`, `5/5` AC — Đã commit & push trên `origin/Develop`)

**Thời gian:** 2027-01-01 | **Quy trình:** `PRD Online Game Studio` (`Scale M`: `prd-online-dev-client` → `prd-online-tester` → `prd-online-qa` final **`GO`**; `prd-online-gd`/`artist`/`tech-artist` ngủ `0` token).

### 1. Hai Vấn đề & Nguyên nhân Gốc
1. **Dính màu vàng cũ trên nút lọc `All / Items / Wealth / Characters / Traits` (và tương tự trên `Accounts -> Inventory`):** `AtelierButton.Style` (cùng `VectorIcon`, `CornerRadius`, `UseSerifFont`) là auto-property không gọi `Invalidate()` khi đổi giá trị — nút cũ chỉ hết vàng khi người dùng rê chuột kích hoạt `OnMouseEnter`/`OnMouseLeave`.
2. **Lần đầu mở / chuyển tab bị vỡ mảng "khung xương" rỗng & load chậm:** Constructor khởi tạo cùng lúc 6 tab nặng; chuyển tab không khóa vẽ (`WM_SETREDRAW`) và container chưa `DoubleBuffered`; `AtelierRibbonBar.OnPaint` gọi `LayoutTabs()` → `CreateGraphics()` mỗi frame; lúc mở form gọi trùng `requests`/`backups` và chờ tuần tự `catalog`; `GmIconCache.GetOrQueue` đọc ZIP & decode PNG đồng bộ trên UI thread.

### 2. Thay đổi Đã Triển khai (`10` file dưới `src/AOOfflineServer.Launcher/`, `+747 / -268`; `0` đụng Server/Core/CSV/Bundle/DB)
- [AtelierButton.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/Controls/AtelierButton.cs): Chuyển `Style`, `VectorIcon`, `CornerRadius`, `UseSerifFont` sang backing field tự gọi `Invalidate()` khi đổi giá trị (giữ mặc định & `[DesignerSerializationVisibility(Hidden)]`).
- [GmThemeControls.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/GmTool/Controls/GmThemeControls.cs): Thêm `BufferedPanel`, `BufferedTableLayoutPanel`, `BufferedFlowLayoutPanel` (`DoubleBuffered = true`, `OptimizedDoubleBuffer | AllPaintingInWmPaint`); thêm `GmUiPerf` (`BeginRedrawSuspend`/`EndRedrawResume` dùng `WM_SETREDRAW 0x000B` + `RedrawWindow 0x0185`, `GmDebounce` 150ms, `CreateCoalescedRepaint` ~24ms tự dispose theo `owner.Disposed`); gỡ bỏ hoàn toàn `CreateGraphics()` khỏi `AtelierRibbonBar` (`_layoutDirty` + `e.Graphics` + `TextRenderer.MeasureText`); nâng cấp `AtelierItemPickerDialog` & `AtelierQuickJumpDialog` (buffered layout, debounce 150ms, coalesced icon repaint).
- [GmIconCache.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/GmTool/GmIconCache.cs): Thêm `WarmZipAsync` & `WaitForPendingIconsAsync`; `GetOrQueue` **0** I/O hoặc decode đồng bộ trên UI thread (LRU hit trả ngay, miss trả placeholder + đẩy nền `SemaphoreSlim(4,4)`, callback chạy **ngoài** `_zipLock`/`_lruLock`/`_cbLock`, bắt `ObjectDisposedException` khi shutdown).
- [GmToolForm.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/GmTool/GmToolForm.cs): Buffered host/root/panels, nền đặc cho nút trên bar phẳng; **Lazy View Creation** (`_vServer` eager, 5 tab còn lại `Ensure*View()`), **Shared Catalog Cache** (`EnsureCatalogLoadedAsync` chạy nền & `Task.WhenAll` song song cho `mail`/`shopgacha`); khử gọi API trùng khi mở form (`PollOverviewAsync(false)` + `onBackupCountUpdated`); bọc `SwitchTabAsync` bằng `try/finally` `BeginRedrawSuspend`/`EndRedrawResume` + cache-first switching (`_loadedTabs`, `_switchSeq`); bổ sung 2 ảnh kiểm chứng bấm đổi filter không rê chuột `gm_10_catalog_filter_click.png` & `gm_11_accounts_inv_filter_click.png`.
- **6 Views (`GmServerDashboardView.cs`, `GmAccountsView.cs`, `GmMailSenderView.cs`, `GmCatalogView.cs`, `GmEventsView.cs`, `GmShopGachaView.cs`):** Buffered containers, nền đặc cho nút trên card phẳng, `CreateCoalescedRepaint` thay per-row `InvalidateRow`, `GmDebounce(150)` cho ô tìm kiếm (`Catalog`, `Accounts`, `Events`), `ApplyCatalog`/`TestClickKindChip`/`SelectSubTab`/`TestClickInventoryBucket`/`onBackupCountUpdated`, và đảm bảo `EnsureSplit`/`EnsureSplitters` chạy sạch khi tab lazy hiện lần đầu.

### 3. Kiểm chứng & Nghiệm thu (`prd-online-tester` + `prd-online-qa` — **`GO`**, `0 × P0, 0 × P1`, `5/5` AC)
- **Tier 1:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`, QA `1.94s` / Tester `2.13s`); full **`SmokeTest PASS=243, FAIL=0`** (`96.17s`, `CatchAllCount=0`); audit `CreateGraphics` = `0`, icon-callback `InvalidateRow` = `0`, hardcode path = `0`.
- **Tier 2 WinForms (`<artifact>/gm_ui_perf_proofs/`):**
  - `--capture-gm-ui`: **`12` PNG** (`ELAPSED_MS=10592`, `GM_CAPTURE_EXIT=0`). [gm_10_catalog_filter_click.png](file:///C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/gm_ui_perf_proofs/gm_10_catalog_filter_click.png) chỉ **`Items`** vàng (`All/Wealth/Characters/Traits` tối `Glass`); [gm_11_accounts_inv_filter_click.png](file:///C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/gm_ui_perf_proofs/gm_11_accounts_inv_filter_click.png) chỉ **`Rucksack`** vàng (`Container/Equipped/Cosmetic` tối `Glass`); tất cả splitter mở đúng chiều rộng, cột `"On"` sắc nét.
  - `--capture-ui` (hồi quy `AtelierButton` trên Launcher chính): **`6` PNG** (`ELAPSED_MS=5364`, `popover-open/close` & `drawer-open/close` `avgPaintMs=9.07–11.44ms`, `0` seam).
  - **An toàn:** `OnShown` gọi đúng `×1` mỗi endpoint (`overview`, `requests`, `backups`, `catalog`); `LEFTOVER_AO=0`, `CONFIG_BACKUPS_EXISTS=False`, **`4/4` SHA-256 bảo vệ giữ nguyên** (`ao_private.db`: `A856E7E1...`).
- **2 ghi chú `P2` nhỏ không chặn (từ QA):**
  - `P2-1` (Test-capture ordering artifact trong `CaptureAllViewsAsync`, **không phải bug UI thật**): `gm_07_gacha.png` gọi `WaitForPendingIconsAsync(2000)` ngay sau `SelectSubTab(1)` trước `WM_PAINT` đầu của `_gridPool` nên `20090001` hiện placeholder `"I"` (đã xác nhận decode & vẽ sắc nét ở `gm_11_accounts_inv_filter_click.png` ngay sau đó; `_repaintPool` tự vẽ lại sau ~24ms khi dùng thật).
  - `P2-2` (Vệ sinh lock phòng thủ): trong `GmIconCache.Dispose`, `_pendingDispose` drain ngoài `lock (_lruLock)` (lành tính vì `_disposed = true` đã đặt trước).
- **Phạm vi chưa kiểm:** Chưa đóng gói `AO_Patch_v1.0.4.zip` (sẽ nghiệm thu Gate #4 ở §61); log `srv_18196.log` ngắt flush sau dòng 52 lúc tắt server test (đã xác nhận đủ dữ liệu trên 12 PNG); không chạy lại MuMu 12 E2E vì chỉ sửa WinForms UI.

---

## §61 — Phát hành `AO_Patch_v1.0.4.zip` (`Latest` — `hoanprd/AOOfflineServer-Updates`) & Nghiệm thu Gate #4 Clean-Machine (`2027-01-01`)

### 1. Thông số Gói Vá Tích lũy (`v1.0.0 → v1.0.4`)
- **Commit mã nguồn trên `origin/Develop`:** `ef1326d` (§58–§59 `Atelier GM Console` + 13-Item Hardening + `P2-1`) → `fae3ae2` (§60 `GMTool UI Perf & Repaint Fix`).
- **Release URL:** `https://github.com/hoanprd/AOOfflineServer-Updates/releases/tag/v1.0.4` (`AO_Patch_v1.0.4.zip` + `latest.json`).
- **Gói vá:** [AO_Patch_v1.0.4.zip](file:///e:/PostGitHub/AOPrivateServer/dist/patches/v1.0.4/AO_Patch_v1.0.4.zip) (`55,714,221 B` = **`53.13 MB`**, `24` file / `25` entries, `0` xóa, `0` blacklist, `0` hardcode path, `CRC=None`).
- **SHA-256:** **`18a4d5feb573d98d5210305bbb6e1b0a8b8e043505382ab81d169806410b1ceb`** (khớp `latest.json` live).
- **`minBaseVersion="1.0.0"`, `minApkVersion="1.0.0"`, `includesLauncher=true`:**
  - `AOOfflineServer.Launcher.exe` (`54,477,363 B`, SHA `c1b269c02181e3b0e2261d48d5a45b89f0bf9bbc2843885111fe4923a0813aaf`)
  - `server/gm/gm_icons.zip` (`3,092,324 B`), `localization/compiled/loc_table.bin` (`334,592 B`), `TreasureHuntCatalog.csv` (`16,180 B`), `GachaPool.csv` (`6,981 B`), `server/AOOfflineServer{.Core,}.dll/.exe`, `CustomBundles/` (`2728cf...`, `730cf7...`, `custom_manifest.json`), `loc_manifest.json`. *(Gói `53.13 MB` > `10 MB` Discord → phát hành qua GitHub Releases.)*

### 2. Nghiệm thu Gate #4 Clean-Machine Real Patch (`prd-online-tester` — **`PASS`**)
- Giải nén sạch `dist/AOOfflineServer_Win64_v1.0.zip` vào `%TEMP%\ao_gate4_v104_20270101_151642` → nạp chính file `AO_Patch_v1.0.4.zip` thật (`AO_SKIP_POST_SWAP_RELAUNCH` bỏ trống, `ANDROID_ADB_SERVER_PORT=5052`).
- **Self-swap thật:** `OLD_LAUNCHER_EXIT=0`, `Ok=true, NewVersion="1.0.4", FilesApplied=24, FilesDeleted=0, RequiresLauncherSelfSwap=true`; Launcher `v1.0.4` tự relaunch (`PID=18888`, SHA khớp `c1b269c0...`), `server/version.json = "1.0.4"`, `server/gm/gm_icons.zip = 3,092,324 B`, `_patch_staging`/`*.bak`/`*.new`/`*.cmd` = `0`, `APP_EVENT_ERRORS=0`.
- **UI & Server độc lập (`port 18197`, `gate4_v104_proofs/`):**
  - Bare `v1.0.0 + v1.0.4`: `health 200 ok (tables=49, customBundleCount=8226)`, `overview 200 ok (gmIconsPackReady=True, gmIconsCount=1736)`, `EV=14/32/63` (`jp_banner_ev_{14,32,63}.png` `200 OK`), `5` Gacha banners (`0` `DF=8/9`).
  - Với `--AOServer:MasterDataDir` chỉ đọc: catalog `chara(gachaOnly)=37`, `item(equipOnly)=743`, `trait=585`, `all=2,319`; `--capture-gm-ui` (`ELAPSED_MS=8638`, `EXIT=0`) xác nhận `launcher_with_gm_link.png` (`v1.0.4`, `GM Tool`), `gm_01_server.png` (`1,736 Icons`), `gm_10_catalog_filter_click.png` (`Items` vàng duy nhất), `gm_08_picker_dialog.png`, `gm_07_gacha.png` (`On` sắc nét; cùng `P2-1` capture-order race `"I"` trên `20090001`). `/admin/shutdown`: `WAL_LEN=0`, `Catch-All=0`, `Exception=0`.
- **Vòng đời tiến trình & Dọn dẹp:** `WM_CLOSE` (`EXITED=True, EXIT_CODE=0, LEFTOVER_AO=0, LEFTOVER_TEMP_ADB=0`), `Stop-Process -Force` (`LEFTOVER_AO=0, LEFTOVER_TEMP_ADB=0`), xóa `%TEMP%\ao_gate4_v104_20270101_151642` thành công **ngay lần #1** (`STILL_EXISTS=False`).
- **Toàn vẹn:** `git status --short` rỗng, `config/backups` = `False`, `4/4` SHA-256 bảo vệ khớp tuyệt đối (`ao_private.db`: `A856E7E1...`).
- **Phạm vi chưa kiểm:** Không gửi trực tiếp MessagePack mã hóa `POST /home/Enter` từ PowerShell (đã xác minh `ACTIVE_HOME_BANNERS=3` qua `/admin/events` + 3 PNG `200 OK`, cùng `SmokeTest` & live MuMu trước đó); không giải nén toàn bộ `AOBundle.zip` (`3.1 GB`) vào `%TEMP%` mà gắn `--AOServer:MasterDataDir` chỉ đọc; không kích hoạt gameplay `GetOrLoadLocked` trên bản clone ở bước HTTP read-only (migration `equip_qtylm_sync_v1` đã kiểm chứng live trên MuMu ở §59).

---

## §62 — Phát hành `AO_Patch_v1.0.5.zip` (`Latest` — `hoanprd/AOOfflineServer-Updates`) & Nghiệm thu Gate #4 Clean-Machine (`2027-01-02`)

### 1. Thông số Gói Vá Tích lũy (`v1.0.0 → v1.0.5`)
- **4 commit mã nguồn trên `origin/Develop` (từ `v1.0.4` `3b6de89`):**
  - `eb03db6` — `fix(gmtool): align Gacha DispOrder, MailWithdraw nullables & AdventSeason bilingual DTOs`
  - `0a45935` — `feat(degree): add tiered R-A title rewards, auto-grant present box & M-C catch-up migration`
  - `04845ad` — `fix(login-bonus): emit preview sheetId+1 on Day 7 repeat cycle to prevent UI freeze`
  - `9b02e7f` — `fix(dungeon): omit inactive PartsProcedural QuestAreas & add per-quest FloorQuestGate (Sheet No.11)`
- **Release URL:** `https://github.com/hoanprd/AOOfflineServer-Updates/releases/tag/v1.0.5` (`publishedAt: 2027-01-01T17:26:21Z`, `AO_Patch_v1.0.5.zip` + `latest.json`, HTTP `302` live CDN OK).
- **Gói vá:** [AO_Patch_v1.0.5.zip](file:///e:/PostGitHub/AOPrivateServer/dist/patches/v1.0.5/AO_Patch_v1.0.5.zip) (`55,755,167 B` = **`53.17 MB`**, `26` file / `27` entries, `0` xóa, `0` blacklist, `0` hardcode path, `CRC=None`).
- **SHA-256:** **`df82a79f1ba34b9abba1cbed7e6e296d6d1c0e9fc58f9ddd36ddceeaec1863e5`** | `latest.json`: `1,565 B`, `SHA-256 = 5b0eb820527493ad5c2c385155a65eb7fbfb588587f567909365d5ca188e2e8b`.
- **`minBaseVersion="1.0.0"`, `minApkVersion="1.0.0"`, `includesLauncher=true`:**
  - `AOOfflineServer.Launcher.exe` (`54,477,363 B`, SHA `94f11871818eab3ba75a8c3b89f2f98b64b4d159d57fa8b6d1a6ee91755e72f3`)
  - `config/table/GachaBanner.csv`: xuất từ `HEAD` sạch (`2,244 B`, SHA `ef327adc4116da328cc085e306cb03f941994909ec786dfc0157a2d856f561b6`), loại trừ hoàn toàn chỉnh sửa cục bộ `E60B1ABF...` (giữ nguyên trên working tree người dùng).
  - `config/table/DegreeMissionRules.csv` (`94,728 B`, `lf_eq=True` vs `HEAD`, `809/810` populated), `config/table/DungeonAnchorAlias.csv` (`5,620 B`, `lf_eq=True` vs `HEAD`, `47` active / `27` `FloorQuestGate`), `localization/Localization.csv` (`10,054,315 B`, `exact=True`), `localization/compiled/loc_table.bin` (`356,304 B`, SHA `e9b253a2...`, `11,290` keys, `1,647` EN degree titles), `server/gm/gm_icons.zip` (`3,092,324 B`), `server/AOOfflineServer{.Core,}.dll/.exe`.

### 2. Nghiệm thu Gate #4 Clean-Machine Real Patch & QA Sign-Off (`prd-online-tester` `6/6 PASS` + `prd-online-qa` **`GO`**, `0 P0 / 0 P1 / 0 P2`)
- Giải nén sạch `dist/AOOfflineServer_Win64_v1.0.zip` vào `%TEMP%\ao_gate4_v105_20270102_002003` (`ANDROID_ADB_SERVER_PORT=5053`) → áp dụng trực tiếp `AO_Patch_v1.0.5.zip` (`AO_SKIP_POST_SWAP_RELAUNCH` bỏ trống).
- **Self-swap thật (`G4-01/G4-02`):** `OLD_LAUNCHER_EXIT_CODE=0`, `Ok=true, NewVersion="1.0.5", FilesApplied=26, FilesDeleted=0, RequiresLauncherSelfSwap=true`; Launcher `v1.0.5` tự relaunch (`PID 22472`, SHA `94f11871...`), `server/version.json = "1.0.5"`, `GachaBanner.csv` = clean `HEAD` (`ef327adc...`), `_patch_staging`/`*.bak`/`*.new`/`*.cmd` = `0`, Windows App Event errors = `0`.
- **UI & Server độc lập (`port 18198`, `gate4_v105_proofs/`, `G4-03/G4-04/G4-05`):**
  - `GET /health`: `200`, `configTables=49`, `customBundleCount=8226`, `catchAllCount=0`; `GET /admin/gm/overview`: `200`, `gmIconsCount=1736`.
  - `POST /admin/gm/gacha/banner/save` (`20004`, `dispOrder="40"`): **`200 OK`** (backup trong `%TEMP%\...\config\backups\`); `GET /admin/gm/events`: `200 OK` (`ADVENT_COUNT=19`, bilingual DTOs OK); `POST /admin/gm/mail/withdraw` nullable: `400` JSON sạch (không lỗi `Invalid JSON payload`/`500`).
  - `server_gate4_save.log`: `LOG_LINES=66, SUSPICIOUS_HITS=0`, `server_gate4_err.log = 0 B`, `/admin/shutdown`: `WAL_EXISTS=False, WAL_LEN=0`. *(Lưu ý: `Catch-All=1` trên `gm_01_server.png` do probe ban đầu gọi nhầm `PUT /admin/gm/gacha/20004` thay vì `POST /admin/gm/gacha/banner/save`; đã xác nhận sạch ở `server_gate4_save.log`.)*
  - Visual PNG: `launcher_ui/ui_new_01_main.png` (`1450x825`), `gm/launcher_with_gm_link.png` (`v1.0.5`, `GM Tool`), `gm/gm_01_server.png`, `gm/gm_07_gacha.png`, `gm/gm_10_catalog_filter_click.png` sắc nét. *(`launcher_v105_relaunch.png` `1160x660` là artifact DPI của `PrintWindow` bên ngoài ở màn `125%`, không phải lỗi DPI Launcher.)*
- **Vòng đời tiến trình & Dọn dẹp (`G4-06`):** `WM_CLOSE` (`EXIT_CODE=0`, `LEFTOVER_AFTER_WM_CLOSE=0`), `Stop-Process -Force` (`LEFTOVER_AFTER_FORCE_KILL=0`), xóa `%TEMP%\ao_gate4_v105_20270102_002003` **ngay lần #1** (`TEMP_EXISTS=False`).
- **Toàn vẹn:** `git status -s` chỉ có ` M config/table/GachaBanner.csv` (`E60B1ABF...`), `4/4` SHA-256 bảo vệ khớp tuyệt đối (`ao_private.db`: `BCC70B94...`).
- **Phạm vi chưa kiểm:** Không gửi lại MessagePack gameplay mã hóa trực tiếp từ PowerShell hoặc chạy lại MuMu E2E trên bản `%TEMP%` (đã qua `SmokeTest 259/259` và MuMu live E2E trên đúng mã `9b02e7f` trước khi đóng gói); chỉ test nâng cấp trực tiếp `v1.0.0 → v1.0.5` (`minBaseVersion="1.0.0"`), chưa chạy multi-hop `v1.0.0 → v1.0.4 → v1.0.5`.



