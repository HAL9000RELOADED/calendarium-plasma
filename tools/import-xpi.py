#!/usr/bin/env python3
"""Generate package/contents/code/gen/ from the Calendarium Firefox extension .xpi.

    tools/import-xpi.py [path/to/calendarium.xpi]

Without an argument the .xpi is looked up in the local Firefox profiles.
The extension's pure calculation modules are reused unmodified, only:
  * renamed .js -> .mjs (QML imports ES modules by extension),
  * modules that touch `fetch`/`browser` get `import { browser, fetch } from "../../host.mjs"`
    prepended (QML's global object is read-only, so these are module-scoped instead).
Data JSON, translations and the WMO weather-code table become plain modules.
"""
import glob, json, os, re, shutil, sys, zipfile

LIBS = ["calendars", "solstice", "folkdays", "holidays", "namedays", "localization",
        "moon", "sun", "zodiac", "i18n", "geocoder"]
HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GEN = os.path.join(HERE, "package", "contents", "code", "gen")


def find_xpi():
    if len(sys.argv) > 1:
        return sys.argv[1]
    # classic profile location, then the XDG one used by newer Firefox builds (e.g. Fedora 44)
    config = os.environ.get("XDG_CONFIG_HOME") or os.path.expanduser("~/.config")
    hits = [hit for base in (os.path.expanduser("~/.mozilla"), os.path.join(config, "mozilla"))
            for hit in glob.glob(os.path.join(base, "firefox/*/extensions/calendarium@kami911.firefox.xpi"))]
    if not hits:
        sys.exit("Calendarium .xpi not found; pass its path as argument.")
    return hits[0]


def js(obj):
    return json.dumps(obj, ensure_ascii=False, separators=(",", ":"))


def main():
    xpi = zipfile.ZipFile(find_xpi())
    read = lambda p: xpi.read(p).decode("utf-8")
    shutil.rmtree(GEN, ignore_errors=True)
    os.makedirs(os.path.join(GEN, "lib"))

    for name in LIBS:
        src = read(f"lib/{name}.js")
        src = re.sub(r'(from\s+"\./[\w-]+)\.js"', r'\1.mjs"', src)
        if re.search(r"\bbrowser\b|\bfetch\(", src):
            src = 'import { browser, fetch } from "../../host.mjs";\n' + src
        with open(os.path.join(GEN, "lib", name + ".mjs"), "w", encoding="utf-8") as f:
            f.write(src)

    data = {p: json.loads(read(p)) for p in xpi.namelist()
            if p.startswith("data/") and p.endswith(".json")}
    messages = {}
    for p in xpi.namelist():
        m = re.fullmatch(r"_locales/(\w+)/messages\.json", p)
        if m:
            # runtime labels only; long keys are option-page sentences
            messages[m.group(1)] = {k: v["message"] for k, v in json.loads(read(p)).items() if len(k) <= 40}

    weather = re.search(r"const WEATHER_CODES = (\{.*?\n\});", read("lib/weather.js"), re.S)
    if not weather:
        sys.exit("WEATHER_CODES table not found in lib/weather.js")

    out = {
        "data.mjs": "export default " + js(data) + ";\n",
        "messages.mjs": "export default " + js(messages) + ";\n",
        "weathercodes.mjs": "export const WEATHER_CODES = " + weather.group(1) + ";\n",
    }
    for fname, text in out.items():
        with open(os.path.join(GEN, fname), "w", encoding="utf-8") as f:
            f.write(text)
    version = json.loads(read("manifest.json"))["version"]
    with open(os.path.join(GEN, "VERSION"), "w") as f:
        f.write(version + "\n")
    print(f"Imported Calendarium {version} -> {os.path.relpath(GEN, HERE)}")


if __name__ == "__main__":
    main()
