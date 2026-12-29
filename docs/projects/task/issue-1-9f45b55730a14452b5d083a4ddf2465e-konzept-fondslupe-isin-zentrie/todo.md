# Projekt-Tracking: Fondslupe

Basisbranch: `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie`

- [x] Branchprüfung
- [x] Verzeichnis/Tracking
- [x] Einstiegspunkt
- [x] Anforderung
- [x] Bestandsaufnahme
- [x] Projektplan
- [x] Offene Punkte — Nutzerentscheidungen vom 2026-12-29 eingearbeitet
- [x] Planprüfung — vierte unabhängige Prüfung am 2026-12-29: Projektplan vollständig
- [x] Planungscommit — `plan: Fondslupe-Projektplan und Nachweisrahmen`
- [x] Entwicklungsschritte-Tracking
- [x] Integrationsziel/Upstream-Abgleich — initialer Abgleich ohne Fortschritt dokumentiert
- [x] Verifikationsregister — initial leer angelegt
- [x] Anforderungserweiterung — Milestone-/Walking-Skeleton-Auslieferungsstrategie, AK 23 und Nutzerentscheidungen 8–12 in `requirement.md` eingearbeitet (2026-12-29)
- [ ] Projektplan-Umplanung — Umstellung auf 18 Implementierungs-Milestones mit eigenen Draft-PRs je Milestone, früher installierbarer Walking-Skeleton-Version in Schritt 3 und Linux-Zielinstallation in Schritt 18
- [ ] Erneute Planprüfung — bisheriger Prüfbericht wird als `project-plan-check.4.md` archiviert, die umgeplante Fassung wird unabhängig erneut geprüft
- [ ] Entwicklungsschleife
- [ ] Projektarchiv
- [ ] Aufräumen
- [ ] Abschlusscommit

## Einstiegspunkt

`requirement.md`, `inventory.md` und `project-plan.md` sind erstellt. Die Nutzerentscheidungen sind eingearbeitet. Der Projektplan wurde nach der Nutzerentscheidung vom 2026-12-29 auf eine Walking-Skeleton-/Milestone-Auslieferung umgestellt: 18 Implementierungs-Milestones mit jeweils eigenem Draft-PR gegen `staging`, erste installierbare und MCP-aktualisierbare Pre-Release-Version bereits in Schritt 3, ISIN-API-Vertrag in Schritt 5, erste reale Daten (HSBC) in Schritt 7, Linux-Zielinstallation auf der FinanceManager-Maschine in Schritt 18. Nach der erneuten Planprüfung folgen Aktualisierung des Planungsstands im Draft-PR #2 und anschließend das Warten auf das ausdrückliche Go für die Implementierung. Unmittelbar vor Schrittbeginn sind `chain-evidence.md` und die leere `blocked.md`-Tabelle gemäß Projektplan zu erzeugen.

## Umgebungsreferenz

Laut Umgebungsbeschreibung der Entwicklungsmaschine, revisionierte lokale Beschreibung `Fondslupe.md` r2, geprüft am 2026-12-29. Inhalte werden nicht ins Repository kopiert. Die Linux-Zieltopologie (Fondslupe auf derselben Maschine wie der produktive FinanceManager, Reverse Proxy) ist entschieden, aber noch nicht aufgebaut; die lokale Umgebungsbeschreibung wird beim Aufbau fortgeschrieben.
