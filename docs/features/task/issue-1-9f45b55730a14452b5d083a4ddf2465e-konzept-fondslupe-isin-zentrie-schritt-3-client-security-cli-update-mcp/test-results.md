# Testergebnisse — Schritt 3

## unbewiesen

- AK 3.15 und AK 3.16 bleiben externe Testinstanz-/Pre-Release-Nachweise und wurden hier nicht als lokale Abnahme behauptet.
- Der lokale Security-E2E führt keine echte Selbstersetzung des laufenden Prozesses aus. Die Installer-/Hostterminierungsgrenze ist absichtlich inert; die reale Update-Releaseprüfung, Hash-/Größenvalidierung und der Download laufen über die reale msTools-Orchestrierung. Rollback- und Skriptsemantik sind weiterhin durch Schritt-2-Tests gedeckt.

## kaputt

Keine fehlgeschlagenen Tests im finalen lokalen Endstand.

## unbekannt

Keine offenen Testfragen.

## Ausführungsnachweise im finalen lokalen Endstand

| Nachweis | Ausgeführter Befehl / Prüfung | Ergebnis |
|----------|-------------------------------|----------|
| Vollständige .NET-Testsuite | `dotnet test Fondslupe.slnx --configuration Release --no-restore` | Exit 0; **Fehler 0, erfolgreich 114, übersprungen 0, gesamt 114** |
| Node-Release-Tooling | `npm run test:release` | Exit 0; **tests 22, pass 22, fail 0** |
| Format-Normalisierung und Verifikation | `dotnet format Fondslupe.slnx --no-restore`, danach `dotnet format Fondslupe.slnx --verify-no-changes --no-restore` | Exit 0, keine Formatänderungen offen |
| Paketsicherheitsprüfung | `dotnet list package --vulnerable` im Lauf des Schrittes | Keine anfälligen Pakete gemeldet |
| Windows-Package-Smoke-Syntax | PowerShell-Parserprüfung für `scripts/Test-WindowsPackageSmoke.ps1` | Keine Syntaxfehler |
| Linux-Package-Smoke-Syntax | `bash -n scripts/test-linux-package-smoke.sh` | Exit 0 |
| Finale lokale Gesamtvalidierung nach allen Nachhärtungen | `dotnet format Fondslupe.slnx --verify-no-changes --no-restore` und `dotnet test Fondslupe.slnx --configuration Release --no-restore` | Format Exit 0; Release-Tests erneut **114/114 erfolgreich**, 0 Fehler, 0 übersprungen |
| Tokenhygiene des Arbeitsbaums | UTF-8-Textscan auf tokenförmige Literale `flup_[A-Za-z0-9_-]{43}` außerhalb von `.git`, `bin`, `obj`, `node_modules` | **0 Treffer** |
| Strict-Pre-Push-Qualitätsgates | `python githooks/no-notimplemented-check.py --all --strict`, Razor- und Enum-Prüfung durch den Hook | Alle Gates bestanden; kein Stub-/Razor-/Enum-Befund |
| PR-Checks des Implementierungsstands `32229a7` | `gh pr checks 5 --watch --fail-fast`, GitHub Actions Run `52818339326` | Alle sieben Kontexte erfolgreich: `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke-linux`, `pr-package-smoke-windows`, `pr-package-smoke` |

Die PR-Checks ersetzen nicht diese lokale Abnahme. Nach dem Projektbranch-Amendment wurde der abgeschlossene Schritt-3-Stand in den noch ungemergten Projektintegrations-PR #5 integriert; PR #7 wurde durch den Fast-forward der Schritt-2-Integrationsbasis automatisch als gemergt markiert. Der oben belegte CI-Lauf `52818339326` prüfte den Implementierungscommit `32229a7` einschließlich der Paket-CLI-Proben. Dieser Abschnitt ist ein Dokumentations-Nachtrag ohne Codeänderung.

## Neue/erweiterte Testbereiche

| Bereich | Zentrale Tests | Bewertung |
|---------|----------------|-----------|
| Token- und Clientpersistenz | `ClientSecurityStoreTests.TokenGeneration_UsesOpaqueHighEntropyTokens_AndStoresOnlySha256HashShape`, `CreateClient_PersistsHashOnly_AndAuditNeverContainsPlaintextToken` | Bestanden |
| Authentifizierung/Scopes | `Authenticate_AllowsExactScope_AndUpdatesLastUsedAtomicallyWithAudit`, `Authenticate_RejectsMissingMalformedWrongAndWrongScope_WithDistinctAuditSemantics`, `ScopeMatrix_AdminAndOperationsScopesDoNotImplyUpdateControlOrEachOther` | Bestanden |
| Sofortwirkung und Races | `RotationRevokeAndDelete_AreEffectiveAtTheImmediatelyFollowingRequest`, `ManipulatedStoredHashAndRotationNearParallelRequests_NeverKeepOldTokenValidAfterCommit` | Bestanden |
| IP-Regeln | `IpRules_SupportExactAndCidrRules_AndChangesApplyWithoutRotation`, `UpdateApi_EnforcesIpRulesAgainstImmediateRemoteIp_AndRuleChangesWorkWithoutRotation` | Bestanden |
| Eingabevalidierung/negative Provisionierung | `Provisioning_RejectsUnknownScopesInvalidIpRulesAndDuplicateNamesWithoutPartialWrites` inklusive Tokenform-/Steuerzeichenverbot für Clientnamen | Bestanden |
| CLI-Lebenszyklus | `CreateListSetScopesRevokeRotateAndDelete_UseLocalDatabaseWithoutNetworkSurface` | Bestanden |
| CLI-Fehler und Nebenwirkungsfreiheit | `InvalidCommandsAndUnknownScopes_ReturnOperatorErrorWithoutTokenOutput` inklusive unbekanntem Top-Level-Kommando und falscher Optionsgruppe ohne Datenverzeichnis-Erzeugung | Bestanden |
| Einmalige Tokenanzeige | `ProvisionedTokenAppearsExactlyOnceAcrossOneTimeCliOutput_AndNeverInPersistentAudit` | Bestanden |
| Migration | `Migration0003_CreatesClientSecurityTablesAndKeepsMigrationIdempotent` | Bestanden |
| HTTP-Schutz | `ProtectedUpdateApiTests.UpdateApi_EnforcesTokenScopeRevocationAndRotationUniformly`, `UpdateApi_RejectsClientWithoutUpdateScope_AndAdminDoesNotImplyUpdateControl` | Bestanden |
| HTTP-Updateabbildung | `UpdateApi_StatusCheckApplyAndHistory_MapToOrchestrationWithoutOwningUpdateLogic` | Bestanden |
| Parallele HTTP-Auslösung | `ParallelHttpUpdateTriggers_UseExistingSingleExecutionLock` | Bestanden |
| MCP-Schutz vor Dispatch | `McpEndpoint_RequiresSameBearerTokenAndUpdateScopeBeforeProtocolDispatch` inklusive widerrufenem Client, case-insensitivem `/MCP`-Pfad und tokenförmigem Angreifer-Werkzeugnamen ohne Audit-Injektion | Bestanden |
| MCP-Toolshape | `McpEndpoint_ListsExactlyTheFourUpdateTools_AndNoDataOrOperationsTools` | Bestanden |
| MCP-Updateabbildung | `McpTools_StatusCheckApplyAndHistory_DelegateToSameOrchestrationAsHttp` inklusive structured content und string-serialisierter Trigger-/Operations-Enums | Bestanden |
| Beschädigte Release-Antwort über MCP | `McpCheck_WhenReleaseSourceAnswerIsCorrupt_ReturnsStableUpdateFailureWithoutSecurityBypass` | Bestanden |
| Parallele HTTP-/MCP-Auslösung | `ParallelHttpAndMcpUpdateTriggers_UseSingleContinuousUpdateExecution` | Bestanden |
| Realistischer CLI-geführter E2E | `CliProvisionedClient_DrivesHttpAndMcpUpdateFlow_WithConsistentAuditAndNoPlaintextToken` | Bestanden |
| Offline-Release-Vertrag | `LocalReleaseSourceContractTests` mit gemeinsamer `OfflineReleaseFixture` | Bestanden |

## Realistischer lokaler End-to-End-Pfad

Der E2E-Test `CliProvisionedClient_DrivesHttpAndMcpUpdateFlow_WithConsistentAuditAndNoPlaintextToken` führt die folgenden Schritte in einem einzigen Szenario aus:

1. Ein Operator erzeugt über die echte CLI einen Client mit `update:control`.
2. Der Klartexttoken wird aus der ersten CLI-JSON-Antwort gelesen.
3. HTTP `GET /api/update/status` und MCP `tools/call update.status` werden mit demselben Token ausgeführt; beide akzeptieren denselben Scope.
4. MCP `tools/list` liefert genau die vier vorgesehenen Update-Werkzeuge.
5. HTTP `POST /api/update/check` und MCP `update.check` verwenden die reale msTools-Orchestrierung gegen ein lokales gültiges Offline-Release-Fixture; die Paketintegrität wird von der realen Bibliothekskette geprüft und das Paket heruntergeladen.
6. MCP `update.apply` löst die kontinuierliche manuelle Apply-Kette aus. Die Hostterminierung bleibt testseitig inert; der produktive Installer wird nicht ausgeführt; eine Grenzmarkierung am erwarteten Skriptpfad beweist das Erreichen der Installer-Naht.
7. HTTP `GET /api/update/history` und MCP `update.history` liefern konsistente maschinell lesbare History.
8. Alle `client_audit_events`-Zeilen werden serialisiert. Sie enthalten ausschließlich finale `allowed`/`denied`-Ergebnisse; weder das ursprüngliche noch das rotierte Klartexttoken darf darin vorkommen.
9. Rotation invalidiert das alte Token sofort bei der nächsten HTTP-Anfrage.

Zusätzlich zeigen die parallelen HTTP-/MCP-Tests, dass zwei simultane Auslöser nicht zwei unabhängige Updateausführungen erzeugen. Der Erfolgsfall bleibt eine kontinuierliche Ausführung; der zweite Einstieg erhält die kontrollierte Konflikt-/Lock-Antwort.

## Betriebs- und Fehler-Injektionen aus der Anforderung

| Injektion / Grenze | Nachweis | Ergebnis |
|--------------------|----------|----------|
| Falscher Token | Store-, HTTP- und MCP-Authentifizierungstests | Bestanden |
| Manipulierter persistenter Hash | `ManipulatedStoredHashAndRotationNearParallelRequests_NeverKeepOldTokenValidAfterCommit` | Bestanden |
| Altes Token nach Rotation | Store-, HTTP- und E2E-Rotationstests | Bestanden |
| Sperrung/Widerruf zwischen zwei Anfragen | `RotationRevokeAndDelete_AreEffectiveAtTheImmediatelyFollowingRequest`, `UpdateApi_EnforcesTokenScopeRevocationAndRotationUniformly` | Bestanden |
| Nicht erlaubte oder fehlende IP | CIDR-/Exact-Match-Tests und negative HTTP-Tests | Bestanden |
| Unbekannter Scope | CLI- und Store-Provisionierungstests | Bestanden |
| Rotationsnahe Parallelanfragen | `ManipulatedStoredHashAndRotationNearParallelRequests_NeverKeepOldTokenValidAfterCommit` | Bestanden |
| Parallele HTTP-/MCP-Updates | `ParallelHttpAndMcpUpdateTriggers_UseSingleContinuousUpdateExecution` | Bestanden |
| Fehlendes `update:control` | HTTP-/MCP-Negativtests, Admin-impliziert-nichts-Test | Bestanden |
| Beschädigte Release-Antwort während MCP-Prüfung | `McpCheck_WhenReleaseSourceAnswerIsCorrupt_ReturnsStableUpdateFailureWithoutSecurityBypass` plus Offline-Fixture-Mutationsvertragstests | Bestanden |
| Prozessabbruch vor Installation | Weiterhin Schritt-2-Nachweis `AbortedOperationBeforeInstallation_LeavesExplainedHistoryRatherThanHalfInstalledState`; keine Regression durch Schritt 3 | Bestanden |
| Tokenförmige Audit-Injektion über MCP-Toolnamen | Negative Assertion in `McpEndpoint_RequiresSameBearerTokenAndUpdateScopeBeforeProtocolDispatch` | Bestanden |
| Tokenförmiger Clientname | `Provisioning_RejectsUnknownScopesInvalidIpRulesAndDuplicateNamesWithoutPartialWrites` | Bestanden |
| Ungültiges CLI-Kommando vor Datenbankartefakten | `InvalidCommandsAndUnknownScopes_ReturnOperatorErrorWithoutTokenOutput` | Bestanden |

## Package-Smoke-Erweiterungen

Die Skripte `scripts/Test-WindowsPackageSmoke.ps1` und `scripts/test-linux-package-smoke.sh` enthalten jetzt zusätzlich zur bisherigen Paketprüfung:

- Aufruf des verpackten `Fondslupe.Web`-Binaries im CLI-Modus;
- `clients create` mit `update:control` gegen ein temporäres Datenverzeichnis;
- `clients list` und Prüfung, dass der einmalig ausgegebene Klartexttoken nicht in der Listenausgabe erscheint;

Die verbindliche Ausführung dieser plattformspezifischen Paketproben erfolgte im CI-Lauf `52818339326` für Commit `32229a7`: `pr-package-smoke-linux` und `pr-package-smoke-windows` sowie das aggregierende `pr-package-smoke`-Ergebnis waren erfolgreich. Lokal wurden beide Skripte zusätzlich syntaxgeprüft.

## Sichtprüfung von Abnahme-Screenshots

**Status:** Nicht erforderlich.

Begründung: Schritt 3 führt keine grafische UI ein. Die Abnahme betrifft CLI, HTTP-API, MCP, SQLite und Paketverhalten.

## Externe Restnachweise

- AK 3.15: Testinstanz mit installierter freigegebener Version, provisioniertem Agenten-Client, realer MCP-Registrierung und echten `update.status`/`update.check`-Antworten.
- AK 3.16: Update zwischen zwei echten aufeinanderfolgenden Pre-Releases über MCP einschließlich Backup, kontrolliertem Neustart, Health-/Versionsnachweis und erhaltener Konfiguration/Clients/Auditdaten.

Beide Punkte sind im projektweiten `pending-verification.md` registriert und dürfen nicht als lokal abgeschlossen behauptet werden.

## Korrektur Abnahme-Durchlauf 1 (Abweichungen 1 und 2)

Nachbefund der unabhaengigen Abnahme in `docs/projects/task/.../acceptance-schritt-3.md`. Zusammenfassung der neuen Regressionstests (alle in `tests/Fondslupe.Tests/Security/McpUpdateEndpointTests.cs`, Host mit maximalem Trace-Logging und vollstaendiger Log-Mitschnitt-Zaehlung):

| Probe | Test | Ergebnis |
|-------|------|----------|
| Tokenfoermiger Toolname MIT Zeilenumbruch plus FORGED-LOG-LINE | `McpEndpoint_RejectsTokenShapedToolNameWithNewline_WithoutEchoInResponseLogsOrAudit` | Bestanden: HTTP 400, Antwort ist exakt die kanonische Konstante, Token und FORGED-LOG-LINE weder in Antwort noch in Log-Mitschnitt noch Audit; Audit kanonisch `/mcp/tools/unknown` |
| Unbekannte tokenfoermige Methode | `McpEndpoint_RejectsUnknownTokenShapedMethod_WithoutEchoInResponseLogsOrAudit` | Bestanden, Audit `/mcp/unknown-method` |
| Bekannte Methode mit injektionsgefaehrdeten Parameternamen/-werten | `McpEndpoint_RejectsInjectionShapedToolArguments_WithoutEchoInResponseLogsOrAudit` | Bestanden: sowohl tokenfoermiger Argumentname als auch String statt int fuer `limit` werden kanonisch abgelehnt |
| Oversized Body >64 KiB mit Token am Ende | `McpEndpoint_RejectsOversizedEnvelope_WithoutEchoInResponseLogsOrAudit` | Bestanden, Audit `/mcp/oversized-json-rpc` |
| initialize mit Token in clientInfo.name | `McpEndpoint_InitializeWithTokenInClientInfo_LeavesNoEchoInResponseOrLogs` | Bestanden: Guard kanonisiert clientInfo vor dem SDK; selbst bei Trace-Logging kein Echo |
| initialize mit Token in capabilities | `McpEndpoint_InitializeWithTokenInCapabilities_LeavesNoEchoInResponseOrLogs` | Bestanden (empirisch: SDK spiegelt capabilities nie) |
| Funktionsregression nach Ablehnungen | `McpEndpoint_ValidSessionAfterRejections_StillWorks` | Bestanden |
| Paritaet History-Limit 0/201/-5 | `McpAndHttp_HistoryLimitValidation_ShareTheSameErrorSemantics` | Bestanden: MCP IsError mit `INVALID_HISTORY_LIMIT`, HTTP 400 mit `INVALID_HISTORY_LIMIT`; gueltiger Wert weiter erfolgreich |
| Paritaet confirmDowntime:false | `McpAndHttp_DowntimeConfirmation_ShareTheSameErrorSemantics` | Bestanden: MCP IsError mit `DOWNTIME_CONFIRMATION_REQUIRED`, HTTP 400 identisch; keine Installation ausgeloest |

Nicht-vakouso-Nachweis der Log-Assertionen: Der Testhost erzwingt `Logging:LogLevel:Default=Trace` und registriert einen alle formatierten Logmeldungen mitschneidenden Provider; `AssertNoLogLeak` schlaegt fehl, wenn der Mitschnitt leer ist, und die initialize-Proben beweisen, dass SDK-Meldungen der Kategorie `ModelContextProtocol.Server.McpServer` tatsaechlich im Mitschnitt landen (vorangegangene Analyseprobe mit unkorrigiertem Stand zeigte dort das Token dreimal).

Gesamtlauf nach der Korrektur: `dotnet test Fondslupe.slnx --configuration Release`: **123/123 bestanden, 0 Fehler** (zuvor 114). `npm run test:release`: **22/22**. `dotnet format --verify-no-changes`: sauber.

## Korrektur Abnahme-Durchlauf 2 (Abweichungen 1 bis 3)

Alle neuen Proben laufen gegen den echten `WebApplicationFactory`-Host mit maximal erzwungenem Trace-Logging und dem vollstaendig mitschneidenden `RecordingLoggerProvider`. `AssertNoLogLeak` ist weiterhin nicht-vakuous: Der Mitschnitt muss nicht-leer sein; die Assertion meldet im Fehlerfall die konkret treffenden Logeintraege. Als Angreiferwert wird kein synthetisches Pseudotoken, sondern das reale einmalig provisionierte Bearer-Token des Testclients verwendet.

| Abweichung/Probe | Regressionstest | Ergebnis |
|------------------|-----------------|----------|
| Reales Token als `initialize.params.protocolVersion` | `McpEndpoint_RejectsUnsupportedTokenProtocolVersion_WithoutEchoInResponseLogsOrAudit` | Bestanden: HTTP 400, Antwort exakt `CanonicalRejectionBody`, kein Token in Antwort, Trace-Log oder Audit; Audit kanonisch `/mcp/initialize` |
| SDK-Versionsgrenze | `McpEndpoint_AcceptsExactlySdkSupportedInitializeProtocolVersions` | Bestanden: `2024-11-05`, `2025-03-26`, `2025-06-18`, `2025-11-25` liefern HTTP 200 **mit JSON-RPC-`result` und ohne `error`** (HTTP 200 allein wäre wegen MCP-in-Band-Fehlern kein Aushandlungsnachweis); per-request-only `2026-07-28` wird kanonisch abgelehnt |
| Reales Token als String-`id` von `ping` | `McpEndpoint_RejectsTokenShapedAndNonAsciiStringIds_WithoutEchoInResponseOrLogs` | Bestanden: HTTP 400, konstante Antwort, kein Token in Antwort/Trace/Audit |
| U+2028/U+2029/U+0085/U+009F/U+202E als String-ids | Derselbe Test | Bestanden: jede Probe HTTP 400 mit kanonischer Konstante; gleichzeitig bleibt eine kurze ASCII-printable String-id protokollkompatibel erfolgreich |
| Fehlende/Null-id und Notifications | `McpEndpoint_EnforcesMcpIdPresenceRules` | Bestanden: Request ohne id und `id:null` werden abgelehnt; eine Notification ohne id-Schluessel wird weiterhin korrekt akzeptiert |
| Doppelte `method`, `clientInfo`, `capabilities` und grossgeschriebenes `ClientInfo` | `McpEndpoint_RejectsDuplicateKeysAndCaseVariantInitializeSchema_Without500OrEcho` | Bestanden: jede Probe HTTP 400 mit exakt konstanter Antwort statt HTTP 500; tokenhaltige Duplikatwerte weder in Antwort noch Trace-Log noch Audit |
| Root-/initialize-/tools-`_meta`- und Extension-Felder mit Token | `McpEndpoint_RejectsFreeformExtensionFieldsAcrossTheWholeSchema_WithoutEcho` | Bestanden: systematisch kanonische Ablehnung ohne Echo |
| Token als `MCP-Protocol-Version`, `Mcp-Session-Id`, `Last-Event-ID`; tokenfoermige 2026er Routing-Header; tokenhaltiger Content-Type-Parameter | `McpEndpoint_ValidatesAndCanonicalizesTransportHeaders_WithoutEcho` | Bestanden: Protokoll-/Session-/Resume-Header und Content-Type kanonisch abgelehnt, Routing-Header vor dem Dispatch entfernt; kein Token in Antwort, Trace-Log oder Audit |
| initialize Header/Body-Protokollversion | `McpEndpoint_InitializeProtocolHeaderMustMatchBodyConstant` | Bestanden: gleiche Konstante HTTP 200, Mismatch HTTP 400 mit kanonischer Antwort |

Zusaetzlich blieben die bestehenden Funktionsproben `CreateMcpClient`, initialize/`notifications/initialized`, `tools/list` und alle vier Toolaufrufe gruen. Damit ist die striktere Transport- und Schemaauswahl nachweislich mit dem realen .NET-MCP-Client kompatibel.

Gesamtlauf nach Korrekturrunde 2: `dotnet test Fondslupe.slnx --configuration Release --no-restore`: **131/131 bestanden, 0 Fehler, 0 uebersprungen** (zuvor 123). `npm run test:release`: **22/22**. `dotnet format Fondslupe.slnx --verify-no-changes --no-restore`: sauber.

## Korrektur Abnahme-Durchlauf 3 (Abweichung 1: URL-Pfad -> Framework-Pfadlogs)

Neuer Regressionstest `tests/Fondslupe.Tests/Security/FrameworkLogSecretHygieneTests.cs` gegen den echten `WebApplicationFactory`-Host mit vollstaendig mitschneidendem `RecordingLoggerProvider`. Als Hostile-Konfiguration wird nicht nur `Microsoft.AspNetCore` pauschal, sondern jede einzelne pfadfuehrende Framework-Kategorie exakt bis zum vollen Klassennamen (`Microsoft.AspNetCore.Routing.Matching.DfaMatcher`, `Microsoft.AspNetCore.Hosting.Diagnostics`, `Microsoft.AspNetCore.StaticFiles`, `Microsoft.AspNetCore.StaticAssets`, `Microsoft.AspNetCore.Hosting.StaticWebAssets`, `Microsoft.AspNetCore.Server.Kestrel`, `Microsoft.AspNetCore.Server.IIS`) sowie zusaetzlich provider-spezifische Console-Regeln auf Trace erzwungen — die Korrektur muss also beweisen, dass sie konventionsseitig nicht unterlaufbar ist.

| Probe | Ergebnis |
|-------|----------|
| `GET /mcp/<tokenfoermige Zeichenkette>` (Klartext) | HTTP 401, Token 0x im vollstaendigen Log-Mitschnitt |
| Varianten mit `%0a`/`%0A`, `%2f`/`%2F`, `%1b`/`%5b` im Pfad um das Token | Jeweils 0x im Mitschnitt |
| `%00`-Variante | Nicht durch TestServer reproduzierbar: Der Testhost verwirft dekodierte Nullzeichen bereits vor der Pipeline (strengere Grenze als Produktions-Kestrel); im Test dokumentiert. Der produktive `%00`-Kanal laeuft ueber dieselben geklemmten Framework-Kategorien |
| Nicht-Vakuum-Waechter 1: Mitschnitt nicht leer | Bestanden (`Assert.NotEmpty`) |
| Nicht-Vakuum-Waechter 2: Debug-Meldung in ungeklemmter Kategorie `Fondslupe.Tests.TraceProbe` muss im Mitschnitt erscheinen | Bestanden — erzwungenes Trace-Logging fliesst real durch die Pipeline, die Absenz-Assertionen sind nicht vakuoes |
| Nicht-Vakuum-Waechter 3: Debug-Meldung direkt in der geklemmten Kategorie `Microsoft.AspNetCore.Routing.Matching.DfaMatcher` darf nicht erscheinen | Bestanden — die Klemme greift auch bei exakter Kategorieansprache |

Nicht-vakuoeser Gegenbeweis ohne die Korrektur: Bei voruebergehend deaktivierter `FrameworkPathLogFilterEnforcement`-Registrierung schlug derselbe Test fehl; der Mitschnitt enthielt das Klartext-Token 2x ueber `Microsoft.AspNetCore.Hosting.Diagnostics|Information` (`Request starting`/`Request finished` mit voller URL) und mehrfach ueber `Microsoft.AspNetCore.Routing.Matching.DfaMatcher|Debug` (Kandidatenfund fuer Request-Pfad, Static-Asset-Constraint-Ablehnung, Endpunkt-Validierung). Damit ist sowohl der vom Pruefer beschriebene Kanal im Testhaus reproduziert als auch seine Schliessung belegt. Nebenbefund: Die Hostingdiagnostik traegt den Pfad bereits auf **Information**, weshalb der Boden zwingend Warning sein muss.

Funktionsregression: Alle 131 bisherigen Tests unveraendert gruen; die MCP-/HTTP-Guard-, Audit- und E2E-Proben nutzen weiterhin erzwungenes Trace-Logging und verlieren durch die Klemme keine eigene Nachweiskraft, weil ihre Assertionen auf den nicht geklemmten Kategorien (`ModelContextProtocol.*`, anwendungseigene) und dem nicht-leeren Mitschnitt aufsetzen.

Gesamtlauf nach Korrekturrunde 3: `dotnet test Fondslupe.slnx --configuration Release --no-restore`: **132/132 bestanden, 0 Fehler, 0 uebersprungen** (zuvor 131). `npm run test:release`: **22/22**. `dotnet format Fondslupe.slnx --verify-no-changes --no-restore`: sauber.

## Korrektur Abnahme-Durchlauf 4 (Finalverifikation Schritt 3: Umgehungen 1 und 2)

Beide Proben laufen gegen den echten `WebApplicationFactory`-Host; der `RecordingLoggerProvider` traegt nun `[ProviderAlias("Recording")]`, sodass provider-spezifische Regeln denselben echten Alias-Selektionspfad wie produktiv `Console` durchlaufen.

| Probe | Regressionstest | Ergebnis |
|-------|-----------------|----------|
| Umgehung 1: provider-spezifische Breitregel `Logging:Recording:LogLevel:Microsoft.AspNetCore=Trace` und exakte Reproduktionsform `Logging:Console:LogLevel:Microsoft.AspNetCore=Trace` | `ForcedTraceLogging_RequestPathToken_NeverAppearsInAnyLogEntry` (erweiterte Worst-case-Konfiguration) | Bestanden: Token 0x im Mitschnitt bei allen fuenf Pfadvarianten |
| Umgehung 1, verschärft: provider-spezifische Catch-all-Regeln `Logging:Recording/Console:LogLevel:Default=Trace` | Derselbe Test | Bestanden |
| Umgehung 2: Wildcard `Microsoft.AspNetCore.R*uting.Matching.DfaMatcher` global und provider-spezifisch | Derselbe Test | Bestanden |
| Wildcard-Varianten: `Microsoft.AspNetCore.Routing*` (trailing), `Microsoft.AspNetCore.Hosting.D*agnostics` (mitten im Praefix), `Microsoft.AspNetCore*` (namespacespannend) | Derselbe Test | Bestanden |
| Bindungsschaerfe Umgehung 1: bei auf Warning gepinntem globalem Default muss Debug in nicht geklemmter `Microsoft.AspNetCore.NonClampedProbe` allein kraft provider-spezifischer Breitregel erscheinen | `HostileProviderAndWildcardRules_BindThroughStockRuleSelection_ButClampStillHolds` | Bestanden — Mechanismus nachweislich live im Testhost |
| Bindungsschaerfe Umgehung 2: Debug in `Fondslupe.Tests.WildcardProbe` muss allein kraft Wildcard-Muster erscheinen | Derselbe Test | Bestanden |
| Negativkontrolle: Debug ausserhalb aller Regeln verschwindet bei gepinntem Default | Derselbe Test | Bestanden — Attribution der Positivsichtungen eindeutig |
| Klemme unter beiden aktiven Mechanismen: Debug in DfaMatcher/Hosting.Diagnostics unsichtbar; Warning in geklemmter Kategorie passiert (Boden ist keine Decke) | Derselbe Test | Bestanden |
| Nicht-Vakuum-Waechter des Haupttests (nicht-leerer Mitschnitt, ungeklemmte Debug-Markierung sichtbar, geklemmte Direktmarkierung unsichtbar) | `ForcedTraceLogging_RequestPathToken_NeverAppearsInAnyLogEntry` | Bestanden |

Gegenbeweis wiederholt: Bei deaktivierter `ApplyTo`-Registrierung schlugen beide Tests fehl; der Mitschnitt zeigte `Microsoft.AspNetCore.Routing.Matching.DfaMatcher|Debug`- und `Microsoft.AspNetCore.Hosting.Diagnostics`-Eintraege sowie die Probe-Token. Danach Registrierung wiederhergestellt und Gesamtlauf erneut gruen.

Live-Gegenprobe Release-Build (Production, Loopback, reale Kestrel/Console-Pipeline, exakte Reproduktions-Umgebungsvariablen `Logging__Console__LogLevel__Microsoft.AspNetCore=Trace` und `Logging__LogLevel__Microsoft.AspNetCore.R*uting.Matching.DfaMatcher=Trace`): beide Token-Proben HTTP 401, Token 0-mal im 20-KiB-Console-Mitschnitt; zugleich 94 `dbug: Microsoft.AspNetCore.*`-Zeilen und `trce:`-Zeilen nicht geklemmter Kategorien im Mitschnitt — feindliche Konfiguration nachweislich aktiv, Klemme wirksam.

Gesamtlauf nach Korrekturrunde 4: `dotnet test Fondslupe.slnx --configuration Release --no-restore`: **133/133 bestanden, 0 Fehler, 0 uebersprungen** (zuvor 132). `npm run test:release`: **22/22**. `dotnet format Fondslupe.slnx --verify-no-changes --no-restore`: sauber.

## Owner-autorisierte Finalkorrektur (Senken-Sanitization AK 3.1)

Die Architektur- und Problemdokumentation liegt in `ak-3-1-log-hygiene-senken-sanitization.md`. Hier nur der Testbefund.

| Probe | Test/Nachweis | Ergebnis |
|-------|---------------|----------|
| Klartext-Pfad `/mcp/<tokenförmig>` bei exakten Trace-Kategorieeinstellungen, provider-spezifischen Breit-/Catch-all-Regeln, Wildcards und `IncludeScopes` | `ForcedTraceLoggingWithScopes_RequestPathToken_IsMaskedInEveryLogEntry` | Bestanden: HTTP 401, jedes exakte Prüftoken 0-mal im Mitschnitt; `RequestPath:/mcp/flup_***` und SpanId nachweislich sichtbar |
| `%0a`/`%0A`, `%2f`/`%2F`, Escape-Byte-Pfadvarianten | Derselbe Test | Bestanden: 0-mal |
| Provider-/Wildcard-Bindungsschärfe und Rückgewinn der Diagnostik | `HostileProviderAndWildcardRules_BindThroughStockRuleSelection_WithoutBreakingSanitization` | Bestanden: bei gepinntem Default beweisen positive Sichtungen die aktiven Regeln; harmlose DfaMatcher-Debugdiagnostik fließt wieder, tokenförmiger Wert ist maskiert |
| Matrix: Klartextnachricht, mehrere Tokens pro Zeile, Exception plus Inner Exception, String-Scope, strukturierter Scope, ungeklemmte Information-Kategorie, tokenähnliche Nicht-Treffer | `Matrix_MessageStateScopesAndExceptions_AreMasked_AndNonTokenShapesSurvive` | Bestanden: alle echten Tokenformen 0-mal, `flup_***` sichtbar, zu kurze/falsches Alphabet/kein Präfix bleiben unverändert |
| Activity-Tags/Baggage bei ausdrücklich aktiviertem Tracking | `ActivityTagsAndBaggage_AreSanitized_WhenActivityTrackingIncludesThem` | Bestanden |
| DI-Totalität: Einzelauflösung `ILoggerFactory`, `IEnumerable<ILoggerFactory>`, konkrete `LoggerFactory`, `ILogger<T>` | `DependencyInjection_ExposesOnlyTheSanitizingFactory` | Bestanden: genau eine sanitizing Fabrik, konkrete Stock-Fabrik nicht auflösbar |
| Mitschnitt-Nichtblindheit | `RecordingProviderCounterproof_UnsanitizedStockFactory_CanExposeToken` plus manueller Gegenbeweis mit auskommentierter Registrierung | Bestanden/rot wie erwartet: Der Provider kann unmaskierte Tokens grundsätzlich sehen; ohne Sanitization schlug der Haupttest mit Tokenfunden in Hosting-, Routing- und Scope-Einträgen fehl |
| Scope-realistischer Mitschnitt | `RecordingLoggerProvider` implementiert `ISupportExternalScope` und reicht `BeginScope` real durch | Geschlossene Testlücke aus der Finalverifikation |

Live-Kestrel-Proben auf Release-Build in Production mit Loopback und temporärem Datenverzeichnis; nur ungültige tokenförmige Prüfstrings, keine realen Tokens:

| Umgebung | Ergebnis |
|---|---|
| `Logging__Console__IncludeScopes=true`, `Logging__LogLevel__Microsoft.AspNetCore.Http.Result=Information` | HTTP 401, Prüftoken **0-mal**, `flup_***` 6-mal, `RequestPath:/mcp/flup_***` 4-mal, 19 Info-Zeilen, 10 SpanId-Vorkommen |
| `Logging__Console__IncludeScopes=true`, `Logging__Console__LogLevel__Microsoft.AspNetCore=Trace` | HTTP 401, Prüftoken **0-mal**, `flup_***` 16-mal, `RequestPath:/mcp/flup_***` 10-mal, 118 Debug- und 17 Trace-Zeilen |

Gesamtlauf nach der Finalkorrektur: `dotnet test Fondslupe.slnx --configuration Release --nologo --no-restore`: **137/137 bestanden, 0 Fehler, 0 übersprungen**. `npm run test:release`: **22/22**. `dotnet format Fondslupe.slnx --verify-no-changes --no-restore`: Exit 0.
