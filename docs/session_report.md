# Báo cáo Phiên làm việc — AOPrivateServer (2026-12-12: Khôi phục 10 điểm chuẩn OG & Hệ thống Dã ngoại Albus)

> **Cập nhật lúc:** 2026-12-12 00:25 (+07:00)  
> **Mục tiêu phiên:** Xử lý toàn bộ **10 vấn đề từ video test `TestAO_1.mp4`**, khôi phục đúng lối chơi khởi đầu chuẩn OG (HP/Party/Item/Trang phục/Âm thanh/Icons/Trigger/Art/Quest) và hoàn thiện các API dã ngoại ngoài Map Albus (`MapArea_01_001`).  
> **Kết quả tổng thể: ĐÃ TRIỂN KHAI & KIỂM CHỨNG BUILD + ASSETS + RESET SẠCH (Chờ user playtest trực tiếp trên MuMu 12)**
> 1. **Art Academy (`00_field_title`):** Composite lại `00_Field_Title.png` vào đúng UV atlas `01_Field_Title` (`Field_Tex_01` có nền trời alpha=255 giúp `Black` mask fade không đen màn hình, cắt sạch viền xanh starburst `Field_Tex_03`) và map lại `UILabel` active thành `"アカデミー"` + `"王立学術学園"`.
> 2. **Trang phục tân thủ (`StarterStateBuilder.cs`, `PlayerStateService.cs`):** Đổi trang phục mặc định sang áo thun nâu + quần short tân thủ `30029999` (hợp lệ cho cả Nam `GEN=1` & Nữ `GEN=2`), giữ `SyncAppearance` không ghi đè thành đồng phục học viện `30020001`/`30020002`.
> 3. **Trigger trận Puni (`build_tutorial_bundles.py`):** Dời collider `Battle_002` trong `MapArea_99_001` qua hết đầu cầu phía đông (`(10.60, 0.5, -9.63)`, size `(2.2, 4.0, 7.0)`).
> 4. **BGM Battle & Scene thiếu nhạc (`build_tutorial_bundles.py`):** Build bổ sung đủ **35** bundle `Sound/Music/*` từ `.m4a` sang FSB5 PCM16 24kHz mono (bao gồm `m27_normalbattle`, `m23_tutorial`, `m22_tabidachitheme`).
> 5. **Icon vật phẩm sau giả kim & map (`build_tutorial_bundles.py`):** Build bổ sung **2,439** icon bundles (`Icon/Item/` 1,329, `Icon/Item_S/` 910, `Icon/Enemy/` 168, `Icon/Wealth/` 32 — gồm `icon_item_10490001` Healing Salve và `icon_item_30029999`).
> 6. **Không ép nhận Chapter 2 ngoài cổng Học viện (`PlayerStateService.cs`):** Clear Ch.1 (`100001001`) tạo sẵn Ch.2 (`100002001`) ở trạng thái khả dụng `STT=2, STP=1` mà không push quest delta tự động bật popup `[受注]` khi rời cổng.
> 7. **Đội hình khởi đầu 1 nhân vật (`StarterStateBuilder.cs`, `PlayerStateService.cs`):** Chỉ khởi tạo nhân vật chính (`DF=1`, `FRM` 1 thành viên); các đồng đội (`3, 4, 5, 6`) chỉ gia nhập qua tiến độ quest `PARTY_IN` (`200001009->3`, `200001016->4`, `200002003->5`, `200010007->6`).
> 8. **Khay Item chiến đấu 2 ô rỗng (`StarterStateBuilder.cs`, `PlayerStateService.cs`):** Đặt `ITM.MANU = { LIM = 2, LIST = [] }` để tutorial hướng dẫn lắp item hoạt động đúng OG.
> 9. **Bỏ đồng hồ đếm ngược vương miện ảo & chỉ hiện 1 thanh HP (`PlayerStateService.cs`):** Mặc định `FieldDataPayload.EXPR = ""` (chỉ có hạn khi dùng Fairy Powder `Sprinkle`), thanh HP bên trái theo party 1 nhân vật.
> 10. **Hoàn thiện dã ngoại Albus (`TutorialAndFieldModels.cs`, `PlayerStateService.cs`, `Program.cs`):** Đọc `areaDetail.json` + `item.json`, theo dõi `FieldSessionState` (`PickedSpots`, `ActivatedGimmicks`, `KilledEnemies`), triển khai `field/gimmick/Activate`, `field/item/Heal|Cure|Sprinkle`, `field/npc/quest/Talk`, `field|home/inventory/Summary|Drop`, `field/battle/Join`, `field|home/party/member/Show`, rớt đồ theo `AreaDropsLookup` và tiến độ tiêu diệt quái đa quest.
> - **Kiểm chứng:** `build_tutorial_bundles.py` tạo `5,062` custom bundles; `dotnet build AOPrivateServer.sln` đạt **`0 Warning(s), 0 Error(s)`** (`12.22s`); smoke-test `AOPrivateServer.exe` đạt `/health` `200`, `[ASSET OVERLAY]` `entries=8974 (custom=5069, omittedMissing=10278)`, các route `/assets/` trả `200` đúng `UnityFS`; đã reset sạch `ao_private.db` (`BinDbExists=False`, `SrcDbExists=False`) và `jp.nhnpa.SJAO.v2.playerprefs.xml` trên MuMu (`MuMuCachesCount=4282`).

---

### Phiên trước — WinForms UI Launcher & Reset Data Tạo nhân vật (2026-12-11 21:26)

> **Mục tiêu phiên:** Tạo **UI Launcher (`.NET 9` WinForms)** thuận tiện bảo trì/mở rộng để điều khiển toàn bộ Server + MuMu 12 + Frida Hook + Save DB, đồng thời reset triệt để dữ liệu về bước **Tạo nhân vật 3D** (xử lý lỗi client vẫn giữ `FIRST_GEN_CHOOSED=1` và sửa lỗi cắt chữ trên DPI cao).  
> **Kết quả tổng thể: HOÀN TẤT & ĐÃ KIỂM CHỨNG**
> - **Tìm ra & Fix triệt để nguyên nhân Reset Data vẫn bỏ qua Tạo nhân vật (`exportAOJP.c:3819298-3819345`):** `Menu_Title__MenuUpdate` kiểm tra `UnityEngine.PlayerPrefs.HasKey("FIRST_GEN_CHOOSED")` (lưu tại `/data/data/jp.nhnpa.SJAO/shared_prefs/jp.nhnpa.SJAO.v2.playerprefs.xml` trên MuMu) — nếu tồn tại sẽ nhảy thẳng sang `AssetVersionChecker` → Mở đầu (`Case 0x28`), bỏ qua `SalonInfo` / `CharaSelectManager`. Đã bổ sung `ClearClientPlayerPrefsAsync` vào `MuMuAdbService.cs` (`force-stop` + `rm -f jp.nhnpa.SJAO.v2.playerprefs.xml`, giữ nguyên `Caches`), tích hợp tự động vào nút **`Reset Data (Tạo lại NV)`** và thêm nút **`Xóa Client Prefs`**.
> - **Sửa lỗi cắt chữ / tràn nút Launcher ở DPI cao (`MainForm.cs`):** Chuyển Header thành 2 hàng (hàng 1: Title + `Start All & Play`/`Stop All`, hàng 2: 3 badge trạng thái wrap gọn), dùng `AutoScaleMode.Dpi`, đặt `ColumnStyles(Percent 100f)` cho layout trong 3 card, chuyển button sang `AutoSize=true` + `UseMnemonic=false`, và thoát `&&` ở tiêu đề GroupBox.
> - **WinForms Launcher (`src/AOPrivateServer.Launcher` + `Launch-AOServer.bat`) & UTF-8 Server (`Program.cs`):** Đầy đủ nút điều khiển Server, MuMu 12 + Frida Hook, SQLite Backup/Restore/Reset, `Console.OutputEncoding = UTF8`, và 3 tab log thời gian thực.
> - **Reset sạch ngay cho user:** Đã xóa `ao_private.db` (`DbExists=False`) và xóa `jp.nhnpa.SJAO.v2.playerprefs.xml` trên MuMu (xác nhận thư mục `Caches` còn nguyên **`4,279`** file).
> - **Kiểm chứng:** `dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln` đạt **`0 Warning(s), 0 Error(s)`** trong `5.62s`; smoke-test DPI-aware `AOPrivateServer.Launcher.exe` chụp cửa sổ `AO Private Server Launcher (JP v3.15.3)` kích thước `1260x820` hiển thị đầy đủ 100% nút/badge không cắt chữ, đóng sạch `ExitCode=0`, `ao_private.db` vẫn `DbExists=False`.

## File Mới / Sửa Đổi Trong Phiên (2026-12-11)

| File | Trạng thái | Mô tả |
|---|---|---|
| [AOPrivateServer.Launcher.csproj](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/AOPrivateServer.Launcher.csproj) | Tạo mới | Project WinForms `.NET 9` (`net9.0-windows`, `Microsoft.Data.Sqlite 9.0.10`). |
| [LauncherSettings.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Models/LauncherSettings.cs) | Tạo mới | Lưu/đọc `launcher_settings.json` và đọc/cập nhật `appsettings.json`. |
| [ManagedProcess.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/ManagedProcess.cs) | Tạo mới | Quản lý tiến trình Server & Frida hook (UTF-8 stream + kill process tree sạch) và helper `RunOneShotAsync`. |
| [MuMuAdbService.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/MuMuAdbService.cs) | Tạo mới | Tự nhận diện/khởi chạy MuMu 12 (`MuMuManager.exe`), setup `adb reverse/forward` + `frida-server`, `force-stop` game và `/health`. |
| [DatabaseManagerService.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Services/DatabaseManagerService.cs) | Tạo mới | Đọc tóm tắt `ao_private.db` không giữ lock (`Mode=ReadOnly;Pooling=False`), backup SQLite online, restore và reset DB. |
| [MainForm.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/MainForm.cs) & [Program.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Program.cs) | Tạo mới | Giao diện Dark Slate Control Center 3 card + 3 tab log + tự dừng Server/Hook khi đóng app. |
| [Program.cs (Server)](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Program.cs) | Đã sửa | Thêm `Console.OutputEncoding = System.Text.Encoding.UTF8;`. |
| [Launch-AOServer.bat](file:///E:/PostGitHub/AOPrivateServer/Launch-AOServer.bat) | Tạo mới | Script mở nhanh Launcher chỉ với 1 click (tự build nếu thiếu `.exe`). |
| [AOPrivateServer.sln](file:///E:/PostGitHub/AOPrivateServer/AOPrivateServer.sln) & [.gitignore](file:///E:/PostGitHub/AOPrivateServer/.gitignore) | Đã sửa | Thêm `AOPrivateServer.Launcher` vào solution và ignore `launcher_settings.json`. |
| [HANDOFF.md](file:///E:/PostGitHub/AOPrivateServer/HANDOFF.md) | Đã sửa | Cập nhật hướng dẫn chạy qua UI Launcher và trạng thái DB đã reset. |

---

# Lưu Trữ Phiên Trước — Nghiệm thu Live 100% M1 → M7 Tutorial → Clear Chương 1 & Mở Khóa Chương 2 (2026-12-10)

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
