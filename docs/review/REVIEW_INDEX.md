# AetherMUD review index

Canonical status of the phased project review (owner authorization 2026-11-21). One row per
subsystem. Statuses: Not inspected, Inspected, Tested, Blocked, Defect confirmed, Fixed in
candidate, Applied, Owner-verified. "Tested" means an isolated fixture run, never production.
Runs live under the named worktree's run/ folder; the runner is tools/testsuite/run_suite.py.

## Phase A: map and execution boundaries

| Subsystem | Paths | Status | Evidence / notes | Next |
|---|---|---|---|---|
| Layout map | docs/PROJECT_MAP.md | Inspected | Current to 2026-11-19; omits the webclient and the release candidates below. | Update after Phase A |
| Driver + lib runtime | nightmare3_fluffos_v2/bin, lib/, mud.sh | Inspected | Live: telnet 1122, addr_server 1199, restart loop. | Backup/restore drill (Phase B) |
| Test runner | tools/testsuite/run_suite.py | Inspected | Each run: rsync of live lib without saves, `unshare -rn` private network (isolated() refuses if 1122 is reachable or any non-lo interface exists), driver on a private port, mudos.cfg asserted free of live paths. | Rename misleading mode "live" (see below) |
| Website | www/ (static), releases/www-20261120 | Inspected | Static pages; not deployed by any running service found. | Phase F |
| Webclient + bridge | worktrees/web-layout-20261117/webclient/index.html | Blocked | Bridge NOT LOCATED: no project service, nothing on 1129 (mud.sh only allows it), httpd installed but inactive with no AetherMUD/WebSocket config, no user systemd units. FluffOS 2.9 has no native WebSocket. Missing: bridge program, its listen port, its target (127.0.0.1:1122), the host that serves the page, TLS. | Owner: where did the webclient previously connect? |
| Studio | AetherMUDStudio/ | Tested (Fedora, virtual display) | 0.3.0 (AetherMUDStudio/release/AetherMUDStudio-0.3.0-win-x64.zip, sha256 2c97dc85...): dark by default, version in title. Offline `--selftest-theme` under Xvfb: clean profile and an existing 0.2.0 profile (loaded, file unchanged), both tabs, validation and connection-failed states, room card states, editing, normal close. NOT run on Windows; connected paths (suite run, staging) not exercised on this build (no local SSH key login). 0.2.0 preserved. | Owner: Windows look |
| Studio Tests tab usability | AetherMUDStudio/src/AetherMUDStudio.Desktop/MainWindow.cs | Defect confirmed (low) | Owner 2026-11-21: the suite list exposes internal candidates, obsolete baselines and diagnostic suites with too little explanation for an owner. Not redesigned now. | Later Phase E |

## Phase B: persistence, security, core runtime

| Subsystem | Paths | Status | Evidence / notes | Next |
|---|---|---|---|---|
| Accounts, menu, linking, staff gate | secure/std/login.c, secure/daemon/account_d.c | Applied (owner 2026-11-21) | accounts 32/32, chargen 22/22 (worktrees/accounts-20261121) | Owner verification |
| Inventory restore over capacity | std/user/autosave.c rifts_unpack_items | Fixed in candidate (HIGH) | Reproduced on current code: suite-20261121-212002-18c8dc and -215434-99b5f6 (unpatched 1/5): items that no longer fit at login are put on the arrival room floor and lost. Candidate (release-20261121): kept as saved records (__HeldItems, damage/state/contents preserved), returned by 'collect'. Latest run suite-20261121-225523-0db3e9: unpatched 3/8, release 19/20; I01-I04 and S00-S11 all PASS in release (state kept, exactly once, reconnects, 3 relogs, driver restart, too little capacity, partial and repeated collect). The one release failure is D03 (next row). | Release decision |
| Logout duplication of container contents | std/user/autosave.c remove(), std/clean_up.c remove() | Fixed in candidate (HIGH) | Found by S03 (suite-20261121-214058-230ef1). Reproduced on current code: D01 unpatched (suite-20261121-215434-99b5f6): a talisman inside a carried backpack is saved in the pack AND dropped on the room floor at every logout. Candidate destroys exactly the saved nested items first: D01 release PASS (suite-20261121-225523-0db3e9). Wider checks, same run: D02 (talisman in a pack in a pack, 3 logout cycles) PASS both modes; D04 (unsaved no_keep item inside a saved pack) PASS both modes, but the unsaved item is left on the room floor at logout (old behavior, one copy, not duplicated). | Release decision |
| Item nesting beyond the save format | std/user/autosave.c rifts_pack_items (depth < 2) | Fixed in candidate (nesting-20261122, folded into release-20261121 2026-11-22) | The format saves carried items, their contents and one more level (3 object levels: pack > pouch > item). Anything deeper is not saved. D03 (suite-20261121-225523-0db3e9): talisman inside pack > pack > pack is destroyed at logout, carried 0 + floor 0, in BOTH unpatched and release. Fix: 6 levels saved in place (supported limit, not unlimited); deeper objects saved as full records and held for 'collect' with their contents and state; 500-object bound with warning and log; bounded, defensive restore. Suite `nesting` suite-20261122-002312-f3eee6: release 1/12 (reproduction), candidate 12/12. Integrated on the folded release: suite-20261122-005918-c355c5 release occ 39/39, racefirst 34/34, h2h 13/13; invrestore suite-20261122-013501-81e846 release 20/20 (D03 now carried 1, floor 0), unpatched 3/8. | Release decision |
| Item state serialization | std/user/autosave.c rifts_pack_items | Inspected (limitation) | Saved per item: file, worn, wielded, armor MDC/SDC/broken, contents (see nesting row), query_save_state(). Only domains/Praxis/equipment/armor_talisman.c defines query_save_state, so other stateful items (e-clip charge, weapon loaded shots) restore as defaults. | E-clip batch |
| Creation kit over capacity | daemon/rifts_start_d.c | Fixed in candidate | release-20261121 (held list + collect). Seen working in suite-20261121-222312-a82042: ocpost rolled PS 4, the jacket was held in kit_pending (save inspected), knife and ID card carried. | Release decision |
| H2H bonus persistence | std/living/skills.c, std/user.c | Fixed in candidate | release h2h 13/13 (H00 reproduces the defect on the installed lib) | Release decision |

## Phase C: gameplay (selected)

| Subsystem | Status | Evidence | Next |
|---|---|---|---|
| RP-Wizard/admin OCC assignment | Fixed in candidate | Full release run on the current candidate (with autosave.c), suite-20261121-222312-a82042: occ 33/34. O30 FAIL was a harness fault (random PS 4: jacket correctly held). Harness v3 counted carried + held: suite-20261121-233126-07320e occ 34/34, but that roll held nothing, so the held branch was not exercised. Harness v4 (owner 2026-11-22) pins strength before the kit is granted and tests both branches: O30 (PS 20, all carried), O37-O41 (PS 3: jacket held, collect while weak keeps it, driver restart, collect after strength gain exactly once, second collect + relog). suite-20261122-000819-d0b56b: occ 39/39 (the new checks were labeled O32-O36 in that run, duplicating two existing labels; renumbered O37-O41 afterwards, logic unchanged). Earlier occ 34/34 (suite-20261121-202627-1e1b73) was on the pre-autosave candidate. | Release decision |
| Race-first creation, regions | Fixed in candidate | racefirst 34/34 on the current candidate (suite-20261121-222312-a82042); also 34/34 in suite-20261121-205902-5b7e13 (earlier 33/34 was a harness fault, see worktrees/release-20261121/docs/README.md) | Release decision |
| H2H persistence (release modes) | Fixed in candidate | h2h 13/13 on the current candidate (suite-20261121-222312-a82042) | Release decision |
| Blood pools | Fixed in candidate for the tested pool mechanics (blood 20/20); blood-dependent survival NOT implemented (rules undecided) | Existing: RIFTS_D->drop_death_blood from std/monster.c die() and std/user.c Rifts death; /std/obj/fresh_blood (single drink, then destroyed; could be picked up; short "a pool of fresh blood"); bled from elementals, robots/drones on human bodies. Candidate worktrees/blood-20261121: "a pool of blood", 3 shared drinks (new value), full-strength drink not wasted, cannot be picked up, one pool per NPC death, shared bloodless race rule + no_blood overrides on the MDC training robot and the sparring drone (the drone yields from its heartbeat but has no die() guard). Suite `blood`, latest suite-20261121-231550-412527: unpatched 11/20, candidate 19/20. Candidate B20 FAIL is a harness fault: the room shows "A pool of blood." (owner wording, with the period) and the check expected no period; corrected (v2 kept); re-run suite-20261121-234256-07e8ba: unpatched 11/20, candidate 20/20. Unpatched failures: B01 name, B02 several pools, B03 robot bleeds, B05 elemental bleeds, B11 single drink, B16 can be picked up (6 defects); B12, B13 fail only because the single-drink pool is already gone; B20 because the human had picked the pool up (B16). All are assertion failures; no errors, tracebacks or skipped checks. | Survival rules (owner) |
| Hunger, thirst, blood need | Not implemented (missing system); proposal in docs/review/survival-proposal.md | std/living.c stuffed/quenched only speed healing (std/food.c, std/drink.c; 1 domain item). No race flag marks needs food / needs no food / blood-dependent. Owner statement 2026-11-21 (in-session): Great Horned Dragon needs no food or drink, humans do; healing varies (dragon auto-heal exists: std/user.c rifts_hp_regen_tick; "regeneration" flag; rest via cmds/mortal/_rest.c). | Owner: confirm proposal |
| E-clip loop | In development (worktrees/eclip-20261121, unapplied) | Inspected: cmds/mortal/_reload.c overwrites loaded shots (charge lost), destroys the clip, truncates to capacity, no compatibility check; _unload.c always makes a standard clip; the exotic clip sold northeast of Moxim (Kittani merchant, splynn_east_bazaar) stores clip_charges, which reload never reads ("is empty"); clip charge and loaded shots are not saved (partial clip refills to 30 on relog). Recharge only in the staff lounge (lounge_eclip_vendor; its price is not to be copied). NGR dealer sells /domains/Praxis/equipment/e_clip_long.c, a path that does not exist (the clip is at equipment/ammo/e_clip_long.c; path fix in the e-clip candidate). Model: weapons are charge reservoirs (current_ammo), not inserted clips; owner decision (b) 2026-11-22. Suite `eclip` suite-20261122-004312-cc4f51: unpatched 2/16, candidate 15/16; E10 failed because its fixture setup did not create two of five items (cause suspected, not demonstrated: one 1,055-character eval line). Harness v3 creates items one per eval and asserts each setup. Re-run: NOT STARTED. Recollection "shop northeast of Moxim" matches splynn_market -> northeast -> splynn_east_bazaar (sells exotic clips only, no rifles, no recharge). | Next batch (worktrees/eclip-20261121) |
| Splynn exits | Defect confirmed (minor) | splynn_market northeast -> splynn_east_bazaar, but the bazaar's return exit is "west", not "southwest". Its own description says "The Dimensional Market lies west"; no reference note or history explains it, so intent is NOT established. Not changed. | Owner: intentional? |

## Release candidate status (2026-11-22)
worktrees/release-20261121, 11 files, NOT applied, production untouched. Includes the nesting fix.
All required runs passed on this exact file set (installer --check: tested hashes match):
release suite-20261122-005918-c355c5 (occ 39/39, racefirst 34/34, h2h 13/13), invrestore
suite-20261122-013501-81e846 (release 20/20), nesting suite-20261122-002312-f3eee6 (candidate 12/12).
Ready for the owner to apply. Known limits: 6 nesting levels in place (deeper held, not lost); 500
objects per character (warned, logged); unsaved (no_keep) items inside a saved container are left
on the floor at logout (old behavior, one copy); stateful items without query_save_state restore
with default state (e-clips: separate candidate). Not a whole-project verification.

## Owner requirements and statements (2026-11-21)
- Requirement: blood-dependent races must obtain and consume blood to satisfy a survival need. The
  pool must read exactly "A pool of blood".
- Statement typed by the owner in this session (quoted verbatim in docs/review/survival-proposal.md):
  Great Horned Dragons do not need to eat or drink, humans do; some races auto-heal (Great Horned
  Dragon), others rest or use an item. Not in the RiftsMUD reference notes. Food exemption, blood
  dependence and healing are separate properties; none is inferred from MDC bodies, regeneration
  or race names.
- The archived reference text the owner mentioned has NOT reached this session; nothing saved.

## Continuation note (2026-11-22)
No runs active or queued. Next: one e-clip suite run (harness v3), after owner checkpoint.

## Session 2026-11-22 (afternoon)
- E-clip suite rerun suite-20261122-133902-4fd6b2 (harness v3): unpatched 2/16, candidate 15/16 again;
  only E10 failed, classified SETUP FAILURE (move result 1 for the long clip, backpack and packed clip).
  Cause found in code: the harness cleared items with a bare destruct(); std/Object.c releases an item's
  mass only in remove(), so 7 setups of phantom mass used up the 8000 capacity by E10. Fixture defect,
  not gameplay. Harness v4 clears with remove() and prints remaining encumbrance (v3 kept). E11-E14
  persistence conclusions still need the v4 run. Separately: live cmds/mortal/_reload.c:84 calls
  clip->destruct() (removed by the candidate, which never destroys clips).
- eclipshop-20261122 (unapplied, NOT yet run): Griz `recharge <clip>|all`, per shot restored, PROPOSED
  2 credits/shot (owner decision); std/rifts_vendor.c key lookup prefers exact/longest key (suspected
  'buy long clip' -> standard clip, S03 to confirm); Kittani merchant refunds when the item cannot be
  carried (it kept the 800 credits and dropped the clip). Suite `eclipshop`, 19 per mode.
- acctmenu-20261122 (unapplied, separate patch, secure/std/login.c): numbered account menu only, one
  action list for render and dispatch. Suite `acctmenu` suite-20261122-143535-47fd38: 28/28. Fixture
  login helpers accept both menus. Installer ./scripts/apply-acctmenu-fix.sh (--check OK; full restart).
- Languages (finding, nothing changed): race languages come from /daemon/language_d.c
  race_native_languages(). daemon/cfg/languages.cfg and races.cfg are stock NM3 data read only by the
  legacy /daemon/languages.c (Praxis sage_room) and /daemon/race.c. 18 of 62 races fall to the default
  (American 98), the first active language is taken from unordered mapping keys, Elvish/Elven/Dragonese
  are separate entries, OCCs grant no languages. Owner decision pending: the source of per-race values.
- Recharge price and language source: undecided.
- Owner decisions 2026-11-22: (1) e-clip recharge price 2 credits per shot restored, APPROVED.
  (2) Race languages: use the Palladium Rifts books as the source.
- E-clip suite suite-20261122-144338-9d6015 (harness v4, clear via remove()): unpatched 2/16 (defects
  reproduced, no setup failures), candidate 16/16, every setup verified (encumbrance after each clear
  steady at 1010). E10-E14 persistence (relog, two relogs, driver restart, held-for-collect, second
  collect) now established on a complete setup. Game code unchanged since the 15/16 runs.
- Languages: Palladium draft in docs/review/languages-palladium-draft.md. Sources: search summaries only
  (two reference pages refused automated reading; scanned rulebook copies not used). Most race rows
  have no verified page.
- eclipshop suite-20261122-150224-117d65: candidate 17/19, both failures one harness step ('put
  standard in pack': "standard" is not an id of e_clip.c, clip stayed loose; recharge behaved
  correctly). Unpatched 7/19 confirmed: 'buy long clip' sold a standard clip for 300; Kittani kept 800
  credits and dropped the clip. Harness v2 rerun suite-20261122-151852-0c1be1: candidate 19/19.
- E-clip batch ready: worktrees/eclip-batch-20261122 (20 files), ./scripts/apply-eclip-20261122.sh,
  apply AFTER the release (--check refuses until then, verified).

## Owner-observed in Mudlet (2026-11-22), within the demonstrated scope only
- score displays the Secondary Vampire's health as MDC. (Numerical bonuses and race rules shown by
  score are NOT thereby verified.)
- brief and verbose switch room-description verbosity.
- Mara followed between the preparation and combat rooms.
- Old stock prompt help ($H/$h HP, $G/$g MP, $I/$i SP) shown; request: a Rifts-aware prompt.
- Examining Mara shows "a vibro-knife (wielded in right hand)": the carrycap fix is unapplied (live
  std/living.c is the original; read-only check 2026-11-22). The fix covers this renderer
  (std/living.c:434, Mara inherits /std/companion -> MONSTER, no override).
- An unidentified "What?" appeared; the input was not captured. Not attributed to any command.

## Install status, read-only check 2026-11-22 (live file vs batch lib/baseline)
release-20261121 11/11 original; acctmenu-20261122 1/1 original; eclip-batch-20261122 20/20 original;
carrycap-20261121 1/1 original. No partial or diverged files. All staged copies match tested hashes.

## eclip-batch-20261122 revised to v2 (2026-11-22)
e_clip.c gains ids "standard", "standard e-clip", "standard clip" (owner request). v1 manifest kept as
docs/tested.v1-20261122.sha256; v1 e_clip.c kept in eclip-20261121/docs/e_clip.v1-20261122-1600.c.
./scripts/apply-eclip-20261122.sh now installs v2 (only e_clip.c differs). Focused check in suite
`coordinated`; the persistence suites are not rerun (ids only, no charge code changed).
- Found: live std/user/nmsh.c write_prompt() loops on a mortal's $D (break without replacing); the driver
  then drops write_prompt for the session. Fixed in prompt-20261122.

## Coordinated set and prompt (2026-11-22)
- Suite `coordinated` (release + acctmenu + carrycap + eclip-batch v2 + prompt, focused checks):
  suite-20261122-154521-33de3e setup_failure (harness: staff session stuck at the staff password gate,
  evals empty); suite-20261122-154819-e0b00b 21/24 (P02 raw client never negotiated telnet so the
  driver sent no GA; P12 real defect: $D with unset staff cwd raised sscanf errors in log/runtime, not
  caught by P24 then; P21 unowned Mara withdrew); neither owner-flagged harness issue affected it (no
  malformed stats, no race fallback used); suite-20261122-155605-405e14 23/24 (P12: new staff char has
  no cwd); suite-20261122-160241-f263d4 24/24. Harness v4: stats fail closed, staff session and each
  character's identity and race confirmed by structured eval, no race substitution, runtime-log check.
  Races tested: secondary vampire (MDC), human (HP/SDC), mind melter (HP/SDC + ISP); PPE via fixture.
  All 36 files of the five batches match the copies loaded in that run.
- Installer ./scripts/apply-coordinated-20261122.sh --check OK (30 changed, 6 new; 0 connections).
- Correction: applied separately, the release must precede acctmenu (the release installer requires
  the accounts-batch login.c). The coordinated installer accepts either.
- Identity / RP (owner request 2026-11-22): masking exists (std/user.c rifts_mask_names,
  query_display_name; secondary vampire shown as human). No dark cloak, no sunlight effect (flag
  only), no weather/rain system; day/night exists (daemon/astronomy.c). Reveal of a vampire by
  spell/psionic not implemented. Pending owner decisions.

## Applied (owner) 2026-11-22 12:22 local
./scripts/apply-coordinated-20261122.sh applied all five batches (release-20261121, acctmenu-20261122,
carrycap-20261121, eclip-batch-20261122 v2, prompt-20261122). Evidence: backups/coordinated-20261122-
20261122-122251.tgz; --check now reports every batch "already applied"; new driver process listening; no
new files under log/errors since. Owner-verified in Mudlet (2026-11-22, only these three): `prompt rifts`
enables the resource-aware prompt; the owner's Secondary Vampire shows `[MDC 120/120] >`; examining Mara
shows "A vibro-knife (wielded in right hand)". Other resource combinations and systems: not owner-verified.
If installed separately in
future, the release must precede the account-menu fix; prefer the coordinated installer.

## Owner decisions 2026-11-22 (afternoon)
- Communication: no ordinary player-to-player tell/reply. Tells/replies are wizard-to-player (staff
  communication, with a usable reply within a staff conversation). Player-to-player private speech:
  psionic telepathy, sender must have it, obey its ISP cost and restrictions, AND sender and target must
  know each other through the identity system (a typed login name is not knowing).
- Identity per viewer everywhere player-facing (targeting errors, combat, social, equipment, abilities).
  Secondary vampires appear human. Own score may show the true race. who and OOC channels: NOT approved
  as exceptions; current behavior kept until decided.
- Dark cloak ("A dark cloak", hood up/down) protects a vampire from sunlight and rain when worn with the
  hood raised. "Vampires die fairly quickly": severity only; damage cadence to be proposed. Sheltered rooms
  explicit. No reveal by See Aura/Sense Evil without a separate decision.
- Death: recovery scene (two people find and patch the character), return to the death room, corpse
  lootable meanwhile, persistent scar, one life deducted exactly once. Lives: start 5, +1 per level to 5,
  then 8, 11, 14, 17, 20 and every three levels after (CONFIRMED 2026-11-22); no repeat award after losing
  and regaining a level; existing counts kept, no retroactive grant or migration. Candidate:
  worktrees/lives-20261122 (cmds/mortal/_advance.c + help advance/combat), suite `lives`. Level-15
  repeatable life quest still planned, not implemented. Zero-lives behavior undecided.
- Studio: Releases/Updates screen driving the existing installers (missing capability), separate delivery.
- comms-20261122 (unapplied): suite `comms` runs 162641 (unpatched 7/17, candidate 11/17: harness read
  buffers without draining; real look leak found), 163824 (candidate 15/17: two harness faults), final
  suite-20261122-165123-45cae9: unpatched 10/19 (leaks reproduced: reply after telepathy sent a tell and
  showed the real name; one-sided telepathy accepted; existence oracle; look showed "secondary vampire";
  old quit text), candidate 19/19. Installer ./scripts/apply-comms-20261122.sh (full restart). After it,
  the coordinated installer reports release/carrycap as diverged (std/user.c, std/living.c) and refuses;
  expected.
- Logout text (owner 2026-11-22): "You go to sleep." / "<known name or race> goes to sleep."
- LIVE BEHAVIOR, UNRESOLVED: a Rifts character at level 4 or higher who dies with 0 lives is marked
  permanently_dead (std/user.c die()). This is current production behavior, not an approved design.
  Owner decided 2026-11-22 to disable it (B); the replacement is staged, NOT installed: worktrees/
  death-20261122 (suite `death`), install order comms, lives, death. Until that is installed and
  tested, the live permanent death stays in effect.
- Death/cloak decisions 2026-11-22: A corpse holds everything carried and worn; B no automatic
  permanent death; C sunlit return goes to the nearest sheltered room, player told; D vampire torpor
  scene, same mechanics; E unmarked rooms are sheltered; F rain postponed. Sunlight: one warning,
  then 10% of max MDC every 6 s (starting configurable values, not historical). Slice 1 (A, B, D)
  staged; slice 2 (cloak, sunlight, C, E) not started.

## Test results 2026-11-22 (evening)
- lives run suite-20261122-184436-f4d7f8: candidate 9/10, L09 FAIL (8, 0, 0, 0): after quit and login the
  character is level 8 with rifts_lives, rifts_lives_initted and rifts_lives_paid_level all 0. Cause (product,
  pre-existing in live): std/Object.c `static private mapping __Properties`; save files hold no properties
  (checked lvb.o of that run). Live effect: the life count never survives logout; each login re-initializes
  it from the level. Fix staged: lives-20261122 std/user/autosave.c saves/restores those three properties
  only. Not installed; needs a full restart. Other player state kept in properties is also lost at logout
  (found, NOT fixed): rifts_apm_bonus, pending_skill_slots, respawn_room, permanently_dead.
- Zero-life permanent death (still live): permanently_dead is a property too, so by code reading the
  gravestone lockout in secure/std/login.c works only while the character object is still in memory; after
  a fresh load the property is gone. Not tested. Death is still treated as live permanent-death behavior.
- death run suite-20261122-185851-516a9d: candidate SETUP FAILURE before any assertion (fixture: dha wore
  the jacket but the vibro-knife was not wielded, '10'; the harness did not keep the wield answer).
  Unpatched 2/17 vs expected 3/17: D01 (4, None) fails on live because the save never holds the life count;
  expectation changed to 2 with that reason. Harness v2 and the recovery-state persistence are staged.
- Studio, next actual release (not built): baseline assertion failures in their own labeled section;
  candidate results kept distinct; while running say "In progress; no final verdict"; no "DIFFERS" when a
  baseline mode is incomplete; completed queue results kept in the combined report.
- lives TESTED 10/10: run suite-20261122-192401-0fb6b2; files and hashes in worktrees/lives-20261122/docs/
  tested.sha256 (4 files, install together, full restart). Not authorized for installation.
- death run suite-20261122-193818-993287: 11/17. Product defect: death_d stale "step queued" mark after quit
  (D10, D11 inherited it); fixed. Harness defects: wrapped eval output read as one line (D02, D07, scar text
  in D08), HP read after a regeneration tick (D05), observer not in the room (D06), old quit text (broken
  pipes, harmless: all five quits are in log/enter). Harness v3 staged. Next: death suite only.
