# Release Notes — Fondslupe

Die maschinell erzeugten, versionsgenauen Release Notes entstehen bei jeder Veröffentlichung
durch die Release-Automation (semantic-release) auf der GitHub-Release-Seite. Diese Datei
führt die fachlich redaktionellen Notizen je Entwicklungsschritt.

## Unveröffentlicht — Schritt 7: ISIN-API mit Lazy Loading und ehrlichen Zuständen

### Neu

- **Aktive Lazy-Initial-Retrieval-Pipeline:** Die bisher inerte ISIN-API erzeugt bei einer
  syntaktisch gültigen, datenlosen ISIN genau einen dauerhaft persistierten Erstabrufauftrag
  und antwortet sofort nicht blockierend. Der HTTP-Request führt niemals selbst den
  Emittentenabruf aus.
- **Durable Job-Tabelle mit harter Deduplizierung:** `fund_initial_retrieval_jobs` besitzt
  einen Unique Key auf `fund_id`. Wiederholte oder parallele API-Anfragen und der
  Upgrade-Backfill können daher niemals zwei Erstabrufaufträge für denselben Fonds erzeugen.
- **Ehrliche Zustandsübergänge:** Die API unterscheidet `pending`, `in-progress`, `available`,
  `stale`, `failed` und `unsupported` aus persistenten Fakten. `positions` und Snapshot-
  Metadaten bleiben ohne validen Snapshot ausdrücklich `null`; inkonsistente Erfolgs-/Datenlagen
  werden als Fehler offengelegt statt ergänzt.
- **Serieller Hintergrund-Worker:** Ein einzelner Worker recovert beim Start unterbrochene
  `running`-Aufträge, backfillt vor dem Milestone registrierte datenlose Fonds genau einmal
  und führt Aufträge nacheinander über den Schritt-6-Adapterausführungspfad aus. Terminal
  fehlgeschlagene Erstabrufe werden nicht implizit als Dauerretry erneut ausgeführt.
- **Vollständige Belegausgabe:** Status- und Holdings-Antworten enthalten bei validen
  Snapshots Positionen, Emittenten-Stichtag, tatsächlichen Abrufzeitpunkt, Quelle,
  Coverage, Content-Hash und die maschinellen Validierungsmetriken des akzeptierten
  Validierungsereignisses. Optionale Quellfelder bleiben unverändert `null`.
- **Kontrollierte Fehlerzustände:** Adapter-Timeout, Verbindungsfehler, Formatänderung und
  Validierungsablehnung erzeugen `failed` mit stabilem Reason-Code und ohne Partialbestand;
  nicht unterstützte ISIN konvergieren ohne Netzabruf zu stabilem `unsupported`.
- **Netzunabhängige Vertrags- und Fehlerinjektionstests:** Fixture-Gateway-Barriere,
  Parallelanfragen, widerrufene Tokens, fehlende Scopes, Upgrade-Backfill, Prozessabbruch
  nach Registrierung und Prozessabbruch mitten im blockierten Emittentenabruf werden
  automatisiert geprüft. Dabei entsteht kein externer Netzaufruf.
- **Konsumenten- und Betriebsdokumentation aktualisiert:** `docs/help/isin-api-vertrag.md`
  beschreibt Zustände, Reason-Codes, Beispielantworten, Fehlersemantik, Neustart- und
  Upgradeverhalten; die neue Betriebspause `Fondslupe:InitialRetrieval:Enabled` ist in den
  Konfigurationsreferenzen dokumentiert.

### Bewusste Grenze dieses Milestones

Der Erstabruf bleibt auf den bisher verifizierten HSBC-Adapterumfang beschränkt. Ein
regelmäßiger Tageslauf, weitere Emittentenadapter und automatische Issue-Erstellung sind
weiterhin spätere Schritte. Ein terminaler `failed`-Erstabruf wird aus Datenwahrheitsgründen
nicht still wiederholt; eine spätere manuelle oder geplante Wiederanlaufstrategie ist bewusst
nicht Teil dieses Milestones.

### Bekannte ausstehende externe Verifikationen

- Reale einmalige HSBC-Verifikation der ISIN `IE00B4X9L533` auf der Testinstanz nach dem
  Owner-Merge: Nachweis des geforderten Übergangs `pending` → `available` mit genau einem
  bewussten Gateway-Abruf, ohne Mehrfach- oder Massenabfragen und mit Prüfung der tatsächlichen
  Format-/Stichtagslage. Ein kontrollierter `failed`-Zustand wäre eine ehrliche Zwischenfeststellung,
  aber keine Erfüllung dieses externen Akzeptanznachweises.

## Unveröffentlicht — Schritt 6: Adapter-SPI und HSBC-Verifikationsadapter

### Neu

- **Adapter-Plugin-Architektur:** `IIssuerHoldingsAdapter`-SPI mit maschinell lesbarer
  Selbstbeschreibung (Adaptername, Emittenten-Schlüssel/Anzeigename, Quellentyp, Quellen-URL,
  Deckungsart, Adapterversion) unter `src/Fondslupe.Web/Adapters/`.
- **Einzige Emittenten-Egress-Gateway-Stelle:** `HttpIssuerEgressGateway` ist der einzige
  Produktivort mit direktem HTTP-Client — HTTPS ohne Userinfo, keine Redirects, keine Retries,
  32-MiB-Antwortbegrenzung, prozessweite Serialisierung gegen parallele Massenabfragen und
  Protokollierung von Start, Status, Bytes und Dauer jedes Abrufs.
- **HSBC-Verifikationsadapter:** Normalisiert das real aufgezeichnete HSBC-XLS für
  `IE00B4X9L533` vollständig (1290 Positionen, Stichtag 2026-12-09) in das einheitliche
  Positionsmodell. Ticker, Sektor und Asset-Klasse werden von HSBC nicht geliefert und bleiben
  durchgehend leer; positionsweise fehlende ISIN-/Länderangaben bleiben ebenfalls leer.
- **Emittentenerkennung ohne Schätzung:** Der Resolver wählt nur Adapter, die eine ISIN
  ausdrücklich unterstützen; unbekannte Emittenten werden ohne Netzaufruf `unsupported`,
  Mehrdeutigkeit ist ein fail-closed-Konfigurationsfehler.
- **Kontrollierte Fehler statt Teilschätzungen:** `invalid-format`, `changed-columns`,
  `missing-reference-date`, `empty-table`, `http-error-status`, `egress-timeout` und weitere
  stabile Fehlercodes; jeder Fehler erzeugt höchstens einen Gateway-Abruf und verändert
  vorhandene gültige Snapshots nie.
- **Kopfloser Ausführungspfad:** `IssuerAdapterRetrievalService` ist produktiv verdrahtet,
  protokolliert Auslösung und Ergebnis und übergibt an die Pflichtvalidierung/append-only-
  Persistenz. Die Aktivierung über Lazy-Loading bleibt Schritt 7 vorbehalten.
- **Statischer Architekturscan:** Konventionstests weisen nach, dass keine Adapterdatei neben
  dem Gateway eigene Netzclients, Sockets oder Prozess-Downloads aufbaut.
- **Fixture mit dokumentierter Herkunft:** Original-XLS mit Provenienz-JSON (Quell-URL,
  Aufzeichnungszeitpunkt, HTTP-Status, SHA-256) sowie mechanisch abgeleitete, deklariert
  mutierte Strukturfixtures; automatisierte Tests sind vollständig netzunabhängig.
- **Geprüfte Community-Referenz:** `ucits-etf-issuer-holdings` (MIT) dokumentiert bewertet —
  Konzeptübernahme (einheitliches Modell, Provenienz, `null` statt Schätzung, Fixture-Tests),
  begründete Nichtübernahme von Emittenten-Durchprobieren, Stale-Cache/Retry und
  Normalisierungserfindungen; keine Abhängigkeit, keine Codeübernahme.

### Bewusste Grenze dieses Milestones

Der Adapter ist ein Verifikationsadapter für genau eine explizit belegte ISIN. Lazy-Loading,
Tageslauf und weitere Emittenten folgen in späteren Schritten; die reale Live-Verifikation
gegen HSBC auf der Testinstanz ist externer Restnachweis.

### Bekannte ausstehende externe Verifikationen

- Reale einmalige HSBC-Verifikation auf der Testinstanz nach dem Owner-Merge: ein einzelner
  bewusster Abruf über die Gateway-Stelle mit Beobachtung von Erreichbarkeit/Bot-Schutz-Lage,
  Format und Stichtagsfrische sowie Nachweis, dass keine Mehrfach- oder Massenabfragen entstehen.

## Unveröffentlicht — Schritt 5: ISIN-API-Vertrag ohne echte Emittentenabrufe

### Neu

- **Geschützte maschinelle ISIN-API:** `GET /api/funds/{isin}/holdings` und
  `GET /api/funds/{isin}/status` nutzen die bestehende Client-Sicherheits-Pipeline mit
  Bearer-Token und Scope `data:read`. Ablehnungen wegen fehlendem Scope, Widerruf oder
  gesperrtem Clientstatus folgen den bestehenden 401/403- und Audit-Regeln.
- **Persistente Wunschregistrierung:** Eine syntaktisch gültige, bislang unbekannte ISIN
  wird genau einmal in der bestehenden SQLite-Fondstabelle als gewünscht registriert.
  Wiederholte und parallele Anfragen erzeugen keine Duplikate; die Registrierung überlebt
  einen Prozessneustart.
- **Ehrliche Vertragszustände:** Ohne realen validierten Snapshot antwortet die API
  nicht blockierend mit `state = "pending"` und
  `reasonCode = "registered-no-retrieval-pipeline"` mit `holdingsAvailable = false`.
  `positions` beziehungsweise `latestSnapshot`/`snapshot` bleiben ausdrücklich `null`;
  ein leerer Datenbestand wird nicht als Portfolio ausgegeben.
- **ISIN-Prüfung vor Persistenz:** Form und Luhn-Prüfziffer werden geprüft. Ungültige
  Werte erzeugen `400` mit `INVALID_ISIN` und weder Registrierung noch Folgeverarbeitung.
- **Kein Emittentennetz und kein Hintergrundauftrag:** Der Milestone besitzt nur eine
  inerte zukünftige Retrieval-Naht. Die API stößt keinen Emittentenabruf, kein
  Adapter-Lazy-Loading und keinen Hintergrund-Erstabruf an und behauptet keinen
  adapterbasierten `unsupported`-Endzustand.
- **Wahrheitsgemäße Snapshot-Ausgabe:** Existiert ausnahmsweise bereits ein realer
  validierter Snapshot, werden nur dessen persistente Metadaten und Positionen ausgegeben;
  fehlende optionale Positionsfelder werden nicht ergänzt.
- **Kontrollierte Persistenzfehler:** Kann die Datenhaltung die Registrierung oder
  Auswertung nicht abschließen, antwortet die API mit `503` und
  `FUND_STORE_UNAVAILABLE`, statt einen fachlichen `pending`-Zustand vorzutäuschen.
- **Konsumentenvertrag dokumentiert:** `docs/help/isin-api-vertrag.md` beschreibt
  Grundfelder, Beispielantworten, Fehlersemantik und die ausdrückliche Milestone-Grenze.

### Bewusste Grenze dieses Milestones

Diese Zwischenversion ist ein Vertragsmeilenstein und keine fachlich nutzbare
Holdings-Datenquelle. Es gibt weiterhin keine Emittentenadapter, keine echte
Lazy-Loading-Pipeline, keinen automatischen Tageslauf und keine automatische
Issue-Erstellung.

### Bekannte ausstehende externe Verifikationen

- Reale Aktualisierung der bereitgestellten Testinstanz auf diesen Schrittstand nach dem
  Owner-Merge sowie Nachweis der Registrierungs- und Wiederholungsabfrage durch einen
  berechtigten Testclient ohne Emittentennetzzugriff.

## Unveröffentlicht — Schritt 4: Snapshot-, Validierungs- und Zustandskern

### Neu

- **Append-only-Holdings-Historie:** SQLite-Migration für Emittenten, Fonds,
  validierte Snapshots, Positionen und Validierungsereignisse. Gültige Snapshots werden
  nicht überschrieben; Updates und Deletes der Snapshot-, Positions- und
  Validierungstabellen werden zusätzlich durch Datenbank-Trigger abgelehnt.
- **Vollständige Snapshot-Provenienz:** Jeder gültige Bestand enthält Emittenten-Stichtag,
  Abruf- und Importzeitpunkt, Quellenschlüssel/Quellen-URL, kanonischen Voll- oder
  Teildeckungsausweis, Positionsanzahl und Inhaltshash. Positionen behalten ihre
  Quellreihenfolge sowie — soweit geliefert — ISIN, Name, Ticker, Gewicht, Land, Sektor,
  Währung und Asset-Klasse; fehlende optionale Angaben bleiben leer.
- **Idempotente Wiederholverarbeitung:** Exakt gleiche fachliche Quellinhalte erzeugen
  kein zweites Snapshot, werden aber als erfolgreiche Validierung protokolliert und
  zählen als Erneuerungslauf. Geänderte Quelldaten erzeugen einen neuen Snapshot, ohne
  die frühere Historie zu verändern.
- **Pflichtvalidierung:** Leere Positionslisten, fehlende Quelle, zukünftige oder zu alte
  Emittenten-Stichtage, Gewichtssummen außerhalb der inklusiven Volldeckungsgrenzen
  98–102 % und verdächtige Zeilenzahländerungen werden verworfen. Verwerfungen sind als
  maschinell lesbare Validierungsereignisse mit Verletzungscode und Metrik-JSON sichtbar.
- **Deterministische 50-%-Zeilenregel:** Die Entscheidung nutzt exakt die ganzzahlige
  Ungleichung `2 × abs(neu − referenz) > referenz`; nur die Anzeige wird auf zwei
  Nachkommastellen gerundet. Beim ersten validen Snapshot entfällt die Regel mangels
  Basis, exakt 50 % ist zulässig, streng mehr als 50 % wird als
  `suspicious-row-count-change` abgelehnt. Teildeckung vergleicht nur innerhalb derselben
  Quelle und desselben Teildeckungsprofils.
- **Explizite Datenwahrheitszustände:** `pending`, `available`, `unsupported` und
  `stale` werden aus persistenten Fakten abgeleitet. `stale` entsteht frühestens an der
  konfigurierten 72-Stunden-Grenze ohne erfolgreichen validierten Erneuerungslauf, nicht
  bereits bei einem einzelnen Validierungsfehler.
- **Atomare Importe:** Jeder Import läuft in einer unmittelbaren SQLite-Transaktion.
  Datenbankfehler oder ein Prozessabbruch vor dem Commit hinterlassen keinen halb
  geschriebenen gültigen Snapshot; verworfene Bestände ersetzen den letzten gültigen
  Stand nicht.
- **Konfigurierbare Schwellen mit Abnahme-Defaults:**
  `Fondslupe:SnapshotValidation` enthält standardmäßig 98/102 %, 10 Kalendertage und
  72 Stunden. Ungültige Werte schlagen früh fehl.

### Bewusste Grenze dieses Milestones

Der Kern ist intern. Es existieren noch keine öffentliche ISIN-API, keine
Emittentenadapter, kein Lazy-Loading und kein Tageslauf; deshalb entstehen allein durch
den Anwendungsbetrieb noch keine echten Bestände.

### Bekannte ausstehende externe Verifikationen

- Reale Aktualisierung der bereitgestellten Testinstanz auf diesen Schrittstand nach dem
  Owner-Merge.
- Reales Kalendergatter des späteren automatischen Tageslaufs; dieses ist ausdrücklich
  den Aktualisierungsschritten beziehungsweise der Endverifikation vorbehalten.

## Unveröffentlicht — Schritt 3: Einheitliche Client-Sicherheit, CLI-Provisionierung und Updatezugang

### Neu

- **Persistente maschinelle Clients:** SQLite-Migration für Clients, explizite Scopes,
  optionale exakte IP-/CIDR-Regeln, Lebenszyklus (`active`/`revoked`/`deleted`),
  Rotations- und Nutzungszeitpunkte sowie append-only Client-Auditdaten.
- **Einmalige opake Tokens:** 256 Bit kryptografische Entropie, einmalige Klartextanzeige
  ausschließlich bei `create`/`rotate`, SHA-256-Hashspeicherung und konstantzeitiger Vergleich.
  Rotation, Sperrung und Löschung wirken bei der unmittelbar folgenden Anfrage.
- **Lokale kopflose Client-Verwaltung:** Die Serveranwendung enthält die Unterbefehle
  `clients create/list/set-scopes/set-ip-rules/revoke/rotate/delete`. Sie nutzt nur lokalen
  Prozess-/Dateizugriff, öffnet keinen Netzwerklistener und erzeugt keine entfernte
  Verwaltungs-API.
- **Serverseitige Scope-Matrix ohne implizite Rechte:** `data:read`, `analysis:read`,
  `update:control`, `operations:read`, `operations:control` und `admin` sind getrennte
  Rechte; neue Endpunktgruppen bleiben für bestehende Clients gesperrt.
- **Geschützte Update-HTTP-API:** `GET /api/update/status`, `POST /api/update/check`,
  `POST /api/update/apply` und `GET /api/update/history` erfordern `update:control` und
  delegieren ohne eigene Update-Logik an die Schritt-2-Orchestrierung. Die manuelle
  Auslösung führt die kontinuierlich gesperrte Kette Prüfung → Download/Integritätsprüfung
  → Pflichtbackup → Anwendung aus.
- **MCP-Updatezugang:** Streamable-HTTP-Endpunkt `/mcp` mit exakt den Werkzeugen
  `update.status`, `update.check`, `update.apply` und `update.history`, ohne zweite
  Tokenwelt und ohne Datenanalyse-/Operations-Werkzeuge in diesem Schritt.
- **Vollständige Client-Auditierung:** schreibende CLI-Verwaltung sowie erlaubte und abgelehnte HTTP-/MCP-Zugriffe
  enthalten Oberfläche, logischen Endpunkt (bei MCP einschließlich Toolname), Client-Zuordnung,
  Zeitpunkt, Ergebnis und Grund — niemals Token-Klartext.
- **Paket-Smoke für die CLI:** Die Windows-/Linux-Paket-Smoke-Tests erzeugen und listen
  einen Client aus dem ausgelieferten Paket und prüfen, dass Listen keine Tokenmaterialien
  offenbaren.

### Bekannte ausstehende externe Verifikationen

- Installation der ersten agentenfähigen Pre-Release-Version auf der bereitgestellten
  Testinstanz, reale MCP-Registrierung beim Agenten sowie echte `update.status`/`update.check`-Antworten.
- Echter Milestone-Update-Nachweis über MCP von einer bekannten installierten Vorversion
  auf ein späteres echtes Pre-Release inklusive Backup-, Health- und Versionsnachweis.

## Unveröffentlicht — Schritt 2: Persistenz, Backup und Update-Orchestrierung

### Neu

- **Persistenter Kopfkern:** Die SQLite-Betriebsdatenhaltung erhält Migrationen für
  updatebezogene Einstellungen und append-only Verlaufsdaten; erneute Starts behalten
  Betriebsdaten und wenden Migrationen idempotent an.
- **Integritätsgesicherte Backup-/Restore-Kette:** Online-SQLite-Backups mit Manifest
  (SHA-256, Größe, Zeitpunkt, Migrationsstand); Restore ausschließlich in eine isolierte
  Wiederherstellungsdatenbank ohne Überschreibung von Quelle oder Backup.
- **Anwendungseigene Update-Orchestrierung:** `msTools.Updater` 0.11.0-rc.8 ist hinter
  einer kopflosen Anwendungsgrenze gekapselt. Release-Prüfung, Download/Integritätsprüfung
  und Anwendung sind getrennte maschinell lesbare Operationen mit stabilen
  Anwendungsfehlercodes, serialisiertem Lock-Verhalten, kontrolliertem Reset veralteter
  Locks und SQLite-Auditverlauf.
- **Pflicht-Backup vor Update-Anwendung:** Schlägt das Backup fehl, startet das Update
  nicht (`UPDATE_BACKUP_FAILED`).
- **Rollbackfähige Selbst-Update-Installation:** Das Installationsskript sichert das
  vollständige bisherige Anwendungsverzeichnis per Move-aside, prüft Neustart und exakte
  Zielversion über den Health-Endpunkt und stellt bei Fehlschlag Anwendungsdateien sowie
  das integritätsgeprüfte SQLite-Backup wieder her. Ein prozessübergreifender
  Operationsmutex und der frische msTools-Installationslock verhindern parallele
  Updateoperationen im noch unentschiedenen Installationsfenster; der atomar geschriebene
  Installationsergebnis-Marker wird rollback-sicher und nicht-dupliziert in den
  SQLite-Verlauf reconciliert.
- **Konfigurierbarer automatischer Self-Update-Impuls:** Aktivierung, UTC-Zeitplan/Intervall
  und Release-Kanal (`prerelease`/`stable`) sind installationslokal konfigurierbar. Der
  Impuls nutzt denselben Orchestrierungskern wie spätere manuelle Zugänge, auditiert die
  Auslöseart und wiederholt Fehlschläge nicht in einer Schleife. Es wird bewusst keine
  ungeschützte öffentliche Update-Steuerung geöffnet.
- **Reproduzierbare Updater-Paketquelle:** Die fixierte `msTools.Updater`-Version wird über
  die versionierte repo-lokale `.nupkg`-Quelle ohne Zugangsdaten aufgelöst.
- **Plattformbewusste Neustartabstraktion:** IIS/ANCM- und systemd-Neustartmodelle sind als
  maschinenunabhängige Pläne hinter derselben Orchestrierung prüfbar.

### Bekannte ausstehende externe Verifikationen

- Der reale Update-Nachweis wird nicht in diesem Schritt erzeugt: Nach Owner-Merge entsteht
  zunächst das installierte Pre-Release; die nicht-zirkuläre reale Aktualisierung dieses
  Pre-Releases auf ein späteres Stable-Release bleibt externer Restnachweis der folgenden
  Milestones beziehungsweise Schritt 19.
- Der reale nächtliche Self-Update-Betrieb auf der produktiven Testinstallation beginnt
  erst nach Berechtigung durch die einheitliche Client-Sicherheit und reale Installation.

## Unveröffentlicht — Schritt 1: Auslieferungs- und Betriebsgrundgerüst mit Health

### Neu

- **Grundgerüst der Anwendung** (.NET `net10.0`, Blazor Server): Start ohne vorkonfigurierte
  Secrets, idempotente und transaktionierte SQLite-Migration der Betriebsdatenhaltung,
  anonymer `/health`-Endpunkt mit Status, Paketversion, Commit-SHA und Datenbankzustand.
- **Loopback-only-Standardbindung** (`127.0.0.1`/`::1`, Port 5080); eine bewusste LAN-Bindung
  erfordert eine dokumentierte Konfigurationsentscheidung und erzeugt sichtbare Warnhinweise
  in Betriebsausgabe und Installationsdokumentation.
- **CI mit verbindlichen Pflichtcheck-Kontexten** `pr-static-quality`, `pr-build-test`,
  `pr-security-scan`, `pr-package-smoke`; Build, netzunabhängige Tests mit Coverage-Gate,
  Abhängigkeits-Sicherheitsprüfung inklusive transitiver Pakete, reproduzierbare Paketierung
  und Smoke-Ausführbarkeit.
- **Versionierte Windows-/Linux-Pakete** (self-contained, ohne SDK auf dem Zielsystem lauffähig)
  bereits als Artifacts in jedem Draft-PR — mit vollständiger paketinterner
  `release-metadata.json` (Schema-Version, Produktname, Version, Commit-SHA, Build-UTC,
  Runtime-Identifier, Paketformat, Update-Kanal) und denselben Installations-/Update-Skripten
  wie spätere Release-Assets.
- **`update.json`-Vertrag** (msTools.Updater-GitHub-Quelle, verbindlich gegen
  msTools.Updater 0.11.0-rc.8 verifiziert): schema-geprüfte Manifest-Kandidatenform in
  der Entwicklungs-CI; Generator bricht bei fehlenden oder inkonsistenten Pflichtfeldern
  hart ab (durch Fehlerinjektionstests belegt).
- **Release-Automation**: Pre-Release bei Merge nach `staging`, Stable-Release bei Promotion
  nach `main` (semantic-release, conventional commits; `docs`/`chore`/`plan` ohne Versionsbump).
- **Git-Hooks** (dokumentiert aktivierbar): Schutz geschützter Branches, Qualitätschecks
  gegen unfertige Implementierungen.
- **Erste Installationsanleitung** mit vollständiger Installations-/Dienstbetrieb-Matrix für
  Windows/IIS und Linux/systemd inklusive Watchdog-Einordnung, Reverse-Proxy-/Loopback-Härtung,
  Verifikationsprofilen W/L und redigierter Testinstanz-Fähigkeitenmatrix.

### Bekannte ausstehende externe Verifikationen

- Reale Pre-Release-Erzeugung beginnt mit dem Owner-Merge dieses Milestones.
- Reale Ausführbarkeit der Erstinstallation auf einer sauberen Testinstanz ist der
  Endverifikation (Schritt 19) vorbehalten; die Entwicklungsverifikation auf der lokalen
  Testinstanz (Profil W) erfolgt in diesem Schritt aus CI-Artifacts.
- Profil L (Linux/systemd) existiert noch nicht als reale Umgebung; Linux-Nachweise entstehen
  vorbereitend runnerbasiert in der CI.
