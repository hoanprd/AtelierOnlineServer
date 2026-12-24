#!/usr/bin/env python3
"""
Downloads official Android packaging tools once into gitignored tools/release_tools/:
  - Google Android platform-tools (adb.exe, AdbWinApi.dll, AdbWinUsbApi.dll)
  - Google Android build-tools (zipalign.exe, apksigner.bat/jar, d8.bat/jar)
  - Apktool (latest official release jar from GitHub iBotPeaches/Apktool)
  - Generates local signing keystore (ao_private.keystore + keystore.json)

Zero hardcoded machine drive paths — resolves repo root relative to this script.
"""

from __future__ import annotations

import io
import json
import os
import secrets
import shutil
import subprocess
import sys
import urllib.request
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
TOOLS_DIR = REPO_ROOT / "tools" / "release_tools"
PLATFORM_TOOLS_DIR = TOOLS_DIR / "platform-tools"
BUILD_TOOLS_DIR = TOOLS_DIR / "build-tools"
APKTOOL_JAR = TOOLS_DIR / "apktool.jar"
KEYSTORE_PATH = TOOLS_DIR / "ao_private.keystore"
KEYSTORE_META = TOOLS_DIR / "keystore.json"

PLATFORM_TOOLS_URL = "https://dl.google.com/android/repository/platform-tools-latest-windows.zip"
GOOGLE_REPO_XML_URL = "https://dl.google.com/android/repository/repository2-3.xml"
APKTOOL_RELEASES_API = "https://api.github.com/repos/iBotPeaches/Apktool/releases/latest"


def download_bytes(url: str, label: str) -> bytes:
    print(f"[TOOLS] Downloading {label}: {url}", flush=True)
    req = urllib.request.Request(url, headers={"User-Agent": "AOPrivateServer-Packager/1.0"})
    with urllib.request.urlopen(req, timeout=180) as resp:
        data = resp.read()
    print(f"[TOOLS] Downloaded {label}: {len(data) / (1024 * 1024):.2f} MB", flush=True)
    return data


def find_jdk_bin() -> Path | None:
    env_jh = os.environ.get("JAVA_HOME")
    if env_jh:
        p = Path(env_jh) / "bin"
        if (p / "javac.exe").exists() and (p / "keytool.exe").exists():
            return p
    java_root = Path(r"C:\Program Files\Java")
    if java_root.exists():
        for cand in sorted(java_root.glob("jdk-*"), reverse=True):
            p = cand / "bin"
            if (p / "javac.exe").exists() and (p / "keytool.exe").exists():
                return p
    adoptium = Path(r"C:\Program Files\Eclipse Adoptium")
    if adoptium.exists():
        for cand in sorted(adoptium.glob("jdk-*"), reverse=True):
            p = cand / "bin"
            if (p / "javac.exe").exists() and (p / "keytool.exe").exists():
                return p
    return None


def setup_platform_tools(force: bool = False) -> None:
    if not force and (PLATFORM_TOOLS_DIR / "adb.exe").exists() and (PLATFORM_TOOLS_DIR / "AdbWinApi.dll").exists():
        print(f"[TOOLS] platform-tools already ready at {PLATFORM_TOOLS_DIR}")
        return
    data = download_bytes(PLATFORM_TOOLS_URL, "Google platform-tools")
    if PLATFORM_TOOLS_DIR.exists():
        shutil.rmtree(PLATFORM_TOOLS_DIR)
    PLATFORM_TOOLS_DIR.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(io.BytesIO(data)) as zf:
        for info in zf.infolist():
            if info.is_dir():
                continue
            rel = info.filename
            if rel.startswith("platform-tools/"):
                rel = rel[len("platform-tools/"):]
            if not rel:
                continue
            dest = PLATFORM_TOOLS_DIR / rel
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(zf.read(info))
    print(f"[TOOLS] Extracted platform-tools -> {PLATFORM_TOOLS_DIR}")


def resolve_latest_build_tools_url() -> tuple[str, str]:
    xml_bytes = download_bytes(GOOGLE_REPO_XML_URL, "Google Android repository2-3.xml")
    root = ET.fromstring(xml_bytes)
    candidates: list[tuple[tuple[int, int, int], str, str]] = []
    for pkg in root.findall(".//remotePackage"):
        path = pkg.attrib.get("path", "")
        if not path.startswith("build-tools;"):
            continue
        ver_str = path.split(";", 1)[1]
        if "-rc" in ver_str or "alpha" in ver_str or "beta" in ver_str:
            continue
        parts = ver_str.split(".")
        if len(parts) != 3 or not all(p.isdigit() for p in parts):
            continue
        ver_tuple = (int(parts[0]), int(parts[1]), int(parts[2]))
        if ver_tuple[0] > 35:
            continue
        for arch in pkg.findall(".//archive"):
            host_os = arch.findtext("host-os")
            if host_os != "windows":
                continue
            url = arch.findtext("./complete/url")
            if url:
                full_url = url if url.startswith("http") else f"https://dl.google.com/android/repository/{url}"
                candidates.append((ver_tuple, ver_str, full_url))
    if not candidates:
        raise RuntimeError("Could not find Windows build-tools archive in Google repository2-3.xml")
    candidates.sort(key=lambda x: x[0], reverse=True)
    _, ver_str, full_url = candidates[0]
    return ver_str, full_url


def setup_build_tools(force: bool = False) -> None:
    if (
        not force
        and (BUILD_TOOLS_DIR / "zipalign.exe").exists()
        and (BUILD_TOOLS_DIR / "lib" / "apksigner.jar").exists()
        and (BUILD_TOOLS_DIR / "lib" / "d8.jar").exists()
    ):
        print(f"[TOOLS] build-tools already ready at {BUILD_TOOLS_DIR}")
        return
    ver_str, url = resolve_latest_build_tools_url()
    data = download_bytes(url, f"Google build-tools {ver_str}")
    if BUILD_TOOLS_DIR.exists():
        shutil.rmtree(BUILD_TOOLS_DIR)
    BUILD_TOOLS_DIR.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(io.BytesIO(data)) as zf:
        for info in zf.infolist():
            if info.is_dir():
                continue
            parts = info.filename.split("/", 1)
            rel = parts[1] if len(parts) == 2 else info.filename
            if not rel:
                continue
            dest = BUILD_TOOLS_DIR / rel
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(zf.read(info))
    print(f"[TOOLS] Extracted build-tools {ver_str} -> {BUILD_TOOLS_DIR}")


def setup_apktool(force: bool = False) -> None:
    if not force and APKTOOL_JAR.exists() and APKTOOL_JAR.stat().st_size > 5_000_000:
        print(f"[TOOLS] apktool.jar already ready at {APKTOOL_JAR}")
        return
    req = urllib.request.Request(APKTOOL_RELEASES_API, headers={"User-Agent": "AOPrivateServer-Packager/1.0"})
    with urllib.request.urlopen(req, timeout=60) as resp:
        meta = json.loads(resp.read().decode("utf-8"))
    asset_url = None
    asset_name = None
    for a in meta.get("assets", []):
        name = a.get("name", "")
        if name.startswith("apktool_") and name.endswith(".jar"):
            asset_url = a.get("browser_download_url")
            asset_name = name
            break
    if not asset_url:
        raise RuntimeError("Could not find apktool_*.jar in latest GitHub release")
    data = download_bytes(asset_url, f"Apktool ({asset_name})")
    TOOLS_DIR.mkdir(parents=True, exist_ok=True)
    APKTOOL_JAR.write_bytes(data)
    print(f"[TOOLS] Saved {asset_name} -> {APKTOOL_JAR}")


def setup_keystore() -> None:
    if KEYSTORE_PATH.exists() and KEYSTORE_META.exists():
        print(f"[TOOLS] Keystore already ready at {KEYSTORE_PATH}")
        return
    jdk_bin = find_jdk_bin()
    if jdk_bin is None:
        raise RuntimeError("JDK with keytool.exe/javac.exe not found (install JDK 17+ or set JAVA_HOME)")
    keytool = jdk_bin / "keytool.exe"
    pw = secrets.token_hex(12)
    alias = "aoprivate"
    TOOLS_DIR.mkdir(parents=True, exist_ok=True)
    if KEYSTORE_PATH.exists():
        KEYSTORE_PATH.unlink()
    cmd = [
        str(keytool),
        "-genkeypair",
        "-v",
        "-keystore", str(KEYSTORE_PATH),
        "-storetype", "PKCS12",
        "-alias", alias,
        "-keyalg", "RSA",
        "-keysize", "2048",
        "-validity", "10000",
        "-storepass", pw,
        "-keypass", pw,
        "-dname", "CN=AOPrivateServer, O=LocalOffline, C=JP",
    ]
    subprocess.check_call(cmd)
    KEYSTORE_META.write_text(
        json.dumps({"alias": alias, "storePass": pw, "keyPass": pw}, indent=2),
        encoding="utf-8",
    )
    print(f"[TOOLS] Generated signing keystore -> {KEYSTORE_PATH}")


def ensure_all_tools(force: bool = False) -> None:
    TOOLS_DIR.mkdir(parents=True, exist_ok=True)
    setup_platform_tools(force=force)
    setup_build_tools(force=force)
    setup_apktool(force=force)
    setup_keystore()
    print("[TOOLS] All release packaging tools are ready!")


if __name__ == "__main__":
    ensure_all_tools(force="--force" in sys.argv)
