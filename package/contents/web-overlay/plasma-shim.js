/*
 * plasma-shim.js — minimal WebExtension API emulation so the unmodified
 * Calendarium Firefox extension pages (view.html, options.html) run inside a
 * Plasma 6 plasmoid's QtWebEngine view, loaded from file://.
 *
 * Loaded as a classic (non-module) script BEFORE the extension's own module
 * scripts, so `browser` exists by the time they evaluate.
 *
 * Emulated:
 *   storage.local / storage.sync  → window.localStorage (persistent WebEngine profile)
 *   storage.onChanged             → same-page writes + cross-page "storage" events
 *   runtime.getURL / id / sendMessage
 *   permissions.contains/request  → always granted (no extension permission model here)
 *   i18n.getMessage               → _locales/<lang>/messages.json loaded synchronously
 *   search.get / search.search    → opens a web search in the system browser
 *   fetch(file://...)             → XHR (Chromium's fetch() refuses the file: scheme)
 */
(function () {
    "use strict";

    var ROOT = new URL(".", document.baseURI).href;   // .../contents/web/
    var LANGS = ["it", "en", "de", "es", "fr", "hu"];

    // ── fetch() for local files ────────────────────────────────────────────
    var nativeFetch = window.fetch.bind(window);
    window.fetch = function (input, init) {
        var url = (typeof input === "string") ? input : (input && input.url) || String(input);
        var abs;
        try { abs = new URL(url, document.baseURI); } catch (_e) { return nativeFetch(input, init); }
        if (abs.protocol !== "file:") return nativeFetch(input, init);
        return new Promise(function (resolve, reject) {
            var xhr = new XMLHttpRequest();
            xhr.open("GET", abs.href, true);
            xhr.onload = function () {
                // file:// XHR reports status 0 on success
                var ok = xhr.status === 0 || (xhr.status >= 200 && xhr.status < 300);
                resolve(new Response(xhr.responseText, {
                    status: ok ? 200 : xhr.status,
                    headers: { "Content-Type": abs.pathname.endsWith(".json") ? "application/json" : "text/plain" }
                }));
            };
            xhr.onerror = function () { reject(new TypeError("Failed to load " + abs.href)); };
            xhr.send();
        });
    };

    function readFileSync(rel) {
        try {
            var xhr = new XMLHttpRequest();
            xhr.open("GET", new URL(rel, ROOT).href, false);
            xhr.send();
            return xhr.responseText || null;
        } catch (_e) { return null; }
    }

    // ── i18n ───────────────────────────────────────────────────────────────
    var uiLang = (navigator.language || "en").slice(0, 2).toLowerCase();
    if (LANGS.indexOf(uiLang) === -1) uiLang = "en";
    var messages = {};
    [uiLang, "en"].forEach(function (lang) {
        if (Object.keys(messages).length) return;
        var txt = readFileSync("_locales/" + lang + "/messages.json");
        if (txt) { try { messages = JSON.parse(txt); } catch (_e) { /* ignore */ } }
    });
    document.documentElement.lang = uiLang;

    // ── storage ────────────────────────────────────────────────────────────
    var listeners = [];

    function makeArea(areaName) {
        var prefix = "calendarium." + areaName + ".";
        function readAll() {
            var out = {};
            for (var i = 0; i < localStorage.length; i++) {
                var k = localStorage.key(i);
                if (k && k.indexOf(prefix) === 0) {
                    try { out[k.slice(prefix.length)] = JSON.parse(localStorage.getItem(k)); } catch (_e) { /* skip */ }
                }
            }
            return out;
        }
        function read(key) {
            var raw = localStorage.getItem(prefix + key);
            if (raw === null) return undefined;
            try { return JSON.parse(raw); } catch (_e) { return undefined; }
        }
        function fire(changes) {
            if (!Object.keys(changes).length) return;
            setTimeout(function () {
                listeners.slice().forEach(function (fn) { try { fn(changes, areaName); } catch (e) { console.error(e); } });
            }, 0);
        }
        return {
            get: function (keys) {
                var all = readAll();
                if (keys === null || keys === undefined) return Promise.resolve(all);
                var res = {};
                if (typeof keys === "string") keys = [keys];
                if (Array.isArray(keys)) {
                    keys.forEach(function (k) { if (k in all) res[k] = all[k]; });
                } else if (typeof keys === "object") {
                    Object.keys(keys).forEach(function (k) { res[k] = (k in all) ? all[k] : keys[k]; });
                }
                return Promise.resolve(res);
            },
            set: function (items) {
                var changes = {};
                Object.keys(items || {}).forEach(function (k) {
                    var oldValue = read(k);
                    var json = JSON.stringify(items[k]);
                    if (json === undefined) return;
                    localStorage.setItem(prefix + k, json);
                    changes[k] = { oldValue: oldValue, newValue: items[k] };
                });
                fire(changes);
                return Promise.resolve();
            },
            remove: function (keys) {
                if (typeof keys === "string") keys = [keys];
                var changes = {};
                (keys || []).forEach(function (k) {
                    var oldValue = read(k);
                    if (oldValue === undefined) return;
                    localStorage.removeItem(prefix + k);
                    changes[k] = { oldValue: oldValue };
                });
                fire(changes);
                return Promise.resolve();
            },
            clear: function () {
                var all = readAll(), changes = {};
                Object.keys(all).forEach(function (k) {
                    localStorage.removeItem(prefix + k);
                    changes[k] = { oldValue: all[k] };
                });
                fire(changes);
                return Promise.resolve();
            }
        };
    }

    // Writes made by another page (e.g. the options window) arrive here.
    window.addEventListener("storage", function (ev) {
        if (!ev.key || ev.key.indexOf("calendarium.") !== 0) return;
        var rest = ev.key.slice("calendarium.".length);
        var dot = rest.indexOf(".");
        if (dot < 0) return;
        var area = rest.slice(0, dot), key = rest.slice(dot + 1), changes = {};
        function parse(v) { try { return v === null ? undefined : JSON.parse(v); } catch (_e) { return undefined; } }
        changes[key] = { oldValue: parse(ev.oldValue), newValue: parse(ev.newValue) };
        listeners.slice().forEach(function (fn) { try { fn(changes, area); } catch (e) { console.error(e); } });
    });

    function noopEvent() {
        return { addListener: function () {}, removeListener: function () {}, hasListener: function () { return false; } };
    }

    function openExternal(url) {
        // main.qml intercepts window.open() and hands the URL to the desktop browser.
        window.open(url, "_blank");
    }

    window.browser = {
        runtime: {
            id: "calendarium-plasma",
            getURL: function (path) { return new URL(String(path).replace(/^\//, ""), ROOT).href; },
            sendMessage: function (msg) {
                if (msg && msg.type === "checkWikipediaPermission") return Promise.resolve({ granted: true });
                return Promise.resolve({ ok: true });
            },
            getManifest: function () { return { version: "plasma" }; },
            openOptionsPage: function () { location.href = new URL("options.html", ROOT).href; return Promise.resolve(); },
            onMessage: noopEvent(),
            onInstalled: noopEvent(),
            onStartup: noopEvent()
        },
        storage: {
            local: makeArea("local"),
            sync: makeArea("sync"),
            onChanged: {
                addListener: function (fn) { listeners.push(fn); },
                removeListener: function (fn) { listeners = listeners.filter(function (f) { return f !== fn; }); },
                hasListener: function (fn) { return listeners.indexOf(fn) !== -1; }
            }
        },
        permissions: {
            contains: function () { return Promise.resolve(true); },
            request: function () { return Promise.resolve(true); },
            remove: function () { return Promise.resolve(true); }
        },
        i18n: {
            getMessage: function (key) {
                var m = messages[key];
                return m && m.message ? m.message : "";
            },
            getUILanguage: function () { return uiLang; }
        },
        search: {
            get: function () {
                return Promise.resolve([{ name: "DuckDuckGo", isDefault: true }]);
            },
            search: function (opts) {
                var q = encodeURIComponent((opts && opts.query) || "");
                openExternal("https://duckduckgo.com/?q=" + q);
                return Promise.resolve();
            }
        }
    };
    window.chrome = window.browser;
})();
