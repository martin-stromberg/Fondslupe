# Externe Verifikation: Zweite reale Update-Kette und ISIN-Vertragsnachweis auf der Testinstanz (AK 5.9)

**Datum:** 2026-12-31, alle Zeitpunkte UTC  
**Ausführender:** Agentensitzung auf der Entwicklungsmaschine, unprivilegiert (nicht elevated)  
**Ziel:** IIS-Testinstanz („Profil W", abstrakt bezeichnet; Loopback-Site gemäß stehender Umgebungsbeschreibung)  
**Artefakthygiene:** Dieser Bericht enthält keine Tokens, keine Secrets und keine maschinenlokalen Pfade. Betreiberseitige Verzeichnisse sind als `<installationsverzeichnis>`, `<datenverzeichnis>` und `<site-url>` abstrahiert. Remote-IP-Adressen der Netzbeobachtung werden nicht abgelegt.

## 1. Ausgangslage und Pflichtprüfungen

- Ziel war erneut die Loopback-Site der Testinstanz, nicht Port 80.
- Vor Beginn antwortete `GET <site-url>/health` um 13:28:40 mit HTTP 200 und der bekannten Vorversion:

```json
{"status":"ok","version":"1.0.0-rc-projekt.2","commitSha":"27a9a32986374e777af5c5832fd7e801a6d38165","database":"ok","utcNow":"2026-12-31T13:28:40.3820860+00:00"}
```

- Das Release `v1.0.0-rc-projekt.3` war bei Arbeitsbeginn bereits auf GitHub vorhanden (Release-Zeit 13:26:16); eine Warteschleife war nicht erforderlich.
- Die bereits aus der ersten Kette provisionierten Clients waren vorhanden und aktiv: `devin-agent` mit `update:control`, `devin-sonde` mit `data:read`. Die Datenbank-Sichtprüfung nach dem Update zeigte unverändert genau diese beiden aktiven Clients und Scopes.
- Alle ISIN-HTTP-Zugriffe mit Berechtigung erfolgten exakt in der Vertragsform `Authorization: Bearer <token>`; der Tokenwert wurde in keinem Artefakt abgelegt.

## 2. MCP-gesteuertes Update `1.0.0-rc-projekt.2` → `1.0.0-rc-projekt.3`

MCP-Zugang wie in der ersten Kette: Streamable HTTP unter `<site-url>/mcp` mit dem `update:control`-Token. `initialize` um 13:28:40.384 handelte erneut Protokollversion `2025-03-26` aus; der Server meldete `Fondslupe.Web`.

| Zeitpunkt (UTC) | Schritt | Reales Ergebnis |
|---|---|---|
| 13:28:40.397 | MCP `update.status` | `state: Idle`, `installedVersion: 1.0.0-rc-projekt.2`, `isLocked: false` |
| 13:28:40.412–13:28:41.344 | MCP `update.check` | echte Release-Prüfung: `operation: Check`, `outcome: Success`, `state: UpdateAvailable`, `libraryResultCode: UpdateAvailable`, `availableVersion: 1.0.0-rc-projekt.3` |
| 13:28:41.344 | MCP `update.apply` mit `confirmDowntime: true` gestartet | — |
| 13:28:49.674/684 | interner serieller Ablauf laut `update_history` | Download `Success/ReadyToInstall`; integritätsgesichertes Pflichtbackup `Success/BackupCreated` |
| 13:28:51.086 | Antwort auf `update.apply` nach 9,75 s | `operation: Apply`, `outcome: Success`, `state: Installing`, `libraryResultCode: InstallationStarted`, `availableVersion: 1.0.0-rc-projekt.3`, Installationsversuch `088d17867a6349d68a094ede11b5932c` |
| 13:28:52.134 | detachierte Installation gestartet | Ergebnis-Marker später `outcome: Success`, `rollbackAttempted: false` |
| 13:29:14.224 | Offline-Nahme | `app_offline.htm` wurde durch das Update-Skript gesetzt; das ANCM-Eventlog enthält dazu den Recycle-Eintrag |
| 13:29:14.299 | erste fehlerhafte Healthprobe der externen Beobachtung | HTTP 503; zuvor um 13:29:14.122 noch HTTP 200 mit rc-projekt.2 |
| 13:29:17.332 | Move-aside abgeschlossen | vollständige rc-projekt.2-Installation als Rollback-/Diagnosesicherung beiseitebewegt |
| 13:29:27–13:29:28 | Rückkehr | erste erfolgreiche Healthprobe mit Zielversion; ANCM-Eventlog „started successfully“; Skriptmeldung `Fondslupe 1.0.0-rc-projekt.3 installed successfully` um 13:29:28.038 |
| 13:29:28.223 | unabhängige Zielversions-Probe des Agenten | HTTP 200, `version: 1.0.0-rc-projekt.3` |
| 13:29:30.265–30.915 | MCP `update.status` vor Reconciliation | erwartetes konservatives Verhalten: `state: Installing`, `isLocked: true`, `lastErrorCode: UPDATE_LOCK_ACTIVE`, zugleich bereits `installedVersion: 1.0.0-rc-projekt.3` |
| 13:29:31.006–31.709 | MCP `update.check` zur Reconciliation | `operation: Check`, `outcome: NoUpdate`, `state: Idle`, `libraryResultCode: NoNewerUpdateAvailable` |
| 13:29:31.727–31.749 | MCP `update.status` nach Reconciliation | `state: Idle`, `installedVersion: 1.0.0-rc-projekt.3`, `isLocked: false`, `lastErrorCode: None` |

Finaler Health-/Versionsnachweis um 13:29:31.752:

```json
{"status":"ok","version":"1.0.0-rc-projekt.3","commitSha":"afd3a9259a918333ed46ce2a44e02f938bae821f","database":"ok","utcNow":"2026-12-31T13:29:31.7745296+00:00"}
```

### Downtime und Gesamtdauer

- Die beobachtete nicht gesunde Phase begann zwischen der letzten gesunden Probe um 13:29:14.122 und der ersten 503-Probe um 13:29:14.299. Die erste erfolgreiche Antwort mit der Zielversion wurde um 13:29:28.001 von der Instanz erzeugt. Damit liegt die reale Offline-/Nichtgesundheitsphase in einer oberen Schranke von etwa **14 Sekunden**; die durch das Skript gemessene Phase von `app_offline` bis „installed successfully“ betrug etwa **13,8 Sekunden**.
- Die Gesamtkette vom Start des MCP-`update.apply` (13:28:41.344) bis zur agentenseitig beobachteten Zielversion (13:29:28.223) dauerte etwa **47 Sekunden**. Die rein detachierte Installationsphase laut Ergebnis-Marker dauerte von 13:28:52.134 bis 13:29:28.019, etwa **36 Sekunden**.
- Während des Dateiaustauschs trafen die externen Proben zunächst HTTP 503 und anschließend Timeout-Zustände. Das ist die erwartete IIS/ANCM-Wirkung des produkteigenen Offline-Mechanismus, kein fachlicher Fehler.

### Backup-, Rollback- und Erhaltungsnachweise des Updates

- Das vor der Installation erzeugte SQLite-Pflichtbackup ist im Ergebnis-Marker mit SHA-256 `3dddcf9b5e919edb5ac536a69bc93217a767b0a2375bf66a1110682ca11abd1b`, Größe 159744 Bytes und `appliedMigrations: 4` verzeichnet.
- Unabhängige Gegenprüfung in dieser Sitzung: Der neu berechnete SHA-256 der Backup-Datei ist **identisch** mit dem Manifest-/Markerwert; die Dateigröße ist ebenfalls identisch.
- Die vollständige Anwendungssicherung der Vorversion liegt unter `<datenverzeichnis>/update/application-backup-20261231-142917-…`; ihr `release-metadata.json` weist nachweislich `version: 1.0.0-rc-projekt.2` und Commit `27a9a329…` aus. Rollback-**bereitschaft** ist damit erneut real vorhanden; ein Rollback wurde nicht ausgelöst und war auch nicht erforderlich.
- Die installierte Instanz enthält `release-metadata.json` mit `version: 1.0.0-rc-projekt.3`, Commit `afd3a9259a918333ed46ce2a44e02f938bae821f`, `runtimeIdentifier: win-x64`, `updateChannel: prerelease`.
- Der Migrationstand blieb bei den bereits vorhandenen vier Migrationen `0001` bis einschließlich `0004-snapshot-core`; Schritt 5 brachte keine zusätzliche Schema-Migration. Die Betriebsdaten, Clients und Audit-Historie blieben erhalten.
- Der konservative Sperrzustand nach dem Neustart entsprach exakt der in der ersten Kette dokumentierten Verhaltensweise und wurde durch genau einen folgenden `update.check` kontrolliert und auditierbar reconciliert.

## 3. AK-5.9-Nachweise auf der aktualisierten Instanz

### 3.1 Testclient und Token-Nutzung (Teil a)

- Der vorhandene Testclient `devin-sonde` mit ausschließlich `data:read` wurde verwendet; keine neue Provisionierung war erforderlich.
- Alle berechtigten ISIN-Aufrufe nutzten die Header-Form `Authorization: Bearer <token>`. Sie wurden von der Instanz mit HTTP 200 beantwortet und in `client_audit_events` als `surface: http`, Client `devin-sonde`, Scope `data:read`, `outcome: allowed` auditiert.
- Die Audit-Tabelle enthält weiterhin keine Token-Klartexte; die dokumentierten Zugriffe sind client- und endpunktbezogen nachvollziehbar.

### 3.2 Registrierung einer unbekannten gültigen ISIN (Teil b)

Gewählt wurde die reale, syntaktisch gültige ETF-ISIN `IE00B0M63177` (gültige Luhn-Prüfziffer). Vor den Proben war die Fondstabelle leer (`funds count = 0`); die ISIN war der Instanz also unbekannt. Es wurde bewusst kein Emittentenabruf angestoßen oder erwartet.

Erstaufruf `GET /api/funds/IE00B0M63177/status` um 13:35:16.918 mit `devin-sonde`:

```json
{
  "isin": "IE00B0M63177",
  "state": "pending",
  "reasonCode": "registered-no-retrieval-pipeline",
  "message": "The ISIN is registered as desired. No issuer retrieval pipeline has run in this contract milestone, so no holdings data exists yet.",
  "registered": true,
  "evaluatedAtUtc": "2026-12-31T13:35:16.9493321+00:00",
  "retrieval": {
    "issuerRequestTriggered": false,
    "backgroundJobQueued": false,
    "mode": "disabled-no-retrieval-pipeline",
    "message": "The ISIN is registered, but this contract milestone does not trigger issuer retrieval or background work."
  },
  "holdingsAvailable": false,
  "latestSnapshot": null
}
```

Erster Holdings-Aufruf `GET /api/funds/IE00B0M63177/holdings` um 13:35:16.981:

```json
{
  "isin": "IE00B0M63177",
  "state": "pending",
  "reasonCode": "registered-no-retrieval-pipeline",
  "message": "The ISIN is registered as desired. No issuer retrieval pipeline has run in this contract milestone, so no holdings data exists yet.",
  "registered": true,
  "evaluatedAtUtc": "2026-12-31T13:35:16.9871665+00:00",
  "retrieval": {
    "issuerRequestTriggered": false,
    "backgroundJobQueued": false,
    "mode": "disabled-no-retrieval-pipeline",
    "message": "The ISIN is registered, but this contract milestone does not trigger issuer retrieval or background work."
  },
  "holdingsAvailable": false,
  "snapshot": null,
  "positions": null
}
```

Beide erfolgreichen Antworten trugen `Cache-Control: no-store`. Die entscheidenden Vertragsnachweise sind erfüllt: `pending`, `registered-no-retrieval-pipeline`, im Holdings-Endpunkt `positions: null`, kein erfundener Snapshot.

### 3.3 Wiederholungsabfrage und Einmalregistrierung (Teil c)

Wiederholungen unmittelbar nach der Erstregistrierung:

| Aufruf | Zeitpunkt (UTC) | HTTP | Ergebnis |
|---|---|---:|---|
| Status 1 | 13:35:16.918 | 200 | `pending`, `latestSnapshot: null`, `evaluatedAtUtc 13:35:16.9493321` |
| Status 2 | 13:35:16.955 | 200 | identisch bis auf `evaluatedAtUtc 13:35:16.9794789` |
| Holdings 1 | 13:35:16.981 | 200 | `positions: null`, `snapshot: null`, `evaluatedAtUtc 13:35:16.9871665` |
| Holdings 2 | 13:35:16.991 | 200 | identisch bis auf `evaluatedAtUtc 13:35:17.0100752` |

Maschineller Vergleich der JSON-Dokumente:

- Status 1 und Status 2 sind nach alleiniger Ausblendung des Auswertungszeitpunkts `evaluatedAtUtc` identisch.
- Holdings 1 und Holdings 2 sind nach alleiniger Ausblendung von `evaluatedAtUtc` identisch.
- Die gemeinsamen Zustandsfelder von Status und Holdings (`isin`, `state`, `reasonCode`, `message`, `registered`, `retrieval`, `holdingsAvailable`) sind identisch.

Persistenz-Sichtprüfung direkt nach den Wiederholungen:

```text
funds count: 1
fund row: id 1, isin IE00B0M63177, support_state pending,
          created_utc 2026-12-31T13:35:16.9467673+00:00,
          issuer_id null, unsupported_utc null, unsupported_reason null
fund_snapshots count: 0
snapshot_positions count: 0
snapshot_validation_events count: 0
```

Es existiert damit **exakt eine** Registrierung; Wiederholungen erzeugten keine Duplikate.

Zusatzprobe um 13:37:33 mit kleingeschriebener Pfad-ISIN `ie00b0m63177`: HTTP 200, Antwort kanonisch `isin: IE00B0M63177`; die Fondstabelle blieb bei genau einer Zeile. Diese Zusatzprobe war nicht Kern von AK 5.9, bestätigt aber die dokumentierte Case-insensitive Vertragsform.

### 3.4 Beobachtung: kein Emittentennetzzugriff und kein Hintergrund-Erstabruf (Teil d)

Dieser Punkt wurde mehrfach unabhängig beobachtet, aber mit den unten genannten methodischen Grenzen:

1. **Vertragsantworten:** In allen Status- und Holdings-Antworten steht explizit `issuerRequestTriggered: false`, `backgroundJobQueued: false`, `mode: disabled-no-retrieval-pipeline`.
2. **Persistenter Datenbestand:** Vor, unmittelbar nach und auch nach dem Neustart der Registrierungsproben blieben `fund_snapshots`, `snapshot_positions` und `snapshot_validation_events` jeweils bei count 0. Es entstand also weder ein Snapshot noch eine Validierungsspur eines Erstabrufs.
3. **Prozessbezogene TCP-Beobachtung:** Vor den Registrierungsproben hatte der zuvor durch den Update-Neustart entstandene IIS-Worker-Prozess der Fondslupe keine nicht-loopback TCP-Verbindungen. Während sämtlicher Negativproben, der Registrierung, beider Wiederholungsendpunkte und einer zusätzlichen einsekündigen Beobachtungsperiode wurde der Worker-Prozess im Abstand von 100 ms abgefragt. Es wurde **keine einzige nicht-loopback TCP-Verbindung** beobachtet. Dieselbe Beobachtung wiederholte sich nach dem Anwendungsneustart während der beiden Persistenznachweis-Aufrufe: ebenfalls keine nicht-loopback TCP-Verbindung.
4. **Instanz-/Ereignisprotokolle:** Das Windows-Anwendungsereignisprotokoll enthielt im relevanten Zeitraum nur die erwarteten informativen ANCM-Einträge zu Recycle/Shutdown/Start; keine IIS-/ANCM-Warnungen oder -Fehler und keine Fondslupe-Fehlermeldungen. In `<installationsverzeichnis>` existiert kein stdout-Logverzeichnis; die betreiberseitige `web.config` hat `stdoutLogEnabled=false`. Es lagen daher keine reichhaltigeren anwendungsinternen Request-Logs vor, die zusätzlich hätten ausgewertet werden können.

**Ehrliche methodische Grenze:** Die TCP-Beobachtung war ein userspace-basiertes 100-ms-Sampling des IIS-Worker-Prozesses, keine kernelgestützte vollständige Netzwerkmitschnitt- oder Firewall-Auswertung. Sehr kurzlebige Verbindungen unterhalb des Sampling-Rasters oder Verbindungen außerhalb dieses Prozesses wären prinzipiell nicht vollständig ausgeschlossen. Für den hier relevanten Fall ist die Beobachtung dennoch belastbar: Der Abrufpfad müsste aus demselben in-process laufenden Anwendungsprozess stammen; externe HTTPS-Verbindungen haben typischerweise eine deutlich längere Lebensdauer als das Sampling-Raster; zugleich belegen Antwort-Retrieval-Felder und die leeren Snapshot-Tabellen übereinstimmend, dass keine Abrufpipeline lief. Ein vollständiger Netzwerkmitschnitt wurde nicht behauptet.

### 3.5 Neustartfestigkeit der ISIN-Registrierung (Teil e)

Vor dem kontrollierten Anwendungsneustart wurde eine kurzlebige SQLite-Online-Sicherung der Betriebsdatenbank erstellt:

```text
createdUtc: 2026-12-31T13:35:18.096925
sizeBytes: 167936
sha256: 719270171ed82d60157b72ae777787cab8ed40556b613b754039356fbc0db70a
```

Danach wurde der dokumentierte `app_offline.htm`-Mechanismus verwendet:

| Zeitpunkt (UTC) | Beobachtung |
|---|---|
| 13:35:18.097284 | `app_offline.htm` in `<installationsverzeichnis>` gelegt |
| 13:35:18.108890 | Site antwortete mit HTTP 503; ANCM-Eventlog: Recycle nach Erkennen von `app_offline.htm`, anschließend Shutdown |
| 13:35:18.107582 | neuer IIS-Worker-Prozess der Fondslupe erzeugt (prozessbezogener Restart-Nachweis; der vorige Worker-Prozess beendete sich anschließend) |
| 13:35:18.109000 | `app_offline.htm` wieder entfernt |
| 13:35:18.635–13:35:19.050 | Health wieder HTTP 200 mit `version: 1.0.0-rc-projekt.3`, `database: ok`; ANCM-Eventlog: Application started successfully |
| nach dem Neustart | `app_offline.htm` war nicht mehr im Installationsverzeichnis vorhanden |

Nach dem Neustart lieferten beide Endpunkte erneut denselben persistenten Zustand:

- `GET /api/funds/IE00B0M63177/status` um 13:35:19.078: HTTP 200, `state: pending`, `reasonCode: registered-no-retrieval-pipeline`, `registered: true`, `holdingsAvailable: false`, `latestSnapshot: null`, `evaluatedAtUtc 13:35:19.110864`.
- `GET /api/funds/IE00B0M63177/holdings` um 13:35:19.117: HTTP 200, `state: pending`, `reasonCode: registered-no-retrieval-pipeline`, `snapshot: null`, `positions: null`, `evaluatedAtUtc 13:35:19.1251402`.

Die Datenbankzeile war unverändert:

```text
funds count: 1
isin: IE00B0M63177
support_state: pending
created_utc: 2026-12-31T13:35:16.9467673+00:00
```

Die Registrierung überlebte den realen Anwendungsneustart damit nachweislich.

### 3.6 Ehrlichkeitsproben (Teil f)

Alle Negativproben wurden vor der ersten gültigen Registrierung auf dem Status-Endpunkt begonnen; die Datenbank war danach weiterhin leer. Zur Absicherung der Endpunktpluralität wurden die Sicherheitsproben später auch auf dem Holdings-Endpunkt wiederholt.

| Probe | Zeitpunkt (UTC) | Erwartet | Reale Antwort |
|---|---|---|---|
| `GET /api/funds/IE00B0M63177/status` ohne Token | 13:35:16.781 | 401 | HTTP 401, `{"error":"CLIENT_TOKEN_MISSING","message":"Missing bearer token."}` |
| `GET /api/funds/IE00B0M63177/status` mit `devin-agent` (`update:control`, ohne `data:read`) | 13:35:16.872 | 403 | HTTP 403, `{"error":"CLIENT_SCOPE_FORBIDDEN","message":"Client lacks the required scope."}` |
| `GET /api/funds/IE00B0M63178/status` mit `devin-sonde` (falsche Luhn-Prüfziffer) | 13:35:16.900 | 400 `INVALID_ISIN` | HTTP 400, `{"error":"INVALID_ISIN","message":"The ISIN must contain twelve characters in ISIN shape and a valid check digit."}` |
| `GET /api/funds/IE00B0M63177/holdings` ohne Token | 13:37:33.857 | 401 | HTTP 401, `{"error":"CLIENT_TOKEN_MISSING","message":"Missing bearer token."}` |
| `GET /api/funds/IE00B0M63177/holdings` mit `devin-agent` | 13:37:33.880 | 403 | HTTP 403, `{"error":"CLIENT_SCOPE_FORBIDDEN","message":"Client lacks the required scope."}` |
| `GET /api/funds/IE00B0M63178/holdings` mit `devin-sonde` | 13:37:33.895 | 400 `INVALID_ISIN` | HTTP 400, `{"error":"INVALID_ISIN","message":"The ISIN must contain twelve characters in ISIN shape and a valid check digit."}` |

Nach den drei initialen Negativproben und vor der gültigen Registrierung war die Fondstabelle weiterhin leer (`funds count = 0`). Die ungültige ISIN erzeugte also keine Registrierung; die unauthentifizierten und scope-unberechtigten Zugriffe ebenfalls nicht.

Audit-Nachweis (tokenfrei, Auszug):

```text
13:35:16.866  http /api/funds/{isin}/status   client none       denied  CLIENT_TOKEN_MISSING
13:35:16.897  http /api/funds/{isin}/status   devin-agent       denied  CLIENT_SCOPE_FORBIDDEN
13:35:16.911  http /api/funds/{isin}/status   devin-sonde       allowed  (fachlich anschließend 400 INVALID_ISIN)
13:35:16.943  http /api/funds/{isin}/status   devin-sonde       allowed  (Erstregistrierung)
13:35:16.973  http /api/funds/{isin}/status   devin-sonde       allowed
13:35:16.982  http /api/funds/{isin}/holdings devin-sonde       allowed
13:35:17.004  http /api/funds/{isin}/holdings devin-sonde       allowed
13:37:33.852  http /api/funds/{isin}/holdings client none       denied  CLIENT_TOKEN_MISSING
13:37:33.876  http /api/funds/{isin}/holdings devin-agent       denied  CLIENT_SCOPE_FORBIDDEN
```

Der `allowed`-Audit-Eintrag zur ungültigen ISIN ist korrekt ein Sicherheitsaudit der Authentifizierung/Scope-Entscheidung; die fachliche Ablehnung erfolgte danach als HTTP 400 ohne Registrierung.

## 4. Bewertung der AK-5.9-Nachweispunkte

| AK-5.9-Teil | Bewertung | Nachweis |
|---|---|---|
| a. Testclient mit `data:read` existiert; Token-Nutzung wie im Vertrag | **erfüllt extern** | vorhandener `devin-sonde`; erfolgreiche HTTP-200-Antworten ausschließlich mit `Authorization: Bearer <token>`; Audit-Einträge client-/scopebezogen |
| b. Registrierung unbekannter gültiger ISIN: `pending`, `registered-no-retrieval-pipeline`, `positions: null` | **erfüllt extern** | `IE00B0M63177`; exakte JSON-Antworten oben; `snapshot/latestSnapshot: null`; `positions: null` im Holdings-Endpunkt |
| c. Wiederholungsabfrage beider Endpunkte konsistent; exakt eine Registrierung | **erfüllt extern** | wiederholte Status-/Holdings-Antworten identisch bis auf Auswertungszeitpunkt; `funds count = 1`; keine Duplikate |
| d. Kein Emittentennetzzugriff und kein Hintergrund-Erstabruf | **erfüllt im Rahmen der möglichen Beobachtung** | Retrieval-Felder `false`, keine Snapshot-/Validierungszeilen, keine nicht-loopback TCP-Verbindungen des Worker-Prozesses während der Proben; methodische Sampling-Grenze ehrlich dokumentiert |
| e. Registrierung überlebt Anwendungsneustart | **erfüllt extern** | vorherige DB-Sicherung, realer `app_offline`-Recycle, neuer Worker-Prozess, unveränderte `created_utc`, erneute HTTP-200-Antworten beider Endpunkte |
| f. Ehrlichkeitsproben: invalid ISIN 400 ohne Registrierung; ohne Token 401; `update:control` auf ISIN-Endpunkte 403 | **erfüllt extern** | Status und Holdings: 400 `INVALID_ISIN`, 401 `CLIENT_TOKEN_MISSING`, 403 `CLIENT_SCOPE_FORBIDDEN`; keine Registrierung durch Negativproben |

## 5. Probleme, Abweichungen und verbliebene Lücken

1. **Keine Produktfehler aufgetreten.** Das Update, die Reconciliation, die ISIN-Registrierung, die Negativproben und der Neustart verliefen ohne Fehlschlag. Es wurde kein Produktcode geändert.
2. **Konservativer Sperrzustand erneut beobachtet:** Nach abgeschlossener Installation meldete `update.status` zunächst `Installing/isLocked` mit `UPDATE_LOCK_ACTIVE`; der anschließende `update.check` reconcilierte kontrolliert nach `Idle`. Dies ist das bereits dokumentierte Design-Verhalten und wurde erneut real bestätigt.
3. **Längere Offlinephase als in der ersten Kette:** etwa 14 Sekunden statt etwa 6 Sekunden. Die Kette blieb vollständig erfolgreich; die längere Zeit ist plausibel durch den größeren/vollständigen Dateiaustausch der inzwischen gewachsenen Anwendung und die externe Beobachtungsgranularität erklärbar, wurde aber nicht weiter zerlegt.
4. **Netzbeobachtung nicht als absoluter Beweis:** Die 100-ms-Prozessabfrage ist kein vollständiger kernelgestützter Mitschnitt. Sie ist ein starker operativer Negativbefund, ersetzt aber keine zukünftige dedizierte Egress-Beobachtung, die weiterhin als allgemeiner offener externer Nachweis in `pending-verification.md` geführt ist.
5. **Anwendungsinterne Logs begrenzt:** stdout-Logging der IIS/ANCM-Instanz ist betreiberseitig deaktiviert; ausgewertet werden konnten das ANCM-Ereignisprotokoll, Update-Skript-/Ergebnisartefakte, Health-Endpunkt, Audit-/Betriebsdatenbank und TCP-Prozessbeobachtung. Es wurden keine Anwendungs-Request-Logs vorgetäuscht.
6. **Restore der SQLite-Sicherung nicht ausgeführt:** Für den Neustart wurde vorsorglich eine Online-Sicherung erzeugt; ihre Wiederherstellung war nicht Teil von AK 5.9 und wurde nicht behauptet.
7. **Kein Commit:** Dieser Bericht wurde als Arbeitsstand im Lifecycle-Verzeichnis abgelegt, aber nicht committed.

## 6. Zeitlinie kompakt (UTC)

```text
13:26:16       GitHub-Release v1.0.0-rc-projekt.3 vorhanden (vor Arbeitsbeginn entstanden)
13:28:40.316   Health ok/1.0.0-rc-projekt.2
13:28:40.384   MCP initialize, Protokoll 2025-03-26
13:28:40.397   update.status → Idle/1.0.0-rc-projekt.2
13:28:40.412   update.check → UpdateAvailable 1.0.0-rc-projekt.3
13:28:41.344   update.apply confirmDowntime:true
13:28:49.674   Download erfolgreich; 13:28:49.684 Pflichtbackup erfolgreich
13:28:51.086   Apply-Antwort InstallationStarted
13:28:52.134   detachierte Installation gestartet
13:29:14.224   app_offline durch Update-Skript; 13:29:14.299 erste externe 503-Probe
13:29:17.332   vollständige Vorversion beiseitebewegt
13:29:28.001   erste Health-Antwort mit 1.0.0-rc-projekt.3; 13:29:28.038 Installation erfolgreich
13:29:30.915   konservativer Sperrzustand beobachtet
13:29:31.709   update.check reconciliert → Idle/NoNewerUpdateAvailable
13:29:31.752   finaler Health-Nachweis ok/1.0.0-rc-projekt.3
13:35:16.781   401 ohne Token auf Status
13:35:16.872   403 devin-agent auf Status
13:35:16.900   400 INVALID_ISIN auf Status, keine Registrierung
13:35:16.918   Erstregistrierung IE00B0M63177 → 200 pending
13:35:16.955   Status-Wiederholung konsistent
13:35:16.981   Holdings → positions null
13:35:16.991   Holdings-Wiederholung konsistent; exakt eine Registrierung
13:35:18.096   SQLite-Online-Sicherung vor Neustart erzeugt
13:35:18.097   app_offline.htm gesetzt; 13:35:18.108 HTTP 503; neuer Worker-Prozess
13:35:18.635   Health kehrt mit rc-projekt.3 zurück
13:35:19.078   Status nach Neustart weiterhin pending/registriert
13:35:19.117   Holdings nach Neustart weiterhin positions null
13:37:33       Pluralabsicherung auf Holdings: 401/403/400; Kleinbuchstaben-ISIN kanonisiert, weiterhin genau eine Registrierung
13:38:38       Endzustand: Health ok/1.0.0-rc-projekt.3/database ok
```
