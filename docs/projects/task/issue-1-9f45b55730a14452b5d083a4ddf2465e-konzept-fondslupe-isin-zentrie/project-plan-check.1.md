# Projektplan-Prüfung

## unbewiesen

1. **Der Nachweis der Token-Beschränkung für die GitHub-Issue-Automatik ist nicht beweisbar wie geplant.** Der Plan verlangt in Schritt 7 nur eine erfolgreiche Issue-Erstellung beziehungsweise Wiederverwendung sowie Secret-Scans (`project-plan.md:339-343`) und in Schritt 17 erneut die Nutzung eines „beschränkten" Tokens (`project-plan.md:638`). Damit ist höchstens bewiesen, dass das Token für den gewünschten Fall funktioniert. Es fehlt ein negativer oder berechtigungsprüfender Beweis, dass es tatsächlich nur Issues im Fondslupe-Repository lesen/schreiben kann, wie `requirement.md:98` und Akzeptanzkriterium 15 verlangen.
2. **Der negative Nachweis „keinerlei Emittenten-Netzabrufe bei Master-Aus" ist nicht ausreichend bestimmt.** Schritt 11 nutzt zählende Netz-Doubles (`project-plan.md:457`, `project-plan.md:464`). Das beweist nur Aufrufe über die erwartete Abstraktion, nicht zwingend alle Socket-/HTTP-Wege einer realen Installation. Eine Egress-Beobachtung, ein vollständig blockierender Netzwerktest oder eine vergleichbar präzise Beweisführung fehlt.
3. **Der reale iShares-Nachweis ist wegen des bekannten Akamai-/Bot-Schutzes extern stark gefährdet und besitzt keine Eskalation.** Die Anforderung dokumentiert die besondere Zugangslage (`requirement.md:106`); der Plan verlangt lediglich eine reale Verifikation „trotz etwaigem Bot-Schutz" (`project-plan.md:400`, `project-plan.md:634`). Ein Fallback, eine technische Vorabklärung oder eine präzise Eskalation bei nicht reproduzierbarem Zugriff fehlt.
4. **Die realen Spiegelquellen für JPMorgan und BNP sind nicht benannt.** Schritt 10 verlangt reale Verifikation „erreichbarer beziehungsweise bereitgestellter" Spiegelquellen (`project-plan.md:428`), ohne Quelle, Stichtagsinterpretation, rechtliche Einordnung oder Eskalation bei Nichterreichbarkeit festzulegen. Damit ist der externe Nachweis nicht konkret genug.
5. **Die Sonde ist als Wirkungskette nicht vollständig bewiesen.** Zwar sind Intervall und Toleranz beziffert (`project-plan.md:136`, `project-plan.md:473`), aber der Empfänger bleibt ausdrücklich abstrakt (`project-plan.md:123`) und es gibt keinen benannten Alarmtransport beziehungsweise keinen prüfbaren Empfangsnachweis. Ein Eintrag in einem internen Zustand allein würde die behauptete Betreiberinformation nicht beweisen.
6. **Die Release-/Update-Nachweise sind zwar als externe Verifikation benannt, aber nicht terminlich und verantwortlich abgesichert.** Insbesondere Akzeptanzkriterium 18 hängt am Owner-Merge und später an der Promotion nach `main` (`project-plan.md:641`). Der Plan nennt keine Eskalation, wenn der Owner-Merge oder die Promotion ausbleibt.
7. **Das Kettenregister ist zum Planungsstand vollständig unbewiesen.** Das ist als Ausgangszustand ehrlich, aber quantitativ erheblich: Alle selbst gezählten 64 Registerzeilen tragen den Status `unbewiesen`. Es existiert noch kein einziger realer Beweis.

## kaputt

1. **Keine einzige Schrittbeschreibung ist einem Lifecycle übergeben.** Eine eigene Prüfung der 17 Schrittabschnitte fand in 17 von 17 Schritten kein Feld beziehungsweise keine Angabe wie `Lifecycle`, `Lifecycle-Zuordnung` oder eine vergleichbare Übergabe. Der Plan erwähnt Lifecycle-Planungen nur allgemein (`project-plan.md:7`, `project-plan.md:43`). Das verletzt die geforderte vollständige Übergabe jeder Schrittbeschreibung an einen Lifecycle unmittelbar.
2. **Die zeitkritischen Prozessanforderungen Draft-PR und `status.html` sind nicht operationalisiert.** Der Draft-PR soll mit dem ersten Commit entstehen und nach jedem Projektschritt aktualisiert werden (`requirement.md:170`, Akzeptanzkriterium 21); der Plan verlagert den Nachweis im Wesentlichen in Schritt 17 (`project-plan.md:645`, `project-plan.md:702`). Schritt 1 enthält kein Abschlusskriterium für Erstellung/Push des Draft-PRs, und die Schritte 1–16 enthalten keine eigene Aktualisierungspflicht. Gleiches gilt für `status.html`: außer der allgemeinen Entscheidung und der nachträglichen Prüfung in Schritt 17 gibt es keinen zuständigen Umsetzungsschritt. Ein nachträglicher Nachweis kann ein zuvor fehlendes frühes Verhalten nicht mehr heilen.
3. **Die Abhängigkeiten sind formal zyklenfrei, aber die Verifikationslogik ist an mehreren Stellen zirkulär.** Beispiel: Schritt 6 hängt von Schritt 5 ab (`project-plan.md:299`); die externe Verifikation 5.6 benötigt jedoch den „ersten ISIN-Fachpfad aus Schritt 6" (`project-plan.md:285`). Zusätzlich hängt Schritt 17 von allen Schritten 1–16 ab (`project-plan.md:624`), während zahlreiche frühere Schritten reale Testinstanz-/Release-Nachweise enthalten, die praktisch erst in der Endverifikation möglich sind. Der Plan definiert nicht, ob solche externen Kriterien den Abschluss eines Schritts blockieren oder als übertragene Restnachweise geführt werden.
4. **Der reale Update-Nachweis hat eine unaufgelöste Artefakt-Erzeugungslücke.** Schritt 2 setzt für den ersten realen Update-Nachweis ein veröffentlichtes Erst- und Folgeartefakt voraus (`project-plan.md:193`). Nach dem geplanten Workflow entstehen Pre-Releases jedoch erst durch Merge nach `staging` (`project-plan.md:41`, `project-plan.md:641`). Der Plan erklärt nicht, wie vor oder während der Endverifikation zwei reale, vom Update-Mechanismus akzeptierte Release-Stände entstehen. Damit besteht eine semantische Zirkularität: Update-Verifikation benötigt Releases, Releases benötigen Integration, und die Projektendverifikation benötigt wiederum das Update.
5. **Der Alarmweg ist intern widersprüchlich.** Das Register behauptet als Wirkung, ein Betreiber werde informiert (`project-plan.md:123`), lässt den Empfänger aber bewusst abstrakt; Schritt 12 verlangt dann eine „Testinstanz mit aktivem abstraktem Alarmweg" (`project-plan.md:488`). Ein abstrakter Alarmweg ist kein ausführbarer oder nachweisbarer Kommunikationsweg.
6. **Die verbindlichen Validierungswerte stehen nicht an der ausführenden Stelle und die 50-%-Zeilenregel bleibt nicht eindeutig.** Die Werte 72 Stunden, 10 Kalendertage, 98–102 % und 50 % stehen in den allgemeinen Entscheidungen (`project-plan.md:39`, `project-plan.md:712-713`). Schritt 3 spricht dagegen nur von „konkreten Schwellwerten" und „plausiblen" Prüfungen (`project-plan.md:207`, `project-plan.md:221`), ohne die Zahlen als Abnahmeverhalten festzuschreiben. Außerdem bleibt „verdächtig/ablehnend" (`requirement.md:214`, `project-plan.md:713`) keine deterministische Regel.
7. **Der Integrations-/Upstream-Abgleich aus `integration.md` fehlt vollständig.** Die Eingabe verlangt eine erste Prüfung nach dem ersten erfolgreich gemergten Entwicklungsschritt und erneut vor Projektabschluss (`integration.md:7-9`). Ein eigener Volltextabgleich fand `upstream`, `Upstream-Abgleich`, `Integrationsziel` und `Zielintegrationsbranch` im Projektplan jeweils 0-mal. Zusätzlich passt die Formulierung „gemergter Entwicklungsschritt" nicht ohne weitere Klärung zum geplanten einzelnen, kontinuierlich aktualisierten Draft-PR.
8. **Das Positionsmodell ist gegenüber der Muss-Anforderung unvollständig.** Die Anforderung verlangt soweit verfügbar ISIN, Name, Ticker, Gewicht, Land, Sektor, Währung und Asset-Klasse (`requirement.md:45`). Eine eigene Volltextzählung ergab im Projektplan 0 Treffer für `Ticker` und 0 Treffer für `Asset-Klasse`; Schritt 5 zählt nur Name, ISIN, Gewicht und Land/Sektor/Währung auf (`project-plan.md:281`). Ebenso fehlt die geforderte Quellen-URL in der Adapter-Selbstbeschreibung (`requirement.md:44`): `Quellen-URL` kommt im Plan 0-mal vor.
9. **Die harte Löschung ist nicht vollständig in den ausführenden Schritt übertragen.** Die Nutzerentscheidung verlangt Auditing des Löschereignisses und unveränderte Backups (`requirement.md:217`). Schritt 15 verlangt Bestätigung und Historienentfernung (`project-plan.md:579`), aber weder den Audit-Nachweis des Löschereignisses noch den Nachweis, dass vorhandene Backups unverändert bleiben. Die Wiederholung der Entscheidung in den offenen Punkten (`project-plan.md:716`) ersetzt kein Schritt-Akzeptanzkriterium.

## unbekannt

1. **Inhalt und Verfügbarkeit der referenzierten Umgebungsbeschreibung Revision `r1`:** Der Plan nennt sie (`project-plan.md:24`), enthält aber weder eine reproduzierbare Zusammenfassung noch Ziel-Framework, Betriebssysteme, Testinstanz-Fähigkeiten oder Referenz-Commit. Im Repository wurde keine solche Umgebungsbeschreibung gefunden.
2. **Konkrete .NET-/SDK- und Node-Festlegung:** Die Bestandsaufnahme benennt die unentschiedene .NET-Hauptversion sowie die Abweichung lokales Node 24 versus Referenz-CI Node 26 (`inventory.md:131`, `inventory.md:307-309`). Der Projektplan löst beides nicht; `net10`, `net11`, `.NET 10`, `.NET 11` und `global.json` kommen jeweils 0-mal vor.
3. **Existenz und tatsächlicher Berechtigungsumfang des beschränkten GitHub-Tokens** sowie die Betreiberfreigabe für ein kontrolliertes Test-Issue.
4. **Verfügbarkeit und Eigenschaften der Testinstanz**, insbesondere ausreichende Kalenderzeit, Alarmempfangsmöglichkeit, Browserzugang und Möglichkeit zur Netz-/Egress-Beobachtung.
5. **Reale Erreichbarkeit der HSBC-, iShares- und Spiegelquellen** zum jeweiligen Verifikationszeitpunkt; bei iShares zusätzlich die reproduzierbare Überwindung beziehungsweise zulässige Umgehung des Bot-Schutzes.
6. **Konkrete erforderliche Branch-Checks:** Die Bestandsaufnahme stellt fest, dass derzeit keine erforderlichen Statuschecks konfiguriert sind (`inventory.md:30`). Der Plan sagt nur, die Projekt-CI müsse eigene erfolgreiche Checks liefern (`project-plan.md:718`), ohne benannte Pflichtchecks oder eine Owner-Eskalation zur Branch-Protection-Festlegung.
7. **Owner-Verhalten für Merge und Promotion** sowie die Erzeugung eines zweiten realen Release-Kandidaten für den Update-Nachweis.
8. **Inhaltliche Eignung des Community-Projekts `ucits-etf-issuer-holdings`:** Es liegt laut Bestandsaufnahme nicht lokal vor (`inventory.md:121`); der Plan schiebt die Prüfung in spätere Lifecycles (`project-plan.md:34`), ohne Ergebnis oder Eskalation.

## Ergebnis

**Status:** Projektplan lückenhaft

Der Plan ist in wichtigen formalen Dimensionen stark: Er erkennt die Dienstform und Pflichtstufe 1, enthält 17 strukturierte Schritte, ein großes Kettenregister, Fehler-Injektionen, Kalenderzeit-Gatter, Stabilitätsbilanzen und überwiegend konkrete lokale oder externe Verifikationsorte. Die Übersichtstabelle ist formal konsistent und der Abhängigkeitsgraph ist zyklenfrei.

Diese Stärken reichen aber nicht für „vollständig". Entscheidende Muss-Inhalte fehlen oder sind nicht in ausführbare Schritte übertragen: keine Lifecycle-Übergabe in allen 17 Schritten, keine operative Absicherung von Draft-PR und `status.html` ab dem ersten Commit, fehlende Positionsfelder Ticker/Asset-Klasse, fehlende Adapter-Quellen-URL, nicht operationalisierte Lösch-Auditierung/Backup-Aussage, kein konkreter Alarmempfänger, kein belastbarer Nachweis der GitHub-Token-Beschränkung, kein tragfähiger Release-/Update-Sequenzplan und kein Upstream-Abgleich. Hinzu kommen ungelöste technische Festlegungen zur Zielplattform und mehrere externe Verifikationsrisiken ohne präzise Eskalation.

## Abgleich Anforderung ↔ Entwicklungsschritte

| Anforderung / Kriterium | Zuständige Schritte laut Plan | Abdeckung | Prüfbefund |
|---|---:|---|---|
| Muss: Kern-API `holdings`/`status`, Zustände, keine Simulation | 3, 5, 6, 17 | teilweise | Zustände und API sind gut abgedeckt; das Positionsmodell verliert Ticker und Asset-Klasse. |
| Muss: Snapshot-Historie, `history`, `changes`, Stichtag, Quelle, Teildeckung | 3, 8, 10, 17 | weitgehend abgedeckt | Append-only, Quelle, Stichtag und Differenzen sind zugeordnet. |
| Muss: Tägliche Aktualisierung nur aktiviert, Fehlerfall und `stale` | 11, 12, 17 | teilweise | Ablauf ist umfassend geplant; Schwellen- und Gatteroperationalisierung bleibt teils unklar. |
| Muss: Pflichtvalidierung Zeilen/Gewicht/Frische und sichtbare Adapter-Gesundheit | 3, 11, 17 | teilweise | Werte stehen global, aber nicht verbindlich in den Schritt-Akzeptanzkriterien; 50-%-Regel ist nicht deterministisch. |
| Muss: Adapter-SPI inklusive Erkennung, Abruf, Normalisierung, Selbstbeschreibung | 5, 9, 10 | teilweise | Grundstruktur vorhanden; Quellen-URL, Ticker und Asset-Klasse fehlen. |
| Muss: Spiegelquellen mit Teildeckung und offizielle Zugänge als Issue/Pflegehinweis | 10, 17 | teilweise | Fachlich abgedeckt, aber konkrete externe Quellen und Eskalation fehlen. |
| Muss: iShares-Produkt-ID-Cache | 9, 11, 17 | weitgehend abgedeckt | Cache, Neustart und Invalidierung sind klar geplant. |
| Muss: Emittenten-Schonung | 5, 9, 11 | abgedeckt | Serielles Verhalten, kein Listen-Scan und Abrufzählung sind vorgesehen. |
| Muss: Bootstrap, erster Administrator, geschlossene Registrierung, Benutzerverwaltung | 14, 17 | abgedeckt | Inklusive Parallelfall und Cookie-Sitzung. |
| Muss: Client-Verwaltung, Token, Hash, Rotation, IP, Scopes, letzte Nutzung | 4, 13, 15, 17 | weitgehend abgedeckt | Kern ist stark; der zusätzliche vor-UI-Ersteinrichtungsweg ist sicherheitsarchitektonisch nicht vollständig eingeordnet. |
| Muss: einheitliche Authentifizierung/Autorisierung für HTTP und MCP | 4, 13, 15, 17 | abgedeckt | Berechtigungsmatrix ist klar vorgesehen. |
| Muss: Master-Schalter inklusive UI- und API-Sichtbarkeit | 11, 15, 17 | teilweise | Verhalten ist beschrieben; der negative Nachweis aller realen Netzwege ist unzureichend bestimmt. |
| Muss: ISIN-Verwaltung inklusive Sperren und harter Löschung | 11, 15, 17 | teilweise | Sperr-/Löschverhalten vorhanden; Audit des Löschereignisses und Backup-Unverändertheit fehlen im Schritt. |
| Muss: Update-Prozess über `msTools.Updater`, Integrität, Neustart, UI/MCP | 2, 13, 16, 17 | teilweise | Architektur vorhanden; GitHub-Releases des Fondslupe-Repos sind im Umsetzungsschritt nicht ausdrücklich genannt und reale Vor-/Zielartefakte bleiben sequenziell ungelöst. |
| Muss: MCP-Datenanalyse und Update-Steuerung mit gemeinsamer Sicherheit | 13, 16, 17 | abgedeckt | Fachlich und berechtigungsbezogen gut zugeordnet. |
| Muss: Skill-Paket | 16 | abgedeckt | Download und Geheimnisfreiheit sind vorgesehen. |
| Muss: Adapter-Gesundheit, `/health`, Backup/Export | 1, 2, 11, 17 | teilweise | Endpunkte und Backup-Schritt existieren; die Backup-/Restore-Kette fehlt im Kettenregister. |
| Muss: GitHub-Issue-Automatik mit minimalem Secret | 7, 17 | teilweise | Verhalten ist geplant; Beschränkung des Tokens ist ohne Negativ-/Berechtigungsnachweis unbewiesen. |
| Muss: lokaler/privater Betrieb, kein öffentlicher Dienst | 1, 17 implizit | unzureichend | Es gibt kein Akzeptanzkriterium für Bindung/Exposition oder eine Installationsprüfung gegen öffentliche Erreichbarkeit. |
| Muss: Repository-/Release-Workflow, Artefakte, Installationsanleitung, Hooks | 1, 17 | teilweise | Grundsätzlich umfassend; Branch-Checks, Upstream-Abgleich und Release-Sequenz bleiben offen. |
| Muss: Tests ohne Netz und CI auf `staging` | 1, alle fachlichen Schritte, 17 | weitgehend abgedeckt | Testgrundsatz ist klar; Pflichtcheck-Namensgebung fehlt. |
| Muss: Draft-PR ab erstem Commit und Aktualisierung nach jedem Schritt | projektübergreifend, 17 | unzureichend | Zeitkritische Pflicht ist nicht in Schritt 1 und allen Folgeschritten verankert. |
| Muss: `status.html` mit Lifecycle-Fortschritt und Zwischenschritten | projektübergreifend, 17 | unzureichend | Kein Umsetzungsort und kein früher Gate-Nachweis. |
| Eingabe `integration.md`: Upstream-Abgleich | keine | fehlt | Im Projektplan 0 Treffer für den Upstream-Abgleich. |
| AK 1 Bootstrap/Registrierung | 14, 17 | abgedeckt | Lokale und externe Nachweise benannt. |
| AK 2 Benutzeranlage/Anmeldung | 14, 17 | abgedeckt | Lokale und externe Nachweise benannt. |
| AK 3 Client-Token, Sperrung, Widerruf | 4, 13, 15, 17 | abgedeckt | Hash-, Rotations- und Sofortwirkungstests vorhanden. |
| AK 4 Master-Schalter stoppt alle Netzabrufe | 11, 15, 17 | teilweise | Verhalten geplant, aber negativer Gesamtnetzwerkbeweis unzureichend. |
| AK 5 ISIN hinzufügen/sperren/löschen | 11, 15, 17 | teilweise | Kern abgedeckt; Audit/Backup-Aussagen der Löschung fehlen. |
| AK 6 HSBC und iShares reale validierte Positionen | 5, 6, 9, 17 | extern gefährdet | Konkrete Testinstanz-Nachweise vorhanden; iShares besitzt keine Eskalation bei Bot-Schutz. |
| AK 7 Unbekannte ISIN `pending` → `available` | 6, 9, 17 | abgedeckt | Lokale kontrollierte und externe Nachweise benannt. |
| AK 8 Tägliche versionierte Snapshots und `changes` | 3, 8, 11, 17 | abgedeckt | Lokale Logik und Kalendergatter vorgesehen. |
| AK 9 Manipuliertes/veraltetes Fixture → kein Überschreiben, `stale`, Gesundheitsmeldung | 3, 11, 17 | teilweise | Grundmechanik gut; Schwellenregeln und exakte zeitliche Erwartung müssen präzisiert werden. |
| AK 10 `/health` und Adapter-Gesundheit auf Testinstanz | 1, 11, 17 | abgedeckt | Konkrete externe Verifikation vorhanden. |
| AK 11 Tests ohne Netz, CI grün | 1, alle, 17 | abgedeckt | Netzverbot und CI-Nachweis sind vorgesehen. |
| AK 12 Keine Secrets/Pfade; Tokens nur als Hash | 1, 4, 7, 15, 17 | abgedeckt | Secret-Scans und Persistenz-/Logprüfung vorgesehen. |
| AK 13 Scope-Matrix und Freischaltung ohne Rotation | 4, 8, 13, 15, 17 | abgedeckt | HTTP/MCP-Matrix vorhanden. |
| AK 14 Update automatisiert, MCP-steuerbar, UI-sichtbar | 2, 13, 16, 17 | teilweise | Lokale Nachweise gut; reale Release-/Zielversionssequenz ungelöst. |
| AK 15 Beschränktes GitHub-Token in maschinellen Secrets | 7, 17 | unbewiesen | Funktionsnachweis ersetzt keinen Beschränkungsnachweis. |
| AK 16 iShares-Produkt-ID-Cache | 9, 11, 17 | abgedeckt | Zählende Tests, Neustart und reale Beobachtung vorgesehen. |
| AK 17 Abschließender PR nach `staging`, Checks grün | 17 | teilweise | Ziel vorhanden; „erforderliche Checks" sind wegen fehlender Branch-Protection-Klärung nicht konkret. |
| AK 18 Pre-Release/Stable-Release nach Merge | 1, 17 | extern offen | Nachweis ist benannt, aber von Owner-Merge/Promotion abhängig und ohne Eskalation. |
| AK 19 Windows- und Linux-Artefakte je Release | 1, 17 | extern offen | Nachweis ist benannt; reale Release-Verfügbarkeit bleibt abhängig. |
| AK 20 Installationsanleitung und Git-Hooks | 1, 17 | abgedeckt | Pattern-Bezug und frische Installation sind vorgesehen. |
| AK 21 Draft-PR ab erstem Commit, Aktualisierung je Schritt, frühe Checks | projektübergreifend, 17 | unzureichend | Nicht als fortgesetzter Gate-Mechanismus verankert. |
| AK 22 `status.html` mit Lifecycle-Fortschritt | projektübergreifend, 17 | unzureichend | Kein ausführender Schritt und keine Implementierungsstelle benannt. |

## Abhängigkeitsprüfung

Eine selbst ausgeführte Auswertung der 17 Schrittabschnitte und der Übersichtstabelle ergab:

- 17 Schritte in der Reihenfolge 1–17; 17 Übersichtszeilen.
- Die Abhängigkeiten in den Schrittabschnitten stimmen in allen 17 Fällen mit der Übersichtstabelle überein.
- Es gibt keine Selbstabhängigkeit, keine Vorwärtsverweise auf höhere Schrittnummern und keine fehlenden referenzierten Schritte.
- Die topologische Prüfung fand keinen formalen Zyklus.
- Das Kettenregister enthält 64 Zeilen. Alle 64 IDs werden mindestens einmal in den `Zugeordnete Kettenglieder`-Zeilen genannt; unbekannte oder nicht erwähnte IDs wurden nicht gefunden.

Trotz der formal zyklenfreien Tabelle ist die Abhängigkeitsplanung nicht vollständig konsistent:

1. **Verifikationsinversion Schritt 5 ↔ Schritt 6:** Schritt 6 benötigt Schritt 5, aber das externe Kriterium 5.6 benötigt den Fachpfad aus Schritt 6.
2. **Endverifikationsstau:** Schritt 17 benötigt alle vorherigen Schritte, während reale Nachweise der vorherigen Schritte praktisch von Installation, Releases und Betrieb abhängen, die erst im Endausbau vollständig verfügbar sind. Es fehlt ein Regelwerk für vorläufigen Schritt-Abschluss mit übertragenen Restnachweisen.
3. **Release-/Update-Sequenz:** Es ist unklar, wie zwei reale veröffentlichte Update-Stände vor dem Nachweis entstehen, wenn Releases erst nach Merge entstehen.
4. **Integrationseingabe nicht abgebildet:** Der geforderte Upstream-Abgleich hat keinen Schritt und keine Abhängigkeit.
5. **Emitterbezogene Wiederholung im Kettenregister ist unscharf:** Für iShares und Spiegelquellen werden bestehende IDs A5–A8/A13 nur „ergänzend" genannt. Die verantwortliche Schrittspalte bleibt aber bei den früheren Schritten; damit ist nicht eindeutig, wann die erweiterte Kette erneut als bewiesen oder als rückgefallen gilt. Verschwinden tut der Übergang nicht, seine erneute Beweisverantwortung ist jedoch unscharf.

## Verifizierbarkeitsprüfung

Quantitativer Befund aus eigener Auszählung des Plans:

- 98 Vorkommen von `[lokal verifizierbar]` und 28 Vorkommen von `[externe Verifikation`.
- Alle 17 Schritte enthalten jeweils einen Abschnitt `Betriebsnachweise` sowie Angaben zu Fehler-Injektionen, Kalenderzeit-Gatter beziehungsweise Nichtanwendbarkeit, Stabilitätsbilanz, konkretem Verifikationsort und nicht anwendbarer Injektion.
- Alle 64 Kettenregisterzeilen besitzen acht gefüllte Tabellenfelder inklusive Besitzerrolle, Ausfallsignatur, Beweisweg, Status und Schritt.

Diese formale Vollständigkeit bedeutet aber noch keine ausreichende Verifizierbarkeit:

1. **Externe Verifikation ist teilweise nur eine Voraussetzungsliste.** Formulierungen wie „bereitgestellte Testinstanz", „erreichbare Quelle" oder „Betreiberfreigabe" benennen zwar die Voraussetzung, aber nicht immer Messmethode, Beweisartefakt, verantwortliche Eskalation und Verhalten bei Nichterfüllung.
2. **AK 15 ist nicht ausreichend verifizierbar:** Der tatsächliche Mindestumfang des GitHub-Tokens braucht einen Berechtigungs- oder Negativnachweis; er kann nicht allein aus erfolgreicher Issue-Erstellung folgen.
3. **AK 14/18/19 hängen an einer nicht gelösten Release-Sequenz.** Externe Verifikationsorte sind genannt, doch die Erzeugung der benötigten Vor- und Zielartefakte ist nicht als ausführbarer Weg beschrieben.
4. **AK 4 benötigt eine stärkere negative Beweisführung.** Lokale Testdoubles reichen nicht ohne weiteres für alle möglichen realen Netzwege.
5. **AK 6 ist extern konkret benannt, aber bei iShares ohne Eskalation nicht robust.** Da lokale Tests fixture-basiert bleiben müssen, hängt der Muss-Nachweis an einem bekannt riskanten Live-Zugriff.
6. **AK 17 ist erst nach Festlegung benannter Pflichtchecks präzise prüfbar.** „Alle erforderlichen Checks" ist derzeit wegen fehlender Branch-Protection-Konfiguration de facto leer.
7. **AK 21 und 22 sind nachträglich nicht reparierbar.** Nur eine nachträgliche Inspektion in Schritt 17 reicht nicht; die Einhaltung muss ab dem ersten Commit und bei jedem Schritt gatefähig sein.
8. **Die Umgebungsreferenz ist nicht belastbar.** Revision `r1` wird genannt, aber nicht reproduzierbar beschrieben. Gleichzeitig fehlen Ziel-Framework und SDK-/Node-Festlegung. Lokale Infrastrukturdetails werden zwar zutreffend vermieden, doch die abstrakte Referenz ist zu inhaltsleer.

## Fehlende oder unvollständige Punkte

1. Lifecycle-Zuordnung/Übergabe für alle 17 Entwicklungsschritte.
2. Verbindlicher Mechanismus für Draft-PR-Erstellung mit dem ersten Commit, Aktualisierung nach jedem Schritt, frühzeitige Check-Beobachtung und Fail-fast-Diagnose.
3. Verbindlicher Umsetzungsort und früher Gate-Nachweis für Lifecycle-Fortschritt in `status.html`.
4. Ticker und Asset-Klasse im Positionsmodell sowie Quellen-URL in der Adapter-Selbstbeschreibung.
5. Audit-Nachweis des ISIN-Löschereignisses und Nachweis unveränderter bestehender Backups.
6. Deterministische Validierungsregeln mit den entschiedenen Werten 72 Stunden, 10 Kalendertage, 98–102 % und eindeutiger 50-%-Zeilenregel direkt in den zuständigen Schritten.
7. Konkreter Alarmkanal, Empfängerrolle/Empfangsnachweis und Rücksetzweg der Sonde.
8. Backup-/Restore-Kette im Kettenregister.
9. Eindeutige Behandlung externer Restnachweise: welche Schritte trotz fehlender Testinstanz abgeschlossen werden dürfen und welche Nachweise in Schritt 17 übertragen werden.
10. Auflösung der Vor-/Zielrelease-Erzeugung für die reale Update-Verifikation.
11. Ausdrückliche Festlegung der Release-Prüfung gegen die GitHub-Releases des Fondslupe-Repositorys im Umsetzungsschritt.
12. Upstream-Abgleich nach `integration.md`, inklusive Klärung des Begriffs „gemergter Entwicklungsschritt" beim kontinuierlichen Draft-PR.
13. Reproduzierbare Umgebungsreferenz sowie verbindliche .NET-/SDK-/Node-Festlegung.
14. Benannte Pflichtchecks beziehungsweise präzise Owner-Eskalation zur Branch-Protection-Konfiguration.
15. Nachweis oder betriebliche Schutzmaßnahme gegen unbeabsichtigte öffentliche Exposition des Dienstes.
16. Konkrete JPMorgan-/BNP-Spiegelquellen, deren Stichtags- und Teildeckungsinterpretation sowie Eskalation bei Nichterreichbarkeit.
17. Technische Vorabklärung/Eskalation für den iShares-Akamai-Zugriff.
18. Eindeutige Re-Beweisverantwortung für Kettenübergänge, wenn spätere Adapter dieselben generischen Übergänge erweitern.
19. Präziser Beschränkungsnachweis für das GitHub-Issue-Token.
20. Stärkerer Gesamtnetzwerk-Negativnachweis für Master-Aus.

## Hinweise

- Vollständig gelesen und gegengeprüft wurden `requirement.md` (239 Zeilen), `inventory.md` (335 Zeilen), `integration.md` (9 Zeilen) und `project-plan.md` (722 Zeilen).
- Die quantitativen Aussagen stammen aus selbst ausgeführten Skriptzählungen am Projektplan: 17 Schritte, 17 Übersichtszeilen, 64 Kettenregisterzeilen, keine leeren Registerzellen, keine formalen Abhängigkeitszyklen, keine Abweichung zwischen Schritt- und Übersichtsabhängigkeiten, 98 lokale und 28 externe Verifikationsmarker.
- Die Schlüsselwortprüfung ergab: keine Lifecycle-Zuordnung in 17/17 Schritten; `Draft-Pull`/`Draft-PR` fehlt in den Schritten 1–16 und kommt nur im Endschritt beziehungsweise global vor; `status.html` fehlt ebenfalls in den Schritten 1–16; `Ticker`, `Asset-Klasse`, `Quellen-URL` und `GitHub-Releases des Fondslupe-Repos` kommen jeweils 0-mal im Plan vor.
- Die Bestandsaufnahme ist an einzelnen Stellen älter als die späteren Nutzerentscheidungen, nennt beispielsweise noch 20 Akzeptanzkriterien und offene Schwellwerte. Der Projektplan verwendet dagegen bereits 22 Akzeptanzkriterien und die entschiedenen Werte. Das wurde nicht als Planfehler gewertet.
- Es wurden keine Korrekturen am Projektplan oder an anderen Dateien vorgenommen; ausschließlich diese Prüfdatei wurde erstellt.
