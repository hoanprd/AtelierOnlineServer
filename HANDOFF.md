# HANDOFF — Atelier Online JP v3.15.3 (`jp.nhnpa.SJAO`) APK Hook + Local Private Server

> **Cập nhật lúc:** 2026-12-13 13:05 (+07:00)  
> **Trạng thái hiện tại:** **HOÀN TẤT TOÀN BỘ GÓI CẤU HÌNH `.csv` + `GameConfigEnums.cs` + AUTO-COMPILE `game_config.json` + ĐƯỜNG DẪN ĐA MÁY PORTABLE (`55/55 PASS`, `0` WARNING) & ĐẨY LÊN NHÁNH `Develop`.**
> - **Tầng 1 (`dotnet build AOPrivateServer.sln --no-restore` `0` Error / `0` Warning, `AOPrivateServer.SmokeTest` `55/55 PASS`, `3.23s`, `CatchAllCount == 0`):**
>   - **Enum & Resolver trong C# (`src/AOPrivateServer/Config/`):**
>     - [GameConfigEnums.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs): Định danh toàn bộ enum (`AoGender`, `AoItemCategory`, `AoInventoryPlace`, `AoSpotKind`, `AoGatherPoolMode`, `AoDropTier`, `AoWealthType`, `AoQuestCategory`, `AoQuestState`, `AoQuestStep`, `AoQuestCondKind`, `AoTraitScope`, `AoGatherToolRuleType`, `AoSpawnOverrideAction`, `AoPresentTrigger`).
>     - [AoPathResolver.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/AoPathResolver.cs): Tự tìm gốc repo, đường dẫn tương đối, biến môi trường (`AO_CONFIG_DIR`, `AO_ASSET_CACHE_DIR`, `AO_CUSTOM_BUNDLES_DIR`, `AO_MASTER_DATA_DIR`, `AO_SPAWN_LIST_DIR`) và nạp đè `appsettings.Local.json` (gitignored); loại bỏ 100% đường dẫn cứng `E:\...` khỏi source code & script vận hành.
>     - [CsvTableReader.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/CsvTableReader.cs), [GameConfigModels.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigModels.cs), [GameConfigStore.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs): Đọc CSV UTF-8 BOM `,` / UTF-16 `\t` (2 header + cột ẩn `//`), validate `GetEnum<TEnum>` (nhận cả tên lẫn số), **tự biên dịch ra [config/compiled/game_config.json](file:///E:/PostGitHub/AOPrivateServer/config/compiled/game_config.json)** (và hỗ trợ boot trực tiếp từ JSON nếu thiếu `config/table/`), hot-reload qua `FileSystemWatcher` (500ms debounce) + `POST /admin/reload-config`.
>   - **Bộ 21 bảng `config/table/*.csv` + 4 bảng `config/master_override/*.csv` + [config/README.md](file:///E:/PostGitHub/AOPrivateServer/config/README.md)** và [scripts/sync_master_csv.py](file:///E:/PostGitHub/AOPrivateServer/scripts/sync_master_csv.py) đồng bộ MasterData xuống `CustomBundles/` + `custom_manifest.json`.
>   - **WinForms Launcher ([MainForm.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/MainForm.cs)):** Thêm `📂 Thư mục CSV`, `🔄 Reload CSV`, `📦 Sync Master -> Client` + tự dò `adb.exe` / `MuMuManager.exe` đa ổ đĩa ([LauncherSettings.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Models/LauncherSettings.cs)).
>   - **Cấu hình đa máy:** [appsettings.json](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/appsettings.json) chỉ dùng đường dẫn tương đối; [appsettings.Local.example.json](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/appsettings.Local.example.json) là mẫu cho máy mới (copy thành `appsettings.Local.json`).
> - **Môi trường an toàn:** Không còn background task/daemon nào sót; kho `Caches` nguyên vẹn (**0 chỉnh sửa**); save active [ao_private.db](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/bin/Debug/net9.0/data/ao_private.db) nguyên vẹn (`AO196088`, `ガネット`, `GEN=2`).
> - **Tài liệu phiên này:** [docs/session_report.md](file:///E:/PostGitHub/AOPrivateServer/docs/session_report.md) | [docs/next_session_plan.md](file:///E:/PostGitHub/AOPrivateServer/docs/next_session_plan.md) | [config/README.md](file:///E:/PostGitHub/AOPrivateServer/config/README.md) | [AGENTS.md](file:///E:/PostGitHub/AOPrivateServer/AGENTS.md)

---

## 1. Hệ thống Tự động hóa & Kiến trúc

### A. Kiến trúc Server Modular `.NET 9` (`241/241` route + Config Engine + Hot-Reload)
- **`src/AOPrivateServer/Config/`:** `GameConfigEnums`, `AoPathResolver`, `CsvTableReader`, `GameConfigModels`, `GameConfigStore`.
- **`src/AOPrivateServer/AoServerApp.cs` + `Program.cs`:** Tự nạp `appsettings.json` + `appsettings.Local.json`, boot in-process hỗ trợ Tầng 1.
- **`src/AOPrivateServer/Endpoints/` (`6` file):** `AoEndpointContext`, `AuthAndHomeEndpoints` (gồm `/health` & `POST /admin/reload-config`), `FieldAndDungeonEndpoints`, `BattleEndpoints`, `AlchemyAndShopEndpoints`, `QuestAndPartyEndpoints`.
- **`src/AOPrivateServer/Game/`:** `StarterStateBuilder` + `PlayerStateService.{Core, Field, Battle, AlchemyAndShop, Quest, Equipment}`.

### B. Hệ thống Kiểm thử Tự động 2 Tầng
1. **Tầng 1 — `.NET 9` SmokeTest (`~3.2s`):**
   - `dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build` (**`55/55 PASS`**, `CatchAllCount == 0`).
   - 4 DB checkpoint chuẩn hóa tại [tests/checkpoints/](file:///E:/PostGitHub/AOPrivateServer/tests/checkpoints/).
2. **Tầng 2 — MuMu E2E ([scripts/ao_e2e.py](file:///E:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py)):**
   - Tự dò đường dẫn `adb.exe` đa ổ đĩa; hỗ trợ `checkpoints`, `start`, `wait-api`, `battle-auto`, `cap`/`tap`/`swipe`, `audit`, `stop --restore-db`, `run`.
