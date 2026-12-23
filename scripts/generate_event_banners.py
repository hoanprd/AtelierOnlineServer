#!/usr/bin/env python3
"""
Generates crisp JP event banners (512x128 PNG) into config/banners/ from EventSchedule.csv.
Served by AOPrivateServer GET /banners/{fileName} for native UIBanner.Regist(http://...).

Portable: accepts --font, --schedule, --out-dir, or searches repo/appsettings.Local.json/Windows fonts.
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import json
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_SCHEDULE = REPO_ROOT / "config" / "table" / "EventSchedule.csv"
DEFAULT_OUT_DIR = REPO_ROOT / "config" / "banners"

PALETTES = {
    "Permanent": ((34, 82, 118), (64, 146, 178), (242, 224, 162)),
    "Featured": ((118, 42, 92), (192, 86, 134), (255, 232, 178)),
    "Seasonal": ((62, 92, 54), (124, 168, 86), (255, 238, 170)),
    "Collab": ((92, 54, 128), (156, 98, 204), (255, 226, 152)),
    "Rerun": ((72, 74, 86), (118, 124, 140), (220, 226, 236)),
    "Advent": ((128, 28, 24), (208, 72, 42), (255, 222, 132)),
    "MirrorStory": ((48, 32, 88), (116, 68, 168), (228, 198, 255)),
}

KIND_BADGE = {
    "Permanent": "常設イベント",
    "Featured": "注目イベント",
    "Seasonal": "期間限定",
    "Collab": "コラボ",
    "Rerun": "復刻イベント",
    "Advent": "降臨バトル",
    "MirrorStory": "鏡界戦線",
}


def resolve_font_path(explicit: Path | None) -> Path | None:
    if explicit and explicit.exists():
        return explicit
    # Check optional local config for AssetRipper font hint (no hardcoded repo path required)
    local_cfg = REPO_ROOT / "src" / "AOPrivateServer" / "appsettings.Local.json"
    if local_cfg.exists():
        try:
            data = json.loads(local_cfg.read_text(encoding="utf-8-sig"))
            ao_sec = data.get("AOServer", {})
            font_cfg = ao_sec.get("BannerFontPath")
            if font_cfg and Path(font_cfg).exists():
                return Path(font_cfg)
            asset_cache = ao_sec.get("AssetCacheDir", "")
            if asset_cache:
                cand_root = Path(asset_cache).parent.parent.parent
                for sub in (
                    "AssetRipperExportFinal/ExportedProject/Assets/Font/FOT-CHIAROSTD-B.otf",
                    "AssetRipperExportFinal/ExportedProject/Assets/Font/FOT-CHIAROSTD-B_0.otf",
                ):
                    p = cand_root / sub
                    if p.exists():
                        return p
        except Exception:
            pass
    for win_font in (
        Path(r"C:\Windows\Fonts\meiryob.ttc"),
        Path(r"C:\Windows\Fonts\YuGothB.ttc"),
        Path(r"C:\Windows\Fonts\NotoSansJP-VF.ttf"),
        Path(r"C:\Windows\Fonts\msgothic.ttc"),
        Path("/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc"),
        Path("/usr/share/fonts/truetype/noto/NotoSansCJK-Bold.ttc"),
    ):
        if win_font.exists():
            return win_font
    return None


def make_gradient(width: int, height: int, c1: tuple[int, int, int], c2: tuple[int, int, int]) -> Image.Image:
    img = Image.new("RGBA", (width, height))
    px = img.load()
    for y in range(height):
        ty = y / max(1, height - 1)
        for x in range(width):
            tx = x / max(1, width - 1)
            t = 0.65 * tx + 0.35 * ty
            r = int(c1[0] + (c2[0] - c1[0]) * t)
            g = int(c1[1] + (c2[1] - c1[1]) * t)
            b = int(c1[2] + (c2[2] - c1[2]) * t)
            px[x, y] = (r, g, b, 255)
    return img


def render_banner(
    out_path: Path,
    title: str,
    badge: str,
    subtitle: str,
    kind: str,
    event_id: int,
    font_path: Path | None,
) -> None:
    w, h = 512, 128
    c1, c2, accent = PALETTES.get(kind, PALETTES["Featured"])
    # Subtle deterministic hue shift per event_id so adjacent banners look distinct
    digest = hashlib.md5(f"{event_id}:{kind}".encode("utf-8")).digest()
    shift = lambda v, d: max(0, min(255, v + (d - 128) // 10))
    c1s = (shift(c1[0], digest[0]), shift(c1[1], digest[1]), shift(c1[2], digest[2]))
    c2s = (shift(c2[0], digest[3]), shift(c2[1], digest[4]), shift(c2[2], digest[5]))

    img = make_gradient(w, h, c1s, c2s)
    draw = ImageDraw.Draw(img, "RGBA")

    # Decorative Atelier diamond motif on right
    cx, cy = 446, 64
    for r, alpha in ((56, 36), (40, 52), (24, 72)):
        pts = [(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)]
        draw.polygon(pts, fill=(accent[0], accent[1], accent[2], alpha))
    draw.ellipse((cx - 10, cy - 10, cx + 10, cy + 10), fill=(255, 255, 255, 190))

    # Crisp double border frame (OG parchment-gold aesthetic)
    draw.rounded_rectangle((2, 2, w - 3, h - 3), radius=10, outline=(accent[0], accent[1], accent[2], 235), width=3)
    draw.rounded_rectangle((8, 8, w - 9, h - 9), radius=7, outline=(255, 255, 255, 110), width=1)

    # Subtle dark scrim behind text for crisp readability
    draw.rounded_rectangle((14, 14, 412, h - 14), radius=6, fill=(10, 10, 18, 92))

    # Fonts
    if font_path:
        f_badge = ImageFont.truetype(str(font_path), 16)
        f_title = ImageFont.truetype(str(font_path), 28 if len(title) <= 13 else (23 if len(title) <= 17 else 19))
        f_sub = ImageFont.truetype(str(font_path), 14)
    else:
        f_badge = f_title = f_sub = ImageFont.load_default()

    # Badge pill
    draw.rounded_rectangle((24, 22, 24 + max(108, len(badge) * 18 + 16), 46), radius=5, fill=(accent[0], accent[1], accent[2], 235))
    draw.text((34, 24), badge, font=f_badge, fill=(32, 20, 14, 255))

    # Main title with drop shadow
    tx, ty = 26, 54
    draw.text((tx + 2, ty + 2), title, font=f_title, fill=(0, 0, 0, 190))
    draw.text((tx, ty), title, font=f_title, fill=(255, 250, 236, 255))

    # Subtitle
    if subtitle:
        draw.text((28, 92), subtitle, font=f_sub, fill=(235, 226, 205, 230))

    img.convert("RGB").save(out_path, format="PNG", optimize=True)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--schedule", type=Path, default=DEFAULT_SCHEDULE)
    parser.add_argument("--out-dir", type=Path, default=DEFAULT_OUT_DIR)
    parser.add_argument("--font", type=Path, default=None)
    args = parser.parse_args()

    args.out_dir.mkdir(parents=True, exist_ok=True)
    font_path = resolve_font_path(args.font)
    print(f"Using font: {font_path or '(PIL default)'}")

    generated = 0
    with args.schedule.open("r", encoding="utf-8-sig", newline="") as f:
        reader = csv.reader(f)
        headers = next(reader)
        _vi = next(reader)
        idx = {h: i for i, h in enumerate(headers)}
        for row in reader:
            if not row or row[0].strip().startswith(("//", "#")):
                continue
            ev_id = int(row[idx["EventID"]])
            name = row[idx["Name"]].strip()
            kind = row[idx["Kind"]].strip() or "Featured"
            banner_file = row[idx["BannerFile"]].strip() or f"banner_ev_{ev_id}.png"
            badge = KIND_BADGE.get(kind, "イベント")
            sub = f"EVENT #{ev_id}" if kind != "Advent" else "降臨バトル・エリア90"
            if ev_id == 14:
                sub = "花の妖精郷・ラジアータ＆リコリス"
            elif ev_id == 68:
                sub = "トレジャーイベント・秘湯巡り"
            elif ev_id == 29:
                sub = "ライザコラボ・秘密基地"
            elif ev_id == 55:
                sub = "万華鏡探訪録"
            elif ev_id == 41:
                sub = "ランキング戦・腕試し"
            render_banner(args.out_dir / banner_file, name, badge, sub, kind, ev_id, font_path)
            generated += 1

    # Fallback default banner
    render_banner(
        args.out_dir / "banner_ev_default.png",
        "アカデミーイベント開催中！",
        "イベント",
        "アトリエオンライン",
        "Featured",
        0,
        font_path,
    )
    print(f"Generated {generated + 1} event banner PNGs -> {args.out_dir}")


if __name__ == "__main__":
    main()
