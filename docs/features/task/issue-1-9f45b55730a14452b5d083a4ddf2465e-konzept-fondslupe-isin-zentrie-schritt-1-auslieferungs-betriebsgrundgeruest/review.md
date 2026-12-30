# review.md — Schritt 1 (Anforderungs-/Lieferumfang-Review)

Datum: 2026-12-30. Geprüft: requirement.md (18 AK aus Projektplan Zeilen 421–443) gegen Lieferumfang.

## Stand je Akzeptanzkriterium

| AK | Stand | Nachweis |
|---|---|---|
| 1.1 Solution/Projektgerüst net10.0, Blazor Server, SQLite | erfüllt | `Fondslupe.slnx`, src/tests, Build grün |
| 1.2 `/health` ohne Auth mit status/version/commitSha/database/utcNow | erfüllt | E2E + installierte CI-Instanz |
| 1.3 CI-Pflichtchecks (static/build-test/security/package-smoke) + Fehlerinjektion | erfüllt | PR #3 4/4 grün; PR #4 Injektion rot, Cleanup erfolgt |
| 1.4 Migrationen eingespielt + schema_migrations/operational_meta | erfüllt | E2E DB-Inspektion |
| 1.5 Loopback-Standardbindung | erfüllt | netstat lokal + installierte Instanz |
| 1.6 Warnung bei Non-Loopback | erfüllt | Log-Warnung getestet |
| 1.7 Wiederanlauf nach Kill | erfüllt | E2E UP2 |
| 1.8 Packaging mit release-metadata.json (Pflichtfelder) | erfüllt | CI-Artifact validiert durch Installer |
| 1.9 Repo-Hygiene (keine Infrastrukturinhalte) | erfüllt | Konventionstest + CI-Scan |
| 1.10 Pinning net10.0/SDK 11.0.101/Node 24 | erfüllt | global.json, CI-Workflows |
| 1.11 Loopback + dokumentierte LAN-Warnung + Listener-Kontrolle | erfüllt | Docs + Tests + E2E |
| 1.12 Erster Commit, Draft-PR gegen staging, Project „In Arbeit" mit PR-Verweis | erfüllt | PR #3, Project #6 synchronisiert |
| 1.13 CI erzeugt versionierte win/linux-Pakete + Manifest-Kandidat + gleiches Installskript | erfüllt | Artifact-Run 52646513138 |
| 1.14 Entwicklungsverifikation aus CI-Artifact über dokumentierten automatisierten Installationsweg | **teilweise erfüllt** | Installation/Update/Smoke/Backup real bestanden; IIS-Pool-Steuerung ausstehend (Rechtebefund, s. test-results.md) — ehrlich als offen deklariert, kein ad-hoc-publish verwendet |
| 1.15 Installations-/Betriebsmatrix Windows/Linux acht Spalten | erfüllt | docs/installation/installation.md |
| 1.16 Redigierte Fähigkeitenmatrix vor erster externer Nutzung | erfüllt | test-instance-capabilities.md (Stand vor Deployment) |
| 1.17 Verifikationsmatrix Profil W/L + Primärprofil Kalendergatter | erfüllt | verification-profiles.md |
| 1.18 update-manifest.json mit Runtime/Assets/SHA-256/Größen + Schema-/Generatorprüfung + Fehlerinjektion | erfüllt | Node-Tests 13/13 inkl. Negativfälle; release.yml erzeugt Manifest |

## Abweichungen von Plan/Prozess

- Unteragenten waren in dieser Umgebung nicht startbar; alle Lifecycle-Schritte wurden im Hauptthread ausgeführt und die Artefakte vollständig geschrieben.
- Zwischenfall Probebranch (s. test-results.md) — korrigiert, keine Restwirkung.
- AC 1.14 Teilaspekt IIS-Pool ausstehend — externe Muss-Voraussetzung (einmalige elevated Betreiberhandlung).

## Entscheidungsempfehlung

Schritt 1 ist bis auf den ehrlich deklarierten IIS-Pool-Teilnachweis abnahmereif. Der offene Teilaspekt ist betreiberseitig begründet (Rechte), nicht produktseitig; er blockiert den Projektfortschritt nicht, muss aber in `pending-verification` überführt und vor Produktivbetrieb geschlossen werden.
