# Entwicklungsschritte – Projekt Fondslupe

Branch: `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie`

| # | Titel | Abhängigkeiten | Branch | Status | Verifikation |
|---|-------|----------------|--------|--------|--------------|
| 1 | Auslieferungs- und Betriebsgrundgerüst mit Health | Keine | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-1-auslieferungs-betriebsgrundgeruest` | Offen | ungeprüft |
| 2 | Persistenter Kopfkern und Update-Orchestrierung | 1 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-2-persistenz-update-orchestrierung` | Offen | ungeprüft |
| 3 | Snapshot-, Validierungs- und Zustandskern | 1, 2 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-3-snapshot-validierungskern` | Offen | ungeprüft |
| 4 | Einheitliche Client-Sicherheits- und Auditinfrastruktur | 1, 2 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-4-client-sicherheit-audit` | Offen | ungeprüft |
| 5 | Adapter-SPI und HSBC-Verifikationsadapter | 3 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-5-adapter-spi-hsbc` | Offen | ungeprüft |
| 6 | ISIN-API mit Lazy Loading und ehrlichen Zuständen | 3, 4, 5 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-6-isin-api-lazy-loading` | Offen | ungeprüft |
| 7 | Automatische Adapter-Issue-Meldung | 6 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-7-adapter-issue-automatik` | Offen | ungeprüft |
| 8 | Historie- und Änderungs-Endpunkte | 6 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-8-historie-aenderungs-endpunkte` | Offen | ungeprüft |
| 9 | iShares-Adapter mit Produkt-ID-Cache | 5, 6 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-9-ishares-produkt-id-cache` | Offen | ungeprüft |
| 10 | Spiegelquellen-Adapter für JPMorgan und BNP mit Teildeckung | 5, 6 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-10-spiegelquellen-jpmorgan-bnp` | Offen | ungeprüft |
| 11 | Tägliche Aktualisierung, Master-Schalter und Adapter-Gesundheit | 6, 8, 9, 10 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-11-tageslauf-master-schalter` | Offen | ungeprüft |
| 12 | Betriebsüberwachung, selbstausgelöste Sonde und unabhängiger Watchdog | 11 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-12-sonde-watchdog` | Offen | ungeprüft |
| 13 | MCP-Endpunkt für Daten- und Updatezugang | 2, 4, 6, 8, 11, 12 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-13-mcp-endpunkt` | Offen | ungeprüft |
| 14 | Weboberfläche — Bootstrap und Benutzerverwaltung | 1, 2, 4 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-14-ui-bootstrap-benutzer` | Offen | ungeprüft |
| 15 | Weboberfläche — Client-, Rechte-, ISIN- und Betriebsverwaltung | 4, 11, 12, 13, 14 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-15-ui-verwaltung` | Offen | ungeprüft |
| 16 | Weboberfläche — Update-Transparenz und Skill-Paket | 2, 13, 14, 15 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-16-ui-update-skillpaket` | Offen | ungeprüft |
| 17 | Reale Endverifikation, Installationshärtung und Projektabschluss | 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 | `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-17-endverifikation-projektabschluss` | Offen | ungeprüft |

## Hinweis

`chain-evidence.md` und die leere Blockaden-/Wartebedingungen-Tabelle `blocked.md` werden gemäß Projektplan unmittelbar vor Beginn von Schritt 1 erzeugt. Sie sind nicht Teil des Planungscommits, weil Schritt 1 noch nicht begonnen hat.
