#!/usr/bin/env python3
r"""
Synchronizes active MasterData & SpawnList overrides from config/master_override/*.csv
into CustomBundles/ (UnityFS LZ4) + custom_manifest.json for Atelier Online JP v3.15.3.

Stock files in jp.nhnpa.SJAO/files/Caches are STRICTLY READ-ONLY and never modified.
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import io
import json
import os
import sys
import urllib.error
import urllib.request
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

import UnityPy

REPO_ROOT = Path(__file__).resolve().parent.parent


def _resolve_default_paths() -> tuple[Path, Path, Path]:
    ao_cfg: dict[str, Any] = {}
    for cfg_name in ("appsettings.json", "appsettings.Local.json"):
        p = REPO_ROOT / "src" / "AOPrivateServer" / cfg_name
        if p.exists():
            try:
                data = json.loads(p.read_text(encoding="utf-8-sig"))
                ao_cfg.update(data.get("AOServer", {}))
            except Exception:
                pass

    def _res(env_key: str, cfg_key: str, rel_fallback: str) -> Path:
        raw = os.environ.get(env_key) or ao_cfg.get(cfg_key) or rel_fallback
        path = Path(raw)
        return path if path.is_absolute() else (REPO_ROOT / path).resolve()

    cfg_dir = _res("AO_CONFIG_DIR", "ConfigDir", "config") / "master_override"
    cache_dir = _res("AO_ASSET_CACHE_DIR", "AssetCacheDir", "data/Caches")
    custom_dir = _res("AO_CUSTOM_BUNDLES_DIR", "CustomBundlesDir", "CustomBundles")
    return cfg_dir, cache_dir, custom_dir


DEFAULT_CONFIG_DIR, DEFAULT_CACHE_DIR, DEFAULT_CUSTOM_DIR = _resolve_default_paths()

MASTER_BUNDLES = {
    "enemy": ("Master/Enemy/enemy", 5, 0),
    "item": ("Master/Item/item", 5, 0),
    "skill": ("Master/Skill/skill", 5, 0),
    "quest": ("Master/Quest/quest", 5, 0),
    "areadetail": ("Master/Field/Area/areadetail", 5, 0),
}


def md5_hex(data: bytes | str) -> str:
    if isinstance(data, str):
        data = data.encode("utf-8")
    return hashlib.md5(data).hexdigest()


def read_csv_2header(path: Path) -> list[dict[str, str]]:
    if not path.exists():
        return []
    raw = path.read_bytes()
    if not raw:
        return []

    if raw.startswith(b"\xff\xfe"):
        text = raw[2:].decode("utf-16-le")
    elif raw.startswith(b"\xfe\xff"):
        text = raw[2:].decode("utf-16-be")
    elif raw.startswith(b"\xef\xbb\xbf"):
        text = raw[3:].decode("utf-8")
    else:
        text = raw.decode("utf-8")

    first_line = text.splitlines()[0] if text.splitlines() else ""
    delimiter = "\t" if first_line.count("\t") > first_line.count(",") else ","

    reader = csv.reader(io.StringIO(text), delimiter=delimiter)
    all_rows = list(reader)
    if len(all_rows) <= 2:
        return []

    headers = [h.strip() for h in all_rows[0]]
    has_comment_col = len(headers) > 0 and headers[0] == "//"
    out: list[dict[str, str]] = []

    for row_idx, cells in enumerate(all_rows[2:], start=3):
        if not cells or all(not c.strip() for c in cells):
            continue
        c0 = cells[0].strip()
        if c0.startswith("//") or c0.startswith("#"):
            continue
        if has_comment_col and c0 != "":
            continue

        check_start = 1 if has_comment_col else 0
        if all(c.strip() == "" for c in cells[check_start:]):
            continue

        rec: dict[str, str] = {"__line__": str(row_idx)}
        for i, h in enumerate(headers):
            if not h:
                continue
            rec[h] = cells[i].strip() if i < len(cells) else ""
        out.append(rec)
    return out


def parse_opt_int(val: str) -> int | None:
    if not val:
        return None
    return int(val)


def parse_opt_float(val: str) -> float | None:
    if not val:
        return None
    return float(val)


def parse_int_list(val: str) -> list[int] | None:
    if not val:
        return None
    return [int(x.strip()) for x in val.split("|") if x.strip()]


def load_bundle_bytes(rel_path: str, cache_dir: Path, custom_dir: Path, prefer_custom: bool) -> bytes:
    md5_name = md5_hex(rel_path + ".dat")
    custom_path = custom_dir / md5_name
    cache_path = cache_dir / md5_name
    if prefer_custom and custom_path.exists():
        return custom_path.read_bytes()
    if cache_path.exists():
        return cache_path.read_bytes()
    if custom_path.exists():
        return custom_path.read_bytes()
    raise FileNotFoundError(f"Source bundle not found for '{rel_path}' ({md5_name}) in cache or custom dir.")


def maybe_refresh_tutorial_spawn_base(
    areas_needed: set[int],
    cache_dir: Path,
    custom_dir: Path,
) -> None:
    """Rebuilds clean tutorial spawnlist_99_001 & spawnlist_01_001 before applying SpawnList CSV overrides."""
    targets = [g for area, g in ((99, "spawn99"), (1, "spawn01")) if area in areas_needed]
    if not targets:
        return
    builder = Path(__file__).resolve().parent / "build_tutorial_bundles.py"
    vlist = custom_dir / "version_list_base.json"
    if not vlist.exists():
        vlist = DEFAULT_CUSTOM_DIR / "version_list_base.json"
    if not builder.exists() or not vlist.exists():
        return
    import subprocess
    cmd = [
        sys.executable,
        str(builder),
        "--only",
        ",".join(targets),
        "--cache-dir",
        str(cache_dir),
        "--out-dir",
        str(custom_dir),
        "--version-list",
        str(vlist),
    ]
    res = subprocess.run(cmd, capture_output=True, text=True, check=False)
    if res.returncode != 0:
        raise RuntimeError(f"Failed refreshing tutorial spawn base ({','.join(targets)}): {res.stderr or res.stdout}")


def patch_enemy_bundle(rows: list[dict[str, str]], cache_dir: Path, custom_dir: Path, dry_run: bool) -> tuple[str, bytes | None, int]:
    rel = "Master/Enemy/enemy"
    src_bytes = load_bundle_bytes(rel, cache_dir, custom_dir, prefer_custom=False)
    env = UnityPy.load(src_bytes)

    target_obj = None
    tt = None
    for obj in env.objects:
        if obj.type.name == "MonoBehaviour":
            candidate = obj.read_typetree()
            if isinstance(candidate, dict) and "m_vList" in candidate:
                target_obj = obj
                tt = candidate
                break

    if target_obj is None or tt is None:
        raise RuntimeError("Could not locate MonoBehaviour m_vList inside Master/Enemy/enemy bundle.")

    by_df: dict[int, dict[str, Any]] = {int(e["DF"]): e for e in tt["m_vList"] if isinstance(e, dict) and "DF" in e}
    patched = 0
    for r in rows:
        df = int(r["EnemyDF"])
        if df not in by_df:
            print(f"  [WARN] EnemyDF={df} (line {r['__line__']}) not found in enemy bundle; skipped.")
            continue
        entry = by_df[df]
        if r.get("Name"):
            entry["strName"] = r["Name"]
        if r.get("Desc"):
            entry["strDesc"] = r["Desc"]
        if (boss := parse_opt_int(r.get("IsBoss", ""))) is not None:
            entry["bBoss"] = 1 if boss != 0 else 0
        if (only_online := parse_opt_int(r.get("OnlyOnline", ""))) is not None:
            entry["bOnlyOnline"] = 1 if only_online != 0 else 0
        spec = entry.setdefault("sParam", {}).setdefault("SPEC", {})
        for stat in ("HP", "SATK", "SDEF", "MATK", "MDEF", "SPD", "EXP"):
            b_val = parse_opt_float(r.get(f"{stat}_B", ""))
            m_val = parse_opt_float(r.get(f"{stat}_M", ""))
            if b_val is not None or m_val is not None:
                curve = spec.setdefault(stat, {"G": 1.0, "M": 0.0, "R": 60.0, "B": 0.0})
                if b_val is not None:
                    curve["B"] = int(b_val) if float(b_val).is_integer() else b_val
                if m_val is not None:
                    curve["M"] = int(m_val) if float(m_val).is_integer() else m_val
        patched += 1

    if dry_run or patched == 0:
        return rel, None, patched

    target_obj.save_typetree(tt)
    out_bytes = env.file.save(packer="lz4")
    # Structural read-back verification
    chk_env = UnityPy.load(out_bytes)
    assert any(o.type.name == "MonoBehaviour" and len(o.read_typetree().get("m_vList", [])) == len(tt["m_vList"]) for o in chk_env.objects)
    return rel, out_bytes, patched


def patch_item_bundle(rows: list[dict[str, str]], cache_dir: Path, custom_dir: Path, dry_run: bool) -> tuple[str, bytes | None, int]:
    rel = "Master/Item/item"
    src_bytes = load_bundle_bytes(rel, cache_dir, custom_dir, prefer_custom=False)
    env = UnityPy.load(src_bytes)

    target_obj = None
    tt = None
    for obj in env.objects:
        if obj.type.name == "MonoBehaviour":
            candidate = obj.read_typetree()
            if isinstance(candidate, dict) and "m_vList" in candidate:
                target_obj = obj
                tt = candidate
                break

    if target_obj is None or tt is None:
        raise RuntimeError("Could not locate MonoBehaviour m_vList inside Master/Item/item bundle.")

    by_df: dict[int, dict[str, Any]] = {int(e["DF"]): e for e in tt["m_vList"] if isinstance(e, dict) and "DF" in e}
    patched = 0
    for r in rows:
        df = int(r["ItemDF"])
        if df not in by_df:
            print(f"  [WARN] ItemDF={df} (line {r['__line__']}) not found in item bundle; skipped.")
            continue
        entry = by_df[df]
        if r.get("Name"):
            entry["NAME"] = r["Name"]
        if r.get("Desc"):
            entry["DESC"] = r["Desc"]
        if (rar := parse_opt_int(r.get("Rar", ""))) is not None:
            entry["RAR"] = rar
        equ = entry.setdefault("EQU", {})
        for stat in ("SATK", "MATK", "SDEF", "MDEF", "SPD"):
            b_val = parse_opt_float(r.get(f"{stat}_B", ""))
            m_val = parse_opt_float(r.get(f"{stat}_M", ""))
            if b_val is not None or m_val is not None:
                curve = equ.setdefault(stat, {"G": 1.0, "M": 0.0, "R": 60.0, "B": 0.0})
                if b_val is not None:
                    curve["B"] = int(b_val) if float(b_val).is_integer() else b_val
                if m_val is not None:
                    curve["M"] = int(m_val) if float(m_val).is_integer() else m_val
        patched += 1

    if dry_run or patched == 0:
        return rel, None, patched

    target_obj.save_typetree(tt)
    out_bytes = env.file.save(packer="lz4")
    chk_env = UnityPy.load(out_bytes)
    assert any(o.type.name == "MonoBehaviour" and len(o.read_typetree().get("m_vList", [])) == len(tt["m_vList"]) for o in chk_env.objects)
    return rel, out_bytes, patched


def patch_skill_bundle(rows: list[dict[str, str]], cache_dir: Path, custom_dir: Path, dry_run: bool) -> tuple[str, bytes | None, int]:
    rel = "Master/Skill/skill"
    src_bytes = load_bundle_bytes(rel, cache_dir, custom_dir, prefer_custom=False)
    env = UnityPy.load(src_bytes)

    target_obj = None
    tt = None
    for obj in env.objects:
        if obj.type.name == "MonoBehaviour":
            candidate = obj.read_typetree()
            if isinstance(candidate, dict) and "m_vList" in candidate:
                target_obj = obj
                tt = candidate
                break

    if target_obj is None or tt is None:
        raise RuntimeError("Could not locate MonoBehaviour m_vList inside Master/Skill/skill bundle.")

    by_id: dict[int, dict[str, Any]] = {int(e["id"]): e for e in tt["m_vList"] if isinstance(e, dict) and "id" in e}
    patched = 0
    for r in rows:
        sid = int(r["SkillID"])
        if sid not in by_id:
            print(f"  [WARN] SkillID={sid} (line {r['__line__']}) not found in skill bundle; skipped.")
            continue
        entry = by_id[sid]
        if r.get("Name"):
            entry["name"] = r["Name"]
        if r.get("Desc"):
            entry["desc"] = r["Desc"]
        if r.get("IconPath"):
            entry["iconPath"] = r["IconPath"]
        patched += 1

    if dry_run or patched == 0:
        return rel, None, patched

    target_obj.save_typetree(tt)
    out_bytes = env.file.save(packer="lz4")
    chk_env = UnityPy.load(out_bytes)
    assert any(o.type.name == "MonoBehaviour" and len(o.read_typetree().get("m_vList", [])) == len(tt["m_vList"]) for o in chk_env.objects)
    return rel, out_bytes, patched


def patch_quest_bundle(rows: list[dict[str, str]], cache_dir: Path, custom_dir: Path, dry_run: bool) -> tuple[str, bytes | None, int]:
    rel = "Master/Quest/quest"
    src_bytes = load_bundle_bytes(rel, cache_dir, custom_dir, prefer_custom=False)
    env = UnityPy.load(src_bytes)

    target_obj = None
    tt = None
    for obj in env.objects:
        if obj.type.name == "MonoBehaviour":
            candidate = obj.read_typetree()
            if isinstance(candidate, dict) and "m_vList" in candidate:
                target_obj = obj
                tt = candidate
                break

    if target_obj is None or tt is None:
        raise RuntimeError("Could not locate MonoBehaviour m_vList inside Master/Quest/quest bundle.")

    by_df: dict[int, dict[str, Any]] = {int(e["DF"]): e for e in tt["m_vList"] if isinstance(e, dict) and "DF" in e}
    patched = 0
    for r in rows:
        qdf = int(r["QuestDF"])
        if qdf not in by_df:
            print(f"  [WARN] QuestDF={qdf} (line {r['__line__']}) not found in quest bundle; skipped.")
            continue
        entry = by_df[qdf]
        if (ara_df := parse_opt_int(r.get("AraDF", ""))) is not None:
            ara_list = entry.get("ARA")
            if isinstance(ara_list, list) and len(ara_list) > 0:
                ara_list[0]["DF"] = ara_df
                patched += 1
            else:
                print(f"  [WARN] QuestDF={qdf} (line {r['__line__']}) has empty ARA list; skipped.")

    if dry_run or patched == 0:
        return rel, None, patched

    target_obj.save_typetree(tt)
    out_bytes = env.file.save(packer="lz4")
    chk_env = UnityPy.load(out_bytes)
    assert any(o.type.name == "MonoBehaviour" and len(o.read_typetree().get("m_vList", [])) == len(tt["m_vList"]) for o in chk_env.objects)
    return rel, out_bytes, patched


def patch_areadetail_bundle(rows: list[dict[str, str]], cache_dir: Path, custom_dir: Path, dry_run: bool) -> tuple[str, bytes | None, int]:
    rel = "Master/Field/Area/areadetail"
    src_bytes = load_bundle_bytes(rel, cache_dir, custom_dir, prefer_custom=False)
    env = UnityPy.load(src_bytes)

    target_obj = None
    tt = None
    for obj in env.objects:
        if obj.type.name == "MonoBehaviour":
            candidate = obj.read_typetree()
            if isinstance(candidate, dict) and "List" in candidate:
                target_obj = obj
                tt = candidate
                break

    if target_obj is None or tt is None:
        raise RuntimeError("Could not locate MonoBehaviour List inside Master/Field/Area/areadetail bundle.")

    by_area: dict[int, dict[str, Any]] = {int(e["iAreaID"]): e for e in tt["List"] if isinstance(e, dict) and "iAreaID" in e}
    patched = 0
    for r in rows:
        area_id = int(r["AreaID"])
        if area_id not in by_area:
            print(f"  [WARN] AreaID={area_id} (line {r['__line__']}) not found in areadetail bundle; skipped.")
            continue
        entry = by_area[area_id]
        if (lv := parse_opt_int(r.get("Level", ""))) is not None:
            entry["iLevel"] = lv
        if (items := parse_int_list(r.get("ItemIDList", ""))) is not None:
            entry["iItemIDList"] = items
        if (enemies := parse_int_list(r.get("EnemyIDList", ""))) is not None:
            entry["iEnemyIDList"] = enemies
        patched += 1

    if dry_run or patched == 0:
        return rel, None, patched

    target_obj.save_typetree(tt)
    out_bytes = env.file.save(packer="lz4")
    chk_env = UnityPy.load(out_bytes)
    assert any(o.type.name == "MonoBehaviour" and len(o.read_typetree().get("List", [])) == len(tt["List"]) for o in chk_env.objects)
    return rel, out_bytes, patched


def patch_spawnlist_bundles(rows: list[dict[str, str]], cache_dir: Path, custom_dir: Path, dry_run: bool) -> list[tuple[str, bytes | None, int]]:
    by_area: dict[int, list[dict[str, str]]] = {}
    for r in rows:
        area_id = int(r["AreaID"])
        by_area.setdefault(area_id, []).append(r)

    results: list[tuple[str, bytes | None, int]] = []
    for area_id, ov_rows in sorted(by_area.items()):
        rel = f"Game/Field/MapArea/Data/spawnlist_{area_id:02d}_001"
        src_bytes = load_bundle_bytes(rel, cache_dir, custom_dir, prefer_custom=True)
        env = UnityPy.load(src_bytes)

        text_obj = None
        for obj in env.objects:
            if obj.type.name == "TextAsset":
                text_obj = obj.read()
                break
        if text_obj is None:
            raise RuntimeError(f"TextAsset not found in {rel}")

        raw_script = text_obj.m_Script
        script_str = raw_script if isinstance(raw_script, str) else bytes(raw_script).decode("utf-8", errors="replace")
        lines = script_str.splitlines()
        patched = 0

        for ov in ov_rows:
            pos_no = int(ov["PosNo"])
            act = (ov.get("Action") or "Edit").strip().upper()
            match_idx = -1
            for idx, ln in enumerate(lines):
                t = ln.strip()
                if not t or "," not in t:
                    continue
                first = t.split(",", 1)[0].strip()
                if first.isdigit() and int(first) == pos_no:
                    match_idx = idx
                    break

            if act in ("DISABLE", "REMOVE", "DELETE"):
                if match_idx >= 0:
                    lines.pop(match_idx)
                    patched += 1
            elif act == "EDIT" and match_idx >= 0:
                cols = lines[match_idx].split(",")
                while len(cols) < 11:
                    cols.append("")
                if ov.get("SpotType"):
                    cols[1] = ov["SpotType"]
                for ci, key in ((2, "X"), (3, "Y"), (4, "Z"), (5, "Rx"), (6, "Ry"), (7, "Rz"), (8, "Flag"), (9, "Meta")):
                    if ov.get(key):
                        cols[ci] = ov[key]
                lines[match_idx] = ",".join(cols)
                patched += 1
            else:
                spot_type = ov.get("SpotType") or "4"
                new_line = ",".join([
                    str(pos_no),
                    spot_type,
                    ov.get("X") or "0",
                    ov.get("Y") or "0",
                    ov.get("Z") or "0",
                    ov.get("Rx") or "0",
                    ov.get("Ry") or "0",
                    ov.get("Rz") or "0",
                    ov.get("Flag") or "0\\0",
                    ov.get("Meta") or "",
                    "",
                ])
                lines.append(new_line)
                patched += 1

        if dry_run or patched == 0:
            results.append((rel, None, patched))
            continue

        text_obj.m_Script = "\n".join(lines) + "\n"
        text_obj.save()
        out_bytes = env.file.save(packer="lz4")
        chk_env = UnityPy.load(out_bytes)
        assert any(o.type.name == "TextAsset" for o in chk_env.objects)
        results.append((rel, out_bytes, patched))

    return results


def load_or_init_manifest(manifest_path: Path) -> dict[str, Any]:
    if manifest_path.exists():
        return json.loads(manifest_path.read_text(encoding="utf-8"))
    return {
        "generatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "versionTag": datetime.now(timezone.utc).strftime("%Y%m%d%H%M%S"),
        "count": 0,
        "entries": {},
    }


def notify_server_reload(url: str) -> None:
    req = urllib.request.Request(url, data=b"{}", method="POST")
    req.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(req, timeout=5) as resp:
            body = resp.read().decode("utf-8", errors="replace")
            print(f"[RELOAD] POST {url} -> {resp.status} {body}")
    except urllib.error.URLError as ex:
        print(f"[RELOAD] Server chưa chạy hoặc không kết nối được {url}: {ex.reason}")


def main() -> int:
    parser = argparse.ArgumentParser(description="Sync MasterOverride CSVs -> CustomBundles + custom_manifest.json")
    parser.add_argument("--config-dir", type=Path, default=DEFAULT_CONFIG_DIR)
    parser.add_argument("--cache-dir", type=Path, default=DEFAULT_CACHE_DIR)
    parser.add_argument("--custom-dir", type=Path, default=DEFAULT_CUSTOM_DIR)
    parser.add_argument("--reload-url", type=str, default="")
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--force-reset", action="store_true")
    args = parser.parse_args()

    enemy_rows = read_csv_2header(args.config_dir / "MasterOverride_Enemy.csv")
    item_rows = read_csv_2header(args.config_dir / "MasterOverride_Item.csv")
    skill_rows = read_csv_2header(args.config_dir / "MasterOverride_Skill.csv")
    quest_rows = read_csv_2header(args.config_dir / "MasterOverride_Quest.csv")
    area_rows = read_csv_2header(args.config_dir / "MasterOverride_AreaDetail.csv")
    spawn_rows = read_csv_2header(args.config_dir / "MasterOverride_SpawnList.csv")

    total_active = len(enemy_rows) + len(item_rows) + len(skill_rows) + len(quest_rows) + len(area_rows) + len(spawn_rows)
    print(
        f"[SYNC] Config={args.config_dir} | active rows: Enemy={len(enemy_rows)}, "
        f"Item={len(item_rows)}, Skill={len(skill_rows)}, Quest={len(quest_rows)}, AreaDetail={len(area_rows)}, SpawnList={len(spawn_rows)} (total={total_active})"
    )

    manifest_path = args.custom_dir / "custom_manifest.json"
    if total_active == 0 and not args.force_reset:
        print("[SYNC] 0 active master overrides; CustomBundles & manifest left untouched.")
        if args.reload_url:
            notify_server_reload(args.reload_url)
        return 0

    if not args.dry_run and spawn_rows:
        target_areas = {int(r["AreaID"]) for r in spawn_rows if int(r["AreaID"]) in (1, 99)}
        if target_areas and (args.custom_dir / "custom_manifest.json").exists():
            maybe_refresh_tutorial_spawn_base(target_areas, args.cache_dir, args.custom_dir)

    if args.force_reset and not spawn_rows and (args.custom_dir / "custom_manifest.json").exists():
        maybe_refresh_tutorial_spawn_base({1, 99}, args.cache_dir, args.custom_dir)

    outputs: list[tuple[str, bytes | None, int, int, int]] = []  # (rel, bytes, patched, timing, required)

    if enemy_rows:
        rel, data, n = patch_enemy_bundle(enemy_rows, args.cache_dir, args.custom_dir, args.dry_run)
        outputs.append((rel, data, n, 5, 0))
    if item_rows:
        rel, data, n = patch_item_bundle(item_rows, args.cache_dir, args.custom_dir, args.dry_run)
        outputs.append((rel, data, n, 5, 0))
    if skill_rows:
        rel, data, n = patch_skill_bundle(skill_rows, args.cache_dir, args.custom_dir, args.dry_run)
        outputs.append((rel, data, n, 5, 0))
    if quest_rows:
        rel, data, n = patch_quest_bundle(quest_rows, args.cache_dir, args.custom_dir, args.dry_run)
        outputs.append((rel, data, n, 5, 0))
    if area_rows:
        rel, data, n = patch_areadetail_bundle(area_rows, args.cache_dir, args.custom_dir, args.dry_run)
        outputs.append((rel, data, n, 5, 0))
    if spawn_rows:
        for rel, data, n in patch_spawnlist_bundles(spawn_rows, args.cache_dir, args.custom_dir, args.dry_run):
            outputs.append((rel, data, n, 0, 0))

    for rel, _, n, _, _ in outputs:
        print(f"  [PATCH] {rel}: {n} entry/entries {'(dry-run)' if args.dry_run else 'ready'}")

    if args.dry_run:
        return 0

    args.custom_dir.mkdir(parents=True, exist_ok=True)
    manifest = load_or_init_manifest(manifest_path)
    entries: dict[str, Any] = manifest.setdefault("entries", {})
    changed = False

    if args.force_reset:
        active_by_key = {
            "enemy": enemy_rows,
            "item": item_rows,
            "skill": skill_rows,
            "quest": quest_rows,
            "areadetail": area_rows,
        }
        for key_name, (rel, _, _) in MASTER_BUNDLES.items():
            if not active_by_key[key_name]:
                md5_name = md5_hex(rel + ".dat")
                p = args.custom_dir / md5_name
                if p.exists():
                    p.unlink()
                    changed = True
                if rel in entries:
                    del entries[rel]
                    changed = True

    for rel, data, n, timing, req in outputs:
        if data is None or n == 0:
            continue
        md5_name = md5_hex(rel + ".dat")
        out_path = args.custom_dir / md5_name
        out_path.write_bytes(data)
        entries[rel] = {
            "md5File": md5_name,
            "contentHash": md5_hex(data),
            "size": len(data),
            "timing": timing,
            "required": req,
        }
        changed = True
        print(f"  [WROTE] {out_path.name} ({len(data):,} B) -> {rel}")

    if changed:
        now = datetime.now(timezone.utc)
        manifest["generatedUtc"] = now.strftime("%Y-%m-%dT%H:%M:%SZ")
        manifest["versionTag"] = now.strftime("%Y%m%d%H%M%S")
        manifest["count"] = len(entries)
        tmp_path = manifest_path.with_suffix(".json.tmp")
        tmp_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
        tmp_path.replace(manifest_path)
        print(f"[SYNC] Updated {manifest_path} (versionTag={manifest['versionTag']}, entries={manifest['count']})")

    if args.reload_url:
        notify_server_reload(args.reload_url)

    return 0


if __name__ == "__main__":
    sys.exit(main())
