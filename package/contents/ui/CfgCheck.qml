import QtQuick
import QtQuick.Controls as QQC2

QQC2.CheckBox {
    property string key
    property var page: null
    // the config page that owns cfg_<key> (resolved once; form layouts reparent their children)
    Component.onCompleted: {
        let p = parent;
        while (p && p["cfg_" + key] === undefined) p = p.parent;
        page = p;
    }
    checked: page ? page["cfg_" + key] : false
    onToggled: page["cfg_" + key] = checked
}
