# GDD: `v1.0.6` Debt Wave (`D3–D5` + `P2` Hardening, `DEBT-001..DEBT-025`)

- **Status:** `Approved` | **Version:** `v1.2` | **Scale:** `L` | **Owner:** `prd-online-gd` | **Date:** `2027-01-02`
- **Target:** Push sẵn lên `origin/Develop` (KHÔNG đóng gói `AO_Patch_v1.0.6.zip`, KHÔNG đụng `main` / 4 file bảo vệ / `GachaBanner.csv`).
- **Source Register:** [docs/p2_debt_register.md](file:///e:/PostGitHub/AOPrivateServer/docs/p2_debt_register.md)

---

## 1. Scope Matrix (`DEBT-001..DEBT-025`) & Disjoint File Ownership (`Wave 2A → 2B`)

| Disposition | IDs | Tóm tắt phạm vi |
|---|---|---|
| **Fix Now (Locked)** | `DEBT-001, 002, 003, 004, 005, 006, 007, 008, 009, 011, 012, 013, 017, 018, 019, 020, 021, 022 (P2-4/6/8/9), 025` | Toàn bộ 15 hạng mục kỹ thuật + các lựa chọn đã chốt: `DEBT-013` (`B-A`), `DEBT-012` (`PA-A`), `DEBT-003` (`FX-A`), `DEBT-022` (`W2-A`: vá `P2-4/6/8/9`). |
| **Close (`WONTFIX` / Diff-Only)** | `DEBT-014, 015, 022 (P2-5), 024` | `014`: bug APK gốc lành tính (`exportAOJP.c:3941799–3941952`); `015` (`MD-A`): giữ filter `MasterCameraFilterInfo`; `022 P2-5`: `0` caller APK; `024` (`EN-B`): `90/90` `banners/en/` đã có sẵn trong baseline `v1.0.0`, giữ diff-only. |
| **Out of Scope (`v1.0.6`)** | `DEBT-010, 016, 023` | `010` → `APK v1.1`; `016` → `Opportunistic` (chỉ cắt 13 record đầu `GmToolService.cs` theo `004`, cấm refactor mù 8 monolith khác); `023` → `Backlog` (OG Quirk / legacy Hunt). |

### Phân công Sở hữu File Tách bạch (`0` ghi đè chéo)

| Wave | Vai trò | File sở hữu độc quyền |
|---|---|---|
| **2A** | `prd-online-dev-server` | `src/AOOfflineServer.Core/GmContracts/*.cs`, `src/AOOfflineServer/AOOfflineServer.csproj`, `src/AOOfflineServer/Game/Services/{GmToolService,TreasureService,QuestService,AlchemyAndShopService,FieldService}.cs`, `src/AOOfflineServer/Endpoints/{AdminGmEndpoints,QuestAndPartyEndpoints}.cs`, `config/table/GatherDropPool.csv` (`B-A`), `.agents/skills/ao-og-research/scripts/re_lookup.py`, `scripts/{build_patch,verify_gate4}.py`, `tests/AOOfflineServer.SmokeTest/{Program.cs,Suites/Suite22..25*.cs}` |
| **2A** | `prd-online-artist` | `config/gm/icon_overrides.json`, `scripts/build_gm_icons.py`, `config/gm/gm_icons.zip`, `scripts/build_tutorial_bundles.py` *(chỉ đoạn `L3439–3442`)*, `.agents/skills/ao-bundle-builder/scripts/verify_bundle.py` *(mục Art)* |
| **2B** | `prd-online-dev-client` | `src/AOOfflineServer.Launcher/GmTool/{GmModels,GmApiClient,GmIconCache,GmToolForm}.cs` + `Views/*.cs` *(sau `Core/GmContracts`)*, `Launcher/Services/PatchService.cs`, `Launcher/MainForm.DialogsAndCapture.cs`, `scripts/build_localization.py` (`205/206_DESC`) |
| **2B** | `prd-online-tech-artist` | `scripts/build_tutorial_bundles.py` *(sau Artist: `L3098–3106` scene assert + `L3535,3600–3612` `m_NumColorKeys`)*, `.agents/skills/ao-bundle-builder/scripts/verify_bundle.py` *(sau Artist: mục Tech-Art)* |
| **2B** | `prd-online-gd` *(docs only)* | Đồng bộ wording `DEBT-017` (`degree_title_rewards.md`), `DEBT-019` (`gm_tool_hardening_v104.md`), chốt `Approved` GDD này. |

---

## 2. Verified Technical Contracts (Server, Client, Art, Tech-Art, Tooling)

| Mã | Hợp đồng kỹ thuật bắt buộc |
|---|---|
| `DEBT-001` | `GmIconCache.cs`: tách `private readonly object _pendingDisposeLock = new();` + helper `EnqueuePendingDispose(Bitmap)` / `DrainPendingDispose(int maxKeep)`; mọi truy cập `_pendingDispose` (`L296, 379, 393, 402–405, 485–487`) khóa đúng 1 lock (tránh lồng lock `_bannerLock`↔`_lruLock`). |
| `DEBT-002` | `build_tutorial_bundles.py:3098–3106` (`scene_pairs` Mirror `106/107`): **CẤM** `rename_single_cab()` (hỏng `archive:/buildplayer-*.sharedassets`); giữ `m_AssetBundleName=""` & `preload=0`, thêm assert `BuildPlayer-<dst_pas>` duy nhất & `externals` khớp `.sharedAssets`; `verify_bundle.py` miễn trừ `Scene/MapArea/*`. |
| `DEBT-003` | `build_tutorial_bundles.py:3535,3600–3612`: giữ `fx_aura_0003` `mag_shift=False` (chủ đích `fd77cd1`); lặp động `range(grad.get("m_NumColorKeys", 0))` chỉ clamp `g <= 0.10` khi `mag_shift=True && Additive` (`FX-A`). |
| `DEBT-004` | Chuyển toàn bộ **50 wire DTOs** (13 request + 37 response/shared) vào `src/AOOfflineServer.Core/GmContracts/{GmCommon,GmAccount,GmMail,GmEventShopGacha}Contracts.cs` (`AOOfflineServer.Core` chỉ phụ thuộc `Microsoft.Data.Sqlite`, `net9.0`). Đổi 21 hàm public `GmToolService` từ `object` → strongly-typed DTO; giữ 2 UI-only types (`GmHostContext`, `GmMailDraftAttachment`) ở `Launcher/GmTool/GmModels.cs`. |
| `DEBT-005` | Thêm `<InternalsVisibleTo Include="AOOfflineServer.SmokeTest" />` vào `AOOfflineServer.csproj`; gỡ reflection ở **3 file**: `Suite22:545,548`, `Suite23:160,170`, `Suite24:43,57,67`. |
| `DEBT-006` | `verify_bundle.py`: thêm Art checks (`20050001==20050018`, `512/128`, `Banner/02_Gacha/*`, `banners/en/` 90 PNG, `ADV_Still` 126 & `chara_icon` 369 sample, `gm_icons.zip` `<10 MB`, `1568/127/41`, `manifest.json`) + Tech-Art checks (`CAB-*`/`BuildPlayer-*` unique toàn `102` non-audio bundles ~3.3s, `m_AssetBundleName` miễn trừ Scene, `fx_aura_0000/0003` + `4` maze FX `active_ps>0` & `G<=0.101`, `10` `mirror_clone`, `m_Shader` non-null allowlist `AltMat_AreaChanger_AsyncReq`, in `unity_version`). |
| `DEBT-007` | `re_lookup.py`: thêm 3 subcommand: `fn <Sym>` (stream trích nguyên hàm `exportAOJP.c`), `prefab <Name>` (quét `AssetRipperExportFinal` theo `m_Name`/field), `routes-audit` (đối chiếu `API*` trong `dump.cs` theo `APIBase.GetActionName()` ↔ `Endpoints/*.cs`, tách rõ `0` casing/slash mismatch cho toàn bộ route đã map vs nhóm allowlist `~41` API multiplayer/chat/friend/guild/billing/push `offline-excluded`). |
| `DEBT-008` | `scripts/verify_gate4.py`: nhận `--patch-zip` & `--baseline-zip`, giải nén `%TEMP%`, test non-skip self-swap, gọi loopback `/admin/gm/*` kiểm DTO Save Banner `DispOrder`/Withdraw/Advent, chạy `--capture-ui` & `--capture-gm-ui`, đóng `WM_CLOSE` + `Stop-Process -Force` kiểm `0` process thừa (`adb.exe`, `AOOfflineServer*`), xóa sạch `%TEMP%`. *(Đợt này dry-run bằng `dist/patches/v1.0.5/AO_Patch_v1.0.5.zip` hoặc zip tạm trong `%TEMP%` trên nền `dist/AOOfflineServer_Win64_v1.0.zip`, tuyệt đối không tạo `dist/patches/v1.0.6/`.)* |
| `DEBT-009` | `Suite25_GlobalInvariantAudit.cs` + cờ `--suite <pattern>` trong `SmokeTest/Program.cs`: kiểm chéo `CSV ↔ MasterData ↔ Core/GmContracts` (`QTYLM`, equip-only GachaPool, `TRT`, `DispOrder`, `Icon`, `FloorQuestGate`) + static source scan cấm `CreateGraphics()` và cảnh báo `TableLayoutPanel` thiếu `RowStyles`. |
| `DEBT-011` | `config/gm/icon_overrides.json` (`schemaVersion: 1`, `items: { "<df>": { sourceDf, mode: "force"|"fallback", applyToBundles, includeSmall, reason } }`) — 1 nguồn chân lý cho cả `build_gm_icons.py` và `build_tutorial_bundles.py`. |
| `DEBT-017` | `QuestAndPartyEndpoints.cs:240–265` (`HandleExtraQuestFinish`): gọi `GetCommonSyncState` trả `PNT = pnt`; `Suite23:673–683` (`23H`): đổi `if (TryT(...))` thành assert cứng khi `loc_table.bin` tồn tại; đồng bộ doc `TTL` trong `degree_title_rewards.md`. |
| `DEBT-018/021` | `TreasureService.cs:169–174`: xóa `GetBusyHuntMembersLocked` (`0` caller); `:825` & `QuestService.cs:429,994` truyền `SyncInventoryCounts(s.Inventory, s)`. `AlchemyAndShopService.cs:1179`: fallback cuối `Item #{e.ItemDf}` / `Wealth #{e.RewardWealthDf}`; `build_localization.py:2136`: thêm assert `has_cjk` cho `205_DESC` & `206_DESC`. |
| `DEBT-020` | `GmToolForm.cs:588–591` (`CaptureAllViewsAsync`): gọi `PerformLayout(); Invalidate(true); Update();` **trước** `WaitForPendingIconsAsync(2000)` để `_gridPool` paint & enqueue icon `20090001` trước khi chụp `gm_07_gacha.png`. |
| `DEBT-022/025` | `P2-4` `FieldService.cs`: chụp `var snap = _store.Config;` đầu hàm; `P2-5`: đóng Won't-Fix (`0` caller APK); `P2-6` `PatchService.cs:729`: đổi `find /I "%PID%"` → `tasklist /FI "PID eq %PID%" /FO CSV /NH 2>NUL \| findstr /C:",\"%PID%\"," >NUL`; `P2-8` `MainForm.DialogsAndCapture.cs:70–99`: thêm nút thứ 4 **`Apply` / `Save Bind`** bên cạnh `Push`/`Reset`/`Close` (4 nút `~494px <= 528px` nội width `S(560)`, không tràn 2 dòng) để `Close`/`Esc` bỏ thay đổi trong khi user Wi-Fi thủ công vẫn lưu được `0.0.0.0` không qua ADB; `P2-9` & `DEBT-025` `build_patch.py`: map ngược `repo_rel→cand_key` cho `config/gm/gm_icons.zip` khi check `dirty_all`, thêm `--auto-launcher` bỏ qua publish Launcher khi `git diff` 0 đổi `Launcher/`+`Core/` (`EN-B`: giữ diff-only cho `banners/en/`, không thêm `--force-en-banners`). |

---

## 3. Data-Driven Config, Enums & Migrations
- **`config/gm/icon_overrides.json` *(mới, `DEBT-011` + `DEBT-012 PA-A`)*:** JSON cấu hình `20050001 → 20050018` (`force`, `applyToBundles: true`) + `19` missing icons fallback sibling (`mode: "fallback"`, `applyToBundles: false` → `gm_icons.zip` `missing=0`). Không tăng `LoadedTableCount` (`49` CSV).
- **`config/table/GatherDropPool.csv` (`DEBT-013 B-A`):** Thêm `1` dòng `Area=6, SpotKind=2 (Grass), PoolMode=Normal, ItemDF=10120001 (竹), Weight=25`, cân 4 dòng Grass Area 6 thành `25/25/25/25` (UTF-8 BOM, CRLF). Không sửa `ShopCatalog.csv`.
- **DB Schema & Legacy Migrations:** **`0`** thay đổi schema (`CurrentSchemaVersion = 1`), **`0`** migration save mới.

---

## 4. State-Machine & Cycle-Boundary Table

| Luồng / Thành phần | Boundary (`0 / 1 / Max / Wrap / Post-Clear / Cross-Area`) | Hành vi bắt buộc |
|---|---|---|
| `HandleExtraQuestFinish` (`DEBT-017`) | Hoàn thành EXQ mở Title mới (`0→1` Present) vs đã có Present (`N→N+k`) | Luôn trả `PNT = { CNT, LIST }` (`LIST != null`) qua `GetCommonSyncState` để `ModifyResponseData` bật badge ngay. |
| `GmIconCache.Dispose` (`DEBT-001`) | Background load hoàn tất đồng thời hoặc sau `Dispose()` | `_disposed` check + `_pendingDisposeLock` duy nhất đảm bảo `0` `ObjectDisposedException` & `0` GDI+ leak. |
| `PatchService` swap (`DEBT-022 P2-6`) | `PID=123` khi máy có `PID=1234` hoặc Windows non-EN locale | `tasklist /FO CSV /NH \| findstr /C:",\"%PID%\","` chỉ khớp đúng `PID` ở cột 2 trên mọi locale. |
| LAN Dialog (`DEBT-022 P2-8`) | User tích `chkLanBind` rồi bấm `Close`/`Esc` vs bấm `Apply` (`Save Bind`) / `Push` | 4 nút vừa 1 hàng (`~494px <= 528px`); `Close`/`Esc` **không** lưu & **không** restart server; `Apply`/`Push`/`Reset` mới ghi `EnableLanBind` & restart. |
| `build_patch.py` (`DEBT-025`, `P2-9`) | `config/gm/gm_icons.zip` dirty cục bộ; patch chỉ đổi `server/`/`config/` | Reverse-map bắt dirty kể cả khi đích là `server/gm/gm_icons.zip`; `--auto-launcher` loại Launcher 50 MB khi `Launcher/`+`Core/` không đổi. |
| `CaptureAllViewsAsync` (`DEBT-020`) | Tab Gacha `_gridPool` chưa từng vẽ lần đầu trước khi chờ icon | `PerformLayout + Invalidate(true) + Update` trước `WaitForPendingIconsAsync(2000)` → `0` placeholder `"I"` trên `gm_07_gacha.png`. |

---

## 5. Cross-Field Invariants & Exact Shared-DTO Contract (`DEBT-004`)

| Lệch cũ (`GmToolService.cs` ↔ `GmModels.cs`) | Hợp đồng chuẩn duy nhất trong `AOOfflineServer.Core.GmContracts` |
|---|---|
| `GmAdventUpdateRequest` ↔ `GmEventAdventRequest` | Thống nhất `GmEventAdventRequest { int EventId; bool PersistCsv = true; }` (dùng cả Server & Launcher). |
| `GmGachaSellOptionDto` ↔ `GmGachaSellOption` | Thống nhất `GmGachaSellOption { int SellId; int SellGrpId; int WealthDf = 1; int WealthCnt; int LotCount = 1; }`. |
| `GmMailSendRequest.PlayerIds` (`long[]?` ↔ `List<long>`) & `ExpireDays` (`int?` ↔ `int`) | Thống nhất `List<long> PlayerIds { get; set; } = [];` và `int ExpireDays { get; set; } = 30;` (clamp `1..365` phía server). |
| `GmEventUpdateRequest.PersistCsv` (`true` ↔ `false`) | Thống nhất mặc định `bool PersistCsv { get; set; } = true;`; client truyền tường minh `true`/`false`. |
| `21` response trả anonymous `object` | Toàn bộ 21 method trả concrete DTO (`GmOverviewResponse`, `GmGachaResponse`, `GmSimpleActionResponse`, ...), kiểm compile-time & round-trip JSON (`camelCase`, `DispOrder` string, `Equipped.Ac` `List<long>`, `AdventSeason` `NameEn`/`NameJp`). |

---

## 6. OG Data Provenance Matrix & 6 Locked User Decisions (`Approved`)

- **`[Xác minh OG]`:** (1) `10120001 竹`: `areaDetail.json` có ở `Area 106` (HardMode) nhưng thiếu ở `Area 6` (Normal), cần cho `200034004`/`200036004 (AREA=6)`/`300037002`/`800028087`; (2) `DEBT-012`: `19` ID thật (`10330074..77,10920020`, `20010036,20030035,20040036,20050041,20090035`, `30010086,30020097..98`, `40020075,40030037,40030074..76,40030078`) đều `MISSING_ALL` trên 8 kho; (3) `DEBT-014`: bug nhị phân APK gốc `exportAOJP.c:3941799–3941952` (`0/42` bundle `ba_ch*` thiếu) → đóng `WONTFIX`; (4) `DEBT-002/003/015`: `scene_pairs` Unity chuẩn không rename CAB; `FX_BGEffect_Hard_00/01` nhúng trong scene `sharedAssets`; (5) `DEBT-022 P2-5`: `APIHomeShopGachaLotP` có `0` caller APK; (6) `DEBT-024`: `build_patch.py:363`, `PatchService.cs:71`, `build_release.py:527–531` và `base_snapshot_v1.0.0.json.gz` **đã có đủ `90/90` PNG `banners/en/`** (`diff_vs_snap = 0`).
- **`[Thiếu Data OG / Server-Only]` — 6 Quyết định ĐÃ KHÓA (`2027-01-02`):**
  1. **`DEBT-013` = `B-A`:** Thêm `Area=6, SpotKind=2 (Grass), Normal, 10120001 竹, Weight=25` (4 dòng `25/25/25/25`).
  2. **`DEBT-012` = `PA-A`:** Fallback sibling trong `config/gm/icon_overrides.json` với `applyToBundles: false` → `gm_icons.zip` đạt `missing=0` (không tạo thêm 38 bundle).
  3. **`DEBT-015` = `MD-A`:** Giữ nguyên filter tím `MasterCameraFilterInfo` cho `Mirror 106/107` (đóng `DEBT-015`, rủi ro `0`).
  4. **`DEBT-024` = `EN-B`:** Giữ diff-only hiện hành & đóng `DEBT-024` (`90/90` đã có trong baseline `v1.0.0`, không thêm `--force-en-banners`).
  5. **`DEBT-003` = `FX-A`:** Giữ màu gốc `fx_aura_0003` (`mag_shift=False`), vá vòng lặp động `m_NumColorKeys` khi `mag_shift=True && Additive`.
  6. **`DEBT-022` = `W2-A`:** Vá `P2-4, P2-6, P2-8, P2-9`; đóng `WONTFIX` cho `P2-5` (`0` caller APK).

---

## 7. Acceptance Criteria (`AC-01`..`AC-16`)

| ID | Layer | Yêu cầu & Kết quả mong đợi | Bằng chứng (`Tester` → `QA`) |
|---|---|---|---|
| `AC-01` | Client | `GmIconCache` dùng 1 `_pendingDisposeLock`, stress multi-thread load + `Dispose()` `0` exception/leak (`DEBT-001`). | Unit/stress test + diff. |
| `AC-02` | Tech-Art | `build_mirror_clone_bundles` giữ `scene_pairs` nguyên vẹn + assert `BuildPlayer-<dst_pas>` duy nhất & `externals` khớp `.sharedAssets` (`DEBT-002`). | `verify_bundle.py` PASS `0` err. |
| `AC-03` | Tech-Art | `fx_aura_0003` & `4` maze FX lặp đủ `m_NumColorKeys`, `G<=0.101` cho `mag_shift=True`, `active_ps>0` (`DEBT-003`, `FX-A`). | `verify_bundle.py` PASS. |
| `AC-04` | Server+Client | `50` wire DTOs trong `AOOfflineServer.Core/GmContracts/`, `0` type trùng trong `GmToolService.cs`/`GmModels.cs`, 21 method trả concrete DTO (`DEBT-004`). | `dotnet build 0W/0E` + `Suite22` & `Suite25` DTO round-trip. |
| `AC-05` | Server | `InternalsVisibleTo` hoạt động, `0` reflection `GetProperty`/`GetMethod` còn lại trong `Suite22/23/24` (`DEBT-005`). | Grep `0` hits + `SmokeTest` PASS. |
| `AC-06` | Art+Tech-Art | `verify_bundle.py --manifest --check-known` phủ đủ Art + Tech-Art checks (`102` non-audio bundles, `gm_icons.zip`, `CAB`, `m_Shader`, `unity_version`) (`DEBT-006`). | Log `verify_bundle.py` exit `0`. |
| `AC-07` | Tooling | `re_lookup.py` chạy sạch `fn`, `prefab`, `routes-audit`: **`0` casing/slash mismatch** giữa toàn bộ route đã map với `APIBase.GetActionName()` + tách rõ báo cáo nhóm allowlist `~41` API `offline-excluded` (`DEBT-007`). | CLI output 3 lệnh exit `0`. |
| `AC-08` | Release QA | `scripts/verify_gate4.py` dry-run vào `%TEMP%` bằng `dist/patches/v1.0.5/AO_Patch_v1.0.5.zip` (hoặc zip tạm sinh trong `%TEMP%` rồi xóa ngay) trên nền `dist/AOOfflineServer_Win64_v1.0.zip` — kiểm self-swap + DTO Save Banner + `--capture-ui`/`--capture-gm-ui` + `0` leftover procs + xóa `%TEMP%`; **tuyệt đối không tạo `dist/patches/v1.0.6/`** (`DEBT-008`). | Log `verify_gate4.py` exit `0` + `0` file trong `dist/patches/v1.0.6/`. |
| `AC-09` | CI/Smoke | `Suite25_GlobalInvariantAudit.cs` PASS (CSV↔MasterData↔GmContracts + static grep `CreateGraphics`/`RowStyles`) & `--suite Suite25` chạy `<30s` (`DEBT-009`). | Log `SmokeTest --suite Suite25` & full suite `FAIL=0`. |
| `AC-10` | Art | `config/gm/icon_overrides.json` dùng chung cho `build_gm_icons.py` & `build_tutorial_bundles.py` (`20050001==20050018`); `19` icons áp dụng **`PA-A`** (`applyToBundles: false`, `gm_icons.zip` `missing=0`) (`DEBT-011/012`). | `build_gm_icons.py` manifest (`missing=0`) + contact sheet PNG. |
| `AC-11` | Server | `10120001 竹` thu thập được trên Area `6` Grass (`B-A`: 4 dòng `25/25/25/25`), mở khóa mượt `200034004`/`200036004`/`300037002`/`800028087` (`DEBT-013`). | `SmokeTest` Area 6 gather test PASS. |
| `AC-12` | Server+Loc | `HandleExtraQuestFinish` trả `PNT`; `Suite23 23H` assert cứng `loc_table.bin`; `TreasureService` xóa dead code & đồng bộ `SyncInventoryCounts`; `Shop` fallback `Item #DF`; `build_localization.py` kiểm `205/206_DESC` (`DEBT-017/018/021`). | `SmokeTest` + `build_localization.py --verify` PASS. |
| `AC-13` | Client | `CaptureAllViewsAsync` paint trước wait → `gm_07_gacha.png` hiện đủ icon `20090001` (`0` placeholder `"I"`); LAN dialog có đủ 4 nút (`Push`/`Reset`/`Apply`/`Close`, vừa 1 hàng `<= 528px`) trong đó `Close`/`Esc` không lưu/restart server còn `Apply` lưu `0.0.0.0` không qua ADB; `PatchService` CSV PID match (`DEBT-020`, `P2-6/8`). | `gm_07_gacha.png` visual check + LAN dialog DPI capture + unit test `PatchService`/LAN. |
| `AC-14` | Server/Patch | `FieldService` 1 snapshot `snap`; `build_patch.py` reverse dirty-map cho `config/gm/gm_icons.zip`, `--auto-launcher`, và giữ diff-only cho `banners/en/` (`EN-B`, đóng `DEBT-024`) (`P2-4/9`, `DEBT-024/025`). | `test_hybrid_updater.py` + dry-run `%TEMP%` (đã xóa). |
| `AC-15` | Live E2E | Tier-2 Live MuMu (DB clone cô lập): Area `6` Grass nhặt `10120001 竹` + ExtraQuest Finish nhảy badge `PNT` + Relaunch #2 sạch (`MD-A`: giữ nguyên filter Mirror `106/107`). | PNG MuMu + `ao_e2e.py audit` `EXIT=0`. |
| `AC-16` | Docs/Guard | `DEBT-014/015/022(P2-5)/024` đóng sạch, `DEBT-017/019` GDD synced, `p2_debt_register.md` cập nhật trạng thái; `4/4` protected SHA-256 & `GachaBanner.csv` nguyên vẹn; không đóng gói `AO_Patch_v1.0.6.zip`. | `git status` + SHA-256 log. |

## Change History
- `2027-01-02` (`v1.0` — `Awaiting User Decision`): Hợp nhất kết quả Discovery từ `GD`, `Artist`, `Tech-Artist` cho toàn bộ `DEBT-001..DEBT-025`, khóa ranh giới file `Wave 2A→2B`, liệt kê 6 quyết định chờ user chốt và `AC-01..AC-16`.
- `2027-01-02` (`v1.1` — `Awaiting User Decision`): Áp dụng 4 chỉnh sửa QA Mode A: (1) Đính chính `DEBT-024` (`90/90` `banners/en/` đã có trong baseline `v1.0.0`, đổi khuyến nghị sang `EN-B` diff-only + cờ `--force-en-banners` nếu chọn `EN-A`); (2) Chỉnh `AC-07` `routes-audit` kiểm `0` mismatch trên route đã map + allowlist `~41` API `offline-excluded`; (3) Làm rõ `DEBT-022 P2-8` thêm nút thứ 4 `Apply`/`Save Bind` (4 nút `~494px <= 528px`) tách khỏi `Close`/`Esc`; (4) Chốt `AC-08` dry-run trên `AO_Patch_v1.0.5.zip` (hoặc zip `%TEMP%`), cấm tạo `dist/patches/v1.0.6/`.
- `2027-01-02` (`v1.2` — `Approved`): User duyệt & khóa trọn 6 quyết định khuyến nghị (`B-A`, `PA-A`, `MD-A`, `EN-B`, `FX-A`, `W2-A`); chuyển trạng thái sang `Approved` để kích hoạt `Wave 2A → Wave 2B` và đẩy sẵn lên `origin/Develop` (chưa đóng gói `AO_Patch_v1.0.6.zip`).
