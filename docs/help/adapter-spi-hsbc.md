# Adapter-SPI, Egress-Gateway und HSBC-Verifikationsadapter

Schritt 6 der Fondslupe führt die Adapter-Plugin-Architektur für Fondsemittenten ein: eine
Adapter-SPI, die einzige Emittenten-Egress-Gateway-Stelle und den ersten realen
Verifikationsadapter für HSBC (ISIN `IE00B4X9L533`, HSBC MSCI World UCITS ETF).

## Architekturüberblick

```
ISIN → IssuerAdapterResolver → IIssuerHoldingsAdapter → IIssuerEgressGateway (einzige Netzstelle)
     → Rohbytes → Normalisierung → HoldingsSnapshotService (Pflichtvalidierung) → append-only SQLite
```

- **`IIssuerHoldingsAdapter`** (`src/Fondslupe.Web/Adapters/`): Plugin-Naht pro Emittent.
  `Supports(isin)` entscheidet ohne Netzaufruf, `RetrieveAndNormalizeAsync` liefert den
  vollständig normalisierten Bestand oder eine kontrollierte `AdapterException` mit stabilem
  Fehlercode. Teilpositionen verlassen den Adapter niemals.
- **`AdapterSelfDescription`**: Adaptername, Emittenten-Schlüssel/Anzeigename, Quellentyp,
  Quellen-URL-Template, Deckungsart (`full/full`) und Adapterversion — für jeden Adapter
  maschinell abfragbar (`IssuerAdapterResolver.DescribeAdapters`).
- **`IIssuerEgressGateway` / `HttpIssuerEgressGateway`**: die einzige Produktivstelle mit
  direktem HTTP-Client. Erzwingt HTTPS ohne Userinfo, keine Redirects, keine Retries,
  Antwortgrößenbegrenzung (32 MiB), prozessweite Serialisierung (keine parallelen
  Massenabfragen) und protokolliert Start, Status, Bytes und Dauer jedes Abrufs.
- **`IssuerAdapterRetrievalService`**: kopfloser Ausführungspfad — ISIN-Prüfung, Erkennung,
  genau ein Adapterabruf, Übergabe an die Pflichtvalidierung/append-only-Persistenz.
  Unbekannte Emittenten werden ohne Netzaufruf als `unsupported` markiert. Fehler verändern
  vorhandene gültige Snapshots nie.

## Emittentenerkennung ohne Schätzung

Eine ISIN kodiert ihren Emittenten nicht. Der Resolver wählt deshalb ausschließlich Adapter,
die eine ISIN ausdrücklich unterstützen; kein Treffer bedeutet `unsupported` ohne Netzaufruf,
mehrere Treffer sind ein fail-closed-Konfigurationsfehler. Der HSBC-Verifikationsadapter
deklariert in diesem Schritt den belegten Verifikationsfall `IE00B4X9L533` explizit. Weitere
HSBC-ISIN erfordern eine ebenso explizite, geprüfte Zuordnung — niemals Raten, Suchen oder
Emittenten-Durchprobieren (Letzteres würde unnötige externe Zugriffe erzeugen und die
Lastschonungsanforderung verletzen).

## HSBC-Quelle und Fixture-Herkunft

- Quelle: dokumentierter XLS-Download der HSBC-Produktseite,
  `https://www.assetmanagement.hsbc.co.uk/api/v1/download/document/{isin}/gb/en/holdings`
  (pro Abruf genau ein GET, keine Fondslisten-Scans).
- Original-Fixture: `tests/Fondslupe.Tests/Holdings/Fixtures/hsbc-ie00b4x9l533-holdings-2026-12-31.xls`,
  einmalig bewusst live aufgezeichnet am 2026-12-31 (HTTP 200, `application/xls`, 243200 Bytes).
  Zweistufige Provenienz: die byte-identische HSBC-Originalauslieferung trug SHA-256
  `50284e06bd64a9ed14724360a248b37cd598a285786cf608b0eee1bb78cc79dc`; die committete Fixture ist
  die datenminimierte Variante (SHA-256 `036d526b1f73925b72628a97182151f247bda688e33307feabb7805ac6b9a012`),
  bei der ausschließlich drei personenbezogene Metadatenfelder (BIFF-WriteAccess-Nutzerfeld sowie
  Autor/„zuletzt gespeichert von" in den OLE-Dokumenteigenschaften) längentreu durch Leerzeichen
  ersetzt wurden — Bytezahl, OLE-/BIFF-Struktur und alle 1290 Positionszeilen sind unverändert.
  Patch-Skript, Bytebereiche und beide Hashes sind in `sanitize-golden-fixture.py` und
  `*.provenance.json` neben der Fixture dokumentiert; ein Prüfer kann das Original erneut von
  HSBC beziehen, denselben deterministischen Patch anwenden und den bereinigten Hash vergleichen.
  Automatisierte Tests nutzen ausschließlich diese Aufzeichnung und führen keinerlei Netzaufrufe
  durch.
- Mutationsfixtures (`hsbc-mutated-*.xls`) sind mechanisch aus dem Original abgeleitet
  (Zellwerte 1:1 kopiert, jeweils genau eine deklarierte strukturelle Mutation), dokumentiert in
  `hsbc-mutated-fixtures.provenance.json`.

## Datenmodell der HSBC-Datei (Stichtag 2026-12-09)

Sheet `Report`: Metadaten (`Name`, `Date` als Excel-Datum, `Fund Size`), danach die exakte
Spaltenfolge `ISIN`, `CUSIP`, `SecurityName`, `NumberOfShare`, `MarketValue`, `Country`,
`LocalCurrencyCode`, `Weighting`; 1290 Positionen, Gewichtungssumme 99,99988 %.

Übernommen werden: Positions-ISIN, Name (`SecurityName`), Gewichtung (Prozentwert), Land,
Währung sowie der Stichtag aus der Quelldatei. **Nicht geliefert** werden Ticker, Sektor und
Asset-Klasse — sie bleiben durchgehend leer (`null`). Cash-/Abrechnungspositionen ohne ISIN
oder Land (105 beziehungsweise 100 Zeilen) behalten diese Leere ebenfalls. Es wird nichts
ergänzt, interpoliert oder geschätzt. Länderangaben sind Quell-Vollnamen (z. B.
`United States`) und werden nicht auf ISO-Codes normalisiert.

## Kontrollierte Fehlercodes

| Code | Bedeutung |
|---|---|
| `egress-timeout` / `egress-connection-failed` / `egress-policy-violation` / `egress-response-too-large` | Transportfehler der Gateway-Stelle |
| `http-error-status` | Emittenten-Endpunkt antwortet nicht mit HTTP 200 |
| `invalid-format` | Keine OLE/`.xls`-Datei, unparsebar/abgeschnitten, Sheet `Report` fehlt, nicht-numerische Gewichtung, typveränderte Schlüsselzellen (numerisch/boolesch statt Text in ISIN/Name/Land/Währung, nicht-numerischer Stichtag), leere Pflichtfelder (Name, Währung) oder textuelle Positions-ISIN mit ungültiger ISO-6166-Form/Luhn-Prüfziffer |
| `changed-columns` | Kopfzeile beginnt mit `ISIN`, aber die exakte Spaltenfolge weicht ab |
| `missing-reference-date` | Kein verwertbarer Stichtag in der Quelle |
| `empty-table` | Keine Positionszeilen |
| `unsupported-isin` | ISIN wird vom Adapter nicht unterstützt (vor jedem Netzaufruf) |

Jeder dieser Fehler erzeugt genau einen Gateway-Abruf (oder keinen), keine Teildaten und keine
Veränderung vorhandener Snapshots. Validierungsfehler danach (z. B. `reference-date-too-old`
bei zu altem Stichtag) folgen dem Snapshot-Validierungskern aus Schritt 4.

## Grenzen dieses Schritts

- Der kopflose Pfad ist in der Produktiv-DI verdrahtet und protokolliert; die **Aktivierung**
  über Lazy-Loading/API erfolgt erst in Schritt 7. `IFundInitialRetrievalScheduler` bleibt inert.
- Reale Live-Verifikation gegen HSBC auf der Testinstanz ist ein externer Restnachweis
  (Bot-Schutz-/Erreichbarkeitslage ist im Labor nicht beweisbar).
- Kein Tageslauf, keine UI, keine weiteren Emittentenadapter.

## Bewertung der Community-Referenz `ucits-etf-issuer-holdings` (AK 6.8)

Geprüft am 2026-12-31 an README, MIT-LICENSE und `schema/fund.schema.json` des öffentlichen
Projekts `DylanMerigaud/ucits-etf-issuer-holdings` (Python/TypeScript, MIT-Lizenz):

**Übernehmbare Konzepte (übernommen):**

- Einheitliches Positionsmodell mit Quelle, Quell-Stichtag (`as_of`), Abrufzeitpunkt und
  `null` statt Schätzung für nicht publizierte Felder — deckt sich mit dem bestehenden
  `HoldingPosition`-/`SnapshotImport`-Modell und wurde als fachliche Bestätigung übernommen.
- Fixture-/replaybasierte netzunabhängige Tests mit real aufgezeichneten Emittentenantworten.
- Explizite, maschinell lesbare Fehlerklassen statt stiller Leere.

**Nicht übernommen, mit Begründung:**

- **Keine HSBC-Abdeckung:** Die Referenz unterstützt iShares, Vanguard, Xtrackers, Amundi,
  SPDR und Invesco — für HSBC existiert dort kein Adapter und kein Formatwissen.
- **Emittenten-Durchprobieren bei der Erkennung:** Die Referenz probiert Emittentenadapter
  nacheinander durch. Das erzeugt unnötige externe Zugriffe und widerspricht der
  projektplangegebenen Lastschonung (nur notwendige Abrufe pro ISIN) sowie der
  Datenwahrheitsanforderung (keine Schätzung der Emittentenzuordnung).
- **Retry-/Stale-Cache-Strategie:** Die Referenz liefert bei Emittentenfehlern ältere Kopien
  mit `stale`-Markierung. Die Fondslupe persistiert dagegen append-only und leitet `stale`
  ausschließlich aus persistenten Fakten ab; ein erneuter Lieferversuch alter Daten als
  „aktuelle" Antwort wäre eine Datenwahrheitsverletzung.
- **ISO-Ländernormalisierung und Assetklassenmapping:** Für HSBC wäre das eine Erfindung,
  weil die Quelle diese Felder nicht beziehungsweise nur als Vollnamen liefert.
- **Technologie:** Python/TypeScript statt .NET — keine Codeübernahme möglich.

**Lizenz-/Nutzungsgrenzen:** MIT-Lizenz wäre grundsätzlich nutzbar; es entsteht dennoch keine
Abhängigkeit, kein Paketbezug und keine Codeübernahme. Die Referenz dient ausschließlich als
fachlicher Vergleichsmaßstab für Modell und Adapterverhalten.
