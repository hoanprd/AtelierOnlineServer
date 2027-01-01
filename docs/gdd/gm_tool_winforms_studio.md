# GDD — Atelier GM Console (`GmToolForm` WinForms + Loopback `/admin/gm/*` Studio)

- **Status:** `Approved` *(User đã chốt toàn bộ 4 quyết định kiến trúc: **`D1 = A1`**, **`D2 = I1`**, **`D3 = P1`**, **`D4 = L1`** + Ràng buộc UI Nguyên bản + QA Pre-Dev Alignments `v1.1`)*
- **Version:** `v1.1`
- **Scale:** `L`
- **Owner:** `prd-online-gd`
- **Target Scope:** Integrated GM Console trong `AOOfflineServer.Launcher` + `/admin/gm/*` Loopback Admin API trong `AOOfflineServer` + `gm_mail_log` trong `AOOfflineServer.Core` + `config/gm/gm_icons.zip`
- **Date:** `2027-01-01`
- **Related Docs:** [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md), [docs/feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md), [.agents/skills/ao-server-implement/references/protocol_pitfalls.md](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md)

---

## 1. Problem / Feature Summary & Scope

### 1.1 Mục tiêu & 4 Quyết định Đã Khóa
Xây dựng **Atelier GM Console** — công cụ quản trị nội bộ chạy trực tiếp cùng `AOOfflineServer.Launcher` cho phép người vận hành server theo dõi trạng thái server/người chơi theo thời gian thực, kiểm tra toàn bộ dữ liệu tài khoản an toàn, gửi/thu hồi thư quà Present Box chuẩn giao thức OG JP `v3.15.3`, tra cứu Bách khoa MasterData song ngữ EN+JP có icon thật, và biên tập trực tiếp Sự kiện / Shop / Gacha kèm sao lưu tự động & hoàn tác (rollback) hot-reload không cần tắt server.

| Mã | Quyết định Đã Khóa | Spec Cốt lõi |
|---|---|---|
| **D1 = `A1`** | **Tích hợp modeless `GmToolForm` trong `AOOfflineServer.Launcher`** | Mở qua liên kết góc trên bên phải **`GM Tool`** trên `AtelierHeroCanvas` (`HeroHotspot.GmToolLink`) hoặc CLI `--gm-tool` / `--capture-gm-ui <dir>` `--gm-port <port>`. Không tăng ~50 MB runtime trùng lặp; dùng chung `AtelierPalette`/`ThemeAssets`, cổng server đang chạy & trạng thái Launcher. |
| **D2 = `I1`** | **Gói icon nén `config/gm/gm_icons.zip` (~4–5 MB)** | Ảnh PNG `64×64` tối ưu cho `~1,736` thực thể: `1,568` Items (gồm override **`20050001 → 20050018`** chuẩn `build_tutorial_bundles.py:3436`), `127` Wealth, `41` Playable Charas (`EXC > 0`). Sinh bằng script portable `scripts/build_gm_icons.py` tại nguồn repo `config/gm/gm_icons.zip` (track trong Git, <10 MB); `scripts/build_release.py` & `scripts/build_patch.py` map/đóng gói sang **`server/gm/gm_icons.zip`** để Launcher `v1.0.0..v1.0.3` chấp nhận ngay dưới tiền tố `server/` đã whitelist. Cả `GmIconPackService` và `GmIconCache` ưu tiên đọc **`server/gm/gm_icons.zip`** trước rồi fallback **`config/gm/gm_icons.zip`** (Dev Repo Mode), phục vụ qua `GET /admin/gm/icons/{kind}/{id}.png` VÀ đọc trực tiếp nội bộ bởi WinForms qua LRU cache (`GmIconCache`). |
| **D3 = `P1`** | **Read-Only Account Inspector + Cấp vật phẩm/tiền tệ 100% qua Present Box Mail** | Tab `Accounts` chỉ đọc an toàn (Tổng quan, Nhân vật & Trang bị, Túi đồ/Kho/Đang mặc/Trang phục, Hộp thư + Thu hồi thư chưa nhận) + quản trị cơ bản (`Set Active` / `Rename` / `Export` / `Reset` qua `/admin/accounts/*`). Mọi lệnh cấp vật phẩm hoặc tiền tệ **bắt buộc** đi qua luồng `POST /admin/gm/mail/send` (Present Box) — **không** bơm trực tiếp vào túi/JSON. |
| **D4 = `L1`** | **Giao diện WinForms Tiếng Anh + Danh mục dữ liệu Song ngữ `EN + JP`** | Toàn bộ nhãn/menu/nút trên WinForms dùng tiếng Anh đồng bộ với `AOOfflineServer.Launcher`; mọi tên Item, Wealth, Character, Trait, Event hiển thị **song ngữ `EN + JP`**. |
| **UI Originality** | **Bố cục Atelier Nguyên bản (Cấm sao chép giao diện sidebar dọc của Atelier Resleriana)** | **Top Horizontal Atelier Command Ribbon** (6 tab ngang: `Server`, `Accounts`, `Mail & Gifts`, `Encyclopedia`, `Events`, `Shop & Gacha`) + **Split Master-Detail Workbench** + **Footer JST Status Strip**, theo đúng hệ màu `AtelierPalette` (`DeepIndigo #131724`, `CardIndigo #1B2133`, `GoldBorder #D8A85A`, `Parchment #F6F0E4`, tiêu đề Georgia Serif, gradient `WrapMode.TileFlipXY`, co giãn DPI `S(px)`). |

### 1.2 Kiến trúc Tổng thể
```mermaid
flowchart LR
    subgraph Launcher["AOOfflineServer.Launcher (WinForms .NET 9)"]
        HC["AtelierHeroCanvas<br/>Top-Right 'GM Tool' Link"] --> GMF["GmToolForm (Modeless)<br/>Top Ribbon (6 Tabs) + Workbench + JST Footer"]
        GMF --> GMC["GmApiClient (127.0.0.1:port)"]
        GMF --> ICache["GmIconCache (LRU 256)<br/>Local ZIP + HTTP Fallback"]
        CLI["CLI: --gm-tool / --capture-gm-ui / --gm-port"] --> GMF
    end

    subgraph Server["AOOfflineServer (.NET 9)"]
        LF["Loopback-Only Filter<br/>(403 if !IPAddress.IsLoopback)"] --> GME["AdminGmEndpoints<br/>/admin/gm/* (22 routes)"]
        GME --> PRES["GmPresenceService<br/>(Ring 200 + Online/Idle/Offline)"]
        GME --> BKP["CsvBackupService<br/>(Atomic Write + 20-Backup + Rollback)"]
        GME --> PS["PlayerStateService<br/>(Mail/Event/Shop/Gacha/Account)"]
        GME --> MDR["MasterDataRepository + LocStore"]
        GME --> IZip["server/gm/gm_icons.zip<br/>(fallback config/gm/gm_icons.zip)"]
        BKP --> CSV["config/table/*.csv"]
        BKP --> BKDIR["config/backups/<br/>(Watcher-Ignored + Patch-Blacklisted)"]
        CSV --> GCS["GameConfigStore.Reload()"]
        PS --> DB["SQLite WAL (ao_offline.db)<br/>players + gm_mail_log (user_version=1)"]
    end

    GMC -- "HTTP JSON (Loopback Only)" --> LF
    ICache -. "Read Local First" .-> IZip
```

### 1.3 Phạm vi Nhánh Lân cận & Ngoài Phạm vi (Out-of-Scope)
- **Nhánh lân cận chịu tác động bắt buộc kiểm chứng đồng bộ:**
  - `GameConfigStore.SetupWatcher()` (`GameConfigStore.cs:81–95`): phải bỏ qua thư mục `config/backups/` và `*.gm.tmp` để lưu backup CSV không kích hoạt reload thừa.
  - `scripts/build_release.py`, `scripts/build_patch.py` & `src/AOOfflineServer.Launcher/Services/PatchService.cs`: map/đóng gói `config/gm/gm_icons.zip` → **`server/gm/gm_icons.zip`** trong Release & Patch `.zip` (tương thích ngược tuyệt đối với Launcher `v1.0.0..v1.0.3` vì `server/` đã nằm trong whitelist); đồng thời thêm `"config/backups/"` vào `HardBlacklistPrefixes` (cả `build_patch.py` lẫn `PatchService.cs`), thêm `"config/gm/"` vào `PatchService.cs` `AllowedPrefixes` (future-proofing), và thêm `config/backups/` vào `.gitignore`.
  - `AdminAccountEndpoints.cs` (`/admin/accounts/*`): áp dụng cùng loopback-only guard (`403 Forbidden` khi non-loopback) để chế độ LAN (`0.0.0.0`) không bị lộ route quản trị tài khoản.
  - `PlayerDatabase.cs`: thêm bảng `gm_mail_log` bằng `CREATE TABLE IF NOT EXISTS` và **giữ nguyên `CurrentSchemaVersion = 1`** để không phá tương thích save/snapshot cũ.
  - `PlayerStateStore.NormalizePresentsLocked`: gia cố lọc `TRT > 0` không hợp lệ về `0` (phòng NRE client).
  - Các route `/admin/accounts/*` và `/admin/events/*` hiện có giữ nguyên đường dẫn & payload tương thích ngược cho `SmokeTest` & Launcher.
- **Ngoài phạm vi (Out-of-Scope):**
  - Không thêm tính năng chỉnh sửa trực tiếp stat nhân vật, túi đồ, quest, hay cấp Character qua Present Box `CHR` (xem **§4.1**).
  - Không mở truy cập `/admin/gm/*` hay `/admin/accounts/*` ra mạng LAN (cấm tuyệt đối non-loopback).
  - Không sửa APK / `ao_frida_hook.js` / `CustomBundles` / `version.dat`.

### 1.4 Phân quyền Sở hữu File Tách biệt (Disjoint File Ownership cho Song song Dev Server ↔ Dev Client)
| Vai trò | Phạm vi file sở hữu độc quyền (Cấm ghi chéo) |
|---|---|
| **`prd-online-dev-server`** | `src/AOOfflineServer/` (`AoServerApp.cs`, `Config/`, `Endpoints/AdminGmEndpoints.cs`, `Endpoints/AdminAccountEndpoints.cs`, `Game/`), `src/AOOfflineServer.Core/` (`Storage/PlayerDatabase.cs`, `Storage/IPlayerRepository.cs`), `src/AOOfflineServer.Launcher/Services/PatchService.cs`, `scripts/build_gm_icons.py`, `config/gm/gm_icons.zip`, `scripts/build_release.py`, `scripts/build_patch.py`, `.gitignore`, `tests/AOOfflineServer.SmokeTest/Suites/Suite22_GmToolStudioAudit.cs` (+ đăng ký trong `tests/AOOfflineServer.SmokeTest/Program.cs`). |
| **`prd-online-dev-client`** | `src/AOOfflineServer.Launcher/Program.cs`, `src/AOOfflineServer.Launcher/MainForm*.cs`, `src/AOOfflineServer.Launcher/Controls/AtelierHeroCanvas.cs`, và thư mục mới `src/AOOfflineServer.Launcher/GmTool/` (`GmApiClient.cs`, `GmIconCache.cs`, `GmModels.cs`, `GmToolForm.cs`, `Controls/`, `Views/`). |

---

## 2. Verified Client-Server Flow, Exact Routes & JSON / SQLite Contracts

### 2.1 Bảo mật Bắt buộc — Loopback-Only Guard (`403 Forbidden`)
Toàn bộ **`22` route** dưới tiền tố `/admin/gm/*` (đăng ký trong `src/AOOfflineServer/Endpoints/AdminGmEndpoints.cs` và gọi từ `AoServerApp.cs` trước `MapCatchAllEndpoint`) **CÙNG toàn bộ `/admin/accounts/*`** trong `AdminAccountEndpoints.cs` **bắt buộc** đi qua chung một `IEndpointFilter` / helper:
```csharp
internal static bool IsLoopbackRequest(HttpContext httpCtx)
{
    var remoteIp = httpCtx.Connection.RemoteIpAddress;
    // Allow null only in ASP.NET TestServer / in-memory unit harnesses; reject any real non-loopback IP
    return remoteIp is null || System.Net.IPAddress.IsLoopback(remoteIp);
}
```
- Khi `!IsLoopbackRequest(httpCtx)`: trả ngay **`HTTP 403 Forbidden`** với `{ "ok": false, "error": "Admin/GM endpoints are restricted to loopback (127.0.0.1 / ::1) only." }` — **kể cả khi server đang chạy ở chế độ LAN Bind (`0.0.0.0`)!**
- Không áp dụng cho game client routes (`/aoserver/nat/api/*`, `/banners/*`, `/assets/*`).

### 2.2 Đặc tả Đầy đủ `22` Route `/admin/gm/*` (Contract Chung cho Dev Server ↔ Dev Client)
Quy ước chung mọi JSON response: `camelCase` (`System.Text.Json` mặc định của ASP.NET Core `Results.Json`), luôn có `"ok": true|false`, và khi lỗi trả HTTP `400`/`403`/`404`/`500` kèm `{ "ok": false, "error": "<message>" }`.

#### Nhóm 1 — Server Overview, Presence & Request Feed (`GmPresenceService`)
1. **`GET /admin/gm/overview`**
   - **Response (`200`):**
     ```json
     {
       "ok": true,
       "serverTimeJst": "2027-01-01 12:34:56",
       "uptimeSeconds": 3600,
       "listenUrl": "http://127.0.0.1:18180",
       "language": "en",
       "clientVersion": 31503,
       "dbPath": "data/ao_offline.db",
       "schemaVersion": 1,
       "journalMode": "wal",
       "configMode": "CSV",
       "loadedTables": 49,
       "configReloadCount": 1,
       "configLastError": null,
       "catchAllCount": 0,
       "assetCacheFiles": 3946,
       "customBundles": 537,
       "enObbBundles": 12468,
       "accountsTotal": 3,
       "accountsOnline": 1,
       "accountsIdle": 0,
       "activeAccountId": 1,
       "activeEventsCount": 1,
       "activeAdventEventId": 0,
       "gmIconsPackReady": true,
       "gmIconsCount": 1736
     }
     ```
2. **`GET /admin/gm/requests?limit=100`** (`limit` clamp `1..200`, mặc định `100`)
   - **Response (`200`):**
     ```json
     {
       "ok": true,
       "items": [
         {
           "seq": 42,
           "timestampJst": "2027-01-01 12:34:55",
           "method": "POST",
           "path": "/aoserver/nat/api/home/Enter",
           "playerId": 1,
           "playerName": "Sephia",
           "statusCode": 200,
           "elapsedMs": 12,
           "isCatchAll": false
         }
       ]
     }
     ```
   - **Quy tắc `GmPresenceService` (Presence Purity):**
     - Bộ đệm vòng (**Ring Buffer `200` mục**, thread-safe qua `lock`) chỉ ghi nhận lưu lượng game API (`/aoserver/nat/api/*`, `/banners/*`, bỏ qua `/admin/*` để không tự làm nhiễu feed!).
     - Theo dõi `LastSeenUtc` + `LastEndpoint` + `RequestCount` theo `playerId` **CHỈ** khi có game request thực sự tới `/aoserver/nat/api/*`. Mọi thao tác quản trị (như `GET /admin/gm/accounts`, `GET /admin/gm/accounts/{id}`, `POST /admin/gm/mail/send`, v.v.) **TUYỆT ĐỐI KHÔNG** chạm `LastSeenUtc` hay làm tài khoản nhảy sang `"Online"`.
     - Ngưỡng trạng thái (tính theo `elapsed = UtcNow - LastSeenUtc`):
       - **`"Online"`**: `elapsed <= 3 phút` (`<= 180s`)
       - **`"Idle"`**: `3 phút < elapsed <= 15 phút` (`181s..900s`)
       - **`"Offline"`**: chưa từng thấy hoặc `elapsed > 15 phút` (`> 900s`)

#### Nhóm 2 — MasterData Catalog & Icons (`Encyclopedia` + `AtelierItemPickerDialog`)
3. **`GET /admin/gm/catalog?kind=all|item|wealth|chara|trait&q=&categ=&limit=500&offset=0`**
   - Hỗ trợ đồng thời route alias **`GET /admin/gm/catalog/{kind}`** (gọi chung handler).
   - Tìm kiếm `q` không phân biệt hoa thường trên: `df` (chính xác/tiền tố), `nameEn`, `nameJp`, `kana`.
   - **Response (`200`):**
     ```json
     {
       "ok": true,
       "kind": "item",
       "total": 1568,
       "items": [
         {
           "kind": "item",
           "df": 10490001,
           "categ": 12,
           "categName": "Heal",
           "nameEn": "Healing Salve",
           "nameJp": "ヒーリングサルブ",
           "descEn": "...",
           "descJp": "...",
           "iconUrl": "/admin/gm/icons/item/10490001.png",
           "extra": { "craftable": true, "maxQty": 100, "rarity": 1, "equipValid": false, "excWealthDf": 0 }
         }
       ]
     }
     ```
   - Chú thích nguồn `kind`:
     - `item`: `1,568` mục từ `MasterDataRepository.GetItemMasterLookup()` + `LocalizationStore` (`MST_item_{df}_NAME` / `_DESC`).
     - `wealth`: `127` mục từ `GetWealthMasterLookup()` + `MST_wealth_{df}_NAME` / `_DESC`.
     - `chara`: `41` Playable Charas (`ExcWealthDf > 0` trong `GetCharaMasterLookup()`, loại NPC `9000+`) + `MST_chara_{df}_NAME`.
     - `trait`: toàn bộ Trait hợp lệ từ `GetSkillMasterLookup()` / `GetTraitMetaLookup()` (`375` trait trang bị + trait nguyên liệu có `NAME`) + `MST_skill_{df}_name` / `_detail`, kèm `extra.equipValid` và `extra.skillLv`.
4. **`GET /admin/gm/icons/{kind}/{id:int}.png`** (`kind` ∈ `{ "item", "wealth", "chara" }`)
   - Đọc byte trực tiếp qua `GmIconPackService` (ưu tiên **`server/gm/gm_icons.zip`** trong bản Release/Patch, fallback **`config/gm/gm_icons.zip`** trong Dev Repo; cache entry stream / `MemoryCache` thread-safe):
     - `item` → `items/{id}.png`
     - `wealth` → `wealth/{id}.png`
     - `chara` → `charas/{id}.png`
   - Trả `image/png` kèm header `Cache-Control: public, max-age=86400`; nếu không tồn tại trả `404 Not Found`.

#### Nhóm 3 — Safe Read-Only Account Inspector
5. **`GET /admin/gm/accounts`**
   - Kết hợp `PlayerDatabase.ListAccounts()` + `GmPresenceService` + tóm tắt nhanh trạng thái save (`cole`, `ether`, `alchemyLv`, `charaCount`, `presentCount`, `clearedQuestsCount`, `mainChapter`).
   - **Response (`200`):**
     ```json
     {
       "ok": true,
       "activeAccountId": 1,
       "accounts": [
         {
           "id": 1,
           "code": "AO123456",
           "label": "Main",
           "name": "Sephia",
           "gender": 2,
           "isActive": true,
           "presence": "Online",
           "lastSeenJst": "2027-01-01 12:34:55",
           "lastEndpoint": "/aoserver/nat/api/home/Enter",
           "cole": 12500,
           "ether": 8400,
           "alchemyLv": 18,
           "charaCount": 9,
           "presentCount": 2,
           "clearedQuests": 44,
           "updatedAt": "2027-01-01 12:34:55"
         }
       ]
     }
     ```
6. **`GET /admin/gm/accounts/{id:long}`**
   - Đọc trạng thái dưới per-player lock (`GetOrLoadLocked`) nhưng **KHÔNG** sửa đổi bất kỳ dữ liệu gameplay nào (chỉ đọc) và **KHÔNG** cập nhật `LastSeenUtc` / trạng thái `"Online"` trong `GmPresenceService` (*Presence Purity*).
   - **Response (`200`):**
     ```json
     {
       "ok": true,
       "account": { "id": 1, "code": "AO123456", "label": "Main", "name": "Sephia", "gender": 2, "isActive": true, "presence": "Online", "lastSeenJst": "...", "createdAt": "...", "updatedAt": "..." },
       "summary": { "alchemyLv": 18, "alchemyExp": 4200, "rckCount": 38, "rckMax": 100, "conCount": 140, "conMax": 500, "clearedQuests": 44, "activeQuests": 7, "unlockedRecipes": 96, "battleWins": 62, "totalKills": 154 },
       "wealth": [ { "df": 1, "nameEn": "Cole", "nameJp": "コール", "free": 12000, "paid": 500, "total": 12500 } ],
       "partyFormation": [ { "no": 1, "df": 1, "nameEn": "Hero", "nameJp": "主人公" } ],
       "characters": [
         {
           "df": 1, "nameEn": "Sephia", "nameJp": "主人公", "lv": 35, "lvCap": 40, "grd": 4, "exp": 24500,
           "roleType": 1, "roleLabel": "BattleParty", "huntFid": 0,
           "equipped": { "wr": 20010002, "wl": 0, "hd": 30010003, "bd": 30020002, "ac": [40030089] }
         }
       ],
       "inventory": {
         "rck": [ { "id": 105, "df": 10490001, "categ": 12, "nameEn": "Healing Salve", "nameJp": "ヒーリングサルブ", "qty": 60, "qua": 5, "lv": 1, "trt": 0, "traitEn": "", "traitJp": "", "ec": 0 } ],
         "con": [ ],
         "equ": [ ],
         "cos": [ ]
       },
       "presents": [
         { "id": 9001, "ttl": "GM Gift", "msg": "Enjoy!", "icon": 0, "snd": "2027-01-01 12:00:00", "epr": "2027-01-31 12:00:00", "kind": "item", "df": 10490001, "nameEn": "Healing Salve", "nameJp": "ヒーリングサルブ", "cnt": 5, "qty": 80, "trt": 100104, "traitEn": "Quality Up Lv.4", "traitJp": "品質上昇　Lv4" }
       ]
     }
     ```
   - *(Các thao tác quản trị cơ bản `Set Active` / `Rename` / `Reset` / `Export` trên Tab `Accounts` gọi trực tiếp các route đã có trong `AdminAccountEndpoints.cs` — có thể bổ sung xác nhận 2 lớp trên WinForms đối với `Reset`.)*

#### Nhóm 4 — Present Box Mail & Withdraw (`D3 = P1`, Pitfalls #24/#33 + `TRT` Guard)
7. **`POST /admin/gm/mail/send`**
   - **Request JSON:**
     ```json
     {
       "targetMode": "single",
       "playerIds": [1],
       "title": "Maintenance Compensation",
       "message": "Thank you for playing Atelier Online!",
       "expireDays": 30,
       "attachments": [
         { "kind": "wealth", "df": 1, "cnt": 3000 },
         { "kind": "item", "df": 10490001, "cnt": 3, "qty": 80, "trt": 100104 }
       ]
     }
     ```
   - **Quy tắc Validation Bắt buộc (Server-Side, từ chối bằng `400 Bad Request` nếu vi phạm):**
     - `targetMode`: `"single"` (`playerIds` phải có `>= 1` ID tồn tại) hoặc `"all"` (tất cả tài khoản trong `players`).
     - `title`: non-empty sau `.Trim()`, độ dài **`1..60`** ký tự *(cảnh báo mềm UI `> 36` ký tự nếu có `trt > 0` hoặc `> 44` ký tự do `Item_Name_Lab` dùng `Overflow.ResizeFreely`, xem §4.1)*.
     - `message`: độ dài **`0..160`** ký tự *(cảnh báo mềm UI `> 100` ký tự)*.
     - `expireDays`: clamp/validate **`1..3650`** (mặc định `30`); tạo `SND = nowJst`, `EPR = nowJst.AddDays(expireDays)` chuẩn `"yyyy-MM-dd HH:mm:ss"`.
     - `attachments`: **`1..20`** phần tử; **CHỈ chấp nhận `kind` ∈ `{ "item", "wealth" }`** (`"chara"` bị từ chối rõ ràng với `400` vì `QuestService.ReceivePresents` chưa xử lý `CHR` — xem §4.1).
     - Với `kind == "item"`:
       - `df` **bắt buộc** tồn tại trong `_master.GetItemMasterLookup().ByDf`.
       - `cnt` ∈ **`1..99`** (tránh tràn kho/túi `RCK`), `qty` ∈ **`1..120`** (mặc định `50`).
       - `trt == 0` HOẶC `trt` **bắt buộc** tồn tại trong `_master.GetSkillMasterLookup().ByDf` (**CHỐNG NRE CRASH trong `PresentListItem__Init:3382595`!**).
       - Tạo **1 `PresentInfoData` riêng (1:1 split, Pitfall #24)** với: `ICON = 0` (**Pitfall #33**), `ITEM = [new PresentItemInfoData { DF = df, CNT = cnt, QTY = qty, TRT = trt }]`, `WTH = null`, `CHR = null`.
     - Với `kind == "wealth"`:
       - `df` **bắt buộc** tồn tại trong `_master.GetWealthMasterLookup()`.
       - `cnt` ∈ **`1..999_999_999`**.
       - Tạo **1 `PresentInfoData` riêng (1:1 split)** với: `ICON = knownWealthDfs.Contains(df) ? df : 0` (**Pitfall #33**), `ITEM = null`, `WTH = [new PresentWealthInfoData { DF = df, CNT = cnt }]`, `CHR = null`.
     - ID thư sinh an toàn theo đúng mẫu sẵn có trong codebase (không thêm field mới không cần thiết vào `PlayerGameState`):
       ```csharp
       var nextId = Math.Max(++s.NextItemId, (s.Presents.Count > 0 ? s.Presents.Max(p => p.ID) : 0) + 1);
       s.NextItemId = nextId;
       ```
     - Lưu state từng player trong lock (`_store.SaveLocked(acc.Id, s)`) + ghi 1 bản ghi lịch sử vào bảng SQLite **`gm_mail_log`** với `batch_id` chung (UUID/timestamp) và danh sách `present_ids_json`!
   - **Response (`200`):**
     ```json
     {
       "ok": true,
       "batchId": "gm_20270101123456_a1b2c3",
       "recipientsCount": 1,
       "presentsCreated": 2,
       "results": [ { "playerId": 1, "presentIds": [9002, 9003] } ]
     }
     ```
8. **`GET /admin/gm/mail/history?playerId=0&limit=100`**
   - Đọc từ bảng `gm_mail_log` (mới nhất trước), đối chiếu trạng thái pending/claimed của từng `presentId` còn nằm trong `s.Presents` để hiển thị trạng thái thực tế (`Pending` / `PartiallyClaimed` / `Claimed` / `Withdrawn`).
   - **Response (`200`):** `{ "ok": true, "entries": [ { "logId": 1, "batchId": "...", "sentAtJst": "...", "playerId": 1, "playerName": "Sephia", "title": "...", "message": "...", "expireAtJst": "...", "attachments": [...], "presentIds": [9002, 9003], "pendingCount": 2, "status": "Pending", "withdrawnAtJst": null } ] }`
9. **`POST /admin/gm/mail/withdraw`**
   - **Request JSON:** `{ "playerId": 1, "presentId": 9002 }` **HOẶC** `{ "batchId": "gm_20270101123456_a1b2c3" }` (hỗ trợ thu hồi 1 thư cụ thể từ Account Inspector hoặc thu hồi cả batch từ Mail History).
   - Chỉ xóa các thư **chưa nhận** còn nằm trong `s.Presents` (không đụng đồ đã nhận); cập nhật `withdrawn_at` trong `gm_mail_log` nếu khớp.
   - **Response (`200`):** `{ "ok": true, "removedCount": 1, "alreadyClaimedCount": 0 }`

#### Nhóm 5 — Events & Advent Seasons (`EventSchedule.csv`, `AdventSeason.csv`)
10. **`GET /admin/gm/events`**
    - Trả toàn bộ `89` sự kiện (`EventSchedule.csv`) kèm tên EN+JP, `csvEnabled`, `runtimeOverride`, `effectiveEnabled`, `inWindow`, `activeNow`, `startJst`, `endJst`, `priority`, `showHomeBanner`, `showGateMapBanner`, `bannerFile`, `bannerPreviewUrl` (dạng queryless `/banners/en_<file>` hoặc `/banners/jp_<file>` theo ngôn ngữ server — **Pitfall #42**!), `shopCategNo`, `minMainChapter`, `linkedDungeonId`, `linkedAreaId`, `isRerun`, `canonicalEventId`, cộng thêm danh sách đầy đủ `19` mùa Advent (`AdventSeason.csv`) và `availableBannerFiles` (90 file `config/banners/*.png`).
    - **Response (`200`):** `{ "ok": true, "nowJst": "...", "activeAdventEventId": 0, "events": [...], "adventSeasons": [...], "availableBannerFiles": [...] }`
11. **`POST /admin/gm/events/update`**
    - **Request JSON:**
      ```json
      {
        "eventId": 68,
        "enabled": true,
        "startJst": "2020-01-01 00:00:00",
        "endJst": "2099-12-31 23:59:59",
        "priority": 100,
        "showHomeBanner": true,
        "showGateMapBanner": true,
        "bannerFile": "banner_ev_68.png",
        "persistCsv": true
      }
      ```
    - Khi `persistCsv == false`: chỉ áp dụng runtime override (`SetEventEnabled(eventId, enabled, persistCsv: false)` — các trường metadata lịch/banner chỉ lưu được khi `persistCsv == true`, trả `400` nếu sửa lịch/banner mà `persistCsv == false`).
    - Khi `persistCsv == true`: validate ngày JST (`EventService.TryParseJst`, `start <= end`), ghi atomic qua `CsvBackupService` vào `EventSchedule.csv` + `GameConfigStore.Reload()` (rollback nếu lỗi) + đồng bộ xóa/cập nhật `_runtimeEventEnabledOverrides[eventId]`.
    - **Response (`200`):** `{ "ok": true, "message": "...", "backupFile": "EventSchedule_20270101_123456_789.csv", "reloadCount": 2 }`
12. **`POST /admin/gm/events/advent`**
    - **Request JSON:** `{ "eventId": 1001, "persistCsv": true }` (`eventId = 0` tắt tất cả mùa Advent; `1001..1019` bật duy nhất 1 mùa).
    - Nếu `persistCsv == true`, tạo backup trước cho cả `EventSchedule.csv` và `AdventSeason.csv`, ghi atomic, gọi `Reload()`, rollback cả 2 nếu lỗi.
    - **Response (`200`):** `{ "ok": true, "activeAdventEventId": 1001, "message": "...", "backupFiles": [...] }`
13. **`POST /admin/gm/events/reset-overrides`**
    - Gọi `EventService.ResetEventOverrides()` xóa sạch mọi override tạm trong RAM, trả lại đúng trạng thái của CSV hiện hành.
    - **Response (`200`):** `{ "ok": true, "message": "All runtime event overrides cleared." }`

#### Nhóm 6 — Shop Catalog Editor (`ShopCategory.csv` `1..12` + `ShopCatalog.csv`)
14. **`GET /admin/gm/shop`**
    - Trả `12` danh mục cố định (`ShopCategory.csv` khớp `master/shop.json` `iID=1..12`) + toàn bộ dòng `ShopCatalog.csv` kèm tên hiển thị thực tế EN+JP (`resolvedNameEn`, `resolvedNameJp`, `resolvedIcon`), thông tin auto-fill (`isAutoIcon`, `isAutoName`, `isAutoQtExp`), `isAvailableNow` (có xét `RequiredEventID`).
    - **Response (`200`):** `{ "ok": true, "categories": [ { "no": 1, "nameJp": "装備", "nameEn": "Equipment", "itemCount": 14 } ], "items": [ { "shopDf": 101, "categNo": 1, "itemDf": 20010002, "icon": 20010002, "name": "...", "kana": "...", "desc": "...", "count": 1, "qty": 50, "qtExp": 13090, "priceWealthDf": 1, "priceAmount": 300, "rewardKind": "Item", "rewardWealthDf": 0, "rewardWealthCnt": 0, "limitKind": "None", "limitNum": 0, "enabled": true, "requiredEventId": 0, "resolvedNameEn": "...", "resolvedNameJp": "...", "resolvedIconKind": "item", "resolvedIconDf": 20010002 } ] }`
15. **`POST /admin/gm/shop/save`** (Tạo mới hoặc cập nhật theo `shopDf`)
    - **Request JSON:** `{ "isNew": false, "shopDf": 205, "categNo": 2, "itemDf": 10460002, "icon": 0, "name": "", "kana": "", "desc": "", "count": 1, "qty": 50, "qtExp": -1, "priceWealthDf": 1, "priceAmount": 200, "rewardKind": "Item", "rewardWealthDf": 0, "rewardWealthCnt": 0, "limitKind": "None", "limitNum": 0, "enabled": true, "requiredEventId": 0 }`
    - **Validation Server-Side:**
      - `shopDf > 0`; nếu `isNew == true` và `shopDf` đã tồn tại → `400 Duplicate ShopDF`.
      - `categNo` ∈ **`1..12`** (khóa cứng theo `master/shop.json`!).
      - `rewardKind` ∈ `{ "Item", "Wealth", "Bundle" }`: nếu `"Item"` → `itemDf` phải tồn tại trong `item.json` & `count >= 1`; nếu `"Wealth"` → `rewardWealthDf` tồn tại trong `wealth.json` & `rewardWealthCnt >= 1`; nếu `"Bundle"` → cả 2 đều hợp lệ.
      - `priceWealthDf` tồn tại trong `wealth.json`, `priceAmount >= 0`.
      - `qty` ∈ `1..120`, `qtExp == -1` (auto-compute theo `EnhanceService.ComputeQualityExp`; khi ghi ra `ShopCatalog.csv` **bắt buộc serialize `qtExp == -1` thành ô trống `""`** để khớp convention `LoadShopCatalog`!) hoặc `>= 0`.
      - `limitKind` ∈ `{ "None", "Daily", "Weekly", "Monthly", "Total" }`, `limitNum >= 0`.
      - `requiredEventId == 0` hoặc tồn tại trong `EventSchedule.csv`.
    - Ghi atomic vào `ShopCatalog.csv` qua `CsvBackupService` + `GameConfigStore.Reload()` + auto-rollback nếu lỗi.
    - **Response (`200`):** `{ "ok": true, "shopDf": 205, "backupFile": "...", "reloadCount": 3 }`
16. **`POST /admin/gm/shop/delete`**
    - **Request JSON:** `{ "shopDf": 999 }`
    - Xóa dòng khỏi `ShopCatalog.csv` qua `CsvBackupService` + `Reload()`.
    - **Response (`200`):** `{ "ok": true, "shopDf": 999, "backupFile": "...", "reloadCount": 4 }`

#### Nhóm 7 — Gacha Banner & Pool Editor (`GachaBanner.csv`, `GachaPool.csv`)
17. **`GET /admin/gm/gacha`**
    - Trả toàn bộ `GachaBanner.csv`, `GachaPool.csv` (kèm tên EN+JP từng item/chara & tổng trọng số / % tỷ lệ tính sẵn mỗi banner), danh sách `availableBanners`:
      - Kiểm tra từ `AoAssetStore` (`HasVersionPath("Banner/02_Gacha/" + name)` + `CustomBundles`), phân rõ `{ "name": "banner_gacha_event_tutorial", "source": "CustomBundles", "servable": true }` và danh sách 12 tên OG trong `version_list_base.json` (`banner_gacha_event_00001..00012`, `servable: false` nếu chưa có trong `CustomBundles`/Caches) + gợi ý HTTP URL `/banners/en_<file>` / `/banners/jp_<file>`.
    - **Response (`200`):** `{ "ok": true, "banners": [...], "poolsByGachaDf": { "20001": [...] }, "availableBanners": [...] }`
18. **`POST /admin/gm/gacha/banner/save`**
    - **Request JSON:** `{ "isNew": false, "categoryNo": 1, "categoryName": "...", "gachaDf": 20001, "categ": 1, "icon": 1, "img": "banner_shop_event_S_00004", "name": "...", "desc": "...", "bannerImg": "banner_gacha_event_tutorial", "priceWealthDf": 1, "price1": 300, "price10": 3000, "priceP": 1, "sellId": 200011, "sellGrpId": 20001, "lotCount": 1, "dispOrder": 10, "sellOptions": [ { "sellId": 200011, "sellGrpId": 200011, "wealthDf": 1, "wealthCnt": 300, "lotCount": 1 } ], "tutorialOnly": false, "enabled": true, "guaranteedMinGrade": 4 }`
    - **Validation Server-Side:**
      - **Bảo vệ Tutorial Banner `GachaDF == 10000`:** Cấm đặt `enabled = false` hoặc `tutorialOnly = false` trên `gachaDf == 10000` (trả `400`).
      - `gachaDf > 0`; nếu `isNew == true` và trùng `gachaDf` → `400`.
      - `sellOptions`: tối thiểu `1` mục hợp lệ (`sellId > 0`, `wealthDf` tồn tại trong `wealth.json`, `wealthCnt >= 0`, `lotCount` ∈ `1..10`).
      - `guaranteedMinGrade` ∈ `1..5`.
      - Kiểm tra `bannerImg`: nếu không phải HTTP URL queryless và `!assetStore.HasServableGachaBanner(bannerImg)` → **vẫn cho phép lưu** nhưng trả kèm `"warnings": ["BannerImg '...' is not currently served in CustomBundles/Caches and will display a blank spinner on client."]` để GM UI hiện cảnh báo vàng rõ ràng! (Nếu là HTTP URL có `?` query string → từ chối `400` theo **Pitfall #42**!).
    - Ghi atomic vào `GachaBanner.csv` qua `CsvBackupService` + `Reload()`.
    - **Response (`200`):** `{ "ok": true, "gachaDf": 20001, "warnings": [...], "backupFile": "...", "reloadCount": 5 }`
19. **`POST /admin/gm/gacha/banner/delete`**
    - **Request JSON:** `{ "gachaDf": 20005 }`
    - **Cấm xóa `gachaDf == 10000`** (`400 Bad Request: Tutorial banner 10000 is protected and cannot be deleted.`).
    - Xóa banner khỏi `GachaBanner.csv` (và tùy chọn xóa dòng pool thuộc `gachaDf` đó trong `GachaPool.csv` nếu `"deletePool": true`) qua `CsvBackupService` + `Reload()`.
    - **Response (`200`):** `{ "ok": true, "gachaDf": 20005, "backupFiles": [...], "reloadCount": 6 }`
20. **`POST /admin/gm/gacha/pool/save`** (Thay toàn bộ pool của 1 `gachaDf`)
    - **Request JSON:** `{ "gachaDf": 20001, "entries": [ { "itemDf": 3, "weight": 15, "qty": 0, "qtExp": 0, "grade": 3, "lv": 1, "traitId": 0, "isPickup": false, "entryKind": "Chara" } ] }`
    - **Validation Server-Side:**
      - `gachaDf` phải tồn tại trong `GachaBanner.csv`.
      - `entries.Count >= 1` (đặc biệt bảo vệ `10000` không bao giờ rỗng pool!), tổng `weight > 0`, mỗi `weight > 0`, `grade` ∈ `1..5`, `lv >= 1`.
      - Nếu `entryKind == "Chara"`: `itemDf` phải là Playable Chara (`EXC > 0` trong `chara.json`).
      - Nếu `entryKind == "Item"`: `itemDf` phải tồn tại trong `item.json`, `qty` ∈ `1..120`, `traitId == 0` hoặc tồn tại trong `skill.json`.
    - Ghi atomic vào `GachaPool.csv` (chỉ thay thế các dòng có `GachaDF == req.GachaDf`, giữ nguyên toàn bộ các banner khác) + `Reload()`.
    - **Response (`200`):** `{ "ok": true, "gachaDf": 20001, "entryCount": 42, "totalWeight": 1000, "backupFile": "...", "reloadCount": 7 }`

#### Nhóm 8 — CSV Backups & One-Click Restore
21. **`GET /admin/gm/backups?table=`** *(Route #21/#22 — tổng cộng `22` route cụ thể nằm trong `8` nhóm)*
    - Liệt kê toàn bộ file `.csv` trong `config/backups/` sắp xếp mới nhất trước.
    - **Response (`200`):** `{ "ok": true, "backupDir": "config/backups", "backups": [ { "fileName": "ShopCatalog_20270101_123456_789.csv", "tableName": "ShopCatalog.csv", "createdUtc": "...", "sizeBytes": 18420 } ] }`
22. **`POST /admin/gm/backups/restore`**
    - **Request JSON:** `{ "fileName": "ShopCatalog_20270101_123456_789.csv" }`
    - Chặn path traversal (`fileName` chỉ được là tên file hợp lệ khớp `^(EventSchedule|AdventSeason|ShopCatalog|GachaBanner|GachaPool)_\d{8}_\d{6}_\d{3}\.csv$`), sao lưu bản hiện tại trước khi khôi phục, chép atomic về `config/table/<TableName>.csv`, gọi `GameConfigStore.Reload()`, rollback nếu lỗi.
    - **Response (`200`):** `{ "ok": true, "tableName": "ShopCatalog.csv", "restoredFrom": "...", "preRestoreBackup": "...", "reloadCount": 8 }`

---

## 3. Storage, CSV Backup Engine, Icon Pack & WinForms UI Design

### 3.1 Schema SQLite `gm_mail_log` (`AOOfflineServer.Core/Storage/PlayerDatabase.cs`)
- Tạo trong `PlayerDatabase.Initialize()` ngay sau `player_tutorials`:
  ```sql
  CREATE TABLE IF NOT EXISTS gm_mail_log (
      id INTEGER PRIMARY KEY AUTOINCREMENT,
      batch_id TEXT NOT NULL,
      player_id INTEGER NOT NULL,
      title TEXT NOT NULL,
      message TEXT NOT NULL,
      expire_at_jst TEXT NOT NULL,
      attachments_json TEXT NOT NULL,
      present_ids_json TEXT NOT NULL,
      sent_at_jst TEXT NOT NULL,
      withdrawn_at_jst TEXT NOT NULL DEFAULT '',
      FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE
  );
  CREATE INDEX IF NOT EXISTS idx_gm_mail_log_batch ON gm_mail_log(batch_id);
  CREATE INDEX IF NOT EXISTS idx_gm_mail_log_player ON gm_mail_log(player_id, id DESC);
  ```
- **BẮT BUỘC giữ `CurrentSchemaVersion = 1`** (`PRAGMA user_version == 1`). Nhờ `CREATE TABLE IF NOT EXISTS`, cả DB mới lẫn DB cũ (`ao_offline.db` / `ao_private.db`) đều tự nâng cấp không mất dữ liệu và không ảnh hưởng `Suite20` schema version checks.

### 3.2 `CsvBackupService` — Atomic Write, 20-Backup Rotation & Auto-Rollback
Đặt tại `src/AOOfflineServer/Config/CsvBackupService.cs`:
1. **Thư mục sao lưu:** `Path.Combine(_configStore.ConfigDir, "backups")` (`config/backups/`).
2. **Định dạng file CSV chuẩn (Pitfall #20):**
   - **Đúng 1 UTF-8 BOM** (`new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)` — `EF BB BF` ngay trước `//,`).
   - Kết thúc dòng **CRLF (`\r\n`)** đồng nhất trên Windows.
   - **Bảo toàn nguyên vẹn 2 dòng header gốc** (dòng 1: tên cột máy `//,...`, dòng 2: giải thích tiếng Việt) và mọi dòng comment `//` / `#` chưa sửa.
3. **Quy trình Ghi Atomic + Rollback (Thread-safe qua `lock`):**
   - Bước 1: Tạo thư mục `config/backups/` nếu chưa có; sao chép bản hiện tại sang `config/backups/<Stem>_<yyyyMMdd_HHmmss_fff>.csv`.
   - Bước 2: Dọn quay vòng (**Rotation**): giữ tối đa **`20` bản sao lưu mới nhất** cho mỗi `<Stem>` (xóa các bản cũ thứ 21 trở đi).
   - Bước 3: Ghi nội dung mới ra file tạm `<TablePath>.gm.tmp` trong `config/table/`, sau đó `File.Replace(tmpPath, tablePath, destinationBackupFileName: null, ignoreMetadataErrors: true)` (hoặc `File.Move(..., overwrite: true)`).
   - Bước 4: Gọi đồng bộ `var reload = _configStore.Reload()`.
   - Bước 5: Nếu `!reload.Ok`: lập tức chép ngược file backup vừa tạo đè lại `tablePath`, gọi `_configStore.Reload()` để khôi phục snapshot cũ, xóa file tạm nếu còn, và trả lỗi cho caller!
4. **Sửa `GameConfigStore.SetupWatcher()` (`GameConfigStore.cs:88–95`):**
   - Bỏ qua mọi sự kiện trong thư mục `backups` (`Path.GetFullPath(e.FullPath).StartsWith(backupsDirWithSep, StringComparison.OrdinalIgnoreCase)`) và bỏ qua file `*.gm.tmp` để tránh race condition với ghi atomic.
5. **Đóng gói, Backward-Compat `PatchService.cs` & Blacklist (`build_release.py` & `build_patch.py`):**
   - **Mapping tương thích ngược `v1.0.0..v1.0.3`:** Nguồn repo giữ duy nhất tại **`config/gm/gm_icons.zip`** (track trong Git, ~4–5 MB); khi đóng gói, cả `scripts/build_release.py` lẫn `scripts/build_patch.py` đều map/chép sang **`server/gm/gm_icons.zip`** trong gói Release và Patch `.zip` để các Launcher `v1.0.0..v1.0.3` hiện có nạp ngay mà không bị từ chối bởi whitelist `AllowedPrefixes` (`server/` đã có sẵn!).
   - **`src/AOOfflineServer.Launcher/Services/PatchService.cs`:** thêm `"config/backups/"` vào `HardBlacklistPrefixes` và thêm `"config/gm/"` vào `AllowedPrefixes` (future-proofing cho các gói về sau).
   - **`scripts/build_patch.py`:** thêm `"config/backups/"` vào `HARD_BLACKLIST_PREFIXES`, và thu nhận `config/gm/gm_icons.zip` dưới key đích **`server/gm/gm_icons.zip`**.
   - **`scripts/build_release.py`:** copy `config/gm/gm_icons.zip` sang **`release_dir/server/gm/gm_icons.zip`**, ghi nhận trong `base_snapshot` dưới key `server/gm/gm_icons.zip`, và **KHÔNG** copy `config/backups/` (cũng thêm kiểm tra cấm `config/backups/` trong bước audit gói release).
   - **`.gitignore`:** thêm dòng `config/backups/` để bản sao lưu runtime không bao giờ lẫn vào Git.

### 3.3 Gói Icon `config/gm/gm_icons.zip` (→ `server/gm/gm_icons.zip`) & Script Portable `scripts/build_gm_icons.py` (`D2 = I1`)
1. **Thứ tự phân giải đường dẫn runtime (chung cho cả `GmIconPackService` trên Server lẫn `GmIconCache` trên WinForms):**
   1. Ưu tiên **`<appRoot>/server/gm/gm_icons.zip`** (bố cục Release / sau khi áp Patch `.zip`).
   2. Fallback **`<appRoot>/config/gm/gm_icons.zip`** (bố cục Dev Repo Mode).
2. **Cấu trúc bên trong `gm_icons.zip` (nén `ZIP_DEFLATED`, ~4–5 MB):**
   - `items/{itemDf}.png` — `1,568` ảnh `64×64` RGBA PNG (tối ưu `optimize=True`).
     - **Bắt buộc Override:** `itemDf == 20050001` (`コモンロッド / Common Rod`) lấy texture từ **`icon_item_20050018`** (cùng quy tắc sửa ảnh dummy EN OBB trong `scripts/build_tutorial_bundles.py:3436–3441`).
     - Nguồn ưu tiên trích xuất (chỉ đọc, 0 đường dẫn cứng — lấy từ `scripts/_ao_paths.py` + `appsettings.Local.json` / env):
       1. `CustomBundles/Icon/Item/icon_item_{df}.dat` (UnityPy `Texture2D`)
       2. `PC Caches` (MD5 `icon/item/icon_item_{df}.dat`)
       3. `EN OBB` `Icon/Item/icon_item_{df}.dat` (và fallback `Icon/Item_S/icon_item_s_{df}.dat`)
       4. `AssetStudioExport/Texture2D/icon_item_{df}.png`
       5. Fallback cuối: ảnh placeholder `64×64` gọn đẹp nếu 1 item hiếm thiếu ảnh gốc (ghi nhận rõ trong `manifest.json` `missing`).
   - `wealth/{wealthDf}.png` — `127` ảnh `64×64` RGBA PNG, lưu theo **`wealthDf`**, trích texture từ `Icon/Wealth/icon_item01_{iconId:05d}.dat` (với `iconId = wealth.ICON` từ `master/wealth.json`, ví dụ `DF=19 → ICON=11 → icon_item01_00011`, `DF=9999 → ICON=9 → icon_item01_00009`, `DF=9000 → ICON=9000`; fallback `icon_item01_00008` nếu thiếu).
   - `charas/{charaDf}.png` — `41` ảnh `64×64` RGBA PNG cho toàn bộ Playable Charas (`EXC > 0` trong `master/chara.json`), trích từ `Icon/Chara/icon_chara_face_{iconId:04d}.dat` (`UIDefine__GetFaceIconPath` `L4260832`: dùng `chara.ICON` nếu `> 0`, ngược lại `chara.DF`; fallback `AssetStudioExport` / `EN OBB`).
   - `manifest.json` — `{ "schemaVersion": 1, "generatedUtc": "...", "iconSize": 64, "counts": { "items": 1568, "wealth": 127, "charas": 41 }, "overrides": { "item_20050001": "icon_item_20050018" }, "missing": { "items": [], "wealth": [], "charas": [] } }`.
3. **Đường dẫn & Portability:** `scripts/build_gm_icons.py` **TUYỆT ĐỐI KHÔNG** hardcode ổ đĩa `C:\`/`D:\`/`E:\`; luôn gọi `scripts/_ao_paths.py` và hỗ trợ `--out config/gm/gm_icons.zip` + `--verify`.

### 3.4 Thiết kế UI WinForms Nguyên bản (`GmToolForm` trong `AOOfflineServer.Launcher`)
> **Ràng buộc nguyên bản tuyệt đối:** KHÔNG dùng bố cục sidebar dọc nền xanh đậm kiểu web Atelier Resleriana. Dùng bố cục **Top Horizontal Atelier Command Ribbon** + **Split Master-Detail Workbench** + **Footer JST Status Strip**, kế thừa 100% ngôn ngữ thị giác `AtelierPalette` của Launcher.

1. **Điểm mở & CLI:**
   - **Trên `AtelierHeroCanvas.cs`:** Thêm `HeroHotspot.GmToolLink` (`"GM Tool"`), bố trí trên thanh liên kết góc trên bên phải theo thứ tự từ trái sang phải: `[VersionTag]  [GM Tool]  [Updates]  [Logs]  [Min]  [Close]` (đủ khoảng đệm `S(10)` không chạm tiêu đề hay nút cửa sổ ở `100% / 125% / 150%` DPI).
   - **Trên `MainForm`:** Mở `GmToolForm` ở chế độ **modeless** (singleton trong phiên: bấm lại khi đang mở sẽ `Restore` + `Activate` + `BringToFront`, không mở 2 cửa sổ trùng); truyền hàm lấy active `port` hiện tại + callback mở/tắt Server & đồng bộ lại Account Pill khi `Set Active`/`Rename`/`Reset` chạy.
   - **CLI trong `Program.cs`:**
     - `--gm-tool`: khởi động Launcher và tự mở sẵn `GmToolForm` sau khi `MainForm` load (hoặc mở độc lập nếu dùng cùng `--gm-port <port>`).
     - `--capture-gm-ui <dir>` kết hợp `--gm-port <port>` (tùy chọn): khởi động `GmToolForm` kết nối tới `http://127.0.0.1:<port>`, chụp tự động lần lượt PNG chất lượng gốc của cả **6 tab** (`gm_01_server.png` .. `gm_06_shop_gacha.png`) + **`gm_07_picker.png`** (`AtelierItemPickerDialog`) + **`gm_08_quickjump.png`** (`Ctrl+K`) rồi đóng sạch (`0` tiến trình sót) để `prd-online-tester` nghiệm thu DPI/layout tự động!
2. **Khung Bố cục `GmToolForm` (`ClientSize` mặc định `S(1260) × S(760)`, `MinimumSize = S(1040) × S(640)`, `AutoScaleMode = None`, tất cả tọa độ/kích thước đi qua `S(px)`):**
   - **Header / Top Horizontal Atelier Command Ribbon (`Height = S(96)`):**
     - Nền gradient dọc `AtelierPalette.CreateVerticalGradient(..., DeepIndigo, CardIndigo)` (`WrapMode.TileFlipXY`), đường chỉ vàng `GoldBorder` phía dưới.
     - Hàng trên (`S(42)`): Tiêu đề **Georgia Serif** `"Atelier GM Console"` + pill trạng thái kết nối server (`● Connected 127.0.0.1:18180` màu `EmeraldBright` hoặc `● Server Offline — Read-Only Cache` màu `CrimsonBright` + nút `Start Server` nếu chưa chạy) + nút **`Ctrl+K Quick Jump`** + nút `Refresh`.
     - Hàng dưới (`S(48)`): **6 Tab Ngang dạng Ribbon** có thanh gạch chân vàng `GoldMid` dưới tab đang chọn:
       1. `Server` (Dashboard KPIs: Server/DB/Assets/Accounts Online-Idle + Live Request Feed `200` dòng tự làm mới 2s + nút `Reload Config` + `Backups & Restore` Drawer/Subpanel)
       2. `Accounts` (Master-Detail: Trái = danh sách tài khoản có chấm Online/Idle/Offline + ô tìm kiếm + hành động `Set Active / Rename / Export / Reset`; Phải = `TabControl` 4 thẻ con chỉ đọc: `Overview & Wealth`, `Characters & Gear`, `Inventory (Ruck/Container/Equip/Cosmetic)` có icon `64×64`, `Mailbox` có nút **`Withdraw`** từng thư chưa nhận + nút nhanh **`Send Mail to This Player`** chuyển thẳng sang Tab `Mail & Gifts`)
       3. `Mail & Gifts` (Trái = Soạn thư: chọn `Single Player` / `All Accounts`, `Title` + bộ đếm ký tự cảnh báo mềm `>36/44` & cứng `60`, `Message` + bộ đếm `160`, `Expire Days`, danh sách `Attachments` 1..20 với nút **`+ Pick Item / Wealth`** mở `AtelierItemPickerDialog`, ô `Count`/`Qty`/`Trait` lọc từ Trait hợp lệ `skill.json`, nút **`Send Present Mail`**; Phải = `Mail History` bảng lịch sử từ `gm_mail_log` với trạng thái `Pending/Claimed/Withdrawn` + nút **`Withdraw Batch`**)
       4. `Encyclopedia` (Thanh lọc `All / Items / Wealth / Characters / Traits` + bộ lọc Category + ô tìm kiếm instant EN/JP/DF; lưới `VirtualMode` hiển thị icon `64×64` từ `GmIconCache` + tên song ngữ `EN` / `JP` + panel chi tiết bên phải có nút sao chép `DF` hoặc **`Add to Mail Draft`**)
       5. `Events` (Thanh trên = Bộ chọn nhanh **`Active Advent Season (0 = Off, 1001..1019)`** + nút `Reset Runtime Overrides` + toggle `Persist to CSV`; Trái = danh sách `89` sự kiện lọc theo `Kind` & `Active Only`; Phải = thẻ chi tiết chỉnh `Enabled`, `Start/End JST`, `Priority`, `ShowHomeBanner`, `ShowGateMapBanner`, `BannerFile` kèm **ảnh preview thật từ `config/banners/*.png`** + nút `Apply`)
       6. `Shop & Gacha` (Thanh chuyển đổi 2 sub-workspace `Shop Catalog (12 Tabs)` ↔ `Gacha Banners & Pools`):
          - `Shop Catalog`: Trái = bộ lọc 12 Tab cố định (`1 Equipment .. 12 Ranking`) + danh sách sản phẩm có icon; Phải = form biên tập `ShopDF`, `CategNo (1..12)`, nút chọn `Item/Wealth`, để trống `Icon/Name/Kana/Desc` hoặc `QtExp = -1` có nhãn `(Auto-fill from MasterData)`, `LimitKind/Num`, `RequiredEventID`, `Save` / `Delete`.
          - `Gacha Banners & Pools`: Trái = danh sách Banner (đánh dấu khóa `[Protected Tutorial]` cho `10000`, nút `New Banner` / `Delete`); Phải = 2 thẻ `Banner Settings` (có dropdown `BannerImg` phân biệt rõ `✓ Servable` vs `⚠ Unserved Bundle` + cảnh báo vàng ngay trong form) và `Pool Editor` (bảng trọng số + tự tính `%` real-time + `Pick Chara / Item` + `Save Pool`).
   - **Banner Offline (`Visible` khi server dừng):** Dải màu `CrimsonBot` ngay dưới Ribbon thông báo `"AOOfflineServer is offline — Start the server from Launcher to inspect accounts or send mail. Encyclopedia icons remain browsable locally."` + nút `Start Server` / `Reconnect`.
   - **Hộp thoại phụ dùng chung:**
     - **`AtelierItemPickerDialog`:** Modal tìm kiếm cực nhanh EN+JP+DF có icon `64×64` (`VirtualMode` list), hỗ trợ 3 chế độ `Item`, `Wealth`, `Chara` (và `Trait`).
     - **`QuickJumpDialog` (`Ctrl+K`):** Gõ nhanh tên tab, mã `EventID`, `ShopDF`, `GachaDF`, `ItemDF`, hoặc tên tài khoản để nhảy thẳng tới đúng đối tượng.
   - **Footer JST Status Strip (`Height = S(28)`):** Giờ hiện tại `JST (UTC+9)`, tổng số tài khoản Online, số bản backup CSV, và thông báo kết quả thao tác gần nhất (`Saved ShopCatalog.csv — Backup #12 — Reload #4 OK`).
3. **Vòng đời & Tài nguyên GDI+ (`Gate #4`):**
   - `GmIconCache` dùng `Dictionary<string, LinkedListNode<...>>` LRU tối đa `256` `Bitmap`, `Dispose()` ảnh bị đẩy ra khỏi cache và `Dispose()` toàn bộ + đóng `ZipArchive` trong `GmToolForm.OnFormClosed`.
   - Dừng mọi `System.Windows.Forms.Timer` (poll 2s) & hủy `CancellationTokenSource` ngay khi `GmToolForm` đóng hoặc ẩn; đóng `MainForm` sẽ đóng gọn `GmToolForm` trước khi tắt server, bảo đảm `0` tiến trình sót và `0` handle khóa file `gm_icons.zip` hay `ao_offline.db`.

---

## 4. Client Caller, NGUI Buffer, Cache & OG Quirk Check

1. **CRITICAL OG Trap #1 — `PresentListItem__Init` (`exportAOJP.c:3382568–3382606`) NRE khi `TRT > 0` không hợp lệ:**
   - Client gọi `MasterListBase<MasterSkill>.Find(ITEM[i].TRT)` rồi đọc `*(ptr + 0x0c)` (`NAME`) **không kiểm tra null**. Nếu gửi `TRT > 0` không tồn tại trong `master/skill.json`, mở Present Box sẽ văng `NullReferenceException`, danh sách trống trơn và đóng hộp quà làm kẹt toàn bộ UI Học viện!
   - **Khắc phục bắt buộc:** `POST /admin/gm/mail/send` chỉ chấp nhận `trt == 0` hoặc `trt` tồn tại trong `GetSkillMasterLookup().ByDf` (`400` nếu sai); đồng thời `PlayerStateStore.NormalizePresentsLocked` tự sửa `TRT` không hợp lệ về `0` khi load save cũ.
2. **CRITICAL OG Trap #2 — NGUI `UILabel` Bounds trong `UI_Present_Root.prefab`:**
   - `Item_Name_Lab` (`TTL` + optional `（TraitName）`): `W=522, H=22, fs=21, mOverflow=2 (UILabel.Overflow.ResizeFreely)`. Vì `ResizeFreely` **không co chữ hay cắt chữ**, tiêu đề quá dài sẽ đè ngang lên `Item_Num_Lab` (`×999`). Placeholder OG dài `25` ký tự full-width. Server khóa cứng `TTL <= 60` ký tự; UI hiện cảnh báo vàng khi `> 36` (nếu có Trait) hoặc `> 44` ký tự.
   - `Present_Txt_Lab` (`MSG`): `W=509, H=41, fs=19, mOverflow=0 (ShrinkContent)`, chứa tốt `2` dòng (~50 ký tự JP / ~100 ký tự EN). Server khóa cứng `MSG <= 160` ký tự; UI cảnh báo mềm `> 100` ký tự.
3. **CRITICAL OG Trap #3 — Pitfalls #24 & #33 + `CHR` Present:**
   - Mỗi vật phẩm/tiền tệ đính kèm **bắt buộc** tách 1:1 thành 1 `PresentInfoData`; mảng không dùng đặt **`null`** (tuyệt đối không `[]`).
   - Item present đặt **`ICON = 0`** (OG hiện hộp quà mặc định `UIDefine.GetWealthIconPath(8)`); Wealth present đặt **`ICON = knownWealthDfs.Contains(df) ? df : 0`**.
   - `QuestService.ReceivePresents` (`QuestService.cs:1037–1056`) hiện chỉ xử lý `p.ITEM` và `p.WTH`, **chưa** xử lý `p.CHR` (dù client `PresentListItem__Init:3382863` có vẽ icon `CHR[0]`). Vì `D3 = P1` chỉ cấp Item & Wealth qua thư, `POST /admin/gm/mail/send` **chặn `kind == "chara"` (`400`)** và luôn đặt `CHR = null`.
4. **CRITICAL OG Trap #4 — `Banner/02_Gacha/*` Missing-Bundle Infinite Spinner (`exportAOJP.c:3581726–3581745`, `L4041000–4041180`):**
   - Trong `version_list_base.json` có `13` tên `Banner/02_Gacha/*` (`banner_gacha_event_tutorial` + `00001..00012`), nhưng hiện tại **CHỈ `banner_gacha_event_tutorial`** có trong `CustomBundles/custom_manifest.json` (`0` file trong PC Caches, và `"Banner/"` đang bị chặn trong `AoAssetStore.EnObbBlacklistPrefixes`).
   - Nếu `BannerImg` là tên bundle không tồn tại, `UIAssetBundleTexture__Update` không crash nhưng để **biểu tượng xoay `Now Loading` vô hạn** trên ảnh trống.
   - `ShopGachaDetail__Init` (`L3581726`) hỗ trợ cả HTTP URL (`Util__IsUrl`), tự chuyển sang `UIBanner__Regist` — nhưng bắt buộc **URL không có query string (`?lang=...`)** theo **Pitfall #42** (dùng `/banners/en_<file>.png` hoặc `/banners/jp_<file>.png`).
   - Tutorial Banner `GachaDF = 10000` được bảo vệ cứng không cho xóa/tắt/gỡ `TutorialOnly` hoặc làm rỗng pool.
5. **CRITICAL Server Trap #5 — `GameConfigStore` `FileSystemWatcher` + `config/backups/` (`GameConfigStore.cs:81–95`):**
   - `_watcher` quét `ConfigDir` với `IncludeSubdirectories = true`, nên nếu không lọc bỏ thư mục `config/backups/` và `*.gm.tmp`, mỗi lần tạo backup sẽ gây reload thừa sau 500ms. Phải thêm điều kiện bỏ qua trong `SetupWatcher()`.
6. **GDI+ & DPI Safety (Pitfall #44 & #45):**
   - Toàn bộ gradient trên `GmToolForm` và custom controls dùng `AtelierPalette.CreateVerticalGradient` / `CreateHorizontalGradient` (`WrapMode.TileFlipXY`, `±0.5f`) — `0` vạch đen 1px ở mọi DPI `100% / 125% / 150%`.
   - Không khóa `_opLock` của Launcher khi mở/tương tác `GmToolForm`; mọi HTTP call chạy `async/await` không block UI thread.

---

## 5. OG Data Provenance Matrix (Zero Fabrication)

### 5.1 `[Xác minh OG]` — Đã kiểm chứng trực tiếp từ 5+3 nguồn
| Hạng mục | Nguồn xác minh cụ thể | Kết luận chuẩn OG |
|---|---|---|
| `PresentListItem__Init` xử lý `ITEM`/`WTH`/`CHR`, `ICON`, và `TRT` | `exportAOJP.c:3382442–3382994`, `dump.cs:351756–351837` | `ITEM[i].TRT > 0` gọi `MasterSkill.Find(TRT)` không null-check (NRE nếu sai ID); `ICON != 0` tra `MasterWealth` không null-check (Pitfall #33); mảng rỗng `[]` gây `IndexOutOfRangeException` (Pitfall #24). |
| Giới hạn hiển thị `UI_Present_Root.prefab` | `AssetRipperExportFinal/.../GameObject/UI_Present_Root.prefab` + `dump.cs:217502` (`UILabel.Overflow`) | `Item_Name_Lab` (`W=522, H=22, fs=21, ResizeFreely`), `Present_Txt_Lab` (`W=509, H=41, fs=19, ShrinkContent`), `Item_Num_Lab` (`W=82`). |
| `ShopGachaDetail__Init` & `UIAssetBundleTexture` tải `BannerImg` | `exportAOJP.c:3581726–3581745`, `L4041000–4041180`, `CustomBundles/version_list_base.json`, `custom_manifest.json`, `AoAssetStore.cs:48` | Có `13` tên `Banner/02_Gacha/*` trong `version_list_base.json`; hiện chỉ `banner_gacha_event_tutorial` có trong `CustomBundles`; bundle thiếu gây spinner vô hạn (không crash); hỗ trợ HTTP URL queryless qua `UIBanner__Regist`. |
| `master/shop.json` cố định `12` tab Shop | `atelier_online_data_unpack/.../Master/shop.json` (`iID=1..12`), `ShopCategory.csv` | Client chỉ có đúng `12` danh mục (`1 装備 .. 12 ランキング`) với `iPrio` cố định. |
| Số lượng thực thể & quy tắc ánh xạ Icon OG | `master/item.json` (`1,568`), `master/wealth.json` (`127`, `52` mã `ICON`), `master/chara.json` (`41` playable có `EXC > 0`), `exportAOJP.c:4260832, 4261079` (`UIDefine`), `build_tutorial_bundles.py:3436` | Wealth dùng `icon_item01_{ICON:05d}`, Chara dùng `icon_chara_face_{id:04d}`, Item `20050001` sửa từ dummy EN OBB sang `20050018`. |
| `EventSchedule.csv` (`89` sự kiện) & `AdventSeason.csv` (`19` mùa) | `config/table/EventSchedule.csv` (`91` dòng), `AdventSeason.csv` (`21` dòng), `config/banners/` (`90` PNG), `EventService.cs` | Queryless `/banners/en_<file>` & `/banners/jp_<file>` tránh lỗi `?lang=` cache trên Relaunch #2 (Pitfall #42). |

### 5.2 `[Thiếu Data OG / Server-Only]` — Quy ước Quản trị Đã Khóa
| Hạng mục Server-Only | Giải thích | Quyết định Đã Khóa |
|---|---|---|
| Toàn bộ `/admin/gm/*` REST API & `GmPresenceService` | Công cụ GM vận hành nội bộ server (không thuộc giao thức client OG). | Loopback-only (`403` non-loopback), Ring buffer `200` requests, Online `<= 3m` / Idle `3–15m` / Offline `> 15m`. |
| Bảng SQLite `gm_mail_log` & Cơ chế `Withdraw` | Log kiểm toán thư GM nội bộ server. | `CREATE TABLE IF NOT EXISTS`, giữ nguyên `CurrentSchemaVersion = 1`. |
| Gói icon nén `config/gm/gm_icons.zip` | Tối ưu hiển thị nhanh cho WinForms & HTTP `/admin/gm/icons/*`. | `64×64` PNG nén `~4–5 MB`, sinh portable qua `scripts/build_gm_icons.py`, đóng gói trong release/patch (`D2 = I1`). |
| `config/backups/` CSV Atomic Write & Rotation `20` | Công cụ chống hỏng CSV khi biên tập qua GM Tool. | Giữ `20` backup mới nhất/bảng, auto-rollback khi `Reload()` lỗi, loại trừ khỏi `FileSystemWatcher` & patch/release. |

---

## 6. Acceptance Criteria (`AC-01` .. `AC-16`)

| ID | Hạng mục & Điều kiện Nghiệm thu (Testable) | Bằng chứng Bắt buộc (`prd-online-tester`) | Vai trò |
|---|---|---|---|
| **AC-01** | **Loopback-Only Security (`403`):** Toàn bộ `22` endpoint `/admin/gm/*` (gồm cả `GET` & `POST`) **VÀ** `/admin/accounts/*` trả `200/400/404` bình thường trên `127.0.0.1` / `::1`, và **trả cứng `403 Forbidden`** khi `RemoteIpAddress` không phải loopback (kể cả khi server bind `0.0.0.0` LAN). | Tầng 1 (`SmokeTest` `Suite22` test giả lập non-loopback IP / LAN bind trả `403` trên mọi nhóm `/admin/gm/*` và `/admin/accounts/*`). | `dev-server` |
| **AC-02** | **Gói Icon `config/gm/gm_icons.zip` → `server/gm/gm_icons.zip` (`I1`):** `scripts/build_gm_icons.py` (0 đường dẫn cứng ổ đĩa) sinh thành công `config/gm/gm_icons.zip` (`~4–5 MB`, `64×64` PNG, `manifest.json`), đủ `1,568` Items (gồm `items/20050001.png` khớp byte/ảnh với `items/20050018.png`), `127` Wealth, `41` Playable Charas; `--verify` PASS; `GmIconPackService` & `GmIconCache` ưu tiên `server/gm/gm_icons.zip` rồi fallback `config/gm/gm_icons.zip`; `GET /admin/gm/icons/{item,wealth,chara}/{id}.png` trả `200 image/png` và `404` khi ID không tồn tại. | Tầng 1 (`python scripts/build_gm_icons.py --verify` + kiểm kích thước zip + `Suite22` gọi `GET /admin/gm/icons/*` cho item `20050001`, wealth `1`/`19`/`9999`, chara `1`/`3`/`5006`). | `dev-server` |
| **AC-03** | **Overview & `GmPresenceService` (Presence Purity):** `GET /admin/gm/overview` trả đủ số liệu server/DB/config/assets/icons/events; gọi game API `/aoserver/nat/api/home/Enter` cập nhật `accountsOnline >= 1` (`Online <= 3m`, `Idle 3–15m`, `Offline > 15m`) và xuất hiện trong `GET /admin/gm/requests` (giới hạn ring buffer `<= 200` dòng, không tự ghi log `/admin/*`); gọi `GET /admin/gm/accounts/{id}` **KHÔNG** chạm `LastSeenUtc` hay chuyển tài khoản Offline thành Online. | Tầng 1 (`Suite22` kiểm presence transitions + presence purity + ring buffer cap 200 + loại trừ `/admin/*`). | `dev-server` |
| **AC-04** | **Encyclopedia Song ngữ `GET /admin/gm/catalog`:** Trả đúng `1,568` items, `127` wealth, `41` playable charas, và toàn bộ traits với đủ `nameEn` + `nameJp`; tìm kiếm theo DF / EN / JP / Category / phân trang `limit`/`offset` chính xác. | Tầng 1 (`Suite22` kiểm count, tìm kiếm EN `"Healing Salve"`, JP `"ヒーリングサルブ"`, DF `10490001`, trait `100104`). | `dev-server` |
| **AC-05** | **Read-Only Account Inspector (`P1`):** `GET /admin/gm/accounts` và `GET /admin/gm/accounts/{id}` trả đầy đủ Overview, Wealth, Party/Characters/Gear, Inventory (`rck/con/equ/cos`), và Mailbox (`presents`) mà **không** ghi thay đổi nào vào DB/JSON save và **không** làm đổi `LastSeenUtc`; các lệnh quản trị cơ bản (`select/rename/export/reset`) hoạt động sạch. | Tầng 1 (`Suite22` kiểm checksum `state_json` & `presence` trước/sau khi gọi `GET /admin/gm/accounts/{id}` giữ nguyên `100%`). | `dev-server` |
| **AC-06** | **GM Mail Send & Pitfalls #24/#33/`TRT` Guard (`P1`):** `POST /admin/gm/mail/send` (cả `"single"` và `"all"`) tạo thư 1:1 split đúng chuẩn OG (dùng `nextId = Math.Max(++s.NextItemId, maxPresentId + 1)`): Item present (`ICON=0`, `WTH=null`, `CHR=null`), Wealth present (`ICON=df` hợp lệ, `ITEM=null`, `CHR=null`), `SND`/`EPR` JST hợp lệ; từ chối `400` nếu `TRT > 0` không có trong `skill.json`, nếu `kind == "chara"`, nếu `TTL > 60` hoặc `MSG > 160` hoặc `df` không hợp lệ; ghi log vào bảng `gm_mail_log` (giữ `PRAGMA user_version == 1`). | Tầng 1 (`Suite22` test cả nhánh hợp lệ lẫn 6 nhánh `400` invalid + xác minh `PRAGMA user_version == 1` + `gm_mail_log` row). | `dev-server` |
| **AC-07** | **GM Mail History & Withdraw:** `GET /admin/gm/mail/history` hiển thị đúng trạng thái `Pending` → `Claimed` sau khi client gọi `home/present/Receive`; `POST /admin/gm/mail/withdraw` thu hồi sạch thư chưa nhận (theo `presentId` hoặc `batchId`) mà không xóa vật phẩm của thư đã nhận. | Tầng 1 (`Suite22` test gửi 2 thư → nhận 1 → withdraw 1 → kiểm còn đúng kết quả) + Tầng 2 MuMu (nhận trực tiếp thư GM trong Present Box trên game, xác nhận **không** crash/freeze UI Học viện!). | `dev-server` |
| **AC-08** | **Events & Advent Seasons Editor:** `GET /admin/gm/events` trả đủ `89` events + `19` advent seasons + banner preview queryless; `POST /admin/gm/events/update` hoạt động cả chế độ runtime (`persistCsv=false`) lẫn ghi CSV (`persistCsv=true`); `POST /admin/gm/events/advent` chuyển mùa Advent sạch; `POST /admin/gm/events/reset-overrides` xóa sạch override tạm. | Tầng 1 (`Suite22` kiểm runtime toggle, persist CSV + backup + reload, advent switch `1001 → 0`, reset overrides). | `dev-server` |
| **AC-09** | **Shop Catalog Editor (`12` Tabs + Auto-Fill):** `GET /admin/gm/shop` trả đủ `12` tab cố định (`master/shop.json`) + `ShopCatalog.csv`; `POST /admin/gm/shop/save` tạo/sửa dòng mới (hỗ trợ `icon=0`, `name/kana/desc=""`, `qtExp=-1` serialize thành ô trống `""` trong CSV để auto-fill), chặn `categNo` ngoài `1..12` và trùng `ShopDF`; `POST /admin/gm/shop/delete` xóa sạch; mỗi lần lưu ghi CSV UTF-8 BOM đơn + 2 dòng header + hot-reload ngay. | Tầng 1 (`Suite22` tạo gói hàng tạm với `qtExp=-1` → kiểm ô CSV trống & `/home/shop/com/Info` thấy ngay gói mới + mua thành công → xóa & restore backup). | `dev-server` |
| **AC-10** | **Gacha Banner & Pool Editor + Bảo vệ Tutorial `10000`:** `GET /admin/gm/gacha` trả đủ banner, pool, và `availableBanners` (`banner_gacha_event_tutorial` đánh dấu `servable=true`); `POST /admin/gm/gacha/banner/save` cảnh báo `warnings` nếu `BannerImg` chưa được serve và chặn `400` nếu URL chứa `?` query string; **từ chối `400`** khi cố xóa, tắt, bỏ `TutorialOnly`, hoặc làm rỗng pool của `GachaDF = 10000`; `pool/save` cập nhật đúng trọng số chỉ cho banner mục tiêu. | Tầng 1 (`Suite22` kiểm đủ 4 nhánh bảo vệ `10000`, cảnh báo unserved banner, chặn `?lang=`, và tạo/sửa/xóa banner `29999` + pool). | `dev-server` |
| **AC-11** | **CSV Backup, 20-Backup Rotation, Rollback & Watcher Safety:** Mỗi lệnh ghi CSV tạo backup trong `config/backups/` dạng `<Stem>_yyyyMMdd_HHmmss_fff.csv`, quay vòng giữ `<= 20` file/bảng, không kích hoạt `FileSystemWatcher` reload thừa, và tự động hoàn tác về bản cũ nếu `Reload()` thất bại; `GET /admin/gm/backups` + `POST /admin/gm/backups/restore` khôi phục 1-click và chặn path traversal (`400`). | Tầng 1 (`Suite22` kiểm rotation 22→20, kiểm `ReloadCount` không tăng thêm từ watcher backup, kiểm restore + chặn `../`). | `dev-server` |
| **AC-12** | **WinForms `GmToolForm` UI Nguyên bản, DPI & Không Seam (`A1`, `L1`):** Mở `GmToolForm` từ link `GM Tool` trên `AtelierHeroCanvas` và CLI `--gm-tool` / `--capture-gm-ui <dir>` `--gm-port <port>`: (a) Bố cục **Top Horizontal Atelier Command Ribbon** (6 tab ngang — KHÔNG dùng sidebar dọc kiểu Resleriana); (b) Màu `AtelierPalette` + `TileFlipXY` (`0` vạch đen seam); (c) Không tràn/cắt chữ ở DPI máy thực; (d) `AtelierItemPickerDialog` + `Ctrl+K` Quick Jump hoạt động mượt với icon `64×64` + song ngữ EN+JP; (e) Offline banner hiện sạch khi server tắt và tự kết nối lại khi server bật. | Tầng 2 Desktop UI Capture (`--capture-gm-ui` sinh đủ `gm_01_server.png` .. `gm_08_quickjump.png` + `ui_new_01_main.png` có nút `GM Tool`, kiểm tra trực quan từng PNG!). | `dev-client` |
| **AC-13** | **Tầng 2 Live MuMu E2E — GM Mail + Live Hot-Reload Events / Shop:** Trên DB clone cô lập kết nối MuMu 12 thật: (1) Gửi thư GM chứa `1` Item có `TRT=100104` (*Quality Up Lv.4*) + `1` Wealth (`500 Cole`) → mở Present Box trên MuMu chụp PNG thấy đủ 2 dòng không cắt chữ/không tràn sang `×N`, bấm nhận sạch, đóng Present Box UI Học viện **không kẹt**; (2) Sửa 1 sản phẩm Shop qua `POST /admin/gm/shop/save` (hoặc bật 1 Event qua `POST /admin/gm/events/update`) → mở lại Shop/Home trên MuMu thấy thay đổi **ngay lập tức không cần restart server**, rồi khôi phục bằng `POST /admin/gm/backups/restore` (`AUDIT_EXIT=0`). | Tầng 2 Live MuMu E2E (`ao_e2e.py` + `gm_mumu_proofs/*.png` + `AUDIT_EXIT=0`). | `tester` |
| **AC-14** | **Đóng gói `build_release.py` & `build_patch.py` (`server/gm/gm_icons.zip`), `PatchService.cs` & Clean-Machine Lifecycle:** `build_release.py` và `build_patch.py` đóng gói `config/gm/gm_icons.zip` → **`server/gm/gm_icons.zip`** (tương thích ngược Launcher `v1.0.0..v1.0.3`) và loại trừ tuyệt đối `config/backups/`; `PatchService.cs` thêm `"config/backups/"` vào `HardBlacklistPrefixes` và `"config/gm/"` vào `AllowedPrefixes`; test Clean-Machine giải nén/chạy trong `%TEMP%` sạch → mở Launcher → bấm `GM Tool` click #1 ăn ngay → kiểm đóng `GmToolForm` & `WM_CLOSE` + `Stop-Process -Force` → **`0` tiến trình sót** (gồm server/adb) & xóa được ngay thư mục `%TEMP%` (không khóa handle `gm_icons.zip`). | Tầng 1 dry-run `build_patch.py` / `build_release.py` check + `test_hybrid_updater.py` + Clean-Machine process & file-handle lifecycle test trong `%TEMP%`. | `dev-server` + `tester` |
| **AC-15** | **Hồi quy Toàn hệ thống (`Suite01..Suite21` + `Suite22`):** Không làm hỏng New Game/Tutorial (`30029999`, 3 công thức, 3 ủy thác, Gacha `10000`), Present Box cũ, Shop 12 tab, Event/Advent, Treasure Hunt, Field/Dungeon/Battle, và Localization EN/JP. | Tầng 1 (`dotnet build AOOfflineServer.sln --no-restore` `0W/0E`, full `AOOfflineServer.SmokeTest` **`Suite01..Suite21` + `Suite22`** `FAIL=0, CatchAllCount=0`, `verify_bundle.py`, `build_localization.py --verify`). | `tester` |
| **AC-16** | **An toàn Môi trường, `.gitignore` & Bảo toàn Checksum:** Toàn bộ file bảo vệ (Dev DB active, baseline checkpoint, APK, EN OBB, PC Caches) giữ nguyên SHA-256; `0` đường dẫn ổ đĩa cục bộ trong code/script track Git; `.gitignore` đã thêm `config/backups/` nên không bị track/đóng gói (còn `config/gm/gm_icons.zip` ~4–5 MB được track hợp lệ trong Git). | SHA-256 checksums + `git status` & `.gitignore` audit. | `tester` / `qa` |

---

## Change History
| Ngày | Phiên bản | Trạng thái | Ghi chú |
|---|---|---|---|
| `2027-01-01` | `v1.0` | `Approved` | Hoàn tất GDD kiến trúc & đặc tả kỹ thuật cho **Atelier GM Console** (`D1=A1`, `D2=I1`, `D3=P1`, `D4=L1`), kèm kiểm toán 5+3 nguồn OG (`PresentListItem__Init` `TRT` NRE guard, `UI_Present_Root.prefab` bounds, `Banner/02_Gacha/*` spinner check, `master/shop.json` 12 tabs, `FileSystemWatcher` `config/backups/` exclusion), đầy đủ JSON/SQLite contracts (`22` route `/admin/gm/*`), thiết kế UI WinForms Top Ribbon nguyên bản, và bảng `AC-01..AC-16`. |
| `2027-01-01` | `v1.1` | `Approved` | Áp dụng 7 điểm QA Pre-Dev Sanity Check: (1) map `config/gm/gm_icons.zip` → `server/gm/gm_icons.zip` trong Release/Patch `.zip` để tương thích ngược Launcher `v1.0.0..v1.0.3` + thứ tự resolve `server/gm/` trước `config/gm/` + cập nhật `PatchService.cs` (`HardBlacklistPrefixes`/`AllowedPrefixes`) + loopback guard cho `AdminAccountEndpoints.cs`; (2) đổi `Suite21` → `Suite22` (`Suite22_GmToolStudioAudit.cs`) và `AC-15` thành `Suite01..Suite21 + Suite22`; (3) dùng `Math.Max(++s.NextItemId, maxPresentId + 1)` thay `NextPresentId`; (4) thêm `config/backups/` vào `.gitignore`; (5) đồng bộ số route `22` & định dạng timestamp `_yyyyMMdd_HHmmss_fff.csv`; (6) khóa bảng Disjoint File Ownership (§1.4); (7) khóa Presence Purity trên `GET /admin/gm/accounts/{id}` và serialize `qtExp == -1` thành ô trống `""` trong `ShopCatalog.csv`. |
