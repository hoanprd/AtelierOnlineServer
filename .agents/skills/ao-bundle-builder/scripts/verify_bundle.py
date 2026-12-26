#!/usr/bin/env python3
"""
UnityPy structural assertion & manifest verification tool for AOPrivateServer CustomBundles.

Usage:
  verify_bundle.py --manifest                  # Verify every entry in custom_manifest.json (exists, size, md5)
  verify_bundle.py --check-known               # Structural assertions on key custom bundles (00_field_title, fx_aura_0001, spawnlist_99, maparea_99)
  verify_bundle.py --bundle <path_or_vl_key>   # Inspect CAB, m_Container, preloadSize, and primary objects of one bundle
"""

from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import UnityPy

ROOT_DIR = Path(__file__).resolve().parents[4]
CUSTOM_DIR = ROOT_DIR / "CustomBundles"
MANIFEST_PATH = CUSTOM_DIR / "custom_manifest.json"


def md5_bytes(data: bytes) -> str:
    return hashlib.md5(data).hexdigest()


def resolve_bundle_path(spec: str, manifest_entries: dict[str, dict]) -> Path:
    p = Path(spec)
    if p.exists():
        return p
    norm = spec.strip().lower().removesuffix(".dat")
    for k, v in manifest_entries.items():
        if k.lower() == norm:
            cand = CUSTOM_DIR / v["md5File"]
            if cand.exists():
                return cand
    rel_dat = f"{norm}.dat" if not spec.lower().endswith(".dat") else spec.lower()
    cand2 = CUSTOM_DIR / md5_bytes(rel_dat.encode("utf-8"))
    if cand2.exists():
        return cand2
    raise FileNotFoundError(f"Bundle not found for spec: {spec}")


def check_manifest() -> tuple[int, dict[str, dict]]:
    if not MANIFEST_PATH.exists():
        print(f"[FAIL] Missing manifest: {MANIFEST_PATH}", file=sys.stderr)
        return 1, {}
    data = json.loads(MANIFEST_PATH.read_text(encoding="utf-8-sig"))
    entries = data.get("entries", {})
    missing = 0
    bad_size = 0
    bad_hash = 0

    for rel_path, meta in entries.items():
        fpath = CUSTOM_DIR / meta["md5File"]
        if not fpath.exists():
            missing += 1
            if missing <= 10:
                print(f"  [MISS] {rel_path} -> {meta['md5File']}")
            continue
        raw = fpath.read_bytes()
        if len(raw) != meta["size"]:
            bad_size += 1
            if bad_size <= 10:
                print(f"  [SIZE] {rel_path}: expected {meta['size']}, got {len(raw)}")
        actual_hash = md5_bytes(raw)
        if actual_hash != meta["contentHash"]:
            bad_hash += 1
            if bad_hash <= 10:
                print(f"  [HASH] {rel_path}: expected {meta['contentHash']}, got {actual_hash}")

    ok = missing == 0 and bad_size == 0 and bad_hash == 0
    tag = "PASS" if ok else "FAIL"
    print(f"[{tag}] Manifest audit: entries={len(entries)}, missing={missing}, bad_size={bad_size}, bad_hash={bad_hash}")
    return (0 if ok else 1), entries


def inspect_bundle(path: Path) -> None:
    env = UnityPy.load(path.read_bytes())
    cabs = list(env.file.files.keys())
    print(f"Bundle: {path.name} ({path.stat().st_size:,} B), files={cabs}")
    for obj in env.objects:
        if obj.type.name == "AssetBundle":
            ab = obj.read_typetree()
            containers = [(pair[0], pair[1].get("preloadSize"), pair[1].get("asset", {}).get("m_PathID")) for pair in ab.get("m_Container", [])]
            print(f"  AssetBundle m_Name={ab.get('m_Name')}, preloadTable={len(ab.get('m_PreloadTable', []))}, containers={containers}")
        elif obj.type.name == "GameObject":
            g = obj.read_typetree()
            print(f"  GO[{obj.path_id}] name={g.get('m_Name')!r}, active={g.get('m_IsActive')}")
        elif obj.type.name == "ParticleSystem":
            ps = obj.read_typetree()
            im = ps.get("InitialModule", {})
            em = ps.get("EmissionModule", {})
            print(
                f"  PS[{obj.path_id}] emEnabled={em.get('enabled')} "
                f"startSize={im.get('startSize', {}).get('scalar'):.3f} "
                f"radius={ps.get('ShapeModule', {}).get('radius', {}).get('value')}"
            )


def check_known(entries: dict[str, dict]) -> int:
    fails = 0

    def assert_ok(label: bool, msg: str) -> None:
        nonlocal fails
        if label:
            print(f"[PASS] {msg}")
        else:
            fails += 1
            print(f"[FAIL] {msg}")

    # 1) 00_Field_Title structural verification
    try:
        p_ft = resolve_bundle_path("Game/UI/MapArea/UI_Field_Title/00_field_title", entries)
        env = UnityPy.load(p_ft.read_bytes())
        ab = next(o.read_typetree() for o in env.objects if o.type.name == "AssetBundle")
        containers = [pair[0] for pair in ab.get("m_Container", [])]
        assert_ok(
            any("00_field_title.prefab" in c for c in containers),
            f"00_Field_Title m_Container points to 00_field_title.prefab ({containers})",
        )
        preload_sizes = [pair[1].get("preloadSize", 0) for pair in ab.get("m_Container", [])]
        assert_ok(all(ps >= 110 for ps in preload_sizes), f"00_Field_Title preloadSize >= 110 ({preload_sizes})")

        objs = {o.path_id: o for o in env.objects}
        go_base_dark = objs.get(8750779502426219981)
        if go_base_dark is not None:
            g_bd = go_base_dark.read_typetree()
            assert_ok(g_bd.get("m_IsActive") is False, f"00_Field_Title GO_TEXT_BASE_DARK inactive (m_IsActive={g_bd.get('m_IsActive')})")
        else:
            assert_ok(False, "00_Field_Title missing GO_TEXT_BASE_DARK PathID 8750779502426219981")

        sp_names = [
            o.read_typetree().get("mSpriteName")
            for o in env.objects
            if o.type.name == "MonoBehaviour" and "mSpriteName" in o.read_typetree()
        ]
        assert_ok("Field_Tex_05" in sp_names and "Field_Tex_03" in sp_names, f"00_Field_Title UISprites include Field_Tex_03 & Field_Tex_05 ({sp_names})")
    except Exception as ex:
        fails += 1
        print(f"[FAIL] 00_Field_Title exception: {ex}")

    # 1b) 03/06/07_Field_Title JP localization & layer regression verification
    ft_checks = [
        ("03", "アーテリア", "黒き鉱脈", False),
        ("06", "フラーレス", "金の木漏れ日", True),
        ("07", "カヌス", "灰の絶佳", False),
    ]
    forbidden_texts = ("オルビュース", "白き芽吹きの地", "はくれんりょう", "Ateria", "The Black Lodes", "Land of")
    for xx, expected_name, expected_sub, forbid_06_hide in ft_checks:
        rel_ft = f"Game/UI/MapArea/UI_Field_Title/{xx}_field_title"
        try:
            p_ft = resolve_bundle_path(rel_ft, entries)
            env = UnityPy.load(p_ft.read_bytes())
            ab = next(o.read_typetree() for o in env.objects if o.type.name == "AssetBundle")
            containers = [pair[0] for pair in ab.get("m_Container", [])]
            assert_ok(
                any(f"{xx}_field_title.prefab" in c for c in containers),
                f"{xx}_Field_Title m_Container valid ({containers})",
            )

            fonts = [o.read_typetree() for o in env.objects if o.type.name == "Font"]
            chiaro_ok = any(
                f.get("m_FontNames") == ["FOT-Chiaro Std"] and len(f.get("m_FontData", b"")) > 1_000_000
                for f in fonts
            )
            assert_ok(chiaro_ok, f"{xx}_Field_Title embeds JP FOT-Chiaro Std font (>1MB)")

            gos = {o.path_id: o.read_typetree() for o in env.objects if o.type.name == "GameObject"}
            tfs = {o.path_id: o.read_typetree() for o in env.objects if o.type.name == "Transform"}
            go_to_tf = {t["m_GameObject"]["m_PathID"]: pid for pid, t in tfs.items()}

            def is_hier_active(gpid: int) -> bool:
                cur = gpid
                seen = set()
                while cur and cur in gos and cur not in seen:
                    seen.add(cur)
                    if not gos[cur].get("m_IsActive", True):
                        return False
                    tf_pid = go_to_tf.get(cur, 0)
                    parent_tf = tfs.get(tf_pid, {}).get("m_Father", {}).get("m_PathID", 0)
                    cur = tfs.get(parent_tf, {}).get("m_GameObject", {}).get("m_PathID", 0)
                return True

            active_texts = []
            for o in env.objects:
                if o.type.name == "MonoBehaviour":
                    t = o.read_typetree()
                    if "mText" in t:
                        gpid = t.get("m_GameObject", {}).get("m_PathID", 0)
                        if is_hier_active(gpid) and t["mText"].strip():
                            active_texts.append((gos.get(gpid, {}).get("m_Name", "?"), t["mText"]))
            active_texts.sort(key=lambda kv: kv[0])
            title_joined = "".join(txt for name, txt in active_texts if name.startswith("Txt_"))
            sub_joined = "".join(txt for name, txt in active_texts if "Title02" in name)
            all_joined = "".join(txt for _, txt in active_texts)
            has_expected = title_joined == expected_name and sub_joined == expected_sub
            leaks = [ft for ft in forbidden_texts if ft in all_joined]
            assert_ok(
                has_expected and not leaks,
                f"{xx}_Field_Title JP labels={active_texts} (title={title_joined!r}, sub={sub_joined!r}, leaks={leaks})",
            )

            if forbid_06_hide:
                clip = next(
                    (
                        o.read_typetree()
                        for o in env.objects
                        if o.type.name == "AnimationClip" and o.read_typetree().get("m_Name") == "01_Field_Title"
                    ),
                    {},
                )
                bad_curves = [
                    c for c in clip.get("m_FloatCurves", [])
                    if c.get("path") == "06_Field_Tex/Field_Tex_01" and c.get("attribute") == "m_IsActive"
                ]
                assert_ok(not bad_curves, f"06_Field_Title has no 06_Field_Tex/Field_Tex_01 m_IsActive=0 curve (got {len(bad_curves)})")
        except Exception as ex:
            fails += 1
            print(f"[FAIL] {xx}_Field_Title exception: {ex}")

    # 2) fx_aura_0001 structural & anti-blowout gradient check
    try:
        p_fx = resolve_bundle_path("Effect/Particle/fx_aura_0001", entries)
        env = UnityPy.load(p_fx.read_bytes())
        ab = next(o.read_typetree() for o in env.objects if o.type.name == "AssetBundle")
        containers = [pair[0] for pair in ab.get("m_Container", [])]
        assert_ok(any("fx_aura_0001.prefab" in c for c in containers), f"fx_aura_0001 m_Container valid ({containers})")

        active_ps = 0
        green_capped = True
        max_scalar = 0.0
        for o in env.objects:
            if o.type.name == "ParticleSystem":
                ps = o.read_typetree()
                if not ps.get("EmissionModule", {}).get("enabled", False):
                    continue
                active_ps += 1
                max_scalar = max(max_scalar, float(ps["InitialModule"]["startSize"].get("scalar", 0.0)))
                grad = ps["ColorModule"]["gradient"]["maxGradient"]
                for key in ("key0", "key1", "key2"):
                    if float(grad[key]["g"]) > 0.101:
                        green_capped = False
        assert_ok(active_ps == 3, f"fx_aura_0001 has 3 active child ParticleSystems (got {active_ps})")
        assert_ok(green_capped and max_scalar <= 1.25, f"fx_aura_0001 green <= 0.10 & bounded startSize ({max_scalar:.3f})")
    except Exception as ex:
        fails += 1
        print(f"[FAIL] fx_aura_0001 exception: {ex}")

    # 3) Area 99 SpawnList & MapArea sanity
    for rel in ("Game/Field/MapArea/Data/spawnlist_99_001", "Scene/MapArea/maparea_99_001"):
        try:
            p = resolve_bundle_path(rel, entries)
            env = UnityPy.load(p.read_bytes())
            assert_ok(len(env.objects) > 0, f"{rel} loads cleanly via UnityPy ({p.stat().st_size:,} B)")
        except Exception as ex:
            fails += 1
            print(f"[FAIL] {rel} exception: {ex}")

    return 0 if fails == 0 else 1


def main() -> int:
    ap = argparse.ArgumentParser(description="Verify AOPrivateServer CustomBundles via UnityPy")
    ap.add_argument("--manifest", action="store_true", help="Verify every file/size/md5 in CustomBundles/custom_manifest.json")
    ap.add_argument("--check-known", action="store_true", help="Run structural regression assertions on key custom bundles")
    ap.add_argument("--bundle", type=str, default=None, help="Inspect a specific bundle path or virtual asset path")
    args = ap.parse_args()

    if not (args.manifest or args.check_known or args.bundle):
        ap.print_help()
        return 2

    rc = 0
    entries: dict[str, dict] = {}
    if MANIFEST_PATH.exists():
        entries = json.loads(MANIFEST_PATH.read_text(encoding="utf-8-sig")).get("entries", {})

    if args.manifest:
        mrc, entries = check_manifest()
        rc |= mrc
    if args.check_known:
        rc |= check_known(entries)
    if args.bundle:
        p = resolve_bundle_path(args.bundle, entries)
        inspect_bundle(p)

    return rc


if __name__ == "__main__":
    raise SystemExit(main())
