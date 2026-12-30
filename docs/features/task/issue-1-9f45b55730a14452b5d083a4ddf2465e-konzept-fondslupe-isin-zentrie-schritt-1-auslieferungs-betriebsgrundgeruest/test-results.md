# test-results.md — Schritt 1: Auslieferungs- und Betriebsgrundgerüst

Stand: 2026-12-30, Schritt-Branch, Commit ede5453 + Installationskript-Fix (nachfolgend).

## Automatisierte Testzähler

| Suite | Ergebnis | Ort |
|---|---|---|
| .NET-Tests (xunit) | **18/18 grün** | `dotnet test` lokal; identisch in CI `pr-build-test` |
| Node-Skript-Tests (Manifest/Metadaten/Version) | **13/13 grün** | `node --test` lokal + CI |
| CI Pflichtchecks PR #3 (Run 52646513138) | **4/4 grün**: pr-static-quality, pr-build-test, pr-security-scan, pr-package-smoke | GitHub Actions |

## E2E-Ausführung lokal (Entwicklungsmaschine)

- App startet; `/health` liefert `status: ok`, version, commitSha, `database: ok`, utcNow (JSON).
- SQLite-Datei im konfigurierten Datenverzeichnis (nicht im Installationsverzeichnis); Migrationen `0001-operational-baseline` in `schema_migrations`, Tabelle `operational_meta` vorhanden.
- Loopback-Bindung belegt: ausschließlich `127.0.0.1:5080` und `[::1]:5080` listenend (netstat), keine LAN-Adresse.
- Wiederanlauf nach Kill: erfolgreich (UP2-Nachweis).
- Non-Loopback-Bindung: sichtbare Warnung im Log getestet.

## Installation/Update aus CI-Artifact (AC 1.13/1.14 — Entwicklungsverifikation)

Artifact `fondslupe-packages-52646513138-0.0.0-ci.52646513138-034c1ac8` aus CI-Run 52646513138 heruntergeladen (win-x64- und linux-x64-ZIP + `update-manifest.candidate.json`).

**Erstinstallation** mit `scripts/install/Install-Fondslupe.ps1`:
- Paketvalidierung bestanden: `release-metadata.json` vollständig (version, commitSha, channel `development`, win-x64).
- Dateiablage, `appsettings.Production.json` mit Datenverzeichnis geschrieben.
- Smoke-Test `/health`: **bestanden** (status ok, CI-Versionskennung).
- Datenbank liegt im Datenverzeichnis, **nicht** im Installationsverzeichnis — belegt.
- Installierte Instanz bindet ausschließlich Loopback — belegt (netstat).

**Update-Pfad** (zweite Installation über bestehende):
- Datenbank-Backup-Verzeichnis `backup-<zeitstempel>` wird angelegt und enthält die DB — belegt.
- Vorherige Installation wird beiseite verschoben, neue abgelegt, Smoke-Test bestanden, Erfolgsmeldung.
- Erster Update-Versuch scheiterte an Dateisperre, weil die Prüfungsumgebung die App zu früh selbst startete (Harness-Race, kein Produktfehler); Wiederholung ohne Race: erfolgreich.

## Befund: IIS-Pool-Integration (AC 1.14, Teilaspekt)

Der Betreiber-IIS auf der Testinstanz antwortet vor dem ersten Deployment erwartungsgemäß mit HTTP 403 („Verzeichnis leer", dokumentierter Ausgangszustand). Die Pool-Steuerung (Stopp/Start über WebAdministration) erfordert erhöhte Rechte; die Entwicklungssitzung ist nicht elevated, Windows-`sudo` ist auf dem System deaktiviert, und der physische Pfad der Site ist ohne IIS-Konfigurationslesezugriff nicht bestimmbar. Die Installationsskript-Pflege der Pool-Schritte ist implementiert und dokumentiert, konnte aber **nicht real gegen den IIS-Pool ausgeführt** werden. Alle anderen Installationsschritte sind real ausgeführt und bestanden. **Externe Muss-Voraussetzung:** einmalige elevated Ausführung bzw. Betreiberfreigabe — verbleibt offen und wird ehrlich als ausstehend deklariert (kein Ersatznachweis behauptet).

## Gefundener und behobener Defekt (Lifecycle-Wirkung)

`Install-Fondslupe.ps1` warf unter `Set-StrictMode` bei leerem/neuem Datenverzeichnis `PropertyNotFoundStrict` (`$null.Count`). Erstinstallation wäre in realen Erstinstallationen daran gescheitert. Fix: Array-Erzwingung `@(Get-ChildItem …)`. Nach Fix: Erstinstallation und Update beide erfolgreich. Der Defekt wäre ohne reale Ausführung nicht gefunden worden — Beleg für die Verifikationspflicht.

## Kontrollierte Fehlerinjektionen

1. **CI-Fehlerinjektion (AC 1.3 / Kettenglied I2):** Probebranch `probe/ci-failure-injection` mit absichtlich rotem Test, Draft-PR #4. Ergebnis: `pr-build-test` **fail** (27 s), zusätzlich `pr-static-quality` fail — die Pipeline blockiert fehlerhafte Änderungen nachweislich. PR #4 geschlossen, Probebranch remote und lokal gelöscht. (Nebenbefund: Zwischenzeitlich landete der Injektions-Commit versehentlich lokal auf dem Schritt-Branch statt dem Probebranch — durch sofortiges `git reset` und force-push des Probebranches korrigiert; der Schritt-Branch trägt die Injektion zu keinem Zeitpunkt remote.)
2. **Manifest-Schema-Fehlerinjektion (AC 1.18):** Node-Tests der Skripte enthalten Negativfälle (fehlende/inkonsistente Pflichtfelder müssen scheitern) — 13/13 grün, d. h. die Validierung erkennt Defekte.

## Unbewiesen / kaputt / unbekannt

- **Unbewiesen (extern ausstehend):** IIS-Pool-Stopp/Start und Site-Deployment unter realer IIS-Konfiguration (s. Befund oben); Linux-systemd-Endverifikation Profil L (Zielinstallation noch nicht aufgebaut — in `docs/installation/test-instance-capabilities.md` registriert); prozessbezogene Egress-Beobachtung (vor erstem Adapter-Schritt fällig); Kontroll-Webhook-Empfänger (Schritt 10).
- **Kaputt:** nichts bekannt.
- **Unbekannt:** Verhalten der IIS-In-Process-Hosting-Aktivierung beim allerersten Request nach Pool-Start (wird bei der offenen externen Verifikation mitgeprüft).

## Snapshots (Auszüge)

`/health` der installierten CI-Instanz:
```json
{"status":"ok","version":"0.0.0-ci.52646513138-034c1ac8","commitSha":"034c1ac8bf0a39fbdfe5800e672b0442c20fe483","database":"ok","utcNow":"2026-12-30T00:36:29Z"}
```
Installer-Ausgabe Update-Lauf: „Database backup written …", „Previous installation moved aside.", „Smoke test passed …", „successfully installed/updated."
