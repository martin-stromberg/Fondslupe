# Code-Review — Schritt 7: ISIN-API mit Lazy Loading

## Prüfumfang

Geprüft wurden der endgültige Diff, die SQLite-Migration, die durable Job-Zustandsmaschine,
Scheduling-/Worker-Verhalten, API-Zustandsprojektion, Testdoubles, Prozessabbruch-Proben,
Dokumentationskonsistenz und Einhaltung der Repository-Strukturregeln. Der Review war bewusst
integritätsorientiert: Er suchte nach Wegen, wie die API Daten erfinden, Netzlast vervielfachen,
Aufträge verlieren oder einen inerten Zustand behaupten könnte.

## Geprüfte Integritätsrandfälle

| Randfall | Bewertung |
|---|---|
| Zwei parallele Erstanfragen derselben ISIN | Die Registrierung bleibt idempotent; die Auftragsdeduplizierung liegt an `UNIQUE(fund_id)` und `ON CONFLICT`, nicht an einer racy Vorabprüfung. |
| Gleichzeitiger Upgrade-Backfill und Lazy-Aufruf | Beide Pfade benutzen dieselbe Unique-Grenze. Es entsteht höchstens ein Job. |
| Upgrade-Backfill und spätere administrative Sperrzustände | Der Backfill ist positiv auf `pending` begrenzt statt nur `unsupported` auszunehmen; künftige nicht-pending Sperrzustände erben dadurch keine unbeabsichtigte Netznutzung. |
| Prozessende im Zustand `running` | Startup-Recovery setzt denselben Datensatz auf `queued`; es wird keine zweite Jobzeile angelegt. |
| Prozessende nach Snapshot-Import, aber vor Jobabschluss | Vor einem Netzabruf prüft der Worker erneut auf einen validen Snapshot und schließt den Job ohne zweiten Emittentenkontakt. |
| Adapter-Timeout/Adapterfehler | Der Job wird terminal `failed`; es entsteht kein Partialsnapshot und keine implizite Retry-Schleife. |
| Validierungsverwerfung | Der Import ist atomar; die API meldet `failed` mit stabilem Validierungs-Reason-Code. |
| Unsupported-ISIN | Erkennung erfolgt ohne Gateway-Aufruf; Zustand und Job sind terminal `unsupported`. |
| Terminaler Job und viele Folgeanfragen | Folgeanfragen lesen nur persistente Fakten und lösen keine erneute Netznutzung aus. |
| Persistenzfehler | Endpunkte antworten kontrolliert 503/`FUND_STORE_UNAVAILABLE` statt falschem `pending`. |
| Host-Start mit Backlog | Recovery/Backfill sind lokale DB-Übergänge; das erste `Task.Yield` verhindert eine Startup-Blockade durch den synchron gebundenen Gateway-Pfad. |
| Betriebspause bei unterbrochenem Job | `Enabled=false` pausiert nur Emittentenausführung; netzfreie Recovery/Backfill-Fakten bleiben aktiv, sodass kein verwaistes `running` falsch als `in-progress` weiterläuft. |

## Architektur- und Sicherheitsbewertung

1. **Keine Parallelpipeline:** Der Worker nutzt `IssuerAdapterRetrievalService`; Adapter bauen weiterhin
   keine eigenen Netzverbindungen. Dadurch bleibt die Schritt-6-Egress-Garantie erhalten.
2. **Lastschonung:** Ein einzelner serieller Worker und genau ein Initialjob je Fonds verhindern
   clientgetriebene Massenabfragen. Es gibt keine Hintergrundschleife über alle Fonds und keinen
   Fondslisten-Scan.
3. **Authentifizierung vor Wirkung:** Scope-, Token- und Clientstatusprüfung laufen vor ISIN-
   Registrierung und Auftragsplanung. Unberechtigte Anfragen haben keine Datenbank- oder Netzwirkung.
4. **Append-only-Datenkern unverändert:** Jobzeilen sind bewusst mutable Betriebssteuerung, während
   Fachsnapshots und Validierungsereignisse append-only bleiben. Diese Trennung ist sauber.
5. **Ehrliche Nullsemantik:** `positions=null` bedeutet weiterhin „kein Datenbestand“, niemals ein
   leeres Portfolio. Metadaten werden nur mit validem Snapshot geliefert.
6. **Keine Secret- oder Infrastrukturlecks:** Die geprüften committed Artefakte enthalten keine
   lokalen Pfade, Hostnamen, IP-Adressen oder Tokens.

## Befunde aus dem Review und deren Auflösung

Die im Selbstreview (`review.md`) nummerierten Befunde wurden im Code endgültig korrigiert:

- zuverlässige Worker-Konfiguration im Testhost,
- deterministische Zustandsflanken statt Sleep-/Race-Tests,
- realer Prozess-Kill statt nur SQL-simulierter Recovery,
- sauberes `dotnet format`,
- kein Host-Startup-Hänger bei synchron gebundenem Gateway,
- kein vermeidbarer Zweitabruf im Import/Jobabschluss-Crash-Fenster,
- Vertragsdokumentation nicht mehr auf dem inerten Schritt-5-Stand.

Zusätzlich wurde der externe Restnachweis AK 7.7 in `pending-verification.md` präzisiert: Ein
kontrollierter `failed`-Zustand ist ehrlich, aber keine Erfüllung des geforderten realen Übergangs
`pending` → `available`.

## Verbleibende bewusste Grenzen

- Der Scheduler ist prozessintern serialisiert. Die vorgesehene Betriebsform ist eine einzelne aktive
  Anwendungsinstanz je Installation; die SQLite-Unique-Grenze verhindert zwar Dubletten, ist aber kein
  verteilter Mehrinstanzen-Scheduler.
- Terminaler `failed` hat bewusst noch kein automatisches Retry. Der Tageslauf-/Betriebsansatz gehört
  zu Schritt 9 und darf hier keine Massen- oder Endlosschleife erzeugen.
- AK 7.7 bleibt extern und kann erst nach Owner-Merge/Paketverfügbarkeit real geprüft werden.

## Ergebnis

Keine offenen bekannten Code- oder Integritätsdefekte. Die Implementierung folgt den vereinbarten
Strukturregeln, hält die Netzunabhängigkeit automatisierter Tests ein und macht keine unbewiesenen
Live-Claims.
