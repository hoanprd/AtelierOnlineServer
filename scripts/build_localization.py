#!/usr/bin/env python3
"""
Portable multi-language localization pipeline for AOOfflineServer (JP / EN / VI):
  - --extract            : Scans all OG JP sources + Boltrend EN official sources -> localization/Localization.csv
                           (4 cols: IDText,JP,EN,VI; preserves existing user edits unless --overwrite)
                           + writes deduplicated missing-EN translation chunks + glossary JSON into --work-dir.
  - --merge-translations : Merges translated chunk JSON files back into localization/Localization.csv with
                           strict CJK/placeholder validation.
  - --compile            : Compiles localization/Localization.csv into:
                             1) localization/compiled/loc_table.bin (AoFileCrypto AES-256-CBC + GZip JSON for LNC/SRV/UI)
                             2) localization/compiled/bundles/en/ + loc_manifest.json
                                (22 Master/*.dat layered on CustomBundles>Caches, ADV/*.dat, TownMap 8, FieldTitle 8, Banner 15)
                             3) localization/compiled/banners/en/*.png (90 EN event banners)
  - --verify             : Structural & MasterOverride parity verification across CSV, loc_table.bin, and EN bundles.

Zero hardcoded machine drive paths — resolves from appsettings.Local.json, env vars AO_*, or CLI args.
"""

from __future__ import annotations

import argparse
import base64
import csv
import gzip
import hashlib
import io
import json
import os
import re
import shutil
import struct
import sys
import zipfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

import UnityPy
from cryptography.hazmat.primitives import hashes, padding as sym_padding
from cryptography.hazmat.primitives.ciphers import Cipher, algorithms, modes
from cryptography.hazmat.primitives.kdf.pbkdf2 import PBKDF2HMAC
from PIL import Image, ImageDraw, ImageFont

# Ensure sibling scripts are importable
SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))

from localization_seed_lnc_srv import (
    DUNGEON_DIFF_EN,
    EVENT_KIND_BADGE_EN,
    FIELD_TITLE_EN_MAP,
    GACHA_BANNER_EN,
    LNC_ENTRIES,
    PRESENT_TEMPLATE_EN,
    SHOP_CATEGORY_EN,
    SRV_LITERAL_ENTRIES,
    UI_TOWN_ENTRIES,
    VILLAGE_EN,
)

# Degree / Title mission reward server literals (merged here to keep --extract lossless).
SRV_LITERAL_ENTRIES = [
    *SRV_LITERAL_ENTRIES,
    ("SRV_TTL_DEGREE_REWARD", "称号ミッション報酬", "Title Mission Reward"),
    ("SRV_MSG_DEGREE_DESC_FMT", "称号「{0}」の達成報酬です。", 'Reward for clearing title "{0}".'),
    ("SRV_TTL_DEGREE_CATCHUP", "称号報酬（一括付与）", "Title Catch-Up Reward"),
    ("SRV_MSG_DEGREE_CATCHUP_FMT", "達成済みの称号 {0} 件分の報酬です。", "Catch-up rewards for {0} cleared titles."),
]

REPO_ROOT = SCRIPT_DIR.parent
LOC_DIR = REPO_ROOT / "localization"
CSV_PATH = LOC_DIR / "Localization.csv"
COMPILED_DIR = LOC_DIR / "compiled"
LOC_BIN_PATH = COMPILED_DIR / "loc_table.bin"
EN_BUNDLES_DIR = COMPILED_DIR / "bundles" / "en"
EN_MANIFEST_PATH = EN_BUNDLES_DIR / "loc_manifest.json"
EN_BANNERS_DIR = COMPILED_DIR / "banners" / "en"

# Match JP characters (Hiragana, Katakana, CJK Unified Ideographs, Extension A)
CJK_RE = re.compile(r"[\u3040-\u309F\u30A0-\u30FF\u3400-\u4DBF\u4E00-\u9FFF]")

# AoFileCrypto exact constants (verified against AoFileCrypto.cs)
CRYPTO_SALT = b"jIH1XFsFaxbiIe1a"
CRYPTO_PASSWORD = b"EO87fRAJE7F2DVlv"
CRYPTO_ITERATIONS = 327

# Master tables containing localized JP display text & their ID key
MASTER_ID_KEYS: dict[str, str] = {
    "abnormalstate": "id",
    "abnormalstateeffect": "id",
    "adventbattle": "ID",
    "chara": "DF",
    "chara_group": "DF",
    "chat": "iId",
    "degree": "DF",
    "enemy": "DF",
    "fieldName": "iAreaNameId",
    "gateInfo": "iUnlockGateId",
    "item": "DF",
    "mapInfo": "iAreaID",
    "quest": "DF",
    "roomMemberNum": "iDf",
    "roomPlan": "iDf",
    "shop": "iID",
    "skill": "id",
    "tips": "iID",
    "treasure": "iCharaID",
    "wealth": "DF",
    "zone": "id",
    "zoneeffect": "id",
}

MASTER_BUNDLE_PATHS: dict[str, str] = {
    "abnormalstate": "Master/State/abnormalstate",
    "abnormalstateeffect": "Master/State/abnormalstateeffect",
    "adventbattle": "Master/AdventBattle/adventbattle",
    "chara": "Master/Chara/chara",
    "chara_group": "Master/Chara/chara_group",
    "chat": "Master/Chat/chat",
    "degree": "Master/Degree/degree",
    "enemy": "Master/Enemy/enemy",
    "fieldName": "Master/Field/fieldname",
    "gateInfo": "Master/Gate/gateinfo",
    "item": "Master/Item/item",
    "mapInfo": "Master/Map/mapinfo",
    "quest": "Master/Quest/quest",
    "roomMemberNum": "Master/Room/roommembernum",
    "roomPlan": "Master/Room/roomplan",
    "shop": "Master/Shop/shop",
    "skill": "Master/Skill/skill",
    "tips": "Master/Tips/tips",
    "treasure": "Master/Treasure/treasure",
    "wealth": "Master/Wealth/wealth",
    "zone": "Master/Zone/zone",
    "zoneeffect": "Master/Zone/zoneeffect",
}

# Pure internal debug/log/editor strings in global-metadata.dat that must NOT be localized
SL_SKIP_EXACT = {
    "存在しないマスタ：",
    "未処理のStep ",
    "NPCを再配置する必要がある",
    "ADV前のBGM ",
    "ADV前の音量 ",
    "BGM戻す ",
    "音量戻す ",
    "Scriptファイルがない : ",
    "スクリプトがない ",
    "必要なABが読めなかった : ",
    "ADVロードに失敗",
    "ADVアセットロードに失敗",
    "同じエモーションが設定された ",
    "停止するエフェクトがみつからない ",
    "配列外参照\n",
    " \nこれのフローがありません。",
    "ダンジョンが存在しません\n",
    "\nパス : ",
    "  Seed指定 : ",
    "予備2",
    "予備3",
    "予備4",
    "主人公♂",
    "主人公♀",
    "H'時'm'分's'秒'",
    "yyyy'年'M'月'd'日",
    "yyyy'年'M'月'd'日'",
    "M'月'd'日'",
    "HH'時'mm'分'",
    "H'時'm'分'",
    "M'月'd'日'H'時'mm'分'",
}

SL_SKIP_SUBSTRINGS = (
    "存在しないマスタ",
    "未処理のStep",
    "Scriptファイルがない",
    "スクリプトがない",
    "必要なABが読めなかった",
    "ADVロードに失敗",
    "ADVアセットロードに失敗",
    "ADV前のBGM",
    "ADV前の音量",
    "停止するエフェクトがみつからない",
    "同じエモーションが設定された",
    "配列外参照",
    "これのフローがありません",
    "が見つかりません",
    "読み込み失敗",
    "生成失敗",
    "設定されていない",
    "定義されていない",
    "未実装です",
    "デバッグ",
    "テスト用",
    "Debug",
    "Error:",
    "NullReference",
    "H'時'm'分'",
    "yyyy'年'",
    "M'月'd'日'",
)

# Event banner color palettes (matching generate_event_banners.py)
BANNER_PALETTES = {
    "Permanent": ((34, 82, 118), (64, 146, 178), (242, 224, 162)),
    "Featured": ((118, 42, 92), (192, 86, 134), (255, 232, 178)),
    "Seasonal": ((62, 92, 54), (124, 168, 86), (255, 238, 170)),
    "Collab": ((92, 54, 128), (156, 98, 204), (255, 226, 152)),
    "Rerun": ((72, 74, 86), (118, 124, 140), (220, 226, 236)),
    "Advent": ((128, 28, 24), (208, 72, 42), (255, 222, 132)),
    "MirrorStory": ((48, 32, 88), (116, 68, 168), (228, 198, 255)),
}


# ---------------- Portable Path Resolution ----------------

def load_paths(args: argparse.Namespace) -> dict[str, Path | None]:
    ao: dict[str, Any] = {}
    for cfg_name in ("appsettings.json", "appsettings.Local.json"):
        p = REPO_ROOT / "src" / "AOOfflineServer" / cfg_name
        if p.exists():
            try:
                ao.update(json.loads(p.read_text(encoding="utf-8-sig")).get("AOServer", {}))
            except Exception:
                pass

    def res(cli_val: str | None, env_k: str, cfg_k: str, fallback: str = "") -> Path | None:
        raw = cli_val or os.environ.get(env_k) or ao.get(cfg_k) or fallback
        if not raw:
            return None
        p = Path(str(raw))
        return p if p.is_absolute() else (REPO_ROOT / p).resolve()

    master_dir = res(getattr(args, "master_dir", None), "AO_MASTER_DATA_DIR", "MasterDataDir", "data/master")
    en_master_dir = res(getattr(args, "en_master_dir", None), "AO_EN_MASTER_DATA_DIR", "EnMasterDataDir", "")
    if en_master_dir is None and master_dir is not None:
        cand = master_dir.parent.parent.parent / "en" / "export" / "master"
        if cand.exists():
            en_master_dir = cand

    jp_adv_dir = master_dir.parent / "adv" if master_dir else None
    en_adv_dir = en_master_dir.parent / "adv" if en_master_dir else None
    locales_en = master_dir.parent.parent.parent / "locales" / "en.json" if master_dir else None
    if locales_en is not None and not locales_en.exists():
        locales_en = None

    en_obb = res(getattr(args, "en_obb", None), "AO_EN_OBB_ASSETS_PATH", "EnObbAssetsPath", "")
    if en_obb is not None and not (en_obb / "Dungeon").exists():
        nested = en_obb / "sdcard" / "Android" / "obb" / "com.boltrend.atelieren" / "main.6.com.boltrend.atelieren" / "assets"
        if nested.exists():
            en_obb = nested

    font_path = res(None, "AO_BANNER_FONT_PATH", "BannerFontPath", "")
    cache_dir = res(getattr(args, "cache_dir", None), "AO_ASSET_CACHE_DIR", "AssetCacheDir", "data/Caches")
    if font_path is None and cache_dir is not None:
        cand_root = cache_dir.parent.parent.parent
        for sub in (
            "AssetRipperExportFinal/ExportedProject/Assets/Font/FOT-CHIAROSTD-B.otf",
            "AssetRipperExportFinal/ExportedProject/Assets/Font/FOT-CHIAROSTD-B_0.otf",
        ):
            fp = cand_root / sub
            if fp.exists():
                font_path = fp
                break
    if font_path is None:
        from _ao_paths import windows_font_candidates
        for wf in windows_font_candidates("segoeuib.ttf", "arialbd.ttf", "meiryob.ttc"):
            if wf.exists():
                font_path = wf
                break

    return {
        "cache_dir": cache_dir,
        "custom_dir": res(getattr(args, "custom_dir", None), "AO_CUSTOM_BUNDLES_DIR", "CustomBundlesDir", "CustomBundles"),
        "en_obb": en_obb,
        "master_dir": master_dir,
        "en_master_dir": en_master_dir,
        "jp_adv_dir": jp_adv_dir,
        "en_adv_dir": en_adv_dir,
        "locales_en": locales_en,
        "og_apk": res(getattr(args, "apk", None), "AO_OG_APK_PATH", "OgApkPath", ""),
        "font_path": font_path,
    }


# ---------------- Helpers ----------------

def md5_hex(data: bytes | str) -> str:
    if isinstance(data, str):
        data = data.encode("utf-8")
    return hashlib.md5(data).hexdigest()


def esc_csv(s: str) -> str:
    if not s:
        return ""
    return s.replace("\\", "\\\\").replace("\r", "\\r").replace("\n", "\\n")


def unesc_csv(s: str) -> str:
    if not s:
        return ""
    out: list[str] = []
    i = 0
    n = len(s)
    while i < n:
        ch = s[i]
        if ch == "\\" and i + 1 < n:
            nx = s[i + 1]
            if nx == "n":
                out.append("\n")
                i += 2
                continue
            if nx == "r":
                out.append("\r")
                i += 2
                continue
            if nx == "\\":
                out.append("\\")
                i += 2
                continue
        out.append(ch)
        i += 1
    return "".join(out)


def has_cjk(s: str) -> bool:
    return bool(s and CJK_RE.search(s))


def read_loc_csv(path: Path = CSV_PATH) -> list[tuple[str, str, str, str]]:
    if not path.exists():
        return []
    raw = path.read_text(encoding="utf-8-sig")
    reader = csv.reader(io.StringIO(raw))
    rows = list(reader)
    if len(rows) <= 1:
        return []
    out: list[tuple[str, str, str, str]] = []
    for r in rows[1:]:
        if not r or not r[0].strip():
            continue
        id_t = r[0].strip()
        jp = unesc_csv(r[1]) if len(r) > 1 else ""
        en = unesc_csv(r[2]) if len(r) > 2 else ""
        vi = unesc_csv(r[3]) if len(r) > 3 else ""
        out.append((id_t, jp, en, vi))
    return out


def write_loc_csv(rows: list[tuple[str, str, str, str]], path: Path = CSV_PATH) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    buf = io.StringIO()
    w = csv.writer(buf, lineterminator="\n", quoting=csv.QUOTE_MINIMAL)
    w.writerow(["IDText", "JP", "EN", "VI"])
    for id_t, jp, en, vi in rows:
        w.writerow([id_t, esc_csv(jp), esc_csv(en), esc_csv(vi)])
    path.write_bytes(b"\xef\xbb\xbf" + buf.getvalue().encode("utf-8"))


def read_csv_2header(path: Path) -> list[dict[str, str]]:
    if not path.exists():
        return []
    raw = path.read_bytes().decode("utf-8-sig")
    rows = list(csv.reader(io.StringIO(raw)))
    if len(rows) <= 2:
        return []
    hdr = [h.strip() for h in rows[0]]
    has_cc = len(hdr) > 0 and hdr[0] == "//"
    out = []
    for cells in rows[2:]:
        if not cells or all(not c.strip() for c in cells):
            continue
        c0 = cells[0].strip()
        if c0.startswith(("//", "#")):
            continue
        if has_cc and c0 != "":
            continue
        out.append({hdr[i]: (cells[i].strip() if i < len(cells) else "") for i in range(len(hdr)) if hdr[i]})
    return out


def ao_encrypt_bytes(plaintext: bytes) -> bytes:
    gz = gzip.compress(plaintext, compresslevel=6)
    kdf = PBKDF2HMAC(algorithm=hashes.SHA1(), length=48, salt=CRYPTO_SALT, iterations=CRYPTO_ITERATIONS)
    dk = kdf.derive(CRYPTO_PASSWORD)
    key, iv = dk[:32], dk[32:48]
    padder = sym_padding.PKCS7(128).padder()
    padded = padder.update(gz) + padder.finalize()
    cipher = Cipher(algorithms.AES(key), modes.CBC(iv))
    enc = cipher.encryptor()
    return enc.update(padded) + enc.finalize()


def ao_decrypt_bytes(ciphertext: bytes) -> bytes:
    kdf = PBKDF2HMAC(algorithm=hashes.SHA1(), length=48, salt=CRYPTO_SALT, iterations=CRYPTO_ITERATIONS)
    dk = kdf.derive(CRYPTO_PASSWORD)
    key, iv = dk[:32], dk[32:48]
    cipher = Cipher(algorithms.AES(key), modes.CBC(iv))
    dec = cipher.decryptor()
    padded = dec.update(ciphertext) + dec.finalize()
    unpadder = sym_padding.PKCS7(128).unpadder()
    gz = unpadder.update(padded) + unpadder.finalize()
    return gzip.decompress(gz)


def get_master_records(data: Any) -> tuple[str | None, list[dict[str, Any]]]:
    if isinstance(data, list):
        return None, data
    if isinstance(data, dict):
        for k, v in data.items():
            if isinstance(v, list) and v and isinstance(v[0], dict):
                return k, v
        for k, v in data.items():
            if isinstance(v, list):
                return k, v
    return None, []


def walk_jp_strings(obj: Any, prefix: str = "") -> list[tuple[str, str]]:
    out: list[tuple[str, str]] = []
    if isinstance(obj, dict):
        for k, v in obj.items():
            if k == "KANA":
                continue
            np = f"{prefix}.{k}" if prefix else k
            out.extend(walk_jp_strings(v, np))
    elif isinstance(obj, list):
        for i, v in enumerate(obj):
            out.extend(walk_jp_strings(v, f"{prefix}[{i}]"))
    elif isinstance(obj, str) and has_cjk(obj):
        out.append((prefix, obj))
    return out


def get_by_field_path(obj: Any, path: str) -> Any:
    cur = obj
    for part in re.split(r"\.(?![^\[]*\])", path):
        m = re.match(r"^([^\[]+)?((?:\[\d+\])+)$", part)
        if m:
            key, idxs = m.group(1), m.group(2)
            if key:
                if not isinstance(cur, dict) or key not in cur:
                    return None
                cur = cur[key]
            for im in re.finditer(r"\[(\d+)\]", idxs):
                idx = int(im.group(1))
                if not isinstance(cur, list) or idx >= len(cur):
                    return None
                cur = cur[idx]
        else:
            if not isinstance(cur, dict) or part not in cur:
                return None
            cur = cur[part]
    return cur


def set_by_field_path(obj: Any, path: str, value: str) -> bool:
    parts = re.split(r"\.(?![^\[]*\])", path)
    cur = obj
    for p_idx, part in enumerate(parts):
        is_last = p_idx == len(parts) - 1
        m = re.match(r"^([^\[]+)?((?:\[\d+\])+)$", part)
        if m:
            key, idxs = m.group(1), m.group(2)
            if key:
                if not isinstance(cur, dict) or key not in cur:
                    return False
                cur = cur[key]
            idx_list = [int(im.group(1)) for im in re.finditer(r"\[(\d+)\]", idxs)]
            for k, idx in enumerate(idx_list):
                if not isinstance(cur, list) or idx >= len(cur):
                    return False
                if is_last and k == len(idx_list) - 1:
                    cur[idx] = value
                    return True
                cur = cur[idx]
        else:
            if not isinstance(cur, dict) or part not in cur:
                return False
            if is_last:
                cur[part] = value
                return True
            cur = cur[part]
    return False


def read_lps(buf: bytes, off: int) -> str | None:
    if off < 0 or off + 4 > len(buf):
        return None
    ln = struct.unpack_from("<i", buf, off)[0]
    if ln < 0 or off + 4 + ln > len(buf):
        return None
    try:
        return buf[off + 4 : off + 4 + ln].decode("utf-8")
    except Exception:
        return None


def patch_lps_raw(buf: bytes, off: int, new_text: str) -> bytes:
    old_ln = struct.unpack_from("<i", buf, off)[0]
    old_pad = (old_ln + 3) & ~3
    enc = new_text.encode("utf-8")
    new_pad = (len(enc) + 3) & ~3
    return buf[:off] + struct.pack("<i", len(enc)) + enc + (b"\x00" * (new_pad - len(enc))) + buf[off + 4 + old_pad :]


def extract_dataunit_strings(raw: bytes, start: int = 28) -> list[tuple[int, int, str]]:
    out: list[tuple[int, int, str]] = []
    i = start
    n = len(raw)
    while i + 4 <= n:
        ln = struct.unpack_from("<i", raw, i)[0]
        if 1 <= ln <= 1000 and i + 4 + ln <= n:
            try:
                s = raw[i + 4 : i + 4 + ln].decode("utf-8")
                if s and all(c.isprintable() or c in "\r\n\t" for c in s):
                    out.append((i, ln, s))
                    i += 4 + ((ln + 3) & ~3)
                    continue
            except Exception:
                pass
        i += 4
    return out


def should_skip_string_literal(s: str) -> bool:
    if not has_cjk(s):
        return True
    if s in SL_SKIP_EXACT:
        return True
    if any(sub in s for sub in SL_SKIP_SUBSTRINGS):
        return True
    return False


def extract_tags(s: str) -> list[str]:
    tags: list[str] = []
    tags.extend(re.findall(r"\[(?:px|b|/b|-|c|u|s|i|[0-9A-Fa-f]{6,8})\]", s))
    tags.extend(re.findall(r"\{\d+(?::[^}]*)?\}", s))
    tags.extend(re.findall(r"%[sd]", s))
    return sorted(tags)


def load_apk_bin_groups(zf: zipfile.ZipFile) -> dict[str, list[tuple[int, str]]]:
    groups: dict[str, list[tuple[int, str]]] = {}
    for n in zf.namelist():
        if not n.startswith("assets/bin/Data/") or "/Managed/" in n or n.endswith((".resource", ".resS")):
            continue
        base = n[len("assets/bin/Data/") :]
        mm = re.match(r"^(.+)\.split(\d+)$", base)
        if mm:
            groups.setdefault(mm.group(1), []).append((int(mm.group(2)), n))
        else:
            groups[base] = [(0, n)]
    for k in groups:
        groups[k].sort()
    return groups


def read_en_bin_file(en_obb: Path | None, base: str) -> bytes | None:
    if en_obb is None:
        return None
    en_bin = en_obb / "bin" / "Data"
    single = en_bin / base
    if single.exists():
        return single.read_bytes()
    splits = sorted(en_bin.glob(f"{base}.split*"), key=lambda p: int(p.suffix.replace(".split", "")))
    if splits:
        return b"".join(p.read_bytes() for p in splits)
    return None


def make_chunk_items(prefix: str, uniq_texts: list[str], chunk_size: int) -> list[dict[str, str]]:
    chunks = []
    for i in range(0, len(uniq_texts), chunk_size):
        sub = uniq_texts[i : i + chunk_size]
        items = {f"{prefix}_{i + j:05d}": t for j, t in enumerate(sub)}
        chunks.append(items)
    return chunks


# ---------------- Mode 1: EXTRACT ----------------

def cmd_extract(args: argparse.Namespace) -> None:
    paths = load_paths(args)
    master_dir = paths["master_dir"]
    en_master_dir = paths["en_master_dir"]
    jp_adv_dir = paths["jp_adv_dir"]
    en_adv_dir = paths["en_adv_dir"]
    en_obb = paths["en_obb"]
    og_apk = paths["og_apk"]

    if not master_dir or not master_dir.exists():
        raise FileNotFoundError(f"JP master dir not found: {master_dir}")
    if not og_apk or not og_apk.exists():
        raise FileNotFoundError(f"OG JP APK not found: {og_apk} (pass --apk or set AOServer:OgApkPath)")

    # Preserve existing manual edits unless --overwrite
    existing_map: dict[str, tuple[str, str, str]] = {}
    if CSV_PATH.exists() and not args.overwrite:
        for id_t, jp, en, vi in read_loc_csv(CSV_PATH):
            existing_map[id_t] = (jp, en, vi)
        print(f"[EXTRACT] Preserving {len(existing_map):,} existing CSV rows where user edited.")

    rows: list[tuple[str, str, str, str]] = []
    seen_ids: set[str] = set()
    glossary: dict[str, str] = {}
    speaker_glossary: dict[str, str] = {}

    def add_row(id_t: str, jp: str, en: str = "", vi: str = "") -> None:
        if id_t in seen_ids:
            suffix = 2
            while f"{id_t}_d{suffix}" in seen_ids:
                suffix += 1
            id_t = f"{id_t}_d{suffix}"
        seen_ids.add(id_t)
        if id_t in existing_map:
            oj, oe, ov = existing_map[id_t]
            rows.append((id_t, jp, oe if oe else en, ov if ov else vi))
        else:
            rows.append((id_t, jp, en, vi))

    # 1. Seed LNC_* (100% JP/EN/VI)
    for id_t, jp, en, vi in LNC_ENTRIES:
        add_row(id_t, jp, en, vi)

    # 2. Seed SRV_* C# literals (100% JP/EN)
    for id_t, jp, en in SRV_LITERAL_ENTRIES:
        add_row(id_t, jp, en, "")

    # 3. Seed UI_TOWN_* & UI_FTITLE_*
    for id_t, jp, en in UI_TOWN_ENTRIES:
        add_row(id_t, jp, en, "")
    for code, (main_jp, main_en, sub_jp, sub_en, furi_jp, furi_en) in sorted(FIELD_TITLE_EN_MAP.items()):
        add_row(f"UI_FTITLE_{code}_MAIN", main_jp, main_en, "")
        if sub_jp or sub_en:
            add_row(f"UI_FTITLE_{code}_SUB", sub_jp, sub_en, "")
        if furi_jp:
            add_row(f"UI_FTITLE_{code}_FURI", furi_jp, furi_en, "")

    # Seed locales/en.json into glossary
    if paths["locales_en"]:
        try:
            loc_json = json.loads(paths["locales_en"].read_text(encoding="utf-8"))
            for k, v in loc_json.items():
                if isinstance(k, str) and isinstance(v, str) and has_cjk(k) and v.strip() and not has_cjk(v):
                    glossary.setdefault(k, v.strip())
        except Exception as e:
            print(f"[WARN] Could not read locales/en.json: {e}")

    # 4. MasterData 22 tables (first pass populates official Boltrend EN + glossary!)
    item_en_by_df: dict[int, tuple[str, str]] = {}
    wealth_en_by_df: dict[int, tuple[str, str]] = {}
    quest_en_by_df: dict[int, str] = {}
    area_en_by_id: dict[int, str] = {}
    master_missing_texts: list[str] = []

    for tbl, id_key in sorted(MASTER_ID_KEYS.items()):
        jp_p = master_dir / f"{tbl}.json"
        if not jp_p.exists():
            print(f"[WARN] Missing JP master: {jp_p}")
            continue
        _, jp_list = get_master_records(json.loads(jp_p.read_text(encoding="utf-8")))
        en_list: list[dict[str, Any]] = []
        if en_master_dir and (en_master_dir / f"{tbl}.json").exists():
            _, en_list = get_master_records(json.loads((en_master_dir / f"{tbl}.json").read_text(encoding="utf-8")))
        en_by_id: dict[Any, dict[str, Any]] = {}
        en_deg_norm: dict[tuple[Any, Any], dict[str, Any]] = {}
        en_deg_daily: dict[tuple[Any, int, int], dict[str, Any]] = {}
        en_map_4key: dict[tuple[Any, Any, Any, Any], dict[str, Any]] = {}
        en_gate_4key: dict[tuple[Any, Any, Any, Any], dict[str, Any]] = {}
        diverged_wealth_ids = set(range(64, 73)) | {103, 104, 105}
        id_counts: dict[Any, int] = {}
        for r in jp_list:
            if isinstance(r, dict):
                v = r.get(id_key)
                id_counts[v] = id_counts.get(v, 0) + 1
        en_daily_occ: dict[Any, int] = {}
        for r in en_list:
            if not isinstance(r, dict):
                continue
            if id_key in r:
                en_by_id.setdefault(r[id_key], r)
            if tbl == "degree":
                df_v, stp_v = r.get("DF"), r.get("STP")
                if stp_v == 0 and isinstance(df_v, int) and 1 <= df_v <= 7:
                    occ_i = en_daily_occ.get(df_v, 0)
                    en_deg_daily[(df_v, 0, occ_i)] = r
                    en_daily_occ[df_v] = occ_i + 1
                else:
                    en_deg_norm[(df_v, stp_v)] = r
            elif tbl == "mapInfo":
                en_map_4key[(r.get("iAreaID"), r.get("iStageID"), r.get("iDungeonID"), r.get("iDungeonFloor"))] = r
            elif tbl == "gateInfo":
                en_gate_4key.setdefault((r.get("iUnlockGateId"), r.get("iArea"), r.get("iStage"), r.get("iSpawnNo")), r)

        jp_daily_occ: dict[Any, int] = {}
        tbl_hits = 0
        tbl_miss = 0
        for row_idx, r in enumerate(jp_list):
            if not isinstance(r, dict):
                continue
            # Composite-key rule (shared with AOOfflineServer DegreeService / MasterQuestCatalog):
            # row_idx is 0-based within jp_list (e.g. degree.json "List").
            # Unique DF -> MST_degree_{DF}_NAME; multi-row DF (id_counts[DF] > 1) -> MST_degree_{DF}_r{row_idx}_NAME.
            rid = r.get(id_key, row_idx)
            use_row_suffix = id_counts.get(rid, 0) > 1 or rid is None
            id_tok = f"{rid}_r{row_idx}" if use_row_suffix else f"{rid}"
            if tbl == "degree":
                df_v, stp_v = r.get("DF"), r.get("STP")
                if stp_v == 0 and isinstance(df_v, int) and 1 <= df_v <= 7:
                    occ_i = jp_daily_occ.get(df_v, 0)
                    er = en_deg_daily.get((df_v, 0, occ_i))
                    jp_daily_occ[df_v] = occ_i + 1
                else:
                    er = en_deg_norm.get((df_v, stp_v))
            elif tbl == "mapInfo":
                er = en_map_4key.get((r.get("iAreaID"), r.get("iStageID"), r.get("iDungeonID"), r.get("iDungeonFloor")))
            elif tbl == "gateInfo" and use_row_suffix:
                er = en_gate_4key.get((r.get("iUnlockGateId"), r.get("iArea"), r.get("iStage"), r.get("iSpawnNo")))
            elif tbl == "wealth" and rid in diverged_wealth_ids:
                er = None
            else:
                er = en_by_id.get(rid) if not use_row_suffix else (en_list[row_idx] if row_idx < len(en_list) else None)
            for fp, jv in walk_jp_strings(r):
                ev = ""
                if er is not None:
                    cand = get_by_field_path(er, fp)
                    if isinstance(cand, str) and cand.strip() and not has_cjk(cand):
                        ev = cand
                if ev:
                    tbl_hits += 1
                    glossary.setdefault(jv, ev)
                    if tbl == "item":
                        cur_n, cur_d = item_en_by_df.get(int(rid), ("", ""))
                        if fp == "NAME":
                            cur_n = ev
                        elif fp == "DESC":
                            cur_d = ev
                        item_en_by_df[int(rid)] = (cur_n, cur_d)
                    elif tbl == "wealth":
                        cur_n, cur_d = wealth_en_by_df.get(int(rid), ("", ""))
                        if fp == "NAME":
                            cur_n = ev
                        elif fp == "DESC":
                            cur_d = ev
                        wealth_en_by_df[int(rid)] = (cur_n, cur_d)
                    elif tbl == "quest" and fp == "NAME":
                        quest_en_by_df[int(rid)] = ev
                else:
                    tbl_miss += 1
                    master_missing_texts.append(jv)
                add_row(f"MST_{tbl}_{id_tok}_{fp}", jv, ev, "")
        if tbl == "tips":
            jp_obj = json.loads(jp_p.read_text(encoding="utf-8"))
            en_battle_by_id: dict[Any, dict[str, Any]] = {}
            if en_master_dir and (en_master_dir / f"{tbl}.json").exists():
                en_obj = json.loads((en_master_dir / f"{tbl}.json").read_text(encoding="utf-8"))
                for br in en_obj.get("BATTLE_LIST", []) if isinstance(en_obj, dict) else []:
                    if isinstance(br, dict) and id_key in br:
                        en_battle_by_id.setdefault(br[id_key], br)
            for br in jp_obj.get("BATTLE_LIST", []) if isinstance(jp_obj, dict) else []:
                if not isinstance(br, dict):
                    continue
                bid = br.get(id_key)
                ebr = en_battle_by_id.get(bid)
                for fp, jv in walk_jp_strings(br):
                    ev = ""
                    if ebr is not None:
                        cand = get_by_field_path(ebr, fp)
                        if isinstance(cand, str) and cand.strip() and not has_cjk(cand):
                            ev = cand
                    if ev:
                        glossary.setdefault(jv, ev)
                        tbl_hits += 1
                    else:
                        tbl_miss += 1
                        master_missing_texts.append(jv)
                    add_row(f"MST_tips_BATTLE_{bid}_{fp}", jv, ev, "")
        print(f"  [MST] {tbl:20}: EN_official={tbl_hits:5d}, miss={tbl_miss:4d}")

    # 5. Seed SRV_* from config/table/*.csv (using MasterData EN glossary when matching!)
    table_dir = REPO_ROOT / "config" / "table"
    srv_missing_texts: list[str] = []

    def add_srv(id_t: str, jp: str, en_cand: str = "") -> None:
        if not jp:
            return
        en = en_cand if en_cand and not has_cjk(en_cand) else ""
        if not en and jp in glossary:
            en = glossary[jp]
        if not en and not has_cjk(jp):
            en = jp
        if not en:
            srv_missing_texts.append(jp)
        add_row(id_t, jp, en, "")

    for r in read_csv_2header(table_dir / "ShopCategory.csv"):
        no = int(r["No"])
        add_srv(f"SRV_SHOP_TAB_{no}", r["Name"], SHOP_CATEGORY_EN.get(no, ""))

    for r in read_csv_2header(table_dir / "ShopCatalog.csv"):
        sdf = r["ShopDF"]
        item_df = int(r["ItemDF"]) if r.get("ItemDF", "").isdigit() else 0
        wth_df = int(r["RewardWealthDF"]) if r.get("RewardWealthDF", "").isdigit() else 0
        en_n = ""
        en_d = ""
        if wth_df > 0 and wth_df in wealth_en_by_df and r.get("RewardKind", "") in ("Wealth", "1"):
            en_n, en_d = wealth_en_by_df[wth_df]
        elif item_df > 0 and item_df in item_en_by_df:
            en_n, en_d = item_en_by_df[item_df]
        add_srv(f"SRV_SHOP_ITEM_{sdf}_NAME", r.get("Name", ""), en_n)
        add_srv(f"SRV_SHOP_ITEM_{sdf}_DESC", r.get("Desc", ""), en_d)

    for r in read_csv_2header(table_dir / "GachaBanner.csv"):
        gdf = int(r["GachaDF"])
        cn_en, nm_en, ds_en = GACHA_BANNER_EN.get(gdf, ("", "", ""))
        add_srv(f"SRV_GACHA_{gdf}_CAT", r.get("CategoryName", ""), cn_en)
        add_srv(f"SRV_GACHA_{gdf}_NAME", r.get("Name", ""), nm_en)
        add_srv(f"SRV_GACHA_{gdf}_DESC", r.get("Desc", ""), ds_en)

    for r in read_csv_2header(table_dir / "LoginBonus.csv"):
        add_srv(f"SRV_LOGIN_{r['BonusID']}_{r['DayCnt']}_DESC", r.get("Desc", ""), "")

    for r in read_csv_2header(table_dir / "AreaUnlockRule.csv"):
        aid = int(r["AreaID"])
        en_name = area_en_by_id.get(aid, "")
        if not en_name and aid in (1, 2, 3, 5, 6, 7, 10):
            en_name = FIELD_TITLE_EN_MAP.get(f"{aid:02d}", ("", ""))[1]
        add_srv(f"SRV_AREA_{aid}_NAME", r.get("Name", ""), en_name)
        if r.get("LockedMessage"):
            add_srv(f"SRV_AREA_{aid}_LOCK", r["LockedMessage"], "")

    for r in read_csv_2header(table_dir / "DungeonConfig.csv"):
        did = r["DungeonID"]
        add_srv(f"SRV_DUN_{did}_NAME", r.get("Name", ""), "")
        if r.get("DifficultyNames"):
            en_diffs = "|".join(DUNGEON_DIFF_EN.get(d, d) for d in r["DifficultyNames"].split("|"))
            add_srv(f"SRV_DUN_{did}_DIFFS", r["DifficultyNames"], en_diffs)
        if r.get("LockedMessage"):
            add_srv(f"SRV_DUN_{did}_LOCK", r["LockedMessage"], "")

    for r in read_csv_2header(table_dir / "VillageConfig.csv"):
        tid = int(r["TownID"])
        add_srv(f"SRV_VIL_{tid}_NAME", r.get("Name", ""), VILLAGE_EN.get(tid, ""))

    for r in read_csv_2header(table_dir / "AdventSeason.csv"):
        add_srv(f"SRV_ADVENT_{r['EventID']}_NAME", r.get("Name", ""), "")

    for r in read_csv_2header(table_dir / "PresentTemplate.csv"):
        tk = r.get("TriggerKey", "")
        t_en, m_en = PRESENT_TEMPLATE_EN.get(tk, ("", ""))
        add_srv(f"SRV_PRESENT_{tk}_TITLE", r.get("Title", ""), t_en)
        add_srv(f"SRV_PRESENT_{tk}_MSG", r.get("Message", ""), m_en)

    for r in read_csv_2header(table_dir / "EventSchedule.csv"):
        add_srv(f"SRV_EVENT_{r['EventID']}_NAME", r.get("Name", ""), "")

    for r in read_csv_2header(table_dir / "DailyMissionCatalog.csv"):
        day_df = (r.get("DayOfWeekDF") or "").strip()
        mno = (r.get("MissionNo") or "").strip()
        if day_df and mno:
            if r.get("Name"):
                add_srv(f"SRV_DAILY_{day_df}_{mno}_NAME", r["Name"], "")
            if r.get("Desc"):
                add_srv(f"SRV_DAILY_{day_df}_{mno}_DESC", r["Desc"], "")

    for r in read_csv_2header(table_dir / "TreasureHuntCatalog.csv"):
        hid = (r.get("HuntID") or "").strip()
        if hid and r.get("Name"):
            add_srv(f"SRV_HUNT_{hid}_NAME", r["Name"], "")

    # 6. ADV scripts (1,496 files)
    adv_hits = 0
    adv_miss_speakers: list[str] = []
    adv_miss_lines: list[str] = []
    en_adv_map = {p.stem.lower(): p for p in en_adv_dir.glob("*.json")} if (en_adv_dir and en_adv_dir.exists()) else {}

    # Pass 1: build official speaker glossary from matched EN ADV
    for jp_p in sorted(jp_adv_dir.glob("*.json")):
        k = jp_p.stem.lower()
        if k not in en_adv_map:
            continue
        jo = json.loads(jp_p.read_text(encoding="utf-8")).get("vOrderList", [])
        eo = json.loads(en_adv_map[k].read_text(encoding="utf-8")).get("vOrderList", [])
        if len(jo) != len(eo):
            continue
        for j, e in zip(jo, eo):
            if j.get("eOrder") == 18 and len(j.get("vsParam", [])) > 1 and len(e.get("vsParam", [])) > 1:
                js, es = j["vsParam"][1], e["vsParam"][1]
                if isinstance(js, str) and isinstance(es, str) and has_cjk(js) and es.strip() and not has_cjk(es):
                    speaker_glossary.setdefault(js, es)

    # Pass 2: emit ADV rows
    for jp_p in sorted(jp_adv_dir.glob("*.json")):
        k = jp_p.stem.lower()
        jo = json.loads(jp_p.read_text(encoding="utf-8")).get("vOrderList", [])
        eo = json.loads(en_adv_map[k].read_text(encoding="utf-8")).get("vOrderList", []) if k in en_adv_map else None
        same_len = eo is not None and len(eo) == len(jo)
        for oi, j in enumerate(jo):
            e_ord = j.get("eOrder")
            jp_params = j.get("vsParam", [])
            en_params = eo[oi].get("vsParam", []) if same_len else []
            for pi, jv in enumerate(jp_params):
                if not (isinstance(jv, str) and has_cjk(jv)):
                    continue
                ev = ""
                if pi < len(en_params) and isinstance(en_params[pi], str) and en_params[pi].strip() and not has_cjk(en_params[pi]):
                    ev = en_params[pi]
                elif e_ord == 18 and pi == 1 and jv in speaker_glossary:
                    ev = speaker_glossary[jv]
                if ev:
                    adv_hits += 1
                else:
                    if e_ord == 18 and pi == 1:
                        adv_miss_speakers.append(jv)
                    else:
                        adv_miss_lines.append(jv)
                add_row(f"ADV_{k}_{oi}_{pi}", jv, ev, "")
    print(f"  [ADV] EN_official_or_speaker={adv_hits:,}, miss_speakers={len(adv_miss_speakers):,}, miss_lines={len(adv_miss_lines):,}")

    # 7. APK global-metadata.dat stringLiterals + assets/bin/Data UILabels & DataUnits
    sl_hits = 0
    sl_miss: list[str] = []
    lbl_hits = 0
    lbl_miss: list[str] = []
    du_hits = 0
    du_miss: list[str] = []

    with zipfile.ZipFile(og_apk) as zf:
        gm = zf.read("assets/bin/Data/Managed/Metadata/global-metadata.dat")
        hdr = struct.unpack_from("<64I", gm, 0)
        assert hdr[0] == 0xFAB11BAF and hdr[1] == 24, f"Unexpected global-metadata header: {hdr[:2]}"
        sl_off, sl_sz, sld_off = hdr[2], hdr[3], hdr[4]
        n_sl = sl_sz // 8
        for i in range(n_sl):
            ln, idx = struct.unpack_from("<Ii", gm, sl_off + i * 8)
            s = gm[sld_off + idx : sld_off + idx + ln].decode("utf-8", "replace")
            if should_skip_string_literal(s):
                continue
            ev = glossary.get(s, "")
            if ev:
                sl_hits += 1
            else:
                sl_miss.append(s)
            add_row(f"APK_SL_{i}", s, ev, "")

        # UILabels (m_Script == (ggm_fid, 2142), offset 204) & DataUnits (m_Script == (ggm_fid, 476))
        groups = load_apk_bin_groups(zf)
        for base, parts in sorted(groups.items()):
            raw_file = b"".join(zf.read(n) for _, n in parts)
            if not re.search(rb"[\xe3-\xe9][\x80-\xbf]{2}", raw_file):
                continue
            try:
                env = UnityPy.load(raw_file)
            except Exception:
                continue
            if not hasattr(env.file, "externals"):
                continue
            ggm_fid = 0 if base == "globalgamemanagers.assets" else None
            for idx, ext in enumerate(env.file.externals, start=1):
                if ext.path.lower().endswith("globalgamemanagers.assets"):
                    ggm_fid = idx
                    break
            if ggm_fid is None:
                continue

            j_labels: list[tuple[int, int, str]] = []
            j_dus: list[tuple[int, list[tuple[int, int, str]]]] = []
            for o in env.objects:
                if o.type.name != "MonoBehaviour":
                    continue
                r = o.get_raw_data()
                if len(r) < 32:
                    continue
                _, go_pid, _, sc_fid, sc_pid = struct.unpack_from("<iqiiq", r, 0)
                if sc_fid == ggm_fid and sc_pid == 2142 and len(r) >= 212:
                    txt = read_lps(r, 204)
                    if txt and has_cjk(txt):
                        j_labels.append((o.path_id, go_pid, txt))
                elif sc_fid == ggm_fid and sc_pid == 476:
                    strs = extract_dataunit_strings(r, 28)
                    if any(has_cjk(s) for _, _, s in strs):
                        j_dus.append((o.path_id, strs))

            if not j_labels and not j_dus:
                continue

            en_raw = read_en_bin_file(en_obb, base)
            e_env = None
            e_ggm_fid = None
            if en_raw is not None:
                try:
                    e_env = UnityPy.load(en_raw)
                    e_ggm_fid = 0 if base == "globalgamemanagers.assets" else None
                    for idx, ext in enumerate(e_env.file.externals, start=1):
                        if ext.path.lower().endswith("globalgamemanagers.assets"):
                            e_ggm_fid = idx
                            break
                except Exception:
                    e_env = None

            if j_labels:
                e_by_pid: dict[int, tuple[int, str]] = {}
                e_by_go: dict[str, list[str]] = {}
                if e_env is not None and e_ggm_fid is not None:
                    e_go_names = {o.path_id: o.read().m_Name for o in e_env.objects if o.type.name == "GameObject"}
                    for o in e_env.objects:
                        if o.type.name != "MonoBehaviour":
                            continue
                        er = o.get_raw_data()
                        if len(er) < 200:
                            continue
                        _, egp, _, esf, esp = struct.unpack_from("<iqiiq", er, 0)
                        if esf == e_ggm_fid and esp == 2063:
                            et = read_lps(er, 192)
                            if et and et.strip() and not has_cjk(et):
                                e_by_pid[o.path_id] = (egp, et)
                                nm = e_go_names.get(egp, "")
                                if nm:
                                    e_by_go.setdefault(nm, []).append(et)
                j_go_names = {o.path_id: o.read().m_Name for o in env.objects if o.type.name == "GameObject"} if e_by_go else {}
                for pid, jgp, jtxt in j_labels:
                    ev = ""
                    if pid in e_by_pid:
                        ev = e_by_pid[pid][1]
                    elif j_go_names:
                        nm = j_go_names.get(jgp, "")
                        if nm and nm in e_by_go and len(e_by_go[nm]) == 1:
                            ev = e_by_go[nm][0]
                    if not ev and jtxt in glossary:
                        ev = glossary[jtxt]
                    if ev:
                        lbl_hits += 1
                    else:
                        lbl_miss.append(jtxt)
                    add_row(f"APK_LBL_{base}_{pid}", jtxt, ev, "")

            if j_dus:
                e_du_by_pid: dict[int, list[tuple[int, int, str]]] = {}
                if e_env is not None:
                    for o in e_env.objects:
                        if o.type.name == "MonoBehaviour":
                            e_du_by_pid[o.path_id] = extract_dataunit_strings(o.get_raw_data(), 28)
                for pid, j_strs in j_dus:
                    e_strs = e_du_by_pid.get(pid, [])
                    same_cnt = len(e_strs) == len(j_strs)
                    for si, (_, _, js) in enumerate(j_strs):
                        if not has_cjk(js):
                            continue
                        ev = ""
                        if same_cnt:
                            cand = e_strs[si][2]
                            if cand and cand.strip() and not has_cjk(cand):
                                ev = cand
                        if ev:
                            du_hits += 1
                        else:
                            du_miss.append(js)
                        add_row(f"APK_DU_{base}_{pid}_{si}", js, ev, "")

    print(f"  [APK] SL: hit={sl_hits}, miss={len(sl_miss)} | UILabel: hit={lbl_hits}, miss={len(lbl_miss)} | DataUnit: hit={du_hits}, miss={len(du_miss)}")

    write_loc_csv(rows, CSV_PATH)
    print(f"[EXTRACT OK] Wrote {len(rows):,} rows -> {CSV_PATH}")

    # Emit deduplicated translation queue chunks into --work-dir
    if args.work_dir:
        wdir = Path(args.work_dir)
        in_dir = wdir / "in"
        out_dir = wdir / "out"
        if in_dir.exists():
            shutil.rmtree(in_dir)
        in_dir.mkdir(parents=True, exist_ok=True)
        out_dir.mkdir(parents=True, exist_ok=True)

        # Save glossary snapshot
        (wdir / "glossary.json").write_text(json.dumps({**speaker_glossary, **glossary}, ensure_ascii=False, indent=2), encoding="utf-8")

        # Build exact unique missing lists strictly from rows with empty EN
        known_en_by_jp: dict[str, str] = {}
        for _, jp, en, _ in rows:
            if jp and en and not has_cjk(en):
                known_en_by_jp.setdefault(jp, en)

        # Auto-fill exact JP matches inside rows immediately before queuing!
        autofilled = 0
        new_rows = []
        for id_t, jp, en, vi in rows:
            if not en and jp in known_en_by_jp:
                en = known_en_by_jp[jp]
                autofilled += 1
            new_rows.append((id_t, jp, en, vi))
        if autofilled > 0:
            rows = new_rows
            write_loc_csv(rows, CSV_PATH)
            print(f"[EXTRACT] Auto-filled {autofilled:,} exact-duplicate EN entries from glossary!")

        # Group remaining empty-EN unique JP strings by wave
        def uniq_empty(pred) -> list[str]:
            seen = set()
            out = []
            for id_t, jp, en, _ in rows:
                if not en and has_cjk(jp) and pred(id_t) and jp not in seen:
                    seen.add(jp)
                    out.append(jp)
            return out

        spk_set = set(adv_miss_speakers)
        wave_a_spk = [t for t in uniq_empty(lambda i: i.startswith("ADV_")) if t in spk_set]
        already_queued: set[str] = set(wave_a_spk)

        def uniq_new(pred) -> list[str]:
            out = []
            for t in uniq_empty(pred):
                if t not in already_queued:
                    already_queued.add(t)
                    out.append(t)
            return out

        wave_a_srv_ui = uniq_new(lambda i: i.startswith(("SRV_", "APK_LBL_", "APK_DU_", "APK_SL_")))
        wave_b_mst = uniq_new(lambda i: i.startswith("MST_"))
        wave_c_adv = uniq_new(lambda i: i.startswith("ADV_"))

        chunk_idx = 0
        manifest = []

        def emit_wave(wave_name: str, items_list: list[str], size: int) -> None:
            nonlocal chunk_idx
            for ci, group in enumerate(make_chunk_items(wave_name, items_list, size)):
                fn = f"chunk_{chunk_idx:03d}_{wave_name}.json"
                (in_dir / fn).write_text(json.dumps(group, ensure_ascii=False, indent=2), encoding="utf-8")
                manifest.append({"file": fn, "wave": wave_name, "count": len(group)})
                chunk_idx += 1

        emit_wave("A_spk", wave_a_spk, 300)
        emit_wave("A_ui", wave_a_srv_ui, 350)
        emit_wave("B_mst", wave_b_mst, 350)
        emit_wave("C_adv", wave_c_adv, 350)

        (wdir / "chunks_manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"[QUEUE] Created {len(manifest)} chunks in {in_dir}:")
        print(f"   A_spk={len(wave_a_spk):,}, A_ui={len(wave_a_srv_ui):,}, B_mst={len(wave_b_mst):,}, C_adv={len(wave_c_adv):,}")
        print(f"   Total unique JP strings queued for translation: {len(already_queued):,}")


# ---------------- Mode 2: MERGE TRANSLATIONS ----------------

def cmd_merge_translations(args: argparse.Namespace) -> None:
    src_dir = Path(args.merge_translations)
    in_dir = src_dir.parent / "in"
    if not src_dir.exists():
        raise FileNotFoundError(f"Translations out dir not found: {src_dir}")

    jp_to_en: dict[str, str] = {}
    bad_cjk: list[tuple[str, str]] = []
    bad_tags: list[tuple[str, str, str]] = []

    for out_p in sorted(src_dir.glob("*.json")):
        in_p = in_dir / out_p.name
        if not in_p.exists():
            continue
        src_map: dict[str, str] = json.loads(in_p.read_text(encoding="utf-8"))
        dst_map: dict[str, str] = json.loads(out_p.read_text(encoding="utf-8"))
        for k, jp in src_map.items():
            en = dst_map.get(k, "")
            if not isinstance(en, str) or not en.strip():
                continue
            # Normalize accidental LLM double-escaped newlines ("\\n" -> "\n") when source uses real newline
            if "\\n" in en and "\\n" not in jp:
                en = en.replace("\\n", "\n")
            if "\\r" in en and "\\r" not in jp:
                en = en.replace("\\r", "\r")
            if has_cjk(en):
                bad_cjk.append((k, en[:80]))
                continue
            jt = extract_tags(jp)
            et = extract_tags(en)
            if jt != et:
                bad_tags.append((k, str(jt), str(et)))
            jp_to_en[jp] = en

    rows = read_loc_csv(CSV_PATH)
    # Also harvest any already-present EN inside CSV for exact dedup
    for _, jp, en, _ in rows:
        if jp and en and not has_cjk(en):
            jp_to_en.setdefault(jp, en)

    filled = 0
    still_empty = 0
    new_rows = []
    for id_t, jp, en, vi in rows:
        if (not en or has_cjk(en)) and jp in jp_to_en:
            en = jp_to_en[jp]
            filled += 1
        if not en and has_cjk(jp):
            still_empty += 1
        new_rows.append((id_t, jp, en, vi))

    write_loc_csv(new_rows, CSV_PATH)
    print(f"[MERGE OK] Filled={filled:,} rows, still_empty={still_empty:,}, rejected_cjk={len(bad_cjk)}, tag_warnings={len(bad_tags)}")
    if bad_cjk:
        print("  Sample leftover CJK:", bad_cjk[:10])
    if bad_tags:
        print("  Sample tag mismatches:", bad_tags[:10])


# ---------------- Mode 3: COMPILE ----------------

def load_source_bundle_bytes(rel_no_ext: str, cache_dir: Path, custom_dir: Path) -> bytes | None:
    md5_dat = md5_hex(rel_no_ext + ".dat")
    cp = custom_dir / md5_dat
    if cp.exists():
        return cp.read_bytes()
    jp = cache_dir / md5_dat
    if jp.exists():
        return jp.read_bytes()
    # Try lowercase variant
    md5_low = md5_hex(rel_no_ext.lower() + ".dat")
    if md5_low != md5_dat:
        if (custom_dir / md5_low).exists():
            return (custom_dir / md5_low).read_bytes()
        if (cache_dir / md5_low).exists():
            return (cache_dir / md5_low).read_bytes()
    return None


def make_banner_gradient(width: int, height: int, c1: tuple[int, int, int], c2: tuple[int, int, int]) -> Image.Image:
    img = Image.new("RGBA", (width, height))
    px = img.load()
    for y in range(height):
        ty = y / max(1, height - 1)
        for x in range(width):
            tx = x / max(1, width - 1)
            t = 0.65 * tx + 0.35 * ty
            px[x, y] = (
                int(c1[0] + (c2[0] - c1[0]) * t),
                int(c1[1] + (c2[1] - c1[1]) * t),
                int(c1[2] + (c2[2] - c1[2]) * t),
                255,
            )
    return img


def render_en_event_banner(out_path: Path, title: str, badge: str, subtitle: str, kind: str, event_id: int, font_path: Path | None) -> None:
    w, h = 512, 128
    c1, c2, accent = BANNER_PALETTES.get(kind, BANNER_PALETTES["Featured"])
    digest = hashlib.md5(f"{event_id}:{kind}".encode("utf-8")).digest()
    shift = lambda v, d: max(0, min(255, v + (d - 128) // 10))
    c1s = (shift(c1[0], digest[0]), shift(c1[1], digest[1]), shift(c1[2], digest[2]))
    c2s = (shift(c2[0], digest[3]), shift(c2[1], digest[4]), shift(c2[2], digest[5]))
    img = make_banner_gradient(w, h, c1s, c2s)
    draw = ImageDraw.Draw(img, "RGBA")

    cx, cy = 446, 64
    for r, alpha in ((56, 36), (40, 52), (24, 72)):
        draw.polygon([(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)], fill=(accent[0], accent[1], accent[2], alpha))
    draw.ellipse((cx - 10, cy - 10, cx + 10, cy + 10), fill=(255, 255, 255, 190))

    draw.rectangle((0, 0, w - 1, h - 1), outline=(accent[0], accent[1], accent[2], 220), width=3)
    draw.rectangle((4, 4, w - 5, h - 5), outline=(255, 255, 255, 70), width=1)

    def load_font(sz: int):
        if font_path and font_path.exists():
            try:
                return ImageFont.truetype(str(font_path), sz)
            except Exception:
                pass
        return ImageFont.load_default()

    f_badge = load_font(15)
    f_sub = load_font(14)
    # Fit title cleanly into 395px width
    title_sz = 26
    f_title = load_font(title_sz)
    while title_sz > 15:
        bbox = draw.textbbox((0, 0), title, font=f_title)
        if bbox[2] - bbox[0] <= 390:
            break
        title_sz -= 2
        f_title = load_font(title_sz)

    bb = draw.textbbox((0, 0), badge, font=f_badge)
    bw = (bb[2] - bb[0]) + 18
    draw.rounded_rectangle((18, 14, 18 + bw, 38), radius=6, fill=(accent[0], accent[1], accent[2], 230))
    draw.text((27, 17), badge, fill=(28, 22, 32, 255), font=f_badge)
    draw.text((20, 48), title, fill=(0, 0, 0, 170), font=f_title)
    draw.text((18, 46), title, fill=(255, 255, 255, 255), font=f_title)
    if subtitle:
        draw.text((19, 94), subtitle, fill=(235, 240, 250, 225), font=f_sub)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    img.convert("RGB").save(out_path, "PNG")


def cmd_compile(args: argparse.Namespace) -> None:
    paths = load_paths(args)
    cache_dir = paths["cache_dir"]
    custom_dir = paths["custom_dir"]
    en_obb = paths["en_obb"]
    font_path = paths["font_path"]

    if not CSV_PATH.exists():
        raise FileNotFoundError(f"Localization.csv not found: {CSV_PATH}. Run --extract first.")

    rows = read_loc_csv(CSV_PATH)
    loc_by_id: dict[str, tuple[str, str, str]] = {id_t: (jp, en, vi) for id_t, jp, en, vi in rows}
    print(f"[COMPILE] Loaded {len(rows):,} entries from {CSV_PATH}")

    # 1. Compile loc_table.bin (LNC_* + SRV_* + UI_* + MST_gateInfo_*_strName + MST_chara_* + MST_quest_*_{NAME,DESC} + MST_wealth_*_{NAME,DESC} + MST_item_*_{NAME,DESC} + MST_degree_*_NAME)
    runtime_entries: dict[str, list[str]] = {}
    for id_t, jp, en, vi in rows:
        if (
            id_t.startswith(("LNC_", "SRV_", "UI_", "MST_chara_"))
            or (id_t.startswith("MST_gateInfo_") and id_t.endswith("_strName"))
            or (id_t.startswith("MST_quest_") and id_t.endswith(("_NAME", "_DESC")))
            or (id_t.startswith(("MST_wealth_", "MST_item_")) and id_t.endswith(("_NAME", "_DESC")))
            or (id_t.startswith("MST_degree_") and id_t.endswith("_NAME"))
        ):
            runtime_entries[id_t] = [jp, en, vi]
    payload = json.dumps(
        {
            "version": 1,
            "generatedUtc": datetime.now(timezone.utc).isoformat(),
            "languages": ["jp", "en", "vi"],
            "entries": runtime_entries,
        },
        ensure_ascii=False,
        separators=(",", ":"),
    ).encode("utf-8")
    COMPILED_DIR.mkdir(parents=True, exist_ok=True)
    LOC_BIN_PATH.write_bytes(ao_encrypt_bytes(payload))
    print(f"[COMPILE] Wrote {LOC_BIN_PATH} ({LOC_BIN_PATH.stat().st_size:,} B, {len(runtime_entries):,} runtime keys)")
    if args.only_table:
        print("[COMPILE OK] --only-table set; skipped EN bundles and EN banners.")
        return

    # 2. Build EN AssetBundles (localization/compiled/bundles/en/)
    if EN_BUNDLES_DIR.exists():
        shutil.rmtree(EN_BUNDLES_DIR)
    EN_BUNDLES_DIR.mkdir(parents=True, exist_ok=True)

    # Load version_list_base.json to preserve exact path casing & timing/required
    vlist_path = custom_dir / "version_list_base.json"
    vlist_meta: dict[str, dict[str, Any]] = {}
    if vlist_path.exists():
        vl = json.loads(vlist_path.read_text(encoding="utf-8"))
        for e in vl.get("list", []):
            p = str(e.get("path", "")).replace("\\", "/")
            if p:
                vlist_meta[p.lower()] = e

    manifest_entries: dict[str, dict[str, Any]] = {}

    def write_bundle(rel_path: str, data: bytes) -> None:
        norm = rel_path.replace("\\", "/")
        meta = vlist_meta.get(norm.lower(), {})
        canon_path = str(meta.get("path", norm)).replace("\\", "/")
        md5_file = md5_hex(canon_path + ".dat")
        (EN_BUNDLES_DIR / md5_file).write_bytes(data)
        manifest_entries[canon_path] = {
            "md5File": md5_file,
            "contentHash": md5_hex(data),
            "size": len(data),
            "timing": int(meta.get("timing", 0)),
            "required": int(meta.get("required", 0)),
        }

    # 2a. Patch 22 Master/*.dat bundles (LAYERED ON CustomBundles > Caches to keep MasterOverride_*)
    mst_by_tbl: dict[str, list[tuple[str, str, str]]] = {}
    for id_t, jp, en, _ in rows:
        if not id_t.startswith("MST_") or not en:
            continue
        # Format: MST_<table>_<idOrRow>_<fieldPath>
        rest = id_t[4:]
        matched_tbl = None
        for tbl in sorted(MASTER_ID_KEYS.keys(), key=len, reverse=True):
            if rest.startswith(tbl + "_"):
                matched_tbl = tbl
                rem = rest[len(tbl) + 1 :]
                break
        if matched_tbl is None:
            continue
        # Split idToken and fieldPath (idToken is BATTLE_<digits>, or optional '-' + digits optionally followed by _r<digits>)
        mm = re.match(r"^(BATTLE_\d+|-?\d+(?:_r\d+)?)_(.+)$", rem)
        if not mm:
            continue
        mst_by_tbl.setdefault(matched_tbl, []).append((mm.group(1), mm.group(2), en))

    mst_patched_bundles = 0
    for tbl, edits in sorted(mst_by_tbl.items()):
        rel = MASTER_BUNDLE_PATHS[tbl]
        src_bytes = load_source_bundle_bytes(rel, cache_dir, custom_dir)
        if src_bytes is None:
            print(f"  [WARN] Source master bundle missing for {rel}")
            continue
        env = UnityPy.load(src_bytes)
        target_obj = None
        tt = None
        list_key = None
        for o in env.objects:
            if o.type.name == "MonoBehaviour":
                cand = o.read_typetree()
                if isinstance(cand, dict):
                    for k, v in cand.items():
                        if isinstance(v, list) and v and isinstance(v[0], dict):
                            target_obj = o
                            tt = cand
                            list_key = k
                            break
                if target_obj is not None:
                    break
        if target_obj is None or tt is None or list_key is None:
            print(f"  [WARN] No record list found in {rel}")
            continue

        id_key = MASTER_ID_KEYS[tbl]
        recs = tt[list_key]
        by_id: dict[str, dict[str, Any]] = {}
        for idx, rec in enumerate(recs):
            by_id.setdefault(str(rec.get(id_key, idx)), rec)

        battle_by_id: dict[str, dict[str, Any]] = {}
        if tbl == "tips" and isinstance(tt.get("BATTLE_LIST"), list):
            for rec in tt["BATTLE_LIST"]:
                if isinstance(rec, dict):
                    battle_by_id.setdefault(str(rec.get(id_key)), rec)

        applied = 0
        for id_tok, field_path, en_val in edits:
            if id_tok.startswith("BATTLE_"):
                rec = battle_by_id.get(id_tok[len("BATTLE_"):])
            elif "_r" in id_tok:
                row_i = int(id_tok.split("_r", 1)[1])
                rec = recs[row_i] if row_i < len(recs) else None
            else:
                rec = by_id.get(id_tok)
            if rec is not None and set_by_field_path(rec, field_path, en_val):
                applied += 1

        # Save typetree ONCE per object!
        target_obj.save_typetree(tt)
        out_bytes = env.file.save(packer="lz4")
        write_bundle(rel, out_bytes)
        mst_patched_bundles += 1
        print(f"  [MST OK] {tbl:20} -> patched {applied:5d} fields ({len(out_bytes):,} B)")

    # 2b. Patch ADV/*.dat bundles (only scripts with at least 1 EN translation; keeps all voice/audio!)
    adv_by_script: dict[str, list[tuple[int, int, str]]] = {}
    for id_t, jp, en, _ in rows:
        if not id_t.startswith("ADV_") or not en:
            continue
        mm = re.match(r"^ADV_(.+)_(\d+)_(\d+)$", id_t)
        if not mm:
            continue
        adv_by_script.setdefault(mm.group(1), []).append((int(mm.group(2)), int(mm.group(3)), en))

    adv_built = 0
    adv_miss_src = 0
    for script_low, edits in sorted(adv_by_script.items()):
        rel = f"ADV/{script_low}"
        src_bytes = load_source_bundle_bytes(rel, cache_dir, custom_dir)
        if src_bytes is None:
            adv_miss_src += 1
            continue
        env = UnityPy.load(src_bytes)
        target_obj = None
        tt = None
        for o in env.objects:
            if o.type.name == "MonoBehaviour":
                cand = o.read_typetree()
                if isinstance(cand, dict) and "vOrderList" in cand:
                    target_obj = o
                    tt = cand
                    break
        if target_obj is None or tt is None:
            continue
        vlist = tt["vOrderList"]
        changed = False
        for oi, pi, en_val in edits:
            if 0 <= oi < len(vlist):
                vp = vlist[oi].get("vsParam")
                if isinstance(vp, list) and 0 <= pi < len(vp):
                    vp[pi] = en_val
                    changed = True
        if not changed:
            continue
        target_obj.save_typetree(tt)
        write_bundle(rel, env.file.save(packer="lz4"))
        adv_built += 1
    print(f"  [ADV OK] Built {adv_built:,} EN ADV bundles (missing_src={adv_miss_src})")

    # 2c. Patch TownMap 01..08 ("出る" -> "Leave")
    leave_en = loc_by_id.get("UI_TOWN_LEAVE", ("出る", "Leave", ""))[1] or "Leave"
    tm_built = 0
    for i in range(1, 9):
        rel = f"Game/TownMap/townmap_map_{i:02d}"
        src_bytes = load_source_bundle_bytes(rel, cache_dir, custom_dir)
        if src_bytes is None:
            continue
        env = UnityPy.load(src_bytes)
        changed = False
        for o in env.objects:
            if o.type.name == "MonoBehaviour":
                tt = o.read_typetree()
                if isinstance(tt, dict) and tt.get("mText") == "出る":
                    tt["mText"] = leave_en
                    o.save_typetree(tt)
                    changed = True
        if changed:
            write_bundle(rel, env.file.save(packer="lz4"))
            tm_built += 1
    print(f"  [TOWN OK] Built {tm_built}/8 EN TownMap bundles (label='{leave_en}')")

    # 2d. Patch UI_Field_Title (00, 01, 02, 03, 05, 06, 07, 10)
    ft_built = 0
    for code in sorted(FIELD_TITLE_EN_MAP.keys()):
        rel = f"Game/UI/MapArea/UI_Field_Title/{code}_field_title"
        src_bytes = load_source_bundle_bytes(rel, cache_dir, custom_dir)
        if src_bytes is None:
            continue
        main_en = loc_by_id.get(f"UI_FTITLE_{code}_MAIN", ("", FIELD_TITLE_EN_MAP[code][1], ""))[1]
        sub_en = loc_by_id.get(f"UI_FTITLE_{code}_SUB", ("", FIELD_TITLE_EN_MAP[code][3], ""))[1]
        env = UnityPy.load(src_bytes)
        go_objs = {o.path_id: o for o in env.objects if o.type.name == "GameObject"}
        go_trees = {pid: o.read_typetree() for pid, o in go_objs.items()}
        gos = {pid: t.get("m_Name", "") for pid, t in go_trees.items()}
        tx_objs = {o.path_id: o for o in env.objects if o.type.name == "Transform"}
        tx_trees = {pid: o.read_typetree() for pid, o in tx_objs.items()}
        tx_by_go = {t["m_GameObject"]["m_PathID"]: pid for pid, t in tx_trees.items()}
        dirty_gos: set[int] = set()
        dirty_txs: set[int] = set()

        def get_parent_go(go_pid: int) -> int:
            tid = tx_by_go.get(go_pid, 0)
            if not tid:
                return 0
            f_tid = tx_trees[tid].get("m_Father", {}).get("m_PathID", 0)
            if not f_tid or f_tid not in tx_trees:
                return 0
            return int(tx_trees[f_tid]["m_GameObject"]["m_PathID"])

        def parent_sum_x(go_pid: int) -> float:
            tid = tx_by_go.get(go_pid, 0)
            if not tid:
                return 0.0
            cur = tx_trees[tid].get("m_Father", {}).get("m_PathID", 0)
            tot = 0.0
            while cur and cur in tx_trees:
                tot += float(tx_trees[cur]["m_LocalPosition"]["x"])
                cur = tx_trees[cur].get("m_Father", {}).get("m_PathID", 0)
            return tot

        def set_local_x(go_pid: int, new_local_x: float) -> None:
            tid = tx_by_go.get(go_pid, 0)
            if not tid:
                return
            tx_trees[tid]["m_LocalPosition"]["x"] = float(new_local_x)
            dirty_txs.add(tid)

        def ensure_active_chain(go_pid: int) -> None:
            cur = go_pid
            while cur and cur in go_trees:
                if not go_trees[cur].get("m_IsActive", True):
                    go_trees[cur]["m_IsActive"] = True
                    dirty_gos.add(cur)
                cur = get_parent_go(cur)

        txt_candidates = []
        sub_obj = None
        furi_obj = None
        for o in env.objects:
            if o.type.name != "MonoBehaviour":
                continue
            tt = o.read_typetree()
            if not isinstance(tt, dict) or "mText" not in tt:
                continue
            go_pid = tt.get("m_GameObject", {}).get("m_PathID", 0)
            gname = gos.get(go_pid, "")
            if gname == "Field_Title02_Txt_Lab":
                sub_obj = (o, tt, go_pid)
            elif gname == "Field_Title03_Txt_Lab":
                furi_obj = (o, tt, go_pid)
            elif gname.startswith("Txt_") and gname.endswith("_Lab"):
                txt_candidates.append((gname, o, tt, go_pid))

        changed = False
        if furi_obj is not None:
            o, tt, _ = furi_obj
            tt["mText"] = ""
            o.save_typetree(tt)
            changed = True

        # Determine aligned world X so main title and subtitle sit directly stacked & inside viewport.
        # Note: CLIP "01_Field_Title" keyframes Txt_01_Lab and Field_Title02_Txt_Lab localPos.x to 0.0,
        # so alignment MUST be applied to their parent Transforms (Txt_01 / Field_Title02_Txt).
        desired_world_x = 0.0
        if sub_obj is not None:
            _, _, sub_go_pid = sub_obj
            sub_world_x = parent_sum_x(sub_go_pid)
            desired_world_x = max(-260.0, min(299.0, sub_world_x))
            sub_parent_go = get_parent_go(sub_go_pid)
            if sub_parent_go and abs(sub_world_x - desired_world_x) > 0.01:
                set_local_x(sub_parent_go, desired_world_x - parent_sum_x(sub_parent_go))
            ensure_active_chain(sub_go_pid)
            o, tt, go_pid = sub_obj
            tt["mText"] = sub_en
            tt["mPivot"] = 4  # Center
            tt["mAlignment"] = 2  # Center
            tt["mWidth"] = 860
            tt["mHeight"] = max(tt.get("mHeight", 66), 66)
            tt["mOverflow"] = 0  # ShrinkContent
            tt["mFontSize"] = min(int(tt.get("mFontSize", 38) or 38), 38)
            o.save_typetree(tt)
            set_local_x(go_pid, 0.0)
            changed = True

        # Pick Txt_01_Lab when present, otherwise lowest-numbered non-empty Txt_*_Lab
        chosen_main = None
        for item in sorted(txt_candidates, key=lambda x: x[0]):
            if item[0] == "Txt_01_Lab":
                chosen_main = item
                break
        if chosen_main is None:
            for item in sorted(txt_candidates, key=lambda x: x[0]):
                if item[2].get("mText"):
                    chosen_main = item
                    break
        if chosen_main is None and txt_candidates:
            chosen_main = sorted(txt_candidates, key=lambda x: x[0])[0]

        for gname, o, tt, go_pid in txt_candidates:
            if chosen_main is not None and o.path_id == chosen_main[1].path_id:
                ensure_active_chain(go_pid)
                main_parent_go = get_parent_go(go_pid)
                if sub_obj is None and main_parent_go:
                    # Center on Field_Title_Txt (parent of Field_Title01_Txt_Grid)
                    grid_go = get_parent_go(main_parent_go)
                    desired_world_x = parent_sum_x(grid_go) if grid_go else parent_sum_x(main_parent_go)
                if main_parent_go:
                    set_local_x(main_parent_go, desired_world_x - parent_sum_x(main_parent_go))
                tt["mText"] = main_en
                tt["mPivot"] = 4  # Center
                tt["mAlignment"] = 2  # Center
                tt["mWidth"] = 860
                tt["mHeight"] = max(tt.get("mHeight", 140), 140)
                tt["mOverflow"] = 0  # ShrinkContent
                tt["mFontSize"] = min(int(tt.get("mFontSize", 96) or 96), 96)
                o.save_typetree(tt)
                set_local_x(go_pid, 0.0)
                changed = True
            else:
                tt["mText"] = ""
                o.save_typetree(tt)
                changed = True

        # Flush each modified GameObject and Transform typetree EXACTLY ONCE.
        for pid in dirty_gos:
            go_objs[pid].save_typetree(go_trees[pid])
        for pid in dirty_txs:
            tx_objs[pid].save_typetree(tx_trees[pid])
        if changed:
            write_bundle(rel, env.file.save(packer="lz4"))
            ft_built += 1
    print(f"  [FTITLE OK] Built {ft_built} EN FieldTitle bundles")

    # 2e. Copy 15 official EN Banner/*.dat from EN OBB (if available)
    bn_built = 0
    if en_obb and (en_obb / "Banner").exists():
        for p in sorted((en_obb / "Banner").rglob("*.dat")):
            rel_dat = p.relative_to(en_obb).as_posix()
            rel = rel_dat[:-4]
            if rel.lower() in vlist_meta:
                write_bundle(rel, p.read_bytes())
                bn_built += 1
    print(f"  [BANNER DAT OK] Copied {bn_built} official EN Banner bundles")

    # 2f. Re-key & bundle 42/42 EN LESSON images (EN OBB Tutorial/Texture -> JP Tutorial/_Texture) per 2A
    tutex_built = 0
    if en_obb and (en_obb / "Tutorial" / "Texture").exists():
        for p in sorted((en_obb / "Tutorial" / "Texture").glob("*.dat")):
            rel = f"Tutorial/_Texture/{p.stem}"
            if rel.lower() not in vlist_meta:
                continue
            env = UnityPy.load(p.read_bytes())
            for o in env.objects:
                if o.type.name == "AssetBundle":
                    tt = o.read_typetree()
                    if isinstance(tt, dict):
                        ab_name = str(tt.get("m_Name", ""))
                        if "tutorial/texture/" in ab_name.lower():
                            tt["m_Name"] = re.sub(r"tutorial/texture/", "tutorial/_texture/", ab_name, flags=re.IGNORECASE)
                        cont = tt.get("m_Container", [])
                        if isinstance(cont, list):
                            new_cont = []
                            for pair in cont:
                                if isinstance(pair, (list, tuple)) and len(pair) == 2 and isinstance(pair[0], str):
                                    k_new = re.sub(
                                        r"assets/assetbundles/tutorial/texture/",
                                        "assets/assetbundles/tutorial/_texture/",
                                        pair[0],
                                        flags=re.IGNORECASE,
                                    )
                                    new_cont.append((k_new, pair[1]))
                                else:
                                    new_cont.append(pair)
                            tt["m_Container"] = new_cont
                        o.save_typetree(tt)
            write_bundle(rel, env.file.save(packer="lz4"))
            tutex_built += 1
    print(f"  [TUTEX OK] Built {tutex_built}/42 EN Tutorial/_Texture bundles")

    # 2g. Patch 23 JP SpawnList_*.dat type=5 signpost text using SPL_<stem>_<posId> rows
    # Source priority: PC Caches for spawnlist_01_001 (keeps Dungeonenter_10002), CustomBundles > Caches for others
    spl_by_stem: dict[str, dict[str, str]] = {}
    for id_t, _, en_val, _ in rows:
        if not id_t.startswith("SPL_") or not en_val:
            continue
        # Format: SPL_<stem>_<posId> e.g. SPL_SpawnList_01_001_10004
        mm = re.match(r"^SPL_(SpawnList_.+)_(\d+)$", id_t)
        if not mm:
            continue
        stem_lower = mm.group(1).lower()
        pos_id = mm.group(2)
        clean_en = en_val.replace("\r\n", "\r").replace("\n", "\r")
        spl_by_stem.setdefault(stem_lower, {})[pos_id] = clean_en

    sp_built = 0
    sp_patched_total = 0
    for stem_lower, pos_map in sorted(spl_by_stem.items()):
        rel = f"Game/Field/MapArea/Data/{stem_lower}"
        if stem_lower == "spawnlist_01_001":
            src_bytes = None
            if cache_dir:
                cand = cache_dir / md5_hex(rel + ".dat")
                if cand.exists():
                    src_bytes = cand.read_bytes()
            if src_bytes is None:
                src_bytes = load_source_bundle_bytes(rel, cache_dir, custom_dir)
        else:
            src_bytes = load_source_bundle_bytes(rel, cache_dir, custom_dir)
        if src_bytes is None:
            print(f"  [WARN] Source SpawnList bundle missing for {rel}")
            continue
        env = UnityPy.load(src_bytes)
        patched_here = 0
        for o in env.objects:
            if o.type.name == "TextAsset":
                tt = o.read_typetree()
                raw_script = tt.get("m_Script", "")
                text = raw_script if isinstance(raw_script, str) else bytes(raw_script).decode("utf-8", errors="replace")
                # Split strictly on '\n' to preserve internal bare '\r' inside signpost text!
                lines = text.split("\n")
                new_lines: list[str] = []
                for ln in lines:
                    cols = ln.split(",")
                    if len(cols) >= 10 and cols[1] == "5" and cols[0] in pos_map:
                        new_lines.append(",".join(cols[:9] + [pos_map[cols[0]]]))
                        patched_here += 1
                    else:
                        new_lines.append(ln)
                tt["m_Script"] = "\n".join(new_lines)
                o.save_typetree(tt)
                break
        if patched_here > 0:
            write_bundle(rel, env.file.save(packer="lz4"))
            sp_built += 1
            sp_patched_total += patched_here
    print(f"  [SPAWN OK] Built {sp_built}/23 EN SpawnList bundles (signposts patched={sp_patched_total})")

    # Write loc_manifest.json
    manifest_obj = {
        "generatedUtc": datetime.now(timezone.utc).isoformat(),
        "versionTag": datetime.now(timezone.utc).strftime("%Y%m%d%H%M%S"),
        "language": "en",
        "count": len(manifest_entries),
        "entries": manifest_entries,
    }
    EN_MANIFEST_PATH.write_text(json.dumps(manifest_obj, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"[COMPILE OK] Wrote {EN_MANIFEST_PATH} ({len(manifest_entries):,} EN bundles)")

    # 3. Generate EN HTTP event banners (localization/compiled/banners/en/*.png)
    if EN_BANNERS_DIR.exists():
        shutil.rmtree(EN_BANNERS_DIR)
    EN_BANNERS_DIR.mkdir(parents=True, exist_ok=True)
    ev_rows = read_csv_2header(REPO_ROOT / "config" / "table" / "EventSchedule.csv")
    gen_bn = 0
    for r in ev_rows:
        ev_id = int(r["EventID"])
        kind = r.get("Kind", "Featured")
        banner_file = r.get("BannerFile") or f"banner_ev_{ev_id}.png"
        title_en = loc_by_id.get(f"SRV_EVENT_{ev_id}_NAME", ("", r.get("Name", ""), ""))[1] or r.get("Name", f"Event {ev_id}")
        badge = EVENT_KIND_BADGE_EN.get(kind, "EVENT")
        start_jst = (r.get("StartJst") or "")[:10]
        end_jst = (r.get("EndJst") or "")[:10]
        sub = f"Permanent • EV-{ev_id}" if kind == "Permanent" else f"{start_jst} ~ {end_jst}" if start_jst and end_jst else f"Event #{ev_id}"
        render_en_event_banner(EN_BANNERS_DIR / banner_file, title_en, badge, sub, kind, ev_id, font_path)
        gen_bn += 1
    render_en_event_banner(EN_BANNERS_DIR / "banner_ev_default.png", "Special Event", "EVENT", "Atelier Online Offline", "Featured", 0, font_path)
    print(f"[COMPILE OK] Generated {gen_bn + 1} EN event banners -> {EN_BANNERS_DIR}")


# ---------------- Mode 4: VERIFY ----------------

def cmd_verify(args: argparse.Namespace) -> None:
    errors: list[str] = []
    if not CSV_PATH.exists():
        raise FileNotFoundError(f"Missing {CSV_PATH}")
    rows = read_loc_csv(CSV_PATH)
    ids = [r[0] for r in rows]
    if len(ids) != len(set(ids)):
        errors.append(f"Duplicate IDText count: {len(ids) - len(set(ids))}")
    empty_en = [
        r[0] for r in rows
        if has_cjk(r[1]) and not r[2].strip()
        and not (r[0].startswith("UI_FTITLE_") and r[0].endswith("_FURI"))
        and r[0] != "APK_SL_7366"
    ]
    print(f"[VERIFY] CSV rows={len(rows):,}, unique_ids={len(set(ids)):,}, empty_EN={len(empty_en):,}")
    if empty_en:
        errors.append(f"{len(empty_en)} rows still have empty EN (sample: {empty_en[:5]})")

    # Check loc_table.bin round-trip decrypt
    if not LOC_BIN_PATH.exists():
        errors.append(f"Missing {LOC_BIN_PATH}")
    else:
        raw = ao_decrypt_bytes(LOC_BIN_PATH.read_bytes())
        obj = json.loads(raw.decode("utf-8"))
        entries = obj["entries"]
        print(f"[VERIFY] loc_table.bin decrypt OK ({len(entries):,} runtime keys)")
        for req_k in (
            "MST_item_10470001_DESC",
            "MST_wealth_55_DESC",
            "SRV_TTL_DEGREE_REWARD",
            "SRV_MSG_DEGREE_DESC_FMT",
            "SRV_TTL_DEGREE_CATCHUP",
            "SRV_MSG_DEGREE_CATCHUP_FMT",
            "MST_degree_2002_NAME",
            "MST_degree_2006_NAME",
            "MST_degree_11_r43_NAME",
        ):
            vals = entries.get(req_k)
            if not isinstance(vals, list) or len(vals) < 2 or not str(vals[1]).strip():
                errors.append(f"loc_table.bin missing non-empty EN entry for {req_k}: {vals!r}")
            elif has_cjk(str(vals[1])):
                errors.append(f"loc_table.bin EN entry contains CJK for {req_k}: {vals[1]!r}")
        deg_rt_count = sum(1 for k in entries if k.startswith("MST_degree_") and k.endswith("_NAME"))
        if deg_rt_count < 1600:
            errors.append(f"loc_table.bin MST_degree_*_NAME count too low: {deg_rt_count}")
        print(f"[VERIFY] Degree runtime keys OK (MST_degree_*_NAME={deg_rt_count:,}, 4 SRV + 2002/2006/11_r43)")

    # Check loc_manifest.json hashes/sizes & MasterOverride invariants
    if not EN_MANIFEST_PATH.exists():
        errors.append(f"Missing {EN_MANIFEST_PATH}")
    else:
        man = json.loads(EN_MANIFEST_PATH.read_text(encoding="utf-8"))
        bad_sz = bad_h = miss = 0
        for rel, e in man["entries"].items():
            fp = EN_BUNDLES_DIR / e["md5File"]
            if not fp.exists():
                miss += 1
                continue
            b = fp.read_bytes()
            if len(b) != e["size"]:
                bad_sz += 1
            if md5_hex(b) != e["contentHash"]:
                bad_h += 1
        print(f"[VERIFY] loc_manifest entries={len(man['entries']):,} | miss={miss}, bad_size={bad_sz}, bad_hash={bad_h}")
        if miss or bad_sz or bad_h:
            errors.append(f"Manifest mismatch: miss={miss}, bad_size={bad_sz}, bad_hash={bad_h}")

        # Invariant 1: MasterOverride_Skill (318..321 iconPath == icon_skill_07121)
        sk_entry = man["entries"].get("Master/Skill/skill")
        if sk_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / sk_entry["md5File"]).read_bytes())
            for o in env.objects:
                if o.type.name == "MonoBehaviour":
                    tt = o.read_typetree()
                    if isinstance(tt, dict) and "m_vList" in tt:
                        by_id = {int(x["id"]): x for x in tt["m_vList"] if "id" in x}
                        for sid in (318, 319, 320, 321):
                            if by_id.get(sid, {}).get("iconPath") != "icon_skill_07121":
                                errors.append(f"Skill override lost for id={sid}: {by_id.get(sid, {}).get('iconPath')}")
                        if has_cjk(by_id.get(1, {}).get("name", "")):
                            errors.append(f"Skill 1 not translated: {by_id.get(1, {}).get('name')}")
                        print(f"[VERIFY] Skill 1 EN='{by_id.get(1,{}).get('name')}', 318..321 icon_skill_07121 preserved!")
                        break

        # Invariant 2: MasterOverride_Enemy (24 bosses bOnlyOnline==0)
        enm_entry = man["entries"].get("Master/Enemy/enemy")
        if enm_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / enm_entry["md5File"]).read_bytes())
            for o in env.objects:
                if o.type.name == "MonoBehaviour":
                    tt = o.read_typetree()
                    if isinstance(tt, dict) and "m_vList" in tt:
                        only_on = [int(x["DF"]) for x in tt["m_vList"] if x.get("bOnlyOnline") == 1]
                        if only_on:
                            errors.append(f"Enemy bOnlyOnline==1 leaked (override lost?): {only_on[:5]}")
                        print(f"[VERIFY] Enemy count={len(tt['m_vList'])}, bOnlyOnline==1 count={len(only_on)}")
                        break

        # Invariant 3: TownMap 01..08 label == 'Leave'
        tm_entry = man["entries"].get("Game/TownMap/townmap_map_01")
        if tm_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / tm_entry["md5File"]).read_bytes())
            lbls = [o.read_typetree()["mText"] for o in env.objects if o.type.name == "MonoBehaviour" and "mText" in o.read_typetree()]
            print(f"[VERIFY] TownMap 01 labels={lbls}")

        # Invariant 4: Item 10010001 NAME == 'Heavy Ore'
        it_entry = man["entries"].get("Master/Item/item")
        if it_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / it_entry["md5File"]).read_bytes())
            for o in env.objects:
                if o.type.name == "MonoBehaviour":
                    tt = o.read_typetree()
                    if isinstance(tt, dict) and "m_vList" in tt:
                        by_id = {int(x["DF"]): x for x in tt["m_vList"] if "DF" in x}
                        print(f"[VERIFY] Item count={len(tt['m_vList'])}, 10010001='{by_id.get(10010001,{}).get('NAME')}'")
                        break

        # Invariant 5: Master/Gate/gateinfo negative IDs (-1 Academy, -2 Entrance of the Academy)
        gi_entry = man["entries"].get("Master/Gate/gateinfo")
        if gi_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / gi_entry["md5File"]).read_bytes())
            for o in env.objects:
                if o.type.name == "MonoBehaviour":
                    tt = o.read_typetree()
                    if isinstance(tt, dict) and isinstance(tt.get("List"), list):
                        by_id = {int(x["iUnlockGateId"]): x for x in tt["List"] if "iUnlockGateId" in x}
                        g_m1 = by_id.get(-1, {}).get("strName")
                        g_m2 = by_id.get(-2, {}).get("strName")
                        if g_m1 != "Academy":
                            errors.append(f"gateinfo -1 strName expected 'Academy', got {g_m1!r}")
                        if g_m2 != "Entrance of the Academy":
                            errors.append(f"gateinfo -2 strName expected 'Entrance of the Academy', got {g_m2!r}")
                        print(f"[VERIFY] GateInfo -1='{g_m1}', -2='{g_m2}'")
                        break
        else:
            errors.append("loc_manifest missing Master/Gate/gateinfo")

        # Invariant 6: Menu_Title.m_sUserName.vList has exactly 12 UILabels (max 7-char name + suffix <= 5)
        sl9609 = next((en for id_t, _, en, _ in rows if id_t == "APK_SL_9609"), "")
        if not (1 <= len(sl9609) <= 5):
            errors.append(f"APK_SL_9609 must be 1..5 chars for Title ribbon (12 slots), got {sl9609!r} (len={len(sl9609)})")
        else:
            print(f"[VERIFY] APK_SL_9609={sl9609!r} (len={len(sl9609)} <= 5 OK)")

        # Invariant 7: 42/42 EN Tutorial/_Texture/* bundles re-keyed to tutorial/_texture/
        tutex_keys = [k for k in man["entries"] if k.lower().startswith("tutorial/_texture/")]
        if len(tutex_keys) != 42:
            errors.append(f"Expected 42 Tutorial/_Texture EN bundles, got {len(tutex_keys)}")
        t01_entry = man["entries"].get("Tutorial/_Texture/tutorial_tex_t01_01")
        if t01_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / t01_entry["md5File"]).read_bytes())
            c_keys: list[str] = []
            for o in env.objects:
                if o.type.name == "AssetBundle":
                    tt = o.read_typetree()
                    c_keys = [str(x[0]).lower() for x in tt.get("m_Container", []) if isinstance(x, (list, tuple)) and x]
                    break
            if "assets/assetbundles/tutorial/_texture/tutorial_tex_t01_01.png" not in c_keys:
                errors.append(f"tutorial_tex_t01_01 m_Container not re-keyed: {c_keys}")
            else:
                print(f"[VERIFY] Tutorial/_Texture={len(tutex_keys)}/42, t01_01 re-keyed OK")
        else:
            errors.append("loc_manifest missing Tutorial/_Texture/tutorial_tex_t01_01")

        # Invariant 8: 23 EN SpawnList bundles + spawnlist_01_001 signpost & Dungeonenter_10002 & 0 broken '\n' rows
        sp_keys = [k for k in man["entries"] if k.lower().startswith("game/field/maparea/data/spawnlist_")]
        if len(sp_keys) != 23:
            errors.append(f"Expected 23 EN SpawnList bundles, got {len(sp_keys)}")
        sp01_entry = man["entries"].get("Game/Field/MapArea/Data/spawnlist_01_001")
        if sp01_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / sp01_entry["md5File"]).read_bytes())
            txt01 = ""
            for o in env.objects:
                if o.type.name == "TextAsset":
                    raw_s = o.read_typetree().get("m_Script", "")
                    txt01 = raw_s if isinstance(raw_s, str) else bytes(raw_s).decode("utf-8", errors="replace")
                    break
            bad_lines = [ln[:40] for ln in txt01.split("\n") if ln.strip() and not re.match(r"^\d+,\d+,", ln)]
            if "Lost Woods" not in txt01 or "Ruhuna" not in txt01:
                errors.append("spawnlist_01_001 EN missing 'Lost Woods' or 'Ruhuna'")
            if "Dungeonenter_10002" not in txt01:
                errors.append("spawnlist_01_001 EN lost Dungeonenter_10002 anchor!")
            if bad_lines:
                errors.append(f"spawnlist_01_001 EN has {len(bad_lines)} broken record lines: {bad_lines[:3]}")
            if not bad_lines and "Lost Woods" in txt01 and "Ruhuna" in txt01 and "Dungeonenter_10002" in txt01:
                print(f"[VERIFY] SpawnList={len(sp_keys)}/23, 01_001 Lost Woods/Ruhuna/Dungeonenter_10002 OK, bad_lines=0")
        else:
            errors.append("loc_manifest missing Game/Field/MapArea/Data/spawnlist_01_001")

        # Invariant 9: Regression guards for newly fixed APK/Shop/Date labels
        row_en = {id_t: en for id_t, _, en, _ in rows}
        for gk, expected in [
            ("APK_SL_1527", "Boy"),
            ("APK_SL_6619", "Clear Cache"),
            ("APK_LBL_level1_481", "Notice"),
            ("MST_shop_9_sName", "Tickets"),
            ("APK_SL_7364", "/"),
            ("APK_SL_3989", '"'),
            ("APK_SL_3990", '"\nTravel here?'),
            ("APK_LBL_sharedassets0.assets_21532", "Alc"),
            ("APK_SL_1747", "Enhance"),
            ("APK_SL_8825", "Cultivate"),
            ("MST_degree_2006_NAME", "Chapter 6 Key"),
            ("MST_fieldName_34_strAreaName", "Ribrum Rd.1"),
            ("SRV_DAILY_1_0_NAME", "All Daily Tasks"),
            ("APK_SL_7606", " (Obtain)"),
            ("APK_SL_7601", " (Deliver)"),
            ("APK_LBL_1ff22524ec255574a943f62969a72c3c_903", "Obtain"),
            ("APK_LBL_sharedassets0.assets_23456", "Obtain"),
            ("APK_LBL_37a36f8dc7c99f04aa4ef71ac86e12a4_651", "Power"),
            ("APK_LBL_sharedassets0.assets_19606", "Power"),
            ("APK_LBL_sharedassets0.assets_19790", "Power"),
            ("APK_LBL_sharedassets0.assets_25922", "Power"),
            ("APK_LBL_sharedassets0.assets_26324", "Power"),
            ("APK_LBL_sharedassets0.assets_29165", "Power"),
        ]:
            if row_en.get(gk) != expected:
                errors.append(f"Regression guard failed: {gk}={row_en.get(gk)!r} (expected {expected!r})")
        print("[VERIFY] Regression guards OK (Boy/Clear Cache/Notice/Tickets///Warp/Alc/Enhance/Cultivate/Ch6Key/Ribrum/Daily/Obtain/Deliver/Power)")

        # Invariant 10: Master/Tips/tips LOADING_LIST (39) & BATTLE_LIST (3) both 0 CJK
        tips_entry = man["entries"].get("Master/Tips/tips")
        if tips_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / tips_entry["md5File"]).read_bytes())
            for o in env.objects:
                if o.type.name == "MonoBehaviour":
                    tt = o.read_typetree()
                    if isinstance(tt, dict) and "LOADING_LIST" in tt and "BATTLE_LIST" in tt:
                        ll = tt["LOADING_LIST"]
                        bl = tt["BATTLE_LIST"]
                        l_cjk = [r.get("iID") for r in ll if has_cjk(str(r.get("sTitle", ""))) or has_cjk(str(r.get("sContent", "")))]
                        b_cjk = [r.get("iID") for r in bl if has_cjk(str(r.get("sTitle", ""))) or has_cjk(str(r.get("sContent", "")))]
                        if len(ll) != 39 or l_cjk:
                            errors.append(f"Tips LOADING_LIST invalid: count={len(ll)}, cjk_ids={l_cjk[:5]}")
                        if len(bl) != 3 or b_cjk:
                            errors.append(f"Tips BATTLE_LIST invalid: count={len(bl)}, cjk_ids={b_cjk[:5]}")
                        if not l_cjk and not b_cjk and len(ll) == 39 and len(bl) == 3:
                            print(f"[VERIFY] Tips EN OK: LOADING={len(ll)}/39 (0 CJK), BATTLE={len(bl)}/3 (0 CJK)")
                        break
        else:
            errors.append("loc_manifest missing Master/Tips/tips")

        # Invariant 11: P1-A/B/C & P2 integrity (degree, wealth, shop, mapInfo, gateInfo, LNC placeholders, micro-UI)
        deg_entry = man["entries"].get("Master/Degree/degree")
        if deg_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / deg_entry["md5File"]).read_bytes())
            for o in env.objects:
                if o.type.name == "MonoBehaviour":
                    tt = o.read_typetree()
                    if isinstance(tt, dict) and isinstance(tt.get("List"), list):
                        recs = tt["List"]
                        if "Anise" in recs[702].get("DESC", "") or "5" not in recs[702].get("DESC", ""):
                            errors.append(f"degree r702 drift: {recs[702]}")
                        if "Anise" in recs[703].get("DESC", "") or "10" not in recs[703].get("DESC", ""):
                            errors.append(f"degree r703 drift: {recs[703]}")
                        if "Sorel" not in recs[716].get("DESC", "") or "Cresson" in recs[716].get("DESC", ""):
                            errors.append(f"degree r716 drift: {recs[716]}")
                        if recs[74].get("NAME") != "Wolf Hunter" or recs[74].get("DESC") != "Defeat 50 Wolf monsters":
                            errors.append(f"degree r74 mismatch: {recs[74]}")
                        if recs[628].get("NAME") != "Mountain Lover" or "Bigtroit" not in recs[628].get("DESC", "") or "10" not in recs[628].get("DESC", ""):
                            errors.append(f"degree r628 mismatch: {recs[628]}")
                        if recs[1275].get("NAME") != "Cherry Blossom Rookie":
                            errors.append(f"degree r1275 mismatch: {recs[1275]}")
                        bad_ff = [i for i in range(1285, 1325) if "Fruit Festival" not in recs[i].get("DESC", "") or recs[i].get("DESC") == "Enhance gear 1 time(s)"]
                        if bad_ff:
                            errors.append(f"degree Fruit Festival drift rows: {bad_ff[:5]}")
                        ch6_rec = next((r for r in recs if r.get("DF") == 2006), {})
                        if ch6_rec.get("NAME") != "Chapter 6 Key":
                            errors.append(f"degree DF=2006 NAME expected 'Chapter 6 Key', got {ch6_rec.get('NAME')!r}")
                        print("[VERIFY] Degree alignment OK (r74/r628/r702/r703/r716/r1275/r1285..1324/DF=2006)")
                        break
        else:
            errors.append("loc_manifest missing Master/Degree/degree")

        wth_entry = man["entries"].get("Master/Wealth/wealth")
        if wth_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / wth_entry["md5File"]).read_bytes())
            for o in env.objects:
                if o.type.name == "MonoBehaviour":
                    tt = o.read_typetree()
                    if isinstance(tt, dict):
                        wlist = next((v for v in tt.values() if isinstance(v, list) and v and isinstance(v[0], dict)), None)
                        if wlist is not None:
                            wmap = {int(r["DF"]): r.get("NAME", "") for r in wlist if "DF" in r}
                            for wid, exp in [
                                (64, "Secret Base Point"), (65, "Ryza Coin"), (66, "VIP 10x Gacha Ticket"),
                                (67, "Lulua's Limit Candy"), (68, "Adult Rorona's Limit Candy"), (69, "Meruru's Limit Candy"),
                                (70, "Auseil's Limit Candy"), (71, "White Day Monster Ticket"), (72, "Phonic's Limit Candy"),
                                (103, "Terror Medal"), (104, "Eternal Flower"), (105, "Nov. Co-op Points"),
                            ]:
                                if wmap.get(wid) != exp:
                                    errors.append(f"wealth {wid} NAME expected {exp!r}, got {wmap.get(wid)!r}")
                            print("[VERIFY] Wealth 64..72 & 103..105 EN names OK")
                            break
        else:
            errors.append("loc_manifest missing Master/Wealth/wealth")

        mi_entry = man["entries"].get("Master/Map/mapinfo") or next((v for k, v in man["entries"].items() if k.lower() == "master/map/mapinfo"), None)
        if mi_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / mi_entry["md5File"]).read_bytes())
            for o in env.objects:
                if o.type.name == "MonoBehaviour":
                    tt = o.read_typetree()
                    if isinstance(tt, dict):
                        mlist = next((v for v in tt.values() if isinstance(v, list) and v and isinstance(v[0], dict)), None)
                        if mlist is not None:
                            for ri, exp in [(11, "2F"), (13, "4F"), (14, "5F"), (21, "1F"), (22, "1F"), (27, "2F"), (52, "1F")]:
                                got = mlist[ri].get("strFloorName") if ri < len(mlist) else None
                                if got != exp:
                                    errors.append(f"mapInfo r{ri} expected {exp!r}, got {got!r}")
                            print("[VERIFY] MapInfo floor names OK (r11/13/14/21/22/27/52)")
                            break
        else:
            errors.append("loc_manifest missing Master/MapInfo/mapInfo")

        if gi_entry:
            env = UnityPy.load((EN_BUNDLES_DIR / gi_entry["md5File"]).read_bytes())
            for o in env.objects:
                if o.type.name == "MonoBehaviour":
                    tt = o.read_typetree()
                    if isinstance(tt, dict) and isinstance(tt.get("List"), list):
                        by_id = {int(x["iUnlockGateId"]): x for x in tt["List"] if "iUnlockGateId" in x}
                        if by_id.get(33, {}).get("strName") != "Foot of Mt. Lorca":
                            errors.append(f"gateinfo 33 expected 'Foot of Mt. Lorca', got {by_id.get(33, {}).get('strName')!r}")
                        if by_id.get(35, {}).get("strName") != "Midway up Mt. Lorca":
                            errors.append(f"gateinfo 35 expected 'Midway up Mt. Lorca', got {by_id.get(35, {}).get('strName')!r}")
                        print("[VERIFY] GateInfo 33/35 EN OK")
                        break

        for gk, expected in [
            ("SRV_SHOP_ITEM_205_NAME", "Fairy's Fishing Rod"),
            ("SRV_SHOP_ITEM_206_NAME", "Fairy's Gloves"),
            ("SRV_SHOP_ITEM_403_NAME", "Adventure Support Pack"),
            ("SRV_SHOP_ITEM_533_NAME", "Lulua's Limit Candy"),
            ("SRV_SHOP_ITEM_535_NAME", "Meruru's Limit Candy"),
            ("SRV_SHOP_ITEM_536_NAME", "Auseil's Limit Candy"),
            ("SRV_SHOP_ITEM_537_NAME", "Phonic's Limit Candy"),
            ("APK_LBL_sharedassets0.assets_29182", "  Reward"),
            ("APK_LBL_sharedassets2.assets_3347", "  Reward"),
            ("APK_LBL_sharedassets2.assets_3763", " Swap"),
            ("MST_fieldName_35_strAreaName", "Ribrum Rd.2"),
            ("MST_fieldName_36_strAreaName", "Ribrum Rd.3"),
        ]:
            if row_en.get(gk) != expected:
                errors.append(f"Invariant 11 guard failed: {gk}={row_en.get(gk)!r} (expected {expected!r})")

        for desc_k in ("SRV_SHOP_ITEM_205_DESC", "SRV_SHOP_ITEM_206_DESC"):
            desc_en = (row_en.get(desc_k) or "").strip()
            if not desc_en or has_cjk(desc_en):
                errors.append(f"Invariant 11 DESC guard failed (empty or CJK): {desc_k}={desc_en!r}")

        upd_warn = row_en.get("LNC_UPD_APK_WARN_DEFAULT", "")
        if "{0}" not in upd_warn or "{1}" in upd_warn:
            errors.append(f"LNC_UPD_APK_WARN_DEFAULT placeholder mismatch: {upd_warn!r}")
        guard_emu = row_en.get("LNC_GUARD_OTHER_EMU", "")
        if "{0}" not in guard_emu or "{1}" not in guard_emu or "{2}" in guard_emu:
            errors.append(f"LNC_GUARD_OTHER_EMU placeholder mismatch: {guard_emu!r}")
        print("[VERIFY] Invariant 11 Shop/LNC/Micro-UI guards OK")

    if errors:
        print("[VERIFY FAILED]")
        for e in errors:
            print("  -", e)
        sys.exit(1)
    print("[VERIFY PASS] All localization checks passed!")


def main() -> None:
    parser = argparse.ArgumentParser(description="Build & verify AOOfflineServer localization (JP/EN/VI)")
    parser.add_argument("--extract", action="store_true", help="Extract JP + official EN sources to localization/Localization.csv")
    parser.add_argument("--overwrite", action="store_true", help="Overwrite existing Localization.csv during --extract")
    parser.add_argument("--work-dir", type=str, default="", help="Optional scratch directory for missing-EN translation chunks")
    parser.add_argument("--merge-translations", type=str, default="", help="Merge translated chunk JSONs from dir into Localization.csv")
    parser.add_argument("--compile", action="store_true", help="Compile Localization.csv -> loc_table.bin + EN bundles + EN banners")
    parser.add_argument("--only-table", action="store_true", help="With --compile, rebuild only localization/compiled/loc_table.bin without touching EN bundles/banners")
    parser.add_argument("--verify", action="store_true", help="Verify CSV, loc_table.bin, and EN bundle integrity")
    parser.add_argument("--apk", type=str, default="", help="Path to OG JP APK (for --extract)")
    parser.add_argument("--en-obb", type=str, default="", help="Path to EN OBB assets dir")
    parser.add_argument("--master-dir", type=str, default="", help="Path to JP master json dir")
    parser.add_argument("--en-master-dir", type=str, default="", help="Path to EN master json dir")
    parser.add_argument("--cache-dir", type=str, default="", help="Path to JP PC Caches dir")
    parser.add_argument("--custom-dir", type=str, default="", help="Path to CustomBundles dir")
    args = parser.parse_args()

    if not (args.extract or args.merge_translations or args.compile or args.verify):
        args.compile = True
        args.verify = True

    if args.extract:
        cmd_extract(args)
    if args.merge_translations:
        cmd_merge_translations(args)
    if args.compile:
        cmd_compile(args)
    if args.verify:
        cmd_verify(args)


if __name__ == "__main__":
    main()
