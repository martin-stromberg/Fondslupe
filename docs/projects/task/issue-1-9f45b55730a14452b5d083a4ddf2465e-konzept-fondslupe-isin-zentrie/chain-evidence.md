# chain-evidence.md — Lebendes Kettennachweise-Register

Initiale Kopie des Kettenregisters aus `project-plan.md` vor Beginn von Schritt 1. Alle Glieder und Übergänge starten mit dem Status `unbewiesen`; die Nachweisfelder werden append-only fortgeschrieben. Das Kettenregister im `project-plan.md` bleibt unverändert der Ausgangszustand; die Abnahme verwendet ausschließlich dieses fortgeschriebene Register.

Zulässige Statuswerte: `unbewiesen`, `lokal-vorbewiesen`, `extern-vorbewiesen`, `endbewiesen`, `rueckgefallen`, `entfallen-durch-entscheidung-unbewiesen`. Statusregeln siehe `project-plan.md`, Abschnitt „Lebendes Kettennachweise-Register“.

## Ausgangsmatrix (unveränderte Kopie des Kettenregisters)

| ID | Typ | Glied/Übergang | Besitzerrolle | Beobachtbarkeit und Ausfallsignatur | Realer Beweisweg oder begründete Nichtanwendbarkeit | Status | Schritt |
|---|---|---|---|---|---|---|---|
| A1 | Glied | Konsument fragt Holdings oder Status einer ISIN mit Client-Token an | Konsument/API-Eingang | Kein Audit-/Request-Eintrag oder HTTP-Fehler vor Fachverarbeitung | Integrationstest mit Testclient; reale Smoke-Abfrage auf Testinstanz | unbewiesen | 5 |
| A2 | Übergang | Token, Clientstatus, optionale IP und Scope werden einheitlich geprüft; Zugriff wird auditiert | Sicherheitsinfrastruktur | 401/403, fehlender Audit-Eintrag, verzögerte oder fehlende letzte Nutzung | Sicherheitsintegrationstests mit gültigem, widerrufenem, gesperrtem und falsch berechtigtem Client | unbewiesen | 3 |
| A3 | Glied | Unbekannte ISIN wird als gewünscht registriert; bekannte ISIN wird aus persistentem Bestand gelesen | Fachkern/API | Keine Registrierung, doppelte Registrierung oder falsche Zustandsausgabe | API-/Persistenztests für unbekannt, vorhanden, gesperrt und parallel eintreffende Anfragen | unbewiesen | 5 |
| A4 | Übergang | Erstabruf wird nicht blockierend angestoßen; API antwortet zunächst `pending` | Hintergrundverarbeitung/API | Blockierende Antwort, fehlender Auftrag oder verlorener Auftrag nach Neustart | Integrationstest mit Antwortbarriere und Prozessneustart während des Auftrags | unbewiesen | 7 |
| A5 | Glied | Emittentenerkennung wählt einen unterstützten Adapter oder entscheidet `unsupported` | Adapterverwaltung | Falscher Adapter, keine Erkennung oder fehlende Begründung | Fixture-basierte Erkennungs-/Auswahltests für HSBC und unbekannte Emittenten; dieselbe Vertragsmatrix wird in den späteren Adapter-Schritten für iShares und Spiegelquellen erneut ausgeführt | unbewiesen | 6 |
| A6 | Übergang | Adapter ruft genau die erforderliche Quelle lastschonend ausschließlich über die einzige Emittenten-Egress-Gateway-Stelle ab | Emittenten-Adapter/Egress-Gateway | Mehrfachabrufe, Massenparallelität, alternativer Netzweg, Netzaufruf trotz Master-Aus oder Bot-/Formatfehler | Lokale Aufzeichnung über Gateway-Testdouble; statischer/scanbasierter Ausschluss direkter Netzclients in Adaptern; reale Einzelverifikation zunächst gegen HSBC auf der Testinstanz und später emittentenspezifisch erneut | unbewiesen | 6 |
| A7 | Glied | Quellantwort liegt als Rohbestand mit Format und Metadaten vor | Emittentenquelle/Adapter | Leere, beschädigte, veraltete oder unerwartet geänderte Antwort | Aufgezeichnete Original-Fixtures plus kontrollierte Live-Antwort; keine Netznutzung in CI | unbewiesen | 6 |
| A8 | Übergang | Rohdaten werden in das einheitliche Positionsmodell normalisiert | Adapter/Normalisierung | Fehlende Pflichtfelder, falsche Gewichte, verlorene Quell- oder Teildeckungsangaben | Golden-Fixture-Tests zunächst für HSBC inklusive Positions- und Metadatenvergleich; spätere Adapter ergänzen dieselbe Fixture-Matrix | unbewiesen | 6 |
| A9 | Glied | Pflichtvalidierung bewertet Zeilenzahl, Gewichtssumme und Datenstand | Validierung | Validierung wird übersprungen oder akzeptiert manipulierte Daten | Mutierte Fixtures mit leerer Liste, falscher Summe und altem Stichtag müssen scheitern | unbewiesen | 4 |
| A10 | Übergang | Nur ein validierter Snapshot wird append-only mit Stichtag, Abrufzeitpunkt und Quelle persistiert | Persistenz/Fachkern | Überschreiben, Duplikat, fehlende Historie oder falscher Stichtag | Datenbankintegrationstests mit Vorher/Nachher-Zählung und unverändertem Altsnapshot | unbewiesen | 4 |
| A11 | Glied | Fondszustand wechselt von `pending` zu `available` oder `unsupported`; bei Fehlern bleibt letzter valider Stand lesbar | Zustandsverwaltung | Falsches State-Mapping oder Datenlücke statt `unsupported` | End-to-End-API-Test ohne externes Netz über gesteuerte Adapter-Fixtures | unbewiesen | 7 |
| A12 | Übergang | Konsument ruft später erneut ab und erhält aktuellen Zustand beziehungsweise validierten Snapshot | Konsument/API | Erneute Anfrage löst unzulässigen Massenabruf aus oder liefert veraltete Daten | Wiederholungs-Integrationstest; Cache-/Arbeitsverdichtungsprüfung | unbewiesen | 7 |
| A13 | Glied | Wirkung: maschinell ehrliche Holdings- oder Statusantwort mit Quelle und Validierungsmetriken | API/Konsument | Fehlende Quelle, nicht maschinell lesbarer Zustand oder simulierte Daten | Contract-Test und reale Testinstanz-Verifikation der jeweils ersten unterstützten ISIN; emittentenspezifische Live-Nachweise folgen in den Adapter-Schritten | unbewiesen | 7 |
| B1 | Glied | Kalenderzeitlicher Tagesimpuls erreicht die Aktualisierungsplanung | Hintergrundaktualisierung | Kein Herzschlag oder ausbleibender Tageslauf | Zeitgesteuerte Integrationstests; kalenderzeitbasiertes 72-Stunden-Gatter auf Testinstanz | unbewiesen | 9 |
| B2 | Übergang | Master-Schalter, ISIN-Sperren und Unterstützungszustand filtern die Arbeitsmenge | Funktionssteuerung | Abruf trotz Deaktivierung/Sperrung oder unerwartet leere Arbeitsmenge | Injektion deaktivierter Master-Schalter und gesperrte ISIN; Netz-Double zählt verbotene Zugriffe | unbewiesen | 9 |
| B3 | Glied | Alle angefragten, unterstützten, nicht gesperrten ISIN bilden genau eine tägliche Arbeitsmenge | Hintergrundaktualisierung | Duplikate, fehlende Fonds oder Mehrfachlauf | Datenbankgestützte Tests mit gemischten Zuständen und Neustart vor dem Lauf | unbewiesen | 9 |
| B4 | Übergang | Abrufe laufen lastschonend seriell und höchstens einmal je ISIN und Tag | Emittenten-Schonung | Parallele Massenabfrage oder erneuter Abruf nach Teilerfolg | Zählende HTTP-Testdoubles und Parallelitätsnachweis; keine echten Emittenten in Tests | unbewiesen | 9 |
| B5 | Glied | Jeder Abruf wird normalisiert und validiert oder als Fehler klassifiziert | Adapter/Validierung | Hängender Lauf, unbekannte Fehlerklasse oder stiller Validierungsverzicht | Injektion von Timeout, beschädigter Antwort und Validierungsverletzung | unbewiesen | 9 |
| B6 | Übergang | Bei Erfolg entsteht ein neuer Snapshot; bei Fehler bleibt der letzte valide Snapshot unverändert online | Persistenz/Zustandsverwaltung | Überschreiben durch fehlerhafte Daten oder Verlust des Altbestands | Fixture-Injektion mit Datenbank-Diff vor/nach dem Lauf | unbewiesen | 9 |
| B7 | Glied | Wirkung: `available`/`stale`, Adapter-Gesundheit und Status sind konsistent abfragbar | Betriebs-API/Fachkern | `stale` fehlt nach Frist oder Gesundheitsmeldung bleibt unsichtbar | API-Tests plus kalenderzeitbasierter Betriebsnachweis | unbewiesen | 9 |
| C1 | Glied | Privilegierter betreiberseitiger Ersteinrichtungsweg legt vor der UI einen initialen Client an | Administration/Ersteinrichtung | Ersteinrichtung fehlt, ist entfernt aufrufbar oder ist nicht auditiert | Sicherheitstests des Ersteinrichtungswegs | unbewiesen | 3 |
| C2 | Übergang | System erzeugt opakes 256-Bit-Token und speichert ausschließlich dessen Hash | Client-Sicherheit | Klartext in Datenbank/Log oder schwache Entropie | Persistenz-/Loginspektion und statische Secret-/Musterprüfung | unbewiesen | 3 |
| C3 | Glied | Token ist einmalig sichtbar; Hash, Scopes, IP-Regeln und Status sind persistent verfügbar | Client-Sicherheit/Administration | Wiederholte Klartextanzeige oder implizit vergebene Rechte | Sicherheits- und Persistenztests: erneute Anzeige unmöglich; neue Scopes standardmäßig gesperrt | unbewiesen | 3 |
| C4 | Übergang | Client nutzt Token an HTTP-API oder MCP-Endpunkt | HTTP-/MCP-Oberfläche | MCP akzeptiert andere Regeln oder umgeht Scopes | Gleiche Sicherheitsmatrix für HTTP und MCP mit denselben Clients | unbewiesen | 3 |
| C5 | Glied | Hashvergleich, Sperre, Rotation, IP und Scope werden bei jeder Anfrage erneut geprüft | Sicherheitsinfrastruktur | Widerruf wirkt verzögert oder alter Token bleibt gültig | Injektion sofortiger Widerruf/Rotation während aktiver Nutzung | unbewiesen | 3 |
| C6 | Übergang | Ausführung erzeugt Audit mit Client-Identität, Zeitpunkt und Endpunkt sowie letzte Nutzung | Auditierung | Lücken im Audit oder falsche Client-Zuordnung | Audit-Abgleich für erlaubte und abgelehnte Zugriffe; UI-Sicht später | unbewiesen | 3 |
| C7 | Glied | Wirkung: berechtigter Client erhält Daten/Steuerung, unberechtigter Client wird sofort abgelehnt | API/MCP | Scope-Eskalation oder widersprüchliches Verhalten zwischen HTTP und MCP | Berechtigungsmatrix-End-to-End-Tests und Testinstanz-Smoke | unbewiesen | 3 |
| C8 | Glied | Administrator verwaltet bestehende Clients in der UI: anlegen, umbenennen, sperren, entsperren, löschen, rotieren, Scopes/IP pflegen | Administrations-UI | Verwaltungsaktion fehlt oder ist nicht nachvollziehbar | Browser-/Integrationstests der vollständigen Client-Verwaltung | unbewiesen | 17 |
| C9 | Übergang | UI-Aktion nutzt denselben Sicherheitskern wie Ersteinrichtung und API-Prüfung und persistiert Zustand sowie Audit | Administrations-UI/Sicherheitsinfrastruktur | Parallellogik oder divergierende Berechtigungsregeln | Vergleichstests der Ersteinrichtungs-, UI-, HTTP- und MCP-Pfade | unbewiesen | 17 |
| C10 | Glied | Wirkung: geänderte Client-Rechte, Sperrung oder Rotation wirken sofort und sind mit letzter Nutzung sichtbar | API/MCP/UI | Verzögerte Wirkung oder falsche Nutzungsanzeige | End-to-End-Wechsel von Freischaltung, Rotation und Widerruf ohne Tokenwechsel beziehungsweise mit sofortigem Alt-Token-Verlust | unbewiesen | 17 |
| D1 | Glied | Besucher ruft die UI bei leerer Benutzerdatenbank auf | UI-Bootstrap | Keine Umleitung oder ungeschützter Zugriff | Browser-/Integrationstest mit leerer Datenbank | unbewiesen | 16 |
| D2 | Übergang | Aufruf wird auf einmaliges Registrierungsformular geführt | UI-Bootstrap | Registrierung bleibt nach Erstbenutzer erreichbar | Parallelitäts- und Wiederaufruf-Tests | unbewiesen | 16 |
| D3 | Glied | Erster registrierter Benutzer wird Administrator; öffentliche Registrierung schließt dauerhaft | Benutzerverwaltung | Zwei Administratoren durch Parallelanlage oder weiterhin offene Registrierung | Race-Test und Direktaufruf der Registrierungsroute nach Abschluss | unbewiesen | 16 |
| D4 | Übergang | Administrator legt weitere Benutzer an; Benutzer melden sich interaktiv per Cookie an | Benutzerverwaltung/Authentifizierung | Benutzer kann sich nicht anmelden oder Client-/Benutzerwelten vermischen sich | UI-/Authentifizierungstests; Prüfung, dass Clients keine Benutzerkonten besitzen | unbewiesen | 16 |
| D5 | Glied | Wirkung: geschützte UI ist nur angemeldeten Benutzern zugänglich | UI | Geschützte Routen sind anonym erreichbar oder Cookie-Sitzung instabil | Browserbasierte UI-Tests ohne externe Netznutzung | unbewiesen | 16 |
| E1 | Glied | Administrator betätigt Master-Schalter oder verwaltet eine ISIN | Administration | Bedienung fehlt oder irreversible Aktion ohne Bestätigung | UI-Tests mit Bestätigungs- und Abbruchpfaden | unbewiesen | 17 |
| E2 | Übergang | Aktion wird persistent und nachvollziehbar gespeichert | Funktionssteuerung/Persistenz | Zustand geht nach Neustart verloren | Persistenztest mit Anwendungsneustart | unbewiesen | 17 |
| E3 | Glied | Master-Aus, Sperrung oder Löschung liegt als eindeutiger fachlicher Zustand vor | Fachkern | Mehrdeutige oder widersprüchliche Zustände | Zustandsmatrixtests für aktiv/inaktiv, gesperrt, gelöscht, unsupported/stale | unbewiesen | 9 |
| E4 | Übergang | Hintergrundlauf und API setzen den Zustand an der einzigen Emittenten-Egress-Gateway-Stelle durch | Hintergrundverarbeitung/API/Egress-Gateway | Abruf trotz Master-Aus/Sperre, alternativer Netzweg oder Auslieferung gesperrter Daten | Gateway-Double beweist null Emittentenabrufe; statischer/scanbasierter Architekturtest schließt direkte Adapter-Netzwege aus; API-Matrix beweist Lesbarkeit beziehungsweise Sperrung; prozessbezogene Egress-Beobachtung auf Testinstanz soweit ohne Adminrechte sicher möglich | unbewiesen | 9 |
| E5 | Glied | Wirkung: gespeicherte Daten bleiben bei Master-Aus lesbar; gesperrte ISIN liefern nichts aus; bestätigte Löschung entfernt Historie hart, auditiert das Löschereignis und verändert vorhandene Backups nicht | API/UI/Audit/Backup | Falsches Sperr- oder Löschverhalten, fehlender Lösch-Audit-Eintrag oder rückwirkend verändertes Backup | Ende-zu-Ende-Test mit vorher vorhandener Historie, Datenbank-Diff, Audit-Abgleich und Hash-/Inhaltsvergleich eines vorher erzeugten Backups | unbewiesen | 17 |
| F1 | Glied | Emittentenerkennung oder Quellensuche endet in `unsupported` | Fachkern/Adapterverwaltung | Fehler wird als temporärer `pending` oder `stale` maskiert | Fixture-/Erkennungstest mit unbekanntem Emittenten | unbewiesen | 12 |
| F2 | Übergang | System entscheidet dedupliziert, ob ein Adapter-Issue erstellt werden soll | Issue-Automatik | Doppelte Issues oder fehlende Idempotenz | Tests mit wiederholtem unsupported-Ereignis und simulierter bestehender Issue-Suche | unbewiesen | 12 |
| F3 | Glied | Beschränktes GitHub-Token wird ausschließlich aus maschinellen Secrets gelesen | Betriebskonfiguration/Issue-Automatik | Token im Repository/Log oder fehlende Secret-Konfiguration | Repository-/Logscan und Secret-Fehlinjektion ohne echten Tokenwert | unbewiesen | 12 |
| F4 | Übergang | Dienst erstellt beziehungsweise aktualisiert das Adapter-Issue im eigenen Repository | GitHub-Integration | GitHub-Fehler blockiert die Fachantwort oder erzeugt Endlosschleife | Lokales GitHub-Testdouble mit 401/403/500/Timeout; reale kontrollierte Verifikation nach Secret-Bereitstellung | unbewiesen | 12 |
| F5 | Glied | Wirkung: Konsument erhält weiterhin ehrliches `unsupported`; Issue-Referenz ist intern/administrativ nachvollziehbar | API/Betrieb | Keine Antwort wegen Issue-Fehler oder fehlende Nachvollziehbarkeit | End-to-End-Test: GitHub-Ausfall ändert nicht die Zustandsantwort; reale Issue-Erstellung später | unbewiesen | 12 |
| G1 | Glied | Administrator oder berechtigter MCP-Client löst Statusabfrage, Release-Prüfung oder Update aus | UI/MCP | Steuerung ohne Berechtigung oder nicht nachvollziehbar | Berechtigungsmatrix mit `update:control` und abgelehnten Scopes | unbewiesen | 3 |
| G2 | Übergang | Dieselbe Token-/Scope-Infrastruktur autorisiert und auditiert den Update-Zugriff | Sicherheitsinfrastruktur/Auditierung | MCP-Parallelwelt oder fehlende Auditierung besonders bei update-auslösenden Zugriffen | HTTP/MCP-Vergleichstest und Audit-Diff | unbewiesen | 3 |
| G3 | Glied | Anwendungseigene Update-Orchestrierung nimmt den Auftrag entgegen | Update-Orchestrierung | Parallele Updates, hängender Zustand oder fehlende Downtime-Entscheidung | Orchestrierungstests mit Lock, Reset und gleichzeitigen Anfragen | unbewiesen | 2 |
| G4 | Übergang | `msTools.Updater` prüft ausdrücklich die GitHub-Releases des Fondslupe-Repos, lädt ein passendes Artefakt und prüft Integrität | Update-Integration | Falsche Release-Quelle, falsches Asset, Hash-Mismatch oder nicht verifizierter Download | Lokale Update-Fakes mit beschädigtem Manifest/Download; reale Verifikation auf Testinstanz nach der nicht-zirkulären Pre-Release- zu Stable-Release-Sequenz | unbewiesen | 2 |
| G5 | Glied | Kontrollierter Anwendungsneustart installiert die geprüfte Version | Update-Integration/Betrieb | Datenverlust, fehlgeschlagener Neustart ohne Fehlerzustand oder unkontrollierte Unterbrechung | Testinstanz-Update von einer bekannten Vorversion auf eine bekannte Zielversion; vorher keine Produktivstörung, da kein Produktivsystem existiert | unbewiesen | 19 |
| G6 | Übergang | Nach dem Neustart sind Health, Update-Status, Verlauf und Audit verfügbar | Betrieb/Update-API | Anwendung startet nicht oder Verlauf ist leer | Smoke-Nachweis auf Testinstanz sowie persistente Verlaufstests | unbewiesen | 19 |
| G7 | Glied | Wirkung: Update ist über UI/MCP steuerbar und in UI sichtbar | UI/MCP/Update | UI zeigt anderen Stand als Orchestrierung oder MCP fehlt | Ende-zu-Ende-Nachweis mit berechtigtem Client und UI-Sichtprüfung | unbewiesen | 18 |
| G8 | Glied | Der installationslokal konfigurierte zeitgesteuerte Impuls des automatischen Self-Updates löst ohne manuelle Aktion Release-Prüfung und Update-Anwendung über denselben Orchestrierungskern aus | Update-Orchestrierung/Zeitsteuerung | Impuls fehlt trotz Aktivierung, Impuls trotz Deaktivierung, Doppelausführung oder Wiederholungsschleife nach Fehlschlag | Kontrollierte Zeitsteuerung im Integrationstest in Schritt 2; reale nächtliche Beobachtung auf der produktiven Installation ab Schritt 8, fortgeschrieben über die Folgemilestones | unbewiesen | 2 |
| H1 | Glied | Sonde startet selbstausgelöst im geplanten Intervall | Betriebsüberwachung | Ausbleibender Sondenherzschlag | Lokale Zeitsteuerungstests; 72-Stunden-Kalendergatter auf Testinstanz | unbewiesen | 10 |
| H2 | Übergang | Sonde prüft die kritische Kette nicht-invasiv und ohne zusätzliche Emittentenlast | Betriebsüberwachung/Testkanal | Sonde erzeugt Massenabrufe oder verfälscht Fachdaten | Test mit zählendem Quell-Double; Prüfung, dass nur markierte Testdaten entstehen | unbewiesen | 10 |
| H3 | Glied | Sonde schreibt oder beobachtet ein eindeutig markiertes Ergebnis | Betriebsüberwachung/Persistenz | Testdaten erscheinen als echte Fondsdaten oder werden nicht bereinigt | Datenbankprüfung auf Markierung/Bereinigung und Unsichtbarkeit für fachliche Auswertungen | unbewiesen | 10 |
| H4 | Übergang | Anwendungsinterne Frischebewertung und der vom Anwendungsprozess unabhängige installationsseitige Watchdog erkennen ausbleibende Sondenergebnisse beziehungsweise `/health`-Ausfälle innerhalb der Alarmtoleranz und erzeugen beziehungsweise versenden einen nachvollziehbaren Operational-Alert | Alarmierung/Watchdog/Persistenz | Kein Alarmdatensatz beim Ausbleiben, nur flüchtige Logzeile, kein unabhängiger Nachweis bei Prozess-/Host-Ausfall oder Daueralarm nach Wiederherstellung | Injektion unterdrückter Sonde sowie kontrolliert beendeter Anwendungsprozess; innerhalb von 45 Minuten muss ein `active`-Alarmdatensatz beziehungsweise Watchdog-Alarm entstehen, über den konfigurierten HTTPS-Webhook aktiv zugestellt werden und per unabhängigem, fehlerdomänengetrenntem Kontroll-Webhook-Empfänger nachweisbar sein | unbewiesen | 10 |
| H5 | Glied | Wirkung: der Betreiber erhält den Alarm aktiv über den konfigurierten HTTPS-Webhook, kann ihn über `operations:read`-API und spätere UI einsehen, mit `operations:control` über API, MCP oder UI quittieren und dessen automatische Rücksetzung nach erfolgreichem Sondenlauf nachvollziehen | Betreiber/Monitoring | Stillstand bleibt unsichtbar, passive Ablage wird als Empfang verwechselt, Alarm ist nicht wieder abrufbar, Quittierung ist maschinell unmöglich oder Rücksetzung ist unerklärt | Empfangsnachweis ausschließlich durch erfolgreichen aktiven Webhook-Empfang beim fehlerdomänenunabhängigen Kontroll-Webhook-Empfänger mit Zustellungsstatus, Alert-ID und Korrelation; passive Ablage allein gilt nicht; Rücksetzung auf `resolved` durch den nächsten validen Sondenerfolg | unbewiesen | 10 |
| I1 | Glied | Pull Request beziehungsweise Merge auf geschützten Zielbranch liegt vor | Repository-Prozess | Direktpush oder ungeprüfter Merge möglich | GitHub-Branch-/Workflow-Nachweis im finalen Integrationsschritt | unbewiesen | 19 |
| I2 | Übergang | CI führt Formatierung, Sicherheitsprüfung, Build, netzunabhängige Tests sowie reproduzierbare Paketierung aus und stellt versionierte Windows-/Linux-Pakete bereits im Draft-PR als GitHub-Actions-Artifacts bereit | CI | Fehlerhafter Check wird ignoriert, Tests benötigen Netz oder Entwicklungsverifikation nutzt ad-hoc kopierte Build-Ausgaben | Workflow-Nachweis mit absichtlich fehlschlagendem Test in einem kontrollierten Probebranch oder lokaler Reproduktion; Artefakt-/Run-Nachweis im Draft-PR | unbewiesen | 1 |
| I3 | Glied | Versionierte Windows- und Linux-Artefakte entstehen reproduzierbar und besitzen dieselben Paketmetadaten sowie dasselbe Installations-/Update-Skript in CI-Artifact- und Release-Asset-Form | Release-Automation | Fehlende oder nicht ausführbare Pakete oder divergierende Entwicklungs-/Release-Paketformate | Download und Start der CI-Artefakte auf entsprechenden Testlaufzeiten beziehungsweise abstrakter Testinstanz; später Vergleich mit Release-Assets | unbewiesen | 1 |
| I4 | Übergang | Pre-Release beziehungsweise Stable-Release wird mit Windows-/Linux-Assets, paketinterner `release-metadata.json` und veröffentlichtem `update.json` inklusive Runtime-Zuordnung, Asset-URLs, SHA-256 und Größen veröffentlicht (Amendment 2026-12-30: verbindlicher verifizierter Vertrag `update.json` mit `version`, `releaseNotes`, `publishedAt`, `assets` sowie je Asset `platform`, `runtimeIdentifier`, `assetName`, `assetUrl`, `sha256`, `sizeBytes`; die Feldstruktur wurde gemäß der im Plan geforderten Vorab-Verifizierung gegen `msTools.Updater` 0.11.0-rc.8 ermittelt und präzisiert den ursprünglich angenommenen Dateinamen `update-manifest.json`) | Release-Automation | Release ohne Assets/Metadaten, fehlendes Update-Manifest, falsche Runtime-Zuordnung, Hash-/Größen-Inkonsistenz oder falsche Kennzeichnung | Lokale Schema-/Generatorprüfung in Schritt 1; reale GitHub-Release-Prüfung einschließlich Manifest- und Hash-Konsistenz nach Merge auf `staging` beziehungsweise später nach `main` | unbewiesen | 19 |
| I5 | Glied | Ein aus CI-Artifact oder späterem Release-Asset stammendes Paket wird nach Installationsanleitung auf der Testinstanz bereitgestellt; ad-hoc veröffentlichte Build-Ausgaben sind ausgeschlossen | Betrieb/Installation | Anleitung unvollständig, Start nur mit Entwicklungsumgebung möglich oder Bereitstellung erfolgt über nicht reproduzierbare manuelle Dateikopie | Installation ausschließlich nach dokumentierter Anleitung und ausschließlich aus versioniertem Paket auf frischer Testinstanz | unbewiesen | 19 |
| I6 | Übergang | Dienst startet, migriert die Datenbank und beantwortet `/health` ohne Authentifizierung | Laufzeit/Persistenz | Migrationsfehler oder Health nicht erreichbar | Smoke-Test nach Erstinstallation und nach Update | unbewiesen | 19 |
| I7 | Glied | Wirkung: installierbarer, aktualisierbarer und überwachter Dienst ist auf der Testinstanz nachgewiesen | Betrieb/Gesamtsystem | Nur lokale Entwicklungsausführung bewiesen | Finale reale Verifikation aller externen Akzeptanzkriterien | unbewiesen | 19 |
| I8 | Übergang | Die Installation bindet standardmäßig ausschließlich Loopback; eine LAN-Bindung ist nur eine ausdrücklich dokumentierte bewusste Betreiberentscheidung mit Warnhinweis | Betrieb/Sicherheit | Dienst lauscht unbeabsichtigt an allen Schnittstellen oder wird öffentlich erreichbar gemacht | Konfigurations-, Listener- und Installationsprüfung lokal sowie auf Testinstanz; bei bewusster LAN-Bindung Nachweis der dokumentierten Entscheidung und Warnung, keine öffentliche Expositionsannahme | unbewiesen | 1 |
| J1 | Glied | Betreiber oder System löst einen einfachen Datenbank-Export/Backup-Vorgang aus | Backup/Export | Backup fehlt, ist leer oder nicht reproduzierbar | Lokale Ausführung mit frischer und mit vorhandener Testdatenbank | unbewiesen | 2 |
| J2 | Übergang | Backup wird konsistent und mit Integritätsnachweis beziehungsweise Manifest abgelegt | Backup/Persistenz | Beschädigtes oder halb geschriebenes Backup wird als gültig behandelt | Hash-/Größen-/Manifestprüfung und Injektion abgebrochener Schreibvorgänge | unbewiesen | 2 |
| J3 | Glied | Ein vorhandenes Backup bleibt bei späteren Deployment-, Update- und ausdrücklichen ISIN-Löschaktionen unverändert | Backup/Funktionssteuerung | Backup wird rückwirkend überschrieben oder an gelöschte Historie angepasst | Hash-/Inhaltsvergleich vor und nach Update-, Aufräum- und bestätigtem Löschtest | unbewiesen | 2 |
| J4 | Übergang | Ein Backup kann in eine isolierte Wiederherstellungsdatenbank eingelesen werden, ohne die Quelldatenbank zu überschreiben | Restore/Persistenz | Restore überschreibt Produktiv-/Testbestand ungewollt oder ist nicht prüfbar | Lokaler Restore-Test in isoliertem Ziel mit Vergleich von Tabellen-, Snapshot- und Schlüsselzählungen | unbewiesen | 2 |
| J5 | Glied | Wirkung: vor realer Update-/Endverifikation liegt ein geprüftes Backup vor, dessen Restore-Nachweis die Wiederherstellbarkeit der Snapshot-Historie belegt | Betrieb/Datensicherheit | Update beginnt ohne nachgewiesenes restore-fähiges Backup | Externe Verifikation auf Testinstanz: Backup erzeugen, Integrität prüfen, isolierten Restore-Nachweis dokumentieren, Originalbestand unverändert lassen | unbewiesen | 19 |
| K1 | Glied | Analyse-Konsument fragt `GET /api/funds/{isin}/history` oder `GET /api/funds/{isin}/changes` mit Client-Token an | Konsument/API-Eingang | Kein Audit-/Request-Eintrag oder HTTP-Fehler vor Fachverarbeitung | Integrationstest mit Testclient; Testinstanz-Smoke gegen einen realen validierten Snapshotbestand | unbewiesen | 11 |
| K2 | Übergang | Einheitliche Token-, Clientstatus-, IP- und Scope-Prüfung verlangt `analysis:read`; `data:read` allein reicht nicht | Sicherheitsinfrastruktur | 401/403 fehlt oder falscher Scope erhält Zugriff | HTTP-Berechtigungsmatrix mit gültigem `analysis:read`, reinem `data:read`, widerrufenem und gesperrtem Client | unbewiesen | 11 |
| K3 | Glied | Analysepfad liest ausschließlich persistierte validierte append-only-Snapshots und lehnt fehlerhafte oder nicht persistierte Rohdaten als Historie ab | Analyse-API/Persistenz | Ungültige oder manipulierte Rohdaten erscheinen als valide Historie | Datenbankintegrationstests mit validen, invaliden und nicht persistierten Snapshot-/Rohdaten | unbewiesen | 11 |
| K4 | Übergang | `history` bildet Stichtage, Abrufzeitpunkte, Quellen, Deckung und Validierungskennzahlen in deterministischer Reihenfolge ab | Analyse-API | Fehlende Metadaten, nicht deterministische Reihenfolge oder veränderte historische Werte | Golden-Test über eine mehrgliedrige Snapshotfolge; Wiederholungsaufruf liefert identische Antwort ohne Datenbankmutation | unbewiesen | 11 |
| K5 | Übergang | `changes` vergleicht zwei wählbare Stände und berechnet hinzugekommene, entfallene und gewichtsveränderte Positionen deterministisch | Analyse-API/Differenzberechnung | Falsche Klassifikation, Rundungsabhängigkeit oder nicht reproduzierbares Diff | Golden-Diff-Tests einschließlich identischer Snapshots, leerer Differenz, Gewichtsänderung und ungültiger Grenzen | unbewiesen | 11 |
| K6 | Glied | Wirkung: maschinell lesbare Analyseantwort ohne Mutation, ohne neue Aktualisierungsaufträge und ohne Emittenten-Netzabruf; bei Master-Aus bleibt vorhandene Historie lesbar | API/Konsument | Antwort nicht maschinell lesbar, Datenbank-/Auftragsmutation oder Netzaufruf als Seiteneffekt | Contract-Test, Datenbank-/Auftrags-Diff und zählendes Gateway-Double; externe Smoke-Abfrage auf Testinstanz mit Master-Aus-Kontrolle | unbewiesen | 11 |
| I9 | Glied | Die erstmalige Linux-Zielinstallation auf der künftigen FinanceManager-Maschine ist betreiberseitig nach der öffentlichen Installationsanleitung hergestellt | Betreiber/Linux-Zielbetrieb | Installation fehlt, Start nur manuell oder Abweichung von der dokumentierten Paket-/Dienstform | Externer Installationsnachweis mit Release-Asset, Paket-Hash, Dienststart, Migration und Smoke-Test; keine Infrastrukturdetails im Repository | unbewiesen | 8 |
| I10 | Übergang | FinanceManager erreicht die Fondslupe über die vorgesehene lokale Netz-/Reverse-Proxy-Topologie und behandelt einen Ausfall als weiche Degradation | FinanceManager/Konsument/Reverse-Proxy | Dienst ist aus Konsumentensicht nicht erreichbar, falsche Basisadresse, TLS-/Proxy-Fehler oder harter Fehler im Konsumenten | Externer HTTP-Vertragstest von der FinanceManager-Maschine gegen Status/Health sowie kontrollierte Nichtverfügbarkeitsprobe ohne produktive Störung | unbewiesen | 8 |
| I11 | Glied | Der für den Agenten registrierte berechtigte Client kann auf der Linux-Zielinstallation den MCP-Updatezugang nutzen und ein reales Folge-Update kontrolliert einspielen | Agent/MCP/Update-Orchestrierung | MCP nicht registrierbar, Scope fehlt, Update scheitert oder es wird ein manueller Umgehungsweg verwendet | Externer MCP-Update-Nachweis von einer bekannten installierten Version auf ein späteres echtes Release mit vorherigem Backup und anschließendem Health-/Versionsnachweis | unbewiesen | 8 |

## Nachweis-Einträge (append-only)

| Kettenglied und Variante | Status | Beweisartefakt | Datum/Zeit (UTC) | Snapshot-Kennung | Herkunftsschritt/Lane | Bemerkung |
|---|---|---|---|---|---|---|
| A1 | unbewiesen | — | — | — | — | Ausgangszustand |
| A2 | unbewiesen | — | — | — | — | Ausgangszustand |
| A3 | unbewiesen | — | — | — | — | Ausgangszustand |
| A4 | unbewiesen | — | — | — | — | Ausgangszustand |
| A5 | unbewiesen | — | — | — | — | Ausgangszustand |
| A6 | unbewiesen | — | — | — | — | Ausgangszustand |
| A7 | unbewiesen | — | — | — | — | Ausgangszustand |
| A8 | unbewiesen | — | — | — | — | Ausgangszustand |
| A9 | unbewiesen | — | — | — | — | Ausgangszustand |
| A10 | unbewiesen | — | — | — | — | Ausgangszustand |
| A11 | unbewiesen | — | — | — | — | Ausgangszustand |
| A12 | unbewiesen | — | — | — | — | Ausgangszustand |
| A13 | unbewiesen | — | — | — | — | Ausgangszustand |
| B1 | unbewiesen | — | — | — | — | Ausgangszustand |
| B2 | unbewiesen | — | — | — | — | Ausgangszustand |
| B3 | unbewiesen | — | — | — | — | Ausgangszustand |
| B4 | unbewiesen | — | — | — | — | Ausgangszustand |
| B5 | unbewiesen | — | — | — | — | Ausgangszustand |
| B6 | unbewiesen | — | — | — | — | Ausgangszustand |
| B7 | unbewiesen | — | — | — | — | Ausgangszustand |
| C1 | unbewiesen | — | — | — | — | Ausgangszustand |
| C2 | unbewiesen | — | — | — | — | Ausgangszustand |
| C3 | unbewiesen | — | — | — | — | Ausgangszustand |
| C4 | unbewiesen | — | — | — | — | Ausgangszustand |
| C5 | unbewiesen | — | — | — | — | Ausgangszustand |
| C6 | unbewiesen | — | — | — | — | Ausgangszustand |
| C7 | unbewiesen | — | — | — | — | Ausgangszustand |
| C8 | unbewiesen | — | — | — | — | Ausgangszustand |
| C9 | unbewiesen | — | — | — | — | Ausgangszustand |
| C10 | unbewiesen | — | — | — | — | Ausgangszustand |
| D1 | unbewiesen | — | — | — | — | Ausgangszustand |
| D2 | unbewiesen | — | — | — | — | Ausgangszustand |
| D3 | unbewiesen | — | — | — | — | Ausgangszustand |
| D4 | unbewiesen | — | — | — | — | Ausgangszustand |
| D5 | unbewiesen | — | — | — | — | Ausgangszustand |
| E1 | unbewiesen | — | — | — | — | Ausgangszustand |
| E2 | unbewiesen | — | — | — | — | Ausgangszustand |
| E3 | unbewiesen | — | — | — | — | Ausgangszustand |
| E4 | unbewiesen | — | — | — | — | Ausgangszustand |
| E5 | unbewiesen | — | — | — | — | Ausgangszustand |
| F1 | unbewiesen | — | — | — | — | Ausgangszustand |
| F2 | unbewiesen | — | — | — | — | Ausgangszustand |
| F3 | unbewiesen | — | — | — | — | Ausgangszustand |
| F4 | unbewiesen | — | — | — | — | Ausgangszustand |
| F5 | unbewiesen | — | — | — | — | Ausgangszustand |
| G1 | unbewiesen | — | — | — | — | Ausgangszustand |
| G2 | unbewiesen | — | — | — | — | Ausgangszustand |
| G3 | unbewiesen | — | — | — | — | Ausgangszustand |
| G4 | unbewiesen | — | — | — | — | Ausgangszustand |
| G5 | unbewiesen | — | — | — | — | Ausgangszustand |
| G6 | unbewiesen | — | — | — | — | Ausgangszustand |
| G7 | unbewiesen | — | — | — | — | Ausgangszustand |
| G8 | unbewiesen | — | — | — | — | Ausgangszustand |
| H1 | unbewiesen | — | — | — | — | Ausgangszustand |
| H2 | unbewiesen | — | — | — | — | Ausgangszustand |
| H3 | unbewiesen | — | — | — | — | Ausgangszustand |
| H4 | unbewiesen | — | — | — | — | Ausgangszustand |
| H5 | unbewiesen | — | — | — | — | Ausgangszustand |
| I1 | unbewiesen | — | — | — | — | Ausgangszustand |
| I2 | unbewiesen | — | — | — | — | Ausgangszustand |
| I3 | unbewiesen | — | — | — | — | Ausgangszustand |
| I4 | unbewiesen | — | — | — | — | Ausgangszustand |
| I5 | unbewiesen | — | — | — | — | Ausgangszustand |
| I6 | unbewiesen | — | — | — | — | Ausgangszustand |
| I7 | unbewiesen | — | — | — | — | Ausgangszustand |
| I8 | unbewiesen | — | — | — | — | Ausgangszustand |
| J1 | unbewiesen | — | — | — | — | Ausgangszustand |
| J2 | unbewiesen | — | — | — | — | Ausgangszustand |
| J3 | unbewiesen | — | — | — | — | Ausgangszustand |
| J4 | unbewiesen | — | — | — | — | Ausgangszustand |
| J5 | unbewiesen | — | — | — | — | Ausgangszustand |
| K1 | unbewiesen | — | — | — | — | Ausgangszustand |
| K2 | unbewiesen | — | — | — | — | Ausgangszustand |
| K3 | unbewiesen | — | — | — | — | Ausgangszustand |
| K4 | unbewiesen | — | — | — | — | Ausgangszustand |
| K5 | unbewiesen | — | — | — | — | Ausgangszustand |
| K6 | unbewiesen | — | — | — | — | Ausgangszustand |
| I9 | unbewiesen | — | — | — | — | Ausgangszustand |
| I10 | unbewiesen | — | — | — | — | Ausgangszustand |
| I11 | unbewiesen | — | — | — | — | Ausgangszustand |
| I2 | endbewiesen | acceptance-schritt-1.md, final-verification-schritt-1.md; Rotnachweis Probe-PR #4, Artefakt-/Run-Nachweise in PR #3 (vier Pflichtchecks inkl. realer Windows-/Linux-Smokes) | 2026-12-30T09:00Z | Merge-Commit bb88267 auf staging | Schritt 1 | Beide Beweispfadteile erfüllt und unabhängig abgenommen: absichtlich fehlschlagender Build in kontrolliertem Probe-PR sowie versionierte Windows-/Linux-Pakete als CI-Artifacts im Draft-PR |
| I3 | extern-vorbewiesen | acceptance-schritt-1.md: Download und Start der CI-Artifacts, Installation ausschließlich aus versioniertem Paket nach Anleitung auf Testinstanz real bestanden | 2026-12-30T09:00Z | PR #3 / Merge-Commit bb88267 | Schritt 1 | Endbeweis offen: Vergleich mit Release-Asset-Form und erneute Installationsprüfung auf frischer Testinstanz in späteren Milestones/Schritt 19 |
| I4 | extern-vorbewiesen | Reales Pre-Release v1.0.0-rc.1: update.json vertragskonform (version/releaseNotes/publishedAt/assets mit platform, runtimeIdentifier, assetName, assetUrl, sha256, sizeBytes); win-x64-Asset nach realem Nachladen hash- und größenidentisch | 2026-12-30T09:00Z | Release v1.0.0-rc.1, Tag auf bb88267 | Post-Merge-Betriebsnachweis Schritt 1 | Erstes reales Pre-Release nach Owner-Merge erfolgreich; Stable-Release-Variante und Endprüfung bleiben Schritt 19 vorbehalten |
| I5 | extern-vorbewiesen | acceptance-schritt-1.md: Installation nach dokumentierter Anleitung aus CI-Artifact auf Testinstanz real bestanden, keine ad-hoc-publizierten Build-Ausgaben | 2026-12-30T09:00Z | PR #3 / Testinstanz-Profil-W | Schritt 1 | Offen: elevated IIS-Pool-Steuerungsnachweis und Installation aus Release-Asset (pending-verification.md) |
| I6 | extern-vorbewiesen | CI-Smoke-Nachweise auf Windows und Linux: Dienst startet, migriert SQLite und beantwortet /health unauthentifiziert (status=ok, database=ok); Windows-Paket zusätzlich manuell gestartet | 2026-12-30T09:00Z | PR #3 CI-Runs | Schritt 1 | Endbeweis offen: Smoke nach Update sowie Testinstanz-Endzustand (Schritt 19) |
| I8 | extern-vorbewiesen | acceptance-schritt-1.md: Loopback-only-Standardbindung per Listenernachweis, LAN-Bindung nur dokumentierte Betreiberkonfiguration mit Warnhinweis | 2026-12-30T09:00Z | PR #3 / Merge-Commit bb88267 | Schritt 1 | Offen: Listener-Nachweis im IIS-Betrieb der Testinstanz hängt am elevated Pool-Nachweis (pending-verification.md) |
