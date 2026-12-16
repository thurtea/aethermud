#!/usr/bin/env python3
"""Compile check for LPC files of the live lib. Copies the live lib (no saves, logs, realms) into a throwaway fixture,
adds the given files to its preload list, boots the 2.9 driver on a spare port, stops it and reports each file.
Never touches the live lib, live saves or port 1122.

Run (needs network isolation, loopback up, and a SHORT absolute fixture path; mudos.cfg rejects long lines):
  unshare -rn bash -c 'ip link set lo up && exec python3 -I "$0" "$@"' tools/compile_check/compile_check.py \
      /home/thurtea/servers/am/run/cc daemon/rifts_spells_d.c std/food.c ...
File paths are relative to nightmare3_fluffos_v2/lib. /run/ is Git-ignored.
A file given as REL=SOURCE is checked from SOURCE (a draft) placed at REL in the fixture; the live lib is not touched."""
import os, re, shutil, signal, socket, subprocess, sys, time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LIVE = ROOT / "nightmare3_fluffos_v2/lib"
BIN = ROOT / "nightmare3_fluffos_v2/bin"
PORT, ADDR = 47322, 47399

def main():
    if len(sys.argv) < 3:
        print(__doc__); sys.exit(2)
    fix = Path(sys.argv[1]).resolve()
    files, overlay = [], {}
    for a in sys.argv[2:]:
        rel, _, src = a.partition("=")
        rel = rel.lstrip("/")
        if ".." in rel.split("/") or not rel.endswith(".c"):
            print("REFUSED: not a lib .c path:", rel); sys.exit(2)
        files.append(rel)
        if src: overlay[rel] = Path(src)
    s = socket.socket(); s.settimeout(1)
    try:
        s.connect(("127.0.0.1", 1122)); print("REFUSED: port 1122 reachable, not isolated (use unshare -rn)"); sys.exit(2)
    except OSError: pass
    finally: s.close()
    fl = fix / "lib"
    if fix.exists(): shutil.rmtree(fix)
    fl.mkdir(parents=True)
    subprocess.check_call(["rsync", "-a", "--exclude", "/secure/save", "--exclude", "/log", "--exclude", "/realms",
                           "--exclude", "/daemon/save", "--exclude", "/tmp", "--exclude", "/docs",
                           str(LIVE) + "/", str(fl) + "/"])
    for rel in ("secure/save/users", "secure/save/postal", "secure/save/binary", "secure/tmp", "log/adm", "log/errors",
                "log/open", "log/watch", "realms", "daemon/save", "adm/tmp", "tmp"):
        (fl / rel).mkdir(parents=True, exist_ok=True)
    for rel, src in overlay.items():
        (fl / rel).parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(src, fl / rel)
    pc = fl / "secure/cfg/preload.cfg"
    lines = ["# " + l if l.strip() == "/daemon/intermud" else l for l in pc.read_text().split("\n")]
    pc.write_text("\n".join(lines).rstrip("\n") + "\n" + "\n".join("/" + f[:-2] for f in files) + "\n")
    (fl / "secure/cfg/groups.cfg").write_text("(SECURE) \n(ASSIST) \n(AMBASSADOR) \n")
    (fix / "bin").mkdir()
    for b in ("driver", "addr_server"):
        shutil.copy(BIN / b, fix / "bin" / b); os.chmod(fix / "bin" / b, 0o755)
    cfg = (BIN / "mudos.cfg").read_text()
    cfg = cfg.replace("port number : 1122", f"port number : {PORT}").replace("address server port : 1199", f"address server port : {ADDR}")
    cfg = cfg.replace(str(LIVE), str(fl)).replace(str(BIN), str(fix / "bin"))
    assert str(LIVE) not in cfg and "1122" not in cfg
    (fix / "bin/mudos.cfg").write_text(cfg)
    addr = subprocess.Popen([str(fix / "bin/addr_server"), str(ADDR)], cwd=fix / "bin",
                            stdout=open(fix / "bin/addr.out", "a"), stderr=subprocess.STDOUT)
    drv = subprocess.Popen([str(fix / "bin/driver"), str(fix / "bin/mudos.cfg")], cwd=fix / "bin",
                           stdout=open(fix / "bin/driver.out", "a"), stderr=subprocess.STDOUT)
    up = False
    for _ in range(160):
        s = socket.socket(); s.settimeout(0.5)
        try:
            s.connect(("127.0.0.1", PORT)); up = True; break
        except OSError: time.sleep(0.5)
        finally: s.close()
    time.sleep(3)
    req = fl / "secure/tmp/stop.request"
    if drv.poll() is None and (fl / "secure/daemon/stop_d.c").exists():
        req.write_text("")
        try: drv.wait(15)
        except subprocess.TimeoutExpired: pass
    if drv.poll() is None:
        drv.send_signal(signal.SIGHUP)
        try: drv.wait(10)
        except subprocess.TimeoutExpired: drv.kill()
    addr.terminate()
    print("driver came up:", up)
    out = (fix / "bin/driver.out").read_text(errors="replace")
    bad = 0
    for f in files:
        obj = "/" + f[:-2]
        ok = ("Preloading: " + obj + "...") in out and not re.search(r"Got error[^\n]*when loading " + re.escape(obj) + r"'", out)
        bad += not ok
        print("COMPILE", "PASS" if ok else "FAIL", f)
    errs = [p for p in (fl / "log/errors").rglob("*") if p.is_file() and p.stat().st_size]
    for p in errs: print("--", p.relative_to(fl), "\n" + p.read_text(errors="replace")[-800:])
    print("log/errors:", "none" if not errs else len(errs))
    sys.exit(1 if bad or errs else 0)

main()
