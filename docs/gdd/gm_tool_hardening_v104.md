# GDD — GMTool & Client-Server Hardening Batch (`v1.0.4` Pre-Release: 13 Issues + Legacy `ID=1619` Auto-Heal)

- **Status:** `Approved` *(User đã chốt gộp trọn bộ 13 hạng mục `4 P0 + 4 P1 + 5 P2` + auto-heal `ID=1619` trước khi commit/đóng gói `v1.0.4`, và chốt **Choice A** cho quy tắc OG `Lv >= 50`)*
- **Version:** `v1.1`
- **Scale:** `L`
- **Owner:** `prd-online-gd`
- **Target Scope:** Hardening 13 lỗi/lỗ hổng an toàn giữa **Atelier GM Console** (`AOOfflineServer.Launcher/GmTool`) và **Server/Protocol** (`AOOfflineServer`, `config/table/GachaPool.csv`, `localization/Localization.csv` `--only-table`). **KHÔNG** commit, push hay đóng gói `AO_Patch_v1.0.4.zip` trong đợt này.
- **Date:** `2027-01-01`
- **Related Docs:** [docs/gdd/gm_tool_winforms_studio.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/gm_tool_winforms_studio.md), [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md), [.agents/skills/ao-server-implement/references/protocol_pitfalls.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md)

---

## 1. Problem / Feature Summary & Scope

### 1.1 Tổng quan 13 Hạng mục Cần Sửa Trong 1 Đợt (`4 P0 + 4 P1 + 5 P2`)
Trong quá trình kiểm thử live GMTool trên save thật (`Face Veil ID=1619`, `DF=40010022`) và rà soát toàn diện tương tác giữa GMTool ↔ Server ↔ Client JP `v3.15.3`, phát hiện **13 vấn đề an toàn dữ liệu & crash/mismatch** cần vá đồng bộ trước khi chốt `v1.0.4`:

| # | Mức | Hạng mục | Tác động thực tế nếu không sửa |
|---|---|---|---|
| **#1** | **`P0`** | Equip `QTY 101..120` → `QTYLM=120 / LVCAP=70..80 / LVBRK=5..6` + `equip_qtylm_sync_v1` + `Choice A (Lv>=50)` + `Disassemble <=100` + non-equip `QTY <= 100` | Trang bị `QTY 120` gửi từ GM bị khóa `QTYLM=100`, `LVCAP=60`, khiến `装備強化` lệch trần cấp; đồ thường hoặc nguyên liệu tách Gacha có thể bị `QTY > 100`. |
| **#2** | **`P0`** | `GachaPool` mục `Item` chỉ nhận trang bị (`IsEquipCategory`, `743` equips) | Cho phép thêm nguyên liệu/tiêu hao vào `GachaPool` gây **NRE crash** client tại `ShopGachaEquipInfo__Init` → `EquipAllStatus__Init` (`exportAOJP.c:3582519, 3627351`). |
| **#3** | **`P0`** | `GetShopComDetail` crash `HTTP 500` (`ArgumentOutOfRangeException`) khi Shop rỗng | Tắt hết mọi dòng `ShopCatalog.csv` qua GMTool làm `catalog[0]` (`AlchemyAndShopService.cs:1287`) văng 500. |
| **#4** | **`P0`** | WinForms `_numShopQtExp.Maximum = 999_999` văng `ArgumentOutOfRangeException` khi mở item có `QTEXP > 999_999` | Mọi trang bị `QTY >= 110` hoặc phẩm chất cao làm crash form Shop Editor ngay lúc chọn dòng. |
| **#5** | **`P1`** | `int32` overflow tiền tệ (`AddWealthLocked`, `GetWealthAmountLocked`, `TrySpendWealthLocked`) | Cộng dồn Cole/Ether qua GM Mail vượt `int.MaxValue` sẽ tràn thành số âm, phá toàn bộ thanh toán Shop/Gacha. |
| **#6** | **`P1`** | Lọc nhân vật Gacha (`MasterCharaEntry.IsGachaRecruitable`: `37` charas, loại `DF=1,2,8,9`), Catalog `39` (`2` Hero + `37` Gacha), xóa 4 dòng `8/9` khỏi `GachaPool.csv` | `DF=8` (エリカ) & `DF=9` (ナツメ) là biến thể cốt truyện dùng chung `EXC=6` với Hero; quay trúng `1/2/8/9` gây sai đội hình/chỉ số và trùng nhân vật chính. |
| **#7** | **`P1`** | Chặn tràn sức chứa Rucksack (`RCK.CNT <= RCK.SZ`) trên `ReceivePresents` & `BuyShopComItem` + cảnh báo mềm GMTool | Nhận thư GM/mua Shop khi đầy túi đẩy `RCK.CNT > RCK.SZ`, khóa người chơi khỏi World Map (`full_ruck.dat`, Pitfall #27). |
| **#8** | **`P1`** | `GetGachaInfo` hậu Tutorial cấm fallback về Tutorial Gacha `10000` | Khi GM tắt hết các banner thường (`20001..20004`), client hiện lại banner Tutorial miễn phí `10000` (`0 Cole`) cho người chơi cũ! |
| **#9** | **`P2`** | Lọc & validate `TRT` chuẩn `skill.json` (`InventoryKind` `0`/`1`, `585` trait thật = `375` Equip + `210` Item; loại `2,990` skill chiến đấu `-1`) | GMTool cho phép gắn kỹ năng chiến đấu/quái vật làm Trait lên vật phẩm/trang bị! |
| **#10** | **`P2`** | `GachaPool` `QTEXP = 0` tự động tính theo `Qty` (`SaveGachaPool` & `ExecuteGachaLot`), WinForms reset `QtExp` khi đổi `Qty` | Đổi `Qty` trong Pool Editor nhưng giữ `QtExp` cũ làm phẩm chất thực tế bị tụt/nhảy sai khi tăng cấp. |
| **#11** | **`P2`** | Shop Editor: loại trừ lẫn nhau `Wealth` vs `Item`, `LimitKind != None => LimitNum >= 1` (`None => 0`), kiểm tồn tại `Icon > 0` | Lưu được gói `Item` không có `ItemDF`, hoặc `Daily` với `LimitNum=0` (vô nghĩa), hoặc `Icon` hỏng. |
| **#12** | **`P2`** | Gacha Banner Editor: gắn `_numPriceWthG` lên UI, đồng bộ 2 chiều `SellOptions` ↔ `P1`/`P10`, khóa `LotCount ∈ {1, 10}`, Chara `Grade ∈ 2..5`, cảnh báo pool rỗng, cô lập `GetGachaShow` pickup rỗng | `_numPriceWthG` bị tạo nhưng không add vào panel; `LotCount 2..9` làm lệch `PRC` (`CNT_1`/`CNT_10`); `GetGachaShow` rơi sang pool banner khác khi pool banner hiện tại trống. |
| **#13** | **`P2`** | Events: `BuildHomeBanners` luôn kèm Advent đang bật; `SetAdventSeason(persistCsv: true)` bật đồng bộ `ShowHomeBanner=1, ShowGateMapBanner=1`; cảnh báo không chặn trùng Rerun+Canonical & tắt `EV=28` | Bật mùa Advent nhưng không hiện banner trên Home nếu `ShowHomeBanner=0`; tắt nhầm `EV=28` (Hard Mode / 鏡界戦線) làm ẩn 131 quest cốt truyện mà không cảnh báo. |

### 1.2 ⚠️ Re-Plan / Guardrail Callouts Đã Phát Hiện Khi Soi `exportAOJP.c` & Codebase (Bắt Buộc Tuân Thủ!)
> [!IMPORTANT]
> Trong quá trình kiểm chứng 3 điểm bắt buộc trực tiếp từ `exportAOJP.c` và `EquipmentService.cs`, GD đã phát hiện **2 chi tiết kỹ thuật quan trọng** cần được Dev Server thực thi chuẩn xác để **KHÔNG** phát sinh bug ngược:
>
> 1. **Callout #1 — `APIHomePresentReceive` / `PresentManager__OnReceiveReceive` (`exportAOJP.c:3383220–3383841`, `L3384446–3384478`) cho Hạng mục #7:**
>    - Client OG **đã có sẵn cơ chế native** cho nhận một phần (`partial claim`) VÀ từ chối do đầy túi (`Rucksack full`) qua **`ERR = 0` + `API.PRD = [{ ID = p.ID, REASON = 113 }]` + `PNT = remaining` (non-null) + `POP = null`**!
>    - Cụ thể: `PresentManager___cctor` (`L3384455–3384478`, `dump.cs:294929–294932`) map `REASON_DIFF_PF = 97 (0x61)`, **`REASON_OVER_LIMIT = 113 (0x71)`** (`"所持上限を超過するもの"` — **đã có sẵn bản dịch EN** tại `Localization.csv:83782` `APK_SL_7368 = "Exceeds inventory limit"`), và `REASON_UNKNOWN = 99999`.
>    - **BẪY NGUY HIỂM nếu dùng `ERR = 1` + `POP` trên partial claim:** Tại `L3383240–3383250`, khi `ERR != 0`, client gọi `DispAllNotice(1, 0)` rồi **`return;` NGAY LẬP TỨC** — bỏ qua `m_sList = res.PNT` và `UIWrapListBase__CreateList`! Hậu quả là nếu Wealth đã được nhận còn Item bị chặn, thư Wealth đã nhận vẫn hiển thị dính lại trên màn hình Present Box!
>    - **BẪY NGUY HIỂM nếu trả `ERR = 0` kèm CẢ `PRD` LẪN `POP`:** Nút OK trên hộp thoại kết quả native (`_OnReceiveReceive_m__0`, `L3384501`) gọi `DispAllNotice(1, 0)` — sẽ bật **2 hộp thoại trùng nhau liên tiếp**!
>    - **BẪY NGUY HIỂM nếu `REASON` nằm ngoài `{97, 113, 99999}`:** `PRESENT_REASON_MAP[key]` (`L3383754`) sẽ ném `KeyNotFoundException`!
>    - **Kết luận bắt buộc cho #7 (`ReceivePresents`):** Dùng chuẩn OG **`ERR = 0`, `PRD` gồm `{ ID = p.ID, REASON = 113 }` cho từng thư vật phẩm bị đầy túi, `PNT = remaining` (non-null), `POP = null`**! *(Trong khi đó `BuyShopComItem` tiếp tục dùng `ERR = 1` + `POP` với `SRV_TTL_BUY_ERR` + `SRV_MSG_SHOP_RCK_FULL`, khớp 100% mô hình hiện có).*
>
> 2. **Callout #2 — `EquipmentService.ReconcileOnLoadLocked` (`EquipmentService.cs:826–845`) & `ChoosePartyEquip` cho Choice A (Hạng mục #1):**
>    - Client OG **100% an toàn** với `ID=1619` (`QTY=120, QTYLM=120`) đang nằm sẵn trong `EQU` trên Hero `Lv 15`: điểm duy nhất trong toàn bộ `libil2cpp.so` kiểm tra `100 < inv.QTYLM` vs `LEVEL_LIMIT_50 = 50` là `EquipmentSelectItem__Init` (`L3641457–3641475`) — chỉ chạy khi chọn đồ mới trong danh sách trang bị, **không** chạy trên `PartyTop`, `Battle`, hay `装備強化` (`ForgeEnforce`).
>    - **TUY NHIÊN, trong code server hiện tại (`EquipmentService.cs:826–845`),** `ReconcileOnLoadLocked` chạy `SanitizeEquipModelLocked(loaded, mmb, mmb.EQU, null, isVisual: false)` và `subs.RemoveAll(... || !CanCharacterEquip(mmb, it))` trên **MỌI LẦN LOAD**! Ngay khi `equip_qtylm_sync_v1` sửa `ID=1619.QTYLM = 120`, `SanitizeEquipModelLocked` ở lần load kế tiếp (hoặc cùng lần load) sẽ **tự động gỡ `ID=1619` khỏi `mmb.EQU` của Hero `Lv 15`** — đi ngược Choice A của User!
>    - **Kết luận bắt buộc cho #1 (`Choice A`):** Trong `EquipmentService.cs`, thêm tham số `bool allowAlreadyEquippedLimitFlood = false` cho `CanCharacterEquip`:
>      - `ReconcileOnLoadLocked` (cả `mmb.EQU`, `mmb.CD_EQU`, và `SubEquips`): truyền `allowAlreadyEquippedLimitFlood: true` cho vật phẩm **đã mang sẵn (`it.EC == mmb.DF`)**, giúp bảo toàn `ID=1619` trong `EQU` của Hero `Lv 15` qua mọi lần load/restart!
>      - `ChoosePartyEquip` / `ChooseSubEquip`: chỉ cho phép `allowAlreadyEquippedLimitFlood: true` nếu `it.ID` **đã nằm sẵn ở chính trang bị hiện tại của `mmb` trước request đó** (để đổi vũ khí `WR` không vô tình làm rớt `ID=1619` khỏi `AC`), còn khi **mặc mới hoặc mặc lại sau khi tháo ra** (`!wasEquippedOnMmb`) thì bắt buộc `mmb.LV >= 50`!
>      - `BuildFilteredEquipInventoryLocked` & `RecommendEquip`: luôn truyền `allowAlreadyEquippedLimitFlood: false` (tuân thủ 100% OG `Lv >= 50`).

### 1.3 Phân quyền Sở hữu File Tách biệt (Disjoint File Ownership)
| Vai trò | Phạm vi file sở hữu độc quyền |
|---|---|
| **`prd-online-dev-server`** | `src/AOOfflineServer/` (`Game/PlayerStateStore.cs`, `Game/CharaMasterLookup.cs`, `Game/Services/EquipmentService.cs`, `Game/Services/QuestService.cs`, `Game/Services/AlchemyAndShopService.cs`, `Game/Services/EventService.cs`, `Game/Services/GmToolService.cs`, `Endpoints/AuthAndHomeEndpoints.cs`), `config/table/GachaPool.csv`, `tests/AOOfflineServer.SmokeTest/Suites/Suite22_GmToolStudioAudit.cs` (và các suite liên quan nếu cần). |
| **`prd-online-dev-client`** | `src/AOOfflineServer.Launcher/GmTool/` (`Views/GmMailSenderView.cs`, `Views/GmShopGachaView.cs`, `Views/GmEventsView.cs`, `Views/GmCatalogView.cs`, `GmModels.cs`, `Controls/`), `localization/Localization.csv` + compile `python scripts/build_localization.py --compile --only-table` (`0` thay đổi `bundles/en/` và `banners/en/`). |

---

## 2. Verified Client-Server Flow & OG Binary Analysis

### 2.1 Chi tiết OG — `PresentManager__OnReceiveReceive` & `CreateReceivedMessage` (`exportAOJP.c`)
- **Chữ ký & DTO (`dump.cs:344529–344558`, khớp 100% `QuestAndPartyModels.cs:169–180`):**
  - `PresentReceiveData`: `[Key(0)] public long ID;`, `[Key(1)] public int REASON;`
  - `PresentReceive`: `[Key(0)] public List<PresentReceiveData> PRD;`, `[Key(1)] public int SORECE;`
- **Hằng số OG (`PresentManager___cctor`, `L3384446–3384478`):**
  - `REASON_DIFF_PF = 0x61 (97)` → `"プラットフォームが異なるもの"`
  - **`REASON_OVER_LIMIT = 0x71 (113)`** → `"所持上限を超過するもの"` (`APK_SL_7368`: `"Exceeds inventory limit"`)
  - `REASON_UNKNOWN = 99999` → `"その他の理由"`
- **Luồng thực thi trên Client (`L3383220–3383841`):**
  1. `ERR != 0`: gọi `GameStateManager.DispAllNotice(1, 0)` (hiển thị `POP`) và `return;` — **KHÔNG** cập nhật `m_sList = res.PNT` và **KHÔNG** gọi `UIWrapListBase.CreateList()`.
  2. `ERR == 0`:
     - `CreateReceivedMessage(res.API.PRD)` tính `claimed = m_viSend.Count - PRD.Count`:
       - `PRD.Count == 0`: `"プレゼントを受け取りました。"` / `"プレゼントを{N}件受け取りました。"`
       - `PRD.Count > 0 && claimed > 0` (**Partial Claim**): `"プレゼントを{claimed}件受け取りました。\r\n\r\n※受け取れなかったプレゼントが\r\n{failed} 件あります。\r\n所持上限を超過するもの：{failed}件"`
       - `PRD.Count > 0 && claimed <= 0` (**All Blocked**): `"受け取れませんでした。\r\n所持上限を超過するもの：{failed}件"`
     - Xóa `m_viSelect`, gán `m_sList = res.PNT` (bắt buộc non-null!), sort & vẽ lại danh sách (`UIWrapListBase.CreateList`).
     - Mở `DialogCommon.CreateOKDialog(msg, _OnReceiveReceive_m__0)`; khi người chơi nhấn OK gọi `DispAllNotice(1, 0)`. Do đó khi `ERR == 0`, trả **`POP = null`** để tránh bật hộp thoại kép!
     - `SORECE = 0`: nhánh `iVar6 < 1` tại `L3383385` return sạch không NRE.

### 2.2 Chi tiết OG — `ShopGachaPriceItem__Init`, `ShopGachaPriceList__Init` & `ShopMenuGacha__Buy`
- **`ShopGachaPriceItem__Init` (`L3583958–3584120`):**
  - Đọc trực tiếp từng phần tử `GachaSellInfo` (`SELL[]`):
    - `+0x08`: `SELLID` → gửi trực tiếp qua `NetworkManager__GachaLot(gachaDf, sellId)` (`ShopMenuGacha__Buy`, `L3587472–3587478`).
    - `+0x0c`: `SELLGRPID` → gom nhóm nút trên `ShopGachaPriceList__Init` (`L3581523–3581600`).
    - `+0x10`: `WTHDF` (`1` Cole / `2` Ether dùng nhãn giá chuẩn; các mã khác như vé `19/20/21/34` bật nhãn số lượng vé đang có clamp `0..99999`).
    - `+0x18`: `WTHCNT` (giá bán), `+0x1c`: `LOTCNT` (hiển thị `"{LOTCNT}回"`).
- **Đồng bộ `SELL[]` ↔ `PRC[]` (`AlchemyAndShopService.cs:602–617`):**
  - `BuildGachaPriceInfos` tổng hợp `PRC[]` (`CNT_1`, `CNT_10`, `CNT_P`) chỉ theo `s.LotCount == 1` và `s.LotCount >= 10`.
  - Mọi `LotCount` nằm trong `2..9` sẽ rơi khỏi `PRC[]` và sai đồng bộ với `Price1`/`Price10` lẫn giao diện quay `Single (1)` / `Multi (10)` → khóa cứng **`LotCount` ∈ `{1, 10}`** trên cả Server lẫn GMTool!

### 2.3 Chi tiết OG — `ShopGachaEquipInfo__Init` → `EquipAllStatus__Init` (`#2`)
- `ShopGachaEquipInfo__Init` (`L3582413–3582526`) tải `MasterItem` cho từng item trong `GachaShow.PKU.ITM` rồi gọi ngay `EquipAllStatus__Init` (`L3627299–3627388`), đọc `MasterItem.GetParam` & `EquipJobList__Init(*(item + 0x50))` (chỉ có dữ liệu trang bị đầy đủ ở `CATEG 20..49`, `743` vật phẩm trong `master/item.json`). Đưa nguyên liệu/vật phẩm tiêu hao (`CATEG < 20` hoặc `>= 50`) vào `GachaPool` sẽ gây NRE khi mở màn hình chi tiết/pickup Gacha!

### 2.4 Chi tiết OG — `EquipmentSelectItem__Init` (`L3641457–3641475`) & `EquipQualityTier.csv` (`#1`)
- Trong toàn bộ `exportAOJP.c`, `EquipmentSelectItem__Init` (`L3641457`) là **nơi duy nhất** kiểm `if (100 < inv.QTYLM) && (charaLv < EquipmentSelectItem.LEVEL_LIMIT_50)` (`LEVEL_LIMIT_50 = 50`) để bật lớp phủ `m_goLevelLimitRoot` và vô hiệu hóa `ItemBar.SetEnableSelect(false)` trong cửa sổ chọn trang bị.
- `config/table/EquipQualityTier.csv`:
  - `QTY 1..29` → `LVCAP 20, LVBRK 0` | `30..59` → `30, 1` | `60..79` → `40, 2` | `80..89` → `50, 3` | `90..100` → `60, 4` (`RequiresLimitFlood = 0`)
  - `QTY 101..109` → `LVCAP 60, LVBRK 4` | `110..119` → `70, 5` | `120` → **`80, 6`** (`RequiresLimitFlood = 1`, bắt buộc `QTYLM = 120`!).

---

## 3. Detailed Specification for All 13 Issues (`#1` .. `#13`)

### #1 (`P0`) — Equip `QTY 101..120`, `QTYLM=120`, `equip_qtylm_sync_v1` & Choice A (`Lv >= 50`)
1. **`PlayerStateStore.CreateInventoryItem` (`PlayerStateStore.cs:197–221`):**
   - Nếu `IsEquipCategory(categ)`:
     - Clamp `safeQty = Math.Clamp(qty, 1, g.MaxQualityLimit)` (`120`).
     - `qtyLimit = safeQty > g.DefaultQualityLimit ? g.MaxQualityLimit : g.DefaultQualityLimit` (`120` khi `safeQty ∈ 101..120`, ngược lại `100`).
     - Tính `tier = EnhanceService.ResolveEquipQualityTier(safeQty, qtyLimit, snap)` → tự động ra `LVCAP = 70, LVBRK = 5` (`110..119`) và `LVCAP = 80, LVBRK = 6` (`120`)!
   - Nếu **KHÔNG** phải trang bị (`!IsEquipCategory(categ)`):
     - Clamp `safeQty = Math.Clamp(qty, 1, g.DefaultQualityLimit)` (`1..100`) và `qtyLimit = g.DefaultQualityLimit` (`100`).
2. **Validation GM Mail & Gacha Pool (`GmToolService.cs`):**
   - `SendGmMail` & `SaveGachaPool`: vật phẩm **không** phải trang bị (`!IsEquipCategory(categ)`) có `qty > 100` → trả `400 Bad Request` (`Non-equipment items cannot exceed Quality 100.`). Trang bị (`IsEquipCategory(categ)`) chấp nhận `1..120`.
3. **`ExecuteGachaDisassemble` (`AlchemyAndShopService.cs:1045–1060`):**
   - Khi tách trang bị `QTY 101..120` thành nguyên liệu (`CATEG = 11`), clamp `inheritQty = Math.Clamp(target.QTY, 1, snap.Global.DefaultQualityLimit)` (`<= 100`).
4. **Legacy Save Auto-Heal `"equip_qtylm_sync_v1"` (`EquipmentService.ReconcileOnLoadLocked`):**
   - Chạy idempotent **1 lần** nếu `!loaded.AppliedMigrations.Contains("equip_qtylm_sync_v1")` (và **chạy TRƯỚC** đoạn `SanitizeEquipModelLocked` ở `EquipmentService.cs:824`!):
     - Duyệt toàn bộ vật phẩm trong `CON`, `RCK`, `EQU`, `CD_EQU`:
       - Nếu `IsEquipCategory(it.CATEG)` và `it.QTY > snap.Global.DefaultQualityLimit`:
         - Nâng `it.QTY = Math.Min(it.QTY, snap.Global.MaxQualityLimit)` (`120`), đặt `it.QTYLM = Math.Max(it.QTYLM, snap.Global.MaxQualityLimit)` (`120`).
         - Đồng bộ `it.QTEXP = Math.Max(it.QTEXP, EnhanceService.ComputeQualityExp(it.QTY, snap))`.
         - Gọi `var (lvCap, lvBrk, _) = EnhanceService.ResolveEquipQualityTier(it.QTY, it.QTYLM, snap);`: nâng `it.STT.LVCAP = Math.Max(it.STT.LVCAP, lvCap)` (`70` hoặc `80`) và `it.STT.LVBRK = Math.Max(it.STT.LVBRK, lvBrk)` (`5` hoặc `6`).
       - Nếu `!IsEquipCategory(it.CATEG)` và `it.QTY > snap.Global.DefaultQualityLimit`:
         - Clamp `it.QTY = snap.Global.DefaultQualityLimit` (`100`), `it.QTYLM = snap.Global.DefaultQualityLimit` (`100`), `it.QTEXP = EnhanceService.ComputeQualityExp(it.QTY, snap)`.
     - Thêm `"equip_qtylm_sync_v1"` vào `loaded.AppliedMigrations` (cụ thể sẽ tự chữa `Face Veil ID=1619`, `DF=40010022`: `QTY=120, QTYLM=120, LVCAP=80, LVBRK=6` và giữ nguyên trong `EQU`!).
5. **Choice A — Bảo toàn Trang bị Đã Mang Sẵn Trên Hero `< Lv 50` (`EquipmentService.cs`):**
   - Cập nhật `CanCharacterEquip(PartyMemberData mmb, InventoryInfoData invItem, bool allowAlreadyEquippedLimitFlood = false)`:
     - Điều kiện `if (!allowAlreadyEquippedLimitFlood && invItem.QTYLM > g.DefaultQualityLimit && mmb.LV < g.LimitFloodMinEquipCharaLv) return false;`
   - Trong `ReconcileOnLoadLocked`: truyền `allowAlreadyEquippedLimitFlood: true` vào `SanitizeEquipModelLocked` (khi `it.EC == mmb.DF`) và vào bộ lọc `SubEquips` (khi `it.EC == mmb.DF`) → **KHÔNG bao giờ** tự ý tháo `ID=1619` khỏi Hero `Lv 15` lúc load!
   - Trong `ChoosePartyEquip` / `ChooseSubEquip`: kiểm tra xem `it.ID` có đang nằm sẵn trong `mmb.EQU` (hoặc `s.SubEquips[charaDf]`) trước request hay không; chỉ bật `allowAlreadyEquippedLimitFlood` cho các `ID` vốn đang được `mmb` mang sẵn (để đổi vũ khí/áo không làm rớt `ID=1619`), còn nếu người chơi tháo ra rồi mặc lại hoặc mặc đồ `QTY 101..120` mới → `allowAlreadyEquippedLimitFlood = false` → chặn chuẩn OG `Lv >= 50`!
   - Trong WinForms (`GmMailSenderView.cs` & `GmShopGachaView.cs`): hiển thị nhãn cảnh báo màu vàng `AtelierPalette.Amber` ngay khi chọn trang bị với `Qty >= 101`: `"Quality 101–120 (Limit Flood): Requires character Lv ≥ 50 to equip."` (và chặn/clamp `Qty <= 100` ngay khi đối tượng được chọn không phải trang bị!).

### #2 (`P0`) — `GachaPool` Item Chỉ Nhận Trang Bị (`IsEquipCategory`, `743` Equips)
- **Server (`GmToolService.SaveGachaPool`):** Khi `entryKind == "Item"`, kiểm tra `_master.GetItemMasterLookup().ByDf.TryGetValue(itemDf, out var im)` VÀ `PlayerStateStore.IsEquipCategory(im.Categ)` (`20..49`, đúng `743` trang bị trong `item.json`). Trả `400 Bad Request` nếu là nguyên liệu/vật phẩm tiêu hao!
- **WinForms (`GmShopGachaView.cs` / `AtelierItemPickerDialog`):** Khi mở Picker cho `GachaPool` ở chế độ `Item`, truyền cờ lọc `equipOnly: true` (hoặc `GET /admin/gm/catalog?kind=item&equipOnly=true` trả đúng `743` trang bị `CATEG 20..49`) để GM không thể chọn nhầm nguyên liệu.

### #3 (`P0`) — Sửa Crash `HTTP 500` ở `GetShopComDetail` Khi Shop Rỗng
- **`AlchemyAndShopService.GetShopComDetail(int shopDf)` (`L1284–1289`):**
  - Nếu `catalog.Count == 0`, trả `new ShopComDetailData { IMG = string.Empty, DESC = string.Empty, ITEM = [] }` thay vì truy cập `catalog[0]` (tránh `ArgumentOutOfRangeException`).

### #4 (`P0`) — WinForms `_numShopQtExp` `Maximum = 5_000_000` & Defensive `Math.Clamp`
- **`GmShopGachaView.cs:163`:** Nâng `_numShopQtExp` từ `MakeNum(-1, 999999, -1)` lên **`MakeNum(-1, 5_000_000, -1)`** (bảo đảm phủ trọn `QTEXP` tới `QTY=120` và dư địa mở rộng).
- **Defensive Helper (toàn bộ `GmTool/Views/*.cs`):** Tạo helper `SetNumSafe(AtelierNumericBox box, decimal value)` = `box.Value = Math.Clamp(value, box.Minimum, box.Maximum);` và áp dụng cho **tất cả** lệnh gán `.Value` trong `GmShopGachaView`, `GmMailSenderView`, `GmEventsView`, `GmCatalogView` để triệt tiêu `100%` nguy cơ crash `ArgumentOutOfRangeException` khi tải dữ liệu ngoài biên.

### #5 (`P1`) — Chống Tràn `int32` Tiền Tệ (`MaxWealthAmount = 999_999_999`)
- **`PlayerStateStore.cs` (`MaxWealthAmount = 999_999_999`):**
  - **`AddWealthLocked(s, df, amount, isPaid)`:** Dùng phép cộng **`long`** và clamp `[0, MaxWealthAmount]`:
    - `long curFree = Math.Max(0L, entry.CHG.GVN); long curPaid = Math.Max(0L, entry.CHG.PRC);`
    - `long total = curFree + curPaid; long room = Math.Max(0L, MaxWealthAmount - total); long add = Math.Clamp((long)amount, 0L, room);`
    - Cộng `add` vào `PRC` (nếu `isPaid`) hoặc `GVN`, đảm bảo `PRC + GVN <= 999_999_999` và không bao giờ tràn âm `int32`.
  - **`GetWealthAmountLocked(s, df)`:** Tính `(int)Math.Clamp((long)Math.Max(0, entry.CHG.PRC) + Math.Max(0, entry.CHG.GVN), 0L, MaxWealthAmount)`.
  - **`TrySpendWealthLocked(s, df, amount)`:** Tính `long total = (long)Math.Max(0, entry.CHG.PRC) + Math.Max(0, entry.CHG.GVN); if (total < amount) return false;` rồi trừ `GVN` trước `PRC` sau.
- **`GmToolService.SendGmMail`:** Giữ giới hạn `cnt ∈ 1..999_999_999` cho mỗi attachment Wealth.

### #6 (`P1`) — Lọc Nhân Vật Gacha (`37` Charas), Catalog `39` & Xóa `DF=8/9` khỏi `GachaPool.csv`
- **Bằng chứng OG (`master/chara.json`):** Trong `41` nhân vật có `EXC > 0`:
  - `DF=1` (`主人公(男)`), `DF=2` (`主人公(女)`) là Nhân vật chính (`EXC=6`).
  - `DF=8` (`エリカ`), `DF=9` (`ナツメ`) là biến thể cốt truyện dùng chung `EXC=6` với Hero — **không** phải nhân vật quay Gacha.
  - Còn lại đúng **`37` nhân vật Gacha hợp lệ** (`DF=3..7, 1002..5027` có `EXC > 0 && DF is not (1 or 2 or 8 or 9)`).
- **Spec Server (`CharaMasterLookup.cs`, `AlchemyAndShopService.cs`, `GmToolService.cs`, `GachaPool.csv`):**
  1. Thêm thuộc tính lên `MasterCharaEntry`:
     - `public bool IsGachaRecruitable => ExcWealthDf > 0 && Df is not (1 or 2 or 8 or 9);` (`37` charas)
     - `public bool IsCatalogPlayable => ExcWealthDf > 0 && Df is not (8 or 9);` (`39` charas = `2` Hero + `37` Gacha)
  2. **`GET /admin/gm/catalog?kind=chara`:** Trả đúng **`39`** nhân vật (`IsCatalogPlayable`: `2` Hero + `37` Gacha), kèm cờ `extra.gachaRecruitable` (`true`/`false`); hỗ trợ thêm filter `?gachaOnly=true` trả đúng **`37`** nhân vật cho Gacha Pool Picker!
  3. **`GmToolService.SaveGachaPool`:** Với `entryKind == "Chara"`, bắt buộc `chara.IsGachaRecruitable` (`400` nếu cố thêm `DF=1, 2, 8, 9` hoặc NPC).
  4. **`AlchemyAndShopService.RecruitPlayableCharaLocked`:** Guard đầu hàm — nếu `charaDf is 1 or 2` (hoặc `!master.IsGachaRecruitable` khi gọi từ Gacha) → không bao giờ thêm bản sao `DF=1/2` vào `s.Party.MMB`, chuyển ngay sang trả dup candy (`IsNew = false`).
  5. **`config/table/GachaPool.csv`:** Xóa `4` dòng lỗi `L9` (`20001,8`), `L10` (`20001,9`), `L146` (`20004,8`), `L147` (`20004,9`).

### #7 (`P1`) — Chống Tràn Rucksack (`RCK.CNT <= RCK.SZ`) trên `ReceivePresents` & `BuyShopComItem`
1. **`QuestService.ReceivePresents` (`QuestService.cs:1025–1070`) & `AuthAndHomeEndpoints.cs:592–614`:**
   - Tính `rckMax = _store.GetEffectiveRucksackSize(s)` và `rckCur = s.Inventory.RCK?.Count ?? 0`.
   - Duyệt từng thư `p` trong `toReceive`:
     - Đếm `needSlots = (p.ITEM ?? []).Sum(it => Math.Max(1, it.CNT))`.
     - Nếu `needSlots > 0 && rckCur + needSlots > rckMax`:
       - **KHÔNG** cấp vật phẩm, **KHÔNG** xóa `p` khỏi `s.Presents` (giữ nguyên thư trong hộp quà!).
       - Thêm `new PresentReceiveItemResultData { ID = p.ID, REASON = 113 }` (`PresentManager.REASON_OVER_LIMIT = 113`, **chuẩn OG §2.1!**) vào `prd`.
       - Tiếp tục duyệt các thư còn lại — nhờ vậy mọi thư **Wealth (`needSlots == 0`)** hoặc thư Item nhỏ vừa chỗ trống còn lại vẫn được nhận sạch!
     - Ngược lại: nhận vật phẩm/tiền tệ bình thường, tăng `rckCur += needSlots`, xóa `p` khỏi `s.Presents`.
   - Trả **`ERR = 0`, `POP = null`, `API = new PresentReceiveData { PRD = prd, SORECE = 0 }`, `PNT = remaining` (non-null), `INV_ADD`, `WTH`, `ALC`**.
   - *(Đảm bảo tương thích 100% client `PresentManager__OnReceiveReceive` §2.1 cho cả 3 kịch bản: All Success, Partial Claim Wealth+Blocked Item, và All Blocked!)*
2. **`AlchemyAndShopService.BuyShopComItem` (`AlchemyAndShopService.cs:1304–1365`):**
   - Trước khi trừ tiền (`TrySpendWealthLocked`): nếu gói hàng có trao Item (`entry.RewardKind != AoShopRewardKind.Wealth && entry.ItemDf > 0`):
     - Tính `needSlots = Math.Max(1, entry.Count)`, `rckCur = s.Inventory.RCK?.Count ?? 0`, `rckMax = _store.GetEffectiveRucksackSize(s)`.
     - Nếu `rckCur + needSlots > rckMax`: trả ngay **`Err = 1`** kèm `Pop = PlayerStateStore.MakeEnhanceErrorPop(_store.L("SRV_TTL_BUY_ERR", "購入エラー"), _store.L("SRV_MSG_SHOP_RCK_FULL", "リュックの空き容量が不足しています。"))` — **KHÔNG** trừ tiền, **KHÔNG** tăng giới hạn mua!
   - Gói chỉ trao tiền tệ (`RewardKind == Wealth`, `needSlots == 0`) vẫn mua được khi đầy túi.
3. **GMTool Validation & Soft Warning:**
   - `GmToolService.SaveShopItem`: giới hạn `Count` ∈ **`1..99`** (tránh tạo gói bán 1 lần vượt sức chứa Rucksack mặc định 100).
   - `GmMailSenderView.cs`: khi tổng số lượng Item trong danh sách đính kèm (`sum(att.Cnt)` của các `kind == "item"`) `> 50`, hiện cảnh báo mềm màu vàng `AtelierPalette.Amber`: `"Total item attachments (>50) may exceed a player's free Rucksack slots."` (vẫn cho phép gửi, vì `ReceivePresents` đã bảo vệ an toàn).

### #8 (`P1`) — `GetGachaInfo` Hậu Tutorial Cấm Fallback Về Tutorial Gacha `10000`
- **`AlchemyAndShopService.GetGachaInfo` (`L634–635`):**
  - Hiện tại: `banners = enabled.Where(b => inTutorial ? b.TutorialOnly : !b.TutorialOnly).ToList(); if (banners.Count == 0) banners = enabled;` ← **LỖI:** khi `!inTutorial` mà GM tắt hết banner thường, dòng `if (banners.Count == 0) banners = enabled;` nhét lại `10000` (`TutorialOnly=1`, 0 Cole) vào màn hình Gacha của người chơi thường!
  - **Sửa bắt buộc:**
    - Khi `inTutorial == true`: lọc `b.TutorialOnly` (chỉ fallback `enabled` nếu ngay cả `10000` bị thiếu, nhưng `10000` đã được bảo vệ cứng).
    - Khi `inTutorial == false`: **CHỈ** lọc `!b.TutorialOnly` — **KHÔNG** fallback về `enabled`! Nếu tất cả banner thường đều tắt, trả `CTG = []` sạch sẽ (client `ShopMenuGacha` xử lý danh sách rỗng an toàn không crash).

### #9 (`P2`) — Lọc & Validate `TRT` Chuẩn `skill.json` (`585` True Traits = `375` Equip + `210` Item)
- **Bằng chứng OG (`master/skill.json`):** Tổng `4,282` skill chia làm đúng `3` nhóm theo `CategoryList.iInventoryKind`:
  - `iInventoryKind == 0` (**EquipTrait**, `cat 1..19, 34, 35`): **`375`** trait (`skillLV > 0`).
  - `iInventoryKind == 1` (**ItemTrait**, `cat 20..33`): **`210`** trait (`skillLV > 0`).
  - `iInventoryKind == -1` (**Combat/Passive/Enemy Skills**): `2,990` có `skillLV > 0` (`3,697` tổng) — **TUYỆT ĐỐI KHÔNG PHẢI TRAIT VẬT PHẨM!**
- **Spec Server (`MasterDataRepository.cs`, `GmToolService.cs`, `PlayerStateStore.cs`):**
  1. Thêm helper `MasterDataRepository.IsValidTraitForItem(int traitId, int itemCateg)`:
     - `traitId == 0` → `true`.
     - Tra `skill = GetSkillMasterLookup().ById.GetValueOrDefault(traitId)`. Nếu `skill is null || skill.SkillLv <= 0 || skill.InventoryKind is not (0 or 1)` → `false`.
     - Nếu `PlayerStateStore.IsEquipCategory(itemCateg)` (`20..49`) → chỉ nhận **`skill.InventoryKind == 0`** (`375` EquipTraits).
     - Nếu `!PlayerStateStore.IsEquipCategory(itemCateg)` → chỉ nhận **`skill.InventoryKind == 1`** (`210` ItemTraits; lưu ý `10950010 特性継承の証` thuộc `CATEG=11` là ngoại lệ duy nhất trong OG mang EquipTrait `102107..102111` — nếu `itemDf == 10950010` cho phép cả `InventoryKind is 0 or 1`!).
  2. **`GET /admin/gm/catalog?kind=trait`:** Chỉ trả **`585`** trait thật (`InventoryKind is 0 or 1 && SkillLv > 0`), gắn `extra.inventoryKind` (`0` = Equip, `1` = Item) & `extra.equipValid` (`true`/`false`), hỗ trợ filter `?traitScope=all|equip|item`. Loại bỏ hoàn toàn `2,990` combat skills!
  3. **`SendGmMail` & `SaveGachaPool`:** Áp dụng `IsValidTraitForItem(trt, itemCateg, itemDf)` (`400` nếu gắn sai loại hoặc gắn combat skill!).
  4. **`NormalizePresentsLocked`:** Giữ kiểm tra `skillsById.ContainsKey(it.TRT)` (tránh NRE client trên save cũ).
  5. **WinForms (`GmMailSenderView.cs` & `GmShopGachaView.cs`):** Trait Picker tự động lọc đúng `traitScope=equip` cho trang bị / GachaPool, và `traitScope=item` cho vật phẩm tiêu hao/nguyên liệu (hoặc `all` cho `10950010`).

### #10 (`P2`) — `GachaPool` `QTEXP = 0` Auto-Compute
- **Server (`GmToolService.SaveGachaPool` & `AlchemyAndShopService.ExecuteGachaLot`):**
  - Trong `SaveGachaPool`: với `entryKind == "Item"`, nếu `qtExp <= 0` → tự tính `EnhanceService.ComputeQualityExp(qty, snap)` (hoặc lưu `0` và để `ExecuteGachaLot` tự giải); để CSV luôn rõ ràng & khớp `Suite02`/`GachaPool.csv`, chuẩn hóa: `SaveGachaPool` nếu nhận `qtExp <= 0` tự động tính `resolvedQtExp = EnhanceService.ComputeQualityExp(qty, snap)` khi lưu, VÀ trong `ExecuteGachaLot` (`AlchemyAndShopService.cs:967`) truyền `qtExp: entry.QtExp > 0 ? entry.QtExp : -1` để mọi dòng CSV thủ công ghi `0` vẫn tự tính `QTEXP` đúng khi quay!
- **WinForms (`GmShopGachaView.cs`):** Khi chỉnh `_numPoolQty` trên một dòng `Item`, tự reset trường `QtExp` của dòng đang sửa về `0` (auto-compute) để không bị dính `QtExp` cũ của `Qty` cũ!

### #11 (`P2`) — Shop Editor Validation & Mutual Exclusion
- **Server (`GmToolService.SaveShopItem`):**
  1. **Loại trừ lẫn nhau `RewardKind`:**
     - `RewardKind == "Item"`: bắt buộc `ItemDf > 0` tồn tại trong `item.json`, `Count ∈ 1..99`, và ép `RewardWealthDf = 0, RewardWealthCnt = 0`.
     - `RewardKind == "Wealth"`: bắt buộc `RewardWealthDf > 0` tồn tại trong `wealth.json`, `RewardWealthCnt >= 1`, và ép `ItemDf = 0, Count = 0, Qty = 50, QtExp = -1` (khớp chuẩn `GmToolService.cs:1504–1507` & `GmShopGachaView.cs:534–535`).
     - `RewardKind == "Bundle"`: bắt buộc cả `ItemDf > 0` (`Count ∈ 1..99`) lẫn `RewardWealthDf > 0` (`RewardWealthCnt >= 1`).
  2. **Ràng buộc `LimitKind` ↔ `LimitNum`:**
     - Nếu `LimitKind == "None"` → ép `LimitNum = 0`.
     - Nếu `LimitKind != "None"` (`Once` / `Daily` / `Weekly` / `Monthly` / `Total` — đồng bộ đúng enum `AoShopLimitKind` trong `GameConfigEnums.cs`!) → bắt buộc `LimitNum >= 1` (`400` nếu `<= 0`).
  3. **Kiểm tra `Icon > 0`:** Nếu `Icon > 0`, phải tồn tại trong `item.json` (khi `RewardKind != Wealth`) HOẶC `wealth.json` (khi `RewardKind == Wealth`); trả `400` nếu mã Icon không tồn tại! (`Icon == 0` vẫn là auto-fill chuẩn).
- **WinForms (`GmShopGachaView.cs`):** Đổi `RewardKind` tự bật/tắt nhóm ô `Item` vs `Wealth`, đổi `LimitKind == "None"` tự khóa & gán `_numLimitNum = 0` (`!= None` tự đảm bảo `>= 1`), và đồng bộ danh sách dropdown `LimitKind` khớp 100% `AoShopLimitKind`.

### #12 (`P2`) — Gacha Banner Editor & `GetGachaShow` Pickup Isolation
- **Server (`GmToolService.SaveGachaBanner`, `SaveGachaPool`, `AlchemyAndShopService.GetGachaShow`):**
  1. `SaveGachaBanner`: mỗi `SellOption` bắt buộc có `LotCount is 1 or 10` (`400` nếu `2..9` hoặc `<= 0` hoặc `> 10`), `SellId > 0`, `WealthDf` tồn tại trong `wealth.json`, `WealthCnt >= 0`; đồng bộ `Price1` / `Price10` theo `SellOptions` đầu tiên có `LotCount == 1` / `10` (nếu có). Trả kèm `"warnings"` nếu banner chưa có dòng nào trong `GachaPool.csv` (`"Banner has an empty pool — add at least 1 pool entry before enabling."`).
  2. `SaveGachaPool`: với `entryKind == "Chara"`, bắt buộc `Grade ∈ 2..5` (`400` nếu `Grade < 2` hoặc `> 5` — khớp trần sao tối thiểu `2★` của nhân vật OG!).
  3. **`AlchemyAndShopService.GetGachaShow(int gachaDf)` (`L683–684`):** **BỎ** dòng fallback `if (bannerPool.Count == 0) bannerPool = [.. _store.Config.GachaPools];`! Khi 1 banner chưa có dòng pool riêng, trả `PKU = { CRD=[], CHR=[], ITM=[] }` sạch sẽ — không hiển thị nhầm nhân vật/trang bị của banner khác!
- **WinForms (`GmShopGachaView.cs`):**
  1. **Gắn `_numPriceWthG` lên layout form Banner Settings** (hiện tại được khởi tạo ở `L270` nhưng chưa `Controls.Add`!).
  2. **Inline `SellOptions` Editor đồng bộ 2 chiều với `Price1` / `Price10`:** Cho phép chỉnh trực tiếp `WealthDf`, `WealthCnt`, `LotCount` (chỉ nhận dropdown `1` hoặc `10`), `SellId`, `SellGrpId`, thêm/xóa dòng; sửa `Price1`/`Price10` tự cập nhật option tương ứng và ngược lại.
  3. Khi chọn `Chara` trong Pool Editor, khóa `_numPoolGrade.Minimum = 2, Maximum = 5` và mở Picker với `gachaOnly=true` (`37` charas).

### #13 (`P2`) — Events: Active Advent Home Banner, `SetAdventSeason` Sync & Soft Warnings
- **Server (`EventService.cs`, `GmToolService.cs`):**
  1. **`EventService.BuildHomeBanners` (`EventService.cs:507–508`):** Đổi điều kiện từ `.Where(e => e.ShowHomeBanner)` thành **`.Where(e => e.ShowHomeBanner || e.Kind == AoEventKind.Advent)`** (khớp với `BuildBannerInfo` GateMap `L530`!) để mùa Advent đang bật luôn xuất hiện trên Home Banner.
  2. **`EventService.SetActiveAdventSeason(int eventId, bool persistCsv = false)` (`EventService.cs:209–245`):** Khi `persistCsv == true` và `eventId > 0`, đồng bộ ghi **`Enabled = 1, ShowHomeBanner = 1, ShowGateMapBanner = 1`** cho dòng Advent đang bật (và `Enabled = 0, ShowHomeBanner = 0, ShowGateMapBanner = 0` cho các dòng Advent khác) trong `EventSchedule.csv` + `Active = 1/0` trong `AdventSeason.csv` (qua `CsvBackupService` atomic write + rollback).
  3. **`GmToolService.UpdateEvent`:** Trả mảng `"warnings"` (không chặn `200 OK`) trong 2 trường hợp:
     - Bật một sự kiện `IsRerun == true` khi `CanonicalEventId` của nó cũng đang `effectiveEnabled == true` (hoặc ngược lại): `"Event {id} overlaps with canonical/rerun Event {otherId} — both will run simultaneously."`
     - Tắt **`EventID == 28`** (`鏡界戦線 / Hard Mode Mirror Story`): `"Disabling Event 28 (Mirror Story / Hard Mode) hides 131 Hard Mode story quests."`
- **WinForms (`GmEventsView.cs`):**
  - Trước khi gửi request tắt `EventID == 28`, mở hộp thoại xác nhận `MessageBox.Show(..., YesNo, Warning)` cảnh báo ảnh hưởng 131 quest Hard Mode.
  - Hiển thị mảng `warnings` (Rerun overlap / EV=28) rõ ràng trên status bar / banner cảnh báo của tab Events.

---

## 4. Localization Keys & NGUI Bounds (`localization/Localization.csv`)

Đã kiểm tra toàn bộ `localization/Localization.csv` (`0` trùng lặp khóa). Thêm đúng **3 khóa** sau và biên dịch bằng **`python scripts/build_localization.py --compile --only-table`** + **`--verify`** (**0 thay đổi** ở `localization/compiled/bundles/en/` và `banners/en/`):

| Key | JP (`<= 30` chars) | EN (`<= 55` chars) | VI (note) | Nơi dùng & NGUI Fit |
|---|---|---|---|---|
| `SRV_TTL_PRESENT` | `プレゼント` | `Present Box` | `Hộp quà` | Tiêu đề popup/diagnostic Present Box (khớp rộng tiêu đề `DialogCommon` `W >= 320px`). |
| `SRV_MSG_RCK_FULL` | `リュックがいっぱいです。空きを作ってから受け取ってください。` | `Your Rucksack is full. Free up space before claiming.` | `Túi đồ đã đầy. Hãy dọn trống chỗ trước khi nhận.` | Fallback thông báo đầy Rucksack (lưu ý `ReceivePresents` dùng OG native `PRD` `REASON = 113` đã có sẵn `APK_SL_7368..7375`!). |
| `SRV_MSG_SHOP_RCK_FULL` | `リュックがいっぱいのため購入できません。空きを作ってください。` | `Cannot purchase: your Rucksack is full. Free up space.` | `Không thể mua: túi đồ đã đầy. Hãy dọn trống chỗ.` | Popup `ERR=1` trong `AlchemyAndShopService.BuyShopComItem` cùng `SRV_TTL_BUY_ERR` (`L188` đã có). |

---

## 5. OG Data Provenance Matrix (Zero Fabrication)

### 5.1 `[Xác minh OG]` — Kiểm chứng trực tiếp từ 5+3 nguồn
| Hạng mục | Nguồn xác minh cụ thể | Kết luận chuẩn OG |
|---|---|---|
| Present Box Rucksack Full & Partial Claim | `exportAOJP.c:3383220–3383841`, `L3384446–3384478`, `dump.cs:294929–294932, 344529–344558`, `Localization.csv:83782–83788` | `ERR = 0` + `PRD = [{ ID, REASON = 113 }]` (`REASON_OVER_LIMIT`) + `PNT = remaining` + `POP = null` kích hoạt hoàn hảo hộp thoại native JP/EN cho cả partial & full-block, tự làm mới danh sách `PNT`. `ERR != 0` bỏ qua cập nhật `PNT`. |
| Equip Limit Flood `QTYLM > 100` & `Lv >= 50` | `exportAOJP.c:3641457–3641475`, `dump.cs:291652–291667`, `EquipQualityTier.csv` | `EquipmentSelectItem__Init` là nơi duy nhất trên client kiểm `100 < QTYLM` vs `LEVEL_LIMIT_50 = 50` (chỉ trong Equip Picker); `QTY 110..119 → LVCAP 70 / LVBRK 5`, `120 → 80 / 6` yêu cầu `QTYLM = 120`. |
| Gacha Item Pool chỉ nhận Trang bị (`743`) | `exportAOJP.c:3582413–3582526` (`ShopGachaEquipInfo__Init`), `L3627299–3627388` (`EquipAllStatus__Init`), `master/item.json` | `EquipAllStatus__Init` đọc chỉ số/job trang bị không null-check; `item.json` có đúng `743` trang bị `CATEG 20..49`. |
| `ShopGachaPriceItem__Init` & `SELL` ↔ `PRC` | `exportAOJP.c:3583958–3584120`, `L3581523–3581600`, `L3587434–3587480` | Nút mua vẽ từ `SELL[]` (`SELLID`, `WTHDF`, `WTHCNT`, `LOTCNT`), gửi `SELLID` tới `GachaLot`; `PRC[]` chỉ định nghĩa `CNT_1` & `CNT_10` → khóa `LotCount ∈ {1, 10}`. |
| Trait `skill.json` (`585` true traits) | `master/skill.json` `CategoryList` + `m_vList` (`4,282` tổng) | Đúng **`375`** EquipTrait (`iInventoryKind == 0`), **`210`** ItemTrait (`iInventoryKind == 1`), và **`2,990`** (`skillLV > 0`) / `3,697` (tổng) skill chiến đấu (`-1`). |
| Playable vs Gacha Charas (`39` / `37`) | `master/chara.json` (`EXC > 0`: `41` mục) | `DF=1,2` là Hero (`EXC=6`), `DF=8` (エリカ) & `DF=9` (ナツメ) cũng dùng `EXC=6` (không phải Gacha); còn lại đúng **`37`** nhân vật Gacha hợp lệ. |

### 5.2 `[Server-Only / GMTool Hardening]` — Quy ước Đã Chốt
| Hạng mục | Quy cách Đã Khóa |
|---|---|
| `Choice A` legacy equip preservation | `equip_qtylm_sync_v1` tự sửa `ID=1619` (`QTYLM=120, LVCAP=80, LVBRK=6`) và giữ nguyên trên Hero `Lv 15` (không tự tháo ở `ReconcileOnLoadLocked`); áp OG `Lv >= 50` khi tháo ra mặc lại hoặc mặc trang bị `QTY 101..120` mới. |
| Wealth `int32` cap (`MaxWealthAmount`) | `999_999_999` với phép cộng `long` trong `AddWealthLocked`, `GetWealthAmountLocked`, `TrySpendWealthLocked`. |
| Shop/Mail/Gacha/Events GMTool guardrails | `_numShopQtExp.Maximum = 5_000_000`, `SetNumSafe` clamp mọi `NumericUpDown`, Shop `Count 1..99`, Mail soft warning `> 50` items & `Qty 101..120` amber warning, `GetGachaShow` empty pickup isolation, `EV=28` confirm dialog & Rerun overlap warning. |

---

## 6. Acceptance Criteria (`AC-01` .. `AC-16`)

| ID | Hạng mục & Điều kiện Nghiệm thu (Testable) | Bằng chứng Bắt buộc (`prd-online-tester`) | Vai trò |
|---|---|---|---|
| **AC-01** | **#1 Equip `QTY 101..120` + Non-Equip `<=100` + Disassemble Clamp:** `CreateInventoryItem` tự đặt `QTYLM=120, LVCAP=70/LVBRK=5` (`110..119`) và `LVCAP=80/LVBRK=6` (`120`) cho trang bị `QTY 101..120`; clamp `<=100` cho non-equip & `ExecuteGachaDisassemble`; `SendGmMail` & `SaveGachaPool` trả `400` cho non-equip `Qty > 100`. | Tầng 1 (`Suite22` kiểm `CreateInventoryItem` `QTY=50, 100, 105, 115, 120`, non-equip `120 -> 400`, `ExecuteGachaDisassemble` equip `120 -> mat QTY=100`). | `dev-server` |
| **AC-02** | **#1 Legacy `equip_qtylm_sync_v1` & Choice A (`ID=1619`):** Seed save legacy có `Face Veil ID=1619` (`DF=40010022`, `QTY=120, QTYLM=100, LVCAP=60, LVBRK=4`, `EC=1` trên Hero `Lv 15`) → load save: (a) auto-heal lên `QTYLM=120, LVCAP=80, LVBRK=6`; (b) **KHÔNG** tháo `ID=1619` khỏi `mmb.EQU` (kể cả sau reload #2 và sau khi đổi vũ khí `WR` khác); (c) sau khi người chơi tự tháo `ID=1619` ra, thử mặc lại trên Hero `Lv 15` bị chặn (`CanCharacterEquip == false`), nâng Hero `Lv 50` mặc lại thành công. | Tầng 1 (`Suite22` full cycle trên save seed `ID=1619` + reload #2 + đổi `WR` + tháo/mặc lại `Lv 15` vs `Lv 50`). | `dev-server` |
| **AC-03** | **#2 GachaPool Equip-Only (`743` equips):** `SaveGachaPool` chấp nhận `CATEG 20..49` (`743` trang bị), từ chối `400` mọi `Item` ngoài `20..49` (vd `10490001`, `10010001`); `GET /admin/gm/catalog?kind=item&equipOnly=true` trả đúng `743` mục. | Tầng 1 (`Suite22` kiểm `equipOnly=true` count `== 743` + `SaveGachaPool` reject `10490001` `400`). | `dev-server` + `dev-client` |
| **AC-04** | **#3 `GetShopComDetail` Empty Shop Safe:** Tạm tắt toàn bộ `ShopCatalog` → gọi `POST /home/shop/com/Detail` trả `HTTP 200` (không `500`), sau đó khôi phục backup sạch. | Tầng 1 (`Suite22` gọi `GetShopComDetail` khi `Enabled=0` toàn bộ). | `dev-server` |
| **AC-05** | **#4 WinForms `_numShopQtExp` & `SetNumSafe`:** `_numShopQtExp.Maximum == 5_000_000`; chọn sản phẩm có `QTEXP > 1_000_000` (vd `QTY=120`) hoặc giá trị vượt biên trên mọi tab GMTool **không** văng `ArgumentOutOfRangeException`. | Tầng 1 (unit/reflection check + build `0W/0E`) + Tầng 2 (`--capture-gm-ui` chụp Shop/Gacha tab có item `QTEXP > 1M` không crash). | `dev-client` |
| **AC-06** | **#5 `int32` Wealth Overflow Guard:** `AddWealthLocked` cộng `999_999_999` + `999_999_999` clamp sạch tại `999_999_999` (không âm); `GetWealthAmountLocked` & `TrySpendWealthLocked` tính bằng `long`, chi tiêu thành công sau khi chạm trần. | Tầng 1 (`Suite22` gửi 2 thư `999_999_999` Cole → nhận cả 2 → kiểm tổng `== 999_999_999` → mua Shop trừ đúng). | `dev-server` |
| **AC-07** | **#6 Chara Filtering (`37` Gacha / `39` Catalog) & `GachaPool.csv` Clean:** `GachaPool.csv` có `0` dòng `DF ∈ {1, 2, 8, 9}`; `GET /admin/gm/catalog?kind=chara` trả **`39`** (`2` Hero + `37` Gacha), `?gachaOnly=true` trả **`37`**; `SaveGachaPool` trả `400` cho `DF ∈ {1, 2, 8, 9}`; `RecruitPlayableCharaLocked` không bao giờ thêm bản sao `DF=1/2`. | Tầng 1 (`Suite22` kiểm `39`/`37`, `GachaPool.csv` clean, `SaveGachaPool` reject `1/2/8/9`, `RecruitPlayableCharaLocked(1/2)` an toàn). | `dev-server` + `dev-client` |
| **AC-08** | **#7 Rucksack Capacity Guard (`ReceivePresents` OG `PRD=113` & `BuyShopComItem` `ERR=1`):** (a) Lấp đầy `RCK` (`100/100`), gửi `1` thư Wealth (`500 Cole`) + `1` thư Item (`10490001 ×2`) → gọi `home/present/Receive` nhận tất cả: trả **`ERR=0, POP=null`**, `WTH` tăng `+500` và thư Wealth biến mất khỏi `PNT`, thư Item **còn nguyên trong `PNT`** và `API.PRD` chứa `{ ID = itemPresentId, REASON = 113 }`, `RCK.CNT` giữ `<= RCK.SZ`; (b) Khi đầy `RCK`, `BuyShopComItem` gói Item trả **`ERR=1`** kèm `POP` (`SRV_MSG_SHOP_RCK_FULL`), không trừ tiền/không tăng giới hạn mua, trong khi gói `Wealth` vẫn mua được; (c) `SaveShopItem` chặn `Count > 99` (`400`). | Tầng 1 (`Suite22` test cả partial claim + all-blocked claim + Shop Item blocked vs Wealth allowed + `Count=100 -> 400`). | `dev-server` + `dev-client` |
| **AC-09** | **#8 `GetGachaInfo` Post-Tutorial No-Fallback:** Với tài khoản đã xong Tutorial, tạm tắt toàn bộ banner thường (`20001..20004`) → gọi `home/shop/gacha/Info` trả **`CTG = []`** (tuyệt đối KHÔNG chứa `GachaDF = 10000`!). Với tài khoản đang trong Tutorial, vẫn trả đúng `10000`. | Tầng 1 (`Suite22` test cả tài khoản post-tutorial & in-tutorial). | `dev-server` |
| **AC-10** | **#9 True Trait Filtering (`585` = `375` Equip + `210` Item):** `GET /admin/gm/catalog?kind=trait` trả **`585`** trait thật (`?traitScope=equip` = `375`, `?traitScope=item` = `210`, `0` combat skill `-1`); `SendGmMail` & `SaveGachaPool` trả `400` khi gắn combat skill (`-1`) hoặc gắn ItemTrait lên Equip / EquipTrait lên Consumable (vẫn cho phép EquipTrait `102107..102111` trên `10950010`). | Tầng 1 (`Suite22` kiểm `585/375/210` + 4 nhánh `IsValidTraitForItem` hợp lệ & không hợp lệ). | `dev-server` + `dev-client` |
| **AC-11** | **#10 `GachaPool` `QTEXP=0` Auto-Compute:** `SaveGachaPool` nhận `qtExp=0, qty=80` tự tính `QTEXP == EnhanceService.ComputeQualityExp(80)` trong CSV; dòng CSV có `QtExp=0` khi `ExecuteGachaLot` sinh item với `QTEXP == ComputeQualityExp(qty)` (không phải `0`); WinForms reset `QtExp` khi đổi `Qty`. | Tầng 1 (`Suite22` kiểm cả `SaveGachaPool` lẫn `ExecuteGachaLot`). | `dev-server` + `dev-client` |
| **AC-12** | **#11 Shop Editor Mutual Exclusion & Limit/Icon Validation:** `SaveShopItem`: (a) `Wealth` xóa sạch `ItemDF=0`, `Item` xóa sạch `RewardWealthDF=0`; (b) `LimitKind == None` ép `LimitNum=0`, `LimitKind != None` với `LimitNum=0` trả `400`; (c) `Icon > 0` không tồn tại trả `400`; WinForms bật/tắt đúng control theo `RewardKind` & `LimitKind`. | Tầng 1 (`Suite22` kiểm đủ 5 nhánh validation `SaveShopItem`). | `dev-server` + `dev-client` |
| **AC-13** | **#12 Gacha Banner Editor & `GetGachaShow` Isolation:** (a) `_numPriceWthG` hiển thị trên form Banner Settings & lưu đúng `PriceWealthDf`; (b) Inline `SellOptions` editor đồng bộ 2 chiều với `P1`/`P10`, khóa `LotCount ∈ {1, 10}` (`SaveGachaBanner` trả `400` cho `LotCount=5`); (c) `SaveGachaPool` trả `400` cho Chara `Grade=1`; (d) `SaveGachaBanner` trả `warnings` khi pool rỗng; (e) `GetGachaShow` cho banner có pool rỗng trả `PKU` rỗng (không rò rỉ pool banner khác). | Tầng 1 (`Suite22` kiểm `LotCount=5 -> 400`, `Grade=1 -> 400`, empty-pool warning, `GetGachaShow` isolation) + Tầng 2 (`--capture-gm-ui` xác nhận `_numPriceWthG` & `SellOptions` hiển thị sạch). | `dev-server` + `dev-client` |
| **AC-14** | **#13 Events Advent Banner & Warnings:** (a) `BuildHomeBanners` luôn gồm mùa Advent đang bật ngay cả khi `ShowHomeBanner=0`; (b) `SetAdventSeason(1001, persistCsv: true)` ghi đồng bộ `ShowHomeBanner=1, ShowGateMapBanner=1` vào `EventSchedule.csv` + `Active=1` vào `AdventSeason.csv`; (c) `UpdateEvent` trả `warnings` (vẫn `200 OK`) khi bật Rerun chồng Canonical (vd `EV=31` + `EV=14`) và khi tắt `EV=28`; WinForms hiện hộp thoại xác nhận trước khi tắt `EV=28`. | Tầng 1 (`Suite22` kiểm `BuildHomeBanners`, `SetAdventSeason(persistCsv: true)`, `UpdateEvent` warnings cho `EV=31` & `EV=28` + restore backup). | `dev-server` + `dev-client` |
| **AC-15** | **Tầng 2 Live MuMu E2E (`ID=1619` Auto-Heal + Present Box Full Rucksack + WinForms Capture):** Trên DB clone cô lập có `ID=1619` (`QTY=120`) trên Hero `Lv 15`: (1) Vào game xác nhận `ID=1619` vẫn đang mang nguyên trên Hero `Lv 15`, mở **`装備強化`** thấy trần **`Lv 80` (`QTYLM=120`)** và cường hóa được; (2) Gửi thư GM `Wealth + Item` khi túi đầy `100/100` → bấm nhận trên Present Box MuMu chụp PNG thấy hộp thoại native `"所持上限を超過するもの"` / `"Exceeds inventory limit"`, Wealth đã nhận còn thư Item ở lại nguyên trong hộp quà, đóng Present Box UI **không kẹt**; (3) Chạy `--capture-gm-ui` chụp PNG xác nhận không seam/cắt chữ, thấy `_numPriceWthG`, cảnh báo `Qty 101..120`, và không còn `DF=8/9` trong Gacha Picker (`AUDIT_EXIT=0`). | Tầng 2 Live MuMu PNGs (`gm_hardening_proofs/*.png`, `AUDIT_EXIT=0`) + Desktop `--capture-gm-ui` PNGs. | `tester` |
| **AC-16** | **Build, Localization `--only-table`, Full Regression (`Suite01..22`) & Protected Checksums:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`); `build_localization.py --compile --only-table` + `--verify` PASS (`0` diff `bundles/en/` & `banners/en/`); Full `AOOfflineServer.SmokeTest` (`Suite01..Suite22` `FAIL=0, CatchAllCount=0`); `verify_bundle.py` PASS; Dev DB active, baseline checkpoint, APK, EN OBB, PC Caches giữ nguyên SHA-256; không commit/push/đóng gói patch. | Tầng 1 logs + SHA-256 checksums + `git status` check. | `tester` / `qa` |

---

## Change History
| Ngày | Phiên bản | Trạng thái | Ghi chú |
|---|---|---|---|
| `2027-01-01` | `v1.0` | `Approved` | Lập GDD chuẩn cho đợt Hardening 13 hạng mục (`4 P0 + 4 P1 + 5 P2`) + legacy auto-heal `ID=1619` (`Choice A`), kèm 2 phát hiện OG/Codebase sống còn: (1) dùng chuẩn OG `PresentManager` `ERR=0 + PRD(REASON=113) + POP=null` cho Present Box đầy túi thay vì `ERR=1`; (2) miễn trừ `allowAlreadyEquippedLimitFlood` trong `EquipmentService.ReconcileOnLoadLocked` / `ChoosePartyEquip` để không vô tình tháo `ID=1619` khỏi Hero `Lv 15`. |
| `2027-01-02` | `v1.1` | `Approved` | Đồng bộ wording mục #11 `RewardKind == "Wealth"` theo chuẩn thực tế `GmToolService.cs:1504–1507` & `GmShopGachaView.cs:534–535` (`ItemDf = 0, Count = 0, Qty = 50, QtExp = -1`, đóng `DEBT-019`). |
| `2027-01-02` | `v1.1.1` | `Approved` | `§64.1` Zero-Diff CSV fix (#5): `RewardKind == "Wealth"` chuẩn hóa `QtExp = 0` (khớp `90/90` dòng `ShopCatalog.csv` gốc, giữ `QtExp = -1 → ""` cho `Item`/`Pack`). |
