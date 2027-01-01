# Unabhängige Abnahme — Schritt 7: ISIN-API mit Lazy Loading und ehrlichen Zuständen

**Datum:** 2027-01-01 (UTC)  
**Prüfstand:** Pull Request #12, Head `b3183ac698c184d30939a638f291f1d3001d8ca4`, Basis `projekt/fondslupe`  
**Prüferrolle:** unabhängige Abnahme ohne Beteiligung an Planung oder Implementierung; keine Produktkorrektur, kein Commit  
**Prüfumgebung:** frischer, zuvor nicht von der Implementierung benutzter losgelöster Prüf-Worktree exakt auf dem PR-Head; alle Qualitätsnachweise wurden darin erneut ausgeführt

## Urteil

# Abweichungen gefunden

Die Implementierung ist in großen Teilen substanziell stark: Die durable Job-Deduplizierung, die nicht blockierende API, die Scope-Prüfung, die `positions:null`-Semantik, die kontrollierte `failed`-Projektion bei validierungsverworfenen HSBC-Daten und die Upgrade-Deduplizierung sind real und nachvollziehbar geprüft. Alle 359 Tests laufen in drei Modi grün; die eigenen Parallel- und Terminalzustandsproben bestätigen zentrale positive Eigenschaften.

Die Abnahme ist dennoch **nicht bestanden**, weil zwei integritätsrelevante Lücken im Kernauftrag des Schrittes verbleiben:

1. **Crash-Fenster nach persistierter Validierungsverwerfung erzeugt einen zweiten Emittentenabruf.** Der Erfolgs-Crash-Fall ist abgedeckt, der für die reale HSBC-Lage besonders wichtige Verwerfungs-Crash-Fall nicht.
2. **Ein terminaler `failed`-Erstabruf ist nicht kontrolliert wiederanlauffähig.** Das verhindert zwar wirksam GET-getriebene Loops, macht aber den geforderten späteren realen Übergang `pending` → `available` nach einer einmaligen Quell-/Validierungsverwerfung ohne manuellen Eingriff praktisch unmöglich.

Ergänzend besitzt die Crash-Recovery weder Versuchsobergrenze noch Backoff; bei einer absturzinduzierten Prozess-Wiederstartschleife kann dieselbe ISIN unbegrenzt erneut in die Ausführung gelangen.

## Akzeptanzmatrix

| AK | Befund | Bewertung |
|---|---|---|
| 7.1 Unbekannte unterstützte ISIN: sofort `pending`, nach Fixture-Erstabruf `available` | End-to-End-Test mit blockiertem Fixture-Gateway zeigt `pending` → `in-progress` → `available`; erste Antwort nicht blockierend, genau ein Gateway-Aufruf. | **erfüllt lokal** |
| 7.2 Parallele Anfragen erzeugen nur eine Registrierung und höchstens einen Erstabrufauftrag | Eigene Probe: 5 Runden × 192 gleichzeitige Vertragsaufrufe, jeweils `errors=0 funds=1 jobs=1`. Zusätzlich HTTP-Test mit parallelen Anfragen und manuell nachgewiesenem SQLite-Unique-Constraint. | **erfüllt lokal** |
| 7.3 Erfolgreicher Snapshot liefert Positionen, Stichtag, Abrufzeitpunkt, Quelle und Validierungsmetriken; kein Erfinden ohne Snapshot | Vertragstests prüfen 1290 Fixture-Positionen, Quelle, Stichtag, Content-/Validierungsmetadaten und `positions:null` ohne Snapshot. Code liest Metriken aus dem akzeptierten Validierungsereignis statt sie neu zu schätzen. | **erfüllt lokal** |
| 7.4 Nicht unterstützter Emittent stabil `unsupported`, API bleibt verfügbar | Ohne Gateway-Aufruf terminal `unsupported`; Wiederholungen stabil, keine Folgefragilität. | **erfüllt lokal** |
| 7.5 `data:read` nötig und hinreichend; kein Zugriff ohne Scope | 401/403/IP-Regel/Widerruf und Audit einheitlich; negative Aufrufe erzeugen weder Fonds noch Job. Gesamtsuite zeigt keine Schritt-5-Regression. | **erfüllt lokal** |
| 7.6 Neustart während ausstehendem Erstabruf führt nicht zu dauerhaft hängendem `pending` | Queued-/running-Recovery funktioniert; reale Prozess-Kill-Tests vorhanden. Erfolgs-importiert-aber-nicht-terminiert wird ohne Zweitabruf geschlossen. **Aber:** persistierte Validierungsverwerfung vor Jobabschluss wird nicht als bereits bekanntes terminales Ergebnis erkannt und erzeugt nach Recovery einen zweiten Abruf; Recovery hat keine Attempts-Obergrenze/kein Backoff. | **Abweichung** |
| 7.7 Reale HSBC-Verifikation `IE00B4X9L533`: `pending` → `available` ohne manuellen Eingriff | Externer Nachweis ist offen und in `pending-verification.md` registriert. Die bekannte Live-Lage (`reference-date-too-old`) wird ehrlich als `failed` projiziert, aber ein einmal terminal fehlgeschlagener Job besitzt keinen kontrollierten Wiederanlauf. Der geforderte spätere Übergang ist dann ohne manuelle Datenbank-/Betriebsintervention nicht erreichbar. | **offen und gefährdet / Abweichung im Wiederanlaufkonzept** |
| 7.8 Vorregistrierte Schritt-5-ISIN erhalten genau einen deduplizierten Erstabruf und laufen normal `pending` → `available` | Upgrade-Backfill ist vorhanden, unique-dedupliziert und im Erfolgsfixture nachgewiesen; `unsupported`-Altbestand wird ausgeschlossen. Dieselbe Wiederanlauf-Lücke kann betroffene Alt-ISIN nach einer Quellverwerfung dennoch dauerhaft datenlos lassen. | **lokal im Erfolgsfall erfüllt, mit derselben Wiederanlauf-Abweichung** |

## Eigene unabhängige Proben

Ich habe einen temporären Prüf-Harness außerhalb des Repositorys gegen die Produktivassemblys ausgeführt. Er veränderte keine Repository-Dateien und nutzte keine externe Netzverbindung.

### 1. Parallelitäts-/Deduplizierungsprobe

Ausgabe:

```text
PROBE parallel round=1 degree=192 errors=0 funds=1 jobs=1 errorKinds=-
PROBE parallel round=2 degree=192 errors=0 funds=1 jobs=1 errorKinds=-
PROBE parallel round=3 degree=192 errors=0 funds=1 jobs=1 errorKinds=-
PROBE parallel round=4 degree=192 errors=0 funds=1 jobs=1 errorKinds=-
PROBE parallel round=5 degree=192 errors=0 funds=1 jobs=1 errorKinds=-
```

Bewertung: 960 stark überlappende Vertragsaufrufe erzeugten in fünf frischen Datenbanken jeweils genau eine Fonds- und eine Jobzeile, ohne SQLite-/Race-Fehler. Das stützt AK 7.2 deutlich über den implementierungsseitigen 24-fachen HTTP-Test hinaus.

### 2. HSBC-typische Validierungsverwerfung: ehrlich terminal, kein GET-Loop

Ausgabe:

```text
PROBE validation-terminal initialState=pending terminalReached=True jobState=failed repeatedStates=failed repeatedReasons=initial-retrieval-failed:reference-date-too-old jobs=1 adapterCalls=1 validationEvents=1 snapshots=0
```

Bewertung: Das ist die vom Live-Befund geforderte ehrliche Projektion. Ein technisch lesbarer, aber 23 Tage alter Stichtag wird **nicht** `available`, es entstehen keine Positionsdaten, der Grund ist maschinell `initial-retrieval-failed:reference-date-too-old`. 100 wiederholte Status-/Holdings-Auswertungen erzeugten keinen zweiten Adapteraufruf. Der kritische versteckte Massenabruf durch erneute GET-Anfragen existiert also nicht.

### 3. Erfolgs-Crash-Fenster: kein vermeidbarer Zweitabruf

Ausgabe:

```text
PROBE crash-window scheduledCreated=True claimState=Running import=Accepted closedAfterRestart=True finalJob=succeeded adapterCalls=0 jobs=1 snapshots=1
```

Bewertung: Wenn der valide Snapshot bereits persistent ist, der Job aber noch `running` wirkt, recovert die nächste Prozessgeneration denselben Job, erkennt den vorhandenen Snapshot und schließt ihn ohne erneuten Adapteraufruf. Diese positive Implementierungsbehauptung ist bestätigt.

### 4. Verwerfungs-Crash-Fenster: Zweitabruf trotz bereits persistenter terminaler Verwerfung

Ausgabe:

```text
PROBE validation-rejection-crash-window claimState=Running firstImport=Rejected/reference-date-too-old eventsBeforeRestart=1 terminalReached=True finalJob=failed adapterCallsAfterRestart=1 eventsAfterRestart=2 snapshots=0
```

Bewertung: Das ist der zentrale neue Befund. Vor dem simulierten Neustart existierte bereits das durable Verwerfungsereignis `reference-date-too-old`; es gab bewusst keinen Snapshot. Die Recovery reihte denselben Job wieder ein. Der Worker prüfte nur, ob ein **valider Snapshot** existiert, nicht ob bereits ein kontrolliertes Verwerfungsereignis als terminales Ergebnis persistiert war. Folge: erneute Adapterausführung und zweites Verwerfungsereignis. In Produktion wäre der Adapteraufruf ein zweiter Emittenten-GET.

Relevante Codekette:

- `src/Fondslupe.Web/Holdings/HoldingsSnapshotService.cs:95-130` persistiert die Validierungsverwerfung atomar sichtbar.
- `src/Fondslupe.Web/Holdings/FundInitialRetrievalJobStore.cs:75-89` setzt jeden `running`-Job beim Start wieder auf `queued`.
- `src/Fondslupe.Web/Holdings/FundRetrievalContracts.cs:139-147` schließt einen recovered Job nur dann ohne Abruf, wenn ein valider Snapshot existiert.
- `src/Fondslupe.Web/Holdings/FundRetrievalContracts.cs:149` führt sonst die Adapterausführung erneut aus.
- `src/Fondslupe.Web/Holdings/FundRetrievalContracts.cs:187-190` markiert `ValidationRejected` erst nach Rückkehr des Retrieval-Service als `failed`.

Der Crash nach dem Commit der Verwerfung, aber vor dieser Terminalmarkierung ist damit nicht ehrlich exactly-once abgedeckt. Das Zeitfenster ist klein, aber real und betrifft genau den jetzt bekannten HSBC-Fall.

### 5. Recovery-Amplifikation ohne Obergrenze oder Backoff

Ausgabe:

```text
PROBE crash-recovery-amplification cycles=[1:attempts1/recovered1,2:attempts2/recovered1,3:attempts3/recovered1,4:attempts4/recovered1,5:attempts5/recovered1,6:attempts6/recovered1,7:attempts7/recovered1,8:attempts8/recovered1,9:attempts9/recovered1,10:attempts10/recovered1] finalState=queued finalAttempts=10 jobs=1
```

Bewertung: Zehn simulierte Prozessgenerationen erhöhten `attempts` unbegrenzt auf 10; kein Codepfad wertet `attempts` als Grenze aus. Die Datenbank dedupliziert weiterhin korrekt (`jobs=1`), aber jede Generation würde denselben Job erneut ausführen. Bei einer absturzinduzierten IIS-/Dienst-Neustartschleife kann daraus eine wiederholte Emittentenlast ohne Backoff entstehen. Das ist nicht GET-getrieben, aber eine reale betriebliche Loop-Fläche.

## Befunde nach Schwere

### Hoch — B1: Verwerfungs-Crash-Fenster verletzt die Exactly-once-/Lastschonungsaussage

Der Erfolgsfall wurde bedacht, der kontrollierte fachliche Endzustand `ValidationRejected` jedoch nicht. Die Verwerfung ist bereits durable Tatsache, bevor der Job terminal markiert wird. Trotzdem wird nach einem Crash in diesem Fenster erneut beim Emittenten abgerufen. Das widerspricht der Schritt-7-Erwartung eines höchstens einmaligen, deduplizierten Erstabrufs und der projektweiten Kettenglied-Aussage gegen Mehrfachabrufe.

Erschwerend fehlt eine Attempt-/Validierungsereignis-Korrelation. Ein naiver späterer Blick auf „irgendein“ Verwerfungsereignis wäre ebenfalls falsch, weil die Testinstanz bereits ein vor-Schritt-7-Verwerfungsereignis ohne Job besitzt; eine korrekte Lösung müsste Abrufversuch und Validierungsereignis eindeutig verknüpfen oder zumindest zeit-/zustandskorrekt nachweisen.

### Hoch — B2: Terminal `failed` ist ehrlich, aber nicht kontrolliert wiederanlauffähig

Die API beantwortet den realen HSBC-Quellbefund korrekt mit `failed` und dem Grund `reference-date-too-old`. Wiederholte GET-Anfragen erzeugen keinen Loop — das ist positiv und in der eigenen Probe bestätigt.

Es existiert jedoch kein kompensierender kontrollierter Wiederanlauf:

- `src/Fondslupe.Web/Holdings/FundContractService.cs:75-85` plant nur dann, wenn gar kein Job existiert.
- `src/Fondslupe.Web/Holdings/FundContractService.cs:153-157` projiziert einen vorhandenen terminalen `failed`-Job stabil als `failed`.
- Es gibt keinen API-/MCP-/Betriebspfad und keine Zeit-/Backoff-Logik, die einen solchen Job nach Quellverbesserung erneut in `queued` überführt.
- Die Dokumentation benennt eine spätere manuelle oder geplante Strategie nur als Milestone-Grenze; implementiert ist keine.

Damit kann eine einmalige reale Stichtagsverwerfung die ISIN dauerhaft datenlos lassen. Gerade bei der bereits vorregistrierten Live-ISIN `IE00B4X9L533` wird AK 7.7 nach einem solchen ersten Lauf ohne manuellen Eingriff praktisch unerreichbar. Das ist kein Wunsch nach implizitem Dauerretry: Eine ehrliche Lösung bräuchte beispielsweise einen expliziten, auditierten Re-arm- oder stark gedrosselten Backoff-Zustand. Die aktuelle binäre Alternative „ewig terminal oder Datenbankmanipulation“ ist für den ersten produktiv nutzbaren Milestone nicht ausreichend.

### Mittel — B3: Recovery ohne Attempts-Obergrenze oder Backoff

`src/Fondslupe.Web/Holdings/FundInitialRetrievalJobStore.cs:151-153` erhöht `attempts` bei jedem Claim, aber keine Produktivlogik begrenzt oder verzögert weitere Recovery-Ausführungen. `RecoverInterruptedJobs` (`FundInitialRetrievalJobStore.cs:75-89`) ist unbedingt. Dadurch ist die Recovery gegen normale einzelne Prozessabbrüche korrekt, aber nicht gegen eine Crash-Loop gehärtet. Die eigene Probe erreichte mühelos zehn wiederanlaufbereite Attempts desselben Jobs.

### Niedrig / dokumentierte Betriebsgrenze — B4: Worker-Serialisierung ist nur prozesslokal

Der Designabschnitt benennt ehrlich, dass mehrere gleichzeitig aktive Anwendungsprozesse mit derselben SQLite-Datei nicht Zielbetriebsmodell sind. Die Unique-Constraints verhindern doppelte Jobzeilen, aber es gibt keinen verteilten Lease/Fencing-Mechanismus. Bei überlappenden Prozessen könnten zwei Worker verschiedene Jobs parallel abrufen; derselbe Job ist durch den atomaren Claim weitgehend geschützt. Da die Ein-Prozess-Betriebsform dokumentiert ist, bewerte ich das nicht als Abnahmeblocker, wohl aber als harte Betriebsvoraussetzung.

### Beobachtung — B5: Keine Ratenbegrenzung für viele verschiedene ISIN

Ein berechtigter Client kann grundsätzlich viele verschiedene unbekannte ISIN registrieren und dadurch viele serielle Hintergrundjobs erzeugen. Weil der aktuelle HSBC-Adapter nur genau eine verifizierte ISIN unterstützt und nicht unterstützte ISIN ohne Netzabruf enden, ist die reale heutige Emittentenlast stark begrenzt. Für spätere breitere Adapter bleibt dies ein Architekturpunkt: Serialisierung verhindert Parallelität, aber nicht hohe sequenzielle Gesamtmenge.

## Zustands-Ehrlichkeit im Detail

Positiv bestätigt:

- `pending` bedeutet queued oder ausnahmsweise historisch joblos; es werden keine Positionen behauptet.
- `in-progress` ist an den durable `running`-Zustand gebunden.
- `failed` nach Adapter-/Validierungsfehlern trägt einen stabilen konkreten Reason-Code und keine Positionsdaten.
- `unsupported` entsteht ohne Netzzugriff und bleibt stabil.
- `available` erfordert einen persistent validierten Snapshot innerhalb des Frischefensters.
- `stale` bleibt als `stale` sichtbar, obwohl weiterhin Bestandsdaten ausgegeben werden; `holdingsAvailable:true` ist ausdrücklich davon getrennt dokumentiert. Ein stale Snapshot wird nicht als frisch ausgegeben.
- `positions:null` bedeutet weiterhin „kein Datenbestand“, nicht „leeres Portfolio“.
- Persistenzfehler werden als 503/`FUND_STORE_UNAVAILABLE` ohne falsches `state` ausgegeben.
- Inkonsistenz „Job succeeded, aber kein Snapshot“ wird nicht verschleiert, sondern als eigener Fehlerzustand projiziert.

Semantische Nebenbeobachtung: Die allererste Antwort verwendet bei einem eben erzeugten Job bewusst die Scheduling-Tatsache `queued`, auch wenn der Worker theoretisch bereits Mikrosekunden später weiter wäre. Das ist im Design offen dokumentiert und fachlich vertretbar, weil es die nicht blockierende Erstsemantik deterministisch macht; es ist aber eine Commit-Zeitpunkt- statt strikter Antwort-Zeitpunkt-Projektion.

## Scan- und Positivlisten-Architektur

Der Schritt-7-Diff enthält **keine** Änderung an `AdapterMetadataScan*`, `AdapterArchitectureTests` oder den Schmuggelproben. Es wurde also keine neue Compiler-Machinerie-Berechtigung und keine Scan-Ausnahme für den Hosted Worker hinzugefügt. Die bereits in Schritt 6 kuratierte Positivliste enthält generische Async-/Compiler-Infrastruktur für den Adapterbereich; der neue Worker liegt nicht in der Adaptertransitivhülle und benötigte keine Erweiterung.

Die assemblyweiten Architekturtests laufen in allen drei Modi grün, einschließlich der nicht-vakuolen Schmuggelproben und des Verbots eigener Netzclients neben dem Gateway. Der Worker ruft nur `IssuerAdapterRetrievalService` auf und baut selbst keine Netzverbindung auf. Die Schritt-6-Architektur wurde daher nicht verwässert.

## Nicht-vakuöser Ersatz des Schritt-5-Inert-Tests

Der alte Schritt-5-Test hatte einen zählenden Scheduler-Double zuerst manuell aufgerufen und danach bewiesen, dass die API ihn nicht auslöste. Dieser Test wurde nicht still gelöscht, sondern fachlich korrekt invertiert ersetzt:

- `tests/Fondslupe.Tests/Holdings/FundApiContractTests.cs:25-102` verlangt nun eine echte durable queued-Disclosure, wartet anschließend den kontrollierten Gateway-Eintritt ab, beobachtet `in-progress` und zählt am Ende genau einen Gateway-Aufruf sowie genau einen Job/Snapshot.
- `FundApiContractTests.cs:104-133` prüft zusätzlich persistente Job-Deduplizierung in der Datenbank statt nur Response-Oberfläche.
- Die frühere Inertheit würde diese Tests eindeutig rot machen; der Nachweis ist nicht vakuös.

## Schritt-5-Vertragskonsistenz

Keine Bruchstelle gefunden:

- Scope- und Tokenprüfung bleiben vor jeder Registrierung/Auslösung.
- 503 statt vorgetäuschtem `pending` bei Persistenzversagen ist weiterhin explizit vorhanden.
- `positions:null` behält die alte Semantik.
- Die geänderte Retrieval-Disclosure von `disabled-no-retrieval-pipeline` zu `lazy-initial-retrieval` ist kein Vertragsbruch, sondern der eigentliche Milestone-Zweck und ist dokumentiert.
- Keine Analyse-/Update-Rechteerweiterung: `data:read` bleibt auf die Fachlesendpunkte begrenzt; die Gesamttests der Update-Endpunkte laufen unverändert grün.

## Selbst ausgeführte Qualitätsnachweise

| Prüfung | Eigenes Ergebnis |
|---|---|
| `dotnet test --no-restore --configuration Debug` | **359/359 bestanden**, 0 übersprungen, 0 fehlgeschlagen |
| `dotnet test --no-restore --configuration Release` | **359/359 bestanden**, 0 übersprungen, 0 fehlgeschlagen |
| `dotnet test --no-restore --configuration Release --collect:"XPlat Code Coverage"` | **359/359 bestanden**; Line Coverage **89,77 %**, Branch Coverage **78,21 %** |
| `npm install` | erfolgreich; weiterhin transitive Audit-Hinweise: 38 gemeldete Vulnerabilities, davon 4 high — kein neuer Testfehler, aber ein Release-Tooling-Hygienehinweis |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format --verify-no-changes --no-restore` | erfolgreich, keine Abweichungen |
| `gh pr checks 12` | 7/7 grün: `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke-linux`, `pr-package-smoke-windows`, `pr-package-smoke` |
| PR-Zustand | `mergeStateStatus: CLEAN`, `mergeable: MERGEABLE`, Head exakt `b3183ac698c184d30939a638f291f1d3001d8ca4`; PR ist noch Draft, was zum Milestone-Gate passt |

## Betriebsnachweis-Abgleich

| Geforderter Nachweis | Bewertung |
|---|---|
| Adapter-Timeout | abgedeckt; terminal `failed`, kein Partialbestand, kein Retry bei GET |
| Validierungsfehler | Normalpfad abgedeckt und HSBC-realitätsnah bestätigt; Crash-Fenster nach persistenter Verwerfung jedoch fehlerhaft (B1) |
| parallele gleiche ISIN | sehr gut abgedeckt; eigene 192-fach-Probe zusätzlich bestanden |
| Prozessabbruch nach Registrierung vor Abruf | abgedeckt; Registrierung überlebt, nächste Anfrage erzeugt genau einen Job |
| Prozessabbruch während des Abrufs | grundsätzlich abgedeckt durch echten Prozess-Kill; aber keine Obergrenze/kein Backoff (B3) und B1 für den späten Verwerfungszeitpunkt |
| widerrufener Token während der Abfrage | abgedeckt; 401 und Audit |
| doppelte Auftragseinreihenfolge | Unique-Grenze direkt nachgewiesen |
| Upgrade mit vorregistrierten ISIN | lokal abgedeckt, genau ein Backfill-Job; unsupported Altbestand ausgeschlossen |
| Anfrage vor/während Upgrade-Nachlauf | abgedeckt; keine Dublette |
| Stabilitätsbilanz: keine Teilsnapshots/simulierten Daten | bestätigt; Validierungsverwerfung erzeugt nur append-only Verwerfungsereignis, keine Positionen |

## Erforderliche Klärung vor einer erneuten Abnahme

1. **Attempt-korrelierte terminale Retrievalergebnisse:** Validierungsereignisse oder der Job müssen so verknüpft werden, dass Recovery nach einem Crash zwischen persistierter Verwerfung und Jobterminalmarkierung denselben kontrollierten Endzustand ohne zweiten Emittentenkontakt übernimmt. Gleichzeitig darf ein vor-Schritt-7-Verwerfungsereignis ohne Job nicht fälschlich als Ergebnis des späteren Backfill-Jobs interpretiert werden.
2. **Kontrollierter Wiederanlauf statt Dauerretry:** Für `failed` — insbesondere `reference-date-too-old` und transiente Adapterfehler — ist ein explizites, auditierbares oder stark gedrosseltes Re-arm-Konzept festzulegen. Es darf kein impliziter Retry pro GET sein, aber „für immer terminal“ ohne produktiven Wiederanlauf ist mit AK 7.7 und der ersten produktiv nutzbaren Version nicht vereinbar.
3. **Recovery-Härtung:** Attempts-Obergrenze, Backoff oder bewusste ownerentschiedene alternative Begrenzung für absturzinduzierte Wiederholungen festlegen.

## Schlussbewertung

Die vorliegende Implementierung ist kein oberflächlicher Lazy-Loading-Schein. Sie ist persistent, dedupliziert, weitgehend race-fest, scan-konform und in den zentralen Vertragsfragen ehrlich. Insbesondere die Antwort auf die neue HSBC-Betriebsfrage lautet im Normalpfad korrekt: **`failed` mit `initial-retrieval-failed:reference-date-too-old`, keine Positionsdaten und kein erneuter Abruf bei weiteren GET-Anfragen.**

Trotzdem ist die Exactly-once-Geschichte im Crash-Fenster der Verwerfung lückenhaft, und das terminale Fehlerkonzept kippt von „ehrlich terminal“ in „praktisch nicht wiederanlauffähig“. Beides berührt den Kern des Schrittes und die unmittelbar bevorstehende reale HSBC-Verifikation. Deshalb lautet das unabhängige Abnahmeurteil: **Abweichungen gefunden**.
