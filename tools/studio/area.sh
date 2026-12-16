#!/usr/bin/env bash
# Fixed entry point for the AetherMUD Studio sandbox area editor (called over SSH by Studio 0.8.0).
#   area.sh load <area>                print the sandbox area as JSON (read only)
#   area.sh save                       read the area JSON on stdin; stage new/changed Studio rooms
#   area.sh review <area>              new and changed staged files with diffs (read only)
#   area.sh publish <area> <run_id>    OWNER-TRIGGERED: copy the staged files that passed that
#                                      studio-area check into lib/domains/sandbox/<area>/ only
#   area.sh provision-root /domains/sandbox
#                                      OWNER-TRIGGERED: create exactly lib/domains/sandbox if missing
# <area> is below the sandbox root only (e.g. myarea or town/upper). The root is fixed in the server
# code; never updates, evals, reloads or restarts anything in the game.
set -euo pipefail
# AM_ROOT: the repo root derived from this script's location; the AM_ROOT environment variable overrides it.
AM_ROOT="$(cd -- "${AM_ROOT:-$(dirname -- "${BASH_SOURCE[0]}")/../..}" 2>/dev/null && pwd -P)" || AM_ROOT=""
[ -n "$AM_ROOT" ] && [ -f "$AM_ROOT/mud.sh" ] && [ -d "$AM_ROOT/nightmare3_fluffos_v2/lib" ] || { echo '{"error":"not an AetherMUD root (needs mud.sh and nightmare3_fluffos_v2/lib)"}'; exit 2; }
ROOT="$AM_ROOT"
DLL="$ROOT/apps/studio/AetherMUDStudio/src/AetherMUDStudio.Terminal/bin/Release/net9.0/AetherMUDStudio.Terminal.dll"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
[ -f "$DLL" ] || { echo '{"error":"Studio tools are not built on Fedora. Run: dotnet build apps/studio/AetherMUDStudio/src/AetherMUDStudio.Terminal -c Release"}'; exit 3; }
cd "$ROOT"
AREA_RE='^[a-z][a-z0-9_]{0,40}(/[a-z][a-z0-9_]{0,40}){0,3}$'
RUN_RE='^suite-[0-9]{8}-[0-9]{6}-[0-9a-f]{6}$'
case "${1:-}" in
  load)    [[ "${2:-}" =~ $AREA_RE ]] || { echo '{"error":"bad area"}'; exit 2; }; exec dotnet "$DLL" --sandbox-load "$2" ;;
  save)    exec dotnet "$DLL" --sandbox-save ;;
  review)  [[ "${2:-}" =~ $AREA_RE ]] || { echo '{"error":"bad area"}'; exit 2; }; exec dotnet "$DLL" --sandbox-review "$2" ;;
  publish) [[ "${2:-}" =~ $AREA_RE && "${3:-}" =~ $RUN_RE ]] || { echo '{"error":"bad area or run id"}'; exit 2; }
           exec dotnet "$DLL" --sandbox-publish "$2" "$3" ;;
  provision-root) [[ "${2:-}" == "/domains/sandbox" ]] || { echo '{"error":"confirm exactly /domains/sandbox"}'; exit 2; }
           exec dotnet "$DLL" --sandbox-provision "$2" ;;
  *) echo '{"error":"usage: area.sh load <area> | save | review <area> | publish <area> <run_id> | provision-root /domains/sandbox"}'; exit 2 ;;
esac
