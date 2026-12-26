#!/usr/bin/env python3
"""
Centralized portable path resolver for all AOOfflineServer Python scripts and research tools.

Resolution priority (zero hardcoded machine-local drive paths):
  1. Explicit CLI value (if passed)
  2. Environment variable (AO_ASSET_CACHE_DIR, AO_EN_OBB_ASSETS_PATH, AO_MASTER_DATA_DIR,
     AO_SPAWN_LIST_DIR, AO_UNPACK_ROOT, AO_REBUILD_ROOT, AO_ASSETRIPPER_ROOT,
     AO_ASSETSTUDIO_ROOT, AO_GHIDRA_DIR, AO_OG_APK_PATH, AO_BANNER_FONT_PATH, ...)
  3. src/AOOfflineServer/appsettings.Local.json (AOServer.* and optional DevPaths.*)
     plus automatic sibling derivation from MasterDataDir / AssetCacheDir
  4. Repo-relative fallback
"""

from __future__ import annotations

import json
import os
from pathlib import Path
from typing import Any

REPO_ROOT = Path(__file__).resolve().parent.parent
LOCAL_APPSETTINGS_PATH = REPO_ROOT / "src" / "AOOfflineServer" / "appsettings.Local.json"
DEFAULT_APPSETTINGS_PATH = REPO_ROOT / "src" / "AOOfflineServer" / "appsettings.json"


def load_local_config() -> tuple[dict[str, Any], dict[str, Any]]:
    ao_cfg: dict[str, Any] = {}
    dev_cfg: dict[str, Any] = {}
    for p in (DEFAULT_APPSETTINGS_PATH, LOCAL_APPSETTINGS_PATH):
        if p.exists():
            try:
                raw = json.loads(p.read_text(encoding="utf-8-sig"))
                if isinstance(raw.get("AOServer"), dict):
                    ao_cfg.update(raw["AOServer"])
                if isinstance(raw.get("DevPaths"), dict):
                    dev_cfg.update(raw["DevPaths"])
            except Exception:
                pass
    return ao_cfg, dev_cfg


def _to_path(raw: str | Path | None) -> Path | None:
    if raw is None:
        return None
    s = str(raw).strip()
    if not s:
        return None
    p = Path(s)
    return p if p.is_absolute() else (REPO_ROOT / p).resolve()


def resolve_path(
    explicit: str | Path | None = None,
    env_key: str | None = None,
    cfg_key: str | None = None,
    dev_key: str | None = None,
    fallback: str | Path | None = None,
) -> Path | None:
    if explicit:
        return _to_path(explicit)
    if env_key:
        val = os.environ.get(env_key)
        if val:
            return _to_path(val)
    ao_cfg, dev_cfg = load_local_config()
    if cfg_key and ao_cfg.get(cfg_key):
        return _to_path(ao_cfg.get(cfg_key))
    if dev_key and dev_cfg.get(dev_key):
        return _to_path(dev_cfg.get(dev_key))
    return _to_path(fallback)


def get_asset_cache_dir(explicit: str | Path | None = None) -> Path:
    return resolve_path(explicit, "AO_ASSET_CACHE_DIR", "AssetCacheDir", None, "data/Caches") or (REPO_ROOT / "data" / "Caches")


def get_en_obb_assets_dir(explicit: str | Path | None = None) -> Path | None:
    p = resolve_path(explicit, "AO_EN_OBB_ASSETS_PATH", "EnObbAssetsPath", None, None)
    if p and not (p / "Dungeon").exists():
        nested = p / "sdcard" / "Android" / "obb" / "com.boltrend.atelieren" / "main.6.com.boltrend.atelieren" / "assets"
        if nested.exists():
            return nested
    return p


def get_master_data_dir(explicit: str | Path | None = None) -> Path:
    return resolve_path(explicit, "AO_MASTER_DATA_DIR", "MasterDataDir", None, "data/master") or (REPO_ROOT / "data" / "master")


def get_spawn_list_dir(explicit: str | Path | None = None) -> Path:
    return resolve_path(explicit, "AO_SPAWN_LIST_DIR", "SpawnListDir", None, "data/SpawnList") or (REPO_ROOT / "data" / "SpawnList")


def get_unpack_root(explicit: str | Path | None = None) -> Path:
    p = resolve_path(explicit, "AO_UNPACK_ROOT", None, "UnpackRoot", None)
    if p:
        return p
    master_dir = get_master_data_dir()
    # Standard layout: <unpack_root>/public/jp/export/master
    if master_dir.name.lower() == "master" and master_dir.parent.name.lower() == "export":
        return master_dir.parents[3]
    return REPO_ROOT.parent / "atelier_online_data_unpack"


def get_jp_data_root() -> Path:
    p = resolve_path(None, "AO_JP_DATA_ROOT", None, "JpDataRoot", None)
    if p:
        return p
    cache_dir = get_asset_cache_dir()
    # Standard layout: <jp_data_root>/jp.nhnpa.SJAO/files/Caches
    if cache_dir.name.lower() == "caches" and cache_dir.parent.name.lower() == "files":
        return cache_dir.parents[2]
    return REPO_ROOT / "data" / "jp_data"


def get_rebuild_root(explicit: str | Path | None = None) -> Path:
    p = resolve_path(explicit, "AO_REBUILD_ROOT", None, "RebuildRoot", None)
    if p:
        return p
    return REPO_ROOT.parent / "AO"


def get_assetripper_root() -> Path:
    p = resolve_path(None, "AO_ASSETRIPPER_ROOT", None, "AssetRipperRoot", None)
    if p:
        return p
    return get_jp_data_root() / "AssetRipperExportFinal"


def get_assetstudio_root() -> Path:
    p = resolve_path(None, "AO_ASSETSTUDIO_ROOT", None, "AssetStudioRoot", None)
    if p:
        return p
    return get_jp_data_root() / "AssetStudioExport"


def get_ghidra_dir() -> Path:
    p = resolve_path(None, "AO_GHIDRA_DIR", None, "GhidraExportDir", None)
    if p:
        return p
    return REPO_ROOT / "tools" / "ghidra_export"


def get_og_apk_path(explicit: str | Path | None = None) -> Path | None:
    return resolve_path(explicit, "AO_OG_APK_PATH", "OgApkPath", "OgApkPath", None)


def windows_font_candidates(*font_names: str) -> list[Path]:
    windir = os.environ.get("WINDIR") or os.environ.get("SystemRoot") or ""
    out: list[Path] = []
    if windir:
        fonts_dir = Path(windir) / "Fonts"
        for name in font_names:
            out.append(fonts_dir / name)
    for linux_path in (
        "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc",
        "/usr/share/fonts/truetype/noto/NotoSansCJK-Bold.ttc",
    ):
        out.append(Path(linux_path))
    return out


def program_files_roots() -> list[Path]:
    roots: list[Path] = []
    for env_k in ("ProgramFiles", "ProgramW6432", "ProgramFiles(x86)"):
        val = os.environ.get(env_k)
        if val:
            p = Path(val)
            if p not in roots:
                roots.append(p)
    return roots
