# Testergebnisse — Schritt 5

## unbewiesen

- Alle Kommandos wurden lokal im Schritt-Worktree ausgeführt. Die In-Process-API-Tests verwenden die reale `Program.cs`-Pipeline, echtes HTTP-Endpunktrouting, die echte Client-Security-Kette und reale SQLite-Dateien in temporären Verzeichnissen; sie sind bewusst netzunabhängig und ersetzen nicht die externe Testinstanz aus AK 5.9.
- Die npm-Release-Tests prüfen die unveränderte Release-Toolchain und nicht die neue ISIN-Fachlogik. Sie sind als Konventions-/Release-Sicherung relevant.

## kaputt

Keine bekannten kaputten Tests im Endstand.

## unbekannt

Keine offenen Testfragen.

## Ergebnis

**Status:** Lokal bestanden; CI für den Implementierungsendstand grün; externer Testinstanznachweis offen.

## Finale lokale Kommandos

| Kommando | Ergebnis |
|----------|----------|
| `dotnet test Fondslupe.slnx --configuration Release --no-restore --collect:"XPlat Code Coverage"` | **204/204 bestanden, 0 Fehler, 0 übersprungen** |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format Fondslupe.slnx --verify-no-changes --no-restore --verbosity minimal` | bestanden, keine Abweichung |
| `git diff --check` | bestanden, keine Whitespace-Fehler |

Laufzeitumgebung der lokalen Nachweise: .NET SDK `11.0.101`, Node `24.15.0`, npm `11.10.0`.

## Coverage des finalen .NET-Laufs

| Kennzahl | Wert |
|----------|-----:|
| Line Coverage gesamt | **91,69 %** (`line-rate 0.9169`; 3510 von 3828 Zeilen) |
| Branch Coverage gesamt | **81,19 %** (`branch-rate 0.8119`; 1317 von 1622 Zweigen) |
| `FundApiEndpoints` | Line 94,59 %, Branch 75,00 % |
| `FundContractService` | Line 97,14 %, Branch 83,33 % |
| `IsinValidator` | Line 100,00 %, Branch 92,50 % |
| `FundRetrievalDisclosure` | Line 100,00 %, Branch 100,00 % |

Die Coverage ist eine Orientierung, nicht das alleinige Abnahmekriterium. Die sicherheits- und datenwahrheitsrelevanten Endpunktpfade sind zusätzlich verhaltensbasiert in der untenstehenden Matrix belegt.

## CI-Nachweis

Der Draft-PR `#10` wurde zunächst mit dem Implementierungscommit erstellt. Nach dem Testhärtungscommit `3e52ad1` ist der GitHub-Actions-Lauf **`52957971067`** vollständig grün:

| Check | Ergebnis |
|-------|----------|
| `pr-static-quality` | pass |
| `pr-build-test` | pass |
| `pr-security-scan` | pass |
| `pr-package-build` | pass |
| `pr-package-smoke` | pass |
| `pr-package-smoke-linux` | pass |
| `pr-package-smoke-windows` | pass |

Zusätzlich war der spätere Lifecycle-Artefaktstand `7f18256` im Lauf **`52960084065`** vollständig grün. Da jeder weitere Dokumentations- oder Härtungscommit einen neuen Head erzeugt, wird kein selbstreferenzieller Endstatus im selben Artefakt behauptet; der finale PR-Head ist fail-fast zu überwachen und sein Checkstatus dem Draft-PR zu entnehmen.

## Verhaltensmatrix der neuen ISIN-API-Tests

| Anforderung/Probe | Test | Ergebnis |
|-------------------|------|----------|
| unbekannte gültige ISIN registriert genau einmal | `UnknownValidIsin_IsRegisteredOnceAndReturnsPendingWithoutInventedData` | Bestanden: `200`, `pending`, `registered-no-retrieval-pipeline`, genau eine `funds`-Zeile, `support_state = pending` |
| erfolgreiche Antworten nicht zwischenspeichern | Derselbe Test | Bestanden: `Cache-Control: no-store` auf `holdings` und `status` |
| keine erfundenen Daten bei `pending` | Derselbe Test | Bestanden: `positions = null`, `snapshot/latestSnapshot = null`, `holdingsAvailable = false`, keine Snapshot-/Positions-/Validierungszeilen |
| Retrieval-Offenlegung ehrlich | Derselbe Test und Zustandstests | Bestanden: `issuerRequestTriggered = false`, `backgroundJobQueued = false`, exakt `mode = disabled-no-retrieval-pipeline` |
| nicht-vakuoses Hintergrund-Testdouble | Derselbe Test | Bestanden: dieselbe DI-Instanz, positive Zählerkontrolle, danach null Scheduling-Aufrufe über API |
| parallele erste Registrierung | `RepeatedAndParallelRequests_RegisterExactlyOnceAndReturnConsistentPendingState` | Bestanden: 16 parallele erste Anfragen, eine Zeile, konsistente `pending`-Antworten |
| wiederholte Groß-/Kleinschreibung | Derselbe Test | Bestanden: lowercase-Wiederholung liefert kanonische ISIN und kein Duplikat |
| ungültige Formen und Prüfziffer | `InvalidIsinForms_ReturnDistinctBadRequestWithoutRegistrationOrRetrieval` plus `IsinValidatorTests` | Bestanden: `400 INVALID_ISIN`, keine Registrierung, keine Folgeverarbeitung; führende/folgende Leerzeichen invalid |
| fehlendes Token | `DataReadScope_IsRequiredAndRevocationIsAuditedUniformly` | Bestanden: `401`, keine Registrierung |
| fehlender Scope | Derselbe Test | Bestanden: `403`, keine Registrierung, Audit `CLIENT_SCOPE_FORBIDDEN` |
| IP-Regel verletzt | Derselbe Test | Bestanden: `403 CLIENT_IP_FORBIDDEN`, keine Registrierung, Audit |
| Widerruf zwischen Anfragen | Derselbe Test | Bestanden: vorher `200`, nach Widerruf `401`, Audit `CLIENT_REVOKED` |
| Prozessneustart | `RegistrationAndPendingState_SurviveHostRestartWithoutCreatingBackgroundWork` | Bestanden: zweiter Host auf derselben SQLite-Datei liefert weiter `pending`, keine Hintergrundarbeit |
| Prozessabbruch unmittelbar nach Registrierung | `ProcessKillImmediatelyAfterCommittedRegistration_PreservesSinglePendingRegistration` | Bestanden: separater Betriebssystemprozess meldet `REGISTERED` erst nach synchroner Commit-Operation, wird anschließend gewaltsam beendet; ein realer API-Host findet genau eine `pending`-Registrierung und keinen Snapshot |
| real importierter Snapshot | `ExistingValidatedSnapshot_IsReportedTruthfullyInsteadOfInventedContractData` | Bestanden: `available`, reale Quelle, Stichtag/Metadaten und persistente Position, keine Erfindung |
| `stale` mit vorhandenem Snapshot | `StaleAndUnsupportedStates_KeepExistingSnapshotFactsHonestWithoutTriggeringRetrieval` | Bestanden: `stale`, `valid-snapshot-stale`, `holdingsAvailable = true`, reale Snapshotdaten/Positionen bleiben sichtbar |
| `unsupported` mit vorhandenem Snapshot | Derselbe Test | Bestanden: `unsupported`, Grund unverändert, vorhandene persistente Snapshotfakten bleiben ehrlich sichtbar, keine Retrieval-Flags |
| Persistenzversagen | `PersistenceFailure_ReturnsControlledUnavailableErrorInsteadOfFakePendingState` | Bestanden: kontrolliertes `503 FUND_STORE_UNAVAILABLE`, kein `state`, keine Snapshoterzeugung, kein Scheduling |

## Netzunabhängigkeit und Egress-Nachweis

- Die neuen API-Tests rufen ausschließlich den In-Process-Host und temporäre lokale SQLite-Dateien auf.
- Der Produktivdiff der ISIN-API enthält keinen `HttpClient`, keine Socket-API, kein natives Curl und keine Emittenten-URL-Ausführung.
- `fixture://issuer/holdings.csv` ist nur ein persistierter Testquellschlüssel des internen Snapshot-Fixtures und keine abrufbare Netzadresse.
- Es wurde kein neuer `IHostedService`, Timer, Auftrag oder Auftragsstore ergänzt.
- Die allgemeinen `NetworkUsageGuardTests` und der Hygiene-/Konventionstestbestand laufen im vollständigen `204/204`-Lauf mit.

## Besonderheit des ersten Coverage-Versuchs

Ein erster vollständiger Coverage-Lauf endete nicht wegen eines Produktiv- oder Testdefekts, sondern weil ein bereits vorher existierendes ignoriertes Coverage-Artefakt im Arbeitsbaum einen absoluten lokalen Pfad enthielt und der Repository-Hygiene-Konventionstest dieses Artefakt korrekt beanstandete. Die ignorierten Testergebnisverzeichnisse wurden entfernt; der unmittelbar wiederholte vollständige Lauf erzeugte das oben genannte saubere Endergebnis `204/204`. Dieser Verlauf wird festgehalten, damit der einmalige rote Lauf nicht mit einem fachlichen Defekt verwechselt wird.

## npm-Audit-Einordnung

`npm audit` meldet in der unveränderten gepinnten Release-Toolchain 38 bekannte Verwundbarkeiten (34 moderat, 4 hoch). Alle npm-Pakete sind `devDependencies`; `npm audit --omit=dev` meldet 0, und die Pakete werden nicht in das installierbare Anwendungspaket kopiert. Der PR-Security-Scan ist grün. Diese bestehende Toolchain-Lage wurde durch Schritt 5 nicht verändert und ist kein neu eingeführter Release-Blocker, sollte aber in separater Release-Wartung weiter beobachtet werden.

## Externer Restnachweis

AK 5.9 bleibt offen: Owner-Merge, installierbares Paket dieses Schrittstands, bereitgestellte Testinstanz und ein dort provisionierter Testclient mit `data:read` sind erforderlich. Die externe Prüfung muss Registrierung, Wiederholung, Neustart-Persistenz und Abwesenheit von Emittentennetz-/Hintergrundabruf auf der realen Instanz nachvollziehen. Sie ist in `pending-verification.md` registriert.
