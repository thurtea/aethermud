#!/usr/bin/env bash
# Offline test of scripts/init-local-config.sh (2026-12-07 runtime-directory skeleton) on disposable trees
# (MUD_BASE points at a temp copy). Never touches the project tree.
set -u
P="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd -P)"
I=$P/scripts/init-local-config.sh
BASE=$(mktemp -d "${TMPDIR:-/tmp}/init-local-config-test.XXXXXX"); pass=0; fail=0
DIRS="log log/adm log/errors log/open log/watch tmp adm adm/tmp realms daemon/save secure/tmp secure/save secure/save/users secure/save/postal secure/save/binary"
ok() { if eval "$2"; then pass=$((pass+1)); echo "PASS $1"; else fail=$((fail+1)); echo "FAIL $1"; echo "----- output:"; cat "$T.out"; fi; }
# A disposable tree with the tracked folders a real checkout always has (lib/daemon, lib/secure/cfg).
mk() { T=$BASE/$1; M=$T/nightmare3_fluffos_v2; mkdir -p $M/bin $M/lib/secure/cfg $M/lib/daemon
  printf 'mudlib directory : @MUDLIB_DIR@\nbinary directory : @BINARY_DIR@\n' > $M/bin/mudos.cfg.example
  printf '(SECURE) YOUR_ADMIN_NAME\n' > $M/lib/secure/cfg/groups.cfg.example; }
run() { (MUD_BASE=$M ADMIN_NAME=tester bash "$I" "$@" < /dev/null) > $T.out 2>&1; echo $? > $T.rc; }
rc() { cat $T.rc; }
snap() { (cd $T && find . -printf '%y %p\n' | sort; find . -type f -exec sha256sum {} + | sort); }
alldirs() { for d in $DIRS; do [ -d $M/lib/$d ] && [ ! -L $M/lib/$d ] || return 1; done; }

mk dry; snap > $BASE/dry.before; run --dry-run
ok "dry run: lists mudos.cfg, groups.cfg and all 15 directories, writes nothing" '[ $(rc) = 0 ] && grep -q "would create $M/bin/mudos.cfg" $T.out && grep -q "would create $M/lib/secure/cfg/groups.cfg" $T.out && [ $(grep -c "would create directory" $T.out) = 15 ] && [ "$(snap)" = "$(cat $BASE/dry.before)" ]'
mk fresh; run
ok "fresh tree: config files and every runtime directory created" '[ $(rc) = 0 ] && [ -f $M/bin/mudos.cfg ] && grep -q "(SECURE) tester" $M/lib/secure/cfg/groups.cfg && alldirs'
echo keep > $M/lib/log/runtime; mkdir -p $M/lib/secure/save/users/t; echo save > $M/lib/secure/save/users/t/tester.o
snap > $BASE/fresh.before; run
ok "second run: nothing created, every file and directory unchanged" '[ $(rc) = 0 ] && grep -q "Nothing to create" $T.out && ! grep -q "Created" $T.out && [ "$(snap)" = "$(cat $BASE/fresh.before)" ]'
mk partial; mkdir -p $M/lib/log; echo x > $M/lib/log/keep.txt; run
ok "partial tree: only the missing directories are created; existing content kept" '[ $(rc) = 0 ] && alldirs && [ "$(cat $M/lib/log/keep.txt)" = x ] && ! grep -q "Created directory lib/log$" $T.out'
mk link; mkdir -p $BASE/elsewhere; ln -s $BASE/elsewhere $M/lib/realms; run
ok "a symlink in the way: refused, nothing created through it" '[ $(rc) = 1 ] && grep -q "is a symlink" $T.out && [ -z "$(ls -A $BASE/elsewhere)" ]'
mk file; echo f > $M/lib/daemon/save; run
ok "a file in the way: refused, the file kept" '[ $(rc) = 1 ] && grep -q "is not a directory" $T.out && [ "$(cat $M/lib/daemon/save)" = f ]'
case "$BASE" in "${TMPDIR:-/tmp}"/init-local-config-test.*) rm -rf -- "$BASE" ;; esac
echo "SUMMARY init-local-config offline $pass / $((pass+fail))"
[ "$fail" = 0 ]
