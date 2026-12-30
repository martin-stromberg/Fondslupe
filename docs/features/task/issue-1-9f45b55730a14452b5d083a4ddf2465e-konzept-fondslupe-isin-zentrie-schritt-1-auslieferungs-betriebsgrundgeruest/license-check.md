# license-check.md — Schritt 1

Datum: 2026-12-30.

## Verfahren

`dotnet list package --include-transitive` für `src/Fondslupe.Web` und `tests/Fondslupe.Tests`; Bewertung der Lizenztypen der direkten und transitiven Abhängigkeiten; Node-Seite: nur eigene Skripte ohne externe npm-Abhängigkeiten (kein node_modules, keine packages-lock-Abhängigkeiten) — verification per `package.json` (devDependencies leer bzw. nur pinned tooling ohne Laufzeitbeitrag).

## Ergebnis

| Abhängigkeit | Lizenz | Bewertung |
|---|---|---|
| Microsoft.AspNetCore.* / Microsoft.EntityFrameworkCore.* (net10.0) | MIT (ASP.NET Core Runtime/Shared Framework) | zulässig |
| Microsoft.EntityFrameworkCore.Sqlite | MIT | zulässig |
| SQLitePCLRaw.* (e_sqlite3 u. a.) | Apache-2.0 | zulässig; vulnerable Version auf sichere angehoben (NU1903) |
| xunit / coverlet / Microsoft.NET.Test.Sdk (nur Tests) | Apache-2.0/MIT | zulässig, keine Auslieferung im Produktpaket |
| Node-Tooling (semantic-release nur CI-seitig) | MIT | läuft ausschließlich in CI, nicht im ausgelieferten Produkt |

Keine copyleft-pflichtigen (GPL/AGPL/LGPL) oder unklaren Lizenzen im Auslieferungspfad. Eigenes Projekt unter MIT (LICENSE im Root). Für ein öffentliches Repository zulässig: keine Infrastrukturinhalte, keine Secrets — durch Hygiene-Scan automatisiert überwacht.

## Bewertung

**Freigegeben.** Bei neuen Abhängigkeiten in Folgeschritten ist diese Prüfung zu wiederholen (Lifecycle-Pflicht).
