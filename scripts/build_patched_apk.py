#!/usr/bin/env python3
"""
Builds a standalone, zero-root, zero-Frida patched APK of Atelier Online JP v3.15.3:
  - Compiles scripts/apk_patch_src/AoUrlRewriter.java via javac --release 8 + d8 --min-api 23
  - Disassembles to Smali via apktool (guarantees 100% valid bytecode for Android 6-15)
  - Hooks UnityWebRequest.<init>, CWebViewPlugin.LoadURL, and UnityPlayerActivity.onCreate
  - Binary-patches BOTH lib/arm64-v8a/libil2cpp.so AND lib/armeabi-v7a/libil2cpp.so:
      * Disables Boehm GC unmap/remap mprotect() crashes on x86/x86_64 emulator translators
      * Fixes OG Academy_Manager.OnTalkStart permanent UI freeze on re-entrant NPC taps
  - Rebuilds with apktool (preserving raw AndroidManifest.xml + resources.arsc),
    aligns with zipalign -p 4, signs with apksigner v1+v2+v3, and verifies signatures.

Zero hardcoded machine drive paths — resolves OG APK from --apk, AO_OG_APK_PATH, or appsettings.Local.json.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import zipfile
from pathlib import Path

from setup_release_tools import (
    APKTOOL_JAR,
    BUILD_TOOLS_DIR,
    KEYSTORE_META,
    KEYSTORE_PATH,
    TOOLS_DIR,
    ensure_all_tools,
    find_jdk_bin,
)

REPO_ROOT = Path(__file__).resolve().parent.parent
JAVA_SRC_DIR = REPO_ROOT / "scripts" / "apk_patch_src"
DEFAULT_OUT_APK = REPO_ROOT / "dist" / "AOOfflineServer_Release" / "client" / "AO_JP_v3.15.3_Offline.apk"
DEFAULT_OUT_APK_EN = REPO_ROOT / "dist" / "AOOfflineServer_Release" / "client" / "AO_EN_v3.15.3_Offline.apk"
DEFAULT_LOC_CSV = REPO_ROOT / "localization" / "Localization.csv"
WORK_DIR = TOOLS_DIR / "apk_build_work"
SPLIT_CHUNK_SIZE = 1_048_576

# Exact verified binary patches for lib/arm64-v8a/libil2cpp.so (file_off, expected_u32, patch_u32, label)
ARM64_PATCHES: list[tuple[int, int, int, str]] = [
    (0x11FEA58, 0xA9BA6FFC, 0xD65F03C0, "GC_unmap_old -> RET"),
    (0x11FEB58, 0xA9BE4FF4, 0xD65F03C0, "GC_unmap -> RET"),
    (0x11FEBF4, 0xA9BE4FF4, 0xD65F03C0, "GC_remap -> RET"),
    (0x11FECBC, 0xA9BE4FF4, 0xD65F03C0, "GC_unmap_gap -> RET"),
    (0x120019C, 0x97FFFA2F, 0xD503201F, "bl GC_unmap_old -> NOP"),
    (0x24A5900, 0x00000006, 0x00000000, "GC_unmap_threshold (.data VA 0x24b5900) 6 -> 0"),
    # Fix OG Academy_Manager.OnTalkStart permanent UI freeze (m_mainStep @ [x20, #0x18])
    (0x1481DD8, 0xAA1F03E1, 0xB9401A88, "OnTalkStart: ldr w8, [x20, #0x18]"),
    (0x1481DDC, 0xAA1403E0, 0x7100491F, "OnTalkStart: cmp w8, #18 (FrontSide_Wait)"),
    (0x1481DE0, 0x9417D856, 0x54000200, "OnTalkStart: b.eq +0x1481e20"),
    (0x1481DE4, 0xF0007F28, 0x7100591F, "OnTalkStart: cmp w8, #22 (BackSide_Wait)"),
    (0x1481DE8, 0xF9427108, 0x540001C0, "OnTalkStart: b.eq +0x1481e20"),
    (0x1481DEC, 0xAA0003F5, 0x14000010, "OnTalkStart: b +0x1481e2c"),
    (0x1481E1C, 0x940EAAFB, 0xD503201F, "OnTalkStart: bl Util__SetEnableButton -> NOP"),
]

# Exact verified binary patches for lib/armeabi-v7a/libil2cpp.so (file_off, expected_u32, patch_u32, label)
ARMV7_PATCHES: list[tuple[int, int, int, str]] = [
    (0x0E305EC, 0xE92D4FF0, 0xE12FFF1E, "GC_unmap_old -> bx lr"),
    (0x0E306CC, 0xE92D4830, 0xE12FFF1E, "GC_unmap -> bx lr"),
    (0x0E30784, 0xE92D4830, 0xE12FFF1E, "GC_remap -> bx lr"),
    (0x0E30868, 0xE92D4C70, 0xE12FFF1E, "GC_unmap_gap -> bx lr"),
    (0x1E236E8, 0x00000006, 0x00000000, "GC_unmap_threshold 6 -> 0"),
    # Fix OG Academy_Manager.OnTalkStart permanent UI freeze (m_mainStep @ [r5, #0xc])
    (0x110E5E4, 0xE1A00005, 0xE595000C, "OnTalkStart: ldr r0, [r5, #0xc]"),
    (0x110E5E8, 0xE3A01000, 0xE3500012, "OnTalkStart: cmp r0, #18 (FrontSide_Wait)"),
    (0x110E5EC, 0xEB1C9733, 0x0A00000F, "OnTalkStart: beq 0x110e630"),
    (0x110E5F0, 0xE1A06000, 0xE3500016, "OnTalkStart: cmp r0, #22 (BackSide_Wait)"),
    (0x110E5F4, 0xE59F0050, 0x0A00000D, "OnTalkStart: beq 0x110e630"),
    (0x110E5F8, 0xE79F0000, 0xEA00000F, "OnTalkStart: b 0x110e63c (pop return)"),
]


def resolve_og_apk_path(cli_apk: str | None) -> Path:
    if cli_apk:
        p = Path(cli_apk)
        if not p.exists():
            raise FileNotFoundError(f"APK not found: {p}")
        return p

    env_apk = os.environ.get("AO_OG_APK_PATH")
    if env_apk and Path(env_apk).exists():
        return Path(env_apk)

    local_cfg = REPO_ROOT / "src" / "AOOfflineServer" / "appsettings.Local.json"
    if local_cfg.exists():
        try:
            data = json.loads(local_cfg.read_text(encoding="utf-8-sig"))
            ao = data.get("AOServer", {})
            cfg_apk = ao.get("OgApkPath")
            if cfg_apk and Path(cfg_apk).exists():
                return Path(cfg_apk)
        except Exception:
            pass

    raise FileNotFoundError(
        "OG APK path not specified. Pass --apk <path>, set AO_OG_APK_PATH, or add AOServer:OgApkPath in appsettings.Local.json."
    )


def run(cmd: list[str], cwd: Path | None = None) -> None:
    print(f"[RUN] {' '.join(cmd)}", flush=True)
    subprocess.check_call(cmd, cwd=str(cwd) if cwd else None)


def compile_helper_smali(jdk_bin: Path, tmp_dir: Path) -> Path:
    if tmp_dir.exists():
        shutil.rmtree(tmp_dir)
    classes_dir = tmp_dir / "classes"
    dex_dir = tmp_dir / "dex"
    decoded_dir = tmp_dir / "decoded"
    classes_dir.mkdir(parents=True)
    dex_dir.mkdir(parents=True)

    java_files = [
        str(JAVA_SRC_DIR / "AoUrlRewriter.java"),
        str(JAVA_SRC_DIR / "stubs" / "android" / "app" / "Activity.java"),
        str(JAVA_SRC_DIR / "stubs" / "android" / "content" / "SharedPreferences.java"),
        str(JAVA_SRC_DIR / "stubs" / "android" / "util" / "Log.java"),
    ]
    javac = str(jdk_bin / "javac.exe")
    java_exe = str(jdk_bin / "java.exe")
    d8_jar = str(BUILD_TOOLS_DIR / "lib" / "d8.jar")

    run([javac, "--release", "8", "-d", str(classes_dir)] + java_files)

    helper_class = classes_dir / "com" / "aooffline" / "AoUrlRewriter.class"
    if not helper_class.exists():
        raise RuntimeError(f"Expected compiled class not found: {helper_class}")

    run([
        java_exe,
        "-cp", d8_jar,
        "com.android.tools.r8.D8",
        "--min-api", "23",
        "--output", str(dex_dir),
        str(helper_class),
    ])

    classes_dex = dex_dir / "classes.dex"
    if not classes_dex.exists():
        raise RuntimeError("d8 did not produce classes.dex")

    # Pack minimal zip and disassemble with apktool to produce guaranteed-valid Smali syntax
    mini_zip = tmp_dir / "helper.apk"
    with zipfile.ZipFile(mini_zip, "w", compression=zipfile.ZIP_STORED) as zf:
        zf.write(classes_dex, "classes.dex")

    run([java_exe, "-jar", str(APKTOOL_JAR), "d", "-r", "-f", str(mini_zip), "-o", str(decoded_dir)])

    smali_out = decoded_dir / "smali" / "com" / "aooffline" / "AoUrlRewriter.smali"
    if not smali_out.exists():
        raise RuntimeError(f"Expected disassembled Smali not found: {smali_out}")
    print(f"[SMALI] Generated helper Smali ({smali_out.stat().st_size} B)")
    return smali_out


def patch_unity_web_request_smali(smali_path: Path) -> None:
    text = smali_path.read_text(encoding="utf-8")
    target = (
        ".method constructor <init>(JLjava/lang/String;Ljava/util/Map;Ljava/lang/String;I)V\n"
        "    .locals 0\n\n"
        "    invoke-direct {p0}, Ljava/lang/Object;-><init>()V"
    )
    replacement = (
        ".method constructor <init>(JLjava/lang/String;Ljava/util/Map;Ljava/lang/String;I)V\n"
        "    .locals 0\n\n"
        "    invoke-direct {p0}, Ljava/lang/Object;-><init>()V\n\n"
        "    invoke-static {p3}, Lcom/aooffline/AoUrlRewriter;->rewrite(Ljava/lang/String;)Ljava/lang/String;\n\n"
        "    move-result-object p3\n\n"
        "    invoke-static {p5}, Lcom/aooffline/AoUrlRewriter;->rewrite(Ljava/lang/String;)Ljava/lang/String;\n\n"
        "    move-result-object p5"
    )
    if target not in text:
        raise RuntimeError("Could not find expected UnityWebRequest.<init> Smali signature!")
    smali_path.write_text(text.replace(target, replacement, 1), encoding="utf-8")
    print("[SMALI] Patched UnityWebRequest.<init> (p3 + p5 URL rewrite)")


def patch_webview_plugin_smali(smali_path: Path) -> None:
    text = smali_path.read_text(encoding="utf-8")
    pat = re.compile(r"(\.method public LoadURL\(Ljava/lang/String;\)V\s+\.locals \d+\s+)")
    m = pat.search(text)
    if not m:
        raise RuntimeError("Could not find expected CWebViewPlugin.LoadURL Smali method!")
    inject = (
        m.group(1)
        + "    invoke-static {p1}, Lcom/aooffline/AoUrlRewriter;->rewrite(Ljava/lang/String;)Ljava/lang/String;\n\n"
        + "    move-result-object p1\n\n"
    )
    smali_path.write_text(text[: m.start()] + inject + text[m.end() :], encoding="utf-8")
    print("[SMALI] Patched CWebViewPlugin.LoadURL (p1 URL rewrite)")


def patch_unity_activity_smali(smali_path: Path) -> None:
    text = smali_path.read_text(encoding="utf-8")
    target = "invoke-super {p0, p1}, Landroid/app/Activity;->onCreate(Landroid/os/Bundle;)V"
    if target not in text:
        raise RuntimeError("Could not find expected UnityPlayerActivity.onCreate super call!")
    replacement = (
        target
        + "\n\n    invoke-static {p0}, Lcom/aooffline/AoUrlRewriter;->init(Landroid/app/Activity;)V"
    )
    smali_path.write_text(text.replace(target, replacement, 1), encoding="utf-8")
    print("[SMALI] Patched UnityPlayerActivity.onCreate (AoUrlRewriter.init)")


def apply_binary_patches(so_path: Path, patches: list[tuple[int, int, int, str]], abi_label: str) -> None:
    buf = bytearray(so_path.read_bytes())
    for off, expected, patched, label in patches:
        cur = struct.unpack_from("<I", buf, off)[0]
        if cur != expected:
            raise RuntimeError(
                f"[{abi_label}] Byte mismatch at 0x{off:x} ({label}): got 0x{cur:08x}, expected 0x{expected:08x}"
            )
        struct.pack_into("<I", buf, off, patched)
        verify = struct.unpack_from("<I", buf, off)[0]
        if verify != patched:
            raise RuntimeError(f"[{abi_label}] Readback verify failed at 0x{off:x}")
        print(f"  [{abi_label}] 0x{off:07x} ({label}): 0x{cur:08x} -> 0x{verify:08x}")
    so_path.write_bytes(buf)


def apply_en_apk_localization(decoded_apk_dir: Path, loc_csv_path: Path) -> None:
    """Patches global-metadata.dat stringLiterals + assets/bin/Data UILabels & DataUnits using Localization.csv."""
    import csv
    import io
    import UnityPy

    if not loc_csv_path.exists():
        raise FileNotFoundError(f"Localization CSV not found for EN APK build: {loc_csv_path}")

    def unesc(s: str) -> str:
        if not s or "\\" not in s:
            return s
        out: list[str] = []
        i = 0
        n = len(s)
        while i < n:
            c = s[i]
            if c == "\\" and i + 1 < n:
                nx = s[i + 1]
                if nx == "n": out.append("\n"); i += 2; continue
                if nx == "r": out.append("\r"); i += 2; continue
                if nx == "\\": out.append("\\"); i += 2; continue
            out.append(c)
            i += 1
        return "".join(out)

    sl_map: dict[int, str] = {}
    lbl_map: dict[str, dict[int, str]] = {}
    du_map: dict[str, dict[int, dict[int, str]]] = {}
    tips_loading: dict[int, dict[str, str]] = {}
    tips_battle: dict[int, dict[str, str]] = {}

    raw_csv = loc_csv_path.read_text(encoding="utf-8-sig")
    reader = csv.reader(io.StringIO(raw_csv))
    next(reader, None)  # skip header
    for row in reader:
        if len(row) < 3 or not row[0]:
            continue
        id_t = row[0].strip()
        en_val = unesc(row[2])
        if not en_val:
            continue
        if id_t.startswith("MST_tips_BATTLE_"):
            rest = id_t[len("MST_tips_BATTLE_"):]
            if "_" in rest:
                tid_s, field = rest.split("_", 1)
                if tid_s.isdigit() and field in ("sContent", "sTitle"):
                    tips_battle.setdefault(int(tid_s), {})[field] = en_val
            continue
        if id_t.startswith("MST_tips_"):
            rest = id_t[len("MST_tips_"):]
            if "_" in rest:
                tid_s, field = rest.split("_", 1)
                if tid_s.isdigit() and field in ("sContent", "sTitle"):
                    tips_loading.setdefault(int(tid_s), {})[field] = en_val
            continue
        if not id_t.startswith("APK_"):
            continue
        if id_t.startswith("APK_SL_"):
            sl_map[int(id_t[len("APK_SL_"):])] = en_val
        elif id_t.startswith("APK_LBL_"):
            rest = id_t[len("APK_LBL_"):]
            base, pid_s = rest.rsplit("_", 1)
            lbl_map.setdefault(base, {})[int(pid_s)] = en_val
        elif id_t.startswith("APK_DU_"):
            rest = id_t[len("APK_DU_"):]
            base_pid, si_s = rest.rsplit("_", 1)
            base, pid_s = base_pid.rsplit("_", 1)
            du_map.setdefault(base, {}).setdefault(int(pid_s), {})[int(si_s)] = en_val

    print(f"[EN-APK] Loaded APK translations: SL={len(sl_map)}, UILabel files={len(lbl_map)}, DataUnit files={len(du_map)}, Tips loading={len(tips_loading)} battle={len(tips_battle)}")

    # 1) Patch global-metadata.dat (relocate ONLY stringLiteralData to 4-byte aligned EOF)
    gm_path = decoded_apk_dir / "assets" / "bin" / "Data" / "Managed" / "Metadata" / "global-metadata.dat"
    gm = bytearray(gm_path.read_bytes())
    hdr = list(struct.unpack_from("<64I", gm, 0))
    if hdr[0] != 0xFAB11BAF or hdr[1] != 24:
        raise RuntimeError(f"Unexpected global-metadata.dat header: magic=0x{hdr[0]:08X} ver={hdr[1]}")
    sl_off, sl_sz, sld_off, sld_sz = hdr[2], hdr[3], hdr[4], hdr[5]
    n_sl = sl_sz // 8
    new_sld = bytearray()
    sl_replaced = 0
    for i in range(n_sl):
        orig_len, orig_idx = struct.unpack_from("<Ii", gm, sl_off + i * 8)
        if i in sl_map:
            data = sl_map[i].encode("utf-8")
            sl_replaced += 1
        else:
            data = bytes(gm[sld_off + orig_idx : sld_off + orig_idx + orig_len])
        struct.pack_into("<Ii", gm, sl_off + i * 8, len(data), len(new_sld))
        new_sld.extend(data)

    # Align EOF to 4 bytes and append new stringLiteralData
    while len(gm) % 4 != 0:
        gm.append(0)
    new_sld_off = len(gm)
    gm.extend(new_sld)
    hdr[4] = new_sld_off
    hdr[5] = len(new_sld)
    struct.pack_into("<64I", gm, 0, *hdr)
    gm_path.write_bytes(gm)

    # Verify global-metadata.dat readback
    chk_gm = gm_path.read_bytes()
    ch = struct.unpack_from("<64I", chk_gm, 0)
    for idx_chk, exp_val in list(sl_map.items())[:10]:
        ln_c, ix_c = struct.unpack_from("<Ii", chk_gm, ch[2] + idx_chk * 8)
        got_c = chk_gm[ch[4] + ix_c : ch[4] + ix_c + ln_c].decode("utf-8")
        if got_c != exp_val:
            raise RuntimeError(f"global-metadata readback mismatch at SL[{idx_chk}]: {got_c!r} != {exp_val!r}")
    print(f"[EN-APK] global-metadata.dat patched OK: replaced={sl_replaced}/{n_sl}, new_sld_off={new_sld_off}, new_len={len(gm):,}")

    # 2) Patch UILabel (offset 204) & DataUnit strings inside assets/bin/Data/*
    def patch_lps(buf: bytes, off: int, new_text: str) -> bytes:
        old_ln = struct.unpack_from("<i", buf, off)[0]
        old_pad = (old_ln + 3) & ~3
        enc = new_text.encode("utf-8")
        new_pad = (len(enc) + 3) & ~3
        return buf[:off] + struct.pack("<i", len(enc)) + enc + (b"\x00" * (new_pad - len(enc))) + buf[off + 4 + old_pad:]

    def find_du_strs(raw: bytes, start: int = 28) -> list[tuple[int, int, str]]:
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

    def pack_lps(text: str) -> bytes:
        enc = text.encode("utf-8")
        pad = (len(enc) + 3) & ~3
        return struct.pack("<i", len(enc)) + enc + (b"\x00" * (pad - len(enc)))

    def has_cjk_local(s: str) -> bool:
        return any(("\u3040" <= c <= "\u30ff") or ("\u4e00" <= c <= "\u9fff") for c in s)

    def parse_tips_raw(raw: bytes) -> tuple[list[tuple[int, str, str]], list[tuple[int, str, str]]]:
        mname_ln = struct.unpack_from("<i", raw, 28)[0]
        off = 32 + ((mname_ln + 3) & ~3)
        lists: list[list[tuple[int, str, str]]] = []
        for _ in range(2):
            cnt = struct.unpack_from("<i", raw, off)[0]
            off += 4
            entries: list[tuple[int, str, str]] = []
            for _j in range(cnt):
                iid = struct.unpack_from("<i", raw, off)[0]
                off += 4
                l1 = struct.unpack_from("<i", raw, off)[0]
                off += 4
                sc = raw[off : off + l1].decode("utf-8")
                off += (l1 + 3) & ~3
                l2 = struct.unpack_from("<i", raw, off)[0]
                off += 4
                st = raw[off : off + l2].decode("utf-8")
                off += (l2 + 3) & ~3
                entries.append((iid, sc, st))
            lists.append(entries)
        if off != len(raw):
            raise RuntimeError(f"Embedded tips parse length mismatch: consumed={off}, total={len(raw)}")
        return lists[0], lists[1]

    bin_dir = decoded_apk_dir / "assets" / "bin" / "Data"
    all_bases = sorted(set(lbl_map.keys()) | set(du_map.keys()) | ({"sharedassets0.assets"} if (tips_loading or tips_battle) else set()))
    patched_files = 0
    patched_lbls = 0
    patched_dus = 0
    tips_patched_counts: tuple[int, int] | None = None

    for base in all_bases:
        single_p = bin_dir / base
        split_parts = sorted(bin_dir.glob(f"{base}.split*"), key=lambda p: int(p.suffix.replace(".split", "")))
        is_split = bool(split_parts)
        if is_split:
            raw_bytes = b"".join(p.read_bytes() for p in split_parts)
        elif single_p.exists():
            raw_bytes = single_p.read_bytes()
        else:
            print(f"  [EN-APK WARN] Missing bin/Data asset: {base}")
            continue

        env = UnityPy.load(raw_bytes)
        orig_obj_count = len(env.objects)
        l_edits = lbl_map.get(base, {})
        d_edits = du_map.get(base, {})
        file_changed = False

        for o in env.objects:
            if o.type.name != "MonoBehaviour":
                continue
            pid = o.path_id
            if base == "sharedassets0.assets" and pid == 18985 and (tips_loading or tips_battle):
                r = o.get_raw_data()
                if len(r) >= 40:
                    mname_ln = struct.unpack_from("<i", r, 28)[0]
                    if 0 < mname_ln <= 32 and 32 + mname_ln <= len(r) and r[32 : 32 + mname_ln] == b"tips":
                        loading_rows, battle_rows = parse_tips_raw(r)
                        header_end = 32 + ((mname_ln + 3) & ~3)
                        out_buf = bytearray(r[:header_end])
                        out_buf.extend(struct.pack("<i", len(loading_rows)))
                        l_rep = 0
                        for iid, sc, st in loading_rows:
                            rep = tips_loading.get(iid, {})
                            n_sc = rep.get("sContent", sc)
                            n_st = rep.get("sTitle", st)
                            if n_sc != sc or n_st != st:
                                l_rep += 1
                            out_buf.extend(struct.pack("<i", iid))
                            out_buf.extend(pack_lps(n_sc))
                            out_buf.extend(pack_lps(n_st))
                        out_buf.extend(struct.pack("<i", len(battle_rows)))
                        b_rep = 0
                        for iid, sc, st in battle_rows:
                            rep = tips_battle.get(iid, {})
                            n_sc = rep.get("sContent", sc)
                            n_st = rep.get("sTitle", st)
                            if n_sc != sc or n_st != st:
                                b_rep += 1
                            out_buf.extend(struct.pack("<i", iid))
                            out_buf.extend(pack_lps(n_sc))
                            out_buf.extend(pack_lps(n_st))
                        o.set_raw_data(bytes(out_buf))
                        tips_patched_counts = (l_rep, b_rep)
                        file_changed = True
                        continue
            if pid in l_edits:
                r = o.get_raw_data()
                if len(r) >= 212:
                    new_txt = l_edits[pid]
                    old_ln = struct.unpack_from("<i", r, 204)[0]
                    if 0 <= old_ln <= 4000 and 208 + old_ln <= len(r):
                        o.set_raw_data(patch_lps(r, 204, new_txt))
                        patched_lbls += 1
                        file_changed = True
            elif pid in d_edits:
                r = o.get_raw_data()
                du_strs = find_du_strs(r, 28)
                repls: list[tuple[int, str]] = []
                for si, new_txt in d_edits[pid].items():
                    if 0 <= si < len(du_strs):
                        repls.append((du_strs[si][0], new_txt))
                if repls:
                    # Apply from highest byte offset downward so earlier offsets stay valid
                    buf = r
                    for off, new_txt in sorted(repls, key=lambda x: -x[0]):
                        buf = patch_lps(buf, off, new_txt)
                        patched_dus += 1
                    o.set_raw_data(buf)
                    file_changed = True

        if not file_changed:
            continue

        saved = env.file.save()
        # Structural readback check
        chk_env = UnityPy.load(saved)
        if len(chk_env.objects) != orig_obj_count:
            raise RuntimeError(f"Object count changed in {base}: {orig_obj_count} -> {len(chk_env.objects)}")
        if base == "sharedassets0.assets" and tips_patched_counts is not None:
            tips_checked = False
            for co in chk_env.objects:
                if co.type.name == "MonoBehaviour" and co.path_id == 18985:
                    l_chk, b_chk = parse_tips_raw(co.get_raw_data())
                    l_cjk = [iid for iid, sc, st in l_chk if has_cjk_local(sc) or has_cjk_local(st)]
                    b_cjk = [iid for iid, sc, st in b_chk if has_cjk_local(sc) or has_cjk_local(st)]
                    if len(l_chk) != 39 or len(b_chk) != 3 or l_cjk or b_cjk:
                        raise RuntimeError(
                            f"Embedded tips readback verify failed: loading={len(l_chk)} (cjk={l_cjk[:3]}), battle={len(b_chk)} (cjk={b_cjk[:3]})"
                        )
                    tips_checked = True
                    break
            if not tips_checked:
                raise RuntimeError("Embedded tips pid=18985 missing after sharedassets0.assets save!")
            print(f"[EN-APK] Embedded cold-start tips (sharedassets0 pid=18985) patched OK: loading={tips_patched_counts[0]}/39, battle={tips_patched_counts[1]}/3 (0 CJK)")

        if is_split:
            for old_p in split_parts:
                old_p.unlink()
            for idx_chunk, start_off in enumerate(range(0, len(saved), SPLIT_CHUNK_SIZE)):
                (bin_dir / f"{base}.split{idx_chunk}").write_bytes(saved[start_off : start_off + SPLIT_CHUNK_SIZE])
        else:
            single_p.write_bytes(saved)
        patched_files += 1

    print(f"[EN-APK] assets/bin/Data patched OK: files={patched_files}, UILabels={patched_lbls}, DataUnitStrs={patched_dus}")


def build_patched_apk(og_apk: Path, out_apk: Path, keep_work: bool = False, lang: str = "jp", loc_csv: Path | None = None) -> None:
    ensure_all_tools(force=False)
    jdk_bin = find_jdk_bin()
    if jdk_bin is None:
        raise RuntimeError("JDK 17+ not found (set JAVA_HOME or install JDK).")
    java_exe = str(jdk_bin / "java.exe")
    zipalign = str(BUILD_TOOLS_DIR / "zipalign.exe")
    apksigner_jar = str(BUILD_TOOLS_DIR / "lib" / "apksigner.jar")
    ks_meta = json.loads(KEYSTORE_META.read_text(encoding="utf-8"))

    if WORK_DIR.exists():
        shutil.rmtree(WORK_DIR)
    WORK_DIR.mkdir(parents=True, exist_ok=True)

    decoded_apk_dir = WORK_DIR / "apk"
    helper_tmp_dir = WORK_DIR / "helper"
    unsigned_apk = WORK_DIR / "unsigned.apk"
    aligned_apk = WORK_DIR / "aligned.apk"

    try:
        print(f"[APK] Source: {og_apk} ({og_apk.stat().st_size:,} B)")
        helper_smali = compile_helper_smali(jdk_bin, helper_tmp_dir)

        run([java_exe, "-jar", str(APKTOOL_JAR), "d", "-r", "-f", str(og_apk), "-o", str(decoded_apk_dir)])

        dest_smali = decoded_apk_dir / "smali" / "com" / "aooffline" / "AoUrlRewriter.smali"
        dest_smali.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(helper_smali, dest_smali)

        patch_unity_web_request_smali(decoded_apk_dir / "smali" / "com" / "unity3d" / "player" / "UnityWebRequest.smali")
        patch_webview_plugin_smali(decoded_apk_dir / "smali" / "net" / "gree" / "unitywebview" / "CWebViewPlugin.smali")
        patch_unity_activity_smali(decoded_apk_dir / "smali" / "com" / "unity3d" / "player" / "UnityPlayerActivity.smali")

        # Binary-patch BOTH ABIs (ARM64 + ARMv7)
        print("[PATCH] Patching lib/arm64-v8a/libil2cpp.so...")
        apply_binary_patches(decoded_apk_dir / "lib" / "arm64-v8a" / "libil2cpp.so", ARM64_PATCHES, "arm64-v8a")
        print("[PATCH] Patching lib/armeabi-v7a/libil2cpp.so...")
        apply_binary_patches(decoded_apk_dir / "lib" / "armeabi-v7a" / "libil2cpp.so", ARMV7_PATCHES, "armeabi-v7a")

        # Optional EN full APK localization patch (global-metadata.dat + UILabel + DataUnit)
        if lang.lower() == "en":
            apply_en_apk_localization(decoded_apk_dir, loc_csv or DEFAULT_LOC_CSV)

        # Rebuild APK
        run([java_exe, "-jar", str(APKTOOL_JAR), "b", str(decoded_apk_dir), "-o", str(unsigned_apk)])

        # Align native libs on page boundary for Android 6-15 compatibility
        run([zipalign, "-p", "-f", "4", str(unsigned_apk), str(aligned_apk)])

        # Sign v1 + v2 + v3 (Android 6.0 through Android 15)
        out_apk.parent.mkdir(parents=True, exist_ok=True)
        if out_apk.exists():
            out_apk.unlink()
        run([
            java_exe, "-jar", apksigner_jar, "sign",
            "--ks", str(KEYSTORE_PATH),
            "--ks-key-alias", ks_meta["alias"],
            "--ks-pass", f"pass:{ks_meta['storePass']}",
            "--key-pass", f"pass:{ks_meta['keyPass']}",
            "--v1-signing-enabled", "true",
            "--v2-signing-enabled", "true",
            "--v3-signing-enabled", "true",
            "--v4-signing-enabled", "false",
            "--out", str(out_apk),
            str(aligned_apk),
        ])
        idsig_path = Path(str(out_apk) + ".idsig")
        if idsig_path.exists():
            idsig_path.unlink()

        # Verify signatures
        verify_out = subprocess.check_output(
            [java_exe, "-jar", apksigner_jar, "verify", "--verbose", "--print-certs", str(out_apk)],
            stderr=subprocess.STDOUT,
        ).decode("utf-8", errors="replace")
        print(verify_out)
        for check in [
            "Verified using v1 scheme (JAR signing): true",
            "Verified using v2 scheme (APK Signature Scheme v2): true",
            "Verified using v3 scheme (APK Signature Scheme v3): true",
        ]:
            if check not in verify_out:
                raise RuntimeError(f"Missing required signature verification line: {check}")

        sha = hashlib.sha256(out_apk.read_bytes()).hexdigest().upper()
        print(f"[APK OK] {out_apk} ({out_apk.stat().st_size:,} B, SHA-256={sha})")
    finally:
        if not keep_work and WORK_DIR.exists():
            shutil.rmtree(WORK_DIR, ignore_errors=True)


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--apk", default=None, help="Path to OG JP v3.15.3 APK")
    ap.add_argument("--lang", choices=("jp", "en"), default="jp", help="Target APK language (jp or en)")
    ap.add_argument("--loc-csv", type=Path, default=DEFAULT_LOC_CSV, help="Path to Localization.csv (used when --lang en)")
    ap.add_argument("--out", type=Path, default=None, help="Output patched APK path")
    ap.add_argument("--keep-work", action="store_true")
    args = ap.parse_args()

    out_path = args.out or (DEFAULT_OUT_APK_EN if args.lang == "en" else DEFAULT_OUT_APK)
    og_apk = resolve_og_apk_path(args.apk)
    build_patched_apk(og_apk, out_path, keep_work=args.keep_work, lang=args.lang, loc_csv=args.loc_csv)


if __name__ == "__main__":
    main()
