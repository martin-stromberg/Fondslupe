# blocked.md — Aktive Blocker und Wartebedingungen

Ausgangstabelle vor Beginn von Schritt 1. Aktuell liegen **keine aktiven Blocker und keine aktiven Wartebedingungen** vor. Neue Blocker oder externe Wartebedingungen werden als eigene Zeilen mit Datum, betroffenem Schritt, konkretem Grund, Klärungsversuchen und benötigter Handlung ergänzt; die Datei wird erst entfernt, wenn ein dokumentierter Blocker gelöst ist.

| Datum | Phase/Schritt | Branch | Grund | Klärungsversuche | Benötigte Handlung/Entscheidung | Status |
|---|---|---|---|---|---|---|
| 2026-12-30 | Schritt 1, Abnahme | schritt-1-auslieferungs-betriebsgrundgeruest | Maximale Anzahl an Nachbesserungsrunden erreicht: Abnahme-Durchlauf 3 endete mit „Abweichungen gefunden“. Die verbleibenden zwei Abweichungen sind redaktionelle Dokumentationskonsistenz-Defekte (widersprüchliche Branch-Protection-Evidenz in review.md/test-results.md; fortgeschriebene Altvertrag-Referenzen `update-manifest.json` in Folge-/Nachweisdokumenten inkl. project-plan.md), keine Produkt-/Verhaltensdefekte — die technische Substanz wurde im selben Durchlauf vollständig grün verifiziert. | Drei Abnahmedurchläufe mit zwei Korrekturrunden durchgeführt; zehn Abweichungen aus Durchlauf 1 und drei aus Durchlauf 2 behoben beziehungsweise registriert. | Nutzerentscheidung: (a) gezielte finale Dokumentationskorrektur mit fokussierter Verifikation autorisieren, (b) Abweichungen dokumentiert hinnehmen und Übergabe zum Owner-Merge, (c) anders | gelöst 2026-12-30: Nutzerentscheidung (a) — gezielte finale Dokumentationskorrektur autorisiert und durchgeführt; fokussierte unabhängige Verifikation bestätigte alle Punkte, die eine verbliebene Zeile in plan.md:58 wurde orchestratorseitig korrigiert (datierte Berichtigung). Auflösung dokumentiert in final-verification-schritt-1.md und diesem Register. |
| 2026-12-30 | Schritt 2, Abnahme | schritt-2-persistenz-update-orchestrierung | Maximale Anzahl an Nachbesserungsrunden erreicht: Abnahme-Durchlauf 3 (final) endete mit „Abweichungen gefunden“. Die verbleibende eine Abweichung ist produktionsrelevant, aber kleinräumig und präzise lokalisiert: Die lesende Statusschnittstelle GetStatusAsync ruft die msTools-Bibliothek, die dabei veraltete Installationslocks als Nebeneffekt still und unauditiert löscht — der erste Betreiber-Diagnosegriff nach einem abgebrochenen Update würde die fail-closed-Sperre unauditiert entwaffnen und den kontrollierten, auditierten Resetpfad umgehen (Verletzung der dokumentierten Garantie in installation.md, AK 2.4). Nicht betroffen: die komplette neue Sperr- und Rollback-Architektur, die der Prüfer in diesem Durchlauf mit zwei realen externen Prozessen und eigener SQLite-Rollback-Probe als tragend verifiziert hat. | Drei Abnahmedurchläufe mit zwei Korrekturrunden durchgeführt; vier Abweichungen aus Durchlauf 1 und zwei aus Durchlauf 2 behoben beziehungsweise registriert; die Korrekturen beider Vorrunden wurden in Durchlauf 3 explizit als tragend verifiziert. | Nutzerentscheidung: (a) gezielte finale Korrektur der Statuspfad-Entkopplung mit fokussierter Verifikation autorisieren (kleinräumig: bei vorhandenem Blockiergrund die Bibliothek nicht aufrufen bzw. ihre Reconciliation unterbinden), (b) Abweichung dokumentiert hinnehmen und Übergabe zum Owner-Merge, (c) anders | gelöst 2026-12-30: Nutzerentscheidung (a) — gezielte finale Korrektur autorisiert und durchgeführt (Commit 814a93b: Statuspfad von bibliotheksseitiger unauditierter Lock-Reconciliation entkoppelt, zusätzlich gleichartiger Nebeneffekt in SafeGetStatusAsync behoben, UPDATE_LOCK_STALE als ehrlicher Zustand eingeführt); fokussierte unabhängige Verifikation bestätigte die Korrektur vollständig — dokumentiert in final-verification-schritt-2.md. |

---

# Blockade Schritt 3 — Rundenbegrenzung erreicht (dokumentiert vom Orchestrator)

**Datum:** siehe Commit-Historie. **Status:** Blockiert, Entscheidung beim Owner.

## Ausgangslage

Schritt 3 hat drei unabhängige Abnahmedurchläufe durchlaufen. Durchlauf 3 (final, `acceptance-schritt-3.3.md`) endet formal mit „Abweichungen gefunden" — die Rundenbegrenzung (max. 3 Abnahmedurchläufe je Schritt) ist erreicht.

## Substanzlage

Die systematische MCP-Guard-Schließung aus Korrekturrunde 2 wurde unabhängig weitgehend bestätigt: 83-Fälle-Live-Matrix mit 0 Tokenreflexionen, 0 5xx, alle bisherigen Echo-Pfade (unbekannte Methoden/Toolnamen, protocolVersion, id, clientInfo, doppelte Schlüssel) verifiziert geschlossen; neue Angriffsvektoren (Typverwirrung, Unicode-Escapes, Verschachtelung, Sequenz-Angriffe, Header-Tricks) erfolglos. 131/131 dotnet-Tests, 22/22 node, alle 7 PR-Checks grün, `mergeStateStatus: CLEAN`.

## Verbleibende Abweichung (mittel, AK 3.1)

`Program.cs:21` filtert nur `Microsoft.AspNetCore.Hosting.Diagnostics`. Bei Debug/Trace-Loglevel kann ein Token über `GET /mcp/<TOKEN>` im ASP.NET-Routing-Debuglog (DfaMatcher-Meldungen) niedergelegt werden — 4-fach in der Probe des Prüfers. Nachweislich **kein** Leak bei Standard-Production-Loglevel, keine Antwortspiegelung, SQLite-Audit kanonisiert/tokenfrei. Es ist ein Verstoß gegen die absolute Formulierung von AK 3.1 („Secrets tauchen niemals in Datenbank, Logs oder Antworten wieder auf") unter dem projekteigenen Trace-Prüfmaßstab.

Die Korrektur ist kleinräumig umrissen: Log-Level-Konfiguration für `Microsoft.AspNetCore.Routing.*`-Kategorien auf mindestens Information klemmen (produktionsseitig nicht übersteuerbar), plus Regressionstest.

## Entscheidungsoptionen des Owners

a) Gezielte finale Korrektur autorisieren (kleinräumig, analog Schritt 2) mit fokussierter unabhängiger Verifikation nur dieses Punktes.
b) Abweichung dokumentiert hinnehmen — Übergabe zum Owner-Merge mit registriertem Restpunkt.
c) Andere Entscheidung.

## Aufloesung (vom Orchestrator dokumentiert)

Owner entschied Variante (a) mit Architekturwechsel zur Senken-Sanitization nach Erlaeuterung der Alternativen. Drei Korrekturiterationen auf quellbasierter Ebene (Regelchirurgie, Kategorie-Klemmung) waren von der unabhaengigen Verifikation jeweils widerlegt worden; die positionsbasierte Senken-Sanitization (Maskierung tokenfoermiger Zeichenketten am finalen Log-Ausgang, kategorie- und scope-unabhaengig) wurde implementiert und von der fokussierten unabhaengigen Verifikation am 2026-12-31 BESTAETIGT (final-verification-schritt-3.md: Urteil „Korrektur bestaetigt"). Verbleibende dokumentierte Restgrenzen: transformierte Deposition durch tokenkennende Akteure (z.B. Grossschreibungsvarianten — betrifft keine gueltigen Tokens) sowie Kanaele ausserhalb der ILogger-Pipeline (EventSource/W3C/externe Telemetrie, aktuell nicht aktiviert). Schritt 3 ist fachlich abgeschlossen, externe Verifikation (AK 3.15/3.16) ausstehend; Blockade aufgeloest.
