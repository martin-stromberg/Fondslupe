# Externe Verifikation: Erste reale Agentenbetriebs-/Update-Kette auf der Testinstanz (AK 3.15/3.16)

**Datum:** 2026-12-31, alle Zeitpunkte UTC
**Ausführender:** Agentensitzung auf der Entwicklungsmaschine, unprivilegiert (nicht elevated)
**Ziel:** IIS-Testinstanz („Profil W", abstrakt bezeichnet; Loopback-Site gemäß stehender Umgebungsbeschreibung)
**Artefakthygiene:** Dieser Bericht enthält keine Tokens, keine Secrets und keine maschinenlokalen Pfade. Betreiberseitige Verzeichnisse sind als `<installationsverzeichnis>`, `<datenverzeichnis>` und `<site-url>` abstrahiert.

## 1. Ausgangslage und Pflichtprüfungen

Vor Nutzung gemäß Umgebungsbeschreibung geprüft:

- Ziel ist die Loopback-Site der Testinstanz (nicht Port 80): `GET <site-url>/health` antwortete vor dem ersten Deployment mit IIS-404 über den StaticFile-Handler — leere Site, dokumentierter erwarteter Ausgangszustand. Es existierte **keine** Vorinstallation, daher entfiel eine Bestandssicherung (kein nicht reproduzierbarer Datenbestand vorhanden; Snapshot-Historie noch nicht existent).
- IIS-Konfigurationszugriff (WebAdministration) ist ohne erhöhte Rechte nicht möglich — bestätigt durch realen Versuch („Der Prozess benötigt erhöhte Berechtigungen, um auf IIS-Konfigurationsdaten zuzugreifen"). Konsequenz: Pool-Steuerung durch den Agenten ist nicht möglich; die Installation erfolgte ohne `-AppPoolName` (vom Skript vorgesehener Modus), die Offline-Nahme erfolgte über den produkteigenen `app_offline.htm`-Mechanismus.
- Die betreiberseitig vorbereiteten NTFS-Rechte gewähren der Pool-Identität Änderungszugriff auf Installations- und übergeordnetes Verzeichnis — Voraussetzung für den Move-aside-Selbstupdatepfad.

Verfügbare reale Pre-Releases auf GitHub (martin-stromberg/Fondslupe):

| Tag | Veröffentlicht (UTC) | Inhalt |
|---|---|---|
| `v1.0.0-rc.1` | 2026-12-30T08:45 | staging-Kette, Commit bb88267 — **nur Schritt 1** |
| `v1.0.0-rc-projekt.1` | 2026-12-31T10:36 | Projektkette, Commit 8fb66be — Schritte 1–3 |
| `v1.0.0-rc-projekt.2` | 2026-12-31T10:58 | Projektkette, Commit 27a9a32 — Schritte 1–4 |

## 2. Wichtiger ehrlicher Befund vorab: rc.1 kann keine Update-Kette beginnen

Die Auftragsplanung sah eine MCP-gesteuerte Kette rc.1 → rc-projekt.1 → rc-projekt.2 vor. Die reale Prüfung widerlegt die implizite Annahme, rc.1 sei updatefähig:

- Das Paket `v1.0.0-rc.1` enthält weder `msTools.Updater` noch MCP-/Client-Sicherheitskomponenten (Paketinhaltsprüfung; staging enthält zum Release-Zeitpunkt ausschließlich Schritt 1, Commit bb88267 „Schritt 1").
- `Fondslupe.Web.exe clients --help` aus dem rc.1-Paket startet erwartungsgemäß **keinen** CLI-Modus, sondern den Webserver (die CLI existiert erst ab Schritt 3).
- Auf der installierten rc.1-Instanz antworten `/api/update/status` und `/mcp` mit **404** — die Endpunktgruppe existiert in dieser Version real nicht.

Das ist **kein Produktdefekt**, sondern die korrekte Release-Topologie: Die erste update- und MCP-fähige Version ist definitionsgemäß die erste Schritt-3-Version (`rc-projekt.1`). AK 3.16 verlangt den Nachweis „von einer bekannten installierten Vorversion auf ein späteres echtes Pre-Release" — die nicht-zirkuläre reale Kette ist daher:

1. rc.1 real installieren (Installationsnachweis aus echtem Release-Asset, Health),
2. rc.1 → rc-projekt.1 über den **dokumentierten Installer-Updatepfad** (der einzig mögliche Weg, da rc.1 keinen Updater besitzt) — zugleich realer Nachweis des Skript-Updatepfads inklusive Datenbank-Backup und Migration 0001→0003,
3. rc-projekt.1 → rc-projekt.2 **MCP-gesteuert** — der eigentliche AK-3.16-Kernnachweis.

## 3. Installation von v1.0.0-rc.1 aus dem echten Release-Asset

| Schritt | Zeitpunkt (UTC) | Ergebnis |
|---|---|---|
| Download `Fondslupe-v1.0.0-rc.1-win-x64.zip` + `update.json` von GitHub Releases | ~11:01 | erfolgreich |
| Hash-Verifikation gegen `update.json` | 11:01 | **SHA-256 identisch** (`8afc1fb8…d35478`), Größe identisch (51 756 423 Bytes); Manifest enthält vertragskonform `version`, `releaseNotes`, `publishedAt`, je Asset `platform`/`runtimeIdentifier`/`assetName`/`assetUrl`/`sha256`/`sizeBytes` |
| Installation mit `install/Install-Fondslupe.ps1` aus dem Paket, ohne `-AppPoolName` | 11:07:03 – 11:07:35 | erfolgreich: Paketvalidierung bestanden, das zuvor leere Installationsverzeichnis wurde beiseitebewegt, `appsettings.Production.json` mit Datenverzeichnis geschrieben, Smoke-Test bestanden |
| Unabhängiger Health-Nachweis | 11:07:35 | `{"status":"ok","version":"1.0.0-rc.1","commitSha":"bb882670…","database":"ok"}` über `<site-url>/health` |

Datenbankzustand rc.1 (zur späteren Vergleichskontrolle erfasst): Tabellen `schema_migrations`, `operational_meta`; Migrationstand ausschließlich `0001-operational-baseline` (angewendet 11:07:14 beim ersten Start unter IIS/ANCM).

## 4. Installer-Update rc.1 → rc-projekt.1 (dokumentierter Skriptpfad)

Da rc.1 nicht selbst updatefähig ist, erfolgte dieser Übergang über denselben versionierten Skriptweg, den die Installationsanleitung für Updates vorsieht — mit dem produktkonformen `app_offline.htm`-Mechanismus statt nicht möglicher Pool-Steuerung:

| Schritt | Zeitpunkt (UTC) | Ergebnis |
|---|---|---|
| Download + Hash-Verifikation `rc-projekt.1`-Asset gegen dessen `update.json` | ~11:02 | SHA-256 und Größe identisch |
| `app_offline.htm` in das Site-Verzeichnis gelegt | 11:08:22 | nach ~6 s antwortet die Site mit HTTP 503 — ANCM hat den In-Process-Backend-Prozess kontrolliert beendet, **keine Pool-Rechte erforderlich** |
| `Install-Fondslupe.ps1` mit dem rc-projekt.1-Paket | 11:08:34 – 11:08:53 | Datenbank-Backup vor Pakettausch angelegt (`backup-20261231-120845` im Datenverzeichnis), vorherige Installation vollständig beiseitebewegt — **der Move-aside trotz In-Process-Hosting ist real gelungen**, keinerlei Dateisperrreste; Smoke-Test bestanden: `version 1.0.0-rc-projekt.1` |
| Migrationsnachweis | 11:08:50/51 | Die von rc.1 stammende Datenbank wurde beim Start real fortgeschrieben: `0002-update-orchestration` (11:08:50.930), `0003-client-security` (11:08:51.150) — neue Tabellen u. a. `clients`, `client_scopes`, `client_ip_rules`, `client_audit_events`, `update_history`, `update_settings` |

Betreiberkonfiguration gemäß Installationsanleitung ergänzt: `Fondslupe:Update:HealthUrl` auf die reale Site-Bindung der Testinstanz gesetzt (IIS-Pflichtfall laut Anleitung, da der Loopback-Standard-Port unter ANCM nicht greift), anschließend Anwendungsrecycling über `web.config`-Touch; Health danach weiterhin `ok`/`rc-projekt.1` (11:10:10).

**Beobachtung zum Offline-/Sperrverhalten des Installers:** Die Offline-Nahme per `app_offline.htm` ist auch für den späteren Selbstupdate der wirksame Mechanismus; die vollständige Move-aside-Verlagerung des Anwendungsverzeichnisses war nach wenigen Sekunden Backend-Stop ohne erhöhte Rechte möglich.

## 5. CLI-Provisionierung (AK 3.15-Teil)

| Zeitpunkt (UTC) | Aktion | Ergebnis |
|---|---|---|
| 11:09:40 | `Fondslupe.Web.exe clients create --name devin-agent --scopes update:control --data-directory <datenverzeichnis>` (lokal auf der Zielmaschine, im Installationsverzeichnis) | Client id 1 angelegt, Token genau einmalig in der Konsolenausgabe gezeigt (`tokenDisplay: "one-time-only"`); Token sitzungsintern außerhalb des Repositorys verwahrt, in keinem Artefakt |
| 11:09:45 | zweiter Client `devin-sonde` mit nur `data:read` (für die 403-Ehrlichkeitsprobe) | Client id 2 angelegt |
| danach | `clients list` | beide Clients `active`; die Listenausgabe zeigt weder Token noch Token-Hash |
| Datenbank-Sichtprüfung | — | `clients.token_hash` enthält ausschließlich SHA-256-Hashes, keine Klartexte; Audit-Tabelle enthält beide Provisionierungen (`cli`/`clients.create`/`allowed`) |

## 6. Ehrlichkeitsproben vor dem Update (rc-projekt.1, 11:10:26–11:10:27)

| Probe | Erwartet | Real |
|---|---|---|
| `GET /api/update/status` **ohne Token** | 401 | **401**, auditiert als `denied`/`CLIENT_TOKEN_MISSING` |
| `GET /api/update/status` mit Sonde (`data:read`, ohne `update:control`) | 403 | **403**, auditiert als `denied`/`CLIENT_SCOPE_FORBIDDEN` |
| `POST /api/update/apply` mit `{"confirmDowntime": false}` | fachliche Ablehnung | **HTTP 400** `{"error":"DOWNTIME_CONFIRMATION_REQUIRED","message":"The request body must explicitly set confirmDowntime to true."}` — kein Update ausgelöst |
| Kontrolle: `GET /api/update/status` mit `update:control`-Token | 200 | **200**, `state: Idle`, `installedVersion: 1.0.0-rc-projekt.1` |

## 7. MCP-gesteuerter Update-Nachweis rc-projekt.1 → rc-projekt.2 (AK-3.16-Kern)

MCP-Zugang: Streamable HTTP unter `<site-url>/mcp`, Bearer-Authentifizierung mit demselben opaken Token. `initialize` (11:10:36) handelt Protokollversion `2025-03-26` aus, Server meldet `Fondslupe.Web`; `tools/list` zeigt exakt die vier Werkzeuge `update.status`, `update.check`, `update.apply`, `update.history` — keine Datenanalyse-/Operations-Werkzeuge (AK 3.12-consistent).

Die Abfolge (alle über MCP `tools/call`):

| Zeitpunkt (UTC) | Schritt | Ergebnis |
|---|---|---|
| 11:10:51 | `update.status` | `Idle`, `installedVersion 1.0.0-rc-projekt.1` |
| 11:10:52 | `update.check` | **echte Release-Prüfung gegen GitHub**: `UpdateAvailable`, `availableVersion 1.0.0-rc-projekt.2`; Verlaufseintrag `Manual/Check/Success` |
| 11:11:12 | `update.apply` mit `confirmDowntime: true` | um 11:11:20 beantwortet: `Apply/Success`, `state Installing`, `libraryResultCode InstallationStarted`, `installationAttemptId 5f319306…bca0` — in denselben ~8 s liefen seriell: Release-Prüfung, Download des 52-MB-Pakets von GitHub mit Hash-/Größenprüfung (`checksumValid: true` in der Zustandsablage), integritätsgesichertes SQLite-Pflichtbackup (11:11:20.170, `appliedMigrations: 3`), detachiertes Installationsskript |
| 11:11:20.991–11:11:31.693 | detachiertes Skript (Zeitachse aus dessen eigenem Log) | 20.99 Start → 25.6 `app_offline.htm`/IIS offline → 28.7 vollständiges Move-aside der bisherigen Installation in den Update-Arbeitsbereich → Paket eingespielt, betreiberseitige `web.config`/`appsettings.Production.json` übernommen → 31.7 Healthprobe mit **exakt erwarteter Version** bestanden, `update-installation-result.json` geschrieben (`outcome: Success`, `rollbackAttempted: false`) |
| 11:11:31.020 | Migration beim Neustart | **`0004-snapshot-core` real angewendet** (neue Tabellen `funds`, `issuers`, `fund_snapshots`, `snapshot_positions`, `snapshot_validation_events`) |
| 11:11:34 | erster Health-Probe nach dem Update | `{"status":"ok","version":"1.0.0-rc-projekt.2","commitSha":"27a9a329…"}` — **gemessene reale Offline-Dauer der Site: ≈ 6 Sekunden** (11:11:25.6–31.7); die Gesamtkette von MCP-Apply bis zur wieder gesunden neuen Version dauerte ≈ 22 Sekunden |

### Beobachtetes Sperr- und Reconciliationsverhalten (real, nicht inferiert)

- Um 11:12:27 — nach abgeschlossener Installation, aber vor dem nächsten Orchestrierungseinstieg — beantwortete `update.status` den Zustand konservativ aus der nebeneffektfreien Zustandsablage: `state Installing`, `isLocked: true`, `lockCreatedAtUtc 11:11:20` — exakt das dokumentierte Blockierverhalten, solange Lock-Evidenz existiert; die Bibliothek wird in diesem Zustand nicht betreten.
- Der Ergebnis-Marker war zu diesem Zeitpunkt bereits idempotent in `update_history` importiert und als `update-installation-result.<versuch-id>.reconciled.json` umbenannt (Reconciliation beim Neustart nachweisbar am Dateisystem und am Audit-Eintrag `reconciledFrom: update-installation-result.json`).
- Der nächste echte Orchestrierungseinstieg (`update.check`, 11:13:40) reconcilierte den veralteten Lock kontrolliert: Ergebnis `NoUpdate/NoNewerUpdateAvailable` (rc-projekt.2 ist installiert und neueste); `update.status` danach `Idle`, `isLocked: false`. **Damit ist die Sperre weder hängen geblieben noch implizit-unauditiert verschwunden** — der kontrollierte Pfad ist real beobachtet worden.
- Der Download des Pakets, die `status.json`-Zustandsablage, das Skript `update.ps1` mit Log und die vollständige Move-aside-Anwendungssicherung (`application-backup-20261231-…`, Inhalt: vollständiges rc-projekt.1 inklusive `release-metadata.json` Version `1.0.0-rc-projekt.1`) liegen als Rollback-/Diagnosegrundlage im Update-Arbeitsbereich — **Rollback-Bereitschaft real vorhanden**.
- `app_offline.htm` ist nach erfolgreichem Update nicht mehr im Installationsverzeichnis (sauberer Endzustand).

### Pflichtbackup-Nachweis

- Vor der Anwendung erzeugt: SQLite-Online-Backup mit Begleitmanifest (`schemaVersion`, `createdUtc`, `databaseSha256`, `databaseSizeBytes 86016`, `appliedMigrations: 3`, `restoreIsolation: restore-only-to-explicit-isolated-target`).
- Unabhängige Gegenprüfung in dieser Sitzung: Der neu berechnete SHA-256 der Backup-Datei ist **identisch** mit dem Manifestwert (`7578f3ce…548c3`).

### Audit- und Verlaufsnachweis (tokenfrei)

`update_history` nach der Kette (Auszug, newest-first logisch):

1. `Manual/Check/Success/UpdateAvailable` (11:10:52) und ein zweiter Check innerhalb der seriellen Apply-Kette (11:11:12)
2. `Manual/Download/Success/ReadyToInstall` (11:11:20.166)
3. `Manual/Backup/Success/BackupCreated` (11:11:20.170, mit Backup-Metadaten und `auditEventId …:backup`)
4. `Manual/Apply/Success/InstallationCompleted`/`InstallationOutcomeReconciled` (11:11:31.693, `reconciledFrom: update-installation-result.json`, `rollbackAttempted: false`)
5. `Manual/Check/NoUpdate/NoNewerUpdateAvailable` (11:13:40 — die Reconciliation)

`client_audit_events` enthält jeden einzelnen HTTP- und MCP-Zugriff dieser Sitzung mit UTC-Zeitpunkt, Oberfläche (`cli`/`http`/`mcp`), Endpunkt, Client, Ergebnis und Ablehnungsgrund — erlaubte Zugriffe des `devin-agent` ebenso wie die `denied`-Einträge der Proben. **Kein einziger Eintrag enthält Token-Klartext oder Token-Hash**; die MCP-Oberfläche auditiert mit derselben Semantik wie HTTP (eine Tokenwelt, AK 3.5/3.6 im realen Betrieb bestätigt).

### Erhalt der Betriebsdaten über das Update

- Beide Clients (`devin-agent`, `devin-sonde`) existieren unverändert mit Status `active`; **dasselbe Token authentifiziert nach dem Update ohne Rotation weiter** (alle MCP-/HTTP-Zugriffe ab 11:12:27 erfolgten mit dem vor dem Update provisionierten Token).
- Konfiguration (`appsettings.Production.json` mit Datenverzeichnis und HealthUrl) wurde vom Skript aus der Altinstallation übernommen — sonst wäre die Healthprobe mit exakter Zielversion nicht bestanden worden.
- Die Anwendungsdatenbank blieb durchgehend im Datenverzeichnis außerhalb des Move-aside-Verzeichnisses; die Audit-Historie vor dem Update ist vollständig erhalten.

## 8. Ehrlichkeitsproben nach dem Update (rc-projekt.2, 11:14:53)

| Probe | Erwartet | Real |
|---|---|---|
| `update.status` ohne Token (HTTP) | 401 | **401** |
| `update.status` mit Sonde `data:read` (HTTP) | 403 | **403** |
| MCP `initialize` ohne Token | 401 | **401** |
| MCP `tools/call update.status` mit Sonde | Scope-Ablehnung | **`CLIENT_SCOPE_FORBIDDEN`** |
| `apply` mit `confirmDowntime: false` | Ablehnung | **400 `DOWNTIME_CONFIRMATION_REQUIRED`** |
| `apply` mit leerem Body `{}` | Ablehnung | **400** |
| `GET /api/isin/IE00B4X9L533/holdings` (Sonde auf einen nicht existierenden öffentlichen ISIN-Endpunkt) | 404 — kein vorgetäuschter Endpunkt | **404** (Schritt-4-Kern ist intern, kein öffentlicher ISIN-Endpunkt vorhanden) |

Alle Ablehnungen sind in `client_audit_events` mit Grund auditiert (`CLIENT_TOKEN_MISSING`/`CLIENT_SCOPE_FORBIDDEN`).

## 9. Bewertung der Akzeptanzkriterien

| AK | Bewertung | Nachweis |
|---|---|---|
| **3.15** | **erfüllt (extern)** | Installation der ersten agentenbetriebsfähigen Version aus dem echten Release-Asset nach Anleitung; CLI-Provisionierung eines Agenten-Clients mit `update:control`; MCP-Endpunkt unter `<site-url>/mcp` real vom Agenten per Streamable-HTTP/JSON-RPC genutzt (die agentenspezifische Konfigurationsablage ist definitionsgemäß kein Repo-Bestandteil — die Nutzung selbst ist hier der Registrierungsnachweis); `update.status`/`update.check` lieferten echte Antworten der installierten Instanz inklusive realer GitHub-Release-Prüfung |
| **3.16** | **erfüllt (extern)** | Von der bekannten installierten Vorversion `1.0.0-rc-projekt.1` wurde die Aktualisierung auf das spätere echte Pre-Release `1.0.0-rc-projekt.2` über MCP geprüft (`update.check`), ausgelöst (`update.apply` mit `confirmDowntime: true`) und nach kontrolliertem Neustart mit Health-/Versionsnachweis exakt der Zielversion abgeschlossen; geprüftes integritätsgesichertes Backup lag vorher vor (Hash unabhängig gegengeprüft); Konfiguration, Clients (funktionierendes Token) und Auditdaten blieben erhalten; vollständige Anwendungssicherung als Rollback-Bereitschaft erhalten |
| **Schritt-4-Zusatz** | **erfüllt (extern)** | Migrationstand `0004-snapshot-core` (11:11:31 real angewendet); unveränderte Clientdaten; kein öffentlicher ISIN-Endpunkt vorgetäuscht (404-Probe) |

Zusätzlich reale externe Teilnachweise, die in `pending-verification.md` geführte Lücken betreffen:

- **Backup-/Restore-Kette (2.9/J5-Teil):** geprüftes Backup vor realer Update-Verifikation jetzt real vorhanden (Restore selbst wurde nicht ausgeführt — nicht Bestandteil dieses Auftrags).
- **Neustartabstraktion IIS/ANCM (2.8/2.6-Teil):** echter ANCM-Neustart über `app_offline.htm` ohne erhöhte Rechte real verifiziert — zweimal (Installer-Update und Selbstupdate).
- **Reale Update-Kette (2.6):** Pre-Release-zu-Pre-Release real bewiesen; die abschließende Pre-Release-zu-Stable-Kette bleibt Schritt 19 vorbehalten.

## 10. Probleme, Abweichungen und wie sie behandelt wurden

1. **Planabweichung Release-Topologie (kein Defekt):** rc.1 ist nicht update-/MCP-fähig (nur Schritt 1). Die MCP-Kette rc.1 → rc-projekt.1 ist damit real unmöglich — nicht durch Produktversagen, sondern weil der Updater erst mit Schritt 2/3 existiert. Behandlung: ehrliche Kettenanpassung wie in Abschnitt 2 dokumentiert; AK 3.16 verlangt genau einen nicht-zirkulären realen Übergang und ist vollständig erfüllt.
2. **Keine elevaten Rechte / keine Pool-Steuerung:** Windows-`sudo` deaktiviert, Sitzung nicht elevated — der in Schritt 1 registrierte offene Punkt (AK-1.14-Teilaspekt) besteht weiterhin. Er erwies sich jedoch als **nicht blockierend**: Weder Installation noch Updates benötigen Pool-Steuerung, weil der produkteigene `app_offline.htm`-Mechanismus den In-Process-Backend-Stop ohne erhöhte Rechte bewirkt und der Move-aside danach ohne Dateisperren gelingt. Der registrierte externe Restnachweis „einmalige elevated Betreiberhandlung" kann damit neu bewertet werden: Für den hier nachgewiesenen Betrieb ist sie **nicht erforderlich** (wohl aber für etwaige erstmalige Pool-/Site-Verwaltungseingriffe).
3. **Kurzes konservatives Sperrfenster nach Abschluss:** `update.status` zeigte zwischen Neustart und erstem Folgeeinstieg weiterhin `Installing/isLocked` (Design-verträglich, nebeneffektfrei beantwortet); die kontrollierte Reconciliation erfolgte beim nächsten `update.check` auditierbar. Beobachtung, kein Fehler — aber betrieblich wissenswert: Ein Agent sollte nach einem Update genau einmal `update.check` ausführen, um den Endzustand festzustellen.
4. **HealthUrl-Pflichtkonfiguration für IIS:** Ohne die in der Installationsanleitung geforderte Betreibereinstellung `Fondslupe:Update:HealthUrl` auf die reale Site-Bindung wäre die Post-Update-Healthprobe fail-safe fehlgeschlagen (Rollback). Sie wurde vor dem ersten Selbstupdate gesetzt; die Installationsanleitung beschreibt dies korrekt — aber es ist ein reales betriebliches Fallbeil: Der Installer schreibt die Einstellung nicht selbst. Erwägenswerte Produktverbesserung (kein Defekt dieses Nachweises): Das Installationsskript könnte `HealthUrl` aus seinem eigenen `-HealthUrl`-Parameter in `appsettings.Production.json` persistieren.
5. **Geschwindigkeit statt Live-Lock-Beobachtung:** Die Gesamtkette war mit ~22 s so schnell, dass kein zufälliges Polling den Offline-Zustand „live" traf; die Offline-Phase ist stattdessen durch die Zeitstempel des Skript-Logs (25.6→31.7) und die konservativ beantwortete Sperrphase belegt.

## 11. Verbliebene Lücken / nicht Gegenstand dieses Nachweises

- Restore eines Backups in eine isolierte Wiederherstellungsdatenbank (real auf der Testinstanz) — nur vorbereitet/manifestseitig belegt, nicht ausgeführt.
- Echte Browserbedienung, Kalenderlaufzeit-Gatter, Egress-Beobachtung, Kontroll-Webhook, Profil L (Linux) — unverändert offene externe Nachweise gemäß `pending-verification.md`.
- Rollback-Pfad im Fehlerfall (injizierter Fehlschlag nach Dateiaustauschbeginn) — real nicht injiziert; Rollback-**bereitschaft** ist belegt, Rollback-**durchlauf** nicht.
- Automatischer zeitgesteuerter Selbstupdate-Impuls (`SelfUpdateEnabled`) ist auf dieser Instanz weiterhin deaktiviert (Standard) — der manuelle MCP-Pfad nutzt denselben Orchestrierungskern; der nächtliche Impuls bleibt ab Schritt 8/produktiv zu beobachten.
- Die zweite Sonde `devin-sonde` und der Client `devin-agent` verbleiben aktiv auf der Testinstanz; das Token liegt ausschließlich in der sitzungsinternen Geheimnissablage des Agenten.

## 12. Zeitlinie kompakt (UTC)

```
11:01  Download + Hash-Verifikation rc.1
11:07:03–35  Installation rc.1, Health ok/1.0.0-rc.1
11:08:22  app_offline.htm (Installer-Update)
11:08:34–53  Installer-Update auf rc-projekt.1, DB-Backup, Migrationen 0002/0003
11:09:40/45  CLI-Provisionierung devin-agent (update:control), devin-sonde (data:read)
11:10:26–27  Ehrlichkeitsproben vor Update: 401/403/400 bestanden
11:10:36  MCP initialize; tools/list: exakt 4 Update-Werkzeuge
11:10:52  MCP update.check → UpdateAvailable 1.0.0-rc-projekt.2 (echte GitHub-Prüfung)
11:11:12  MCP update.apply confirmDowntime:true
11:11:20  Download+Hash+Pflichtbackup abgeschlossen, detachiertes Skript startet
11:11:25.6–31.7  Site offline (~6 s), Move-aside, Installation, Healthprobe Zielversion
11:11:31.0  Migration 0004-snapshot-core
11:11:34  Health ok/1.0.0-rc-projekt.2 — Kette in ~22 s abgeschlossen
11:12:27  konservativer Sperrzustand beobachtet (Installing/isLocked), Marker reconciled
11:13:40  update.check reconciliert kontrolliert → Idle/NoNewerUpdateAvailable
11:14:53  Ehrlichkeitsproben nach Update: 401/403/401/CLIENT_SCOPE_FORBIDDEN/400/400, ISIN 404
11:15:39  Endzustand: ok/1.0.0-rc-projekt.2, alle Nachweise konsistent
```
