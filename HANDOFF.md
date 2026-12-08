# HANDOFF — Atelier Online JP v3.15.3 (`jp.nhnpa.SJAO`) APK Hook + Local Private Server

> **Cập nhật lúc:** 2026-12-08 23:17 (+07:00)  
> **Trạng thái hiện tại:** **ĐÃ KHÔI PHỤC TOÀN BỘ SERVER + ASSET PIPELINE CHO TUTORIAL & CHƯƠNG 1 (`SkipForceTutorial: false`), XÁC MINH LIVE M1 (TẠO NHÂN VẬT) & M2 TỚI CẢNH LỚP HỌC BERGAMOT (`MQ_01_020`), ĐANG DỪNG TẠI LỖI CRASH NATIVE BOEHM GC (`mprotect+8` / `libtcb.so` MUMU 12) NGAY CUỐI `MQ_01_020` TRƯỚC `com/tuto/Finish` (`DF=1`).**  
> **Phiên cập nhật gần nhất:** Conversation `a0c34c44-2b99-4d66-8777-bf42b2938bfa` (tiếp nối PoC gốc `77fc9913-7b90-4a04-a511-8695cb9cf48a`; nhánh Unity Rebuild cũ tham khảo tại `b548421c-7dad-4de4-8dab-f81b9bc4f0a8`).

---

## 1. Bối cảnh & Quyết định Chuyển hướng

* Nhánh cũ (`e:\PostGitHub\AO` — Rebuild Unity 6 Client) đã qua **63 phiên** (`handoff.md` 547 KB), mới chốt **Part 7 Tutorial** với **469 / 3,743 file `.cs` (~12.5%)** có logic thật và **3,274 file (~87.5%)** vẫn là IL2CPP stub rỗng. Repo `e:\PostGitHub\AO` được **giữ nguyên làm backup & tư liệu đối chiếu**, không xóa.
* Workspace **`E:\PostGitHub\AOPrivateServer`** giữ nguyên APK gốc `ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk` (Unity `2017.4.40f1`, IL2CPP) + Frida Hook + Local Private Server (.NET 9 + MessagePack + SQLite) để đạt **100% chuẩn OG** (UI, shader, 3D Academy, Field, Combat, VFX, `SkillCinema`/`ItemCinema`, animation).

---

## 2. 5 Nguồn Tư liệu Chuẩn của Project AO (Bắt buộc đối chiếu trước khi code API/Data)

1. **Workspace Private Server hiện tại:** `E:\PostGitHub\AOPrivateServer` (kèm dump ARM64 mới trích tại `tools\dump_arm64\`: `dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`).
2. **Kho Full JP Export từ AssetRipper:** `E:\PostGitHub\LastestAtelierOnlineDataJP\AssetRipperExportFinal` *(LƯU Ý CỰC QUAN TRỌNG: `ExportedProject\Assets\Resources\tutorialserverdata\` chứa sẵn các file JSON response mẫu gốc từ server NHN như `PartyInfo.json`, `PartyInv.json`, `AlchemyInfo.json`, `GachaInfo.json`!)*
3. **Kho Lastest JP (AssetStudio + Raw APK + Phone Cache 3,946 file):**
   * `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches` (`3,946` file = `3,879` UnityFS + `65` banner JPG + `3` file version mã hóa `01cb64a9...`, `3c1c521f...`, `4465d5de...`)
   * `E:\PostGitHub\LastestAtelierOnlineDataJP\AOFullJPData` & `AssetStudioExport`
   * APK gốc: `E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk` (`90.23 MB`)
4. **Kho Data Unpack JSON/ADV/Voice/BGM/Models:** `E:\PostGitHub\atelier_online_data_unpack` (đủ 1,496 ADV, 12,512 voice, 59 BGM, 38 MasterData JSON, 73 SpawnList)
5. **Ghidra RE / Logic Dump (ARMv7, 100% khớp bản cuối JP v3.15.3):** `E:\ProjectAO\GhỉraExport\exportAOJP.c` (`141 MB`) & `dump.txt` (`12.9 MB`)
*(Backup Unity Client tham khảo thêm: `e:\PostGitHub\AO`)*

---

## 3. Hiện trạng Môi trường Máy & MuMu Player 12 (Đã cài đặt & Đẩy Cache Sẵn)

| Thành phần | Trạng thái / Đường dẫn | Ghi chú quan trọng |
|---|---|---|
| **MuMu Player 12** | `E:\Program Files\Netease\MuMuPlayer\nx_main\` | Instance **`Main live Clone 1`** (`--vmindex 1`), Android **12**, cổng ADB **`127.0.0.1:16416`**, **Root bật (`uid=0`)**, landscape `960x540`. |
| **ADB & CLI** | `E:\Program Files\Netease\MuMuPlayer\nx_main\adb.exe` & `MuMuManager.exe` | Dùng `adb -s 127.0.0.1:16416 reverse tcp:18180 tcp:18180` và `forward tcp:27042 tcp:27042`. |
| **Kiến trúc MuMu** | Kernel thật **`x86_64`** (dù `uname -m` spoof `aarch64`); `jp.nhnpa.SJAO` chạy **`arm64-v8a`** qua `libhoudini.so`. | **BẮT BUỘC** dùng `frida-server` bản **`android-x86_64`**. |
| **Frida (PC + MuMu)** | PC: **`frida 16.7.19`**, **`frida-tools 13.7.1`** (`Python 3.14`).<br>MuMu: `/data/local/tmp/frida-server` (`16.7.19-android-x86_64`, copy sẵn ở `tools\frida\`). | **Không nâng lên Frida 17** vì Frida 17 bỏ global `Java`. |
| **.NET SDK** | `.NET 9.0.310` | `MessagePack 4.0.0`, `Microsoft.Data.Sqlite 9.0.10`. |
| **APK & Cache trên MuMu** | `jp.nhnpa.SJAO` (`v3.15.3`) + **`3,946` file (`659.9 MB`)** đã đẩy đủ vào `/sdcard/Android/data/jp.nhnpa.SJAO/files/Caches`. | `USERID=1` (`AO194994`, `アトリエ`, `GEN=2`, `FIRST_GEN_CHOOSED=1`) đồng bộ 100% với SQLite `ao_private.db`. |

---

## 4. Các Phát hiện Kỹ thuật Đã Xác minh & Cạm bẫy Đã Giải quyết (Bắt buộc đọc!)

1. **Giao thức HTTP + MessagePack 0-based chuẩn xác (`exportAOJP.c`):**
   * `multipart/form-data` gồm 2 part binary: `ses` (`Session`) và `req` (`API.Request`), key mảng nguyên 0-based `[Key(0)]`, `[Key(1)]`, ...
   * **Kế thừa trong MessagePack-CSharp (đã xác minh bằng `*Formatter__Serialize`):**
     * Field của lớp cha luôn đứng trước (`0..k`), rồi nối tiếp lớp con (`k+1..n`):
       * `ResponseData<T> : ResponseDataCommon`: `0..15` common, `16 = API`.
       * `WealthInfo : PossessionInfo`: chỉ **2 phần tử** (`[0]=DF`, `[1]=CHG { [0]=PRC, [1]=GVN }`); `PossessionInfo.CNT` có `[IgnoreMember]` và client tính số lượng từ `CHG.PRC + CHG.GVN`!
       * `QuestDetail : QuestBase : ResponseDetailBase`: đúng **35 phần tử (`0x23`, key `0..34`)**.
       * `EquipFavorite : EquipData`: **8 phần tử** (`0..6` EquipData, `7 = ID`).
       * `PartyItemInfo.EnableItem : ResponseBase`: **2 phần tử** (`[0]=DF`, `[1]=CATEG`).
2. **Các cạm bẫy NRE / IndexOutOfRange trong `Academy_Manager`, `AcademyLauncher` & `GameUtil` (ĐÃ FIX):**
   * **`title/user/Oauth`:** `USER` phải non-null và **`USER.URL = ""`** (không được `null`, nếu không sẽ mở cửa sổ EOS Refund).
   * **`HomeEnter.GB.GI`:** BẮT BUỘC non-null (`new Dictionary<string, List<object>>()`), vì `AcademyLauncher.Init` duyệt `GB.GI.Values` không check null khi `IS_UPDT <= 0`!
   * **`PTY.MMB` phải chứa Protagonist `DF = 1`:** `AcademyLauncher.<Init>m__0` tìm `x => x.DF == 1` và gọi `.LV.ToString()` không check null!
   * **`PartyMember.CD_V` phải có độ dài `9` (hoặc `null`):** `GameUtil.ConvertFromEquipData` truy cập tối đa index 8 (tự cấp phát `new int[9]` nếu `null`, ném `IndexOutOfRangeException` nếu gửi mảng ngắn hơn 8 phần tử!).
   * **`HuntStatus.STS`:** BẮT BUỘC non-null (`[]`), vì `AcademyLauncher.UpdateTreasureBadge` đọc `STS.Count` không check null.
   * **Đồng phục Học viện chuẩn OG:** `PartyInfo.json` dùng placeholder `30029999` (`Tシャツ`); đồ chuẩn OG trong `item.json` là **`30020001` (`アカデミーの錬金術士服♂`)** và **`30020002` (`アカデミーの錬金術士服♀`)**.
   * **Quest Status (`EQuestSTT` & `EQuestSTP`):** `1=Impossible, 2=Orderable, 3=Ordering, 4=Acheive, 5=Discard`; khi quest có `STT=3` (`Ordering`), `Academy_Manager` tự động gọi `POST /aoserver/nat/api/home/quest2/Show` (`QuestShowResponse { API = { QST } }`).
3. **Tình trạng User Test Hiện tại trên MuMu:** `USER ID=1` (`NA=アクア`, `GEN=2`, `TUTO=0` trong SQLite `ao_private.db`) đã qua Character Creation (M1) và đang ở đầu `MQ_01_020` (chưa chạm `com/tuto/Finish` `DF=1`). Muốn reset về mới tinh để test lại Character Creation từ đầu dùng `POST http://127.0.0.1:18180/admin/reset`.

4. **Các Cạm bẫy Bổ sung Đã Xử lý trong Phiên Tutorial (`2026-12-08`):**
   * **Character Creation Gate (`Menu_Title` -> `CharaSelectManager`):** Client bỏ qua màn hình tạo nhân vật nếu `SalonInfo.MAKE.GEN != 0`. `title/user/Create` nay khởi tạo `name=""`, `gender=0` và `GetOrCreateByGuid` giữ `name` rỗng cho tới `home/salon/Choose`. (Lưu ý bảng SQLite `players` không có cột `updated_at`.)
   * **Màn hình đen sau Prologue trong `MQ_01_020`:** Lệnh `[5]` (`eFIELD_PICTURE '0'`) chờ `AssetBundleManager.IsLoad("Game/UI/MapArea/UI_Field_Title/00_field_title")` phía sau `eBG_BLACK` vô hạn nếu thiếu `00_field_title.dat`. Đã thêm build `00_field_title.dat` (nhân bản từ `01_field_title.dat` + sửa UILabel sang `"アカデミー" / "王立学術学園"`) và `adv_bg_texture_*.dat` trong `scripts/build_tutorial_bundles.py`.
   * **Đứng kịch bản tại `eOrder: 98` (`ADV.ScriptVoiceADVPlayer` wait=`"1"`):** Khi `Sound/Vo/ADV/*` bị lược khỏi `version.dat`, `AssetLoader.Add` bỏ qua path -> `AssetLoader.Load` trả `callback(true)` trên hàng đợi rỗng -> `Sound_Manager.DownloadVoice` gọi `AssetBundleManager.Get(path)` bị `null` -> ném `NullReferenceException` trước khi gán `m_sLoadADVVoice = null`, làm `IsPlayADVVoice()` trả `true` vĩnh viễn và treo cứng các câu `eOrder: 98` (như `heroine_m_001` ngay sau lựa chọn `"「朝か……」"`). Đã sửa dứt điểm bằng cách đóng gói **571 AudioClip `.dat` FSB5 PCM16 tĩnh 0.05s (`44100 Hz, 1ch, 4484B`)** trong `build_tutorial_bundles.py` cho Tutorial/Ch.1/Ch.2 -> **0 lỗi NRE trong logcat** và qua mượt `heroine_m_001` tới Lớp học (`adv_bg_texture_0006.dat` + Bergamot).
   * **Area 99 Offline Mode:** `Game_MA_GateManager` giữ `s_bMultiMode = 0` đến tutorial MultiPlay `0x27` (sau Chương 1), nên Area 99 và Area 1 chạy hoàn toàn qua `PhotonNetwork.offlineMode = true`.

5. **Tác nhân Chặn Hiện tại Cần Xử lý Ngay ở Phiên Sau (MuMu `libtcb.so` Native Crash `mprotect+8`):**
   * **Triệu chứng:** App thoát đột ngột (`SIGSEGV, code 128 SI_KERNEL, fault addr 0x0`) ở `#00 /system/lib64/arm64/nb/libc.so (mprotect+8)` dưới lớp dịch x86_64->ARM64 `libtcb.so` của MuMu 12, gọi từ Boehm GC bên trong `libil2cpp.so` (`0x11ed248..0x11fec54`, `GC_remap`). Tái diễn ở 3 lần chạy quanh phút thứ ~2.5–6 (`pid 4928` uptime `382s` tại `NGUIText.WrapText`, `pid 5445` uptime `165s` tại `UIPanel.LateUpdate`, `pid 6009` uptime `143s` cuối `MQ_01_020` ngay sau thoại Bergamot `bergamot_m_004`).
   * **Đã thử:** Thêm `disableBoehmGcUnmap()` trong `hooks/ao_frida_hook.js` (`setenv("GC_UNMAP_THRESHOLD", "0", 1)` + `setenv("GC_FORCE_UNMAP_ON_GCOLLECT", "0", 1)` + patch bộ nhớ `base + 0x24b5900` (`6 -> 0`) và `base + 0x2584120` (`0 -> 0`)). Log Frida xác nhận cả 2 ghi nhận thành công (`libil2cpp.so @ 0x71f0000: GC_unmap_threshold 6 -> 0`), **nhưng** `pid 6009` vẫn crash tại `0x11fec54` -> `mprotect(x0, 0x3000, PROT_READ|PROT_WRITE)` ở `143s`.
   * **Giả thuyết / Hướng xử lý cho phiên kế:**
     1. Timer 500ms trong `ao_frida_hook.js` có thể patch `0x24b5900` *sau khi* Boehm GC `GC_init` đã đọc xong biến khởi tạo (vì `setenv` x86_64 của Frida không đồng bộ sang `environ` bên trong sandbox `libtcb.so` ARM64, hoặc `libil2cpp` init diễn ra trước tick 500ms đầu). Cần hook `android_dlopen_ext`/`dlopen` hoặc `call_constructors` / patch ngay `0x11fec54` (`GC_remap`) hoặc `GC_unmap` trong `libil2cpp.so` bằng Interceptor/Memory.patch trên dải RWX/RX của bộ nhớ tiến trình, hoặc giảm interval/hook `GC_init`.
     2. **Phương án thay thế rất đáng thử:** APK gốc (`ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk`) có sẵn **`lib/armeabi-v7a/`** (32-bit). Kiểm tra cài bản `--abi armeabi-v7a` (kèm `frida-server` x86 nếu dùng Java hook — kiểm tra MuMu ARM32 bridge) xem có tránh được hoàn toàn bug `mprotect+8` của `libtcb.so` 64-bit không.

---

## 5. Trạng thái Code Hiện tại trong `E:\PostGitHub\AOPrivateServer`

* `AOPrivateServer.sln` — build **`0 Warning(s), 0 Error(s)`**
* `scripts/build_tutorial_bundles.py` — đóng gói **`2,093` UnityFS LZ4 bundles** vào `CustomBundles/` (`1,468` ADV, `50` texture/ADV-BG, `4` FieldTitle gồm `00_field_title.dat`, `spawnlist_99_001.dat`, `maparea_99_001.dat` đã tắt 181 GO Area-1, và `571` ADV voice FSB5 PCM16 `Sound/Vo/ADV/*`).
* `src/AOPrivateServer/Assets/AoFileCrypto.cs` — `FileManager` Encrypt/Decrypt + `AoAssetStore` gộp `CustomBundles` + `files/Caches` thành **`6,000` entries** trong `AssetVersion\version.dat` (`omittedMissing=13249`).
* `src/AOPrivateServer/Protocol/CommonModels.cs`, `AcademyModels.cs`, `TutorialAndFieldModels.cs` — đầy đủ schema MessagePack 0-based cho toàn bộ luồng Title, Salon, Academy, Field/Explore, Battle, Alchemy, Forge/Composite, Gacha, Quest2, Party/Equip, Present, DailyMission, LoginBonus, Friend, Banner.
* `src/AOPrivateServer/Storage/PlayerDatabase.cs` — SQLite hỗ trợ `state_json`, `GetStateJson`, `SaveStateJson`, `ResetPlayer`, `ResetAllPlayers`, giữ `name=""`, `gender=0` trước Character Creation.
* `src/AOPrivateServer/Game/StarterStateBuilder.cs` & `PlayerStateService.cs` — trạng thái gameplay bền vững (`PlayerGameState`), parser `SpawnList_{areaId:D2}_001.txt`, quest `100001001` điều kiện `REG` chuẩn OG.
* `src/AOPrivateServer/appsettings.json` — `"SkipForceTutorial": false`.
* `src/AOPrivateServer/Program.cs` — đã nối ~40 endpoint cho toàn bộ Tutorial (Part 1–7) -> Chương 1 -> mở Chương 2 + `POST /admin/reset` + `SyncAppearance`.
* `hooks/ao_frida_hook.js` — Layer Java ART (UnityWebRequest + cleartext + URL) + `disableBoehmGcUnmap()` (đang thử nghiệm xử lý crash `mprotect+8`).

---

## 6. Lệnh Khởi chạy Nhanh cho Phiên Kế tiếp

```powershell
# 0. Rebuild custom bundles nếu có sửa script (không sửa files/Caches gốc!)
python E:\PostGitHub\AOPrivateServer\scripts\build_tutorial_bundles.py

# 1. Kết nối ADB MuMu 12 Clone 1 + port forward + đảm bảo frida-server chạy
$adb = "E:\Program Files\Netease\MuMuPlayer\nx_main\adb.exe"
& $adb connect 127.0.0.1:16416
& $adb -s 127.0.0.1:16416 reverse tcp:18180 tcp:18180
& $adb -s 127.0.0.1:16416 forward tcp:27042 tcp:27042
& $adb -s 127.0.0.1:16416 shell "su -c 'pidof frida-server || nohup /data/local/tmp/frida-server -D >/dev/null 2>&1 &'"

# 2. Chạy Local Private Server (.NET 9)
dotnet run --project E:\PostGitHub\AOPrivateServer\src\AOPrivateServer

# 3. Reset nhân vật về mới tinh nếu muốn test từ M1 Character Creation
# Invoke-RestMethod -Method Post http://127.0.0.1:18180/admin/reset

# 4. Chạy game kèm Frida hook (trong terminal khác)
python -u E:\PostGitHub\AOPrivateServer\scripts\run_frida_poc.py --seconds 0
```

*(Lưu ý khi test tự động qua PowerShell ngắn hạn: chạy `adb -P 5037 nodaemon server` nền để giữ port forward không bị ngắt giữa các shell.)*

---

## 7. Việc Cần Làm Tiếp theo (Dứt điểm `mprotect+8` Crash & Nghiệm thu M2 -> M7 hết Chương 1)

1. **Xử lý dứt điểm native crash `mprotect+8` / Boehm GC (`libtcb.so`) trên MuMu 12:**
   * Đối chiếu `0x11fca68..0x11ff400` trong `E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk` (`lib/arm64-v8a/libil2cpp.so`) xem tại sao `0x11fec54` (`mprotect`) vẫn chạy dù `0x24b5900 == 0` (kiểm tra `GC_unmap` / `GC_remap` bị gọi sau khi patch trễ, hay có đường dẫn `mprotect` khác cần patch trực tiếp trước `GC_init`). Đồng thời thử phương án chuyển ABI `--abi armeabi-v7a` nếu cần thoát hẳn translator `libtcb.so` 64-bit.
2. **Nghiệm thu Live từng Milestone M2 -> M7 (`SkipForceTutorial: false`):**
   * **M2:** Hoàn tất `MQ_01_020` -> `POST /aoserver/nat/api/com/tuto/Finish` (`DF=1`), vào Area 99.
   * **M3:** Area 99 (`MapArea_99_001.dat` + `spawnlist_99_001.dat`) — kiểm tra nhặt đồ (`PickUp` -> `explore/field/spot/Pick`), thoại Bergamot, chiến đấu tutorial (`Battle_001..011` -> `explore/field/battle/{Start,Finish}`) tới `End_FieldTutorial` (`DF=16`) về Academy. *(Lưu ý: nếu game hỏi `99_field_title.dat`, bổ sung nhân bản từ `01_field_title.dat` vào `build_tutorial_bundles.py`.)*
   * **M4:** Academy Alchemy (`Main05_Academy002` `MQ_01_090` -> `Main06_Alter001` chế `10490001` qua `home/alchemy/*` -> `Main06_Academy003` `MQ_01_100`).
   * **M5:** Poppy Gacha (`Main07_Gacha000..001`, `banner_gacha_event_tutorial.dat`) + Composite/Forge (`Main09_Composite`) + Equip (`Main10_Equip`).
   * **M6:** Academy Quest Board (`Main11_Quest`, 0 NRE ở `QuestListWindow.Init`), nhận quest `300001003` & xuất phát (`home/quest2/{Start,Departure}`).
   * **M7:** Area 1 thật (`MapArea_01_001`, xác nhận offline Photon) -> clear quest Chương 1 `100001001` (`オルビュースの探索`) -> `Main12_QuestClear` -> `Main13_ManualItem` -> `Main14_Present` -> **Mở khóa Chương 2 `100002001` (`出会い`)**, 0 `[CATCH-ALL]` chưa xử lý và 0 exception chặn luồng.
