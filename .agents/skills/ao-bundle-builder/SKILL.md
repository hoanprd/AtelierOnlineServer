---
name: ao-bundle-builder
description: >-
  Modify, incrementally build (--only), and structurally verify custom UnityFS
  AssetBundles in E:\PostGitHub\AOPrivateServer\CustomBundles using UnityPy.
  Use whenever editing scripts/build_tutorial_bundles.py, ADV/SpawnList/MapArea
  bundles, UI prefabs (00_Field_Title), Particle FX (fx_aura_*), voices, BGM, or icons.
---

# AO Custom Bundle Builder & UnityPy Verification Workflow

Use this skill automatically whenever editing [scripts/build_tutorial_bundles.py](../../../../scripts/build_tutorial_bundles.py) or regenerating anything inside `CustomBundles/`.

## 1. Fast Incremental Builds (`--only`)

Never rebuild all `5,069` bundles (`~57s`) when modifying 1–2 categories! Use `--only`:

```powershell
python E:\PostGitHub\AOPrivateServer\scripts\build_tutorial_bundles.py --only field_title,fx
```

Valid `--only` groups: `chara_icon`, `adv`, `texture`, `still`, `field_title`, `spawn99`, `map99`, `spawn01`, `map01`, `townmap01`, `fx`, `voice`, `bgm`, `icon`, `all`.
When `--only` is not `all`, existing entries in `CustomBundles\custom_manifest.json` are preserved and merged with updated `versionTag` + sizes + hashes!

## 2. Critical UnityPy & Visual Parity Rules (Learned the Hard Way)

1. **NEVER call `obj.read_typetree()` a second time after `obj.save_typetree()`** on the same `ObjectReader` in the same `UnityPy.load(...)` pass — re-reading returns stale un-flushed reader bytes and silently reverts prior edits (caused `00_Field_Title` `AssetBundle.m_Container` black screen crash!). Collect all mutations per object once and call `save_typetree` once (or return extra PathIDs cleanly).
2. **Rename CAB Uniquely:** Always call `rename_single_cab(env, lower_dat)` on cloned bundles so Unity doesn't collide with the source template bundle's CAB name in memory.
3. **Verify `AssetBundle.m_Container` & `m_PreloadTable`:** Every custom prefab/scene/FX bundle must point its lowercase `assets/assetbundles/...` key and preload table to all added PathIDs.
4. **Additive Particle Blowout Prevention (`fx_aura_*`):**
   `fx_aura_0002` layers two Additive emitters (`PS (1)` `FX_normal`, `PS (2)` `FX_moya`) + one Alpha-Blended emitter (`PS (3)` `FX_normal_a`) whose curves spike toward white `(1,1,1)`. To keep crisp saturated neon color hugging a character/enemy without white-out blowout, clamp green channel `G <= 0.10` across `key0..key2` and scale `radius` / `startSize` / `sizeOverLife` bounds deliberately.
5. **Visual Parity Gate:** When matching OG framing/VFX (`AcademySplashArt`, `WolfAura`), visually compare 1:1 against user reference frames (`C:\Users\DELL\Videos\AO\...` or `Chapter1_Tutorial_part*.mp4`) before declaring fixed.

## 3. Mandatory UnityPy Structural Validation (Before MuMu Test)

```powershell
python E:\PostGitHub\AOPrivateServer\.agents\skills\ao-bundle-builder\scripts\verify_bundle.py --manifest --check-known
```

All manifest MD5/sizes and regression checks on `00_field_title.dat`, `fx_aura_0001.dat`, `spawnlist_99_001.dat`, and `maparea_99_001.dat` must return exit code `0`.
