#!/usr/bin/env python3
"""Studio library browser, Fedora side (library-20261129; owner approval 2026-11-29). READ ONLY: lists and shows the game's
code folders so Studio can browse them. Never writes, never runs anything in the game.
Usage (from Studio over SSH, through tools/studio/library.sh):
  library.sh roots            the top folders Studio may browse
  library.sh list <path>      folders and files in <path> (relative to the lib), each file with size and kind
  library.sh show <path>      one file's text (at most 256 KB), size and sha256
  library.sh areas            every folder below domains/ that holds .c files, with the count (names and counts only;
                              Studio 1.8.1 Area Editor). Only names review.sh copy-source accepts; review and sandbox left out
Output is one JSON object. Paths are relative to the configured library, letters, digits, _ . - / and spaces only.
Refused: '..', absolute paths, any symlink on the way, anything outside the allowed roots, every save, log and temp folder,
the whole /secure tree, and .o files (save data format). Delegated defaults 2026-11-29, owner may override."""
import hashlib, json, os, re, stat, sys
from pathlib import Path

LIB = Path(os.environ.get("AMS_LIBRARY_TEST_LIB") or os.environ.get("STUDIO_LIB") or (Path(__file__).resolve().parents[2] / "lib"))
# AMS_LIBRARY_TEST_LIB: library_check.py only (a disposable tree); Studio passes no environment.
ROOTS = ("domains", "realms", "cmds", "daemon", "obj", "std", "include", "doc", "news", "www")
DENY = ("daemon/save", "secure", "log", "tmp", "ftp", "estates", "save", "adm")   # never listed or shown
NAME_RE = re.compile(r"^[A-Za-z0-9_.\- ]+(/[A-Za-z0-9_.\- ]+)*$")
MAX_SHOW = 256 * 1024
MAX_LIST = 3000

def out(o, code=0):
    print(json.dumps(o, sort_keys=True)); sys.exit(code)

def checked(rel):
    """The real path for rel, or an error sentence. Every component is lstat-ed: no symlinks anywhere."""
    if rel in ("", "."): return None, "give a folder below the lib, for example domains/Praxis"
    if rel.startswith("/") or not NAME_RE.match(rel) or any(p in (".", "..") for p in rel.split("/")):
        return None, "bad path: letters, digits, _ . - and spaces only, relative to the lib, no '..'"
    parts = rel.split("/")
    if parts[0] not in ROOTS: return None, f"not a browsable folder: {parts[0]} (allowed: {', '.join(ROOTS)})"
    if any(rel == d or rel.startswith(d + "/") for d in DENY): return None, "that folder is never browsed (saves, logs, temp or secure)"
    p = LIB
    for part in parts:
        p = p / part
        try: st = os.lstat(p)
        except FileNotFoundError: return None, f"no such file or folder: {rel}"
        if stat.S_ISLNK(st.st_mode): return None, f"refused: {rel} goes through a symbolic link"
    return p, None

INHERIT = re.compile(r'^\s*inherit\s+("([^"]+)"|(\w+))\s*;', re.M)
def kind(p):
    n = p.name
    if n.endswith(".h"): return "header"
    if not n.endswith(".c"): return "text"
    try: head = p.open("r", errors="replace").read(8000)
    except OSError: return "unreadable"
    inh = " ".join((m.group(2) or m.group(3) or "") for m in INHERIT.finditer(head)).lower()
    if re.search(r"\b(room|vault|pier|virtual)\b|/std/room|castle_room", inh): return "room"
    if re.search(r"monster|rifts_npc|rifts_pet|barkeep|vendor|companion", inh): return "npc"
    if "weapon" in inh: return "weapon"
    if "armour" in inh or "armor" in inh: return "armor"
    if "daemon" in inh: return "daemon"
    return "object"

def cmd_roots():
    out({"ok": True, "roots": [r for r in ROOTS if (LIB / r).is_dir() and not (LIB / r).is_symlink()]})

def cmd_list(rel):
    p, err = checked(rel.rstrip("/"))
    if err: out({"ok": False, "error": err}, 2)
    if not stat.S_ISDIR(os.lstat(p).st_mode): out({"ok": False, "error": "not a folder"}, 2)
    dirs, files = [], []
    for e in sorted(os.scandir(p), key=lambda e: e.name.lower()):
        r = rel.rstrip("/") + "/" + e.name
        if e.is_symlink() or e.name.startswith(".") or not NAME_RE.match(e.name): continue
        if any(r == d or r.startswith(d + "/") for d in DENY): continue
        if e.is_dir(follow_symlinks=False): dirs.append(e.name)
        elif e.is_file(follow_symlinks=False) and not e.name.endswith(".o"):
            files.append({"name": e.name, "size": e.stat(follow_symlinks=False).st_size, "kind": kind(Path(e.path))})
        if len(dirs) + len(files) >= MAX_LIST: break
    out({"ok": True, "path": rel.rstrip("/"), "dirs": dirs, "files": files, "capped": len(dirs) + len(files) >= MAX_LIST})

def cmd_show(rel):
    p, err = checked(rel)
    if err: out({"ok": False, "error": err}, 2)
    st = os.lstat(p)
    if not stat.S_ISREG(st.st_mode): out({"ok": False, "error": "not a file"}, 2)
    if p.name.endswith(".o"): out({"ok": False, "error": ".o files are save data and are never shown"}, 2)
    fd = os.open(p, os.O_RDONLY | os.O_NOFOLLOW)
    with os.fdopen(fd, "rb") as f: data = f.read(MAX_SHOW + 1)
    full = hashlib.sha256(p.read_bytes()).hexdigest() if st.st_size <= 8 * MAX_SHOW else ""
    if b"\0" in data[:4096]: out({"ok": False, "error": "binary file, not shown"}, 2)
    out({"ok": True, "path": rel, "size": st.st_size, "sha256": full, "kind": kind(p),
         "truncated": len(data) > MAX_SHOW, "text": data[:MAX_SHOW].decode("utf-8", errors="replace")})

COPY_RE = re.compile(r"^domains/[A-Za-z][A-Za-z0-9_]{0,40}(/[A-Za-z0-9_]{1,41}){0,5}$")   # = review.sh SRC_RE

def cmd_areas():
    root = LIB / "domains"
    if not root.is_dir() or root.is_symlink() or LIB.is_symlink(): out({"ok": False, "error": "lib/domains is missing or a symbolic link"}, 3)
    res = []
    def walk(p, rel):
        if not COPY_RE.match(rel) and rel != "domains": return
        if any(rel == d or rel.startswith(d + "/") for d in DENY): return
        try: ents = list(os.scandir(p))
        except OSError: return
        n = sum(1 for e in ents if e.name.endswith(".c") and e.is_file(follow_symlinks=False))
        if n and rel != "domains" and not (rel.lower() + "/").startswith(("domains/review/", "domains/sandbox/")):
            res.append({"dir": rel, "files": n})
        for e in ents:
            if e.is_dir(follow_symlinks=False): walk(e.path, rel + "/" + e.name)
    walk(root, "domains")
    out({"ok": True, "areas": sorted(res, key=lambda x: x["dir"])})

def main(a):
    if a == ["roots"]: cmd_roots()
    if a == ["areas"]: cmd_areas()
    if len(a) == 2 and a[0] == "list": cmd_list(a[1])
    if len(a) == 2 and a[0] == "show": cmd_show(a[1])
    out({"ok": False, "error": "usage: library.sh roots | list <path> | show <path> | areas"}, 2)

if __name__ == "__main__":
    main(sys.argv[1:])
