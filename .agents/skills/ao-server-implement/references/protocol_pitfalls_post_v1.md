# Post-v1.0.0 Verified Pitfalls (`v1.0.1 → v1.0.5`, `#46–#58`)

Continuation of [protocol_pitfalls.md](./protocol_pitfalls.md) (`#1–#45`, kept at `22.8 KB` to stay safely below the `24 KB` rule cap). Review both files before modifying Quest, Dungeon, Treasure Hunt, Economy, LoginBonus, GMTool, or Patcher flows.

46. **Placeholder Rod `20050001` & `RetroactiveGetQuestCheck` (`TYPE=5009`, `v1.0.1 §48`):**
    - `20050001` (`コモンロッド`, `KANA="読み仮名"`) ships a sword texture byte-identical to `20010002` in JP/EN archives. Never auto-pick `OrderBy(Df).FirstOrDefault()` for starter weapons — resolve via `config/table/CharaStarterWeapon.csv`, and keep `force_overrides` (`20050001 → 20050018`) in sync between `build_tutorial_bundles.py` and `build_gm_icons.py`.
    - With `RetroactiveGetQuestCheck = 0`, `TYPE=5009` (`GET`) quests must NOT auto-clear on accept from existing inventory; advance via `TryAdvanceGetConditionsLocked` on acquire (`Shop`/`Alchemy`/`Gather`).

47. **Metal Puni Triad (`3112/3119/3111`), 1-DMG `HP` & Strict OG Escape (`v1.0.2 §51`):**
    - Do NOT clamp enemy HP to `Math.Max(10, ...)` — Metal Punis have `HP = 4` (`Math.Max(1, ...)`). Keep `3112|3119|3111|1003112` in `ForceSoloEnemyDfs` (excluded from companion rolls) and disable `FieldEnemyZone` chance desync by rolling once under `lock (fs)` (`HiddenByChanceEnemies`/`ChanceRolled`).
    - When `BattleFinish` receives non-null empty `KD=[]` (escaped), emit `0` EXP/Ether/Drop/Win/Kill/Daily/Passives/`q.ENM`/`q.BTL` while still marking `KILL=1` (`KD==null` preserves legacy behavior). Guard `FieldSessions.KilledEnemies` with `!session.IsDungeon`.

48. **`SpawnList` Quest Boss 0.00m Overlap (`v1.0.2 §52`):**
    - Client `Game_Spawner_Manager__SetSpawnerNO` does NOT hide normal spots sharing X/Z coords with Quest Bosses (`Area 1 100003003↔12026`, `Area 3 200013007↔20030`, `200016008↔20023`). Hide `POS < 100_000_000` within `QuestBossOverlapHideRadius` (`GlobalConfig.csv = 5.0`) around live `KILL == 0` bosses (`POS >= 100_000_000`, `key != 90`, preserving `replacedQuestPosSet`).

49. **Multi-Token Routes (`/com/hunt/member/Choose`, `/home/shop/gacha/lot/P`) & 5-Slot Sparse Hunt Formation (`v1.0.2 §52`):**
    - `APIBase.GetActionName()` splits `APIComHuntMemberChoose` → `/com/hunt/member/Choose` and `APIHomeShopGachaLotP` → `/home/shop/gacha/lot/P` (keep PascalCase aliases too).
    - `UI_Treasure_Root.prefab` has **5** slots (`NO = 1..5`), NOT 4. Preserve original sparse `NO` values (e.g. `[1, 3]` or `[2]`) using two-pass `NormalizeFormation`.

50. **LAN `ao_server_url.txt` NO-BOM, ADB Dedup & `dumpsys` Activity Guard (`v1.0.2–v1.0.3 §52/§54`):**
    - Java `String.trim()` does NOT strip UTF-8 BOM `\uFEFF`. Always write `ao_server_url.txt` with `new UTF8Encoding(false)` (and keep `\uFEFF` stripping in `AoUrlRewriter.java`).
    - Deduplicate multi-port emulator aliases via `boot_id → android_id → ro.serialno`, protecting `_activeGameSerial` from `adb disconnect`.
    - `pidof`/`ps` alone gives false positives on headless/Recents Android processes; validate live activities with `AdbActivityParser.HasLiveActivityInDumpsys` (`dumpsys activity activities`, fallback `(true, pid)` on parse failure).

51. **`PatchService` Self-Swap CWD Lock & Rollback Journal Order (`v1.0.2 §52`):**
    - Reset `Environment.CurrentDirectory = appRoot` before `CleanupStaging` (with retries), set `WorkingDirectory = appRoot` and `start "" /D "{appRoot}"` in the relaunch batch so `_patch_staging\` is never locked.
    - Stage `.new`/`.cmd` **before** calling `WriteInstalledVersion`, and register `server/version.json` + `.new`/`.cmd` inside `appliedCopies` rollback journal.

52. **Ch.7 Cross-Area `ARA.DF` Scoping & Restart Persistence (`v1.0.3 §54`):**
    - Filter `q.ARA` via `MasterQuestCatalog.IsAraConditionMatchingArea` in **both** `FieldService.BuildFieldData` AND sibling `DungeonAndVillageService.BuildFieldDungeonPayloadLocked` (`dCfg.ReturnArea`).
    - Persist `LastRoomId`/`LastAreaId` on `PlayerGameState` in SQLite so `ResolveRoomArea(rid, acc)` survives server restarts mid-Field.

53. **Gacha `LVCAP = GRD * 10` (`10★/Lv100`) & Duplicate Candy `×10` (`v1.0.2–v1.0.3 §53/§54`):**
    - Sync `LVCAP = GRD * 10` on Gacha recruits (keeping Story Companion Join `2★/20`); cap `ResolveMaxGrade` at `<= 12` (matches native `6+6` star grid / `13+` SubEquip slots) with idempotent one-time raise-only migration `"chara_lvcap_sync_v1"`.
    - `GlobalConfig.csv` `GachaDuplicateCandyCount = 10` matches `Dir_Gacha.unity` `mText="×10"` and `chara.json GROW`.

54. **Treasure Hunt `Repeat-Instant` Snapshot, `Idle LEFTTM`, 2-Way `ROLETYPE` & `RCK` (`v1.0.3–v1.0.4 §55/§57`):**
    - On `StartHunt(Immediate)`, snapshot `completedMembers` **before** `ResetHuntSlotLocked` so `HFM.FRM` matches `RSLT.PT` (prevents `m_vModel[0]` `ArgumentOutOfRangeException` black screen).
    - Return `LEFTTM = durSec` when `STS == Idle` (keeping `BuildIdleSlotHuntInfo` at `0`) so departure-confirm `即帰還` shows real Cole/Ticket cost.
    - Exclude Hero (`DF=1`), Battle Party (`ROLETYPE=1`), and active Hunts (`ROLETYPE=2`) symmetrically across `Recommend`, `member/Choose`, `party/member/Choose` (all 4 routes), and `Status`; return `HRT=[0,0,0]` when empty/`ESS<1`; push reward equips (`EC=0`) into **`RCK`** (not `EQU`).

55. **Limit-Flood `QTY=101..120` Crash (`ID=1619 フェイスヴェール`, `v1.0.4 §59`):**
    - `CompositeEquipInfo.Init` builds `vEXPTable = [101..120]` when `QTY > 100`; calling `SetEXP(..., maxLV=100)` throws NRE in `装備強化`.
    - Always grant `QTYLM=120, LVCAP=70..80, LVBRK=5..6` for equips with `QTY 101..120` (clamp non-equips `<= 100` & Gacha Disassemble `<= 100`). Run `"equip_qtylm_sync_v1"` **before** `SanitizeEquipModelLocked`, passing `allowAlreadyEquippedLimitFlood = true` on load so already-equipped legacy items aren't stripped from `<Lv50` characters while new equips still require `Lv >= 50`.

56. **`APIHomePresentReceive` Over-Limit OG Contract vs Shop (`v1.0.4 §59`):**
    - `PresentManager__OnReceiveReceive` expects **`ERR=0, POP=null, PNT=remaining (non-null), API.PRD=[{ ID, REASON=113 }]`** (`REASON_OVER_LIMIT = 0x71`). Returning `ERR=1` prevents `PNT` refresh; returning `POP` alongside `PRD` spawns duplicate popups. (`BuyShopComItem` keeps `ERR=1 + POP`.)

57. **Day-7 Login Bonus Wrap Freeze & Degree Composite Keys (`v1.0.5 §62`):**
    - On Day 7 of a repeating 7-day `出席簿` cycle, emit the next sheet preview (`sheetId + 1`) so the client closes cleanly instead of freezing on the board.
    - Degree titles use composite keys `MST_degree_{DF}_NAME` / `MST_degree_{DF}_r{row_idx}_NAME` (`1,647` keys); watch CRLF vs LF (`DegreeMissionRules.csv` CRLF in Git checkout, `Localization.csv` LF).

58. **Dungeon `PartsProcedural` Omit `QuestArea` & GMTool DTO / WinForms Traps (`v1.0.4–v1.0.5 §58–§62`):**
    - Client `GetGimmickSpot_Pos` ignores `STA=1` on `QuestArea` inside `PartsProcedural` dungeons — **omit inactive `QuestArea` entries from `DGN.GIM`** and gate floors per quest via `FloorQuestGate` (`DungeonAnchorAlias.csv`).
    - GMTool DTO traps fixed in `eb03db6` / `DEF-1`: `equipped.ac` is `List<long>` (not object), `DispOrder` string/int mismatch, `MailWithdraw` nullable `long?`, `POST /admin/gm/gacha/banner/save` (NOT `PUT /admin/gm/gacha/{id}`), and `AtelierButton` visual setters must call `Invalidate()`.
