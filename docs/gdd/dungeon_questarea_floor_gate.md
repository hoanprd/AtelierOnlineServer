# GDD: PartsProcedural Dungeon `QuestArea` Omission & Data-Driven Per-Quest `FloorQuestGate` (Sheet No.11)

- **Status:** `Approved`
- **Version:** `v1.0`
- **Scale:** `M`
- **Target Release:** `v1.0.5` (Local Dev — không tự đóng gói Patch/commit khi chưa có lệnh)
- **Owner:** `prd-online-gd`
- **Date:** `2027-01-01`
- **Related Roadmap / Docs:** [docs/feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md), [config/table/DungeonAnchorAlias.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonAnchorAlias.csv), [src/AOOfflineServer/Game/Services/DungeonAndVillageService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/DungeonAndVillageService.cs), [src/AOOfflineServer/Game/PlayerStateStore.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/PlayerStateStore.cs)

---

## 1. Problem / Feature Summary & Locked Scope (`Q-A + F-A`)

### 1.1 Báo cáo Lỗi Cộng đồng (Sheet No.11 — *Ward of Brambles / 茨の結界 `20001`*)
Người chơi báo 2 triệu chứng liên tiếp trên cùng hầm ngục `PartsProcedural` **Ward of Brambles (`20001`)** (Ch.10 chuỗi `100010001 → 100010002 → 100010003 → 100010004`):
1. **Triệu chứng #1 (Gyazo #1 — kích hoạt sớm ở `1F`):** Khi vào `20001 1F` (`100010001` tự hoàn thành `DUN` và tự nhận `100010002` cần `ARA DF=4001`), màn chơi **`1F`** vẫn hiện chấm/bàn tay **`Investigate` (`調べる`)** ngay khoảng trống Flow 2 `00004001_QuestArea` và kích hoạt thẳng `100010002` ngay tại tầng 1 thay vì phải xuống tầng **`5F`**.
2. **Triệu chứng #2 (Gyazo #2 — chấm `Investigate` ma ở `5F`):** Sau khi hoàn thành xong `100010002` & `100010003` (đang ở `100010004` hoặc không có quest `4001` nào), quay lại `20001 5F` (hoặc ngay trên `5F` sau khi hoàn thành) vẫn hiện bàn tay **`Investigate`** ở đúng khoảng trống Flow 2 `00004001_QuestArea`; bấm vào **không có phản hồi gì** (ghost prompt).

### 1.2 Nguyên nhân Gốc Đã Xác minh 100% (`[Xác minh OG]`)
1. **Sai giao thức ẩn `QuestArea` của Server:** Hiện tại `DungeonAndVillageService.CreateDungeonFloor` (`L634–635`) và `RefreshActiveDungeonQuestAreasLocked` (`L565–566`) khi muốn "tắt" một `QuestArea` vẫn **giữ nguyên phần tử `GimmickSpotData` trong `DGN.GIM`** và chỉ đánh dấu `STA = 1, KILL = 1`. Tuy nhiên binary client OG (`exportAOJP.c`) **hoàn toàn bỏ qua `STA` và `KILL`** đối với `QuestArea` (`GetGimmickSpot_Pos`, `SetSpawnerNO`, `IsSpawnOK`) — client chỉ xét **`spot` có tồn tại trong `DGN.GIM` hay không**!
   - Vì `POS = 4001` vẫn có mặt trong `DGN.GIM` ở `1F` (dù `STA=1, KILL=1`), client vẫn gán `bUse = 1`, `IsSpawnOK == 1`, `UpdateLatestQuest` vẫn gán `questDf = 100010002` vào `4001` → kích hoạt sớm ở `1F` (Gyazo #1)!
   - Vì `POS = 4001` vẫn có mặt trong `DGN.GIM` ở `5F` sau khi xong `100010002`, client vẫn spawn `Game_Gimmick_QuestArea` nên hiện bàn tay `Investigate`, nhưng `GetQuestDFList()` trả `null` nên bấm không chạy gì (Gyazo #2)!
2. **Hardcode `4001` & Lọc `FloorQuestGate` theo Anchor thay vì theo Quest:**
   - Dòng hardcode `if (prefabPos == 4001 && floorNo != 5) return false;` (`DungeonAndVillageService.cs:529`) làm gãy ngầm nhánh anh em `100001` (*煌めく小山*) `800022019` (cần `4001` ở **`30F`** Flow 10).
   - Đoạn `floorGates.FirstOrDefault(g => g.FloorNo == floorNo)` (`L538`) chỉ lấy **1** quest đầu tiên cho cả `(DungeonId, PrefabAnchorPos)` → làm hỏng các hầm ngục nhiều quest dùng chung cùng 1 `(DungeonId, PrefabAnchorPos, FloorNo)` (như `10001 5F` dùng chung `4001` cho `100004004`, `100047004`, `100044003`; `10002` dùng chung `800014000` cho 4 sự kiện `EV=14/31/59/69`) và chặn luôn quest ungated (`100048002` ở `70002` dùng chung `100034002` với `100042002`).

### 1.3 Quyết định Người dùng Đã Khóa (`Q-A + F-A`)
- **Phạm vi (`Q-A`):**
  1. **Omit triệt để** mọi `QuestArea` không hoạt động khỏi `DGN.GIM` trong hầm ngục `PartsProcedural` (thay vì phát `STA=1, KILL=1`).
  2. Lưu bộ nhớ đệm các neo `QuestArea` thô của từng tầng (`DungeonFloorQuestAreaAnchors`) trong `PlayerStateStore` để `EnterDungeonFloor` / `Reload` có thể **bơm động (`inject`)** hoặc **gỡ bỏ (`remove`)** `QuestArea` ngay khi trạng thái quest đổi trong cùng tầng (ví dụ `DUN → ARA` trên `10002 1F` hay sau khi hoàn thành `100010002` ở `20001 5F`).
  3. Kiểm tra `IsDungeonQuestAllowedOnFloor` ngay trong `ActivateDungeonGimmick` và làm mới `floorPayload.GIM` sau khi cập nhật quest.
  4. Xóa bỏ dòng hardcode `if (prefabPos == 4001 && floorNo != 5) return false;` và thay bằng quy tắc **per-quest `FloorQuestGate`** hoàn toàn data-driven trong `config/table/DungeonAnchorAlias.csv` phủ đủ **8 hầm ngục `PartsProcedural` anh em** (`20001`, `10001`, `100001`, `50001`, `60002`, `70002`, `10002`, `8020001`).
- **Nhóm Quest `"奥地"` (`F-A`):** Giữ `100028003` (`20001`) và `100027004` (`50001`) **không khóa tầng (ungated)** — không thêm dòng `FloorQuestGate` cho 2 quest này — để chúng hợp lệ trên mọi tầng Flow 1 / Flow 8 có chứa prefab tương ứng (`10F/20F/30F/35F[/40F]`) và tự nhiên vắng mặt trên `1F/5F` (vì Flow 2 không có prefab đó).
- **Out-of-Scope:** Không sửa APK, không sửa AssetBundle, không sửa `localization/`, không chạm `config/table/GachaBanner.csv` hay 4 file được bảo vệ, không đóng gói `v1.0.5`, không `git commit` / `git push`.

---

## 2. Verified Client-Server Flow & Exact Binary Proof (`[Xác minh OG]`)

### 2.1 Chuỗi Gọi Client Binary (`E:\ProjectAO\GhỉraExport\exportAOJP.c`)

```mermaid
flowchart LR
    A["floor/Create (PI.GIM raw)"] --> B["Server: Cache qaAnchors<br/>Omit inactive QA from DGN.GIM"]
    B --> C["floor/Enter & floor/Reload<br/>RefreshActiveDungeonQuestAreasLocked"]
    C --> D["Client: UpdateAllSpawner<br/>SetLatestGimmickSpot(DGN.GIM)"]
    D --> E{"POS in DGN.GIM?"}
    E -- "Có (Active + Đúng Tầng)" --> F["SetSpawnerNO: bUse=1, no=spot.NO<br/>IsSpawnOK=1 → Spawn QuestArea<br/>UpdateLatestQuest → Gắn QuestDF"]
    E -- "Không (Omitted)" --> G["GetGimmickSpot_No = null<br/>IsSpawnOK=0 → UpdateAllSpawner gọi Kill()<br/>0 ghost prompt / 0 trigger sớm!"]
```

| Hàm Client (`exportAOJP.c`) | Dòng | Hành vi OG Đã Xác minh | Hệ quả Thiết kế Server |
|---|---:|---|---|
| `Game_Spawner_Manager__GetGimmickSpot_Pos` | `L3720911–3720970` | Duyệt danh sách `GimmickSpot` và trả về phần tử đầu tiên khớp `spot.POS == param_2` (`*(int *)(iVar3 + 0xc) == param_2`). **KHÔNG đọc `STA` hay `KILL`.** | Chỉ cần `POS` nằm trong `DGN.GIM` thì client coi là đang tồn tại! |
| `Game_Spawner_Manager__UpdateLatestQuest` | `L3717747–3718048` (`ARA`: `L3717935–3717983`) | Với mọi quest `Ordering` có `TYPE == 0x1394` (`5012 Place`) và `ARA.Length > 0`, gọi `GetGimmickSpot_Pos(ara.DF)` và gắn `q.DF` vào spawner nếu tìm thấy spot. | Nếu server gửi `4001` trên `1F` (kể cả `STA=1, KILL=1`), client vẫn gắn `100010002` vào `4001` trên `1F` → **Gyazo #1**. |
| `Game_Spawner_Manager__SetSpawnerNO` | `L3719919–3720144` (`Gimmick/QA`: `L3720115–3720141`) | Gọi `GetGimmickSpot_Pos(spawner.pos)`: nếu tìm thấy, set `bUse = 1` và `spawner.no = spot.NO`. **Bỏ qua `STA`/`KILL`.** | `STA=1, KILL=1` không hề ngăn spawner được đánh dấu `bUse=1`. |
| `Game_Spawner_Manager__IsSpawnOK` | `L3715764–3715800` | Với `Gimmick`/`QuestArea`, gọi `GetGimmickSpot_No(no)`. Trả `1` nếu tìm thấy spot (`piVar2 != null`), trả `0` nếu `null` (đối chiếu cả `CheckSpawn` `L3719615–3719814`, `L3719782–3719797`). | **Omit hoàn toàn** khỏi `DGN.GIM` là cách duy nhất chuẩn OG để `IsSpawnOK == 0`. |
| `Game_Spawner_Manager__UpdateAllSpawner` | `L3722068–3722187` (`Kill`: `L3722132–3722177`) | Cập nhật `SetLatestGimmickSpot` → `UpdateLatestQuest` → duyệt mọi spawner đang hoạt động: nếu `IsSpawnOK == 0`, gọi trực tiếp `spawner.Kill()` để hủy collider/icon. | Khi `floor/Reload` (sau `quest2/Achieve`) hoặc `floor/Enter` trả `DGN.GIM` không còn `4001`, client tự `Kill()` spawner → **hết triệt để Gyazo #2**. |
| `Game_Chara_MA_Player_SubQuestArea__Update` | `L3966915–3967199` (`L3966961`) | Khi người chơi bấm bàn tay `Investigate`, gọi `Game_Gimmick_QuestArea__GetQuestDFList()`. Nếu danh sách rỗng/`null`, bỏ qua im lặng (no-op). | Giải thích 100% vì sao bấm vào bàn tay ma ở `5F` (Gyazo #2) không có phản ứng gì! |

### 2.2 Exact HTTP Routes & Wire Schema (Không Đổi Schema 0-Based)
Toàn bộ thay đổi chỉ nằm ở logic tạo/lọc mảng `DGN.GIM` (kiểu `GimmickSpotData[]`) và kiểm tra tầng trên server; **không thay đổi bất kỳ MessagePack key 0-based nào**:
- `POST /aoserver/nat/api/explore/dungeon/floor/Create` (`DungeonFloorCreateRequest` → `ResponseDataCommon`)
- `POST /aoserver/nat/api/explore/dungeon/floor/Enter` (`DungeonFloorRequest` → `DungeonFieldDataResponse`)
- `POST /aoserver/nat/api/explore/dungeon/floor/Reload` (`DungeonFloorRequest` → `DungeonFieldDataResponse`, dùng chung handler `HandleDungeonFloorEnter` → `EnterDungeonFloor` tại `FieldAndDungeonEndpoints.cs:733–734`)
- `POST /aoserver/nat/api/explore/dungeon/gimmick/Activate` (`GimmickActivateRequest` → `GimmickActivateResponse`)
- `POST /aoserver/nat/api/explore/dungeon/quest2/Achieve` (`QuestAchieveRequest` → `ResponseDataCommon`, sau đó client gọi `floor/Reload`)

### 2.3 Đối chiếu Bản đồ Flow (`master/dungeonInfo.json` + EN OBB) & `master/quest.json` trên Toàn bộ 8 Hầm ngục `PartsProcedural`

| `DungeonID` | Tên & `ReturnArea` | `iFlowIdList` (`master/dungeonInfo.json`) | Quest `ARA` & Neo Prefab EN OBB | Quy tắc `FloorQuestGate` & Ghi chú Chống Softlock |
|---:|---|---|---|---|
| **`20001`** | *茨の結界 / Ward of Brambles* (`MaxF=35`, `Area=2`) | `1F=F2, 5F=F2, 10F=F1, 20F=F1, 30F=F8, 35F=F8` | • `100010002` (`4001`) — Flow 2 (`1F` & `5F`)<br>• `100028003` (`100028003`) — Flow 1/8 (`"奥地"`)<br>• `100045003` (`100028003`) — Ch.45 `30F`<br>• `100045005` (`100028003`) — Ch.45 `35F` | • Gate: `100010002 → 5F`, `100045003 → 30F`, `100045005 → 35F`.<br>• **`F-A`:** `100028003` ungated (hợp lệ trên `10F/20F/30F/35F`, vắng trên `1F/5F`). |
| **`10001`** | *ゴブリンの巣穴* (`MaxF=35`, `Area=1`) | `1F=F4, 2F=F5, 5F=F2, 10F=F1, 15F=F2, 20F=F1, 30F/35F=F8` | • `100004004` (`4001`), `100047004` (`4001`), `100044003` (alias `4001`) — Flow 2 (`5F` & `15F`) | • Gate cả 3 về **`5F`** (chặn `15F`).<br>• **Chống softlock (`100044003`):** EN OBB `10F` Flow 1 **không có** `QuestArea`, nên alias `4001` bắt buộc giữ ở `5F` Flow 2. |
| **`100001`** | *煌めく小山* (`MaxF=50`, `Area=10`) | `1–4F=F3, 5F=F2, 10F/20F/35F/40F=F1, 30F=F10, 50F=F8` | • `100005005` (`4001`) — `5F` Flow 2<br>• `800022019` (`4001`) — `30F` Flow 10<br>• `100031002` (`4002`) — `30F` Flow 10 (`最下層`)<br>• Flow 3 `100028003` dư thừa | • Gate: `100005005 → 5F`, `800022019 → 30F` (**mở khóa sau khi xóa hardcode `4001 != 5`**), `100031002 → 30F` (omit ở `5F/10F/20F/50F`).<br>• Flow 3 `100028003` luôn bị omit vì không khớp `ReturnArea=10`. |
| **`50001`** | *海底神殿アエス・レギア* (`MaxF=40`, `Area=5`) | `1F=F2, 5F=F2, 10F/20F=F1, 30F/35F/40F=F8` | • `100020002` (`607001`), `100020004` (`607002`) — Flow 2 (`1F` & `5F`)<br>• `100027004` (`100027004`, `"奥地"`) — Flow 1/8<br>• `100050001/002/003` (neo riêng `35F/36F/40F`) | • Gate: `100020002 → 1F`, `100020004 → 5F`.<br>• **`F-A`:** `100027004` ungated (hợp lệ trên `10F/20F/30F/35F/40F`). |
| **`60002`** | *ころりん穴* (`MaxF=30`, `Area=6`) | `1F=F2, 2–5F=F3, 10F/20F=F1, 30F=F8` | • `100034002` (`100034002`) — `1F`<br>• `100034004` (`100034004`) — `10F` | • Gate: `100034002 → 1F`, `100034004 → 10F`. |
| **`70002`** | *グラキア＝カテナ* (`MaxF=35`, `Area=7`) | `1F=F2, 5F=F2, 10F=F1, 20F=F4, 30F/35F=F8` | • `100042002` (alias `100034002`) — `10F`<br>• `200040003` (alias `100034004`) — `1F`<br>• `100048002` (`ARA=100042002` → alias `100034002`) | • Gate: `100042002 → 10F`, `200040003 → 1F`.<br>• **Chống softlock (`100048002`):** EN OBB `35F` Flow 8 **không có** `QuestArea`, nên giữ `100048002` **ungated** (nhờ cơ chế kiểm tra per-quest mới không còn bị `100042002` chặn!). |
| **`10002`** | *花の妖精郷* (`MaxF=5`, `Area=1`) | `1F=F1, 2F=F2, 3F=F3, 4F=F4, 5F=F5` | • `800014000` dùng chung cho `EV=14` (đã có `3` dòng) + 3 đợt rerun `EV=31, 59, 69` (`007/009/012` tại `1F/3F/5F`) | • Giữ nguyên `3` dòng `EV=14` + thêm `9` dòng cho `EV=31, 59, 69`. Kiểm chứng cả luồng tự bơm `800014006 → 800014007` ngay trong `1F`. |
| **`8020001`** | *ゆがみの魔窟* (`MaxF=5`, `Area=102`) | `1–4F=F3, 5F=F8` | • Prefab `5F` Flow 8 chứa 3 neo thừa (`4001`, `100027004`, `100028003`) | • Không cần thêm dòng CSV — quy tắc omit tự loại bỏ sạch cả 3 neo thừa khỏi `5F DGN.GIM`. |

---

## 3. Exact Server & CSV Implementation Specification

### 3.1 `src/AOOfflineServer/Game/PlayerStateStore.cs`
- Thêm bộ nhớ đệm lưu danh sách neo `QuestArea` thô của từng tầng (ngay cạnh `DungeonGimmickPos` tại `L52`):
  ```csharp
  internal ConcurrentDictionary<(long PlayerId, int DungeonId, int FloorNo), List<(int Pos, int Cnt)>> DungeonFloorQuestAreaAnchors { get; } = new();
  ```
- Dọn sạch tại **2 vị trí** (tránh rò rỉ bộ nhớ / dữ liệu cũ sau reset):
  1. `EvictPlayerState(long playerId)` (`L117–135`):
     ```csharp
     foreach (var k in DungeonFloorQuestAreaAnchors.Keys.Where(x => x.PlayerId == playerId).ToList())
         DungeonFloorQuestAreaAnchors.TryRemove(k, out _);
     ```
  2. `ResetAll()` (`L616–622`, cạnh `DungeonFloorCache.Clear()` và `DungeonGimmickPos.Clear()`):
     ```csharp
     DungeonFloorQuestAreaAnchors.Clear();
     ```

### 3.2 `src/AOOfflineServer/Game/Services/DungeonAndVillageService.cs`
1. **Thêm helper per-quest `IsDungeonQuestAllowedOnFloor`:**
   ```csharp
   internal bool IsDungeonQuestAllowedOnFloor(int dungeonId, int prefabPos, int questDf, int floorNo)
   {
       var gates = _store.Config.DungeonAnchorAliases
           .Where(a => a.Kind == AoDungeonAnchorKind.FloorQuestGate
               && a.DungeonId == dungeonId
               && a.PrefabAnchorPos == prefabPos
               && a.LogicalPos == questDf)
           .ToList();
       if (gates.Count == 0) return true; // Ungated (e.g. F-A 100028003/100027004, 100048002)
       return gates.Any(g => g.FloorNo == 0 || g.FloorNo == floorNo);
   }
   ```
   - **Điểm then chốt:** So khớp chính xác `a.LogicalPos == questDf`. Nhờ vậy:
     - Nhiều quest cùng chia sẻ `(dungeonId, prefabPos, floorNo)` (như `10001 5F 4001` hay `10002 1F/3F/5F 800014000`) đều được đánh giá độc lập.
     - Quest ungated (`100048002` trên `70002` dùng chung `100034002` với `100042002`, hay `100028003` trên `20001` dùng chung `100028003` với `100045003/005`) luôn trả `true` mà không bị dòng `FloorQuestGate` của quest khác chặn oan!

2. **Viết lại `HasActiveDungeonQuestAreaLocked` (`L520–549`):**
   - **XÓA BỎ** `if (prefabPos == 4001 && floorNo != 5) return false;`.
   - **XÓA BỎ** nhánh short-circuit `floorGates.FirstOrDefault(...)` cấp anchor cũ.
   - Đánh giá thống nhất cho từng quest `q` đang `AoQuestState.Ordering` có `q.ARA is { Length: > 0 }`:
     - Có ít nhất 1 điều kiện `a` trong `q.ARA` thỏa `a.NOW < a.BDR && (a.DF == prefabPos || ResolveDungeonAnchorAlias(dungeonId, a.DF, AoDungeonAnchorKind.QuestArea) == prefabPos)`;
     - Thỏa `IsDungeonQuestAllowedOnFloor(dungeonId, prefabPos, q.DF, floorNo)`;
     - Và khớp MasterData `catalog.QuestsByDf.TryGetValue(q.DF, out var mq)` với `mq.Ara.Any(ma => (ma.Df == prefabPos || ResolveDungeonAnchorAlias(dungeonId, ma.Df, AoDungeonAnchorKind.QuestArea) == prefabPos) && (ma.Area == 0 || ma.Area == dCfg.ReturnArea))`.

3. **Cập nhật `CreateDungeonFloor` (`L626–639`):**
   - Trước vòng lặp `req?.PI?.GIM`, dọn sạch các khóa `DungeonGimmickPos` cũ của `(acc.Id, did, flr, *)` (tránh `NO -> POS` cũ còn sót lại khi tạo lại cùng tầng với số phần tử `GIM` ít hơn):
     ```csharp
     foreach (var k in _store.DungeonGimmickPos.Keys
         .Where(x => x.PlayerId == acc.Id && x.DungeonId == did && x.FloorNo == flr).ToList())
         _store.DungeonGimmickPos.TryRemove(k, out _);
     ```
   - Thu thập toàn bộ neo `QuestArea` thô từ `req?.PI?.GIM`:
     ```csharp
     var qaAnchors = new List<(int Pos, int Cnt)>();
     ```
     Trong vòng lặp `foreach (var g in req?.PI?.GIM ?? [])`:
     - `var cnt = Math.Max(1, g.CNT);`
     - `var isQa = IsDungeonQuestAreaPos(g.POS);`
     - Nếu `isQa`, ghi nhận `qaAnchors.Add((g.POS, cnt));` (trước khi quyết định bỏ qua).
     - Tính `var isQaActive = isQa && HasActiveDungeonQuestAreaLocked(s, dCfg, did, flr, g.POS, catalog);`
     - **Nếu `isQa && !isQaActive`: `continue;`** (bỏ hẳn khỏi `gim`, KHÔNG tăng `idx`, KHÔNG ghi `DungeonGimmickPos`!).
     - Các gimmick còn lại (`QuestArea` đang hoạt động → `DF = g.POS, STA = 0, KILL = 0`; gimmick thường `POS < 4000` → `DF = 1, STA = 0, KILL = 0`) giữ nguyên logic cũ và ghi `_store.DungeonGimmickPos[(acc.Id, did, flr, idx)] = g.POS; idx++;`.
   - Lưu bộ nhớ đệm neo thô của tầng: `_store.DungeonFloorQuestAreaAnchors[(acc.Id, did, flr)] = qaAnchors;` (ghi đè sạch kể cả khi `qaAnchors` rỗng).

4. **Viết lại `RefreshActiveDungeonQuestAreasLocked` (`L551–568`):**
   - Đổi chữ ký nhận thêm `long playerId` (`RefreshActiveDungeonQuestAreasLocked(long playerId, PlayerGameState s, DungeonConfigRow dCfg, int dungeonId, int floorNo, FieldDataPayload payload)`).
   - **CẢNH BÁO BẪY QUAN TRỌNG:** Chỉ `if (dCfg.Kind == AoDungeonKind.FieldDungeon) return;` — **TUYỆT ĐỐI KHÔNG** `return` sớm khi `payload.GIM.Length == 0`! (Vì khi tầng chỉ có `QuestArea` bị omit lúc `CreateDungeonFloor` như `10002 1F` trước khi `800014006` hoàn thành, `payload.GIM` đang rỗng `[]`, nhưng `EnterDungeonFloor` cần bơm `800014000` từ `DungeonFloorQuestAreaAnchors`!)
   - Chi tiết xử lý:
     1. `var gimList = (payload.GIM ?? []).ToList(); var changed = false;`
     2. **Lọc bỏ & chuẩn hóa phần tử hiện có** (duyệt ngược `for (var i = gimList.Count - 1; i >= 0; i--)`):
        - Bỏ qua gimmick thường `!IsDungeonQuestAreaPos(g.POS)` (giữ nguyên `STA`/`KILL` của đá vỡ).
        - Kiểm tra `var active = HasActiveDungeonQuestAreaLocked(s, dCfg, dungeonId, floorNo, g.POS, catalog);`
        - Nếu `!active`: xóa khỏi `gimList`, xóa `_store.DungeonGimmickPos.TryRemove((playerId, dungeonId, floorNo, g.NO), out _)`, `changed = true`.
        - Nếu `active`: chuẩn hóa `g.DF = g.POS; g.STA = 0; g.KILL = 0;`.
     3. **Bơm động (`inject`) các `QuestArea` vừa trở thành hoạt động** từ `_store.DungeonFloorQuestAreaAnchors.TryGetValue((playerId, dungeonId, floorNo), out var qaAnchors)`:
        - Với mỗi `(pos, cnt)` trong `qaAnchors`:
          - Nếu `!HasActiveDungeonQuestAreaLocked(s, dCfg, dungeonId, floorNo, pos, catalog)` → bỏ qua.
          - Đếm `var existing = gimList.Count(x => x.POS == pos);`
          - Nếu `existing < cnt`: tính `var nextNo = gimList.Count > 0 ? gimList.Max(x => x.NO) + 1 : 1;`, thêm `cnt - existing` phần tử `new GimmickSpotData { NO = nextNo, POS = pos, DF = pos, STA = 0, KILL = 0 }`, ghi `_store.DungeonGimmickPos[(playerId, dungeonId, floorNo, nextNo)] = pos;`, `nextNo++`, `changed = true`.
     4. Nếu `changed`: `payload.GIM = [.. gimList];`.
   - Cập nhật caller tại `EnterDungeonFloor` (`L900`) truyền thêm `acc.Id`.

5. **Cập nhật `ActivateDungeonGimmick` (`L998–1095`):**
   - Trong vòng lặp `foreach (var q in s.Quests.ToList())` (`L1029`): sau khi xác định `matchDf` và `areaMatches`, **thêm guard tầng bắt buộc**:
     ```csharp
     if (!IsDungeonQuestAllowedOnFloor(did, matchDf, q.DF, flr)) continue;
     ```
     *(Chặn triệt để cả các lời gọi `gimmick/Activate` truyền trực tiếp `GI = 4001` từ sai tầng!)*
   - Sau khối `if (isMatchingQuestArea) { ... }` (khi đã cập nhật/hoàn thành quest xong): nếu `dCfg is not null && floorPayload is not null`, gọi:
     ```csharp
     RefreshActiveDungeonQuestAreasLocked(acc.Id, s, dCfg, did, flr, floorPayload);
     ```
     - Nhờ đó: `QuestArea` vừa kích hoạt xong sẽ **bị gỡ ngay khỏi `floorPayload.GIM` và `DungeonGimmickPos`** (thay vì nằm lại với `STA=1, KILL=1`), trong khi gimmick thường `POS < 4000` giữ nguyên `STA=1, KILL=1` và `FieldDungeon` tự động được bỏ qua.

### 3.3 Chính xác 24 Dòng `FloorQuestGate` Mới trong `config/table/DungeonAnchorAlias.csv`
Giữ nguyên **23 dòng hiện có** (UTF-8 with BOM, 2 dòng header, `0` trùng lặp) và bổ sung chính xác **24 dòng** sau (tổng **`47` dòng hoạt động**):

| # | `DungeonID` | `LogicalPOS` (QuestDF) | `PrefabAnchorPOS` | `Kind` | `FloorNo` | Ghi chú đối chiếu OG / EN OBB |
|---:|---:|---:|---:|---|---:|---|
| 1 | `20001` | `100010002` | `4001` | `FloorQuestGate` | `5` | Ch.10 *Ward of Brambles*: chỉ mở `4001` tại `5F` Flow 2 (chặn `1F` Flow 2 — Sheet No.11) |
| 2 | `20001` | `100045003` | `100028003` | `FloorQuestGate` | `30` | Ch.45 Main 3: `100028003_QuestArea` chỉ mở tại `30F` Flow 8 |
| 3 | `20001` | `100045005` | `100028003` | `FloorQuestGate` | `35` | Ch.45 Main 5: `100028003_QuestArea` chỉ mở tại `35F` Flow 8 |
| 4 | `10001` | `100004004` | `4001` | `FloorQuestGate` | `5` | Ch.4 Main 4: `4001` chỉ mở tại `5F` Flow 2 (chặn `15F` Flow 2) |
| 5 | `10001` | `100047004` | `4001` | `FloorQuestGate` | `5` | Ch.47 Main 4: `4001` chỉ mở tại `5F` Flow 2 (chặn `15F` Flow 2) |
| 6 | `10001` | `100044003` | `4001` | `FloorQuestGate` | `5` | Ch.44 Main 3 (alias `4001`): giữ ở `5F` Flow 2 (chặn `15F`; EN OBB `10F` Flow 1 không có QuestArea) |
| 7 | `100001` | `100005005` | `4001` | `FloorQuestGate` | `5` | Ch.5 Main 5: `4001` chỉ mở tại `5F` Flow 2 |
| 8 | `100001` | `800022019` | `4001` | `FloorQuestGate` | `30` | EV=22 Dragon: `4001` mở tại `30F` Flow 10 (gỡ bỏ hardcode `4001 != 5`) |
| 9 | `100001` | `100031002` | `4002` | `FloorQuestGate` | `30` | Ch.31 Main 2 (`最下層`): `4002` chỉ mở tại `30F` Flow 10 (chặn `5F/10F/20F/50F`) |
| 10 | `50001` | `100020002` | `607001` | `FloorQuestGate` | `1` | Ch.20 Main 2: `607001` chỉ mở tại `1F` Flow 2 (chặn `5F` Flow 2) |
| 11 | `50001` | `100020004` | `607002` | `FloorQuestGate` | `5` | Ch.20 Main 4: `607002` chỉ mở tại `5F` Flow 2 (chặn `1F` Flow 2) |
| 12 | `60002` | `100034002` | `100034002` | `FloorQuestGate` | `1` | Ch.34 Main 2: `100034002` chỉ mở tại `1F` Flow 2 |
| 13 | `60002` | `100034004` | `100034004` | `FloorQuestGate` | `10` | Ch.34 Main 4: `100034004` chỉ mở tại `10F` Flow 1 |
| 14 | `70002` | `100042002` | `100034002` | `FloorQuestGate` | `10` | Ch.42 Main 2 (alias `100034002`): chỉ mở tại `10F` Flow 1 (riêng `100048002` để ungated tránh softlock) |
| 15 | `70002` | `200040003` | `100034004` | `FloorQuestGate` | `1` | Side Ch.40 (alias `100034004`): chỉ mở tại `1F` Flow 2 |
| 16 | `10002` | `800031007` | `800014000` | `FloorQuestGate` | `1` | EV=31 Rerun Hoa Tiên 10002 `1F`: `800014000` cho `800031007` |
| 17 | `10002` | `800031009` | `800014000` | `FloorQuestGate` | `3` | EV=31 Rerun Hoa Tiên 10002 `3F`: `800014000` cho `800031009` |
| 18 | `10002` | `800031012` | `800014000` | `FloorQuestGate` | `5` | EV=31 Rerun Hoa Tiên 10002 `5F`: `800014000` cho `800031012` |
| 19 | `10002` | `800059007` | `800014000` | `FloorQuestGate` | `1` | EV=59 Rerun Hoa Tiên 10002 `1F`: `800014000` cho `800059007` |
| 20 | `10002` | `800059009` | `800014000` | `FloorQuestGate` | `3` | EV=59 Rerun Hoa Tiên 10002 `3F`: `800014000` cho `800059009` |
| 21 | `10002` | `800059012` | `800014000` | `FloorQuestGate` | `5` | EV=59 Rerun Hoa Tiên 10002 `5F`: `800014000` cho `800059012` |
| 22 | `10002` | `800069007` | `800014000` | `FloorQuestGate` | `1` | EV=69 Rerun Hoa Tiên 10002 `1F`: `800014000` cho `800069007` |
| 23 | `10002` | `800069009` | `800014000` | `FloorQuestGate` | `3` | EV=69 Rerun Hoa Tiên 10002 `3F`: `800014000` cho `800069009` |
| 24 | `10002` | `800069012` | `800014000` | `FloorQuestGate` | `5` | EV=69 Rerun Hoa Tiên 10002 `5F`: `800014000` cho `800069012` |

*(Kiểm chứng toàn bộ 24 dòng: `0` trùng với 23 dòng hiện có, `0` trùng nội bộ, 100% `LogicalPOS` tồn tại trong `master/quest.json` và `ARA.DF` khớp trực tiếp hoặc qua alias `QuestArea` tương ứng với `PrefabAnchorPOS`.)*

### 3.4 Cập nhật Kiểm thử `SmokeTest`
- **`Suite11_Phase3ACoreAndArea2.cs:258`:** Đổi kỳ vọng cũ `d20001F1.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.STA == 1` → **`d20001F1.API?.DGN?.GIM.All(g => g.POS != 4001) == true`** (xác nhận omit hoàn toàn).
- **`Suite13_Phase3AcceptanceAudit.cs`:**
  - `L134`: `(100020002, 50001, 5, 607001)` → **`(100020002, 50001, 1, 607001)`** (đúng tầng `1F`).
  - `L136`: `(100027004, 50001, 5, 100027004)` → **`(100027004, 50001, 10, 100027004)`** (khớp Flow 1 thực tế `10F`; `F-A` ungated).
  - `L143`: `(100034004, 60002, 1, 100034004)` → **`(100034004, 60002, 10, 100034004)`** (đúng tầng `10F`).
  - `L150`: `(100042002, 70002, 1, 100034002, null)` → **`(100042002, 70002, 10, 100034002, null)`** (đúng tầng `10F`; lưu ý `L151` `100048002` ở `1F` tiếp tục PASS vì ungated).
  - `L164`: Đổi kỳ vọng `OFF` từ `if (gOff is not { STA: 1, KILL: 1 })` → **`if (gOff is not null)`** (xác nhận omit hoàn toàn khi không có quest).
- **`Suite15_Phase4EventAndRanking.cs:187`:** Siết chặt `f3QaOffDuring007` thành **`f3EnterDuring007.API?.DGN?.GIM?.All(g => g.POS != 800014000) == true`** (bỏ nhánh `|| g.STA == 1`).
- **Tạo mới `Suite24_DungeonQuestAreaFloorGateAudit.cs`** (và đăng ký trong `tests/AOOfflineServer.SmokeTest/Program.cs`): bao phủ đầy đủ `AC-01..AC-07`.

---

## 4. Client Caller, Buffer, Cache & Sibling-Branch Audit

1. **Client `DGN.GIM = []` (Mảng rỗng vs `null`):** `DGN.GIM` luôn là mảng non-null (`[]` khi trống), `Game_Spawner_Manager__SetLatestGimmickSpot` duyệt `Length` an toàn không NRE.
2. **Không ảnh hưởng `FieldDungeon` (nhánh anh em):** `BuildFieldDungeonPayloadLocked` (`DungeonAndVillageService.cs:456–461`) đã omit `typeId == 12` (`if (!activeQuestAreaSpots.Contains(posId)) continue;`), và `RefreshActiveDungeonQuestAreasLocked` chủ động bỏ qua `AoDungeonKind.FieldDungeon`.
3. **Không ảnh hưởng Gimmick thường (`POS < 4000`, đá vỡ/rương):** Chỉ `IsDungeonQuestAreaPos(pos)` (`pos >= 4000`) bị omit/refresh; đá vỡ vẫn giữ `DF=1, STA=0, KILL=0` lúc tạo và `STA=1, KILL=1` sau khi đập trong `ActivateDungeonGimmick`.
4. **Không ảnh hưởng Field Area 2 `15004` (`100010004`):** Field (`FieldService.cs`) đã omit inactive QuestArea & áp dụng area scoping từ Wave 4; không thay đổi Field.
5. **Không ảnh hưởng APK / AssetBundle / Localization / `GachaBanner.csv`:** `0` sửa đổi client asset/bundle; vẫn kiểm tra **Relaunch #2** trên MuMu để xác nhận `HomeEnter` & reload dungeon ổn định khi giữ nguyên cache/prefs.

---

## 5. OG Data Provenance Matrix (`[Xác minh OG]` vs `[Thiếu Data OG / Server-Only]`)

| Hạng mục | Nhãn Nguồn | Bằng chứng / Trích dẫn |
|---|---|---|
| Client bỏ qua `STA`/`KILL` của `QuestArea`, chỉ kiểm sự tồn tại trong `DGN.GIM` và gọi `Kill()` khi `IsSpawnOK == 0` | **`[Xác minh OG]`** | `exportAOJP.c`: `GetGimmickSpot_Pos` (`L3720911–3720970`), `UpdateLatestQuest` (`L3717747–3718048`), `SetSpawnerNO` (`L3719919–3720144`), `IsSpawnOK` (`L3715764–3715800`), `CheckSpawn` (`L3719615–3719814`), `UpdateAllSpawner` (`L3722068–3722187`), `SubQuestArea__Update` (`L3966915–3967199`). |
| Bản đồ Flow từng tầng (`iFlowIdList`) của 8 hầm ngục `PartsProcedural` & `COND`/`ARA` của toàn bộ 24+ quest | **`[Xác minh OG]`** | `atelier_online_data_unpack/public/jp/export/master/dungeonInfo.json`, `master/quest.json`, EN OBB `Dungeon_*/Generator/` Flow assets (`10001 10F` Flow 1 & `70002 35F` Flow 8 không có `QuestArea`). |
| 2 quest mô tả `"奥地"` không ghi số tầng cụ thể: `100028003` (`20001`) & `100027004` (`50001`) | **`[Thiếu Data OG / Server-Only]`** | `master/quest.json` `COND_DESC` chỉ ghi `"茨の結界奥地"` / `"海底神殿アエス・レギア奥地"`. **User đã chốt `F-A`:** để ungated (hợp lệ trên mọi tầng Flow 1/8 có prefab `10F/20F/30F/35F[/40F]`, vắng trên `1F/5F`). |

---

## 6. Acceptance Criteria (`AC-01`..`AC-10`)

| ID | Hạng mục | Tiêu chí Nghiệm thu Cụ thể & Bắt buộc | Bằng chứng Cần Có (`Tester` → `QA`) |
|---|---|---|---|
| **AC-01** | **`20001 1F` Early-Trigger Fix (Gyazo #1)** | Khi `100010001` hoàn thành (`DUN`) và tự mở `100010002` trên `20001 1F`: `DGN.GIM` **omit hoàn toàn** `POS=4001` (`All(g => g.POS != 4001)`), `DungeonGimmickPos` không ghi `4001`, và gọi trực tiếp `ActivateDungeonGimmick(GI=4001)` trên `1F` **không** đẩy `100010002.ARA.NOW`. | `Suite24` + `Suite11:258` PASS. |
| **AC-02** | **`20001 5F` Active & Post-Clear Ghost Fix (Gyazo #2)** | Trên `20001 5F` khi `100010002` đang `Ordering`: `DGN.GIM` chứa `POS=4001` (`DF=4001, STA=0, KILL=0`). Hoàn thành `100010002` qua `quest2/Achieve` hoặc `gimmick/Activate` tự mở `100010003`; ngay sau đó `floor/Reload` hoặc `floor/Enter` lại `5F` **omit hoàn toàn `POS=4001`** (và `gimmick/Activate` cũng dọn `4001` ngay khỏi cache `floorPayload.GIM`). | `Suite24` PASS (test cả nhánh `quest2/Achieve + floor/Reload` lẫn nhánh `gimmick/Activate`). |
| **AC-03** | **Dynamic Same-Floor `DUN → ARA` Injection (`10002 1F`)** | Trên `10002 1F` khi `800014006` (`DUN`) đang `Ordering` (chưa mở `800014007`): `floor/Create` omit `800014000` (cho `payload.GIM` rỗng `[]`) nhưng lưu `800014000` vào `DungeonFloorQuestAreaAnchors`; ngay khi `floor/Enter` hoàn thành `800014006` & tự mở `800014007`, `RefreshActiveDungeonQuestAreasLocked` **bơm động** `POS=800014000` (`STA=0, KILL=0`) vào `DGN.GIM` và ghi `DungeonGimmickPos`; sau khi hoàn thành `800014007`, `floor/Reload` gỡ bỏ sạch `800014000`. | `Suite24` PASS (bắt buộc test trường hợp `Create` ra `GIM = []` rồi `Enter` bơm động thành `GIM.Length == 1`). |
| **AC-04** | **Multi-Quest Shared `(DungeonId, PrefabPos, FloorNo)`** | Nhiều quest dùng chung cùng 1 `(DungeonId, PrefabAnchorPos, FloorNo)` đều kích hoạt đúng tầng và bị omit ở sai tầng: (a) `10001 5F 4001` cho cả 3 quest `100004004`, `100047004`, `100044003` (bị omit trên `10001 15F`); (b) `10002 1F/3F/5F 800014000` cho đủ 4 sự kiện `EV=14, 31, 59, 69` (bị omit ở tầng sai `2F/4F` hoặc lệch tầng `1F↔3F↔5F`). | `Suite24` + `Suite15:187` PASS. |
| **AC-05** | **`100001` Hardcode Removal & Sibling Gates** | Trên `100001`: `100005005` (`4001`) chỉ mở `5F` (omit ở `30F`); `800022019` (`4001`) **hết bị chặn bởi hardcode cũ** và chỉ mở `30F` (omit ở `5F`); `100031002` (`4002`) chỉ mở `30F` (omit ở `5F/10F/20F/50F`); neo Flow 3 `100028003` luôn bị omit. | `Suite24` PASS. |
| **AC-06** | **Mixed Gated + Ungated (`F-A`) trên `20001` & `50001`** | Trên `20001`: `100045003` (`100028003`) chỉ mở `30F`, `100045005` (`100028003`) chỉ mở `35F`, còn `100028003` (`F-A`) mở trên mọi tầng Flow 1/8 (`10F/20F/30F/35F`). Trên `50001`: `100027004` (`F-A`) mở trên mọi tầng Flow 1/8 (`10F/20F/30F/35F/40F`). | `Suite24` PASS. |
| **AC-07** | **Sibling Gates, Ghost Elimination & Breakable Gimmick Safety** | `50001` (`100020002 = 1F` only, `100020004 = 5F` only); `60002` (`100034002 = 1F` only, `100034004 = 10F` only); `70002` (`100042002 = 10F` only, `200040003 = 1F` only, `100048002` ungated PASS ở `1F` & `10F`); `8020001 5F` omit đủ 3 neo thừa (`4001`, `100027004`, `100028003`); đá vỡ thường (`POS < 4000`) vẫn giữ nguyên `DF=1, STA=0→1` sau khi đập & không bị xóa. | `Suite24` + `Suite13` PASS. |
| **AC-08** | **Tier-1 Build & Full `SmokeTest`** | `dotnet build AOOfflineServer.sln --no-restore` đạt **`0` Warning / `0` Error**; toàn bộ `AOOfflineServer.SmokeTest` (`Suite01..Suite23` + `Suite24_DungeonQuestAreaFloorGateAudit.cs`) PASS **100%** (`FAIL=0, CatchAllCount=0`); `DungeonAnchorAlias.csv` có đủ 47 dòng hoạt động (23 cũ + 24 mới, UTF-8 BOM, 0 trùng). | Output `dotnet build` + full `SmokeTest` summary log. |
| **AC-09** | **Tier-2 Live MuMu 12 E2E (`Ward of Brambles 20001`)** | Trên DB clone cô lập: (1) Vào `20001 1F` khi `100010002` đang hoạt động → server log xác nhận omit `4001` & màn hình `1F` **không** có bàn tay `Investigate`; (2) Vào `20001 5F` khi `100010002` đang hoạt động → thấy `Investigate` / QuestArea hoạt động, kích hoạt hoàn thành `100010002` → tự nhận `100010003`; (3) Trên `20001 5F` sau khi xong (`100010004` hoạt động) đứng ngay khoảng trống Flow 2 → **0 bàn tay `Investigate` ma**. | Bộ PNG live MuMu (`01_20001_1f_no_prompt.png`, `02_20001_5f_active_prompt.png`, `03_20001_5f_postclear_no_ghost.png`) + server log `DGN.GIM`. |
| **AC-10** | **Adjacent Regression, Relaunch #2 & Protected Files** | Chuyển cảnh `Dungeon 20001 ↔ Field Area 2` (`15004` cho `100010004` vẫn hiện đúng trên Field Area 2), về Học viện `HomeEnter` + **Relaunch #2** (tắt hẳn & mở lại game giữ nguyên cache/prefs) sạch `0` lỗi; `ao_e2e.py audit` `EXIT=0`, `CatchAllCount=0`; 4 file bảo vệ giữ nguyên SHA-256; `config/table/GachaBanner.csv` nguyên vẹn `git diff` trống. | PNG Field Area 2 + Relaunch #2 + `audit` log + kiểm tra SHA-256 & `git status`. |

---

## Change History
- **`2027-01-01` (`v1.0` — `Approved`):** Khóa chính thức đặc tả Sheet No.11 (`Q-A + F-A`), đối chiếu binary `exportAOJP.c` (`GetGimmickSpot_Pos`, `UpdateLatestQuest`, `SetSpawnerNO`, `IsSpawnOK`, `CheckSpawn`, `UpdateAllSpawner`, `SubQuestArea__Update`), `master/dungeonInfo.json`, `master/quest.json`, xác minh 24 dòng `FloorQuestGate` mới không trùng/lệch, cảnh báo bẫy `payload.GIM.Length == 0` khi inject động, và lập `AC-01..AC-10`.
