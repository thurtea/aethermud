# Finish list (2026-12-11)

Claude keeps this current in place. Sizes: S under an hour of Claude work, M a session, L several sessions.

## Done and live
playfix-20261209, studiobrowse-20261209, stoppath, grenades, ex5, netmove, chargenorder, nogm, magic1, stafftell,
occview, sunajhelp, skillview, sdcmdc. handbook-20261209 and wwwupdate-20261209 (installed 2026-12-10 13:10).
Tasks 1.4.1. Installed 2026-12-10 18:34 without a restart (background run 20261210-182254): helprp, workroomrp,
workroomcoding, workroomdomain, workroomadmin, apprenticeadmin, splynnquest, gardenbase, catacombs (files live; objects
already loaded keep the old code until the next restart). Installed 2026-12-10 19:52-19:54 (background run
20261210-193415, every job passed): gameunit, libcheck, combatfeel, guidespells1, hooks-20261209; godcast 21:44;
windall copied in 22:14. The game runs in aethermud.service and came back by itself after the 2026-12-10 23:31 reboot.

## Still yours
1. ./mud.sh restart (everyone logged out): loads 48 changed lib files (combat speed, criticals, two spells, compatibility).
2. Commit the 2026-12-11 doc updates (lib and website are already in 887864f).
3. Website to the VPS with the members login: docs/website-login.md (files, old files to remove, nginx or Apache, check).
4. Studio 2.0.1 on Windows and Mac: apps/studio/publish/README.md; send the transcripts.
5. Windows: Event Viewer, adapter power saving off, DHCP reservation; tell Claude when fixed.

## Queued items, in order
| # | Item | State | Size |
|---|---|---|---|
| 1 | Hand to hand extras: wider critical ranges by level, knockout, death blow, boxing/wrestling/gymnastics roll bonuses | Not built | M |
| 2 | Tester bundle rebuild after the restart (tools/make_bundle.sh) | Claude, next session | S |
| 3 | Mac build of the tester bundle | Not built; Linux and WSL2 only | M |
| 4 | Studio plan step 4: GMCP, triggers, client encryption, Mac signing | Not built; signing needs an Apple account | L |
| 5 | Downloads without the owner's username: bundle leaves the owner's wizard folder out and replaces the name in lib text; modern driver rebuilt with -ffile-prefix-map (its binary holds build paths); Studio built without local paths, SourceLink or a default SSH user | Not built: needs a driver and Studio rebuild and their checks (docs/website-login.md) | M |

Done 2026-12-11: website login (public coming-soon page, /members/ behind basic auth, staged nginx/Apache), modern driver (load test PASS), tester bundle, Studio 2.0.1, Tasks 2.0.0, website, cleanup, 1 s combat,
critical strikes and roll with punch, Fingers of the Wind, Swim as a Fish (Superior) (the guide had both after all).

## To verify against your memory (built as delegated defaults; nothing waits on these)
1. Garden: the necklace's real name and where it was found (default: a silver leaf necklace a magic bush may carry); what
   entering the fountain looked like; who built or holds the base below and what it holds (default: three rooms, one
   magic bush, empty cellar).
2. Catacombs: the church's real place in Splynn (default: west of the West Road); other trap kinds (default: one dart
   trap, 5 hit points); the secret base's rooms and who holds it (default: one hidden vault with the katana).
3. Splynn quest: the remembered black market route (south, all west, one north) differs from the live map (south,
   west, south); the hints follow the live map.
4. Apprentice admin: whether shadowing should end in anything beyond an admin's own setrole decision.
