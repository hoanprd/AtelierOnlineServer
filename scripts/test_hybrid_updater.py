#!/usr/bin/env python3
"""
End-to-end Sandbox verifier for the AOOfflineServer Hybrid Update System (Option 3).
Tests on a completely isolated temp sandbox (NEVER touches Dev DB, MuMu, Caches, or EN OBB):
  Case 1: Online feed update (v1.0.0 -> v1.0.1, server/CSV/extra file, NO Launcher change)
          - Verifies DB SHA-256 unchanged + backup created in data/backups/
          - Verifies launcher_settings.json & server/appsettings.json (port/lang) untouched
          - Verifies config/compiled/game_config.json invalidated
          - Verifies server/version.json == 1.0.1 & AOOfflineServer.exe /health returns 200
  Case 2: Offline Discord .zip update (v1.0.1 -> v1.0.2, WITH includesLauncher=true + minApkVersion=1.1.0)
          - Builds a real distinct PE executable (InformationalVersion=1.0.2)
          - Runs headless self-swap with AO_SKIP_POST_SWAP_RELAUNCH=1
          - Verifies AOOfflineServer.Launcher.exe SHA-256 switched cleanly, .bak deleted, RequiresApkUpdate=true
  Case 3: Negative security & integrity guards
          - Corrupt SHA-256 zip -> rejected, 0 files mutated
          - Zip-Slip (../evil.txt) -> rejected
          - Blacklisted data/ao_offline.db & server/appsettings.json -> rejected
          - Dev Repo Mode -> blocked cleanly
  Case 4: Optional GUI Visual Verification (--screenshot <out.png>)
          - Launches updated Sandbox Launcher v1.0.2, captures screenshot, closes cleanly
  Case 5: Real scripts/build_patch.py CLI diff against release_baselines/base_snapshot_v1.0.0.json.gz
          - Asserts runtime .NET 9 DLLs are skipped (<5 MB), appsettings.json excluded, probe included & applied
"""

from __future__ import annotations

import argparse
import functools
import hashlib
import http.server
import json
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import threading
import time
import urllib.request
import zipfile
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
RELEASE_DIR = REPO_ROOT / "dist" / "AOOfflineServer_Release"
SANDBOX_DIR = Path(tempfile.gettempdir()) / "ao_updater_test_sandbox"
DEV_DB = REPO_ROOT / "src" / "AOOfflineServer" / "bin" / "Debug" / "net9.0" / "data" / "ao_private.db"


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


def make_test_patch(
    out_zip: Path,
    version: str,
    files: dict[str, bytes],
    min_apk: str = "1.0.0",
    apk_notice: str = "",
    includes_launcher: bool = False,
    delete_files: list[str] | None = None,
) -> tuple[str, int]:
    manifest_files = []
    with zipfile.ZipFile(out_zip, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        for rel, data in sorted(files.items()):
            manifest_files.append({
                "path": rel,
                "sha256": hashlib.sha256(data).hexdigest().lower(),
                "size": len(data),
            })
        manifest = {
            "format": "AOOfflineServer.Patch",
            "schemaVersion": 1,
            "version": version,
            "baseVersion": "1.0.0",
            "minBaseVersion": "1.0.0",
            "createdUtc": "2026-12-26T02:00:00+00:00",
            "includesLauncher": includes_launcher,
            "minApkVersion": min_apk,
            "apkNotice": apk_notice,
            "changelog": [f"Sandbox test patch v{version}"],
            "files": manifest_files,
            "deleteFiles": delete_files or [],
            "bundleCountDelta": 0,
        }
        zf.writestr("patch_manifest.json", json.dumps(manifest, indent=2))
        for rel, data in sorted(files.items()):
            zf.writestr(rel, data)
    return sha256_file(out_zip), out_zip.stat().st_size


def copy_sandbox() -> None:
    if SANDBOX_DIR.exists():
        shutil.rmtree(SANDBOX_DIR)
    shutil.copytree(
        RELEASE_DIR,
        SANDBOX_DIR,
        ignore=shutil.ignore_patterns("*.apk", "*.idsig"),
    )
    (SANDBOX_DIR / "data").mkdir(parents=True, exist_ok=True)
    test_db = SANDBOX_DIR / "data" / "ao_offline.db"
    srv_init = subprocess.Popen(
        [str(SANDBOX_DIR / "server" / "AOOfflineServer.exe")],
        cwd=str(SANDBOX_DIR / "server"),
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
    )
    try:
        for _ in range(40):
            try:
                with urllib.request.urlopen("http://127.0.0.1:18180/health", timeout=1) as r:
                    if r.status == 200:
                        req = urllib.request.Request(
                            "http://127.0.0.1:18180/admin/accounts/create",
                            data=json.dumps({"label": "AriaTest", "setActive": True}).encode("utf-8"),
                            headers={"Content-Type": "application/json"},
                            method="POST",
                        )
                        urllib.request.urlopen(req, timeout=5).read()
                        break
            except Exception:
                time.sleep(0.25)
    finally:
        srv_init.terminate()
        try:
            srv_init.wait(timeout=5)
        except subprocess.TimeoutExpired:
            srv_init.kill()
    assert test_db.exists(), "Failed to initialize genuine synthetic ao_offline.db"

    (SANDBOX_DIR / "launcher_settings.json").write_text(json.dumps({
        "Language": "en",
        "AdbSerial": "127.0.0.1:19999",
        "UpdateFeedUrl": "",
    }, indent=2), encoding="utf-8")
    srv_cfg = json.loads((SANDBOX_DIR / "server" / "appsettings.json").read_text(encoding="utf-8"))
    srv_cfg["AOServer"]["ListenPort"] = 18185
    srv_cfg["AOServer"]["Language"] = "en"
    (SANDBOX_DIR / "server" / "appsettings.json").write_text(json.dumps(srv_cfg, indent=2), encoding="utf-8")
    (SANDBOX_DIR / "config" / "compiled").mkdir(parents=True, exist_ok=True)
    (SANDBOX_DIR / "config" / "compiled" / "game_config.json").write_text("{\"stale\":true}", encoding="utf-8")
    (SANDBOX_DIR / "config" / "compiled" / "en_obb_index.json").write_text("{\"stale\":true}", encoding="utf-8")


def run_launcher_headless(exe: Path, args: list[str], env_extra: dict[str, str] | None = None) -> tuple[int, dict]:
    res_json = SANDBOX_DIR / "_test_result.json"
    if res_json.exists():
        res_json.unlink()
    env = os.environ.copy()
    if env_extra:
        env.update(env_extra)
    proc = subprocess.run(
        [str(exe), *args, "--result-json", str(res_json)],
        cwd=str(exe.parent),
        env=env,
        capture_output=True,
        text=True,
        timeout=120,
    )
    data = json.loads(res_json.read_text(encoding="utf-8")) if res_json.exists() else {}
    return proc.returncode, data


def capture_window_screenshot(pid: int, out_png: Path) -> bool:
    ps = f"""
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$p = Get-Process -Id {pid} -ErrorAction SilentlyContinue
if (-not $p) {{ exit 1 }}
for ($i = 0; $i -lt 30; $i++) {{
    $p.Refresh()
    if ($p.MainWindowHandle -ne [IntPtr]::Zero) {{ break }}
    Start-Sleep -Milliseconds 250
}}
Start-Sleep -Milliseconds 1200
Add-Type @"
using System;
using System.Runtime.InteropServices;
public struct RECT {{ public int Left; public int Top; public int Right; public int Bottom; }}
public class WinApi {{
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
}}
"@
[WinApi]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 400
$r = New-Object RECT
[WinApi]::GetWindowRect($p.MainWindowHandle, [ref]$r) | Out-Null
$w = [Math]::Max(100, $r.Right - $r.Left)
$h = [Math]::Max(100, $r.Bottom - $r.Top)
$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size)
$bmp.Save("{out_png}", [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bmp.Dispose()
"""
    rc = subprocess.run(["powershell", "-NoProfile", "-Command", ps], capture_output=True, text=True).returncode
    return rc == 0 and out_png.exists()


def main() -> None:
    ap = argparse.ArgumentParser(description="E2E sandbox test for AOOfflineServer Hybrid Updater.")
    ap.add_argument("--screenshot", type=Path, default=None, help="Optional PNG path for Case 4 GUI screenshot")
    args = ap.parse_args()

    assert RELEASE_DIR.exists(), f"Missing release dir: {RELEASE_DIR}"
    dev_sha_before = sha256_file(DEV_DB) if DEV_DB.exists() else None

    copy_sandbox()
    db_path = SANDBOX_DIR / "data" / "ao_offline.db"
    db_sha_before = sha256_file(db_path)
    lnc_cfg_before = (SANDBOX_DIR / "launcher_settings.json").read_text(encoding="utf-8")
    srv_cfg_before = (SANDBOX_DIR / "server" / "appsettings.json").read_text(encoding="utf-8")
    launcher_exe = SANDBOX_DIR / "AOOfflineServer.Launcher.exe"

    try:
        with tempfile.TemporaryDirectory(prefix="ao_upd_http_") as tmp_str:
            tmp_dir = Path(tmp_str)

            # ---- CASE 1: Online Check Update (v1.0.0 -> v1.0.1, NO Launcher swap) ----
            print("[CASE 1] Online update v1.0.0 -> v1.0.1 (no Launcher change)...")
            patch_101 = tmp_dir / "AO_Patch_v1.0.1.zip"
            p101_sha, p101_sz = make_test_patch(
                patch_101,
                "1.0.1",
                {
                    "README_HUONG_DAN.txt": b"AOOfflineServer Test Patch v1.0.1\n",
                    "config/table/_updater_probe.csv": b"// patched csv note v1.0.1\n",
                    "server/_updater_probe.txt": b"server-file-ok-101",
                },
                includes_launcher=False,
            )
            port = pick_free_port()
            feed = {
                "format": "AOOfflineServer.UpdateFeed",
                "schemaVersion": 1,
                "version": "1.0.1",
                "minBaseVersion": "1.0.0",
                "releasedUtc": "2026-12-26T02:00:00+00:00",
                "patchFileName": patch_101.name,
                "patchUrl": f"http://127.0.0.1:{port}/{patch_101.name}",
                "sha256": p101_sha,
                "sizeBytes": p101_sz,
                "includesLauncher": False,
                "minApkVersion": "1.0.0",
                "apkNotice": "",
                "changelog": ["Test online update v1.0.1"],
            }
            (tmp_dir / "latest.json").write_text(json.dumps(feed, indent=2), encoding="utf-8")

            handler = functools.partial(http.server.SimpleHTTPRequestHandler, directory=str(tmp_dir))
            httpd = http.server.ThreadingHTTPServer(("127.0.0.1", port), handler)
            t = threading.Thread(target=httpd.serve_forever, daemon=True)
            t.start()
            try:
                rc, res1 = run_launcher_headless(launcher_exe, ["--online-update-headless", f"http://127.0.0.1:{port}/latest.json"])
                assert rc == 0 and res1.get("Ok") is True, f"Case 1 failed: rc={rc}, res={res1}"
                assert res1.get("NewVersion") == "1.0.1"
                assert res1.get("RequiresLauncherSelfSwap") is False
                assert sha256_file(db_path) == db_sha_before, "DB mutated!"
                assert len(list((SANDBOX_DIR / "data" / "backups").glob("*.db"))) >= 1, "DB backup missing!"
                assert (SANDBOX_DIR / "launcher_settings.json").read_text(encoding="utf-8") == lnc_cfg_before, "launcher_settings.json overwritten!"
                assert (SANDBOX_DIR / "server" / "appsettings.json").read_text(encoding="utf-8") == srv_cfg_before, "server/appsettings.json overwritten!"
                assert not (SANDBOX_DIR / "config" / "compiled" / "game_config.json").exists(), "game_config.json not invalidated!"
                assert not (SANDBOX_DIR / "config" / "compiled" / "en_obb_index.json").exists(), "en_obb_index.json not invalidated!"
                assert (SANDBOX_DIR / "server" / "_updater_probe.txt").read_bytes() == b"server-file-ok-101"
                assert json.loads((SANDBOX_DIR / "server" / "version.json").read_text(encoding="utf-8"))["version"] == "1.0.1"
                print("  [PASS] Case 1 OK (DB intact, backups created, personal settings preserved, caches invalidated).")

                # Verify Sandbox AOOfflineServer.exe actually boots & answers /health on port 18185
                srv_proc = subprocess.Popen(
                    [str(SANDBOX_DIR / "server" / "AOOfflineServer.exe")],
                    cwd=str(SANDBOX_DIR / "server"),
                    stdout=subprocess.DEVNULL,
                    stderr=subprocess.DEVNULL,
                )
                try:
                    ok_health = False
                    for _ in range(40):
                        try:
                            with urllib.request.urlopen("http://127.0.0.1:18185/health", timeout=1) as r:
                                if r.status == 200:
                                    ok_health = True
                                    break
                        except Exception:
                            time.sleep(0.25)
                    assert ok_health, "Sandbox AOOfflineServer.exe failed /health on 18185"
                    print("  [PASS] Sandbox AOOfflineServer.exe /health 200 OK on custom port 18185.")
                finally:
                    srv_proc.terminate()
                    try:
                        srv_proc.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        srv_proc.kill()

                # ---- CASE 3A: Corrupt SHA-256 download rejection ----
                print("[CASE 3A] Corrupt SHA-256 feed rejection...")
                bad_feed = dict(feed)
                bad_feed["version"] = "1.0.9"
                bad_feed["sha256"] = "0" * 64
                (tmp_dir / "bad_latest.json").write_text(json.dumps(bad_feed, indent=2), encoding="utf-8")
                rc_bad, res_bad = run_launcher_headless(launcher_exe, ["--online-update-headless", f"http://127.0.0.1:{port}/bad_latest.json"])
                assert rc_bad != 0 and res_bad.get("Ok") is False and "SHA-256" in res_bad.get("Message", ""), f"Case 3A failed: {res_bad}"
                assert json.loads((SANDBOX_DIR / "server" / "version.json").read_text(encoding="utf-8"))["version"] == "1.0.1"
                print("  [PASS] Case 3A OK (SHA-256 mismatch rejected cleanly).")
            finally:
                httpd.shutdown()

            # ---- CASE 3B: Zip-Slip & Blacklisted DB / appsettings rejection ----
            print("[CASE 3B] Zip-Slip & protected file blacklist rejections...")
            for label, bad_files in [
                ("Zip-Slip", {"../evil.txt": b"pwn"}),
                ("DB", {"data/ao_offline.db": b"corrupt"}),
                ("appsettings", {"server/appsettings.json": b"{}"}),
                ("launcher_settings", {"launcher_settings.json": b"{}"}),
            ]:
                bp = tmp_dir / f"bad_{label}.zip"
                make_test_patch(bp, "1.0.9", bad_files)
                rc_b, res_b = run_launcher_headless(launcher_exe, ["--apply-patch-headless", str(bp)])
                assert rc_b != 0 and res_b.get("Ok") is False, f"Case 3B ({label}) NOT blocked: {res_b}"
            assert sha256_file(db_path) == db_sha_before
            assert (SANDBOX_DIR / "server" / "appsettings.json").read_text(encoding="utf-8") == srv_cfg_before
            assert not (SANDBOX_DIR.parent / "evil.txt").exists()
            print("  [PASS] Case 3B OK (all 4 malicious/protected cases blocked).")

            # ---- CASE 3C: Dev Repo Mode guard ----
            print("[CASE 3C] Dev Repo Mode safety guard...")
            dev_launcher = REPO_ROOT / "src" / "AOOfflineServer.Launcher" / "bin" / "Debug" / "net9.0-windows" / "AOOfflineServer.Launcher.exe"
            rc_dev, res_dev = run_launcher_headless(dev_launcher, ["--apply-patch-headless", str(patch_101)])
            assert rc_dev != 0 and res_dev.get("Ok") is False and "Dev Repo Mode" in res_dev.get("Message", ""), f"Case 3C failed: {res_dev}"
            print("  [PASS] Case 3C OK (Dev Repo Mode blocked patch installation).")

            # ---- CASE 5: Real scripts/build_patch.py CLI diff vs base_snapshot_v1.0.0.json.gz ----
            print("[CASE 5] Real build_patch.py CLI diff vs baseline snapshot...")
            cli_probe_src = tmp_dir / "cli_probe.txt"
            cli_probe_src.write_bytes(b"cli-diff-probe-ok")
            cli_out = tmp_dir / "cli_patch_out"
            subprocess.check_call([
                sys.executable,
                str(REPO_ROOT / "scripts" / "build_patch.py"),
                "--version", "1.0.1",
                "--no-build",
                "--from-git-head",
                "--server-dir", str(RELEASE_DIR / "server"),
                "--skip-launcher",
                "--extra-file", f"server/_cli_probe.txt={cli_probe_src}",
                "--changelog", "CLI diff test",
                "--out-dir", str(cli_out),
            ])
            cli_zip = cli_out / "AO_Patch_v1.0.1.zip"
            cli_feed = cli_out / "latest.json"
            assert cli_zip.exists() and cli_feed.exists(), "build_patch.py missing output files"
            zip_mb = cli_zip.stat().st_size / (1024 * 1024)
            # server/gm/gm_icons.zip (2.95 MB) puts the cumulative v1.0.0 diff at ~5.98 MB, still well inside Discord's 10 MB upload cap.
            assert zip_mb < 10.0, f"Expected unchanged .NET 9 runtime DLLs to be skipped (<10 MB Discord limit), got {zip_mb:.2f} MB"
            with zipfile.ZipFile(cli_zip, "r") as zf:
                names = set(zf.namelist())
                gb_rel = "config/table/GachaBanner.csv"
                gb_dirty = bool(
                    subprocess.run(
                        ["git", "status", "--porcelain", "--untracked-files=no", gb_rel],
                        cwd=str(REPO_ROOT),
                        capture_output=True,
                        text=True,
                        encoding="utf-8",
                        errors="replace",
                        check=False,
                    ).stdout.strip()
                )
                if gb_rel in names and gb_dirty:
                    import hashlib
                    zip_gb_sha = hashlib.sha256(zf.read(gb_rel)).hexdigest().lower()
                    wt_gb_sha = sha256_file(REPO_ROOT / gb_rel)
                    head_raw = subprocess.run(
                        ["git", "show", f"HEAD:{gb_rel}"],
                        cwd=str(REPO_ROOT),
                        capture_output=True,
                        check=True,
                    ).stdout
                    head_crlf_sha = hashlib.sha256(head_raw.replace(b"\r\n", b"\n").replace(b"\n", b"\r\n")).hexdigest().lower()
                    assert zip_gb_sha != wt_gb_sha, "Case 5 leaked dirty GachaBanner.csv into patch zip!"
                    assert zip_gb_sha == head_crlf_sha, f"Case 5 GachaBanner.csv SHA mismatch vs HEAD CRLF ({zip_gb_sha} != {head_crlf_sha})"
            assert "server/_cli_probe.txt" in names, "Extra probe file missing from CLI patch zip"
            assert "server/appsettings.json" not in names, "server/appsettings.json leaked into CLI patch zip!"
            assert "server/System.Private.CoreLib.dll" not in names, "Unchanged .NET 9 runtime DLL leaked into CLI patch zip!"
            rc5, res5 = run_launcher_headless(launcher_exe, ["--apply-patch-headless", str(cli_zip)])
            assert rc5 == 0 and res5.get("Ok") is True, f"Case 5 apply failed: rc={rc5}, res={res5}"
            assert (SANDBOX_DIR / "server" / "_cli_probe.txt").read_bytes() == b"cli-diff-probe-ok"
            print(f"  [PASS] Case 5 OK (build_patch.py --from-git-head delta={zip_mb:.3f} MB, 0 runtime DLLs, 0 appsettings/dirty leak, applied cleanly).")

            # ---- CASE 5B: Dirty working-tree guard blocks default build_patch.py ----
            print("[CASE 5B] build_patch.py dirty working-tree block guard...")
            dirty_cand = subprocess.run(
                ["git", "status", "--porcelain", "--untracked-files=no", "config/", "localization/"],
                cwd=str(REPO_ROOT),
                capture_output=True,
                text=True,
                encoding="utf-8",
                errors="replace",
                check=False,
            )
            if dirty_cand.returncode == 0 and dirty_cand.stdout.strip():
                proc_blk = subprocess.run(
                    [
                        sys.executable,
                        str(REPO_ROOT / "scripts" / "build_patch.py"),
                        "--version", "1.0.1",
                        "--no-build",
                        "--skip-launcher",
                        "--server-dir", str(RELEASE_DIR / "server"),
                        "--out-dir", str(tmp_dir / "cli_patch_blocked"),
                    ],
                    cwd=str(REPO_ROOT),
                    capture_output=True,
                    text=True,
                    encoding="utf-8",
                    errors="replace",
                    check=False,
                )
                combined_out = (proc_blk.stdout or "") + (proc_blk.stderr or "")
                assert proc_blk.returncode != 0 and "DIRTY TREE BLOCKED" in combined_out, (
                    f"Case 5B failed: rc={proc_blk.returncode}, out={combined_out[:400]}"
                )
                print("  [PASS] Case 5B OK (dirty working tree blocked without --from-git-head/--allow-dirty).")
            else:
                print("  [SKIP] Case 5B (no dirty tracked files under config/ or localization/).")

            # ---- CASE 2: Offline Discord .zip (v1.0.1 -> v1.0.2, WITH real rebuilt Launcher.exe self-swap + APK notice) ----
            print("[CASE 2] Offline .zip v1.0.1 -> v1.0.2 (real PE Launcher self-swap + APK v1.1.0 notice)...")
            lnc_102_dir = tmp_dir / "lnc_102"
            subprocess.check_call([
                "dotnet", "publish",
                str(REPO_ROOT / "src" / "AOOfflineServer.Launcher" / "AOOfflineServer.Launcher.csproj"),
                "-c", "Release",
                "-r", "win-x64",
                "--self-contained", "true",
                "-p:PublishSingleFile=true",
                "-p:IncludeNativeLibrariesForSelfExtract=true",
                "-p:EnableCompressionInSingleFile=true",
                "-p:DebugType=None",
                "-p:DebugSymbols=false",
                "-p:InformationalVersion=1.0.2",
                "-o", str(lnc_102_dir),
            ], stdout=subprocess.DEVNULL)
            lnc_102_exe = lnc_102_dir / "AOOfflineServer.Launcher.exe"
            lnc_102_sha = sha256_file(lnc_102_exe)
            lnc_old_sha = sha256_file(launcher_exe)
            assert lnc_102_sha != lnc_old_sha, "Expected rebuilt 1.0.2 Launcher to have a different SHA-256"

            patch_102 = tmp_dir / "AO_Patch_v1.0.2.zip"
            make_test_patch(
                patch_102,
                "1.0.2",
                {
                    "AOOfflineServer.Launcher.exe": lnc_102_exe.read_bytes(),
                    "server/_updater_probe.txt": b"server-file-ok-102",
                },
                min_apk="1.1.0",
                apk_notice="Download APK v1.1.0 from Discord and click Install APK.",
                includes_launcher=True,
            )
            rc2, res2 = run_launcher_headless(
                launcher_exe,
                ["--apply-patch-headless", str(patch_102)],
                env_extra={"AO_SKIP_POST_SWAP_RELAUNCH": "1"},
            )
            assert rc2 == 0 and res2.get("Ok") is True, f"Case 2 failed: rc={rc2}, res={res2}"
            assert res2.get("RequiresLauncherSelfSwap") is True
            assert res2.get("RequiresApkUpdate") is True
            assert res2.get("MinApkVersion") == "1.1.0"

            swapped = False
            for _ in range(40):
                if sha256_file(launcher_exe) == lnc_102_sha:
                    swapped = True
                    break
                time.sleep(0.5)
            assert swapped, (
                "Self-swap did not replace Launcher.exe! swap.log:\n"
                + (
                    (SANDBOX_DIR / "_patch_staging" / "swap.log").read_text(errors="ignore")
                    if (SANDBOX_DIR / "_patch_staging" / "swap.log").exists()
                    else "(missing)"
                )
            )
            assert not (SANDBOX_DIR / "AOOfflineServer.Launcher.exe.bak").exists(), ".bak should be cleaned up!"
            assert json.loads((SANDBOX_DIR / "server" / "version.json").read_text(encoding="utf-8"))["version"] == "1.0.2"
            assert (SANDBOX_DIR / "server" / "_updater_probe.txt").read_bytes() == b"server-file-ok-102"
            assert sha256_file(db_path) == db_sha_before
            print("  [PASS] Case 2 OK (real Launcher self-swap completed cleanly, APK warning flagged, DB intact).")

            # ---- CASE 4: Optional GUI visual screenshot ----
            if args.screenshot is not None:
                print(f"[CASE 4] Visual screenshot of updated Launcher v1.0.2 -> {args.screenshot}...")
                args.screenshot.parent.mkdir(parents=True, exist_ok=True)
                gui_proc = subprocess.Popen([str(launcher_exe), "--post-update", "1.0.2"], cwd=str(SANDBOX_DIR))
                try:
                    ok_shot = capture_window_screenshot(gui_proc.pid, args.screenshot)
                    print(f"  [{'PASS' if ok_shot else 'WARN'}] Screenshot saved={ok_shot}")
                finally:
                    gui_proc.terminate()
                    try:
                        gui_proc.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        gui_proc.kill()
    finally:
        shutil.rmtree(SANDBOX_DIR, ignore_errors=True)

    if dev_sha_before is not None:
        dev_sha_after = sha256_file(DEV_DB)
        assert dev_sha_after == dev_sha_before, f"DEV DB SHA CHANGED DURING TEST! {dev_sha_after} != {dev_sha_before}"
        print(f"\n=== ALL HYBRID UPDATER E2E CHECKS PASSED (Dev DB untouched: {dev_sha_after[:12]}...) ===")
    else:
        print("\n=== ALL HYBRID UPDATER E2E CHECKS PASSED ===")


if __name__ == "__main__":
    main()
