# Fondslupe

Webservice für den Blick ins Innere von Fonds und ETFs: Zu einer ISIN liefert die Fondslupe die vollständigen, vom Emittenten veröffentlichten Bestände (Holdings) — mit täglicher Aktualisierung und historischer Änderungsverfolgung.

## Prinzip

- **ISIN-zentrierte Abfrage:** Angefragt wird mit der ISIN eines Fonds. Ist sie unbekannt, wird der erste Datenabruf beim Emittenten angestoßen; danach erfolgt die Aktualisierung täglich.
- **Emittenten-Adapter:** Jeder Fondsemittent (iShares, HSBC, Xtrackers, …) publiziert Bestände in eigenem Format und eigener Technik. Pro Emittent kapselt ein Adapter den Abruf.
- **Historie statt Überschreiben:** Tägliche Snapshots werden versioniert gespeichert — Änderungen der Zusammensetzung bleiben nachvollziehbar.
- **Ehrlichkeit vor Vollständigkeit:** Kann für einen Emittenten keine offene Quelle gefunden werden, entsteht ein Issue zur Adapter-Entwicklung; der Dienst antwortet dann ausdrücklich „nicht unterstützt" statt mit Lücken oder Schätzwerten.

## Aktueller Stand

**Schritt 4 — Snapshot-, Validierungs- und Zustandskern:** Die Anwendung startet ohne vorkonfigurierte Secrets, migriert ihre SQLite-Betriebsdatenhaltung idempotent und beantwortet `/health` ohne Authentifizierung. Sie enthält Backup-/Restore-Kette, msTools.Updater-Orchestrierung, einheitliche Client-Sicherheit sowie den geschützten HTTP-/MCP-Updatezugang aus den vorherigen Schritten. Neu ist der interne append-only-Datenkern für Emittenten, Fonds, Holdings-Snapshots, Positionsdaten und Validierungsereignisse: Importierte Bestände werden vor Übernahme gegen Quelle, Positionszahl, Gewichtssumme, Stichtagsfrische und Deckungsprofil geprüft; verworfene Bestände ersetzen niemals den letzten gültigen Snapshot. Die Zustände `pending`, `available`, `unsupported` und `stale` werden deterministisch aus persistenten Fakten abgeleitet. In diesem Milestone existieren bewusst noch keine öffentliche ISIN-Abfrage, keine Emittentenadapter und kein automatischer Aktualisierungslauf; sie folgen in späteren Schritten.

## Bauen und Testen

Voraussetzung: .NET SDK `11.0.101` (durch `global.json` exakt gepinnt, kein Roll-forward); das Ziel-Framework ist `net10.0`. Für die Release-Werkzeuge Node `24.x`.

```sh
dotnet restore Fondslupe.slnx
dotnet build Fondslupe.slnx --configuration Release
dotnet test Fondslupe.slnx
```

Die Tests sind vollständig netzunabhängig und fixture-/konventionsbasiert.

Lokaler Lauf (Loopback-only, Port 5080):

```sh
dotnet run --project src/Fondslupe.Web
curl http://127.0.0.1:5080/health
```

## Installation und Betrieb

Siehe [docs/installation/installation.md](docs/installation/installation.md) — Windows/IIS und Linux/systemd, Paketformat, Update-/Rückkehrweg, Watchdog, Loopback-Härtung sowie maschinelle Client-Provisionierung, geschützte Update-API und MCP-Registrierung. Eine kompakte Betreiberübersicht liegt in [docs/help/client-update-zugang.md](docs/help/client-update-zugang.md). Installationen erfolgen ausschließlich aus versionierten Paketen über das mitgelieferte Installations-/Update-Skript, niemals aus ad-hoc kopierten Build-Ausgaben.

## Entwicklung

### Git-Hooks aktivieren (einmalig je Klon)

```sh
sh githooks/install-hooks.sh
```

Die Hooks verhindern direkte Commits/Pushes auf `main`/`staging` und prüfen vor dem Push, dass keine unfertigen Implementierungsstubs das Repository verlassen. Details: [githooks/README.md](githooks/README.md).

### Commit- und Versionskonvention

Conventional Commits mit semantic-release: `feat` → minor, `fix`/`perf` → patch, `BREAKING CHANGE` → major; `docs`, `chore`, `plan`, `refactor`, `test`, `ci` erzeugen keinen Versionsbump. Merges nach `staging` erzeugen Pre-Releases, die Promotion nach `main` das Stable-Release — jeweils mit Windows-/Linux-Paketen und dem msTools.Updater-Manifest `update.json`.

### Repository-Workflow

Feature-Branches → Pull Request nach `staging` → CI (Pflichtchecks `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-smoke`) → Promotion `staging` → `main`.

### Öffentliches Repository

Dieses Repository ist öffentlich: keine lokalen Pfade, Hostnamen, Tokens, Zugänge oder Testinstanzdetails in committed Artefakten. Konventionstests und der CI-Hygiene-Scan prüfen das automatisiert.

## Lizenz

Siehe [LICENSE](LICENSE).
