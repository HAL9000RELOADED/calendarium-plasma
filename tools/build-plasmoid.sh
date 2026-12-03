#!/usr/bin/env bash
# Build dist/calendarium-<version>.plasmoid (installable with
# `kpackagetool6 -t Plasma/Applet -i <file>` or "Installa da file" in Plasma).
# Runs tools/import-xpi.sh first if package/contents/web is missing.
set -euo pipefail
HERE="$(cd "$(dirname "$0")/.." && pwd)"
[[ -f "$HERE/package/contents/web/view.html" ]] || "$HERE/tools/import-xpi.sh" "$@"
VER="$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["KPlugin"]["Version"])' "$HERE/package/metadata.json")"
mkdir -p "$HERE/dist"
OUT="$HERE/dist/calendarium-$VER.plasmoid"
rm -f "$OUT"
(cd "$HERE/package" && zip -qr "$OUT" . -x 'contents/web-overlay/*')
echo "$OUT"
