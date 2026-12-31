# Finalverifikation – Senken-Sanitization Schritt 3 (AK-3.1-Log-Hygiene)

Geprüfter Stand: Branch `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-2-persistenz-update-orchestrierung`, Commit `72411b8657de4388b013f131fae1fd10952c8039` (zugleich PR-#5-Head). Ich war weder an Implementierung noch an Korrekturrunden beteiligt. Ich habe außer diesem Bericht keine Repository-Datei geändert und nichts committet. Sämtliche Live-Proben liefen gegen eine kopierte Release-Build-Instanz außerhalb des Repositories auf Loopback in `Production`-Konfiguration mit temporärem Datenverzeichnis. Bis auf eine einzelne, unmittelbar wieder gelöschte Wegwerf-Provisionierung auf der Wegwerfinstanz wurden ausschließlich ungültige tokenförmige Prüfstrings verwendet; sämtliche Prozess-, Daten- und Logartefakte wurden anschließend vollständig entfernt.

## Urteil

**Korrektur bestätigt.**

Beide historischen Ablehnungsgründe sind geschlossen und von mir unabhängig widerlegt worden: Keine Regelkonfiguration — weder provider-spezifisch, noch Wildcard, noch exakt, noch global — bringt ein tokenförmiges Datum unmaskiert durch die Pipeline, und der in Runde 2 abweisende `RequestPath`-Scope-Seitenkanal ist nicht vakuum, sondern nachweislich aktiv maskiert. Die DI-Totalitätsmängel der Vorgängerversion sind behoben. Darüber hinaus habe ich die jetzige einzige Verteidigungslinie — die exakte Tokenform — gezielt mit Kodierungs-, Fragmentierungs-, Truncation-, Header-, Body- und Malformed-Request-Angriffen angegriffen und keinen neuen Umgehungspfad für das exakte Token gefunden. Ein Residuum anderer Qualität (transformierte statt wortgetreuer Niederlegung) ist unten ehrlich benannt; es berührt die wörtliche AK-3.1-Garantie nicht.

## Eigene Live-Proben auf echtem Release-Kestrel

Statt vier Einzelproben habe ich eine einzige maximal feindliche Instanz betrieben, die alle historischen Angriffsbedingungen gleichzeitig erfüllt — das ist strikt härter als jede Einzelprobe:

```json
Logging:LogLevel:Default=Trace, Microsoft.AspNetCore=Trace,
exakt: Microsoft.AspNetCore.Routing.Matching.DfaMatcher=Trace, Microsoft.AspNetCore.Hosting.Diagnostics=Trace,
Wildcard: Microsoft.AspNetCore.R*uting.Matching.DfaMatcher=Trace, Microsoft.AspNetCore.Hosting.D*agnostics=Trace,
Console-Provider-spezifisch: Default=Trace, Microsoft.AspNetCore=Trace,
Console:IncludeScopes=true
```

Lebendkontrollen im Mitschnitt: 24 `trce:`-, 210 `dbug:`-, 51 `info:`-Zeilen; 75 maskierte `flup_***`-Vorkommen; 34 Zeilen `RequestPath:/mcp/flup_***`. Trace, Scopes und die früher geklemmten Framework-Diagnostiken waren also nachweislich aktiv und flossen — die Absenz-Assertionen sind nicht vakuös.

### Wiederholung der historischen Proben (a)–(d)

| Probe | Ergebnis |
|---|---|
| (a) `IncludeScopes=true` + ungeklemmte `Microsoft.AspNetCore.Http.Result` auf Information — die exakte Runde-2-Reproduktion | `JsonResult`-Einträge erschienen mit `RequestPath:/mcp/flup_***` maskiert statt verbatim; Prüftoken **0-mal** |
| (b) `IncludeScopes=true` + provider-spezifisches `Microsoft.AspNetCore=Trace` | Hosting-`Request starting`-Zeilen und Scope-Zeilen maskiert; Prüftoken **0-mal** |
| (c) Wildcard-Regeln `R*uting`/`D*agnostics` auf Trace | DfaMatcher-/Hosting-Diagnostics-Kategorien fließen nachweislich (Diagnostic-Marker), Token **0-mal** |
| (d) exakte Trace-Kategorie-Regeln für DfaMatcher und Hosting.Diagnostics | Kategorien aktiv, Token **0-mal** |

### Neue Angriffe auf die Tokenform als einzige Verteidigungslinie

| Angriff | Ergebnis |
|---|---|
| Vollständig percent-kodiertes Token (`%66%6c%75%70…`, dekodiert = exakt gültige Tokenform) | Framework loggt den **dekodierten** Pfad; dieser wird maskiert. Rohform `%66` 0-mal im Log. Beide Varianten sicher: entweder maskiert oder keine Tokenform vorhanden |
| Gemischt kodiert (`flup_EncMi%64dle…` — dekodiert = exakte Tokenform, Rohform bricht die 43-Zeichen-Kontiguität) | Token 0-mal verbatim; maskierte Form im Log |
| Token im Query-String (`?ticket=flup_…`) | `Request starting`-Zeile zeigt `ticket=flup_***` — Query wird mitprotokolliert und mitmaskiert; Token 0-mal |
| Token in Headern inklusive `Authorization: Bearer flup_…` | 0-mal — Kestrel/Hosting protokollieren Headerwerte auch auf Trace nicht |
| Token im Host-Header | HTTP 400 (ungültiger Host), 0-mal im Log |
| Token im Request-Body (invalides JSON per POST /mcp) | 0-mal — Framework loggt keine Bodies; Guard kanonisiert |
| Token am Ende eines ~7000 Zeichen langen Pfads | Maskiert (`A…Aflup_***` im Log) — keine Truncation, die ein zerteiltes Token erkennbar ließe |
| Malformed-Request-Proben (HTTP/99.9-Requestline mit Token, Headerzeile ohne Colon mit Token) | 0-mal — Kestrel-Bad-Request-Diagnostik legt keine rohen Requestdaten im Log ab |
| Zerteilung/Fragmentierung | Das Framework loggt Pfade nicht zeichenweise oder in Teilstücken; es existiert keine Framework-Stelle, die ein echtes Token zerteilt ausgibt |

### Probe mit echtem Token (Wegwerfinstanz)

Ich habe auf der Wegwerfinstanz per CLI einen Client `mcpprobe` mit `update:control` provisioniert, mit dem ausgegebenen Token erfolgreich MCP-`initialize` (HTTP 200) und `tools/list` (HTTP 200) ausgeführt und danach geprüft:

- Die SDK-Kategorie `ModelContextProtocol.Server.McpServer` erscheint nachweislich im selben Trace-Mitschnitt — die MCP-SDK-Logs laufen durch dieselbe einzige Fabrik.
- Das **echte, gültige** Token kam im gesamten Voll-Trace-Mitschnitt mit `IncludeScopes` **0-mal** vor, obwohl es im Authorization-Header jeder Anfrage steckte.

Der Client wurde anschließend gelöscht, die Instanz beendet und sämtliche Artefakte entfernt. Da es im Container definitionsgemäß nur eine einzige `ILoggerFactory` gibt (siehe unten), folgt die Sanitization aller MCP-/msTools-Kategorien strukturell; der dynamische Nachweis bestätigt die Routing-Annahme.

## DI-Totalität — eigene Nachprüfung

1. **Konstruktorverifikation gegen Framework-Quelle:** `Microsoft.Extensions.Logging.LoggerFactory` besitzt den öffentlichen Konstruktor `(IEnumerable<ILoggerProvider>, IOptionsMonitor<LoggerFilterOptions>, IOptions<LoggerFactoryOptions>?, IExternalScopeProvider?)`. `ActivatorUtilities.CreateInstance<LoggerFactory>` wählt den längsten erfüllbaren Konstruktor; weil `IExternalScopeProvider` durch die Dekoration als `SanitizingExternalScopeProvider` im Container liegt, wird die Stock-Fabrik tatsächlich mit dem sanitierenden Scope-Provider erzeugt. Das ist nicht nur Codelektüre: Die maskierten `SpanId`/`RequestPath`-Scope-Zeilen im Live-Mitschnitt beweisen empirisch, dass der sanitierende Scope-Provider wirkt (mit dem internen Stock-Provider wären sie verbatim).
2. **Zeitliche Totalität:** `MachineTokenLogSanitization.ApplyTo` läuft in `Program.cs:22` auf der `ServiceCollection` vor `builder.Build()`. Vor dem Build existiert kein Serviceprovider; Hosted Services, Options-Validatoren und Startup-Filter können daher prinzipiell keine vordekorierte Fabrik erhalten — jede Auflösung ist post-dekoriert.
3. **Testunabhängigkeit:** Ich habe den gefilterten Lauf `FullyQualifiedName~FrameworkLogSecretHygieneTests` selbst ausgeführt: **6/6 bestanden**, darunter `DependencyInjection_ExposesOnlyTheSanitizingFactory` (Einzelauflösung, `IEnumerable<ILoggerFactory>`, konkrete `LoggerFactory`, `ILogger<T>`) und der Nicht-Vakuum-Gegenbeweis `RecordingProviderCounterproof_UnsanitizedStockFactory_CanExposeToken`, der zeigt, dass der Mitschnittprovider unmaskierte Tokens prinzipiell sehen kann.
4. **Restgrenze bestätigt:** Manuell erzeugte Fabriken außerhalb des Containers sind und bleiben außerhalb jeder DI-Dekoration; in `src/` findet sich kein `new LoggerFactory`/`LoggerFactory.Create`. Diese Grenze ist im Architekturdokument ehrlich benannt und keine versteckte Lücke.

## Verhaltenstests und PR-Zustand (selbst ausgeführt)

- `dotnet test Fondslupe.slnx --configuration Release --nologo`: **137/137 bestanden, 0 Fehler, 0 übersprungen**.
- `dotnet test … --filter FullyQualifiedName~FrameworkLogSecretHygieneTests`: **6/6 bestanden**.
- `npm run test:release`: **22/22 bestanden**.
- `gh pr checks 5` auf Head `72411b8`: **7/7 grün** (`pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke-linux`, `pr-package-smoke-windows`, `pr-package-smoke`); `mergeStateStatus`: **CLEAN**.

Der Gegenbeweis der Suite ist glaubwürdig: Der Mitschnittprovider implementiert `ISupportExternalScope` und hängt reale Scopes an jeden Eintrag; der Counterproof-Test zeigt Token-Sichtbarkeit ohne Sanitization, und die Lebendkontrollen in allen Tests (Diagnostic-Marker, SpanId, maskierte Scope-Zeilen) schließen Vakuum-Grün aus.

## Residuum anderer Qualität: transformierte statt wortgetreue Niederlegung

Eine Probe bleibt als ehrlicher Restbefund: Die großgeschriebene Variante `FLUP_<43 Zeichen>` erschien in meiner Live-Probe **16-mal verbatim** im Log (Hosting-`Request starting` und `RequestPath`-Scope). Bewertung:

- Das ist **nicht** das Maschinentoken: Die Verifikation hasht die exakte Zeichenkette (`ClientTokenService.cs` — SHA-256 über dem case-sensitiven Klartext), `FLUP_…` ist als Token ungültig. Die wörtliche AK-3.1-Garantie — das Token erscheint nicht erneut — bleibt intakt.
- Ein Akteur, der ein gültiges Token bereits kennt, könnte jedoch den 43-Zeichen-Entropieteil unverändert und nur das Präfix case-rotiert niederlegen; die Rekonstruktion ist trivial, weil das Präfix öffentliches Formatwissen ist.
- Dies gehört zur prinzipiell unbegrenzten Klasse transformationsbasierter Deposition (Case-Rotation, Zerteilen über mehrere Requests, Spiegeln, Zeicheninsertion). Keine denkbare senkenbasierte Formmaskierung kann diese Klasse vollständig schließen — zerteilte oder invertierte Geheimnisfragmente sind von Zufallstext nicht unterscheidbar, und ein den Token kennender Akteur hat ohnehin unbegrenzte Depositionskanäle außerhalb der Software. Die Klasse setzt zudem zwingend einen Akteur voraus, der das Token bereits besitzt; Exfiltration unbekannter Tokens ist nicht betroffen.
- Dennoch wäre case-insensitives Präfix-Matching eine **billige, wohldefinierte Härtung**: Das base64url-Alphabet umfasst ohnehin beide Cases, die Kollisionsarmut ändert sich praktisch nicht, und die trivialste Transformationsvariante wäre geschlossen. Das Architekturdokument thematisiert die Transformationsklasse derzeit nicht; Abschnitt 8 benennt nur Nicht-`ILogger`-Kanäle und manuelle Fabriken. Ich empfehle, beides nachzuziehen — als Härtung beziehungsweise als ehrliche Grenzdokumentation —, bewerte es aber nicht als Verletzung der wörtlichen Anforderung und daher nicht als abweisend.

Die bereits im Dokument deklarierten Restgrenzen (HostingEventSource, DiagnosticListener/Activity-Tags mit rohem Pfad außerhalb `ILogger`, W3C-Logging, manuell erzeugte Fabriken) habe ich stichprobenartig bestätigt: In der aktuellen Anwendung ist keine dieser Komponenten aktiviert; die Deklaration ist ehrlich und zutreffend.

## Dokumentationsbewertung

`ak-3-1-log-hygiene-senken-sanitization.md` ist verständlich, vollständig und im wesentlichen ehrlich:

- Die Chronologie der beiden gescheiterten Ansätze inklusive der Gründe ihres Scheiterns entspricht exakt den früheren Verifikationsbefunden.
- Die behaupteten Live-Probenzahlen (0 Token-Treffer bei nachweislich aktiven Scopes/Trace, maskierte `RequestPath`-Zeilen) reproduzieren sich in meinen unabhängigen Proben.
- Die Grenzen in Abschnitt 8 (Nicht-`ILogger`-Kanäle, manuelle Fabriken, Reflexionsverlust für Custom-Provider, linearer Performance-Mehraufwand) sind zutreffend und ohne falsche Totalitätsbehauptung formuliert.
- Einzige dokumentarische Lücke: die Transformations-/Depositionsklasse (siehe Residuum) fehlt.

## Zusammenfassung der Prüfschritte

1. Historische Proben (a)–(d) als kombinierte maximal feindliche Einzelinstanz auf echtem Kestrel wiederholt: Token 0-mal, Scopes/Trace nachweislich aktiv.
2. Neun neue Umgehungssondeen gegen die Tokenform (Kodierung roh/dekodiert, Query, Header, Host, Body, Langpfad, malformed Requests, Großschreibung): kein exakter Tokenpfad gefunden; ein Transformationsresiduum dokumentiert.
3. Echtes provisioniertes Token auf Wegwerfinstanz: 0-mal im Voll-Trace-Mitschnitt; MCP-SDK-Kategorien nachweislich im selben sanitisierten Kanal; Instanz und Artefakte vernichtet.
4. DI-Totalität: Framework-Konstruktorverifikation, zeitliche Analyse, gefilterte Tests 6/6 selbst ausgeführt.
5. Verhaltenstests 137/137 und 22/22 selbst ausgeführt; PR-Checks 7/7, `mergeStateStatus` CLEAN.
6. Dokumentation gegen eigene Befunde gegengeprüft.
