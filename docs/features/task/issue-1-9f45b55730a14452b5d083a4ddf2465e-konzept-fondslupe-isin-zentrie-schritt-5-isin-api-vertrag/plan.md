# Umsetzungsplan — Schritt 5: ISIN-API-Vertrag ohne echte Emittentenabrufe

## unbewiesen

- AK 5.9 ist eine externe Testinstanz-Verifikation und wird nach Bereitstellung/Provisionierung in `pending-verification.md` registriert, nicht lokal als erledigt behauptet.
- Reale Emittentenquellen, Adapter-Erkennung, Lazy Loading und Issue-Automatik bleiben vollständig unbewiesen und sind späteren Schritten zugeordnet.

## kaputt

Keine bekannten.

## unbekannt

Keine offenen Punkte.

## Systemform und Pflichtstufe

Der Schritt ist Teil eines Dienstes mit Pflichtstufe 1. Für diesen Schritt relevant sind:

1. eigenständige Ereignisreaktion auf maschinelle HTTP-Anfragen,
2. sofortige Wirksamkeit von Widerruf/Sperrung durch die bestehende Client-Sicherheit,
3. Wiederanlauf der Registrierung aus SQLite nach Prozessneustart,
4. mehrgliedrige Wirkung von API-Auslöser über Authentifizierung, ISIN-Validierung, SQLite-Registrierung und ehrlicher Vertragsantwort bis zur späteren Konsumentenintegration.

Keine Kalenderzeitautomatik und keine Sonde werden in diesem Schritt aktiviert, weil bewusst kein Hintergrund- oder Emittentenabruf entsteht. Die lokale reale End-to-End-Abnahme erfolgt gegen den echten ASP.NET-Host mit SQLite-Datei über HTTP-In-Process-Client; die externe Testinstanz bleibt AK 5.9.

## Umgebungsreferenz

Geprüft: maschinenlokale Fondslupe-Umgebungsbeschreibung, Revision r7, Stand 2026-12-31. Öffentlich dokumentiert wird nur diese abstrakte Referenz. Produktionsparitäts-Delta: In-Process-Tests beweisen die Anwendungs- und SQLite-Semantik, nicht IIS-/Reverse-Proxy-/Betreiberdetails; diese Lücke gehört zur externen Verifikation.

## Scope-Klärung

- Verarbeitungseinheit: genau eine kanonische ISIN eines Fonds.
- Auslösende Ereignisse: berechtigte `GET`-Aufrufe der beiden Vertragsendpunkte.
- Erwartete Wirkung: syntaktisch gültige unbekannte ISIN wird genau einmal in `funds` registriert; Antwort ist nicht blockierend `pending` und enthält keine Positionsdaten.
- Noch nicht vorhandene Objekte: Fonds werden durch die erste gültige API-Anfrage erzeugt. Snapshots, Adapter, Emittentenaufträge und Issues werden in diesem Schritt nicht erzeugt.
- Scope-Ausschlüsse sind bereits projektplangegeben: keine echten Emittentenabrufe, kein Lazy Loading, keine Issue-Automatik, kein behaupteter adapterbasierter `unsupported`-Endzustand.

## Architektur

1. **ISIN-Validierung im Holdings-Namespace:** Ein reiner Validierungsbaustein normalisiert trimmend auf Großbuchstaben, verlangt exakt zwölf Zeichen im ISIN-Format und prüft die Luhn-Prüfziffer nach Umwandlung der Buchstaben in ihre zweistelligen Zahlenwerte. Ungültige Werte erreichen niemals Persistenz oder Folgeverarbeitung.
2. **Zukünftige, derzeit inerte Erstabfrage-Naht:** Eine kleine Schnittstelle im Holdings-Namespace repräsentiert den späteren Erstabfruf-/Lazy-Loading-Auslöser. Die Produktivregistrierung ist in diesem Milestone bewusst inert. Der API-Service besitzt diese Abhängigkeit als einzige künftige Naht, ruft sie aber nicht auf. Integrationstests ersetzen sie durch ein zählendes Testdouble; jeder Aufruf der API muss den Zähler auf null belassen. Es entsteht kein Hintergrunddienst und kein Netzclient.
3. **Fachservice für den API-Vertrag:** Ein `FundContractService` registriert syntaktisch gültige ISIN über den bestehenden `HoldingsSnapshotService.EnsureFund`. Die SQLite-`ON CONFLICT`-Persistenz und die bestehende unmittelbare Schreibtransaktion verhindern Duplikate auch bei Parallelität. Danach wird der Zustand ausschließlich aus `GetFundState` und gegebenenfalls dem tatsächlich gespeicherten Snapshot gelesen.
4. **HTTP-Endpunkte:** `GET /api/funds/{isin}/holdings` und `GET /api/funds/{isin}/status` werden als Minimal-Endpunkte im Holdings-Namespace gemappt. Vor jeder fachlichen Verarbeitung ruft jeder Endpunkt `ClientAccessEvaluator.Evaluate(..., ClientScopes.DataRead, logischer Endpunkt, "http")`. Dadurch gelten Tokenform, Clientstatus, Widerruf, Löschung, IP-Regeln und Audit unverändert.
5. **Fehler- und Zustandssemantik:**
   - Ungültige ISIN: HTTP 400 mit stabilem `error = "INVALID_ISIN"`; keine Registrierung, keine Folgeverarbeitung.
   - Fehlende/unberechtigte Authentifizierung: unveränderte HTTP 401/403 der Schritt-3-Pipeline samt Audit.
   - Gültige ISIN ohne Snapshot: HTTP 200 mit `state = "pending"`, `registered = true`, stabilem `reasonCode = "registered-no-retrieval-pipeline"`, `positions = null`, `snapshot = null` sowie einem Retrieval-Objekt mit `issuerRequestTriggered = false` und `backgroundJobQueued = false`.
   - Existiert ausnahmsweise bereits ein valider Snapshot (etwa durch interne spätere Importpfade oder Testseeding), werden nur dessen tatsächliche persistente Metadaten/Positionen zurückgegeben; der Vertragsmeilenstein erzeugt solche Daten niemals selbst.
   - Datenbankfehler werden nicht als `pending` maskiert; die API antwortet kontrolliert mit HTTP 503 und stabilem Fehlercode statt einen halben Erfolg vorzutäuschen.
6. **Dokumentation:** `docs/help/isin-api-vertrag.md` beschreibt den Konsumentenvertrag, Beispielantworten, Fehlersemantik und die ausdrückliche Milestone-Grenze. README und Release Notes werden auf Schritt 5 aktualisiert.

## Akzeptanzszenarien und Testzuordnung

| AK | Geplanter Nachweis |
|---|---|
| 5.1 | Integrationstest ruft `holdings` für eine gültige ISIN auf; Antwort HTTP 200/`pending`/keine Positionsdaten; SQLite enthält genau einen Fonds. |
| 5.2 | Wiederholte sequenzielle und parallel gestartete HTTP-Anfragen derselben ISIN; alle Antworten konsistent, SQLite enthält genau einen Fonds und keine widersprüchlichen Zustände. |
| 5.3 | Der zukünftige Retrieval-/Hintergrundauslöser wird im Testhost durch ein zählendes Testdouble ersetzt; nach allen erfolgreichen, ungültigen und parallelen API-Aufrufen bleibt der Zähler null. Zusätzlich wird keine Netzclient-Infrastruktur hinzugefügt. |
| 5.4 | Vertragstest prüft `snapshot = null`, `positions = null`, fehlende Stichtags-/Quellenwerte und `state != "available"` für den leeren Bestand; ein separat durch den realen internen Importpfad geseedeter Snapshot bewegt die API zu ehrlich ausgegebenen persistenten Daten statt erfundener Werte. |
| 5.5 | API-Integrationstest mit `data:read` erfolgreich; Client ohne Scope erhält 403; widerrufener/gesperrter Client erhält die bestehende Ablehnung; Audit enthält erlaubte und verweigerte logische Endpunkte. |
| 5.6 | Erster echter Host registriert die ISIN, wird verworfen; zweiter echter Host mit derselben SQLite-Datei liefert weiterhin `pending`, ohne neue Registrierung oder Hintergrundauftrag. |
| 5.7 | Mehrere syntaktisch ungültige Formen und eine Prüfzifferverletzung liefern HTTP 400/`INVALID_ISIN`; SQLite enthält keine Fonds und das Retrieval-Testdouble bleibt unbenutzt. |
| 5.8 | Dokumentationsprüfung durch Review: Vertrag nennt die Zwischenbedeutung und Kompatibilitätsgrenzen. |
| 5.9 | Nicht lokal beweisbar; externe Registrierung in `pending-verification.md`. |

## Kettenmatrix für diesen Schritt

| Glied / Übergang | Besitzerrolle | Beobachtbarkeit / Ausfallsignatur | Realer Beweisweg oder begründete Nichtanwendbarkeit | Status / Schritt |
|---|---|---|---|---|
| HTTP-Client → Routing | Anwendung | HTTP-Status und maschinell lesbarer Fehlerkörper | In-Process-Host des realen ASP.NET-Builders | lokal, dieser Schritt |
| Routing → Client-Sicherheit | Anwendung | 401/403, Audit-Ereignis | bestehende `ClientAccessEvaluator`-Pipeline, Scope-/Widerrufstests | lokal, dieser Schritt |
| Client-Sicherheit → ISIN-Validierung | Anwendung | 400/`INVALID_ISIN` ohne DB-Zeile | negative API-Tests | lokal, dieser Schritt |
| ISIN-Validierung → SQLite-Registrierung | Anwendung/SQLite | genau eine `funds`-Zeile; Fehler führt nicht zu Teilerfolg | parallele und Neustarttests, direkte SQLite-Zählung | lokal, dieser Schritt |
| Persistenter Zustand → API-Antwort | Anwendung | `pending`, keine erfundenen Daten | Vertragstests und Snapshot-Seed-Gegenprobe | lokal, dieser Schritt |
| API → Emittentennetz/Hintergrund | späterer Adapter-/Lazy-Schritt | heute: zählende Naht bleibt null | bewusst inert; kein Egress implementiert | nicht anwendbar in Schritt 5, negativ bewiesen |
| API auf Testinstanz → berechtigter Testclient | Betreiber/Testinstanz | reale HTTP-Antwort und lokale Datenbank | extern, weil bereitgestellte Instanz und provisionierter Client benötigt werden | unbewiesen, AK 5.9 |

## Fehler-Injektionen und Betriebsnachweise

| Injektion / Grenze | Lokaler Nachweis | Erwartung |
|---|---|---|
| Parallel erste Anfragen | mehrere gleichzeitig abgesetzte Requests | genau eine Registrierung, konsistente `pending`-Antworten |
| Prozessabbruch/Neustart nach Registrierung | erster Host verwerfen, zweiter Host auf derselben SQLite-Datei | Registrierung und `pending` bleiben erhalten |
| Ungültige ISIN | Länge, Zeichenklasse, Prüfziffer | 400, keine Registrierung, keine Folgeverarbeitung |
| Widerrufener Token zwischen zwei Anfragen | bestehende Store-Operation zwischen zwei HTTP-Aufrufen | erste erlaubte, zweite einheitlich abgelehnt und auditiert |
| Datenbank-Schreibfehler | `funds`-Tabelle im isolierten Teststand entfernen oder Schreibpfad kontrolliert beschädigen | kontrollierter 503-Fehler statt vorgetäuschtem `pending`; kein Snapshot/Positionsdaten-Artefakt |
| Doppelte Registrierung nach Neustart | zweiter Host fragt dieselbe ISIN erneut ab | weiterhin genau eine Zeile |
| Emittenten-Timeout/Bot-Schutz/beschädigte Quelldaten | nicht anwendbar | kein Emittentenabruf in diesem Milestone |

## Kalenderzeit-Gatter

Nicht anwendbar. Der Schritt aktiviert bewusst keine Hintergrund- oder Zeitautomatik. Reale Frische-/Tageslauf-Gatter entstehen in späteren Aktualisierungsschritten.

## Stabilitätsbilanz

Berührt werden die bestehende HTTP-Pipeline, SQLite-Fondsregistrierung und Audit-Einträge. Nicht verändert werden Update-, Backup-, Clientverwaltungs- oder Snapshot-Importverhalten. Regression wird durch die vollständige bestehende Testsuite plus die bestehenden Update-/Security-/Holdings-Tests nachgewiesen. Der Vertragsmeilenstein erzeugt keine Snapshots, keine Positionsdaten und keine Emittentenlast.

## Dokumentations- und Abschlussplan

- `docs/help/isin-api-vertrag.md` als Konsumentenvertrag.
- README-Abschnitt „Aktueller Stand“ auf Schritt 5 aktualisieren.
- Redaktionelle Release Notes um Schritt 5 ergänzen.
- `pending-verification.md` um AK 5.9 und die reale Testinstanz-Aktualisierung dieses Schritts appenden.
- Kein Versionsbump durch Dokumentationscommits; Implementierung als `feat`-Commit.
- Kein Abnahmebericht in diesem Lauf; unabhängige Abnahme erfolgt separat durch den Orchestrator.
