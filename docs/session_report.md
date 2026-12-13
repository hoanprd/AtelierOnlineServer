# Báo Cáo Phiên Làm Việc — Hệ Thống Config `.csv` + Enum `.cs` + Auto-Compile JSON + Portable Đa Máy

> **Cập nhật lúc:** 2026-12-13 13:05 (+07:00)  
> **Trạng thái:** **HOÀN TẤT 100% GÓI CHUYỂN ĐỔI CONFIG `.csv` + `GameConfigEnums.cs` + `game_config.json` + LOẠI BỎ ĐƯỜNG DẪN CỨNG & PUSH NHÁNH `Develop`.**

---

## 1. Những Gì Đã Thực Hiện & Nâng Cấp

### A. Định Danh Enum Trong Source Code ([GameConfigEnums.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigEnums.cs))
- Tạo 15 Enum định danh chuẩn trong `AOPrivateServer.Config`: `AoGender`, `AoItemCategory`, `AoInventoryPlace`, `AoSpotKind`, `AoGatherPoolMode`, `AoDropTier`, `AoWealthType`, `AoQuestCategory`, `AoQuestState`, `AoQuestStep`, `AoQuestCondKind`, `AoTraitScope`, `AoGatherToolRuleType`, `AoSpawnOverrideAction`, `AoPresentTrigger`.
- [CsvTableReader.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/CsvTableReader.cs) hỗ trợ `GetEnum<TEnum>` nhận cả **tên Enum** lẫn **mã số**, kiểm tra lỗi tức thì nếu nhập sai giá trị. Toàn bộ model & logic trong `StarterStateBuilder` và `PlayerStateService.*` đã dùng trực tiếp các Enum này; `EnumReference.csv` giữ làm tài liệu tham chiếu khi mở Excel.

### B. Kết Hợp `.csv` -> Tự Động Biên Dịch `game_config.json` ([GameConfigStore.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/GameConfigStore.cs))
- Người dùng/admin chỉnh sửa trên `config/table/*.csv` (UTF-8 with BOM + `,`, 2 dòng header + cột `//`) và `config/master_override/*.csv`.
- Mỗi lần khởi động / auto-reload (`FileSystemWatcher` 500ms) / `POST /admin/reload-config`, server parse & validate CSV qua Enum C# rồi tự động xuất ra [config/compiled/game_config.json](file:///E:/PostGitHub/AOPrivateServer/config/compiled/game_config.json) (gitignored). Nếu deploy thiếu thư mục CSV, server tự fallback nạp từ file JSON đã biên dịch.

### C. Loại Bỏ Đường Dẫn Cứng `E:\...` (Portable Đa Máy)
- Tạo [AoPathResolver.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Config/AoPathResolver.cs) tự tìm gốc repo, giải quyết đường dẫn tương đối & biến môi trường.
- Chuyển [appsettings.json](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/appsettings.json) về 100% đường dẫn tương đối (`config`, `CustomBundles`, `data/Caches`, `data/master`, `data/SpawnList`), thêm mẫu [appsettings.Local.example.json](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/appsettings.Local.example.json) và file cục bộ `appsettings.Local.json` (gitignored).
- Dọn sạch đường dẫn cứng trong [AoServerApp.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/AoServerApp.cs), [LauncherSettings.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/Models/LauncherSettings.cs) (tự dò MuMu `adb.exe` / `MuMuManager.exe` trên `C:`..`F:`), [SmokeTest/Program.cs](file:///E:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs), [sync_master_csv.py](file:///E:/PostGitHub/AOPrivateServer/scripts/sync_master_csv.py), [run_frida_poc.py](file:///E:/PostGitHub/AOPrivateServer/scripts/run_frida_poc.py), [ao_e2e.py](file:///E:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py), [.agents/hooks/ao_hook.py](file:///E:/PostGitHub/AOPrivateServer/.agents/hooks/ao_hook.py) và [build_tutorial_bundles.py](file:///E:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py).

### D. Đồng Bộ Client & WinForms Launcher
- [sync_master_csv.py](file:///E:/PostGitHub/AOPrivateServer/scripts/sync_master_csv.py) đóng gói các dòng active trong `config/master_override/*.csv` vào `CustomBundles/` (`Master/Enemy/enemy`, `Master/Item/item`, `Master/Field/Area/areadetail`, `Game/Field/MapArea/Data/spawnlist_*`) + cập nhật `custom_manifest.json` + gọi `/admin/reload-config` (`AoAssetStore.ReloadManifest()`).
- [MainForm.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer.Launcher/MainForm.cs) thêm 3 nút **`📂 Thư mục CSV`**, **`🔄 Reload CSV`**, **`📦 Sync Master -> Client`**.

---

## 2. Kết Quả Kiểm Chứng Sau Lần Sửa Cuối
- `dotnet build AOPrivateServer.sln --no-restore`: **`0 Warning(s), 0 Error(s)`**.
- `dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build`: **`PASS=55, FAIL=0 (3.23s)`**, `CatchAllCount=0`:
  - `49/49` OG parity assertions + `3A..3F` (Enum/CSV loading, auto-compile JSON, JSON-only fallback `3E`, `FileSystemWatcher` auto-reload `3B`, rollback CSV/Enum sai `3C`/`3F`, `MasterOverride_Enemy` trong `BattleStart` `3D`).
- Kiểm tra rà soát `Select-String` toàn bộ code & script portable: **0 đường dẫn cứng `E:\...`**.
- `sync_master_csv.py --dry-run` & kiểm thử cô lập repacking 4 bundle UnityFS: **PASS**.
