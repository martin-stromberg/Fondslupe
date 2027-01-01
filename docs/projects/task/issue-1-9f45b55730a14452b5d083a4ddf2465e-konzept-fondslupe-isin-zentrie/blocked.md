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

---

# Blockade Schritt 6 — Rundenbegrenzung erreicht (dokumentiert vom Orchestrator)

**Datum:** 2026-12-31. **Status:** Blockiert, Entscheidung beim Owner.

## Ausgangslage

Schritt 6 hat drei unabhängige Abnahmedurchläufe durchlaufen. Durchlauf 3 (final, acceptance-schritt-6.3.md) endet formal mit „Abweichungen gefunden" — die Rundenbegrenzung ist erreicht.

## Substanzlage

Breite Substanz verifiziert: Golden-Fixture unabhängig bestätigt (1290/1290 exakt, bereinigter Hash reproduziert), alle 22 Mutationsfixtures kontrolliert verworfen, 288/288 Tests, 33/33 node, 7/7 Checks grün, Fixture-Bereinigung zweifach unabhängig reproduziert, FORMULA-/Fehlerzellen-Standardfälle geschlossen.

## Verbleibende Abweichungen (alle im selben Komplex: Binärparser-Härtung + Scan-Tragweite)

1. **AK 6.3 — FORMULA-Bypass über doppelten OLE-Verzeichniseintrag:** BiffWorkbookStructureGuard wählt „letzter Treffer gewinnt" statt der Red-Black-Baum-Semantik von ExcelDataReader; Probe mit baumerreichbarem FORMULA-Stream + verwaistem neutralem Duplikat importierte erfolgreich 1290 Positionen. Kleinräumige Korrektur: Duplikate fail-closed verwerfen bzw. exakt die Reader-Auswahlsemantik nachbilden.
2. **AK 6.3 — Speicher-Amplifikation im DIFAT/FAT-Aufbau:** 4608-Byte-Probe erzeugt rechnerisch ~1 Mrd. FAT-Einträge (keine Deduplikation/Begrenzung). Kleinräumige Korrektur: Iterations-/Größenkappen mit fail-closed.
3. **AK 6.7 — Metadatenscan nicht assemblyweit tragend:** Hilfstypen in Nicht-Adapter-Namespaces umgehen den Adapterscope-Scan; generische Argumente nicht gescannt (Probe 1/1 bestanden). Korrektur: Scan auf gesamte Produktiv-Assembly ausweiten (mit sauberer Positivliste erlaubter Netznutzung — die Update-/Gateway-Stellen) plus generische Argumente einbeziehen.

## Einordnung des Orchestrators

Alle drei Befunde sind kleinräumig lokalisiert und präzise umrissen; kein Architekturbruch. Der Korrekturpfad ist klar. Alternativdiskussion wert: ob der eigene Binärparser die richtige Verteidigungstiefe ist oder ob die FORMULA-Problematik konzeptionell anders (z.B. Vergleichs-Neuparsing über zweite unabhängige Bibliothek) gelöst werden sollte — das sollte die Korrektur erneut prüfen, denn jede Runde fand bisher neue Parser-Kanten.

## Entscheidungsoptionen des Owners

a) Gezielte finale Korrektur autorisieren mit fokussierter unabhängiger Verifikation (Empfehlung des Orchestrators).
b) Abweichungen dokumentiert hinnehmen mit Restpunkt-Registrierung.
c) Andere Entscheidung.

## Auflösung (2026-01, dokumentiert vom Orchestrator)

Nach der owner-autorisierten Korrekturrunde (Durchlauf 4) und den Scan-Härtungsrunden 5–7 entschied der Owner für den Abschluss die **Option (a) in ehrlicher Planfassung**: AK 6.7 wird per Plan-Amendment als das gefasst, was der Scan beweisbar leistet — Regressionsschutz der Adapterzone gegen Unfälle und einfache Umgehungen —, während die Vertrauensbasis (Composition Root, Scan-Implementierung/-Tests, DI-Verdrahtung) ausdrücklich Reviewsache bleibt. Der in der Endrunde (`verification-schritt-6-endrunde.md`) verbliebene Composition-Root-„Umgehungsbefund" ist owner-entschieden **kein Produktbefund** (logische Zirkularität: wer die Vertrauenswurzel kontrolliert, kontrolliert alles — keine Scan-Aufgabe). Die beiden bounded Endrunden-Residuen wurden abschließend korrigiert beziehungsweise entschieden: (1) Scan-Auflösungsfehler sind jetzt hermetisch und fail-closed mit Regressionstests; (2) die synchrone Gateway-Bauweise ist als begründete, bounded Betriebsentscheidung dokumentiert (Decision Record in `HttpIssuerEgressGateway.cs`). AK 6.3 gilt seit Durchlauf 4 als bestätigt (Offset-Framing, High-DWORD, DIFAT-Kappen, Duplikatbaum fail-closed). Gesamtabschluss dokumentiert in `acceptance-schritt-6-final.md`; AK 6.7 erfüllt unter der amendierten Fassung (project-plan.md, Amendment 2026-01). Blockade aufgelöst — Schritt 6 ist mergebereit; externe Restnachweise (reale HSBC-Verifikation, AK-6.8-Außenkomponente) bleiben in `pending-verification.md` registriert.
