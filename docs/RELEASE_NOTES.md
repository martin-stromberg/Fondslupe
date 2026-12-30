# Release Notes — Fondslupe

Die maschinell erzeugten, versionsgenauen Release Notes entstehen bei jeder Veröffentlichung
durch die Release-Automation (semantic-release) auf der GitHub-Release-Seite. Diese Datei
führt die fachlich redaktionellen Notizen je Entwicklungsschritt.

## Unveröffentlicht — Schritt 2: Persistenz, Backup und Update-Orchestrierung

### Neu

- **Persistenter Kopfkern:** Die SQLite-Betriebsdatenhaltung erhält Migrationen für
  updatebezogene Einstellungen und append-only Verlaufsdaten; erneute Starts behalten
  Betriebsdaten und wenden Migrationen idempotent an.
- **Integritätsgesicherte Backup-/Restore-Kette:** Online-SQLite-Backups mit Manifest
  (SHA-256, Größe, Zeitpunkt, Migrationsstand); Restore ausschließlich in eine isolierte
  Wiederherstellungsdatenbank ohne Überschreibung von Quelle oder Backup.
- **Anwendungseigene Update-Orchestrierung:** `msTools.Updater` 0.11.0-rc.8 ist hinter
  einer kopflosen Anwendungsgrenze gekapselt. Release-Prüfung, Download/Integritätsprüfung
  und Anwendung sind getrennte maschinell lesbare Operationen mit stabilen
  Anwendungsfehlercodes, serialisiertem Lock-Verhalten, kontrolliertem Reset veralteter
  Locks und SQLite-Auditverlauf.
- **Pflicht-Backup vor Update-Anwendung:** Schlägt das Backup fehl, startet das Update
  nicht (`UPDATE_BACKUP_FAILED`).
- **Rollbackfähige Selbst-Update-Installation:** Das Installationsskript sichert das
  vollständige bisherige Anwendungsverzeichnis per Move-aside, prüft Neustart und exakte
  Zielversion über den Health-Endpunkt und stellt bei Fehlschlag Anwendungsdateien sowie
  das integritätsgeprüfte SQLite-Backup wieder her. Ein prozessübergreifender
  Operationsmutex und der frische msTools-Installationslock verhindern parallele
  Updateoperationen im noch unentschiedenen Installationsfenster; der atomar geschriebene
  Installationsergebnis-Marker wird rollback-sicher und nicht-dupliziert in den
  SQLite-Verlauf reconciliert.
- **Konfigurierbarer automatischer Self-Update-Impuls:** Aktivierung, UTC-Zeitplan/Intervall
  und Release-Kanal (`prerelease`/`stable`) sind installationslokal konfigurierbar. Der
  Impuls nutzt denselben Orchestrierungskern wie spätere manuelle Zugänge, auditiert die
  Auslöseart und wiederholt Fehlschläge nicht in einer Schleife. Es wird bewusst keine
  ungeschützte öffentliche Update-Steuerung geöffnet.
- **Reproduzierbare Updater-Paketquelle:** Die fixierte `msTools.Updater`-Version wird über
  die versionierte repo-lokale `.nupkg`-Quelle ohne Zugangsdaten aufgelöst.
- **Plattformbewusste Neustartabstraktion:** IIS/ANCM- und systemd-Neustartmodelle sind als
  maschinenunabhängige Pläne hinter derselben Orchestrierung prüfbar.

### Bekannte ausstehende externe Verifikationen

- Der reale Update-Nachweis wird nicht in diesem Schritt erzeugt: Nach Owner-Merge entsteht
  zunächst das installierte Pre-Release; die nicht-zirkuläre reale Aktualisierung dieses
  Pre-Releases auf ein späteres Stable-Release bleibt externer Restnachweis der folgenden
  Milestones beziehungsweise Schritt 19.
- Der reale nächtliche Self-Update-Betrieb auf der produktiven Testinstallation beginnt
  erst nach Berechtigung durch die einheitliche Client-Sicherheit und reale Installation.

## Unveröffentlicht — Schritt 1: Auslieferungs- und Betriebsgrundgerüst mit Health

### Neu

- **Grundgerüst der Anwendung** (.NET `net10.0`, Blazor Server): Start ohne vorkonfigurierte
  Secrets, idempotente und transaktionierte SQLite-Migration der Betriebsdatenhaltung,
  anonymer `/health`-Endpunkt mit Status, Paketversion, Commit-SHA und Datenbankzustand.
- **Loopback-only-Standardbindung** (`127.0.0.1`/`::1`, Port 5080); eine bewusste LAN-Bindung
  erfordert eine dokumentierte Konfigurationsentscheidung und erzeugt sichtbare Warnhinweise
  in Betriebsausgabe und Installationsdokumentation.
- **CI mit verbindlichen Pflichtcheck-Kontexten** `pr-static-quality`, `pr-build-test`,
  `pr-security-scan`, `pr-package-smoke`; Build, netzunabhängige Tests mit Coverage-Gate,
  Abhängigkeits-Sicherheitsprüfung inklusive transitiver Pakete, reproduzierbare Paketierung
  und Smoke-Ausführbarkeit.
- **Versionierte Windows-/Linux-Pakete** (self-contained, ohne SDK auf dem Zielsystem lauffähig)
  bereits als Artifacts in jedem Draft-PR — mit vollständiger paketinterner
  `release-metadata.json` (Schema-Version, Produktname, Version, Commit-SHA, Build-UTC,
  Runtime-Identifier, Paketformat, Update-Kanal) und denselben Installations-/Update-Skripten
  wie spätere Release-Assets.
- **`update.json`-Vertrag** (msTools.Updater-GitHub-Quelle, verbindlich gegen
  msTools.Updater 0.11.0-rc.8 verifiziert): schema-geprüfte Manifest-Kandidatenform in
  der Entwicklungs-CI; Generator bricht bei fehlenden oder inkonsistenten Pflichtfeldern
  hart ab (durch Fehlerinjektionstests belegt).
- **Release-Automation**: Pre-Release bei Merge nach `staging`, Stable-Release bei Promotion
  nach `main` (semantic-release, conventional commits; `docs`/`chore`/`plan` ohne Versionsbump).
- **Git-Hooks** (dokumentiert aktivierbar): Schutz geschützter Branches, Qualitätschecks
  gegen unfertige Implementierungen.
- **Erste Installationsanleitung** mit vollständiger Installations-/Dienstbetrieb-Matrix für
  Windows/IIS und Linux/systemd inklusive Watchdog-Einordnung, Reverse-Proxy-/Loopback-Härtung,
  Verifikationsprofilen W/L und redigierter Testinstanz-Fähigkeitenmatrix.

### Bekannte ausstehende externe Verifikationen

- Reale Pre-Release-Erzeugung beginnt mit dem Owner-Merge dieses Milestones.
- Reale Ausführbarkeit der Erstinstallation auf einer sauberen Testinstanz ist der
  Endverifikation (Schritt 19) vorbehalten; die Entwicklungsverifikation auf der lokalen
  Testinstanz (Profil W) erfolgt in diesem Schritt aus CI-Artifacts.
- Profil L (Linux/systemd) existiert noch nicht als reale Umgebung; Linux-Nachweise entstehen
  vorbereitend runnerbasiert in der CI.
