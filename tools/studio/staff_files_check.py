"""Offline check of the Studio 2.0 editor and file write requests in tools/studio/staff_endpoint.py (draft-*, file-*,
apply). Runs against a disposable lib and staging in a temporary folder, never the Fedora lib, staging or backups.
One compile check (F12) copies the live lib into run/cc-studio, as the real draft-check does.
Usage: python3 -I staff_files_check.py [path/to/staff_endpoint.py]"""
import hashlib, json, os, secrets, subprocess, sys, tempfile, time
from pathlib import Path
HERE = Path(__file__).resolve().parent
EP = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE / "staff_endpoint.py"
res = []
def check(name, ok, detail=""):
    res.append(bool(ok)); print(("PASS " if ok else "FAIL ") + name + ("" if ok else " :: " + str(detail)[:400]))
tmp = Path(tempfile.mkdtemp(prefix="files-"))
lib = tmp / "lib"; stg = tmp / "staging"; bak = tmp / "backups"; stg.mkdir(parents=True)
for d in ("domains/Praxis/adm", "domains/LoneStar", "realms/qcoding", "realms/qadmin", "std", "secure", "cmds/mortal", "daemon/save/studio"):
    (lib / d).mkdir(parents=True, exist_ok=True)
(lib / "domains/Praxis/room.c").write_text("/* old praxis */\n")
(lib / "domains/LoneStar/room.c").write_text("/* lonestar */\n")
(lib / "std/room.c").write_text("/* std */\n")
toks, lines = {}, []
for role, pos in (("admin", "arch"), ("coding", "creator"), ("domain", "domain_wiz"), ("rp", "rp_wiz"), ("apprentice", "apprentice")):
    t = secrets.token_hex(32); toks[role] = t
    dom = {"admin": "*", "domain": "Praxis"}.get(role, "-")
    lines.append(f"{hashlib.sha256(t.encode()).hexdigest()} q{role} {role} {pos} {dom} {int(time.time()) + 600}")
(stg / "sessions").write_text("\n".join(lines) + "\n")
env = dict(os.environ, STUDIO_BACKUPS=str(bak))
def run(verb, payload, timeout=60):
    p = subprocess.run([sys.executable, "-I", str(EP), "--lib", str(lib), "--staging", str(stg), "--require-fixture", verb],
                       input=json.dumps(payload), capture_output=True, text=True, timeout=timeout, env=env)
    try: return json.loads(p.stdout)
    except json.JSONDecodeError: return {"raw": p.stdout + p.stderr}
a, c, d, r, ap = toks["admin"], toks["coding"], toks["domain"], toks["rp"], toks["apprentice"]
new = "/* new praxis */\nvoid create() { }\n"
s = run("draft-save", {"token": d, "path": "domains/Praxis/room.c", "text": new})
check("F01 a domain wizard saves a draft in its own domain; the live file is unchanged",
      s.get("ok") and (lib / "domains/Praxis/room.c").read_text() == "/* old praxis */\n" and (stg / "drafts/qdomain/domains/Praxis/room.c").read_text() == new, s)
ref = {"other domain": run("draft-save", {"token": d, "path": "domains/LoneStar/room.c", "text": "x"}),
       "adm": run("draft-save", {"token": d, "path": "domains/Praxis/adm/x.c", "text": "x"}),
       "std (admin)": run("draft-save", {"token": a, "path": "std/room.c", "text": "x"}),
       "secure (admin)": run("draft-save", {"token": a, "path": "secure/x.c", "text": "x"}),
       "cmds (admin)": run("draft-save", {"token": a, "path": "cmds/mortal/_x.c", "text": "x"}),
       "rp": run("draft-save", {"token": r, "path": "domains/Praxis/x.c", "text": "x"}),
       "apprentice own realm": run("draft-save", {"token": ap, "path": "realms/qapprentice/x.c", "text": "x"}),
       "coding other realm": run("draft-save", {"token": c, "path": "realms/qadmin/x.c", "text": "x"}),
       "coding domains": run("draft-save", {"token": c, "path": "domains/Praxis/x.c", "text": "x"}),
       "save data": run("draft-save", {"token": a, "path": "domains/Praxis/save/x.c", "text": "x"}),
       ".o": run("draft-save", {"token": a, "path": "domains/Praxis/x.o", "text": "x"}),
       "dotdot": run("draft-save", {"token": a, "path": "domains/../std/room.c", "text": "x"}),
       "no session": run("draft-save", {"token": "0" * 64, "path": "domains/Praxis/x.c", "text": "x"})}
check("F02 the 2026-11-28 rules: other domain, adm/, std, secure, cmds, roleplay, apprentice, another realm, save data, .o, .. refused",
      all(v.get("ok") is False for v in ref.values()), {k: v for k, v in ref.items() if v.get("ok") is not False})
check("F03 a coding wizard writes its own realm; an admin writes domains and realms",
      run("draft-save", {"token": c, "path": "realms/qcoding/x.c", "text": "x"}).get("ok")
      and run("draft-save", {"token": a, "path": "realms/qcoding/y.c", "text": "y"}).get("ok")
      and run("draft-save", {"token": a, "path": "domains/LoneStar/z.c", "text": "z"}).get("ok"))
big = run("draft-save", {"token": a, "path": "domains/LoneStar/big.c", "text": "x" * (256 * 1024 + 1)})
check("F04 a draft over 256 KB is refused", big.get("ok") is False, big)
l = run("draft-load", {"token": d, "path": "domains/Praxis/room.c"})
l2 = run("draft-load", {"token": a, "path": "domains/Praxis/room.c"})
check("F05 draft-load returns the caller's own draft, or the live text when the caller has none",
      l.get("text") == new and l.get("draft") and l2.get("text") == "/* old praxis */\n" and not l2.get("draft"), (l, l2))
ls = run("draft-list", {"token": d})
check("F06 draft-list shows the caller's drafts and where its rank may write",
      [x["path"] for x in ls.get("drafts", [])] == ["domains/Praxis/room.c"] and ls.get("writable") == ["domains/Praxis"], ls)
df = run("draft-diff", {"token": d, "path": "domains/Praxis/room.c"})
check("F07 draft-diff is a unified diff of live against draft", "-/* old praxis */" in df.get("diff", "") and "+/* new praxis */" in df.get("diff", ""), df)
fr = run("file-request", {"token": d, "path": "domains/Praxis/room.c", "note": "new create"})
ident = fr.get("id", "")
check("F08 a write request is pending, with a snapshot of the draft", fr.get("ok") and fr.get("where") == "pending"
      and (stg / f"files/pending/{ident}.txt").read_text() == new, fr)
run("draft-save", {"token": d, "path": "domains/Praxis/room.c", "text": "/* edited after sending */\n"})
rv = run("review", {"token": a})
check("F09 the admin review list shows the file request with its path", any(p.get("op") == "file.write" and p.get("args", {}).get("path") == "domains/Praxis/room.c" for p in rv.get("pending", [])), rv)
check("F10 only an admin reviews or views a request", run("review", {"token": d}).get("ok") is False and run("file-view", {"token": d, "id": ident}).get("ok") is False)
fv = run("file-view", {"token": a, "id": ident})
check("F11 file-view shows the request as sent, not the draft edited later", "+/* new praxis */" in fv.get("diff", "") and "edited after" not in fv.get("diff", ""), fv)
ap_ = run("approve", {"token": a, "id": ident})
check("F12 approve moves it to approved; the live file is still unchanged",
      ap_.get("ok") and ap_.get("outcome") == "approve" and (stg / f"files/approved/{ident}.json").is_file()
      and (lib / "domains/Praxis/room.c").read_text() == "/* old praxis */\n", ap_)
st = run("file-status", {"token": d})
check("F13 the requester sees its request approved", any(x["id"] == ident and x["state"] == "approved" for x in st.get("requests", [])), st)
p = subprocess.run(["bash", str(HERE / "staff.sh"), "apply"], input=json.dumps({"id": ident}), capture_output=True, text=True,
                   env=dict(env, STUDIO_LIB=str(lib), STUDIO_STAGING=str(stg)))
check("F14 staff.sh does not offer apply", "usage" in p.stdout and (lib / "domains/Praxis/room.c").read_text() == "/* old praxis */\n", p.stdout)
ay = run("apply", {"id": ident})
backup = Path(ay.get("backup", "/nonexistent"))
check("F15 the owner's apply writes the live file, backs up the old one and gives the update command",
      ay.get("ok") and (lib / "domains/Praxis/room.c").read_text() == new and backup.read_text() == "/* old praxis */\n"
      and str(bak) in str(backup) and ay.get("update") == "update /domains/Praxis/room", ay)
check("F16 an applied request cannot be applied again", run("apply", {"id": ident}).get("ok") is False)
fr2 = run("file-request", {"token": d, "path": "domains/Praxis/room.c", "note": ""})
(stg / f"files/pending/{fr2['id']}.txt").write_text("/* tampered */\n")
tam = run("approve", {"token": a, "id": fr2["id"]})
check("F17 a request file changed after sending is refused at approval", tam.get("ok") is False and "changed" in tam.get("error", ""), tam)
fr3 = run("file-request", {"token": d, "path": "domains/Praxis/room.c", "note": ""})
rj = run("reject", {"token": a, "id": fr3["id"]})
check("F18 reject moves the request to done as rejected", rj.get("outcome") == "reject" and json.loads((stg / f"files/done/{fr3['id']}.json").read_text()).get("outcome") == "rejected", rj)
log = (stg / "requests.log").read_text()
check("F19 every save, request and decision is logged with character and rank, never a token",
      "qdomain domain draft-save domains/Praxis/room.c saved" in log and "file.write domains/Praxis/room.c pending" in log
      and "file.write domains/Praxis/room.c applied" in log and not any(t in log for t in toks.values()), log[-400:])
if "--no-compile" not in sys.argv:
    run("draft-save", {"token": a, "path": "domains/LoneStar/bad.c", "text": "void create() { int x }\n"})
    run("draft-save", {"token": a, "path": "domains/LoneStar/good.c", "text": "void create() { int x; x = 1; }\n"})
    bad = run("draft-check", {"token": a, "path": "domains/LoneStar/bad.c"}, timeout=330)
    good = run("draft-check", {"token": a, "path": "domains/LoneStar/good.c"}, timeout=330)
    check("F20 draft-check compiles the draft in a throwaway copy: a syntax error fails, a good file passes",
          bad.get("ok") and bad.get("pass") is False and good.get("ok") and good.get("pass") is True, (bad.get("output", bad)[-300:], good.get("output", good)[-300:]))
print(f"SUMMARY {sum(res)}/{len(res)}")
sys.exit(0 if all(res) else 1)
