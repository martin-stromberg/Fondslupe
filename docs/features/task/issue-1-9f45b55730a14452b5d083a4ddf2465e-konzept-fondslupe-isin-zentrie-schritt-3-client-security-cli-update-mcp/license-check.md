# Lizenzprüfung der Abhängigkeiten — Schritt 3

## unbewiesen

- Diese Prüfung wurde direkt im selben Entwicklungslauf erstellt; sie ist keine unabhängige Modell-Instanz. Die Lizenzmetadaten der neuen .NET-Abhängigkeiten wurden jedoch aus den jeweiligen `.nuspec`-Dateien im Endstand gelesen.
- Die Prüfung ersetzt keine juristische Beratung; für die hier gefundenen permissiven Lizenzen besteht jedoch kein erkennbarer Konflikt.

## kaputt

Keine Lizenzunstimmigkeit gefunden.

## unbekannt

Keine unbekannte Lizenz im neu hinzugefügten Produktivabhängigkeitszweig.

## Ergebnis

**Status:** Keine Unstimmigkeiten

## Projektlizenz und Vertriebsmodell

- Projektlizenz: MIT (Quelle: `LICENSE` im Repository-Root)
- Vertriebsmodell: Weitergabe/Open-Source-Release als installierbarer Dienst sowie Betrieb als Netzwerkdienst. Die MCP-Bibliothek wird als self-contained Bestandteil des Anwendungspakets verteilt; die npm-Abhängigkeiten bleiben Entwicklungs-/CI-Werkzeuge und werden nicht in das ausgelieferte Anwendungspaket kopiert.

## In diesem Schritt neu oder relevant geändert

| Paket | Version | Lizenz | Kategorie | Bewertung |
|-------|---------|--------|-----------|-----------|
| `ModelContextProtocol.AspNetCore` | `2.5.0` | Apache-2.0 | Permissiv | Unauffällig; `<license type="expression">Apache-2.0</license>` im `.nuspec` |
| `ModelContextProtocol` | `2.5.0` | Apache-2.0 | Permissiv | Unauffällig; transitive Produktivabhängigkeit, `.nuspec` geprüft |
| `ModelContextProtocol.Core` | `2.5.0` | Apache-2.0 | Permissiv | Unauffällig; transitive Produktivabhängigkeit, `.nuspec` geprüft |
| `Microsoft.Extensions.Caching.Abstractions` | `11.0.1` | MIT | Permissiv | Unauffällig; transitive Produktivabhängigkeit, `.nuspec` geprüft |
| `Microsoft.Extensions.Hosting.Abstractions` | `11.0.1` | MIT | Permissiv | Unauffällig; transitive Produktivabhängigkeit, `.nuspec` geprüft |

## Unverändert mitbewertete direkte Abhängigkeiten

| Paket | Version | Lizenz | Kategorie | Bewertung |
|-------|---------|--------|-----------|-----------|
| `msTools.Updater` | `0.11.0-rc.8` | MIT | Permissiv | Unauffällig; Bewertung aus Schritt 2 fortgeschrieben |
| `Microsoft.Data.Sqlite` | `10.0.1` | MIT | Permissiv | Unauffällig |
| `SQLitePCLRaw.bundle_e_sqlite3` | `2.1.12` | Apache-2.0 | Permissiv | Unauffällig |
| `Microsoft.AspNetCore.Mvc.Testing` | `10.0.1` | MIT | Permissiv | Unauffällig; nur Testabnahme |
| `Microsoft.NET.Test.Sdk` | `17.14.1` | MIT | Permissiv | Unauffällig; nur Testabnahme |
| `coverlet.collector` | `6.0.4` | MIT | Permissiv | Unauffällig; nur Testabnahme |
| `xunit` | `2.9.3` | Apache-2.0 | Permissiv | Unauffällig; nur Testabnahme |
| `xunit.runner.visualstudio` | `3.1.4` | Apache-2.0 | Permissiv | Unauffällig; nur Testabnahme |

## Transitive Abhängigkeiten

- Der Produktivgraph in `src/Fondslupe.Web/obj/project.assets.json` enthält im Endstand 24 Paketknoten. Der durch MCP hinzugekommene Zweig besteht aus den oben genannten Apache-2.0-/MIT-Paketen; die übrigen Knoten sind die bereits aus Schritt 2 bewerteten Microsoft-/SQLitePCL-/msTools-Komponenten ohne GPL/AGPL/LGPL.
- Der Testgraph in `tests/Fondslupe.Tests/obj/project.assets.json` enthält im Endstand 62 Paketknoten. Er unterscheidet sich vom Produktivgraph nur um die bereits bewertete Testinfrastruktur und frameworknahe Microsoft-Testabhängigkeiten.
- Der npm-Graph ist in diesem Schritt unverändert und bleibt dev-/CI-only; die Schritt-2-Bewertung (454 transitive Knoten, keine Produktverteilung) gilt fort.

## Unstimmigkeiten

Keine.

## Einschränkungen der Prüfung

- Die Bewertung betrifft ausschließlich Software-Lizenzkompatibilität, keine Patent-, Marken- oder sonstigen Rechtsfragen.
- Wie in Schritt 2 wurde nicht jede mitgelieferte Datei des unveränderten dev-only npm-Baums erneut vollständig gelesen; dieser Baum wird nicht verteilt oder in das Produkt eingebettet.
