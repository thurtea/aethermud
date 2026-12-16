# AetherMUD project map

Authoritative layout for `/home/thurtea/servers/am`. CLAUDE.md and AGENTS.md point here.
Updated 2026-11-19. Moves are recorded in [MOVE_LOG.md](MOVE_LOG.md).

## Purpose

Recreate the early-2000s RiftsMUD 2.1 experience on the working FluffOS 2.9 driver and the
Nightmare III-derived mudlib. Gameplay reconstruction in the LPC lib is the main objective.
Studio, the website and the tools support it. Historical evidence and the feature matrix are in
[reference/riftsmud/](reference/riftsmud/README.md).

## Classification

| Class | Path | Notes |
|---|---|---|
| Driver source | `nightmare3_fluffos_v2/fluffos-2.9-ds2.08/` | Build: `./configure nm3 && make && make install`. Do not move. |
| Build tools | `.buildtools/` | gcc wrapper for the legacy driver build. |
| Runtime binaries + config | `nightmare3_fluffos_v2/bin/` (`driver`, `addr_server`, `portbind`, `mudos.cfg`, pid files) | Used by the running process. Do not move. |
| Lifecycle | `mud.sh` | Restart loop parent of the driver. Do not move. |
| Live mudlib | `nightmare3_fluffos_v2/lib/` | LPC virtual root. Do not reorganize virtual paths. |
| Player state | `lib/secure/save/users/<l>/<name>.o`, `lib/daemon/save/` | Never edit by hand. |
| Logs | `lib/log/` (`runtime`, `errors/`, `restarts`, `access`) | Runtime-owned. |
| In-lib dev docs | `lib/domains/Praxis/adm/*.txt` (gap report, audits) | Left in place: CLAUDE.md and staff point at the gap report's in-game path. The former `lib/docs/` armor reports are now in `docs/reports/armor/`. |
| Staging / candidates | `worktrees/<name>-<date>/` | Plain folders: `baseline/`, `lib/`, `deploy/`, `docs/`, `evidence/`. Deploy scripts use these paths. Do not move. |
| Backups | `backups/` | Pre-deploy snapshots and rollback sources. Do not move. |
| Studio (tooling) | `AetherMUDStudio/` | .NET 9 Terminal.Gui room editor. `staging/` holds generated rooms. |
| Studio design reference | `REFERENCE-COPY-TerminalGUI/` | Unrelated tool's source, kept as a reference for Studio. |
| Website (static, not deployed) | `www/` | Staff guides and roadmap. |
| Test tools | `tools/` | Python playtest/verify scripts. The worktree test harnesses import `tools/playtest_create_chars.py`. |
| Owner scripts | `scripts/` | `apply-ready-fixes.sh` (current install path for staged candidates), older single-candidate `apply-*.sh`, `check-setup.sh`, `init-local-config.sh`. |
| Operator docs (root) | `README.md`, `INSTALL.md`, `SETUP.md`, `RUNNING.md`, `ascii.txt` | Kept at root as entry points. SHARING, PUBLISHING (folded into INSTALL), DEVELOPMENT (replaced by AGENTS) and tomorrow.md were retired 2026-12-08 to `docs/history/<date>-<name>.md`. |
| Agent instructions (root) | `CLAUDE.md`, `AGENTS.md` | Kept at root. Both point to this map. |
| Staff handbook | `staff-handbook/` | Referenced by a deployed manifest; left in place. |
| Reports | `docs/reports/` | `report.md` (July feature audit), `phase1-baseline-report.md`, lineage report, `armor/` (Nov 16-17 armor system reports). |
| Plans | `docs/plans/` | Shop daemon design, world realignment, zone expansion. |
| Playtest notes | `docs/playtest/` | July 2026 checklist and roster (roster is read by `tools/playtest_create_chars.py`). |
| Session history | `docs/history/handoffs/`, `docs/history/prompts/`, `docs/history/<date>-<name>.md` | Past handoffs, archived owner prompts and retired root docs. Historical records only; current status goes in `docs/STATUS.md`, not new handoffs. |
| Rules reference | `docs/reference/rules/` | `information.md` (Rifts rules text), `reference-chart.md`. |
| RiftsMUD reference | `docs/reference/riftsmud/` | Recollections, captures, approved behavior, proposals, feature matrix. |
| Archives | `archive/` (paused FluffOS-2025 port, own `.git` in `fluffos-modern/`; `lib-legacy/` for stale non-loadable files taken out of the live lib), `zip-files/` (other mudlibs) | Leave alone. |

## Similar-looking directories that are intentional

Checked 2026-11-19 against `bin/mudos.cfg`, `secure/include/dirs.h`, `daemons.h` and callers. Do not merge or move these.

| Paths | Why both exist |
|---|---|
| root `docs/` vs `lib/doc/` | Project documentation vs the in-game manual tree (`lib/doc/help/` holds the extensionless help entries). |
| `lib/save/` vs `lib/daemon/save/` vs `lib/secure/save/` | `/save/` is still used by `daemon/services.c` (`/save/services.o`). `daemon/save/*.o` is persistent daemon data (economy, shops, factions). `secure/save/` is privileged (player saves `users/`, boards, mail, `binary/` = driver `save binaries directory`). The `.o` files are game data, not compiler output. `secure/save/daemons/` is empty but harmless. |
| `lib/include/` vs `lib/secure/include/` vs `lib/daemon/include/` | Driver include path is `/secure/include:/include`. Most headers are secure. `daemon/include/intermud.h` is a local `#include "include/intermud.h"` for `daemon/intermud.c`. |
| `lib/adm/` vs `lib/domains/adm/` vs `lib/secure/cmds/adm/` | `/adm/tmp` is the driver swap directory. `domains/adm/` is the admin domain (wiz tools, vehicle test rooms). `secure/cmds/adm/` holds privileged admin commands. |
| root `www/` vs `lib/www/` | Static staff site (not deployed) vs the in-driver HTTP daemon root (`DIR_WWW` in `daemon/http.c`). |
| `daemon/skills.c` vs `daemon/rifts_skills.c` | `SKILLS_D` is the NM3 class skill-set helper; `RIFTS_SKILLS_D` is the Rifts skill table. Both are in use. |
| `daemon/language_d.c` vs `daemon/languages.c` | `LANGUAGE_D` is the Rifts language system. `languages.c` is legacy NM3 code with no remaining callers; it is live LPC, so it is left in place (unresolved, see below). |
| `domains/Examples/`, `domains/adm/vehicle_test/` | Builder example code and a staff test area. Intentional, not player content. |
| Mixed-case domains (`Praxis`, `LoneStar`, `NGR` vs `chitown`, `newcamelot`) | Virtual paths used by inheritance, saved locations and start rooms. Do not rename to normalize case. |
| `armour` in `std/armour.c`, `armour.h`, `ARMOUR`, `*_armour_*` functions | Legacy API kept for compatibility (see CLAUDE.md Spelling Rules). New interfaces use American spelling. |

## Unresolved

- `lib/daemon/languages.c`: no callers found. Removing it would be a runtime change; it is left until a language-system task needs a decision.

## Not moved (needs a separate reviewed migration if ever wanted)

- `staff-handbook/` to `docs/`: the deployed web-layout manifest and rollback reference it.
- `REFERENCE-COPY-TerminalGUI/`: delete or archive only after Studio no longer needs it (owner decision).
- Root operator docs: could move to `docs/ops/`, but they are entry points referenced by `www/` and each other.
