# Umsetzungsplan — Schritt 2

## unbewiesen

- Externer realer Update-Nachweis, IIS-Neustart und produktiver Linux-Dienstbetrieb bleiben ausdrücklich externe Restnachweise.

## kaputt

Keine bekannten.

## unbekannt

Keine offenen fachlichen oder technischen Fragen.

## Systemform und Pflichtstufe

Der Schritt ist Teil eines Dienstes mit Oberflächenanteil. Alle vier Dienstkriterien des Projektplans sind projektweit mit Ja bewertet: unbeaufsichtigte Self-Update-/Betriebsprozesse, zeitabhängige Lock-/Zeitplan-Korrektheit, Wiederanlauf nach Prozessende und mehrgliedrige Wirkung über Release-, Download-, Installations- und Host-Grenzen. Pflichtstufe 1 bleibt maßgeblich; für diesen Schritt sind die ausdrücklich benannten lokalen Nachweise und registrierten externen Restnachweise der zulässige Schrittumfang.

## Scope-Klärung

- Verarbeitungseinheit: betriebslokale SQLite-Datenbank und Update-Arbeitsbereich einer Installation.
- Auslöser: manueller/künftig berechtigter Steuerungsaufruf und konfigurierter automatischer Zeitimpuls; beide gehen in denselben Orchestrierungskern.
- Wirkung: maschinell lesbarer Status/Verlauf, validierter Download sowie kontrolliert gestartete Installation durch `msTools.Updater`.
- Noch nicht vorhandene Objekte: Datenbank, Backup-Verzeichnis und Update-Arbeitsbereich werden ohne Secrets angelegt.
- Scope-Ausschlüsse (durch den Projektplan verbindlich bestätigt): keine öffentliche Update-API, keine Berechtigungsinfrastruktur, kein realer GitHub-Update-Nachweis, keine echte IIS-/Linux-Neustartverifikation.

## Architektur

1. **Betriebskonfiguration**: `Fondslupe:DataDirectory`, `Fondslupe:BackupDirectory`, `Fondslupe:Update:*` bleiben installationslokal konfigurierbar. Wirksame Werte werden relativ zum Datenbereich aufgelöst; keine maschinenlokalen Pfade im Repo.
2. **Persistenzmigrationen**: Migration 2 ergänzt Tabellen für Update-Einstellungen und append-only Update-Verlauf/Audit. Migrationen bleiben transaktional/idempotent.
3. **Backup-Service**: SQLite-Online-Backup in einen Backupbereich mit Manifest, SHA-256, Größe, UTC-Zeit und Migrationen. Restore ausschließlich in ausdrücklich isolierten Zielpfad; Quellbestand wird nie überschrieben.
4. **Updater-Grenze**: `IUpdateOrchestration`/`UpdateOrchestrationService` kapselt `msTools.Updater`. Sie übersetzt Ergebnis-/Fehlercodes in stabile anwendungseigene DTOs, schreibt Verlauf mit Auslöseart (`manual`/`automatic`) und liest Status. Keine HTTP-Endpunkte in Schritt 2.
5. **Release-Quelle**: Produktiv konfiguriert der Host die msTools-GitHub-Quelle exakt auf `martin-stromberg/Fondslupe`. Ein Validator lehnt leere oder fremde Owner/Repository-Werte ab. Tests nutzen ausschließlich lokale Ordner-/Testdouble-Quellen.
6. **Self-Update**: Ein anwendungseigener Hintergrunddienst mit injizierbarem `TimeProvider` prüft Aktivierung, Intervall/Zeitplan und Kanal und ruft denselben Kern. Nach Fehlschlag erfolgt kein Sofort-Retry; erst der nächste planmäßige Impuls. msTools-eigene Hosted Services werden deaktiviert, damit Auslöseart auditierbar ist.
7. **Neustartabstraktion**: Eine kleine Abstraktion beschreibt IIS- und Linux-Dienstneustart plattformbewusst und testbar. Produktiv nutzt `msTools.Updater` seine dokumentierte ANCM-/systemd-Erkennung; es werden keine lokalen Pfade oder Hostnamen eingebaut.

## Akzeptanzszenarien und Testzuordnung

- Persistenz: Start, Datensatz/Migration, erneuter Initialisierungslauf, Inhalt unverändert (2.1).
- Backup/Restore: Backup samt Manifest und Hash, Mutations-/Löschprobe am Backup, Restore in isolierte Datenbank, Quelle unverändert (2.2, 2.9).
- Update-Happy-Path gegen Fake: gültiges `update.json`, passendes RID-Asset, Hash/Größe korrekt; Prüfung, Download und Anwendung als getrennte Zustände sichtbar (2.3, 2.11).
- Mutationen: beschädigtes Manifest, fehlende Pflichtfelder, falsche Release-Quelle/fremdes Repository, falsche Größe/Hash und abgebrochener Download erzeugen stabile Fehlercodes (2.4, 2.10, 2.11).
- Parallelität/Lock/Recovery: zwei gleichzeitige Runs ergeben eine Ausführung und eine Lockablehnung; veralteter Lock wird kontrolliert behandelt; Status/Verlauf übersteht neue Serviceinstanz; Abbruch vor Installation bleibt erklärt (2.4, 2.5).
- Self-Update: deaktiviert kein Impuls; aktivierter Zeitimpuls genau einmal; manueller Lock blockiert automatischen Lauf; Fehler wird auditiert und nicht sofort wiederholt (2.12–2.14).
- Neustartabstraktion: IIS- und Linux-Testdouble liefern abstrakte Strategie ohne lokale Werte (2.8).

## Kettenmatrix für diesen Schritt

| Glied / Übergang | Besitzerrolle | Beobachtbarkeit / Ausfallsignatur | Beweisweg in Schritt 2 | Status |
|---|---|---|---|---|
| Konfiguration → Persistenzmigration | Entwicklung | Migrationstabelle, Datenbankinhalt | Integrationstest Neustart/Idempotenz | geplant |
| Datenbank → Backup-Manifest | Entwicklung | Manifest, SHA-256, Größe | lokaler Backup-Test | geplant |
| Backup → isolierter Restore | Entwicklung | wiederhergestellte Tabellen/Inhalte, Quelle unverändert | lokaler Restore-Test | geplant |
| Fake-Release-Quelle → Orchestrierung | Entwicklung | stabile DTO-Zustände und Fehlercodes | lokale Fixture-/Mutationstests | geplant |
| Orchestrierung → Lock/Status/Verlauf | Entwicklung | SQLite-Verlauf, msTools-Status, Lockfehler | Parallel-/Recovery-Tests | geplant |
| Zeitplan → Self-Update-Kern | Entwicklung | Audit-Auslöseart, genau ein Impuls | kontrollierte Zeittests | geplant |
| Orchestrierung → IIS/Linux-Neustart | späterer externer Betrieb | Host-Neustart/Health | nur Testdouble und Konfigurationsplanung | unbewiesen extern |
| GitHub-Release → reales Update | späterer externer Betrieb | echte Versionsänderung | bewusst nicht in Schritt 2 | unbewiesen extern |

## Fehler-Injektionen

Beschädigtes Manifest, falscher Hash, Download-Abbruch, doppelte Anforderung, Prozessabbruch vor Installation, veralteter Lock und nicht beschreibbarer Update-Arbeitsbereich werden lokal mit Testdoubles/Fixture-Mutationen ausgeführt. Emittentenfehler sind nicht anwendbar (keine Emittentenanbindung). Reale Host-Neustarts sind externe Restnachweise.

## Kalenderzeit-Gatter

Nur beschleunigte/kontrollierte Zeitsteuerung in Integrationstests: deaktiviert kein Impuls, aktiviert genau ein Impuls, Lock verhindert Doppellauf, Fehler kein Sofort-Retry. Mehrtägige reale Kalendergatter sind in Schritt 2 ausdrücklich nicht gefordert.

## Stabilitätsbilanz

Vorhandene `/health`-Tests, Loopback-Tests, Release-Metadaten, Manifesttests und Installer-Smokes müssen grün bleiben. Backup-/Datenbankinhalte und unbeteiligte Konfiguration dürfen durch Fehler-Injektionen nicht verändert werden; Tests verwenden temporäre Verzeichnisse und räumen sie auf.

## Implementierungsschritte

1. Repo-lokale NuGet-Quelle mit `msTools.Updater.0.11.0-rc.8.nupkg` einrichten und Paketreferenz hinzufügen.
2. Betriebs-/Updatekonfiguration, Migrationen und DTOs implementieren.
3. Backup-/Restore-Service implementieren und testen.
4. Update-Orchestrierungsgrenze, Verlauf/Audit, Release-Quellen-Validator und Self-Update-Hintergrunddienst implementieren.
5. Lokale Fake-/Fixture-Tests für Vertrag, Integrität, Locks, Recovery und Zeitplan ergänzen.
6. Installations-/Betriebsdokumentation und Hilfe/README/Release Notes aktualisieren.
7. Lokale dotnet/node-Tests und PR-Checks belegen; externe Restnachweise registrieren.

## Offene Punkte

Keine.
