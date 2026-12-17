#!/usr/bin/env python3
"""Draft of the owner's next Claude Code prompt (Tasks: Next Prompt; tools/studio/tasks.sh --next-prompt).

2026-12-11 rewrite for the simple workflow (CLAUDE.md 2026-12-10): Claude edits the live lib directly, compile-checks,
and hands the owner one update or restart command. There are no installers, test batches or background runs any more,
so the draft is built only from what is true now: the game's state (./mud.sh status), whether lib files changed after
the last restart, log/errors, git status, and the owner's lists in docs/finish-list.md and docs/next-steps.md.
Read only: nothing is started, written or sent. The 1.x generator is in Git history.
Usage: next_prompt.py --root <project root> [--state <Tasks state dir>]"""
import argparse, os, re, subprocess, sys, time
from pathlib import Path

HEADER = "First, read CLAUDE.md"


def read(p):
    try:
        return Path(p).read_text(errors="replace")
    except OSError:
        return ""


def run(cmd, cwd):
    try:
        return subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, timeout=30).stdout
    except (OSError, subprocess.TimeoutExpired):
        return ""


def section(text, title):
    """The lines under a '## title' heading of a markdown file, up to the next heading."""
    out, on = [], False
    for l in text.splitlines():
        if l.startswith("## "):
            on = l[3:].strip().lower().startswith(title.lower())
            continue
        if on and l.strip():
            out.append(l.rstrip())
    return out


def last_restart(lib):
    """Time of the last driver start, from log/restarts (mud-loop lines) or None."""
    best = None
    for l in read(lib / "log/restarts").splitlines():
        m = re.match(r"\[mud-loop\] (\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)", l)
        if m:
            best = m.group(1)
    if not best:
        return None
    return time.mktime(time.strptime(best, "%Y-%m-%d %H:%M:%S"))


def changed_since(lib, t):
    skip = ("log/", "secure/save/", "daemon/save/", "tmp/")
    n = []
    for p in lib.rglob("*"):
        rel = str(p.relative_to(lib))
        if p.is_file() and p.suffix in (".c", ".h") and not rel.startswith(skip) and p.stat().st_mtime > t:
            n.append(rel)
    return sorted(n)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", required=True)
    ap.add_argument("--lib", default=os.environ.get("STUDIO_LIB"))
    ap.add_argument("--state", default="")
    a = ap.parse_args()
    root = Path(a.root).resolve()
    lib = Path(a.lib).resolve() if a.lib else root / "lib"
    if not (root / "mud.sh").is_file() or not lib.is_dir():
        print("not an AetherMUD root: " + str(root))
        return 2

    status = run([str(root / "mud.sh"), "status"], root)
    up = next((l.replace("[mud]", "").strip() for l in status.splitlines() if "RUNNING" in l or "STOPPED" in l), "unknown")
    t = last_restart(lib)
    pending = changed_since(lib, t) if t else []
    errors = [p for p in (lib / "log/errors").rglob("*") if p.is_file() and p.stat().st_size] if (lib / "log/errors").is_dir() else []
    git = run(["git", "status", "--short"], root).splitlines()
    head = run(["git", "log", "-1", "--format=%h %ci"], root).strip()
    finish = read(root / "docs/finish-list.md")
    mine = section(finish, "Still yours")
    queued = [l for l in section(finish, "Queued items") if l.startswith("| ") and not l.startswith("| #") and "---" not in l]

    out = []
    out.append(HEADER + " and follow it: edit the live lib directly (backup first), compile check with "
               "tools/compile_check, rerun driver-modern/modload_test.py after a big change, then give me ONE command "
               "(update <file>, or ./mud.sh restart for /std, /secure or daemons). No commits, pushes, suites, driver "
               "start or stop, sudo or deleting. Decide design questions yourself and record them in "
               "docs/owner-decisions.md as delegated defaults; ask me only what only my memory can answer.")
    out.append("")
    out.append("STATE (verify against the logs; they win over this text):")
    out.append(f"- Game: {up}." + (f" Last driver start {time.strftime('%Y-%m-%d %H:%M', time.localtime(t))}." if t else ""))
    if pending:
        out.append(f"- {len(pending)} lib file(s) changed after that start, not live until I update or restart: "
                   + ", ".join(pending[:8]) + (" ..." if len(pending) > 8 else ""))
    out.append("- log/errors: " + ("empty." if not errors else f"{len(errors)} file(s): "
               + ", ".join(str(p.relative_to(lib)) for p in errors[:5])))
    out.append(f"- Git: last commit {head or '?'}; {len(git)} uncommitted change(s).")
    out.append("- Status docs: docs/CURRENT.md, docs/finish-list.md, docs/next-steps.md.")
    out.append("")
    out.append("WORK, in order:")
    n = 1
    out.append(f"{n}. Fix what I report below from playing (write it here before sending): ")
    n += 1
    for q in queued[:4]:
        cells = [c.strip() for c in q.strip("|").split("|")]
        if len(cells) >= 3:
            out.append(f"{n}. {cells[1]} ({cells[2]}).")
            n += 1
    out.append(f"{n}. Update docs/CURRENT.md, docs/finish-list.md and docs/next-steps.md last.")
    if mine:
        out.append("")
        out.append("Still mine (do not do these): " + " ".join(re.sub(r"^\d+\.\s*", "", m).strip() for m in mine[:6]))
    out.append("")
    out.append("REPLY in 10 lines or fewer: what changed, the one command I run, anything blocked on me.")
    print("\n".join(out))
    return 0


if __name__ == "__main__":
    sys.exit(main())
