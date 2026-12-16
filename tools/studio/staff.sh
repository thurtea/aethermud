#!/usr/bin/env bash
# Fixed entry point for Studio staff login (Studio 1.6.0, called over SSH).
# The payload is JSON on stdin. Nothing secret is placed on the command line.
#   staff.sh status|redeem|rank|submit|review|approve|reject|commands|browse|draft-save|draft-load|draft-list|draft-delete|draft-diff|draft-check|file-request|file-status|file-view   (status: 1.6.3; commands: 1.8.5, read only;
#   browse: studioxp-20261209, read-only file and help browser; draft-* and file-*: Studio 2.0 editor and write
#   requests. "apply" is NOT offered here: only the owner applies an approved file, on Fedora, from Tasks)
# STUDIO_LIB and STUDIO_STAGING override the defaults (the gameplay suite sets
# them to its fixture). Defaults are the Fedora lib and the Studio staging dir.
# Never evals, never stores a password, never restarts the game.
set -euo pipefail
# AM_ROOT: the repo root derived from this script's location; the AM_ROOT environment variable overrides it.
AM_ROOT="$(cd -- "${AM_ROOT:-$(dirname -- "${BASH_SOURCE[0]}")/../..}" 2>/dev/null && pwd -P)" || AM_ROOT=""
[ -n "$AM_ROOT" ] && [ -f "$AM_ROOT/mud.sh" ] && [ -d "$AM_ROOT/nightmare3_fluffos_v2/lib" ] || { echo '{"ok":false,"error":"not an AetherMUD root (needs mud.sh and nightmare3_fluffos_v2/lib)"}'; exit 2; }
ROOT="$AM_ROOT"
LIB="${STUDIO_LIB:-$ROOT/nightmare3_fluffos_v2/lib}"
STAGING="${STUDIO_STAGING:-$ROOT/apps/studio/staging/staff}"
case "${1:-}" in
  status|redeem|rank|submit|review|approve|reject|commands|browse|draft-save|draft-load|draft-list|draft-delete|draft-diff|draft-check|file-request|file-status|file-view) ;;
  *) echo '{"ok":false,"error":"usage: staff.sh status|redeem|rank|submit|review|approve|reject|commands|browse|draft-save|draft-load|draft-list|draft-delete|draft-diff|draft-check|file-request|file-status|file-view"}'; exit 2 ;;
esac
exec python3 -I "$ROOT/tools/studio/staff_endpoint.py" --lib "$LIB" --staging "$STAGING" "$1"
