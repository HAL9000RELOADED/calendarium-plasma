// Shared base for the config pages (controls: CfgCheck/CfgChoice/CfgNum).
import QtQuick
import org.kde.kcmutils as KCM

KCM.SimpleKCM {
    id: page

    readonly property var langs: [
        { t: i18n("Lingua di sistema"), v: "auto" }, { t: "Italiano", v: "it" }, { t: "English", v: "en" },
        { t: "Deutsch", v: "de" }, { t: "Français", v: "fr" }, { t: "Español", v: "es" }, { t: "Magyar", v: "hu" }
    ]
}
