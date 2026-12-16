#!/usr/bin/env bash
# Builds the AetherMUD tester bundle in dist/ (Git-ignored): the modern FluffOS driver (driver-modern/build) with the
# shared libraries it needs, a clean copy of the live lib (no player saves, logs, realms, Studio data or the owner's
# admin names), a config template, start/stop scripts and a README. Never touches the live game.
#   tools/make_bundle.sh            -> dist/aethermud-tester-<date>/ and dist/aethermud-tester-<date>.tar.gz
#   tools/make_bundle.sh mudlib     -> mudlib/ in the repo root (the same runnable game folder, no tar file)
set -euo pipefail
ROOT="$(cd -- "$(dirname -- "$0")/.." && pwd -P)"
[ -f "$ROOT/mud.sh" ] && [ -d "$ROOT/nightmare3_fluffos_v2/lib" ] || { echo "not the AetherMUD root"; exit 2; }
DRV="$ROOT/driver-modern/build/src/driver"
[ -x "$DRV" ] || { echo "build the modern driver first: driver-modern/build.sh"; exit 2; }
MODE="${1:-bundle}"
case "$MODE" in
    bundle) NAME="aethermud-tester-$(date +%Y%m%d)"; OUT="$ROOT/dist/$NAME" ;;
    mudlib) NAME="mudlib"; OUT="$ROOT/mudlib" ;;
    *) echo "usage: $0 [mudlib]"; exit 2 ;;
esac
case "$OUT" in "$ROOT"/dist/aethermud-tester-*|"$ROOT"/mudlib) ;; *) echo "bad output path"; exit 2 ;; esac
rm -rf -- "$OUT"
[ "$MODE" = bundle ] && rm -f -- "$OUT.tar.gz"
mkdir -p "$OUT/bin/lib"

# driver and every shared library it loads except the C library itself (testers' systems provide glibc >= 2.38)
cp "$DRV" "$OUT/bin/driver"
ldd "$DRV" | awk '$3 ~ /^\// {print $3}' | while read -r so; do
    case "$(basename "$so")" in libc.so.*|libm.so.*|ld-linux*|libpthread.so.*|libdl.so.*|librt.so.*) continue ;; esac
    cp -L "$so" "$OUT/bin/lib/"
done
cp "$ROOT/driver-modern/aethermud-modern.cfg.in" "$OUT/bin/config.in"

# clean lib
rsync -a --exclude /secure/save --exclude /daemon/save --exclude /log --exclude /realms --exclude /tmp \
      --exclude '*.o' --exclude /secure/cfg/groups.cfg "$ROOT/nightmare3_fluffos_v2/lib/" "$OUT/lib/"
for d in secure/save/users secure/save/postal secure/save/binary secure/tmp log/adm log/errors log/open log/watch \
         realms daemon/save adm/tmp tmp; do mkdir -p "$OUT/lib/$d"; done
# no intermud network connection from a tester's copy
sed -i 's#^/daemon/intermud$#\# /daemon/intermud#' "$OUT/lib/secure/cfg/preload.cfg"
if grep -rqi "thurtea" "$OUT/lib/secure/cfg"; then echo "owner name left in secure/cfg"; exit 3; fi
# first-admin installer (secure/daemon/first_admin.c): login.cnf runs as the login program until the first
# administrator is made with the one-time setup code start.sh prints; then the real login comes back by itself.
cp "$OUT/lib/secure/std/login.c" "$OUT/lib/secure/std/login.real"
cp "$OUT/lib/secure/std/login.cnf" "$OUT/lib/secure/std/login.c"
printf '(SECURE) ADMIN\n(ASSIST) ADMIN\n(AMBASSADOR) \n' > "$OUT/lib/secure/cfg/groups.cfg"

cat > "$OUT/start.sh" <<'EOS'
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
        printf '%s' "${CODE:0:10}" > "$TOKEN"
    fi
    echo "First start. Connect and enter this setup code to create the head admin: $(cat "$TOKEN")"
fi
sed -e "s#@MUDLIB@#$HERE/lib#" -e "s#@PORT@#$PORT#" "$HERE/bin/config.in" > "$HERE/bin/config.cfg"
echo "AetherMUD starting on port $PORT. Connect with: telnet localhost $PORT"
cd "$HERE/bin"
LD_LIBRARY_PATH="$HERE/bin/lib" exec ./driver config.cfg
EOS
cat > "$OUT/stop.sh" <<'EOS'
#!/usr/bin/env bash
# Asks the running game to save everyone and stop (the game checks for this file every few seconds).
HERE="$(cd -- "$(dirname -- "$0")" && pwd -P)"
: > "$HERE/lib/secure/tmp/stop.request" && echo "Stop requested; the game saves players and exits shortly."
EOS
chmod 755 "$OUT/start.sh" "$OUT/stop.sh" "$OUT/bin/driver"

cat > "$OUT/README.txt" <<EOR
AetherMUD ($NAME, built $(date +%Y-%m-%d))

A post-apocalyptic science-fantasy MUD on the FluffOS driver, for testing on your own computer.

Needs: Linux x86-64 with glibc 2.38 or newer (Ubuntu 24.04, Debian 13, Fedora 39 or newer, Arch).
Every other library the driver uses is in bin/lib. Windows: use WSL2 with Ubuntu 24.04. Mac: not supported yet.

Start
  ./start.sh [port]       (port 4000 if you leave it out)
  The game runs in this terminal; loading takes up to a minute before it accepts connections.

Connect
  telnet localhost 4000   (or any MUD client, such as Mudlet, to localhost port 4000)

First admin
  The first start prints a one-time setup code. Connect, enter the code, then the admin's name, password and email.
  That character is the head admin; the connection closes, and from then on everyone gets the normal login.
  Log in again with that name and password. Other staff: makewiz <name>, then setrole <name> <admin|coding|domain|rp>.

Stop
  ./stop.sh from another terminal (players are saved), or Ctrl+C in the game's terminal.

Where things are
  lib/                 the game (LPC). Player saves go to lib/secure/save/users/, logs to lib/log/.
  lib/log/errors/      a file that fails to load writes its error here.
  bin/driver           FluffOS driver; bin/config.in is the driver configuration template.
EOR

echo "$OUT"
if [ "$MODE" = bundle ]; then
    tar -C "$ROOT/dist" -czf "$OUT.tar.gz" "$NAME"
    echo "$OUT.tar.gz ($(du -h "$OUT.tar.gz" | cut -f1))"
fi
