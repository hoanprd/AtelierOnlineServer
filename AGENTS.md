# PROJECT AOPRIVATESERVER RULES & GUIDELINES

Áp dụng riêng cho workspace `E:\PostGitHub\AOPrivateServer` (kế thừa `global-rules` và **`prd-online-game-studio v2.2.1`** — không lặp lại 5 Cổng Chất Lượng hay mô tả vai trò chung đã nằm trong plugin rule).

---

## 1. Đồng bộ Ngữ cảnh Riêng (`Pre-Flight`)
Trước khi phân tích, sửa protocol, gameplay, asset hay đóng gói:
1. Đọc [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md) (trạng thái mới nhất của server `.NET 9`, MuMu 12, bản vá & 4 file bảo vệ SHA-256).
2. Đọc [docs/p2_debt_register.md](file:///e:/PostGitHub/AOPrivateServer/docs/p2_debt_register.md) (sổ nợ `DEBT-xxx` tập trung) và mục gần nhất của [docs/session_report.md](file:///e:/PostGitHub/AOPrivateServer/docs/session_report.md).
3. **Bắt buộc đọc & cập nhật [docs/feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md)** khi làm bất kỳ giai đoạn/tính năng nào thuộc lộ trình (cập nhật `✅/🟡/🟠/🔒/❌` ngay sau khi hoàn tất & kiểm chứng).

---

## 2. Nguồn Tư liệu Đa nguồn Bắt buộc (`OG JP v3.15.3`)
### Nhóm A — 5 Nguồn Gốc (`v3.15.3`)
1. **Workspace `E:\PostGitHub\AOPrivateServer`:** `src\AOOfflineServer*\`, `hooks\ao_frida_hook.js`, `tools\dump_arm64\` (`dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`).
2. **AssetRipper Full JP:** `E:\PostGitHub\LastestAtelierOnlineDataJP\AssetRipperExportFinal` (`ExportedProject\Assets\Resources\tutorialserverdata\`, prefabs, scenes, scripts).
3. **Lastest JP (`PC Caches` + `AssetStudio` + APK) & Kho bổ sung `EN OBB`:**
   - `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches` (`3,946` file — **CHỈ ĐỌC, CẤM XÓA/SỬA**).
   - `AOFullJPData`, `AssetStudioExport`, APK gốc `ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk`.
   - **`EN OBB` (`com.boltrend.atelieren-1.0.0.6`, `33,427` file, cấu hình portable qua `EnObbAssetsPath` — CHỈ ĐỌC):** Dùng trực tiếp bundle trung lập ngôn ngữ (`Scene/MapArea`, `Dungeon/*`, `Game/Gimmick`, `Effect/Particle`, `townmap_spotdata_*`, giọng JP `Sound/Vo/ADV`); **bắt buộc vá chữ EN→JP** trên `townmap_map_*`, `UI_Field_Title`, `Banner`; **TUYỆT ĐỐI KHÔNG** dùng `Master/` hay `ADV/` từ EN thay bản JP gốc.
4. **Repo Data Unpack:** `E:\PostGitHub\atelier_online_data_unpack` (`38` MasterData JSON, `1,496` ADV, `73` SpawnList, Voice, BGM, ảnh).
5. **Ghidra RE:** `E:\ProjectAO\GhỉraExport\exportAOJP.c`, `dump.txt`, `part_*.txt` — chân lý cao nhất cho `*Formatter`, enum, route, công thức `v3.15.3`.

### Nhóm B — Lịch sử Rebuild & Thiết kế
6. `E:\PostGitHub\AO` (`~469` file `.cs`).
7. Chat `Project AO Main` (`b548421c-7dad-4de4-8dab-f81b9bc4f0a8`) & Chat `Trợ lý` (`77fc9913-7b90-4a04-a511-8695cb9cf48a`).

*(Dùng `.agents/skills/ao-og-research/scripts/re_lookup.py` thay vì search rời rạc.)*

---

## 3. Tự động Kích hoạt Workspace Skills
| Ngữ cảnh công việc | Skill bắt buộc đọc `SKILL.md` |
|---|---|
| Cốt truyện, quest, drop, công thức, MessagePack, GDD, điều tra khác OG | **[ao-og-research](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-og-research/SKILL.md)** |
| Sửa server `.NET 9`, GMTool, CSV/enum config, pitfalls `#1–#58` | **[ao-server-implement](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/SKILL.md)** |
| `CustomBundles`, `gm_icons.zip`, `00/03/06/07_field_title`, FX, Mirror, Voice/BGM | **[ao-bundle-builder](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-bundle-builder/SKILL.md)** |
| Tier-2 MuMu 12, Frida, `ao_e2e.py`, Relaunch #2, Gate #4 Patch `.zip` | **[ao-mumu-e2e-test](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-mumu-e2e-test/SKILL.md)** |

---

## 4. Bất Biến Kỹ Thuật, Release Guard & Kiểm Chứng Riêng Của `AOPrivateServer`
1. **Protocol MessagePack 0-based:** Khớp 1:1 `*Formatter` (`exportAOJP.c`), lớp cha trước lớp con, chuỗi/mảng non-null bắt buộc (`PartyMember.ROLE`, `UserInfo.URL = ""`, `CD_V` dài `9`, `CD_V` request nullable). Tham khảo `protocol_pitfalls.md` (`#1–#45`) & `protocol_pitfalls_post_v1.md` (`#46–#58`).
2. **Invariants Tân thủ Chuẩn OG:** Đồ tân thủ **`30029999`** (cả Nam `GEN=1` & Nữ `GEN=2`), `3` công thức đầu (`10350001`, `10490001`, `20090001`), `3` ủy thác đầu (`300001001..003`), party `1` người chơi, khay vật phẩm trận `LIM=2` rỗng.
3. **Kiến trúc Modular & Data-Driven CSV:**
   - Route tại `src\AOOfflineServer\Endpoints\*Endpoints.cs` (`Program.cs` chỉ gọi `AoServerApp.Build(args)`). DAG Layer 0–4 không chu trình (`AOOfflineServer.Core` → Layer 0 → `16+` Domain Services → `PlayerStateService` Facade). Tách dần file `>1,000 L` theo cơ hội khi chạm tính năng mới.
   - **`49` bảng config nạp runtime** (`43` non-ref `config/table/*.csv` + `6` `config/master_override/*.csv`, cộng `2` `*Reference.csv` tra cứu không nạp runtime). Định dạng UTF-8 BOM, `,`, `2` dòng header (`//` ẩn dòng), tuân `.gitattributes` (`config/{table,master_override}/*.csv` **CRLF**, `localization/Localization.csv` **LF**). Cấm hardcode data mới vào C# — đồng bộ `GameConfigEnums.cs` + `GameConfigModels.cs` + `GameConfigStore.cs` + `EnumReference.csv` + `config/README.md`.
   - Override MasterData APK đi qua `config/master_override/*.csv` + `scripts\sync_master_csv.py`.
4. **Đường dẫn Portable:** Cấm hardcode ổ đĩa (`C:\`, `D:\`, `E:\`) trong file Git-tracked (`src\`, `tests\`, `appsettings.json`, `scripts\`, `hooks\`). Dùng `AoPathResolver.cs`, `scripts\_ao_paths.py`, `appsettings.Local.json` (gitignored), hoặc biến môi trường.
5. **Kiểm chứng 2 Tầng:**
   - **Tầng 1:** `dotnet build AOOfflineServer.sln --no-restore` (`0W/0E`), `dotnet run --project tests\AOOfflineServer.SmokeTest\AOOfflineServer.SmokeTest.csproj --no-build` (**`Suite01..Suite24` / `26` file**, `FAIL=0, CatchAllCount=0`), `verify_bundle.py --manifest --check-known`, `build_localization.py --verify`, `scripts\test_hybrid_updater.py`.
   - **Tầng 2 (Live MuMu 12):** Dùng `scripts\ao_e2e.py` trên **DB clone cô lập** (`--checkpoint`), kiểm `SHA-256` trước/sau, `audit`, chụp keyframe PNG & DPI-aware `--capture-ui`/`--capture-gm-ui`.
   - *(5 Cổng Chất Lượng & Kiểm thử thực tế đến bến áp dụng theo `prd-online-game-studio/rules/AGENTS.md` `v2.2.1`.)*
6. **Kiểm toán Tác động Chéo & Tính năng Lân cận:** Trước/sau mọi sửa đổi luồng dùng chung (Quest, Recipe, Inventory, Tutorial, `version.dat`), kiểm (a) Invariants Tân thủ, (b) Auto-migrate save cũ (token `AppliedMigrations`), (c) Voice ADV (`SQ_*`/`CQ_*`) & ổ khóa chương/tầng, (d) Tính năng lân cận ở cả Tầng 1 & Tầng 2.
7. **Protected Files, Git & Clean-Tree Patch Guard:**
   - **Cấm đẩy/merge `main`** trừ khi user yêu cầu rõ. Source commit/push chỉ lên **`origin/Develop`**; public patch phát hành lên `hoanprd/AOOfflineServer-Updates`.
   - **4 file bảo vệ SHA-256 (KHÔNG ghi đè/xóa):** `ao_private.db`, `release_baselines\base_snapshot_v1.0.0.json.gz`, `AO_JP_v3.15.3_Offline.apk`, `AO_EN_v3.15.3_Offline.apk` (cùng PC `Caches` & `EN OBB` chỉ đọc).
   - **Không stage/commit/leak** file cục bộ/tự sinh (`appsettings.Local.json`, `config/compiled/`, `launcher_settings.json`, `*.db`, hay chỉnh sửa cục bộ `config/table/GachaBanner.csv`). Dùng **`scripts/build_patch.py --from-git-head`** khi đóng gói patch để không lọt file dirty.
8. **Minh bạch Nguồn OG & Quirk APK:** Luôn tách rõ `[Xác minh OG]` vs `[Thiếu Data OG / Server-Only]` (trình bày 2–3 phương án CSV để user chốt). Kiểm `exportAOJP.c` & `master/*.json` xác minh quirk APK gốc trước khi vá/hook.
9. **Sổ nợ `P2`:** Mọi `GO_WITH_NOTES` / lỗi nhỏ hoãn bản sau ghi mã **`DEBT-xxx`** vào [docs/p2_debt_register.md](file:///e:/PostGitHub/AOPrivateServer/docs/p2_debt_register.md).

---

## 5. Bản đồ Phân công File — `PRD Online Game Studio v2.2.1`
**Main Agent = PM** (`HANDOFF.md`, `docs/feature_roadmap.md`, `docs/p2_debt_register.md`, `docs/session_report.md`, điều phối & `studio_board` kèm `project_root`). Cấm tạo subagent ngoài 7 vai trò cố định:

| Vai trò (`TypeName`) | Phạm vi sở hữu file trong `AOPrivateServer` |
|---|---|
| `prd-online-gd` *(docs only)* | `re_lookup.py`, 5+3 nguồn OG, lập GDD `<= 220 L` + `AC-xx` tại `docs/gdd/*.md` |
| `prd-online-dev-server` | `src/AOOfflineServer/`, `src/AOOfflineServer.Core/`, `config/table/*.csv`, `config/master_override/*.csv`, `Launcher/{Services,Models,Program.cs}`, `scripts/{build_release,build_patch,sync_master_csv,test_hybrid_updater}.py`, `.gitattributes`, `tests/` |
| `prd-online-dev-client` | `exportAOJP.c`/`dump.cs`/`AO/Assets/Scripts`, `hooks/ao_frida_hook.js`, `scripts/build_patched_apk.py`, `localization/Localization.csv`, `scripts/build_localization.py`, `UI_Field_Title`/`townmap_map_*` labels, `Launcher/{MainForm*.cs,Controls/,Theme/,*Dialog.cs,GmTool/}`, Audio (`--only voice,bgm`) |
| `prd-online-artist` | Static UI art & texture: `Game/UI/*`, `Banner/*`, `Icon/*`, `Launcher/Assets/*`, **`scripts/build_gm_icons.py`**, **`localization/compiled/banners/en/`**, `--only icon,chara_icon,texture,still` *(Art Brief 5 dòng)* |
| `prd-online-tech-artist` | FX/VFX & 3D Tech-Art (`TA-2`): `Effect/Particle`, `fx_aura_*`, shaders/materials, **`--only fx,mirror_clone`**, `MasterCameraFilterInfo` |
| `prd-online-tester` *(read-only)* | Route pre-check, `dotnet build`, `SmokeTest`, `verify_bundle.py`, `build_localization.py --verify`, `test_hybrid_updater.py`, `ao_e2e.py`, Relaunch #2, DPI capture, Gate #4 Clean-Machine |
| `prd-online-qa` *(read-only)* | Mode A (bắt buộc cho `M/L` editor/state-machine) + Mode B (`GDD ↔ Diff ↔ Evidence`, 4-line Adversarial Spot-Check, `DEBT-xxx`) |
