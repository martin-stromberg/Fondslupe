# Finalverifikation – vervollständigte Finalkorrektur Schritt 3

Geprüfter Stand: Branch `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-2-persistenz-update-orchestrierung`, Commit `2eb559a5c5754aa8d4ae2d62689a316394178bfc` (zugleich PR-#5-Head). Ich war weder an Implementierung noch Korrektur beteiligt. Ich habe außer diesem Bericht keine Repository-Datei geändert und nichts committet. Sämtliche Live-Proben verwendeten ungültige, tokenförmige Prüfstrings; keine realen Tokens.

## Urteil

**Korrektur nicht bestätigt.**

Der Architekturwechsel zur subtraktiven `ILoggerFactory`-Dekoration schließt die beiden ursprünglich reproduzierten Regelumgehungen für direkte Logeinträge tatsächlich: Provider-Vorrang, Wildcards, Catch-alls, exakte Providerregeln und Reloads konnten in meinen eigenen Kestrel-Proben keinen Debug-/Trace-Eintrag der geklemmten Kategorien mehr durchlassen. Die behauptete absolute Klemme ist aber trotzdem nicht erreicht, weil die Dekoration **Log-Scopes ungefiltert durchreicht**. Der ASP.NET-Core-Request-Scope enthält den rohen Request-Pfad und wird anschließend bei Logeinträgen völlig ungeklemmter Kategorien mit ausgegeben. Das habe ich auf echtem Release-Kestrel live reproduziert.

Daraus folgt: Auch wenn kein einziger direkter Eintrag der sieben geklemmten Kategorien mehr durchkommt, kann ein Betreiber mit einer völlig normalen Logging-Konfiguration (`IncludeScopes`) den Tokenpfad wieder im Console-Log niederlegen. Die Regressionstests sind für die ursprünglichen zwei Mechanismen scharf, aber strukturell blind für diesen Scope-Seitenkanal.

## Abweisender Hauptbefund: RequestPath-Scope umgeht die Klemme

### Mechanismus

`FrameworkPathLogFilterEnforcement.cs` filtert nur den eigentlichen Eintrag:

- `IsEnabled` begrenzt auf Level `>= Warning` (`FrameworkPathLogFilterEnforcement.cs:155`).
- `Log<TState>` verwirft Einträge `< Warning` (`FrameworkPathLogFilterEnforcement.cs:158-170`).
- `BeginScope<TState>` wird dagegen unverändert an den inneren Logger delegiert (`FrameworkPathLogFilterEnforcement.cs:151-152`).

Der reale ASP.NET-Core-10.0.15-Code in `src/Hosting/Hosting/src/Internal/HostingApplicationDiagnostics.cs` macht genau das zum Problem:

- Zeile 105: `loggingEnabled` wird bereits mit `_logger.IsEnabled(LogLevel.Critical)` bestimmt. Die Klemme lässt Critical passieren, meldet also `true`, wenn der innere Logger Critical zulässt.
- Zeile 137: `context.Scope = Log.RequestScope(_logger, httpContext)` erzeugt den Scope trotzdem. Der Kommentar dort sagt ausdrücklich, dass der Scope für andere Level relevant sein kann.
- Zeilen 550/584/595: `HostingLogScope` enthält `RequestPath` und setzt ihn aus `HttpContext.Request.Path` beziehungsweise `PathBase + Path`.

Scopes sind in `Microsoft.Extensions.Logging` kategorieübergreifend. Wenn danach eine nicht geklemmte Kategorie innerhalb desselben Requests protokolliert und der Provider Scopes ausgibt, erscheint `RequestPath:/mcp/<TOKEN>` in diesem fremden, ungeklemmten Logeintrag. Die Eintragsklemme sieht diesen Text nie, weil er nicht Teil des verworfenen Zustands der geklemmten Kategorie ist.

### Eigene Live-Reproduktion auf echtem Release-Kestrel

Release-Build, Produktionsumgebung, Loopback, temporärem Datenverzeichnis, realem Kestrel-/Console-Prozess:

```text
ASPNETCORE_ENVIRONMENT=Production
Logging__Console__IncludeScopes=true
Logging__LogLevel__Microsoft.AspNetCore.Http.Result=Information
```

Request: `GET /mcp/flup_LiveProbeInfoScopeAAAAAAAAAAAAAAAAAA22`

Ergebnis:

- HTTP-Status: **401**
- Tokenstring im Console-Mitschnitt: **2-mal**
- wörtlich enthalten als Scope: `RequestPath:/mcp/flup_LiveProbeInfoScopeAAAAAAAAAAAAAAAAAA22`

Relevanter Mitschnittauszug:

```text
info: Microsoft.AspNetCore.Http.Result.JsonResult[1]
      => SpanId:... => ConnectionId:... => RequestPath:/mcp/flup_LiveProbeInfoScopeAAAAAAAAAAAAAAAAAA22 RequestId:...
      Setting HTTP status code 401.
info: Microsoft.AspNetCore.Http.Result.JsonResult[3]
      => SpanId:... => ConnectionId:... => RequestPath:/mcp/flup_LiveProbeInfoScopeAAAAAAAAAAAAAAAAAA22 RequestId:...
      Writing value of type '<>f__AnonymousType2`2' as Json.
```

`Microsoft.AspNetCore.Http.Result.JsonResult` ist keine der sieben geklemmten Kategorien. Der Eintrag ist bereits auf Information-Level möglich; es ist nicht einmal Debug oder Trace erforderlich. Ich habe zusätzlich die ursprüngliche Reproduktionsform `Logging__Console__LogLevel__Microsoft.AspNetCore=Trace` mit `Logging__Console__IncludeScopes=true` kombiniert: Dabei erschien ein weiterer tokenförmiger Pfad (`flup_LiveProbeTraceScopeAAAAAAAAAAAAAAAAA24`) **3-mal**, unter anderem bereits im Trace-Eintrag der ungeklemmten `Microsoft.AspNetCore.HostFiltering.HostFilteringMiddleware`. `IncludeScopes` ist eine normale Betreiber-Loggingoption. Damit ist AK 3.1 weiterhin nicht absolut erfüllt.

Zusätzliche strukturelle Verschärfung: Der eingebaute EventSource-Logger des .NET-Logging-Systems implementiert `BeginScope` nicht als Null-Scope, sondern emittiert Scope-/Activity-Ereignisse, wenn ein EventSource-Listener aktiv ist. Die Scope-Weitergabe ist also nicht nur ein Console-Formatter-Thema. Unabhängig davon übergibt `HostingApplicationDiagnostics` den Request-Pfad zusätzlich an das ASP.NET-Core-eigene Hosting-EventSource-/Telemetry-System (`RecordRequestStartEventLog` beziehungsweise Activity-Tags), sofern die jeweiligen Listener/Instrumente aktiv sind; diese Kanäle liegen vollständig außerhalb einer `ILoggerFactory`-Dekoration. Ob sie zum normativen Log-Begriff von AK 3.1 zählen, muss die Korrektur explizit klären; die Console-Scope-Reproduktion reicht für die Ablehnung bereits aus.

## Wiederholung der beiden ursprünglich reproduzierten Umgehungen

Beide Proben liefen gegen denselben Release-Build auf echtem Kestrel, nicht gegen TestServer.

| Probe | Ergebnis |
|---|---|
| `Logging__Console__LogLevel__Microsoft.AspNetCore=Trace`, Token `/mcp/flup_LiveProbeProviderBypassAAAAAAAAAAAAAAAA10` | HTTP 401, Tokenstring **0-mal** im Log. Trace war nachweislich aktiv: `Microsoft.AspNetCore.SignalR.Internal.DefaultHubDispatcher` emittierte mehrere `trce:`-Zeilen; zusätzlich erschienen ungeklemmte DataProtection-/HostFiltering-Debugausgaben. Warnungen der geklemmten StaticFiles-Kategorie kamen weiterhin durch, was die reine Untergrenze bestätigt. |
| `Logging__LogLevel__Microsoft.AspNetCore.R*uting.Matching.DfaMatcher=Trace`, Token `/mcp/flup_LiveProbeWildcardBypassAAAAAAAAAAAAAAAA09` | HTTP 401, Tokenstring **0-mal** im Log. Positive Lebendkontrolle: `Microsoft.AspNetCore.SignalR` war nachweislich auf Trace aktiv. Es erschien keine DfaMatcher-/Hosting-Diagnostics-Zeile. |

Für direkte Einträge ist die neue subtraktive Klemme gegen genau die beiden widerlegten Mechanismen daher wirksam.

## Neue eigene Umgehungsversuche

| Konfiguration/Szenario | Lebendkontrolle | Ergebnis |
|---|---|---|
| Tatsächliche Environment-Keys mit Doppelpunkt (`Logging:LogLevel:Default=Trace`, `Logging:LogLevel:Microsoft.AspNetCore.HostFiltering=Trace`) plus kleingeschriebener Doppelunterstrich-Variante einer exakten geklemmten Kategorie | `HostFiltering` Trace 2-mal | Token **0-mal** |
| `Logging__LogLevel__Default=Warning`, provider-spezifische exakte Console-Trace-Regeln für DfaMatcher und Hosting.Diagnostics, provider-spezifische positive HostFiltering-Regel | `HostFiltering` Trace 2-mal trotz globalem Warning | Token **0-mal** |
| feindliche `appsettings.json` mit globalem Trace, provider-globalem Trace, exakten Kategorien, mittlerer/trailing/namespacespannender Wildcard | SignalR Trace 13-mal, HostFiltering Trace 2-mal | Token **0-mal** |
| Reload-Szenario: zuerst strikte `appsettings.json`, dann im laufenden Prozess durch feindliche Datei ersetzt | nach dem Reload erschienen HostFiltering-Trace- und ungeklemmte Information-Einträge, obwohl der Start unter Warning lief | Token **0-mal** |
| `Logging__Console__IncludeScopes=true` plus Information für ungeklemmte `Microsoft.AspNetCore.Http.Result` | normale JsonResult-Informationen im Request | **Token 2-mal über `RequestPath`-Scope** |

Die ersten vier Zeilen bestätigen die Stärke der Eintragsklemme gegen Konfigurationsformen und Reloads. Die letzte Zeile widerlegt die Gesamtkorrektur.

## Architektur-Verifikation im Einzelnen

### (a) Gilt die Dekoration für alle Logger-Erzeugung?

Für den normalen ASP.NET-Core-DI-Pfad über `ILoggerFactory` weitgehend ja:

- `ApplyTo` läuft in `Program.cs:25` vor `builder.Build()` in `Program.cs:82`.
- `HostApplicationBuilder`/`WebApplicationBuilder` registrieren Logging-Dienste beim Erzeugen des Builders, bauen aber noch nicht den eigentlichen Serviceprovider. Die produktiven Framework-Logger werden erst beim/ nach dem Build über `host.Services` erzeugt.
- `ILogger<T>` wird stockmäßig über den `ILoggerFactory`-Dienst erzeugt und erreicht daher den Decorator.
- Die von mir reflektierte Framework-/Paketoberfläche fand keine produktiven Konstruktoren der aktuell geladenen ASP.NET-Core-, MCP- oder msTools-Komponenten, die `LoggerFactory` konkret oder `IEnumerable<ILoggerFactory>` injizieren. Der einzige Reflexionstreffer war der interne `LoggerFactoryDebugView` der Logging-Bibliothek selbst.

Die Aussage „alle Logger-Erzeugung“ ist dennoch zu stark:

1. `ApplyTo` registriert den konkreten `LoggerFactory` ungewrappt als eigenen Dienst (`FrameworkPathLogFilterEnforcement.cs:70`). Jede Komponente, die bewusst `LoggerFactory` statt `ILoggerFactory` injiziert, erhält eine ungeklemmte Fabrik.
2. Die ursprüngliche Stock-Registrierung `ILoggerFactory -> LoggerFactory` bleibt in der ServiceCollection zusätzlich bestehen. Meine eigenständige DI-Probe mit derselben Registrierungsform ergab: Einzelauflösung war der Wrapper, `IEnumerable<ILoggerFactory>` enthielt aber zwei Einträge, und der erste war eine eigenständige ungewrappte `Microsoft.Extensions.Logging.LoggerFactory`. Die konkrete Selbstregistrierung war sogar eine dritte Instanz. In den aktuell geladenen Komponenten fand ich keinen solchen Consumer; es ist also kein reproduzierter aktiver Exploit, aber ein Architektur-Residuum und eine falsche Totalitätsbehauptung.
3. Beliebiger externer Code kann ohnehin `new LoggerFactory(...)` oder `LoggerFactory.Create(...)` außerhalb des Containers erzeugen. Eine DI-Dekoration kann dagegen prinzipiell nichts ausrichten. Für die aktuelle ASP.NET-Core-Infrastruktur ist das nicht der beobachtete Pfad; für die dokumentierte Garantie muss die Schutzgrenze präzise benannt werden.

Entscheidend ist aber: Selbst entlang des korrekten, normalen `ILoggerFactory`-Pfads scheitert die Garantie am oben reproduzierten Scope-Kanal.

### (b) Selbstregistrierung/Konstruktorauswahl

Die Konstruktoraussage ist im Kern korrekt. Der .NET-10-Quellcode von `LoggingServiceCollectionExtensions` registriert stockmäßig `ServiceDescriptor.Singleton<ILoggerFactory, LoggerFactory>()`. Die Registrierung `services.AddSingleton<LoggerFactory>()` verwendet denselben Implementierungstyp und damit dieselbe DI-Konstruktorauswahl. Die reflektierten .NET-10-Konstruktoren umfassen die Provider-/`IOptionsMonitor<LoggerFilterOptions>`-Formen; die innere Fabrik behält dadurch Providerdispatch, Regeln und Reloadverhalten. `LoggerFactory` meldet sich per `IOptionsMonitor.OnChange` und frischt auch bereits gecachte Logger bei Reloads auf. Ich fand keinen Konstruktionsfehler.

Ein innerer Cache ist ebenfalls kein Umgehungspfad für die Eintragsklemme: Selbst wenn die innere Fabrik einen Kategorie-Logger schon gecacht hätte, ruft der Decorator diesen Composite-Logger nur einmal ab und legt die subtraktive Hülle außenherum. `Log` und `IsEnabled` gehen dadurch weiterhin zuerst durch die Klemme.

### (c) Umgehungspfade und Kategorieabdeckung

- Der praktisch nachgewiesene Umgehungspfad ist nicht dasCaching, sondern der ungefilterte `BeginScope`-Kanal.
- Die sieben Präfixe in `FrameworkPathLogFilterEnforcement.cs:46-55` decken die konkret beobachteten direkten pfadtragenden Kanäle der aktuellen Anwendung ab: Hostingdiagnostik, Routing/DfaMatcher, StaticFiles/StaticAssets/StaticWebAssets sowie Kestrel/IIS.
- In `src/Fondslupe.Web` fand ich keine `AddHttpLogging`/`UseHttpLogging`/`AddW3CLogging`/`UseW3CLogging`-Aufrufe. HttpLogging ist daher aktuell nicht aktiviert. Residuum: Bei späterer Aktivierung wäre `Microsoft.AspNetCore.HttpLogging.*` ein eigenständiger relevanter Kategoriebaum; W3C schreibt zudem eigene Dateien außerhalb der `ILogger`-Klemme.
- Die in der Broad-Trace-Liveprobe sichtbaren zusätzlichen aktiven Kategorien (`Microsoft.AspNetCore.DataProtection.*`, `Microsoft.AspNetCore.HostFiltering.*`, `Microsoft.AspNetCore.Http.Connections.*`, `Microsoft.AspNetCore.Http.Result.*`, `Microsoft.AspNetCore.SignalR.*`) zeigten keine direkte Niederlegung des `/mcp`-Pfads in ihren eigenen Nachrichten. DataProtection protokollierte lokale Schlüsseldateipfade, HostFiltering den Host, SignalR Hubmethoden. Das entbindet aber nicht vom Scope-Befund, weil gerade diese ungeklemmten Kategorien den fremden RequestPath-Scope ausgeben können.
- Weitere Zukunfts-/Hosting-Residuen: `Microsoft.AspNetCore.Server.HttpSys` bei einem anderen Serverhost, eigene EventSource-/W3C-/Telemetry-Kanäle außerhalb `ILogger` und jede neue Middleware mit pfadtragendem Verbose-Logging. Die Präfixliste ist damit keine dauerhafte semantische Inventargarantie.

### (d) Präfixvergleich/Schreibweisen

`IsClampedCategory` verwendet `StartsWith(..., StringComparison.OrdinalIgnoreCase)` (`FrameworkPathLogFilterEnforcement.cs:75-86`). Das ist ordinal und culture-unabhängig, aber bewusst case-insensitiv. Das entspricht der Kategorie-Matching-Richtung des .NET-Regelselectors. Ich sehe darin keinen Bypass: Die konkret emittierenden Kategorienamen werden vom Framework als feste Typ-/Zeichenketten erzeugt und nicht aus der Betreiberkonfiguration übernommen. Eine Konfiguration kann die Schreibweise der realen Kategorie nicht verändern. Die fehlende Segmentgrenze (`Microsoft.AspNetCore.RoutingFoo` würde ebenfalls geklemmt) ist eine Überklemmung, keine Unterschreitung.

## Tests und Gegenbeweis

Selbst ausgeführt:

- `dotnet test Fondslupe.slnx --configuration Release --nologo`: **133/133 bestanden, 0 Fehler, 0 übersprungen**.
- `npm run test:release`: **22/22 bestanden, 0 Fehler**.
- `dotnet test tests/Fondslupe.Tests/Fondslupe.Tests.csproj --configuration Release --no-build --nologo --filter FullyQualifiedName~FrameworkLogSecretHygieneTests`: **2/2 bestanden**.
- Eigenen Gegenbeweis in einer temporären `git archive`-Kopie durchgeführt: Dort nur die `ApplyTo`-Zeile auskommentiert und denselben Filterlauf gestartet. Ergebnis: **beide Hygiene-Tests rot**. Der Bindungsschärfe-Test zeigte die positiven Provider-/Wildcard-Kontrollen und zugleich die dann ungeklemmten DfaMatcher-/Hosting-Diagnostics-Marker; der Haupttest scheiterte bereits am direkten `clampedMarker`. Der behauptete Gegenbeweis ist damit glaubwürdig und von mir unabhängig reproduziert.

Bindungsschärfe der Tests im positiven Sinne:

- Der Recording-Provider trägt jetzt `[ProviderAlias("Recording")]` (`UpdateApiTestHost.cs:205-207`), daher binden provider-spezifische Regeln realistisch.
- Der zweite Test beweist mit gepinntem globalem Warning-Level, dass provider-spezifische und Wildcard-Regeln in ungeklemmten Kontrollkategorien tatsächlich wirken, während die Klemme direkte Debug-Aufrufe geklemmter Kategorien verwirft und Warning durchlässt.

Entscheidende Testlücke:

- `RecordingLoggerProvider.Logger.BeginScope` gibt immer `null` zurück (`UpdateApiTestHost.cs:234-238`). Scopes werden also im Test nicht gespeichert, nicht an andere Einträge gehängt und nicht formatiert.
- Es gibt keinen Test mit `IncludeScopes`, keinen scope-sensitiven Provider und keine Assertion auf `RequestPath`.
- Deshalb sind die 2/2 grünen Hygiene-Tests zwar echte Regressionstests für die alten Regelmechanismen, aber kein Gegenbeweis für die behauptete absolute Secret-Hygiene.

## Regression und PR-Zustand

`gh pr checks 5` auf Head `2eb559a5c5754aa8d4ae2d62689a316394178bfc`: **7/7 grün**:

- `pr-static-quality`
- `pr-build-test`
- `pr-security-scan`
- `pr-package-build`
- `pr-package-smoke-linux`
- `pr-package-smoke-windows`
- `pr-package-smoke`

`mergeStateStatus`: **CLEAN**.

Der Repository-Arbeitsbaum war vor dem Überschreiben dieses Berichts sauber. Die von mir gestarteten Kestrel-Prozesse wurden jeweils beendet; Build-/Compiler-Serverprozesse von dotnet sind keine Fondslupe-Server und wurden nicht als Prüfprozesse gewertet.

## Residuen / erforderliche Korrekturrichtung

1. **Abweisend:** Die Scope-Behandlung ist Teil der Secret-Grenze. Solange `BeginScope` in geklemmten Kategorien unverändert durchgereicht wird, kann `HostingLogScope.RequestPath` in ungeklemmten Einträgen landen. Eine Korrektur muss entweder solche Scopes verhindern/sanitisieren oder anderweitig nachweisen, dass kein pfadtragender Scope einen Provider erreicht. Dieser Nachweis muss scope-sensitiv sein; Eintragsfilter allein reichen nicht.
2. Die Totalitätsbehauptung der Fabrikdekorierung muss präzisiert oder die Registrierung gehärtet werden: konkrete `LoggerFactory`-Auflösung, `IEnumerable<ILoggerFactory>` und manuell erzeugte Fabriken sind außerhalb beziehungsweise am Rand der aktuellen Hülle.
3. EventSource-, W3C-, Activity-/Telemetry-Kanäle sind keine `ILogger`-Einträge und werden von dieser Architektur nicht erfasst. Für AK 3.1 muss der normative Log-/Persistenzbegriff eindeutig abgedeckt werden.
4. Die Regressionstests müssen mindestens eine scope-sensitiven Provider oder eine echte Console-`IncludeScopes`-Probe enthalten. Ohne diesen Nachweis bleibt die Testsuite trotz 133/133 und glaubwürdigem altem Gegenbeweis für den entscheidenden Seitenkanal blind.
