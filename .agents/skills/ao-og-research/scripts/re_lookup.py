#!/usr/bin/env python3
"""
Reusable Atelier Online JP v3.15.3 RE & MasterData lookup utility.

Subcommands:
  class <Pattern>          Search dump.cs for class/struct/enum blocks
  formatter <TypeName>     Stream exportAOJP.c for MessagePack Formatter Serialize/Deserialize blocks
  fn <Symbol>              Stream exportAOJP.c for full decompiled function body matching <Symbol>
  prefab <Name>            Search AssetRipperExportFinal .prefab/.asset files by filename, m_Name, or field
  routes-audit             Audit dump.cs APIBase.GetActionName() routes vs src/AOOfflineServer/Endpoints/*.cs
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
ENDPOINTS_DIR = ROOT_DIR / "src" / "AOOfflineServer" / "Endpoints"

# Verified GetActionName() overrides from exportAOJP.c (classes whose casing differs from CamelCase split).
GET_ACTION_NAME_OVERRIDES = {
    "APIExploreFieldAlchemyPicktrait": "explore/field/alchemy/PickTrait",
    "APIExploreFieldAlchemyOverwritePicktrait": "explore/field/alchemy/overwrite/PickTrait",
    "APIExploreFieldQuest2ExtraFinish": "explore/field/quest2/Extra/Finish",
    "APIHomeAlchemyPicktrait": "home/alchemy/PickTrait",
    "APIHomeAlchemyOverwritePicktrait": "home/alchemy/overwrite/PickTrait",
}

# Leaf OG APIs intentionally excluded from offline single-player server (multiplayer/chat/friend/IAP/account-link/stubs).
OFFLINE_EXCLUDED_ROUTES = {
    "com/chat/Lobby": "multiplayer chat",
    "com/check/Word": "online profanity filter",
    "com/friend/Accept": "online friend system",
    "com/friend/Apply": "online friend system",
    "com/friend/Delete": "online friend system",
    "com/friend/ignore/Add": "online friend system",
    "com/friend/ignore/Delete": "online friend system",
    "com/friend/Profile": "online friend system",
    "com/friend/Search": "online friend system",
    "com/other/Profile": "online player profile",
    "com/product/Info": "IAP / real-money billing",
    "com/product/Purchase": "IAP / real-money billing",
    "com/product/register/Age": "IAP age gate",
    "com/profile/takeover/Takeover": "online account transfer",
    "com/profile/takeover/Updatecode": "online account transfer",
    "com/wealth/Info": "unused online wealth sync",
    "home/shop/Info": "unused online shop root",
    "title/user/Cancel": "online account deletion",
    "title/user/Coop": "online co-op login",
    "title/user/Logout": "online session logout",
    "title/user/mapping/force/Mapping": "online SNS account link",
    "title/user/mapping/Info": "online SNS account link",
    "title/user/mapping/Save": "online SNS account link",
}

# Non-leaf online-only base classes (for transparent reporting alongside leaf count).
OFFLINE_EXCLUDED_BASE_CLASSES = {
    "APIAuthHsp",
    "APIComChatMessage",
}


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
        print(f"Missing {GHIDRA_C} (configure AO_GHIDRA_DIR or DevPaths.GhidraExportDir)", file=sys.stderr)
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


def cmd_fn(args: argparse.Namespace) -> int:
    ghidra_c = (Path(args.ghidra_dir) / "exportAOJP.c") if args.ghidra_dir else GHIDRA_C
    if not ghidra_c.exists():
        print(f"Missing {ghidra_c} (configure AO_GHIDRA_DIR, DevPaths.GhidraExportDir, or --ghidra-dir)", file=sys.stderr)
        return 1
    needle = args.symbol if args.exact else re.compile(args.symbol, re.IGNORECASE)
    sig_re = re.compile(r"^[A-Za-z_][\w\s\*]+\b([A-Za-z_][\w$]*)\s*\(")

    hits = 0
    capturing = False
    cap_lines: list[str] = []
    start_line = 0
    truncated = False

    with ghidra_c.open("r", encoding="utf-8", errors="replace") as f:
        for idx, raw in enumerate(f, 1):
            line = raw.rstrip("\r\n")
            if not capturing:
                if line and not line[0].isspace() and ";" not in line and "(" in line:
                    m = sig_re.match(line)
                    if not m:
                        continue
                    fn_name = m.group(1)
                    matched = (fn_name == needle) if args.exact else bool(needle.search(fn_name))  # type: ignore[union-attr]
                    if matched:
                        capturing = True
                        start_line = idx
                        cap_lines = [line]
                        truncated = False
            else:
                if len(cap_lines) < args.max_lines:
                    cap_lines.append(line)
                else:
                    truncated = True
                if line == "}":
                    hits += 1
                    print(f"=== exportAOJP.c:{start_line} ===")
                    print("\n".join(cap_lines))
                    if truncated:
                        print(f"... <truncated at --max-lines {args.max_lines}>")
                    print()
                    capturing = False
                    cap_lines = []
                    if hits >= args.limit:
                        break

    if capturing and cap_lines and hits < args.limit:
        hits += 1
        print(f"=== exportAOJP.c:{start_line} ===")
        print("\n".join(cap_lines))
        if truncated:
            print(f"... <truncated at --max-lines {args.max_lines}>")
        print()

    print(f"Total function bodies printed: {hits} (limit={args.limit})")
    return 0


def cmd_prefab(args: argparse.Namespace) -> int:
    assets_dir = get_assetripper_root() / "ExportedProject" / "Assets"
    if not assets_dir.exists():
        print(f"Missing {assets_dir} (configure AO_ASSETRIPPER_ROOT or DevPaths.AssetRipperRoot)", file=sys.stderr)
        return 1

    name_re = re.compile(args.name, re.IGNORECASE)
    field_re = re.compile(args.field, re.IGNORECASE) if args.field else None
    hits = 0

    for ext in ("*.prefab", "*.asset"):
        for p in sorted(assets_dir.rglob(ext)):
            rel = p.relative_to(assets_dir).as_posix()
            name_hit = bool(name_re.search(p.stem))
            if not name_hit and not args.scan_content:
                continue
            field_lines: list[str] = []
            if field_re or not name_hit:
                try:
                    txt = p.read_text(encoding="utf-8", errors="replace")
                except Exception:
                    continue
                if not name_hit and not re.search(rf"^\s*m_Name:\s*.*{re.escape(args.name)}", txt, re.IGNORECASE | re.MULTILINE):
                    continue
                if field_re:
                    for idx, l in enumerate(txt.splitlines(), 1):
                        if field_re.search(l):
                            field_lines.append(f"  L{idx}: {l.strip()[:180]}")
                            if len(field_lines) >= 8:
                                break
            hits += 1
            print(f"=== {rel} ===")
            for fl in field_lines:
                print(fl)
            if hits >= args.limit:
                print(f"Total matching prefab/asset files printed: {hits} (limit={args.limit})")
                return 0

    print(f"Total matching prefab/asset files printed: {hits} (limit={args.limit})")
    return 0


def _derive_action_name(cls_name: str, word_re: re.Pattern[str]) -> str:
    if cls_name in GET_ACTION_NAME_OVERRIDES:
        return GET_ACTION_NAME_OVERRIDES[cls_name]
    parts = word_re.findall(cls_name.replace("API", ""))
    if not parts:
        return cls_name
    if len(parts) == 1:
        return parts[0]
    return "/".join(p.lower() for p in parts[:-1]) + "/" + parts[-1]


def cmd_routes_audit(args: argparse.Namespace) -> int:
    if not DUMP_CS.exists():
        print(f"Missing {DUMP_CS}", file=sys.stderr)
        return 1
    if not ENDPOINTS_DIR.exists():
        print(f"Missing {ENDPOINTS_DIR}", file=sys.stderr)
        return 1

    dump = DUMP_CS.read_text(encoding="utf-8", errors="replace")
    cls_pat = re.compile(
        r"^(?:public|internal)\s+(?:sealed\s+|abstract\s+)*class\s+([\w.]+)\s*:\s*([\w<>,. ]+?)(?:\s*//.*)?$",
        re.MULTILINE,
    )
    abs_pat = re.compile(r"^(?:public|internal)\s+abstract\s+class\s+(API\w+)\b", re.MULTILINE)
    all_classes = {m.group(1): m.group(2).split(",")[0].strip() for m in cls_pat.finditer(dump)}
    abs_set = set(abs_pat.findall(dump))

    def is_apibase(name: str, seen: set[str] | None = None) -> bool:
        if seen is None:
            seen = set()
        if name in seen:
            return False
        seen.add(name)
        if name in ("APIBase", "APISimple") or name.startswith("MsgPackAPICommon<"):
            return True
        parent = all_classes.get(name)
        return is_apibase(parent, seen) if parent else False

    api_parents = {p for k, p in all_classes.items() if k.startswith("API") and "." not in k}
    api_all = sorted(k for k in all_classes if k.startswith("API") and "." not in k and "Formatter" not in k and is_apibase(k))
    leaves = [k for k in api_all if k not in abs_set and k not in api_parents]
    non_leaves = [k for k in api_all if k not in leaves]

    # Collect server routes from Endpoints/*.cs
    srv_routes: set[str] = set()
    slash_issues: list[str] = []
    for p in sorted(ENDPOINTS_DIR.glob("*.cs")):
        txt = p.read_text(encoding="utf-8", errors="replace")
        for m in re.finditer(r'"(/aoserver/nat/api/[^"]+)"', txt):
            raw = m.group(1)
            action = raw.removeprefix("/aoserver/nat/api/")
            if "//" in action or action.endswith("/") or action.startswith("/"):
                slash_issues.append(f"{p.name}: {raw}")
            srv_routes.add(action)

    srv_low = {r.lower(): r for r in srv_routes}
    word_re = re.compile(r"[A-Z][a-z0-9]*")

    exact_mapped: list[tuple[str, str]] = []
    case_mismatches: list[tuple[str, str, str]] = []
    excluded_hits: list[tuple[str, str, str]] = []
    unexpected_unmapped: list[tuple[str, str]] = []

    for cls_name in leaves:
        act = _derive_action_name(cls_name, word_re)
        if act in srv_routes:
            exact_mapped.append((cls_name, act))
        elif act.lower() in srv_low:
            case_mismatches.append((cls_name, act, srv_low[act.lower()]))
        elif act in OFFLINE_EXCLUDED_ROUTES:
            excluded_hits.append((cls_name, act, OFFLINE_EXCLUDED_ROUTES[act]))
        else:
            unexpected_unmapped.append((cls_name, act))

    print("=== AO OG Routes Audit (dump.cs APIBase.GetActionName() <-> Endpoints/*.cs) ===")
    print(f"  APIBase subclasses : {len(api_all)} ({len(leaves)} leaf concrete, {len(non_leaves)} base/shared)")
    print(f"  Server API routes  : {len(srv_routes)} (exact mapped leaves: {len(exact_mapped)})")
    print(f"  Casing mismatches  : {len(case_mismatches)}")
    print(f"  Slash issues       : {len(slash_issues)}")
    print(f"  Offline-excluded   : {len(excluded_hits)} leaf + {len(OFFLINE_EXCLUDED_BASE_CLASSES)} base ({', '.join(sorted(OFFLINE_EXCLUDED_BASE_CLASSES))})")
    print(f"  Unexpected missing : {len(unexpected_unmapped)}")

    for c, og, srv in case_mismatches:
        print(f"  [CASE MISMATCH] {c}: og='{og}' vs server='{srv}'")
    for s in slash_issues:
        print(f"  [SLASH ISSUE]   {s}")
    for c, act in unexpected_unmapped:
        print(f"  [UNMAPPED]      {c} -> {act}")

    if args.show_excluded or True:
        print("\n--- Offline-Excluded Allowlist ---")
        for c, act, reason in excluded_hits:
            print(f"  {act:<38} ({c}) — {reason}")

    if args.show_aliases:
        leaf_acts_low = {_derive_action_name(k, word_re).lower() for k in leaves}
        aliases = sorted(r for r in srv_routes if r.lower() not in leaf_acts_low)
        print(f"\n--- Extra Server Aliases / Legacy Routes ({len(aliases)}) ---")
        for r in aliases:
            print(f"  {r}")

    ok = not case_mismatches and not slash_issues and not unexpected_unmapped
    print(f"\nRESULT: {'PASS' if ok else 'FAIL'}")
    return 0 if ok else 1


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
        print("--- Searching dump.cs symbols ---")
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

    p_fn = sub.add_parser("fn")
    p_fn.add_argument("symbol")
    p_fn.add_argument("--exact", action="store_true", help="Match exact function symbol name")
    p_fn.add_argument("--max-lines", type=int, default=200)
    p_fn.add_argument("--limit", type=int, default=3)
    p_fn.add_argument("--ghidra-dir", default=None, help="Optional override directory containing exportAOJP.c")

    p_pf = sub.add_parser("prefab")
    p_pf.add_argument("name")
    p_pf.add_argument("--field", default=None, help="Regex for serialized field lines to show")
    p_pf.add_argument("--scan-content", action="store_true", help="Also scan m_Name inside files whose filename does not match")
    p_pf.add_argument("--limit", type=int, default=15)

    p_ra = sub.add_parser("routes-audit")
    p_ra.add_argument("--show-excluded", action="store_true")
    p_ra.add_argument("--show-aliases", action="store_true")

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
        "fn": cmd_fn,
        "prefab": cmd_prefab,
        "routes-audit": cmd_routes_audit,
        "callers": cmd_callers,
        "master": cmd_master,
        "adv": cmd_adv,
        "tuto-sample": cmd_tuto_sample,
    }[args.cmd](args)


if __name__ == "__main__":
    raise SystemExit(main())
