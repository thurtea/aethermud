#!/bin/bash
# init-local-config.sh - create local mudos.cfg and groups.cfg from templates
#
# Usage (from project root):
#   ./scripts/init-local-config.sh
#   ADMIN_NAME=mylogin ./scripts/init-local-config.sh
#   ./scripts/init-local-config.sh --dry-run    report what would be created; write nothing
# Offline test: scripts/init-local-config_offline_test.sh

set -e

DRY=0
[ "${1:-}" = "--dry-run" ] && DRY=1

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
MUD_BASE="${MUD_BASE:-$ROOT/nightmare3_fluffos_v2}"
BIN_DIR="$MUD_BASE/bin"
LIB_DIR="$MUD_BASE/lib"
CFG_DIR="$LIB_DIR/secure/cfg"
ADMIN_NAME="${ADMIN_NAME:-}"

created=0

if [ ! -d "$MUD_BASE" ]; then
    echo "ERROR: MUD_BASE not found: $MUD_BASE"
    exit 1
fi

if [ ! -f "$BIN_DIR/mudos.cfg.example" ]; then
    echo "ERROR: missing $BIN_DIR/mudos.cfg.example"
    exit 1
fi

if [ -f "$BIN_DIR/mudos.cfg" ]; then
    echo "[init] mudos.cfg already exists: $BIN_DIR/mudos.cfg (unchanged)"
elif [ "$DRY" = 1 ]; then
    echo "[init] would create $BIN_DIR/mudos.cfg"
else
    sed "s|@MUDLIB_DIR@|$LIB_DIR|g; s|@BINARY_DIR@|$BIN_DIR|g" \
        "$BIN_DIR/mudos.cfg.example" > "$BIN_DIR/mudos.cfg"
    echo "[init] Created $BIN_DIR/mudos.cfg"
    created=1
fi

if [ ! -f "$CFG_DIR/groups.cfg.example" ]; then
    echo "ERROR: missing $CFG_DIR/groups.cfg.example"
    exit 1
fi

if [ -f "$CFG_DIR/groups.cfg" ]; then
    echo "[init] groups.cfg already exists: $CFG_DIR/groups.cfg (unchanged)"
elif [ "$DRY" = 1 ]; then
    echo "[init] would create $CFG_DIR/groups.cfg"
else
    if [ -z "$ADMIN_NAME" ]; then
        echo -n "[init] Enter your intended admin login name for groups.cfg: "
        read -r ADMIN_NAME
    fi
    if [ -z "$ADMIN_NAME" ]; then
        ADMIN_NAME="YOUR_ADMIN_NAME"
        echo "[init] WARNING: using placeholder YOUR_ADMIN_NAME in groups.cfg"
        echo "[init]          edit $CFG_DIR/groups.cfg before first boot"
    fi
    sed "s/YOUR_ADMIN_NAME/$ADMIN_NAME/g" \
        "$CFG_DIR/groups.cfg.example" > "$CFG_DIR/groups.cfg"
    echo "[init] Created $CFG_DIR/groups.cfg"
    created=1
fi

# Runtime directories (2026-12-07): the game writes into these, and they are gitignored, so a fresh clone has none.
# The list is the one the isolated test fixture builds (worktrees/tellprefix-20261117/evidence/tellprefix_test.py,
# build_fixture), parents before children. Only missing directories are created; existing directories and every
# file are left alone; a symlink or a non-directory in the way is refused and nothing more is created.
RUNTIME_DIRS="log log/adm log/errors log/open log/watch tmp adm adm/tmp realms daemon/save secure/tmp secure/save secure/save/users secure/save/postal secure/save/binary"
for d in $RUNTIME_DIRS; do
    p="$LIB_DIR/$d"
    if [ -L "$p" ]; then
        echo "[init] REFUSED: $p is a symlink; nothing more is created"
        exit 1
    fi
    if [ -e "$p" ] && [ ! -d "$p" ]; then
        echo "[init] REFUSED: $p exists and is not a directory; nothing more is created"
        exit 1
    fi
    if [ ! -d "$p" ]; then
        if [ "$DRY" = 1 ]; then
            echo "[init] would create directory lib/$d"
        else
            mkdir -- "$p"
            echo "[init] Created directory lib/$d"
            created=1
        fi
    fi
done
if [ "$DRY" = 1 ]; then
    echo "[init] Dry run: nothing was written."
    exit 0
fi

if [ "$created" -eq 1 ]; then
    echo "[init] Done. Run ./scripts/check-setup.sh then ./mud.sh start"
else
    echo "[init] Nothing to create. Run ./scripts/check-setup.sh to verify."
fi
