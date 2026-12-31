# Bestandsaufnahme — Schritt 5

## unbewiesen

- Die reale Testinstanz-Nutzung durch einen provisionierten Testclient ist extern unbewiesen und bleibt AK 5.9.
- Echte Emittenten-, Adapter- und Lazy-Loading-Ketten sind bewusst späteren Schritten zugeordnet.

## kaputt

Keine bekannten.

## unbekannt

Keine offenen Punkte.

## Relevante bestehende Bausteine

| Bereich | Befund | Nutzung in Schritt 5 |
|---|---|---|
| Host und Routing | `src/Fondslupe.Web/Program.cs` initialisiert SQLite vor dem ersten Request, mappt `/health`, die Update-API und MCP. | Zusätzliche Holdings-API wird in derselben Webanwendung und nach derselben Initialisierung registriert. |
| Client-Sicherheit | `src/Fondslupe.Web/Security/ClientAccessEvaluator.cs` wertet Bearer-Token, Status, Scope und IP-Regeln einheitlich aus und schreibt Audit über `ClientSecurityStore`. | Beide neuen HTTP-Endpunkte nutzen ausschließlich diese Pipeline mit Scope `data:read`; keine zweite Sicherheitswelt. |
| Scope-Matrix | `src/Fondslupe.Web/Security/ClientContracts.cs` enthält bereits `ClientScopes.DataRead = "data:read"` neben `update:control` und weiteren Reserven. | Kein neuer Scope erforderlich; der Projektplan nennt ausdrücklich `data:read`. |
| Persistenz | Migration `0004-snapshot-core` in `src/Fondslupe.Web/Infrastructure/DatabaseInitializer.cs` enthält `funds` mit eindeutiger case-insensitiver ISIN und `support_state`. | Registrierung nutzt die bestehende `funds`-Tabelle; keine Parallelregistrierung und keine neue Migration für diesen Vertragsschritt. |
| Snapshot-/Zustandskern | `src/Fondslupe.Web/Holdings/HoldingsSnapshotService.cs` bietet `EnsureFund`, `GetFundState`, `GetSnapshot` und `GetLatestValidSnapshot`; `FundDataState` kennt `Pending`, `Available`, `Unsupported`, `Stale`. | Der API-Vertrag bildet persistente Fakten ab. Ohne Snapshot bleibt `pending`; falls bereits ein valider Snapshot existiert, werden nur dessen tatsächliche Metadaten/Positionen ausgegeben. |
| ISIN-Normalisierung | `HoldingsSnapshotService` normalisiert intern auf Großbuchstaben, besitzt aber keine syntaktische ISIN-Prüfsummenvalidierung. | Ein eigener kleiner Validierungsbaustein im Holdings-Namespace prüft Form und Luhn-Prüfziffer, bevor registriert wird. |
| Testhost | `tests/Fondslupe.Tests/Security/UpdateApiTestHost.cs` startet die echte Anwendung per `WebApplicationFactory`, isoliert SQLite/Update-Verzeichnisse und erlaubt zusätzliche Service-Registrierungen. | Die API-Integrationstests verwenden diesen realen Host und ersetzen die zukünftige Abruf-/Hintergrund-Naht durch ein zählendes Testdouble. |
| Netzunabhängigkeit | `NetworkUsageGuardTests` und bestehende Tests sind netzunabhängig. | Es wird kein HttpClient, Socket oder Emittentenabruf hinzugefügt; Tests arbeiten in-process und mit SQLite-Dateien in temporären Verzeichnissen. |

## Abgrenzung zu späteren Schritten

Schritt 6 baut die Adapter-SPI und Emittenten-Erkennung. Schritt 7 ersetzt die derzeit inerte Erstabfrage-Naht durch echtes Lazy Loading und behandelt registrierte Schritt-5-ISIN beim Upgrade. Schritt 12 fügt Issue-Automatik hinzu. Diese Funktionen werden in Schritt 5 weder implementiert noch behauptet.

## Strukturquellen

Vollständig gelesen: `AGENTS.md`, der Projektplanabschnitt zu Schritt 5, `steps.md`, der Lifecycle-Betriebsvertrag und die maschinenlokale Umgebungsbeschreibung laut ihrer aktuellen Revision. Produktcode liegt unter `src/Fondslupe.Web/`, Tests unter `tests/Fondslupe.Tests/`, Anwenderdokumentation unter `docs/help/` und Lifecycle-Artefakte unter diesem Feature-Verzeichnis.
