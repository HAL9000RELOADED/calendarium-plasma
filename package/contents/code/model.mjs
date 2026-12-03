// Builds the widget's lines from the reused Calendarium calculation modules.
// Mirrors lib/render.js's render<Section> functions, but returns data
// instead of touching a DOM: [{ size, cols: [[[role, text], ...], ...] }, ...]
import { Moon } from "./gen/lib/moon.mjs";
import { Sun } from "./gen/lib/sun.mjs";
import { Zodiac } from "./gen/lib/zodiac.mjs";
import { Solstice } from "./gen/lib/solstice.mjs";
import { Calendars } from "./gen/lib/calendars.mjs";
import { Localization } from "./gen/lib/localization.mjs";
import { Namedays } from "./gen/lib/namedays.mjs";
import { Folkdays } from "./gen/lib/folkdays.mjs";
import { Holidays } from "./gen/lib/holidays.mjs";
import { _ } from "./gen/lib/i18n.mjs";
import { setLang } from "./host.mjs";
import { weatherInfo } from "./online.mjs";

const LANGS = ["hu", "de", "en", "fr", "es", "it"];
const SYS = Qt.locale().name.slice(0, 2);
setLang(SYS);

export function lang(value, fallback, supported) {
    if (value && value !== "auto") return value;
    return (supported || LANGS).indexOf(SYS) !== -1 ? SYS : fallback;
}

export function loadData(cfg) {
    return Promise.all([
        Namedays.loadData("data/namedays", lang(cfg.dataLang, "en")),
        Folkdays.loadData("data/folkdays", lang(cfg.dataLang, "hu")),
        Holidays.loadData("data/holidays", lang(cfg.dataLang, "hu"))
    ]).then((r) => ({ namedays: r[0], folkdays: r[1], holidays: r[2] }));
}

const pad = (n, w) => String(n).padStart(w || 2, "0");

export function strftime(d, fmt) {
    const loc = Qt.locale(), h = d.getHours(), Y = d.getFullYear();
    const doy = Math.floor((Date.UTC(Y, d.getMonth(), d.getDate()) - Date.UTC(Y, 0, 1)) / 864e5) + 1;
    const map = {
        "%A": loc.dayName(d.getDay(), 0), "%a": loc.dayName(d.getDay(), 1),
        "%B": loc.monthName(d.getMonth(), 0), "%b": loc.monthName(d.getMonth(), 1),
        "%Y": String(Y), "%y": pad(Y % 100), "%m": pad(d.getMonth() + 1), "%d": pad(d.getDate()),
        "%j": pad(doy, 3), "%H": pad(h), "%I": pad(h % 12 || 12), "%M": pad(d.getMinutes()),
        "%S": pad(d.getSeconds()), "%p": h < 12 ? "AM" : "PM", "%%": "%"
    };
    return fmt.replace(/%[A-Za-z%]/g, (t) => (t in map ? map[t] : t));
}

export function timeText(cfg, now) {
    return strftime(now, (cfg.use12h ? "%I:%M" : "%H:%M") + (cfg.showSeconds ? ":%S" : "") + (cfg.use12h ? " %p" : ""));
}

function isoWeek(date) {
    const d = new Date(Date.UTC(date.getFullYear(), date.getMonth(), date.getDate()));
    d.setUTCDate(d.getUTCDate() + 4 - (d.getUTCDay() || 7));
    return Math.ceil(((d - Date.UTC(d.getUTCFullYear(), 0, 1)) / 864e5 + 1) / 7);
}

const md = (d) => (d.getMonth() + 1) + "/" + d.getDate();

function sunStr(s, key) {
    return s.polarDay ? _("Polar day") : s.polarNight ? _("Polar night") : (s[key] || _("No data"));
}

function namedayLabel(entry, i) {
    if (!entry || !entry.names || !entry.names.length) return "";
    const prefix = i === 0 ? _("Name days") : i === 1 ? _("Tomorrow") : entry.date ? md(entry.date) : "";
    return (prefix ? prefix + ": " : "") + entry.names.join(", ");
}

function rotateSlice(arr, step, n) {
    const out = [];
    for (let i = 0; arr && arr.length && i < Math.min(n, arr.length); i++)
        out.push(arr[(step * n + i) % arr.length]);
    return out;
}

/** cfg: Plasmoid.configuration · data: loadData() result · net: { weather, wiki, featured, step } */
export function build(cfg, now, data, net) {
    const L = [];
    const add = (size, ...segs) => {
        segs = segs.filter((s) => s && s[1]);
        if (segs.length) L.push({ size: size, cols: [segs] });
    };
    const Y = now.getFullYear(), today = Date.UTC(Y, now.getMonth(), now.getDate());

    if (cfg.showDate) add("date", ["date", strftime(now, cfg.dateFormat || "%A, %d. %B %Y")]);
    if (cfg.showTime) add("time", ["time", timeText(cfg, now)]);

    const dayOfYear = Math.floor((today - Date.UTC(Y, 0, 1)) / 864e5) + 1;
    const daysInYear = (Y % 4 === 0 && (Y % 100 !== 0 || Y % 400 === 0)) ? 366 : 365;
    const toNewYear = Math.round((Date.UTC(Y + 1, 0, 1) - today) / 864e5);
    add("normal",
        cfg.showDayOfYear && ["progress", _("Day %d of %d", dayOfYear, daysInYear)],
        cfg.showNewYearCountdown && ["newyear", (cfg.showDayOfYear ? " · " : "") + toNewYear + " " + _("days until New Year")]);
    const daysInMonth = new Date(Y, now.getMonth() + 1, 0).getDate();
    add("normal",
        cfg.showWeekNumber && ["progress", _("Week %d", isoWeek(now))],
        cfg.showMonthProgress && ["progress", (cfg.showWeekNumber ? " · " : "") + Qt.locale().standaloneMonthName(now.getMonth(), 0) +
                                              " · " + now.getDate() + "/" + daysInMonth + " " + _("days")]);

    if (cfg.showTraditional)
        add("small", ["traditional", Localization.getTraditionalMonthName(lang(cfg.traditionalLang, "en", ["hu", "de", "en"]), now.getMonth())]);
    if (cfg.showFolkdays) add("small", ["folkday", Folkdays.getSaying(data.folkdays, now)]);

    // Holidays, weekend, liturgical/seasonal periods
    const hd = data.holidays, weekend = now.getDay() === 0 || now.getDay() === 6;
    const holiday = cfg.showHolidays ? Holidays.getHolidayForDate(hd, now) : null;
    if (holiday || weekend) {
        const parts = [];
        if (holiday) parts.push((holiday.public ? "★ " : "") + holiday.name);
        if (holiday && holiday.public) parts.push(_("public holiday"));
        if (weekend) parts.push(_("weekend"));
        add("small", [holiday && holiday.public ? "holidayPublic" : "holiday", parts.join(" · ")]);
    }
    if (cfg.showHolidays) {
        if (cfg.holidayLookahead > 0) {
            const tomorrow = new Date(now); tomorrow.setDate(now.getDate() + 1);
            for (const h of Holidays.getHolidaysRange(hd, tomorrow, cfg.holidayLookahead - 1))
                add("small", ["holidayUpcoming", md(h.date) + ": " + (h.public ? "★ " : "") + h.name]);
        }
        for (const p of Holidays.getPeriodsForDate(hd, now))
            add("small", ["period", "📅 " + p.name + " · " + p.daysLeft + " " + _("days left")]);
        if (cfg.showPeriodUpcoming)
            for (const p of Holidays.getUpcomingPeriods(hd, now, cfg.periodLookahead || 30))
                add("small", ["periodUpcoming", "▶ " + p.name + " · " + p.daysUntil + " " + _("days")]);
    }

    if (cfg.showMoon) {
        const m = Moon.getMoonPhase(now);
        add("normal", ["moon", m.phaseSymbol + (cfg.showMoonName ? " " + _(m.phaseName) : "")],
            cfg.showMoonAge && ["moonAge", " · " + m.age.toFixed(1) + " " + _("days")]);
    }
    if (cfg.showMoonrise) {
        const mt = Sun.getMoonTimes(now, cfg.latitude, cfg.longitude);
        add("normal", ["moon", "☾↑ " + (mt.moonrise || _("No data")) + "\u2003☾↓ " + (mt.moonset || _("No data"))]);
    }
    if (cfg.showSun) {
        const s = Sun.getSunTimes(now, cfg.latitude, cfg.longitude);
        add("normal", ["sun", "☀ " + sunStr(s, "sunrise") + "\u2003☽ " + sunStr(s, "sunset")]);
    }
    if (cfg.showWeather && net.weather !== undefined) {
        const w = net.weather;
        add("normal", ["sun", w ? weatherInfo(w.weathercode).emoji + " " + _(weatherInfo(w.weathercode).text) +
                              " · " + Math.round(w.temperature) + "°C" : _("No data")]);
    }

    const zodiac = (mode, symbol, text, role) => mode === "none" ? null :
        [role, (mode !== "text-only" ? symbol : "") + (mode === "icon-and-text" ? " " : "") + (mode !== "icon-only" ? text : "")];
    const wz = Zodiac.getWesternZodiac(now);
    const cz = Zodiac.getChineseZodiac(Y, now.getMonth() + 1, now.getDate());
    add("normal", zodiac(cfg.zodiacWestern, wz.symbol, _(wz.name), "zodiacWestern"),
        zodiac(cfg.zodiacChinese, "   " + cz.symbol, _(cz.elementKey) + " " + _(cz.animalKey), "zodiacChinese"));

    if (cfg.showSolstice) {
        const ev = Solstice.getNext(now);
        if (ev) add("small", ["solstice", "☀ " + _(ev.nameKey) + (ev.daysUntil ? " · " + ev.daysUntil + " " + _("days") : "")]);
    }

    if (cfg.showNamedays) {
        const n = cfg.namedayLookahead || 0;
        const range = Namedays.getNamedaysRange(data.namedays, now, n);
        add("normal", ["nameday", namedayLabel(range[0], 0)]);
        const step = cfg.namedayTwoColumns ? 2 : 1;
        for (let i = 1; i <= n; i += step) {
            const cols = [[["namedaySub", namedayLabel(range[i], i)]]];
            if (step === 2) cols.push([["namedaySub", i + 1 <= n ? namedayLabel(range[i + 1], i + 1) : ""]]);
            L.push({ size: "small", cols: cols });
        }
    }

    if (cfg.showWikipedia && net.wiki) {
        const n = Math.max(1, cfg.wikiItems || 3);
        const step = Math.floor(net.step / Math.max(1, cfg.wikiRotateMinutes || 5));
        const entry = (e) => (e.year ? e.year + ": " : "") + (e.pages && e.pages[0] ? e.pages[0].normalizedtitle : e.text || "");
        for (const [key, on, header] of [["events", cfg.wikiEvents, "Events on this day"],
                                         ["births", cfg.wikiBirths, "Births on this day"],
                                         ["deaths", cfg.wikiDeaths, "Deaths on this day"]]) {
            const items = on ? rotateSlice(net.wiki[key], step, n) : [];
            if (!items.length) continue;
            add("small", ["wikiHeader", _(header)]);
            for (const e of items) add("small", ["wiki", entry(e)]);
        }
    }
    if (cfg.showWikipedia && cfg.wikiFeatured && net.featured && net.featured.tfa) {
        const t = net.featured.tfa, ex = t.extract || "", dot = ex.indexOf(". ");
        add("small", ["wikiHeader", _("Article of the day")]);
        add("small", ["wikiFeatured", (t.normalizedtitle || t.title || "") + (ex ? ": " + (dot > 0 ? ex.slice(0, dot + 1) : ex) : "")]);
    }

    const ymd = [Y, now.getMonth() + 1, now.getDate()];
    for (const [on, label, fn] of [[cfg.showJulian, "Julian date", "formatJulian"],
                                   [cfg.showHebrew, "Hebrew date", "formatHebrew"],
                                   [cfg.showIslamic, "Islamic date", "formatIslamic"],
                                   [cfg.showPersian, "Persian date", "formatPersian"],
                                   [cfg.showFrenchRepublican, "French Republican date", "formatFrenchRepublican"]])
        if (on) add("small", ["altcal", _(label) + ": " + Calendars[fn](...ymd)]);
    return L;
}
