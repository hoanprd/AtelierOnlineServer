# GDD — Treasure Hunt (`トレジャー`) Full OG Audit, 4 Core Bugfixes (`R1`) & Duration Tier Design

- **Status:** `Approved` *(Đã chốt toàn bộ: Lỗi #1–#3 + **`R1`** cho Lỗi #4 + **`D1 = T-C`** + **`D2 = A1-all + A2 + A3`** + **`D4 = Preserve Legacy Hunts`**)*
- **Version:** `v1.1`
- **Scale:** `M`
- **Owner:** `prd-online-gd`
- **Target Release:** `v1.0.4` (local branch `Develop`, chưa đóng gói / commit / push cho đến khi User yêu cầu)
- **Date:** `2027-01-01`
- **Related Docs:** [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md), [docs/session_report.md](file:///e:/PostGitHub/AOPrivateServer/docs/session_report.md) (§55–§56), [docs/feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md), [docs/gdd/community_bugfix_wave2.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/community_bugfix_wave2.md)

---

## 1. Problem / Feature Summary & Scope

### 1.1 Mục tiêu Đợt Nâng cấp (`v1.0.4` — Treasure Hunt)
Giải quyết triệt để **4 lỗi cốt lõi** trong tính năng **Treasure Hunt (`トレジャー`)**, giải mã thắc mắc của cộng đồng về việc *"tất cả mục hunt đều yêu cầu 10 phút"* kèm **thiết kế bảng phân bậc thời gian (tùy chọn mở rộng đến `8 tiếng`)**, và rà soát toàn diện (`Deep Audit`) đối chiếu 1:1 giữa `exportAOJP.c` / `dump.cs` / 3 bản capture OG (`JP/EN/TW`) với `TreasureService.cs` + các nhánh lân cận.

### 1.2 Tóm tắt 4 Lỗi Cốt lõi & Quyết định Đã Khóa
| # | Lỗi xác nhận | Nguyên nhân gốc trong Server hiện tại | Trạng thái |
|---|---|---|---|
| **Lỗi #1** | **Nhân vật chính (`DF = 1`)** bị nút Auto Party (`おすすめ編成`) đưa vào đội Treasure Hunt | `TreasureService.RecommendHuntMembers` (`L515`), `ChooseHuntMembers` (`L466`), và nhánh fallback `StartHunt` (`L551`) không loại `DF == 1` — trái với client OG `TreasurePartyEdit__GetFilter` (`exportAOJP.c:3867317`) luôn gọi `RemoveAll(m => m.DF == 1)`. | **Đã chốt sửa** |
| **Lỗi #2** | **Nhân vật đang trong Battle Party (`ROLETYPE == 1`)** bị Auto Party đưa vào Treasure Hunt | `RecommendHuntMembers` (`L515`), `ChooseHuntMembers` (`L466`), và `StartHunt` (`L551`) chỉ loại `busySet` (slot Hunt khác đang chạy), **không** loại `s.Party.FRM` — trái với `PartyMember__IsEnableTreasure` (`exportAOJP.c:3685379`) và `TreasurePartyEditMemberTarget__Init` (`L3867502–3867539`). | **Đã chốt sửa** |
| **Lỗi #3** | **Thiếu loại trừ 2 chiều & đồng bộ `MemberRole` (`ROLETYPE=0/1/2`, `FID`, `ROLETM`)** giữa Battle Party ↔ Treasure Hunt ↔ Trang bị | (a) `PlayerStateStore.SyncMemberRolesLocked` (`L346–356`) không bao giờ đọc `state.TreasureSlots` để gán `ROLETYPE=2, FID, ROLETM`; (b) `StartHunt` nhánh `RTN=0` (`L617`) và `CompleteOrCancelHunt` nhánh `RTN=2` (`L648`) trả `PTY = null`; (c) `EquipmentService.ChoosePartyMembers` (`L89–105`) không chặn nhân vật đang đi Hunt, không dọn nháp `Idle`, và không gọi `SyncMemberRolesLocked` trước khi trả `PTY`. | **Đã chốt sửa** |
| **Lỗi #4** | **Bánh tròn tỷ lệ thành công (`HRT`)** vẫn hiển thị `70% / 20% / 10%` khi đội trống hoặc chưa đạt điều kiện bắt buộc (`ESS=1`) | `TreasureService.ComputeHuntRates` (`L222–232`) và `BuildIdleSlotHuntInfo` (`L392–397`) trả `7000/2000/1000` thay vì `0/0/0` như bản capture OG (`JP/EN/TW` `com/hunt/Summary`) và `TreasureSuccessRate__Init` (`exportAOJP.c:3868798–3869064`). | **Đã chốt `R1`** |

### 1.3 Giải mã Hiện tượng "Tất cả mục Hunt đều 10 phút" & Thiết kế Phân bậc Thời gian
- **Kết quả kiểm tra 5+3 nguồn OG + Code + Ảnh MuMu thực tế:** **KHÔNG có bug server hay bug client khiến mọi tuyến bị ép về 10 phút.**
  1. `config/table/TreasureHuntCatalog.csv` đang cấu hình đúng 100% thời lượng capture OG JP: `101..103 = 600s (0:10)`, `201 = 1800s (0:30)`, `202 = 3600s (1:00)`, `203 = 7200s (2:00)`, `301..303 = 18000s (5:00)` (`TreasureTimeScale = 1.0`).
  2. **Nguyên nhân #1 (Khung nhìn cuộn danh sách OG):** `TreasureTargetList___Init_m__0` (`exportAOJP.c:3876636–3876691`) sắp xếp thẻ theo `(STS asc, MRK.EVE desc, HUNTID asc)`. Ba tuyến đầu tiên là `101, 102, 103` (`【近くの森】`) đều có `所要時間 0:10`. Khung nhìn chưa cuộn trên màn hình (`treasure_lefttm_proofs/01_treasure_idle_routes.png`) chỉ chứa vừa **`2.3` thẻ**, khiến người chơi chưa cuộn xuống chỉ nhìn thấy `0:10` ở toàn bộ màn đầu tiên; khi cuộn xuống sẽ thấy `201 (0:30)`, `202 (1:00)`, `203 (2:00)`, `301..303 (5:00)`.
  3. **Nguyên nhân #2 (Dễ nhầm đơn vị `INSWTH`):** Mọi tuyến đều dùng đơn vị bỏ qua thời gian là `1 Cole / 600 giây` (`10 phút/Cole`, đúng OG), không phải tổng thời lượng chuyến.
- **Thiết kế phân bậc đến `8 tiếng` (`28800s`) — ĐÃ CHỐT `T-C`:** Không tồn tại tuyến `8 tiếng` nào trong 5+3 nguồn OG (mốc cao nhất trong OG capture `JP/EN/TW` là **`5 tiếng = 18000s`**). User đã chốt phương án **`T-C`** (chi tiết tại **§3.3**): giữ nguyên `100%` 9 tuyến OG `101..303` (`10m / 30m / 1h / 2h / 5h`) + `1001..1010`, làm rõ hướng dẫn tự chỉnh trên dòng 2 `TreasureHuntCatalog.csv`, và **thêm 3 tuyến Endgame `8 tiếng` (`28800s`) mới `401, 402, 403`** (`[Server-Only]`).

### 1.4 Phát hiện Mới từ Deep Audit Toàn Hệ thống (`P1 / P2` — Đã chốt **`A1-all + A2 + A3`**)
Ngoài 4 lỗi gốc, cuộc rà soát toàn bộ `Treasure*` trong `exportAOJP.c` phát hiện thêm **3 hạng mục `P1`** (đều đã được User phê duyệt gộp triển khai) và **2 lưu ý `P2`** (chi tiết tại **§3.2** & **§4**):
- **`P1` — `A1` (`TreasureService.cs:846–855`, sibling `QuestService.cs:1046–1055`):** `AddHuntRewardItemLocked` nhét trang bị thưởng chưa mặc (`EC = 0`, cụ thể `40030089 トレジャーリング`, `CATEG = 40`) vào `s.Inventory.EQU` thay vì `s.Inventory.RCK`, gây lệch `INFO.RCK.CNT` và khác với toàn bộ các service còn lại (`BattleService`, `AlchemyAndShopService`, `DungeonAndVillageService`, `EconomyService`, `FieldService`) cho tới lần `SyncEquipOwnershipLocked` kế tiếp.
- **`P1` — `A2` (`TreasureService.cs:255–276`):** `BuildHuntRewardPreview` đang gọi `.GroupBy(x => x.Df).Select(g => g.First())` trên cả `TRS` lẫn `ITM`. Trong khi client `TreasureTargetInfoBase_Reward__Init` (`exportAOJP.c:3876332`) đã tự gom nhóm `ITM` theo `DF` ở thẻ ngoài, thì cửa sổ **`お宝詳細`** (`TreasureFeatureList__Init`, `L3864164`) hiển thị **nguyên mảng `RWD.TRS`** — việc `GroupBy` ở server làm mất `4/5` biến thể Trait (`102108..102111` — *Skill Boost Lv.8..11*) của `10950010 特性継承の証` trên các tuyến `203, 301..303` và `2/3` biến thể trên `1001..1010` so với bản OG capture.
- **`P1` — `A3` (`TreasureHuntEndpoints.cs:13–33`):** `POST /aoserver/nat/api/com/hunt/Status` hiện trả `PTY = null`. Vì `GameStateManager__ModifyPartyInfo` (`exportAOJP.c:3557110–3557530`) tự động hợp nhất `PTY` trên mọi `ResponseDataCommon`, việc trả `PTY = _store.BuildLocalizedParty(s.Party)` ở `hunt/Status` đảm bảo `ROLETYPE/FID/ROLETM` luôn đồng bộ ngay khi mở màn hình Treasure hoặc khi timer chuyển `Running → Completed`.
- **`P2` — Impact lên SmokeTest có sẵn:** `Suite05_Chapter3DailyAndTreasure.cs` (`5B/5C` chỉ có Hero `DF=1` + Sorel `DF=3` đều nằm trong `s.Party.FRM`) và `Suite20_ArchitectureAndWalAudit.cs` (`20O` đang gửi `DF=1` vào `member/Choose`) **bắt buộc** cập nhật bộ test setup để có đủ đồng hành nhàn rỗi ngoài Battle Party khi áp dụng Lỗi #1 + #2.
- **`P2` — Khẳng định sạch (Không lỗi):** Toàn bộ 16 MessagePack Formatter 0-based, `JoinCondition.TYPE` `1..4` & thứ tự `VALS`, `AcademyLauncher__UpdateTreasureBadge`, `DailyMission` (`TreasureHuntStart = 11`), `master/degree.json` (0 danh hiệu đếm Treasure Hunt — `DF=85 トレジャーハンター` là săn `シーフマスター`), `TreasureManager__InitTalk` (`master/treasure.json` 41 mục), và sửa lỗi `Repeat-Instant` (§55) đều khớp OG.

### 1.5 Phạm vi Nhánh Lân cận & Ngoài Phạm vi (Out-of-Scope)
- **Nhánh lân cận bắt buộc kiểm tra đồng bộ:**
  - Cả **4 route** đổi Battle Party dùng chung `EquipmentService.ChoosePartyMembers`: `home/party/member/Choose`, `explore/field/party/member/Choose`, `explore/dungeon/party/member/Choose`, `explore/village/party/member/Choose`.
  - Cả **2 route** chọn đội Hunt: `/com/hunt/member/Choose` và alias `/com/hunt/MemberChoose`.
  - Cả **2 nhánh `StartHunt`** (`RTN=0` Thường & `RTN=1` Về ngay bằng Cole/Ticket), **3 nhánh `CompleteOrCancelHunt`** (`RTN=0` Hết giờ, `RTN=1` Về ngay khi đang chạy, `RTN=2` Rút lui `Retire`), và **2 nhánh `Repeat`** (`Repeat-Normal` & `Repeat-Instant`).
  - Hệ thống `PartyEditFormation`, `EquipmentManager`, `DailyMission`, `New Game / Tutorial`, và **Legacy Save Migration**.
- **Ngoài phạm vi (Out-of-Scope):**
  - **Không** sửa APK / IL2CPP / `ao_frida_hook.js` / `CustomBundles` / `version.dat`.
  - **Không** sửa schema bảng SQLite (dữ liệu `TreasureSlots` nằm trong JSON `PlayerGameState`).
  - **Không** đóng gói `AO_Patch_*.zip`, **không** `git commit` / `git push` trong đợt này cho đến khi User yêu cầu.

---

## 2. Verified Client-Server Flow, Exact Routes & 0-Based Schemas

### 2.1 Bản đồ Route & Chuẩn đồng bộ Delta (`PTY`, `WTH`, `INV_ADD`, `PNT`, `DMS`)
Toàn bộ 6 API Treasure Hunt + 4 API Battle Party đã xác minh khớp `APIBase__GetActionName` trong `exportAOJP.c`:

| API / Route (`POST /aoserver/nat/api/...`) | Request DTO | Response DTO | `PTY` trả về (Sau bản vá) | `WTH` / `INV_ADD` / `DMS` | `PostProcess` Client (`exportAOJP.c`) |
|---|---|---|---|---|---|
| `com/hunt/Status` | *(empty)* | `HuntStatusResponse` | **`PTY` (Full synced — `A3`)** | `PNT`, `DMS` | Không có riêng; `ModifyGameState` cập nhật `PTY/PNT/DMS` |
| `com/hunt/Summary` | *(empty)* | `HuntSummaryResponse` | `null` | `null` | Không có riêng |
| `com/hunt/member/Choose` *(+ alias `MemberChoose`)* | `HuntMemberChooseRequest` (`[0]HUNTID, [1]HFM`) | `HuntMemberChooseResponse` | `null` | `null` | Không có riêng |
| `com/hunt/Recommend` | `HuntRecommendRequest` (`[0]HUNTID, [1]HFM`) | `HuntRecommendResponse` | `null` | `null` | Không có riêng |
| `com/hunt/Start` (`RTN=0` Thường) | `HuntStartRequest` (`[0]HUNTID, [1]FID, [2]RTN, [3]WTHDF`) | `HuntStartResponse` (`RSLT=null`) | **`PTY` (Synced `ROLETYPE=2`)** *(FIX #3)* | `WTH`, `PNT`, `DMS` (`INV_ADD=null`) | `APIComHuntStart__PostProcess` (`L3432693`): lên lịch Local Notification nếu `RTN==0` |
| `com/hunt/Start` (`RTN=1` Về ngay) | `HuntStartRequest` | `HuntStartResponse` (`RSLT!=null`) | **`PTY` (Synced `LV/EXP`, `ROLETYPE=0`)** | `WTH`, `INV_ADD`, `PNT`, `DMS` | Bỏ qua Notification (`RTN != 0`); `ModifyPartyInfo` cập nhật `PTY` |
| `com/hunt/Result` (`RTN=0/1` Nhận thưởng) | `HuntResultRequest` (`[0]FID, [1]RTN, [2]WTHDF`) | `HuntResultResponse` (`RSLT!=null`) | **`PTY` (Synced `LV/EXP`, `ROLETYPE=0`)** | `WTH`, `INV_ADD`, `PNT`, `DMS` | `APIComHuntResult__PostProcess` (`L3432539`): hủy Local Notification theo `FID` |
| `com/hunt/Result` (`RTN=2` Rút lui) | `HuntResultRequest` | `HuntResultResponse` (`RSLT.SCS=0`) | **`PTY` (Synced `ROLETYPE=0`)** *(FIX #3)* | `WTH`, `PNT`, `DMS` (`INV_ADD=null`) | Hủy Notification; `ModifyPartyInfo` xóa trạng thái `探索中` ngay |
| `home/party/member/Choose` *(+ 3 nhánh `explore/{field,dungeon,village}/party/member/Choose`)* | `PartyMemberChooseRequest` (`[0]PT`) | `ResponseDataCommon` | **`PTY` (Synced `ROLETYPE=0/1/2`)** *(FIX #3)* | `INV` | `ModifyPartyInfo` cập nhật `FRM` và `MMB[].ROLE` ngay |

### 2.2 Xác minh 16 MessagePack Formatter 0-Based (`exportAOJP.c` ↔ `HuntModels.cs` / `AcademyModels.cs`)
Toàn bộ 16 Formatter đối chiếu 1:1 — **0 sai lệch key**:
- `HuntInfo` (`17` keys `[0..16]`): `[0]AREADF`, `[1]HUNTID`, `[2]DTY`, `[3]NAME`, `[4]ICON`, `[5]TM`, `[6]DEPWTH`, `[7]INSWTH`, `[8]DESC`, `[9]MRK`, `[10]JCND`, `[11]RWD`, `[12]STS`, `[13]LEFTTM`, `[14]CMPDT`, `[15]HFM`, `[16]HRT`.
- `HuntForm` (`2` keys): `[0]FID`, `[1]FRM` (`List<FormationInfo>` — `[0]NO, [1]DF, [2]IA`).
- `HuntRate` (`2` keys): `[0]SCS` (`1=Success, 2=GreatSuccess, 3=SuperSuccess`), `[1]RATE` (bps, tổng `10000` khi sẵn sàng hoặc `0` khi chưa đủ điều kiện).
- `JoinCondition` (`6` keys): `[0]CNDID`, `[1]ESS` (`0/1`), `[2]RATEBNS`, `[3]TYPE` (`1=TotalLv, 2=CharaCnt, 3=TargetChara, 4=MinLv, 8=EquipOrItem`), `[4]VALS` (`int[]`), `[5]ACVBNS` (`0/1`).
- `HuntReward` (`4` keys): `[0]TRS`, `[1]ITM`, `[2]EXP`, `[3]WTH`.
- `HuntResult` (`3` keys): `[0]SCS`, `[1]RWD`, `[2]PT` (`List<BattleResultCharaInfo>`).
- `MemberRole` (`3` keys — `AcademyModels.cs`): `[0]ROLETYPE` (`0=Idle, 1=BattleParty, 2=TreasureHunt`), `[1]FID` (`1..3` khi `ROLETYPE=2`, ngược lại `0`), `[2]ROLETM` (`"yyyy-MM-dd HH:mm:ss"` JST khi `ROLETYPE=2`, ngược lại `""` — **KHÔNG được `null`**).
- `HuntStatus` (`[0]STS`), `HuntSummary` (`[0]SUMMARY`), `HuntMemberChoose` (`[0]HUNT`), `HuntRecommend` (`[0]HUNT`), `HuntStart` (`[0]HUNT, [1]RSLT`), `HuntResultInfo` (`[0]RSLT`), `EventInfo` (`[0]SALE, [1]EVE`).

### 2.3 Ma trận 7 Màn hình Client Đọc `PartyMember.ROLE` (`exportAOJP.c`)
Đã quét toàn bộ binary client cho mọi lệnh đọc `PartyMember + 0x4c` (`ROLE`):

| # | Màn hình / Hàm Client (`exportAOJP.c`) | Điều kiện đọc `ROLETYPE / FID / ROLETM` | Tác động thực tế khi đồng bộ `PTY` chuẩn |
|---|---|---|---|
| 1 | `PartyMember__IsEnableTreasure(fid)` (`L3685379`) | `ROLETYPE == 0 \|\| (ROLETYPE > 1 && FID == fid)` | Khóa chọn nhân vật `ROLETYPE == 1` (Battle Party) và `ROLETYPE == 2` ở slot khác (`FID != fid`). |
| 2 | `TreasurePartyEditMemberTarget__Init` (`L3867502–3867539`) | `ROLETYPE == 1` → bật phủ `編成中`; `ROLETYPE == 2` → bật phủ `探索中`; tắt collider nút khi `ROLETYPE != 0`. | Nhân vật Battle Party và đang đi Hunt ở slot khác hiển thị nhãn khóa đúng ngay lập tức. |
| 3 | `TreasurePartyEdit___GetFilter_m__A` / `m__B` (`L3869302, L3869318`) | `m__B` luôn xóa `DF == 1`; filter `0x3e` (`m__A`) chỉ giữ `ROLETYPE == 0`. | Danh sách chọn thủ công luôn ẩn `DF == 1` và hỗ trợ lọc "chỉ nhân vật rảnh". |
| 4 | `PartyEditFormationTarget__Init` (`L3660164–3660266`) | Ở Home: bấm được khi `ROLETYPE != 2`, hiện badge **`探索中`** (`param_1[0x26]`) khi `ROLETYPE == 2`. Ở Field: chỉ `ROLETYPE == 1`. | Nhân vật đang đi Hunt bị khóa không thể kéo vào Battle Party; sau khi `Result`/`Retire` lập tức gỡ badge `探索中` mà không cần relog! |
| 5 | `EquipmentManager__GetEditableMemberList` (`L3637937–3637953`) & `PartyTopManager__SetMode` (`L4109710–4109726`) | Ở Home: lọc `ROLETYPE != 2`. | Nhân vật đang đi Hunt tạm ẩn khỏi màn đổi trang bị; mở lại ngay sau khi Hunt kết thúc/rút lui. |
| 6 | `PartyEditFormation___MakeDispList` (`L3662133`) & `ExqRoomPartyFormation___MakeDispList` (`L3343980`) | Xếp nhóm theo `ROLETYPE == 1`, `0`, `2`. | Sắp xếp đội hình Battle & Co-op ExQuest chuẩn OG. |
| 7 | `TreasureManager___InitTalk_m__3/m__4` (`L3865810–3865838`) | Khi cả 3 slot đều `Idle`: ưu tiên nhân vật rảnh `ROLETYPE == 0` để nói chuyện bên phải; nếu không có ai rảnh mới fallback sang `ROLETYPE == 1`. | Nhân vật nói chuyện trên sảnh Treasure đổi linh hoạt theo đúng trạng thái thực tế. |

### 2.4 Xác minh Hợp nhất `GameStateManager__ModifyPartyInfo` (`exportAOJP.c:3557110–3557580`)
- Khi bất kỳ `ResponseDataCommon` nào có `PTY != null`:
  - `PTY.MMB != null`: duyệt từng phần tử, tìm theo `DF` trong `m_PartyInfo.MMB`, thay thế nguyên phần tử (`set_Item`) — cập nhật ngay `ROLE`, `LV`, `EXP`, `EQU` — hoặc `Add` nếu mới.
  - `PTY.FRM != null`: thay thế `m_PartyInfo.FRM`.
  - `PTY.EQ != null`: thay thế `m_PartyInfo.EQ`.
  - Nhánh dummy tutorial ở cuối hàm (`L3557532`) chỉ chạy khi `TutorialManager.GetFlag(0x13) == 0` (chưa xong tutorial), nên hoàn toàn vô hại ở giai đoạn đã mở Treasure Hunt.

---

## 3. MasterData, Data-Driven CSV Config, Domain Logic & Duration Tier Design

### 3.1 Đặc tả Logic cho 4 Lỗi Cốt lõi (`TreasureService.cs`, `PlayerStateStore.cs`, `EquipmentService.cs`)

#### A. Lỗi #1 & Lỗi #2 — Loại triệt để Hero (`DF = 1`) và Battle Party (`s.Party.FRM`) khỏi Treasure Hunt
Tạo helper dùng chung trong `TreasureService`:
```csharp
internal static HashSet<int> GetIneligibleHuntMembersLocked(PlayerGameState s, int excludeFid)
{
    var excluded = new HashSet<int> { 1 }; // OG: Hero DF=1 NEVER joins Treasure Hunt
    foreach (var f in s.Party.FRM ?? [])
        if (f.DF > 0) excluded.Add(f.DF); // OG: Battle Party (ROLETYPE==1) excluded
    foreach (var sl in s.TreasureSlots)
        if (sl.Fid != excludeFid && sl.Status != (int)AoHuntStatus.Idle)
            foreach (var m in sl.Members ?? [])
                if (m.DF > 0) excluded.Add(m.DF); // Busy in other active Hunt slot
    return excluded;
}
```
Áp dụng **đồng nhất** tại cả 3 điểm vào:
1. **`RecommendHuntMembers` (`TreasureService.cs:482–526`):**
   - Lọc `(s.Party.MMB ?? []).Where(m => !excludedSet.Contains(m.DF))`.
   - Giữ nguyên logic ưu tiên điểm thưởng (`TargetChara` > `LV desc` > `DF asc`, `.Take(MaxHuntMembers)`).
   - **Nếu không có đồng hành hợp lệ (`candidates.Count == 0`):** gán `slot.HuntId = row.HuntId; slot.Members = [];`, lưu state và trả `ERR = 0` kèm `HUNT.HFM.FRM = []`, `HUNT.HRT = [0, 0, 0]`. *(Client OG `TreasurePreparation___OnRecommend_m__0` & `TreasurePartyEdit___OnRecommend_m__9` đã xác minh xử lý `FRM.Count == 0` bằng hộp thoại `DialogCommon.CreateOKDialog` sạch sẽ — xem §4.3).*
2. **`ChooseHuntMembers` (`TreasureService.cs:447–480`):**
   - Thay `busySet` bằng `excludedSet = GetIneligibleHuntMembersLocked(s, slot.Fid)` khi gọi `NormalizeFormation(req.HFM.FRM, ownedSet, excludedSet)`.
   - Mọi nỗ lực gửi `DF = 1`, thành viên Battle Party, hoặc thành viên đang bận ở slot khác (kể cả qua gọi API trực tiếp hay `Retry` sau khi thành viên cũ vừa vào Battle Party) đều bị lọc sạch; các thành viên hợp lệ còn lại vẫn giữ nguyên slot `NO` gốc (`1..5`).
3. **`StartHunt` (`TreasureService.cs:528–621`):**
   - Thay `busySet` bằng `excludedSet = GetIneligibleHuntMembersLocked(s, slot.Fid)` khi gọi `NormalizeFormation(slot.Members, ownedSet, excludedSet)`.
   - Ở nhánh fallback (`membersToUse.Count == 0 || slot.HuntId != row.HuntId`): **cũng bắt buộc lọc `!excludedSet.Contains(m.DF)`** (cấm bốc `DF=1` hoặc Battle Party!). Nếu `fallback.Count == 0` hoặc `previewInfo.JCND.Any(c => c.ESS != 0 && c.ACVBNS == 0)` → trả `ERR = 1` (không trừ Ether, không sửa slot).

#### B. Lỗi #3 — Đồng bộ 2 chiều `MemberRole` (`ROLETYPE / FID / ROLETM`), Chặn Battle Party & Legacy Save Migration
1. **`PlayerStateStore.SyncMemberRolesLocked(PlayerGameState state)` (`PlayerStateStore.cs:346–356`):**
   - Tính toán lại toàn bộ `ROLE` từ **nguồn chân lý duy nhất** (`state.Party.FRM` + `state.TreasureSlots` có `Status != Idle`):
     - `battleSet = (state.Party.FRM ?? []).Where(f => f.DF > 0).Select(f => f.DF).ToHashSet()`
     - `activeHuntMap`: từ `state.TreasureSlots` có `Status != (int)AoHuntStatus.Idle`, map mỗi `m.DF` → `(slot.Fid, cmpDt)` với `cmpDt = slot.CompleteAtUtc.HasValue ? ToJstString(slot.CompleteAtUtc.Value) : string.Empty`.
     - Duyệt từng `mmb` trong `state.Party.MMB`:
       - Nếu `battleSet.Contains(mmb.DF)` → `ROLETYPE = 1`, `FID = 0`, `ROLETM = ""`. *(Ưu tiên `BattleParty > Hunt` để đảm bảo save cũ lỗi không bao giờ khóa trận đánh / đổi trang bị!)*
       - Else nếu `activeHuntMap.TryGetValue(mmb.DF, out var h)` → `ROLETYPE = 2`, `FID = h.Fid`, `ROLETM = h.CmpDt`.
       - Else → `ROLETYPE = 0`, `FID = 0`, `ROLETM = ""`.
2. **Đồng bộ `PTY` trên các API Treasure Hunt:**
   - `TreasureService.StartHunt`:
     - Nhánh `RTN = 0` (`Running`): sau khi gán `slot.Status = Running` và `CompleteAtUtc`, gọi `PlayerStateStore.SyncMemberRolesLocked(s)` trước `_store.SaveLocked` và trả **`_store.BuildLocalizedParty(s.Party)`** (thay cho `null`).
     - Nhánh `RTN = 1` (`Immediate`): gọi `PlayerStateStore.SyncMemberRolesLocked(s)` sau `ResetHuntSlotLocked(slot)` trước khi lưu và trả `BuildLocalizedParty(s.Party)`.
   - `TreasureService.CompleteOrCancelHunt`:
     - Nhánh `RTN = 2` (`Retire`): sau `ResetHuntSlotLocked(slot)`, gọi `PlayerStateStore.SyncMemberRolesLocked(s)` trước `_store.SaveLocked` và trả **`_store.BuildLocalizedParty(s.Party)`** (thay cho `null`).
     - Nhánh `RTN = 0/1` (`TimeElapsed/Immediate`): gọi `PlayerStateStore.SyncMemberRolesLocked(s)` sau `ResetHuntSlotLocked(slot)` trước khi lưu và trả `BuildLocalizedParty(s.Party)`.
   - `TreasureService.BuildHuntStatus` + `TreasureHuntEndpoints.cs` (`/com/hunt/Status` — **gói `A3`**): gọi `PlayerStateStore.SyncMemberRolesLocked(s)` sau `RefreshTreasureTimersLocked` và trả kèm `PTY = _store.BuildLocalizedParty(s.Party)` trong `HuntStatusResponse`.
3. **Chặn 2 chiều ở `EquipmentService.ChoosePartyMembers` (`EquipmentService.cs:89–105`) & `QuestAndPartyEndpoints.cs:375–393`:**
   - Áp dụng đồng bộ cho cả **4 route** (`home/party/member/Choose` và `explore/{field,dungeon,village}/party/member/Choose`).
   - Đổi chữ ký trả về `(PartyInfoData Party, InventoryListData Inventory, int Err)`.
   - Trước khi cập nhật `s.Party.FRM`:
     - Xây `activeHuntDfs = s.TreasureSlots.Where(sl => sl.Status != (int)AoHuntStatus.Idle).SelectMany(sl => sl.Members ?? []).Select(m => m.DF).ToHashSet()`.
     - Xây `ownedSet = (s.Party.MMB ?? []).Select(m => m.DF).ToHashSet()`.
     - Nếu `pt` có bất kỳ `f.DF > 0` nào thuộc `activeHuntDfs` → **KHÔNG sửa `s.Party.FRM`**, gọi `PlayerStateStore.SyncMemberRolesLocked(s)` và trả **`Err = 1`** cùng `PTY` đã đồng bộ (để client quay về trạng thái đúng nếu có lệch cache).
     - Ngược lại, lọc các `f` có `f.DF > 0 && ownedSet.Contains(f.DF)` (dedupe theo `DF`, giữ thứ tự `NO`); nếu kết quả rỗng thì giữ nguyên `s.Party.FRM`.
     - **Dọn slot nháp `Idle`:** Với mọi slot trong `s.TreasureSlots` có `Status == (int)AoHuntStatus.Idle`, loại bỏ mọi thành viên trong `slot.Members` có `DF` nằm trong `s.Party.FRM` mới (để đội nháp không giữ lén thành viên vừa đưa vào Battle Party).
     - Gọi `PlayerStateStore.SyncMemberRolesLocked(s)`, `_store.SaveLocked(acc.Id, s)`, và trả `(_store.BuildLocalizedParty(s.Party), s.Inventory, 0)`.
4. **Legacy Save Reconciliation (`TreasureService.ReconcileOnLoadLocked`, `TreasureService.cs:867–868`):**
   - Chạy mỗi lần load save (`PlayerStateService.cs:80`, ngay trước `SyncMemberRolesLocked(loaded)` tại `PlayerStateStore.cs:733`):
     - Gọi `EnsureTreasureSlotsLocked(loaded)`.
     - Với mọi slot **`Status == (int)AoHuntStatus.Idle`**: lọc bỏ `DF == 1` và mọi `DF` đang nằm trong `loaded.Party.FRM` khỏi `slot.Members`. Nếu có thay đổi → trả `true` để auto-save.
     - Với mọi slot **`Status != (int)AoHuntStatus.Idle`** (`Running` hoặc `Completed`) được tạo từ trước bản vá mà đang chứa `DF == 1` hoặc thành viên Battle Party:
       - **TUYỆT ĐỐI KHÔNG xóa `slot.Members` hay hủy slot** (tránh mất Ether đã trả, mất quà/EXP, hoặc gây lỗi `PT=[]` trên `TreasureResult`).
       - Cho phép chuyến cũ hoàn thành/nhận thưởng/rút lui bình thường; nhờ quy tắc ưu tiên `BattleParty > Hunt` trong `SyncMemberRolesLocked`, nhân vật cũ trong Battle Party không bị khóa khỏi trận đánh/trang bị; ngay sau khi nhận thưởng/rút lui, `ResetHuntSlotLocked` dọn sạch vĩnh viễn và từ đó trở đi không thể xuất phát lại với đội không hợp lệ.

#### C. Lỗi #4 — Bánh tròn Tỷ lệ Thành công `HRT` (`R1` — User Đã Chốt)
- **`TreasureService.ComputeHuntRates(IReadOnlyList<JoinConditionData> jconds, bool hasMembers)` (`L222–253`):**
  - Khi `!hasMembers || jconds.Any(c => c.ESS != 0 && c.ACVBNS == 0)`:
    ```csharp
    return
    [
        new HuntRateData { SCS = (int)AoHuntSuccessTier.Success, RATE = 0 },
        new HuntRateData { SCS = (int)AoHuntSuccessTier.GreatSuccess, RATE = 0 },
        new HuntRateData { SCS = (int)AoHuntSuccessTier.SuperSuccess, RATE = 0 }
    ];
    ```
  - Khi `hasMembers` và mọi điều kiện `ESS != 0` đều có `ACVBNS != 0`: **giữ nguyên** công thức hiện tại (`7000 / 2000 / 1000` + cộng dồn `RATEBNS` của điều kiện `ESS == 0 && ACVBNS != 0`, chuyển tối đa `7000` bps từ `Normal` sang `70% Great / 30% Super`).
- **`TreasureService.BuildIdleSlotHuntInfo` (`L376–398`):**
  - Đổi `HRT` mặc định của slot `Idle` sang `[SCS:1 RATE:0, SCS:2 RATE:0, SCS:3 RATE:0]` để đồng nhất 100% với `BuildHuntSummary` và capture OG.
- **Kiểm chứng toàn bộ 5 luồng trả `HuntInfo`:** `BuildHuntStatus` (slot Idle → `0/0/0`, slot Running/Completed → tính theo đội thực tế đạt `ESS=1`), `BuildHuntSummary` (`slot=null` → `0/0/0`), `ChooseHuntMembers` (`0/0/0` khi trống/chưa đạt `ESS=1`, nhảy `7000/2000/1000+` ngay khi đạt), `RecommendHuntMembers` (như trên), `StartHunt` (`RTN=0` giữ tỷ lệ đã đạt; `RTN=1` chụp `completedMembers` → tỷ lệ đạt).

### 3.2 Đặc tả Các Phát hiện Bổ sung từ Deep Audit (`A1-all + A2 + A3` — User Đã Chốt)
| Gói | Mức độ | File & Dòng hiện tại | Quy cách sửa bắt buộc (`Approved`) | Tác động nếu bỏ qua |
|---|---|---|---|---|
| **`A1-all`** | `P1` | `TreasureService.cs:846–855` **VÀ** sibling `QuestService.cs:1046–1055` (`ReceivePresents`) | Cả `TreasureService.AddHuntRewardItemLocked` lẫn `QuestService.ReceivePresents` đưa trang bị mới chưa mặc (`EC == 0`, vd `40030089 トレジャーリング`) trực tiếp vào `s.Inventory.RCK` thay vì `s.Inventory.EQU` (đồng bộ `100%` với `BattleService`, `AlchemyAndShopService`, `FieldService`, `DungeonAndVillageService`, `EconomyService`). | `INFO.RCK.CNT` đếm thiếu trang bị thưởng và túi DB lệch vị trí `EQU`/`RCK` cho tới khi `SyncEquipOwnershipLocked` chạy lại. |
| **`A2`** | `P1` | `TreasureService.cs:255–276` (`BuildHuntRewardPreview`) | Bỏ `.GroupBy(x => x.Df).Select(g => g.First())` trên cả `TRS` lẫn `ITM`, trả nguyên toàn bộ danh sách `TreasurePool` & `ItemPool` từ CSV (khớp `100%` capture OG `JP/EN/TW` trả `8–16` `TRS` & `9–12` `ITM`). | Cửa sổ `お宝詳細` (`TreasureFeatureList`) bị ẩn mất `4/5` biến thể Trait (`Skill Boost Lv.8..11`) của `10950010` trên `203, 301..303` (và `3/4` biến thể trên `401..403`). |
| **`A3`** | `P1` | `TreasureHuntEndpoints.cs:13–33` (`com/hunt/Status`) | Gọi `SyncMemberRolesLocked(s)` sau `RefreshTreasureTimersLocked` và trả `PTY = _store.BuildLocalizedParty(s.Party)` trong `HuntStatusResponse`. | Khi timer Hunt tự hết `Running → Completed` mà chưa qua `HomeEnter`, client vẫn giữ cache `ROLE` cũ đến khi nhận thưởng. |

### 3.3 Phân tích Sâu & Thiết kế Bậc Thời gian Treasure Hunt (Tùy chọn đến `8 Tiếng`)

#### A. Bảng Toàn bộ Tuyến Hunt Hiện tại trong `TreasureHuntCatalog.csv` (`101..303` Thường trực + `1001..1020` Sự kiện)
| Nhóm | `HuntID` | Tên tuyến (JP / VI) | `DTY` | Nguồn OG | Thời lượng hiện tại (`TM`) | Phí Ether (`DEPWTH`) | Thưởng Ether (`WTH`) | `EXP` / NV | Phí Về ngay Cole (`1=600`) | Điều kiện `ESS=1` & `TargetChara` |
|---|---|---|---|---|---:|---:|---:|---:|---:|---|
| Thường trực | `101` | 【近くの森】料理材料の探索 (`[Rừng gần] NL nấu ăn`) | `1★` | `[Xác minh OG]` | `10m` (`600s`) | `30` | `60` | `30` | `1` Cole | `MinLv 10×2` / Sorel (`3`) |
| Thường trực | `102` | 【近くの森】調合材料の探索 (`[Rừng gần] NL giả kim`) | `1★` | `[Xác minh OG]` | `10m` (`600s`) | `30` | `60` | `30` | `1` Cole | `MinLv 10×2` / Cresson (`5`) |
| Thường trực | `103` | 【近くの森】装備材料の探索 (`[Rừng gần] NL trang bị`) | `1★` | `[Xác minh OG]` | `10m` (`600s`) | `30` | `60` | `30` | `1` Cole | `MinLv 10×2` / Anise (`4`) |
| Thường trực | `201` | 【旅の街道】戦闘用材料の探索 (`[Đường lữ hành] NL chiến đấu`) | `2★` | `[Xác minh OG]` | `30m` (`1800s`) | `90` | `180` | `70` | `3` Cole | `MinLv 20×2` / Valerian (`7`) |
| Thường trực | `202` | 【旅の街道中】回復用材料の探索 (`[Giữa đường LH] NL hồi phục`) | `3★` | `[Xác minh OG]` | `1h` (`3600s`) | `180` | `360` | `120` | `6` Cole | `MinLv 30×3` / Totori (`5006`) |
| Thường trực | `203` | 【旅の街道奥】補助用材料の探索 (`[Cuối đường LH] NL hỗ trợ`) | `4★` | `[Xác minh OG]` | `2h` (`7200s`) | `360` | `720` | `220` | `12` Cole | `MinLv 40×3` / Hazel (`3006`) |
| Thường trực | `301` | 【深遠の山道】料理材料の探索 (`[Đường núi sâu] NL nấu ăn`) | `5★` | `[Xác minh OG]` | `5h` (`18000s`) | `1200` | `2400` | `500` | `30` Cole | `MinLv 50×3` / Marie (`5002`) |
| Thường trực | `302` | 【大規模遠征】調合材料の探索 (`[Viễn chinh lớn] NL giả kim`) | `5★` | `[Xác minh OG]` | `5h` (`18000s`) | `1200` | `2400` | `500` | `30` Cole | `MinLv 50×3` / Wilbell (`5011`) |
| Thường trực | `303` | 【深遠の山道】装備材料の探索 (`[Đường núi sâu] NL trang bị`) | `5★` | `[Xác minh OG]` | `5h` (`18000s`) | `1200` | `2400` | `500` | `30` Cole | `MinLv 50×3` / Logy (`5013`) |
| Event `68` | `1001..1010` | 【秘湯調査】Suối nước nóng (`10` tuyến) | `1★–4★` | `[Xác minh OG]` | `10m / 1h / 1h30 / 2h / 5h` | `30–1200` | `60–2400` | `30–300` | `1–30` Cole | `MinLv 10..40` + `EquipOrItem` |
| Event `48/52/57/61/64` | `1011..1020` | 5 Event theo mùa (`10` tuyến, 2 tuyến/event) | `2★–3★` | `[Thiếu Data OG]` | `30m / 1h` (`1800s / 3600s`) | `90 / 180` | `120 / 240` | `60 / 120` | `3 / 6` Cole | `MinLv 10..20×2` + `CharaCnt 3` |

#### B. Biểu đồ So sánh Đường cong Thời lượng theo Bậc Sao (`1★ → 5★ / Endgame`)
```mermaid
xychart-beta
    title "So sanh Thoi luong Treasure Hunt (phut) theo Bac Tuyen: OG (T-A) vs Mo rong 8h (T-B) vs Tuyen moi (T-C)"
    x-axis ["101-103 (1*)", "201 (2*)", "202 (3*)", "203 (4*)", "301-303 (5*)", "401-403 (5*+ T-C)"]
    y-axis "Thoi luong (phut)" 0 --> 520
    bar [10, 30, 60, 120, 300, 0]
    line [10, 30, 60, 180, 480, 0]
    line [10, 30, 60, 120, 300, 480]
```
*(Chú giải biểu đồ: **Cột** = `T-A` chuẩn OG capture `10m / 30m / 1h / 2h / 5h`; **Đường #1** = `T-B` mở rộng trực tiếp `203→3h`, `301..303→8h`; **Đường #2** = `T-C` giữ nguyên `101..303` OG và thêm tuyến Endgame `401..403` = `8h`.)*

```mermaid
flowchart LR
    T1["1* Ngan (10m)<br/>101..103<br/>Daily / Tan thu"] --> T2["2* Vua (30m)<br/>201<br/>NL Chien dau"]
    T2 --> T3["3* Trung (1h)<br/>202<br/>NL Hoi phuc"]
    T3 --> T4["4* Dai (2h OG / 3h T-B)<br/>203<br/>Trait Lv7-11"]
    T4 --> T5["5* Vien chinh (5h OG / 8h T-B)<br/>301..303<br/>Trait Lv7-11 + Phoenix"]
    T5 -. "Tuy chon T-C" .-> T6["5*+ Qua dem (8h / 28800s)<br/>401..403<br/>Endgame Area 6-7"]
```

#### C. Đặc tả Đã Chốt cho Phương án **`T-C`** (`101..303` Giữ OG + Thêm `401..403` `8h` `[Server-Only]`)
1. **Giữ nguyên `100%` các dòng OG hiện có** (`101..303`: `10m / 30m / 1h / 2h / 5h`, và Event `1001..1010`), toàn bộ vẫn cho phép cộng đồng tự điều chỉnh tự do trong `config/table/TreasureHuntCatalog.csv` (làm rõ chú thích dòng header #2 cho `DurationSec < 86400` vì `TimeSpan.Hours` mod `24h`, và `InstantCosts` dạng `1=600|55=<DurationSec>`).
2. **Thêm `3` tuyến Endgame `8 tiếng` (`28800s`) mới `401, 402, 403`** vào `config/table/TreasureHuntCatalog.csv` (đều đã xác minh 100% `12/12` `ItemDF` là nguyên liệu thật Area 6–7 `CATEG=11` trong `master/item.json`, `3/3` Trait `100104..100106` là *Quality Up Lv.4..6*, và `4/4` Trait `102108..102111` là *Skill Boost Lv.8..11*):
   - **Thuộc tính chung (`401, 402, 403`):**
     - `AreaDF=0`, `Difficulty=5`, `Icon=none`, `DurationSec=28800` (`8:00`), `DepWealthDF=2`, `DepWealthCnt=1800`, `InstantCosts=1=600|55=28800` (`48` Cole hoặc `1` Ticket `55`), `Desc=`, `ExpReward=1000`, `WealthRewards=2=3600`, `IsEvent=false`, `Enabled=true`, `EventID=0`.
     - `ConditionsSpec`: `1:1:1000:MinLv:70,3|2:0:3000:MinLv:80,1|3:0:3000:TotalLv:300|4:0:3000:CharaCnt:5`
     - `TreasurePool`: `10950010=1=85=102108|10950010=1=85=102109|10950010=1=85=102110|10950010=1=85=102111|10150004=1=80=0|40030089=1=70=0|50010003=1=85=0|55010003=1=85=0`
   - **Chi tiết từng tuyến (`401..403`):**
     - **`401` (`【極地遠征】料理材料の探索`):**
       - `ItemPool`: `10710007=1=85=100104|10710007=1=85=100105|10710007=1=80=100106|10120002=1=85=100104|10120002=1=85=100105|10040004=1=85=100104|10040004=1=85=100105|10170005=1=85=100104|10170005=1=80=100106` *(金鳳イネ, タケノコ, 寒冷カカオ, イワナ)*
       - `Note`: `[Server-Only] Tuyến Endgame 8 giờ (料理材料 Area 6–7)`
     - **`402` (`【極地遠征】調合材料の探索`):**
       - `ItemPool`: `10050008=1=85=100104|10050008=1=85=100105|10050008=1=80=100106|10020005=1=85=100104|10020005=1=85=100105|10090009=1=85=100104|10090009=1=85=100105|10710008=1=85=100104|10710008=1=80=100106` *(薬泉の湧水, 溶けない氷, 桜の花びら, ローズマリー)*
       - `Note`: `[Server-Only] Tuyến Endgame 8 giờ (調合材料 Area 6–7)`
     - **`403` (`【極地遠征】装備材料の探索`):**
       - `ItemPool`: `10020003=1=85=100104|10020003=1=85=100105|10020003=1=80=100106|10020014=1=85=100104|10020014=1=85=100105|10010007=1=85=100104|10010007=1=85=100105|10010016=1=85=100104|10010016=1=80=100106` *(ミスリル, 翡翠, 熔鉱石, オールドストーン)*
       - `Note`: `[Server-Only] Tuyến Endgame 8 giờ (装備材料 Area 6–7)`
3. **Đồng bộ `localization/Localization.csv` & `loc_table.bin` (`dev-client`):**
   - Thêm đúng 3 khóa sau vào `localization/Localization.csv`:
     - `SRV_HUNT_401_NAME` | `【極地遠征】料理材料の探索` | `[Polar Expedition] Cooking Ingredients` | `[Viễn chinh Cực địa] Nguyên liệu nấu ăn`
     - `SRV_HUNT_402_NAME` | `【極地遠征】調合材料の探索` | `[Polar Expedition] Alchemy Ingredients` | `[Viễn chinh Cực địa] Nguyên liệu giả kim`
     - `SRV_HUNT_403_NAME` | `【極地遠征】装備材料の探索` | `[Polar Expedition] Equipment Materials` | `[Viễn chinh Cực địa] Nguyên liệu trang bị`
   - Compile bằng **`python scripts/build_localization.py --compile --only-table`** + **`--verify`** (**0 thay đổi** ở `localization/compiled/bundles/en/` và `banners/en/`).

> *(Các phương án không chọn: `T-A` giữ nguyên 9 tuyến; `T-B` nâng trực tiếp `203→3h`, `301..303→8h`.)*

> **Ghi chú biên độ an toàn của `TimeSpan.Hours`:** Client OG (`TreasureTargetItem__Init` `L3869967`) dùng `TimeSpan.Hours` (modulo 24h), nên mọi mốc `< 24 tiếng` (`28800s = 8:00`) hiển thị chính xác tuyệt đối (`"8:00"` / `"08:00"`, nằm gọn trong placeholder prefab `"29:29"`). **Cấm** cấu hình `DurationSec >= 86400` (`24h`), vì `TimeSpan.Hours` sẽ quay vòng về `"0:00"`!

---

## 4. Client Caller, NGUI Buffer, Cache & OG Quirk Check

1. **`RWD.TRS[0]` Anti-NRE (`TreasureTargetInfoBase_Reward__Init`, `exportAOJP.c:3876251`):**
   - Client truy cập trực tiếp `RWD.TRS[0]` không kiểm tra độ dài mảng. Mọi tuyến `Enabled = true` trong `TreasureHuntCatalog.csv` **bắt buộc** có `TreasurePool.Length >= 1` (`GameConfigStore.LoadTreasureHuntCatalog` hoặc validation test phải bảo đảm).
2. **`HFM.FRM[0]` trong `Repeat-Instant` (Giữ nguyên bản vá §55):**
   - Khi `StartHunt(RTN=1)` hoàn tất tức thời, `API.HUNT.HFM.FRM` **bắt buộc** giữ snapshot `completedMembers` (không trả rỗng) để `TreasureResult__OnRetry` gửi lại chính xác tổ đội cũ qua `Summary → member/Choose → Start`. Trong DB, slot vẫn reset sạch (`Idle, Members=[]`), nên `com/hunt/Status` trả `STS=0, FRM=[]` đúng chuẩn.
3. **`Recommend` trả `FRM = []` (Không Crash — Đã xác minh OG):**
   - Khi người chơi chưa có đồng hành nào rảnh ngoài Hero (`DF=1`) và Battle Party (`ROLETYPE=1`), `com/hunt/Recommend` trả `ERR=0`, `HUNT.HFM.FRM=[]`, `HUNT.HRT=[0,0,0]`.
   - Cả `TreasurePreparation___OnRecommend_m__0` (`exportAOJP.c:3871012`) lẫn `TreasurePartyEdit___OnRecommend_m__9` (`L3869138`) đều kiểm tra `FRM.Count == 0` và mở `DialogCommon.CreateOKDialog` báo không có nhân vật khả dụng — **0 NRE, 0 kẹt input**.
4. **`TreasureSuccessRate` Animation & 0-Rate (`exportAOJP.c:3868798–3869064`, `3875381–3875452`):**
   - `Init(rate, immidiate)` cộng tổng `sum = sum(r.RATE)`. Khi `sum < 1` (cả 3 đều `0`): đặt `m_afTargetValue[0..2] = 0f` (`fillAmount = 0` nếu `immidiate == true`, ngược lại `Lerp` mượt về `0f` ở `Update`), đồng thời `FindAll(x => x.RATE > 0)` có `Count == 0` → tự động `SetActive(false)` nhãn phần trăm & khung chữ. Khi đạt `ESS=1` (`sum == 10000`), hoạt ảnh `Lerp` quét vòng tròn màu (`#87DD96` Success / `#F9D975` Great / `#F4BAC7` Super) và hiện tỷ lệ mượt mà.
5. **Thứ tự `JoinCondition` với `TYPE = 8` (`EquipOrItem`):**
   - `TreasureTargetInfoBase_Bonus__Init` (`L3876073`) lọc `TYPE < 5`, trong khi `InitCheck` (`L3876085`) duyệt theo chỉ số không lọc `TYPE < 5`. An toàn miễn là điều kiện `TYPE = 8` (trên Event `1001..1010`) luôn đặt ở cuối danh sách `ConditionsSpec` (`CNDID = 4`) sau các điều kiện `TYPE < 5` — hiện tại CSV đã tuân thủ đúng.
6. **OG Client Quirk #1 (`TreasureManager___InitTalk` fallback `ROLETYPE == 1`):**
   - Khi cả 3 slot Treasure đang `Idle` và người chơi chưa có nhân vật `ROLETYPE == 0` rảnh ngoài Battle Party, client chủ động fallback (`m__4`, `L3865838`) hiển thị một thành viên Battle Party đứng nói chuyện bên phải sảnh Treasure. Đây là hành vi chuẩn của APK gốc (`master/treasure.json` có đủ `41` mục gồm `iCharaID = 0, 1, 2` + `39` đồng hành) — **không phải lỗi**.
7. **OG Client Quirk #2 (`TreasureDialogImmidiate` trôi thời gian):**
   - Nếu người chơi mở hộp thoại "Về ngay" lúc slot đang chạy và để mở nhiều giây/phút trước khi bấm Xác nhận, server tính `remainSec` theo `DateTime.UtcNow` tại thời điểm nhận request — có thể trừ ít hơn `1` Cole (hoặc `0` Cole nếu đã hết giờ), luôn có lợi cho người chơi và an toàn.
8. **NGUI Buffer, URL Cache & Relaunch #2:**
   - Định dạng thời gian `TM` / `LEFTTM`: `"8:00"` / `"08:00"` nằm gọn trong giới hạn `UILabel` của `UI_Treasure_Root.prefab` (placeholder gốc `"29:29"`).
   - Không chạm `AssetBundle`, `version.dat`, Banner URL hay `PlayerPrefs`; không phát sinh rủi ro cache Relaunch #2. Với `T-C`, chỉ cập nhật `loc_table.bin` qua `--compile --only-table` (`0` đụng `bundles/en/` và `banners/en/`).

---

## 5. OG Data Provenance Matrix (Zero Fabrication)

### 5.1 `[Xác minh OG]` — Đã kiểm chứng trực tiếp từ 5+3 nguồn
| Hạng mục | Nguồn xác minh cụ thể | Kết luận chuẩn OG |
|---|---|---|
| Hero `DF = 1` bị cấm đi Treasure Hunt | `exportAOJP.c:3867317` (`TreasurePartyEdit__GetFilter`), `L3869318` (`_GetFilter_m__B`) | Luôn `RemoveAll(m => m.DF == 1)`. |
| Battle Party (`ROLETYPE == 1`) bị cấm đi Treasure Hunt | `exportAOJP.c:3685379` (`PartyMember__IsEnableTreasure`), `L3867502–3867539` (`TreasurePartyEditMemberTarget__Init`), `L3869302` (`_GetFilter_m__A`) | `IsEnableTreasure` trả `false` khi `ROLETYPE == 1`; phủ nhãn `編成中` và tắt nút. |
| Khóa 2 chiều `ROLETYPE == 2` trên Battle Party & Trang bị | `exportAOJP.c:3660164–3660266` (`PartyEditFormationTarget__Init`), `L3637937` (`EquipmentManager__GetEditableMemberList`), `L4109710` (`PartyTopManager__SetMode`) | Nhân vật `ROLETYPE == 2` hiện nhãn `探索中`, khóa đổi Battle Party & ẩn khỏi màn chỉnh trang bị Home. |
| Hợp nhất `PTY` qua `ResponseDataCommon` | `exportAOJP.c:3555998–3556004`, `L3557110–3557530` (`GameStateManager__ModifyPartyInfo`) | Mọi API trả `PTY != null` đều cập nhật `MMB` (gồm `ROLE`), `FRM`, `EQ` ngay trên client. |
| `HRT` trả `0/0/0` khi chưa đạt `ESS=1` / trống đội | `atelier_online_data_unpack/public/{jp,en,tw}/aoserver/nat/api/com/hunt/Summary` + `exportAOJP.c:3868798–3869064` (`TreasureSuccessRate__Init`) | Cả 3 capture OG đều trả `[{SCS:1,RATE:0},{SCS:2,RATE:0},{SCS:3,RATE:0}]`; client tự ẩn nhãn `%` và `fillAmount = 0`. |
| Thứ tự thẻ danh sách & hiện tượng "10 phút" | `exportAOJP.c:3876636–3876691` (`TreasureTargetList___Init_m__0`), `L3869959–3869973` (`TreasureTargetItem__Init`), ảnh live `01_treasure_idle_routes.png` | Sắp xếp `101, 102, 103` lên đầu (đều `0:10`); khung nhìn chưa cuộn chỉ thấy `2.3` thẻ; `201..303` (`0:30..5:00`) nằm bên dưới. |
| Danh sách tuyến OG & mốc tối đa `5 tiếng` | Capture `com/hunt/Summary` (`JP`: 19 tuyến `101..303 + 1001..1010`; `EN`: 9 tuyến `101..303`; `TW`: 9 tuyến `101..303`) | Tuyến thường trực tối đa là `5h (18000s)`; `INSWTH` là `1 Cole / 600s` và `1 Ticket (DF=55) / TM`. |
| `お宝詳細` hiển thị nguyên `RWD.TRS` | `exportAOJP.c:3864164` (`TreasureFeatureList__Init`), `L3876332` (`TreasureTargetInfoBase_Reward__Init`), capture OG `com/hunt/Summary` | OG trả nguyên `8–16` phần tử `TRS` (đủ biến thể Trait `102107..102111`); client tự dedupe `ITM` trên thẻ ngoài. |
| 16 MessagePack Formatters & `JoinCondition.TYPE` | `exportAOJP.c` (16 `*Formatter__Deserialize`), `dump.cs`, `L3876073` (`TreasureTargetInfoBase_Bonus__Init`) | 100% khớp 0-based keys; `MinLv = 4` (`api.md` có lỗi gõ chữ `TYPE: 5`, bản thực tế là `4`). |
| Badge Học viện, Danh hiệu & Daily Mission | `exportAOJP.c:3523838, 3526939` (`AcademyLauncher__UpdateTreasureBadge`), `master/degree.json` (`1,647` mục), `DailyMissionCatalog.csv` | Badge đọc `STS == 2` từ `com/hunt/Status`; 0 danh hiệu đếm Treasure Hunt; Daily Mission `DF=2,3,5,6` đếm lúc `StartHunt`. |

### 5.2 `[Thiếu Data OG / Server-Only]` — Quyết định Đã Khóa (`v1.1 Approved`)
| # | Hạng mục Server-Only | Thiếu gì trong 5+3 nguồn OG? | Quyết định Đã Khóa |
|---|---|---|---|
| **D1** | **Phân bậc thời gian tới `8 tiếng`** | Không có tuyến `28800s (8h)` nào trong capture `JP/EN/TW` (mốc cao nhất OG là `5h = 18000s`). | **ĐÃ CHỐT `T-C`:** Giữ nguyên `100%` OG `101..303` (`10m..5h`) & `1001..1010`; thêm `3` tuyến Endgame `8h (28800s)` mới `401, 402, 403` + `SRV_HUNT_401..403_NAME` (`--only-table`). |
| **D2** | **Gói Deep Audit `P1` (`A1`, `A2`, `A3`)** | Server-side storage & sync (`A1`: đồ trang bị mới chưa mặc `EC=0` vào `RCK`; `A2`: bỏ `GroupBy` ở `BuildHuntRewardPreview` chuẩn OG; `A3`: trả `PTY` ở `hunt/Status`). | **ĐÃ CHỐT `A1-all + A2 + A3`:** Sửa cả `TreasureService.AddHuntRewardItemLocked` VÀ sibling `QuestService.ReceivePresents`, bỏ `GroupBy` trên `TRS`/`ITM`, và trả `PTY` ở `com/hunt/Status`. |
| **D3** | **Công thức chia tỷ lệ & số lần quay rơi đồ (`Roll`)** | Tỷ lệ chia `70% Great / 30% Super` khi đạt `ESS=1` và số roll thưởng (`2/3/4` normal, `0/1/2` rare) là logic server-only của server gốc đã đóng. | **ĐÃ CHỐT `R1`:** Trả `HRT = [0, 0, 0]` khi `0` NV hoặc thiếu `ESS=1`; giữ `7000/2000/1000 + RATEBNS (70/30)` khi đạt `ESS=1`. |
| **D4** | **Xử lý Legacy Save đang `Running/Completed` có `DF=1` / Battle Party** | Không có quy chuẩn OG vì server gốc không cho phép trạng thái này xảy ra. | **ĐÃ CHỐT `Preserve Legacy Hunts` (§3.1.B.4):** Giữ nguyên slot `Running/Completed` cũ để không mất Ether/quà/EXP, ưu tiên `BattleParty (1) > ActiveHunt (2)` trong `SyncMemberRolesLocked`, chỉ dọn `DF=1`/Battle Party khỏi slot nháp `Idle` trong `ReconcileOnLoadLocked`. |

---

## 6. Acceptance Criteria (`AC-01` .. `AC-12`)

| ID | Hạng mục & Điều kiện Nghiệm thu (Testable) | Tầng Kiểm chứng & Bằng chứng Bắt buộc (`prd-online-tester`) | Vai trò thực thi |
|---|---|---|---|
| **AC-01** | **Lỗi #1 — Cấm Hero `DF = 1`:** `com/hunt/Recommend`, `com/hunt/member/Choose` (cả `/MemberChoose`), và nhánh fallback `com/hunt/Start` **không bao giờ** chọn hoặc chấp nhận `DF == 1`. Gửi thủ công `[NO:1, DF:1]` qua `member/Choose` bị lọc bỏ (trả `FRM=[]`). | Tầng 1 (`SmokeTest` assertions mới + cập nhật `Suite05`/`Suite20`) + Tầng 2 MuMu (bấm `おすすめ編成` / Auto Party và chụp PNG xác nhận không có Hero). | `dev-server` |
| **AC-02** | **Lỗi #2 — Cấm Battle Party (`ROLETYPE == 1`):** `Recommend`, `member/Choose`, và fallback `Start` loại bỏ **toàn bộ** nhân vật đang nằm trong `s.Party.FRM`. Khi không còn đồng hành rảnh nào (`candidates.Count == 0`), `Recommend` trả `ERR=0, FRM=[], HRT=[0,0,0]` và `Start` trả `ERR=1` (không trừ Ether). | Tầng 1 (`SmokeTest`: kịch bản chỉ có Battle Party vs có thêm 5 đồng hành nhàn rỗi) + Tầng 2 MuMu (PNG màn `TreasurePartyEdit` hiện phủ `編成中` và Auto Party chỉ chọn nhân vật ngoài Battle Party; test thêm tài khoản không còn nhân vật rảnh bấm Auto Party hiện hộp thoại OK không crash). | `dev-server` |
| **AC-03** | **Lỗi #3a — `SyncMemberRolesLocked` & Trả `PTY` mọi luồng Hunt (`A3`):** Khi `Start(RTN=0)` thành công, response chứa `PTY != null` với các thành viên Hunt có `ROLETYPE=2, FID=slot.Fid, ROLETM=cmpDt` (JST non-empty); khi `Result(RTN=0/1)` hoặc `Result(RTN=2 Retire)` hoàn tất, response chứa `PTY != null` reset về `ROLETYPE=0, FID=0, ROLETM=""`; `Start(RTN=1)` giữ `ROLETYPE=0`; và `POST /com/hunt/Status` gọi `SyncMemberRolesLocked` & trả `PTY != null` đồng bộ. | Tầng 1 (`SmokeTest` kiểm từng field `ROLETYPE`, `FID`, `ROLETM` trên `Start(0)`, `Start(1)`, `Result(0/1)`, `Result(2)`, `Status`) + Tầng 2 MuMu (log API + PNG). | `dev-server` |
| **AC-04** | **Lỗi #3b — Chặn 2 chiều Battle Party & Dọn nháp `Idle`:** Cả 4 route `party/member/Choose` (`home`, `field`, `dungeon`, `village`) trả `ERR=1` (giữ nguyên `FRM` & trả `PTY` synced) nếu request chứa `DF` đang trong slot Hunt `Running/Completed`; khi đổi Battle Party hợp lệ, trả `PTY` có `ROLETYPE` mới ngay lập tức và tự động xóa thành viên vừa vào Battle Party khỏi mọi slot nháp `Idle`. | Tầng 1 (`SmokeTest` kiểm đủ 4 nhánh `home/field/dungeon/village` + kiểm dọn nháp `Idle`) + Tầng 2 MuMu (vào Battle Party Edit ngay sau `Start(RTN=0)` chụp PNG thấy nhãn **`探索中`** khóa nút, vào Equipment thấy nhân vật ẩn; sau `Retire` vào lại Battle Party Edit chụp PNG thấy mở khóa ngay mà **không** cần relog!). | `dev-server` |
| **AC-05** | **Lỗi #3c — Legacy Save Reconciliation:** Load save cũ có (a) slot `Idle` chứa `DF=1` + Battle Party member → tự dọn sạch; (b) slot `Running` cũ chứa `DF=1` + Battle Party member + đồng hành rảnh → không xóa `slot.Members`, `SyncMemberRolesLocked` giữ `ROLETYPE=1` cho Battle Party (không khóa trận đấu) và `ROLETYPE=2` cho đồng hành rảnh, gọi `Result(RTN=1)` nhận đủ quà/EXP và dọn sạch slot. | Tầng 1 (`SmokeTest` seed JSON save cũ trên DB SQLite, evict cache & reload kiểm toàn bộ trạng thái). | `dev-server` |
| **AC-06** | **Lỗi #4 (`R1`) — Bánh tròn Tỷ lệ `HRT`:** `BuildHuntSummary`, `BuildIdleSlotHuntInfo`, `ChooseHuntMembers` (khi `FRM=[]` hoặc chưa đủ `ESS=1`), và `RecommendHuntMembers` (khi chưa đủ `ESS=1`) đều trả `HRT = [{SCS:1,RATE:0},{SCS:2,RATE:0},{SCS:3,RATE:0}]`. Ngay khi đội đạt đủ `ESS=1`, trả tổng `RATE == 10000` đúng công thức `7000/2000/1000 + RATEBNS (70/30)`. | Tầng 1 (`SmokeTest`: trống → 1 NV thiếu `ESS` → 2 NV đạt `ESS` → đạt thêm bonus → gỡ bớt NV tụt dưới `ESS` về lại `0/0/0`) + Tầng 2 MuMu (PNG biểu đồ tròn trống `0` không có nhãn `%` lúc mở tuyến mới & thiếu `ESS`, sau đó bấm Auto Party thấy vòng tròn `Lerp` chạy lên đúng % + màu). | `dev-server` |
| **AC-07** | **Phân bậc Thời gian `T-C` (`12` tuyến default `101..303` + `401..403`):** `com/hunt/Summary` mặc định trả **`12` tuyến thường trực** (`101..303` giữ nguyên OG `600/1800/3600/7200/18000s` + `401..403` với `TM=28800, LEFTTM=28800, DEPWTH=2:1800, INSWTH=[1:600, 55:28800]`, `MinLv 70×3 / MinLv 80×1 / TotalLv 300 / CharaCnt 5`, Cole-skip = `48` Cole); dòng 2 `TreasureHuntCatalog.csv` ghi rõ `DurationSec < 86400` & `InstantCosts`; mọi tuyến `Enabled=true` có `DurationSec < 86400` và `TreasurePool.Length >= 1`. `localization/Localization.csv` có đủ `SRV_HUNT_401..403_NAME` (JP/EN/VI), compile bằng `build_localization.py --compile --only-table` + `--verify` PASS với **0 thay đổi** ở `bundles/en/` và `banners/en/` (`Suite17/18` PASS, 0 JP leak ở EN mode). | Tầng 1 (`Suite05` assert `12` tuyến & `401..403` `TM=28800` + `Suite17/18` + `build_localization.py --verify`) + Tầng 2 MuMu (cuộn xuống cuối danh sách Hunt chụp PNG hiển thị `301..303` `5:00` và `401..403` **`8:00`** rõ nét không cắt chữ, mở hộp thoại bỏ qua xác nhận `48` Cole / `1` Ticket). | `dev-server` + `dev-client` |
| **AC-08** | **Deep Audit `A1-all` — Trang bị thưởng chưa mặc (`EC=0`) vào `RCK`:** Cả `TreasureService.AddHuntRewardItemLocked` (vd `40030089 トレジャーリング`) **VÀ** sibling `QuestService.ReceivePresents` (nhận quà Present Box chứa trang bị `CATEG 20..49`) đều thêm trang bị mới (`EC=0`) vào `s.Inventory.RCK` (KHÔNG vào `s.Inventory.EQU`), tăng đúng `INFO.RCK.CNT`, và trang bị được bình thường ở Equipment. | Tầng 1 (`SmokeTest` xác minh trực tiếp trong JSON DB + `INV_ADD.RCK` + `INFO.RCK.CNT` cho cả Treasure Hunt lẫn Present Box). | `dev-server` |
| **AC-09** | **Deep Audit `A2` — `お宝詳細` hiển thị đủ biến thể Trait:** `BuildHuntRewardPreview` trả nguyên toàn bộ phần tử `TreasurePool` và `ItemPool` không `GroupBy(Df)`: tuyến `203` & `301..303` trả đủ **`5` dòng** `10950010` (Trait `102107..102111` — *Skill Boost Lv.7..11*), tuyến `401..403` trả đủ **`4` dòng** `10950010` (Trait `102108..102111` — *Skill Boost Lv.8..11*). | Tầng 1 (`SmokeTest` assert `RWD.TRS.Count(x => x.DF == 10950010) == 5` trên `203`/`301` và `== 4` trên `401`) + Tầng 2 MuMu (mở cửa sổ `お宝詳細` trên `203`/`301` hoặc `401` chụp PNG thấy đủ các dòng Trait). | `dev-server` |
| **AC-10** | **Hồi quy `Repeat-Normal` & `Repeat-Instant` (§55) + `Sparse NO` (§52):** Chuỗi `Start(RTN=1)` → `Repeat-Instant` 2 vòng liên tiếp → `Repeat-Normal` → `Retire` với đội hợp lệ (`DF != 1`, ngoài Battle Party, hỗ trợ `Sparse NO` `1..5`) hoạt động trọn vẹn, giữ đúng `HFM.FRM`, trừ đúng phí Cole/Ticket, cộng đúng EXP/Items/DailyMission. | Tầng 1 (`Suite05` & `Suite20` `20O` cập nhật đội hợp lệ, PASS 100%) + Tầng 2 MuMu (bấm lặp lại ngay từ màn `TreasureResult` và kiểm `AUDIT_EXIT=0`). | `dev-server` |
| **AC-11** | **Hồi quy Tính năng Lân cận (Adjacent Regression):** Không làm hỏng (a) New Game & Tutorial (`30029999`, `3` công thức, `3` ủy thác, Hero `2★/20`); (b) Battle Party & Equipment ở Home/Field/Dungeon/Village; (c) Daily Mission `5/5` + Present Box + Shop + Gacha dup `×10`; (d) Học viện Treasure Badge (`STS == 2` hiện chấm đỏ, nhận xong tắt chấm đỏ). | Tầng 1 (Full `AOOfflineServer.SmokeTest` — tất cả `Suite01..Suite20` PASS, `FAIL=0, CatchAllCount=0`) + Tầng 2 MuMu (chụp PNG Học viện badge + kiểm Battle ngoài Field bằng Battle Party khi slot Hunt đang chạy). | `tester` |
| **AC-12** | **Build Sạch & Bảo toàn File Bảo vệ:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`), `verify_bundle.py --manifest --check-known` PASS, `build_localization.py --verify` PASS (`0` diff ở `bundles/en/` và `banners/en/`); toàn bộ file bảo vệ (Dev DB active, baseline checkpoint, APK, EN OBB / PC Caches) giữ nguyên SHA-256; không sinh file rác git-tracked. | Tầng 1 command logs + SHA-256 checksums + Tier-2 MuMu chạy hoàn toàn trên DB clone cô lập. | `tester` / `qa` |

---

## Change History
| Ngày | Phiên bản | Trạng thái | Ghi chú |
|---|---|---|---|
| `2027-01-01` | `v1.0` | `Awaiting User Decision` | Hoàn tất kiểm toán 5+3 nguồn OG cho Treasure Hunt, đặc tả 4 lỗi cốt lõi (`R1` đã khóa cho Lỗi #4), giải mã hiện tượng "10 phút", thiết kế 3 phương án thời lượng tới `8h` (`T-A/T-B/T-C`) kèm biểu đồ Mermaid, phát hiện thêm 3 hạng mục Deep Audit `P1` (`A1/A2/A3`) và lập bảng `AC-01..AC-12`. |
| `2027-01-01` | `v1.1` | `Approved` | User chốt toàn bộ **`D1 = T-C`** (giữ OG `101..303` + thêm `401..403` `8h = 28800s` + `SRV_HUNT_401..403_NAME` `--only-table`; đã xác minh `12/12` `ItemDF` Area 6–7 & `7/7` Trait trong `master/item.json`/`Localization.csv`), **`D2 = A1-all + A2 + A3`** (`TreasureService` + sibling `QuestService.ReceivePresents`, bỏ `GroupBy` ở `BuildHuntRewardPreview`, trả `PTY` ở `com/hunt/Status`), **`D3 = R1`**, **`D4 = Preserve Legacy Hunts`**; khóa chặt `AC-03`, `AC-07`, `AC-08`, `AC-09`, `AC-12`. |
