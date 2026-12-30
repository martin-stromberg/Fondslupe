# Testinstanz-Fähigkeitenmatrix (redigiert)

Diese Matrix beschreibt die Fähigkeiten der abstrakt bezeichneten Testinstanz **ohne
Infrastrukturdetails** (keine Pfade, Hostnamen, Zugänge, IP-Adressen). Sie ist die
öffentlich zulässige Form der Betreiberangaben; die konkreten technischen Werte bleiben
maschinenlokal in der stehenden Umgebungsbeschreibung der Entwicklungsmaschine.

Stand: 2026-12-29 (erste externe Nutzung im Rahmen von Schritt 1).

| Fähigkeit | Status | Nachweis/Grund |
|---|---|---|
| Windows/IIS-Betriebsfähigkeit (Profil W) | **vorhanden** | IIS-Site mit eigenem Anwendungspool ist betreiberseitig eingerichtet und antwortet vor dem ersten Deployment erwartungsgemäß mit „Verzeichnis leer" (HTTP 403.14) — der dokumentierte Ausgangszustand |
| Linux-Dienstfähigkeit (Profil L) | **nicht vorhanden** | Eine Linux-Zielinstallation ist entschieden, aber noch nicht aufgebaut; systemd-Nachweise bleiben externe Muss-Voraussetzung (registriert in `pending-verification.md` des Projektverzeichnisses) und werden vorbereitend durch CI-Runner-Smoke-Tests (Linux) überbrückt — kein Ersatz für die Profil-L-Endverifikation |
| Headless-HTTP-Sichtprüfung | **vorhanden** | `curl`/Headless-HTTP-Prüfungen gegen die Loopback-Adresse der Testinstanz sind durchführbar; dies ist ausdrücklich nur ein HTTP-Nachweis |
| Echte Browserbedienung mit Rendering | **unbewiesen / nicht nachgewiesen** | Für spätere UI-Schritte relevante interaktive oder headless Browserbedienung mit Rendering wurde nicht nachgewiesen; `curl` ist keine Browserbedienung. Externe Muss-Voraussetzung, registriert in `pending-verification.md`, Verifikation spätestens vor den UI-Schritten 16–18 |
| Ausreichende Kalenderlaufzeit für lange Gatter | **eingeschränkt / nicht zugesichert** | Gemeinsam genutzter Desktop: Sleep/Neustart/Windows-Update sind Normalfall und können lange Gatter unterbrechen. Externer Risiko-/Muss-Restpunkt, registriert in `pending-verification.md`; bis zu den Kalendergatter-Schritten ist eine belastbare Laufzeit, alternative Betriebsumgebung oder dokumentierte Rücksetzregel erforderlich |
| Prozessbezogene Egress-Beobachtung ohne Administratorrechte | **unbekannt** | Noch nicht benötigt in Schritt 1 (kein externer Fachverkehr); wird vor dem ersten Adapter-Schritt verifiziert — bis dahin externe Muss-Voraussetzung |
| Fehlerdomänenunabhängiger Kontroll-Webhook-Empfänger | **nicht eingerichtet** | Wird für die Betriebsüberwachung (Schritt 10) benötigt; externe Muss-Voraussetzung, nicht als vorhanden angenommen |
| Automatisierter Installationsweg aus CI-Artifacts | **vorhanden** | `Install-Fondslupe.ps1` wird in Schritt 1 auf der Testinstanz ausgeführt (Entwicklungsverifikation) |

## Umgang mit fehlenden Fähigkeiten

Fähigkeiten mit Status `nicht vorhanden`, `nicht eingerichtet`, `unbekannt`,
`unbewiesen / nicht nachgewiesen` oder `eingeschränkt / nicht zugesichert` werden
**nicht als vorhanden angenommen**. Sie werden als externe Muss-Voraussetzungen in
`pending-verification.md` bzw. `blocked.md` des Projektverzeichnisses geführt und erst
nach realem Nachweis als vorhanden behandelt.
