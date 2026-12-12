---
name: ao-server-implement
description: >-
  Implement or fix AOPrivateServer (.NET 9, MessagePack 0-based protocol, SQLite,
  endpoints, and gameplay logic) in strict modular conformance with Atelier Online
  JP v3.15.3 (OG). Use whenever modifying C# files under src/AOPrivateServer/.
---

# AO Private Server Implementation Workflow

Before writing code, ensure a Spec Contract exists via the [ao-og-research](../ao-og-research/SKILL.md) skill and review [protocol_pitfalls.md](./references/protocol_pitfalls.md).

## 1. Where New Code Belongs (Modular Rules)

- **Protocol Models:** `src\AOPrivateServer\Protocol\` (`CommonModels.cs`, `AcademyModels.cs`, `TutorialAndFieldModels.cs`, or a clean new `<Domain>Models.cs`).
- **HTTP Endpoints:** Map routes in `src\AOPrivateServer\Endpoints\<Domain>Endpoints.cs` (`AuthAndHomeEndpoints`, `FieldAndDungeonEndpoints`, `BattleEndpoints`, `AlchemyAndShopEndpoints`, `QuestAndPartyEndpoints`).
  - **NEVER** add routes back into `Program.cs` (must stay a minimal bootstrap calling `AoServerApp.Build(args)`).
  - Use `ctx.Log(...)` so Tier-1 tests can silence verbose logs while live runs preserve full request/response telemetry.
- **Game State & Logic:** Put domain logic inside the matching partial class `src\AOPrivateServer\Game\PlayerStateService.<Domain>.cs` (`.cs` Core, `.Field.cs`, `.Battle.cs`, `.AlchemyAndShop.cs`, `.Quest.cs`, `.Equipment.cs`).

## 2. Protocol & Gameplay Rules

1. **0-Based MessagePack Arrays:** Every DTO `[Key(0..N)]` must match base-class fields FIRST, then derived fields in exact declaration order from `exportAOJP.c` (`*Formatter__Serialize`/`__Deserialize`).
2. **Nullable Request Optional Arrays / Non-Null Client Fields:** Check [protocol_pitfalls.md](./references/protocol_pitfalls.md) before touching `PTY`, `INV`, `QST`, `GT`, `REG`, or `HomeEnter`.
3. **OG Data Only:** Never invent placeholder item/enemy/quest IDs. Pull from MasterData / `atelier_online_data_unpack`.
   - Note: New Game rookie outfit before Academy enrollment is `30029999`; Academy uniforms `30020001`/`30020002` unlock via progression.
4. **Update Tier-1 SmokeTest:** Whenever adding a new endpoint, protocol field, quest, or mechanic, add an assertion in `tests\AOPrivateServer.SmokeTest\Program.cs`!

## 3. Mandatory Tier-1 Verification Gate (Before ANY MuMu Test)

```powershell
dotnet build E:\PostGitHub\AOPrivateServer\AOPrivateServer.sln --no-restore
dotnet run --project E:\PostGitHub\AOPrivateServer\tests\AOPrivateServer.SmokeTest\AOPrivateServer.SmokeTest.csproj --no-build
```

- **Expected:** `0 Warning(s), 0 Error(s)`, `FAIL=0`, and `CatchAllCount=0`.
- If you changed starter state or chapter unlock state, also regenerate checkpoints via `python scripts\ao_e2e.py checkpoints`.
