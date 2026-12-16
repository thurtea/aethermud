#!/usr/bin/env bash
# Read-only check of the AetherMUD website login. Usage: check_site.sh https://SITE_NAME
# Sends GET requests without a login (first byte only for files) and prints PASS or FAIL per address.
# Exit 0 when everything passes, 1 otherwise. Changes nothing anywhere.
set -u
base="${1:?usage: $0 https://SITE_NAME}"
base="${base%/}"
fails=0

code() { curl -sS -o /dev/null -w '%{http_code}' --max-time 20 -r 0-0 "$1" 2>/dev/null || echo 000; }

expect() { # expect "<codes>" <path> <label>
    local want="$1" path="$2" got
    got="$(code "$base$path")"
    case " $want " in
        *" $got "*) printf 'PASS %s %-55s (%s)\n' "$got" "$path" "$3" ;;
        *) printf 'FAIL %s %-55s (%s; wanted %s)\n' "$got" "$path" "$3" "$want"; fails=$((fails + 1)) ;;
    esac
}

expect "200" "/" "public front page"
expect "200" "/index.html" "public front page"
expect "200 206" "/assets/AetherMUD.jpeg" "front page picture"

body="$(curl -sS --max-time 20 "$base/index.html" 2>/dev/null)"
if printf '%s' "$body" | grep -q 'An adventure is coming soon!' &&
   ! printf '%s' "$body" | grep -qiE 'studio|download|staff|members|\.tar\.gz|\.zip|href="[^"#]*\.html'; then
    echo "PASS     index.html shows only the picture and the coming-soon line"
else
    echo "FAIL     index.html text is not the coming-soon page"; fails=$((fails + 1))
fi

for p in /members/ /members/index.html /members/studio.html /members/play.html /members/roadmap.html \
         /members/downloads.html /members/staff.html /members/building.html /members/main.css \
         /members/downloads/ /members/downloads/SHA256SUMS /members/downloads/aethermud-tester-20261211.tar.gz \
         /members/downloads/studio/ /members/downloads/studio/README.md /members/downloads/studio/SHA256SUMS \
         /members/downloads/studio/AetherMUDStudio-2.0.1-win-x64.zip \
         /members/downloads/studio/AetherMUDStudio-2.0.1-linux-x64.tar.gz; do
    expect "401" "$p" "members only"
done

for p in /chargen.html /roadmap.html /staff.html /studio.html /admin.html /apprentice.html /coding.html \
         /domain.html /qcs.html /roleplay.html /main.css /downloads/ /downloads/SHA256SUMS \
         /downloads/aethermud-tester-20261211.tar.gz /downloads/studio/ /downloads/studio/README.md \
         /downloads/studio/SHA256SUMS /downloads/studio/AetherMUDStudio-2.0.1-win-x64.zip \
         /downloads/studio/AetherMUDStudio-2.0.0-win-x64.zip /assets/ /.htaccess /members/.htaccess; do
    expect "401 403 404" "$p" "old or hidden address"
done

case "$base" in
    https://*)
        plain="http://${base#https://}"
        got="$(code "$plain/members/")"
        case "$got" in
            301|302|307|308|403|000) echo "PASS $got plain HTTP /members/ never asks for the password" ;;
            *) echo "FAIL $got plain HTTP /members/ should redirect to HTTPS or be refused"; fails=$((fails + 1)) ;;
        esac ;;
esac

echo "failures: $fails"
[ "$fails" -eq 0 ]
