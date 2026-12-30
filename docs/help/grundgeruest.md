# Grundgerüst und Health-Endpunkt

## Was die Anwendung in diesem Stand tut

Die Fondslupe startet als lokaler Webservice ohne jede Vorkonfiguration. Beim ersten Start
legt sie ihre SQLite-Betriebsdatenhaltung im konfigurierten Datenverzeichnis an bzw.
migriert sie kontrolliert weiter. Danach beantwortet sie den Endpunkt `/health` ohne
Authentifizierung.

## Der Health-Endpunkt

`GET /health` liefert JSON:

```json
{
  "status": "ok",
  "version": "1.2.3-rc.1",
  "commitSha": "<commit-sha des Pakets>",
  "database": "ok",
  "utcNow": "<ISO-8601-Zeitpunkt>"
}
```

- `status`: `ok`, wenn die Betriebsdatenhaltung lesbar ist, sonst `degraded` (HTTP 503).
- `version`/`commitSha`: stammen aus der paketinternen `release-metadata.json`; in
  Entwicklungsläufen ohne Paketierung `0.0.0-dev`/`unknown`.
- `database`: `ok` oder `unavailable`.

Der Endpunkt dient den Smoke-Tests des Installations-/Update-Skripts und dem späteren
außerprozessualen Watchdog.

## Konfiguration

| Einstellung | Wirkung | Standard |
|---|---|---|
| `Fondslupe:DataDirectory` (Env `FONDSLUPE__DataDirectory`) | Verzeichnis der SQLite-Datenbank | `data` unterhalb des Anwendungsverzeichnisses |
| `Fondslupe:Port` | TCP-Port der Kestrel-Bindung (außerhalb von IIS) | `5080` |
| `Fondslupe:BindAddresses` | Ausdrückliche Bindeadressen, `;`-getrennt | leer = Loopback-only |

**Loopback-Standard:** Ohne `BindAddresses` lauscht die Anwendung ausschließlich auf
`127.0.0.1` und `::1`. Wird eine Nicht-Loopback-Adresse konfiguriert, erscheint beim Start
eine deutliche Warnung in Log und Konsole — das ist eine bewusste, dokumentierte
Betreiberentscheidung, siehe [../installation/installation.md](../installation/installation.md).

**Secrets:** Diese Anwendungsstufe benötigt keine Secrets. Ein fehlendes Secret in einer
nicht benötigten Konfiguration verhindert den Start nicht — das ist absichtlich so.

## Fehlerbilder

- **Datenverzeichnis nicht beschreibbar:** Der Start schlägt mit einer verständlichen
  Meldung fehl, die auf die Konfigurationseinstellung verweist. Die Anwendung erscheint
  niemals „gesund" ohne ihre Datenhaltung.
- **Abgebrochener erster Start:** Jede Migration läuft in einer eigenen Transaktion; ein
  Abbruch hinterlässt keine halbe Migration. Der nächste Start setzt konsistent fort.
- **Wiederholter Start:** Migrationen sind idempotent — ein erneuter Start erzeugt weder
  doppelte Migrationen noch veränderte Daten.
