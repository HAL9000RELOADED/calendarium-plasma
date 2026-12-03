# Calendarium per KDE Plasma 6

Porting dell'estensione Firefox **Calendarium** (di kami911, nata come desklet
Cinnamon `calendarium@kami911`) come widget per il desktop di KDE Plasma 6.

Mostra tutto ciò che mostra l'estensione: data/ora, giorno dell'anno, settimana,
festività e periodi liturgici, proverbi del giorno, onomastici, fase lunare,
alba/tramonto, solstizi, zodiaco occidentale e cinese, calendari alternativi,
ora in altre città, meteo (Open-Meteo) e Wikipedia "accadde oggi".

## Come funziona

Il plasmoide non riscrive Calendarium: carica le pagine originali
dell'estensione (`view.html`, `options.html`) in un `WebEngineView` (QtWebEngine).

- `package/contents/web-overlay/plasma-shim.js` emula le API WebExtension usate
  dall'estensione: `storage.local/sync` → `localStorage` di un profilo
  QtWebEngine persistente, `runtime.getURL`, `i18n.getMessage`
  (da `_locales/*/messages.json`), `permissions` (sempre concessi),
  `search` (DuckDuckGo nel browser di sistema) e `fetch()` per i file locali
  (Chromium non supporta `fetch` su `file://`).
- `plasma-widget.css` rende trasparente lo sfondo "predefinito del tema" e
  ancora il contenuto in alto; `plasma-options.css` adatta le opzioni a un
  widget stretto.
- `package/contents/ui/main.qml`: il pulsante ⚙ (visibile al passaggio del
  mouse in alto a destra) mostra le impostazioni dentro il widget,
  "← Calendario" torna alla vista. I link esterni si aprono nel browser di
  sistema.

I file dell'estensione **non sono inclusi nel repository** (codice di terzi,
licenza non dichiarata): vengono estratti dall'`.xpi` con lo script di import.

## Requisiti

- KDE Plasma 6 (testato su 6.3.6, Debian 13)
- modulo QML QtWebEngine: `sudo apt install qml6-module-qtwebengine`
- `unzip`, `zip`, `python3`
- il file `.xpi` di Calendarium (installato in Firefox o scaricato da AMO)

## Installazione

```bash
# 1. estrae l'estensione in package/contents/web (cerca l'xpi nel profilo Firefox,
#    oppure: tools/import-xpi.sh /percorso/calendarium.xpi)
tools/import-xpi.sh

# 2. installa (o aggiorna) il plasmoide
kpackagetool6 -t Plasma/Applet -i package    # prima volta
kpackagetool6 -t Plasma/Applet -u package    # aggiornamento

# oppure crea un pacchetto .plasmoid installabile altrove
tools/build-plasmoid.sh
```

Poi: clic destro sul desktop → *Aggiungi oggetti…* → **Calendarium**.

Dopo un aggiornamento del pacchetto plasmashell continua a usare il QML già
caricato: riavvialo con `systemctl --user restart plasma-plasmashell` (o
logout/login).

## Primo avvio

Le impostazioni predefinite di Calendarium usano Budapest come posizione:
apri ⚙ → **Posizione**, attiva la posizione manuale e cerca la tua città.
Meteo e Wikipedia si attivano dalle rispettive sezioni.

## Note

- Le impostazioni sono in `~/.local/share/plasmashell/QtWebEngine/calendarium/`
  (non condivise con Firefox; per copiarle usare Esporta/Importa in
  ⚙ → Avanzate).
- Il motore web occupa circa 100–150 MB di RAM.
- Un'istanza per volta: più widget Calendarium condividerebbero lo stesso
  profilo dati.
- Le API Firefox-only (temi di Firefox, scorciatoie, menu della barra degli
  strumenti) non hanno equivalente e vengono ignorate.
