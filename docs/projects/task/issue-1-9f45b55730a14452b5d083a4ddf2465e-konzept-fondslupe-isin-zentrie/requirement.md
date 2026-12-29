# Anforderung: Fondslupe — ISIN-zentrierter Holdings-Webservice mit Emittenten-Adaptern und Snapshot-Historie

**Quelle:** `issue.md` (Aufgaben-ID 9f45b557-30a1-4452-b5d0-83a4ddf2465e, verknüpftes Issue #1), Entscheidungsstand 29.12.2026 einschließlich der ergänzten Auslieferungsstrategie für frühe nutzbare Milestone-Releases.

## Ziel

Ein eigenständiger Webservice mit ISIN-zentrierter Abfrage von ETF-/Fondsbeständen (Holdings) und webbasierter Verwaltungsoberfläche:

- Wird eine ISIN angefragt und ist sie unbekannt, wird der erste Datenabruf beim Emittenten angestoßen (Lazy-Loading-Cache).
- Ab dann erfolgt die Aktualisierung täglich, mit versionierter Speicherung der Snapshots — Änderungen der Zusammensetzung bleiben als Zeitreihe nachvollziehbar.
- Kann für einen Emittenten keine offene Quelle gefunden werden, entsteht ein Issue zur Adapter-Entwicklung; der Dienst antwortet ausdrücklich „nicht unterstützt" statt mit Lücken oder Schätzwerten.

Fachlicher Hintergrund: ETF-/Fondsbestände sind für einen Look-Through des eigenen Depots notwendig (belegt durch die manuelle Analyse vom 28.12.2026, „Wahre Positionen", die versteckte Klumpenbildung durch Doppelhaltung direkter und indirekter Positionen sichtbar machte). Es gibt kein zentrales öffentliches Register für UCITS-Fondsbestände; die Emittenten veröffentlichen Bestände auf ihren eigenen Websites — jeder in eigener Technik, eigenem Format, eigener Aktualität. Diese Heterogenität soll nicht in konsumierenden Anwendungen (insbesondere FinanceManager) gelöst werden, weil die Adapter eine eigene Reparatur- und Release-Kadenz benötigen: Sie brechen, wann immer ein Emittent seine Website umbaut.

## Auslieferungsstrategie: frühe nutzbare Milestones

Ergänzende Produktentscheidung vom 29.12.2026: Das Projekt wird nicht als ein einzelner, erst spät mergebarer Großzustand ausgeliefert, sondern als Folge kleiner, jeweils mergefähiger Milestones. Ziel ist eine frühe installierbare und aktualisierbare Version, damit Betrieb, Updateweg, MCP-Zugang und FinanceManager-Anbindung parallel zur fachlichen Weiterentwicklung reifen können.

- Die erste für Installation und Agentenbetrieb freigegebene Version dient zunächst der realen Betriebsprüfung auf der lokalen Testinstanz: Health, Persistenzgrundlage, Update-Workflow, Release-Artefakte und abgesicherter maschineller Zugang müssen früh unter realen Bedingungen funktionieren. Sie ist noch keine fachlich voll nutzbare Datenquelle.
- Der Agent soll diese erste Version nutzen können, um den anwendungseigenen MCP-Zugang kontrolliert zu registrieren und spätere neue Versionen automatisiert einzuspielen. Daher gehören die Update-Steuerung über MCP und die echte Client-Token-Infrastruktur in den frühen Betriebs-Milestone — nicht erst in die späte Endausbaustufe.
- Ein fester oder hart codierter API-Token ist ausdrücklich keine zulässige Zwischenlösung. Bereits diese erste für Installation und Agentenbetrieb freigegebene Version nutzt das endgültige Modell: zufällige opake Client-Tokens, serverseitig nur als Hash, mit Scopes und sofortiger Sperrbarkeit. Bis zur späteren Client-Verwaltungs-UI erfolgt die Provisionierung über einen lokalen, dokumentierten CLI-/Setup-Weg auf derselben Datenhaltung und demselben Authentifizierungsmodell.
- Eine frühe ISIN-API ohne echte Emittentenabrufe ist nur ein Vertragsmeilenstein für parallel beginnende Konsumentenintegrationen (Authentifizierung, Polling, Zustände, Fehlerbehandlung). Die erste fachlich sinnvoll nutzbare Datenversion entsteht mit dem ersten realen validierten HSBC-Snapshot.
- Sobald ein für die Anbindung geeignetes Release vorliegt, soll eine Linux-Installation auf derselben Linux-Maschine wie der produktive FinanceManager mit Reverse-Proxy-Anbindung aufgebaut werden. Details dieser Topologie bleiben maschinenlokal und werden nicht im öffentlichen Repository festgehalten.
- Die produktive Linux-Einrichtung ist ein eigener Milestone mit erstem produktivem MCP-gesteuertem Update. Danach wird bei jeder neuen Version die produktive Aktualisierung überwacht — teils MCP-ausgelöst, teils über ein konfigurierbares automatisches nächtliches Self-Update. Der Projektplan weist je Schritt aus, ab wann jeweils eine installierbare Version vorliegt.
- Jeder Projektschritt beziehungsweise Milestone endet in einem eigenen Pull Request gegen `staging`. Ein solcher Pull Request wird bereits mit dem ersten Implementierungscommit als Draft erstellt und während des Milestones kontinuierlich aktualisiert; nach dem Merge entsteht das jeweilige Pre-Release. Der nächste Milestone beginnt mit einem neuen Pull Request.

## Fachliche Anforderungen

### ISIN-Abfrage (Kern)

- `GET /api/funds/{isin}/holdings` liefert den aktuellsten validierten Snapshot: Positionen mit Name, ISIN, Gewicht, soweit vom Emittenten geliefert Land/Sektor/Währung; dazu Emittenten-Stichtag, Abrufzeitpunkt und Quelle (Emittent oder benannter Spiegel).
- `GET /api/funds/{isin}/status` liefert Zustand, Emittent, letzten erfolgreichen Abruf und Validierungsmetriken.
- Unbekannte ISIN: Die Anfrage registriert den Fonds als gewünscht und stößt Emittenten-Erkennung und Erstabruf an. Die API antwortet nicht blockierend mit dem Endresultat, sondern mit Zustand `pending`; Konsumenten rufen später erneut ab.
- Unbekannter Emittent oder fehlende offene Quelle: Zustand `unsupported`, automatisches Issue zur Adapter-Entwicklung.
- Zustände sind explizit und maschinell abfragbar: `available`, `pending`, `unsupported`, `stale`. Der Dienst simuliert niemals Daten („Ehrlichkeit vor Vollständigkeit").

### Snapshot-Historie und Zeitreihen

- Snapshots werden append-only mit Emittenten-Stichtag und Abrufzeitpunkt gespeichert — Historie statt Überschreiben. Die Historie ist der einzige nicht reproduzierbare Datenbestand des Systems, da Emittenten keine historischen Stände nachliefern.
- `GET /api/funds/{isin}/history` liefert die Snapshot-Folge (Stichtage, Kennzahlen); `GET /api/funds/{isin}/changes` die Positionsdifferenzen über wählbare Zeiträume.
- Der Emittenten-Stichtag wird aus den Quelldaten übernommen, nicht aus dem Abrufdatum geraten.
- Jeder Snapshot führt seine Quelle mit (Emittent oder benannte Spiegelseite); bei Spiegelquellen ist das Pflicht. Teildeckung muss als solche ausgewiesen werden.

### Tägliche Aktualisierung

- Alle jemals angefragten (und unterstützten, nicht gesperrten) ISIN werden einmal täglich erneuert — nur im aktivierten Zustand der Anwendung.
- Neuer Snapshot nur bei Validierungserfolg; bei Abruf- oder Validierungsfehler bleibt der letzte valide Snapshot online und der Fonds geht nach der festgelegten Standardfrist von 72 Stunden ohne erfolgreichen validierten Erneuerungslauf in Zustand `stale` über.

### Validierung

- Validierung ist Pflichtbestandteil: Jeder importierte Snapshot wird gegen Metriken geprüft (Zeilenzahl plausibel, Gewichtssumme ≈ 100 %, Datenstand frisch).
- Verletzungen erzeugen einen sichtbaren Adapter-Gesundheitszustand — stille Veraltung ist der zu verhindernde Hauptfehler.

### Adapter-Architektur

- Plugin-Schnittstelle je Emittent: Erkennung, Abruf, Normalisierung in das einheitliche Positionsmodell, Selbstbeschreibung (Name, Quellen-URL).
- Normalisierung je Position, soweit verfügbar: ISIN, Name, Ticker, Gewicht in Prozent, Land, Sektor, Währung, Asset-Klasse.
- Spiegelquellen (nicht emittentenamtliche Quellen) sind für Übergangs-Adapter zulässig (Entscheidung zu BNP/JPM), müssen aber je Snapshot ausgewiesen werden; die Suche nach offiziellen Zugängen bleibt als Issue erhalten.
- iShares Produkt-ID-Mapping: Die ISIN→Produkt-ID-Auflösung wird lokal persistent gehalten und nur bei Abruf-Fehlschlag invalidiert und neu aufgelöst — nicht bei jedem Abruf (Entscheidung 13).

### Emittenten-Schonung

- Täglich ein Abruf je ISIN, keine Schleifen über Fondslisten, keine parallelen Massenabfragen. Browser-Imitation ja, Last nein.

### UI: Bootstrap und Benutzerverwaltung

- Enthält die Datenbank keinen Benutzer, leitet jeder Aufruf der UI auf ein Registrierungsformular um. Der erste registrierte Benutzer wird automatisch Administrator.
- Nach der Erstregistrierung ist die öffentliche Registrierung dauerhaft geschlossen — das Formular ist nicht mehr erreichbar.
- Weitere Benutzer legt ausschließlich der Administrator in der UI an (mit initialen Zugangsdaten; Passwort-Änderung durch den Benutzer selbst).
- Benutzer melden sich interaktiv an (Cookie-basierte Sitzung). Benutzer- und Client-Authentifizierung sind strikt getrennte Welten: Clients sind keine Benutzer und erhalten keine Benutzerkonten.

### UI: Client-Verwaltung und Authentifizierung

- Der Administrator verwaltet Clients (maschinelle Konsumenten wie den FinanceManager) als eigene Objekte: anlegen, umbenennen, sperren/entsperren, löschen.
- Je Client wird ein opakes API-Token (256 Bit Entropie) erzeugt. Das Token wird einmalig bei Erstellung angezeigt und ist danach nicht mehr einsehbar; serverseitig wird ausschließlich der Hash gespeichert. Token-Rotation erzeugt ein neues Token und invalidiert das alte.
- Solange die Client-Verwaltungs-UI noch nicht ausgebaut ist, erfolgt die erstmalige Client-Provisionierung über einen lokalen, dokumentierten CLI-/Setup-Weg. Dieser Weg nutzt dasselbe Datenmodell, denselben Hash-/Scope-Mechanismus und dieselbe Auditierbarkeit wie die spätere UI; es entsteht kein abweichender oder später zu migrierender Sonderzugang. Die UI übernimmt später die Verwaltung genau dieser Clients.
- Optional je Client: IP-Einschränkung (Liste erlaubter Quelladressen) als zweite Absicherung im LAN.
- Pro Client sind sichtbar: letzte Nutzung (Zeitpunkt, Endpunkt), Status, Erstellungs-/Rotationsdatum.
- Jeder Client erhält Endpunkt-Rechte (Scopes), die der Administrator einzeln freischaltet: mindestens `data:read` (aktuelle Bestände), `analysis:read` (Historie/Änderungen), `update:control` (Update-Status und -Steuerung), `admin` (Verwaltungs-Endpunkte). Ein Client ohne Scope kann nichts; neue Endpunktgruppen sind für bestehende Clients zunächst gesperrt (keine impliziten Rechte).
- Token-Authentifizierung und Scope-Autorisierung gelten einheitlich für HTTP-API und MCP-Endpunkt — es gibt genau eine Authentifizierungs- und Autorisierungsinfrastruktur; der MCP-Endpunkt ist keine Parallelwelt, sondern eine weitere Oberfläche derselben abgesicherten API.
- Alle `/api/`-Endpunkte erfordern ein gültiges Client-Token; die UI ist unter eigenen Routen erreichbar und erfordert die interaktive Anmeldung.
- Authentifizierungsentscheidung (begründet in issue.md): opake API-Tokens pro Client — serverseitig geprüft und damit in derselben Sekunde widerrufbar, einmalig sichtbar, als Hash gespeichert, konstantzeitig verglichen. Keine Client-Zertifikate, kein OAuth2-JWT-Apparat in der ersten Stufe, aber upgrade-offen (ein OAuth2-Endpunkt kann später parallel ergänzt werden, ohne die Token-Welt zu brechen).

### UI: Funktionssteuerung (Master-Schalter)

- Der Administrator kann die Anwendungsfunktionen insgesamt aktivieren und deaktivieren.
- Im deaktivierten Zustand finden keine Datenabrufe statt: weder der tägliche Aktualisierungslauf noch On-Demand-Erstabrufe. Bereits gespeicherte Snapshots bleiben lesbar — die Deaktivierung stoppt die Netz-Nutzung, nicht die Datenhaltung.
- Der Zustand ist in der UI jederzeit sichtbar; die Status-API spiegelt ihn maschinell lesbar wider.

### UI: ISIN-Verwaltung

- Der Administrator sieht die Liste aller erfassten ISIN mit Zustand (`available`/`pending`/`unsupported`/`stale`), Emittent, letztem Datenstand und Quelle des letzten Snapshots.
- Er kann ISIN selbst hinzufügen (ohne auf eine Konsumenten-Anfrage zu warten), sperren (kein Abruf, keine Auslieferung — z. B. bei Quellenproblemen oder rechtlichen Bedenken) und löschen (einschließlich Historie, nach Bestätigung).
- Gesperrte ISIN bleiben in der Liste sichtbar und unterscheidbar von gelöschten.

### Update-Prozess und MCP

- Automatisierter Update-Prozess von Anfang an: Integration von `msTools.Updater` bereits in der ersten Ausbaustufe (Entscheidung 9) — frühzeitig, damit Entwicklungs-Deployments der Testinstanz von Beginn an über denselben automatisierten Weg laufen wie später produktive. Architektur analog FinanceManager: Adaptermuster auf die Bibliothek (`IUpdateOrchestrator`-Implementierung über `msTools.Updater`, Referenz: `FinanceManager.Web/Services/Updates/`). Release-Prüfung gegen die GitHub-Releases des Fondslupe-Repos, Download mit Integritätsprüfung, kontrollierter Anwendungsneustart der Installation. Update-Status und -Verlauf sind in der UI sichtbar. Ergänzend existiert ein konfigurierbares automatisches Self-Update: zeitgesteuerte Release-Prüfung und Update-Anwendung ohne manuelle Auslösung (installationslokal konfigurierbar, inklusive Release-Kanal-Auswahl), unter denselben Sperr-, Integritäts- und Auditierungsregeln wie manuell ausgelöste Updates.
- MCP-Endpunkt in der Anwendung (Entscheidungen 10/11): Ein Agent mit entsprechend freigeschaltetem Client kann den Update-Prozess steuern (Status lesen, Release-Prüfung anstoßen, Update auslösen, Verlauf lesen) und — bei zusätzlicher Freischaltung — Datenanalysen über denselben Zugang durchführen. Der FinanceManager-MCP-Ausbau (Token-Wizard, Rechteeditor, Audit-Sicht) ist die Referenz für Tiefe und UX dieser Verwaltung. Für die frühe Auslieferungsstrategie ist die Update-Steuerung über MCP Teil der ersten installierbaren Betriebsversion; die Datenanalyse-Fähigkeiten des MCP können später folgen.
- Skill-Paket: Dem Benutzer wird auf der UI ein Download für einen Agenten-Skill angeboten — ein Zip-Archiv mit einem Skill, welcher die Funktionsweise des MCP erklärt und eventuell benötigte Tools enthält.
- Auditierbarkeit: Client-Zugriffe — insbesondere update-auslösende — werden mit Client-Identität, Zeitpunkt und Endpunkt protokolliert und sind in der UI einsehbar.

### Betrieb und Transparenz

- Adapter-Gesundheitszustand aggregiert abfragbar (`GET /api/adapters/health`): je Emittent letzter Erfolg, letzte Validierung, Fehlerzähler, Datenstand-Alter — zusätzlich in der UI sichtbar.
- `GET /health` (ohne Authentifizierung) für die Verifikationsinstallation.
- Snapshot-Historie ist vor Deployment- und Aufräumaktionen geschützt; ein einfacher Export/Backup-Weg der Datenbank ist vorzusehen.

### GitHub-Issue-Automatik

- Bei unbekanntem Emittenten erstellt der Dienst das Adapter-Issue automatisch im Fondslupe-Repository über ein beschränktes API-Token (Entscheidung 12): Token auf minimalen Scope beschränkt (Issues lesen/schreiben, nur dieses Repo), ausschließlich in den maschinellen Secrets — nie im Repository.

## Betroffene Bereiche

- **Eigenständiges, öffentliches Repository** `martin-stromberg/Fondslupe` (MIT-Lizenz) mit dem FinanceManager-Workflow: Feature-Branches → PR nach `staging` → CI → Promotion nach `main` (Entscheidung 1).
- **Konsumierende Anwendungen**, insbesondere FinanceManager, als Client des Dienstes; Heterogenität der Emittenten-Quellen wird bewusst nicht dort gelöst.
- **Emittenten-Quellen** der ersten Ausbaustufe (Verifikationsfälle, empirisch am 28.12.2026 erfolgreich maschinell gelesen):
  - HSBC AM — offizielles Holdings-XLS über dokumentierbare URL (ISIN `IE00B4X9L533`).
  - iShares/BlackRock — Produkt-Daten-JSON der neuen iShares-Plattform, produkt-ID-zentriert, hinter Akamai-Bot-Schutz; nur browsernahe TLS-/Header-Imitate erfolgreich; deutscher Auftritt nicht erreichbar, Daten über `targetSite`-Varianten desselben API; alter CSV-Endpunkt seit dem iShares-Umbau 2026 nicht mehr vorhanden (ISIN `DE0002635307`, `IE00B3WJKG14`, `IE00B0M63177`).
  - JPMorgan AM — Holdings-XLS wird publiziert, aber nur schwer maschinell erreichbar (JS-getriebene Produktseite); Verifikation über Archivkopie, Spiegelquelle zulässig (ISIN `IE0003UVYC20`).
  - BNP Paribas AM — Problemfall: keine offizielle maschinenlesbare Quelle gefunden; nur Top-10 über Drittseiten — Spiegelquelle mit ausgewiesener Teildeckung zulässig (ISIN `LU0192223062`).
- **Fachliche Referenzen:** Open-Source-Projekt `ucits-etf-issuer-holdings` (normalisiert sechs Emittenten in einheitlichem JSON) für Adapter-Verhalten und Datenmodell; FinanceManager für MCP-Zugänge, Token-Anzeige, Rechtevergabe und Update-Architektur.
- **Auslieferung/Release:** GitHub Releases (Pre-Release bei Merge nach `staging`, Stable-Release bei Merge nach `main`), je eine Windows- und eine Linux-Version der Anwendung; Installationsanleitung nach dem Pattern der Pattern-Collection (Webserver-Setup); Übernahme der passenden Git-Hooks aus der Pattern-Collection.

## Abläufe

### Erstabruf einer unbekannten ISIN

1. Konsument fragt `GET /api/funds/{isin}/holdings` mit unbekannter ISIN an.
2. Der Fonds wird als gewünscht registriert; Emittenten-Erkennung und Erstabruf werden angestoßen.
3. Die API antwortet sofort (nicht blockierend) mit Zustand `pending` — der Erstabruf dauert Sekunden und kann scheitern.
4. Der Konsument ruft später erneut ab; bei Erfolg und Validierung: Zustand `available` mit vollständigem Snapshot.

### Unbekannter Emittent

1. Emittenten-Erkennung scheitert oder es existiert keine offene Quelle.
2. Zustand `unsupported`; automatische Erstellung eines Issues zur Adapter-Entwicklung im Fondslupe-Repository (über das beschränkte GitHub-Token).
3. Der Dienst antwortet ausdrücklich „nicht unterstützt" — keine Lücken, keine Schätzwerte.

### Täglicher Aktualisierungslauf

1. Einmal täglich, nur im aktivierten Zustand: Erneuerung aller jemals angefragten, unterstützten und nicht gesperrten ISIN.
2. Abruf beim Emittenten (browsernahe Imitation wo nötig, aber lastschonend: ein Abruf je ISIN und Tag).
3. Validierung des Ergebnisses (Zeilenzahl plausibel, Gewichtssumme ≈ 100 %, Datenstand frisch).
4. Bei Erfolg: neuer append-only-Snapshot mit Emittenten-Stichtag, Abrufzeitpunkt und Quelle.
5. Bei Abruf- oder Validierungsfehler: letzter valider Snapshot bleibt online; Adapter-Gesundheitszustand zeigt den Fehler; nach der festgelegten Standardfrist von 72 Stunden Übergang in Zustand `stale`.

### iShares-Abruf mit Produkt-ID-Cache

1. ISIN→Produkt-ID-Auflösung erfolgt beim ersten Abruf und wird lokal persistent gespeichert.
2. Folgeabrufe nutzen den Cache.
3. Erst ein Abruf-Fehlschlag invalidiert den Cache und führt zur erneuten Auflösung.

### Bootstrap der Anwendung

1. Leere Datenbank: Jeder UI-Aufruf leitet auf das Registrierungsformular um.
2. Erster registrierter Benutzer wird automatisch Administrator.
3. Danach ist die öffentliche Registrierung dauerhaft geschlossen; weitere Benutzer legt nur der Administrator an.

### Client-Lebenszyklus

1. Administrator legt Client an; UI erzeugt opakes Token (256 Bit) und zeigt es einmalig.
2. Administrator schaltet Endpunkt-Scopes einzeln frei; optional IP-Einschränkung.
3. Client nutzt Token an HTTP-API und/oder MCP-Endpunkt; Zugriffe werden auditiert.
4. Rotation: neues Token, altes sofort invalid. Sperrung/Widerruf wirkt sofort.

### Update-Prozess

1. Release-Prüfung gegen die GitHub-Releases des Fondslupe-Repos (manuell angestoßen, im Rahmen der Steuerung oder automatisch durch den konfigurierten zeitgesteuerten Self-Update-Impuls).
2. Download mit Integritätsprüfung.
3. Kontrollierter Anwendungsneustart der Installation.
4. Steuerung und Verlauf über UI sowie — für berechtigte Clients — über den MCP-Endpunkt.

## Konfiguration

- **Technologie:** .NET (ASP.NET Core), SQLite — konsistent zum bestehenden Ökosystem und zur IIS-Betriebsweise.
- **UI-Technologie:** Blazor Server (Entscheidung 14) — konsistent zum FinanceManager-Ökosystem.
- **Update-Bibliothek:** `msTools.Updater`, integriert über Adaptermuster (`IUpdateOrchestrator`); der reproduzierbare Bezug erfolgt über das repo-lokale `.nupkg`-Paketquellenmuster (Variante B).
- **GitHub-Token für Issue-Automatik:** minimaler Scope (Issues lesen/schreiben, nur Fondslupe-Repo), Ablage ausschließlich in den maschinellen Secrets.
- **Client-Konfiguration je Client:** opakes Token (nur Hash serverseitig), Scopes, optionale IP-Einschränkung.
- **Betriebsmodus:** ausschließlich lokal/privat (kein öffentlicher Dienst); die Daten unterliegen den Nutzungsbedingungen der Emittenten.
- **Release-Workflow:** Merge nach `staging` erzeugt Pre-Release, Merge nach `main` erzeugt Stable-Release; Windows- und Linux-Version je Release.
- **Milestone-Pull-Requests:** Das Projekt wird in mergefähige Milestones zerlegt. Jeder Milestone erhält einen eigenen Pull Request gegen `staging`; dieser wird bereits mit dem ersten Implementierungscommit des Milestones als Draft erstellt und während des Milestones kontinuierlich aktualisiert, damit Checks frühzeitig laufen. Nach erfolgreichem Review und Merge entsteht das zugehörige Pre-Release; der nächste Milestone erhält einen neuen Pull Request. Der bereits existierende Planungs-/Tracking-PR ist eine dokumentarische Baseline und kann vorab gemergt werden, erzeugt aber mangels Release-Workflow noch kein Release.
- **Statussichtbarkeit:** Während der Entwicklung wird der Fortschritt über das projektbezogene GitHub-Project veröffentlicht — je Entwicklungsschritt ein Projekt-Item mit synchronem Status und Verweis auf den zugehörigen Milestone-Pull-Request; die Zwischenschritte des aktiven Lifecycle sind am aktiven Schritt-Item beziehungsweise seinem verlinkten Pull Request nachvollziehbar.

## Akzeptanzkriterien

1. Bei leerer Datenbank leitet die UI auf das Registrierungsformular um; der erste Benutzer wird Administrator; danach ist die Registrierung nicht mehr erreichbar.
2. Der Administrator kann Benutzer anlegen; diese können sich interaktiv anmelden.
3. Der Administrator kann Clients anlegen; das erzeugte Token ist einmalig sichtbar und danach nicht mehr abrufbar. Gesperrte Clients erhalten auf `/api/`-Endpunkten keinen Zugriff; Widerruf wirkt sofort.
4. Der Master-Schalter unterbindet im deaktivierten Zustand nachweislich alle Emittenten-Netzabrufe (Tageslauf und On-Demand), während gespeicherte Snapshots weiter lesbar bleiben.
5. Der Administrator kann ISIN hinzufügen, sperren und löschen; gesperrte ISIN liefern weder Daten aus noch werden sie erneuert.
6. Für die ISIN `IE00B4X9L533` (HSBC) und mindestens eine iShares-ISIN liefert `GET /api/funds/{isin}/holdings` nach Erstabruf vollständige, validierte Positionen mit Quellen-Stichtag und Quellenausweis.
7. Eine unbekannte ISIN eines unterstützten Emittenten durchläuft `pending` → `available` ohne manuellen Eingriff.
8. Die tägliche Aktualisierung erzeugt versionierte Snapshots; zwei aufeinanderfolgende Stände desselben Fonds sind per `changes`-Endpunkt differenzierbar.
9. Ein manipuliertes/veraltetes Fixture (Gewichtssumme ≠ 100 %, leere Positionsliste, Datenstand älter als Schwellwert) führt nachweislich nicht zum Überschreiben des letzten validen Snapshots, sondern zu `stale` mit sichtbarer Adapter-Gesundheitsmeldung.
10. `/health` und der Adapter-Gesundheitsendpunkt antworten auf der Testinstanz.
11. Tests laufen ohne Netzzugriff (Fixture-basiert); CI auf `staging` ist grün.
12. Keine Tokens, Zugangsdaten oder maschinenlokalen Pfade im Repository; Client-Tokens werden ausschließlich als Hash gespeichert.
13. Ein Client mit ausschließlich `data:read`-Scope kann weder Historie/Änderungen noch Update-Endpunkte aufrufen; die Freischaltung weiterer Scopes durch den Administrator wirkt ohne Token-Rotation.
14. Der Update-Prozess ist über `msTools.Updater` integriert: Release-Prüfung, Download und Anwendung eines Updates auf der Testinstanz laufen automatisiert; der Vorgang ist über den MCP-Endpunkt durch einen berechtigten Client steuerbar und in der UI sichtbar.
15. Die automatische Issue-Erstellung bei unbekanntem Emittenten nutzt ein auf das Fondslupe-Repo beschränktes GitHub-Token; das Token liegt in den maschinellen Secrets und nirgendwo sonst.
16. Die iShares-Produkt-ID wird nach erstmaliger Auflösung aus dem lokalen Cache bedient; erst ein Abruf-Fehlschlag führt zur erneuten Auflösung.
17. Jeder Milestone-Pull Request zielt auf `staging`; vor seinem Merge sind alle für den jeweiligen Stand erforderlichen Checks erfolgreich. Der letzte fachliche Milestone endet ebenfalls in einem erfolgreich geprüften Pull Request gegen `staging`.
18. Der Merge des Pull Requests nach `staging` durch den Owner löst die Erstellung eines als Pre-Release gekennzeichneten GitHub-Releases aus; ein Merge nach `main` erzeugt ein Stable-Release. Beide Releases sind in GitHub herunterladbar.
19. Jedes GitHub-Release enthält installierbare beziehungsweise ausführbare Artefakte für Windows und Linux.
20. Das Repository enthält eine Installationsanleitung nach dem referenzierten Webserver-Setup-Pattern sowie die passenden übernommenen Git-Hooks aus der Pattern-Collection.
21. Jeder Implementierungs-Milestone besitzt von seinem ersten Implementierungscommit an einen eigenen Draft-Pull-Request gegen `staging`; dieser Pull Request wird bis zum Milestone-Abschluss kontinuierlich aktualisiert, sodass die verfügbaren Checks frühzeitig und wiederholt laufen. Nach dem Merge beginnt der nächste Milestone mit einem neuen Pull Request.
22. Der Projektfortschritt wird über ein GitHub-Project am User-Account veröffentlicht und gepflegt: je Entwicklungsschritt ein Projekt-Item mit Titel, Statusfeld passend zu `Offen`/`In Arbeit`/`Fertig`/`Blockiert` und Verweis auf zugehöriges Issue beziehungsweise Pull Request, synchron zum projektlokalen `steps.md`. Eine projekteigene `status.html` entfällt ersatzlos; die lokale Wiederaufnahmequelle bleibt `steps.md`.
23. Die erste für Installation und Agentenbetrieb freigegebene Pre-Release-Version enthält den betrieblichen Walking Skeleton einschließlich abgesicherter Client-Token-Infrastruktur, lokalem CLI-/Setup-Provisionierungsweg, Update-Endpunkten und MCP-gesteuerter Update-Fähigkeit. Sie verwendet keinen festen oder hart codierten API-Token und ermöglicht dem Agenten die kontrollierte Registrierung eines eigenen Update-Clients.

24. Die Update-Orchestrierung enthält ein konfigurierbares automatisches Self-Update: zeitgesteuerte, installationslokale automatische Release-Prüfung und Update-Anwendung (beispielsweise nächtlich), mit konfigurierbarem Release-Kanal (Pre-Release/Stable), gemeinsamer Sperrlogik mit manuell ausgelösten Updates, Auditierung jeder automatischen Ausführung und einem Fehlerverhalten ohne Wiederholungsschleife.
25. Die erstmalige Einrichtung der produktiven Linux-Installation auf der FinanceManager-Maschine ist ein eigener Projektschritt: Installation aus dem herunterladbaren Release-Artefakt nach der öffentlichen Installationsanleitung, systemd-Betrieb, Reverse-Proxy-Anbindung, Provisionierung des Agenten-Clients und MCP-Registrierung sowie das erste reale produktive Programmupdate, das über den MCP-Endpunkt ausgelöst und bis zur laufenden neuen Version nachgewiesen wird.
26. Sobald die produktive Installation besteht, wird nach jeder weiteren neuen Pre-Release-Version die automatische Aktualisierung des produktiven Servers überwacht und nachgewiesen — teils durch ein über den MCP-Endpunkt ausgelöstes Update, teils durch Beobachtung des automatischen nächtlichen Self-Updates; beide Wege werden über die Folgemilestones hinweg jeweils mehrfach real ausgeübt.

## Explizite Nicht-Ziele

- **Keine Echtzeitkurse** und **keine Stammdaten-Suche** über das für den Abruf Notwendige hinaus.
- **Keine Weiterverteilung als öffentlicher Dienst:** Betrieb ausschließlich lokal/privat; die Daten unterliegen den Nutzungsbedingungen der Emittenten.
- **Keine Datensimulation:** Der Dienst liefert niemals Schätzwerte oder lückenhafte Daten als scheinbar vollständige Bestände aus; nicht unterstützte Emittenten werden als `unsupported` ausgewiesen.
- **Keine Client-Zertifikate (mTLS) und kein OAuth2-JWT-Apparat** in der ersten Ausbaustufe (upgrade-offen gehalten).
- **Keine Emittenten-Abrufe in Unit-/Integrationstests** — Fixtures mit aufgezeichneten Antwortbeispielen; Live-Abrufe nur als bewusster Verifikationsschritt gegen die Testinstanz.
- **Keine impliziten Rechte:** Neue Endpunktgruppen sind für bestehende Clients nicht automatisch freigeschaltet.
- **Keine Lösung der Emittenten-Heterogenität in konsumierenden Anwendungen** (insbesondere FinanceManager) — dafür existiert dieser Dienst.

## Offene Fragen

Keine ungeklärten offenen Fragen. Die ursprünglich offenen Punkte wurden durch den Nutzer am 2026-12-29 entschieden beziehungsweise sind als implementierungsnahe Planungsentscheidungen festgelegt:

1. **Scope-Granularität einzelner Endpunkte:** Wird bei der Implementierung aus den Endpunktgruppen abgeleitet; zusätzlich zu den vier Mindest-Scopes ist ein expliziter `operations:read`-Scope für reine Betriebs-/Adapter-Gesundheitsdaten vorgesehen.
2. **`stale` und Datenstand-Frische:** `stale` nach 72 Stunden ohne erfolgreichen validierten Erneuerungslauf; der Emittenten-Stichtag gilt bis zu 10 Kalendertage als frisch. Beide Werte sind konfigurierbare Standardwerte.
3. **Plausibilitätsschwellen bei Volldeckung:** Gewichtssumme zwischen 98 % und 102 %; eine Zeilenzahl-Abweichung um mehr als 50 % gegenüber einem validen Referenzsnapshot ist verdächtig/ablehnend. Werte bleiben konfigurierbar.
4. **UI-Technologie:** Blazor Server ist verbindlich.
5. **Teildeckung bei Spiegelquellen:** Teildeckung wird explizit ausgewiesen und mit eigenem Validierungsprofil geprüft; es wird keine 100-%-Gewichtssumme erwartet und keine Volldeckung vorgetäuscht.
6. **Löschung von ISIN:** Die ausdrückliche Administrator-Löschung entfernt Bestände und Historie hart als bewusste append-only-Ausnahme; keine anonymisierte/tombstoned Historie. Das Löschereignis wird auditiert; Backups werden nicht rückwirkend verändert.
7. **Bezug von `msTools.Updater`:** Es wird Variante B verwendet: repo-lokales `.nupkg`-Paketquellenmuster.
8. **Auslieferung in Milestones:** Die bisherige Vorstellung eines einzelnen kontinuierlich fortgeschriebenen Implementierungs-PRs wird ersetzt durch eigene Draft-PRs je mergefähigem Milestone. Der bestehende Planungs-/Tracking-PR kann als dokumentarische Baseline gemergt werden, erzeugt aber noch kein Release.
9. **Frühe Betriebsversion:** Die erste für Installation und Agentenbetrieb freigegebene Version soll Health, Persistenzgrundlage, Update-Workflow und MCP-Updatesteuerung enthalten. Sie dient der realen Betriebsprüfung und der Registrierung eines Agenten-Clients; sie ist nicht bereits die fachlich nutzbare Datenquelle.
10. **Kein fester API-Token:** Auch frühe Zwischenversionen verwenden ausschließlich zufällige opake Client-Tokens nach dem endgültigen Sicherheitsmodell. Bis zur UI erfolgt die Provisionierung über einen lokalen CLI-/Setup-Weg.
11. **Erste fachlich nutzbare Datenquelle:** Der HSBC-Verifikationsfall `IE00B4X9L533` reicht für die erste reale Datenversion aus. Eine vorherige leere ISIN-API ist nur ein Vertragsmeilenstein für die parallele FinanceManager-Integration.
12. **Linux-Zieltopologie:** Sobald ein für die Anbindung geeignetes Release existiert, soll die Fondslupe auf derselben Linux-Maschine wie der produktive FinanceManager mit Reverse-Proxy-Anbindung installiert werden. Die konkrete erstmalige Installation ist noch aufzubauen und maschinenlokal zu dokumentieren.

13. **Projektstatus über GitHub Projects:** Die Veröffentlichung des Projektfortschritts erfolgt über ein GitHub-Project (erstmals mit diesem Projekt erprobt) statt über eine projekteigene `status.html`. Die maschinenlokale Umgebungsbeschreibung trägt GitHub Projects als Projektverwaltungswerkzeug mit verifiziertem Zugriffsweg; `steps.md` bleibt die lokale Wiederaufnahmequelle.
14. **Installationszeitpunkte je Milestone:** Der Projektplan weist je Schritt ausdrücklich aus, ob und in welcher Form ab diesem Milestone eine installierbare Version vorliegt und in welcher Umgebung sie betrieben wird.
15. **Produktivbetrieb und fortgesetzte Update-Kette:** Die erstmalige produktive Linux-Einrichtung mit dem ersten produktiven MCP-gesteuerten Update ist ein eigener Projektschritt. Danach wird die produktive Aktualisierung bei jeder neuen Version überwacht — abwechselnd über MCP-ausgelöste Updates und das automatische nächtliche Self-Update, damit beide Wege fortlaufend real bewiesen bleiben.

## Belegte Vorgaben vs. Annahmen

### Belegte Vorgaben (wort- oder sinngemäß aus issue.md)

- Ziel, Ausgangslage und sämtliche funktionale Anforderungen (ISIN-Abfrage, Historie, Validierung, Adapter-Architektur, UI-Bereiche, Update-Prozess/MCP, Betrieb/Transparenz) entsprechen den Abschnitten „Ziel", „Funktionale Anforderungen", „Update-Prozess und MCP" und „Betrieb und Transparenz" von issue.md.
- Die 14 Entscheidungen vom 28.12.2026 (Repository/Workflow, append-only-Historie, Ehrlichkeit vor Vollständigkeit, Pflichtvalidierung, Emittenten-Schonung, Spiegelquellen, UI, opake API-Tokens, msTools.Updater von Beginn an, MCP-Endpunkt, einheitliche API mit endpunktbezogener Client-Freischaltung, GitHub-Issue-Automatik mit beschränktem Token, iShares-ID-Cache, Blazor Server).
- Die Endpunkt-Bezeichnungen (`GET /api/funds/{isin}/holdings`, `/status`, `/history`, `/changes`, `GET /api/adapters/health`, `GET /health`) und die Scope-Namen (`data:read`, `analysis:read`, `update:control`, `admin`).
- Die Zustände `available`, `pending`, `unsupported`, `stale`.
- Token-Eigenschaften: 256 Bit Entropie, einmalige Anzeige, nur Hash serverseitig, konstantzeitiger Vergleich, sofortiger Widerruf.
- Die Verifikationsfälle (sechs ISIN mit Emittenten und Zugängen) und die kritischen Befunde (Akamai-Bot-Schutz bei iShares, produkt-ID-zentrierte API, Community-Referenz `ucits-etf-issuer-holdings`, schnelle Alterung aktiver Fonds, Stichtag ≠ Abrufdatum).
- Technologievorgaben (.NET/ASP.NET Core, SQLite, Blazor Server, `msTools.Updater` über repo-lokales `.nupkg`-Paketquellenmuster).
- Release- und Lieferprozess (PR gegen `staging`, Pre-/Stable-Releases, Windows- und Linux-Versionen, Installationsanleitung nach Pattern-Collection, Git-Hooks aus der Pattern-Collection).
- Die ursprünglichen 22 Akzeptanzkriterien wurden übernommen beziehungsweise aus den Nutzerentscheidungen präzisiert — Akzeptanzkriterium 22 wurde dabei von `status.html` auf die GitHub-Projects-Fortschrittsverwaltung umgestellt; mit der ergänzten Auslieferungsstrategie wurde das zusätzliche Akzeptanzkriterium 23 zur ersten installierbaren Betriebsversion aufgenommen. Die Akzeptanzkriterien 24 bis 26 leiten sich aus den Nutzerentscheidungen 14/15 her: konfigurierbares automatisches Self-Update, produktive Linux-Einrichtung als eigener Projektschritt mit erstem produktivem MCP-Update sowie fortgesetzte produktive Update-Überwachung je neuer Version.

### Annahmen / interpretierende Einordnungen (nicht wörtlich belegt)

- Die Reihenfolge und Gruppierung der Abläufe in diesem Dokument ist eine strukturierende Darstellung; issue.md beschreibt die Abläufe nicht als nummerierte Sequenzen.
- Lokale Infrastrukturdetails aus issue.md (insbesondere der konkrete Testinstanz-Port aus Akzeptanzkriterium 10) wurden in diesem Dokument bewusst verallgemeinert („Testinstanz"), da das Repository öffentlich ist. Die fachliche Aussage (Health-Endpunkte auf der Verifikationsinstallation erreichbar) bleibt unverändert.
- Die zeitliche Taktung des Update-Prozesses („manuell angestoßen oder im Rahmen der Steuerung") ist eine vorsichtige Wiedergabe — issue.md legt keinen automatischen Prüfzyklus fest.
- In den offenen Fragen aufgeführte Interpretationslücken (z. B. UI-Technologie-Vorbehalt vs. Entscheidung 14) sind als solche gekennzeichnet und nicht als Vorgaben behandelt.
