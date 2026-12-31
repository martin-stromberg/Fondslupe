# Umsetzungsplan — Schritt 4

## unbewiesen

- Reale Testinstanz-Aktualisierung auf diesen Schrittstand.
- Reales Kalendergatter des späteren Tageslaufs (zuständig: Schritt 9/19).

## kaputt

Keine bekannten.

## unbekannt

Keine.

## Systemform und Pflichtstufe

Projektweit gilt Pflichtstufe 1. Dieser Schritt liefert einen kopflosen, persistenten Dienstkern ohne UI und ohne externe Netznutzung. Die dienstrelevanten Nachweise beschränken sich hier auf lokale SQLite-Integrität, Wiederanlauf, kontrollierte Zeit und Fehler-Injektion; Tageslauf, Sonde und echte Emittentenfehler sind späteren Schritten zugeordnet und bleiben unbewiesen.

## Scope-Klärung

- Verarbeitungseinheit: ein Fonds-/ISIN-Bestand einer benannten Quelle mit einem eindeutigen Deckungsprofil.
- Auslöser in diesem Schritt: direkter Kernaufruf durch Tests; produktive Adapter-/API-Auslöser folgen später.
- Wirkung: entweder append-only persistierter valider Snapshot oder sichtbares Validierungsereignis ohne neuen gültigen Snapshot.
- Noch nicht vorhandene Objekte: Fonds und Emittenten werden bei Registrierung/Import eindeutig angelegt; mehrfache Registrierung ist idempotent.
- Scope-Ausschlüsse: keine semantische Erkennung falsch deklarierter Teildeckung, keine Adapter-Erkennung, keine UI, keine externe Netznutzung. Diese Ausschlüsse folgen zwingend aus der Projektstufe und wurden im Projektplan festgelegt.

## Architektur

1. **Persistenz:** Migration `0004-snapshot-core` erzeugt `issuers`, `funds`, `fund_snapshots`, `snapshot_positions` und `snapshot_validation_events`. SQLite-Constraints erzwingen Pflichtmetadaten, Positionszusammenhang und die strukturelle Unterscheidung `full`/`partial`.
2. **Append-only und Idempotenz:** Gültige Snapshots werden nie aktualisiert. Ein kanonischer SHA-256-Inhaltshash über fachliche Nutzdaten ohne Abruf-/Importzeit macht exakt wiederholte Quellverarbeitung erkennbar. Ein eindeutiger Schlüssel aus Fonds, Quelle, Stichtag, Deckungsprofil und Hash verhindert Duplikate; eine Wiederholung liefert den bestehenden Snapshot zurück. Geänderte Quelldaten erzeugen einen neuen Snapshot und lassen alte unverändert lesbar.
3. **Validierung:** Eine deterministische Prüfkette behandelt fehlende Quelle, leere Positionen, zukünftigen/zu alten Stichtag, Volldeckungs-Gewichtssumme und die ganzzahlige Zeilenregel. Validierungsmetriken werden als JSON im Validierungsereignis gespeichert. Die angezeigte Abweichungsprozentzahl wird kaufmännisch auf zwei Nachkommastellen gerundet; die Entscheidung selbst nutzt ausschließlich `2 × abs(neu − referenz) > referenz`.
4. **Transaktion:** Pro Import wird eine immediate SQLite-Transaktion geöffnet, Fonds/Emittent idempotent sichergestellt, Referenzbasis gelesen, validiert und — nur bei Erfolg — Snapshot samt Positionen plus Validierungsereignis gemeinsam committed. Bei Ablehnung wird nur das Validierungsereignis committed. Kein Pfad schreibt Positionen ohne Snapshot oder Snapshot ohne Validierungsereignis.
5. **Deckungsausweis:** `SnapshotCoverage.Full` ist kanonisch `full/full`; `SnapshotCoverage.Partial(profile)` verlangt ein nichtleeres Profil ungleich `full`. Volldeckung erhält die Gewichtssummenregel; Teildeckung erhält kein Gewichtssummen-Vollprofil und keine ergänzten Positionen. Die Zeilenregel vergleicht bei Teildeckung nur gleiche Quelle plus gleiches Profil.
6. **Zustände:** `unsupported` hat Vorrang und wird explizit am Fonds oder Emittenten markiert. Ohne gültigen Snapshot ist der Zustand `pending`. Mit gültigem Snapshot ist er `available`, solange der letzte erfolgreiche validierte Lauf jünger als die konfigurierte 72-Stunden-Frist ist; ab Erreichen der Frist `stale`. Validierungsfehler verändern den Zeitpunkt des letzten Erfolgs nicht.
7. **Konfiguration:** `Fondslupe:SnapshotValidation` enthält die Standardwerte 98, 102, 10 Kalendertage und 72 Stunden. Werte können installationslokal überschrieben werden; ungültige Konfiguration schlägt früh fehl.

## Akzeptanzszenarien und Testzuordnung

| AK | Szene/Testnachweis |
|---|---|
| 4.1 | Roundtrip eines voll attributierten und eines teilweise optional leeren Snapshots inklusive Stichtag, Abrufzeit, Quelle, URL und Deckungsausweis |
| 4.2 | Exakte Wiederholung erzeugt kein zweites Snapshot und verändert den Altsnapshot nicht; geänderte Daten erzeugen eine neue Historiezeile, Altstand bleibt lesbar |
| 4.3 | Gewichtssummen 97,99/102,01 und Grenzen 98/102, leere Liste, Zukunftsstichtag, 11 Tage alter Stichtag plus 10-Tage-Grenze, fehlende Quelle und Gewichtssumme 0 |
| 4.4 | Nach validem Bestand wird ein manipulierter Bestand abgelehnt; `GetSnapshot` und `GetLatestValidSnapshot` liefern bitgleiche Altattribute |
| 4.5 | `pending` vor erstem Snapshot, `available` nach Validierung, kein `stale` durch Einzelfehler, `stale` erst an der 72-Stunden-Grenze, erneuter Erfolg setzt auf `available` zurück; `unsupported` hat Vorrang |
| 4.6 | Partial-Snapshot mit nicht-100-%-Summe wird als `partial`/Profil persistiert, ohne erfundene Positionsergänzung; DB-Constraint lehnt Abweichungen vom kanonischen Vollprofil ab |
| 4.7 | SQLite-Fehler-Injektion durch Trigger während des Persistenzschrittes: Ausnahme, Transaktionsrollback, kein gültiger Halb-Snapshot, keine Positionsleichen, Altstand unverändert; Neustarttest liest denselben Stand |
| 4.8 | Erste Aufnahme ohne Basis, exakt 50 % zulässig, streng über 50 % abgelehnt und verdächtig codiert, Teildeckung mit anderer Quelle/anderem Profil erzeugt keine falsche Referenz |

## Kettenmatrix für diesen Schritt

| Glied / Übergang | Besitzerrolle | Beobachtbarkeit / Ausfallsignatur | Beweisweg in Schritt 4 | Status |
|---|---|---|---|---|
| Importierte Quelldaten → Pflichtvalidierung (A9) | Entwicklung | Validierungsereignis mit Code/Metriken | Mutierte Fixture-Matrix in SQLite-Integrationstests | geplant |
| Validierung → append-only-Snapshot (A10) | Entwicklung | neue Snapshot-ID oder sichtbarer rejection event | Transaktions-, Duplikat-, Altstand- und Rollbacktests | geplant |
| Snapshot/Zeit → Zustand `available/pending/unsupported/stale` | Entwicklung | deterministisches Zustands-DTO | kontrollierte `TimeProvider`-Tests einschließlich Grenze | geplant |
| Kern → Adapter-Gesundheit (vorbereitend B5/B6) | späterer Adapterbetrieb | maschinell auswertbare violation events | lokale Ausleseprüfung; reale Adapter später | vorbereitend/unbewiesen extern |
| Testinstanz-Update auf Schrittstand | Betreiber/externe Instanz | installierte Version/Health | nach Owner-Merge reales Update | unbewiesen extern |

## Fehler-Injektionen

Beschädigte Fixtures, leere Positionen, Gewichtssumme 0, Grenz- und Ausschlusswerte 98/102, zukünftiger und 10/11 Tage alter Stichtag, fehlende Quelle, doppelte Verarbeitung, injizierter Datenbankfehler per Trigger und kontrollierter Neustart der SQLite-Datei werden lokal ausgeführt. Emittenten-Netzfehler sind nicht anwendbar, weil dieser Kern keine Netzquelle besitzt.

## Kalenderzeit-Gatter

Lokale Zeitabläufe verwenden einen kontrollierten `TimeProvider`: vor 72 Stunden, exakt an der Frist und nach erneutem validiertem Lauf. Das reale Kalendergatter entsteht erst mit dem Tageslauf in Schritt 9 beziehungsweise der Endverifikation in Schritt 19 und wird hier nicht behauptet.

## Stabilitätsbilanz

Bestehende Health-, Update-, Backup-, Security-, MCP- und Konventionstests müssen unverändert grün bleiben. Der Snapshotkern ändert keine Update-Orchestrierung und keine Client-Sicherheit. Die neue Migration muss auf bestehenden Datenbanken idempotent laufen. Tests verwenden isolierte temporäre Verzeichnisse und mutieren keine Bestandsdaten anderer Tests.

## Implementierungsschritte

1. Migration 0004 und fachliche Vertrags-/Options-/DTO-Typen implementieren.
2. `HoldingsSnapshotService` mit Validierung, atomic import, Duplikatsemantik, Historien-Lesezugriff, violation events und Zustandsableitung implementieren.
3. DI/Standardkonfiguration verdrahten.
4. SQLite-Integrationstests für alle AKs und Fehler-Injektionen ergänzen.
5. Dokumentation/Release Notes aktualisieren; externe Restpunkte registrieren.
6. Vollständige dotnet/node-Tests und Formatprüfung ausführen; Endreview durchführen.

## Offene Punkte

Keine.
