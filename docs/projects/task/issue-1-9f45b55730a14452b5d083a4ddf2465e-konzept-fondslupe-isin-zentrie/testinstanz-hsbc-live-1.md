# Externe Verifikation: Dritte reale Update-Kette und erster realer HSBC-Live-Einzelabruf (AK 6.6)

**Datum:** 2027-01-01, alle Zeitpunkte UTC  
**Ausführender:** Agentensitzung auf der Entwicklungsmaschine, unprivilegiert (nicht elevated)  
**Ziel:** IIS-Testinstanz („Profil W", abstrakt bezeichnet; Loopback-Site gemäß stehender Umgebungsbeschreibung)  
**Artefakthygiene:** Dieser Bericht enthält keine Tokens, keine Secrets, keine maschinenlokalen Pfade und keine IP-Adressen. Betreiberseitige Verzeichnisse sind als `<installationsverzeichnis>`, `<datenverzeichnis>`, `<update-arbeitsverzeichnis>` und `<site-url>` abstrahiert. Der einmalige Verifikationsharness wird als `<prüf-harness>` bezeichnet.

## 1. Ergebnis in Kürze

- Die dritte reale MCP-gesteuerte Update-Kette der Testinstanz `1.0.0-rc-projekt.3` → `1.0.0-rc-projekt.4` ist vollständig bestanden: echte Release-Prüfung, integritätsgesichertes Pflichtbackup mit unabhängig gegengeprüftem SHA-256, kontrollierte IIS/ANCM-Offlinephase, vollständige Anwendungssicherung, Health mit exakt der Zielversion, anschließende kontrollierte Lock-Reconciliation.
- Die ISIN `IE00B4X9L533` wurde vertragskonform mit dem vorhandenen `data:read`-Client registriert. Die Schritt-5/6-Vertragsantwort zeigte zutreffend `pending`, `positions: null` und `issuerRequestTriggered: false` — diese Version besitzt weiterhin keinen öffentlichen oder MCP-seitigen Auslöser der Retrieval-Pipeline.
- Der erste reale HSBC-Abruf wurde kopflos über einen einmaligen externen Verifikationsharness ausgeführt, der die **unverändert installierte Produktivassembly der Zielversion**, die produktive `IssuerAdapterRetrievalService`-Kette, das produktive `HttpIssuerEgressGateway` hinter dem nicht-disposablen Proxy, dieselben Validierungsschwellen und dieselbe Betriebsdatenbank verwendete. Es entstand genau **ein** HTTPS-GET ohne Retry und ohne Parallelabruf.
- Der Live-Abruf selbst erreichte HSBC erfolgreich: HTTP 200, `243200` Bytes in etwa 650 ms. Das Format war kein HTML-/Bot-Schutz-/Fehlerdokument, sondern eine vom Adapter vollständig lesbare XLS-Datei mit **1290 Positionen** und Gewichtungssumme **99,99988 %**.
- **Zentraler echter Live-Befund:** Der Emittenten-Stichtag der aktuell gelieferten HSBC-Datei war weiterhin **2026-12-09**. Zum Verifikationszeitpunkt war dieser Stichtag 23 Kalendertage alt. Die Pflichtvalidierung verwarf den vollständig geparsten Snapshot kontrolliert mit `reference-date-too-old`. Es wurden daher **keine** Snapshot-/Positionsdaten importiert; nur die Registrierung, der Emittentenstamm und das sichtbare Validierungsverwerfungsereignis persistierten.
- Das ist **kein Hinweis auf eine Formatänderung bei HSBC** und kein Parserversagen: Struktur und Positionsmetriken entsprechen exakt der bekannten Fixture-Form. Es ist ein realer **Quellfrische-Befund** gegen die 10-Kalendertage-Regel. Zugleich ist damit die fail-closed-Pflichtvalidierung erstmals mit echter HSBC-Netzlieferung real bewiesen.
- Neustartfestigkeit der verbliebenen persistenten Fakten (Registrierung, Emittentenstamm, Verwerfungsereignis) ist über einen echten ANCM-Recycle bewiesen. Neustartfestigkeit importierter Positionen konnte definitionsgemäß nicht geprüft werden, weil kein Import stattfand.

## 2. Ausgangslage und Pflichtprüfungen

- Ziel war die Loopback-Site der Testinstanz, nicht Port 80.
- `v1.0.0-rc-projekt.4` war vor Arbeitsbeginn bereits als GitHub-Pre-Release vorhanden (Release-Zeitpunkt 08:31:41); eine Warteschleife war nicht erforderlich.
- Vor dem Update antwortete `GET <site-url>/health` um 08:34:57 mit HTTP 200:

```json
{"status":"ok","version":"1.0.0-rc-projekt.3","commitSha":"afd3a9259a918333ed46ce2a44e02f938bae821f","database":"ok","utcNow":"2027-01-01T08:34:57.4057008+00:00"}
```

- Die bereits provisionierten Clients waren unverändert aktiv: `devin-agent` mit `update:control`, `devin-sonde` mit `data:read`. Tokenwerte wurden ausschließlich aus der sitzungsinternen Geheimnissablage verwendet und nicht abgelegt.

## 3. Dritte reale MCP-Update-Kette `rc-projekt.3` → `rc-projekt.4`

MCP-Zugang wie in den früheren Ketten: Streamable HTTP unter `<site-url>/mcp` mit dem `update:control`-Token. Die Werkzeugliste wurde erneut gelesen und enthielt die vier stabilen Update-Werkzeuge `update.status`, `update.check`, `update.apply`, `update.history`.

| Zeitpunkt (UTC) | Schritt | Reales Ergebnis |
|---|---|---|
| 08:34:57.407–.475 | MCP `update.status` | `state: Idle`, `installedVersion: 1.0.0-rc-projekt.3`, `isLocked: false` |
| 08:34:57.485–08:34:58.394 | MCP `update.check` | echte Release-Prüfung: `operation: Check`, `outcome: Success`, `state: UpdateAvailable`, `libraryResultCode: UpdateAvailable`, `availableVersion: 1.0.0-rc-projekt.4` |
| 08:34:58.394 | MCP `update.apply` mit `confirmDowntime: true` gestartet | — |
| 08:35:08.009/014 | interner serieller Ablauf laut `update_history` | Download `Success/ReadyToInstall`; integritätsgesichertes Pflichtbackup `Success/BackupCreated` |
| 08:35:08.438 | Antwort auf `update.apply` nach 10,05 s | `operation: Apply`, `outcome: Success`, `state: Installing`, `libraryResultCode: InstallationStarted`, Installationsversuch `2530a4a4e3a24930a8d1fac6c5bba659` |
| 08:35:15.493 | Offline-Nahme | `app_offline.htm` wurde vom Update-Skript gesetzt |
| 08:35:15.426 → 08:35:15.691 | externe Beobachtung | letzte gesunde rc-projekt.3-Probe, danach erste HTTP-503-Probe |
| 08:35:18.527 | Move-aside abgeschlossen | vollständige rc-projekt.3-Installation im Update-Arbeitsbereich als Rollback-/Diagnosesicherung erhalten |
| 08:35:19.563–08:35:22.091 | externe Beobachtung | während des Dateiaustauschs zusätzlich Timeout-Proben; erwartete IIS/ANCM-Wirkung |
| 08:35:23.308 | erste erfolgreiche Probe mit Zielversion | HTTP 200, `version: 1.0.0-rc-projekt.4` |
| 08:35:23.315 | Update-Historie | `InstallationCompleted` / `InstallationOutcomeReconciled`, `rollbackAttempted: false` |
| 08:35:23.323 | Skriptabschluss | „installed successfully“ mit exakt erwarteter Version |
| 08:35:23.339–.580 | MCP `update.status` vor Reconciliation | bekanntes konservatives Verhalten: `state: Installing`, `isLocked: true`, `lastErrorCode: UPDATE_LOCK_ACTIVE`, zugleich bereits `installedVersion: 1.0.0-rc-projekt.4` |
| 08:35:23.612–.987 | MCP `update.check` zur Reconciliation | `operation: Check`, `outcome: NoUpdate`, `state: Idle`, `libraryResultCode: NoNewerUpdateAvailable` |
| 08:35:23.993–08:35:24.021 | MCP `update.status` nach Reconciliation | `state: Idle`, `installedVersion: 1.0.0-rc-projekt.4`, `isLocked: false`, `lastErrorCode: None` |

Finaler Health-/Versionsnachweis um 08:35:23:

```json
{"status":"ok","version":"1.0.0-rc-projekt.4","commitSha":"3d7a5da2cb842d776c1f5facad077939f5d81582","database":"ok","utcNow":"2027-01-01T08:35:23.3386064+00:00"}
```

### Downtime und Gesamtdauer

- Beobachtete nicht gesunde Phase: erste HTTP-503-Probe um 08:35:15.691 bis erste erfolgreiche Zielversionsantwort um 08:35:23.308, etwa **7,6 Sekunden**. Die obere Schranke seit der letzten zuvor gesunden Probe um 08:35:15.426 liegt bei etwa **7,9 Sekunden**.
- Die vom Skript gemessene Phase von `app_offline` bis „installed successfully“ betrug etwa **7,8 Sekunden**.
- Die Gesamtkette vom Start des MCP-`update.apply` um 08:34:58.394 bis zur beobachteten Zielversion um 08:35:23.308 dauerte etwa **25 Sekunden**.

### Backup-, Rollback- und Erhaltungsnachweise

- Das vor der Installation erzeugte SQLite-Pflichtbackup ist in `update_history` mit SHA-256 `edaf690ebf2274f2ed97de9f17ce40f8df80836f265723c5e14f380701ca114c`, Größe `176128` Bytes und `appliedMigrations: 4` verzeichnet.
- Unabhängige Gegenprüfung in dieser Sitzung: neu berechneter SHA-256 **identisch**, Dateigröße **identisch**.
- Die vollständige vorige Anwendungsinstallation liegt als Move-aside-Sicherung im Update-Arbeitsbereich; `rollbackAttempted: false`.
- Die Migrationstabelle blieb bei den vier bestehenden Migrationen `0001` bis `0004`; Schritt 6 erzeugte erwartungsgemäß keine neue Migration.
- Clients, Scopes und Auditdaten blieben erhalten. Nach dem Update funktionierte dasselbe `update:control`-Token ohne Rotation weiter.

## 4. ISIN-Registrierung und Vertragsprüfung

Vor dem Live-Abruf wurden die Ehrlichkeitsproben und die Registrierung über die öffentlichen Fach-Endpunkte ausgeführt:

| Zeitpunkt (UTC) | Probe | Ergebnis |
|---|---|---|
| 08:37:02 | `GET /api/funds/IE00B4X9L533/status` ohne Token | **401 `CLIENT_TOKEN_MISSING`** |
| 08:37:02 | dieselbe Abfrage mit `update:control`-Client | **403 `CLIENT_SCOPE_FORBIDDEN`** |
| 08:37:02 | dieselbe Abfrage mit `data:read`-Client | **200**, dadurch erstmalige idempotente Registrierung |
| 08:37:02 | `GET /api/funds/IE00B4X9L533/holdings` mit `data:read` | **200**, `state: pending`, `positions: null` |

Die erste berechtigte Antwort war vertragskonform:

```json
{
  "isin": "IE00B4X9L533",
  "state": "pending",
  "reasonCode": "registered-no-retrieval-pipeline",
  "registered": true,
  "retrieval": {
    "issuerRequestTriggered": false,
    "backgroundJobQueued": false,
    "mode": "disabled-no-retrieval-pipeline"
  },
  "holdingsAvailable": false,
  "latestSnapshot": null
}
```

Wichtig für die Methodik: Die installierte Schritt-6-Version besitzt den kopflosen Retrieval-Service intern, aber noch **keinen** öffentlichen HTTP-/MCP-Auslöser und noch keine verdrahtete Lazy-Retrieval-Pipeline. Das ist kein neu entdeckter Defekt, sondern entspricht der Schrittarchitektur; die reale Einzelverifikation war als externer Restnachweis registriert. Der Abruf musste daher über einen einmaligen externen Ausführungsweg erfolgen, ohne am Produkt etwas zu ändern.

## 5. Ausführungsweg des Live-Abrufs und seine Beweisgrenze

Der einmalige `<prüf-harness>` wurde außerhalb des Repositorys und außerhalb des Installationsverzeichnisses erzeugt. Er:

1. lud die unverändert installierte Produktivassembly der Zielversion,
2. initialisierte dieselbe Betriebsdatenbank über die produktive `DatabaseInitializer`-/`HoldingsSnapshotService`-Kette,
3. verwendete die produktiven Validierungsstandards (98–102 % Volldeckung, maximal 10 Kalendertage Stichtagsalter),
4. instanziierte den produktiven HSBC-Adapter, den produktiven Resolver, das produktive `HttpIssuerEgressGateway` und den nicht-disposablen Gateway-Proxy,
5. rief genau einmal `IssuerAdapterRetrievalService.RetrieveOnceAsync("IE00B4X9L533")` auf.

Damit lief Adapter-Auswahl, echter HTTPS-Egress, XLS-/BIFF-Prüfung und Normalisierung, Pflichtvalidierung sowie SQLite-Persistenzentscheidung durch unveränderte Produktivkomponenten der installierten Version. Der Harness selbst enthielt keine Parser-, Adapter-, HTTP- oder Validierungslogik.

**Beweisgrenze:** Das ist ein realer kopfloser Produktivcode-/Emittentennetz-/Betriebsdatenbank-Nachweis, aber noch kein End-to-end-Aufruf aus dem laufenden IIS-Workerprozess. Ein solcher Aufruf ist in dieser Version strukturell nicht auslösbar, weil Schritt 6 bewusst keine Retrieval-Pipeline verdrahtet. Diese Grenze wird ausdrücklich nicht als erfüllter Schritt-7-Nachweis behauptet.

## 6. Realer HSBC-Live-Abruf

| Zeitpunkt (UTC) | Beobachtung |
|---|---|
| 08:40:21.076 | Harnessstart |
| 08:40:21.249–08:40:21.913 | prozessbezogene TCP-Beobachtung des Harnesses: genau eine ausgehende TCP-Verbindung zu genau einem entfernten HTTPS-Endpunkt; Zustandsfolge `SYN_SENT` → `ESTABLISHED` → `FIN_WAIT1` |
| 08:40:21 etwa | Gatewayprotokoll: `Issuer egress started` für die erwartete HSBC-Download-URL |
| 08:40:21 etwa | Gatewayprotokoll: `Issuer egress completed`, HTTP **200**, **243200 Bytes**, Dauer **650 ms** |
| 08:40:21.870 | Validierungspersistenz: `outcome: rejected`, `violation_code: reference-date-too-old` |
| 08:40:21.906 | Harnessende, Ergebnis `ValidationRejected` |

Die konkrete entfernte Adresse wird aus Hygienegründen nicht abgelegt. Entscheidend ist die Anzahl und Eindeutigkeit der Verbindung, nicht ihre Adresse.

### Positions- und Formatplausibilität

Aus dem persistenten Validierungsereignis:

```json
{
  "coverageKind": "full",
  "coverageProfile": "full",
  "positionCount": 1290,
  "weightSumPercent": 99.99988,
  "referenceDateAgeDays": 23,
  "baselineSnapshotId": null,
  "baselinePositionCount": null,
  "rowCountDeviationPercent": null
}
```

Bewertung:

- Die Datei war kein Bot-Schutz- oder HTML-Fehlerdokument. Sie passierte die produktive OLE-/BIFF-Strukturprüfung und wurde vollständig positionsfähig gelesen.
- `1290` Positionen und `99,99988 %` Gewichtungssumme liegen exakt im plausiblen Bereich der Fixture (`1290`, `99,99988 %`) und innerhalb der Volldeckungsgrenzen 98–102 %.
- Bytezahl `243200` entspricht ebenfalls der Fixture-Provenienz. Da absichtlich kein zweiter Vergleichsdownload erfolgte und der Adapter den Quellhash bei einer Validierungsverwerfung nicht in die Validierungsmetriken schreibt, wird keine Byteidentität behauptet. Die Übereinstimmung ist eine semantische/plausibilisierte, nicht eine hashbewiesene.
- Der Emittenten-Stichtag war **2026-12-09**. Das ist exakt der Fixture-Stichtag, aber zum Live-Zeitpunkt 23 Kalendertage alt.

### Kontrollierte Verwerfung statt Import

Das Ergebnis des Produktivpfads war:

```text
AdapterRetrievalOutcome: ValidationRejected
error: reference-date-too-old
message: issuer reference date is older than 10 calendar days
adapter: hsbc-xls-holdings
```

Persistenter Endzustand unmittelbar danach:

| Tabelle | Zustand |
|---|---|
| `funds` | 2 Zeilen; `IE00B4X9L533` registriert und mit Emittent verknüpft |
| `issuers` | 1 Zeile; `hsbc` / „HSBC Asset Management“ |
| `fund_snapshots` | **0** |
| `snapshot_positions` | **0** |
| `snapshot_validation_events` | 1 Zeile; `rejected`, `reference-date-too-old`, `snapshot_id: null` |

Damit ist bewiesen: Die Pflichtvalidierung hat die real gelieferte, strukturell lesbare, aber veraltete Datei nicht importiert. Die atomare Persistenz zeigt das vollständige Verwerfungsereignis ohne halbe oder erfundene Positionsdaten.

## 7. Egress-Beobachtung: genau ein GET, keine Retries, keine Massenabfrage

- Das produktive Gateway protokollierte genau **einmal** `Issuer egress started` und genau **einmal** `Issuer egress completed`.
- Die prozessbezogene TCP-Stichprobe (10-ms-Raster, unprivilegiert) sah genau **eine** eindeutige entfernte TCP/443-Verbindung des Harnessprozesses. Es entstand keine zweite Verbindung und kein erneuter Verbindungsaufbau.
- Der Adapter führte keine Listen-Abfrage, keinen Scan und keinen zweiten GET aus. Der einzige ausgelöste Zugriff war der dokumentierte holdings-Download für genau die eine ISIN.
- Die Serialisierung ist produktiv durch die Gateway-seitige prozessweite Semaphore erzwungen. Da bewusst nur ein Live-Abruf ausgelöst wurde, entstand keine Warteschlangensituation; die Serialisierung kann an diesem einzelnen Lauf daher architektonisch und am einzigen sequentiellen Start/Ende-Protokoll, nicht an konkurrierender Überlagerung beobachtet werden.
- Methodische Grenze: Die TCP-Stichprobe beobachtet TCP-Verbindungen des Harnessprozesses und keine DNS-/UDP-Pakete oder Kernel-Ebene. Sie ersetzt kein Netzwerkgeräte-Protokoll, ist aber zusammen mit dem Gatewayprotokoll ein belastbarer Nachweis gegen Mehrfach-HTTP-Abrufe.

## 8. Ehrlichkeitsproben und Neustartfestigkeit

Vor dem kontrollierten Recycle wurde die SQLite-Betriebsdatenbank mit der Online-Backup-API in eine kurzlebige Verifikationssicherung kopiert. Anschließend wurde `app_offline.htm` kurz in die Site gelegt und nach Beobachtung der Offline-Wirkung entfernt.

| Zeitpunkt (UTC) | Beobachtung |
|---|---|
| 08:41:45.887 | `app_offline.htm` gesetzt |
| 08:41:45.913 | erste HTTP-503-Probe; ANCM-Offline-Wirkung real |
| 08:41:45.914 | `app_offline.htm` wieder entfernt |
| 08:41:46.626 | HTTP 200 mit `version: 1.0.0-rc-projekt.4` |
| 08:41:46.659 | finaler Health: `status: ok`, `database: ok` |

Vor und nach dem Recycle waren die persistenten Fakten identisch:

- beide registrierten ISIN einschließlich `IE00B4X9L533`,
- Emittentenstamm `hsbc`,
- exakt ein Validierungsverwerfungsereignis mit unverändertem Zeitpunkt, Verletzungscode und Metriken,
- weiterhin keine Snapshots/Positionen, weil kein Import stattgefunden hatte.

Die Ehrlichkeitsproben wurden nach dem Recycle wiederholt:

| Probe | Ergebnis nach dem Recycle |
|---|---|
| Fach-Endpunkt ohne Token | **401 `CLIENT_TOKEN_MISSING`** |
| Fach-Endpunkt mit `update:control` statt `data:read` | **403 `CLIENT_SCOPE_FORBIDDEN`** |
| Fach-Endpunkt mit `data:read` | **200**, konsistent `pending`/`positions: null` |

Das Client-Audit enthält diese Zugriffe clientbezogen: `denied` ohne Client bzw. mit Scope-Ablehnungsgrund und `allowed` für `devin-sonde`; keine Token-Klartexte.

## 9. Bewertung

| Nachweispunkt | Bewertung |
|---|---|
| Release `v1.0.0-rc-projekt.4` vorhanden | erfüllt |
| MCP-gesteuerte Update-Kette rc-projekt.3 → rc-projekt.4 mit Backup, Downtime, Neustart und Health der Zielversion | erfüllt; dritte reale Kettennutzung |
| ISIN registriert über passenden Scope-Client | erfüllt mit `data:read`; Scope-Grenzen 401/403 bestanden |
| Kopfloser realer HSBC-Einzelabruf über Produktivadapter und einziges Gateway | erfüllt in der dokumentierten Harness-Beweisform; kein IIS-in-prozess-End-to-end-Trigger in dieser Version vorhanden |
| HTTP-/Formatverhalten | HTTP 200, echte lesbare XLS-Datei; kein Format-/Bot-Schutz-Befund |
| Positionen plausibel | ja: 1290 Positionen, 99,99988 % Gewichtungssumme |
| frischer Stichtag innerhalb der 10-Tage-Regel | **nein — Quell-Stichtag 2026-12-09, 23 Tage alt** |
| Import erfolgreich | **nein — kontrolliert verworfen** |
| kontrollierte Verwerfung als echter Befund | bestätigt: `reference-date-too-old`, keine Persistenz von Positionsdaten; dies ist ein realer Quellfrische-/Betriebsbefund, nicht ein Formatdefekt |
| genau ein GET, keine Retries, keine Massenabfragen | erfüllt im dokumentierten Beobachtungsrahmen |
| Neustartfestigkeit importierter Daten | nicht prüfbar, weil kein Import stattfand; Neustartfestigkeit der verbliebenen Fakten erfüllt |

## 10. Konsequenzen und Abweichungen

1. **Kein Produkt- oder Parserdefekt nachgewiesen.** Der Adapter las die aktuelle HSBC-Datei vollständig; die Pflichtvalidierung verhielt sich fail-closed exakt wie gefordert.
2. **Echter externer Datenbefund:** HSBC lieferte zum Verifikationszeitpunkt eine Datei mit 23 Tage altem Stichtag. Dadurch ist der erste produktive Bestandsimport fachlich nicht entstanden. Sollte eine mehr als zehntägige Stichtagsalterung bei HSBC normalbetrieblich vorkommen, ist die projektweite 10-Kalendertage-Regel eine bewusste Betriebs- und Anforderungsentscheidung, kein Implementierungsdetail. Diese Entscheidung gehört dem Owner/Projekt; der Verifikationsagent ändert nichts am Produkt.
3. **Kein End-to-end-Retrievaltrigger in rc-projekt.4:** Der Fachvertrag löst weiterhin bewusst keinen Emittentenabruf aus (`issuerRequestTriggered: false`). Der Harness beweist Produktivcode, Gateway, Emittentennetz und Persistenzentscheidung, aber nicht die spätere Lazy-Pipeline aus dem laufenden Webhost. Das bleibt Schritt 7 vorbehalten.
4. **API-Zustand nach der Verwerfung:** Die Fach-Endpunkte antworten weiterhin `pending`/`registered-no-retrieval-pipeline` und `positions: null`. In dieser Schritt-6-Vertragslage ist das wahrheitsgemäß für die nicht verdrahtete Pipeline; eine adaptergesundheitliche Sicht auf das gespeicherte Verwerfungsereignis ist noch nicht Teil des öffentlichen Vertrags.
5. **Neustartnachweis eingeschränkt:** Wegen der Verwerfung gab es keine importierten Positionen, deren Neustartfestigkeit geprüft werden konnte. Registrierung, Emittentenstamm und Verwerfungsereignis überlebten den echten Recycle unverändert.

## 11. Zeitlinie kompakt (UTC)

```text
08:31:41  Release v1.0.0-rc-projekt.4 vorhanden
08:34:57  Health vorher ok/1.0.0-rc-projekt.3
08:34:58  MCP update.check → UpdateAvailable 1.0.0-rc-projekt.4
08:34:58  MCP update.apply confirmDowntime:true gestartet
08:35:08  Download und integritätsgesichertes Pflichtbackup abgeschlossen; Apply antwortet InstallationStarted
08:35:15  app_offline/HTTP 503 beginnt
08:35:18  vollständige Altinstallation move-aside gesichert
08:35:23  Health ok/1.0.0-rc-projekt.4; InstallationOutcomeReconciled; update.check → Idle/NoUpdate
08:37:02  Scope-Proben 401/403; ISIN IE00B4X9L533 über data:read registriert, pending/positions=null
08:40:21  genau ein realer HSBC-GET: HTTP 200, 243200 Bytes, 650 ms
08:40:21  Validierung: 1290 Positionen, 99,99988 %, Stichtag 2026-12-09, 23 Tage alt → reference-date-too-old, kein Import
08:41:45  kontrollierter ANCM-Recycle über app_offline, 503 beobachtet
08:41:46  Health ok/1.0.0-rc-projekt.4; persistente Fakten unverändert; Scope-Proben erneut bestanden
```
