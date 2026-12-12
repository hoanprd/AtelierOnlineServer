# HANDOFF — Atelier Online JP v3.15.3 (`jp.nhnpa.SJAO`) APK Hook + Local Private Server

> **Cập nhật lúc:** 2026-12-12 23:25 (+07:00)  
> **Trạng thái hiện tại:** **HOÀN TẤT 100% NGHIỆM THU LIVE 6 HẠNG MỤC SỬA LỖI TỪ `Test_AO_3` (TEST A + TEST B)** trên MuMu Player 12 (`jp.nhnpa.SJAO` v3.15.3): Trang bị nhân vật (`着がえ` đầy đủ Main/Sub/おまかせ/お気に入り/見た目), RNG wave nhiều quái, RNG rơi rương theo từng quái (`DR=0/1/3`), RNG nhặt đồ theo spot/chất lượng chưa buff & buff, cảnh Splash Học viện (`00_Field_Title`) và Aura Sói Tutorial (`fx_aura_0001`).  
> - **Môi trường đã đóng sạch:** Zero tiến trình nền `AOPrivateServer` / `run_frida_poc.py`, `jp.nhnpa.SJAO` đã `am force-stop`, đã chạy `adb kill-server`. Kho PC `Caches` nguyên vẹn (`3,946` file), MuMu `Caches` không bị đụng chạm.  
> - **Save DB hiện tại ([ao_private.db](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/bin/Debug/net9.0/data/ao_private.db), `49,152 B` — khôi phục từ `ao_private_post_testA.db`):** Nhân vật Nam `ムース` (`AO772184`, `gender=2`, `Lv1`, `EXP=70`), Cole `10,100`, Ether `3,490`, Call `5`, `EQU` (`WR=22`, `BD=23`), `SubEquips` `4` slot (`9`, `1015`, `10`, `1018`), `RCK=50`, `Gates.LIST=[{DF: 1, NA: "ルフナ前"}]`, `Quests` (`100001001 STT=4`, `300001003 STT=4`, `100002001 STT=2`), `player_tutorials=[1, 5, 16, 17, 18, 19, 20, 24, 25, 26, 29, 39, 44, 46, 48]`.  
> - **Git Status:** Các file nguồn/tài liệu đã cập nhật trên working tree (gồm `HANDOFF.md`, `docs/session_report.md`, `docs/next_session_plan.md`, `scripts/build_tutorial_bundles.py`, `src/AOPrivateServer/Program.cs`, `src/AOPrivateServer/Game/StarterStateBuilder.cs`, `src/AOPrivateServer/Game/PlayerStateService.cs`, `src/AOPrivateServer/Protocol/TutorialAndFieldModels.cs`, ảnh chứng cứ `docs/screenshots/*` và `CustomBundles/`). **Chưa `git commit` / `git push` theo đúng ràng buộc.**  
> - **Tài liệu liên quan:** [docs/session_report.md](file:///E:/PostGitHub/AOPrivateServer/docs/session_report.md) | [docs/next_session_plan.md](file:///E:/PostGitHub/AOPrivateServer/docs/next_session_plan.md) | Artifact báo cáo phiên (`session_report.md`).

---

## 1. Kiến trúc & 5 Nguồn Tư liệu Chuẩn OG (`v3.15.3`)

1. **Workspace Private Server:** `E:\PostGitHub\AOPrivateServer` (`tools\dump_arm64\`: `dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`).
2. **Full JP Export (AssetRipper):** `E:\PostGitHub\LastestAtelierOnlineDataJP\AssetRipperExportFinal` (`ExportedProject\Assets\Resources\tutorialserverdata\`).
3. **Lastest JP (Phone Cache + Raw APK):**
   - `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches` (`3,946` file trên PC — **tuyệt đối KHÔNG xóa/sửa**).
   - `E:\PostGitHub\LastestAtelierOnlineDataJP\AOFullJPData` & `AssetStudioExport`
   - APK gốc: `E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk`
4. **Data Unpack JSON/ADV/Voice/BGM/SpawnList/Img:** `E:\PostGitHub\atelier_online_data_unpack`
5. **Ghidra RE / Logic Dump:** `E:\ProjectAO\GhỉraExport\exportAOJP.c` & `dump.txt`
*(Tham khảo C# rebuild: `e:\PostGitHub\AO`)*

---

## 2. Tổng Hợp Kết Quả Sửa Lỗi & Nghiệm Thu Live Mới Nhất (`v3_01`..`v3_07`)

| Hạng mục (`Test_AO_3`) | Nguyên nhân gốc | Thay đổi & Kết quả Nghiệm thu Live | Chứng cứ |
|---|---|---|---|
| **Build & Audit Log** | — | - `dotnet build --no-restore`: **`0 Warning(s), 0 Error(s)`**<br>- `python build_tutorial_bundles.py`: **`5,069` custom bundles (`56.84s`, exit `0`)**<br>- Server logs (`testA` `1,569` dòng, `testB` `267` dòng, `testB_wolf` `175` dòng): **`0` `[CATCH-ALL]`, `0` HTTP 5xx, `0` unhandled exceptions**<br>- Unity Logcat (`testA` `15` dòng, `testB_prewolf` `0`, `testB` `0`): **`0` `NullReferenceException` / `MissingReferenceException` / `ArgumentException` / `FATAL EXCEPTION`** | Logs trong artifact scratch dir |
| **1. Trang bị nhân vật (`着がえ`)** | `PartyMember.ROLE == null` gây NRE trong `EquipmentManager.GetEditableMemberList()`; thiếu route `/sub/{Info,Choose}`, lowercase `/fav/...`, `PTY`/`INV` delta, `CD_V` Visual split và chấm điểm MasterData cho `おまかせ`. | Bổ sung `ROLE` (`ROLETYPE=1`) qua `StarterStateBuilder.cs` & `SyncMemberRolesLocked`; hoàn thiện `Main`, `Sub`, `Recommend`, `Fav` (`KIND 0/1/2`), `Visual` (`CD_EQU` + `CD_V`), Clear/Unequip trong `TutorialAndFieldModels.cs`, `Program.cs`, `PlayerStateService.cs`. Live: Main 3D mượt, `SubChoose SUB=1`, `Recommend -> SUB=4` tăng `ATK 181->193`, `FavRegister セット1`, Visual đổi không mất `WR=22, BD=23, SUB=4`. | [v3_01_equipment_main.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_01_equipment_main.png)<br>[v3_02_equipment_sub_and_actions.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_02_equipment_sub_and_actions.png) |
| **2. Field Gather RNG & Chất lượng chuẩn OG** | SpotPick trước đây trả số lượng & phẩm chất cố định/cao bất hợp lý thay vì theo `eSpawnItemKind` từng bãi và chưa phân biệt trạng thái chưa dùng phấn tiên/công cụ. | Áp dụng pool theo `eSpawnItemKind` của Area 1, `1..3` vật phẩm/lần nhặt, chất lượng thấp chưa buff (`10..34`, 1★/2★) vs có buff Fairy Powder / Fairy Tool (`QUA -= 1`), trait Lv1/Lv2 (`10xxxx`). Live kiểm tra `9` `PP` spot ID (`11001..11010`), `1..3` món/spot, chất lượng `14..33`, Rucksack `42/100`. | [v3_03_field_gather_rng.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_03_field_gather_rng.png) |
| **3. RNG Số lượng quái trong trận** | `StartBattle` chỉ spawn `1` quái cố định mỗi trận thường. | Triển khai RNG wave `1..3` quái cho trận thường ngoài map/dungeon; giữ `forceSolo = 1` với `areaId == 99`, `bBoss`, `eSize >= 2`, `3112` và tân thủ `12001`. Live verify `BT=12014` (`wave=3`: `301` Lv3/Lv2/Lv2) và `BT=12002` (`wave=2`: `401` Lv2 `DR1` + Lv2/Lv1 `DR3`), badge mục tiêu Đỏ/Vàng & thanh lượt hiển thị chuẩn. | [v3_04_multi_enemy_battle.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_04_multi_enemy_battle.png) |
| **4. Drop Rương Quái theo Wave & Loài** | Rương rơi chưa phân cấp theo từng quái tiêu diệt và pool riêng theo loài/vùng. | Cấp phát `DR = 0 / 1 / 3` theo từng quái (`StartBattle`), `FinishBattle` trả item từ pool loài quái (`3101/3102/3112/301/401/201` + fallback `enemy.json`) kèm `EXP`/`AET`/trait. Live verify `Continue -> battle/Revive 200 OK` -> thắng `BT=12002` (`KD=2 -> EXP=30, AET=70, DR=2 [10290001(Q62/T100101), 10370007(Q28/T0)]`) và `BT=12003` (`EXP=20, AET=40, DR=1 [10060002(Q37/T0)]`), quay lại field không đơ. | [v3_05_battle_chest_drops.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_05_battle_chest_drops.png) |
| **5. Academy Splash (`00_Field_Title`)** | Zoom quá to mất chóp tháp, thiếu mây xoáy `Field_Tex_05`, còn khung đen `GO Base` sau chữ, và lỗi đọc lại `read_typetree()` sau `save_typetree()` trong `build_tutorial_bundles.py` làm revert `AssetBundle.m_Container` -> crash `ArgumentException` ở `ADV.ScriptFieldPicture.Exec`. | Sửa lỗi double-read trong `build_tutorial_bundles.py` (`build_field_title_bundles` & `_configure_academy_field_title_scene`), căn `1136x640` 4 tháp đầy đủ đỉnh chóp + flare, bật mây `Field_Tex_03` + xoáy mây `Field_Tex_05` quanh tháp giữa, tắt `GO Base`. Assert UnityPy pass 100%, client tải mới `2,274,172 B` và hiển thị khớp `1:1` với OG EN `AcademySplashArt.png`. | [v3_06_academy_splash_fixed.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_06_academy_splash_fixed.png) |
| **6. Tutorial Wolf Aura FX (`fx_aura_0001`)** | Vòng 1 bị lóa trắng toàn màn; sau đợt thu nhỏ mạnh lần đầu bị tắt lịm gần như vô hình (`sz/rate/alpha` nhân dồn còn ~`0.067x` diện tích và `key0=0,0,0` đen nhánh). | Tinh chỉnh `fx_aura_0001` (`rad_m=0.68, sz_m=0.72, sz_cap=1.55, spd_m=0.65, life_m=0.85, rate_m=0.85, a_m=0.95, child_y=0.14`) và chuyển cả `key0..key2` theo từng emitter giữ `G <= 0.10` (`ce7074aaa3438ea1f9169fb2620b3af4`, `244,730 B`). Live tại `MQ_01_055`: quầng hào quang tím-hồng neon ôm sát thân Sói, rõ hình Sói, hết lóa, khớp OG EN `og_wolf_00640.png`. | [v3_07_wolf_aura_fixed.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_07_wolf_aura_fixed.png) |

---

## 3. Kinh nghiệm Vận hành ADB & Frida trên Windows / MuMu 12

- Luôn mở **1 daemon bền vững** chạy liền `adb connect 127.0.0.1:16416`, `adb reverse tcp:18180 tcp:18180`, `adb forward tcp:27042 tcp:27042` và `run_frida_poc.py --seconds 0` (tránh ADB Windows `fork-server` tự tắt theo phiên PowerShell ngắn). Khi `kill` daemon thì `adb kill-server` trước khi khởi động lại và nhớ `adb connect` trước `logcat`/`reverse`.
- Giữ tọa độ `swipe` với `y >= 150` để không chạm thanh SystemUI trên MuMu (`960x540`), chụp ảnh luôn dùng Python `subprocess.check_output` mode `'wb'` (`mumu_ctl.py`).
- Khi chạy qua cảnh `Win` có nút `>> Skip` / `OK`: kiểm tra log `BattleFinish` thay vì bấm mù góc phải dưới (dễ vô tình bấm vào nút `OK` ở `(905, 505)`).

---

## 4. File Thay Đổi Chưa Commit (`git status --short`)

- **Modified:** `HANDOFF.md`, `docs/session_report.md`, `scripts/build_tutorial_bundles.py`, `src/AOPrivateServer/Game/PlayerStateService.cs`, `src/AOPrivateServer/Game/StarterStateBuilder.cs`, `src/AOPrivateServer/Program.cs`, `src/AOPrivateServer/Protocol/TutorialAndFieldModels.cs`
- **Untracked:** `docs/next_session_plan.md`, `docs/screenshots/m3_*.png`, `docs/screenshots/m4_*.png`, `docs/screenshots/v3_01_*.png`..`docs/screenshots/v3_07_*.png` (và `CustomBundles/` không đẩy tay nếu chưa rà chính sách gitignore).
*(Không chạy `git commit` hoặc `git push` cho tới khi user yêu cầu.)*
