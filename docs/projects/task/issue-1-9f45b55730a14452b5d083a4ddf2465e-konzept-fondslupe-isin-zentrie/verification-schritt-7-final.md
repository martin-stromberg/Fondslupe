# Finalverifikation Schritt 7 — R1-R3-Nachschärfung

Datum: 2027-01-01  
Geprüfter Stand: PR #12, Head `bbcc6f568d3e9432ee7115e885286cc973a00904` (`bbcc6f5`)  
Prüfart: fokussierte unabhängige Nachprüfung der R1-R3-Korrekturen, keine Vollabnahme

## Urteil

**Nachschärfung bestätigt.**

Die drei ursprünglichen Angreiferproben sind jetzt in eigenständig nachgebauten Proben korrekt: die UTC-Rücksprung-Adoption ist uhrunabhängig, zehn ordentliche Shutdown-Generationen enden spätestens nach fünf unterbrochenen Ausführungen terminal, und ein echter Worker überlebt dauerhafte SQLite-Schreibsättigung ohne Task-Fault und setzt nach Freigabe fort. Die High-Watermark-Konstruktion ist transaktional schlüssig; der Altbestandspfad ist in der konservativen Richtung korrekt. Die WAL-Aktivierung erzeugt nach den geprüften Backup- und Update-Pfaden kein neues blockierendes Betriebsproblem.

Ich sehe im Fokus dieser Nachschärfung **kein verbleibendes mittleres oder hohes Produktrestriko**. AK 7.7 bleibt unverändert ein externer Testinstanznachweis und wird durch diese Verifikation nicht ersetzt.

## Wiederholung der drei Originalproben

Ich habe die Proben nicht nur über die mitgelieferten Tests, sondern über ein separates temporäres Probe-Programm gegen die produktiven Klassen wiederholt.

### 1. Zwei-Minuten-UTC-Rücksprung

Ablauf: Job erzeugt und claimed, kontrollierte Zeit anschließend um zwei Minuten zurückgesetzt, Validierungsverwerfung durable gemacht, Recovery ausgeführt.

Ergebnis:

```text
eventBeforeStart=true
watermark=0
recovered=1
state=Failed
lastErrorCode=reference-date-too-old
attempts=1
nextRetryArmed=true
reclaimable=false
validationEvents=1
```

Bewertung: Das durable Ereignis liegt nachweislich zeitlich vor `started_utc`, wird aber trotzdem adoptiert. Es gibt keinen Re-Claim und kein zweites Validierungsereignis. Der ursprüngliche R1-Angriff ist damit geschlossen.

### 2. Zehn ordentliche Shutdown-Generationen

Ablauf: zehn Generationen aus Claim plus ordentlichem `RequeueRunning`; fällige Backoffs wurden kontrolliert vorgespult.

Ergebnis:

```text
executions=5
backoffs=[immediate, 00:05:00, 00:15:00, 01:00:00]
state=Failed
lastErrorCode=crash-recovery-attempts-exhausted
attempts=5
consecutiveCrashRecoveries=5
retryExhausted=true
rearmedAfter30Days=0
finalState=Failed
```

Bewertung: Shutdown-Unterbrechungen zählen jetzt in dieselbe Serie wie Crash-Recoverys. Die erste bleibt sofort, dann folgen 5min/15min/1h; die fünfte Unterbrechung ist terminal. Der ursprüngliche R2-Angriff ist geschlossen.

Kleine diagnostische Beobachtung ohne Korrekturbedarf: Die nichtterminale Codierung unterscheidet ehrlich `host-shutdown-during-retrieval` und `process-restart-during-retrieval`; der terminale Endcode ist bewusst generisch `crash-recovery-attempts-exhausted`. Die genaue Art der letzten Unterbrechung ist dann nicht mehr aus dem Endcode allein ablesbar. Das ist eine begrenzte Auditierbarkeitsfrage, keine Wiederanlauf- oder Exactly-once-Schwäche.

### 3. SQLite-Schreibsättigung gegen den echten Worker

Ablauf: zweite Verbindung hielt eine uncommitted Schreibtransaktion, Busy-Timeout kontrolliert auf eine Sekunde verkürzt, echter `InitialFundRetrievalHostedService` gestartet, Saturierung vier Sekunden gehalten, danach freigegeben.

Ergebnis:

```text
faultedDuringSaturation=false
terminalReached=true
workerStateAfterRelease=Unsupported
attempts=1
lastErrorCode=no-adapter-for-issuer
elapsedMsAfterRelease=126
```

Bewertung: Der Worker faultiert nicht mehr unter anhaltendem `SQLITE_BUSY`. Nach Freigabe erreicht dieselbe durable Jobzeile ohne manuellen Eingriff einen terminalen Zustand. Der ursprüngliche R3-Angriff ist geschlossen.

## Watermark-Angriffe und Transaktionsgrenzen

### Atomarität des Wasserstands

Die relevante Kette ist eng begrenzt:

- `FundInitialRetrievalJobStore.ClaimNextQueued` öffnet mit `BeginTransaction(deferred: false)` eine immediate-Transaktion (`src/Fondslupe.Web/Holdings/FundInitialRetrievalJobStore.cs:182-188`).
- Auswahl des Jobs, `SELECT COALESCE(MAX(id), 0)` auf `snapshot_validation_events` und der Übergang nach `running` einschließlich `validation_event_high_watermark` liegen alle innerhalb derselben Transaktion (`FundInitialRetrievalJobStore.cs:191-248`).
- Der Commit erfolgt erst nach dem erneuten Lesen der claimed Zeile (`FundInitialRetrievalJobStore.cs:246-249`).
- Der Worker startet die Emittentenausführung erst nach dem Rückgabewert von `ClaimNextQueued` (`src/Fondslupe.Web/Holdings/FundRetrievalContracts.cs:199-215`).
- Validierungsereignisse werden ihrerseits in einer immediate-Importtransaktion geschrieben (`src/Fondslupe.Web/Holdings/HoldingsSnapshotService.cs:113-148`).

Ich habe die Lock-Semantik zusätzlich empirisch geprüft: Eine mit `BeginTransaction(deferred: false)` geöffnete, noch schreiblose Transaktion blockierte einen konkurrierenden Schreiber bereits ab Transaktionsbeginn; die Konkurrenz erhielt nach etwa 1088 ms `SQLITE_BUSY`/`errorCode=5`. Damit ist die behauptete immediate-Grenze nicht nur Quelltextlektüre, sondern auf diesem System nachgewiesen.

Konsequenz: Ein Validierungsinsert kann nicht zwischen `MAX(id)` und dem running-Update interleaven. Entweder er committed vor der Claim-Transaktion und ist im Wasserstand enthalten, oder er wartet hinter der Claim-Transaktion und erhält notwendigerweise eine höhere append-only Id.

### Crash zwischen Ereignis und Wasserstand

Dieses angegriffene Fenster ist in der jetzigen Kontrollflussordnung nicht vorhanden. Der Wasserstand ist bereits durable committed, bevor `ClaimNextQueued` überhaupt zurückkehrt und bevor der Worker den Emittentenabruf beginnt. Stirbt der Prozess vor dem Claim-Commit, beginnt kein Versuch und es kann auch kein versuchszugehöriges Validierungsereignis entstehen. Stirbt er nach dem Validierungscommit, ist der Wasserstand zwangsläufig schon durable.

### Altbestand/Migration 0007

Ich habe eine echte Pre-0007-Datenbank konstruiert, indem die Migrationen 1 bis 6 aus `DatabaseInitializer.cs` extrahiert und angewendet wurden; danach lief der aktuelle Initializer. Der Altbestand enthielt eine `running`-Jobzeile und eine bereits persistierte historische Verwerfung mit Id 1.

Ergebnis:

```text
migrations=7
migratedWatermark=1
legacyRecoveryState=Queued
legacyRecoveryCode=process-restart-during-retrieval
conservativeLegacyEventNotAdopted=true
secondClaimWatermark=1
secondRejectionOutcome=Rejected
adoptedState=Failed
adoptedCode=reference-date-too-old
```

Das ist exakt die konservative Richtung: Die bereits vorhandene Verwerfung wird dem unbekannten Altversuch nicht falsch zugeordnet; der Job wird stattdessen kontrolliert erneut ausgeführt. Eine nach dem neuen Claim entstehende Verwerfung mit höherer Id wird dagegen selbst bei erneutem UTC-Rücksprung korrekt adoptiert. Die Migration selbst steht in `src/Fondslupe.Web/Infrastructure/DatabaseInitializer.cs:327-342`.

### Würdigung der verworfenen gemeinsamen Transaktion

Die Begründung in `docs/features/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-7-isin-api-lazy-loading/review.md:184-192` ist stichhaltig. Eine gemeinsame Transaktion aus Validierungsereignis und terminalem Jobzustand könnte nur das Datenbankfenster schließen, nicht den bereits erfolgten externen Emittentenabruf zurücknehmen. Stirbt der Prozess nach dem Abruf, aber vor dem Commit dieser gemeinsamen Transaktion, wird auch die Beweisspur zurückgerollt; der Emittent würde erneut gefragt. Die Wasserstand-Lösung ist daher nicht nur uhrunabhängig, sondern nutzt die bereits durable gewordene terminale Beweisspur gerade in dem Crash-Fenster, das die gemeinsame Transaktion nicht abdecken kann.

Verbleibende bewusste Grenze: Der Wasserstand beweist Zugehörigkeit nur unter der aktuellen Systemannahme, dass der einzelne serialisierte Worker der einzige Produzent versuchsgleicher Validierungsereignisse ist. Ein künftiger unabhängiger manueller/paralleler Importpfad, der für denselben Fonds nach dem Claim eine Verwerfung schreibt, könnte fälschlich adoptiert werden. Ein solcher Produktionspfad existiert derzeit nicht; Mehrinstanzbetrieb ist ausdrücklich als Grenze dokumentiert. Für spätere zusätzliche Importproduzenten muss diese Annahme erneut entschieden werden.

## R2-Atomarität

`RequeueRunning` und Crash-Recovery rufen beide dieselbe private `ApplyInterruptionPolicy` (`src/Fondslupe.Web/Holdings/FundInitialRetrievalJobStore.cs:327-335` und `:143-148`). Die Politik liest und verändert den Zähler in einer einzigen immediate-Transaktion und nur solange die Zeile noch `running` ist (`FundInitialRetrievalJobStore.cs:344-407`). Dadurch kann ein verspätetes Shutdown-Signal eine bereits terminal geschlossene Zeile nicht wiederbeleben. Die kontrollierten Terminalpfade setzen die Unterbrechungsserie zurück (`FundInitialRetrievalJobStore.cs:282-315`, `:427-448`).

## R3, WAL und Update-Betrieb

### Worker-Resilienz

Die Worker-Schleife fängt `SqliteException` mit SQLite-Fehlercodes 5/6 pro Iteration und verschiebt auf den nächsten Poll (`src/Fondslupe.Web/Holdings/FundRetrievalContracts.cs:125-158`, `:219-220`). Recovery läuft am Kopf jeder Iteration (`FundRetrievalContracts.cs:176-217`), wodurch ein durch eine abgebrochene Transition verwaister `running`-Zustand nicht bis zum Prozessneustart liegen bleibt. Nicht-transiente Persistenzfehler propagieren weiterhin; das ist fail-fast bei Korruption und keine Vakuum-Behandlung.

Der Busy-Timeout ist explizit und begrenzt konfigurierbar (`src/Fondslupe.Web/Infrastructure/DatabaseInitializer.cs:74-92`). Der `EnsureFund`-Read-fast-path vermeidet für bereits registrierte ISINs eine Schreibtransaktion (`src/Fondslupe.Web/Holdings/HoldingsSnapshotService.cs:31-57`).

Bewusstes Residuum: Dauerhafte Schreib/Schreib-Saturierung verzögert Erstabrufe weiterhin und kostet jeweils Busy-Timeout- bzw. Poll-Zeit. Das ist die dokumentierte Verzögerungssemantik, aber kein Datenverlust oder Host-Stopp mehr.

### WAL-Nebenwirkungen auf Backup und Update

Die Initialisierung aktiviert WAL persistent (`src/Fondslupe.Web/Infrastructure/DatabaseInitializer.cs:60-71`). Ich habe die querschnittliche Betriebsfrage gesondert geprüft.

Online-Backup-Probe unter WAL mit noch uncommitted Nebenwrite:

```text
journalMode=wal
sourceWalOrShmPresent=true
committedJobRows=1
uncommittedFundRows=0
integrity=ok
backupWalExistsBeforeOpen=false
backupShmExistsBeforeOpen=false
backupSize=176128
hashLength=64
```

Bewertung: `DatabaseBackupService` benutzt die SQLite-Online-Backup-API (`src/Fondslupe.Web/Infrastructure/DatabaseBackupService.cs:53-88`) statt eines rohen Dateikopierens. Die erzeugte Backup-Hauptdatei ist allein konsistent und self-contained; committed Daten sind enthalten, uncommitted WAL-Daten nicht. Zusätzliche `-wal`/`-shm`-Dateien sind für den Backup-Restore nicht erforderlich.

Das Update-Verfahren geht ebenfalls korrekt mit den Seitendateien um:

- Self-update erzwingt Daten-, Backup- und Workspace-Verzeichnisse außerhalb des per move-aside ausgetauschten Anwendungsverzeichnisses (`src/Fondslupe.Web/Updating/UpdateConfiguration.cs:95-142`). Live-Datenbank und WAL-Seitendateien werden also nicht versehentlich mit der Anwendung wegbewegt.
- Der Windows-Rollback entfernt `databasePath-wal` und `databasePath-shm`, bevor die gesicherte Hauptdatenbank zurückkopiert wird (`src/Fondslupe.Web/Updating/Scripts/Update-Fondslupe.ps1:221-229`).
- Der Linux-Rollback macht dasselbe (`src/Fondslupe.Web/Updating/Scripts/update-fondslupe.sh:126-133`).
- Vor dem Dateiaustausch wird der Backend-Prozess gestoppt und sein Exit abgewartet (`Update-Fondslupe.ps1:100-164`).

Damit verhindert das Verfahren insbesondere, dass ein nach dem Update verbliebenes WAL gegen eine zurückgesetzte ältere Hauptdatenbank replayed wird. Ich sehe hier kein neues WAL-bedingtes Backup- oder Move-aside-Defizit. Restliche Betriebsgrenze: Ein fremder, nicht zum Update-Lifecycle gehörender Prozess mit offenem Datenbankhandle kann Dateioperationen natürlich weiterhin stören; das ist keine neue WAL-Schwäche.

## Testflake-Behandlung

Das begrenzte `WaitUntilAsync` in `tests/Fondslupe.Tests/Holdings/FundApiContractTests.cs:844-858` wartet maximal zehn Sekunden und führt danach denselben harten Assert aus. Die Verwendung im Prozess-Kill-Test (`FundApiContractTests.cs:524-536`) prüft weiterhin genau denselben durable `queued`-Zustand. Das ist keine Vakuum-Verwässerung: Bei echtem Recovery-Versagen läuft die Frist ab und der Test schlägt fehl. Die Behandlung ist als legitime begrenzte Async-/OS-Teardown-Warte akzeptabel.

## Bonus-Härtung Erst-Response-Race

Die erste registrierende Antwort nutzt bei einem von derselben Anfrage erzeugten Job jetzt die erste Registrierungszeitpunkt-Fundzustandslesung statt einer erneuten mutable Lesung (`src/Fondslupe.Web/Holdings/FundContractService.cs:68-130`). Das schließt die beschriebene netzfreie Unsupported-Race für die Scheduling-Commit-Aussage. Folgeaufrufe lesen weiterhin den persistenten aktuellen Zustand. Ich sehe keine Vertragsverletzung in dieser Härtung.

## Test- und Checkstatus

Eigenständig im Independent-Worktree ausgeführt:

```text
dotnet test Fondslupe.slnx --configuration Debug --no-restore
=> 372/372 bestanden, 0 fehlgeschlagen, 0 übersprungen

dotnet test Fondslupe.slnx --configuration Release --no-restore
=> 372/372 bestanden, 0 fehlgeschlagen, 0 übersprungen

dotnet test Fondslupe.slnx --configuration Release --no-build --collect:"XPlat Code Coverage"
=> 372/372 bestanden, 0 fehlgeschlagen, 0 übersprungen
=> line-rate 0.9055, branch-rate 0.7833

dotnet test tests/Fondslupe.Tests/Fondslupe.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~InitialRetrievalJobStoreRetryPolicyTests|FullyQualifiedName~InitialRetrievalWorkerResilienceTests"
=> 10/10 bestanden

npm run test:release
=> 33/33 bestanden
```

GitHub-Stand zum Prüfzeitpunkt:

```text
PR #12 headRefOid=bbcc6f568d3e9432ee7115e885286cc973a00904
mergeStateStatus=CLEAN
state=OPEN
7/7 Checks SUCCESS:
pr-build-test, pr-package-build, pr-package-smoke, pr-package-smoke-linux,
pr-package-smoke-windows, pr-security-scan, pr-static-quality
```

Der CI-`pr-build-test`-Log bestätigt ebenfalls 372/372 im Coverage-Lauf.

## Residuen

1. **Single-producer-Annahme des Wasserstands:** Ein künftiger unabhängiger Importproduzent für denselben Fonds müsste die Korrelation erneut fachlich absichern. Im aktuellen Produktpfad erzeugt nur der serialisierte Worker diese Ereignisse; Mehrinstanzbetrieb ist dokumentiert ausgenommen.
2. **Lock-Saturierung bleibt Verzögerung:** Dauerhafte Schreibkonkurrenz stoppt den Host nicht mehr, kann Erstabrufe aber weiterhin auf unbestimmte Zeit verzögern. Das ist bewusst und ehrlich, keine vollständige Verfügbarkeitsgarantie.
3. **Terminale Unterbrechungscodierung ist generisch:** Die Einzelunterbrechungen sind ehrlich codiert; der Endcode bei der fünften Unterbrechung benennt nicht mehr die konkrete letzte Ursache. Keine funktionale Schwäche.
4. **AK 7.7 extern:** Reale HSBC-Testinstanzverifikation bleibt weiterhin ausständig und ist nicht Gegenstand dieser lokalen Nachschärfung.

## Gesamturteil

Die R1-R3-Nachschärfung ist **bestätigt**. Die strukturelle Wasserstandkorrelation ist uhrunabhängig und atomar korrekt, Shutdown- und Crash-Unterbrechungen teilen jetzt dieselbe begrenzte Politik, der Worker überlebt transiente SQLite-Sättigung, und die WAL-Einführung ist im geprüften Backup-/Rollbackbetrieb abgesichert.
