# Usability-Review — Schritt 5

## unbewiesen

- Dieses Review wurde im selben Entwicklungslauf erstellt und ist keine unabhängige Modell-Instanz.
- Der Schritt enthält keine grafische Oberfläche. Geprüft wurde daher die tatsächlich neue Schnittstelle: maschineller HTTP-Vertrag, Fehlerverhalten und öffentliche Konsumentendokumentation.
- Die reale Nutzung durch einen provisionierten Testclient auf der Testinstanz bleibt externer Restnachweis AK 5.9.

## kaputt

Keine bekannten kaputten Bedien- oder Integrationsabläufe im Endstand.

## unbekannt

Keine offenen Usability-Fragen für diesen Vertragsmeilenstein.

## Ergebnis

**Status:** Bestanden für den vorgesehenen maschinellen Integrationskontext; reale Testinstanzbedienung bleibt extern offen.

## Geprüfte Integrationswege

| Weg | Erwartete Erfahrung | Ergebnis |
|-----|---------------------|----------|
| Status lesen | Ein Client mit `data:read` erhält sofort eine kleine JSON-Antwort mit stabilem `state`, `reasonCode`, Registrierungs- und Retrieval-Offenlegung. | Bestanden im realen HTTP-/SQLite-Host. |
| Holdings lesen | Derselbe Zustand wird wiederverwendet; Positionsdaten existieren nur, wenn ein realer Snapshot existiert. | Bestanden. |
| Neue ISIN anfragen | Der Konsument muss keine separate Registrierungsoperation kennen. Die erste Anfrage registriert idempotent und antwortet nicht blockierend. | Bestanden; projektplangegebene GET-Nebenwirkung ist dokumentiert. |
| Wiederholte/parallele Anfragen | Der Konsument braucht keine clientseitige Dedupe-Logik für die Registrierung. | Bestanden; keine Duplikate und konsistente Zustände. |
| Aktualität der Zustandsantwort | Erfolgreiche Antworten werden nicht als wiederverwendbaren Cache-Bestand ausgewiesen. | Bestanden; `Cache-Control: no-store` ist gesetzt und dokumentiert. |
| Kleinschreibung | Die Antwort normalisiert auf die kanonische Großschreibung und erzeugt keine zweite Registrierung. | Bestanden. |
| Ungültige ISIN | Der Konsument kann Syntax-/Prüfzifferfehler eindeutig von fachlichem `pending` unterscheiden: `400 INVALID_ISIN` statt `200`. | Bestanden. |
| Fehlende Berechtigung | Bestehende Client-Security-Fehler bleiben unverändert; es entsteht kein zweites Sicherheitsmodell. | Bestanden für fehlendes Token, Scope, IP-Regel und Widerruf. |
| Persistenzstörung | Der Konsument erhält `503 FUND_STORE_UNAVAILABLE` ohne `state`, statt ein falsches `pending` als fachlichen Zustand zu verarbeiten. | Bestanden. |
| Vertrag verstehen | `docs/help/isin-api-vertrag.md` erklärt zentral, dass diese Zwischenversion keine realen Bestände abruft und was `pending` genau bedeutet. | Bestanden. |
| Spätere Migration | Der Vertrag benennt invariante Bedeutungen, die Schritt 7 nicht brechen darf. | Dokumentiert. |

## Verständlichkeit des Datenmodells

- `positions: null` ist bewusst nicht mit einem leeren Portfolio verwechselbar. Die Dokumentation erklärt diese Unterscheidung ausdrücklich; ein Konsument kann daher „keine Daten“ sicher von „leere Liste“ unterscheiden.
- `holdingsAvailable` ist eine einfache boolesche Datenbestandsauskunft und verändert nicht die Lebenszyklusbedeutung von `state`. Das ist hilfreich, weil ein Konsument nicht raten muss, ob ein `stale`- oder `unsupported`-Zustand vorhandene letzte Fakten ausblendet.
- `latestSnapshot` im Status-Endpunkt und `snapshot` im Holdings-Endpunkt sind unterschiedlich benannt, aber nicht widersprüchlich: Der Status spricht über den letzten bekannten Stand, der Holdings-Endpunkt über den Snapshot, dessen Positionen im selben Dokument enthalten wären. Die Dokumentation macht diese Namensentscheidung explizit.
- Die Retrieval-Offenlegung ist redundant explizit (`issuerRequestTriggered`, `backgroundJobQueued`, `mode`). Das ist für Maschinenkonsumenten besser als eine implizite Annahme, dass `pending` automatisch einen laufenden Abruf bedeute.

## Im Lauf erkannte und korrigierte Verständlichkeitsrisiken

1. **Unvollständige JSON-Beispiele:** Die Beispiele ließen zunächst Felder aus, die produktiv geliefert werden. Korrigiert: Status- und Holdings-Beispiele enthalten jetzt dieselben Grundfelder einschließlich `message` und `evaluatedAtUtc`.
2. **Mehrdeutige leere Daten:** Ein leeres Array hätte fälschlich als leeres Portfolio gelesen werden können. Korrigiert durch Vertrag `positions = null` plus dokumentierter Bedeutung.
3. **`pending` könnte als „Abruf läuft“ missverstanden werden:** Die Dokumentation sagt jetzt ausdrücklich „registriert, aber noch ohne Abrufpipeline“; zusätzlich sind beide Retrieval-Flags `false`.
4. **Persistenzstörung könnte als fachlicher Zustand missverstanden werden:** Der dokumentierte `503`-Vertrag enthält ausdrücklich kein `state`-Feld.

## Bewusst verbleibende Einschränkungen

- Die Antworttexte `message` sind englisch, während die Betriebsdokumentation deutsch ist. Das entspricht dem vorhandenen maschinellen API-Stil und ist nicht als stabiler Maschinenwert gedacht; Konsumenten sollen `reasonCode` und `error` verwenden.
- Der Vertrag enthält in diesem Milestone noch keinen Emittentennamen und keine Validierungsmetriken. Diese gehören zur späteren fachlich nutzbaren API in Schritt 7. Die jetzige Auskunft ist deshalb bewusst als nicht fachlich nutzbare Holdings-Datenquelle gekennzeichnet.
- Eine neue ISIN wird durch die erste GET-Anfrage registriert. Das ist keine REST-reine lesende Operation, aber ausdrücklich projektplangegeben, idempotent und dokumentiert.
- Ohne externe Testinstanz kann die operatorische End-to-End-Erfahrung (Client provisionieren, Paket aktualisieren, reale Anfrage beobachten) nicht bewertet werden. Diese Lücke ist in `pending-verification.md` offen.

## Fazit

Der Vertrag ist für Maschinenkonsumenten klein, eindeutig und schwer falsch zu interpretieren. Die wichtigste Bedienfalle — `pending` als angeblichen laufenden Abruf oder als erfundene Datenverfügbarkeit zu verstehen — wird durch Response-Felder und Dokumentation aktiv verhindert. Für den lokalen Vertragsmeilenstein besteht keine Usability-Blockade.
