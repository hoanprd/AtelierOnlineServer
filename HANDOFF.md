# HANDOFF — Atelier Online JP v3.15.3 (`jp.nhnpa.SJAO`) APK Hook + Local Offline Server

> **Cập nhật lúc:** `2027-01-02` (`§64`)  
> **Trạng thái hiện tại:**  
> - **Source Repo (`origin`):** nhánh **`Develop`** (chờ commit/push đợt **`§64` — `v1.0.6` D3–D5 & nợ `P2`** lên `origin/Develop` sau QA **`GO_WITH_NOTES`**, `0 P0 | 0 P1 | 0` nợ mới; **CHƯA đóng gói `AO_Patch_v1.0.6.zip`** theo yêu cầu user, `dist/patches/v1.0.6/` không tồn tại). Giữ nguyên chỉnh sửa cục bộ của user tại `config/table/GachaBanner.csv` (`E60B1ABF...`). *(Cấm merge/push `main` trừ khi user yêu cầu.)*  
> - **Public Patch `Latest`:** **`v1.0.5`** (`https://github.com/hoanprd/AOOfflineServer-Updates/releases/tag/v1.0.5`, Gate #4 PASS 6/6, `prd-online-qa: GO`, `AO_Patch_v1.0.5.zip` `53.17 MB`, `includesLauncher=true`, `minBaseVersion="1.0.0"`, `minApkVersion="1.0.0"`).  
> - **Studio & Quy trình:** **`PRD Online Game Studio v2.2.1`** (`L-1` + `P1/O1`: Custom ScrollView Session Popover thay `<select>` gốc, `color-scheme` Dark/Light, responsive `380px`, WebView UI Checklist, đóng **`DEBT-026`**).

---

### 🔧 Cập Nhật Mới Nhất (`§64`, `2027-01-02` — Vá Sẵn `D3–D5` & Nợ `P2` `DEBT-001..025` Trên `Develop`, Chưa Cắt `v1.0.6`)
- **6 quyết định đã khóa (GDD [v106_debt_d3_d5_hardening.md](file:///e:/PostGitHub/AOPrivateServer/docs/gdd/v106_debt_d3_d5_hardening.md) `v1.2 — Approved`):** `DEBT-013` **`B-A`**, `DEBT-012` **`PA-A`**, `DEBT-015` **`MD-A`**, `DEBT-024` **`EN-B`**, `DEBT-003` **`FX-A`**, `DEBT-022` **`W2-A`**.
- **Đã triển khai & đóng sổ (`18` `DONE` + `P2-4/6/8/9` + `3` `CLOSED/WONTFIX`; còn mở đúng `4` mục `DEBT-010/016/023/027`):**
  - **Server/Tooling:** `src/AOOfflineServer.Core/GmContracts/` (**`50`** shared DTOs, `GmToolService` `21/21` typed, `AdminGmEndpoints` bắt `JsonException`); `InternalsVisibleTo` + `0` reflection ở `Suite22–24`; `Suite25_GlobalInvariantAudit.cs` (`1.61s`, `--suite Suite25`); `re_lookup.py` (`fn`/`prefab`/`routes-audit` `0` mismatch, `23` leaf + `2` base offline-excluded); `scripts/verify_gate4.py` (portable `MasterDataDir`/`SpawnListDir` RO, mutex fail-fast, Win32 `PostMessageW WM_CLOSE` cho borderless WinForms, dry-run `v1.0.5` **`EXIT=0 37s`**); `GatherDropPool.csv` Area 6 Grass `10120001 竹 W=25` (`25/25/25/25`); `HandleExtraQuestFinish` trả `PNT/DMS/GT/REG`; `Suite23 23H` assert cứng; `TreasureService`/`QuestService` bỏ dead code & truyền `s`; `AlchemyAndShopService` fallback `Item #DF`/`Wealth #DF`; `FieldService` snapshot `_store.Config`; `build_patch.py` reverse dirty-map (`server/gm/gm_icons.zip -> config/gm/gm_icons.zip`) + `--auto-launcher`.
  - **Client/Art/Tech-Art:** `GmModels.cs` còn `2` UI-only types; `GmIconCache` gom `_pendingDisposeLock` duy nhất (`1,800` ops `0` err); `GmToolForm` thêm `FlushPaint()` (`gm_07_gacha.png` hiện đúng `20090001`); `PatchService` CSV exact PID match; `MainForm.DialogsAndCapture` hộp thoại LAN `4` nút (`Save Bind`, `494/528px`, 100/125/150% DPI PASS); `build_localization.py` per-row `has_cjk` (`205/206_DESC`); `config/gm/icon_overrides.json` (`1` force + `19` fallback `PA-A`) → **`gm_icons.zip` `3,114,742 B (2.97 MB)`, `1,736` PNG, `missing=0`**; `build_tutorial_bundles.py` `scene_pairs` asserts + dynamic `m_NumColorKeys` (`FX-A`); `verify_bundle.py` thêm `--check-art` & `--check-tech-art` (`102` non-audio bundles, `0` collisions, `12.6s`).
  - **Docs:** `degree_title_rewards.md v1.1.2`, `gm_tool_hardening_v104.md v1.1`, `p2_debt_register.md` (`§64`).
- **Kiểm chứng (`prd-online-tester` + `prd-online-qa`: `GO_WITH_NOTES`, `0 P0 | 0 P1 | 0` nợ mới):** `dotnet build 0W/0E`, `Suite25 4/0`, Full `SmokeTest 263/0` (`CatchAllCount=0`), `verify_bundle.py EXIT=0`, `build_gm_icons.py --verify EXIT=0`, `build_localization.py --verify EXIT=0`, `test_hybrid_updater.py EXIT=0`, `verify_gate4.py` (`v1.0.5`) **`EXIT=0`**, MuMu Relaunch #2 (`logcat=0`) & `Mirror 106` live sạch (`0` pink shader). *Chưa thao tác walk/tap trực tiếp tại `Area 6 Grass` & `ExtraQuestFinish` UI trên MuMu (đã phủ Tier-1 + Area 6 unlock).*
- **`§64.1` (GMTool CSV Zero-Diff Save Fixes — 6 mục, `Scale S`):** Hoàn sạch `config/table/GachaBanner.csv` về `HEAD`, vá đủ 6 chỗ lệch định dạng/ghi đè âm thầm (`PriceWealthDF` ghi số ID + `ParseFlexibleWealthType`, bảo toàn `Categ/Icon/Img/SellId/SellGrpId/LotCount` + unbound banner dropdowns trên `GmShopGachaView`/`GmEventsView`, lọc `opt1/opt10` theo `PriceWealthDF`, `Wealth QtExp=0`, `SaveGachaPool` chèn tại chỗ); `Suite22 22S` byte-for-byte zero-diff trên cả 5 bảng CSV (`PASS=19/0`), Full `SmokeTest` **`264/264 PASS`**, `--capture-gm-ui` (`gm_05/06/07`) sạch. *(Đang chờ commit/push lên `origin/Develop`, chưa cắt `v1.0.6`.)*

---

### 🔧 Cập Nhật Trước (`§63`, `2027-01-02` — Tổng Nghiệm Thu Studio, `/learn L-1` & Backlog `D1 + D2`)
- **`L-1` (Gói A + B + C):**
  - Global Plugin `prd-online-game-studio` → **`v2.2.0`** (gỡ sạch hardcode AO, GDD `<= 220 L` table-first với State-Machine & Cross-Field Invariant/DTO, wake triggers cho `artist`/`tech-artist`, QA Mode A bắt buộc cho `M/L` editor/state-machine + 4-line Adversarial Spot-Check + `DEBT-xxx`, Dashboard `project_root` động & `QA Verdict`/`Open Debt`).
  - Rules tối ưu: `global-rules` (`+§7` Doc-Rotation & Context Budget), `AGENTS.md` thu gọn **`18.6 KB → ~11 KB`**.
  - Workspace `.agents/`: `ao_hook.py` (`v2.2.0` + expanded `SKILL_ROUTES` + guard `ao_private.db`/protected artifacts/`git push main`), cập nhật 4 skills (`ao-server-implement`, `ao-og-research`, `ao-bundle-builder`, `ao-mumu-e2e-test` + `mumu_coords.md`), tạo mới [protocol_pitfalls_post_v1.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls_post_v1.md) (`#46–#58`, giữ `protocol_pitfalls.md` `22.8 KB < 24 KB`).
- **`D1` (Doc Rotation + Sổ nợ `P2`):** Xoay vòng nguyên vẹn `HANDOFF.md` (`121 KB → ~7 KB`) và `docs/session_report.md` (`387 KB → ~88 KB`); tạo sổ nợ tập trung [docs/p2_debt_register.md](file:///e:/PostGitHub/AOPrivateServer/docs/p2_debt_register.md) (`DEBT-001..DEBT-026`, gom toàn bộ **`D3–D5`** hoãn sang `v1.0.6` / `APK v1.1` + `DEBT-026` cho `v2.2.1`).
- **`D2` (An toàn phát hành Git/Windows):** `.gitattributes` (CSV `CRLF`, `Localization.csv` `LF`, scripts), `scripts/build_patch.py` (`--from-git-head`, `--allow-dirty`, chặn dirty tree mặc định), `scripts/test_hybrid_updater.py` (`Case 5` + `Case 5B`, `EXIT=0`).
- **Nghiệm thu (`§63`):** `prd-online-tester` (`AC-01..07`) + `prd-online-qa` (**`GO_WITH_NOTES`**, `0 P0 | 0 P1 | 1 P2`: `DEBT-026`). Chưa `git commit`/`push`.

---

### 🚀 Phát hành Public `Latest`: `AO_Patch_v1.0.5.zip` (`2027-01-02`)
- **URL:** `https://github.com/hoanprd/AOOfflineServer-Updates/releases/tag/v1.0.5` (`publishedAt: 2027-01-01T17:26:21Z`).
- **4 commit gộp trong `v1.0.5` (từ `v1.0.4` `3b6de89`):** `eb03db6` (GMTool Save Banner `DispOrder`, `MailWithdraw` nullables, `AdventSeason` bilingual DTOs), `0a45935` (Degree Title Rewards `R-A` `809/810` + `M-C` `degree_rewards_init_v1` + `1,647` EN degree titles `loc_table.bin`), `04845ad` (Day-7 Login Bonus preview `sheetId+1`), `9b02e7f` (Sheet No.11 `Q-A + F-A`: omit inactive `QuestArea` khỏi `DGN.GIM`, `DungeonFloorQuestAreaAnchors`, `DungeonAnchorAlias.csv` `47` dòng / `27` `FloorQuestGate`).
- **Gói vá tích lũy (`minBaseVersion="1.0.0"`, `minApkVersion="1.0.0"`):** `55,755,167 B` (`53.17 MB`), `26` file, `0` xóa, `includesLauncher=true` (`AOOfflineServer.Launcher.exe` SHA `94f11871818eab3ba75a8c3b89f2f98b64b4d159d57fa8b6d1a6ee91755e72f3`), `GachaBanner.csv` đóng gói bản sạch `HEAD` (`ef327adc...`), `SHA-256 = df82a79f1ba34b9abba1cbed7e6e296d6d1c0e9fc58f9ddd36ddceeaec1863e5`, `latest.json` `1,565 B` (`SHA-256 = 5b0eb820527493ad5c2c385155a65eb7fbfb588587f567909365d5ca188e2e8b`).
- **Gate #4 Clean-Machine (`6/6 PASS`) & QA (`GO`, `0 P0/P1/P2`):** `v1.0.0 → v1.0.5` non-skip self-swap, `health 200` (`tables=49`, `customBundleCount=8226`, `gmIconsCount=1736`), `POST /admin/gm/gacha/banner/save 200 OK`, `WM_CLOSE` & `Stop-Process -Force` `0` leftovers, xóa `%TEMP%` lần #1.

### 🚀 Phát hành Trước: `AO_Patch_v1.0.4.zip` (`2027-01-01`)
- **URL:** `https://github.com/hoanprd/AOOfflineServer-Updates/releases/tag/v1.0.4` (`53.13 MB`, `24` file, `SHA-256 = 18a4d5feb573d98d5210305bbb6e1b0a8b8e043505382ab81d169806410b1ceb`). Bao trọn §57 Treasure Hunt + §58 `Atelier GM Console` + §59 13-Item Hardening & `ID=1619` Auto-Heal + §60 UI Perf & Repaint.

---

## Snapshot Baseline Hiện Hành
- **Build & Test (`§64.1` `v1.0.6` staged on `Develop`):** `dotnet build 0W/0E`, `SmokeTest` **`264/264 PASS`** (`Suite01..Suite25`, `Suite22 22S` zero-diff 5 bảng CSV, `CatchAllCount=0`, `0` reflection ở `Suite22–24`), `verify_bundle.py` **`8,226 PASS`** (gồm `--check-art` & `--check-tech-art`, `102` non-audio bundles `0` collisions), `loc_table.bin` (`356,304 B`, `11,290` keys), `gm_icons.zip` (`3,114,742 B`, `1,736` PNG, **`missing=0`**), `49` bảng CSV nạp runtime (`43` non-ref `config/table/` + `6` `master_override/`, cộng `2` `*Reference.csv`).
- **4 File Bảo Vệ SHA-256 (KHÔNG ghi đè/xóa) + Local Dirty CSV:**
  - `src\AOOfflineServer\bin\Debug\net9.0\data\ao_private.db`: `BCC70B940AABABC598DF8B93675D0966FDC33681F6B14238EFA808A40075F05A`
  - `release_baselines\base_snapshot_v1.0.0.json.gz`: `3979E9DEA25A9F9467517D8072E30BF8262F99E1DA90A6FBB2E901B2353ADE23`
  - `dist\AOOfflineServer_Release\client\AO_JP_v3.15.3_Offline.apk`: `048FDC252C9E372FAE73D10F4C70D84E24E04EF9ABFF6320DA71FEB1FCEB9CE6`
  - `dist\AOOfflineServer_Release\client\AO_EN_v3.15.3_Offline.apk`: `87E3CC612A94F20DD48E9C0D975FDCB546E5931A1437E5FA61E5F6F300FB82D4`
  - `config\table\GachaBanner.csv` *(chỉnh sửa cục bộ của user — giữ nguyên, không commit/leak)*: `E60B1ABF69A940B30C353068D0FBCCE68E4158F4E863873A6650B1E81B0862F5`
- **Persistent Subagents (`PRD Online Game Studio v2.2.0`, effort `XHigh` — tái sử dụng qua `send_message`):**
  - `prd-online-gd` (`Neon`): `dc2b903b-5bd8-4686-9dd1-3021bf9f494f`
  - `prd-online-dev-server` (`Helium`): `b0dc08d5-6cd1-494a-bca6-9310e462dd5c`
  - `prd-online-dev-client` (`Helium`): `91ffe744-d3d6-4f4e-9d08-8264a5171f6e`
  - `prd-online-artist` (`Helium`): `da4d11a6-3036-467b-9d9f-2a32e9aa51a6`
  - `prd-online-tech-artist` (`Helium`): `498b5178-2c3a-4fca-8b15-29f00cebfe5c`
  - `prd-online-tester` (`Helium`): `91ebdcd5-347c-4923-b329-6d21d8b88da4`
  - `prd-online-qa` (`Neon`): `3b0fd01a-dbea-4623-a5fc-8ef91b6d5f11`

## Liên kết Tài liệu & Lưu trữ
- **Sổ nợ `P2` / backlog `v1.0.6` (`D3–D5`):** [docs/p2_debt_register.md](file:///e:/PostGitHub/AOPrivateServer/docs/p2_debt_register.md)
- **Roadmap:** [docs/feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md)
- **Báo cáo phiên hiện hành (`§50+`):** [docs/session_report.md](file:///e:/PostGitHub/AOPrivateServer/docs/session_report.md)
- **Archive `HANDOFF`:** [HANDOFF_history_v2.md](file:///e:/PostGitHub/AOPrivateServer/docs/archive/HANDOFF_history_v2.md) (`2026-12-23 → 2027-01-01`) | [HANDOFF_history_v1.md](file:///e:/PostGitHub/AOPrivateServer/docs/archive/HANDOFF_history_v1.md) (`< 2026-12-24`)
- **Archive `session_report`:** [session_report_v1_0_0_s01_s49.md](file:///e:/PostGitHub/AOPrivateServer/docs/archive/session_report_v1_0_0_s01_s49.md) (`§1–§49`)
