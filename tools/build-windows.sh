#!/usr/bin/env bash
# Build the Windows desktop widget: dist/Calendarium-win/ + dist/Calendarium-win-<ver>.zip
#
#   tools/build-windows.sh [path/to/calendarium.xpi]
#
# Needs: dotnet SDK (8+), python3 with Pillow (exe icon), unzip, zip.
# Output folder layout (copy it anywhere on the Windows PC, run Calendarium.exe):
#   Calendarium.exe (+ .config, WebView2 DLLs, runtimes\)   host, .NET Framework 4.8
#   host-shim.js                                            browser.* stand-in
#   web\                                                    extension files, unmodified
set -euo pipefail
HERE="$(cd "$(dirname "$0")/.." && pwd)"
SRC="$HERE/windows/src"
OUT="$HERE/dist/Calendarium-win"

XPI="${1:-}"
if [[ -z "$XPI" ]]; then
    # classic profile location, then the XDG one used by newer Firefox builds (e.g. Fedora 44)
    for f in ~/.mozilla/firefox/*/extensions/calendarium@kami911.firefox.xpi \
             "${XDG_CONFIG_HOME:-$HOME/.config}"/mozilla/firefox/*/extensions/calendarium@kami911.firefox.xpi; do
        [[ -f "$f" ]] && { XPI="$f"; break; }
    done
fi
[[ -f "$XPI" ]] || { echo "Calendarium .xpi not found; pass its path as argument." >&2; exit 1; }

rm -rf "$OUT"
mkdir -p "$OUT/web"
unzip -q "$XPI" -d "$OUT/web"
rm -rf "$OUT/web/META-INF"
XPI_VER="$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["version"])' "$OUT/web/manifest.json")"

# Exe icon from the extension's icon (generated, not kept in the repo)
python3 - "$OUT/web/icons/icon.png" "$SRC/icon.ico" <<'EOF'
import sys
from PIL import Image
Image.open(sys.argv[1]).convert("RGBA").save(
    sys.argv[2], sizes=[(s, s) for s in (16, 20, 24, 32, 40, 48, 64, 128, 256)])
EOF

dotnet build "$SRC/Calendarium.csproj" -c Release -nologo -v quiet -o "$SRC/bin/out" >/dev/null
BIN="$SRC/bin/out"
cp "$BIN/Calendarium.exe" "$BIN/Calendarium.exe.config" \
   "$BIN/Microsoft.Web.WebView2.Core.dll" "$BIN/Microsoft.Web.WebView2.WinForms.dll" "$OUT/"
cp -r "$BIN/runtimes" "$OUT/"
cp "$HERE/windows/web-host/host-shim.js" "$OUT/"
cp "$HERE/windows/LEGGIMI.txt" "$OUT/"
APP_VER="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$SRC/Calendarium.csproj")"
printf 'Calendarium for Windows %s (extension %s)\n' "$APP_VER" "$XPI_VER" > "$OUT/VERSION.txt"

ZIP="$HERE/dist/Calendarium-win-$APP_VER.zip"
rm -f "$ZIP"
(cd "$HERE/dist" && zip -qr "$ZIP" Calendarium-win)
echo "$OUT"
echo "$ZIP"
