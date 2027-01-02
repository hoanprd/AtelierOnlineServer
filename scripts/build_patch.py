#!/usr/bin/env python3
"""
Cumulative patch packager for AOOfflineServer (Hybrid Option 3: 1 Core Engine, 2 Delivery Channels).
Diffs current build/config/localization/bundle sources against release_baselines/base_snapshot_v1.0.0.json.gz
to produce:
  - dist/patches/v<version>/AO_Patch_v<version>.zip  (contains patch_manifest.json + changed files only)
  - dist/patches/v<version>/latest.json              (GitHub Releases static CDN feed manifest)

Default Launcher rule (2A): includes AOOfflineServer.Launcher.exe ONLY when its SHA-256 differs from baseline.
Overrides: --include-launcher (force include), --skip-launcher (force exclude, e.g. <10 MB Discord upload).
"""

from __future__ import annotations

import argparse
import gzip
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
import zipfile
from datetime import datetime, timezone
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_BASE_SNAPSHOT = REPO_ROOT / "release_baselines" / "base_snapshot_v1.0.0.json.gz"
DEFAULT_REPO = "hoanprd/AOOfflineServer-Updates"
LOCAL_CFG_PATH = REPO_ROOT / "src" / "AOOfflineServer" / "appsettings.Local.json"

HARD_BLACKLIST_EXACT = {
    "launcher_settings.json",
    "server/appsettings.json",
    "server/appsettings.local.json",
    "server/appsettings.local.example.json",
    "server/createdump.exe",
    "server/web.config",
    "appsettings.json",
    "appsettings.local.json",
    "server/version.json",
    "bundle_pack_manifest.json",
}

HARD_BLACKLIST_PREFIXES = (
    "data/backups/",
    "data/caches/",
    "data/enobb/",
    "client/",
    "tools/",
    "config/compiled/",
    "config/backups/",
    "_patch_staging/",
)


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().lower()


def normalize_text_lf(data: bytes) -> bytes:
    return data.replace(b"\r\n", b"\n")


def normalize_text_crlf(data: bytes) -> bytes:
    return normalize_text_lf(data).replace(b"\n", b"\r\n")


def should_normalize_csv_crlf(rel: str) -> bool:
    low = rel.replace("\\", "/").lstrip("/").lower()
    return low.endswith(".csv") and (low.startswith("config/table/") or low.startswith("config/master_override/"))


def detect_dirty_tracked_files(repo_root: Path) -> set[str]:
    proc = subprocess.run(
        ["git", "status", "--porcelain", "--untracked-files=no"],
        cwd=str(repo_root),
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=False,
    )
    if proc.returncode != 0:
        return set()
    dirty: set[str] = set()
    for line in proc.stdout.splitlines():
        if len(line) < 4:
            continue
        raw_path = line[3:].strip()
        if " -> " in raw_path:
            raw_path = raw_path.split(" -> ", 1)[1].strip()
        if len(raw_path) >= 2 and raw_path.startswith('"') and raw_path.endswith('"'):
            raw_path = raw_path[1:-1].replace('\\"', '"').replace("\\\\", "\\")
        norm = raw_path.replace("\\", "/")
        while norm.startswith("./"):
            norm = norm[2:]
        norm = norm.lstrip("/")
        if norm:
            dirty.add(norm)
    return dirty


def export_git_head_file(repo_root: Path, rel: str, dest: Path) -> None:
    proc = subprocess.run(
        ["git", "show", f"HEAD:{rel}"],
        cwd=str(repo_root),
        capture_output=True,
        check=False,
    )
    if proc.returncode != 0:
        err = proc.stderr.decode("utf-8", errors="replace").strip()
        raise RuntimeError(f"Failed to read HEAD:{rel} via git show: {err}")
    data = proc.stdout
    if should_normalize_csv_crlf(rel):
        data = normalize_text_crlf(data)
    dest.parent.mkdir(parents=True, exist_ok=True)
    dest.write_bytes(data)


def detect_launcher_changes(repo_root: Path, dirty_all: set[str], preferred_ref: str = "v1.0.0") -> tuple[bool, str]:
    prefixes = ("src/AOOfflineServer.Launcher/", "src/AOOfflineServer.Core/")
    dirty_hits = sorted(r for r in dirty_all if r.startswith(prefixes))
    if dirty_hits:
        return True, f"dirty working-tree change(s): {', '.join(dirty_hits[:5])}"
    ref_check = subprocess.run(
        ["git", "rev-parse", "--verify", "--quiet", preferred_ref],
        cwd=str(repo_root),
        capture_output=True,
        check=False,
    )
    if ref_check.returncode != 0:
        return True, f"ref '{preferred_ref}' not found — publishing launcher safely"
    diff_proc = subprocess.run(
        ["git", "diff", "--name-only", f"{preferred_ref}..HEAD", "--", *prefixes],
        cwd=str(repo_root),
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=False,
    )
    if diff_proc.returncode != 0:
        return True, f"git diff failed against '{preferred_ref}' — publishing launcher safely"
    changed = [line.strip() for line in diff_proc.stdout.splitlines() if line.strip()]
    if changed:
        return True, f"{len(changed)} file(s) changed vs {preferred_ref} under Launcher/Core (e.g. {changed[0]})"
    return False, f"0 file(s) changed vs {preferred_ref} under Launcher/Core — skipping Launcher publish/bundle"


def is_blacklisted(rel: str) -> bool:
    low = rel.replace("\\", "/").lstrip("/").lower()
    if low.endswith(".db") or low.endswith(".db-wal") or low.endswith(".db-shm") or low.endswith(".pdb"):
        return True
    if low in HARD_BLACKLIST_EXACT:
        return True
    return any(low.startswith(p) for p in HARD_BLACKLIST_PREFIXES)


def load_local_paths() -> dict[str, str]:
    paths: dict[str, str] = {}
    if LOCAL_CFG_PATH.exists():
        data = json.loads(LOCAL_CFG_PATH.read_text(encoding="utf-8-sig"))
        ao = data.get("AOServer", {})
        for k in ("MasterDataDir", "SpawnListDir"):
            if ao.get(k):
                paths[k] = str(ao[k])
    paths.setdefault("MasterDataDir", os.environ.get("AO_MASTER_DATA_DIR", str(REPO_ROOT / "data" / "master")))
    paths.setdefault("SpawnListDir", os.environ.get("AO_SPAWN_LIST_DIR", str(REPO_ROOT / "data" / "SpawnList")))
    return paths


def find_gh_exe() -> str | None:
    found = shutil.which("gh")
    if found:
        return found
    for env_key in ("ProgramFiles", "ProgramFiles(x86)"):
        base = os.environ.get(env_key)
        if not base:
            continue
        cand = Path(base) / "GitHub CLI" / "gh.exe"
        if cand.exists():
            return str(cand)
    return None


def publish_server(out_dir: Path) -> None:
    print("[PATCH BUILD] Publishing AOOfflineServer (win-x64 self-contained)...", flush=True)
    subprocess.check_call([
        "dotnet", "publish",
        str(REPO_ROOT / "src" / "AOOfflineServer" / "AOOfflineServer.csproj"),
        "-c", "Release",
        "-r", "win-x64",
        "--self-contained", "true",
        "-p:PublishReleasePackage=true",
        "-p:DebugType=None",
        "-p:DebugSymbols=false",
        "-o", str(out_dir),
    ])
    for junk in ("createdump.exe", "web.config", "appsettings.Local.example.json"):
        jp = out_dir / junk
        if jp.exists():
            jp.unlink()
    for pdb in out_dir.rglob("*.pdb"):
        pdb.unlink()


def publish_launcher(out_dir: Path, informational_version: str | None = None) -> Path:
    print("[PATCH BUILD] Publishing AOOfflineServer.Launcher (win-x64 single-file)...", flush=True)
    cmd = [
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
        "-o", str(out_dir),
    ]
    if informational_version:
        cmd.append(f"-p:InformationalVersion={informational_version}")
    subprocess.check_call(cmd)
    exe = out_dir / "AOOfflineServer.Launcher.exe"
    if not exe.exists():
        raise FileNotFoundError(f"Launcher publish output missing: {exe}")
    return exe


def write_feed_json(out_dir: Path, feed: dict[str, object]) -> Path:
    out_dir.mkdir(parents=True, exist_ok=True)
    p = out_dir / "latest.json"
    p.write_text(json.dumps(feed, indent=2, ensure_ascii=False), encoding="utf-8")
    return p


def load_changelog(args: argparse.Namespace) -> list[str]:
    notes: list[str] = list(args.changelog or [])
    if args.changelog_file:
        cf = Path(args.changelog_file)
        if not cf.exists():
            raise FileNotFoundError(f"Changelog file not found: {cf}")
        for line in cf.read_text(encoding="utf-8-sig").splitlines():
            s = line.strip()
            if s:
                notes.append(s)
    return notes


def publish_to_github(repo: str, version: str, assets: list[Path], changelog: list[str], apk_notice: str) -> None:
    gh = find_gh_exe()
    if not gh:
        raise RuntimeError("GitHub CLI (gh) not found. Install via: winget install --id GitHub.cli -e")
    tag = f"v{version}" if not version.startswith("v") else version
    notes_lines = [f"## AOOfflineServer {tag}"]
    if changelog:
        notes_lines.extend(f"- {c}" for c in changelog)
    if apk_notice:
        notes_lines.append("")
        notes_lines.append(f"> **APK Notice:** {apk_notice}")
    notes = "\n".join(notes_lines)
    cmd = [gh, "release", "create", tag, *[str(a) for a in assets], "--repo", repo, "--title", f"AOOfflineServer {tag}", "--notes", notes]
    print(f"[PUBLISH] {' '.join(cmd)}", flush=True)
    subprocess.check_call(cmd)


def main() -> None:
    ap = argparse.ArgumentParser(description="Build cumulative AOOfflineServer patch .zip + latest.json feed.")
    ap.add_argument("--version", required=True, help="Target semantic version (e.g. 1.0.1)")
    ap.add_argument("--baseline", type=Path, default=DEFAULT_BASE_SNAPSHOT)
    ap.add_argument("--min-base-version", default=None, help="Minimum base version required (defaults to baseline version)")
    ap.add_argument("--changelog", action="append", default=[], help="Changelog line (repeatable)")
    ap.add_argument("--changelog-file", default=None, help="UTF-8 file with one changelog line per entry")
    ap.add_argument("--min-apk-version", default="1.0.0", help="Minimum Discord client APK version")
    ap.add_argument("--apk-notice", default="", help="Optional warning banner shown on Launcher if APK update needed")
    ap.add_argument("--repo", default=DEFAULT_REPO, help="Public GitHub Releases repo (owner/repo)")
    ap.add_argument("--include-launcher", action="store_true", help="Force-include AOOfflineServer.Launcher.exe")
    ap.add_argument("--skip-launcher", action="store_true", help="Force-exclude AOOfflineServer.Launcher.exe (Discord <10 MB mode)")
    ap.add_argument("--auto-launcher", action="store_true", help="Skip Launcher publish/bundle when git diff shows 0 changes in Launcher/Core vs baseline tag")
    ap.add_argument("--no-build", action="store_true", help="Reuse --server-dir / --launcher-exe instead of running dotnet publish")
    ap.add_argument("--server-dir", type=Path, default=None, help="Pre-published server output dir (with --no-build)")
    ap.add_argument("--launcher-exe", type=Path, default=None, help="Pre-published Launcher exe (with --no-build)")
    ap.add_argument("--extra-file", action="append", default=[], help="Test/override mapping 'rel/path=local/file/path'")
    ap.add_argument("--extra-delete", action="append", default=[], help="Explicit deleteFiles entry")
    ap.add_argument("--out-dir", type=Path, default=None)
    ap.add_argument("--baseline-feed-only", action="store_true", help="Emit initial v1.0.0 latest.json without patch zip")
    ap.add_argument("--from-git-head", action="store_true", help="Substitute dirty tracked candidate files with clean HEAD blobs (CSV normalized to CRLF)")
    ap.add_argument("--allow-dirty", action="store_true", help="Allow packaging dirty tracked working-tree files directly (with warning)")
    ap.add_argument("--publish", action="store_true", help="Create GitHub Release via gh CLI after building")
    args = ap.parse_args()

    if sum(bool(x) for x in (args.include_launcher, args.skip_launcher, args.auto_launcher)) > 1:
        raise ValueError("Pass at most one of --include-launcher, --skip-launcher, or --auto-launcher.")
    if args.from_git_head and args.allow_dirty:
        raise ValueError("Cannot pass both --from-git-head and --allow-dirty.")

    ver = args.version.lstrip("vV").strip()
    out_dir = (args.out_dir or (REPO_ROOT / "dist" / "patches" / f"v{ver}")).resolve()
    changelog = load_changelog(args)

    if args.baseline_feed_only:
        feed = {
            "format": "AOOfflineServer.UpdateFeed",
            "schemaVersion": 1,
            "version": ver,
            "minBaseVersion": ver,
            "releasedUtc": datetime.now(timezone.utc).isoformat(),
            "patchFileName": "",
            "patchUrl": "",
            "sha256": "",
            "sizeBytes": 0,
            "includesLauncher": False,
            "minApkVersion": args.min_apk_version,
            "apkNotice": args.apk_notice,
            "changelog": changelog or [f"Baseline release v{ver}."],
        }
        feed_path = write_feed_json(out_dir, feed)
        print(f"[BASELINE FEED OK] {feed_path}")
        if args.publish:
            publish_to_github(args.repo, ver, [feed_path], changelog or [f"Baseline release v{ver}."], args.apk_notice)
        return

    if not args.baseline.exists():
        raise FileNotFoundError(f"Baseline snapshot not found: {args.baseline}. Run build_release.py first.")

    with gzip.open(args.baseline, "rb") as gz:
        baseline_doc = json.loads(gz.read().decode("utf-8"))
    base_version = str(baseline_doc["version"])
    min_base = args.min_base_version or base_version
    base_files: dict[str, dict[str, object]] = baseline_doc["files"]
    paths = load_local_paths()

    dirty_all = detect_dirty_tracked_files(REPO_ROOT)
    dirty_src = sorted(r for r in dirty_all if r.startswith("src/")) if not args.no_build else []
    if dirty_src and not args.allow_dirty:
        print("[DIRTY TREE BLOCKED] Refusing dotnet publish while src/ has dirty tracked file(s):")
        for r in dirty_src:
            print(f"  - {r}")
        print("Commit/stash src/ changes first, or pass --allow-dirty explicitly if intentional.", file=sys.stderr)
        raise SystemExit(2)

    skip_launcher_effective = bool(args.skip_launcher)
    if args.auto_launcher:
        lnc_changed, lnc_reason = detect_launcher_changes(REPO_ROOT, dirty_all, f"v{base_version}")
        print(f"[AUTO-LAUNCHER] {lnc_reason}")
        if not lnc_changed:
            skip_launcher_effective = True

    with tempfile.TemporaryDirectory(prefix="ao_patch_build_") as tmp_str:
        tmp_dir = Path(tmp_str)
        server_dir = args.server_dir
        launcher_exe = args.launcher_exe

        if not args.no_build:
            server_dir = tmp_dir / "server"
            publish_server(server_dir)
            if not skip_launcher_effective:
                launcher_exe = publish_launcher(tmp_dir / "launcher", informational_version=ver)

        candidates: dict[str, Path] = {}
        repo_rel_by_candidate: dict[str, str] = {}

        # Server files (never appsettings*.json or version.json)
        if server_dir and server_dir.is_dir():
            for p in sorted(server_dir.rglob("*")):
                if not p.is_file():
                    continue
                rel = f"server/{p.relative_to(server_dir).as_posix()}"
                if not is_blacklisted(rel):
                    candidates[rel] = p

        # Config, Localization & repo data sources
        for sub in ("table", "banners", "master_override"):
            d = REPO_ROOT / "config" / sub
            if d.is_dir():
                for p in sorted(d.rglob("*")):
                    if p.is_file():
                        candidates[f"config/{sub}/{p.relative_to(d).as_posix()}"] = p
        if (REPO_ROOT / "config" / "README.md").is_file():
            candidates["config/README.md"] = REPO_ROOT / "config" / "README.md"

        # Map config/gm/gm_icons.zip -> server/gm/gm_icons.zip so Launcher v1.0.0..v1.0.3 accepts it under server/.
        gm_icons_zip = REPO_ROOT / "config" / "gm" / "gm_icons.zip"
        if gm_icons_zip.is_file():
            candidates["server/gm/gm_icons.zip"] = gm_icons_zip
            repo_rel_by_candidate["server/gm/gm_icons.zip"] = "config/gm/gm_icons.zip"

        for rel in ("localization/Localization.csv", "localization/README.md", "localization/compiled/loc_table.bin"):
            p = REPO_ROOT / rel
            if p.is_file():
                candidates[rel] = p

        for prefix, src_dir in (
            ("CustomBundles", REPO_ROOT / "CustomBundles"),
            ("localization/compiled/bundles/en", REPO_ROOT / "localization" / "compiled" / "bundles" / "en"),
            ("localization/compiled/banners/en", REPO_ROOT / "localization" / "compiled" / "banners" / "en"),
            ("data/master", Path(paths["MasterDataDir"])),
            ("data/SpawnList", Path(paths["SpawnListDir"])),
        ):
            if src_dir.is_dir():
                for p in sorted(src_dir.iterdir()):
                    if p.is_file():
                        candidates[f"{prefix}/{p.name}"] = p

        # Release README if generated
        rel_readme = REPO_ROOT / "dist" / "AOOfflineServer_Release" / "README_HUONG_DAN.txt"
        if rel_readme.is_file():
            candidates["README_HUONG_DAN.txt"] = rel_readme

        # Extra test/manual file overrides
        explicit_extra_rels: set[str] = set()
        for spec in args.extra_file:
            if "=" not in spec:
                raise ValueError(f"Invalid --extra-file spec (expected rel=local): {spec}")
            rel_k, local_v = spec.split("=", 1)
            rel_norm = rel_k.replace("\\", "/").lstrip("/")
            if is_blacklisted(rel_norm):
                raise ValueError(f"Refusing blacklisted --extra-file: {rel_norm}")
            local_p = Path(local_v)
            if not local_p.is_file():
                raise FileNotFoundError(f"--extra-file source not found: {local_p}")
            candidates[rel_norm] = local_p
            explicit_extra_rels.add(rel_norm)

        # Optional Launcher executable (2A: only include if SHA-256 differs from baseline unless forced)
        includes_launcher = False
        if not skip_launcher_effective and launcher_exe and launcher_exe.is_file():
            new_l_hash = sha256_file(launcher_exe)
            base_l_hash = str(base_files.get("AOOfflineServer.Launcher.exe", {}).get("sha256", ""))
            if args.include_launcher or new_l_hash != base_l_hash:
                candidates["AOOfflineServer.Launcher.exe"] = launcher_exe
                includes_launcher = True
            else:
                print("[DIFF] AOOfflineServer.Launcher.exe unchanged — excluded (2A).")

        # Guard against accidentally packaging dirty tracked working-tree files (uses reverse map for remapped outputs like server/gm/gm_icons.zip)
        dirty_candidates = sorted(
            (cand_rel, repo_rel_by_candidate.get(cand_rel, cand_rel))
            for cand_rel in candidates
            if cand_rel not in explicit_extra_rels and repo_rel_by_candidate.get(cand_rel, cand_rel) in dirty_all
        )
        if dirty_candidates:
            display = [c if c == r else f"{c} (from {r})" for c, r in dirty_candidates]
            if args.from_git_head:
                head_stage_root = tmp_dir / "_git_head"
                for cand_rel, repo_rel in dirty_candidates:
                    clean_path = head_stage_root / repo_rel
                    export_git_head_file(REPO_ROOT, repo_rel, clean_path)
                    candidates[cand_rel] = clean_path
                print(f"[GIT-HEAD] Replaced dirty working-tree file(s) with clean HEAD: {', '.join(display)}")
            elif args.allow_dirty:
                print(f"[WARN] Packaging dirty working-tree file(s) (--allow-dirty): {', '.join(display)}")
            else:
                print("[DIRTY TREE BLOCKED] Refusing to package dirty tracked file(s):")
                for label in display:
                    print(f"  - {label}")
                print("Pass --from-git-head to use clean HEAD blobs, or --allow-dirty to package working tree.", file=sys.stderr)
                raise SystemExit(2)

        # Compute cumulative delta against baseline
        changed: list[tuple[str, Path, str, int]] = []
        custom_changed = False
        loc_en_changed = False

        for rel, src in sorted(candidates.items()):
            if is_blacklisted(rel):
                continue
            h = sha256_file(src)
            sz = src.stat().st_size
            prev = base_files.get(rel)
            if prev is None or str(prev.get("sha256", "")).lower() != h or int(prev.get("size", -1)) != sz:
                changed.append((rel, src, h, sz))
                if rel.startswith("CustomBundles/"):
                    custom_changed = True
                if rel.startswith("localization/compiled/bundles/en/"):
                    loc_en_changed = True

        # Always couple manifest if any bundle in that tree changed so AoAssetStore updates versionTag
        present_rels = {c[0] for c in changed}
        for flag, rel_man in (
            (custom_changed, "CustomBundles/custom_manifest.json"),
            (loc_en_changed, "localization/compiled/bundles/en/loc_manifest.json"),
        ):
            if flag and rel_man not in present_rels and rel_man in candidates:
                src = candidates[rel_man]
                changed.append((rel_man, src, sha256_file(src), src.stat().st_size))
                present_rels.add(rel_man)

        # Compute deleted files (only when we scanned the corresponding dir)
        scanned_prefixes: list[str] = []
        if server_dir and server_dir.is_dir():
            scanned_prefixes.append("server/")
        scanned_prefixes.extend(["config/table/", "config/banners/", "config/master_override/"])

        delete_files: list[str] = []
        for rel in sorted(base_files.keys()):
            if is_blacklisted(rel):
                continue
            if rel in candidates:
                continue
            if any(rel.startswith(pref) for pref in scanned_prefixes):
                delete_files.append(rel)
        for extra_del in args.extra_delete:
            norm_del = extra_del.replace("\\", "/").lstrip("/")
            if is_blacklisted(norm_del):
                raise ValueError(f"Refusing blacklisted --extra-delete: {norm_del}")
            if norm_del not in delete_files:
                delete_files.append(norm_del)

        if not changed and not delete_files:
            print("[WARN] Zero changes detected vs baseline snapshot — creating metadata-only patch archive.")

        patch_name = f"AO_Patch_v{ver}.zip"
        out_dir.mkdir(parents=True, exist_ok=True)
        patch_zip = out_dir / patch_name
        if patch_zip.exists():
            patch_zip.unlink()

        manifest = {
            "format": "AOOfflineServer.Patch",
            "schemaVersion": 1,
            "version": ver,
            "baseVersion": base_version,
            "minBaseVersion": min_base,
            "createdUtc": datetime.now(timezone.utc).isoformat(),
            "includesLauncher": includes_launcher,
            "minApkVersion": args.min_apk_version,
            "apkNotice": args.apk_notice,
            "changelog": changelog,
            "files": [{"path": r, "sha256": h, "size": sz} for r, _, h, sz in sorted(changed, key=lambda x: x[0])],
            "deleteFiles": delete_files,
            "bundleCountDelta": 0,
        }

        with zipfile.ZipFile(patch_zip, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
            zf.writestr("patch_manifest.json", json.dumps(manifest, indent=2, ensure_ascii=False))
            for rel, src, _, _ in sorted(changed, key=lambda x: x[0]):
                zf.write(src, rel)

        zip_sha256 = sha256_file(patch_zip)
        zip_size = patch_zip.stat().st_size
        tag = f"v{ver}"
        patch_url = f"https://github.com/{args.repo}/releases/download/{tag}/{patch_name}"
        feed = {
            "format": "AOOfflineServer.UpdateFeed",
            "schemaVersion": 1,
            "version": ver,
            "minBaseVersion": min_base,
            "releasedUtc": manifest["createdUtc"],
            "patchFileName": patch_name,
            "patchUrl": patch_url,
            "sha256": zip_sha256,
            "sizeBytes": zip_size,
            "includesLauncher": includes_launcher,
            "minApkVersion": args.min_apk_version,
            "apkNotice": args.apk_notice,
            "changelog": changelog,
        }
        feed_path = write_feed_json(out_dir, feed)

        print(f"\n=== PATCH PACKAGE COMPLETE (v{ver}) ===")
        print(f"  ZIP  : {patch_zip} ({zip_size / (1024 * 1024):.2f} MB, {len(changed)} files, {len(delete_files)} deletes, launcher={includes_launcher})")
        print(f"  SHA  : {zip_sha256}")
        print(f"  FEED : {feed_path}")
        if zip_size > 10 * 1024 * 1024:
            print("  NOTE : Patch exceeds Discord's 10 MB free upload limit — use GitHub Releases or pass --skip-launcher if only server/CSV changed.")
        else:
            print("  NOTE : Fits directly inside Discord's 10 MB free upload limit!")

        if args.publish:
            publish_to_github(args.repo, ver, [patch_zip, feed_path], changelog, args.apk_notice)


if __name__ == "__main__":
    main()
