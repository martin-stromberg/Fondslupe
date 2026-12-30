# Bestandsaufnahme: Fondslupe

**Stand:** 29.12.2026  
**Untersuchter Branch:** `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie`  
**Eingaben:** `requirement.md`, `integration.md`, `todo.md`, der tatsächliche Git- und Dateistand des Repositorys sowie lesbare lokale Referenzstände von FinanceManager und Pattern-Collection. Die ignorierte Eingabedatei `issue.md` wurde nicht erneut inhaltlich ausgewertet.

## Kurze Zusammenfassung

Das Repository `martin-stromberg/Fondslupe` ist öffentlich, mit MIT-Lizenz versehen und fachlich bereits sehr detailliert beschrieben, befindet sich implementierungsseitig aber noch im Greenfield-Zustand. Versioniert sind aktuell nur `README.md` und `LICENSE`; die Projektunterlagen unter `docs/projects/task/...` sowie die minimale `.gitignore` liegen noch uncommitted im Arbeitsstand. Es gibt keine .NET-Solution, keine Projekte, keinen Quellcode, keine Tests, keine Fixtures, keine Build-/CI-/Release-Workflows, keine Git-Hooks und keine Installationsunterlagen.

Die Anforderung beschreibt bereits verbindlich die fachliche API, Zustände, Scopes, Adapter-, Snapshot-, UI-, MCP- und Update-Anforderungen sowie inzwischen 26 Akzeptanzkriterien einschließlich der Milestone-Draft-PRs, der GitHub-Projects-Fortschrittsverwaltung, des automatischen Self-Updates und der produktiven Update-Kette. Als Referenzquellen sind eine FinanceManager-Arbeitskopie und eine Pattern-Collection-Arbeitskopie lokal erreichbar. Beide enthalten wiederverwendbare Konventionen für .NET-/Blazor-/SQLite-Aufbau, Token- und MCP-Verwaltung, Update-Integration, CI-/Release-Pipeline, Git-Hooks und Webserver-/Betriebsinstallation. Eine lokale Kopie des in der Anforderung genannten Community-Projekts `ucits-etf-issuer-holdings` wurde nicht gefunden.

Die zentralen Lücken sind daher nicht nur einzelne Bausteine, sondern die vollständige technische Grundlage: Solution und Projektstruktur, Persistenz, HTTP-API, UI, Adapter-SPI und Emittenten-Adapter, Fixture-Tests, Authentifizierung/Autorisierung, MCP, Hintergrundaktualisierung, Update-Integration, CI-/Release-Automatisierung, Installationsanleitung und Repository-Hygiene-Dateien fehlen.

## Befunde

### 1. Repository-, Git- und Dokumentationsstand

| Bereich | Befund | Nachweis |
|---|---|---|
| Sichtbarkeit/Lizenz | Das entfernte Repository ist öffentlich, besitzt die MIT-Lizenz und `main` als Standardbranch. | GitHub-Metadaten; `LICENSE` |
| Versionierte Dateien | Im aktuellen Commit sind nur `README.md` und `LICENSE` enthalten. | `git ls-files` |
| Arbeitsstand | Zusätzlich vorhanden, aber noch nicht versioniert: `.gitignore` und die Projektdateien `requirement.md`, `integration.md`, `todo.md` sowie dieses `inventory.md`. | `git status` |
| Ignorierte Eingabe | `issue.md` ist durch `.gitignore` ausgenommen und wurde als bereits verarbeitete Eingabe nicht erneut inhaltlich ausgewertet. | `.gitignore` |
| `.gitignore` | Die Datei enthält nur den Eintrag `issue.md`; es existieren noch keine Ignore-Regeln für .NET-, Build-, Test-, IDE- oder Betriebsartefakte. | `.gitignore` |
| Branches | `main` und `staging` existieren lokal und remote und stehen auf demselben Commit. Der Task-Branch existiert lokal und hat keinen Upstream. | `git branch`, `git ls-remote`, `git status` |
| Commit-Historie | Die Historie besteht aus einem initialen Projektbeschreibungs-Commit und einem MIT-Lizenz-Commit. | `git log` |
| Tags/Releases | Es sind keine Git-Tags und keine GitHub-Releases vorhanden. | `git tag`, GitHub-Release-Abfrage |
| GitHub-Actions | Das entfernte Repository enthält keine Workflow-Definitionen; es existieren keine Workflow-Runs. | GitHub-Actions-Abfrage |
| Branch-Schutz | `main` und `staging` sind geschützt. Beide verlangen aktuell einen approving Review mit Code-Owner-Review und aktuelle Branches; erforderliche Statuschecks sind derzeit keine konfiguriert. | GitHub-Branch-Protection-Abfrage mit ausreichender Berechtigung |
| Issue-Lage | Issue #1 zum vorliegenden Konzept ist offen; weitere Issues wurden nicht gefunden. | GitHub-Issue-Abfrage |
| Integrationsziel | Das Ziel für die Umsetzung ist `staging`; ein Upstream-Abgleich ist laut Projektverfolgung noch nicht durchgeführt. | `integration.md` |
| Projektfortschritt | Anforderung ist erstellt; Bestandsaufnahme, Projektplan und alle späteren Schritte sind im Tracking noch offen beziehungsweise im Entstehen. | `todo.md` |

### 2. Vorhandene fachliche Beschreibung ohne vorhandene Implementierung

| Thema | Inhaltlich dokumentiert | Implementierungsstand |
|---|---|---|
| Kern-API | `GET /api/funds/{isin}/holdings`, `GET /api/funds/{isin}/status`, `GET /api/funds/{isin}/history`, `GET /api/funds/{isin}/changes` sind in `requirement.md` beschrieben. | Keine Controller, Minimal APIs, DTOs, Routen oder OpenAPI-Contracts vorhanden. |
| Betriebs-API | `GET /api/adapters/health` und nicht authentifiziertes `GET /health` sind gefordert. | Keine Implementierung vorhanden. |
| Fachzustände | `available`, `pending`, `unsupported`, `stale` sind verbindlich benannt. | Keine Enums, State-Machine oder Persistenz vorhanden. |
| Scopes | `data:read`, `analysis:read`, `update:control`, `admin` sind verbindlich benannt. | Keine Scope-Definitionen, Policy-Prüfung oder Client-Zuordnung vorhanden. |
| Lazy Loading | Unbekannte ISIN werden registriert, Erstabruf läuft asynchron, API antwortet zunächst `pending`. | Keine Registrierung, Hintergrundverarbeitung oder Auftragswarteschlange vorhanden. |
| Snapshot-Historie | Append-only-Snapshots mit Emittenten-Stichtag, Abrufzeitpunkt, Quelle und Teildeckungs-Ausweis sind gefordert. | Kein Datenmodell, keine Datenbank, keine Migrationen vorhanden. |
| Validierung | Zeilenzahl, Gewichtssumme und Datenstand-Frische sind als Prüfmetriken benannt. | Keine Validierungsbausteine und keine quantifizierten Schwellwerte vorhanden. |
| Emittenten-Adapter | Plugin-Schnittstelle für Erkennung, Abruf, Normalisierung und Selbstbeschreibung ist gefordert. | Keine Adapter-SPI, keine Adapter, keine Emittenten-Erkennung vorhanden. |
| Erste Verifikationsfälle | HSBC, iShares/BlackRock, JPMorgan und BNP sind mit Beispiel-ISIN und bekannten Zugangsproblemen beschrieben. | Keine Fixtures, Parser oder Live-Zugriffsschicht vorhanden. |
| iShares-ID-Cache | ISIN→Produkt-ID persistent cachen und erst bei Abruf-Fehlschlag invalidieren. | Kein Cache-Modell oder Invalidierungslogik vorhanden. |
| Benutzer-Bootstrap | Bei leerer Datenbank Umleitung zur Registrierung; erster Benutzer wird Administrator; danach geschlossene öffentliche Registrierung. | Keine UI, kein Identity-/Benutzerbestand, keine Routen vorhanden. |
| Client-Verwaltung | Clients als getrennte maschinelle Objekte mit opaken Tokens, Hash-Speicherung, Scopes, optionaler IP-Einschränkung, Rotation, Sperrung und Nutzungsanzeige. | Kein Client-Modell, keine Token-Infrastruktur, keine Verwaltungsoberfläche vorhanden. |
| Master-Schalter | Netzabrufe müssen im deaktivierten Zustand vollständig unterbleiben; gespeicherte Daten bleiben lesbar. | Keine Anwendungssteuerung oder Statusspiegelung vorhanden. |
| ISIN-Verwaltung | Liste, Hinzufügen, Sperren und Löschen inklusive Historie sind gefordert. | Keine Verwaltungsoberfläche oder Persistenz vorhanden. |
| Update-Prozess | `msTools.Updater` soll von Beginn an über ein Adaptermuster integriert werden; Status und Verlauf in UI/MCP. | Keine Update-Integration, keine Release-Prüfung, keine Manifeste vorhanden. |
| MCP | MCP ist als weitere Oberfläche derselben Authentifizierungs- und Autorisierungsinfrastruktur gefordert; Update-Steuerung und Datenanalysen sind vorgesehen. | Kein MCP-Endpunkt, keine Tools, keine Auditierung vorhanden. |
| Skill-Paket | Downloadbares Zip mit Agenten-Skill ist gefordert. | Kein Skill-Inhalt, keine Paketierung, keine UI vorhanden. |
| Issue-Automatik | Bei unbekanntem Emittenten automatisches Adapter-Issue über beschränktes GitHub-Token. | Keine Implementierung; das Token liegt erwartungsgemäß nicht im Repository. |
| Backup/Export | Ein einfacher Export-/Backup-Weg der Datenbank ist gefordert; Snapshot-Historie soll geschützt sein. | Keine Persistenz und kein Exportweg vorhanden. |

### 3. Codebereiche, Schnittstellen und Konventionen im vorliegenden Repository

| Bereich | Befund |
|---|---|
| Produktivcode | Nicht vorhanden; keine `.cs`-, `.razor`-, `.csproj`-, `.sln`- oder `.slnx`-Dateien. |
| Projektstruktur | Keine Ordner für `src`, Tests, Tools, Adapter, Fixtures, Scripts oder Dokumentation außerhalb der vorhandenen Projektakte. |
| API-Schnittstellen | Nur fachlich in `requirement.md` beschrieben; keine technische Schnittstellendefinition im Code. |
| Interne Schnittstellen | Keine Interfaces, Services, Repositories, Adapterverträge oder DTOs vorhanden. |
| Persistenz | Kein DbContext, kein Schema, keine Migrationen, keine SQLite-Datei im Repository. |
| UI | Keine Blazor- oder sonstige UI vorhanden. |
| Konventionen im eigenen Repository | `README.md` nennt den Workflow Feature-Branch → Pull Request nach `staging` → CI → Promotion nach `main`; darüber hinaus existieren keine verbindlichen Coding-, Test-, Commit- oder Dokumentationsrichtlinien im Repository. |
| Sprache der vorhandenen Dokumentation | README und Projektunterlagen sind überwiegend deutsch. |
| Lizenz | MIT-Lizenz, Copyright 2026. |
| Repository-Hygiene | `.editorconfig`, `.gitattributes`, `global.json`, `NuGet.config`, `Directory.Build.props`, `package.json`, `release.config.js` und vergleichbare Basiskonfigurationen fehlen. |
| Git-Hooks | Kein `.githooks`-Verzeichnis und kein konfigurierter `core.hooksPath` im vorliegenden Repository. |
| GitHub-Metadaten | Kein `.github`-Verzeichnis; folglich keine Workflows, Composite Actions, Dependabot-Konfiguration oder Issue-/PR-Templates. |

### 4. Tests, CI und Release

| Bereich | Befund |
|---|---|
| Tests | Keine Unit-, Integrations-, UI-/E2E- oder Fixture-Tests vorhanden. |
| Testinfrastruktur | Keine Testprojekte, keine Testkonventionen, keine Coverage-Konfiguration, keine Fixture-Verzeichnisse. |
| Netzunabhängigkeit | Die Anforderung verlangt fixture-basierte Tests ohne Netzzugriff; dafür existieren noch weder aufgezeichnete Emittenten-Antworten noch Test-Doubles. |
| CI für Pull Requests | Nicht vorhanden. |
| CI nach `staging` | Nicht vorhanden. |
| Promotion/Backmerge | Keine Automatisierung für `staging`→`main` oder `main`→`staging` vorhanden. |
| Security-Scanning | Keine Dependabot-Konfiguration, kein NuGet-Vulnerability-Scan, kein Secret-Scan vorhanden. |
| Release-Versionierung | Keine semantic-release-Konfiguration, keine Versions-Skripte, keine Tags. |
| Release-Artefakte | Keine Build-and-Package-Automatisierung für Windows/Linux, keine selbst enthaltenen Publish-Zips, keine `update.json`, keine `release-metadata.json`. |
| Release-Reparatur | Kein Mechanismus zum erneuten Hochladen fehlender Release-Assets vorhanden. |
| Installationsdoku | Keine Installations- oder Betriebsanleitung im Repository. |
| Verifikation | Keine Verifikationsregister, Testinstanz-Nachweise oder abgeschlossenen Akzeptanznachweise im Repository. |

### 5. Lokale .NET-/SDK-/Build-Gegebenheiten

Diese Angaben beschreiben nur Werkzeugverfügbarkeit und Versionen, keine maschinenlokalen Ablageorte.

| Werkzeug/Gegebenheit | Ermittelter Stand | Einordnung für das Repository |
|---|---|---|
| .NET SDK | Nur SDK `11.0.101` installiert. | Das Repository enthält kein `global.json` und legt derzeit keine SDK-Version fest. |
| .NET Laufzeiten | `Microsoft.NETCore.App` und `Microsoft.AspNetCore.App` sind in den Versionen `10.0.16` und `11.0.1` vorhanden. | Die Referenzprojekte zielen auf `net10.0`; die benötigten Laufzeit-/Referenzpakete für .NET 10 sind verfügbar. |
| Referenzpakete | .NET-/ASP.NET-Core-Referenzpakete für 10 und 11 sind installiert. | Ein Build von `net10.0` ist werkzeugseitig grundsätzlich vorbereitet; ein konkreter Build war wegen fehlender Solution nicht prüfbar. |
| Entity-Framework-Werkzeug | `dotnet-ef` in Version `11.0.1` global verfügbar. | Es existiert noch keine EF-Core-Zielversion im eigenen Repository. |
| ReportGenerator | Version `5.6.3` global verfügbar. | Die Referenz-CI installiert ihre eigene, explizit gepinnte Version (`5.5.11`); im eigenen Repository existiert noch keine Coverage-Pipeline. |
| Node.js | Version `24.15.0` verfügbar. | Die FinanceManager-Release-Pipeline pinnt in CI Node 26; eine eigene Node-/semantic-release-Konfiguration existiert hier noch nicht. |
| Python | Version `3.13.14` verfügbar. | Die referenzierten Git-Hooks verwenden Python. |
| Git / GitHub CLI | Git `2.53.0` und GitHub CLI `2.92.0` sind verfügbar; GitHub-Abfragen gegen das öffentliche Repository waren möglich. | Keine Rückschlüsse auf spätere Berechtigungen oder Secrets. |
| Betriebsshell | Windows-x64-Entwicklungsumgebung mit Git-Bash/MSYS. | Shell-spezifische Hook- und CI-Unterschiede sind bei späterer Übernahme zu beachten. |
| `msTools.Updater` | Im lokalen NuGet-Cache vorhanden, unter anderem die von FinanceManager verwendete Version `0.11.0-rc.8` und die neuere Vorabversion `1.0.0-rc.1`. | Im eigenen Repository fehlen `NuGet.config` und eine festgelegte Paketquelle/Paketversion. Die Paketquelle war zum Untersuchungszeitpunkt nicht verifiziert; die spätere Nutzerentscheidung legt das repo-lokale Paketquellenmuster fest. |
| `msTools.Web.Blazor` | Ebenfalls im lokalen NuGet-Cache vorhanden, unter anderem in der von FinanceManager verwendeten Version `1.0.0`. | Die Anforderung verlangt diese Bibliothek nicht ausdrücklich; sie ist lediglich Teil des FinanceManager-Ökosystems. |

### 6. Verfügbarkeit lokaler Referenz-Repositories und Pattern-Quellen

| Quelle | Verfügbarkeit | Relevante, abstrakt beschriebene Inhalte |
|---|---|---|
| FinanceManager | Lokal als Git-Arbeitskopie erreichbar; Stand folgt grundsätzlich `origin/staging`, enthält aber eine kleine, für diese Bestandsaufnahme nicht relevante lokale Änderung. | Vollständige .NET-10-Solution mit Schichten Domain/Application/Infrastructure/Shared/Web, Blazor Server, ASP.NET Core Web API, EF Core SQLite, Identity-/JWT-/Cookie-Authentifizierung, MCP-Implementierung, Update-Integration über `msTools.Updater`, Unit-/Integrations-/E2E-Tests, CI-/Release-Workflows, Git-Hooks und Installations-/Betriebsdokumentation. |
| Pattern-Collection | Privates Referenzrepository, über authentifizierten GitHub-Zugang erreichbar; relevante Dateien sind im entfernten `main` vorhanden. | Beschreibung einer staging-basierten .NET-CI/CD-Pipeline, versionierbare Git-Hooks sowie die angeforderte Webserver-Setup-Installationsanleitung. |
| FinanceManager-Updatebeispiel | Lesbar innerhalb der FinanceManager-Referenz. | `IUpdateOrchestrator` als anwendungseigener Vertrag, Adapter auf `msTools.Updater`, Status-/Settings-/Fehler-Mapping, Update-Tests, Admin-API und MCP-Tool auf derselben Orchestrierung. |
| FinanceManager-MCP-/Tokenbeispiel | Lesbar innerhalb der FinanceManager-Referenz. | Token-Wizard, einmalige Klartextanzeige, Hash-Speicherung, Rotation, IP-Bindung, Status/Ablauf/letzte Nutzung, Rechteeditor, Audit-Sichten, Admin-Übersicht, MCP-Kill-Switch und JSON-RPC-/Streamable-HTTP-Endpunkt. |
| FinanceManager-Installationsdoku | Lesbar innerhalb der FinanceManager-Referenz. | Betriebsanleitung für Linux mit systemd, Service-Account, separater Secret-/Environment-Ablage, Schreibpfaden, optionalem Reverse-Proxy und Smoke-Tests; Windows-Artefakt existiert, aber die ausführliche Anleitung ist linuxzentriert. |
| `msTools.Updater`-Quellrepository | Kein eigenständiges lokales Quellrepository gefunden. | Verfügbar sind die Nutzung in FinanceManager sowie binäre NuGet-Pakete in Referenzprojekten/Cache, nicht der Bibliotheksquellcode. |
| `ucits-etf-issuer-holdings` | Keine lokale Kopie gefunden. | Adapter-Verhalten und Datenmodell dieses Community-Projekts konnten daher nicht gegen einen lokalen Stand geprüft werden. |

## Lücken und fehlende Bausteine

### Technische Grundlage

- Solution-Datei, Projektdateien, Ziel-Framework-Festlegung und zentrale Build-Konfiguration fehlen vollständig.
- `.editorconfig`, `.gitattributes`, erweiterte `.gitignore`, `Directory.Build.props`, `global.json`, `NuGet.config` und eine dotnet-tool-Manifestdatei fehlen.
- Es existieren keine Namensräume, Schichten, Domänenmodelle, DTOs, Interfaces, Dependency-Injection-Registrierungen oder Konventionsdokumente.
- Es gibt kein Entwickler-/Contribution- oder Agenten-Regelwerk im eigenen Repository; insbesondere ist keine Commit-Konvention festgelegt, obwohl die referenzierte Release-Versionierung semantic-release nutzt.
- Es gibt keine Entscheidung im Repository, welche .NET-Hauptversion konkret verwendet wird; die Referenzlandschaft nutzt `net10.0`, die Anforderung nennt nur allgemein .NET/ASP.NET Core.

### Fachliche Kernfunktion

- Kein Datenmodell für Fonds, Emittenten, Positionen, Snapshots, Snapshot-Quellen, Teildeckung, Validierungsergebnisse, Adapter-Gesundheit oder iShares-Produkt-ID-Mapping.
- Keine SQLite-Persistenz, keine EF-Core-Migrationen, kein Append-only-Schreibpfad und kein Backup-/Exportweg.
- Keine HTTP-Endpunkte für Holdings, Status, Historie, Änderungen, Adapter-Gesundheit oder Health.
- Keine Emittenten-Erkennung und keine Adapter-Plugin-Schnittstelle.
- Keine Adapter für HSBC, iShares/BlackRock, JPMorgan oder BNP; auch keine Spiegelquellen-Behandlung.
- Keine Fixtures aufgezeichneter Emittenten-Antworten und keine netzunabhängige Adapter-Testbasis.
- Keine Validierung von Zeilenzahl, Gewichtssumme und Datenstand; die konkreten Schwellwerte sind in der Anforderung unquantifiziert.
- Keine Hintergrundverarbeitung für Erstabrufe und tägliche Aktualisierung.
- Kein `stale`-Übergang und keine Fristenlogik; die „definierte Frist“ ist noch nicht beziffert.
- Keine Differenzberechnung zwischen Snapshots.
- Keine automatische GitHub-Issue-Erstellung für nicht unterstützte Emittenten.

### Benutzer, Clients, Sicherheit und UI

- Keine Blazor-Server-UI und keine Routen für Registrierung, Anmeldung, Administration, ISIN-Verwaltung, Adapter-Gesundheit, Update-Status oder Audit.
- Kein Bootstrap-Verhalten bei leerer Benutzerdatenbank.
- Keine Benutzerverwaltung und keine Abspaltung der öffentlichen Registrierung nach dem ersten Administrator.
- Kein Client-Modell als eigenständige, von Benutzern getrennte Objektwelt.
- Keine Token-Erzeugung mit 256 Bit Entropie, keine einmalige Anzeige, keine Hash-Speicherung, kein konstantzeitiger Vergleich, keine Rotation und kein sofortiger Widerruf.
- Keine Scope-Autorisierung und keine Zuordnung einzelner Endpunkte zu den Scope-Gruppen.
- Keine optionale IP-Einschränkung je Client.
- Kein Master-Schalter für Netzabrufe und keine maschinell lesbare Spiegelung dieses Zustands.
- Kein Audit-Modell für Client-Zugriffe.
- Keine Skill-Paket-Erzeugung oder Download-Oberfläche.

### MCP und Update-Prozess

- Kein MCP-Endpunkt und keine gemeinsame Authentifizierungs-/Autorisierungsinfrastruktur für HTTP-API und MCP.
- Keine MCP-Tools für Update-Steuerung oder Datenanalyse.
- Kein Adapter auf `msTools.Updater` und keine eigene `IUpdateOrchestrator`-ähnliche Abstraktion.
- Keine Persistenz von Update-Einstellungen, kein Status-/Verlaufsmodell und keine kontrollierte Neustartintegration.
- Kein `release-metadata.json`-Erzeugungsweg und keine `update.json`-Manifesterzeugung.
- Keine Windows-/Linux-spezifische Dienst- oder Neustartbehandlung.

### Tests, CI, Release und Betrieb

- Keine Unit-, Integrations-, Contract-, Fixture-, UI- oder E2E-Tests.
- Keine CI-Qualitätsgates für Formatierung, statische Analyse, Vulnerability-Scan, Build, Tests oder Coverage.
- Keine Backmerge-Erkennung, kein Schutz regulärer PRs bei offenem Backmerge und keine Promotion-/Backmerge-Automatik.
- Kein Pre-Release bei `staging`, kein Stable-Release bei `main`, keine Windows-/Linux-Artefakte und keine Release-Asset-Reparatur.
- Keine übernommenen Git-Hooks aus der Pattern-Collection.
- Keine Installationsanleitung. Die angeforderte Webserver-Setup-Pattern-Quelle ist in der Pattern-Collection vorhanden und beschreibt ein gehärtetes, service-account-basiertes Linux-Webserver-Setup mit optionaler Reverse-Proxy-/PathBase-Einordnung.
- Keine Betriebs-/Konfigurationsdokumentation für Secrets, Datenbankablage, Reverse-Proxy, Dienstbetrieb oder Backup.
- Keine Verifikationsaufzeichnungen zu den inzwischen 22 Akzeptanzkriterien.

### Inhaltlich noch unaufgelöste Punkte aus der Anforderung

- Konkrete Zuordnung einzelner Endpunkte zu den Scope-Gruppen ist noch nicht festgelegt.
- Schwellwerte für `stale`, „Datenstand frisch“, plausible Zeilenzahl und tolerierte Gewichtssumme fehlen.
- Die Behandlung teilgedeckter Spiegelquellen innerhalb der Validierung ist nicht spezifiziert, insbesondere wenn nur Teilmengen wie Top-10-Positionen vorliegen.
- Das Verhältnis zwischen der festen Blazor-Server-Entscheidung und dem in den Rahmenbedingungen erwähnten Vorbehalt einer leichtgewichtigeren UI ist nicht eindeutig dokumentiert.
- Das Löschen einer ISIN „einschließlich Historie“ steht in einem noch unerklärten Verhältnis zum append-only-Prinzip und zum Schutz der Snapshot-Historie.

## Wiederverwendbare Muster

Die folgenden Muster sind in den erreichbaren Referenzquellen vorhanden. Sie sind hier nur als Bestand beschrieben, nicht als bereits getroffene Architektur- oder Übernahmeentscheidung.

### 1. Solution- und Projektstruktur aus FinanceManager

- Mehrprojektige .NET-10-Solution mit den Schichten `Domain`, `Application`, `Infrastructure`, `Shared` und `Web`.
- ASP.NET-Core-Webprojekt kombiniert Blazor Server und Controller-basierte HTTP-API.
- Entity Framework Core mit SQLite, Migrationen und automatischem Migrate-Schritt beim Anwendungsstart.
- Razor-Komponenten mit explizitem serverseitigem Rendermodus; UI-Texte über deutsche und englische `resx`-Ressourcen.
- Öffentliche APIs mit XML-Dokumentation; Warnungen teilweise als Fehler behandelt.
- DTOs in einem Shared-Projekt, typed API Client, dünne Controller und Anwendungsservices hinter Interfaces.
- Hintergrundarbeit über Hosted Services beziehungsweise eine kontrollierte Hintergrundtask-Infrastruktur.
- Testbarkeit durch `TimeProvider`, isolierte SQLite-In-Memory-Datenbanken und abschaltbare Hintergrunddienste.

### 2. Bootstrap- und Authentifizierungsmuster aus FinanceManager

- Öffentliche Routen werden von geschützten Routen unterschieden; unauthentifizierte Aufrufe werden je nach Benutzerbestand zur Registrierung oder Anmeldung geführt.
- Die Erstbenutzer-Entscheidung ist gegen parallele Registrierungen abgesichert; der erste Benutzer erhält Administratorrechte.
- Weitere Registrierung ist konfigurierbar beziehungsweise abgeschaltet; administrative Benutzeranlage existiert.
- ASP.NET Identity wird mit benutzerbezogenen Domaindaten kombiniert; interaktive Anmeldung läuft in der Referenz über eine JWT-/Cookie-Kombination.
- Es existieren Muster für Passwort-Hashing, Security-Stamp-Prüfung, Sperrung nach Fehlversuchen, Antiforgery-Schutz und sichere Standard-HTTP-Header.

Wichtige Abweichung als Bestand: Die FinanceManager-MCP-Zugänge handeln im Namen eines besitzenden Benutzers. Die Fondslupe-Anforderung verlangt dagegen strikt getrennte maschinelle Clients, die keine Benutzerkonten besitzen. Das Token- und UI-Handwerkszeug ist referenzierbar, das Berechtigungsmodell ist nicht eins zu eins deckungsgleich.

### 3. Token-, Rechte-, MCP- und Audit-Muster aus FinanceManager

- Opake Tokens bestehen aus einem nicht geheimen Lookup-Hinweis und einem geheimen Teil mit 256 Bit Entropie.
- Nur der Hash des geheimen Teils wird gespeichert; die Referenz nutzt PBKDF2-HMACSHA256 und konstantzeitigen Vergleich.
- Klartext-Tokens erscheinen nur in Create-/Rotate-Antworten und werden in der UI einmalig angezeigt.
- Rotation ersetzt Hinweis und Hash sofort; Deaktivierung, Ablauf und Widerruf werden bei jeder Anfrage erneut geprüft.
- Optionale IP-Bindung, letzte Nutzung, Ausstellungszeitpunkt und Widerrufsgründe sind Teil des Modells.
- Serverseitige Scope-Matrizen verhindern, dass die UI Berechtigungsregeln dupliziert; individuelle Rechteprofile werden persistent abgelegt.
- Der MCP-Endpunkt ist separat authentifiziert und autorisiert, besitzt Rate-Limits, einen Kill-Switch, eine Tool-Registry und eine Dispatcher-Schicht.
- Tools deklarieren benötigte Scopes und Sicherheitsklassen; administrative Tools prüfen zusätzliche Rollen.
- Schreibende oder finale Aktionen können über Genehmigungswarteschlangen und Audit-Deltas abgesichert werden.
- Audit-Oberflächen, Rechteeditor, Token-Wizard, Sicherheitsübersicht und Nutzungshistorie sind als UI-Muster vorhanden.
- Der MCP-Transport verwendet JSON-RPC über HTTP mit optionaler streamable-HTTP/SSE-Statusbeobachtung.

### 4. Update-Muster aus FinanceManager und msTools.Updater

- Die Anwendung definiert einen eigenen Orchestrierungsvertrag und kapselt `msTools.Updater` hinter einem Adapter.
- Status, Einstellungen, Fehler und Lock-/Reset-Zustände werden in anwendungseigene DTOs und lokalisierte Fehlercodes übersetzt.
- Persistente Update-Einstellungen werden beim Start in die Laufzeitoptionen der Bibliothek übertragen.
- Manuelle Prüfung kann auch dann ausgelöst werden, wenn der automatische Hintergrundlauf deaktiviert ist.
- Download und Installation werden getrennt behandelt; eine Installation verlangt eine ausdrückliche Downtime-Bestätigung.
- Stale Locks sind klassifiziert und können kontrolliert zurückgesetzt werden.
- Windows- und Linux-Dienstnamen werden über betriebssystemspezifische Abfragen für die Konfiguration vorgeschlagen.
- Dieselbe Orchestrierung wird von Admin-API, UI und MCP-Tool verwendet, statt paralleler Update-Logik.
- Release-Pakete enthalten `release-metadata.json`; die Release-Pipeline erzeugt eine Update-Manifestdatei mit Asset-URLs, SHA-256 und Größen.
- In FinanceManager sind die genutzten msTools-NuGet-Pakete als versionierte binäre Pakete in einem repo-lokalen `external`-Paketquellenordner plus `NuGet.config` eingebunden; zusätzlich sind sie im lokalen NuGet-Cache vorhanden.

### 5. Testmuster aus FinanceManager

- xUnit v3 mit Microsoft Testing Platform, FluentAssertions, Moq und bUnit.
- Testnamen und Struktur folgen dokumentierten Konventionen; öffentliches Verhalten wird mit XML-kommentierten Testmethoden beschrieben.
- Unit-Tests nutzen isolierte, deterministische Daten und keine externen Netzaufrufe.
- Integrationstests verwenden eine angepasste `WebApplicationFactory` mit frischer SQLite-In-Memory-Datenbank, seeded Admin, deaktivierten Hintergrunddiensten und isolierten Dateiarbeitsbereichen.
- API-Fehler werden mit stabilen maschinenlesbaren Codes und konkreten HTTP-Statuswerten geprüft.
- Update-Tests existieren sowohl auf Adapter-/Unit-Ebene als auch als API-Integrationstests.
- Playwright-E2E-Tests sind von den blockierenden Tests getrennt und liefern Traces/Artefakte; sie laufen in CI best-effort.
- Coverage wird gemessen und in der Referenz mit einem 70-%-Linien-Schwellwert belegt.

### 6. CI-/Release-Muster aus Pattern-Collection und FinanceManager

- Langfristige Branches: `main` für freigegebene Stände, `staging` für Integration; Feature-Branches zielen auf `staging`.
- PRs nach `main` werden technisch auf Herkunft von `staging` beschränkt.
- PR-CI und `staging`-CI nutzen ein hybrides Modell: schnelle statische Checks und langsamere Build-/Tests laufen parallel.
- Typische Gates: `dotnet format`, NuGet-Vulnerability-Scan inklusive transitiver Pakete, Build mit TreatWarningsAsErrors, Unit-/Integrationstests, Coverage-Schwelle und Upload von Test-/Coverage-Artefakten.
- Backmerges von `main` nach `staging` werden erkannt; redundante Checks können übersprungen werden.
- Solange ein automatisierter Backmerge offen ist, werden reguläre PRs durch einen eigenen Check blockiert.
- Push auf `staging` erzeugt nach erfolgreichen Gates eine RC-/Pre-Release-Version.
- Push auf `main` erzeugt eine Stable-Release-Version; semantic-release übernimmt Versionsermittlung und Release Notes.
- Eine Promotion-Workflow-Datei erstellt Draft-PRs von `staging` nach `main`; ein Backmerge-Workflow erstellt PRs von `main` nach `staging`.
- Eine Composite Action baut und paketiert Windows- und Linux-Artefakte, eine zweite kapselt den Security-Scan.
- Release-Assets werden als self-contained ZIPs je Runtime erzeugt; ein Update-Manifest und Release-Metadaten werden mitveröffentlicht.
- Der Release-Workflow kennt einen Reparaturweg, um fehlende Assets eines bereits existierenden Releases erneut hochzuladen.
- Ein wöchentlicher Security-Scan läuft unabhängig von Codeänderungen.

### 7. Git-Hook-Muster aus Pattern-Collection und FinanceManager

- Hooks werden als versionierbares `.githooks`-Verzeichnis vorgehalten und über Installationsskripte beziehungsweise `core.hooksPath` aktiviert.
- `pre-commit` blockiert direkte Commits auf `main` und `staging`.
- `pre-push` blockiert direkte Pushes auf `main` und `staging`.
- Vorhandene Prüfungen: Übersetzungsvollständigkeit, XML-Dokumentation, hartkodierte Razor-Texte, verwaiste Razor-Komponenten, `NotImplementedException`/Platzhalter-Stubs, Enum-Testabdeckung.
- FinanceManager enthält zusätzlich eine Prüfung auf Unicode-Ersetzungszeichen und einen strikten `dotnet-format`-Whitespace-Check im `pre-push`.
- Die Hook-Suite sucht optional nach Secret-Scan- und Markdown-Link-Check-Projekten und führt sie nur aus, wenn sie vorhanden sind.

### 8. Installations- und Betriebsdokumentationsmuster aus FinanceManager

- Operator-orientierte Schrittfolge von Voraussetzungen über Artefaktbezug, Service-Account, Installationsverzeichnis, Schreibpfade, Secret-Ablage, Dienstdefinition, Aktivierung bis zu Smoke-Tests.
- Secrets werden nicht in systemd- oder sonstigen Service-Definitionen inline abgelegt, sondern in einer separat abgesicherten Environment-Datei.
- Die Anwendung ist self-contained; auf dem Zielsystem ist keine .NET-Laufzeitinstallation erforderlich.
- Schreibpfade für Datenbank, Backups, Update-Arbeitsverzeichnis und Logs werden explizit benannt und rechtebezogen eingeordnet.
- Zwei Betriebsarten werden getrennt beschrieben: direkt erreichbarer HTTP-Betrieb im internen Netz und Betrieb hinter einem TLS-terminierenden Reverse-Proxy.
- Reverse-Proxy-Betrieb umfasst vertrauenswürdige Proxys, Forwarded-Headers, interne Loopback-Bindung und optionalen Unterpfad.
- Die ausführliche Referenzanleitung ist linuxzentriert; ein Windows-Paket wird erwähnt, aber nicht in gleicher Tiefe beschrieben.

### 9. Nicht oder nur eingeschränkt wiederverwendbare fachliche Bausteine

- FinanceManager besitzt Wertpapier-Stammdaten mit WKN/ISIN-ähnlichem Identifier sowie Kurs-/Analysefunktionen, aber keine Emittenten-Holdings-Adapter und keine ETF-Look-through-Historie.
- Die Portfolio-/Wertpapier-Modelle des FinanceManager sind fachlich nicht deckungsgleich mit Fondsbestandspositionen eines Emittenten.
- Die interaktive FinanceManager-Anmeldung ist eine JWT-/Cookie-Kombination; sie ist daher kein vollständiges Referenzmodell für die in der Anforderung beschriebene rein Cookie-basierte Benutzersitzung, auch wenn Bootstrap, Benutzerverwaltung und Schutzmechanismen referenzierbar sind.
- Für das in der Anforderung genannte Community-Projekt `ucits-etf-issuer-holdings` liegt keine lokale Quelle vor; konkrete Datenmodell- oder Adapterdetails daraus sind daher nicht bestandsaufgenommen.
- Die Pattern-Collection liefert CI-/Hook-Muster sowie die angeforderte Webserver-Installationsanleitung.

## Randbedingungen für die Planung

### Repository- und Prozessrandbedingungen

1. Das Repository ist öffentlich. Maschinenlokale Pfade, Hostnamen, Zugänge, Tokens, Testinstanzdetails und andere Infrastrukturinformationen dürfen nicht in Dateien, Commits, Workflows, Logs oder Dokumentation gelangen.
2. Der Integrationsweg ist `feature/task branch` → Pull Request nach `staging` → CI → Promotion nach `main`; direkte Arbeit auf `main` oder `staging` ist dem Referenzprozess nicht vorgesehen.
3. Der Task-Branch hat derzeit keinen Upstream; Planungsdateien sind noch uncommitted.
4. Die konkreten Branch-Protection-Regeln und erforderlichen Checks sind nicht eindeutig bekannt und müssen vor Verlass auf automatische Gates geklärt werden.
5. Es existieren noch keine Tags/Releases; die Versionsgeschichte beginnt praktisch bei null.
6. Da keine Implementierung existiert, gibt es keine Altlasten in Code oder Datenbank, aber auch keine bestehenden Verträge, Migrationen oder Verhaltensnachweise.

### Technologie- und Build-Randbedingungen

7. Die Anforderung legt ASP.NET Core, SQLite und Blazor Server fest, jedoch keine konkrete .NET-Hauptversion; Referenzprojekte nutzen `net10.0`.
8. Lokal ist nur ein .NET-11-SDK installiert; .NET-10-Laufzeit- und Referenzpakete sind vorhanden. Eine spätere SDK-Pinning-Entscheidung sollte diese Ausgangslage und die CI-Installation berücksichtigen.
9. Die Referenz-CI pinnt .NET 10 und Node 26; lokal ist Node 24 verfügbar. Für eine semantic-release-basierte Pipeline ist die Node-Anforderung gesondert zu prüfen.
10. `msTools.Updater` ist als Paket verfügbar, aber im eigenen Repository existiert noch keine Paketquellenkonfiguration; FinanceManager verwendet ein repo-lokal eingebundenes binäres Paketmuster.
11. Die referenzierten Git-Hooks benötigen Python und zum Teil dotnet; beide Werkzeuge sind lokal vorhanden.
12. Windows- und Linux-Artefakte sind gefordert; Build-, Package- und Update-Verhalten müssen daher plattformübergreifend betrachtet werden.

### Fachliche und betriebliche Randbedingungen

13. Der Dienst ist ausschließlich für lokalen/privaten Betrieb vorgesehen; keine öffentliche Weiterverteilung der Emittentendaten.
14. Emittenten-Schonung ist verbindlich: maximal ein täglicher Abruf je ISIN, keine Fondslisten-Scans und keine parallelen Massenabfragen.
15. „Ehrlichkeit vor Vollständigkeit“ ist verbindlich: keine simulierten, geschätzten oder verdeckt lückenhaften Holdings.
16. Spiegelquellen sind zulässig, müssen aber je Snapshot ausgewiesen werden; Teildeckung darf nicht wie Volldeckung aussehen.
17. Der Emittenten-Stichtag ist aus den Quelldaten zu übernehmen und nicht aus dem Abrufzeitpunkt abzuleiten.
18. Snapshot-Historie ist der einzige nicht reproduzierbare Datenbestand und besonders schutz- sowie exportierbar zu halten.
19. Tests dürfen keine Emittenten-Netzaufrufe durchführen; Fixtures sind die vorgesehene Grundlage. Live-Abrufe sind nur bewusste Verifikationsschritte gegen eine Testinstanz.
20. Der Master-Schalter muss sämtliche Emittenten-Netznutzung stoppen, ohne den Lesenzugriff auf vorhandene Daten zu sperren.
21. Benutzer- und Client-Authentifizierung sind strikt getrennt; Clients sind keine Benutzer und erhalten keine Benutzerkonten.
22. Client-Tokens müssen opak sein, 256 Bit Entropie besitzen, nur einmal angezeigt werden, serverseitig ausschließlich als Hash gespeichert werden und sofort widerrufbar sein.
23. Authentifizierung und Scope-Autorisierung müssen für HTTP-API und MCP einheitlich sein; neue Endpunktgruppen dürfen keine impliziten Rechte für bestehende Clients erzeugen.
24. Das beschränkte GitHub-Token für die Issue-Automatik darf nur in maschinellen Secrets liegen und nicht im Repository; seine tatsächliche Existenz/Konfiguration wurde nicht geprüft und gehört nicht ins Repository.
25. `GET /health` muss ohne Authentifizierung erreichbar sein; alle `/api/`-Endpunkte dagegen mit gültigem Client-Token.
26. Update-Integration ist kein späterer optionaler Zusatz, sondern bereits Teil der ersten Ausbaustufe; Entwicklungs- und produktive Deployments sollen denselben automatisierten Weg verwenden.
27. Da Emittenten-Websites sich häufig ändern können, benötigen Adapter eine eigene Reparatur- und Release-Kadenz; Adapter-Gesundheit muss sichtbar sein, stille Veraltung ist der zentrale zu verhindernde Fehler.
28. Die Anforderung enthält noch unquantifizierte Validierungs- und `stale`-Schwellwerte sowie ungelöste Interpretationsfragen zu Teildeckung, Scope-Zuordnung, UI-Vorbehalt und Löschung der Historie. Diese Punkte sind vor oder während der Planung als fachliche Entscheidungsbedarfe zu behandeln, nicht als bereits vorhandene technische Vorgaben.

## Prüfung der Bestandsaufnahme

Für diese Bestandsaufnahme wurden der Git-Index, die Arbeitsdateien, Branch-/Remote-/Tag-Zustand, GitHub-Metadaten, die vorhandenen Projektunterlagen, lokale .NET-/Werkzeugversionen sowie die lesbaren FinanceManager- und Pattern-Collection-Stände untersucht. Die Aussagen zu fehlenden Dateien und Bereichen wurden gegen den tatsächlichen Dateibaum des Repositorys geprüft. Es wurden keine Produktivdateien verändert und keine Implementierung begonnen.
