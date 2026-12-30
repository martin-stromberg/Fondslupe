# Installation und Betrieb — Fondslupe

Diese Anleitung beschreibt die einzige unterstützte Art, Fondslupe zu installieren oder
zu aktualisieren — identisch für Entwicklungs-CI-Artifacts und für GitHub-Release-Assets.
Sie enthält absichtlich keine lokalen Pfade, Hostnamen, Zugänge oder Testinstanzdetails;
alle Verzeichnisse sind Platzhalter, die der Betreiber festlegt.

## Grundsätze

1. **Nur versionierte Pakete.** Installation und Update erfolgen ausschließlich aus einem
   versionierten ZIP-Paket (`Fondslupe-v<version>-<rid>.zip`) mit vollständiger
   paketinterner `release-metadata.json`. Ad-hoc erzeugte `dotnet publish`-Kopien,
   IDE-Ausgabeverzeichnisse oder manuell kopierte Dateibestände sind **kein** Deployment
   und werden vom Installations-/Update-Skript abgelehnt (fehlende Metadaten).
2. **Ein Skriptweg.** Windows und Linux verwenden dasselbe Paketlayout, dieselbe
   Metadatenbasis, dieselbe Migrations- und Smoke-Test-Logik und dieselbe
   Dienst-/Host-Abstraktion; das Skript liegt jedem Paket unter `install/` bei.
3. **Datenhoheit.** Datenbank, Backups, Update-Arbeitsbereiche und Logs liegen in
   betreiberseitig konfigurierten, vom Installationsverzeichnis getrennten beschreibbaren
   Bereichen. Kein Pfad ist fest einprogrammiert. Die Snapshot-Historie (spätere Schritte)
   ist der einzige nicht reproduzierbare Datenbestand — das Skript sichert die Datenbank
   vor jedem Pakettausch und löscht niemals Datenbereiche.
4. **Unprivilegierter Betrieb.** Einmalige installationsseitige Rechte zum Anlegen von
   Dienst/Timer dürfen erforderlich sein; die Anwendung selbst läuft unprivilegiert und
   besitzt keine Admin-only-Voraussetzung im Anwendungscode.
5. **Loopback-Standard.** Die Anwendung bindet standardmäßig ausschließlich Loopback
   (`127.0.0.1` und `::1`, Port 5080). TLS terminiert ein Reverse Proxy bzw. IIS davor.
   Eine LAN-/Wildcard-Bindung ist ausschließlich über die ausdrückliche Konfiguration
   `Fondslupe:BindAddresses` möglich und erzeugt einen sichtbaren Warnhinweis im
   Betriebslog (siehe Abschnitt „Bewusste LAN-Bindung").

## Paketformat und Metadatenvertrag

Jedes Paket (Windows und Linux) enthält:

- die self-contained Anwendung inklusive .NET-10-Laufzeit (Zielsystem braucht kein SDK),
- `release-metadata.json` mit den Pflichtfeldern `schemaVersion`, `productName`,
  `version`, `commitSha`, `buildUtc` (ISO-8601, UTC), `runtimeIdentifier`
  (`win-x64`/`linux-x64`), `packageFormat` (`zip`), `updateChannel`
  (`development`/`prerelease`/`stable`),
- `install/Install-Fondslupe.ps1` und `install/install-fondslupe.sh`.

Bei einer Veröffentlichung liegt zusätzlich `update-manifest.json` als eigenes
Release-Asset vor (msTools.Updater-kompatibel; Felder: `schemaVersion`, `productName`,
`version`, `channel`, `prerelease`, `publishedAtUtc`, `assets[]` mit
`runtimeIdentifier`, `assetName`, `assetUrl`, `sha256`, `sizeBytes`). Die exakte
Feldstruktur ist in `scripts/generate-update-manifest.mjs` implementiert und durch
`scripts/update-manifest.schema.json` sowie die Node-Tests festgeschrieben; sie wird vor
der msTools.Updater-Integration (Schritt 2) gegen die verwendete Updater-Version
verifiziert.

## Installations-/Dienstbetrieb-Matrix

| Betriebsform | Artefaktform | Start/Neustart | Daten-/Logschreibpfade abstrakt | Update-/Rückkehrweg | Watchdog-Mechanismus | Reverse-Proxy/Loopback-Härtung | Smoke-Tests |
|---|---|---|---|---|---|---|---|
| Windows/IIS | Self-contained `win-x64`-ZIP mit Paketmetadaten, Installations-/Update-Skript (`install/Install-Fondslupe.ps1`), betrieben über das ASP.NET Core Module (ANCM, in-process) hinter einer IIS-Site | Kontrollierter Stop/Start des zugeordneten Anwendungspools über die Host-Abstraktion des Skripts (kein pauschaler w3wp-Eingriff); das Skript stoppt vor dem Pakettausch und startet danach | Betreiberseitig konfigurierte, vom Installationsverzeichnis getrennte beschreibbare Bereiche für Datenbank, Backups, Update-Arbeitsverzeichnisse und Logs; wirksam über `Fondslupe:DataDirectory` (wird vom Skript in `appsettings.Production.json` persistiert) | Update stoppt kontrolliert, sichert Datenbank/Konfiguration, ersetzt das Paket, migriert implizit beim Start, prüft `/health`; bei Fehlschlag dokumentierte automatische Rückkehr auf das zuletzt funktionierende Paket mit dem zuvor geprüften Backup | Geplanter Windows-Task (Aufgabenplanung) außerhalb des Anwendungsprozesses, unprivilegiert; prüft periodisch `GET <loopback-oder-https-url>/health` und meldet das Ergebnis an den betreiberseitigen Kontroll-Webhook; Vorlage und Einrichtung: Abschnitt „Watchdog" | Standardmäßig Loopback bzw. nur ausdrücklich dokumentierte private Bindung; IIS/Reverse-Proxy terminiert TLS und leitet an die interne Bindung weiter; keine ungewollte Wildcard-Exposition (die Anwendung bindet ohne ausdrückliche Konfiguration nie an `0.0.0.0`/`::`) | `/health` (Status+Version), Paketversion aus `release-metadata.json`, Datenbankmigration (Migrationstabelle), Probe-Frische ab Schritt 10, Scope-Negativprobe ab Schritt 3, Restart-Nachweis (Stop/Start-Zyklus mit erneuter Health-Prüfung) |
| Linux-Dienstbetrieb | Self-contained `linux-x64`-ZIP mit Paketmetadaten, Installations-/Update-Skript (`install/install-fondslupe.sh`), systemd-Service-Vorlage `docs/installation/fondslupe.service` | Kontrollierter `systemctl stop/start fondslupe` über die Dienstabstraktion des Skripts | Betreiberseitig konfigurierte, service-account-besitzende Bereiche für Datenbank, Backups, Update-Arbeitsverzeichnisse und Logs außerhalb des Paketverzeichnisses; wirksam über `Fondslupe:DataDirectory` | Update stoppt den Dienst kontrolliert, sichert, ersetzt das Paket, migriert beim Start, prüft `/health`; bei Fehlschlag dokumentierte automatische Rückkehr auf das zuletzt funktionierende Paket mit Backup | systemd-Timer außerhalb des Anwendungsprozesses, unprivilegierter Lauf; prüft periodisch `/health` über Loopback/HTTPS und meldet an den Kontroll-Webhook; Vorlage `docs/installation/fondslupe-watchdog.{service,timer}` | Standardmäßig Loopback; optionaler TLS-terminierender Reverse Proxy (nginx/Apache) mit Forwarded-Headers und vertrauenswürdiger Proxy-Konfiguration; keine ungewollte Wildcard-Exposition | dieselben Smoke-Tests wie Windows/IIS |

## Verifikationsprofile

Für die Endverifikation sind zwei abstrakt bezeichnete Profile vorgesehen
(Details in `verification-profiles.md`):

- **Profil W** — Windows-`win-x64`-Artefakt unter Windows/IIS,
- **Profil L** — Linux-`linux-x64`-Artefakt im systemd-Dienstbetrieb.

Beide Profile erhalten frische Installations-, Neustart-, Update-Rückkehr-, Reverse-Proxy/Loopback-,
Watchdog- und Smoke-Nachweise. Die langen Kalendergatter späterer Schritte laufen auf genau einem
vorher benannten Primärprofil; das andere Profil erbringt dieselben Installations- und
Betriebs-Smoke-Nachweise, ohne die Kalenderzeit zu wiederholen.

## Erstinstallation — Windows/IIS (Profil W)

Voraussetzungen: IIS mit installiertem ASP.NET Core Module (ANCM), eine leere Site mit
zugeordnetem Anwendungspool; keine .NET-Laufzeitinstallation erforderlich (self-contained).

1. Paket bereitstellen: entweder das versionierte CI-Artifact des Draft-PR herunterladen
   (Entwicklungsverifikation) oder das Release-Asset eines GitHub-Releases verwenden.
2. Skript ausführen (unprivilegierte Ausführung genügt, solange Site/Pool bereits existieren;
   Pool-Stop/Start kann einmalig erhöhte Rechte erfordern):

   ```powershell
   .\Install-Fondslupe.ps1 `
       -PackagePath <pfad-zum>\Fondslupe-v<version>-win-x64.zip `
       -InstallRoot <installationsverzeichnis> `
       -DataDirectory <datenverzeichnis> `
       -AppPoolName <anwendungspool-name> `
       -HealthUrl http://127.0.0.1:<site-port>/health
   ```

3. Das Skript validiert das Paket, stoppt den Pool, sichert die Datenbank (sofern vorhanden),
   ersetzt die Anwendungsdateien, schreibt `appsettings.Production.json` mit dem
   Datenverzeichnis, startet den Pool und raucht `/health` ein. Bei Fehlschlag kehrt es zum
   vorherigen Paket zurück.
4. Prüfen: `GET <site-url>/health` antwortet mit `status: ok` und der Paketversion.

Hinweis zur IIS-Einordnung: unter ANCM (in-process) bestimmt die IIS-Site die Bindung; die
Kestrel-Loopback-Standardkonfiguration der Anwendung greift dann nicht. Die Härtung entsteht
durch die Site-Bindung (Loopback bzw. reverse-proxy-intern) — niemals eine öffentliche
Wildcard-Bindung ohne TLS-terminierenden Proxy.

## Erstinstallation — Linux/systemd (Profil L)

1. Paket bereitstellen (CI-Artifact oder Release-Asset, `linux-x64`).
2. Service-Konto und Verzeichnisse einmalig anlegen (erhöhte Rechte, einmalig):
   systemd-Unit aus `docs/installation/fondslupe.service` nach `/etc/systemd/system/`
   kopieren und Pfade darin an die betreiberseitigen Verzeichnisse anpassen.
3. Installation/Update unprivilegiert:

   ```bash
   ./install-fondslupe.sh \
       --package Fondslupe-v<version>-linux-x64.zip \
       --install-root <installationsverzeichnis> \
       --data-dir <datenverzeichnis> \
       --unit-name fondslupe \
       --health-url http://127.0.0.1:5080/health
   ```

4. Prüfen: `curl http://127.0.0.1:5080/health` → `status: ok`; `systemctl status fondslupe`.

## Bewusste LAN-Bindung (Ausnahme, niemals Standard)

Die Anwendung bindet ohne Konfiguration ausschließlich Loopback. Eine LAN-Bindung ist
ausschließlich eine dokumentierte Betreiberentscheidung:

1. `Fondslupe:BindAddresses` in `appsettings.Production.json` ausdrücklich setzen
   (z. B. `http://<adresse>:5080`).
2. Der Start erzeugt einen sichtbaren Warnhinweis in Betriebslog und Konsole
   („WARNING: Fondslupe is configured to bind to non-loopback addresses …").
3. Die Entscheidung muss betreiberseitig dokumentiert werden (Zweck, Netzbereich,
   Absicherung). TLS ist weiterhin einem Reverse Proxy vorbehalten.
4. Eine Installationsprüfung kontrolliert Konfiguration und tatsächliche Listener
   (`ss -ltn` bzw. `netstat`) — die CI führt dieselbe Prüfung für das Linux-Artefakt
   automatisiert aus.

## Watchdog

Der Watchdog ist bewusst **kein** Bestandteil des Anwendungsprozesses:

- **Windows:** geplanter Task (Aufgabenplanung), unprivilegiert, führt ein kleines
  Prüfskript aus: `GET <health-url>`; bei Nicht-`ok` oder Timeout Meldung an den
  betreiberseitigen Kontroll-Webhook (fehlerdomänenunabhängiger Empfänger).
- **Linux:** systemd-Timer mit eigener Unit gleicher Logik
  (Vorlagen `fondslupe-watchdog.service`/`.timer` in diesem Verzeichnis).

Intervall-Empfehlung: 5 Minuten, Alarmtoleranz 2 aufeinanderfolgende Fehlschläge.
Der Webhook-Nachweis und die Fehlerdomänenunabhängigkeit werden in Schritt 10
(Betriebsüberwachung) endverifiziert; die hier gelieferten Vorlagen sind die
vorbereitende Betriebsgrundlage.

## Deinstallation/Rückbau

Anwendungspool/Dienst stoppen, Installationsverzeichnis entfernen. Das Datenverzeichnis
enthält die Snapshot-Historie und wird niemals automatisch gelöscht.
