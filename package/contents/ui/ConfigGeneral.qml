import QtQuick
import QtQuick.Controls as QQC2
import org.kde.kirigami as Kirigami

ConfigFields {
    property bool cfg_showDate
    property string cfg_dateFormat
    property bool cfg_showTime
    property bool cfg_use12h
    property bool cfg_showSeconds
    property bool cfg_showDayOfYear
    property bool cfg_showWeekNumber
    property bool cfg_showMonthProgress
    property bool cfg_showNewYearCountdown
    property bool cfg_showHolidays
    property int cfg_holidayLookahead
    property bool cfg_showPeriodUpcoming
    property int cfg_periodLookahead
    property bool cfg_showTraditional
    property string cfg_traditionalLang
    property bool cfg_showFolkdays
    property bool cfg_showMoon
    property bool cfg_showMoonName
    property bool cfg_showMoonAge
    property bool cfg_showMoonrise
    property bool cfg_showSun
    property bool cfg_showSolstice
    property string cfg_zodiacWestern
    property string cfg_zodiacChinese
    property bool cfg_showNamedays
    property int cfg_namedayLookahead
    property bool cfg_namedayTwoColumns
    property string cfg_dataLang
    property bool cfg_showJulian
    property bool cfg_showHebrew
    property bool cfg_showIslamic
    property bool cfg_showPersian
    property bool cfg_showFrenchRepublican
    property string cfg_themeMode
    property real cfg_fontScale

    readonly property var zodiacModes: [
        { t: i18n("Icona e testo"), v: "icon-and-text" }, { t: i18n("Solo icona"), v: "icon-only" },
        { t: i18n("Solo testo"), v: "text-only" }, { t: i18n("Nascosto"), v: "none" }
    ]

    Kirigami.FormLayout {
        CfgCheck { key: "showDate"; text: i18n("Mostra data"); Kirigami.FormData.label: i18n("Data e ora:") }
        QQC2.ComboBox {
            Kirigami.FormData.label: i18n("Formato data:")
            editable: true
            model: ["%A, %d. %B %Y", "%A %d %B %Y", "%d %B %Y", "%a, %d %b %Y", "%d/%m/%Y", "%Y-%m-%d"]
            editText: cfg_dateFormat
            onEditTextChanged: cfg_dateFormat = editText
        }
        CfgCheck { key: "showTime"; text: i18n("Mostra ora") }
        CfgCheck { key: "use12h"; text: i18n("Formato 12 ore (AM/PM)") }
        CfgCheck { key: "showSeconds"; text: i18n("Mostra secondi") }

        CfgCheck { key: "showDayOfYear"; text: i18n("Giorno dell'anno"); Kirigami.FormData.label: i18n("Evidenziazioni:") }
        CfgCheck { key: "showNewYearCountdown"; text: i18n("Giorni al Capodanno") }
        CfgCheck { key: "showWeekNumber"; text: i18n("Numero settimana ISO") }
        CfgCheck { key: "showMonthProgress"; text: i18n("Avanzamento del mese") }

        CfgChoice { key: "dataLang"; model: langs; Kirigami.FormData.label: i18n("Lingua di festività, onomastici e proverbi:") }
        CfgCheck { key: "showHolidays"; text: i18n("Festività e periodi"); Kirigami.FormData.label: i18n("Festività:") }
        CfgNum { key: "holidayLookahead"; Kirigami.FormData.label: i18n("Prossime festività (giorni):") }
        CfgCheck { key: "showPeriodUpcoming"; text: i18n("Periodi in arrivo") }
        CfgNum { key: "periodLookahead"; to: 365; Kirigami.FormData.label: i18n("Periodi in arrivo (giorni):") }
        CfgCheck { key: "showFolkdays"; text: i18n("Proverbi del giorno") }
        CfgCheck { key: "showTraditional"; text: i18n("Nome tradizionale del mese") }
        CfgChoice {
            key: "traditionalLang"
            Kirigami.FormData.label: i18n("Tradizione:")
            model: [{ t: i18n("Automatica"), v: "auto" }, { t: "English", v: "en" }, { t: "Deutsch", v: "de" }, { t: "Magyar", v: "hu" }]
        }

        CfgCheck { key: "showNamedays"; text: i18n("Onomastici"); Kirigami.FormData.label: i18n("Onomastici:") }
        CfgNum { key: "namedayLookahead"; to: 20; Kirigami.FormData.label: i18n("Giorni successivi:") }
        CfgCheck { key: "namedayTwoColumns"; text: i18n("Su due colonne") }

        CfgCheck { key: "showMoon"; text: i18n("Fase lunare"); Kirigami.FormData.label: i18n("Luna e sole:") }
        CfgCheck { key: "showMoonName"; text: i18n("Nome della fase") }
        CfgCheck { key: "showMoonAge"; text: i18n("Età della luna") }
        CfgCheck { key: "showMoonrise"; text: i18n("Sorgere e tramonto della luna") }
        CfgCheck { key: "showSun"; text: i18n("Alba e tramonto") }
        CfgCheck { key: "showSolstice"; text: i18n("Prossimo solstizio/equinozio") }

        CfgChoice { key: "zodiacWestern"; model: zodiacModes; Kirigami.FormData.label: i18n("Zodiaco occidentale:") }
        CfgChoice { key: "zodiacChinese"; model: zodiacModes; Kirigami.FormData.label: i18n("Zodiaco cinese:") }

        CfgCheck { key: "showJulian"; text: i18n("Giuliano"); Kirigami.FormData.label: i18n("Calendari alternativi:") }
        CfgCheck { key: "showHebrew"; text: i18n("Ebraico") }
        CfgCheck { key: "showIslamic"; text: i18n("Islamico") }
        CfgCheck { key: "showPersian"; text: i18n("Persiano") }
        CfgCheck { key: "showFrenchRepublican"; text: i18n("Repubblicano francese") }

        CfgChoice {
            key: "themeMode"
            Kirigami.FormData.label: i18n("Colori:")
            model: [{ t: i18n("Segui il tema"), v: "auto" }, { t: i18n("Chiari (testo scuro)"), v: "light" }, { t: i18n("Scuri (testo chiaro)"), v: "dark" }]
        }
        QQC2.SpinBox {
            Kirigami.FormData.label: i18n("Dimensione testo (%):")
            from: 50; to: 250; stepSize: 10
            value: Math.round(cfg_fontScale * 100)
            onValueModified: cfg_fontScale = value / 100
        }
    }
}
