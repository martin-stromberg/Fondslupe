# ISIN-API-Vertrag (Vertragsmeilenstein ohne echte Emittentenabrufe)

## Einordnung und wichtige Einschränkung

Diese Zwischenversion stellt den maschinellen HTTP-Vertrag für Konsumenten bereit, ist aber
**noch keine fachlich nutzbare Holdings-Datenquelle**. Eine neu angefragte, syntaktisch gültige
ISIN wird als gewünscht registriert. Es wird in diesem Milestone ausdrücklich **kein** Emittentenabruf,
kein Adapter-Lazy-Loading und kein Hintergrund-Erstabruf ausgelöst.

`pending` bedeutet hier deshalb präzise: **registriert, aber noch ohne Abrufpipeline**. Es werden
keine Positionen, Stichtage, Quellen oder ein `available`-Zustand erfunden. Spätere Adapter- und
Lazy-Loading-Schritte dürfen denselben Vertrag mit echten Zustandsübergängen füllen, ohne die hier
beschriebenen Grundfelder und Fehlerbedeutungen inkompatibel zu verändern.

## Authentifizierung und Scope

Beide Endpunkte verwenden die einheitliche maschinelle Client-Sicherheit der Fondslupe:

```text
Authorization: Bearer <token>
```

Erforderlicher Scope: `data:read`.

Ein Client ohne diesen Scope, mit widerrufenem Token oder mit gesperrtem/gelöschtem Clientstatus wird
einheitlich abgelehnt. Die Entscheidungen werden wie bei den übrigen maschinellen Endpunkten auditiert;
Token-Klartext wird nicht protokolliert.

## Endpunkte

| Methode und Pfad | Bedeutung |
|---|---|
| `GET /api/funds/{isin}/status` | Liefert den Registrierungs- und Datenwahrheitszustand sowie gegebenenfalls Metadaten des letzten validen Snapshots. |
| `GET /api/funds/{isin}/holdings` | Liefert denselben Zustand und — nur wenn tatsächlich ein valider Snapshot existiert — dessen persistente Positionsdaten. |

Die ISIN im Pfad wird case-insensitiv interpretiert und in der Antwort kanonisch großgeschrieben.
Syntaktisch wird das Zwölf-Zeichen-Format und die Luhn-Prüfziffer geprüft. Erfolgreiche Zustands- und
Positionsantworten werden mit `Cache-Control: no-store` ausgeliefert, damit spätere echte Zustandsübergänge
nicht durch zwischengespeicherte `pending`- oder Bestandsantworten verdeckt werden.

## Erfolgreiche `pending`-Antwort ohne Datenbestand

`GET /api/funds/IE00B4X9L533/status` kann in dieser Zwischenversion folgende Form haben:

```json
{
  "isin": "IE00B4X9L533",
  "state": "pending",
  "reasonCode": "registered-no-retrieval-pipeline",
  "message": "The ISIN is registered as desired. No issuer retrieval pipeline has run in this contract milestone, so no holdings data exists yet.",
  "registered": true,
  "evaluatedAtUtc": "2026-12-31T12:00:00+00:00",
  "retrieval": {
    "issuerRequestTriggered": false,
    "backgroundJobQueued": false,
    "mode": "disabled-no-retrieval-pipeline",
    "message": "The ISIN is registered, but this contract milestone does not trigger issuer retrieval or background work."
  },
  "holdingsAvailable": false,
  "latestSnapshot": null
}
```

`GET /api/funds/IE00B4X9L533/holdings` unterscheidet sich im Datenblock:

```json
{
  "isin": "IE00B4X9L533",
  "state": "pending",
  "reasonCode": "registered-no-retrieval-pipeline",
  "message": "The ISIN is registered as desired. No issuer retrieval pipeline has run in this contract milestone, so no holdings data exists yet.",
  "registered": true,
  "evaluatedAtUtc": "2026-12-31T12:00:00+00:00",
  "retrieval": {
    "issuerRequestTriggered": false,
    "backgroundJobQueued": false,
    "mode": "disabled-no-retrieval-pipeline",
    "message": "The ISIN is registered, but this contract milestone does not trigger issuer retrieval or background work."
  },
  "holdingsAvailable": false,
  "snapshot": null,
  "positions": null
}
```

### Bedeutung von `positions: null`

`positions: null` bedeutet ausdrücklich **kein Datenbestand vorhanden**. Es bedeutet niemals ein leeres
Portfolio. Ein leerer Positionsbestand ist nach den Validierungsregeln ohnehin kein gültiger Snapshot.
Erst wenn ein realer validierter Snapshot existiert, ist `positions` ein Array mit den gespeicherten
Positionszeilen.

## Grundfelder des Vertrags

| Feld | Bedeutung |
|---|---|
| `isin` | Kanonische Großschreibung der angefragten ISIN. |
| `state` | Persistenter Datenwahrheitszustand: `pending`, `available`, `stale` oder `unsupported`. In dieser Zwischenversion entsteht durch die API selbst nur `pending`. |
| `reasonCode` | Stabile maschinelle Begründung. Für den leeren Vertragsmeilenstein `registered-no-retrieval-pipeline`. |
| `message` | Nicht geheime Erklärung für Betreiber oder Integratoren; nicht als stabiler Maschinenwert verwenden. |
| `registered` | `true`, nachdem die syntaktisch gültige ISIN als gewünscht registriert wurde. |
| `evaluatedAtUtc` | UTC-Zeitpunkt der Auswertung persistenter Fakten. |
| `retrieval.issuerRequestTriggered` | In dieser Zwischenversion immer `false`. |
| `retrieval.backgroundJobQueued` | In dieser Zwischenversion immer `false`. |
| `retrieval.mode` | In dieser Zwischenversion `disabled-no-retrieval-pipeline`. |
| `holdingsAvailable` | Boolesche, zustandsunabhängige Auskunft, ob ein valider persistenter Holdings-Snapshot existiert. Bei dieser Zwischenversion ohne Datenbestand `false`. |
| `latestSnapshot` / `snapshot` | Metadaten eines real persistierten validen Snapshots oder `null`. |
| `positions` | Nur im Holdings-Endpunkt: reale persistente Positionsdaten oder `null`. |

Die unterschiedlichen Namen `latestSnapshot` im Status-Endpunkt und `snapshot` im Holdings-Endpunkt sind
Teil des Vertrags: Der Status beschreibt den jeweils letzten Stand; der Holdings-Endpunkt beschreibt den
Snapshot, dessen Positionen im selben Dokument enthalten wären.

## Fehler- und Unterscheidungssemantik

| Situation | HTTP | Maschinell lesbares Merkmal | Fachliche Wirkung |
|---|---:|---|---|
| fehlendes/unbekanntes/rotiertes Token oder gesperrter Client | 401 | bestehender Sicherheits-`error` der Client-Pipeline | keine Registrierung, Audit |
| authentischer Client ohne `data:read` oder nicht erlaubte IP | 403 | bestehender Sicherheits-`error` der Client-Pipeline | keine Registrierung, Audit |
| syntaktisch ungültige ISIN oder falsche Prüfziffer | 400 | `error = "INVALID_ISIN"` | keine Registrierung, keine Folgeverarbeitung |
| gültige ISIN, noch kein valider Snapshot | 200 | `state = "pending"`, `reasonCode = "registered-no-retrieval-pipeline"`, `holdingsAvailable = false`, `positions = null` beziehungsweise `latestSnapshot = null` | ISIN persistent registriert, kein Abruf angestoßen |
| persistente Datenhaltung kann die Operation nicht abschließen | 503 | `error = "FUND_STORE_UNAVAILABLE"` und kein `state`-Feld | kein vorgetäuschter Fachzustand |

Ein `400 INVALID_ISIN` ist damit eindeutig von einem berechtigt registrierten `200 pending` und von
Authentifizierungs-/Autorisierungsfehlern unterscheidbar.

## Wiederholung, Parallelität und Neustart

Die Registrierung erfolgt in der bestehenden SQLite-Fondstabelle mit eindeutiger, case-insensitiver ISIN.
Wiederholte oder parallel eintreffende Anfragen erzeugen keine Duplikate und keine unterschiedlichen
Zustandsantworten. Die Registrierung überlebt den Prozessneustart, weil sie ausschließlich in der
persistenten Betriebsdatenhaltung liegt. Hängende Hintergrundaufträge können in dieser Zwischenversion
nicht entstehen, weil keine solchen Aufträge erzeugt werden.

## Reale Snapshots als nicht erfundene Daten

In dieser Version besitzt die öffentliche API selbst keinen Weg, echte Emittentendaten zu erzeugen. Wenn
durch den internen validierten Kern dennoch bereits ein gültiger Snapshot existiert (beispielsweise in
später integrierten Importpfaden oder kontrollierten Testständen), gibt die API ausschließlich dessen
persistente Werte aus: Quell-Stichtag, Abruf- und Importzeitpunkt, Quelle, Deckungsprofil und Positionen.
Sie ergänzt keine fehlenden optionalen Positionsfelder und erzeugt keine Schätzwerte.

## Grenzen und spätere kompatible Erweiterung

Nicht Teil dieses Vertragsmeilensteins sind:

- echte Emittenten-Erkennung und Adapter,
- asynchroner Erstabruf/Lazy Loading,
- ein durch Emittentenerkennung entstandener echter `unsupported`-Endzustand,
- automatische GitHub-Issue-Erstellung,
- Datenanalyse-, Historie- oder Änderungsendpunkte.

Spätere Schritte dürfen zusätzliche Felder ergänzen und echte Übergänge zu `available`, `stale` oder
`unsupported` liefern. Sie dürfen aber die Bedeutung von `INVALID_ISIN`, der Sicherheitsfehler, `pending`
ohne Positionsdaten, `positions = null` als „kein Datenbestand“ und der Retrieval-Offenlegung nicht
inkompatibel verändern.
