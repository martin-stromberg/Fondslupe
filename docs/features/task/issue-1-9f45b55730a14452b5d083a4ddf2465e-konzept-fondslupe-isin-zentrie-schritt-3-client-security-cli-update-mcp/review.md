# Plan-Review — Schritt 3

## unbewiesen

- Diese Prüfung wurde im selben Entwicklungslauf erstellt, weil keine weiteren Subagenten-Startwerkzeuge zur Verfügung stehen. Sie ist daher keine unabhängige Modell-Instanz. Die Prüfung wurde dennoch gegen die verbindliche Anforderung, den Enddiff, die tatsächlich ausgeführten Testbefehle und die öffentlichen Betriebsdokumente geführt; Abweichungen und Grenzen werden hier nicht beschönigt.
- AK 3.15 und AK 3.16 sind weiterhin externe Restnachweise. Lokale Streamable-HTTP-/MCP-Tests und der lokale CLI-geführte End-to-End-Pfad ersetzen weder die Registrierung eines realen Agenten an einer bereitgestellten Testinstanz noch den Milestone-Update-Nachweis zwischen zwei echten Pre-Releases. Beide Punkte sind in `docs/projects/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie/pending-verification.md` registriert.
- Reale GitHub-Release-Netzwerkzugriffe bleiben in automatisierten Tests ausdrücklich eine lokale Fälschung. Die E2E-Prüfung verwendet aber jetzt den realen msTools-Release-Check-/Downloadpfad bis zur bewusst inerten Installer-Prozessgrenze.

## kaputt

Keine bekannten kaputten Planelemente im Endstand.

## unbekannt

Keine offenen Planfragen.

## Ergebnis

**Status:** Vollständig umgesetzt, mit den ausdrücklich externen Restnachweisen AK 3.15 und AK 3.16.

## Umgesetzte Planelemente

- [x] Eine gemeinsame Client-Sicherheitswelt für HTTP und MCP ist in `src/Fondslupe.Web/Security/` implementiert. Es gibt keine zweite Tokenwelt und keine MCP-Ausnahme vor der Protokoll-Dispatch-Ebene.
- [x] Migration `0003-client-security` legt `clients` und `client_audit_events` an; die Migration ist idempotent und wird durch `ClientSecurityMigrationTests` nachgewiesen.
- [x] `ClientSecurityStore` erzeugt opake 256-Bit-Tokens, persistiert ausschließlich SHA-256-Hashes, vergleicht konstantzeitig, verwaltet Status/Scopes/IP-Regeln und schreibt erlaubte wie abgelehnte Zugriffe ohne Token-Klartext in `client_audit_events`.
- [x] Clientnamen werden strikt validiert. Steuerzeichen und die maschinelle Tokenform sind auch in Namen verboten, damit keine secret-förmige Angreiferzeichenfolge über diesen Umweg in das append-only Audit gelangt.
- [x] HTTP-Update-Endpunkte sind in `src/Fondslupe.Web/Security/ProtectedUpdateEndpoints.cs` sauber von der Orchestrierung getrennt: Authentifizierung, `update:control`, IP-Regeln und Audit erfolgen vor dem Einstieg in `UpdateOrchestrationService`; die Update-Fachlogik bleibt beim Schritt-2-Dienst.
- [x] Der MCP-Endpunkt ist unter `/mcp` als Streamable HTTP registriert und wird in `Program.cs` vor jeder MCP-Protokollausführung durch denselben Bearer-/Scope-/IP-/Audit-Guard geschützt. `/health` bleibt der einzige ungeschützte Endpunkt.
- [x] Exakt vier Update-Werkzeuge sind registriert: `update.status`, `update.check`, `update.apply`, `update.history`. Es sind keine Datenanalyse-, Operations-, Benutzer-, Token- oder sonstigen MCP-Werkzeuge vorhanden.
- [x] `McpAuditEndpointResolver` beschränkt Audit-Endpunkte auf kanonische Werkzeugnamen. Unbekannte Werkzeuge landen als `/mcp/tools/unknown`, unbekannte Methoden als `/mcp/unknown-method`; übergroße JSON-RPC-Umschläge werden auf `/mcp/oversized-json-rpc` abgebildet. Angreiferkontrollierte Werkzeugnamen werden nicht unverändert in das Audit übernommen.
- [x] Der kopflose lokale CLI-Pfad in `src/Fondslupe.Web/Security/ClientCommandLineRunner.cs` implementiert `clients create`, `list`, `set-scopes`, `revoke`, `rotate` und `delete`. Er nutzt dieselbe SQLite-Datenbank und denselben Store, benötigt keine HTTP-/MCP-Oberfläche und wird vor UI-Clientverwaltung bereitgestellt.
- [x] CLI-Argumente werden jetzt validiert, bevor Konfiguration gelesen, Datenverzeichnisse erzeugt oder SQLite-Migrationen ausgeführt werden. Bereits syntaktisch ungültige Kommandos erzeugen damit keine Betriebsartefakte.
- [x] Der CLI-Standard-Content-Root ist das Anwendungsbasisverzeichnis statt des zufälligen aktuellen Arbeitsverzeichnisses; `--data-directory` bleibt der explizite, dokumentierte operative Pfad. Damit wird vermieden, dass ein Operator versehentlich eine zweite Clientdatenbank allein durch das Startverzeichnis erzeugt.
- [x] `create` gibt den Klartext genau einmal als JSON-Feld aus; `list` enthält niemals Token oder Hashes. `set-scopes` kann Scopes einzeln ergänzen/entziehen; `rotate` invalidiert das alte Token sofort. Fehler gehen auf stderr und wiederholen keine beliebigen Argumentwerte.
- [x] Manuelle HTTP-/MCP-Updateauslösungen nutzen die Trigger-Art `Manual` durchgehend. Über `IUpdateOrchestration.RunManualAsync` bleibt auch die serielle manuelle Kette eine einzige kontinuierliche Updateausführung.
- [x] Der realistische lokale E2E-Test provisioniert einen Client über die reale CLI, führt Status/Check/Apply/History über HTTP und MCP, beweist parallele kontrollierte Auslösung und prüft die gesamte persistierte Auditspur auf Tokenfreiheit.
- [x] Für die Release-Seite nutzt der E2E-Host `OfflineFixtureReleaseSource` mit einem vertraglich gültigen `update.json`, aber realem msTools-Check, Hash-/Größenprüfung und Download. Die Prozessgrenze selbst ist absichtlich inert (`InertHostTerminator`) und der Installer ist ein Skript-Recorder; die echten rollbackfähigen Skripte bleiben durch die Schritt-2-Tests abgedeckt.
- [x] Das gemeinsame Offline-Fixture liegt in `tests/Fondslupe.Tests/Updating/OfflineReleaseFixture.cs` und wird sowohl von den lokalen Release-Quellen-Vertragstests als auch vom Sicherheits-E2E verwendet; es gibt keine divergierende Testduplikate des Manifestvertrags mehr.
- [x] Öffentliche Dokumentation wurde abstrakt ergänzt: `README.md`, `docs/installation/installation.md`, `docs/help/client-update-zugang.md` und `docs/RELEASE_NOTES.md`.
- [x] Windows- und Linux-Package-Smoke prüfen jetzt zusätzlich das verpackte CLI: Provisionierung, Listen und Tokenfreiheit der Listenausgabe.

## AK-Bewertung

| AK | Bewertung | Nachweis im Endstand |
|----|-----------|----------------------|
| 3.1 | Erfüllt | `ClientSecurityStoreTests.TokenGeneration_UsesOpaqueHighEntropyTokens_AndStoresOnlySha256HashShape`, `CreateClient_PersistsHashOnly_AndAuditNeverContainsPlaintextToken`, CLI-/E2E-Auditprüfungen. Token sind `flup_` + 43 base64url-Zeichen aus 32 Zufallsbytes; nur SHA-256-Hash wird persistiert und konstantzeitig verglichen. |
| 3.2 | Erfüllt | `RotationRevokeAndDelete_AreEffectiveAtTheImmediatelyFollowingRequest`, `ManipulatedStoredHashAndRotationNearParallelRequests_NeverKeepOldTokenValidAfterCommit`, HTTP-Revocation-/Rotationstests. |
| 3.3 | Erfüllt | Exakte Scope-Prüfung ohne implizite Rechte; `ScopeMatrix_AdminAndOperationsScopesDoNotImplyUpdateControlOrEachOther`, `AdminDoesNotImplyUpdateControl`. Es gibt keine automatische Rechteerweiterung für künftige Endpunkte. |
| 3.4 | Erfüllt | `IpRules_SupportExactAndCidrRules_AndChangesApplyWithoutRotation`, `UpdateApi_EnforcesIpRulesAgainstImmediateRemoteIp_AndRuleChangesWorkWithoutRotation`, `SetIpRules_ChangesRestrictionsWithoutPrintingOrRotatingToken`. |
| 3.5 | Erfüllt | HTTP und MCP rufen denselben `ClientSecurityStore.Authenticate` mit Scope `update:control`; `McpEndpoint_RequiresSameBearerTokenAndUpdateScopeBeforeProtocolDispatch`. |
| 3.6 | Erfüllt | Store-, HTTP-, MCP- und CLI-Tests prüfen erlaubte und abgelehnte Auditzeilen sowie Tokenfreiheit der serialisierten Auditdatenbank. MCP-Endpunktnamen sind canonicalisiert und Angreiferzeichenfolgen werden nicht verbatim auditiert. |
| 3.7 | Erfüllt | Testtokens sind lokale Fälschungen; `NetworkUsageGuardTests` und hygienische Diff-/Ausgabeprüfung. CLI-Listenausgaben, persistente DB und Audit enthalten keine Klartexttokens. Keine realen Infrastrukturdaten wurden ergänzt. |
| 3.8 | Erfüllt | `CreateListSetScopesRevokeRotateAndDelete_UseLocalDatabaseWithoutNetworkSurface`, `InvalidCommandsAndUnknownScopes_ReturnOperatorErrorWithoutTokenOutput`, `ProvisionedTokenAppearsExactlyOnceAcrossOneTimeCliOutput_AndNeverInPersistentAudit`; direkter lokaler SQLite-Zugriff ohne Remote-Verwaltung. |
| 3.9 | Erfüllt | Scope-Matrix trennt `operations:read` und `operations:control`; `AdminAndOperationsScopesDoNotImplyUpdateControlOrEachOther` beweist, dass reines Leserecht kein Kontrollrecht ist. Es existieren noch keine Operations-Endpunkte, für Altclients entsteht dadurch auch keine implizite neue Berechtigung. |
| 3.10 | Erfüllt | `ProtectedUpdateApiTests`: alle vier Endpunkte erfordern `update:control`, widerrufene/rotierte/falsche/fehlende Clients werden einheitlich auditiert abgelehnt, Orchestration wird ohne eigene Updatefachlogik delegiert. |
| 3.11 | Erfüllt | `McpUpdateEndpointTests`: Streamable HTTP, exakt vier Tools, gleiche Token-/Scope-/Auditsemantik, Dispatch zur selben Orchestrierung wie HTTP. |
| 3.12 | Erfüllt | `McpEndpoint_ListsExactlyTheFourUpdateTools_AndNoDataOrOperationsTools` und Quelltextinspektion von `Program.cs`/`UpdateMcpTools.cs`; keine Datenanalyse-/Operations-MCP-Werkzeuge. |
| 3.13 | Erfüllt lokal | `CliProvisionedClient_DrivesHttpAndMcpUpdateFlow_WithConsistentAuditAndNoPlaintextToken` plus Paralleltests. Der E2E-Pfad nutzt CLI, HTTP, MCP, SQLite und reale msTools-Releaseverarbeitung bis zur bewusst inerten Prozess-/Installer-Grenze. |
| 3.14 | Erfüllt | Package-Smoke-Skripte enthalten verpackte CLI-Proben; Dokumentation beschreibt abstrakte Provisionierung, MCP-Registrierung und Update-Steuerung ohne Infrastrukturdetails. CI-Bestätigung liegt für den Implementierungscommit `32229a7` im Lauf `52818339326` vor: beide Paket-Smoke-Plattformen und das aggregierte Package-Smoke-Gate sind erfolgreich. |
| 3.15 | Extern offen | Nicht lokal beweisbar; in projektweitem `pending-verification.md` registriert. |
| 3.16 | Extern offen | Nicht lokal beweisbar; erfordert zwei echte aufeinanderfolgende Pre-Releases und eine reale Testinstanz; in `pending-verification.md` registriert. |

## Korrekturen nach unabhaengiger Abnahme (Durchlauf 1)

### Abweichung 1 (hoch): MCP-SDK spiegelte unbekannte Methoden-/Werkzeugnamen ungefiltert

**SDK-Analyse (ModelContextProtocol.AspNetCore/Core 2.5.0, fixiert in `src/Fondslupe.Web/Fondslupe.Web.csproj:17`):** Statische Stringanalyse der Bibliothek plus empirische Proben gegen den Testhost ergaben vier konkrete Echo-/Spiegelpfade:

1. Unbekannte JSON-RPC-Methoden werden in der JSON-RPC-Fehlerantwort wortwortlich uebernommen (`' <angriffswert>' is not available.`) und im Request-Handler-Log mitgeschnitten.
2. Unbekannte Werkzeugnamen werden in der tools/call-Fehlerhuelle und im Log wortwortlich uebernommen.
3. Nicht parsebare Rohmeldungen kann das SDK in Logmeldungen der Form `transport message parsing failed. Message: '{Message}'` ungefiltert ausgeben; eingebettete Zeilenumbrueche erzeugen eigenstaendige gefälschte Logzeilen.
4. **Zusaetzlich waehrend der Korrektur empirisch gefunden:** Das SDK baut `clientInfo.name`/`version` aus dem initialize-Handshake in seinen sessionbezogenen Endpunktnamen ein und praegt diesen nahezu jedem folgenden Logeintrag auf - bereits auf **Information**-Level. Ein tokenfoermiger clientInfo-Name haette sich damit auch ohne jede Fehlfunktion ueber die gesamte Session in den Serverlogs niedergelassen. `capabilities`-Inhalte werden dagegen nachweislich niemals gespiegelt (empirische Probe).

**Korrektur (defense in depth, zwei Schichten):**

- Schicht 1 - strikte Allowlist vor dem SDK-Dispatch (`src/Fondslupe.Web/Security/McpJsonRpcGuard.cs`, verdrahtet in `src/Fondslupe.Web/Program.cs` im MCP-Middleware-Guard): Jeder POST-Body unter `/mcp` wird vor dem Dispatch vollstaendig geparst und validiert. Erlaubt sind exakt die Methoden `initialize`, `ping`, `tools/list`, `tools/call` und `notifications/initialized`; tools/call nur mit den exakt vier bekannten Werkzeugnamen und ausschliesslich schema-konformen Argumenten (Name und JSON-Typ jedes Arguments; `update.status`/`update.check` ohne jede Argumente, `confirmDowntime` nur boolesch, `limit` nur ganzzahlig). Zusaetzlich werden saemtliche Strings und Property-Namen des Envelopes auf C0-Control-Zeichen/DEL geprueft (toetet Logzeilen-Spaltung und Escape-Injektion unabhaengig vom SDK-Verhalten), ids auf Zahl oder printable String mit Laengenobergrenze beschraenkt, und oversized (>64 KiB) oder nicht parsebare Umschlaege vollstaendig abgelehnt, weil unvalidierte Bytes den Griffbereich der Inspektion uebersteigen wuerden. Jede Ablehnung wird mit HTTP 400 und einer **konstanten** kanonischen JSON-RPC-Fehlerantwort beantwortet, die kein einziges angreiferkontrolliertes Byte enthalten kann; der SQLite-Auditpfad bleibt unveraendert kanonisiert (`/mcp/tools/unknown`, `/mcp/unknown-method`, `/mcp/oversized-json-rpc`, `/mcp/invalid-json-rpc`). `notifications/cancelled` und `notifications/progress` sind bewusst nicht in der Allowlist: Das SDK protokolliert den freien Abbruchgrund (`Reason`) wortwortlich; beide Notifications sind optionale Protokollkonvenienzen, keine Handshake-Anforderungen.
- Schicht 2 - Kanonisierung statt Vertrauen in den Restpfad: Fuer die zwingend freiformen initialize-`clientInfo`-Felder reicht Ablehnung nicht aus (legitime Clients haben eigene Namen). Der Guard **ersetzt** daher clientInfo vor dem Dispatch durch konstante Werte (`fondslupe-mcp-client`/`redacted`), sodass der einzige bekannte verbleibende SDK-Spiegelpfad (Endpunktname in Logs) keinen Angreiferinput mehr erhaelt; der Server verwendet clientInfo fuer keine Entscheidung, der Protokollfluss bleibt intakt. Verbleibendes, dokumentiertes Restecho: die JSON-RPC-`id` wird protokollzwingend in der eigenen Antwort des jeweiligen Clients reflektiert - sie ist durch die Guard-Regeln printable, kontrollzeichenfrei und laengenbegrenzt und entsteht ausschliesslich im eigenen Antwortkanal des Senders, nicht in Datenbank oder Audit.

**Regressionstests:** neun neue Tests in `McpUpdateEndpointTests.cs` (siehe test-results.md Korrekturabschnitt), inklusive expliziter Nicht-Enthaltens-Assertionen fuer Antwort, vollstaendigem Trace-Level-Serverlog-Mitschnitt und Audit. Keine Funktionsregression: initialize, tools/list und alle vier tools/call-Pfade bleiben unveraendert gruen.

### Abweichung 2 (niedrig): HTTP/MCP-Fehlersemantik divergierte

- `update.history` klemmte `limit` still auf 1-200; jetzt wirft das MCP-Werkzeug bei Werten ausserhalb 1-200 eine `McpException` mit dem HTTP-identischen maschinellen Code `INVALID_HISTORY_LIMIT` - die SDK-Dokumentation garantiert, dass `McpException.Message` in das Tool-Fehlerergebnis propagiert wird, und der Paritaetstest beweist das Verhalten (`FondslupeUpdateMcpTools.cs:62-71`).
- `update.apply` mit `confirmDowntime:false` warf eine generische `InvalidOperationException`; jetzt `McpException` mit `DOWNTIME_CONFIRMATION_REQUIRED`, derselbe fachliche Code wie HTTP (`FondslupeUpdateMcpTools.cs:36-44`).
- Beide Pfade werden jetzt von identischen Paritaetstests mit identischen Erwartungen geprueft (`McpAndHttp_HistoryLimitValidation_ShareTheSameErrorSemantics`, `McpAndHttp_DowntimeConfirmation_ShareTheSameErrorSemantics`).

Die HTTP-Validierung selbst war bereits korrekt und ist unveraendert; MCP nutzt jetzt dieselben fachlichen Regeln und denselben Fehlercode-Vertrag.

## Abweichungen und bewusste Grenzen

- Die eigentliche Prozessbeendigung und Installation wird im lokalen Security-E2E nicht real ausgeführt. Das ist bewusst: Ein echter Selbstneustart würde den Testhost zerstören. Die realen Skript-/Rollback-/Prozessgrenzen wurden bereits in Schritt 2 durch dedizierte Tests und manuelle Skriptproben abgedeckt; Schritt 3 prüft die Sicherheits-, Protokoll- und Orchestrierungsintegration bis genau an diese Grenze.
- Der MCP-Endpunkt beantwortet unberechtigte Anfragen vor dem JSON-RPC-Dispatch mit demselben Bearer-Fehlervertrag wie HTTP. Dadurch gibt es keine unauditierte MCP-Protokollverarbeitung, aber auch keine protokollspezifische JSON-RPC-Fehlerantwort für fehlende Authentifizierung. Das ist eine bewusste fail-closed-Entscheidung.
- Audit-Endpunktkanonisierung bedeutet, dass Angreifer bei unbekannten Werkzeugnamen nicht ihren frei gewählten Namen im Audit wiederfinden. Das schützt append-only Auditdaten vor secret-förmiger oder kontrollierter Injektion und ist sicherer als eine detailreiche Angreiferdiagnose.

## Fazit

Der Plan wurde vollständig umgesetzt. Die lokale Abnahme ist belastbar und der Endstand ist konsistent. Die einzigen nicht geschlossenen Nachweise sind die von Anfang an externen Testinstanz-/Pre-Release-Nachweise AK 3.15 und AK 3.16.
