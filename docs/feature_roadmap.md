# Bảng Kiểm toán Toàn diện Tính năng & Lộ trình Phát triển `AOPrivateServer` (Chuẩn OG JP `v3.15.3`)

> **Cập nhật lúc:** 2026-12-21  
> **Phạm vi đối chiếu:** Toàn bộ 5 nguồn OG JP `v3.15.3` (`dump.cs` **285 class API**, `exportAOJP.c`, **38 bảng MasterData**, `version.dat` **19,249 bundle**, `atelier_online_data_unpack`), `PC Caches` (**3,879/19,249** bundle gốc JP), `CustomBundles/` (**8,213** bundle đã build — gồm **`+55` `SpawnList` JP**, **`+10` Mirror clone `106/107`**, **`+2,547` JP ADV voice**), kho bổ sung **EN OBB Archive** (`com.boltrend.atelieren-1.0.0.6`, **33,427** file), và toàn bộ mã nguồn `src/AOPrivateServer/` (**9** file Endpoint, **16** file Service/Game, **42** bảng CSV nạp bởi `GameConfigStore` — `37` bảng `table/` + `5` bảng `master_override/`).

> [!IMPORTANT]
> **QUY TẮC BẮT BUỘC VỀ ROADMAP (SYNC MANDATE):**  
> Mọi Agent chính và Subagent **trước khi** nghiên cứu, lập `/plan` hoặc triển khai bất kỳ giai đoạn/tính năng nào thuộc lộ trình **BẮT BUỘC phải đọc kỹ file [feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md) này** để nắm đúng trạng thái hiện tại, kho tài nguyên khả dụng (`JP + EN OBB + unpack`), điều kiện mở khóa OG và các quyết định đã chốt. Sau khi hoàn tất & nghiệm thu từng hạng mục, **BẮT BUỘC cập nhật lại bảng trạng thái (`✅/🟡/🟠/🔒/❌`) và ghi chú ngay tại đây**.

---

## Quy ước Trạng thái & Chỉ số Độ phủ Hiện tại

| Ký hiệu | Ý nghĩa |
|---|---|
| ✅ **Đã xong (Chuẩn OG)** | API, logic server, config CSV và luồng client hoạt động đầy đủ (đã qua SmokeTest / MuMu). |
| 🟡 **Một phần / Giới hạn phạm vi** | Hệ thống lõi đã chạy đúng OG nhưng mới phủ một phần nội dung (vd: mới tới Chương 3, hoặc thiếu nhánh phụ). |
| 🟠 **Stub / Tạm bợ** | Có route để client không rơi vào Catch-All / không crash, nhưng logic rỗng hoặc chỉ đủ vượt Tutorial. |
| 🔒 **Khóa có chủ đích** | Đã cài cơ chế chặn sạch chuẩn OG (trả `ERR != 0` + `POP`) vì chưa hoàn thiện nội dung/asset bên trong. |
| ❌ **Chưa triển khai** | Client có tính năng & API nhưng server chưa map route (rơi vào Catch-All) hoặc trả dữ liệu trống hoàn toàn. |

**Chỉ số Tổng quan Hệ thống:**
- **API Client (`dump.cs`):** **`236 / 283`** class API cụ thể (concrete leaf, trừ `APIBase`/`APISimple`) đã có route trên server (`47` API chưa map, tập trung ở `home/ranking/*`, `com/friend/*`, `com/chat/*`, `com/profile/takeover/*`, `title/user/{Cancel,Coop,Logout,mapping/*}`, `com/product/*`, và vài alias root/common cũ như `quest/*`, `common/inventory/*`, `extra/quest/Finish`, `home/shop/Info`, `com/wealth/Info`, `forge/qualit/Enforcey`). *(Đã bổ sung ở GĐ 1: `com/fairy/{Area,Item,Pick}`, `home/inventory/Restore` + alias `explore/field/inventory/Restore`, `com/profile/{Comment,Title}`.)*
- **MasterData Gốc (`38 / 38` bảng):** `2,471` quest (`CATEG 1..8`, tới Chương 52), `16` area (`areaInfo.json`), `8` làng (`townInfo.json`), `36` hầm ngục (`dungeonInfo.json`), `10` Extra Quest (`extraquest.json`), `103` nhân vật (`41` Playable trong `chara.json`), `1,568` vật phẩm (`item.json`), `4,282` skill (`skill.json`), `838` quái (`enemy.json`), `1,647` danh hiệu/mốc thành tựu (`degree.json`), `127` tiền tệ/vé (`wealth.json`), `18` slot shop (`12` danh mục hoạt động trong `shop.json`), `41` mục thám hiểm (`treasure.json`), `7` bảng điểm Giáng Lâm (`adventbattle.json`).
- **Tài nguyên AssetBundles (`version.dat` `19,249` bundle):** Khi kết hợp `JP PC Caches` (`3,879`) + `EN OBB Archive` (`15,638` khớp `version.dat`), tổng độ phủ asset gốc đạt `15,833 / 19,249`; khi cộng thêm `CustomBundles` (`5,591` bundle đã build) đạt **`16,652 / 19,249` (86.5%)** và cộng tiếp dữ liệu thô sẵn sàng build từ `atelier_online_data_unpack` (audio thoại + `73/73` `SpawnList` + `1,498` ADV) đạt **`19,207 / 19,249` (99.8%)**.

---

## 1. Kiểm toán Tài nguyên Đa nguồn (`JP PC Caches` + `CustomBundles` + `EN OBB` + `unpack`)

Việc bổ sung kho **EN OBB Archive** (`com.boltrend.atelieren-1.0.0.6`, đường dẫn nội bộ cấu hình qua `appsettings.Local.json` — **TUYỆT ĐỐI CHỈ ĐỌC**) giải quyết gần như toàn bộ nút thắt asset trước đây của `PC Caches` (**49.3% → 99.8%** tổng `version.dat`):

| Mức độ phủ trên toàn bộ `19,249` bundle của `version.dat` | Số bundle khả dụng | Tỷ lệ |
|---|---:|---:|
| **Trước khi có EN OBB** (`JP PC Caches` + `CustomBundles`) | `9,497 / 19,249` | **49.3%** |
| **Ngay sau khi gộp EN OBB** (`JP PC Caches` + `CustomBundles` + `EN OBB`) | `16,652 / 19,249` | **86.5%** |
| **Tổng sẵn sàng build** (`+ unpack` audio thoại & `73/73` `SpawnList`) | **`19,207 / 19,249`** | **99.8%** |
| **Còn thiếu thực tế** (`31` `Tutorial/_Texture` *(EN có `42` ảnh tại `Tutorial/Texture`)*, `8` `Scene/MapArea`, `2` `Game/Field`, `1` `ADV_Item_Texture`) | **`42 / 19,249`** | **0.2%** |

| Nhóm Asset (`version.dat`) | JP `PC Caches` | EN OBB Archive | Tổng hợp `JP + EN` | Tổng `version.dat` | Kho bổ sung (`CustomBundles` / `unpack`) |
|---|---:|---:|---:|---:|---|
| **`Scene/MapArea` (Cảnh 3D)** | `17` | `55` | **`57`** | `65` | Đủ **100% 10 vùng thường** (`1, 2, 3, 4, 5, 6, 7, 10, 90, 99`) + `101`, `102 [8/8]`, `107_001` |
| **`Game/TownMap` (Làng 2D + Spot)** | `0` | **`16`** | **`16`** | `16` | **100% cả 8 làng** (`townmap_map_01..08` & `townmap_spotdata_01..08`) |
| **`Dungeon/` (Prefab sinh tầng)** | `9` | **`86`** | **`86`** | `86` | **100% cả 18 bộ hầm ngục** (gồm `10001` `7/7` Ch.4 & `100001` `8/8` Ch.5) |
| **`SpawnList` (Dữ liệu điểm Map)** | `17` | `63` | **`65`** | `73` | `unpack/public/jp/export/SpawnList/` có đủ **`73 / 73`** file `.txt` gốc |
| **`Game/Gimmick` (Cơ quan Map)** | `13` | **`37`** | **`37`** | `37` | **100%** (tường nứt, cột dịch chuyển, cổng hầm...) |
| **`Effect/Particle` (Hiệu ứng VFX)** | `22` | **`224`** | **`224`** | `224` | **100%** (cộng thêm `7` custom FX trong `CustomBundles`) |
| **`Direction/Skill` (`SkillCinema`)** | **`562`** | `495` | **`562`** | `562` | **100%** (`80 / 80` Blaze Arts tồn tại trong `version.dat`) |
| **`Game/Chara` (Model nhân vật/đồ)** | **`1,304`** | **`1,304`** | **`1,304`** | `1,304` | **100%** |
| **`Game/Enemy` (Model quái vật)** | **`121`** | `120` | **`121`** | `121` | **100%** |
| **`ADV/` (Kịch bản hội thoại)** | `30` | `1,144` | `1,157` | `1,498` | `unpack` + `CustomBundles` có đủ **`1,498 / 1,498`** bản JP |
| **`Sound/Vo/ADV` (Lồng tiếng Nhật)** | `50` | **`7,805`** | **`7,805`** | `10,352` | Bản EN dùng **nguyên lồng tiếng Nhật**; `unpack/public/audios` có `12,571` file |
| **`Sound/Music` (Nhạc nền BGM)** | `22` | `53` | `53` | `57` | `CustomBundles` đã build đủ **`57 / 57`** |
| **`Icon/`** | `1,338` | `3,677` | `3,773` | `4,153` | `PC + CustomBundles` đạt **`4,148 / 4,153`** |
| **`Banner/`** | `2` | **`15`** | **`15`** | `15` | EN chứa chữ tiếng Anh — dùng làm tham chiếu bố cục/Việt-Nhật hóa khi cần |
| **`Master/` (38 bảng MasterData)** | **`38`** | `38` | **`38`** | `38` | **Luôn dùng bản JP gốc** |

### Danh sách 8 Cảnh 3D Còn Thiếu Sau Khi Gộp `JP + EN` (`57 / 65`)
Toàn bộ 8 cảnh thiếu chỉ thuộc các biến thể **Hard Mode endgame (`106_*`, `107_*`)**:
- Area `106` (`鏡界フラーレス`): `maparea_106_001`, `maparea_106_002`, `maparea_106_003`, `maparea_106_101_dun`, `maparea_106_102_dun`
- Area `107` (`鏡界カヌス`): `maparea_107_002`, `maparea_107_003`, `maparea_107_101_dun`

*(Ghi chú: Hình học gốc của 8 cảnh này là `06_001..003`, `06_101..102_dun`, `07_002..003`, `07_101_dun` đều **đã có 100%** trong EN OBB, và cả 8 file `SpawnList` tương ứng đều đã có đủ trong `unpack`.)*

### Quy tắc Tương thích Nhị phân & Bản địa hóa (`Unity 2017.4.30f1` EN → `2017.4.40f1` JP)
Đã kiểm tra trực tiếp cấu trúc `UnityFS` (`v6 / 5.x.x`) bằng `UnityPy` giữa JP (`2017.4.40f1`) và EN (`2017.4.30f1`):
1. **Dùng trực tiếp không sửa nội dung (Trung lập ngôn ngữ):**
   - `Scene/MapArea/*`, `Dungeon/*`, `Game/Gimmick/*`, `Effect/Particle/*` (cùng `Assembly-CSharp.dll` MonoScript, cùng key lowercase `m_Container`).
   - `Game/TownMap/Data/townmap_spotdata_01..08`: chỉ chứa ID cấu trúc (`m_linkSpotId`, `m_spotKind`, `m_NpcId`, `m_advName` như `village_0101`), **không chứa chữ tiếng Anh**.
   - `Sound/Vo/ADV/*`: EN giữ nguyên âm thanh lồng tiếng Nhật (`seiyuu` JP).
   - *(Lưu ý kỹ thuật GĐ 2: Cần kiểm chứng runtime trên MuMu Player 12 lần đầu khi APK JP `2017.4.40f1` nạp bundle `2017.4.30f1` đối với `Shader` / `MonoBehaviour` của `townmap_map_01`, `Dungeon_00010001`, `maparea_03_001`.)*
2. **Bắt buộc vá text EN → JP qua `UnityPy` vào `CustomBundles/` trước khi cấp cho client:**
   - `Game/TownMap/townmap_map_01..08`: chứa đúng `1` `UILabel` chữ `"leave"` → vá sang nhãn JP tương ứng trước khi build.
   - `Game/UI/MapArea/UI_Field_Title/00..10_field_title`: chứa chữ tiếng Anh (`Fairyland`, `Olbius`...) → chỉ dùng bản JP hoặc tự động ghép text từ `master/fieldName.json`.
   - `Banner/*`: ảnh banner chứa chữ tiếng Anh → chỉ dùng bản JP sẵn có hoặc thay ảnh đã Việt/Nhật hóa.
3. **TUYỆT ĐỐI KHÔNG lấy từ EN thay thế cho JP:**
   - `Master/*` (`38/38` đã đủ ở JP PC Caches) và `ADV/*` (đã đủ `1,498/1,498` bản JP trong `unpack` + `CustomBundles`).
4. **Đường dẫn Portable (`AGENTS.md §4.5`):** Không hardcode đường dẫn ổ đĩa EN OBB vào code/script commit lên Git; luôn cấu hình qua `EnObbAssetsPath` trong `appsettings.Local.json` (gitignored) hoặc biến môi trường.

---

## 2. Kiểm toán 9 Nhóm Tính năng Toàn Game (`AO v3.15.3`)

### Nhóm 1 — Thế giới & Khám phá (World, Field, Town, Dungeon, Hard Mode)

| Tính năng | Trạng thái | Điều kiện mở khóa `[Xác minh OG]` | Công dụng & Tác động tới game | Ghi chú hiện trạng & Rủi ro |
|---|---|---|---|---|
| **Bản đồ Dã ngoại (`MapArea`) & Thu thập (`spot/Pick`)** | ✅ **Đã xong (`10/10` vùng thường + `4/4` `鏡界` — GĐ 3A–3E)** | Mở dần qua Main/Side Quest (`AreaUnlockRule.csv` Default-Deny: `1/99` luôn mở, `10` qua `200003003`, `2` qua `200006002`, `3` qua `100011003`, `5` qua `200016006`, `6` qua `100033001`, `7` qua `100038001`, `101/102/106/107` qua `HardModeTitle`; debug/GĐ4 `4/8/9/90` `Enabled=0`). | Vòng lặp gameplay cốt lõi: nạp multi-stage `SpawnList` (`mapInfo.json`), dedup `(spotType, pos)`, thu thập (`119/119` nguyên liệu thô quest, 0% tắc cốt truyện), đụng quái & thay thế tại chỗ `QuestEnemySpawn`. | Đã vá lỗi tách bare `\r` trên `17/73` `SpawnList` (`build_tutorial_bundles.py` + `Field.cs`/`DungeonAndVillage.cs`) & kiểm chứng live MuMu Areas `2, 3, 6, 101, 106` (zero pink shaders, `AUDIT rc=0`). |
| **Cột dịch chuyển (`Gate` — 55 cổng) & World Map** | ✅ **Đã xong** | Chạm cột `Gimmick` (`gate/Stamp`) để kích hoạt; nhảy nhanh qua `gate/Jump`; chặn tràn túi `CNT > SZ` (`explore/field/Enter`). | Mở rộng không gian khám phá và rút ngắn di chuyển giữa các điểm. | Đã khớp OG cho Area `1` và `10`; mở vùng mới chỉ cần khai báo điều kiện mở cổng & gate data. |
| **Mê cung `迷いの森` (`fairyRoute.json`) & Gimmick** | ✅ **Đã xong** | Side Quest Ch.1 `200001018` (`Field_Fairy DF=32`). | Giải đố theo ánh sáng Peppermint (`fx_field002`), đi sai warp về cửa rừng; mở đường sang Đầm Sen & Fairy Land. | Đã build đủ 4 FX Peppermint và xử lý `QuestArea` Type 12 (`15001..`). |
| **Chu kỳ Ngày/Đêm & Thời tiết (`eWeather`: Sun/Rain/AfterRain/Snow/Wind)** | 🟡 **Ngày/Đêm ✅, Mask `WEA_*` ✅ (`4A`), chưa xoay giờ động** | `SpotWeatherRule.csv` + `ResolveWeatherMaskArray` chuẩn `exportAOJP.c` (`[Sun,Rain,AfterRain,Snow,Wind]` → `[WEA_FIN,WEA_CLO,WEA_RAI,WEA_SNO,WEA_AFR]`). | `FrogOil (10)` chỉ hiện khi `Rain/AfterRain`; `RainWater (8)` giữ `Sun/Rain/AfterRain` tại Area `1` & `10` và chỉ `Rain/AfterRain` từ Area `2+`. | Đã kiểm chứng SmokeTest `11A` (`Area 1` có `4` spot `FrogOil` `WEA_FIN=0, WEA_RAI=1, WEA_AFR=1`; Area `2` `44` spot hợp lệ). Vòng xoay thời tiết động theo giờ sẽ hoàn thiện ở `3E`. |
| **Ngôi làng / Thị trấn (`Village / TownMap` — 8 làng)** | ✅ **Đã xong (GĐ 2)** | Làng đầu (`VIL=1` — Albus) mở tại **Chương 4 (`100004002`)**; tổng `8` làng trong `townInfo.json`. | Hồi phục HP theo phí nhà trọ OG (`VillageInfo.CNT` / `VillageConfig.csv`, Town 1 = `10` Cole), mua đặc sản vùng (`village/shop/com/*`), xem hội thoại dân làng (`ADV/village_*`), trả quest `VIL`. | Đã vá `"leave" → "出る"` trên đủ `8/8` `townmap_map_01..08.dat` vào `CustomBundles/`, gỡ `townmap_spotdata_01` tổng hợp cũ để phục vụ đủ `8/8` `townmap_spotdata_01..08.dat` OG từ EN OBB, và hoàn thiện `OnEnterVillage`/`HealAtVillage` (SmokeTest `10A`/`10B` + HTTP live 200). |
| **Hầm ngục (`Dungeon` — 36 hầm ngục, tới 50 tầng)** | ✅ **Đã xong (`29/32` bật — GĐ 2 & 3A–3E)** | Đã bật `10001/100001..003/20001/20101..20103`, `30001..30003`, `50001..50002`, `50101..50102`, `60001..60004`, `70002..70004`, `1020101..1020103`, `1060003..1060004`, `1070004`, `8020001` (`29` bật; giữ khóa debug/GĐ4 `1/10002/20002/20003/40001/40002/9990001`). | PVE leo tầng + `FieldDungeon` (`cols[9]` fix, `type 9/12`, lookup `mapInfo.json`), boss tầng & `QuestEnemySpawn` theo `(DungeonId, DungeonFloor)` (`850001001..1006` tại `8020001 5F POS=1001/1002`), deadlock-safe `QuestOrderedOrCleared` cho `30002 31..35F` & `50001 31..40F`. | Đã qua **SmokeTest `10A..10I`, `11C/11D`, `12A–12E`** (`PASS=155, FAIL=0`). |
| **Thế giới Gương / Hard Mode (`鏡界` — Area 101, 102, 106, 107 + `8020001`)** | ✅ **Đã xong (GĐ 3E — `5M-A` & `5A-A`)** | `MasterHardModeInfo` kiểm `Profile.TTLS` chứa `DF=1001` + `Flag 59`; server khóa cứng đến **`HardModeUnlockChapter = 31`** (Kết Season 1 thật sự) ở cả `Economy.cs` lẫn `Degree.cs`. | Nội dung Endgame (`Lv 60–75` `[Server-Only]`), quái `100xxxx`, chuỗi cốt truyện `Event == 28` (`800028001..120`, rematch `800028988..998`) & `ExtraQuest` (`850001xxx` qua `explore/dungeon/quest2/Extra/Finish` `EX_DF0..4`). | Đã clone **8 scene + 2 BattleArea** (`106_*`/`107_*`) từ EN OBB `06/07` (`lowercase` externals) — **verify live `maparea_106_003.dat` (`Lv70 鏡のレッドキャップ`) & `101` (`Lv62 鏡ぷに`) + `EXクエスト` dialog (`AUDIT rc=0`)**. *Lưu ý:* bản clone chưa có hạt bụi tím riêng (chỉ filter tím `MasterCameraFilterInfo`). |

### Nhóm 2 — Cốt truyện & Hệ thống Nhiệm vụ (`quest.json`: 2,471 quest)

| Tính năng | Trạng thái | Điều kiện mở khóa `[Xác minh OG]` | Công dụng & Tác động tới game | Ghi chú hiện trạng & Rủi ro |
|---|---|---|---|---|
| **Chính tuyến (`CATEG=1` — 52 Chương, 211 quest)** | ✅ **Xong `52 / 52` Chương (GĐ 3A–3E)** | Từng chương mở khi đạt bộ `Degree` trong `quest.json` `UNLOCK` (Key Side Quest `2002..2052` + `22`/`32` + `12` + `AcademyPoints` + `SpecificEnemyKillCount`). | Xương sống cốt truyện trọn bộ Season 1 (`Ch.1–31`) & Season 2 (`Ch.33–52`), mở Area `2, 3, 5, 6, 7`, `8` Làng, `29` Dungeon. | `MaxImplementedMainChapter=52`, **`2,547` JP ADV voice mới** (`0` silent fallback), chỉ còn `1` texture thiếu toàn `version.dat`: `ADV/ADV_Item_Texture/adv_item_texture_0043`. Verify live `39章 巫女チコリ` + `40..43章` khóa đúng OG. |
| **Nhiệm vụ Phụ (`CATEG=2` — 360 quest)** | ✅ **Xong Ch.1–52 (GĐ 3A–3E)** | Khóa theo chương + chuỗi tiên quyết `SideQuestPrerequisite.csv` (`+15` dòng trial & Mirror rematch). | **Key Side Quest** mở Chương chính; chiêu mộ **`Angelica (DF=6)`** (`200010007`) & **`Valerian (DF=7)`** (`200016006`, mặc `30029999`). | Đã qua **SmokeTest `11A/11E/12A–12D`**; tất cả `119/119` nguyên liệu thô quest đều có nguồn rớt (`GatherDropPool.csv` `364` dòng). |
| **Nhiệm vụ Nhân vật (`CATEG=5` — 334 quest)** | 🟡 **Hoạt động cơ bản** | Mở sau `100001001` + sở hữu nhân vật trong `Party.MMB` + đạt Degree cấp nhân vật (`3010..3042`). | Mở khóa câu chuyện riêng và thưởng trang bị/Ether/tài nguyên cho 41 Playable Charas. | Đã lọc theo `MMB` & Degree; một số quest cao hơn cần bản đồ vùng sau & kiểm tra bổ sung `CQ_*` voice từ EN OBB. |
| **Ủy thác (`CATEG=3` — 391 quest)** | ✅ **Ch.1–52 + Cooking `310xxx` + Special + Ticket (GĐ 3A–3E)** | Tutorial: `3` bài (`300001001..003`); mở dần Ch.1–52 (`+83` dòng trong `CommissionPool.csv`) + `8` **Cooking `310001001..008`** + Special `900000001..012, 051..052, 056` + `30` Ticket Quests `900000013..042`. | Cày **Academy Point (`9999`)**, Cole, Ether, nguyên liệu nấu ăn (`【食材報酬】`), Dầu cường hóa/Muỗng. | Verify live tab `依頼` (`【腕試し】プニ左衛門` + `公認試験1..4`) & tab `特殊` (`みんなで討伐 Lv5` + `強化`); `24/24` Boss `bOnlyOnline=1` đã bật `OnlyOnline=0`. |
| **Khảo thí Học viện (`CATEG=4` — 8 bài thi)** | ✅ **Mở đủ `8 / 8` bài thi (GĐ 3A–3E)** | `EnableOfficialExams=true`; `400004001/05001/10001/15005/16001..003/20001`; giới hạn `1 lần/ngày JST` khi **Clear hoặc Giveup**. | Đánh Boss thử thách (`公認試験 1..5`) nhận `Academy PT`, `Ether`, `50010001`. | Verify live `公認試験1..4` (`p3f2_03_quest_comm.png`) & cooldown `12A` (`400020001` Lv45). |
| **Nhiệm vụ Sự kiện / Đột kích / Vé (`CATEG=6, 7, 8` — 1,174 quest)** | ❌ **Chưa triển khai** | `強化/スプーン` mở sau **Ch.5** (dùng vé `DF=24/25`); Sự kiện & `降臨バトル` mở theo lịch Event / điều kiện `UNLOCK` (`DF=1001` v.v.). | Chiếm ~47% tổng quest toàn game; nguồn cày nguyên liệu nâng cấp, Muỗng Tiên, nhân vật Event (`Radiata 3012`, `Lycoris 3013`), và chiến dịch theo mùa. | Sẽ xây dựng trong GĐ 2 (mở `強化/スプーン` Ch.5) và GĐ 4 (Event Scheduler CSV). |

### Nhóm 3 — Nhân vật & Đội hình (`chara.json`: 103 nhân vật, 41 Playable)

| Tính năng | Trạng thái | Điều kiện mở khóa `[Xác minh OG]` | Công dụng & Tác động tới game | Ghi chú hiện trạng & Rủi ro |
|---|---|---|---|---|
| **Hệ thống Nhân vật (`41` Playable: `2` Main, `7` Học viện/Sự kiện, `32` Gacha/Collab)** | ✅ **Mở khóa đủ 41/41 (GĐ 1)** | 5 nhân vật cốt truyện qua `PARTY_IN`; toàn bộ **39 nhân vật không phải Hero** (gồm cả chị em Tiên hoa `3012/3013`, đồng đội Học viện & khách mời Atelier) đã khả dụng qua **Gacha (`GachaPool.csv`)**; trùng đổi Kẹo Limit Break `chara.EXC`. | Quyết định toàn bộ chiều sâu chiến thuật, role, passive nội tại & `Blaze Arts`. | Model 3D đủ `1,304/1,304`; đã xác minh `41/41` `EXC > 0` trong `chara.json` và tuyển mới mặc đồ tân thủ `30029999`, `ROLETYPE=0`, không tự gắn `FRM` (SmokeTest `9B-2`/`9B-3`). Event `800014xxx` (GĐ 4) vẫn mở rộng đường cốt truyện riêng cho `3012/3013`. |
| **Đội hình (`FRM` 4 slot), Khay Item Trận (`MANU/AUTO`), Đề xuất & Yêu thích (`Recommend/Fav`)** | ✅ **Đã xong** | Mở dần trong Tutorial (`Main10_Equip`, `Main13_ManualItem`, `First_PartyEdit 48`). | Tổ chức đội ra trận 4 người, trang bị bom/thuốc hồi máu, lưu bộ đồ yêu thích. | Hoạt động ổn định, không tự nhét đồng đội mới vào `FRM`. |
| **Trang bị Chính (`WR/WL/HD/BD/AC`), Ngoại trang (`CD_EQU/CD_V`) & Khóa giới tính/cấp/2H/`GROUP_DF`** | ✅ **Đã xong** | `Main10_Equip`; thân áo khóa giới tính chuẩn `MasterItem.IsEnableOK` (136/136 mũ Unisex); đồ `QTYLM=120` yêu cầu Lv 50; vũ khí 2 tay (`WPN_KIND=2/3/4/6/7/10`) khóa khiên (`eROD=5` gậy vẫn cầm khiên chuẩn OG); `GROUP_DF` khóa vũ khí riêng nhân vật. | Tăng chỉ số, cung cấp Kỹ năng Vũ khí (`SPC`) & Trait (`TRT`); thay áo thời trang không mất chỉ số; đủ `3` ô `AC`. | Đã vá icon 4 khiên lỗi APK gốc (`318..321 -> icon_skill_07121`) qua `MasterOverride_Skill.csv`, sửa trần `AC` `2→3`, thêm `IsTwoHandWeaponKind` & `GROUP_DF`, và bật `AllowDeliverFromContainerAtHome=1` nộp thẳng từ `CON` tại Học viện (SmokeTest `10H` + live MuMu `p2f_d_01_nelke_equip.png`). |
| **Trang bị Phụ (`サブ装備` — `party/equip/sub/*`)** | ✅ **Đã có API & logic** | Có sẵn trong màn `パーティ -> 装備` (`SubEquip`). | Lắp thêm trang bị phụ để cộng dồn phần trăm chỉ số mà không đổi ngoại hình. | Đã có `GetSubEquipInfo`/`ChooseSubEquip`; cần đối chiếu lại số slot mở theo cấp & công thức tỷ lệ chỉ số phụ cho giai đoạn giữa-cuối game. |
| **Thẩm mỹ viện (`キャラエディット / Salon`)** | ✅ **Đã xong** | Sau cờ `Flag 39` → `Flag 45` (`First_Unlock_CharaEdit`) trong Menu phụ. | Đổi giới tính, tóc, màu tóc, da, mặt, mắt cho nhân vật chính. | Đã sửa triệt để lỗi đơ sau lưu. |

### Nhóm 4 — Chiến đấu & Kỹ năng (`enemy.json`: 838 quái, `skill.json`: 4,282 skill)

| Tính năng | Trạng thái | Điều kiện mở khóa `[Xác minh OG]` | Công dụng & Tác động tới game | Ghi chú hiện trạng & Rủi ro |
|---|---|---|---|---|
| **Vòng lặp Chiến đấu (`Start / Finish / Escape / Annihilated`)** | ✅ **Đã xong (Solo)** | Từ Field Tutorial (`Main04_Battle*`). | Chiến đấu ATB thời gian thực (client tính toàn bộ 74 `EBattleEffectKind`), server xử lý wave, EXP, rương rơi, điều kiện quest. | Hoạt động ổn định trên cả Field & Quest Boss. |
| **Passive Hậu chiến (`USSKL -> SKL`: `181`, `117`, `118`)** | ✅ **Đã xong** | Kích hoạt khi đội hình `FRM` mang `181` (EXP), `117` (Trộm Ether), `118` (Nhân đôi rương thường). | Giúp Trait `戦闘経験値増加` & nội tại nhân vật có hiệu lực thật sau trận. | Đã xác thực sở hữu trên server + SmokeTest Suite 8. |
| **Hồi sinh khi Toàn diệt (`battle/Revive`)** | ✅ **Đã xong & verify live (GĐ 1)** | Khi cả đội bị tiêu diệt hoàn toàn trong trận. | Tiêu `復活チケット` (`DF=11`, `BattleReviveTicketCost=1`) hoặc Cole (`DF=1`, `BattleReviveColeCost=10`) để hồi sinh đánh tiếp tại chỗ. | Đã verify live trên MuMu 12 **không cần reload Học viện** sau khi mua `ShopDF=902` (`1→0`, `0` Cole, SmokeTest `9F`/`9H`). Giữ nguyên reset tốc độ `x2→x1` chuẩn APK gốc (`7A`). |
| **Tuyệt kỹ `Blaze Arts` (`SkillCinema_*`)** | 🟡 **Đã xong & bảo vệ theo bundle** | Mở theo cấp `BA` trong `chara.json` và tồn tại `SkillCinema_*` trong `version.dat`. | Tung tuyệt kỹ có cắt cảnh 3D. | `80/80` `SkillCinema` trong `version.dat` đều đã có sẵn trong `PC Caches`. |
| **Vật phẩm dùng ngoài Field (`item/{Heal,Cure,Sprinkle}`)** | ✅ **Đã xong & verify live** | Vật phẩm `fieldItem.json` (17 loại) / Bột Tiên `10510001`. | Hồi HP/giải trạng thái ngoài trận & rắc Bột Tiên tăng phẩm chất thu thập. | Hỗ trợ qua `GatherToolRule.csv`; `10510001 妖精の粉` mở bán ở `ShopDF=204` (tab `2 アイテム`, `150` Cole, Daily `5`) & LoginBonus Ngày 3 (`×2`), đã verify live `explore/field/item/Sprinkle` trên MuMu 12 (`8B`). |
| **Chiến đấu Nhảy vào Hỗ trợ (`battle/Join`)** | 🟠 **Stub (Solo)** | Chế độ Multiplayer (`MultiPlay`). | Đồng đội trong phòng vào phụ đánh Boss. | Thu thập tài liệu cho **GĐ 5 (Project AO)**; giữ solo ở bản Offline. |

### Nhóm 5 — Tăng trưởng, Giả kim & Cường hóa

| Tính năng | Trạng thái | Điều kiện mở khóa `[Xác minh OG]` | Công dụng & Tác động tới game | Ghi chú hiện trạng & Rủi ro |
|---|---|---|---|---|
| **Điều chế Giả kim (`調合` — `/alchemy/*`)** | ✅ **Đã xong (Chuẩn OG)** | Từ Tutorial (`Main06_Alter001`); mở rộng công thức khi nhặt nguyên liệu/đạt mốc. | Chế trang bị & vật phẩm chiến đấu; tính phẩm + `品質上昇 (127)` chỉ `MAT`, kế thừa/tăng bậc/tổ hợp Trait, Đại Thành Công `GRT=1`, `EXN = LV * 20`. | Đã kiểm chứng cả Unit/SmokeTest & Live MuMu 12. |
| **Nấu ăn (`料理` — `CATEG=16`, 39 món)** | 🟡 **Mở `Flag 52` + đủ `8` Ủy thác `310001001..008` (GĐ 3A)** | **Giả kim đạt Lv 5** → `Flag 52` (`First_Unlock_Cooking`) mở tab `料理` ở cả Điều chế & Tăng trưởng. | Nấu thức ăn phẩm chất cao tăng chỉ số vĩnh viễn (`FDM` 80 bậc); nguồn nguyên liệu qua `【食材報酬】` `310xxx`. | Đã verify live tab `依頼` hiện `【食材報酬】 赤ぷに玉研究/うに投げのために/獣の肉の焼き加減` (`p3a_05_quest_comm.png`) & SmokeTest `11E`. |
| **Cường hóa Trang bị (`強化メニュー` — 4 nhánh)** | ✅ **Đã xong (Chuẩn OG)** | `装備強化`, `特性変更`, `品質上限突破`: **Giả kim Lv 7** (`Flag 53, 54`). `材料強化` (`/respire/*`): **Giả kim Lv 10** (`Flag 37`). | Nâng cấp trang bị `Lv 1..99`, `QTEXP`/`LVCAP` `20..80`, nâng phẩm nguyên liệu/dụng cụ Tiên (`QUA`), ép Trait (`2x` Muỗng), đột phá phẩm `100 -> 120` bằng `リミットフラッド (86)`. | Đủ 100% logic & SmokeTest + MuMu. |
| **Tăng trưởng Nhân vật (`キャラ育成` — `home/grow/*`, 4 tab)** | ✅ **Đã xong (10 API)** | Nhân vật **Lv >= 2** (`Flag 51`); tab Food thêm **Giả kim Lv 5** (`Flag 52`). | EXP Potion, Food, Limit Break (`GROW` 7 bậc dùng Đá `6..10`), Blaze Arts (`56010001..003`). | Hoạt động đầy đủ 10/10 API. |
| **Hoàn nguyên / Phân giải Vật phẩm (`還元 / Restore` — `home/inventory/Restore`)** | ✅ **Đã xong (GĐ 1)** | `eTutorial.First_Unlock_Restore = 41`. | Hoàn nguyên trang bị/vật phẩm thừa lấy lại Ether (`RST.MN * RestoreEtherMultiplier`) & nguyên liệu theo [RestoreRule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/RestoreRule.csv) thay vì vứt (`Dispose`) mất trắng. | Đã map `home/inventory/Restore` & alias `explore/field/inventory/Restore`, bỏ qua `EC!=0 || HLD!=0` (SmokeTest `9E`). |

### Nhóm 6 — Hoạt động Thường nhật & Chơi mạng

| Tính năng | Trạng thái | Điều kiện mở khóa `[Xác minh OG]` | Công dụng & Tác động tới game | Ghi chú hiện trạng & Rủi ro |
|---|---|---|---|---|
| **Nhiệm vụ Hàng ngày (`デイリー` — 42 bài) & Thành tựu (`ノーマル / Degree` — 1,647 mốc)** | ✅ **Daily `100%`, Degree `810` rules (GĐ 3A–3E)** | Daily mở sau `100001001` (reset 00:00 JST); Degree mở ngay và là chìa khóa mở toàn bộ `52` chương (`2002..2052` + `1001` guard ở `Ch.31`). | Thưởng đăng nhập & cày mỗi ngày qua Hộp Quà; danh hiệu & khóa mở chương mới. | `DegreeMissionRules.csv`: **`810` dòng (`0` missing UNLOCK Degree, `0` chara mismatch)**; verify live `MissionTitle count=210` trên clone Ch.38. |
| **Thám hiểm Tự động (`トレジャーハント` — `com/hunt/*`)** | ✅ **Đã xong (9 tuyến thường trực)** | Sau `100001001` (`Flag 56`, `3` slot `FID=1..3`). | Cử nhân vật đi tự động tìm nguyên liệu/Ether/EXP; hỗ trợ `即帰還チケット (55)` & Cole. | Còn `10` tuyến Suối Nước Nóng (`1001..1010`) đang `Enabled=false` để mở trong Event ở **GĐ 4**. |
| **Nhờ Tiên Thu thập (`妖精さんのお手伝い` — `com/fairy/{Area,Item,Pick}`)** | 🔒 **Ẩn UI chuẩn JP v3.15.3 (`8B`) / API sẵn** | `Fairy_Ticket_Btn` & `m_sUseTicketButton` bị tắt sẵn trong APK JP `v3.15.3`. | Tiêu vé Tiên (`DF=3`) để nhận ngay `ItemsPerTicket` lượt rương thu thập theo [FairyPickConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/FairyPickConfig.csv) & `GatherDropPool.csv`. | Đã chốt `8B` (thuần JP): giữ ẩn UI (không patch Frida), tắt `ShopDF=901` (`Enabled=0`), chuyển thưởng Ngày 3 LoginBonus sang `10510001 妖精の粉×2`. API `com/fairy/*` vẫn giữ nguyên (SmokeTest `9D`). |
| **Chơi mạng Co-op (`マルチプレイ` — `explore/room/*`, `ExqRoom`, `Photon`)** | 🟠 **Stub cục bộ (Tách sang Project AO)** | World Map sau `Flag 46` → `Flag 39` (`First_Unlock_MultiPlay`). | Lập phòng 4 người cùng đi Field/Dungeon/Boss. | Theo chốt mới: **không triển khai server Photon vào bản Offline này**, giữ `AllowSoloOnlineBoss=true` và tổng hợp tài liệu giao thức ở **GĐ 5**. |

### Nhóm 7 — Sự kiện, Đua top & Truyền thông In-game

| Tính năng | Trạng thái | Điều kiện mở khóa `[Xác minh OG]` | Công dụng & Tác động tới game | Ghi chú hiện trạng & Rủi ro |
|---|---|---|---|---|
| **Chiến dịch Sự kiện (`イベント` — `CATEG=6/7/8`, `456` ADV `EV_*`)** | ❌ **Chưa triển khai** | Lịch Event + một số quest có `UNLOCK DF=1001` / Bond Degree / Ch.5 vé `24, 25`. | Nguồn nội dung khổng lồ: cốt truyện mùa, nhân vật sự kiện (`3012/3013`), trang bị giới hạn, điểm đổi thưởng Shop. | Cần `EventSchedule.csv` + Event Shop + Ticket Runner ở **GĐ 4**. |
| **Đột kích Giáng Lâm (`降臨バトル` — `adventbattle.json`) & Xếp hạng (`ランキング` — `home/ranking/*`)** | ❌ **Chưa triển khai** | Chu kỳ mở mùa `eRankingState.Opening` (`GetCycle > 0`), vé `DF=59`, 3 tầng quest `810xxx` (Intro / Daily 1x / Ticket). | Đánh Boss chấm điểm theo `adventbattle.json` (`eKind 1..7`) lấy `降臨メダル (9000)` đổi đồ hiếm; xem bảng điểm Mini Ranking ở Học viện (`MMRI`). | **6 API `home/ranking/*` chưa map (Catch-All)** — triển khai ở **GĐ 4** theo hướng **Solo Score Attack / Bảng điểm cục bộ**. |
| **Quà Đăng nhập Hàng ngày (`ログインボーナス` — `HomeEnter.LOGIN_BONUS`)** | ✅ **Đã xong (GĐ 1)** | Bật tự động sau Tutorial (`Flag 44` / `100001001`) khi vào Học viện lần đầu trong ngày JST. | Tặng Cole, Ether, Bột Tiên (`10510001×2` Ngày 3 theo `8B`), Muỗng Tiên, Vé Hồi sinh, Vé Về Ngay, Vé Gacha theo chu kỳ 7 ngày lặp lại trong [LoginBonus.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/LoginBonus.csv) (giao 1:1 vào Hộp Quà, `CHR=null`). | Trả rỗng trong Tutorial và lần thứ 2 cùng ngày JST (SmokeTest `9C-1`/`9C-2`/`9H`). |
| **Banner (`HomeEnter.BNRS`, `com/banner/Info`) & Tin tức (`お知らせ`)** | 🟠 **Trả `[]`** | Tự bật sau Tutorial; mở lại bằng nút `i`. | Hiển thị chiến dịch đang chạy & link nhanh tới Gacha/Event/Shop. | Bổ sung từng bước từ **GĐ 1 & GĐ 4**. |

### Nhóm 8 — Tài nguyên & Quản lý Kho đồ

| Tính năng | Trạng thái | Điều kiện mở khóa `[Xác minh OG]` | Công dụng & Tác động tới game | Ghi chú hiện trạng & Rủi ro |
|---|---|---|---|---|
| **Ba-lô (`リュック` `100..500` ô) & Hold/Drop/Dispose** | ✅ **Đã xong** | Mở ngay từ đầu (`+50` ô / `10` Cole). | Đựng đồ đi dã ngoại, khóa item (`HLD=1`), bán lấy Ether. | Đã đồng bộ `NEW=0` chuẩn OG. |
| **Kho Học viện (`コンテナ` `500..3,000` ô, `Bring/Reposit/Enlarge`)** | ✅ **Đã mở tự nhiên cuối Ch.5 (GĐ 2)** | **Xong Ch.5 `100005005`** (`Flag 57`, `ContainerAutoMoveMinChapter=5`). | Tích trữ số lượng lớn nguyên liệu & phôi Trait (`+100` ô / `100` Cole). | Đã verify live trên MuMu (`p2_04_container.png` + `p2b_05_container_open.png`, hiển thị `リュック 100/100` ↔ `コンテナ 4/500`). |
| **Hộp Quà (`ギフト` — `home/present/*`)** | ✅ **Đã xong** | Mở sau Ch.1 (`Flag 30`). | Nhận thưởng Daily, quà mở đầu, Login Bonus, Ranking mà không sợ tràn túi. | Đã xử lý `CHR=null` chống NRE. |
| **Tiền tệ & Vé (`wealth.json` — 127 loại)** | ✅ **Đủ luồng Kinh tế GĐ 1** | Quản lý qua `WealthListData` & `AoWealthType`. | Lưu giữ và tiêu/cấp đầy đủ `1, 2, 3, 4, 6..10, 11, 12..18, 19..21, 31..37, 40..43, 47..48, 50..51, 55..63, 67..70, 72, 74, 86, 9000, 9999`. | Đã nối nguồn mua/tặng/tiêu cho Kẹo Limit Break, Vé Gacha `19/20/21/34`, Vé Tiên `3`, Muỗng `4`, Vé Hồi sinh `11`, Vé Về Ngay `55`, Limit Flood `86` ở GĐ 1; vé Event/Giáng Lâm (`24/25/59/9000`) mở tiếp ở GĐ 2 & GĐ 4. |
| **Dụng cụ Tiên (`CATEG=15`) & Bột Tiên (`10510001`)** | ✅ **Đã xong** | Nhận/mua/điều chế; tiêu độ bền `QUA`. | Tăng phẩm nguyên liệu thu thập & câu cá. | Đã cấu hình trong `GatherToolRule.csv`. |

### Nhóm 9 — Kinh tế, Xã hội & Hệ thống

| Tính năng | Trạng thái | Điều kiện mở khóa `[Xác minh OG]` | Công dụng & Tác động tới game | Ghi chú hiện trạng & Rủi ro |
|---|---|---|---|---|
| **Cửa hàng (`ショップ` — `shop.json`: 12 danh mục)** | ✅ **Đã xong (GĐ 1)** | Mở sau Tutorial (`First_Shop 32`). | `12` tab chuẩn OG (`ShopCategory.csv`), gói hàng (`ShopCatalog.csv`): trang bị/item/nguyên liệu (`1–3`, gồm **`204 妖精の粉 10510001`** ở tab `2 アイテム`), Pack combo (`4`), đủ `38` Kẹo Limit Break (`5`), Ether giới hạn (`7`), Vé & Limit Flood (`9`, đã ẩn **`901 妖精チケット`** `Enabled=0` theo `8B`). | Đã sửa kiểm tra số dư (`ERR=1 + POP`), hỗ trợ thưởng `Item`/`Wealth`/`Pack` và giới hạn mua `None`/`Once`/`Daily`/`Monthly` bền vững DB (SmokeTest `9A-1`/`9A-2`/`9H`). |
| **Quay thưởng (`ガチャ` — `home/shop/gacha/*`)** | ✅ **Đã xong & nâng cấp HD (GĐ 1)** | Từ Tutorial (`Main07_Gacha000/001`). | `5` banner (`GachaBanner.csv`: Tutorial `10000` + `20001..20004`), `179` mục pool (`GachaPool.csv`) phủ đủ **41/41 nhân vật Playable** + `29/29` trang bị ★3–★5 đều có công thức `RSP!=[]` thật; hỗ trợ trừ Cole & vé `19/20/21/34`, đảm bảo 10連, trùng đổi Kẹo `chara.EXC` (`LotResult.WTH = candyCnt`), và `Disassemble`. | Icon HD `512×512`/`256×256` (`1,960` bundle `Icon/Item*` từ EN OBB); rã đồ giữ đúng `QTY`/`QTEXP`/`TRT#0` + `NC` chuẩn + trả `ALC`; `UnlockGachaEquipRecipeOnKeep=1` mở công thức ngay cả khi Keep lẫn Disassemble (`4A`/`5A`, SmokeTest `9H`). |
| **Nạp tiền thật (`IAP / com/product/*`)** | ❌ **Không cần cho Offline** | Dấu `+` cạnh Cole. | Thanh toán Google Play mua Cole trả phí. | Trên Private Server giữ vô hiệu hóa hoặc trả thông báo sạch; tặng Cole miễn phí qua gameplay. |
| **Hồ sơ (`プロフィール` — `com/profile/*`)** | ✅ **Đã xong (GĐ 1, khóa `DF=1001` ở Ch.31)** | Menu phụ (`OtherMenuManager`). | Xem chỉ số/danh hiệu; sửa slogan (`com/profile/Comment`) & danh hiệu (`com/profile/Title`), đồng bộ `HomeEnter.TTL` và khóa `DF=1001` khi chương `< HardModeUnlockChapter=31` (Kết Season 1 thật sự). | Đã kiểm chứng qua SmokeTest `9G` & `11E`. |
| **Bạn bè (`com/friend/*`), Chat (`com/chat/*`) & Chuyển tài khoản (`takeover/*`)** | ❌ **Stub rỗng / Tách sang Project AO** | Bạn bè sau `Flag 46`; Chat trong Multi. | Tương tác cộng đồng & chuyển thiết bị. | Chuyển sang tài liệu tham khảo cho **Project AO** ở **GĐ 5** (cân nhắc làm `takeover` chỉ nếu mở nhiều máy sau này). |

---

## 3. Phân tách Minh bạch `[Xác minh OG]` vs `[Thiếu Data OG / Server-Only]` (`AGENTS.md §4.9`)

### A. Điều kiện Mở khóa Đặc thù Đã Xác minh Chắc chắn từ 5+1 Nguồn
1. **Thế giới Gương / Hard Mode (`鏡界`):**
   - **`[Xác minh OG]`:** Trong cả bản JP `v3.15.3` lẫn EN `1.0.0.6`, hàm `Game_UI_GateMap__CheckDegreeOFHardMode` gọi `MasterHardModeInfo.IsOpendHardMode(Profile.TTLS)` đối chiếu với bảng `master/hardModeInfo.json`. Đáng chú ý: `hardModeInfo.json` bản cuối chỉ chứa `[{"iDF": 1001}]` (`オルビュースの冒険` — *vào Albus lần đầu*, khác với nội dung endgame `iLevel=60`, chuỗi `800028010..120` & `ExtraQuest` `850001xxx`, danh hiệu `8008 鏡界の挑戦者`). Ngoài ra `Academy_Manager__StartTutorial` cũng có cờ `eTutorial.First_Unlock_HardMode = 59` (hướng dẫn trên client khi mở `鏡界`).
   - **`[Thiếu Data OG / Server-Only]`:** Tiêu chuẩn phân phát `DF=1001` vào `Profile.TTLS` trên server gốc để người chơi không bị spoiler/mở `鏡界` ngay từ Chương 1. **Phương án đã chốt cho GĐ 3:** Thiết lập khóa song song cấu hình qua CSV (`QuestChapterPolicy.csv` / `HardModeConfig.csv`: `HardModeUnlockChapter` + `HardModeUnlockQuestDF`), **chỉ** đưa `DF=1001` vào `Profile.TTLS` và bật `Flag 59` khi người chơi đạt mốc đó *(mặc định khóa hết Season 1; có thể đổi tự do qua CSV sang `Ch.31` Kết Mùa 1 thật sự hoặc `Ch.21` nếu muốn thử sớm)*.
4. **Phân đoạn Cốt truyện Chính tuyến 52 Chương (`[Xác minh OG]` từ `quest.json` & `adv/MQ_21..33`):**
   - **Ch.1 – 21:** Chặng thu thập 4 thuật Giả kim cơ bản tại 4 vùng đầu (`Albus Ch.1–6` → `Ribrum Ch.7–10` → `Arteria Ch.12–15` → `Elreum Ch.17–21` `人魚との恋`).
   - **Ch.22 – 31:** Cao trào & **Kết thúc thật sự của Season 1 (`31` chương)** (`Ch.22 四属性の錬金術` → `Ch.25` *Huy Thạch Trí Tuệ* → `Ch.26–29` 4 Boss Tai Ương `Lv 45–55` tại Arteria/Elreum/Ribrum/Albus → `Ch.30 叡智の頂` quyết chiến Calendula → **`Ch.31 未来に進むために` `MQ_31_040`** mừng về Học viện & after-credit).
   - **Ch.32 (`さらなるチカラを`):** Chương đệm gặp nữ kiếm sĩ Erika để chuyển tiếp sang Mùa 2.
   - **Ch.33 – 52:** **Season 2 (*アトリエオンライン2*)**, mở màn bằng **`Ch.33 いざ新天地へ！`** sang Area 6 `フラーレス` → Area 7 `カヌス` → đại kết cục `Ch.51 来たりし決戦` & `Ch.52 ブレセイルの錬金術士`.
2. **Sự kiện (`イベント` — `CATEG=6/7/8`, `1,062` quest ngoài Giáng Lâm):**
   - **`[Xác minh OG]`:** Toàn bộ 1,062 quest sự kiện có sẵn trong `quest.json` + 456 kịch bản `EV_*`. Trong đó `117` quest có trường `UNLOCK` trực tiếp trong MasterData (đa phần yêu cầu `DF=1001` tức đã qua bước đầu tại Albus, cộng thêm `Degree` thân thiết nhân vật như `3181 ロジーとの絆MAX`, hoặc đạt mốc quest trước trong chuỗi); nhóm `強化/スプーン` (`800001xxx`, `800020xxx`) ghi rõ yêu cầu **hoàn thành Chương 5** (`wealth.json` `DF=24/25`) và tiêu tốn vé thử thách (`COST.WTH`). Việc xuất hiện đúng thời điểm và đóng khi hết hạn do server điều phối qua danh sách `QuestSummary` + hạn `QuestBase.TL`.
   - **`[Thiếu Data OG / Server-Only]`:** Lịch quay vòng sự kiện theo mùa, danh sách đổi quà Event Shop chi tiết, và bộ đếm lượt vé mỗi ngày → đưa vào `EventSchedule.csv` & `EventShop.csv`.
3. **Đột kích Giáng Lâm (`降臨バトル`) & Xếp hạng (`ランキング`):**
   - **`[Xác minh OG]`:** Có **7** mùa chấm điểm chuẩn trong `master/adventbattle.json` (7 loại tiêu chí `eKind 1..7`: hạ Boss, tổng sát thương, sát thương 1 đòn >= ngưỡng, số turn <= ngưỡng, mang nhân vật bonus...) và **112** quest `810xxx` chia thành 3 tầng rõ rệt:
     - `CATEG=6` **Intro** (hội thoại mở đầu, thưởng `1` `降臨挑戦チケット` `DF=59`);
     - `CATEG=8` **Daily** (`1日1回クリア可` — 1 lần/ngày JST miễn phí);
     - `CATEG=7` **Ticket** (tiêu `1` vé `DF=59` mỗi lượt đánh lại).
     - Phần thưởng dùng để đổi `降臨メダル (DF=9000)` tại Shop tab `11 降臨バトル` và tab `12 ランキング`. Trên client, `RankingUIManager__InitTab` khóa/mở tab dựa vào `GetCycle > 0` từ server, và `HomeEnter.MMRI` cập nhật widget Mini Ranking ở Học viện.
   - **`[Thiếu Data OG / Server-Only]`:** Ngưỡng điểm → số lượng `降臨メダル (9000)` & bậc hạng (do server gốc tổng hợp từ người chơi online) → đưa toàn bộ bảng mốc điểm Solo/Offline qua CSV ở GĐ 4.

### B. Tổng hợp Các Bảng Dữ liệu Server-Only (Luôn tham số hóa CSV & Chờ chốt trước khi code)
- Tỉ lệ, banner pickup, chi phí & lượng Kẹo Limit Break khi trùng nhân vật của **Gacha**.
- Danh mục hàng hóa chi tiết cho **12 tab Shop** (Pack, Kẹo Limit Break, Vé, Đổi Event, Giáng Lâm).
- Lịch quà **Login Bonus** 7/14 ngày.
- Bảng rớt của **Fairy Pick** (`com/fairy/*`) & công thức hoàn nguyên **Restore** (`home/inventory/Restore`).
- Cấp độ quái từng bãi & pool drop chi tiết cho Area `2..7`, `Dungeon`, `Hard Mode` (vì `SpawnList` gốc không ghi Lv quái và bảng drop nằm trên server NHN).

---

## 4. Lộ trình 5 Giai đoạn Phát triển (`AOPrivateServer` Offline & Tham chiếu `Project AO`)

| Giai đoạn | Mục tiêu chính | Đầu việc trọng tâm | Nút thắt / Kiểm chứng bắt buộc |
|---|---|---|---|
| **GĐ 1 — Kinh tế, Gacha, Đăng nhập & Tiện ích** *(✅ Đã hoàn tất Tầng 1)* | Hoàn thiện 100% vòng lặp kinh tế & mở khóa toàn bộ 41 Playable Charas mà không cần mở thêm bản đồ. | • ✅ **Shop** (`BuyShopComItem` kiểm số dư, bán `WTH` Kẹo/Vé/Muỗng/Limit Flood + `Pack`, giới hạn mua `LMT`, 12 tab CSV / 65 gói).<br>• ✅ **Gacha** (`GachaBanner.csv`/`GachaPool.csv`, 5 banner / 177 mục, trừ Cole/Vé `19,20,21,34`, quay **41/41 Playable Charas** + đồ, trùng đổi Kẹo `chara.EXC`, `Disassemble`).<br>• ✅ **Login Bonus** (`LoginBonus.csv`), **Fairy Pick** (`com/fairy/*`), **Restore (`還元`)**, **Battle Revive** (trừ `DF=11`/Cole `10`) & **Profile Edit** (`Comment`/`Title` + guard `DF=1001`). | Đã qua Tầng 1 (`dotnet build` `0 Warning/Error`, `SmokeTest PASS=125, FAIL=0`, `CatchAllCount=0`, Suite `9A–9G`). Còn tùy chọn verify live Tầng 2 MuMu 12 khi cần. |
| **GĐ 2 — Tích hợp EN OBB + Làng + Hầm ngục → Chương 4 & Chương 5** *(✅ Đã hoàn tất GĐ 2)* | Khai thác tài nguyên EN OBB đúng chuẩn OG để hoàn chỉnh Làng (`TownMap`), Hầm ngục (`Dungeon`) và mở khóa tự nhiên **`コンテナ`** cuối Chương 5. | • ✅ **EN OBB Hybrid (`1A`):** `AoAssetStore` fallback chỉ đọc theo whitelist (`7,033` bundle, cold parallel index `~1.15s`, chặn cứng `Master/`/`ADV/`/`Banner/`/`UI_Field_Title/`/`townmap_map_*`); vá `"leave" → "出る"` trên đủ `8/8` `townmap_map_01..08.dat` (`CustomBundles/`, gỡ `townmap_spotdata_01` cũ).<br>• ✅ **Village (`TownMap`):** `VillageConfig.csv` (8 làng, Inn `CNT=10..60` Cole), `OnEnterVillage` (`VIL` completion), `HealAtVillage`, Village Shop.<br>• ✅ **Dungeon (`PartsProcedural` + `FieldDungeon`):** `DungeonFloorRule.csv`, khóa tầng/bậc `DTY` OG (`200004002`/`200005012`/`200029001`/`200031001`), WayPoint `0` Ether lưu bền SQLite, `QuestArea POS=4001`, boss tầng/nhiệm vụ (`POS = 2999`), `SpawnList_10_101/201_Dun.txt`.<br>• ✅ **Ch.4 & Ch.5:** Main + Side + Degree `2005/1`, `2006/1`, `12/1..5` + Exams `400004001/400005001` (`1 lần/ngày JST` Clear/Giveup) + Ticket Quests `900000013..042` (`ShopDF=909/910` + quà khởi động `DF=24×3`/`DF=25×2` khi xong `100005005` + `Flag 57`). | **Tầng 1:** `verify_bundle.py PASS` (`5,601`), `dotnet build 0W/0E`, `SmokeTest PASS=145, FAIL=0` (`CatchAll=0`, gồm Suite `10H` + `10I`: small-POS quest spawns `200005005/009` & `500005003`, fix lặp popup `受注`, OG `EnemyDropPool.csv` `98` dòng, và Floor Boss `POS = 2999`). **Tầng 2 MuMu 12:** HTTP `200`/`404` chuẩn whitelist/blacklist, Present Box `DF=24/25` icon OG, `コンテナ Flag 57` mở (`100/100 ↔ 4/500`), `QuestMainListView` hiện đủ Ch.6 (`6章の鍵` + `新人ウーズ狩人Lv2` + `ペパーミント CLEAR`), `AUDIT rc=0` (`0` lỗi Unity/5xx/Catch-All). |
| **GĐ 3 — Mở rộng Thế giới Toàn phần (`Ch.6–52`) + `鏡界` + Thời tiết** *(✅ Đã hoàn tất `3A–3E`)* | Phủ trọn bộ bản đồ thường (`Area 1, 2, 3, 5, 6, 7, 10, 99`) và Thế giới Gương (`Area 101/102/106/107` + `8020001`) đúng thứ tự cốt truyện & điều kiện mở khóa. | • ✅ **`3A–3E` Hoàn tất (`2026-12-21`):**<br>  - `3A`: Lõi GĐ 3 (`AreaUnlockRule.csv` Default-Deny, `SpotWeatherRule.csv` `4A`, multi-stage `SpawnList`, `cols[9]`, `AcademyPoints`/`SpecificEnemyKillCount`, `HardModeUnlockChapter=31`, `24` Boss `OnlyOnline=0`, `+55` JP `SpawnList`) + **Area 2** (`リブルム`, Ch.6–11, `Angelica`, Cooking `310xxx`, Exam `3`, Village `2`, Dungeon `20001`/`20101..20103`).<br>  - `3B–3D`: **Ch.12–52**, Areas **`3/5/6/7`**, Villages **`3..8`**, `Valerian (DF=7)`, `8/8` Exams, **`+83`** Commissions, **`+653`** Degrees (`810` tổng, `0` thiếu UNLOCK), **`29/32`** Dungeons enabled, **`364`** dòng `GatherDropPool.csv` (`119/119` nguyên liệu quest), **`+2,547`** JP ADV voice (`0` silent fallback).<br>  - `3E`: **`鏡界` (`101/102/106/107`)** khóa đến `Ch.31` (`DF=1001`), chuỗi `Event=28` (`800028001..120`, rematch `800028988..998`), `ExtraQuest` (`850001xxx` + `/explore/dungeon/quest2/Extra/Finish`), **`10`** UnityPy Mirror clones (`5A-A`, `lowercase` externals).<br>  - **Live Fix:** Vá lỗi mất bare `\r` trong `17/73` `SpawnList` (`build_tutorial_bundles.py` + `Field.cs`/`DungeonAndVillage.cs`; audit `checked=57, total_cr=1261, bad_lines=0`). | **Tầng 1:** `verify_bundle PASS (8,213)`, `dotnet build 0W/0E`, `SmokeTest PASS=155, FAIL=0 (29.20s)`, `CatchAll=0`. **Tầng 2 MuMu 12 (clone DB):** `39章 巫女チコリ`, `公認試験1..4`, `特殊`, `注目イベント！` (0 NRE), **Area `3` (`03_Field_Title` + `Lv20 黄ぷに`)**, **Area `6` (`茶屋きみどり前`)**, `HARD` (`EXクエスト`), **Mirror `101` (`Lv62 鏡ぷに`)**, **cloned Mirror `106` (`maparea_106_003` + `Lv70 鏡のレッドキャップ`)**, `AUDIT rc=0`. *(Còn 1 texture thiếu toàn `version.dat`: `adv_item_texture_0043`; 1 NRE nhỏ `Game_Chara_BA_Base+<AnimLoad>` ở party clone khi vào trận `Mirror 101`.)* |
| **GĐ 4 — Sự kiện, Đột kích Giáng Lâm (`降臨バトル`) & Xếp hạng (`Ranking` Offline)** | Biến 1,174 quest sự kiện, nhân vật Event & chế độ chấm điểm thành nội dung chơi lại bền vững cho bản Offline. | • **Event Manager (CSV):** Bật/tắt các chiến dịch lớn (`EventSchedule.csv`), `Banner`, Event Shop (`CATEG=6/7/8`, `456` ADV `EV_*`), chiêu mộ `Radiata (3012)` & `Lycoris (3013)`, mở `10` tuyến Treasure Suối Nước Nóng (`1001..1010`), kiểm soát đúng `UNLOCK DF=1001`/Bond/Ticket.<br>• **Advent Battle & Ranking (Offline Solo Score Attack):** Chấm điểm đủ `7` mùa `adventbattle.json`, mở khóa đủ 3 tầng `810xxx` (Intro / Daily 1x / Ticket `DF=59`), phát `降臨メダル (9000)` đổi tại Shop `11/12`, nạp `home/ranking/*` & widget `HomeEnter.MMRI`. | Đóng gói sạch không cần kết nối Photon hay bảng xếp hạng global online. |
| **GĐ 5 — Thu thập Tư liệu Online cho `Project AO` *(Chỉ Tài liệu, Không code vào Offline)*** | Phục vụ định hướng tách riêng bản Online ở repo `Project AO` (giữ `AOPrivateServer` gọn sạch 100% Offline). | • Trích xuất `exportAOJP.c` + `dump.cs` thành `docs/online_protocol_reference.md`:<br>  - Toàn bộ MessagePack schema 0-based của `ExqRoom` (`explore/room/*`), `PhotonManager` RPC/Room properties (`MultiPlay_*Data`), `battle/Join`, `field/Join`.<br>  - Hệ thống `com/friend/*` (8 API), `com/chat/*` (`Lobby/Message/CheckWord`, `chat.json`), `roomPlan.json`/`roomMemberNum.json`.<br>  - Luồng chuyển thiết bị `com/profile/takeover/*` & `title/user/{Coop,mapping/*}`. | Không làm phức tạp server Offline hiện tại; sẵn sàng cho đội `Project AO` triển khai máy chủ Photon/Multi riêng khi cần. |

---

## 5. Quyết định Đã Chốt & Trạng thái Hiện tại
1. **GĐ 1 — ✅ Đã hoàn tất Tầng 1 (`2026-12-19`):** Toàn bộ mã nguồn C#, CSV (`37` bảng load bởi `GameConfigStore`), `Endpoints` (`9` file, `236/283` API), và kiểm thử Tầng 1 (`dotnet build 0 Warning/Error`, `SmokeTest PASS=125, FAIL=0`, `CatchAllCount=0`) đã xanh 100%. Chưa commit/push Git; chờ người dùng yêu cầu test Tầng 2 MuMu 12, commit/push, hoặc bắt đầu **GĐ 2**.
2. **Ngưỡng mở khóa `鏡界` Hard Mode (GĐ 3E & guard chống mở sớm GĐ 1–3):** Đã nâng mặc định lên **`HardModeUnlockChapter = 31`** (Kết Season 1 thật sự theo chốt `5M-A`) trong `QuestChapterPolicy.csv` trước khi cấp `DF=1001` vào `Profile.TTLS` (tham số hóa hoàn toàn để đổi linh hoạt qua CSV).
3. **Quản lý Git tài liệu hiện tại:** Toàn bộ thay đổi **GĐ 3 (`3A–3E`)** đang ở working tree local trên nhánh `Develop` (sau commit `a34b026`, chưa commit/push). Bước tiếp theo có thể chuyển sang **GĐ 4 (Event Scheduler, `降臨バトル` & `Ranking` Offline)** hoặc commit/push khi người dùng yêu cầu.
