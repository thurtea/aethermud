#!/usr/bin/env bash
# Studio library browser, Fedora side (library-20261129). Read only: roots, list <path>, show <path>. See library.py.
set -euo pipefail
exec python3 -I "$(cd "$(dirname "$0")" && pwd)/library.py" "$@"
