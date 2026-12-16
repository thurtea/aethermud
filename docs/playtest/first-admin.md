# First administrator after the player wipe

How the first administrator is made on a wiped game. Read from code: `secure/std/login.cnf`, `secure/daemon/first_admin.c`,
`std/user.c` set_position and setup, `domains/Praxis/setter.c`, `secure/std/login.c`. Tested end to end in an isolated
copy by suite **firstadmin** (worktrees/playerwipe-20261201/evidence/firstadmin_test.py), which must pass 11/11 before
you run the wipe.

## How it works

The wipe (`scripts/apply-playerwipe-20261201.sh`) leaves the game in the setup state that `first_admin.c` checks for.
The bootstrap is open only while all four of these hold:

1. `secure/cfg/groups.cfg` holds the `(SECURE) ADMIN` placeholder;
2. `secure/std/login.real` exists, holding the real login, while `secure/std/login.c` is the installer (`login.cnf`);
3. no character save exists;
4. the one-time setup code file `secure/save/first_admin.token` exists. This is new in this batch.

The installer asks for the setup code before anything else. Then it asks the questions of the original installation
(name, password, capitalized name, gender, real name, email). It makes that character head arch, writes the name into
`groups.cfg` in place of `ADMIN`, puts the real login back, and deletes the code file. From then on the bootstrap is
closed for good.

The first administrator is **not** made through the account menu, and that character belongs to no account. It logs in
by name, as characters made before accounts did (`secure/std/login.c:128-130`). Every account after it is made through
the normal account menu and is an ordinary player until you promote it.

## Security: who can become the first administrator

- **Without the code** (the old behavior), whoever connected first after a wipe became head arch.
- **With this batch,** the setup screen asks for the code first. Three wrong codes disconnect, and each try is logged with
  its address in `log/adm/first_admin`. Nothing is created without the code.
- **The code** is printed once, in the Tasks console output of the wipe, and stays in
  `nightmare3_fluffos_v2/lib/secure/save/first_admin.token` (readable by you only) until it is used.
- **Keep the window short:** connect yourself as soon as the wipe ends. Until you finish, every connection, yours
  included, sees the setup screen, so nobody else can play or log in. The game's address is not public yet, which
  helps.

## Before you start

1. release1201 is installed, and suite firstadmin passed 11/11.
2. Everyone, you and the staff included, has quit the game.

## Steps

The shorter creation inputs in step 5 describe chargencleanup-20261202,
which is staged and untested, not installed.

1. **Tasks console, Installs tab: `playerwipe-20261201`.**
   - Press Check. It lists every player file it will remove (with the code that writes each kind) and what it keeps,
     and ends with "check OK: ready to install".
   - Press Install and confirm.
   - The output shows the backup (`backups/playerwipe-20261201-<stamp>.tgz`, verified), "removed N player files",
     **ONE-TIME SETUP CODE**, and the rollback command. Note the code (form `XXXX-XXXX-XXXX`).
2. **Connect at once** with your MUD client (Studio Client tab or Mudlet) to the game.
   - You see the setup screen ("Welcome to the ... installation process") and "Setup code (shown to the owner when the
     player wipe ran):".
   - Type the code. It is not echoed; capitals and spaces do not matter.
3. **Answer the installer:**
   - "What is the name of one person with full superuser access?": your admin's name.
   - Password (at least 5 letters), then confirm it.
   - Capitalized name: press Enter for the default.
   - Gender, then real name (Enter for "Unknown"), then email (Enter for "Unknown").
   - It ends with "You will be disconnected. Login as your admin character."
4. **Log in as the admin.**
   - You now get the normal login ("What name do you wish..."). Type the admin name and its password; there is no
     account menu for this character.
   - Staff news pages follow; press Enter through them.
5. **Character creation.** The admin has no race yet, so you arrive in the creation room. These steps are tested in
   suite firstadmin F06; the staff command `start` hides the creation room's own `start`, so use `region`:
   - Type the number for your starting zone, or `region americas`.
   - Type the race's number, or `pick <race>` (the test used `pick dog boy`).
   - Type `1` to reroll or `2` to keep the roll; `pick keep` also works.
   - Type the alignment number, or `alignment <1-7>`.
   - Before picking a race, `back` returns to the zone list. At alignment, `back`
     returns to the existing roll; the race stays fixed and rolls are not reset.
   - if the race brings a role, pick its elective and secondary skills: `skills <category>`, then
     `pick skill <name>` until creation ends. Staff tools arrive only when creation is done.
6. **Quit and log in again.** Check:
   - `score` or `who` shows you as staff;
   - your inventory holds the five head-arch staff tools: Staff of Demotion, Staff of Dominion, Staff of Creation, RP
     Skill Tool and Tattoo Gun (`secure/daemon/wiztools.c`; tested: five tools under `/domains/adm/wiz_tools`). The admin
     ring is separate: `clone /domains/adm/wiz_tools/admin_ring` if you want it;
   - `eval return 6*7` answers `Result = 42`.
7. **`studio login`.** The game shows a one-time Studio code. Log in in the Staff tab (it reads Admin Wizard once an admin wizard is logged in).

## Checks afterwards

- In the game, as the admin:
  - `more /secure/cfg/groups.cfg` shows your name on the SECURE and ASSIST lines;
  - `more /log/adm/first_admin` shows "first administrator <name> created", plus any wrong-code tries.
- A second connection gets the normal login.
- A new name there offers "Create a new account?". Characters made that way are players until you promote them
  (see playtest-guide.md).

## If it fails

| What you see | What to do |
|---|---|
| "Wrong setup code. Disconnecting." | Reconnect and type the code again. It stays valid until the installer finishes. |
| You lost the code | It is in `nightmare3_fluffos_v2/lib/secure/save/first_admin.token`, or roll back and wipe again. |
| The connection dropped during the questions, before the email step | Nothing was saved; reconnect and start again. |
| The connection dropped after the email step, or login does not work | Tasks console, Installs, playerwipe-20261201, Rollback (or `./scripts/apply-playerwipe-20261201.sh --rollback backups/playerwipe-20261201-<stamp>.tgz`, `--check` first). It restores every removed player file, the old login and groups.cfg, removes the setup files, and stops and starts the game once. Characters made after the wipe stay. Then wipe again. |
| The game does not come back after the wipe | `./mud.sh status` in a Tasks terminal and `lib/log/errors/`. The wipe changed only the two tested files, login.c, groups.cfg and save data. |
| No staff tools after the relog | Make sure creation finished (you have a race), then quit and log in again; `log/adm/wiztools` records each grant. |
