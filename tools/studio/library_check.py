#!/usr/bin/env python3
"""Offline checks of tools/studio/library.py on a DISPOSABLE lib tree. Never reads or writes the real lib.
Usage: python3 -I library_check.py [path/to/library.py]"""
import json, os, subprocess, sys, tempfile, hashlib
from pathlib import Path
LP = Path(sys.argv[1] if len(sys.argv) > 1 else Path(__file__).resolve().parent / "library.py")
P = F = 0
def check(n, ok, d=""):
    global P, F
    P, F = (P + 1, F) if ok else (P, F + 1)
    print(("PASS " if ok else "FAIL ") + n + ("" if ok or not d else " :: " + str(d)[:400]))
tmp = Path(tempfile.mkdtemp(prefix="amlib-")); L = tmp / "lib"
def w(rel, text): f = L / rel; f.parent.mkdir(parents=True, exist_ok=True); f.write_text(text)
w("domains/Town/rooms/square.c", "#include <std.h>\ninherit ROOM;\nvoid create() { ::create(); }\n")
w("domains/Town/npcs/guard.c", "#include <std.h>\ninherit MONSTER;\n")
w("domains/Town/obj/sword.c", '#include <std.h>\ninherit WEAPON;\n')
w("domains/Town/obj/vest.c", '#include <std.h>\ninherit "/std/armour";\n')
w("domains/Town/obj/ring.c", '#include <std.h>\ninherit OBJECT;\n')
w("domains/Town/town.h", "#define X 1\n")
w("domains/Town/notes.txt", "notes\n")
w("domains/Town/data.o", "#/std/user.c\npassword \"x\"\n")
w("realms/someone/workroom.c", "inherit ROOM;\n")
w("daemon/save/economy.o", "x\n"); w("daemon/help.c", "inherit DAEMON;\n")
w("secure/save/users/a/abc.o", "password \"x\"\n"); w("secure/cmds/adm/_x.c", "x\n")
w("log/runtime", "x\n"); w("doc/help/user/score", "Score help\n")
w("domains/Town/big.c", "/*" + "x" * (300 * 1024) + "*/\n")
(L / "domains/Town/link").symlink_to(L / "secure")
(L / "domains/Linked").symlink_to(L / "domains/Town")
def run(*a):
    r = subprocess.run([sys.executable, "-I", str(LP), *a], capture_output=True, text=True, env=os.environ | {"AMS_LIBRARY_TEST_LIB": str(L)})
    try: return r.returncode, json.loads(r.stdout)
    except ValueError: return r.returncode, {"raw": r.stdout + r.stderr}
c, o = run("roots")
check("L01 roots lists only the browsable folders present (no secure, log, save)", c == 0 and o["roots"] == ["domains", "realms", "daemon", "doc"], o)
c, o = run("list", "domains/Town")
names = {f["name"]: f["kind"] for f in o.get("files", [])}
check("L02 list gives folders and files with kinds: room, npc, weapon, armor, object, header, text",
      c == 0 and o["dirs"] == ["npcs", "obj", "rooms"] and names.get("town.h") == "header" and names.get("notes.txt") == "text", o)
c1, o1 = run("list", "domains/Town/rooms"); c2, o2 = run("list", "domains/Town/npcs"); c3, o3 = run("list", "domains/Town/obj")
k = {f["name"]: f["kind"] for f in o1["files"] + o2["files"] + o3["files"]}
check("L03 kinds come from the inherit line", k == {"square.c": "room", "guard.c": "npc", "sword.c": "weapon", "vest.c": "armor", "ring.c": "object"}, k)
check("L04 .o save files and symlinks are never listed", "data.o" not in names and "link" not in names and "link" not in o["dirs"], o)
c, o = run("show", "domains/Town/rooms/square.c")
check("L05 show returns the exact text, size and sha256", c == 0 and o["text"] == (L / "domains/Town/rooms/square.c").read_text()
      and o["sha256"] == hashlib.sha256((L / "domains/Town/rooms/square.c").read_bytes()).hexdigest() and not o["truncated"], o)
c, o = run("show", "domains/Town/big.c")
check("L06 a file over 256 KB is shown truncated and says so", c == 0 and o["truncated"] and len(o["text"]) == 256 * 1024, (c, o.get("truncated")))
refusals = [("show", "domains/Town/data.o"), ("list", "secure"), ("show", "secure/save/users/a/abc.o"), ("list", "daemon/save"),
            ("show", "log/runtime"), ("list", "domains/../secure"), ("show", "/etc/passwd"), ("list", "domains/Town/link"),
            ("list", "domains/Linked"), ("show", "domains/Linked/rooms/square.c"), ("list", "domains/Town;ls"), ("list", "")]
bad = [(a, o) for a in refusals for c, o in [run(*a)] if c == 0 or o.get("ok")]
check("L07 refused: .o files, /secure, saves, logs, '..', absolute paths, symlinks anywhere on the way, shell characters, empty", not bad, bad)
before = {str(p): p.stat().st_mtime for p in L.rglob("*") if not p.is_symlink()}
for a in [("roots",), ("list", "domains/Town"), ("show", "domains/Town/rooms/square.c")]: run(*a)
after = {str(p): p.stat().st_mtime for p in L.rglob("*") if not p.is_symlink()}
check("L08 nothing is written: the tree is unchanged after every verb", before == after)
c, o = run("list", "domains/Town/rooms/square.c")
check("L09 list of a file and show of a folder are refused", c != 0 and run("show", "domains/Town")[0] != 0, o)
w("domains/review/mine/a.c", "x\n"); w("domains/sandbox/old/b.c", "x\n"); w("domains/Town/bad-name/c.c", "x\n")
before = {str(p): p.stat().st_mtime for p in L.rglob("*") if not p.is_symlink()}
c, o = run("areas")
after = {str(p): p.stat().st_mtime for p in L.rglob("*") if not p.is_symlink()}
check("L10 areas lists every domains/ folder with .c files and its count, sorted; symlinked folders, review, sandbox and names copy-source refuses are left out; nothing is written",
      c == 0 and o.get("areas") == [{"dir": "domains/Town", "files": 1}, {"dir": "domains/Town/npcs", "files": 1}, {"dir": "domains/Town/obj", "files": 3},
                                    {"dir": "domains/Town/rooms", "files": 1}] and before == after, o)
import shutil; shutil.rmtree(tmp, ignore_errors=True)
print(f"SUMMARY library checks {P} / {P + F}"); sys.exit(0 if F == 0 else 1)
