# Projektplan-Prüfung

## unbewiesen

1. **Sämtliche 70 Kettenglieder sind zum Planungsstand unbewiesen.** Eine eigene Auszählung des eigentlichen Kettenregisters in `project-plan.md:184-255` ergab 70 Registerzeilen mit 70 eindeutigen IDs (`A1` bis `J5`); alle 70 tragen den Status `unbewiesen`. Das ist für den Greenfield-Zustand ehrlich und allein keine Planungslücke, denn die Bestandsaufnahme bestätigt, dass noch keine Solution, kein Quellcode, keine Tests, Fixtures, CI oder Release-Workflows existieren (`inventory.md:9-13`).
2. **Alle realen Emittentennachweise sind noch nicht erbracht.** HSBC (`IE00B4X9L533`) und mindestens eine iShares-ISIN besitzen zwar konkrete lokale Fixture- und externe Testinstanz-Nachweiswege (`project-plan.md:528-555`, `project-plan.md:672-699`, `project-plan.md:1014`), aber weder Fixtures noch Adapter noch Live-Nachweise existieren. Der iShares-Zugriff bleibt wegen des dokumentierten Bot-Schutzes ein externes Hauptrisiko; die geplante Vorabklärung und Eskalation ist jedoch konkret.
3. **Die Kalenderzeitnachweise sind vollständig unbewiesen.** Weder die 72-Stunden-Lane A noch die 108-Stunden-Lane B noch die damit verbundenen Sonden-/Watchdog-Nachweise wurden je ausgeführt (`project-plan.md:323-330`, `project-plan.md:761-784`, `project-plan.md:1016`). Die syntaktische ISIN-Gültigkeit der beiden Lane-ISIN wurde von mir separat per Luhn-Prüfung nachgerechnet; beide Prüfziffern sind korrekt.
4. **Die Testinstanz-Fähigkeiten sind nur zugesagte externe Voraussetzungen.** Browserbedienung, ausreichende Kalenderlaufzeit, prozessbezogene Egress-Beobachtung, fehlerdomänenunabhängiger Kontroll-Webhook-Empfänger sowie Windows-/IIS- und Linux-Dienstprofile sind noch nicht nachgewiesen (`project-plan.md:384-385`). Der Plan behandelt sie aber als Muss-Voraussetzungen und nicht als vorhandene Tatsachen.
5. **Release-, Branch-CI- und Update-Endkette sind unbewiesen.** Es existieren noch keine Releases (`inventory.md:28`). Pre-Release, Stable-Release, Windows-/Linux-Assets, der erfolgreiche `staging-branch-ci`-Lauf und das reale Update von Pre-Release auf Stable hängen zusätzlich an Owner-Merge und Promotion (`project-plan.md:144-155`, `project-plan.md:1020-1024`, `project-plan.md:1031`). Die nicht-zirkuläre Sequenz ist konkret genug geplant, aber noch ohne jeden realen Beleg.
6. **GitHub-App-/Token-Beschränkung, kontrolliertes Test-Issue und Negativprobe sind unbewiesen.** Der dreiteilige Nachweis aus Installationsinspektion, erfolgreicher Issue-Erstellung und lesender Negativprobe ist präzise beschrieben (`project-plan.md:617-620`), aber es ist noch unbekannt, ob die reale Konfiguration existiert und diesen Nachweis besteht.
7. **Sonde, unabhängiger Watchdog und aktiver Alarmempfang sind nur geplant.** Der Plan ist hier sehr konkret (`project-plan.md:326-329`, `project-plan.md:795-844`), aber es existiert noch weder die Anwendung noch ein Watchdog, ein Kontroll-Webhook oder ein Prozess-/Host-Ausfallnachweis.
8. **Die Prozessnachweise sind noch nicht erbracht.** Draft-PR ab erstem Commit, Aktualisierung nach jedem Schritt, fail-fast beobachtete Checks, `steps.md`, `blocked.md`, `status.html`, `pending-verification.md` und das lebende `chain-evidence.md` sind verbindlich beschrieben (`project-plan.md:67-100`, `project-plan.md:294-319`), aber noch nicht angelegt beziehungsweise über die Zeit bewiesen.
9. **JPMorgan-/BNP-Spiegelquellen und die Community-Referenz sind unbewiesen.** Die Quellenbewertungsmatrix ist anspruchsvoll und konkret (`project-plan.md:709-741`), aber noch ist keine Quelle als live-fähig bewiesen. Ebenso ist die Eignung von `ucits-etf-issuer-holdings` noch nicht geprüft (`project-plan.md:547`).

## kaputt

1. **Die Suche nach offiziellen Zugängen darf entgegen der Muss-Anforderung durch einen bloßen „Pflegehinweis“ ersetzt werden.** Die Anforderung sagt ausdrücklich, dass die Suche nach offiziellen Zugängen „als Issue“ erhalten bleibt (`requirement.md:46`). Der Plan lässt dagegen an drei Stellen ein Repository-Issue **oder** einen Pflegehinweis genügen (`project-plan.md:713`, `project-plan.md:730`, `project-plan.md:741`). Damit wäre ein Umsetzungsstand abnahmefähig, der gar kein Issue für die fortgesetzte Suche besitzt. Das ist keine externe Unsicherheit, sondern eine direkte Abschwächung der Anforderung.
2. **Der Update-Manifest-/Release-Metadatenvertrag ist als Erzeugerseite nicht geplant.** Die Bestandsaufnahme beschreibt das bekannte msTools-/Referenzmuster ausdrücklich: Release-Pakete enthalten `release-metadata.json`, und die Release-Pipeline erzeugt eine Update-Manifestdatei mit Asset-URLs, SHA-256 und Größen (`inventory.md:227-238`, `inventory.md:263`). Der Plan verlangt dagegen in Schritt 1 nur vage „Metadaten beziehungsweise eine klar erweiterbare Metadatenbasis“ (`project-plan.md:372`) beziehungsweise Paketmetadaten in CI-Artifacts (`project-plan.md:381`). Gleichzeitig setzt Schritt 2 ein Update-Manifest bei Fehler-Injektionen bereits voraus (`project-plan.md:428`), und die reale Update-Kette soll einen hash-geprüften Download durchführen (`project-plan.md:148-151`). Das Kettenregister nennt zwar generisch „Update-Metadaten“ (`project-plan.md:246`), aber kein Schritt legt verbindlich fest, welche Pipeline die Manifestdatei mit welchen Feldern erzeugt, signiert beziehungsweise hash-verknüpft und welche Endverifikation ihr Vorhandensein in Pre- und Stable-Release prüft; selbst 17.9 nennt nur Windows- und Linux-Artefakte (`project-plan.md:1022`). Das ist ein konkreter Produzent/Konsument-Bruch in der Update-Kette, keine reine Detailfrage der Implementierung.
3. **Das Kettenregister deckt die zentrale Analyse-Wirkungskette für `history` und `changes` nicht ab.** Schritt 8 ist ausschließlich diesen Endpunkten gewidmet (`project-plan.md:630-662`), ordnet aber nur „ergänzend A13; vorbereitend B7“ zu (`project-plan.md:644`). `A13` beschreibt jedoch nur die aktuelle Holdings-/Statusantwort (`project-plan.md:198`), und `B7` beschreibt `available`/`stale`, Adapter-Gesundheit und Status (`project-plan.md:205`). Kein Registerglied beschreibt die Kette Token/`analysis:read` → rein lesender Snapshot-Zugriff → deterministische Zeitreihen-/Differenzberechnung → maschinell korrekte `history`-/`changes`-Antwort ohne Netzabruf oder Mutation. Damit ist das als vollständig beanspruchte Kettenregister für eine zentrale Muss-Funktion nicht vollständig; `chain-evidence.md` und die Re-Beweismatrix können diese Wirkung folglich nicht wie gefordert endbewiesen.

## unbekannt

1. **Reale Erreichbarkeit und Stabilität der Emittentenquellen zum Verifikationszeitpunkt**, insbesondere der reproduzierbare iShares-Zugriff trotz Akamai-/Bot-Schutz und die maschinelle Stabilität der JPMorgan-/BNP-Kandidaten.
2. **Tatsächliche Fähigkeiten der bereitgestellten Testinstanz**, insbesondere Windows/IIS- und Linux-systemd-Profil, Browserzugang, mehrere Tage ununterbrochene Kalenderbeobachtung, Prozess-/Host-Ausfall-Simulation, Egress-Beobachtung ohne Administratorrechte und fehlerdomänenunabhängiger Kontroll-Webhook.
3. **Existenz und Berechtigungsumfang der GitHub-App beziehungsweise des Token-Setups**, Betreiberfreigabe für ein kontrolliertes Test-Issue und Verfügbarkeit eines kontrollierten anderen Repositorys für die lesende Negativprobe.
4. **Owner-Verhalten und Zeitpunkt** für Review, Merge nach `staging`, Promotion nach `main` und etwaige Branch-Protection-Verdrahtung der benannten Check-Kontexte.
5. **Eignung der konkreten curl-impersonate-Kandidaten und der Community-Referenz** `ucits-etf-issuer-holdings`; beide sind im Plan nur als zu prüfende Optionen beziehungsweise Referenzen enthalten.
6. **Die finale `msTools.Updater`-Version** ist noch unbekannt. Das ist derzeit keine Lücke, weil Variante B und die Verpflichtung zu einer festen, repo-lokal versionierten Paketquelle klar geplant sind; sie bleibt aber eine noch zu treffende implementierungsnahe Entscheidung.

## Ergebnis

**Status:** Projektplan lückenhaft

Der Plan ist in sehr vielen zuvor kritischen Bereichen inzwischen stark und konkret: Pflichtstufe 1 ist begründet, alle 17 Schritte besitzen eine vollständig benannte Lifecycle-Übergabe einschließlich Bereiche, Kettenglieder und Gate-Kontext; die Abhängigkeiten sind zyklenfrei; `I8` und `J5` sind inzwischen den Schritten 1 beziehungsweise 17 zugeordnet; Backup/Restore, lebendes `chain-evidence.md`, Re-Beweismatrix, Fehler-Injektionen, Kalenderlanes, unabhängiger Watchdog, aktiver Alarmempfang, Draft-PR/Fail-fast, automatisierter Entwicklungs-Deploymentweg, Nutzerentscheidungen, Token-Beschränkungsnachweis, Master-Aus-Negativnachweis, Release-/Update-Sequenz, Upstream-Abgleich, PR-/Branch-Checks, Installationsmatrix und Post-Merge-Reparaturweg sind im Kern vorhanden.

Dennoch ist der Plan nicht vollständig: Er schwächt die verbindliche Issue-Pflicht für die weitere Suche nach offiziellen Zugängen ab, lässt den erzeugerseitigen Update-Manifest-/Release-Metadatenvertrag des bekannten msTools-Musters ungeplant und lässt die zentrale `history`-/`changes`-Wirkungskette im Kettenregister verschwinden. Die vielen externen Unbewiesenheiten sind dagegen überwiegend keine Lücken, weil sie konkreten Gates, externen Restnachweisen und Eskalationsregeln zugeordnet sind.

## Abgleich Anforderung ↔ Entwicklungsschritte

| Anforderung / Kriterium | Zuständige Schritte laut Plan | Abdeckung | Prüfbefund |
|---|---:|---|---|
| Muss: Kern-API `holdings`/`status`, Zustände, Lazy Loading, keine Simulation | 3, 5, 6, 17 | abgedeckt, extern unbewiesen | Endpunkte, Zustände, nicht blockierender Erstabruf und Ehrlichkeitsprinzip sind konkret. |
| Muss: Snapshot-Historie append-only, Stichtag, Abrufzeitpunkt, Quelle, Teildeckung | 3, 8, 10, 11, 17 | fachlich abgedeckt, Kettennachweis lückenhaft | Persistenz und Historie sind geplant; die lesende Analyse-Wirkungskette fehlt jedoch im Kettenregister. |
| Muss: Tägliche Aktualisierung nur bei Master-An, Fehlerfall, `stale` nach 72 Stunden | 3, 11, 17 | abgedeckt, extern unbewiesen | Logik, Lastschonung und 72/108-Stunden-Lanes sind konkret. |
| Muss: Pflichtvalidierung und sichtbare Adapter-Gesundheit | 3, 11, 17 | abgedeckt | 98–102 %, 10 Kalendertage, deterministische 50-%-Regel und Gesundheitssichtbarkeit sind eindeutig. |
| Muss: Adapter-SPI, Erkennung, Abruf, Normalisierung, Selbstbeschreibung, Quellen-URL | 5, 9, 10 | abgedeckt | Positionsmodell enthält Ticker und Asset-Klasse; Selbstbeschreibung enthält Quellen-URL. |
| Muss: Spiegelquellen mit Teildeckung und fortgesetzter Suche nach offiziellen Zugängen | 10, 17 | lückenhaft | Teildeckung und Recherche sind stark; die verbindliche Issue-Pflicht wird durch „oder Pflegehinweis“ abgeschwächt. |
| Muss: iShares-Produkt-ID-Cache | 9, 11, 17 | abgedeckt, extern unbewiesen | Persistenz, Neustart, zählende Auflösung und Invalidierung erst bei Abruf-Fehlschlag sind geplant. |
| Muss: Emittenten-Schonung | 5, 9, 11, 17 | abgedeckt | Serieller Ablauf, kein Fondslisten-Scan, keine Massenparallelität und Gateway-Kontrolle sind verbindlich. |
| Muss: Bootstrap, erster Administrator, geschlossene Registrierung, Benutzerverwaltung | 14, 17 | abgedeckt, extern unbewiesen | Race-, Routen-, Cookie- und Testinstanznachweise sind vorhanden. |
| Muss: Client-Verwaltung, 256-Bit-Token, Hash, Rotation, IP, Scopes, letzte Nutzung | 4, 13, 15, 17 | abgedeckt | Die Scope-Matrix einschließlich `operations:read`/`operations:control` ist serverseitig und ohne implizite Rechte beschrieben. |
| Muss: einheitliche Authentifizierung/Autorisierung für HTTP und MCP | 4, 13, 15, 17 | abgedeckt | Keine Parallelwelt; Berechtigungsmatrix deckt beide Oberflächen ab. |
| Muss: Master-Schalter stoppt Emittenten-Netznutzung, Daten bleiben lesbar | 11, 15, 17 | abgedeckt, extern unbewiesen | Gateway-Doubles, Architekturscan und externer Egress-Negativnachweis sind konkret. |
| Muss: ISIN-Verwaltung mit Hinzufügen, Sperren, harter Löschung ohne Tombstone | 11, 15, 17 | abgedeckt, extern unbewiesen | Hinzufügen nutzt laut Plan dieselbe fachliche Kernlogik; Sperrung, Löschung, Audit und Backup-Unverändertheit sind konkret. |
| Muss: Update über `msTools.Updater`, Integrität, Neustart, MCP und UI | 1, 2, 13, 16, 17 | lückenhaft | Variante B, lokale Fake-Nachweise, automatisierte Entwicklungs-Deployments und nicht-zirkuläre reale Sequenz sind vorhanden; die Erzeugung des erwarteten Update-Manifests und der Release-Metadaten ist jedoch nicht verbindlich geplant. |
| Muss: MCP-Datenanalyse und Update-Steuerung | 13, 16, 17 | abgedeckt | Gleiche Orchestrierung und einheitliche Client-Sicherheit sind zugeordnet. |
| Muss: Skill-Paket | 16 | abgedeckt | Zip-Download und Geheimnisfreiheit sind vorgesehen. |
| Muss: Adapter-Gesundheit, `/health`, Backup/Export und Schutz der Historie | 1, 2, 11, 17 | abgedeckt, extern unbewiesen | `I8`/`J5` sind jetzt zugeordnet; Backup, Manifest und isolierter Restore sind konkret. |
| Muss: GitHub-Issue-Automatik mit minimalem Secret | 7, 17 | abgedeckt, extern unbewiesen | Deduplizierung, Secret-Hygiene und dreiteiliger Beschränkungsnachweis sind konkret. |
| Muss: lokaler/privater Betrieb und keine öffentliche Weiterverteilung | 1, 17 | abgedeckt, extern unbewiesen | Loopback-Standard, Warnung bei LAN-Bindung und Expositionsprüfung sind geplant. |
| Muss: Repository-/Release-Workflow, Windows/Linux-Artefakte, Installationsanleitung, Hooks | 1, 17 | abgedeckt, extern unbewiesen | CI-, Release- und Installationsmatrix ist umfassend; reale Ausführung fehlt noch. |
| Muss: Tests ohne Netz und Trennung bewusster Live-Verifikation | 1, alle Fachschritte, 17 | abgedeckt | Netzverbot und externe Verifikation sind sauber getrennt. |
| Muss: Draft-PR ab erstem Commit, Aktualisierung je Schritt, frühe Checks/Fail-fast | projektübergreifend, 17 | abgedeckt, prozessual unbewiesen | Der Gate-Mechanismus ist in allen 17 Schritten vorhanden. |
| Muss: `status.html` aus `steps.md`, `blocked.md` und Lifecycle-`todo.md` | projektübergreifend, 17 | abgedeckt, prozessual unbewiesen | Datenquellen, Erzeugung vor Schritt 1 und Fortschreibung sind eindeutig. |
| Muss: explizite Nicht-Ziele | 1, 4, 5, 11, übergreifend | abgedeckt | Echtzeitkurse/Stammdatensuche, öffentliche Weitergabe, Simulation, mTLS/OAuth2, Netztests, implizite Rechte und Verschiebung der Emittentenheterogenität werden ausgeschlossen beziehungsweise vermieden. |
| AK 1: Bootstrap und geschlossene Registrierung | 14, 17 | abgedeckt, extern unbewiesen | Lokale Race-/Routentests plus frische Testinstanz. |
| AK 2: Benutzeranlage und interaktive Anmeldung | 14, 17 | abgedeckt | Konkrete UI-/Cookie-Tests. |
| AK 3: Client-Token einmalig, Sperrung/Widerruf sofort | 4, 13, 15, 17 | abgedeckt | Hash-, Rotations- und Widerrufsinjektionen vorhanden. |
| AK 4: Master-Schalter stoppt alle Emittentenabrufe | 11, 15, 17 | abgedeckt, extern unbewiesen | Lokale Null-Zählung plus externer prozessbezogener Negativnachweis. |
| AK 5: ISIN hinzufügen/sperren/löschen | 11, 15, 17 | abgedeckt, extern unbewiesen | Hinzufügen, Sperr- und Löschverhalten sind über dieselbe fachliche Kernlogik und UI-/API-Tests zugeordnet. |
| AK 6: HSBC und iShares reale validierte Positionen | 5, 6, 9, 17 | abgedeckt, extern unbewiesen | Konkrete Live-Nachweise und Eskalationen vorhanden. |
| AK 7: unbekannte unterstützte ISIN `pending` → `available` | 6, 9, 17 | abgedeckt, extern unbewiesen | Lokale Barrieren-Tests und reale Verifikation geplant. |
| AK 8: tägliche versionierte Snapshots und `changes` | 3, 8, 11, 17 | fachlich abgedeckt, Kettennachweis lückenhaft | Funktionale Tests existieren; die Analyse-Wirkungskette fehlt im Kettenregister. |
| AK 9: manipuliertes/veraltetes Fixture erzeugt kein Überschreiben, sondern `stale`/Gesundheitsmeldung | 3, 11, 17 | abgedeckt, extern unbewiesen | Mutierte Fixtures und Lane B sind konkret. |
| AK 10: `/health` und Adapter-Gesundheit auf Testinstanz | 1, 11, 17 | abgedeckt, extern unbewiesen | Smoke- und Scope-Nachweise benannt. |
| AK 11: Tests ohne Netz; CI auf `staging` grün | 1, alle Fachschritte, 17 | abgedeckt, extern unbewiesen | PR-Checks und `staging-branch-ci` werden korrekt unterschieden. |
| AK 12: keine Secrets; Client-Tokens nur als Hash | 1, 4, 7, 15, 17 | abgedeckt | Scans, Persistenz- und Loginspektionen geplant. |
| AK 13: `data:read` ohne Historie/Update; Freischaltung ohne Rotation | 4, 8, 13, 15, 17 | abgedeckt | HTTP-/MCP-Matrix vorhanden. |
| AK 14: Update integriert, automatisiert, MCP-steuerbar und UI-sichtbar | 1, 2, 13, 16, 17 | lückenhaft | Nicht-zirkuläre Sequenz und Nachweis sind konkret; der erzeugerseitige Manifest-/Metadatenvertrag fehlt jedoch. |
| AK 15: beschränktes GitHub-Token in maschinellen Secrets | 7, 17 | abgedeckt, extern unbewiesen | Der dreiteilige Beschränkungsnachweis ist ausreichend präzise. |
| AK 16: iShares-Produkt-ID-Cache | 9, 11, 17 | abgedeckt, extern unbewiesen | Zählende lokale und reale Nachweise geplant. |
| AK 17: abschließender PR auf `staging`, Checks grün | 17 | abgedeckt, extern unbewiesen | Vier benannte PR-Pflichtchecks und Unterscheidung zur Branch-CI sind festgelegt. |
| AK 18: Pre-Release nach `staging`, Stable nach `main` | 1, 17 | abgedeckt, extern unbewiesen | Owner-/Promotionsabhängigkeit ist ehrlich geführt. |
| AK 19: Windows- und Linux-Artefakte je Release | 1, 17 | abgedeckt, extern unbewiesen | Paket-Smoke und Release-Asset-Nachweise sind geplant. |
| AK 20: Installationsanleitung und Git-Hooks | 1, 17 | abgedeckt, extern unbewiesen | Windows/IIS- und Linux-Matrix ist konkret. |
| AK 21: Draft-PR ab erstem Commit und Aktualisierung nach jedem Schritt | projektübergreifend, 17 | abgedeckt, prozessual unbewiesen | Erster Gate und Schritt-Gates sind vollständig beschrieben. |
| AK 22: `status.html` mit Lifecycle-Fortschritt | projektübergreifend, 17 | abgedeckt, prozessual unbewiesen | Verbindliche Datenquellen und Aktualisierungspunkte sind beschrieben. |

## Abhängigkeitsprüfung

- Eine eigene Auswertung der 17 Schritt-Abhängigkeiten ergab **keine Zyklen**, keine unbekannten Verweise und keine Vorwärtsverweise auf spätere Schritte. Eine gültige topologische Reihenfolge ist `1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17`.
- Die Übersichtstabelle in `project-plan.md:1046-1066` stimmt in allen 17 Zeilen mit den in den Schritten deklarierten Abhängigkeiten überein.
- Die früher kritischen semantischen Abhängigkeiten sind inzwischen erkennbar korrigiert: Schritt 14 hängt von Schritt 4 ab, und Schritt 15 hängt von den Schritten 12 und 13 ab (`project-plan.md:894`, `project-plan.md:930`). Dadurch sind Client-/Benutzer-Trennung, MCP-Wirkung und Alarm-Verwaltung grundsätzlich in der richtigen Reihenfolge.
- Die Abhängigkeit von Schritt 11 auf Schritt 8 ist sinnvoll, weil zwei versionierte Snapshotstände über `changes` differenzierbar sein müssen. Schritt 17 hängt vollständig von 1–16 ab.
- Kein Abhängigkeitszyklus entsteht durch externe Restnachweise, weil das Regelwerk lokale Schritt-Abschlüsse und endgültige externe Endnachweise ausdrücklich trennt (`project-plan.md:102-112`).

## Verifizierbarkeitsprüfung

Eigene quantitative Prüfung der Schritt-Akzeptanztabellen:

- **170** Schritt-Akzeptanzzeilen wurden gefunden.
- **0** Zeilen sind ohne Verifikationsklasse.
- **112** Zeilen sind ausschließlich als `[lokal verifizierbar]` markiert, **39** ausschließlich als externe Verifikation und **19** sowohl lokal als auch extern.
- Die 22 Anforderungs-Akzeptanzkriterien sind in der eigenen Abdeckungstabelle des Plans vollständig und ohne Duplikate als IDs 1–22 enthalten (`project-plan.md:1068-1093`).

Bewertung:

- Die meisten Muss-Kriterien besitzen entweder konkrete lokale Fixture-/Integrationsnachweise oder einen präzisen externen Verifikationsschritt mit benannter Voraussetzung. Die externe Restnachweis-Endregel ist streng: Ein weiterhin erforderlicher externer Muss-Nachweis blockiert den Abschluss, und auch eine Auftraggeberentscheidung macht ihn nicht nachträglich „bewiesen“ (`project-plan.md:106-112`, `project-plan.md:1027`).
- Die Eskalationen für iShares, Spiegelquellen, Testinstanz-Fähigkeiten, GitHub-App, Owner-Merge und Branch-Protection sind ausreichend konkret. Die Post-Merge-Beweis- und Reparaturführung ist ebenfalls explizit (`project-plan.md:156-162`).
- Drei Verifikationslücken bleiben: Erstens kann die offizielle Zugangssuche durch einen Pflegehinweis statt ein Issue „erfüllt“ werden. Zweitens ist die Erzeugung und Endverifikation des erwarteten Update-Manifests beziehungsweise der Release-Metadaten nicht verbindlich geplant. Drittens wird die `history`-/`changes`-Wirkung zwar funktional lokal getestet, aber nicht in das vollständige Ketten- und Endbeweisregister aufgenommen.
- Die Behauptung „lokal verifizierbar“ ist bei den meisten Zeilen plausibel, weil Fixtures, Testdoubles, kontrollierte Zeit und In-Memory-/SQLite-Integrationen benannt sind. Bei sicherheitsrelevanten Implementierungseigenschaften wie tatsächlicher Token-Entropie oder konstantzeitigem Vergleich wird der endgültige Beweis naturgemäß von der späteren konkreten Implementierung abhängen; das ist Greenfield-typisch und keine eigenständige Planungslücke.

## Fehlende oder unvollständige Punkte

1. **Verbindliches Issue statt optionalem Pflegehinweis:** Für JPMorgan und BNP muss die Suche nach offiziellen maschinenlesbaren Zugängen als Issue erhalten bleiben. Der Plan muss eindeutig machen, ob ein bereits vorhandenes Issue wiederverwendet werden darf; ein nicht-issue-basierter Pflegehinweis allein erfüllt die Anforderung nicht.
2. **Eigene Kettenglieder für die Analyse-Endpunkte:** `history` und `changes` benötigen eine eigene oder zumindest ausdrücklich erweiterte Wirkungskette mit Scope, rein lesendem Zugriff, fehlender Netz-/Mutationswirkung, deterministischer Differenzberechnung und maschineller Antwort. Diese Glieder müssen auch in `chain-evidence.md` und gegebenenfalls der Re-Beweismatrix adressierbar sein.
3. **Release-Metadaten- und Update-Manifestvertrag:** Der Plan muss verbindlich benennen, dass jedes Release-Paket `release-metadata.json` enthält und dass Pre- sowie Stable-Release ein maschinenlesbares Update-Manifest mit Runtime-Zuordnung, Asset-URLs, SHA-256 und Größen erzeugen. Zusätzlich ist festzulegen, welcher Workflow diese Dateien erzeugt, welche lokale Fixture sie für Schritt 2 abbildet und welches Endkriterium in Schritt 17 ihre Anwesenheit und Hash-Konsistenz prüft.
4. **Implementierungsnaher, aber früh relevanter Prozesspunkt:** Für die semantic-release-basierte Automation ist im Plan keine Commit-/Versionskonvention benannt. Das ist nicht Teil der ausdrücklichen 22 Akzeptanzkriterien und daher kein Hauptbefund dieser Prüfung, sollte aber vor dem ersten Implementierungscommit nicht implizit bleiben, weil sonst Versionsermittlung und Release-Kette gefährdet sind.

## Hinweise

- Die Prüfung hat die älteren Berichte gelesen, aber alle quantitativen Aussagen neu gegen den aktuellen Plan geprüft. Insbesondere wurden die 17 Schritte, 17 Lifecycle-Übergaben, 17 projektübergreifende Schritt-Gates, 70 Kettenregisterzeilen und 170 Schritt-Akzeptanzzeilen selbst gezählt.
- Die früheren Hauptbefunde zu fehlendem Entwicklungs-Deploymentweg, `I8`/`J5`, widersprüchlichen Alarmzuständen, fehlendem unabhängigem Watchdog, fehlendem aktivem Empfangsnachweis, fehlenden Abhängigkeiten in Schritt 14/15, verkürzter Lifecycle-Übergabe, nicht operationalisiertem `chain-evidence.md` und unvollständiger Re-Beweismatrix sind im aktuellen Plan überwiegend erkennbar adressiert.
- Die IIS-/Windows-Betriebsform bleibt technisch anspruchsvoll, weil ein unbeaufsichtigter Hintergrunddienst unter IIS besondere Anforderungen an Aktivierung, Recycling und Neustartverhalten hat. Der Plan verlangt reale Profilnachweise und einen unabhängigen Watchdog; die konkrete IIS-Lebenszykluskonfiguration ist daher als implementierungsnaher, aber kritischer Detailpunkt in Schritt 1 beziehungsweise Schritt 17 besonders sorgfältig zu prüfen.
- Die Versionspins sind intern nicht widersprüchlich: `net10.0` ist das Ziel-Framework, während das exakt gepinnte .NET-11-SDK `11.0.101` dieses Ziel grundsätzlich bauen kann (`project-plan.md:346`, `project-plan.md:378`). Die Abweichung von der Referenz-CI mit Node 26 zur geplanten Node-24-Pinning-Linie ist ebenfalls kein unbewiesener Zufall, weil der Plan sie ausdrücklich und exakt festlegt; zu prüfen ist bei der Umsetzung lediglich die Kompatibilität der gewählten semantic-release-Version mit dieser Node-Linie.
