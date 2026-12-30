# acceptance.md — Unabhängige Abnahme

Geprüfter Stand: Branch `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-1-auslieferungs-betriebsgrundgeruest`, Commit `e0364f635aac68d529d1a6b600fc5d9186488a8d` (lokal und remote identisch). Zweiter, vollständig neuer Abnahmedurchlauf nach den Korrekturcommits `220b396`, `6f05f93`, `6628816` und `fe91c18`. Die Prüfung war nicht autoritativ reparierend: Es wurden keine Produkt-, Workflow-, Lifecycle- oder Prozessdateien geändert und nichts committet; außer dieser Abnahmedatei wurden nur temporäre Prüfverzeichnisse außerhalb des Repositories verwendet.

## unbewiesen

- **AK 1.8 — reale Pre-Release-Erzeugung:** Die Workflowdefinition ist vorhanden und die bisherige Blockade durch das fehlende Lockfile ist beseitigt. Ein realer Lauf nach Owner-Merge nach `staging` liegt aber noch nicht vor; der Punkt ist in `pending-verification.md:5` registriert.
- **AK 1.14 — elevated IIS-Pool-/Site-Deployment:** Die reale Pool-Stopp/Start- und Site-Deployment-Verifikation unter IIS steht weiter aus; sie ist in `pending-verification.md:7` registriert.
- **AK 1.16 — echte Browserbedienung und belastbare Kalenderlaufzeit:** Beide Fähigkeiten sind jetzt ehrlich als nicht nachgewiesen beziehungsweise nicht zugesichert geführt (`test-instance-capabilities.md:15-16`) und in `pending-verification.md:8-9` registriert. Reale Nachweise liegen nicht vor.
- **AK 1.17 — vollständige Profil-W-/Profil-L-Endverifikation:** Die Profilzuordnung ist lokal vorhanden, die vollständige externe Windows/IIS-Kette und die Linux-systemd-Endverifikation stehen aus (`pending-verification.md:10-11`).
- **Spätere externe Betriebsvoraussetzungen:** Prozessbezogene Egress-Beobachtung und fehlerdomänenunabhängiger Kontroll-Webhook bleiben für spätere Schritte offen (`pending-verification.md:12-13`).

## kaputt

- **AK 1.9 — Die wirksame Merge-Schutzverdrahtung ist aktuell nachweislich nicht vorhanden.** Mit ausreichenden ownerseitigen Repository-Rechten wurde die Branch-Protection-API erneut abgefragt. Für `staging` und `main` ist Branch-Protection zwar aktiviert, aber `required_status_checks.contexts` und `required_status_checks.checks` sind jeweils leer; Repository-Rulesets sind ebenfalls leer. Die vier Pflichtkontexte laufen zwar im PR grün, fehlende oder rote Kontexte würden nach dem Verlassen des Draft-Zustands nicht durch die gegenwärtige Repository-Konfiguration blockiert. Der Punkt ist registriert, aber nicht mehr nur „unbewiesen“: Die gegenwärtige Konfiguration erfüllt das Kriterium nicht.
- **Projektplan / CI-Regression — Der geplante Windows-Runner-Smoke im PR-Package-Gate fehlt.** Der verbindliche Schrittplan beschreibt in `plan.md:50` einen Smoke-Start des Windows-Artefakts auf einem Windows-Runner „ebenso“ wie den Linux-Smoke. Der tatsächliche Job `pr-package-smoke` läuft ausschließlich auf `ubuntu-latest` (`.github/workflows/pr-ci.yml:148-150`) und enthält nur einen Linux-Artefakt-Smoke sowie eine Linux-Listenerprüfung (`.github/workflows/pr-ci.yml:192-240`). Es gibt keinen Windows-Runner-Job oder Windows-Smoke-Schritt. Der Windows-Smoke wurde in dieser Abnahme manuell nachgeholt und bestanden; das geplante automatische CI-Regressionstor fehlt dennoch.
- **Lifecycle-Evidenz — `review.md` enthält weiterhin falsche oder unbelegte Nachweisangaben.** Beispiele: `review.md:17` und `review.md:23` nennen „Probe-PR #2“, während der tatsächliche und in `test-results.md:65` dokumentierte Fehlerinjektions-PR **#4** war. `review.md:19` behauptet Hook-Proben „in `test-results.md`“, doch diese Datei enthält keinen Hook-Nachweis. `review.md:28` spricht von „drei CI-Artifact-Run-IDs“, während `test-results.md:41` nur eine Run-ID dokumentiert und keine weiteren Belege auffindbar sind. Dadurch ist die ursprüngliche Abweichung an der Review-Evidenz nur teilweise behoben.

## unbekannt

- Verhalten des realen `semantic-release`-Laufs nach dem ersten Owner-Merge, insbesondere Versionsauflösung, Release-Notizen, Tag-/Release-Erzeugung und Asset-Upload in der tatsächlichen GitHub-Umgebung.
- IIS-In-Process-Verhalten beim ersten echten Pool-Start nach Deployment; weiterhin Teil der offenen externen IIS-Verifikation.
- Reale Linux-systemd-Installation, Neustart- und Update-Rückkehr im Zielprofil; der Linux-CI-Smoke ersetzt diese Endverifikation nicht.
- Ausnutzbarkeit der im npm-Release-Tooling gemeldeten transitiven Schwachstellen im konkreten Workflow-Kontext. Die Befunde sind real, aber nicht ohne weitere Analyse als exploitierbar einzustufen.

## Ergebnis

**Abweichungen gefunden — Schritt 1 ist weiterhin nicht zur uneingeschränkten Owner-Übergabe bereit.**

Die inhaltlichen Kernkorrekturen des ersten Durchlaufs sind größtenteils stark: Das npm-Lockfile ist vorhanden und `npm ci` reproduzierbar; der `msTools.Updater`-GitHub-Manifestvertrag wurde nun direkt gegen die tatsächliche Bibliothek geprüft; Generator, Schema, Tests und Workflows verwenden konsistent `update.json`; die Projektregistrierungen und die Fähigkeitenmatrix wurden wesentlich ehrlicher nachgezogen; der aktuelle PR-Lauf hat alle vier erwarteten Kontexte grün und erzeugt ein schema-geprüftes `update.json`-Artifact.

Die Abnahme bleibt dennoch negativ, weil drei Punkte weiterhin beziehungsweise neu belegt offen sind:

1. die wirksame Pflichtcheck-/Branch-Protection-Verdrahtung ist aktuell leer und damit nicht vorhanden;
2. der im verbindlichen Schrittplan geforderte Windows-Runner-Smoke fehlt im PR-CI-Gate;
3. die korrigierte Review-Evidenz enthält weiterhin falsche oder unbelegte Nachweisangaben.

## Abweichungen

1. **AK 1.9 nicht erfüllt — erforderliche Statuschecks sind in der wirksamen Repository-Konfiguration leer.** Ownerseitig berechtigte API-Abfragen zeigen für `staging` und `main` jeweils leere `required_status_checks.contexts`/`checks` und keine Rulesets. Die vier PR-Kontexte existieren und sind grün, aber ihre Merge-Wirkung ist derzeit nicht verdrahtet.
2. **Verbindlicher CI-Planpunkt nicht umgesetzt — kein Windows-Runner-Smoke.** `plan.md:50` fordert den Windows-Artefakt-Smoke auf einem Windows-Runner; `pr-ci.yml` enthält nur Ubuntu/Linux. Der manuelle Smoke in dieser Abnahme mildert das Risiko, ersetzt aber nicht das verbindlich geplante automatische Gate.
3. **Korrigierte Lifecycle-Review weiterhin nicht vollständig wahrheitsgemäß.** Falscher Probe-PR (`#2` statt `#4`), Verweis auf nicht vorhandene Hook-Proben in `test-results.md` und unbelegte Angabe „drei CI-Artifact-Run-IDs“. Die Evidenzkorrektur ist daher nicht abgeschlossen.

## Korrekturprüfung erster Durchlauf

| # | Abweichung aus `acceptance-schritt-1.1.md` | Korrekturstatus | Unabhängig geprüfter Befund |
|---|---|---|---|
| 1 | Fehlendes npm-Lockfile bei zwingendem `npm ci` | **behoben** | `package-lock.json` ist vorhanden und versioniert. Selbst ausgeführt: `npm ci --dry-run --ignore-scripts` erfolgreich; ein reales temporäres `npm ci` endete ebenfalls mit Exitcode 0. Verbleibender separater Sicherheitsbefund siehe Hinweise. |
| 2 | Vertragsverifizierung gegen `msTools.Updater` wurde auf Schritt 2 verschoben | **behoben** | Die Verschiebungsformulierung ist entfernt. `installation.md:72-93` dokumentiert die verbindliche Version `0.11.0-rc.8`, die Paketinspektion und die Vertragsprüfung. In dieser Abnahme wurde die net10-Assembly selbst reflektiert und ein erzeugtes `update.json` erfolgreich in den internen GitHub-Manifesttyp deserialisiert. Die ursprüngliche Reihenfolgeverletzung ist historisch nicht rückgängig zu machen, aber der Vertrag ist jetzt verifiziert und korrigiert. |
| 3 | Wahrscheinlich inkompatibles Manifestformat | **behoben** | Generator und Schema verwenden jetzt `update.json` mit `version`, `releaseNotes`, `publishedAt`, `assets[]` und den Asset-Feldern `platform`, `runtimeIdentifier`, `assetName`, `assetUrl`, `sha256`, `sizeBytes` (`generate-update-manifest.mjs`, `update-manifest.schema.json`). Die Direktprüfung gegen `msTools.Updater 0.11.0-rc.8` bestätigte dieselben Typen und Felder. |
| 4 | Branch-Protection-/Pflichtcheck-Restpunkt nicht registriert | **behoben** | Der Restpunkt ist jetzt ausdrücklich in `pending-verification.md:6` registriert. Die zugrunde liegende Verdrahtung ist weiterhin offen und wurde in diesem zweiten Durchlauf sogar als aktuell leer nachgewiesen; siehe Abweichung 1. |
| 5 | Reale Pre-Release-Erzeugung nicht registriert | **behoben** | Der post-merge Pre-Release-Nachweis ist jetzt als eigener externer Punkt in `pending-verification.md:5` registriert. |
| 6 | Browserfähigkeit falsch aus `curl` begründet | **behoben** | `test-instance-capabilities.md:14-15` trennt jetzt sauber zwischen Headless-HTTP und echter Browserbedienung mit Rendering; letztere ist ausdrücklich unbewiesen und registriert. |
| 7 | Eingeschränkte Kalenderlaufzeit nicht als externer Restpunkt geführt | **behoben** | `test-instance-capabilities.md:16` und `pending-verification.md:9` führen die Kalenderlaufzeit jetzt als eingeschränkten externen Risiko-/Muss-Restpunkt. |
| 8 | Lifecycle-Review bildet die Akzeptanzkriterien nicht korrekt ab | **teilweise** | `review.md` verwendet jetzt den verbindlichen AK-Wortlaut und ehrlichere Status. Es bleiben jedoch konkrete Falsch-/Leerangaben: Probe-PR `#2` statt `#4`, Verweis auf nicht dokumentierte Hook-Proben und unbelegte „drei CI-Artifact-Run-IDs“. Siehe Abweichung 3. |
| 9 | Quantitativ falsche Testangabe | **behoben** | `review.md:36-37` und `test-results.md:11-12` nennen jetzt 18/18 .NET-Tests und 22/22 Node-Tests. Selbstausführung in dieser Abnahme bestätigte beide Werte exakt. |
| 10 | Schema-Prüfung nur handgeschriebene Generatorvalidierung | **behoben** | `validate-update-manifest-schema.mjs` verwendet echte AJV-2020-Validierung mit `ajv-formats`. Der PR-, Staging- und Release-Workflow rufen sie auf; Node-Tests enthalten positive und negative Schemafälle. Der aktuelle CI-Lauf meldete „Update manifest schema valid“. |

## Externe Verifikation ausstehend

- **Owner-Korrektur/Verifikation der Branch-Protection:** Die vier Kontexte `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-smoke` müssen für `staging` und später `main` tatsächlich erforderlich werden beziehungsweise eine gleichwertige verbindliche Merge-Sperre muss nachgewiesen werden. Der aktuelle Befund ist nicht nur offen, sondern negativ: Die Required-Check-Listen sind leer.
- **Reale Pre-Release-Erzeugung nach Owner-Merge von Schritt 1** einschließlich Pre-Release, Assets und `update.json` (**AK 1.8**).
- **Einmalige elevated IIS-Pool-/Site-Deployment-Verifikation** unter realer IIS-Konfiguration (**AK 1.14**).
- **Echte Browserbedienung mit Rendering** der Testinstanz spätestens vor den UI-Schritten (**AK 1.16**).
- **Belastbare Kalenderlaufzeit oder alternative Betriebsumgebung/Rücksetzregel** für spätere lange Gatter (**AK 1.16**).
- **Vollständige externe Profil-W-Endverifikation** inklusive frischer Installation, Neustart, Update-Rückkehr, Reverse-Proxy/Loopback und später Watchdog/Smoke (**AK 1.17**).
- **Profil-L-Endverifikation** auf realer Linux/systemd-Installation (**AK 1.17**).
- **Prozessbezogene Egress-Beobachtung ohne Administratorrechte** vor dem ersten externen Fachadapter-Schritt.
- **Fehlerdomänenunabhängiger Kontroll-Webhook-Empfänger** für Schritt 10.

## Verifikationsnachweise

| AK | Unabhängiger Befund |
|---|---|
| 1.1 | **Lokal erfüllt.** Selbst ausgeführt: Release-Build erfolgreich ohne Warnungen/Fehler; `dotnet test Fondslupe.slnx --configuration Release --no-build`: **18/18 bestanden**. `/health` eines aktuellen Windows-Pakets lieferte `status: ok`, die erwartete Vertragsversion und `database: ok`. Eine simulierte abgebrochene Erstinitialisierung (nur vorbereitete Migrationstabelle, noch keine angewendete Migration) wurde ebenfalls gestartet; die Anwendung vervollständigte die Migration und antwortete gesund. |
| 1.2 | **Lokal erfüllt.** Netzwerknutzungs- und Repository-Hygiene-Konventionstests sind vorhanden und laufen in den 18/18 .NET-Tests mit. Die Tests selbst benötigen keine externen Fachquellen. |
| 1.3 | **Erfüllt.** Aktueller PR-Lauf `52658371469` auf Head-SHA `e0364f6`: alle vier Jobs erfolgreich. Der frühere Fehlerinjektions-PR #4 zeigte reale rote `pr-build-test`- und `pr-static-quality`-Kontexte; Probebranch ist entfernt. |
| 1.4 | **Lokal erfüllt.** Lokale Windows-/Linux-ZIPs enthalten vollständige `release-metadata.json` und beide Installationsskripte. Das aktuelle lokale Windows-ZIP wurde ohne SDK/Checkout aus einem entpackten Paket gestartet und beantwortete `/health` mit Paketversion und Commit-SHA. Das Linux-Paket wurde im CI-Runner gestartet und beantwortete `/health`. |
| 1.5 | **Lokal erfüllt mit Portabilitätshinweis.** In einem temporären Klon des Schrittstands blockierte `pre-commit` einen Commit auf `main` mit Exitcode 1 und `pre-push` einen simulierten Push nach `main` mit Exitcode 1. Aktivierung ist dokumentiert. Hinweis: Die Hook-Dateien sind im Git-Index als `100644` statt ausführbar `100755` eingetragen; unter der geforderten Windows/Git-Bash-Entwicklungsumgebung funktionierte die Probe, für Linux-Entwicklerklone sollte das Executable-Bit korrigiert werden. |
| 1.6 | **Lokal erfüllt.** Eigener `git grep`-Scan über die getrackten Dateien außerhalb der Scan-Definitionen fand keine Tokens, Private-Key-Blöcke oder maschinenspezifische Repository-/Benutzerpfade. |
| 1.7 | **Teilweise erfüllt / externer Endnachweis offen.** Installationsanleitung und Workflows sind vorhanden; die reale saubere Testinstanz-Endverifikation bleibt definitionsgemäß extern. |
| 1.8 | **Workflowdefinition erfüllt, realer Nachweis extern offen.** `staging-ci.yml` und `release.yml` unterscheiden Pre-Release/Stable und führen nun `npm ci` mit vorhandenem Lockfile aus. Reale Pre-Release-Erzeugung steht post-merge aus. |
| 1.9 | **Nicht erfüllt im Repository-Zustand.** Vier benannte Kontexte existieren und sind grün; ownerseitig berechtigte API-Abfrage zeigt jedoch leere erforderliche Checks auf `staging` und `main`. Siehe Abweichung 1. |
| 1.10 | **Erfüllt.** `global.json` pinnt SDK `11.0.101`; Projekte zielen auf `net10.0`; Workflows pinnen .NET `11.0.101` und Node `24.15.0`. Build/Tests wurden mit dieser Konfiguration selbst ausgeführt. |
| 1.11 | **Erfüllt.** Der aktuelle CI-Linux-Smoke zeigte Listener ausschließlich auf `127.0.0.1:5080` und `[::1]:5080`; die Loopback-Prüfung lief im Job. LAN-Bindung ist dokumentiert und warnbehaftet. |
| 1.12 | **Erfüllt.** Draft-PR #3 gegen `staging` existiert auf dem Schritt-Branch. Per GitHub-Project-Abfrage wurde Project #6 mit dem Item „Schritt 1: Auslieferungs- und Betriebsgrundgerüst mit Health“, Feld `Schrittstatus=In Arbeit` und PR-Verweis auf PR #3 im Body nachgewiesen. `steps.md` zeigt synchron `In Arbeit`. |
| 1.13 | **Erfüllt.** Im aktuellen PR-Lauf `52658371469` wurden Windows-/Linux-ZIPs und `artifacts/update.json` erzeugt und als versioniertes Artifact `fondslupe-packages-52658371469-0.0.0-ci.52658371469-65c53319` hochgeladen. Logs belegen vollständige Metadatenvalidierung, Manifesterzeugung, echte Schema-Validierung, Linux-Smoke und Loopback-Prüfung. |
| 1.14 | **Teilweise erfüllt / externer Rest offen.** Historische Installation und Update aus einem CI-Artifact sind dokumentiert. In dieser Abnahme wurden zusätzlich negative Installer-Injektionen selbst ausgeführt: ad-hoc-Paket ohne Metadaten und beschädigtes Paket ohne Anwendungsbinärdatei wurden unter Windows und Linux mit Exitcode 1 abgelehnt. Elevated IIS-Verifikation bleibt extern offen. |
| 1.15 | **Lokal erfüllt.** Die Matrix in `installation.md` unterscheidet Windows/IIS und Linux/systemd in den geforderten acht Spalten. |
| 1.16 | **Dokumentarisch erfüllt, externe Nachweise offen.** Die Matrix ist redigiert und führt fehlende Fähigkeiten jetzt ehrlich als unbewiesen/nicht vorhanden; Browser- und Kalenderpunkte sind registriert. |
| 1.17 | **Lokal erfüllt, externe Endnachweise offen.** Profil-W-/Profil-L-Zuordnung und Nachweisverteilung sind dokumentiert; vollständige externe Ketten stehen aus. |
| 1.18 | **Erfüllt.** Der tatsächliche msTools.Updater-GitHub-Vertrag wurde direkt gegen `0.11.0-rc.8` geprüft. Das erzeugte `update.json` deserialisierte erfolgreich in den internen Manifesttyp und enthielt zwei Assets mit erwarteten URLs, SHA-256 und Größen. `1.0.0-rc.1` enthält nur `lib/net11.0` und ist für das net10-Grundgerüst nicht die Zielversion. Node-Tests: **22/22 bestanden**, einschließlich Schema- und Generator-Negativfällen. |

Zusätzlich selbst ausgeführte Prüfungen:

- `dotnet build Fondslupe.slnx --configuration Release`: erfolgreich, 0 Warnungen, 0 Fehler.
- `dotnet format Fondslupe.slnx --verify-no-changes`: Exitcode 0.
- `dotnet test Fondslupe.slnx --configuration Release --no-build`: 18/18 bestanden.
- `node --test scripts/generate-update-manifest.test.mjs scripts/validate-release-metadata.test.mjs scripts/resolve-release-version.test.mjs`: 22/22 bestanden.
- `npm ci --dry-run --ignore-scripts`: erfolgreich.
- Positive Schemaauswertung des lokal erzeugten `artifacts/update.json`; negative Schemafälle sind in den 22 Node-Tests enthalten.
- Direkte Reflektion/Deserialisierung gegen `msTools.Updater 0.11.0-rc.8` in einem temporären net10-Prüfstand außerhalb des Repositories.
- Temporäre Hook-Probe: direkter Commit auf `main` und simulierter Push nach `main` jeweils Exitcode 1.
- Temporäre Installer-Injektionen: ad-hoc-Paket und beschädigtes Paket jeweils mit Exitcode 1 abgelehnt.
- GitHub-API: PR #3 ist Draft, Head `e0364f6`, vier erwartete Checks erfolgreich; Branch-Protection wie oben beschrieben leer.
- GitHub-Project-Abfrage: Schritt-1-Item, Status `In Arbeit`, PR-Verweis vorhanden.

## Hinweise

- **npm-Sicherheitsbefund, bewusst nicht als eigene formale AK-Abweichung gewertet:** `npm audit` meldet im vollständigen Release-Tooling-Dependency-Baum 27 Schwachstellen (23 moderate, 4 high), überwiegend transitiv über `semantic-release`/gebündeltes `npm`/`tar` sowie veraltete `ajv`-Linie. `npm audit --omit=dev` meldet 0, weil das Tooling vollständig Entwicklungs-/Release-Abhängigkeit ist. Der verbindliche Schrittplan beschreibt den `pr-security-scan` ausdrücklich als NuGet-Vulnerability-Scan; daher wird dies nicht als Verletzung eines formulierten AK gewertet. Es ist aber ein realer, vom Implementierungsstand selbst ehrlich gemeldeter Sicherheitsrestbefund und sollte vor Vertrauen in wiederholte produktive Releases triagiert oder bewusst risikoakzeptiert werden.
- **Installer-Fehlerinjektion funktioniert, eine Meldung ist verbesserungswürdig:** Ein Paket mit fehlendem `updateChannel` wird unter Windows mit StrictMode/`PropertyNotFoundStrict` abgelehnt. Das blockiert die Installation ebenfalls mit Exitcode 1, ist aber weniger handlungsleitend als die eigentlich vorgesehene Validierungsmeldung. Da die Ablehnung wirksam ist, wurde dies nicht als eigene Abweichung gewertet.
- Der manuelle Windows-Paket-Smoke dieser Abnahme beweist Ausführbarkeit des aktuellen lokalen Pakets, schließt aber die oben genannte CI-Gate-Lücke nicht.
- Der Diff seit dem ersten Abnahmebericht ist auf die Korrekturthemen begrenzt; es wurden keine unzusammenhängenden Produktcodeänderungen festgestellt.
- Diese Datei wurde nicht committet. Commit und etwaige Korrekturen obliegen dem normalen Entwicklungsprozess.
