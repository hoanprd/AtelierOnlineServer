# Verified Atelier Online JP v3.15.3 Protocol & Client Pitfalls

Read before editing any DTO, Endpoint, or Starter/Progression state:

1. **`UserInfoData.URL` MUST be `""` (empty string, NOT null):**
   `Menu_Title.<MenuUpdate>m__7` opens the End-of-Service Refund window if `USER.URL != ""` (including `null`!).
2. **`HomeEnterResponse.QST` MUST be `null`:**
   OG uses delta-only `QST` in `home/Enter` (full list comes from `quest2/Summary`). Sending full `QST` in `home/Enter` re-queues `QuestAcheiveManager` on every load.
3. **`PartyMemberData.ROLE` MUST be non-null (`ROLETYPE = 1` for active party):**
   `EquipmentManager.<GetEditableMemberList>m__3` reads `x.ROLE.ROLETYPE` without a null-check. `null` causes an NRE black/empty freeze when opening `着がえ`.
4. **Other mandatory non-null collections:**
   - `HomeGachaBadgeInfo.GI`: non-null empty `Dictionary<string, List<object>>`
   - `HuntStatusData.STS`: non-null empty `List<HuntInfoData>`
   - `PartyMemberData.CD_V` & `CharaDetailExactData.CD_V`: fixed length `9` (`new int[9]`)
   - `BattleStartResponse.INV`: required (`MultiPlay_CharaMemberData.UpdateBattleChara` dereferences `INV`)
5. **Request nullable gotcha (`PartyEquipChooseRequest.CD_V`):**
   Main equip updates send `nil` for `CD_V`; keep `int[]? CD_V` nullable on requests and detect visual-only changes via `req.CD_V is { Length: 9 }`.
6. **Client route casing (`APIBase.GetActionName()`):**
   Client lowercases all path segments except the last token, e.g. `/aoserver/nat/api/home/party/equip/fav/Info`, `/sub/Info`, `/fav/Register`, `/fav/Erase`. Always map lowercase routes alongside any PascalCase variants (`/FavInfo`, etc.).
7. **Inherit + Key Order (`PossessionInfo.CNT` / `RewardInfoExt` / `EquipFavorite`):**
   Always verify base fields vs `[IgnoreMember]` in `exportAOJP.c` (`WealthInfo` has `[0]=DF, [1]=CHG`; `CNT` is `[IgnoreMember]`).
8. **New Game Starter State:**
   - Single hero only (`MMB.Count == 1`) until story quests recruit companions (`3=Sorel`, `4=Anise`, `5=Cresson`).
   - Rookie T-shirt & Shorts is `30029999` (`CATEG=32`, works for both `GEN=1` and `GEN=2`).
   - Manual battle item tray starts with `LIM = 2` and `LIST = []` (empty so tutorial populates it cleanly).
9. **Area 1 / Battle RNG Rules:**
   - `StartBattle`: forced solo (`1` enemy) for `areaId == 99`, `bBoss`, `eSize >= 2`, `3112`, or Lv1 starter `12001`; `1..3` wave otherwise; pre-roll chest tier `DR` in `{0, 1, 3}`.
   - `PickSpot` Area 1: unbuffed low quality `10..34` (`85%` `1★`, `15%` low `2★`), Fairy Powder buffed `40..72`, tool durability decrements `QUA -= 1`.
10. **`ReceivePresents` `PRD` semantics:**
    `PresentManager.CreateReceivedMessage` treats `PRD` entries as *failed* items (reason codes `97`, `113`, `99999`). Return empty `PRD = []` on success.
11. **Main Chapter Leakage via `QuestMainListView` (`quest2/Summary`):**
    `QuestMainListView__Init` sets `activeChapter = Clamp(Max(reachedChapters) + 1, 1, max)` from server `quest2/Summary`. Returning a locked Chapter `N` quest (`STT=1`, e.g. `100002001` before unlocking Ch.2) advances `Max + 1` and exposes Chapter `N+1` (e.g. Ch.3 `目覚めぬ少女`). Omit locked Main quests via `PruneIfLockedMain`.
12. **Side Quest Padlocks (`QuestListView` + `SideQuestPrerequisite.csv`):**
    `QuestListView` draws OG padlocks on locked Side Quest chains by checking which root/prerequisite quests are **omitted** from `quest2/Summary`. Define prerequisites data-driven in `config/table/SideQuestPrerequisite.csv`.
13. **ADV Voice Bundle Omission Hang (`Sound_Manager.DownloadVoice`):**
    If any `Sound/Vo/ADV/<folder>/*` bundle referenced by an active ADV (like `SQ_03_010` `[018] eVOICE_ADV_PLAYER`) is omitted from `version.dat`, `AssetBundleManager.Get == null` throws NRE before clearing `m_sLoadADVVoice`, leaving `IsPlayADVVoice() == true` and hanging the dialogue until Skip. Keep Ch.1–2 Main, `SQ_*`, and starter `CQ_*` ADV voices built in `scripts/build_tutorial_bundles.py`.
14. **Quest `RNK_PT` Reward, Inventory Sync & `StartQuest` `INV_ADD`:**
    Grant `MasterQuestEntry.RnkPt` (`RNK_PT`) to Wealth `DF=9999` (`アカデミーポイント`), call `SyncInventoryCounts(s.Inventory)` after item rewards, and return non-null `INV_ADD` from `home/quest2/Start` if a `GET` quest auto-completes on accept.
15. **`DegreeMissionInfo` Field Semantics (`com/mission/Title` & `QuestUnlockCondition`):**
    In `exportAOJP.c` (`QuestUnlockCondition__Init`, `DegreeMissionInfo__IsAchieve`, `MissionBar__Init`): `NOW` (`+0x0C`) is the **achieved step index** (`0, 1, 2, ...` compared against `UNLOCK[].STP` — e.g. `1` triggers red `✓ CLEAR`), `NXT` (`+0x10`) is the **active/next step index** passed to `MasterDegree.Find(DF, NXT)` (`IsAchieve` checks `NOW == NXT`), and `CNT` (`+0x20`) is the raw progress count (`"{CNT}/{BDR}"`, with `CMP` as `%` fallback). Never put raw counts into `NOW`.
16. **Field `TYPE=5012` (`Place`) `QuestArea` Requires `FieldData.GIM` Type 12 Entries:**
    `Game_Spawner_Manager__UpdateLatestQuest` looks up `MasterQuest.ARA[0].DF` (`15001`, etc., `SpawnList` Type 12 `eSpawnerKind.QuestArea`) inside `FieldData.GIM` via `GetGimmickSpot_Pos` / `GetGimmickSpot_No`. `ParseSpawnListForArea` must emit Type 12 spots as `GimmickSpotData { NO = pos, POS = pos, DF = 0, STA = 0 }` with `OC_*=1, WEA_*=1, KILL=0` so the glowing blue ring, `!` badge, and Action Button interaction appear on the field.
17. **Academy Permanent UI Button Lockout on NPC Quest Talk (`Academy_Manager.OnTalkStart`) & MuMu `libtcb.so` Dual-Mapping Trap:**
    - Across `libil2cpp.so` (`v3.15.3`), `Academy_Manager__OnTalkStart` (`+0x1481d9c`) is the **only** call site running `Util.SetEnableButton(Academy_Manager.gameObject, false)` (disabling all `34` `UIButton`s + `1` `UIToggle`), and `Academy_Manager__MenuUpdate` `case Adventure_Init (25)` (`+0x147f4ac`) is the **only** site re-enabling them. Because `Serif_Button1/Mark` fades out over `0.5s` (`TweenAlpha`, `Academy.unity` `fileID: 1729`) while `Btn00_Action_PaperMap` remains active/clickable, and `MenuUpdate` re-enables buttons ~2 frames (`32ms`) later in `Adventure_Init` before `ADVManager` covers the screen (`SQ_03_010`/`MQ_02_055` loads via `QuestTalker` after `npc/quest/Talk` returns), a fast/double tap during `Adventure_Wait (26)` re-enters `OnTalkStart`, permanently leaving all 34 buttons disabled (`Behaviour.m_Enabled = 0`) after `Quest CLEAR`.
    - **MuMu `libtcb.so` trap:** During `dlopen`, `libtcb.so` first creates a transient `r--` `ReserveAddressSpace` mapping (`+0x1a92000`, e.g. `0x256e000` bytes without a writable `.data` segment) before relocating/mapping the real `r--` + `rw-` `libil2cpp.so` segments. `Memory.patchCode` without post-write read-back can silently land on the wrong/transient range. Always filter `findIl2cppBase()` by verifying the `.data` offset (`+0x24b5900`) is writable (`w`), track `patchedCodeBase`, prefer `Memory.protect("rw-") -> Memory.writeU32 -> restore origProt` with read-back verification (`[AO-GCFIX][VERIFY OK] 12/12`), enforce `Frida Patch OK` in `ao_e2e.py run_audit`, and keep the 7 `OnTalkStart` words (`+0x1481dd8..+0x1481e1c`) patched both in [hooks/ao_frida_hook.js](file:///e:/PostGitHub/AOPrivateServer/hooks/ao_frida_hook.js) and on-disk in `/data/app/.../lib/arm64/libil2cpp.so` on MuMu.
18. **`home/grow/*` Response `INV` Filtering & Non-Null Requirements (`SortUtil.ComparePotion` NRE):**
    - `home/grow/chara/Show` MUST return non-null `PTY`, `WTH`, and `INV` (`PartyTopManager.<SetMode>m__4` / `TrainingManager.LoadChara`), and `home/grow/exceed/Info` MUST return `WTH`.
    - `home/grow/potion/{Info,Apply}`, `blazeartsmateria/{Info,Apply}`, and `food/{Info,Apply}` feed `res.INV.AllAndContainerConditional` directly into `SortUtil.ComparePotion` (`TrainingPotionWindow.UpdateInfo` / `TrainingBlazeMateriaWindow.UpdateInfo` in `exportAOJP.c`), which throws `NullReferenceException` when sorting items whose `MasterItem.GetSkill(DF, QTY)` is empty (e.g. raw materials `10710001` with `SPC=[]`). Return a filtered `INV` (`AoItemCategory.ExpPotion = 50`, `AoItemCategory.BlazeMateria = 56`, or active `FDM.RQ` item DFs; `NEW=0`, `EQU=[]`, `CD_EQU=[]`); `GameStateManager.ModifyResponseData` safely merges via `InventoryList.Add` without wiping unrelated client items.
19. **`EquipAccessoryData.NO` & Weapon `CATEG` Validation:**
    - `EquipAccessoryData.NO` uses 1-based indexing (`>= 1`). All weapon types (`20050017`, `20050018`, `20010023`, `20040018`) resolve to `CATEG = 20` (`AoItemCategory.WeaponRight`).
20. **Single UTF-8 BOM in Config CSVs:**
    - Keep exactly one UTF-8 BOM (`EF BB BF`) immediately before `//,` in `config/table/*.csv` and `config/master_override/*.csv`; double BOM breaks first-column header parsing.
21. **Single-Process Windows MuMu E2E & World Map `エリアリスト` Default State:**
    - Always execute multi-step MuMu E2E scenarios in one Python process calling `ao_e2e.cmd_start` ... `ao_e2e.cmd_stop(..., restore_db=True)` because Windows `run_command` terminates non-daemon child processes on command exit. When opening World Map via `でかける`, `エリアリスト` opens automatically by default — avoid tapping `(775, 495)` first unless `エリアリスト` is actually closed, or it will toggle the panel shut.
22. **Blaze Arts `BAL` Unlock Gating & `IsLoadCinemaAssets` Infinite Black-Screen Loop (`FadeI_B_Wait`):**
    - `Game_Manager__ControlWait_Wait` (`case 7` = `FadeI_B_Wait`, `m_areaStep = 4`) waits for `Game_BattleArea_MultiPlay__IsLoadCinemaAssets()` (`exportAOJP.c`) to return `true`. `IsLoadCinemaAssets` iterates `MultiPlay_BattleMemberData.BlazeArtsSkillList` and calls `AssetBundleManager.IsLoad("Direction/Skill/SkillCinema_" + skillId)` **without** first checking `ExistVersionInfo`.
    - Meanwhile `AssetLoader.IsNeedLoad` skips any bundle absent from `version.dat`, destroying the `AssetLoader` every frame while `IsLoadCinemaAssets` recreates it endlessly -> permanent black screen at `FadeI_B_Wait`.
    - In OG `master/chara.json` + JP `v3.15.3` `version.dat`, `SkillCinema_600101..600401` (Hero/Academy teachers `BA.LV = 100`) were never shipped; only the 16 Atelier guest alchemists (`DF=5001..5027` -> `skillcinema_601201..603705`, `BA.LV = 70` / `100` for Mimi) exist in `Caches`/`version.dat`.
    - Server (`EnsureBlazeArtsInitializedLocked` in `PlayerStateService.Grow.cs`) MUST enforce both `mmb.LV >= baEntry.Lv` AND `AoAssetStore.HasVersionPath("Direction/Skill/skillcinema_{skillDf}")`, and auto-prune invalid/premature `mmb.BAL` entries when loading legacy saves.
