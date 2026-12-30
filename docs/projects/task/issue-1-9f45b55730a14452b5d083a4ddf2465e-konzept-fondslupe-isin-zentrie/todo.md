# Projekt-Tracking: Fondslupe

Basisbranch: `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie`

- [x] Branchprüfung
- [x] Verzeichnis/Tracking
- [x] Einstiegspunkt
- [x] Anforderung
- [x] Bestandsaufnahme
- [x] Projektplan
- [x] Offene Punkte — Nutzerentscheidungen vom 2026-12-29 eingearbeitet
- [x] Planprüfung — vierte unabhängige Prüfung am 2026-12-29: Projektplan vollständig (historische 17-Schritt-Fassung, archiviert als `project-plan-check.4.md`)
- [x] Planungscommit — `plan: Fondslupe-Projektplan und Nachweisrahmen`
- [x] Entwicklungsschritte-Tracking
- [x] Integrationsziel/Upstream-Abgleich — initialer Abgleich ohne Fortschritt dokumentiert
- [x] Verifikationsregister — initial leer angelegt
- [x] Anforderungserweiterung — Milestone-/Walking-Skeleton-Auslieferungsstrategie, AK 23 und Nutzerentscheidungen 8–12 in `requirement.md` eingearbeitet (2026-12-29)
- [x] Projektplan-Umplanung — 18 Implementierungs-Milestones mit eigenen Draft-PRs je Milestone, erste installierbare und MCP-aktualisierbare Pre-Release-Version in Schritt 3, ISIN-API-Vertrag in Schritt 5, erste reale Daten (HSBC) in Schritt 7, Linux-Zielinstallation in Schritt 18
- [x] Erneute Planprüfung — unabhängige Prüfung der Milestone-Fassung am 2026-12-29: Projektplan vollständig nach Korrektur von sechs Verweisfehlern aus der mechanischen Umnummerierung
- [x] Upgrade-/Sequenzierungs-ACs — neun Ergänzungen eingearbeitet (CLI `set-scopes`, Upgrade vorregistrierter ISIN in Schritt 7, Master-Schalter-Initialzustand, Issue-Nachholung, Reaktivierung verfrühter `unsupported`-Fälle, MCP-Scope-Upgrade, Bootstrap auf gefüllter Datenbank, UI-Übernahme bestehender Betriebsdaten) und fokussiert nachgeprüft: Projektplan vollständig
- [x] Anforderungserweiterung 2 — GitHub-Projects-Fortschrittsverwaltung (AK 22 ersetzt), konfigurierbares automatisches Self-Update (AK 24), produktive Linux-Einrichtung als eigener Milestone mit erstem produktivem MCP-Update (AK 25) und fortgesetzte produktive Update-Überwachung je Version (AK 26) in `requirement.md` eingearbeitet (2026-12-29)
- [x] Projektplan-Erweiterung — 19 Implementierungs-Milestones: neuer Schritt 8 (produktive Linux-Erstinstallation und erste produktive Update-Kette), Self-Update in Schritt 2, `Installierbare Version`-Ausweis je Schritt, Milestone-Release-Übersicht, GitHub-Projects-Gates ersetzen `status.html`; `steps.md` auf 19 Schritte regeneriert und `status.html` entfernt (2026-12-29)
- [x] Erneute fokussierte Planprüfung der Erweiterung — unabhängige Prüfung am 2026-12-29 (): zunächst lückenhaft mit drei punktuellen kaputt-Befunden (Zielschritt-18-Rest, fehlende Schritt-8-Abhängigkeit in Schritt 19, status.html-Rest in requirement.md) und zwei unbewiesen-Befunden; alle sechs Befunde einschließlich inventory.md-Hinweis korrigiert und maschinell nachverifiziert
- [x] GitHub-Project angelegt — Project #6 am User-Account (https://github.com/users/martin-stromberg/projects/6) mit Statusfeld `Schrittstatus` und 19 Schritt-Items, alle synchron zu `steps.md` auf `Offen`; Rücklesen verifiziert (2026-12-29)
- [x] GitHub-Project bereinigt — das eingebaute Feld `Status` trägt jetzt die vier Projekt-Statuswerte (Offen/In Arbeit/Fertig/Blockiert); alle 19 Item-Werte aus dem eigenen Feld `Schrittstatus` migriert und per Rücklesen verifiziert, danach `Schrittstatus` gelöscht. Grund: Das eingebaute Feld zeigte ungepflegt die Standardwerte (Todo), was wie ein falscher Projektstatus wirkte (2026-12-30)
- [ ] Entwicklungsschleife — wartet auf ausdrückliches Go des Auftraggebers
- [ ] Projektarchiv
- [ ] Aufräumen
- [ ] Abschlusscommit

## Einstiegspunkt

Die Planung ist in der Milestone-Fassung mit 19 Implementierungs-Milestones erweitert und wird erneut fokussiert geprüft: jeder Milestone erhält von seinem ersten Implementierungscommit an einen eigenen Draft-PR gegen `staging`; der Owner-Merge erzeugt das zugehörige Pre-Release. Der bestehende Draft-PR #2 ist die dokumentarische Planungsbaseline und enthält die geprüfte Planungsfassung. Fortsetzung nach dem ausdrücklichen Go für die Implementierung bei Schritt 1; unmittelbar vor Schrittbeginn sind `chain-evidence.md` und die leere `blocked.md`-Tabelle gemäß Projektplan zu erzeugen.

## Umgebungsreferenz

Laut Umgebungsbeschreibung der Entwicklungsmaschine, revisionierte lokale Beschreibung `Fondslupe.md` r4, geprüft am 2026-12-29; GitHub Projects ist darin als Projektverwaltungswerkzeug mit verifiziertem Zugriffsweg eingetragen. Inhalte werden nicht ins Repository kopiert. Die Linux-Zieltopologie (Fondslupe auf derselben Maschine wie der produktive FinanceManager, Reverse Proxy) ist entschieden, aber noch nicht aufgebaut; die lokale Umgebungsbeschreibung wird beim Aufbau fortgeschrieben.
