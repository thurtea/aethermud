#!/usr/bin/env bash
# Fixed entry point for AetherMUD Studio's review export (Studio 1.1.0, called over SSH).
#   review.sh load <area>                 print the review area as JSON (read only)
#   review.sh preview                     read the project JSON on stdin; print the export summary (read only)
#   review.sh export                      OWNER-CONFIRMED: read the project JSON (with the confirmed plan hash)
#                                         on stdin; write new/changed Studio rooms into
#                                         lib/domains/review/<area>/ only
#   review.sh revision <area>             print the area's current revision and file hashes (read only)
#   review.sh register <area> <revision>  record that exact revision for the studio-review check
#   review.sh copy-source <domains/...>    1.2.0: read (never write) the .c files of one existing area folder for an
#                                         explicit copy into a new review draft (review and sandbox roots refused)
#   review.sh provision-root /domains/review
#                                         OWNER-TRIGGERED: create exactly lib/domains/review if missing
#   review.sh staff-review                admin token on stdin; list pending staff requests
#                                         with requester and rank (Studio 1.6.0)
# The root domains/review is fixed in the server code. Never evals, updates, reloads, restarts, promotes
# or deletes anything.
set -euo pipefail
# AM_ROOT: the repo root derived from this script's location; the AM_ROOT environment variable overrides it.
AM_ROOT="$(cd -- "${AM_ROOT:-$(dirname -- "${BASH_SOURCE[0]}")/../..}" 2>/dev/null && pwd -P)" || AM_ROOT=""
[ -n "$AM_ROOT" ] && [ -f "$AM_ROOT/mud.sh" ] && [ -d "$AM_ROOT/nightmare3_fluffos_v2/lib" ] || { echo '{"error":"not an AetherMUD root (needs mud.sh and nightmare3_fluffos_v2/lib)"}'; exit 2; }
ROOT="$AM_ROOT"
if [[ "${1:-}" == "staff-review" ]]; then
  exec "$ROOT/tools/studio/staff.sh" review
fi
DLL="$ROOT/apps/studio/AetherMUDStudio/src/AetherMUDStudio.Terminal/bin/Release/net9.0/AetherMUDStudio.Terminal.dll"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
[ -f "$DLL" ] || { echo '{"error":"Studio tools are not built on Fedora. Run: dotnet build apps/studio/AetherMUDStudio/src/AetherMUDStudio.Terminal -c Release"}'; exit 3; }
cd "$ROOT"
AREA_RE='^[a-z][a-z0-9_]{0,40}(/[a-z][a-z0-9_]{0,40}){0,3}$'
REV_RE='^[0-9a-f]{64}$'
SRC_RE='^domains/[A-Za-z][A-Za-z0-9_]{0,40}(/[A-Za-z0-9_]{1,41}){0,5}$'
case "${1:-}" in
  load)     [[ "${2:-}" =~ $AREA_RE ]] || { echo '{"error":"bad area"}'; exit 2; }; exec dotnet "$DLL" --review-load "$2" ;;
  preview)  exec dotnet "$DLL" --review-preview ;;
  export)   exec dotnet "$DLL" --review-export ;;
  revision) [[ "${2:-}" =~ $AREA_RE ]] || { echo '{"error":"bad area"}'; exit 2; }; exec dotnet "$DLL" --review-revision "$2" ;;
  register) [[ "${2:-}" =~ $AREA_RE && "${3:-}" =~ $REV_RE ]] || { echo '{"error":"bad area or revision"}'; exit 2; }
            exec dotnet "$DLL" --review-register "$2" "$3" ;;
  copy-source) [[ "${2:-}" =~ $SRC_RE ]] || { echo '{"error":"give an area folder below domains/, for example domains/LoneStar/areas"}'; exit 2; }
            exec dotnet "$DLL" --review-copy-source "$2" ;;
  provision-root) [[ "${2:-}" == "/domains/review" ]] || { echo '{"error":"confirm exactly /domains/review"}'; exit 2; }
            exec dotnet "$DLL" --review-provision "$2" ;;
  *) echo '{"error":"usage: review.sh load <area> | preview | export | revision <area> | register <area> <revision> | copy-source <domains/...> | provision-root /domains/review | staff-review"}'; exit 2 ;;
esac
