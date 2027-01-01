# Lizenzprüfung der Abhängigkeiten — Schritt 6

## Neue Abhängigkeit

| Paket | Version | Lizenz | Nachweis | Bewertung |
|---|---|---|---|---|
| ExcelDataReader | 3.9.0 (stabil) | MIT | NuGet-nuspec `<license type="expression">MIT</license>`, Projektrepository github.com/ExcelDataReader/ExcelDataReader | zulässig, mit MIT-License kompatibel |

- Transitive Laufzeitabhängigkeiten für das verwendete Zielframework (net8.0-Gruppe, verwendet von net10.0): **keine** — die nuspec-Abhängigkeitsgruppe ist leer. `System.ValueTuple` gilt nur für .NET Framework 4.6.2.
- `System.Text.Encoding.CodePages` wird nicht als Paket bezogen; der Provider ist Teil des .NET-10-Shared-Frameworks.
- Verwendung ausschließlich zum Lesen des Emittenten-`.xls` im HSBC-Adapter. Keine Netzfunktion der Bibliothek genutzt.
- Die zuvor erwogene Alternative NPOI wurde verworfen, weil deren Binärverteilung seit 2.8.0 eine „Open Source Maintenance Fee"-Bedingung enthält.

## Community-Referenz

`DylanMerigaud/ucits-etf-issuer-holdings` steht unter MIT-Lizenz. Es entsteht weder eine Paket- noch eine Codeabhängigkeit; die Referenz wurde ausschließlich fachlich bewertet (docs/help/adapter-spi-hsbc.md). Keine Lizenzkonflikte.

## Ergänzung Korrektur-Durchlauf 2: Test-only-Abhängigkeit Mono.Cecil

| Paket | Version | Lizenz | Nachweis | Bewertung |
|---|---|---|---|---|
| Mono.Cecil | 0.11.6 | MIT | NuGet-nuspec license expression MIT, Projektrepository github.com/jbevain/cecil | zulässig |

- Ausschließlich Testabhängigkeit () für den Assembly-Metadaten-Scan (AK 6.7);
  kein Produktivcode, nicht Teil der ausgelieferten Pakete, keine transitive Laufzeitabhängigkeit der Anwendung.

## Bestandsabhängigkeiten

Unverändert aus den Schritten 1–5; keine neuen Konflikte.

## Ergebnis

**Lizenzprüfung bestanden.** Genau eine neue Produktivabhängigkeit (MIT, keine transitiven Laufzeitabhängigkeiten), keine ungeprüfte Übernahme.
