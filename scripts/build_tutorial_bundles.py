#!/usr/bin/env python3
r"""
Repacks missing Atelier Online JP v3.15.3 UnityFS (LZ4) AssetBundles needed for the
complete Tutorial (Parts 1-7) & Chapter 1 experience into CustomBundles/, WITHOUT
modifying the original files/Caches directory.

Sources (resolved portably via scripts/_ao_paths.py — CLI, AO_* env vars, or appsettings.Local.json):
  - Templates: <JpDataRoot>/jp.nhnpa.SJAO/files/Caches
  - ADV JSONs: <UnpackRoot>/public/jp/export/adv/*.json
  - SpawnList: <UnpackRoot>/public/jp/export/SpawnList/SpawnList_99_001.txt
  - Textures : <RebuildRoot>/Assets/Resources/tutorial/**/*.png (+ banner_gacha_tutorial_l.png)
  - Manifest : CustomBundles/version_list_base.json (or passed path)

Outputs:
  - <RepoRoot>/CustomBundles/<md5(relPath + ".dat")>
  - <RepoRoot>/CustomBundles/custom_manifest.json
"""

from __future__ import annotations

import argparse
import copy
import hashlib
import json
import os
import re
import struct
import subprocess
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import imageio_ffmpeg
from PIL import Image
import UnityPy
from UnityPy.enums import ClassIDType
from UnityPy.files.ObjectReader import ObjectReader
from UnityPy.files.SerializedFile import LocalSerializedObjectIdentifier, SerializedType
from UnityPy.helpers.Tpk import get_typetree_node
from UnityPy.helpers.TypeTreeHelper import TypeTreeNode, write_typetree
from UnityPy.streams import EndianBinaryReader, EndianBinaryWriter


from _ao_paths import (
    get_asset_cache_dir,
    get_assetripper_root,
    get_assetstudio_root,
    get_en_obb_assets_dir,
    get_master_data_dir,
    get_rebuild_root,
    get_unpack_root,
)

REPO_ROOT = Path(__file__).resolve().parent.parent
_UNPACK_ROOT = get_unpack_root()
_REBUILD_ROOT = get_rebuild_root()
DEFAULT_CACHE_DIR = get_asset_cache_dir()
DEFAULT_ADV_DIR = _UNPACK_ROOT / "public" / "jp" / "export" / "adv"
DEFAULT_ADV_EN_DIR = _UNPACK_ROOT / "public" / "en" / "export" / "adv"
DEFAULT_ADV_TW_DIR = _UNPACK_ROOT / "public" / "tw" / "export" / "adv"
DEFAULT_MUSICS_DIR = _UNPACK_ROOT / "public" / "audios" / "musics"
DEFAULT_VOICES_DIR = _UNPACK_ROOT / "public" / "audios" / "voices"
DEFAULT_MASTER_QUEST_JSON = get_master_data_dir() / "quest.json"
DEFAULT_SPAWN_99 = _UNPACK_ROOT / "public" / "jp" / "export" / "SpawnList" / "SpawnList_99_001.txt"
DEFAULT_TUTORIAL_IMG_DIR = _REBUILD_ROOT / "Assets" / "Resources" / "tutorial"
DEFAULT_BG_TEXTURE_DIR = _UNPACK_ROOT / "public" / "img" / "bg_texture"
DEFAULT_STILL_TEXTURE_DIR = _UNPACK_ROOT / "public" / "img" / "still_texture"
DEFAULT_FIELD_TITLE_DIR = _UNPACK_ROOT / "public" / "img" / "field_title" / "Texture2D"
DEFAULT_MAP_TOWN_DIR = _UNPACK_ROOT / "public" / "img" / "map_town" / "Texture2D"
DEFAULT_GACHA_BANNER_PNG = _REBUILD_ROOT / "Assets" / "Resources" / "AssetBundles" / "ui" / "banner" / "banner_gacha_tutorial_l.png"
DEFAULT_CHARA_ICON_DIR = _UNPACK_ROOT / "public" / "img" / "icon_chara" / "Texture2D"
DEFAULT_ASSETSTUDIO_TEX_DIR = get_assetstudio_root() / "Texture2D"
DEFAULT_ASSETRIPPER_TEX_DIR = get_assetripper_root() / "ExportedProject" / "Assets" / "Texture2D"
DEFAULT_UNPACK_IMG_DIR = _UNPACK_ROOT / "public" / "img"
DEFAULT_OUT_DIR = REPO_ROOT / "CustomBundles"
REPO_BASE_VERSION_LIST = DEFAULT_OUT_DIR / "version_list_base.json"
DEFAULT_VERSION_LIST = REPO_BASE_VERSION_LIST

VALID_ONLY_GROUPS = (
    "chara_icon",
    "adv",
    "texture",
    "still",
    "field_title",
    "spawn99",
    "map99",
    "spawn01",
    "spawnlist_jp",
    "map01",
    "townmap01",
    "townmap",
    "fx",
    "voice",
    "bgm",
    "icon",
    "mirror_clone",
)


def resolve_version_list(explicit_path: Path, out_dir: Path) -> Path:
    candidates = [
        explicit_path,
        out_dir / "version_list_base.json",
        REPO_BASE_VERSION_LIST,
        DEFAULT_VERSION_LIST,
    ]
    for p in candidates:
        if p.exists():
            return p
    raise FileNotFoundError(
        "version_list.json not found. Checked: " + ", ".join(str(c) for c in candidates)
    )


def md5_hex(data: bytes | str) -> str:
    if isinstance(data, str):
        data = data.encode("utf-8")
    return hashlib.md5(data).hexdigest()


def rename_single_cab(env: UnityPy.Environment, bundle_rel_lower: str) -> None:
    """Give a cloned bundle a unique CAB-<md5> serialized file name to avoid Unity CAB collisions."""
    keys = list(env.file.files.keys())
    if not keys:
        return
    old_cab = keys[0]
    new_cab = "CAB-" + md5_hex(bundle_rel_lower)
    if old_cab != new_cab:
        sf = env.file.files.pop(old_cab)
        sf.name = new_cab
        env.file.files[new_cab] = sf


def _find_chara_icon_available(cache_dir: Path, out_dir: Path, chara_id: int, feel: int) -> bool:
    rel = f"Icon/Chara/icon_chara_all/icon_chara_all_{chara_id:04d}_{feel:02d}.dat"
    name = md5_hex(rel)
    if (cache_dir / name).exists() or (out_dir / name).exists():
        return True
    rel2 = f"Icon/Chara/icon_chara_all/icon_chara_all_{chara_id:04d}_00.dat"
    name2 = md5_hex(rel2)
    return (cache_dir / name2).exists() or (out_dir / name2).exists()


def build_adv_bundles(
    cache_dir: Path,
    adv_dir: Path,
    out_dir: Path,
    vl_adv_paths: list[str],
    manifest: dict[str, dict],
    adv_en_dir: Path = DEFAULT_ADV_EN_DIR,
    adv_tw_dir: Path = DEFAULT_ADV_TW_DIR,
) -> int:
    tpl_path = cache_dir / md5_hex("ADV/mq_28_010.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing ADV template bundle: {tpl_path}")
    tpl_bytes = tpl_path.read_bytes()

    unpack_map = {p.stem.lower(): p for p in adv_dir.glob("*.json")}
    en_map = {p.stem.lower(): p for p in adv_en_dir.glob("*.json")} if adv_en_dir.exists() else {}
    tw_map = {p.stem.lower(): p for p in adv_tw_dir.glob("*.json")} if adv_tw_dir.exists() else {}
    built = 0
    portrait_backfills = 0

    for vl_path in vl_adv_paths:
        # e.g. "ADV/mq_01_020"
        rel_dat = f"{vl_path}.dat"
        out_name = md5_hex(rel_dat)
        if (cache_dir / out_name).exists():
            continue

        stem_low = vl_path.split("/", 1)[1].lower()
        src_json = unpack_map.get(stem_low)
        if src_json is None:
            continue

        src = json.loads(src_json.read_text(encoding="utf-8"))
        orders = src.get("vOrderList", [])
        if stem_low == "mq_01_040":
            # MapArea_99_001 uses MapArea_01_001's baked NavMesh which stops at the gate (z=3.19).
            # Joneswort spawns behind the gate (z=5.5) and walks to z=2.77; pass bWait=1, bUseAgent=0
            # (matching OG MQ_01_050/060) so ADVMoveObj uses eSimpleMove instead of NavMeshAgent.
            for o in orders:
                if o.get("eOrder") == 60 and len(o.get("vsParam", [])) == 5:
                    o["vsParam"] = o["vsParam"] + ["1", "0"]
        elif orders and orders[-1].get("eOrder") == 85:
            # ADV_ScriptEnemyEffect (eOrder=85) starts System_EffectManager.LoadAsset async coroutine.
            # When eOrder=85 is the last order (e.g. MQ_01_055 Wolf aura fx_aura_0001), ADV_ADVManager.SetEnd()
            # runs on the next frame and calls AssetBundleManager.Unload(needAsset, force=true) before
            # LoadAsset wakes up to call InstantiatePrefab, removing fx_aura_0001 from cacheMap and leaving
            # auraGO empty forever on fast LZ4/SSD loads. Append a brief non-skippable eWAIT (eOrder=3, 0.35s, skip=0)
            # so LoadAsset finishes instantiating Fx_Aura_0001 before SetEnd() unloads the bundle reference.
            orders = list(orders) + [{"eOrder": 3, "vsParam": ["0.35", "0"]}]

        # Backfill missing JP standing portrait IDs on eOrder=18 lines where EN/TW specify a character ID
        # (e.g. GachaADV_010 Silver Birch 2002 / Popy 3007, QuestADV_010/020 Bergamot 1002), preserving 100% JP text & voices.
        ref_orders = None
        for rmap in (en_map, tw_map):
            rp = rmap.get(stem_low)
            if rp is not None:
                try:
                    ref_orders = json.loads(rp.read_text(encoding="utf-8")).get("vOrderList", [])
                    break
                except Exception:
                    pass
        if ref_orders:
            for idx, o in enumerate(orders):
                if o.get("eOrder") != 18:
                    continue
                vp = o.get("vsParam", [])
                if not vp or vp[0] != "" or idx >= len(ref_orders):
                    continue
                ro = ref_orders[idx]
                rvp = ro.get("vsParam", []) if ro.get("eOrder") == 18 else []
                if rvp and rvp[0].isdigit():
                    cid = int(rvp[0])
                    feel = int(vp[3]) if len(vp) > 3 and vp[3].isdigit() else (int(rvp[3]) if len(rvp) > 3 and rvp[3].isdigit() else 0)
                    if _find_chara_icon_available(cache_dir, out_dir, cid, feel):
                        vp[0] = rvp[0]
                        if len(vp) > 3 and vp[3] == "" and len(rvp) > 3 and rvp[3].isdigit():
                            vp[3] = rvp[3]
                        portrait_backfills += 1

        env = UnityPy.load(tpl_bytes)

        lower_dat = rel_dat.lower()
        asset_container = f"assets/assetbundles/{vl_path.lower()}.asset"

        for obj in env.objects:
            if obj.type.name == "MonoBehaviour":
                tree = obj.read_typetree()
                tree["m_Name"] = src.get("m_Name", src_json.stem)
                tree["vOrderList"] = orders
                obj.save_typetree(tree)
            elif obj.type.name == "AssetBundle":
                tree = obj.read_typetree()
                tree["m_Name"] = lower_dat
                tree["m_AssetBundleName"] = lower_dat
                tree["m_Container"] = [[asset_container, pair[1]] for pair in tree["m_Container"]]
                obj.save_typetree(tree)

        rename_single_cab(env, lower_dat)
        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)

        manifest[vl_path] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }
        built += 1

    print(f"  ADV portrait backfills applied: {portrait_backfills}")
    return built


def build_texture_bundles(
    cache_dir: Path,
    img_dir: Path,
    bg_texture_dir: Path,
    gacha_banner_png: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> int:
    tpl_path = cache_dir / md5_hex("Banner/01_Home/banner_home_call_00001.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing Texture2D template bundle: {tpl_path}")
    tpl_bytes = tpl_path.read_bytes()

    items: list[tuple[str, Path]] = []
    for png in sorted(img_dir.rglob("*.png")):
        stem_low = png.stem.lower()
        vl_key = f"tutorial/_texture/{stem_low}"
        vl_path = vl_all_paths.get(vl_key, f"Tutorial/_Texture/{stem_low}")
        items.append((vl_path, png))

    if bg_texture_dir.exists():
        for png in sorted(bg_texture_dir.glob("BG_Texture_*.png")):
            suffix = png.stem.replace("BG_Texture_", "").lower()
            vl_key = f"adv/adv_texture/adv_bg_texture_{suffix}"
            vl_path = vl_all_paths.get(vl_key, f"ADV/ADV_Texture/adv_bg_texture_{suffix}")
            items.append((vl_path, png))

    if gacha_banner_png.exists():
        vl_key = "banner/02_gacha/banner_gacha_event_tutorial"
        vl_path = vl_all_paths.get(vl_key, "Banner/02_Gacha/banner_gacha_event_tutorial")
        items.append((vl_path, gacha_banner_png))

    built = 0
    for vl_path, png_path in items:
        rel_dat = f"{vl_path}.dat"
        out_name = md5_hex(rel_dat)
        if (cache_dir / out_name).exists():
            continue

        lower_dat = rel_dat.lower()
        asset_container = f"assets/assetbundles/{vl_path.lower()}.png"
        tex_name = vl_path.rsplit("/", 1)[-1]

        env = UnityPy.load(tpl_bytes)
        img = Image.open(png_path).convert("RGBA")

        for obj in env.objects:
            if obj.type.name == "Texture2D":
                d = obj.read()
                d.m_Name = tex_name
                d.image = img
                d.save()
            elif obj.type.name == "AssetBundle":
                tree = obj.read_typetree()
                tree["m_Name"] = lower_dat
                tree["m_AssetBundleName"] = lower_dat
                tree["m_Container"] = [[asset_container, pair[1]] for pair in tree["m_Container"]]
                obj.save_typetree(tree)

        rename_single_cab(env, lower_dat)
        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)

        manifest[vl_path] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }
        built += 1

    return built


def _pack_single_texture2d(job: tuple[str, Path, bytes, Path, str]) -> tuple[str, dict]:
    vl_path, png_path, tpl_bytes, out_dir, tex_name = job
    rel_dat = f"{vl_path}.dat"
    out_name = md5_hex(rel_dat)
    lower_dat = rel_dat.lower()
    asset_container = f"assets/assetbundles/{vl_path.lower()}.png"

    env = UnityPy.load(tpl_bytes)
    img = Image.open(png_path).convert("RGBA")

    for obj in env.objects:
        if obj.type.name == "Texture2D":
            d = obj.read()
            d.m_Name = tex_name
            d.image = img
            d.save()
        elif obj.type.name == "AssetBundle":
            tree = obj.read_typetree()
            tree["m_Name"] = lower_dat
            tree["m_AssetBundleName"] = lower_dat
            tree["m_Container"] = [[asset_container, pair[1]] for pair in tree["m_Container"]]
            obj.save_typetree(tree)

    rename_single_cab(env, lower_dat)
    out_bytes = env.file.save(packer="lz4")
    (out_dir / out_name).write_bytes(out_bytes)
    return vl_path, {
        "md5File": out_name,
        "contentHash": md5_hex(out_bytes),
        "size": len(out_bytes),
        "timing": 0,
        "required": 0,
    }


def build_still_texture_bundles(
    cache_dir: Path,
    still_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> int:
    tpl_path = cache_dir / md5_hex("Banner/01_Home/banner_home_call_00001.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing Texture2D template bundle: {tpl_path}")
    if not still_dir.exists():
        return 0
    tpl_bytes = tpl_path.read_bytes()

    jobs: list[tuple[str, Path, bytes, Path, str]] = []
    for png in sorted(still_dir.glob("Still_Texture_*.png")):
        suffix = png.stem.replace("Still_Texture_", "").lower()
        vl_key = f"adv/adv_still_texture/adv_still_texture_{suffix}"
        vl_path = vl_all_paths.get(vl_key, f"ADV/ADV_Still_Texture/adv_still_texture_{suffix}")
        out_name = md5_hex(f"{vl_path}.dat")
        if (cache_dir / out_name).exists():
            continue
        tex_name = vl_path.rsplit("/", 1)[-1]
        jobs.append((vl_path, png, tpl_bytes, out_dir, tex_name))

    if not jobs:
        return 0

    with ThreadPoolExecutor(max_workers=8) as ex:
        results = list(ex.map(_pack_single_texture2d, jobs))

    for vl_path, entry in results:
        manifest[vl_path] = entry
    return len(results)


def build_chara_icon_bundles(
    cache_dir: Path,
    chara_icon_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> int:
    tpl_path = cache_dir / md5_hex("Icon/Chara/icon_chara_all/icon_chara_all_1002_00.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing CharaIcon template bundle: {tpl_path}")
    if not chara_icon_dir.exists():
        return 0
    tpl_bytes = tpl_path.read_bytes()

    jobs: list[tuple[str, Path, bytes, Path, str]] = []
    for png in sorted(chara_icon_dir.glob("*.png")):
        stem = png.stem
        if stem.startswith("icon_chara_all_"):
            default_vl = f"Icon/Chara/icon_chara_all/{stem}"
        elif stem.startswith("icon_chara_bustup_"):
            default_vl = f"Icon/Chara/icon_bustup/{stem}"
        elif stem.startswith("icon_chara_face_"):
            default_vl = f"Icon/Chara/{stem}"
        else:
            continue

        vl_path = vl_all_paths.get(default_vl.lower(), default_vl)
        out_name = md5_hex(f"{vl_path}.dat")
        if (cache_dir / out_name).exists():
            continue
        jobs.append((vl_path, png, tpl_bytes, out_dir, stem))

    if not jobs:
        return 0

    with ThreadPoolExecutor(max_workers=8) as ex:
        results = list(ex.map(_pack_single_texture2d, jobs))

    for vl_path, entry in results:
        manifest[vl_path] = entry
    return len(results)


def _compose_academy_field_title_atlas(src_00: Image.Image, tpl_01: Image.Image) -> tuple[Image.Image, list[dict]]:
    """Builds the 00_Field_Title atlas preserving OG Premultiplied-Alpha (PMA) art layers
    directly inside the 1024x1024 sheet and returning exact UIAtlas mSprites coordinates.
      - area_name_base3: (2, 2, 13, 3) copied from 01_Field_Title (crisp horizontal divider line)
      - Test           : (24, 2, 32, 32) solid white (opaque Black fade sprite)
      - Field_Tex_04   : (500, 12, 160, 96) clean starburst flare centered on star peak
      - Field_Tex_01   : (2, 162, 493, 320) Sky + distant mountain horizon (alpha=255)
      - Field_Tex_05   : (502, 206, 164, 105) Swirling spiral ring clouds around central spire
      - Field_Tex_03   : (502, 311, 493, 173) Cumulus clouds + wispy contrails behind castle
      - Field_Tex_02   : (0, 485, 1024, 539) Full wide 4-spire Academy castle
    """
    src = src_00.convert("RGBA")
    atlas = src.copy()
    tpl = tpl_01.convert("RGBA")

    # Ensure top transparent margin (y < 114) is cleared cleanly before writing small UI helper sprites
    blank = Image.new("RGBA", (1024, 114), (0, 0, 0, 0))
    atlas.paste(blank, (0, 0))

    # Copy area_name_base3 (13x3) from template and paint solid opaque white Test (32x32)
    atlas.paste(tpl.crop((0, 67, 13, 70)), (2, 2))
    atlas.paste(Image.new("RGBA", (32, 32), (255, 255, 255, 255)), (24, 2))

    # Ensure Sky+Mtn (2..495, 162..482) has full opacity alpha=255
    sky = atlas.crop((2, 162, 495, 482))
    r, g, b, _ = sky.split()
    atlas.paste(Image.merge("RGBA", (r, g, b, Image.new("L", sky.size, 255))), (2, 162))

    # Feather the leftmost 6px of Clouds (502..508, 311..484) softly (PMA-preserving RGB*t) so left wisps never hard-clip
    apx = atlas.load()
    for x in range(502, 508):
        t = (x - 501) / 7.0
        for y in range(311, 484):
            cr, cg, cb, ca = apx[x, y]
            if ca > 0:
                apx[x, y] = (int(cr * t), int(cg * t), int(cb * t), int(ca * t))

    # Extract clean starburst flare (502..671, 116..196) excluding spiral clouds below y=205,
    # find exact brightest star center, and center it inside (500, 12, 160, 96) so pivot=Center hits (0,0)!
    flare_raw = src.crop((502, 116, 671, 196))
    fpx = flare_raw.load()
    best_lum, best_xy = -1, (flare_raw.width // 2, flare_raw.height // 2)
    for fy in range(flare_raw.height):
        for fx in range(flare_raw.width):
            fr, fg, fb, fa = fpx[fx, fy]
            lum = fr + fg + fb + fa
            if lum > best_lum:
                best_lum = lum
                best_xy = (fx, fy)
    star_box = Image.new("RGBA", (160, 96), (0, 0, 0, 0))
    paste_x = 80 - best_xy[0]
    paste_y = 48 - best_xy[1]
    star_box.paste(flare_raw, (paste_x, paste_y))
    atlas.paste(star_box, (500, 12))

    def mk_sp(name: str, x: int, y: int, w: int, h: int) -> dict:
        return {
            "name": name,
            "x": x,
            "y": y,
            "width": w,
            "height": h,
            "borderLeft": 0,
            "borderRight": 0,
            "borderTop": 0,
            "borderBottom": 0,
            "paddingLeft": 0,
            "paddingRight": 0,
            "paddingTop": 0,
            "paddingBottom": 0,
        }

    sprites = [
        mk_sp("area_name_base3", 2, 2, 13, 3),
        mk_sp("Field_Tex_01", 2, 162, 493, 320),
        mk_sp("Field_Tex_02", 0, 485, 1024, 539),
        mk_sp("Field_Tex_03", 502, 311, 493, 173),
        mk_sp("Field_Tex_04", 500, 12, 160, 96),
        mk_sp("Field_Tex_05", 502, 206, 164, 105),
        mk_sp("Test", 24, 2, 32, 32),
    ]
    return atlas, sprites


def _configure_academy_field_title_scene(env: UnityPy.Environment, sprites: list[dict]) -> list[int]:
    """Rewires cloned 01_field_title.dat into true OG 00_Field_Title hierarchy (NGUI 1136x640):
      - Renames 01_Field_Tex -> 00_Field_Tex (matching 01_Field_Title clip's 00_Field_Tex curves)
      - Layers: Depth 0 Sky+Mtn -> Depth 1 Clouds -> Depth 2 Wide 4-Spire Castle -> Depth 3 Spiral Clouds -> Depth 4 Spire Flares
      - Adds cloned Field_Tex_05 (swirling spiral ring clouds around central spire) & wires AssetBundle m_PreloadTable
      - Disables Base dark box behind title text & Albus pollen Efc so text sits cleanly like OG EN
      - Tunes sizes/positions precisely for NGUI 1136x640 matching OG EN Chapter1_Tutorial_part1 (1:10) framing.
    """
    GO_TXT_ROOT = 2661256869221688803
    GO_ANIM_ROOT = -6098980531220997942
    GO_TEX_CONTAINER = 2869436907319769763  # was 01_Field_Tex -> rename to 00_Field_Tex
    GO_SKY = 1763602563201640840            # Field_Tex_01
    GO_CASTLE = 4551291291345053304         # Field_Tex_02
    GO_CLOUDS = 7216084956509574629         # Field_Tex_03
    GO_FLARE_MAIN = 4510374447743018739     # Child Flare 1 -> central spire tip
    GO_FLARE_SUB = -7116621321350670426     # Child Flare 2 -> right-wing rose-window spire
    GO_BLACK = 8481088061576664476
    GO_TEXT_BASE_DARK = 8750779502426219981 # Translucent dark panel under title text (disabled per OG)
    GO_POLLEN_EFC = -5777676706512416727    # Albus forest pollen particles (disabled on Academy splash)
    GO_TXT_04_CHILD = 6165138965449432171   # extra 'ュ' child under Txt_04_Lab

    ANIM_SUB_COMP = 3269170007115769682
    CLIP_TITLE = -2310287507925011372
    CLIP_SUB = -872714642502467821

    academy_text_map = {
        "オ": "ア",
        "ル": "カ",
        "ビ": "デ",
        "ュ": "",
        "ー": "ミ",
        "ス": "ー",
        "白き芽吹きの地": "王立学術学園",
        "はくれんりょう": "アカデミー",
    }

    sf = [v for v in env.file.files.values() if hasattr(v, "types")][0]
    objs = sf.objects
    gos = {pid: o.read_typetree() for pid, o in objs.items() if o.type.name == "GameObject"}

    def get_tf_pid(go_pid: int) -> int:
        for c in gos[go_pid]["m_Component"]:
            cp = c["component"]["m_PathID"]
            if objs[cp].type.name == "Transform":
                return cp
        raise KeyError(f"Transform missing for {go_pid}")

    def get_sprite_pid(go_pid: int) -> int:
        for c in gos[go_pid]["m_Component"]:
            cp = c["component"]["m_PathID"]
            if objs[cp].type.name == "MonoBehaviour":
                t = objs[cp].read_typetree()
                if "mSpriteName" in t:
                    return cp
        raise KeyError(f"UISprite missing for {go_pid}")

    tf_anim_root = get_tf_pid(GO_ANIM_ROOT)
    tf_txt_root = get_tf_pid(GO_TXT_ROOT)
    tf_tex_container = get_tf_pid(GO_TEX_CONTAINER)
    tf_castle = get_tf_pid(GO_CASTLE)
    tf_clouds = get_tf_pid(GO_CLOUDS)
    tf_flare_main = get_tf_pid(GO_FLARE_MAIN)
    tf_flare_sub = get_tf_pid(GO_FLARE_SUB)
    tf_sky = get_tf_pid(GO_SKY)
    sp_clouds_pid = get_sprite_pid(GO_CLOUDS)

    # Resolve the bundle's single UIAtlas PathID so every sprite (including GO_CLOUDS & cloned Field_Tex_05) binds cleanly
    atlas_pid = next(
        pid for pid, o in objs.items()
        if o.type.name == "MonoBehaviour" and "mSprites" in o.read_typetree()
    )

    # 1. Center Field_Title_Anm at (0,0,0) and align Field_Title_Txt cleanly in top-right without dark box
    for pid, pos in [(tf_anim_root, {"x": 0.0, "y": 0.0, "z": 0.0}), (tf_txt_root, {"x": 310.0, "y": 215.0, "z": 0.0})]:
        t = objs[pid].read_typetree()
        t["m_LocalPosition"] = pos
        objs[pid].save_typetree(t)

    # 2. Rename 01_Field_Tex -> 00_Field_Tex & disable extra 'ュ', dark text box Base, and Albus pollen Efc
    g_tex = objs[GO_TEX_CONTAINER].read_typetree()
    g_tex["m_Name"] = "00_Field_Tex"
    objs[GO_TEX_CONTAINER].save_typetree(g_tex)

    for disable_pid in (GO_TXT_04_CHILD, GO_TEXT_BASE_DARK, GO_POLLEN_EFC):
        if disable_pid in objs:
            g_dis = objs[disable_pid].read_typetree()
            g_dis["m_IsActive"] = False
            objs[disable_pid].save_typetree(g_dis)

    # 3. Clone GO_CLOUDS -> Field_Tex_05 (Swirling Spiral Ring Clouds around central spire, Depth 3)
    free_pid = 1000001
    def next_free_pid() -> int:
        nonlocal free_pid
        while free_pid in objs:
            free_pid += 1
        res = free_pid
        free_pid += 1
        return res

    go_05_pid = next_free_pid()
    tf_05_pid = next_free_pid()
    sp_05_pid = next_free_pid()
    o_go_05 = _clone_sf_object(sf, objs[GO_CLOUDS], go_05_pid)
    o_tf_05 = _clone_sf_object(sf, objs[tf_clouds], tf_05_pid)
    o_sp_05 = _clone_sf_object(sf, objs[sp_clouds_pid], sp_05_pid)

    g_05 = copy.deepcopy(objs[GO_CLOUDS].read_typetree())
    g_05["m_Name"] = "Field_Tex_05"
    g_05["m_IsActive"] = True
    g_05["m_Component"] = [
        {"component": {"m_FileID": 0, "m_PathID": tf_05_pid}},
        {"component": {"m_FileID": 0, "m_PathID": sp_05_pid}},
    ]
    o_go_05.save_typetree(g_05)
    gos[go_05_pid] = g_05

    t_05 = copy.deepcopy(objs[tf_clouds].read_typetree())
    t_05["m_GameObject"] = {"m_FileID": 0, "m_PathID": go_05_pid}
    t_05["m_Father"] = {"m_FileID": 0, "m_PathID": tf_tex_container}
    t_05["m_Children"] = []
    t_05["m_LocalPosition"] = {"x": -94.0, "y": 182.0, "z": 0.0}
    t_05["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
    o_tf_05.save_typetree(t_05)

    t_tex = objs[tf_tex_container].read_typetree()
    if all(c["m_PathID"] != tf_05_pid for c in t_tex["m_Children"]):
        t_tex["m_Children"].append({"m_FileID": 0, "m_PathID": tf_05_pid})
    objs[tf_tex_container].save_typetree(t_tex)

    # 4. Reparent both Flare GOs directly under Field_Tex_02 (Castle) so flares stay pinned on spires!
    t_cl = objs[tf_clouds].read_typetree()
    t_cl["m_Children"] = []
    t_cl["m_LocalPosition"] = {"x": -90.0, "y": -15.0, "z": 0.0}
    objs[tf_clouds].save_typetree(t_cl)

    t_cs = objs[tf_castle].read_typetree()
    t_cs["m_Children"] = [{"m_FileID": 0, "m_PathID": tf_flare_main}, {"m_FileID": 0, "m_PathID": tf_flare_sub}]
    t_cs["m_LocalPosition"] = {"x": -72.0, "y": -70.0, "z": 0.0}
    objs[tf_castle].save_typetree(t_cs)

    t_sk = objs[tf_sky].read_typetree()
    t_sk["m_LocalPosition"] = {"x": 0.0, "y": 10.0, "z": 0.0}
    objs[tf_sky].save_typetree(t_sk)

    # Pixel-exact 1136x640 OG EN Castle scale & spire flare offsets:
    # 00_Field_Title Castle sprite is 1024x539 (CenterSpire emblem=(493, 11), RightRose=(705, 237))
    castle_w, castle_h = 1296, 682
    dx1 = (493.0 - 512.0) / 1024.0 * castle_w   # -24.0
    dy1 = (269.5 - 11.0) / 539.0 * castle_h     # +327.0 (central spire 8-point star emblem)
    dx2 = (705.0 - 512.0) / 1024.0 * castle_w   # +244.3
    dy2 = (269.5 - 237.0) / 539.0 * castle_h    # +41.1 (right-wing rose-window pinnacle)

    for pid, fx, fy in [(tf_flare_main, dx1, dy1), (tf_flare_sub, dx2, dy2)]:
        t = objs[pid].read_typetree()
        t["m_Father"] = {"m_FileID": 0, "m_PathID": tf_castle}
        t["m_Children"] = []
        t["m_LocalPosition"] = {"x": float(fx), "y": float(fy), "z": 0.0}
        t["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
        objs[pid].save_typetree(t)

    # Move Animation component from Field_Tex_03 (Clouds) -> Central Spire Flare (GO_FLARE_MAIN)
    g_cl = objs[GO_CLOUDS].read_typetree()
    g_cl["m_Component"] = [c for c in g_cl["m_Component"] if c["component"]["m_PathID"] != ANIM_SUB_COMP]
    objs[GO_CLOUDS].save_typetree(g_cl)

    g_fm = objs[GO_FLARE_MAIN].read_typetree()
    g_fm["m_Name"] = "Field_Tex_04_MainFlare"
    if all(c["component"]["m_PathID"] != ANIM_SUB_COMP for c in g_fm["m_Component"]):
        g_fm["m_Component"].append({"component": {"m_FileID": 0, "m_PathID": ANIM_SUB_COMP}})
    objs[GO_FLARE_MAIN].save_typetree(g_fm)

    g_fs = objs[GO_FLARE_SUB].read_typetree()
    g_fs["m_Name"] = "Field_Tex_04_SubFlare"
    objs[GO_FLARE_SUB].save_typetree(g_fs)

    anim_sub = objs[ANIM_SUB_COMP].read_typetree()
    anim_sub["m_GameObject"] = {"m_FileID": 0, "m_PathID": GO_FLARE_MAIN}
    objs[ANIM_SUB_COMP].save_typetree(anim_sub)

    # 5. Configure UISprites (ensure mAtlas bound & keepAspectRatio=0 so exact pixel dimensions are honored!)
    # Depth order: 0 Sky+Mtn -> 1 Cumulus Clouds+Contrails -> 2 Wide 4-Spire Castle -> 3 Spiral Clouds -> 4 Spire Flares -> 15 Black Fade
    sprite_cfgs = [
        (GO_SKY, "Field_Tex_01", 1240, 810, 0, {"r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0}),
        (GO_CLOUDS, "Field_Tex_03", 1140, 400, 1, {"r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0}),
        (GO_CASTLE, "Field_Tex_02", castle_w, castle_h, 2, {"r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0}),
        (go_05_pid, "Field_Tex_05", 240, 154, 3, {"r": 1.0, "g": 1.0, "b": 1.0, "a": 0.96}),
        (GO_FLARE_MAIN, "Field_Tex_04", 240, 144, 4, {"r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0}),
        (GO_FLARE_SUB, "Field_Tex_04", 135, 81, 4, {"r": 1.0, "g": 1.0, "b": 1.0, "a": 0.9}),
        (GO_BLACK, "Test", 1400, 800, 15, {"r": 0.0, "g": 0.0, "b": 0.0, "a": 1.0}),
    ]
    for go_pid, sp_name, w, h, depth, col in sprite_cfgs:
        sp_pid = get_sprite_pid(go_pid)
        sp = objs[sp_pid].read_typetree()
        sp["m_GameObject"] = {"m_FileID": 0, "m_PathID": go_pid}
        sp["mAtlas"] = {"m_FileID": 0, "m_PathID": atlas_pid}
        sp["keepAspectRatio"] = 0
        sp["mSpriteName"] = sp_name
        sp["mWidth"] = w
        sp["mHeight"] = h
        sp["mDepth"] = depth
        sp["mColor"] = col
        objs[sp_pid].save_typetree(sp)

    # 6. Update UIAtlas mSprites & UILabel Japanese Academy text
    for obj in objs.values():
        if obj.type.name == "MonoBehaviour":
            t = obj.read_typetree()
            if "mSprites" in t:
                t["mSprites"] = sprites
                obj.save_typetree(t)
            elif "mText" in t and t["mText"] in academy_text_map:
                t["mText"] = academy_text_map[t["mText"]]
                obj.save_typetree(t)

    # 7. Tune 01_Field_Title & 01_Field_Sub AnimationClips for NGUI 1136x640 framing & pinned spire flare
    clip_title = objs[CLIP_TITLE].read_typetree()
    for c in clip_title.get("m_PositionCurves", []):
        if c["path"] == "00_Field_Tex/Field_Tex_02":
            for k in c["curve"]["m_Curve"]:
                k["value"]["x"] = -70.0 if k["time"] < 1.0 else -66.0
                k["value"]["y"] = -70.0
        elif c["path"] == "00_Field_Tex/Field_Tex_03":
            for k in c["curve"]["m_Curve"]:
                k["value"]["y"] = -15.0
        elif c["path"] == "00_Field_Tex/Field_Tex_05":
            for k in c["curve"]["m_Curve"]:
                k["value"]["x"] = -95.0 if k["time"] < 1.0 else -88.0
                k["value"]["y"] = 182.0
    objs[CLIP_TITLE].save_typetree(clip_title)

    clip_sub = objs[CLIP_SUB].read_typetree()
    clip_sub["m_PositionCurves"] = []  # keep flare pinned to Central Spire offset (dx1, dy1)!
    objs[CLIP_SUB].save_typetree(clip_sub)
    return [go_05_pid, tf_05_pid, sp_05_pid]


def _mk_ui_sprite_entry(name: str, x: int, y: int, w: int, h: int) -> dict:
    return {
        "name": name,
        "x": x,
        "y": y,
        "width": w,
        "height": h,
        "borderLeft": 0,
        "borderRight": 0,
        "borderTop": 0,
        "borderBottom": 0,
        "paddingLeft": 0,
        "paddingRight": 0,
        "paddingTop": 0,
        "paddingBottom": 0,
    }


def _load_field_title_names(master_dir: Path | None) -> dict[int, tuple[str, str]]:
    """Loads OG JP (strAreaName, strAreaNameSub) by AreaID from areaInfo.json + fieldName.json."""
    fallback: dict[int, tuple[str, str]] = {
        3: ("アーテリア", "黒き鉱脈"),
        6: ("フラーレス", "金の木漏れ日"),
        7: ("カヌス", "灰の絶佳"),
    }
    if master_dir is None:
        return fallback
    ai_path = master_dir / "areaInfo.json"
    fn_path = master_dir / "fieldName.json"
    if not (ai_path.exists() and fn_path.exists()):
        return fallback
    try:
        fn_rows = json.loads(fn_path.read_text(encoding="utf-8-sig")).get("List", [])
        fn_map = {
            int(r["iAreaNameId"]): (str(r.get("strAreaName", "")), str(r.get("strAreaNameSub", "")).strip())
            for r in fn_rows
        }
        ai_rows = json.loads(ai_path.read_text(encoding="utf-8-sig")).get("List", [])
        out = dict(fallback)
        for r in ai_rows:
            aid = int(r["iAreaId"])
            nid = int(r["iAreaNameId"])
            if nid in fn_map and fn_map[nid][0]:
                out[aid] = fn_map[nid]
        return out
    except Exception as ex:
        print(f"  [WARN] Failed to load fieldName.json/areaInfo.json ({ex}); using verified JP fallback.")
        return fallback


def _extract_jp_font_patch(tpl_bytes: bytes, font_pid: int = -2978649124248125479) -> dict:
    """Extracts JP FOT-CHIAROSTD-B Font metrics & glyph data fields from JP 01_field_title.dat."""
    env = UnityPy.load(tpl_bytes)
    keys = ("m_Ascent", "m_Descent", "m_LineSpacing", "m_FontNames", "m_FontData")
    for obj in env.objects:
        if obj.path_id == font_pid and obj.type.name == "Font":
            tree = obj.read_typetree()
            return {k: copy.deepcopy(tree[k]) for k in keys if k in tree}
    raise KeyError(f"JP Font PathID {font_pid} not found in 01_field_title template.")


def _patch_en_03_field_title_to_jp(
    en_03_bytes: bytes,
    jp_font_patch: dict,
    area_name: str,
    area_sub: str,
) -> UnityPy.Environment:
    """Uses authentic EN OBB 03_field_title.dat (pixel-identical art & 03_Field_Tex curves),
    swaps Gentium Basic -> JP FOT-CHIAROSTD-B metrics/data (preserving EN's own m_Texture/m_DefaultMaterial),
    and restores exact OG JP labels from fieldName.json."""
    FONT_PID = -2978649124248125479
    GO_TXT_05 = 3836114416294964181
    LABEL_MAP = {
        2381796170799863607: 0,    # Txt_01_Lab -> ア
        324575175934801890: 1,     # Txt_02_Lab -> ー
        -9191995936733924302: 2,   # Txt_03_Lab -> テ
        -8163911170425252733: 3,   # Txt_04_Lab -> リ
        2149371331149867127: 4,    # Txt_05_Lab -> ア
    }
    SUBTITLE_MB = -1247990803343523887
    TXT_01_LAB_GO = -2249010024191197029

    env = UnityPy.load(en_03_bytes)
    sf = [v for v in env.file.files.values() if hasattr(v, "types")][0]
    objs = sf.objects

    # Patch JP font metrics + m_FontData while keeping EN's own m_Texture/m_DefaultMaterial refs intact
    font_obj = objs[FONT_PID]
    ft = font_obj.read_typetree()
    for k, v in jp_font_patch.items():
        ft[k] = copy.deepcopy(v)
    font_obj.save_typetree(ft)

    # Activate Txt_05 (EN hid it because "Ateria" was packed into Txt_01_Lab)
    g5 = objs[GO_TXT_05].read_typetree()
    g5["m_IsActive"] = True
    objs[GO_TXT_05].save_typetree(g5)

    # Reset Txt_01_Lab localPosition (EN shifted it to x=493.9 for the combined word "Ateria")
    g1 = objs[TXT_01_LAB_GO].read_typetree()
    for c in g1["m_Component"]:
        cp = c["component"]["m_PathID"]
        if objs[cp].type.name == "Transform":
            tf1 = objs[cp].read_typetree()
            tf1["m_LocalPosition"] = {"x": 0.0, "y": 0.0, "z": 0.0}
            objs[cp].save_typetree(tf1)
            break

    chars = list(area_name)
    for mb_pid, idx in LABEL_MAP.items():
        mb = objs[mb_pid].read_typetree()
        ch = chars[idx] if idx < len(chars) else ""
        mb["mText"] = ch
        mb["mWidth"] = 200
        mb["mHeight"] = 200
        if idx == 0:
            mb["mFontSize"] = 180
        elif ch == "ー":
            mb["mFontSize"] = 140
        objs[mb_pid].save_typetree(mb)

    sub_mb = objs[SUBTITLE_MB].read_typetree()
    sub_mb["mText"] = area_sub
    sub_mb["mFontSize"] = 55
    sub_mb["mWidth"] = 360
    sub_mb["mHeight"] = 66
    objs[SUBTITLE_MB].save_typetree(sub_mb)

    return env


def _compose_area_field_title_atlas(
    src_img: Image.Image,
    tpl_img: Image.Image,
    sprite_defs: list[tuple[str, int, int, int, int]],
) -> tuple[Image.Image, list[dict]]:
    """Preserves full 1024x1024 area art and stamps area_name_base3 + white Test patch in the empty top strip."""
    atlas = src_img.convert("RGBA").copy()
    tpl = tpl_img.convert("RGBA")
    bar_crop = tpl.crop((0, 67, 13, 70))
    atlas.paste(bar_crop, (2, 2))
    white_patch = Image.new("RGBA", (32, 32), (255, 255, 255, 255))
    atlas.paste(white_patch, (24, 2))

    sprites = [
        _mk_ui_sprite_entry("area_name_base3", 2, 2, 13, 3),
        _mk_ui_sprite_entry("Test", 24, 2, 32, 32),
    ]
    for name, x, y, w, h in sprite_defs:
        sprites.append(_mk_ui_sprite_entry(name, x, y, w, h))
    return atlas, sprites


def _set_curve_endpoints(
    curve_keys: list[dict],
    start_xyz: tuple[float, float, float],
    end_xyz: tuple[float, float, float],
) -> None:
    if not curve_keys:
        return
    t0 = float(curve_keys[0]["time"])
    t1 = float(curve_keys[-1]["time"])
    span = t1 - t0
    for k in curve_keys:
        alpha = 0.0 if span <= 1e-6 else (float(k["time"]) - t0) / span
        k["value"] = {
            "x": start_xyz[0] + (end_xyz[0] - start_xyz[0]) * alpha,
            "y": start_xyz[1] + (end_xyz[1] - start_xyz[1]) * alpha,
            "z": start_xyz[2] + (end_xyz[2] - start_xyz[2]) * alpha,
        }


def _configure_custom_area_field_title_scene(
    env: UnityPy.Environment,
    xx: str,
    sprites: list[dict],
    area_name: str,
    area_sub: str,
) -> None:
    """Rewires a cloned JP 01_field_title.dat into a properly layered Area 03/06/07 splash
    with exact JP UILabel text from fieldName.json and clean NGUI 1136x640 framing."""
    GO_TXT_ROOT = 2661256869221688803
    GO_ANIM_ROOT = -6098980531220997942
    GO_TEX_CONTAINER = 2869436907319769763  # was 01_Field_Tex -> rename to {xx}_Field_Tex
    GO_TEX_01 = 1763602563201640840         # Field_Tex_01
    GO_TEX_02 = 4551291291345053304         # Field_Tex_02
    GO_TEX_03 = 7216084956509574629         # Field_Tex_03 (formerly GO_CLOUDS)
    GO_FLARE_MAIN = 4510374447743018739     # repurposed as Field_Tex_04 (06/07) or disabled (03 fallback)
    GO_FLARE_SUB = -7116621321350670426
    GO_BLACK = 8481088061576664476
    GO_POLLEN_EFC = -5777676706512416727
    GO_TXT_04_CHILD = 6165138965449432171
    GO_SUB3_LAB = 87223897503137078

    ANIM_SUB_COMP = 3269170007115769682
    CLIP_TITLE = -2310287507925011372

    TXT_SLOTS = [
        (-7428441416033153086, 1446038381582405504),   # Txt_01
        (-3205188095149652891, -2469004523669847697),  # Txt_02
        (6278123833203547406, 5331586739302230797),    # Txt_03
        (5960042426901296169, -3305081453892458438),   # Txt_04
        (-8218955016954697967, 6559830908727522136),   # Txt_05
        (-3170269686663961072, -7427667067715108991),  # Txt_06
    ]
    MB_TXT_04_CHILD = 4723635860879121004
    MB_SUB2_LAB = -4776012864233102667
    MB_SUB3_LAB = 9204445068227528839

    sf = [v for v in env.file.files.values() if hasattr(v, "types")][0]
    objs = sf.objects
    gos = {pid: o.read_typetree() for pid, o in objs.items() if o.type.name == "GameObject"}

    def get_tf_pid(go_pid: int) -> int:
        for c in gos[go_pid]["m_Component"]:
            cp = c["component"]["m_PathID"]
            if objs[cp].type.name == "Transform":
                return cp
        raise KeyError(f"Transform missing for {go_pid}")

    def get_sprite_pid(go_pid: int) -> int:
        for c in gos[go_pid]["m_Component"]:
            cp = c["component"]["m_PathID"]
            if objs[cp].type.name == "MonoBehaviour":
                t = objs[cp].read_typetree()
                if "mSpriteName" in t:
                    return cp
        raise KeyError(f"UISprite missing for {go_pid}")

    tf_anim_root = get_tf_pid(GO_ANIM_ROOT)
    tf_txt_root = get_tf_pid(GO_TXT_ROOT)
    tf_tex_container = get_tf_pid(GO_TEX_CONTAINER)
    tf_tex_01 = get_tf_pid(GO_TEX_01)
    tf_tex_02 = get_tf_pid(GO_TEX_02)
    tf_tex_03 = get_tf_pid(GO_TEX_03)
    tf_flare_main = get_tf_pid(GO_FLARE_MAIN)

    atlas_pid = next(
        pid for pid, o in objs.items()
        if o.type.name == "MonoBehaviour" and "mSprites" in o.read_typetree()
    )

    # 1. Center Field_Title_Anm & align Field_Title_Txt top-right (keep Base dark bar & underline!)
    for pid, pos in [
        (tf_anim_root, {"x": 0.0, "y": 0.0, "z": 0.0}),
        (tf_txt_root, {"x": 343.0, "y": 230.0, "z": 0.0}),
    ]:
        t = objs[pid].read_typetree()
        t["m_LocalPosition"] = pos
        objs[pid].save_typetree(t)

    # 2. Rename container 01_Field_Tex -> {xx}_Field_Tex, remove ANIM_SUB_COMP from GO_TEX_03,
    #    repurpose GO_FLARE_MAIN -> Field_Tex_04 (for 06/07) and disable pollen/sub-flare/extra kana/sub3
    g_tex = objs[GO_TEX_CONTAINER].read_typetree()
    g_tex["m_Name"] = f"{xx}_Field_Tex"
    objs[GO_TEX_CONTAINER].save_typetree(g_tex)

    g_t3 = objs[GO_TEX_03].read_typetree()
    g_t3["m_Component"] = [c for c in g_t3["m_Component"] if c["component"]["m_PathID"] != ANIM_SUB_COMP]
    objs[GO_TEX_03].save_typetree(g_t3)

    use_tex_04 = xx in ("06", "07")
    disable_pids = [GO_FLARE_SUB, GO_POLLEN_EFC, GO_TXT_04_CHILD, GO_SUB3_LAB]
    if not use_tex_04:
        disable_pids.append(GO_FLARE_MAIN)
    for dpid in disable_pids:
        if dpid in objs:
            gd = objs[dpid].read_typetree()
            gd["m_IsActive"] = False
            objs[dpid].save_typetree(gd)

    if use_tex_04:
        g_fm = objs[GO_FLARE_MAIN].read_typetree()
        g_fm["m_Name"] = "Field_Tex_04"
        g_fm["m_IsActive"] = True
        objs[GO_FLARE_MAIN].save_typetree(g_fm)

    # Update parent-child links once per Transform
    t_tex = objs[tf_tex_container].read_typetree()
    if use_tex_04 and all(c["m_PathID"] != tf_flare_main for c in t_tex["m_Children"]):
        t_tex["m_Children"].append({"m_FileID": 0, "m_PathID": tf_flare_main})
    objs[tf_tex_container].save_typetree(t_tex)

    # 3. Area-specific layer sizes, depths, positions & animation curves
    white = {"r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0}
    if xx == "06":
        layer_cfgs = [
            (GO_TEX_01, tf_tex_01, "Field_Tex_01", 1340, 530, 0, (0.0, 100.0, 0.0)),
            (GO_TEX_02, tf_tex_02, "Field_Tex_02", 1260, 708, 1, (0.0, -10.0, 0.0)),
            # Place TL_bamboo (straight cut at right edge x=300) flush past right screen edge (+568)
            # and BR_bamboo (straight cut at left edge x=801) flush past left screen edge (-568) so zero seams show!
            (GO_TEX_03, tf_tex_03, "Field_Tex_03", 440, 674, 3, (450.0, 0.0, 0.0)),
            (GO_FLARE_MAIN, tf_flare_main, "Field_Tex_04", 290, 662, 3, (-490.0, -25.0, 0.0)),
        ]
        anim_pos_overrides = {
            "06_Field_Tex/Field_Tex_01": ((10.0, 100.0, 0.0), (-20.0, 100.0, 0.0)),
            "06_Field_Tex/Field_Tex_02": ((-18.0, -10.0, 0.0), (18.0, -10.0, 0.0)),
        }
        remove_float_paths = {"06_Field_Tex/Field_Tex_01"}
    elif xx == "07":
        layer_cfgs = [
            (GO_TEX_01, tf_tex_01, "Field_Tex_01", 1400, 498, 0, (0.0, 130.0, 0.0)),
            (GO_TEX_02, tf_tex_02, "Field_Tex_02", 1340, 506, 1, (0.0, 35.0, 0.0)),
            (GO_FLARE_MAIN, tf_flare_main, "Field_Tex_04", 660, 297, 2, (140.0, 120.0, 0.0)),
            (GO_TEX_03, tf_tex_03, "Field_Tex_03", 1320, 534, 3, (0.0, -100.0, 0.0)),
        ]
        anim_pos_overrides = {
            "07_Field_Tex": ((0.0, 0.0, 0.0), (0.0, -24.0, 0.0)),
            "07_Field_Tex/Field_Tex_01": ((20.0, 130.0, 0.0), (-20.0, 130.0, 0.0)),
            "07_Field_Tex/Field_Tex_02": ((-20.0, 35.0, 0.0), (30.0, 35.0, 0.0)),
            "07_Field_Tex/Field_Tex_04": ((80.0, 120.0, 0.0), (200.0, 120.0, 0.0)),
        }
        remove_float_paths = set()
    else:
        # Generic fallback for 03 (only used if EN OBB is unavailable)
        layer_cfgs = [
            (GO_TEX_01, tf_tex_01, "Field_Tex_01", 1073, 683, 0, (-133.0, 98.0, 0.0)),
            (GO_TEX_02, tf_tex_02, "Field_Tex_02", 883, 640, 1, (41.0, 121.0, 0.0)),
            (GO_TEX_03, tf_tex_03, "Field_Tex_03", 1140, 468, 3, (-91.0, 35.0, 0.0)),
        ]
        anim_pos_overrides = {}
        remove_float_paths = set()

    for go_pid, tf_pid, sp_name, w, h, depth, pos_xyz in layer_cfgs:
        tf = objs[tf_pid].read_typetree()
        if go_pid == GO_FLARE_MAIN:
            tf["m_Father"] = {"m_FileID": 0, "m_PathID": tf_tex_container}
        if go_pid == GO_TEX_03:
            tf["m_Children"] = []
        tf["m_LocalPosition"] = {"x": pos_xyz[0], "y": pos_xyz[1], "z": pos_xyz[2]}
        tf["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
        objs[tf_pid].save_typetree(tf)

        sp_pid = get_sprite_pid(go_pid)
        sp = objs[sp_pid].read_typetree()
        sp["m_GameObject"] = {"m_FileID": 0, "m_PathID": go_pid}
        sp["mAtlas"] = {"m_FileID": 0, "m_PathID": atlas_pid}
        sp["keepAspectRatio"] = 0
        sp["mSpriteName"] = sp_name
        sp["mWidth"] = w
        sp["mHeight"] = h
        sp["mDepth"] = depth
        sp["mColor"] = white
        objs[sp_pid].save_typetree(sp)

    # Full-screen solid black fade sprite
    sp_black_pid = get_sprite_pid(GO_BLACK)
    sp_b = objs[sp_black_pid].read_typetree()
    sp_b["mAtlas"] = {"m_FileID": 0, "m_PathID": atlas_pid}
    sp_b["keepAspectRatio"] = 0
    sp_b["mSpriteName"] = "Test"
    sp_b["mWidth"] = 1400
    sp_b["mHeight"] = 800
    sp_b["mDepth"] = 15
    sp_b["mColor"] = {"r": 0.0, "g": 0.0, "b": 0.0, "a": 1.0}
    objs[sp_black_pid].save_typetree(sp_b)

    # 4. Update UIAtlas mSprites & clear unused labels (each MB touched exactly once!)
    chars = list(area_name)
    start_idx = max(0, len(TXT_SLOTS) - len(chars))
    slot_pos_overrides: dict[int, tuple[float, float, float]] = {}
    if xx == "06" and len(chars) == 5:
        slot_pos_overrides = {
            1: (-435.0, 6.0, 0.0),
            2: (-300.0, -15.0, 0.0),
            3: (-165.0, 2.0, 0.0),
            4: (-35.0, 6.0, 0.0),
            5: (95.0, -6.0, 0.0),
        }
    elif xx == "07" and len(chars) == 3:
        slot_pos_overrides = {
            3: (-220.0, 5.0, 0.0),
            4: (-65.0, -8.0, 0.0),
            5: (90.0, 2.0, 0.0),
        }

    for slot_i, (go_pid, mb_pid) in enumerate(TXT_SLOTS):
        is_used = slot_i >= start_idx and (slot_i - start_idx) < len(chars)
        ch = chars[slot_i - start_idx] if is_used else ""

        g_sl = objs[go_pid].read_typetree()
        g_sl["m_IsActive"] = is_used
        objs[go_pid].save_typetree(g_sl)

        if slot_i in slot_pos_overrides:
            tf_sl_pid = get_tf_pid(go_pid)
            tf_sl = objs[tf_sl_pid].read_typetree()
            px, py, pz = slot_pos_overrides[slot_i]
            tf_sl["m_LocalPosition"] = {"x": px, "y": py, "z": pz}
            objs[tf_sl_pid].save_typetree(tf_sl)

        mb = objs[mb_pid].read_typetree()
        mb["mText"] = ch
        mb["mWidth"] = 200
        mb["mHeight"] = 200
        if is_used:
            mb["mFontSize"] = 140 if ch == "ー" else (180 if len(chars) <= 3 and slot_i == start_idx else 175)
        objs[mb_pid].save_typetree(mb)

    mb_child = objs[MB_TXT_04_CHILD].read_typetree()
    mb_child["mText"] = ""
    objs[MB_TXT_04_CHILD].save_typetree(mb_child)

    mb_sub2 = objs[MB_SUB2_LAB].read_typetree()
    mb_sub2["mText"] = area_sub
    mb_sub2["mFontSize"] = 50
    mb_sub2["mWidth"] = 494
    mb_sub2["mHeight"] = 66
    mb_sub2["mAlignment"] = 3
    objs[MB_SUB2_LAB].save_typetree(mb_sub2)

    mb_sub3 = objs[MB_SUB3_LAB].read_typetree()
    mb_sub3["mText"] = ""
    objs[MB_SUB3_LAB].save_typetree(mb_sub3)

    atlas_tree = objs[atlas_pid].read_typetree()
    atlas_tree["mSprites"] = sprites
    objs[atlas_pid].save_typetree(atlas_tree)

    # 5. Update shared AnimationClip curves (MUST remove 06_Field_Tex/Field_Tex_01 m_IsActive=0!)
    clip_title = objs[CLIP_TITLE].read_typetree()
    if remove_float_paths:
        clip_title["m_FloatCurves"] = [
            c for c in clip_title.get("m_FloatCurves", [])
            if c.get("path") not in remove_float_paths
        ]
    for c in clip_title.get("m_PositionCurves", []):
        p = c.get("path")
        if p in anim_pos_overrides:
            s_xyz, e_xyz = anim_pos_overrides[p]
            _set_curve_endpoints(c["curve"]["m_Curve"], s_xyz, e_xyz)
    objs[CLIP_TITLE].save_typetree(clip_title)


def build_field_title_bundles(
    cache_dir: Path,
    field_title_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
    en_obb_assets_dir: Path | None = None,
    master_dir: Path | None = None,
) -> int:
    tpl_path = cache_dir / md5_hex("Game/UI/MapArea/UI_Field_Title/01_field_title.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing FieldTitle template bundle: {tpl_path}")
    if not field_title_dir.exists():
        return 0
    tpl_bytes = tpl_path.read_bytes()
    jp_font_patch = _extract_jp_font_patch(tpl_bytes)
    area_titles = _load_field_title_names(master_dir)

    built = 0
    for png_path in sorted(field_title_dir.glob("*_Field_Title.png")):
        xx = png_path.stem.split("_", 1)[0]
        vl_key = f"game/ui/maparea/ui_field_title/{xx.lower()}_field_title"
        vl_path = vl_all_paths.get(vl_key, f"Game/UI/MapArea/UI_Field_Title/{xx.lower()}_field_title")
        rel_dat = f"{vl_path}.dat"
        out_name = md5_hex(rel_dat)
        if (cache_dir / out_name).exists():
            continue

        lower_dat = rel_dat.lower()
        asset_container = f"assets/assetbundles/{vl_path.lower()}.prefab"
        extra_preload_pids: list[int] = []
        src_img = Image.open(png_path).convert("RGBA")

        area_id = int(xx) if xx.isdigit() else -1
        area_name, area_sub = area_titles.get(area_id, ("", ""))

        # Area 03: prefer authentic EN OBB 03_field_title.dat patched with JP font + JP labels
        en_03_path = (
            en_obb_assets_dir / "Game" / "UI" / "MapArea" / "UI_Field_Title" / "03_field_title.dat"
            if (xx == "03" and en_obb_assets_dir is not None)
            else None
        )
        if en_03_path is not None and en_03_path.exists():
            env = _patch_en_03_field_title_to_jp(en_03_path.read_bytes(), jp_font_patch, area_name, area_sub)
            print(f"  [FieldTitle] {xx}_field_title: patched EN OBB prefab -> JP '{area_name}' / '{area_sub}'")
        else:
            env = UnityPy.load(tpl_bytes)
            academy_sprites = None
            area_sprites = None
            area_sprite_defs = {
                "03": [
                    ("Field_Tex_01", 513, 122, 510, 510),
                    ("Field_Tex_02", 0, 120, 512, 512),
                    ("Field_Tex_03", 0, 633, 1024, 391),
                ],
                "06": [
                    ("Field_Tex_01", 302, 356, 550, 217),
                    ("Field_Tex_02", 0, 574, 800, 450),
                    ("Field_Tex_03", 0, 112, 301, 461),
                    ("Field_Tex_04", 801, 613, 180, 411),
                ],
                "07": [
                    ("Field_Tex_01", 0, 39, 512, 182),
                    ("Field_Tex_02", 0, 222, 1024, 387),
                    ("Field_Tex_03", 0, 610, 1024, 414),
                    ("Field_Tex_04", 513, 86, 300, 135),
                ],
            }
            for obj in env.objects:
                if obj.type.name == "Texture2D":
                    d = obj.read()
                    if d.m_Name == "01_Field_Title":
                        if xx == "00":
                            composed, academy_sprites = _compose_academy_field_title_atlas(src_img, d.image)
                            d.m_Name = "00_Field_Title"
                            d.image = composed
                        elif xx in area_sprite_defs:
                            composed, area_sprites = _compose_area_field_title_atlas(
                                src_img, d.image, area_sprite_defs[xx]
                            )
                            d.m_Name = f"{xx}_Field_Title"
                            d.image = composed
                        else:
                            d.m_Name = f"{xx}_Field_Title"
                            d.image = src_img
                        d.save()

            if xx == "00" and academy_sprites is not None:
                extra_preload_pids = _configure_academy_field_title_scene(env, academy_sprites)
            elif xx in area_sprite_defs and area_sprites is not None:
                _configure_custom_area_field_title_scene(env, xx, area_sprites, area_name, area_sub)
                print(f"  [FieldTitle] {xx}_field_title: layered JP prefab -> '{area_name}' / '{area_sub}'")

        for obj in env.objects:
            if obj.type.name == "AssetBundle":
                tree = obj.read_typetree()
                tree["m_Name"] = lower_dat
                tree["m_AssetBundleName"] = lower_dat
                for add_pid in extra_preload_pids:
                    if all(e["m_PathID"] != add_pid for e in tree["m_PreloadTable"]):
                        tree["m_PreloadTable"].append({"m_FileID": 0, "m_PathID": add_pid})
                preload_len = len(tree["m_PreloadTable"])
                tree["m_Container"] = [
                    [
                        asset_container,
                        {**pair[1], "preloadSize": preload_len} if extra_preload_pids else pair[1],
                    ]
                    for pair in tree["m_Container"]
                ]
                obj.save_typetree(tree)

        rename_single_cab(env, lower_dat)
        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)

        manifest[vl_path] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }
        built += 1

    return built


def build_spawnlist_99(
    cache_dir: Path,
    spawn99_path: Path,
    out_dir: Path,
    manifest: dict[str, dict],
) -> None:
    tpl_path = cache_dir / md5_hex("Game/Field/MapArea/Data/spawnlist_01_001.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing SpawnList template bundle: {tpl_path}")

    vl_path = "Game/Field/MapArea/Data/spawnlist_99_001"
    rel_dat = f"{vl_path}.dat"
    lower_dat = rel_dat.lower()
    out_name = md5_hex(rel_dat)

    spawn_txt = spawn99_path.read_bytes().decode("utf-8-sig")
    # Ensure OG wooden fence (MapArea_02_middle_005_saku) blocks the south stone path during Tutorial
    fence_line = r"100033001,6,-80,0,-120,0,180,0,0\0,\Game/Field/Spawn/MapArea_02_middle_005_saku"
    if "MapArea_02_middle_005_saku" not in spawn_txt:
        if spawn_txt and not spawn_txt.endswith("\n"):
            spawn_txt += "\n"
        spawn_txt += fence_line + "\n"

    env = UnityPy.load(tpl_path.read_bytes())

    for obj in env.objects:
        if obj.type.name == "TextAsset":
            d = obj.read()
            d.m_Name = "SpawnList_99_001"
            d.m_Script = spawn_txt
            d.save()
        elif obj.type.name == "AssetBundle":
            tree = obj.read_typetree()
            tree["m_Name"] = lower_dat
            tree["m_AssetBundleName"] = lower_dat
            tree["m_Container"] = [
                ["assets/assetbundles/game/field/maparea/data/spawnlist_99_001.txt", pair[1]]
                for pair in tree["m_Container"]
            ]
            obj.save_typetree(tree)

    rename_single_cab(env, lower_dat)
    out_bytes = env.file.save(packer="lz4")
    (out_dir / out_name).write_bytes(out_bytes)

    manifest[vl_path] = {
        "md5File": out_name,
        "contentHash": md5_hex(out_bytes),
        "size": len(out_bytes),
        "timing": 0,
        "required": 0,
    }


def _get_tr_pid_from_go(scene, go_pid: int) -> int:
    go_tr = scene.objects[go_pid].read_typetree()
    for c in go_tr["m_Component"]:
        cpid = c["component"]["m_PathID"]
        if scene.objects[cpid].type.name == "Transform":
            return cpid
    raise KeyError(f"Transform not found on GO {go_pid}")


def build_maparea_99_001(
    cache_dir: Path,
    out_dir: Path,
    manifest: dict[str, dict],
) -> None:
    r"""
    Clones Scene/MapArea/maparea_01_001.dat into Scene/MapArea/maparea_99_001.dat
    with Tutorial Field spawn points, Game_MA_TutorialColl triggers, and Area 1
    spawners/triggers cleanly deactivated.
    """
    tpl_path = cache_dir / md5_hex("Scene/MapArea/maparea_01_001.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing MapArea_01_001 bundle: {tpl_path}")

    vl_path = "Scene/MapArea/maparea_99_001"
    rel_dat = f"{vl_path}.dat"
    lower_dat = rel_dat.lower()
    out_name = md5_hex(rel_dat)

    env = UnityPy.load(tpl_path.read_bytes())
    shared = env.file.files["BuildPlayer-MapArea_01_001.sharedAssets"]
    scene = env.file.files["BuildPlayer-MapArea_01_001"]

    # Verify System transform (tr=919) is identity
    tr_sys = scene.objects[919].read_typetree()
    assert tr_sys["m_LocalPosition"] == {"x": 0.0, "y": 0.0, "z": 0.0}, f"Unexpected System pos: {tr_sys}"

    # Set PlayerSpawnPos (GO 419 -> tr 1056) at z=3.00 and PlayerSpawnPos(1) (GO 415 -> tr 1052) at z=-0.50
    for tr_pid, zpos in ((1056, 3.0), (1052, -0.5)):
        tr = scene.objects[tr_pid].read_typetree()
        tr["m_LocalPosition"] = {"x": -7.55, "y": 0.0, "z": zpos}
        tr["m_LocalRotation"] = {"x": 0.0, "y": 1.0, "z": 0.0, "w": 0.0}
        scene.objects[tr_pid].save_typetree(tr)

    # Configure ForceWalk (1) (GO 397, TF 1033, BC 1698, MB 2056) & ToPos (GO 587, TF 1224):
    # Auto-walks player smoothly south from gate (z=3.00) to Bergamot (z=-0.50 -> PickUp_001) on field entry!
    go_fw1 = scene.objects[397].read_typetree()
    go_fw1["m_IsActive"] = True
    scene.objects[397].save_typetree(go_fw1)
    tf_fw1 = scene.objects[1033].read_typetree()
    tf_fw1["m_LocalPosition"] = {"x": -7.55, "y": 0.5, "z": 3.0}
    tf_fw1["m_LocalRotation"] = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
    tf_fw1["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
    scene.objects[1033].save_typetree(tf_fw1)
    bc_fw1 = scene.objects[1698].read_typetree()
    bc_fw1["m_Enabled"] = True
    bc_fw1["m_IsTrigger"] = True
    bc_fw1["m_Center"] = {"x": 0.0, "y": 0.0, "z": 0.0}
    bc_fw1["m_Size"] = {"x": 5.0, "y": 4.0, "z": 3.0}
    scene.objects[1698].save_typetree(bc_fw1)
    mb_fw1 = scene.objects[2056].read_typetree()
    mb_fw1["m_Enabled"] = 1
    mb_fw1["m_hitIsOnce"] = 1
    mb_fw1["m_waitSec_NextHit"] = 0.0
    mb_fw1["m_eSituation"] = 2  # Always
    mb_fw1["m_goWalkToPos"] = {"m_FileID": 0, "m_PathID": 587}
    mb_fw1["m_strTalkFileList"] = []
    scene.objects[2056].save_typetree(mb_fw1)

    tf_topos = scene.objects[1224].read_typetree()
    tf_topos["m_LocalPosition"] = {"x": 0.0, "y": 0.0, "z": -3.5}  # world (-7.55, 0.5, -0.50)
    scene.objects[1224].save_typetree(tf_topos)

    # Tutorial Map Barriers:
    # 1) Academy_Cloce (GO 465, TF 1102, BC 1710): solid blocker right behind Academy gate spawn (z=3.85)
    go_ac = scene.objects[465].read_typetree()
    go_ac["m_IsActive"] = True
    scene.objects[465].save_typetree(go_ac)
    tf_ac = scene.objects[1102].read_typetree()
    tf_ac["m_LocalPosition"] = {"x": -7.51, "y": 0.0, "z": 3.85}
    tf_ac["m_LocalScale"] = {"x": 8.0, "y": 8.0, "z": 1.0}
    scene.objects[1102].save_typetree(tf_ac)
    bc_ac = scene.objects[1710].read_typetree()
    bc_ac["m_Enabled"] = True
    bc_ac["m_IsTrigger"] = False
    scene.objects[1710].save_typetree(bc_ac)

    # 2) Repurpose Field_Fairy (GO 481, TF 1119, BC 1713) into solid collision backing South Fence (-8.0, 0.5, -12.0)
    go_ff = scene.objects[481].read_typetree()
    go_ff["m_IsActive"] = True
    scene.objects[481].save_typetree(go_ff)
    mb_ff = scene.objects[2097].read_typetree()
    mb_ff["m_Enabled"] = 0  # never trigger FieldFairy tutorial
    scene.objects[2097].save_typetree(mb_ff)
    tf_ff = scene.objects[1119].read_typetree()
    tf_ff["m_LocalPosition"] = {"x": -8.0, "y": 0.5, "z": -12.0}
    tf_ff["m_LocalRotation"] = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
    tf_ff["m_LocalScale"] = {"x": 10.0, "y": 4.0, "z": 1.5}
    scene.objects[1119].save_typetree(tf_ff)
    bc_ff = scene.objects[1713].read_typetree()
    bc_ff["m_Enabled"] = True
    bc_ff["m_IsTrigger"] = False
    bc_ff["m_Center"] = {"x": 0.0, "y": 0.0, "z": 0.0}
    bc_ff["m_Size"] = {"x": 1.0, "y": 1.0, "z": 1.0}
    scene.objects[1713].save_typetree(bc_ff)

    # 3) Bridge Early-Crossing ForceWalk (GO 238 Tutorial_Present -> MB 1961 TutorialObject, MB 1962 ForceWalkColl, child GO 508 walk_to)
    go_br = scene.objects[238].read_typetree()
    go_br["m_IsActive"] = True
    scene.objects[238].save_typetree(go_br)
    tf_br = scene.objects[875].read_typetree()
    tf_br["m_LocalPosition"] = {"x": 3.62, "y": 0.5, "z": -9.72}
    tf_br["m_LocalRotation"] = {"x": 0.0, "y": -0.7071068, "z": 0.0, "w": 0.7071068}
    tf_br["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
    scene.objects[875].save_typetree(tf_br)
    bc_br = scene.objects[1671].read_typetree()
    bc_br["m_Enabled"] = True
    bc_br["m_IsTrigger"] = True
    bc_br["m_Center"] = {"x": 0.0, "y": 0.0, "z": 0.0}
    bc_br["m_Size"] = {"x": 4.5, "y": 4.0, "z": 1.2}
    scene.objects[1671].save_typetree(bc_br)
    mb_br_obj = scene.objects[1961].read_typetree()
    mb_br_obj["m_eAppearCondition"] = -1
    mb_br_obj["m_eDestroyCondition"] = 15  # Battle001 (destroys once Bergamot clears bridge crossing!)
    scene.objects[1961].save_typetree(mb_br_obj)
    mb_br_fw = scene.objects[1962].read_typetree()
    mb_br_fw["m_Enabled"] = 1
    mb_br_fw["m_hitIsOnce"] = 0
    mb_br_fw["m_waitSec_NextHit"] = 0.0
    mb_br_fw["m_eSituation"] = 2
    mb_br_fw["m_goWalkToPos"] = {"m_FileID": 0, "m_PathID": 508}
    mb_br_fw["m_strTalkFileList"] = ["t_0143"]
    scene.objects[1962].save_typetree(mb_br_fw)
    tf_br_wt = scene.objects[1145].read_typetree()
    tf_br_wt["m_LocalPosition"] = {"x": 0.0, "y": 0.0, "z": 2.0}  # world x=1.62 (west side of bridge)
    scene.objects[1145].save_typetree(tf_br_wt)

    # 4) Deep-Map North-East Tutorial Blocker (GO 296 ForceWalk -> GO 349 TownMap marker, disabling TownMap components!)
    go_dm = scene.objects[296].read_typetree()
    go_dm["m_IsActive"] = True
    scene.objects[296].save_typetree(go_dm)
    tf_dm = scene.objects[933].read_typetree()
    tf_dm["m_LocalPosition"] = {"x": 26.5, "y": 0.5, "z": 0.2}
    tf_dm["m_LocalRotation"] = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
    tf_dm["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
    scene.objects[933].save_typetree(tf_dm)
    bc_dm = scene.objects[1677].read_typetree()
    bc_dm["m_Enabled"] = True
    bc_dm["m_IsTrigger"] = True
    bc_dm["m_Size"] = {"x": 18.0, "y": 4.0, "z": 2.5}
    scene.objects[1677].save_typetree(bc_dm)
    mb_dm = scene.objects[1996].read_typetree()
    mb_dm["m_Enabled"] = 1
    mb_dm["m_hitIsOnce"] = 0
    mb_dm["m_eSituation"] = 2
    mb_dm["m_goWalkToPos"] = {"m_FileID": 0, "m_PathID": 349}
    mb_dm["m_strTalkFileList"] = []
    scene.objects[1996].save_typetree(mb_dm)
    # GO 349 is sibling under System(919); place at (25.0, 0.5, -3.2) and disable its TownMap collider/script!
    go_tm = scene.objects[349].read_typetree()
    go_tm["m_IsActive"] = True
    scene.objects[349].save_typetree(go_tm)
    tf_tm = scene.objects[986].read_typetree()
    tf_tm["m_LocalPosition"] = {"x": 25.0, "y": 0.5, "z": -3.2}
    tf_tm["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
    scene.objects[986].save_typetree(tf_tm)
    bc_tm = scene.objects[1686].read_typetree()
    bc_tm["m_Enabled"] = False
    scene.objects[1686].save_typetree(bc_tm)
    mb_tm = scene.objects[2031].read_typetree()
    mb_tm["m_Enabled"] = 0
    scene.objects[2031].save_typetree(mb_tm)

    # Template Game_MA_TutorialColl MonoBehaviour (GO 481 Field_Fairy -> MB 2097, type_id 59)
    o_tut = scene.objects[2097]
    tut_template = copy.deepcopy(o_tut.read_typetree())

    # Repurpose the 4 AreaNameColl objects under System(919) into OG TutorialColl triggers
    # Exact positions verified from MapArea_99_001.prefab:
    #   PickUp_001: (-7.52, 0.5, -0.8)   eTutorialCondition.Pickup001 = 2 (player spawns z=3.00 -> walks into z=-0.50 -> enters!)
    #   PickUp_004: ( 0.22, 0.5, -10.91) eTutorialCondition.Pickup004 = 16, Prev=2, Next=1
    #   Battle_002: (10.60, 0.5, -9.63)  eTutorialCondition.Battle002 = 12, Prev=15, Next=-1 (past eastern bridge edge)
    #   Battle_004: (25.25, 0.5, -3.91)  eTutorialCondition.Battle004 = 10, Prev=8,  Next=-1
    coll_specs = [
        (154, 1657, 1907, "PickUp_001", (-7.52, 0.5, -0.8), (6.0, 4.0, 2.2), 2, -1, -1),
        (38, 1632, 1845, "PickUp_004", (0.22, 0.5, -10.91), (5.0, 4.0, 5.0), 16, 2, 1),
        (119, 1650, 1888, "Battle_002", (10.60, 0.5, -9.63), (2.2, 4.0, 7.0), 12, 15, -1),
        (155, 1658, 1908, "Battle_004", (25.25, 0.5, -3.91), (8.0, 4.0, 8.0), 10, 8, -1),
    ]

    for go_pid, bc_pid, mb_pid, name, pos, size, kind, prev_k, next_k in coll_specs:
        go_tr = scene.objects[go_pid].read_typetree()
        go_tr["m_Name"] = name
        go_tr["m_Layer"] = 0
        go_tr["m_IsActive"] = True
        scene.objects[go_pid].save_typetree(go_tr)

        tr_pid = _get_tr_pid_from_go(scene, go_pid)
        tr = scene.objects[tr_pid].read_typetree()
        tr["m_LocalPosition"] = {"x": pos[0], "y": pos[1], "z": pos[2]}
        tr["m_LocalRotation"] = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
        tr["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
        scene.objects[tr_pid].save_typetree(tr)

        bc = scene.objects[bc_pid].read_typetree()
        bc["m_Enabled"] = True
        bc["m_IsTrigger"] = True
        bc["m_Center"] = {"x": 0.0, "y": 0.0, "z": 0.0}
        bc["m_Size"] = {"x": size[0], "y": size[1], "z": size[2]}
        scene.objects[bc_pid].save_typetree(bc)

        o_mb = scene.objects[mb_pid]
        o_mb.type_id = o_tut.type_id
        o_mb.serialized_type = o_tut.serialized_type
        new_mb = copy.deepcopy(tut_template)
        new_mb["m_GameObject"] = {"m_FileID": 0, "m_PathID": go_pid}
        new_mb["m_Enabled"] = 1
        new_mb["m_Name"] = ""
        new_mb["m_hitIsOnce"] = 0
        new_mb["m_waitSec_NextHit"] = 0.5
        new_mb["m_eTutorialKind"] = kind
        new_mb["m_eConditionPrev"] = prev_k
        new_mb["m_eConditionNext"] = next_k
        new_mb["m_eConditionItem"] = -1
        new_mb["m_clsConditionQuestList"] = []
        new_mb["m_eQuestAction"] = 0
        new_mb["m_eMultiConditionCheck"] = 0
        o_mb.save_typetree(new_mb)

    # Deactivate ALL Area 1-specific triggers, Arrows (giant red arrows!), AreaChangers, & spawners
    # while preserving our wired tutorial GOs: 38,119,154,155 (TutorialColl), 238,296,349,397 (ForceWalk/barriers), 465,481 (solid blockers)
    keep_active_gos = {38, 119, 154, 155, 238, 296, 349, 397, 465, 481}
    deactivate_re = re.compile(
        r"^(Field_Fairy|Tutorial_Present|CarriageColl|Academy_Cloce|AreaChanger|Arrow|0001\d{4}_|0028\d{4}_|800\d+_|900000001_|100011003_|200001\d+_|AreaNameColl)"
    )
    deactivated = 0
    for pid, obj in scene.objects.items():
        if obj.type.name == "GameObject" and pid not in keep_active_gos:
            go_tr = obj.read_typetree()
            if go_tr["m_IsActive"] and deactivate_re.match(go_tr["m_Name"]):
                go_tr["m_IsActive"] = False
                obj.save_typetree(go_tr)
                deactivated += 1

    # Update streamed scene references & AssetBundle manifest
    scene.externals[0].path = "archive:/buildplayer-maparea_99_001/buildplayer-maparea_99_001.sharedassets"
    for obj in shared.objects.values():
        if obj.type.name == "AssetBundle":
            ab = obj.read_typetree()
            ab["m_Name"] = lower_dat
            ab["m_AssetBundleName"] = lower_dat
            ab["m_Container"] = [
                ["Assets/AssetBundles/Scene/MapArea/MapArea_99_001.unity", pair[1]]
                for pair in ab["m_Container"]
            ]
            obj.save_typetree(ab)

    env.file.files.pop("BuildPlayer-MapArea_01_001.sharedAssets")
    env.file.files.pop("BuildPlayer-MapArea_01_001")
    shared.name = "BuildPlayer-MapArea_99_001.sharedAssets"
    scene.name = "BuildPlayer-MapArea_99_001"
    env.file.files["BuildPlayer-MapArea_99_001.sharedAssets"] = shared
    env.file.files["BuildPlayer-MapArea_99_001"] = scene

    out_bytes = env.file.save(packer="lz4")
    (out_dir / out_name).write_bytes(out_bytes)

    manifest[vl_path] = {
        "md5File": out_name,
        "contentHash": md5_hex(out_bytes),
        "size": len(out_bytes),
        "timing": 0,
        "required": 0,
    }
    print(f"  MapArea_99_001.dat built: {len(out_bytes):,} bytes (deactivated {deactivated} Area-1 GOs)")


def _md4_bytes(data: bytes) -> bytes:
    """Compute Unity's script_id (MD4 over '<ClassName><AssemblyName>')."""
    def lr(x: int, n: int) -> int:
        return ((x << n) | (x >> (32 - n))) & 0xFFFFFFFF

    msg = bytearray(data)
    orig = (8 * len(msg)) & 0xFFFFFFFFFFFFFFFF
    msg.append(0x80)
    while len(msg) % 64 != 56:
        msg.append(0)
    msg += struct.pack("<Q", orig)
    a, b, c, d = 0x67452301, 0xEFCDAB89, 0x98BADCFE, 0x10325476
    for i in range(0, len(msg), 64):
        x = struct.unpack("<16I", msg[i : i + 64])
        aa, bb, cc, dd = a, b, c, d
        for k in range(16):
            s = (3, 7, 11, 19)[k % 4]
            if k % 4 == 0:
                a = lr((a + ((b & c) | (~b & d)) + x[k]) & 0xFFFFFFFF, s)
            elif k % 4 == 1:
                d = lr((d + ((a & b) | (~a & c)) + x[k]) & 0xFFFFFFFF, s)
            elif k % 4 == 2:
                c = lr((c + ((d & a) | (~d & b)) + x[k]) & 0xFFFFFFFF, s)
            else:
                b = lr((b + ((c & d) | (~c & a)) + x[k]) & 0xFFFFFFFF, s)
        for j, k in enumerate((0, 4, 8, 12, 1, 5, 9, 13, 2, 6, 10, 14, 3, 7, 11, 15)):
            s = (3, 5, 9, 13)[j % 4]
            if j % 4 == 0:
                a = lr((a + ((b & c) | (b & d) | (c & d)) + x[k] + 0x5A827999) & 0xFFFFFFFF, s)
            elif j % 4 == 1:
                d = lr((d + ((a & b) | (a & c) | (b & c)) + x[k] + 0x5A827999) & 0xFFFFFFFF, s)
            elif j % 4 == 2:
                c = lr((c + ((d & a) | (d & b) | (a & b)) + x[k] + 0x5A827999) & 0xFFFFFFFF, s)
            else:
                b = lr((b + ((c & d) | (c & a) | (d & a)) + x[k] + 0x5A827999) & 0xFFFFFFFF, s)
        for j, k in enumerate((0, 8, 4, 12, 2, 10, 6, 14, 1, 9, 5, 13, 3, 11, 7, 15)):
            s = (3, 9, 11, 15)[j % 4]
            if j % 4 == 0:
                a = lr((a + (b ^ c ^ d) + x[k] + 0x6ED9EBA1) & 0xFFFFFFFF, s)
            elif j % 4 == 1:
                d = lr((d + (a ^ b ^ c) + x[k] + 0x6ED9EBA1) & 0xFFFFFFFF, s)
            elif j % 4 == 2:
                c = lr((c + (d ^ a ^ b) + x[k] + 0x6ED9EBA1) & 0xFFFFFFFF, s)
            else:
                b = lr((b + (c ^ d ^ a) + x[k] + 0x6ED9EBA1) & 0xFFFFFFFF, s)
        a = (a + aa) & 0xFFFFFFFF
        b = (b + bb) & 0xFFFFFFFF
        c = (c + cc) & 0xFFFFFFFF
        d = (d + dd) & 0xFFFFFFFF
    return struct.pack("<4I", a, b, c, d)


def _tt_node(typ: str, name: str, size: int = -1, flags: int = 0, meta: int = 0x0, children: list | None = None) -> TypeTreeNode:
    return TypeTreeNode(
        m_Version=1,
        m_Level=0,
        m_TypeFlags=flags,
        m_ByteSize=size,
        m_Index=0,
        m_MetaFlag=meta,
        m_Type=typ,
        m_Name=name,
        m_Children=children or [],
    )


def _tt_finalize(node: TypeTreeNode, level: int = 0, idx_box: list[int] | None = None) -> TypeTreeNode:
    if idx_box is None:
        idx_box = [0]
    node.m_Level = level
    node.m_Index = idx_box[0]
    idx_box[0] += 1
    for c in node.m_Children:
        _tt_finalize(c, level + 1, idx_box)
    return node


def _tt_pptr(typ: str, name: str, meta_child: int = 0x1) -> TypeTreeNode:
    return _tt_node(
        typ,
        name,
        12,
        0,
        0x0,
        [
            _tt_node("int", "m_FileID", 4, 0, meta_child),
            _tt_node("SInt64", "m_PathID", 8, 0, meta_child),
        ],
    )


def _tt_str(name: str) -> TypeTreeNode:
    return _tt_node(
        "string",
        name,
        -1,
        0,
        0x8001,
        [
            _tt_node(
                "Array",
                "Array",
                -1,
                1,
                0x4001,
                [_tt_node("int", "size", 4, 0, 0x1), _tt_node("char", "data", 1, 0, 0x1)],
            )
        ],
    )


def _tt_vec(elem_type: str, name: str, elem_node: TypeTreeNode) -> TypeTreeNode:
    return _tt_node(
        elem_type,
        name,
        -1,
        0,
        0x8001,
        [
            _tt_node(
                "Array",
                "Array",
                -1,
                1,
                0x8001,
                [_tt_node("int", "size", 4, 0, 0x1), elem_node],
            )
        ],
    )


def _tt_mb_header() -> list[TypeTreeNode]:
    return [
        _tt_node(
            "PPtr<GameObject>",
            "m_GameObject",
            12,
            0,
            0x41,
            [_tt_node("int", "m_FileID", 4, 0, 0x41), _tt_node("SInt64", "m_PathID", 8, 0, 0x41)],
        ),
        _tt_node("UInt8", "m_Enabled", 1, 0, 0x4101),
        _tt_pptr("PPtr<MonoScript>", "m_Script", 0x1),
        _tt_str("m_Name"),
    ]


def _clone_sf_object(
    sf,
    src_obj: ObjectReader,
    new_pid: int,
    type_id: int | None = None,
    serialized_type: SerializedType | None = None,
) -> ObjectReader:
    src_obj.reset()
    raw = bytes(src_obj.data if src_obj.data is not None else src_obj.reader.read(src_obj.byte_size))
    endian = sf.header.endian
    cloned = ObjectReader(
        sf,
        EndianBinaryReader(raw, endian=endian),
        new_pid,
        src_obj.type_id if type_id is None else type_id,
        src_obj.serialized_type if serialized_type is None else serialized_type,
        src_obj.class_id,
        src_obj.type,
        0,
        len(raw),
        src_obj.is_destroyed,
        src_obj.is_stripped,
        data=raw,
    )
    sf.objects[new_pid] = cloned
    return cloned


def _register_custom_script(
    sf,
    ms_template: ObjectReader,
    mb_type_template: SerializedType,
    ms_pid: int,
    class_name: str,
    prop_hash_hex: str,
    custom_fields: list[TypeTreeNode],
) -> tuple[int, int, SerializedType]:
    ms_obj = _clone_sf_object(sf, ms_template, ms_pid)
    ms_tree = copy.deepcopy(ms_template.read_typetree())
    prop_bytes = bytes.fromhex(prop_hash_hex)
    ms_tree["m_Name"] = class_name
    ms_tree["m_ExecutionOrder"] = 0
    ms_tree["m_PropertiesHash"] = {f"bytes[{i}]": prop_bytes[i] for i in range(16)}
    ms_tree["m_ClassName"] = class_name
    ms_tree["m_Namespace"] = ""
    ms_tree["m_AssemblyName"] = "Assembly-CSharp.dll"
    ms_tree["m_IsEditorScript"] = False
    ms_obj.save_typetree(ms_tree)

    st_id = LocalSerializedObjectIdentifier.__new__(LocalSerializedObjectIdentifier)
    st_id.local_serialized_file_index = 0
    st_id.local_identifier_in_file = ms_pid
    sf.script_types.append(st_id)
    script_type_index = len(sf.script_types) - 1

    new_st = copy.copy(mb_type_template)
    new_st.script_type_index = script_type_index
    new_st.script_id = _md4_bytes(f"{class_name}Assembly-CSharp.dll".encode("utf-8"))
    new_st.old_type_hash = prop_bytes
    new_st.node = _tt_finalize(_tt_node("MonoBehaviour", "Base", -1, 0, 0x8000, _tt_mb_header() + custom_fields))
    sf.types.append(new_st)
    type_id = len(sf.types) - 1
    return ms_pid, type_id, new_st


def _add_typed_mb(sf, mb_template: ObjectReader, pid: int, type_id: int, serialized_type: SerializedType, tree: dict) -> ObjectReader:
    obj = _clone_sf_object(sf, mb_template, pid, type_id=type_id, serialized_type=serialized_type)
    w = EndianBinaryWriter(endian=sf.header.endian)
    write_typetree(tree, serialized_type.node, w)
    obj.data = w.bytes
    obj.byte_size = len(w.bytes)
    obj.reader = EndianBinaryReader(w.bytes, endian=sf.header.endian)
    sf.mark_changed()
    return obj


def _premultiply_rgba(img: Image.Image) -> Image.Image:
    rgba = img.convert("RGBA")
    px = rgba.load()
    for y in range(rgba.height):
        for x in range(rgba.width):
            r, g, b, a = px[x, y]
            if a < 255:
                px[x, y] = (r * a // 255, g * a // 255, b * a // 255, a)
    return rgba


def build_spawnlist_01_001(
    cache_dir: Path,
    out_dir: Path,
    manifest: dict[str, dict],
) -> None:
    """Retires legacy Phase-1 override so AoAssetStore serves original JP PC Caches spawnlist_01_001.dat.

    In Phase 4, Event Dungeon 10002 (花の妖精郷) is enabled and gated server-side by DungeonConfig.csv
    (UnlockQuestDF=800014006), so lines 10012..10014 (Dungeonenter_10002 + Fairy Ring FX) must stay intact.
    """
    vl_path = "Game/Field/MapArea/Data/spawnlist_01_001"
    rel_dat = f"{vl_path}.dat"
    out_path = out_dir / md5_hex(rel_dat)
    removed_manifest = manifest.pop(vl_path, None) is not None
    removed_file = False
    if out_path.exists():
        out_path.unlink()
        removed_file = True
    print(
        f"  SpawnList_01_001.dat override retired (manifest={removed_manifest}, file={removed_file}); "
        "AoAssetStore will serve authentic JP PC Caches spawnlist_01_001.dat (10012..10014 intact)."
    )


def build_spawnlist_jp_bundles(
    cache_dir: Path,
    spawn_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> int:
    """Packs missing Game/Field/MapArea/Data/spawnlist_*.dat bundles directly from JP unpack SpawnList_*.txt."""
    tpl_path = cache_dir / md5_hex("Game/Field/MapArea/Data/spawnlist_01_001.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing SpawnList template bundle: {tpl_path}")
    if not spawn_dir.exists():
        print(f"  [WARN] Missing JP SpawnList dir: {spawn_dir}")
        return 0
    tpl_bytes = tpl_path.read_bytes()
    src_map = {p.stem.lower(): p for p in spawn_dir.glob("SpawnList_*.txt")}
    built = 0

    for vl_path in sorted(vl_all_paths.values()):
        vl_low = vl_path.lower()
        if not vl_low.startswith("game/field/maparea/data/spawnlist_"):
            continue
        stem_low = vl_low.rsplit("/", 1)[-1]
        if stem_low in ("spawnlist_01_001", "spawnlist_99_001"):
            continue
        rel_dat = f"{vl_path}.dat"
        out_name = md5_hex(rel_dat)
        if (cache_dir / out_name).exists():
            continue
        src_txt = src_map.get(stem_low)
        if src_txt is None:
            continue

        lower_dat = rel_dat.lower()
        asset_container = f"assets/assetbundles/{vl_low}.txt"
        spawn_txt = src_txt.read_bytes().decode("utf-8-sig")
        env = UnityPy.load(tpl_bytes)
        for obj in env.objects:
            if obj.type.name == "TextAsset":
                d = obj.read()
                d.m_Name = src_txt.stem
                d.m_Script = spawn_txt
                d.save()
            elif obj.type.name == "AssetBundle":
                ab = obj.read_typetree()
                ab["m_Name"] = lower_dat
                ab["m_AssetBundleName"] = lower_dat
                ab["m_Container"] = [[asset_container, pair[1]] for pair in ab["m_Container"]]
                obj.save_typetree(ab)

        rename_single_cab(env, lower_dat)
        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)
        manifest[vl_path] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }
        built += 1
    return built


def build_maparea_01_001(
    cache_dir: Path,
    out_dir: Path,
    manifest: dict[str, dict],
) -> None:
    """Overrides Scene/MapArea/maparea_01_001.dat in CustomBundles/ deactivating Event Dungeon 10002 GOs (370, 406, 205)."""
    tpl_path = cache_dir / md5_hex("Scene/MapArea/maparea_01_001.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing MapArea_01_001 bundle: {tpl_path}")

    vl_path = "Scene/MapArea/maparea_01_001"
    rel_dat = f"{vl_path}.dat"
    out_name = md5_hex(rel_dat)

    env = UnityPy.load(tpl_path.read_bytes())
    scene = env.file.files["BuildPlayer-MapArea_01_001"]
    hidden = []
    for go_pid in (370, 406, 205):
        go = scene.objects[go_pid].read_typetree()
        assert "Dungeon10002" in go["m_Name"], f"Unexpected GO name for {go_pid}: {go['m_Name']}"
        go["m_IsActive"] = False
        scene.objects[go_pid].save_typetree(go)
        hidden.append((go_pid, go["m_Name"]))

    out_bytes = env.file.save(packer="lz4")
    (out_dir / out_name).write_bytes(out_bytes)
    manifest[vl_path] = {
        "md5File": out_name,
        "contentHash": md5_hex(out_bytes),
        "size": len(out_bytes),
        "timing": 0,
        "required": 0,
    }
    print(f"  MapArea_01_001.dat built: deactivated {hidden} (preserving Goblin Lair 10001 & Ch.3 Fairy Ring)")


def build_townmap_en_obb_patched(
    en_obb_assets_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
    jp_leave_label: str = "出る",
) -> int:
    """Patch Game/TownMap/townmap_map_01..08.dat from read-only EN OBB ('leave' -> JP) into CustomBundles/
    and remove the stale synthetic townmap_spotdata_01 override so real OG spotdata_01..08 serve from EN OBB."""
    built = 0
    for i in range(1, 9):
        rel_no_ext = f"Game/TownMap/townmap_map_{i:02d}"
        vl_key = vl_all_paths.get(rel_no_ext.lower(), rel_no_ext)
        rel_dat = f"{vl_key}.dat"
        src_path = en_obb_assets_dir / "Game" / "TownMap" / f"townmap_map_{i:02d}.dat"
        if not src_path.exists():
            print(f"  [WARN] Missing EN OBB townmap: {src_path}")
            continue

        env = UnityPy.load(src_path.read_bytes())
        patched_count = 0
        for obj in env.objects:
            if obj.type.name != "MonoBehaviour":
                continue
            try:
                tt = obj.read_typetree()
            except Exception:
                continue
            if "mText" in tt and str(tt.get("mText", "")).strip().lower() == "leave":
                tt["mText"] = jp_leave_label
                obj.save_typetree(tt)
                patched_count += 1

        if patched_count == 0:
            print(f"  [WARN] No 'leave' UILabel found in {src_path.name}")

        out_bytes = env.file.save(packer="lz4")
        out_name = md5_hex(rel_dat)
        (out_dir / out_name).write_bytes(out_bytes)
        manifest[vl_key] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }
        built += 1
        print(f"  Patched {rel_dat} -> {out_name} ({len(out_bytes):,}B, labels_patched={patched_count}, text='{jp_leave_label}')")

    # Remove stale synthetic Game/TownMap/Data/townmap_spotdata_01 override so AoAssetStore serves real EN OBB spotdata_01..08
    for stale_key in [k for k in list(manifest.keys()) if k.lower() == "game/townmap/data/townmap_spotdata_01"]:
        stale_md5 = manifest.pop(stale_key).get("md5File")
        if stale_md5:
            stale_file = out_dir / stale_md5
            if stale_file.exists():
                stale_file.unlink()
                print(f"  Removed stale synthetic spotdata bundle: {stale_key} ({stale_md5})")
    stale_fallback = out_dir / md5_hex("Game/TownMap/Data/townmap_spotdata_01.dat")
    if stale_fallback.exists():
        stale_fallback.unlink()
        print(f"  Removed stale synthetic spotdata file: {stale_fallback.name}")

    return built


def build_townmap_01_bundles(
    cache_dir: Path,
    map_town_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> int:
    """Builds Rufna Village (TownMap 01) background & spot data bundles into CustomBundles/."""
    tpl_path = cache_dir / md5_hex("Game/UI/MapArea/UI_Field_Title/01_field_title.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing UI template bundle: {tpl_path}")
    if not map_town_dir.exists():
        raise FileNotFoundError(f"Missing Map_Town texture dir: {map_town_dir}")
    tpl_bytes = tpl_path.read_bytes()

    # ------------------------------------------------------------------
    # 1) Game/TownMap/townmap_map_01.dat
    # ------------------------------------------------------------------
    vl_map = vl_all_paths.get("game/townmap/townmap_map_01", "Game/TownMap/townmap_map_01")
    rel_map = f"{vl_map}.dat"
    lower_map = rel_map.lower()
    out_map = md5_hex(rel_map)

    env = UnityPy.load(tpl_bytes)
    sf = [v for v in env.file.files.values() if hasattr(v, "types")][0]
    objs = sf.objects

    # Pick exact reference templates from 01_field_title.dat
    tpl_ab = next(o for o in objs.values() if o.type.name == "AssetBundle")
    tpl_go = next(o for o in objs.values() if o.type.name == "GameObject")
    tpl_tf = next(o for o in objs.values() if o.type.name == "Transform")
    tpl_mat = next(o for o in objs.values() if o.type.name == "Material" and o.read_typetree().get("m_Name") == "01_Field_Title")
    tpl_tex = next(o for o in objs.values() if o.type.name == "Texture2D" and o.read_typetree().get("m_Name") == "01_Field_Title")
    tpl_clip = next(o for o in objs.values() if o.type.name == "AnimationClip" and o.read_typetree().get("m_Name") == "01_Field_Title")
    tpl_anim = next(o for o in objs.values() if o.type.name == "Animation")
    tpl_panel = next(o for o in objs.values() if o.type.name == "MonoBehaviour" and "widgetsAreStatic" in o.read_typetree())
    tpl_atlas = next(o for o in objs.values() if o.type.name == "MonoBehaviour" and "mSprites" in o.read_typetree())
    tpl_sprite = next(o for o in objs.values() if o.type.name == "MonoBehaviour" and "mSpriteName" in o.read_typetree())
    tpl_ms = next(o for o in objs.values() if o.type.name == "MonoScript")
    sh_unlit_pid = tpl_mat.read_typetree()["m_Shader"]["m_PathID"]

    # Find MonoScript path_ids already present in 01_field_title
    ms_by_name = {o.read().m_ClassName: o.path_id for o in objs.values() if o.type.name == "MonoScript"}
    ms_panel_pid = ms_by_name["UIPanel"]
    ms_atlas_pid = ms_by_name["UIAtlas"]
    ms_sprite_pid = ms_by_name["UISprite"]

    keep_pids = {
        tpl_ab.path_id,
        sh_unlit_pid,
        ms_panel_pid,
        ms_atlas_pid,
        ms_sprite_pid,
    }

    # Register Game_TownMap_Atlas and AnimationController MonoScripts + SerializedTypes BEFORE pruning
    next_pid = 100
    def alloc_pid() -> int:
        nonlocal next_pid
        next_pid += 1
        while next_pid in objs or next_pid in keep_pids:
            next_pid += 1
        return next_pid

    ms_tma_pid, tid_tma, st_tma = _register_custom_script(
        sf,
        tpl_ms,
        tpl_atlas.serialized_type,
        alloc_pid(),
        "Game_TownMap_Atlas",
        "d822ba4a703deff0d50786ac840b4214",
        [
            _tt_vec("vector", "m_asAtlas01", _tt_pptr("PPtr<$UIAtlas>", "data")),
            _tt_vec("vector", "m_asAtlas02", _tt_pptr("PPtr<$UIAtlas>", "data")),
        ],
    )
    ms_ac_pid, tid_ac, st_ac = _register_custom_script(
        sf,
        tpl_ms,
        tpl_atlas.serialized_type,
        alloc_pid(),
        "AnimationController",
        "a738867da62817588d2729812f460fe2",
        [
            _tt_node("UInt8", "debugPlay_In", 1, 0, 0x4100),
            _tt_node("UInt8", "debugPlay_Out", 1, 0, 0x4100),
            _tt_pptr("PPtr<$AnimationClip>", "inAnimationClip"),
            _tt_pptr("PPtr<$AnimationClip>", "outAnimationClip"),
            _tt_pptr("PPtr<$AudioClip>", "inSE"),
            _tt_pptr("PPtr<$AudioClip>", "outSE"),
            _tt_vec("vector", "exAnimationClip", _tt_pptr("PPtr<$AnimationClip>", "data")),
            _tt_node("float", "playSpeed", 4, 0, 0x0),
            _tt_node("UInt8", "checkWidgets", 1, 0, 0x4100),
            _tt_node("UInt8", "inAnimationStart", 1, 0, 0x4100),
            _tt_pptr("PPtr<$Animation>", "animData"),
            _tt_pptr("PPtr<$GameObject>", "sendObj"),
            _tt_str("OnAnimEndMethod"),
            _tt_pptr("PPtr<$GameObject>", "insendObj"),
            _tt_str("OninAnimEndMethod"),
        ],
    )
    ms_uic_pid, tid_uic, st_uic = _register_custom_script(
        sf,
        tpl_ms,
        tpl_atlas.serialized_type,
        alloc_pid(),
        "UICamera",
        "12bc5799a48e88313e25e6302ec35720",
        [
            _tt_node("int", "eventType", 4, 0, 0x0),
            _tt_node("UInt8", "eventsGoToColliders", 1, 0, 0x4100),
            _tt_node("BitField", "eventReceiverMask", 4, 0, 0x0, [_tt_node("unsigned int", "m_Bits", 4, 0, 0x0)]),
            _tt_node("int", "processEventsIn", 4, 0, 0x0),
            _tt_node("UInt8", "debug", 1, 0, 0x4100),
            _tt_node("UInt8", "useMouse", 1, 0, 0x4100),
            _tt_node("UInt8", "useTouch", 1, 0, 0x4100),
            _tt_node("UInt8", "allowMultiTouch", 1, 0, 0x4100),
            _tt_node("UInt8", "useKeyboard", 1, 0, 0x4100),
            _tt_node("UInt8", "useController", 1, 0, 0x4100),
            _tt_node("UInt8", "stickyTooltip", 1, 0, 0x4100),
            _tt_node("float", "tooltipDelay", 4, 0, 0x0),
            _tt_node("UInt8", "longPressTooltip", 1, 0, 0x4100),
            _tt_node("float", "mouseDragThreshold", 4, 0, 0x0),
            _tt_node("float", "mouseClickThreshold", 4, 0, 0x0),
            _tt_node("float", "touchDragThreshold", 4, 0, 0x0),
            _tt_node("float", "touchClickThreshold", 4, 0, 0x0),
            _tt_node("float", "rangeDistance", 4, 0, 0x0),
            _tt_str("horizontalAxisName"),
            _tt_str("verticalAxisName"),
            _tt_str("horizontalPanAxisName"),
            _tt_str("verticalPanAxisName"),
            _tt_str("scrollAxisName"),
            _tt_node("UInt8", "commandClick", 1, 0, 0x4100),
            _tt_node("int", "submitKey0", 4, 0, 0x0),
            _tt_node("int", "submitKey1", 4, 0, 0x0),
            _tt_node("int", "cancelKey0", 4, 0, 0x0),
            _tt_node("int", "cancelKey1", 4, 0, 0x0),
            _tt_node("UInt8", "autoHideCursor", 1, 0, 0x4100),
        ],
    )
    ms_resizer_pid, tid_resizer, st_resizer = _register_custom_script(
        sf,
        tpl_ms,
        tpl_atlas.serialized_type,
        alloc_pid(),
        "System_CameraResizer_NGUI",
        "05524b8f659e7bfe5756d1335fec24ba",
        [],
    )
    ms_aspect_pid, tid_aspect, st_aspect = _register_custom_script(
        sf,
        tpl_ms,
        tpl_atlas.serialized_type,
        alloc_pid(),
        "CameraAspect",
        "05524b8f659e7bfe5756d1335fec24ba",
        [],
    )
    def _clone_tt(node: TypeTreeNode) -> TypeTreeNode:
        return TypeTreeNode(
            m_Version=node.m_Version,
            m_Level=node.m_Level,
            m_TypeFlags=(1 if node.m_Type == "Array" else 0) if node.m_TypeFlags is None else node.m_TypeFlags,
            m_ByteSize=node.m_ByteSize,
            m_Index=node.m_Index,
            m_MetaFlag=node.m_MetaFlag,
            m_Type=node.m_Type,
            m_Name=node.m_Name,
            m_Children=[_clone_tt(c) for c in node.m_Children],
        )

    st_cam = copy.copy(tpl_tf.serialized_type)
    st_cam.class_id = 20
    st_cam.script_type_index = -1
    st_cam.script_id = None
    st_cam.old_type_hash = bytes.fromhex("961be27d12d60b1b3421191d5256a876")
    st_cam.node = _clone_tt(get_typetree_node(20, (2017, 4, 40, 1)))
    sf.types.append(st_cam)
    tid_cam = len(sf.types) - 1
    keep_pids.update({ms_tma_pid, ms_ac_pid, ms_uic_pid, ms_resizer_pid, ms_aspect_pid})

    # Rebase script_types cleanly to keep only used UIPanel/UIAtlas/UISprite/Game_TownMap_Atlas/AnimationController indices
    # Actually keeping sf.script_types intact is mandatory because existing types[2,5,7,9,11,14].script_type_index index into sf.script_types!
    # So keep all 6 original MonoScripts in sf.objects too!
    for st in sf.script_types:
        keep_pids.add(st.local_identifier_in_file)

    # Create 2 short legacy AnimationClips (TownMap_In / TownMap_Out, 0.15s, WrapMode=0 Once)
    def build_clip(clip_name: str, pid: int) -> int:
        o = _clone_sf_object(sf, tpl_clip, pid)
        ct = copy.deepcopy(tpl_clip.read_typetree())
        ct["m_Name"] = clip_name
        ct["m_Legacy"] = True
        ct["m_WrapMode"] = 0
        ct["m_RotationCurves"] = []
        ct["m_CompressedRotationCurves"] = []
        ct["m_EulerCurves"] = []
        ct["m_PositionCurves"] = []
        ct["m_FloatCurves"] = []
        ct["m_PPtrCurves"] = []
        ct["m_ScaleCurves"] = [
            {
                "curve": {
                    "m_Curve": [
                        {
                            "time": 0.0,
                            "value": {"x": 1.0, "y": 1.0, "z": 1.0},
                            "inSlope": {"x": 0.0, "y": 0.0, "z": 0.0},
                            "outSlope": {"x": 0.0, "y": 0.0, "z": 0.0},
                        },
                        {
                            "time": 0.15,
                            "value": {"x": 1.0, "y": 1.0, "z": 1.0},
                            "inSlope": {"x": 0.0, "y": 0.0, "z": 0.0},
                            "outSlope": {"x": 0.0, "y": 0.0, "z": 0.0},
                        },
                    ],
                    "m_PreInfinity": 2,
                    "m_PostInfinity": 2,
                    "m_RotationOrder": 4,
                },
                "path": "",
            }
        ]
        if "m_MuscleClip" in ct:
            ct["m_MuscleClip"]["m_StartTime"] = 0.0
            ct["m_MuscleClip"]["m_StopTime"] = 0.15
        o.save_typetree(ct)
        keep_pids.add(pid)
        return pid

    clip_in_pid = build_clip("TownMap_In", alloc_pid())
    clip_out_pid = build_clip("TownMap_Out", alloc_pid())

    # Build 6 Textures -> 6 Materials -> 6 UIAtlas GOs+Transforms+MonoBehaviours (Sun, Twilight, Night x _01, _02)
    def build_town_atlas(time_key: str, layer_num: str) -> int:
        atlas_name = f"Map_Town_01_{time_key}_{layer_num}"
        sprite_name = f"Map_Town_01_{layer_num}"
        png_path = map_town_dir / f"{atlas_name}.png"
        if not png_path.exists():
            raise FileNotFoundError(f"Missing Map_Town texture: {png_path}")

        tex_pid = alloc_pid()
        mat_pid = alloc_pid()
        ago_pid = alloc_pid()
        atf_pid = alloc_pid()
        amb_pid = alloc_pid()

        o_tex = _clone_sf_object(sf, tpl_tex, tex_pid)
        td = o_tex.read()
        td.m_Name = atlas_name
        td.image = _premultiply_rgba(Image.open(png_path))
        td.save()

        o_mat = _clone_sf_object(sf, tpl_mat, mat_pid)
        mt = copy.deepcopy(tpl_mat.read_typetree())
        mt["m_Name"] = atlas_name
        mt["m_Shader"] = {"m_FileID": 0, "m_PathID": sh_unlit_pid}
        mt["m_SavedProperties"]["m_TexEnvs"] = [
            (
                "_MainTex",
                {
                    "m_Texture": {"m_FileID": 0, "m_PathID": tex_pid},
                    "m_Scale": {"x": 1.0, "y": 1.0},
                    "m_Offset": {"x": 0.0, "y": 0.0},
                },
            )
        ]
        o_mat.save_typetree(mt)

        o_ago = _clone_sf_object(sf, tpl_go, ago_pid)
        ag = copy.deepcopy(tpl_go.read_typetree())
        ag["m_Name"] = atlas_name
        ag["m_Layer"] = 21
        ag["m_IsActive"] = True
        ag["m_Component"] = [
            {"component": {"m_FileID": 0, "m_PathID": atf_pid}},
            {"component": {"m_FileID": 0, "m_PathID": amb_pid}},
        ]
        o_ago.save_typetree(ag)

        o_atf = _clone_sf_object(sf, tpl_tf, atf_pid)
        atf = copy.deepcopy(tpl_tf.read_typetree())
        atf["m_GameObject"] = {"m_FileID": 0, "m_PathID": ago_pid}
        atf["m_LocalRotation"] = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
        atf["m_LocalPosition"] = {"x": 0.0, "y": 0.0, "z": 0.0}
        atf["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
        atf["m_Children"] = []
        atf["m_Father"] = {"m_FileID": 0, "m_PathID": 0}
        atf["m_RootOrder"] = 0
        o_atf.save_typetree(atf)

        o_amb = _clone_sf_object(sf, tpl_atlas, amb_pid)
        at = copy.deepcopy(tpl_atlas.read_typetree())
        at["m_GameObject"] = {"m_FileID": 0, "m_PathID": ago_pid}
        at["m_Enabled"] = 1
        at["m_Script"] = {"m_FileID": 0, "m_PathID": ms_atlas_pid}
        at["m_Name"] = atlas_name
        at["material"] = {"m_FileID": 0, "m_PathID": mat_pid}
        at["mPixelSize"] = 1.0
        at["mReplacement"] = {"m_FileID": 0, "m_PathID": 0}
        at["mCoordinates"] = 0
        at["sprites"] = []
        at["mSprites"] = [
            {
                "name": sprite_name,
                "x": 0,
                "y": 294,
                "width": 1024,
                "height": 730,
                "borderLeft": 0,
                "borderRight": 0,
                "borderTop": 0,
                "borderBottom": 0,
                "paddingLeft": 0,
                "paddingRight": 0,
                "paddingTop": 0,
                "paddingBottom": 0,
            }
        ]
        o_amb.save_typetree(at)
        keep_pids.update({tex_pid, mat_pid, ago_pid, atf_pid, amb_pid})
        return amb_pid

    atlases_01 = [build_town_atlas(t, "01") for t in ("Sun", "Twilight", "Night")]
    atlases_02 = [build_town_atlas(t, "02") for t in ("Sun", "Twilight", "Night")]

    # Build Prefab Hierarchy:
    #   TownMap_Map_01 (Transform, Game_TownMap_Atlas, Animation, AnimationController)
    #     -> NGUI_Root (Transform scale=0.003125, UIPanel depth=0)
    #         -> BG_Sprite (UISprite 1140x813 depth=-10 Map_Town_01_01)
    #         -> FG_Sprite (UISprite 1140x813 depth=-5  Map_Town_01_02)
    root_go_pid = alloc_pid()
    root_tf_pid = alloc_pid()
    root_tma_pid = alloc_pid()
    root_anim_pid = alloc_pid()
    root_ac_pid = alloc_pid()

    ngui_go_pid = alloc_pid()
    ngui_tf_pid = alloc_pid()
    ngui_panel_pid = alloc_pid()

    bg_go_pid = alloc_pid()
    bg_tf_pid = alloc_pid()
    bg_sp_pid = alloc_pid()

    fg_go_pid = alloc_pid()
    fg_tf_pid = alloc_pid()
    fg_sp_pid = alloc_pid()

    cam_go_pid = alloc_pid()
    cam_tf_pid = alloc_pid()
    cam_comp_pid = alloc_pid()
    cam_uic_pid = alloc_pid()
    cam_resizer_pid = alloc_pid()
    cam_aspect_pid = alloc_pid()

    # Root GO
    o_rgo = _clone_sf_object(sf, tpl_go, root_go_pid)
    rg = copy.deepcopy(tpl_go.read_typetree())
    rg["m_Name"] = "TownMap_Map_01"
    rg["m_Layer"] = 21
    rg["m_IsActive"] = True
    rg["m_Component"] = [
        {"component": {"m_FileID": 0, "m_PathID": root_tf_pid}},
        {"component": {"m_FileID": 0, "m_PathID": root_tma_pid}},
        {"component": {"m_FileID": 0, "m_PathID": root_anim_pid}},
        {"component": {"m_FileID": 0, "m_PathID": root_ac_pid}},
    ]
    o_rgo.save_typetree(rg)

    o_rtf = _clone_sf_object(sf, tpl_tf, root_tf_pid)
    rtf = copy.deepcopy(tpl_tf.read_typetree())
    rtf["m_GameObject"] = {"m_FileID": 0, "m_PathID": root_go_pid}
    rtf["m_LocalRotation"] = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
    rtf["m_LocalPosition"] = {"x": 0.0, "y": 0.0, "z": 0.0}
    rtf["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
    rtf["m_Children"] = [
        {"m_FileID": 0, "m_PathID": ngui_tf_pid},
        {"m_FileID": 0, "m_PathID": cam_tf_pid},
    ]
    rtf["m_Father"] = {"m_FileID": 0, "m_PathID": 0}
    rtf["m_RootOrder"] = 0
    o_rtf.save_typetree(rtf)

    _add_typed_mb(
        sf,
        tpl_atlas,
        root_tma_pid,
        tid_tma,
        st_tma,
        {
            "m_GameObject": {"m_FileID": 0, "m_PathID": root_go_pid},
            "m_Enabled": 1,
            "m_Script": {"m_FileID": 0, "m_PathID": ms_tma_pid},
            "m_Name": "",
            "m_asAtlas01": [{"m_FileID": 0, "m_PathID": p} for p in atlases_01],
            "m_asAtlas02": [{"m_FileID": 0, "m_PathID": p} for p in atlases_02],
        },
    )

    o_anim = _clone_sf_object(sf, tpl_anim, root_anim_pid)
    anm = copy.deepcopy(tpl_anim.read_typetree())
    anm["m_GameObject"] = {"m_FileID": 0, "m_PathID": root_go_pid}
    anm["m_Enabled"] = 1
    anm["m_Animation"] = {"m_FileID": 0, "m_PathID": clip_in_pid}
    anm["m_Animations"] = [
        {"m_FileID": 0, "m_PathID": clip_in_pid},
        {"m_FileID": 0, "m_PathID": clip_out_pid},
    ]
    anm["m_WrapMode"] = 0
    anm["m_PlayAutomatically"] = False
    o_anim.save_typetree(anm)

    _add_typed_mb(
        sf,
        tpl_atlas,
        root_ac_pid,
        tid_ac,
        st_ac,
        {
            "m_GameObject": {"m_FileID": 0, "m_PathID": root_go_pid},
            "m_Enabled": 1,
            "m_Script": {"m_FileID": 0, "m_PathID": ms_ac_pid},
            "m_Name": "",
            "debugPlay_In": 0,
            "debugPlay_Out": 0,
            "inAnimationClip": {"m_FileID": 0, "m_PathID": clip_in_pid},
            "outAnimationClip": {"m_FileID": 0, "m_PathID": clip_out_pid},
            "inSE": {"m_FileID": 0, "m_PathID": 0},
            "outSE": {"m_FileID": 0, "m_PathID": 0},
            "exAnimationClip": [],
            "playSpeed": 1.0,
            "checkWidgets": 1,
            "inAnimationStart": 0,
            "animData": {"m_FileID": 0, "m_PathID": root_anim_pid},
            "sendObj": {"m_FileID": 0, "m_PathID": 0},
            "OnAnimEndMethod": "",
            "insendObj": {"m_FileID": 0, "m_PathID": 0},
            "OninAnimEndMethod": "",
        },
    )

    # NGUI_Root child (name MUST contain "NGUI"; scale=2/640=0.003125 maps NGUI px 1:1 to orthoSize=1 camera!)
    o_ngo = _clone_sf_object(sf, tpl_go, ngui_go_pid)
    ng = copy.deepcopy(tpl_go.read_typetree())
    ng["m_Name"] = "NGUI_Root"
    ng["m_Layer"] = 21
    ng["m_IsActive"] = True
    ng["m_Component"] = [
        {"component": {"m_FileID": 0, "m_PathID": ngui_tf_pid}},
        {"component": {"m_FileID": 0, "m_PathID": ngui_panel_pid}},
    ]
    o_ngo.save_typetree(ng)

    o_ntf = _clone_sf_object(sf, tpl_tf, ngui_tf_pid)
    ntf = copy.deepcopy(tpl_tf.read_typetree())
    ntf["m_GameObject"] = {"m_FileID": 0, "m_PathID": ngui_go_pid}
    ntf["m_LocalRotation"] = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
    ntf["m_LocalPosition"] = {"x": 0.0, "y": 0.0, "z": 0.0}
    ngui_scale = 2.0 / 640.0
    ntf["m_LocalScale"] = {"x": ngui_scale, "y": ngui_scale, "z": ngui_scale}
    ntf["m_Children"] = [
        {"m_FileID": 0, "m_PathID": bg_tf_pid},
        {"m_FileID": 0, "m_PathID": fg_tf_pid},
    ]
    ntf["m_Father"] = {"m_FileID": 0, "m_PathID": root_tf_pid}
    ntf["m_RootOrder"] = 0
    o_ntf.save_typetree(ntf)

    o_npn = _clone_sf_object(sf, tpl_panel, ngui_panel_pid)
    npn = copy.deepcopy(tpl_panel.read_typetree())
    npn["m_GameObject"] = {"m_FileID": 0, "m_PathID": ngui_go_pid}
    npn["m_Enabled"] = 1
    npn["m_Script"] = {"m_FileID": 0, "m_PathID": ms_panel_pid}
    npn["m_Name"] = ""
    npn["mDepth"] = 0
    npn["mSortingOrder"] = 0
    npn["mClipping"] = 0
    npn["mAlpha"] = 1.0
    o_npn.save_typetree(npn)

    def build_layer_sprite(go_pid: int, tf_pid: int, sp_pid: int, name: str, atlas_pid: int, sp_name: str, depth: int, order: int, z_pos: float) -> None:
        o_g = _clone_sf_object(sf, tpl_go, go_pid)
        g = copy.deepcopy(tpl_go.read_typetree())
        g["m_Name"] = name
        g["m_Layer"] = 21
        g["m_IsActive"] = True
        g["m_Component"] = [
            {"component": {"m_FileID": 0, "m_PathID": tf_pid}},
            {"component": {"m_FileID": 0, "m_PathID": sp_pid}},
        ]
        o_g.save_typetree(g)

        o_t = _clone_sf_object(sf, tpl_tf, tf_pid)
        tf = copy.deepcopy(tpl_tf.read_typetree())
        tf["m_GameObject"] = {"m_FileID": 0, "m_PathID": go_pid}
        tf["m_LocalRotation"] = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
        tf["m_LocalPosition"] = {"x": 0.0, "y": -30.0, "z": float(z_pos)}
        tf["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
        tf["m_Children"] = []
        tf["m_Father"] = {"m_FileID": 0, "m_PathID": ngui_tf_pid}
        tf["m_RootOrder"] = order
        o_t.save_typetree(tf)

        o_s = _clone_sf_object(sf, tpl_sprite, sp_pid)
        sp = copy.deepcopy(tpl_sprite.read_typetree())
        sp["m_GameObject"] = {"m_FileID": 0, "m_PathID": go_pid}
        sp["m_Enabled"] = 1
        sp["m_Script"] = {"m_FileID": 0, "m_PathID": ms_sprite_pid}
        sp["m_Name"] = ""
        sp["leftAnchor"]["target"] = {"m_FileID": 0, "m_PathID": 0}
        sp["rightAnchor"]["target"] = {"m_FileID": 0, "m_PathID": 0}
        sp["bottomAnchor"]["target"] = {"m_FileID": 0, "m_PathID": 0}
        sp["topAnchor"]["target"] = {"m_FileID": 0, "m_PathID": 0}
        sp["mColor"] = {"r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0}
        sp["mPivot"] = 4  # Center
        sp["mWidth"] = 1140
        sp["mHeight"] = 813  # Preserves exact 1024:730 aspect ratio!
        sp["mDepth"] = depth
        sp["mAtlas"] = {"m_FileID": 0, "m_PathID": atlas_pid}
        sp["mSpriteName"] = sp_name
        o_s.save_typetree(sp)

    build_layer_sprite(bg_go_pid, bg_tf_pid, bg_sp_pid, "BG_Sprite", atlases_01[0], "Map_Town_01_01", -10, 0, 640.0)
    build_layer_sprite(fg_go_pid, fg_tf_pid, fg_sp_pid, "FG_Sprite", atlases_02[0], "Map_Town_01_02", -5, 1, -320.0)

    # TownMap_Camera GO (active Layer-21 ortho Camera + UICamera + System_CameraResizer_NGUI + CameraAspect)
    # Needed because FieldRoot_TownMap's own Camera & Camera_NGUI have m_IsActive=0 in OG APK.
    o_cgo = _clone_sf_object(sf, tpl_go, cam_go_pid)
    cg = copy.deepcopy(tpl_go.read_typetree())
    cg["m_Name"] = "TownMap_Camera"
    cg["m_Layer"] = 21
    cg["m_IsActive"] = True
    cg["m_Component"] = [
        {"component": {"m_FileID": 0, "m_PathID": cam_tf_pid}},
        {"component": {"m_FileID": 0, "m_PathID": cam_comp_pid}},
        {"component": {"m_FileID": 0, "m_PathID": cam_uic_pid}},
        {"component": {"m_FileID": 0, "m_PathID": cam_resizer_pid}},
        {"component": {"m_FileID": 0, "m_PathID": cam_aspect_pid}},
    ]
    o_cgo.save_typetree(cg)

    o_ctf = _clone_sf_object(sf, tpl_tf, cam_tf_pid)
    ctf = copy.deepcopy(tpl_tf.read_typetree())
    ctf["m_GameObject"] = {"m_FileID": 0, "m_PathID": cam_go_pid}
    ctf["m_LocalRotation"] = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
    ctf["m_LocalPosition"] = {"x": 0.0, "y": 0.0, "z": 0.0}
    ctf["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
    ctf["m_Children"] = []
    ctf["m_Father"] = {"m_FileID": 0, "m_PathID": root_tf_pid}
    ctf["m_RootOrder"] = 1
    o_ctf.save_typetree(ctf)

    o_cam = _clone_sf_object(sf, tpl_tf, cam_comp_pid, type_id=tid_cam, serialized_type=st_cam)
    o_cam.class_id = 20
    o_cam.type = ClassIDType.Camera
    cam_tree = {
        "m_GameObject": {"m_FileID": 0, "m_PathID": cam_go_pid},
        "m_Enabled": 1,
        "m_ClearFlags": 3,
        "m_BackGroundColor": {"r": 0.5, "g": 0.5, "b": 0.5, "a": 1.0},
        "m_NormalizedViewPortRect": {"x": 0.0, "y": 0.0, "width": 1.0, "height": 1.0},
        "near clip plane": -10.0,
        "far clip plane": 10.0,
        "field of view": 60.0,
        "orthographic": True,
        "orthographic size": 1.0,
        "m_Depth": 80.0,
        "m_CullingMask": {"m_Bits": 2097152},
        "m_RenderingPath": -1,
        "m_TargetTexture": {"m_FileID": 0, "m_PathID": 0},
        "m_TargetDisplay": 0,
        "m_TargetEye": 3,
        "m_HDR": False,
        "m_AllowMSAA": True,
        "m_AllowDynamicResolution": False,
        "m_ForceIntoRT": False,
        "m_OcclusionCulling": True,
        "m_StereoConvergence": 10.0,
        "m_StereoSeparation": 0.022,
    }
    w_cam = EndianBinaryWriter(endian=sf.header.endian)
    write_typetree(cam_tree, st_cam.node, w_cam)
    assert len(w_cam.bytes) == 120, f"Unexpected Camera serialized size: {len(w_cam.bytes)}"
    o_cam.data = w_cam.bytes
    o_cam.byte_size = len(w_cam.bytes)
    o_cam.reader = EndianBinaryReader(w_cam.bytes, endian=sf.header.endian)
    sf.mark_changed()

    o_uic = _add_typed_mb(
        sf,
        tpl_atlas,
        cam_uic_pid,
        tid_uic,
        st_uic,
        {
            "m_GameObject": {"m_FileID": 0, "m_PathID": cam_go_pid},
            "m_Enabled": 1,
            "m_Script": {"m_FileID": 0, "m_PathID": ms_uic_pid},
            "m_Name": "",
            "eventType": 1,
            "eventsGoToColliders": 0,
            "eventReceiverMask": {"m_Bits": 2097152},
            "processEventsIn": 0,
            "debug": 0,
            "useMouse": 1,
            "useTouch": 1,
            "allowMultiTouch": 1,
            "useKeyboard": 1,
            "useController": 1,
            "stickyTooltip": 1,
            "tooltipDelay": 1.0,
            "longPressTooltip": 0,
            "mouseDragThreshold": 4.0,
            "mouseClickThreshold": 10.0,
            "touchDragThreshold": 40.0,
            "touchClickThreshold": 40.0,
            "rangeDistance": -1.0,
            "horizontalAxisName": "Horizontal",
            "verticalAxisName": "Vertical",
            "horizontalPanAxisName": "",
            "verticalPanAxisName": "",
            "scrollAxisName": "Mouse ScrollWheel",
            "commandClick": 1,
            "submitKey0": 13,
            "submitKey1": 330,
            "cancelKey0": 27,
            "cancelKey1": 331,
            "autoHideCursor": 1,
        },
    )
    assert o_uic.byte_size == 188, f"Unexpected UICamera serialized size: {o_uic.byte_size}"

    _add_typed_mb(
        sf,
        tpl_atlas,
        cam_resizer_pid,
        tid_resizer,
        st_resizer,
        {
            "m_GameObject": {"m_FileID": 0, "m_PathID": cam_go_pid},
            "m_Enabled": 1,
            "m_Script": {"m_FileID": 0, "m_PathID": ms_resizer_pid},
            "m_Name": "",
        },
    )
    _add_typed_mb(
        sf,
        tpl_atlas,
        cam_aspect_pid,
        tid_aspect,
        st_aspect,
        {
            "m_GameObject": {"m_FileID": 0, "m_PathID": cam_go_pid},
            "m_Enabled": 1,
            "m_Script": {"m_FileID": 0, "m_PathID": ms_aspect_pid},
            "m_Name": "",
        },
    )

    keep_pids.update({
        root_go_pid, root_tf_pid, root_tma_pid, root_anim_pid, root_ac_pid,
        ngui_go_pid, ngui_tf_pid, ngui_panel_pid,
        bg_go_pid, bg_tf_pid, bg_sp_pid,
        fg_go_pid, fg_tf_pid, fg_sp_pid,
        cam_go_pid, cam_tf_pid, cam_comp_pid, cam_uic_pid, cam_resizer_pid, cam_aspect_pid,
    })

    for pid in list(objs.keys()):
        if pid not in keep_pids:
            del objs[pid]

    preload = [{"m_FileID": 0, "m_PathID": pid} for pid in sorted(keep_pids) if pid != tpl_ab.path_id]
    ab = copy.deepcopy(tpl_ab.read_typetree())
    ab["m_Name"] = lower_map
    ab["m_AssetBundleName"] = lower_map
    ab["m_PreloadTable"] = preload
    ab["m_Container"] = [
        [
            f"assets/assetbundles/{vl_map.lower()}.prefab",
            {"preloadIndex": 0, "preloadSize": len(preload), "asset": {"m_FileID": 0, "m_PathID": root_go_pid}},
        ]
    ]
    tpl_ab.save_typetree(ab)

    rename_single_cab(env, lower_map)
    map_bytes = env.file.save(packer="lz4")
    (out_dir / out_map).write_bytes(map_bytes)
    manifest[vl_map] = {
        "md5File": out_map,
        "contentHash": md5_hex(map_bytes),
        "size": len(map_bytes),
        "timing": 0,
        "required": 0,
    }

    # ------------------------------------------------------------------
    # 2) Game/TownMap/Data/townmap_spotdata_01.dat
    # ------------------------------------------------------------------
    vl_spot = vl_all_paths.get("game/townmap/data/townmap_spotdata_01", "Game/TownMap/Data/townmap_spotdata_01")
    rel_spot = f"{vl_spot}.dat"
    lower_spot = rel_spot.lower()
    out_spot = md5_hex(rel_spot)

    env_s = UnityPy.load(tpl_bytes)
    sfs = [v for v in env_s.file.files.values() if hasattr(v, "types")][0]
    sobjs = sfs.objects
    s_ab = next(o for o in sobjs.values() if o.type.name == "AssetBundle")
    s_go = next(o for o in sobjs.values() if o.type.name == "GameObject")
    s_tf = next(o for o in sobjs.values() if o.type.name == "Transform")
    s_atlas = next(o for o in sobjs.values() if o.type.name == "MonoBehaviour" and "mSprites" in o.read_typetree())
    s_ms = next(o for o in sobjs.values() if o.type.name == "MonoScript")

    s_keep = {s_ab.path_id}
    for st in sfs.script_types:
        s_keep.add(st.local_identifier_in_file)

    s_next = 100
    def s_alloc() -> int:
        nonlocal s_next
        s_next += 1
        while s_next in sobjs or s_next in s_keep:
            s_next += 1
        return s_next

    ms_sd_pid, tid_sd, st_sd = _register_custom_script(
        sfs,
        s_ms,
        s_atlas.serialized_type,
        s_alloc(),
        "Game_PaperMap_SpotData",
        "9b77e15110d664ae17445ee591f8acd9",
        [
            _tt_node("int", "m_linkSpotId", 4, 0, 0x0),
            _tt_node("int", "m_spotKind", 4, 0, 0x0),
            _tt_node("int", "m_NpcId", 4, 0, 0x0),
            _tt_str("m_advName"),
            _tt_node("int", "m_npcScale", 4, 0, 0x0),
        ],
    )
    s_keep.add(ms_sd_pid)

    sroot_go_pid = s_alloc()
    sroot_tf_pid = s_alloc()
    s_keep.update({sroot_go_pid, sroot_tf_pid})

    # Spots mapped cleanly to Map_Town_01_Sun_01.png landmarks in camera world coords (x in [-1.778, 1.778], y in [-1, 1])
    spot_defs = [
        # (name, x, y, linkSpotId, spotKind [0=NPC,1=Inn,2=QuestBoard,3=Back,4=Shop], npcId, advName, npcScale)
        ("Spot_Back", -1.48, -0.78, 0, 3, -1, "", 140),
        ("Spot_Shop", -1.05, -0.78, 1, 4, 2002, "", 110),
        ("Spot_Inn", -0.56, -0.08, 2, 1, -1, "", 140),
        ("Spot_NPC_Villager1", -0.22, -0.72, 5, 0, 9000, "village_0101", 110),
        ("Spot_NPC_Bilberry", 0.22, -0.66, 4, 0, 2004, "village_01", 115),
        ("Spot_NPC_Villager2", 0.62, -0.68, 6, 0, 9001, "village_0102", 110),
        ("Spot_NPC_Student", 0.96, -0.76, 7, 0, 9050, "village_0103", 108),
        ("Spot_QuestBoard", 1.26, -0.10, 3, 2, -1, "", 140),
    ]

    child_tf_pids: list[dict] = []
    for order_idx, (sname, sx, sy, link_id, kind, npc_id, adv_name, npc_scale) in enumerate(spot_defs):
        g_pid = s_alloc()
        t_pid = s_alloc()
        m_pid = s_alloc()
        s_keep.update({g_pid, t_pid, m_pid})
        child_tf_pids.append({"m_FileID": 0, "m_PathID": t_pid})

        o_g = _clone_sf_object(sfs, s_go, g_pid)
        g = copy.deepcopy(s_go.read_typetree())
        g["m_Name"] = sname
        g["m_Layer"] = 21
        g["m_IsActive"] = True
        g["m_Component"] = [
            {"component": {"m_FileID": 0, "m_PathID": t_pid}},
            {"component": {"m_FileID": 0, "m_PathID": m_pid}},
        ]
        o_g.save_typetree(g)

        o_t = _clone_sf_object(sfs, s_tf, t_pid)
        tf = copy.deepcopy(s_tf.read_typetree())
        tf["m_GameObject"] = {"m_FileID": 0, "m_PathID": g_pid}
        tf["m_LocalRotation"] = {"x": 0.0, "y": 1.0, "z": 0.0, "w": 0.0} if kind in (0, 4) else {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
        tf["m_LocalPosition"] = {"x": float(sx), "y": float(sy), "z": 0.0}
        tf["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
        tf["m_Children"] = []
        tf["m_Father"] = {"m_FileID": 0, "m_PathID": sroot_tf_pid}
        tf["m_RootOrder"] = order_idx
        o_t.save_typetree(tf)

        _add_typed_mb(
            sfs,
            s_atlas,
            m_pid,
            tid_sd,
            st_sd,
            {
                "m_GameObject": {"m_FileID": 0, "m_PathID": g_pid},
                "m_Enabled": 1,
                "m_Script": {"m_FileID": 0, "m_PathID": ms_sd_pid},
                "m_Name": "",
                "m_linkSpotId": link_id,
                "m_spotKind": kind,
                "m_NpcId": npc_id,
                "m_advName": adv_name,
                "m_npcScale": npc_scale,
            },
        )

    o_sr = _clone_sf_object(sfs, s_go, sroot_go_pid)
    sr = copy.deepcopy(s_go.read_typetree())
    sr["m_Name"] = "TownMap_SpotData_01"
    sr["m_Layer"] = 21
    sr["m_IsActive"] = True
    sr["m_Component"] = [{"component": {"m_FileID": 0, "m_PathID": sroot_tf_pid}}]
    o_sr.save_typetree(sr)

    o_srt = _clone_sf_object(sfs, s_tf, sroot_tf_pid)
    srt = copy.deepcopy(s_tf.read_typetree())
    srt["m_GameObject"] = {"m_FileID": 0, "m_PathID": sroot_go_pid}
    srt["m_LocalRotation"] = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}
    srt["m_LocalPosition"] = {"x": 0.0, "y": 0.0, "z": 0.0}
    srt["m_LocalScale"] = {"x": 1.0, "y": 1.0, "z": 1.0}
    srt["m_Children"] = child_tf_pids
    srt["m_Father"] = {"m_FileID": 0, "m_PathID": 0}
    srt["m_RootOrder"] = 0
    o_srt.save_typetree(srt)

    for pid in list(sobjs.keys()):
        if pid not in s_keep:
            del sobjs[pid]

    spreload = [{"m_FileID": 0, "m_PathID": pid} for pid in sorted(s_keep) if pid != s_ab.path_id]
    sab = copy.deepcopy(s_ab.read_typetree())
    sab["m_Name"] = lower_spot
    sab["m_AssetBundleName"] = lower_spot
    sab["m_PreloadTable"] = spreload
    sab["m_Container"] = [
        [
            f"assets/assetbundles/{vl_spot.lower()}.prefab",
            {"preloadIndex": 0, "preloadSize": len(spreload), "asset": {"m_FileID": 0, "m_PathID": sroot_go_pid}},
        ]
    ]
    s_ab.save_typetree(sab)

    rename_single_cab(env_s, lower_spot)
    spot_bytes = env_s.file.save(packer="lz4")
    (out_dir / out_spot).write_bytes(spot_bytes)
    manifest[vl_spot] = {
        "md5File": out_spot,
        "contentHash": md5_hex(spot_bytes),
        "size": len(spot_bytes),
        "timing": 0,
        "required": 0,
    }
    print(f"  TownMap_01 bundles built: map={len(map_bytes):,}B, spotdata={len(spot_bytes):,}B (8 spots)")
    return 2


def pack_fsb5_pcm16(pcm: bytes, seed: bytes, sample_rate: int = 24000, freq_idx: int = 6) -> tuple[bytes, int, int]:
    """Wrap raw mono PCM16 LE samples into an FMOD FSB5 container."""
    nsamp = len(pcm) // 2
    fsb_hdr = struct.pack(
        "<4sIIIIIIII16s8s",
        b"FSB5",
        1,
        1,
        8,
        0,
        len(pcm),
        2,
        0,
        0,
        hashlib.md5(seed).digest(),
        b"\x00" * 8,
    )
    sh_val = (0) | (freq_idx << 1) | (0 << 5) | (0 << 6) | (nsamp << 34)
    return fsb_hdr + struct.pack("<Q", sh_val) + pcm, nsamp, sample_rate


def build_silent_fsb5_pcm16(seed: bytes, nsamp: int = 2208) -> bytes:
    """Build a valid 0.05s silent FMOD FSB5 PCM16 sample (44100 Hz, 1ch)."""
    fsb, _, _ = pack_fsb5_pcm16(b"\x00" * (nsamp * 2), seed, sample_rate=44100, freq_idx=8)
    return fsb


def build_fsb5_pcm16_from_m4a(
    ffmpeg_exe: str,
    m4a_path: Path | None,
    seed: bytes,
    sample_rate: int = 24000,
    freq_idx: int = 6,
) -> tuple[bytes, int, int, bool]:
    """Transcode a source .m4a voice clip into mono PCM16 FSB5 (24000 Hz), with silent fallback."""
    if m4a_path is not None and m4a_path.exists():
        try:
            pcm = subprocess.check_output(
                [
                    ffmpeg_exe,
                    "-v",
                    "error",
                    "-i",
                    str(m4a_path),
                    "-f",
                    "s16le",
                    "-acodec",
                    "pcm_s16le",
                    "-ac",
                    "1",
                    "-ar",
                    str(sample_rate),
                    "-",
                ]
            )
            if len(pcm) >= 2:
                fsb, nsamp, sr = pack_fsb5_pcm16(pcm, seed, sample_rate=sample_rate, freq_idx=freq_idx)
                return fsb, nsamp, sr, True
        except Exception as exc:
            print(f"  [WARN] ffmpeg failed for {m4a_path.name}: {exc}")
    return build_silent_fsb5_pcm16(seed), 2208, 44100, False


def _collect_ch12_quest_adv_folders(master_quest_json: Path) -> set[str]:
    """Return lowercase ADV folder names used by Ch.1-3 Main/Side and starter Chara (1,3,4,5) quests."""
    folders: set[str] = {
        "sq_03_010", "sq_03_020", "sq_03_025", "sq_03_030", "sq_03_040",
        "sq_04_010", "sq_04_020", "sq_04_030", "sq_04_035", "sq_04_040",
        "sq_05_010", "sq_05_020", "sq_05_030", "sq_05_040",
        "sq_06_010", "sq_06_020", "sq_06_030",
        "sq_07_010", "sq_07_020",
        "sq_08_010", "sq_08_020", "sq_08_030",
        "sq_09_010",
        "sq_10_010", "sq_10_020", "sq_10_030",
    }
    if not master_quest_json.exists():
        return folders
    try:
        data = json.loads(master_quest_json.read_text(encoding="utf-8-sig"))
        qlist = data.get("m_vList") or data.get("List") or []
        for q in qlist:
            cat = q.get("CATEG")
            ch = q.get("CHAPTER")
            chara = q.get("CHARA")
            if (cat in (1, 2) and ch in (1, 2, 3)) or (cat == 5 and chara in (1, 3, 4, 5)):
                for npc in q.get("NPC_FD") or []:
                    adv = (npc.get("ADV") or "").strip()
                    if adv:
                        folders.add(adv.lower())
    except Exception as exc:
        print(f"  [WARN] Could not parse quest.json for voice folders: {exc}")
    return folders


def build_mirror_clone_bundles(
    en_obb_assets_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> int:
    """Clone the 8 missing Mirror World 106/107 MapArea scenes + 2 BattleArea prefabs
    from read-only EN OBB 06/07 originals into CustomBundles/ (Phase 3E Decision 5A-A).
    Note: Game_Sunlight_FilterManager applies the purple Mirror filter automatically on IsHardMode==1 areas."""
    scene_pairs = [
        ("maparea_06_001", "maparea_106_001", "MapArea_06_001", "MapArea_106_001"),
        ("maparea_06_002", "maparea_106_002", "MapArea_06_002", "MapArea_106_002"),
        ("maparea_06_003", "maparea_106_003", "MapArea_06_003", "MapArea_106_003"),
        ("maparea_06_101_dun", "maparea_106_101_dun", "MapArea_06_101_Dun", "MapArea_106_101_Dun"),
        ("maparea_06_102_dun", "maparea_106_102_dun", "MapArea_06_102_Dun", "MapArea_106_102_Dun"),
        ("maparea_07_002", "maparea_107_002", "MapArea_07_002", "MapArea_107_002"),
        ("maparea_07_003", "maparea_107_003", "MapArea_07_003", "MapArea_107_003"),
        ("maparea_07_101_dun", "maparea_107_101_dun", "MapArea_07_101_Dun", "MapArea_107_101_Dun"),
    ]
    battle_pairs = [
        ("battlearea_0060001", "battlearea_1060001", "BattleArea_0060001", "BattleArea_1060001"),
        ("battlearea_dun0070002", "battlearea_dun1070002", "BattleArea_Dun0070002", "BattleArea_Dun1070002"),
    ]
    built = 0
    seen_scene_keys: set[str] = set()

    for src_low, dst_low, src_pas, dst_pas in scene_pairs:
        src_file = en_obb_assets_dir / "Scene" / "MapArea" / f"{src_low}.dat"
        if not src_file.exists():
            raise FileNotFoundError(f"Missing EN OBB source scene: {src_file}")
        rel_no_ext = f"Scene/MapArea/{dst_low}"
        vl_key = vl_all_paths.get(rel_no_ext.lower(), rel_no_ext)
        rel_dat = f"{vl_key}.dat"
        lower_dat = rel_dat.lower()
        out_name = md5_hex(rel_dat)

        env = UnityPy.load(src_file.read_bytes())
        old_scene_key = f"BuildPlayer-{src_pas}"
        new_scene_key = f"BuildPlayer-{dst_pas}"
        old_shared_key = f"{old_scene_key}.sharedAssets"
        new_shared_key = f"{new_scene_key}.sharedAssets"

        # Rename internal scene/sharedAssets files & rewrite externals
        new_files: dict[str, object] = {}
        for fk, fobj in list(env.file.files.items()):
            nk = fk
            if fk.lower() == old_scene_key.lower():
                nk = new_scene_key
            elif fk.lower() == old_shared_key.lower():
                nk = new_shared_key
            elif src_pas.lower() in fk.lower():
                nk = re.sub(re.escape(src_pas), dst_pas, fk, flags=re.IGNORECASE)
            if hasattr(fobj, "name"):
                fobj.name = nk
            for ext in getattr(fobj, "externals", []):
                if hasattr(ext, "path") and isinstance(ext.path, str) and src_pas.lower() in ext.path.lower():
                    ext.path = re.sub(re.escape(src_pas), dst_pas, ext.path, flags=re.IGNORECASE).lower()
                if hasattr(ext, "name") and isinstance(ext.name, str) and src_pas.lower() in ext.name.lower():
                    ext.name = re.sub(re.escape(src_pas), dst_pas, ext.name, flags=re.IGNORECASE).lower()
            new_files[nk] = fobj
        env.file.files = new_files

        # DEBT-002: DO NOT call rename_single_cab() on scene_pairs — that rewrites only keys[0]
        # (.sharedAssets) and breaks archive:/buildplayer-*.sharedassets references inside the scene.
        # Keep native Unity scene format (m_AssetBundleName="" and m_PreloadTable length 0) and assert integrity.
        lower_keys = [k.lower() for k in env.file.files.keys()]
        if len(lower_keys) != len(set(lower_keys)):
            raise ValueError(f"Duplicate internal scene keys in {vl_key}: {list(env.file.files.keys())}")
        if new_scene_key not in env.file.files or new_shared_key not in env.file.files:
            raise ValueError(
                f"Expected {new_scene_key} + {new_shared_key} in {vl_key}, got {list(env.file.files.keys())}"
            )
        overlap = seen_scene_keys.intersection(lower_keys)
        if overlap:
            raise ValueError(f"Internal scene key collision across mirror_clone in {vl_key}: {sorted(overlap)}")
        expected_shared_ext_path = f"archive:/{new_scene_key.lower()}/{new_shared_key.lower()}"
        for fk, fobj in env.file.files.items():
            if src_pas.lower() in fk.lower():
                raise ValueError(f"Source scene key {src_pas} leaked into {vl_key}: {fk}")
            for ext in getattr(fobj, "externals", []):
                ep = getattr(ext, "path", "") or ""
                en = getattr(ext, "name", "") or ""
                if src_pas.lower() in ep.lower() or src_pas.lower() in en.lower():
                    raise ValueError(f"Source external ref {src_pas} leaked into {vl_key} ({fk}): path={ep!r}, name={en!r}")
                if "buildplayer-" in ep.lower() and ep != expected_shared_ext_path:
                    raise ValueError(
                        f"Mismatched scene sharedAssets external path in {vl_key} ({fk}): got {ep!r}, expected {expected_shared_ext_path!r}"
                    )
                if "buildplayer-" in en.lower() and en != new_shared_key.lower():
                    raise ValueError(
                        f"Mismatched scene sharedAssets external name in {vl_key} ({fk}): got {en!r}, expected {new_shared_key.lower()!r}"
                    )
        seen_scene_keys.update(lower_keys)

        for obj in env.objects:
            if obj.type.name == "AssetBundle":
                tt = obj.read_typetree()
                tt["m_Name"] = lower_dat
                if tt.get("m_AssetBundleName", "") != "":
                    raise ValueError(
                        f"Unexpected non-empty m_AssetBundleName on native scene {vl_key}: {tt.get('m_AssetBundleName')!r}"
                    )
                tt["m_Container"] = [
                    [f"Assets/AssetBundles/Scene/MapArea/{dst_pas}.unity", pair[1]]
                    for pair in tt["m_Container"]
                ]
                obj.save_typetree(tt)
                break

        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)
        manifest[vl_key] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }
        built += 1
        print(f"  Cloned scene {src_low} -> {vl_key} ({out_name}, {len(out_bytes):,} B)")

    for src_low, dst_low, src_pas, dst_pas in battle_pairs:
        src_file = en_obb_assets_dir / "Game" / "Field" / "BattleArea" / f"{src_low}.dat"
        if not src_file.exists():
            raise FileNotFoundError(f"Missing EN OBB source battlearea: {src_file}")
        rel_no_ext = f"Game/Field/BattleArea/{dst_low}"
        vl_key = vl_all_paths.get(rel_no_ext.lower(), rel_no_ext)
        rel_dat = f"{vl_key}.dat"
        lower_dat = rel_dat.lower()
        out_name = md5_hex(rel_dat)

        env = UnityPy.load(src_file.read_bytes())
        for obj in env.objects:
            if obj.type.name == "AssetBundle":
                tt = obj.read_typetree()
                tt["m_Name"] = lower_dat
                tt["m_AssetBundleName"] = lower_dat
                tt["m_Container"] = [
                    [f"assets/assetbundles/game/field/battlearea/{dst_low}.prefab", pair[1]]
                    for pair in tt["m_Container"]
                ]
                obj.save_typetree(tt)
            elif obj.type.name == "GameObject":
                tt = obj.read_typetree()
                if tt.get("m_Name", "").lower() == src_pas.lower():
                    tt["m_Name"] = dst_pas
                    obj.save_typetree(tt)

        rename_single_cab(env, lower_dat)
        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)
        manifest[vl_key] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }
        built += 1
        print(f"  Cloned battlearea {src_low} -> {vl_key} ({out_name}, {len(out_bytes):,} B)")

    return built


def build_adv_voice_bundles(
    cache_dir: Path,
    voices_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
    master_quest_json: Path = DEFAULT_MASTER_QUEST_JSON,
    en_obb_assets_dir: Path | None = None,
) -> tuple[int, int]:
    """Build real PCM16 AudioClip bundles from JP .m4a voices for Tutorial & Ch.1-52 / Mirror / CQ / EXQT ADV entries.
    Skips voices already present in PC Cache, read-only EN OBB, or existing CustomBundles/."""
    tpl_path = cache_dir / md5_hex("Sound/Vo/ADV/MQ_28_040/hero_m_229.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing ADV voice template bundle: {tpl_path}")
    tpl_bytes = tpl_path.read_bytes()

    voice_map = {p.stem.lower(): p for p in voices_dir.glob("*.m4a")} if voices_dir.exists() else {}
    ch12_adv_folders = _collect_ch12_quest_adv_folders(master_quest_json)
    ffmpeg_exe = imageio_ffmpeg.get_ffmpeg_exe()

    # Pre-index EN OBB Sound/Vo/ADV so we never waste time rebuilding identical Japanese voices
    en_vo_set: set[str] = set()
    if en_obb_assets_dir is not None:
        vo_root = en_obb_assets_dir / "Sound" / "Vo" / "ADV"
        if vo_root.exists():
            for p in vo_root.rglob("*.dat"):
                en_vo_set.add(str(p.relative_to(en_obb_assets_dir)).replace("\\", "/").lower())
            print(f"  Indexed {len(en_vo_set)} existing EN OBB Sound/Vo/ADV bundles (will skip rebuild).")

    jobs: list[tuple[str, str, str, str, str, Path | None]] = []
    skipped_existing = 0
    for vl_path in sorted(vl_all_paths.values()):
        parts = vl_path.split("/")
        if len(parts) < 5:
            continue
        if not vl_path.lower().startswith("sound/vo/adv/"):
            continue
        folder_low = parts[3].lower()
        is_ch13_core = folder_low.startswith(("mq_01_", "mq_02_", "mq_03_")) or folder_low in ch12_adv_folders
        is_phase3_scope = folder_low.startswith(("mq_", "sq_", "cq_", "ev_028", "exqt_")) or not folder_low.startswith(("ev_", "lg_", "sub_", "b_"))
        if not (is_ch13_core or is_phase3_scope):
            continue

        rel_dat = f"{vl_path}.dat"
        lower_dat = rel_dat.lower()
        out_name = md5_hex(rel_dat)
        if (cache_dir / out_name).exists() or lower_dat in en_vo_set:
            continue
        if vl_path in manifest and (out_dir / out_name).exists():
            skipped_existing += 1
            continue

        clip_name = vl_path.rsplit("/", 1)[-1]
        m4a_path = voice_map.get(clip_name.lower())
        # Avoid generating silent stubs for later-chapter voices that have no .m4a
        if m4a_path is None and not is_ch13_core:
            continue
        jobs.append((vl_path, rel_dat, lower_dat, out_name, clip_name, m4a_path))
    print(f"  ADV voice jobs queued={len(jobs)} (skipped already built in CustomBundles={skipped_existing}).")

    def decode_job(job: tuple[str, str, str, str, str, Path | None]):
        _, _, lower_dat, out_name, _, m4a_path = job
        return out_name, build_fsb5_pcm16_from_m4a(ffmpeg_exe, m4a_path, lower_dat.encode("utf-8"))

    decoded_by_name: dict[str, tuple[bytes, int, int, bool]] = {}
    with ThreadPoolExecutor(max_workers=8) as pool:
        for out_name, res in pool.map(decode_job, jobs):
            decoded_by_name[out_name] = res

    real_count = 0
    silent_count = 0
    for vl_path, _, lower_dat, out_name, clip_name, _ in jobs:
        fsb_pcm, nsamp, sr, is_real = decoded_by_name[out_name]
        if is_real:
            real_count += 1
        else:
            silent_count += 1

        new_cab = "CAB-" + md5_hex(lower_dat)

        env = UnityPy.load(tpl_bytes)
        for obj in env.objects:
            if obj.type.name == "AudioClip":
                t = obj.read_typetree()
                t["m_Name"] = clip_name
                t["m_Frequency"] = sr
                t["m_Channels"] = 1
                t["m_BitsPerSample"] = 16
                t["m_Length"] = nsamp / float(sr)
                t["m_CompressionFormat"] = 0
                t["m_Resource"]["m_Source"] = f"archive:/{new_cab}/{new_cab}.resource"
                t["m_Resource"]["m_Offset"] = 0
                t["m_Resource"]["m_Size"] = len(fsb_pcm)
                obj.save_typetree(t)
            elif obj.type.name == "AssetBundle":
                t = obj.read_typetree()
                t["m_Name"] = lower_dat
                t["m_AssetBundleName"] = lower_dat
                t["m_Container"] = [
                    [f"assets/assetbundles/{vl_path.lower()}.wav", pair[1]]
                    for pair in t["m_Container"]
                ]
                obj.save_typetree(t)

        old_sf_key = [k for k in env.file.files if not k.endswith(".resource")][0]
        old_res_key = old_sf_key + ".resource"
        sf = env.file.files.pop(old_sf_key)
        sf.name = new_cab
        env.file.files[new_cab] = sf
        old_res = env.file.files.pop(old_res_key)
        new_res = EndianBinaryReader(fsb_pcm)
        new_res.flags = getattr(old_res, "flags", 0)
        env.file.files[new_cab + ".resource"] = new_res

        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)

        manifest[vl_path] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }

    return real_count, silent_count


def _pack_single_resource_texture2d(job: tuple[str, Path, bytes, Path, str, str]) -> tuple[str, dict]:
    vl_path, png_path, tpl_bytes, out_dir, tex_name, container_dir = job
    rel_dat = f"{vl_path}.dat"
    out_name = md5_hex(rel_dat)
    lower_dat = rel_dat.lower()
    asset_container = f"{container_dir}/{tex_name.lower()}.png"

    env = UnityPy.load(tpl_bytes)
    img = Image.open(png_path).convert("RGBA")

    for obj in env.objects:
        if obj.type.name == "Texture2D":
            d = obj.read()
            d.m_Name = tex_name
            d.image = img
            d.save()
        elif obj.type.name == "AssetBundle":
            tree = obj.read_typetree()
            tree["m_Name"] = lower_dat
            tree["m_AssetBundleName"] = lower_dat
            tree["m_Container"] = [[asset_container, pair[1]] for pair in tree["m_Container"]]
            obj.save_typetree(tree)

    rename_single_cab(env, lower_dat)
    out_bytes = env.file.save(packer="lz4")
    (out_dir / out_name).write_bytes(out_bytes)
    return vl_path, {
        "md5File": out_name,
        "contentHash": md5_hex(out_bytes),
        "size": len(out_bytes),
        "timing": 0,
        "required": 0,
    }


def resolve_en_obb_assets_dir(cli_override: Path | None) -> Path | None:
    """Resolve read-only EN OBB assets dir portably (CLI -> env -> appsettings.Local.json)."""
    p = get_en_obb_assets_dir(cli_override)
    if p is not None and (p / "Icon" / "Item").exists():
        return p
    return p


def build_icon_bundles(
    cache_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
    en_obb_assets_dir: Path | None = None,
) -> dict[str, int]:
    """Copy official HD Icon/Item & Icon/Item_S bundles from read-only EN OBB when available,
    and pack remaining missing Icon/Item, Icon/Item_S, Icon/Enemy, and Icon/Wealth bundles from local PNG dumps."""
    png_index: dict[str, Path] = {}
    search_roots = [
        DEFAULT_ASSETSTUDIO_TEX_DIR,
        DEFAULT_ASSETRIPPER_TEX_DIR,
        DEFAULT_UNPACK_IMG_DIR / "icon_item_s",
        DEFAULT_UNPACK_IMG_DIR / "icon_s",
        DEFAULT_UNPACK_IMG_DIR / "enemy_tex",
        DEFAULT_UNPACK_IMG_DIR / "icon_item01",
    ]
    for root in search_roots:
        if not root.exists():
            continue
        for png in root.rglob("*.png"):
            k = png.stem.lower()
            if k not in png_index:
                png_index[k] = png

    def find_cached_template(prefix: str, preferred_rel: str | None = None) -> bytes | None:
        if preferred_rel and (cache_dir / md5_hex(preferred_rel)).exists():
            return (cache_dir / md5_hex(preferred_rel)).read_bytes()
        for vl_p in sorted(vl_all_paths.values()):
            if vl_p.startswith(prefix):
                cand = cache_dir / md5_hex(f"{vl_p}.dat")
                if cand.exists():
                    return cand.read_bytes()
        return None

    categories = [
        ("Icon/Item/", find_cached_template("Icon/Item/", "Icon/Item/icon_item_20090001.dat"), "assets/assetbundles/icon/item"),
        ("Icon/Item_S/", find_cached_template("Icon/Item_S/", "Icon/Item_S/icon_item_s_10490015.dat"), "assets/assetbundles/icon/item_s"),
        ("Icon/Enemy/", find_cached_template("Icon/Enemy/"), "assets/assetbundles/icon/enemy"),
        ("Icon/Wealth/", find_cached_template("Icon/Wealth/"), "assets/resources/icon/wealth"),
    ]

    counts: dict[str, int] = {}
    en_copied: dict[str, int] = {}
    jobs: list[tuple[str, str, Path, bytes, Path, str, str]] = []
    for prefix, tpl_bytes, container_dir in categories:
        if tpl_bytes is None:
            continue
        for vl_path in sorted(vl_all_paths.values()):
            if not vl_path.startswith(prefix):
                continue
            out_name = md5_hex(f"{vl_path}.dat")
            if (cache_dir / out_name).exists():
                continue

            # Prefer official HD UnityFS bundle from read-only EN OBB for language-neutral icons
            if en_obb_assets_dir is not None and prefix in ("Icon/Item/", "Icon/Item_S/"):
                en_src = en_obb_assets_dir / Path(f"{vl_path}.dat")
                if en_src.exists():
                    raw = en_src.read_bytes()
                    (out_dir / out_name).write_bytes(raw)
                    manifest[vl_path] = {
                        "md5File": out_name,
                        "contentHash": hashlib.md5(raw).hexdigest(),
                        "size": len(raw),
                        "timing": 0,
                        "required": 0,
                    }
                    counts[prefix] = counts.get(prefix, 0) + 1
                    en_copied[prefix] = en_copied.get(prefix, 0) + 1
                    continue

            stem = vl_path.rsplit("/", 1)[-1]
            low = stem.lower()
            png_path = png_index.get(low)
            if png_path is None and low.startswith("icon_item_"):
                png_path = png_index.get("icon_item_s_" + low[len("icon_item_"):])
            elif png_path is None and low.startswith("icon_enemy_"):
                png_path = png_index.get("enemy_tex_" + low[len("icon_enemy_"):])
            if png_path is None:
                continue

            jobs.append((prefix, vl_path, png_path, tpl_bytes, out_dir, stem, container_dir))

    if en_copied:
        print(f"  [EN OBB HD] Copied official Icon bundles: {en_copied} (total={sum(en_copied.values())})")
    elif en_obb_assets_dir is None:
        print("  [WARN] EnObbAssetsPath not configured; falling back to local PNG dumps for Icon bundles.")

    if jobs:
        def run_job(j):
            prefix, vl_path, png_path, tpl_bytes, out_d, stem, container_dir = j
            vp, entry = _pack_single_resource_texture2d((vl_path, png_path, tpl_bytes, out_d, stem, container_dir))
            return prefix, vp, entry

        with ThreadPoolExecutor(max_workers=8) as ex:
            for prefix, vp, entry in ex.map(run_job, jobs):
                manifest[vp] = entry
                counts[prefix] = counts.get(prefix, 0) + 1

    # Forced/bundle-enabled icon overrides loaded from shared config/gm/icon_overrides.json (DEBT-011).
    # Runs AFTER the normal missing-icon loop so mode="force" bypasses existing Cache/EN OBB files.
    def _load_bundle_icon_overrides(tpl_item: bytes | None, tpl_item_s: bytes | None) -> list[tuple[str, str, str, bytes | None]]:
        ov_path = REPO_ROOT / "config" / "gm" / "icon_overrides.json"
        if not ov_path.is_file():
            print(f"  [WARN] Shared icon overrides file not found: {ov_path}")
            return []
        ov_doc = json.loads(ov_path.read_text(encoding="utf-8-sig"))
        result: list[tuple[str, str, str, bytes | None]] = []
        for dst_str, spec in sorted((ov_doc.get("items") or {}).items(), key=lambda kv: int(kv[0])):
            if not isinstance(spec, dict) or not spec.get("applyToBundles", False):
                continue
            dst_df = int(dst_str)
            src_df = int(spec["sourceDf"])
            mode = str(spec.get("mode", "force")).strip().lower()
            targets = [(f"Icon/Item/icon_item_{dst_df}", f"Icon/Item/icon_item_{src_df}", "assets/assetbundles/icon/item", tpl_item)]
            if spec.get("includeSmall", False):
                targets.append((f"Icon/Item_S/icon_item_s_{dst_df}", f"Icon/Item_S/icon_item_s_{src_df}", "assets/assetbundles/icon/item_s", tpl_item_s))
            for tgt_vl, src_vl, cdir, tbytes in targets:
                if mode == "fallback" and (
                    (cache_dir / md5_hex(f"{tgt_vl}.dat")).exists()
                    or (en_obb_assets_dir is not None and (en_obb_assets_dir / Path(f"{tgt_vl}.dat")).exists())
                ):
                    continue
                result.append((tgt_vl, src_vl, cdir, tbytes))
        return result

    tpl_item_bytes = categories[0][1]
    tpl_item_s_bytes = categories[1][1]
    force_overrides = _load_bundle_icon_overrides(tpl_item_bytes, tpl_item_s_bytes)

    def _extract_source_rgba(src_vl_path: str) -> tuple[Image.Image | None, str]:
        if en_obb_assets_dir is not None:
            en_src = en_obb_assets_dir / Path(f"{src_vl_path}.dat")
            if en_src.exists():
                src_env = UnityPy.load(str(en_src))
                for obj in src_env.objects:
                    if obj.type.name == "Texture2D":
                        return obj.read().image.convert("RGBA"), f"EN_OBB:{en_src.name}"
        cache_src = cache_dir / md5_hex(f"{src_vl_path}.dat")
        if cache_src.exists():
            src_env = UnityPy.load(str(cache_src))
            for obj in src_env.objects:
                if obj.type.name == "Texture2D":
                    return obj.read().image.convert("RGBA"), f"JP_CACHE:{cache_src.name}"
        src_stem_low = src_vl_path.rsplit("/", 1)[-1].lower()
        png_fallback = png_index.get(src_stem_low)
        if png_fallback is None and src_stem_low.startswith("icon_item_"):
            png_fallback = png_index.get("icon_item_s_" + src_stem_low[len("icon_item_"):])
        if png_fallback is not None:
            return Image.open(png_fallback).convert("RGBA"), f"PNG:{png_fallback.name}"
        return None, "missing"

    override_count = 0
    for target_vl_path, src_vl_path, container_dir, tpl_bytes in force_overrides:
        if tpl_bytes is None:
            print(f"  [WARN] Force override skipped (missing template): {target_vl_path}")
            continue
        img, src_label = _extract_source_rgba(src_vl_path)
        if img is None:
            print(f"  [WARN] Force override skipped (source not found): {target_vl_path} <- {src_vl_path}")
            continue

        rel_dat = f"{target_vl_path}.dat"
        out_name = md5_hex(rel_dat)
        lower_dat = rel_dat.lower()
        target_stem = target_vl_path.rsplit("/", 1)[-1]
        asset_container = f"{container_dir}/{target_stem.lower()}.png"

        env = UnityPy.load(tpl_bytes)
        for obj in env.objects:
            if obj.type.name == "Texture2D":
                d = obj.read()
                d.m_Name = target_stem
                d.image = img
                d.save()
            elif obj.type.name == "AssetBundle":
                tree = obj.read_typetree()
                tree["m_Name"] = lower_dat
                tree["m_AssetBundleName"] = lower_dat
                tree["m_Container"] = [[asset_container, pair[1]] for pair in tree["m_Container"]]
                obj.save_typetree(tree)

        rename_single_cab(env, lower_dat)
        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)
        manifest[target_vl_path] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }
        override_count += 1
        print(f"  [OVERRIDE] {target_vl_path} <- {src_vl_path} ({src_label}, {img.size[0]}x{img.size[1]}, {len(out_bytes)} B, md5={out_name})")

    if override_count:
        counts["force_overrides"] = override_count
    return counts


def build_fx_bundles(
    cache_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> int:
    """Clones cached Effect/Particle/fx_aura_0002.dat (Medium tier) into missing
    Effect/Particle/fx_aura_0001 (Small/Wolf compact torso-hugging aura, eEffectKind=41),
    fx_aura_0000 (Tiny), and fx_aura_0003 (Large Boss), scaling particle size/radius/rate per tier
    to match OG Atelier Online EN/JP visuals without additive blowout.
    """
    tpl_path = cache_dir / md5_hex("Effect/Particle/fx_aura_0002.dat")
    if not tpl_path.exists():
        print(f"  [WARN] Missing FX template bundle: {tpl_path}")
        return 0
    tpl_bytes = tpl_path.read_bytes()

    # (bundlePath, rootGoName, radiusMult, sizeMult, sizeOverLifeCap, speedMult, lifeMult, rateMult, alphaMult, childY, magentaShift)
    targets = [
        ("Effect/Particle/fx_aura_0001", "Fx_Aura_0001", 0.68, 0.72, 1.55, 0.65, 0.85, 0.85, 0.95, 0.14, True),
        ("Effect/Particle/fx_aura_0000", "Fx_Aura_0000", 0.32, 0.38, 1.00, 0.35, 0.72, 0.45, 0.65, 0.18, True),
        # DEBT-003 (FX-A): keep fx_aura_0003 mag_shift=False (intentional per fd77cd1 OG palette).
        ("Effect/Particle/fx_aura_0003", "Fx_Aura_0003", 1.30, 1.25, 2.20, 1.10, 1.05, 1.00, 1.00, 0.08, False),
    ]
    built = 0
    for default_vl, root_name, rad_m, sz_m, sz_cap, spd_m, life_m, rate_m, a_m, child_y, mag_shift in targets:
        vl_path = vl_all_paths.get(default_vl.lower(), default_vl)
        rel_dat = f"{vl_path}.dat"
        out_name = md5_hex(rel_dat)
        if (cache_dir / out_name).exists():
            continue

        lower_dat = rel_dat.lower()
        asset_container = f"assets/assetbundles/{vl_path.lower()}.prefab"
        env = UnityPy.load(tpl_bytes)
        objs = {o.path_id: o for o in env.objects}
        root_go_pid = None
        go_names: dict[int, str] = {}
        shader_names: dict[int, str] = {}
        mat_shader_pids: dict[int, int] = {}
        go_mat_pids: dict[int, list[int]] = {}

        for obj in objs.values():
            if obj.type.name == "GameObject":
                g = obj.read_typetree()
                gname = g.get("m_Name", "")
                if gname.lower().startswith("fx_aura"):
                    g["m_Name"] = root_name
                    gname = root_name
                    root_go_pid = obj.path_id
                    obj.save_typetree(g)
                go_names[obj.path_id] = gname
            elif obj.type.name == "AssetBundle":
                ab = obj.read_typetree()
                ab["m_Name"] = lower_dat
                ab["m_AssetBundleName"] = lower_dat
                ab["m_Container"] = [[asset_container, pair[1]] for pair in ab["m_Container"]]
                obj.save_typetree(ab)
            elif obj.type.name == "Shader":
                st = obj.read_typetree()
                shader_names[obj.path_id] = st.get("m_ParsedForm", {}).get("m_Name") or st.get("m_Name") or ""
            elif obj.type.name == "Material":
                mt = obj.read_typetree()
                mat_shader_pids[obj.path_id] = int(mt.get("m_Shader", {}).get("m_PathID", 0))
            elif obj.type.name == "ParticleSystemRenderer":
                rt = obj.read_typetree()
                go_mat_pids[int(rt.get("m_GameObject", {}).get("m_PathID", 0))] = [
                    int(m.get("m_PathID", 0)) for m in rt.get("m_Materials", [])
                ]

        go_is_additive = {
            gpid: any("additive" in shader_names.get(mat_shader_pids.get(mpid, 0), "").lower() for mpid in mpids)
            for gpid, mpids in go_mat_pids.items()
        }

        for obj in objs.values():
            if obj.type.name == "Transform":
                tf = obj.read_typetree()
                if tf.get("m_GameObject", {}).get("m_PathID") != root_go_pid:
                    tf["m_LocalPosition"]["y"] = float(child_y)
                    obj.save_typetree(tf)
            elif obj.type.name == "ParticleSystem":
                ps = obj.read_typetree()
                # Skip root container's inactive emitter (only scale active child Particle Systems)
                if not ps.get("EmissionModule", {}).get("enabled", False):
                    continue
                im = ps["InitialModule"]
                im["startSize"]["scalar"] *= sz_m
                im["startSize"]["minScalar"] *= sz_m
                im["startSpeed"]["scalar"] *= spd_m
                im["startSpeed"]["minScalar"] *= spd_m
                im["startLifetime"]["scalar"] *= life_m
                im["startLifetime"]["minScalar"] *= life_m

                sm = ps["ShapeModule"]
                if "radius" in sm and isinstance(sm["radius"], dict):
                    sm["radius"]["value"] *= rad_m

                em = ps["EmissionModule"]
                if "rateOverTime" in em and isinstance(em["rateOverTime"], dict):
                    em["rateOverTime"]["scalar"] *= rate_m

                sz_mod = ps["SizeModule"]
                if sz_mod.get("enabled") and "curve" in sz_mod:
                    sz_mod["curve"]["scalar"] = float(sz_cap)

                cm = ps["ColorModule"]
                if cm.get("enabled") and (a_m < 0.99 or mag_shift):
                    grad = cm["gradient"]["maxGradient"]
                    for kidx in range(grad.get("m_NumAlphaKeys", 0)):
                        kname = f"key{kidx}"
                        if kname in grad and grad[kname]["a"] > 0.01:
                            grad[kname]["a"] = float(min(1.0, grad[kname]["a"] * a_m))
                    go_pid = int(ps.get("m_GameObject", {}).get("m_PathID", 0))
                    if mag_shift and grad.get("m_NumColorKeys", 0) >= 3:
                        gname = go_names.get(go_pid, "")
                        if "key0" in grad:
                            k0 = grad["key0"]
                            k0["r"], k0["g"], k0["b"] = 0.55, 0.03, 0.72
                        if "key1" in grad:
                            k1 = grad["key1"]
                            if "1" in gname:
                                k1["r"], k1["g"], k1["b"] = 0.95, 0.06, 0.85
                            elif "2" in gname:
                                k1["r"], k1["g"], k1["b"] = 0.68, 0.05, 0.92
                            else:
                                k1["r"], k1["g"], k1["b"] = 0.45, 0.06, 0.65
                        if "key2" in grad:
                            k2 = grad["key2"]
                            k2["r"], k2["g"], k2["b"] = 0.82, 0.10, 0.95
                    # DEBT-003 (FX-A): dynamically clamp ALL color keys (incl. key3+) strictly when mag_shift && Additive
                    if mag_shift and go_is_additive.get(go_pid, False):
                        for kidx in range(grad.get("m_NumColorKeys", 0)):
                            kname = f"key{kidx}"
                            if kname in grad:
                                grad[kname]["g"] = float(min(grad[kname]["g"], 0.10))
                obj.save_typetree(ps)

        rename_single_cab(env, lower_dat)
        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)
        manifest[vl_path] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }
        built += 1

    # Also clone Effect/Particle/fx_field005.dat (fallback fx_pick001.dat) into the 4 missing
    # Peppermint / Lost Woods maze particle bundles (fx_field002, fx_field002_2, fx_fairy001, fx_tutorial_fairy).
    maze_tpl_path = cache_dir / md5_hex("Effect/Particle/fx_field005.dat")
    if not maze_tpl_path.exists():
        maze_tpl_path = cache_dir / md5_hex("Effect/Particle/fx_pick001.dat")
    if not maze_tpl_path.exists():
        print(f"  [WARN] Missing Maze FX template bundle (fx_field005 / fx_pick001) in {cache_dir}")
        return built

    maze_tpl_bytes = maze_tpl_path.read_bytes()
    maze_targets = [
        ("Effect/Particle/fx_field002", "Fx_Field002", 1.00),
        ("Effect/Particle/fx_field002_2", "Fx_Field002_2", 1.10),
        ("Effect/Particle/fx_fairy001", "Fx_Fairy001", 0.90),
        ("Effect/Particle/fx_tutorial_fairy", "Fx_Tutorial_Fairy", 1.00),
    ]
    for default_vl, root_name, scale_m in maze_targets:
        vl_path = vl_all_paths.get(default_vl.lower(), default_vl)
        rel_dat = f"{vl_path}.dat"
        out_name = md5_hex(rel_dat)
        if (cache_dir / out_name).exists():
            continue

        lower_dat = rel_dat.lower()
        asset_container = f"assets/assetbundles/{vl_path.lower()}.prefab"
        env = UnityPy.load(maze_tpl_bytes)

        root_go_pid = None
        for obj in env.objects:
            if obj.type.name == "AssetBundle":
                ab = obj.read_typetree()
                container = ab.get("m_Container", [])
                if container:
                    root_go_pid = container[0][1].get("asset", {}).get("m_PathID")
                ab["m_Name"] = lower_dat
                ab["m_AssetBundleName"] = lower_dat
                ab["m_Container"] = [[asset_container, pair[1]] for pair in container]
                obj.save_typetree(ab)
                break

        for obj in env.objects:
            if obj.type.name == "GameObject":
                g = obj.read_typetree()
                if (root_go_pid is not None and obj.path_id == root_go_pid) or g.get("m_Name", "").lower().startswith(("fx_field", "fx_pick")):
                    g["m_Name"] = root_name
                    obj.save_typetree(g)
            elif obj.type.name == "ParticleSystem" and abs(scale_m - 1.0) > 1e-4:
                ps = obj.read_typetree()
                if not ps.get("EmissionModule", {}).get("enabled", False):
                    continue
                im = ps.get("InitialModule", {})
                if isinstance(im.get("startSize"), dict):
                    im["startSize"]["scalar"] *= scale_m
                    im["startSize"]["minScalar"] *= scale_m
                obj.save_typetree(ps)

        rename_single_cab(env, lower_dat)
        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)
        manifest[vl_path] = {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }
        built += 1

    return built


def build_bgm_bundles(
    cache_dir: Path,
    musics_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> int:
    """Build real PCM16 AudioClip bundles from JP .m4a BGMs for missing Sound/Music/* tracks."""
    tpl_path = cache_dir / md5_hex("Sound/Music/m21_victorytheme.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing BGM template bundle: {tpl_path}")
    if not musics_dir.exists():
        return 0
    tpl_bytes = tpl_path.read_bytes()

    music_map = {p.stem.lower(): p for p in musics_dir.glob("*.m4a")}
    ffmpeg_exe = imageio_ffmpeg.get_ffmpeg_exe()

    jobs: list[tuple[str, str, str, str, Path]] = []
    for vl_path in sorted(vl_all_paths.values()):
        if not vl_path.lower().startswith("sound/music/"):
            continue
        rel_dat = f"{vl_path}.dat"
        out_name = md5_hex(rel_dat)
        if (cache_dir / out_name).exists():
            continue
        clip_name = vl_path.rsplit("/", 1)[-1]
        m4a_path = music_map.get(clip_name.lower())
        if m4a_path is None:
            continue
        jobs.append((vl_path, rel_dat.lower(), out_name, m4a_path.stem, m4a_path))

    if not jobs:
        return 0

    def build_one(job: tuple[str, str, str, str, Path]) -> tuple[str, dict]:
        vl_path, lower_dat, out_name, clip_name, m4a_path = job
        fsb_pcm, nsamp, sr, _ = build_fsb5_pcm16_from_m4a(
            ffmpeg_exe, m4a_path, lower_dat.encode("utf-8"), sample_rate=24000, freq_idx=6
        )
        new_cab = "CAB-" + md5_hex(lower_dat)

        env = UnityPy.load(tpl_bytes)
        for obj in env.objects:
            if obj.type.name == "AudioClip":
                t = obj.read_typetree()
                t["m_Name"] = clip_name
                t["m_Frequency"] = sr
                t["m_Channels"] = 1
                t["m_BitsPerSample"] = 16
                t["m_Length"] = nsamp / float(sr)
                t["m_CompressionFormat"] = 0
                t["m_Resource"]["m_Source"] = f"archive:/{new_cab}/{new_cab}.resource"
                t["m_Resource"]["m_Offset"] = 0
                t["m_Resource"]["m_Size"] = len(fsb_pcm)
                obj.save_typetree(t)
            elif obj.type.name == "AssetBundle":
                t = obj.read_typetree()
                t["m_Name"] = lower_dat
                t["m_AssetBundleName"] = lower_dat
                t["m_Container"] = [
                    [f"assets/assetbundles/{vl_path.lower()}.wav", pair[1]]
                    for pair in t["m_Container"]
                ]
                obj.save_typetree(t)

        old_sf_key = [k for k in env.file.files if not k.endswith(".resource")][0]
        old_res_key = old_sf_key + ".resource"
        sf = env.file.files.pop(old_sf_key)
        sf.name = new_cab
        env.file.files[new_cab] = sf
        old_res = env.file.files.pop(old_res_key)
        new_res = EndianBinaryReader(fsb_pcm)
        new_res.flags = getattr(old_res, "flags", 0)
        env.file.files[new_cab + ".resource"] = new_res

        out_bytes = env.file.save(packer="lz4")
        (out_dir / out_name).write_bytes(out_bytes)
        return vl_path, {
            "md5File": out_name,
            "contentHash": md5_hex(out_bytes),
            "size": len(out_bytes),
            "timing": 0,
            "required": 0,
        }

    with ThreadPoolExecutor(max_workers=6) as pool:
        for vp, entry in pool.map(build_one, jobs):
            manifest[vp] = entry
    return len(jobs)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--cache-dir", type=Path, default=DEFAULT_CACHE_DIR)
    parser.add_argument("--adv-dir", type=Path, default=DEFAULT_ADV_DIR)
    parser.add_argument("--musics-dir", type=Path, default=DEFAULT_MUSICS_DIR)
    parser.add_argument("--voices-dir", type=Path, default=DEFAULT_VOICES_DIR)
    parser.add_argument("--spawn99", type=Path, default=DEFAULT_SPAWN_99)
    parser.add_argument("--img-dir", type=Path, default=DEFAULT_TUTORIAL_IMG_DIR)
    parser.add_argument("--bg-texture-dir", type=Path, default=DEFAULT_BG_TEXTURE_DIR)
    parser.add_argument("--still-texture-dir", type=Path, default=DEFAULT_STILL_TEXTURE_DIR)
    parser.add_argument("--field-title-dir", type=Path, default=DEFAULT_FIELD_TITLE_DIR)
    parser.add_argument("--gacha-banner", type=Path, default=DEFAULT_GACHA_BANNER_PNG)
    parser.add_argument("--chara-icon-dir", type=Path, default=DEFAULT_CHARA_ICON_DIR)
    parser.add_argument("--out-dir", type=Path, default=DEFAULT_OUT_DIR)
    parser.add_argument("--version-list", type=Path, default=DEFAULT_VERSION_LIST)
    parser.add_argument("--en-obb-dir", type=Path, default=None, help="Read-only EN OBB assets path (optional; overrides env/appsettings.Local.json)")
    parser.add_argument(
        "--only",
        type=str,
        default="all",
        help="Comma-separated bundle groups to build ('all' or subset of: " + ", ".join(VALID_ONLY_GROUPS) + ")",
    )
    args = parser.parse_args()

    raw_only = [tok.strip().lower() for tok in args.only.split(",") if tok.strip()]
    if not raw_only or "all" in raw_only:
        selected = set(VALID_ONLY_GROUPS)
        is_full = True
    else:
        unknown = [tok for tok in raw_only if tok not in VALID_ONLY_GROUPS]
        if unknown:
            raise SystemExit(
                f"Unknown --only group(s): {', '.join(unknown)}. Valid values: all, {', '.join(VALID_ONLY_GROUPS)}"
            )
        selected = set(raw_only)
        is_full = len(selected) == len(VALID_ONLY_GROUPS)

    t0 = time.perf_counter()
    args.out_dir.mkdir(parents=True, exist_ok=True)

    vl_path = resolve_version_list(args.version_list, args.out_dir)
    vl = json.loads(vl_path.read_text(encoding="utf-8-sig"))
    vl_all_paths = {e["path"].lower(): e["path"] for e in vl["list"]}
    vl_adv_paths = [e["path"] for e in vl["list"] if e["path"].startswith("ADV/")]

    manifest: dict[str, dict] = {}
    manifest_file = args.out_dir / "custom_manifest.json"
    if not is_full and manifest_file.exists():
        try:
            existing_manifest = json.loads(manifest_file.read_text(encoding="utf-8-sig"))
            manifest = dict(existing_manifest.get("entries", {}))
            print(f"[Incremental --only={','.join(sorted(selected))}] Loaded {len(manifest)} existing manifest entries.")
        except Exception as ex:
            print(f"[WARN] Could not load existing custom_manifest.json ({ex}); starting empty.")

    if "chara_icon" in selected:
        chara_icon_count = build_chara_icon_bundles(
            args.cache_dir, args.chara_icon_dir, args.out_dir, vl_all_paths, manifest
        )
        print(f"Built {chara_icon_count} missing Character Portrait/Icon bundles.")

    if "adv" in selected:
        adv_count = build_adv_bundles(args.cache_dir, args.adv_dir, args.out_dir, vl_adv_paths, manifest)
        print(f"Built {adv_count} ADV bundles.")

    if "texture" in selected:
        tex_count = build_texture_bundles(
            args.cache_dir, args.img_dir, args.bg_texture_dir, args.gacha_banner, args.out_dir, vl_all_paths, manifest
        )
        print(f"Built {tex_count} Tutorial/Banner/ADV-BG texture bundles.")

    if "still" in selected:
        still_count = build_still_texture_bundles(
            args.cache_dir, args.still_texture_dir, args.out_dir, vl_all_paths, manifest
        )
        print(f"Built {still_count} ADV Still texture bundles.")

    if "field_title" in selected:
        en_obb_assets_dir = resolve_en_obb_assets_dir(args.en_obb_dir)
        ft_count = build_field_title_bundles(
            args.cache_dir,
            args.field_title_dir,
            args.out_dir,
            vl_all_paths,
            manifest,
            en_obb_assets_dir=en_obb_assets_dir,
            master_dir=DEFAULT_MASTER_QUEST_JSON.parent,
        )
        print(f"Built {ft_count} FieldTitle prefab bundles.")

    if "spawn99" in selected:
        build_spawnlist_99(args.cache_dir, args.spawn99, args.out_dir, manifest)
        print("Built Game/Field/MapArea/Data/spawnlist_99_001.dat.")

    if "map99" in selected:
        build_maparea_99_001(args.cache_dir, args.out_dir, manifest)

    if "spawn01" in selected:
        build_spawnlist_01_001(args.cache_dir, args.out_dir, manifest)

    if "spawnlist_jp" in selected:
        sl_count = build_spawnlist_jp_bundles(
            args.cache_dir, args.spawn99.parent, args.out_dir, vl_all_paths, manifest
        )
        print(f"Built {sl_count} missing JP SpawnList bundles from {args.spawn99.parent}.")

    if "map01" in selected:
        build_maparea_01_001(args.cache_dir, args.out_dir, manifest)

    if "townmap01" in selected or "townmap" in selected:
        en_obb_assets_dir = resolve_en_obb_assets_dir(args.en_obb_dir)
        if en_obb_assets_dir is not None:
            tm_count = build_townmap_en_obb_patched(en_obb_assets_dir, args.out_dir, vl_all_paths, manifest)
            print(f"Built {tm_count} patched OG TownMap bundles (townmap_map_01..08, 'leave' -> '出る').")
        else:
            print("  [WARN] EnObbAssetsPath unavailable; falling back to synthetic townmap_01.")
            build_townmap_01_bundles(args.cache_dir, DEFAULT_MAP_TOWN_DIR, args.out_dir, vl_all_paths, manifest)

    if "fx" in selected:
        fx_count = build_fx_bundles(args.cache_dir, args.out_dir, vl_all_paths, manifest)
        print(f"Built {fx_count} missing Effect/Particle bundles (fx_aura_* + maze fx_field002*/fx_fairy*).")

    if "mirror_clone" in selected:
        en_obb_assets_dir = resolve_en_obb_assets_dir(args.en_obb_dir)
        if en_obb_assets_dir is None:
            raise SystemExit("EnObbAssetsPath unavailable; cannot build mirror_clone bundles.")
        mc_count = build_mirror_clone_bundles(en_obb_assets_dir, args.out_dir, vl_all_paths, manifest)
        print(f"Built {mc_count} Mirror World 106/107 cloned scene/battlearea bundles (5A-A).")

    if "voice" in selected:
        en_obb_assets_dir = resolve_en_obb_assets_dir(args.en_obb_dir)
        vo_real, vo_silent = build_adv_voice_bundles(
            args.cache_dir, args.voices_dir, args.out_dir, vl_all_paths, manifest, en_obb_assets_dir=en_obb_assets_dir
        )
        print(f"Built {vo_real + vo_silent} Ch.1-52 / Mirror / CQ / EXQT ADV voice bundles ({vo_real} real JP voices, {vo_silent} silent fallback).")

    if "bgm" in selected:
        bgm_count = build_bgm_bundles(args.cache_dir, args.musics_dir, args.out_dir, vl_all_paths, manifest)
        print(f"Built {bgm_count} missing BGM AudioClip bundles (including normal battle / tutorial themes).")

    if "icon" in selected:
        en_obb_assets_dir = resolve_en_obb_assets_dir(args.en_obb_dir)
        icon_counts = build_icon_bundles(
            args.cache_dir, args.out_dir, vl_all_paths, manifest, en_obb_assets_dir=en_obb_assets_dir
        )
        print(f"Built missing Icon bundles: {icon_counts} (total={sum(icon_counts.values())}).")

    manifest_out = {
        "generatedUtc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "versionTag": time.strftime("%Y%m%d%H%M%S", time.gmtime()),
        "count": len(manifest),
        "entries": manifest,
    }
    manifest_file.write_text(
        json.dumps(manifest_out, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    print(f"Done! Total custom bundles={len(manifest)} in {time.perf_counter() - t0:.2f}s -> {args.out_dir}")


if __name__ == "__main__":
    main()
