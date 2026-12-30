# Code-Review — Schritt 3

## unbewiesen

- Dieses Review entstand im selben Entwicklungslauf und ist keine unabhängige Instanz. Es wurde trotzdem als eigene Prüfrolle gegen Enddiff, Sicherheitsgrenzen, Fehlerpfade, Testseams und öffentliche Repository-Hygiene ausgeführt.
- Zum Zeitpunkt der ersten Artefakterstellung lag der PR-CI-Nachweis noch nicht vor. Inzwischen ist er für den Implementierungscommit `32229a7` im Lauf `52818339326` vollständig erfolgreich; lokale Build-/Test-/Formatnachweise und die CI-Einzelheiten sind in `test-results.md` dokumentiert.

## kaputt

Keine bekannten kaputten Codepfade im Endstand.

## unbekannt

Keine offenen technischen Fragen.

## Ergebnis

**Status:** Bestanden; keine bekannten verbleibenden Implementierungsdefekte.

## Architekturprüfung

- **Trennung der Verantwortlichkeiten:** `ClientSecurityStore` enthält nur Client-/Token-/Audit-Persistenz. `ProtectedUpdateEndpoints` und `UpdateMcpTools` besitzen keine eigene Updatefachlogik und delegieren an `UpdateOrchestrationService`. `ClientCommandLineRunner` verwaltet Clients lokal über dieselbe Store-Implementierung und öffnet keine entfernte Verwaltungsfläche.
- **Fail-closed-Reihenfolge:** MCP wird in `Program.cs` vor dem eigentlichen `MapMcp` durch denselben Guard geschützt. Damit können selbst MCP-Protokolloperationen wie `initialize` oder `tools/list` nicht unauditiert und unautorisiert in die Bibliothek gelangen.
- **Keine impliziten Rechte:** Die Scopeprüfung ist exakt. `admin`, `operations:*`, `data:read` und `analysis:read` implizieren nicht `update:control`. Das ist für künftige Endpunkte sicher, weil neue Gruppen nicht automatisch in vorhandene Scopemengen fallen.
- **Update-Serialisierung:** HTTP und MCP ändern die Schritt-2-Orchestrierung nicht semantisch. Parallele Auslöser treffen dieselbe kontinuierliche Sperre. Manuelle Ketten verwenden korrekt `TriggerKind.Manual` statt fälschlich automatischer Auslöser.
- **Persistenz:** Migration 0003 ist additive, idempotent und getrennt von der Update-Orchestrierung. Tokenklartext ist kein persistenter Zustand.

## Sicherheitsprüfung

- **Token:** 32 Bytes kryptografischer Zufall, base64url-kodiert, mit erkennbarem Präfix. SHA-256-Hashpersistenz und `CryptographicOperations.FixedTimeEquals` sind korrekt verwendet. SQLite-Parameter sind parametrisiert; keine String-SQL-Injektion.
- **Rotation/Revoke:** Rotation erzeugt ein neues Token und aktualisiert den Hash in derselben Store-Operation; alte Hashes bleiben nicht gültig. Widerruf/Löschung wird bei jeder Authentifizierung erneut gelesen, es gibt keine cachegestützte Gültigkeitsverlängerung.
- **Audit:** `client_audit_events` enthält Client-ID oder `none`, Ergebnis, Endpunkt, Zeitpunkt und Remote-IP, aber niemals Authorization-Header oder Tokenklartext. CLI-Provisionierung wird ebenfalls auditiert.
- **Audit-Injektion gehärtet:** MCP-Werkzeugnamen werden canonicalisiert; unbekannte Angreiferwerkzeuge werden nicht verbatim persistiert. Clientnamen dürfen keine Steuerzeichen und keine maschinelle Tokenform enthalten. Dadurch wird verhindert, dass ein Angreifer secret-förmige Zeichenfolgen oder Steuersequenzen dauerhaft in append-only Auditdaten einschleust.
- **MCP-Body-Begrenzung:** Die Endpoint-Auflösung liest höchstens 64 KiB für die Werkzeugklassifikation. Übergroße Umschläge werden nicht als frei wählbarer Endpunktname auditiert.
- **CLI-Fehlerfläche:** Fehlende oder unbekannte Argumente werden vor Datenbanknebenwirkungen abgelehnt. Fehler echoen keine beliebigen Rohwerte. Das reduziert Secret-Exposition durch versehentliche Operator-Eingaben.
- **Remote-IP:** Die Regel wird gegen die unmittelbare `RemoteIpAddress` der Verbindung erzwungen. Es wird bewusst kein `X-Forwarded-For` vertraut, weil eine nicht vertrauenswürdige Header-Kette sonst die Zusatzbeschränkung unterlaufen könnte. Reverse-Proxy-/Tunnel-Betrieb gehört zur externen Betriebskonfiguration.

## Im Review gefundene und behobene Punkte

| Befund | Risiko | Korrektur |
|--------|--------|-----------|
| CLI validierte Argumente erst nach Konfiguration/SQLite-Initialisierung. | Bereits fehlerhafte Kommandos konnten Datenverzeichnisse und Migrationen erzeugen. | Validierung vor allen Datei-/DB-Seiteneffekten; Regressionstest für nicht erzeugtes Datenverzeichnis. |
| Testhost setzte prozessweite Environment-Variablen. | Testparallelisierung und Reihenfolgeabhängigkeit. | Konfiguration wird jetzt ausschließlich host-lokal injiziert. |
| MCP-Auditing nutzte ursprünglich den rohen Angreifer-Werkzeugnamen als Endpunktbestandteil. | Angreifer hätte tokenförmige/steuernde Zeichenfolgen in append-only Auditdaten drücken können. | Canonical-Allowlist plus `/mcp/tools/unknown`, `/mcp/unknown-method`, `/mcp/oversized-json-rpc`. |
| Clientnamen konnten potenziell tokenförmig sein. | Secret-förmige Zeichenfolgen hätten über Namesfelder im Audit landen können. | Strikte Namensvalidierung inklusive Verbot der maschinellen Tokenform. |
| CLI-Content-Root folgte dem aktuellen Arbeitsverzeichnis. | Operativ leicht zu übersehende Zweitdatenbank je nach Startverzeichnis. | Produktivstandard ist `AppContext.BaseDirectory`; explizites `--data-directory` bleibt der empfohlene Betriebspfad. |
| Offline-Release-Fixture war zunächst in zwei Testdateien semantisch nahezu dupliziert. | Divergenzgefahr bei späterer Manifestweiterentwicklung. | Gemeinsame `OfflineReleaseFixture`-Implementierung in `tests/Fondslupe.Tests/Updating/OfflineReleaseFixture.cs`; beide Testbereiche nutzen sie. |
| Für das Kommando ungültige, aber grundsätzlich bekannte CLI-Optionen wurden zunächst ignoriert (z. B. `--add` bei `create`). | Operatoren hätten irrtümlich glauben können, ein Scope oder eine Regel sei gesetzt worden. | Kommandospezifische Optionsmatrix; Fehler vor Datenbanknebenwirkung; Regressionstest. |
| Authentifizierung las Tokenzustand zunächst in einer lesenden SQLite-Transaktion und schrieb das Audit erst am Ende. | Bei gleichzeitiger Rotation/Widerruf über den separaten CLI-Prozess bestand ein enges Snapshot-Race-Fenster. | Die Auditzeile wird in derselben Transaktion zuerst als Write-Intent angelegt und final vervollständigt; ein store-lokales `PRAGMA busy_timeout = 2000` glättet kurze CLI/Service-Schreibüberschneidungen ohne globale Command-Timeout-Verkürzung. Committierte Audits bleiben `allowed`/`denied`, niemals `pending`. |
| Der MCP-Guard prüfte den Pfad ordinal-kleingeschrieben, während ASP.NET-Endpunktrouting case-insensitiv ist. | `/MCP` hätte die Schutzschichte umgehen können. | Case-insensitive Pfadprüfung plus Regressionstest mit fehlendem Token an `/MCP`. |
| MCP nutzte zunächst Standardwerkzeugserialisierung ohne projektweite Enum-Konvention und ohne structured output; ein naiver Optionsaufbau führte zusätzlich zum TypeInfoResolver-Startfehler. | Numerische/uneinheitliche maschinelle Enumdarstellung beziehungsweise kompletter MCP-Startausfall. | Explizite MCP-JSON-Optionen mit `DefaultJsonTypeInfoResolver` und `JsonStringEnumConverter`; alle vier Werkzeuge liefern strukturierte Ergebnisse; Testassertionen prüfen `trigger:"Manual"` und `operation:"Check"`. |

## Kontrollierte Testseams und ihre Grenzen

- `FakeUpdater` simuliert in mehreren HTTP-/MCP-Tests die Orchestrierung, damit Sicherheitssemantik, Parallelverhalten und JSON-Antworten deterministisch prüfbar sind. Das ist kein Ersatz für den realen Pfad.
- Der realistische E2E verwendet daher zusätzlich `useFixtureReleaseSource`: `OfflineFixtureReleaseSource` liefert ein vertraglich korrektes Manifest und Paket, während der echte msTools-Orchestrator Check, Integritätsprüfung und Download ausführt. Erst an der Hostterminierung/Installation wird kontrolliert inert gestoppt.
- `ScriptRecordingInstaller` schreibt eine Grenzmarkierung am erwarteten Skriptpfad und zeichnet den Start auf, ohne ein produktives Installationsskript zu erzeugen oder den Testprozess zu beenden. Echte Skript-/Rollbacksemantik ist nicht Gegenstand dieses Sicherheits-E2E, sondern wurde bereits in Schritt 2 durch Generator-, Linux-Ausführungs- und manuelle Proben abgedeckt.
- `FixtureInstalledVersionProvider` meldet nach erfolgreicher Download-/Apply-Vorbereitung die Zielversion, damit History/Status maschinell konsistent beurteilt werden können, ohne eine tatsächliche Selbstersetzung der laufenden Testbinärdatei auszulösen.

## Diff- und Repository-Hygiene

- Keine echten Token, Zugangsdaten, Hostnamen, internen URLs oder maschinenspezifischen Infrastrukturdetails im Enddiff.
- Beispieltokens in Tests/Dokumentation sind eindeutig synthetisch. Produktionsabhängige Tokenwerte werden ausschließlich zur Laufzeit erzeugt.
- Öffentliche Dokumentation bleibt abstrakt und enthält keine interne Zielinfrastruktur.
- Kein neuer direkter Netzwerkclient in Produktions-/Testsicherheitspfaden; der bestehende Network-Usage-Guard wurde nur präzisiert, damit die offizielle MCP-Client-Transportbibliothek nicht fälschlich als verbotener `HttpClient`-Direktzugriff gemeldet wird.
- Keine Änderung an `global.json`; keine ungewollte .NET-10-Preview-Rückstufe.
- `docs/projects/.../pending-verification.md` wurde nicht gelöscht; die externen Nachweise bleiben registriert.

## Statische Restrisiken, die bewusst akzeptiert sind

- Die Sicherheit der SQLite-Datei selbst hängt vom lokalen Dateizugriff des Betriebs ab. Das ist Anforderungsbestandteil: Die CLI ist ein lokaler Verwaltungsweg, kein Remote-Admin-API.
- MCP-Authentifizierung erfolgt als HTTP-Bearer vor JSON-RPC. Für unauthorisierte Clients gibt es daher kein JSON-RPC-spezifisches Fehlerobjekt. Das ist sicherheitsseitig vorzugswert, weil keine Protokollverarbeitung vor Authentifizierung stattfindet.
- Eine Reverse-Proxy-Topologie kann die unmittelbare Remote-IP verändern. IP-Regeln sind eine Zusatzbeschränkung und ersetzen niemals das Token; die konkrete produktive Proxy-Kette wird im externen Testinstanznachweis bewertet.

## Fazit

Der Enddiff ist klein genug strukturiert, die Sicherheitsgrenze ist fail-closed, die wesentlichen Race-/Injektions-/Audit-Wege sind gezielt getestet und die bekannten Implementierungsrisiken wurden im Lauf korrigiert. Es besteht kein Grund für eine weitere Implementierungsiteration in diesem Schritt.
