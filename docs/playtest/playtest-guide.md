# Manual playtest from a clean slate (owner, 2026-12-01)

A checklist to follow by hand. Every line is marked:
- **[V]** verified by a suite (named);
- **[C]** read from code (file named), not run;
- **[U]** untested.

Commands are typed in the game unless a Studio or Tasks button is named. Do the steps in order.

## 0. Before the wipe

- [x] Tasks console, Installs, `release1201-20261201`: installed 2026-12-01 17:44 AST (56 files, boot check passed, backup backups/release1201-20261201-20261201-174434.tgz). [V] suites fixes1201 17/17, helpalias 9/9 and defaults1 11/11 passed before it; [V] guide1 12/12 (run suite-20261201-230251-23e14b, 2026-12-01) and verbs 11/11 (run suite-20261201-232104-4c7616, 2026-12-01) on the installed code; their unpatched modes now match the candidate because release1201 is live. The game has been down since the 17:56 machine crash; the wipe starts it again.
- [ ] Optional: `cleanup-20261201`, Check, then Install. It moves old build output and test fixtures to quarantine and does not touch the game. [V] offline test 10/10.
- [x] Suite firstadmin has passed 11/11. [V] run suite-20261202-000517-08ff8a (2026-12-01 20:05 AST).
- [ ] Tasks console, Installs, `playerwipe-20261201`: Check, then Install. Note the setup code it prints. [V] offline test 15/15 on a disposable copy; never run on the live game.

## 1. First administrator

- [ ] Follow docs/playtest/first-admin.md, steps 2 to 7. [V] suite firstadmin F01 to F08.
- [ ] `studio login`, then log in in the Staff tab (it reads Admin Wizard once an admin wizard is logged in); My commands lists your commands. [V] studiostaff S01; Studio 1.8.6 login card [U] until you use it.

## 2. Accounts and staff

Use separate characters for staff ranks and for race tests: `makewiz` rerolls a character as a Godling with 5000 M.D.C. (cmds/adm/_makewiz.c:49-62).

- [ ] Connect, type a new name, answer y to "Create a new account?", choose a password, then make a character from the account menu. [V] every suite's fixture characters (tools/playtest_create_chars.py).
- [ ] As the admin, with the new character online: `makewiz <name>` makes an apprentice with a kit. [V] firstadmin F10.
- [ ] `setrole <name> rp` (RP wizard: rp_wiz), `setrole <name> domain` (domain_wiz), `setrole <name> coding` (creator), `setrole <name> admin` (arch). The target must be online and already a wizard. [C] cmds/adm/_setrole.c:21-29.
- [ ] Log the promoted character out and in. Its staff tools arrive at login:
  - RP: RP Skill Tool, Tattoo Gun, skill slip;
  - Domain: Staff of Dominion;
  - Coding: Staff of Creation;
  - Admin: all five.

  [C] secure/daemon/wiztools.c; [V] carrylimit (head arch 5 tools), studiostaff (ranks).
- [ ] Studio requests from a staff login: an RP wizard assigns an O.C.C. through a Studio request, which waits for review. [V] studiostaff S05.

## 3. Test characters (several races and O.C.C.s)

- [ ] Creation, bare numbers only (chargenorder-20261207): every menu ends "Enter a number:".
  - `1`, `2` or `3` for the zone;
  - `1` to roll, then `1` to reroll or `2` to keep (5 rolls in all, the last kept);
  - `1` male or `2` female;
  - the race's number from the list (the race adjusts the kept roll once);
  - `1` through `7` for alignment.

  `choose`, `pick <race>`, `region`, `alignment <n>`, `gender` and `cancel` are not accepted in the creation
  room. `back` returns one step (zone, roll before the first roll, gender, race before it is taken).
  [U] Staged in chargenorder-20261207 (on nogm and chargencleanup); not installed or tested.
- [ ] Try a human, a great horned dragon (MDC body, spells and psionics), a mind melter (psionics), a dog boy (soldier role at creation), an atlantean (tattoos). [V] verify-v1a/v1b (63 races created), grants1 (8 spell and psionic races).
- [ ] O.C.C. by an RP wizard: RP Skill Tool (`tool`), option 1 to select the player, then option 8 "Assign an OCC". An admin can also use `setocc`. [C] rp_skill_tool.c:86-94; [V] grants1: 51 of 66 packages complete. 15 packages miss only the bonus skills (C5, not built).
- [ ] `skills` shows every category; `saving throws`, `saves` and `saving_throws` show the saving throws page. [V] fixes1201 X09; guide1 G05 (run suite-20261201-230251-23e14b).

## 4. The first hour of play

- [ ] Starting zones:
  - Chi-Town gate (humans; other races go to the Burbs);
  - New Camelot gate;
  - Splynn.

  Every room in these areas loads, and every exit leads somewhere. [V] worldwalk1.
- [ ] Look, exits and `help getting-started`. [V] helpall (203 of 218 topics, plus 5 aliases in release1201 and 10 placeholder pages).
- [ ] Combat on an S.D.C. being with an M.D. weapon: 1 M.D. becomes 100 S.D.C., S.D.C. goes first, then H.P. [V] mdweapons 19/19, mdcombined 44/44.
- [ ] Combat speed: rounds are 15 seconds, and each side's attacks come as one block. This is slower than you remember; it waits on Q2 and Q3 in docs/reference/guide-vs-game.md. [C] rifts_combat.c:8, :700-740.
- [ ] Death and lives: you fall, leave a corpse with your gear, lose one life, and go through the recovery scene. You wake where you fell with a new scar. At zero lives the same happens, but you also lose 10% of your XP and credits. [V] death 17/17 and lives 10/10 (postinstall run suite-20261126-173007-c66e7b); mdsdc E01.
- [ ] Shops and money: buying in the Splynn black market works. Buying and selling in ordinary shops and player stalls is [U] after a wipe (stall data is wiped; stalls are re-created with `dominate` option 11).
- [ ] Bank: `deposit`, `withdraw` and `balance` work only in the Praxis bank. [C] domains/Praxis/bank.c.
- [ ] Travel:
  - Moxim's `rift <place>` in Monument Square: 500 credits, Praxis 200. With release1201 the rift stays open 30 s for everyone nearby. [V] fixes1201 X03 to X05.
  - Hover cycle: `enter` or `board cycle`. [V] fixes1201 X07.
  - Walking from Chi-Town and New Camelot toward Praxis. [C] exits to /domains/Praxis.
- [ ] Spells: a ley line walker casts by name (`energybolt`). Costs follow the reference guide after release1201. [V] spellcheck 98/98 at data cost, guide1 G02.
- [ ] Psionics: a mind melter uses powers by name. [V] psicheck2 37/37.
- [ ] Mail and boards: the `mail` command; the post office and the boards are in Praxis. [U]
- [ ] Power armor: wearing a SAMAS shows a green [HUD] line, and `hud` repeats it (placeholder). [V] defaults1 D06, D07.

## 5. Staff features by rank

- [ ] Admin: `makewiz`, `setrole`, `setocc`, the Staff of Demotion, `eval`, `update`. [V] firstadmin F07 and F10; [C] the rest.
- [ ] Domain wizard:
  - `dominate` (Staff of Dominion) options 1 to 11; [C] staff_of_dominion.c;
  - vendor stall create, assign, list and remove; [V] worldwalk3 W3-05 to W3-08;
  - Studio Area Editor: copy an area, then Export to Fedora (review area only). [V] owner check 2026-11-26.
- [ ] Coding wizard: Staff of Creation and the QCS verbs (`create room`, `modify`, `add`, `delete`, `about`, `more`) in your realm. [C] cmds/qcs; [U] after a wipe.
- [ ] RP wizard:
  - RP Skill Tool options 1 to 8 (grant skills and languages, the request queue, assign an O.C.C.);
  - the Tattoo Gun;
  - the request mailbox in the workroom.

  [V] rpgrant 6/6; [C] the rest.
- [ ] Apprentice: `kit`, its tracks and its submissions. [C] daemon/apprentice_d.c; [U]

## 6. Missing pieces for a clean-slate playtest (2026-12-01 audit)

Severity: **high** blocks or badly confuses the playtest; **medium** confuses it; **low** is cosmetic.

| # | Item | Severity | Finding (file) | Needs a decision? |
|---|---|---|---|---|
| 1 | First administrator | high | Made through the setup screen, not the account menu; that character has no account and logs in by name (login.cnf, login.c:128-130). Documented in first-admin.md. Without the new setup code, the first person to connect becomes head arch; the code closes that window. | no (built: playerwipe-20261201, suite firstadmin) |
| 2 | Raceless admin goes through creation | medium | Staff must use `region`, because the staff `start` command hides the creation room's own `start` (cmds/hm/_start.c) | no (documented) |
| 3 | release1201 not installed | high | Without it: teleport errors, `skills` hides 7 categories, the Moxim rift closes on the second traveler, `saving throws` answers What?, 11 Praxis rooms have dead exits | no (install it first) |
| 4 | Staff news pages | low | Staff logins stop at "Arch news: Press <return>" pages (news/arch, news/immortal); expected, but they swallow a first command | no |
| 5 | makewiz turns the character into a Godling | medium | cmds/adm/_makewiz.c:49-62 (open since 2026-11-28) | yes, D-1 below |
| 6 | Bonus skills (hunting, running, boxing and so on) | medium | 15 O.C.C. packages miss them (grants1) | decided C5, not built |
| 7 | Combat feels slow | medium | 15-second blocks (rifts_combat.c:700-740) | yes, Q2 and Q3 in guide-vs-game.md |
| 8 | Common commands missing | low | No `map`, `sleep`, `time`, `consider`, `compare`, `recall`, `levels`, `train`, `report`. `attack` and `exits` are built in release1201 and not installed yet | decided, D-2 |
| 9 | Help pages about RiftsMUD | low | The named help pages and the sentinel internal note are rewritten in release1201, not installed yet. The topic name riftsmud is unchanged | decided, D-3 |
| 10 | Login screen wording | low | news/welcome in release1201 uses the neutral description. Not installed yet | decided, D-3 |
| 11 | Internal tooling shown to staff | low | news/arch and news/immortal mention installers and scripts/apply-*.sh (staff only); no player-facing text mentions Fedora or Claude | no (staff only) |
| 12 | Mail and boards | low | Only the Praxis post office and halls (domains/Praxis/post.c, boards); untested after a wipe | no (test by hand) |
| 13 | Stalls, lockers, bounties, guilds and faction standings | info | All wiped by design; stalls must be re-created by a domain wizard | no |
| 14 | One-way exits | info | No dead end on the new-player path after release1201 (W1, W2) | no |

Proposed batch for the items that need no decision: none beyond release1201 and the wipe. Item 6 (C5) is the next small
batch (daemon/rifts_skills.c and daemon/rifts_start_d.c, one restart) once you want it before the playtest.

### Decisions for the playtest

1. D-1 Decided: keep makewiz's Godling reroll, and use separate characters for ranks and races.
2. D-2 Decided, built and installed with release1201 (2026-12-01): `attack` is an alias of `kill`, and `exits` prints the exit line. No other new verbs.
3. D-3 Decided and built, not installed: the sentinel internal note, the help pages that described the game as another MUD, and the login line now use "a post-apocalyptic science-fantasy MUD" where a description is needed. Names of places, races and occupations are unchanged.
