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
23. **Area 10+ `SpawnList` Normal Spawner ID Threshold (`pos >= 100_000_000`):**
    Normal enemy spawners in Area 10+ (`妖精郷`) use 6-digit IDs (`102001..102010`, `segs[9] == 0`), whereas quest/boss spawners use 9-digit IDs (`>= 100_000_000`) or `segs[9] != 0`. Never classify `pos >= 100_000` as quest-only or Area 10+ field `ENS` will be empty.
24. **`PresentListItem.Init` Empty-Array Crash & 1:1 Present Splitting:**
    `PresentListItem__Init` checks `info.CHR != null` (and `ITEM`/`WTH`) then immediately indexes `[0]` without checking `.Length > 0`. Returning `CHR = []` throws `IndexOutOfRangeException`, empties the Present Box, and freezes Academy UI on close. Always split each reward into its own `PresentInfoData` (1:1), set unused `ITEM`/`WTH`/`CHR` arrays to `null` (never `[]`), and normalize legacy DB presents via `NormalizePresentsLocked`.
25. **`BattleResultInfo.UpdateItem` `INV_ADD` Must Match `API.DR` 1:1:**
    The battle reward UI spawns chest icons from `API.DR.Length` but iterates `INV_ADD.All` when opening them. Mixing quest completion reward items (`CompleteQuestLocked` / `TryAdvanceGatherQuestLocked`) into `INV_ADD` causes `ArgumentOutOfRangeException`. Keep `INV_ADD` strictly 1:1 with `API.DR`, and sync quest/party item additions via `INV = s.Inventory` (`InventoryList__Add` deduplicates by `ID` cleanly).
26. **Active Weapon Skills Require Equipped Items in `INV.EQU` (`SyncEquipOwnershipLocked`):**
    `GameUtil.GetSkillList` reads equipped weapon skills strictly from `INV.EQU` (`PLC=3, EC=charaDf`). Leaving an equipped weapon in `INV.RCK` makes its in-battle skill slot show `NONE`. Maintain bidirectional `RCK/CON/CD_EQU <-> EQU` deduplication in `SyncEquipOwnershipLocked`.
27. **`home/gate/Info` Must Include `INV` for OG Over-Capacity Blocking (`CNT > SZ`):**
    The client checks `RCK.CNT > RCK.SZ` (e.g., `101/100`, strictly `>`) using `INV` returned by `home/gate/Info` before opening World Map (triggering Bergamot's `ADV/full_ruck.dat`). Omitting `INV` lets over-cap players walk out to the field.
28. **Day/Night Companion Mixing (`TimeMask12`) & Gender Equip Gating (`MasterItem.IsEnableOK`):**
    - `APIBattleStart.Request` only sends `BT` (no client clock); never mix narrower-time companions (e.g. daytime-only `401 グレイウーズ` on Area 1) into a 24/7 spot (`3101 ぷにぷに`) — enforce `IsCompanionTimeCompatible(leadMask, compMask)`. (Area 10 `妖精郷` has `eSunlightKind=2` fixed sunlight and 24/7 `111111111111` masks.)
    - `MasterItem.IsEnableOK` checks `EQU_GND` (`GEN -> ENB`, with `30029999` rookie exception): in OG `item.json`, `136/136` hats (`CATEG=31`) are Unisex (`ENB=1` for both genders); only specific body armors (`CATEG=32`) are gender-locked.
29. **`OverwriteSkillWindow` (`特性変更` `/alchemy/overwrite/PickTrait`) Anti-Freeze Contract:**
    `OverwritePickTraitResponse` MUST return non-null `INV` (items with `TRT > 0 && EC == 0` in `RCK`/`CON`), `WTH`, `WTH_COSTS` keyed by **`item.ID.ToString()`** with both `TYPE=2` (Ether `500 * lv * rar`) and `TYPE=4` (Fairy Spoon `2 * lv * rar`), and `ENABLED_TRT` from `skill.json` (`iInventoryKind == 0`, `375` traits). Returning `INV = null` throws NRE inside `OnChangeFeed` on first `+` click and permanently breaks the `+` button after closing.
30. **`APIBase.GetActionName()` Multi-Token Route Split (`/forge/quality/*`) & `Lv50` Limit Flood Guard:**
    `APIForgeQualitySummary` maps to `/forge/quality/Summary` (NOT `/forge/QualitySummary`). Quality Limit Break (`DF=86` `リミットフラッド`) lifts `QTYLM` `100 -> 120` only when `QTY >= 100 && STT.LV >= 60 && QTYLM < 120`, and `CanCharacterEquip` blocks characters `< Lv 50` from equipping `QTYLM > 100` gear.
31. **OG Alchemy `Confirm` Anti-Crash (`TRC = null`, `LWP`, `品質上昇 127` `MAT`-Only, `1x` Spoon):**
    - `AlterExecuteWindow__UpdateConfirm` checks `if (TRC != null && TRC.Length < 2) var x = TRC[0];` and `AlterCandidateSkillItem__Init` runs `float.Parse(LWP)`. Return **`TRC = null`** (NEVER `[]`) when no compatible candidates exist, format `LWP` with `CultureInfo.InvariantCulture` (`"1"`, `"0.5"`, `"0.333"`), and set `LW = 1` iff `TRC.Length == 1` (`確定`).
    - `品質上昇` (`effect=127`, `category=33`) boosts quality ONLY from `MAT` slots (NEVER `FREE`), and is excluded from consumable (`CATEG 12..16`) `TRC` output (allowed on `CATEG=11` intermediates). Synthesis Spoon cost is **`1x` (`skillLV * rarity`)** (vs `2x` in `特性変更`).
32. **`BattleFinish` Passive Skills (`USSKL` -> `SKL`: `181`, `117`, `118`):**
    - Always validate `(CHARADF, SKILLDF)` ownership & stack count against active `FRM` members' `EQU` (`TRT` + best `SPC` tier `<= QTY`) and non-overridden `chara.json` skills.
    - For `118` (`eTREASURE_ADD`): non-Boss only, non-stacking, and when active, server MUST emit `2 * N` matching chest drops in `DR` & `INV_ADD` because `BattleResultInfo__Init` truncates with `RemoveRange(DR.Length / 2, DR.Length / 2)` and stamps `x2`.
    - For `181` (`eBATTLE_EXP_UP`): client only displays the passive toast for `skill.category < 1` (character passives); gear traits (`cat=35`) still apply EXP silently.
33. **`PresentInfo.ICON` Must Be `0` (Default Gift Icon) or a Valid `wealth.json` `DF` (Never an `item.json` `DF`):**
    `PresentListItem.Init(PresentInfo info)` in `exportAOJP.c` treats ANY `info.ICON != 0` strictly as a `wealth.json` key (`MasterWealth.Find(info.ICON)`) with zero null check (`ICON == 0` renders the default gift box `UIDefine.GetWealthIconPath(8)`). Setting `ICON = itemDf` (e.g. Day 3 `LoginBonus.csv` Item `10510001 妖精の粉`) throws `NullReferenceException` inside `PresentListItem.Init`, renders the Present Box empty, and freezes the Academy UI upon closing. Always set `ICON = 0` for Item presents, guard Wealth presents with `knownWealthDfs.Contains(df) ? df : 0`, and auto-repair legacy DB presents in `NormalizePresentsLocked`.
34. **`Game_Chara_BA_Base+<AnimLoad>` Harmless OG NRE (`IsExistAsset == 0`):**
    When entering battle with characters whose extra animation bundle check returns `IsExistAsset == 0` in the APK's async coroutine, `Game_Chara_BA_Base+<AnimLoad>` logs a swallowed `NullReferenceException` without stalling combat. All `44/44` Chara anim bundles already exist in PC Caches; treat this as a benign OG quirk and do NOT add a Frida patch.
35. **Dungeon `QuestArea` Dual Match, Custom Boss Anchors & `UnlockGate.NA` (`bDummy == 1`):**
    - `Game_Spawner_Manager__UpdateLatestQuest` matches `masterQuest.ARA[0].DF == GimmickSpotData.POS == SpawnerData.m_pos`. When EN OBB dungeon prefabs (`70002`, `70003`, `10001`) lack native `ARA` anchors, pair server-side `DungeonAnchorAlias.csv` with `MasterOverride_Quest.csv` (`ARA[0].DF` synced into `CustomBundles/Master/Quest/quest`). Custom floor Boss anchors live in `DungeonConfig.csv` `BossAnchorPOS` (`60002=2006`, `70002=402007`, `70003=502007`, Extra `8020001` uses `850000000/850000001`); `AoQuestType.Place` quests like `200040003` may carry trailing `TALK` with `DF == 0` that must auto-satisfy on `ActivateDungeonGimmick`.
    - `Game_UI_GateMap_GateListGateBarList__MakeObject` displays **`UnlockGate.NA`** from server `UnlockGateList.LIST` directly in `UILabel.set_text` (only Area 1 front gate and HardMode start portals `-3..-6` read `MasterGateInfo.strName`). Always skip `bDummy == 1` duplicates in `gateInfo.json` (`DF=14`: `"妖精郷"`, NOT `"妖精郷へ"`), and auto-backfill blank/dummy `UnlockGate.NA` in `NormalizeGatesLocked`.
36. **`SpawnList_90_001.txt` (`Area 90` Advent) Weather/Time Masks & Debug Spawns:**
    The raw OG `SpawnList_90_001.txt` sets weather mask `00000` (and empty time mask) on boss anchors `810010001..810010005` alongside debug spawns (`1103`, `1503`, `11504`, `10409`, `10306`). When emitting `Area 90` `ENS`, strip those 5 debug entries and force `OC_00..OC_22 = 1` and `WEA_FIN..WEA_AFR = 1` on the bound active Advent season bosses.
37. **`RewardInfo` 6-Key Schema (`RankingRewardItemData`):**
    Verified in `exportAOJP.c` (`RewardInfoFormatter__Serialize` calls `WriteFixedArrayHeaderUnsafe(..., 6)`): exact 0-based order is `[0]=TYPE, [1]=DF, [2]=CNT, [3]=QTY, [4]=TRT, [5]=LV`.
38. **`Dungeon 10002` (`花の妖精郷`) All-Floor Spawners & Retiring Legacy `spawn01` Override:**
    - EN OBB prefabs `dungen_00010002_00000001..00000005.dat` include `800014000_QuestArea` and all 7 spawners `800014008..020` on **every** floor, so server-side floor gating (`1F`/`3F`/`5F`) in `PlayerStateService.DungeonAndVillage.cs` is mandatory.
    - Do **NOT** re-introduce a `CustomBundles` override stripping `10012..10014` (`Dungeonenter_10002`) from `spawnlist_01_001.dat`: `PC Caches` already ships the authentic JP `spawnlist_01_001.dat`, `dungeonenter_10002.dat`, and both fairy-ring FX bundles, and `DungeonConfig.csv` (`UnlockQuestDF=800014006`) gates entry server-side.
39. **`UIBanner.Regist` HTTP PNG Caching, Missing `90_field_title.dat` & `Battle_Result_Special` Placeholder:**
    - `UIBanner.Regist(http://127.0.0.1:18180/banners/*.png)` downloads banners via `UnityWebRequest` (passes cleanly through `ao_frida_hook.js` cleartext hook) and caches them under `CachesDirectoryPath`.
    - `AreaTitle__Download_c__Iterator0__MoveNext` gracefully skips (`isPlaying=false`) when `90_field_title.dat` is absent, so `Area 90` loads cleanly without hanging.
    - `Battle_Result_Special.prefab` ships literal placeholder `mText: 1,242,518` (lines 21482, 21646); on wipe (`SCR=[30001, 0]`, `KD=0`), seeing `1,242,518` on the result screen is an OG client quirk, NOT a server `MRS` bug.
