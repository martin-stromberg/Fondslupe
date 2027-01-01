# Anforderung — Schritt 5: ISIN-API-Vertrag ohne echte Emittentenabrufe

## Typ

Feature-Wunsch im Projekt „Fondslupe — ISIN-zentrierter Holdings-Webservice“.

## Ausgangslage

Schritte 1–4 sind integriert: installierbares Grundgerüst, SQLite-Persistenz und Update-Orchestrierung, einheitliche maschinelle Client-Sicherheit mit `flup_`-Tokens und Scopes sowie der Snapshot-/Validierungskern mit append-only-Historie. Es existiert noch keine öffentliche ISIN-API und noch kein Emittentenadapter.

## Ziel

Die geschützten HTTP-Endpunkte

- `GET /api/funds/{isin}/holdings`
- `GET /api/funds/{isin}/status`

werden als stabiler maschineller Vertragsmeilenstein bereitgestellt. Eine syntaktisch gültige, unbekannte ISIN wird persistent als gewünscht registriert und antwortet nicht blockierend mit `pending`. Dieser Milestone stößt ausdrücklich keinen Emittentenabruf, kein Adapter-Lazy-Loading und keinen Hintergrund-Erstabruf an und darf niemals Positionen, Datenstände oder `available` vortäuschen.

## Verbindliche Akzeptanzkriterien

| ID | Akzeptanzkriterium | Verifikation |
|---|---|---|
| 5.1 | Eine unbekannte, syntaktisch gültige ISIN wird bei erster Anfrage genau einmal persistent als gewünscht registriert und erhält unmittelbar eine nicht blockierende `pending`-Antwort ohne Positionsdaten. | lokal |
| 5.2 | Wiederholte und parallel eintreffende Anfragen derselben ISIN erzeugen weder doppelte Registrierungen noch widersprüchliche Zustände. | lokal |
| 5.3 | Der Vertragsmeilenstein löst nachweislich keinen Emittenten-Netzabruf und keinen Hintergrund-Erstabruf aus; ein zählendes Egress-/Hintergrund-Testdouble bleibt bei allen API-Aufrufen ohne Aufruf. | lokal |
| 5.4 | Weder `holdings` noch `status` erfinden Positionen, Stichtage, Quellen oder `available`; maschinell lesbare Felder machen den fehlenden Datenbestand und den vorläufigen Vertragszustand eindeutig erkennbar. | lokal |
| 5.5 | Ein Client mit `data:read` kann beide Endpunkte aufrufen; ein Client ohne Scope, mit widerrufenem Token oder gesperrtem Clientstatus wird einheitlich abgelehnt und auditiert. | lokal |
| 5.6 | Registrierte ISIN und ihr `pending`-Zustand überleben einen Prozessneustart unverändert; es entstehen keine hängenden Hintergrundaufträge, weil dieser Milestone keine solchen Aufträge erzeugt. | lokal |
| 5.7 | Ungültige ISIN-Formen werden ohne Registrierung und ohne Emittentenfolgeverarbeitung kontrolliert abgelehnt; die Antwort unterscheidet Validierungsfehler eindeutig von fachlichem `pending`. | lokal |
| 5.8 | Der für Konsumenten dokumentierte Vertrag benennt ausdrücklich, dass diese Zwischenversion noch keine echten Bestände liefert und dass `pending` hier „registriert, aber noch ohne Abrufpipeline“ bedeutet; spätere echte Lazy-/Adapterzustände dürfen den Vertrag nicht unkompatibel brechen. | lokal |
| 5.9 | Auf der Testinstanz kann ein berechtigter Testclient die Registrierungs- und Wiederholungsabfrage ohne Emittentennetzzugriff nachvollziehen. | externe Verifikation |

## Bewusste Ausschlüsse

- kein echter Emittentenabruf und keine Emittenten-Erkennung,
- kein Adapter-Lazy-Loading und kein Hintergrundauftrag,
- keine automatische GitHub-Issue-Erstellung,
- kein behaupteter echter `unsupported`-Endzustand durch Emittentenerkennung,
- keine fachlich nutzbare Holdings-Datenquelle in dieser Zwischenversion.
