# Atelier Online JP v3.15.3 — Local Private Server & MuMu Hook PoC

Dự án thử nghiệm (PoC) giữ nguyên APK gốc **`ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk`** (`jp.nhnpa.SJAO`, Unity `2017.4.40f1`, IL2CPP) chạy trên **MuMu Player 12**, hook tầng mạng/đăng nhập qua Frida và trỏ về **Local Private Server (.NET 9 + MessagePack + SQLite)**.

## Cấu trúc thư mục
* `AOPrivateServer.sln` & `src/AOPrivateServer/`: Server C# ASP.NET Core (.NET 9) lắng nghe cổng `18180` (`http://10.0.2.2:18180` từ bên trong MuMu).
  * `Protocol/CommonModels.cs`: Các model MessagePack chuẩn khớp 1:1 với `dump_arm64/dump.cs` (`ResponseDataCommon`, `ServerInfoResponse`, `ServerStatusResponse`, `TitleUserCreateResponse`, `Session`, `ServerInfo`, `UserInfo`).
  * `Storage/PlayerDatabase.cs`: Lưu tài khoản & session vào SQLite (`data/ao_private.db`).
  * `Program.cs`: Các endpoint Title/Auth + Catch-All MessagePack logger (tự giải mã mọi request mới sang JSON in ra console) + endpoint `/assets/{**path}` đọc trực tiếp từ `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches`.
* `hooks/ao_frida_hook.js`: Script Frida hỗ trợ tự động cả **ARM64** và **ARMv7**, thực hiện:
  * Redirect `UnityWebRequest.InternalSetUrl` (`gameapi.atelier-online.jp`, `asset.atelier-online.jp`, ...) → `http://10.0.2.2:18180`.
  * Bypass bước đăng nhập NHN HSP / Google Play (`migrate.AuthenticationManager.LoginCallback` & `get_ID`).
* `scripts/run_mumu_poc.ps1`: Script tự động kết nối ADB tới MuMu 12, kiểm tra Root/ABI, cài APK và đẩy sẵn cache `files/Caches`.
* `tools/dump_arm64/`: Kết quả `Il2CppDumper` trích xuất từ `lib/arm64-v8a/libil2cpp.so` (`dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`).

## Hướng dẫn chạy PoC nhanh trên MuMu Player 12

### Bước 1: Bật MuMu Player 12 (có Root)
1. Mở **MuMu Player 12**.
2. Vào **Cài đặt (Settings) → Khác (Other) → Bật quyền Root (Root Permission)** (khởi động lại MuMu nếu được yêu cầu).

### Bước 2: Chạy Local Private Server
```powershell
dotnet run --project E:\PostGitHub\AOPrivateServer\src\AOPrivateServer
```
Kiểm tra nhanh trên trình duyệt PC: `http://localhost:18180/health`

### Bước 3: Cài APK & kiểm tra kết nối MuMu
```powershell
powershell -ExecutionPolicy Bypass -File E:\PostGitHub\AOPrivateServer\scripts\run_mumu_poc.ps1 -PushCaches
```

### Bước 4: Cài Frida client + `frida-server` cho MuMu và chạy Hook
1. Trên PC cài `frida-tools`: `pip install frida-tools`
2. Tải đúng bản `frida-server` (khớp phiên bản `frida --version` và ABI của MuMu — thường `android-x86_64` trên MuMu 12), đẩy vào `/data/local/tmp/frida-server` và chạy quyền `su`.
3. Chạy game kèm hook:
```powershell
frida -U -f jp.nhnpa.SJAO -l E:\PostGitHub\AOPrivateServer\hooks\ao_frida_hook.js
```
Ngay khi game mở lên màn hình Title, bạn sẽ thấy các request `POST /aoserver/nat/api/title/server/Info` xuất hiện trực tiếp trong console của `AOPrivateServer`!
