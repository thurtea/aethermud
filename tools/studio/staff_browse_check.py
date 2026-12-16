"""Offline check of the studiobrowse-20261209 'browse' verb of tools/studio/staff_endpoint.py (read-only file and help
browser). Runs the staged endpoint against a disposable lib in a temporary folder (never the Fedora lib or staging).
Usage: python3 -I staff_browse_check.py [path/to/staff_endpoint.py]"""
import hashlib, json, os, re, secrets, shutil, subprocess, sys, tempfile, time
from pathlib import Path
HERE = Path(__file__).resolve().parent
EP = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE / "staff_endpoint.py"
res = []
def check(name, ok, detail=""):
    res.append(ok); print(("PASS " if ok else "FAIL ") + name + ("" if ok else " :: " + str(detail)[:300]))
tmp = Path(tempfile.mkdtemp(prefix="browse-"))
try:
    lib = tmp / "lib"; stg = tmp / "staging"; stg.mkdir(parents=True)
    for d in ("doc/help/user", "doc/help/creator", "domains/Praxis/save", "domains/Praxis/SAVE", "domains/LoneStar", "daemon/save",
              "secure/save/users/t", "log/errors", "std", "cmds/mortal", ".hidden", "realms/qapprentice", "realms/qadmin", "Log"):
        (lib / d).mkdir(parents=True, exist_ok=True)
    (lib / "doc/help/user/score").write_text("Syntax: score\n")
    (lib / "doc/help/creator/update").write_text("Syntax: update <file>\n")
    (lib / "std/room.c").write_text("/* room */\n")
    (lib / "std/big.c").write_text("x" * 262145)
    (lib / "std/blob.c").write_bytes(b"ab\0cd")
    (lib / "domains/Praxis/save/x.txt").write_text("save\n")
    (lib / "domains/Praxis/shop.o").write_text("save\n")
    (lib / "daemon/save/shops.o").write_text("save\n")
    (lib / "secure/save/users/t/test.o").write_text("password x\n")
    (lib / "log/errors/std").write_text("err\n")
    (lib / ".hidden/x").write_text("h\n")
    (tmp / "outside.txt").write_text("outside\n")
    (lib / "domains/Praxis/room.c").write_text("/* praxis */\n")
    (lib / "domains/LoneStar/room.c").write_text("/* lonestar */\n")
    (lib / "domains/Praxis/SAVE/x.c").write_text("case\n")
    (lib / "Log/x").write_text("case\n")
    (lib / "cmds/mortal/_look.c").write_text("/* look */\n")
    (lib / "realms/qapprentice/workroom.c").write_text("/* mine */\n")
    (lib / "realms/qadmin/workroom.c").write_text("/* admin */\n")
    os.link(lib / "secure/save/users/t/test.o", lib / "doc/help/user/innocent")
    os.symlink(tmp / "outside.txt", lib / "std/link.c")
    os.symlink(tmp, lib / "linkdir")
    toks = {}
    lines = []
    for role, pos in (("admin", "arch"), ("coding", "creator"), ("domain", "domain_wiz"), ("rp", "rp_wiz"), ("apprentice", "apprentice")):
        t = secrets.token_hex(32); toks[role] = t
        dom = {"admin": "*", "domain": "Praxis"}.get(role, "-")
        lines.append(f"{hashlib.sha256(t.encode()).hexdigest()} q{role} {role} {pos} {dom} {int(time.time()) + 600}")
    old = secrets.token_hex(32)
    lines.append(f"{hashlib.sha256(old.encode()).hexdigest()} qold admin arch - {int(time.time()) - 5}")
    (stg / "sessions").write_text("\n".join(lines) + "\n")
    def run(tok, path, lib_=lib):
        p = subprocess.run([sys.executable, "-I", str(EP), "--lib", str(lib_), "--staging", str(stg), "--require-fixture", "browse"],
                           input=json.dumps({"token": tok, "path": path}), capture_output=True, text=True, timeout=30)
        try: return json.loads(p.stdout)
        except json.JSONDecodeError: return {"raw": p.stdout + p.stderr}
    a = toks["admin"]
    top = run(a, "")
    names = [e["name"] for e in top.get("entries", [])]
    check("B01 the lib root lists folders, without secure, log, hidden names or symbolic links",
          top.get("ok") and names == ["cmds", "daemon", "doc", "domains", "realms", "std"], top)
    std = run(a, "std")
    check("B02 a folder lists files with sizes; symbolic links are left out",
          [e["name"] for e in std.get("entries", [])] == ["big.c", "blob.c", "room.c"] and std["entries"][2].get("size") == 11, std)
    f = run(a, "/std/room.c")
    check("B03 a text file is returned read only, leading slash allowed", f.get("ok") and f.get("text") == "/* room */\n" and f.get("dir") is False, f)
    h = run(toks["apprentice"], "doc/help/user/score")
    check("B04 every rank reads help (apprentice reads a help page)", h.get("text") == "Syntax: score\n", h)
    refusals = {
        "secure": run(a, "secure"), "secure/save": run(a, "secure/save/users/t/test.o"), "log": run(a, "log/errors/std"),
        "daemon/save": run(a, "daemon/save"), "save file": run(a, "daemon/save/shops.o"), "domain save": run(a, "domains/Praxis/save/x.txt"),
        ".o": run(a, "domains/Praxis/shop.o"), "dotdot": run(a, "doc/../secure"), "hidden": run(a, ".hidden/x"),
        "absolute escape": run(a, "//etc/passwd"), "case Log": run(a, "Log/x"), "case SAVE": run(a, "domains/Praxis/SAVE/x.c"),
    }
    check("B05 secure, log, save folders, .o files, .. and hidden names are refused for admin too",
          all(v.get("ok") is False for v in refusals.values()), {k: v for k, v in refusals.items() if v.get("ok") is not False})
    dsave = run(a, "daemon")
    check("B06 a listing leaves out save folders and .o files", "save" not in [e["name"] for e in dsave.get("entries", [])], dsave)
    dom = run(a, "domains/Praxis")
    check("B07 a domain listing leaves out its save folder (any case) and .o files", [e["name"] for e in dom.get("entries", [])] == ["room.c"], dom)
    check("B08 a symbolic link (file or folder) is not followed",
          run(a, "std/link.c").get("ok") is False and run(a, "linkdir/outside.txt").get("ok") is False)
    check("B09 a file over 256 KB and a binary file are refused",
          "256 KB" in str(run(a, "std/big.c").get("error")) and run(a, "std/blob.c").get("error") == "not a text file")
    check("B10 an expired session and an unknown token are refused",
          run(old, "std").get("error") == "no session" and run("0" * 64, "std").get("error") == "no session")
    # scope (proposal BROWSE_SCOPE): each rank above its level
    ap, rp, dm, cd = toks["apprentice"], toks["rp"], toks["domain"], toks["coding"]
    aroot = [e["name"] for e in run(ap, "").get("entries", [])]
    arealms = [e["name"] for e in run(ap, "realms").get("entries", [])]
    check("B14 apprentice: the root shows only doc and realms, realms only its own; its realm reads, another realm and std do not",
          aroot == ["doc", "realms"] and arealms == ["qapprentice"] and run(ap, "realms/qapprentice/workroom.c").get("ok")
          and run(ap, "realms/qadmin/workroom.c").get("error") == "outside your rank" and run(ap, "std/room.c").get("error") == "outside your rank"
          and run(ap, "domains").get("error") == "outside your rank", (aroot, arealms))
    check("B15 roleplay: domains and doc read, std and cmds do not",
          run(rp, "domains/LoneStar/room.c").get("ok") and run(rp, "std/room.c").get("error") == "outside your rank"
          and run(rp, "cmds/mortal/_look.c").get("error") == "outside your rank")
    dl = [e["name"] for e in run(dm, "domains").get("entries", [])]
    check("B16 domain: its own domain (from the game's access list), std and doc read; another domain and cmds do not",
          dl == ["Praxis"] and run(dm, "domains/Praxis/room.c").get("ok") and run(dm, "std/room.c").get("ok")
          and run(dm, "domains/LoneStar/room.c").get("error") == "outside your rank" and run(dm, "cmds/mortal/_look.c").get("error") == "outside your rank", dl)
    check("B17 coding and admin read the whole lib apart from the refused areas",
          run(cd, "cmds/mortal/_look.c").get("ok") and run(a, "realms/qapprentice/workroom.c").get("ok") and run(cd, "secure").get("ok") is False)
    tricks = ["%2e%2e/secure", "doc%2f..%2fsecure", "doc\\..\\secure", "SECURE/save", "Secure", "doc/help/../../secure",
              "std/room.c\x00", "\u0455ecure", "doc/help/user/score\nqadmin admin browse x read", "std/room.c ", "~/secure",
              "doc/./help", "realms/qadmin/../qapprentice/workroom.c"]
    tr = {t: run(ap if "realms" in t else a, t) for t in tricks}
    check("B18 encoded, backslash, case, unicode look-alike, NUL, newline and dot paths are refused",
          all(v.get("ok") is False for v in tr.values()) and run(a, ["std"]).get("ok") is False,
          {k: v for k, v in tr.items() if v.get("ok") is not False})
    inn = run(a, "doc/help/user/innocent")
    lst = [e["name"] for e in run(a, "doc/help/user").get("entries", [])]
    check("B19 a save file reached by another name (a hard link under doc) is neither listed nor read",
          inn.get("ok") is False and "innocent" not in lst and run(ap, "doc/help/user/innocent").get("ok") is False, (inn, lst))
    log2 = (stg / "requests.log").read_text() if (stg / "requests.log").exists() else ""
    check("B20 the read log has one line per read or refusal: no injected line, no token, no code",
          all(re.match(r"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d q[a-z]+ [a-z]+ browse( [A-Za-z0-9_./,+-]+ read| refused( rank| link)?)$", l) for l in log2.splitlines()) and not any(t in log2 for t in toks.values()) and "\\n" not in log2, log2[-300:])
    log = (stg / "requests.log").read_text() if (stg / "requests.log").exists() else ""
    check("B11 file reads and refusals are logged with character and rank; listings are not",
          "qadmin admin browse std/room.c read" in log and "qapprentice apprentice browse doc/help/user/score read" in log
          and "browse refused" in log and "browse std " not in log, log[-400:])
    live = Path(__file__).resolve().parents[2] / "nightmare3_fluffos_v2/lib"
    if not live.is_dir():
        live = Path("/home/thurtea/servers/am/nightmare3_fluffos_v2/lib")
    p = run(a, "", lib_=live)
    check("B12 --require-fixture refuses the production library", "refusing the production library" in str(p), p)
    sh = (HERE / "staff.sh").read_text()
    check("B13 staff.sh lists the browse verb and still refuses unknown verbs", re.search(r"^\s+[a-z|-]*\|browse(\|[a-z|-]*)?\) ;;$", sh, re.M) is not None and '*) echo' in sh)
finally:
    shutil.rmtree(tmp, ignore_errors=True)
print(f"SUMMARY staff browse checks {sum(res)} / {len(res)}")
