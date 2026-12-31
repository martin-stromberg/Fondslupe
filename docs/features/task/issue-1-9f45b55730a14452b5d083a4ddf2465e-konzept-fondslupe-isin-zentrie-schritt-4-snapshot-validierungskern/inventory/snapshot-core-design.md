# Bestandsdetail — geplante Verankerung des Snapshot-Kerns

## Beobachtete bestehende Architektur

- SQLite-Migrationen werden zentral in `DatabaseInitializer.ApplyMigrations` gepflegt. Schritt 4 darf daher nur eine weitere Migration in derselben Liste ergänzen, keinen zweiten Migrationsmechanismus.
- Produktive Services werden in `Program.cs` als Singletons registriert und erhalten `DatabaseInitializer` beziehungsweise `TimeProvider` über Dependency Injection.
- Bestehende Tests verwenden temporäre Datenverzeichnisse und echte SQLite-Dateien; sie brauchen keine Netzwerk- oder externen Prozessabhängigkeiten.

## Abgeleitete Integrationsentscheidungen

1. Migration `0004-snapshot-core` ergänzt Emittenten, Fonds, append-only-Snapshots, Positionen und Validierungsereignisse.
2. Ein `HoldingsSnapshotService` kapselt Import, Validierung, Duplikaterkennung, Zustandsableitung und Lesezugriffe. Validierung und Persistenz erfolgen in einer unmittelbaren SQLite-Schreibtransaktion.
3. Nur validierte Snapshots werden in `fund_snapshots`/`snapshot_positions` geschrieben. Verworfene Bestände erscheinen ausschließlich als `snapshot_validation_events`; dadurch kann ein teilweise geschriebener Bestand niemals als gültig gelesen werden.
4. Der Snapshot-Zustand wird deterministisch aus support-Markierungen, letztem gültigem Snapshot und letztem erfolgreichem Validierungslauf abgeleitet statt redundant gespeichert. Dadurch kann kein gespeicherter Zustand von der Historie abweichen.
5. Deckungsausweis wird strukturell getrennt: `full` hat genau das Profil `full`; `partial` verlangt ein nichtleeres, vom Vollprofil verschiedenes Profil. Semantisch falsch deklarierte Quellen können nicht erkannt werden; diese Residualgrenze gehört in die Adapter-Verantwortung ab Schritt 6.
