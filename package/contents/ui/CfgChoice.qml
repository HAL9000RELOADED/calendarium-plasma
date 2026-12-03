import QtQuick
import QtQuick.Controls as QQC2

QQC2.ComboBox {
    property string key
    property var page: null
    // the config page that owns cfg_<key> (resolved once; form layouts reparent their children)
    Component.onCompleted: {
        let p = parent;
        while (p && p["cfg_" + key] === undefined) p = p.parent;
        page = p;
        currentIndex = Math.max(0, indexOfValue(page["cfg_" + key]));
    }
    textRole: "t"
    valueRole: "v"
    onActivated: page["cfg_" + key] = currentValue
}
