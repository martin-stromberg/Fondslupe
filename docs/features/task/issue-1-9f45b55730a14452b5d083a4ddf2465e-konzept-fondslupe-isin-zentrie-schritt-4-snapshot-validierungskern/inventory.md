# Bestandsaufnahme — Schritt 4

## unbewiesen

- Reale Aktualisierung und Beobachtung der Testinstanz auf den Schritt-4-Stand.
- Reales 72-Stunden-Kalendergatter im Tageslauf; es ist projektplanungsgemäß Schritt 9/19 vorbehalten.

## kaputt

Keine bekannten.

## unbekannt

Keine offenen technischen Fragen. Adapterprofile konkreter Emittenten entstehen erst ab Schritt 6; Schritt 4 muss sie nur eindeutig repräsentieren können.

## Umgebungsreferenz

Geprüft gegen die maschinenlokale Umgebungsbeschreibung der Entwicklungsmaschine, Revision r7, am 2026-12-31. Repo-Artefakte enthalten davon keine Infrastrukturdetails.

## Fakten des Ausgangsstands

- Solution `Fondslupe.slnx`, Produktprojekt `src/Fondslupe.Web`, Testprojekt `tests/Fondslupe.Tests`, Ziel `net10.0`, SDK-Pinning `11.0.101`.
- `DatabaseInitializer` verwendet eine transaktionale, idempotente Migrationsliste; Migrationen 0001 bis 0003 existieren. Jede Migration wird erst nach erfolgreichem SQL in `schema_migrations` eingetragen.
- `update_history` und Client-/Auditdaten sind bereits append-only-orientiert; `Program.cs` initialisiert die Datenbank vor dem ersten Request.
- `TimeProvider.System` ist bereits als Singleton registriert und eignet sich als kontrollierbare Zeitnaht für `stale`- und Stichtagsprüfungen.
- Es existiert noch kein fachlicher Fonds-, Emittenten-, Snapshot- oder Validierungskern und keine ISIN-API.
- Konventionstests verbieten externe Netznutzung in Tests und prüfen öffentliche Repository-Hygiene. Dadurch müssen alle Schritt-4-Nachweise SQLite-/Fixture-basiert sein.
- Schritt 3 liefert die Client-Sicherheit und die Senken-Sanitization. Der eigenständige fix-Commit dieses Laufs härtet ihre Präfixerkennung case-insensitiv und dokumentiert transformierte Deposition als Residuum.

## Strukturquellen

`AGENTS.md` wurde vollständig gelesen. Verbindliche Ablagen: Produktcode unter `src/Fondslupe.Web/`, Testcode unter `tests/Fondslupe.Tests/`, Lifecycle-Artefakte unter `docs/features/<branchname>/`. Es besteht kein Konflikt zum Projektplan. Die geplante fachliche Kohäsion legt Produktcode in `src/Fondslupe.Web/Holdings/` und Tests in `tests/Fondslupe.Tests/Holdings/` ab; das ist eine Untergliederung der bestehenden vorgeschriebenen Orte, keine Parallelstruktur.

## Betroffene Kettenglieder

Primär A9 und A10; vorbereitend A11, B5, B6 und E3. Das projektübergreifende Kettenregister wird vom Orchestrator fortgeschrieben und hier nicht verändert.

## Detaildokumente

- `inventory/snapshot-core-design.md`
