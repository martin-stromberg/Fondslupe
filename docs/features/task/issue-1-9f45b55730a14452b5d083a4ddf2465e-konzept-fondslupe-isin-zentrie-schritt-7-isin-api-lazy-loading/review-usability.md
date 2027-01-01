# Usability-/Konsumentenreview — Schritt 7

## Art der Änderung

Schritt 7 ändert keine Browser-UI und keinen interaktiven Betreiberworkflow. Die relevante
„Usability“ ist daher die maschinelle Verständlichkeit und Integrationsfreundlichkeit der ISIN-API
für den FinanceManager beziehungsweise andere autorisierte Clients.

## Bewertete Konsumentenreise

1. **Erste Anfrage einer unbekannten ISIN**
   Der Client erhält sofort HTTP 200 mit `state="pending"` und einem stabilen Reason-Code. Er muss
   nicht auf Emittentennetz oder Parsing warten und kann den Auftrag später pollen.

2. **Zwischenzustand während des Abrufs**
   `state="in-progress"` unterscheidet ehrlich zwischen „durable eingereiht“ und „gerade aktiv“.
   Dadurch kann ein Client sinnvolle Wiederholintervalle und Diagnostik wählen.

3. **Erfolgreicher Datenstand**
   `holdings` liefert Positionen und Metadaten; `status` liefert den kompakten Zustand mit Emittent,
   letztem erfolgreichem Abruf und denselben Validierungsmetriken. Der Client muss keine interne
   SQLite-Struktur kennen.

4. **Kein Datenbestand**
   `positions=null` ist eindeutig von einem leeren Array unterscheidbar. Damit wird verhindert, dass
   „noch nichts abgerufen“ als „leerer Fonds“ fehlinterpretiert wird.

5. **Kontrollierter Fehler**
   `failed` enthält einen stabilen maschinell lesbaren Reason-Code. Der Client erkennt, dass keine
   automatische Endloswiederholung läuft, ohne Adapterdetails erraten zu müssen.

6. **Nicht unterstützter Emittent**
   `unsupported` ist stabil und wiederholbar. Der Client kann die ISIN aus aktiven Pollinglisten
   nehmen, statt unbegrenzt auf Daten zu hoffen.

7. **Veralteter Datenstand**
   Ein vorhandener validierter Snapshot bleibt lesbar, wird aber als `stale` gekennzeichnet. Das ist
   für Konsumenten besser als plötzliches Verschwinden der Daten oder unkommentierte veraltete
   Ausgabe.

## Dokumentationsprüfung

`docs/help/isin-api-vertrag.md` beschreibt die tatsächlichen Zustände, Reason-Codes,
Beispielantworten, Nullsemantik, Sicherheitsreihenfolge, terminalen Fehler, Neustart- und
Upgrade-Verhalten. Die Konfigurationsdokumentation nennt den Betriebsschalter
`Fondslupe:InitialRetrieval:Enabled` einschließlich der Bedeutung einer bewussten Pause.

## Befunde

Keine offenen Konsumenten-Usability-Defekte. Besonders positiv ist, dass die erste Antwort nicht
zufällig vom Worker-Race abhängt: Sie beschreibt die zum Scheduling-Commit gültige durable queued
Tatsache, während Folgeaufrufe den persistenten Fortschritt zeigen.

## Ergebnis

Der maschinelle Vertrag ist ohne UI-Kenntnis integrierbar, unterscheidet die fachlich relevanten
Zustände ehrlich und erfindet keine Daten. Keine weitere UI-Bewertung in diesem Milestone erforderlich.
