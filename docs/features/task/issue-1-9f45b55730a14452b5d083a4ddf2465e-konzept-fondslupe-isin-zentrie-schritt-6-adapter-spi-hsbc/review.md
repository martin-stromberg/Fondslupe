# Eigenes Endreview — Schritt 6: Adapter-SPI und HSBC-Verifikationsadapter

## Prüfung gegen die verbindliche AK-Prüfliste

| AK | Ergebnis | Nachweis |
|---|---|---|
| 6.1 Emittentenerkennung/Adapterauswahl, unbekannte ohne Schätzung `unsupported` | erfüllt | `IssuerAdapterResolverTests` (Treffer, Null bei keinem Treffer, fail-closed bei Mehrdeutigkeit); `IssuerAdapterRetrievalServiceTests.UnknownIssuer_IsMarkedUnsupportedWithoutAnyGatewayCall` persistiert `unsupported` bei null Gateway-Aufrufen. Die Erkennung ist bewusst explizit (Verifikations-ISIN), weil eine ISIN den Emittenten nicht kodiert — Raten ist strukturell ausgeschlossen. |
| 6.2 Vollständige Normalisierung des Fixtures, nicht gelieferte Felder bleiben leer | erfüllt | `GoldenFixture_NormalizesCompletelyIntoUnifiedPositionModel`: 1290 Positionen, Stichtag 2026-12-09 aus der Quelle, Apple/Microsoft exakt, Gewichtssumme 99,99988, Ticker/Sektor/AssetClass durchgehend `null`, 105 leere ISIN und 100 leere Länder bleiben leer. |
| 6.3 Beschädigte/leere/veränderte/veraltete Fixtures → kontrollierte Fehler | erfüllt | Mutationstests: zerstörte OLE-Magie (`invalid-format`), halbierte Datei (kontrollierter `AdapterException` ohne Teildaten), JSON-Bytes (`invalid-format`), umbenannte Spalte (`changed-columns`), leere Tabelle (`empty-table`), fehlender Stichtag (`missing-reference-date`); alter Stichtag → `reference-date-too-old` durch Pflichtvalidierung (`StaleFixtureAtCaptureDate_IsRejectedByMandatoryValidation`). |
| 6.4 Nur notwendige Abrufe, keine Scans, keine Parallelmassen | erfüllt | Zählendes Gateway-Testdouble: Erfolg, HTTP-Fehler, Timeout und Parsefehler je exakt ein GET; unbekannte/ungültige ISIN null GETs; keine Retries. Der Gateway serialisiert prozessweit (Semaphore) und erlaubt keine Redirects — strukturell gegen Massenparallelität. |
| 6.5 Quelle/URL/Stichtag nachvollziehbar plus Selbstbeschreibung | erfüllt | Golden-Test prüft SourceKey, SourceURL (aus Provenienz-JSON gelesen, nicht hardcodiert), Stichtag, Rohformat/Bytes/SHA-256; `SelfDescription_IsCompleteAndDocumented` und `DescribeAdapters_ExposesSelfDescriptions` prüfen alle Selbstbeschreibungsfelder. |
| 6.6 Kopflose Einbindung über einzige Gateway-Stelle mit Protokoll, lokal mit Testdouble | erfüllt | `AdapterHostWireabilityTests` über die echte Produktiv-DI (`WebApplicationFactory<Program>`): Auflösung, headless Ausführung ohne UI, Import von 1290 Positionen in SQLite; Protokollnachweis zusätzlich in `SuccessfulRetrieval_ImportsValidatedSnapshotWithProvenanceAndProtocol` (Start- und Abschluss-Logeinträge). Reale Ausführung ist Schritt 7/externer Restpunkt und wird nicht behauptet. |
| 6.7 Statischer/scanbasierter Architekturtest | erfüllt | `AdapterArchitectureTests` scannt alle Adapterquellen auf Netzclient-/Socket-/Prozessmuster (Ausnahme nur die eine Gateway-Datei) und beweist, dass genau eine Gateway-Implementierungsdatei existiert; der repo-weite `NetworkUsageGuardTests` bleibt für alles andere scharf und läuft grün. |
| 6.8 Dokumentierte Referenzbewertung | erfüllt | `docs/help/adapter-spi-hsbc.md`: geprüfte Bewertung von `ucits-etf-issuer-holdings` — Konzepte, Abweichungen (HSBC-Lücke, Emittenten-Durchprobieren, Stale-Cache/Retry, Normalisierungserfindung), MIT-Lizenz, begründete Nichtübernahme; keine Abhängigkeit entstanden. |

## Integritätsrandfälle (explizit geprüft)

- **Teilpositionen bei Parsefehler:** Der Parser sammelt in einer lokalen Liste; jede Ausnahme verwirft den gesamten Bestand — es gibt keinen Pfad, auf dem eine Teilmenge den Adapter verlässt. Durch den halbierten-Datei-Test verifiziert.
- **Append-only-Stabilität:** `RejectedReimport_LeavesExistingValidSnapshotUnchanged` — nach validem Import führt ein später verworfener Import (Stichtag inzwischen zu alt) nicht zur Veränderung des gültigen Bestands.
- **Duplikatbehandlung:** `ExactDuplicateReimport_DoesNotAppendSecondSnapshot` — identische Quellinhalte erzeugen kein zweites Snapshot.
- **Fail-closed bei Konfigurationsfehler:** mehrdeutige Adapterkonfiguration erzeugt eine kontrollierte `AdapterFailed`-Antwort ohne Netzaufruf statt einer zufälligen Wahl.
- **Validierung vor Persistenz:** Der Adapter umgeht die Pflichtvalidierung nicht — er kennt sie nicht einmal; die Übergabe erfolgt ausschließlich als `SnapshotImport`.
- **ISIN-Prüfung vor allem:** syntaktisch ungültige Eingaben werden vor Erkennung und Netz abgelehnt.

## Datenwahrheit

- Stichtag ausschließlich aus der Quelldatei; Abrufzeitpunkt vom TimeProvider, niemals umgekehrt.
- Keine Feldinvention: Ticker/Sektor/AssetClass sind strukturell `null`, weil HSBC sie nicht liefert; ISO-Normalisierung der Ländernamen wurde bewusst unterlassen.
- Fixture-Herkunft vollständig dokumentiert (Provenienz-JSON mit SHA-256; der Golden-Test prüft den Hash der normalisierten Rohbytes gegen die Provenienz).

## Ehrlich offene Punkte / bewusste Grenzen

- Die prozessweite Serialisierung und Größenbegrenzung des `HttpIssuerEgressGateway` ist strukturell implementiert und per Code-Review geprüft, aber nicht behavioral getestet — ein solcher Test erforderte Netzwerk oder eine Aufweichung der Einzige-Netzstelle-Architektur. Die adapterseitige Einmalabruf-Eigenschaft (das eigentliche AK-6.4-Verhalten) ist behavioral bewiesen.
- Die Fixture-Stichtagsfrische ist zeitabhängig: Der Erfolgsimport nutzt kontrollierte Zeit 2026-12-12 innerhalb des 10-Tage-Fensters; zum Aufzeichnungsdatum 2026-12-31 ist die Ablehnung bewiesen. Die reale Live-Frische ist externer Restpunkt.
- `Supports` deckt nur die Verifikations-ISIN ab — dokumentierte, bewusste Begrenzung statt Schätzung.

## Ergebnis

**Endreview bestanden.** Alle acht AKs sind durch automatisierte, netzunabhängige Tests belegt; die bewussten Grenzen sind dokumentiert und werden nicht behauptet.
