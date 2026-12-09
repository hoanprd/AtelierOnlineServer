# Kế hoạch Hoàn thiện & Bàn giao Phiên Kế tiếp — Tutorial (Part 1–7) → Xong Chương 1 (`AOPrivateServer` + JP APK v3.15.3)

> **Cập nhật lúc:** 2026-12-09 23:16 (+07:00)  
> **Trạng thái hiện tại:** Đã hoàn thành **Bước 1 → Bước 4** và nghiệm thu live **M1 → M3** (gồm **tạo nhân vật không skip**, **thoại voice JP thật nghe được**, **sửa triệt để crash Boehm GC `mprotect+8`**, **hoàn tất Area 99 tới `com/tuto/Finish` `DF=16` và trở về Học viện 3D tại `MQ_01_090`**). Dừng theo yêu cầu người dùng trước khi test tiếp **M4 → M7**.

---

## Mục tiêu & Ràng buộc Tổng thể
1. Chạy trọn vẹn chuỗi **Tạo nhân vật (M1) → Giới thiệu/Prologue (M2) → Field Tutorial Area 99 (M3) → Academy Alchemy (M4) → Gacha/Forge/Equip (M5) → Quest Board (M6) → Area 1 & Clear Chương 1 `100001001` → Mở Chương 2 `100002001` (M7)** với `"SkipForceTutorial": false`.
2. **Giữ nguyên trạng thái DB hiện tại khi tiếp tục (trừ khi cố ý re-test từ M1):**
   - `ID=1`, `CD=AO854425`, `NA=パーズ`, `GEN=2`.
   - `player_tutorials`: `DF=1`, `DF=5`, `DF=16` đã lưu (`TUTO=3`).
   - Lần khởi chạy tiếp theo sẽ nối thẳng vào **3D Academy → `MQ_01_090` (đầu M4)**.
3. **Không chỉnh sửa/xóa cache gốc** `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches` hoặc `/sdcard/Android/data/jp.nhnpa.SJAO/files/Caches`, và giữ backup `/data/local/tmp/libil2cpp.so.orig`.

---

## Tiến độ Các Bước

### [x] Bước 1: Ghi bản kế hoạch chuẩn vào Artifact & Docs
- Đã lưu tại `docs/tutorial_ch1_plan.md` và artifact `tutorial_ch1_plan.md`.

### [x] Bước 2: Đóng gói Âm thanh Thoại JP Thật + CharaIcon + Sửa Area 99 / `MQ_01_040`
- Đã cập nhật [build_tutorial_bundles.py](file:///E:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py):
  - **`571/571` ADV voice thật bản JP** (`.m4a` → mono 24 kHz PCM16 `FSB5`, `freq_idx=6`, `0` silent fallback).
  - **`369` CharaIcon bundles** (`build_chara_icon_bundles` — vá toàn bộ `icon_chara_all_*`, `icon_chara_bustup_*`, `icon_chara_face_*` thiếu khỏi `files/Caches`, gồm `1001_00` hiệu trưởng Joneswort).
  - **`MapArea_99_001.dat`:** Spawn `(-7.55, 0.0, 2.0)`, `PickUp_001` tại `(-7.52, 0.5, -1.0)`, `m_hitIsOnce=0`, `m_waitSec_NextHit=0.5`, `m_eMultiConditionCheck=0`, tắt `183` GO Area-1 (`Academy_Cloce|AreaChanger_`).
  - **`MQ_01_040` (`build_adv_bundles`):** Thêm `["1", "0"]` (`bWait=1, bUseAgent=0`) vào `eOrder 60` để `ADVMoveObj` chạy `eSimpleMove` qua cổng Academy không cần NavMesh.
- Tổng: **`2,462` custom bundles** trong `CustomBundles/` + **`6,369` entries** trong `AssetVersion\version.dat`.

### [x] Bước 3: Vá Triệt để Native Crash Boehm GC `mprotect+8`
- Tạo [patch_mumu_libil2cpp.py](file:///E:/PostGitHub/AOPrivateServer/scripts/patch_mumu_libil2cpp.py) (`--apply` / `--restore`) và cập nhật [ao_frida_hook.js](file:///E:/PostGitHub/AOPrivateServer/hooks/ao_frida_hook.js) kiểm tra `r-x`/`r--` mỗi `10ms`:
  - Vá 6 offset ARM64 (`GC_unmap_old`, `GC_unmap`, `GC_remap`, `GC_unmap_gap` → `RET 0xd65f03c0`; `bl GC_unmap_old` tại `0x120019c` → `NOP 0xd503201f`; `GC_unmap_threshold` → `0`).
  - Sao lưu bản gốc tại `/data/local/tmp/libil2cpp.so.orig`.
  - Xác minh thực tế **0 crash SIGSEGV** trong >40 phút chơi liên tục.

### [x] Bước 4: Âm thanh MuMu 12 & Kiểm tra DB/Server
- Nâng `STREAM_MUSIC` trên MuMu 12 lên `90/100`, xác nhận `dumpsys media.audio_flinger` báo `AudioTrack 48000 Hz -5 dB ACTIVE` khi thoại ADV phát.
- `dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln` sạch **`0 Warning(s), 0 Error(s)`**.

### [/] Bước 5: Kiểm thử Live E2E M1 → M7 (`SkipForceTutorial: false`)
- **[x] M1 (3D Character Creation — KHÔNG skip):** Reset DB `GEN=0` → chọn nhân vật `パーズ` (`GEN=2`, `home/salon/Choose`), lưu [m1_chara_create_live.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m1_chara_create_live.png).
- **[x] M2 (Prologue & Lớp học `MQ_01_020`):** Nghe đủ thoại JP thật (`Jones`, `Peppermint`, `Heroine`, `Bergamot`), chọn `"「朝か……」"` → `com/tuto/Finish` (`DF=1`) → vào Area 99 ([m2_mq01_020_done.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m2_mq01_020_done.png)).
- **[x] M3 (Area 99 Gathering + Battle Tutorial → Về 3D Academy):**
  - Hoàn tất `PickUp_001..004` (`MQ_01_030`, nhặt Uni, `MQ_01_031`), `MQ_01_040` (chân dung & bước đi Joneswort), `Battle_001` (`MQ_01_045`), Puni Battle (`Battle_002`, `MQ_01_055`), Wolf Battle (`Battle_004` -> ném Uni -> `MQ_01_070..075` Sorel & Anise gia nhập -> Anise Heal-All + 2-Chain Skill cut-in [m3_area99_tutorial.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m3_area99_tutorial.png) -> `WIN` [m3_wolf_win.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m3_wolf_win.png)), `MQ_01_080` (`Battle_010`) → **`com/tuto/Finish` (`DF=16`)** → `home/Enter` (`TUTO=3`) trở về **3D Academy**, bắt đầu `MQ_01_090` (`Bergamot`: `"……む？ 帰ったか、パーズ……"`, [m4_academy_return_mq01_090.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m4_academy_return_mq01_090.png)).
  - Trong toàn bộ phiên cuối: **`0` `[CATCH-ALL]` chưa xử lý**.

- **[ ] M4 (Academy Alchemy Tutorial — ĐIỂM BẮT ĐẦU PHIÊN KẾ):**
  - Chạy lại ADB daemon + .NET server + `run_frida_poc.py --seconds 0` (không reset DB).
  - Hoàn tất `MQ_01_090` (`Main05_Academy002`) → vào Vạc Giả kim (`Main06_Alter001`, `AlterADV_010..030`) → chế `Healing Salve` (`10490001`) qua `home/alchemy/*` → hoàn tất `Main06_Academy003` (`MQ_01_100`). Chụp `m4_alchemy_tutorial.png`.
- **[ ] M5 (Poppy Gacha + Composite/Forge + Equip Tutorial):**
  - `Main07_Gacha000..001` (`GachaADV_010..030`, `home/gacha/*`, kiểm tra `banner_gacha_event_tutorial.dat`) → `Main09_Composite` → `Main10_Equip`. Chụp `m5_gacha_forge_equip.png`.
- **[ ] M6 (Academy Quest Board Tutorial):**
  - `Main11_Quest` (`Quest_001`, `QuestADV_010..020`), xác minh `0` NRE tại `QuestListWindow.Init`, nhận quest `300001003` & xuất phát (`home/quest2/{Start,Departure}`). Chụp `m6_quest_board.png`.
- **[ ] M7 (Area 1 & Hoàn thành Chương 1 `100001001` → Mở Chương 2 `100002001`):**
  - Vào `MapArea_01_001` (offline Photon), clear Chapter 1 `100001001` (`オルビュースの探索`) → `Main12_QuestClear` → `Main13_ManualItem` → `Main14_Present`, xác nhận **Chương 2 `100002001` (`出会い`) đã mở khóa**, `0` `[CATCH-ALL]` chưa xử lý và `0` exception chặn luồng. Chụp `m7_ch1_clear_ch2_unlock.png`.

### [ ] Bước 6: Kiểm tra Build Cuối, Cập nhật Handoff & Báo cáo Phiên
- Chạy `dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln` (`0 Warning(s), 0 Error(s)`).
- Lưu ảnh M4–M7 vào artifact + `docs/screenshots/`.
- Cập nhật [HANDOFF.md](file:///E:/PostGitHub/AOPrivateServer/HANDOFF.md) và [session_report.md](file:///E:/PostGitHub/AOPrivateServer/docs/session_report.md), sau đó commit/push GitHub khi người dùng yêu cầu.
