# Übersetzte Anforderung — Schritt 1: Auslieferungs- und Betriebsgrundgerüst mit Health

**Anforderungstyp:** Feature-Wunsch
**Quelle:** Projektplan `docs/projects/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie/project-plan.md`, Schritt 1 (verbindlich, ohne inhaltliche Kürzung übernommen)

## Ausgangslage

Greenfield: Das öffentliche Repository enthält nur README, LICENSE, .gitignore und docs/. Es existiert keine Solution, kein Code, keine CI. Es wird kein Bestandscode geändert; alles wird neu erzeugt. Bewährte Muster kommen aus den benannten Referenz-Repositories (vollständige .NET-10-Referenzsolution; Pattern-Collection mit Git-Hooks und CI-Workflows), werden aber nicht ungeprüft kopiert.

## Ziel

Ein aus dem leeren Repository erzeugbares, installierbares Grundgerüst der Fondslupe:

1. .NET/ASP.NET-Core-Anwendung (`net10.0`, Blazor Server), die ohne vorkonfigurierte Secrets startet, eine SQLite-Betriebsdatenhaltung anlegt bzw. kontrolliert migriert und einen nicht authentifizierten `/health`-Endpunkt bereitstellt.
2. Repository-Grundkonventionen: .NET-Ignore-/Format-/Build-Konventionen, netzunabhängige Testinfrastruktur, Git-Hooks (Schutz geschützter Branches), SDK-Pinning `11.0.101` ohne Roll-forward, Node-24-Pinning für Release-Automation, Conventional-Commits/semantic-release-Konvention.
3. CI mit den stabilen Pflichtcheck-Kontexten `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-smoke`; reproduzierbare Paketierung versionierter Windows-/Linux-Artefakte bereits im Draft-PR als GitHub-Actions-Artifacts.
4. Verbindlicher `release-metadata.json`-Vertrag je Paket (Schema-Version, Produktname, Version, Commit-SHA, Build-UTC, Runtime-Identifier, Paketformat, Update-Kanal) und `update-manifest.json`-Generator mit Schema-/Generatorprüfung inkl. Fehlerinjektion (fehlende/inkonsistente Pflichtfelder lassen Veröffentlichung scheitern). **Nachträgliche Berichtigung 2026-12-30:** Die geforderte Vorab-Verifizierung gegen `msTools.Updater` 0.11.0-rc.8 ergab den verbindlichen GitHub-Manifestvertrag `update.json` mit `version`, `releaseNotes`, `publishedAt`, `assets` sowie je Asset `platform`, `runtimeIdentifier`, `assetName`, `assetUrl`, `sha256`, `sizeBytes`; der ursprünglich angenommene Dateiname/Feldsatz `update-manifest.json` ist damit präzisiert, der Kernauftrag bleibt unverändert.
5. Release-Workflow mit Unterscheidung Pre-Release (Merge nach `staging`) vs. Stable-Release (Promotion nach `main`).
6. Automatisierter Entwicklungs-Deploymentweg: Testinstanz-Installation ausschließlich aus CI-Artifacts über dasselbe Installations-/Update-Skript wie spätere Release-Assets; keine ad-hoc `dotnet publish`-Kopien.
7. Erste Installationsanleitung mit vollständiger Installations-/Dienstbetrieb-Matrix (Windows/IIS und Linux/systemd: Artefaktform, Start/Neustart, abstrakte Daten-/Logpfade, Update-/Rückkehrweg, Watchdog, Reverse-Proxy/Loopback-Härtung, Smoke-Tests) und Verifikationsprofil-Zuordnung (Profil W / Profil L).
8. Loopback-only-Standardbindung; LAN-Bindung nur als dokumentierte bewusste Entscheidung mit sichtbarer Warnung.
9. Öffentlichkeits-Hygiene: keine Tokens, Zugänge, lokalen Pfade, Hostnamen oder Testinstanzdetails in irgendeinem committed Artefakt.

## Akzeptanzkriterien

Die 18 Akzeptanzkriterien 1.1–1.18 werden exakt wie im Projektplan (Zeilen 421–443, Tabelle Schritt 1) übernommen und nicht abgeschwächt:

- 1.1 Start aus frischem Checkout, SQLite-Initialisierung/-Migration, `/health` ohne Authentifizierung [lokal]
- 1.2 Testinfrastruktur ohne externe Netzaufrufe; Kontrolltest/Testkonvention erkennt unbeabsichtigte externe Zugriffe [lokal]
- 1.3 CI führt Build, statische Qualität, netzunabhängige Tests aus und scheitert bei absichtlichem Fehler [lokal]
- 1.4 Windows-/Linux-Artefakte reproduzierbar paketiert, ohne Checkout/Entwicklungswerkzeuge ausführbar, mit vollständiger `release-metadata.json` [lokal]
- 1.5 Git-Hooks verhindern direkte Commits/Pushes auf geschützte Branches, dokumentiert aktivierbar [lokal]
- 1.6 Repository und Arbeits-/Testartefakte frei von Tokens, Zugängen, lokalen Pfaden, Hostnamen, Testinstanzdetails [lokal]
- 1.7 Installationsanleitung und Release-Workflow vorhanden; reale Ausführbarkeit auf sauberer Testinstanz = Endverifikation [extern]
- 1.8 Release-Workflow unterscheidet Pre-Release (`staging`)/Stable (`main`) in der Definition; reale Pre-Release-Erzeugung ab Owner-Merge [lokal + extern]
- 1.9 CI liefert stabile Pflichtcheck-Kontexte; fehlende/fehlschlagende Kontexte verhindern Merge-Bereitschaft [lokal + extern]
- 1.10 `net10.0`, SDK-Pinning `11.0.101` ohne Roll-forward, Node-24-Pinning in Repository-Konfigurationen nachweisbar [lokal]
- 1.11 Standardkonfiguration bindet ausschließlich Loopback; LAN-Bindung dokumentiert + sichtbare Warnung; Installationsprüfung kontrolliert Listener [lokal]
- 1.12 Erster Commit gepusht, Draft-PR gegen `staging` mit diesem ersten Commit erstellt; GitHub-Project synchron `In Arbeit` mit PR-Verweis, ohne Infrastrukturinhalte [extern + lokal]
- 1.13 Draft-PR-CI erzeugt versionierte Windows-/Linux-Pakete als Artifacts mit Commit-/Run-/Versionskennung, vollständiger `release-metadata.json`, schema-geprüfter Manifest-Kandidatenform und demselben Installations-/Update-Skript wie das Release-Format [extern + lokal]
- 1.14 Entwicklungsverifikation auf der Testinstanz ausschließlich aus CI-Artifact über dokumentierten automatisierten Installationsweg; Nachweis/Kontrolle, dass keine ad-hoc `dotnet publish`-Kopie verwendet wurde [extern]
- 1.15 Installations-/Dienstbetrieb-Matrix unterscheidet Windows/IIS und Linux vollständig in allen acht Spalten [lokal]
- 1.16 Redigierte Testinstanz-Fähigkeitenmatrix vor erster externer Nutzung; fehlende Fähigkeiten als externe Muss-Voraussetzung registriert [extern]
- 1.17 Verifikationsmatrix ordnet Profil W / Profil L eindeutig zu inkl. Nachweisverteilung und Primärprofil für Kalendergatter [lokal + extern]
- 1.18 Workflow-Definition erzeugt bei Veröffentlichung `update-manifest.json` mit Runtime-Zuordnung, Asset-Namen, URLs, SHA-256, Größen; lokale Schema-/Generatorprüfung + kontrollierte Fehlerinjektion beweisen Scheitern bei fehlenden/inkonsistenten Pflichtfeldern [lokal]. **Nachträgliche Berichtigung 2026-12-30:** Der verifizierte msTools.Updater-GitHub-Manifestvertrag ist `update.json` mit `version`, `releaseNotes`, `publishedAt`, `assets` sowie je Asset `platform`, `runtimeIdentifier`, `assetName`, `assetUrl`, `sha256`, `sizeBytes`; der ursprünglich angenommene Dateiname/Feldsatz ist damit präzisiert.

## Betriebsnachweise (aus dem Projektplan übernommen)

- Fehler-Injektionen: leere/nicht beschreibbare Datenbankablage, abgebrochener erster Start, absichtlich roter Test/Build in CI, fehlendes Secret in nicht benötigter Konfiguration, beschädigtes CI-Paket, verbotener ad-hoc-`dotnet publish`-Versuch. Keine Netz-Injektion (keine externe Fachquelle in diesem Schritt).
- Kalenderzeit-Gatter: nicht anwendbar (kein zeitlicher Dauerbetriebs-Claim in diesem Schritt).
- Stabilitätsbilanz: wiederholter Start ohne doppelte Migrationen/geänderte Zufallsdaten/neue Secrets; Artefakt-Hashes reproduzierbar oder nachvollziehbar versioniert.
- Emittenten-/GitHub-Fehler-Injektion nicht anwendbar (keine solche Integration in diesem Schritt).

## Nicht-Ziele dieses Schritts

- `msTools.Updater`-Integration in die Anwendung (Variante B, kommt in Schritt 2) — sehr wohl aber der Manifestvertrag.
- Fachliche Emittenten-Adapter, ISIN-API, Client-Sicherheit, UI-Fachfunktionen, MCP (spätere Schritte).
- Kein Issue-Abschlusskeyword auf Projekt-Issue #1.
