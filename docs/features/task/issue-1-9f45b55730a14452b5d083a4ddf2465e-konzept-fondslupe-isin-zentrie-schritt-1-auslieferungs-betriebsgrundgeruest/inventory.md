# Bestandsaufnahme — Schritt 1

## unbewiesen
- Keine (Greenfield; es gibt keinen Bestand, der unbewiesen fortbestehen müsste).

## kaputt
- Keine.

## unbekannt
- Keine.

## Repository-Bestand (vor diesem Schritt)

- `README.md`, `LICENSE`, `.gitignore`, `issue.md`, `docs/` (Projektplanung unter `docs/projects/…`). Kein Produktcode, keine Solution, keine CI, keine Hooks, keine Scripts.
- Remote-Branches: `main`, `staging` (beide gleicher Initialstand), Projekt-Basisbranch `task/issue-1-…-konzept-fondslupe-isin-zentrie` (Planungs-PR #2, Draft).
- Schritt-Branch ist vom Basisbranch abgezweigt und noch nicht gepusht.

## Verfügbare Referenzmuster (nur lesend, maschinenlokal; nicht Teil dieses Repos)

| Quelle | Relevantes Muster | Übernahmeentscheidung |
|---|---|---|
| Referenzsolution FinanceManager (.NET 10) | Schichtenmodell, Blazor Server, SQLite-Persistenz, CI-/Release-Workflows (`pr-staging-ci.yml`, `staging-ci.yml`, `release.yml`, `verify-pr-source.yml`, `security-scan.yml`, Promotion/Backmerge), Composite-Action `build-and-package`, `scripts/generate-update-manifest.mjs` mit Node-Tests, `release.config.js` (semantic-release, conventionalcommits, `docs`/`chore` ohne Bump) | Muster werden als Vorlage adaptiert; Versions-/SDK-/Node-Werte werden an die verbindliche Plattformfestlegung dieses Projekts angepasst (SDK 11.0.101, net10.0, Node 24.x), nicht kopiert. |
| Pattern-Collection `Git-Hooks/githooks` | `pre-commit`/`pre-push` mit Schutz geschützter Branches plus Python-Qualitätschecks, `install-hooks.sh/.cmd` | Übernahme des Hook-Sets; nicht zutreffende prüfspezifische Checks werden nur übernommen, soweit sie auf dieses Repo anwendbar sind. |
| Pattern-Collection `CI-Workflows/instructions.md` | Beschreibung der sieben Workflow-Dateien und der Hybrid-Job-Struktur, Troubleshooting-Erfahrungen | Als Bauanleitung für die eigene CI verwendet. |
| Pattern-Collection `Webserver-Setup/instructions.md` | im Referenzklon nicht vorhanden (nur CI-Workflows, Git-Hooks, Issues, readme) | Abweichung dokumentiert: Webserver-Einordnung wird stattdessen aus der abstrakten IIS-/ANCM-Dokumentation der Referenzsolution und den Installationserfahrungen der Referenz abgeleitet. |

## Plattform- und Werkzeugfestlegung (verbindlich, aus Projektplan)

- `net10.0` für Produktiv- und Testcode; `global.json` pinnt SDK `11.0.101` mit deaktiviertem Roll-forward.
- Node `24.x` für die Release-Automation; semantic-release mit conventionalcommits; `feat`/`fix`/`perf` versionsrelevant, `docs`/`chore`/`plan` ohne Bump.
- `msTools.Updater` Variante B (repo-lokale `.nupkg`-Quelle) ist **nicht** Teil dieses Schritts (erst Schritt 2); in diesem Schritt gibt es daher keine `NuGet.config`-Sonderquelle.

## Umgebungsfakten (abstrakt, geheimnisfrei)

- Einzige installierte SDK-Version: .NET SDK 11.0.101; net10-Laufzeit-/Referenzpakete vorhanden. Node 24.x, Python 3, Git-Bash vorhanden.
- Eine abstrakt bezeichnete lokale Testinstanz (Profil W, Windows/IIS) existiert und antwortet vor dem ersten Deployment erwartungsgemäß mit „Verzeichnis leer". Deployment dorthin nur über den dokumentierten automatisierten Installationsweg aus CI-Artifacts.
- Maschinenbesonderheiten laut stehender Umgebungsbeschreibung der Entwicklungsmaschine (Revision r5, Prüfdatum 2026-12-29): Shell-/Pfadlandschaft Windows/MSYS, keine unautorisierten erhöhten Rechte, aktive Benutzerarbeit auf demselben Desktop, Fehler-Injektionen nur an eigenen Prozessen/lokaler Verifikationsinstallation, App-Pool gezielt statt `w3wp` ganz.

## Querschnittsliste (konventionsrelevante Muster, repoweit)

Greenfield: es gibt keine Bestandsverwendungen. Für neu geschaffene Konventionen gilt: alle Workflow-Dateien, alle Skripte, alle Konfigurationen müssen denselben Paket-/Manifestvertrag und dieselben Pflichtcheck-Namen verwenden — der Code-Review-Schritt prüft das repoweit (Suchmuster: `release-metadata.json`, `update.json`, `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-smoke`, `net10.0`, `11.0.101`).

**Nachträgliche Berichtigung 2026-12-30:** Die ursprüngliche Planungsannahme nannte das Release-Manifest `update-manifest.json`. Die vor der Schritt-2-Integration durchgeführte Verifizierung gegen `msTools.Updater` 0.11.0-rc.8 ergab dagegen verbindlich `update.json` mit den Feldern `version`, `releaseNotes`, `publishedAt`, `assets` sowie je Asset `platform`, `runtimeIdentifier`, `assetName`, `assetUrl`, `sha256` und `sizeBytes`. Der Kernauftrag — msTools.Updater-kompatibles maschinenlesbares Manifest mit Runtime-Zuordnung, Asset-URLs, SHA-256 und Größen — bleibt unverändert.
