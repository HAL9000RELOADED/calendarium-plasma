import QtQuick
import QtQuick.Controls as QQC2

QQC2.SpinBox {
    property string key
    property var page: null
    // the config page that owns cfg_<key> (resolved once; form layouts reparent their children)
    Component.onCompleted: {
        let p = parent;
        while (p && p["cfg_" + key] === undefined) p = p.parent;
        page = p;
    }
    from: 0
    to: 60
    value: page ? page["cfg_" + key] : 0
    onValueModified: page["cfg_" + key] = value
}
