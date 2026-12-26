#!/usr/bin/env python3
"""
Reusable Atelier Online JP v3.15.3 RE & MasterData lookup utility.

Subcommands:
  class <Pattern>          Search dump.cs for class/struct/enum blocks
  formatter <TypeName>     Stream exportAOJP.c for MessagePack Formatter Serialize/Deserialize blocks
  callers <Symbol>         Search <RebuildRoot>/Assets/Scripts and dump.cs for callers/field reads
  master <Table> <Query>   Search atelier_online_data_unpack/public/jp/export/master/<Table>.json
  adv <Query>              Search JP ADV scripts (filenames and dialog/command text)
  tuto-sample <Keyword>    Inspect NHN sample JSONs under Resources/tutorialserverdata/
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

ROOT_DIR = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(ROOT_DIR / "scripts"))
from _ao_paths import (
    get_assetripper_root,
    get_ghidra_dir,
    get_master_data_dir,
    get_rebuild_root,
    get_unpack_root,
)

DUMP_CS = ROOT_DIR / "tools" / "dump_arm64" / "dump.cs"
GHIDRA_C = get_ghidra_dir() / "exportAOJP.c"
AO_REBUILD_SCRIPTS = get_rebuild_root() / "Assets" / "Scripts"
MASTER_DIR = get_master_data_dir()
ADV_DIR = get_unpack_root() / "public" / "jp" / "export" / "adv"
TUTO_SAMPLE_DIR = get_assetripper_root() / "ExportedProject" / "Assets" / "Resources" / "tutorialserverdata"


def cmd_class(args: argparse.Namespace) -> int:
    if not DUMP_CS.exists():
        print(f"Missing {DUMP_CS}", file=sys.stderr)
        return 1
    pat = re.compile(args.pattern, re.IGNORECASE)
    decl_re = re.compile(r"^\s*(public|internal|private|protected|sealed|abstract|static).*?\b(class|struct|enum|interface)\b")

    lines = DUMP_CS.read_text(encoding="utf-8", errors="replace").splitlines()
    hits = 0
    i = 0
    while i < len(lines):
        line = lines[i]
        if decl_re.search(line) and pat.search(line):
            hits += 1
            print(f"=== dump.cs:{i + 1} === {line}")
            end = min(len(lines), i + args.max_lines)
            for j in range(i + 1, end):
                print(f"  {j + 1}: {lines[j]}")
                if lines[j].strip() == "}" and not lines[j].startswith("\t"):
                    break
            print()
            if hits >= args.limit:
                break
        i += 1
    print(f"Total matching declarations printed: {hits} (limit={args.limit})")
    return 0


def cmd_formatter(args: argparse.Namespace) -> int:
    if not GHIDRA_C.exists():
        print(f"Missing {GHIDRA_C}", file=sys.stderr)
        return 1
    pat = re.compile(args.name, re.IGNORECASE)
    fn_re = re.compile(r"Formatter__(Serialize|Deserialize)\b")

    hits = 0
    capturing = False
    cap_lines: list[str] = []
    start_line = 0

    with GHIDRA_C.open("r", encoding="utf-8", errors="replace") as f:
        for idx, raw in enumerate(f, 1):
            line = raw.rstrip("\r\n")
            if not capturing:
                is_fn = fn_re.search(line) if not args.all else ("Formatter__" in line)
                if is_fn and pat.search(line) and not line.startswith(" ") and ";" not in line:
                    capturing = True
                    start_line = idx
                    cap_lines = [line]
            else:
                cap_lines.append(line)
                if line == "}" or len(cap_lines) >= args.max_lines:
                    hits += 1
                    print(f"=== exportAOJP.c:{start_line} ===")
                    print("\n".join(cap_lines))
                    print()
                    capturing = False
                    cap_lines = []
                    if hits >= args.limit:
                        break
    if capturing and cap_lines and hits < args.limit:
        hits += 1
        print(f"=== exportAOJP.c:{start_line} ===")
        print("\n".join(cap_lines))
    print(f"Total Formatter blocks printed: {hits}")
    return 0


def cmd_callers(args: argparse.Namespace) -> int:
    pat = re.compile(args.symbol, re.IGNORECASE if args.ignore_case else 0)
    total = 0

    if AO_REBUILD_SCRIPTS.exists():
        print(f"--- Searching C# rebuild scripts: {AO_REBUILD_SCRIPTS} ---")
        for cs in sorted(AO_REBUILD_SCRIPTS.rglob("*.cs")):
            try:
                lines = cs.read_text(encoding="utf-8", errors="replace").splitlines()
            except Exception:
                continue
            for idx, line in enumerate(lines, 1):
                if pat.search(line):
                    rel = cs.relative_to(AO_REBUILD_SCRIPTS)
                    print(f"  {rel}:{idx}: {line.strip()}")
                    total += 1
                    if total >= args.limit:
                        print(f"(Stopped at limit={args.limit})")
                        return 0

    if DUMP_CS.exists() and total < args.limit:
        print(f"--- Searching dump.cs symbols ---")
        with DUMP_CS.open("r", encoding="utf-8", errors="replace") as f:
            for idx, raw in enumerate(f, 1):
                if pat.search(raw):
                    print(f"  dump.cs:{idx}: {raw.strip()}")
                    total += 1
                    if total >= args.limit:
                        print(f"(Stopped at limit={args.limit})")
                        return 0
    print(f"Total matches: {total}")
    return 0


def cmd_master(args: argparse.Namespace) -> int:
    table = args.table if args.table.endswith(".json") else f"{args.table}.json"
    path = MASTER_DIR / table
    if not path.exists():
        avail = sorted(p.stem for p in MASTER_DIR.glob("*.json")) if MASTER_DIR.exists() else []
        print(f"Table not found: {path}. Available: {', '.join(avail)}", file=sys.stderr)
        return 1

    data = json.loads(path.read_text(encoding="utf-8", errors="replace"))
    rows = data.get("m_vList", data if isinstance(data, list) else [])
    q = args.query.lower()

    matched = []
    for row in rows:
        txt = json.dumps(row, ensure_ascii=False)
        if q in txt.lower():
            matched.append(row)
            if len(matched) >= args.limit:
                break

    print(f"Master table '{table}': {len(rows)} rows total, showing {len(matched)} match(es) for '{args.query}':")
    for m in matched:
        print(json.dumps(m, ensure_ascii=False, indent=2))
    return 0


def cmd_adv(args: argparse.Namespace) -> int:
    if not ADV_DIR.exists():
        print(f"Missing {ADV_DIR}", file=sys.stderr)
        return 1
    q = args.query.lower()
    hits = 0
    for p in sorted(ADV_DIR.glob("*.json")):
        name_hit = q in p.name.lower()
        txt = p.read_text(encoding="utf-8", errors="replace")
        if name_hit or q in txt.lower():
            hits += 1
            data = json.loads(txt)
            lines = data.get("m_vDataList") or data.get("list") or (data if isinstance(data, list) else [])
            print(f"=== {p.name} ({len(lines) if isinstance(lines, list) else '?'} entries) ===")
            if isinstance(lines, list):
                shown = 0
                for idx, item in enumerate(lines):
                    s = json.dumps(item, ensure_ascii=False)
                    if name_hit or q in s.lower():
                        print(f"  [{idx}] {s[:220]}")
                        shown += 1
                        if shown >= 12:
                            break
            if hits >= args.limit:
                break
    print(f"Matched ADV files: {hits}")
    return 0


def cmd_tuto_sample(args: argparse.Namespace) -> int:
    if not TUTO_SAMPLE_DIR.exists():
        print(f"Missing {TUTO_SAMPLE_DIR}", file=sys.stderr)
        return 1
    q = args.keyword.lower()
    hits = 0
    for p in sorted(TUTO_SAMPLE_DIR.glob("*.json")):
        txt = p.read_text(encoding="utf-8", errors="replace")
        if q in p.name.lower() or q in txt.lower():
            hits += 1
            print(f"=== {p.name} ({len(txt)} chars) ===")
            print(txt[: args.max_chars])
            if len(txt) > args.max_chars:
                print("... <truncated>")
            print()
            if hits >= args.limit:
                break
    print(f"Matched sample JSONs: {hits}")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser(description="AO JP v3.15.3 RE & MasterData lookup tool")
    sub = ap.add_subparsers(dest="cmd", required=True)

    p_cl = sub.add_parser("class")
    p_cl.add_argument("pattern")
    p_cl.add_argument("--max-lines", type=int, default=80)
    p_cl.add_argument("--limit", type=int, default=5)

    p_fm = sub.add_parser("formatter")
    p_fm.add_argument("name")
    p_fm.add_argument("--all", action="store_true", help="Include constructors/helpers in addition to Serialize/Deserialize")
    p_fm.add_argument("--max-lines", type=int, default=120)
    p_fm.add_argument("--limit", type=int, default=4)

    p_ca = sub.add_parser("callers")
    p_ca.add_argument("symbol")
    p_ca.add_argument("-i", "--ignore-case", action="store_true")
    p_ca.add_argument("--limit", type=int, default=40)

    p_ma = sub.add_parser("master")
    p_ma.add_argument("table", help="e.g. chara, quest, enemy, item, areaDetail, gateInfo")
    p_ma.add_argument("query")
    p_ma.add_argument("--limit", type=int, default=10)

    p_ad = sub.add_parser("adv")
    p_ad.add_argument("query")
    p_ad.add_argument("--limit", type=int, default=8)

    p_ts = sub.add_parser("tuto-sample")
    p_ts.add_argument("keyword")
    p_ts.add_argument("--max-chars", type=int, default=2000)
    p_ts.add_argument("--limit", type=int, default=5)

    args = ap.parse_args()
    return {
        "class": cmd_class,
        "formatter": cmd_formatter,
        "callers": cmd_callers,
        "master": cmd_master,
        "adv": cmd_adv,
        "tuto-sample": cmd_tuto_sample,
    }[args.cmd](args)


if __name__ == "__main__":
    raise SystemExit(main())
