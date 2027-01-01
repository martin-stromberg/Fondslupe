# Umsetzungsplan — Schritt 7: ISIN-API mit Lazy Loading

## Zielbild

Die bestehenden geschützten ISIN-Endpunkte registrieren eine syntaktisch gültige ISIN weiterhin
idempotent und antworten sofort nicht blockierend. Für eine registrierte ISIN ohne validen Snapshot
entsteht genau ein durable Erstabrufauftrag. Ein einzelner serieller Hintergrund-Worker führt diesen
Auftrag über die bestehende Adapter-SPI, die einzige Egress-Gateway-Stelle und die Pflichtvalidierung
aus. Die API projiziert ausschließlich persistente Fakten als `pending`, `in-progress`, `available`,
`failed`, `unsupported` oder `stale`.

## Verbindliche Entwurfsentscheidungen

1. **Durable-first statt in-memory-first**
   Ein Auftrag wird zuerst transaktional in SQLite erzeugt. Ein in-process Channel ist nur ein
   Wake-up-Hint und niemals Quelle der Wahrheit. Dadurch überlebt der Auftrag Prozessende,
   Host-Neustart und Upgrade.

2. **Datenbankschlüssel als Deduplizierungsgrenze**
   `fund_initial_retrieval_jobs.fund_id` ist `UNIQUE`. `INSERT ... ON CONFLICT(fund_id) DO NOTHING`
   entscheidet die parallele Race. Vorherige Leseprüfungen sind nur Optimierung und niemals die
   Korrektheitsgrenze.

3. **Ein serialisierter Worker**
   Der Hosted Service arbeitet den ältesten `queued`-Job atomar claimend seriell ab. Er erzeugt
   keine Parallelabrufe und keine impliziten Retries terminaler Fehler. Der Produktivstandard ist
   aktiviert; `Fondslupe:InitialRetrieval:Enabled=false` ist eine bewusste Betriebspause.

4. **Bestehende Adaptergrenze wiederverwenden**
   Der Worker ruft `IssuerAdapterRetrievalService.RetrieveOnceAsync` auf. Adaptererkennung,
   Netzabriegelung, Normalisierung, Pflichtvalidierung und append-only-Import bleiben an den in
   Schritt 6 beziehungsweise Schritt 4 geprüften Stellen.

5. **Ehrliche terminale Fehler**
   Adapter- und Validierungsfehler werden als terminaler `failed`-Job mit stabilem Reason-Code
   gespeichert. Folgeanfragen lesen diesen Zustand und starten keine stillschweigende erneute
   Netznutzung.

6. **Restart-Recovery ohne Duplikat**
   Beim Start werden unterbrochene `running`-Jobs auf denselben Datensatz nach `queued` zurückgesetzt
   und fehlende Aufträge vorregistrierter Fonds per Backfill ergänzt. Existiert inzwischen bereits
   ein valider Snapshot, wird der Job ohne erneuten Netzabruf geschlossen.

7. **Kein Startup-Deadlock**
   Recovery und Backfill sind kurze lokale Datenbankübergänge. Vor der ersten potenziell blockierenden
   Adapterausführung gibt der Worker ein `Task.Yield`, damit der Host mit Backlog startet und Anfragen
   bedienen kann.

8. **Keine Datenerfindung**
   `positions` bleibt `null`, solange kein valider Snapshot existiert. Metadaten und Metriken werden
   ausschließlich aus persistierten Snapshot- und Validierungsereignissen kopiert.

## Arbeitspakete

### 1. Persistenz und Auftragsmodell

- Migration `0005-initial-retrieval-jobs` mit Status-CHECK, Zeitstempeln, Versuchszähler,
  kontrolliertem Fehlercode und Adaptername.
- `FundInitialRetrievalJobStore` mit `EnsureJob`, `ClaimNextQueued`, terminalen Übergängen,
  Requeue, Recovery und Upgrade-Backfill.
- SQLite-Datums-/Zustandsleser strikt invariant implementieren.

### 2. Scheduling und Hintergrundverarbeitung

- `IFundInitialRetrievalScheduler` als kleine Fachgrenze.
- Produktivscheduler durable-first plus bounded Wake-up-Hint.
- `InitialFundRetrievalHostedService` mit Startup-Recovery, Backfill, seriellem Claim,
  kontrollierten Outcome-Übergängen und Shutdown-Requeue.
- DI-Verdrahtung in `Program.cs`; Testhosts können den Worker explizit deaktivieren.

### 3. API-Vertrag und Zustandsprojektion

- `FundDataState` um `InProgress` und `Failed` erweitern; Wire-Name `in-progress`.
- Registrierung bleibt idempotent. Nur bei fehlendem Snapshot und fehlendem Job wird lazy geplant.
- Antwortmodelle um Retrieval-Disclosure, Snapshot-Metadaten, Positionen, Emittentenfakten,
  letzten erfolgreichen Abruf und Validierungsmetriken erweitern.
- Inkonsistenzen wie „Job erfolgreich, aber kein Snapshot“ als ehrliches `failed` sichtbar machen.
- Persistenzfehler als `503 FUND_STORE_UNAVAILABLE` statt falschem Fachzustand ausgeben.

### 4. Teststrategie

- End-to-End mit deterministischer Antwortbarriere: erste Antwort `pending`, kontrolliertes
  `in-progress`, Freigabe des Golden-Fixture, anschließend `available`.
- Parallele Anfragen, direkte doppelte Auftragsinserts und Upgrade-/Lazy-Race gegen die UNIQUE-
  Deduplizierung.
- Unsupported-ISIN ohne Netzaufruf, Adapter-Timeout ohne Partialsnapshot, Validierungsfehler mit
  Verwerfungsereignis.
- Reale Prozess-Kill-Proben nach Registrierung und während blockiertem Abruf über
  `Fondslupe.SnapshotCrashProbe`.
- Restart-Backlog mit synchron blockierendem Gateway-Testdouble als Host-Start-Regressionstest.
- Sonderfall „Snapshot importiert, Job noch nicht abgeschlossen“ ohne zweiten Gateway-Aufruf.
- Scope-/Authentifizierungstrennung und Persistenzfehlerverhalten weiter absichern.

### 5. Dokumentation und Projektartefakte

- `docs/help/isin-api-vertrag.md` vollständig auf Lazy Loading umstellen.
- Betriebsschalter `Fondslupe:InitialRetrieval:Enabled` in den Konfigurationsreferenzen ergänzen.
- Release Notes und Projektverfolgung aktualisieren.
- AK 7.7 als externen Restnachweis registrieren, ohne lokale Fixture-Nachweise als Ersatz
  auszugeben.

## Scope-Ausschlüsse

- Keine tägliche Erneuerung, kein Master-Schalter und keine Adapter-Gesundheit; das gehört zu
  Schritt 9.
- Keine automatische GitHub-Issue-Erstellung; das bleibt Schritt 12.
- Keine UI- oder MCP-Datenendpunkte in diesem Schritt.
- Keine administrative ISIN-Sperrverwaltung. Vorbereitend bleibt die Lazy-/Backfill-Menge dennoch ausdrücklich auf den vorhandenen fachlichen `pending`-Supportzustand begrenzt, damit ein späterer gesperrter Nicht-`pending`-Zustand nicht versehentlich Netzabrufe erbt.
- Kein reales Emittentennetz in automatisierten Tests; die reale HSBC-Verifikation bleibt externer
  Testinstanznachweis.
- Keine Abschwächung der Pflichtvalidierung für den Erstimport.

## Offene Punkte zum Planungszeitpunkt

Keine fachlich unbestätigten Produktentscheidungen. Der einzige bewusst offene Nachweis ist die
externe reale Testinstanzprüfung AK 7.7, weil sie Owner-Merge, installierbares Paket und reale
HSBC-Erreichbarkeit voraussetzt.
