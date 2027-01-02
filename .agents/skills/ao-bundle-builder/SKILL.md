---
name: ao-bundle-builder
description: >-
  Modify, incrementally build (--only), and structurally verify custom UnityFS
  AssetBundles in CustomBundles\ using UnityPy.
  Use whenever editing scripts/build_tutorial_bundles.py, ADV/SpawnList/MapArea
  bundles, UI prefabs (00_Field_Title), Particle FX (fx_aura_*), voices, BGM, or icons.
---

# AO Custom Bundle Builder & UnityPy Verification Workflow

Use this skill automatically whenever editing [scripts/build_tutorial_bundles.py](../../../../scripts/build_tutorial_bundles.py) or regenerating anything inside `CustomBundles/`.

## 1. Fast Incremental Builds (`--only`)

Never rebuild all `8,226` bundles when modifying 1–2 categories! Use `--only`:

```powershell
python scripts\build_tutorial_bundles.py --only field_title,fx
```

Valid `--only` groups (`17`): `chara_icon`, `adv`, `texture`, `still`, `field_title`, `spawn99`, `map99`, `spawn01`, `map01`, `spawnlist_jp`, `townmap01`, `townmap`, `fx`, `voice`, `bgm`, `icon`, `mirror_clone`, `all`.
When `--only` is not `all`, existing entries in `CustomBundles\custom_manifest.json` are preserved and merged with updated `versionTag` + sizes + hashes!

## 2. Critical UnityPy & Visual Parity Rules (Learned the Hard Way)

1. **NEVER call `obj.read_typetree()` a second time after `obj.save_typetree()`** on the same `ObjectReader` in the same `UnityPy.load(...)` pass — re-reading returns stale un-flushed reader bytes and silently reverts prior edits (caused `00_Field_Title` `AssetBundle.m_Container` black screen crash!). Collect all mutations per object once and call `save_typetree` once (or return extra PathIDs cleanly).
2. **Rename CAB Uniquely:** Always call `rename_single_cab(env, lower_dat)` on cloned bundles so Unity doesn't collide with the source template bundle's CAB name in memory.
3. **Verify `AssetBundle.m_Container` & `m_PreloadTable`:** Every custom prefab/scene/FX bundle must point its lowercase `assets/assetbundles/...` key and preload table to all added PathIDs.
4. **Additive Particle Blowout Prevention (`fx_aura_*`):**
   `fx_aura_0002` layers two Additive emitters (`PS (1)` `FX_normal`, `PS (2)` `FX_moya`) + one Alpha-Blended emitter (`PS (3)` `FX_normal_a`) whose curves spike toward white `(1,1,1)`. To keep crisp saturated neon color hugging a character/enemy without white-out blowout, clamp green channel `G <= 0.10` across **ALL gradient keys (incl. `key3+`, not only `key0..key2`)** and scale `radius` / `startSize` / `sizeOverLife` bounds deliberately. Check `fx_aura_0003` (`mag_shift`) & cloned `scene_pairs` (`m_AssetBundleName` + `rename_single_cab`).
5. **Visual Parity Gate:** When matching OG framing/VFX (`AcademySplashArt`, `WolfAura`), visually compare 1:1 against user reference frames (`<LocalVideoReferenceDir>/...`, e.g., `Chapter1_Tutorial_part*.mp4`) before declaring fixed.

## 3. Mandatory UnityPy Structural Validation (Before MuMu Test)

```powershell
python .agents\skills\ao-bundle-builder\scripts\verify_bundle.py --manifest --check-known
```

All manifest MD5/sizes and regression checks on `00_field_title.dat`, `fx_aura_0001.dat`, `spawnlist_99_001.dat`, and `maparea_99_001.dat` must return exit code `0`.

## 4. Sourcing & Patching Bundles from EN OBB Archive (Read-Only)

- **Portable Source Path:** Read EN OBB from `EnObbAssetsPath` in `appsettings.Local.json` (gitignored) or `AO_EN_OBB_ASSETS_PATH` via `scripts/_ao_paths.py` — **NEVER** hardcode `E:\...` inside `scripts/build_tutorial_bundles.py` or Git-tracked files, and **NEVER** write/modify anything inside `com.boltrend.atelieren-1.0.0.6`.
- **Compatibility (`Unity 2017.4.30f1` EN -> `2017.4.40f1` JP):** Both share Unity `2017.4` LTS `UnityFS` (`5.x.x`), `Assembly-CSharp.dll` MonoScripts, and lowercase `m_Container` keys. Classify strictly:
  1. **Drop-in / Language-Neutral (direct copy or manifest register):** `Scene/MapArea/*` (`57/65` combined), `Dungeon/*` (`86/86`), `Game/Gimmick/*` (`37/37`), `Effect/Particle/*` (`224/224`), `Game/TownMap/Data/townmap_spotdata_01..08` (IDs & `village_*` ADV keys only, zero EN text), and `Sound/Vo/ADV/*` (`7,805` original JP voices).
  2. **MUST Patch EN -> JP via `UnityPy` before placing in `CustomBundles/`:**
     - `Game/TownMap/townmap_map_01..08`: translate the `"leave"` `UILabel.mText` to JP before writing.
     - `Game/UI/MapArea/UI_Field_Title/00..10_field_title`: localize labels from `master/fieldName.json` JP (or use JP `CustomBundles` builds).
     - `Banner/*`: use JP banner art or localized JP/VI textures (EN banners bake English text).
  3. **NEVER Use from EN:** `Master/*` (`38/38` already in JP `Caches`) and `ADV/*` (always build JP scripts from `atelier_online_data_unpack/public/jp/export/adv/`).
- **First-Load Runtime Gate:** Whenever first introducing a new category of `2017.4.30f1` EN bundles (`townmap_map_*`, `Dungeon_*`, `maparea_03+`) to the JP APK, run a Tier-2 MuMu check to confirm shaders/materials render with zero pink textures or `MonoBehaviour` errors (check non-null `m_Shader` links and note benign `#34` `AnimLoad` NRE vs new render regressions).

## 5. GM Icons, EN Banners & Audio (`TA-2`) Checklists

- **GM Icons (`scripts/build_gm_icons.py` → `config/gm/gm_icons.zip` → `server/gm/gm_icons.zip`):** Verify with `python scripts/build_gm_icons.py --verify` (`1,736` PNGs; `20050001 == 20050018` override; note `19` missing real endgame/event items tracked in `docs/p2_debt_register.md` `DEBT-012`). Keep override maps synced until `DEBT-011` (`icon_overrides.json`) lands.
- **EN Banners (`localization/compiled/banners/en/`):** Generated by `build_localization.py` (`90` PNGs; excluded from `AO_Patch_*.zip`, falling back cleanly to JP on standalone patched servers without updated `AO_BundlePack.zip`). Always verify new `EventSchedule.csv` banners visually.
- **Audio / Voice / BGM (`TA-2`, owned by `prd-online-dev-client`):**
  1. Confirm 100% of `SQ_*` / `CQ_*` ADV voice cues referenced by active quests exist in `version.dat` / `custom_manifest.json` (zero silent fallbacks / `DownloadVoice` hangs).
  2. Keep original JP voices only (never mix EN dubs); check sample-rate, loop points, and relative volume consistency for BGM/SE edits.
  3. Rebuild incrementally via `--only voice,bgm` and run `verify_bundle.py --manifest --check-known`.
