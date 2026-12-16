# World realignment plan: replacing the Praxis base with a RiftsMUD-shaped world

DRAFT 2026-11-16. Nothing in this plan has been executed. Based on read-only
measurements of the lib, `RiftsMUD Memories.txt`, and `zone-expansion-plan.md`.

## 1. What Praxis is today

`domains/Praxis/` has 165 top-level entries and about 380 `.c` files. It is two different things mixed together:

| Part | Size | Nature |
|------|------|--------|
| `standardOld/` | 133 files, 82 "Nightmare" mentions | Legacy NM3 reference code, unreachable by design |
| Top-level legacy | ~143 files: guild halls (cleric, fighter, kataan), council/voting, hotel and inn rooms, forests, highways, jungle, lpmud_room, e_boc_la*, `mountains/`, `orc_valley/`, `cemetary/` | Nightmare III town and wilderness. Guild joins are already retired. |
| Rifts-native content stored here | `equipment/` 91, `monsters/` 44, `obj/` 50, `quests/` 13, `vehicles/` 10, `npcs/` 7 | Shared game content that merely lives under the Praxis name |
| Splynn | `areas/splynn/` (about 40 files, incl. Alvurron, catacombs, ocean rift) | A whole Atlantis zone filed under Praxis |
| Hub services | `rifts_welcome`, `areas/monument_square`, `bank`, post, hospital, `setter.c` (chargen guide), Moxim, bounty board | The only parts that act as a "city" |

The memories file says the original game was three areas joined by Moxim:
Chi-Town (Americas), Splynn (Atlantis) and New Camelot (Europe), plus other
worlds. There was no Praxis. Praxis is an artifact of the Nightmare III base.

## 2. How tightly the engine depends on it

Hard-coded Praxis paths outside Praxis:

- `std/user.c`: arrival room `rifts_welcome` (2 places), `death/death_room` (3), fallback `square` (1).
- `secure/include/dirs.h`: `DIR_STANDARD_DOMAIN` = Praxis.
- `daemon/rifts_start_d.c`: `EQ_PATH` plus 4 power armor paths.
- `cmds/mortal/_rift.c`: the Splynn rift destination.
- About 35 equipment files, 29 monsters, 17 obj, plus Chi-Town (18), Horton (7), New Camelot (4), Lone Star, Puerto Angel, NGR, Lazlo reference Praxis equipment, monsters or rooms.
- 15 of 16 player saves hold a Praxis path (mostly last location; a few hold equipment such as `rations`, `vibro_knife`, `sword_of_atlantis`). Nearly all are test characters.
- `CLAUDE.md` currently says not to move the equipment paths. That rule exists because of exactly these references and must be updated once they are rewritten.

Conclusion: a rewrite is feasible, but moving the equipment, monster and obj
trees means rewriting about 150 path references plus saved item paths.

## 3. Target structure

```
domains/
  nexus/        arrival + Moxim hub (new): rift arrival, Moxim, bank, post, hospital, chargen guide, one stall
  rifts/        shared content (moved from Praxis): equipment/, monsters/, obj/, quests/, vehicles/, npcs/
  atlantis/     Splynn, Alvurron, catacombs, ocean rift, Preserves (moved from Praxis/areas/splynn)
  chitown/  newcamelot/  tolkeen/  LoneStar/  Horton/  PuertoAngel/  NGR/  Lazlo/  demon_plane/   (unchanged)
  stormshire/   (new later, Federation of Magic)
  adm/  wizards/  Examples/   (unchanged)
```

Engine paths go behind one new include, `secure/include/rifts_paths.h`
(`START_ROOM`, `DEATH_ROOM`, `FALLBACK_ROOM`, `EQ_PATH`, `MONSTER_PATH`), so future
moves are one-line changes.

## 4. Phases

Each phase ends with a clean boot, a clean `log/catch`, and the scripted test run.

0. **Backup.** Stop the MUD, tar the whole tree (only the July tarball exists), verify the checksum, restart.
1. **Classify (read-only).** One manifest for every Praxis file: KEEP-MOVE (rifts/nexus/atlantis), RETIRE (legacy), or REWRITE. Nothing moves yet.
2. **Path indirection.** Add `rifts_paths.h`; switch `std/user.c`, `rifts_start_d.c`, `_rift.c`, `dirs.h` to it with the values unchanged. Full reboot. Behavior identical.
3. **Compile sweep tool.** A temporary boot-time daemon that loads every `.c` under `domains/` and logs failures, so moves can be verified without an admin login.
4. **Move content.** `equipment/`, `monsters/`, `obj/`, `quests/`, `vehicles/`, `npcs/` to `domains/rifts/`; `areas/splynn/` to `domains/atlantis/`. Rewrite references with a script, rerun the sweep, and leave one-line stub inherits at old paths only for items found in player saves.
5. **Build the nexus.** New arrival hub with Moxim and the three-area rift structure, bank, post, hospital and chargen guide copied over and re-described for Rifts. Point `START_ROOM` at it.
6. **Retire legacy.** Move `standardOld/`, guild halls, council/voting, hotel/inn legacy rooms and the unreferenced wilderness to `TO-DELETE/` after the sweep shows nothing references them.
7. **Content sprints** from `zone-expansion-plan.md`: Splynn Preserves, Stormshire, Europe connectors, Lone Star, then the first real stall in the Splynn Market (shops there were part of the original game).

## 5. Risks

- Full reboots are needed for every `std/` change; the MUD has no autostart.
- Saved last-location paths will dangle after moves. Login code should fall back to `START_ROOM`; this must be verified, not assumed.
- Any file moved without its references updated fails to load and can take out NPCs or rooms silently (see the 2026-07-08 `std/monster` outage; errors appear in `log/errors/`).
- The queued shop work stays valid: `shop_d` only needs the stall's room path.

## 6. Decisions needed

1. Hub model: a small nexus hub with Moxim (recommended, matches the memories), or keep a city-style hub.
2. Are the 15 `pt*`/test characters disposable? If yes, no saved-item compatibility stubs are needed and the work is simpler.
3. Go-ahead for phase 0 and 1 now (backup, then classification only).

## 7. Rifts feature gaps found while reading (Sunaj Assassin)

Per the owner: Sunaj Assassins are Atlanteans who type `clan aerihman` after finishing character creation. They then get the OCC, Sunaj armor, and extra tattoo options, which staff grant with the tattoo-gun wiz-tool.

Checked against the lib on 2026-11-16:

| Piece | State |
|-------|-------|
| `clan aerihman` command (`cmds/mortal/_clan.c`) | Works as described: Atlantean (or clue-holder) only, sets OCC, 20 tattoo slots, grants Shadow Meld, joins the Aerihman and Sunaj factions, logs to `rp_wizard/clan` |
| OCC package | Granted through `grant_occ_package`; it is a second kit on top of the chargen kit (extra credits and gear). Confirm this is intended. |
| **Sunaj armor** | **Missing.** The kit is two vibro knives and a leather jacket (the generic assassin kit). No Sunaj armor item exists, although the help text promised "Atlantean combat armor in dark colors". |
| **Extra tattoo options** | **Thin.** Only one tattoo is flagged Sunaj-only (Shadow Meld). Extra slots exist, but there are few Sunaj-specific tattoos to fill them. |
| Tattoo-gun | Grants any tattoo to a player; a Sunaj-only tattoo given to a non-Sunaj only prints a warning and proceeds. |
| Help text | Fixed 2026-11-16: `help sunaj assassin` and `help clan` now describe `clan aerihman` (they previously said "10 kills and faction 200"). |
| `occ.c` eligibility | Still has a kills/faction path for Sunaj (10 kills, faction 200). Decide whether to remove it so `clan aerihman` is the only route. |

Proposed work: design a dark Atlantean "Sunaj combat armor" item, give it in the Sunaj kit, add several Sunaj-only tattoos, and remove the stale eligibility path. Not started.
