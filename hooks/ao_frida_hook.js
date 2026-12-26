/**
 * Atelier Online JP v3.15.3 (jp.nhnpa.SJAO) - Frida PoC Hook for MuMu Player 12 (Android 12)
 *
 * Dual-Layer Hook:
 *   Layer A (Java ART - works 100% natively on MuMu x86_64 even when libil2cpp.so runs via ARM64 translator!):
 *     - Allows cleartext HTTP (bypasses Android 9+/12 targetSdk=29 cleartext block)
 *     - Hooks com.unity3d.player.UnityWebRequest constructor & java.net.URL(String)
 *       to redirect all gameapi / asset URLs -> http://127.0.0.1:18180 (via adb reverse tcp:18180)
 *     - Hooks UnityPlayer.UnitySendMessage to observe/bypass Java auth callbacks if any
 *   Layer B (Native IL2CPP - automatically activates on native ARM64/ARMv7 devices):
 *     - Hooks UnityWebRequest.InternalSetUrl & migrate.AuthenticationManager.LoginCallback / get_ID
 */

"use strict";

// Uses adb reverse tcp:18180 tcp:18180 -> override dynamically via globalThis.__AO_SERVER_ORIGIN__ if needed!
const LOCAL_SERVER_ORIGIN = (typeof globalThis !== "undefined" && globalThis.__AO_SERVER_ORIGIN__)
  ? globalThis.__AO_SERVER_ORIGIN__
  : "http://127.0.0.1:18180";
const LOCAL_AUTH_ID = "LOCAL_MUMU_USER_001";

function rewriteUrl(orig) {
  if (!orig) return null;

  // Game API hosts -> local /aoserver/nat/api/...
  const apiMatch = orig.match(/^https?:\/\/(?:gameapi\.atelier-online\.jp|alpha-ao\.hangame\.co\.jp|dev-ao\.hangame\.co\.jp|dev-ao-plan\.nhn-playart\.com|aoforest\.work)(\/.*)$/i);
  if (apiMatch) {
    return LOCAL_SERVER_ORIGIN + apiMatch[1];
  }

  // Asset / Webview hosts -> local /webview/... or /assets/...
  const assetMatch = orig.match(/^https?:\/\/asset\.atelier-online\.jp(\/.*)$/i);
  if (assetMatch) {
    const path = assetMatch[1];
    if (path.startsWith("/webview/")) {
      return LOCAL_SERVER_ORIGIN + path;
    }
    return LOCAL_SERVER_ORIGIN + "/assets" + path;
  }

  return null;
}

// ============================================================================
// LAYER A: Java ART Hooks (100% native on MuMu x86_64 + Android 12)
// ============================================================================
function installJavaHooks() {
  if (!Java.available) {
    console.log("[AO-JAVA] Waiting for Java ART runtime...");
    const timer = setInterval(function () {
      if (Java.available) {
        clearInterval(timer);
        installJavaHooks();
      }
    }, 100);
    return;
  }

  Java.perform(function () {
    console.log("[AO-JAVA] Installing Java ART hooks (arch=" + Process.arch + ")...");

    // 1) Bypass Android 9+/12 Cleartext HTTP restriction (targetSdk=29)
    try {
      const NSP = Java.use("android.security.NetworkSecurityPolicy");
      NSP.isCleartextTrafficPermitted.overload().implementation = function () {
        return true;
      };
      NSP.isCleartextTrafficPermitted.overload("java.lang.String").implementation = function (host) {
        return true;
      };
      console.log("[AO-JAVA] Hooked NetworkSecurityPolicy.isCleartextTrafficPermitted -> true");
    } catch (e) {
      console.log("[AO-JAVA] NetworkSecurityPolicy hook note: " + e);
    }

    // 2) Hook com.unity3d.player.UnityWebRequest constructor (Unity 2017.4 Android HTTP transport!)
    try {
      const UWR = Java.use("com.unity3d.player.UnityWebRequest");
      UWR.$init.overloads.forEach(function (ov) {
        ov.implementation = function () {
          for (let i = 0; i < arguments.length; i++) {
            if (typeof arguments[i] === "string" && arguments[i].indexOf("http") === 0) {
              const orig = arguments[i];
              const rewritten = rewriteUrl(orig);
              if (rewritten) {
                console.log("[AO-UWR] REDIRECT: " + orig + "  -->  " + rewritten);
                arguments[i] = rewritten;
              } else {
                console.log("[AO-UWR] PASS:     " + orig);
              }
            }
          }
          return ov.apply(this, arguments);
        };
      });
      console.log("[AO-JAVA] Hooked com.unity3d.player.UnityWebRequest.$init (" + UWR.$init.overloads.length + " overloads)");
    } catch (e) {
      console.log("[AO-JAVA] UnityWebRequest Java hook error: " + e);
    }

    // 3) Backup hook on java.net.URL(String) for any other Java HTTP/WebView/SDK calls
    try {
      const URL = Java.use("java.net.URL");
      const urlCtor = URL.$init.overload("java.lang.String");
      urlCtor.implementation = function (spec) {
        if (spec) {
          const rewritten = rewriteUrl(spec);
          if (rewritten) {
            console.log("[AO-URL] REDIRECT: " + spec + "  -->  " + rewritten);
            return urlCtor.call(this, rewritten);
          }
        }
        return urlCtor.call(this, spec);
      };
      console.log("[AO-JAVA] Hooked java.net.URL(String)");
    } catch (e) {
      console.log("[AO-JAVA] java.net.URL hook note: " + e);
    }

    // 4) Observe UnitySendMessage (captures Google Play / NHN / native Java -> C# callbacks)
    try {
      const UnityPlayer = Java.use("com.unity3d.player.UnityPlayer");
      UnityPlayer.UnitySendMessage.implementation = function (obj, method, param) {
        console.log("[AO-USM] UnitySendMessage(" + obj + ", " + method + ", " + param + ")");
        return this.UnitySendMessage(obj, method, param);
      };
      console.log("[AO-JAVA] Hooked UnityPlayer.UnitySendMessage");
    } catch (e) {
      console.log("[AO-JAVA] UnitySendMessage hook note: " + e);
    }
  });
}

// ============================================================================
// LAYER B: Native IL2CPP Hooks (only when Process.arch matches native ARM binary)
// ============================================================================
const OFFSETS = {
  arm64: {
    uwr_internal_set_url: 0x11720BC,
    auth_get_id: 0x18013B8,
    auth_authenticate: 0x180228C,
    auth_login_cb: 0x1802668
  },
  arm: {
    uwr_internal_set_url: 0xD958B0,
    auth_get_id: 0x1550FDC,
    auth_authenticate: 0x1552298,
    auth_login_cb: 0x15527A0
  }
};

function installNativeIl2CppHooksIfMatchingArch() {
  if (Process.arch !== "arm64" && Process.arch !== "arm") {
    console.log("[AO-NATIVE] Running under x86_64 emulator (" + Process.arch + ") -> using Java ART layer (skipping native ARM Interceptor).");
    return;
  }

  const ptrSize = Process.pointerSize;
  const lenOff = ptrSize * 2;
  const charsOff = lenOff + 4;
  const rva = OFFSETS[Process.arch];

  function readStr(p) {
    if (!p || p.isNull()) return null;
    try {
      const n = p.add(lenOff).readS32();
      if (n < 0 || n > 8192) return null;
      return n === 0 ? "" : p.add(charsOff).readUtf16String(n);
    } catch (_) {
      return null;
    }
  }

  function attach(base) {
    const strNewAddr = Module.findExportByName("libil2cpp.so", "il2cpp_string_new");
    if (!strNewAddr) return;
    const strNew = new NativeFunction(strNewAddr, "pointer", ["pointer"]);
    const mkStr = (s) => strNew(Memory.allocUtf8String(s));

    Interceptor.attach(base.add(rva.uwr_internal_set_url), {
      onEnter(args) {
        const orig = readStr(args[1]);
        const rw = rewriteUrl(orig);
        if (rw) {
          console.log("[AO-IL2CPP-URL] REDIRECT: " + orig + " --> " + rw);
          args[1] = mkStr(rw);
        }
      }
    });

    Interceptor.attach(base.add(rva.auth_login_cb), {
      onEnter(args) {
        if (args[1].toInt32() === 0 || !readStr(args[2])) {
          console.log("[AO-IL2CPP-AUTH] Forcing LoginCallback(true, " + LOCAL_AUTH_ID + ")");
          args[1] = ptr(1);
          args[2] = mkStr(LOCAL_AUTH_ID);
        }
      }
    });

    Interceptor.attach(base.add(rva.auth_get_id), {
      onLeave(retval) {
        if (!readStr(retval)) retval.replace(mkStr(LOCAL_AUTH_ID));
      }
    });

    console.log("[AO-NATIVE] Installed native IL2CPP hooks @ " + base);
  }

  const m = Process.findModuleByName("libil2cpp.so");
  if (m) {
    attach(m.base);
  } else {
    let done = false;
    ["android_dlopen_ext", "dlopen"].forEach((name) => {
      const fn = Module.findExportByName(null, name);
      if (!fn) return;
      Interceptor.attach(fn, {
        onEnter(args) { this.p = args[0].isNull() ? "" : args[0].readCString(); },
        onLeave() {
          if (!done && this.p && this.p.indexOf("libil2cpp.so") !== -1) {
            const mod = Process.findModuleByName("libil2cpp.so");
            if (mod) { done = true; attach(mod.base); }
          }
        }
      });
    });
  }
}

function disableBoehmGcUnmap() {
  // Unity 2017.4 IL2CPP Boehm GC hardcodes threshold -6 in GC_unmap_old (0x11fea58)
  // and calls mprotect(PROT_NONE / PROT_READ|PROT_WRITE), triggering SIGSEGV (SI_KERNEL)
  // inside MuMu x86_64 libtcb.so ARM64 translator.
  try {
    const setenvAddr = Module.findExportByName("libc.so", "setenv");
    if (setenvAddr) {
      const setenv = new NativeFunction(setenvAddr, "int", ["pointer", "pointer", "int"]);
      const k1 = Memory.allocUtf8String("GC_UNMAP_THRESHOLD");
      const v0 = Memory.allocUtf8String("0");
      const k2 = Memory.allocUtf8String("GC_FORCE_UNMAP_ON_GCOLLECT");
      const r1 = setenv(k1, v0, 1);
      const r2 = setenv(k2, v0, 1);
      console.log("[AO-GCFIX] setenv GC_UNMAP_THRESHOLD=0 (" + r1 + "), GC_FORCE_UNMAP_ON_GCOLLECT=0 (" + r2 + ")");
    }
  } catch (e) {
    console.log("[AO-GCFIX] setenv failed: " + e.message);
  }

  const codePatches = [
    { offset: 0x11fea58, expected: 0xa9ba6ffc, patch: 0xd65f03c0, label: "GC_unmap_old -> RET" },
    { offset: 0x11feb58, expected: 0xa9be4ff4, patch: 0xd65f03c0, label: "GC_unmap -> RET" },
    { offset: 0x11febf4, expected: 0xa9be4ff4, patch: 0xd65f03c0, label: "GC_remap -> RET" },
    { offset: 0x11fecbc, expected: 0xa9be4ff4, patch: 0xd65f03c0, label: "GC_unmap_gap -> RET" },
    { offset: 0x120019c, expected: 0x97fffa2f, patch: 0xd503201f, label: "bl GC_unmap_old -> NOP" },
    // Fix OG v3.15.3 Academy UI permanent freeze on NPC quest talk (Academy_Manager.OnTalkStart @ 0x1481d9c):
    // Guard OnTalkStart to only accept taps in FrontSide_Wait (18) or BackSide_Wait (22) and skip
    // Util.SetEnableButton(Academy_Manager, false) so re-entrant/double taps during the 0.5s TalkButton
    // fade-out & ADV load window can never permanently disable all 34 Academy UIButtons + 1 UIToggle.
    { offset: 0x1481dd8, expected: 0xaa1f03e1, patch: 0xb9401a88, label: "OnTalkStart: ldr w8, [x20, #0x18] (m_mainStep)" },
    { offset: 0x1481ddc, expected: 0xaa1403e0, patch: 0x7100491f, label: "OnTalkStart: cmp w8, #18 (FrontSide_Wait)" },
    { offset: 0x1481de0, expected: 0x9417d856, patch: 0x54000200, label: "OnTalkStart: b.eq +0x1481e20 (accept)" },
    { offset: 0x1481de4, expected: 0xf0007f28, patch: 0x7100591f, label: "OnTalkStart: cmp w8, #22 (BackSide_Wait)" },
    { offset: 0x1481de8, expected: 0xf9427108, patch: 0x540001c0, label: "OnTalkStart: b.eq +0x1481e20 (accept)" },
    { offset: 0x1481dec, expected: 0xaa0003f5, patch: 0x14000010, label: "OnTalkStart: b +0x1481e2c (ignore re-entrant)" },
    { offset: 0x1481e1c, expected: 0x940eaafb, patch: 0xd503201f, label: "OnTalkStart: bl Util__SetEnableButton -> NOP" }
  ];

  let tries = 0;
  const maxFastTries = 3000; // 3000 * 10ms = ~30s fast phase
  const maxTotalTries = maxFastTries + 240; // + 240 * 500ms = ~2m slow phase (~2.5m total)
  let codePatched = false;
  let dataPatched = false;
  let patchedCodeBase = null;
  let lastVerifyFailKey = "";
  let loggedAlreadyPages = {};

  function findIl2cppBase() {
    const ranges = Process.enumerateRanges("r-x").concat(Process.enumerateRanges("r--"));
    for (let i = 0; i < ranges.length; i++) {
      const r = ranges[i];
      if (r.file && r.file.path && r.file.path.indexOf("/arm64/libil2cpp.so") !== -1) {
        const cand = r.base.sub(r.file.offset);
        // Ignore transient ReserveAddressSpace / pre-reloc file maps (which lack the rw- .data segment at +0x24b5900).
        const rwData = Process.findRangeByAddress(cand.add(0x24b5900));
        if (rwData && rwData.protection.indexOf("w") !== -1) {
          return cand;
        }
      }
    }
    return null;
  }

  function applyPatchesProtectWrite(il2cppBase, pageAddr, pagePatches) {
    const origRange = Process.findRangeByAddress(pageAddr);
    const origProt = origRange ? origRange.protection : "r--";
    const logs = [];
    Memory.protect(pageAddr, 0x1000, "rw-");
    try {
      for (let j = 0; j < pagePatches.length; j++) {
        const cp = pagePatches[j];
        const target = il2cppBase.add(cp.offset);
        const oldVal = Memory.readU32(target) >>> 0;
        const patchVal = cp.patch >>> 0;
        if (oldVal === cp.expected) {
          Memory.writeU32(target, patchVal);
          const rbVal = Memory.readU32(target) >>> 0;
          logs.push(
            cp.label + " @ +0x" + cp.offset.toString(16) +
            ": old=0x" + oldVal.toString(16) + " -> new=0x" + rbVal.toString(16)
          );
        } else if (oldVal === patchVal) {
          logs.push("Already patched " + cp.label + " @ +0x" + cp.offset.toString(16));
        } else {
          logs.push(
            "Unexpected opcode at +0x" + cp.offset.toString(16) +
            ": old=0x" + oldVal.toString(16) + " (expected 0x" + cp.expected.toString(16) + ")"
          );
        }
      }
    } finally {
      Memory.protect(pageAddr, 0x1000, origProt);
    }
    return logs;
  }

  function applyPatchesViaPatchCode(il2cppBase, pageAddr, pagePatches) {
    const logs = [];
    Memory.patchCode(pageAddr, 0x1000, function (code) {
      const ptrDiff = code.sub(pageAddr);
      for (let j = 0; j < pagePatches.length; j++) {
        const cp = pagePatches[j];
        const roTarget = il2cppBase.add(cp.offset);
        const rwTarget = roTarget.add(ptrDiff);
        const oldVal = Memory.readU32(roTarget) >>> 0;
        const patchVal = cp.patch >>> 0;
        if (oldVal === cp.expected) {
          Memory.writeU32(rwTarget, patchVal);
          logs.push(
            cp.label + " @ +0x" + cp.offset.toString(16) +
            ": old=0x" + oldVal.toString(16) + " -> patch=0x" + patchVal.toString(16)
          );
        } else if (oldVal === patchVal) {
          logs.push("Already patched " + cp.label + " @ +0x" + cp.offset.toString(16));
        } else {
          logs.push(
            "Unexpected opcode at +0x" + cp.offset.toString(16) +
            ": old=0x" + oldVal.toString(16) + " (expected 0x" + cp.expected.toString(16) + ")"
          );
        }
      }
    });
    return logs;
  }

  function pollStep() {
    tries++;
    try {
      const il2cppBase = findIl2cppBase();
      if (il2cppBase) {
        const baseKey = il2cppBase.toString();
        if (patchedCodeBase && patchedCodeBase !== baseKey) {
          codePatched = false;
          loggedAlreadyPages = {};
        }
        if (!codePatched) {
          const rCheck = Process.findRangeByAddress(il2cppBase.add(0x11fe000));
          const rCheck2 = Process.findRangeByAddress(il2cppBase.add(0x1200000));
          const rCheck3 = Process.findRangeByAddress(il2cppBase.add(0x1481000));
          if (rCheck && rCheck2 && rCheck3) {
            try {
              const pageOffsets = [0x11fe000, 0x1200000, 0x1481000];
              for (let p = 0; p < pageOffsets.length; p++) {
                const pageOff = pageOffsets[p];
                const pageAddr = il2cppBase.add(pageOff);
                const pagePatches = codePatches.filter((cp) => (cp.offset & ~0xfff) === pageOff);
                if (pagePatches.length === 0) continue;

                const allAlready = pagePatches.every(
                  (cp) => (Memory.readU32(il2cppBase.add(cp.offset)) >>> 0) === (cp.patch >>> 0)
                );
                if (allAlready) {
                  if (!loggedAlreadyPages[pageOff]) {
                    loggedAlreadyPages[pageOff] = true;
                    for (let j = 0; j < pagePatches.length; j++) {
                      console.log(
                        "[AO-GCFIX][readback] Already patched " +
                        pagePatches[j].label + " @ +0x" + pagePatches[j].offset.toString(16)
                      );
                    }
                  }
                  continue;
                }

                let patchMode = "protect+writeU32";
                let logs = null;
                let stuckAfterProtect = false;
                try {
                  logs = applyPatchesProtectWrite(il2cppBase, pageAddr, pagePatches);
                  stuckAfterProtect = pagePatches.some(
                    (cp) => (Memory.readU32(il2cppBase.add(cp.offset)) >>> 0) !== (cp.patch >>> 0)
                  );
                } catch (protErr) {
                  patchMode = "patchCode (protect err: " + protErr.message + ")";
                  stuckAfterProtect = true;
                }

                if (stuckAfterProtect) {
                  if (patchMode === "protect+writeU32") {
                    patchMode = "patchCode (protect readback mismatch)";
                  }
                  logs = applyPatchesViaPatchCode(il2cppBase, pageAddr, pagePatches);
                }

                if (logs) {
                  for (let k = 0; k < logs.length; k++) {
                    console.log("[AO-GCFIX][" + patchMode + "] " + logs[k]);
                  }
                }
              }

              // Mandatory live read-back verification of ALL codePatches
              let verified = 0;
              const mismatches = [];
              for (let j = 0; j < codePatches.length; j++) {
                const cp = codePatches[j];
                const actual = Memory.readU32(il2cppBase.add(cp.offset)) >>> 0;
                const patchVal = cp.patch >>> 0;
                if (actual === patchVal) {
                  verified++;
                } else {
                  mismatches.push(
                    cp.label + " @ +0x" + cp.offset.toString(16) +
                    ": actual=0x" + actual.toString(16) + " (want 0x" + patchVal.toString(16) + ")"
                  );
                }
              }

              if (verified === codePatches.length) {
                codePatched = true;
                patchedCodeBase = il2cppBase.toString();
                console.log(
                  "[AO-GCFIX][VERIFY OK] " + verified + "/" + codePatches.length +
                  " code patches verified in memory @ " + il2cppBase
                );
              } else {
                const failKey = mismatches.join("|");
                if (failKey !== lastVerifyFailKey) {
                  lastVerifyFailKey = failKey;
                  console.log(
                    "[AO-GCFIX][VERIFY FAIL] " + verified + "/" + codePatches.length +
                    " verified: " + mismatches.join("; ")
                  );
                }
              }
            } catch (e) {
              console.log("[AO-GCFIX] Code patch error at try " + tries + ": " + e.message);
            }
          }
        }

        if (!dataPatched) {
          const pThresh = il2cppBase.add(0x24b5900);
          const pForce = il2cppBase.add(0x2584120);
          const rThresh = Process.findRangeByAddress(pThresh);
          if (rThresh && rThresh.protection.indexOf("w") !== -1) {
            const oldThresh = Memory.readS32(pThresh);
            Memory.writeS32(pThresh, 0);
            let oldForce = -1;
            try {
              const rForce = Process.findRangeByAddress(pForce);
              if (rForce && rForce.protection.indexOf("w") !== -1) {
                oldForce = Memory.readS32(pForce);
                Memory.writeS32(pForce, 0);
              }
            } catch (_) {}
            console.log(
              "[AO-GCFIX] libil2cpp.so @ " + il2cppBase +
              ": GC_unmap_threshold " + oldThresh + " -> 0, GC_force_unmap_on_gcollect " + oldForce + " -> 0"
            );
            dataPatched = true;
          }
        }

        if (codePatched && dataPatched) {
          return;
        }
      }
    } catch (_) {}

    if (tries >= maxTotalTries) {
      console.log(
        "[AO-GCFIX] Timeout polling arm64/libil2cpp.so after " + tries +
        " tries (code=" + codePatched + ", data=" + dataPatched + ")"
      );
      return;
    }

    const delayMs = tries < maxFastTries ? 10 : 500;
    setTimeout(pollStep, delayMs);
  }

  setTimeout(pollStep, 10);
}

setImmediate(function () {
  console.log("[AO-HOOK] Script loaded! Target=" + LOCAL_SERVER_ORIGIN + " Arch=" + Process.arch);
  disableBoehmGcUnmap();
  // Delay slightly after spawn/resume so Android 12 ART + APK ClassLoader finish init
  setTimeout(installJavaHooks, 1500);
  installNativeIl2CppHooksIfMatchingArch();
});
