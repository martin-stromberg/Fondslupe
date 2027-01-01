# Usability-Review — Schritt 6

Keine UI-Änderung in diesem Schritt: Der Adapter-SPI, die Egress-Gateway und der HSBC-Adapter sind rein interne/kopflose Bausteine. Die Blazor-Oberfläche, die API-Verträge aus Schritt 5 und alle bedienbaren Endpunkte bleiben unverändert.

- Keine neuen oder geänderten UI-Elemente, keine Razor-Änderungen.
- Betreiberrelevante Beobachtbarkeit entsteht ausschließlich über strukturierte Protokolleinträge (Gateway-Start/Status/Bytes/Dauer, Retrieval-Start/Ergebnis) — für den Kopfloseinsatz angemessen.
- Anwenderdokumentation: `docs/help/adapter-spi-hsbc.md` beschreibt Architektur, Datenfelder, Fehlersemantik und Fixture-Herkunft in deutscher Sprache konsistent zur bestehenden Hilfe.

**Ergebnis: keine Usability-Befunde.**
