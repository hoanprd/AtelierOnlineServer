# Báo cáo Nghiệm thu Phiên Làm việc — Gói 1 + Gói 2 + Gói 3 (2026-12-12)

> **Cập nhật lúc:** 2026-12-12 23:55 (+07:00)  
> **Trạng thái:** **HOÀN TẤT 100% GÓI 1, GÓI 2, GÓI 3** theo định hướng nâng cấp quy trình làm việc (Rules + Auto-Skill Hooks + 4 Workspace Skills + Incremental Bundle Builder + Kiểm thử 2 tầng + Tách module Server `.NET 9`).

---

## 1. Hạng mục Đã Triển khai

### A. Gói 3 — Tách Module Server `.NET 9` (0 Thay đổi Hành vi Gameplay)
- **Tách [PlayerStateService.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs) (`3,561` dòng / `144 KB`) thành 6 file `partial class`:**
  - `PlayerStateService.cs` (`829` dòng — Core, MasterData loaders, lifecycle, basic getters)
  - `PlayerStateService.Field.cs` (`914` dòng — Room, Field, Gather RNG, Tool durability, Gate, Inventory ops, Dungeon & Village)
  - `PlayerStateService.Battle.cs` (`525` dòng — Multi-enemy wave RNG, Chest tiers `DR=0/1/3`, Species drop pools, EXP/AET)
  - `PlayerStateService.AlchemyAndShop.cs` (`482` dòng — Alchemy, Forge, Overwrite, Respire, Gacha, Shop)
  - `PlayerStateService.Quest.cs` (`319` dòng — Quest, Story companion recruit map, Ch.1->Ch.2 reward/unlock, Presents, Profile/Heal)
  - `PlayerStateService.Equipment.cs` (`551` dòng — Party Item/Member & Character Equipment Main/Sub/Recommend/Fav/Visual)
- **Tách [Program.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Program.cs) (`2,435` dòng / `105 KB`) thành `AoServerApp.cs` + `Endpoints/*.cs`:**
  - [AoServerApp.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/AoServerApp.cs) + [Program.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Program.cs) (5 dòng bootstrap), hỗ trợ `listenUrlOverride`, `skipAssetStoreInit`, `AOServer:VerboseLogging`.
  - [Endpoints/AoEndpointContext.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Endpoints/AoEndpointContext.cs) + 5 file route (`AuthAndHomeEndpoints`, `FieldAndDungeonEndpoints`, `BattleEndpoints`, `AlchemyAndShopEndpoints`, `QuestAndPartyEndpoints`) với **241/241** route khớp tuyệt đối.

### B. Gói 2 — Hệ thống Kiểm thử Tự động 2 Tầng
1. **Tầng 1 — [tests/AOPrivateServer.SmokeTest/Program.cs](file:///E:/PostGitHub/AOPrivateServer/tests/AOPrivateServer.SmokeTest/Program.cs):**
   - Kiểm thử In-Process bằng HTTP Multipart + MessagePack thật qua `AoServerApp.Build` (`listenUrlOverride: "http://127.0.0.1:0"`), không phụ thuộc giả lập, chạy **44 checks trong ~1.4–1.7 giây** (`PASS=44, FAIL=0, CatchAllCount=0`):
     - Starter invariants cho cả **Nam (`GEN=1`) & Nữ (`GEN=2`)**: `MMB.Count=1`, `ROLE.ROLETYPE=1`, `CD_V[9]`, `MANU.LIM=2` rỗng, áo tân thủ `30029999`.
     - Title Auth, CharaCreate, Tutorial Area 99 solo, Alchemy (kể cả `10510001` `妖精の粉`), Shop, Gacha, Quest, Present.
     - Equipment (`着がえ` Main/Sub/Recommend/Fav `0/1/2` lowercase + PascalCase/Visual `CD_V` split).
     - Area 1 enter (`100001001 STT=4`, `100002001 STT=2`), Gather unbuffed (`10..34`) vs Fairy Powder `item/Sprinkle` buffed (`40..72`), Starter battle `BT=12001` solo `1` vs wave RNG `1..3` (`DR` in `{0,1,3}`) & `BattleFinish` drops.
   - Chế độ `--generate-checkpoints`: sinh 4 DB sạch (`00_fresh_newgame.db`, `01_field_tutorial_area99.db`, `02_post_ch1_albus.db`, `03_female_newgame.db`) trong `tests/checkpoints/`.
2. **Tầng 2 — [scripts/ao_e2e.py](file:///E:/PostGitHub/AOPrivateServer/scripts/ao_e2e.py):**
   - Đọc `launcher_settings.json`, tự backup DB active (`.pre_e2e.bak`) trước khi nạp checkpoint, chạy Server + Frida + Logcat, đồng bộ `wait-api` theo log server, auto-battle `battle-auto` 0.35s tránh timeout ATB, `cap`/`tap`/`swipe` (`y >= 150`), `audit`, và `stop --restore-db`.

### C. Gói 1 — Nâng cấp Rules, Auto-Skill Hooks, 4 Workspace Skills & `--only` Bundle Builder
- **[scripts/build_tutorial_bundles.py](file:///E:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py):** Bổ sung `--only <groups>` + `version_list_base.json` trong `CustomBundles/`, rút ngắn thời gian build 1–2 nhóm (`--only field_title,fx`) từ `~57s` xuống **`~2.0s`** mà vẫn bảo toàn toàn bộ `5,069` entries trong `custom_manifest.json`.
- **[AGENTS.md](file:///E:/PostGitHub/AOPrivateServer/AGENTS.md):** Đính chính quy tắc trang phục tân thủ (`30029999` vs `30020001`/`30020002`), bổ sung Ma trận Tự động Kích hoạt 4 Skills, quy tắc Kim tự tháp Kiểm chứng 2 tầng & Modular Code.
- **[.agents/hooks.json](file:///E:/PostGitHub/AOPrivateServer/.agents/hooks.json) & [.agents/hooks/ao_hook.py](file:///E:/PostGitHub/AOPrivateServer/.agents/hooks/ao_hook.py):**
  - `PreInvocation` (`invocationNum == 0`): tự động tiêm chỉ dẫn kích hoạt đúng skill trong 4 skill theo từ khóa ngữ cảnh.
  - `PreToolUse` (`run_command`): chặn mọi lệnh xóa/di chuyển/ghi đè vào `jp.nhnpa.SJAO/files/Caches`.
- **4 Workspace Skills trong `.agents/skills/`:**
  - [ao-og-research](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-og-research/SKILL.md) + [re_lookup.py](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-og-research/scripts/re_lookup.py)
  - [ao-server-implement](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/SKILL.md) + [protocol_pitfalls.md](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-server-implement/references/protocol_pitfalls.md)
  - [ao-mumu-e2e-test](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-mumu-e2e-test/SKILL.md) + [mumu_coords.md](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-mumu-e2e-test/references/mumu_coords.md)
  - [ao-bundle-builder](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-bundle-builder/SKILL.md) + [verify_bundle.py](file:///E:/PostGitHub/AOPrivateServer/.agents/skills/ao-bundle-builder/scripts/verify_bundle.py)
- **[.gitignore](file:///E:/PostGitHub/AOPrivateServer/.gitignore):** Thêm `tests/checkpoints/` và `tests/e2e_run/`.

---

## 2. Lỗi Phát hiện & Đã Sửa Trong Phiên
1. **Lỗi tìm hàm Ghidra trong `re_lookup.py formatter`:** Trong `exportAOJP.c`, header hàm `Formatter__Serialize` xuống dòng trước dấu `(`, khiến điều kiện `"(" in line` ban đầu khớp nhầm `___ctor`. Đã sửa thành khớp `Formatter__(Serialize|Deserialize)\b` và loại trừ prototype `;`.
2. **Đường dẫn Unicode `E:\ProjectAO\GhỉraExport`:** Đã dùng `Path(r"E:\ProjectAO\Gh" + "\u1ec9raExport")` trong `re_lookup.py` để an toàn tuyệt đối trước codepage Windows PowerShell.
3. **2 assert sai đường dẫn/node trong `verify_bundle.py --check-known`:** Đường dẫn thật trong manifest là `Scene/MapArea/maparea_99_001` (không phải `Game/Field/...`) và gradient chống lóa của `fx_aura_0001` nằm tại `ColorModule.gradient.maxGradient` (chứ không phải `InitialModule.startColor`). Đã sửa và nghiệm thu `100% PASS`.
