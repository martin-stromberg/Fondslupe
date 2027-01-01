# Entwicklungsschritte – Projekt Fondslupe

Branch: `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie`

| # | Titel | Abhängigkeiten | Branch | Status | Verifikation |
|---|-------|----------------|--------|--------|--------------|
| 1 | Auslieferungs- und Betriebsgrundgerüst mit Health | Keine | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-1-auslieferungs-betriebsgrundgeruest` | Fertig | ungeprüft |
| 2 | Persistenter Kopfkern und Update-Orchestrierung | 1 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-2-persistenz-update-orchestrierung` | Fertig | ungeprüft |
| 3 | Einheitliche Client-Sicherheit, CLI-Provisionierung, geschützte Update-API und MCP-Updatezugang | 1, 2 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-3-client-security-cli-update-mcp` | Fertig | ungeprüft |
| 4 | Snapshot-, Validierungs- und Zustandskern | 1, 2 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-4-snapshot-validierungskern` | Fertig | ungeprüft |
| 5 | ISIN-API-Vertrag ohne echte Emittentenabrufe | 1, 2, 3, 4 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-5-isin-api-vertrag` | Fertig | ungeprüft |
| 6 | Adapter-SPI und HSBC-Verifikationsadapter | 4 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-6-adapter-spi-hsbc` | Fertig (Merge-Commit `3d7a5da`, 2027-01-01) | ungeprüft |
| 7 | ISIN-API mit Lazy Loading und ehrlichen Zuständen | 3, 4, 5, 6 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-7-isin-api-lazy-loading` | Fertig (Merge-Commit `20b9979`, 2027-01-01) | ungeprüft |
| 8 | Produktive Linux-Erstinstallation und erste produktive Update-Kette | 1, 2, 3, 7 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-8-produktive-linux-erstinstallation` | In Arbeit | ungeprüft |
| 9 | Tägliche Aktualisierung, Master-Schalter und Adapter-Gesundheit | 6, 7 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-9-tageslauf-master-schalter` | Offen | ungeprüft |
| 10 | Betriebsüberwachung, selbstausgelöste Sonde und unabhängiger Watchdog | 2, 3, 7, 9 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-10-sonde-watchdog` | Offen | ungeprüft |
| 11 | Historie- und Änderungs-Endpunkte | 4, 7 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-11-historie-aenderungs-endpunkte` | Offen | ungeprüft |
| 12 | Automatische Adapter-Issue-Meldung | 5, 7 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-12-adapter-issue-automatik` | Offen | ungeprüft |
| 13 | iShares-Adapter mit Produkt-ID-Cache | 6, 7, 9 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-13-ishares-produkt-id-cache` | Offen | ungeprüft |
| 14 | Spiegelquellen-Adapter für JPMorgan und BNP mit Teildeckung | 6, 7, 9, 13 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-14-spiegelquellen-jpmorgan-bnp` | Offen | ungeprüft |
| 15 | MCP-Datenzugang und Datenanalyse | 3, 10, 11, 13, 14 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-15-mcp-datenzugang-analyse` | Offen | ungeprüft |
| 16 | Weboberfläche — Bootstrap und Benutzerverwaltung | 1, 2, 3 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-16-ui-bootstrap-benutzer` | Offen | ungeprüft |
| 17 | Weboberfläche — Client-, Rechte-, ISIN- und Betriebsverwaltung | 3, 5, 9, 10, 16 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-17-ui-verwaltung` | Offen | ungeprüft |
| 18 | Weboberfläche — Update-Transparenz und Skill-Paket | 2, 3, 16, 17 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-18-ui-update-skillpaket` | Offen | ungeprüft |
| 19 | Reale Endverifikation, produktive Gesamtkette, Installationshärtung und Projektabschluss | 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-19-endverifikation-projektabschluss` | Offen | ungeprüft |

## Hinweis

Der Projektfortschritt wird zusätzlich über das projektbezogene GitHub-Project veröffentlicht: https://github.com/users/martin-stromberg/projects/6 — je Entwicklungsschritt ein Projekt-Item mit synchronem Status im Feld `Status` (Offen/In Arbeit/Fertig/Blockiert) und Verweis auf den zugehörigen Milestone-Pull-Request. Das anfangs zusätzlich angelegte eigene Feld `Schrittstatus` wurde am 2026-12-30 nach Migration aller Werte in das eingebaute Feld gelöscht, damit nur noch ein Statusfeld existiert. `steps.md` bleibt die lokale Wiederaufnahmequelle.

`chain-evidence.md` und die leere Blockaden-/Wartebedingungen-Tabelle `blocked.md` werden gemäß Projektplan unmittelbar vor Beginn von Schritt 1 erzeugt. Sie sind nicht Teil des Planungscommits, weil Schritt 1 noch nicht begonnen hat.
