"""Player wipe for a clean-slate playtest (owner order 2026-12-01). Run only through scripts/apply-playerwipe-20261201.sh.

  --check                       read only: lists every file it would remove (with the code that writes it), what it keeps,
                                and the bootstrap files it would arm; nothing is written
  (no argument)                 the wipe: refuses with players connected; stops the game; private verified backup
                                (tgz + sha256, every member hashed, a test restore into a temporary folder compared file
                                by file); removes the player data; arms the first-administrator bootstrap with a one-time
                                setup code (shown once, here); starts the game once
  --rollback backups/playerwipe-<stamp>.tgz [--check]
                                puts every backed-up file back, removes the armed bootstrap files, one stop and one start

Test mode (offline test only): PLAYERWIPE_ROOT = a disposable tree holding .disposable-test-tree and no driver,
PLAYERWIPE_FAKE_SERVICE = a shell file defining connections, svc_stop, svc_start, svc_wait_stopped, svc_wait_running."""
import os, sys, re, time, hashlib, secrets, subprocess, tarfile, tempfile, shutil, pathlib, fnmatch
from pathlib import Path


def _am_root():
    """AM_ROOT: the repo root derived from this file's location; the AM_ROOT environment variable overrides it.
    Refuses unless the directory holds mud.sh and nightmare3_fluffos_v2/lib."""
    r = Path(os.environ.get("AM_ROOT") or Path(__file__).resolve().parents[2]).resolve()
    if not ((r / "mud.sh").is_file() and (r / "nightmare3_fluffos_v2/lib").is_dir()):
        print(f"REFUSED: {r} is not an AetherMUD root (needs mud.sh and nightmare3_fluffos_v2/lib)", file=sys.stderr)
        sys.exit(2)
    return r


PROD = str(_am_root())
TAG = "playerwipe-20261201"
FAKE = os.environ.get("PLAYERWIPE_FAKE_SERVICE", "")


def die(m, code=2):
    print("REFUSED:", m); sys.exit(code)


if FAKE:
    r = os.environ.get("PLAYERWIPE_ROOT") or die("test mode needs PLAYERWIPE_ROOT")
    ROOT = pathlib.Path(r).resolve()
    if str(ROOT) in (PROD, str(Path(__file__).resolve().parents[2])): die("test mode is never allowed on the production tree")
    if not (ROOT / ".disposable-test-tree").exists(): die("test root is not marked disposable")
    if (ROOT / "nightmare3_fluffos_v2/bin/driver").exists(): die("test root contains a game driver")
else:
    if os.environ.get("PLAYERWIPE_ROOT"): die("PLAYERWIPE_ROOT is for offline tests only")
    ROOT = pathlib.Path(PROD)
L = ROOT / "nightmare3_fluffos_v2/lib"
W = ROOT / "worktrees" / TAG

# ---- what is player data, and where the code says so (lib-relative globs; ** = everything below) ----
WIPE = [
    ("secure/save/users/**", "characters: DIR_USERS (secure/include/dirs.h), std/user/autosave.c, secure/daemon/account_d.c"),
    ("secure/save/player_accounts/**", "accounts: secure/daemon/account_d.c:21 ACCT_DIR"),
    ("secure/save/postal/**", "mail folders: DIR_POSTAL, secure/daemon/folders.c, options.c"),
    ("secure/save/letters/**", "mail letters: DIR_LETTERS, secure/daemon/letters.c"),
    ("secure/save/boards/**", "board posts: DIR_BOARDS, secure/daemon/bboard.c"),
    ("secure/save/skill_grants/**", "pending skill grants: std/user.c, domains/adm/wiz_tools/skill_slip.c"),
    ("secure/save/skill_requests/**", "old skill request folder in secure/save"),
    ("secure/save/apprentice/players/**", "apprentice state: daemon/apprentice_d.c:13 PLAY_DIR"),
    ("secure/save/apprentice/submissions/**", "apprentice submissions: daemon/apprentice_d.c:12 SUB_DIR"),
    ("secure/save/daemons/mailqueue.o", "outgoing mail queue: SAVE_MAILQUEUE (secure/include/save.h:11), remotepost.c"),
    ("daemon/save/accounts/**", "bank accounts: DIR_ACCOUNTS (secure/include/dirs.h:8), secure/daemon/bank.c, users.c"),
    ("daemon/save/player_list.o", "player list: SAVE_PLAYER_LIST (save.h:15), secure/daemon/player.c"),
    ("daemon/save/shops.o", "player vendor stalls: SAVE_SHOPS (save.h:9), daemon/shop_d.c"),
    ("daemon/save/lockers.o", "player lockers: daemon/locker_d.c:14"),
    ("daemon/save/wanted_d.o", "bounties and infamy: daemon/wanted_d.c:15"),
    ("daemon/save/studio/**", "Studio login codes and staff requests: daemon/studio_d.c:13"),
    ("daemon/save/testchar_d.o", "test character designations: daemon/testchar_d.c:17"),
    ("daemon/save/skill_request_d.o", "skill requests: daemon/skill_request_d.c"),
    ("daemon/save/faction_d.o", "player faction standings: daemon/faction_d.c (faction definitions are rebuilt by _init_factions)"),
    ("daemon/save/guild_d.o", "player guilds: daemon/guild_d.c"),
    ("daemon/save/multi.o", "multi-character links: SAVE_MULTI, daemon/multi.c"),
    ("daemon/save/votes/**", "elections and votes: VOTE_SAVE, daemon/voting.c"),
    ("daemon/save/estates.o", "estates: SAVE_ESTATES, daemon/estates.c"),
    ("domains/Praxis/data/booth_votes.o", "booth votes: domains/Praxis/booth.c:7"),
    ("domains/Praxis/data/wall.o", "writing on the Praxis wall: domains/Praxis/wall.c"),
    ("log/enter", "logins"), ("log/new_players", "new players"), ("log/accounts", "account events"),
    ("log/watch/**", "login watch"), ("log/rp_wizard/**", "RP wizard grants"), ("log/studio_requests", "Studio requests"),
    ("log/advance", "level advances"), ("log/bank", "bank"), ("log/faction", "faction changes"), ("log/stats", "stat changes"),
    ("log/combat_round", "combat rounds with names"), ("log/open/**", "open logs (lockers, shops, stats)"),
    ("log/adm/**", "staff actions on characters (makewiz, setrole, positions, tool grants, wipes)"), ("log/shop_*", "stall logs"),
]
KEEP_ALWAYS = {"secure/save/apprentice/players/.keep", "secure/save/apprentice/submissions/.keep"}
KEPT_NOTE = ("kept: all game code, domains (except the two player-written files above), help, news, areas, realms/ (staff code), "
             "daemon/save/{banish,economy,events,intermud,network,soul}.o, secure/save/daemon/politics.o, "
             "domains/Praxis/data/{cleric_crypt,properties}.o, secure/save/binary, every other log (errors, runtime, catch, "
             "crashes, restarts, shutdowns, start), the driver and bin/, every config except groups.cfg, backups/, worktrees/, "
             "test-reports/, AetherMUDStudio/, tools/, scripts/")
# ---- the first-administrator bootstrap it arms (secure/daemon/first_admin.c conditions) ----
ARM_SOURCES = ["secure/std/login.cnf", "secure/daemon/first_admin.c"]
MODIFIED = ["secure/std/login.c", "secure/cfg/groups.cfg"] + ARM_SOURCES
TOKEN = "secure/save/first_admin.token"
REAL = "secure/std/login.real"
GROUPS_PLACEHOLDER = "(SECURE) ADMIN\n(ASSIST) ADMIN\n(AMBASSADOR) \n"


def sha(p):
    h = hashlib.sha256()
    with open(p, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""): h.update(b)
    return h.hexdigest()


def manifest():
    rows = {}
    for line in (W / "docs/tested.sha256").read_text().split("\n"):
        if line.strip(): h, f = line.split(); rows[f] = h
    base = {}
    for line in (W / "docs/baseline.sha256").read_text().split("\n"):
        if line.strip(): h, f = line.split(); base[f] = h
    return rows, base


def service(fn):
    if FAKE:
        cmd = f'. "{FAKE}"; {fn}'
    else:
        cmd = (f'APPLY_FIX_ROOT="{ROOT}" APPLY_FIX_FUNCTIONS_ONLY=1 . "{ROOT}/scripts/apply-first-admin-fix.sh"; '
               f'connections() {{ ss -Htn state established "( sport = :1122 )" 2>/dev/null | wc -l; }}; '
               f'svc_stop() {{ (cd "{ROOT}" && ./mud.sh stop); }}; svc_start() {{ (cd "{ROOT}" && ./mud.sh start); }}; '
               f'svc_wait_stopped() {{ wait_stopped 30; }}; svc_wait_running() {{ wait_running 180; }}; {fn}')
    r = subprocess.run(["bash", "-c", cmd], capture_output=True, text=True)
    return r.returncode, (r.stdout + r.stderr).strip()


def plan():
    files, why = [], {}
    for pat, src in WIPE:
        base = pat[:-3] if pat.endswith("/**") else None
        if base is not None:
            d = L / base
            if d.is_dir() and not d.is_symlink():
                for p in sorted(d.rglob("*")):
                    if p.is_file() and not p.is_symlink():
                        r = str(p.relative_to(L))
                        if r not in KEEP_ALWAYS: files.append(r); why[r] = src
        elif any(c in pat for c in "*?["):
            for p in sorted((L / os.path.dirname(pat)).glob(os.path.basename(pat))):
                if p.is_file() and not p.is_symlink(): r = str(p.relative_to(L)); files.append(r); why[r] = src
        else:
            p = L / pat
            if p.is_file() and not p.is_symlink(): files.append(pat); why[pat] = src
    for f in files:
        p = L / f
        if p.is_symlink() or not str(p.resolve()).startswith(str(L.resolve()) + "/"): die(f"unsafe path {f}")
    return files, why


def problems_of():
    rows, base = manifest(); out = []
    for f in ARM_SOURCES:
        s = W / "lib" / f
        if not s.is_file() or sha(s) != rows.get(f): out.append(f"source drift or missing: worktrees/{TAG}/lib/{f}")
        live = L / f
        if not live.is_file(): out.append(f"live {f} missing")
        elif sha(live) not in (base.get(f), rows.get(f)): out.append(f"live drift: {f} is neither the recorded original nor the tested version")
    if (L / REAL).exists(): out.append(f"{REAL} exists: a first-administrator bootstrap is already armed (finish it or roll back first)")
    if not (L / "secure/std/login.c").is_file(): out.append("secure/std/login.c missing")
    if (L / "secure/std/login.c").is_file() and "input_email" in (L / "secure/std/login.c").read_text(errors="replace") \
            and "account_password" not in (L / "secure/std/login.c").read_text(errors="replace"):
        out.append("secure/std/login.c is already the installer, not the real login")
    return out


def check(args):
    files, why = plan(); probs = problems_of()
    rc, conns = service("connections")
    print(f"== {TAG} --check (read only)")
    by = {}
    for f in files: by.setdefault(why[f], []).append(f)
    print(f"REMOVE {len(files)} files of player data (each found from the code named):")
    for src, fs in by.items():
        print(f"  {src}: {len(fs)}")
        for f in fs[:6]: print(f"      {f}")
        if len(fs) > 6: print(f"      ... and {len(fs) - 6} more")
    print("ARM the first-administrator bootstrap (secure/daemon/first_admin.c): secure/std/login.c moved to login.real, the tested"
          " login.cnf installed and copied to login.c, groups.cfg reset to the (SECURE) ADMIN placeholder, a one-time setup"
          " code written to " + TOKEN + "; installs the tested secure/std/login.cnf and secure/daemon/first_admin.c")
    print("BACKUP first: backups/" + TAG + "-<stamp>.tgz (private) with every removed and changed file, verified by a test restore")
    print(KEPT_NOTE)
    print(f"Connections open now: {conns}.")
    if probs: print("Problems:\n  - " + "\n  - ".join(probs)); return 2
    print(f"check OK: ready to install (remove {len(files)} player files, arm the first-administrator setup)")
    print("The install stops and starts the game once (secure/ files need a full restart).")
    return 0


def backup(files, stamp):
    bdir = ROOT / "backups"; bdir.mkdir(exist_ok=True)
    tgz = bdir / f"{TAG}-{stamp}.tgz"
    members = files + [f for f in MODIFIED if (L / f).is_file()]
    want = {m: sha(L / m) for m in members}
    old = os.umask(0o077)
    try:
        with tarfile.open(tgz, "w:gz") as t:
            for m in members: t.add(L / m, arcname=m, recursive=False)
    finally:
        os.umask(old)
    os.chmod(tgz, 0o600)
    (bdir / f"{TAG}-{stamp}.tgz.sha256").write_text(f"{sha(tgz)}  {tgz.name}\n")
    os.chmod(bdir / f"{TAG}-{stamp}.tgz.sha256", 0o600)
    with tarfile.open(tgz) as t:
        names = sorted(x.name for x in t.getmembers() if x.isfile())
    if names != sorted(members): die("backup member list differs from the plan; nothing removed", 3)
    tmp = pathlib.Path(tempfile.mkdtemp(prefix=f"{TAG}-restoretest-", dir=str(bdir)))
    try:
        with tarfile.open(tgz) as t:
            for x in t.getmembers():
                if x.issym() or x.islnk() or x.name.startswith("/") or ".." in x.name.split("/"): die("unsafe backup member", 3)
            t.extractall(tmp)
        for m, h in want.items():
            if sha(tmp / m) != h: die(f"test restore of {m} does not match; nothing removed", 3)
    finally:
        shutil.rmtree(tmp)
    return tgz, len(members)


def restore_from(tgz):
    with tarfile.open(tgz) as t:
        for x in t.getmembers():
            if not x.isfile() or x.name.startswith("/") or ".." in x.name.split("/"): die("unsafe member in backup", 3)
        for x in t.getmembers():
            dst = L / x.name; dst.parent.mkdir(parents=True, exist_ok=True)
            with t.extractfile(x) as src, open(dst, "wb") as out: shutil.copyfileobj(src, out)
    for f in (REAL, TOKEN):
        p = L / f
        if p.exists():
            with tarfile.open(tgz) as t:
                if f not in t.getnames(): p.unlink()


def apply(args):
    files, why = plan(); probs = problems_of()
    if probs: print("Problems:\n  - " + "\n  - ".join(probs)); die("check did not pass; nothing done")
    rc, conns = service("connections")
    if conns.strip() not in ("", "0"): die(f"{conns} connection(s) open; everyone, staff included, must quit first")
    stamp = time.strftime("%Y%m%d-%H%M%S")
    print(f"== {TAG}: stopping the game"); rc, out = service("svc_stop; svc_wait_stopped")
    if rc: print(out); die("the game did not stop; nothing changed", 3)
    try:
        tgz, n = backup(files, stamp)
    except SystemExit:
        service("svc_start; svc_wait_running"); raise
    print(f"backup verified: backups/{tgz.name} ({n} files, test restore matched), sha256 in {tgz.name}.sha256")
    try:
        for f in files: (L / f).unlink()
        if os.environ.get("PLAYERWIPE_TEST_FAIL_AFTER_REMOVE"): raise RuntimeError("test: failure after removing")
        rows, base = manifest()
        for f in ARM_SOURCES: shutil.copyfile(W / "lib" / f, L / f)
        os.rename(L / "secure/std/login.c", L / REAL)
        shutil.copyfile(L / "secure/std/login.cnf", L / "secure/std/login.c")
        (L / "secure/cfg/groups.cfg").write_text(GROUPS_PLACEHOLDER)
        code = "-".join("".join(secrets.choice("ABCDEFGHJKLMNPQRSTUVWXYZ23456789") for _ in range(4)) for _ in range(3))
        old = os.umask(0o077)
        try: (L / TOKEN).write_text(code + "\n")
        finally: os.umask(old)
        os.chmod(L / TOKEN, 0o600)
    except Exception as e:
        print(f"FAILED after the stop ({e}); restoring from the backup")
        restore_from(tgz); service("svc_start; svc_wait_running")
        die("wipe failed; every file restored from the backup, game started again", 3)
    print(f"removed {len(files)} player files; first-administrator bootstrap armed")
    rc, out = service("svc_start; svc_wait_running")
    if rc: print(out); print("WARNING: the game did not come back; check ./mud.sh status and lib/log/errors/")
    print("\nONE-TIME SETUP CODE (shown only here; it is also in nightmare3_fluffos_v2/lib/" + TOKEN + ", readable by you only):")
    print("    " + code)
    print("Next: follow docs/playtest/first-admin.md. Connect yourself at once; until you finish, the setup screen is what")
    print("every connection sees, and only someone with this code can create the first administrator.")
    print(f"Rollback: ./scripts/apply-{TAG}.sh --rollback backups/{tgz.name} [--check]")
    return 0


def rollback(args):
    i = args.index("--rollback")
    if i + 1 >= len(args): die("--rollback needs backups/playerwipe-<stamp>.tgz")
    tgz = (ROOT / args[i + 1]).resolve()
    if tgz.parent != (ROOT / "backups").resolve() or not re.match(rf"^{TAG}-\d{{8}}-\d{{6}}\.tgz$", tgz.name) or not tgz.is_file():
        die("not a playerwipe backup")
    sf = tgz.with_name(tgz.name + ".sha256")
    if not sf.exists() or sf.read_text().split()[0] != sha(tgz): die("backup sha256 file missing or does not match")
    with tarfile.open(tgz) as t: n = len([x for x in t.getmembers() if x.isfile()])
    if "--check" in args:
        print(f"check OK: rollback ready ({n} files from {tgz.name}); armed bootstrap files would be removed. "
              "The rollback stops and starts the game once. New characters made since the wipe stay and are not removed.")
        return 0
    rc, conns = service("connections")
    if conns.strip() not in ("", "0"): die(f"{conns} connection(s) open")
    rc, out = service("svc_stop; svc_wait_stopped")
    if rc: print(out); die("the game did not stop; nothing changed", 3)
    restore_from(tgz)
    print(f"restored {n} files from {tgz.name}")
    service("svc_start; svc_wait_running")
    return 0


if __name__ == "__main__":
    a = sys.argv[1:]
    sys.exit(rollback(a) if "--rollback" in a else check(a) if "--check" in a else apply(a))
