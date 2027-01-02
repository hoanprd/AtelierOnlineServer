---
name: ao-mumu-e2e-test
description: >-
  Run automated Tier-2 live verification on MuMu Player 12 + Frida + AOOfflineServer
  using scripts/ao_e2e.py and deterministic SQLite checkpoints. Use whenever testing,
  debugging, or visually verifying client UI/VFX/cutscenes/audio/gameplay on the emulator.
---

# AO MuMu 12 Automated E2E Testing Runbook

**Mandatory pre-gate:** NEVER launch MuMu before Tier-1 passes (`dotnet build AOOfflineServer.sln` + `AOOfflineServer.SmokeTest` + `verify_bundle.py`).
**QA Model Rule (PRD Online Game Studio):** If delegating verification via **PRD Online Game Studio**, use `prd-online-tester` (**Gemini Helium** matching active chat effort, read-only) to execute live tests mapped to `AC-xx` in `prd-online-gd`'s GDD, and `prd-online-qa` (**Gemini Neon** matching active chat effort, read-only) for independent compliance sign-off (`GDD ↔ Diff ↔ Evidence`).

## 1. Never Manual-Loop Tap/Screenshot

- **DO NOT** run ad-hoc `tap -> wait -> screencap -> read image` loops via AI turns.
- **ALWAYS** use [scripts/ao_e2e.py](../../../../scripts/ao_e2e.py) + checkpoints in `tests/checkpoints/` + event-synced `wait-api` / `battle-auto` / `audit`.
- Reference UI coordinates and ADB/MuMu pitfalls in [mumu_coords.md](./references/mumu_coords.md).

## 2. Standard Live Test Workflow

### A. Quick Built-In Scenario
```powershell
python scripts\ao_e2e.py run smoke_login
```
Built-in scenarios: `smoke_login`, `equipment_check`, `newgame_splash`, `albus_battle`, `side_quest_verify`.

### B. Custom Targeted Feature Verification
1. **(If checkpoints missing or outdated)** Generate clean DB checkpoints:
   ```powershell
   python scripts\ao_e2e.py checkpoints
   ```
   Checkpoints available:
   - `00_fresh_newgame` (CharaCreate + `00_Field_Title` Academy Splash)
   - `01_field_tutorial_area99` (Area 99 Puni/Wolf Tutorial)
   - `02_post_ch1_albus` (Ch.1 clear, Gate 1 stamped, Area 1 ready, `妖精の粉`, Gacha/Shop equip)
   - `03_female_newgame` (Female `GEN=2` rookie parity)
2. **Start synchronized daemon** (ensures `frida-server` is running inside MuMu, backs up user's active DB to `tests/e2e_run/ao_private.db.pre_e2e.bak` when `--checkpoint` is provided, backs up `PlayerPrefs`, sets `adb reverse`/`forward`, clears `logcat`, starts server & Frida):
   ```powershell
   python scripts\ao_e2e.py start --checkpoint 02_post_ch1_albus
   ```
   - **Pre-flight `frida-server` check:** `ao_e2e.cmd_start` starts `frida-server` automatically via `ao_e2e.load_settings()["AdbExePath"]` (`su -c 'pidof frida-server || nohup /data/local/tmp/frida-server -D >/dev/null 2>&1 &'`). Never invoke raw `adb` from shell PATH; always resolve via `AdbExePath`.
   - **Testing on a copy of the user's real save (`ao_private.db`):** Copy `ao_private.db` to a temp path (e.g. `tests/e2e_run/cypha_e2e_copy.db`) and pass it via `--checkpoint <copy_path>` — `ao_e2e.py start` ONLY creates `ao_private.db.pre_e2e.bak` and backs up Android `PlayerPrefs` when `--checkpoint` is provided! Record `Get-FileHash -Algorithm SHA256` on `ao_private.db` before and after `stop --restore-db` to guarantee byte-for-byte preservation.
   - **Area Splash re-test (`ViArea`):** Client caches seen Area titles in Android `PlayerPrefs` (`ViArea`). Use `--reset-area-title <AreaId>` (or `python scripts\ao_e2e.py reset-area-title <AreaId>`) when testing first-visit area splashes without losing user prefs (`stop --restore-db` restores `PlayerPrefs` automatically).
3. **Sync on Server API Events** (exact sync, zero guesswork):
   ```powershell
   python scripts\ao_e2e.py wait-api "\[RESP\] HomeEnter" --timeout 75 --from-start
   ```
4. **Automate Real-Time ATB Battles** (never pause mid-battle to inspect PNGs!):
   ```powershell
   python scripts\ao_e2e.py battle-auto --timeout 90
   ```
5. **Capture ONLY 1–4 Keyframe Proof PNGs** (binary-safe `exec-out screencap -p`):
   ```powershell
   python scripts\ao_e2e.py cap tests\e2e_run\proof.png
   ```
6. **Mandatory Automated Log Audit** (`0 [CATCH-ALL]`, `0` HTTP 5xx, `0` Unity Exceptions, `Frida Patch OK : True`):
   ```powershell
   python scripts\ao_e2e.py audit
   ```
7. **Mandatory Clean Teardown** (always restore active DB unless intentionally keeping test state, and force-stop the game app **before** killing the server or removing `adb reverse` — **including ad-hoc/inline Python scripts**):
   ```powershell
   python scripts\ao_e2e.py stop --restore-db
   ```
   - For any custom/inline script that does not call `ao_e2e.py stop`, wrap cleanup in `finally:` to run `adb -s <AdbSerial> shell am force-stop <PackageName>` **first**, verify `pidof <PackageName>` is empty, and only then shut down `AOOfflineServer.exe` and remove `adb reverse` (prevents leaving `"サーバに接続できませんでした"` hanging on MuMu).

## 3. Cross-Feature Live Smoke Matrix (Mandatory)
- Never test only the single primary screen/button in isolation! Every Tier-2 live verification run MUST also smoke-check the directly coupled / adjacent flows on the isolated DB copy:
  - **Economy / Shop / Present edits:** Shop tab icons + purchase + adjacent existing rows + Present Box claim/close (no black screen) + Backpack/Container item count.
  - **Quest / Chapter edits:** Academy `HomeEnter` + `QuestMainListView` & `QuestListView` padlocks (no Ch.(N+1) leak) + downstream reward/flag unlock + Academy UI stays responsive on exit.
  - **World / Village / Dungeon edits:** `Field ↔ Village ↔ Dungeon` transition + shader/texture visual check (zero pink/black screen) + JP text parity (no untranslated EN labels) + combat & spot pick + `ao_e2e.py audit` (`0 [CATCH-ALL]`, `0` unexpected 404).
  - **Relaunch #2 Persistence Check:** Whenever APK, Title, `PlayerPrefs`, Banner URL, or AssetBundles change, close and reopen the game **without wiping `PlayerPrefs` or `Caches`** to catch fixed-buffer crashes (`Menu_Title` 12-slot cap) and cached-URL glitches (`UIBanner` `?lang=`).
  - **Clean-Machine & Real Patch Gate (Launcher / Server / Patch `.zip`):** Unpack the baseline Release `.zip` to a clean `%TEMP%` folder, **apply the actual `AO_Patch_*.zip`** (for patch releases), verify cold launch → click #1 responsiveness → clean DPI/UI PNGs → patched standalone server checks → normal `WM_CLOSE` AND forced `Stop-Process -Force` → `0` leftover processes (including bundled `adb.exe` without touching external ADB) and immediate folder deletion.
  - **Exhaustive Real-World Execution Rule:** Always execute every feasible real-world flow to completion before reporting `PASS`, including reproducing and verifying the **exact UI screen/action reported by the user** (e.g., live Alchemy craft UI, never substituting Shop Buy/API alone). Reserve `Phạm vi chưa kiểm / Giới hạn test` strictly for genuinely blocked, safety-forbidden, hardware-absent, or explicitly user-deferred scopes.

## 4. Scripted Execution, Anti-Pitfall & Windows Process Rules

- **Exact-Route-First (Never Guess URLs):** Before sending HTTP probes against the server or GMTool, grep the exact route from `src/AOOfflineServer/Endpoints/*.cs` (e.g., `POST /admin/gm/gacha/banner/save`, NOT `PUT /admin/gm/gacha/{id}`) to prevent fake `[CATCH-ALL]` counters.
- **Boundary, Wrap & Round-Trip Checks:** For cyclic/editor/config flows, explicitly test `0/1/Max`, wrap-around (`Day 7→1`), post-clear/cross-area, `GET → POST save → reload`, and legacy save clamping (`ID=1619` `QTY=120`).
- **DPI-Aware UI Capture & Self-Swap Polling:** Capture Launcher/GMTool UI with built-in flags (`--capture-ui <dir>`, `--capture-gm-ui <dir>`) rather than non-DPI-aware external `PrintWindow` (crops ~20% right edge at `125%` DPI). Never use `Start-Process -Wait` across a self-replacing patch relaunch — use `-PassThru` and poll by executable path.
- **Tunnel Stability & Overlay Hygiene:** Re-check `adb reverse --list` between long MuMu test stages, and dismiss startup overlays (`WebView: news/` `[X] (932, 26)`) before capturing clean Academy Relaunch #2 screenshots.
- **Mandatory Emulator App Force-Stop on Exit (No Hanging Popups):** Always run `adb -s <AdbSerial> shell am force-stop <PackageName>` inside a `finally:` block **before** shutting down `AOOfflineServer.exe` or removing `adb reverse` — even for ad-hoc/inline Python scripts that skip `ao_e2e.py stop --restore-db` — and verify `adb -s <AdbSerial> shell pidof <PackageName>` returns empty before reporting test completion (prevents leaving `"サーバに接続できませんでした"` disconnect dialogs hanging on MuMu).
- **Single-process `run` for automated flows:** Always put multi-step live verification inside `ao_e2e.py run <scenario>` (`NotificationTimeoutSeconds=180`) rather than calling `start` in one shell command and tapping in later commands — Windows `run_command` terminates non-daemon child processes spawned by finished commands.
- **Post-Ch.1 Guide (`First_UnlockChapter`):** The `02_post_ch1_albus` checkpoint triggers Peppermint's unlock-condition tutorial, which closes its 2-page LESSON popup (`次へ>` `(745, 324)` -> `閉じる` `(905, 508)`) by sending `com/tuto/Finish` with `finishedDF=45` (not `46`).
- **Always inspect proof PNGs visually** via `read_file` alongside `audit` — `EXIT=0` alone does not verify UI state if an ADB tap landed slightly off-timing.
