import QtQuick
import QtQuick.Controls as QQC2
import QtQuick.Layouts
import org.kde.kirigami as Kirigami
import "../code/gen/lib/geocoder.mjs" as G

ConfigFields {
    id: page
    property string cfg_locationName
    property real cfg_latitude
    property real cfg_longitude
    property bool cfg_showWeather
    property var results: []

    Component.onCompleted: G.Geocoder.init()

    Kirigami.FormLayout {
        QQC2.TextField {
            Kirigami.FormData.label: i18n("Cerca città:")
            placeholderText: i18n("es. Roma, Milano, Paris…")
            onTextEdited: page.results = G.Geocoder.search(text)
        }
        Repeater {
            model: page.results
            delegate: QQC2.Button {
                required property var modelData
                text: modelData.name + " (" + modelData.country + ")"
                flat: true
                onClicked: {
                    page.cfg_locationName = modelData.name;
                    page.cfg_latitude = modelData.lat;
                    page.cfg_longitude = modelData.lon;
                    page.results = [];
                }
            }
        }
        QQC2.TextField {
            Kirigami.FormData.label: i18n("Località:")
            text: cfg_locationName
            onTextEdited: cfg_locationName = text
        }
        QQC2.TextField {
            Kirigami.FormData.label: i18n("Latitudine (N +):")
            text: cfg_latitude
            validator: DoubleValidator { bottom: -90; top: 90; locale: "C" }
            onTextEdited: if (acceptableInput) cfg_latitude = Number(text)
        }
        QQC2.TextField {
            Kirigami.FormData.label: i18n("Longitudine (E +):")
            text: cfg_longitude
            validator: DoubleValidator { bottom: -180; top: 180; locale: "C" }
            onTextEdited: if (acceptableInput) cfg_longitude = Number(text)
        }
        QQC2.Label {
            text: i18n("La ricerca copre le principali città del mondo; per altre località inserisci le coordinate.")
            font: Kirigami.Theme.smallFont
            wrapMode: Text.Wrap
            Layout.maximumWidth: Kirigami.Units.gridUnit * 20
        }
        CfgCheck { key: "showWeather"; text: i18n("Mostra meteo (Open-Meteo, richiede Internet)"); Kirigami.FormData.label: i18n("Meteo:") }
    }
}
