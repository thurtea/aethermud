# AetherMUD

A post-apocalyptic science-fantasy MUD on the FluffOS driver, with a customized
Nightmare-derived mudlib. It is inspired by Palladium Books' Rifts. Rifts is a
trademark of Palladium Books; this project is not affiliated with or endorsed by them.

## Layout

| Path | Contents |
|---|---|
| `lib/` | The game mudlib |
| `bin/config.in` | Driver config template (`start.sh` fills in the path and port) |
| `start.sh`, `stop.sh` | Start and stop the game |
| `driver-modern/` | Build script, patch and config for the modern FluffOS driver |
| `apps/` | AetherMUD Studio (staff tools) and Studio Tasks |
| `tools/` | Compile check, bundle builder, test tools |
| `docs/`, `staff-handbook/` | Design notes, decisions, staff guides |
| `www/` | Website |

## Running

The driver binary is not in the repository. Build it with `driver-modern/build.sh`,
then put `driver` (and its `lib/` folder of shared libraries) in `bin/`.

    ./start.sh 4000        # then: telnet localhost 4000
    ./stop.sh

On the first start, a one-time setup code is printed. The first person to connect
and enter it becomes the head admin.

Player saves, logs and staff realms are kept out of Git (see `.gitignore`).
