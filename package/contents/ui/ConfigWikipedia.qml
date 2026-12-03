import QtQuick
import org.kde.kirigami as Kirigami

ConfigFields {
    property bool cfg_showWikipedia
    property string cfg_wikiLang
    property bool cfg_wikiEvents
    property bool cfg_wikiBirths
    property bool cfg_wikiDeaths
    property bool cfg_wikiFeatured
    property int cfg_wikiItems
    property int cfg_wikiRotateMinutes

    Kirigami.FormLayout {
        CfgCheck { key: "showWikipedia"; text: i18n("Mostra Wikipedia (richiede Internet)"); Kirigami.FormData.label: i18n("Wikipedia:") }
        CfgChoice { key: "wikiLang"; model: langs; Kirigami.FormData.label: i18n("Lingua:") }
        CfgCheck { key: "wikiEvents"; text: i18n("Eventi di questo giorno"); Kirigami.FormData.label: i18n("Sezioni:") }
        CfgCheck { key: "wikiBirths"; text: i18n("Nati in questo giorno") }
        CfgCheck { key: "wikiDeaths"; text: i18n("Morti in questo giorno") }
        CfgCheck { key: "wikiFeatured"; text: i18n("Articolo del giorno") }
        CfgNum { key: "wikiItems"; from: 1; to: 10; Kirigami.FormData.label: i18n("Voci per sezione:") }
        CfgNum { key: "wikiRotateMinutes"; from: 1; Kirigami.FormData.label: i18n("Ruota ogni (minuti):") }
    }
}
