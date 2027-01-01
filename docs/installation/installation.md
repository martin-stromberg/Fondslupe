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

Bei einer Veröffentlichung liegt zusätzlich **`update.json`** als eigenes Release-Asset
vor. Das ist der verbindliche Manifest-Assetname der `msTools.Updater`-GitHub-Quelle
(`AutoUpdateGithubSource.DefaultManifestAssetName`). Die Felder sind exakt:

```json
{
  "version": "1.2.3",
  "releaseNotes": "…",
  "publishedAt": "2026-01-01T00:00:00.000Z",
  "assets": [
    {
      "platform": "windows",
      "runtimeIdentifier": "win-x64",
      "assetName": "Fondslupe-v1.2.3-win-x64.zip",
      "assetUrl": "https://github.com/<owner>/<repo>/releases/download/v1.2.3/Fondslupe-v1.2.3-win-x64.zip",
      "sha256": "<64 kleine hex-zeichen>",
      "sizeBytes": 123
    }
  ]
}
```

Für Linux gilt dasselbe Asset mit `platform: linux` und `runtimeIdentifier: linux-x64`.
`schemaVersion`, `productName`, `channel`, `prerelease` und `publishedAtUtc` gehören
**nicht** zum Updater-Manifest; Schema-Version/Produkt/Kanal bleiben ausschließlich
Bestandteil der paketinternen `release-metadata.json`. Die Prerelease-Eigenschaft
ermittelt die `msTools.Updater`-GitHub-Quelle aus dem GitHub-Release selbst, nicht aus
einem Manifestfeld.

**Verbindliche Versionsentscheidung für Schritt 2:** `msTools.Updater` **0.11.0-rc.8**.
Begründung: Diese Version zielt auf `net10.0` und ist damit zur verbindlichen
Fondslupe-Zielplattform kompatibel; sie war in der FinanceManager-Referenzlinie als
.NET-10-Updater-Version eingeführt und in die Hauptlinie integriert. Die neuere
`1.0.0-rc.1` wurde ebenfalls inspiziert und hat denselben GitHub-Manifestvertrag, zielt
aber auf `net11.0` und ist für das verbindlich auf `net10.0` festgelegte Grundgerüst
nicht verwendbar.

**Durchgeführte Vertragsverifikation (nachträgliche Korrektur, jetzt vor der
Schritt-2-Integration festgeschrieben):** Die NuGet-Paketinhalte von `0.11.0-rc.8` und
`1.0.0-rc.1` wurden direkt inspiziert. README und XML-Dokumentation nennen `update.json`;
die reflektierten Typen enthalten `GithubReleaseManifest` mit `Version`, `ReleaseNotes`,
`PublishedAt`, `Assets` sowie `GithubReleaseAsset` mit `Platform`, `RuntimeIdentifier`,
`AssetName`, `AssetUrl`, `Sha256`, `SizeBytes`. Zusätzlich wurde ein temporärer,
nicht committeter .NET-Prüfstand mit gefälschter GitHub-Releases-Antwort ausgeführt:
`AutoUpdateGithubSource` las genau das oben gezeigte JSON, wählte das Windows-Asset aus
und übernahm Version, ReleaseNotes, PublishedAt, Runtime-Identifier, Dateiname, URL,
SHA-256 und Größe. Die FinanceManager-Referenz erzeugt dasselbe Format. Hinweis für
Schritt 2: Die öffentliche `AutoUpdateLocalFolderSource` des Pakets erwartet bei direkter
lokaler Deserialisierung eine abweichende `packages`-Form mit `fileName`/`uri`; der hier
verbindliche Produktivvertrag ist daher ausdrücklich der **GitHub-Release-Vertrag** der
`AutoUpdateGithubSource`, nicht die interne Offline-Ordnerform.

Der Generator `scripts/generate-update-manifest.mjs` erzeugt diesen Vertrag und bricht
bei fehlenden oder inkonsistenten Pflichtfeldern hart ab. Zusätzlich validiert
`scripts/validate-update-manifest-schema.mjs` das erzeugte Manifest in der CI als echte
JSON-Schema-Prüfung gegen `scripts/update-manifest.schema.json` (AJV, Draft 2020-12,
inklusive `date-time`-Formatprüfung). Die Entwicklungs-CI erzeugt eine schema-geprüfte
Kandidatenform desselben `update.json`-Vertrags; ihre Download-URLs sind Build-Kandidaten
und keine echten Release-Nachweise. In den realen Release-Workflows werden die
Release-Notizen vor der Manifesterzeugung über die GitHub-API ermittelt und als
`releaseNotes` eingebettet.

## Die beiden Pre-Release-Ketten (staging und Projektintegration)

Es existieren zwei automatisierte Pre-Release-Ketten, beide erzeugt durch denselben
Workflow (`.github/workflows/staging-ci.yml`) über dieselbe semantic-release-Konfiguration
(`release.config.js`):

| Quellbranch | Versionsmuster | Zweck |
|---|---|---|
| `staging` | `X.Y.Z-rc.N` | Integrationsverifikation vor der Promotion nach `main` |
| `projekt/fondslupe` | `X.Y.Z-rc-projekt.N` | **Projektkette — diese konsumieren produktive Installationen** |

**Welche Kette Installationen konsumieren:** Produktive Installationen aktualisieren sich
entlang der Projektkette (`rc-projekt`). Die `msTools.Updater`-GitHub-Quelle wertet die
newest-first publizierten Releases aus; entscheidend ist daher die Versionsordnung, die der
Updater (`SemanticVersion.CompareTo`, Version 0.11.0-rc.8) anwendet: Der alphanumerische
Prerelease-Bezeichner `rc-projekt` sortiert ordinal hinter `rc` (Präfixregel), weshalb
`1.0.0-rc-projekt.1` für den Updater **neuer** ist als jedes `1.0.0-rc.N` derselben
Basisversion — bereits die Erstinstallation (`1.0.0-rc.1`) kann also auf die Projektkette
aktualisieren. Umgekehrt ist kein `1.0.0-rc.N` jemals neuer als ein `1.0.0-rc-projekt.M`:
erscheint nach einem Projekt-Release noch ein staging-Pre-Release derselben Basisversion,
verwerfen Installationen auf der Projektkette es als nicht neuer — ein stiller
Kettenwechsel oder Pseudo-Downgrade ist ausgeschlossen. Innerhalb der Projektkette steigen
die Versionen monoton (`rc-projekt.1` < `rc-projekt.2`, numerischer Vergleich auch bei
mehrstelligen Zählern; Basisversionssprünge durch `feat`-Commits wie `1.1.0-rc-projekt.1`
setzen den Zähler zurück, bleiben aber neuer als alle `1.0.0-rc-projekt.N`). Die
Ordnungsinvarianten sind als Node-Tests in `scripts/release-chain-versioning.test.mjs`
gegen einen Spiegel der msTools-Vergleichslogik festgeschrieben.

**Kettenisolation in der Versionsberechnung:** semantic-release ordnet ein Tag nur dann
einer Prerelease-Kette zu, wenn einer seiner punktgetrennten Prerelease-Bezeichner exakt
dem Kettenbezeichner entspricht. `rc-projekt`-Tags enthalten kein Element `rc` (und
`rc`-Tags kein Element `rc-projekt`), daher beeinflussen sich die Zähler der beiden Ketten
gegenseitig nie — auch dann nicht, wenn `projekt/fondslupe` nach `staging` integriert wird
und die Projekt-Tags damit in der staging-Historie erreichbar werden. Die Basisversion
(Major.Minor.Patch) entstammt in beiden Ketten derselben Commitlinie; ein höherer
Projektstand kann die staging-Basis daher nie verfälschen, sondern nur korrekt
vorwegnehmen. Aus demselben Grund musste der Prerelease-Bezeichner ein einzelner
Bezeichner ohne Punkt sein (`rc-projekt`, nicht `rc.projekt`): Ein punktierter Bezeichner
würde beim Array-Elementvergleich nie matchen und der Kettenzähler könnte nicht
inkrementieren.

**Pushes ohne release-würdige Commits:** Enthält ein Push seit dem letzten Tag nur
`docs`/`chore`/`refactor`/`test`/`ci`/`plan`-Commits, erzeugt semantic-release kein
Release. Der Workflow erkennt dies anhand des erfolgreichen Dry-Runs ohne aufgelöste
Version und überspringt Paketierung und Veröffentlichung dann kontrolliert erfolgreich
statt die Pipeline scheitern zu lassen (Integrationsbranches erhalten routinemäßig
solche Pushes). Scheitert der Dry-Run selbst (Git-/Authentifizierungs-/Konfigurationsfehler),
schlägt der Workflow weiterhin hart fehl.

**Basisversion vor dem ersten Stable-Release:** Vor dem ersten stabilen `main`-Release
existiert kein stabiles Basis-Tag. Das allererste Projekt-Release entsteht deshalb als
`1.0.0-rc-projekt.1` unabhängig von der Commit-Historie; ab dann inkrementiert die Kette
selbsttragend. Das ist in dieser Phase exakt: semver-Incremente auf einer
`X.0.0`-Prerelease-Basis verwerfen nur den Prerelease-Anhang ohne die Basis
weiterzuzählen, weshalb beide Ketten vor dem ersten Stable-Release ohnehin bei
Basisversion `1.0.0` verbleiben (gleiches Verhalten wie die bestehende staging-Kette).
Nach dem ersten stabilen Release verankert das Stable-Tag beide Ketten automatisch auf
der jeweils korrekten Basisversion. Verifiziert durch echte semantic-release-Dry-Runs
gegen die Projekt-Historie: Erstrelease `1.0.0-rc-projekt.1`, Folgerelease nach `fix`-
Commit `1.0.0-rc-projekt.2`, staging-Auflösung mit erreichbarem Projekt-Tag in der
Historie unverändert `1.0.0-rc.2`, Push ohne release-würdige Commits erzeugt kontrolliert
kein Release.

## Maschinelle Clients, geschützte Update-API und MCP (Schritt 3)

### Kopflose Client-Provisionierung

Maschinelle Clients sind von Benutzern getrennte Betriebsobjekte. Sie werden ausschließlich
lokal auf der Zielmaschine über die im Paket enthaltene Serveranwendung verwaltet; es gibt
keine öffentliche oder entfernt erreichbare Client-Verwaltungs-API. Das Kommando öffnet
keinen Netzwerklistener und verwendet denselben SQLite-Sicherheitskern wie HTTP und MCP.

```sh
# Linux-Platzhalter: im entpackten/installierten Anwendungsverzeichnis
./Fondslupe.Web clients create --name <client-name> --scopes update:control --data-directory <datenverzeichnis>

# Windows-Platzhalter
.\Fondslupe.Web.exe clients create --name <client-name> --scopes update:control --data-directory <datenverzeichnis>
```

Weitere Unterbefehle:

```sh
Fondslupe.Web clients list --data-directory <datenverzeichnis>
Fondslupe.Web clients set-scopes --name <client-name> --add <scope[,scope]> --remove <scope[,scope]> --data-directory <datenverzeichnis>
Fondslupe.Web clients set-ip-rules --name <client-name> --add <ip-oder-cidr> --remove <ip-oder-cidr> --data-directory <datenverzeichnis>
Fondslupe.Web clients revoke --name <client-name> --data-directory <datenverzeichnis>
Fondslupe.Web clients rotate --name <client-name> --data-directory <datenverzeichnis>
Fondslupe.Web clients delete --name <client-name> --data-directory <datenverzeichnis>
```

Verbindliche Sicherheitsregeln:

- `create` und `rotate` zeigen das opake Token genau einmal im Klartext in der
  Kommandozeilenausgabe. Es besitzt 256 Bit kryptografisches Zufallsmaterial und wird
  serverseitig ausschließlich als SHA-256-Hash gespeichert.
- `list` und alle späteren Antworten zeigen weder Token noch Token-Hash. Rotation
  invalidiert das vorherige Token sofort; `revoke` und `delete` wirken ab der nächsten
  Anfrage. `delete` ist ein nicht mehr authentifizierbarer Tombstone und entfernt die
  Audit-Historie nicht.
- Ohne `--scopes` ist ein neuer Client vollständig gesperrt. Kein Scope impliziert einen
  anderen; `admin` erlaubt insbesondere keine Update-Steuerung.
- Optionale IP-Regeln sind exakte IPs oder CIDR-Bereiche und werden gegen die unmittelbar
  beobachtete Gegenstelle geprüft. Bei Reverse-Proxy-Betrieb ist das die Proxy-Adresse;
  eine Forwarded-IP-Auswertung ist bewusst nicht Teil dieses Schrittes. Regeländerungen
  wirken ohne Token-Rotation bei der nächsten Anfrage.
- Provisionierung, Scope-/IP-Änderungen, Sperrung, Rotation, Löschung sowie erlaubte und
  abgelehnte HTTP-/MCP-Zugriffe werden mit UTC-Zeitpunkt, Oberfläche, Endpunkt,
  Client-Zuordnung (soweit eindeutig), Ergebnis und Grund auditiert — niemals mit
  Token-Klartext.

Die serverseitige Scope-Matrix ist:

| Scope | Bedeutung |
|---|---|
| `data:read` | künftige lesende Bestands-/Fondsstatus-Endpunkte |
| `analysis:read` | künftige Snapshot-Historie, Änderungen und Datenanalysen |
| `update:control` | Update-Status, Release-Prüfung, Update-Auslösung und Verlauf über HTTP/MCP |
| `operations:read` | künftige lesende Betriebs-/Adapter-Gesundheitsdaten |
| `operations:control` | künftige ausdrücklich einzeln freigegebene schreibende Betriebsaktionen |
| `admin` | künftige maschinelle Verwaltungs-Endpunkte; keine impliziten Fach- oder Update-Rechte |

### Geschützte Update-HTTP-API

Alle folgenden Endpunkte erfordern `Authorization: Bearer <token>` eines aktiven Clients
mit `update:control` und erlaubter unmittelbarer IP:

- `GET /api/update/status` — aktueller maschinell lesbarer Updatezustand,
- `POST /api/update/check` — Release-Prüfung ohne Download,
- `POST /api/update/apply` mit JSON `{ "confirmDowntime": true }` — kontinuierlich
  gesperrte manuelle Kette Release-Prüfung → Download/Integritätsprüfung → Pflichtbackup
  → Anwendung,
- `GET /api/update/history?limit=1..200` — neuester Update-Verlauf zuerst.

Fehlende, unbekannte, gesperrte oder gelöschte Tokens erzeugen `401`; fehlende Scopes
und IP-Verletzungen erzeugen `403`. Update-Fachfehler und Lockablehnungen bleiben im
maschinell lesbaren Ergebnis der Schritt-2-Orchestrierung sichtbar. Die Endpunkte
implementieren keine eigene Update-Logik.

### MCP-Updatezugang

Die Anwendung stellt einen MCP-Server über Streamable HTTP unter `/mcp` bereit. Der
Transport verwendet exakt dasselbe Bearer-Token, denselben `update:control`-Scope,
dieselben IP-Regeln, Sperr-/Rotationssemantik und Auditinfrastruktur wie die HTTP-API;
es existiert keine zweite Tokenwelt. Registriert werden genau diese Werkzeuge:

- `update.status`,
- `update.check`,
- `update.apply` mit erforderlichem Argument `confirmDowntime: true`,
- `update.history` mit optionalem Argument `limit`.

Datenanalyse- und Operations-Werkzeuge existieren in diesem Schritt nicht. Für die
Registrierung beim aufrufenden Agenten wird die abstrakte HTTPS-/HTTP-Adresse der
Anwendung mit Pfad `/mcp` sowie das einmalig provisionierte Bearer-Token in der
jeweiligen Agentenkonfiguration hinterlegt; das konkrete Konfigurationsformat ist
agentenspezifisch und nicht Teil dieses Repositories.

## Persistenz, Backup und Update-Orchestrierung (Schritt 2)

### Betreiberkonfiguration

Die Betriebsdaten bleiben installationslokal konfigurierbar; keine maschinenlokalen Pfade
sind im Code oder in diesem Repository fest einprogrammiert.

| Einstellung | Wirkung | Standard |
|---|---|---|
| `Fondslupe:DataDirectory` | SQLite-Datenbank sowie Standardbasis für Backup-/Update-Arbeitsbereich | `data` unterhalb des Anwendungsverzeichnisses |
| `Fondslupe:BackupDirectory` | Ziel der integritätsgesicherten Datenbank-Backups | `<DataDirectory>/backups` |
| `Fondslupe:Update:WorkspaceDirectory` | Arbeitsbereich für Downloads, Status-, Lock- und Installationsdateien des Updaters | `<DataDirectory>/update` |
| `Fondslupe:Update:SelfUpdateEnabled` | aktiviert den automatischen Update-Impuls | `false` |
| `Fondslupe:Update:ScheduledTimeUtc` | täglicher Impuls in UTC, Format `HH:mm`; leer bedeutet Intervallbetrieb | `02:30` |
| `Fondslupe:Update:CheckIntervalMinutes` | Intervall für den Intervallbetrieb (1–1440) | `360` |
| `Fondslupe:Update:Channel` | `prerelease` oder `stable` | `prerelease` |
| `Fondslupe:Update:HealthUrl` | absolute URL, die das Self-Update nach dem Neustart prüft; bei IIS auf die reale Site-/Loopback-Bindung einstellen | `http://127.0.0.1:<Fondslupe:Port oder 5080>/health` |
| `Fondslupe:Update:HealthProbeAttempts` | Anzahl der Gesundheitsprüfungen nach dem Neustart (1–30; zwei Sekunden Wartezeit plus bis zu fünf Sekunden Zeitüberschreitung je Versuch) | `30` |
| `Fondslupe:SnapshotValidation:FullCoverageMinimumWeightPercent` | untere inklusive Gewichtssummen-Schwelle für validierte Volldeckung | `98` |
| `Fondslupe:SnapshotValidation:FullCoverageMaximumWeightPercent` | obere inklusive Gewichtssummen-Schwelle für validierte Volldeckung | `102` |
| `Fondslupe:SnapshotValidation:ReferenceDataMaximumAgeDays` | maximales Kalenderalter des Emittenten-Stichtags bei der Snapshot-Validierung | `10` |
| `Fondslupe:SnapshotValidation:StaleAfterHours` | Stunden ohne erfolgreichen validierten Erneuerungslauf bis zum Zustand `stale` | `72` |
| `Fondslupe:InitialRetrieval:Enabled` | aktiviert die serielle Ausführung deduplizierter initialer Emittentenabrufe; `false` ist eine bewusste Betriebspause und lässt durable Jobs eingereiht | `true` |
| `Fondslupe:InitialRetrieval:DueJobPollIntervalMilliseconds` | lokale netzfreie Prüffrequenz für fällige Recovery-/Retry-Zeitpunkte; ändert nicht das fachliche Emittenten-Backoff | `60000` |
| `AutoUpdate:HealthTimeoutSeconds` | msTools-Schutzfenster für Installationsstatus und Lock-Alter; bewusst oberhalb des begrenzten Health-/Backend-Wartefensters mit Reserve für den rollbacksicheren Austausch | `600` |

Die Snapshot-Validierungsschwellen steuern die Pflichtvalidierung jedes Emittentenimports.
`Fondslupe:InitialRetrieval:Enabled` sollte im Normalbetrieb aktiviert bleiben. Eine Deaktivierung
löscht keine durable Aufträge und erzeugt keine Holdingsdaten; sie pausiert ausschließlich die
Emittentenausführung. Lokale Recovery und Upgrade-Backfill bleiben als durable Wahrheit aktiv, sodass
angefragte oder vorregistrierte ISIN ehrlich in `pending` eingereiht bleiben können.

Die Release-Quelle ist bewusst nicht frei umschaltbar: Sie ist auf die GitHub-Releases des
kanonischen Fondslupe-Repositorys festgelegt; abweichende Owner-/Repository-Werte werden
beim Start als Konfigurationsfehler abgelehnt. Die `msTools.Updater`-Abhängigkeit liegt
als fixierte Version `0.11.0-rc.8` in der versionierten repo-lokalen Paketquelle
`external/msTools.Updater/`; `NuGet.config` enthält keine Zugangsdaten.

Sobald `Fondslupe:Update:SelfUpdateEnabled` aktiviert ist, müssen `Fondslupe:DataDirectory`,
`Fondslupe:BackupDirectory` und `Fondslupe:Update:WorkspaceDirectory` außerhalb des
Anwendungsverzeichnisses liegen. Diese Schutzbedingung wird startseitig erzwungen, weil das
rollbackfähige Move-aside-Verfahren das vollständige Anwendungsverzeichnis beiseitebewegt:
Andernfalls würden Datenbank, Backup oder das laufende Update-Arbeitsverzeichnis zusammen mit
der alten Anwendung verschoben. Zusätzlich muss der Update-Arbeitsbereich auf demselben
Volume beziehungsweise Dateisystem wie das Elternverzeichnis der Anwendung liegen; nur dann
ist der Move-aside-Austausch ein atomarer Verzeichniswechsel statt einer kopierenden
Teilübertragung. Das Installationsskript prüft diese Bedingung vor dem Anwendungsstopp und
bricht bei Verletzung fail-closed ab. Die Installationsprofile unten verwenden deshalb
getrennte Betreiber-Verzeichnisse auf derselben Systemvolume beziehungsweise demselben
Dateisystem. Bei deaktiviertem Selbst-Update bleibt die kompakte Entwicklungsablage unterhalb
des Anwendungsverzeichnisses zulässig.

### Backup-/Restore-Kette

Vor jeder Anwendung eines Updates erzeugt die Orchestrierung ein Online-SQLite-Backup mit
Begleitmanifest (Schema-Version, Zeitpunkt, SHA-256, Größe, angewendete Migrationen).
Schlägt dieses Backup fehl, wird das Update nicht gestartet; der Fehler erhält den
stabilen Anwendungscode `UPDATE_BACKUP_FAILED` und einen Verlaufseintrag. Ein Restore
ist absichtlich nur in eine ausdrücklich benannte isolierte Wiederherstellungsdatenbank
möglich — niemals durch Überschreiben der laufenden Quelldatenbank oder des Backups.
Das Manifest wird vor diesem manuellen Restore gegen den tatsächlichen Backup-Hash geprüft.
Eine einzige kontrollierte Ausnahme ist der unten beschriebene Selbst-Update-Rollback:
Erst nach gestoppter Anwendung kopiert das Installationsskript das unmittelbar vor dem
Update erzeugte Backup in die operative Datenbank zurück.

### Update-Orchestrierung und Sperrverhalten

Die Anwendung kapselt `msTools.Updater` hinter einer eigenen kopflosen Orchestrierungsgrenze.
Release-Prüfung, Download/Integritätsprüfung und Anwendung sind getrennte, maschinell
lesbare Operationen. Manuelle und automatische Auslöser laufen über dieselbe serialisierte
prozessinterne Sperre; der automatische Gesamtlauf hält sie durchgehend von der Release-Prüfung
bis zur Anwendung, auch über den Schrittgrenzen. Zusätzlich hält dieselbe Grenze mit
`fondslupe-update-operation.lock` eine betriebssystemgestützte Dateisperre im Update-Arbeitsbereich.
Dadurch können auch zwei getrennte Fondslupe-Prozesse nicht gleichzeitig in eine
Check-/Download-/Apply-Kette eintreten. Die reine Existenz dieser Datei ist nach einem
Prozessabbruch kein hängender Lock: Der eigentliche Mutex ist die OS-Dateisperre und endet
mit dem besitzenden Prozess; der JSON-Inhalt dient nur der Diagnose.

Vor jedem Einstieg prüft die Orchestrierung außerdem den plattenbasierten msTools-Installationszustand.
Solange ein frischer oder noch nicht kontrolliert aufgelöster msTools-Lock existiert — insbesondere
während des detachierten Dateiaustauschs, des Neustarts, der Health-/Versionsprobe und eines
möglichen Rollbacks — lehnen `Check`, `Download`, `Apply` und der automatische Gesamtlauf mit
`UPDATE_LOCK_ACTIVE` ab, auch in einem bereits neu gestarteten Anwendungsprozess; die Ablehnung
erfolgt vor der Bibliotheksgrenze, die Bibliothek wird in diesem Zustand gar nicht erst betreten.
Frische Locks werden nicht implizit entfernt. Ein nachweislich veralteter msTools-Lock kann nur über
dieselbe Orchestrierungsgrenze kontrolliert und auditiert zurückgesetzt werden; dieser Reset ist bewusst
vom normalen Updatebetrieb getrennt und bricht keine aktive Installation.

Diese Zusage gilt ausdrücklich auch für den lesenden Statuspfad: Die fixierte msTools-Bibliothek
0.11.0-rc.8 löscht in ihrer internen Statusreconciliation jeden als veraltet erkannten Lock bei
jedem Orchestrierungseinstieg — ausdrücklich auch bei einer reinen Statusabfrage — eigenständig
und ohne Audit. Die Orchestrierungsgrenze betritt die Bibliothek deshalb niemals, solange ein
Installationslock oder eine noch nicht importierte Installationsergebnis-Evidenz existiert.
Ein blockierter Status wird stattdessen aus der nebeneffektfreien Bibliothekszustandsablage und
der eigenen Lock-Evidenz der Paketablage beantwortet: `IsLocked` ist wahr, der Lock-Zeitpunkt ist
der physische Lock-Erstellungszeitpunkt, und der maschinell lesbare Code unterscheidet den
frischen Sperrzustand (`UPDATE_LOCK_ACTIVE`) vom veralteten, kontrolliert aufzulösenden Zustand
(`UPDATE_LOCK_STALE`). Der physische Lock bleibt dabei in jedem Fall unangetastet, bis der
auditierte Resetpfad ihn entfernt; erst danach kann eine Updateoperation die Bibliothek wieder betreten.

Der automatische Impuls führt nach denselben Regeln die Kette Release-Prüfung →
Download/Hash-/Größen-/ZIP-Prüfung → Backup → Anwendung aus. Solange die Reconciliation eines
vorherigen detachierten Laufs aussteht oder ein Installationslock aktiv ist, löst der gehostete
Zeitplaner keinen neuen Orchestrierungslauf aus und erzeugt insbesondere keine wiederholte
Fehler-/Ablehnungsflut. Jeder tatsächlich gestartete Lauf wird mit Auslöseart `Automatic` im
SQLite-Verlauf (`update_history`) auditiert; die wirksame nicht-geheime Konfiguration liegt in
`update_settings`. Ein fehlgeschlagener Lauf wird nicht sofort wiederholt, sondern frühestens
zum nächsten planmäßigen Impuls. In diesem Schritt wird absichtlich keine ungeschützte öffentliche
HTTP-Update-Steuerung geöffnet; geschützte HTTP-/MCP-/UI-Zugänge verwenden später dieselbe Grenze.

### Rollbackfähiger Selbst-Update-Installationspfad

`msTools.Updater` bleibt für Release-Prüfung, Download-/Integritätsprüfung, Paketablage,
Status-/Lock-Reconciliation und den detachierten Skriptstart zuständig. Die Bibliothek
0.11.0-rc.8 erzeugt jedoch selbst nur ein In-place-Kopierskript ohne vollständige
Anwendungsdatei-Rückkehr. Fondslupe ersetzt daher ausschließlich die öffentliche
`IAutoUpdateScriptGenerator`-Naht durch eine eigene rollbackfähige Skripterzeugung
(`RollbackAwareUpdateScriptGenerator`); es wird keine Bibliothek kopiert oder gepatcht.

Das erzeugte plattformpassende Installationsskript arbeitet nach dem kontrollierten
Anwendungsstopp so:

1. Paketextraktion und Prüfung von `release-metadata.json`, exakt erwarteter Version und
   erwartetem Hauptprogramm; zusätzlich muss das zuvor von der Orchestrierung erzeugte
   integritätsgesicherte SQLite-Backup samt Arbeitsdeskriptor vorhanden sein. Der SHA-256-Hash
   der Backup-Datei wird vor jedem Anwendungsstopp oder Dateiaustausch gegen den
   Orchestrierungsdeskriptor geprüft. Fehler vor dem Dateiaustausch starten die bestehende
   Anwendung wieder beziehungsweise lassen sie unverändert.
2. Windows-Dienstbetrieb: `Stop-Service`/`Start-Service` des aufgelösten Dienstes.
   IIS/ANCM: `app_offline.htm` und Warten auf das Backend; ein privilegierter
   Anwendungspool-Eingriff ist für den Self-Update-Pfad nicht erforderlich. Linux:
   `systemctl stop/start` der aufgelösten Unit.
3. Vor dem Anwendungsstopp prüft das Skript die Same-Volume-/Same-Filesystem-Bedingung für
   den Update-Arbeitsbereich. Das vollständige bisherige Anwendungsverzeichnis wird nicht
   überschrieben, sondern als vollständige Move-aside-Sicherung
   `application-backup-<zeitstempel>-<eindeutige-id>` im Update-Arbeitsbereich
   beiseitebewegt; ein bereits bestehendes Sicherungsziel wird nicht implizit als
   Elternverzeichnis benutzt, sondern fail-closed abgelehnt. Erst danach wird das extrahierte
   neue Paket an den Anwendungsort bewegt. Operatorseitige `web.config` und
   `appsettings.Production.json` werden aus der alten Installation übernommen.
4. Nach dem Neustart muss `Fondslupe:Update:HealthUrl` mit `status: ok` und exakt der
   erwarteten Paketversion antworten. Eine falsch konfigurierte Health-URL ist bewusst
   fail-safe: Der Lauf gilt als fehlgeschlagen und kehrt zurück.
5. Bei Fehlschlag nach Beginn des Dateiaustauschs stoppt dasselbe Skript die neue Instanz
   erneut, entfernt den neuen Dateibestand, bewegt die vollständige alte Installation an
   den Anwendungsort zurück, restauriert das vorherige SQLite-Backup über die operative
   Datenbankdatei (inklusive Entfernung verbliebener SQLite-WAL/SHM-Seitendateien),
   startet die alte Version wieder und schreibt den von msTools reconcilierten
   `update.failed`-Marker. In beiden Endfällen schreibt das Skript außerdem atomar den
   maschinell lesbaren Ergebnis-Marker `update-installation-result.json` mit Schemaversion,
   Installationsversuch-ID, Outcome, Zeitstempeln, Rollback-Flags und den geprüften
   SQLite-Backup-Metadaten. Lock und persistierter Paketdeskriptor werden erst nach diesem
   Marker kontrolliert entfernt. Kann das Skript den Marker nicht schreiben, ist das ein
   bewusster fail-closed-Zustand: Lock und Deskriptor bleiben erhalten und die Anwendung
   blockiert weitere Updateoperationen bis zur Betreiberdiagnose statt einen unbekannten
   Ergebniszustand als frei zu behandeln. Bei Erfolg bleibt die vollständige
   Anwendungsdatei-Sicherung im Update-Arbeitsbereich zur Betreiberprüfung erhalten.

Ehrliche Grenzen: Ein harter Betriebssystem-/Stromabbruch oder ein erzwungener Kill genau
während des wenige Sekunden dauernden Dateiaustauschs kann das Installationsskript selbst
nicht fortsetzen; dann verbleiben Arbeitsbereich, Move-aside-Sicherung und Lock als
Diagnose- und Wiederherstellungsgrundlage, und der veraltete Lock folgt weiterhin dem
kontrollierten Stale-Lock-Reset. Eine automatische Wiederherstellung nach solch einem
harten Abbruch wird nicht behauptet. Ebenso setzt Linux/Windows-Dienstbetrieb ausreichende
Rechte zum Stoppen/Starten des jeweiligen Dienstes voraus; ohne diese Rechte scheitert der
Lauf vor oder kontrolliert während des Austauschs. Die Rückkehr deckt Anwendungsdateien
und die SQLite-Betriebsdatenbank ab, nicht eigenständig angelegte betreiberfremde Dateien
außerhalb dieser Bereiche.

### Rollback-sichere Update-Auditierung

Die Skripte erzeugen das eigentliche Installationsergebnis außerhalb des alten
Anwendungsprozesses. Daher verlässt sich Fondslupe nicht auf einen verlustanfälligen
Auditpfad im gerade gestoppten Prozess: Der `Apply`-Verlauf wird beim detachierten Start
bewusst nicht als vorläufiger Eintrag geschrieben, der bei einem späteren Datenbank-Rollback
wieder verschwinden könnte. Stattdessen schreibt das Installationsskript seinen Endzustand
in `update-installation-result.json`. Die deterministischen Audit-IDs enthalten die beim
Apply erzeugte Installationsversuch-ID und decken Datenbank-Backup, finales Apply-Ergebnis
und gegebenenfalls Rollback ab.

Beim nächsten Anwendungsstart — und zusätzlich vor jedem neuen Updateeinstieg — importiert
`UpdateInstallationReconciler` einen vorhandenen, wohlgeformten Ergebnis-Marker idempotent
in `update_history`. Existiert in einer wiederhergestellten Alt-Datenbank noch keine
entsprechende Backup-/Apply-/Rollback-Audit-ID, wird genau dieser fehlende Eintrag ergänzt;
bereits vorhandene Ereignisse werden nicht dupliziert. Erfolgreich verarbeitete Marker werden
als `update-installation-result.<versuch-id>.reconciled.json` im Update-Arbeitsbereich
aufbewahrt. Ein noch nicht verarbeiteter oder nicht lesbarer Ergebnis-Marker sowie
ein aktiver msTools-/prozessübergreifender Operationszustand gelten als konservativer
Blockiergrund für neue Updateoperationen, bis die Reconciliation erfolgreich ist beziehungsweise
der Betreiber den Zustand kontrolliert bereinigt. Dadurch bleibt auch nach einem
Datenbank-Rollback eine dauerhafte, nicht-duplizierte Auditspur von Backup, Ergebnis und
Rollback erhalten.

Die reale Pre-Release-zu-Stable-Aktualisierung auf der Testinstanz ist ausdrücklich ein
externer Restnachweis späterer Schritte und wird hier nicht künstlich vorweggenommen.

### npm-Sicherheitsbefund des Release-Toolings (Stand 2026-12-30)

Die Release-Automation ist vollständig eine Entwicklungs-/CI-Abhängigkeit; `npm audit --omit=dev`
meldet für produktiv installierte Abhängigkeiten keine Befunde. Im vollständigen
Release-Tooling-Baum wurden ursprünglich 27 Befunde (23 moderate, 4 high) gemeldet. Die direkte
`ajv`-Abhängigkeit wurde risikoarm von 8.17.1 auf 8.18.0 aktualisiert; 8.18.0 ist die erste
Version, die die betreffende `$data`-ReDoS-Beobachtung schließt, und wurde am 2026-02-14
veröffentlicht, also außerhalb der Sieben-Tage-Schutzfrist. Danach verbleiben
26 Befunde (22 moderate, 4 high, 0 critical).

Die verbleibenden Befunde liegen überwiegend in der von `semantic-release` beziehungsweise
`@semantic-release/npm` eingebundenen gebündelten `npm`-Laufzeit (`tar`, `promzard`,
`minimatch`/`glob`, `pacote`/`sigstore` und npm-interne Pakete). `npm audit fix` wurde
ausgeführt, konnte diese gebündelten Abhängigkeiten aber nicht automatisch aktualisieren.
Die von npm angebotene Gesamtbehebung erfordert `--force` beziehungsweise breaking
Major-Wechsel (unter anderem den audit-seitig vorgeschlagenen, nicht vorwärtskompatiblen
`semantic-release`-Zielstand) und wird deshalb hier bewusst nicht erzwungen. Eine Major-
Erneuerung der semantic-release-Kette ist ein separater, mit Release-Prozessnachweisen
zu planender Schritt; bis dahin ist dieser Restbefund nicht als produktiver
Dependency-Nachweis, sondern als triagierter Release-Tooling-Befund zu lesen und bei
jedem Dependency-Update erneut zu prüfen.

## Installations-/Dienstbetrieb-Matrix

| Betriebsform | Artefaktform | Start/Neustart | Daten-/Logschreibpfade abstrakt | Update-/Rückkehrweg | Watchdog-Mechanismus | Reverse-Proxy/Loopback-Härtung | Smoke-Tests |
|---|---|---|---|---|---|---|---|
| Windows/IIS | Self-contained `win-x64`-ZIP mit Paketmetadaten, Installations-/Update-Skript (`install/Install-Fondslupe.ps1`), betrieben über das ASP.NET Core Module (ANCM, in-process) hinter einer IIS-Site | Kontrollierter Stop/Start des zugeordneten Anwendungspools über die Host-Abstraktion des Skripts (kein pauschaler w3wp-Eingriff); das Skript stoppt vor dem Pakettausch und startet danach | Betreiberseitig konfigurierte, vom Installationsverzeichnis getrennte beschreibbare Bereiche für Datenbank, Backups, Update-Arbeitsverzeichnisse und Logs; wirksam über `Fondslupe:DataDirectory` (wird vom Skript in `appsettings.Production.json` persistiert) | Update nimmt die IIS-Instanz über `app_offline.htm` außer Betrieb, sichert Datenbank und vollständiges Anwendungsverzeichnis, tauscht das Paket per Move-aside statt In-place-Überschreiben, migriert implizit beim Start, prüft `/health` mit exakter Zielversion; bei Fehlschlag automatische Rückkehr auf das zuletzt funktionierende Paket und das zuvor geprüfte SQLite-Backup | Geplanter Windows-Task (Aufgabenplanung) außerhalb des Anwendungsprozesses, unprivilegiert; prüft periodisch `GET <loopback-oder-https-url>/health` und meldet das Ergebnis an den betreiberseitigen Kontroll-Webhook; Vorlage und Einrichtung: Abschnitt „Watchdog" | Standardmäßig Loopback bzw. nur ausdrücklich dokumentierte private Bindung; IIS/Reverse-Proxy terminiert TLS und leitet an die interne Bindung weiter; keine ungewollte Wildcard-Exposition (die Anwendung bindet ohne ausdrückliche Konfiguration nie an `0.0.0.0`/`::`) | `/health` (Status+Version), Paketversion aus `release-metadata.json`, Datenbankmigration (Migrationstabelle), Probe-Frische ab Schritt 10, Scope-Negativprobe ab Schritt 3, Restart-Nachweis (Stop/Start-Zyklus mit erneuter Health-Prüfung) |
| Linux-Dienstbetrieb | Self-contained `linux-x64`-ZIP mit Paketmetadaten, Installations-/Update-Skript (`install/install-fondslupe.sh`), systemd-Service-Vorlage `docs/installation/fondslupe.service` | Kontrollierter `systemctl stop/start fondslupe` über die Dienstabstraktion des Skripts | Betreiberseitig konfigurierte, service-account-besitzende Bereiche für Datenbank, Backups, Update-Arbeitsverzeichnisse und Logs außerhalb des Paketverzeichnisses; wirksam über `Fondslupe:DataDirectory` | Update stoppt den Dienst kontrolliert, sichert Datenbank und vollständiges Anwendungsverzeichnis, tauscht das Paket per Move-aside, migriert beim Start, prüft `/health` mit exakter Zielversion; bei Fehlschlag automatische Rückkehr auf das zuletzt funktionierende Paket und das zuvor geprüfte SQLite-Backup | systemd-Timer außerhalb des Anwendungsprozesses, unprivilegierter Lauf; prüft periodisch `/health` über Loopback/HTTPS und meldet an den Kontroll-Webhook; Vorlage `docs/installation/fondslupe-watchdog.{service,timer}` | Standardmäßig Loopback; optionaler TLS-terminierender Reverse Proxy (nginx/Apache) mit Forwarded-Headers und vertrauenswürdiger Proxy-Konfiguration; keine ungewollte Wildcard-Exposition | dieselben Smoke-Tests wie Windows/IIS |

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
zugeordnetem dediziertem Anwendungspool; keine .NET-Laufzeitinstallation erforderlich
(self-contained). Für den späteren rollbackfähigen Selbst-Update-Lauf wird Windows PowerShell
mit `Expand-Archive`/`Invoke-RestMethod` vorausgesetzt. Der Update-Arbeitsbereich muss
außerhalb des Anwendungsverzeichnisses, aber auf derselben Volume wie dessen
Elternverzeichnis liegen. Die Update-Identität benötigt Verschiebe-/Schreibrechte im
Anwendungs- und Update-Arbeitsverzeichnis; im In-Process-Modell kann der zum dedizierten
Pool gehörende `w3wp` kontrolliert beendet werden.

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

Voraussetzungen für den späteren rollbackfähigen Selbst-Update-Lauf: `bash`, `unzip`,
`curl`, `python3`, `stat` aus den Coreutils und systemd/`systemctl`. Der
Update-Arbeitsbereich muss außerhalb des Anwendungsverzeichnisses, aber auf demselben
Dateisystem wie dessen Elternverzeichnis liegen. Die Update-Identität benötigt ausreichende
Rechte für `systemctl stop/start` der Unit sowie Verschiebe-/Schreibrechte im Anwendungs-
und Update-Arbeitsverzeichnis.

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
