# Atelier Online JP v3.15.3 — Local Offline Server & Launcher (`AOOfflineServer`)

Dự án giữ nguyên APK gốc **`ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk`** (`jp.nhnpa.SJAO`, Unity `2017.4.40f1`, IL2CPP) chạy trên giả lập Android, kết nối về **Local Offline Server (.NET 9 + MessagePack + SQLite WAL)** và **WinForms Launcher** giao diện chuẩn A25 kèm hỗ trợ đa tài khoản, bản địa hóa JP/EN và Hybrid Updater.

## Cấu trúc thư mục
* `AOOfflineServer.sln` — Solution `.NET 9` gồm 4 project:
  * `src/AOOfflineServer.Core/`: Thư viện lõi dùng chung (`AoDiag`, `AoFileCrypto`, `AoPathResolver`, `LocalizationBinaryCodec`, `AccountSaveModels`, `IPlayerRepository`, `PlayerDatabase` SQLite WAL + `user_version=1` + `FOREIGN KEY` + online `BackupToFile`).
  * `src/AOOfflineServer/`: Server ASP.NET Core (.NET 9, DI sạch, 0 static singleton) lắng nghe mặc định tại `http://127.0.0.1:18180` qua ADB Reverse (tránh hộp thoại Windows Firewall; bật `0.0.0.0` cho LAN / điện thoại thật, dùng `10.0.2.2` chỉ ở chế độ Dev Legacy Frida).
    * `Protocol/`: Các model MessagePack 0-based tách theo domain (`CommonModels`, `AcademyModels`, `SocialAndBannerModels`, `FieldAndDungeonModels`, `BattleModels`, `AlchemyAndGachaModels`, `QuestAndPartyModels`, `GrowModels`, `HuntModels`).
    * `Config/`: `GameConfigEnums`, `GameConfigModels`, `GameConfigStore` (`IGameConfigProvider`, `48` bảng CSV + hot-reload), `LocalizationStore` (`ILocalizationProvider`).
    * `Game/`: Kiến trúc DAG Layer 0–4 (`PlayerStateModels`, `IMasterDataRepository`/`MasterDataRepository`, `PlayerStateStore` per-player lock + hooks, `Services/` gồm `16` Domain Services, `PlayerStateService` Facade).
    * `Endpoints/`: `10` file route theo mảng dùng `AoEndpointExtensions`.
  * `src/AOOfflineServer.Launcher/`: WinForms Launcher giao diện A25 (`MainForm` tách 6 partial, `Controls/`, `Theme/`, `Services/` mỏng gọi `AOOfflineServer.Core`).
  * `tests/AOOfflineServer.SmokeTest/`: Bộ test tự động Tầng 1 (`Program.cs`, `SmokeTestContext.cs`, `Suites/Suite01..Suite20`).
* `hooks/ao_frida_hook.js`: Script Frida hỗ trợ **ARM64** và **ARMv7** (URL cấu hình động qua `globalThis.__AO_SERVER_ORIGIN__`).
* `scripts/`: Bộ script Python đóng gói/build/audit dùng chung resolver portable `scripts/_ao_paths.py`.
* `tools/dump_arm64/`: Kết quả `Il2CppDumper` trích xuất từ `lib/arm64-v8a/libil2cpp.so` (`dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`).

## Chạy nhanh môi trường Dev

### Bước 1: Mở bằng Launcher hoặc chạy Server trực tiếp
```powershell
# Mở bằng batch (build & chạy AOOfflineServer.Launcher.exe)
Launch-AOServer.bat

# Hoặc chạy trực tiếp Server
dotnet run --project src\AOOfflineServer
```
Kiểm tra nhanh trên trình duyệt PC: `http://localhost:18180/health`

### Bước 2: Chạy kiểm thử Tầng 1 (Build + SmokeTest)
```powershell
dotnet build AOOfflineServer.sln --no-restore
dotnet run --project tests\AOOfflineServer.SmokeTest\AOOfflineServer.SmokeTest.csproj --no-build
```

### Bước 3: Chạy kiểm thử Tầng 2 (MuMu Player 12 + Frida)
Dùng `scripts\ao_e2e.py` (tự động xử lý ADB, `frida-server`, DB checkpoint và log audit):
```powershell
python scripts\ao_e2e.py run smoke_login
```
