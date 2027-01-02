# MuMu Player 12 (`960x540` Landscape) Coordinates & Operational Notes

Settings read automatically from `launcher_settings.json` in the workspace root (`--vmindex 1`, `127.0.0.1:16416`, Frida `127.0.0.1:27042`, Package `jp.nhnpa.SJAO`).

## Screen Geometry & Safety Rules
- **Resolution:** `960 x 540` landscape.
- **Swipe Safe Zone:** ALWAYS keep `y1 >= 150` and `y2 >= 150`! Swipes starting/ending near top (`y < 150`) pull down the Android SystemUI / notification bar.
- **Title / Continue:** Tap center `(480, 270)` after `com/tuto/Summary` / title screen appears.
- **Dialog / ADV Advance:** Tap lower-right text box `(820, 480)`; ADV `Skip` top-right `(885, 36)` (only use `Skip` when re-running already-verified cutscenes).
- **Academy Startup Popups (Saves past Tutorial, e.g. `サイファ`):**
  - Daily Mission popup close `[X]`: **`(874, 28)`** (previously `(908, 56)` missed!)
  - News / Notice WebView close `[X]`: **`(932, 26)`** (top header bar ends around `y=48`; tapping `y=48` misses the `[X]` box!)
- **Academy Top / Right Buttons (`960x540`):**
  - Back `<` (top-left): `(38, 28)`
  - Present Box (`プレゼント`): `(890, 28)` (row 1 `受取`: `(750, 165)`)
  - Other Menu (`その他`): `(932, 28)` -> `プレイヤー情報` `(480, 122)`
  - Shop (`ショップ`): `(908, 188)` | Gacha (`ガチャ`): `(908, 290)`
- **Shop / Gacha / Profile / Backpack Restore (`960x540`):**
  - Shop tabs (`y=86`): `チケット` `(345, 86)`, `パック` `(510, 86)`, `限界キャンディ` `(675, 86)`, `装備` `(840, 86)`; Buy `(735, 488)` -> Yes `(595, 365)` -> OK `(480, 395)`.
  - Gacha banners (left list): Banner 1 `(160, 120)`, Banner 2 `(160, 200)`, Banner 3 `(160, 280)`; 3-button row `y=468` (btn 1 `(450, 468)`, btn 2 `(665, 468)`, btn 3 `(865, 468)` -> Yes `(595, 365)`).
  - Profile (`プレイヤー情報`): `称号変更` `(715, 480)` (row 1 left `見習い錬金術士` `(340, 210)`, `[X]` `(768, 36)`); `コメント編集` `(875, 480)` (`[X]` `(768, 36)`).
  - Backpack `売却` (`home/inventory/Dispose`): open `Menu (480, 514)` -> `リュック (480, 478)` -> `売却 (896, 488)`; item 1 `(190, 215)`; green confirm `売却` `(890, 505)` -> Yes `(595, 365)` -> OK `(480, 395)`.
- **Bottom Menu Bar (Academy / Home):**
  - `Menu` button (bottom-center): **`(480, 514)`** (NOT bottom-left `(72, 488)`!)
  - Opened 5-tile drawer (`y ≈ 478`): `コンテナ` `(296, 478)`, `調合` `(378, 478)`, `リュック` `(480, 478)`, `パーティ` `(572, 478)`, `強化` `(664, 478)`.
- **Alchemy (`調合`) Flow (`960x540`):**
  - Category cards: `アイテム` `(210, 260)`, `装備` `(480, 260)`, `料理` `(750, 260)`.
  - Item grid row 2 col 1 (`ぷにボール`): `(210, 340)`.
  - `AlterExecuteWindow`: `[? 特性継承]` (`PickTrait`) `(230, 360)`, `[調合する]` on cauldron **`(480, 325)`** (cauldron center is `(480, 270)`; `y=378` hits stars below the button).
  - `PickTrait` chooser: `アイテム／材料` `(650, 350)`; item rows `y ≈ 140, 215, 290, 365` (`x ≈ 280` left / `650` right); green `[決定]` `(795, 512)`, `[戻る]` `(180, 512)`.
- **Battle Result Pitfall:** Avoid tapping blindly near bottom-right `(905, 505)` when polling for battle completion — it clicks through `OK` before you can capture rewards. Use `ao_e2e.py battle-auto` which stops immediately upon `[RESP] BattleFinish`!
- **Dungeon `20001` (`リブルム`) WayPoint:** `5F` button `(800, 210)` -> confirm `はい` `(595, 398)`.

## Windows ADB / Frida Persistence Pitfalls
0. **`adb` is NOT on default shell PATH:** Always call MuMu's `adb.exe` via `ao_e2e.load_settings()["AdbExePath"]` (`Program Files\Netease\MuMuPlayer\nx_main\adb.exe`), and ensure `frida-server` is running before `cmd_start` (`ao_e2e.py start` now runs `su -c 'pidof frida-server || nohup /data/local/tmp/frida-server -D >/dev/null 2>&1 &'`).
1. ADB `fork-server` on Windows exits if no process holds a socket/pipe; `ao_e2e.py start` handles `adb connect` -> `am force-stop` -> `adb reverse tcp:18180` -> `adb forward tcp:27042` -> `logcat` -> `run_frida_poc.py --seconds 0` in persistent OS processes.
2. NEVER run `adb kill-server` while a test is active; `ao_e2e.py stop --restore-db` kills children first, force-stops `jp.nhnpa.SJAO`, restores the active DB backup, and calls `adb kill-server` cleanly at the very end.
3. Original PC `Caches` (`E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches`, `3,946` files) and MuMu `Caches` must NEVER be deleted or modified.
