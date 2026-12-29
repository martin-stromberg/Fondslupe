# Entwicklungsschritte – Projekt Fondslupe

Branch: `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie`

| # | Titel | Abhängigkeiten | Branch | Status | Verifikation |
|---|-------|----------------|--------|--------|--------------|
| 1 | Auslieferungs- und Betriebsgrundgerüst mit Health | Keine | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-1-auslieferungs-betriebsgrundgeruest` | Offen | ungeprüft |
| 2 | Persistenter Kopfkern und Update-Orchestrierung | 1 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-2-persistenz-update-orchestrierung` | Offen | ungeprüft |
| 3 | Einheitliche Client-Sicherheit, CLI-Provisionierung, geschützte Update-API und MCP-Updatezugang | 1, 2 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-3-client-security-cli-update-mcp` | Offen | ungeprüft |
| 4 | Snapshot-, Validierungs- und Zustandskern | 1, 2 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-4-snapshot-validierungskern` | Offen | ungeprüft |
| 5 | ISIN-API-Vertrag ohne echte Emittentenabrufe | 1, 2, 3, 4 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-5-isin-api-vertrag` | Offen | ungeprüft |
| 6 | Adapter-SPI und HSBC-Verifikationsadapter mit Lazy Loading | 3, 4, 5 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-6-adapter-spi-hsbc-lazy` | Offen | ungeprüft |
| 7 | Tägliche Aktualisierung, Master-Schalter und Adapter-Gesundheit | 6 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-7-tageslauf-master-schalter` | Offen | ungeprüft |
| 8 | Betriebsüberwachung, selbstausgelöste Sonde und unabhängiger Watchdog | 2, 3, 7 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-8-sonde-watchdog` | Offen | ungeprüft |
| 9 | Historie- und Änderungs-Endpunkte | 4, 6 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-9-historie-aenderungs-endpunkte` | Offen | ungeprüft |
| 10 | Automatische Adapter-Issue-Meldung | 5, 6 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-10-adapter-issue-automatik` | Offen | ungeprüft |
| 11 | iShares-Adapter mit Produkt-ID-Cache | 6, 7 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-11-ishares-produkt-id-cache` | Offen | ungeprüft |
| 12 | Spiegelquellen-Adapter für JPMorgan und BNP mit Teildeckung | 6, 7, 11 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-12-spiegelquellen-jpmorgan-bnp` | Offen | ungeprüft |
| 13 | MCP-Datenzugang und Datenanalyse | 3, 8, 9, 11, 12 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-13-mcp-datenzugang-analyse` | Offen | ungeprüft |
| 14 | Weboberfläche — Bootstrap und Benutzerverwaltung | 1, 2, 3 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-14-ui-bootstrap-benutzer` | Offen | ungeprüft |
| 15 | Weboberfläche — Client-, Rechte-, ISIN- und Betriebsverwaltung | 3, 5, 7, 8, 14 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-15-ui-verwaltung` | Offen | ungeprüft |
| 16 | Weboberfläche — Update-Transparenz und Skill-Paket | 2, 3, 14, 15 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-16-ui-update-skillpaket` | Offen | ungeprüft |
| 17 | Reale Endverifikation, Linux-Zielinstallation, Installationshärtung und Projektabschluss | 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-17-endverifikation-linux-projektabschluss` | Offen | ungeprüft |

## Hinweis

`chain-evidence.md` und die leere Blockaden-/Wartebedingungen-Tabelle `blocked.md` werden gemäß Projektplan unmittelbar vor Beginn von Schritt 1 erzeugt. Sie sind nicht Teil des Planungscommits, weil Schritt 1 noch nicht begonnen hat.
