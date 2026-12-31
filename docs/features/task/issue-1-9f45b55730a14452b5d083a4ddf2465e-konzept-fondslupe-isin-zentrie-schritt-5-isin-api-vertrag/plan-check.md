# Planprüfung — Schritt 5

## unbewiesen

- AK 5.9 bleibt extern unbewiesen; der Plan behandelt das ehrlich als Restnachweis.
- Die spätere reale Emittentenkette ist nicht Gegenstand und bleibt unbewiesen.

## kaputt

Keine.

## unbekannt

Keine offenen Punkte.

## Status

**Plan vollständig**

## Prüfung gegen Anforderung

Die AKs 5.1–5.9 sind vollständig und ohne Abschwächung übernommen. Der Plan trifft die zentrale Milestone-Unterscheidung: Der maschinelle API-Vertrag wird real implementiert, während Emittentenabruf, Adapter-Lazy-Loading, Hintergrundauftrag und Issue-Automatik ausdrücklich nicht ausgelöst oder behauptet werden.

## Testbedarf

Die geplanten Tests decken Erstregistrierung, Sequenz- und Parallelwiederholung, Prozess-/Hostneustart, ungültige ISIN inklusive Prüfziffer, Scope-/Widerrufssemantik, Audit, fehlende Daten ohne Erfindung, Datenbank-Schreibfehler sowie die zählende Egress-/Hintergrund-Naht ab. Die Tests laufen netzunabhängig im realen ASP.NET-Host mit isolierten SQLite-Dateien. Das ist für einen Persistenz-/HTTP-Schritt die geeignete lokale reale End-to-End-Abnahme; die externe Instanz bleibt ausdrücklich offen.

## Struktur- und Sicherheitsprüfung

Produktcode und Vertragslogik liegen im bestehenden `src/Fondslupe.Web/Holdings/` beziehungsweise werden dort fachlich eingeordnet; Tests liegen unter `tests/Fondslupe.Tests/Holdings/`. Es werden keine Parallelarchitekturen für Sicherheit, Persistenz oder Registrierung eingeführt. Der bereits vorhandene Scope `data:read` wird genutzt; ein neuer Scope ist nicht erforderlich.

## Hinweise

- Der Plan sieht eine kleine zukünftige Retrieval-Naht vor, deren Produktivimplementierung inert ist. Das ist kein Lazy Loading, sondern eine prüfbare Negativnaht für AK 5.3 und die spätere Schritt-7-Erweiterung.
- Die optionale Ausgabe bereits real persistierter Snapshots erzeugt keinen Scope-Creep: Sie erfindet keine Daten und verhindert im Gegenteil eine vertragliche Unwahrheit, wenn der interne Kern bereits einen validen Stand besitzt.
