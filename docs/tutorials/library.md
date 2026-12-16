# Tutorial: the mudlib (Nightmare III, converting to RiftsMUD 2.1)

Staff-internal. Contains server paths; do not publish.

## What it is

The library is all the LPC the driver runs: `nightmare3_fluffos_v2/lib/`. It started as Nightmare III and is being
converted into a recreation of RiftsMUD 2.1 (Palladium Rifts). Rules and sources: `CLAUDE.md` sections 1 and 6-8,
`docs/reference/riftsmud/`.

## 1. Find your way around

| Folder | What lives there |
|---|---|
| `std/` | Inherited base objects: `user.c`, `living.c`, `monster.c`, `room.c`, `armour.c`, `weapon.c` |
| `daemon/` | Game systems: races `rifts.c`, OCCs `occ.c`, starting kits `rifts_start_d.c`, skills `rifts_skills.c`, spells `rifts_spells_d.c`, psionics `rifts_psionics_d.c`, combat `rifts_combat.c`, help `help.c` |
| `cmds/mortal/` | Player commands, one file each (`_score.c` is `score`) |
| `cmds/creator/`, `cmds/adm/`, `secure/cmds/` | Staff commands |
| `domains/` | The world: `Praxis`, `chitown`, `newcamelot`, `tolkeen`, `LoneStar`, `Horton`, `castle`, `review` (Studio exports) |
| `domains/adm/wiz_tools/` | Staff of Demotion, Dominion and Creation, RP tool, tattoo gun, admin ring |
| `doc/help/user/` | Player help pages (no file extension) |
| `secure/save/`, `daemon/save/` | Save data. Never edited by hand |
| `log/errors/` | Compile errors, one file per top folder |

Today's content (2026-11-30): 62 player races (56 open at creation), 66 OCC names, 146 skills, 114 spells, 50 psionic
powers, 338 help pages, about 548 room files under `domains/`.

## 2. Conventions that keep things working

- Rooms clone their NPCs and objects in `reset()` with `present()` guards, never in `create()`, and never describe them in
  `set_long()`.
- `set_smell()` and `set_listen()` text appears only on explicit smell/listen.
- Containers use `set_max_encumbrance(n)`.
- MDC creatures: `set_property("mdc_creature", 1)`, `set_stats("MDC", n)` and `set_stats("max_MDC", n)`.
- `log_file()` already prefixes `/log/`: pass `"adm/setrole"`, never `"/log/..."`.
- Properties are transient unless `std/user/autosave.c` saves them explicitly.
- A daemon needed at boot goes in `secure/cfg/preload.cfg`.
- American spelling in strings, but never rename `armour.c`, `armour.h` or the `ARMOUR` macro.

## 3. How a change reaches the live game

Nobody edits the live library by hand. Every change goes the same way:

1. **Worktree.** Copy the live files into `worktrees/<name>-<date>/lib/` (and `baseline/` for comparison), list them in
   `docs/files.txt`, and make the change there.
2. **Compile check.** `evidence/compile_check.py` in an isolated fixture (see the driver tutorial).
3. **Suite.** A harness in `evidence/` that plays the change in a private copy of the game, with an `unpatched` mode
   (live) and a `candidate` mode (live plus the change). Register it in `tools/testsuite/run_suite.py` `SUITES`, add a
   request to `tools/testsuite/runlist.json` and put it in the `batch`.
4. **Owner runs it** from Studio or the Tasks console. The report is read from `test-reports/`.
5. **Installer.** `scripts/apply-<name>.sh` with `--check`, a private backup in `backups/`, `--rollback`, and an offline test
   on a disposable tree. It refuses while anyone is connected, and does the full stop and start itself when `/std/` or
   `/secure/` files are involved.
6. **Owner installs** after a passing run, then does the after-boot checklist the installer prints and looks for new lines
   in `lib/log/errors/`.

## 4. When does a change need a restart?

| Changed | What the installer does |
|---|---|
| Help or news text | Nothing: read from disk at each request |
| A room, command or daemon | Treated as a full restart when in doubt (CLAUDE.md section 5) |
| Anything inherited under `/std/` | Full stop and start |
| Anything under `/secure/` | Full stop and start |

## 5. Write a help page

Put a plain text file in `doc/help/user/<topic>` with no extension, in the style of the pages next to it. Only write what
the code does: read the command first. `help <topic>` finds it at once; spaces, hyphens and underscores in topic names
are interchangeable.

## 6. Where the library work stands

- Installed this week: map test, help/face fixes, Wizard's Castle, trade fix, vitals prompt, one-word casting, emotes,
  description spacing, prowl, psi-sword timer, call_out fixes, content batches (lake path, lockers, Preserves trail,
  testchar presets), grant fix, Cyber-Knight psi-sword, defect fixes (NPC pools, extra attacks, skill slots, mend
  wounds), admin ring and its fix, staff news.
- Waiting for a test run: helptopics, mdsdc (spell MD on humans), carrylimit.
- Open owner questions: `docs/owner-decisions.md` "Needs owner".
