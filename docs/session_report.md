# Báo cáo Nghiệm thu Phiên Làm việc — Sửa lỗi `Test_AO_3` (2026-12-12)

> **Cập nhật lúc:** 2026-12-12 23:25 (+07:00)  
> **Trạng thái:** **HOÀN TẤT 100% TOÀN BỘ 6 HẠNG MỤC SỬA LỖI & NGHIỆM THU LIVE (TEST A + TEST B)** trên MuMu Player 12 (`jp.nhnpa.SJAO` v3.15.3). Đã đóng sạch tiến trình, khôi phục save DB post-Test A và giữ nguyên `Caches` (`3,946` file PC). Xem thêm [HANDOFF.md](file:///E:/PostGitHub/AOPrivateServer/HANDOFF.md) và [docs/next_session_plan.md](file:///E:/PostGitHub/AOPrivateServer/docs/next_session_plan.md).

---

## 1. Các Lỗi Đã Sửa & Xác Minh Thực Tế

### A. Sửa 2 lỗi hiển thị lặp lại (Test B — New Game sạch)
1. **Academy Splash (`00_Field_Title` — [scripts/build_tutorial_bundles.py](file:///E:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py#L484-L797)):**
   - **Vấn đề gặp phải:** Cảnh bị zoom quá sát mất đỉnh tháp, thiếu mây xoáy `Field_Tex_05`, còn khung nền tối `Base` đè sau chữ, và sau khi thêm `Field_Tex_05` phát sinh lỗi đen màn hình kèm `ArgumentException: The Object you want to instantiate is null` ở `ADV.ScriptFieldPicture.Exec`.
   - **Nguyên nhân gốc:** Trong UnityPy, gọi `read_typetree()` lần thứ hai trên cùng `ObjectReader` sau `save_typetree()` sẽ đọc lại buffer cũ chưa flush, làm revert `AssetBundle.m_Container` về `01_field_title.prefab` và revert `sp_05.m_GameObject` về `GO_CLOUDS`.
   - **Cách xử lý & Nghiệm thu:** Tách gọn một vòng `AssetBundle` duy nhất ở cuối `build_field_title_bundles` (cập nhật `m_Container` -> `00_field_title.prefab`, `preloadSize=118`), giữ `sp["m_GameObject"] = {"m_FileID": 0, "m_PathID": go_pid}` trong một lần ghi ở `_configure_academy_field_title_scene`, và giữ bố cục `1136x640` (`4` tháp + spire flare + mây `Field_Tex_03` + xoáy mây `Field_Tex_05`, tắt `GO Base`). Client tải mới `00_field_title.dat` (`2,274,172 B`, `200 OK`) và hiển thị khớp `1:1` với ảnh OG EN `AcademySplashArt.png` ([v3_06_academy_splash_fixed.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_06_academy_splash_fixed.png)).

2. **Tutorial Wolf Aura FX (`fx_aura_0001` — [scripts/build_tutorial_bundles.py](file:///E:/PostGitHub/AOPrivateServer/scripts/build_tutorial_bundles.py#L2599-L2708)):**
   - **Vấn đề gặp phải:** Ban đầu aura lóa trắng hồng toàn thân Sói; đợt giảm thông số lần đầu (`rad_m=0.40, sz_m=0.45, sz_cap=1.15, a_m=0.72` kết hợp `key0=(0,0,0)`) làm aura giảm còn ~`0.067x` diện tích nên hầu như tàng hình trong `MQ_01_055`.
   - **Cách xử lý & Nghiệm thu:** Điều chỉnh thông số `fx_aura_0001` (`rad_m=0.68, sz_m=0.72, sz_cap=1.55, spd_m=0.65, life_m=0.85, rate_m=0.85, a_m=0.95, child_y=0.14`) và tô gradient `key0..key2` riêng cho cả 3 emitter con (`PS 1/2` Additive + `PS 3` Alpha Blended) với kênh xanh lá `G <= 0.10` để giữ màu tím-hồng neon mà không bị cộng sáng trắng lóa. Client tải mới `fx_aura_0001.dat` (`ce7074aaa3438ea1f9169fb2620b3af4`, `244,730 B`, `200 OK`) và hiển thị aura tím-hồng ôm sát thân Sói đúng chuẩn OG EN `og_wolf_00640.png` ([v3_07_wolf_aura_fixed.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_07_wolf_aura_fixed.png)).

### B. Hoàn thiện 4 hạng mục tính năng & dữ liệu OG (Test A)
3. **Tính năng Trang bị Nhân vật (`着がえ`):**
   - **Nguyên nhân treo trắng trước đây:** `PartyMember.ROLE` null gây `NullReferenceException` trong `EquipmentManager.GetEditableMemberList()` phía client.
   - **Đã triển khai:** Thêm `ROLE` (`ROLETYPE=1`) ở [StarterStateBuilder.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/StarterStateBuilder.cs) & `SyncMemberRolesLocked`; thêm model/route Sub-Equip (`.../sub/Info`, `.../sub/Choose`) trong [TutorialAndFieldModels.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Protocol/TutorialAndFieldModels.cs) và [Program.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Program.cs), map đủ route lowercase `/fav/{Info,Register,Erase}` và `/Fav*`, đính kèm `PTY`/`INV` delta; xử lý đủ `Main`, `Sub`, `Recommend` theo chỉ số MasterData, `Fav` (`KIND 0/1/2`), tách `Visual` (`CD_V`), và Clear/Unequip trong [PlayerStateService.cs](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/Game/PlayerStateService.cs).
   - **Nghiệm thu:** [v3_01_equipment_main.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_01_equipment_main.png) & [v3_02_equipment_sub_and_actions.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_02_equipment_sub_and_actions.png) (`SubChoose SUB=1`, `Recommend -> SUB=4` ATK `181->193`, `FavRegister セット1`, Visual đổi ngoại hình giữ nguyên chỉ số `WR=22, BD=23, SUB=4`).

4. **Field Gather RNG chuẩn Area 1 OG:**
   - Pool vật phẩm phân loại theo `eSpawnItemKind` của bãi, `1..3` vật phẩm/spot, chất lượng chưa buff thấp (`10..34`, 1★/2★) vs có buff Fairy Powder/Tool (`QUA -= 1`), và trait Lv1/Lv2 (`10xxxx`).
   - Nghiệm thu live qua `9` `PP` spot ID (`11001..11010`), `1..3` món/lượt, chất lượng `14..33`, túi `42/100` ([v3_03_field_gather_rng.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_03_field_gather_rng.png)).

5. **RNG số lượng quái mỗi wave:**
   - Trận thường ngoài map/dungeon roll `1..3` quái; giữ `forceSolo = 1` cho `areaId == 99`, `bBoss`, `eSize >= 2`, `3112` và starter `12001`.
   - Nghiệm thu live `BT=12014` (`wave=3`: `301` Lv3/Lv2/Lv2) và `BT=12002` (`wave=2`: `401` Lv2 `DR1` + Lv2/Lv1 `DR3`) hiển thị đủ badge mục tiêu Đỏ/Vàng & thanh lượt ([v3_04_multi_enemy_battle.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_04_multi_enemy_battle.png)).

6. **Rương & Pool Drop theo từng Quái:**
   - Roll trước tier rương `DR = 0 / 1 / 3` trong `StartBattle`; khi thắng (`FinishBattle`) trả đúng pool drop của từng loài quái đã diệt (`3101/3102/3112/301/401/201` + fallback `enemy.json`) cùng `EXP`/`AET`/trait.
   - Nghiệm thu live `Continue -> battle/Revive 200 OK` -> thắng `BT=12002` (`KD=2 -> EXP=30, AET=70, DR=2 [10290001(Q62/T100101), 10370007(Q28/T0)]`) và thắng `BT=12003` (`EXP=20, AET=40, DR=1 [10060002(Q37/T0)]`, [v3_05_battle_chest_drops.png](file:///E:/PostGitHub/AOPrivateServer/docs/screenshots/v3_05_battle_chest_drops.png)), về field không treo.

---

## 2. Kiểm toán Kỹ thuật & Dọn dẹp Môi trường

- **Build C# (.NET 9):** `dotnet build src\AOPrivateServer\AOPrivateServer.csproj --no-restore` -> **`0 Warning(s), 0 Error(s)`**.
- **Build CustomBundles:** `python scripts\build_tutorial_bundles.py` -> **`5,069` bundles** (`exit 0`, `56.84s`).
- **Server Logs:** `server_v3_testA.log` (`1,569` dòng), `server_v3_testB.log` (`267` dòng), `server_v3_testB_wolf.log` (`175` dòng) -> **`0` `[CATCH-ALL]`, `0` HTTP 5xx, `0` `Unhandled exception`/`Exception:`**.
- **Unity Logcat:** `logcat_testA.txt` (`15` dòng), `logcat_testB_prewolf.txt` (`0` dòng), `logcat_testB.txt` (`0` dòng) -> **`0` `NullReferenceException`, `0` `MissingReferenceException`, `0` `ArgumentException`, `0` `FATAL EXCEPTION`**.
- **Caches & DB & Tiến trình:** PC `Caches` còn nguyên **`3,946` file**; DB `data\ao_private.db` (`49,152 B`) đã khôi phục bản post-Test A (`AO772184`, `ムース` `Lv1`, `EXP=70`, `Gates=[1: ルフナ前]`); zero tiến trình `AOPrivateServer` / `run_frida_poc.py`, `adb kill-server` hoàn tất. Chưa chạy `git commit` / `git push`.
