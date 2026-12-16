#!/usr/bin/env python3
"""Studio staff channel. Reads a one-time code the game already hashed, and writes
request packages. It never evals, never stores a password or a plain code, and
never decides a rank the game did not write. Auto-apply ships off."""
import argparse, difflib, fcntl, hashlib, json, os, re, secrets, shutil, subprocess, sys, time
from pathlib import Path

def _am_root():
    """AM_ROOT: the repo root derived from this file's location; the AM_ROOT environment variable overrides it.
    Refuses unless the directory holds mud.sh and nightmare3_fluffos_v2/lib."""
    r = Path(os.environ.get("AM_ROOT") or Path(__file__).resolve().parents[2]).resolve()
    if not ((r / "mud.sh").is_file() and (r / "nightmare3_fluffos_v2/lib").is_dir()):
        print(f"REFUSED: {r} is not an AetherMUD root (needs mud.sh and nightmare3_fluffos_v2/lib)", file=sys.stderr)
        sys.exit(2)
    return r


PROD_LIB = str(_am_root() / "nightmare3_fluffos_v2/lib")
ALPHABET = set("ABCDEFGHJKLMNPQRSTUVWXYZ23456789")
OPS = {
    "admin": ("skill.grant", "language.grant", "occ.assign", "domain.reset"),
    "rp": ("skill.grant", "language.grant", "occ.assign"),
    "domain": ("domain.reset",),
    "coding": (),
    "apprentice": (),
}
ARGS = {
    "skill.grant": ("target", "skill", "pct"),
    "language.grant": ("target", "language", "pct"),
    "occ.assign": ("target", "occ"),
    "domain.reset": ("domain",),
}
NAME_RE = re.compile(r"^[a-z]{2,16}$")
ID_RE = re.compile(r"^[0-9a-f]{16}$")
TOKEN_RE = re.compile(r"^[0-9a-f]{64}$")
DOMAIN_RE = re.compile(r"^[A-Za-z][A-Za-z0-9_]{0,40}$")


def sha256(text):
    return hashlib.sha256(text.encode()).hexdigest()


def die(error, code=2):
    print(json.dumps({"ok": False, "error": error}))
    sys.exit(code)


def load_json(limit=8000):
    raw = sys.stdin.read(limit + 1)
    if len(raw) > limit:
        die("payload too large")
    try:
        data = json.loads(raw or "{}")
    except json.JSONDecodeError:
        die("bad payload")
    if not isinstance(data, dict):
        die("bad payload")
    return data


def normalize_code(code):
    if not isinstance(code, str):
        return ""
    code = "".join(code.split()).upper()
    if len(code) == 10 and "-" not in code and all(c in ALPHABET for c in code):
        code = code[:5] + "-" + code[5:]
    if len(code) != 11 or code[5] != "-":
        return ""
    body = code[:5] + code[6:]
    if any(c not in ALPHABET for c in body):
        return ""
    return code


class Store:
    def __init__(self, lib, staging):
        self.lib = Path(lib).resolve()
        self.staging = Path(staging).resolve()
        self.studio = self.lib / "daemon/save/studio"
        self.codes = self.studio / "codes"
        self.pending = self.studio / "pending"
        self.approved = self.studio / "approved"
        self.done = self.studio / "done"
        self.used = self.staging / "used_codes"
        self.sessions = self.staging / "sessions"
        self.failures = self.staging / "failures"
        self.log = self.staging / "requests.log"
        self.auto = self.staging / "auto_apply.json"

    def log_line(self, character, rank, op, outcome):
        self.staging.mkdir(parents=True, exist_ok=True)
        ts = time.strftime("%Y-%m-%d %H:%M:%S", time.localtime())
        with self.log.open("a") as f:
            f.write(f"{ts} {character} {rank or '-'} {op} {outcome}\n")

    def read_lines(self, path):
        if not path.is_file():
            return []
        return [ln for ln in path.read_text().splitlines() if ln.strip()]

    def code_row(self, character):
        for ln in self.read_lines(self.codes):
            parts = ln.split()
            if len(parts) == 6 and parts[1] == character:
                return {"hash": parts[0], "name": parts[1], "position": parts[2],
                        "role": parts[3], "expires": int(parts[4]), "domains": parts[5]}
        return None

    def locked(self, character):
        now = int(time.time())
        for ln in self.read_lines(self.failures):
            parts = ln.split()
            if len(parts) == 4 and parts[0] == character and int(parts[3]) > now:
                return True
        return False

    def note_failure(self, character):
        now = int(time.time())
        rows = []
        count, start, lock_until = 0, now, 0
        for ln in self.read_lines(self.failures):
            parts = ln.split()
            if len(parts) != 4 or parts[0] == character:
                continue
            rows.append(ln)
        for ln in self.read_lines(self.failures):
            parts = ln.split()
            if len(parts) == 4 and parts[0] == character:
                count, start, lock_until = int(parts[1]), int(parts[2]), int(parts[3])
        if now - start > 600:
            count, start = 0, now
        count += 1
        if count >= 5:
            lock_until = now + 600
            count = 0
            start = now
        rows.append(f"{character} {count} {start} {lock_until}")
        self.staging.mkdir(parents=True, exist_ok=True)
        self.failures.write_text("\n".join(rows) + "\n")

    def used_hash(self, digest):
        for ln in self.read_lines(self.used):
            if ln.split()[:1] == [digest]:
                return True
        return False

    def mark_used(self, digest, character):
        self.staging.mkdir(parents=True, exist_ok=True)
        with self.used.open("a") as f:
            f.write(f"{digest} {character} {int(time.time())}\n")

    def write_session(self, token, row):
        self.staging.mkdir(parents=True, exist_ok=True)
        exp = int(time.time()) + 7200
        line = f"{sha256(token)} {row['name']} {row['role']} {row['position']} {row['domains']} {exp}\n"
        with self.sessions.open("a") as f:
            f.write(line)
        return exp

    def session(self, token):
        if not TOKEN_RE.match(token or ""):
            return None
        digest = sha256(token)
        now = int(time.time())
        found = None
        for ln in self.read_lines(self.sessions):
            parts = ln.split()
            if len(parts) == 6 and parts[0] == digest:
                found = {"character": parts[1], "role": parts[2], "position": parts[3],
                         "domains": parts[4], "expires": int(parts[5])}
        if not found or found["expires"] < now:
            return None
        return found

    def auto_on(self, role):
        if not self.auto.is_file():
            return False
        try:
            data = json.loads(self.auto.read_text())
        except json.JSONDecodeError:
            return False
        return data.get(role) is True


def domains_list(field):
    if field == "-" or not field:
        return []
    if field == "*":
        return ["*"]
    return [d for d in field.split(",") if d]


def reply_ops(role):
    return list(OPS.get(role, ()))


def check_args(op, args):
    if not isinstance(args, dict):
        return "wrong arguments"
    expect = ARGS.get(op)
    if expect is None:
        return "unknown operation"
    if set(args) != set(expect):
        return "wrong arguments"
    for key in expect:
        if not isinstance(args[key], str) or not args[key].strip():
            return "wrong arguments"
    if op == "domain.reset":
        if not DOMAIN_RE.match(args["domain"]):
            return "no such domain"
    else:
        if not NAME_RE.match(args["target"]):
            return "bad target"
    if op in ("skill.grant", "language.grant"):
        try:
            pct = int(args["pct"])
        except ValueError:
            return "percentage must be 1-98"
        if str(pct) != args["pct"] or pct < 1 or pct > 98:
            return "percentage must be 1-98"
    return ""


def domain_allowed(session, domain):
    if session["role"] == "admin":
        return True
    return domain in domains_list(session["domains"])


GAME_FILES = ("cmds/mortal/_studio.c", "daemon/studio_d.c")


def missing_game_files(store):
    """1.6.3: the in-game half of the staff login (studiostaff-20261126) is installed when both files exist."""
    return [f for f in GAME_FILES if not (store.lib / f).is_file()]


def cmd_status(store, data):
    missing = missing_game_files(store)
    print(json.dumps({"ok": True, "installed": not missing, "missing": missing}))


def cmd_redeem(store, data):
    if missing_game_files(store):
        die("not installed")
    character = data.get("character", "")
    if not NAME_RE.match(character or ""):
        die("bad character")
    if store.locked(character):
        store.log_line(character, "-", "redeem", "locked")
        die("locked")
    code = normalize_code(data.get("code", ""))
    row = store.code_row(character)
    digest = sha256(code) if code else ""
    if not code or not row or row["hash"] != digest:
        store.note_failure(character)
        store.log_line(character, row["role"] if row else "-", "redeem", "refused")
        die("does not match" if row else "does not match")
    if int(time.time()) > row["expires"]:
        store.note_failure(character)
        store.log_line(character, row["role"], "redeem", "expired")
        die("expired")
    if store.used_hash(digest):
        store.log_line(character, row["role"], "redeem", "reused")
        die("already used")
    store.mark_used(digest, character)
    token = secrets.token_hex(32)
    exp = store.write_session(token, row)
    store.log_line(character, row["role"], "redeem", "ok")
    print(json.dumps({
        "ok": True, "character": row["name"], "position": row["position"],
        "role": row["role"], "domains": domains_list(row["domains"]),
        "operations": reply_ops(row["role"]), "token": token, "expires": exp,
    }))


def cmd_rank(store, data):
    sess = store.session(data.get("token", ""))
    if not sess:
        die("no session")
    print(json.dumps({
        "ok": True, "character": sess["character"], "position": sess["position"],
        "role": sess["role"], "domains": domains_list(sess["domains"]),
        "operations": reply_ops(sess["role"]),
    }))


def package_lines(fields):
    lines = [f"studio-request {fields['studio-request']}", f"id {fields['id']}",
             f"requester {fields['requester']}", f"rank {fields['rank']}",
             f"op {fields['op']}"]
    for key in ARGS[fields["op"]]:
        lines.append(f"arg {key} {fields['args'][key]}")
    lines.append(f"submitted {fields['submitted']}")
    if "approved_by" in fields:
        lines.append(f"approved_by {fields['approved_by']}")
        lines.append(f"approved_at {fields['approved_at']}")
    return lines


def write_package(directory, fields):
    directory.mkdir(parents=True, exist_ok=True)
    body = "".join(ln + "\n" for ln in package_lines(fields))
    digest = sha256(body)
    path = directory / fields["id"]
    path.write_text(body + f"sha256 {digest}\n")
    return digest


def validate(store, sess, op, args):
    if op not in OPS.get(sess["role"], ()):
        return "not allowed for your rank"
    why = check_args(op, args)
    if why:
        return why
    if op == "domain.reset" and not domain_allowed(sess, args["domain"]):
        return "outside your domain"
    if op == "domain.reset":
        if not (store.lib / "domains" / args["domain"]).is_dir():
            return "no such domain"
    return ""


def cmd_submit(store, data):
    sess = store.session(data.get("token", ""))
    if not sess:
        die("no session")
    op = data.get("op", "")
    args = data.get("args", {})
    why = validate(store, sess, op, args)
    if why:
        store.log_line(sess["character"], sess["role"], op or "submit", "refused")
        die(why)
    fields = {
        "studio-request": "1", "id": secrets.token_hex(8), "requester": sess["character"],
        "rank": sess["role"], "op": op, "args": args, "submitted": str(int(time.time())),
    }
    if store.auto_on(sess["role"]):
        fields["approved_by"] = "auto"
        fields["approved_at"] = fields["submitted"]
        write_package(store.approved, fields)
        where = "approved"
    else:
        body = "".join(ln + "\n" for ln in package_lines(fields))
        store.pending.mkdir(parents=True, exist_ok=True)
        (store.pending / fields["id"]).write_text(body)
        where = "pending"
    store.log_line(sess["character"], sess["role"], op, where)
    print(json.dumps({"ok": True, "id": fields["id"], "where": where,
                      "requester": sess["character"], "rank": sess["role"], "op": op}))


def read_pkg(path):
    fields, args = {}, {}
    for ln in path.read_text().splitlines():
        if not ln.strip():
            continue
        parts = ln.split()
        if parts[0] == "arg" and len(parts) >= 3:
            args[parts[1]] = " ".join(parts[2:])
        elif parts[0] != "arg" and len(parts) >= 2:
            fields[parts[0]] = " ".join(parts[1:])
    fields["args"] = args
    return fields


def cmd_review(store, data):
    sess = store.session(data.get("token", ""))
    if not sess:
        die("no session")
    if sess["role"] != "admin":
        store.log_line(sess["character"], sess["role"], "review", "refused")
        die("not allowed for your rank")
    pending = []
    if store.pending.is_dir():
        for path in sorted(store.pending.iterdir()):
            if not ID_RE.match(path.name):
                continue
            fields = read_pkg(path)
            pending.append({"id": path.name, "requester": fields.get("requester", ""),
                            "rank": fields.get("rank", ""), "op": fields.get("op", ""),
                            "args": fields.get("args", {})})
    for r in file_requests(store, "pending"):
        pending.append({"id": r["id"], "requester": r["requester"], "rank": r["rank"], "op": "file.write",
                        "args": {"path": r["path"], "note": r.get("note", "")}})
    store.log_line(sess["character"], sess["role"], "review", "ok")
    print(json.dumps({"ok": True, "pending": pending}))


def cmd_decide(store, data, outcome):
    sess = store.session(data.get("token", ""))
    if not sess:
        die("no session")
    if sess["role"] != "admin":
        store.log_line(sess["character"], sess["role"], outcome, "refused")
        die("not allowed for your rank")
    ident = data.get("id", "")
    if not ID_RE.match(ident or ""):
        die("bad request id")
    if file_decide(store, sess, ident, outcome):
        return
    src = store.pending / ident
    if not src.is_file():
        die("no such request")
    fields = read_pkg(src)
    if outcome == "approve":
        # Domain scope uses the domains the game wrote on the code line. The
        # game checks the access list again when the character applies.
        row = store.code_row(fields.get("requester", ""))
        sess_like = {"role": fields.get("rank", ""),
                     "domains": row["domains"] if row else "-",
                     "character": fields.get("requester", "")}
        why = validate(store, sess_like, fields.get("op", ""), fields.get("args", {}))
        if why:
            store.log_line(sess["character"], sess["role"], fields.get("op", outcome), "refused")
            die(why)
        fields["approved_by"] = sess["character"]
        fields["approved_at"] = str(int(time.time()))
        write_package(store.approved, fields)
    else:
        store.done.mkdir(parents=True, exist_ok=True)
        (store.done / ident).write_text(src.read_text() + f"outcome rejected\n")
    src.unlink()
    store.log_line(fields.get("requester", "-"), fields.get("rank", "-"),
                   fields.get("op", outcome), outcome)
    print(json.dumps({"ok": True, "id": ident, "outcome": outcome,
                      "requester": fields.get("requester", ""), "rank": fields.get("rank", ""),
                      "op": fields.get("op", "")}))


# 1.8.5 per-rank command reference (read only). The command folders each rank searches, as the game builds them in
# std/living.c init_path (lines 98-122): every player has /cmds/mortal, /secure/cmds/mortal and /cmds/skills; admin and
# coding add /cmds/qcs; every wizard (creatorp) adds /cmds/ambassador, /secure/cmds/ambassador and /cmds/hm; admin adds
# /cmds/adm, /secure/cmds/adm, /cmds/creator and /secure/cmds/creator. The command names come from the folders on
# disk (_name.c), and the tools from secure/daemon/wiztools.c tools_for_position, so nothing here is a hand list.
BASE_DIRS = ["/cmds/mortal", "/secure/cmds/mortal", "/cmds/skills"]
WIZ_DIRS = ["/cmds/ambassador", "/secure/cmds/ambassador", "/cmds/hm"]
RANK_DIRS = {
    "admin": BASE_DIRS + ["/cmds/qcs"] + WIZ_DIRS + ["/cmds/adm", "/secure/cmds/adm", "/cmds/creator", "/secure/cmds/creator"],
    "coding": BASE_DIRS + ["/cmds/qcs"] + WIZ_DIRS,
    "domain": BASE_DIRS + WIZ_DIRS,
    "rp": BASE_DIRS + WIZ_DIRS,
}
CMD_FILE_RE = re.compile(r"^_([A-Za-z0-9][A-Za-z0-9_\-]{0,40})\.c$")


def tools_for_position(lib, position):
    """The tool names secure/daemon/wiztools.c tools_for_position returns for the position (parsed, not run)."""
    path = Path(lib) / "secure/daemon/wiztools.c"
    try:
        text = path.read_text(errors="replace")
    except OSError:
        return []
    start = text.find("string *tools_for_position(")
    if start < 0:
        return []
    body = text[start:text.find("\n}\n", start)]
    pending, found = [], {}
    for m in re.finditer(r'case\s+"([^"]+)"\s*:|return\s*\(\{(.*?)\}\)', body, re.S):
        if m.group(1) is not None:
            pending.append(m.group(1))
        else:
            names = re.findall(r'"([^"]+)"', m.group(2))
            for c in pending:
                found[c] = names
            pending = []
    return found.get((position or "").lower(), [])


def cmd_commands(store, data):
    sess = store.session(data.get("token", ""))
    if not sess:
        die("no session")
    dirs = RANK_DIRS.get(sess["role"])
    if dirs is None:
        die("no command reference for this rank")
    groups = []
    for d in dirs:
        folder = Path(store.lib) / d.lstrip("/")
        names = []
        if folder.is_dir() and not folder.is_symlink():
            for f in sorted(os.listdir(folder)):
                m = CMD_FILE_RE.match(f)
                if m and not (folder / f).is_symlink():
                    names.append(m.group(1))
        groups.append({"dir": d, "commands": names})
    store.log_line(sess["character"], sess["role"], "commands", "ok")
    print(json.dumps({"ok": True, "character": sess["character"], "position": sess["position"], "role": sess["role"],
                      "groups": groups, "tools": tools_for_position(store.lib, sess["position"]),
                      "source": "std/living.c init_path; secure/daemon/wiztools.c tools_for_position"}))


# studiobrowse-20261209: read-only browser for staff (Studio Files and Help tabs). Never writes.
# Refused for every rank: /secure, /log, any folder named save, any .o file (saves use .o), hidden names, symbolic
# links, files with more than one hard link, anything outside the lib (checked case-insensitively). Text only, 256 KB.
# Each rank then sees only its scope (BROWSE_SCOPE). The scope is a PROPOSAL for the owner (owner-decisions.md
# Needs owner 2026-12-09); it is not installed until the owner confirms or changes it.
BROWSE_MAX = 262144
BROWSE_PART = re.compile(r"^[A-Za-z0-9_][A-Za-z0-9_.,+\-]{0,80}$")
BROWSE_LIST_MAX = 2000
ALL = "*"
# Roots per rank, as lib-relative paths. "{me}" is the character's realm; "{domains}" each domain the game lists in
# the login (the domain access list); ALL means everything not refused above.
BROWSE_SCOPE = {
    "apprentice": ("doc", "realms/{me}"),
    "rp": ("doc", "domains", "realms/{me}"),
    "domain": ("doc", "std", "include", "obj", "realms/{me}", "{domains}"),
    "coding": (ALL,),
    "admin": (ALL,),
}


def browse_refused(parts):
    """Why a lib-relative path (list of parts) is refused for every rank, or None. Mirrors Core/BrowseRules.cs."""
    if len(parts) > 24:
        return "path too deep"
    for p in parts:
        if not BROWSE_PART.match(p) or p in (".", ".."):
            return "bad path"
    low = [p.lower() for p in parts]
    if low and low[0] in ("secure", "log"):
        return "not readable from Studio"
    if any(p == "save" for p in low):
        return "save data is not readable from Studio"
    if low and low[-1].endswith(".o"):
        return "save data is not readable from Studio"
    return None


def browse_roots(sess):
    """The rank's roots as lists of parts, or None for everything. An unknown rank gets no roots."""
    roots = []
    for r in BROWSE_SCOPE.get(sess["role"], ()):
        if r == ALL:
            return None
        if r == "{domains}":
            ds = domains_list(sess["domains"])
            if "*" in ds:
                roots.append(["domains"])
            else:
                roots += [["domains", d] for d in ds if DOMAIN_RE.match(d)]
            continue
        roots.append(r.replace("{me}", sess["character"]).split("/"))
    return roots


def browse_visible(roots, parts):
    """'in' when the path is inside a root, 'above' when it leads to one (listed, filtered), else None."""
    if roots is None:
        return "in"
    for r in roots:
        if parts[:len(r)] == r:
            return "in"
    for r in roots:
        if len(parts) < len(r) and r[:len(parts)] == parts:
            return "above"
    return None


def cmd_browse(store, data):
    sess = store.session(data.get("token", ""))
    if not sess:
        die("no session")
    raw = data.get("path", "")
    if not isinstance(raw, str) or len(raw) > 400:
        die("bad path")
    parts = [p for p in raw.strip("/").split("/") if p != ""]    # no trimming: a space anywhere is a bad path
    why = browse_refused(parts)
    if why:
        store.log_line(sess["character"], sess["role"], "browse", "refused")
        die(why)
    roots = browse_roots(sess)
    where = browse_visible(roots, parts)
    if where is None:
        store.log_line(sess["character"], sess["role"], "browse", "refused rank")
        die("outside your rank")
    lib = Path(store.lib)
    cur = lib
    for p in parts:
        cur = cur / p
        if cur.is_symlink():
            die("not found")
    if not cur.exists():
        die("not found")
    try:
        if cur.resolve() != cur or (cur != lib and lib not in cur.resolve().parents):
            die("not found")
    except OSError:
        die("not found")
    rel = "/".join(parts)
    if cur.is_dir():
        entries = []
        for name in sorted(os.listdir(cur), key=str.lower):
            child = cur / name
            if child.is_symlink() or browse_refused(parts + [name]) or browse_visible(roots, parts + [name]) is None:
                continue
            if child.is_dir():
                entries.append({"name": name, "dir": True})
            elif child.is_file() and where == "in" and child.stat().st_nlink == 1:
                entries.append({"name": name, "dir": False, "size": child.stat().st_size})
            if len(entries) >= BROWSE_LIST_MAX:
                break
        print(json.dumps({"ok": True, "path": rel, "dir": True, "entries": entries}))
        return
    if not cur.is_file() or where != "in":
        die("not found")
    st = cur.stat()
    if st.st_nlink != 1:
        store.log_line(sess["character"], sess["role"], "browse", "refused link")
        die("not readable from Studio")
    if st.st_size > BROWSE_MAX:
        die("file larger than 256 KB")
    blob = cur.read_bytes()
    if b"\0" in blob:
        die("not a text file")
    store.log_line(sess["character"], sess["role"], "browse " + rel, "read")
    print(json.dumps({"ok": True, "path": rel, "dir": False, "size": st.st_size, "text": blob.decode("utf-8", errors="replace")}))

# ── Studio 2.0 editor and file write requests (owner 2026-11-28 rules; built 2026-12-11) ─────────────────────────
# Drafts live in staging/drafts/<character>/<lib path>, never in the lib. A write request snapshots the draft into
# staging/files/pending/<id>.txt with a package <id>.json; an admin approves or rejects it from Studio (review on,
# auto-apply never). Only the owner applies an approved file, on Fedora (Tasks, or staff_endpoint.py apply, which
# staff.sh does not offer): the live file is backed up to backups/edits-<date>/ first, and the update stays manual.
# Who may write where (owner 2026-11-28): domain wizard own domain only (not its adm/), coding wizard own realm only,
# roleplay wizard and apprentice nothing, admin /domains/ and /realms/; nobody /secure, /std, /cmds, /log or save data.
WRITE_MAX = 256 * 1024
WRITE_EXT = (".c", ".h", ".txt")
SHA_RE = re.compile(r"^[0-9a-f]{64}$")


def write_roots(sess):
    role, me = sess["role"], sess["character"]
    if role == "admin":
        return [["domains"], ["realms"]]
    if role == "coding":
        return [["realms", me]]
    if role == "domain":
        ds = domains_list(sess["domains"])
        if "*" in ds:
            return [["domains"]]
        return [["domains", d] for d in ds if DOMAIN_RE.match(d)]
    return []


def write_refused(sess, parts):
    """Why this rank may not write the lib-relative path (list of parts), or None."""
    why = browse_refused(parts)
    if why:
        return why
    if not parts:
        return "bad path"
    low = [p.lower() for p in parts]
    if low[0] in ("secure", "std", "cmds", "log"):
        return "Studio never writes /" + parts[0]
    if not low[-1].endswith(WRITE_EXT):
        return "only .c, .h and .txt files can be written from Studio"
    if not any(parts[:len(r)] == r and len(parts) > len(r) for r in write_roots(sess)):
        return "outside what your rank may write"
    if sess["role"] == "domain" and len(low) >= 3 and low[0] == "domains" and low[2] == "adm":
        return "a domain's adm/ is not writable from Studio"
    return None


def write_parts(store, sess, raw, verb):
    if not isinstance(raw, str) or len(raw) > 400:
        die("bad path")
    parts = [p for p in raw.strip("/").split("/") if p != ""]
    why = write_refused(sess, parts)
    if why:
        store.log_line(sess["character"], sess["role"], verb, "refused")
        die(why)
    return parts


def draft_file(store, sess, parts):
    return store.staging / "drafts" / sess["character"] / "/".join(parts)


def live_text(store, parts):
    f = Path(store.lib, *parts)
    if f.is_symlink() or not f.is_file():
        return None
    return f.read_bytes().decode("utf-8", errors="replace")


def need_session(store, data):
    sess = store.session(data.get("token", ""))
    if not sess:
        die("no session")
    return sess


def cmd_draft_save(store, data):
    sess = need_session(store, data)
    parts = write_parts(store, sess, data.get("path", ""), "draft-save")
    text = data.get("text")
    if not isinstance(text, str) or len(text.encode()) > WRITE_MAX or "\0" in text:
        die("text missing, binary or larger than 256 KB")
    f = draft_file(store, sess, parts)
    f.parent.mkdir(parents=True, exist_ok=True)
    f.write_text(text)
    store.log_line(sess["character"], sess["role"], "draft-save " + "/".join(parts), "saved")
    print(json.dumps({"ok": True, "path": "/".join(parts), "sha256": sha256(text), "bytes": len(text.encode())}))


def cmd_draft_load(store, data):
    sess = need_session(store, data)
    parts = write_parts(store, sess, data.get("path", ""), "draft-load")
    f = draft_file(store, sess, parts)
    live = live_text(store, parts)
    out = {"ok": True, "path": "/".join(parts), "draft": f.is_file(), "live": live is not None}
    out["text"] = f.read_text() if f.is_file() else (live or "")
    print(json.dumps(out))


def cmd_draft_list(store, data):
    sess = need_session(store, data)
    base = store.staging / "drafts" / sess["character"]
    rows = []
    if base.is_dir():
        for f in sorted(base.rglob("*")):
            if f.is_file() and not f.is_symlink():
                rows.append({"path": str(f.relative_to(base)), "bytes": f.stat().st_size, "modified": int(f.stat().st_mtime)})
    print(json.dumps({"ok": True, "drafts": rows, "writable": ["/".join(r) for r in write_roots(sess)]}))


def cmd_draft_delete(store, data):
    sess = need_session(store, data)
    parts = write_parts(store, sess, data.get("path", ""), "draft-delete")
    f = draft_file(store, sess, parts)
    if f.is_file():
        f.unlink()
    print(json.dumps({"ok": True, "path": "/".join(parts)}))


def cmd_draft_diff(store, data):
    sess = need_session(store, data)
    parts = write_parts(store, sess, data.get("path", ""), "draft-diff")
    f = draft_file(store, sess, parts)
    if not f.is_file():
        die("no draft saved for this file")
    rel = "/".join(parts)
    live = live_text(store, parts)
    diff = "".join(difflib.unified_diff((live or "").splitlines(True), f.read_text().splitlines(True),
                                        "live/" + rel if live is not None else "/dev/null", "draft/" + rel))
    print(json.dumps({"ok": True, "path": rel, "new_file": live is None, "diff": diff or "(no changes)"}))


def cmd_draft_check(store, data):
    """Compile the draft in a throwaway copy of the live lib (tools/compile_check), never in the lib itself."""
    sess = need_session(store, data)
    parts = write_parts(store, sess, data.get("path", ""), "draft-check")
    rel = "/".join(parts)
    if not rel.endswith(".c"):
        die("only .c files can be compile-checked")
    f = draft_file(store, sess, parts)
    if not f.is_file():
        die("save the draft first")
    root = Path(__file__).resolve().parents[2]
    lockf = (store.staging / "check.lock")
    store.staging.mkdir(parents=True, exist_ok=True)
    with open(lockf, "w") as lk:
        try:
            fcntl.flock(lk, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            die("another compile check is running; try again in a minute")
        cmd = ["unshare", "-rn", "bash", "-c", 'ip link set lo up && exec python3 -I "$0" "$@"',
               str(root / "tools/compile_check/compile_check.py"), str(root / "run/cc-studio"), rel + "=" + str(f)]
        try:
            p = subprocess.run(cmd, capture_output=True, text=True, timeout=300)
        except subprocess.TimeoutExpired:
            die("the compile check took longer than 5 minutes")
    out = (p.stdout + p.stderr)[-6000:]
    store.log_line(sess["character"], sess["role"], "draft-check " + rel, "pass" if p.returncode == 0 else "fail")
    print(json.dumps({"ok": True, "path": rel, "pass": p.returncode == 0, "output": out}))


def files_dir(store, which):
    return store.staging / "files" / which


def cmd_file_request(store, data):
    """A write request for one saved draft: snapshot plus package, pending until an admin decides."""
    sess = need_session(store, data)
    parts = write_parts(store, sess, data.get("path", ""), "file-request")
    note = data.get("note", "")
    if not isinstance(note, str) or len(note) > 500:
        die("note longer than 500 characters")
    f = draft_file(store, sess, parts)
    if not f.is_file():
        die("save the draft first")
    text = f.read_text()
    ident = secrets.token_hex(8)
    pend = files_dir(store, "pending")
    pend.mkdir(parents=True, exist_ok=True)
    (pend / (ident + ".txt")).write_text(text)
    pkg = {"id": ident, "op": "file.write", "requester": sess["character"], "rank": sess["role"],
           "domains": sess["domains"], "path": "/".join(parts), "sha256": sha256(text), "note": " ".join(note.split()),
           "submitted": int(time.time()), "new_file": live_text(store, parts) is None}
    (pend / (ident + ".json")).write_text(json.dumps(pkg))
    store.log_line(sess["character"], sess["role"], "file.write " + pkg["path"], "pending")
    print(json.dumps({"ok": True, "id": ident, "where": "pending", "path": pkg["path"], "op": "file.write"}))


def file_requests(store, which):
    d = files_dir(store, which)
    rows = []
    if d.is_dir():
        for j in sorted(d.glob("*.json")):
            if ID_RE.match(j.stem):
                try:
                    rows.append(json.loads(j.read_text()))
                except json.JSONDecodeError:
                    continue
    return rows


def cmd_file_status(store, data):
    """The caller's own file requests and where each stands (an admin sees everyone's)."""
    sess = need_session(store, data)
    rows = []
    for which in ("pending", "approved", "done"):
        for r in file_requests(store, which):
            if sess["role"] == "admin" or r.get("requester") == sess["character"]:
                rows.append({"id": r["id"], "path": r["path"], "requester": r["requester"], "state": r.get("outcome", which),
                             "submitted": r.get("submitted", 0)})
    rows.sort(key=lambda r: -r["submitted"])
    print(json.dumps({"ok": True, "requests": rows[:100]}))


def file_decide(store, sess, ident, outcome):
    src_j = files_dir(store, "pending") / (ident + ".json")
    src_t = files_dir(store, "pending") / (ident + ".txt")
    if not (src_j.is_file() and src_t.is_file()):
        return False
    pkg = json.loads(src_j.read_text())
    text = src_t.read_text()
    if sha256(text) != pkg.get("sha256"):
        store.log_line(sess["character"], sess["role"], "file.write", "tampered")
        die("the request's file was changed after it was sent")
    if outcome == "approve":
        req = {"role": pkg.get("rank", ""), "character": pkg.get("requester", ""), "domains": pkg.get("domains", "-")}
        why = write_refused(req, pkg["path"].split("/"))
        if why:
            die(why)
        pkg["approved_by"] = sess["character"]; pkg["approved_at"] = int(time.time())
        dest = files_dir(store, "approved")
    else:
        pkg["outcome"] = "rejected"; pkg["rejected_by"] = sess["character"]
        dest = files_dir(store, "done")
    dest.mkdir(parents=True, exist_ok=True)
    (dest / (ident + ".txt")).write_text(text)
    (dest / (ident + ".json")).write_text(json.dumps(pkg))
    src_j.unlink(); src_t.unlink()
    store.log_line(pkg["requester"], pkg["rank"], "file.write " + pkg["path"], outcome)
    print(json.dumps({"ok": True, "id": ident, "outcome": outcome, "requester": pkg["requester"],
                      "rank": pkg["rank"], "op": "file.write", "path": pkg["path"]}))
    return True


def cmd_file_view(store, data):
    """Admin: the diff of a pending file request against the live file, to decide on."""
    sess = need_session(store, data)
    if sess["role"] != "admin":
        die("not allowed for your rank")
    ident = data.get("id", "")
    if not ID_RE.match(ident or ""):
        die("bad request id")
    for which in ("pending", "approved"):
        j = files_dir(store, which) / (ident + ".json")
        if j.is_file():
            pkg = json.loads(j.read_text())
            text = (files_dir(store, which) / (ident + ".txt")).read_text()
            live = live_text(store, pkg["path"].split("/"))
            diff = "".join(difflib.unified_diff((live or "").splitlines(True), text.splitlines(True),
                                                "live/" + pkg["path"], "request/" + pkg["path"]))
            print(json.dumps({"ok": True, "id": ident, "state": which, "path": pkg["path"], "note": pkg.get("note", ""),
                              "requester": pkg["requester"], "diff": diff or "(no changes)"}))
            return
    die("no such request")


def cmd_apply(store, data):
    """Owner only, on Fedora (not offered by staff.sh): put an approved file into the live lib, backing up the old one."""
    ident = data.get("id", "")
    if not ID_RE.match(ident or ""):
        die("bad request id")
    src_j = files_dir(store, "approved") / (ident + ".json")
    src_t = files_dir(store, "approved") / (ident + ".txt")
    if not (src_j.is_file() and src_t.is_file()):
        die("no approved request " + ident)
    pkg = json.loads(src_j.read_text())
    text = src_t.read_text()
    if sha256(text) != pkg.get("sha256"):
        die("the approved file was changed after approval")
    parts = pkg["path"].split("/")
    req = {"role": pkg.get("rank", ""), "character": pkg.get("requester", ""), "domains": pkg.get("domains", "-")}
    why = write_refused(req, parts)
    if why:
        die(why)
    target = Path(store.lib, *parts)
    if target.is_symlink() or (target.exists() and not target.is_file()):
        die("the live path is not a plain file")
    root = Path(__file__).resolve().parents[2]
    backup = ""
    if target.is_file():
        broot = Path(os.environ.get("STUDIO_BACKUPS") or root / "backups")
        b = broot / ("edits-" + time.strftime("%Y%m%d")) / "studio" / ident / pkg["path"]
        b.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(target, b)
        backup = str(b)
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(text)
    pkg["outcome"] = "applied"; pkg["applied_at"] = int(time.time()); pkg["backup"] = backup
    done = files_dir(store, "done"); done.mkdir(parents=True, exist_ok=True)
    (done / (ident + ".txt")).write_text(text); (done / (ident + ".json")).write_text(json.dumps(pkg))
    src_j.unlink(); src_t.unlink()
    store.log_line(pkg["requester"], pkg["rank"], "file.write " + pkg["path"], "applied")
    print(json.dumps({"ok": True, "id": ident, "path": pkg["path"], "backup": backup,
                      "update": "update /" + pkg["path"][:-2] if pkg["path"].endswith(".c") else ""}))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--lib", required=True)
    ap.add_argument("--staging", required=True)
    ap.add_argument("--require-fixture", action="store_true")
    ap.add_argument("verb")
    args = ap.parse_args()
    lib = str(Path(args.lib).resolve())
    if args.require_fixture and lib == str(Path(PROD_LIB).resolve()):
        die("refusing the production library")
    if not Path(lib).is_dir():
        die("library missing")
    store = Store(lib, args.staging)
    verb = args.verb
    data = load_json(WRITE_MAX * 2 if verb == "draft-save" else 8000)
    files = {"draft-save": cmd_draft_save, "draft-load": cmd_draft_load, "draft-list": cmd_draft_list,
             "draft-delete": cmd_draft_delete, "draft-diff": cmd_draft_diff, "draft-check": cmd_draft_check,
             "file-request": cmd_file_request, "file-status": cmd_file_status, "file-view": cmd_file_view,
             "apply": cmd_apply}
    if verb in files:
        files[verb](store, data)
        return
    if verb == "status":
        cmd_status(store, data)
    elif verb == "redeem":
        cmd_redeem(store, data)
    elif verb == "rank":
        cmd_rank(store, data)
    elif verb == "submit":
        cmd_submit(store, data)
    elif verb == "review":
        cmd_review(store, data)
    elif verb == "approve":
        cmd_decide(store, data, "approve")
    elif verb == "reject":
        cmd_decide(store, data, "reject")
    elif verb == "commands":
        cmd_commands(store, data)
    elif verb == "browse":
        cmd_browse(store, data)
    else:
        die("unknown verb")


if __name__ == "__main__":
    main()
