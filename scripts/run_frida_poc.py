import argparse
import sys
import time
import frida


from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--host", default="127.0.0.1:27042")
    ap.add_argument("--pkg", default="jp.nhnpa.SJAO")
    ap.add_argument("--script", default=str(REPO_ROOT / "hooks" / "ao_frida_hook.js"))
    ap.add_argument("--attach", action="store_true", help="Attach to running process instead of spawn")
    ap.add_argument("--diag", action="store_true", help="Run quick Java/Module diagnostic on running process")
    ap.add_argument("--seconds", type=int, default=30, help="0 = run until Ctrl+C")
    args = ap.parse_args()

    mgr = frida.get_device_manager()
    dev = mgr.add_remote_device(args.host)
    print(f"[PY] Connected: {dev}", flush=True)

    if args.diag:
        target = None
        for p in dev.enumerate_processes():
            if "sjao" in p.name.lower() or "ｱﾄﾘｴ" in p.name or "atelier" in p.name.lower():
                target = p
                break
        if not target:
            print("[PY] Target not running!", flush=True)
            sys.exit(1)
        print(f"[PY] Attaching diag to {target}", flush=True)
        sess = dev.attach(target.pid)
        diag_js = r"""
console.log("[DIAG] arch=" + Process.arch + " Java.available=" + Java.available);
const mods = Process.enumerateModules().map(m => m.name).filter(n => /art|il2cpp|unity|ssl|curl|ndk|houdini|libc\.so/i.test(n));
console.log("[DIAG] modules=" + JSON.stringify(mods));
if (Java.available) {
  Java.perform(function() {
    console.log("[DIAG] Java.perform OK! android=" + Java.androidVersion);
    try {
      const UWR = Java.use("com.unity3d.player.UnityWebRequest");
      console.log("[DIAG] UnityWebRequest overloads=" + UWR.$init.overloads.length);
    } catch (e) { console.log("[DIAG] UWR err: " + e); }
    try {
      const NSP = Java.use("android.security.NetworkSecurityPolicy");
      console.log("[DIAG] NetworkSecurityPolicy OK!");
    } catch (e) { console.log("[DIAG] NSP err: " + e); }
  });
}
"""
        sc = sess.create_script(diag_js)
        sc.on("message", lambda m, d: print("[FRIDA]", m, flush=True))
        sc.load()
        time.sleep(5)
        sess.detach()
        return

    with open(args.script, "r", encoding="utf-8") as f:
        src = f.read()

    if args.attach:
        target = next(p for p in dev.enumerate_processes() if "sjao" in p.name.lower() or "ｱﾄﾘｴ" in p.name)
        print(f"[PY] Attaching to {target}", flush=True)
        sess = dev.attach(target.pid)
        sc = sess.create_script(src)
        sc.on("message", lambda m, d: print("[FRIDA]", m, flush=True))
        sc.load()
    else:
        for p in dev.enumerate_processes():
            if "sjao" in p.name.lower() or "ｱﾄﾘｴ" in p.name:
                print(f"[PY] Killing existing {p.pid} ({p.name})", flush=True)
                try:
                    dev.kill(p.pid)
                except Exception:
                    pass
        time.sleep(1)
        pid = dev.spawn([args.pkg])
        print(f"[PY] Spawned {args.pkg} pid={pid}", flush=True)
        sess = dev.attach(pid)
        sc = sess.create_script(src)
        sc.on("message", lambda m, d: print("[FRIDA]", m, flush=True))
        sc.load()
        dev.resume(pid)
        print("[PY] Resumed!", flush=True)

    try:
        if args.seconds <= 0:
            while True:
                time.sleep(1)
        else:
            for _ in range(args.seconds):
                time.sleep(1)
            print(f"[PY] Finished {args.seconds}s window.", flush=True)
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
