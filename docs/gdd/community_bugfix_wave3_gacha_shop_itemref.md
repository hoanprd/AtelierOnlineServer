# GDD — Community Bugfix Wave 3 (Gacha Dup Candy ×10, Fairy Tools in Shop Tab 2 & ItemReference / Shop Auto-Fill)

- **Status:** `Approved` *(user đã chốt trọn gói **`1A + 2A + 3A`**, gộp chung vào đợt tích lũy **`v1.0.2`**; chưa commit/push/publish `v1.0.2` cho tới khi user yêu cầu)*
- **Version:** `v1.1`
- **Scale:** `M`
- **Owner:** `prd-online-gd` (Game Designer & OG Systems Analyst)
- **Date:** `2026-12-30`
- **Impacted Roles (Recommended):**
  - `prd-online-dev-server` *(Server C#: `GlobalConfig.csv`, `ShopCatalog.csv`, `EnumReference.csv`, `config/README.md`, `GameConfigEnums.cs`, `GameConfigModels.cs`, `GameConfigStore.cs`, `LocalizationStore.cs`, `PlayerStateModels.cs`, `IMasterDataRepository.cs`, `MasterDataRepository.cs`, `AlchemyAndShopService.cs`, `scripts/generate_item_reference.py` → `config/table/ItemReference.csv`, `SmokeTest` Suites `02/03/09/17/18/20`)*
  - `prd-online-dev-client` *(Localization & Table Build: `localization/Localization.csv`, `scripts/build_localization.py` — thêm `--only-table`, đưa `MST_item_*_DESC` + `MST_wealth_*_DESC` vào `loc_table.bin`, Invariant 11 guards, compile `--compile --only-table` giữ `0` thay đổi ở `bundles/en/` và `banners/en/`)*
  - `prd-online-tester` *(Tier-1 Build/SmokeTest/verify_bundle/build_localization --verify/test_hybrid_updater + Tier-2 Live MuMu E2E + Dry-run `build_patch.py` vào `%TEMP%` + SHA-256 4 file bảo vệ)*
  - `prd-online-qa` *(Thẩm định chéo `GDD ↔ Diff ↔ Bằng chứng Tester`)*
  - *Roles ngủ (`0` token):* `prd-online-artist`, `prd-online-tech-artist`.

---

## 1. Problem / Feature Summary & Scope

### 1.1. Tóm tắt 2 Phản hồi Cộng đồng & Giải pháp Đã Chốt (`1A + 2A + 3A`)
Đợt vá **Community Bugfix Wave 3** (gộp tích lũy vào `v1.0.2`) xử lý 2 phản hồi trực tiếp từ cộng đồng người chơi và nâng cấp trải nghiệm tự chỉnh cấu hình CSV:

1. **Mục 1 — Gacha quay trùng nhân vật (Duplicate Chara) chỉ nhận `×1` Kẹo Giới Hạn (`1A`):**
   - Trong `master/chara.json` (`GROW`), các nhân vật Gacha/Khách/Giảng viên (`33` nhân vật, khởi điểm `GRD=3..5` trong `GachaPool.csv`) và `7` nhân vật cốt truyện đều cần **`10` viên Kẹo Giới Hạn (`chara.EXC`) cho mỗi mốc Limit Break** (tổng `40–60` viên để đạt `GRD=8 / LvCap=80`).
   - Cấu hình hiện tại đặt `GachaDuplicateCandyCount = 1` trong [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv#L114) (và mặc định `= 1` trong [GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Config/GameConfigModels.cs#L130)), khiến người chơi cần quay trùng `40–60` lần cùng một nhân vật mới đột phá tối đa — mâu thuẫn với thiết kế màn kết quả Gacha gốc (`Dir_Gacha.unity` dùng mẫu text `"×10"`).
   - **Quyết định chốt (`1A`):** Nâng `Economy,GachaDuplicateCandyCount` trong `GlobalConfig.csv` và mặc định `GlobalConfigValues.GachaDuplicateCandyCount` từ `1` → **`10`** (`×10` Kẹo Giới Hạn `chara.EXC` cho mỗi lần quay trùng nhân vật = đúng `1` mốc Limit Break).
2. **Mục 2a — Thiếu Dụng cụ thu thập Tiên (`妖精のつりざお`, `妖精の軍手`) trong Cửa hàng (`2A`):**
   - Trong toàn bộ `1,568` vật phẩm của `master/item.json`, chỉ có đúng **`4` vật phẩm `CATEG=15` (`探索` — Dụng cụ thám hiểm/thu thập)** và **cả `4` đều có `RSP = []` (không thể chế tạo)**: `10440002` (`妖精のピッケル`), `10460002` (`妖精のつりざお`), `10470001` (`妖精の軍手`), `10510001` (`妖精の粉`).
   - Server (`GatherToolRule.csv`, `FieldService.cs`, `PlayerStateStore.cs`) đã hỗ trợ `100%` độ bền & hiệu ứng của cả `4` món, nhưng [ShopCatalog.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/ShopCatalog.csv) mới bán `10510001` (`204`, Tab 2) và `10440002` (`402`, Tab 4) — hoàn toàn thiếu **Cần câu (`10460002`)** và **Găng tay (`10470001`)** (gây khó hoặc kẹt các nhiệm vụ yêu cầu dùng `妖精の軍手` như `800046010/011`, `800053010/023`).
   - **Quyết định chốt (`2A`):** Gom đầy đủ **`4/4` Dụng cụ Tiên** vào cùng **Tab `2 アイテム`** trong `ShopCatalog.csv`: giữ `204` (`10510001`), di chuyển `402` (`10440002`) từ `CategNo=4` → `CategNo=2` (**giữ nguyên `ShopDF=402`** để tương thích ngược tuyệt đối với `Suite02`, `Localization.csv` và lịch sử save cũ), và thêm mới **`205`** (`10460002 妖精のつりざお`) & **`206`** (`10470001 妖精の軍手`) ở `CategNo=2` (`200 Cole`, `QTY=50`, `QtExp=13090`, `Limit=None`).
3. **Mục 2b — File tra cứu `ItemReference.csv` & Auto-Fill cột trống cho `ShopCatalog.csv` (`3A`):**
   - Người chơi muốn tự thêm vật phẩm vào `ShopCatalog.csv` hiện thiếu bảng tra cứu `ItemDF` (`1,568`) & `WealthDF` (`127`), đồng thời bị 2 lỗi UX trong server: (a) để trống `Name`/`Desc` thì Shop hiển thị trắng trơn do `ToShopItemData` chưa fallback MasterData + `LocalizationStore`; (b) để trống `QtExp` bị ép cứng `13090` (`QTY=50`) bất kể `Qty` người dùng nhập (`LoadShopCatalog` dòng `813`).
   - **Quyết định chốt (`3A`):** Tạo script portable [generate_item_reference.py](file:///e:/PostGitHub/AOPrivateServer/scripts/generate_item_reference.py) sinh [ItemReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/ItemReference.csv) (`1,695` dòng); nâng cấp `LoadShopCatalog` + `ToShopItemData` + `MasterDataRepository` + `LocalizationStore` tự điền `Icon/Name/Kana/Desc/QtExp/RewardKind` khi ô trống ở cả mode `CSV` lẫn `BIN`; loại trừ `*Reference.csv` trên `FileSystemWatcher`; bổ sung alias enum `BuffItem=14` / `ExploreTool=15` & dọn `EnumReference.csv`; và bổ sung cờ `--only-table` + đóng gói `MST_item_*_DESC` / `MST_wealth_*_DESC` vào `loc_table.bin` trong [build_localization.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_localization.py).

### 1.2. Phạm vi & Nhánh Lân cận (In-Scope / Out-of-Scope)
- **In-Scope:**
  - Server `.NET 9`, CSV config (`GlobalConfig.csv`, `ShopCatalog.csv`, `ItemReference.csv`, `EnumReference.csv`, `config/README.md`), `scripts/generate_item_reference.py`, `localization/Localization.csv`, `localization/compiled/loc_table.bin`, `scripts/build_localization.py`, và `SmokeTest`.
  - Nhánh lân cận dùng chung: cả **Academy Shop** (`/home/shop/com/*`) và **Village Shop** (`/explore/village/shop/com/*`) đều dùng chung `ShopCatalog.csv` & `ToShopItemData`; cả **Single Gacha (`Lot`)**, **10-Pull (`Lot10`)**, và **Point/Ticket Gacha (`lot/P`)** đều đi qua `ExecuteGachaLot`; cả chế độ **JP** và **EN** (`CSV` & `BIN`).
- **Out-of-Scope:**
  - **KHÔNG** sửa hay rebuild APK (`AO_JP_v3.15.3_Offline.apk`, `AO_EN_v3.15.3_Offline.apk`), **KHÔNG** sửa AssetBundles (`CustomBundles/`), **KHÔNG** tạo thay đổi trong `localization/compiled/bundles/en/` hay `localization/compiled/banners/en/`.
  - **KHÔNG** ghi sản phẩm phát hành vào `dist/patches/` (chỉ dry-run kiểm tra `build_patch.py` vào `%TEMP%` rồi dọn sạch).
  - **KHÔNG** `git commit` / `git push` cho tới khi user yêu cầu.

---

## 2. Verified Client-Server Flow & Exact Routes / 0-Based MessagePack Schemas

### 2.1. Exact HTTP Routes (Giữ nguyên — Đã khớp 100% `APIBase__GetActionName`)
| Chức năng | HTTP Route OG | Handler |
|---|---|---|
| Quay Gacha (Đơn / 10 / Point) | `POST /aoserver/nat/api/home/shop/gacha/{Info,Show,Lot,Lot10,lot/P,Disassemble}` | [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/AlchemyAndShopEndpoints.cs) |
| Cửa hàng Học viện (Academy Shop) | `POST /aoserver/nat/api/home/shop/com/{Info,Show,Summary,Buy}` | [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/AlchemyAndShopEndpoints.cs#L115-L118) |
| Cửa hàng Làng (Village Shop) | `POST /aoserver/nat/api/explore/village/shop/com/{Info,Show,Summary,Buy}` | [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/AlchemyAndShopEndpoints.cs#L111-L114) |
| Thu thập dùng Dụng cụ Tiên | `POST /aoserver/nat/api/explore/field/spot/Pick`, `POST /aoserver/nat/api/explore/dungeon/spot/Pick` | [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/FieldAndDungeonEndpoints.cs) |

### 2.2. MessagePack 0-Based Schemas (Không đổi DTO — Khớp 1:1 `dump.cs` / `exportAOJP.c`)
- **`GachaLotResultData` (`ShopGachaLot.LotResult`, `dump.cs:7692`):**
  `[0] NO (int)`, `[1] DF (int)`, `[2] NEW (int)`, `[3] GRD (int)`, **`[4] WTH (int)`**, `[5] ID (long)`, `[6] QTY (int)`, `[7] TRT (int)`, `[8] LV (int)`, `[9] MAT (List<GachaMaterialInfoData>)`.
  - Khi quay trùng nhân vật: `ID = 0`, `NEW = 0`, **`WTH = 10`** (giá trị `GachaDuplicateCandyCount`), đồng thời `Response.WTH` (`ResponseDataCommon`) mang toàn bộ ví `WealthListData` đã cộng dồn `+10` (hoặc `+20` nếu trùng 2 lần trong cùng 10-pull) vào `chara.EXC`.
- **`ShopComItemInfoData` (`[0..14]`):**
  `[0] DF`, `[1] CATEG`, `[2] ICON`, `[3] IMG`, `[4] NAME`, `[5] KANA`, `[6] DESC`, `[7] BNR`, `[8] BNR_L`, `[9] MRK`, `[10] PRD`, `[11] LMT`, `[12] PRC`, `[13] SELL`, `[14] ...` (không đổi cấu trúc, chỉ làm giàu nguồn giá trị khi cột CSV bỏ trống).
- **`InventoryInfoData` cho Dụng cụ Tiên (`CATEG = 15`):**
  Khi mua `205` (`10460002`), `206` (`10470001`), `402` (`10440002`) ở `QTY = 50`: server cấp `CATEG = 15`, `QTY = 50`, `QTEXP = 13090`, `QUA = 3` (tính từ `GatherToolRule.csv` `ToolDurability` ứng với `skill.json 313502`), `PLC = 2 (Rucksack)`.

### 2.3. Client Flow Đã Xác Minh (`exportAOJP.c` & `Dir_Gacha.unity`)
1. **Hiển thị Kẹo Giới Hạn trùng nhân vật trên màn hình Gacha:**
   - `ShopGachaLot_LotResult__IsChara` (`exportAOJP.c:3583852`): `ID == 0`.
   - `ShopGachaLot_LotResult__IsLimitbreak` (`exportAOJP.c:3583860`): `ID == 0 && WTH != 0`.
   - **Quay 10 (`GachaDirMultiItem__Init`, `L3483758–3483884`):** Khi `WTH > 0` → kích hoạt `goLimitbreakRoot`, tải `UIDefine__GetFaceIconPath(DF, 1)` và set `candyNumLab.text = "×" + WTH` (`DAT_01eadf68 = "×"`, `stringliteral.json 0x25C6B30`).
   - **Quay 1 (`GachaDirSingle__InitChara`, `L3485928–3486108`):** Khi `WTH > 0` → kích hoạt `goLimitbreakItemRoot`, ẩn model 3D, tải `GetFaceIconPath(DF, 1)` và set `sLimitbreakNum.text = "×" + WTH`.
   - `GachaDirManager__Decompose` chỉ gom các mục có `ID > 0` (trang bị), hoàn toàn không chạm thẻ nhân vật/kẹo (`ID == 0`).
   - **Edge cases 10-pull trong [AlchemyAndShopService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/AlchemyAndShopService.cs#L898-L960):**
     - *New rồi Dup trong cùng 10-pull:* Slot `i` gọi `RecruitPlayableCharaLocked` thêm nhân vật vào `s.Party.MMB` (`NEW=1, WTH=0, partyChanged=true`); slot `j > i` phát hiện đã sở hữu → cộng `candyCnt` (`10`) vào `s.Wealth[excWealthDf]` và trả `NEW=0, WTH=10`.
     - *Dup 2+ lần cùng nhân vật đã sở hữu trong cùng 10-pull:* Mỗi slot dup cộng `+10` (`+20` tổng) vào `s.Wealth[excWealthDf]` và mỗi thẻ `LotResult` mang `WTH=10` hiển thị `"×10"` riêng biệt.
     - *Tutorial Gacha `10000`:* `GachaPool.csv` chỉ chứa `ItemDF=20090001` (`Item`) → không bị tác động.
2. **Shop Học viện & Làng:**
   - `Game_TownMap_Manager__OnOpenShop` (`exportAOJP.c:3729483`) mở cùng `ShopManager`/`ShopMenuCom` như Học viện; `ShopMenuCom__CreateTab` (`L3586522`) duyệt toàn bộ `CTG` do server trả.
   - Chuyển `402` từ `CategNo=4` → `CategNo=2` và thêm `205`, `206` vào `CategNo=2` tự động hiển thị đủ `4` Dụng cụ Tiên trong Tab `2 アイテム` ở cả Học viện lẫn `8` Làng mà không sửa client.

---

## 3. MasterData / Data-Driven CSV Config, Enum & Implementation Design

### 3.1. Mục 1 (`1A`) — `GachaDuplicateCandyCount = 10`
1. **[config/table/GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv#L114):**
   - Đổi dòng `Economy,GachaDuplicateCandyCount`:
     ```csv
     Economy,GachaDuplicateCandyCount,Số Kẹo Giới hạn (DF=chara.EXC) cộng khi quay Gacha trùng nhân vật (mặc định 10 = 1 mốc Limit Break),10
     ```
2. **[src/AOOfflineServer/Config/GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Config/GameConfigModels.cs#L130):**
   - Đổi giá trị mặc định: `public int GachaDuplicateCandyCount { get; init; } = 10;`
3. **[tests/AOOfflineServer.SmokeTest/Suites/Suite09_Phase1Economy.cs](file:///e:/PostGitHub/AOPrivateServer/tests/AOOfflineServer.SmokeTest/Suites/Suite09_Phase1Economy.cs#L370-L378):**
   - Cập nhật assertion `9B-3` từ `WTH: 1` / `Wth(pullDup.WTH, 7) == 1` → **`WTH: 10`** / **`Wth(pullDup.WTH, 7) == 10`**, và bổ sung test 10-pull kiểm chứng cả 2 edge cases: (a) nhân vật chưa sở hữu ra mới + dup trong cùng 10-pull (`1× NEW=1,WTH=0` + `9× NEW=0,WTH=10` → `+90` kẹo), và (b) nhân vật đã sở hữu quay dup liên tiếp (`2×` dup → `+20` kẹo).

### 3.2. Mục 2a (`2A`) — Gom Đủ `4` Dụng cụ Tiên vào Shop Tab `2 アイテム`
1. **[config/table/ShopCatalog.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/ShopCatalog.csv):**
   - **Giữ nguyên** dòng `204` (`CategNo=2`, `ItemDF=10510001`, `妖精の粉`, `150 Cole`, `Daily=5`).
   - **Di chuyển** dòng `402` (`10440002`, `妖精のピッケル`) từ `CategNo=4` → **`CategNo=2`**, **giữ nguyên `ShopDF=402`** (`Icon=10440002`, `Count=1`, `Qty=50`, `QtExp=13090`, `PriceWealthDF=1`, `PriceAmount=200`, `RewardKind=Item`, `LimitKind=None`, `LimitNum=0`, `Enabled=1`, `RequiredEventID=0`). Tab `4` giữ lại đúng `5` mục `401, 403, 404, 405, 406`.
   - **Thêm 2 dòng mới** ở `CategNo=2` (liền kề `204` & `402`):
     ```csv
     ,205,2,10460002,10460002,妖精のつりざお,ヨウセイノツリザオ,妖精の力が宿る釣り用つりざお。,1,50,13090,1,200,Item,0,0,None,0,1,0
     ,206,2,10470001,10470001,妖精の軍手,ヨウセイノグンテ,妖精の力が宿る採取用軍手。,1,50,13090,1,200,Item,0,0,None,0,1,0
     ```
   - *(Đảm bảo UTF-8 with BOM, CRLF, không trùng `ShopDF` trong toàn bộ file.)*

### 3.3. Mục 2b (`3A`) — `ItemReference.csv`, Enums, Watcher Exclusion & `ShopCatalog.csv` Auto-Fill

#### A. Script sinh `config/table/ItemReference.csv` (`scripts/generate_item_reference.py`)
- Dùng [scripts/_ao_paths.py](file:///e:/PostGitHub/AOPrivateServer/scripts/_ao_paths.py) (`get_master_data_dir`, `get_unpack_root`, `REPO_ROOT`) — **TUYỆT ĐỐI `0` đường dẫn ổ đĩa cứng** (`C:\`, `D:\`, `E:\`).
- Đọc nguồn: `item.json` (`1,568` mục), `wealth.json` (`127` mục), và `localization/Localization.csv` (`MST_item_<DF>_NAME`, `MST_wealth_<DF>_NAME` cho cột `NameEN`).
- Xuất ra **`config/table/ItemReference.csv`** theo chuẩn `UTF-8 with BOM`, CRLF, `2` dòng header (Row 0: tên cột kỹ thuật; Row 1: giải thích tiếng Việt giống `EnumReference.csv`), sắp xếp ổn định theo **`Kind` (`Item` trước, `Wealth` sau) rồi `DF` tăng dần** → tổng **`1,695` dòng dữ liệu** (`1,568` Item + `127` Wealth):

| Cột | Ý nghĩa |
|---|---|
| `Kind` | `Item` (nhập vào cột `ItemDF`) hoặc `Wealth` (nhập vào cột `RewardWealthDF` / `PriceWealthDF`) |
| `DF` | Mã định danh số nguyên gốc từ `item.json` / `wealth.json` |
| `Categ` | Mã `CATEG` số nguyên (`item.json` / `wealth.json`) |
| `CategName` | Tên phân loại dễ đọc khớp `AoItemCategory` (vd `Material`, `SupportItem`, `AttackItem`, `BuffItem`, `ExploreTool`, `FoodItem`, `WeaponRight`, ..., hoặc `Wealth`) |
| `NameJP` | Tên tiếng Nhật gốc từ `item.json` / `wealth.json` |
| `NameEN` | Tên tiếng Anh chuẩn từ `Localization.csv` (`MST_item_<DF>_NAME` / `MST_wealth_<DF>_NAME`, fallback rỗng nếu chưa có) |
| `Craftable` | `1` nếu `RSP` khác rỗng (có công thức điều chế), `0` nếu không (`Wealth` luôn `0`) |
| `Note` | Ghi chú ngắn gọn hữu ích (vd `[Explore Tool] Mining / Fishing / Harvest / Powder`, `Chara Limit Candy (CharaDF=...)`, hoặc `CATEG` summary) |

#### B. Enum & Tài liệu Đồng bộ (`GameConfigEnums.cs`, `EnumReference.csv`, `config/README.md`)
1. **[src/AOOfflineServer/Config/GameConfigEnums.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Config/GameConfigEnums.cs#L10-L33):**
   - Giữ nguyên toàn bộ member cũ của `AoItemCategory` (tránh phá tương thích ngược `BattleItem14 = 14`, `BattleItem15 = 15`), thêm 2 alias rõ nghĩa:
     ```csharp
     BuffItem = 14,
     ExploreTool = 15,
     ```
2. **[config/table/EnumReference.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnumReference.csv):**
   - Sửa chú thích `ItemCategory,12,SupportItem` bỏ ghi nhầm "Dụng cụ tiên / Bột tiên" (đổi thành `Vật phẩm hồi phục / giải trạng thái / hỗ trợ chiến đấu (Healing Salve, Nectar...)`).
   - Bổ sung 2 dòng `ItemCategory,14,BuffItem` (`Vật phẩm tăng chỉ số / hỗ trợ chiến đấu (Elixir, Thuốc buff...)`) và `ItemCategory,15,ExploreTool` (`Dụng cụ thám hiểm / Dụng cụ Tiên không có công thức: Cuốc 10440002, Cần câu 10460002, Găng tay 10470001, Bột tiên 10510001`).
3. **[config/README.md](file:///e:/PostGitHub/AOPrivateServer/config/README.md):**
   - Ghi chú rõ file tra cứu `table/ItemReference.csv` (cùng cách tái sinh bằng `scripts/generate_item_reference.py`), cơ chế tự điền cột trống trong `ShopCatalog.csv` (`Icon/Name/Kana/Desc/QtExp/RewardKind`), `GachaDuplicateCandyCount=10`, và `4` Dụng cụ Tiên gom ở Tab `2 アイテム`.

#### C. Watcher Exclusion & `LoadedTableCount` Guard ([GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Config/GameConfigStore.cs))
1. **Giữ `ItemReference.csv` ngoài `LoadSnapshotStrict`:** Không nạp file tra cứu vào `GameConfigSnapshot` → `LoadedTableCount` giữ nguyên **`49`** (khớp `Suite03_CsvConfigAndReload.cs:31`).
2. **Bỏ qua `*Reference.csv` trên `FileSystemWatcher` (`GameConfigStore.cs:85-92`):**
   - Trong callback `Trigger(...)`:
     ```csharp
     if (name.StartsWith("~$", StringComparison.Ordinal)
         || name.EndsWith("Reference.csv", StringComparison.OrdinalIgnoreCase))
         return;
     ```
   - Đảm bảo mở/lưu `EnumReference.csv` hoặc `ItemReference.csv` không kích hoạt reload thừa, trong khi sửa `ShopCatalog.csv` hay bất kỳ bảng gameplay nào khác vẫn auto hot-reload bình thường.

#### D. Nâng cấp Auto-Fill `ShopCatalog.csv` (Hoạt động cả JP & EN, cả `CSV` lẫn `BIN`)
1. **[src/AOOfflineServer/Config/LocalizationStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Config/LocalizationStore.cs):**
   - Bổ sung `bool TryT(string idText, out string localized)` vào `ILocalizationProvider` và `LocalizationStore`:
     - Trả `true` (`localized = row.En`) **chỉ khi** `IsEnglish && _entries.TryGetValue(idText, out var row) && !string.IsNullOrEmpty(row.En)`; mọi trường hợp khác (mode JP, không có key, hoặc ô `EN` trống) trả `false` (`localized = string.Empty`).
     - *(Lợi ích: vừa phân biệt rõ key `SRV_SHOP_ITEM_{ShopDf}_*` đã có bản dịch EN với dòng tùy biến user thêm mới, vừa tránh trường hợp khóa `SRV_SHOP_ITEM_*` bị trống cột EN che khuất chuỗi EN thật từ `MST_item_*`/`MST_wealth_*`!)*
2. **[src/AOOfflineServer/Game/PlayerStateModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/PlayerStateModels.cs#L111-L124) & [MasterDataRepository.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/MasterDataRepository.cs) & [IMasterDataRepository.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/IMasterDataRepository.cs):**
   - Mở rộng `ItemMasterData` thêm 2 tham số optional ở cuối (không phá call site cũ): `string Kana = "", string Desc = ""` — đọc từ `el.TryGetProperty("KANA", ...)` & `el.TryGetProperty("DESC", ...)` trong `LoadItemMasterLookup()`.
   - Thêm lookup mô tả Wealth (vd `Dictionary<int, string> GetWealthDescLookup()` hoặc mở rộng cache trong `MasterDataRepository.LoadWealthNameLookup()` lưu thêm `DESC` từ `wealth.json`, kèm `ClearCaches()`).
3. **[src/AOOfflineServer/Config/GameConfigStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Config/GameConfigStore.cs#L802-L824) (`LoadShopCatalog`):**
   - **`RewardKind` tự suy luận khi ô trống:** Nếu cột `RewardKind` rỗng/whitespace → suy luận `ItemDf > 0 && RewardWealthDf > 0 ? AoShopRewardKind.Pack : (ItemDf <= 0 && RewardWealthDf > 0 ? AoShopRewardKind.Wealth : AoShopRewardKind.Item)`. Nếu ô có giá trị thì parse strict qua `GetEnum` như cũ.
   - **`Icon` giữ nguyên `0` khi ô CSV trống:** `ShopCatalogRow.Icon` lưu đúng `0` nếu ô CSV bỏ trống, và được `AlchemyAndShopService.ToShopItemData` tự động điền `ItemDF` / `RewardWealthDf` lúc render (`Suite09` `badShopIcons` kiểm `x.Icon > 0 && ...` để không báo nhầm dòng tự điền).
   - **`QtExp` mặc định `-1` khi ô trống:** Đổi `r.GetInt("QtExp", 13090)` → **`r.GetInt("QtExp", -1)`** (giữ nguyên giá trị dương nếu CSV ghi tường minh; nếu CSV bỏ trống thì lưu `-1` để `PlayerStateStore.CreateInventoryItem` dòng `219` tự tính `EnhanceService.ComputeQualityExp(qty, snap)` khớp `100%` với `Qty` và tính đúng `QUA` từ `ResolveFairyToolMaxUses(df, qty, snap)`, vd `Qty=80 → QUA=7`!).
4. **[src/AOOfflineServer/Game/Services/AlchemyAndShopService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/AlchemyAndShopService.cs#L1125-L1159) (`ToShopItemData`):**
   - **Thứ tự ưu tiên giải quyết `NAME`, `KANA`, `DESC` (bảo toàn `100%` dòng tùy biến như `403`, `404`, `533..537`):**
     - Xác định đối tượng tham chiếu MasterData: `isWealthPrimary = e.RewardKind == AoShopRewardKind.Wealth || (e.ItemDf <= 0 && e.RewardWealthDf > 0)`.
     - **`NAME`:**
       1. Nếu `_store.Loc.TryT($"SRV_SHOP_ITEM_{e.ShopDf}_NAME", out var enShopName)` (tức `IsEnglish` và có EN không rỗng) → dùng ngay (giữ nguyên các gói tùy biến `403`, `404`, `533..537`).
       2. Ngược lại, nếu `!string.IsNullOrWhiteSpace(e.Name)` → dùng `e.Name` (người dùng tự đặt tên riêng trong CSV).
       3. Ngược lại (`e.Name` bỏ trống):
          - Nếu `isWealthPrimary`: dùng `_store.Loc.TryT($"MST_wealth_{e.RewardWealthDf}_NAME", ...)` (vd Wealth `55` `即帰還チケット` → EN **`"Recall Ticket"`** theo `MST_wealth_55_NAME` & `SRV_SHOP_ITEM_903_NAME`) → fallback `wealthNames[e.RewardWealthDf]` từ `wealth.json` → fallback `$"Wealth #{e.RewardWealthDf}"`.
          - Nếu là Item/Pack (`e.ItemDf > 0`): dùng `_store.Loc.TryT($"MST_item_{e.ItemDf}_NAME", ...)` → fallback `itemByDf[e.ItemDf].Name` từ `item.json` → fallback `$"Item #{e.ItemDf}"`.
     - **`DESC`:**
       1. Nếu `_store.Loc.TryT($"SRV_SHOP_ITEM_{e.ShopDf}_DESC", out var enShopDesc)` → dùng ngay.
       2. Ngược lại, nếu `!string.IsNullOrWhiteSpace(e.Desc)` → dùng `e.Desc`.
       3. Ngược lại (`e.Desc` bỏ trống):
          - Nếu `isWealthPrimary`: dùng `_store.Loc.TryT($"MST_wealth_{e.RewardWealthDf}_DESC", ...)` → fallback `wealthDescs[e.RewardWealthDf]` từ `wealth.json` → fallback `""`.
          - Nếu là Item/Pack (`e.ItemDf > 0`): dùng `_store.Loc.TryT($"MST_item_{e.ItemDf}_DESC", ...)` → fallback `itemByDf[e.ItemDf].Desc` từ `item.json` → fallback `""`.
     - **`KANA`:**
       - Khi `IsEnglish`: dùng `resolvedName`.
       - Khi JP: nếu `!string.IsNullOrWhiteSpace(e.Kana)` dùng `e.Kana`; ngược lại nếu `!isWealthPrimary && itemByDf.TryGetValue(e.ItemDf, out var im) && !string.IsNullOrWhiteSpace(im.Kana)` dùng `im.Kana`; ngược lại `""`.
     - **`ICON`:** Tự điền lúc render khi `e.Icon <= 0`: `e.Icon > 0 ? e.Icon : (isWealthPrimary ? e.RewardWealthDf : e.ItemDf)`.
   - **Kiểm chứng không đổi dòng tùy biến:** Các dòng `403` (`冒険応援パック`), `404` (`妖精スプーン×5`), `533..537` (`ルルアの限界キャンディ`...) đều có sẵn `Name`/`Desc` non-empty trong CSV và có `SRV_SHOP_ITEM_*` trong `Localization.csv` → trả kết quả giống hệt `100%` trước khi sửa!

#### E. Localization & `loc_table.bin` (`localization/Localization.csv`, `scripts/build_localization.py`)
1. **[localization/Localization.csv](file:///e:/PostGitHub/AOPrivateServer/localization/Localization.csv):**
   - Thêm 4 dòng (liền sau `SRV_SHOP_ITEM_204_DESC` theo đúng trật tự `ShopDF`):
     - `SRV_SHOP_ITEM_205_NAME`: JP=`妖精のつりざお`, EN=`Fairy's Fishing Rod`
     - `SRV_SHOP_ITEM_205_DESC`: JP=`妖精の力が宿る釣り用つりざお。`, EN=`[Explore] A fishing rod containing the power of fairies. It can be used a limited number of times, but it makes it easier to catch good quality fishes.`
     - `SRV_SHOP_ITEM_206_NAME`: JP=`妖精の軍手`, EN=`Fairy's Gloves`
     - `SRV_SHOP_ITEM_206_DESC`: JP=`妖精の力が宿る採取用軍手。`, EN=`[Explore] A pair of work gloves containing the power of fairies. It can be used a limited number of times, but it makes it easier to gather good quality materials.`
   - *(Đều trích nguyên văn EN chuẩn từ EN OBB `Master/Item/item.dat` / `MST_item_10460002_*` & `MST_item_10470001_*`, khớp phong cách của `SRV_SHOP_ITEM_402_*`.)*
2. **[scripts/build_localization.py](file:///e:/PostGitHub/AOPrivateServer/scripts/build_localization.py):**
   - **Thêm cờ CLI `--only-table`:** Khi chạy `--compile --only-table`, chỉ biên dịch `localization/compiled/loc_table.bin` rồi thoát bước compile sớm — **TUYỆT ĐỐI KHÔNG** chạm hay ghi lại `localization/compiled/bundles/en/` và `localization/compiled/banners/en/`.
   - **Mở rộng bộ lọc `loc_table.bin` (`cmd_compile`, dòng `1306`):**
     - Đổi:
       `or (id_t.startswith(("MST_wealth_", "MST_item_")) and id_t.endswith("_NAME"))`
     - Thành:
       `or (id_t.startswith(("MST_wealth_", "MST_item_")) and id_t.endswith(("_NAME", "_DESC")))`
     - Đưa thêm `1,568` `MST_item_*_DESC` + `127` `MST_wealth_*_DESC` vào `loc_table.bin` (đồng nhất `100%` với `LocalizationStore.IsRuntimeCsvLine` ở mode `CSV`!).
   - **Mở rộng Invariant 11 trong `cmd_verify`:**
     - Thêm guard kiểm tra `SRV_SHOP_ITEM_205_NAME == "Fairy's Fishing Rod"`, `SRV_SHOP_ITEM_206_NAME == "Fairy's Gloves"` (và `DESC` non-empty, `0` CJK).
     - Kiểm tra trực tiếp `entries` sau khi giải mã `loc_table.bin` có chứa **`MST_item_10470001_DESC`** và **`MST_wealth_55_DESC`** (giá trị EN non-empty, `0` CJK).
   - Chạy biên dịch bằng: `python scripts/build_localization.py --compile --only-table` rồi `python scripts/build_localization.py --verify`.

### 3.4. Tương thích Save Cũ (Legacy Save Migration)
- **Không** thay đổi schema SQLite.
- Save cũ đang có `ShopPurchases[402]` hoặc đang có `10440002` / `10460002` / `10470001` trong `RCK`/`CON` giữ nguyên `100%` (vì `402` giữ nguyên `ShopDF=402`).
- Không hồi tố kẹo cho các lượt quay Gacha đã diễn ra trước khi cập nhật; mọi lượt quay Gacha dup kể từ sau khi nạp config mới nhận `×10`.

---

## 4. Client Caller, NGUI Buffer, Cache & OG Quirk Check

- **NGUI Buffer & Text Width (`Dir_Gacha.unity`):**
  - `GachaDirMultiItem.CharaInfo.candyNumLab` (`GO='CandyNumLab'`, `10` instance): `mWidth=174, mHeight=36, mFontSize=35, mOverflow=0 (ShrinkContent)`, thiết kế mẫu `mText="×100"`.
  - `GachaDirSingle.CharaInfo.sLimitbreakNum` (`GO='Iten_Num_Lab'`): `mWidth=172, mHeight=60, mFontSize=50, mOverflow=0 (ShrinkContent)`, thiết kế mẫu `mText="×10"`.
  - Giá trị `"×10"` nằm gọn trong thiết kế gốc, **0 tràn khung, 0 cắt chữ**.
- **Client Caller `null` vs `[]`:**
  - `ShopGachaLotResponse`: `API.LOT` non-null, `WTH` non-null; `INV_ADD` luôn non-null (`RCK=[]` khi quay toàn nhân vật/kẹo).
  - `ShopComInfoResponse`: `API.CTG` đủ `12` tab; mọi `ShopComItemInfoData` có `NAME`, `KANA`, `DESC`, `IMG`, `BNR.ATTRS=[]`, `BNR_L.ATTRS=[]`, `PRC`, `SELL` non-null.
  - `ShopBuyResponse`: `INV_ADD` non-null, `API.GET` non-null.
- **AssetBundle & Icon Parity (`[Xác minh OG]`):**
  - `icon_item_10440002`, `icon_item_10460002`, `icon_item_10470001`, `icon_item_10510001` (và icon mini) đã có sẵn đầy đủ trong bộ AssetBundle hiện hữu (`0` bundle thiếu, `0` pink/white box).
- **Cache / Relaunch #2 / Packaging Check:**
  - Vì không sửa APK, không sửa `bundles/en/` và không sửa `banners/en/`, `version.dat` không đổi.
  - `build_release.py` (`L344`) và `build_patch.py` (`L267, L355`) tự động copy/diff toàn bộ `config/table/*` + `localization/{Localization.csv,compiled/loc_table.bin}` nên `config/table/ItemReference.csv` (~200 KB raw, `< 2 MB` ngưỡng quét `audit_release_cleanliness`) tự đi theo release & patch mà **không cần sửa build script**.
  - Lưu ý: `scripts/generate_item_reference.py` phải ghi đường dẫn portable (`0` chuỗi ổ đĩa `C:\`/`D:\`/`E:\`) và `ItemReference.csv` không được chứa bất kỳ đường dẫn máy cục bộ nào để pass `audit_release_cleanliness`.

---

## 5. OG Data Provenance Matrix (Zero Fabrication)

### 5.1. `[Xác minh OG]` — Dữ liệu & Logic Trích xuất Trực tiếp từ 5+3 Nguồn Gốc

| Hạng mục | Nội dung Xác minh OG | Nguồn Trích dẫn |
|---|---|---|
| Thiết kế hiển thị kẹo Gacha dup | Quay 1: `Iten_Num_Lab` (`sLimitbreakNum`) `mText="×10"`, `mWidth=172, mFontSize=50, ShrinkContent`; Quay 10: `CandyNumLab` (`candyNumLab`) `mText="×100"`, `mWidth=174, mFontSize=35, ShrinkContent` | `AssetRipperExportFinal\ExportedProject\Assets\Scenes\Dir_Gacha.unity` (`fileID=6564`, `fileID=6451..7059`) |
| Logic format `"×{WTH}"` trên Client | `IsChara`: `ID==0`; `IsLimitbreak`: `ID==0 && WTH!=0`; `GachaDirMultiItem__Init` (`L3483758–3483884`) & `GachaDirSingle__InitChara` (`L3485928–3486108`) nối `DAT_01eadf68` (`"×"`, `stringliteral 0x25C6B30`) + `WTH.ToString()` | `exportAOJP.c`, `tools/dump_arm64/dump.cs` (`ShopGachaLot.LotResult`, TypeDefIndex `7692`), `stringliteral.json` |
| Bảng tiêu thụ Kẹo Limit Break OG | 7 Story chara (`DF=1..7`): `[10,10,10,10,10,10,10]` (`60` viên từ `GRD=2→8`); 33 Gacha/Guest/Staff chara: `[2,6,10,10,10,10,10]` (`40–50` viên từ `GRD=3..4→8`); `GameUtil__GetNeedLimitBreakCount` fallback `return 10;` | `atelier_online_data_unpack/public/jp/export/master/chara.json` (`GROW`), `exportAOJP.c:3566923–3566976` |
| Toàn bộ Dụng cụ Thu thập (`CATEG=15`) | Đúng `4` item `CATEG=15`, đều `RSP=[]` (không chế được): `10440002` `妖精のピッケル` / *Fairy's Pick*, `10460002` `妖精のつりざお` / *Fairy's Fishing Rod*, `10470001` `妖精の軍手` / *Fairy's Gloves*, `10510001` `妖精の粉` / *Fairy's Powder*; không có tool non-fairy | `master/item.json` (`1,568` items), EN OBB `Master/Item/item.dat`, `localization/Localization.csv` (`L9251..9309`) |
| Độ bền Dụng cụ Tiên & Thời lượng Bột Tiên | `skill.json 313501..313505`: `QTY 0..29→1`, `30..59→3`, `60..79→5`, `80..99→7`, `100+→10` lần; `313601..313604`: `3/5/10/20` phút | `master/skill.json`, [GatherToolRule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GatherToolRule.csv) |
| Yêu cầu nhiệm vụ dùng `妖精の軍手` | Quest `800046010/011` (`黄金のリンゴ`) và `800053010/023` (`黄金のうに`) ghi rõ điều kiện dùng `妖精の軍手` khi thu thập | `master/quest.json`, `localization/Localization.csv` (`L17217..17826`) |
| Cấu trúc `master/shop.json` & Village Shop | JP `master/shop.json` (12 tab) & EN OBB `Master/Shop/shop.dat` (8 tab) chỉ lưu tiêu đề tab; `TownMap_Manager__OnOpenShop` (`L3729483`) dùng chung `ShopManager`/`ShopMenuCom` | `master/shop.json`, EN OBB `Master/Shop/shop.dat`, `exportAOJP.c:3441174..3441225`, `L3729483` |
| Tổng lượng Master Item & Wealth | `1,568` Item (`item.json`), `127` Wealth (`wealth.json`); `Localization.csv` đã có `1,567` `MST_item_*_NAME`, `1,568` `MST_item_*_DESC`, `127` `MST_wealth_*_NAME`, `127` `MST_wealth_*_DESC` | `master/item.json`, `master/wealth.json`, `localization/Localization.csv` |

### 5.2. `[Thiếu Data OG / Server-Only]` — Đã Chốt bởi Người dùng (`1A + 2A + 3A`)

| Hạng mục Server-Only | Phương án Đã Chốt | Thông số Cấu hình Cụ thể |
|---|---|---|
| **Số Kẹo Giới Hạn nhận khi Gacha dup** | **✅ `1A` (ĐÃ CHỐT)** | `GlobalConfig.csv` (`Economy,GachaDuplicateCandyCount = 10`) + mặc định `GlobalConfigValues.GachaDuplicateCandyCount = 10` (mọi dup chara nhận `×10`). |
| **Tab, Giá, Phẩm chất & Giới hạn bán 4 Dụng cụ Tiên** | **✅ `2A` (ĐÃ CHỐT)** | Gom cả `4` món vào **Tab `2 アイテム`**: giữ `204` (`10510001`, 150 Cole, `Daily=5`), chuyển `402` (`10440002`, giữ nguyên `ShopDF=402`) từ Tab 4 → Tab 2, thêm `205` (`10460002`) & `206` (`10470001`) — `200 Cole`, `QTY=50` (`3` lần dùng), `QtExp=13090`, `Limit=None`. |
| **File tra cứu Item ID & Auto-Fill `ShopCatalog.csv`** | **✅ `3A` (ĐÃ CHỐT)** | `scripts/generate_item_reference.py` → `config/table/ItemReference.csv` (`1,695` dòng); auto-fill `Icon/Name/Kana/Desc/QtExp/RewardKind` hỗ trợ cả `CSV` & `BIN` (JP/EN); watcher ignore `*Reference.csv`; `--only-table` + `MST_*_DESC` trong `loc_table.bin`. |

---

## 6. Acceptance Criteria (`AC-01..AC-10`) & Verification Matrix

| ID | Hạng mục | Điều kiện Nghiệm thu Cụ thể | Tầng & Bằng chứng Bắt buộc từ `prd-online-tester` |
|---|---|---|---|
| **AC-01** | **Gacha Dup Candy `×10` (`1A`)** | `GlobalConfig.csv` (`GachaDuplicateCandyCount = 10`) và mặc định `GlobalConfigValues.GachaDuplicateCandyCount == 10`. Quay trùng nhân vật trả `LOT[].WTH == 10` và cộng `+10` vào `chara.EXC` trong `Response.WTH`; trong cùng 1 lần 10-pull, case **New rồi Dup** (`NEW=1,WTH=0` rồi `NEW=0,WTH=10`) và case **Double-Dup** (`+20` tổng) chạy chính xác. | **Tier 1 (`SmokeTest` `Suite09` `9B-3` + mở rộng 10-pull):** Assert `GachaDuplicateCandyCount == 10`, single dup `LOT[0].WTH == 10` & `EXC += 10`, 10-pull new+dup và double-dup (`+20`), `CatchAllCount == 0`. |
| **AC-02** | **Shop Tab `2 アイテム` đủ `4` Dụng cụ Tiên (`2A`)** | Tab `2 アイテム` chứa đủ `4` Dụng cụ Tiên (`204`, `402`, `205`, `206`); `402` không còn ở Tab `4` (Tab `4` giữ đúng `5` mục `401, 403..406`); `0` trùng `ShopDF`; đủ `12/12` tab hoạt động (cả Academy Shop lẫn Village Shop); mua `205`, `206`, `402` trừ đúng `200 Cole` và cấp item `CATEG=15, QTY=50, QUA=3`. | **Tier 1 (`SmokeTest` `Suite02`/`Suite09`/`Suite20`):** Assert `CTG` Tab 2 chứa `{204, 402, 205, 206}`, Tab 4 không chứa `402` và giữ `{401,403,404,405,406}`, `0` duplicate `ShopDF`, mua `205/206/402` trừ `200 Cole` mỗi món và tạo item `CATEG=15, QTY=50, QUA=3`. |
| **AC-03** | **Dùng Cần câu & Găng tay mua từ Shop ngoài Field** | Cần câu (`10460002`, mua `ShopDF=205`) và Găng tay (`10470001`, mua `ShopDF=206`) sử dụng được trên đúng điểm thu thập ngoài Field (`SpotKind=5 Fishing` cho `10460002`, `SpotKind=2 Grass` / `1 Kinoko` cho `10470001`): trừ độ bền **`QUA 3 → 2`** và cộng thưởng **`+2` drop** theo `GatherToolRule.csv`. | **Tier 1 (`SmokeTest`):** Mua `205` và `206`, gọi `/explore/field/spot/Pick` truyền `USE = [toolItem.ID]` trên spot `Fishing` và `Grass`/`Kinoko`, assert `QUA` giảm `3 → 2` và số lượng vật phẩm rơi tăng `+2` so với sàn thường (`>= 3`). |
| **AC-04** | **`ItemReference.csv`, `AoItemCategory` & `EnumReference.csv`** | Chạy `python scripts/generate_item_reference.py` sinh `config/table/ItemReference.csv` (`UTF-8 with BOM`, `2` dòng header, đúng **`1,695` dòng dữ liệu = `1,568 Item + 127 Wealth`**, `0` hardcoded drive paths trong cả script lẫn CSV). `GameConfigEnums.cs` có `BuffItem = 14` & `ExploreTool = 15`; `EnumReference.csv` đồng bộ `12/14/15`; `config/README.md` đã cập nhật. | **Tier 1 (Script + Structural Check):** Chạy lại `scripts/generate_item_reference.py`, kiểm tra byte BOM (`EF BB BF`), đếm dòng (`1,695` = `1,568` + `127`), grep `0` ổ đĩa cứng, kiểm tra `LoadedTableCount == 49`. |
| **AC-05** | **Watcher Ignore `*Reference.csv` & Hot-Reload OK** | `GameConfigStore` `FileSystemWatcher` bỏ qua mọi thao tác sửa/chạm trên `ItemReference.csv` và `EnumReference.csv` (`ReloadCount` không tăng sau chờ debounce `> 700ms`), trong khi chỉnh sửa `ShopCatalog.csv` vẫn kích hoạt auto hot-reload tăng `ReloadCount`. | **Tier 1 (`SmokeTest` trên bản sao config tạm):** Chạm/lưu `ItemReference.csv` & `EnumReference.csv` và assert `ReloadCount` giữ nguyên; sau đó chạm/sửa `ShopCatalog.csv` và assert `ReloadCount` tăng lên `+1`. |
| **AC-06** | **Auto-Fill cột trống `ShopCatalog.csv` (`CSV` & `BIN`, JP & EN)** | Thêm dòng vào `ShopCatalog.csv` bỏ trống `Icon, Name, Kana, Desc, QtExp, RewardKind` (cả loại `Item` như `10470001` ở `Qty=80` lẫn loại `Wealth` như `55` `即帰還チケット` / **`"Recall Ticket"`**): `LoadShopCatalog` suy luận `RewardKind` & giữ `Icon=0` (`Suite09` `badShopIcons` kiểm `x.Icon > 0`), `ToShopItemData` tự điền `Icon` lúc render và điền `Name/Kana/Desc` chuẩn JP (từ `item.json`/`wealth.json`) & chuẩn EN (từ `MST_item_*`/`MST_wealth_*` qua `LocalizationStore.TryT`) ở **cả mode `CSV` lẫn mode `BIN`** (khi xóa/ẩn `Localization.csv`), tự tính `QTEXP == EnhanceService.ComputeQualityExp(qty, snap)` và `QUA == 7` khi `Qty = 80`; các dòng tùy biến (`403, 404, 533..537`) giữ nguyên text cũ không bị ghi đè. | **Tier 1 (`SmokeTest` trên thư mục config + localization tạm):** Test đủ 4 tổ hợp `(JP/EN) × (CSV/BIN)` cho cả Item (`10470001`, `Qty=80 → QUA=7`, `QTEXP` khớp `ComputeQualityExp(80)`) lẫn Wealth (`55` → JP `即帰還チケット`, EN **`"Recall Ticket"`**), đồng thời assert `403/404/533..537` giữ nguyên text tùy biến. |
| **AC-07** | **Localization `205/206`, `--only-table`, `loc_table.bin` & `0` EN Leak** | `localization/Localization.csv` có đủ `SRV_SHOP_ITEM_205_NAME/DESC` & `SRV_SHOP_ITEM_206_NAME/DESC`. `scripts/build_localization.py` hỗ trợ `--only-table`, đóng gói `MST_item_*_DESC` + `MST_wealth_*_DESC` vào `loc_table.bin`, và Invariant 11 kiểm tra `205/206` + `MST_item_10470001_DESC`/`MST_wealth_55_DESC` trong `loc_table.bin`. Chạy `--compile --only-table` và `--verify` PASS với **`0` thay đổi** trong `localization/compiled/bundles/en/` và `localization/compiled/banners/en/`. `Suite17` & `Suite18` (`0` JP leak trên Shop EN) PASS. | **Tier 1 (`build_localization.py` + `git status` + `SmokeTest`):** Output `--compile --only-table`, `--verify` (`[VERIFY PASS]`), xác nhận `git diff -- localization/compiled/bundles/en localization/compiled/banners/en` rỗng, `Suite17` & `Suite18` PASS. |
| **AC-08** | **Live MuMu Tier-2 E2E (Gacha `×10` + Shop Tab 2 + Field Tool)** | Chạy trên MuMu Player 12 với **DB clone cô lập** (lưu PNG tại `<ArtifactDir>\wave3_gacha_shop_proofs\`): **(1)** Quay Gacha trùng nhân vật hiển thị rõ **`×10`** Kẹo Giới Hạn trên màn `Dir_Gacha` (không tràn chữ) và DB/ví `chara.EXC` tăng đúng `+10`; **(2)** Mở Academy Shop Tab `2 アイテム` hiển thị rõ đủ **`4` Dụng cụ Tiên (`204, 402, 205, 206`)** với đủ icon & text, mua trực tiếp `205` (`妖精のつりざお`) và `206` (`妖精の軍手`) ngay trên UI; **(3)** Ra Field thu thập điểm dùng Găng tay `10470001` (`QUA 3 → 2`), kết thúc với `ao_e2e.py audit` **`AUDIT_EXIT=0`**. | **Tier 2 (MuMu Live E2E):** Bộ PNG chứng minh (Gacha dup `×10`, Shop Tab 2 đủ 4 món, mua `205`/`206` trên UI, thu thập Field dùng Găng tay `QUA 3→2`), server log xác nhận `0` Catch-All/404/5xx/ERR, `AUDIT_EXIT=0`. |
| **AC-09** | **Dry-run Cumulative Patch `v1.0.2` (`build_patch.py` vào `%TEMP%`)** | Chạy dry-run `scripts/build_patch.py` xuất gói `v1.0.2` vào `%TEMP%` (**KHÔNG** ghi vào `dist\patches\`): manifest/zip chứa đủ `config/table/ItemReference.csv`, `ShopCatalog.csv`, `GlobalConfig.csv`, `EnumReference.csv`, `config/README.md`, `localization/Localization.csv`, `localization/compiled/loc_table.bin`, `server/AOOfflineServer.exe`; **`0` hardcoded dev paths**, **`0` blacklist**, **`0` diff `bundles/en/` ngoài ý muốn**; xóa sạch thư mục `%TEMP%` sau kiểm. | **Tier 1 (Patch Dry-Run Audit):** Log liệt kê danh sách file trong zip tạm + kiểm tra audit `0` dev path / `0` blacklist / `0` `bundles/en/` ngoài ý muốn + xác nhận `%TEMP%` đã xóa sạch và `dist\patches\` nguyên trạng. |
| **AC-10** | **Build, Full SmokeTest, Bundle/Updater & Bảo toàn 4 File SHA-256** | `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); toàn bộ `AOOfflineServer.SmokeTest` PASS 100% (`FAIL=0, CatchAllCount=0`); `verify_bundle.py --manifest --check-known` PASS; `scripts/test_hybrid_updater.py` PASS; cả **4 file được bảo vệ giữ nguyên SHA-256**: `ao_private.db` (`4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`), `release_baselines/base_snapshot_v1.0.0.json.gz` (`3979E9DEA25A9F9467517D8072E30BF8262F99E1DA90A6FBB2E901B2353ADE23`), `AO_JP_v3.15.3_Offline.apk` (`048FDC252C9E372FAE73D10F4C70D84E24E04EF9ABFF6320DA71FEB1FCEB9CE6`), `AO_EN_v3.15.3_Offline.apk` (`87E3CC612A94F20DD48E9C0D975FDCB546E5931A1437E5FA61E5F6F300FB82D4`). | **Tier 1 + Integrity Check:** Output đầy đủ `dotnet build`, `SmokeTest`, `verify_bundle.py`, `test_hybrid_updater.py`, và bảng đối chiếu SHA-256 `4/4` file bảo vệ trùng khớp tuyệt đối. |

---

### Change History
- `2026-12-30` (`v1.0` — `Approved`): Khởi tạo GDD bản đã phê duyệt cho Community Bugfix Wave 3 (gộp đợt `v1.0.2`) sau khi người dùng chốt trọn gói `1A + 2A + 3A`.
- `2026-12-30` (`v1.1` — `Approved`): Đồng bộ 3 chi tiết khớp codebase & `Localization.csv`: (1) tên EN chuẩn của Wealth `55` (`即帰還チケット`) là `"Recall Ticket"` (`MST_wealth_55_NAME` & `SRV_SHOP_ITEM_903_NAME`); (2) `LocalizationStore.TryT(idText, out localized)` chỉ trả `true` khi `IsEnglish && !string.IsNullOrEmpty(row.En)`; (3) `ShopCatalogRow.Icon` giữ `0` khi CSV trống và được `ToShopItemData` tự điền lúc render (`Suite09` `badShopIcons` kiểm `x.Icon > 0`).
