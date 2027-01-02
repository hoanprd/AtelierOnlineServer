#!/usr/bin/env python3
"""
Antigravity Workspace Lifecycle Hook for AOPrivateServer.

1) session-start: Reminds the main agent once per new conversation to operate as
   PRD Online Game Studio PM (reusing the 7 fixed prd-online-* agents with
   PM -> GD -> Dev/Art/Tech-Art -> Tester -> QA bridge flow and Neon/Helium
   effort-matching) and sync HANDOFF.md.
2) pre-invocation: Fires once per user turn (invocationNum == 0) to route the agent
   automatically to the relevant .agents/skills/<skill>/SKILL.md files based on task context.
3) pre-tool: Fail-safe safety guard blocking destructive shell operations against
   jp.nhnpa.SJAO/files/Caches (3,946 read-only JP cache files) and
   com.boltrend.atelieren-1.0.0.6 (33,427 read-only EN OBB archive files).

Contract note: Antigravity strictly parses stdout as protojson camelCase;
any extra stdout breaks parsing, so catch all exceptions and emit valid JSON only.
"""

from __future__ import annotations

import json
import re
import sys

from pathlib import Path

SKILL_ROOT = str(Path(__file__).resolve().parent.parent / "skills")

SKILL_ROUTES: list[tuple[str, str, re.Pattern[str]]] = [
    (
        "ao-og-research",
        "Investigate OG client/data/story/quest/drop/MessagePack flow via 5 JP sources & re_lookup.py",
        re.compile(
            r"(chuong\s*\d+|chương\s*\d+|chapter\s*\d+|ch\.?\s*\d+|quest|nhiem vu|nhiệm vụ|"
            r"cot truyen|cốt truyện|chiêu mộ|chieu mo|recruit|sorel|anise|cresson|angelica|"
            r"bergamot|og|ban goc|bản gốc|chuẩn gốc|chuan goc|data nguon|data nguồn|master\s*data|"
            r"ghidra|exportaojp|dump\.cs|formatter|key\(|field\s*flow|client\s*flow|drop\s*pool|"
            r"ty le|tỷ lệ|công thức|cong thuc|gacha|alchemy|gia kim|giả kim|điều chế|dieu che|"
            r"shop|dungeon|cường hóa|cuong hoa|enhance|forge|respire|overwrite|limit\s*flood|"
            r"trait|đặc tính|dac tinh|passive|skill|kỹ năng|ky nang|equip|trang bị|trang bi|"
            r"daily|mission|treasure|hunt|raid|grow|tăng trưởng|tang truong|kho đồ|túi đồ|"
            r"container|ruck|spawn|level|cấp độ|cap do|fairy\s*land|妖精郷|"
            r"roadmap|lộ trình|lo trinh|giai đoạn|giai doan|\bgđ\s*[1-5]|en\s*obb|boltrend|"
            r"town\s*map|village|làng|lang|hầm ngục|ham nguc|thế giới gương|the gioi guong|"
            r"鏡界|hard\s*mode|login\s*bonus|fairy\s*pick|restore|hoàn nguyên|hoan nguyen|"
            r"advent|giáng lâm|giang lam|ranking|revive|hồi sinh|hoi sinh|profile|hồ sơ|"
            r"localization|dịch|dich|apk|relaunch|gdd|game\s*design|thiết\s*kế\s*hệ\s*thống|thiet\s*ke\s*he\s*thong|"
            r"gm\s*tool|gmtool|gm\s*console|degree|danh\s*hiệu|title\s*reward|login\s*bonus|điểm\s*danh|出席簿|mirror_clone)",
            re.IGNORECASE,
        ),
    ),
    (
        "ao-server-implement",
        "Edit/implement .NET 9 Endpoints, PlayerStateService partials, Protocol & run Tier-1 SmokeTest",
        re.compile(
            r"(endpoint|api|route|server|playerstateservice|starterstatebuilder|protocol|"
            r"messagepack|msgpack|sqlite|ao_private\.db|c#|dotnet|smoke\s*test|smoketest|"
            r"catch-all|response|request|trien khai|triển khai|code|fix\s*bug|sua loi|sửa lỗi|"
            r"csv|config|enum|globalconfig|migrate|migration|cường hóa|cuong hoa|điều chế|dieu che|"
            r"passive|trait|daily|treasure|túi đồ|kho đồ|"
            r"roadmap|lộ trình|lo trinh|giai đoạn|giai doan|\bgđ\s*[1-5]|shop|gacha|login\s*bonus|"
            r"fairy\s*pick|restore|village|townmap|dungeon|鏡界|hard\s*mode|advent|ranking|revive|profile|"
            r"launcher|winforms|localization|dịch|dich|release|build_patch|update|apk|adb|"
            r"job\s*object|shutdown|clean-machine|gm\s*tool|gmtool|gm\s*console|degree|danh\s*hiệu|title\s*reward|"
            r"login\s*bonus|điểm\s*danh|出席簿|patch|v1\.\d|gm_icons)",
            re.IGNORECASE,
        ),
    ),
    (
        "ao-bundle-builder",
        "Edit/build/verify CustomBundles (--only + verify_bundle.py) & UnityPy visual parity",
        re.compile(
            r"(bundle|custombundles|assetbundle|unitypy|build_tutorial_bundles|fx_aura|"
            r"00_field_title|splash|aura|vfx|particle|effect|shader|sprite|texture|adv|"
            r"spawnlist|maparea|voice|bgm|audio|icon|prefab|animation|"
            r"en\s*obb|boltrend|town\s*map|townmap|dungeon|field_title|banner|gimmick|gm_icons|mirror_clone)",
            re.IGNORECASE,
        ),
    ),
    (
        "ao-mumu-e2e-test",
        "Run Tier-2 automated MuMu 12 + Frida verification via ao_e2e.py & checkpoints",
        re.compile(
            r"(mumu|gia lap|giả lập|emulator|frida|adb|logcat|e2e|ao_e2e|checkpoint|"
            r"screencap|screenshot|live\s*test|kiem thu|kiểm thử|test\s*thuc te|test\s*thực tế|"
            r"nghiệm thu|nghiem thu|video|cap\s*anh|relaunch|clean-machine|launcher|patch|v1\.\d|gate\s*#?4)",
            re.IGNORECASE,
        ),
    ),
]

DESTRUCTIVE_RE = re.compile(
    r"(remove-item|\brm\b|\bdel\b|\berase\b|\brmdir\b|\brd\b|clear-content|"
    r"move-item|rename-item|set-content|out-file|\bunlink\b|\brmtree\b|\btruncate\b)",
    re.IGNORECASE,
)

ROADMAP_RE = re.compile(
    r"(roadmap|lộ trình|lo trinh|giai đoạn|giai doan|\bgđ\s*[1-5]|"
    r"shop|gacha|login\s*bonus|fairy\s*pick|restore|revive|village|townmap|"
    r"dungeon|hard\s*mode|鏡界|event|sự kiện|advent|giáng lâm|ranking|"
    r"chương\s*(?:[4-9]|[1-5]\d)|chapter\s*(?:[4-9]|[1-5]\d)|ch\.?\s*(?:[4-9]|[1-5]\d))",
    re.IGNORECASE,
)

ROADMAP_PATH = str(Path(__file__).resolve().parent.parent.parent / "docs" / "feature_roadmap.md")
HANDOFF_PATH = str(Path(__file__).resolve().parent.parent.parent / "HANDOFF.md")


PROTECTED_FILE_TOKENS = (
    "base_snapshot_v1.0.0.json.gz",
    "ao_jp_v3.15.3_offline.apk",
    "ao_en_v3.15.3_offline.apk",
)

GIT_MAIN_MUTATE_RE = re.compile(
    r"\bgit\b.*\b(?:push|merge)\b.*\b(?:origin[/\s]+)?main\b",
    re.IGNORECASE,
)

SAFE_DB_CONTEXT_RE = re.compile(
    r"(ao_e2e\.py|%temp%|\\temp\\|/temp/|tests[/\\]e2e_run|backups?[/\\]|\.bak\b|pre_e2e|clone|copy)",
    re.IGNORECASE,
)


def handle_session_start() -> dict:
    msg = (
        "[PRD Online Game Studio v2.2.1 Auto-Activate] Operating in AOPrivateServer with global plugin "
        "PRD Online Game Studio v2.2.1 (/prd-online-studio). "
        "Main Agent = PM; reuse ONLY the 7 fixed prd-online-* agents via send_message "
        "(GD & QA = Gemini Neon matching chat effort; 5 execution roles = Gemini Helium matching chat effort; "
        "wake artist for static UI art/icons/banners & tech-artist for FX/shaders/mirror_clone/render NREs). "
        "Sync studio_board in parallel on ALL Scale S/M/L tasks (passing project_root). "
        f"Pre-flight: read {HANDOFF_PATH} and docs/p2_debt_register.md before starting work."
    )
    return {
        "injectSteps": [
            {
                "systemMessage": {
                    "systemMessage": msg,
                }
            }
        ]
    }


def handle_pre_invocation(payload: dict) -> dict:
    # Only inject once at the start of a user turn to avoid cluttering tool loops.
    if payload.get("invocationNum", 0) != 0:
        return {}

    user_input = (payload.get("lastUserInput") or "").strip()
    if not user_input:
        return {}

    matched: list[str] = []
    for name, purpose, pat in SKILL_ROUTES:
        if pat.search(user_input):
            matched.append(f"- {name} ({SKILL_ROOT}\\{name}\\SKILL.md): {purpose}")

    if not matched:
        return {}

    msg = (
        "[AO Auto-Skill Router] Context matched the following mandatory workspace skill(s). "
        "Read their SKILL.md BEFORE researching, editing code/bundles, or testing on MuMu:\n"
        + "\n".join(matched)
    )
    if ROADMAP_RE.search(user_input):
        msg += (
            f"\n[AO Roadmap Sync] Read {ROADMAP_PATH} BEFORE planning/implementing "
            "and update feature statuses inside it upon completion."
        )
    return {
        "injectSteps": [
            {
                "systemMessage": {
                    "systemMessage": msg,
                }
            }
        ],
        "terminationBehavior": "",
    }


def handle_pre_tool(payload: dict) -> dict:
    tool_call = payload.get("toolCall") or {}
    args = tool_call.get("args") or {}
    cmd = str(args.get("CommandLine") or "")
    low = cmd.lower()

    if "jp.nhnpa.sjao" in low and "caches" in low and DESTRUCTIVE_RE.search(cmd):
        return {
            "decision": "deny",
            "reason": (
                "Blocked by AO workspace policy: "
                "jp.nhnpa.SJAO/files/Caches (3,946 original JP cache files) is strictly READ-ONLY."
            ),
        }
    if "com.boltrend.atelieren" in low and DESTRUCTIVE_RE.search(cmd):
        return {
            "decision": "deny",
            "reason": (
                "Blocked by AO workspace policy: "
                "com.boltrend.atelieren-1.0.0.6 (33,427 EN OBB archive files) is strictly READ-ONLY."
            ),
        }
    if DESTRUCTIVE_RE.search(cmd):
        for tok in PROTECTED_FILE_TOKENS:
            if tok in low:
                return {
                    "decision": "deny",
                    "reason": (
                        f"Blocked by AO workspace policy: protected release artifact '{tok}' "
                        "cannot be deleted or overwritten by destructive shell commands."
                    ),
                }
        if "ao_private.db" in low and not SAFE_DB_CONTEXT_RE.search(cmd):
            return {
                "decision": "deny",
                "reason": (
                    "Blocked by AO workspace policy: direct destructive command against active "
                    "ao_private.db is forbidden. Use isolated %TEMP% / tests/e2e_run copies or ao_e2e.py."
                ),
            }
    if GIT_MAIN_MUTATE_RE.search(cmd):
        return {
            "decision": "ask",
            "reason": (
                "AO workspace policy: commits go to origin/Develop only unless the user explicitly "
                "asked to push/merge 'main'. Please confirm."
            ),
        }
    return {"decision": "allow"}


def main() -> int:
    try:
        sys.stdin.reconfigure(encoding="utf-8", errors="replace")
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass

    mode = sys.argv[1] if len(sys.argv) > 1 else ""
    try:
        raw = sys.stdin.read()
        payload = json.loads(raw) if raw.strip() else {}
    except Exception:
        print('{"decision": "allow"}' if mode == "pre-tool" else "{}")
        return 0

    try:
        if mode == "session-start":
            out = handle_session_start()
        elif mode == "pre-invocation":
            out = handle_pre_invocation(payload)
        elif mode == "pre-tool":
            out = handle_pre_tool(payload)
        else:
            out = {}
    except Exception:
        out = {"decision": "allow"} if mode == "pre-tool" else {}

    print(json.dumps(out, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
