#!/usr/bin/env bash
# AetherMUD Studio Tasks for the Fedora terminal (apps/tasks): the owner's game console.
#   (no option)   the console: game status, restart (typed y), logs, compile check, crash reports, staff requests
#   --show WHAT   read only, printed: status, errors, runtime, crashes, crash-reports, requests
#   --next-prompt read only: prints a draft of the owner's next Claude Code prompt (tools/studio/next_prompt.py)
#   --self-test   offline checks of the 1.x code with fake processes (nothing runs)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd -P)"
WT="$ROOT/apps/tasks"
DLL="$WT/out/AetherMUDStudio.Tasks.dll"
[ -f "$DLL" ] || { echo "Tasks is not built. Run: dotnet build $WT/src/AetherMUDStudio.Tasks -c Release -o $WT/out"; exit 3; }
cd "$ROOT"
exec dotnet "$DLL" "$@"
