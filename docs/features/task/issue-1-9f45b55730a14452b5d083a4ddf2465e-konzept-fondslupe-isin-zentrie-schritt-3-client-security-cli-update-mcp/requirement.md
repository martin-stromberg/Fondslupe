# Anforderung: Schritt 3 — Einheitliche Client-Sicherheit, CLI-Provisionierung, geschützte Update-API und MCP-Updatezugang

Anforderungstyp: Feature-Wunsch  
Herkunft: Projektplan, Schritt 3, einschließlich projektübergreifender Gates, datierter Amendments und Verifikationsgrundsätze

## unbewiesen

- AK 3.15 und AK 3.16 erfordern die bereitgestellte Testinstanz sowie echte aufeinanderfolgende Pre-Releases und sind aus diesem Entwicklungslauf nicht lokal beweisbar; sie bleiben externe Restnachweise.
- Die endgültige MCP-Registrierung beim Agenten ist ein externes Betriebsereignis und wird nicht durch lokale Protokolltests ersetzt.

## kaputt

Keine bekannten Ausgangsmängel; Schritt 2 ist als fachlich korrigierter, aber noch nicht owner-gemergter Ausgangsbestand vorgegeben.

## unbekannt

Keine offenen fachlichen oder technischen Punkte. Die verbindliche MCP-Bibliothek wird vor Implementierung gegen die verfügbare offizielle .NET-SDK-Version konkret verifiziert; Lizenzprüfung ist Pflichtartefakt dieses Schritts.

## Ausgangslage

Schritt 2 liefert eine .NET-10/ASP.NET-Core-Anwendung mit SQLite-Migrationen 0001/0002, `/health` als einzigem ungeschütztem Endpunkt, persistenter Update-Orchestrierung über `msTools.Updater` 0.11.0-rc.8, prozessübergreifender Sperre, rollbackfähigen Installationsskripten und 88/88 .NET- sowie 22/22 Node-Tests. Es existiert bewusst noch keine ungeschützte produktive Update-Steuerung. Die Blazor-Oberfläche ist Grundgerüst ohne Clientverwaltung; Benutzer- und Clientwelten sind noch nicht implementiert.

## Ziel

Eine einzige maschinelle Client-Sicherheits- und Auditinfrastruktur schützt HTTP-API und MCP-Endpunkt identisch. Clients sind von Benutzern strikt getrennt und besitzen Status, Scopes, optionale IP-Einschränkungen, Erstellungs-/Rotationsdaten und Nutzungsinformationen. Tokens werden mit 256 Bit Entropie opak erzeugt, genau einmal im Klartext angezeigt, serverseitig ausschließlich als Hash gespeichert und konstantzeitig geprüft. Rotation invalidiert das alte Token sofort; Sperrung und Löschung wirken bei der nächsten Anfrage. Die Scope-Matrix umfasst `data:read`, `analysis:read`, `update:control`, `operations:read`, `operations:control` und `admin` ohne implizite Rechte; neue Endpunktgruppen bleiben für bestehende Clients gesperrt.

Ein kopfloser, nur lokaler CLI-Verwaltungsweg in derselben Serveranwendung stellt vor der UI `create`, `list`, `set-scopes`, `revoke` und `rotate` bereit. Die Update-Endpunkte `GET /api/update/status`, `POST /api/update/check`, `POST /api/update/apply` und `GET /api/update/history` erfordern `update:control` und delegieren an die Orchestrierung aus Schritt 2. Derselbe Schutz gilt für den MCP-Streamable-HTTP-Endpunkt mit den Werkzeugen `update.status`, `update.check`, `update.apply` und `update.history`. Datenanalyse- und Operations-MCP-Werkzeuge werden nicht eingeführt. Jede erlaubte und abgelehnte maschinelle Nutzung wird ohne Token-Klartext mit Client-Identität, Zeitpunkt und Endpunkt auditiert; Audit umfasst auch die CLI-Provisionierung.

## Verbindliche Akzeptanzkriterien

- 3.1 Token-Entropie, ausschließliche Hash-Persistenz, konstantzeitiger Vergleich und keine wiederholte Klartextausgabe in Datenbank, Logs oder Antworten.
- 3.2 Sofortige Wirkung von Rotation, Sperrung und Löschung ab der nächsten Anfrage.
- 3.3 Klare Ablehnung fehlender Scopes; neue Endpunktgruppen sind für bestehende Clients standardmäßig gesperrt.
- 3.4 Optionale IP-Einschränkungen werden erzwungen und wirken ohne Token-Rotation.
- 3.5 HTTP und MCP verwenden denselben Authentifizierungs-/Autorisierungsvertrag und dieselbe Tokenwelt.
- 3.6 Vollständige Auditierung erlaubter und abgelehnter Zugriffe ohne Klartext-Token.
- 3.7 Repository und Testausgaben enthalten keine echten Token oder maschinenspezifischen Zugangsdaten.
- 3.8 CLI-Clientverwaltung vor der UI: `create`, `list`, einzelnes Setzen/Entziehen über `set-scopes`, `revoke`, `rotate`; einmalige Tokenanzeige; nur lokaler Dateizugriff; kein entfernter Verwaltungszugang.
- 3.9 Getrennte serverseitige Rechte `operations:read` und `operations:control`; reines Leserecht kann nicht quittieren; Operations-Gruppen bleiben für Altclients gesperrt.
- 3.10 Alle vier Update-HTTP-Endpunkte erfordern `update:control`, lehnen unberechtigte/widerrufene/gesperrte Clients einheitlich auditiert ab und bilden die Orchestrierung aus Schritt 2 maschinell lesbar ab.
- 3.11 MCP über Streamable HTTP mit denselben vier Update-Werkzeugen, demselben Token-, Scope-, Fehler- und Auditverhalten.
- 3.12 Keine Datenanalyse-/Operations-MCP-Werkzeuge in diesem Schritt bzw. nachweislich gesperrt; spätere Ergänzung ohne Änderung an Tokenwelt, Transport oder Clientmodell.
- 3.13 Realistischer lokaler End-to-End-Pfad: CLI-Provisionierung mit `update:control`, Status-/Prüf-/Auslöseabläufe über HTTP und MCP konsistent, parallele Auslösungen kontrolliert, vollständige Auditierung ohne Token-Klartext.
- 3.14 CI-Paket enthält das funktionsfähige CLI-Werkzeug; öffentliche Betriebsdoku beschreibt Provisionierung, MCP-Registrierung und Update-Steuerung abstrakt.
- 3.15 Externe Testinstanz: freigegebene Version installiert, Agenten-Client provisioniert, MCP registriert, `update.status`/`update.check` liefern echte Antworten.
- 3.16 Externer Milestone-Update-Nachweis zwischen zwei echten Pre-Releases über MCP inklusive Backup, kontrolliertem Neustart, Health-/Versionsnachweis und erhaltener Konfiguration/Clients/Auditdaten.

## Betriebsnachweise und Grenzen

Fehler-Injektionen: falscher Token, manipulierter Hash, altes Token nach Rotation, Sperrung zwischen zwei Anfragen, nicht erlaubte oder fehlende IP, unbekannter Scope, rotationsnahe Parallelanfragen, parallele HTTP-/MCP-Updates, fehlendes `update:control`, beschädigte Release-Antwort während MCP-Prüfung und Prozessabbruch vor Installation. Kein Kalenderzeit-Gatter; „sofort“ wird durch kurze aufeinanderfolgende reale Anfragen bewiesen. Emittenten-/GitHub-Netzfehler sind als Injektion dieser Sicherheitsinfrastruktur nicht anwendbar; die Release-Quelle bleibt in automatisierten Tests eine lokale Fälschung. Öffentliches Repository bleibt frei von Infrastrukturdetails und echten Zugangsdaten.
