# studiotasks-20261130: AetherMUD Studio Tasks for the Fedora terminal (1.0.0)

Owner request 2026-11-30: run everything that goes through a Fedora script from one terminal app, the way the
Windows Studio Tasks page runs tests.

Launch: `./tools/studio/tasks.sh` (from the project root, in a real terminal). `--list` is read only; `--self-test` runs
offline checks with fake processes (20/20 on 2026-11-30).

- Tests tab: the Ready to Test batch from `run_suite.py requests`, with Run This, Run All, Stop After Current, Stop Now,
  View Result and Refresh. Same engine as the Windows app (Core ReadyToTest and TestQueue, copied from studio180-20261129,
  1.8.0, unchanged); the runner verbs run locally instead of over SSH. The queue state is in ~/.local/state/aethermud-tasks/.
- Installs tab: only `scripts/apply-<name>.sh` names listed in `tools/studio/installers.txt` (owner amendment 2026-11-28).
  Check runs `--check` and shows its output. Install is offered only after a check that said ready, less than 15 minutes old,
  on the same script bytes, and asks for that one install. The install queue checks each entry and stops for a yes or no on
  each one (Install, Skip or Stop Queue); a refused check or a failed install stops it. Rollback offers only that
  installer's own `backups/<name>-<stamp>.tgz`, runs `--rollback <backup> --check` first, then asks. Installers are never
  killed by a timeout. Installs and rollbacks are refused from 23 h 55 min of game uptime until the automatic reboot
  (24 h after each start, then a 20-minute countdown). Every check, install and rollback is logged with the script's sha256
  in ~/.local/state/aethermud-tasks/install.log.
- Separate program: the Terminal DLL that tools/studio/*.sh call (AetherMUDStudio/src/AetherMUDStudio.Terminal,
  bin/Release) is not rebuilt or touched.

Owner rules 2026-11-30 (all enforced in code; self-test 23/23):
- Only names in tools/studio/installers.txt; only scripts/apply-<name>.sh, no symlinks.
- Install is disabled until a --check in this session said ready (less than 15 minutes old, same script bytes).
- The confirm dialog names the script, its sha256 prefix and whether it restarts the game (from the installer's own --check
  text; "not stated" when the check does not say).
- One installer per press: the queue only checks; every install is its own confirm press (Install, Skip or Stop Queue).
- The full, unedited output of every check, install, rollback check and rollback is shown and saved to
  ~/.local/state/aethermud-tasks/install-output/<stamp>-<name>-<verb>.log; install.log keeps one line per action.
- The installers' own refusal while anyone is connected is kept (the console only reports it).
- No password is ever asked for, sent or logged: installers get no input (stdin is closed).
- Nothing can press for the owner: the window refuses to start with redirected input or output, and no command-line option
  checks, installs or rolls back (only --list, read only, and --self-test, fakes only).

