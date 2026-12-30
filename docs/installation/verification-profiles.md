# Verifikationsprofile W und L

Die Endverifikation der Installations-/Dienstbetrieb-Matrix erfolgt auf zwei abstrakt
bezeichneten Profilen. Die konkrete Zuordnung zu Betreiberumgebungen bleibt redigiert in
den externen Verifikationsunterlagen und wird nicht im Repository dokumentiert.

## Zuordnung

| Profil | Artefakt | Betriebsform |
|---|---|---|
| **Profil W** | `Fondslupe-v<version>-win-x64.zip` | Windows/IIS (ASP.NET Core Module, in-process) |
| **Profil L** | `Fondslupe-v<version>-linux-x64.zip` | Linux/systemd-Dienstbetrieb |

## Nachweisverteilung

| Nachweis | Profil W | Profil L |
|---|---|---|
| Frische Installation nach öffentlicher Anleitung aus versioniertem Paket | erforderlich | erforderlich |
| Neustart-Nachweis (kontrollierter Stop/Start mit erneutem `/health`) | erforderlich | erforderlich |
| Update-Rückkehr-Nachweis (fehlschlagendes Update rollt aufs letzte funktionierende Paket zurück) | erforderlich | erforderlich |
| Reverse-Proxy-/Loopback-Härtung (Listener-Kontrolle, keine Wildcard-Exposition) | erforderlich | erforderlich |
| Watchdog-Nachweis (außerprozessuale Sonde + Webhook) | erforderlich ab Schritt 10 | erforderlich ab Schritt 10 |
| Smoke-Tests (`/health`, Paketversion, Migration, später Probe-Frische/Scope-Negativprobe) | erforderlich | erforderlich |
| Lange Kalenderzeit-Gatter (72h/108h späterer Schritte) | nur auf dem benannten Primärprofil | nur auf dem benannten Primärprofil |

## Primärprofil für Kalendergatter

Das Primärprofil für lange Kalenderzeit-Gatter wird spätestens in dem Schritt benannt,
der das erste zeitliche Gatter einführt (voraussichtlich Schritt 9/10). Bis dahin gilt:
Profil W ist die lokale Testinstanz und damit die vorläufige Verifikationsplattform;
Profil L existiert noch nicht als reale Umgebung (Linux-Zielinstallation noch nicht
aufgebaut) und wird vorbereitend durch CI-Runner-Smoke-Tests überbrückt — ausdrücklich
ohne Ersatzcharakter für die Profil-L-Endverifikation.
