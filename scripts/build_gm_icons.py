#!/usr/bin/env python3
"""
Portable builder & verifier for config/gm/gm_icons.zip (Atelier GM Console icon pack).

Zero hardcoded machine-local drive paths — resolves master data, PC Caches (read-only),
EN OBB (read-only), CustomBundles, and AssetStudioExport via scripts/_ao_paths.py.

Pack layout (ZIP_DEFLATED, 64x64 RGBA PNG, optimize=True):
  items/{itemDf}.png    (1,568 items; force/fallback overrides loaded from config/gm/icon_overrides.json)
  wealth/{wealthDf}.png (127 wealth mapped via wealth.ICON -> icon_item01_{ICON:05d})
  charas/{charaDf}.png  (41 playable charas EXC > 0 -> icon_chara_face_{DF:04d})
  manifest.json
"""

from __future__ import annotations

import argparse
import hashlib
import io
import json
import sys
import zipfile
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
from pathlib import Path

from PIL import Image, ImageDraw
import UnityPy

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))
import _ao_paths  # noqa: E402

ICON_SIZE = 64
ICON_OVERRIDES_PATH = _ao_paths.REPO_ROOT / "config" / "gm" / "icon_overrides.json"
WEALTH_FALLBACK_ICON = 8


def load_icon_overrides(path: Path = ICON_OVERRIDES_PATH) -> dict[int, dict]:
    if not path.is_file():
        raise FileNotFoundError(f"Shared icon overrides file not found: {path}")
    doc = json.loads(path.read_text(encoding="utf-8-sig"))
    if doc.get("schemaVersion") != 1:
        raise ValueError(f"Unsupported icon_overrides schemaVersion: {doc.get('schemaVersion')!r}")
    raw_items = doc.get("items") or {}
    parsed: dict[int, dict] = {}
    for dst_key, spec in raw_items.items():
        if not isinstance(spec, dict):
            raise ValueError(f"Invalid override spec for {dst_key!r}: expected object")
        dst_df = int(dst_key)
        src_df = int(spec["sourceDf"])
        mode = str(spec.get("mode", "force")).strip().lower()
        if mode not in ("force", "fallback"):
            raise ValueError(f"Unsupported override mode for {dst_df}: {mode!r}")
        parsed[dst_df] = {
            "sourceDf": src_df,
            "mode": mode,
            "applyToBundles": bool(spec.get("applyToBundles", False)),
            "includeSmall": bool(spec.get("includeSmall", False)),
            "reason": str(spec.get("reason", "")),
        }
    return parsed


def md5_exact(text: str) -> str:
    return hashlib.md5(text.encode("utf-8")).hexdigest()


def load_master_list(path: Path) -> list[dict]:
    raw = json.loads(path.read_text(encoding="utf-8-sig"))
    if isinstance(raw, list):
        return raw
    if isinstance(raw, dict):
        if isinstance(raw.get("m_vList"), list):
            return raw["m_vList"]
        for v in raw.values():
            if isinstance(v, list):
                return v
    return []


def load_custom_manifest(custom_dir: Path) -> dict[str, str]:
    mf = custom_dir / "custom_manifest.json"
    if not mf.is_file():
        return {}
    try:
        doc = json.loads(mf.read_text(encoding="utf-8"))
        entries = doc.get("entries") or {}
        return {str(k): str(v.get("md5File", "")) for k, v in entries.items() if isinstance(v, dict)}
    except Exception:
        return {}


def extract_tex_from_bundle(bundle_path: Path) -> Image.Image | None:
    if not bundle_path.is_file():
        return None
    try:
        env = UnityPy.load(str(bundle_path))
        best_img: Image.Image | None = None
        best_area = -1
        for obj in env.objects:
            if obj.type.name == "Texture2D":
                data = obj.read()
                img = data.image
                if img is None:
                    continue
                area = img.width * img.height
                if area > best_area:
                    best_area = area
                    best_img = img.convert("RGBA")
        return best_img
    except Exception:
        return None


def make_placeholder(label: str, accent: tuple[int, int, int]) -> Image.Image:
    img = Image.new("RGBA", (ICON_SIZE, ICON_SIZE), (27, 33, 51, 255))
    draw = ImageDraw.Draw(img)
    draw.rectangle((1, 1, ICON_SIZE - 2, ICON_SIZE - 2), outline=accent + (220,), width=2)
    draw.rectangle((6, 6, ICON_SIZE - 7, ICON_SIZE - 7), outline=accent + (90,), width=1)
    short = label[:2].upper()
    draw.text((ICON_SIZE // 2 - 8, ICON_SIZE // 2 - 6), short, fill=(246, 240, 228, 255))
    return img


def to_optimized_png(img: Image.Image) -> bytes:
    rgba = img.convert("RGBA")
    if rgba.size != (ICON_SIZE, ICON_SIZE):
        # Preserve aspect ratio inside 64x64 transparent canvas so non-square icons never stretch.
        w, h = rgba.size
        if w > 0 and h > 0:
            scale = min(ICON_SIZE / w, ICON_SIZE / h)
            nw = max(1, int(round(w * scale)))
            nh = max(1, int(round(h * scale)))
            resized = rgba.resize((nw, nh), Image.Resampling.LANCZOS)
            canvas = Image.new("RGBA", (ICON_SIZE, ICON_SIZE), (0, 0, 0, 0))
            canvas.paste(resized, ((ICON_SIZE - nw) // 2, (ICON_SIZE - nh) // 2), resized)
            rgba = canvas
    # Quantize to 256-color palette (preserving alpha via PNG tRNS) to keep gm_icons.zip ~3.5-4.5 MB (<10 MB Discord limit).
    pal = rgba.quantize(colors=256, method=Image.Quantize.FASTOCTREE, dither=Image.Dither.NONE)
    buf = io.BytesIO()
    pal.save(buf, format="PNG", optimize=True, compress_level=9)
    return buf.getvalue()


def resolve_bundle_image(
    vl_key: str,
    custom_dir: Path,
    custom_map: dict[str, str],
    cache_dir: Path,
    en_obb_dir: Path | None,
) -> Image.Image | None:
    # 1) CustomBundles
    if vl_key in custom_map and custom_map[vl_key]:
        p = custom_dir / custom_map[vl_key]
        img = extract_tex_from_bundle(p)
        if img is not None:
            return img
    # Also try direct MD5 of .dat in CustomBundles in case key differs slightly
    dat_path = f"{vl_key}.dat"
    md5_dat = md5_exact(dat_path)
    p_custom = custom_dir / md5_dat
    if p_custom.is_file():
        img = extract_tex_from_bundle(p_custom)
        if img is not None:
            return img

    # 2) PC Caches (read-only)
    p_cache = cache_dir / md5_dat
    if p_cache.is_file():
        img = extract_tex_from_bundle(p_cache)
        if img is not None:
            return img

    # 3) EN OBB (read-only)
    if en_obb_dir is not None:
        p_en = en_obb_dir / Path(dat_path)
        if p_en.is_file():
            img = extract_tex_from_bundle(p_en)
            if img is not None:
                return img

    return None


def resolve_ast_png(ast_tex_dir: Path, stem: str) -> Image.Image | None:
    if not ast_tex_dir.is_dir():
        return None
    cand = ast_tex_dir / f"{stem}.png"
    if cand.is_file():
        try:
            with Image.open(cand) as im:
                return im.convert("RGBA")
        except Exception:
            return None
    return None


def build_pack(out_path: Path) -> None:
    repo = _ao_paths.REPO_ROOT
    master_dir = _ao_paths.get_master_data_dir()
    cache_dir = _ao_paths.get_asset_cache_dir()
    en_obb_dir = _ao_paths.get_en_obb_assets_dir()
    custom_dir = repo / "CustomBundles"
    ast_tex_dir = _ao_paths.get_assetstudio_root() / "Texture2D"
    custom_map = load_custom_manifest(custom_dir)
    icon_overrides = load_icon_overrides()
    force_map = {df: spec["sourceDf"] for df, spec in icon_overrides.items() if spec["mode"] == "force"}
    fallback_map = {df: spec["sourceDf"] for df, spec in icon_overrides.items() if spec["mode"] == "fallback"}

    items = load_master_list(master_dir / "item.json")
    wealth = load_master_list(master_dir / "wealth.json")
    charas = [c for c in load_master_list(master_dir / "chara.json") if int(c.get("EXC", 0) or 0) > 0]

    print(f"[GM ICONS] MasterDir={master_dir} | items={len(items)}, wealth={len(wealth)}, charas={len(charas)}")
    print(f"[GM ICONS] Overrides={len(icon_overrides)} (force={len(force_map)}, fallback={len(fallback_map)}) from {ICON_OVERRIDES_PATH.name}")
    print(f"[GM ICONS] Sources: Custom={custom_dir.exists()} ({len(custom_map)} manifest), Cache={cache_dir.exists()}, EnObb={bool(en_obb_dir and en_obb_dir.exists())}, AstTex={ast_tex_dir.exists()}")

    # Pre-cache wealth icon textures by ICON id (only ~52 unique icons for 127 wealth rows).
    unique_wealth_icons = sorted({int(w.get("ICON", 0) or 0) for w in wealth} | {WEALTH_FALLBACK_ICON})
    wealth_icon_bytes: dict[int, bytes] = {}
    wealth_icon_found: dict[int, bool] = {}

    def load_wealth_icon(icon_id: int) -> tuple[int, bytes | None]:
        stem = f"icon_item01_{icon_id:05d}"
        vl_key = f"Icon/Wealth/{stem}"
        img = resolve_bundle_image(vl_key, custom_dir, custom_map, cache_dir, en_obb_dir)
        if img is None:
            img = resolve_ast_png(ast_tex_dir, stem)
        return icon_id, to_optimized_png(img) if img is not None else None

    for icon_id, png in map(load_wealth_icon, unique_wealth_icons):
        if png is not None:
            wealth_icon_bytes[icon_id] = png
            wealth_icon_found[icon_id] = True
        else:
            wealth_icon_found[icon_id] = False

    fallback_wealth_png = wealth_icon_bytes.get(WEALTH_FALLBACK_ICON) or to_optimized_png(make_placeholder("W", (216, 168, 90)))

    def process_item(row: dict) -> tuple[str, bytes, int | None, int | None]:
        df = int(row.get("DF", 0) or 0)
        if df in force_map:
            src_df = force_map[df]
            stem = f"icon_item_{src_df}"
            img = resolve_bundle_image(f"Icon/Item/{stem}", custom_dir, custom_map, cache_dir, en_obb_dir)
            if img is None:
                img = resolve_bundle_image(f"Icon/Item_S/icon_item_s_{src_df}", custom_dir, custom_map, cache_dir, en_obb_dir)
            if img is None:
                img = resolve_ast_png(ast_tex_dir, stem)
            if img is None:
                return f"items/{df}.png", to_optimized_png(make_placeholder("IT", (120, 148, 210))), df, None
            return f"items/{df}.png", to_optimized_png(img), None, df

        stem = f"icon_item_{df}"
        img = resolve_bundle_image(f"Icon/Item/{stem}", custom_dir, custom_map, cache_dir, en_obb_dir)
        if img is None:
            img = resolve_bundle_image(f"Icon/Item_S/icon_item_s_{df}", custom_dir, custom_map, cache_dir, en_obb_dir)
        if img is None:
            img = resolve_ast_png(ast_tex_dir, stem)
        if img is None:
            return f"items/{df}.png", to_optimized_png(make_placeholder("IT", (120, 148, 210))), df, None
        return f"items/{df}.png", to_optimized_png(img), None, None

    def process_chara(row: dict) -> tuple[str, bytes, int | None]:
        df = int(row.get("DF", 0) or 0)
        stem = f"icon_chara_face_{df:04d}"
        img = resolve_bundle_image(f"Icon/Chara/{stem}", custom_dir, custom_map, cache_dir, en_obb_dir)
        if img is None:
            img = resolve_ast_png(ast_tex_dir, stem)
        if img is None:
            return f"charas/{df}.png", to_optimized_png(make_placeholder("CH", (96, 198, 146))), df
        return f"charas/{df}.png", to_optimized_png(img), None

    entries: dict[str, bytes] = {}
    missing_items: list[int] = []
    missing_wealth: list[int] = []
    missing_charas: list[int] = []
    applied_force: dict[int, int] = {}
    applied_fallback: dict[int, int] = {}

    with ThreadPoolExecutor(max_workers=8) as ex:
        for arc_name, png_bytes, miss_df, forced_df in ex.map(process_item, items):
            entries[arc_name] = png_bytes
            if miss_df is not None:
                missing_items.append(miss_df)
            elif forced_df is not None:
                applied_force[forced_df] = force_map[forced_df]
        for arc_name, png_bytes, miss_df in ex.map(process_chara, charas):
            entries[arc_name] = png_bytes
            if miss_df is not None:
                missing_charas.append(miss_df)

    missing_set = set(missing_items)

    # Guarantee byte-identical override copy for all mode="force" entries
    for dst_df, src_df in sorted(force_map.items()):
        if f"items/{src_df}.png" in entries and f"items/{dst_df}.png" in entries and src_df not in missing_set:
            entries[f"items/{dst_df}.png"] = entries[f"items/{src_df}.png"]
            applied_force[dst_df] = src_df
            missing_set.discard(dst_df)

    # Apply byte-identical fallback copies ONLY when the target item has no native icon
    for dst_df, src_df in sorted(fallback_map.items()):
        if dst_df in missing_set and f"items/{src_df}.png" in entries and src_df not in missing_set:
            entries[f"items/{dst_df}.png"] = entries[f"items/{src_df}.png"]
            applied_fallback[dst_df] = src_df
            missing_set.discard(dst_df)

    missing_items = sorted(missing_set)

    for w in wealth:
        df = int(w.get("DF", 0) or 0)
        icon_id = int(w.get("ICON", 0) or 0)
        if wealth_icon_found.get(icon_id, False):
            entries[f"wealth/{df}.png"] = wealth_icon_bytes[icon_id]
        else:
            entries[f"wealth/{df}.png"] = fallback_wealth_png
            missing_wealth.append(df)

    all_applied = {**applied_force, **applied_fallback}
    manifest = {
        "schemaVersion": 1,
        "generatedUtc": datetime.now(timezone.utc).isoformat(),
        "iconSize": ICON_SIZE,
        "counts": {
            "items": len(items),
            "wealth": len(wealth),
            "charas": len(charas),
        },
        "overrides": {f"item_{dst}": f"icon_item_{src}" for dst, src in sorted(all_applied.items())},
        "overrideModes": {
            "force": sorted(applied_force.keys()),
            "fallback": sorted(applied_fallback.keys()),
        },
        "missing": {
            "items": missing_items,
            "wealth": sorted(missing_wealth),
            "charas": sorted(missing_charas),
        },
    }

    out_path.parent.mkdir(parents=True, exist_ok=True)
    tmp_path = out_path.with_suffix(".zip.tmp")
    with zipfile.ZipFile(tmp_path, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as zf:
        zf.writestr("manifest.json", json.dumps(manifest, indent=2, ensure_ascii=False))
        for k in sorted(entries.keys()):
            zf.writestr(k, entries[k])
    tmp_path.replace(out_path)

    size_mb = out_path.stat().st_size / (1024 * 1024)
    print(f"[GM ICONS BUILT] {out_path} ({size_mb:.2f} MB, {len(entries)} PNGs + manifest.json)")
    print(f"[GM ICONS OVERRIDES] force={len(applied_force)}, fallback={len(applied_fallback)}")
    print(f"[GM ICONS MISSING] items={len(missing_items)} {missing_items[:10]}, wealth={len(missing_wealth)} {missing_wealth[:10]}, charas={len(missing_charas)} {missing_charas[:10]}")


def verify_pack(pack_path: Path) -> None:
    if not pack_path.is_file():
        raise FileNotFoundError(f"Icon pack not found: {pack_path}")
    size_bytes = pack_path.stat().st_size
    size_mb = size_bytes / (1024 * 1024)
    with zipfile.ZipFile(pack_path, "r") as zf:
        bad = zf.testzip()
        if bad is not None:
            raise RuntimeError(f"Corrupt zip entry: {bad}")
        names = set(zf.namelist())
        if "manifest.json" not in names:
            raise RuntimeError("Missing manifest.json in icon pack")
        manifest = json.loads(zf.read("manifest.json").decode("utf-8"))
        item_names = sorted(n for n in names if n.startswith("items/") and n.endswith(".png"))
        wealth_names = sorted(n for n in names if n.startswith("wealth/") and n.endswith(".png"))
        chara_names = sorted(n for n in names if n.startswith("charas/") and n.endswith(".png"))

        if len(item_names) != 1568:
            raise RuntimeError(f"Expected 1568 items, got {len(item_names)}")
        if len(wealth_names) != 127:
            raise RuntimeError(f"Expected 127 wealth, got {len(wealth_names)}")
        if len(chara_names) != 41:
            raise RuntimeError(f"Expected 41 charas, got {len(chara_names)}")

        # Check byte equality for every override in config/gm/icon_overrides.json
        icon_overrides = load_icon_overrides()
        force_checked = 0
        fallback_checked = 0
        for dst_df, spec in sorted(icon_overrides.items()):
            src_df = spec["sourceDf"]
            b_dst = zf.read(f"items/{dst_df}.png")
            b_src = zf.read(f"items/{src_df}.png")
            if b_dst != b_src:
                raise RuntimeError(f"Override mismatch ({spec['mode']}): items/{dst_df}.png != items/{src_df}.png")
            if spec["mode"] == "force":
                force_checked += 1
            else:
                fallback_checked += 1

        # Validate sample PNG dimensions & decoding (including force + fallback overrides)
        for probe in ("items/20050001.png", "items/10330074.png", "items/20010036.png", "items/40030078.png", "items/10490001.png", "wealth/1.png", "wealth/19.png", "wealth/9999.png", "charas/1.png", "charas/3.png", "charas/5006.png"):
            if probe not in names:
                raise RuntimeError(f"Missing probe icon: {probe}")
            with Image.open(io.BytesIO(zf.read(probe))) as im:
                if im.size != (ICON_SIZE, ICON_SIZE) or im.mode not in ("RGBA", "P"):
                    raise RuntimeError(f"Unexpected PNG format for {probe}: size={im.size}, mode={im.mode}")

        miss = manifest.get("missing", {})
        print(f"[GM ICONS VERIFY OK] {pack_path}")
        print(f"  Size     : {size_bytes:,} B ({size_mb:.2f} MB) | limit<10MB: {size_bytes < 10 * 1024 * 1024}")
        print(f"  Counts   : items={len(item_names)}, wealth={len(wealth_names)}, charas={len(chara_names)}, total_png={len(item_names)+len(wealth_names)+len(chara_names)}")
        print(f"  Overrides: force={force_checked}, fallback={fallback_checked} (byte-identical OK)")
        print(f"  Missing  : items={len(miss.get('items', []))}, wealth={len(miss.get('wealth', []))}, charas={len(miss.get('charas', []))}")
        if size_bytes >= 10 * 1024 * 1024:
            print("  [WARN] Icon pack exceeds 10 MB!", file=sys.stderr)
        if miss.get("items") or miss.get("wealth") or miss.get("charas"):
            raise RuntimeError(f"Unexpected missing icons in manifest: {miss}")


def main() -> None:
    ap = argparse.ArgumentParser(description="Build and verify config/gm/gm_icons.zip for Atelier GM Console.")
    ap.add_argument("--out", type=Path, default=_ao_paths.REPO_ROOT / "config" / "gm" / "gm_icons.zip")
    ap.add_argument("--verify", action="store_true", help="Verify existing pack without rebuilding (or verify after building if combined with --build).")
    ap.add_argument("--build", action="store_true", help="Force build even when --verify is passed.")
    args = ap.parse_args()

    out_path = args.out if args.out.is_absolute() else (_ao_paths.REPO_ROOT / args.out).resolve()
    if args.verify and not args.build:
        verify_pack(out_path)
    else:
        build_pack(out_path)
        verify_pack(out_path)


if __name__ == "__main__":
    main()
