#!/usr/bin/env bash
# Offline test of tools/playerwipe/playerwipe.py on disposable trees with a fake service. Never touches the project.
set -u
P="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd -P)"; PW=$P/tools/playerwipe/playerwipe.py; WT=$P/worktrees/playerwipe-20261201
BASE=$(mktemp -d "${TMPDIR:-/tmp}/playerwipe-20261201-test.XXXXXX"); pass=0; fail=0
ok() { if eval "$2"; then pass=$((pass+1)); echo "PASS $1"; else fail=$((fail+1)); echo "FAIL $1"; echo "----- output:"; cat "$T/out"; fi; }
cat > $BASE/fake.sh <<'F'
connections()      { cat "$FAKE_STATE/conns" 2>/dev/null || echo 0; }
svc_stop()         { echo stop >> "$FAKE_STATE/calls"; echo stopped > "$FAKE_STATE/game"; }
svc_start()        { echo start >> "$FAKE_STATE/calls"; echo up > "$FAKE_STATE/game"; }
svc_wait_stopped() { [ "$(cat "$FAKE_STATE/game")" = stopped ]; }
svc_wait_running() { [ "$(cat "$FAKE_STATE/game")" = up ]; }
F
WIPED="secure/save/users/t/tester.o secure/save/users/a/alice.o secure/save/player_accounts/t/tester.o secure/save/postal/t/tester/postal.o secure/save/letters/l1.o secure/save/boards/b1.o secure/save/skill_grants/tester.o secure/save/apprentice/players/bob.o secure/save/daemons/mailqueue.o daemon/save/accounts/tester.o daemon/save/player_list.o daemon/save/shops.o daemon/save/lockers.o daemon/save/studio/codes daemon/save/studio/requests/r1 daemon/save/testchar_d.o daemon/save/faction_d.o daemon/save/guild_d.o daemon/save/votes/daemon.o domains/Praxis/data/booth_votes.o domains/Praxis/data/wall.o log/enter log/watch/logon log/rp_wizard/occ log/adm/makewiz log/shop_7 log/open/lockers"
KEPT="daemon/save/banish.o daemon/save/soul.o daemon/save/economy.o secure/save/daemon/politics.o domains/Praxis/data/cleric_crypt.o realms/thurtea/workroom.c log/errors/std log/runtime secure/save/apprentice/players/.keep secure/cfg/preload.cfg std/user.c doc/help/user/rules"
mk() { T=$BASE/$1; G=$T/nightmare3_fluffos_v2/lib; mkdir -p $T/st $T/backups; touch $T/.disposable-test-tree; echo up > $T/st/game; : > $T/st/calls
  for f in $WIPED $KEPT; do mkdir -p $G/$(dirname $f); echo "data $f" > $G/$f; done
  mkdir -p $G/secure/std $G/secure/daemon $G/secure/cfg
  echo "real login: account_password input_email" > $G/secure/std/login.c
  cp $WT/baseline/secure/std/login.cnf $G/secure/std/login.cnf; cp $WT/baseline/secure/daemon/first_admin.c $G/secure/daemon/first_admin.c
  printf '(SECURE) owner\n(ASSIST) owner\n(AMBASSADOR) \n' > $G/secure/cfg/groups.cfg
  mkdir -p $T/worktrees/playerwipe-20261201; cp -a $WT/lib $WT/docs $T/worktrees/playerwipe-20261201/
  echo outside > $T/outside.txt; ln -s $T/outside.txt $G/secure/save/users/t/link.o
  (cd $G && find . -type f | sort | xargs sha256sum) > $T/before.sha; }
run() { (cd $T && FAKE_STATE=$T/st PLAYERWIPE_ROOT=$T PLAYERWIPE_FAKE_SERVICE=$BASE/fake.sh python3 -I $PW "$@") > $T/out 2>&1; echo $? > $T/rc; }
rc() { cat $T/rc; }; calls() { tr '\n' ' ' < $T/st/calls; }
gone() { for f in "$@"; do [ ! -e "$G/$f" ] || return 1; done; }
there() { for f in "$@"; do [ -e "$G/$f" ] || return 1; done; }
same_as_before() { (cd $G && sha256sum -c --quiet $T/before.sha) >/dev/null 2>&1; }
NW=$(echo $WIPED | wc -w)
mk check; run --check
ok "check: lists the $NW player files, says ready, changes nothing, no stop or start" '[ $(rc) = 0 ] && grep -q "check OK: ready to install (remove $NW player files" $T/out && grep -q "stops and starts the game once" $T/out && same_as_before && [ -z "$(calls)" ]'
ok "check: names the code behind each kind of file and what is kept" 'grep -q "daemon/shop_d.c" $T/out && grep -q "secure/daemon/account_d.c" $T/out && grep -q "^kept:" $T/out'
mk wipe; run
ok "wipe: player files removed, kept files unchanged, one stop and one start" '[ $(rc) = 0 ] && gone $WIPED && there $KEPT && [ "$(calls)" = "stop start " ] && for f in $KEPT; do grep -q "data $f" $G/$f || exit 1; done'
ok "wipe: the symlink was not followed (its target is untouched)" '[ "$(cat $T/outside.txt)" = outside ]'
ok "wipe: bootstrap armed: login.real is the old login, login.c and login.cnf the tested installer, groups placeholder, code 600" '[ "$(cat $G/secure/std/login.real)" = "real login: account_password input_email" ] && [ "$(sha256sum < $G/secure/std/login.c)" = "$(sha256sum < $WT/lib/secure/std/login.cnf)" ] && [ "$(sha256sum < $G/secure/std/login.cnf)" = "$(sha256sum < $WT/lib/secure/std/login.cnf)" ] && [ "$(sha256sum < $G/secure/daemon/first_admin.c)" = "$(sha256sum < $WT/lib/secure/daemon/first_admin.c)" ] && grep -q "(SECURE) ADMIN" $G/secure/cfg/groups.cfg && [ $(stat -c %a $G/secure/save/first_admin.token) = 600 ] && grep -q "$(tr -d "\n" < $G/secure/save/first_admin.token)" $T/out'
B=$(ls $T/backups/playerwipe-20261201-*.tgz 2>/dev/null | head -1)
ok "wipe: private backup with its sha256; members are exactly the removed and changed files, each matching its original" '[ -n "$B" ] && [ $(stat -c %a $B) = 600 ] && [ "$(sha256sum < $B | cut -d" " -f1)" = "$(cut -d" " -f1 $B.sha256)" ] && mkdir -p $T/x && tar -xzf $B -C $T/x && [ $(find $T/x -type f | wc -l) = $((NW+4)) ] && (cd $T/x && find . -type f | while read f; do grep -q "  $f$" $T/before.sha || exit 1; grep "  $f$" $T/before.sha | sha256sum -c --quiet - >/dev/null 2>&1 || exit 1; done)'
run; ok "a second wipe while armed: refused, nothing done" '[ $(rc) = 2 ] && grep -q "already armed" $T/out && [ "$(calls)" = "stop start " ]'
run --rollback "backups/$(basename $B)" --check; ok "rollback --check: ready, nothing changed" '[ $(rc) = 0 ] && grep -q "check OK: rollback ready" $T/out && [ "$(calls)" = "stop start " ] && gone $WIPED'
run --rollback "backups/$(basename $B)"; ok "rollback: every file back as before, armed files gone, one stop and one start" '[ $(rc) = 0 ] && same_as_before && [ ! -e $G/secure/std/login.real ] && [ ! -e $G/secure/save/first_admin.token ] && [ "$(calls)" = "stop start stop start " ]'
mk conns; echo 1 > $T/st/conns; run; ok "a connection open: refused before the stop, nothing changed" '[ $(rc) = 2 ] && grep -q "connection(s) open" $T/out && same_as_before && [ -z "$(calls)" ]'
mk drift; echo "/* x */" >> $T/worktrees/playerwipe-20261201/lib/secure/std/login.cnf; run; ok "source drift: refused before the stop" '[ $(rc) = 2 ] && grep -q "source drift" $T/out && same_as_before && [ -z "$(calls)" ]'
mk live; echo "/* x */" >> $G/secure/daemon/first_admin.c; (cd $G && find . -type f | sort | xargs sha256sum) > $T/before.sha; run; ok "live drift: refused before the stop" '[ $(rc) = 2 ] && grep -q "live drift" $T/out && same_as_before && [ -z "$(calls)" ]'
mk failrm; (cd $T && FAKE_STATE=$T/st PLAYERWIPE_ROOT=$T PLAYERWIPE_FAKE_SERVICE=$BASE/fake.sh PLAYERWIPE_TEST_FAIL_AFTER_REMOVE=1 python3 -I $PW) > $T/out 2>&1; echo $? > $T/rc
ok "a failure after removing: every file restored from the backup, game started again" '[ $(rc) = 3 ] && same_as_before && [ ! -e $G/secure/std/login.real ] && [ "$(calls)" = "stop start " ]'
(PLAYERWIPE_ROOT=$P PLAYERWIPE_FAKE_SERVICE=$BASE/fake.sh python3 -I $PW --check) > $BASE/prod.out 2>&1; r=$?
ok "test mode on the production root: refused" '[ $r = 2 ] && grep -q "never allowed on the production tree" $BASE/prod.out'
mk badrb; run --rollback ../../etc/passwd; ok "rollback of a path that is not a playerwipe backup: refused" '[ $(rc) = 2 ] && grep -q "not a playerwipe backup" $T/out'
case "$BASE" in "${TMPDIR:-/tmp}"/playerwipe-20261201-test.*) rm -rf -- "$BASE" ;; esac
echo "SUMMARY playerwipe offline $pass / $((pass+fail))"
