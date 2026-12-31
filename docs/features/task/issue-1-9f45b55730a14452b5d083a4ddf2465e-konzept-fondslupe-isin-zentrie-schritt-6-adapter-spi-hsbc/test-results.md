# Testergebnisse — Schritt 6

Ausführungsdatum: 2026-12-31, lokale Entwicklungsmaschine, vollständig netzunabhängige automatisierte Tests.

## Gesamtergebnis

| Prüfung | Ergebnis |
|---|---|
| `dotnet test Fondslupe.slnx` (Release) | **233/233 bestanden**, 0 Fehler, 0 übersprungen |
| Coverage (XPlat Code Coverage, cobertura) | **line-rate 0,9117** — deutlich über dem 50-%-Gate |
| `npm run test:release` | **33/33 bestanden** (nach `npm ci` im frischen Worktree — Umgebungsvoraussetzung, kein Defekt) |
| `dotnet format Fondslupe.slnx --verify-no-changes` | **sauber** |

## Neue Tests in diesem Schritt (29)

| Testdatei | Tests | Inhalt |
|---|---|---|
| `HsbcHoldingsAdapterTests` | 12 | Selbstbeschreibung, explizite Supports-Entscheidung, Golden-Fixture-Vollnormalisierung (1290 Positionen, Stichtag, Provenienz, SHA-256, exakte Gewichte, Feldleere), Mutationen (OLE-Magie, abgeschnitten, JSON-Bytes, geänderte Spalten, leere Tabelle, fehlender Stichtag), HTTP-Fehlerstatus, Timeout ohne Retry, unbekannte ISIN vor jedem Netzaufruf |
| `IssuerAdapterResolverTests` | 4 | Einzeltreffer, kein Treffer ohne Schätzung, fail-closed bei Mehrdeutigkeit, Selbstbeschreibungsliste |
| `IssuerAdapterRetrievalServiceTests` | 9 | Erfolgsimport mit Provenienz und Protokoll gegen reale SQLite-Datei, veralteter Stichtag zum Aufzeichnungsdatum (`reference-date-too-old`), unveränderter Bestand nach verworfenem Reimport, unbekannter Emittent ohne Gateway-Aufruf, ungültige ISIN, Timeout ohne Persistenz/Retry, geänderte Spalten, leere Tabelle, Duplikat ohne zweites Snapshot |
| `AdapterArchitectureTests` | 2 | Scan aller Adapterquellen auf Netzclient-/Socket-/Prozessmuster; genau eine Gateway-Implementierungsdatei |
| `AdapterHostWireabilityTests` | 2 | Produktiv-DI-Komposition (`WebApplicationFactory<Program>`): headless Ausführung mit Fixture-Gateway-Double und kontrollierter Zeit importiert 1290 Positionen; Produktiv registriert `HttpIssuerEgressGateway` als einzige Gateway-Implementierung |

## Betriebsnachweise / Fehler-Injektionen (alle lokal, testdouble-/fixture-basiert)

| Injektion | Ergebnis |
|---|---|
| HTTP-Timeout | `egress-timeout`, kein Snapshot, exakt ein Abruf, kein Retry |
| HTTP-Fehlerstatus (403) | `http-error-status` mit Statuscode im Text, exakt ein Abruf |
| Ungültiges XLS / JSON-artige Bytes | `invalid-format`, keine Positionen |
| Abgeschnittene Datei (50 %) | kontrollierte `AdapterException`, keine Teilpositionen |
| Geänderte Spalten | `changed-columns`, keine Teilschätzung |
| Leere Tabelle | `empty-table` |
| Fehlender Stichtag | `missing-reference-date` |
| Alter Stichtag (Fixture bei 2026-12-31) | Validierung `reference-date-too-old`, kein Import |
| Unbekannte ISIN/Emittent | `unsupported` persistiert, null Gateway-Aufrufe |
| Ungültige ISIN | Ablehnung vor Erkennung/Netz |
| Mehrdeutige Adapterkonfiguration | fail-closed `InvalidOperationException` beziehungsweise kontrolliertes `AdapterFailed` |
| Verworfener Reimport nach validem Snapshot | Bestand unverändert (append-only-Stabilität) |
| Exakter Duplikat-Reimport | kein zweites Snapshot |

## Reale lokale End-to-End-Abnahme

Die Kopf-Ausführungskette wurde gegen die **echte Produktiv-DI-Komposition** (`WebApplicationFactory<Program>`)
mit isolierter echter SQLite-Datei, kontrollierter Zeit und Fixture-Gateway-Testdouble ausgeführt:
Auflösung des Services, ein einzelner headless Abruf, Pflichtvalidierung und append-only-Persistenz von
1290 Positionen samt Stichtag/Quelle — ohne UI und ohne Netz.

## Bewusste Grenzen

- Kein automatisierter Test nutzt das reale HSBC-Netz; die Live-Verifikation ist externer Restpunkt (pending-verification.md).
- Gateway-Serialisierung/Größenbegrenzung sind strukturell implementiert und review-geprüft, nicht behavioral getestet (Begründung review.md).
