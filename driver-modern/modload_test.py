"""Modern driver library-load check (suite modload, worktree moddriver-20261125). Run ONLY inside `unshare -rn`.
Usage: modload_test.py <fresh run dir> load

Two throwaway trees, each an rsync of the CURRENT live lib without saves, logs, realms, tmp or any .o file:
  A. live lib                                   -> FluffOS 2.9 (copy of nightmare3_fluffos_v2/bin/driver)
  M. live lib + this worktree's lib/ overlay     -> modern FluffOS built by evidence/build.sh (2.9-parity options)
     with cfg/aethermud-modern.cfg.in (2.9-pinned runtime config).
No mechanical transform: the modern build keeps static, status and ref as 2.9 does. The overlay (docs/files.txt,
possibly empty) holds only compatibility fixes meant to be installed on 2.9 as well; tree A is the live lib
without it, so the overlay is also checked on 2.9 (tree B, live lib + overlay on 2.9) when it is not empty.
A fixture-only loader (/secure/daemon/zz_compile_check.c) loads every .c file, one per call_out. A crash is
recorded for the file being loaded and the run resumes (at most 5 restarts per tree).
"Active" = loads in tree A. Nothing touches the live lib, live saves, port 1122 or the network."""
import hashlib, os, re, shutil, socket, subprocess, sys, time
from pathlib import Path

RUN = Path(sys.argv[1]); MODE = sys.argv[2] if len(sys.argv) > 2 else ""
ROOT = Path(__file__).resolve().parents[1]
LIVE = ROOT / "nightmare3_fluffos_v2/lib"
WT = ROOT / "driver-modern"
OLD_BIN = ROOT / "nightmare3_fluffos_v2/bin"
MODERN = WT / "build/src/driver"
CFG_IN = WT / "aethermud-modern.cfg.in"
PORT, ADDR = 47522, 47599

R = []
def rec(k, v, d=""):
    v = bool(v); R.append((k, v)); print("RESULT", "PASS" if v else "FAIL", k, "::", str(d).replace("\n", " | ")[-500:], flush=True)
def setup_fail(why):
    print("SETUP FAILURE (not a gameplay result):", why, flush=True); sys.exit(3)
def sha(p): return hashlib.sha256(Path(p).read_bytes()).hexdigest()

def isolated():
    ifs = subprocess.check_output(["ip", "-br", "addr"], text=True).strip()
    s = socket.socket(); s.settimeout(1)
    try:
        s.connect(("127.0.0.1", 1122)); return False, "1122 reachable"
    except OSError: pass
    finally: s.close()
    return ifs.startswith("lo") and len(ifs.splitlines()) == 1, ifs

ok, why = isolated(); print("isolated", ok, why, "mode", MODE, flush=True)
if not ok or MODE != "load": sys.exit(2)
if not MODERN.is_file(): setup_fail("modern driver binary missing: " + str(MODERN))
print("MODERN DRIVER", MODERN, sha(MODERN), flush=True)
print("MODERN CONFIG", CFG_IN, sha(CFG_IN), flush=True)
FT = WT / "docs/files.txt"
OVERLAY = [l.strip() for l in FT.read_text().splitlines() if l.strip()] if FT.is_file() else []
print("PLAN 6", flush=True)

LOADER = r'''/* Fixture-only loader: loads every file listed in /tmp/compile_list, one per call_out. */
private string *files;
void load_one(int i);
void finish();
void create() {
    string s;
    int i;
    s = read_file("/tmp/compile_list");
    files = s ? explode(s, "\n") - ({ "" }) : ({});
    write_file("/tmp/compile_check.out", "START " + sizeof(files) + "\n");
    for(i = 0; i < sizeof(files); i++) call_out("load_one", 2 + i / 5, i);
    call_out("finish", 4 + sizeof(files) / 5);
}
void load_one(int i) {
    string f, err;
    object ob;
    f = files[i];
    write_file("/tmp/compile_check.out", "TRY " + f + "\n");
    if(find_object(f)) { write_file("/tmp/compile_check.out", "OK " + f + "\n"); return; }
    err = catch(ob = load_object(f));
    if(err || !ob) write_file("/tmp/compile_check.out", "FAIL " + f + " :: " +
        replace_string(err ? err : "no object", "\n", " ") + "\n");
    else write_file("/tmp/compile_check.out", "OK " + f + "\n");
}
void finish() { write_file("/tmp/compile_check.out", "DONE\n"); }
'''
# 2.9 semantics kept by the modern build: static variable = not saved; status and ref usable as before.
PROBE = '''/* Fixture-only probe: static variable not saved, ordinary saved; status type; ref as a name. */
static int probe_static;
int probe_saved;
status probe_flag;
int add_ref(int ref) { return ref + 1; }
void create() {
    probe_static = 41;
    probe_saved = add_ref(41);
    probe_flag = 1;
    save_object("/tmp/parity_probe");
}
'''

def build_tree(name, overlay):
    t = RUN / name; fl = t / "lib"
    if t.exists(): shutil.rmtree(t)
    fl.mkdir(parents=True)
    subprocess.check_call(["rsync", "-a", "--exclude", "/secure/save", "--exclude", "/log", "--exclude", "/realms",
                           "--exclude", "/daemon/save", "--exclude", "/tmp", "--exclude", "/docs", str(LIVE) + "/", str(fl) + "/"])
    for p in fl.rglob("*.o"):
        if p.is_file(): p.unlink()
    for base in ("secure/save", "daemon/save", "log"):
        for d in (LIVE / base).rglob("*"):
            if d.is_dir() and not d.is_symlink(): (fl / d.relative_to(LIVE)).mkdir(parents=True, exist_ok=True)
        (fl / base).mkdir(parents=True, exist_ok=True)
    for rel in ("realms", "tmp", "adm/tmp", "secure/tmp", "log/errors", "log/open"):
        (fl / rel).mkdir(parents=True, exist_ok=True)
    assert not [p for p in (fl / "secure/save").rglob("*") if p.is_file()], "save data copied"
    pc = fl / "secure/cfg/preload.cfg"
    pc.write_text("\n".join("# " + l if l.strip() == "/daemon/intermud" else l for l in pc.read_text().split("\n")))
    (fl / "secure/cfg/groups.cfg").write_text("(SECURE) \n(ASSIST) \n(AMBASSADOR) \n")
    if overlay:
        for f in OVERLAY:
            (fl / f).parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(WT / "lib" / f, fl / f)
            print("OVERLAY moddriver-20261125", f, sha(fl / f), flush=True)
    (fl / "secure/daemon/zz_parity_probe.c").write_text(PROBE)
    files = sorted("/" + str(p.relative_to(fl))[:-2] for p in fl.rglob("*.c")
                   if not str(p.relative_to(fl)).startswith(("secure/save", "daemon/save", "log/", "tmp/")))
    files = ["/secure/daemon/zz_parity_probe"] + [f for f in files if f not in ("/secure/daemon/zz_parity_probe",)]
    (fl / "tmp/compile_list").write_text("\n".join(files) + "\n")
    (fl / "secure/daemon/zz_compile_check.c").write_text(LOADER)
    with open(pc, "a") as f: f.write("\n/secure/daemon/zz_compile_check\n")
    return t, files

def cfg29(t):
    (t / "bin").mkdir(exist_ok=True)
    for b in ("driver", "addr_server"):
        shutil.copy(OLD_BIN / b, t / "bin" / b); os.chmod(t / "bin" / b, 0o755)
    c = (OLD_BIN / "mudos.cfg").read_text()
    c = c.replace("port number : 1122", f"port number : {PORT}").replace("address server port : 1199", f"address server port : {ADDR}")
    c = c.replace(str(LIVE), str(t / "lib")).replace(str(OLD_BIN), str(t / "bin"))
    assert str(LIVE) not in c and "1122" not in c and max(len(l) for l in c.splitlines()) < 118
    (t / "bin/mudos.cfg").write_text(c)
    return [str(t / "bin/driver"), str(t / "bin/mudos.cfg")]

def cfgmod(t):
    (t / "bin").mkdir(exist_ok=True)
    c = CFG_IN.read_text().replace("@MUDLIB@", str(t / "lib")).replace("@PORT@", str(PORT))
    assert "@" not in c.replace("<global.h>", "") and "1122" not in c
    assert max(len(l) for l in c.splitlines()) < 118, "modern config parser stops at lines of 120 characters"
    (t / "bin/modern.cfg").write_text(c)
    return [str(MODERN), str(t / "bin/modern.cfg")]

def run_tree(t, files, cmd, addr):
    out = t / "lib/tmp/compile_check.out"; res = {}; crashes = []; restarts = 0; drvlog = t / "bin/driver.out"
    while True:
        a = subprocess.Popen([str(t / "bin/addr_server"), str(ADDR)], cwd=t / "bin", stdout=open(t / "bin/addr.out", "a"),
                             stderr=subprocess.STDOUT) if addr else None
        d = subprocess.Popen(cmd, cwd=t / "bin", stdout=open(drvlog, "a"), stderr=subprocess.STDOUT,
                             stdin=subprocess.DEVNULL)
        deadline = time.time() + 120 + len(files) / 5 * 1.6
        done = False
        while time.time() < deadline:
            if out.exists() and out.read_text(errors="replace").rstrip().endswith("DONE"): done = True; break
            if d.poll() is not None: break
            time.sleep(2)
        for p in (d, a):
            if p and p.poll() is None:
                p.terminate()
                try: p.wait(10)
                except subprocess.TimeoutExpired: p.kill()
        text = out.read_text(errors="replace") if out.exists() else ""
        last = None
        for line in text.splitlines():
            if line.startswith("TRY "): last = line[4:]
            elif line.startswith("OK "): res[line[3:]] = "OK"; last = None
            elif line.startswith("FAIL "):
                f, _, e = line[5:].partition(" :: "); res[f] = "FAIL " + e; last = None
        if done: break
        restarts += 1
        if last: res[last] = "CRASH (driver exited while loading this file)"; crashes.append(last)
        remaining = [f for f in files if f not in res]
        if restarts > 5 or not remaining or (last is None and not text):
            return res, crashes, False, restarts
        (t / "lib/tmp/compile_list").write_text("\n".join(remaining) + "\n")
        out.rename(out.with_suffix(f".part{restarts}"))
    return res, crashes, True, restarts

def preload_errors(t):
    txt = (t / "bin/driver.out").read_text(errors="replace") if (t / "bin/driver.out").exists() else ""
    return [l.strip() for l in txt.splitlines() if re.search(r"Got error|Error in loading|failed to load|Failed to load", l)][:20]

def probe_ok(t):
    o = t / "lib/tmp/parity_probe.o"
    if not o.exists(): return False, "no /tmp/parity_probe.o"
    s = o.read_text(errors="replace")
    return (re.search(r"^probe_saved 42$", s, re.M) is not None and re.search(r"^probe_flag 1$", s, re.M) is not None
            and "probe_static" not in s), s.strip()[-160:]

def summary(res):
    bad = {f: v for f, v in res.items() if v != "OK"}
    keys = {}
    for f, v in bad.items():
        k = re.sub(r"'[^']*'|/[\w/.]+|line \d+", "X", v)[:70]; keys.setdefault(k, []).append(f)
    return {k: (len(v), v[:4]) for k, v in sorted(keys.items(), key=lambda x: -len(x[1]))}

def login_prompt(t, cmd):
    """Boot the tree without the loader and read the greeting of one telnet connection."""
    pc = t / "lib/secure/cfg/preload.cfg"
    pc.write_text(pc.read_text().replace("\n/secure/daemon/zz_compile_check\n", "\n"))
    d = subprocess.Popen(cmd, cwd=t / "bin", stdout=open(t / "bin/driver.login.out", "a"), stderr=subprocess.STDOUT,
                         stdin=subprocess.DEVNULL)
    got = ""; deadline = time.time() + 90
    try:
        while time.time() < deadline and d.poll() is None and "name do you wish" not in got:
            try:
                s = socket.create_connection(("127.0.0.1", PORT), timeout=3); s.settimeout(3); buf = b""
                end = time.time() + 15
                while time.time() < end and b"name do you wish" not in buf:
                    try:
                        chunk = s.recv(4096)
                        if not chunk: break
                        buf += chunk
                    except socket.timeout: pass
                s.close(); got = buf.decode("latin-1", "replace")
            except OSError: time.sleep(2)
    finally:
        if d.poll() is None:
            d.terminate()
            try: d.wait(10)
            except subprocess.TimeoutExpired: d.kill()
    return "name do you wish" in got, re.sub(r"[\x00-\x1f\xff\xfb-\xfe]+", " ", got)[-200:]

# A: live lib on 2.9 (reference)
tA, filesA = build_tree("A_live29", False)
resA, crA, doneA, rsA = run_tree(tA, filesA, cfg29(tA), True)
active = sorted(f for f, v in resA.items() if v == "OK" and f != "/secure/daemon/zz_parity_probe")
rec("M01 2.9, live lib: the loader finishes; the active set is every file that loads",
    doneA and len(active) > 1000, f"{len(active)} of {len(filesA)} load; restarts {rsA}; crashes {crA[:3]}; not loading: {summary(resA)}")
if not doneA: setup_fail(f"tree A did not finish (restarts {rsA}); see A_live29/bin/driver.out")

# B: live lib + overlay on 2.9 (only meaningful with an overlay)
if OVERLAY:
    tB, filesB = build_tree("B_overlay29", True)
    resB, crB, doneB, rsB = run_tree(tB, filesB, cfg29(tB), True)
    lostB = [f for f in active if resB.get(f) != "OK"]
    fixedB = [f for f in OVERLAY if f.endswith(".c") and resB.get("/" + f[:-2]) != "OK"]
    rec("M02 2.9, live lib + compatibility overlay: every active file still loads and every overlay file loads",
        doneB and not lostB and not fixedB, (len(OVERLAY), "lost", [(f, resB.get(f, "not reached")[:90]) for f in lostB[:8]],
                                             "overlay not loading", fixedB[:8]))
else:
    rec("M02 2.9, live lib + compatibility overlay: every active file still loads (no overlay yet: same as A)", True, "overlay empty")

# M: live lib + overlay on the modern driver
tM, filesM = build_tree("M_modern", True)
resM, crM, doneM, rsM = run_tree(tM, filesM, cfgmod(tM), False)
preM = preload_errors(tM)
rec("M03 modern: SimulEfun, master and every preload daemon load with no error; the loader finishes",
    doneM and not preM, (preM[:5], rsM, crM[:3]))
lostM = [f for f in active if resM.get(f) != "OK"]
rec("M04 modern: every active file loads",
    doneM and not lostM, (len(lostM), summary({f: resM.get(f, "not reached") for f in lostM})))
okp, dp = probe_ok(tM)
rec("M05 modern: 2.9 semantics kept: static variable not saved, ordinary saved, status type, ref as a name", okp, dp)
okl, dl = login_prompt(tM, cfgmod(tM))
rec("M06 modern: the live lib accepts a telnet connection and asks for a name", okl, dl)

extraM = sorted(f for f, v in resM.items() if v == "OK" and f not in active and f != "/secure/daemon/zz_parity_probe")
print("MODERN ONLY (load on modern, not on 2.9):", len(extraM), extraM[:20], flush=True)
print("RESIDUAL modern failures (active files):", flush=True)
for f in lostM: print("  ", f, "::", resM.get(f, "not reached")[:200], flush=True)
print("SUMMARY", MODE, sum(v for _, v in R), "/", len(R), flush=True)
