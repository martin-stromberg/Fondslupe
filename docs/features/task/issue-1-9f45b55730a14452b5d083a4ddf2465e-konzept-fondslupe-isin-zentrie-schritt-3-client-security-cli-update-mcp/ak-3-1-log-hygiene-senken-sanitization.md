# AK 3.1 — Log-Hygiene: Problemverlauf, Alternativen und Senken-Sanitization

Dieses Artefakt dokumentiert den vollständigen Problem- und Lösungsverlauf des Abweichungskomplexes AK-3.1-Log-Hygiene. Es ergänzt `review.md`; die älteren Abschnitte dort bleiben als chronologische Zwischenstände erhalten, auch wo spätere Verifikationen ihre Totalitätsannahmen widerlegt haben.

## 1. Das Problem

AK 3.1 ist absolut formuliert: Ein Maschinentoken darf nach seiner einmaligen Ausgabe bei Provisionierung oder Rotation nicht erneut in Antworten, Datenbanken oder Logs erscheinen. Das Tokenformat ist exakt `flup_` plus 43 base64url-Zeichen; die 43 Zeichen kodieren 32 kryptographische Zufallsbytes (`ClientTokenService.cs`, `MachineTokenShape.cs`).

Das relevante Angriffsmodell ist nicht die Exfiltration eines unbekannten Tokens. Es reicht bereits, dass ein Client oder ein Akteur, der ein gültiges Token kennt oder bedient, dieses absichtlich in einem URL-Pfad wie `/mcp/<TOKEN>` platziert. Auch eine versehentliche Niederlegung ist denkbar, etwa durch fehlerhafte Agenten- oder Proxykonfiguration. Der Pfad erreicht ASP.NET Core vor jeder anwendungseigenen Middleware. Der MCP-JSON-RPC-Guard kann daher den Pfad nicht mehr kanonisieren, bevor Framework-Komponenten ihn sehen.

Mehrere ASP.NET-Core-Diagnostiken protokollieren den rohen Pfad oder die rohe URL bei ausführlichen Loglevels. Besonders relevant sind Hostingdiagnostik (`Request starting/finished` bereits auf Information), Routing-/DfaMatcher-Debugausgaben, Static-Assets-/Static-Files-Auflösung sowie Kestrel-/IIS-Transport- und Bad-Request-Diagnostik. Hinzu kommt der weniger offensichtliche Scope-Mechanismus: ASP.NET Core erzeugt pro Request einen `HostingLogScope` mit `RequestPath`. Scopes sind kategorieübergreifend. Selbst wenn die emittierende Hosting- oder Routing-Kategorie gefiltert wird, kann eine völlig andere, ungefilterte Kategorie denselben Request-Scope mit ausgeben, sobald ein Provider `IncludeScopes` verwendet.

Die zentrale Schwierigkeit ist damit nicht eine einzelne bekannte Logzeile, sondern die Kombination aus:

- framework-interner Protokollierung vor der Anwendungsgrenze,
- betreibergesteuerten Loglevels bis Trace,
- provider-spezifischen und Wildcard-Filterregeln,
- kategorieübergreifenden Scopes,
- Exceptions und strukturiertem State als weiteren Textträgern,
- zukünftigen Framework-Kategorien oder Providern, die eine Inventarliste unzuverlässig machen.

## 2. Chronologie der Versuche

### Versuch 1: Regelchirurgie im Logging-Filter

Die erste Korrektur versuchte, Filterregeln für die bekannten pfadführenden Framework-Kategorien so umzubauen, dass kein Betreiber sie unterbieten konnte. Diese Lösung scheiterte an der tatsächlichen `LoggerRuleSelector`-Semantik von .NET:

1. Provider-spezifische Regeln schlagen globale Regeln unabhängig von der Kategorielänge. Ein breiter Console-Trace für `Microsoft.AspNetCore` kann daher eine sehr lange globale Bodenregel aushebeln.
2. Kategoriepatterns unterstützen ein `*` mit literalem Präfix/Suffix-Matching. Ein Muster wie `Microsoft.AspNetCore.R*uting.Matching.DfaMatcher` beginnt nicht mit dem literalen Kategoriepräfix, passt aber genau auf die reale Kategorie.
3. Catch-all-, Alias-, Tie-Break- und Reload-Verhalten machen eine defensive Nachimplementierung der Regelsemantik fehleranfällig.

Die Finalverifikation reproduzierte beide Umgehungen auf echtem Kestrel. Damit war gezeigt: Regelchirurgie ist keine beweisbare Sicherheitsgrenze.

### Versuch 2: Kategorie-Klemmung durch Fabrikdekoration

Die zweite Korrektur dekorierte die `ILoggerFactory` und klemmte sieben bekannte Framework-Kategoriebäume rein subtraktiv auf mindestens Warning. Das schloss die beiden ursprünglichen Regelumgehungen für direkte Logeinträge tatsächlich: Providerregeln, Wildcards, Catch-alls und Reloads konnten die verworfenen Einträge nicht wieder aktivieren.

Die anschließende Finalverifikation fand jedoch den strukturell wichtigeren Seitenkanal:

- `BeginScope` wurde unverändert durchgereicht.
- `HostingApplicationDiagnostics` erzeugt den `HostingLogScope`, sobald der Logger auf irgendeinem hohen Level aktiv ist; dafür genügt bereits Critical.
- Der Scope enthält `RequestPath` mit dem rohen Pfad.
- Ein ungeklemmter Eintrag etwa von `Microsoft.AspNetCore.Http.Result.JsonResult` gab diesen Scope bei `IncludeScopes=true` bereits auf Information aus.

Zusätzlich wies die Verifikation Totalitätsmängel der Verdrahtung nach: Die konkrete `LoggerFactory` war als eigener Dienst ungewrappt auflösbar, und die ursprüngliche Stock-Registrierung blieb in `IEnumerable<ILoggerFactory>` sichtbar. In den damals geladenen Framework-Komponenten wurde kein solcher Consumer gefunden; es war also kein aktiver Exploitpfad, aber eine falsche Totalitätsbehauptung.

### Strukturelle Ursache des Scheiterns quellbasierter Ansätze

Beide Versuche waren quellbasiert: Sie versuchten zu bestimmen, welche Kategorie oder welcher Mechanismus ein gefährliches Datum erzeugt. Diese Position ist für AK 3.1 prinzipiell schwach:

- Scope-Daten wandern quer durch Kategorien; die Kategorie des Eintrags sagt nichts über den Inhalt seiner Scopes.
- Ein Token kann in Nachricht, formatiertem State, strukturierten Schlüsseln/Werten, Scope-Objekten oder Exception-Texten stehen.
- Framework-Versionen und künftige Middleware können neue Kategorien oder neue Scope-Formen einführen.
- Provider formatieren unterschiedlich: Simple Console nutzt vorrangig `ToString` der Scope-Objekte; JSON Console erkennt zusätzlich `IEnumerable<KeyValuePair<string,object?>>`; EventSource- und strukturierte Provider können State direkt lesen.

Eine vollständige Quellinventur müsste daher nicht nur alle Kategorien, sondern alle Datenformen und alle zukünftigen Providerauswertungen kennen. Das ist keine stabile beweisbare Grenze.

## 3. Betrachtete Alternativen

### A. Kategorie-Klemmung weiteriterieren

Denkbar war, zusätzlich Scopes in geklemmten Kategorien zu verwerfen oder die Kategorieliste zu erweitern. Das wurde verworfen:

- Es bleibt eine Inventurannahme über Quellen und Kategorien.
- Der Scope kann auch von zukünftigen oder bislang unbekannten Komponenten erzeugt werden.
- Das Verwerfen von Scopes zerstört korrelative Diagnostik (`SpanId`, `TraceId`, Verbindungs- und Request-Kontext) weit über das eigentliche Problem hinaus.
- Die Klemmung kostet Framework-Diagnostikfähigkeit: Selbst harmlose Routing-/Hosting-Debuginformationen werden unterdrückt, obwohl nur die tokenförmige Zeichenkette geheim ist.

### B. Provider-Wrapper

Ein direkter Wrapper um jeden `ILoggerProvider` liegt nahe, weil Provider die Senken besitzen. Er wurde aus mehreren Gründen nicht als alleinige Hauptarchitektur gewählt:

- Der .NET-Aliasmechanismus liest `ProviderAliasAttribute` am konkreten Providertyp. Eine generische Hülle verändert diesen Typ und würde provider-spezifische Regeln still brechen oder benötigte fragile dynamische Typbildung.
- Provider erhalten Scopes über `ISupportExternalScope.SetScopeProvider`; ein reiner Provider-Logger-Wrapper sieht diese Scope-Objekte nicht notwendigerweise in der Form, in der der Formatter sie später rendert.
- Provider-interne Formatierung ist bewusst nicht standardisiert. Die Hülle müsste deshalb sowohl Nachrichten-State als auch den externen Scope-Provider kohärent behandeln, nicht nur `ILogger.Log` abfangen.

Die Analyse war dennoch nützlich: Sie führte zur Notwendigkeit, Scopes an der Scope-Enumerator-Grenze und nicht nur in `BeginScope` zu behandeln.

### C. Bedrohungsmodell verhandeln

Eine weitere Alternative wäre gewesen, Trace-/Debug-Logging oder `IncludeScopes` als nicht normativen Betriebsmodus zu erklären. Das wurde nicht gewählt, weil AK 3.1 absolut formuliert ist und die Security-Testarchitektur Trace-Level ausdrücklich als härtesten Mitschnitt betrachtet. Der Owner entschied daher bewusst gegen eine Aufweichung des Bedrohungsmodells und für eine technisch absolute Lösung innerhalb der `ILogger`-Grenze.

### D. Gewählt: Senken-Sanitization — Position statt Ursache

Die finale Architektur verschiebt den Prüfpunkt von der Entstehung zur Ausgabe innerhalb des dependency-injectierten `ILogger`-Systems. Es ist irrelevant, ob ein tokenförmiger String aus URL-Pfad, Scope, Exception, strukturiertem State oder einer künftigen Kategorie stammt: Bevor ein Eintrag oder Scope die Stock-Composite-Logger- beziehungsweise Scope-Provider-Grenze zu irgendeinem Provider passiert, wird die exakte Tokenform durch `flup_***` ersetzt.

Der Vorteil ist ein einziger benennbarer Prüfpunkt:

- Provider bleiben unverändert und behalten ihre Aliase, Filterregeln, Formatter und Reloads.
- Harmlose Framework-Trace-Diagnostik bleibt verfügbar; die Kategorie-Klemmung ist nicht mehr nötig.
- Nachrichten, strukturierte State-Werte, Exceptions, explizite Scopes und aktivitätsgenerierte Logging-Scopes werden einheitlich behandelt.
- Die Lösung ist nicht von einer Inventarliste zukünftiger Kategorien abhängig.

## 4. Finale Architektur

### Tokenform und Maskierung

`src/Fondslupe.Web/Security/MachineTokenShape.cs:15` und `:38` implementieren Erkennung und Maskierung:

- das ausgegebene Tokenpräfix ist exakt `flup_`; die Erkennung sucht dieses Präfix seit der Schritt-4-Härtung ordinal, aber case-insensitiv. Großschreibungsvarianten wie `FLUP_` sind keine gültigen Tokens, werden aber als billige konservative Härtung ebenfalls maskiert,
- exakt 43 folgende Zeichen aus dem base64url-Alphabet `A-Z`, `a-z`, `0-9`, `-`, `_`,
- Ersetzung jedes Volltreffers durch `flup_***`,
- alle Vorkommen in einer Zeichenkette werden ersetzt,
- ordinaler, kulturunabhängiger Vergleich; lediglich die Präfixsuche ignoriert Groß-/Kleinschreibung,
- Vorprüfung über natives ordinales `IndexOf` des Präfixes; ohne Präfix entsteht keine Kopie.

Kollisionsarmut: Ein Treffer verlangt 43 Zeichen aus einem 64-Zeichen-Alphabet in exakter Form. Zufällige harmlose Texte dieser Länge sind praktisch nicht zu erwarten. Bewusst konservativ wird auch dann maskiert, wenn die 48 Zeichen Teil einer längeren base64url-artigen Zeichenkette sind, weil in dieser Zeichenkette faktisch ein vollständig geformtes Token enthalten sein kann. Zu kurze Formen oder Formen mit Zeichen außerhalb des Alphabets bleiben unverändert; das ist durch Tests abgedeckt.

### Fabrik- und DI-Totalität

`src/Fondslupe.Web/Security/MachineTokenLogSanitization.cs:38` ersetzt die Stock-`ILoggerFactory`-Registrierung statt sie nur zu überlagern:

- alle vorhandenen `ILoggerFactory`- und konkreten `LoggerFactory`-Deskriptoren werden entfernt,
- die Stock-`LoggerFactory` wird in einem privaten Holder per `ActivatorUtilities.CreateInstance<LoggerFactory>` erzeugt; dadurch bleiben Konstruktorwahl, Providerdispatch, Filterregeln, Aliase und Reloads framework-eigen,
- genau eine sanitizing `ILoggerFactory` wird registriert,
- die konkrete ungewrappte Fabrik ist weder einzeln noch über `IEnumerable<ILoggerFactory>` auflösbar,
- `ILogger<T>` verwendet dieselbe sanitizing Fabrik.

Die DI-Probe `DependencyInjection_ExposesOnlyTheSanitizingFactory` (`tests/Fondslupe.Tests/Security/FrameworkLogSecretHygieneTests.cs:213`) prüft Einzelauflösung, Enumeration, konkrete `LoggerFactory` und `ILogger<T>`.

Eine präzise Grenze bleibt: Code kann jederzeit völlig außerhalb des Containers manuell `new LoggerFactory(...)` oder `LoggerFactory.Create(...)` verwenden. Gegen eine solche bewusste Umgehung der Dependency-Injection-Architektur kann keine DI-Dekoration schützen. In der Anwendung ist das kein Framework-Pfad; die Garantie bezieht sich auf die produktive, dependency-injectierte Logging-Pipeline.

### Einträge, State und Exceptions

`SanitizingLogger` (`MachineTokenLogSanitization.cs:309`) liegt außerhalb des Stock-Composite-Loggers:

- Der formatterbasierte finale Nachrichtentext wird lazy im normalen Logging-Pfad erzeugt und vor Providerübergabe maskiert.
- Der State selbst wird ersetzt, weil strukturierte Provider nicht nur den Formatter aufrufen, sondern Schlüssel/Werte direkt lesen können.
- Schlüssel und Werte von `IEnumerable<KeyValuePair<string,object?>>` werden rekursiv bis zu einer begrenzten Tiefe sanitiziert; die key/value-Form bleibt für strukturierte Provider erhalten.
- `ToString` der State-/Scope-Hülle bleibt die maskierte Originaldarstellung. Das ist wichtig, weil Simple Console Scopes per `TextWriter.Write(scope)` rendert.
- Exceptions werden durch eine Fassade ersetzt, deren `Message`, `StackTrace` und vollständiges `ToString` maskierte Originaldiagnostik enthalten (`MachineTokenLogSanitization.cs:345`). Der vollständige textuelle Stack-/Inner-Exception-Verlauf bleibt damit erhalten, aber tokenfrei.
- Deaktivierte Level werden vor Sanitization über `inner.IsEnabled` verworfen; es entsteht kein Sanitizing-Aufwand für komplett deaktivierte Einträge.

### Scopes inklusive Activity-Kontext

Explizite `BeginScope`-Werte werden bereits am Logger maskiert. Das allein reicht nicht: Der .NET-eigene Scope-Provider kann Activity-Trace-Kontext und bei Aktivierung Activity-Tags/Baggage selbst erzeugen, ohne dass diese Objekte je durch `ILogger.BeginScope` laufen.

Deshalb ersetzt `SanitizingExternalScopeProvider` (`MachineTokenLogSanitization.cs:86`) den internen Scope-Provider des Frameworks. Die Implementierung spiegelt die relevante .NET-10-Reihenfolge und Semantik:

1. Activity-Grundscope mit SpanId/TraceId/ParentId/TraceState/TraceFlags gemäß `LoggerFactoryOptions.ActivityTrackingOptions`,
2. optional Activity-Tags,
3. optional Activity-Baggage,
4. explizit gepushte Scopes in äußerer-nach-innerer-Reihenfolge.

Der entscheidende Unterschied: Bei `ForEachScope` wird jedes Scope-Objekt unmittelbar vor Übergabe an den Provider-Callback sanitiziert. Damit sind auch infrastructurell erzeugte Activity-Tag-/Baggage-Scopes abgedeckt. Der Regressionstest `ActivityTagsAndBaggage_AreSanitized_WhenActivityTrackingIncludesThem` (`FrameworkLogSecretHygieneTests.cs:184`) aktiviert Tags und Baggage ausdrücklich und beweist die Maskierung bei nachweislich aktivem Activity-Tracking.

Die .NET-Interna-Verifikation ergab für Console-Provider:

- Simple Console schreibt Scope-Objekte über `TextWriter.Write(scope)`, also faktisch `ToString`.
- JSON Console nutzt `scope.ToString()` und, falls vorhanden, die `IEnumerable<KeyValuePair<string,object?>>`-Enumeration.
- Die Sanitizing-Hüllen bedienen beide Formen: maskiertes `ToString` plus maskierte Enumeration.

### Entscheidung zur bisherigen Kategorie-Klemmung

Die Kategorie-Klemmung wurde entfernt. Begründung:

1. Sie war für AK 3.1 selbst im besten Fall unvollständig, weil Scopes kategorieübergreifend wirken.
2. Die Senken-Sanitization trägt die Token-Garantie positionsbasiert für sämtliche Kategorien und Provider der DI-Pipeline.
3. Eine zusätzliche Klemmung würde keine Secret-Sicherheit mehr erhöhen, aber weiterhin harmlose Framework-Diagnostik unterdrücken.
4. Der Endstand gewinnt die Diagnostikfähigkeit zurück: Debug-/Trace-Meldungen der früher geklemmten Kategorien fließen wieder, lediglich tokenförmige Zeichenketten werden maskiert. Der Regressionstest `HostileProviderAndWildcardRules_BindThroughStockRuleSelection_WithoutBreakingSanitization` (`FrameworkLogSecretHygieneTests.cs:92`) beweist genau das.

## 5. Regressionstests und Nicht-Vakuum-Nachweise

Die erweiterte Suite umfasst sechs fokussierte Hygiene-Tests:

| Test | Nachweis |
|---|---|
| `ForcedTraceLoggingWithScopes_RequestPathToken_IsMaskedInEveryLogEntry` (`:19`) | GET `/mcp/<tokenförmig>` bei erzwungenem Trace, provider-spezifischen Regeln, Wildcards und `IncludeScopes`; Token 0-mal, maskierter `RequestPath` und SpanId nachweislich vorhanden |
| `HostileProviderAndWildcardRules_BindThroughStockRuleSelection_WithoutBreakingSanitization` (`:92`) | Provider-/Wildcard-Regeln sind real wirksam; harmlose Framework-Debugdiagnostik fließt wieder, Tokens werden maskiert |
| `Matrix_MessageStateScopesAndExceptions_AreMasked_AndNonTokenShapesSurvive` (`:127`) | Klartextnachricht, mehrere Tokens in einer Zeile, Exception inklusive Inner Exception, String-Scope, strukturierter Scope, ungeklemmte Information-Kategorie, Nicht-Treffer bleiben unmaskiert |
| `ActivityTagsAndBaggage_AreSanitized_WhenActivityTrackingIncludesThem` (`:184`) | aktivitätsgenerierte Tags/Baggage als Scope-Seitenkanal |
| `DependencyInjection_ExposesOnlyTheSanitizingFactory` (`:213`) | Einzelauflösung, `IEnumerable<ILoggerFactory>`, konkrete `LoggerFactory`, `ILogger<T>` |
| `RecordingProviderCounterproof_UnsanitizedStockFactory_CanExposeToken` (`:234`) | der Mitschnittprovider kann unmaskierte Tokens prinzipiell sehen; Absence-Assertions sind nicht blind |

Die frühere strukturelle Testlücke ist geschlossen: `RecordingLoggerProvider` implementiert jetzt `ISupportExternalScope` (`tests/Fondslupe.Tests/Security/UpdateApiTestHost.cs:209`), reicht `BeginScope` real in den Scope-Provider (`:270`) und hängt die aktuellen Scopes an jeden Mitschnitteintrag (`:245`, `:282`). Er bleibt mit `[ProviderAlias("Recording")]` alias-realistisch für provider-spezifische Regeln.

Der manuelle Gegenbeweis wurde mit vorübergehend auskommentierter `MachineTokenLogSanitization.ApplyTo`-Registrierung wiederholt. Derselbe Haupttest wurde rot und zeigte das Prüftoken mehrfach im Mitschnitt, unter anderem in Hosting-Start/Ende, DfaMatcher-Debugmeldungen und scope-behafteten JsonResult-Einträgen. Nach Wiederherstellung ist die Suite grün.

## 6. Live-Kestrel-Proben

Beide Live-Proben liefen gegen einen Release-Build in Produktionsumgebung auf Loopback mit echtem Kestrel und echter Console-Pipeline, temporärem Datenverzeichnis und ausschließlich ungültigen tokenförmigen Prüfstrings. Keine realen Tokens wurden verwendet.

### Probe 1 — IncludeScopes plus Information auf ungeklemmter Ergebniskategorie

Umgebung:

```text
ASPNETCORE_ENVIRONMENT=Production
Logging__Console__IncludeScopes=true
Logging__LogLevel__Microsoft.AspNetCore.Http.Result=Information
```

Ergebnis für `GET /mcp/<TOKEN>`:

- HTTP 401,
- exakter Prüftoken: **0-mal** im Console-Mitschnitt,
- `flup_***`: 6-mal,
- `RequestPath:/mcp/flup_***`: 4-mal,
- 19 Information-Zeilen und 10 SpanId-Vorkommen nachweislich aktiv,
- die ursprünglich undichte JsonResult-Kategorie erschien mit maskiertem RequestPath-Scope.

### Probe 2 — IncludeScopes plus provider-spezifischem AspNetCore-Trace

Umgebung:

```text
ASPNETCORE_ENVIRONMENT=Production
Logging__Console__IncludeScopes=true
Logging__Console__LogLevel__Microsoft.AspNetCore=Trace
```

Ergebnis für `GET /mcp/<TOKEN>`:

- HTTP 401,
- exakter Prüftoken: **0-mal** im Console-Mitschnitt,
- `flup_***`: 16-mal,
- `RequestPath:/mcp/flup_***`: 10-mal,
- 118 Debug- und 17 Trace-Zeilen nachweislich aktiv,
- Hosting-/Routing-Pfadtexte und Scope-Zeilen erschienen maskiert statt unterdrückt.

Damit ist insbesondere die zuvor immer wieder fallende Probe — Token im RequestPath-Scope bei aktiven Scopes — jetzt nicht-vakuös geschlossen.

## 7. Gesamtteststand nach der Korrektur

- `dotnet test Fondslupe.slnx --configuration Release --nologo --no-restore`: **137/137 bestanden, 0 Fehler, 0 übersprungen**.
- `dotnet format Fondslupe.slnx --verify-no-changes --no-restore`: Exit 0.
- `npm run test:release`: **22/22 bestanden**.

## 8. Verbleibende Grenzen und Bewertung

1. **Kanäle außerhalb `ILogger`:** ASP.NET-Core-`HostingEventSource`, DiagnosticListener/Activity-Telemetry, W3C-Logging-Dateien oder direkte OpenTelemetry-Exporter sind keine `ILogger`-Senken. Die Sanitization kann dort prinzipiell nicht greifen. In der aktuellen Anwendung sind W3C/HttpLogging nicht registriert und keine externen Telemetrie-Exporter aktiviert. Der eingebaute `Microsoft.Extensions.Logging.EventSource`-Provider ist dagegen Teil der `ILogger`-Pipeline: Seine Einträge und `BeginScope`-Events erhalten den bereits sanitizierten State; Activity-Logging-Scopes werden zusätzlich am sanitizing Scope-Provider maskiert. Reine Betriebs-/Telemetrie-Kanäle außerhalb `ILogger` bleiben eine dokumentierte Restgrenze und müssen bei künftiger Aktivierung separat bewertet werden.
2. **Manuell erzeugte Fabriken:** Eine bewusst außerhalb des Containers erzeugte `LoggerFactory` ist nicht Teil der DI-Garantie. Das ist keine versteckte Lücke, sondern die Grenze jeder DI-Dekoration.
3. **Transformierte Deposition durch tokenkennende Akteure:** Die Sanitization erkennt die kanonische Tokenform inklusive der konservativ behandelten Groß-/Kleinschreibungsvariante des Präfixes. Ein Akteur, der ein gültiges Token bereits kennt, kann dasselbe Geheimnis jedoch in beliebig transformierter Form niederlegen — etwa base64-/hex-kodiert, url-codiert über mehrere Ebenen, umgekehrt, mit eingestreuten Steuerzeichen, zerschnitten über mehrere strukturierte Felder oder erst durch einen späteren Parser rekombinierbar. Diese Klasse ist mit einer exakten Formprüfung prinzipiell nicht vollständig schließbar: Jede zusätzliche erkannte Transformation erzeugt neue Umgehungen und zunehmend falsche Treffer in harmlosem Text, und feldübergreifende oder kontextabhängige Rekombination ist an einer einzelnen Logsenke nicht mehr eindeutig rekonstruierbar. Die Senken-Sanitization verhindert deshalb die unbeabsichtigte oder direkte Niederlegung der kanonischen Tokenform, nicht den bewussten Diebstahl eines bereits bekannten Tokens durch dessen berechtigten Besitzer. Schutz gegen missbräuchliche Nutzung bleiben Scopes, Widerruf, IP-Regeln, Audit und Rotation.
4. **Beliebig reflexive Custom-Provider:** Für nicht-key/value-förmige Objektgraphen werden Objekte hinter eine maskierte Fassade gestellt. Dadurch verlieren spezialisierte Provider die Möglichkeit, beliebige interne Felder dieser Objekte zu reflektieren. Das ist eine bewusste Sicherheitsentscheidung; normale Nachrichten, key/value-State, Exceptions und Framework-Scopes behalten ihre Diagnostikform.
5. **Performance:** Für deaktivierte Einträge entsteht kein Sanitizing-Aufwand. Für aktivierte Einträge wird jede relevante Zeichenkette ordinal nach dem festen Präfix gescannt; ohne Präfix ist das ein nativer Scan ohne Kopie. Strukturierte kleine States erzeugen Hüllen/Listen. Bei massivem Trace-Volumen ist das ein realer, aber linearer und lokalisierter Mehraufwand. Die Alternative — komplette Unterdrückung der Framework-Diagnostik — wurde bewusst als schlechtere Betriebs- und Sicherheitsbalance verworfen.

## 9. Ergebnis

Die Senken-Sanitization ersetzt die nicht total beweisbare Quellinventur durch einen einzigen positionsbasierten Prüfpunkt an der produktiven `ILogger`-Grenze. Sie schließt den reproduzierten RequestPath-Scope-Seitenkanal, behebt die DI-Totalitätsmängel, erhält oder gewinnt Framework-Diagnostik zurück und lässt die verbleibenden Nicht-`ILogger`-Kanäle ausdrücklich als bewertete Restgrenze statt als falsche Totalitätsbehauptung.
