/*
 * Calendarium for Plasma 6 — hosts the unmodified Calendarium extension
 * pages (contents/web) in a QtWebEngine view. See plasma-shim.js for the
 * WebExtension API emulation.
 *
 * The settings page (options.html) is shown inside the widget itself:
 * the ⚙ button swaps the page, "← Calendario" swaps back. Both pages live
 * in the same persistent profile, so settings saved there (localStorage =
 * browser.storage) are read when the calendar page loads again.
 */
import QtQuick
import QtQuick.Layouts
import QtQuick.Controls as QQC2
import QtWebEngine
import org.kde.plasma.plasmoid
import org.kde.plasma.core as PlasmaCore
import org.kde.plasma.components as PlasmaComponents
import org.kde.kirigami as Kirigami

PlasmoidItem {
    id: root

    preferredRepresentation: fullRepresentation
    Plasmoid.backgroundHints: PlasmaCore.Types.NoBackground | PlasmaCore.Types.ConfigurableBackground

    readonly property url viewUrl: Qt.resolvedUrl("../web/view.html")
    readonly property url optionsUrl: Qt.resolvedUrl("../web/options.html")
    property bool showingOptions: false

    WebEngineProfile {
        id: calProfile
        storageName: "calendarium"
        offTheRecord: false
        httpCacheType: WebEngineProfile.DiskHttpCache
        persistentCookiesPolicy: WebEngineProfile.NoPersistentCookies
    }

    function openExternal(url) {
        const s = url.toString();
        if (s.startsWith("http://") || s.startsWith("https://"))
            Qt.openUrlExternally(url);
    }

    Plasmoid.contextualActions: [
        PlasmaCore.Action {
            text: root.showingOptions ? i18n("Torna al calendario") : i18n("Impostazioni Calendarium…")
            icon.name: root.showingOptions ? "go-previous" : "configure"
            onTriggered: root.showingOptions = !root.showingOptions
        },
        PlasmaCore.Action {
            text: i18n("Ricarica")
            icon.name: "view-refresh"
            onTriggered: root.fullRepresentationItem.reload()
        }
    ]

    fullRepresentation: Item {
        id: full
        Layout.minimumWidth: Kirigami.Units.gridUnit * 12
        Layout.minimumHeight: Kirigami.Units.gridUnit * 12
        Layout.preferredWidth: Kirigami.Units.gridUnit * 24
        Layout.preferredHeight: Kirigami.Units.gridUnit * 34

        function reload() { view.reload(); }

        WebEngineView {
            id: view
            anchors.fill: parent
            profile: calProfile
            url: root.showingOptions ? root.optionsUrl : root.viewUrl
            backgroundColor: root.showingOptions ? Kirigami.Theme.backgroundColor : "transparent"
            settings.localContentCanAccessFileUrls: true
            settings.localContentCanAccessRemoteUrls: true
            settings.javascriptCanOpenWindows: true
            settings.showScrollBars: root.showingOptions

            onJavaScriptConsoleMessage: (level, message, lineNumber, sourceID) => {
                if (level >= WebEngineView.WarningMessageLevel)
                    console.warn("calendarium:", message, sourceID + ":" + lineNumber);
            }
            // window.open() / target=_blank (search box, Wikipedia links) → system browser
            onNewWindowRequested: request => root.openExternal(request.requestedUrl)
            onNavigationRequested: request => {
                const s = request.url.toString();
                if (s.startsWith("http://") || s.startsWith("https://")) {
                    request.action = WebEngineNavigationRequest.IgnoreRequest;
                    root.openExternal(request.url);
                }
            }
            // No Chromium context menu on the desktop
            onContextMenuRequested: request => { request.accepted = true; }
        }

        HoverHandler { id: hover }

        PlasmaComponents.ToolButton {
            anchors.top: parent.top
            anchors.right: parent.right
            icon.name: root.showingOptions ? "go-previous" : "configure"
            text: root.showingOptions ? i18n("Calendario") : i18n("Impostazioni Calendarium…")
            display: root.showingOptions ? QQC2.AbstractButton.TextBesideIcon : QQC2.AbstractButton.IconOnly
            opacity: root.showingOptions || hover.hovered || hovered ? 1 : 0
            Behavior on opacity { NumberAnimation { duration: Kirigami.Units.shortDuration } }
            onClicked: root.showingOptions = !root.showingOptions
            QQC2.ToolTip.text: text
            QQC2.ToolTip.visible: hovered && !root.showingOptions
        }
    }
}
