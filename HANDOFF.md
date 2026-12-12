# HANDOFF — Atelier Online JP v3.15.3 (`jp.nhnpa.SJAO`) APK Hook + Local Private Server

> **Cập nhật lúc:** 2026-12-12 23:55 (+07:00)  
> **Trạng thái hiện tại:** **HOÀN TẤT 100% GÓI 1 + GÓI 2 + GÓI 3 (Nâng cấp Kiến trúc Modular, 4 Workspace Skills + Hooks Tự động, và Hệ thống Kiểm thử Tự động 2 Tầng)** sau khi đã hoàn thiện 6 hạng mục `Test_AO_3` và push commit `fd77cd1` lên `origin/Develop`.
> - **Môi trường an toàn:** Zero tiến trình `AOPrivateServer` đang chạy; kho PC `Caches` nguyên vẹn (`3,946` file + thư mục `Debug`, **CẤM xóa/sửa** — đã bảo vệ bằng hook `ao-caches-guard`); save active [ao_private.db](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/bin/Debug/net9.0/data/ao_private.db) nguyên vẹn (`AO772184`, `ムース`, `gender=2`).
> - **Git Status:** Các thay đổi Gói 1 + 2 + 3 đang ở working tree (`.gitignore`, `AGENTS.md`, `AOPrivateServer.sln`, `.agents/`, `scripts/ao_e2e.py`, `scripts/build_tutorial_bundles.py`, `src/AOPrivateServer/AoServerApp.cs`, `src/AOPrivateServer/Program.cs`, `src/AOPrivateServer/Endpoints/*`, `src/AOPrivateServer/Game/PlayerStateService*.cs`, `tests/AOPrivateServer.SmokeTest/`, `HANDOFF.md`, `docs/session_report.md`). **Chưa `git commit` / `git push` theo đúng ràng buộc.**
> - **Tài liệu liên quan:** [docs/session_report.md](file:///E:/PostGitHub/AOPrivateServer/docs/session_report.md) | [docs/next_session_plan.md](file:///E:/PostGitHub/AOPrivateServer/docs/next_session_plan.md) | [AGENTS.md](file:///E:/PostGitHub/AOPrivateServer/AGENTS.md)

---

## 1. Hệ thống Tự động hóa & Quy trình Làm việc Mới (Gói 1 + 2 + 3)

### A. Tách Module Server `.NET 9` (Gói 3 — Giữ nguyên 100% 241/241 route)
- **`src/AOPrivateServer/AoServerApp.cs` + `Program.cs` (5 dòng):** Cho phép boot server in-process (`listenUrlOverride: "http://127.0.0.1:0"`, `skipAssetStoreInit`, `AOServer:VerboseLogging`) mà không ảnh hưởng chạy thực tế.
- **`src/AOPrivateServer/Endpoints/` (`6` file):** `AoEndpointContext.cs` (bộ đếm atomic `CatchAllCount` xuất trên `/health`), `AuthAndHomeEndpoints.cs`, `FieldAndDungeonEndpoints.cs`, `BattleEndpoints.cs`, `AlchemyAndShopEndpoints.cs`, `QuestAndPartyEndpoints.cs`.
- **`src/AOPrivateServer/Game/PlayerStateService.*.cs` (`6` partial file):** Core (`829` dòng), `.Field.cs` (`914` dòng), `.Battle.cs` (`525` dòng), `.AlchemyAndShop.cs` (`482` dòng), `.Quest.cs` (`319` dòng), `.Equipment.cs` (`551` dòng).

### B. Hệ thống Kiểm thử Tự động 2 Tầng (Gói 2)
1. **Tầng 1 — `.NET 9` Protocol & State SmokeTest (`<2s`, không cần MuMu):**
   - Chạy: `dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build` (`44/44 PASS` trong `~1.5s`, `CatchAllCount == 0`).
   - Phủ toàn bộ Title Auth → CharaCreate (cả `GEN=1` và `GEN=2`, `30029999`) → Area 99 solo → Alchemy (gồm `10510001` `妖精の粉`) / Shop / Gacha / Quest / Present → Equipment (`着がえ` Main/Sub/Recommend/Fav `0/1/2`/Visual `CD_V`) → Area 1 unbuffed (`10..34`) vs buffed (`40..72`) → Multi-enemy wave (`1..3`, `DR` in `{0,1,3}`) → `BattleFinish` drops/EXP/AET.
   - Sinh checkpoint DB: `dotnet run --project tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build -- --generate-checkpoints tests\checkpoints` (tạo `00_fresh_newgame.db`, `01_field_tutorial_area99.db`, `02_post_ch1_albus.db`, `03_female_newgame.db`).
2. **Tầng 2 — Unified MuMu E2E Runner ([scripts/ao_e2e.py](file:///E:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py)):**
   - Thay thế toàn bộ script lẻ: hỗ trợ `checkpoints`, `start --checkpoint <name>` (tự backup save active `.pre_e2e.bak`, nối ADB/Frida/logcat/server), `wait-api <regex>`, `battle-auto` (bấm chiêu 0.35s tới khi có `[RESP] BattleFinish`), `cap`/`tap`/`swipe`, `audit` (`0 [CATCH-ALL] / 0 5xx / 0 Unity Exception`), `stop --restore-db`, và `run <scenario>` (`smoke_login`, `equipment_check`, `newgame_splash`, `albus_battle`).

### C. Workspace Rules, Auto-Skill Hooks, 4 Skills Chuyên môn & `--only` Bundle Builder (Gói 1)
- **Đính chính & nâng cấp [AGENTS.md](file:///E:/PostGitHub/AOPrivateServer/AGENTS.md):** Sửa quy tắc đồ tân thủ (`30029999` mặc lúc New Game cả Nam/Nữ trước khi vào Học viện; `30020001`/`30020002` nhận ở Học viện), bổ sung Bảng Tự động Kích hoạt 4 Skills và Kim tự tháp Kiểm chứng 2 Tầng.
- **Auto-Skill Router & Caches Guard ([.agents/hooks.json](file:///E:/PostGitHub/AOPrivateServer/.agents/hooks.json) + [.agents/hooks/ao_hook.py](file:///E:/PostGitHub/AOPrivateServer/.agents/hooks/ao_hook.py)):**
  - `PreInvocation` (`invocationNum == 0` để tránh lặp): tự động phân tích câu lệnh user và tiêm nhắc đọc đúng `SKILL.md` theo ngữ cảnh.
  - `PreToolUse` (`run_command`): chặn cứng mọi lệnh phá hủy nhắm vào `jp.nhnpa.SJAO/files/Caches`.
- **4 Skills trong `.agents/skills/`:**
  1. `ao-og-research` (+ [scripts/re_lookup.py](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-og-research/scripts/re_lookup.py)): Tra nhanh `dump.cs` (`class`), `exportAOJP.c` (`formatter`), `callers`, `master`, `adv`, `tuto-sample` và lập Spec Contract chống NRE.
  2. `ao-server-implement` (+ [references/protocol_pitfalls.md](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md)): Chuẩn module hóa & checklist cạm bẫy v3.15.3.
  3. `ao-mumu-e2e-test` (+ [references/mumu_coords.md](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-mumu-e2e-test/references/mumu_coords.md)): Quy trình chạy MuMu 12 không lặp tay mù + tiêu chuẩn QA model `Gemini 4 Hydrogen (Low)`.
  4. `ao-bundle-builder` (+ [scripts/verify_bundle.py](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-bundle-builder/scripts/verify_bundle.py)): Build chọn lọc `--only` (`~2s` thay vì `57s`, gộp giữ nguyên `5,069` entries trong `custom_manifest.json`, lấy fallback `CustomBundles/version_list_base.json`) và assert UnityPy `--manifest --check-known`.

---

## 2. Nguồn Tư liệu Gốc (`v3.15.3`)
1. `E:\PostGitHub\AOPrivateServer` (`tools\dump_arm64\`: `dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`)
2. `E:\PostGitHub\LastestAtelierOnlineDataJP\AssetRipperExportFinal` (`ExportedProject\Assets\Resources\tutorialserverdata\`)
3. `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches` (`3,946` file — **READ-ONLY**), `AOFullJPData`, `AssetStudioExport`, `E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk`
4. `E:\PostGitHub\atelier_online_data_unpack` (MasterData JSON, ADV, SpawnList, Voice, BGM, ảnh)
5. `E:\ProjectAO\GhỉraExport\exportAOJP.c` (`148 MB` logic IL2CPP + `*Formatter`) & `dump.txt`
*(Tham khảo C# rebuild: `e:\PostGitHub\AO`)*
