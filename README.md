# Fondslupe

Webservice für den Blick ins Innere von Fonds und ETFs: Zu einer ISIN liefert die Fondslupe die vollständigen, vom Emittenten veröffentlichten Bestände (Holdings) — mit täglicher Aktualisierung und historischer Änderungsverfolgung.

## Prinzip

- **ISIN-zentrierte Abfrage:** Angefragt wird mit der ISIN eines Fonds. Ist sie unbekannt, wird der erste Datenabruf beim Emittenten angestoßen; danach erfolgt die Aktualisierung täglich.
- **Emittenten-Adapter:** Jeder Fondsemittent (iShares, HSBC, Xtrackers, …) publiziert Bestände in eigenem Format und eigener Technik. Pro Emittent kapselt ein Adapter den Abruf.
- **Historie statt Überschreiben:** Tägliche Snapshots werden versioniert gespeichert — Änderungen der Zusammensetzung bleiben nachvollziehbar.
- **Ehrlichkeit vor Vollständigkeit:** Kann für einen Emittenten keine offene Quelle gefunden werden, entsteht ein Issue zur Adapter-Entwicklung; der Dienst antwortet dann ausdrücklich „nicht unterstützt" statt mit Lücken oder Schätzwerten.

## Aktueller Stand

**Schritt 7 — ISIN-API mit Lazy Loading und ehrlichen Zuständen:** Die geschützten Endpunkte `GET /api/funds/{isin}/status` und `GET /api/funds/{isin}/holdings` registrieren syntaktisch gültige ISIN idempotent und lösen bei fehlendem validiertem Datenbestand genau einen durable deduplizierten Erstabruf aus. Die erste Antwort ist nicht blockierend `pending`; ein serieller Hintergrund-Worker nutzt die Adapter-SPI und die einzige Emittenten-Egress-Gateway-Stelle. Die API meldet anschließend ehrlich `in-progress`, `available`, `failed`, `unsupported` oder `stale`, liefert bei validen Snapshots Positionen, Quelle, Stichtag, Abrufzeitpunkt und Validierungsmetriken und hält `positions=null` ausdrücklich als „kein Datenbestand“. Unterbrochene Aufträge werden nach Prozessneustart ohne Dublette fortgesetzt; vor dem Lazy-Mechanismus registrierte ISIN erhalten einen deduplizierten Upgrade-Backfill. Der maschinelle Vertrag ist in [docs/help/isin-api-vertrag.md](docs/help/isin-api-vertrag.md), Adapter- und Egress-Architektur in [docs/help/adapter-spi-hsbc.md](docs/help/adapter-spi-hsbc.md) beschrieben.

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
