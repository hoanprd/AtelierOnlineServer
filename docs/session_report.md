# Báo cáo Phiên làm việc — AOPrivateServer (2026-12-10: Nghiệm thu Live 100% M1 → M7 Tutorial → Clear Chương 1 & Mở Khóa Chương 2)

> **Cập nhật lúc:** 2026-12-10 23:23 (+07:00)  
> **Kết quả tổng thể: HOÀN TẤT 100% M1 → M7 (`SkipForceTutorial = false`)**
> - **M1 → M3 (Tạo nhân vật `パーズ` → Prologue → Area 99 + Voice JP):** **ĐÃ XONG & NGHIỆM THU LIVE** (`m1_chara_create_live.png`, `m2_mq01_020_done.png`, `m3_area99_tutorial.png`, `m3_wolf_win.png`, `m4_academy_return_mq01_090.png`).
> - **M4 (Alchemy Tutorial — `DF=17, 18, 19`):** **ĐÃ XONG & NGHIỆM THU LIVE** ([m4_alchemy_tutorial.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m4_alchemy_tutorial.png)).
> - **M5 (Poppy Gacha + Forge/Equip — `DF=20`):** **ĐÃ XONG & NGHIỆM THU LIVE** ([m5_gacha_forge_equip.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m5_gacha_forge_equip.png)).
> - **M6 (Academy Quest Board — `DF=24`):** **ĐÃ XONG & NGHIỆM THU LIVE** ([m6_quest_board.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m6_quest_board.png)).
> - **M7 (Area 1 `MapArea_01_001` → Clear Chương 1 → Mở Chương 2 → `Main12/13/14` & Điều khiển Tự do):** **ĐÃ XONG & NGHIỆM THU LIVE 100%** ([m7_ch1_clear_ch2_unlock.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m7_ch1_clear_ch2_unlock.png)):
>   - `Main14_Present` (`DF=44`): Mở Hộp quà hiển thị sạch `入学祝いプレゼント×1,001` (`2026年12月11日 あと26684日`), bấm `一括` + `選択受取` nhận quà thành công (`10,000 -> 11,000` Call, `remaining=0`, `finishedDF=44`), `0` exception.
>   - Quest UI Chương 2: Đã chụp [m7_ch1_clear_ch2_unlock.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m7_ch1_clear_ch2_unlock.png) xác nhận Chương 1 `100001001` đã xong (`STT=4, STP=3, CLR=1`) và **Chương 2 `100002001` (`出会い`, `"ソレルと会話 0/1"`)** đã mở khóa & kích hoạt.
>   - Gate Map & `Main13_ManualItem` (`DF=26, 29`): Mở bản đồ `でかける` cleanly (`com/profile/Info -> TTLS=0`), vào Area 1 (`SPT=52, ENS=30, GIM=11, NPC=9`), qua `Menu -> パーティ -> 戦闘用アイテム編成` (`PartyItemInfo -> MANU=1, AUTO=0, ENB=2`, `PartyItemChoose -> TUTO=26`), đóng LESSON & hoàn tất `ManualItemADV_040..050` (`tutorial_0203`, `finishedDF=29`), di chuyển joystick tự do trên Area 1 với **`0` `[CATCH-ALL]`**, **`0` `[ASSET MISS]`** và **`0` exception**.

---

## 1. Danh sách File Thay đổi / Bổ sung Trong Phiên

| File | Trạng thái | Tóm tắt Thay đổi |
|---|---|---|
| [AcademyModels.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/AcademyModels.cs) | Đã sửa | Đổi `PresentInfoData.ITEM`, `WTH`, `CHR` sang nullable (`?`) mặc định `null` thay vì `[]` để khớp logic kiểm tra null của client. |
| [TutorialAndFieldModels.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/TutorialAndFieldModels.cs) | Đã sửa | Thêm `PlayerInfoData` (chuẩn 21 field `[Key(0..20)]` từ `PlayerInfoFormatter__Serialize`) và `ProfileInfoResponse` cho `/com/profile/Info`. |
| [PlayerStateService.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs) | Đã sửa | (1) M4: bỏ `10890001`; (2) Area 1 spawn: `LoadEnemyLookup`/`ResolveEnemyDf` + lọc boss event `pos >= 100_000`; (3) Quest: `QST` delta-only & `EQuestSTT.Acheive = 4`, tách `GrantChapter1ClearRewardsAndUnlockCh2Locked`; (4) `EnsurePartyItemInfoLocked` & `GetPartyItemInfo`; (5) `PresentInfoData`: `SND = NowJstString()`, `CHR = null`, auto-sanitize mảng rỗng về `null` trong `GetOrLoadLocked`, `ReceivePresents` null-safe và giữ `PRD = []` khi nhận thành công; (6) Thêm `GetPlayerInfo`. |
| [Program.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Program.cs) | Đã sửa | (1) `PTY`/`WTH`/`GT`/`PNT`/`ALC`/`INV` trong `BuildFieldEnterPayload`; (2) `QST` delta-only; (3) `HandlePartyItemInfo` cho `/home/party/item/Info` & `/explore/field/party/item/Info`; (4) Map `/aoserver/nat/api/com/profile/Info`. |
| [build_tutorial_bundles.py](file:///E:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py) | Đã sửa | Thêm `build_still_texture_bundles` (`126` bundle `ADV_Still_Texture`, tổng **`2,588` custom files / `6,495` manifest entries**). |
| [HANDOFF.md](file:///E:/PostGitHub/AOPrivateServer/HANDOFF.md) | Đã sửa | Chốt trạng thái hoàn tất 100% M1 → M7, DB & build sạch. |
| [tutorial_ch1_plan.md](file:///E:/PostGitHub/AOPrivateServer/docs/tutorial_ch1_plan.md) | Đã sửa | Đánh dấu `[x]` toàn bộ Bước 1–6 (M1–M7 hoàn tất). |
| [docs/screenshots/](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/) | Đã cập nhật | Lưu đủ `m4_alchemy_tutorial.png`, `m5_gacha_forge_equip.png`, `m6_quest_board.png`, và [m7_ch1_clear_ch2_unlock.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m7_ch1_clear_ch2_unlock.png). |

*(Build verify cuối sau mọi chỉnh sửa code: `dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln` → **`0 Warning(s), 0 Error(s)`** trong 2.74s.)*

---

## 2. Chi tiết Các Vấn đề / Lỗi Đã Gặp, Nguyên nhân & Cách Xử lý

### 2.1. M4 — NRE `RecipeListWindow.<GetNewRecipeNum>m__4`
- **Nguyên nhân:** Danh sách công thức khởi tạo chứa ID CBT `10890001` không có trong master data JP `v3.15.3`.
- **Cách xử lý:** Xóa `10890001` khỏi state khởi tạo & `GetOrLoadLocked` trong `PlayerStateService.cs`. M4 hoàn tất qua `DF=17, 18, 19`.

### 2.2. M5 — NRE `ADV.ScriptStill.SetPicture()` khi chạy Poppy Gacha Tutorial
- **Nguyên nhân:** Thiếu các AssetBundle still `ADV_Still_Texture/*` trong `CustomBundles`.
- **Cách xử lý:** Bổ sung `build_still_texture_bundles` (`126` bundle still) vào `scripts/build_tutorial_bundles.py` và rebuild manifest (`6,495` entries). M5 hoàn tất qua `DF=20`.

### 2.3. M7 — Area 1 NRE tại `75%` (`ModifyPartyInfo`) & `90%` (`MasterEnemy.Find`), ùn tắc Boss Event & kẹt `QuestAcheiveManager` (`m_areaStep=6`)
- **Nguyên nhân:** `BuildFieldEnterPayload` thiếu các field chung; thiếu lookup `enemy.json` cho `ENM.DF` và boss event `pos >= 100_000`; `ResponseDataCommon.QST` bị trả full list thay vì delta-only (`exportAOJP.c:3556014-3556099`) và `EQuestSTT.Acheive` phải là `4` (không phải `5`).
- **Cách xử lý:** Bổ sung field chung, `ResolveEnemyDf`, lọc `pos >= 100_000`, chuyển `QST` về delta-only và sửa `STT=4, STP=3, CLR=1`. Area 1 vào sạch, hiện **Quest CLEAR** Chương 1, mở Chương 2 `出会い`, xong `Main12_QuestClear` (`DF=25`) với voice JP.

### 2.4. M7 (`Main14_Present`, `DF=44`) — `FormatException`, `IndexOutOfRangeException` tại `PresentListItem.Init` & bẫy `PRD` trong `PresentManager`
- **Nguyên nhân:** Đối chiếu `exportAOJP.c` phát hiện 3 điểm:
  1. `SND` (`PresentListItem.Init` dòng `3382710`) là Send Date truyền vào `DateTime.Parse` (không phải tên người gửi).
  2. `CHR` (`exportAOJP.c:3382863-3382898`) chỉ check `info.CHR != null` rồi đọc ngay `CHR[0]` -> ném `IndexOutOfRangeException` nếu gửi `CHR = []`.
  3. `PresentReceive.PRD` (`exportAOJP.c:3383536-3383840`, `3384455-3384478`) là danh sách quà **thất bại**, tra `PRESENT_REASON_MAP` (chỉ có key `97, 113, 99999`), không phải danh sách quà đã nhận thành công.
- **Cách xử lý:** Đặt `SND = NowJstString()`, `ITEM/WTH/CHR` nullable (`null` khi rỗng) + auto-sanitize DB, và giữ `PRD = []` khi nhận thành công. Đã verify live nhận `1001` sạch lỗi (`0` exception, `11,000` Call, `finishedDF=44`).

### 2.5. M7 (Gate Map & `Main13_ManualItem`, `DF=26, 29`) — NRE `Game_UI_GateMap.CheckDegreeOFHardMode` & `PartyItemManager.Init`
- **Nguyên nhân:** Bấm `でかける` gọi `/com/profile/Info` bị rơi vào `[CATCH-ALL]` trả `API = null` -> `CheckDegreeOFHardMode` (`exportAOJP.c:3405627-3405681`) NRE khi kiểm tra `res.API.TTLS`; `/explore/field/party/item/Info` trước đó thiếu `API = PartyItemInfoData`.
- **Cách xử lý:** Thêm `PlayerInfoData` (21 field `0..20`), `ProfileInfoResponse` & endpoint `/com/profile/Info` + `HandlePartyItemInfo` trả `PartyItemChooseResponse` (`ENB` từ item `CATEG` `{12..16}`). Đã verify live đi cổng ra Area 1 (`0` NRE), qua `PartyItemInfo` (`ENB=2`), `party/item/Choose` (`TUTO=26`), `tutorial_0203` (`DF=29`) và điều khiển tự do trên Area 1.

---

## 3. Bằng chứng Kiểm chứng Cuối Phiên

- **SQLite DB (`src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db`):**
  - `players`: `ID=1`, `code='AO854425'`, `name='パーズ'`, `gender=2`.
  - `player_tutorials`: `[1, 5, 16, 17, 18, 19, 20, 24, 25, 26, 29, 44]` (**`12` flags**).
  - `Quests`: `(100002001, STT=3, STP=2, CLR=0)`, `(100001001, STT=4, STP=3, CLR=1)`, `(300001003, STT=3, STP=2, CLR=0)`, `(300001001, STT=2, STP=1, CLR=0)`, `(300001002, STT=2, STP=1, CLR=0)`.
  - `Presents`: `[]` (`0` còn lại); `Wealth`: Call (`DF=1`) = `11000`, Ether (`DF=2`) = `3100`, Academy Pt (`DF=9999`) = `100`.
- **Logs cuối phiên (`task-4767.log` & ADB logcat):** **`0` `[CATCH-ALL]`**, **`0` `[ASSET MISS]`**, **`0` exception**.
- **Build cuối (`dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln`):** **`0 Warning(s), 0 Error(s)`**.
- **Screenshots đầy đủ M1 → M7:** `m1_chara_create_live.png`, `m2_mq01_020_done.png`, `m3_area99_tutorial.png`, `m3_wolf_win.png`, `m4_academy_return_mq01_090.png`, [m4_alchemy_tutorial.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m4_alchemy_tutorial.png), [m5_gacha_forge_equip.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m5_gacha_forge_equip.png), [m6_quest_board.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m6_quest_board.png), [m7_ch1_clear_ch2_unlock.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m7_ch1_clear_ch2_unlock.png).
