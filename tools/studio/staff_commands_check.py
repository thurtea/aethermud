"""Offline check of the 1.8.5 'commands' verb of tools/studio/staff_endpoint.py (read-only per-rank command reference).
Runs the staged endpoint against a disposable lib in a temporary folder (never the Fedora lib or staging)."""
import re, hashlib, json, os, secrets, shutil, subprocess, sys, tempfile, time
from pathlib import Path
HERE = Path(__file__).resolve().parent
EP = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE / "staff_endpoint.py"
def _am_root():
    """AM_ROOT: the repo root derived from this file's location; the AM_ROOT environment variable overrides it.
    Refuses unless the directory holds mud.sh and nightmare3_fluffos_v2/lib."""
    r = Path(os.environ.get("AM_ROOT") or Path(__file__).resolve().parents[2]).resolve()
    if not ((r / "mud.sh").is_file() and (r / "nightmare3_fluffos_v2/lib").is_dir()):
        print(f"REFUSED: {r} is not an AetherMUD root (needs mud.sh and nightmare3_fluffos_v2/lib)", file=sys.stderr)
        sys.exit(2)
    return r


LIVE = _am_root() / "nightmare3_fluffos_v2/lib"
res = []
def check(name, ok, detail=""):
    res.append(ok); print(("PASS " if ok else "FAIL ") + name + ("" if ok else " :: " + str(detail)[:300]))
tmp = Path(tempfile.mkdtemp(prefix="cmdref-"))
try:
    lib = tmp / "lib"; stg = tmp / "staging"; stg.mkdir(parents=True)
    for d in ("cmds/mortal", "secure/cmds/mortal", "cmds/skills", "cmds/qcs", "cmds/ambassador", "secure/cmds/ambassador",
              "cmds/hm", "cmds/adm", "secure/cmds/adm", "cmds/creator", "secure/cmds/creator", "secure/daemon"):
        (lib / d).mkdir(parents=True, exist_ok=True)
        (lib / d / ("_" + d.replace("/", "x") + ".c")).write_text("/* fixture */\n")
    (lib / "cmds/hm/notes.txt").write_text("not a command\n")
    os.symlink("/etc/passwd", lib / "cmds/hm/_linked.c")
    shutil.copy(LIVE / "secure/daemon/wiztools.c", lib / "secure/daemon/wiztools.c")
    toks = {}
    lines = []
    for role, pos in (("admin", "arch"), ("coding", "creator"), ("domain", "domain_wiz"), ("rp", "rp_wiz"), ("apprentice", "apprentice")):
        t = secrets.token_hex(32); toks[role] = t
        lines.append(f"{hashlib.sha256(t.encode()).hexdigest()} q{role} {role} {pos} - {int(time.time()) + 600}")
    old = secrets.token_hex(32); toks["expired"] = old
    lines.append(f"{hashlib.sha256(old.encode()).hexdigest()} qold admin arch - {int(time.time()) - 5}")
    (stg / "sessions").write_text("\n".join(lines) + "\n")
    def run(tok):
        p = subprocess.run([sys.executable, "-I", str(EP), "--lib", str(lib), "--staging", str(stg), "--require-fixture", "commands"],
                           input=json.dumps({"token": tok}), capture_output=True, text=True, timeout=30)
        try: return json.loads(p.stdout)
        except json.JSONDecodeError: return {"raw": p.stdout + p.stderr}
    r = {k: run(v) for k, v in toks.items()}
    dirs = {k: [g["dir"] for g in v.get("groups", [])] for k, v in r.items()}
    check("C01 admin: mortal, skills, qcs, ambassador, hm, adm and creator folders (std/living.c init_path)",
          dirs["admin"] == ["/cmds/mortal", "/secure/cmds/mortal", "/cmds/skills", "/cmds/qcs", "/cmds/ambassador",
                            "/secure/cmds/ambassador", "/cmds/hm", "/cmds/adm", "/secure/cmds/adm", "/cmds/creator", "/secure/cmds/creator"], dirs["admin"])
    check("C02 coding: qcs but no adm or creator folders", "/cmds/qcs" in dirs["coding"] and not any("adm" in d or "creator" in d for d in dirs["coding"]), dirs["coding"])
    check("C03 domain and rp: no qcs, adm or creator folders",
          all(not any(x in d for d in dirs[k] for x in ("qcs", "adm", "creator")) for k in ("domain", "rp")) and "/cmds/hm" in dirs["rp"], dirs)
    check("C04 tools come from wiztools.c: admin five tools, rp rp_skill_tool, tattoo_gun, skill_slip, domain staff_of_dominion, coding staff_of_creation",
          r["admin"].get("tools") == ["staff_of_demotion", "staff_of_dominion", "staff_of_creation", "rp_skill_tool", "tattoo_gun"]
          and r["rp"].get("tools") == ["rp_skill_tool", "tattoo_gun", "skill_slip"] and r["domain"].get("tools") == ["staff_of_dominion"]
          and r["coding"].get("tools") == ["staff_of_creation"], {k: r[k].get("tools") for k in ("admin", "rp", "domain", "coding")})
    hm = [g for g in r["rp"]["groups"] if g["dir"] == "/cmds/hm"][0]["commands"]
    check("C05 command names are the _name.c files on disk; other files and symbolic links are left out", hm == ["cmdsxhm"], hm)
    check("C06 an expired session and an unknown token are refused ('no session')",
          r["expired"].get("error") == "no session" and run("0" * 64).get("error") == "no session", (r["expired"], ))
    check("C07 a rank with no reference (apprentice) is refused, not guessed", r["apprentice"].get("ok") is False, r["apprentice"])
    log = (stg / "requests.log").read_text() if (stg / "requests.log").exists() else ""
    check("C08 every answered reference is logged with character, rank and operation", log.count("commands") >= 4, log[-300:])
    p = subprocess.run([sys.executable, "-I", str(EP), "--lib", str(LIVE), "--staging", str(stg), "--require-fixture", "commands"],
                       input=json.dumps({"token": toks["admin"]}), capture_output=True, text=True, timeout=30)
    check("C09 --require-fixture refuses the production library", "refusing the production library" in p.stdout, p.stdout)
    sh = (HERE / "staff.sh").read_text()
    check("C10 staff.sh lists the commands verb and still refuses unknown verbs", re.search(r"^\s+[a-z|-]*\|commands(\|[a-z|-]*)?\) ;;$", sh, re.M) is not None and '*) echo' in sh)
finally:
    shutil.rmtree(tmp, ignore_errors=True)
print(f"SUMMARY staff commands checks {sum(res)} / {len(res)}")
