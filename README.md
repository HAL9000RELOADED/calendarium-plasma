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

- KDE Plasma 6 (testato su 6.3.6, Debian 13)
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
Meteo e Wikipedia sono disattivati per impostazione predefinita.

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
