# Feature matrix

Source/confidence key: **W** = owner-copied website text (provenance gap), **R** = owner recollection,
**A** = owner-approved rule, **S2001** = riftsmud.com race/OCC page (June 2001, secondary), **S2009** = riftsmud.org help index (May 2009, RiftsMUD 2.1 era, primary), **C** = read from current source on 2026-11-18, **T** = tested
(location of evidence given), **U** = untested. Paths are relative to `nightmare3_fluffos_v2/lib/`.

Use this to choose implementation work. "Gap" lists the next concrete action.

| Feature | Evidence | Current local code | Tested | Gap / discrepancy | Confidence |
|---|---|---|---|---|---|
| 50+ races, 50 OCCs, 150 skills | W (Memories 125-131); target lists S2001, S2009 below | C 2026-11-30: 62 player races + 1 admin (`daemon/rifts.c` rifts_races_list), all 50 S2001 races present, 56 offered at creation (6 unsourced races hidden, setter.c UNOPENED_RACES), 19 OCC-eligible, 36 with a detailed `query_race_data` entry; 66 OCC names (64 distinct `query_occ` entries, `daemon/occ.c`); 146 distinct skills; 114 spells; 50 psionic powers | T: racecheck 2026-11-29 (61 of 62 races through real chargen; dog boy needed the elective picks, then passed in dogboy 7/7); occcheck1/2 2026-11-29 (all 66 OCC names via setocc); spellcheck 16 of 114 spells | See the target checklists below | C counts; T breadth only |
| Help index | W (Memories 241-282); S2009 | `doc/help/`: helpall run suite-20261201-001803-df7fe4 (live, 2026-12-01): 202 of 218 topics showed a page; 'psionics' also has a page (the harness wrongly failed it for quoting "What?"), so 203 of 218 resolve. The 2026-11-30 count of 205 was wrong (laugh, thank, think do not resolve through cmds/hold/emotes/help). Missing 15: assistance, bot, bots, icq, information, insert, introduction, introduction2, laugh, rules.990925, rules.old, thank, think, three strikes policy, wizardship.old. helpalias-20261201 covers five by alias (three strikes policy, icq, laugh, thank, think): suite passed 9/9 (run suite-20261201-154233-73559b), not installed | T: helpall (page shown; content fidelity unknown); helpalias | The other 10 are 'not recreated' (owner decision C2): PLACEHOLDER pages built (defaults1-20261201), not installed; they do not count as recreated topics | Medium |
| Exits bold green | R, A | `std/user.c` room display | T: probe ansi A01 passed (run suite-20261201-020700-122391, queue q-20261201-013610-16e400) | None | High |
| Tell/reply prefix bold blue | A supersedes R | `_tell.c`, `_reply.c`, `std/user.c` | T `worktrees/tellprefix-20261117/evidence/` (deployed) | None | High |
| OOC color | R: red-and-white | `cmds/mortal/_ooc.c` sends class "ooc"; `std/user.c:1509` colors it `%^RED%^` only | T: probe ansi A03 passed (red), A04 failed (no white; run suite-20261201-020700-122391) | Plain red, no white, live. PLACEHOLDER split built (defaults1-20261201: [ ] red, OOC white; owner decision C4), not installed | R vs C |
| Radio green | R | `cmds/mortal/_radio.c` | T: probe ansi A02 passed (green [Radio 14] prefix; run suite-20261201-020700-122391) | None | Medium |
| ASCII score/eq, blue status | R | `score`, `eq` commands | T: probe ansi A05 (blue status) and A06 (eq without color) passed (run suite-20261201-020700-122391) | Layout fidelity not judged | Medium |
| Green PA HUD | R | HUD text in power armor and helmet objects (e.g. `power_armor/CS_Terror_Trooper.c`, `NGR/equipment/triax_helmet.c`) | T: probe ansi A07 failed: no power armor prints a HUD line (SAMAS worn, run suite-20261201-020700-122391) | No HUD live. PLACEHOLDER HUD line and 'hud' command built (defaults1-20261201, owner decision N10), not installed | Low |
| Race-based healing (Juicer fast, dragon slower, human slow) | R | Corrected 2026-12-01: `std/user.c:2127-2203` rifts_hp_regen_tick already heals by race and OCC (Juicer 120 s, regeneration races 300 s, dragons 600 s, Cyber-Knight 900 s, others 1800 s per tick); the 2026-11-18 reading looked only at NM3 do_healing() | C | Order matches R; numbers are local. PLACEHOLDER: moved unchanged into one table, /daemon/heal_rates_d.c (defaults1-20261201, owner decision C3), not installed | R; C |
| Auto-grant race/OCC abilities | R | `daemon/rifts_start_d.c` starting packages | T: probe grants1 61/77 (run suite-20261201-021035-d885ba): 8 of 8 spell/psionic races pass; 51 of 66 OCC packages pass; the other 15 miss only bonus skills the table stores without a percentage (C5); 31 OCCs list entries not in the skill table (G98) | Bonus skills: hold as named skills, bonuses wait for book values (C5, not built). Four missing entries added as PLACEHOLDER (law: general, heraldry, chemistry: analytical, holography; defaults1-20261201, C1), not installed | Medium |
| Skill picker | Proposal only | none found | n/a | Desired improvement, not historical | Proposal |
| GHD MDC body | R | `daemon/rifts.c:462,558` GHD race entries | T: probe itemfx1 F07 passed (run suite-20261201-015315-4de221) | None | Medium |
| Metamorphosis / human-size armor | R | `cmds/mortal/_metamorph.c`; `std/armour.c:43` checks the `metamorphed` property | T: probe itemfx2 G08 passed (run suite-20261201-020035-e384e1) | None | Medium |
| Telepathy, Swimasafish, Windrush | R | `rifts_psionics_d.c`, `cmds/mortal/_telepathy.c`; Swimasafish and Windrush in `rifts_spells_d.c` | T: Swimasafish (6 PPE) and Windrush (8 PPE) cast at their data cost (spellcheck5, spellcheck4); Windrush blows the hydra out (worldwalk3 W3-02). Telepathy not judged: harness defect in psicheck2 (caster not introduced), fixed, rerun needed | Telepathy rerun | Medium |
| Sword of Atlantis, Splynn ocean rift | R | `domains/Praxis/areas/splynn/ocean_rift.c`, `equipment/sword_of_atlantis.c` | T: ocean rift walk and the sword's 5d6 MD pass (worldwalk2 W2-06, itemfx2 G04); +3 strike and +2 parry never applied (G05, G06 failed; rifts_combat.c:1055, :1081 never read bonus_strike/bonus_parry) | Fix built (fixes-20261201, N6), not installed | Medium |
| Rocky's PPE armor talisman | R: 100 MD, activate from inventory, race-restricted | `equipment/armor_talisman.c`: 100 MDC, absorbs while carried, `activate talisman` 20 PPE to 100, restricted for Hawrk-duhk/Hawrk-ka; `monsters/rocky_barkeep.c` | T: probe itemfx1 F04-F06 passed (run suite-20261201-015315-4de221) | Matches R in shape. Which races are restricted is not in R | Medium |
| Hidden black market via pillar knock | R: near Rocky's, west/north, knock pillar | `splynn_back_alley.c`: `knock pillar` opens west to `splynn_black_market.c`. Route: Rocky's (Splynn) south to south_road, west_road, south to back_alley | T: probe worldwalk2 W2-01 passed (knock pillar opens west; run suite-20261201-014234-07e1fb) | **Discrepancy to check**: R says west/north of Rocky's; code is reached southward. Also `set_long` spells out "type 'knock pillar'" (the original may have been hidden) | R vs C |
| Black market stock: invisibility armor, net guns | R | `splynn_black_market.c` describes "a net launcher" in the room text; stock list not verified | T: W2-02 (predator armor, net gun, plasma pistol listed) and W2-03 (buy net gun) passed; W2-04 failed: worn predator armor gives no invisibility or camouflage (its is_invisible and optical_camo properties are never read) | Owner decision N5: stays description only | Low |
| Hydra/Windrush, pushable rock, obsidian blade | R | `domains/chitown/areas/chitown_hydra_lair.c` (`push rock`), `chitown_hydra_treasure.c`, `equipment/obsidian_blade.c`; Praxis `hydra_lair.c`, `monsters/hydra.c` (windrush) | T: worldwalk3 W3-01 to W3-04 passed (both lairs: hydra blocks, windrush, push rock, obsidian blade), itemfx2 G07 passed | There are two hydra lairs (Praxis and Chi-Town); decide which is canonical | Medium |
| Flame hilt | R | `equipment/flame_hilt.c`: 10 PPE, 5-minute flame blade | T: probe itemfx1 F01-F03 passed (10 PPE, 4d6 MD blade, refused at 5 PPE) | Durations/costs are local choices | Medium |
| Ghostly Katana, catacombs | R | `equipment/ghostly_katana.c`: `armor_bypass`, MDC to MDC and SDC to SDC; `splynn/catacomb_chamber.c` | T: W2-05 (catacombs) and G01-G02 (MDC only on the dragon, passes MDC armor) passed; G03 failed: 1400 S.D.C. from one hit on an S.D.C. being (x 100, daemon/rifts_combat.c:1525) | Fix built (fixes-20261201, N3), not installed | Medium |
| Moxim rift travel | R: `rift <dest>`, credits, incantation, temporary rift, manual entry, shared | `monsters/moxim.c`: `rift <dest>` command, checks and deducts credits, speaks a line, clones a portal; 500 credits (Praxis 200) | T: W2-07, W2-08, W2-10 passed (500 credits, arrival, closes within 32 s); W2-09 failed (closes 1 s after the first traveler, and the second traveler's 'enter rift' boarded the hover cycle). Fix built: fixes-20261201 (N4), not installed | Verify the portal is temporary, entered manually and usable by others. Passing travel tests is not proof of fidelity | Medium |
| Falconry | R: trade item for hawk, follows, eats corpses, skill-based commands | `npcs/falconer.c` trades a leather glove for `equipment/trained_hawk.c` (`std/rifts_pet`, `eat_from_room()`, Falconry skill checks) | U | Percentages are R-illustrative only | Medium |
| Wizard-lounge "majestic hawk" | none (local addition) | `equipment/new_trained_hawk.c`: re-read 2026-11-30, no generator text left in the file (the defect below is gone) | C | None found on 2026-11-30; not compiled or tested here | High (C) |
| Inventory persistence; rare items drop on logout | R | `std/user/autosave.c:45` skips `no_keep` items | T `worktrees/batch-20261118/evidence/combined.txt` | Rule changes need approval | High |
| Housing / storage lockers | Plan | Barracks "locker" scenery and Praxis hotel rooms only | T: suite lockers passed (run suite-20261126-200718-e4486b); owner default 'lockers free, no Camelot locker' (owner-decisions.md) | Lockers exist (e.g. `areas/splynn/splynn_lockers.c`); housing still not implemented | n/a |
| Slave trading (buy and own) | W (Atlantis: "the active ability to buy and own slaves") | C 2026-12-02: `cmds/mortal/_slave.c` (list, claim, free; only in rooms whose path contains "splynn"); `domains/Praxis/monsters/splynn_slave.c` (rifts_npc, random race of 6, properties is_slave and owned_by); `areas/splynn/slave_pens.c` reset keeps 2 slaves; `splynn_pits.c` 2 Kittani warriors; `alvurron/alvurron_slave_pens.c` overseer only; `splynn_market.c` holds the scarred slave (`areas/splynn/shadow_slave.c`, clue NPC, no is_slave) | U | No purchase: claim is free. "They will now follow you" but nothing reads owned_by or following, so no slave follows. Ownership is an NPC property: lost at reboot, not in any save, freed slaves can be claimed by anyone. Command help says "must be for sale"; nothing is for sale. Rules wait for the owner | W vs C |
| Lone Star | W (CS mutant research HQ, heavy patrols, D-bees captured) | C: 7 rooms (gate, plaza, lab, containment, perimeter, barracks, supply), 3 NPCs (dog boy guard, scientist, supply officer, a rifts_vendor) and 1 monster; entry Praxis nexus_approach north to the gate (the gate returns west); no Moxim destination | T: worldwalk1 rooms load | Sample only; layout and NPCs wait for the owner | Low |
| Puerto Angel | W (vampires roam, beaches, tolerant unless attacked) | C: 7 rooms (outskirts, main street, cantina, residential, church, beach, harbor), 4 NPCs plus Praxis wild_vampire, `equipment/silver_cross.c`; entry Chi-Town illinois_road south to the outskirts (two-way); no Moxim destination | T: worldwalk1 rooms load | Sample only; layout and NPCs wait for the owner | Low |
| Player shops | Local addition | `daemon/shop_d.c`, `obj/shop_stall.c`, `_stall.c` | T: probe worldwalk3 W3-05 to W3-08 passed (Staff of Dominion 11 create, assign, owner 'stall', remove; run suite-20261201-014759-9d358c) | | Medium |
| World rooms and exits (Chi-Town, New Camelot, Splynn, Praxis and 9 more areas) | R (locations) | 13 area groups, 588 room files | T: probe worldwalk1 31/40 (run suite-20261201-013614-59fcf6): every room loads and every exit leads to a loading room in all areas except Praxis (7 old rooms fail to compile: standardOld/hall to hall5, supply2, attic/class_change; 11 exits lead to domains that do not exist: Milieu, Newbie, Orlith, Library, NorthForest, Desert, Jungle, Under, realms/grumpy, realms/lassondra); one-way exits in chitown 3, newcamelot 1, praxis 13+, splynn 4, lazlo 3, wizards 3 | W1 built (fixes-20261201: dead exits removed from 11 rooms, rogue_join down to rogue_hall), not installed; W2: no exit added (no approved pair qualifies; none is a trap); standardOld/ and attic/ left unlinked | High (T) |
| Spells and psionics: cost and no error | lib data | `daemon/rifts_spells_d.c`, `daemon/rifts_psionics_d.c` | T: spellcheck2-5 (2026-12-01): 97 of 98 spells cast at exactly their data P.P.E. cost with no error; teleport errors (fix built, fixes-20261201); the other 16 spells passed spellcheck-20261129. psicheck2: 14 of 35 powers at exactly their data I.S.P. cost; 21 not judged (harness defect, fixed, rerun needed); 15 more passed psicheck-20261129. Effects not judged | psicheck2 rerun in the Ready to Test batch (harness fixed) | Medium |
| Saving throws page | lib command | `cmds/mortal/_saving_throws.c` (command saving_throws); guide1 adds `_saving.c` and `_saves.c` so "saving throws" and "saves" work, as its help said | guide1 G05 rerun queued 2026-12-01 | release1201 | Medium |
| First administrator after a wipe | Nightmare installer | `secure/std/login.cnf`, `secure/daemon/first_admin.c`; playerwipe-20261201 adds a one-time setup code | suite firstadmin queued 2026-12-01 | install with the wipe only | Medium |

## Target checklists (S2001, S2009)

Checked 2026-11-23 against code (C) and file presence only. "Implemented" means a code entry exists, not that it is playable or faithful.

### Races (S2001)

All 50 S2001 races are in `rifts_races_list` with a roll entry in `do_rifts_rolls()` (`daemon/rifts.c` lines 212 to 493). OCC eligibility (`occ_races_list`, mirrored in `occ.c`) matches every S2001 `*` marker: the 19 eligible races are the 18 starred S2001 races plus Kittani. Name mapping: Hawrke Duhk = `hawrk-duhk`, Pogtal Dragon Slayer = `pogtal`.

| Item | Source | State |
|---|---|---|
| 50 S2001 races | S2001 | C: all present, eligibility matches |
| `query_race_data` detail entries | local | C: 35 of 62 races have a detailed entry; the other 27 (including atlantean, dwarf, elf, ogre, orc, troll) use the generic fallback (`daemon/rifts.c` default branch: flag names as abilities, no penalties) |
| Brodkil, Dragon Hatchling, Kittani, Lyn-Srial, Simvan, Wolfen, six mutant animals | not in S2001 | C: in lib; source status open |

### OCCs (S2001 plus S2009 OCC help topics, aliases merged)

All 51 entries below have a `query_occ` entry in `daemon/occ.c` and a help file under their main name in `doc/help/user/`.

| Group | Entries |
|---|---|
| S2001 and S2009 | Atlantean Nomad, Body Fixer, Bounty Hunter, City Rat, CS Grunt, CS Ranger, CS Military Specialist, CS SAMAS RPA Pilot, CS Technical Officer, Cyber-Doc, Cyber-Knight, Forger, Freelance Spy, Glitter Boy Pilot, Gifted Gypsy, Headhunter, ISS Peacekeeper, ISS Specter, Juicer, Knight (Europe) (S2009 "knight"), Master Assassin, Ninja Juicer, NTSET Protector, Operator, Pirate (S.A.), Professional Thief, Rogue Scholar, Royal Knight, Sailor (S.A.), Smuggler, Special Forces (Merc), Vagabond, Wilderness Scout, Ley Line Walker (S2009 "line walker") |
| S2001 only | Atlantean Slave, Maxi-Man, Sunaj Assassin (S2001 marks Ley Line Walker, Maxi-Man and Sunaj Assassin as special limited) |
| S2009 only | Air Warlock, Crazy, Delphi Juicer, Hyperion Juicer, Kittani Field Mechanic, Kittani Warrior, Mystic, Nega-Psychic, NGR Mechanic, NGR Soldier, Palmer, Palmer2, Rogue Scientist, Tattooed Man |
| Lib only (no S2001 or S2009 entry) | borg, cs dead boy, coalition soldier, gunfighter, ley line rifter, merc soldier, mercenary, mind melter, necromancer, robot pilot, shaman, shifter, tattoo warrior, techno-wizard, tribal warrior |
| Ambiguous S2009 topics | mercs, nomad, slave (not counted as OCCs) |

### S2009 help topics

218 topics; 189 resolve through `daemon/help.c` (aliases, spaces and hyphens to underscores). Missing:

| Kind | Topics |
|---|---|
| OCC alias spellings | coalition grunt, cs samas pilot, cs samas rpa, cs specialist, cs tech-officer, cs tech officer, glitterboy pilot, line walker |
| Commands (no help file; the command may answer through its own help(), not checked) | exa, examine, help, i, insert, l, testcolor |
| Policy | alignment, rules.990925, rules.old, three strikes policy, wizardship.old |
| Other | assistance, bot, bots, email, icq, information, introduction, introduction2, nomad |

A help file's presence says nothing about its content fidelity.

## Owner decisions (decided 2026-11-23 unless marked open)

- Chargen exposure of brodkil, dragon hatchling, kittani, lyn-srial, simvan and wolfen: no chargen description, and not on S2001 or S2009. Decided: hidden from NEW character selection until sourced descriptions exist; existing characters unaffected; race definitions kept. Not implemented yet (change limited to the chargen room).
- The 15 OCCs not in S2001 or S2009 (two pairs share one data entry: mercenary = merc soldier, coalition soldier = cs dead boy): decided, kept for now.
- Help topic "nomad": decided, alias for atlantean nomad (staged in worktrees/fixes-20261123).
- Skill values for radio basic, pick locks and forgery: duplicates removed 2026-11-23 in `daemon/rifts_skills.c`; chosen values radio basic start 45 / +5 per level, pick locks start 30 / +5 ("pick lock" alias kept), forgery start 20 / +4. Takes effect after `update /daemon/rifts_skills.c`.
- Wild psi-stalker psionic access: access currently comes from the racial known-psionics grant at chargen; race data does not mark it psychic. Proposed `psi_sense` is_psychic fallback: deferred: no effect on normally created characters.
- Meditation for no-OCC psionic races: mind melter, burster, great horned dragon, wild psi-stalker and cs psi-stalker get racial psionics and ISP at chargen but `cmds/mortal/_meditate.c` (is_psionic_occ) checks only the OCC name and OCC flags, so they cannot restore ISP by meditating. Fix applied 2026-11-23 (racial grant check in is_psionic_occ); takes effect after `update /cmds/mortal/_meditate.c`.
