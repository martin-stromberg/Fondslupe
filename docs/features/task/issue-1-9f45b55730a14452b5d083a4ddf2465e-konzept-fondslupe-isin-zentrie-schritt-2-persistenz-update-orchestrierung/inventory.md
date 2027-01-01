# Bestandsaufnahme — Schritt 2

## unbewiesen

- Keine reale Update-, IIS-Pool- oder Linux-Dienstverifikation im Ausgangsstand.

## kaputt

Keine.

## unbekannt

- Die spätere Berechtigungs-/API-Oberfläche gehört Schritt 3 und ist hier nur als künftiger Konsument derselben Orchestrierungsgrenze relevant.

## Fakten des Ausgangsstands

- Solution `Fondslupe.slnx`, Produktprojekt `src/Fondslupe.Web`, Testprojekt `tests/Fondslupe.Tests`, Ziel `net10.0`, SDK `11.0.101` in `global.json`.
- `Program.cs` initialisiert vor dem ersten Request `DatabaseInitializer` und exponiert nur `/health` unauthentifiziert; keine Update-Steuer-Endpunkte vorhanden.
- `Infrastructure/DatabaseInitializer.cs` legt `schema_migrations` und `operational_meta` an; Migrationen laufen transaktional und idempotent.
- `Infrastructure/ReleaseMetadata.cs` liest `release-metadata.json`; `NetworkBinding.cs` erzwingt Loopback-Standard.
- CI liefert stabile Kontexte `pr-static-quality`, `pr-build-test`, `pr-security-scan` und aggregiertes `pr-package-smoke` mit realen Windows-/Linux-Smokes.
- `scripts/generate-update-manifest.mjs` erzeugt den verifizierten `update.json`-Vertrag mit `version`, `releaseNotes`, `publishedAt`, `assets[]` und `platform`, `runtimeIdentifier`, `assetName`, `assetUrl`, `sha256`, `sizeBytes`.
- `docs/installation/installation.md` benennt `msTools.Updater` 0.11.0-rc.8 als verbindliche net10-kompatible Version und dokumentiert den Manifestvertrag.
- `NuGet.config` enthält bislang nur nuget.org; keine repo-lokale Paketquelle und keine `msTools.Updater`-Paketdatei.
- Ausgangstestbestand laut Auftrag: 18 .NET-Tests und 22 Node-Tests grün.
- Konventionstests verbieten externe Endpunkte in Tests und scannen öffentliche Hygiene.
- Das reale Pre-Release `v1.0.0-rc.1` existiert und enthält `update.json` sowie win/linux-ZIPs; es dient nur als Vertragsreferenz, nicht als Schritt-2-Update-Nachweis.

## Strukturquellen

`AGENTS.md` wurde vollständig gelesen. Verbindliche Ablagen: Produktcode `src/Fondslupe.Web/`, Tests `tests/Fondslupe.Tests/`, Betriebsdoku `docs/installation/`, Anwenderdoku `docs/help/`, Lifecycle unter `docs/features/<branch>/`. Kein Konflikt zwischen Projektplan und Strukturquelle erkannt.

## Betroffene Kettenglieder

G3/G4/G8 und J1–J4 unmittelbar; G5/G6/J5 vorbereitend. Der Orchestrator führt die zentrale Kettenevidenz; dieser Schritt dokumentiert nur erbrachte lokale Nachweise.

## Detaildokumente

- `inventory/update-vertrag.md`
