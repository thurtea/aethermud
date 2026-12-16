#!/usr/bin/env bash
# Fixed entry point for Studio crash reports (Studio 1.6.3, called over SSH). The report text is stdin.
# Saves it under apps/studio/staging/crash/<UTC>.txt (private), refuses more than 256 KB, never runs it.
#   crash.sh save
set -euo pipefail
umask 077
# AM_ROOT: the repo root derived from this script's location; the AM_ROOT environment variable overrides it.
AM_ROOT="$(cd -- "${AM_ROOT:-$(dirname -- "${BASH_SOURCE[0]}")/../..}" 2>/dev/null && pwd -P)" || AM_ROOT=""
[ -n "$AM_ROOT" ] && [ -f "$AM_ROOT/mud.sh" ] && [ -d "$AM_ROOT/nightmare3_fluffos_v2/lib" ] || { echo '{"ok":false,"error":"not an AetherMUD root (needs mud.sh and nightmare3_fluffos_v2/lib)"}'; exit 2; }
ROOT="$AM_ROOT"
DIR="${STUDIO_CRASH_DIR:-$ROOT/apps/studio/staging/crash}"
[ "${1:-}" = save ] || { echo '{"ok":false,"error":"usage: crash.sh save"}'; exit 2; }
mkdir -p -- "$DIR"
[ -d "$DIR" ] && [ ! -L "$DIR" ] || { echo '{"ok":false,"error":"crash folder is not a real folder"}'; exit 2; }
NAME="$(date -u +%Y%m%d-%H%M%S)-$$.txt"
TMP="$(mktemp "$DIR/.incoming.XXXXXX")"
trap 'rm -f -- "$TMP"' EXIT
head -c 262145 > "$TMP"
SIZE=$(stat -c %s -- "$TMP")
if [ "$SIZE" -gt 262144 ]; then echo '{"ok":false,"error":"report larger than 256 KB"}'; exit 2; fi
mv -n -- "$TMP" "$DIR/$NAME"
trap - EXIT
printf '{"ok":true,"saved":"apps/studio/staging/crash/%s","bytes":%s}\n' "$NAME" "$SIZE"
