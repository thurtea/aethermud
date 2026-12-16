#!/usr/bin/env bash
# Starts AetherMUD in this folder:  ./start.sh [port]   (port 4000 if left out). Stop it with ./stop.sh or Ctrl+C.
# First start: prints a one-time setup code; the first person to connect enters it and becomes the head admin.
set -euo pipefail
HERE="$(cd -- "$(dirname -- "$0")" && pwd -P)"
PORT="${1:-4000}"
case "$PORT" in *[!0-9]*|'') echo "port must be a number"; exit 2 ;; esac
TOKEN="$HERE/lib/secure/save/first_admin.token"
if [ -f "$HERE/lib/secure/std/login.real" ]; then
    if [ ! -s "$TOKEN" ]; then
        CODE="$(LC_ALL=C tr -dc 'A-HJ-NP-Z2-9' < <(head -c 4096 /dev/urandom))"
        (umask 077; printf '%s' "${CODE:0:10}" > "$TOKEN")
    fi
    if [ -t 1 ]; then
        echo "First start. Connect and enter this setup code to create the head admin: $(cat "$TOKEN")"
    else
        echo "First start. Read the setup code from $TOKEN."
    fi
fi
sed -e "s#@MUDLIB@#$HERE/lib#" -e "s#@PORT@#$PORT#" "$HERE/bin/config.in" > "$HERE/bin/config.cfg"
echo "AetherMUD starting on port $PORT. Connect with: telnet localhost $PORT"
cd "$HERE/bin"
LD_LIBRARY_PATH="$HERE/bin/lib" exec ./driver config.cfg
