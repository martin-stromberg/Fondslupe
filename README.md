# Fondslupe

Webservice für den Blick ins Innere von Fonds und ETFs: Zu einer ISIN liefert die Fondslupe die vollständigen, vom Emittenten veröffentlichten Bestände (Holdings) — mit täglicher Aktualisierung und historischer Änderungsverfolgung.

## Prinzip

- **ISIN-zentrierte Abfrage:** Angefragt wird mit der ISIN eines Fonds. Ist sie unbekannt, wird der erste Datenabruf beim Emittenten angestoßen; danach erfolgt die Aktualisierung täglich.
- **Emittenten-Adapter:** Jeder Fondsemittent (iShares, HSBC, Xtrackers, …) publiziert Bestände in eigenem Format und eigener Technik. Pro Emittent kapselt ein Adapter den Abruf.
- **Historie statt Überschreiben:** Tägliche Snapshots werden versioniert gespeichert — Änderungen der Zusammensetzung bleiben nachvollziehbar.
- **Ehrlichkeit vor Vollständigkeit:** Kann für einen Emittenten keine offene Quelle gefunden werden, entsteht ein Issue zur Adapter-Entwicklung; der Dienst antwortet dann ausdrücklich „nicht unterstützt" statt mit Lücken oder Schätzwerten.

## Aktueller Stand

**Schritt 5 — ISIN-API-Vertrag ohne echte Emittentenabrufe:** Die Anwendung startet ohne vorkonfigurierte Secrets, migriert ihre SQLite-Betriebsdatenhaltung idempotent und beantwortet `/health` ohne Authentifizierung. Sie enthält Backup-/Restore-Kette, msTools.Updater-Orchestrierung, einheitliche Client-Sicherheit, den geschützten HTTP-/MCP-Updatezugang und den internen append-only-Snapshot-/Validierungskern aus den vorherigen Schritten. Neu sind die geschützten maschinellen Endpunkte `GET /api/funds/{isin}/holdings` und `GET /api/funds/{isin}/status` mit Scope `data:read`: Eine syntaktisch gültige, bislang unbekannte ISIN wird genau einmal persistent als gewünscht registriert und antwortet nicht blockierend mit `pending` sowie der maschinell lesbaren Begründung `registered-no-retrieval-pipeline`. Ungültige ISIN werden ohne Registrierung kontrolliert abgelehnt; wiederholte und parallele Anfragen erzeugen keine Duplikate. Dieser Vertragsmeilenstein stößt bewusst noch keinen Emittentenabruf, kein Adapter-Lazy-Loading und keinen Hintergrundauftrag an und erfindet keine Positionen, Stichtage, Quellen oder `available`-Zustände. Der Konsumentenvertrag ist in [docs/help/isin-api-vertrag.md](docs/help/isin-api-vertrag.md) beschrieben.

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
