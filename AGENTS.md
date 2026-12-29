# PROJECT AOPRIVATESERVER RULES & GUIDELINES

Áp dụng cho toàn bộ Agent chính và Subagent khi làm việc trong workspace `E:\PostGitHub\AOPrivateServer` (kế thừa và bổ sung cho Global Agent Rules).

---

## 1. Đồng bộ Ngữ cảnh Riêng của `AOPrivateServer`
Trước khi phân tích, thêm API, sửa protocol hay chỉnh sửa dữ liệu gameplay:
1. Đọc kỹ [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md) để nắm trạng thái mới nhất của server `.NET 9`, script Frida hook, cấu hình MuMu Player 12 và các cạm bẫy kỹ thuật đã xử lý.
2. Kiểm tra [docs/session_report.md](file:///e:/PostGitHub/AOPrivateServer/docs/session_report.md) và [docs/next_session_plan.md](file:///e:/PostGitHub/AOPrivateServer/docs/next_session_plan.md) để tránh lặp lại lỗi đã fix hoặc làm sai lệch kiến trúc đã chốt.
3. **BẮT BUỘC đối chiếu & cập nhật Roadmap ([docs/feature_roadmap.md](file:///e:/PostGitHub/AOPrivateServer/docs/feature_roadmap.md)):** Đọc trước khi nghiên cứu, lập `/plan` hoặc triển khai bất kỳ giai đoạn/tính năng nào thuộc lộ trình để nắm đúng độ phủ (`✅/🟡/🟠/🔒/❌`), kho asset (`JP + EN OBB + unpack`) và quyết định đã chốt; **và bắt buộc cập nhật lại trạng thái trong file này ngay sau khi hoàn tất & kiểm chứng**.

---

## 2. Nguồn Tư liệu Bắt buộc Đối chiếu (Đa nguồn — Chuẩn OG `v3.15.3`)
Mọi tác vụ phát triển tính năng, thêm endpoint, dựng dữ liệu gameplay/quest/field/battle/alchemy/VFX hoặc sửa lỗi **bắt buộc** đối chiếu chéo từ **2 nhóm nguồn**:

### Nhóm A — 5 Nguồn Dữ liệu & RE Gốc (`v3.15.3`)
1. **Workspace hiện tại (`E:\PostGitHub\AOPrivateServer`)**: Code server (`src\AOOfflineServer\`, `src\AOOfflineServer.Core\`, `src\AOOfflineServer.Launcher\`), hook (`hooks\ao_frida_hook.js`), và `tools\dump_arm64\` (`dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`).
2. **Full JP Export từ AssetRipper (`E:\PostGitHub\LastestAtelierOnlineDataJP\AssetRipperExportFinal`)**: Prefab, scene, script gốc và `ExportedProject\Assets\Resources\tutorialserverdata\`.
3. **Lastest JP (AssetStudio + Raw APK + Phone Cache) & Kho bổ sung EN OBB:**
   - `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches` (`3,946` file cache gốc — **TUYỆT ĐỐI CHỈ ĐỌC, CẤM XÓA/SỬA**).
   - `E:\PostGitHub\LastestAtelierOnlineDataJP\AOFullJPData`, `AssetStudioExport`, APK gốc `E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk`.
   - **Kho EN OBB (`E:\PostGitHub\LastestAtelierOnlineDataJP\com.boltrend.atelieren-1.0.0.6` — TUYỆT ĐỐI CHỈ ĐỌC, đường dẫn cấu hình portable qua `EnObbAssetsPath` trong `appsettings.Local.json`):** Bản Unity `2017.4.30f1` (`33,427` file, khớp `15,638` bundle `version.dat`, đưa độ phủ tổng `JP + Custom + EN + unpack` lên `99.8%` = `19,207/19,249`). Dùng trực tiếp các bundle trung lập ngôn ngữ (`Scene/MapArea` `57/65`, `Dungeon/*` `86/86`, `Game/Gimmick` `37/37`, `Effect/Particle` `224/224`, `townmap_spotdata_01..08`, giọng Nhật `Sound/Vo/ADV` `7,805`); bắt buộc vá chữ EN→JP qua `UnityPy` khi dùng `townmap_map_01..08`, `UI_Field_Title` hoặc `Banner`; có thể đọc đối chiếu bảng EN `Master/*.dat` để kiểm tra chéo tên/nhãn nhưng **TUYỆT ĐỐI KHÔNG** dùng `Master/` hay `ADV/` từ EN thay thế bản JP gốc.
4. **Repo Data Unpack (`E:\PostGitHub\atelier_online_data_unpack`)**: `38` bảng MasterData JSON, `1,496` file ADV script, `73` SpawnList, Voice, BGM, ảnh gốc.
5. **Ghidra RE / Logic Dump (`E:\ProjectAO\GhỉraExport\exportAOJP.c`, `dump.txt`, `part_*.txt`)**: Chân lý cao nhất cho `*Formatter__Serialize/__Deserialize` (key 0-based, kế thừa cha-con), luồng gọi API, enum và công thức gốc.

### Nhóm B — Lịch sử Khui dọc Source Tự Build & Thảo luận Thiết kế
6. **Repo Backup Unity Rebuild (`E:\PostGitHub\AO`)**: ~469 file `.cs` đã khui dọc logic client (`Assets\Scripts\`).
7. **Chat `Project AO Main` (`b548421c-7dad-4de4-8dab-f81b9bc4f0a8`)**: `handoff.md` và `transcript.jsonl` trong `.gemini\antigravity\brain\b548421c-7dad-4de4-8dab-f81b9bc4f0a8\`.
8. **Chat `Trợ lý` (`77fc9913-7b90-4a04-a511-8695cb9cf48a`)**: `session_summary.md` và `transcript.jsonl` trong `.gemini\antigravity\brain\77fc9913-7b90-4a04-a511-8695cb9cf48a\`.

*(Dùng `.agents/skills/ao-og-research/scripts/re_lookup.py` thay vì tìm kiếm rời rạc nhiều lượt gây tốn context.)*

---

## 3. Tự động Kích hoạt Workspace Skills theo Ngữ cảnh (BẮT BUỘC — Không Chờ User Gọi)
Tất cả Main Agent và Subagent **PHẢI tự động đọc và tuân thủ** `SKILL.md` tương ứng ngay khi tác vụ chạm đúng ngữ cảnh, không cần user nhắc tên skill:

| Ngữ cảnh công việc | Skill bắt buộc đọc & áp dụng |
|---|---|
| Nghiên cứu cốt truyện (Ch.2+), quest, drop pool, nhân vật, công thức, cấu trúc MessagePack, hoặc điều tra lỗi khác OG trên client | **[ao-og-research](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-og-research/SKILL.md)** |
| Sửa/thêm code server `.NET 9` hoặc bảng config (`Config/`, `Endpoints/`, `Game/`, `Protocol/`, `Storage/`, `config/`) | **[ao-server-implement](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/SKILL.md)** |
| Chỉnh sửa/build `CustomBundles` (`scripts/build_tutorial_bundles.py`, `00_Field_Title`, `fx_aura_*`, ADV, SpawnList, MapArea, Voice, BGM, Icon) | **[ao-bundle-builder](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-bundle-builder/SKILL.md)** |
| Chạy/kiểm thử thực tế trên giả lập MuMu Player 12, ADB, Frida hook hoặc nghiệm thu UI/hiệu ứng | **[ao-mumu-e2e-test](file:///e:/PostGitHub/AOPrivateServer/.agents/skills/ao-mumu-e2e-test/SKILL.md)** |

---

## 4. Nguyên tắc Thực thi Chuẩn OG, Kiến trúc Modular & Kiểm chứng 2 Tầng
1. **Đúng 100% Schema MessagePack 0-based:** Đối chiếu 1:1 với `dump.cs` và `*Formatter` trong `exportAOJP.c` (lớp cha trước lớp con, các collection/string non-null bắt buộc như `PartyMember.ROLE`, `UserInfo.URL = ""`, `CD_V` dài `9`, `CD_V` nullable trong request).
2. **Dữ liệu & Trang phục Tân thủ Chuẩn OG:**
   - **Trang phục khởi đầu New Game:** Nhân vật chính (cả Nam `GEN=1` và Nữ `GEN=2`) trước khi nhận đồng phục học viện **mặc đồ tân thủ `30029999`** (áo thun nâu + quần short), **không** mặc sẵn đồng phục học viện `30020001`/`30020002` lúc vừa tạo nhân vật; đồng phục học viện nhận theo tiến độ Học viện/Giả kim.
   - Mọi item, quái, chỉ số, quest, pool nhặt/rương, tỷ lệ wave đều lấy chuẩn từ MasterData / `atelier_online_data_unpack` / `tutorialserverdata`.
3. **Kiến trúc Modular (Cấm phình to file trung tâm):**
   - Route đặt theo từng mảng trong `src\AOOfflineServer\Endpoints\*Endpoints.cs` (`Program.cs` chỉ gọi `AoServerApp.Build(args)`, dùng `AoEndpointExtensions`).
   - Kiến trúc phân tầng không chu trình (`Layer 0–4`): `AOOfflineServer.Core` (Crypto/Paths/LocalizationCodec/SQLite WAL Repository), Layer 0 (`PlayerStateModels`, `IMasterDataRepository`, `PlayerStateStore` per-player lock + hooks), Layer 1–3 (`src\AOOfflineServer\Game\Services\*Service.cs` — `16` Domain Services), và Layer 4 (`PlayerStateService.cs` Facade).
4. **Kiến trúc Data-Driven CSV Config & Enum C# (Cấm hardcode data mới vào C#):**
   - Mọi mở rộng nội dung trên hệ thống sẵn có (map/Area 2+, pool nhặt/quái, quest, companion, shop, gacha...) **bắt buộc** thêm/sửa trực tiếp trong `config/table/*.csv` (`UTF-8 with BOM`, dấu `,`, `2` dòng header gồm key máy + giải thích tiếng Việt, cột đầu `//` để ẩn dòng).
   - Mọi tính năng mới có dữ liệu cấu hình phải cập nhật **đồng bộ cả Source và Config**: định nghĩa enum C# trong `src\AOOfflineServer\Config\GameConfigEnums.cs`, thêm model/loader vào `GameConfigModels.cs` & `GameConfigStore.cs` (tự động compile `config/compiled/game_config.json` & hỗ trợ hot-reload), tạo/cập nhật `.csv` tương ứng trong `config/table/` + `EnumReference.csv` + `config/README.md`.
   - Override MasterData đồng bộ xuống Client APK đi qua `config/master_override/*.csv` + `scripts\sync_master_csv.py`.
5. **Đường dẫn Portable (Cấm hardcode ổ đĩa trong file track Git):**
   - Tuyệt đối không hardcode đường dẫn ổ đĩa máy cục bộ (`C:\...`, `D:\...`, `E:\...`) trong mã nguồn `src\`, `tests\`, `appsettings.json`, hoặc các script runtime/launcher/hook đưa lên Git.
   - Luôn dùng đường dẫn tương đối kết hợp `AoPathResolver.cs`, `appsettings.json` (portable) + `appsettings.Local.json` (gitignored, tham khảo `appsettings.Local.example.json`) hoặc biến môi trường.
6. **Kim tự tháp Kiểm chứng 2 Tầng:**
   - **Tầng 1 (Bắt buộc sau mọi sửa code/bundle, <5 giây):**
     - Code C#: `dotnet build AOOfflineServer.sln --no-restore` (`0` Warning/Error) và `dotnet run --project tests\AOOfflineServer.SmokeTest\AOOfflineServer.SmokeTest.csproj --no-build` (PASS 100%, `CatchAllCount == 0`, chia module tại `Suites\Suite01..Suite20`).
     - AssetBundles: `python scripts\build_tutorial_bundles.py --only <group>` và `python .agents\skills\ao-bundle-builder\scripts\verify_bundle.py --manifest --check-known`.
   - **Tầng 2 (MuMu 12 Live E2E — chỉ chạy khi cần verify client Unity/UI/VFX):**
     - Bắt buộc dùng `scripts\ao_e2e.py` + DB Checkpoint (`tests\checkpoints\`) + `wait-api` / `battle-auto` / `audit`; **cấm** lặp tap/chụp ảnh mù tốn turn.
     - Nếu ủy quyền qua **PRD Online Game Studio**, dùng `prd-online-gd` (**Gemini Neon**, thiết kế/soi 5+3 nguồn OG & viết GDD `AC-xx`), `prd-online-tester` (**Gemini Helium**, chỉ đọc + chạy test theo `AC-xx`), và `prd-online-qa` (**Gemini Neon**, chỉ đọc + đối chiếu chéo `GDD ↔ Diff ↔ Evidence`) theo plugin `prd-online-game-studio`.
   - **5 Cổng Chất Lượng Bắt Buộc (rút kinh nghiệm §17–§46):**
     1. *Pre-Code OG & NGUI Buffer:* Kiểm caller (`null` vs `[]`), giới hạn ô `UILabel` (`Menu_Title` 12 ô), URL cache không query (`?lang=`) và quirk APK trước khi sửa.
     2. *Composite-Key & Sibling-Branch Audit:* Cấm map theo `row_idx`/blind ID khi có khóa ghép hoặc ID âm; sửa 1 nhánh phải rà đủ mọi nhánh cùng họ (Field ↔ Dungeon, Spot ↔ Gimmick, `build_release.py` ↔ `build_patch.py`, JP ↔ EN).
     3. *Relaunch #2 & Cache Persistence:* Thay đổi chạm APK/Title/`PlayerPrefs`/Banner/Bundle bắt buộc test cả lần mở thứ 2 giữ nguyên cache/prefs.
     4. *Clean-Machine, Real Patch & Process Lifecycle:* Release Launcher/Server *và mọi gói Patch `.zip`* phải giải nén bản nền sang `%TEMP%` sạch → nạp thử chính file `.zip` thật → click #1 ăn ngay → không lỗi DPI/seam → kiểm server sau vá → `WM_CLOSE` & `Stop-Process -Force` → `0` tiến trình sót (gồm `adb.exe` nội bộ) & xóa thư mục được ngay.
     5. *Exhaustive Real-World Verification & Honest Reporting:* Bắt buộc kiểm thử thực tế đến bến mọi luồng chạy được trong giới hạn môi trường hiện tại (**đúng thao tác UI user báo lỗi**, kèm Relaunch #2 & Clean-Machine). Cấm dùng mục **"Phạm vi chưa kiểm / Giới hạn test"** để né test khả thi — chỉ ghi các mục bị chặn thật, bị cấm bởi rule an toàn, thiếu phần cứng, hoặc user chủ động hoãn.
   - **Kiểm thử Chéo Tính năng Liên quan (Mandatory Adjacent / Cross-Feature Verification):** Sau mỗi tính năng mới hoặc bản vá lỗi, **bắt buộc** kiểm tra không chỉ tính năng chính mà cả **toàn bộ các tính năng liên quan/lân cận** chịu tác động (ví dụ: Shop/Hộp quà/Túi đồ-Container/Bảng Nhiệm vụ/Tân thủ/Chuyển cảnh Học viện ↔ Field ↔ Làng ↔ Dungeon/Âm thanh-Voice) ở **cả Tầng 1 (`SmokeTest`) lẫn Tầng 2 (MuMu Live E2E)** trước khi báo cáo hoàn tất.
7. **An toàn môi trường & Git:** Không xóa/sửa kho `Caches` PC (`3,946` file) và **kho EN OBB (`com.boltrend.atelieren-1.0.0.6`, `33,427` file)**, không làm mất save active của user mà chưa backup; không `git add` file cục bộ/tự sinh (`appsettings.Local.json`, `config/compiled/`, `launcher_settings.json`, `*.db`); không `git commit` / `git push` trừ khi user yêu cầu.
8. **Kiểm toán Tác động Chéo & Chống Thoái lui Hệ thống (Mandatory Cross-System Regression Audit):**
   - Trước và sau khi sửa bất kỳ luồng dùng chung nào (Quest, Recipe, Inventory, Tutorial, AssetBundles/`version.dat`), **bắt buộc** đối chiếu xem thay đổi có làm hỏng:
     (a) **New Game & Tutorial:** Giữ nguyên `3` công thức tân thủ (`10350001`, `10490001`, `20090001`), `3` ủy thác đầu (`300001001..003`), trang phục tân thủ `30029999`, party `1` người chơi, khay vật phẩm trận `LIM=2` rỗng;
     (b) **Auto-Migrate Save Cũ:** `GetOrLoadLocked` / `Reconcile*` dọn hoặc mở khóa save cũ an toàn mà không làm mất tiến độ hiện có;
     (c) **Ràng buộc UI Client & Bundle:** Không bỏ sót voice ADV (`SQ_*`/`CQ_*`) của các quest đang/sắp chạy khỏi `version.dat`, và ẩn/mở đúng quy tắc hiển thị chương/ổ khóa của `QuestMainListView`/`QuestListView`;
     (d) **Tính năng Lân cận (Adjacent Features):** Liệt kê rõ và kiểm chứng thực tế mọi tính năng giao tiếp trực tiếp với phần vừa sửa (ví dụ: sửa Shop → kiểm tra thêm Túi đồ/Hộp quà/Giới hạn mua/Đồ cũ không bị ghi đè ID; sửa Dungeon → kiểm tra thêm Field/Làng/Trận đấu/Drop/Khóa tầng `DTY`/WayPoint/Quest `DUN`/`ARA`/`ENM`).
   - Mọi sửa đổi hệ thống dùng chung **bắt buộc** giữ/bổ sung assertion hồi quy trong `AOOfflineServer.SmokeTest`.
9. **Minh Bạch Nguồn Dữ Liệu OG & Cấm Bịa Data Server-Only (Mandatory No-Fabrication & OG Quirk Policy):**
   - **Tuyệt đối không tự bịa, đoán mò hoặc gắn nhãn "chuẩn OG"** cho bất kỳ dữ liệu/công thức/hằng số nào không tồn tại trong 5+3 nguồn đối chiếu (ví dụ: cấp độ quái từng spot trên map, pool drop ẩn, tỉ lệ RNG, đường cong EXP/phí từng server cũ đã đóng).
   - Trong mọi bản kế hoạch (`/plan`) và báo cáo nghiên cứu, **bắt buộc phân tách rõ 2 mục**:
     1. **`[Xác minh OG]`**: Các dữ liệu/logic đọc trực tiếp từ `exportAOJP.c`, `dump.cs`, `master/*.json`, `SpawnList`, `version.dat`, hoặc video/tư liệu OG xác thực (ghi rõ nguồn).
     2. **`[Thiếu Data OG / Server-Only]`**: Các phần chỉ tồn tại trên server gốc đã đóng hoặc không có trong bộ unpack; trình bày rõ **thiếu gì**, **bằng chứng liên quan đang có**, **2–3 phương án đề xuất** (ưu tiên tham số hóa qua CSV `config/table/*.csv`), và **chờ người dùng chốt** trước khi code.
   - **Xác minh Quirk APK gốc trước khi vá:** Khi người dùng báo một hiện tượng bất thường trên client (UI màu chữ, điều kiện giới tính, nhãn `未開放`...), phải kiểm tra `exportAOJP.c` & `master/*.json` trước. Nếu là hành vi/bug có sẵn của APK gốc, báo cáo bằng chứng cụ thể và hỏi người dùng muốn giữ chuẩn OG hay can thiệp patch thay vì tự ý sửa/hook.

---

## 5. Bản đồ Phân công PRD Online Game Studio cho `AOPrivateServer`
Kích hoạt qua plugin global **`PRD Online Game Studio`** (`/prd-online-studio`, `v2.0.0`, tự động nhắc qua hook `SessionStart`). **Main Agent = PM**; cấm tạo thêm subagent ngoài 7 vai trò cố định dưới đây:

| Vai trò (`TypeName`) | Phạm vi sở hữu file trong `AOPrivateServer` |
|---|---|
| **PM (Main Agent)** | Giao tiếp user, `HANDOFF.md`, `docs/feature_roadmap.md`, `docs/session_report.md`, điều phối & chốt `[Thiếu Data OG]` |
| `prd-online-gd` *(docs only)* | Chạy `re_lookup.py`, kiểm 5+3 nguồn JP/EN OBB, thiết kế hệ thống/CSV, kiểm Quirk APK & lập **GDD / Spec + `AC-xx`** tại `docs/gdd/*.md` *(cấm sửa code/CSV/bundle/DB)* |
| `prd-online-dev-server` | `src/AOOfflineServer/`, `src/AOOfflineServer.Core/`, `config/table/*.csv`, `config/master_override/*.csv`, `src/AOOfflineServer.Launcher/{Services,Models,Program.cs}`, `scripts/{build_release,build_patch,sync_master_csv}.py`, `tests/` |
| `prd-online-dev-client` | Phân tích `exportAOJP.c` / `dump.cs` / `AO/Assets/Scripts`, `hooks/ao_frida_hook.js`, `scripts/build_patched_apk.py`, `localization/Localization.csv`, `scripts/build_localization.py`, `UI_Field_Title` labels/layout, `townmap_map_*` framing/labels, `src/AOOfflineServer.Launcher/{MainForm*.cs,Controls/,Theme/,*Dialog.cs}` *(gồm `AtelierHeroCanvas.cs` & GDI+)*, và **Audio (`Sound/Vo/ADV/*`, `BGM`, `SE`, `--only voice,bgm` theo `TA-2`)** |
| `prd-online-artist` | **CHỈ UI art asset tĩnh & texture:** `Game/UI/*` textures, `Banner/*`, `Icon/*`, ảnh nền/splash `UI_Field_Title` artwork, `src/AOOfflineServer.Launcher/Assets/*`, nhóm `--only icon,chara_icon,texture,still` *(không sửa C#/GDI+/layout; ngủ 0 tốn token khi không tạo/sửa art)* |
| `prd-online-tech-artist` | **Technical Artist (`TA-2`):** `Effect/Particle`, `fx_aura_*`, VFX shaders/materials, kỹ thuật UnityPy FX bundle (`--only fx`) *(ngủ 0 tốn token khi không đụng VFX/shader)* |
| `prd-online-tester` *(read-only)* | Chạy `dotnet build`, `SmokeTest`, `verify_bundle.py`, `build_localization.py --verify`, `test_hybrid_updater.py`, `ao_e2e.py`, Relaunch #2, Clean-Machine release & Real Patch `.zip` bám theo `AC-xx` trong GDD |
| `prd-online-qa` *(read-only)* | Thẩm định đối chiếu **`GDD ↔ Diff ↔ Bằng chứng Tester`** (PNG/logs/CSV/UI); chỉ spot-check OG khi bằng chứng mâu thuẫn GDD |
