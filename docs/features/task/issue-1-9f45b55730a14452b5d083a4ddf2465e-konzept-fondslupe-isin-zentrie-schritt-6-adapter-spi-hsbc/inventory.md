# Bestandsaufnahme — Schritt 6

## unbewiesen

- Reale Emittenten-Endpunkte sind außerhalb der automatisierten Tests unbewiesen; der einmalige reale HSBC-Verifikationsschritt auf der Testinstanz ist noch nicht durchgeführt.
- Die hier aufgenommene HSBC-Originaldatei ist ein realer Stichtagsbestand zum Aufzeichnungszeitpunkt (Stichtag 2026-12-09). Ob sie zum späteren Live-Verifikationszeitpunkt noch frisch genug für die 10-Kalendertage-Validierung ist, ist nicht im Voraus beweisbar.

## kaputt

Keine bekannten kaputten Bestandsbausteine.

## unbekannt

Keine offenen technischen Punkte. Bekannte fachliche Grenze: Eine ISIN kodiert den Emittenten nicht; die Erkennung muss auf einer expliziten, nicht ratenden Zuordnung aufbauen.

## Bestehende Bausteine

| Bereich | Befund | Konsequenz für Schritt 6 |
|---|---|---|
| Positionsmodell | `src/Fondslupe.Web/Holdings/HoldingContracts.cs`: `HoldingPosition` mit optionalen Feldern ISIN, Name, Ticker, Gewicht, Land, Sektor, Währung, Asset-Klasse; `SnapshotImport` mit Stichtag, Abrufzeitpunkt, Quelle, Deckung. | Der Adapter erzeugt genau dieses Modell; fehlende Felder bleiben `null`. |
| Pflichtvalidierung und Persistenz | `src/Fondslupe.Web/Holdings/HoldingsSnapshotService.cs` validiert Quelle, leere Positionsliste, Stichtagsfrische (10 Kalendertage), Gewichtssumme (98–102 %) und Zeilenregel; persistiert append-only mit Validierungsereignissen. | Der Adapter importiert nie an der Validierung vorbei. |
| Fonds-/Emittentenzustand | `EnsureFund`, `MarkFundUnsupported`, `MarkIssuerUnsupported` vorhanden. | Nicht auflösbare Emittenten werden ohne Schätzung `unsupported` persistiert. |
| ISIN-Prüfung | `IsinValidator.cs` normalisiert und prüft Form/Luhn. | Kopfloser Pfad nimmt nur syntaktisch gültige ISIN an. |
| API-Vertrag | `FundContractService`/`FundApiEndpoints` sind Schritt-5-Vertragsmeilenstein; `IFundInitialRetrievalScheduler` ist inert (Schritt 7). | Schritt 6 ändert das öffentliche API-/Scheduler-Verhalten nicht. |
| Netztestkonvention | `tests/Fondslupe.Tests/Conventions/NetworkUsageGuardTests.cs` verbietet HTTP-/Socket-Muster in allen Quellen. | Eine einzige benannte Produktivausnahme für das Egress-Gateway plus engerer Adapterscan nötig. |
| Snapshot-Testharness | `SnapshotCoreTestHelpers.cs`: kontrollierte Zeit, isolierte SQLite-Dateien. | Reale SQLite-Integrationstests möglich. |
| Adapter-/Gateway-Code | Nicht vorhanden. | Neu unter `src/Fondslupe.Web/Adapters/`; Tests unter `tests/Fondslupe.Tests/Adapters/`. |
| XLS-Verarbeitung | Keine Excel-Abhängigkeit vorhanden. HSBC-Datei ist BIFF-/OLE-`.xls` (Magie `D0CF11E0A1B11AE1`). | `ExcelDataReader` 3.9.0 (MIT, `.xls`-fähig) als geprüfte Abhängigkeit. |
| Community-Referenz | `ucits-etf-issuer-holdings` (MIT) deckt iShares, Vanguard, Xtrackers, Amundi, SPDR, Invesco ab — nicht HSBC. | Fachliche Konzeptprüfung für AK 6.8, keine Codeübernahme. |

## Fixture-Befund der aufgezeichneten Originaldatei

`tests/Fondslupe.Tests/Holdings/Fixtures/hsbc-ie00b4x9l533-holdings-2026-12-31.xls` — einmalig bewusst live aufgezeichnet am 2026-12-31 (Provenienz in `*.provenance.json`: HTTP 200, `application/xls`, 243200 Bytes, SHA-256 `50284e06…79dc`).

Verifizierte Struktur (per xlrd-Inspektion):

- Einzelnes Sheet `Report`, 1297 Zeilen × 8 Spalten.
- Zeile 2: `Name` / `HSBC MSCI World UCITS ETF`; Zeile 3: `Date` / Excel-Serial 46365 = **2026-12-09**; Zeile 4: `Fund Size`.
- Zeile 7 (Index 6): exakte Spaltenfolge `ISIN`, `CUSIP`, `SecurityName`, `NumberOfShare`, `MarketValue`, `Country`, `LocalCurrencyCode`, `Weighting`.
- 1290 Datenzeilen (Index 7–1296), Gewichtungssumme **99,99988 %** — innerhalb der 98–102 %-Volldeckungsgrenzen.
- Erste Positionen: Apple Inc 5,95402 %, Microsoft Corp 3,73732 %, NVIDIA Corp 3,5184 %.
- **Nicht geliefert:** Ticker, Sektor, Asset-Klasse — bleiben `null`. **Teilweise leer:** ISIN bei 105 Positionen (Cash-/Abrechnungspositionen), Country bei 100 Positionen; `LocalCurrencyCode` ist durchgehend befüllt. `Country` sind Vollnamen (z. B. `United States`), keine ISO-Codes — keine Normalisierung erfinden.
- `Weighting` ist bereits ein Prozentwert (5,95402 = 5,95 %), nicht 0–1.
