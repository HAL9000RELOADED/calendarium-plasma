// Headless preview of the widget's text, for development:
//   QT_QPA_PLATFORM=offscreen qml tools/preview.qml
import QtQuick
import "../package/contents/code/model.mjs" as Model
import "../package/contents/code/online.mjs" as Online

QtObject {
    property var cfg: ({
        showDate: true, dateFormat: "%A, %d. %B %Y", showTime: true, use12h: false, showSeconds: false,
        showDayOfYear: true, showWeekNumber: true, showMonthProgress: true, showNewYearCountdown: true,
        showTraditional: true, traditionalLang: "auto", showFolkdays: true, showHolidays: true,
        holidayLookahead: 10, showPeriodUpcoming: true, periodLookahead: 30,
        showMoon: true, showMoonName: true, showMoonAge: true, showMoonrise: true, showSun: true,
        showSolstice: true, zodiacWestern: "icon-and-text", zodiacChinese: "icon-and-text",
        showNamedays: true, namedayLookahead: 4, namedayTwoColumns: true, dataLang: "auto",
        showJulian: true, showHebrew: true, showIslamic: true, showPersian: true, showFrenchRepublican: true,
        latitude: 47.4979, longitude: 19.0402, showWeather: true,
        showWikipedia: true, wikiLang: "auto", wikiEvents: true, wikiBirths: true, wikiDeaths: true,
        wikiFeatured: true, wikiItems: 2, wikiRotateMinutes: 5
    })
    function dump(net, data) {
        for (const l of Model.build(cfg, new Date(), data, net))
            console.log(l.size.padEnd(6), l.cols.map((c) => c.map((s) => s[1]).join("")).join("  |  "));
    }
    Component.onCompleted: Model.loadData(cfg).then((data) => {
        const now = new Date(), lang = Model.lang(cfg.wikiLang, "en");
        Promise.all([Online.weather(cfg.latitude, cfg.longitude),
                     Online.onThisDay(lang, now.getMonth() + 1, now.getDate()),
                     Online.featured(lang, now.getFullYear(), now.getMonth() + 1, now.getDate())])
            .then((r) => { dump({ weather: r[0], wiki: r[1], featured: r[2], step: 0 }, data); Qt.quit(); });
    })
}
