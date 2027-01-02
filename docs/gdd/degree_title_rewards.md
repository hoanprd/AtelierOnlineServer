# GDD: Hệ thống Quà Thưởng Kèm Danh Hiệu / Nhiệm Vụ Thường (`DegreeMissionRules.csv` — Hướng A)

- **Status:** `Approved`
- **Version:** `v1.1.2`
- **Scale:** `M`
- **Target Release:** `v1.0.5` (Local Dev — không tự đóng gói Patch/commit khi chưa có lệnh)
- **Owner:** `prd-online-gd`
- **Date:** `2027-01-01`
- **Related Roadmap / Docs:** [docs/feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md), [config/table/DegreeMissionRules.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DegreeMissionRules.csv), [src/AOOfflineServer/Game/Services/DegreeService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/DegreeService.cs), [src/AOOfflineServer/Game/Services/DailyMissionService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/DailyMissionService.cs)

---

## 1. Problem / Feature Summary & Scope

### 1.1 Bối cảnh & Yêu cầu Người dùng
Trên ảnh chụp thực tế bản **Atelier Online OG (EN)** tại màn **`Mission → Normal`** (`UI_QuestMission_Wid`), mỗi danh hiệu (`DegreeMissionInfo`) hiển thị dải **5 ô Clear Reward** bên phải thẻ nhiệm vụ — ví dụ trong ảnh OG EN:
- `DF=8010` — *The Marvelous and Wonderful Secret Base!* (`不思議でステキな秘密基地！`, Event `TYP=5, RTY=5`): **`10,000` Ether**
- `DF=8011` — *Junior Base Builder* (`初級基地コーディネーター`, Event `TYP=5, RTY=5`): **`1,000` Ether**
- `DF=8015` — *Merry Christmas!* (`メリークリスマス！`, Event `TYP=5, RTY=4`): **`5,000` Ether**

Hiện tại trong `AOPrivateServer`:
1. `DegreeService.BuildTitleMissions` đã xây dựng đầy đủ `DegreeMissionInfoData` (gồm cả `RWD_ITM`, `RWD_WTH`, `STPS[].RWD_ITM`, `STPS[].RWD_WTH`) và đọc sẵn 2 cột `RewardItems`, `RewardWealth` từ `config/table/DegreeMissionRules.csv` (**810 dòng** đang hoạt động).
2. Tuy nhiên toàn bộ 810 dòng trong `DegreeMissionRules.csv` hiện **đang để trống cột thưởng**, và `DegreeService` **chưa có cơ chế đánh giá và tự động phát quà vào Hộp Quà (`Present Box`)** khi người chơi đạt mốc danh hiệu (tương tự `DailyMissionService.DeliverDailyMissionRewardToPresentBoxLocked`).
3. Người dùng đã chọn **Hướng A** — kích hoạt hệ thống thưởng đầy đủ cho **810 mốc Normal Mission / Title** hiện hành qua `config/table/DegreeMissionRules.csv` với bảng thưởng cân bằng theo kinh tế `AOPrivateServer` và **100% tùy chỉnh được bằng CSV**.

### 1.2 Đối chiếu 3 Danh hiệu Sự kiện trong Ảnh OG (`8010`, `8011`, `8015`)
- **`[Xác minh OG]`** Tra cứu trực tiếp `E:\PostGitHub\atelier_online_data_unpack\public\jp\export\master\degree.json` (`1,647` dòng; `TYP`: `{0: 42, 1: 522, 2: 21, 4: 37, 5: 969, 6: 56}`):
  - `DF=8010` (`STP=1, TYP=5, RTY=5`): `不思議でステキな秘密基地！` — *イベント『不思議でステキな秘密基地！』をクリア*
  - `DF=8011` (`STP=1..4, TYP=5, RTY=5`): `初級/中級/上級/特級基地コーディネーター` — *秘密基地を作り上げた*
  - `DF=8015` (`STP=1, TYP=5, RTY=4`): `メリークリスマス！` — *イベント『学園のクリスマス2019』をクリア*
- Cả 3 đều thuộc nhóm **Event Degree (`TYP=5`)** (cần hệ thống Secret Base / Event Christmas 2019), **không nằm trong 810 rule thường trực** của `DegreeMissionRules.csv`. Tuy nhiên con số **`1,000` / `5,000` / `10,000` Ether** ở hạng `RTY=4..5` từ ảnh OG là **mốc tham chiếu định lượng chuẩn OG** cho thang thưởng Ether trong thiết kế đợt này.

### 1.3 Phạm vi (In-Scope & Out-of-Scope)
- **In-Scope:**
  1. Thiết kế & nạp bảng phần thưởng phân tầng (Tiered Reward Matrix) vào 2 cột sẵn có `RewardItems` & `RewardWealth` của `config/table/DegreeMissionRules.csv` cho **809/810 dòng** (cố ý để trống `DF=11, Step=0` *Apprentice Alchemist / Alchemy Lv 1* để bảo vệ tuyệt đối New Game).
  2. Xây dựng hàm đánh giá & phát thưởng idempotent `DegreeService.EvaluateAndGrantDegreeRewardsLocked(PlayerGameState s)` tự gửi quà vào Hộp Quà (1:1 split chuẩn OG Pitfall #24/#33), kèm trường lưu vết `PlayerGameState.GrantedDegreeSteps` (`HashSet<string>` `"df:step"`).
  3. Gắn hook gọi `EvaluateAndGrantDegreeRewardsLocked(s)` tại mọi điểm biến đổi của toàn bộ **14 `AoDegreeMetricKind`** (giữ nguyên kiến trúc phân tầng không chu trình Layer 0–4) và bảo đảm các endpoint liên quan trả `PNT` (`LIST != null`) để chấm đỏ Hộp Quà cập nhật ngay lập tức.
  4. Xử lý bản địa hóa tên danh hiệu JP/EN trong nội dung thư Hộp Quà (`SRV_TTL_DEGREE_REWARD`, `SRV_MSG_DEGREE_DESC_FMT`, `MST_degree_*_NAME` đóng gói vào `loc_table.bin` qua `--compile --only-table`, 0 thay đổi bundle EN).
  5. Triển khai chính sách di chuyển save cũ (**Legacy Save Migration — ĐÃ CHỐT `M-C` Aggregated Catch-Up**, token `"degree_rewards_init_v1"`, chi tiết tại §3.5 & §5.2).
  6. Bổ sung kiểm thử tự động `SmokeTest` (`Suite23_DegreeTitleRewardsAudit.cs` hoặc mở rộng suite hiện hữu) + kiểm chứng MuMu Tier-2 Live E2E & Relaunch #2.
- **Out-of-Scope (Cấm làm trong đợt này):**
  - Không thêm các Event Degree (`TYP=5`, vd `8010/8011/8015` Secret Base) vào `DegreeMissionRules.csv` trong phạm vi 810 rule thường trực (ghi nhận làm backlog riêng nếu sau này mở Secret Base).
  - Không sửa APK, không sửa AssetBundle (`CustomBundles/`, `localization/compiled/bundles/en/`), không thay đổi `PlayerDatabase.CurrentSchemaVersion` (`= 1`).
  - Không đóng gói `AO_Patch_v1.0.5.zip`, không `git commit` / `git push` cho đến khi người dùng yêu cầu.

---

## 2. Verified Client-Server Flow & Exact Routes / 0-Based Schemas

### 2.1 Luồng Client-Server Chuẩn OG (`[Xác minh OG]`)

```mermaid
sequenceDiagram
    participant C as Unity Client (v3.15.3)
    participant API as Gameplay Endpoints<br/>(Battle/Field/Quest/Alchemy/Grow/Gacha/Treasure)
    participant DEG as DegreeService (Layer 1)
    participant GSM as GameStateManager<br/>(ModifyResponseData)

    C->>API: Gameplay Action (BattleFinish / FieldGather / QuestAchieve / AlchemyAlter / GrowPotionApply / GachaLot...)
    API->>DEG: EvaluateAndGrantDegreeRewardsLocked(s)
    Note over DEG: 1. Gate: s.ClearedQuestDfs.Contains(100001001)<br/>2. Guard: skip DF=1001 unless HardMode unlocked (Ch.>=31)<br/>3. For each cleared step not in s.GrantedDegreeSteps:<br/>   Mark granted + append 1:1 PresentInfo (Item/Wealth)
    API-->>C: ResponseDataCommon { ..., PNT = { CNT, LIST } }
    C->>GSM: ModifyResponseData(res)
    Note over GSM: if (res.PNT != null && res.PNT.LIST != null)<br/>  m_iPresentNum = res.PNT.CNT<br/>  LauncherBase.UpdateBadge(present=true)

    C->>API: POST /aoserver/nat/api/com/mission/Title
    API->>DEG: BuildTitleMissions(account)
    Note over DEG: Returns DegreeMissionInfo[]<br/>Top-level RWD_ITM/RWD_WTH = activeRule rewards<br/>STPS[i].GVN = granted ? 1 : 0
    API-->>C: MissionTitleResponse { API = DegreeMissionInfo[], PNT }
    C->>C: MissionBar.Init(DegreeMissionInfo)<br/>ItemBarList.MakeObject(info.RWD_ITM, info.RWD_WTH)
    Note over C: Tap icon -> MissionBar.OnRewardDetail(ItemBar)<br/>ItemDF>0 -> ItemDetailWindow.Init(...)<br/>Wealth -> MasterWealth.Find(df) -> DialogCommon
```

### 2.2 Xác minh Mã Nguồn Gốc Client (`exportAOJP.c` & `dump.cs`)
1. **Không có API Claim riêng cho Normal Mission (`[Xác minh OG]`):**
   - Trong `dump.cs`, nhóm `APIComMission*` chỉ có đúng 2 class: `APIComMissionDaily` (`com/mission/Daily`) và `APIComMissionTitle` (`com/mission/Title`, `dump.cs:337399`). Toàn bộ quà thưởng nhiệm vụ Daily lẫn Title/Normal trên OG đều do **server tự phát vào Hộp Quà (`PresentList`)** khi đạt mốc.
2. **`MissionBar__Init(DegreeMissionInfo)` (`exportAOJP.c:3606714–3606965`):**
   - Tra Master cục bộ bằng `MasterDegree__Find(master, info.DF, info.NXT)` (`L3606754`) để lấy `NAME`/`DESC` (trên APK EN/JP sẽ hiển thị tên/mô tả đúng ngôn ngữ từ Master bundle của client; nếu không tìm thấy mới fallback sang `info.NAME`/`info.DESC` của server tại `L3606785–3606786`).
   - Đọc tiến độ `"{CNT}/{BDR}"` (`L3606811–3606823`), kiểm tra hoàn thành toàn bộ qua `DegreeMissionInfo__IsAchieve` (`exportAOJP.c:4050107`: `return info.NOW == info.NXT;`).
   - Khi `IsAchieve() == true`: thanh tiến độ ép `1.0f` (`L3606831`) và bật `m_goAchieveIcon` (con dấu *CLEAR / 達成*, `L3606870`).
   - **Nguồn dữ liệu quà hiển thị trên thẻ:** `ItemBarList__MakeObject(m_scrItemBarList, info.RWD_ITM [+0x34], info.RWD_WTH [+0x38], 0)` (`L3606881–3606883`). Client **đọc trực tiếp `RWD_ITM` & `RWD_WTH` ở cấp top-level `DegreeMissionInfo`**, **không** đọc từ `STPS[i]` (nhưng vẫn cần điền đầy đủ `STPS[i]` để khớp chuẩn schema & phục vụ kiểm tra nội bộ).
   - Khi `allDone == true`: `DegreeService` đặt `activeRule = ordered[^1]` (step cuối cùng), `NOW = NXT = activeRule.Step`, `RWD_ITM`/`RWD_WTH` = phần thưởng của step cuối cùng → thẻ vẫn hiển thị icon quà Clear Reward bên cạnh dấu *CLEAR*, khớp 100% ảnh chụp OG EN!
   - Sau `MakeObject`, vòng lặp `0..UseCount-1` bật tương tác (`ItemBar.SetEnableSelect(true)`) và gắn sự kiện bấm `MissionBar.OnRewardDetail` (`L3606884–3606960`).
3. **`ItemBarList__MakeObject` (`exportAOJP.c:3519804–3519934`):**
   - Kiểm tra null-safe chuẩn trên cả `itemAry` (`if (param_2 != 0 && len > 0)`) và `worthAry` (`if (param_3 != 0 && len > 0)`), đồng thời bỏ qua phần tử `null`. Mảng rỗng `[]` hoạt động an toàn 100%.
   - Với mỗi `RewardItem`: gọi `MasterItemList__Load(df)` → chỉ sinh `ItemBar` nếu `df` tồn tại trong `master/item.json`, gọi `ItemBar__Init(df, qty, trt, cnt, 0, 0, 0)`.
   - Với mỗi `RewardWorth`: gọi `ItemBar__Init(wealthDf, cnt, 1)` (`exportAOJP.c:3518769–3518915`), trong đó **tra bắt buộc `MasterWealth.Find(wealthDf)`** (`L3518796` — **NULL = NRE CRASH** tại `L3518799`!) rồi lấy `record.ICON` gọi `UIDefine__GetWealthIconPath(record.ICON)`!
4. **`MissionBar__OnRewardDetail(ItemBar target)` (`exportAOJP.c:3606414–3606481`):**
   - Nếu `target.ItemDF > 0`: mở `ItemDetailWindow__Init(itemDf, 1, quality, ..., specialSkill, 0)`.
   - Nếu `target.ItemDF <= 0` (là **Wealth**): gọi `MasterWealth.Find(target.Wealth)` (`L3606469`). **Nếu trả về `null`, client gọi `FUN_00e0fa50()` (HARD NRE CRASH)!** Nếu có, mở `DialogCommon__CreateDialog(record.NAME, record.DET)`.
   - **Hệ quả thiết kế bắt buộc:** 100% `RewardItem.DF` phải tồn tại trong `master/item.json` (và `TRT == 0` hoặc thuộc `master/skill.json`), 100% `RewardWorth.DF` phải tồn tại trong `master/wealth.json` kèm asset icon tương ứng.
5. **Cơ chế cập nhật Badge Hộp Quà trên Học viện (`GameStateManager__ModifyResponseData`, `exportAOJP.c:3556896–3557098` & `AcademyLauncher__UpdatePresentBadge`, `L3527590–3527660`):**
   - Sau **mọi** API kế thừa `ResponseDataCommon`, client kiểm tra:
     ```csharp
     if (res.PNT != null && res.PNT.LIST != null) {
         GameStateManager.Instance.m_iPresentNum = res.PNT.CNT; // offset +0x50
         updatePresentBadge = true;
     }
     LauncherBase.UpdateBadge(..., updatePresentBadge, ...);
     ```
   - `AcademyLauncher__UpdatePresentBadge` hiển thị chấm đỏ + số `m_iPresentNum` khi `m_iPresentNum > 0 && TutorialManager.GetFlag(28 [0x1c]) == true`.
   - **Phát hiện lỗ hổng đồng bộ `PNT` hiện hành:** Các endpoint sau hiện **chưa gửi `PNT`** (hoặc gửi có điều kiện), cần cập nhật để chấm đỏ Hộp Quà nhảy ngay lập tức khi đạt mốc danh hiệu mà không cần thoát ra `home/Enter`:
     - `AlchemyAndShopEndpoints.cs:617` (`GachaLot*`): đang gửi `PNT = lot.BEN.Count > 0 ? pnt : null` → đổi thành **`PNT = pnt`** (tránh trường hợp quay ra nhân vật `3..7` đạt `CharaOwned` nhưng `BEN.Count == 0` nên badge không nhảy).
     - `GrowEndpoints.cs` (`home/grow/potion/Apply`, `home/grow/food/Apply`, `home/grow/exceed/Apply`): chưa gửi `PNT` → bổ sung `PNT = pnt` từ `GetCommonSyncState` (bắt sự kiện lên cấp đạt mốc `OwnedCharaLevel` Lv 5..70!).
     - `AuthAndHomeEndpoints.cs:457` (`com/mission/Title`) và `QuestAndPartyEndpoints.cs` (`home/npc/quest/Talk`): bổ sung `PNT = pnt` để bảo đảm đồng bộ mới nhất.
     - *(Các endpoint `QuestDeliver`, `QuestAchieve`, `BattleFinish`, `FieldGather`, `DungeonGather`, `AlchemyConfirm`, `AlchemyAlter`, `TreasureStart/Result`, `HomeEnter`, `FairyPick` đều đã trả `PNT = pnt`.)*

### 2.3 Exact Route & 0-Based MessagePack Schema (Verified 1:1)
- **Route:** `POST /aoserver/nat/api/com/mission/Title` → `MissionTitleResponse` (kế thừa `ResponseDataCommon`, keys `[0..15]` lớp cha + `[16] API: DegreeMissionInfoData[]`).
- **`DegreeMissionInfoData`** (`DegreeMissionInfoFormatter`, `exportAOJP.c:2330001`, fixed array length `14` = `0x0e`):

| Key | Field | Type | Contract & Guard |
|---:|---|---|---|
| 0 | `DF` | `int` | `DegreeDF` từ `DegreeMissionRules.csv` / `degree.json` |
| 1 | `NOW` | `int` | Step cao nhất đã đạt (`0` nếu chưa đạt step nào; `== NXT` khi đã hoàn thành hết) |
| 2 | `NXT` | `int` | Step hiện hành (đang làm) hoặc step cuối (khi `allDone`) — truyền vào `MasterDegree.Find(DF, NXT)` |
| 3 | `BAS` | `int` | `Border` của step trước đó (`0` ở step đầu) |
| 4 | `BDR` | `int` | `Border` của `activeRule` |
| 5 | `CMP` | `int` | Phần trăm hoàn thành `0..100` (dự phòng khi `BDR <= 0`) |
| 6 | `CNT` | `int` | Giá trị tiến độ hiện tại (`BDR` nếu `allDone`) |
| 7 | `TYP` | `int` | `MasterDegree.TYP` (hoặc `MissionType`) — dùng lọc tab trong `MissionManager.MakeDegreeDispList` |
| 8 | `RTY` | `int` | Độ hiếm `1..5` |
| 9 | `NAME` | `string` | Fallback tên khi không có trong Master |
| 10 | `DESC` | `string` | Fallback mô tả khi không có trong Master |
| 11 | `RWD_ITM` | `RewardItemData[]` | Non-null (`[]` nếu không có item); tối đa `RWD_ITM.Length + RWD_WTH.Length <= 5` |
| 12 | `RWD_WTH` | `RewardWorthData[]` | Non-null (`[]` nếu không có wealth); mọi `DF` phải tồn tại trong `wealth.json` |
| 13 | `STPS` | `DegreeMissionStepData[]` | Danh sách từng step (`[0] STP`, `[1] RTY`, `[2] BDR`, `[3] NAME`, `[4] DESC`, `[5] CLR`, `[6] GVN`, `[7] RWD_ITM`, `[8] RWD_WTH`) |

- **`RewardItemData`** (`dump.cs:347459`): `[0] DF`, `[1] CNT`, `[2] QTY`, `[3] TRT`.
- **`RewardWorthData`** (`dump.cs:347480`): `[0] DF`, `[1] CNT`.
- **`PresentInfoData`** (`PresentListItem__Init`, `exportAOJP.c:3382442–3382994`, Pitfalls #24/#33):
  - **Tách 1:1 bắt buộc:** Mỗi `RewardItem` hoặc `RewardWorth` sinh **1 thư `PresentInfoData` riêng biệt** (`ITEM` và `WTH` không bao giờ cùng khác `null` trên 1 thư).
  - **Null strictly on unused arrays:** Thư Item → `ICON = 0`, `ITEM = [1 item]`, `WTH = null`, `CHR = null`. Thư Wealth → `ICON = knownWealthDfs.Contains(df) ? df : 0`, `ITEM = null`, `WTH = [1 wealth]`, `CHR = null`.
  - **Ngày hợp lệ:** `SND = NowJstString()`, `EPR = "2099-12-31 23:59:59"`.
  - **ID duy nhất:** `nextId = Math.Max(++s.NextItemId, (s.Presents.Count > 0 ? s.Presents.Max(p => p.ID) : 0) + 1); s.NextItemId = nextId;`.

---

## 3. Tiered Reward Matrix, CSV Config & Server Architecture

### 3.1 Thống kê Toàn bộ 810 Dòng `config/table/DegreeMissionRules.csv` (`[Xác minh OG + Workspace]`)

| # | `MetricKind` | `MissionType` | Số dòng | Số `DegreeDF` | Phân bố `Rarity` | Phạm vi `Border` | Mô tả nhóm |
|---:|---|---|---:|---:|---|---|---|
| 1 | `OwnedCharaLevel` | `Other` | **457** | 99 (`3001..3354`) | R1:160, R2:165, R3:132 | Lv `5..70` (33 NV) | Độ tin cậy / cấp độ của 33 nhân vật |
| 2 | `EnemyKindKillCount` | `Subjugation` | **125** | 25 (`1..148`) | R1:70, R2:20, R3:35 | `1..300` | Săn quái theo tộc (Puni, Goblin, Wolf, Ooze, Element, Kinoko...) |
| 3 | `KeySideQuestsCleared` | `Other` | **51** | 51 (`2002..2052`) | R1:51 | `1..18` Key Quests | Khóa mở Chương 2 → Chương 52 |
| 4 | `SpecificEnemyKillCount` | `Subjugation` | **40** | 8 (`81..156`) | R1..R5: 8 mỗi bậc | `10..50` lần | Diệt Boss Hầm Ngục lặp lại (8 Boss × 5 bậc) |
| 5 | `BattleWinCount` | `Subjugation` | **30** | 6 (`57..62`) | R1..R4:5, R5:10 | `1..1,300` trận | Tổng số trận thắng |
| 6 | `EnemyKillCount` | `Subjugation` | **30** | 6 (`63..68`) | R1..R4:5, R5:10 | `10..2,700` quái | Tổng số quái tiêu diệt |
| 7 | `GatherCount` | `Explore` | **25** | 5 (`51..53, 55..56`) | R1..R3:5, R5:10 | `1..1,300` lần | Tổng số lần thu thập dã ngoại |
| 8 | `AcademyPoints` | `Other` | **25** | 5 (`71..75`) | R1..R5: 5 mỗi bậc | `300..49,000` AP | Điểm Học viện (`WTH DF=9999`) |
| 9 | `AlchemyLevel` | `Alter` | **21** | 4 (`11, 48, 49, 50`) | R1:1 (S0), R2..R5:5 | Lv `1..100` | Cấp Giả kim (`DF=11 S0` = Lv 1 mặc định) |
| 10 | `CharaOwned` | `Other` | **5** | 5 (`3010..3050`) | R1:5 | `1` | Chiêu mộ 5 đồng đội cốt truyện (Sorel, Anise, Cresson, Angelica, Valerian) |
| 11 | `SpecificQuestCleared` | `Other` | **1** | 1 (`1001`) | R1:1 | `1` (chặn Ch.>=31) | Mở khóa chế độ Hard Mode (`オルビュースの冒険`) |
| | **Tổng cộng** | | **810** | **215** | **R1..R5** | | **809 dòng có thưởng + 1 dòng nền (`11:0`) trống** |

### 3.2 Danh mục Vật phẩm & Tiền tệ Thưởng Đã Xác Minh 100% (`[Xác minh OG]`)
Toàn bộ `WealthDF` và `ItemDF` dưới đây đã được kiểm chứng tồn tại 100% trong `master/wealth.json`, `master/item.json`, `localization/Localization.csv` và có đầy đủ icon trong `config/gm/gm_icons.zip` + kho asset client:

| Loại | DF | Tên JP (`master/*.json`) | Tên EN (`Localization.csv`) | `ICON` | Vai trò trong Ma trận |
|---|---:|---|---|---:|---|
| **Wealth** | `1` | コール | Cole | `1` | Tiền tệ Gacha/Shop/Mở túi (1 pull = `300`, 10-pull = `3,000`) |
| **Wealth** | `2` | エーテル | Ether | `2` | Tiền tệ Giả kim/Cường hóa/Kế thừa Trait (khớp ảnh OG `1k–10k`) |
| **Wealth** | `4` | 妖精スプーン | Fairy Spoon | `4` | Kế thừa Trait (`AlchemyLevel`, `KeySideQuestsCleared` Ch.16+) |
| **Wealth** | `19` | ガチャチケット | Gacha Ticket | `11` | Mốc capstone bậc R3 / NV Lv 70 / Ch.10–30 / Boss ×40 |
| **Wealth** | `20` | 10連ガチャチケット | 10x Gacha Ticket | `22` | 6 mốc Đại Tối Thượng R5 (Alchemy Lv100, Gather 1300, Wins 1300, Kills 2700, AP 49000, Ch.52) |
| **Wealth** | `21` | ☆4以上確定ガチャチケット | ☆4 or Above Gacha Ticket | `12` | Mốc capstone bậc R5 trung gian / Ch.40, 50 / HardMode `1001` / Boss ×50 |
| **Wealth** | `24` | 強化クエストチケット | Enhancement Quest Ticket | `28` | Mốc Ch.5 Key (`2005`) & Academy Points R1 S5 |
| **Wealth** | `25` | スプーンクエストチケット | Spoon Quest Ticket | `29` | Mốc Academy Points R2 S5 |
| **Wealth** | `32` | 限界キャンディの欠片 | Shard of Limit Candy | `31` | Mốc trưởng thành nhân vật (`OwnedCharaLevel` Lv 25 & Lv 50) |
| **Wealth** | `55` | 即帰還チケット | Recall Ticket | `41` | Mốc khóa Chương đầu (`2002..2015`) & Gather R2 S5 |
| **Wealth** | `86` | リミットフラッド | Limit Flood | `54` | Đột phá phẩm chất 120: Alchemy Lv 75/100, HardMode `1001`, Boss ×50 |
| **Item** | `10510001` | 妖精の粉 | Fairy's Powder (`CATEG=15`) | `1051` | Mốc Gather đầu (`51:1`, `51:5`, `QTY=50, TRT=0`) |
| **Item** | `50010001` | EXPポーション・小 | EXP Potion (S) (`CATEG=50`) | `1005` | Chiêu mộ 5 đồng đội (`CharaOwned`) & R1 Combat/Kind S5 (`QTY=50`) |
| **Item** | `50010002` | EXPポーション・中 | EXP Potion (M) (`CATEG=50`) | `1005` | Mốc R2 Combat S5 (`QTY=50`) |
| **Item** | `54010001` | リミットスター | Limit Star (`CATEG=54`) | `5501` | Mốc AP R4 S5 & Boss ×30 (`QTY=50`) |
| **Item** | `55010002` | 万能強化オイル・中 | Universal Growth Oil (M) (`CATEG=55`) | `5501` | Mốc EnemyKind R2 S5 & Boss ×10 (`QTY=50`) |
| **Item** | `55010003` | 万能強化オイル・大 | Universal Growth Oil (L) (`CATEG=55`) | `5501` | Mốc BattleWin/EnemyKill R4 S5 (`QTY=50`) |
| **Item** | `56010002` | ブレイズマテリア・中 | Blaze Material (B) (`CATEG=56`) | `5601` | Mốc Dungeon Boss ×20 (`QTY=50`) |

### 3.3 Ma trận Phần thưởng — ĐÃ CHỐT Phương án `D1 = R-A` (`R-Balanced`, `[Thiếu Data OG / Server-Only]`)

Nguyên tắc thiết kế (chỉnh sửa tự do 100% trong `config/table/DegreeMissionRules.csv`):
- **An toàn UI 5 ô:** Mọi dòng chỉ có **`1..4` phần thưởng** (`max = 4 <= 5` ô của `Base_Grid`).
- **Tối giản gánh nặng Ba-lô:** Ưu tiên **Wealth** (`1,839` entries — không chiếm ô `RCK`) cho các bước thường; chỉ thưởng **Item** (`56` entries trên toàn bộ 810 dòng) ở các mốc chốt tầng / Boss / đồng đội để người chơi nhận quà thoải mái không đầy ba-lô.
- **Tương thích kinh tế hiện tại:** Daily Mission đang cấp ~`1,500 Ether + 550–610 Cole/ngày`; Gacha `300 Cole/lượt` (`3,000/10 lượt`); OG Event R4–R5 thưởng `1,000–10,000 Ether`.

| Nhóm `MetricKind` | Quy tắc tính thưởng theo Bậc (`Rarity` / `Step` / `DF`) | Số ô UI | Tổng Ether (100%) | Tổng Cole (100%) |
|---|---|---:|---:|---:|
| **`AlchemyLevel`** (21 dòng) | • `DF=11, S0` (Lv 1 mặc định): **Trống (0 thưởng — an toàn New Game)**<br>• `DF=11` R2 (`S1..S5`, Lv 5..25): `400+200·s` Ether, `40+10·s` Cole, `1× Spoon (4)` (`S5` kèm thêm `1× Gacha Tkt 19`)<br>• `DF=48` R3 (`S1..S5`, Lv 30..50): `1200+300·s` Ether, `80+15·s` Cole, `2× Spoon (4)` (`S5` kèm thêm `1× ☆4+ Tkt 21`)<br>• `DF=49` R4 (`S1..S5`, Lv 55..75): `2500+500·s` Ether, `120+25·s` Cole, `3× Spoon (4)` (`S5` kèm thêm `1× Limit Flood 86`)<br>• `DF=50` R5 (`S1..S5`, Lv 80..100): `4000+1000·s` Ether, `200+50·s` Cole, `5× Spoon (4)` ở `S1..S4`; `S5` bỏ `4=5` để giữ đúng `4 <= 5` ô UI (`2=9000\|1=450\|20=1\|86=1`) | `0..4` | `70,500` | `3,700` |
| **`KeySideQuestsCleared`** (51 dòng) | • Ch.2–5 (`2002..2005`): `500` Ether, `100` Cole, `1× Recall Tkt (55)` (`Ch.5`: `1× Enh Qst Tkt 24`)<br>• Ch.6–15 (`2006..2015`): `1,000` Ether, `150` Cole, `1× Recall Tkt (55)` (`Ch.10,15`: `1× Gacha Tkt 19`)<br>• Ch.16–30 (`2016..2030`): `1,500` Ether, `200` Cole, `2× Spoon (4)` (`Ch.20,25,30`: `1× Gacha Tkt 19`)<br>• Ch.31–52 (`2031..2052`): `2,500` Ether, `250` Cole, `2× Spoon (4)` (`Ch.40,50`: `1× ☆4+ Tkt 21`; `Ch.52`: **`1× 10x Tkt 20`**) | `3` | `89,500` | `10,400` |
| **`SpecificQuestCleared`** (1 dòng) | • `DF=1001` (HardMode Unlock, chỉ mở khi Ch. >= 31): `5,000` Ether, `500` Cole, `1× ☆4+ Tkt (21)`, `1× Limit Flood (86)` | `4` | `5,000` | `500` |
| **`CharaOwned`** (5 dòng) | • `3010..3050` (Sorel/Anise/Cresson/Angelica/Valerian): `500` Ether, `50` Cole, `1× EXP Potion (S) (50010001)` | `3` | `2,500` | `250` |
| **`OwnedCharaLevel`** (457 dòng, 33 NV) | • R1 (`Lv 5..20`): `250` Ether, `25` Cole • **`Lv 25` (S5)**: `500` Ether, `50` Cole, `2× Shard of Limit Candy (32)`<br>• R2 (`Lv 30..45`): `600` Ether, `50` Cole • **`Lv 50` (S5)**: `1,200` Ether, `100` Cole, `3× Shard of Limit Candy (32)`<br>• R3 (`Lv 55..65`): `1,200` Ether, `80` Cole • **`Lv 70` (S4 Max)**: `2,500` Ether, `150` Cole, `1× Gacha Tkt (19)` | `2..3` | `368,350` | `27,595` |
| **`GatherCount`** (25 dòng) | • `DF=51` R1 (`1..40`): `200+50·s` Ether, `20+10·s` Cole (`S1,S5`: `+1× Fairy's Powder 10510001`)<br>• `DF=52` R2 (`50..90`): `500+100·s` Ether, `50+10·s` Cole (`S5`: `+2× Recall Tkt 55`)<br>• `DF=53` R3 (`100..300`): `1000+200·s` Ether, `80+15·s` Cole (`S5`: `+1× Gacha Tkt 19`)<br>• `DF=55` R5 (`600..800`): `2500+500·s` Ether, `150+30·s` Cole (`S5`: `+1× ☆4+ Tkt 21`)<br>• `DF=56` R5 (`900..1300`): `4000+1000·s` Ether, `250+50·s` Cole (`S5`: **`+1× 10x Tkt 20`**) | `2..3` | `68,750` | `4,475` |
| **`BattleWinCount`** (30 dòng) & **`EnemyKillCount`** (30 dòng) | • R1 (`57`/`63`): `200+50·s` Ether, `20+10·s` Cole (`S5`: `1× EXP Potion (S) 50010001`)<br>• R2 (`58`/`64`): `500+100·s` Ether, `50+10·s` Cole (`S5`: `1× EXP Potion (M) 50010002`)<br>• R3 (`59`/`65`): `1000+200·s` Ether, `80+15·s` Cole (`S5`: `1× Gacha Tkt 19`)<br>• R4 (`60`/`66`): `2000+400·s` Ether, `120+20·s` Cole (`S5`: `1× Growth Oil (L) 55010003`)<br>• R5a (`61`/`67`): `3000+500·s` Ether, `150+30·s` Cole (`S5`: `1× ☆4+ Tkt 21`)<br>• R5b (`62`/`68`): `4000+1000·s` Ether, `250+50·s` Cole (`S5`: **`1× 10x Tkt 20`**) | `2..3` | `87,250` × 2 = `174,500` | `5,375` × 2 = `10,750` |
| **`AcademyPoints`** (25 dòng) | • R1 (`71`, 300..1500): `300+100·s` Ether, `30+10·s` Cole (`S5`: `2× Enh Qst Tkt 24`)<br>• R2 (`72`, 2k..4k): `800+150·s` Ether, `60+15·s` Cole (`S5`: `2× Spoon Qst Tkt 25`)<br>• R3 (`73`, 5k..9k): `1500+300·s` Ether, `100+20·s` Cole (`S5`: `1× Gacha Tkt 19`)<br>• R4 (`74`, 12k..24k): `2500+500·s` Ether, `150+30·s` Cole (`S5`: `1× Limit Star 54010001`)<br>• R5 (`75`, 29k..49k): `4000+1000·s` Ether, `250+50·s` Cole (`S5`: **`1× 10x Tkt 20`**) | `2..3` | `76,250` | `4,825` |
| **`EnemyKindKillCount`** (125 dòng) | • R1 (`1..40`, 14 tộc): `150+50·s` Ether, `15+5·s` Cole (`S5`: `1× EXP Potion (S) 50010001`)<br>• R2 (`50..90`, 4 tộc): `500+100·s` Ether, `40+10·s` Cole (`S5`: `1× Growth Oil (M) 55010002`)<br>• R3 (`100..300`, 7 tộc): `1000+200·s` Ether, `70+15·s` Cole (`S5`: `1× Gacha Tkt 19`) | `2..3` | `93,000` | `7,525` |
| **`SpecificEnemyKillCount`** (40 dòng, 8 Boss) | • R1 (`10` kills): `1,000` Ether, `100` Cole, `1× Growth Oil (M) (55010002)`<br>• R2 (`20` kills): `2,000` Ether, `150` Cole, `1× Blaze Material (B) (56010002)`<br>• R3 (`30` kills): `3,000` Ether, `200` Cole, `1× Limit Star (54010001)`<br>• R4 (`40` kills): `5,000` Ether, `300` Cole, `1× Gacha Tkt (19)`<br>• R5 (`50` kills): `8,000` Ether, `500` Cole, `1× ☆4+ Tkt (21)`, `1× Limit Flood (86)` | `3..4` | `152,000` | `10,000` |
| **TỔNG TOÀN BỘ (809 mốc)** | **Max 4 ô/dòng (`<= 5`), `1,839` Wealth + `56` Item = `1,895` Present entries (100% hoàn thành cả game)** | **≤ 4** | **`1,100,350`** | **`80,020`** |

- **Tổng kiểm chứng thực tế trên 810 dòng `config/table/DegreeMissionRules.csv`:**
  - **Theo `WealthDF` (`1,839` entries):** `{1 (Cole): 80,020 | 2 (Ether): 1,100,350 | 4 (Fairy Spoon): 112 | 19 (Gacha Ticket): 58 | 20 (10x Gacha Ticket): 6 | 21 (☆4+ Ticket): 15 | 24 (Enh Quest Ticket): 3 | 25 (Spoon Quest Ticket): 2 | 32 (Shard of Limit Candy): 165 | 55 (Recall Ticket): 13 | 86 (Limit Flood): 11}`.
  - **Theo `ItemDF` (`56` entries):** `{10510001: 2 | 50010001: 21 | 50010002: 2 | 54010001: 9 | 55010002: 12 | 55010003: 2 | 56010002: 8}`.

#### Dự toán Kinh tế Mô phỏng theo Giai đoạn Chơi (`R-Balanced`)

```mermaid
xychart-beta
    title "Tổng Cole tích lũy từ Title Rewards theo Giai đoạn (10-pull = 3,000 Cole)"
    x-axis ["Early Ch.3", "Mid Ch.10", "Late Ch.31", "100% Max (809)"]
    y-axis "Cole (WTH DF=1)" 0 --> 85000
    bar [1420, 7380, 21990, 80020]
```

| Mốc tiến độ người chơi (Mô phỏng thực tế) | Số mốc đạt | Tổng Ether (`2`) | Tổng Cole (`1`) | Quy đổi Gacha (~300/pull) | Vé & Vật phẩm nổi bật | Số thư nếu gửi lẻ 1:1 (`M-A`) | Số thư nếu gom 1 lần (`M-C`) |
|---|---:|---:|---:|---|---|---:|---:|
| **Early (Ch.3)** *(Alc Lv8, 35 Gather, 25 Win, 4 NV Lv15–18)* | ~36 | `12,000` | `1,420` | ~4.7 lượt | `1` Spoon, `2` Recall, `4` Item | ~79 thư (`4` Item) | **~7 thư** |
| **Mid (Ch.10)** *(Alc Lv25, 150 Gather, 120 Win, 8 NV Lv25–38)* | ~134 | `72,550` | `7,380` | ~2.5 lần 10-pull | `2` Gacha Tkt, `4` Spoon, `16` Shard, `9` Recall, `14` Item | ~307 thư (`14` Item) | **~12 thư** |
| **Late (Ch.31 / HardMode)** *(Alc Lv55, 450 Gather, 400 Win, 12 NV Lv35–60)* | ~292 | `245,300` | `21,990` | ~7.3 lần 10-pull | `10` Gacha Tkt, `2` ☆4+ Tkt, `41` Spoon, `48` Shard, `13` Recall, `19` Item | ~673 thư (`19` Item) | **~16 thư** |
| **100% Max (809/810 mốc)** *(33 NV Lv70, Alc Lv100, 51 Ch., 8 Boss×50)* | 809 | `1,100,350` | `80,020` | ~26.7 lần 10-pull | `58` Gacha Tkt, `15` ☆4+, `6` 10x Tkt, `112` Spoon, `165` Shard, `11` Limit Flood, `56` Item | 1,895 thư (`56` Item) | ~24 thư |

> **Quyết định User đã khóa (`D1 = R-A` — `R-Balanced`):** Áp dụng chính xác bảng §3.3 trên cho toàn bộ **809/810 dòng** (`DF=11, Step=0` để trống; tối đa 4 ô/dòng <= 5; 11 Wealth DF + 7 Item DF hợp lệ). Toàn bộ phần thưởng nằm trong `config/table/DegreeMissionRules.csv` nên người dùng có thể tự tùy biến bất cứ lúc nào sau phát hành. *(Phương án dự phòng `R-B` / `R-C` không chọn).*

### 3.4 Kiến trúc Server: `DegreeService`, State, Trigger Map & Acyclic Layer 0–4 DAG

#### 1. Trạng thái Lưu trữ Idempotent (`PlayerStateModels.cs`)
- Thêm vào `PlayerGameState`:
  ```csharp
  public HashSet<string> GrantedDegreeSteps { get; set; } = [];
  ```
- Định dạng khóa ghép chuẩn: `$"{r.DegreeDf}:{r.Step}"` (ví dụ `"1:1"`, `"11:1"`, `"2006:1"`).
- **Tương thích ngược JSON:** Save cũ không có trường này tự khởi tạo `[]` khi deserialize, **không** tăng `PlayerDatabase.CurrentSchemaVersion` (`= 1`).
- **Quan hệ với `DegreeMissionStepData.GVN`:**
  - Nếu step có cấu hình phần thưởng (`r.RewardItems.Length > 0 || r.RewardWealth.Length > 0`): `GVN = s.GrantedDegreeSteps.Contains($"{r.DegreeDf}:{r.Step}") ? 1 : 0`.
  - Nếu step không có phần thưởng (như `DF=11, Step=0`): giữ `GVN = cleared ? 1 : 0`.

#### 2. Logic Cốt lõi `DegreeService.EvaluateAndGrantDegreeRewardsLocked(PlayerGameState s)`
1. **Cổng bảo vệ New Game / Tutorial (bắt buộc):**
   ```csharp
   if (!s.ClearedQuestDfs.Contains(_store.Config.Global.TutorialCompleteQuestDf))
       return false;
   ```
   *(Giống hệt `DailyMissionService.RecordDailyProgressLocked` — đảm bảo trong suốt Tutorial `0` Present rác phát sinh, giữ nguyên 100% bất biến New Game & `Suite02` 2D!)*
2. **Cổng bảo vệ HardMode `DF=1001` (bắt buộc):**
   ```csharp
   var hardUnlocked = _store.GetHighestClearedMainChapterLocked(s)
       >= _store.Config.QuestChapterPolicy.HardModeUnlockChapter;
   ```
   Trong vòng lặp rule: `if (r.DegreeDf == 1001 && !hardUnlocked) continue;` — tránh việc vừa xong Chương 1 (`100001001`) đã phát thưởng HardMode `DF=1001`!
3. **Đánh giá & Cấp phát Idempotent:**
   - Duyệt `_store.Config.DegreeMissionRules` theo `(DegreeDf, Step)`:
     - Bỏ qua nếu `r.RewardItems.Length == 0 && r.RewardWealth.Length == 0`.
     - Bỏ qua nếu `s.GrantedDegreeSteps.Contains(key)` (`key = $"{r.DegreeDf}:{r.Step}"`).
     - Bỏ qua nếu `EvaluateMetricLocked(s, r) < r.Border`.
     - Đánh dấu `s.GrantedDegreeSteps.Add(key)` TRƯỚC khi cấp phát.
     - Gửi quà vào `s.Presents` bằng helper `DeliverDegreeRewardToPresentBoxLocked(s, r, titleDisplayName)` theo đúng chuẩn **1:1 split Pitfall #24/#33** (mỗi Item 1 thư `ICON=0, WTH=null, CHR=null`, kiểm tra `TRT` thuộc `skillsById`; mỗi Wealth 1 thư `ICON=knownWealthDfs.Contains(df)?df:0, ITEM=null, CHR=null`).
   - Trả về `bool changed` để caller lưu state (`SaveLocked`) khi cần.

#### 3. Bản đồ Hook Trigger Toàn bộ 14 `AoDegreeMetricKind` (Bảo toàn Acyclic Layer 0–4 DAG)
Kiểm chứng `AoServerApp.cs` & constructor toàn bộ 16 Domain Services: **`DegreeService` là Layer 1 Leaf Service** (chỉ phụ thuộc `PlayerStateStore` và `IMasterDataRepository`, **không phụ thuộc bất kỳ service nào khác**). Do đó mọi service ở Layer 1.5 / 2 / 3 tiêm `DegreeService` **hoàn toàn không tạo vòng lặp DI**:

```mermaid
flowchart TD
    L0["Layer 0: PlayerStateStore + IMasterDataRepository"]
    DEG["Layer 1 Leaf: DegreeService"]
    L0 --> DEG

    L15_G["Layer 1.5: GrowService (+DegreeService)"]
    L15_W["Layer 1.5: WorldRuleService (đã có DegreeService)"]
    L2_Q["Layer 2: QuestService (đã có DegreeService)"]
    L2_T["Layer 2: TreasureService (+DegreeService)"]
    L3_A["Layer 3: AlchemyAndShopService (+DegreeService)"]
    L3_B["Layer 3: BattleService (+DegreeService)"]
    L3_F["Layer 3: FieldService (+DegreeService)"]
    L3_D["Layer 3: DungeonAndVillageService (+DegreeService)"]
    L3_E["Layer 3: EconomyService (đã có DegreeService)"]

    DEG --> L15_G & L15_W & L2_Q & L2_T & L3_A & L3_B & L3_F & L3_D & L3_E
```

| `AoDegreeMetricKind` | Đang dùng trong 810 rule? | Điểm biến đổi state & Vị trí gọi `_degree.EvaluateAndGrantDegreeRewardsLocked(s)` | Endpoint trả `PNT` cho badge |
|---|:---:|---|---|
| `AlchemyLevel` (3) | ✅ 21 | `AlchemyAndShopService.AlterAlchemy` (sau khi tăng `s.Alchemy.LV`) | `home/alchemy/Alter`, `field/alchemy/Alter` (đã có `PNT` via Confirm/Alter? → kiểm tra & gắn `PNT` vào `Alter`!) |
| `AlchemyCraftCount` (9) | *(future CSV)* | `AlchemyAndShopService.AlterAlchemy` (cùng điểm tăng `TotalAlchemyCount`) | nt |
| `CharaOwned` (5) | ✅ 5 | `QuestService.CompleteQuestLocked` (story companion join `PartyIn`), `AlchemyAndShopService.ExecuteGachaLot` (gacha recruit `MMB.Add`) | `quest2/Deliver`, `quest2/Achieve`, `home/npc/quest/Talk` (**+PNT**), `gacha/Lot*` (**đổi `PNT = pnt`**) |
| `OwnedCharaLevel` (4) | ✅ 457 | `BattleService.FinishBattle` (EXP sau trận), `GrowService.ApplyGrowPotion` & `ApplyGrowFood` (EXP potion/food), `TreasureService.ResolveHuntCompletionLocked` (EXP Treasure Hunt) | `battle/Finish` (đã có), `grow/potion/Apply` & `grow/food/Apply` (**+PNT**), `hunt/Result` (đã có) |
| `BattleWinCount` (2), `EnemyKillCount` (7), `EnemyKindKillCount` (12), `SpecificEnemyKillCount` (14) | ✅ 225 | `BattleService.FinishBattle` (chỉ khi `killedEnemies.Count > 0`, ngay sau khi cập nhật `BattleWinCount`, `TotalKillCount`, `KillsByEnemyKind`, `KillsByEnemyDf`) | `battle/Finish` (đã có `PNT`) |
| `GatherCount` (8) | ✅ 25 | `FieldService.GatherFieldSpot`, `DungeonAndVillageService.GatherDungeonSpot`, `EconomyService.ApplyFairyPick` (sau khi tăng `TotalGatherCount`) | `field/Gather`, `dungeon/Gather`, `fairy/Pick` (đều đã có `PNT`) |
| `KeySideQuestsCleared` (1), `SpecificQuestCleared` (10), `ClearedQuestCount` (6), `FlagSet` (11), `AcademyPoints` (13) | ✅ 77 | `QuestService.CompleteQuestLocked` (gồm `Deliver`, `Achieve`, `TalkNpcQuest` cộng `RnkPt` `9999` + `ClearedQuestDfs` + `UnlockedFlags`), `WorldRuleService.UnlockGate/Area` (nếu set flag), `QuestService.ReceivePresents` (nếu nhận `WTH DF=9999` từ Hộp Quà) | `quest2/Deliver`, `quest2/Achieve` (đã có `PNT`), `home/npc/quest/Talk` (**+PNT**), `present/Receive` (đã có `PNT`) |

- **Bổ sung phòng thủ:** `DegreeService.BuildTitleMissions` gọi nhẹ `EvaluateAndGrantDegreeRewardsLocked(s)` (nếu có đổi thì `SaveLocked`) và `/aoserver/nat/api/com/mission/Title` trả kèm `PNT = pnt`, bảo đảm nếu người chơi chỉnh sửa CSV hot-reload rồi mở màn `Mission → Normal` thì mốc vừa đạt vẫn được đồng bộ sạch sẽ.

#### 4. Bản địa hóa Thư Hộp Quà (JP & EN — Composite-Key Safe!)
- **`[Xác minh OG + Workspace]`** Trong `localization/Localization.csv`:
  - Khóa tên danh hiệu đã có sẵn đầy đủ cả JP lẫn EN (`3,294` dòng `MST_degree_*`):
    - Khi `DegreeDF` chỉ có **1 dòng** trong `degree.json` (vd `1001`, `2002..2052`): khóa là **`MST_degree_{DF}_NAME`** (vd `MST_degree_2002_NAME` = `Chapter 2 Key`).
    - Khi `DegreeDF` có **nhiều dòng** trong `degree.json` (vd `1`, `11`, `51`, `57`, `3001`): khóa là **`MST_degree_{DF}_r{globalRowIdx}_NAME`** (vd `MST_degree_11_r43_NAME` = `Fledgling Alchemist`), trong đó `globalRowIdx` là chỉ số dòng 0-based của chính bản ghi đó trong `degree.json`.
- **Thiết kế không lỗi Composite-Key:**
  1. Mở rộng `MasterDegreeEntry` trong `MasterQuestCatalog.cs` thêm `int RowIndex` và `bool IsMultiRow` khi đọc `degree.json` (tính `dfCounts[df] > 1` chính xác giống `build_localization.py`).
  2. Thêm đủ **`4` khóa server chuẩn** vào `localization/Localization.csv` (và `SRV_LITERAL_ENTRIES` trong `scripts/build_localization.py`):
     - `SRV_TTL_DEGREE_REWARD`: JP = `称号ミッション報酬` | EN = `Title Mission Reward` | VI = `Thưởng Nhiệm Vụ Danh Hiệu`
     - `SRV_MSG_DEGREE_DESC_FMT`: JP = `称号「{0}」の達成報酬です。` | EN = `Reward for clearing title "{0}".` | VI = `Phần thưởng hoàn thành danh hiệu "{0}".`
     - `SRV_TTL_DEGREE_CATCHUP`: JP = `称号報酬（一括付与）` | EN = `Title Catch-Up Reward` | VI = `Thưởng Bù Danh Hiệu`
     - `SRV_MSG_DEGREE_CATCHUP_FMT`: JP = `達成済みの称号 {0} 件分の報酬です。` | EN = `Catch-up rewards for {0} cleared titles.` | VI = `Phần thưởng bù cho {0} danh hiệu đã đạt.`
  3. Trong `scripts/build_localization.py`: bổ sung `id_t.startswith("MST_degree_") and id_t.endswith("_NAME")` vào danh sách đóng gói `loc_table.bin` (~1,647 chuỗi ngắn, tăng ~40 KB), biên dịch bằng `--compile --only-table` + `--verify` để **0 thay đổi** ở `localization/compiled/bundles/en/` và `banners/en/`.

### 3.5 Chính sách Di chuyển Save Cũ — ĐÃ CHỐT `D2 = M-C` (`Aggregated Catch-Up`)
Khi người chơi cập nhật lên `v1.0.5` bằng file save đang chơi dở (ví dụ Ch.6–Ch.31, chưa có token `"degree_rewards_init_v1"` trong `s.AppliedMigrations`):
- **Thứ tự hook:** Đăng ký `store.RegisterPostLoadHook(degree.ReconcileOnLoadLocked)` **cuối cùng** trong `PlayerStateService` (sau `equipment`, `grow`, `recipe`, `dailyMission`, `treasure`, `quest`) để mọi chỉ số cấp độ/nhiệm vụ/quái đã được đồng bộ sạch trước khi quét.
- **Tài khoản mới (New Game):** `PostCreateHook` đóng dấu sẵn `s.AppliedMigrations.Add("degree_rewards_init_v1")` ngay lúc tạo tài khoản nên không bao giờ chạy nhánh migration save cũ.
- **Đặc tả thi công bắt buộc (`D2 = M-C` — Aggregated Catch-Up):**
  1. Nếu `s.AppliedMigrations.Contains("degree_rewards_init_v1")`: bỏ qua ngay (idempotent 100%).
  2. Nếu tài khoản chưa xong Tutorial (`!s.ClearedQuestDfs.Contains(TutorialCompleteQuestDf)`): chỉ đóng dấu `s.AppliedMigrations.Add("degree_rewards_init_v1")`, **không** phát bù (tránh đụng Tutorial / New Game).
  3. Với save đã qua Tutorial: quét toàn bộ 810 rule (bỏ qua rule không có thưởng như `11:0`, bỏ qua `DF=1001` nếu `!hardUnlocked`, bỏ qua mốc đã có trong `s.GrantedDegreeSteps`):
     - Gom các mốc đã đạt (`EvaluateMetricLocked(s, r) >= r.Border`), đếm tổng số mốc `clearedCount`.
     - Cộng dồn toàn bộ **Wealth** theo `WealthDF` (mỗi `WealthDF` sinh **1 thư Wealth** duy nhất với `ICON = knownWealthDfs.Contains(df) ? df : 0`, `ITEM = null`, `CHR = null`).
     - Cộng dồn toàn bộ **Item** theo khóa ghép `(ItemDF, Qty, Trt)`, sau đó tách mỗi thư Item tối đa **`CNT <= 5`** (`ICON = 0`, `WTH = null`, `CHR = null`) để dễ nhận khi ba-lô gần đầy.
     - Toàn bộ thư phát bù dùng `TTL` là tên món thưởng đã bản địa hóa (`MST_wealth_{df}_NAME` / `MST_item_{df}_NAME`, fallback `SRV_TTL_DEGREE_CATCHUP` nếu thiếu tên) và nội dung `MSG` theo `SRV_MSG_DEGREE_CATCHUP_FMT` với tham số `{0} = clearedCount`.
     - Đánh dấu tất cả `clearedCount` mốc vào `s.GrantedDegreeSteps` (`"{df}:{step}"`) VÀ đóng dấu `s.AppliedMigrations.Add("degree_rewards_init_v1")`.
  4. Mọi mốc đạt mới sau migration vẫn được phát **lẻ 1:1** qua `EvaluateAndGrantDegreeRewardsLocked` với `TTL` là tên món thưởng (`MST_item_{df}_NAME` / `MST_wealth_{df}_NAME`, fallback `SRV_TTL_DEGREE_REWARD`) & nội dung `MSG` kèm tên từng danh hiệu (`SRV_MSG_DEGREE_DESC_FMT`).
  *(Các phương án không chọn: `M-A` gửi lẻ 300–670 thư; `M-B` đánh dấu âm thầm không phát bù).*

---

## 4. Client Caller, NGUI Buffer, PresentBox Cap & OG Quirk Audit

1. **Giới hạn 5 ô Clear Reward của NGUI (`[Xác minh OG]`):**
   - Trong `AssetRipperExportFinal\ExportedProject\Assets\Resources\ui\ui_quest\UI_QuestMission_Wid.prefab`: `Base_Grid` (`&4007271993718322`) có **đúng 5 ô khung nền cố định** (`m_Children.Count == 5`), chồng lên bởi `Reward_Grid(Item_Bar)` (`UIGrid`, `arrangement: 0` Horizontal, `cellWidth: 139.3`, `scale: 0.6`, `m_sScroll: null`).
   - **Bắt buộc:** Mọi dòng `DegreeMissionRules.csv` phải thỏa `RewardItems.Length + RewardWealth.Length <= 5` (bảng thiết kế hiện tại tối đa **`4` ô**).
2. **Độ dài Nhãn Thư Hộp Quà (`[Xác minh OG]`):**
   - `UI_Present_Root.prefab`: `Item_Name_Lab` (`W=522, fs=21, ResizeFreely`), `Present_Txt_Lab` (`W=509, H=41, fs=19, ShrinkContent`).
   - Độ dài chuỗi đề xuất: `SRV_TTL_DEGREE_REWARD` (`20 chars` EN / `10 chars` JP) & `SRV_MSG_DEGREE_DESC_FMT` (`~45–65 chars` EN / `~25–35 chars` JP) nằm gọn trong 1–2 dòng của `Present_Txt_Lab` không bị cắt chữ.
3. **Sức chứa Hộp Quà Client (`PresentManager`, `exportAOJP.c:3383033–3384676`, `[Xác minh OG]`):**
   - `PresentManager` kế thừa `UIWrapListBase` (tái chế ảo `ciDISP_ITEM_MAX = 4` dòng hiển thị cùng lúc), `PresentManager__OnAll` chọn toàn bộ `0..LIST.Count-1` không có giới hạn cứng gây crash.
   - Khi nhận Item mà Ba-lô (`RCK`) đầy, `QuestService.ReceivePresents` đã có cơ chế bảo vệ dung lượng (`REASON=113` partial claim, `v1.0.4`), Wealth luôn nhận được 100% bất kể ba-lô đầy hay trống.
4. **Bẫy `null` vs `[]` & `MasterWealth.Find` (`[Xác minh OG]`):**
   - `DegreeMissionInfo.RWD_ITM` và `RWD_WTH`: dùng `[]` an toàn (`ItemBarList__MakeObject` kiểm cả `!= 0` lẫn `Length > 0`).
   - `PresentInfo.ITEM` / `WTH` / `CHR`: mảng không dùng **bắt buộc `null`**, tuyệt đối không dùng `[]` (Pitfall #24/#33).
   - `MissionBar__OnRewardDetail` & `ItemBar__Init(wealthDf)`: gọi `MasterWealth.Find(df)` không có nhánh null-safe → `SmokeTest` bắt buộc assert **100% `RewardWorth.DF` tồn tại trong `master/wealth.json`** và **100% `RewardItem.DF` tồn tại trong `master/item.json`** (và `TRT == 0` hoặc thuộc `master/skill.json`).
5. **Quirk Gốc Về Ngôn ngữ trên Thẻ `Mission → Normal` (`[Xác minh OG]`):**
   - `MissionBar__Init` ưu tiên đọc `NAME`/`DESC` từ `MasterDegree.Find(DF, NXT)` trên APK client (đã được bản địa hóa EN khi bật EN bundle), chỉ dùng `info.NAME`/`info.DESC` từ server khi `MasterDegree.Find` trả `null`.
   - Ngược lại, **nội dung thư Hộp Quà (`PresentInfo.TTL` / `MSG`)** hiển thị nguyên văn chuỗi server gửi → cần đóng gói `MST_degree_*_NAME` vào `loc_table.bin` để thư Hộp Quà ở chế độ EN không bị lọt chữ Nhật.
6. **Không đụng APK / Bundle / Banner URL Cache:** Không có thay đổi nào ở APK, AssetBundle hay URL Banner; vẫn yêu cầu kiểm **Relaunch #2** trên MuMu để xác nhận `GrantedDegreeSteps` lưu DB bền vững không phát trùng khi khởi động lại app & server.

---

## 5. OG Data Provenance Matrix (`[Xác minh OG]` vs `[Thiếu Data OG / Server-Only]`)

### 5.1 Ma trận Nguồn gốc Dữ liệu (Zero Fabrication)

| Hạng mục | Nhãn Nguồn | Trích dẫn / Bằng chứng cụ thể |
|---|---|---|
| `Master/Degree/degree.json` không có cột thưởng | **`[Xác minh OG]`** | `atelier_online_data_unpack/public/jp/export/master/degree.json` (`1,647` dòng, chỉ có 8 khóa `DF, STP, TYP, RTY, NAME, DESC, PRIO, KEY_SIDE_QUEST`); `MasterMissionTitleRecord` trong `dump.cs` là dead class. |
| Client hiển thị 5 ô Clear Reward từ `DegreeMissionInfo.RWD_ITM`/`RWD_WTH` | **`[Xác minh OG]`** | `exportAOJP.c:3606881–3606883` (`MissionBar__Init`), `L3519804` (`ItemBarList__MakeObject`), `UI_QuestMission_Wid.prefab` (`Base_Grid` `&4007271993718322` có 5 children). |
| Tap vào icon quà mở `ItemDetailWindow` (Item) hoặc `DialogCommon` từ `MasterWealth.Find` (Wealth, null = crash) | **`[Xác minh OG]`** | `exportAOJP.c:3606414–3606481` (`MissionBar__OnRewardDetail`) & `L3518769–3518805` (`ItemBar__Init` Wealth overload). |
| Không có API claim riêng cho Normal Mission; thưởng gửi thẳng vào Hộp Quà & cập nhật badge qua `ResponseDataCommon.PNT` | **`[Xác minh OG]`** | `dump.cs:337399` (`APIComMissionTitle`), `exportAOJP.c:3556896–3557098` (`GameStateManager__ModifyResponseData`), `L3527590` (`AcademyLauncher__UpdatePresentBadge`). |
| `DF=8010/8011/8015` trong ảnh EN OG là Event Degree (`TYP=5`, `RTY=4..5`) thưởng `1,000 / 5,000 / 10,000` Ether | **`[Xác minh OG]`** | Ảnh chụp màn hình OG EN do user cung cấp + `degree.json` (`8010/8011/8015`). |
| Quy tắc 1:1 split & `null` mảng trống trên `PresentInfo`; `UIWrapListBase` không có cap cứng gây crash | **`[Xác minh OG]`** | `exportAOJP.c:3382442–3382994` (`PresentListItem__Init`), `L3383033–3384676` (`PresentManager`). |
| Toàn bộ danh sách 11 `WealthDF` & 7 `ItemDF` thưởng tồn tại trong MasterData + có Icon hợp lệ | **`[Xác minh OG]`** | `atelier_online_data_unpack/public/jp/export/master/{wealth,item}.json`, `localization/Localization.csv`, `config/gm/gm_icons.zip`. |
| **Bảng quà chi tiết cho 809/810 mốc Normal Mission trong `DegreeMissionRules.csv`** | **`[Thiếu Data OG / Server-Only]`** | Server gốc đã đóng không còn bảng drop/thưởng Title của server. **User đã chốt `D1 = R-A` (`R-Balanced`)**, tham số hóa 100% qua `config/table/DegreeMissionRules.csv`. |
| **Chính sách phát bù cho Save cũ (`Legacy Save Migration`)** | **`[Thiếu Data OG / Server-Only]`** | Thiết kế vận hành private server: **User đã chốt `D2 = M-C` (`Aggregated Catch-Up`)** qua token `"degree_rewards_init_v1"`. |

### 5.2 Quyết định Đã Khóa của Người Dùng (`Approved` — `2027-01-01`)
1. **`D1 = R-A` (`R-Balanced`):** Áp dụng chính xác Ma trận Thưởng phân tầng tại §3.3 (`809/810` dòng có thưởng, `DF=11, Step=0` để trống, tối đa `4` ô/dòng `<= 5`, `11` Wealth DF + `7` Item DF hợp lệ 100% với MasterData).
2. **`D2 = M-C` (`Aggregated Catch-Up`):** Token migration `"degree_rewards_init_v1"` chạy 1 lần trên save cũ đã qua Tutorial: cộng dồn toàn bộ mốc đã đạt sẵn theo `WealthDF` (1 thư/WealthDF) và `(ItemDF, Qty, Trt)` (tách mỗi thư `CNT <= 5`) với `TTL` = tên món thưởng (fallback `SRV_TTL_DEGREE_CATCHUP`) & `MSG` = `SRV_MSG_DEGREE_CATCHUP_FMT`, đánh dấu toàn bộ vào `GrantedDegreeSteps`; mọi mốc đạt mới sau migration gửi lẻ 1:1 với `TTL` = tên món thưởng (fallback `SRV_TTL_DEGREE_REWARD`) & `MSG` = `SRV_MSG_DEGREE_DESC_FMT` kèm tên từng danh hiệu.

---

## 6. Acceptance Criteria (`AC-01`..`AC-12`)

| ID | Hạng mục | Tiêu chí Nghiệm thu Cụ thể & Bắt buộc | Bằng chứng Cần Có (`Tester` → `QA`) |
|---|---|---|---|
| **AC-01** | **CSV Integrity & 5-Slot UI Guard** | `config/table/DegreeMissionRules.csv` giữ nguyên 2 dòng header UTF-8 BOM, 810 dòng hoạt động: `DF=11, Step=0` có `0` phần thưởng; `809` dòng còn lại đều có `1..4` phần thưởng (`<= 5` ô `Base_Grid`). 100% `RewardItems.DF` tồn tại trong `master/item.json` (`Cnt >= 1`, `Qty in 1..100`, `Trt == 0` hoặc thuộc `master/skill.json`); 100% `RewardWealth.DF` tồn tại trong `master/wealth.json` (`Amt >= 1`). | `SmokeTest` assertion quét đủ 810/810 dòng + `GameConfigStore` reload `0` lỗi. |
| **AC-02** | **Protocol `com/mission/Title` & `GVN`** | `POST /aoserver/nat/api/com/mission/Title` trả `ERR=0`, `CatchAllCount=0`, `PNT != null && PNT.LIST != null`. Với mốc chưa xong: `RWD_ITM`/`RWD_WTH` top-level khớp đúng `activeRule`, `STPS[i].GVN == 0`. Khi hoàn thành step: `STPS[i].CLR == 1` & `GVN == 1`, top-level chuyển sang phần thưởng step kế tiếp (hoặc giữ step cuối khi `allDone == true` với `NOW == NXT`). | `SmokeTest` kiểm tra cả trạng thái chưa xong, đạt giữa chừng (step 1→2), và `allDone` (step cuối). |
| **AC-03** | **Auto-Grant Trigger Coverage (Đa nhánh)** | Đạt mốc thuộc **tất cả các nhóm active**: `BattleWinCount` / `EnemyKillCount` / `EnemyKindKillCount` / `SpecificEnemyKillCount` (`battle/Finish`), `GatherCount` (`field/Gather`, `dungeon/Gather`, `fairy/Pick`), `AlchemyLevel` (`alchemy/Alter`), `OwnedCharaLevel` (`battle/Finish`, `grow/potion/Apply`, `grow/food/Apply`, `hunt/Result`), `CharaOwned` (Story join & Gacha recruit), `KeySideQuestsCleared` & `AcademyPoints` (`quest2/Deliver`, `quest2/Achieve`, `npc/quest/Talk`), `SpecificQuestCleared` (`DF=1001` chỉ phát khi Ch. >= 31) đều tự động phát quà vào `s.Presents` ngay tại API kích hoạt. | `SmokeTest` gọi HTTP thật qua từng nhóm endpoint và assert `PNT.CNT` tăng + đúng `WTH`/`ITEM` được phát. |
| **AC-04** | **Present Box OG Invariants (Pitfalls #24/#33)** | Mọi thư do `DegreeService` sinh ra tuân thủ 100%: 1:1 split (không trộn `ITEM` + `WTH` trên 1 thư); thư Item có `ICON=0, WTH=null, CHR=null`; thư Wealth có `ICON=df` (khớp `knownWealthDfs`), `ITEM=null, CHR=null`; `SND`/`EPR` đúng định dạng JST; nhận qua `home/present/Receive` cộng đúng vào `s.Wealth` / `s.Inventory.RCK` (và tôn trọng giới hạn `RCK.SZ` trả `REASON=113` khi ba-lô đầy). | `SmokeTest` kiểm tra từng field `PresentInfoData` + claim thành công + test Rucksack full. |
| **AC-05** | **100% Idempotency (Chống Phát Trùng)** | Gọi lặp lại các API trigger, `com/mission/Title`, `home/Enter`, hot-reload CSV, hoặc tắt/mở lại server trên cùng DB **tuyệt đối không** phát trùng bất kỳ bước nào đã nằm trong `s.GrantedDegreeSteps`. | `SmokeTest` chạy multi-call + server restart trên cùng file SQLite và assert `Presents.Count` không tăng thêm. |
| **AC-06** | **New Game & Tutorial Safety + HardMode `1001` Guard** | Tài khoản tạo mới đi qua toàn bộ luồng Tutorial (trước khi xong `100001001`) có **`0` Present thưởng danh hiệu** (`DF=11, Step=0` không phát quà; các mốc `51:1`, `57:1`, `1:1` bị chặn trong Tutorial). Ngay sau khi xong `100001001` (Ch.1), `DF=1001` (HardMode) **KHÔNG** phát thưởng vì `HighestClearedMainChapter < 31`; chỉ phát khi đã mở Ch.31+. Toàn bộ bất biến New Game (`30029999`, 3 công thức, 3 ủy thác `300001001..003`, `MANU.LIM=2`, Hero `2★/20`) nguyên vẹn. | `SmokeTest` New Game → Tutorial → Ch.1 clear → Ch.31 clear + `Suite02`/`Suite18` PASS. |
| **AC-07** | **Legacy Save Migration (`D2 = M-C` Aggregated Catch-Up)** | Save cũ (chưa có `"degree_rewards_init_v1"`, đã qua Tutorial và đạt sẵn nhiều mốc) khi load lần đầu thực thi chính xác **`M-C`**: cộng dồn Wealth theo `WealthDF` (mỗi `WealthDF` đúng 1 thư), cộng dồn Item theo `(ItemDF, Qty, Trt)` tách mỗi thư **`CNT <= 5`**, đặt `TTL` = tên món thưởng bản địa hóa (`MST_wealth_*_NAME`/`MST_item_*_NAME`, fallback `SRV_TTL_DEGREE_CATCHUP`) và `MSG` = `SRV_MSG_DEGREE_CATCHUP_FMT` (đúng số `{N}` mốc đã đạt), ghi toàn bộ `"{df}:{step}"` vào `GrantedDegreeSteps` & đóng dấu `"degree_rewards_init_v1"`. Load lại lần 2 không phát bù thêm; đạt mốc mới về sau phát lẻ 1:1 với `TTL` = tên món thưởng (fallback `SRV_TTL_DEGREE_REWARD`) & `MSG` = `SRV_MSG_DEGREE_DESC_FMT` kèm tên danh hiệu. Save chưa xong Tutorial chỉ đóng dấu token mà không phát bù. | `SmokeTest` tạo DB save cũ mô phỏng (nhiều mốc đã đạt gồm nhiều Item > 5 để test tách `CNT <= 5`), khởi động server load lần 1 & lần 2, assert số thư gom gọn + tổng tài sản khớp 100% + nhận mốc mới gửi lẻ 1:1. |
| **AC-08** | **Live `PNT` Badge Sync Across Endpoints** | Các endpoint đã bổ sung `PNT` (`gacha/Lot*`, `grow/potion/Apply`, `grow/food/Apply`, `home/npc/quest/Talk`, `com/mission/Title`, `alchemy/Alter`) trả `PNT != null && PNT.LIST != null && PNT.CNT == PNT.LIST.Count` để `GameStateManager.ModifyResponseData` cập nhật ngay chấm đỏ Hộp Quà. | `SmokeTest` assert `PNT != null && PNT.LIST != null` trên từng endpoint trên. |
| **AC-09** | **JP & EN Localization (`--only-table`, 0 Bundle Diff)** | `localization/Localization.csv` và `SRV_LITERAL_ENTRIES` thêm đủ **4** khóa: `SRV_TTL_DEGREE_REWARD`, `SRV_MSG_DEGREE_DESC_FMT`, `SRV_TTL_DEGREE_CATCHUP`, `SRV_MSG_DEGREE_CATCHUP_FMT`; `scripts/build_localization.py` đóng gói thêm `MST_degree_*_NAME` vào `loc_table.bin`; chạy `--compile --only-table` + `--verify` PASS với **0 thay đổi** ở `localization/compiled/bundles/en/` và `banners/en/`. Ở chế độ `Language=en` (cả `CSV` lẫn `BIN`), cả thư lẻ lẫn thư bù `M-C` hiển thị 100% tiếng Anh (tên danh hiệu EN chuẩn từ `MST_degree_*_NAME`, `0` CJK leak). | Output `build_localization.py --verify` + `git status` xác nhận 0 diff bundle + `SmokeTest` EN mode assert 0 CJK trong `TTL`/`MSG` cho cả thư lẻ và thư catch-up `M-C`. |
| **AC-10** | **Acyclic Architecture & Hot-Reload CSV** | `dotnet build AOOfflineServer.sln --no-restore` đạt **`0` Warning / `0` Error**, DI container build sạch không circular dependency; sửa `RewardWealth` của 1 dòng trong `DegreeMissionRules.csv` và gọi reload làm `com/mission/Title` phản ánh giá trị mới ngay lập tức. | Log `dotnet build` + `SmokeTest` hot-reload test trên bản sao tạm `DegreeMissionRules.csv`. |
| **AC-11** | **Tier-2 MuMu Live E2E + Relaunch #2** | Trên MuMu 12 (DB clone cô lập — giữ nguyên SHA-256 DB dev/baseline): (1) Mở `Mission → Normal` thấy rõ các icon Clear Reward trong 5 ô trên nhiều thẻ danh hiệu (cả đang làm lẫn đã *CLEAR*); (2) Chạm trực tiếp vào cả **icon Wealth** (mở `DialogCommon` tên/mô tả đúng, không crash) lẫn **icon Item** (mở `ItemDetailWindow` đúng, không crash); (3) Hoàn thành thực tế 1 mốc mới (vd lên cấp nhân vật bằng EXP Potion hoặc thắng trận/thu thập) → chấm đỏ Hộp Quà ở Học viện nhảy lên ngay; (4) Mở Hộp Quà thấy thư thưởng đúng tên danh hiệu & số lượng → bấm Nhận thành công; (5) **Relaunch #2** (tắt hẳn & mở lại game giữ nguyên cache/prefs) xác nhận Hộp Quà không phát trùng và `Mission → Normal` giữ đúng trạng thái `GVN`/`CLEAR`. | Bộ ảnh PNG chụp trực tiếp từ MuMu (`01_mission_normal_rewards.png`, `02_reward_detail_wealth.png`, `03_reward_detail_item.png`, `04_present_box_badge_and_mail.png`, `05_present_claimed.png`, `06_relaunch2_no_dup.png`) + `ao_e2e.py audit` `EXIT=0`, `CatchAllCount=0`. |
| **AC-12** | **Adjacent Feature Regression & Protected Files** | Toàn bộ `AOOfflineServer.SmokeTest` (`Suite01..Suite22` + suite mới) PASS **100%** (`FAIL=0, CatchAllCount=0`); tính năng lân cận (Daily Mission, Shop, Gacha, Present Box cũ, Login Bonus, Ch.1–52 Quest/Unlock, Field/Dungeon/Village, Treasure Hunt, GM Tool) không thoái lui; các file được bảo vệ (DB dev, baseline, APK, `bundles/en/`) giữ nguyên SHA-256. | Full `SmokeTest` summary log + kiểm tra SHA-256 file bảo vệ. |

---

## Change History
- **`2027-01-01` (`v1.0` — `Awaiting User Decision`):** Nghiên cứu đối chiếu 5+3 nguồn OG (`exportAOJP.c`, `dump.cs`, `UI_QuestMission_Wid.prefab`, `degree/wealth/item.json`, `Localization.csv`), thống kê 810 dòng `DegreeMissionRules.csv`, thiết kế Ma trận Thưởng `R-Balanced` + dự toán kinh tế 4 giai đoạn, thiết kế kiến trúc Layer 0–4 & 3 phương án Legacy Save Migration (`M-A`/`M-B`/`M-C`), lập `AC-01..AC-12`.
- **`2027-01-01` (`v1.1` — `Approved`):** Khóa chính thức quyết định của User (`D1 = R-A` `R-Balanced`, `D2 = M-C` `Aggregated Catch-Up` với token `"degree_rewards_init_v1"` & tách Item `CNT <= 5`), khóa cứng `AC-07` theo `M-C` và `AC-09` với đủ 4 khóa `SRV_TTL_DEGREE_REWARD`, `SRV_MSG_DEGREE_DESC_FMT`, `SRV_TTL_DEGREE_CATCHUP`, `SRV_MSG_DEGREE_CATCHUP_FMT`.
- **`2027-01-01` (`v1.1.1` — `Approved`):** Đồng bộ chính xác số liệu tổng thực tế trên `config/table/DegreeMissionRules.csv` (`1,839` Wealth + `56` Item = `1,895` Present entries; `Fairy Spoon DF=4`: `112`; ghi chú rõ `DF=11/48/49 S5` giữ Spoon trong khi `DF=50 S5` bỏ `4=5` để giữ đúng `max_slots = 4 <= 5` ô UI; liệt kê tổng chính xác từng `WealthDF` & `ItemDF`).
- **`2027-01-02` (`v1.1.2` — `Approved`):** Đồng bộ mô tả `PresentInfo.TTL` trong `DegreeService.cs` (`DEBT-017` — `TTL` hiển thị tên món thưởng bản địa hóa qua `MST_item_*_NAME` / `MST_wealth_*_NAME`, fallback về `SRV_TTL_DEGREE_REWARD` / `SRV_TTL_DEGREE_CATCHUP` khi thiếu tên).
