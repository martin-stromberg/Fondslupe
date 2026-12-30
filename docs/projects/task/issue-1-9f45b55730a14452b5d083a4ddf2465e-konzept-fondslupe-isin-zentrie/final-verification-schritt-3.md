# Finalverifikation – gezielte Finalkorrektur Schritt 3

Geprüfter Stand: Branch `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-2-persistenz-update-orchestrierung`, Commit `8e739163b79cfa825c164ec4937de4fba12ac56b` (zugleich PR-#5-Head). Ich war weder an Implementierung noch Korrektur beteiligt. Ich habe außer diesem Bericht keine Repository-Datei geändert und nichts committet. Die Live-Proben verwendeten ausschließlich ungültige, tokenförmige Prüfstrings; keine realen Tokens.

## Urteil

**Korrektur nicht bestätigt.**

Die Enforcement ist für exakt benannte, globale Kategorie-Regeln wirksam, aber die zentrale Behauptung der Nicht-Unterlaufbarkeit ist falsch. Eine Betreiberkonfiguration kann den Warning-Boden weiterhin unterschreiten – sogar ohne exotische Tricks. Ich habe zwei unabhängige, live reproduzierte Umgehungen gefunden:

1. **Provider-spezifische kürzere Regeln schlagen die globale exakte Bodenregel.** `FrameworkPathLogFilterEnforcement.cs:59-64` entfernt nur Regeln, deren Kategorie selbst mit einem geklemmten Präfix beginnt. Eine provider-spezifische Regel für den kürzeren Präfix `Microsoft.AspNetCore` bleibt daher bestehen. Die .NET-Filterauswahl betrachtet aber zuerst passende provider-spezifische Regeln; nur wenn keine existiert, werden globale Regeln herangezogen. Damit erreicht die global angehängte Bodenregel aus `FrameworkPathLogFilterEnforcement.cs:70-73` den Console-Provider nicht mehr. Beispielkonfiguration:

   ```json
   {
     "Logging": {
       "Console": {
         "LogLevel": {
           "Microsoft.AspNetCore": "Trace"
         }
       }
     }
   }
   ```

2. **Wildcard-Kategorien werden von der Entfernungslogik nicht verstanden.** `LoggerRuleSelector` unterstützt `*` als Wildcard mit literaler Präfix/Suffix-Zerlegung. `ReachesIntoClampedSubtree` in `FrameworkPathLogFilterEnforcement.cs:76-88` prüft dagegen nur `StartsWith` auf die sieben Klammepräfixe. Eine Regel wie `Microsoft.AspNetCore.R*uting.Matching.DfaMatcher` passt auf die exakte DfaMatcher-Kategorie, beginnt aber wegen des frühen `*` nicht mit dem Klammepräfix `Microsoft.AspNetCore.Routing`; sie wird nicht entfernt und kann zugleich länger als die Bodenregel sein.

Die Aussage, Post-Configure laufe nach allen `IConfigureOptions` und werde bei Options-Recreation auch nach Konfigurations-Reloads erneut angewendet, ist für sich genommen plausibel und durch die Options-/`IOptionsMonitor`-Architektur gedeckt. Sie rettet die Korrektur aber nicht, weil die verbleibenden Regeln bereits im selben Post-Configure-Schritt unzureichend neutralisiert werden.

## Eigene Live-Proben

Release-Build auf Loopback, Produktionsumgebung, temporärem Datenverzeichnis und Console-Log-Mitschnitt:

| Konfiguration/Probe | Ergebnis |
|---|---|
| Exakt benannte hostile Trace-Regeln für `Microsoft.AspNetCore.Routing` und `Microsoft.AspNetCore.Hosting.Diagnostics`; Klartextpfad `/mcp/flup_LiveProbePlainAAAAAAAAAAAAAAAAAAAAAA01` | HTTP 401, Tokenstring **0-mal** im Log |
| gleiche Konfiguration; `%0a%0A`-Variante | HTTP 401, Tokenstring **0-mal** im Log |
| gleiche Konfiguration; `%2f%2F`-Variante | HTTP 401, Tokenstring **0-mal** im Log |
| gleiche Konfiguration; Unicode-Prozentcodierung `%f0%9f%94%91` | HTTP 401, Tokenstring **0-mal** im Log |
| zusätzlich Umgebungsvariable `Logging__Console__LogLevel__Microsoft.AspNetCore=Trace`; Pfad `/mcp/flup_LiveProbeProviderBypassAAAAAAAAAAAAAAAA10` | HTTP 401, Tokenstring **6-mal** im Log, u. a. in `Request starting`, `Request finished` und dreimal im DfaMatcher-/Static-Asset-Routingtext |
| zusätzlich Umgebungsvariable `Logging__LogLevel__Microsoft.AspNetCore.R*uting.Matching.DfaMatcher=Trace`; Pfad `/mcp/flup_LiveProbeWildcardBypassAAAAAAAAAAAAAAAA09` | HTTP 401, Tokenstring **4-mal** im Log, u. a. als `request path` und Static-Asset-Constraint-Wert |

Die erste Gruppe bestätigt eine Teilwirksamkeit gegen die im Regressionstest verwendeten exakten Kategorieeinträge. Die beiden letzten Gruppen widerlegen jedoch die behauptete Unterschreitbarkeit direkt im realen Kestrel-/Console-Prozess.

## Testprüfung

Selbst ausgeführt:

- `dotnet test Fondslupe.slnx --configuration Release --no-restore --nologo`: **132/132 bestanden, 0 Fehler, 0 übersprungen**.
- `dotnet test tests/Fondslupe.Tests/Fondslupe.Tests.csproj --configuration Release --no-build --nologo --filter FullyQualifiedName~FrameworkLogSecretHygieneTests`: **1/1 bestanden**.
- `npm test`: nicht vorhanden (`Missing script: "test"`). Das projekteigene `npm run test:release`: **22/22 bestanden, 0 Fehler**.

Die drei Nicht-Vakuum-Wächter in `FrameworkLogSecretHygieneTests.cs:66-75` sind grundsätzlich sinnvoll: nicht-leerer Mitschnitt, positive Debug-Markierung in einer ungeklemmten Kategorie und negative Direktmarkierung in der DfaMatcher-Kategorie. Bei deaktivierter Enforcement-Registrierung müsste der Test wegen der exakt auf Trace gesetzten DfaMatcher-Regel und des dann erscheinenden `clampedMarker` rot werden; der dokumentierte Gegenbeweis ist daher glaubhaft. Der Test ist aber nicht scharf genug für die tatsächliche Auswahllogik:

- Die provider-spezifischen Testregeln in `FrameworkLogSecretHygieneTests.cs:30-32` betreffen nur exakte/tiefe geklemmte Kategorien; der einfache breitere Präfix `Microsoft.AspNetCore` fehlt.
- Der `RecordingLoggerProvider` besitzt keinen Provider-Alias. Provider-spezifische Console-Auswahl wird damit für den eigentlich ausgewerteten Mitschnitt nicht realitätsnah abgebildet.
- Wildcard-Kategorien fehlen vollständig.

## Kategorie- und Aktivierbarkeitsprüfung

- Die sieben geklemmten Teilbäume decken die konkret beobachteten aktiven Kanäle ab: Hostingdiagnostik, Routing/DfaMatcher, StaticFiles/StaticAssets/StaticWebAssets sowie Kestrel/IIS einschließlich ihrer Unterkategorien.
- In `src/Fondslupe.Web` fand ich keine `AddHttpLogging`/`UseHttpLogging`/`AddW3CLogging`/`UseW3CLogging`-Aufrufe. Diese Technologien sind daher aktuell nicht per Konfiguration aktivierbar. Residuum: Falls sie später aktiviert werden, wäre `Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware` ein pfadtragender Information-Level-Kanal außerhalb der sieben Präfixe; W3C-Logging schreibt zudem eigene Dateien außerhalb der `ILogger`-Filterlogik. Das erfordert dann eine separate Härtung.
- Die anwendungseigenen direkten Logaufrufe sind sehr wenige und enthalten keine rohen Request-Pfade: Datenbankmigration, Loopback-Warnung und konstante MCP-Warnung.
- `StatusCodePagesMiddleware` protokolliert selbst nichts; der ExceptionHandler protokolliert Exceptions, aber keinen separat formatierten Rohpfad. Ich fand keinen weiteren aktuell aktiven, eindeutig pfadtragenden Framework-Kanal außerhalb der geklemmten Liste. Diese Einschätzung ist jedoch wegen der beiden Enforcement-Umgehungen nicht entscheidungsrelevant.

## Regression und PR-Zustand

`gh pr checks 5` auf Head `8e739163b79cfa825c164ec4937de4fba12ac56b`: **7/7 grün** (`pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke-linux`, `pr-package-smoke-windows`, `pr-package-smoke`). `mergeStateStatus`: **CLEAN**. Der Arbeitsbaum war nach den Prüfungen sauber; die temporär gestarteten Serverprozesse wurden beendet.

## Residuen

Die Korrektur muss mindestens die provider-spezifische Regelbevorzugung und die offizielle Wildcard-Semantik adressieren; außerdem müssen Regressionstests genau diese beiden Konfigurationsformen gegen einen realistisch aliasierten Provider oder den echten Console-Logstrom enthalten. Bis dahin ist AK 3.1 unter vom Betreiber aktiviertem Debug-/Trace-Logging weiterhin nicht absolut erfüllt.
