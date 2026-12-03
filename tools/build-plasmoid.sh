#!/usr/bin/env bash
# Build dist/calendarium-<version>.plasmoid (install: kpackagetool6 -t Plasma/Applet -i <file>).
# Runs tools/import-xpi.py first if package/contents/code/gen is missing.
set -euo pipefail
HERE="$(cd "$(dirname "$0")/.." && pwd)"
[[ -f "$HERE/package/contents/code/gen/data.mjs" ]] || "$HERE/tools/import-xpi.py" "$@"
VER="$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["KPlugin"]["Version"])' "$HERE/package/metadata.json")"
mkdir -p "$HERE/dist"
OUT="$HERE/dist/calendarium-$VER.plasmoid"
rm -f "$OUT"
(cd "$HERE/package" && zip -qr "$OUT" .)
echo "$OUT"
