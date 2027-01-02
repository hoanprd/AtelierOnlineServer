---
name: ao-server-implement
description: >-
  Implement or fix AOOfflineServer (.NET 9, MessagePack 0-based protocol, SQLite WAL,
  endpoints, and gameplay logic) in strict modular conformance with Atelier Online
  JP v3.15.3 (OG). Use whenever modifying C# files under src/AOOfflineServer*/ or
  gameplay CSV configs under config/.
---

# AO Offline Server Implementation Workflow

Before writing code, read [docs/feature_roadmap.md](../../../../docs/feature_roadmap.md) (align with locked phase scope & EN OBB/server-only notes), ensure a Spec Contract exists via [ao-og-research](../ao-og-research/SKILL.md), and review [protocol_pitfalls.md](./references/protocol_pitfalls.md).

## 1. Where New Code Belongs (Modular Rules)

- **Shared Core (`AOOfflineServer.Core`):** `src\AOOfflineServer.Core\` (`Diagnostics\AoDiag.cs`, `Crypto\AoFileCrypto.cs`, `Paths\AoPathResolver.cs`, `Localization\LocalizationBinaryCodec.cs`, `Storage\AccountSaveModels.cs`, `IPlayerRepository.cs`, `PlayerDatabase.cs` WAL/FK/online backup).
- **Protocol Models:** `src\AOOfflineServer\Protocol\` (`CommonModels.cs`, `AcademyModels.cs`, `SocialAndBannerModels.cs`, `FieldAndDungeonModels.cs`, `BattleModels.cs`, `AlchemyAndGachaModels.cs`, `QuestAndPartyModels.cs`, `GrowModels.cs`, `HuntModels.cs`).
- **Config Engine & Enums:** `src\AOOfflineServer\Config\` (`GameConfigEnums.cs` for strongly-typed config enums, `GameConfigModels.cs`, `GameConfigStore.cs` implementing `IGameConfigProvider`, `CsvTableReader.cs`, `LocalizationStore.cs` implementing `ILocalizationProvider`). No static `.Default` singletons!
- **Data Config Tables:** `config\table\*.csv` + `config\master_override\*.csv` (**`49` loaded tables**: `43` non-ref `table/` + `6` `master_override/`, plus `2` `*Reference.csv` lookup files ignored by watcher; UTF-8 BOM, `,`, 2 header rows, leading `//` column). Obey `.gitattributes`: `config/{table,master_override}/*.csv` use **CRLF**, `localization/Localization.csv` uses **LF**. Update `config\table\EnumReference.csv` and `config\README.md` whenever adding enums/tables.
- **Opportunistic Split (`>1,000 L`) & Shared DTOs:** Prefer splitting cohesive additions into partial/sub-services or domain suites when extending files already `>1,000` lines (`GmToolService.cs`, `GameConfigStore.cs`, `FieldService.cs`, `AlchemyAndShopService.cs`, `Suite20`). Share tool/launcher DTO contracts in `AOOfflineServer.Core` or verify round-trip serialization tests.
- **HTTP Endpoints:** Map routes in `src\AOOfflineServer\Endpoints\<Domain>Endpoints.cs` using `AoEndpointExtensions` (`MapAoPost`, `Ok<TResp>`, `Error<TResp>`, `PopulateEnvelope`).
  - **NEVER** add routes back into `Program.cs` (must stay a minimal bootstrap calling `AoServerApp.Build(args)`).
  - Use `ctx.Log(...)` so Tier-1 tests can silence verbose logs while live runs preserve full request/response telemetry.
- **Game State & Logic (Acyclic Layer 0–4 DAG):**
  - Layer 0: `PlayerStateModels.cs`, `IMasterDataRepository` / `MasterDataRepository.cs`, `PlayerStateStore.cs` (per-player re-entrant lock + post-load / post-create / blaze-arts hooks).
  - Layer 1–3: `src\AOOfflineServer\Game\Services\*Service.cs` (`16` Domain Services: `Equipment`, `DailyMission`, `Degree`, `Recipe`, `WorldRule`, `Enhance`, `Grow`, `Event`, `Ranking`, `Quest`, `Treasure`, `AlchemyAndShop`, `Field`, `DungeonAndVillage`, `Battle`, `Economy`).
  - Layer 4: `src\AOOfflineServer\Game\PlayerStateService.cs` Facade.

## 2. Protocol & Gameplay Rules

1. **0-Based MessagePack Arrays:** Every DTO `[Key(0..N)]` must match base-class fields FIRST, then derived fields in exact declaration order from `exportAOJP.c` (`*Formatter__Serialize`/`__Deserialize`).
2. **Nullable Request Optional Arrays / Non-Null Client Fields:** Check [protocol_pitfalls.md](./references/protocol_pitfalls.md) (`#1–#45`) AND [protocol_pitfalls_post_v1.md](./references/protocol_pitfalls_post_v1.md) (`#46–#58`, `v1.0.1–v1.0.5`) before touching `PTY`, `INV`, `QST`, `GT`, `REG`, `HomeEnter`, `Hunt`, `Present`, `LoginBonus`, `Dungeon`, or `GMTool`.
3. **OG Data Only & Honest Server-Only Configs:** Never invent placeholder item/enemy/quest IDs, and never silently fabricate missing OG tables/constants. Pull verified data from MasterData / `atelier_online_data_unpack`; any user-approved server-only constant MUST live in `config/table/*.csv` with a clear Vietnamese comment noting it is configurable.
   - Note: New Game rookie outfit before Academy enrollment is `30029999`; Academy uniforms `30020001`/`30020002` unlock via progression.
   - **Idempotent Legacy Save Migration:** Whenever changing persisted state invariants (equipment ownership, `QTEXP`/`LVCAP`, `ALC.EXN`, `NEW` flags, `BAL`, Presents), add a named one-time migration token to `PlayerGameState.AppliedMigrations` via post-load hook (and pre-mark it in `CreateInitialState`), preserving player progress/items and locking a migration test in `AOOfflineServer.SmokeTest`.
4. **Data-Driven Sync (Source + Config):** Never hardcode new gameplay tables (drops, zones, quests, companions, shops, gacha, recipes, stats) in C#. Extend existing `config\table\*.csv` for new content, or add new CSV + C# enum (`GameConfigEnums.cs`) + `GameConfigModels`/`GameConfigStore` wiring (preserving auto-compile to `config\compiled\game_config.json` & `FileSystemWatcher` hot-reload) for new features.
5. **Portable Paths Only:** Never hardcode machine-local drive paths (`E:\...`) in Git-tracked C#, JSON, or scripts; resolve via `AoPathResolver` + `scripts\_ao_paths.py` + `appsettings.json` / gitignored `appsettings.Local.json` (including read-only asset roots such as `EnObbAssetsPath` for `com.boltrend.atelieren-1.0.0.6`).
6. **Update Tier-1 SmokeTest:** Whenever adding a new endpoint, protocol field, quest, mechanic, or CSV table/enum/override, add an assertion in `tests\AOOfflineServer.SmokeTest\Suites\Suite*.cs` (`Suite01..Suite24` / `26` files; supports `--suite <tag>` filter)!
7. **Clean-Tree Patch Builds:** Always check `git status --porcelain` before running `scripts\build_patch.py`; pass **`--from-git-head`** whenever local dirty CSVs (like user's `config\table\GachaBanner.csv`) exist so they never leak into release patches.

## 3. Mandatory Tier-1 Verification Gate (Before ANY MuMu Test)

```powershell
dotnet build AOOfflineServer.sln --no-restore
dotnet run --project tests\AOOfflineServer.SmokeTest\AOOfflineServer.SmokeTest.csproj --no-build
```

- **Expected:** `0 Warning(s), 0 Error(s)`, `FAIL=0`, and `CatchAllCount=0`.
- If you changed starter state or chapter unlock state, also regenerate checkpoints via `python scripts\ao_e2e.py checkpoints`.
- If you changed `config\master_override\*.csv` or `scripts\sync_master_csv.py`, also run `python scripts\sync_master_csv.py --dry-run`.


## Cross-System Regression Impact Audit & Adjacent Feature Checklist (Mandatory)
- Before & after editing shared code/config (`Quest`, `Recipe`, `Inventory`, `Tutorial`, `MasterData`, `AssetStore`), audit impact on New Game/Tutorial invariants, legacy SQLite auto-migration, and client bundle completeness (`SQ_*`/`CQ_*` ADV voices in `version.dat`), and lock invariants with assertions in `AOOfflineServer.SmokeTest`.
- **Adjacent Feature Regression Checklist (verify in BOTH SmokeTest & live E2E when applicable):**
  - Shop / Gacha / Economy edits → check existing Shop IDs aren't overwritten, `PresentBox` claims don't emit empty arrays, `Inventory`/`Container` counts & `NEW` flags stay valid, downstream `Alchemy`/`Equip` consumes rewarded/disassembled items cleanly.
  - Quest / Degree / Policy edits → check New Game Tutorial (`3` recipes, `3` commissions), chapter padlock boundaries (`QuestMainListView`/`QuestListView`), no premature Ch.(N+1) leak, cooldown/ticket deductions (`Clear` AND `Giveup`), and quest reward sync (`INV_ADD`, `WTH`, `PNT`, `FLG_ON`).
  - Village / Field / Dungeon / Battle edits → check `Field ↔ Village ↔ Dungeon` transitions, spot gathering & pool purity, `BattleStart`/`BattleFinish` area/quest boss scoping, WayPoint persistence, and `version.dat` bundle whitelist/blacklist rules.
- After completing and verifying any roadmap feature or phase step, update its status symbol (`✅/🟡/🟠/🔒/❌`) and notes in [docs/feature_roadmap.md](../../../../docs/feature_roadmap.md).
