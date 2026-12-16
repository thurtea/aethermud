# Path to playable (updated 2026-12-09 evening)

Goal: a new player creates a character, starts in any of the three zones (Chi-Town, New Camelot, Splynn), hunts,
reaches level 3 and has things to do for the first hour. Level 2 needs 2,000 XP, level 3 4,000 (dog boy 2,200 /
4,400). Everything below is staged in one game batch, playfix-20261209 (25 files), proven by suite journey (52
checks) and installed with one full restart.

| # | Problem | Status |
|---|---|---|
| 1 | Kills paid 0 XP (rifts_combat.c cleared attackers before die()) | Staged: killxp (killer passed at 5 call sites) |
| 2 | Highway bandit, sliver stalker paid 0 (::die() without the killer) | Staged: killxp |
| 3 | Splynn: no level-1 target | Staged: Chi-Town road bandits on the West Road (owner 2026-12-09) |
| 4 | New Camelot: only the 12-XP magic bush | Staged: Chi-Town road bandits on Europe Road (owner 2026-12-09) |
| 5 | Camps refill only every 30 min | Staged: 10-minute refill in the three starter rooms (owner 2026-12-09) |
| 6 | Quests for levels 2 and 3 never played since the move | Your play-through, checklist below |
| 7 | Splynn has no quest | Deferred by the owner (no text invented); the help page points to New Camelot's quest |
| 8 | Advance 2 -> 3 untested | Journey J11 (all five characters) |
| 9 | New players not told where to hunt | Staged: help chi-town, new-camelot, splynn; pointer in getting-started |
| 10 | Load failures a player can reach | Staged: libfix (apprentice, politics for sheriff/council, ghosta, _ss). Sweep 2026-12-09: the other 10 failures are unlinked (standardOld, attic, adm.c, www who.c) |

## Phase 0: hostile NPCs near the Splynn and New Camelot starts (read from the lib, 2026-12-09)

XP = the NPC's exp after the level cap, / 50. Hits = vibro-knife (1d6 M.D., average 3.5) hits to kill. M.D.C. values
include the staged mdcnpc flags.

| Zone | NPC (file in domains/Praxis/monsters unless noted) | Room, steps | Level | Pool | Attack | XP | Hits | Level 1? |
|---|---|---|---|---|---|---|---|---|
| Splynn | kittani_warrior | splynn_pits, 2 (s, e) | 5 | 45 M.D.C. + 35 HP | 3d6 M.D. energy blade | 124 | ~13 | No: still fighting at 150 s (journey) |
| Splynn | kittani_overseer | splynn_docks, 2 (s, n) | 6 | 60 M.D.C. | none set | 0 | ~17 | No (calm, no XP) |
| Splynn | atlantean_guardian | ocean_rift, 3 | 7 | 90 M.D.C. | none set | 250 | ~26 | No |
| Splynn | sea_serpent | ocean_rift, 3 | 8 | 120 M.D.C. | none set | 300 | ~35 | No |
| Splynn | gargoyle_raider | alvurron_gate, 4 | 7 | 70 M.D.C. | M.D. (M.D.C. race) | 250 | ~20 | No |
| Splynn | gargoyle | alvurron_quarter, 5 | 5 | M.D.C. race, 40 HP | M.D. | 124 | ~6 | No: its blows are M.D. |
| New Camelot | magic_bush | camelot_garden, 2 (n, nw) | 2 | 25 S.D.C. + 10 HP | none | 12 | 1 | Yes, but ~170 kills to level 2 |
| New Camelot | newcamelot/npcs/lesser_fire_elemental | academy_summoning, 4 | 8 | 90 M.D.C. | none set | 300 | ~26 | No |
| New Camelot | newcamelot/npcs/dragon_knight | training_grounds, 4 | 12 | 180 M.D.C. | none set | 1,200 | ~52 | No |
Townsfolk (merchants, slaves, students, squire, stable hand) have no exp: 0 XP, not hunting targets.
Options for both starter rooms (existing files): chitown/monsters/bandit (level 3, 60 S.D.C. + 40 HP, 1 hit, 200 XP
by its hook; staged default), Praxis highway_bandit (level 3, 35 + 25, 1 hit, 61 XP, drops the bounty patch),
Praxis coalition_grunt (level 3, 45 + 28, 1 hit, 61 XP).
Refill (10-minute default) and XP per hour: see docs/owner-decisions.md, Needs owner 2026-12-09.

## Play-through checklist (your character, after playfix is installed; exact commands)

Chi-Town, Stolen Goods (start at the Chi-Town gate):
  north, north, west            (CS armory)      say work        quests
  east, south, south            (gate)           south, south, east   (bandit camp)
  kill bandit                   three times (new bandits every 10 minutes)        quests   (3/3)
  west, north, north, north, north, west   (armory)   say done   expect +2,000 XP, 800 credits   score
Chi-Town, Praxis Tear Report (at the Chi-Town gate):
  say rift                      quests
  south, south, west, north, north, down   (the tear)   in   (demon sliver)   out
  up, south, south, east, north, north     (gate)       say report   expect +2,200 XP
  advance                       (level 2, and again at 4,000 XP for level 3)
New Camelot, The Black Forest Nexus (start at the Great Gate):
  north, north                  (Pendragon Inn)  say forest      quests
  south, south, south, south    (Black Forest)   get stone       quests   (stone found)
  north, north, north, north    (Pendragon Inn)  say found       expect +2,500 XP
  south, south, south           (Europe Road)    kill bandit     (starter hunting)
Splynn (start at the Rift Arrival Plaza):
  help splynn    south, south, south, west   (West Road)   kill bandit   score
Note what failed, the exact reply and the time; one nexus stone exists per 30-minute reset.

## Deferred (NOT on the path)

Studio apps beyond the 1.9.0 builds, workspace cleanup, www/ pages, handbooks, driver work (none needed: the sweep
found nothing pointing at the driver), Tasks changes (1.3.6 staged), guide-number work (XP chart, level tables),
the Splynn first quest (owner 2026-12-09: not now), faerie magic, psi-sword, Great Horned and Godling pools, vehicle codes and the other Needs owner rows.
