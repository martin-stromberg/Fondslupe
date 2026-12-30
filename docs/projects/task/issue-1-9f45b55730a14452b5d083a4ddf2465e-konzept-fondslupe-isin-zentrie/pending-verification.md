# Ausstehende externe Verifikationen

| Schritt | Akzeptanzkriterium | Fehlende Voraussetzung | Verantwortlicher Verifikationsschritt | Status | Nachweis / Entscheidung |
|---------|--------------------|------------------------|----------------------------------------|--------|--------------------------|
| 1 | 1.14 (Teilaspekt) | Einmalige elevated Betreiberhandlung: IIS-Pool-Stopp/Start und Site-Deployment des CI-Artifacts unter realer IIS-Konfiguration der Testinstanz (Entwicklungssitzung nicht elevated; Windows-sudo deaktiviert). Alle übrigen Installationsschritte sind real bestanden (s. test-results.md Schritt 1). | Vor erstem produktiven Update-Zyklus, spätestens vor Schritt mit Betriebsüberwachung | offen | Befund dokumentiert in test-results.md des Schritt-1-Verzeichnisses |
| 1+ | Profil-L-Endverifikation | Linux-Zielinstallation (systemd) ist entschieden, aber noch nicht aufgebaut; CI-Linux-Smoke-Tests überbrücken vorbereitend, ersetzen aber nicht die Endverifikation. | Bei Aufbau der Linux-Zielinstallation | offen | test-instance-capabilities.md |
| Adapter-Schritte | Egress-Beobachtung | Prozessbezogene Egress-Beobachtung ohne Administratorrechte — Machbarkeit noch unbekannt. | Vor dem ersten externen Fachadapter-Schritt | offen | test-instance-capabilities.md |
| 10 | Kontroll-Webhook | Fehlerdomänenunabhängiger Kontroll-Webhook-Empfänger nicht eingerichtet. | Schritt 10 (Betriebsüberwachung) | offen | test-instance-capabilities.md |

Externe Restnachweise werden vor dem Merge des betroffenen Schritts einzeln ergänzt und nach realem Nachweis als geschlossen markiert.
