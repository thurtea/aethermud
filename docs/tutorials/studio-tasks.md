# Tutorial: the Studio Tasks console on Fedora (1.0.1)

Owner only. Contains server paths; do not publish.

## What it is

A terminal app on the Fedora server that does two jobs: run the test batch (the same engine as the Windows Tasks page)
and run installers from a fixed list. Source `worktrees/studiotasks-20261130/`, launcher `tools/studio/tasks.sh`.
It is separate from the older Fedora Terminal DLL that `tools/studio/review.sh`, `area.sh` and `grid.sh` call
(`AetherMUDStudio/src/AetherMUDStudio.Terminal`, 1.6.1).

## 1. Start it

From the project root, in a real terminal:

```bash
./tools/studio/tasks.sh              # the app
./tools/studio/tasks.sh --list       # read only: the batch with states, and the installer list
./tools/studio/tasks.sh --self-test  # offline checks with fake processes (24/24 on 2026-11-30)
```

It refuses to start when its input or output is redirected, so nothing can press buttons for you. F10 quits.

Since 1.0.1 every installer and runner command starts in its own session (`setsid --wait`), so closing the terminal no
longer stops a running install or the game an installer started.

## 2. Tests tab

- The Ready to Test batch from `run_suite.py requests`, each with its state and estimated time.
- **Run This**, **Run All**, **Stop After Current**, **Stop Now**, **View Result**, **Refresh**.
- After a restart of the console the queue loads paused: press **Resume Queue** to continue.
- Reports are saved under `test-reports/`; the Windows app can read the same results.

## 3. Installs tab

Only installers named in `tools/studio/installers.txt` appear (`scripts/apply-<name>.sh`, no symlinks).

1. **Check** runs `--check` and shows the whole output. Read the restart line.
2. **Install** is enabled only after a check in this session said ready, less than 15 minutes ago, on the same script
   bytes. The confirm dialog names the script, its sha256 prefix and whether it restarts the game.
3. The **install queue** checks each entry and asks **Install**, **Skip** or **Stop Queue** for each one. A refused check
   or a failed install stops it.
4. **Rollback** offers only that installer's own backups, runs `--rollback <backup> --check` first, then asks.

Guards that stay on:

- Installers refuse while anyone is connected (log everyone out, yourself included).
- Installs and rollbacks are refused from 23 h 55 min of game uptime until the automatic reboot.
- Installers get no input; no password is ever asked for or logged.

## 4. After an install

1. Do the after-boot checklist the installer printed.
2. Look for new lines in `lib/log/errors/`.
3. Logs: `~/.local/state/aethermud-tasks/install.log` (one line per action) and `install-output/` (full output of each
   check, install and rollback).

## 5. Order of work for a batch

1. Tests tab: **Run All** on the batch.
2. Read each result. Install only what passed its candidate mode.
3. Installs tab: Check, then Install, in the order STATUS gives.
