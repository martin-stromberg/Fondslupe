# Code-Review — Schritt 6 (einschließlich Integritätsrandfälle und Diff-Strukturprüfung)

## Strukturprüfung des endgültigen Diffs

| Bereich | Bewertung |
|---|---|
| `src/Fondslupe.Web/Adapters/` (6 neue Dateien) | konform zu AGENTS.md; klare Trennung SPI/Gateway/Adapter/Resolver/Ausführung |
| `src/Fondslupe.Web/Program.cs` | nur 5 DI-Registrierungszeilen + using — keine Verhaltensänderung bestehender Pfade |
| `src/Fondslupe.Web/Fondslupe.Web.csproj` | genau eine neue Paketreferenz (ExcelDataReader 3.9.0, MIT) |
| `tests/Fondslupe.Tests/Conventions/NetworkUsageGuardTests.cs` | eine benannte Ausnahme für die einzige Gateway-Datei; Scan bleibt für alle anderen Quellen scharf |
| `tests/Fondslupe.Tests/Adapters/` (5 neue Dateien) | netzunabhängig; keine `https://`-Literale; Endpunktvergleiche über Provenienz-JSON |
| Fixtures + Provenienz | Original unverändert binär; Mutationen mechanisch abgeleitet und deklariert |
| `docs/help/adapter-spi-hsbc.md`, README, RELEASE_NOTES, pending-verification | konsistent, ohne lokale Pfade/Hostnamen/Testinstanzdetails |

## Sicherheitsrelevante Prüfung

- **Egress-Härtung:** HTTPS-only, Userinfo-Verbot, keine Redirects (verhindert stille Umleitung auf andere Hosts), keine AutomaticDecompression (Größenbegrenzung wirkt auf Rohbytes), 32-MiB-Begrenzung streaminggeprüft vor vollständiger Speicherung, Semaphore serialisiert prozessweit — geprüft.
- **Injection-Oberfläche:** Der URL-Pfad enthält ausschließlich die kanonische, Luhn-geprüfte ISIN in lower-case; keine weiteren Eingaben erreichen die URL.
- **Parser-Robustheit:** BIFF-Parsing über geprüfte Bibliothek statt Eigenbau; jede Bibliotheksausnahme wird kontrolliert gekapselt; keine fremden Inhalte in SQL-Strings (Persistenz erfolgt parametrisiert durch den Bestandskern).
- **Logging:** protokolliert Host/Pfad, Status, Bytes, Dauer und Fehlercodes — keine Response-Inhalte, keine Secrets (HSBC benötigt keine Zugangsdaten; Userinfo ist verboten).
- **CodePages-Registrierung:** statisch einmalig, Standard für BIFF; keine neue Angriffsfläche, da ausschließlich die Emittentenantwort gelesen wird und alle Fehler kontrolliert sind.

## Integritätsrandfälle (Code-Ebene)

- `ParseReportSheet` bricht bei fehlendem Header/Stichtag/Tabelle kontrolliert ab; Datenzeilen werden erst nach der Kopfzeile akzeptiert; vollständig leere Zeilen werden übersprungen statt als 0-%-Positionen interpretiert — geprüft gegen die Originalstruktur (Metadatenzeilen vor der Kopfzeile).
- Gewichtungszellen müssen numerisch sein; nichtnumerische Gewichtung → `invalid-format` (keine 0-%-Erfindung).
- `decimal.Round((decimal)weighting, 8)` eliminiert Gleitkommaartefakte — durch exakte Golden-Werte (5,95402) und exakte Summe 99,99988 belegt.
- Datumswerte werden als Excel-Serial (double) oder formatiertes DateTime akzeptiert — belegt durch das reale Originalformat, das ExcelDataReader als formatiertes Datum liefert.
- Der Speicherpfad nutzt den unveränderten Schritt-4-Kern; keine Migration nötig, kein Schemaeingriff.
- `RetrieveOnceAsync` fängt ausschließlich `AdapterException` kontrolliert ab; unerwartete Ausnahmen bleiben sichtbar statt als Datenwahrheit getarnt zu werden.

## Verbleibende ehrliche Hinweise

- Keine Verhaltensänderung an API/Scheduler — absichtlich; die Aktivierung ist Schritt 7.
- Gateway-Serialisierung/Größenbegrenzung: code-review-geprüft, nicht behavioral getestet (Begründung in review.md).
- `dotnet format --verify-no-changes` abschließend verifiziert sauber.

## Ergebnis

**Code-Review bestanden** — keine offenen Defekte; die dokumentierten Grenzen sind bewusste, projektplangegebene Entscheidungen.
