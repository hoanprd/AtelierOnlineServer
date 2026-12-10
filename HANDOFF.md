# HANDOFF — Atelier Online JP v3.15.3 (`jp.nhnpa.SJAO`) APK Hook + Local Private Server

> **Cập nhật lúc:** 2026-12-10 23:23 (+07:00)  
> **Trạng thái hiện tại:** **HOÀN TẤT & NGHIỆM THU LIVE 100% M1 → M7 (Tạo nhân vật `パーズ` → Prologue → Area 99 → Alchemy → Gacha/Forge/Equip → Quest Board → Area 1 Clear Chương 1 `100001001` → Mở Chương 2 `100002001` `出会い` + Hoàn tất `Main12/13/14` & Điều khiển Tự do trên Area 1).**  
> **Kiểm chứng cuối:** `dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln` đạt **`0 Warning(s), 0 Error(s)`**; phiên chạy cuối trên MuMu 12 (`task-4767` + `task-4769`) ghi nhận **`0` `[CATCH-ALL]`**, **`0` `[ASSET MISS]`**, và **`0` exception** trong logcat Unity.  
> **Tài liệu liên quan:** Kế hoạch chi tiết ([docs/tutorial_ch1_plan.md](file:///E:/PostGitHub/AOPrivateServer/docs/tutorial_ch1_plan.md)) | Báo cáo phiên ([docs/session_report.md](file:///E:/PostGitHub/AOPrivateServer/docs/session_report.md)).

---

## 1. Bối cảnh & Kiến trúc Project

* Nhánh cũ (`e:\PostGitHub\AO` — Rebuild Unity 6 Client) giữ nguyên làm tư liệu đối chiếu (63 phiên, 469/3,743 file `.cs` có logic thật).
* Workspace **`E:\PostGitHub\AOPrivateServer`** giữ nguyên APK gốc `ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk` (Unity `2017.4.40f1`, IL2CPP) + Frida Hook + Local Private Server (`.NET 9` + `MessagePack 4.0.0` + `Microsoft.Data.Sqlite`) để đạt **100% chuẩn OG**.

---

## 2. 5 Nguồn Tư liệu Chuẩn của Project AO (Bắt buộc đối chiếu trước khi code API/Data)

1. **Workspace Private Server hiện tại:** `E:\PostGitHub\AOPrivateServer` (kèm dump ARM64 trong `tools\dump_arm64\`: `dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`).
2. **Kho Full JP Export từ AssetRipper:** `E:\PostGitHub\LastestAtelierOnlineDataJP\AssetRipperExportFinal` *(nổi bật `ExportedProject\Assets\Resources\tutorialserverdata\` chứa JSON response mẫu gốc từ server NHN)*.
3. **Kho Lastest JP (AssetStudio + Raw APK + Phone Cache 3,946 file):**
   * `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches` (`3,946` file) — **KHÔNG chỉnh sửa/xóa thư mục này**.
   * `E:\PostGitHub\LastestAtelierOnlineDataJP\AOFullJPData` & `AssetStudioExport`
   * APK gốc: `E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk` (`90.23 MB`)
4. **Kho Data Unpack JSON/ADV/Voice/BGM/Models:** `E:\PostGitHub\atelier_online_data_unpack`
5. **Ghidra RE / Logic Dump:** `E:\ProjectAO\GhỉraExport\exportAOJP.c` & `dump.txt`
*(Backup Unity Client tham khảo thêm: `e:\PostGitHub\AO`)*

---

## 3. Hiện trạng Môi trường & DB SQLite Đã Nghiệm thu

| Thành phần | Trạng thái / Đường dẫn | Ghi chú quan trọng |
|---|---|---|
| **MuMu Player 12** | `E:\Program Files\Netease\MuMuPlayer\nx_main\` | Instance `Main live Clone 1` (`--vmindex 1`), Android 12, ADB **`127.0.0.1:16416`**, Root bật, `960x540` landscape, `STREAM_MUSIC = 90/100`. |
| **ADB Ports** | `127.0.0.1:16416` | Lưu ý dùng `adb.exe -P 5037 nodaemon server` khi chạy từ automation để giữ `forward tcp:27042` & `reverse tcp:18180` không bị drop giữa các lệnh. |
| **Patch Boehm GC** | `scripts/patch_mumu_libil2cpp.py` | Đã vá 6 offset ARM64 trên đĩa (`/data/local/tmp/libil2cpp.so.orig` là backup gốc) + fallback trong `hooks/ao_frida_hook.js`. |
| **Frida** | PC `16.7.19` / MuMu `/data/local/tmp/frida-server` | **Không nâng lên Frida 17**. |
| **SQLite DB hiện tại** | `src\AOPrivateServer\bin\Debug\net9.0\data\ao_private.db` | **Player ID=1** (`AO854425`, `NA=パーズ`, `GEN=2`).<br>**`player_tutorials`:** `[1, 5, 16, 17, 18, 19, 20, 24, 25, 26, 29, 44]` (**`12` flag đã xong**).<br>**`Quests`:** `100001001` (`STT=4, STP=3, CLR=1`), `100002001` (`出会い`, `STT=3, STP=2, CLR=0`), `300001003` (`STT=3, STP=2`), `300001001` (`STT=2, STP=1`), `300001002` (`STT=2, STP=1`).<br>**`Presents`:** `[]` (`1001` đã nhận xong, Call `11,000`). **KHÔNG xóa DB này nếu tiếp tục chơi từ Chương 2.** |

---

## 4. Tóm tắt Kỹ thuật & Các Fix Đã Đưa vào Source

1. **`AoAssetStore` & Custom Bundles (`CustomBundles` + `scripts/build_tutorial_bundles.py`):**
   * Đã đóng gói **`2,588` custom bundles** / **`6,495` manifest entries** (`custom=2590`, `omittedMissing=12757`), bao gồm voice JP (`571/571`), ADV scripts, textures và **`126` bundle `ADV_Still_Texture`**.
2. **Protocol & Gameplay Fixes (`src/AOPrivateServer/Protocol/`, `Program.cs`, `Game/PlayerStateService.cs`):**
   * **M4 Alchemy (`PlayerStateService.cs`):** Loại bỏ công thức CBT-only `10890001` gây NRE `RecipeListWindow.<GetNewRecipeNum>m__4`.
   * **Area 1 Load (`Program.cs` & `PlayerStateService.cs`):** Bổ sung `PTY`, `WTH`, `GT`, `PNT`, `ALC`, `INV` trong `BuildFieldEnterPayload`; thêm `LoadEnemyLookup` + `ResolveEnemyDf` từ `enemy.json` và lọc boss event `pos >= 100_000` trong `ParseSpawnListForArea` (`SPT=52, ENS=30, GIM=11, NPC=9`).
   * **OG Delta-Only `ResponseDataCommon.QST` & `EQuestSTT` (`Program.cs` & `PlayerStateService.cs`):** Trả `QST = null` ở `home/Enter`, `home/quest2/Fill`, `quest2/Summary` và chỉ trả delta khi có quest mới/đạt mốc (`EQuestSTT.Acheive = 4`, `STP=3, CLR=1`); tách `GrantChapter1ClearRewardsAndUnlockCh2Locked` (unlock + auto-order Chương 2 `100002001` `出会い`).
   * **Present Box `Main14_Present` (`DF=44`) (`AcademyModels.cs` & `PlayerStateService.cs`):**
     * Đổi `SND` sang `NowJstString()` (`"yyyy-MM-dd HH:mm:ss"`) để `DateTime.Parse` trong `PresentListItem.Init` không ném `FormatException`.
     * Đặt `PresentInfoData.ITEM`, `WTH`, `CHR` là nullable mặc định `null` (trước đó `CHR = []` làm `PresentListItem.Init` kiểm tra `CHR != null` rồi đọc ngay `CHR[0]` gây `IndexOutOfRangeException`); auto-sanitize mảng rỗng về `null` trong `GetOrLoadLocked`.
     * Để `PresentReceiveData.PRD = []` khi nhận quà thành công (`PresentManager.CreateReceivedMessage` xem `PRD` là danh sách quà **lỗi/không nhận được**, tra `PRESENT_REASON_MAP` chỉ có key `97, 113, 99999`).
   * **Gate Map `com/profile/Info` (`TutorialAndFieldModels.cs`, `PlayerStateService.cs`, `Program.cs`):**
     * Bổ sung `PlayerInfoData` (đúng `21` field `[Key(0..20)]` từ `PlayerInfoFormatter__Serialize` `WriteArrayHeader(0x15)`) + `ProfileInfoResponse` + endpoint `/aoserver/nat/api/com/profile/Info` để `Game_UI_GateMap.CheckDegreeOFHardMode` mở bản đồ đi ra Area 1 không NRE.
   * **Manual Battle Item `Main13_ManualItem` (`DF=26` / `DF=29`) (`Program.cs` & `PlayerStateService.cs`):**
     * Map `/home/party/item/Info` & `/explore/field/party/item/Info` qua `HandlePartyItemInfo` trả `PartyItemChooseResponse` (`API = PartyItemInfoData` với `ENB` từ item `CATEG` `{12..16}`) và hỗ trợ `party/item/Choose` + `TUTO.DF=26`.

---

## 5. Bộ Ảnh Nghiệm thu Live M1 → M7 (Đầy đủ)

Lưu tại [docs/screenshots/](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/) và thư mục artifacts:
* **M1:** [m1_chara_create_live.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m1_chara_create_live.png) — Tạo nhân vật 3D `パーズ` (`GEN=2`)
* **M2:** [m2_mq01_020_done.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m2_mq01_020_done.png) — Prologue & lớp học `MQ_01_020` (`DF=1`)
* **M3:** [m3_area99_tutorial.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m3_area99_tutorial.png), [m3_wolf_win.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m3_wolf_win.png), [m4_academy_return_mq01_090.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m4_academy_return_mq01_090.png) — Area 99 thu thập, đánh sói & quay về Academy (`DF=5, 16`)
* **M4:** [m4_alchemy_tutorial.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m4_alchemy_tutorial.png) — Alchemy Tutorial (`DF=17, 18, 19`, Healing Salve `10490001`)
* **M5:** [m5_gacha_forge_equip.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m5_gacha_forge_equip.png) — Poppy Gacha & Forge/Equip Tutorial (`DF=20`)
* **M6:** [m6_quest_board.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m6_quest_board.png) — Quest Board Tutorial (`DF=24`, nhận `300001003`)
* **M7:** [m7_ch1_clear_ch2_unlock.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/m7_ch1_clear_ch2_unlock.png) — Clear Chương 1 `100001001`, mở Chương 2 `100002001` (`出会い`, `"ソレルと会話 0/1"`) & hoàn tất `Main12/13/14` (`DF=25, 26, 29, 44`)

---

## 6. Lệnh Khởi chạy Nhanh (Nếu Tiếp tục Mở Rộng Sang Chương 2+)

```powershell
# 1. Giữ ADB server ổn định + kết nối MuMu 12 Clone 1 + port forward/reverse + frida-server
$adb = "E:\Program Files\Netease\MuMuPlayer\nx_main\adb.exe"
& $adb connect 127.0.0.1:16416
& $adb -s 127.0.0.1:16416 reverse tcp:18180 tcp:18180
& $adb -s 127.0.0.1:16416 forward tcp:27042 tcp:27042
& $adb -s 127.0.0.1:16416 shell "su -c 'pidof frida-server || nohup /data/local/tmp/frida-server -D >/dev/null 2>&1 &'"

# 2. Chạy Local Private Server (.NET 9)
dotnet run --project E:\PostGitHub\AOPrivateServer\src\AOPrivateServer --no-build

# 3. Chạy game kèm Frida hook
python -u E:\PostGitHub\AOPrivateServer\scripts\run_frida_poc.py --seconds 0
```
*(Ghi chú: Đang giữ nguyên working tree chưa tự ý `git commit` / `git push`; chỉ commit/push khi người dùng yêu cầu.)*
