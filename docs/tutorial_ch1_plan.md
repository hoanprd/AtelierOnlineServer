# Kế hoạch Hoàn thiện & Kiểm thử Live — Tutorial (Part 1–7) → Xong Chương 1 (`AOPrivateServer` + JP APK v3.15.3)

> **Cập nhật lúc:** 2026-12-10 23:23 (+07:00)  
> **Trạng thái hiện tại: HOÀN TẤT 100% TẤT CẢ CÁC BƯỚC (M1 → M7)** — Đã nghiệm thu live toàn bộ luồng **Tạo nhân vật (`パーズ`, `GEN=2`) → Prologue (`DF=1`) → Field Area 99 (`DF=5, 16`) → Alchemy (`DF=17, 18, 19`) → Poppy Gacha & Forge/Equip (`DF=20`) → Quest Board (`DF=24`) → Area 1 Clear Chương 1 `100001001` (`STT=4, STP=3, CLR=1`) → Mở Chương 2 `100002001` (`出会い`) → Hoàn tất `Main12` (`DF=25`), `Main14_Present` (`DF=44`), `Main13_ManualItem` (`DF=26, 29`) và điều khiển tự do trên Area 1** với `dotnet build` đạt **`0 Warning(s), 0 Error(s)`**, `0` `[CATCH-ALL]`, `0` `[ASSET MISS]`, và `0` exception.

---

## Mục tiêu & Ràng buộc Tổng thể
1. Chạy trọn vẹn chuỗi **Tạo nhân vật (M1) → Giới thiệu/Prologue (M2) → Field Tutorial Area 99 (M3) → Academy Alchemy (M4) → Gacha/Forge/Equip (M5) → Quest Board (M6) → Area 1 & Clear Chương 1 `100001001` → Mở Chương 2 `100002001` + hoàn tất `Main12/13/14` (M7)** với `"SkipForceTutorial": false`.
2. **Bảo toàn trạng thái DB & Cache OG:**
   - `player_id=1` (`AO854425`, `パーズ`, `GEN=2`), `player_tutorials = [1, 5, 16, 17, 18, 19, 20, 24, 25, 26, 29, 44]` (`12` flags).
   - `Quests`: `100001001` (`STT=4, STP=3, CLR=1`), `100002001` (`出会い`, `STT=3, STP=2, CLR=0`), `300001003` (`STT=3, STP=2`), `300001001` (`STT=2`), `300001002` (`STT=2`).
   - `Presents`: `[]` (đã nhận `1001`, Call `11,000`).
   - Không chỉnh sửa/xóa cache gốc `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches` hoặc `/sdcard/Android/data/jp.nhnpa.SJAO/files/Caches`.

---

## Tiến độ Các Bước

### [x] Bước 1–4: Hạ tầng Bundle, Voice JP Thật (`571/571`), Patch Boehm GC `mprotect+8` & Đóng gói bổ sung
- Hoàn tất **`2,588` custom bundles** trong `CustomBundles/` (`6,495` entries trong `AssetVersion\version.dat`), bao gồm **`126` `ADV_Still_Texture`** và đầy đủ voice/ADV tutorial.
- `dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln` → **`0 Warning(s), 0 Error(s)`**.

### [x] Bước 5: Kiểm thử Live E2E M1 → M7 (`SkipForceTutorial: false`)
- **[x] M1 (3D Character Creation — `パーズ` `GEN=2`):** DONE ([m1_chara_create_live.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m1_chara_create_live.png)).
- **[x] M2 (Prologue & Lớp học `MQ_01_020`, `DF=1`):** DONE ([m2_mq01_020_done.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m2_mq01_020_done.png)).
- **[x] M3 (Area 99 Gathering + Battle Tutorial, `DF=5, 16`):** DONE ([m3_area99_tutorial.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m3_area99_tutorial.png), [m3_wolf_win.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m3_wolf_win.png), [m4_academy_return_mq01_090.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m4_academy_return_mq01_090.png)).
- **[x] M4 (Alchemy Tutorial — `DF=17, 18, 19`, Healing Salve `10490001`):** DONE ([m4_alchemy_tutorial.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m4_alchemy_tutorial.png)).
- **[x] M5 (Poppy Gacha & Forge/Equip Tutorial — `DF=20`):** DONE ([m5_gacha_forge_equip.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m5_gacha_forge_equip.png)).
- **[x] M6 (Quest Board Tutorial — `DF=24`, nhận `300001003` & xuất phát):** DONE ([m6_quest_board.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m6_quest_board.png)).
- **[x] M7 (Area 1 `MapArea_01_001` → Clear Chương 1 → Mở Chương 2 `100002001` → `Main12/13/14` & Điều khiển Tự do):** DONE ([m7_ch1_clear_ch2_unlock.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m7_ch1_clear_ch2_unlock.png)):
  - Verify live `Main12_QuestClear` (`DF=25`), `Main14_Present` (`DF=44`, sau khi sửa `PresentInfoData.CHR = null` và `PresentReceiveData.PRD = []`), chụp Quest UI 2章 `出会い`, verify live `/com/profile/Info` + Gate Map (`でかける`), và verify live `Main13_ManualItem` (`DF=26, 29`) + di chuyển joystick tự do trên Area 1.

### [x] Bước 6: Kiểm tra Build Cuối, Chốt Handoff & Báo cáo Kết thúc
- Đã kiểm tra SQLite `ao_private.db`, log server `task-4767.log` (`0` `[CATCH-ALL]`, `0` `[ASSET MISS]`), và logcat (`0` exception).
- Đã chạy `dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln` sau toàn bộ chỉnh sửa cuối → **`0 Warning(s), 0 Error(s)`**.
- Đã cập nhật đồng bộ [HANDOFF.md](file:///E:/PostGitHub/AOPrivateServer/HANDOFF.md), [docs/session_report.md](file:///E:/PostGitHub/AOPrivateServer/docs/session_report.md) và [docs/tutorial_ch1_plan.md](file:///E:/PostGitHub/AOPrivateServer/docs/tutorial_ch1_plan.md).
