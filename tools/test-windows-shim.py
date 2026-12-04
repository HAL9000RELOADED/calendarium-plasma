#!/usr/bin/env python3
"""Smoke test of windows/web-host/host-shim.js on Linux, without Windows.

    tools/test-windows-shim.py [seconds]      (after tools/build-windows.sh)

Serves dist/Calendarium-win/web like the WebView2 virtual host, injects a
fake `chrome.webview` + __CAL_HOST + host-shim.js into the pages (as
Calendarium.exe does), and plays the host's role: the fetch bridge does the
real HTTPS GET with the same allowlist as NetBridge.cs. Headless Firefox
loads newtab.html with Wikipedia + weather enabled; the page posts back its
rendered text, which is printed together with the bridge traffic.
Exit code 0 if the date, a Wikipedia section and the weather all rendered.
"""
import http.server, json, os, shutil, subprocess, sys, tempfile, threading, time
import urllib.parse, urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIST = os.path.join(ROOT, "dist", "Calendarium-win")
WEB = os.path.join(DIST, "web")
ALLOWED = {"api.wikimedia.org", "api.open-meteo.com"}
WAIT = int(sys.argv[1]) if len(sys.argv) > 1 else 25

SEED = {  # what the user would switch on in the settings window
    "show-wikipedia": True, "show-wiki-events": True, "show-wiki-featured": True,
    "wikipedia-lang": "it", "show-weather": True,
}   # location: not seeded, the fake host pushes an IP-based one (as Location.cs does)


def ip_location():
    """Same first IP service and rounding as Location.cs."""
    with urllib.request.urlopen(urllib.request.Request(
            "https://ipinfo.io/json", headers={"User-Agent": "Calendarium-Windows/test"}), timeout=10) as r:
        d = json.load(r)
    lat, lon = (round(float(x), 2) for x in d["loc"].split(","))
    return {"lat": lat, "lon": lon, "label": "%s, %s (da IP)" % (d.get("city", ""), d.get("country", ""))}

result = {}
log = []


def fake_host(lang):
    msgs = {}
    for l in ("en", lang):
        p = os.path.join(WEB, "_locales", l, "messages.json")
        msgs.update(json.load(open(p, encoding="utf-8")))
    seed = "".join(
        f'if(localStorage.getItem("cal.local:{k}")===null)localStorage.setItem("cal.local:{k}",{json.dumps(json.dumps(v))});'
        for k, v in SEED.items())
    return ("<script>" + seed +
            "window.__CAL_HOST={page:'widget',lang:'%s',messages:%s};" % (lang, json.dumps(msgs)) +
            r"""
(function(){
  const ls=[];
  window.chrome={webview:{
    addEventListener:(t,f)=>{ if(t==='message') ls.push(f); },
    postMessage:(s)=>{
      fetch('/__bridge',{method:'POST',body:s}).then(r=>r.text()).then(t=>{
        if(t) ls.forEach(f=>f({data:t}));
      });
    }}};
  // fake host push, 1.5 s after load (Calendarium.exe: after NavigationCompleted)
  setTimeout(()=>fetch('/__location').then(r=>r.text()).then(t=>ls.forEach(f=>f({data:t}))), 1500);
  setTimeout(()=>{
    const box=document.getElementById('calendarium-container');
    fetch('/__dump',{method:'POST',body:JSON.stringify({
      text: box ? box.innerText : '(no container)',
      weather: (document.getElementById('cal-weather-primary')||{}).innerText||'',
      wiki: (document.getElementById('cal-wiki-events')||{}).innerText||'',
      featured: (document.getElementById('cal-wiki-featured')||{}).innerText||'',
      date: (document.getElementById('cal-date')||{}).innerText||'',
      stored: [localStorage.getItem('cal.local:use-manual-location'), localStorage.getItem('cal.local:latitude'),
               localStorage.getItem('cal.local:longitude'), localStorage.getItem('cal.local:location-search')],
      search: getComputedStyle(document.getElementById('cal-search-form')).display})});
  }, %d);
})();
</script><script>%s</script>""" % (WAIT * 1000 - 3000, open(os.path.join(DIST, "host-shim.js"), encoding="utf-8").read()))


def bridge(msg):
    """Same behaviour as NetBridge.GetAsync + WebPage.OnMessage."""
    if msg.get("type") == "locationResult":
        result["locationResult"] = msg
        log.append("msg locationResult applied=%s %s" % (msg.get("applied"), msg.get("reason", "")))
        return ""
    if msg.get("type") != "fetch":
        log.append("msg " + msg.get("type", "?") + ("" if msg.get("type") != "contentHeight" else " %s" % msg.get("px")))
        return ""
    url = msg["url"]
    u = urllib.parse.urlparse(url)
    out = {"type": "fetchResult", "id": msg["id"], "url": url, "status": 0, "body": "", "statusText": "", "contentType": "", "error": ""}
    if u.scheme != "https" or u.hostname not in ALLOWED:
        out["error"] = "host not allowed"
        log.append("REFUSED " + url)
        return json.dumps(out)
    req = urllib.request.Request(url, headers={"User-Agent": "Calendarium-Windows/test",
                                               **{k: v for k, v in msg.get("headers", {}).items() if k.lower() == "api-user-agent"}})
    try:
        with urllib.request.urlopen(req, timeout=20) as r:
            body = r.read().decode("utf-8")
            out.update(status=r.status, body=body, contentType=r.headers.get("content-type", ""))
    except urllib.error.HTTPError as e:
        out.update(status=e.code, body=e.read().decode("utf-8", "replace"))
    except Exception as e:
        out["error"] = str(e)
    log.append("fetch %s -> %s (%d bytes)%s" % (url, out["status"], len(out["body"]), " " + out["error"] if out["error"] else ""))
    return json.dumps(out)


class H(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *a, **k):
        super().__init__(*a, directory=WEB, **k)

    def log_message(self, *a):
        pass

    def do_POST(self):
        body = self.rfile.read(int(self.headers.get("content-length", 0))).decode("utf-8")
        reply = ""
        if self.path == "/__bridge":
            reply = bridge(json.loads(body))
        elif self.path == "/__dump":
            result.update(json.loads(body))
        data = reply.encode("utf-8")
        self.send_response(200)
        self.send_header("content-type", "text/plain; charset=utf-8")
        self.send_header("content-length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        if self.path == "/__location":
            loc = ip_location()
            result["location"] = loc
            data = json.dumps({"type": "setLocation", "id": 1, "expect": None, "force": False, **loc}).encode("utf-8")
            self.send_response(200)
            self.send_header("content-type", "text/plain; charset=utf-8")
            self.send_header("content-length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)
            return
        if self.path.split("?")[0] == "/newtab.html":
            html = open(os.path.join(WEB, "newtab.html"), encoding="utf-8").read()
            html = html.replace("<head>", "<head>" + fake_host("it"), 1)
            data = html.encode("utf-8")
            self.send_response(200)
            self.send_header("content-type", "text/html; charset=utf-8")
            self.send_header("content-length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)
            return
        super().do_GET()

    def guess_type(self, path):
        return "text/javascript" if path.endswith((".js", ".mjs")) else super().guess_type(path)


def main():
    srv = http.server.ThreadingHTTPServer(("127.0.0.1", 0), H)
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    url = "http://127.0.0.1:%d/newtab.html" % srv.server_address[1]
    prof = tempfile.mkdtemp(prefix="calshim-")
    ff = subprocess.Popen(["firefox", "--headless", "--no-remote", "--profile", prof, url],
                          stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        deadline = time.time() + WAIT + 30
        while "text" not in result and time.time() < deadline:
            time.sleep(0.5)
    finally:
        ff.terminate()
        try:
            ff.wait(10)
        except subprocess.TimeoutExpired:
            ff.kill()
        shutil.rmtree(prof, ignore_errors=True)
        srv.shutdown()

    print("── bridge traffic ──")
    print("\n".join(log) or "(none)")
    print("── rendered widget ──")
    print(result.get("text", "(no result: page did not report back)"))
    loc = result.get("location") or {}
    print("── location ──")
    print("pushed:", loc)
    print("stored:", result.get("stored"))
    checks = {
        "location applied": bool((result.get("locationResult") or {}).get("applied")),
        "location stored": result.get("stored", [None])[0] == "true"
                           and result["stored"][1] == json.dumps(loc.get("lat")),
        "weather for that location": any(("latitude=%s&" % loc.get("lat")) in l for l in log),
        "date rendered": bool(result.get("date")),
        "weather rendered": bool(result.get("weather")),
        "wikipedia rendered": bool(result.get("wiki") or result.get("featured")),
        "search form hidden": result.get("search") == "none",
    }
    print("── checks ──")
    for k, v in checks.items():
        print(("OK   " if v else "FAIL ") + k)
    sys.exit(0 if all(checks.values()) else 1)


if __name__ == "__main__":
    main()
