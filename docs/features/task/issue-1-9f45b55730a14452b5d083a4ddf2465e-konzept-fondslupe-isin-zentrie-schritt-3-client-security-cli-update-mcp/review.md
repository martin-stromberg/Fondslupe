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

- Schicht 1 - strikte Allowlist vor dem SDK-Dispatch (`src/Fondslupe.Web/Security/McpJsonRpcGuard.cs`, verdrahtet in `src/Fondslupe.Web/Program.cs` im MCP-Middleware-Guard): Jeder POST-Body unter `/mcp` wird vor dem Dispatch vollstaendig geparst und validiert. Erlaubt sind exakt die Methoden `initialize`, `ping`, `tools/list`, `tools/call` und `notifications/initialized`; tools/call nur mit den exakt vier bekannten Werkzeugnamen und ausschliesslich schema-konformen Argumenten (Name und JSON-Typ jedes Arguments; `update.status`/`update.check` ohne jede Argumente, `confirmDowntime` nur boolesch, `limit` nur ganzzahlig). Zusaetzlich werden saemtliche Strings und Property-Namen des Envelopes auf C0-Control-Zeichen/DEL geprueft, und oversized (>64 KiB) oder nicht parsebare Umschlaege vollstaendig abgelehnt, weil unvalidierte Bytes den Griffbereich der Inspektion uebersteigen wuerden. Jede Ablehnung wird mit HTTP 400 und einer **konstanten** kanonischen JSON-RPC-Fehlerantwort beantwortet, die kein einziges angreiferkontrolliertes Byte enthalten kann; der SQLite-Auditpfad bleibt unveraendert kanonisiert (`/mcp/tools/unknown`, `/mcp/unknown-method`, `/mcp/oversized-json-rpc`, `/mcp/invalid-json-rpc`). `notifications/cancelled` und `notifications/progress` sind bewusst nicht in der Allowlist: Das SDK protokolliert den freien Abbruchgrund (`Reason`) wortwortlich; beide Notifications sind optionale Protokollkonvenienzen, keine Handshake-Anforderungen.
- Schicht 2 - Kanonisierung statt Vertrauen in den Restpfad: Fuer die zwingend freiformen initialize-`clientInfo`-Felder reicht Ablehnung nicht aus (legitime Clients haben eigene Namen). Der Guard **ersetzt** daher clientInfo vor dem Dispatch durch konstante Werte (`fondslupe-mcp-client`/`redacted`), sodass der Endpunktname in SDK-Logs keinen Angreiferinput mehr erhaelt; der Server verwendet clientInfo fuer keine Entscheidung, der Protokollfluss bleibt intakt.

**Korrektur der frueheren Restecho-Behauptung:** Die urspruenglich hier dokumentierte Aussage, nach diesen beiden Schichten bleibe nur eine printable-begrenzte JSON-RPC-`id` als eigenes Antwort-Restecho, war unvollstaendig und teilweise falsch. Die unabhaengige Abnahme Durchlauf 2 wies `initialize.params.protocolVersion` als weiteren SDK-Echo-/Logpfad nach, zeigte tokenfoermige String-ids in Antwort und Trace-Log und widerlegte die behauptete Printable-Begrenzung. Der Endstand unten in „Korrekturen nach unabhaengiger Abnahme (Durchlauf 2)“ ersetzt diese Behauptung vollstaendig.

**Regressionstests:** neun neue Tests in `McpUpdateEndpointTests.cs` (siehe test-results.md Korrekturabschnitt), inklusive expliziter Nicht-Enthaltens-Assertionen fuer Antwort, vollstaendigem Trace-Level-Serverlog-Mitschnitt und Audit. Keine Funktionsregression: initialize, tools/list und alle vier tools/call-Pfade bleiben unveraendert gruen.

### Abweichung 2 (niedrig): HTTP/MCP-Fehlersemantik divergierte

- `update.history` klemmte `limit` still auf 1-200; jetzt wirft das MCP-Werkzeug bei Werten ausserhalb 1-200 eine `McpException` mit dem HTTP-identischen maschinellen Code `INVALID_HISTORY_LIMIT` - die SDK-Dokumentation garantiert, dass `McpException.Message` in das Tool-Fehlerergebnis propagiert wird, und der Paritaetstest beweist das Verhalten (`FondslupeUpdateMcpTools.cs:62-71`).
- `update.apply` mit `confirmDowntime:false` warf eine generische `InvalidOperationException`; jetzt `McpException` mit `DOWNTIME_CONFIRMATION_REQUIRED`, derselbe fachliche Code wie HTTP (`FondslupeUpdateMcpTools.cs:36-44`).
- Beide Pfade werden jetzt von identischen Paritaetstests mit identischen Erwartungen geprueft (`McpAndHttp_HistoryLimitValidation_ShareTheSameErrorSemantics`, `McpAndHttp_DowntimeConfirmation_ShareTheSameErrorSemantics`).

Die HTTP-Validierung selbst war bereits korrekt und ist unveraendert; MCP nutzt jetzt dieselben fachlichen Regeln und denselben Fehlercode-Vertrag.

## Korrekturen nach unabhaengiger Abnahme (Durchlauf 2)

### Systematische SDK-/Schema-Analyse statt punktuellem Whack-a-Mole

Fuer ModelContextProtocol.AspNetCore/Core **2.5.0** wurden die Bibliotheken reflektorisch und per Dekompilierung geprueft. Massgebliche Befunde:

- `McpProtocolVersions.InitializeHandshakeProtocolVersions` enthaelt exakt `2024-11-05`, `2025-03-26`, `2025-06-18` und `2025-11-25`. `2026-07-28` gehoert zu `PerRequestMetadataProtocolVersions` und ist fuer den initialize-Handshake ausdruecklich ungueltig.
- Das SDK spiegelt ungueltige initialize-`protocolVersion`-Werte in `UnsupportedProtocolVersionException`, JSON-RPC-`message` und `data.requested` sowie im Warn-/Trace-Log.
- Der Streamable-HTTP-Transport spiegelt einen ungueltigen `MCP-Protocol-Version`-Header ebenfalls wortwortlich und kann bei Header/Body-Mismatch Header- und Bodyversion in Fehlertexte uebernehmen. Die 2026er Routing-Header `Mcp-Method`, `Mcp-Name` und `Mcp-Param-*` sind weitere potenzielle Mismatch-Echo-Kanaele.
- initialize-`clientInfo` wird in den sessionbezogenen Endpunktnamen und damit in Logeintraege uebernommen; 2026er per-request Metadata koennte clientInfo sogar nachtraeglich aktualisieren. `capabilities` ist ein erweiterbares Angreiferobjekt.
- ASP.NET-Core-Hostingdiagnostik protokolliert Request-Zeile und Content-Type bereits vor jeder Middleware; ein tokenhaltiger Content-Type landete in einer eigenen Trace-Probe trotz Guard im Framework-Log.

Daraus wurde der Guard als einzige Vertrauensgrenze neu ausgerichtet (`src/Fondslupe.Web/Security/McpJsonRpcGuard.cs`): Er laesst dem SDK keine unbewerteten Freitexte mehr. Jeder akzeptierte Request wird zudem vor dem Dispatch komplett kompakt reserialisiert (`TryCanonicalizeRequest`, `McpJsonRpcGuard.cs:345`), sodass auch urspruengliche Whitespace-/Byteformatierung und Last-key-wins-Mehrdeutigkeiten nicht beim SDK ankommen.

| Schemaebene | Endgueltige Entscheidung |
|-------------|--------------------------|
| JSON-RPC-Umschlag | Nur exakt `jsonrpc:"2.0"`, `method`, optional `params` sowie methodenabhaengig `id`; keine Zusatzschluessel, keine doppelten Schluessel auf irgendeiner Objektebene, keine nicht-UTF-8-Bytes, keine C0/DEL-Steuerzeichen. |
| `id` | String-ids bleiben aus Protokollkompatibilitaetsgruenden zulaessig (MCP verlangt string **oder** integer), sind aber auf 1-64 ASCII-printable Zeichen 0x20-0x7E begrenzt und duerfen die maschinelle Tokenform nicht enthalten. Zahlen-ids muessen nicht-negative int64-Ganzzahlen sein. Requests ohne id oder mit `id:null` sind fuer MCP ungueltig; Notifications werden korrekt dadurch erkannt, dass das `id`-Feld fehlt. Eine explizite Null-id ist auch bei `notifications/initialized` ungueltig, weil MCP Notifications keinen id-Schluessel enthalten duerfen. |
| initialize | `params` muss exakt die drei kleingeschriebenen Schluessel `protocolVersion`, `capabilities`, `clientInfo` enthalten. `protocolVersion` wird **validiert, nicht kanonisiert**, weil die Version echte Aushandlungssemantik hat; nur die vier oben genannten SDK-Handshake-Versionen passieren. `capabilities` wird vollstaendig durch `{}` ersetzt und `clientInfo` vollstaendig durch `fondslupe-mcp-client`/`redacted`, weil dieser Server keine clientseitigen Sampling-/Roots-/Elicitation-Faehigkeiten nutzt und clientInfo keine Entscheidung beeinflusst. Das ist protokollkonform fuer die tatsaechlich angebotene Serverfunktionalitaet und entfernt beide Freiformobjekte aus der Vertrauensgrenze. |
| ping/tools/list/notifications/initialized | `params` fehlt oder ist ein leeres Objekt. `notifications/initialized` darf kein `id`-Feld besitzen. |
| tools/call | `params` enthaelt nur `name` und optional `arguments`; kein `_meta`, keine Extensions. Nur die vier konstanten Werkzeugnamen; Arguments bleiben auf die vorhandenen booleschen/ganzzahligen Fachprimitive beschraenkt. |
| Transport | Explizit stateless (`Program.cs:69`). `MCP-Protocol-Version` ist entweder abwesend oder exakt eine der vier Handshake-Versionen und muss bei initialize mit dem Body uebereinstimmen. Session-/Resume-Header werden abgelehnt. Bedeutungslose 2026er Routing-Header werden vor dem Dispatch entfernt, weil der aktuelle .NET-Client `Mcp-Method` auch in alten Handshakes sendet. Accept und Content-Type werden strikt validiert und auf konstante JSON/SSE-Werte kanonisiert. |
| Restfehlerpfad | Doppelte Schluessel werden rekursiv erkannt, bevor `JsonNode` oder das SDK sie sehen (`McpJsonRpcGuard.cs:704`). Zusaetzlich faengt der MCP-Middlewarepfad unerwartete Ausnahmen mit einer konstanten JSON-RPC-500 ohne Exceptiontext ab (`Program.cs:150-165`); der Exceptioninhalt wird weder gesendet noch geloggt. Informationslevel-Hostingdiagnostik ist deaktiviert (`Program.cs:21`), weil sie rohe URL/Content-Type vor der Guard-Grenze protokollieren wuerde. |

### Abweichung 1 (hoch): initialize.params.protocolVersion

Korrigiert durch exakte initialize-Schemavalidierung in `McpJsonRpcGuard.cs:535-577` und die SDK-abgeleitete Versions-Allowlist in `McpJsonRpcGuard.cs:53-62`. Tokenfoermige, unbekannte, gross-/kleingeschriebene oder 2026er-Versionen erreichen das SDK nicht. Die Entscheidung zugunsten von Validierung statt Kanonisierung ist bewusst: Eine unbekannte Versionsangabe darf nicht still auf eine andere Protokollversion umgedeutet werden; die konstante Ablehnung ist echo-frei und aushandlungssicher.

Regressionstests: `McpEndpoint_RejectsUnsupportedTokenProtocolVersion_WithoutEchoInResponseLogsOrAudit` und `McpEndpoint_AcceptsExactlySdkSupportedInitializeProtocolVersions` (`McpUpdateEndpointTests.cs:344`, `:374`).

### Abweichung 2 (hoch): JSON-RPC-id

Korrigiert in `McpJsonRpcGuard.cs:670-701`. Die Wahl faellt **nicht** auf rein numerische ids, weil MCP String-ids ausdruecklich als gleichwertige Request-id-Form vorsieht und fremde Agenten sie legitim verwenden koennen. Stattdessen sind String-ids kurz, rein ASCII-printable und tokenformfest; zusaetzlich ist die frueher private Tokenformpruefung als gemeinsame `MachineTokenShape`-Hilfe extrahiert (`MachineTokenShape.cs:4`, Wiederverwendung in `ClientSecurityStore.cs:735`). U+0085/U+009F/U+2028/U+2029/U+202E sind damit genauso ausgeschlossen wie reale `flup_`-Tokens. Numerische ids sind nicht-negative int64-Ganzzahlen.

Regressionstests: `McpEndpoint_RejectsTokenShapedAndNonAsciiStringIds_WithoutEchoInResponseOrLogs` und `McpEndpoint_EnforcesMcpIdPresenceRules` (`McpUpdateEndpointTests.cs:421`, `:454`), jeweils mit echtem provisioniertem Token und nicht-leerem Trace-Log-Mitschnitt.

### Abweichung 3 (niedrig): doppelte Schluessel/Schemaabweichungen/HTTP 500

Korrigiert durch rekursive Duplikatserkennung auf allen Objektebenen (`McpJsonRpcGuard.cs:704-731`), strikt case-sensitive vollstaendige Umschlag-/Paramschluessel (`:462-577`), Ausnahme-Fail-closed im Guard und kanonische Reserialisierung. Grossgeschriebenes `ClientInfo`, doppelte `method`/`clientInfo`/`capabilities` und unbekannte Extension-Schluessel werden vor dem SDK konstant abgelehnt. Der letzte MCP-Ausnahmepfad liefert hoechstens den konstanten `CanonicalInternalErrorBody` ohne unkontrollierten Inhalt.

Regressionstests: `McpEndpoint_RejectsDuplicateKeysAndCaseVariantInitializeSchema_Without500OrEcho` und `McpEndpoint_RejectsFreeformExtensionFieldsAcrossTheWholeSchema_WithoutEcho` (`McpUpdateEndpointTests.cs:478`, `:511`).

### Zusaetzliche systematische Transportabdeckung

Die Transportanalyse fand zusaetzliche, nicht in den drei Abweichungen genannte SDK-Echoeingaben. Sie wurden im selben Vertrauensgrenzenmodell geschlossen: tokenfoermige `MCP-Protocol-Version`-, Session- und Resume-Header werden vor dem SDK abgelehnt; 2026er Routing-Header werden entfernt; Accept/Content-Type werden validiert/kanonisiert; initialize-Header/Body-Mismatches werden kanonisch abgelehnt. Tests: `McpEndpoint_ValidatesAndCanonicalizesTransportHeaders_WithoutEcho` und `McpEndpoint_InitializeProtocolHeaderMustMatchBodyConstant` (`McpUpdateEndpointTests.cs:543`, `:580`). Der erste Test enthaelt bewusst einen tokenhaltigen Content-Type und beweist gleichzeitig, dass die deaktivierte Hostingdiagnostik diesen nicht mehr im Trace-Mitschnitt niederlegt.

## Abweichungen und bewusste Grenzen

- Die eigentliche Prozessbeendigung und Installation wird im lokalen Security-E2E nicht real ausgeführt. Das ist bewusst: Ein echter Selbstneustart würde den Testhost zerstören. Die realen Skript-/Rollback-/Prozessgrenzen wurden bereits in Schritt 2 durch dedizierte Tests und manuelle Skriptproben abgedeckt; Schritt 3 prüft die Sicherheits-, Protokoll- und Orchestrierungsintegration bis genau an diese Grenze.
- Der MCP-Endpunkt beantwortet unberechtigte Anfragen vor dem JSON-RPC-Dispatch mit demselben Bearer-Fehlervertrag wie HTTP. Dadurch gibt es keine unauditierte MCP-Protokollverarbeitung, aber auch keine protokollspezifische JSON-RPC-Fehlerantwort für fehlende Authentifizierung. Das ist eine bewusste fail-closed-Entscheidung.
- Audit-Endpunktkanonisierung bedeutet, dass Angreifer bei unbekannten Werkzeugnamen nicht ihren frei gewählten Namen im Audit wiederfinden. Das schützt append-only Auditdaten vor secret-förmiger oder kontrollierter Injektion und ist sicherer als eine detailreiche Angreiferdiagnose.

## Fazit

Der Plan wurde vollständig umgesetzt. Die lokale Abnahme ist belastbar und der Endstand ist konsistent. Die einzigen nicht geschlossenen Nachweise sind die von Anfang an externen Testinstanz-/Pre-Release-Nachweise AK 3.15 und AK 3.16.

## Korrektur nach unabhaengiger Abnahme (Durchlauf 3)

### Abweichung 1 (mittel): URL-Pfad -> ASP.NET-Framework-Pfadlogs unter Debug/Trace (AK 3.1)

Der Dritte Abnahmedurchlauf wies nach, dass ein vollstaendiges Maschinentoken ueber den URL-Pfad `/mcp/<TOKEN>` in Framework-Logmeldungen niedergelegt werden kann, sobald ein Betreiber Debug-/Trace-Logging aktiviert. Die bisherige Haertung filterte nur `Microsoft.AspNetCore.Hosting.Diagnostics` und war zudem als einfache `AddFilter`-Regel durch eine exakt gleich lange oder laengere Konfigurationsregel unterlaufbar.

**Systematische Kategorien-Analyse.** Geprueft wurde, welche ASP.NET-Core-Framework-Kategorien ueberhaupt rohe, angreiferkontrollierte Request-Pfade/URLs in ihre Diagnostikmeldungen uebernehmen koennen (net10.0):

| Kategorie(-Teilbaum) | Pfadfuehrende Meldungen | Befund |
|---|---|---|
| `Microsoft.AspNetCore.Hosting.Diagnostics` | `Request starting/finished` mit roher URL und Content-Type, **bereits auf Information** | Empirisch im eigenen Mitschnitt reproduziert (Token 2x pro Request) |
| `Microsoft.AspNetCore.Routing` (u.a. `Matching.DfaMatcher`) | Kandidaten-/Match-Debugausgabe mit rohem Request-Pfad und Static-Asset-Constraint-Werten | Empirisch reproduziert (mehrere Eintraege pro Request, exakt die vom Pruefer beschriebenen DfaMatcher-/Static-Asset-Constraint-Meldungen) |
| `Microsoft.AspNetCore.StaticFiles` | StaticFileMiddleware protokolliert aufgeloeste Request-Pfade | Statisch belegt, im Produktivcode nicht aktiv genutzt, dennoch geklemmt |
| `Microsoft.AspNetCore.StaticAssets` | MapStaticAssets-Serving-Infrastruktur protokolliert Request-Pfade | Defensiv geklemmt (die beobachteten Static-Asset-Meldungen stammten faktisch aus dem DfaMatcher-Teilbaum) |
| `Microsoft.AspNetCore.Hosting.StaticWebAssets` | Manifest-/Pfadaufloesung der Static Web Assets | Defensiv geklemmt |
| `Microsoft.AspNetCore.Server.Kestrel` | Bad-Request-Diagnostik enthaelt escaped rohe Request-Line-Bytes; Transport-Trace kann Headerwerte wie das Request-Target enthalten | Statisch belegt; durch TestServer nicht dynamisch pruefbar, dennoch geklemmt, weil Produktion reale Kestrel-Prozesse nutzt |
| `Microsoft.AspNetCore.Server.IIS` | In-Process-IIS-Spiegel der Kestrel-artigen Verbindungs-/Bad-Request-Diagnostik | Defensiv geklemmt, da IIS-Hosting ein unterstuetztes Betriebsszenario ist |

Nicht pfadfuehrend und daher bewusst nicht geklemmt: `Microsoft.AspNetCore.Components*`/SignalR (Verbindungs-IDs, Hub-Methoden, keine rohen Request-Pfade), `Microsoft.AspNetCore.Http.Result.*` (statische Typmeldungen) sowie die ueblichen Error-/Warning-Kanaele der `Microsoft.AspNetCore.Diagnostics`-Infrastruktur — letztere koennen und duerfen betrieblich nicht stummgeschaltet werden; der MCP-Pfad ist dort bereits durch die konstante Guard-Fehlerhuelle ohne Exceptiontext abgedeckt. Die Anwendung selbst loggt den rohen Pfad nirgends: Alle eigenen Logmeldungen sind konstant oder enthalten nur kanonische, nicht angreiferkontrollierte Werte (Migrationen, Loopback-Warnung, Guard-Fehler); die Audit-Pipeline schreibt ausschliesslich kanonisierte Endpunkte in den SQLite-Trail, nicht in stdout (bestaetigt durch Volltextpruefung von `src/Fondslupe.Web`).

**Korrektur.** `src/Fondslupe.Web/Security/FrameworkPathLogFilterEnforcement.cs` implementiert die Klemme als `IPostConfigureOptions<LoggerFilterOptions>` statt als einfache Filterregel:

1. Jede Regel — konfigurations- oder codedefiniert, global oder provider-spezifisch — die strikt in einen geklemmten Teilbaum hineinreicht und ein Mindestlevel unter Warning erlauben wuerde, wird entfernt. Mindestens so strenge Regeln (>= Warning) bleiben unangetastet.
2. Anschliessend werden die Bodenregeln (`Warning` je Teilbaum) als letzte Regeln angefuegt.

Begruendung der Nicht-Unterlaufbarkeit: Die Filterauswertung in `Microsoft.Extensions.Logging` bevorzugt den laengsten passenden Kategorie-Praefix und bei Gleichstand die spaetere Regel. Post-Konfiguration laeuft in der Options-Pipeline garantiert nach allen `IConfigureOptions`-Schritten — also auch nach den aus `appsettings.json` gebundenen Regeln und nach jedem Konfigurations-Reload. Eine laengere passende Regel als der exakt vollstaendige Kategoriename der emittierenden Framework-Klasse ist nicht ausdrueckbar, und exakt-benannte oder tiefere Unterraum-Regeln wurden zuvor entfernt. Verkuerzende Regeln wie `Microsoft.AspNetCore` oder `Default` bleiben absichtlich wirksam: Debug/Trace bleibt fuer alle anderen Kategorien voll konfigurierbar (Fehleranalyse), nur die pfadfuehrenden Framework-Kanaele sind unterschreitbar auf Warning geklemmt. Der Boden muss Warning (nicht Information) sein, weil die Hostingdiagnostik ihre pfadtragenden Start/Ende-Meldungen bereits auf Information emittiert — empirisch im eigenen Mitschnitt belegt.

**Regressionstest.** `tests/Fondslupe.Tests/Security/FrameworkLogSecretHygieneTests.cs`: Testhost mit erzwungenem Trace-Level inklusive worst-case-exakter Kategorie-Ueberschreibungen (`Microsoft.AspNetCore.Routing.Matching.DfaMatcher` etc. auf Trace, zusaetzlich provider-spezifische Console-Regeln), Requests `GET /mcp/<tokenfoermige Zeichenkette>` in Klartext-, `%0a`-, `%2f`- und Escape-Byte-Varianten; der vollstaendige Log-Mitschnitt darf keines der fuenf Probe-Token enthalten. Nicht-Vakuum-Waechter: (a) Mitschnitt nicht leer, (b) eine Debug-Meldung in einer nicht geklemmten Kategorie (`Fondslupe.Tests.TraceProbe`) muss im Mitschnitt erscheinen — Beweis, dass erzwungenes Trace-Logging real durch die Pipeline fliesst —, (c) eine direkt in der geklemmten DfaMatcher-Kategorie emittierte Debug-Meldung darf nicht erscheinen — Beweis, dass die Klemme greift. Die `%00`-Variante des Pruefers ist durch TestServer nicht reproduzierbar (der Testhost selbst verwirft dekodierte Nullzeichen vor jeder Pipeline-Stufe); im Test dokumentiert.

**Nicht-vakuoeser Gegenbeweis.** Mit voruebergehend deaktivierter Enforcement-Registrierung schlug derselbe Test fehl und zeigte das Token im Mitschnitt: 2x ueber `Microsoft.AspNetCore.Hosting.Diagnostics|Information` (`Request starting/finished ... /mcp/<TOKEN>`) und mehrfach ueber `Microsoft.AspNetCore.Routing.Matching.DfaMatcher|Debug` (Kandidatenfund, Static-Asset-Constraint-Ablehnung, Endpunkt-Validierung) — exakt der vom Pruefer beschriebene Kanal. Mit Enforcement ist der Mitschnitt tokenfrei und der Test gruen.

## Korrektur Abnahme-Durchlauf 4 (Finalverifikation Schritt 3: zwei reproduzierte Umgehungen)

### .NET-Regelsemantik-Recherche (Microsoft.Extensions.Logging, LoggerRuleSelector-Quellcode)

Die Auswertung des tatsaechlichen `LoggerRuleSelector` aus dem dotnet/runtime-Quellcode ergab drei fuer jede Regelchirurgie fatale Eigenschaften:

1. **Provider-Vorrang vor Kategorielaenge.** `IsBetter` behandelt jede provider-spezifische passende Regel als besser als jede globale Regel — unabhaengig von der Kategorielaenge (`if rule.ProviderName != null → return true` beim Uebergang von global zu provider-spezifisch; umgekehrt schlaegt eine globale Regel eine provider-spezifische niemals). Ein `Logging:Console:LogLevel:Microsoft.AspNetCore=Trace` oder sogar `Logging:Console:LogLevel:Default=Trace` gewinnt daher fuer den Console-Provider gegen jede noch so lange globale Bodenregel.
2. **Wildcard-Semantik.** Kategoriemuster unterstuetzen exakt ein `*` (zwei werfen `InvalidOperationException`) mit literaler Praefix/Suffix-Zerlegung: OrdinalIgnoreCase-`StartsWith(prefix)` UND `EndsWith(suffix)`. Ein Muster wie `Microsoft.AspNetCore.R*uting.Matching.DfaMatcher` beginnt nie mit dem Klammepraefix, passt aber exakt auf die DfaMatcher-Kategorie — und ist zudem laenger als die Bodenregel, wuerde also selbst global gewinnen.
3. **Laengen-/Reihenfolgevergleich** wirkt nur innerhalb derselben Provider-Klasse: laengere Kategorie gewinnt, bei Gleichstand die spaetere Regel. Die Providerbevorzugung steht ausserhalb dieser Ordnung.

Konsequenz: Jede Entfernungs-/Ueberschreibungslogik muesste die vollstaendige Mengensemantik von Wildcard-Mustern gegen die Klammemengen schneiden (einschliesslich kategorieloser Default-Regeln, Alias- vs. Volltypname-Matching und Filterdelegaten) — exakt das Whack-a-Mole, das die Finalverifikation mit zwei Live-Reproduktionen belegt hat.

### Gewaehlte Architektur: subtraktive Klemme auf der ILoggerFactory-Grenze

`src/Fondslupe.Web/Security/FrameworkPathLogFilterEnforcement.cs` wurde vollstaendig neu ausgerichtet: Statt Regeln zu manipulieren, dekoriert `ApplyTo` den `ILoggerFactory`-Dienst selbst. Die konkrete `LoggerFactory` wird als Selbstregistrierung aktiviert — der Container waehlt exakt denselben Konstruktor wie bei der Stock-Abbildung, sodass Providerdispatch, Regelauswertung inklusive Aliase und Wildcards, Konfigurations-Reloads und Scopes unveraendert im Inneren ablaufen. Die angehaengte `ILoggerFactory`-Registrierung gewinnt die Einzelaufloesung und huellt jede Loggererzeugung fuer eine geklemmte Kategorie in einen rein subtraktiven Filter: Eintraege unterhalb Warning werden verworfen und als deaktiviert gemeldet, bevor sie irgendeinen Provider erreichen.

Begruendung der Nachweisbarkeit: Die Klemme wirkt NACH der gesamten Regelauswahl und kennt weder Regeln noch Provider noch Wildcards — sie matcht den konkreten emittierenden Kategorienamen direkt per OrdinalIgnoreCase-Praefix. Sie kann niemals etwas reaktivieren (rein subtraktiv), daher existiert per Konstruktion keine Konfiguration, die sie unterlaeuft: Weder provider-spezifische Breit- oder Catch-all-Regeln noch Wildcardmuster noch coderegistrierte Filterdelegaten noch Reload-Zeitpunkte sind fuer sie sichtbar. Zugleich bleibt die Stock-Regelsemantik fuer alle nicht geklemmten Kategorien voll erhalten — inklusive provider-spezifischer Feinsteuerung, die ein Provider-Wrapper-Ansatz (Verlust des `ProviderAliasAttribute` am Huellentyp) still gebrochen haette. Genau deshalb wurde der Provider-Wrapper zugunsten der Factory-Dekoration verworfen.

Geaenderte Fundstellen:
- `src/Fondslupe.Web/Security/FrameworkPathLogFilterEnforcement.cs` — Neuausrichtung: `ApplyTo(IServiceCollection)`, `ClampingLoggerFactory`, `ClampingLogger`; Klammeliste unveraendert (7 Teilbaeume).
- `src/Fondslupe.Web/Program.cs:25` — Registrierung nun ueber `FrameworkPathLogFilterEnforcement.ApplyTo(builder.Services)` statt PostConfigure.
- `tests/Fondslupe.Tests/Security/UpdateApiTestHost.cs` — `RecordingLoggerProvider` traegt nun `[ProviderAlias("Recording")]`, damit provider-spezifische Regeln auf den realen Alias-Selektionspfad des Mitschnitt-Providers wirken.
- `tests/Fondslupe.Tests/Security/FrameworkLogSecretHygieneTests.cs` — Worst-case-Konfiguration um beide reproduzierten Umgehungen und Wildcard-Varianten erweitert; neuer Bindungsschaerfe-Test.

### Regressionstests und Gegenbeweis

Der bestehende Haupttest erzwingt nun zusaetzlich: provider-spezifische Breitregeln `Microsoft.AspNetCore` auf den Providern `Recording` (Mitschnitt) und `Console` (exakte Reproduktionsform), provider-spezifische Catch-all-`Default`-Regeln, das exakte Wildcard-Reproduktionsmuster `Microsoft.AspNetCore.R*uting.Matching.DfaMatcher` global UND provider-spezifisch, das trailing-Wildcard `Microsoft.AspNetCore.Routing*`, das Mitten-Wildcard `Microsoft.AspNetCore.Hosting.D*agnostics` und das namespacespannende `Microsoft.AspNetCore*`. Die Umgebungsvariablenform `Logging__Console__LogLevel__…` ist nach Konfigurationsflattening dasselbe Schluesselbild; die Live-Probe unten nutzte sie zusaetzlich wortwoertlich.

Neuer Test `HostileProviderAndWildcardRules_BindThroughStockRuleSelection_ButClampStillHolds`: Bindungsschaerfe-Nachweis gegen Vakuum. Bei auf Warning gepinntem globalem Default muss eine Debug-Meldung in der nicht geklemmten Kategorie `Microsoft.AspNetCore.NonClampedProbe` allein kraft der provider-spezifischen Breitregel erscheinen und eine weitere in `Fondslupe.Tests.WildcardProbe` allein kraft des Wildcard-Musters — beide Mechanismen sind im Testhost also nachweislich live. Zugleich: eine Debug-Meldung ausserhalb aller Regeln verschwindet (Default-Pinning wirkt), Debug-Meldungen in den geklemmten DfaMatcher-/Hosting-Diagnostics-Kategorien verschwinden trotz beider aktiver Umgehungsmechanismen, und eine Warning in der geklemmten Kategorie passiert (der Boden ist keine Decke).

Gegenbeweis wiederholt: Bei voruebergehend deaktivierter `ApplyTo`-Registrierung schlugen beide Tests fehl; der Mitschnitt enthielt `Microsoft.AspNetCore.Routing.Matching.DfaMatcher|Debug`- und `Microsoft.AspNetCore.Hosting.Diagnostics|Debug`-Eintraege sowie die Token bei den Request-Proben. Mit Enforcement 133/133 gruen.

Live-Gegenprobe auf dem Release-Build (Produktionsumgebung, Loopback, echte Kestrel/Console-Pipeline) mit exakt den beiden reproduzierten Umgebungsvariablen `Logging__Console__LogLevel__Microsoft.AspNetCore=Trace` und `Logging__LogLevel__Microsoft.AspNetCore.R*uting.Matching.DfaMatcher=Trace`: Beide Token-Proben `GET /mcp/flup_LiveProbe…` wurden mit HTTP 401 beantwortet, der Tokenstring kam **0-mal** im 20-KiB-Console-Mitschnitt vor — obwohl der Mitschnitt zugleich 94 `dbug: Microsoft.AspNetCore.*`-Zeilen und `trce:`-Zeilen nicht geklemmter Framework-Kategorien enthielt. Die feindliche Konfiguration war also nachweislich aktiv und floss, nur die geklemmten Teilbaeume blieben unterhalb Warning stumm.

Residuum aus der Finalverifikation (HttpLogging/W3C) bleibt unveraendert: beide Technologien sind in `src/Fondslupe.Web` nicht registriert; eine kuenftige Aktivierung erfordert eine separate Haertung, weil W3C-Dateien ausserhalb der ILogger-Pipeline schreiben.

## Owner-autorisierte Finalkorrektur: Senken-Sanitization für AK-3.1-Log-Hygiene

Die vollständige, chronologische Problem- und Alternativendokumentation liegt in [`ak-3-1-log-hygiene-senken-sanitization.md`](ak-3-1-log-hygiene-senken-sanitization.md). Kurzfassung des Endstands:

1. Die beiden vorherigen Korrekturen waren quellbasiert. Regelchirurgie scheiterte an provider-spezifischem Vorrang und Wildcard-Semantik; die anschließende Kategorie-Klemmung schloss direkte Einträge, aber nicht den kategorieübergreifenden `HostingLogScope.RequestPath` und erzeugte zusätzlich DI-Totalitätsmängel.
2. Der Owner entschied gegen eine Verhandlung des Bedrohungsmodells und für Senken-Sanitization. `src/Fondslupe.Web/Security/MachineTokenLogSanitization.cs` maskiert die exakte Tokenform positionsbasiert in Nachrichtenformatierung, strukturiertem State, Exceptions und Scopes, bevor Einträge oder Scope-Objekte irgendeinen Provider der produktiven DI-Logging-Pipeline erreichen. Ein eigener scope-sensitiver Ersatzprovider sanitisiert auch infrastructurell erzeugte Activity-Tags/Baggage an der Enumerationsgrenze.
3. Die konkrete Stock-`LoggerFactory` ist nicht mehr als Dienst sichtbar; `ILoggerFactory` ist in Einzel- und Enumerationsauflösung genau einmal sanitizing verdrahtet. Manuelle Fabriken außerhalb des Containers bleiben eine präzise dokumentierte Architektur- statt Schein-Grenze.
4. Die bisherige Kategorie-Klemmung wurde entfernt, weil sie unter der neuen positionsbasierten Garantie keine zusätzliche Token-Sicherheit liefert, aber harmlose Framework-Diagnostik zerstört. Der Endstand gewinnt Debug-/Trace-Diagnostik zurück und maskiert nur die secret-förmige Zeichenkette.
5. Regressionstests sind jetzt scope-realistisch und nicht-vakuös: RequestPath bei erzwungenem Trace und `IncludeScopes`, Exceptiontexte, mehrere Tokens pro Zeile, strukturierte und String-Scopes, Activity-Tags/Baggage, Nicht-Treffer, DI-Proben und Counterproof. Der Recording-Provider reicht Scopes real durch statt `null` zurückzugeben.
6. Live-Kestrel-Proben auf Release-Build mit den exakten Reproduktionskonfigurationen zeigten jeweils HTTP 401 und den Prüftoken **0-mal** im Mitschnitt, bei nachweislich aktiven Scopes bzw. aktivem Trace/Debug: Information-Probe mit 19 Info-Zeilen und 10 SpanId-Vorkommen; Trace-Probe mit 118 Debug- und 17 Trace-Zeilen. Maskierte `RequestPath:/mcp/flup_***`-Vorkommen waren in beiden Fällen sichtbar.
7. Endstand lokale Verifikation: `dotnet test Fondslupe.slnx --configuration Release --nologo --no-restore` **137/137**, `npm run test:release` **22/22**, `dotnet format Fondslupe.slnx --verify-no-changes --no-restore` Exit 0. Der manuelle Gegenbeweis ohne Registrierung wurde rot und zeigte das Prüftoken in Hosting-, Routing- und Scope-Einträgen.

Restgrenze: EventSource-/Activity-/DiagnosticListener-/W3C-/Telemetrie-Kanäle außerhalb der `ILogger`-Pipeline sind nicht Teil dieser Sanitization. Sie sind in der aktuellen Anwendung nicht als externe Export-/Dateikanäle aktiviert und müssen bei künftiger Aktivierung separat bewertet werden. Der zu `Microsoft.Extensions.Logging` gehörende EventSource-Provider erhält dagegen bereits sanitizierte `ILogger`-Daten.
