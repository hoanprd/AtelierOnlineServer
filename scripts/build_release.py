#!/usr/bin/env python3
"""
One-command release packager for AOOfflineServer (Split 2-package P1 layout):
  1) dist/AOOfflineServer_Release/         (Single-file Launcher + Self-contained Win-x64 Server + ADB + Config + Patched APK + README)
  2) dist/AOOfflineServer_Win64_v1.0.zip   (Core downloadable archive, ~180-220 MB)
  3) dist/AO_BundlePack.zip (+ optional --split-mb 1900 -> .zip.001/.002)
     Deduplicated read-only bundle archive (CustomBundles + unique JP Caches + whitelisted EN OBB + master + SpawnList)

Zero hardcoded machine paths — reads source folders from appsettings.Local.json or CLI/env overrides.
Never modifies any source archive or active developer database.
"""

from __future__ import annotations

import argparse
import gzip
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import zipfile
from datetime import datetime, timezone
from pathlib import Path

from build_patched_apk import build_patched_apk, resolve_og_apk_path
from setup_release_tools import PLATFORM_TOOLS_DIR, ensure_all_tools

REPO_ROOT = Path(__file__).resolve().parent.parent
LOCAL_CFG_PATH = REPO_ROOT / "src" / "AOOfflineServer" / "appsettings.Local.json"
DEFAULT_DIST = REPO_ROOT / "dist"

# Exact mirror of AoAssetStore.IsEnObbAllowedRelativePath (v2)
EN_OBB_EXCEPTIONS = ("ADV/ADV_Item_Texture/",)
EN_OBB_BLACKLIST = (
    "Master/",
    "ADV/",
    "Banner/",
    "Game/UI/MapArea/UI_Field_Title/",
    "Game/TownMap/townmap_map_",
)
EN_OBB_WHITELIST = (
    "Dungeon/",
    "Scene/MapArea/",
    "Game/Field/BattleArea/",
    "Game/Gimmick/",
    "Game/Animal/",
    "Effect/Particle/",
    "Game/TownMap/Data/",
    "Icon/Enemy/",
    "Sound/Vo/ADV/",
)


def is_en_obb_allowed(raw_rel: str) -> bool:
    norm = raw_rel.replace("\\", "/").lstrip("/")
    if norm.lower().startswith("android/"):
        norm = norm[len("android/"):]
    elif norm.lower().startswith("common/"):
        norm = norm[len("common/"):]
    if ".." in norm:
        return False
    for ex in EN_OBB_EXCEPTIONS:
        if norm.lower().startswith(ex.lower()):
            return True
    for bad in EN_OBB_BLACKLIST:
        if norm.lower().startswith(bad.lower()):
            return False
    for good in EN_OBB_WHITELIST:
        if norm.lower().startswith(good.lower()):
            return True
    return False


def resolve_en_obb_root(raw: str) -> Path | None:
    if not raw:
        return None
    p = Path(raw)
    if not p.exists():
        return None
    if (p / "Dungeon").exists() or (p / "Scene").exists():
        return p
    nested = p / "sdcard" / "Android" / "obb" / "com.boltrend.atelieren" / "main.6.com.boltrend.atelieren" / "assets"
    return nested if nested.exists() else None


def load_local_paths() -> dict[str, str]:
    paths: dict[str, str] = {}
    if LOCAL_CFG_PATH.exists():
        data = json.loads(LOCAL_CFG_PATH.read_text(encoding="utf-8-sig"))
        ao = data.get("AOServer", {})
        for k in ("AssetCacheDir", "EnObbAssetsPath", "MasterDataDir", "SpawnListDir", "OgApkPath"):
            if ao.get(k):
                paths[k] = str(ao[k])
    paths.setdefault("AssetCacheDir", os.environ.get("AO_ASSET_CACHE_DIR", str(REPO_ROOT / "data" / "Caches")))
    paths.setdefault("EnObbAssetsPath", os.environ.get("AO_EN_OBB_ASSETS_PATH", ""))
    paths.setdefault("MasterDataDir", os.environ.get("AO_MASTER_DATA_DIR", str(REPO_ROOT / "data" / "master")))
    paths.setdefault("SpawnListDir", os.environ.get("AO_SPAWN_LIST_DIR", str(REPO_ROOT / "data" / "SpawnList")))
    return paths


DEFAULT_UPDATE_FEED_URL = (
    "https://github.com/hoanprd/AOOfflineServer-Updates/releases/latest/download/latest.json"
)
BASELINES_DIR = REPO_ROOT / "release_baselines"


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().lower()


def write_version_json(release_dir: Path, version: str, apk_version: str, update_feed_url: str) -> None:
    ver_obj = {
        "product": "AOOfflineServer",
        "version": version,
        "baseVersion": version,
        "apkVersion": apk_version,
        "gameClientVersion": "3.15.3",
        "builtUtc": datetime.now(timezone.utc).isoformat(),
        "updateFeedUrl": update_feed_url,
    }
    ver_path = release_dir / "server" / "version.json"
    ver_path.parent.mkdir(parents=True, exist_ok=True)
    ver_path.write_text(json.dumps(ver_obj, indent=2), encoding="utf-8")


def write_base_snapshot(release_dir: Path, version: str, apk_version: str, update_feed_url: str) -> Path:
    """
    Captures SHA-256 + size of every patchable file in the v<version> baseline (both
    published Release binaries/configs and source bundle/master/spawn/loc-en trees) so
    build_patch.py can always compute cumulative deltas even if dist/ is deleted.
    """
    paths = load_local_paths()
    files: dict[str, dict[str, object]] = {}

    def record(rel: str, src: Path) -> None:
        norm = rel.replace("\\", "/").lstrip("/")
        if not src.is_file():
            return
        files[norm] = {
            "sha256": sha256_file(src),
            "size": src.stat().st_size,
        }

    # 1) Release core files (server excluding appsettings*.json & version.json, config/, localization/, Launcher.exe, README)
    launcher_exe = release_dir / "AOOfflineServer.Launcher.exe"
    if launcher_exe.is_file():
        record("AOOfflineServer.Launcher.exe", launcher_exe)
    readme = release_dir / "README_HUONG_DAN.txt"
    if readme.is_file():
        record("README_HUONG_DAN.txt", readme)

    server_dir = release_dir / "server"
    if server_dir.is_dir():
        for p in sorted(server_dir.rglob("*")):
            if not p.is_file():
                continue
            rel = p.relative_to(release_dir).as_posix()
            low = rel.lower()
            if low in ("server/appsettings.json", "server/appsettings.local.json", "server/version.json"):
                continue
            record(rel, p)

    for sub in ("config/table", "config/banners", "config/master_override"):
        d = release_dir / sub
        if d.is_dir():
            for p in sorted(d.rglob("*")):
                if p.is_file():
                    record(p.relative_to(release_dir).as_posix(), p)
    if (release_dir / "config" / "README.md").is_file():
        record("config/README.md", release_dir / "config" / "README.md")

    for rel in ("localization/Localization.csv", "localization/README.md", "localization/compiled/loc_table.bin"):
        p = release_dir / rel
        if p.is_file():
            record(rel, p)

    # 2) Patchable bundle/master/spawnlist/loc-en sources
    repo_sources = [
        ("CustomBundles", REPO_ROOT / "CustomBundles"),
        ("localization/compiled/bundles/en", REPO_ROOT / "localization" / "compiled" / "bundles" / "en"),
        ("localization/compiled/banners/en", REPO_ROOT / "localization" / "compiled" / "banners" / "en"),
        ("data/master", Path(paths["MasterDataDir"])),
        ("data/SpawnList", Path(paths["SpawnListDir"])),
    ]
    for prefix, src_dir in repo_sources:
        if not src_dir.is_dir():
            continue
        for p in sorted(src_dir.iterdir()):
            if p.is_file():
                record(f"{prefix}/{p.name}", p)

    snapshot = {
        "format": "AOOfflineServer.BaseSnapshot",
        "schemaVersion": 1,
        "version": version,
        "apkVersion": apk_version,
        "updateFeedUrl": update_feed_url,
        "generatedUtc": datetime.now(timezone.utc).isoformat(),
        "fileCount": len(files),
        "files": dict(sorted(files.items())),
    }
    BASELINES_DIR.mkdir(parents=True, exist_ok=True)
    out_path = BASELINES_DIR / f"base_snapshot_v{version}.json.gz"
    raw = json.dumps(snapshot, separators=(",", ":")).encode("utf-8")
    with gzip.open(out_path, "wb", compresslevel=6) as gz:
        gz.write(raw)
    print(f"[BASELINE] Saved {out_path} ({len(files):,} files, {out_path.stat().st_size / 1024:.1f} KB)")
    return out_path


def write_readme(release_dir: Path) -> None:
    readme = """====================================================================
  ATELIER ONLINE JP v3.15.3 — OFFLINE SERVER & CLIENT
====================================================================

CHAY DUOC TREN: Windows 10/11 (x64) — KHONG can .NET, Python, Frida, hay Root!
GIA LAP HO TRO: MuMu Player 12/6, LDPlayer 4/5/9, BlueStacks 5/X,
                NoxPlayer, MEmu Play, Android Studio AVD, WSA, Dien thoai Android 6-15.

--------------------------------------------------------------------
HUONG DAN 3 BUOC CHOI NGAY
--------------------------------------------------------------------
BUOC 1: Mo "AOOfflineServer.Launcher.exe"
  - Lan dau mo Launcher se bat buoc ban:
      * Tao tai khoan moi (co the tao nhieu tai khoan va doi qua lai o Account Popover)
      * HOAC Import file Save (*.ao-save.json / *.db) tu may khac!
  - Bam nut [✦ BUNDLES ✦] (hoac vao ☰ -> Game & Data -> "Import Bundle Pack (.zip)")
    va chon file "AO_BundlePack.zip.001" (Launcher tu ghep file .002 neu chia manh).
    Cho thanh tien trinh chay den 100% (~21,000 files).

BUOC 2: Mo Gia lap Android & bat ADB Debugging
  - MuMu Player 12 : Cai dat (Banh rang) -> Khac -> ADB Debugging: Bat (Khong can Root!)
  - LDPlayer 4/5/9 : Cai dat -> Khac -> ADB Debugging: Mo ket noi cuc bo
  - BlueStacks 5/X : Cai dat -> Nang cao -> Bat Android Debug Bridge (ADB)
  - NoxPlayer      : Cai dat -> He thong -> Che do nha phat trien -> USB Debugging
  - MEmu Play      : Cai dat -> Tuy chon nha phat trien -> USB Debugging
  - Vao ☰ -> Settings -> bam "Scan" -> chon thiet bi -> bam "Install APK" (Game & Data).
    (Neu chua cai game, nut [✦ PLAY ✦] cung se tu hoi cai APK tuong ung.)

BUOC 3: Bam nut [✦ PLAY ✦]
  - Mac dinh server chi lang nghe o 127.0.0.1:18180 qua ADB Reverse
    -> KHONG hien hop thoai Windows Firewall tren gia lap PC!
  - Lan dau vao game se tu tai ~380 MB du lieu khoi dau tu SERVER LOCAL (rat nhanh!).

--------------------------------------------------------------------
CHOI TREN DIEN THOAI ANDROID THAT QUA WI-FI (LAN)
--------------------------------------------------------------------
1. Cai APK tu "client\\AO_EN_v3.15.3_Offline.apk" (hoac ban JP) len dien thoai.
2. Vao ☰ -> Settings -> bam "LAN / Phone":
   - Bat tuy chon "Bind server on 0.0.0.0 (Allow LAN / Phone)" (luc nay Windows
     Firewall se hoi cap quyen TCP Port 18180 -> bam Allow tren mang Private).
   - Bam "Push URL to Device" (hoac tu dat file "ao_server_url.txt" vao
     "/sdcard/Android/data/jp.nhnpa.SJAO/files/ao_server_url.txt").
3. Bam "Reset ADB Reverse" de quay ve 127.0.0.1 khi choi lai tren gia lap PC.

--------------------------------------------------------------------
SAO LUU & CHUYEN SAVE SANG MAY KHAC
--------------------------------------------------------------------
- Bam khung ten tai khoan (goc trai duoi, duoi be Puni) de mo Account Popover:
  * "Export JSON" -> luu file *.ao-save.json (kem ma kiem tra SHA-256)
  * Mang sang may khac -> bam "Import Save" -> choi tiep dung tien do!
  * "+ New" / chon tai khoan trong danh sach de chuyen qua lai.

--------------------------------------------------------------------
TUY CHINH NGON NGU IN-GAME (EN / JP) & SU KIEN
--------------------------------------------------------------------
- Giao dien Launcher mac dinh English; doi ngon ngu trong game tai:
    ☰ -> Settings -> In-Game Language: English / 日本語 (Japanese)
- Khi doi ngon ngu, Launcher tu dong tat Game, dung Server, cai de APK cung
  keystore (giu nguyen toan bo save/cache) va khoi dong lai!
  (Neu ban doi ngon ngu luc chua bat gia lap, lan bam [✦ PLAY ✦] tiep theo
  hoac "Install / Reinstall APK" se tu dong dong bo APK khop ngon ngu.)
- File ngon ngu tai "localization\\Localization.csv" (4 cot: IDText,JP,EN,VI).
- Cau hinh gameplay tai "config\\table\\*.csv" (mac dinh chi bat EV=14).
- Bam "Reload CSV" (☰ -> Settings) de ap dung ma khong can khoi dong lai server.

--------------------------------------------------------------------
CAP NHAT GAME (HYBRID: GITHUB RELEASES + PATCH .ZIP QUA DISCORD)
--------------------------------------------------------------------
- Online (1-click): Bam "Updates" (goc tren phai) -> "Check Update" de tai goi va
  moi nhat tu GitHub Releases (tu kiem tra SHA-256).
- Offline / Discord: Tai AO_Patch_vX.Y.Z.zip tu Discord -> Bam "Updates"
  (goc tren phai) -> "Apply Offline Patch (.zip from Discord)".
- Luon tu dong backup file save (data\\ao_offline.db) vao data\\backups\\ truoc
  khi cap nhat va GIU NGUYEN cau hinh cong/ngon ngu ca nhan.
- Client APK (neu co ban moi): Tai rieng tu Discord, chep vao "client\\"
  va bam "Install APK".
"""
    (release_dir / "README_HUONG_DAN.txt").write_text(readme, encoding="utf-8-sig")


def run_publish(release_dir: Path, version: str, apk_version: str, update_feed_url: str) -> None:
    if release_dir.exists():
        shutil.rmtree(release_dir)
    release_dir.mkdir(parents=True, exist_ok=True)
    server_dir = release_dir / "server"

    print("[BUILD] Publishing AOOfflineServer (win-x64 self-contained)...", flush=True)
    subprocess.check_call([
        "dotnet", "publish",
        str(REPO_ROOT / "src" / "AOOfflineServer" / "AOOfflineServer.csproj"),
        "-c", "Release",
        "-r", "win-x64",
        "--self-contained", "true",
        "-p:PublishReleasePackage=true",
        "-p:DebugType=None",
        "-p:DebugSymbols=false",
        "-o", str(server_dir),
    ])

    # R1: Strip debug/IIS/dev-example clutter while keeping split DLLs for tiny auto-update patches
    for junk in ("createdump.exe", "web.config", "appsettings.Local.example.json"):
        jp = server_dir / junk
        if jp.exists():
            jp.unlink()
    for pdb in server_dir.rglob("*.pdb"):
        pdb.unlink()

    print("[BUILD] Publishing AOOfflineServer.Launcher (win-x64 single-file self-contained)...", flush=True)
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
        "-o", str(release_dir),
    ])

    # Copy config/ (table, banners, master_override, README.md) — NEVER compiled/ or backups/
    cfg_dst = release_dir / "config"
    cfg_src = REPO_ROOT / "config"
    for sub in ("table", "banners", "master_override"):
        s = cfg_src / sub
        if s.exists():
            shutil.copytree(s, cfg_dst / sub)
    if (cfg_src / "README.md").exists():
        shutil.copy2(cfg_src / "README.md", cfg_dst / "README.md")

    # Map config/gm/gm_icons.zip -> server/gm/gm_icons.zip (backward-compatible with Launcher v1.0.0..v1.0.3 whitelist)
    gm_icons_src = cfg_src / "gm" / "gm_icons.zip"
    if gm_icons_src.is_file():
        gm_icons_dst = release_dir / "server" / "gm" / "gm_icons.zip"
        gm_icons_dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(gm_icons_src, gm_icons_dst)

    # H2: Separate editable localization/ folder (Localization.csv + README.md + compiled/loc_table.bin)
    # P1-A: EN AssetBundles (localization/compiled/bundles/en & banners/en) go inside AO_BundlePack.zip!
    loc_src = REPO_ROOT / "localization"
    loc_dst = release_dir / "localization"
    loc_dst.mkdir(parents=True, exist_ok=True)
    for fn in ("Localization.csv", "README.md"):
        s = loc_src / fn
        if s.exists():
            shutil.copy2(s, loc_dst / fn)
    loc_bin_src = loc_src / "compiled" / "loc_table.bin"
    if loc_bin_src.exists():
        (loc_dst / "compiled").mkdir(parents=True, exist_ok=True)
        shutil.copy2(loc_bin_src, loc_dst / "compiled" / "loc_table.bin")

    # Copy bundled Google ADB tools
    adb_dst = release_dir / "tools" / "adb"
    adb_dst.mkdir(parents=True, exist_ok=True)
    for fn in ("adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll"):
        src = PLATFORM_TOOLS_DIR / fn
        if not src.exists():
            raise FileNotFoundError(f"Missing platform-tools file: {src}")
        shutil.copy2(src, adb_dst / fn)

    # Create empty target folders so players see the exact structure
    for empty_rel in ("data/Caches", "data/EnObb", "data/master", "data/SpawnList", "CustomBundles"):
        (release_dir / empty_rel).mkdir(parents=True, exist_ok=True)

    write_version_json(release_dir, version, apk_version, update_feed_url)
    write_readme(release_dir)


def audit_release_cleanliness(release_dir: Path) -> None:
    print("[AUDIT] Checking release directory cleanliness...", flush=True)
    bad_files = []
    root_files = sorted(p.name for p in release_dir.iterdir() if p.is_file())
    expected_root_files = ["AOOfflineServer.Launcher.exe", "README_HUONG_DAN.txt"]
    if root_files != expected_root_files:
        bad_files.append(f"Unexpected root files: {root_files} (expected {expected_root_files})")
    server_exe = release_dir / "server" / "AOOfflineServer.exe"
    if not server_exe.exists():
        bad_files.append(f"Missing server executable: {server_exe}")
    for p in release_dir.rglob("*"):
        rel = p.relative_to(release_dir).as_posix()
        rel_low = rel.lower()
        if "private" in rel_low and not rel_low.startswith("server/system.private."):
            bad_files.append(f"Sensitive 'private' path in release: {rel}")
        if not p.is_file():
            continue
        if rel.endswith("appsettings.Local.json") or rel.endswith("appsettings.Local.example.json") or rel.endswith(".db") or rel.endswith(".db-wal") or rel.endswith(".db-shm") or rel.endswith(".pdb"):
            bad_files.append(f"Forbidden file: {rel}")
        if rel in ("server/createdump.exe", "server/web.config"):
            bad_files.append(f"Forbidden debug/IIS clutter: {rel}")
        if rel_low.endswith(".idsig"):
            bad_files.append(f"Forbidden signature sidecar: {rel}")
        if "config/compiled/" in rel:
            bad_files.append(f"Forbidden compiled config: {rel}")
        if "config/backups/" in rel:
            bad_files.append(f"Forbidden GM CSV backup: {rel}")
        if p.suffix.lower() in (".json", ".csv") and p.stat().st_size < 2_000_000:
            txt = p.read_text(encoding="utf-8", errors="ignore")
            if re.search(r"[A-Za-z]:\\\\?(?:PostGitHub|ProjectAO|Users\\\\|GiaiTri)", txt, re.IGNORECASE):
                bad_files.append(f"Hardcoded dev path found in: {rel}")
    if bad_files:
        raise RuntimeError("Release cleanliness audit FAILED:\n  " + "\n  ".join(bad_files))
    apk_jp = release_dir / "client" / "AO_JP_v3.15.3_Offline.apk"
    apk_en = release_dir / "client" / "AO_EN_v3.15.3_Offline.apk"
    for apk_p in (apk_jp, apk_en):
        if not apk_p.exists() or apk_p.stat().st_size < 90_000_000:
            raise RuntimeError(f"Release APK missing or too small: {apk_p}")
    loc_csv = release_dir / "localization" / "Localization.csv"
    loc_bin = release_dir / "localization" / "compiled" / "loc_table.bin"
    if not loc_csv.exists() or not loc_bin.exists():
        raise RuntimeError(f"Missing localization files in release: csv={loc_csv.exists()}, bin={loc_bin.exists()}")
    ver_json = release_dir / "server" / "version.json"
    if not ver_json.exists():
        raise RuntimeError(f"Missing server/version.json in release: {ver_json}")
    json.loads(ver_json.read_text(encoding="utf-8"))
    print(f"[AUDIT] Cleanliness PASS (root={root_files}, 0 'private' paths, 0 appsettings.Local.json, 0 *.db, 0 compiled/, 0 dev paths, version.json=OK, APK_JP={apk_jp.stat().st_size:,} B, APK_EN={apk_en.stat().st_size:,} B, loc_bin={loc_bin.stat().st_size:,} B)")


def zip_core_release(release_dir: Path, out_zip: Path) -> None:
    print(f"[ZIP] Packing core release -> {out_zip} ...", flush=True)
    if out_zip.exists():
        out_zip.unlink()
    count = 0
    with zipfile.ZipFile(out_zip, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
        for p in sorted(release_dir.rglob("*")):
            if not p.is_file():
                continue
            rel = p.relative_to(release_dir).as_posix()
            zf.write(p, f"AOOfflineServer_Release/{rel}")
            count += 1
    size_mb = out_zip.stat().st_size / (1024 * 1024)
    print(f"[ZIP OK] {out_zip} ({count} files, {size_mb:.2f} MB)")


def pack_bundle_archive(dist_dir: Path, split_mb: int) -> None:
    paths = load_local_paths()
    custom_dir = REPO_ROOT / "CustomBundles"
    cache_dir = Path(paths["AssetCacheDir"])
    en_obb_root = resolve_en_obb_root(paths["EnObbAssetsPath"])
    master_dir = Path(paths["MasterDataDir"])
    spawn_dir = Path(paths["SpawnListDir"])
    en_idx_path = REPO_ROOT / "config" / "compiled" / "en_obb_index.json"

    for label, d in (("CustomBundles", custom_dir), ("AssetCacheDir", cache_dir), ("MasterDataDir", master_dir), ("SpawnListDir", spawn_dir)):
        if not d.exists():
            raise FileNotFoundError(f"Missing required source dir for {label}: {d}")

    # Collect entries: (source_path, archive_rel_path)
    entries: list[tuple[Path, str]] = []
    custom_names: set[str] = set()
    custom_count = 0
    for p in sorted(custom_dir.iterdir()):
        if p.is_file():
            custom_names.add(p.name.lower())
            entries.append((p, f"CustomBundles/{p.name}"))
            custom_count += 1

    cache_count = 0
    for p in sorted(cache_dir.iterdir()):
        if not p.is_file():
            continue
        # Skip JP cache files shadowed by CustomBundles (saves space & guarantees custom priority)
        if p.name.lower() in custom_names:
            continue
        entries.append((p, f"data/Caches/{p.name}"))
        cache_count += 1

    en_count = 0
    if en_obb_root and en_idx_path.exists():
        idx_data = json.loads(en_idx_path.read_text(encoding="utf-8-sig"))
        for rel_key in sorted(idx_data.get("Entries", {}).keys()):
            if not is_en_obb_allowed(rel_key):
                raise RuntimeError(f"EN OBB blacklist leak detected in index: {rel_key}")
            norm_rel = rel_key.replace("\\", "/").lstrip("/")
            cand1 = en_obb_root / (norm_rel if norm_rel.lower().endswith(".dat") else norm_rel + ".dat")
            cand2 = en_obb_root / norm_rel
            src = cand1 if cand1.exists() else (cand2 if cand2.exists() else None)
            if src is None:
                continue
            rel_inside = src.relative_to(en_obb_root).as_posix()
            if not is_en_obb_allowed(rel_inside):
                raise RuntimeError(f"EN OBB blacklist leak detected on disk: {rel_inside}")
            entries.append((src, f"data/EnObb/{rel_inside}"))
            en_count += 1
    else:
        print("[WARN] EN OBB root or en_obb_index.json missing — skipping EN OBB pack entries.")

    master_count = 0
    for p in sorted(master_dir.iterdir()):
        if p.is_file():
            entries.append((p, f"data/master/{p.name}"))
            master_count += 1

    spawn_count = 0
    for p in sorted(spawn_dir.iterdir()):
        if p.is_file():
            entries.append((p, f"data/SpawnList/{p.name}"))
            spawn_count += 1

    # P1-A: Include compiled EN AssetBundles & EN HTTP event banners inside AO_BundlePack.zip
    loc_en_count = 0
    loc_en_bundles = REPO_ROOT / "localization" / "compiled" / "bundles" / "en"
    if loc_en_bundles.exists():
        for p in sorted(loc_en_bundles.iterdir()):
            if p.is_file():
                entries.append((p, f"localization/compiled/bundles/en/{p.name}"))
                loc_en_count += 1
    loc_en_banners = REPO_ROOT / "localization" / "compiled" / "banners" / "en"
    if loc_en_banners.exists():
        for p in sorted(loc_en_banners.iterdir()):
            if p.is_file():
                entries.append((p, f"localization/compiled/banners/en/{p.name}"))
                loc_en_count += 1

    total_bytes = sum(src.stat().st_size for src, _ in entries)
    manifest = {
        "generatedUtc": datetime.now(timezone.utc).isoformat(),
        "totalFiles": len(entries),
        "totalBytes": total_bytes,
        "cacheFiles": cache_count,
        "customFiles": custom_count,
        "enObbFiles": en_count,
        "masterFiles": master_count,
        "spawnListFiles": spawn_count,
        "locEnFiles": loc_en_count,
    }
    print(
        f"[BUNDLE] Packing {len(entries):,} files ({total_bytes / (1024 * 1024):.2f} MB) "
        f"[custom={custom_count}, cache={cache_count}, enObb={en_count}, master={master_count}, spawn={spawn_count}, locEn={loc_en_count}]...",
        flush=True,
    )

    bundle_zip = dist_dir / "AO_BundlePack.zip"
    # Remove any old parts
    for old in dist_dir.glob("AO_BundlePack.zip*"):
        old.unlink()

    # ZIP_STORED keeps packing & extraction blazing fast because UnityFS/OGG/PNG are already compressed (~90%).
    with zipfile.ZipFile(bundle_zip, "w", compression=zipfile.ZIP_STORED, allowZip64=True) as zf:
        zf.writestr("bundle_pack_manifest.json", json.dumps(manifest, indent=2))
        for i, (src, arc_name) in enumerate(entries, start=1):
            zf.write(src, arc_name)
            if i % 4000 == 0 or i == len(entries):
                print(f"  ... packed {i:,}/{len(entries):,} files", flush=True)

    full_size = bundle_zip.stat().st_size
    print(f"[BUNDLE OK] {bundle_zip} ({full_size / (1024 * 1024):.2f} MB)")

    if split_mb > 0 and full_size > split_mb * 1024 * 1024:
        chunk_bytes = split_mb * 1024 * 1024
        print(f"[SPLIT] Splitting {bundle_zip.name} into {split_mb} MB parts...", flush=True)
        part_idx = 1
        with bundle_zip.open("rb") as src_f:
            while True:
                buf = src_f.read(chunk_bytes)
                if not buf:
                    break
                part_path = dist_dir / f"AO_BundlePack.zip.{part_idx:03d}"
                part_path.write_bytes(buf)
                print(f"  -> {part_path.name} ({len(buf) / (1024 * 1024):.2f} MB)", flush=True)
                part_idx += 1
        bundle_zip.unlink()
        print(f"[SPLIT OK] Created {part_idx - 1} split parts (removed monolithic zip to save disk).")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--setup-tools", action="store_true", help="Download Android packaging tools first")
    ap.add_argument("--apk", default=None, help="Path to OG JP v3.15.3 APK")
    ap.add_argument("--out-dir", type=Path, default=DEFAULT_DIST)
    ap.add_argument("--skip-bundles", action="store_true")
    ap.add_argument("--skip-apk", action="store_true")
    ap.add_argument("--split-mb", type=int, default=1900, help="Split AO_BundlePack.zip if larger than N MB (0=no split)")
    ap.add_argument("--version", default="1.0.0", help="Server release version written to server/version.json")
    ap.add_argument("--apk-version", default="1.0.0", help="Client APK version bundled in this release")
    ap.add_argument("--update-feed-url", default=DEFAULT_UPDATE_FEED_URL, help="Default online latest.json feed URL")
    ap.add_argument("--no-baseline", action="store_true", help="Skip generating release_baselines/base_snapshot_v<ver>.json.gz")
    args = ap.parse_args()

    if args.setup_tools:
        ensure_all_tools(force=False)

    dist_dir = args.out_dir.resolve()
    dist_dir.mkdir(parents=True, exist_ok=True)
    release_dir = dist_dir / "AOOfflineServer_Release"
    existing_jp = release_dir / "client" / "AO_JP_v3.15.3_Offline.apk"
    existing_en = release_dir / "client" / "AO_EN_v3.15.3_Offline.apk"
    preserved_jp = dist_dir / ".tmp_preserved_jp.apk"
    preserved_en = dist_dir / ".tmp_preserved_en.apk"
    for p in (preserved_jp, preserved_en):
        if p.exists():
            p.unlink()

    if args.skip_apk:
        if existing_jp.exists():
            shutil.move(str(existing_jp), str(preserved_jp))
            print(f"[APK] Temporarily preserved existing JP APK ({preserved_jp.stat().st_size:,} B)")
        if existing_en.exists():
            shutil.move(str(existing_en), str(preserved_en))
            print(f"[APK] Temporarily preserved existing EN APK ({preserved_en.stat().st_size:,} B)")

    try:
        run_publish(release_dir, args.version, args.apk_version, args.update_feed_url)

        dst_jp = release_dir / "client" / "AO_JP_v3.15.3_Offline.apk"
        dst_en = release_dir / "client" / "AO_EN_v3.15.3_Offline.apk"
        if not args.skip_apk:
            og_apk = resolve_og_apk_path(args.apk)
            build_patched_apk(og_apk, dst_jp, lang="jp")
            build_patched_apk(og_apk, dst_en, lang="en", loc_csv=REPO_ROOT / "localization" / "Localization.csv")
        else:
            dst_jp.parent.mkdir(parents=True, exist_ok=True)
            if preserved_jp.exists():
                shutil.move(str(preserved_jp), str(dst_jp))
                print(f"[APK] Restored preserved JP APK -> {dst_jp} ({dst_jp.stat().st_size:,} B)")
            if preserved_en.exists():
                shutil.move(str(preserved_en), str(dst_en))
                print(f"[APK] Restored preserved EN APK -> {dst_en} ({dst_en.stat().st_size:,} B)")
    finally:
        for tmp_p, dst_p in ((preserved_jp, release_dir / "client" / "AO_JP_v3.15.3_Offline.apk"), (preserved_en, release_dir / "client" / "AO_EN_v3.15.3_Offline.apk")):
            if tmp_p.exists():
                dst_p.parent.mkdir(parents=True, exist_ok=True)
                shutil.move(str(tmp_p), str(dst_p))

    audit_release_cleanliness(release_dir)
    if not args.no_baseline:
        write_base_snapshot(release_dir, args.version, args.apk_version, args.update_feed_url)
    zip_core_release(release_dir, dist_dir / "AOOfflineServer_Win64_v1.0.zip")

    # Remove old AOOfflineServer_* release artifacts so dist/ stays clean and unambiguous
    old_rel_dir = dist_dir / "AOPrivateServer_Release"
    old_rel_zip = dist_dir / "AOPrivateServer_Win64_v1.0.zip"
    if old_rel_dir.exists():
        shutil.rmtree(old_rel_dir)
        print(f"[CLEANUP] Removed legacy dir: {old_rel_dir}")
    if old_rel_zip.exists():
        old_rel_zip.unlink()
        print(f"[CLEANUP] Removed legacy zip: {old_rel_zip}")

    if not args.skip_bundles:
        pack_bundle_archive(dist_dir, split_mb=args.split_mb)

    print("\n=== RELEASE PACKAGE COMPLETE ===")
    for item in sorted(dist_dir.iterdir()):
        if item.is_file():
            print(f"  FILE: {item.name} ({item.stat().st_size / (1024 * 1024):.2f} MB)")
        else:
            print(f"  DIR : {item.name}/")


if __name__ == "__main__":
    main()
