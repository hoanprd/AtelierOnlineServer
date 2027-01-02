#!/usr/bin/env python3
"""
Gate #4 Clean-Machine Real-Patch & Lifecycle Verifier (DEBT-008).

Extracts a baseline release ZIP into an isolated %TEMP% folder, applies a real patch .zip
via non-skip Launcher self-swap (PowerShell Start-Process -PassThru, NO -Wait), verifies
patched server HTTP/GM DTO contracts, runs built-in UI captures (--capture-ui / --capture-gm-ui),
tests both graceful WM_CLOSE and forced Stop-Process -Force verifying 0 leftover processes
(including any bundled adb.exe), and deletes %TEMP% cleanly.
"""

from __future__ import annotations

import argparse
import ctypes
import hashlib
import json
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request
import uuid
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from _ao_paths import REPO_ROOT, get_master_data_dir, get_spawn_list_dir


def resolve_readonly_dir(explicit: Path | None, loader, repo_key: str, label: str) -> Path | None:
    if explicit is not None:
        p = explicit.resolve()
        if not p.is_dir():
            raise FileNotFoundError(f"Explicit --{label} directory not found: {p}")
        return p
    cand = loader()
    if cand and cand.is_dir():
        return cand.resolve()
    root_local = REPO_ROOT / "appsettings.Local.json"
    if root_local.is_file():
        try:
            doc = json.loads(root_local.read_text(encoding="utf-8-sig"))
            raw = (doc.get("AOServer") or {}).get(repo_key)
            if raw:
                p = Path(str(raw))
                if not p.is_absolute():
                    p = (REPO_ROOT / p).resolve()
                if p.is_dir():
                    return p
        except (OSError, json.JSONDecodeError):
            pass
    return None


def is_pid_alive(pid: int) -> bool:
    if pid <= 0:
        return False
    if os.name == "nt":
        process_query_limited = 0x1000
        still_active = 259
        kernel32 = ctypes.windll.kernel32
        handle = kernel32.OpenProcess(process_query_limited, False, pid)
        if not handle:
            return False
        try:
            exit_code = ctypes.c_ulong(0)
            if kernel32.GetExitCodeProcess(handle, ctypes.byref(exit_code)) == 0:
                return False
            return int(exit_code.value) == still_active
        finally:
            kernel32.CloseHandle(handle)
    proc = subprocess.run(
        ["tasklist", "/FI", f"PID eq {pid}", "/FO", "CSV", "/NH"],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=False,
    )
    return f',"{pid}",' in (proc.stdout or "")


def has_active_helper_for(root_dir: Path) -> bool:
    norm = str(root_dir.resolve()).replace("'", "''")
    ps = (
        "$root = '" + norm + "'.TrimEnd('\\') + '\\'; "
        "$items = @(Get-CimInstance Win32_Process | Where-Object { "
        "($_.ExecutablePath -and $_.ExecutablePath.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) "
        "-or ($_.Name -eq 'cmd.exe' -and $_.CommandLine -and $_.CommandLine.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0) "
        "} | Select-Object ProcessId); "
        "$items.Count"
    )
    proc = subprocess.run(
        ["powershell", "-NoProfile", "-Command", ps],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=False,
    )
    raw = (proc.stdout or "").strip()
    try:
        return int(raw.splitlines()[-1]) > 0
    except (ValueError, IndexError):
        return False


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().lower()


def pick_free_port() -> int:
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


def locate_app_root(extract_dir: Path) -> Path:
    if (extract_dir / "AOOfflineServer.Launcher.exe").is_file():
        return extract_dir
    for child in extract_dir.iterdir():
        if child.is_dir() and (child / "AOOfflineServer.Launcher.exe").is_file():
            return child
    raise FileNotFoundError(f"AOOfflineServer.Launcher.exe not found inside extracted baseline: {extract_dir}")


def list_processes_under(root_dir: Path) -> list[dict[str, object]]:
    norm = str(root_dir.resolve()).replace("'", "''")
    ps = (
        "$root = '" + norm + "'.TrimEnd('\\') + '\\'; "
        "$items = @(Get-CimInstance Win32_Process | Where-Object { "
        "$_.ExecutablePath -and $_.ExecutablePath.StartsWith($root, [StringComparison]::OrdinalIgnoreCase) "
        "} | Select-Object ProcessId, Name, ExecutablePath); "
        "ConvertTo-Json -InputObject $items -Compress"
    )
    proc = subprocess.run(
        ["powershell", "-NoProfile", "-Command", ps],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=False,
    )
    raw = (proc.stdout or "").strip()
    if not raw or raw == "null":
        return []
    parsed = json.loads(raw)
    return parsed if isinstance(parsed, list) else [parsed]


def kill_processes_under(root_dir: Path) -> None:
    for item in list_processes_under(root_dir):
        pid = int(item["ProcessId"])
        subprocess.run(
            ["powershell", "-NoProfile", "-Command", f"Stop-Process -Id {pid} -Force -ErrorAction SilentlyContinue"],
            capture_output=True,
            check=False,
        )


def start_process_passthru(exe: Path, args: list[str], cwd: Path) -> int:
    def q(s: str) -> str:
        return "'" + s.replace("'", "''") + "'"

    arg_list = ", ".join(q(a) for a in args)
    if arg_list:
        ps = f"$p = Start-Process -FilePath {q(str(exe))} -ArgumentList @({arg_list}) -WorkingDirectory {q(str(cwd))} -PassThru; $p.Id"
    else:
        ps = f"$p = Start-Process -FilePath {q(str(exe))} -WorkingDirectory {q(str(cwd))} -PassThru; $p.Id"
    proc = subprocess.run(
        ["powershell", "-NoProfile", "-Command", ps],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=True,
    )
    return int(proc.stdout.strip().splitlines()[-1])


def http_json(method: str, url: str, payload: dict | None = None, timeout: float = 10.0) -> tuple[int, dict]:
    data = json.dumps(payload).encode("utf-8") if payload is not None else None
    headers = {"Content-Type": "application/json"} if payload is not None else {}
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            raw = resp.read().decode("utf-8", errors="replace")
            return resp.status, json.loads(raw) if raw else {}
    except urllib.error.HTTPError as e:
        raw = e.read().decode("utf-8", errors="replace")
        try:
            body = json.loads(raw) if raw else {}
        except json.JSONDecodeError:
            body = {"raw": raw}
        return e.code, body


def wait_for_health(base_url: str, timeout_s: float = 20.0) -> bool:
    deadline = time.monotonic() + timeout_s
    while time.monotonic() < deadline:
        try:
            st, _ = http_json("GET", f"{base_url}/health", timeout=2.0)
            if st == 200:
                return True
        except Exception:
            pass
        time.sleep(0.25)
    return False


def send_wm_close(pid: int, wait_window_ms: int = 15000, wait_exit_ms: int = 15000) -> tuple[bool, str]:
    ps = (
        f"$p = Get-Process -Id {pid} -ErrorAction SilentlyContinue; "
        "if (-not $p) { 'EXITED'; exit 0 }; "
        f"$deadline = [DateTime]::UtcNow.AddMilliseconds({wait_window_ms}); "
        "while (-not $p.HasExited -and $p.MainWindowHandle -eq [IntPtr]::Zero -and [DateTime]::UtcNow -lt $deadline) { "
        "  Start-Sleep -Milliseconds 200; $p.Refresh() "
        "}; "
        "if ($p.HasExited) { 'EXITED'; exit 0 }; "
        "if ($p.MainWindowHandle -eq [IntPtr]::Zero) { 'NO_WINDOW'; exit 0 }; "
        "$p.MainWindowHandle.ToInt64()"
    )
    proc = subprocess.run(
        ["powershell", "-NoProfile", "-Command", ps],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=False,
    )
    raw = (proc.stdout or "").strip().splitlines()[-1] if (proc.stdout or "").strip() else "ERROR"
    if raw == "EXITED":
        return True, "EXITED"
    if raw in ("NO_WINDOW", "ERROR"):
        return False, raw
    try:
        hwnd = int(raw)
    except ValueError:
        return False, f"BAD_HWND:{raw}"

    # Borderless WinForms (FormBorderStyle.None) causes Process.CloseMainWindow() to return false;
    # post a genuine WM_CLOSE (0x0010) directly to MainWindowHandle instead.
    wm_close = 0x0010
    if os.name == "nt":
        posted = bool(ctypes.windll.user32.PostMessageW(ctypes.c_void_p(hwnd), wm_close, 0, 0))
        if not posted:
            return False, "POSTMESSAGE_FALSE"

    deadline = time.monotonic() + (wait_exit_ms / 1000.0)
    while time.monotonic() < deadline:
        if not is_pid_alive(pid):
            return True, "CLOSED"
        time.sleep(0.2)
    return False, "TIMEOUT"


def wait_for_main_window(pid: int, wait_ms: int = 15000) -> bool:
    ps = (
        f"$p = Get-Process -Id {pid} -ErrorAction SilentlyContinue; "
        "if (-not $p) { 'MISSING'; exit 0 }; "
        f"$deadline = [DateTime]::UtcNow.AddMilliseconds({wait_ms}); "
        "while (-not $p.HasExited -and $p.MainWindowHandle -eq [IntPtr]::Zero -and [DateTime]::UtcNow -lt $deadline) { "
        "  Start-Sleep -Milliseconds 200; $p.Refresh() "
        "}; "
        "if (-not $p.HasExited -and $p.MainWindowHandle -ne [IntPtr]::Zero) { 'READY' } else { 'NOT_READY' }"
    )
    proc = subprocess.run(
        ["powershell", "-NoProfile", "-Command", ps],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=False,
    )
    return (proc.stdout or "").strip().endswith("READY")


def verify_patch_manifest(patch_zip: Path) -> tuple[dict, str | None]:
    with zipfile.ZipFile(patch_zip, "r") as zf:
        manifest = json.loads(zf.read("patch_manifest.json").decode("utf-8"))
        launcher_sha = None
        for entry in manifest.get("files", []):
            if entry.get("path") == "AOOfflineServer.Launcher.exe":
                launcher_sha = str(entry.get("sha256", "")).lower()
                break
        return manifest, launcher_sha


def run_gm_dto_checks(base_url: str) -> None:
    st, ov = http_json("GET", f"{base_url}/admin/gm/overview")
    assert st == 200 and ov.get("ok") is True, f"/overview failed: {st} {ov}"

    st, ev = http_json("GET", f"{base_url}/admin/gm/events")
    assert st == 200 and ev.get("ok") is True, f"/events failed: {st} {ev}"
    adv = ev.get("adventSeasons") or []
    assert adv and all(a.get("nameEn") and a.get("nameJp") for a in adv), "AdventSeasons missing bilingual fields"

    st, gacha = http_json("GET", f"{base_url}/admin/gm/gacha")
    assert st == 200 and gacha.get("ok") is True, f"/gacha failed: {st} {gacha}"
    banners = gacha.get("banners") or []
    target = next((b for b in banners if b.get("gachaDf") == 20004), banners[0] if banners else None)
    assert target is not None, "No banners returned by /admin/gm/gacha"
    save_req = {
        "isNew": False,
        "categoryNo": target["categoryNo"],
        "categoryName": target["categoryName"],
        "gachaDf": target["gachaDf"],
        "categ": target["categ"],
        "icon": target["icon"],
        "img": target["img"],
        "name": target["name"],
        "desc": target["desc"],
        "bannerImg": target["bannerImg"],
        "priceWealthDf": target["priceWealthDf"],
        "price1": target["price1"],
        "price10": target["price10"],
        "priceP": target["priceP"],
        "sellId": target["sellId"],
        "sellGrpId": target["sellGrpId"],
        "lotCount": target["lotCount"],
        "dispOrder": str(target.get("dispOrder", "1")),
        "sellOptions": target["sellOptions"],
        "tutorialOnly": target["tutorialOnly"],
        "enabled": target["enabled"],
        "guaranteedMinGrade": target["guaranteedMinGrade"],
    }
    st, saved = http_json("POST", f"{base_url}/admin/gm/gacha/banner/save", save_req)
    assert st == 200 and saved.get("ok") is True, f"/gacha/banner/save failed: {st} {saved}"
    if saved.get("backupFile"):
        http_json("POST", f"{base_url}/admin/gm/backups/restore", {"fileName": saved["backupFile"]})

    st, wd = http_json("POST", f"{base_url}/admin/gm/mail/withdraw", {"playerId": None, "presentId": None, "batchId": "nonexistent_gate4_probe"})
    err_txt = str(wd.get("error", ""))
    assert st == 400 and "not found in gm_mail_log" in err_txt, f"Nullable withdraw DTO failed: {st} {wd}"
    print("  [PASS] Patched server /health, /overview, /events, /gacha/banner/save (dispOrder), /mail/withdraw (nullables)")


def main() -> int:
    ap = argparse.ArgumentParser(description="Gate #4 clean-machine patch & lifecycle verifier")
    ap.add_argument("--patch-zip", type=Path, required=True)
    ap.add_argument("--baseline-zip", type=Path, required=True)
    ap.add_argument("--master-data-dir", type=Path, default=None, help="Optional read-only MasterData dir (defaults to AO_MASTER_DATA_DIR / appsettings.Local.json)")
    ap.add_argument("--spawn-list-dir", type=Path, default=None, help="Optional read-only SpawnList dir (defaults to AO_SPAWN_LIST_DIR / appsettings.Local.json)")
    ap.add_argument("--skip-ui-capture", action="store_true")
    ap.add_argument("--keep-temp", action="store_true")
    args = ap.parse_args()

    patch_zip = args.patch_zip.resolve()
    baseline_zip = args.baseline_zip.resolve()
    if not patch_zip.is_file():
        print(f"Missing --patch-zip: {patch_zip}", file=sys.stderr)
        return 1
    if not baseline_zip.is_file():
        print(f"Missing --baseline-zip: {baseline_zip}", file=sys.stderr)
        return 1

    master_data_dir = resolve_readonly_dir(args.master_data_dir, get_master_data_dir, "MasterDataDir", "master-data-dir")
    spawn_list_dir = resolve_readonly_dir(args.spawn_list_dir, get_spawn_list_dir, "SpawnListDir", "spawn-list-dir")
    if master_data_dir is None or not any(master_data_dir.glob("*.json")):
        print(
            "MasterData JSON directory not found or empty (needed for /admin/gm/gacha/banner/save validation). "
            "Pass --master-data-dir <dir>, set AO_MASTER_DATA_DIR, or configure appsettings.Local.json.",
            file=sys.stderr,
        )
        return 1

    manifest, expected_launcher_sha = verify_patch_manifest(patch_zip)
    includes_launcher = bool(manifest.get("includesLauncher"))
    target_ver = str(manifest.get("version", ""))
    print(f"[GATE4] Baseline={baseline_zip.name} | Patch={patch_zip.name} (v{target_ver}, includesLauncher={includes_launcher})")

    temp_root = Path(tempfile.gettempdir()) / f"ao_gate4_{uuid.uuid4().hex[:10]}"
    temp_root.mkdir(parents=True, exist_ok=True)
    server_proc: subprocess.Popen[bytes] | None = None

    try:
        print("[1/5] Extracting baseline into clean %TEMP%...")
        with zipfile.ZipFile(baseline_zip, "r") as zf:
            zf.extractall(temp_root)
        app_root = locate_app_root(temp_root)
        launcher_exe = app_root / "AOOfflineServer.Launcher.exe"
        server_exe = app_root / "server" / "AOOfflineServer.exe"
        assert server_exe.is_file(), f"Missing server exe: {server_exe}"

        # Rewrite sandbox server port & read-only MasterData/SpawnList paths (never mutates repo or source dirs)
        port = pick_free_port()
        app_settings_path = app_root / "server" / "appsettings.json"
        if app_settings_path.is_file():
            cfg = json.loads(app_settings_path.read_text(encoding="utf-8-sig"))
            ao_cfg = cfg.setdefault("AOServer", {})
            ao_cfg["ListenPort"] = port
            ao_cfg["MasterDataDir"] = str(master_data_dir)
            if spawn_list_dir is not None:
                ao_cfg["SpawnListDir"] = str(spawn_list_dir)
            app_settings_path.write_text(json.dumps(cfg, indent=2), encoding="utf-8")
        base_url = f"http://127.0.0.1:{port}"
        print(f"  Sandbox port={port} | MasterDataDir(RO)={master_data_dir} | SpawnListDir(RO)={spawn_list_dir or '(none)'}")

        print("[2/5] Applying real patch (non-skip self-swap via Start-Process -PassThru)...")
        res_json = temp_root / "patch_result.json"
        apply_pid = start_process_passthru(
            launcher_exe,
            ["--apply-patch-headless", str(patch_zip), "--result-json", str(res_json)],
            app_root,
        )
        print(f"  Spawned apply Launcher PID={apply_pid}")

        start_ts = time.monotonic()
        deadline = start_ts + 90.0
        exited_at: float | None = None
        while time.monotonic() < deadline and not res_json.is_file():
            if not is_pid_alive(apply_pid):
                if exited_at is None:
                    exited_at = time.monotonic()
                elif time.monotonic() - exited_at >= 2.5 and not has_active_helper_for(app_root):
                    swap_log_path = app_root / "_patch_staging" / "swap.log"
                    swap_tail = ""
                    if swap_log_path.is_file():
                        swap_tail = "\nswap.log:\n" + swap_log_path.read_text(encoding="utf-8", errors="replace")[-1000:]
                    raise RuntimeError(
                        f"Apply Launcher PID={apply_pid} exited after {time.monotonic() - start_ts:.1f}s without writing "
                        f"patch_result.json (and no helper process is running). Another Launcher may hold "
                        f"'Local\\AOOfflineServer_Launcher_SingleInstance' mutex — close it and retry.{swap_tail}"
                    )
            else:
                exited_at = None
            time.sleep(0.3)
        assert res_json.is_file(), "Timed out waiting for patch_result.json"
        res_doc = json.loads(res_json.read_text(encoding="utf-8-sig"))
        assert res_doc.get("Ok") is True, f"Patch apply failed: {res_doc}"

        if includes_launcher and expected_launcher_sha:
            swapped = False
            swap_deadline = time.monotonic() + 60.0
            while time.monotonic() < swap_deadline:
                try:
                    if sha256_file(launcher_exe) == expected_launcher_sha:
                        swapped = True
                        break
                except OSError:
                    pass
                time.sleep(0.4)
            assert swapped, f"Launcher.exe SHA did not swap to {expected_launcher_sha[:12]}..."
            print(f"  [PASS] Real non-skip Launcher self-swap verified (SHA={expected_launcher_sha[:12]}...)")

        # Allow any post-swap relaunch to settle, inspect ExecutablePath, then close cleanly
        time.sleep(2.5)
        running_after_swap = list_processes_under(app_root)
        for pinfo in running_after_swap:
            print(f"  Active post-swap process: PID={pinfo['ProcessId']} {pinfo['Name']} ({pinfo['ExecutablePath']})")
            if "Launcher" in str(pinfo.get("Name", "")):
                send_wm_close(int(pinfo["ProcessId"]))
        kill_processes_under(app_root)

        ver_json = json.loads((app_root / "server" / "version.json").read_text(encoding="utf-8-sig"))
        assert ver_json.get("version") == target_ver, f"version.json mismatch: {ver_json.get('version')} != {target_ver}"

        print(f"[3/5] Starting patched server on {base_url} & verifying GM DTO contracts...")
        srv_env = os.environ.copy()
        srv_env["AO_MASTER_DATA_DIR"] = str(master_data_dir)
        if spawn_list_dir is not None:
            srv_env["AO_SPAWN_LIST_DIR"] = str(spawn_list_dir)
        server_proc = subprocess.Popen(
            [str(server_exe)],
            cwd=str(app_root / "server"),
            env=srv_env,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
        )
        assert wait_for_health(base_url, 25.0), f"Patched server failed /health on {base_url}"
        run_gm_dto_checks(base_url)

        print("[4/5] Running UI captures & WM_CLOSE / forced Stop-Process lifecycle checks...")
        if not args.skip_ui_capture:
            ui_dir = temp_root / "ui_captures"
            gm_dir = temp_root / "gm_captures"
            ui_proc = subprocess.run(
                [str(launcher_exe), "--capture-ui", str(ui_dir)],
                cwd=str(app_root),
                capture_output=True,
                text=True,
                timeout=90,
                check=False,
            )
            gm_proc = subprocess.run(
                [str(launcher_exe), "--capture-gm-ui", str(gm_dir)],
                cwd=str(app_root),
                capture_output=True,
                text=True,
                timeout=90,
                check=False,
            )
            ui_pngs = len(list(ui_dir.glob("*.png"))) if ui_dir.is_dir() else 0
            gm_pngs = len(list(gm_dir.glob("*.png"))) if gm_dir.is_dir() else 0
            print(f"  --capture-ui rc={ui_proc.returncode} pngs={ui_pngs} | --capture-gm-ui rc={gm_proc.returncode} pngs={gm_pngs}")
            assert ui_proc.returncode == 0 and ui_pngs > 0, f"--capture-ui failed: rc={ui_proc.returncode}"
            assert gm_proc.returncode == 0 and gm_pngs > 0, f"--capture-gm-ui failed: rc={gm_proc.returncode}"

        # Close server first before GUI lifecycle test
        server_proc.terminate()
        try:
            server_proc.wait(timeout=5)
        except subprocess.TimeoutExpired:
            server_proc.kill()
        server_proc = None

        # WM_CLOSE test (wait for MainWindowHandle so we test closing a real initialized GUI window)
        wm_pid = start_process_passthru(launcher_exe, [], app_root)
        wm_ready = wait_for_main_window(wm_pid)
        wm_ok, wm_status = send_wm_close(wm_pid)
        time.sleep(1.0)
        leftover_wm = list_processes_under(app_root)
        assert wm_ok and not leftover_wm, f"WM_CLOSE failed: ready={wm_ready}, status={wm_status}, ok={wm_ok}, leftover={leftover_wm}"
        print(f"  [PASS] WM_CLOSE left 0 processes (ready={wm_ready}, status={wm_status}).")

        # Forced End Task (Stop-Process -Force) test
        force_pid = start_process_passthru(launcher_exe, [], app_root)
        wait_for_main_window(force_pid)
        time.sleep(1.0)
        subprocess.run(
            ["powershell", "-NoProfile", "-Command", f"Stop-Process -Id {force_pid} -Force -ErrorAction SilentlyContinue"],
            capture_output=True,
            check=False,
        )
        time.sleep(1.5)
        leftover_force = list_processes_under(app_root)
        if leftover_force:
            kill_processes_under(app_root)
            raise AssertionError(f"Forced kill left child processes under %TEMP%: {leftover_force}")
        print("  [PASS] Stop-Process -Force left 0 processes (incl. bundled adb.exe).")
        return 0
    finally:
        if server_proc is not None:
            server_proc.terminate()
            try:
                server_proc.wait(timeout=5)
            except subprocess.TimeoutExpired:
                server_proc.kill()
        kill_processes_under(temp_root)
        if not args.keep_temp:
            print("[5/5] Cleaning up %TEMP% sandbox...")
            for _ in range(5):
                try:
                    if temp_root.exists():
                        shutil.rmtree(temp_root)
                    break
                except OSError:
                    time.sleep(0.5)
            assert not temp_root.exists(), f"Failed deleting temp dir: {temp_root}"
            print("  [PASS] %TEMP% sandbox deleted cleanly.")
        else:
            print(f"[5/5] Keeping temp dir (--keep-temp): {temp_root}")


if __name__ == "__main__":
    raise SystemExit(main())
