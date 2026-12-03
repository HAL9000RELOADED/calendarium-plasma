#!/usr/bin/env bash
# Build package/contents/web/ from a Calendarium Firefox extension .xpi.
#
#   tools/import-xpi.sh [path/to/calendarium.xpi]
#
# Without an argument it looks for the extension in the local Firefox profiles.
# The extension files are copied unmodified; only the two HTML entry pages get
# the plasma shim + widget stylesheet injected (see package/contents/web-overlay).
set -euo pipefail
HERE="$(cd "$(dirname "$0")/.." && pwd)"
XPI="${1:-}"
if [[ -z "$XPI" ]]; then
    XPI="$(find "$HOME/.mozilla/firefox" "$HOME/snap/firefox/common/.mozilla/firefox" \
        -name 'calendarium@kami911.firefox.xpi' 2>/dev/null | head -n1 || true)"
fi
[[ -f "$XPI" ]] || { echo "Calendarium .xpi not found; pass its path as argument." >&2; exit 1; }

WEB="$HERE/package/contents/web"
rm -rf "$WEB"
mkdir -p "$WEB"
unzip -q "$XPI" -d "$WEB"
rm -rf "$WEB/META-INF" "$WEB/background.js" "$WEB/popup.html" "$WEB/popup.js" "$WEB/popup.css" "$WEB/newtab.html"
cp "$HERE"/package/contents/web-overlay/* "$WEB/"

inject() {  # $1 = html file, $2 = overlay stylesheet to add after the page's own
    local f="$WEB/$1" tags='<script src="plasma-shim.js"></script>'
    tags+="\\n  <link rel=\"stylesheet\" href=\"$2\">"
    # shim must run before the first module script; css after the page's own stylesheet
    python3 - "$f" "$tags" <<'PY'
import sys, re
path, tags = sys.argv[1], sys.argv[2].replace('\\n', '\n')
html = open(path, encoding='utf-8').read()
html, n = re.subn(r'(</head>)', '  ' + tags + '\n\\1', html, count=1)
if n != 1:
    sys.exit(f"no </head> in {path}")
open(path, 'w', encoding='utf-8').write(html)
PY
}
inject view.html plasma-widget.css
inject options.html plasma-options.css

VER="$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["version"])' "$WEB/manifest.json")"
echo "Imported Calendarium $VER from $XPI"
