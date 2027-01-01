# Calendarium per KDE Plasma 6

Widget nativo (QML) per il desktop di KDE Plasma 6, porting dell'estensione
Firefox **Calendarium** di kami911 (nata come desklet Cinnamon
`calendarium@kami911`).

Mostra data e ora, giorno dell'anno, settimana, giorni al Capodanno, festività
e periodi liturgici, proverbi del giorno, nome tradizionale del mese,
onomastici, fase/età/sorgere della luna, alba e tramonto, solstizi ed
equinozi, zodiaco occidentale e cinese, calendari alternativi (giuliano,
ebraico, islamico, persiano, repubblicano francese), meteo (Open-Meteo) e
Wikipedia "accadde oggi" / articolo del giorno.

## Come funziona

Niente motore web: il widget è QML puro e pesa pochi MB.

- `tools/import-xpi.py` estrae dall'`.xpi` dell'estensione i **moduli di
  calcolo originali** (luna, sole, zodiaco, calendari, festività, onomastici…)
  e li salva come moduli ES (`.mjs`) in `package/contents/code/gen/`, insieme a
  dati JSON, traduzioni e tabella dei codici meteo. I moduli non vengono
  modificati: a quelli che usano `fetch`/`browser` viene solo anteposto un
  `import` da `code/host.mjs`, che fornisce dati incorporati, traduzioni e XHR.
- `code/model.mjs` produce le righe del widget (equivalente di `render.js`
  dell'estensione, senza DOM); `code/online.mjs` gestisce meteo e Wikipedia
  con cache (1 h / 12 h).
- `ui/main.qml` mostra le righe; il modello si ricalcola una volta al minuto
  (con i secondi attivi cambia solo l'orologio).
- Impostazioni native di Plasma: clic destro → *Configura Calendarium…*.

I file dell'estensione **non sono inclusi nel repository** (codice di terzi,
licenza non dichiarata): `code/gen/` va generato con lo script di import.

## Requisiti

- KDE Plasma 6 (testato su 6.3.6, Debian 13, e su 6.8.4, Fedora 44)
- `python3`, `zip`
- il file `.xpi` di Calendarium (installato in Firefox o scaricato da AMO)

## Installazione

```bash
tools/import-xpi.py                       # cerca l'xpi nel profilo Firefox
# oppure: tools/import-xpi.py /percorso/calendarium.xpi

kpackagetool6 -t Plasma/Applet -i package   # prima installazione
kpackagetool6 -t Plasma/Applet -u package   # aggiornamento

tools/build-plasmoid.sh                     # pacchetto .plasmoid in dist/
```

Poi: clic destro sul desktop → *Aggiungi oggetti…* → **Calendarium**.
Dopo un aggiornamento plasmashell continua a usare il QML già caricato:
`systemctl --user restart plasma-plasmashell` (o logout/login).

## Primo avvio

La posizione predefinita è Budapest (come nell'estensione): in
*Configura → Posizione e meteo* cerca la tua città o inserisci le coordinate.
Meteo e Wikipedia sono disattivati per impostazione predefinita (nel widget
Windows il meteo è invece attivo, vedi sotto).

## Sviluppo

`tools/preview.qml` stampa a terminale le righe del widget senza Plasma:

```bash
QT_QPA_PLATFORM=offscreen qml tools/preview.qml    # pacchetto qml-qt6
```

## Differenze rispetto all'estensione

Non portate perché legate al browser o a `Intl` (assente nel motore JS di QML):
casella di ricerca, sfondi/immagini, sincronizzazione Firefox, import/export,
città aggiuntive con fuso orario. Lo sfondo del widget si sceglie con le
opzioni standard di Plasma.

## Windows (widget desktop, `windows/`)

Su Windows gira l'estensione **non modificata** (`newtab.html` come widget,
`options.html` come impostazioni) dentro due finestre WebView2 di un piccolo
host C# (`Calendarium.exe`, .NET Framework 4.8: nessun runtime da installare,
nessun diritto di admin).

- `windows/web-host/host-shim.js`: iniettato prima degli script della pagina,
  sostituisce `browser.*` — `storage.local` su localStorage del profilo
  WebView2, `i18n` dai `_locales` della lingua di Windows, permessi sempre
  concessi (il consenso è attivare Wikipedia nelle impostazioni). Il meteo è
  attivo di default: lo shim imposta `show-weather` se non è mai stato scelto,
  quindi senza posizione di Windows l'IP viene usato già al primo avvio.
  Le scritture delle cache `wiki:`/`weather:` non generano `onChanged`
  (altrimenti newtab.js si ricarica e riscarica i feed in loop).
- `windows/src/NetBridge.cs`: le `fetch()` verso `api.wikimedia.org` e
  `api.open-meteo.com` passano dall'host (HttpClient: proxy di sistema con
  PAC e credenziali Windows, niente CORS, solo HTTPS/GET, allowlist anche
  sui redirect, timeout 20 s, max 8 MB, cache in memoria 30 min).
- Posizione automatica (`windows/src/Location.cs`): servizio di
  localizzazione di Windows, altrimenti, solo a meteo attivo, IP pubblico
  (ipinfo.io → ipwho.is → geojs.io, host raggiungibili solo dall'exe, non
  dalla pagina; lo shim comunica all'exe lo stato di `show-weather`); scritta nelle
  impostazioni dell'estensione tramite lo shim, che non sovrascrive mai una
  posizione scelta a mano.
- Finestra senza bordi agganciata al desktop (owner `Progman`, sempre in
  fondo, resta con Win+D); dalla tray: impostazioni, sposta/ridimensiona,
  altezza automatica, opacità, avvio con Windows (HKCU Run), log.

```bash
tools/build-windows.sh          # dist/Calendarium-win/ + dist/Calendarium-win-<ver>.zip
tools/test-windows-shim.py      # prova shim + pagine + API reali in Firefox headless
```

Istruzioni d'uso per Windows: `windows/LEGGIMI.txt` (copiato nel pacchetto).
