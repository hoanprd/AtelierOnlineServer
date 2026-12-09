#!/usr/bin/env python3
r"""
Patches (or restores) MuMu Player 12 on-disk ARM64 libil2cpp.so for jp.nhnpa.SJAO
to permanently disable Boehm GC unmap/remap mprotect() calls that crash under
MuMu's x86_64->ARM64 translator (libtcb.so).

Usage:
  python scripts/patch_mumu_libil2cpp.py --apply
  python scripts/patch_mumu_libil2cpp.py --restore
"""

from __future__ import annotations

import argparse
import hashlib
import struct
import subprocess
import zipfile
from pathlib import Path

DEFAULT_ADB = r"E:\Program Files\Netease\MuMuPlayer\nx_main\adb.exe"
DEFAULT_DEV = "127.0.0.1:16416"
DEFAULT_PKG = "jp.nhnpa.SJAO"
DEFAULT_APK = Path(r"E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk")
DEFAULT_SCRATCH_SO = Path(
    r"C:\Users\DELL\.gemini\antigravity\brain\a0c34c44-2b99-4d66-8777-bf42b2938bfa\scratch\libil2cpp_patched.so"
)
REMOTE_BACKUP = "/data/local/tmp/libil2cpp.so.orig"
REMOTE_STAGING = "/data/local/tmp/libil2cpp_patched.so"
EXPECTED_SIZE = 39247152

PATCHES = [
    (0x11FEA58, 0xA9BA6FFC, 0xD65F03C0, "GC_unmap_old -> RET"),
    (0x11FEB58, 0xA9BE4FF4, 0xD65F03C0, "GC_unmap -> RET"),
    (0x11FEBF4, 0xA9BE4FF4, 0xD65F03C0, "GC_remap -> RET"),
    (0x11FECBC, 0xA9BE4FF4, 0xD65F03C0, "GC_unmap_gap -> RET"),
    (0x120019C, 0x97FFFA2F, 0xD503201F, "bl GC_unmap_old -> NOP"),
    (0x24A5900, 6, 0, "GC_unmap_threshold (.data VA 0x24b5900) 6 -> 0"),
]


def adb_out(adb: str, dev: str, args: list[str]) -> str:
    return subprocess.check_output([adb, "-s", dev] + args).decode("utf-8", "replace").strip()


def adb_call(adb: str, dev: str, args: list[str]) -> None:
    subprocess.check_call([adb, "-s", dev] + args)


def find_remote_lib(adb: str, dev: str, pkg: str) -> str:
    cmd = f"su -c 'ls /data/app/*/{pkg}-*/lib/arm64/libil2cpp.so'"
    paths = [p.strip() for p in adb_out(adb, dev, ["shell", cmd]).splitlines() if p.strip().endswith("libil2cpp.so")]
    if len(paths) != 1:
        raise RuntimeError(f"Expected 1 remote libil2cpp.so for {pkg}, found: {paths}")
    return paths[0]


def build_patched_so(apk_path: Path, out_path: Path) -> str:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(apk_path) as z:
        buf = bytearray(z.read("lib/arm64-v8a/libil2cpp.so"))
    if len(buf) != EXPECTED_SIZE:
        raise RuntimeError(f"Unexpected libil2cpp.so size: {len(buf)} != {EXPECTED_SIZE}")

    for off, expected, patched, label in PATCHES:
        cur = struct.unpack_from("<I", buf, off)[0]
        if cur != expected:
            raise RuntimeError(f"Mismatch at 0x{off:x} ({label}): got 0x{cur:08x}, expected 0x{expected:08x}")
        struct.pack_into("<I", buf, off, patched)
        verify = struct.unpack_from("<I", buf, off)[0]
        print(f"  [PATCH] 0x{off:07x} ({label}): 0x{cur:08x} -> 0x{verify:08x}")

    out_path.write_bytes(buf)
    return hashlib.md5(buf).hexdigest()


def apply_patch(adb: str, dev: str, pkg: str, apk_path: Path, scratch_so: Path) -> None:
    adb_call(adb, dev, ["shell", f"am force-stop {pkg}"])
    remote_lib = find_remote_lib(adb, dev, pkg)
    lib_dir = remote_lib.rsplit("/", 1)[0]
    print(f"Target remote library: {remote_lib}")

    # Backup original once to /data/local/tmp/libil2cpp.so.orig (NEVER inside lib/arm64/)
    bak_check = adb_out(adb, dev, ["shell", f"su -c 'test -f {REMOTE_BACKUP} && echo EXISTS || echo MISSING'"])
    if bak_check != "EXISTS":
        adb_call(adb, dev, ["shell", f"su -c 'cp {remote_lib} {REMOTE_BACKUP}'"])
        print(f"Backed up original libil2cpp.so -> {REMOTE_BACKUP}")
    else:
        print(f"Backup already exists at {REMOTE_BACKUP}")

    local_md5 = build_patched_so(apk_path, scratch_so)
    print(f"Built patched .so ({scratch_so.stat().st_size:,} B, md5={local_md5}) -> {scratch_so}")

    adb_call(adb, dev, ["push", str(scratch_so), REMOTE_STAGING])
    adb_call(
        adb,
        dev,
        [
            "shell",
            f"su -c 'cp {REMOTE_STAGING} {remote_lib}; chown system:system {remote_lib}; chmod 755 {remote_lib}; chcon u:object_r:apk_data_file:s0 {remote_lib}; rm -f {REMOTE_STAGING}'",
        ],
    )

    remote_stat = adb_out(adb, dev, ["shell", f"su -c 'ls -laZ {lib_dir}; md5sum {remote_lib}'"])
    print("Remote verification:\n" + remote_stat)
    if local_md5 not in remote_stat:
        raise RuntimeError(f"Remote md5sum does not match {local_md5}!")
    if f" {EXPECTED_SIZE} " not in remote_stat:
        raise RuntimeError(f"Remote file size {EXPECTED_SIZE} not found in ls -laZ output!")


def restore_patch(adb: str, dev: str, pkg: str) -> None:
    adb_call(adb, dev, ["shell", f"am force-stop {pkg}"])
    remote_lib = find_remote_lib(adb, dev, pkg)
    bak_check = adb_out(adb, dev, ["shell", f"su -c 'test -f {REMOTE_BACKUP} && echo EXISTS || echo MISSING'"])
    if bak_check != "EXISTS":
        raise RuntimeError(f"Original backup not found at {REMOTE_BACKUP}")
    adb_call(
        adb,
        dev,
        [
            "shell",
            f"su -c 'cp {REMOTE_BACKUP} {remote_lib}; chown system:system {remote_lib}; chmod 755 {remote_lib}; chcon u:object_r:apk_data_file:s0 {remote_lib}'",
        ],
    )
    print("Restored original libil2cpp.so:\n" + adb_out(adb, dev, ["shell", f"su -c 'ls -laZ {remote_lib}; md5sum {remote_lib}'"]))


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--adb", default=DEFAULT_ADB)
    ap.add_argument("--dev", default=DEFAULT_DEV)
    ap.add_argument("--pkg", default=DEFAULT_PKG)
    ap.add_argument("--apk", type=Path, default=DEFAULT_APK)
    ap.add_argument("--scratch-so", type=Path, default=DEFAULT_SCRATCH_SO)
    mode = ap.add_mutually_exclusive_group(required=True)
    mode.add_argument("--apply", action="store_true")
    mode.add_argument("--restore", action="store_true")
    args = ap.parse_args()

    if args.apply:
        apply_patch(args.adb, args.dev, args.pkg, args.apk, args.scratch_so)
    else:
        restore_patch(args.adb, args.dev, args.pkg)


if __name__ == "__main__":
    main()
