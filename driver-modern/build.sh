#!/usr/bin/env bash
# Modern FluffOS build for AetherMUD: FluffOS master at commit 41643da88745cf92a339ea932487786daab0b262 (2026-12-10;
# the owner's zip, deleted after testing 2026-12-11). To rebuild, fetch the same commit and patch it:
#   mkdir -p driver-modern/master-src && cd driver-modern/master-src
#   curl -L -o f.zip https://github.com/fluffos/fluffos/archive/41643da88745cf92a339ea932487786daab0b262.zip
#   unzip -q f.zip && mv fluffos-41643da88745cf92a339ea932487786daab0b262 fluffos-master && rm f.zip
#   patch -p1 -d fluffos-master -i ../../driver-options-master.patch
# Load test (both drivers, every lib file): unshare -rn ... driver-modern/modload_test.py run/ml load (see its header).
# 2026-12-11: M01-M06 PASS, every file 2.9 loads also loads here. Tester bundle: tools/make_bundle.sh.
# driver-options-master.patch gives 2.9 parity: SENSIBLE_MODIFIERS off (static works as in 2.9), status = int,
# ref not reserved, DEFAULT_PRAGMAS 0. Packages match the 2.9 build (local_options). MARCH_NATIVE off.
# Output: driver-modern/build/src/driver. master-src/ and build/ are Git-ignored.
set -euo pipefail
W="$(cd "$(dirname "$0")" && pwd)"
SRC="$W/master-src/fluffos-master"; B="$W/build"
grep -q "AetherMUD 2.9 parity" "$SRC/src/local_options" || { echo "driver-options-master.patch is not applied"; exit 2; }
rm -rf -- "${B:?}"
mkdir -p "$B"
cd "$B"
cmake "$SRC" -DCMAKE_BUILD_TYPE=Release -DMARCH_NATIVE=OFF -DSTATIC=OFF -DUSE_JEMALLOC=ON \
  -DPACKAGE_ASYNC=OFF -DPACKAGE_COMPRESS=OFF -DPACKAGE_CRYPTO=OFF -DPACKAGE_DB=OFF -DPACKAGE_PCRE=OFF \
  -DPACKAGE_SHA1=OFF -DPACKAGE_TRIM=OFF -DPACKAGE_UIDS=OFF -DPACKAGE_EXTERNAL=OFF \
  -DPACKAGE_CONTRIB=ON -DPACKAGE_DEVELOP=ON -DPACKAGE_MATH=ON -DPACKAGE_MATRIX=ON -DPACKAGE_MUDLIB_STATS=ON \
  -DPACKAGE_PARSER=ON -DPACKAGE_SOCKETS=ON 2>&1 | grep -iE "error|warning: manually" | tail -10
make -j"$(nproc)" driver 2>&1 | grep -E ' error|Error [0-9]|Built target driver' | tail -30
sha256sum src/driver
