# GDD — Chapter 6 Softlock Fix: Silver Puni (`3112` / `3119` / `3111`) Spawning, 1-Damage Combat & Gray Puni Ball Drop

- **Status:** `Approved` *(user đã chốt toàn bộ 4 quyết định `[Thiếu Data OG / Server-Only]` ở Mục 5.2: `F-A` / `D-A @ 35%` / `R-A` / `E-A` — đã cập nhật chuẩn xác hóa tầng `10001` `3F–10F` theo kiểm chứng OG `v1.2`)*
- **Version:** `v1.2`
- **Scale:** `M`
- **Owner:** `prd-online-gd` (Game Designer & OG Systems Analyst)
- **Date:** `2026-12-29`
- **Impacted Roles (Recommended):**
  - `prd-online-dev-server` *(Code C# Server + CSV Config + SmokeTest)*
  - `prd-online-tester` *(Tier 1 SmokeTest + Tier 2 MuMu Live E2E đúng luồng Ch.6)*
  - `prd-online-qa` *(Thẩm định chéo `GDD ↔ Diff ↔ Bằng chứng Tester`)*
  - *Roles ngủ (`0` token):* `prd-online-dev-client`, `prd-online-artist`, `prd-online-tech-artist` *(toàn bộ model 3D, icon, shader, skill 1-damage & AI chạy trốn đã có sẵn 100% trong APK/JP Cache/EN OBB gốc).*

---

## 1. Problem / Feature Summary & Scope

### 1.1. Báo cáo Lỗi Thực tế từ Người chơi
Người chơi bị **softlock tại Main Quest Chương 6 (Bergamot)**:
- Nhiệm vụ yêu cầu chế tạo quyển sách **`10950004` `魔法の書` (*Book of Magic*)**, cần nguyên liệu **`2× 10330002` `ぷに玉？` (*Puniball?*)** — icon thực tế ([icon_item_s_10330002.png](file:///e:/PostGitHub/atelier_online_data_unpack/public/img/icon_item_s/Texture2D/icon_item_s_10330002.png)) là viên bi puni màu **xám bạc ánh kim** (*Gray Puni Ball*), chỉ rơi từ **Silver Puni (`3112` `ぷにぷに？` / `3119` `ぎんぷに`)**.
- Người chơi nhớ trong bản gốc OG: con Puni bạc này **chỉ nhận 1 sát thương mỗi đòn**, xuất hiện tại **cánh đồng Albus** và **Hầm ngục Albus (`10001` `ゴブリンの巣穴`)**.
- Hiện tại trên `AOPrivateServer`, **không có bất kỳ Silver Puni nào spawn trên bản đồ hay trong hầm ngục**, làm kẹt cứng tiến trình Chương 6.

### 1.2. Chuỗi Nhiệm vụ Chương 6 & Toàn bộ Nhiệm vụ / Công thức Bị Ảnh hưởng (`[Xác minh OG]`)
- **Chuỗi Main Quest Chương 6 (`master/quest.json`):**
  1. **`100006001` `世界へのはばたき`** (*Head Toward the World*): `CATEG=1, CHP=6, TYPE=5017, NPC=1010 (Bergamot), ADV=MQ_06_010`.
  2. **`100006002` `世界へのはばたき2`** (*Head Toward the World 2*): `CATEG=1, CHP=6, TYPE=5018, NPC=1010 (Bergamot), ADV=MQ_06_020`, điều kiện nộp `DLV=[{DF:10950004, BDR:1, QTY:0}]`.
- **Công thức `10950004` `魔法の書` (`master/item.json`):** `CATEG=11, GEN=1095, ALT={CST:200, LV:20, EXP:40}`, nguyên liệu `RSP`:
  - `10100001` `トネリコの枝` ×2
  - **`10330002` `ぷに玉？` ×2** *(JP `DESC`: `［材料］アカデミー付近に出現する魔物「ぷにぷに？」が落とす謎の塊。` / EN `DESC`: `[Material] A mysterious lump dropped by the monster "Puni Puni?" that appears near the Academy.`)*
  - `10710001` `ヒース草` ×2
  - `10090005` `睡蓮花` ×2
- **Quét toàn bộ `2,471` Quest & `1,568` Item (Sibling Softlock Audit):**
  - **Softlock do thiếu `3112`/`3119` (`10330002` `ぷに玉？` & `10950004` `魔法の書`):** Ảnh hưởng trực tiếp **15+ quest**, gồm **3 Main Quest** (`Ch.6 100006002`, `Ch.21 100021004` qua `10320010 時間よ戻れ → 10950004`, `Ch.49 100049006` qua `10010021`), Side Quests (`200001009`, `200005011`, `200011009/010`, `200023003` [QTY≥80], `200050002`), Chara Quest `505026008` (Phonic, QTY≥60), Commissions (`300001004`, `300006001`, `300021001`), và Event/Daily Quests (`800001002` diệt `3112`, `800066013` diệt `3× 3112`, `800066011` diệt `3× 3119`). Các công thức chế tạo cần `10330002`/`10950004`: `10950004`, `10500022`, `10320010`, `10350017`, `10350018`, `10350025`, bộ giáp Phoenix (`30010103`, `30020060`, `30020078`, `40020001`).
  - **Nhánh anh em cùng họ — Bộ ba Metal Puni Hiếm (`3112`, `3119`, `3111`):**
    - `3119` (`ぎんぷに`, tầng giữa hầm ngục): hiện **không spawn ở bất kỳ đâu** và **thiếu khỏi [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv)** (chặn `800066011` và nguồn `10330002` ở tầng giữa).
    - `3111` (`きんぷに`, tầng dưới hầm ngục): hiện **không spawn ở bất kỳ đâu** (chặn `800066014`, và làm Side Quest Ch.11 `200011011` — có `CONDITION` gốc ghi rõ *「金ぷに玉」は、「ゴブリンの巣穴」の下層の魔物「きんぷに」が稀にドロップする* — bị trì hoãn tới tận Boss 35F `13101` ở Ch.29). Các công thức cần `10330003 金ぷに玉`: `40020080`, `10950020`, `10490010`, `10350018`.

### 1.3. Chẩn đoán Chính xác 4 Nguyên nhân Gốc trong `AOPrivateServer`
1. **Root Cause #1 (Nguyên nhân chính khóa Field Albus):** Commit lịch sử `fd77cd1` hiểu nhầm `3112` (`ぷにぷに？`) là "Gold Puni" và tắt spawn; cấu hình hiện nằm tại [FieldEnemyZone.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/FieldEnemyZone.csv#L5):
   ```csv
   ,1,0,999999,3112,0,0,,0,,,1,Tắt spawn Gold Puni 3112 ngay ngoài cổng học viện
   ```
   Do `Disabled=1`, [FieldService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/FieldService.cs#L516) (`if (disabledEnemies.Contains(df)) break;`) loại bỏ hoàn toàn **2 điểm spawn gốc** của `3112` trong `SpawnList_01_001.txt`: **`POS=12024`** `(-22, 0, -114)` và **`POS=12025`** `(214, 0, -116)`.
2. **Root Cause #2 (Ghi đè Neo Puni Hiếm trong Dungeon):** Trong các prefab Dungeon gốc EN OBB (`Dungeon_*/Generator/*.dat`), các neo đặt sẵn cho Rare Puni (`10001`: `POS=2000` `00002000_Spawner_Puni12`; `100001`: `POS=2004`; `30002`: `POS=2000 & 2004`; `50001`: `POS=2005`; `60002`: `POS=2004`) đang bị [DungeonAndVillageService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/DungeonAndVillageService.cs#L668-L674) coi như quái thường và **ghi đè bằng `normalPool`**; đồng thời [DungeonFloorRule.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/DungeonFloorRule.csv) chưa có cột cấu hình quái hiếm theo bậc tầng (`上層 3112` / `中層 3119` / `下層 3111`).
3. **Root Cause #3 (Lỗi kẹp HP tối thiểu `10` ở Server Spec):** [BattleService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/BattleService.cs#L210) viết `HP = Math.Max(10, Stat("HP", 65))`, làm sai lệch HP chuẩn OG (`3112` & `3119` có `HP=4` ở mọi cấp độ trong `master/enemy.json`) trong `BattleEnemyInfo.SPEC` (ảnh hưởng nhánh pre-tutorial `GetFlag(28)==0`, API telemetry và SmokeTest).
4. **Root Cause #4 (Thiếu Drop `3119`, thiếu Solo/GoldChest cho `3119`/`3111`, và lỗi thưởng oan khi quái chạy trốn `KD=[]`):**
   - `3119` (`ぎんぷに`) chưa có dòng trong [EnemyDropPool.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/EnemyDropPool.csv).
   - [GlobalConfig.csv](file:///e:/PostGitHub/AOPrivateServer/config/table/GlobalConfig.csv#L124) `ForceSoloEnemyDfs` mới chỉ có `3112|1003112` (thiếu `3119|3111`), và [BattleService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/BattleService.cs#L349) hardcode `baseDf == 3112`.
   - [BattleService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/BattleService.cs#L519-L526): khi quái hiếm chạy trốn bằng `Skill 6001 逃走` (`BattleFinishRequest.KD = []` rỗng), dòng `if (killedEnemies.Count == 0) killedEnemies = waveEnemies;` **vẫn cộng EXP, Ether, số kill và rớt rương vàng như đã tiêu diệt**.
   - Ngoài ra, [BattleService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/BattleService.cs#L544-L548) đang ghi `fs.KilledEnemies.Add(spotNo)` ngay cả khi `isDungeon == true` (có thể trùng `NO=1..5` với `FieldSessions` Area 2 nếu Dungeon có `GatherAreaId=2`).

### 1.4. Phạm vi (In-Scope / Out-of-Scope)
- **In-Scope:**
  - Mở lại spawn `3112` (`ぷにぷに？`) trên Area 1 Albus (`POS=12024`, `12025`) với thiết kế data-driven trong `FieldEnemyZone.csv` (hỗ trợ tùy chọn `SpawnChancePct` không lệch giữa `OnEnterField` và `StartBattle`).
  - Bổ sung cơ chế neo & spawn Bộ ba Metal Puni hiếm (`3112` Thượng tầng / `3119` Trung tầng / `3111` Hạ tầng) trong Dungeon `PartsProcedural` qua `DungeonAnchorAlias.csv` + `DungeonFloorRule.csv` + `DungeonAndVillageService.cs`.
  - Cập nhật `EnemyDropPool.csv`, `GlobalConfig.csv` (`ForceSoloEnemyDfs`), và fix `BattleService.cs` (`HP = Math.Max(1, ...)`, `RollChestTier`, xử lý `KD=[]` khi quái chạy trốn, cô lập `!isDungeon`).
  - Bổ sung SmokeTest hồi quy trong `tests/AOOfflineServer.SmokeTest/` và kiểm thử Live MuMu E2E trọn luồng Chương 6.
- **Out-of-Scope (Ghi nhận theo dõi riêng cho PM):**
  - Toàn bộ quét nguyên liệu `CATEG 1..5` phát hiện thêm duy nhất **1 nguyên liệu ngoài phạm vi Puni** chưa có nguồn thu thập lặp lại: **`10120001` `竹` (*Bamboo*)** — cần cho Side Ch.34 `200034004`, Side Ch.36 `200036004`, Commission `300037002`. Không gộp vào bản vá này; tách ticket riêng.
  - Không sửa APK, không sửa `CustomBundles`, không sửa `Localization.csv`.

---

## 2. Verified Client-Server Flow & Exact Routes / 0-Based MessagePack Schemas

### 2.1. Các HTTP Routes Liên quan (Giữ nguyên 100%, không thêm route mới)
| Luồng | Route (`APIBase.GetActionName()`) | Endpoint Handler |
|---|---|---|
| Vào / tải lại Field | `POST /aoserver/nat/api/explore/field/{Enter,Enter2,Reload}` | [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/FieldAndDungeonEndpoints.cs#L126-L159) |
| Tạo / vào / tải lại tầng Dungeon | `POST /aoserver/nat/api/explore/dungeon/floor/{Create,Enter,Reload}` | [FieldAndDungeonEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/FieldAndDungeonEndpoints.cs) |
| Bắt đầu trận đánh Field / Dungeon | `POST /aoserver/nat/api/explore/{field,dungeon}/battle/Start` | [BattleEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/BattleEndpoints.cs#L38-L39) |
| Kết thúc trận đánh (kể cả khi quái chạy trốn) | `POST /aoserver/nat/api/explore/{field,dungeon}/battle/Finish` | [BattleEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/BattleEndpoints.cs#L74-L75) |
| Người chơi tự chạy khỏi trận | `POST /aoserver/nat/api/explore/{field,dungeon}/battle/Escape` | [BattleEndpoints.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Endpoints/BattleEndpoints.cs#L95-L97) |

### 2.2. MessagePack 0-Based Schemas (Đã khớp 1:1 OG — KHÔNG thay đổi cấu trúc DTO)
- **`EnemySpotData` (`[0..22]`)** ([FieldAndDungeonModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/FieldAndDungeonModels.cs#L160-L186)): `SpotBase [0..19]` (`NO, POS, OC_00..OC_22, WEA_FIN..WEA_AFR, KILL`) + `EnemySpot [20..22]` (`DF, LV, RP`).
- **`BattleEnemyInfoData` (`[0..4]`)** ([BattleModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/BattleModels.cs#L79-L86)): `[0]=NO, [1]=DF, [2]=LV, [3]=DR, [4]=SPEC (CharaSpecData [0..22])`.
- **`CharaSpecData` (`[0..22]`)** ([BattleModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/BattleModels.cs#L51-L76)): `ParamBase [0..20]` (`SATK..ELM`) + `[21]=EXP, [22]=HP`.
- **`BattleFinishRequest` (`[0..8]`)** ([BattleModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/BattleModels.cs#L189-L200)): `[0]=BT, [1]=KD (BattleKillEnemyRequest[]), [2]=US, [3]=SKL_ACT_CNT, [4]=SKL_L_CNT, [5]=USSKL, [6]=SCR, [7]=BA_USG_CNT, [8]=EXTRA_FLAG`.
- **`BattleFinishData` (`[0..7]`)** ([BattleModels.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Protocol/BattleModels.cs#L266-L276)): `[0]=EXP, [1]=AET, [2]=DR, [3]=PT, [4]=ENS_UP, [5]=QST, [6]=SKL, [7]=MRS`.
- **Client `PostProcess` Deltas:** `BattleFinishResponse` đồng bộ `PTY`, `QST` (chỉ delta quest đã đổi), `WTH`, `GT`, `REG`, `PNT`, `DMS`, `ALC` (khi mở công thức mới), `INV` (chỉ khi party/quest reward đổi túi), `INV_ADD` (bắt buộc 1:1 với `API.DR`).

### 2.3. Chuỗi Xử lý Chuẩn OG (Xác minh trực tiếp trong `exportAOJP.c`, `dump.cs`, `SpawnList`, EN OBB)

#### A. Field Spawner (`SpawnList_01_001.txt`)
- `Game_Spawner_Enemy__SetSpawnerDataText` (`exportAOJP.c:3714643–3714820` & [Game_Spawner_Enemy.cs](file:///e:/PostGitHub/AO/Assets/Scripts/Assembly-CSharp/Game_Spawner_Enemy.cs)) đọc chuỗi 11 token phân cách `/`: `EnemyKind/SubId/AIType/MoveTime/MoveWeather/IsLocal/FakeKind/REncount/REncountPer/IsBoss/AuraSize`. *(Lưu ý: `segs[5]` là cờ `IsLocal`, KHÔNG phải Level!)*
- Trong [SpawnList_01_001.txt](file:///e:/PostGitHub/atelier_online_data_unpack/public/jp/export/SpawnList/SpawnList_01_001.txt), Area 1 Albus có đúng **2 điểm spawner thường (`IsBoss=0`)** của **`3112` (`31/12`)** ngay quanh Học viện:
  - **`POS=12024`** tại `(-22, 0, -114)` *(ngay phía Nam cổng Học viện)* — `31/12/3/111111111111/11111/1/1/0/50/0/0`
  - **`POS=12025`** tại `(214, 0, -116)` *(bãi cỏ phía Đông gần Học viện)* — `31/12/3/111111111111/11111/1/1/0/50/0/0`
- *(Các điểm khác có `31/12` hoặc `31/1`: `POS=4,5,6` có `IsBoss=1` là điểm quest của `500005003`/`200005009`; `POS=200001008` là quái quest Ch.1 Sorel `200001008` — giữ nguyên không đụng tới.)*

#### B. Dungeon Spawner Anchor Binding (`EN OBB Dungeon_*` & `SetSpawnerNO`)
- Khi dựng tầng Dungeon `PartsProcedural`, client chạy `Game_Spawner_Manager__GetFloorPosInfo` (`exportAOJP.c:3719227–3719450`) gom các prefab spawner trên tầng thành `PI.ENS = [{POS, CNT}, ...]` gửi lên `/explore/dungeon/floor/Create`.
- Khi nhận `DGN.ENS` trả về, client chạy `Game_Spawner_Manager__SetSpawnerNO` (`exportAOJP.c:3719919–3720038`): duyệt từng phần tử server gửi, tìm prefab spawner chưa gắn (`+0x3c == 0`) có `POS` khớp, gắn `IsAssigned = 1` và `SpawnerNO = enemySpot.NO`. **Mọi prefab spawner không có phần tử `DGN.ENS` tương ứng sẽ không spawn** (an toàn, không lỗi, giống cách bỏ qua neo Boss `2999` ở tầng `1–9F`).
- Quét toàn bộ 18 bundle `Dungeon_*/Generator/*.dat` trong EN OBB phát hiện các **neo Puni hiếm gốc** đặt sẵn trong prefab:

| DungeonID | Tên Dungeon | Loại | Neo Puni Hiếm Gốc trong Prefab EN OBB | Neo Quái Thường | Ghi chú |
|---|---|---|---|---|---|
| **`10001`** | **ゴブリンの巣穴 (Albus)** | `PartsProcedural` | **`POS=2000`** (`00002000_Spawner_Puni12`, `kind=31,sub=12`, `5` chỗ/flow) | `2001..2004` | `iFlowIdList`: `1F/2F` (Flow `4`/`5`, `00000004.dat`/`00000005.dat`) có **`0`** neo `POS=2000`; **`3F–35F`** (gồm Thượng tầng **`3F–10F`**, Flow `1/2/3/8/9`) đều mang neo `POS=2000` |
| **`100001`** | **煌めく小山 (Fairyland)** | `PartsProcedural` | **`POS=2004`** (`00002004_Spawner_Puni12`, `kind=31,sub=12`) | `2000..2003` | Flow `1/2/3/8/9/10` |
| **`30002`** | **ダルダラ団アジト (Arteria)** | `PartsProcedural` | **`POS=2000` & `2004`** (`00002000/2004_Spawner_Puni12`) | `2001..2003` | Flow `1/3/8/9` |
| **`50001`** | **海底神殿アエス・レギア (Elreum)** | `PartsProcedural` | **`POS=2005`** (`00002005_RarePuni`, `kind=31,sub=1`) | `2000..2004` | Flow `1/2/3/8/9` |
| **`60002`** | **ころりん穴 (Flares)** | `PartsProcedural` | **`POS=2004`** (`00002004_RarePuni`, `kind=31,sub=1`) | `2000..2003` | Flow `1/2/3/8/9`, Boss `2006` |
| `20001` | 茨の結界 (Ribrum) | `PartsProcedural` | *(Không có prefab tên riêng; dùng chung `2000..2004`)* | `2000..2004` | Có thể thay 1 slot thường nếu bật |
| `70002` | グラキア＝カテナ (Canus) | `PartsProcedural` | *(Không có prefab tên riêng; dùng chung `402001..402006`)* | `402001..402006` | Có thể thay 1 slot thường nếu bật |

#### C. Bộ Ba Metal Puni Hiếm, Cơ chế 1-Damage & Chạy Trốn (`master/enemy.json`, `master/skill.json`, `exportAOJP.c`)
- **Thông số 3 biến thể Metal Puni chuẩn OG (`master/enemy.json`):**
  1. **`3112` `ぷにぷに？`** (*Model `031_12` → texture bạc ánh kim `Enemy031_12_01.png`*, `eKind=31, iCategory=12, bBoss=0`): `HP={G:1,M:4,R:60,B:4}` (**HP=4 mọi Lv**), `SDEF=9999`, `MDEF=9999`, `SATK={B:150..M:1500}`, `SPD={B:13..M:403}`, `EXP={G:0.6,M:10,R:60,B:1}`, `SKILL=[6001, 9002]`. Mô tả OG: *`アカデミー周辺・各地のダンジョン上層で稀に出現`*.
  2. **`3119` `ぎんぷに`** (*Model `031_19`*, `eKind=31, iCategory=19, bBoss=0`): **`HP=4` mọi Lv**, `SDEF=9999`, `MDEF=9999`, `SKILL=[6001, 9002]`. Mô tả OG: *`各地のダンジョン中層で稀に出現`*.
  3. **`3111` `きんぷに`** (*Model `031_11` → texture vàng ánh kim `Enemy031_11_01.png`*, `eKind=31, iCategory=11, bBoss=0`): **`HP=20` mọi Lv**, `SDEF=9999`, `MDEF=9999`, `SKILL=[6001, 9002]`. Mô tả OG: *`各地のダンジョン下層で稀に出現`*.
  4. *(Đã có sẵn từ Ch.31)* **`1003112` `鏡のぷにぷに？`**: `HP=25`, `SDEF=9999`, `MDEF=9999`, `SKILL=[5026, 9002]` *(không có `6001` chạy trốn)*, đã spawn trên Area `101` (`POS 12024/12025/12040`).
- **Hydration chỉ số trên Client (`MultiPlay_EnemyMemberData___ctor`, `exportAOJP.c:3315722–3315849`):**
  - Client kiểm tra `TutorialManager__GetFlag(inst, 0x1c)` (`28 = eTutorial.End_ForceTutorial`):
    - Khi **`GetFlag(28) == 0`** (đang trong Force Tutorial): client đọc `HPMax/HP/Atk/Def/...` trực tiếp từ `BattleEnemyInfo.SPEC` server gửi.
    - Khi **`GetFlag(28) == 1`** (chơi thường sau Tutorial, bao gồm Ch.6): client tự tính chỉ số từ `EnemyInfo__GetParam(MasterEnemy, BattleEnemyInfo.LV)` bằng `master/enemy.json` trên client (`HP=4`, `SDEF=9999`, `MDEF=9999`).
  - Dù vậy, sửa `HP = Math.Max(1, Stat("HP", 65))` tại [BattleService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/BattleService.cs#L210) là bắt buộc để `SPEC.HP` của server khớp 100% chuẩn OG (`4` thay vì `10`) ở cả nhánh pre-flag-28 lẫn SmokeTest.
- **Cơ chế 1-Damage (`Skill 9002` `メタルボディ` — chạy hoàn toàn native trên Client APK):**
  - `master/skill.json`: `ID=9002, type=2 (Passive), trigger=16, effect=137 (EBattleEffectKind.eONE_DAMAGE = 0x89)`.
  - `PhotonView_MultiPlay__DefensePassiveSkillCheck` (`exportAOJP.c:3173978`): `if (skill.effect == 0x89) return 0.0f;` → nhân sát thương về `0` trong `DamageCalculateSkill` (`L3172445–3172473`) và `DamageCalculateSkill_c__AnonStorey14` (`L3364709–3364774`), sau đó kẹp sàn `if (iVar12 < 1) iVar12 = 1;` (`L3172333–3172335`). Kết hợp `SDEF/MDEF=9999`, **mọi đòn đánh thường/skill đều gây đúng `1` sát thương** → `3112`/`3119` chết sau đúng **4 đòn** (`HP=4`), `3111` sau **20 đòn** (`HP=20`).
  - **Bỏ qua 1-Damage bằng Độc / Thiêu đốt (`[Xác minh OG]`):** `PhotonView_MultiPlay__StateUpdate` (`exportAOJP.c:3186726–3186791`, case `2` Poison & `3` Burn) trừ thẳng theo `HPMax * stateEffect` không qua `DefensePassiveSkill` (khớp mẹo chính thức trong quest `800012002`: *「毒や火傷の状態異常ダメージも活用しよう！」*).
- **Cơ chế Chạy Trốn (`Skill 6001` `逃走` — chạy hoàn toàn native trên Client APK):**
  - `master/skill.json`: `ID=6001, type=1 (Active), effect=4 (EBattleEffectKind.eESCAPE), effectValue=3.0`.
  - `PhotonView_MultiPlay__SkillAttack` (`exportAOJP.c:3178069–3178092`): kiểm tra `if (skill.effect == 4 && skill.effectValue <= member.ActionTime)` (`ActionTime >= 3.0`) → quái chạy trốn khỏi trận!
  - `Game_BattleArea_MultiPlay__ReqBattleFinish` (`exportAOJP.c:3939723–3939729`): client đóng gói `BattleFinishRequest.KD = KillEnemyList.ToArray()`. Quái chạy trốn **không nằm trong `KD`**; nếu solo `3112` chạy trốn, client gửi `/battle/Finish` với **`KD = []`** (mảng rỗng độ dài `0`).

---

## 3. MasterData / Data-Driven CSV Config, Enum & Server Logic Design

> Mọi con số Server-Only dưới đây đều **tham số hóa 100% qua CSV**, với giá trị mặc định đã được user **chốt khóa (`v1.1`)**: **`F-A` (`100%`)**, **`D-A` (`35%`, trọn 7 Dungeon `PartsProcedural`)**, **`R-A` (`ForceRareChest=1`, `100%`)**, **`E-A` (Strict OG `KD=[]`)**.

### 3.1. Cập nhật Enum & CSV Config (Đồng bộ `GameConfigEnums.cs`, `GameConfigModels.cs`, `GameConfigStore.cs`, `EnumReference.csv`, `config/README.md`)

1. **`src/AOOfflineServer/Config/GameConfigEnums.cs`:**
   - Bổ sung vào `AoDungeonAnchorKind`:
     ```csharp
     public enum AoDungeonAnchorKind
     {
         Boss = 1,
         QuestArea = 2,
         FloorQuestGate = 3,
         ExtraBossAnchor = 4,
         RareEnemyAnchor = 5
     }
     ```
2. **`config/table/FieldEnemyZone.csv` & `FieldEnemyZoneRow` *(Chốt `F-A`)*:**
   - Thêm cột tùy chọn **`SpawnChancePct`** (`int`, mặc định `100` nếu trống/thiếu cột để tương thích ngược `100%` với các dòng cũ).
   - Thay thế dòng 5 (`Disabled=1` trên Area 1 `3112`) bằng dòng chỉ định chính xác 2 điểm spawn OG `12024..12025` trên Area 1:
     ```csv
     ,1,12024,12025,3112,0,5,1=100,1,,111111111111,0,100,"[OG SpawnList_01_001] ぷにぷに？ (Silver Puni) gần Học viện POS 12024/12025: Lv5, solo, HP=4, 1-dmg"
     ```
     *(Span `12024..12025` = `1` hẹp hơn `12020..12026` = `6` và khớp chính xác `EnemyDf=3112`, nên `ResolveFieldEnemyLevel` & `FindMatchingEnemyZone` luôn ưu tiên tuyệt đối; không ảnh hưởng `POS=4..6` quest boss hay `200001008`.)*
3. **`config/table/DungeonAnchorAlias.csv` *(Chốt `D-A`)*:**
   - Khai báo toàn bộ neo Rare Puni đã xác minh từ EN OBB với `Kind = RareEnemyAnchor`:
     - `10001`: `LogicalPOS=3112, PrefabAnchorPOS=2000, Kind=RareEnemyAnchor, FloorNo=0` (`00002000_Spawner_Puni12`)
     - `100001`: `LogicalPOS=3112, PrefabAnchorPOS=2004, Kind=RareEnemyAnchor, FloorNo=0` (`00002004_Spawner_Puni12`)
     - `30002`: `LogicalPOS=3112, PrefabAnchorPOS=2000, Kind=RareEnemyAnchor, FloorNo=0` & `PrefabAnchorPOS=2004, Kind=RareEnemyAnchor, FloorNo=0`
     - `50001`: `LogicalPOS=3112, PrefabAnchorPOS=2005, Kind=RareEnemyAnchor, FloorNo=0` (`00002005_RarePuni`)
     - `60002`: `LogicalPOS=3112, PrefabAnchorPOS=2004, Kind=RareEnemyAnchor, FloorNo=0` (`00002004_RarePuni`)
4. **`config/table/DungeonFloorRule.csv` & `DungeonFloorRuleRow` *(Chốt `D-A @ 35%`)*:**
   - Thêm 3 cột tùy chọn (mặc định `0` nếu thiếu/trống) áp dụng cho **cả 7 Dungeon `PartsProcedural` chính** (`10001`, `100001`, `20001`, `30002`, `50001`, `60002`, `70002`):
     - **`RareEnemyDF`** (`int`): **`3112`** cho Thượng tầng (`1–10F`), **`3119`** cho Trung tầng (`11–20F`), **`3111`** cho Hạ tầng (`21F+`).
     - **`RareSpawnChancePct`** (`int`, `0..100`): **`35`** (35% mỗi tầng).
     - **`RareMaxPerFloor`** (`int`): **`1`** (tối đa 1 con/tầng).
5. **`config/table/EnemyDropPool.csv` *(Chốt `R-A`)*:**
   - Giữ **`3112`** (`ぷにぷに？` → `100%` `10330002 ぷに玉？`, `IsRare=1, ForceRareChest=1`), **`3111`** (`きんぷに` → `100%` `10330003 金ぷに玉`, `IsRare=1, ForceRareChest=1`), **`1003112`** (`鏡のぷにぷに？` → `100%` `10330002`, `IsRare=1, ForceRareChest=1`).
   - Bổ sung **`3119`** (`ぎんぷに` → `100%` `10330002 ぷに玉？`, `Weight=100, IsRare=1, ForceRareChest=1`).
6. **`config/table/GlobalConfig.csv`:**
   - Cập nhật `ForceSoloEnemyDfs`: `3112|1003112` → **`3112|3119|3111|1003112`** (bảo đảm cả 3 loại Metal Puni luôn đánh solo 1 con, không kéo thêm quái thường vào wave).

### 3.2. Thiết kế Thay đổi Server C# (`Layer 1–3` Domain Services) & Ràng buộc Bắt buộc

1. **[FieldService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/FieldService.cs) & `FieldSessionState` (`PlayerStateModels.cs`):**
   - Trong `FieldSessionState`, thêm `HashSet<int> HiddenByChanceEnemies { get; }` + `bool ChanceRolled`.
   - Khi tạo/khởi tạo phiên Field (`CreateRoom`, `OnEnterField` khi chưa roll), duyệt các spot trong `cached.ENS`; nếu `FieldEnemyZone` khớp có `SpawnChancePct < 100`, roll `Random.Shared.Next(100) >= zone.SpawnChancePct` → thêm `spot.NO` vào `fs.HiddenByChanceEnemies` và đánh dấu `fs.ChanceRolled = true`.
   - Trong `BuildFieldData(areaId, playerId)`: lọc bỏ `e.NO` nằm trong `fs.HiddenByChanceEnemies`.
   - **Tác dụng:** `OnEnterField` và `BattleService.StartBattle` (gọi lại `BuildFieldData`) **luôn nhìn thấy đúng cùng một danh sách `ENS`**, tuyệt đối không bao giờ xảy ra lệch roll khiến client chạm vào Silver Puni nhưng server không tìm thấy spot!
2. **[DungeonAndVillageService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/DungeonAndVillageService.cs) (`CreateDungeonFloor`):**
   - Thu thập tập `rareAnchorSet` từ `_store.Config.DungeonAnchorAliases` có `Kind == AoDungeonAnchorKind.RareEnemyAnchor && DungeonId == did && (FloorNo == 0 || FloorNo == flr)`.
   - Trong vòng lặp `req.PI.ENS`:
     - Nếu `rareAnchorSet.Contains(e.POS)`: **KHÔNG đẩy vào `normalPool`**, mà thu gom `(e.POS, cnt)` vào `presentRareAnchors`.
   - Sau vòng lặp `req.PI.ENS` (nếu `rule is { RareEnemyDf: > 0, RareSpawnChancePct: > 0, RareMaxPerFloor: > 0 }`):
     - Roll 1 lần cho tầng: `Random.Shared.Next(100) < rule.RareSpawnChancePct`.
     - Nếu trúng:
       - **Trường hợp 1 (`rareAnchorSet.Count > 0` — `10001`, `100001`, `30002`, `50001`, `60002`):** **Guardrail `(b)`:** Chỉ spawn Rare Puni khi `presentRareAnchors.Count > 0` (chọn ngẫu nhiên tối đa `RareMaxPerFloor`, giới hạn bởi tổng `cnt`, từ `presentRareAnchors` và thêm `new EnemySpotData { NO = idx++, POS = chosenPos, DF = rule.RareEnemyDf, LV = normalLv, RP = string.Empty }`). Nếu tầng đó tình cờ không có neo `RareEnemyAnchor` trong `req.PI.ENS`, **TUYỆT ĐỐI KHÔNG ghi đè slot quái thường**; các prefab `RareEnemyAnchor` dư không gán `NO` sẽ được client bỏ qua sạch sẽ qua `SetSpawnerNO`.
       - **Trường hợp 2 (`rareAnchorSet.Count == 0` — chỉ áp dụng cho `20001`, `70002` không có neo prefab riêng):** Thay `DF = rule.RareEnemyDf` cho đúng `1` spot quái thường (không phải boss/quest) trong `ens`.
3. **[BattleService.cs](file:///e:/PostGitHub/AOPrivateServer/src/AOOfflineServer/Game/Services/BattleService.cs):**
   - **Line 210 (`BuildEnemySpec`):** `HP = Math.Max(10, Stat("HP", 65))` → **`HP = Math.Max(1, Stat("HP", 65))`**.
   - **Guardrail `(a)` (`RollDungeonCompanionEnemyDf`):** Hàm `IsEligibleNormal(int df)` **BẮT BUỘC loại trừ `_store.Config.Global.ForceSoloEnemyDfs`** (`!_store.Config.Global.ForceSoloEnemyDfs.Contains(df)`) để quái thường trong Dungeon không bao giờ kéo `3112`/`3119`/`3111` vào wave nhiều con.
   - **Line 349 (`RollChestTier`):** Thay hardcode `baseDf == 3112` thành `_store.Config.Global.ForceSoloEnemyDfs.Contains(baseDf)` (data-driven cho cả `3111`/`3112`/`3119`/`1003112` và mọi biến thể quest).
   - **Lines 519–555 (`FinishBattle` — Chốt `E-A` & Guardrail `(c)`):**
     - Khi `req?.KD is not null && req.KD.Length == 0` *(tất cả quái đã chạy trốn)*: giữ `killedEnemies = []` (KHÔNG fallback về `waveEnemies`!). Chỉ fallback về `waveEnemies` khi `req?.KD is null` (legacy synthetic test không truyền `KD`).
     - **Guardrail `(c)`:** Khi `killedEnemies.Count == 0`:
       - Đặt `gainedExp = 0`, `gainedEther = 0`, `addedItems = []`, `dropRefs = []`, `sklEffects = []`.
       - **Bỏ qua hoàn toàn:** `s.Stats.BattleWinCount++`, `s.Stats.TotalKillCount`, `DailyMission` (`EnemyKill`, `BattleWin`, `BattleSkillUseWin`), `EvaluateBattleFinishPassivesLocked`, tiến độ quest `q.ENM` & **`q.BTL`**, và **chỉ gọi `PlayerStateStore.AddWealthLocked` khi `gainedEther > 0`**.
       - **Vẫn đánh dấu `KILL = 1`** trên `FieldSessions` (nếu `!isDungeon`) / `DungeonFloorCache` (nếu `isDungeon`) và trả `ENS_UP = [{NO = spotNo, RP = "", KILL = 1}]` để con Puni chạy trốn biến mất khỏi bản đồ/tầng hầm ngục đúng OG.
   - **Line 544 (`FinishBattle` — cô lập Field/Dungeon):** Đổi `if (spotNo > 0)` thành `if (!(hasSession && session!.IsDungeon) && spotNo > 0)` để spot Dungeon (`NO=1..N`) không bao giờ ghi đè vào `FieldSessions` của Area trùng ID.

### 3.3. Tương thích Save Cũ (Legacy Save Migration)
- **Không cần migration DB:** Không thay đổi schema SQLite hay dữ liệu nhân vật lưu trong `PlayerGameState`.
- Mọi save đang kẹt tại Chương 6 (hoặc bất kỳ chương nào) ngay sau khi cập nhật server + CSV sẽ thấy ngay **`3112` `ぷにぷに？`** khi bước ra cánh đồng Albus (`POS=12024`, `12025`) hoặc vào tầng **`3F–10F`** của `10001 ゴブリンの巣穴` *(lưu ý OG: `1F/2F` là Flow `4/5` không có neo `POS=2000`; `3F–10F` là Flow `3/2/9/1` mang đầy đủ 5 neo `POS=2000`, và `6F` là WayPoint mở sẵn)*.

---

## 4. Client Caller, NGUI Buffer, Bundle/Cache & OG Quirk Audit

### 4.1. Caller `null` vs `[]` & Protocol Pitfalls
- **Pitfall #25 (`INV_ADD` 1:1 với `API.DR`):** Khi `KD = []` (Puni chạy trốn), cả `API.DR = []` lẫn `INV_ADD.RCK = []` đều rỗng (tỉ lệ `0:0`), `API.PT` vẫn chứa đầy đủ `BattleResultCharaInfoData` với `BF == AF` (+0 EXP) nên màn kết quả trận không NRE.
- **`EnemySpot.RP = ""`:** Giữ chuỗi rỗng (không null, không date sai format) để `EnemySpot.IsSpawnOK` chỉ kiểm tra `KILL != 1` mà không vấp `DateTime.Parse`.
- **Unassigned Dungeon Prefab Spawners (`SetSpawnerNO`):** Xác minh tại `exportAOJP.c:3719999–3720036`: client chỉ gán `NO` và đánh dấu active cho những prefab spawner khớp phần tử `DGN.ENS`. Khi `10001` có 5 marker `00002000_Spawner_Puni12` nhưng server chỉ gửi `0` hoặc `1` phần tử `POS=2000`, các marker còn lại nằm yên, không lỗi và không rò quái.
- **Anti-Desync Field Session Roll:** Nhờ lưu `HiddenByChanceEnemies` trong `FieldSessionState`, `OnEnterField` và `StartBattle` đọc cùng 1 snapshot; không có rủi ro client thấy `3112` nhưng server tạo trận `3101 Lv1`.

### 4.2. Kiểm tra Bundle / Art / Audio / Localization (`[Xác minh OG]` — Đủ 100%)
- **Model 3D Quái:** `Game/Enemy/Body/enemy031_11.dat` (`きんぷに`), `enemy031_12.dat` (`ぷにぷに？`), `enemy031_19.dat` (`ぎんぷに`), `enemy031_20.dat` **đều tồn tại đầy đủ trong cả JP PC Caches và EN OBB**, và đã có mặt trong `version.dat`.
- **Icon Vật phẩm:** `Icon/Item(_s)/icon_item(_s)_{10330002,10330003,10950004}.dat` **đều tồn tại sẵn** trong EN OBB / `CustomBundles`.
- **Texture xác minh thị giác:** Đã mở kiểm tra trực tiếp `AssetRipperExportFinal`: `Enemy031_12_01.png` là gradient **bạc ánh kim (chrome silver)**; `Enemy031_11_01.png` là gradient **vàng ánh kim (chrome gold)**; `icon_item_s_10330002.png` là viên bi **xám bạc ánh kim**.
- **NGUI / Localization:** Tên quái & tên vật phẩm đọc từ MasterData gốc; không vượt buffer UI, không đụng URL/cache/`Relaunch #2`.

### 4.3. Xác minh OG Client Quirks (Hành vi gốc của APK JP — KHÔNG can thiệp/hook)
1. **Nhận đúng `1` sát thương mỗi đòn (`Skill 9002` `メタルボディ`):** Hành vi gốc của APK JP (`EBattleEffectKind.eONE_DAMAGE = 0x89`). Độc & Thiêu đốt (`StateUpdate`) bỏ qua passive này cũng là hành vi gốc.
2. **Tự chạy trốn sau vài lượt (`Skill 6001` `逃走`):** Hành vi gốc của APK JP (`ActionTime >= 3.0`), không phải lỗi treo trận.
3. **Tên gọi `ぷにぷに？` vs `ぎんぷに`:** Trên bản đồ Albus và tầng 1–10 Dungeon, con Puni màu bạc tên chính thức là **`ぷにぷに？` (`3112`)** (tạo ra vật phẩm **`ぷに玉？` `10330002`**); bản **`ぎんぷに` (`3119`)** là biến thể tầng giữa hầm ngục (cũng màu bạc, HP=4, rơi `10330002`). Đây là thiết kế gốc của OG.

---

## 5. OG Data Provenance Matrix (Zero Fabrication)

### 5.1. `[Xác minh OG]` — Dữ liệu & Logic Đọc trực tiếp từ 5+3 Nguồn Gốc

| Hạng mục | Dữ liệu / Logic Đã Xác minh | Nguồn trích dẫn cụ thể |
|---|---|---|
| Ch.6 Bergamot Quest & Book | `100006001` → `100006002` nộp `10950004` (`魔法の書`); `RSP` gồm `2× 10330002` (`ぷに玉？`) | `atelier_online_data_unpack/public/jp/export/master/quest.json`, `item.json`, `adv/MQ_06_010.json`, `MQ_06_020.json` |
| Nguồn gốc `10330002` & `10330003` | `10330002` `DESC`: rơi từ `ぷにぷに？` gần Học viện; `200011011` `CONDITION`: `10330003 金ぷに玉` rơi từ `きんぷに` hạ tầng `ゴブリンの巣穴` | `master/item.json`, `master/quest.json`, `localization/Localization.csv` |
| Bộ ba Metal Puni Stats | `3112 ぷにぷに？` (`HP=4`, `SDEF/MDEF=9999`, `SKILL=[6001,9002]`, `031_12` bạc); `3119 ぎんぷに` (`HP=4`, `031_19`); `3111 きんぷに` (`HP=20`, `031_11` vàng) | `master/enemy.json`, `AssetRipperExportFinal` (`Enemy031_11/12/19`), `PC Caches` & `EN OBB` |
| Cơ chế 1-Damage & DoT Bypass | `Skill 9002` (`effect=137/0x89`) → `DefensePassiveSkillCheck` trả `0.0f` → `DamageCalculateSkill` kẹp tối thiểu `1`; `StateUpdate` Poison/Burn bỏ qua passive | `master/skill.json`, `dump.cs` (`EBattleEffectKind`), `exportAOJP.c:3172333,3173978,3186726` |
| Cơ chế Chạy trốn & `KD=[]` | `Skill 6001` (`effect=4`, `effectValue=3.0`) → `SkillAttack` chạy trốn khi `ActionTime >= 3.0`; `ReqBattleFinish` gửi `KD = KillEnemyList.ToArray()` | `master/skill.json`, `exportAOJP.c:3178069,3939723` |
| Vị trí Field Albus OG | `SpawnList_01_001.txt`: `POS=12024` `(-22,0,-114)` và `POS=12025` `(214,0,-116)`, meta `31/12/.../IsBoss=0` | `atelier_online_data_unpack/public/jp/export/SpawnList/SpawnList_01_001.txt`, `exportAOJP.c:3714643` |
| Neo Dungeon Prefab OG | `10001`: `POS=2000` (`Spawner_Puni12`); `100001`: `2004`; `30002`: `2000,2004`; `50001`: `2005` (`RarePuni`); `60002`: `2004` (`RarePuni`); `SetSpawnerNO` bỏ qua neo không gán | `EN OBB/assets/Dungeon/*/Generator/*.dat` (UnityPy), `exportAOJP.c:3719227,3719919` |
| Hydration Chỉ số Client | `MultiPlay_EnemyMemberData___ctor`: `GetFlag(28)==0` dùng `SPEC` server; `GetFlag(28)==1` dùng `EnemyInfo__GetParam` từ `master/enemy.json` | `exportAOJP.c:3315722–3315850`, `dump.cs` (`eTutorial.End_ForceTutorial = 28`) |

### 5.2. `[Thiếu Data OG / Server-Only]` — Đã Chốt bởi Người dùng (`v1.1` Approved)

> Toàn bộ bảng tỉ lệ spawn, tỉ lệ rớt đồ của quái và logic server-side không tồn tại trong bộ unpack/APK gốc (chỉ có trên server OG đã đóng). Toàn bộ 4 quyết định dưới đây đã được **user phê duyệt** và cấu hình 100% qua CSV.

#### Quyết định 1 — Tỉ lệ Spawn `3112` (`ぷにぷに？`) trên Cánh đồng Albus (`POS=12024`, `12025` trong `FieldEnemyZone.csv`) → **ĐÃ CHỐT: `Option F-A`**
| Phương án | Cấu hình CSV (`SpawnChancePct`) | Ưu / Nhược điểm |
|---|---|---|
| **✅ Option F-A *(ĐÃ CHỐT — Offline QoL)*** | **`100%`** (`POS=12024..12025, Lv=5, ForceSolo=1, Disabled=0`) | Người chơi ra ngoài Học viện thấy ngay Puni bạc, không phải reload bản đồ lặp đi lặp lại; có sẵn cột `SpawnChancePct` để giảm bất cứ lúc nào. |
| Option F-B *(Không chọn)* | `40%` roll mỗi lần vào Field | Cảm giác hiếm kiểu OG, nhưng tốn lượt reload. |
| Option F-C *(Không chọn)* | `20%` roll mỗi lần vào Field | Hiếm sâu kiểu MMO gốc. |

#### Quyết định 2 — Phạm vi & Tỉ lệ Spawn Bộ Ba Metal Puni trong Dungeon (`DungeonFloorRule.csv` + `DungeonAnchorAlias.csv`) → **ĐÃ CHỐT: `Option D-A @ 35%`**
| Phương án | Phạm vi Dungeon & Bậc Tầng | Cấu hình CSV |
|---|---|---|
| **✅ Option D-A *(ĐÃ CHỐT — Trọn Bộ Ba OG @ 35%)*** | Toàn bộ 7 Dungeon `PartsProcedural` chính (`10001`, `100001`, `20001`, `30002`, `50001`, `60002`, `70002`): **Thượng tầng (`1–10F`) → `3112`**, **Trung tầng (`11–20F`) → `3119`**, **Hạ tầng (`21F+`) → `3111`** | **`RareSpawnChancePct=35`**, **`RareMaxPerFloor=1`**, dungeon có neo OG (`10001`/`100001`/`30002`/`50001`/`60002`) chỉ spawn trên neo OG, `20001`/`70002` thay tối đa 1 slot thường. |
| Option D-B *(Không chọn)* | Chỉ `10001 ゴブリンの巣穴` (`POS=2000`) | Thu hẹp phạm vi. |
| Option D-C *(Không chọn)* | Trọn 7 Dungeon @ `RareSpawnChancePct=100` | Quá dày trên mọi tầng. |

#### Quyết định 3 — Pool & Tỉ lệ Drop của `3112`, `3119`, `3111` (`EnemyDropPool.csv`) → **ĐÃ CHỐT: `Option R-A`**
| Phương án | Cấu hình `EnemyDropPool.csv` | Mô tả |
|---|---|---|
| **✅ Option R-A *(ĐÃ CHỐT — Khớp chuẩn CSV hiện tại)*** | `3112` & `3119`: **`100%` `10330002` `ぷに玉？`** (`ForceRareChest=1`); `3111`: **`100%` `10330003` `金ぷに玉`** (`ForceRareChest=1`) | Nhất quán với quy ước `3112`/`1003112`/`3111` sẵn có trong CSV; diệt 2 con là chắc chắn đủ `2× 10330002` ghép `魔法の書`. |
| Option R-B *(Không chọn)* | Chia pool RNG `60%` / `40%` | Cần đánh nhiều trận hơn. |

#### Quyết định 4 — Xử lý khi Quái Hiếm Chạy Trốn (`Skill 6001` → `BattleFinishRequest.KD = []`) → **ĐÃ CHỐT: `Option E-A`**
| Phương án | Hành vi Server | Mô tả |
|---|---|---|
| **✅ Option E-A *(ĐÃ CHỐT — Strict OG)*** | `KD` non-null nhưng `Length == 0` → thưởng **`0` EXP / `0` Ether / `0` Drop** (`DR=[]`, `INV_ADD.RCK=[]`), bỏ qua kill/win/daily/passive/`q.BTL`, đánh dấu `KILL=1` biến mất khỏi map/tầng (`KD == null` giữ tương thích ngược) | Đúng 100% cơ chế Metal Puni OG (phải hạ gục trước khi nó chạy mới ăn được `ぷに玉？`). |
| Option E-B *(Không chọn)* | Giữ nguyên fallback cũ | Chạy thoát vẫn rớt đồ (lệch OG). |

---

## 6. Acceptance Criteria (`AC-01..AC-10`) & Verification Matrix

| ID | Hạng mục | Điều kiện Nghiệm thu Cụ thể | Tầng & Bằng chứng Bắt buộc từ `prd-online-tester` |
|---|---|---|---|
| **AC-01** | **Albus Field Spawn (`3112`, `F-A`)** | Khi gọi `POST /explore/field/Enter2` vào Area 1 (`Albus`), payload `API.ENS` luôn chứa cả **`POS=12024`** và **`POS=12025`** với `DF=3112, LV=5, RP=""` (`SpawnChancePct=100`); không có lỗi parse `FieldEnemyZone.csv`. | **Tier 1 (`SmokeTest`):** Assert `ENS` Area 1 chứa `3112` tại `12024` & `12025`. **Tier 2 (MuMu):** Ảnh PNG chụp trực tiếp con Puni màu bạc (`031_12`) đang di chuyển tại Albus gần Học viện (`12024`/`12025`). |
| **AC-02** | **Field Session Anti-Desync** | Nếu `SpawnChancePct < 100`, spot đã hiển thị trong `OnEnterField` phải được `StartBattle(spotNo)` nhận đúng `DF=3112` 100% số lần (không bao giờ rơi về fallback `3101 Lv1`). | **Tier 1 (`SmokeTest`):** Kiểm thử với `SpawnChancePct` < 100 lặp nhiều phiên: mọi spot có mặt trong `ENS` khi gọi `StartBattle` trả đúng `DF=3112`. |
| **AC-03** | **Dungeon Rare Anchor & 3-Tier Triad (`D-A @ 35%` + Guardrail `b`)** | Trên cả 7 Dungeon `PartsProcedural` chính (`10001`, `100001`, `20001`, `30002`, `50001`, `60002`, `70002`): Thượng tầng `1–10F` → `3112`, Trung tầng `11–20F` → `3119`, Hạ tầng `21F+` → `3111` (`RareSpawnChancePct=35`, `RareMaxPerFloor=1`). Với 5 dungeon có neo OG (`10001:2000`, `100001:2004`, `30002:2000|2004`, `50001:2005`, `60002:2004`): neo hiếm KHÔNG bị ghi đè bởi `normalPool`, và nếu `PI.ENS` không có neo hiếm *(ví dụ `10001 1F/2F` Flow `4/5`)* thì **KHÔNG được ghi đè slot quái thường** (chỉ `20001`/`70002` không có neo OG mới dùng fallback thay 1 slot thường); không xuất hiện `NO` trùng. | **Tier 1 (`SmokeTest`):** Gọi `floor/Create` lặp cho `10001` `1F`/`11F`/`21F` với `POS=2000` (`CNT=5`) + `2001..2004` (assert `2000` chỉ mang `3112`/`3119`/`3111`, count ≤ 1) VÀ gọi `10001` không truyền `POS=2000` (assert 0 rare puni ghi đè `2001..2004`), đồng thời test `20001`/`70002` fallback. **Tier 2 (MuMu):** Ảnh PNG chụp thấy Silver Puni `3112` bên trong `10001 ゴブリンの巣穴` tầng **`3F–10F`** *(đã kiểm chứng thực tế trên `6F` Flow `9`, vì `1F/2F` Flow `4/5` OG có `0` neo `POS=2000`)*. |
| **AC-04** | **BattleStart Solo, `SPEC.HP=4/20` & Guardrail `(a)`** | `StartBattle` trên `3112`/`3119` trả đúng `wave = 1` (`ForceSoloEnemyDfs`), `DR = 3` (`R-A`), `SPEC.HP = 4`, `SPEC.SDEF = 9999`, `SPEC.MDEF = 9999`; trên `3111` trả `wave = 1`, `DR = 3`, `SPEC.HP = 20`, `SDEF/MDEF = 9999`. **Guardrail `(a)`:** Quái thường trong Dungeon gọi `RollDungeonCompanionEnemyDf` không bao giờ kéo `3112`/`3119`/`3111` làm companion trong wave nhiều con. | **Tier 1 (`SmokeTest`):** Assert chính xác `ENM.Length == 1`, `DR == 3`, `HP == 4` (`3112`/`3119`), `HP == 20` (`3111`), `SDEF == 9999`, `MDEF == 9999`, và assert wave quái thường trong dungeon không bao giờ chứa `ForceSoloEnemyDfs`. |
| **AC-05** | **1-Damage Combat Thực tế trên Client** | Vào trận đánh `3112` trên MuMu Player 12: mọi đòn đánh thường/skill của nhân vật gây đúng **`1` sát thương**, thanh máu giảm `1/4` mỗi đòn và `3112` bị hạ gục sau đủ `4` đòn. | **Tier 2 (MuMu):** Ảnh PNG chụp số sát thương `1` hiển thị trong trận đánh `3112` + log `/battle/Start` & `/battle/Finish` xác nhận hạ gục `DF=3112`. |
| **AC-06** | **Drop `10330002` & `10330003` (`R-A`)** | Hạ gục `3112` và `3119` luôn rơi `10330002` (`ぷに玉？`); hạ gục `3111` luôn rơi `10330003` (`金ぷに玉`) từ Rương Vàng (`DR=3`); `API.DR` khớp 1:1 với `INV_ADD.RCK` và vật phẩm lưu bền vững trong SQLite DB. | **Tier 1 (`SmokeTest`):** Assert drop `3112`/`3119` → `10330002`, `3111` → `10330003`, `DR.Length == INV_ADD.RCK.Count`. **Tier 2 (MuMu):** Ảnh PNG màn kết quả trận hoặc túi đồ hiển thị `ぷに玉？` + query DB xác nhận item `10330002` tăng số lượng. |
| **AC-07** | **Xử lý Chạy Trốn (`KD = []`, `E-A` + Guardrail `c`)** | Gửi `POST /explore/{field,dungeon}/battle/Finish` với `KD = []` (mảng rỗng non-null): trả về `EXP=0`, `AET=0`, `DR=[]`, `INV_ADD.RCK=[]`, `SKL=[]`, `ENS_UP=[{NO=spotNo, KILL=1}]`; KHÔNG tăng `TotalKillCount`, `BattleWinCount`, `DailyMission` (`EnemyKill`/`BattleWin`/`BattleSkillUseWin`), `q.ENM`/`q.BTL`, KHÔNG gọi `EvaluateBattleFinishPassivesLocked` và KHÔNG gọi `AddWealthLocked` khi `gainedEther == 0`. Khi `req.KD == null` vẫn giữ tương thích ngược. | **Tier 1 (`SmokeTest`):** Test đủ `KD = []` (field + dungeon, kiểm tra stats/daily/quest `BTL`/wealth/drop đều giữ nguyên 0) và `KD = [1]` (kill thật). |
| **AC-08** | **End-to-End Giải cứu Softlock Chương 6 (Đúng Luồng User)** | Từ DB checkpoint đang đứng tại Main Quest Ch.6 **`100006002` `世界へのはばたき2`**: tự đánh Silver Puni lấy đủ `2× 10330002` → về Học viện điều chế **`10950004` `魔法の書`** tại Vạc Giả kim → nộp cho Bergamot (`100006002` chuyển `STT=4` Hoàn thành, mở tiếp bước/chương kế tiếp). | **Tier 1 (`SmokeTest`):** Chạy trọn chuỗi kill `3112` ×2 → `alchemy/Alter(10950004)` → `quest/Deliver(100006002)` → assert `STT=4`. **Tier 2 (MuMu):** Ảnh PNG chụp màn Điều chế `魔法の書` thành công + màn trả Quest `世界へのはばたき2` hoàn thành với Bergamot + DB state xác nhận `100006002` cleared. |
| **AC-09** | **Hồi quy Build, SmokeTest & Cô lập Field/Dungeon** | `dotnet build AOOfflineServer.sln --no-restore` (`0` Warning/Error); toàn bộ `AOOfflineServer.SmokeTest` (`Suite01..Suite20`) PASS 100%, `CatchAllCount == 0`; hạ quái Dungeon `NO=1..5` KHÔNG làm đổi `FieldSessions.KilledEnemies` của Field. | **Tier 1:** Output `dotnet build` & `SmokeTest` đầy đủ; assert riêng cô lập `!isDungeon`. |
| **AC-10** | **Hồi quy Tính năng Lân cận (Adjacent Audit)** | Không làm hỏng: (a) **New Game & Tutorial** (`Area 99`, `12001` Lv1 solo, `3` công thức đầu, đồ tân thủ `30029999`), (b) **Albus `200001008` Ch.1 Sorel quest spawn**, (c) **Mirror Area `101` `1003112`**, (d) **Dungeon `10001` 10F Boss `10202` & các tầng thường `2001..2004`**, (e) **Zero client exception/error** trong `ao_e2e.py audit`. | **Tier 1 (`SmokeTest`)** + **Tier 2 (`ao_e2e.py audit`):** Log audit `0` crash / `0` exception / `0` unhandled HTTP error. |

---

### Change History
- `2026-12-29` (`v1.0` — `Awaiting User Decision`): Khởi tạo GDD sau khi đối chiếu đủ 5+3 nguồn OG và mã nguồn `AOOfflineServer`.
- `2026-12-29` (`v1.1` — `Approved`): User chốt toàn bộ 4 quyết định Server-Only (`F-A` @ `100%`, `D-A` @ `35%` trọn 7 Dungeon `PartsProcedural`, `R-A` @ `100%` `ForceRareChest=1`, `E-A` Strict OG `KD=[]`); bổ sung 3 implementation guardrails `(a)` lọc `ForceSoloEnemyDfs` trong `RollDungeonCompanionEnemyDf`, `(b)` chỉ fallback thay slot thường khi `rareAnchorSet.Count == 0` (`20001`/`70002`), `(c)` bỏ qua `BattleWinCount`/`TotalKillCount`/`DailyMission`/`EvaluateBattleFinishPassivesLocked`/`q.BTL`/`AddWealthLocked` khi `killedEnemies.Count == 0`, đồng bộ vào `AC-01`, `AC-03`, `AC-04`, `AC-07`.
- `2026-12-29` (`v1.2` — `Approved`): Chính xác hóa chi tiết OG `dungeonInfo.json` (`10001` `iFlowIdList = [4,5,3,3,2,9,3,3,3,1,...]`) & EN OBB `Dungeon_00010001/Generator/`: `1F/2F` (Flow `4/5`: `00000004.dat`/`00000005.dat`) có `0` neo `POS=2000` (`PI.ENS=[[200004005,1],[2002,2],[2004,1]]`); **`3F–35F`** (gồm Thượng tầng `3F–10F`, Flows `1/2/3/8/9`) mới mang `5` neo `00002000_Spawner_Puni12`. Cập nhật Mục 2.3B, 3.3 và tiêu chí Tier-2 của `AC-03` (`3F–10F`, đã kiểm chứng live trên `6F` Flow `9`).
