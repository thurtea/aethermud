# Wizard's Castle and play-mode room: design report

Owner request 2026-11-26. Design only: nothing here is implemented, exported or installed. Every
statement cites the code it comes from; where the code does not answer, a question for the owner is
listed instead of an assumption. The castle is an original AetherMUD staff feature, not a RiftsMUD 2.1
recreation, unless the owner supplies historical material (question C3).

## 1. What Studio 1.3.0 can express for a new area

Source: AetherMUDStudio/src/AetherMUDStudio.Core/SandboxArea.cs (`SandboxRoom`, `Generate`, `Body`).

| Feature | New area in Studio | Generated LPC |
|---|---|---|
| Rooms and floors | Yes. Grid cells per floor (X, Y, Floor). Floor is layout only. | One file per room, `inherit ROOM` |
| Exits | Yes. Standard directions incl. up/down, custom one-word names, full paths outside the area | `set_exits(([ ... ]))` |
| Examinable items | Yes. Several names per item | `set_items(([ ({ names }) : "text" ]))` |
| Properties | Only light 0-3, indoors, no attack, no magic, no teleport | `set_property(...)` |
| Smell, listen | No (new rooms); kept as written on copied rooms | none |
| Search text | No | none |
| NPC or object spawns | No. `reset()` is generated empty | `void reset() { ::reset(); }` |
| Custom code, inherits | No. Hand-edited files open read-only | none |

Area ids are 1 to 4 lowercase segments (SandboxRules.ValidArea), so `castle/f001` is a valid area.
Export writes only `/domains/review/<area>/` and refuses an exit whose room is neither in the export
nor already on Fedora (1.2.0 export rule).

## 2. What it cannot express, and the recommended path for each

The mudlib already has the mechanisms; Studio has no way to write them.

| Gap | Existing mudlib mechanism | Recommendation |
|---|---|---|
| Search command with text | `std/room/senses.c` `set_search(item, string)`, verb `search` | Extend Studio. A literal call like set_smell; fits the E2 batch (smell, listen, items) |
| Hidden or secret exit revealed by search | `set_search(item, function)` plus `add_exit` (std/room/exits.c). Every exit in `__Exits` is listed and usable, so "hidden" means added at runtime | Hand-written LPC: one shared castle inheritable (below). Studio later writes only data for it |
| Locked or conditional exit | `add_exit(dir, dest, pre, post)`: a `pre` function returning 0 blocks the move. Keyed doors: `std/vault.c` `set_door`, `set_locked`, `set_open` | Hand-written LPC in the inheritable. Caution: `std/vault.c` defines `void clean_up() { return; }`, so a vault room is never unloaded once loaded |
| Triggers (say a word, pull a lever, timed event) | `add_action` in `init()`, `call_out` | Hand-written LPC in the inheritable |
| Custom room code | none | Hand-written LPC candidate in a worktree, installed by the owner's installer |
| Spawns (NPCs, objects) | `reset()` with `present()` guards (CLAUDE.md section 7) | Extend Studio in a later spawn batch (C4 lists E2-E5) |

Recommended structure: one hand-written, reviewed inheritable, for example
`/domains/castle/std/castle_room.c` (path to be decided with promotion). It holds all castle code once:
data-driven secret exits, locks and triggers read from room data. Each castle room stays a thin data file.
Studio would then need one bounded extension: pick that inherit and write the data calls (for example
`set_property("castle_secrets", ([ ... ]))`). Content stays editable in Studio; code is reviewed once.
A new non-std inheritable follows its installer's behavior. It is not under /std/ or /secure/, so the
full-restart rule does not apply, but the installer decides.

Rejected: generating per-room function code from Studio. Every room would carry its own closures,
nothing would be reviewed once, and the "hand edit opens read-only" rule would lock most rooms.

## 3. Building 100 floors without hand-placing every room

Facts that shape the approach:

- Test This Area (`ReviewCheck` in AetherMUDStudio.Terminal/Program.cs) runs 2 checks per room plus 2.
  The driver load uses one 60 s window (`DriverValidator.ValidateAsync(..., 60 s)`), and suite
  studio-review has `mode_timeout` 300 (tools/testsuite/run_suite.py). A whole 100-floor castle in one
  area will not fit. One floor per area does.
- Export refuses unresolved exits, so stairs to a floor that is not on Fedora yet are refused. Export
  floors bottom-up and add each floor's "up" stair when the floor above exists.
- Painting already handles corridors: one drag paints a row of rooms, and "Join painted neighbours"
  adds two-way exits (AreaAuthoringView PressCell, DragCell, ReleaseCell).

Recommendation:

1. First slice, by hand in Studio: area `castle/lobby` plus `castle/f001` to `castle/f003`, about
   10 to 15 rooms each (a corridor with side rooms and a stair room), so about 40 to 60 rooms. Each floor
   is its own export and its own Test This Area run. This tests the pattern, the stair links and the
   inheritable with secrets on one floor.
2. Then a floor template generator, built as a Studio batch: "Generate Floor from Template" (corridor
   length, side rooms, stair position, floor number). It creates rooms, exits and placeholder text in a
   new draft that the owner then edits. It writes only a local draft; export stays the normal
   owner-confirmed path. Generated text is marked as placeholder and counted as unfinished, so export
   waits until real descriptions exist. Nothing is invented as final content.
3. Descriptions for about 1,000 to 3,000 rooms are the real cost. Where they come from is an owner
   decision (question C1).

## 4. Load and memory cost on the live driver

From nightmare3_fluffos_v2/bin/mudos.cfg and the mudlib:

- Rooms load on first use. A room file is compiled when something enters it or references it.
- Idle rooms unload. `std/clean_up.c` (inherited through std/Object.c) destructs an environment-less
  object with no user inside when the driver calls clean_up. `time to clean up : 1200` (20 minutes).
  `time to reset : 1800`. `time to swap : 0` (never swaps).
- Exception: rooms inheriting `std/vault.c` never unload (its `clean_up` returns 0), so a castle full
  of doors would stay resident once visited.
- No object-count limit is configured. `object table size : 1501` and `hash table size : 7001` are
  hash sizes (performance), not caps. `maximum evaluation cost : 1000000` limits one execution, which
  matters for any code that loops over many rooms.
- Each room file is its own program. Memory per loaded room is program plus variables. A thin data file
  on a shared inheritable keeps the per-room program small, because the inherited code is compiled once.
- Virtual rooms exist (`master.c compile_object`, `std/virtual.c`, domains/Examples/virtual) but are
  hand-written LPC that Studio cannot author, and the default server path has a typo: it tests
  `file_size(tmp+",c")` with a comma (secure/daemon/master.c, compile_object), so only the
  `<file>.<ext>` form reaches a server. Pre-existing; not proposed for this work.
- Not measured: actual bytes per room. Measuring it needs an isolated driver run that loads N generated
  rooms and compares `memory_info()` before and after. I can prepare that harness as a suite when the
  owner wants it. No number is claimed here.

Practical reading: only visited floors cost memory, and they unload after 20 idle minutes unless they
use vault doors. One wizard walking 100 floors in under 20 minutes holds every visited floor at once.

## 5. Play-mode room: a wizard playing as a mortal

### Option A: temporarily remove the wizard's privileges (not recommended)

Files involved (all secure or inherited std, so full restart on install, CLAUDE.md section 5):

- `std/user.c set_position()`: refuses a self change ("DENIED self change"), needs an arch actor of
  higher rank, saves `position` in the player save. `refresh_command_path()`, `refresh_channels()`,
  `WIZTOOLS_D->remove_tools/give_tools`, `wiz_setup_workroom` run on every change.
- `secure/SimulEfun/pointers.c creatorp()`: a creator is any position not in `MORTAL_POSITIONS`
  (`secure/include/config.h`).
- `secure/daemon/master.c`: file and apply privileges come from `query_privs()` and groups
  (`member_group`, groups.cfg), not from position. A demoted wizard keeps file privileges, so it is not
  a true mortal unless these change too. The parked secure-privs-20261118 candidate touches the same
  master.c (overlap).
- `secure/daemon/first_admin.c`: the only existing exemption pattern in set_position.

Risks: position is saved, so a crash, disconnect or failed restore leaves the wizard a mortal at the
next login. Self change is refused, so only another arch can restore. With one head arch, that is a
lockout. Wiz tools are removed and re-issued, channels and command paths change, and every step is
logged as a rank change. It needs a new secure exemption, which conflicts with the parked secure-privs
policy.

### Option B: a separate mortal test character (recommended)

The wizard keeps their real character and privileges untouched. They log in a second character on a
second connection (a second Mudlet profile). Characters are created only by the login chargen
(chargen-ui installed 2026-11-25); a room cannot create one.

Existing commands a wizard can use on the online test character:

| Need | Command (file) | Limits from the code |
|---|---|---|
| Race | `setrcc <player> <race>` (cmds/adm/_setrcc.c) | Re-rolls attributes and pools. There is no plain `setrace` |
| OCC | `setocc <player> <occ>` (cmds/adm/_setocc.c) | Only when the character has no OCC; never replaces one; grants the kit once |
| OCC and race grants | `grantskills`, `grantrace` (cmds/adm) | Re-apply stored OCC and race grants |
| Skill | `setskill <player> <skill> <pct>` (cmds/adm/_setskill.c) | Any percentage; bypasses OCC rules |
| Level | `advance <player> [n]` (cmds/adm/_advance.c) | Up only, 1 to 5 per call, max 15; applies OCC HP dice, SDC, PPE, ISP |
| Items | `give <path> to <player>` (cmds/adm/_give.c); the test_prep rack (realms/thurtea/area/room/test_prep.c) | Existing items only |
| Reset | `playerwipe <name>` (cmds/adm/_playerwipe.c) | Deletes the save; refuses level 20 and above; then recreate in chargen |

Missing (would be new code): lowering a level, replacing an OCC, a one-step reset, and a room command
that applies a saved test preset. A play-mode room would only wrap the commands above for the wizard's
own designated test character. That is a later, separately approved batch.

Rules impact: `advance` applies the current level-gain code. Any change to level formulas, XP or gains
belongs to progression-20261125, which is HELD and must not be touched. `setskill` and `give` bypass OCC
skill rules and the economy for the test character. That is a test-only departure that needs owner
approval (question P2).

## 6. Questions for the owner (one per missing decision)

- C1. Who writes the room descriptions for the castle floors: you, other wizards in Studio, or the
  Prompt Assistant once it is approved?
- C2. How many rooms should a typical castle floor have (for example 10, 20 or 40)?
- C3. Was there a wizard castle or similar staff area in RiftsMUD 2.1 that this should follow, or is
  it an original AetherMUD feature?
- C4. Should the castle be enforced as staff-only in code, or rely on being unreachable by mortals
  (review areas are not access-restricted, and promotion is not built)?
- C5. Should a secret exit found by `search` open for the whole room until the next reset, or only for
  the wizard who found it?
- P1. Option A or B? Recommendation: B.
- P2. May test characters get skills and items outside their OCC rules through `setskill` and `give`,
  or must they follow OCC rules (`grantskills` only)?
- P3. To lower a test character's level, is `playerwipe` plus a new chargen acceptable, or do you
  want a level-down tool? A level-down tool would wait for the held progression decision.

## 7. Proposed order after approval

1. E2 (smell, listen, examinable items on copies) and search text, as already planned.
2. Castle first slice: the hand-written inheritable as a worktree candidate with its own suite, plus
   lobby and three floors authored in Studio and exported to /domains/review/castle/.
3. Studio: inherit choice and secret/lock data fields, then the floor template generator.
4. Play-mode room wrapper for option B, if approved.
