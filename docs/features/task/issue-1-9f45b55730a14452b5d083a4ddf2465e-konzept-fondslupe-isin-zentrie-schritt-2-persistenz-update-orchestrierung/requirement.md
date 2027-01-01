# Anforderung: Schritt 2 — Persistenter Kopfkern und Update-Orchestrierung

Anforderungstyp: Feature-Wunsch  
Herkunft: Projektplan, Schritt 2, einschließlich projektübergreifender Gates und Verifikationsgrundsätze

## unbewiesen

- Reale GitHub-Release-Updates, echte IIS-/Linux-Neustarts und langlaufende Kalenderzeit sind in diesem Schritt ausdrücklich nicht lokal beweisbar und bleiben externe Restnachweise.

## kaputt

Keine bekannten Ausgangsmängel; Schritt 1 ist als gemergter Stand vorgegeben.

## unbekannt

Keine zusätzlichen Unbekannten über die im Projektplan benannten externen Voraussetzungen hinaus.

## Ausgangslage

Schritt 1 liefert eine .NET-10/ASP.NET-Core-Anwendung mit SQLite-Initialisierung, `/health`, Paketierung, Windows-/Linux-Installationsweg, CI-Pflichtchecks und dem verifizierten `update.json`-Release-Manifestvertrag. Ziel-Framework, SDK- und Node-Pinning bleiben unverändert.

## Ziel

Ein kopfloser, persistenter Betriebskern stellt idempotente SQLite-Migrationen, Export/Backup/Restore in isolierte Wiederherstellungsdatenbanken sowie eine anwendungseigene Update-Orchestrierung bereit. Diese kapselt `msTools.Updater` 0.11.0-rc.8 hinter einer klaren Anwendungsgrenze. Release-Prüfung zielt eindeutig auf GitHub-Releases von `martin-stromberg/Fondslupe`; lokale Tests verwenden nur gefälschte, vertragsgleiche Release-Quellen. Einstellungen, Zustände, Fehler, Lock-Verhalten und Verlauf sind maschinell lesbar und überleben Prozessneustarts. Ein konfigurierbares automatisches Self-Update nutzt denselben Orchestrierungskern wie manuelle Auslösungen, auditiert die Auslöseart und verhindert Wiederholungsschleifen sowie Doppelinstallationen. Es wird keine ungeschützte produktive Update-Steuerungs-API eingeführt.

## Verbindliche Akzeptanzkriterien

- 2.1 SQLite-Persistenz überlebt Neustarts; Migrationen sind idempotent und zerstören keine Betriebsdaten.
- 2.2 Export-/Backupweg ist verfügbar und dokumentiert; exportierter Stand kann wieder eingelesen oder zur Wiederherstellung genutzt werden.
- 2.3 Update-Orchestrierung stellt Release-Prüfung, Download und Anwendung als getrennte Zustände dar und übersetzt Bibliotheksfehler stabil maschinell lesbar.
- 2.4 Integritätsfehler, beschädigte Downloads, parallele Anforderungen und hängende/veraltete Locks erzeugen kontrollierte Fehler statt stiller oder doppelter Installation.
- 2.5 Update-Einstellungen und Verlauf überleben Prozessneustart; Abbruch vor Installation erzeugt keine halb installierte unerklärte Anwendung.
- 2.6 Kein vorgezogener realer Update-Nachweis; nur lokale Fakes, realer Nachweis wird registriert.
- 2.7 `msTools.Updater` ist reproduzierbar aus versionierter repo-lokaler `.nupkg`-Quelle ohne Zugangsdaten auflösbar.
- 2.8 Plattformbewusste Neustartabstraktion für IIS- und Linux-Dienstbetrieb ist per Host-Testdouble prüfbar und frei von maschinenlokalen Pfaden/Hostnamen/Zugangsdaten.
- 2.9 Backup/Restore ist eine geschlossene lokale Kette mit Integritäts-/Manifestdaten, unverändertem Backup bei Update-/Löschtests und Restore nur in isolierte Datenbank.
- 2.10 Release-Quelle ist eindeutig GitHub-Releases des Fondslupe-Repos; falsche Quelle/fremdes Repo wird abgelehnt.
- 2.11 Gefälschte Quelle bildet exakt `update.json` mit `version`, `releaseNotes`, `publishedAt`, `assets` und Asset-Pflichtfeldern ab; positive/mutierte Fixtures beweisen Assetwahl, Hashprüfung und Ablehnung inkonsistenter Pflichtfelder.
- 2.12 Automatisches Self-Update ist installationslokal in Aktivierung, Zeitplan und Kanal (`prerelease`/`stable`) konfigurierbar; deaktiviert entsteht kein automatischer Impuls.
- 2.13 Zeitimpuls und manuelle Auslösung verwenden denselben Kern inklusive Prüfung, Integrität, Lock und Verlauf; gleichzeitige Ausführung wird gesperrt und automatische Läufe sind mit Auslöseart auditiert.
- 2.14 Fehlgeschlagener automatischer Lauf erzeugt stabilen maschinell lesbaren Fehler ohne sofortige Wiederholung; Anwendung bleibt betriebsbereit und Fehler ist in Status/Verlauf sichtbar.

## Betriebsnachweise und Grenzen

Fehler-Injektionen: beschädigtes Manifest, falscher Hash, Download-Abbruch, doppelte Anforderung, Prozessabbruch vor Installation, veralteter Lock, fehlende Schreibrechte. Zeitimpuls mit kontrollierter/beschleunigter Zeit genau einmal; keine reale mehrtägige Kalenderzeit in diesem Schritt. Emittenten-Fehler sind nicht anwendbar, weil noch keine Emittentenanbindung existiert. Öffentliches Repository bleibt frei von lokalen Pfaden, Hostnamen, Zugängen und Testinstanzdetails.
