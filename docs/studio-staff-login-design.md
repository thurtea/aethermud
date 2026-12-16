# Studio staff login: design

Owner amendment 2026-11-26 (CLAUDE.md section 3). Candidate `worktrees/studiostaff-20261126`, Studio 1.6.0.
Design details marked in docs/owner-decisions.md are delegated defaults; the owner may override them.

## 1. Real rank mapping (read from the lib, not assumed)

Rank is the character's `position` (std/user.c set_position, saved in the player file). The wiz_role tag and
predicates come from secure/SimulEfun/wiz_role.c; commands from std/living.c init_path(); tools from
secure/daemon/wiztools.c tools_for_position(), and every tool re-checks the holder's current rank.

| Owner's name | Lib position | wiz_role | Predicate | Command directories (std/living.c:97-122) | Tools given (wiztools.c) |
|---|---|---|---|---|---|
| Admin wizard | arch, head arch | admin | admin_wizp() | mortal, qcs, ambassador, hm, cmds/adm, secure/cmds/adm, cmds/creator, secure/cmds/creator | staff_of_demotion, staff_of_dominion, staff_of_creation, rp_skill_tool, tattoo_gun |
| Domain wizard | domain_wiz | domain | domain_wizp() | mortal, ambassador, hm | staff_of_dominion |
| Coding wizard | creator, immortal | coding | coding_wizp() | mortal, qcs, ambassador, hm | staff_of_creation |
| Roleplay wizard | rp_wiz | rp | rp_wizp() | mortal, ambassador, hm | rp_skill_tool, tattoo_gun, skill_slip |
| (not requested) | apprentice | apprentice | apprentice_wizp() | mortal, ambassador, hm | apprentice_kit |

Not ranks: player, high mortal and ambassador are MORTAL_POSITIONS (secure/include/config.h:28). The
groups SECURE, ASSIST and AMBASSADOR in secure/cfg/groups.cfg are file privileges, separate from position.
All four requested ranks exist. Apprentice gets the login and rank display but no request tools.

Domain ownership: the lib stores no owner per domain. staff_of_dominion "Assign domain" and "Grant building
access" only write a log line ("update master.c manually"). The real record is the domain's access list,
`/domains/<D>/adm/access.c` (std/access.c, saved as access.o), written by the admin command
`grant write to <name> on /domains/<D>/`. Master check_domain() uses it for write access. Studio treats a
domain wizard as owning domain D exactly when that list gives them write access to `/domains/D/`. The
in-game reset (staff_of_dominion option 9) does not consult that list. Studio refuses the domain anyway.
Checked 2026-11-26: the only access file is domains/Praxis/adm/access.c, which only inherits ACCESS, and
no access.o exists, so no character has a domain yet (Needs owner).

## 2. Login flow

1. In game, a staff character types `studio login`. `/cmds/mortal/_studio.c` refuses anyone who is not
   creatorp(). `/daemon/studio_d.c` makes a 10-character code (alphabet without 0, O, 1, I, L; shown as
   XXXXX-XXXXX), valid 300 seconds, and writes one line per character to `/daemon/save/studio/codes`:
   `sha256(code) name position role expires domains`. Position is stored with underscores
   (`head_arch`) so the line stays one word per field, and domains are comma-separated exact directory
   names, or `-` when the character has none. A new code replaces the character's older one. The
   plain code is shown once, only to that character, and never stored.
2. In Studio, the user enters the character name and the code. Studio sends `{character, code}` on stdin to
   `tools/studio/staff.sh redeem` over the existing SSH channel. Nothing goes on the command line.
3. The endpoint (`tools/studio/staff_endpoint.py`) hashes the code, finds the line for that character, checks
   expiry and its own used-code ledger (`AetherMUDStudio/staging/staff/used_codes`), records the hash as used,
   and opens a session. The session token (32 random bytes) is returned once; only its sha256 is stored, with
   character, role, position, domains and expiry (2 hours). Five failed attempts for one character within 10
   minutes lock redeem for that character for 10 minutes.
4. The reply carries only what the game wrote: character, position, role, domains and the operations that role
   may request. Studio shows the rank and unlocks only those tools. `staff.sh rank` re-reads the session.

## 3. Request package format

Studio sends `{token, op, args}` to `staff.sh submit`. The endpoint validates it and writes a plain-text
package, one `key value` per line (FluffOS 2.9 has no JSON parser), to `/daemon/save/studio/pending/<id>`:

```
studio-request 1
id 3f9c0a6d1b2e4f70
requester vqrp
rank rp
op skill.grant
arg target vqmort
arg skill swimming
arg pct 40
submitted 1795728000
```

Review (`staff.sh review`, admin session) lists pending packages with requester, rank, operation and
arguments. `staff.sh approve <id>` / `reject <id>` (admin session) moves the package to `approved/<id>` with
`approved_by`, `approved_at` and `sha256 <hash of the lines above>` appended, or to `done/<id>` with the
outcome. Per-rank auto-apply exists in `AetherMUDStudio/staging/staff/auto_apply.json`, every rank false;
when true, submit writes straight to `approved/` with `approved_by auto`. It ships OFF (Needs owner).

The requester applies an approved package in game: `studio requests` lists theirs and `studio apply <id>`
runs it. studio_d checks the sha256, then re-validates everything against live game state and performs
exactly the calls of the game's own tool, then writes `done/<id>` and a log line.

## 4. Operation allowlist (first batch)

| Operation | Ranks | Same calls as | Arguments | Extra in-game checks |
|---|---|---|---|---|
| skill.grant | rp, admin | rp_skill_tool options 1, 3 | target, skill, pct 1-98 | target online; skill known to rifts_skills |
| language.grant | rp, admin | rp_skill_tool options 1, 5 | target, language, pct 1-98 | target online; language known to language_d; never lowers |
| occ.assign | rp, admin | rp_skill_tool options 1, 8 | target, occ | OCC_D->query_assign_refusal() |
| domain.reset | domain (own domains only), admin | staff_of_dominion option 9 | domain | domain directory exists under its real name (not lowercased: the menu lowercases and misses Praxis, LoneStar and the other mixed-case directories); scope from the access list |

Every operation also requires, at apply time: the requester is the applying character, their current role
still allows the operation, they hold the tool (has_wiz_tool) and the tool's own predicate passes. The
predicate is not the allowlist. rp_skill_tool's predicate also returns true for a domain wizard
(tool_auth_ok), but domain wizards are not given that tool and are not on the skill, language or OCC
allowlist, so those operations are refused even if the object is in their inventory. Admin and coding
wizards keep the existing area copy and review export, unchanged, because both hold staff_of_creation.
Domain wizards, roleplay wizards and apprentices do not get those operations: they write under
/domains/review, outside a domain wizard's own domain. Coding wizards have no request operations in this
batch. Apprentices have none. Anything else, any unknown argument or any malformed value is rejected and logged.

Logs: endpoint `AetherMUDStudio/staging/staff/requests.log` (every redeem, submit, review, approve, reject);
game `/log/studio_requests` (every code issue, apply and refusal): time, character, rank, operation, outcome.

## 5. Threat model

| Threat | Defense |
|---|---|
| Stolen code | Bound to one character, valid 5 minutes, single use, redeemable only through the SSH channel; the session carries only that character's rank. random() is not cryptographic, so the defense is the short life, single use, binding and the attempt lock, not secrecy alone. |
| Replayed code | The endpoint records the code hash as used before it opens the session; a second redeem is refused and logged. A newer code replaces the older line in the game. |
| Rank changed after login | The session rank is only a display and a first filter. At apply the game reads the live position, tool and predicate; a demoted or changed character is refused and logged. |
| Tampered package | The approval adds a sha256 over the package lines; studio_d refuses a mismatch. Because the game re-validates every field and runs it as the requester, a package can never do more than the requester may already do in game. Anyone able to write the package directory already has owner-level shell access on Fedora. |
| Package for another domain | The endpoint refuses a domain outside the session's domains; studio_d re-checks the access list at apply. |
| Wrong character | redeem refuses a code that does not match the line for the named character. `studio apply` refuses a package whose requester is not the applying character. |
| Studio deciding rank | Studio never computes rank; it renders the endpoint's reply. |
| Remote execution | No eval, no command execution on the server. The endpoint only writes package files; the game acts only when a staff member types `studio apply`. |
| Shared SSH account | Studio uses the owner's SSH login today. Giving Studio to other staff needs one SSH account per person, limited to the fixed scripts (provisioning: owner only). |
| Domain wizard using the RP tool predicate | The allowlist excludes them. The tool predicate alone never grants an operation. |
| Domain wizard exporting an area | Area copy and review export are admin and coding only. |

## 6. The six conditions

1. No remote eval. A package carries an operation name and arguments. studio_d maps that name onto the same functions the in-game tool calls. It never evaluates text from the package and never runs a command string.
2. No wizard password. The only secret is the one-time code. Studio sends the character name and the code on stdin. Neither side stores the code or a password.
3. The code is single use and short lived, as in section 2. The server stores sha256 of the code and, after redeem, sha256 of the session token.
4. Rank is the character's position and position_to_wiz_role, written by the game at `studio login` and read again from the live character at apply. Studio displays the endpoint's reply and does not decide rank.
5. Every submit passes the validator before any package file is written. Approve, reject and auto-apply do not create a package the validator has not accepted. Auto-apply ships off. staff.sh is a fixed script on the same SSH channel as review.sh. The review list extends that channel and shows requester and rank. There is no second write path.
6. The allowlist is the rank's in-game tools. A domain wizard's domain.reset is refused unless the access list grants that character write on `/domains/<D>/`, checked again at apply. Area copy and review export stay with admin and coding only.

## 7. Rank tabs (owner request 2026-11-29; first slice in Studio 1.8.0)

Goal: after a Studio staff login, one tab for that rank (admin, domain, coding, roleplay wizard) offering what
the rank does in game, with the result loaded and tested through the Client tab. Every part stays inside the
six conditions above and the 2026-11-28 staff-write decisions (docs/owner-decisions.md).

Built (1.8.0, worktrees/studio180-20261129, Desktop/StaffView.cs):
- The tab exists only while a staff login is active and is named after the rank the server returned
  (StaffSession.RankLabel). Logging out hides it and returns to Tasks.
- It shows only what the server listed for the session: requests (skill.grant, language.grant, occ.assign),
  domain reset (domain.reset, the domain list the server returned; admin may type one), admin review
  (list, approve, reject) and, for admin and coding, a link to the Area Editor. An operation not listed is
  refused in Studio before anything is sent; the server checks again on submit and on apply.
- Requests go through the existing staff.sh channel (submit, review, approve, reject) with the session token.
  The review step stays on; nothing auto-applies.
- Test in the game: the in-game command Studio produced (studio apply <id>) is shown with "Put in Client
  input", which types it into the Client tab's input line and switches to that tab. It is never sent; the
  staff member checks it and presses Enter. No eval, no remote command.
- Window self-test L13-L18 (fake staff channel): per-rank visibility, submit with token, command into the
  Client input unsent (no bytes written), refusal of an unlisted operation, hide on logout.

Planned next slices (each needs its own approval where marked):
1. Per-rank command reference: the list of in-game commands each rank has, read from the game (command
   path directories per position in std/living.c) through a new read-only staff.sh verb. Not built: the
   server verb does not exist yet; Studio must not hard-code or invent the list.
2. Area testing for domain wizards: the Area Editor export is admin and coding only today (staff of
   creation). Opening it to domain wizards for their own domain is a rank change: owner decision.
3. Staff file writes from Studio (owner decision 2026-11-28, not built): needs the server-side write
   validator (rank and path checked by the game, save data refused for every rank) before any Studio form.
4. "Put in Client input" for the Area Editor's update and goto lines after an export (today they are shown
   for the owner to type). Small; uses the same unsent-input rule.
5. Tattoo and title requests, if the owner chooses option A or B for tattoo requests (Needs owner).

Left out because they cannot meet section 3 or the six conditions:
- Running update, warmboot or any command on the server for the staff member (no remote eval; update stays
  manual).
- Sending a command into the game automatically from a rank tab (Studio only fills the input line).
- Any per-rank auto-apply (ships off; turning it on is an owner decision).
- Anything outside the rank's in-game powers, and any read or write of save data.

## 8. Cross-platform staff Studio: plan (2026-12-09, PROPOSE ONLY; owner lifted the freeze for planning, nothing built)

Read without building (2026-12-09). Status of every "works" below: last built and checked 2026-12-01 (1.8.7); not
rebuilt or rerun since.
- Framework: AetherMUDStudio.Desktop is already Avalonia 11.2.3 on .NET 9 (global.json SDK 9.0.122), so one code base
  can run on Linux, Windows and macOS. Only win-x64 builds were ever published; Remote.cs prefers Windows OpenSSH and
  falls back to plain `ssh` elsewhere. Core (26 files) has no Windows-only code found. Terminal.Gui tool and a Checks
  project (fake-runner self-tests) exist.
- Two copies: the newest source (1.8.7, with the client) is worktrees/studio186-20261201; AetherMUDStudio/ holds an
  older source without MudClient. Step 0 merges them.
- Exists: built-in client (MudClient telnet layer, only ECHO negotiated, password masking, ANSI colors in ClientView);
  room parser and generator, area graph, sandbox and review export (review.sh, area.sh, fixed roots); Ready to Test
  view; staff login by one-time code (lib daemon/studio_d.c, cmds/mortal/_studio.c; tools/studio/staff_endpoint.py
  writes request packages, auto-apply off); rank tabs (section 7).
- Tasks app (worktrees/studiotasks-20261130, 1.3.5, terminal): Ready to Test, installer queue and Install All, Next
  Prompt, crash and library checks. Keep it as the owner's ops tool on Fedora. Suites and installs never move into
  the staff app.
- Missing for the client: GMCP or MCCP, scrollback search, triggers, encryption outside the home network (Needs owner,
  "Studio client encryption").
- Missing for the editor: a general LPC file editor (today only rooms), syntax highlighting (AvaloniaEdit, not
  referenced yet), a per-rank lib file tree, a help browser for doc/help, a compile-check button (fixture compile on
  Fedora, as evidence/fixture_compile.py does), diff before export.
- Login and reach: the game issues the one-time code and decides the rank; Studio writes only below /domains/review/
  and the sandbox, plus the per-rank allow-list (2026-11-28) once staff writes are built; never live edits, no eval,
  no update (Studio shows the command). Transport today is SSH with the owner's keys; other staff need one restricted
  SSH account each, limited to the fixed scripts (Needs owner, provisioning). No new listening port.

Step plan (each step a staged worktree, offline checks, owner approval before the next):
0. Merge studio186 into AetherMUDStudio/, keep bin/obj out of Git, publish self-contained linux-x64, win-x64 and
   osx-arm64 from Fedora. About 1 session. macOS builds stay unsigned (Gatekeeper override) unless the owner buys an
   Apple developer account (99 USD a year).
1. Smallest first version: client tab + one-time-code login + read-only lib browser filtered by rank + help browser.
   No writes. About 2 sessions.
2. Editor: AvaloniaEdit with LPC highlighting, edits only in sandbox or review drafts, compile check through a
   Fedora fixture, diff, export by the existing review path. About 2 to 3 sessions.
3. Staff write requests per rank through staff_endpoint.py (review step on, auto-apply off), read-only Ready to Test
   view for staff. About 2 sessions. Needs the restricted SSH accounts.
4. Later: GMCP, triggers, encryption, macOS signing.
Cost: Claude time as above, no paid service except optional Apple signing; about 0.5 GB disk per build set, out of Git.
