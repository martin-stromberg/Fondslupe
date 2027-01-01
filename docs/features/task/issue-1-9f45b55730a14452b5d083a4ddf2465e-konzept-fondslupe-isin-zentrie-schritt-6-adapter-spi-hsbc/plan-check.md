# Planprüfung — Schritt 6

## unbewiesen

- Die reale Testinstanz-/HSBC-Verifikation bleibt extern unbewiesen und ist nicht als lokale Abschlussbedingung versteckt.
- Die spätere Lazy-Loading-Aktivierung (Schritt 7) bleibt unbewiesen; der Plan behauptet nur kopflose Einbindungsfähigkeit.

## kaputt

Keine.

## unbekannt

Keine offenen Punkte.

## Status

**Plan vollständig**

## Prüfung gegen Anforderung

Die AKs 6.1–6.8 sind vollständig und ohne inhaltliche Abschwächung als Prüfliste übernommen. Der Plan trifft die sicherheitskritische Festlegung, dass nur eine einzige Emittenten-Egress-Gateway-Stelle direkte Netzaufrufe ausführen darf, und vermeidet die zwei zentralen Datenwahrheitsfehler: keine Emittentenraterei und keine Ergänzung nicht gelieferter Positionsfelder.

## Testbedarf

Die geplanten Tests decken Golden-Fixture-Normalisierung, Quellprovenienz, Feldleere, Format-/Strukturmutationen, HTTP-Timeout/Fehlerstatus, leere Tabelle, alten Stichtag, unbekannte ISIN, Mehrdeutigkeit, Einmalabruf, DI-/Protokollierung, SQLite-Validierungsübergabe und statischen Architekturscan ab. Die kontrollierte Bewertungszeit für das reale Stichtagsfixture ist erforderlich und ehrlich, weil die Validierungsregel kalendertagsbasiert ist; zusätzlich wird die Ablehnung zum Aufzeichnungsdatum geprüft.

## Struktur- und Sicherheitsprüfung

Neue Produktartefakte unter `src/Fondslupe.Web/Adapters/`, Tests unter `tests/Fondslupe.Tests/Adapters/` beziehungsweise `tests/Fondslupe.Tests/Holdings/`, Hilfsdokumentation unter `docs/help/` — konform zu `AGENTS.md`. Die Network-Guard-Anpassung ist keine Aufweichung: Der allgemeine Scan bleibt und erhält eine einzige benannte Gateway-Ausnahme; ein engerer Adapterscan prüft gerade die sicherheitskritische Plugin-Fläche.

## Hinweise

- Die explizite Verifikations-ISIN-Zuordnung ist eine fachliche Präzisierung, keine Abschwächung: Eine ISIN kodiert den Emittenten nicht; Raten oder Emittenten-Durchprobieren verletzt Lastschonung und Datenwahrheit.
- Die Community-Referenz wird nicht als Abhängigkeit übernommen; abweichende Strategien werden begründet.
- Offener Implementierungsdetailpunkt aus dem Plan: die technische Erzeugung der Spalten-Mutationsfixture wird während der Implementierung entschieden (Byte-Patch oder Strukturvariante); das AK 6.3-Kriterium „geänderte Spalten → kontrollierter Fehler" bleibt verbindlich.
