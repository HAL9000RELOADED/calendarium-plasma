import org.kde.plasma.configuration

ConfigModel {
    ConfigCategory { name: i18n("Calendario"); icon: "view-calendar-day"; source: "ConfigGeneral.qml" }
    ConfigCategory { name: i18n("Posizione e meteo"); icon: "mark-location"; source: "ConfigLocation.qml" }
    ConfigCategory { name: i18n("Wikipedia"); icon: "internet-services"; source: "ConfigWikipedia.qml" }
}
