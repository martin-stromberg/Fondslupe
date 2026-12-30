# Umsetzungsplan — Schritt 1: Auslieferungs- und Betriebsgrundgerüst mit Health

## unbewiesen
- Alle Kettenglieder I2/I3/I8 sowie vorbereitend I5/I6 starten als `unbewiesen` (siehe Kettenmatrix unten).

## kaputt
- Keine.

## unbekannt
- Keine.

## Triage und Pflichtstufe

Systemform: **Dienst mit Oberflächenanteil** (Projektplan, 4×Ja, **Pflichtstufe 1** — alle Dienstpflichten). Für diesen Schritt konkret: der Dienst besteht aus kopflosem Kern (Start, Migration, Health) plus minimaler Blazor-Server-Hülle; fachliche UI folgt erst in späteren Schritten. Kopfloser Kern und Kettenwirbelsäule (CI → Paket → Installation → Health) werden zuerst geliefert. Kalenderzeit-Gatter: nicht anwendbar (kein zeitlicher Dauerbetriebs-Claim in Schritt 1). Sonde: nicht anwendbar in diesem Schritt (Betriebsüberwachung ist Schritt 10); `/health` ist die vorbereitende Beobachtbarkeit ab Tag eins.

## Scope-Klärung

- Verarbeitungseinheit: die gesamte neue Solution (Produktcode, Tests, CI, Packaging, Skripte, Hooks, Doku).
- Auslösende Ereignisse: Entwickler-Checkout/-Build; PR-Push (CI); Installation auf Testinstanz; Dienststart.
- Erwartete Wirkung: startende Anwendung mit migrierter SQLite-Betriebsdatenhaltung und anonym erreichbarem `/health`; reproduzierbare versionierte Pakete; grüne Pflichtchecks.
- Umgang mit noch nicht vorhandenen Objekten: Datenbankdatei und Schema werden beim ersten Start selbsttätig erzeugt (`create`); fehlende Konfiguration fällt auf sichere Standardwerte (Loopback) zurück, niemals auf LAN.
- **Scope-Ausschlüsse:** msTools.Updater-Anwendungsintegration (Schritt 2), Webserver-Setup-Vorlage der Pattern-Collection (im Referenzklon nicht vorhanden — Ersatzweg dokumentiert in inventory.md), reale Pre-Release-Erzeugung (externes Owner-Merge-Ereignis). Status: `bestätigt` durch den Auftragstext dieses Schritts (2026-12-29), der diese Abgrenzungen selbst vorgibt.

## Strukturquelle

Es existiert noch keine projekteigene `AGENTS.md`. Verbindliche Ablage dieses Schritts (wird zugleich als initiale `AGENTS.md` im Repo verankert): `src/` für Produktcode, `tests/` für Testcode, `scripts/` für Werkzeugskripte, `.github/workflows/` für CI, `githooks/` für Hooks, `docs/installation/` für Installations-/Betriebsdoku, `docs/help/` für Anwenderdoku, `docs/RELEASE_NOTES.md`. Muster: Referenzsolution (gleiche Top-Level-Zerlegung).

## Architektur und Zerlegung

1. **Solution-Grundgerüst** (`Fondslupe.slnx`, `global.json` SDK 11.0.101 `rollForward: disable`, `Directory.Build.props`, `.editorconfig`, `.gitattributes`, `.gitignore`-Ergänzungen):
   - `src/Fondslupe.Web` — ASP.NET Core `net10.0`, Blazor Server (interaktiv Server), keine Authentifizierung in diesem Schritt.
   - `tests/Fondslupe.Tests` — xUnit `net10.0`, `Microsoft.AspNetCore.Mvc.Testing` für Host-Tests.
2. **Kopfloser Kern**:
   - `Infrastructure/DatabaseInitializer.cs` — SQLite über `Microsoft.Data.Sqlite`: Datenverzeichnis aus Konfiguration `Fondslupe:DataDirectory` (Env `FONDSLUPE_DATA_DIRECTORY`), Standard `<ContentRoot>/data`; Migrationstabelle `schema_migrations` (append-only, idempotent); Migration 0001 = Betriebsbaseline (`meta`-Tabelle mit Schema-/Erstellungsinformation). Wiederholter Start = keine doppelte Migration.
   - `Infrastructure/NetworkBinding.cs` — Kestrel-Bindung: Standard ausschließlich Loopback (`127.0.0.1` + `::1`, Port aus `Fondslupe:Port`, Standard 5080). Unter IIS/ANCM (In-Process) greift die Kestrel-Bindung nicht — Erkennung über `ASPNETCORE_IIS_*`/Pipe-Handle, dann keine eigene Bindung. Nicht-Loopback-Bindung nur über ausdrückliche Konfiguration `Fondslupe:BindAddresses`; dann sichtbare Warnung ins Startlog (Warnlevel + Konsolenzeile).
   - `/health` — anonym, JSON: `status`, `version`, `commitSha` (aus paketinterner `release-metadata.json`, falls vorhanden), `database: ok`, `utcNow`. Keine Infrastrukturdetails.
   - Program.cs mit `public partial class Program` für WebApplicationFactory-Tests; IIS-Integration (`UseIISIntegration` implizit durch WebSDK/ANCM), kein HSTS-Zwang im Loopback-Betrieb.
3. **Tests** (netzunabhängig):
   - `HealthEndpointTests` — WebApplicationFactory: `/health` liefert 200 + JSON-Vertrag; ohne Authentifizierung.
   - `DatabaseInitializerTests` — frische DB wird angelegt und migriert; zweiter Start ändert nichts (Migration count stabil, keine doppelten Einträge); nicht beschreibbarer Pfad führt zu kontrolliertem, lesbarem Startfehler (Fehler-Injektion).
   - `NetworkBindingTests` — Standardkonfiguration ergibt ausschließlich Loopback-Adressen; LAN-Bindung erzeugt Warnhinweis.
   - `NetworkUsageGuardTests` — Kontrolltest: scannt Test- und Produktquellen auf direkte Netzclients (`HttpClient`, `Socket`, `WebRequest`) außerhalb explizit erlaubter Stellen; Konvention dokumentiert. Zusätzlich Verifikation, dass die Suite selbst keine externen Endpunkte benennt.
4. **Packaging/Release-Vertrag**:
   - `scripts/generate-update-manifest.mjs` — Generator für `update.json` (verifizierter msTools.Updater-GitHub-Vertrag: `version`, `releaseNotes`, `publishedAt`, `assets`; je Asset `platform`, `runtimeIdentifier`, `assetName`, `assetUrl`, `sha256`, `sizeBytes`). Validiert Pflichtfelder und Hash-/Größen-Konsistenz gegen die tatsächlichen ZIPs; bricht bei fehlenden/inkonsistenten Feldern hart ab. Adaptiert aus der Referenz, erweitert um Schema-Validierung. **Nachträgliche Berichtigung 2026-12-30:** Die Planungsfassung nannte `update-manifest.json` und einen nicht verifizierten Feldsatz; Dateiname und Feldstruktur wurden gemäß der geforderten Vorab-Verifizierung gegen `msTools.Updater` 0.11.0-rc.8 präzisiert. Der Kernauftrag (Runtime-Zuordnung, Asset-URLs, SHA-256, Größen) bleibt unverändert.
   - `scripts/update-manifest.schema.json` — JSON-Schema des Manifests.
   - `scripts/generate-update-manifest.test.mjs` + `scripts/validate-release-metadata.mjs` + deren Tests — Node-Test (`node --test`) für Generator inkl. Fehlerinjektionsfälle und Schema-Prüfung der `release-metadata.json`-Pflichtfelder.
   - `scripts/verify-release-version.cjs`, `scripts/resolve-release-version.mjs` — semantic-release-Anbindung (Referenzmuster).
   - `package.json`/`release.config.js` — Node-24-Pinning (`engines`), semantic-release-Konventionen exakt nach Plattformfestlegung (`feat` minor, `fix`/`perf` patch, breaking major, `docs`/`chore`/`plan`/`refactor` kein Bump).
5. **CI** (`.github/workflows/`):
   - `pr-ci.yml` (PR gegen `staging`): Hybrid parallel — Jobs exakt benannt `pr-static-quality` (dotnet format verify, Secret-/Hygiene-Scan, whitespace), `pr-build-test` (Build + netzunabhängige Tests mit Coverage-Gate), `pr-security-scan` (NuGet-Vulnerability inkl. transitiv), `pr-package-smoke` (beide RIDs publizieren, zippen, `release-metadata.json` validieren, Manifest-Kandidatenform schema-prüfen, Linux-Artefakt auf Linux-Runner smoke-starten + `/health` prüfen, Windows-Artefakt auf Windows-Runner ebenso; Artifacts mit Versions-/Commit-/Run-Kennung hochladen).
   - `staging-ci.yml` (Push auf `staging`): gleiche Gates (branch-static-quality, branch-build-test, branch-security-scan) + `branch-package-release` (Paketierung, semantic-release RC-Version, Pre-Release mit Assets + `update.json`) + Gesamtlauf `staging-branch-ci`.
   - `release.yml` (Push auf `main` bzw. Tag): Stable-Release mit selben Paketformaten und finalem Manifest.
   - `verify-pr-source.yml`, `security-scan.yml` (weekly), `staging-to-main-promotion.yml`, `sync-staging-with-main.yml` — nach Referenzmuster, schlank adaptiert.
   - SDK-Installation pinnt `11.0.101`; Node-Setup pinnt `24.15.0`.
6. **Git-Hooks**: `githooks/` aus Pattern-Collection übernommen (pre-commit/pre-push inkl. Branch-Schutz für `main`/`staging`/`develop`, Qualitätschecks), `install-hooks.sh`/`install-hooks.cmd`; Aktivierung in README/Installationsdoku dokumentiert.
7. **Installations-/Update-Skripte**: `scripts/install/Install-Fondslupe.ps1` (Windows/IIS) und `scripts/install/install-fondslupe.sh` (Linux/systemd) — identische Logik: Paketannahme, Integritätsprüfung inkl. Ablehnung von Paketen ohne vollständige `release-metadata.json` (damit scheitern ad-hoc `dotnet publish`-Kopien), kontrollierter Stop, Sicherung von Datenbank/Konfiguration, Paketaustausch ohne Mirror-Delete auf Datenbereiche, Migration durch Start, `/health`-Smoke, dokumentierte Rückkehr aufs letzte funktionierende Paket bei Fehlschlag. Dieselben Skripte in CI-Artifacts und späteren Release-Assets.
8. **Dokumentation**: `docs/installation/installation.md` (vollständige Matrix beider Betriebsformen, alle acht Spalten), `docs/installation/test-instance-capabilities.md` (redigierte Fähigkeitenmatrix, AC 1.16), `docs/installation/verification-profiles.md` (Profil W/L, AC 1.17), `README.md`, `docs/RELEASE_NOTES.md`, `docs/help/grundgeruest.md`, `AGENTS.md` (Strukturregeln).
9. **Externe Restnachweise** (nicht als erfüllt behaupten): reale Pre-Release-Erzeugung (Owner-Merge), Testinstanz-Fähigkeiten als Betreiberangaben, saubere-Neuinstallation-Endverifikation (Schritt 19). Nachträgliche Berichtigung 2026-12-30: Die wirksame Branch-Protection wurde zwischenzeitlich ownerseitig auf `staging` gesetzt und per API verifiziert (vier Pflichtkontexte, enforce_admins); sie ist in pending-verification.md als erfüllt registriert und daher kein externer Restnachweis mehr — die `main`-Härtung bleibt dagegen Schritt 19 vorbehalten.

## Akzeptanzszenarien (überprüfbar)

**Happy Path Entwicklung:** frischer Checkout → `dotnet restore/build/test` erfolgreich → Start der Anwendung → SQLite-Datei + `schema_migrations` entstehen → `GET /health` antwortet 200 mit JSON-Vertrag ohne Auth → zweiter Start ohne doppelte Migration.

**Happy Path CI/Release-Kette:** PR-Push → alle vier `pr-*`-Kontexte grün → Artifacts enthalten versionierte ZIPs mit `release-metadata.json` + Manifest-Kandidat + Install-Skripte → Start der Artefakte ohne Entwicklungswerkzeuge → `/health` erreichbar.

**Happy Path Installation Testinstanz:** CI-Artifact (win-x64) → `Install-Fondslupe.ps1` → Dienst antwortet auf `/health` → wiederholte Installation konsistent.

**Fehlerszenarien:** nicht beschreibbares Datenverzeichnis → kontrollierter lesbarer Startfehler; absichtlich roter Test in Probebranch → CI rot; beschädigtes Paket → Validierung/Install-Skript lehnt ab; Manifest mit fehlendem SHA-256 → Generator bricht hart ab; ad-hoc-Publish als Quelle → Install-Skript verweigert.

## Kettenmatrix (Schritt-Ausschnitt)

| Glied / Übergang | Besitzerrolle | Beobachtbarkeit / Ausfallsignatur | Realer Beweisweg | Status |
|---|---|---|---|---|
| I2 CI-Gates + Draft-PR-Artifacts | CI | fehlerhafter Check ignoriert; Tests mit Netz | Workflow-Nachweis mit absichtlich fehlschlagendem Test in Probebranch + Artifact-/Run-Nachweis im Draft-PR | unbewiesen |
| I3 reproduzierbare Win/Linux-Artefakte, einheitliche Metadaten/Skripte | Release-Automation | nicht ausführbare Pakete, divergierende Formate | Download + Start der CI-Artefakte (lokal + Testinstanz), Hash-/Inhaltsvergleich | unbewiesen |
| I8 Loopback-Standardbindung, LAN nur dokumentiert mit Warnung | Betrieb/Sicherheit | Wildcard-Listener | Konfigurations-/Listenerprüfung lokal (Tests + Socket-Prüfung) und auf Testinstanz | unbewiesen |
| I5 (vorbereitend) Installation nur aus versioniertem Paket nach Anleitung | Betrieb/Installation | Anleitung unvollständig, ad-hoc-Kopie | Installation ausschließlich aus CI-Artifact über Install-Skript auf Testinstanz | unbewiesen |
| I6 (vorbereitend) Dienst startet, migriert, `/health` anonym | Laufzeit/Persistenz | Migrationsfehler, Health nicht erreichbar | Smoke nach Erstinstallation (Testinstanz) und lokal | unbewiesen |
| Projektgate: Draft-PR + Pflichtchecks + GitHub-Project-Synchronität | Repository-Prozess | fehlende Checks, fehlender Item-Status | PR-/Check-/Project-Nachweis | unbewiesen |

## Fehler-Injektionen (sicherer Ort: eigene Prozesse / lokale Verifikationsinstallation)

1. Leere/nicht beschreibbare Datenbankablage → kontrollierter, verständlicher Startfehler (Test).
2. Abgebrochener erster Start (Kill des eigenen Testprozesses während Migration) → nächster Start migriert konsistent, keine korrupte Teilmigration (Transaktion je Migration).
3. Absichtlich roter Test/Build in kontrolliertem Probebranch → CI-Kontexte rot.
4. Fehlendes Secret in nicht benötigter Konfiguration → Start erfolgreich ohne jegliches Secret.
5. Beschädigtes CI-Paket (fehlende `release-metadata.json`) → Smoke-Validierung/Install-Skript lehnt ab.
6. Verbotener ad-hoc-`dotnet publish`-Versuch → Install-Skript verweigert (fehlende Metadaten).

Nicht anwendbar: Netz-Injektion (keine externe Fachquelle in diesem Schritt), Emittenten-/GitHub-Fehler (keine solche Integration in diesem Schritt). Kalenderzeit-Gatter: nicht anwendbar (kein zeitlicher Dauerbetriebs-Claim).

## Interferenz und Parallelität

Geteilter Desktop/Ports/IIS der Entwicklungsmaschine: Eingriffe nur gezielt auf den der Testinstanz zugeordneten Anwendungspool, niemals den gesamten `w3wp`-Prozess; keine parallelen Builds anderer Repos; Injektionen sequenziell; vor recycleauslösenden Aktionen prüfen, ob andere Nachweise laufen.

## Stabilitätsbilanz

Greenfield: kein Bestandscode betroffen. Fortbestandsnachweise: wiederholter Start ohne Doppelmigration oder geänderte Zufallsdaten; Paketierung reproduzierbar/nachvollziehbar versioniert; keine neuen Secrets im Repository. Restlücke: Linux-Nachweise entstehen zunächst runnerbasiert (Produktionsparitäts-Delta, externe Verifikation Profil L).

## Testbedarf

Unit-/Hosttests wie in Punkt 3; Node-Tests für Manifest-Generator/Validator inkl. Fehlerinjektion; CI-Smoke je RID; reale End-to-End-Abnahme: lokale Ausführung plus Testinstanz-Installation aus CI-Artifact mit `/health`- und Listener-Nachweis sowie Wiederanlauf nach kontrolliertem Stop/Start.

## Offene Punkte

Keine.
