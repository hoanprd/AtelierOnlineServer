# Sổ Nợ Kỹ Thuật & Ghi Chú `P2` Tập Trung (`AOPrivateServer`)

> **Cập nhật lúc:** `2027-01-02` (`§64`, đóng sổ đợt vá **`v1.0.6` Develop-only** — chưa đóng gói `AO_Patch_v1.0.6.zip`; QA `GO_WITH_NOTES`, `0 P0 | 0 P1 | 0` nợ mới).  
> **Quy tắc bắt buộc:** Mọi kết luận `GO_WITH_NOTES` / ghi chú `P2` / bug không chặn / hạng mục hoãn lại từ `prd-online-qa` **bắt buộc** được cấp mã `DEBT-xxx` tại đây (không để tản mác trong `docs/session_report.md`). `prd-online-qa` rà lại bảng này ở mỗi đợt phát hành.

---

## 1. Hạng mục `D3` — An Toàn Concurrency, Asset Clone & Shared DTO *(Hoãn sang `v1.0.6`)*

| ID | Sev | Nhóm | Nguồn / File | Mô tả ngắn | Owner | Target | Status |
|---|---|---|---|---|---|---|---|
| `DEBT-001` | `P2` | Concurrency | `src/AOOfflineServer.Launcher/GmTool/GmIconCache.cs:46,296,379,393,485` | `_pendingDispose` bị truy cập dưới 2 lock khác nhau (`_bannerLock` vs `_lruLock`) và drain không khóa trong `Dispose()`; gom về 1 `_pendingDisposeLock` duy nhất + `Enqueue/Drain`. *(Gồm cả note `P2-2` §60; stress `1,800` ops `0` lỗi.)* | `prd-online-dev-client` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-002` | `P2` | Tech-Art / Bundle | `scripts/build_tutorial_bundles.py:3097-3138` | Giữ nguyên native scene format trên `scene_pairs` Mirror `106/107` (**không** gọi `rename_single_cab`), thêm assert unique `BuildPlayer-<dst_pas>` & khớp `.sharedAssets` externals. | `prd-online-tech-artist` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-003` | `P2` | VFX | `scripts/build_tutorial_bundles.py:3593-3707` | Chốt **`FX-A`**: giữ `fx_aura_0003` `mag_shift=False` (`fd77cd1`) & duyệt động `range(grad.get("m_NumColorKeys", 0))` chỉ clamp `G <= 0.10` khi `mag_shift && Additive`. | `prd-online-tech-artist` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-004` | `P2` | Architecture | `src/AOOfflineServer.Core/GmContracts/` ↔ `src/AOOfflineServer.Launcher/GmTool/GmModels.cs` | Tách đúng **`50`** wire DTOs dùng chung vào `AOOfflineServer.Core.GmContracts` (`GmModels.cs` còn `2` UI-only types; `GmToolService` `21/21` public method typed; `AdminGmEndpoints` bắt chặt `JsonException`). | `prd-online-dev-server` + `prd-online-dev-client` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-005` | `P2` | Testability | `tests/AOOfflineServer.SmokeTest/Suites/Suite22..24*.cs` | Thêm `<InternalsVisibleTo Include="AOOfflineServer.SmokeTest" />` & gỡ sạch toàn bộ reflection (`REFLECTION_HITS=0` trên `Suite22/23/24`). | `prd-online-dev-server` | `v1.0.6` | `DONE (v1.0.6)` |

---

## 2. Hạng mục `D4` — Tự Động Hóa Kiểm Định & Rút Ngắn Vòng Lặp *(Hoãn sang `v1.0.6`)*

| ID | Sev | Nhóm | Nguồn / File | Mô tả ngắn | Owner | Target | Status |
|---|---|---|---|---|---|---|---|
| `DEBT-006` | `P2` | Bundle QA | `.agents/skills/ao-bundle-builder/scripts/verify_bundle.py` | Thêm `--check-art` & `--check-tech-art` (chạy luôn trong `--check-known`, `12.6s`, `102` non-audio bundles `0` collisions, shader allowlist `AltMat_AreaChanger_AsyncReq`, `unity_version` summary, `20050001`, `90` EN banners, `gm_icons.zip`). | `prd-online-artist` + `prd-online-tech-artist` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-007` | `P2` | RE Tooling | `.agents/skills/ao-og-research/scripts/re_lookup.py` | Đã bổ sung `fn`, `prefab`, `routes-audit` (`284` subclass, `288` routes, `198` exact leaves, `0` casing/slash/unexpected missing, `23` leaf + `2` base offline-excluded). | `prd-online-gd` / `prd-online-dev-server` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-008` | `P2` | Release QA | `scripts/verify_gate4.py` *(mới)* | Tự động hóa Gate #4 (`--master-data-dir`/`--spawn-list-dir` RO auto-resolve, mutex fail-fast, Win32 `PostMessageW WM_CLOSE` borderless WinForms). Dry-run `v1.0.5` **`EXIT=0` (`37s`, `0` leftovers)**. | `prd-online-dev-server` + `prd-online-tester` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-009` | `P2` | CI / SmokeTest | `tests/AOOfflineServer.SmokeTest/Suites/Suite25_GlobalInvariantAudit.cs` | Đã thêm **`Suite25` (`25A..25D`, `1.61s`)** + filter `--suite Suite25` (`PASS=4/0`, full `SmokeTest PASS=263/0`). | `prd-online-dev-server` + `prd-online-dev-client` | `v1.0.6` | `DONE (v1.0.6)` |

---

## 3. Hạng mục `D5` — Nội Dung, APK Rebuild & Tách Monolith *(Hoãn sang `v1.0.6` / `APK v1.1` / Theo cơ hội)*

| ID | Sev | Nhóm | Nguồn / File | Mô tả ngắn | Owner | Target | Status |
|---|---|---|---|---|---|---|---|
| `DEBT-010` | `P2` | APK / Loc | `scripts/apk_patch_src/AoUrlRewriter.java:97-108`, `localization/Localization.csv` | Gom 1 đợt rebuild APK để đóng gói bản vá strip `\uFEFF`/case-insensitive scheme (source-only từ `§52`) cùng **10 chuỗi EN APK** pending (`§48`: `Obtain`/`Deliver`/`Power`). | `prd-online-dev-client` | `APK v1.1` | `OPEN` |
| `DEBT-011` | `P2` | Art Tooling | `config/gm/icon_overrides.json`, `scripts/build_gm_icons.py`, `scripts/build_tutorial_bundles.py:3434-3464` | Hợp nhất 2 bảng override icon trùng lặp về 1 nguồn chân lý `config/gm/icon_overrides.json` (`1` force + `19` fallback). | `prd-online-artist` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-012` | `P2` | Art Asset | `config/gm/gm_icons.zip` (`3,114,742 B`, `missing=0`) | Chốt **`PA-A`**: bổ sung `19` fallback OG (`applyToBundles: false`) trong `icon_overrides.json` → `1,736` PNG, **`missing=0/0/0`**, kiểm sheet `art_icon_overrides_sheet.png` `20/20` sắc nét. | `prd-online-artist` | `v1.0.6` | `DONE (PA-A, v1.0.6)` |
| `DEBT-013` | `P2` | Content / Drop | `config/table/GatherDropPool.csv:252` | Chốt **`B-A`**: thêm `10120001 竹` (`Weight=25`) vào Area `6` Grass Normal (`4` dòng `25/25/25/25`, sum `100`, `BOM+CRLF`), khóa bằng `Suite25 25A`. | `prd-online-gd` + `prd-online-dev-server` | `v1.0.6` | `DONE (B-A, v1.0.6)` |
| `DEBT-014` | `P2` | Client / FX | `Game_Chara_BA_Base+<AnimLoad>` (`exportAOJP.c:3941799-3941952`) | Xác minh 100% bug nhị phân APK gốc lành tính (thiếu `else { yield break; }` sau `IsExistAsset == 0`, `0/42` `ba_ch*` thiếu trên `Caches+EN OBB`). | `prd-online-tech-artist` + `prd-online-tester` | `v1.0.6` | `WONTFIX` |
| `DEBT-015` | `P2` | VFX | `CustomBundles/` Mirror `106/107` | Chốt **`MD-A`**: giữ nguyên filter tím `MasterCameraFilterInfo` (không chèn particle UnityPy); kiểm live `Mirror 106` sạch (`0` pink shader). | `prd-online-tech-artist` | `v1.0.6` | `CLOSED (MD-A)` |
| `DEBT-016` | `P2` | Refactor | `build_tutorial_bundles.py` (`3,957 L`), `build_localization.py` (`2,200 L`), `GmToolService.cs` (`2,128 L`), `Suite20` (`1,732 L`), `GameConfigStore.cs` (`1,680 L`), `FieldService.cs` (`1,432 L`), `AlchemyAndShopService.cs` (`1,403 L`), `GmShopGachaView.cs` (`1,378 L`), `AtelierHeroCanvas.cs` (`1,367 L`) | Tách monolith **theo cơ hội** (chỉ tách phần mạch lạc khi có task mới chạm tới file đó; cấm refactor mù). | Owning Dev / Art / Tech-Art | `Opportunistic` | `OPEN` |

---

## 4. Ghi Chú `P2` / Minor Notes Lịch Sử (`§51–§62`)

| ID | Sev | Nguồn | Mô tả ngắn | Owner | Target | Status |
|---|---|---|---|---|---|---|
| `DEBT-017` | `P2` | `§62` / Degree & ExtraQuest | `QuestAndPartyEndpoints.cs:248-261`, `Suite23 23H`, `docs/gdd/degree_title_rewards.md v1.1.2` | `HandleExtraQuestFinish` trả `PNT/DMS/GT/REG`; `Suite23 23H` assert cứng `loc_table.bin`; đồng bộ wording `DegreeService.TTL`. | `prd-online-dev-server` + `prd-online-gd` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-018` | `P2` | `§57` / `TreasureService.cs` & `QuestService.cs` | Đã xóa dead code `GetBusyHuntMembersLocked` và truyền đồng nhất `s` vào `SyncInventoryCounts(s.Inventory, s)`. | `prd-online-dev-server` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-019` | `P2` | `§59` / `docs/gdd/gm_tool_hardening_v104.md v1.1` | Đã đồng bộ wording GDD #11 khớp code & UI (`Wealth Count=0, Qty=50`). | `prd-online-gd` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-020` | `P2` | `§60–§61` / `GmToolForm.CaptureAllViewsAsync` | Thêm `FlushPaint()` (`PerformLayout(); Invalidate(true); Update();`) trước `WaitForPendingIconsAsync(2000)` → `gm_07_gacha.png` hiện đúng icon thật `20090001`. | `prd-online-dev-client` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-021` | `P2` | `§53` / `AlchemyAndShopService.cs:1179`, `scripts/build_localization.py:2150-2153` | Fallback cuối đổi thành `Item #{e.ItemDf}` / `Wealth #{e.RewardWealthDf}`; thêm assert per-row `has_cjk` cho `SRV_SHOP_ITEM_205_DESC`/`206_DESC` (`EXIT=0`). | `prd-online-dev-server` + `prd-online-dev-client` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-022` | `P2` | `§52` / Wave 2 P2 Group B (`W2-A`) | Đã vá **`P2-4`** (`FieldService` snapshot `_store.Config`), **`P2-6`** (`PatchService.cs:729` CSV exact PID match), **`P2-8`** (`MainForm.DialogsAndCapture.cs` 4-btn `Save Bind`, `494/528px`, 100/125/150% DPI PASS), **`P2-9`** (`build_patch.py --auto-launcher`); đóng **`P2-5` (`WONTFIX`)** do `0` APK callers. | `prd-online-dev-server` + `prd-online-dev-client` | `v1.0.6` | `DONE (W2-A)` |
| `DEBT-023` | `P2` | `§54` / Wave 4 `N1/N2` | Client đứng yên ngoài Field không tự bắn `FieldReload` thụ động (`21C` đã cover wire contract); lưu ý legacy `Running` Hunt chặn `ChoosePartyMembers` tới khi kết thúc chuyến cũ (`§57`). | `prd-online-gd` | `Backlog` | `OPEN` |
| `DEBT-024` | `P2` | `§56` / `v1.0.3` / `build_patch.py` | Chốt **`EN-B`**: xác minh `90/90` EN banners đã nằm sẵn trong `AO_BundlePack.zip` & `base_snapshot_v1.0.0.json.gz` (`diff_vs_snap = 0`); giữ diff-only, không thêm `--force-en-banners`. | `prd-online-artist` + `prd-online-dev-server` | `v1.0.6` | `CLOSED (EN-B)` |
| `DEBT-025` | `P2` | `§63` / `scripts/build_patch.py:126-153,393,444` | Đã bổ sung `repo_rel_by_candidate` reverse dirty-map (`server/gm/gm_icons.zip -> config/gm/gm_icons.zip`), verified sống bởi `test_hybrid_updater.py` (`HYBRID_EXIT=0`). | `prd-online-dev-server` | `v1.0.6` | `DONE (v1.0.6)` |
| `DEBT-026` | `P2` | `§63` / `studio_dashboard_mcp.py:238-240,684-686` | `int(defect_counts.get("p*", 0) or 0)` chưa bọc `try/except (TypeError, ValueError)` nên giá trị chuỗi không phải số (vd `"N/A"`) gây `ValueError` thay vì fallback `0`. *(Đã vá bằng `_safe_nonneg_int()` ở `v2.2.1`, QA `PASS`.)* | `PM / Plugin` | `v2.2.1` | `DONE (v2.2.1)` |
| `DEBT-027` | `P2` | `§63` / `dashboard.html:32-44`, `studio_dashboard_mcp.py:135-140,231-245` | (a) Bổ sung fallback Light cho `--color-background-primary/secondary` & `--color-text-primary/secondary` dưới `html[data-theme="light"]` khi preview standalone thiếu host vars; (b) Thêm `setdefault("project"/"task_title")` trong `_ensure_session_shape` cho JSON cũ cụt khóa & thêm `OverflowError` vào `_safe_nonneg_int`. | `prd-online-dev-client` / `PM` | `v2.2.2` | `OPEN` |
