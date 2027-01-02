#!/usr/bin/env python3
"""
UnityPy structural assertion & manifest verification tool for AOPrivateServer CustomBundles.

Usage:
  verify_bundle.py --manifest                  # Verify every entry in custom_manifest.json (exists, size, md5)
  verify_bundle.py --check-known               # Structural assertions on key custom bundles (incl. Art & Tech-Art checks)
  verify_bundle.py --check-art                 # Art asset & gm_icons.zip assertions (Icon/*, Banner/*, ADV_Still, chara_icon)
  verify_bundle.py --check-tech-art            # Tech-Art assertions (FX, Mirror 106/107, non-audio CAB/ABName/Shader/unity_version)
  verify_bundle.py --bundle <path_or_vl_key>   # Inspect CAB, m_Container, preloadSize, and primary objects of one bundle
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import io
import json
import sys
import time
import zipfile
from pathlib import Path

from PIL import Image, ImageChops, ImageStat
import UnityPy

ROOT_DIR = Path(__file__).resolve().parents[4]
CUSTOM_DIR = ROOT_DIR / "CustomBundles"
MANIFEST_PATH = CUSTOM_DIR / "custom_manifest.json"
ICON_OVERRIDES_PATH = ROOT_DIR / "config" / "gm" / "icon_overrides.json"
GM_ICONS_ZIP_PATH = ROOT_DIR / "config" / "gm" / "gm_icons.zip"
EN_BANNERS_DIR = ROOT_DIR / "localization" / "compiled" / "banners" / "en"
EVENT_SCHEDULE_CSV = ROOT_DIR / "config" / "table" / "EventSchedule.csv"

NULL_SHADER_ALLOWLIST = frozenset({"AltMat_AreaChanger_AsyncReq"})

SCRIPTS_DIR = ROOT_DIR / "scripts"
if str(SCRIPTS_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPTS_DIR))
import _ao_paths  # noqa: E402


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

    # 4) Static UI Art checks (DEBT-006, prd-online-artist)
    fails += check_art(entries)

    # 5) Tech-Art / FX / Mirror / Shader checks (DEBT-002/003/006, prd-online-tech-artist)
    fails += check_tech_art(entries)

    return 0 if fails == 0 else 1


def _assert_fx_bundle(
    entries: dict[str, dict],
    rel_key: str,
    root_stem: str,
    assert_ok,
    *,
    expect_active_ps: int | None = None,
    check_additive_green_cap: bool = False,
    max_start_size: float | None = None,
) -> None:
    p = resolve_bundle_path(rel_key, entries)
    env = UnityPy.load(p.read_bytes())
    lower_dat = f"{rel_key.lower()}.dat"
    exp_cab = f"CAB-{md5_bytes(lower_dat.encode('utf-8'))}"
    fkeys = list(env.file.files.keys())
    assert_ok(exp_cab in fkeys and len(fkeys) == 1, f"{rel_key} CAB == {exp_cab} (got {fkeys})")

    ab = next((o.read_typetree() for o in env.objects if o.type.name == "AssetBundle"), None)
    assert_ok(
        ab is not None and ab.get("m_Name") == lower_dat and ab.get("m_AssetBundleName") == lower_dat,
        f"{rel_key} m_Name & m_AssetBundleName == {lower_dat}",
    )
    containers = [pair[0] for pair in (ab or {}).get("m_Container", [])]
    assert_ok(
        any(f"{root_stem.lower()}.prefab" in c.lower() for c in containers),
        f"{rel_key} m_Container includes {root_stem.lower()}.prefab ({containers})",
    )

    shader_names: dict[int, str] = {}
    mat_shader_pids: dict[int, int] = {}
    go_mat_pids: dict[int, list[int]] = {}
    null_mats: list[str] = []
    for o in env.objects:
        t = o.type.name
        if t == "Shader":
            st = o.read_typetree()
            shader_names[o.path_id] = st.get("m_ParsedForm", {}).get("m_Name") or st.get("m_Name") or ""
        elif t == "Material":
            mt = o.read_typetree()
            sh = mt.get("m_Shader", {})
            if sh.get("m_FileID", 0) == 0 and sh.get("m_PathID", 0) == 0:
                null_mats.append(mt.get("m_Name", "<unnamed>"))
            mat_shader_pids[o.path_id] = int(sh.get("m_PathID", 0))
        elif t == "ParticleSystemRenderer":
            rt = o.read_typetree()
            go_mat_pids[int(rt.get("m_GameObject", {}).get("m_PathID", 0))] = [
                int(m.get("m_PathID", 0)) for m in rt.get("m_Materials", [])
            ]
    assert_ok(not null_mats, f"{rel_key} all Materials have non-null m_Shader (null={null_mats})")

    go_is_additive = {
        gpid: any("additive" in shader_names.get(mat_shader_pids.get(mpid, 0), "").lower() for mpid in mpids)
        for gpid, mpids in go_mat_pids.items()
    }

    active_ps = 0
    max_scalar = 0.0
    additive_checked = 0
    bad_green: list[tuple[int, int, float]] = []
    for o in env.objects:
        if o.type.name != "ParticleSystem":
            continue
        ps = o.read_typetree()
        if not ps.get("EmissionModule", {}).get("enabled", False):
            continue
        active_ps += 1
        max_scalar = max(max_scalar, float(ps["InitialModule"]["startSize"].get("scalar", 0.0)))
        if check_additive_green_cap:
            gpid = int(ps.get("m_GameObject", {}).get("m_PathID", 0))
            if go_is_additive.get(gpid, False):
                additive_checked += 1
                grad = ps["ColorModule"]["gradient"]["maxGradient"]
                for kidx in range(grad.get("m_NumColorKeys", 0)):
                    kname = f"key{kidx}"
                    if kname in grad:
                        gval = float(grad[kname]["g"])
                        if gval > 0.101:
                            bad_green.append((gpid, kidx, gval))

    if expect_active_ps is not None:
        assert_ok(active_ps == expect_active_ps, f"{rel_key} active ParticleSystems == {expect_active_ps} (got {active_ps})")
    else:
        assert_ok(active_ps > 0, f"{rel_key} has active ParticleSystems (got {active_ps})")
    if max_start_size is not None:
        assert_ok(max_scalar <= max_start_size, f"{rel_key} startSize {max_scalar:.3f} <= {max_start_size:.2f}")
    if check_additive_green_cap:
        assert_ok(
            additive_checked > 0 and not bad_green,
            f"{rel_key} Additive color keys G <= 0.101 (additive_ps={additive_checked}, bad={bad_green})",
        )


def check_tech_art(entries: dict[str, dict]) -> int:
    fails = 0
    t0 = time.perf_counter()

    def assert_ok(cond: bool, msg: str) -> None:
        nonlocal fails
        if cond:
            print(f"[PASS] {msg}")
        else:
            fails += 1
            print(f"[FAIL] {msg}")

    # A) Non-audio manifest-wide audit (CAB/BuildPlayer uniqueness, m_AssetBundleName, m_Shader, unity_version)
    seen_internal_keys: dict[str, str] = {}
    collisions: list[tuple[str, str, str]] = []
    ab_issues: list[tuple[str, str, str]] = []
    null_shader_errors: list[tuple[str, str]] = []
    allowlisted_null_hits: list[tuple[str, str]] = []
    uv_counts: dict[str, int] = {}
    mixed_uv_bundles: list[tuple[str, list[str]]] = []
    scanned = 0

    for rel_key, meta in sorted(entries.items()):
        kl = rel_key.lower()
        if kl.startswith(("sound/", "adv/", "icon/")):
            continue
        p = CUSTOM_DIR / meta["md5File"]
        if not p.is_file():
            continue
        scanned += 1
        env = UnityPy.load(p.read_bytes())
        bundle_uvs: set[str] = set()
        for fk, fo in env.file.files.items():
            fk_low = fk.lower()
            prev = seen_internal_keys.get(fk_low)
            if prev is not None and prev != rel_key:
                collisions.append((fk, prev, rel_key))
            else:
                seen_internal_keys[fk_low] = rel_key
            bundle_uvs.add(getattr(fo, "unity_version", "?"))
        if len(bundle_uvs) == 1:
            uv = next(iter(bundle_uvs))
            uv_counts[uv] = uv_counts.get(uv, 0) + 1
        else:
            uv_key = "+".join(sorted(bundle_uvs))
            uv_counts[uv_key] = uv_counts.get(uv_key, 0) + 1
            mixed_uv_bundles.append((rel_key, sorted(bundle_uvs)))

        lower_dat = f"{kl}.dat"
        is_scene = kl.startswith("scene/maparea/")
        for o in env.objects:
            if o.type.name == "AssetBundle":
                ab = o.read_typetree()
                m_name = ab.get("m_Name", "")
                m_abname = ab.get("m_AssetBundleName", "")
                if is_scene:
                    if m_name != lower_dat or m_abname not in ("", lower_dat):
                        ab_issues.append((rel_key, m_name, m_abname))
                else:
                    if not m_abname or m_name != lower_dat or m_abname != lower_dat:
                        ab_issues.append((rel_key, m_name, m_abname))
            elif o.type.name == "Material":
                mt = o.read_typetree()
                sh = mt.get("m_Shader", {})
                if sh.get("m_FileID", 0) == 0 and sh.get("m_PathID", 0) == 0:
                    mat_name = mt.get("m_Name", "<unnamed>")
                    if mat_name in NULL_SHADER_ALLOWLIST:
                        allowlisted_null_hits.append((rel_key, mat_name))
                    else:
                        null_shader_errors.append((rel_key, mat_name))

    elapsed = time.perf_counter() - t0
    assert_ok(not collisions, f"Non-audio CAB/BuildPlayer keys unique across {scanned} bundles ({elapsed:.2f}s, collisions={collisions[:5]})")
    assert_ok(not ab_issues, f"Non-audio m_AssetBundleName valid (Scene/MapArea exempted, issues={ab_issues[:5]})")
    assert_ok(
        not null_shader_errors,
        f"Non-audio Material.m_Shader non-null (allowlist={sorted(NULL_SHADER_ALLOWLIST)}, allowlisted_hits={len(allowlisted_null_hits)}, errors={null_shader_errors[:5]})",
    )
    print(f"[INFO] Tech-Art unity_version summary ({scanned} non-audio bundles): {dict(sorted(uv_counts.items()))}")
    if mixed_uv_bundles:
        print(f"[INFO] Mixed unity_version bundles: {mixed_uv_bundles[:5]}")

    # B) Custom FX bundles (DEBT-003 FX-A: fx_aura_0000/0001/0003 + 4 maze FX)
    fx_specs = [
        ("Effect/Particle/fx_aura_0000", "fx_aura_0000", 3, True, 0.75),
        ("Effect/Particle/fx_aura_0001", "fx_aura_0001", 3, True, 1.25),
        ("Effect/Particle/fx_aura_0003", "fx_aura_0003", 3, False, 1.50),
        ("Effect/Particle/fx_field002", "fx_field002", None, False, None),
        ("Effect/Particle/fx_field002_2", "fx_field002_2", None, False, None),
        ("Effect/Particle/fx_fairy001", "fx_fairy001", None, False, None),
        ("Effect/Particle/fx_tutorial_fairy", "fx_tutorial_fairy", None, False, None),
    ]
    for rel_fx, stem, exp_ps, cap_g, max_sz in fx_specs:
        try:
            _assert_fx_bundle(
                entries,
                rel_fx,
                stem,
                assert_ok,
                expect_active_ps=exp_ps,
                check_additive_green_cap=cap_g,
                max_start_size=max_sz,
            )
        except Exception as ex:
            fails += 1
            print(f"[FAIL] {rel_fx} exception: {ex}")

    # C) Mirror World 106/107 cloned scenes (8) & BattleAreas (2) (DEBT-002)
    scene_pairs = [
        ("MapArea_06_001", "maparea_106_001", "MapArea_106_001"),
        ("MapArea_06_002", "maparea_106_002", "MapArea_106_002"),
        ("MapArea_06_003", "maparea_106_003", "MapArea_106_003"),
        ("MapArea_06_101_Dun", "maparea_106_101_dun", "MapArea_106_101_Dun"),
        ("MapArea_06_102_Dun", "maparea_106_102_dun", "MapArea_106_102_Dun"),
        ("MapArea_07_002", "maparea_107_002", "MapArea_107_002"),
        ("MapArea_07_003", "maparea_107_003", "MapArea_107_003"),
        ("MapArea_07_101_Dun", "maparea_107_101_dun", "MapArea_107_101_Dun"),
    ]
    for src_pas, dst_low, dst_pas in scene_pairs:
        rel_sc = f"Scene/MapArea/{dst_low}"
        try:
            p = resolve_bundle_path(rel_sc, entries)
            env = UnityPy.load(p.read_bytes())
            lower_dat = f"{rel_sc.lower()}.dat"
            exp_scene_key = f"BuildPlayer-{dst_pas}"
            exp_shared_key = f"{exp_scene_key}.sharedAssets"
            exp_ext_path = f"archive:/{exp_scene_key.lower()}/{exp_shared_key.lower()}"
            fkeys = list(env.file.files.keys())
            keys_ok = (
                exp_scene_key in fkeys
                and exp_shared_key in fkeys
                and len({k.lower() for k in fkeys}) == len(fkeys)
                and not any(src_pas.lower() in k.lower() for k in fkeys)
            )
            ext_bad = []
            for fk, fo in env.file.files.items():
                for ext in getattr(fo, "externals", []):
                    ep = getattr(ext, "path", "") or ""
                    en = getattr(ext, "name", "") or ""
                    if src_pas.lower() in ep.lower() or src_pas.lower() in en.lower():
                        ext_bad.append((fk, ep, en))
                    elif "buildplayer-" in ep.lower() and ep != exp_ext_path:
                        ext_bad.append((fk, ep, en))
                    elif "buildplayer-" in en.lower() and en != exp_shared_key.lower():
                        ext_bad.append((fk, ep, en))
            ab = next((o.read_typetree() for o in env.objects if o.type.name == "AssetBundle"), None)
            conts = [pair[0] for pair in (ab or {}).get("m_Container", [])]
            ok = (
                keys_ok
                and not ext_bad
                and ab is not None
                and ab.get("m_Name") == lower_dat
                and ab.get("m_AssetBundleName", "") == ""
                and len(ab.get("m_PreloadTable", [])) == 0
                and any(f"{dst_pas.lower()}.unity" in c.lower() for c in conts)
            )
            assert_ok(ok, f"{rel_sc} mirror scene keys/externals/native AB intact (keys={fkeys}, ext_bad={ext_bad})")
        except Exception as ex:
            fails += 1
            print(f"[FAIL] {rel_sc} exception: {ex}")

    battle_pairs = [
        ("battlearea_1060001", "BattleArea_1060001"),
        ("battlearea_dun1070002", "BattleArea_Dun1070002"),
    ]
    for dst_low, dst_pas in battle_pairs:
        rel_ba = f"Game/Field/BattleArea/{dst_low}"
        try:
            p = resolve_bundle_path(rel_ba, entries)
            env = UnityPy.load(p.read_bytes())
            lower_dat = f"{rel_ba.lower()}.dat"
            exp_cab = f"CAB-{md5_bytes(lower_dat.encode('utf-8'))}"
            fkeys = list(env.file.files.keys())
            ab = next((o.read_typetree() for o in env.objects if o.type.name == "AssetBundle"), None)
            conts = [pair[0] for pair in (ab or {}).get("m_Container", [])]
            has_root = any(
                o.type.name == "GameObject" and o.read_typetree().get("m_Name") == dst_pas
                for o in env.objects
            )
            ok = (
                fkeys == [exp_cab]
                and ab is not None
                and ab.get("m_Name") == lower_dat
                and ab.get("m_AssetBundleName") == lower_dat
                and len(ab.get("m_PreloadTable", [])) > 0
                and any(f"{dst_low}.prefab" in c.lower() for c in conts)
                and has_root
            )
            assert_ok(ok, f"{rel_ba} mirror battlearea CAB/ABName/container/root intact ({exp_cab}, root={has_root})")
        except Exception as ex:
            fails += 1
            print(f"[FAIL] {rel_ba} exception: {ex}")

    return fails


def _resolve_tex_rgba_any(vl_path: str, entries: dict[str, dict]) -> tuple[bytes, tuple[int, int], str] | None:
    rel_dat = f"{vl_path}.dat"
    md5_dat = md5_bytes(rel_dat.encode("utf-8"))
    candidates: list[tuple[Path, str]] = []
    meta = entries.get(vl_path)
    if meta:
        candidates.append((CUSTOM_DIR / meta["md5File"], "CUSTOM"))
    candidates.append((CUSTOM_DIR / md5_dat, "CUSTOM_MD5"))
    en_obb = _ao_paths.get_en_obb_assets_dir()
    if en_obb is not None:
        candidates.append((en_obb / Path(rel_dat), "EN_OBB"))
    cache_dir = _ao_paths.get_asset_cache_dir()
    candidates.append((cache_dir / md5_dat, "JP_CACHE"))

    for path, label in candidates:
        if not path.is_file():
            continue
        env = UnityPy.load(path.read_bytes())
        for obj in env.objects:
            if obj.type.name == "Texture2D":
                img = obj.read().image.convert("RGBA")
                return img.tobytes(), img.size, label
    return None


def check_art(entries: dict[str, dict]) -> int:
    fails = 0
    seen_cabs: dict[str, str] = {}

    def assert_ok(cond: bool, msg: str) -> None:
        nonlocal fails
        if cond:
            print(f"[PASS] {msg}")
        else:
            fails += 1
            print(f"[FAIL] {msg}")

    def check_tex_bundle(rel_key: str, expected_size: tuple[int, int] | None = None, min_dim: int = 64) -> tuple[bytes | None, tuple[int, int] | None]:
        p = resolve_bundle_path(rel_key, entries)
        env = UnityPy.load(p.read_bytes())
        cabs = [k for k in env.file.files.keys() if k.startswith("CAB-")]
        for cab in cabs:
            prev = seen_cabs.get(cab)
            assert_ok(prev is None or prev == rel_key, f"{rel_key} CAB unique ({cab}, prev={prev})")
            seen_cabs[cab] = rel_key
        ab = next((o.read_typetree() for o in env.objects if o.type.name == "AssetBundle"), None)
        lower_dat = f"{rel_key.lower()}.dat"
        assert_ok(ab is not None and ab.get("m_AssetBundleName") == lower_dat, f"{rel_key} m_AssetBundleName == {lower_dat}")
        containers = [pair[0] for pair in (ab or {}).get("m_Container", [])]
        stem_low = rel_key.rsplit("/", 1)[-1].lower()
        assert_ok(any(stem_low in c and c.endswith(".png") for c in containers), f"{rel_key} m_Container matches {stem_low}.png ({containers})")
        tex_obj = next((o for o in env.objects if o.type.name == "Texture2D"), None)
        if tex_obj is None:
            assert_ok(False, f"{rel_key} missing Texture2D object")
            return None, None
        img = tex_obj.read().image.convert("RGBA")
        if expected_size is not None:
            assert_ok(img.size == expected_size, f"{rel_key} Texture2D size {img.size} == {expected_size}")
        else:
            assert_ok(img.size[0] >= min_dim and img.size[1] >= min_dim, f"{rel_key} Texture2D size {img.size} >= {min_dim}")
        return img.tobytes(), img.size

    # A) Shared icon_overrides.json & bundle overrides (DEBT-011 / DEBT-006)
    overrides_items: dict[str, dict] = {}
    try:
        assert_ok(ICON_OVERRIDES_PATH.is_file(), f"Shared overrides exists: {ICON_OVERRIDES_PATH.name}")
        ov_doc = json.loads(ICON_OVERRIDES_PATH.read_text(encoding="utf-8-sig"))
        assert_ok(ov_doc.get("schemaVersion") == 1, f"icon_overrides.json schemaVersion == 1")
        overrides_items = ov_doc.get("items") or {}
        for dst_str, spec in sorted(overrides_items.items(), key=lambda kv: int(kv[0])):
            if not spec.get("applyToBundles", False):
                continue
            dst_df = int(dst_str)
            src_df = int(spec["sourceDf"])
            targets = [(f"Icon/Item/icon_item_{dst_df}", f"Icon/Item/icon_item_{src_df}", (512, 512))]
            if spec.get("includeSmall", False):
                targets.append((f"Icon/Item_S/icon_item_s_{dst_df}", f"Icon/Item_S/icon_item_s_{src_df}", (128, 128)))
            for tgt_vl, src_vl, exp_sz in targets:
                tgt_rgba, tgt_sz = check_tex_bundle(tgt_vl, expected_size=exp_sz)
                src_info = _resolve_tex_rgba_any(src_vl, entries)
                if tgt_rgba is not None and src_info is not None:
                    src_rgba, src_sz, src_lbl = src_info
                    if tgt_sz == src_sz:
                        im_tgt = Image.frombytes("RGBA", tgt_sz, tgt_rgba)
                        im_src = Image.frombytes("RGBA", src_sz, src_rgba)
                        mae = sum(ImageStat.Stat(ImageChops.difference(im_tgt, im_src)).mean) / 4.0
                        # Allow tiny ETC2_RGBA8 (fmt=47) re-encode drift (<=2.0/255); exact RGBA32 is 0.0000.
                        assert_ok(mae <= 2.0, f"{tgt_vl} RGBA matches {src_vl} ({src_lbl}, {src_sz[0]}x{src_sz[1]}, MAE={mae:.4f}/255)")
                    else:
                        assert_ok(False, f"{tgt_vl} size {tgt_sz} != {src_vl} size {src_sz}")
    except Exception as ex:
        fails += 1
        print(f"[FAIL] Icon overrides check exception: {ex}")

    # B) Banner/* bundle & EN compiled banners
    try:
        check_tex_bundle("Banner/02_Gacha/banner_gacha_event_tutorial", min_dim=64)
        if EN_BANNERS_DIR.is_dir():
            en_pngs = sorted(EN_BANNERS_DIR.glob("*.png"))
            assert_ok(len(en_pngs) == 90, f"EN compiled banners count == 90 (got {len(en_pngs)})")
            bad_dims = []
            for bp in en_pngs:
                with Image.open(bp) as bim:
                    if bim.size != (512, 128) or bim.mode not in ("RGB", "RGBA"):
                        bad_dims.append((bp.name, bim.size, bim.mode))
            assert_ok(not bad_dims, f"EN compiled banners all 512x128 RGB/RGBA (bad={bad_dims[:5]})")
            en_names = {bp.name for bp in en_pngs}
            assert_ok("banner_ev_default.png" in en_names, "EN compiled banners include banner_ev_default.png")
            if EVENT_SCHEDULE_CSV.is_file():
                ev_rows = list(csv.reader(EVENT_SCHEDULE_CSV.read_text(encoding="utf-8-sig").splitlines()))
                hdr = [h.strip() for h in ev_rows[0]]
                ev_idx, bf_idx = hdr.index("EventID"), hdr.index("BannerFile")
                miss_ev = [
                    r[ev_idx]
                    for r in ev_rows[2:]
                    if r and r[ev_idx].strip().isdigit() and (r[bf_idx] or f"banner_ev_{r[ev_idx]}.png") not in en_names
                ]
                assert_ok(not miss_ev, f"EN compiled banners cover all EventSchedule.csv rows (missing={miss_ev[:5]})")
    except Exception as ex:
        fails += 1
        print(f"[FAIL] Banner check exception: {ex}")

    # C) Manifest art counts & deterministic 3-bundle samples (ADV_Still, chara_icon)
    min_counts = {
        "Icon/Item/": 1332,
        "Icon/Item_S/": 910,
        "Icon/Chara/": 369,
        "Icon/Wealth/": 32,
        "ADV/ADV_Still_Texture/": 126,
    }
    for prefix, minimum in min_counts.items():
        matched = sorted(k for k in entries if k.startswith(prefix))
        assert_ok(len(matched) >= minimum, f"Manifest {prefix} count >= {minimum} (got {len(matched)})")
        if prefix in ("ADV/ADV_Still_Texture/", "Icon/Chara/") and matched:
            sample_idxs = sorted({0, len(matched) // 2, len(matched) - 1})
            for idx in sample_idxs:
                try:
                    check_tex_bundle(matched[idx], min_dim=64)
                except Exception as ex:
                    fails += 1
                    print(f"[FAIL] Sample {matched[idx]} exception: {ex}")

    # D) config/gm/gm_icons.zip structural, manifest, alpha & override parity check
    try:
        assert_ok(GM_ICONS_ZIP_PATH.is_file(), f"gm_icons.zip exists: {GM_ICONS_ZIP_PATH.name}")
        sz = GM_ICONS_ZIP_PATH.stat().st_size
        assert_ok(0 < sz < 10 * 1024 * 1024, f"gm_icons.zip size < 10 MB ({sz:,} B / {sz/1024/1024:.2f} MB)")
        with zipfile.ZipFile(GM_ICONS_ZIP_PATH, "r") as zf:
            assert_ok(zf.testzip() is None, "gm_icons.zip CRC testzip() clean")
            names = set(zf.namelist())
            mf = json.loads(zf.read("manifest.json").decode("utf-8"))
            it_n = sum(1 for n in names if n.startswith("items/") and n.endswith(".png"))
            wt_n = sum(1 for n in names if n.startswith("wealth/") and n.endswith(".png"))
            ch_n = sum(1 for n in names if n.startswith("charas/") and n.endswith(".png"))
            assert_ok(
                (it_n, wt_n, ch_n) == (1568, 127, 41)
                and mf.get("counts") == {"items": 1568, "wealth": 127, "charas": 41},
                f"gm_icons.zip counts == 1568/127/41 and match manifest.json (got {it_n}/{wt_n}/{ch_n})",
            )
            miss = mf.get("missing") or {}
            assert_ok(
                not miss.get("items") and not miss.get("wealth") and not miss.get("charas"),
                f"gm_icons.zip missing lists empty (got {miss})",
            )
            bad_ov = []
            for dst_str, spec in sorted(overrides_items.items(), key=lambda kv: int(kv[0])):
                dst_df = int(dst_str)
                src_df = int(spec["sourceDf"])
                if zf.read(f"items/{dst_df}.png") != zf.read(f"items/{src_df}.png"):
                    bad_ov.append((dst_df, src_df))
            assert_ok(not bad_ov, f"gm_icons.zip {len(overrides_items)} overrides byte-identical to sourceDf (bad={bad_ov[:5]})")
            for probe in ("items/20050001.png", "items/10330074.png", "items/40030078.png", "wealth/1.png", "charas/1.png"):
                with Image.open(io.BytesIO(zf.read(probe))) as pim:
                    assert_ok(pim.size == (64, 64) and pim.mode in ("RGBA", "P"), f"gm_icons.zip {probe} is 64x64 RGBA/P ({pim.size}, {pim.mode})")
    except Exception as ex:
        fails += 1
        print(f"[FAIL] gm_icons.zip check exception: {ex}")

    return fails


def main() -> int:
    ap = argparse.ArgumentParser(description="Verify AOPrivateServer CustomBundles via UnityPy")
    ap.add_argument("--manifest", action="store_true", help="Verify every file/size/md5 in CustomBundles/custom_manifest.json")
    ap.add_argument("--check-known", action="store_true", help="Run structural regression assertions on key custom bundles (incl. Art & Tech-Art checks)")
    ap.add_argument("--check-art", action="store_true", help="Run static UI Art & gm_icons.zip assertions")
    ap.add_argument("--check-tech-art", action="store_true", help="Run Tech-Art FX, Mirror 106/107, CAB, ABName, Shader & unity_version assertions")
    ap.add_argument("--bundle", type=str, default=None, help="Inspect a specific bundle path or virtual asset path")
    args = ap.parse_args()

    if not (args.manifest or args.check_known or args.check_art or args.check_tech_art or args.bundle):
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
    else:
        if args.check_art:
            rc |= (0 if check_art(entries) == 0 else 1)
        if args.check_tech_art:
            rc |= (0 if check_tech_art(entries) == 0 else 1)
    if args.bundle:
        p = resolve_bundle_path(args.bundle, entries)
        inspect_bundle(p)

    return rc


if __name__ == "__main__":
    raise SystemExit(main())
