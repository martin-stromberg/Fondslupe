# Anforderung — Schritt 7: ISIN-API mit Lazy Loading und ehrlichen Zuständen

Die folgende Schritt-Spezifikation ist unverändert aus dem Projektplan übernommen.

### Schritt 7: ISIN-API mit Lazy Loading und ehrlichen Zuständen


**Lifecycle-Übergabe:** Zweck, Abhängigkeiten, Beschreibung, betroffene Bereiche, zugeordnete Kettenglieder, Akzeptanzkriterien, Betriebsnachweise sowie der projektübergreifende Gate- und Abschlusskontext dieses Schrittes sind unverändert als vollständige Lifecycle-Eingabe vorgesehen. Der Lifecycle übernimmt sie ohne inhaltliche Kürzung, leitet daraus die Tabellenzeilen seiner `docs/features/{schritt-branch}/todo.md` ab und darf höchstens zusätzliche, nicht abschwächende Präzisierungen ergänzen.

**Zweck:** Die ISIN-zentrierte Kern-API mit ehrlichem Lazy Loading und nicht blockierenden Zuständen bereitstellen.

**Installierbare Version:** Erste fachlich nutzbare Version mit realen validierten Daten (HSBC `IE00B4X9L533`, Lazy Loading) — die erste für die produktive Anbindung geeignete Version.

**Projektübergreifender Schritt-Gate:** Dieser Schritt ist ein eigener Implementierungs-Milestone. Vor seinem ersten Implementierungscommit erzeugt der Projekt-Orchestrator den zugehörigen Schritt-/Milestone-Branch vom aktuellen integrierten Stand, pusht den ersten Implementierungscommit und erstellt daraus den schritt-eigenen Draft-Pull-Request gegen den Projektintegrationsbranch `projekt/fondslupe` (Amendment 2026-12-30, Projektbranch-Modell). Während des Schrittes hält der Projekt-Orchestrator das projektbezogene GitHub-Project synchron zu `steps.md` und `blocked.md` — je Entwicklungsschritt ein Projekt-Item mit Status passend zu `Offen`/`In Arbeit`/`Fertig`/`Blockiert` sowie Verweis auf den zugehörigen Milestone-Pull-Request —, pusht alle weiteren Schritt-Commits in denselben Milestone-Pull-Request und beobachtet alle verfügbaren Checks fail-fast mit unmittelbarer Fehlerdiagnose. Vor der Übergabe zum Owner-Merge müssen Lifecycle, unabhängige Schritt-Abnahme und Registrierung etwaiger externer Restnachweise in `pending-verification.md` abgeschlossen sein. Nach dem Owner-Merge in den Projektintegrationsbranch werden die erforderlichen Post-Merge-Betriebsnachweise beobachtet, der Projektintegrationsbranch in den Projekt-Basisbranch synchronisiert und `chain-evidence.md` fortgeschrieben. Pre-Releases entstehen nicht mehr automatisch beim Schritt-Merge; ihr Auslösemodus folgt der separaten Auftraggeberentscheidung zum Projektbranch-Modell (Amendment 2026-12-30). Erst danach beginnt der nächste Implementierungs-Milestone mit einem neuen Draft-Pull-Request.

**Beschreibung:** Als Konsument benötige ich die geschützten HTTP-Endpunkte `GET /api/funds/{isin}/holdings` und `GET /api/funds/{isin}/status`, damit ich Fondsbestände ISIN-zentriert und nicht blockierend abrufen kann. Bei einer unbekannten ISIN registriert der Dienst den Fonds als gewünscht, stößt Emittenten-Erkennung und Erstabruf asynchron an und antwortet zunächst mit `pending`. Spätere Abrufe liefern nach erfolgreichem, validiertem Erstabruf `available` und den aktuellsten Snapshot oder bei nicht unterstütztem Emittenten ausdrücklich `unsupported`. Der Dienst simuliert niemals Daten und liefert keine Schätzwerte. Alle `/api/`-Endpunkte verwenden die einheitliche Client-Token- und Scope-Prüfung; `data:read` berechtigt zu aktuellen Holdings und Status. Gesperrte ISIN werden vorbereitend berücksichtigt, auch wenn ihre komfortable Verwaltung erst später in der UI erfolgt. Die automatische GitHub-Issue-Erstellung ist in diesem Schritt noch nicht Teil der Lieferung und bleibt als eigenes Kettenglied Schritt 12 zugeordnet. Zusätzlich gehört zum Lieferumfang die Upgrade-Fortsetzung des Vertragsmeilensteins: ISIN, die in Schritt 5 bewusst ohne Abrufauftrag registriert wurden, dürfen nach Einführung der Lazy-Pipeline nicht dauerhaft ohne Daten bleiben, sondern erhalten beim Upgrade oder spätestens bei ihrer nächsten Anfrage genau einen deduplizierten Erstabrufauftrag.

**Abhängigkeiten:** 3, 4, 5, 6

**Betroffene Bereiche:** HTTP-API, Lazy Loading, Zustandsverwaltung, Client-Autorisierung

**Zugeordnete Kettenglieder:** A4, A11, A12, A13; abschließende reale Beweise zu A1, A3

**Akzeptanzkriterien und Verifikation:**

| ID | Akzeptanzkriterium | Verifikation |
|---|---|---|
| 7.1 | Eine unbekannte ISIN eines unterstützten Emittenten liefert unmittelbar nicht blockierend `pending` und erreicht nach abgeschlossenem Fixture-basiertem Erstabruf ohne manuellen Eingriff `available`. | [lokal verifizierbar] |
| 7.2 | Parallel eintreffende Anfragen derselben unbekannten ISIN erzeugen nur eine Registrierung und höchstens einen Erstabrufauftrag. | [lokal verifizierbar] |
| 7.3 | Bei erfolgreichem Snapshot liefert `holdings` Positionen, Quell-Stichtag, Abrufzeitpunkt, Quelle und Validierungsmetriken; `status` liefert Zustand, Emittent, letzten erfolgreichen Abruf und Validierungsmetriken und erfindet bei fehlendem Snapshot keine Positionen. | [lokal verifizierbar] |
| 7.4 | Ein nicht unterstützter Emittent führt stabil zu `unsupported`; die API bleibt auch dann verfügbar, wenn spätere automatische Folgeprozesse fehlschlagen würden. | [lokal verifizierbar] |
| 7.5 | Ein Client mit `data:read` kann Holdings/Status lesen; ein Client ohne Scope kann die Endpunkte nicht aufrufen. Die Trennung zu Analyse- und Update-Rechten wird in den späteren Endpunktschritten erneut gegen reale Endpunkte geprüft. | [lokal verifizierbar] |
| 7.6 | Prozessneustart während eines ausstehenden Erstabrufs führt nicht zu dauerhaft hängendem `pending`: Der Auftrag wird aus persistentem Zustand erneut angestoßen oder kontrolliert als fehlgeschlagen/wiederholbar markiert. | [lokal verifizierbar] |
| 7.7 | Reale Verifikation der HSBC-ISIN `IE00B4X9L533` auf der Testinstanz zeigt den Übergang `pending` → `available` ohne manuellen Eingriff. | [externe Verifikation — bereitgestellte Testinstanz, initialer Client aus Schritt 3 und erreichbare offizielle HSBC-Quelle] |
| 7.8 | In Schritt 5 ohne Abrufauftrag registrierte ISIN bleiben nach Einführung der Lazy-Pipeline nicht dauerhaft ohne Daten: Beim ersten Anwendungsstart nach dem Upgrade oder spätestens bei der nächsten Anfrage einer solchen ISIN entsteht genau ein deduplizierter Erstabrufauftrag, der den normalen `pending` → `available`-Pfad durchläuft; wiederholte oder parallele Anfragen erzeugen keine Doppelaufträge, und bereits vorhandene Registrierungen werden nicht neu angelegt. | [lokal verifizierbar] |

**Betriebsnachweise:**

- Fehler-Injektionen: Adapter-Timeout, Validierungsfehler, parallele gleiche ISIN, Prozessabbruch nach Registrierung vor Abruf, Prozessabbruch während des Abrufs, widerrufener Token während der Abfrage, doppelte Auftragseinreihenfolge, Upgrade mit vorregistrierten ISIN aus dem Vertragsmeilenstein (Auftrag entsteht genau einmal), Anfrage einer vorregistrierten ISIN vor und während des Upgrade-Nachlaufs.
- Kalenderzeit-Gatter: nicht anwendbar für den einzelnen Lazy-Abruf, weil kein Langzeitanspruch besteht; der asynchrone Übergang wird mit kontrollierten Antwortbarrieren statt zufälliger Wartezeiten bewiesen.
- Stabilitätsbilanz: Fehler im Erstabruf erzeugen keine Teilsnapshots, keine simulierten Daten und keine verlorenen gewünschten ISIN; bestehende Snapshots und andere Fonds bleiben unverändert.
- Konkreter Verifikationsort: lokale API-End-to-End-Tests mit gesteuerten Adapter-Fixtures; reale Testinstanz-Verifikation nach Bereitstellung.
- Nicht anwendbare Injektion: Release-/Update-Störungen sind nicht anwendbar, weil die ISIN-API keine Update-Funktion besitzt; sie wird separat in Schritt 2/19 geprüft.
