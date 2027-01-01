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
| `Fondslupe:BackupDirectory` | Verzeichnis integritätsgesicherter SQLite-Backups | `<DataDirectory>/backups` |
| `Fondslupe:Update:WorkspaceDirectory` | Download-/Status-/Lock-Arbeitsbereich der Update-Orchestrierung | `<DataDirectory>/update` |
| `Fondslupe:Update:SelfUpdateEnabled` | Automatischer Update-Impuls aktiv (`true`/`false`) | `false` |
| `Fondslupe:Update:ScheduledTimeUtc` | Täglicher Impuls in UTC (`HH:mm`); leer = Intervallbetrieb | `02:30` |
| `Fondslupe:Update:CheckIntervalMinutes` | Intervall im Intervallbetrieb | `360` |
| `Fondslupe:Update:Channel` | `prerelease` oder `stable` | `prerelease` |
| `Fondslupe:SnapshotValidation:FullCoverageMinimumWeightPercent` | untere inklusive Gewichtssummen-Schwelle bei Volldeckung | `98` |
| `Fondslupe:SnapshotValidation:FullCoverageMaximumWeightPercent` | obere inklusive Gewichtssummen-Schwelle bei Volldeckung | `102` |
| `Fondslupe:SnapshotValidation:ReferenceDataMaximumAgeDays` | maximal zulässiges Kalenderalter des Emittenten-Stichtags | `10` |
| `Fondslupe:SnapshotValidation:StaleAfterHours` | Stunden ohne erfolgreiche validierte Erneuerung bis `stale` | `72` |
| `Fondslupe:InitialRetrieval:Enabled` | serielle Ausführung initialer Emittentenabrufe aktiv; `false` pausiert nur die Ausführung ohne durable Jobs zu löschen oder Recovery/Backfill zu verbergen | `true` |
| `Fondslupe:InitialRetrieval:DueJobPollIntervalMilliseconds` | lokale netzfreie Prüffrequenz für fällige Recovery-/Retry-Zeitpunkte; ändert nicht das fachliche Emittenten-Backoff | `60000` |
| `AutoUpdate:HealthTimeoutSeconds` | msTools-Schutzfenster für Installationsstatus und Lock-Alter | `600` |

Die Update-Steuerung ist in diesem Stand bewusst nicht als ungeschützter HTTP-Endpunkt
geöffnet. Der automatische Impuls nutzt intern dieselbe Orchestrierung wie spätere
geschützte HTTP-, MCP- und UI-Zugänge; Backup, Sperrverhalten und Fehlerverlauf sind
dadurch einheitlich. Details stehen in
[../installation/installation.md](../installation/installation.md).

**Loopback-Standard:** Ohne `BindAddresses` lauscht die Anwendung ausschließlich auf
`127.0.0.1` und `::1`. Wird eine Nicht-Loopback-Adresse konfiguriert, erscheint beim Start
eine deutliche Warnung in Log und Konsole — das ist eine bewusste, dokumentierte
Betreiberentscheidung, siehe [../installation/installation.md](../installation/installation.md).

**Secrets:** Diese Anwendungsstufe benötigt keine Secrets. Ein fehlendes Secret in einer
nicht benötigten Konfiguration verhindert den Start nicht — das ist absichtlich so.

Der interne append-only-Snapshot-, Validierungs- und Zustandskern ist in
[snapshot-validierungskern.md](snapshot-validierungskern.md) beschrieben. Er besitzt in
diesem Stand noch keine öffentliche ISIN-Abfrage und keine Emittentenanbindung.

## Fehlerbilder

- **Datenverzeichnis nicht beschreibbar:** Der Start schlägt mit einer verständlichen
  Meldung fehl, die auf die Konfigurationseinstellung verweist. Die Anwendung erscheint
  niemals „gesund" ohne ihre Datenhaltung.
- **Abgebrochener erster Start:** Jede Migration läuft in einer eigenen Transaktion; ein
  Abbruch hinterlässt keine halbe Migration. Der nächste Start setzt konsistent fort.
- **Wiederholter Start:** Migrationen sind idempotent — ein erneuter Start erzeugt weder
  doppelte Migrationen noch veränderte Daten.
