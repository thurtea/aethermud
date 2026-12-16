#!/usr/bin/env bash
# Asks the running game to save everyone and stop (the game checks for this file every few seconds).
HERE="$(cd -- "$(dirname -- "$0")" && pwd -P)"
: > "$HERE/lib/secure/tmp/stop.request" && echo "Stop requested; the game saves players and exits shortly."
