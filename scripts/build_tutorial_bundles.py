#!/usr/bin/env python3
r"""
Repacks missing Atelier Online JP v3.15.3 UnityFS (LZ4) AssetBundles needed for the
complete Tutorial (Parts 1-7) & Chapter 1 experience into CustomBundles/, WITHOUT
modifying the original files/Caches directory.

Sources (read-only):
  - Templates: E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches
  - ADV JSONs: E:\PostGitHub\atelier_online_data_unpack\public\jp\export\adv\*.json
  - SpawnList: E:\PostGitHub\atelier_online_data_unpack\public\jp\export\SpawnList\SpawnList_99_001.txt
  - Textures : E:\PostGitHub\AO\Assets\Resources\tutorial\**\*.png (+ banner_gacha_tutorial_l.png)
  - Manifest : scratch version_list.json (or passed path)

Outputs:
  - E:\PostGitHub\AOPrivateServer\CustomBundles\<md5(relPath + ".dat")>
  - E:\PostGitHub\AOPrivateServer\CustomBundles\custom_manifest.json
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
from UnityPy.streams import EndianBinaryReader


DEFAULT_CACHE_DIR = Path(r"E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches")
DEFAULT_ADV_DIR = Path(r"E:\PostGitHub\atelier_online_data_unpack\public\jp\export\adv")
DEFAULT_MUSICS_DIR = Path(r"E:\PostGitHub\atelier_online_data_unpack\public\audios\musics")
DEFAULT_VOICES_DIR = Path(r"E:\PostGitHub\atelier_online_data_unpack\public\audios\voices")
DEFAULT_SPAWN_99 = Path(r"E:\PostGitHub\atelier_online_data_unpack\public\jp\export\SpawnList\SpawnList_99_001.txt")
DEFAULT_TUTORIAL_IMG_DIR = Path(r"E:\PostGitHub\AO\Assets\Resources\tutorial")
DEFAULT_BG_TEXTURE_DIR = Path(r"E:\PostGitHub\atelier_online_data_unpack\public\img\bg_texture")
DEFAULT_STILL_TEXTURE_DIR = Path(r"E:\PostGitHub\atelier_online_data_unpack\public\img\still_texture")
DEFAULT_FIELD_TITLE_DIR = Path(r"E:\PostGitHub\atelier_online_data_unpack\public\img\field_title\Texture2D")
DEFAULT_GACHA_BANNER_PNG = Path(r"E:\PostGitHub\AO\Assets\Resources\AssetBundles\ui\banner\banner_gacha_tutorial_l.png")
DEFAULT_CHARA_ICON_DIR = Path(r"E:\PostGitHub\atelier_online_data_unpack\public\img\icon_chara\Texture2D")
DEFAULT_ASSETSTUDIO_TEX_DIR = Path(r"E:\PostGitHub\LastestAtelierOnlineDataJP\AssetStudioExport\Texture2D")
DEFAULT_ASSETRIPPER_TEX_DIR = Path(r"E:\PostGitHub\LastestAtelierOnlineDataJP\AssetRipperExportFinal\ExportedProject\Assets\Texture2D")
DEFAULT_UNPACK_IMG_DIR = Path(r"E:\PostGitHub\atelier_online_data_unpack\public\img")
DEFAULT_OUT_DIR = Path(r"E:\PostGitHub\AOPrivateServer\CustomBundles")
DEFAULT_VERSION_LIST = Path(
    r"C:\Users\DELL\.gemini\antigravity\brain\a0c34c44-2b99-4d66-8777-bf42b2938bfa\scratch\version_list.json"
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


def build_adv_bundles(
    cache_dir: Path,
    adv_dir: Path,
    out_dir: Path,
    vl_adv_paths: list[str],
    manifest: dict[str, dict],
) -> int:
    tpl_path = cache_dir / md5_hex("ADV/mq_28_010.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing ADV template bundle: {tpl_path}")
    tpl_bytes = tpl_path.read_bytes()

    unpack_map = {p.stem.lower(): p for p in adv_dir.glob("*.json")}
    built = 0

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


def _compose_academy_field_title_atlas(src_00: Image.Image, tpl_01: Image.Image) -> Image.Image:
    """Repack 00_Field_Title.png into 01_Field_Title UIAtlas UV layout:
      - Field_Tex_01: (0, 512, 910, 512) -> opaque Sky + Mountains + Academy castle
      - Field_Tex_02: (0, 223, 512, 288) -> clouds strip
      - Field_Tex_03: (0, 71, 300, 151)  -> starburst
      - area_name_base3 & Test preserved from template 01_Field_Title.
    """
    src = src_00.convert("RGBA")
    atlas = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    tpl = tpl_01.convert("RGBA")

    # Preserve area_name_base3 (0, 67, 13, 3) and Test (911, 924, 100, 100) from 01_Field_Title template
    atlas.paste(tpl.crop((0, 65, 20, 72)), (0, 65))
    atlas.paste(tpl.crop((910, 890, 1024, 1024)), (910, 890))

    # Field_Tex_01 (0, 512, 910, 512): Opaque sky/mountain backdrop + alpha-composited Academy castle
    sky_bg = src.crop((0, 160, 500, 480)).resize((910, 512), Image.Resampling.LANCZOS).convert("RGBA")
    # Force full alpha on sky_bg so Black fade-mask in 01_Field_Title animates uniformly
    r, g, b, _ = sky_bg.split()
    sky_bg = Image.merge("RGBA", (r, g, b, Image.new("L", sky_bg.size, 255)))

    castle = src.crop((0, 484, 1024, 1024))
    castle_h = round(castle.height * (910.0 / castle.width))
    castle_resized = castle.resize((910, castle_h), Image.Resampling.LANCZOS)
    painting = sky_bg.copy()
    painting.alpha_composite(castle_resized, (0, 512 - castle_h))
    atlas.paste(painting, (0, 512))

    # Field_Tex_02 (0, 223, 512, 288): Clouds strip
    clouds = src.crop((500, 270, 1012, 483)).resize((512, 288), Image.Resampling.LANCZOS)
    atlas.paste(clouds, (0, 223))

    # Field_Tex_03 (0, 71, 300, 151): Starburst
    star = src.crop((501, 115, 760, 295)).resize((300, 151), Image.Resampling.LANCZOS)
    atlas.paste(star, (0, 71))

    return atlas


def build_field_title_bundles(
    cache_dir: Path,
    field_title_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> int:
    tpl_path = cache_dir / md5_hex("Game/UI/MapArea/UI_Field_Title/01_field_title.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing FieldTitle template bundle: {tpl_path}")
    if not field_title_dir.exists():
        return 0
    tpl_bytes = tpl_path.read_bytes()

    # Exact mapping from active 01_Field_Title labels ("オ","ル","ビ","ュ","ー","ス" on Txt_02..Txt_06)
    # to "ア","カ","デ","ミ","ー" + subtitle "王立学術学園"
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
        env = UnityPy.load(tpl_bytes)

        src_img = Image.open(png_path).convert("RGBA")
        for obj in env.objects:
            if obj.type.name == "Texture2D":
                d = obj.read()
                if d.m_Name == "01_Field_Title":
                    if xx == "00":
                        composed = _compose_academy_field_title_atlas(src_img, d.image)
                        d.m_Name = "00_Field_Title"
                        d.image = composed
                    else:
                        d.m_Name = f"{xx}_Field_Title"
                        d.image = src_img
                    d.save()
            elif obj.type.name == "MonoBehaviour" and xx == "00":
                try:
                    tree = obj.read_typetree()
                except Exception:
                    continue
                if "mText" in tree and tree["mText"] in academy_text_map:
                    tree["mText"] = academy_text_map[tree["mText"]]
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

    spawn_txt = spawn99_path.read_text(encoding="utf-8")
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

    # Set PlayerSpawnPos (GO 419 -> tr 1056, and PlayerSpawnPos(1) GO 415 -> tr 1052)
    # Spawn slightly north of PickUp_001 so Player enters PickUp_001 AFTER Field_001 (t_0004) closes
    for tr_pid in (1056, 1052):
        tr = scene.objects[tr_pid].read_typetree()
        tr["m_LocalPosition"] = {"x": -7.55, "y": 0.0, "z": 2.0}
        scene.objects[tr_pid].save_typetree(tr)

    # Template Game_MA_TutorialColl MonoBehaviour (GO 481 Field_Fairy -> MB 2097, type_id 59)
    o_tut = scene.objects[2097]
    tut_template = o_tut.read_typetree()

    # Repurpose the 4 AreaNameColl objects under System(919) into OG TutorialColl triggers
    # Exact positions verified from MapArea_99_001.prefab:
    #   PickUp_001: (-7.52, 0.5, -1.0)   eTutorialCondition.Pickup001 = 2 (south of spawn z=2.0)
    #   PickUp_004: ( 0.22, 0.5, -10.91) eTutorialCondition.Pickup004 = 16, Prev=2, Next=1
    #   Battle_002: (10.60, 0.5, -9.63)  eTutorialCondition.Battle002 = 12, Prev=15, Next=-1 (past eastern bridge edge)
    #   Battle_004: (25.25, 0.5, -3.91)  eTutorialCondition.Battle004 = 10, Prev=8,  Next=-1
    coll_specs = [
        (154, 1657, 1907, "PickUp_001", (-7.52, 0.5, -1.0), (6.0, 4.0, 4.0), 2, -1, -1),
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

    # Deactivate Area 1-specific triggers & spawners so Area 99 only uses SpawnList_99_001
    deactivate_re = re.compile(
        r"^(Field_Fairy|Tutorial_Present|CarriageColl|Academy_Cloce|AreaChanger_|0001\d{4}_|0028\d{4}_|800\d+_|900000001_|100011003_|200001\d+_|AreaNameColl)"
    )
    deactivated = 0
    for pid, obj in scene.objects.items():
        if obj.type.name == "GameObject" and pid not in {38, 119, 154, 155}:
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


def build_adv_voice_bundles(
    cache_dir: Path,
    voices_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> tuple[int, int]:
    """Build real PCM16 AudioClip bundles from JP .m4a voices for missing Ch.1/Tutorial ADV entries."""
    tpl_path = cache_dir / md5_hex("Sound/Vo/ADV/MQ_28_040/hero_m_229.dat")
    if not tpl_path.exists():
        raise FileNotFoundError(f"Missing ADV voice template bundle: {tpl_path}")
    tpl_bytes = tpl_path.read_bytes()

    voice_map = {p.stem.lower(): p for p in voices_dir.glob("*.m4a")} if voices_dir.exists() else {}
    ffmpeg_exe = imageio_ffmpeg.get_ffmpeg_exe()

    jobs: list[tuple[str, str, str, str, str, Path | None]] = []
    for vl_path in sorted(vl_all_paths.values()):
        parts = vl_path.split("/")
        if len(parts) < 5:
            continue
        if not vl_path.lower().startswith("sound/vo/adv/"):
            continue
        folder_low = parts[3].lower()
        if not (
            folder_low.startswith(("mq_01_", "mq_02_"))
            or not folder_low.startswith(("mq_", "cq_", "ev_", "lg_", "sq_", "sub_", "b_"))
        ):
            continue

        rel_dat = f"{vl_path}.dat"
        out_name = md5_hex(rel_dat)
        if (cache_dir / out_name).exists():
            continue

        lower_dat = rel_dat.lower()
        clip_name = vl_path.rsplit("/", 1)[-1]
        m4a_path = voice_map.get(clip_name.lower())
        jobs.append((vl_path, rel_dat, lower_dat, out_name, clip_name, m4a_path))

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


def build_icon_bundles(
    cache_dir: Path,
    out_dir: Path,
    vl_all_paths: dict[str, str],
    manifest: dict[str, dict],
) -> dict[str, int]:
    """Pack missing Icon/Item, Icon/Item_S, Icon/Enemy, and Icon/Wealth bundles from local PNG dumps."""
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

    counts: dict[str, int] = {}
    if not jobs:
        return counts

    def run_job(j):
        prefix, vl_path, png_path, tpl_bytes, out_d, stem, container_dir = j
        vp, entry = _pack_single_resource_texture2d((vl_path, png_path, tpl_bytes, out_d, stem, container_dir))
        return prefix, vp, entry

    with ThreadPoolExecutor(max_workers=8) as ex:
        for prefix, vp, entry in ex.map(run_job, jobs):
            manifest[vp] = entry
            counts[prefix] = counts.get(prefix, 0) + 1
    return counts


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
    args = parser.parse_args()

    t0 = time.perf_counter()
    args.out_dir.mkdir(parents=True, exist_ok=True)

    vl = json.loads(args.version_list.read_text(encoding="utf-8-sig"))
    vl_all_paths = {e["path"].lower(): e["path"] for e in vl["list"]}
    vl_adv_paths = [e["path"] for e in vl["list"] if e["path"].startswith("ADV/")]

    manifest: dict[str, dict] = {}
    adv_count = build_adv_bundles(args.cache_dir, args.adv_dir, args.out_dir, vl_adv_paths, manifest)
    print(f"Built {adv_count} ADV bundles.")

    tex_count = build_texture_bundles(
        args.cache_dir, args.img_dir, args.bg_texture_dir, args.gacha_banner, args.out_dir, vl_all_paths, manifest
    )
    print(f"Built {tex_count} Tutorial/Banner/ADV-BG texture bundles.")

    still_count = build_still_texture_bundles(
        args.cache_dir, args.still_texture_dir, args.out_dir, vl_all_paths, manifest
    )
    print(f"Built {still_count} ADV Still texture bundles.")

    chara_icon_count = build_chara_icon_bundles(
        args.cache_dir, args.chara_icon_dir, args.out_dir, vl_all_paths, manifest
    )
    print(f"Built {chara_icon_count} missing Character Portrait/Icon bundles.")

    ft_count = build_field_title_bundles(
        args.cache_dir, args.field_title_dir, args.out_dir, vl_all_paths, manifest
    )
    print(f"Built {ft_count} FieldTitle prefab bundles.")

    build_spawnlist_99(args.cache_dir, args.spawn99, args.out_dir, manifest)
    print("Built Game/Field/MapArea/Data/spawnlist_99_001.dat.")

    build_maparea_99_001(args.cache_dir, args.out_dir, manifest)

    vo_real, vo_silent = build_adv_voice_bundles(
        args.cache_dir, args.voices_dir, args.out_dir, vl_all_paths, manifest
    )
    print(f"Built {vo_real + vo_silent} Tutorial/Ch.1/Ch.2 ADV voice bundles ({vo_real} real JP voices, {vo_silent} silent fallback).")

    bgm_count = build_bgm_bundles(args.cache_dir, args.musics_dir, args.out_dir, vl_all_paths, manifest)
    print(f"Built {bgm_count} missing BGM AudioClip bundles (including normal battle / tutorial themes).")

    icon_counts = build_icon_bundles(args.cache_dir, args.out_dir, vl_all_paths, manifest)
    print(f"Built missing Icon bundles: {icon_counts} (total={sum(icon_counts.values())}).")

    manifest_out = {
        "generatedUtc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "versionTag": time.strftime("%Y%m%d%H%M%S", time.gmtime()),
        "count": len(manifest),
        "entries": manifest,
    }
    (args.out_dir / "custom_manifest.json").write_text(
        json.dumps(manifest_out, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    print(f"Done! Total custom bundles={len(manifest)} in {time.perf_counter() - t0:.2f}s -> {args.out_dir}")


if __name__ == "__main__":
    main()
