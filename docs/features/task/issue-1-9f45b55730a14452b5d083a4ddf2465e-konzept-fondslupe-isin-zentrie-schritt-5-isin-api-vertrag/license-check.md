# Lizenzprüfung der Abhängigkeiten — Schritt 5

## unbewiesen

- Diese Prüfung wurde im selben Entwicklungslauf erstellt und ist keine unabhängige Modell-Instanz.
- Sie ersetzt keine juristische Beratung. Da in diesem Schritt keine Abhängigkeit hinzugefügt, aktualisiert oder entfernt wurde, beschränkt sie sich auf die Verifikation des unveränderten Abhängigkeitsstands und die Fortschreibung der vorherigen Bewertung.

## kaputt

Keine Lizenzunstimmigkeit gefunden.

## unbekannt

Keine neue unbekannte Lizenz.

## Ergebnis

**Status:** Keine Unstimmigkeiten; keine neue Abhängigkeit.

## Prüfumfang

| Bereich | Befund |
|---------|--------|
| Produktivprojekt `src/Fondslupe.Web/Fondslupe.Web.csproj` | unverändert; keine neue `PackageReference` |
| Testprojekt `tests/Fondslupe.Tests/Fondslupe.Tests.csproj` | unverändert; keine neue `PackageReference` |
| weitere Testprobe-Projekte | unverändert |
| `package.json` / `package-lock.json` | unverändert; keine neue npm-Abhängigkeit |
| eigener neuer Code | ausschließlich repositoryeigener MIT-lizenzierter Quelltext; keine kopierte externe Implementierung |

## Bewertung

Die Lizenzbewertungen aus Schritt 3 und dem unveränderten Schritt-4-Stand gelten fort:

- Produktiv- und Testabhängigkeiten sind MIT oder Apache-2.0 und damit permissiv.
- Die npm-Werkzeugkette bleibt Entwicklungs-/CI-only und wird nicht in das installierbare Anwendungspaket kopiert.
- Es wurden keine GPL-, AGPL- oder LGPL-Komponenten eingeführt.
- Die ISIN-Prüfzifferlogik wurde direkt aus der öffentlich beschriebenen ISIN-/Luhn-Verfahrensweise implementiert; es wurde kein externer Quelltext kopiert und keine neue Bibliothek eingebunden.

## Sicherheits-/Toolchain-Hinweis ohne Lizenzkonflikt

Die unveränderte, gepinnte npm-Release-Toolchain meldet bei `npm audit` weiterhin 38 bekannte Verwundbarkeiten (34 moderat, 4 hoch) in dev-only transitiven Paketen. Das ist kein Lizenzbefund und wurde nicht durch diesen Schritt eingeführt. Es gibt im Repository keine npm-Produktivabhängigkeit (`npm audit --omit=dev` meldet 0). Der PR-Security-Scan ist für den Implementierungsstand grün. Eine Toolchain-Aktualisierung wäre ein separater Release-/CI-Wartungsschritt, weil die vorhandenen Versionen bewusst gepinnt und durch die Release-Kettenverträge getestet sind.

## Unstimmigkeiten

Keine.

## Einschränkungen der Prüfung

- Die Bewertung betrifft Software-Lizenzkompatibilität, keine Patent-, Marken- oder sonstigen Rechtsfragen.
- Da kein Abhängigkeitsdiff vorliegt, wurden die bereits bewerteten transitiven Dateien nicht erneut vollständig gelesen.
