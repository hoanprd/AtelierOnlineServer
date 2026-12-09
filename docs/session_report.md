# Báo cáo Phiên làm việc — AOPrivateServer (2026-12-09: Khôi phục Voice JP Thật, Fix Crash `mprotect+8`, Sửa Area 99 & Xác minh Live M1 → M3 → Học viện M4)

> **Cập nhật lúc:** 2026-12-09 23:16 (+07:00)  
> **Kết quả tổng thể:** Đã khắc phục dứt điểm **toàn bộ 5 lỗi chặn** từ phiên trước và kiểm thử thực tế trên MuMu Player 12:
> 1. Khôi phục **`571/571` audio voice JP thật** (không còn file im lặng 0.05s) + nâng âm lượng `STREAM_MUSIC` của MuMu lên `90/100` (FMOD `48000 Hz ACTIVE`).
> 2. Vá triệt để native crash **Boehm GC `mprotect+8` (`SIGSEGV SI_KERNEL`)** trực tiếp trên `libil2cpp.so` của MuMu (**`0` crash trong >40 phút chơi liên tục**).
> 3. Khắc phục **`369` portrait/icon nhân vật thiếu** (như Hiệu trưởng Joneswort `1001_00`), sửa **collider nhặt đồ Area 99**, và sửa **bước đi `ADVMoveObj` trong `MQ_01_040`**.
> 4. **Nghiệm thu Live liên tục M1 → M2 → M3** (KHÔNG skip Tạo nhân vật `パーズ`): qua toàn bộ Prologue lớp học (`DF=1`), thu thập Uni, gặp Joneswort, chiến đấu Puni & Wolf (ném Uni, Anise Heal-All, Sorel + Heroine 2-Chain Skill cut-in, drop `獣の皮`), xong `MQ_01_080` → **`com/tuto/Finish` (`DF=16`)** → **`home/Enter` (`TUTO=3`)** trở về **3D Academy tại `MQ_01_090`** (`0` `[CATCH-ALL]` chưa xử lý).

---

## 1. Danh sách File Thay đổi / Bổ sung

| File | Trạng thái | Tóm tắt Thay đổi |
|---|---|---|
| [build_tutorial_bundles.py](file:///E:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py) | Đã sửa | Encode **`571/571` voice `.m4a` JP thật** sang mono 24 kHz PCM16 `FSB5`; thêm `build_chara_icon_bundles` (**`369`** portrait/icon); sửa `MapArea_99_001.dat` (spawn/collider/183 GO Area-1); vá `MQ_01_040` `eOrder 60` (`["1", "0"]`). Tổng **`2,462` custom bundles** (`6,369` manifest entries). |
| [patch_mumu_libil2cpp.py](file:///E:/PostGitHub/AOPrivateServer/scripts/patch_mumu_libil2cpp.py) | **Mới** | Script `--apply` / `--restore` vá 6 offset ARM64 trong `/data/app/.../jp.nhnpa.SJAO-.../lib/arm64/libil2cpp.so`, tự sao lưu gốc tại `/data/local/tmp/libil2cpp.so.orig`. |
| [ao_frida_hook.js](file:///E:/PostGitHub/AOPrivateServer/hooks/ao_frida_hook.js) | Đã sửa | Cập nhật `disableBoehmGcUnmap()` kiểm tra mỗi `10ms` trên dải `r-x`/`r--`, vá memory fallback 5 offset + biến `GC_unmap_threshold` / `GC_force_unmap_on_gcollect`. |
| [tutorial_ch1_plan.md](file:///E:/PostGitHub/AOPrivateServer/docs/tutorial_ch1_plan.md) | **Mới** | Bản kế hoạch chi tiết M1–M7 (`docs/tutorial_ch1_plan.md` và artifact). |
| [HANDOFF.md](file:///E:/PostGitHub/AOPrivateServer/HANDOFF.md) | Đã sửa | Cập nhật trạng thái mới nhất (M1–M3 xong, dừng ngay đầu M4 `MQ_01_090`), hướng dẫn patch & tọa độ UI MuMu `960x540`. |
| [docs/screenshots/](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/) | Cập nhật | Bổ sung ảnh nghiệm thu live `m1_chara_create_live.png`, `m2_mq01_020_done.png`, `m3_area99_tutorial.png`, `m3_wolf_win.png`, `m4_academy_return_mq01_090.png`. |

*(Build verify cuối phiên: `dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln` → **`0 Warning(s), 0 Error(s)`**.)*

---

## 2. Chi tiết Các Vấn đề / Lỗi Đã Gặp, Nguyên nhân & Cách Xử lý

### 2.1. Không nghe thấy âm thanh thoại nhân vật khi test
- **Nguyên nhân:** (1) Phiên trước đóng gói 571 bundle voice `Sound/Vo/ADV/*` bằng dữ liệu PCM16 **tĩnh 0.05s** để tránh NRE; (2) Kênh âm thanh media `STREAM_MUSIC` trên MuMu Player 12 bị đặt ở mức **`0/100`**.
- **Cách xử lý:**
  - Dùng `imageio_ffmpeg` (`ffmpeg-win-x86_64-v9.0.2.exe`) giải mã song song **`.m4a` thật** từ `E:\PostGitHub\atelier_online_data_unpack\public\audios\voices` sang raw mono 24 kHz PCM16 và đóng gói vào container `FSB5` (`freq_idx=6`) cho **`571/571` file** (`0` fallback im lặng).
  - Nâng âm lượng `STREAM_MUSIC` trên MuMu 12 lên **`90/100`**, kiểm tra `dumpsys media.audio_flinger` xác nhận FMOD AudioTrack ở trạng thái `48000 Hz, -5 dB, ACTIVE` khi thoại chạy.

### 2.2. Crash native `SIGSEGV (SI_KERNEL)` tại `mprotect+8` (`libtcb.so`)
- **Nguyên nhân:** Kiểm tra ASM trong `lib/arm64-v8a/libil2cpp.so` phát hiện `GC_unmap_old` (`0x11fea58`) hardcode hằng số ngưỡng **`-6` (`movz w26, #0xfffa`)** và được `GC_finish_collection` gọi vô điều kiện qua `bl 0x11fea58` tại `0x120019c` — nên việc chỉ ghi `0` vào `GC_unmap_threshold` (`0x24b5900`) không ngăn được `mprotect()` gây crash dưới bộ dịch x86_64→ARM64 `libtcb.so`.
- **Cách xử lý:** Tạo `scripts/patch_mumu_libil2cpp.py` vá thẳng trên đĩa (và giữ fallback trong `hooks/ao_frida_hook.js`) 6 vị trí:
  - `0x11fea58` (`GC_unmap_old`), `0x11feb58` (`GC_unmap`), `0x11febf4` (`GC_remap`), `0x11fecbc` (`GC_unmap_gap`) → `RET` (`0xd65f03c0`).
  - `0x120019c` (`bl GC_unmap_old`) → `NOP` (`0xd503201f`).
  - `0x24a5900` (file offset của `.data VA 0x24b5900`) → `0`.
  - **Kết quả:** **0 crash SIGSEGV** qua suốt hơn 40 phút test liên tục từ Title → Tạo nhân vật → Prologue → Area 99 → Academy.

### 2.3. Collider `PickUp_001` ở Area 99 không tự kích hoạt khi mới vào map
- **Nguyên nhân:** Trong `MapArea_99_001.dat`, `Game_MA_TutorialColl` đặt `m_eMultiConditionCheck = 1` (OR mode với list quest trống → return sớm) và `m_hitIsOnce = 1` (tự hủy khi spawn).
- **Cách xử lý:** Cập nhật `build_maparea_99_001` đặt cả 4 collider tutorial về `m_hitIsOnce = 0`, `m_waitSec_NextHit = 0.5`, `m_eMultiConditionCheck = 0`; đồng bộ `PlayerSpawnPos` (`(-7.55, 0.0, 2.0)`), `PickUp_001` (`(-7.52, 0.5, -1.0)` size `(6, 4, 4)`), và tắt `183` GameObject của Area 1 (`Academy_Cloce|AreaChanger_`).

### 2.4. Kẹt loading quay cỏ 4 lá tại dòng 3 của `MQ_01_040`
- **Nguyên nhân:** Texture chân dung Hiệu trưởng Joneswort (`Icon/Chara/icon_chara_all/icon_chara_all_1001_00.dat`) và nhiều `icon_chara_all_*` / `bustup_*` / `face_*` bị thiếu khỏi `files/Caches`, làm `ADV/TalkWindow` treo vĩnh viễn.
- **Cách xử lý:** Thêm `build_chara_icon_bundles()` dùng template `icon_chara_all_1002_00.dat` + nguồn PNG trong `atelier_online_data_unpack\public\img\icon_chara\Texture2D` đóng gói thêm **`369` bundle**. Đã verify `[ASSET HIT]` live cho `1001_00`, `1002_01`, `0002`, `0004_02`, `0004_03`.

### 2.5. Kẹt di chuyển nhân vật Joneswort trong `MQ_01_040` sau khi hiện chân dung
- **Nguyên nhân:** Đối chiếu `exportAOJP.c` (`ADV_ScriptNPCMove__Init`, `ADVMoveObj__Update`): `MQ_01_040` có lệnh `eOrder: 60` (`['-2', '-7.55', '0.02', '2.77', '1.3']`) thiếu `vsParam[5..6]`, nên `m_bUseAgent` mặc định `= 1` (chạy NavMeshAgent), trong khi NavMesh bake sẵn của `MapArea_01_001` kết thúc ở cổng `z=3.19` còn Joneswort đứng sau cổng `z=5.5` nên không tìm được đường đi tới `z=2.77`.
- **Cách xử lý:** Trong `build_adv_bundles`, nối `["1", "0"]` (`bWait=1, bUseAgent=0`) vào `eOrder 60` của `mq_01_040` để dùng `eSimpleMove` giống `MQ_01_050/060`. Đã verify live Joneswort đi mượt qua cổng và hoàn tất thoại.

---

## 3. Bằng chứng Kiểm thử Live (M1 → M3 → Đầu M4 `MQ_01_090`)

> **Lưu ý quan trọng khi dừng phiên:** Ngay cuối phiên, sau khi kết thúc `MQ_01_080` (`Battle_010`), game đã **tự động gửi `POST /aoserver/nat/api/com/tuto/Finish` (`DF=16`) → `home/Enter` (`TUTO=3`)** và **trở về thành công 3D Academy, tự mở `MQ_01_090` với cô Bergamot** ([m4_academy_return_mq01_090.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m4_academy_return_mq01_090.png)). Không có bất kỳ route `[CATCH-ALL]` hay exception chặn luồng nào xảy ra.

- [m1_chara_create_live.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m1_chara_create_live.png) — M1: 3D Character Creation `パーズ` (♀, không skip)
- [m2_mq01_020_done.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m2_mq01_020_done.png) — M2: Hoàn tất `MQ_01_020` → `com/tuto/Finish` (`DF=1`), vào Area 99
- [m3_area99_tutorial.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m3_area99_tutorial.png) — M3: Wolf Combat Tutorial (Sorel 1-Chain Skill Cut-In)
- [m3_wolf_win.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m3_wolf_win.png) — M3: Kết thúc trận Wolf (`WIN` + drop `獣の皮`)
- [m4_academy_return_mq01_090.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m4_academy_return_mq01_090.png) — M3→M4: `DF=16` hoàn tất, `home/Enter` trở về 3D Academy tại `MQ_01_090`

---

## 4. Trạng thái DB Bàn giao & Kế hoạch Tiếp tục Phiên Sau (M4 → M7)

- **DB SQLite (`src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db`):**
  - `players`: `ID=1`, `CD=AO854425`, `GUID=local-mumu-default-guid`, `NA=パーズ`, `GEN=2`.
  - `player_tutorials`: `DF=1`, `DF=5`, `DF=16` (`TUTO=3`).
  - `quests`: `(100001001, STT=3, STP=2)`, `(300001003, 2, 1)`, `(300001001, 2, 1)`, `(300001002, 2, 1)`.
- **Không cần reset DB** ở phiên sau nếu muốn tiếp tục luôn từ **M4**: khi khởi động lại server + Frida (`run_frida_poc.py --seconds 0`), client sẽ vào thẳng 3D Academy tại `MQ_01_090` để test nốt:
  1. **M4:** `MQ_01_090` → Giả kim `10490001` (`home/alchemy/*`) → `MQ_01_100`.
  2. **M5:** Poppy Gacha (`Main07_Gacha*`) → Composite (`Main09`) → Equip (`Main10`).
  3. **M6:** Quest Board (`Main11_Quest`, 0 NRE `QuestListWindow.Init`, nhận `300001003` & xuất phát).
  4. **M7:** Area 1 (`MapArea_01_001`) → clear Chapter 1 `100001001` → `Main12..14` → mở Chapter 2 `100002001` (`出会い`).
