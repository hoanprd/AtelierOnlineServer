# Sổ Nợ Kỹ Thuật & Ghi Chú `P2` Tập Trung (`AOPrivateServer`)

> **Cập nhật lúc:** `2027-01-02` (`§63`, khởi tạo theo Gói `D1` — quy định `PRD Online Game Studio v2.2.0` Gate #5).  
> **Quy tắc bắt buộc:** Mọi kết luận `GO_WITH_NOTES` / ghi chú `P2` / bug không chặn / hạng mục hoãn lại từ `prd-online-qa` **bắt buộc** được cấp mã `DEBT-xxx` tại đây (không để tản mác trong `docs/session_report.md`). `prd-online-qa` rà lại bảng này ở mỗi đợt phát hành.

---

## 1. Hạng mục `D3` — An Toàn Concurrency, Asset Clone & Shared DTO *(Hoãn sang `v1.0.6`)*

| ID | Sev | Nhóm | Nguồn / File | Mô tả ngắn | Owner | Target | Status |
|---|---|---|---|---|---|---|---|
| `DEBT-001` | `P2` | Concurrency | `src/AOOfflineServer.Launcher/GmTool/GmIconCache.cs:46,296,379,393,485` | `_pendingDispose` bị truy cập dưới 2 lock khác nhau (`_bannerLock` vs `_lruLock`) và drain không khóa trong `Dispose()`; gom về 1 `_pendingDisposeLock` (hoặc `_lruLock`) duy nhất. *(Gồm cả note `P2-2` §60.)* | `prd-online-dev-client` | `v1.0.6` | `OPEN` |
| `DEBT-002` | `P2` | Tech-Art / Bundle | `scripts/build_tutorial_bundles.py:3098-3106` | Nhánh `scene_pairs` (`Mirror 106/107`) chỉ gán `m_Name`, chưa gọi `rename_single_cab` và chưa gán `m_AssetBundleName` (khác nhánh `battle_pairs` `:3134,3146`). | `prd-online-tech-artist` | `v1.0.6` | `OPEN` |
| `DEBT-003` | `P2` | VFX | `scripts/build_tutorial_bundles.py:3535,3600-3612` | `fx_aura_0003` đang đặt `mag_shift=False` và hàm `mag_shift` chỉ clamp kênh `G <= 0.10` ở `key0..key2` (bỏ sót `key3+`), tiềm ẩn nguy cơ blowout. | `prd-online-tech-artist` | `v1.0.6` | `OPEN` |
| `DEBT-004` | `P2` | Architecture | `src/AOOfflineServer/Game/Services/GmToolService.cs:17` ↔ `src/AOOfflineServer.Launcher/GmTool/GmModels.cs` | Nhân đôi DTO giữa Server và Launcher dẫn tới trôi schema (`DEF-1` `equipped.ac`, `eb03db6` `DispOrder`/`MailWithdraw`/`AdventSeason`); tách DTO dùng chung vào `AOOfflineServer.Core/GmContracts/`. | `prd-online-dev-server` + `prd-online-dev-client` | `v1.0.6` | `OPEN` |
| `DEBT-005` | `P2` | Testability | `tests/AOOfflineServer.SmokeTest/Suites/Suite23_*.cs`, `Suite24_*.cs` | Đang đọc thành viên `internal` (`ActiveBattleSessions`, `DungeonFloorCache`, `DungeonGimmickPos`, `DungeonFloorQuestAreaAnchors`) qua reflection; cân nhắc thêm `InternalsVisibleTo("AOOfflineServer.SmokeTest")`. | `prd-online-dev-server` | `v1.0.6` | `OPEN` |

---

## 2. Hạng mục `D4` — Tự Động Hóa Kiểm Định & Rút Ngắn Vòng Lặp *(Hoãn sang `v1.0.6`)*

| ID | Sev | Nhóm | Nguồn / File | Mô tả ngắn | Owner | Target | Status |
|---|---|---|---|---|---|---|---|
| `DEBT-006` | `P2` | Bundle QA | `.agents/skills/ao-bundle-builder/scripts/verify_bundle.py` (`295 L`) | Mở rộng kiểm `Icon/*` (kể cả override `20050001`), `Banner/*`, `ADV_Still`, `chara_icon`, `gm_icons.zip`, `fx_aura_0000/0003`, `4` maze FX, `10` `mirror_clone`, trùng `CAB-*` toàn manifest, `m_AssetBundleName`, `m_Shader` non-null & log `unity_version`. | `prd-online-artist` + `prd-online-tech-artist` | `v1.0.6` | `OPEN` |
| `DEBT-007` | `P2` | RE Tooling | `.agents/skills/ao-og-research/scripts/re_lookup.py` | Bổ sung 3 lệnh: `fn <Sym>` (trích hàm `exportAOJP.c`), `prefab <Name>` (AssetRipper), và `routes-audit` (đối chiếu `APIBase.GetActionName()` ↔ `Endpoints/*.cs`). | `prd-online-gd` / `prd-online-dev-server` | `v1.0.6` | `OPEN` |
| `DEBT-008` | `P2` | Release QA | `scripts/verify_gate4.py` *(mới)* | Tự động hóa Gate #4 (`v1.0.0 → vX.Y.Z`): extract `%TEMP%`, non-skip self-swap, route-checked Save Banner/DTO round-trip, `--capture-ui`/`--capture-gm-ui`, `WM_CLOSE` + `Stop-Process -Force` + xóa `%TEMP%`. | `prd-online-dev-server` + `prd-online-tester` | `v1.0.6` | `OPEN` |
| `DEBT-009` | `P2` | CI / SmokeTest | `tests/AOOfflineServer.SmokeTest/` | Thêm **Global Invariant Suite** kiểm chéo `CSV ↔ MasterData ↔ DTO` (`QTYLM`, equip-only GachaPool, `TRT`, `DispOrder`, `Icon`, `FloorQuestGate`), static grep checks (cấm `CreateGraphics()`, cảnh báo `TableLayoutPanel` thiếu `RowStyles`), và gắn filter `--ac`/song song giảm thời gian `<30s`. | `prd-online-dev-server` + `prd-online-dev-client` | `v1.0.6` | `OPEN` |

---

## 3. Hạng mục `D5` — Nội Dung, APK Rebuild & Tách Monolith *(Hoãn sang `v1.0.6` / `APK v1.1` / Theo cơ hội)*

| ID | Sev | Nhóm | Nguồn / File | Mô tả ngắn | Owner | Target | Status |
|---|---|---|---|---|---|---|---|
| `DEBT-010` | `P2` | APK / Loc | `scripts/apk_patch_src/AoUrlRewriter.java:97-108`, `localization/Localization.csv` | Gom 1 đợt rebuild APK để đóng gói bản vá strip `\uFEFF`/case-insensitive scheme (source-only từ `§52`) cùng **10 chuỗi EN APK** pending (`§48`: `Obtain`/`Deliver`/`Power`). | `prd-online-dev-client` | `APK v1.1` | `OPEN` |
| `DEBT-011` | `P2` | Art Tooling | `scripts/build_gm_icons.py:37-39`, `scripts/build_tutorial_bundles.py:3439-3442` | Hợp nhất 2 bảng override icon trùng lặp (`ITEM_OVERRIDES` & `force_overrides`) về 1 nguồn chân lý `icon_overrides.json`. | `prd-online-artist` | `v1.0.6` | `OPEN` |
| `DEBT-012` | `P2` | Art Asset | `config/gm/gm_icons.zip` (`19` missing icons) | **`19` icon thiếu là item thật** (không phải dummy): `5` NL `聖氷` (`10330074..77, 10920020`), `5` vũ khí `真妖精郷` (`20010036..20090035`), `3` giáp (`30010086, 30020097..98`), `6` phụ kiện (`40020075, 40030037, 40030074..78`). Audit EN OBB/AssetStudio/unpack + tạo contact sheet kiểm alpha. | `prd-online-artist` | `v1.0.6` | `OPEN` |
| `DEBT-013` | `P2` | Content / Drop | `config/table/GatherDropPool.csv` (`§51`) | Nguyên liệu `10120001 竹` (*Bamboo*) thiếu nguồn thu thập lặp lại cho Side Ch.34/36 & Commission Ch.37. | `prd-online-gd` + `prd-online-dev-server` | `v1.0.6` | `OPEN` |
| `DEBT-014` | `P2` | Client / FX | `Game_Chara_BA_Base+<AnimLoad>` (`protocol_pitfalls.md #34`, `logcat_boot1.txt`) | NRE pre-existing lặp lại trên nhiều trận (gồm đánh Boss trong dungeon); mở ticket kiểm chứng phân biệt lành tính (`IsExistAsset == 0`) với asset thật bị thiếu. | `prd-online-tech-artist` + `prd-online-tester` | `v1.0.6` | `OPEN` |
| `DEBT-015` | `P2` | VFX | `CustomBundles/` Mirror `106/107` (`docs/session_report.md:739`) | Cảnh clone `Mirror 106/107` hiện chỉ có filter tím `MasterCameraFilterInfo`, chưa có hạt bụi tím riêng (chờ đối chiếu ref OG). | `prd-online-tech-artist` | `v1.0.6` | `OPEN` |
| `DEBT-016` | `P2` | Refactor | `build_tutorial_bundles.py` (`3,957 L`), `build_localization.py` (`2,200 L`), `GmToolService.cs` (`2,128 L`), `Suite20` (`1,732 L`), `GameConfigStore.cs` (`1,680 L`), `FieldService.cs` (`1,432 L`), `AlchemyAndShopService.cs` (`1,403 L`), `GmShopGachaView.cs` (`1,378 L`), `AtelierHeroCanvas.cs` (`1,367 L`) | Tách monolith **theo cơ hội** (chỉ tách phần mạch lạc khi có task mới chạm tới file đó; cấm refactor mù). | Owning Dev / Art / Tech-Art | `Opportunistic` | `OPEN` |

---

## 4. Ghi Chú `P2` / Minor Notes Lịch Sử (`§51–§62`)

| ID | Sev | Nguồn | Mô tả ngắn | Owner | Target | Status |
|---|---|---|---|---|---|---|
| `DEBT-017` | `P2` | `§62` / Degree & ExtraQuest | `HandleExtraQuestFinish` thiếu trả `PNT` khi mở title mới; `Suite23 23H` dùng `if` mềm thay vì assert cứng; đồng bộ mô tả `DegreeService.TTL` trong `docs/gdd/degree_title_rewards.md`. | `prd-online-dev-server` + `prd-online-gd` | `v1.0.6` | `OPEN` |
| `DEBT-018` | `P2` | `§57` / `TreasureService.cs:167` | Hàm `GetBusyHuntMembersLocked` không còn caller (dead code); tham số `state` của `SyncInventoryCounts` truyền khác nhẹ (`null` vs `s`) giữa `TreasureService` và `QuestService`. | `prd-online-dev-server` | `v1.0.6` | `OPEN` |
| `DEBT-019` | `P2` | `§59` / `GmToolService.cs:1494-1497` | Với `RewardKind == Wealth`, code chuẩn hóa `Count=0, Qty=50` (khớp `GmShopGachaView.cs:534-535`), lệch nhẹ câu chữ GDD #11 (`Count=1, Qty=1`). | `prd-online-gd` | `v1.0.6` | `OPEN` |
| `DEBT-020` | `P2` | `§60–§61` / `GmToolForm.CaptureAllViewsAsync` | Capture-order race trong `gm_07_gacha.png`: gọi `WaitForPendingIconsAsync(2000)` trước `WM_PAINT` đầu của `_gridPool` khiến `20090001` thoáng hiện placeholder `"I"` (không phải bug UI thật). | `prd-online-dev-client` | `v1.0.6` | `OPEN` |
| `DEBT-021` | `P2` | `§53` / `AlchemyAndShopService.cs:1159`, `build_localization.py` | Fallback cuối cho `ItemDf` không tồn tại dùng `$"Shop {e.ShopDf}"` thay vì `$"Item #{e.ItemDf}"`; `build_localization.py` chưa có assert `has_cjk` riêng từng dòng cho `205_DESC`/`206_DESC`. | `prd-online-dev-server` + `prd-online-dev-client` | `v1.0.6` | `OPEN` |
| `DEBT-022` | `P2` | `§52` / Wave 2 P2 Group B | 5 mục `P2` Nhóm B còn lại từ đợt audit Pre-`v1.0.2` chưa xử lý (`docs/archive/session_report_v1_0_0_s01_s49.md` / `§52.5` trong `session_report.md`). | `prd-online-dev-server` + `prd-online-gd` | `v1.0.6` | `OPEN` |
| `DEBT-023` | `P2` | `§54` / Wave 4 `N1/N2` | Client đứng yên ngoài Field không tự bắn `FieldReload` thụ động (`21C` đã cover wire contract); lưu ý legacy `Running` Hunt chặn `ChoosePartyMembers` tới khi kết thúc chuyến cũ (`§57`). | `prd-online-gd` | `Backlog` | `OPEN` |
| `DEBT-024` | `P2` | `§56` / `v1.0.3` / `build_patch.py:290` | `90` EN banners trong `localization/compiled/banners/en/` chưa được đóng gói trong `AO_Patch_*.zip` (bản server vá độc lập chưa kèm `AO_BundlePack.zip` mới fallback sạch `200 OK` về banner JP). | `prd-online-artist` + `prd-online-dev-server` | `v1.0.6` | `OPEN` |
| `DEBT-025` | `P2` | `§63` / `scripts/build_patch.py` | `config/gm/gm_icons.zip` được map sang `candidates["server/gm/gm_icons.zip"]`; nếu sau này `config/gm/gm_icons.zip` dirty cục bộ thì key trong `dirty_all` không khớp key trong `candidates` — bổ sung map ngược nguồn↔đích khi check dirty. | `prd-online-dev-server` | `v1.0.6` | `OPEN` |
| `DEBT-026` | `P2` | `§63` / `studio_dashboard_mcp.py:238-240,684-686` | `int(defect_counts.get("p*", 0) or 0)` chưa bọc `try/except (TypeError, ValueError)` nên giá trị chuỗi không phải số (vd `"N/A"`) gây `ValueError` thay vì fallback `0`. *(Đã vá bằng `_safe_nonneg_int()` ở `v2.2.1`, QA `PASS`.)* | `PM / Plugin` | `v2.2.1` | `DONE (v2.2.1)` |
| `DEBT-027` | `P2` | `§63` / `dashboard.html:32-44`, `studio_dashboard_mcp.py:135-140,231-245` | (a) Bổ sung fallback Light cho `--color-background-primary/secondary` & `--color-text-primary/secondary` dưới `html[data-theme="light"]` khi preview standalone thiếu host vars; (b) Thêm `setdefault("project"/"task_title")` trong `_ensure_session_shape` cho JSON cũ cụt khóa & thêm `OverflowError` vào `_safe_nonneg_int`. | `prd-online-dev-client` / `PM` | `v2.2.2` | `OPEN` |
