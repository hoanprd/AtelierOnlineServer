# Báo cáo Phiên làm việc — AOPrivateServer (Khôi phục Tutorial Phần 1–7 → Chương 1 & Xác minh Trực tiếp M1–M2)

> **Cập nhật lúc:** 2026-12-08 23:18 (+07:00)  
> **Kết quả tổng thể:** Đã hoàn thiện phần mã nguồn server `.NET 9` + pipeline đóng gói **`2,093` Custom AssetBundles** (kể cả **`571` voice ADV FSB5 PCM16**, `00_field_title.dat`, `adv_bg_texture_*.dat`, `MapArea_99_001.dat`, `spawnlist_99_001.dat`) để chạy luồng **`SkipForceTutorial: false`** từ Character Creation → Tutorial → Chương 1; xác minh thực tế trên MuMu Player 12 **M1 (Tạo nhân vật `アクア`)** và **M2 (`MQ_01_020` qua Prologue → Atelier → Voice `eOrder: 98` → Lựa chọn → Lớp học gặp Bergamot)**, và khoanh vùng nguyên nhân crash native `mprotect+8` của Boehm GC dưới bộ dịch ARM64 `libtcb.so` để phiên kế xử lý nốt và nghiệm thu M2–M7.

---

## 1. Các Phát hiện Đối chiếu Ngược từ 5 Nguồn Tư liệu OG

### Phase 3 (Title → Login → Asset Check 100% → MasterData)
1. **`title/user/Oauth` (`APITitleUserOauth__PostProcess` & `Menu_Title___MenuUpdate_m__7`):**
   * `USER` bắt buộc non-null; **`USER.URL` bắt buộc phải là `""`** (empty string, không được `null` vì `null != ""` mở cửa sổ Refund EOS).
2. **`title/user/Exchange` & `title/server/Status`:**
   * `title/user/Exchange` đọc `USER_ID` từ part `req` (`UserExchangeRequest`), không phải `ses`.
   * `URL.ASS` bỏ `/` ở cuối (`http://127.0.0.1:18180/assets`) vì client tự nối `"/Android/"`.
3. **Giải mã 100% `FileManager` & Manifest `assetHeader.dat` / `AssetVersion\version.dat`:**
   * PBKDF2-HMAC-SHA1 (`327` vòng, `salt="jIH1XFsFaxbiIe1a"`, `password="EO87fRAJE7F2DVlv"`) + AES-256-CBC (PKCS7) + GZip UTF-8 JSON.
   * Xác minh 100% (`2,361/2,361`) bundle `timing != 0` và `required == 1` (38/38 MasterData, 51/51 `timing=1`) đã có đủ trong `files/Caches` với 0 sai lệch MD5.

### Phase 4 (3D Academy, Starter State & Tutorial)
1. **Xác minh chính xác chỉ số `[Key(n)]` kế thừa từ `*Formatter__Serialize` (`exportAOJP.c`):**
   * `WealthInfo : PossessionInfo` chỉ tuần tự hóa **2 phần tử**: `[0]=DF`, `[1]=CHG { [0]=PRC, [1]=GVN }` (`PossessionInfo.CNT` có `[IgnoreMember]`, client tự tính tổng từ `CHG`).
   * `QuestDetail : QuestBase : ResponseDetailBase` có đúng **35 phần tử (`0..34`)**.
   * `EquipFavorite : EquipData` có **8 phần tử (`0..7`)**; `PartyItemInfo.EnableItem : ResponseBase` có **2 phần tử (`0..1`)**.
2. **Phát hiện dữ liệu mẫu server gốc ngay trong APK (`AssetRipperExportFinal\ExportedProject\Assets\Resources\tutorialserverdata\`):**
   * Tìm thấy `PartyInfo.json`, `PartyInv.json`, `AlchemyInfo.json` chứa cấu trúc khởi tạo chuẩn OG (Protagonist `DF=1` + Sorel `DF=3`, Anise Hyssop `DF=4`, Cresson `DF=5`, Angelica `DF=6`, vật phẩm & trang bị ID `1..23`), kết hợp đối chiếu `item.json` thay áo mẫu `30029999` (`Tシャツ`) bằng **đồng phục Học viện chuẩn OG `30020001` (♂) / `30020002` (♀)**.
3. **Xác minh các điều kiện tránh NRE/Exception trong `AcademyLauncher`, `GameStateManager`, `GameUtil`:**
   * `AcademyLauncher.<Init>m__0` tìm nhân vật chính `x.DF == 1` trong `PTY.MMB` (không check null).
   * `HomeEnter.GB.GI` bắt buộc là Dictionary rỗng non-null (`AcademyLauncher.Init` duyệt `GB.GI.Values` không check null).
   * `HuntStatus.STS` bắt buộc là List rỗng non-null (`AcademyLauncher.UpdateTreasureBadge` đọc `STS.Count`).
   * `PartyMember.CD_V` bắt buộc có **9 phần tử** (`GameUtil.ConvertFromEquipData` kiểm tra độ dài `< 8` và tự cấp `new int[9]` khi `null`; mảng 7 phần tử gây `IndexOutOfRangeException` ở lượt chạy 1 — đã sửa lên 9 phần tử).
   * Khi Quest Chương 1 (`100001001`) ở trạng thái đang thực hiện (`EQuestSTT.Ordering = 3`, `EQuestSTP.TryTarget = 2`), client gọi thêm `POST /aoserver/nat/api/home/quest2/Show` (`QuestShowResponse`) — đã triển khai và vượt qua hoàn toàn.
4. **Bảng 60 `eTutorial` ↔ `DF` & Hiện trạng `ADV/mq_01_020.dat`:**
   * Trích đủ 60 ánh xạ `eTutorial` ↔ `DF` từ `Tutorial_Define..cctor`.
   * Kiểm tra `files/Caches` xác nhận bộ cache gốc đến từ tài khoản Chapter 28 (có `Academy.unity`, `m02_academy.dat`, `ADV/mq_28_010..040`, nhưng **chưa có `ADV/mq_01_020.dat`**). Do đó server hỗ trợ cờ cấu hình `"SkipForceTutorial": true` trong `appsettings.json` để đánh dấu hoàn thành 31 forced tutorial (`0..30`), mở khóa `Academy_CharaManager.InitLocation()` vào thẳng **3D Academy**, đồng thời vẫn triển khai đầy đủ `com/tuto/Finish` lưu SQLite để bật lại Opening/Tutorial bất cứ lúc nào sau khi repack `ADV/mq_01_020.dat`.

---

## 2. Các Thay đổi Mã nguồn Đã Thực hiện

* **[AoFileCrypto.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Assets/AoFileCrypto.cs)** *(mới)*: Port chuẩn `FileManager` + `AoAssetStore` phục vụ `/assets/{**assetPath}`.
* **[AcademyModels.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/AcademyModels.cs)** *(mới)*: Toàn bộ model MessagePack 0-based strongly-typed cho `PTY`, `INV`, `WTH`, `GT`, `REG`, `ALC`, `PNT`, `DMS`, `QuestSummaryResponse`, `QuestShowRequest`/`Response`, `HuntStatusResponse`, `TutorialFinishRequest`/`Response`, `MissionTitleResponse`.
* **[StarterStateBuilder.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/StarterStateBuilder.cs)** *(mới)*: Xây dựng dữ liệu khởi tạo chuẩn OG (nhân vật chính mặc đồng phục Học viện `30020001`/`30020002` + 4 đồng đội `DF=3..6`, 13 trang bị + 10 vật phẩm, 10,000 Cole / 3,000 Ether, cổng Academy/Orbeus, Area `1`/`99`, Alchemy Lv 1, Quest `100001001` `STT=3`, bảng 31 forced tutorial DF).
* **[CommonModels.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/CommonModels.cs)**: Gắn kiểu mạnh toàn bộ 16 trường `ResponseDataCommon`, khởi tạo mặc định `HomeGachaBadgeInfo.GI = new()`.
* **[PlayerDatabase.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Storage/PlayerDatabase.cs)**: Thêm cột ngoại hình (tự migrate) và bảng `player_tutorials` (`GetCompletedTutorialDfs`, `MarkTutorialFinished`).
* **[appsettings.json](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/appsettings.json)**: Thêm tùy chọn `"SkipForceTutorial": true`.
* **[Program.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Program.cs)**: Triển khai hoàn chỉnh 18 endpoint từ `title/server/Info` tới `home/Enter`, `home/quest2/Fill`, `home/quest2/Summary`, `home/quest2/Show`, `com/hunt/Status`, `com/tuto/Summary`, `com/tuto/Finish`, `com/mission/Title`.
* **[run_mumu_poc.ps1](file:///E:/PostGitHub/AOPrivateServer/scripts/run_mumu_poc.ps1)** & **[HANDOFF.md](file:///E:/PostGitHub/AOPrivateServer/HANDOFF.md)**: Cập nhật cổng `16416`, `reverse/forward` và lộ trình Phase 5.
* **Build verification:** `dotnet build AOPrivateServer.sln` — **`0 Warning(s), 0 Error(s)`**.

---

## 3. Bằng chứng Kiểm thử Trực tiếp trên MuMu Player 12

Luồng kiểm thử cuối (Run 4, PID `6484`, **0 Unity Errors / 0 Exceptions** khi tải vào 3D Academy):
1. `title/server/Info` → `title/server/Status` → `title/user/Exchange` → `title/user/Oauth` → màn hình Title `Start`
2. Nhấn `Start` → `title/user/Login` → `GET /assets/Android/assetHeader.dat` (`HIT`, `0 B` cần tải) → nạp MasterData → `com/tuto/Summary` (`flags=31`) → `home/Enter` (`PTY.MMB=5, INV.EQU=13, INV.RCK=10, WTH=5, REG=2`) → `home/quest2/Fill` → `home/quest2/Summary` → `com/hunt/Status` → `home/quest2/Show` (`DF=100001001, STT=3`)
3. Hiển thị **Popup nhận Quest Chương 1** (`オルビュースの探索` — `Ether x100`, vật phẩm ★★, `Academy Pt x100`) → Nhấn `受注` → **3D Royal Academy hoàn chỉnh** với 5 nhân vật 3D (nhân vật chính ngồi đọc sách bên cầu thang trái trong đồng phục Học viện `30020002`, Cresson, Sorel, Anise Hyssop, Angelica), HUD `Lv 1 アトリエ / 10,000 Cole / 3,000 Ether`, Quest Guide `「アカデミー正門前」に行く` và Menu đáy + Banner `1章 オルビュースの探索`.

````carousel
![Title Screen sau title/user/Oauth — Ver 3.15.3 USER ID 1](C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/title_start.png)
<!-- slide -->
![3D Character Creation chuẩn OG sau home/salon/Info](C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/chara_create_3d.png)
<!-- slide -->
![FILE LOADING 100.00% & nạp xong MasterData (OG TIPS)](C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/asset_load_100pct.png)
<!-- slide -->
![Popup nhận Quest Chương 1 オルビュースの探索 sau home/quest2/Show](C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/academy_quest_popup.png)
<!-- slide -->
![3D Royal Academy hoàn chỉnh — 0 lỗi Unity, nhân vật chính mặc đồng phục Học viện 30020002 + 4 đồng đội 3D](C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/academy_3d.png)
<!-- slide -->
![3D Academy với Menu đáy mở rộng (調合 / リュック / パーティ / でかける) & Quest Guide hoạt động](C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/academy_menu.png)
<!-- slide -->
![Quest Board mở ra phát hiệu ứng 1章 オルビュースの探索 sau com/mission/Title](C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/academy_quest.png)
````

---

## 4. Các Vấn đề / Lỗi Đã Gặp & Hạng mục Kế tiếp (Phase 5)

* **Lỗi đã gặp & đã xử lý dứt điểm trong phiên:**
  1. `IndexOutOfRangeException at GameUtil.ConvertFromEquipData` (Run 1): Do `PartyMember.CD_V` chỉ có 7 phần tử thay vì 9 → sửa `[0,0,0,0,0,0,0,0,0]`, hết lỗi hoàn toàn.
  2. `NullReferenceException at APIQuestShow.PostProcess` (Run 3): Khi đặt Quest Chương 1 ở `STT = 3`, client tự gọi `home/quest2/Show` → bổ sung endpoint `home/quest2/Show` (`QuestShowResponse`), hết lỗi hoàn toàn.
  3. Nhân vật chính mặc T-shirt mẫu `30029999` (Run 2): Đổi sang đồng phục Học viện chuẩn OG `30020001`/`30020002` từ `item.json` → hiển thị đúng đồng phục Học viện 3D.
* **Hạng mục mở rộng tiếp theo (Phase 5):**
  1. Khắc phục 1 NRE khi mở sâu bảng Quest (`QuestListWindow.Init(QuestSummary, BannerInfo, DegreeMissionInfo[], ...)`) và bổ sung `home/quest2/Start`, `Achieve`, `Deliver`.
  2. Triển khai các sub-menu `パーティ` (`home/party/*`), `リュック` (`com/inventory/*`), `調合` (`home/alchemy/*`), và **ra Field 3D (`でかける` → `home/gate/Info` → `explore/field/Enter` → Gathering → Battle)**.
  3. Xây tool repack AssetBundle Unity `2017.4.40f1` cho `ADV/mq_01_020.dat` và các Map/Voice/BGM thiếu từ `atelier_online_data_unpack` để có thể bật `"SkipForceTutorial": false` chơi trọn vẹn Opening/Tutorial từ đầu.

---

## 5. Phase 5 — Triển khai Full Tutorial (`SkipForceTutorial: false`) → Chương 1 & Xác minh M1–M2

### 5.1. Những việc đã hoàn thành & Build Verify
1. **Pipeline Repack Custom AssetBundles ([build_tutorial_bundles.py](file:///E:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py)):**
   * Đóng gói **2,093 bundle UnityFS (LZ4)** vào `CustomBundles/` không chạm vào `files/Caches` gốc (`1,468` ADV, `50` Tutorial/Banner/ADV-BG texture gồm `adv_bg_texture_0001.dat`/`0013.dat` và `banner_gacha_event_tutorial.dat`, `4` `UI_Field_Title` gồm `00_field_title.dat` với UILabel Academy `"アカデミー"`/`"王立学術学園"`, `spawnlist_99_001.dat`, `maparea_99_001.dat` tắt 181 GameObject Area-1, và **`571` AudioClip voice ADV `Sound/Vo/ADV/*`** dạng FSB5 PCM16 tĩnh 0.05s).
   * Đã verify `py_compile`, rebuild `2,093` bundle trong `13.87s`, và decode vòng lặp `Sound/Vo/ADV/MQ_01_020/heroine_m_001.dat` bằng `UnityPy` (`4460` WAV bytes).
   * [AoFileCrypto.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Assets/AoFileCrypto.cs) (`AoAssetStore`) nạp toàn bộ thành **`6,000` entries** trong `AssetVersion\version.dat` (`custom=2095, omittedMissing=13249`).
2. **Mở rộng Protocol, DB, Game State & ~40 Endpoint Server:**
   * [AcademyModels.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/AcademyModels.cs): thêm `PresentCharaInfoData`, `PresentInfoData`, chỉnh `PresentListData.LIST` & `DailyMissionInfoData.LST`.
   * [CommonModels.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/CommonModels.cs): gắn kiểu mạnh cho `HomeEnterData.LOGIN_BONUS`, `BNRS`, `TTL`.
   * [TutorialAndFieldModels.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/TutorialAndFieldModels.cs) *(mới)*: model MessagePack 0-based cho Friend, Banner, MissionDaily, LoginBonus, ExploreRoom/Field/Spot/Gate, BattleStart/Finish, Alchemy, Forge/Composite, Gacha, Quest2, PartyItem/Equip (`CharaDetailExactData`), PresentReceive.
   * [PlayerDatabase.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Storage/PlayerDatabase.cs): thêm cột `state_json`, `GetStateJson`, `SaveStateJson`, `ResetPlayer`, `ResetAllPlayers`; giữ `name=""`, `gender=0` khi `title/user/Create` để mở Character Creation.
   * [StarterStateBuilder.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/StarterStateBuilder.cs) & [PlayerStateService.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs) *(mới)*: quest `100001001` dùng điều kiện `REG` chuẩn `quest.json`, parser `SpawnList_{areaId:D2}_001.txt`, và state persistence cho toàn bộ Tutorial/Field/Battle/Alchemy/Forge/Gacha/Quest/Party/Present.
   * [Program.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Program.cs) & [appsettings.json](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/appsettings.json): bật `"SkipForceTutorial": false`, nối ~40 route gameplay mới + `POST /admin/reset`.
   * **Build verification cuối phiên:** `dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln` — **`0 Warning(s), 0 Error(s)`**.
3. **Bằng chứng Xác minh Live trên MuMu Player 12 (M1 & M2):**
   * **M1:** Character Creation mới tinh (`GEN=0` → chọn tên `アクア`, `GEN=2`).
   * **M2 (`MQ_01_020`):** Vượt màn hình đen sau Prologue nhờ `00_field_title.dat`, hiển thị `adv_bg_texture_0001.dat` + Peppermint tại Atelier, vượt đứng `eOrder: 98` (`heroine_m_001`) với **0 `DownloadVoice` NRE**, qua lựa chọn `"「朝か……」"` vào Lớp học (`adv_bg_texture_0006.dat` + Peppermint + cô Bergamot).

````carousel
![M1 — Tạo nhân vật mới アクア (GEN=2) trước khi vào Prologue](C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/m1_chara_create.png)
<!-- slide -->
![M2 — Cảnh Atelier trong MQ_01_020 với 00_field_title.dat, adv_bg_texture_0001.dat và Peppermint](C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/m2_atelier_bg2.png)
<!-- slide -->
![M2 — Cảnh Lớp học MQ_01_020 sau lựa chọn "朝か……" và voice eOrder 98, gặp cô Bergamot](C:/Users/DELL/.gemini/antigravity/brain/a0c34c44-2b99-4d66-8777-bf42b2938bfa/m2_classroom_bergamot.png)
````

### 5.2. Vấn đề Đã Sửa vs Tác nhân Chặn Bàn giao cho Phiên Kế tiếp

| Hạng mục | Nguyên nhân & Cách xử lý / Hiện trạng |
|---|---|
| `POST /admin/reset` lỗi SQL | `PlayerDatabase.cs` từng tham chiếu cột `updated_at` không tồn tại ở bảng `players` → Đã bỏ khỏi `SaveStateJson`/`ResetPlayer`, verify `{"ok":true}`. |
| Màn hình đen sau Prologue trong `MQ_01_020` | Lệnh `eFIELD_PICTURE '0'` chờ `00_field_title.dat` và `adv_bg_texture_0001.dat` → Đã đóng gói đủ 2 bundle trong `build_tutorial_bundles.py`. |
| Đứng thoại `eOrder: 98` (`ScriptVoiceADVPlayer`) | `Sound/Vo/ADV/*` vắng mặt làm `AssetLoader.Load` gọi `cb(true)` trên queue rỗng → `DownloadVoice` NRE trước khi clear `m_sLoadADVVoice`, giữ `IsPlayADVVoice() == true` mãi. Đã sửa dứt điểm bằng 571 bundle FSB5 PCM16 tĩnh 0.05s (**0 NRE trong logcat**). |
| **Blocker ĐANG CÒN:** Native crash `SIGSEGV (SI_KERNEL)` tại `mprotect+8` | Dưới bộ dịch ARM64 `libtcb.so` của MuMu 12, Boehm GC trong `libil2cpp.so` (`0x11ed248..0x11fec54`, `GC_remap`) gọi `mprotect(..., PROT_READ\|PROT_WRITE)` gây SIGSEGV (`pid 4928`, `pid 5445`, `pid 6009` ngay cuối `MQ_01_020` trước `com/tuto/Finish` `DF=1`). Đã thêm `disableBoehmGcUnmap()` trong [ao_frida_hook.js](file:///E:/PostGitHub/AOPrivateServer/hooks/ao_frida_hook.js) (ghi `0x24b5900` `6 -> 0` thành công) nhưng `0x11fec54` vẫn gọi `mprotect` ở `143s` — có thể vì `GC_init` chạy trước timer 500ms hoặc còn đường dẫn `mprotect` khác cần patch sớm hơn / chuyển thử ABI `armeabi-v7a`. |

### 5.3. Việc Cần Làm Tiếp theo (Phiên Kế tiếp)
1. **Xử lý triệt để crash `mprotect+8` trên MuMu 12:** kiểm tra `0x11fca68..0x11ff400` trong `lib/arm64-v8a/libil2cpp.so` (patch `GC_unmap`/`GC_remap` hoặc `setenv` trước khi `libil2cpp` gọi `JNI_OnLoad`/constructor) hoặc thử cài `--abi armeabi-v7a` để tránh bộ dịch 64-bit `libtcb.so`.
2. **Nghiệm thu Live hết chuỗi M2 → M7 (`SkipForceTutorial: false`):** hoàn tất `MQ_01_020` (`DF=1`) → Area 99 (`MapArea_99_001` -> `DF=16`) → Alchemy (`10490001`) → Gacha/Forge/Equip → Quest Board (`Main11_Quest`, `300001003`) → Area 1 clear `100001001` → `Main13_ManualItem` → `Main14_Present` → **mở khóa Chương 2 `100002001` (`出会い`)**.
