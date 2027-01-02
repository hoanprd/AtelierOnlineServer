---
name: ao-og-research
description: >-
  Reverse-engineer and cross-verify Atelier Online JP v3.15.3 (OG) client flows,
  MessagePack schemas, MasterData IDs, ADV scripts, drop tables, and AssetBundle
  references across the 5 JP sources and historical AO rebuild docs. Use BEFORE
  implementing any new chapter, quest, feature, drop pool, UI fix, or bugfix.
---

# AO OG Research & RE Workflow (JP v3.15.3)

Use this skill automatically whenever analyzing a game mechanic, new chapter (Ch.2+), quest, drop pool, UI behavior, client NRE/hang, or OG discrepancy.
In **PRD Online Game Studio**, this skill is primarily executed by **`Game Designer (prd-online-gd, Gemini Neon)`** to author the Pre-Implementation **GDD / Spec Contract + `AC-xx`** under `docs/gdd/*.md` (`prd-online-qa` only spot-checks OG sources if live evidence contradicts the GDD).

## Mandatory 5+3 Source Checklist

1. **Pre-flight context:** Check [HANDOFF.md](../../../../HANDOFF.md), [docs/session_report.md](../../../../docs/session_report.md), and [docs/feature_roadmap.md](../../../../docs/feature_roadmap.md) (mandatory for any roadmap phase/feature: verify status, available assets, and user-locked decisions) so you don't repeat prior work.
2. **Use [re_lookup.py](./scripts/re_lookup.py)** instead of ad-hoc one-off search scripts to query:
   - `tools/dump_arm64/dump.cs` (`class` command)
   - `E:\ProjectAO\GhỉraExport\exportAOJP.c` (`formatter` command)
   - `E:\PostGitHub\AO\Assets\Scripts` + `dump.cs` (`callers` command — finds every place the client reads a field!)
   - `E:\PostGitHub\atelier_online_data_unpack\public\jp\export\master\*.json` (`master` command)
   - `E:\PostGitHub\atelier_online_data_unpack\public\jp\export\adv\*.json` (`adv` command)
   - `AssetRipperExportFinal\ExportedProject\Assets\Resources\tutorialserverdata\*` (`tuto-sample` command)
3. **Also cross-check when needed:**
   - SpawnLists: `E:\PostGitHub\atelier_online_data_unpack\public\jp\export\SpawnList\`
   - AssetRipper scripts/prefabs: `E:\PostGitHub\LastestAtelierOnlineDataJP\AssetRipperExportFinal\ExportedProject\Assets\`
   - **EN OBB Archive (Read-Only):** `E:\PostGitHub\LastestAtelierOnlineDataJP\com.boltrend.atelieren-1.0.0.6` (`Unity 2017.4.30f1`, `33,427` files) — check here for missing JP PC Cache `Scene/MapArea/*`, `Game/TownMap/*`, `Dungeon/*`, `Game/Gimmick/*`, `Effect/Particle/*`, `Banner/*`, `Sound/Vo/ADV/*` (JP voices), or EN `Master/*.dat` cross-reference (`adventbattle`, `shop`, `hardmodeinfo`) before assuming an asset is unavailable. Never replace JP `Master/` or `ADV/` with EN!
   - Historical rebuilds & transcripts (`E:\PostGitHub\AO` and chat `b548421c...` / `77fc9913...` artifacts/logs)
   - User OG EN proof videos (`<LocalVideoReferenceDir>\AtelierOnlineVideoDocument\`, e.g., `%USERPROFILE%\Videos\AtelierOnlineVideoDocument\`)

## Pre-Implementation Spec Contract (Required Output)

Before writing server or bundle code, produce this concrete contract from verified source output (never from memory):

1. **Exact HTTP Route & Case:** Check `APIBase.GetActionName()` behavior (all tokens lowercased except the last action token; check for duplicate PascalCase/lowercase aliases).
   - Watch out for multi-word camelCase splits: `APIForgeQualitySummary` splits into `/forge/quality/Summary` (NOT `/forge/QualitySummary`)! Verify the exact string constructed in `APIBase.GetActionName()` / `exportAOJP.c`.
2. **Request & Response MessagePack 0-Based Schema:**
   - Base class `[Key(0..k)]` FIRST, then subclass keys!
   - Fixed array lengths (e.g., `CD_V` length `9`) & `[IgnoreMember]` fields (e.g., `PossessionInfo.CNT`).
3. **Client Caller Audit (Anti-NRE Check):**
   - Run `re_lookup.py callers <FieldOrType>` on `E:\PostGitHub\AO\Assets\Scripts` AND `dump.cs`.
   - Identify every field the client dereferences without a null-check (like `PartyMember.ROLE.ROLETYPE`, `HomeGachaBadgeInfo.GI`, `HuntStatusData.STS`, `UserInfo.URL = ""`).
   - **CRITICAL `null` vs Empty Array `[]` & Parse Audit:** Check whether the client tests `arr != null` then immediately indexes `arr[0]` without checking `Length > 0` (e.g. `PresentListItem.Init` `CHR[0]`, `AlterExecuteWindow.UpdateConfirm` `TRC[0]`), or calls `float.Parse` / `DateTime.Parse` on strings (`LWP`, `QuestBase.TL`). When true, return `null` (never `[]`) or valid formatted strings!
   - **Asset Completeness Check:** If a response triggers client `AssetBundleManager.IsLoad` without `ExistVersionInfo` guard (e.g. `BAL` -> `SkillCinema_*`, ADV voices -> `Sound/Vo/ADV/*`, TownMap/Dungeon/MapArea transitions), verify the exact bundle path exists across `version.dat` / `PC Caches` / `CustomBundles` / **EN OBB Archive** (+ raw buildable audio/SpawnList in `atelier_online_data_unpack`).
4. **OG MasterData & Progression Gating:**
   - Exact IDs from `master/*.json` (items, enemies, skills, charas, quests, gates, areas) — NEVER placeholder IDs.
   - Exact unlock triggers & tutorial flags (`eTutorial` in `dump.cs`), ensuring content beyond the active story chapter stays properly gated until earned.
5. **Client Deltas Expected:** Specify which common response blocks (`PTY`, `INV`, `INV_ADD`, `QST`, `WTH`, `GT`, `REG`, `ALC`, `PNT`, `TUTO`) the client `PostProcess` consumes.
6. **OG Data Provenance Matrix (Mandatory — Zero Fabrication):**
   - Explicitly classify every table, formula, spawn, level, drop pool, and constant into:
     - **Verified OG (Client/MasterData/Video):** Cite exact file & symbol/ID.
     - **Server-Only / Missing OG Data:** Explicitly flag `[THIẾU DATA OG / SERVER-ONLY]` whenever the 5+3 sources do NOT contain authoritative values (e.g. per-spot field enemy levels, server RNG rates, unshipped backend formulas). NEVER fabricate approximations disguised as OG; present concrete CSV-configurable options for user sign-off.
7. **OG Client Quirk Check (Before Patching):**
   - When investigating a visual/UI/rule anomaly, verify in `exportAOJP.c` / `master/*.json` whether it is original JP APK behavior (e.g. `#3EFFCF` Ether lerp color, `136/136` unisex hats, `未開放` quest ribbon before list rebuild). Report binary proof and let the user choose whether to preserve OG or patch.
8. **State-Machine, Boundary, Omit-vs-Flag & Cross-Field Invariant Checks (Learned `v1.0.1–v1.0.5`):**
   - **Full State-Machine & Cycle-Boundary Audit:** Never analyze only the reported symptom; inspect the entire lifecycle (`Idle → Running → Completed → Repeat`, `First / Mid / Last / Wrap (N→1) / Post-Clear / Cross-Area`, e.g., Treasure Hunt 4 waves, Day-7 LoginBonus sheet wrap `sheetId + 1`).
   - **Client Omit-vs-Flag Audit:** Verify whether the client actually checks status flags like `STA=1` / `KILL=1` or unconditionally reads/spawns every entry present in `GIM` / `SpawnList` (e.g., `GetGimmickSpot_Pos` ignores `STA=1` on `PartsProcedural` dungeons → omit inactive `QuestArea`).
   - **Cross-Field Invariant Audit:** For editors/GM tools/rewards, verify coupled field caps (`QTY ↔ QTYLM ↔ LVCAP ↔ LVBRK`, equip-only pools, `RCK` capacity guards, `int32` overflow, exact Client↔Server JSON DTO names/types).


## Cross-System Regression Impact Audit (Mandatory)
- Before proposing fixes across shared systems (`Quest`, `Recipe`, `Inventory`, `Tutorial`, `version.dat`), cross-check how existing Starter/Tutorial state (`10350001`/`10490001`/`20090001`, 3 tutorial commissions, rookie outfit `30029999`), active save migration, and client UI gating (`QuestMainListView` chapter max calculation, `QuestListView` omission padlocks, `DownloadVoice` bundle completeness) behave across transitions.
