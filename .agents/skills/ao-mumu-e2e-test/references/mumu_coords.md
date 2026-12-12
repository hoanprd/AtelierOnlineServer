# MuMu Player 12 (`960x540` Landscape) Coordinates & Operational Notes

Settings read automatically from `E:\PostGitHub\AOPrivateServer\launcher_settings.json` (`--vmindex 1`, `127.0.0.1:16416`, Frida `127.0.0.1:27042`, Package `jp.nhnpa.SJAO`).

## Screen Geometry & Safety Rules
- **Resolution:** `960 x 540` landscape.
- **Swipe Safe Zone:** ALWAYS keep `y1 >= 150` and `y2 >= 150`! Swipes starting/ending near top (`y < 150`) pull down the Android SystemUI / notification bar.
- **Title / Continue:** Tap center `(480, 270)` after `com/tuto/Summary` / title screen appears.
- **Dialog / ADV Advance:** Tap lower-right text box `(820, 480)`; ADV `Skip` top-right `(885, 36)` (only use `Skip` when re-running already-verified cutscenes).
- **Bottom Menu Bar (Academy / Home):** Menu button bottom-left `(72, 488)`.
- **Battle Result Pitfall:** Avoid tapping blindly near bottom-right `(905, 505)` when polling for battle completion — it clicks through `OK` before you can capture rewards. Use `ao_e2e.py battle-auto` which stops immediately upon `[RESP] BattleFinish`!

## Windows ADB / Frida Persistence Pitfalls
1. ADB `fork-server` on Windows exits if no process holds a socket/pipe; `ao_e2e.py start` handles `adb connect` -> `am force-stop` -> `adb reverse tcp:18180` -> `adb forward tcp:27042` -> `logcat` -> `run_frida_poc.py --seconds 0` in persistent OS processes.
2. NEVER run `adb kill-server` while a test is active; `ao_e2e.py stop --restore-db` kills children first, force-stops `jp.nhnpa.SJAO`, restores the active DB backup, and calls `adb kill-server` cleanly at the very end.
3. Original PC `Caches` (`E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches`, `3,946` files) and MuMu `Caches` must NEVER be deleted or modified.
