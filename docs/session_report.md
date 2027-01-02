# AOPrivateServer — Báo Cáo Phiên Làm Việc (`§50+`)

> **Archive:** Toàn bộ `§1–§49` (`2026-12-12 → 2026-12-28`, bản `v1.0.0–v1.0.1`) được lưu trữ nguyên vẹn tại [docs/archive/session_report_v1_0_0_s01_s49.md](file:///e:/PostGitHub/AOPrivateServer/docs/archive/session_report_v1_0_0_s01_s49.md).
> **Sổ nợ `P2` tập trung:** [docs/p2_debt_register.md](file:///e:/PostGitHub/AOPrivateServer/docs/p2_debt_register.md).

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




---

## §63 — Tổng Nghiệm Thu Toàn Studio (`v1.0.0–v1.0.5`), `/learn L-1` (`PRD Online Game Studio v2.2.0`) & Backlog `D1 + D2` (`2027-01-02`)

- **Phạm vi người dùng duyệt:** `L-1` (Gói A Plugin `v2.2.0` + Gói B Rules + Gói C Skills/References/Hooks) + **`D1`** (Xoay vòng `HANDOFF.md` / `session_report.md` + `docs/p2_debt_register.md`) + **`D2`** (`.gitattributes` + `scripts/build_patch.py --from-git-head` + `scripts/test_hybrid_updater.py`). Toàn bộ **`D3–D5`** được ghi mã `DEBT-001..DEBT-016` tại [docs/p2_debt_register.md](file:///e:/PostGitHub/AOPrivateServer/docs/p2_debt_register.md) (`DEBT-001..DEBT-026` tổng cộng) cho đợt **`v1.0.6`** / **`APK v1.1`**.
- **Phát hiện kiểm toán chỉ đọc từ 7/7 agent:** `DEBT-001` (`GmIconCache.cs` `_pendingDispose` dual-lock/unlocked `Dispose()`), `DEBT-002` (`scene_pairs` `106/107` thiếu `rename_single_cab`/`m_AssetBundleName`), `DEBT-003` (`fx_aura_0003` `mag_shift=False` & `key3+`), `DEBT-012` (`19` icon thiếu là item thật `聖氷`/`真妖精郷`), `DEBT-025` (`build_patch.py` dirty key mapping cho `config/gm/gm_icons.zip → server/gm/gm_icons.zip`), `DEBT-026` (`studio_dashboard_mcp.py` `int()` guard cho `defect_counts`).
- **Kết quả kiểm chứng `prd-online-tester` & `prd-online-qa` (`AC-01..AC-07`, Verdict: `GO_WITH_NOTES` — `0 P0 | 0 P1 | 1 P2`):**
  - `AC-01` **PASS:** JSON OK (`plugin.json == 2.2.0`), `py_compile` `4/4` `rc=0`, QA quét `13/13` file plugin global **`leaks=0`**.
  - `AC-02` **MINOR NOTE (`DEBT-026`):** `_render_dashboard_html()`, backfill state cũ `v2.1.0`, `toFileUri` động, XSS `esc()`, `reset_session` sạch; `defect_counts` chuỗi không phải số (`"abc"`) gây `ValueError` → ghi sổ `DEBT-026` (`v2.2.1`).
  - `AC-03` **PASS:** `global-rules` `10,523 B`, plugin `rules/AGENTS.md` `6,468 B`, `AOPrivateServer/AGENTS.md` `10,129 B`, `protocol_pitfalls.md` `22,856 B` (nguyên vẹn), `protocol_pitfalls_post_v1.md` `7,471 B` (`#46–#58`).
  - `AC-04` **PASS:** `ao_hook.py` `270 L`, `session-start`, `pre-invocation(0/1)` & `pre-tool` `11/11` (`5 deny / 2 ask / 4 allow`, gồm cả `git push origin HEAD:main → ask`; hook thực chiến đã live-block lệnh test chạm `Caches`).
  - `AC-05` **PASS:** Đã vá `1` hit `C:\Users\DELL` tại `ao-og-research/SKILL.md:30` → `<LocalVideoReferenceDir>\AtelierOnlineVideoDocument\`; QA quét `.agents/**` xác nhận **`personal_path_hits=0`**, `stale=[]`, `missing=[]`.
  - `AC-06` **PASS:** `HANDOFF.md` `7,393 B`, `HANDOFF_history_v2.md` `116,028 B`, `session_report_v1_0_0_s01_s49.md` `300,462 B` (`§1–§49` lossless), `session_report.md` (`§50–§63`), `p2_debt_register.md` (`DEBT-001..DEBT-026`).
  - `AC-07` **PASS:** QA tự chạy `python scripts/test_hybrid_updater.py EXIT=0` (Cases `1, 2, 3A–3C, 5 --from-git-head delta=6.017 MB, 5B dirty blocked`), mutex exit `1`, `0` noise CRLF/LF từ `.gitattributes`, `4/4` SHA-256 bảo vệ + `GachaBanner.csv` (`E60B1ABF...`) giữ nguyên.
- **Git:** Chưa `git commit` / `git push` (chờ người dùng yêu cầu).

### Cập nhật bổ sung `v2.2.1` (`P1 + O1` — Dashboard ScrollView Popover, `color-scheme` & Đóng `DEBT-026`)
- **Nguyên nhân gốc:** [dashboard.html](file:///C:/Users/DELL/.gemini/config/plugins/prd-online-game-studio/ui/dashboard.html) thiếu `color-scheme` nên `<select id="sessionSelect">` gốc (kế thừa chữ sáng `#e8ecf4`) bị Windows Chromium vẽ nền trắng đặc `#ffffff` (`19/20` phiên trắng chữ) và bung thẳng `20` phiên không ScrollView/tìm kiếm.
- **Đã triển khai:** Thay bằng Custom Accessible ScrollView Session Popover (`#sessionPicker`, `color-scheme: dark/light`, palette đục, `max-height` + `overflow-y: auto`, tự kẹp/lật viewport, tìm nhanh, nút `×` xóa phiên, `↑/↓/Enter/Esc`, giữ popover/search/scrollTop qua polling, ScrollView bảng AC/Timeline + sticky header); `studio_dashboard_mcp.py` thêm `_safe_nonneg_int()` (**`DEBT-026 = DONE`**) + làm giàu `sessions[]` summaries (`qa_verdict`, `ac_qa_pass`, `ac_total`); thêm **WebView / MCP App UI Checklist** vào `rules/AGENTS.md`, `agents/{dev-client,tester,qa}.md`, `SKILL.md`; đồng bộ `AGENTS.md` / `ao_hook.py` lên `v2.2.1`.
- **Kiểm chứng (`prd-online-tester` `5/5 PASS` + `prd-online-qa` **`GO_WITH_NOTES`**, `0 P0 | 0 P1 | 1 P2: DEBT-027`):** `0` AO leak trên `13/13` file plugin, `DEBT-026` pass `15` đầu vào xấu, **5/5 PNG Chrome headless thật** (`dashboard_v221_proofs/`, true `380px` & `1100px`, Dark & Light, mở popover & lọc `"v1.0.5"`), `6/6` SHA-256 (`studio_state.json`, `4` file bảo vệ, `GachaBanner.csv`) giữ nguyên.

---

## §64 — Triển Khai Sẵn `D3–D5` & Nợ `P2` (`DEBT-001..DEBT-025`) Cho `v1.0.6` Trên `Develop` (Chưa Đóng Gói Patch) (`2027-01-02`)

- **Phạm vi & 6 quyết định người dùng chốt (GDD [v106_debt_d3_d5_hardening.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/v106_debt_d3_d5_hardening.md) `v1.2 — Approved`):**
  - `DEBT-013` (`10120001 竹` Bamboo): **`B-A`** (Area 6 Grass Normal `Weight=25`, cân bằng `25/25/25/25`).
  - `DEBT-012` (`19` icon thiếu): **`PA-A`** (`19` OG sibling fallback trong `config/gm/icon_overrides.json`, `applyToBundles: false` → `gm_icons.zip missing=0`).
  - `DEBT-015` (Mirror `106/107` bụi tím): **`MD-A`** (giữ filter `MasterCameraFilterInfo`, không chèn particle UnityPy).
  - `DEBT-024` (`90` EN banners): **`EN-B`** (đã có `90/90` trong `AO_BundlePack.zip` & `base_snapshot_v1.0.0.json.gz`, giữ diff-only).
  - `DEBT-003` (`fx_aura_0003` & `4` maze FX): **`FX-A`** (giữ `fx_aura_0003 mag_shift=False`, lặp động `m_NumColorKeys` khi `mag_shift && Additive`).
  - `DEBT-022` (Wave 2 Nhóm B): **`W2-A`** (vá `P2-4/6/8/9`, đóng `P2-5` `WONTFIX` do `0` APK callers).
  - **Ràng buộc:** Push lên **`origin/Develop`**, **KHÔNG** đóng gói `AO_Patch_v1.0.6.zip` (`dist/patches/v1.0.6/` không tồn tại), **KHÔNG** chạm `config/table/GachaBanner.csv` (`E60B1ABF...`) hay 4 file bảo vệ.

- **Tóm tắt triển khai theo Wave:**
  - **Wave 2A (`prd-online-dev-server` + `prd-online-artist`):**
    - Tách **`50`** shared wire DTOs sang `src/AOOfflineServer.Core/GmContracts/` (`GmCommonContracts`, `GmAccountContracts`, `GmMailContracts`, `GmEventShopGachaContracts`); `GmToolService.cs` `21/21` public methods typed; `AdminGmEndpoints.cs` bắt `JsonException` thay toàn bộ bare `catch`.
    - `AOOfflineServer.csproj` thêm `InternalsVisibleTo("AOOfflineServer.SmokeTest")`; gỡ sạch reflection ở `Suite22/23/24`.
    - `GatherDropPool.csv:252` (`10120001 竹 W=25`, `BOM+CRLF`); `QuestAndPartyEndpoints.cs:248` trả `PNT/DMS/GT/REG`; `Suite23 23H` assert cứng `loc_table.bin`; `TreasureService`/`QuestService` bỏ dead code & truyền `s` vào `SyncInventoryCounts`; `AlchemyAndShopService:1179` fallback `Item #DF`/`Wealth #DF`; `FieldService` snapshot `_store.Config`.
    - Tooling/CI: `re_lookup.py` (`fn`/`prefab`/`routes-audit` `0` mismatch, `23` leaf + `2` base offline-excluded), `build_patch.py` (reverse dirty-map `server/gm/gm_icons.zip -> config/gm/gm_icons.zip` + `--auto-launcher`), `Suite25_GlobalInvariantAudit.cs` (`25A..25D`, `--suite Suite25`), `scripts/verify_gate4.py` (cô lập `%TEMP%`).
    - Art: tạo `config/gm/icon_overrides.json` (`1` force + `19` fallback), bỏ hardcoded dict trùng ở `build_gm_icons.py` & `build_tutorial_bundles.py:3434-3464`, rebuild **`config/gm/gm_icons.zip`** (`3,114,742 B`, `1,736` PNG, **`missing=0`**), thêm `--check-art` vào `verify_bundle.py`.
  - **Wave 2B (`prd-online-tech-artist` + `prd-online-dev-client`):**
    - Tech-Art: `build_tutorial_bundles.py` bổ sung asserts `scene_pairs` (giữ native AB/`BuildPlayer-*`, không gọi `rename_single_cab`) + vòng lặp động `m_NumColorKeys` (`FX-A`); `verify_bundle.py` thêm `--check-tech-art` (`102` non-audio bundles, `0` collisions, shader allowlist `AltMat_AreaChanger_AsyncReq`, `unity_version` summary).
    - Client: `GmModels.cs` chuyển sang `AOOfflineServer.Core.GmContracts` (chỉ còn `2` UI-only types); `GmIconCache.cs` gom `_pendingDisposeLock` leaf lock; `GmToolForm.cs` thêm `FlushPaint()` trước `WaitForPendingIconsAsync(2000)`; `PatchService.cs:729` CSV exact PID match; `MainForm.DialogsAndCapture.cs` thêm nút thứ 4 `Save Bind` (`494/528px`, `Close`/`Esc` hủy sạch); `build_localization.py:2150-2153` assert per-row `has_cjk` cho `205/206_DESC`.
  - **Targeted fix sau Tester (`AC-08` — `scripts/verify_gate4.py`):** `AOOfflineServer_Win64_v1.0.zip` không ship `data/master/*.json` nên server sandbox thiếu `MasterDataDir` (`400 Invalid priceWealthDf 1.`). Đã bổ sung `--master-data-dir`/`--spawn-list-dir` + portable read-only auto-resolve từ `appsettings.Local.json`/env, fail-fast mutex `Local\AOOfflineServer_Launcher_SingleInstance`, và gửi Win32 `PostMessageW(hwnd, WM_CLOSE)` thật cho borderless `MainForm` (`EXIT=0`, `37s`).

- **Kiểm chứng & Nghiệm thu (`prd-online-tester` + `prd-online-qa`):**
  - **QA Verdict:** **`GO_WITH_NOTES`** (`0 × P0 | 0 × P1 | 0` nợ `DEBT-xxx` mới; **`14/16 PASS` + `2 PASS_WITH_NOTE` [`AC-15`, `AC-16`]**).
  - **Tier-1:** `dotnet build 0W/0E`, `Suite25 PASS=4/0 (1.61s)`, full `SmokeTest PASS=263/0 (111.19s, CatchAllCount=0)`, `verify_bundle.py --manifest --check-known EXIT=0 (12.6s)`, `build_gm_icons.py --verify EXIT=0 (missing=0)`, `build_localization.py --verify EXIT=0`, `re_lookup.py routes-audit EXIT=0`, `test_hybrid_updater.py EXIT=0` (bắt sống reverse dirty-map `gm_icons.zip`), `verify_gate4.py` (`v1.0.5`) **`EXIT=0 (37s, 0 leftovers, %TEMP% cleaned)`**.
  - **WinForms / Concurrency / MuMu 12:** `GmIconCache` stress `1,800` ops `0` lỗi; `gm_07_gacha.png` hiện đúng icon `20090001` (`0` placeholder `"I"`); `lan_dialog_{100,125,150}dpi.png` `4` nút gọn 1 hàng; `PatchService` CSV PID test PASS; MuMu `Relaunch #2` (`logcat_clean2.txt = 0 B`, `AUDIT_CLEAN_EXIT=0`), `Area 6` unlocked, `Mirror 106` live filter tím sạch (`0` pink shader).
  - **Phạm vi chưa kiểm:** Chưa đi bộ thu hoạch vật lý tại `Area 6 Grass` và chưa tap hoàn thành 1 ExtraQuest live trên UI MuMu (đã phủ bởi `Suite25 25A` + `QuestAndPartyEndpoints.cs` + `SmokeTest 263/263`); chưa đóng gói `AO_Patch_v1.0.6.zip` theo đúng yêu cầu user.
  - **Đóng sổ `docs/p2_debt_register.md`:** `18` `DONE (v1.0.6)` + `DEBT-022` (`P2-4/6/8/9 DONE, P2-5 WONTFIX`) + `3` `CLOSED/WONTFIX` (`014, 015, 024`); giữ `OPEN` đúng `4` mục (`DEBT-010, 016, 023, 027`).
  - **Protected SHA-256 & Hygiene:** `4/4` file bảo vệ + `GachaBanner.csv` (`E60B1ABF...`) khớp nguyên 100%, `dist/patches/v1.0.6/` không tồn tại, `0` hardcoded drive path trên `36/36` file non-doc mới/sửa.

### §64.1 — Vá 6 Lỗi Lệch Định Dạng / Ghi Đè Âm Thầm Khi Save Trong GMTool (`Scale S`, `Develop`-only)
- **Phạm vi (5 file code/test):** Hoàn sạch `config/table/GachaBanner.csv` về `HEAD` sau khi xác định chính nút Save Banner gây lệch `PriceWealthDF: 1 → Cole` & `SellGrpID: 20004 → 200041`. Vá trọn 6 mục:
  1. `GmToolService.SaveGachaBanner` ghi số ID `PriceWealthDF` thay tên enum; `GameConfigStore.LoadGachaBanners` chuyển sang `ParseFlexibleWealthType`.
  2. `GmShopGachaView.SaveBannerAsync` bảo toàn `SellId`, `SellGrpId`, `LotCount` gốc của banner (server ưu tiên `req.LotCount` hợp lệ).
  3. Lọc `opt1`/`opt10` theo `WealthDf == PriceWealthDF` ở cả `GmToolService` & `GmShopGachaView` (không còn đổi `Price10: 0 → 1` trên banner `20002`).
  4. `GmShopGachaView` bảo toàn `Categ`, `Icon`, `Img` và hỗ trợ `BannerImg` custom/unbound (`SelectedIndex = -1` + `_unboundBannerImg`).
  5. `SaveShopItem` & `GmShopGachaView` chuẩn hóa `Wealth` `QtExp = 0` (khớp `90/90` dòng CSV gốc, giữ `""` cho auto-compute `Item`/`Pack`).
  6. `SaveGachaPool` chèn lại đúng vị trí cũ (`InsertRange`), không đẩy xuống cuối file; `GmEventsView` bổ sung `_bindingEvent` + `_unboundBannerFile` tránh stale dropdown ghi đè `BannerFile`.
- **Kiểm chứng (`prd-online-tester` `5/5 PASS`):** `dotnet build 0W/0E (29.02s)`, `Suite22 PASS=19/0` (`22M` `QtExp: 0`, **`22S` byte-for-byte zero-diff trên cả 5 bảng CSV**: `gb=True, sh=True, gp=True, ev=True, adv=True`), Full `SmokeTest` **`PASS=264, FAIL=0` (`98.30s`, `CatchAllCount=0`)**, `--capture-gm-ui` (`gm_05/06/07` sạch, `Catch-All: 0`), `0` dirty CSVs, `4/4` SHA-256 bảo vệ khớp nguyên, `dist/patches/v1.0.6/` không tồn tại.
- **Docs đồng bộ:** `HANDOFF.md`, `docs/gdd/gm_tool_hardening_v104.md` (`QtExp = 0` cho `Wealth`).
