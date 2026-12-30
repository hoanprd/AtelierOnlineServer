# GDD — Community Bugfix Wave 2 (Quest Boss Overlap, Treasure Hunt 5-Slot/Route, Gacha LotP Sibling, Launcher Dedup & LAN BOM)

- **Status:** `Approved` *(user đã chốt trọn gói **`3A + L-A + P-A`** — sẵn sàng triển khai ngay)*
- **Version:** `v1.1`
- **Scale:** `M`
- **Owner:** `prd-online-gd` (Game Designer & OG Systems Analyst)
- **Date:** `2026-12-30`
- **Impacted Roles (Recommended):**
  - `prd-online-dev-server` *(Server C#: `GlobalConfig.csv`, `GameConfigModels/Store`, `PlayerStateStore`, `FieldService`, `TreasureService`, `TreasureHuntEndpoints`, `AlchemyAndShopEndpoints`, `config/README.md`, `SmokeTest`; Launcher Backend: `UniversalEmulatorService.cs`)*
  - `prd-online-dev-client` *(Launcher UI: `MainForm.DialogsAndCapture.cs`; APK patch Java source-only prep: `scripts/apk_patch_src/AoUrlRewriter.java`)*
  - `prd-online-tester` *(Tier-1 Build/SmokeTest + Launcher multi-scan/BOM test + Tier-2 Live MuMu E2E + SHA-256 integrity audit)*
  - `prd-online-qa` *(Thẩm định chéo `GDD ↔ Diff ↔ Bằng chứng Tester`)*
  - *Roles ngủ (`0` token):* `prd-online-artist`, `prd-online-tech-artist`.

---

## 1. Problem / Feature Summary & Scope

### 1.1. Tóm tắt 4 Vấn đề Cộng đồng & Nhánh Anh em (Sibling Audit)
Đợt vá **Community Bugfix Wave 2** xử lý dứt điểm 3 lỗi người chơi báo cáo (Sheet No.3, No.5, No.6), 1 lỗi đồng họ tìm thấy qua rà soát đủ `285` API gốc, và 1 lỗi UTF-8 BOM chặn chơi qua mạng LAN trên điện thoại Android thật:

1. **Sheet No.3 — Quest Boss chồng khít lên quái thường ngoài Field (`3A`):**
   - Trong dữ liệu `SpawnList_*.txt` gốc, một số Boss nhiệm vụ (`POS >= 100_000_000`) đặt **đúng cùng tọa độ X/Z (`0.00m`)** với một điểm quái thường (`POS < 100_000_000`), điển hình là Boss Ch.3 Main 3 **`100003003`** (`(709, 0, 1170)`) chồng lên Goblin thường **`12026`** (`(709, 0, 1170)`), cộng thêm 2 cặp trên Area 3 (`200013007` vs `20030` và `200016008` vs `20023`).
   - Client APK gốc spawn mọi `POS` server trả trong `ENS` và không tự ẩn quái thường, dẫn đến 2 model quái đứng đè nhau gây chạm nhầm quái thường.
   - **Quyết định chốt (`3A`):** Thêm thông số `QuestBossOverlapHideRadius = 5.0` (mét trên mặt phẳng X/Z; `0` để tắt) vào [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv). Khi có Quest Boss (`POS >= 100_000_000`) đang kích hoạt (`Ordering`), server ẩn các điểm quái thường (`POS < 100_000_000`) cách Quest Boss `<= 5.0m` theo X/Z. **Không sửa** các file `SpawnList_*.txt` gốc.
2. **Sheet No.5 — Treo UI chọn đội Thám hiểm (`Treasure Hunt`), giới hạn sai 4 slot, mất vị trí slot & nhánh anh em Gacha `lot/P` (`L-A.1`):**
   - **Lỗi route làm treo cứng UI:** Client gọi `POST /aoserver/nat/api/com/hunt/member/Choose` (do `APIBase__GetActionName` tách CamelCase `APIComHuntMemberChoose` bằng `/`), trong khi [TreasureHuntEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/TreasureHuntEndpoints.cs#L54) chỉ đăng ký `/com/hunt/MemberChoose`. Request rơi vào Catch-All trả `ERR=0, API=null` → `TreasurePartyEdit___DecideMember_m__6` văng `NullReferenceException` khi đọc `API.HUNT`, khiến `TouchBlockCollision` / hàng đợi API bị treo vĩnh viễn!
   - **Giới hạn sai 4 slot & đánh lại số `NO`:** [TreasureService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/TreasureService.cs) đang cắt cứng ở `4` thành viên (thực tế `UI_Treasure_Root.prefab` gốc có **`5`** ô `Member_Bar` + `5` `Icon_Face_set`, `NO = 1..5`) và đánh lại số liên tiếp `NO = idx + 1` trong `BuildHuntInfoLocked`, `BuildIdleSlotHuntInfo`, `ChooseHuntMembers`, làm lệch/nhảy icon khi người chơi chọn đội thưa (vd slot `1` và `3`, bỏ trống slot `2`).
   - **Nhánh anh em từ rà soát 285 API (`Sibling Route Fix`):** `APIHomeShopGachaLotP` gọi `POST /aoserver/nat/api/home/shop/gacha/lot/P`, nhưng [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/AlchemyAndShopEndpoints.cs#L622) mới chỉ map `/home/shop/gacha/LotP`. Cần đăng ký đúng route `/home/shop/gacha/lot/P` (giữ alias `/LotP`).
3. **Sheet No.6 — Launcher quét ra nhiều dòng trùng cho cùng 1 giả lập (`L-A.2`):**
   - Một máy ảo MuMu Player 12 (`MuMuVMMHeadless`) thường mở đồng thời nhiều cổng ADB alias (vd `127.0.0.1:16416`, `127.0.0.1:7555`, `127.0.0.1:5557`, `emulator-5556`).
   - [UniversalEmulatorService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/Services/UniversalEmulatorService.cs#L195-L248) hiện chỉ lọc trùng chuỗi `serial`, nên hiển thị 3–4 thiết bị ảo giống hệt nhau trong danh sách chọn.
   - **Quyết định chốt (`L-A.2`):** Khử trùng lặp theo danh tính VM thật của kernel `/proc/sys/kernel/random/boot_id` (fallback `android_id` / `ro.serialno`), giữ lại đúng `1` serial chuẩn ưu tiên cao nhất và best-effort `adb disconnect` các alias `127.0.0.1:*` dư thừa.
4. **Lỗi UTF-8 BOM của `ao_server_url.txt` khi chơi LAN trên điện thoại Android thật (`L-A.3`):**
   - [UniversalEmulatorService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/Services/UniversalEmulatorService.cs#L446) ghi `ao_server_url.txt` bằng `Encoding.UTF8` (có 3 byte BOM `EF BB BF`).
   - Trên client Android, [AoUrlRewriter.java](file:///e:/PostGitHub/AOPrivateServer/scripts/apk_patch_src/AoUrlRewriter.java#L93-L105) dùng Java `String.trim()` — vốn **KHÔNG xóa ký tự `\uFEFF` (BOM)** — làm `trimmed.startsWith("http://")` trả `false` và rớt âm thầm về `http://127.0.0.1:18180`!
   - **Quyết định chốt (`L-A.3`):** Đổi `UniversalEmulatorService.WriteLanServerUrlAsync` sang UTF-8 không BOM (`new UTF8Encoding(false)`), bổ sung dòng gợi ý ngắn gọn cho người chơi Wi-Fi trong [MainForm.DialogsAndCapture.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/MainForm.DialogsAndCapture.cs) nhắc bấm `'▶ Server'` (không bấm `PLAY`) rồi mở game trực tiếp trên điện thoại, và chuẩn bị sẵn code cắt `\uFEFF` trong `AoUrlRewriter.java` (chỉ sửa mã nguồn, chưa build lại APK).

### 1.2. Phạm vi (In-Scope / Out-of-Scope theo Quyết định `P-A`)
- **In-Scope:**
  - Triển khai đủ `3A` + `L-A` trên Server `.NET 9`, CSV config, Launcher, `AoUrlRewriter.java` (source-only), và SmokeTest.
  - Nghiệm thu đầy đủ Tầng 1 (`dotnet build`, `SmokeTest`, test Launcher dedup/BOM) và Tầng 2 (Live MuMu E2E + audit nguyên vẹn DB & APK).
- **Out-of-Scope (`P-A`):**
  - **KHÔNG** đóng gói `AO_Patch_v1.0.2.zip` / `build_release.py` / `build_patch.py`.
  - **KHÔNG** build lại APK (`scripts/build_patched_apk.py`), không chạm AssetBundles (`CustomBundles/`), `SpawnList_*.txt`, hay `Localization.csv`.
  - **KHÔNG** `git commit` / `git push` và **KHÔNG** làm thay đổi SHA-256 của Dev DB, Baseline DB hay APK hiện hữu.

---

## 2. Verified Client-Server Flow & Exact Routes / 0-Based MessagePack Schemas

### 2.1. Exact HTTP Routes (`APIBase__GetActionName` Verification)
Quy tắc `APIBase__GetActionName` (`exportAOJP.c`) tách tên class CamelCase thành các phân đoạn ngăn cách `/`, chuyển thường toàn bộ các phân đoạn trừ phân đoạn cuối cùng:

| Class OG (`dump.cs` / `exportAOJP.c`) | Route Chuẩn OG (Bắt buộc) | Route Alias Tương thích ngược | Handler File |
|---|---|---|---|
| `APIComHuntMemberChoose` | **`POST /aoserver/nat/api/com/hunt/member/Choose`** | `POST /aoserver/nat/api/com/hunt/MemberChoose` | [TreasureHuntEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/TreasureHuntEndpoints.cs#L54) |
| `APIComHuntStatus/Summary/Recommend/Start/Result` | `POST /aoserver/nat/api/com/hunt/{Status,Summary,Recommend,Start,Result}` | *(đã chuẩn OG)* | [TreasureHuntEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/TreasureHuntEndpoints.cs) |
| `APIHomeShopGachaLotP` | **`POST /aoserver/nat/api/home/shop/gacha/lot/P`** | `POST /aoserver/nat/api/home/shop/gacha/LotP` | [AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/AlchemyAndShopEndpoints.cs#L622) |
| `APIExploreFieldEnter/Enter2/Reload/Join` | `POST /aoserver/nat/api/explore/field/{Enter,Enter2,Reload,Join}` | *(đã chuẩn OG)* | [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/FieldAndDungeonEndpoints.cs) |

### 2.2. MessagePack 0-Based Schemas (Khớp 1:1 OG — KHÔNG đổi DTO)
- **`FormationInfoData` (`[0..2]`):** `[0]=NO (int, 1..5)`, `[1]=DF (int, CharaDF)`, `[2]=IA (int)` *(xác minh `dump.cs` `FormationInfo`)*.
- **`HuntFormData` (`[0..1]`):** `[0]=FID (int, Slot 1..3)`, `[1]=FRM (List<FormationInfoData>)` ([HuntModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/HuntModels.cs#L16-L21)).
- **`HuntMemberChooseRequest` (`[0..1]`):** `[0]=HUNTID (int)`, `[1]=HFM (HuntFormData?)` ([HuntModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/HuntModels.cs#L89-L94)).
- **`HuntMemberChooseData` (`[0]`):** `[0]=HUNT (HuntInfoData [0..16])` ([HuntModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/HuntModels.cs#L96-L100)).
- **`HuntInfoData` (`[0..16]`):** `[0]=AREADF, [1]=HUNTID, [2]=DTY, [3]=NAME, [4]=ICON, [5]=TM, [6]=DEPWTH, [7]=INSWTH, [8]=DESC, [9]=MRK, [10]=JCND, [11]=RWD, [12]=STS, [13]=LEFTTM, [14]=CMPDT, [15]=HFM, [16]=HRT`.
- **`HuntResultData` (`[0..2]`):** `[0]=SCS, [1]=RWD, [2]=PT (List<BattleResultCharaInfoData>)` — mỗi phần tử `PT` mang `NO` trùng khớp `FormationInfoData.NO` (`1..5`).
- **`APIHomeShopGachaLotP.Request` (`GachaLotSimpleRequest [0]`):** `[0]=DF (int)`; Response: `ShopGachaLotResponse` (`API=GachaLotData`, kèm `PTY, WTH, ALC, QST, PNT, DMS, INV, INV_ADD`).
- **`EnemySpotData` (`[0..22]`):** `SpotBase [0..19]` + `EnemySpot [20..22]` (`DF, LV, RP`).

### 2.3. Bằng chứng Client Flow Gốc (`exportAOJP.c` & Prefab)
1. **Field Spawning (`Game_Spawner_Manager__SetSpawnerNO`):** Client chỉ gắn và hiển thị đúng những `POS` xuất hiện trong `API.ENS`; không tự ẩn quái thường đứng trùng tọa độ với Quest Boss. Quét toàn bộ `73` file `SpawnList_*.txt` gốc xác nhận có **đúng 3 cặp** Quest Boss (`POS >= 100_000_000`) chồng lên quái thường trong bán kính `<= 5.0m` (tất cả ở `0.00m` trên mặt phẳng X/Z, và **0** va chạm chéo giữa các stage trong cùng Area):
   - [SpawnList_01_001.txt](file:///e:/PostGitHub/atelier_online_data_unpack/public/jp/export/SpawnList/SpawnList_01_001.txt#L70-L73): Boss `100003003` `(709, 0, 1170)` ↔ Normal `12026` `(709, 0, 1170)` (`0.00m`).
   - [SpawnList_03_001.txt](file:///e:/PostGitHub/atelier_online_data_unpack/public/jp/export/SpawnList/SpawnList_03_001.txt#L30-L47): Boss `200013007` `(100, -10, 41)` ↔ Normal `20030` `(100, -10, 41)` (`0.00m`).
   - [SpawnList_03_001.txt](file:///e:/PostGitHub/atelier_online_data_unpack/public/jp/export/SpawnList/SpawnList_03_001.txt#L23-L43): Boss `200016008` `(-230, 0, 450)` ↔ Normal `20023` `(-230, 3, 450)` (`0.00m` X/Z, chênh Y = `3m`).
2. **Treasure Hunt 5-Slot UI & Exact `NO` Binding:**
   - [UI_Treasure_Root.prefab](file:///e:/PostGitHub/LastestAtelierOnlineDataJP/AssetRipperExportFinal/ExportedProject/Assets/GameObject/UI_Treasure_Root.prefab) chứa đúng **`5`** `Member_Bar` và **`5`** `Icon_Face_set`.
   - `TreasurePartyEdit__InitMember`, `TreasurePreparation_Party__Init`, và `TreasureTargetInfoBase_Member__Init` (`exportAOJP.c`) duyệt `index = 0..4` và khớp từng ô theo điều kiện **`form.NO == index + 1`** (`1..5`).
   - `TreasurePartyEdit___DecideMember_m__6` (`exportAOJP.c`): khi `ERR == 0`, đọc thẳng `response.API.HUNT` — nếu server rơi vào Catch-All trả `API = null` thì ném NRE, không giải phóng `TouchBlockCollision` dẫn tới đóng băng toàn bộ màn hình.

---

## 3. MasterData / Data-Driven CSV Config, Enum & Implementation Design

### 3.1. CSV Config & Models (`GlobalConfig.csv`, `GameConfigModels.cs`, `GameConfigStore.cs`, `config/README.md`)
- Thêm 1 khóa cấu hình mới vào [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv):
  ```csv
  Quest,QuestBossOverlapHideRadius,"Bán kính (mét, mặt phẳng X/Z) tự ẩn điểm quái thường trùng vị trí khi Quest Boss (POS >= 100000000) đang kích hoạt (0 = tắt)",5.0
  ```
- Thêm thuộc tính vào `GlobalConfigValues` ([GameConfigModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Config/GameConfigModels.cs)):
  ```csharp
  public double QuestBossOverlapHideRadius { get; init; } = 5.0;
  ```
- Đọc giá trị qua `Dbl("QuestBossOverlapHideRadius", d.QuestBossOverlapHideRadius)` trong `GameConfigStore.cs` (hỗ trợ hot-reload & tự động compile `config/compiled/game_config.json`), và cập nhật mô tả trong `config/README.md`.
- Không cần thêm enum mới trong `GameConfigEnums.cs`.

### 3.2. Server Logic — Quest Boss Overlap Filter (`3A`)
1. **[PlayerStateStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/PlayerStateStore.cs):**
   - Thêm bộ nhớ đệm tọa độ: `internal ConcurrentDictionary<(int AreaId, int Pos), (double X, double Z)> EnemySpotCoords { get; } = new();`
   - Bắt buộc gọi `EnemySpotCoords.Clear();` trong `ClearVolatileFieldCaches()` (line 95) để hot-reload không giữ tọa độ cũ.
2. **[FieldService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/FieldService.cs):**
   - Trong `ParseSpawnListForArea` (`case 3:`): parse `X` (`cols[2]`) và `Z` (`cols[4]`) bằng `double.TryParse(..., NumberStyles.Float, CultureInfo.InvariantCulture, out ...)` và lưu `_store.EnemySpotCoords[(areaId, pos)] = (x, z);` cho cả quái thường lẫn quái quest (`isQuestOnly`).
   - Trong `BuildFieldData(int areaId, long playerId)`:
     - Theo dõi `HashSet<int> replacedQuestPosSet` cho các spot `spotPos < 100_000_000` được ghi đè/bơm từ `QuestEnemySpawns` (ví dụ `500005003` / `200005009` `POS=4..6`, `200008002` / `200010010` `POS=1..5`).
     - Sau khi đã bơm xong `QuestEnemyTemplateCache` & `QuestEnemySpawns` (và trước khi trả `FieldDataPayload`), nếu `var radius = _store.Config.Global.QuestBossOverlapHideRadius; radius > 0`:
       - Tìm danh sách tọa độ `(X, Z)` của các Quest Boss đang kích hoạt trong `ensList` thỏa `e.POS >= 100_000_000 && e.KILL == 0`:
         - Tra `_store.EnemySpotCoords.TryGetValue((key, e.POS), out var coord)` trước; nếu chưa có, fallback sang dòng khớp trong `_store.Config.QuestEnemySpawns` (`AreaId == key && DungeonId == 0`) khi `sp.X != 0 || sp.Z != 0`.
       - Nếu có ít nhất 1 tọa độ Quest Boss hợp lệ, với `radiusSq = radius * radius`: loại khỏi `ensList` mọi spot thường thỏa đồng thời:
         1. `e.POS < 100_000_000`
         2. `!replacedQuestPosSet.Contains(e.POS)` *(bảo vệ tuyệt đối các spot quest thay tại chỗ)*
         3. `_store.EnemySpotCoords.TryGetValue((key, e.POS), out var nCoord)`
         4. Tồn tại Quest Boss đang kích hoạt sao cho `(nCoord.X - bCoord.X)^2 + (nCoord.Z - bCoord.Z)^2 <= radiusSq`.
   - **Tương thích `StartBattle`:** Vì `BattleService.StartBattle` gọi `BuildFieldData`, spot bị ẩn không xuất hiện trong `ENS` và không thể chạm vào ngoài Field; ngay khi Quest Boss hoàn thành (không còn `Ordering`), lần vào Field kế tiếp sẽ tự hiện lại điểm quái thường nguyên vẹn.

### 3.3. Server Logic — Treasure Hunt 5-Slot / Exact `NO` & Sibling Gacha Route (`L-A.1`)
1. **[TreasureHuntEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/TreasureHuntEndpoints.cs):**
   - Tách logic `MemberChoose` thành hàm nội bộ `HandleMemberChoose(HttpRequest req)` và đăng ký cả 2 route:
     - `app.MapPost("/aoserver/nat/api/com/hunt/member/Choose", HandleMemberChoose);` *(chuẩn OG)*
     - `app.MapPost("/aoserver/nat/api/com/hunt/MemberChoose", HandleMemberChoose);` *(alias tương thích ngược)*
2. **[TreasureService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/TreasureService.cs):**
   - Khai báo hằng số `private const int MaxHuntMembers = 5;`.
   - Helper chuẩn hóa thống nhất hai lượt **`NormalizeFormation(IEnumerable<FormationInfoData>? raw, HashSet<int>? ownedSet, HashSet<int>? busySet)`**:
     - Nhận danh sách rỗng `[]` (hoặc `null`) → trả `[]` sạch sẽ; loại bỏ các entry `null`, `DF <= 0`, không thuộc `ownedSet` (nếu có), đang bận trong `busySet` (nếu có), hoặc trùng `DF`.
     - **Pass 1:** Khóa nguyên vị trí `NO` (`IA = f.IA > 0 ? f.IA : 1`) cho mọi thành viên hợp lệ duy nhất có `NO ∈ [1..5]` chưa bị chiếm.
     - **Pass 2:** Xếp các thành viên hợp lệ còn lại (có `NO` trùng lặp hoặc ngoài `[1..5]`) vào ô trống thấp nhất trong `1..5` (tối đa `MaxHuntMembers = 5`), sau đó sắp xếp kết quả tăng dần theo `NO`.
   - **`ChooseHuntMembers`, `BuildHuntInfoLocked` & `BuildIdleSlotHuntInfo`:** Dùng chung `NormalizeFormation(...)` để bảo toàn tuyệt đối vị trí `NO` thưa (`1..5`) và tự phục hồi save cũ có `NO` trùng/ngoài phạm vi.
   - **Thời lượng `Idle` (`LEFTTM`):** `BuildHuntInfoLocked` đặt `LEFTTM = durSec` khi `AoHuntStatus.Idle` (khớp OG `TreasureDialogImmidiate` / `TreasureResult.OnRetry`, sửa lỗi hiển thị `00:00` / `0 Cole` khi bấm Về ngay lúc xác nhận xuất phát), trong khi `BuildIdleSlotHuntInfo` giữ nguyên `TM = 0, LEFTTM = 0`.
   - **`RecommendHuntMembers` & `StartHunt` fallback:** Nâng `.Take(4)` → **`.Take(MaxHuntMembers)` (`5`)**, gán `NO = idx + 1` (`1..5`).
   - **`ResolveHuntCompletionLocked`:** Xác nhận tiếp tục lặp `slot.Members.OrderBy(x => x.NO)` và gọi `_store.ApplyMemberExpLocked(mmb, f.NO, gainedExp, snap)` — tự động thưởng EXP cho đủ tối đa `5` thành viên với đúng `NO` khớp ô trên UI!
3. **[AlchemyAndShopEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/AlchemyAndShopEndpoints.cs#L622):**
   - Đăng ký song song:
     - `app.MapPost("/aoserver/nat/api/home/shop/gacha/lot/P", (HttpRequest req) => HandleGachaLot(req, 1, hasSellId: false));` *(chuẩn OG)*
     - `app.MapPost("/aoserver/nat/api/home/shop/gacha/LotP", (HttpRequest req) => HandleGachaLot(req, 1, hasSellId: false));` *(alias tương thích ngược)*

### 3.4. Launcher Backend — Emulator Scan Deduplication & BOM-Free LAN Write (`L-A.2` & `L-A.3`)
1. **[UniversalEmulatorService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/Services/UniversalEmulatorService.cs):**
   - **Thu thập danh sách cổng chuẩn MuMu & BlueStacks:** Trong `DiscoverDevicesAsync`, lưu riêng `mumuCanonicalSerials` (`HashSet<string>` ignore-case gồm `127.0.0.1:{vm.AdbPort}` và `{vm.AdbHostIp}:{vm.AdbPort}` từ `MuMuAdbService.QueryMuMuInstancesAsync`) và `blueStacksPorts` (`HashSet<int>` từ `ReadBlueStacksAdbPorts()`).
   - **Đọc dấu vân tay VM ngay trong lệnh shell của `InspectDeviceAsync` (0 round-trip ADB thừa):**
     - Nối thêm 3 phân đoạn `__SEP__` vào chuỗi shell đang có:
       1. `cat /proc/sys/kernel/random/boot_id 2>/dev/null` *(ưu tiên số 1 — UUID duy nhất của mỗi phiên boot nhân Linux, giống nhau 100% giữa mọi alias cổng của cùng 1 VM và khác nhau tuyệt đối giữa 2 VM clone chạy song song!)*
       2. `settings get secure android_id 2>/dev/null` *(fallback 1 nếu `boot_id` rỗng)*
       3. `getprop ro.serialno 2>/dev/null` *(fallback 2 nếu `android_id` rỗng/`null`)*
     - Chuẩn hóa `vmIdentityKey`: chọn giá trị hợp lệ đầu tiên trong 3 nguồn trên (bỏ qua chuỗi rỗng, `"null"`, `"unknown"`, `"0123456789abcdef"` nếu có nguồn tốt hơn); nếu cả 3 đều rỗng thì fallback thành `"serial:" + serial` để tuyệt đối không gộp nhầm 2 thiết bị khác nhau.
   - **Bảng xếp hạng độ ưu tiên Canonical Serial (số càng nhỏ ưu tiên càng cao):**
     1. **`1`:** Khớp chính xác `mumuCanonicalSerials` (`MuMuManager` báo đang chạy, vd `127.0.0.1:16384`, `127.0.0.1:16416`)
     2. **`2`:** Thiết bị USB vật lý (không bắt đầu bằng `emulator-` và không có dạng `ip:port`)
     3. **`3`:** Thiết bị LAN Wi-Fi (`<ip-khác-loopback>:<port>`)
     4. **`4`:** Cổng localhost giả lập chính (`127.0.0.1:` với cổng thuộc `{16384, 16416, 16448, 16480, 5555, 62001, 21503, 58526}` hoặc `blueStacksPorts`)
     5. **`5`:** Các cổng `127.0.0.1:<port>` khác (ngoại trừ `7555`)
     6. **`6`:** Cổng cầu nối legacy MuMu `127.0.0.1:7555`
     7. **`7`:** Transport ảo `emulator-*` (vd `emulator-5554`, `emulator-5556`)
     - *Tie-breaker cố định:* cổng tăng dần → `StringComparer.OrdinalIgnoreCase` để bảo đảm kết quả **nhất quán 100% giữa Scan #1, #2, #3**.
   - **Dọn alias thừa best-effort:** Với mỗi nhóm cùng `vmIdentityKey` có ≥ 2 serial, chọn đúng 1 winner có priority nhỏ nhất; với từng alias bị loại bắt đầu bằng `127.0.0.1:` hoặc `localhost:`, gọi `adb disconnect <alias>` best-effort (timeout `2500ms`, không ném ngoại lệ) và ghi 1 dòng log `[ADB] Deduplicated VM alias ... -> kept <winner>`. Không gọi `disconnect` lên `emulator-*` hay USB serial.
   - **Fix UTF-8 BOM (`UniversalEmulatorService.cs:446`):**
     - Đổi `File.WriteAllText(tmp, originUrl.Trim().TrimEnd('/') + "\n", Encoding.UTF8);` → **`File.WriteAllText(tmp, originUrl.Trim().TrimEnd('/') + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));`**.

### 3.5. Launcher UI & APK Patch Source Prep (`L-A.3` — `prd-online-dev-client`)
1. **[MainForm.DialogsAndCapture.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/MainForm.DialogsAndCapture.cs#L54-L74) (`ConfigureLanModeDialogAsync`):**
   - Bổ sung vào nhãn hướng dẫn (row 3) một dòng nhắc ngắn gọn cho người chơi qua Wi-Fi / điện thoại thật: nhắc bấm **`'▶ Server'`** trên Launcher *(không bấm `PLAY`)* rồi mở trực tiếp ứng dụng game trên điện thoại.
   - Tăng chiều cao dialog hợp lý (vd `ClientSize = new Size(S(560), S(356))` hoặc `S(364)`) và đặt `MaximumSize = new Size(S(520), 0)` cho `Label` để xuống dòng tự nhiên, không bao giờ cắt chữ ở DPI 100% / 125% / 150%.
2. **[AoUrlRewriter.java](file:///e:/PostGitHub/AOPrivateServer/scripts/apk_patch_src/AoUrlRewriter.java#L93-L105):**
   - Cắt sạch ký tự UTF-8 BOM `\uFEFF` ở đầu dòng đọc từ `ao_server_url.txt` trước khi kiểm tra `#` / `http://` / `https://`:
     ```java
     String trimmed = line.trim();
     while (trimmed.length() > 0 && trimmed.charAt(0) == '\uFEFF') {
         trimmed = trimmed.substring(1).trim();
     }
     ```
   - *(Chỉ cập nhật mã nguồn Java để chuẩn bị cho đợt build APK tương lai; **KHÔNG** build lại APK trong Wave 2 theo `P-A`.)*

### 3.6. Tương thích Save Cũ (Legacy Save Migration)
- Không thay đổi schema SQLite. Save cũ đang có đội Treasure Hunt 1–4 người hoặc đang đứng ở Ch.3 Main 3 (`100003003`) hoạt động ngay lập tức không cần migrate DB.

---

## 4. Client Caller, NGUI Buffer, DPI/Cache & OG Quirk Check

- **Client Caller `null` vs `[]`:**
  - `POST /com/hunt/member/Choose`: Khi `ERR == 0`, `API` và `API.HUNT` BẮT BUỘC non-null; `API.HUNT.HFM.FRM` luôn non-null (`[]` khi người chơi tháo hết nhân vật). Đảm bảo `TreasurePartyEdit___DecideMember_m__6` chạy trọn vẹn và nhả `TouchBlockCollision`.
  - `POST /home/shop/gacha/lot/P`: Khi `ERR == 0`, `API`, `INV`, `INV_ADD` non-null; `API.LOT` non-null khớp 1:1 với `INV_ADD`.
  - `FieldDataPayload.ENS`: Khi ẩn quái thường trùng Quest Boss, mảng `ENS` vẫn non-null (`[]` hoặc các spot còn lại); không làm ảnh hưởng `EnemySpot.RP = ""` hay `KILL`.
- **NGUI Slot Buffer & Alignment:**
  - `UI_Treasure_Root.prefab` có đúng `5` slot cố định (`index = 0..4`). Server chỉ xuất `NO` trong `[1..5]`, không trùng `NO`, giữ nguyên `NO` thưa (`1, 3`) nên giao diện `Member_Bar` và `Icon_Face_set` hiển thị chính xác đúng ô người chơi bấm.
- **WinForms Launcher DPI Check:**
  - `ConfigureLanModeDialogAsync` dùng `AutoScaleMode.None` + hàm `S(...)`. Bắt buộc tăng `ClientSize.Height` và dùng `MaximumSize` cho label hướng dẫn để tránh cắt chữ hay chồng nút `Push URL / Reset / Close` ở mọi tỉ lệ DPI.
- **Cache / `Relaunch #2` / Packaging (`P-A`):**
  - Không thay đổi APK, Banner URL, `PlayerPrefs`, `Localization.csv`, hay AssetBundles (`version.dat`). Toàn bộ SHA-256 của APK, Dev DB và Baseline DB giữ nguyên tuyệt đối.
- **OG Behavior Note (Không hook/patch client):**
  - Client `SetSpawnerNO` cố tình spawn mọi điểm có trong `ENS`, và các file `SpawnList_*.txt` gốc đặt Boss cùng tọa độ `(X, Z)` với quái thường để server gốc tự lọc theo trạng thái quest của người chơi. Giải pháp `3A` lọc ở phía server giữ `100%` tính nguyên bản của dữ liệu `SpawnList_*.txt`.

---

## 5. OG Data Provenance Matrix (Zero Fabrication)

### 5.1. `[Xác minh OG]` — Dữ liệu & Logic Trích xuất Trực tiếp từ 5+3 Nguồn Gốc

| Hạng mục | Nội dung Xác minh OG | Nguồn Trích dẫn |
|---|---|---|
| Chồng tọa độ Boss vs Quái thường | 3 cặp duy nhất trong 73 `SpawnList_*.txt` (`<=5m`): Area 1 `100003003`↔`12026` `(709,1170)`, Area 3 `200013007`↔`20030` `(100,41)`, `200016008`↔`20023` `(-230,450)` — đều cách `0.00m` theo X/Z, `0` va chạm chéo giữa các stage | `atelier_online_data_unpack/public/jp/export/SpawnList/SpawnList_01_001.txt` (L70, L73), `SpawnList_03_001.txt` (L23, L30, L43, L47) |
| Client không tự ẩn spot trùng | `Game_Spawner_Manager__SetSpawnerNO` duyệt `ENS` và gắn mọi `POS` server trả | `exportAOJP.c` (`Game_Spawner_Manager__SetSpawnerNO`) |
| Exact Routes `member/Choose` & `lot/P` | `APIBase__GetActionName` tách CamelCase bằng `/` và lowercase trừ token cuối → `com/hunt/member/Choose` & `home/shop/gacha/lot/P` | `exportAOJP.c` (`APIBase__GetActionName`, `APIComHuntMemberChoose`, `APIHomeShopGachaLotP`), `dump.cs` |
| Nguyên nhân treo UI chọn đội Hunt | `TreasurePartyEdit___DecideMember_m__6` kiểm `ERR==0` rồi dereference `API.HUNT` → NRE trên Catch-All `API=null`, giữ cứng `TouchBlockCollision` | `exportAOJP.c` (`TreasurePartyEdit___DecideMember_m__6`) |
| Đội Hunt 5 ô & khớp `form.NO == index + 1` | `UI_Treasure_Root.prefab` có `5` `Member_Bar` + `5` `Icon_Face_set`; `InitMember`/`Party__Init`/`Member__Init` khớp `form.NO == index + 1` (`index=0..4`) | `AssetRipperExportFinal/.../UI_Treasure_Root.prefab`, `exportAOJP.c`, `dump.cs` (`FormationInfo`, `HuntInfo [0..16]`) |
| Schema `APIHomeShopGachaLotP` | Request `[Key(0)] public int DF;`; Response `ShopGachaLotResponse` | `dump.cs` (`APIHomeShopGachaLotP`) |
| Nguyên nhân lỗi BOM LAN | `UniversalEmulatorService.cs:446` dùng `Encoding.UTF8` xuất `EF BB BF`; `AoUrlRewriter.java:93-105` dùng `String.trim()` không bỏ `\uFEFF` | [UniversalEmulatorService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer.Launcher/Services/UniversalEmulatorService.cs#L446), [AoUrlRewriter.java](file:///e:/PostGitHub/AOPrivateServer/scripts/apk_patch_src/AoUrlRewriter.java#L93-L105) |

### 5.2. `[Thiếu Data OG / Server-Only]` — Đã Chốt bởi Người dùng (`3A + L-A + P-A`)

| Hạng mục Server / Tooling | Phương án Đã Chốt | Cấu hình / Ràng buộc |
|---|---|---|
| **Bán kính ẩn quái thường trùng Quest Boss** | **✅ `3A` (ĐÃ CHỐT)** | `GlobalConfig.csv` → `QuestBossOverlapHideRadius = 5.0` (mặt phẳng X/Z; `0` = tắt; không sửa `SpawnList_*.txt`). |
| **Luật khử trùng alias ADB & gợi ý LAN** | **✅ `L-A` (ĐÃ CHỐT)** | Ưu tiên danh tính `boot_id` → `android_id` → `ro.serialno`; thứ tự ưu tiên serial 7 bậc (`MuMuManager > USB > LAN > Primary Localhost > Other Localhost > 7555 > emulator-*`); best-effort `adb disconnect` trên alias `127.0.0.1:*`; `ao_server_url.txt` UTF-8 không BOM + gợi ý `'▶ Server'` + cắt `\uFEFF` source-only trong `AoUrlRewriter.java`. |
| **Phạm vi đóng gói phát hành** | **✅ `P-A` (ĐÃ CHỐT)** | Chỉ triển khai + kiểm thử Tier-1 & Tier-2 đầy đủ; **KHÔNG** build `AO_Patch_v1.0.2.zip`, **KHÔNG** rebuild APK, **KHÔNG** `git commit`/`git push`. |

---

## 6. Acceptance Criteria (`AC-01..AC-12`) & Verification Matrix

| ID | Hạng mục | Điều kiện Nghiệm thu Cụ thể | Tầng & Bằng chứng Bắt buộc từ `prd-online-tester` |
|---|---|---|---|
| **AC-01** | **Config `QuestBossOverlapHideRadius`** | `GlobalConfig.csv` chứa `QuestBossOverlapHideRadius = 5.0`; `GameConfigModels`/`GameConfigStore` nạp đúng `5.0`, hỗ trợ hot-reload, và đặt `= 0` sẽ tắt hoàn toàn việc ẩn quái thường trùng Quest Boss. | **Tier 1 (`SmokeTest`):** Assert giá trị mặc định `5.0` từ compiled config và verify nhánh `<= 0` không ẩn `12026` ngay cả khi `100003003` đang active. |
| **AC-02** | **Ẩn quái thường trùng Quest Boss (Area 1 & Area 3)** | Trên Area 1: khi Ch.3 Main 3 `100003003` đang `Ordering`, `12026` bị ẩn khỏi `ENS` còn `100003003` hiện bình thường; khi `100003003` không active (chưa nhận / đã hoàn thành), `12026` hiện lại đầy đủ; Silver Puni `12024`/`12025` không bị ảnh hưởng. Trên Area 3: `200013007` active ẩn `20030`; `200016008` active ẩn `20023`. | **Tier 1 (`SmokeTest`):** Assert đủ các trạng thái active / inactive cho Area 1 (`100003003`↔`12026`, giữ nguyên `12024`/`12025`) và Area 3 (`200013007`↔`20030`, `200016008`↔`20023`). |
| **AC-03** | **Bảo toàn Spot Quest thay tại chỗ & New Game/Tutorial** | Các spot quest thay thế tại chỗ có `SpotPosId < 100_000_000` (như `500005003` / `200005009` Area 1 `POS=4..6`, `200008002` / `200010010` Area 2 `POS=1..5`) KHÔNG bị bộ lọc overlap ẩn; New Game / Tutorial (`Area 99`, `12001` Lv1 solo) không bị ảnh hưởng. | **Tier 1 (`SmokeTest`):** Assert các quest `SpotPosId < 100_000_000` vẫn có mặt trong `ENS` cùng `DF` quái quest đúng chuẩn; toàn bộ Tutorial suite PASS. |
| **AC-04** | **Route OG `/com/hunt/member/Choose` (+ alias)** | `POST /aoserver/nat/api/com/hunt/member/Choose` trả `ERR=0` với `API.HUNT` hợp lệ (non-null) và `CatchAllCount == 0`; alias cũ `POST /aoserver/nat/api/com/hunt/MemberChoose` tiếp tục hoạt động đồng nhất. | **Tier 1 (`SmokeTest`):** Gọi cả 2 URL `/com/hunt/member/Choose` và `/com/hunt/MemberChoose`, assert `ERR == 0`, `API.HUNT != null`, `CatchAllCount == 0`. |
| **AC-05** | **Treasure Hunt hỗ trợ đủ `5` slot (`NO = 1..5`)** | `ChooseHuntMembers`, `RecommendHuntMembers`, `StartHunt` (cả khi có sẵn đội lẫn fallback), `BuildHuntInfoLocked`, và `BuildIdleSlotHuntInfo` đều hỗ trợ đủ **`5`** thành viên (`NO = 1..5`) khi tài khoản có ≥ 5 nhân vật rảnh. | **Tier 1 (`SmokeTest`):** Với tài khoản ≥ 5 nhân vật, verify `Recommend` trả `5` thành viên `NO=1..5`, `Choose` nhận đủ `5` thành viên, `Status`/`Start` giữ đủ `5` thành viên. |
| **AC-06** | **Bảo toàn `NO` thưa, xử lý trùng & EXP đủ 5 người** | Đội thưa/không liên tiếp (vd gửi `NO=1` và `NO=3`, tháo slot `2`, hoặc gửi mảng rỗng `[]`) được lưu và trả về **nguyên vẹn `NO`** (KHÔNG đánh lại `1, 2`); trùng `NO`, trùng `DF`, hoặc `NO` ngoài `[1..5]` được lọc an toàn không crash; `ResolveHuntCompletionLocked` cộng EXP cho đủ cả `5` thành viên với `PT[i].NO` khớp từng `FormationInfoData.NO`. | **Tier 1 (`SmokeTest`):** Test đủ các case: sparse `[1, 3]`, tháo slot `2`, rỗng `[]`, duplicate `NO`, duplicate `DF`, out-of-range `NO`, và hoàn thành chuyến thám hiểm `5` người (assert `PT.Count == 5` và mọi `NO` khớp). |
| **AC-07** | **Sibling Route `/home/shop/gacha/lot/P` (+ alias)** | `POST /aoserver/nat/api/home/shop/gacha/lot/P` (và alias `/LotP`) trả `ShopGachaLotResponse` hợp lệ với `ERR=0` (khi đủ tài nguyên/vé), `API.LOT` non-null và `CatchAllCount == 0`. | **Tier 1 (`SmokeTest`):** Gọi cả `/home/shop/gacha/lot/P` và `/home/shop/gacha/LotP`, assert response hợp lệ & `CatchAllCount == 0`. |
| **AC-08** | **Launcher Khử trùng lặp Thiết bị ADB (Scan #1, #2, #3)** | `UniversalEmulatorService.DiscoverDevicesAsync` gộp các alias serial cùng `boot_id` (fallback `android_id` / `ro.serialno`), giữ đúng `1` serial canonical ưu tiên cao nhất (`MuMuManager > USB > LAN > Primary Localhost > Other Localhost > 7555 > emulator-*`), gọi `adb disconnect` best-effort lên alias `127.0.0.1:*` dư, và trả về đúng `1` thiết bị/VM nhất quán qua 3 lần quét liên tiếp (**Scan #1, #2, #3**). | **Tier 1/2 (Launcher Live Test trên MuMu):** Chạy `DiscoverDevicesAsync` thực tế 3 lần liên tiếp khi MuMu mở nhiều cổng alias (`16416`/`7555`/`5557`/`emulator-5556`): log xác nhận `Count == 1` mỗi lần, chọn đúng serial `MuMuManager`, đã disconnect alias `127.0.0.1:*` thừa. |
| **AC-09** | **LAN `ao_server_url.txt` Không BOM & Gợi ý `'▶ Server'`** | `UniversalEmulatorService.WriteLanServerUrlAsync` ghi file UTF-8 **không BOM** (4 byte đầu là `68 74 74 70` = `"http"`, TUYỆT ĐỐI KHÔNG phải `EF BB BF`); `MainForm.DialogsAndCapture.cs` (`ConfigureLanModeDialogAsync`) hiển thị rõ gợi ý ngắn gọn nhắc bấm `'▶ Server'` (không bấm `PLAY`) cho người chơi Wi-Fi, không bị cắt chữ / chồng control. | **Tier 1/2:** Kiểm tra hex 4 byte đầu của file `ao_server_url.txt` sau khi `WriteLanServerUrlAsync` đẩy lên thiết bị (hoặc kiểm trực tiếp file ghi ra) = `68 74 74 70`; ảnh chụp/verify hộp thoại LAN không clipping. |
| **AC-10** | **`AoUrlRewriter.java` Cắt `\uFEFF` (Source-Only)** | `scripts/apk_patch_src/AoUrlRewriter.java` xử lý cắt ký tự BOM `\uFEFF` ở đầu dòng khi đọc `ao_server_url.txt`; không build lại APK trong đợt này. | **Tier 1 (Code/Syntax Check):** Verify nội dung `AoUrlRewriter.java` (và biên dịch thử `javac` nếu có JDK, hoặc audit logic UTF-8 BOM), xác nhận file APK nhị phân không đổi SHA-256. |
| **AC-11** | **Live MuMu E2E Trọn luồng (Sheet No.3 + No.5)** | Trên MuMu Player 12: **(a)** Tại Area 1 `(709, 0, 1170)` khi Ch.3 Main 3 `100003003` đang active, chỉ thấy duy nhất Boss `100003003` (Goblin `12026` đã ẩn, không chồng model); **(b)** Trọn luồng UI Treasure Hunt: chọn thủ công đội thưa (vd slot `1` & `3`) giữ đúng ô → điền đủ `5/5` ô → bấm Tự chọn (Auto-Recommend) `5/5` → Xuất phát (`Depart`) → Thu kết quả (`Return/Result`) → điều hướng tiếp các màn Học viện khác với **`0` treo UI**, **`0` Catch-All** (`/com/hunt/member/Choose` trúng route thật), và `ao_e2e.py audit` sạch lỗi. | **Tier 2 (MuMu Live E2E):** Chuỗi ảnh PNG rõ nét chứng minh Boss `100003003` đứng độc lập tại `(709,0,1170)` + các bước UI Treasure Hunt (sparse slots, 5/5 fill, Auto-Recommend 5/5, Depart, Return/Result, Academy navigation sau đó) + server log xác nhận `POST /com/hunt/member/Choose` `ERR=0`, `CatchAllCount=0`, `audit` 0 lỗi. |
| **AC-12** | **Build, SmokeTest, Nguyên vẹn DB/APK & Hồi quy Lân cận** | `dotnet build AOOfflineServer.sln --no-restore` (`0` Warning / `0` Error); toàn bộ `AOOfflineServer.SmokeTest` PASS 100% (`FAIL=0, CatchAllCount=0`); SHA-256 không đổi cho Dev DB (`4339470DF112AD6F79D9F4EC2201099CA55C412163B291FFC017430490A8A723`), Baseline DB (`3979E9DEA25A9F9467517D8072E30BF8262F99E1DA90A6FBB2E901B2353ADE23`), và file APK; hồi quy lân cận sạch (Field/Dungeon/Ch.6 Silver Puni/Shop/Gacha/Academy). | **Tier 1 + Integrity Check:** Output đầy đủ `dotnet build`, `SmokeTest`, bảng đối chiếu SHA-256 trước/sau của Dev DB, Baseline DB và APK. |

---

### Change History
- `2026-12-30` (`v1.0` — `Approved`): Khởi tạo GDD bản đã phê duyệt cho Community Bugfix Wave 2 sau khi người dùng chốt trọn gói `3A + L-A + P-A`.
- `2026-12-30` (`v1.1` — `Approved`): Đồng bộ mô tả hai lượt `NormalizeFormation` và hành vi `LEFTTM = durSec` cho trạng thái `Idle` (`P2-1`).
