#!/usr/bin/env python3
"""
Unified Tier-2 MuMu Player 12 + Frida + AOOfflineServer E2E Test Runner.

Replaces ad-hoc tap/screencap scripts with checkpoint DB swapping,
persistent ADB/Frida/Server lifecycle management, server-log event sync,
automated real-time battle chaining, automated error auditing, and clean teardown.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT_DIR = Path(__file__).resolve().parent.parent
SETTINGS_PATH = ROOT_DIR / "launcher_settings.json"
DEFAULT_LOG_DIR = ROOT_DIR / "tests" / "e2e_run"
DEFAULT_CHECKPOINTS_DIR = ROOT_DIR / "tests" / "checkpoints"
SMOKE_CSPROJ = ROOT_DIR / "tests" / "AOOfflineServer.SmokeTest" / "AOOfflineServer.SmokeTest.csproj"
SERVER_CSPROJ = ROOT_DIR / "src" / "AOOfflineServer" / "AOOfflineServer.csproj"


def _find_default_adb() -> str:
    for drive in ("E", "C", "D", "F"):
        for rel in (
            r"Program Files\Netease\MuMuPlayer\nx_main\adb.exe",
            r"Program Files\Netease\MuMuPlayerGlobal-12.0\shell\adb.exe",
            r"Program Files\Netease\MuMu Player 12\shell\adb.exe",
        ):
            cand = Path(f"{drive}:\\{rel}")
            if cand.exists():
                return str(cand)
    return "adb"


def load_settings() -> dict:
    defaults = {
        "AdbExePath": _find_default_adb(),
        "AdbSerial": "127.0.0.1:16416",
        "FridaPort": 27042,
        "PythonExe": sys.executable,
        "PackageName": "jp.nhnpa.SJAO",
        "ServerBuildConfig": "Debug",
        "ListenPort": 18180,
    }
    if SETTINGS_PATH.exists():
        try:
            loaded = json.loads(SETTINGS_PATH.read_text(encoding="utf-8-sig"))
            for k, v in loaded.items():
                if v is not None and v != "":
                    defaults[k] = v
        except Exception as ex:
            print(f"[WARN] Could not parse launcher_settings.json: {ex}", file=sys.stderr)
    return defaults


def get_active_db_path(cfg: dict) -> Path:
    build_cfg = cfg.get("ServerBuildConfig", "Debug")
    data_dir = ROOT_DIR / "src" / "AOOfflineServer" / "bin" / build_cfg / "net9.0" / "data"
    legacy = data_dir / "ao_private.db"
    if legacy.exists():
        return legacy
    return data_dir / "ao_offline.db"


def get_server_exe_path(cfg: dict) -> Path:
    build_cfg = cfg.get("ServerBuildConfig", "Debug")
    bin_dir = ROOT_DIR / "src" / "AOOfflineServer" / "bin" / build_cfg / "net9.0"
    new_exe = bin_dir / "AOOfflineServer.exe"
    if new_exe.exists():
        return new_exe
    legacy_exe = bin_dir / "AOPrivateServer.exe"
    return legacy_exe if legacy_exe.exists() else new_exe


def _adb_cmd(cfg: dict, *args: str, capture: bool = False, check: bool = False) -> subprocess.CompletedProcess:
    cmd = [cfg["AdbExePath"], "-s", cfg["AdbSerial"], *args]
    return subprocess.run(
        cmd,
        stdout=subprocess.PIPE if capture else subprocess.DEVNULL,
        stderr=subprocess.PIPE if capture else subprocess.DEVNULL,
        check=check,
    )


def ensure_adb(cfg: dict) -> None:
    subprocess.run(
        [cfg["AdbExePath"], "connect", cfg["AdbSerial"]],
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        check=False,
    )


def _kill_pid_tree(pid: int) -> None:
    if pid <= 0:
        return
    if os.name == "nt":
        subprocess.run(
            ["taskkill", "/F", "/T", "/PID", str(pid)],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            check=False,
        )
    else:
        try:
            os.kill(pid, 9)
        except OSError:
            pass


def _kill_stray_processes() -> None:
    if os.name == "nt":
        for exe_name in ("AOOfflineServer.exe", "AOPrivateServer.exe"):
            subprocess.run(
                ["taskkill", "/F", "/IM", exe_name],
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
                check=False,
            )
        ps_kill = (
            "Get-CimInstance Win32_Process | Where-Object { "
            "$_.CommandLine -like '*run_frida_poc.py*' -or $_.CommandLine -like '*adb.exe*logcat*' "
            "} | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }"
        )
        subprocess.run(
            ["powershell", "-NoProfile", "-Command", ps_kill],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            check=False,
        )


def _wait_health(port: int, timeout_s: float = 20.0) -> bool:
    deadline = time.monotonic() + timeout_s
    url = f"http://127.0.0.1:{port}/health"
    while time.monotonic() < deadline:
        try:
            with urllib.request.urlopen(url, timeout=1.5) as resp:
                if resp.status == 200:
                    return True
        except Exception:
            time.sleep(0.35)
    return False


def cmd_checkpoints(args: argparse.Namespace) -> int:
    out_dir = Path(args.out)
    cmd = ["dotnet", "run", "--project", str(SMOKE_CSPROJ), "--", "--generate-checkpoints", str(out_dir)]
    print(f"[E2E] Generating checkpoints -> {out_dir}")
    res = subprocess.run(cmd, cwd=str(ROOT_DIR))
    return res.returncode


def _get_playerprefs_remote_path(cfg: dict) -> str:
    pkg = cfg["PackageName"]
    return f"/data/data/{pkg}/shared_prefs/{pkg}.v2.playerprefs.xml"


def _pull_playerprefs(cfg: dict, dest: Path) -> bool:
    remote = _get_playerprefs_remote_path(cfg)
    for cmd_str in (f"su 0 cat '{remote}'", f"cat '{remote}'"):
        res = _adb_cmd(cfg, "shell", cmd_str, capture=True)
        if res.returncode == 0 and res.stdout.lstrip().startswith(b"<?xml"):
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(res.stdout)
            return True
    return False


def _push_playerprefs(cfg: dict, src: Path) -> bool:
    if not src.exists():
        return False
    remote = _get_playerprefs_remote_path(cfg)
    tmp_remote = "/data/local/tmp/_ao_pp_restore.xml"
    push_res = _adb_cmd(cfg, "push", str(src), tmp_remote, capture=True)
    if push_res.returncode != 0:
        return False
    # Overwrite in-place so existing uid/gid/selinux context on shared_prefs XML are preserved
    cmd_str = f"su 0 sh -c \"cat '{tmp_remote}' > '{remote}' && rm -f '{tmp_remote}'\""
    sh_res = _adb_cmd(cfg, "shell", cmd_str, capture=True)
    if sh_res.returncode != 0:
        cmd_fallback = f"sh -c \"cat '{tmp_remote}' > '{remote}' && rm -f '{tmp_remote}'\""
        sh_res = _adb_cmd(cfg, "shell", cmd_fallback, capture=True)
    return sh_res.returncode == 0


def _resolve_checkpoint(cp_arg: str | None) -> Path | None:
    if not cp_arg:
        return None
    p = Path(cp_arg)
    if p.exists():
        return p
    if not cp_arg.endswith(".db"):
        p2 = DEFAULT_CHECKPOINTS_DIR / f"{cp_arg}.db"
        if p2.exists():
            return p2
    p3 = DEFAULT_CHECKPOINTS_DIR / cp_arg
    if p3.exists():
        return p3
    raise FileNotFoundError(f"Checkpoint DB not found: {cp_arg} (checked {DEFAULT_CHECKPOINTS_DIR})")


def cmd_start(args: argparse.Namespace) -> int:
    cfg = load_settings()
    log_dir = Path(args.log_dir)
    log_dir.mkdir(parents=True, exist_ok=True)
    port = int(args.port or cfg.get("ListenPort", 18180))
    frida_port = int(cfg.get("FridaPort", 27042))
    active_db = get_active_db_path(cfg)
    bak_db = log_dir / "ao_private.db.pre_e2e.bak"
    pid_file = log_dir / "e2e_pids.json"

    # Clean up prior E2E or stray server/Frida processes first
    if pid_file.exists():
        try:
            old = json.loads(pid_file.read_text(encoding="utf-8"))
            for key in ("frida_pid", "logcat_pid", "server_pid"):
                if old.get(key):
                    _kill_pid_tree(int(old[key]))
        except Exception:
            pass
    _kill_stray_processes()

    # Optional DB checkpoint swap with automatic safety backup
    cp_path = _resolve_checkpoint(args.checkpoint)
    if cp_path is not None:
        active_db.parent.mkdir(parents=True, exist_ok=True)
        if active_db.exists() and not bak_db.exists():
            shutil.copy2(active_db, bak_db)
            print(f"[E2E] Backed up active DB -> {bak_db}")
        for suffix in ("", "-wal", "-shm"):
            side = Path(str(active_db) + suffix)
            if side.exists():
                side.unlink()
        shutil.copy2(cp_path, active_db)
        print(f"[E2E] Loaded checkpoint {cp_path.name} -> {active_db}")

    # Ensure server binary exists
    server_exe = get_server_exe_path(cfg)
    if not server_exe.exists() or args.build:
        build_cfg = cfg.get("ServerBuildConfig", "Debug")
        print(f"[E2E] Building AOOfflineServer ({build_cfg})...")
        bres = subprocess.run(
            ["dotnet", "build", str(SERVER_CSPROJ), "-c", build_cfg, "--no-restore"],
            cwd=str(ROOT_DIR),
        )
        if bres.returncode != 0:
            print("[E2E] Build failed!", file=sys.stderr)
            return bres.returncode

    # ADB bridge setup
    ensure_adb(cfg)
    _adb_cmd(cfg, "shell", "am", "force-stop", cfg["PackageName"])
    bak_pp = log_dir / "playerprefs.pre_e2e.xml"
    if cp_path is not None and not bak_pp.exists():
        if _pull_playerprefs(cfg, bak_pp):
            print(f"[E2E] Backed up PlayerPrefs -> {bak_pp}")
        else:
            print("[E2E] Note: could not back up Android PlayerPrefs (absent or permission denied).", file=sys.stderr)
    if getattr(args, "reset_area_title", None) is not None:
        cmd_reset_area_title(argparse.Namespace(area=args.reset_area_title, log_dir=str(log_dir)))
    rev = _adb_cmd(cfg, "reverse", f"tcp:{port}", f"tcp:{port}", capture=True)
    fwd = _adb_cmd(cfg, "forward", f"tcp:{frida_port}", f"tcp:{frida_port}", capture=True)
    if rev.returncode != 0 or fwd.returncode != 0:
        print(
            f"[E2E] Warning: ADB port setup returned rev={rev.returncode} ({rev.stderr.decode(errors='ignore').strip()}) "
            f"fwd={fwd.returncode} ({fwd.stderr.decode(errors='ignore').strip()})",
            file=sys.stderr,
        )

    # Ensure frida-server daemon is running inside MuMu before spawning Frida hook
    _adb_cmd(cfg, "shell", "su -c 'pidof frida-server || nohup /data/local/tmp/frida-server -D >/dev/null 2>&1 &'")
    time.sleep(0.5)

    # Clear logcat & launch logcat watcher
    _adb_cmd(cfg, "logcat", "-c")
    logcat_path = log_dir / "logcat.txt"
    logcat_f = open(logcat_path, "wb")
    logcat_proc = subprocess.Popen(
        [cfg["AdbExePath"], "-s", cfg["AdbSerial"], "logcat", "-s", "Unity:E", "AndroidRuntime:E", "CRASH:E"],
        stdout=logcat_f,
        stderr=subprocess.STDOUT,
    )

    # Launch AOOfflineServer
    server_log_path = log_dir / "server.log"
    server_f = open(server_log_path, "wb")
    server_proc = subprocess.Popen(
        [str(server_exe)],
        cwd=str(server_exe.parent),
        stdout=server_f,
        stderr=subprocess.STDOUT,
    )
    if not _wait_health(port, timeout_s=25.0):
        print("[E2E] ERROR: AOOfflineServer /health failed to respond in 25s!", file=sys.stderr)
        _kill_pid_tree(server_proc.pid)
        _kill_pid_tree(logcat_proc.pid)
        return 1

    # Spawn game under Frida hook
    frida_log_path = log_dir / "frida.log"
    frida_f = open(frida_log_path, "wb")
    frida_proc = subprocess.Popen(
        [
            sys.executable,
            "-u",
            str(ROOT_DIR / "scripts" / "run_frida_poc.py"),
            "--host",
            f"127.0.0.1:{frida_port}",
            "--pkg",
            cfg["PackageName"],
            "--seconds",
            "0",
        ],
        cwd=str(ROOT_DIR),
        stdout=frida_f,
        stderr=subprocess.STDOUT,
    )

    state = {
        "started_utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "port": port,
        "checkpoint": str(cp_path) if cp_path else None,
        "active_db": str(active_db),
        "backup_db": str(bak_db) if bak_db.exists() else None,
        "backup_playerprefs": str(bak_pp) if bak_pp.exists() else None,
        "server_pid": server_proc.pid,
        "logcat_pid": logcat_proc.pid,
        "frida_pid": frida_proc.pid,
        "server_log": str(server_log_path),
        "logcat_log": str(logcat_path),
        "frida_log": str(frida_log_path),
    }
    pid_file.write_text(json.dumps(state, indent=2), encoding="utf-8")
    print(f"[E2E] Started! server_pid={server_proc.pid}, frida_pid={frida_proc.pid}, logcat_pid={logcat_proc.pid}")
    print(f"[E2E] Logs -> {log_dir}")
    return 0


def cmd_stop(args: argparse.Namespace) -> int:
    cfg = load_settings()
    log_dir = Path(args.log_dir)
    pid_file = log_dir / "e2e_pids.json"
    active_db = get_active_db_path(cfg)
    bak_db = log_dir / "ao_private.db.pre_e2e.bak"
    bak_pp = log_dir / "playerprefs.pre_e2e.xml"

    if pid_file.exists():
        try:
            state = json.loads(pid_file.read_text(encoding="utf-8"))
            for key in ("frida_pid", "logcat_pid", "server_pid"):
                if state.get(key):
                    _kill_pid_tree(int(state[key]))
            if state.get("backup_db"):
                bak_db = Path(state["backup_db"])
            if state.get("backup_playerprefs"):
                bak_pp = Path(state["backup_playerprefs"])
            if state.get("active_db"):
                active_db = Path(state["active_db"])
        except Exception:
            pass
        pid_file.unlink(missing_ok=True)

    _kill_stray_processes()
    ensure_adb(cfg)
    _adb_cmd(cfg, "shell", "am", "force-stop", cfg["PackageName"])

    if args.restore_db:
        if bak_db.exists():
            time.sleep(0.3)
            for suffix in ("-wal", "-shm"):
                side = Path(str(active_db) + suffix)
                if side.exists():
                    side.unlink()
            shutil.copy2(bak_db, active_db)
            bak_db.unlink()
            print(f"[E2E] Restored original active DB -> {active_db}")
        else:
            print("[E2E] Note: no .pre_e2e.bak DB backup present to restore.")
        if bak_pp.exists():
            if _push_playerprefs(cfg, bak_pp):
                bak_pp.unlink()
                print("[E2E] Restored original Android PlayerPrefs.")
            else:
                print("[E2E] Warning: failed to restore Android PlayerPrefs.", file=sys.stderr)

    subprocess.run([cfg["AdbExePath"], "kill-server"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=False)
    print("[E2E] Stopped cleanly (processes killed, app force-stopped, adb kill-server).")
    return 0


def wait_for_log_pattern(
    log_path: Path,
    pattern: str,
    timeout_s: float = 60.0,
    from_start: bool = False,
    start_offset: int | None = None,
) -> str | None:
    regex = re.compile(pattern)
    if not log_path.exists():
        deadline = time.monotonic() + timeout_s
        while not log_path.exists() and time.monotonic() < deadline:
            time.sleep(0.25)
        if not log_path.exists():
            return None

    offset = 0 if from_start else (start_offset if start_offset is not None else max(0, log_path.stat().st_size - 4096))
    deadline = time.monotonic() + timeout_s
    while time.monotonic() < deadline:
        raw = log_path.read_bytes()
        chunk = raw[offset:].decode("utf-8", errors="replace") if offset < len(raw) else ""
        for line in chunk.splitlines():
            if regex.search(line):
                return line
        offset = len(raw)
        time.sleep(0.25)
    return None


def cmd_wait_api(args: argparse.Namespace) -> int:
    log_path = Path(args.log_dir) / "server.log"
    line = wait_for_log_pattern(
        log_path,
        args.regex,
        timeout_s=args.timeout,
        from_start=args.from_start,
    )
    if line is not None:
        print(f"[WAIT-API OK] {line}")
        return 0
    print(f"[WAIT-API TIMEOUT] /{args.regex}/ not seen in {args.timeout}s", file=sys.stderr)
    return 1


def cap_screen(cfg: dict, out_path: Path) -> int:
    ensure_adb(cfg)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    data = subprocess.check_output([cfg["AdbExePath"], "-s", cfg["AdbSerial"], "exec-out", "screencap", "-p"])
    out_path.write_bytes(data)
    print(f"[CAP] {len(data):,} bytes -> {out_path}")
    return len(data)


def tap_screen(cfg: dict, x: int, y: int, wait_s: float = 0.0) -> None:
    ensure_adb(cfg)
    subprocess.run([cfg["AdbExePath"], "-s", cfg["AdbSerial"], "shell", f"su -c 'input tap {x} {y}'"], check=False)
    if wait_s > 0:
        time.sleep(wait_s)


def swipe_screen(cfg: dict, x1: int, y1: int, x2: int, y2: int, dur_ms: int = 800, wait_s: float = 0.0) -> None:
    if y1 < 150 or y2 < 150:
        print(
            f"[WARN] Swipe y ({y1}->{y2}) < 150 risks pulling MuMu SystemUI bar; keep y >= 150 on 960x540!",
            file=sys.stderr,
        )
    ensure_adb(cfg)
    subprocess.run(
        [cfg["AdbExePath"], "-s", cfg["AdbSerial"], "shell", f"su -c 'input swipe {x1} {y1} {x2} {y2} {dur_ms}'"],
        check=False,
    )
    if wait_s > 0:
        time.sleep(wait_s)


def cmd_battle_auto(args: argparse.Namespace) -> int:
    cfg = load_settings()
    log_path = Path(args.log_dir) / "server.log"
    offset = log_path.stat().st_size if log_path.exists() else 0
    ensure_adb(cfg)

    # Skill/Normal-attack bar coordinates on 960x540 landscape (avoids bottom-right OK button at 905,505)
    taps = [(630, 485), (710, 485), (795, 485), (550, 485), (480, 260)]
    deadline = time.monotonic() + args.timeout
    idx = 0
    while time.monotonic() < deadline:
        if log_path.exists():
            text = log_path.read_text(encoding="utf-8", errors="replace")
            tail = text[offset:] if offset < len(text) else ""
            for line in tail.splitlines():
                if "[RESP] BattleFinish" in line or "/battle/Escape" in line or "/battle/Annihilated" in line:
                    print(f"[BATTLE-AUTO DONE] {line}")
                    return 0
        x, y = taps[idx % len(taps)]
        subprocess.run(
            [cfg["AdbExePath"], "-s", cfg["AdbSerial"], "shell", f"su -c 'input tap {x} {y}'"],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            check=False,
        )
        idx += 1
        time.sleep(0.35)
    print(f"[BATTLE-AUTO TIMEOUT] Battle did not finish within {args.timeout}s", file=sys.stderr)
    return 1


def run_audit(log_dir: Path) -> int:
    server_log = log_dir / "server.log"
    logcat_log = log_dir / "logcat.txt"
    frida_log = log_dir / "frida.log"

    srv_text = server_log.read_text(encoding="utf-8", errors="replace") if server_log.exists() else ""
    lc_text = logcat_log.read_text(encoding="utf-8", errors="replace") if logcat_log.exists() else ""
    frida_text = frida_log.read_text(encoding="utf-8", errors="replace") if frida_log.exists() else ""

    catch_alls = [l for l in srv_text.splitlines() if "[CATCH-ALL]" in l]
    http_5xx = [l for l in srv_text.splitlines() if re.search(r"\bHTTP/[\d.]+\"\s+5\d\d\b|StatusCode=5\d\d", l)]
    srv_ex = [l for l in srv_text.splitlines() if "Unhandled exception" in l or re.search(r"\bException:", l)]

    unity_errs = [
        l for l in lc_text.splitlines()
        if any(k in l for k in ("NullReferenceException", "MissingReferenceException", "ArgumentException", "FATAL EXCEPTION", "SIGSEGV"))
    ]

    frida_verify_fails = [l for l in frida_text.splitlines() if "[AO-GCFIX][VERIFY FAIL]" in l]
    frida_missing_ok = frida_log.exists() and "[AO-GCFIX][VERIFY OK]" not in frida_text

    print("================ AO E2E AUDIT ================")
    print(f"Server lines    : {len(srv_text.splitlines())}")
    print(f"Logcat lines    : {len(lc_text.splitlines())}")
    print(f"Frida lines     : {len(frida_text.splitlines())}")
    print(f"[CATCH-ALL]     : {len(catch_alls)}")
    print(f"HTTP 5xx        : {len(http_5xx)}")
    print(f"Server Ex       : {len(srv_ex)}")
    print(f"Unity/Fatal Err : {len(unity_errs)}")
    if frida_log.exists():
        print(f"Frida Patch OK  : {not frida_missing_ok and not frida_verify_fails}")
    for group_name, items in (
        ("CATCH-ALL", catch_alls),
        ("HTTP 5xx", http_5xx),
        ("Server Ex", srv_ex),
        ("Unity Err", unity_errs),
        ("Frida Fail", frida_verify_fails),
    ):
        for sample in items[:5]:
            print(f"  [{group_name}] {sample}")
    if frida_missing_ok:
        print("  [Frida Missing] Expected '[AO-GCFIX][VERIFY OK]' in frida.log")
    print("==============================================")
    return 0 if (not catch_alls and not http_5xx and not srv_ex and not unity_errs and not frida_missing_ok and not frida_verify_fails) else 1


def cmd_run(args: argparse.Namespace) -> int:
    cfg = load_settings()
    log_dir = Path(args.log_dir)
    proof_dir = Path(args.out_dir)
    proof_dir.mkdir(parents=True, exist_ok=True)
    scenario = args.scenario

    checkpoint_map = {
        "smoke_login": "02_post_ch1_albus",
        "equipment_check": "02_post_ch1_albus",
        "albus_battle": "02_post_ch1_albus",
        "side_quest_verify": "02_post_ch1_albus",
        "newgame_splash": "00_fresh_newgame",
    }
    if scenario not in checkpoint_map:
        print(f"Unknown scenario '{scenario}'. Available: {', '.join(checkpoint_map)}", file=sys.stderr)
        return 2

    rc = cmd_start(
        argparse.Namespace(
            checkpoint=checkpoint_map[scenario],
            log_dir=str(log_dir),
            port=None,
            build=args.build,
        )
    )
    if rc != 0:
        return rc

    overall_rc = 0
    try:
        server_log = log_dir / "server.log"
        if scenario == "newgame_splash":
            line = wait_for_log_pattern(server_log, r"\[RESP\] SalonInfo|00_field_title", timeout_s=75.0, from_start=True)
            if not line:
                print("[RUN FAIL] Did not reach SalonInfo on fresh newgame within 75s", file=sys.stderr)
                overall_rc = 1
            else:
                tap_screen(cfg, 480, 270, wait_s=2.0)  # Tap Title screen to enter opening
                cap_screen(cfg, proof_dir / f"{scenario}_01.png")
        else:
            line = wait_for_log_pattern(server_log, r"\[RESP\] (?:UserOauth|HomeEnter)", timeout_s=60.0, from_start=True)
            if line and "HomeEnter" not in line:
                time.sleep(3.5)
                tap_screen(cfg, 480, 270, wait_s=2.0)
                line = wait_for_log_pattern(server_log, r"\[RESP\] HomeEnter", timeout_s=15.0, from_start=True)
                if not line:
                    print("[RUN WARN] HomeEnter still pending after first title tap; retrying tap center...", file=sys.stderr)
                    tap_screen(cfg, 480, 270, wait_s=2.0)
                    line = wait_for_log_pattern(server_log, r"\[RESP\] HomeEnter", timeout_s=45.0, from_start=True)
            if not line:
                print("[RUN FAIL] Did not reach HomeEnter", file=sys.stderr)
                overall_rc = 1
            else:
                time.sleep(2.0)
                cap_screen(cfg, proof_dir / f"{scenario}_academy.png")
                if scenario == "equipment_check":
                    # Menu (72, 488) -> Party (265, 455) -> Equip Check button
                    tap_screen(cfg, 72, 488, wait_s=1.5)
                    cap_screen(cfg, proof_dir / f"{scenario}_menu.png")
                elif scenario == "albus_battle":
                    tap_screen(cfg, 480, 270, wait_s=1.0)
                    cap_screen(cfg, proof_dir / f"{scenario}_ready.png")
                elif scenario == "side_quest_verify":
                    wait_for_log_pattern(server_log, r"Quest2Summary|/api/home/quest2/Summary", timeout_s=15.0, from_start=True)
                    time.sleep(1.5)
                    cap_screen(cfg, proof_dir / f"{scenario}_01_academy.png")

                    # Complete OG First_UnlockChapter (eTutorial=46, UnlockChapter.asset)
                    tap_screen(cfg, 480, 270, wait_s=1.5)  # Advance UnlockChapterADV_010
                    tap_screen(cfg, 910, 355, wait_s=2.0)  # Tap Quest_Btn
                    tap_screen(cfg, 175, 35, wait_s=1.8)   # Tap QuestType_Tab_1_Btn_01
                    for _ in range(4):
                        tap_screen(cfg, 820, 480, wait_s=0.9)  # Advance UnlockChapterADV_020
                    tap_screen(cfg, 50, 32, wait_s=1.8)    # Tap Back_Btn -> opens 2-page Help popup
                    for help_iter in range(6):
                        if wait_for_log_pattern(server_log, r"TutorialFinish.*finishedDF=(?:45|46)", timeout_s=0.3, from_start=True):
                            break
                        if help_iter == 1:
                            cap_screen(cfg, proof_dir / f"{scenario}_01b_help_popup.png")
                        tap_screen(cfg, 745, 324, wait_s=0.9)  # 次へ> button on LESSON 1/2
                        tap_screen(cfg, 905, 508, wait_s=1.5)  # 閉じる button on LESSON 2/2
                        if wait_for_log_pattern(server_log, r"TutorialFinish.*finishedDF=(?:45|46)", timeout_s=0.3, from_start=True):
                            break
                        tap_screen(cfg, 820, 480, wait_s=0.5)  # Dismiss follow-up text if any
                    time.sleep(2.0)

                    # Open Quest Board -> capture Main tab (verify Ch.2 locked + 3 Degrees, no Ch.3) & Side tab (verify OG padlocks)
                    tap_screen(cfg, 910, 355, wait_s=2.0)
                    tap_screen(cfg, 175, 35, wait_s=1.2)
                    cap_screen(cfg, proof_dir / f"{scenario}_02_main_tab.png")

                    # Switch to Side Quest tab -> capture Side tab (verify OG padlocks)
                    tap_screen(cfg, 330, 32, wait_s=1.5)
                    cap_screen(cfg, proof_dir / f"{scenario}_03_side_tab.png")

                    # Select first Side Quest (200001001) & tap Accept (受注)
                    tap_screen(cfg, 240, 165, wait_s=0.8)
                    tap_screen(cfg, 650, 502, wait_s=1.2)
                    start_line = wait_for_log_pattern(server_log, r"QuestStart|/api/home/quest2/Start", timeout_s=10.0, from_start=True)
                    if not start_line:
                        cap_screen(cfg, proof_dir / f"{scenario}_03b_accept_retry.png")
                        tap_screen(cfg, 585, 502, wait_s=1.2)
                        start_line = wait_for_log_pattern(server_log, r"QuestStart|/api/home/quest2/Start", timeout_s=10.0, from_start=True)
                    if not start_line:
                        print("[RUN FAIL] Did not receive QuestStart for 200001001", file=sys.stderr)
                        overall_rc = 1
                    time.sleep(1.8)
                    cap_screen(cfg, proof_dir / f"{scenario}_04a_accepted.png")

                    # Close Quest Board -> talk to Sorel in Academy (deliberately 4x rapid-tap to stress OnTalkStart re-entrancy guard!)
                    tap_screen(cfg, 50, 32, wait_s=2.0)
                    cap_screen(cfg, proof_dir / f"{scenario}_04b_academy_sorel.png")
                    for tap_i in range(3):
                        tap_screen(cfg, 575, 360, wait_s=0.12)
                    tap_screen(cfg, 575, 360, wait_s=2.0)

                    talk_line = wait_for_log_pattern(
                        server_log,
                        r"NpcQuestTalk|/api/home/npc/quest/Talk|/api/explore/field/npc/quest/Talk",
                        timeout_s=15.0,
                        from_start=True,
                    )
                    if not talk_line:
                        cap_screen(cfg, proof_dir / f"{scenario}_04d_dialog_timeout.png")
                        print("[RUN FAIL] Did not receive NpcQuestTalk for 200001001", file=sys.stderr)
                        overall_rc = 1

                    # Let SQ_03_010 voice bundles finish downloading, advance up to [015] eSELECTION
                    time.sleep(2.5)
                    for _ in range(22):
                        tap_screen(cfg, 820, 480, wait_s=1.1)
                    cap_screen(cfg, proof_dir / f"{scenario}_04c_selection.png")

                    # Pick option #1 「いや、錬金術の方がすごいよ」 (480, 173), then complete remaining lines (no Skip!)
                    tap_screen(cfg, 480, 173, wait_s=2.0)
                    cap_screen(cfg, proof_dir / f"{scenario}_04d_after_choice.png")
                    for _ in range(24):
                        tap_screen(cfg, 820, 480, wait_s=1.2)

                    time.sleep(2.5)
                    tap_screen(cfg, 480, 480, wait_s=1.5)  # Tap OK on Quest CLEAR modal
                    tap_screen(cfg, 480, 480, wait_s=1.5)
                    cap_screen(cfg, proof_dir / f"{scenario}_05_post_talk.png")

                    # Re-open Quest Board -> verify Academy UI is responsive and check unlocked Side Quests
                    tap_screen(cfg, 910, 355, wait_s=2.0)
                    tap_screen(cfg, 330, 32, wait_s=1.5)
                    cap_screen(cfg, proof_dir / f"{scenario}_06_side_after_clear.png")

                    # Accept 200001002 (魔法・錬金術論争2 - already selected in Side tab), leave Academy -> World Map -> Albus
                    off_start = server_log.stat().st_size if server_log.exists() else 0
                    tap_screen(cfg, 650, 502, wait_s=1.2)
                    if not wait_for_log_pattern(server_log, r"QuestStart.*DF=200001002", timeout_s=10.0, start_offset=off_start):
                        print("[RUN FAIL] Did not receive QuestStart for 200001002", file=sys.stderr)
                        overall_rc = 1

                    tap_screen(cfg, 50, 32, wait_s=1.8)  # Close Quest Board back to Academy
                    off_gate = server_log.stat().st_size if server_log.exists() else 0
                    tap_screen(cfg, 905, 485, wait_s=1.5)  # Tap でかける
                    wait_for_log_pattern(server_log, r"/api/com/banner/Info|FieldEnter", timeout_s=20.0, start_offset=off_gate)
                    off_banner = server_log.stat().st_size if server_log.exists() else off_gate
                    wait_for_log_pattern(server_log, r"assetHeader\.dat", timeout_s=8.0, start_offset=off_banner)
                    time.sleep(2.0)

                    # Dismiss First_MultiPlay LESSON popup (マルチプレイ① -> ②) if shown on first World Map visit
                    for _ in range(5):
                        if wait_for_log_pattern(server_log, r"TutorialFinish", timeout_s=0.3, start_offset=off_gate):
                            break
                        tap_screen(cfg, 745, 324, wait_s=0.9)  # 次へ> (1/2)
                        tap_screen(cfg, 905, 508, wait_s=1.2)  # 閉じる (2/2)
                    time.sleep(1.5)
                    cap_screen(cfg, proof_dir / f"{scenario}_06b_worldmap.png")

                    # Tap アカデミー正門前 inside エリアリスト (576, 175) or on map (298, 345), then confirm はい (585, 420)
                    off_enter = server_log.stat().st_size if server_log.exists() else 0
                    tap_screen(cfg, 576, 175, wait_s=1.2)
                    tap_screen(cfg, 585, 420, wait_s=1.5)
                    enter_line = wait_for_log_pattern(server_log, r"FieldEnter2|FieldEnter", timeout_s=8.0, start_offset=off_enter)
                    if not enter_line:
                        cap_screen(cfg, proof_dir / f"{scenario}_06c_arealist.png")
                        tap_screen(cfg, 298, 345, wait_s=1.2)
                        cap_screen(cfg, proof_dir / f"{scenario}_06d_after_pin.png")
                        tap_screen(cfg, 585, 420, wait_s=1.5)
                        enter_line = wait_for_log_pattern(server_log, r"FieldEnter2|FieldEnter", timeout_s=20.0, start_offset=off_enter)
                    if not enter_line:
                        print("[RUN WARN] FieldEnter not seen after AreaList / Map pin tap", file=sys.stderr)
                    else:
                        time.sleep(3.5)
                        cap_screen(cfg, proof_dir / f"{scenario}_07a_albus_spawn.png")
                        # Dismiss Albus first-visit LESSON popup (マルチプレイ①/②) before swiping
                        time.sleep(1.5)
                        for _ in range(2):
                            tap_screen(cfg, 745, 324, wait_s=0.9)  # 次へ> (1/2)
                            tap_screen(cfg, 905, 508, wait_s=1.0)  # 閉じる (2/2)
                        time.sleep(1.5)

                        # Leg 1: Walk south down courtyard past sign 10001 (-51, 0, -74) to z ~= -95
                        swipe_screen(cfg, 480, 250, 505, 470, dur_ms=2100, wait_s=0.6)
                        # Leg 2: Walk east along road toward apple tree / QuestArea 15001 (-17, 0, -98)
                        swipe_screen(cfg, 380, 320, 680, 345, dur_ms=1700, wait_s=0.6)
                        cap_screen(cfg, proof_dir / f"{scenario}_07_field_quest_area.png")

                        # Step South-West into center-south of QuestArea 15001 ring (closer than 11005 north / 10001 west), then tap Action Button (890, 445)
                        swipe_screen(cfg, 500, 290, 405, 415, dur_ms=260, wait_s=0.8)
                        cap_screen(cfg, proof_dir / f"{scenario}_07b_after_walk.png")
                        tap_screen(cfg, 890, 445, wait_s=2.0)
                        ach_line = wait_for_log_pattern(server_log, r"QuestAchieve.*DF=200001002", timeout_s=3.5, start_offset=off_enter)
                        if not ach_line:
                            # If still slightly near 11005 north of center, step slightly South and tap Action Button once more
                            swipe_screen(cfg, 480, 280, 480, 410, dur_ms=220, wait_s=0.7)
                            tap_screen(cfg, 890, 445, wait_s=2.0)
                        for _ in range(18):
                            ach_line = wait_for_log_pattern(server_log, r"QuestAchieve.*DF=200001002", timeout_s=0.3, start_offset=off_enter)
                            if ach_line:
                                break
                            tap_screen(cfg, 820, 480, wait_s=0.9)
                        if not ach_line:
                            ach_line = wait_for_log_pattern(server_log, r"QuestAchieve.*DF=200001002", timeout_s=8.0, start_offset=off_enter)
                        if not ach_line:
                            print("[RUN FAIL] Did not receive QuestAchieve for 200001002 on Albus field", file=sys.stderr)
                            overall_rc = 1
                        else:
                            time.sleep(1.5)
                            tap_screen(cfg, 480, 480, wait_s=1.2)
                            tap_screen(cfg, 820, 480, wait_s=1.0)
                        cap_screen(cfg, proof_dir / f"{scenario}_08_quest_area_clear.png")

        audit_rc = run_audit(log_dir)
        if audit_rc != 0:
            overall_rc = 1
    finally:
        if not args.keep_open:
            cmd_stop(argparse.Namespace(log_dir=str(log_dir), restore_db=True))

    return overall_rc


def cmd_reset_area_title(args: argparse.Namespace) -> int:
    cfg = load_settings()
    ensure_adb(cfg)
    _adb_cmd(cfg, "shell", "am", "force-stop", cfg["PackageName"])
    work_dir = Path(args.log_dir)
    work_dir.mkdir(parents=True, exist_ok=True)
    tmp_xml = work_dir / "_pp_edit_tmp.xml"
    if not _pull_playerprefs(cfg, tmp_xml):
        print("[E2E] Could not pull PlayerPrefs XML from emulator.", file=sys.stderr)
        return 1

    raw_xml = tmp_xml.read_text(encoding="utf-8")
    tree = ET.fromstring(raw_xml)
    targets = [tok.strip() for tok in str(args.area).split(",") if tok.strip()]
    found_el = None
    for child in tree:
        if child.tag == "string" and child.attrib.get("name") == "ViArea":
            found_el = child
            break

    if found_el is None or not (found_el.text or "").strip():
        print(f"[E2E] ViArea is empty/absent; area(s) {','.join(targets)} title already unseen.")
        tmp_xml.unlink(missing_ok=True)
        return 0

    decoded = urllib.parse.unquote(found_el.text.strip())
    tokens = [t.strip() for t in decoded.split(",") if t.strip()]
    target_set = set(targets)
    if not any(t in target_set for t in tokens):
        print(f"[E2E] Area(s) {','.join(targets)} not present in ViArea='{decoded}'. Nothing to change.")
        tmp_xml.unlink(missing_ok=True)
        return 0

    remaining = [t for t in tokens if t not in target_set]
    new_raw = urllib.parse.quote(",".join(remaining), safe="")
    old_quoted = found_el.text
    updated_xml = re.sub(
        r'(<string\s+name="ViArea"\s*>)([^<]*)(</string>)',
        rf"\g<1>{new_raw}\g<3>",
        raw_xml,
        count=1,
    )
    tmp_xml.write_text(updated_xml, encoding="utf-8")
    ok = _push_playerprefs(cfg, tmp_xml)
    tmp_xml.unlink(missing_ok=True)
    if not ok:
        print("[E2E] Failed to write updated PlayerPrefs back to emulator.", file=sys.stderr)
        return 1
    print(f"[E2E] Updated ViArea: '{old_quoted}' ('{decoded}') -> '{new_raw}' ('{','.join(remaining)}')")
    return 0


def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(description="AOOfflineServer Unified Tier-2 MuMu E2E Runner")
    sub = p.add_subparsers(dest="cmd", required=True)

    p_cp = sub.add_parser("checkpoints", help="Generate deterministic SQLite checkpoints via SmokeTest")
    p_cp.add_argument("--out", default=str(DEFAULT_CHECKPOINTS_DIR))

    p_st = sub.add_parser("start", help="Swap checkpoint (with auto-backup), start Server + Logcat + Frida")
    p_st.add_argument("--checkpoint", default=None, help="Checkpoint name (e.g. 02_post_ch1_albus) or path to .db")
    p_st.add_argument("--log-dir", default=str(DEFAULT_LOG_DIR))
    p_st.add_argument("--port", type=int, default=None)
    p_st.add_argument("--build", action="store_true", help="Rebuild AOOfflineServer before starting")
    p_st.add_argument("--reset-area-title", type=str, default=None, help="Optionally clear seen ViArea title flag for AreaID(s) (comma-separated, e.g. 3,6,7) right after backing up PlayerPrefs")

    p_sp = sub.add_parser("stop", help="Kill Server + Frida + Logcat, force-stop APK, optionally restore DB")
    p_sp.add_argument("--log-dir", default=str(DEFAULT_LOG_DIR))
    p_sp.add_argument("--restore-db", action="store_true", help="Restore active DB from pre_e2e backup")

    p_wa = sub.add_parser("wait-api", help="Wait for regex match in server.log")
    p_wa.add_argument("regex")
    p_wa.add_argument("--timeout", type=float, default=60.0)
    p_wa.add_argument("--from-start", action="store_true")
    p_wa.add_argument("--log-dir", default=str(DEFAULT_LOG_DIR))

    p_cap = sub.add_parser("cap", help="Binary-safe screencap from MuMu")
    p_cap.add_argument("out_png")

    p_tap = sub.add_parser("tap", help="Tap coordinate (960x540)")
    p_tap.add_argument("x", type=int)
    p_tap.add_argument("y", type=int)
    p_tap.add_argument("wait_s", nargs="?", type=float, default=0.0)

    p_sw = sub.add_parser("swipe", help="Swipe gesture (keep y >= 150)")
    p_sw.add_argument("x1", type=int)
    p_sw.add_argument("y1", type=int)
    p_sw.add_argument("x2", type=int)
    p_sw.add_argument("y2", type=int)
    p_sw.add_argument("dur_ms", nargs="?", type=int, default=800)
    p_sw.add_argument("wait_s", nargs="?", type=float, default=0.0)

    p_ba = sub.add_parser("battle-auto", help="Run rapid 0.35s battle taps until BattleFinish/Escape")
    p_ba.add_argument("--timeout", type=float, default=90.0)
    p_ba.add_argument("--log-dir", default=str(DEFAULT_LOG_DIR))

    p_au = sub.add_parser("audit", help="Scan server.log and logcat.txt for CATCH-ALL / 5xx / Unity errors")
    p_au.add_argument("--log-dir", default=str(DEFAULT_LOG_DIR))

    p_run = sub.add_parser("run", help="Run built-in end-to-end scenario")
    p_run.add_argument("scenario", choices=["smoke_login", "equipment_check", "newgame_splash", "albus_battle", "side_quest_verify"])
    p_run.add_argument("--out-dir", default=str(DEFAULT_LOG_DIR / "proofs"))
    p_run.add_argument("--log-dir", default=str(DEFAULT_LOG_DIR))
    p_run.add_argument("--build", action="store_true")
    p_run.add_argument("--keep-open", action="store_true")

    p_rat = sub.add_parser("reset-area-title", help="Remove an area ID from Android PlayerPrefs ViArea so its splash art replays")
    p_rat.add_argument("--area", type=int, required=True, help="AreaID to clear (e.g. 10 for Fairy Land)")
    p_rat.add_argument("--log-dir", default=str(DEFAULT_LOG_DIR))

    return p


def main() -> int:
    parser = build_parser()
    args = parser.parse_args()
    cfg = load_settings()

    if args.cmd == "checkpoints":
        return cmd_checkpoints(args)
    if args.cmd == "start":
        return cmd_start(args)
    if args.cmd == "stop":
        return cmd_stop(args)
    if args.cmd == "wait-api":
        return cmd_wait_api(args)
    if args.cmd == "cap":
        cap_screen(cfg, Path(args.out_png))
        return 0
    if args.cmd == "tap":
        tap_screen(cfg, args.x, args.y, args.wait_s)
        return 0
    if args.cmd == "swipe":
        swipe_screen(cfg, args.x1, args.y1, args.x2, args.y2, args.dur_ms, args.wait_s)
        return 0
    if args.cmd == "battle-auto":
        return cmd_battle_auto(args)
    if args.cmd == "audit":
        return run_audit(Path(args.log_dir))
    if args.cmd == "run":
        return cmd_run(args)
    if args.cmd == "reset-area-title":
        return cmd_reset_area_title(args)
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
