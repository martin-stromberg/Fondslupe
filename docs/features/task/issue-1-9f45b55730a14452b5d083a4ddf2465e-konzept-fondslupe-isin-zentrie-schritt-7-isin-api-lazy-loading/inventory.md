# Bestandsaufnahme — Schritt 7: ISIN-API mit Lazy Loading

## Ausgangslage

Schritt 5 hatte die beiden geschützten Endpunkte `GET /api/funds/{isin}/status` und
`GET /api/funds/{isin}/holdings` als ehrlichen Vertragsmeilenstein geschaffen. Sie registrierten
syntaktisch gültige ISIN persistent, lösten aber bewusst keinen Emittentenabruf aus. Schritt 6
lieferte anschließend die Adapter-SPI, die einzige Emittenten-Egress-Gateway-Stelle und den
HSBC-Verifikationsadapter. Schritt 7 musste diese beiden vorhandenen, bislang getrennten Bausteine
ohne Datensimulation verbinden.

## Vorhandene Bausteine

| Bereich | Bestand vor Schritt 7 | Konsequenz für Schritt 7 |
|---|---|---|
| HTTP-API und Sicherheit | `src/Fondslupe.Web/Holdings/FundApiEndpoints.cs` prüft bereits `data:read` vor ISIN-Validierung und Fachlogik; widerrufene oder scope-lose Clients erhalten die bestehenden 401/403-Verträge. | Keine Parallelauthentifizierung einführen; Lazy Loading erst nach erfolgreicher Scope-Prüfung auslösen. |
| Vertragsmeilenstein | `FundContractService` registrierte ISIN idempotent und meldete `pending` ohne Abrufauftrag. | Die Registrierung bleibt idempotent, darf aber kein dauerhaft inertes `pending` mehr erzeugen. |
| Snapshot-Kern | `HoldingsSnapshotService` besitzt append-only-Snapshots, Pflichtvalidierung, Validierungsereignisse, Duplikat-/Akzeptanzentscheidungen und `stale`-Ableitung. | Die Lazy-Pipeline darf ausschließlich validierte Importe sichtbar machen und muss Validierungsmetriken aus dem akzeptierten Ereignis kopieren. |
| Adapter-Schicht | `IssuerAdapterRetrievalService` führt ISIN-Prüfung, explizite Adapterauflösung, genau einen Adapterabruf über `IIssuerEgressGateway`, Pflichtvalidierung und Import kopflos aus. | Der Worker soll diese bestehende Ausführungsgrenze nutzen statt eine zweite Abrufpipeline zu bauen. |
| HSBC-Adapter | `HsbcHoldingsAdapter` normalisiert aufgezeichnete beziehungsweise reale XLS-Daten in das gemeinsame Positionsmodell und erfindet fehlende Felder nicht. | Für AK 7.1 kann die reale Adapterpipeline netzunabhängig mit dem Golden-Fixture `IE00B4X9L533` end-to-end gefahren werden. |
| Persistenz/Migrationen | `DatabaseInitializer` führt nummerierte SQLite-Migrationen transaktional aus; Schritt 4 endete bei `0004-snapshot-core`. | Der durable Auftrag benötigt eine neue additive Migration `0005-initial-retrieval-jobs` mit eindeutigem `fund_id`. |
| Testinfrastruktur | `UpdateApiTestHost` erzeugt echte In-Process-Hosts mit SQLite-Dateien; `Fondslupe.SnapshotCrashProbe` ermöglicht reale Kindprozess-/Kill-Nachweise; Adaptertests verwenden netzunabhängige Gateway-Testdoubles. | Prozessabbruch und Restart können real statt nur simuliert geprüft werden; alle automatisierten Tests bleiben netzunabhängig. |
| Betriebs-/Release-Doku | Installations-, Grundgerüst-, ISIN-Vertrags- und Release-Notes existieren. | Der neue Betriebs-Schalter und die geänderte Zustandssemantik müssen dokumentiert werden. |

## Festgestellte Lücken vor der Implementierung

1. Es existierte keine durable Auftragsquelle für initiale Abrufe; ein in-memory-only Trigger wäre
   nach Prozessende verloren gewesen.
2. Der Zustandsraum kannte kein unterscheidbares `in-progress` und kein kontrolliertes `failed`.
3. API-Antworten enthielten weder Snapshot-Metadaten noch Positionsdetails oder kopierbare
   Validierungsmetriken im geforderten Umfang.
4. Für in Schritt 5 registrierte ISIN existierte kein Upgrade-/Backfill-Pfad.
5. Der Worker musste seriell sein, damit auch ungebremste Client-Anfragen keine parallelen
   Massenabfragen beim Emittenten erzeugen.
6. Der erste HTTP-Aufruf durfte nicht synchron auf den potenziell blockierenden, gebundenen
   Produktiv-Gateway-Pfad warten.

## Rand- und Integritätsfälle der Bestandsaufnahme

- Parallelregistrierung und Lazy-Trigger können race-artig gleichzeitig erfolgen; die einzige
  verlässliche Deduplizierungsgrenze ist daher der eindeutige Datenbankschlüssel, nicht eine
  vorherige Leseprüfung.
- Ein Prozess kann nach erfolgreichem Snapshot-Import, aber vor dem terminalen Jobabschluss
  abgebrochen werden. Beim Neustart darf dieser Sonderfall keinen zweiten Netzabruf auslösen.
- Ein kontrolliert terminaler Validierungs- oder Adapterfehler darf nicht bei jeder Folgeanfrage
  implizit erneut Netznutzung erzeugen.
- Ein bereits valider Snapshot darf durch Lazy- oder Upgrade-Logik niemals erneut initial abgerufen
  werden; `stale` bleibt eine ehrliche Frischeeigenschaft und kein Grund zum Löschen oder Erfinden.
- Die spätere administrative ISIN-Sperre gehört nicht zu diesem Schritt. Als Vorbereitung darf der
  Upgrade-Backfill nur den ausdrücklich abrufoffenen `pending`-Supportzustand erfassen und keine
  zukünftigen nicht-pending Zustände stillschweigend als abrufbar interpretieren.
- Persistenzfehler müssen als 503/Fehlerantwort sichtbar bleiben und dürfen nicht als falsches
  fachliches `pending` interpretiert werden.

## Referenz- und Netzlage

Die automatisierte Verifikation ist vollständig netzunabhängig. Das HSBC-Golden-Fixture stammt aus
der in Schritt 6 dokumentierten Fixture-Provenienz und wird hier ausschließlich als aufgezeichnete
Eingabe verwendet. Die reale HSBC-Verifikation auf der Testinstanz ist keine lokale Testvoraussetzung
und bleibt als externer Restnachweis AK 7.7 registriert.

## Ergebnis

Der benötigte neue Kern ist klein und klar begrenzt: eine durable, je Fonds deduplizierte
Auftragsquelle, ein serieller Hintergrund-Worker, eine ehrliche Zustandsprojektion in den
bestehenden API-Vertrag sowie Restart-/Upgrade-Recovery. Keine UI-, MCP- oder Update-Erweiterung
ist erforderlich.
