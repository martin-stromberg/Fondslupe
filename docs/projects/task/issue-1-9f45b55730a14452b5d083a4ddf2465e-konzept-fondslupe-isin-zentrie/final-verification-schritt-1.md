# Fokussierte Finalverifikation – Entwicklungsschritt 1

## Verifikationsumfang und -basis

Geprüft wurde am 2026-12-30 UTC der Schritt-Branch `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-1-auslieferungs-betriebsgrundgeruest` am HEAD `30c1130f86fae8855fee736b482602818e034b76`. Grundlage war der im dritten Abnahmedurchlauf als substanziell grün verifizierte Stand `590aaba` zuzüglich der autorisierten Korrekturcommits `231f8c9`, `b7d195a`, `4de275e`, `0b4cff2`, `c67360d` und `30c1130` sowie des vorherigen Abnahmeberichts `acceptance-schritt-1.md`.

Dies war kein vierter vollständiger Abnahmedurchlauf. Ich habe ausschließlich die autorisierten Korrekturen und ihre unmittelbare Konsistenzwirkung geprüft. Ich habe nichts committet, gepusht, gemergt oder Produkt-/Prozessdateien verändert; einzige Schreibdatei im Repository ist diese Verifikationsdatei. Vor dem Schreiben dieser Datei ergab `git status --porcelain=v1 | wc -l` den Wert `0`.

## Ergebnisse je Prüfpunkt

### 1. A1 — Branch-Protection-Konsistenz

**Befund: nicht vollständig bestätigt.**

Selbst ausgeführt:

```text
TOKEN=$(gh auth token --user martin-stromberg); GH_TOKEN=$TOKEN gh api repos/martin-stromberg/Fondslupe/branches/staging/protection
```

Die API-Antwort enthält `required_status_checks.contexts` exakt in dieser Reihenfolge:

- `pr-static-quality`
- `pr-build-test`
- `pr-security-scan`
- `pr-package-smoke`

Dieselben vier Kontexte stehen auch in `required_status_checks.checks`; zusätzlich gilt `enforce_admins.enabled: true` und `required_status_checks.strict: false`.

Die früher beanstandeten Stellen sind korrigiert: `docs/features/task/.../review.md:23` und `review.md:47` beschreiben die `staging`-Protection jetzt als per API verifiziert; `docs/features/task/.../test-results.md:71` sagt ausdrücklich, dass sie nicht mehr unbewiesen ist; `docs/projects/task/.../pending-verification.md:6` führt sie mit Status `erfüllt` und begründet die spätere `main`-Härtung als Schritt-19-Thema.

Ich habe zusätzlich mit `grep -RInEi "branch[- ]protection|erforderliche statuschecks|wirksame .*statuschecks" docs/features/task docs/projects/task` nach Restdeklarationen gesucht und die Treffer einzeln eingeordnet. Historische Abnahmen (`acceptance-schritt-1*.md`), historische Plan-Checks und die projektinitiale Bestandsaufnahme sind als historische Artefakte verstehbar; `project-plan.md:120` ist ausdrücklich auf den „Planungsstand“ datiert, `project-plan.md:431` ist im selben Planungskontext als ursprüngliche AK-Formulierung und nicht als aktuelle Statusdeklaration lesbar, und `project-plan.md:1239` betrifft die spätere Endhärtung beziehungsweise eine nur konditionale Owner-Voraussetzung.

Verblieben ist jedoch eine aktive, undatierte und nicht amendierte widersprüchliche Reststelle: `docs/features/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-1-auslieferungs-betriebsgrundgeruest/plan.md:58` führt unter **„Externe Restnachweise (nicht als erfüllt behaupten)“** weiterhin „wirksame Branch-Protection“ auf. Dieselbe Datei wurde in der Korrektur bereits an anderer Stelle amendiert (`plan.md:44`); die Zeile ist daher nicht als zwingend unveränderte Planhistorie eindeutig erkennbar. Sie widerspricht dem jetzt verifizierten und als erfüllt registrierten Schutzstand.

### 2. A2 — `update.json`-Vertrag

**Befund: bestätigt.**

Ich habe den geforderten repoweiten Check selbst ausgeführt:

```text
grep -RIn "update-manifest\.json" --exclude-dir=.git .
```

Er lieferte 19 inhaltliche Treffer. `git ls-files | grep 'update-manifest'` zeigt zusätzlich nur die historisch so benannten Tooling-Dateien `scripts/generate-update-manifest.mjs`, `scripts/generate-update-manifest.test.mjs`, `scripts/update-manifest.schema.json` und `scripts/validate-update-manifest-schema.mjs`; diese Dateinamen sind zulässig. Die aktiven Workflows und Skripte verwenden inhaltlich `update.json`, unter anderem `scripts/generate-update-manifest.mjs:10,17`, `.github/workflows/pr-ci.yml:181-201`, `.github/workflows/staging-ci.yml:149-162` und `.github/workflows/release.yml:85-110`.

Stichprobenartig einzeln gelesen und als datierte Korrekturen/erlaubte Historie eingeordnet:

1. `docs/features/task/.../inventory.md:43` — beginnt mit **„Nachträgliche Berichtigung 2026-12-30“** und erklärt den Altvertrag als überholte Planungsannahme.
2. `docs/features/task/.../plan.md:44` — beschreibt den Generator zuerst verbindlich als Generator für `update.json`; die Nennung von `update-manifest.json` steht nur innerhalb der datierten nachträglichen Berichtigung.
3. `docs/features/task/.../requirement.md:17` — enthält den alten Anforderungswortlaut und unmittelbar dieselbe datierte nachträgliche Berichtigung auf `update.json`.
4. `docs/projects/task/.../project-plan.md:281` — enthält im I4-Register den alten Ausgangswortlaut plus ausdrückliches **„Amendment 2026-12-30“** mit dem verifizierten `update.json`-Vertrag.
5. `docs/projects/task/.../chain-evidence.md:72` — nennt operativ `update.json` und enthält in Klammern das datierte Amendment einschließlich der Erklärung, dass `update-manifest.json` die ursprünglich angenommene, nun präzisierte Form war.

Weiterhin einzeln geprüft: `project-plan.md:400`, `project-plan.md:440`, `project-plan.md:461`, `project-plan.md:483` und `project-plan.md:1232` tragen ebenfalls erkennbare, datierte **„Amendment 2026-12-30“**-Klarstellungen. Die Treffer in `acceptance-schritt-1*.md`, `project-plan-check.*.md` und `blocked.md` sind historische Abnahme-/Prüf- beziehungsweise Blockadenartefakte; `test-results.md:72` beschreibt den alten Vertrag ausdrücklich als nachträglich erkannten und inzwischen behobenen Defekt.

Zum Append-only-Punkt: `git diff 590aaba...HEAD -- docs/projects/task/.../chain-evidence.md` zeigt ausschließlich die Änderung der Matrixzeile I4 an Zeile 72. Der separate Abschnitt **„Nachweis-Einträge (append-only)“** ab `chain-evidence.md:92` wurde nicht verändert; historische Nachweis-Einträge wurden daher nicht umgeschrieben.

### 3. B1 — Guard-Test

**Befund: bestätigt.**

`tests/Fondslupe.Tests/Conventions/NetworkUsageGuardTests.cs` ist repariert: Die Hilfsmethode `EnumerateCSharpSources` kombiniert in den Zeilen 33-43 das Repository-Root mit den übergebenen relativen Verzeichnissen; der Endpoint-Test ruft in Zeile 91 jetzt `EnumerateCSharpSources(root, "tests")` auf. Es entsteht damit kein doppeltes `tests/src`/`tests/tests` mehr.

Anti-Vakuum-Assertions sind vorhanden: Zeile 92 verlangt mindestens eine gefundene Testdatei; die Zeilen 93-95 verlangen zusätzlich, dass der Scan die Datei `NetworkUsageGuardTests.cs` selbst enthält.

Selbst ausgeführt:

```text
dotnet test Fondslupe.slnx --configuration Release
```

Exaktes Ergebnis: **18 erfolgreich, 0 fehlgeschlagen, 0 übersprungen, 18 gesamt**.

### 4. B2 — Hook-Modi

**Befund: bestätigt.**

Selbst ausgeführt: `git ls-files -s githooks/`.

Ergebnis: Die ausführbaren Hook-/Skriptdateien `csproj-xmldoc-check.py`, `enum-coverage-check.py`, `install-hooks.sh`, `no-notimplemented-check.py`, `pre-commit`, `pre-push`, `razor-l10n-check.py`, `razor-usage-check.py` und `translation-check.py` stehen im Index auf `100755`. `README.md` und `install-hooks.cmd` stehen zutreffend auf `100644`.

Die ersten Zeilen wurden ebenfalls geprüft: Die Python-Dateien haben `#!/usr/bin/env python3`, `install-hooks.sh` hat `#!/bin/sh`, `pre-commit` und `pre-push` haben `#!/usr/bin/env sh`.

### 5. B3 — Installer-Meldungen

**Befund: für die zentralen Paket-/Eingabe-/Smoke-Fehlerfälle bestätigt.**

`scripts/install/Install-Fondslupe.ps1` zentralisiert die dreiteilige Meldung in `Get-FondslupeFailureMessage` (Zeilen 69-77): erster Teil `Fondslupe installation failed - <Schritt>`, danach `Cause:` und `Next action:`. Der scriptweite `trap` in den Zeilen 64-67 gibt genau diese strukturierte Meldung einmal aus und beendet mit Exitcode 1.

Die zentralen validierbaren Fehlerfälle verwenden diese Struktur: fehlender Paketpfad (Zeilen 176-184), nicht extrahierbares ZIP (191-199), fehlende `release-metadata.json` (109-115), ungültiges JSON (117-125), fehlende/leere Pflichtfelder (127-136), falsche Runtime (139-144), fehlende `Fondslupe.Web.exe` (146-151), nicht schreibbares Datenverzeichnis (204-218) und fehlgeschlagener Smoke inklusive Rückkehrlogik (260-282).

Ich habe die Negativfälle zusätzlich mit temporären ZIPs außerhalb des Repositories selbst ausgeführt:

- ZIP ohne `release-metadata.json`: Exitcode `1`; Ausgabe begann mit `Fondslupe installation failed - package validation`, gefolgt von `Cause: release-metadata.json is missing...` und `Next action: Do not install a plain 'dotnet publish' copy...`.
- ZIP mit syntaktisch ungültiger `release-metadata.json`: Exitcode `1`; Ausgabe begann mit `Fondslupe installation failed - package metadata validation`, gefolgt von `Cause: release-metadata.json is not valid JSON...` und einer konkreten `Next action:`.

Die behaupteten Negativverifikationen sind am Code plausibel: Die Paketvalidierung erfolgt in Zeile 201 vor allen IIS-Pooloperationen (Zeilen 236/241) und vor dem Austausch der Installation; für diese Negativfälle sind daher weder elevated Rechte noch eine vorhandene IIS-Konfiguration erforderlich.

Einschränkung ohne eigenständige formale Zusatzabweichung in dieser fokussierten Prüfung: Nicht jeder denkbare spätere IIS-/Dateisystemausnahmefall ist in dieselbe dreiteilige Struktur eingeschlossen; `Stop-FondslupePool` ergänzt jedoch zumindest eine handlungsleitende Warnung (Zeilen 90-93), und die ursprünglich beanstandeten validierungsbezogenen StrictMode-/Exception-Dumps sind für die geprüften zentralen Negativfälle beseitigt.

### 6. B4 — npm

**Befund: bestätigt.**

Selbst ausgeführt:

```text
npm audit
```

Exaktes Endergebnis: **26 vulnerabilities (22 moderate, 4 high)**; critical wurde nicht gemeldet. Der Exitcode war `1`, weil weiterhin Befunde existieren.

Selbst ausgeführt:

```text
npm audit --omit=dev
```

Exaktes Ergebnis: **found 0 vulnerabilities**, Exitcode `0`.

Der Restbefund ist in `docs/installation/installation.md:105-125` dokumentiert und begründet: Die vollständige Tooling-Kette ist eine Entwicklungs-/CI-Abhängigkeit; die verbleibenden Befunde liegen überwiegend in der durch `semantic-release`/`@semantic-release/npm` eingebundenen gebündelten npm-Laufzeit. Die Dokumentation benennt ausdrücklich, dass eine audit-seitige Gesamtbehebung `--force` beziehungsweise einen breaking Major-Wechsel des semantic-release-Zielstands erfordern würde und deshalb bewusst nicht erzwungen wird.

Zum Versionsalter selbst ausgeführt: `npm view ajv@8.18.0 time version --json` beziehungsweise `npm view ajv time --json`. `ajv@8.18.0` wurde am **2026-02-14T15:41:17.656Z** veröffentlicht und ist damit am Prüfdatum 2026-12-30 deutlich älter als sieben Tage. Die installierte/pinnte Version steht in `package.json` und `package-lock.json` auf `8.18.0`.

### 7. Regression/CI und Diff-Menge

**Befund: bestätigt.**

Selbst ausgeführt:

```text
gh pr checks 3 --repo martin-stromberg/Fondslupe
```

Am aktuellen Head `30c1130f86fae8855fee736b482602818e034b76` sind alle sieben Checks erfolgreich: `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke-linux`, `pr-package-smoke-windows` und `pr-package-smoke`. Die vier Pflichtchecks `pr-static-quality`, `pr-build-test`, `pr-security-scan` und `pr-package-smoke` sind damit grün. `gh pr view 3 --json ...` bestätigte denselben Head, Draft-Status und `mergeStateStatus: CLEAN`; alle sieben `statusCheckRollup`-Einträge waren `COMPLETED/SUCCESS`.

Selbst ausgeführt:

```text
git diff 590aaba...HEAD --stat
git diff --name-only 590aaba...HEAD
```

Der Diff umfasst 24 Dateien beziehungsweise dateiartige Mode-Änderungen. Er enthält Lifecycle-/Projektdokumentation, `docs/installation/installation.md`, die Abnahme-/Blockaden-/Schrittdateien, `package.json`/`package-lock.json`, den Installer `scripts/install/Install-Fondslupe.ps1`, den Guard-Test `tests/Fondslupe.Tests/Conventions/NetworkUsageGuardTests.cs` sowie ausschließlich Mode-Änderungen unter `githooks/`. Es gibt keine Änderung unter `src/` und keine Workflow- oder sonstige Produktcode-Drift außerhalb der autorisierten Korrekturen.

### 8. Keine neuen Inkonsistenzen

**Befund: hinsichtlich des Manifestvertrags bestätigt; hinsichtlich Branch-Protection nicht bestätigt.**

Für den Manifestvertrag habe ich die repoweiten `update-manifest.json`-Treffer gegen den aktiven Code-/Workflow-Vertrag `update.json` verglichen. Es gibt keinen aktiven unqualifizierten Folgeverweis mehr: Die verbleibenden aktiven Alt-Nennungen sind jeweils unmittelbar als datiertes Amendment/nachträgliche Berichtigung oder als historische Fehlerbeschreibung erkennbar; Tooling-Dateinamen und historische Prüfartefakte sind zulässig. Dadurch entsteht kein neuer unvermittelter Parallelvertrag.

Die Amendments haben jedoch die oben unter Punkt 1 genannte Branch-Protection-Restinkonsistenz in `docs/features/task/.../plan.md:58` nicht beseitigt. Weitere neue Widersprüche außerhalb dieses Befunds habe ich nicht gefunden.

## Ergebnis

**Status:** Restabweichungen gefunden

Die technischen und vertragsbezogenen Korrekturen A2, B1, B2, B3 (für die zentralen validierungsbezogenen Negativfälle), B4 sowie die CI-/Diff-Regression sind bestätigt. Die fokussierte Verifikation ist dennoch nicht vollständig positiv, weil die Branch-Protection-Evidenz in einem aktiven Lifecycle-Artefakt weiterhin widersprüchlich ist.

## Restabweichungen

1. **A1-Rest — veraltete Branch-Protection-Deklaration im aktiven Umsetzungsplan.** `docs/features/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-1-auslieferungs-betriebsgrundgeruest/plan.md:58` führt „wirksame Branch-Protection“ weiterhin unter „Externe Restnachweise (nicht als erfüllt behaupten)“. Das widerspricht dem selbst per API verifizierten Schutz (`staging` mit den vier Pflichtkontexten, `enforce_admins: true`, `strict: false`) sowie `review.md:47`, `test-results.md:71` und `pending-verification.md:6`. Die Zeile ist nicht als alleinstehende Planungszeit-Formulierung markiert und wurde durch die Korrektur nicht amendiert.
