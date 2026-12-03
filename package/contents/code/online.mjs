// Weather (Open-Meteo) and Wikipedia "on this day" / featured article.
// Same endpoints and fallbacks as Calendarium's weather.js / wikipedia.js,
// rewritten without async/await (not supported by QML's JS engine).
import { fetch } from "./host.mjs";
import { WEATHER_CODES } from "./gen/weathercodes.mjs";

const HOUR = 3600000;
const UA = "Calendarium-Plasma/2.0 (KDE Plasma widget)";
const cache = {};   // url -> { t, v }

function getJSON(url, maxAge) {
    const hit = cache[url];
    if (hit && Date.now() - hit.t < maxAge) return Promise.resolve(hit.v);
    return fetch(url, { headers: { "Api-User-Agent": UA } })
        .then((r) => (r.status === 200 ? r.json() : null))
        .catch(() => null)
        .then((v) => {
            const now = Date.now();
            for (const k in cache) if (now - cache[k].t > 48 * HOUR) delete cache[k];
            if (v) cache[url] = { t: now, v: v };
            return v || (hit ? hit.v : null);   // stale data beats nothing when offline
        });
}

export function weatherInfo(code) {
    return WEATHER_CODES[code] || { emoji: "🌡️", text: "Unknown conditions" };
}

export function weather(lat, lon) {
    return getJSON("https://api.open-meteo.com/v1/forecast?latitude=" + lat +
                   "&longitude=" + lon + "&current_weather=true", HOUR)
        .then((j) => {
            const cw = j && j.current_weather;
            return cw && typeof cw.temperature === "number" ? cw : null;
        });
}

const pad = (n) => (n < 10 ? "0" : "") + n;
const WIKI = "https://api.wikimedia.org/feed/v1/wikipedia/";

function withEnglishFallback(lang, path, hasContent) {
    return getJSON(WIKI + lang + path, 12 * HOUR).then((j) =>
        hasContent(j) || lang === "en" ? j : getJSON(WIKI + "en" + path, 12 * HOUR));
}

export function onThisDay(lang, month, day) {
    return withEnglishFallback(lang, "/onthisday/all/" + pad(month) + "/" + pad(day),
        (j) => !!(j && ((j.events && j.events.length) || (j.births && j.births.length) ||
                        (j.deaths && j.deaths.length))));
}

export function featured(lang, year, month, day) {
    return withEnglishFallback(lang, "/featured/" + year + "/" + pad(month) + "/" + pad(day),
        (j) => !!(j && j.tfa));
}
