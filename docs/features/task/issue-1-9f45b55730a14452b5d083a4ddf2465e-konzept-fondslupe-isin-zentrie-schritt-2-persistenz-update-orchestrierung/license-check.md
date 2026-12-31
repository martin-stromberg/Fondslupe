# Lizenzprüfung der Abhängigkeiten — Schritt 2

## unbewiesen

- Diese Prüfung wurde direkt im selben Entwicklungslauf erstellt; sie ist keine unabhängige Modell-Instanz. Die Lizenzmetadaten wurden jedoch im Endstand aus den Paketartefakten beziehungsweise Lockfiles gelesen.
- Die Prüfung ersetzt keine juristische Beratung; für die hier gefundenen permissiven Lizenzen besteht jedoch kein erkennbarer Konflikt.

## kaputt

Keine Lizenzunstimmigkeit gefunden.

## unbekannt

Keine unbekannte Lizenz im bewerteten Endstand. Die einzige zunächst nicht maschinell ausgewiesene transitive npm-Komponente `qrcode-terminal` wurde über die mitgelieferte `LICENSE`-Datei als Apache-2.0 bestätigt.

## Ergebnis

**Status:** Keine Unstimmigkeiten

## Projektlizenz und Vertriebsmodell

- Projektlizenz: MIT (Quelle: `LICENSE` im Repository-Root)
- Vertriebsmodell: Weitergabe/Open-Source-Release als installierbarer Dienst; zusätzlich Betrieb als Netzwerkdienst. Die npm-Abhängigkeiten werden ausschließlich als Entwicklungs-/CI-Werkzeuge verwendet und nicht in das ausgelieferte Anwendungspaket kopiert. (Quelle: Repository-Workflows, `package.json`, Installationspaketierung)

## Abhängigkeiten

| Paket | Version | Neu/geändert in diesem Branch | Lizenz | Kategorie | Bewertung |
|-------|---------|-------------------------------|--------|-----------|-----------|
| `msTools.Updater` | `0.11.0-rc.8` | Ja | MIT | Permissiv | Unauffällig; Lizenz im `.nupkg`-Nuspec als `<license type="expression">MIT</license>` gelesen |
| `Microsoft.Data.Sqlite` | `10.0.1` | Nein | MIT | Permissiv | Unauffällig |
| `SQLitePCLRaw.bundle_e_sqlite3` | `2.1.12` | Nein | Apache-2.0 | Permissiv | Unauffällig |
| `Microsoft.AspNetCore.Mvc.Testing` | `10.0.1` | Nein | MIT | Permissiv | Unauffällig; nur Testabnahme |
| `Microsoft.NET.Test.Sdk` | `17.14.1` | Nein | MIT | Permissiv | Unauffällig; nur Testabnahme |
| `coverlet.collector` | `6.0.4` | Nein | MIT | Permissiv | Unauffällig; nur Testabnahme |
| `xunit` | `2.9.3` | Nein | Apache-2.0 | Permissiv | Unauffällig; nur Testabnahme |
| `xunit.runner.visualstudio` | `3.1.4` | Nein | Apache-2.0 | Permissiv | Unauffällig; nur Testabnahme |
| `semantic-release` | `25.0.9` | Nein | MIT | Permissiv | Unauffällig; CI/dev-only |
| `@semantic-release/commit-analyzer` | `13.0.1` | Nein | MIT | Permissiv | Unauffällig; CI/dev-only |
| `@semantic-release/github` | `12.0.10` | Nein | MIT | Permissiv | Unauffällig; CI/dev-only |
| `@semantic-release/release-notes-generator` | `14.1.1` | Nein | MIT | Permissiv | Unauffällig; CI/dev-only |
| `ajv` | `8.18.0` | Nein | MIT | Permissiv | Unauffällig; CI/dev-only |
| `ajv-formats` | `2.1.1` | Nein | MIT | Permissiv | Unauffällig; CI/dev-only |
| `conventional-changelog-conventionalcommits` | `9.3.1` | Nein | ISC | Permissiv | Unauffällig; CI/dev-only |

## Transitive Abhängigkeiten

- NuGet-Produktivgraph laut `src/Fondslupe.Web/obj/project.assets.json`: 10 Paketknoten; neben den direkten Paketen ausschließlich `Microsoft.AspNetCore.App.Internal.Assets`, `System.CodeDom`, `System.Management` (jeweils MIT) sowie `SQLitePCLRaw.*` (Apache-2.0). Keine GPL/AGPL/LGPL-Komponente.
- NuGet-Testgraph laut `tests/Fondslupe.Tests/obj/project.assets.json`: 56 Paketknoten einschließlich eigenem Projekt. Alle fremden Paket-Nuspecs wurden lokal ausgewertet: MIT oder Apache-2.0. `xunit.abstractions` enthält keinen modernen `<license>`-Ausdruck, verweist aber per `licenseUrl` auf die xUnit-Lizenz; der Lizenztext wurde als Apache-2.0 geprüft. Der eigene Projektknoten `Fondslupe.Web` ist keine Drittanbieter-Komponente.
- npm-Graph laut `package-lock.json`: 454 Paketknoten (direkt und transitiv, ohne den Wurzelknoten) mit Lizenzfeldern überwiegend MIT/ISC sowie Apache-2.0, BSD-2/3-Clause, BlueOak-1.0.0, CC0-1.0, `(MIT OR CC0-1.0)`, Python-2.0, Artistic-2.0 und CC-BY-3.0. Diese Werkzeuge werden nicht in das Produktpaket ausgeliefert und nicht mit Produktivcode verlinkt; im Kontext eines reinen CI/dev-only-Werkzeugbaums ist das unauffällig. `qrcode-terminal@0.12.0` hat kein `license`-Feld im Lockfile, aber eine mitgelieferte Apache-2.0-`LICENSE`-Datei.

## Unstimmigkeiten

Keine.

## Einschränkungen der Prüfung

- Die transitive npm-Lizenzbewertung beruht auf den Lockfile-Metadaten und einer gezielten Dateiprüfung des einzigen zunächst unbekannten Pakets; nicht jede mitgelieferte Datei aller 454 npm-Pakete wurde vollständig gelesen. Da der npm-Baum nicht verteilt oder in das Produkt eingebettet wird, ist das hier vertretbar.
- Die Bewertung betrifft ausschließlich Software-Lizenzkompatibilität, keine Patent-, Marken- oder sonstigen Rechtsfragen.
