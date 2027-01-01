# Umsetzungsplan — Schritt 6: Adapter-SPI und HSBC-Verifikationsadapter

## unbewiesen

- Die reale Einzelverifikation auf der Testinstanz ist externer Restnachweis und wird nicht lokal behauptet.
- Die Zukunftsfrische der realen HSBC-Quelle ist extern unbewiesen. Das Fixture hat den Quell-Stichtag 2026-12-09; lokale Validierungstests setzen die kontrollierte Bewertungszeit in das zulässige 10-Kalendertage-Fenster. Eine Prüfung zum Capture-Zeitpunkt 2026-12-31 muss dagegen nachweislich als `reference-date-too-old` abgelehnt werden.
- Schritt 7 aktiviert Lazy Loading erst später; dieser Schritt beweist nur die kopflose Einbindungsfähigkeit.

## kaputt

Keine bekannten.

## unbekannt

Keine offenen Punkte. Scope-Ausschlüsse sind projektplangegeben: keine UI, kein Lazy-Loading über die API, kein Tageslauf, keine Issue-Automatik, keine weiteren Emittentenadapter, keine echte Netznutzung in automatisierten Tests.

## Architektur

1. **Adapter-SPI unter `src/Fondslupe.Web/Adapters/`**:
   - `AdapterSelfDescription` (Adaptername, Emittenten-Schlüssel/Anzeigename, Quellentyp, Quellen-URL, Deckungsart, Adapterversion).
   - `IIssuerHoldingsAdapter` als Plugin-Naht: `SelfDescription`, `Supports(isin)`, `RetrieveAndNormalizeAsync(isin, gateway, ct)`.
   - `NormalizedAdapterSnapshot`: Quelle, Quellen-URL, Stichtag, Abrufzeitpunkt, Deckung, Positionen, Rohformat, Bytezahl, SHA-256.
   - Kontrollierte Fehler als `AdapterException` mit stabilem Fehlercode (`egress-timeout`, `http-error-status`, `invalid-format`, `changed-columns`, `empty-table`, `missing-reference-date`, `truncated-file`).
2. **Emittentenerkennung ohne Schätzung**: `IssuerAdapterResolver` wählt genau einen Adapter, der die ISIN ausdrücklich unterstützt. Kein Treffer → `unsupported` ohne Netzaufruf; mehrere Treffer → fail-closed-Konfigurationsfehler. Der HSBC-Verifikationsadapter deklariert den belegten Verifikationsfall `IE00B4X9L533` explizit (eine ISIN kodiert den Emittenten nicht; Raten oder Emittenten-Durchprobieren verletzt Lastschonung und Datenwahrheit).
3. **Einzige Emittenten-Egress-Gateway-Stelle**:
   - `IIssuerEgressGateway` abstrahiert einen einzelnen HTTP-GET-Abruf (`IssuerEgressResponse`: Status, Bytes, Content-Type).
   - `HttpIssuerEgressGateway` ist die einzige Produktivdatei mit direktem HTTP-Client: erzwingt HTTPS ohne Userinfo, keine automatischen Redirects, Antwortgrößenbegrenzung, Timeout, Serialisierung der Abrufe prozessweit (kein paralleler Massenabruf), Protokollierung von Start/Status/Bytes/Dauer.
   - Keine Retries, keine Fondslisten-Scans.
4. **HSBC-Verifikationsadapter**:
   - Erzeugt aus der kanonischen ISIN die dokumentierte HSBC-Holdings-URL (`https://www.assetmanagement.hsbc.co.uk/api/v1/download/document/{isin}/gb/en/holdings`).
   - Verlangt strukturell erwartetes BIFF-/OLE-XLS: OLE-Magie prüfen, Sheet `Report`, Metadaten (`Name`, `Date` als Excel-Datum), exakte Spaltenfolge.
   - Stichtag ausschließlich aus der Quelldatei; `Weighting` als Prozentwert. ISIN, Name, Land, Währung werden übernommen, soweit geliefert; Ticker/Sektor/AssetClass bleiben `null`; leere Länder-/ISIN-Felder bleiben `null`.
   - Jeder Parse-/Format-/HTTP-/Gateway-Fehler erzeugt einen kontrollierten Adapterfehler ohne Teilpositionen.
   - XLS-Parsing über `ExcelDataReader` 3.9.0 (MIT); Lizenzprüfung in `license-check.md`.
5. **Kopflose Ausführung**: `IssuerAdapterRetrievalService.RetrieveOnceAsync(isin)` kapselt ISIN-Normalisierung/Prüfung, Erkennung, genau einen Adapterabruf und Übergabe als `SnapshotImport` an `HoldingsSnapshotService`. Protokolliert Auslösebeginn und Ergebnis. Bei unbekanntem Emittenten: `MarkFundUnsupported` ohne Gateway-Aufruf. Bei Adapter-/Validierungsfehlern bleibt ein vorhandener valider Snapshot unverändert. `IFundInitialRetrievalScheduler` bleibt unverändert inert.
6. **Dependency Injection**: Gateway, HSBC-Adapter, Resolver und Retrieval-Service werden in `Program.cs` registriert, sodass Schritt 7 denselben Service aktivieren kann.
7. **Konventionstests**: Der repositoryweite Network-Guard erhält genau eine benannte Produktivausnahme (`HttpIssuerEgressGateway.cs`). Ein neuer Adapter-Architekturscan prüft alle Adapterdateien außerhalb des Gateways auf HTTP-Clients, Sockets, WebRequest, Prozess-/Curl-Muster. Tests bleiben netzfrei.

## Fixture- und Provenienzplan

- Original-Fixture und Provenienz-JSON sind bereits aufgezeichnet (siehe inventory.md). Automatisierte Tests rufen die URL nie auf.
- Mutierte Fixtures werden im Test aus den Originalbytes abgeleitet (Magie zerstört, abgeschnitten, HTML/JSON-Bytes, leere/veränderte Arbeitsmappe) und bleiben netzfrei. Für Spalten-/Leere-Varianten wird eine minimale XLS-Arbeitsmappe im Test erzeugt (ExcelDataWriter aus ExcelDataReader entfällt — stattdessen: mutierte Zeilen werden über eine kleine BIFF-Erzeugung oder über bewusst strukturell veränderte Originaldatei nachgewiesen; bevorzugt: Spaltenmutation durch gezieltes Ersetzen der Header-Texte in einer im Test erzeugten XLS-Datei mittels xlrd-kompatibler Minimalerzeugung ist nicht trivial — daher Nachweis über Zeilenstruktur-Mutationen an vorhandenen Bytes plus Header-Umbenennungsfixture, die einmalig aus dem Original durch Byte-Patch der Header-Zellen erzeugt wird, falls machbar; sonst kontrollierte `changed-columns`-Prüfung über abweichende Sheet-/Metadatenstruktur).

## Akzeptanzkriterien als verbindliche Prüfliste

| AK | Verbindliches Kriterium | Geplanter Nachweis |
|---|---|---|
| 6.1 | Emittenten eindeutig erkennen, Adapter auswählen, unbekannte ohne Schätzung `unsupported` kennzeichnen. | Resolver-Tests (Treffer, kein Treffer, Mehrdeutigkeit); Ausführungstest persistiert `unsupported` ohne Gateway-Aufruf. |
| 6.2 | HSBC-Adapter normalisiert Fixture vollständig in das einheitliche Modell; nicht gelieferte Felder bleiben leer statt erfunden. | Golden-Fixture-Test: 1290 Positionen, Stichtag 2026-12-09, erste Positionen exakt (Apple 5,95402 %), Gewichtssumme 99,99988, Ticker/Sektor/AssetClass durchgehend `null`, leere ISIN-/Länderfelder bleiben leer. |
| 6.3 | Beschädigte/leere/strukturell veränderte/veraltete Fixtures → kontrollierte Fehler, keine Teilschätzungen. | Mutationstests: OLE-Magie zerstört, abgeschnitten, JSON-/HTML-Bytes, fehlender Stichtag, geänderte Spalten, leere Tabelle, alter Stichtag über kontrollierte Validierungszeit. |
| 6.4 | Nur notwendige Abrufe pro ISIN, keine Fondslisten-Scans, keine parallelen Massenabfragen. | Zählendes Gateway-Testdouble: Erfolg und Fehler je genau ein GET, unbekannte ISIN null GETs, keine Retries. |
| 6.5 | Quelle, Quellen-URL, Quell-Stichtag in jedem Ergebnis; Adapter-Selbstbeschreibung vollständig. | Golden-/Selbstbeschreibungstests: `hsbc`, dokumentierte URL, Deckung, Adapterversion, Stichtag. |
| 6.6 | Über einzige Gateway-Stelle kopflos einbindbar; ein einzelner HSBC-Abruf ohne UI auslösbar und protokolliert; lokaler Nachweis mit Gateway-Testdouble; reale Ausführung ist Schritt 7/externer Restnachweis. | DI-/Integrationstest: `IssuerAdapterRetrievalService` ohne UI, Fixture-Gateway-Double, Protokolleinträge, SQLite-Import/Validierung. |
| 6.7 | Statischer/scanbasierter Architekturtest: HSBC-Adapter baut keine direkte Netzclient-/Socket-/Native-Curl-Verbindung neben dem Gateway auf. | Neuer Konventionstest scannt Adapterquellen; repo-weiter Guard mit genau einer Gateway-Ausnahme. |
| 6.8 | Eignung von `ucits-etf-issuer-holdings` dokumentiert geprüft: Konzepte, Abweichungen, Lizenz, Übernahme/Nichtübernahme begründet; keine ungeprüfte Abhängigkeit. | Referenzbewertung in `docs/help/adapter-spi-hsbc.md` (MIT-Lizenz, HSBC-Lücke, begründete Nichtübernahme von Emittenten-Durchprobieren/Retry-Stale-Cache/Normalisierungserfindung). |

## Betriebsnachweise und Fehler-Injektionen

| Injektion / Grenze | Lokaler Nachweis | Erwartung |
|---|---|---|
| HTTP-Timeout | Gateway-Testdouble wirft Timeout-Egress-Ausnahme | `egress-timeout`, kein Snapshot, kein Zweitabruf |
| HTTP-Fehlerstatus | Testdouble liefert 403/500 | `http-error-status`, keine Teilpositionen |
| Ungültiges XLS / JSON-artige Bytes | ASCII-/JSON-Bytes statt OLE | `invalid-format`, keine Normalisierung |
| Abgeschnittene Datei | gekürzte Originalbytes | kontrollierter Parsefehler statt Teilmenge |
| Geänderte Spalten | Header-Mutation | `changed-columns`, keine Teilschätzung |
| Leere Tabelle | Datenzeilen entfernt | `empty-table` beziehungsweise Validierung `empty-positions` |
| Alter Stichtag | Originalfixture bei Bewertungszeit 2026-12-31 | `reference-date-too-old`, kein neuer gültiger Snapshot |
| Unbekannte ISIN/Emittent | Resolver ohne Treffer | `unsupported`, null Gateway-Aufrufe |
| Validierungsfehler nach vorhandenem Snapshot | gültiger Snapshot plus abgelehnter Import | append-only-Bestand unverändert |
| GitHub-/Update-Fehler | nicht anwendbar | Schritt verändert weder Issue-Automatik noch Updateverhalten |

## Kalenderzeit-Gatter

Nicht anwendbar für diesen Einzeladapter; reale Erneuerungsgatter gehören zum Tageslauf (Schritt 9). Die 10-Kalendertage-Stichtagsregel wird deterministisch mit kontrollierter Zeit geprüft.

## Stabilitätsbilanz

Berührt: Dependency Injection, Network-Guard-Konventionen, Testprojekt, Dokumentation. Unverändert: öffentliche ISIN-Endpunkte, Client-Sicherheit, Update-Orchestrierung, Scheduler-Verhalten, Snapshot-Schema, Validierungsregeln. Regression über die vollständige bestehende Suite plus neue Tests. Adapterfehler erzeugen keine weiteren Abrufe und verändern gültige Snapshots nicht.

## Community-Referenz-Prüfung (AK 6.8)

Geprüft an README, MIT-LICENSE und `schema/fund.schema.json` von `DylanMerigaud/ucits-etf-issuer-holdings`:

- **Übernehmbare Konzepte:** einheitliches Positionsmodell mit Quelle, `as_of`, Abrufzeitpunkt, `null` statt Schätzung für nicht publizierte Felder; fixture-/replaybasierte netzfreie Tests; explizite Fehlerklassen; Trennung von Rohquelle und normalisiertem Modell.
- **Nicht passend/unübernehmbar:** HSBC nicht abgedeckt; Python/TypeScript statt .NET; Emittenten-Durchprobieren bei der Erkennung erzeugt unnötige externe Zugriffe; `stale`-Caching/Retry widerspricht lastschonender Einmalabfrage und append-only-Datenwahrheit; ISO-Ländernormalisierung/Assetklassenmapping wäre für HSBC eine unzulässige Erfindung.
- **Lizenz:** MIT — grundsätzlich kompatibel, dennoch keine Abhängigkeit und keine Codeübernahme.
- **Ergebnis:** Konzeptübernahme beschränkt auf einheitliches Modell, Quellen-/Stichtagsprovenienz, netzfreie Original-Fixtures, `null` statt Schätzung.

## Dokumentations- und Abschlussplan

- `docs/help/adapter-spi-hsbc.md`: SPI, Egress-Regel, HSBC-Fixture/Provenienz, Felder, Fehlersemantik, Referenzbewertung.
- README „Aktueller Stand“ auf Schritt 6; redaktionelle Release Notes ergänzen.
- `pending-verification.md` um reale HSBC-Einzelverifikation/Testinstanz appenden.
- Kein Abnahmebericht in diesem Lauf; unabhängige Abnahme durch den Orchestrator.
