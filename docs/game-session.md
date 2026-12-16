# Game session: running the game outside any login session (2026-12-10)

## What is true today (checked 2026-12-10)
- `mud.sh start` launches the restart loop and addr_server with `setsid nohup`: no terminal, parent PID 1. A dropped or
  closed SSH connection does not stop the game. Session 6 (Dec 9) is already "closing" and the game kept running.
- logind `KillUserProcesses` is off, so a logout does not kill leftover processes.
- Two risks remain:
  1. The game still sits in the cgroup of the login session that started it (`./mud.sh status` will say which once
     gameunit is installed). Ending that session on purpose (`loginctl terminate-session`, or a sessions list) kills it.
     Today that is session 6. The tmux session `mud` sits in session 10.
  2. Nothing starts the game after a reboot (linger is off; no service).

## The fix: gameunit-20261210 (staged, HELD)
- `~/.config/systemd/user/aethermud.service` (staged as worktrees/gameunit-20261210/systemd/aethermud.service):
  Type=forking, `ExecStart=mud.sh start`, `ExecStop=mud.sh stop` (orderly stop, players saved), the restart loop is the
  main process, `KillMode=process` (systemd never sends the driver SIGTERM, which aborts this driver with a core dump).
  Enabled for `default.target`, so with linger it starts at boot.
- `mud.sh` (staged, worktrees/gameunit-20261210/mud.sh): `start` goes through `systemctl --user start aethermud.service`
  only when linger is on, the unit is enabled and its ExecStart is this mud.sh, and nothing is overridden (MUD_BASE,
  MUDOS_CFG, ports, AETHERMUD_UNIT, MUD_NO_UNIT). In every other case it starts exactly as before. Test fixtures always
  override MUD_BASE and ports, so they never reach the service. `status` adds a line `Runs in: <cgroup>`.
- Every game installer already starts the game with `./mud.sh start`, so after gameunit is installed each later stop and
  start lands in the service. No installer and no game file changes.
- Test: suite gameunit, Run List request gameunit-20261210, candidate 11/11 (offline, stubs; nothing starts). Run by
  hand once by Claude in a private namespace: 11/11.
- Installer: scripts/apply-gameunit-20261210.sh (`--check`, install, `--rollback`). It replaces mud.sh, writes and enables
  the unit, and never stops or starts the game (restart-count: 0).

## Owner steps, in order
All in a Fedora terminal inside tmux: `tmux attach -t mud`.
1. Once, the only sudo step: `sudo loginctl enable-linger thurtea`
   Check: `loginctl show-user thurtea -p Linger` prints `Linger=yes`.
2. Tasks, Tests: run gameunit-20261210 (under a minute, 11 checks).
3. Tasks, Install: gameunit-20261210 (no game stop or start). Check: `systemctl --user is-enabled aethermud.service`
   prints `enabled`.
4. With everyone logged out of the game: Tasks, Install: hooks-20261209 (its stop and start now goes through the service).
   Check: `./mud.sh status` prints `Runs in: aethermud.service`, and `systemctl --user status aethermud.service` shows
   active (running) with the loop and the driver in its tree.
5. Proof that the game survives a closed session: from Windows open a fresh SSH window, run `./mud.sh status`, close the
   window, wait one minute, reconnect and run `./mud.sh status` again: same driver PID and uptime still counting. Then, and
   only then, old sessions may be ended: `loginctl terminate-session 6` (and 10 once you are out of that tmux, which lives
   in it), followed by `./mud.sh status`: same PID.
6. Optional, after step 5: `ClientAliveInterval 60` in sshd (sudo, /etc/ssh/sshd_config.d/) to close dead SSH sessions.

## Rollback
`./scripts/apply-gameunit-20261210.sh --rollback backups/gameunit-20261210-<stamp>.tgz` restores mud.sh and disables and
removes the unit. A game already running inside the service keeps running; it leaves the service at its next stop and
start. Linger can stay on (`sudo loginctl disable-linger thurtea` turns it off).

## After a reboot
With linger and the unit enabled, the game starts by itself (`journalctl --user -u aethermud.service` shows it).
`./mud.sh stop` and `./mud.sh start` work as before; `systemctl --user stop aethermud.service` also stops it in order.
