#!/usr/bin/env python3
"""
Generate config/table/ItemReference.csv (UTF-8 with BOM, CRLF, 2-row header)
listing all OG MasterData items (item.json) and wealth entries (wealth.json)
with JP/EN names, category labels, craftability, and concise single-line notes.

Portable: resolves all paths via scripts/_ao_paths.py (zero hardcoded drive paths).
"""

from __future__ import annotations

import csv
import json
import re
import sys
from pathlib import Path
from typing import Any

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))

from _ao_paths import REPO_ROOT, get_master_data_dir  # noqa: E402

ITEM_CATEG_NAMES: dict[int, str] = {
    11: "Material",
    12: "SupportItem",
    13: "AttackItem",
    14: "BuffItem",
    15: "ExploreTool",
    16: "FoodItem",
    20: "WeaponRight",
    21: "ShieldLeft",
    31: "Head",
    32: "Body",
    40: "Accessory",
    50: "ExpPotion",
    51: "WeaponOil",
    52: "ArmorOil",
    53: "AccessoryOil",
    54: "LimitStar",
    55: "UniversalOil",
    56: "BlazeMateria",
}

WEALTH_CATEG_NAMES: dict[int, str] = {
    0: "Currency/Candy/Ticket",
    4: "ApQuestTicket",
    9: "EventQuestTicket",
}

EXPLORE_TOOL_NOTES: dict[int, str] = {
    10440002: "Dụng cụ tiên đào mỏ (Stone/StoneN) - không chế tạo được",
    10460002: "Dụng cụ tiên câu cá (Fishing/ShiningFishing) - không chế tạo được",
    10470001: "Dụng cụ tiên thu hoạch (Kinoko/Grass/Flower/Tree/Carriage/Grape...) - không chế tạo được",
    10510001: "Bột tiên rắc ngoài Field (tăng phẩm chất & tỉ lệ trait) - không chế tạo được",
}

WHITESPACE_RE = re.compile(r"\s+")
MAX_NOTE_LEN = 80


def load_master_list(master_dir: Path, file_name: str) -> list[dict[str, Any]]:
    path = master_dir / file_name
    if not path.exists():
        raise FileNotFoundError(f"MasterData file not found: {path}")
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    for value in data.values():
        if isinstance(value, list):
            return value
    raise ValueError(f"No list payload found in {path}")


def load_localization_en(loc_csv: Path) -> dict[str, str]:
    en_map: dict[str, str] = {}
    if not loc_csv.exists():
        return en_map
    with loc_csv.open("r", encoding="utf-8-sig", newline="") as f:
        reader = csv.reader(f)
        next(reader, None)  # Header row
        for row in reader:
            if len(row) < 3:
                continue
            key = row[0].strip()
            if key.startswith(("MST_item_", "MST_wealth_")) and key.endswith("_NAME"):
                en_val = clean_single_line(row[2])
                if en_val:
                    en_map[key] = en_val
    return en_map


def clean_single_line(text: Any) -> str:
    if text is None:
        return ""
    s = str(text).replace("\r", " ").replace("\n", " ")
    return WHITESPACE_RE.sub(" ", s).strip()


def truncate_note(text: str, limit: int = MAX_NOTE_LEN) -> str:
    s = clean_single_line(text)
    if len(s) <= limit:
        return s
    return s[: limit - 1].rstrip() + "…"


def build_chara_exc_map(charas: list[dict[str, Any]]) -> dict[int, list[int]]:
    exc_map: dict[int, list[int]] = {}
    for ch in charas:
        exc = ch.get("EXC")
        df = ch.get("DF")
        if isinstance(exc, int) and exc > 0 and isinstance(df, int) and df > 0:
            exc_map.setdefault(exc, []).append(df)
    for dfs in exc_map.values():
        dfs.sort()
    return exc_map


def main() -> int:
    master_dir = get_master_data_dir()
    loc_csv = REPO_ROOT / "localization" / "Localization.csv"
    out_csv = REPO_ROOT / "config" / "table" / "ItemReference.csv"

    items = load_master_list(master_dir, "item.json")
    wealths = load_master_list(master_dir, "wealth.json")
    charas = load_master_list(master_dir, "chara.json")
    en_names = load_localization_en(loc_csv)
    exc_map = build_chara_exc_map(charas)

    rows: list[list[Any]] = [
        ["Kind", "DF", "Categ", "CategName", "NameJP", "NameEN", "Craftable", "Note"],
        [
            "Item=nhập vào ItemDF; Wealth=nhập vào RewardWealthDF/PriceWealthDF",
            "Mã định danh gốc (DF)",
            "Mã phân loại gốc (CATEG)",
            "Tên phân loại dễ đọc (khớp AoItemCategory / Wealth)",
            "Tên tiếng Nhật gốc từ MasterData",
            "Tên tiếng Anh từ Localization.csv (MST_item_*/MST_wealth_*_NAME)",
            "1=có công thức điều chế (RSP!=[]), 0=không chế tạo được",
            "Tóm tắt ngắn gọn 1 dòng (CATEG=15 ghi rõ công dụng thu thập)",
        ],
    ]

    item_entries = sorted(
        (x for x in items if isinstance(x.get("DF"), int) and x["DF"] > 0),
        key=lambda x: x["DF"],
    )
    for it in item_entries:
        df = int(it["DF"])
        categ = int(it.get("CATEG", 0) or 0)
        categ_name = ITEM_CATEG_NAMES.get(categ, f"Categ{categ}")
        name_jp = clean_single_line(it.get("NAME", ""))
        name_en = en_names.get(f"MST_item_{df}_NAME", "")
        rsp = it.get("RSP")
        craftable = 1 if isinstance(rsp, list) and len(rsp) > 0 else 0
        if df in EXPLORE_TOOL_NOTES:
            note = EXPLORE_TOOL_NOTES[df]
        else:
            note = truncate_note(it.get("DESC", ""))
        rows.append(["Item", df, categ, categ_name, name_jp, name_en, craftable, note])

    wealth_entries = sorted(
        (x for x in wealths if isinstance(x.get("DF"), int) and x["DF"] > 0),
        key=lambda x: x["DF"],
    )
    for w in wealth_entries:
        df = int(w["DF"])
        categ = int(w.get("CATEG", 0) or 0)
        categ_name = WEALTH_CATEG_NAMES.get(categ, f"Categ{categ}")
        name_jp = clean_single_line(w.get("NAME", ""))
        name_en = en_names.get(f"MST_wealth_{df}_NAME", "")
        if df in exc_map:
            cdf = "/".join(str(x) for x in exc_map[df])
            note = f"Kẹo giới hạn (CharaDF={cdf})"
        else:
            note = truncate_note(w.get("DESC", ""))
        rows.append(["Wealth", df, categ, categ_name, name_jp, name_en, 0, note])

    out_csv.parent.mkdir(parents=True, exist_ok=True)
    with out_csv.open("w", encoding="utf-8-sig", newline="") as f:
        writer = csv.writer(f, delimiter=",", lineterminator="\r\n")
        writer.writerows(rows)

    size_kb = out_csv.stat().st_size / 1024.0
    print(
        f"Generated {out_csv.relative_to(REPO_ROOT)}: "
        f"{len(item_entries)} Item + {len(wealth_entries)} Wealth = "
        f"{len(item_entries) + len(wealth_entries)} rows ({size_kb:.1f} KB)"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
