/*
 * host-shim.js — stands in for the WebExtension `browser.*` API when the
 * unmodified Calendarium extension pages run inside a WebView2 window of
 * Calendarium.exe (Windows desktop widget).
 *
 * Injected by the host before any page script runs, right after a line
 * setting `window.__CAL_HOST = { page, lang, messages }`.
 *
 *   storage.local  -> localStorage (WebView2 profile in %LOCALAPPDATA%),
 *                     changes relayed through the host to the other window
 *   i18n           -> _locales/<Windows UI language>/messages.json (embedded)
 *   permissions    -> always granted: the user turns Wikipedia on in the
 *                     settings window, that is the consent; the weather is on
 *                     by default here and can be turned off there
 *   fetch          -> requests to the Wikipedia/Open-Meteo APIs go through
 *                     the host (HttpClient: system proxy, no CORS); every
 *                     other request (the extension's own files) is local
 */
(() => {
    "use strict";
    const HOST = window.__CAL_HOST || {};
    const wv = window.chrome && window.chrome.webview;
    const PREFIX = "cal.local:";
    const NET_HOSTS = ["api.wikimedia.org", "api.open-meteo.com"];

    function post(msg) {
        if (wv) wv.postMessage(JSON.stringify(msg));
    }

    // ── storage.local ────────────────────────────────────────────────────
    // Settings live in localStorage (small, synchronous reads). The network
    // caches of lib/wikipedia.js and lib/weather.js ("wiki:*", "weather:*")
    // live in IndexedDB: a day of Wikipedia feeds is ~2.5 MB and Chromium's
    // localStorage quota (~5 MB per origin) would soon be full, breaking the
    // settings writes too.
    const CACHE_KEY = /^(wiki|weather):/;
    const changeListeners = [];

    function readKey(k) {
        const raw = localStorage.getItem(PREFIX + k);
        if (raw === null) return undefined;
        try { return JSON.parse(raw); } catch (_e) { return undefined; }
    }

    // Widget default: weather on (the extension's own default is off). Written
    // only while the setting was never set, so a user's "off" stays off.
    if (localStorage.getItem(PREFIX + "show-weather") === null) {
        localStorage.setItem(PREFIX + "show-weather", "true");
    }

    function allKeys() {
        const out = [];
        for (let i = 0; i < localStorage.length; i++) {
            const k = localStorage.key(i);
            if (k && k.startsWith(PREFIX)) out.push(k.slice(PREFIX.length));
        }
        return out;
    }

    let dbPromise = null;
    function db() {
        if (!dbPromise) {
            dbPromise = new Promise((resolve, reject) => {
                const req = indexedDB.open("calendarium-cache", 1);
                req.onupgradeneeded = () => req.result.createObjectStore("kv");
                req.onsuccess = () => resolve(req.result);
                req.onerror = () => reject(req.error);
            }).catch((e) => { dbPromise = null; throw e; });
        }
        return dbPromise;
    }

    async function idb(mode, fn) {
        const d = await db();
        return new Promise((resolve, reject) => {
            const tx = d.transaction("kv", mode);
            const req = fn(tx.objectStore("kv"));
            tx.oncomplete = () => resolve(req ? req.result : undefined);
            tx.onerror = tx.onabort = () => reject(tx.error);
        });
    }

    async function cacheGet(k) {
        try { return await idb("readonly", (st) => st.get(k)); } catch (e) { console.warn(e); return undefined; }
    }

    async function cacheAll() {
        const out = {};
        try {
            const d = await db();
            await new Promise((resolve, reject) => {
                const tx = d.transaction("kv", "readonly");
                const req = tx.objectStore("kv").openCursor();
                req.onsuccess = () => {
                    const c = req.result;
                    if (c) { out[c.key] = c.value; c.continue(); }
                };
                tx.oncomplete = resolve;
                tx.onerror = tx.onabort = () => reject(tx.error);
            });
        } catch (e) { console.warn(e); }
        return out;
    }

    async function readAny(k) {
        return CACHE_KEY.test(k) ? cacheGet(k) : readKey(k);
    }

    function fireChanged(changes) {
        if (!Object.keys(changes).length) return;
        for (const fn of changeListeners.slice()) {
            try { fn(changes, "local"); } catch (e) { console.error(e); }
        }
    }

    // Only setting changes are reported. newtab.js reloads on *any* change
    // and a reload re-runs the fetches that write the caches: reporting
    // cache writes loops (seen in testing: a 1.7 MB Wikipedia feed fetched
    // over and over).
    function commit(changes) {
        if (!Object.keys(changes).length) return;
        fireChanged(changes);
        post({ type: "storageChanged", changes });
        if ("show-weather" in changes) reportWeather();
    }

    // The host sends the public IP to a geolocation service only while the
    // weather is switched on: tell it the current state of that switch.
    function reportWeather() {
        post({ type: "weather", enabled: readKey("show-weather") === true });
    }

    const local = {
        async get(keys) {
            const out = {};
            if (keys === null || keys === undefined) {
                for (const k of allKeys()) out[k] = readKey(k);
                Object.assign(out, await cacheAll());
            } else if (typeof keys === "string" || Array.isArray(keys)) {
                for (const k of [].concat(keys)) {
                    const v = await readAny(k);
                    if (v !== undefined) out[k] = v;
                }
            } else {
                for (const [k, def] of Object.entries(keys)) {
                    const v = await readAny(k);
                    out[k] = v === undefined ? def : v;
                }
            }
            return out;
        },
        async set(items) {
            const changes = {};
            for (const [k, v] of Object.entries(items || {})) {
                if (CACHE_KEY.test(k)) {
                    await idb("readwrite", (st) => { st.put(v, k); });
                    continue;
                }
                const oldValue = readKey(k);
                localStorage.setItem(PREFIX + k, JSON.stringify(v));
                changes[k] = { oldValue, newValue: v };
            }
            commit(changes);
        },
        async remove(keys) {
            const changes = {};
            for (const k of [].concat(keys || [])) {
                if (CACHE_KEY.test(k)) {
                    try { await idb("readwrite", (st) => { st.delete(k); }); } catch (e) { console.warn(e); }
                    continue;
                }
                const oldValue = readKey(k);
                if (oldValue === undefined) continue;
                localStorage.removeItem(PREFIX + k);
                changes[k] = { oldValue };
            }
            commit(changes);
        },
        async clear() {
            const changes = {};
            for (const k of allKeys()) {
                changes[k] = { oldValue: readKey(k) };
                localStorage.removeItem(PREFIX + k);
            }
            try { await idb("readwrite", (st) => { st.clear(); }); } catch (e) { console.warn(e); }
            commit(changes);
        }
    };

    // ── fetch bridge ─────────────────────────────────────────────────────
    const FETCH_TIMEOUT_MS = 45000;          // host gives up at 20 s; this is a safety net
    const pending = new Map();               // id -> { url, waiters, timer }
    const inflight = new Map();              // url -> same entry
    let seq = Date.now() * 1000;             // ids unique across reloads of the page
    const nativeFetch = window.fetch.bind(window);

    function settle(entry, fn) {
        pending.delete(entry.id);
        if (inflight.get(entry.url) === entry) inflight.delete(entry.url);
        clearTimeout(entry.timer);
        for (const w of entry.waiters) {
            try { fn(w); } catch (e) { try { w.reject(e); } catch (_e) { /* ignore */ } }
        }
    }

    window.fetch = function (input, init) {
        let url;
        try {
            url = new URL(typeof input === "string" ? input : input.url, location.href);
        } catch (_e) {
            return nativeFetch(input, init);
        }
        if (!NET_HOSTS.includes(url.hostname) || !wv) return nativeFetch(input, init);

        const headers = {};
        const h = new Headers((init && init.headers) || (typeof input !== "string" && input.headers) || {});
        h.forEach((v, k) => { headers[k] = v; });
        // Identical requests already on the way share one host round trip.
        let entry = inflight.get(url.href);
        if (!entry) {
            entry = { id: ++seq, url: url.href, waiters: [] };
            entry.timer = setTimeout(() => settle(entry, (w) => w.reject(new TypeError("NetworkError: timeout"))),
                                     FETCH_TIMEOUT_MS);
            inflight.set(entry.url, entry);
            pending.set(entry.id, entry);
            post({ type: "fetch", id: entry.id, url: entry.url, headers });
        }
        return new Promise((resolve, reject) => entry.waiters.push({ resolve, reject }));
    };

    function onFetchResult(m) {
        const entry = pending.get(m.id);
        if (!entry || (m.url && m.url !== entry.url)) return;
        settle(entry, (w) => {
            if (!m.status) {
                w.reject(new TypeError("NetworkError: " + (m.error || "request failed")));
                return;
            }
            const nullBody = m.status === 204 || m.status === 304;   // Response() refuses a body
            w.resolve(new Response(nullBody ? null : (m.body || ""), {
                status: m.status,
                headers: { "content-type": m.contentType || "application/json" }
            }));
        });
    }

    // ── automatic location (host: Windows location service or public IP) ──
    // Writes the extension's own manual-location settings. A location the
    // user entered is never overwritten: `expect` is what the host wrote
    // last time (null the first time); anything else means the user chose
    // it. `force` = the user asked from the tray menu.
    function near(a, b) { return typeof a === "number" && typeof b === "number" && Math.abs(a - b) < 0.0051; }

    async function setLocation(m) {
        let reply = { type: "locationResult", id: m.id, applied: false, reason: "" };
        try {
            const cur = await local.get(["use-manual-location", "latitude", "longitude"]);
            const manual = cur["use-manual-location"] === true;
            const ours = m.expect && manual && near(cur.latitude, m.expect.lat) && near(cur.longitude, m.expect.lon);
            if (!m.force && manual && !ours) {
                reply.reason = "manual";
            } else if (manual && near(cur.latitude, m.lat) && near(cur.longitude, m.lon)) {
                reply.applied = true;          // already there: no reload
                reply.reason = "unchanged";
            } else {
                await local.set({
                    "use-manual-location": true,
                    "latitude": m.lat,
                    "longitude": m.lon,
                    "location-search": m.label || ""
                });
                reply.applied = true;
            }
        } catch (e) {
            reply.reason = String(e);
        }
        post(reply);
    }

    // ── messages from the host ───────────────────────────────────────────
    if (wv) {
        wv.addEventListener("message", (ev) => {
            let m = ev.data;
            if (typeof m === "string") { try { m = JSON.parse(m); } catch (_e) { return; } }
            if (!m || !m.type) return;
            if (m.type === "fetchResult") onFetchResult(m);
            else if (m.type === "setLocation") setLocation(m);
            else if (m.type === "storageChanged") fireChanged(m.changes || {});
        });
    }

    // ── browser.* ────────────────────────────────────────────────────────
    const messages = HOST.messages || {};
    const noopEvent = { addListener() {}, removeListener() {}, hasListener() { return false; } };
    const base = location.origin + "/";

    window.browser = {
        runtime: {
            id: "calendarium-windows",
            getURL: (p) => new URL(String(p).replace(/^\/+/, ""), base).href,
            async sendMessage(msg) {
                // background.js does not exist here: answer the two queries
                // options.js sends, and let the host refresh the widget.
                if (msg && msg.type === "checkWikipediaPermission") return { granted: true };
                if (msg && msg.type === "refreshWikipediaNow") post({ type: "reloadWidget" });
                return undefined;
            },
            openOptionsPage: async () => post({ type: "openOptions" }),
            onMessage: noopEvent,
            onInstalled: noopEvent,
            onStartup: noopEvent
        },
        storage: {
            local,
            onChanged: {
                addListener: (fn) => { changeListeners.push(fn); },
                removeListener: (fn) => {
                    const i = changeListeners.indexOf(fn);
                    if (i >= 0) changeListeners.splice(i, 1);
                },
                hasListener: (fn) => changeListeners.includes(fn)
            }
            // no storage.sync: the extension feature-detects it
        },
        i18n: {
            getMessage: (key) => (messages[key] && messages[key].message) || "",
            getUILanguage: () => HOST.lang || "en"
        },
        permissions: {
            contains: async () => true,
            request: async () => true,
            remove: async () => true
        }
        // no tabs/search/theme/menus: the extension feature-detects them
    };

    // ── page chrome for the desktop widget ──────────────────────────────
    if (HOST.page === "widget") {
        reportWeather();
        const css = `
            #cal-search-form { display: none !important; }
            html, body { overflow: hidden !important; }
            body { user-select: none; cursor: default; }
            ::-webkit-scrollbar { display: none; }`;
        document.addEventListener("DOMContentLoaded", () => {
            const st = document.createElement("style");
            st.textContent = css;
            document.head.appendChild(st);

            // Report the content height so the host can fit the window to it
            const box = document.getElementById("calendarium-container");
            if (box && window.ResizeObserver) {
                let last = 0;
                new ResizeObserver(() => {
                    const h = Math.ceil(box.getBoundingClientRect().height * window.devicePixelRatio);
                    if (h !== last) { last = h; post({ type: "contentHeight", px: h }); }
                }).observe(box);
            }
        });
    }
})();
