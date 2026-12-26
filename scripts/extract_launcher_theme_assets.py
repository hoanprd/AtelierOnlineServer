#!/usr/bin/env python3
"""
Dev-time asset extractor for the AOOfflineServer WinForms Launcher HD Theme (B1 + M1).
Crops official OG Atelier Online JP v3.15.3 Season 2 Title assets into compact, crisp
embedded resources under src/AOPrivateServer.Launcher/Assets/Theme/ (zero runtime disk paths!).

Sources (read-only):
  - Title_BG.png (1024x1024) from AssetRipperExportFinal
  - 03_Title.png (2048x2048) using exact top-left rects from 03_Title.prefab
  - icon_chara_all_9999_00.png (Blue Puni mascot) from atelier_online_data_unpack
"""

from __future__ import annotations

import argparse
import json
import os
from pathlib import Path

from PIL import Image

REPO_ROOT = Path(__file__).resolve().parent.parent
OUT_DIR = REPO_ROOT / "src" / "AOPrivateServer.Launcher" / "Assets" / "Theme"
LOCAL_APPSETTINGS = REPO_ROOT / "src" / "AOPrivateServer" / "appsettings.Local.json"


def _load_local_cfg() -> dict[str, str]:
    if not LOCAL_APPSETTINGS.exists():
        return {}
    try:
        data = json.loads(LOCAL_APPSETTINGS.read_text(encoding="utf-8-sig"))
        section = data.get("AOServer", {})
        return section if isinstance(section, dict) else {}
    except (OSError, json.JSONDecodeError):
        return {}


def _resolve_defaults() -> tuple[Path | None, Path | None]:
    cfg = _load_local_cfg()
    ripper_raw = os.environ.get("AO_ASSETRIPPER_TEX_DIR") or cfg.get("AssetRipperTexDir")
    unpack_raw = os.environ.get("AO_UNPACK_IMG_DIR") or cfg.get("UnpackImgDir")
    if not unpack_raw and cfg.get("MasterDataDir"):
        # Derive <atelier_online_data_unpack>/public/img from .../public/jp/export/master when present
        master_path = Path(cfg["MasterDataDir"])
        if master_path.parts[-3:] == ("jp", "export", "master"):
            candidate = master_path.parents[2] / "img"
            if candidate.exists():
                unpack_raw = str(candidate)
    return (
        Path(ripper_raw) if ripper_raw else None,
        Path(unpack_raw) if unpack_raw else None,
    )

# Exact top-left rects from 03_Title.prefab (2048x2048 atlas)
ATLAS_SPRITES: dict[str, tuple[int, int, int, int, int]] = {
    # name: (x, y, width, height, max_dim)
    "title_logo.png": (0, 25, 481, 246, 481),
    "chara_01_duo.png": (0, 272, 849, 400, 620),
    "chara_02_female.png": (1498, 875, 440, 408, 420),
    "chara_03_male.png": (1038, 201, 565, 463, 460),
    "chara_04_goddess.png": (1125, 1345, 860, 703, 560),
    "chara_05_rose.png": (1038, 665, 459, 618, 480),
    "fx_fairies_back.png": (0, 673, 1037, 610, 640),
    "fx_butterflies.png": (850, 495, 97, 177, 177),
    "fx_fairies_front.png": (0, 1284, 1124, 764, 680),
}


def resize_max(img: Image.Image, max_dim: int) -> Image.Image:
    w, h = img.size
    if max(w, h) <= max_dim:
        return img
    scale = max_dim / float(max(w, h))
    return img.resize((max(1, round(w * scale)), max(1, round(h * scale))), Image.Resampling.LANCZOS)


def main() -> None:
    default_ripper, default_unpack = _resolve_defaults()
    ap = argparse.ArgumentParser(
        description="Extract official OG JP v3.15.3 title assets into embedded Launcher theme resources."
    )
    ap.add_argument(
        "--ripper-tex",
        type=Path,
        default=default_ripper,
        help="Path to AssetRipperExportFinal .../Assets/Texture2D (or set AO_ASSETRIPPER_TEX_DIR)",
    )
    ap.add_argument(
        "--unpack-img",
        type=Path,
        default=default_unpack,
        help="Path to atelier_online_data_unpack/public/img (or set AO_UNPACK_IMG_DIR)",
    )
    ap.add_argument("--out", type=Path, default=OUT_DIR)
    args = ap.parse_args()

    if args.ripper_tex is None or args.unpack_img is None:
        ap.error(
            "Missing --ripper-tex and/or --unpack-img. Pass them via CLI, set "
            "AO_ASSETRIPPER_TEX_DIR / AO_UNPACK_IMG_DIR, or configure appsettings.Local.json."
        )

    out_dir: Path = args.out
    out_dir.mkdir(parents=True, exist_ok=True)

    # 1. Title_BG.png -> landscape 1280x720 high-quality JPEG
    bg_src = args.ripper_tex / "Title_BG.png"
    if not bg_src.exists():
        raise FileNotFoundError(f"Missing Title_BG.png: {bg_src}")
    bg = Image.open(bg_src).convert("RGB")
    bw, bh = bg.size
    target_w, target_h = 1280, 720
    crop_h = round(bw * target_h / target_w)
    # Keep upper-middle framing matching S2_Title_Screen.png (pocket watch + castle + flowers)
    top_y = max(0, min(bh - crop_h, round((bh - crop_h) * 0.22)))
    bg_crop = bg.crop((0, top_y, bw, top_y + crop_h)).resize((target_w, target_h), Image.Resampling.LANCZOS)
    bg_out = out_dir / "title_bg.jpg"
    bg_crop.save(bg_out, "JPEG", quality=92, optimize=True)
    print(f"[OK] {bg_out.name:24s} {bg_crop.size}  {bg_out.stat().st_size:>9,} B")

    # 2. 03_Title.png -> individual cropped RGBA layers
    atlas_src = args.ripper_tex / "03_Title.png"
    if not atlas_src.exists():
        raise FileNotFoundError(f"Missing 03_Title.png: {atlas_src}")
    atlas = Image.open(atlas_src).convert("RGBA")
    for name, (x, y, w, h, max_dim) in ATLAS_SPRITES.items():
        crop = atlas.crop((x, y, x + w, y + h))
        resized = resize_max(crop, max_dim)
        out_p = out_dir / name
        resized.save(out_p, "PNG", optimize=True)
        print(f"[OK] {name:24s} {resized.size}  {out_p.stat().st_size:>9,} B")

    # 3. Blue Puni mascot (icon_chara_all_9999_00.png) -> trim whitespace & resize to 112px height
    puni_src = args.unpack_img / "icon_chara" / "Texture2D" / "icon_chara_all_9999_00.png"
    if not puni_src.exists():
        raise FileNotFoundError(f"Missing Blue Puni icon: {puni_src}")
    puni = Image.open(puni_src).convert("RGBA")
    bbox = puni.getbbox()
    if bbox:
        puni = puni.crop(bbox)
    puni_small = resize_max(puni, 112)
    puni_out = out_dir / "puni_mascot.png"
    puni_small.save(puni_out, "PNG", optimize=True)
    print(f"[OK] {puni_out.name:24s} {puni_small.size}  {puni_out.stat().st_size:>9,} B")

    total = sum(p.stat().st_size for p in out_dir.iterdir() if p.is_file())
    print(f"\n[DONE] Embedded theme assets total: {total / (1024 * 1024):.2f} MB in {out_dir}")


if __name__ == "__main__":
    main()
