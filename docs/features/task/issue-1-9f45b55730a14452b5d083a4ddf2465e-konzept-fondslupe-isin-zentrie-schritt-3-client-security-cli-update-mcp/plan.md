# Umsetzungsplan — Schritt 3

## unbewiesen

- AK 3.15/3.16 bleiben externe Restnachweise: bereitgestellte Testinstanz, echtes Pre-Release des Schritt-3-Merges, späteres echtes Folge-Pre-Release, MCP-Registrierung beim Agenten und realer Meilenstein-Update-Nachweis.
- Die produktive Reverse-Proxy-/Forwarded-IP-Härtung ist nicht Gegenstand dieses Schrittes; die lokale Sicherheitssemantik wird dennoch vollständig bewiesen.

## kaputt

Keine bekannten.

## unbekannt

Keine offenen Punkte.

## Systemform und Pflichtstufe

Der Schritt ist Teil eines Dienstes mit Oberflächenanteil und erbt Pflichtstufe 1: unbeaufsichtigte Update-/Betriebsprozesse, zeitliche Korrektheit sofortiger Sperr-/Rotationswirkung, Wiederanlauf über persistente Client-/Auditdaten und mehrgliedrige Wirkung von CLI/HTTP/MCP über Authentifizierung, Scope-Entscheidung, Update-Orchestrierung, SQLite-Audit und spätere installationsexterne Nutzung. Für diesen Schritt sind lokale Sicherheits-/Integrationsnachweise plus registrierte externe Restnachweise der zulässige Umfang.

## Umgebungsreferenz

Geprüft: maschinenlokale Umgebungsbeschreibung Fondslupe, Revision r6, 2026-12-30. Repo-Artefakte nennen keine Infrastrukturdetails. Produktionsparitäts-Delta: lokale Hosttests und Windows-Entwicklungsprozess beweisen Sicherheitslogik, nicht IIS-/systemd-/Reverse-Proxy-Endverhalten; diese Deltas bleiben externe Restnachweise.

## Scope-Klärung

- Verarbeitungseinheit: maschineller Client als persistentes SQLite-Objekt einer Installation; Token als opakes 256-Bit-Geheimnis.
- Auslöser: lokaler CLI-Verwaltungsbefehl, HTTP-API-Aufruf oder MCP-Streamable-HTTP-Protokollaufruf.
- Wirkung: berechtigte Update-Status-/Prüf-/Auslöse-/Verlaufsantwort oder einheitliche Ablehnung; jede maschinelle Nutzung persistent auditiert.
- Noch nicht vorhandene Objekte: Clients, Scopes, IP-Regeln und Auditzeilen werden durch Migration/CLI erzeugt; es gibt keinen impliziten ersten Netz-Client.
- Scope-Ausschlüsse (durch Projektplan bestätigt): keine UI-Clientverwaltung, keine Benutzeranmeldung, keine entfernte Clientverwaltungs-API, keine Datenanalyse-/Operations-MCP-Werkzeuge, kein OAuth2/JWT-Apparat, keine echten Release-/Testinstanznachweise im lokalen Abschluss.

## Architektur

1. **Persistenzmigration 0003**: Tabellen `clients`, `client_scopes`, `client_ip_rules` und `client_audit_events`. Token nur als SHA-256-Hash der 32 Zufallsbytes; Status `active`/`revoked`; optionale Löschung wird als nicht mehr authentifizierbarer Zustand/`deleted` geführt, damit Audit-Historie erhalten bleibt. Indizes auf Status/Hash/Auditzeit.
2. **Tokenkern**: `ClientTokenService` erzeugt 32 Bytes mit `RandomNumberGenerator`, Base64URL-kodiert mit Produktpräfix, hasht mit SHA-256 und vergleicht mit `CryptographicOperations.FixedTimeEquals`. Der Klartext verlässt den Kern ausschließlich als Rückgabe der einmaligen Erzeugung/Rotation.
3. **Verwaltungskern**: `ClientAdministrationService` implementiert create/list/set-scopes/revoke/delete/rotate, validiert Scope-Namen gegen die serverseitige Matrix und schreibt Audit. `set-scopes` besitzt getrennte add/remove-Operationen und verändert nicht genannte Scopes nicht. Rotation ersetzt den Hash atomar und auditiert beide Seiten ohne Klartext.
4. **Authentifizierung/Autorisierung**: `ClientAccessService` ist die einzige fachliche Prüfstelle für HTTP und MCP. Sie extrahiert Bearer-Token, hasht, prüft konstantzeitig, liest Clientstatus/IP/Scopes frisch aus SQLite bei jeder Anfrage, erzwingt CIDR/exakte IP-Regeln, aktualisiert `last_used_utc` nur bei erfolgreicher Authentifizierung und schreibt erlaubte sowie abgelehnte Audits mit Oberfläche, Endpunkt, UTC, Client (soweit eindeutig), Ergebnis und Grund. Keine Antwort enthält Tokenmaterial.
5. **CLI vor Webhost**: Erkennt `Program.cs` die Befehlsform `clients ...`, wird kein Webhost gestartet. `ClientCommandLineRunner` nutzt lokale Konfiguration/Datenbank direkt und gibt maschinell überprüfbare, tokenarme Ausgaben aus. Nur create/rotate geben das neue Token einmal aus. `list` zeigt niemals Hash/Token. Der Befehl öffnet keinen Socket und ist damit kein entfernter Verwaltungszugang.
6. **HTTP-Update-API**: Minimal-Endpunkte `/api/update/status`, `/check`, `/apply`, `/history` erhalten einen gemeinsamen Endpoint-Filter/Route-Group-Guard für `update:control`. Status/Check/History delegieren direkt. Für fachliches „Update auslösen“ wird die Orchestrierung um eine manuell getriggerte kontinuierliche Download→Apply-Komposition erweitert, ohne Bibliotheks-, Lock- oder Rollbackverhalten zu duplizieren; dieselbe Sperre und Auditierung gelten.
7. **MCP**: Offizielles `ModelContextProtocol.AspNetCore` mit Streamable HTTP. Ein einziger Endpunkt (z. B. `/mcp`) registriert nur die vier Update-Tools. Vor dem MCP-Transport erzwingt derselbe `ClientAccessService` Token+`update:control`; die Tools rufen dieselbe Update-Fassade wie HTTP. Toolfehler werden maschinell lesbar ohne Token oder interne Infrastrukturdetails zurückgegeben.
8. **Scope-/Endpoint-Registry**: Zentrale Matrix aller sechs Scopes und Endpunktgruppen. Operations- und Datengruppen sind benannt, aber in diesem Schritt nicht exponiert; allein die explizite Scope-Zuordnung kann spätere Gruppen öffnen. `admin` impliziert weder `update:control` noch Operations- oder Datenrechte.
9. **Konfiguration/Logs**: Keine Token in Konfiguration. Logging erfolgt ohne Authorization-Header und ohne Tokenwerte. Tests scannen Datenbank, Audit und Testausgaben auf erzeugte Klartexte.

## Akzeptanzszenarien und Testzuordnung

- Token-/Persistenz: erzeugtes Token hat 256 Bit Ausgangsmaterial, DB enthält nur Hash, erneutes `list`/Audit/Antworten enthalten Klartext nicht (3.1, 3.7).
- Rotation/Sperrung/Löschung: Anfrage erfolgreich, Rotation/Sperrung/Löschung, unmittelbar nächste Anfrage mit altem/neuem bzw. gesperrtem Token entsprechend abgelehnt/akzeptiert (3.2).
- Scope-Negativmatrix: fehlender Scope, `admin` ohne Update-Scope, unbekannter Scope und Altclients ohne neue Gruppen werden abgelehnt (3.3, 3.9).
- IP-Matrix: exakte IPv4/IPv6 und CIDR zulässig, falsche IP sowie fehlende IP bei Regeln abgelehnt; Änderung wirkt ohne Rotation (3.4).
- HTTP/MCP-Konsistenz: gleiche Tokens und Clients erhalten an beiden Oberflächen dieselben Entscheidungen, Audit-Surface unterscheidet `http`/`mcp` (3.5, 3.6, 3.11).
- CLI: create/list/set-scopes/revoke/rotate gegen temporäre SQLite-Datenbank; keine Netzwerkverwaltungsroute; einmalige Tokenanzeige (3.8, 3.14).
- Update-API: Status/Check/Apply/History gegen kontrolliertes Orchestrations-Double bzw. lokale Update-Fake; parallele Auslösungen ergeben eine Ausführung plus Lockablehnung; alle Endpunkte verlangen Scope (3.10, 3.13).
- MCP-Protokoll: initialize/tools-list zeigt exakt `update.status`, `update.check`, `update.apply`, `update.history`; tools/call liefert konsistente Ergebnisse; Datenanalyse-/Operations-Tools fehlen (3.11, 3.12).
- End-to-End: CLI provisioniert `update:control`; HTTP und MCP führen Status/Check/Apply/History in kurzer Sequenz aus; Audit vollständig und ohne Klartext; beschädigte Release-Antwort bleibt stabiler Updatefehler statt Sicherheitsumgehung (3.13).

## Kettenmatrix C1–C7 und diesen Schritt berührende Glieder

|| Glied / Übergang | Besitzerrolle | Beobachtbarkeit / Ausfallsignatur | Beweisweg in Schritt 3 | Status |
|---|---|---|---|---|
| A2 | Anwendung startet/migriert vor erster Anfrage | Laufzeit/Persistenz | Startfehler oder fehlende Migration 0003 | Host-/Realfausführung plus Migrationstest | geplant lokal |
| C1 | Betreiber legt initialen Client vor UI an | Administration/Ersteinrichtung | CLI fehlt, entfernt erreichbar oder unauditiert | CLI-Prozess- und Route-Negativtests | geplant lokal |
| C2 | 256-Bit-Token entsteht, nur Hash wird gespeichert | Client-Sicherheit | Klartext in DB/Log, schwache Entropie | Entropie-/Persistenz-/Ausgabescan | geplant lokal |
| C3 | Einmalige Klartextanzeige; Hash/Scopes/IP/Status persistent | Client-Sicherheit/Administration | wiederholte Anzeige oder implizite Rechte | CLI-/Persistenztests und Scope-Negativmatrix | geplant lokal |
| C4 | Token erreicht HTTP oder MCP | HTTP-/MCP-Oberfläche | divergente Regeln oder zweite Tokenwelt | gemeinsame Kern- und Konsistenztests | geplant lokal |
| C5 | Hash, Sperre, Rotation, IP, Scope werden jede Anfrage frisch geprüft | Sicherheitsinfrastruktur | verzögerter Widerruf, altes Token gültig | unmittelbare Sequenz- und Paralleltests | geplant lokal |
| C6 | Ausführung erzeugt vollständiges Audit inklusive letzter Nutzung | Auditierung | Auditlücke oder falsche Zuordnung | DB-Abgleich erlaubter/abgelehnter HTTP/MCP/CLI-Ereignisse | geplant lokal |
| C7 | Berechtigter Client erhält Wirkung, unberechtigter wird abgelehnt | API/MCP | Scope-Eskalation/Inkonsistenz | Berechtigungsmatrix-End-to-End | geplant lokal |
| G1/G2 | Update-Orchestrierung bleibt gesperrt/rollbackfähig | Update-Kern | Umgehung der Schritt-2-Sperre oder parallele Installation | parallele HTTP/MCP-Auslösetests, Fake-Release-Fehler | geplant lokal |
| Extern C4/C7 Testinstanz | registrierter Agent nutzt MCP real | externer Betrieb | MCP nicht registrierbar/kein echtes Update | AK 3.15/3.16 | unbewiesen extern |

## Fehler-Injektionen

Lokal geplant: falscher Token, direkt manipulierter Hash in SQLite, altes Token nach Rotation, Sperrung zwischen zwei Anfragen, Löschung, nicht erlaubte IP, fehlende IP-Information bei Regeln, unbekannter Scope bei Provisionierung, rotationsnahe Parallelanfragen, parallele Update-Auslösung über HTTP und MCP, Update ohne `update:control`, beschädigte Release-Antwort während MCP-gesteuerter Prüfung und Prozessabbruch vor Installation (Letzteres als bestehender Schritt-2-Regressionstest; keine Umbauung). Nicht anwendbar: echte Emittenten-/GitHub-Netzfehler, weil Tests netzunabhängig bleiben und diese Sicherheitsinfrastruktur keine externe Fachquelle kontaktiert.

## Kalenderzeit-Gatter

Nicht anwendbar. „Sofort“ wird durch unmittelbar aufeinanderfolgende Anfragen in derselben kurzen realen Testsequenz bewiesen; passive Langzeitwartung ist für diesen Schritt nicht gefordert.

## Sonde/Alarm

Keine neue unbeaufsichtigte Fachkette mit Sonde in diesem Schritt; der schützende Endpunkt verändert nur die Zugriffsbedingungen der bereits bestehenden Update-Orchestrierung. Diese Nichtanwendbarkeit ist begründet, weil die Sondenkette erst in Schritt 10 entsteht. Die Auth-Infrastruktur erhält stattdessen vollständige negative und positive Auditnachweise.

## Stabilitätsbilanz

Berührt: `Program.cs`, Migrationen, Update-Orchestrierungsgrenze, Paketabhängigkeiten, Installations-/Betriebsdoku und Tests. Fortbestandsnachweise: `/health` bleibt unauthentifiziert erreichbar; sämtliche 88 bestehenden .NET-Tests und 22 Node-Tests bleiben grün; Lock-/Rollback-Tests aus Schritt 2 werden nicht verwässert; keine Fachdatenänderung durch abgelehnte Requests; andere Clients bleiben bei Rotation/Sperrung eines Clients unverändert; Migrationen 0001/0002 bleiben append-only.

## Implementierungsschritte

1. Lifecycle-Artefakte committen/pushen und Draft-PR gegen den Schritt-2-Accumulation-Branch eröffnen.
2. MCP-Paketabhängigkeit evaluieren, Migration 0003, Client-Modell/Token-/IP-/Auditkern implementieren.
3. CLI-Runner und Befehle implementieren.
4. Gemeinsame HTTP/MCP-Schutzschicht, Update-HTTP-Endpunkte und manuelle kontinuierliche Apply-Komposition in der Orchestrierungsgrenze implementieren.
5. MCP-Server mit exakt vier Update-Tools registrieren und Protokolltests aufbauen.
6. Umfassende Sicherheits-, Parallelitäts-, CLI-, HTTP-/MCP-Konsistenz- und End-to-End-Tests ergänzen.
7. Betriebsdoku/Hilfe/README/Release Notes aktualisieren; Paket-CLI-Smoke ergänzen oder nachweisen.
8. Reviews, Lizenzprüfung, Format, dotnet/node-Tests, reale lokale End-to-End-Ausführung und PR-Checks; externe Restnachweise registrieren.

## Offene Punkte

Keine.
