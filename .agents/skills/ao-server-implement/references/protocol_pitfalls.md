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
