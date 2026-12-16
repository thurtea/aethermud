#!/usr/bin/env bash
# Fixed entry point for the AetherMUD Studio desktop grid editor (called over SSH).
#   grid.sh load <area>     print the area as grid JSON
#   grid.sh save            read grid JSON on stdin; stage new/changed rooms; print the report JSON
# Reads the lib, writes ONLY below apps/studio/staging/. Never updates or deploys anything.
set -euo pipefail
# AM_ROOT: the repo root derived from this script's location; the AM_ROOT environment variable overrides it.
AM_ROOT="$(cd -- "${AM_ROOT:-$(dirname -- "${BASH_SOURCE[0]}")/../..}" 2>/dev/null && pwd -P)" || AM_ROOT=""
[ -n "$AM_ROOT" ] && [ -f "$AM_ROOT/mud.sh" ] && [ -d "$AM_ROOT/nightmare3_fluffos_v2/lib" ] || { echo '{"error":"not an AetherMUD root (needs mud.sh and nightmare3_fluffos_v2/lib)"}'; exit 2; }
ROOT="$AM_ROOT"
DLL="$ROOT/apps/studio/AetherMUDStudio/src/AetherMUDStudio.Terminal/bin/Release/net9.0/AetherMUDStudio.Terminal.dll"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
[ -f "$DLL" ] || { echo '{"error":"Studio tools are not built on Fedora. Run: dotnet build apps/studio/AetherMUDStudio/src/AetherMUDStudio.Terminal -c Release"}'; exit 3; }
cd "$ROOT"
case "${1:-}" in
  load) [[ "${2:-}" =~ ^[A-Za-z0-9_]+(/[A-Za-z0-9_]+)*$ ]] || { echo '{"error":"bad area path"}'; exit 2; }
        exec dotnet "$DLL" --grid-load "$2" ;;
  save) exec dotnet "$DLL" --grid-save ;;
  *) echo '{"error":"usage: grid.sh load <area> | save"}'; exit 2 ;;
esac
