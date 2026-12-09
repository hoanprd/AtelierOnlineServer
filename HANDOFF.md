# HANDOFF — Atelier Online JP v3.15.3 (`jp.nhnpa.SJAO`) APK Hook + Local Private Server

> **Cập nhật lúc:** 2026-12-09 23:16 (+07:00)  
> **Trạng thái hiện tại:** **ĐÃ KHẮC PHỤC DỨT ĐIỂM VOICE JP THẬT (`571/571`), `369` CHARAICON THIẾU, CRASH NATIVE BOEHM GC `mprotect+8`, COLLIDER AREA 99 & `MQ_01_040`; ĐÃ NGHIỆM THU LIVE M1 (TẠO NHÂN VẬT KHÔNG SKIP `パーズ`) → M2 (`DF=1`) → M3 (TOÀN BỘ AREA 99 + CHIẾN ĐẤU PUNI/WOLF/CHAIN SKILL + `MQ_01_080` → `com/tuto/Finish` `DF=16` → `home/Enter` VỀ 3D ACADEMY TẠI `MQ_01_090`). SẴN SÀNG NỐI TIẾP M4 → M7 HẾT CHƯƠNG 1.**  
> **Phiên cập nhật gần nhất:** Conversation `a0c34c44-2b99-4d66-8777-bf42b2938bfa` (Kế hoạch tiếp tục: [docs/tutorial_ch1_plan.md](file:///E:/PostGitHub/AOPrivateServer/docs/tutorial_ch1_plan.md) | Báo cáo chi tiết: [docs/session_report.md](file:///E:/PostGitHub/AOPrivateServer/docs/session_report.md)).

---

## 1. Bối cảnh & Quyết định Chuyển hướng

* Nhánh cũ (`e:\PostGitHub\AO` — Rebuild Unity 6 Client) đã qua **63 phiên** (`handoff.md` 547 KB), mới chốt **Part 7 Tutorial** với **469 / 3,743 file `.cs` (~12.5%)** có logic thật và **3,274 file (~87.5%)** vẫn là IL2CPP stub rỗng. Repo `e:\PostGitHub\AO` được **giữ nguyên làm backup & tư liệu đối chiếu**, không xóa.
* Workspace **`E:\PostGitHub\AOPrivateServer`** giữ nguyên APK gốc `ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk` (Unity `2017.4.40f1`, IL2CPP) + Frida Hook + Local Private Server (.NET 9 + MessagePack + SQLite) để đạt **100% chuẩn OG** (UI, shader, 3D Academy, Field, Combat, VFX, `SkillCinema`/`ItemCinema`, animation).

---

## 2. 5 Nguồn Tư liệu Chuẩn của Project AO (Bắt buộc đối chiếu trước khi code API/Data)

1. **Workspace Private Server hiện tại:** `E:\PostGitHub\AOPrivateServer` (kèm dump ARM64 mới trích tại `tools\dump_arm64\`: `dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`).
2. **Kho Full JP Export từ AssetRipper:** `E:\PostGitHub\LastestAtelierOnlineDataJP\AssetRipperExportFinal` *(LƯU Ý: `ExportedProject\Assets\Resources\tutorialserverdata\` chứa sẵn các file JSON response mẫu gốc từ server NHN như `PartyInfo.json`, `PartyInv.json`, `AlchemyInfo.json`, `GachaInfo.json`!)*
3. **Kho Lastest JP (AssetStudio + Raw APK + Phone Cache 3,946 file):**
   * `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches` (`3,946` file = `3,879` UnityFS + `65` banner JPG + `3` file version mã hóa `01cb64a9...`, `3c1c521f...`, `4465d5de...`) — **KHÔNG chỉnh sửa/xóa thư mục này**.
   * `E:\PostGitHub\LastestAtelierOnlineDataJP\AOFullJPData` & `AssetStudioExport`
   * APK gốc: `E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk` (`90.23 MB`)
4. **Kho Data Unpack JSON/ADV/Voice/BGM/Models:** `E:\PostGitHub\atelier_online_data_unpack` (đủ 1,496 ADV, 12,512 voice `.m4a`, 59 BGM, 38 MasterData JSON, 73 SpawnList)
5. **Ghidra RE / Logic Dump (ARMv7, 100% khớp bản cuối JP v3.15.3):** `E:\ProjectAO\GhỉraExport\exportAOJP.c` (`141 MB`) & `dump.txt` (`12.9 MB`)
*(Backup Unity Client tham khảo thêm: `e:\PostGitHub\AO`)*

---

## 3. Hiện trạng Môi trường Máy & MuMu Player 12 (Đã Vá & Sẵn sàng)

| Thành phần | Trạng thái / Đường dẫn | Ghi chú quan trọng |
|---|---|---|
| **MuMu Player 12** | `E:\Program Files\Netease\MuMuPlayer\nx_main\` | Instance **`Main live Clone 1`** (`--vmindex 1`), Android **12**, cổng ADB **`127.0.0.1:16416`**, **Root bật (`uid=0`)**, landscape **`960x540`**, `STREAM_MUSIC = 90/100`. |
| **ADB & CLI** | `E:\Program Files\Netease\MuMuPlayer\nx_main\adb.exe` & `MuMuManager.exe` | Dùng `adb -s 127.0.0.1:16416 reverse tcp:18180 tcp:18180` và `forward tcp:27042 tcp:27042`. |
| **Kiến trúc MuMu & Patch Boehm GC** | Kernel `x86_64`; app chạy **`arm64-v8a`** qua `libtcb.so`. | **ĐÃ VÁ TRÊN ĐĨA** bằng [scripts/patch_mumu_libil2cpp.py](file:///E:/PostGitHub/AOPrivateServer/scripts/patch_mumu_libil2cpp.py) (backup gốc ở `/data/local/tmp/libil2cpp.so.orig`). Nếu cài lại APK, chạy `python E:\PostGitHub\AOPrivateServer\scripts\patch_mumu_libil2cpp.py --apply`. Cần bản gốc thì dùng `--restore`. |
| **Frida (PC + MuMu)** | PC: **`frida 16.7.19`**, **`frida-tools 13.7.1`** (`Python 3.14`).<br>MuMu: `/data/local/tmp/frida-server` (`16.7.19-android-x86_64`). | **Không nâng lên Frida 17** (Frida 17 bỏ global `Java`). |
| **.NET SDK** | `.NET 9.0.310` | `MessagePack 4.0.0`, `Microsoft.Data.Sqlite 9.0.10`. |
| **APK & Cache trên MuMu** | `jp.nhnpa.SJAO` (`v3.15.3`) + **`3,946` file (`659.9 MB`)** trong `/sdcard/Android/data/jp.nhnpa.SJAO/files/Caches`. | **Tình trạng DB hiện tại (`src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db`):** `ID=1` (`AO854425`), `NA=パーズ`, `GEN=2`, `player_tutorials = [DF=1, DF=5, DF=16]` (`TUTO=3`), Quest `100001001` (`STT=3, STP=2`). **Không reset DB** nếu muốn test tiếp từ **M4 (`MQ_01_090`)**. |

---

## 4. Các Phát hiện Kỹ thuật, Lỗi Đã Sửa & Tọa độ UI Kiểm chứng (`960x540`)

1. **Giao thức HTTP + MessagePack 0-based chuẩn xác (`exportAOJP.c`):**
   * `ResponseData<T> : ResponseDataCommon`: `0..15` common, `16 = API`.
   * `WealthInfo : PossessionInfo`: `[0]=DF`, `[1]=CHG { [0]=PRC, [1]=GVN }`; `PossessionInfo.CNT` có `[IgnoreMember]`.
   * `QuestDetail` (`0..34`, 35 field); `EquipFavorite` (`0..7`, 8 field); `PartyItemInfo.EnableItem` (`0..1`).
   * `title/user/Oauth`: `USER.URL = ""` (non-null); `HomeEnter.GB.GI` non-null; `PTY.MMB` có `DF=1`; `PartyMember.CD_V` dài `9` phần tử; `HuntStatus.STS` non-null; đồng phục Học viện chuẩn OG là `30020001`/`30020002`.
2. **Các fix đã triển khai & xác minh live ngày 2026-12-09:**
   * **Voice thật bản JP (`571/571`):** [build_tutorial_bundles.py](file:///E:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py) dùng `imageio_ffmpeg` chuyển `.m4a` sang mono 24 kHz PCM16 `FSB5` (`freq_idx=6`). Kiểm tra FMOD `AudioTrack` hoạt động (`48000 Hz, -5 dB, ACTIVE`).
   * **Boehm GC `mprotect+8` SIGSEGV:** `GC_unmap_old` (`0x11fea58`) hardcode `-6` (`movz w26, #0xfffa`) và được `0x120019c` gọi bất chấp biến `GC_unmap_threshold`. Đã vá 6 offset ARM64 qua `scripts/patch_mumu_libil2cpp.py` + fallback 10ms trong `hooks/ao_frida_hook.js` (**0 crash >40 phút**).
   * **`MapArea_99_001.dat`:** Đặt 4 collider `Game_MA_TutorialColl` thành `m_hitIsOnce=0, m_waitSec_NextHit=0.5, m_eMultiConditionCheck=0`, spawn `(-7.55, 0.0, 2.0)`, `PickUp_001` tại `(-7.52, 0.5, -1.0)` size `(6, 4, 4)`, tắt `183` GO Area-1.
   * **Thiếu `369` Character Portrait/Icon (`MQ_01_040` treo spinner):** Đóng gói đủ `icon_chara_all_*`, `icon_chara_bustup_*`, `icon_chara_face_*` bằng `build_chara_icon_bundles` (gồm Hiệu trưởng Joneswort `1001_00`).
   * **Joneswort kẹt bước đi trong `MQ_01_040`:** NavMesh của Area 1 kết thúc tại `z=3.19`; thêm `["1", "0"]` (`bWait=1, bUseAgent=0`) vào `eOrder 60` của `mq_01_040` để dùng `eSimpleMove`.
3. **Tọa độ tap UI đã kiểm chứng trên MuMu `960x540` (hữu ích khi chạy kiểm thử tự động):**
   * Title `Start` / ADV advance: `(480, 460)`
   * ADV `>>Skip`: `(905, 30)` → chờ `1.2s` → confirm `はい`: `(585, 395)`
   * ADV 2 lựa chọn (trên): `(480, 175)`; 1 lựa chọn giữa màn hình: `(480, 212)`; `Battle` tutorial `"はい"`: `(590, 398)`
   * Bảng `LESSON`: `次へ>>` `(775, 305)`, `閉じる` `(900, 507)`
   * Field hành động (`採取` / `会話`): `(890, 470)`; Battle skill 3 ô: Heroine `(495, 470)`, Sorel `(688, 470)`, Anise `(858, 472)`.

---

## 5. Trạng thái Code Hiện tại trong `E:\PostGitHub\AOPrivateServer`

* `AOPrivateServer.sln` — `dotnet build` **`0 Warning(s), 0 Error(s)`**
* `scripts/build_tutorial_bundles.py` — **`2,462` UnityFS LZ4 custom bundles** trong `CustomBundles/` (`1,468` ADV, `50` Texture/BG/Tutorial, **`369` CharaIcon**, `4` FieldTitle gồm `00_field_title.dat`, `spawnlist_99_001.dat`, `maparea_99_001.dat`, **`571` ADV voice thật JP FSB5 PCM16**).
* `src/AOPrivateServer/Assets/AoFileCrypto.cs` — `AoAssetStore` phục vụ **`6,369` entries** (`custom=2464` tính cả 2 overlay, `files=3946, custom=2462`, `omittedMissing=12883`).
* `scripts/patch_mumu_libil2cpp.py` + `hooks/ao_frida_hook.js` — Patch Boehm GC `mprotect+8` + Frida Java ART/HTTPS bypass hook.
* `src/AOPrivateServer/appsettings.json` — `"SkipForceTutorial": false`.
* `docs/` — [docs/tutorial_ch1_plan.md](file:///E:/PostGitHub/AOPrivateServer/docs/tutorial_ch1_plan.md), [docs/session_report.md](file:///E:/PostGitHub/AOPrivateServer/docs/session_report.md), và ảnh nghiệm thu trong `docs/screenshots/`.

---

## 6. Lệnh Khởi chạy Nhanh cho Phiên Kế tiếp (Tiếp tục ngay M4 → M7)

```powershell
# 1. Kết nối ADB MuMu 12 Clone 1 + port forward + frida-server + giữ adb daemon nếu dùng nhiều shell
$adb = "E:\Program Files\Netease\MuMuPlayer\nx_main\adb.exe"
& $adb connect 127.0.0.1:16416
& $adb -s 127.0.0.1:16416 reverse tcp:18180 tcp:18180
& $adb -s 127.0.0.1:16416 forward tcp:27042 tcp:27042
& $adb -s 127.0.0.1:16416 shell "su -c 'pidof frida-server || nohup /data/local/tmp/frida-server -D >/dev/null 2>&1 &'"

# 2. Chạy Local Private Server (.NET 9) — KHÔNG gọi /admin/reset nếu muốn nối tiếp ngay từ M4 MQ_01_090
dotnet run --project E:\PostGitHub\AOPrivateServer\src\AOPrivateServer

# 3. Chạy game kèm Frida hook (trong terminal khác)
python -u E:\PostGitHub\AOPrivateServer\scripts\run_frida_poc.py --seconds 0
```

*(Lưu ý: Nếu vừa cài mới hoặc reinstall APK `jp.nhnpa.SJAO`, phải chạy `python E:\PostGitHub\AOPrivateServer\scripts\patch_mumu_libil2cpp.py --apply` trước khi mở game.)*

---

## 7. Việc Cần Làm Tiếp theo (Nghiệm thu Live M4 → M7 Hết Chương 1)

1. **[x] M1–M3 ĐÃ XONG:** Tạo nhân vật `パーズ` (`GEN=2`), Prologue `MQ_01_020` (`DF=1`), toàn bộ Area 99 Gathering + Battle Tutorial + `MQ_01_080` → `com/tuto/Finish` (`DF=16`) → `home/Enter` (`TUTO=3`) về 3D Academy mở đầu `MQ_01_090`.
2. **[ ] M4 — Academy Alchemy Tutorial (Điểm bắt đầu ngay khi mở lại game):**
   * Hoàn tất `MQ_01_090` (`Main05_Academy002`) → Vạc Giả kim (`Main06_Alter001`, `AlterADV_010..030`) → chế `Healing Salve` (`10490001`) qua `home/alchemy/*` → `Main06_Academy003` (`MQ_01_100`). Chụp `m4_alchemy_tutorial.png`.
3. **[ ] M5 — Poppy Gacha + Composite/Forge + Equip Tutorial:**
   * `Main07_Gacha000..001` (`GachaADV_010..030`, kiểm tra `banner_gacha_event_tutorial.dat`, `home/gacha/*`) → `Main09_Composite` → `Main10_Equip`. Chụp `m5_gacha_forge_equip.png`.
4. **[ ] M6 — Academy Quest Board Tutorial:**
   * `Main11_Quest` (`Quest_001`, `QuestADV_010..020`, verify `0` NRE tại `QuestListWindow.Init`), nhận quest `300001003` & xuất phát (`home/quest2/{Start,Departure}`). Chụp `m6_quest_board.png`.
5. **[ ] M7 — Area 1 Thật & Hoàn thành Chương 1 `100001001` → Mở Chương 2 `100002001`:**
   * Vào `MapArea_01_001` (offline Photon) → hoàn thành quest Chương 1 `100001001` (`オルビュースの探索`) → `Main12_QuestClear` → `Main13_ManualItem` → `Main14_Present` → xác nhận **Chương 2 `100002001` (`出会い`) mở khóa**, **`0` `[CATCH-ALL]` chưa xử lý**, **`0` exception chặn luồng**. Chụp `m7_ch1_clear_ch2_unlock.png`.
6. **Chốt phiên kế:** Chạy `dotnet build`, đồng bộ ảnh M4–M7 vào `docs/screenshots/`, cập nhật `HANDOFF.md` & `session_report.md`, sau đó kiểm tra `git status` và commit/push lên GitHub (`AOPrivateServer`) theo yêu cầu người dùng.
