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
DEFAULT_OUT_APK = REPO_ROOT / "dist" / "AOPrivateServer_Release" / "client" / "AO_JP_v3.15.3_Offline.apk"
WORK_DIR = TOOLS_DIR / "apk_build_work"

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

    local_cfg = REPO_ROOT / "src" / "AOPrivateServer" / "appsettings.Local.json"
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

    helper_class = classes_dir / "com" / "aoprivate" / "AoUrlRewriter.class"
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

    smali_out = decoded_dir / "smali" / "com" / "aoprivate" / "AoUrlRewriter.smali"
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
        "    invoke-static {p3}, Lcom/aoprivate/AoUrlRewriter;->rewrite(Ljava/lang/String;)Ljava/lang/String;\n\n"
        "    move-result-object p3\n\n"
        "    invoke-static {p5}, Lcom/aoprivate/AoUrlRewriter;->rewrite(Ljava/lang/String;)Ljava/lang/String;\n\n"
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
        + "    invoke-static {p1}, Lcom/aoprivate/AoUrlRewriter;->rewrite(Ljava/lang/String;)Ljava/lang/String;\n\n"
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
        + "\n\n    invoke-static {p0}, Lcom/aoprivate/AoUrlRewriter;->init(Landroid/app/Activity;)V"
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


def build_patched_apk(og_apk: Path, out_apk: Path, keep_work: bool = False) -> None:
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

        dest_smali = decoded_apk_dir / "smali" / "com" / "aoprivate" / "AoUrlRewriter.smali"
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
            "--out", str(out_apk),
            str(aligned_apk),
        ])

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
    ap.add_argument("--out", type=Path, default=DEFAULT_OUT_APK, help="Output patched APK path")
    ap.add_argument("--keep-work", action="store_true")
    args = ap.parse_args()

    og_apk = resolve_og_apk_path(args.apk)
    build_patched_apk(og_apk, args.out, keep_work=args.keep_work)


if __name__ == "__main__":
    main()
