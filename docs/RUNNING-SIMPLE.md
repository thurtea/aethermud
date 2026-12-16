# Running AetherMUD (Simple Guide)

Run all commands from `/home/thurtea/servers/am`.

## Start, stop, restart, check
- `./mud.sh start` — start the game (port 1122; preload takes 1–3 min)
- `./mud.sh stop` — stop the game cleanly
- `./mud.sh restart` — stop, then start
- `./mud.sh status` — show running status, PID, uptime, and connections

## Log files
- Runtime / boot log: `nightmare3_fluffos_v2/lib/log/runtime` (or `./mud.sh log 50` / `./mud.sh boot`)
- Restart loop log: `nightmare3_fluffos_v2/lib/log/restarts`
- Compile & runtime errors: `nightmare3_fluffos_v2/lib/log/errors/` and `.../lib/log/crashes`

## Reload a single edited file in-game (admin)
- `update /path/to/file.c` (e.g., `update /cmds/mortal/_wanted.c`; no wildcards; `std/` or daemon changes need `./mud.sh restart`)

## Back up `lib/` before editing
- `tar -czf backups/lib-manual-$(date +%Y%m%d-%H%M%S).tgz -C nightmare3_fluffos_v2 lib`

## Run tests and installs in the background (Tasks 1.4.0)
Use this when you want everything to keep going after you close VS Code, lose SSH or restart your PC.
- Start: in Tasks press `b`, or in any terminal type `./studio.sh background` (same as `./studio.sh background overnight`).
  Other choices: `./studio.sh background tests` (only runs the tests) or `./studio.sh background test-install <name>`.
- You see the full job list first. Type `y` to start. If a job restarts the game you are asked once more: "everyone logged out?" Type `y`.
  Nothing is asked after that. You can close the window.
- Overnight does this, in order: runs every test that needs a result; installs each passed batch in the installer list order;
  installs a batch that restarts the game last, and only if everything before it passed and the game is up. It waits up to an
  hour for players to log out before that restart.
- Tasks 1.4.1 and later: a failed test or install skips only that batch and the batches that need it; everything else still
  installs. The restart batch is skipped if any install before it failed. Only a failed restart install, or a game that is not
  up after it, stops the run (then summary.txt lists the recovery steps). Tasks 1.4.0 stops at the first failure instead.
  Every install runs its own check first and makes its own backup, exactly as when you press Install.
- See how it is going from any terminal: `./studio.sh status` (for example "running job 3 of 13").
- Read the result: `test-reports/background/<time>/summary.txt`. It lists what was installed, skipped (and why) and failed,
  whether the game is up, and your exact next step. If the game did not come back after a restart, it lists the recovery steps.
- Stop: `./studio.sh stop-background` (or `s` in Tasks). The job running now finishes; nothing after it starts. An installer is
  never stopped halfway.
- Only one background run at a time. While it runs, Tasks starts no test or install of its own.
