# Fondslupe

Webservice für den Blick ins Innere von Fonds und ETFs: Zu einer ISIN liefert die Fondslupe die vollständigen, vom Emittenten veröffentlichten Bestände (Holdings) — mit täglicher Aktualisierung und historischer Änderungsverfolgung.

## Prinzip

- **ISIN-zentrierte Abfrage:** Angefragt wird mit der ISIN eines Fonds. Ist sie unbekannt, wird der erste Datenabruf beim Emittenten angestoßen; danach erfolgt die Aktualisierung täglich.
- **Emittenten-Adapter:** Jeder Fondsemittent (iShares, HSBC, Xtrackers, …) publiziert Bestände in eigenem Format und eigener Technik. Pro Emittent kapselt ein Adapter den Abruf.
- **Historie statt Überschreiben:** Tägliche Snapshots werden versioniert gespeichert — Änderungen der Zusammensetzung bleiben nachvollziehbar.
- **Ehrlichkeit vor Vollständigkeit:** Kann für einen Emittenten keine offene Quelle gefunden werden, entsteht ein Issue zur Adapter-Entwicklung; der Dienst antwortet dann ausdrücklich „nicht unterstützt" statt mit Lücken oder Schätzwerten.

## Aktueller Stand

**Schritt 6 — Adapter-SPI und HSBC-Verifikationsadapter:** Die Anwendung enthält die Adapter-Plugin-Architektur für Fondsemittenten: eine Adapter-SPI mit Selbstbeschreibung (Adaptername, Emittent, Quellentyp, Quellen-URL, Deckungsart, Adapterversion), die einzige Emittenten-Egress-Gateway-Stelle (HTTPS-only, keine Redirects/Retries, Größenbegrenzung, prozessweite Serialisierung, vollständige Protokollierung) und den ersten realen Verifikationsadapter für HSBC (ISIN `IE00B4X9L533`). Der Adapter normalisiert das aufgezeichnete HSBC-XLS vollständig in das einheitliche Positionsmodell — nicht gelieferte Felder (Ticker, Sektor, Asset-Klasse, teilweise ISIN/Land) bleiben nachweislich leer statt erfunden. Beschädigte, leere, strukturell veränderte oder veraltete Quellen erzeugen kontrollierte Fehler ohne Teilschätzungen. Unbekannte Emittenten werden ohne Netzaufruf und ohne Schätzung als `unsupported` markiert. Der kopflose Ausführungspfad ist produktiv verdrahtet und protokolliert; die Aktivierung über Lazy-Loading erfolgt erst in Schritt 7. Architektur, Fixture-Herkunft und die geprüfte Community-Referenzbewertung sind in [docs/help/adapter-spi-hsbc.md](docs/help/adapter-spi-hsbc.md) beschrieben.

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
