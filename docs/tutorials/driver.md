# Tutorial: the LPC driver (FluffOS 2.9-ds2.08)

Staff-internal. Contains server paths; do not publish.

## What it is

The driver is the C program that runs the game: it compiles the LPC library, keeps every object in memory, accepts telnet
connections on port 1122 and calls the library's code. Source: `nightmare3_fluffos_v2/fluffos-2.9-ds2.08/`. Binaries:
`nightmare3_fluffos_v2/bin/` (`driver`, `addr_server`, `portbind`). Config: `nightmare3_fluffos_v2/bin/mudos.cfg` (local,
never committed; template `mudos.cfg.example`).

## 1. Build it (fresh machine)

```bash
cd nightmare3_fluffos_v2/fluffos-2.9-ds2.08
PATH="$PWD/../../.buildtools:$PATH" ./configure nm3
PATH="$PWD/../../.buildtools:$PATH" make
PATH="$PWD/../../.buildtools:$PATH" make install
cd ../..
./mud.sh init-config      # mudos.cfg and groups.cfg from the templates, if missing
./mud.sh doctor           # every line must say [ OK ]
```

`.buildtools/gcc` supplies the lenient flags this 2008-era C needs. Packages are listed in `INSTALL.md` section 1.

## 2. Run it

Always through `mud.sh`, never by killing the driver:

```bash
./mud.sh start     # starts addr_server and the restart loop; the loop starts the driver
./mud.sh status    # PID, uptime, connections
./mud.sh log 50    # last lines of lib/log/runtime (preload takes 1-3 minutes)
./mud.sh stop      # stops the loop first, then the driver
```

Things worth knowing, all verified in source:

- The restart loop restarts the driver only on exit code 42, the automatic reboot (`secure/daemon/shutdown.c`). Any other
  exit leaves the game stopped and writes one line to `lib/log/restarts`.
- The game reboots itself about 24 hours after each start, after a 20-minute Armageddon countdown
  (`secure/daemon/events.c`).
- The driver handles SIGHUP itself and shuts down with exit code 0 (`backend.c:111`, `:134`). Since mudsh-20261130,
  `mud.sh` starts the loop with `setsid`, so closing the terminal that started the game no longer stops it.
- A stop with no line in `log/shutdowns` or `log/game_log` but an "exited with code 0" in `log/restarts` is that hangup
  path, not a crash.

## 3. The LPC dialect it accepts (FluffOS 2.9)

- Local variables are declared at the start of a block, before any statement.
- A function called before its definition in the same file needs a prototype near the top, or the file fails with
  "Undefined function".
- `sscanf("50", "%d black", n)` returns 1 even though the literal failed: capture the tail with `"%d %s"` and compare.
- Use `/* */` comments only.
- A file that fails to load reports in `lib/log/errors/<dir>`, not in `lib/log/runtime`.
- `inherit` is resolved at compile time: reloading a parent does not change objects already compiled from it. Any change
  to inherited `/std/` code or anything under `/secure/` needs a full stop and start.

## 4. Check a change compiles without touching the game

Every candidate worktree has an `evidence/compile_check.py`: it builds a private copy of the game, overlays the candidate's
files, preloads them and reads the errors. It runs in a private network namespace:

```bash
D=$PWD/run/compile-$(date -u +%H%M%S); mkdir -p $D
unshare -rn bash -c 'ip link set lo up && exec python3 -I "$0" "$1"' evidence/compile_check.py $D
```

Use an absolute, short fixture path (`mudos.cfg` lines have a length limit). `COMPILE PASS` for each object and
`log/errors: none` is the result you want.

## 5. Where the driver work stands

- Live: FluffOS 2.9-ds2.08, built 2026-11-13. Library-side compatibility batches 1 and 2 are installed (2026-11-24/25).
- A modern-driver lane was trialled and is paused by the owner (not abandoned). See `RUNNING.md` "Modern driver trial".
- A driver change means: rebuild with `make install`, then `./mud.sh restart`, both by the owner.
