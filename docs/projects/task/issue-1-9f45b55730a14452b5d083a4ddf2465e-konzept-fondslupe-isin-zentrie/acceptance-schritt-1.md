# acceptance-schritt-1.md — Unabhängige Abnahme Schritt 1

Geprüfter Stand: Branch `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-1-auslieferungs-betriebsgrundgeruest`, Commit `a0e090e` (lokal ausgecheckt). Prüfung: unabhängige Abnahme ohne Produkt-/Prozesskorrektur; nur diese Datei wurde geschrieben.

## unbewiesen

- **AK 1.7 — externer Teil:** Installationsanleitung und Workflow-Definition sind vorhanden, aber die reale Ausführbarkeit auf einer sauberen Testinstanz ist nicht abgeschlossen. Der IIS-Pool-/Site-Deployment-Teil ist in `pending-verification.md` offen; eine vollständige saubere Erstinstallation beider Profile ist nicht nachgewiesen.
- **AK 1.8 — externer Teil:** Die reale Pre-Release-Erzeugung nach Owner-Merge ist noch nicht erfolgt und in `pending-verification.md` nicht als eigener Muss-Restpunkt registriert.
- **AK 1.9 — Merge-Wirkung:** Die vier Pflichtcheck-Kontexte sind im Draft-PR sichtbar und grün; dass fehlende oder rote Kontexte die Merge-Bereitschaft nach Verlassen des Draft-Zustands tatsächlich verhindern, ist nicht bewiesen. Die eigene Inventur dokumentiert in `inventory.md:30`, dass keine erforderlichen Statuschecks konfiguriert sind. Ein entsprechender externer Owner-Restpunkt fehlt in `pending-verification.md`.
- **AK 1.12 — GitHub-Project:** Der Draft-PR-Verlauf ist nachvollziehbar; das projektbezogene GitHub-Project `https://github.com/users/martin-stromberg/projects/6` konnte nicht verifiziert werden. Die Project-Seite war für die Prüfung nicht lesbar beziehungsweise nicht auffindbar; die Behauptung „Project #6 synchronisiert" ist daher unbewiesen.
- **AK 1.14 — IIS-Teilaspekt:** Die Entwicklungsverifikation aus CI-Artifact ist größtenteils real ausgeführt worden, aber IIS-Pool-Stopp/Start und Site-Deployment unter realer IIS-Konfiguration bleiben offen.
- **AK 1.16 — Betreiberfähigkeiten:** Eine redigierte Matrix liegt vor, aber die Bewertung ist nicht vollständig beweisbar. Insbesondere wird Browserbedienung in `docs/installation/test-instance-capabilities.md:14` als vorhanden ausgewiesen, obwohl als Nachweis nur `curl`/Headless-HTTP genannt wird; das ist keine Browserbedienung. Die eingeschränkte Kalenderlaufzeit in Zeile 15 ist nicht als externer Muss-/Risikorestpunkt registriert.
- **AK 1.17 — externe Betriebsprofile:** Die lokale Zuordnung ist vorhanden; reale vollständige Profil-W-/Profil-L-Nachweise stehen aus. Profil L ist registriert, die vollständige externe Profil-W-Endverifikation jedoch nicht eindeutig als eigener Restpunkt.
- **Projektübergreifender Gate-Punkt Branch-Protection:** Wenn die Pflichtchecks nicht nachweisbar als erforderlich verdrahtet sind, muss dies nach Projektplan als externer Owner-Restpunkt in `pending-verification.md` geführt werden. Diese Registrierung fehlt.

## kaputt

- **AK 1.8/1.18 — Release- und Pre-Release-Workflow können derzeit nicht erfolgreich starten:** `.github/workflows/staging-ci.yml:114` und `.github/workflows/release.yml:43` führen `npm ci` aus. Im Repository existiert weder `package-lock.json` noch `npm-shrinkwrap.json`; ein selbst ausgeführter `npm ci --dry-run` scheitert deshalb. Damit würde sowohl die Pre-Release-Erzeugung auf `staging` als auch der Stable-Release vor der eigentlichen Release-Logik abbrechen.
- **AK 1.18 — Der verbindliche Update-Manifestvertrag wurde entgegen der Projektplanvorgabe nicht vor Implementierung gegen die verwendete `msTools.Updater`-Version verifiziert.** `docs/installation/installation.md:48-49` sagt ausdrücklich, die Verifizierung gegen die verwendete Updater-Version erfolge erst vor der Integration in Schritt 2. Der Projektplan verlangt dagegen die Verifizierung vor der Implementierung und verbietet implizites Erraten.
- **AK 1.18 — Die behauptete `msTools.Updater`-Kompatibilität ist nicht nur unbewiesen, sondern gegen die vorhandene Referenz plausibel falsch:** Die lokale `msTools.Updater`-Dokumentation beschreibt das Manifest als `update.json` mit dem dortigen Manifestschema; die FinanceManager-Referenzimplementierung erzeugt `version`, `releaseNotes`, `publishedAt` und Assets mit `platform`, `runtimeIdentifier`, `assetName`, `assetUrl`, `sha256`, `sizeBytes`. Fondslupe erzeugt dagegen `update-manifest.json` mit `schemaVersion`, `productName`, `channel`, `prerelease`, `publishedAtUtc` und ohne `releaseNotes`/`publishedAt` (`scripts/generate-update-manifest.mjs:6-12`, `scripts/update-manifest.schema.json:6-23`). Eine Vertragsprüfung gegen die Bibliothek fehlt.
- **AK 1.16 — Fähigkeitenmatrix teilweise falsch positiv:** Browserbedienung wird aufgrund von `curl` als vorhanden behauptet (`test-instance-capabilities.md:14`). Das verletzt die Regel, fehlende oder nicht nachgewiesene Fähigkeiten nicht als vorhanden anzunehmen.

## unbekannt

- **GitHub-Project #6:** Existenz, Items, Status `In Arbeit` und PR-Verweis konnten nicht unabhängig verifiziert werden. Der Zugriff war mit den verfügbaren Berechtigungen nicht möglich; die öffentliche Project-Adresse war nicht nachweisbar lesbar.
- **Wirksame Branch-Protection im Detail:** Das Branch-Objekt meldet `protected: true`, aber ohne Admin-Rechte sind die wirksamen Regeln nicht vollständig einsehbar. Die Eigeninventur dokumentiert keine erforderlichen Statuschecks; eine entgegenstehende wirksame Regel konnte nicht ausgeschlossen werden.
- **Reale Release-Veröffentlichung:** Es existiert noch keine reale Fondslupe-Pre-Release-Veröffentlichung aus dem Workflow; der wegen fehlendem Lockfile prognostizierte Fehler ist daher eine reproduzierbare Workflow-Inkongruenz, aber noch kein historischer Release-Lauf.
- **IIS-In-Process-Verhalten beim ersten echten Pool-Start:** von den Implementierern selbst als unbekannt deklariert; weiterhin extern zu prüfen.

## Ergebnis

**Abweichungen gefunden — Schritt 1 ist nicht zur uneingeschränkten Owner-Übergabe bereit.**

Die technische Kernbasis ist weitgehend stark belegt: lokale Build-/Testausführung, CI-Nachweise, Probe-PR-Fehlerinjektion, Paketartefakte, Metadaten, Loopback-Härtung, Git-Hooks und reale Installation/Update-Ausführung aus einem CI-Artifact wurden unabhängig verifiziert. Es liegen jedoch zwei produktionsrelevante lokale Abweichungen vor:

1. die Release-/Pre-Release-Automation ist wegen fehlendem npm-Lockfile nicht ausführbar;
2. der `msTools.Updater`-Manifestvertrag wurde nicht wie gefordert vorab gegen die Bibliothek verifiziert und weicht nach dem vorhandenen Referenzbefund voraussichtlich vom tatsächlichen Updater-Schema ab.

Zusätzlich sind mehrere externe Nachweise und Registrierungen unvollständig oder unbewiesen. Diese Abweichungen müssen vor einer positiven Schritt-Akzeptanz behoben beziehungsweise einzeln in `pending-verification.md` registriert werden.

## Abweichungen

1. **Fehlendes npm-Lockfile bei zwingendem `npm ci`:** `package-lock.json`/`npm-shrinkwrap.json` fehlen; `npm ci` in beiden Release-Workflows ist dadurch nicht ausführbar.
2. **Vertragsverletzung beim Update-Manifest:** Die geforderte Vorab-Verifizierung gegen `msTools.Updater` wurde auf Schritt 2 verschoben (`docs/installation/installation.md:48-49`), obwohl der Projektplan sie vor Implementierung verlangt.
3. **Wahrscheinlich inkompatibles Manifestformat:** Fondslupe-Manifestfelder und Dateiname weichen von der vorhandenen `msTools.Updater`-/FinanceManager-Referenz ab; keine belastbare Kompatibilitätsprüfung vorhanden.
4. **Branch-Protection-/Pflichtcheck-Restpunkt nicht registriert:** `inventory.md:30` dokumentiert keine erforderlichen Statuschecks, aber `pending-verification.md` enthält keinen entsprechenden Owner-Restpunkt.
5. **Reale Pre-Release-Erzeugung nicht registriert:** AK 1.8 verlangt ausdrücklich externe Verifikation nach Owner-Merge; `pending-verification.md` enthält keinen eigenen Eintrag.
6. **Browserfähigkeit falsch begründet:** `curl` wird als Nachweis für Browserbedienung verwendet.
7. **Eingeschränkte Kalenderlaufzeit nicht als externer Restpunkt geführt:** Die Matrix nennt Sleep/Neustart/Windows-Update als Normalfall, ohne dies als Risiko-/Muss-Voraussetzung für spätere lange Gatter zu registrieren.
8. **Lifecycle-Review bildet die Akzeptanzkriterien nicht korrekt ab:** `review.md` verwendet eine verschobene/veraltete Kriterieninterpretation (z. B. 1.1 als Projektgerüst statt Start/Migration/Health und 1.4 als Migrationen statt Packaging). Dadurch ist das interne Review kein vollständiger Nachweis gegen die verbindlichen AK 1.1–1.18.
9. **Quantitativ falsche Testangabe:** `test-results.md` und `review.md` nennen 13/13 Node-Tests; selbst ausgeführt ergaben dieselben drei Testdateien 18/18 bestandene Node-Tests. Das ist positiv für den Teststand, aber falsch im Nachweisdokument.
10. **Schema-Prüfung ist nur eine handgeschriebene Generatorvalidierung:** `scripts/update-manifest.schema.json` existiert, wird in der CI aber nicht als JSON-Schema ausgewertet; der CI-Schritt „Validate manifest candidate schema" ruft stattdessen `validateUpdateManifest` aus dem Generator auf. Das ist eine Abschwächung des Begriffs „schema-geprüft".

## Externe Verifikation ausstehend

- Reale Pre-Release-Erzeugung nach Owner-Merge von Schritt 1 (**AK 1.8**) — zusätzlich registrierungsbedürftig.
- Wirksame, ownerseitig verbindliche Verdrahtung der vier Pflichtcheck-Kontexte in Branch-Protection/Rulesets oder eine dokumentierte gleichwertige Merge-Sperre (**AK 1.9 / Projektgate**) — zusätzlich registrierungsbedürftig.
- GitHub-Project-Nachweis: Schritt-Item für Schritt 1 mit Status synchron zu `steps.md` und Verweis auf PR #3 (**AK 1.12**).
- Einmalige elevated IIS-Pool-/Site-Deployment-Verifikation unter realer IIS-Konfiguration (**AK 1.14**), bereits registriert.
- Vollständige externe Profil-W-Endverifikation: frische Installation, Neustart, Update-Rückkehr, Reverse-Proxy/Loopback, später Watchdog/Smoke (**AK 1.17**).
- Profil-L-Endverifikation auf realer Linux/systemd-Installation (**AK 1.17**), bereits registriert.
- Echte Browserbedienung der Testinstanz beziehungsweise Korrektur der Fähigkeitenmatrix (**AK 1.16**).
- Belastbare Kalenderlaufzeit für spätere 72/108-Stunden-Gatter oder dokumentierte alternative Betriebsumgebung/Rücksetzregel (**AK 1.16**, spätere Schritte).
- Prozessbezogene Egress-Beobachtung ohne Administratorrechte, bereits registriert für spätere Adapter-Schritte.
- Fehlerdomänenunabhängiger Kontroll-Webhook-Empfänger, bereits registriert für Schritt 10.

## Verifikationsnachweise

| AK | Unabhängiger Befund |
|---|---|
| 1.1 | Lokal erfüllt. `dotnet test` selbst ausgeführt: 18/18 bestanden. Health-/Start-/SQLite-Verhalten ist durch lokale und installierte CI-Instanz belegt. |
| 1.2 | Lokal erfüllt. Netzunabhängige Tests und Konventions-/Hygieneabsicherung vorhanden; CI und lokale Ausführung grün. |
| 1.3 | Erfüllt in der CI-Ausführung. PR #3 zeigte die vier Pflichtchecks grün; Probe-PR #4 mit absichtlichem Fehler zeigte reale rote `pr-build-test`- und `pr-static-quality`-Checks. Cleanup des Probebranches wurde geprüft. |
| 1.4 | Lokal erfüllt. CI-Artifacts für `win-x64` und `linux-x64` wurden heruntergeladen/geprüft; beide Pakete enthalten vollständige `release-metadata.json`; Windows-Paket wurde real installiert/gestartet, Linux-Paket im CI-Smoke ausgeführt. |
| 1.5 | Lokal erfüllt. Hooks wurden in einem temporären Clone mit `core.hooksPath=githooks` ausprobiert; Commit auf geschütztem Branch und simulierter Push wurden mit Exitcode 1 blockiert. Dokumentation vorhanden. |
| 1.6 | Lokal erfüllt. Eigener Diff-/Inhaltsscan fand keine Tokens, Zugangsdaten, lokalen Pfade, Hostnamen oder Testinstanzdetails außerhalb der Scan-Definitionen. |
| 1.7 | Teilweise/lokal erfüllt, extern unbewiesen. Anleitung und Workflows sind vorhanden; saubere Testinstanz-Endverifikation und IIS-Teilaspekt bleiben offen. |
| 1.8 | Nicht erfüllt. Die Definition unterscheidet `staging`/Pre-Release und `main`/Stable zwar, aber der Workflow ist wegen fehlendem Lockfile nicht ausführbar; reale Pre-Release-Verifikation steht aus und ist nicht registriert. |
| 1.9 | Teilweise erfüllt/unbewiesen. Kontexte existieren und laufen im PR; Merge-Sperre bei fehlenden/roten Kontexten ist nicht nachgewiesen, da erforderliche Statuschecks laut Inventur nicht konfiguriert sind und der Owner-Restpunkt fehlt. |
| 1.10 | Erfüllt. `global.json` pinnt SDK `11.0.101` ohne Roll-forward, TargetFramework ist `net10.0`, Workflows pinnen Node `24.15.0`; frischer Build/Test wurde lokal ausgeführt. |
| 1.11 | Erfüllt. Standardbindung Loopback `127.0.0.1`/`::1` auf Port 5080, LAN-Warnhinweis implementiert und getestet; CI-Smoke zeigte nur Loopback-Listener. |
| 1.12 | Teilweise erfüllt/unbekannt. Erster Implementierungs-/PR-Verlauf und Draft-PR gegen `staging` sind plausibel nachgewiesen; GitHub-Project-Synchronisation ist nicht verifizierbar. Keine lokalen Infrastrukturinhalte gefunden. |
| 1.13 | Erfüllt mit Hinweis. CI erzeugte versionierte Windows-/Linux-Artifacts und Manifest-Kandidat; Metadaten und Installskript wurden extern aus dem Artifact geprüft. Die „Schema-Prüfung" ist jedoch Generatorvalidierung, keine echte JSON-Schema-Auswertung. |
| 1.14 | Teilweise erfüllt, extern ausstehend. Installation und Update erfolgten real aus CI-Artifact über das dokumentierte Skript; kein ad-hoc `dotnet publish` verwendet. Elevated IIS-Pool-Deployment bleibt offen. |
| 1.15 | Lokal erfüllt. Installations-/Dienstbetrieb-Matrix deckt die geforderten Spalten und Windows/Linux-Betriebsformen ab. |
| 1.16 | Nicht vollständig erfüllt. Matrix existiert redigiert und einige fehlende Fähigkeiten sind registriert; Browsernachweis und Kalenderlaufzeit sind jedoch falsch beziehungsweise unzureichend geführt. |
| 1.17 | Lokal erfüllt, extern ausstehend. Profilzuordnung und Nachweisverteilung sind dokumentiert; echte Endnachweise für W/L bleiben aus. |
| 1.18 | Nicht erfüllt. Lokale Generator-/Negativtests laufen (18/18 Node-Tests gesamt), aber die vorgeschriebene Vorabverifikation gegen `msTools.Updater` fehlt, das Format ist gegen die Referenz zweifelhaft, und die reale Veröffentlichung scheitert bereits am fehlenden npm-Lockfile. |

Zusätzlich selbst ausgeführte Prüfungen:

- `dotnet test Fondslupe.slnx`: 18/18 erfolgreich.
- `node --test scripts/generate-update-manifest.test.mjs scripts/validate-release-metadata.test.mjs scripts/resolve-release-version.test.mjs`: 18/18 erfolgreich.
- `npm ci --dry-run`: scheitert, weil kein Lockfile vorhanden ist.
- `git ls-remote --heads origin probe/ci-failure-injection` und Branch-API: Probebranch remote nicht mehr vorhanden.
- Branch-/PR-Abfragen über GitHub-API: PR-Checks und Draft-Status sichtbar; Project #6 nicht verifizierbar.
- Vergleich mit lokaler `msTools.Updater`-Paketdokumentation und FinanceManager-Referenzimplementierung: abweichendes Manifestschema festgestellt.

## Hinweise

- Es wurden keine Produkt-, Workflow- oder Lifecycle-Dateien korrigiert; diese Abnahme ist bewusst nicht autoritativ reparierend.
- Die positive technische Substanz des Grundgerüsts wird durch das Ergebnis nicht bestritten. Insbesondere die reale Fehlerinjektion, die CI-Artifact-Installation und der gefundene/behobene Installer-StrictMode-Defekt sind gute Verifikationsnachweise.
- Die Korrekturreihenfolge sollte sein: npm-Lockfile/Release-Ausführbarkeit, `msTools.Updater`-Vertrag verbindlich verifizieren und Manifest/Schema angleichen, fehlende Pending-Verification-Einträge ergänzen, falsche Fähigkeiten- und Testzählerangaben korrigieren, danach die offenen externen Nachweise einholen.
