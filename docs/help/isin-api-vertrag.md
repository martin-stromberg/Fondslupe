# ISIN-API-Vertrag mit Lazy Loading

## Einordnung

Die maschinelle ISIN-API stellt den fachlichen Wahrheitszustand von Fonds-Holdings bereit.
Eine bislang unbekannte, syntaktisch gültige und prüfziffernkorrekte ISIN wird persistent als
gewünscht registriert. Wenn noch kein valider Snapshot existiert, erzeugt dieselbe Anfrage genau
einen dauerhaft deduplizierten Hintergrund-Erstabruf und antwortet sofort nicht blockierend.
Der HTTP-Aufruf wartet niemals auf den Emittentenabruf.

Der Erstabruf läuft seriell im Hintergrund über die Adapter-Pipeline und die einzige kontrollierte
Emittenten-Egress-Stelle. Es werden keine Positionen, Stichtage, Quellen oder Validierungsergebnisse
erfunden. Solange kein validierter Snapshot persistent ist, bleiben die Datenblöcke ausdrücklich leer
(`null`), und der Zustand beschreibt den echten Verarbeitungsstand.

## Authentifizierung und Scope

Beide Endpunkte verwenden die einheitliche maschinelle Client-Sicherheit der Fondslupe:

```text
Authorization: Bearer <token>
```

Erforderlicher Scope: `data:read`.

Ein Client ohne diesen Scope, mit widerrufenem Token oder mit gesperrtem/gelöschtem Clientstatus wird
einheitlich abgelehnt. Die Entscheidungen werden wie bei den übrigen maschinellen Endpunkten auditiert;
Token-Klartext wird nicht protokolliert. Authentifizierung und Autorisierung laufen vor jeder
Registrierung oder Auftragsauslösung.

## Endpunkte

| Methode und Pfad | Bedeutung |
|---|---|
| `GET /api/funds/{isin}/status` | Liefert Registrierung, ehrlichen Datenwahrheitszustand, Abrufstatus sowie Metadaten des letzten validen Snapshots. |
| `GET /api/funds/{isin}/holdings` | Liefert denselben Zustand und — nur wenn tatsächlich ein valider Snapshot existiert — dessen persistente Positionsdaten. |

Die ISIN im Pfad wird case-insensitiv interpretiert und in der Antwort kanonisch großgeschrieben.
Syntaktisch werden Zwölf-Zeichen-Format und Luhn-Prüfziffer geprüft. Erfolgreiche Zustands- und
Positionsantworten werden mit `Cache-Control: no-store` ausgeliefert, damit Zustandsübergänge nicht
durch zwischengespeicherte Antworten verdeckt werden.

## Zustandsübergang einer unbekannten unterstützten ISIN

Die erste Anfrage einer unbekannten unterstützten ISIN ist bewusst nicht blockierend und kann folgende
Form haben:

```json
{
  "isin": "IE00B4X9L533",
  "state": "pending",
  "reasonCode": "initial-retrieval-queued",
  "message": "The ISIN is registered as desired and its durable initial-retrieval job is queued.",
  "registered": true,
  "evaluatedAtUtc": "2026-12-31T12:00:00+00:00",
  "retrieval": {
    "issuerRequestTriggered": false,
    "backgroundJobQueued": true,
    "mode": "lazy-initial-retrieval",
    "message": "A durable initial-retrieval job is queued; the HTTP request did not wait for issuer retrieval.",
    "nextRetryAtUtc": null,
    "attempts": 0,
    "lastErrorCode": null
  },
  "holdingsAvailable": false,
  "latestSnapshot": null,
  "issuerKey": null,
  "issuerDisplayName": null,
  "lastSuccessfulRetrievalAtUtc": null,
  "validationMetrics": null
}
```

Während derselbe dauerhafte Auftrag ausgeführt wird, lautet der Zustand `in-progress` mit
`reasonCode = "initial-retrieval-in-progress"`. Nach erfolgreicher Validierung und Persistenz lautet
er `available` mit `reasonCode = "valid-snapshot-fresh"`. Erst dann enthalten `latestSnapshot`
beziehungsweise `snapshot` und `positions` echte persistente Daten.

Eine erfolgreiche Holdings-Antwort enthält insbesondere:

```json
{
  "isin": "IE00B4X9L533",
  "state": "available",
  "reasonCode": "valid-snapshot-fresh",
  "registered": true,
  "holdingsAvailable": true,
  "snapshot": {
    "snapshotId": 1,
    "issuerReferenceDate": "2026-12-30",
    "retrievedAtUtc": "2026-12-31T12:00:01+00:00",
    "importedAtUtc": "2026-12-31T12:00:01+00:00",
    "sourceKey": "hsbc",
    "sourceUrl": "https://…",
    "coverageKind": "full",
    "coverageProfile": "full",
    "contentHash": "…",
    "positionCount": 1290,
    "validationMetrics": {
      "coverageKind": "full",
      "coverageProfile": "full",
      "positionCount": 1290,
      "weightSumPercent": 100.0,
      "referenceDateAgeDays": 1,
      "baselineSnapshotId": null,
      "baselinePositionCount": null,
      "rowCountDeviationPercent": null
    }
  },
  "positions": [
    {
      "positionIndex": 1,
      "isin": "…",
      "name": "…",
      "ticker": null,
      "weightPercent": 1.23,
      "country": "…",
      "sector": null,
      "currency": "USD",
      "assetClass": null
    }
  ],
  "issuerKey": "hsbc",
  "issuerDisplayName": "HSBC Asset Management",
  "lastSuccessfulRetrievalAtUtc": "2026-12-31T12:00:01+00:00",
  "validationMetrics": {
    "coverageKind": "full",
    "coverageProfile": "full",
    "positionCount": 1290,
    "weightSumPercent": 100.0,
    "referenceDateAgeDays": 1,
    "baselineSnapshotId": null,
    "baselinePositionCount": null,
    "rowCountDeviationPercent": null
  }
}
```

Die konkreten Zahlen sind Beispielwerte. Maßgeblich ist: `issuerReferenceDate` ist der vom Emittenten
gelieferte Stichtag, `retrievedAtUtc` der tatsächliche Abrufzeitpunkt, `sourceKey`/`sourceUrl` die
persistierte Quelle und `validationMetrics` die Maschinendaten des akzeptierten Validierungsereignisses.
Vom Emittenten nicht gelieferte optionale Positionsfelder bleiben `null` und werden nicht ergänzt.

## Zustände und Reason-Codes

| `state` | Typische Reason-Codes | Bedeutung |
|---|---|---|
| `pending` | `initial-retrieval-queued`, selten `registered-no-initial-retrieval-job` | Kein valider Snapshot; ein dauerhafter Erstabruf ist eingereiht beziehungsweise in einem inkonsistenten Altzustand noch nicht vorhanden. |
| `in-progress` | `initial-retrieval-in-progress` | Derselbe dauerhafte Erstabruf wird aktiv ausgeführt; der HTTP-Aufruf wartet nicht auf ihn. |
| `available` | `valid-snapshot-fresh` | Ein validierter Snapshot existiert innerhalb des Frischefensters. |
| `stale` | `valid-snapshot-stale` | Ein validierter Snapshot existiert noch, aber das Frischefenster ist abgelaufen. Bestandsdaten bleiben als solche erkennbar und werden nicht gelöscht. |
| `failed` | `initial-retrieval-failed:<code>`, `initial-retrieval-inconsistent-missing-snapshot` | Der kontrollierte Erstabruf oder die Pflichtvalidierung ist fehlgeschlagen, oder Erfolg und Datenbestand widersprechen sich. Es werden keine Daten erfunden. |
| `unsupported` | `unsupported:no-adapter-for-issuer` oder `unsupported` | Emittent/Fonds wird von keinem Adapter ausdrücklich unterstützt beziehungsweise wurde persistent als nicht unterstützt markiert. |

Adapter- und Validierungscodes hinter `initial-retrieval-failed:` sind die stabilen kontrollierten
Codes der Pipeline, zum Beispiel `egress-timeout`, `invalid-format`, `changed-columns` oder
`reference-date-too-old`. Ein kontrollierter Fehler erzeugt keinen impliziten Dauerretry pro GET.
Stattdessen plant dieselbe persistente Auftragszeile höchstens 40 aufeinanderfolgende Versuche mit
exponentiellem Backoff von einer Stunde bis höchstens einem Tag erneut. Nach Erschöpfung lautet der
Reason-Code `initial-retrieval-failed:retry-attempts-exhausted`.

## Grundfelder des Vertrags

| Feld | Bedeutung |
|---|---|
| `isin` | Kanonische Großschreibung der angefragten ISIN. |
| `state` | Maschineller Wahrheitszustand gemäß Tabelle oben. |
| `reasonCode` | Stabile maschinelle Begründung des aktuellen Zustands. |
| `message` | Nicht geheime Erklärung für Betreiber oder Integratoren; nicht als stabiler Maschinenwert verwenden. |
| `registered` | `true`, nachdem die syntaktisch gültige ISIN persistent als gewünscht registriert wurde. |
| `evaluatedAtUtc` | UTC-Zeitpunkt der Auswertung persistenter Fakten. |
| `retrieval.issuerRequestTriggered` | `true` erst, wenn die dauerhafte Ausführung begonnen oder abgeschlossen wurde; bei einem neu eingereihten Auftrag ohne Attempt `false`. Ein erneut eingereihter Retry/Recovery-Auftrag bleibt `true`, weil bereits ein Versuch durable begonnen hatte. Für `unsupported` ohne möglichen Emittentenabruf ebenfalls `false`. |
| `retrieval.backgroundJobQueued` | `true`, solange der dauerhafte Auftrag eingereiht oder aktiv ist. |
| `retrieval.mode` | Stabil `lazy-initial-retrieval`. |
| `retrieval.nextRetryAtUtc` | Geplanter frühester UTC-Zeitpunkt des nächsten automatischen Wiederanlaufs oder einer verzögerten Crash-Recovery; `null`, wenn die Ausführung sofort fällig ist oder kein Wiederanlauf geplant ist. Wiederholte GET-Anfragen verändern diesen Zeitpunkt nicht. |
| `retrieval.attempts` | Anzahl durable gestarteter Ausführungsversuche derselben einen Auftragszeile, einschließlich unterbrochener Versuche. |
| `retrieval.lastErrorCode` | Letzter stabiler kontrollierter Fehler- oder Unterbrechungscode, damit ein erneut eingereihter Versuch nicht als unverbrauchter Erstversuch wirkt. |
| `holdingsAvailable` | `true` genau dann, wenn ein valider persistenter Holdings-Snapshot existiert; unabhängig davon, ob er frisch oder stale ist. |
| `latestSnapshot` / `snapshot` | Metadaten eines real persistierten validen Snapshots oder `null`. |
| `positions` | Nur im Holdings-Endpunkt: reale persistente Positionsdaten oder `null`. |
| `issuerKey`, `issuerDisplayName` | Persistente Emittentenfakten, sobald Erkennung/Import sie belegt hat; sonst `null`. |
| `lastSuccessfulRetrievalAtUtc` | Zeitpunkt des letzten akzeptierten Validierungs-/Abrufabschlusses, wenn vorhanden. |
| `validationMetrics` | Validierungsmetriken des letzten validen Snapshots oder `null`. |

Die unterschiedlichen Namen `latestSnapshot` im Status-Endpunkt und `snapshot` im Holdings-Endpunkt
sind Teil des Vertrags: Der Status beschreibt den jeweils letzten Stand; der Holdings-Endpunkt
beschreibt den Snapshot, dessen Positionen im selben Dokument enthalten sind.

### Bedeutung von `positions: null`

`positions: null` bedeutet ausdrücklich **kein Datenbestand vorhanden**. Es bedeutet niemals ein leeres
Portfolio. Ein leerer Positionsbestand ist nach den Validierungsregeln kein gültiger Snapshot. Erst wenn
ein realer validierter Snapshot existiert, ist `positions` ein Array mit den gespeicherten Positionszeilen.

## Fehler- und Unterscheidungssemantik

| Situation | HTTP | Maschinell lesbares Merkmal | Fachliche Wirkung |
|---|---:|---|---|
| fehlendes/unbekanntes/rotiertes Token oder gesperrter Client | 401 | bestehender Sicherheits-`error` der Client-Pipeline | keine Registrierung, kein Abrufauftrag, Audit |
| authentischer Client ohne `data:read` oder nicht erlaubte IP | 403 | bestehender Sicherheits-`error` der Client-Pipeline | keine Registrierung, kein Abrufauftrag, Audit |
| syntaktisch ungültige ISIN oder falsche Prüfziffer | 400 | `error = "INVALID_ISIN"` | keine Registrierung, kein Abrufauftrag |
| gültige unbekannte ISIN mit bearbeitbarem Emittenten | 200 | zuerst `state = "pending"`, `reasonCode = "initial-retrieval-queued"` | genau ein dauerhafter Erstabruf, HTTP nicht blockierend |
| gültige ISIN ohne unterstützenden Adapter | 200 | konvergiert zu `state = "unsupported"` | kein Netzabruf, stabiler Endzustand |
| kontrollierter Adapter-/Validierungsfehler | 200 | `state = "failed"` mit `retrieval.nextRetryAtUtc` | kein Partialbestand, keine erfundenen Positionen, kein GET-getriebener Retry; später höchstens täglich plateauierter kontrollierter Wiederanlauf |
| persistente Datenhaltung kann die Operation nicht abschließen | 503 | `error = "FUND_STORE_UNAVAILABLE"` und kein `state`-Feld | kein vorgetäuschter Fachzustand |

Ein `400 INVALID_ISIN` ist damit eindeutig von einem berechtigt registrierten `200 pending` und von
Authentifizierungs-/Autorisierungsfehlern unterscheidbar.

## Wiederholung, Parallelität, Neustart und Upgrade

Die Registrierung erfolgt in der bestehenden SQLite-Fondstabelle mit eindeutiger, case-insensitiver
ISIN. Der Erstabruf besitzt zusätzlich eine dauerhafte Auftragszeile mit eindeutigem `fund_id`.
Wiederholte oder parallele Anfragen erzeugen daher weder doppelte Registrierungen noch mehrere
Erstabrufaufträge. Auch ein gleichzeitiger Upgrade-Backfill nutzt dieselbe Datenbank-Unique-Grenze.

Bei einem Prozessneustart werden unterbrochene `running`-Aufträge nicht als verloren oder als neue
Aufträge behandelt. Hat die Pflichtvalidierung vor dem Abbruch bereits eine Verwerfung persistent
abgelegt, übernimmt die Recovery diesen Endzustand ohne zweiten Emittentenabruf. Andernfalls wird
dieselbe persistente Auftragszeile wieder `queued`; wiederholte Crash-Neustarts werden mit Backoff
gebremst und nach fünf unterbrochenen Versuchen mit `crash-recovery-attempts-exhausted` beendet. Bereits vor diesem Milestone registrierte, datenlose Fonds im abrufoffenen `pending`-Supportzustand
erhalten beim Start genau einen solchen Backfill-Auftrag, sofern sie keinen validen Snapshot besitzen.
Nicht unterstützte Fonds/Emittenten und künftige administrative Nicht-`pending`-Zustände werden nicht
eingeordnet; dadurch erbt eine spätere ISIN-Sperrverwaltung keine unbeabsichtigte Emittenten-Netznutzung.

Der Hintergrund-Worker führt Aufträge bewusst seriell aus. Dadurch entstehen keine parallelen
Massenabfragen beim Emittenten; die Serialisierung der einzigen Egress-Stelle bleibt eine zusätzliche
harte Grenze.
