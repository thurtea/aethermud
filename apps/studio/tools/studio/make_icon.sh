#!/usr/bin/env bash
# Build step for AetherMUD Studio 1.3.0: rasterize the hand-written SVG icon into a multi-size Windows .ico.
#   make_icon.sh <svg> <ico>
# Called by AetherMUDStudio.Desktop.csproj (target StudioIcon) when the SVG is newer than the .ico.
# Needs ImageMagick 7 (magick) with its SVG reader. Writes only the given .ico.
set -euo pipefail
svg="${1:?svg}"; ico="${2:?ico}"
command -v magick >/dev/null || { echo "make_icon.sh: ImageMagick (magick) is required to build the Studio icon" >&2; exit 2; }
[ -f "$svg" ] || { echo "make_icon.sh: missing $svg" >&2; exit 2; }
mkdir -p "$(dirname "$ico")"
tmp="$ico.tmp.ico"
magick -background none -density 384 "$svg" -define icon:auto-resize=256,128,64,48,32,24,16 "$tmp"
mv -f "$tmp" "$ico"
