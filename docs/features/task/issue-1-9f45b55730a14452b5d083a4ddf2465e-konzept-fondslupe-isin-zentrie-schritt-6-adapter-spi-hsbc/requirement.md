# Anforderung — Schritt 6: Adapter-SPI und HSBC-Verifikationsadapter

Die folgende Schritt-Spezifikation ist unverändert aus dem Projektplan übernommen.

### Schritt 6: Adapter-SPI und HSBC-Verifikationsadapter


**Lifecycle-Übergabe:** Zweck, Abhängigkeiten, Beschreibung, betroffene Bereiche, zugeordnete Kettenglieder, Akzeptanzkriterien, Betriebsnachweise sowie der projektübergreifende Gate- und Abschlusskontext dieses Schrittes sind unverändert als vollständige Lifecycle-Eingabe vorgesehen. Der Lifecycle übernimmt sie ohne inhaltliche Kürzung, leitet daraus die Tabellenzeilen seiner `docs/features/{schritt-branch}/todo.md` ab und darf höchstens zusätzliche, nicht abschwächende Präzisierungen ergänzen.

**Zweck:** Die Adapter-Plugin-Architektur und den ersten real verifizierbaren HSBC-Adapter unter ausschließlicher Emittenten-Egress-Kontrolle etablieren.

**Installierbare Version:** Installierbar wie zuvor; interne Adaptergrundlage mit HSBC-Verifikationsadapter — noch keine neue Konsumentenfunktion.

**Projektübergreifender Schritt-Gate:** Dieser Schritt ist ein eigener Implementierungs-Milestone. Vor seinem ersten Implementierungscommit erzeugt der Projekt-Orchestrator den zugehörigen Schritt-/Milestone-Branch vom aktuellen integrierten Stand, pusht den ersten Implementierungscommit und erstellt daraus den schritt-eigenen Draft-Pull-Request gegen den Projektintegrationsbranch `projekt/fondslupe` (Amendment 2026-12-30, Projektbranch-Modell). Während des Schrittes hält der Projekt-Orchestrator das projektbezogene GitHub-Project synchron zu `steps.md` und `blocked.md` — je Entwicklungsschritt ein Projekt-Item mit Status passend zu `Offen`/`In Arbeit`/`Fertig`/`Blockiert` sowie Verweis auf den zugehörigen Milestone-Pull-Request —, pusht alle weiteren Schritt-Commits in denselben Milestone-Pull-Request und beobachtet alle verfügbaren Checks fail-fast mit unmittelbarer Fehlerdiagnose. Vor der Übergabe zum Owner-Merge müssen Lifecycle, unabhängige Schritt-Abnahme und Registrierung etwaiger externer Restnachweise in `pending-verification.md` abgeschlossen sein. Nach dem Owner-Merge in den Projektintegrationsbranch werden die erforderlichen Post-Merge-Betriebsnachweise beobachtet, der Projektintegrationsbranch in den Projekt-Basisbranch synchronisiert und `chain-evidence.md` fortgeschrieben. Pre-Releases entstehen nicht mehr automatisch beim Schritt-Merge; ihr Auslösemodus folgt der separaten Auftraggeberentscheidung zum Projektbranch-Modell (Amendment 2026-12-30). Erst danach beginnt der nächste Implementierungs-Milestone mit einem neuen Draft-Pull-Request.

**Beschreibung:** Als Betreiber benötige ich eine erweiterbare Adapter-Plugin-Fähigkeit und einen ersten vollständig geprüften Emittenten-Adapter für HSBC, damit der Dienst reale Bestände in ein einheitliches Positionsmodell überführen kann, ohne Emittentenheterogenität in konsumierende Anwendungen zu verlagern. Die Adapter-Fähigkeit umfasst Selbstbeschreibung, Emittenten-Erkennung, Quellbezug, Abruf, Normalisierung und Übergabe an die Pflichtvalidierung. Die Selbstbeschreibung enthält mindestens Adaptername, Emittent, Quellentyp, Quellen-URL, unterstützte Deckungsart und Adapterversion. Das einheitliche Positionsmodell umfasst soweit geliefert ISIN, Name, Ticker, Gewicht, Land, Sektor, Währung und Asset-Klasse. Jeder Abruf erfolgt ausschließlich über die einzige Emittenten-Egress-Gateway-Stelle; Adapter erzeugen keine eigenen direkten HTTP-, Socket- oder Native-Curl-Verbindungen. HSBC wird mit der ISIN `IE00B4X9L533` als Verifikationsfall fixture-basiert getestet. Tests verwenden ausschließlich aufgezeichnete Antwortbeispiele und führen keine externen Netzaufrufe aus. Zusätzlich ist ein bewusster, einmaliger realer Verifikationsschritt auf der Testinstanz vorgesehen. Der Adapter muss den Emittenten-Stichtag aus den Quelldaten übernehmen, die Quelle benennen und keine fehlenden Positionsdaten erfinden.

**Abhängigkeiten:** 4

**Betroffene Bereiche:** Adapter-SPI, Emittenten-Erkennung, HSBC, Fixture-Testbasis

**Zugeordnete Kettenglieder:** A5, A6, A7, A8

**Akzeptanzkriterien und Verifikation:**

| ID | Akzeptanzkriterium | Verifikation |
|---|---|---|
| 6.1 | Die Adapter-Fähigkeit kann Emittenten eindeutig erkennen, einen passenden Adapter auswählen und unbekannte Emittenten ohne Schätzung als nicht unterstützt kennzeichnen. | [lokal verifizierbar] |
| 6.2 | Der HSBC-Adapter normalisiert das aufgezeichnete Fixture vollständig in das einheitliche Positionsmodell, einschließlich soweit geliefert Name, ISIN, Ticker, Gewicht, Land, Sektor, Währung, Asset-Klasse und Stichtag; nicht gelieferte Felder bleiben nachweislich leer statt erfunden. | [lokal verifizierbar] |
| 6.3 | Beschädigte, leere, strukturell veränderte oder veraltete HSBC-Fixtures führen zu kontrollierten Adapter- beziehungsweise Validierungsfehlern und nicht zu Teilschätzungen. | [lokal verifizierbar] |
| 6.4 | Der Adapter führt pro angefragter ISIN nur die notwendigen Abrufe aus und verzichtet auf Fondslisten-Scans sowie parallele Massenabfragen. | [lokal verifizierbar] |
| 6.5 | Quelle, Quellen-URL und Quell-Stichtag sind in jedem normalisierten Ergebnis und in der Adapter-Selbstbeschreibung nachvollziehbar. | [lokal verifizierbar] |
| 6.6 | Der Adapter ist über die einzige Emittenten-Egress-Gateway-Stelle so in den kopflosen Ausführungspfad einbindbar, dass ein einzelner HSBC-Abruf ohne UI ausgelöst und protokolliert werden kann; dieser Einbindungsnachweis erfolgt lokal mit Gateway-Testdouble. Die reale Ausführung gehört ausdrücklich zu Schritt 7 beziehungsweise dessen externem Restnachweis und ist keine Abschlussbedingung von Schritt 6. | [lokal verifizierbar] |
| 6.7 | Ein statischer beziehungsweise scanbasierter Architekturtest weist nach, dass der HSBC-Adapter keine eigene direkte Netzclient-, Socket- oder Native-Curl-Verbindung neben der Egress-Gateway-Stelle aufbaut. | [lokal verifizierbar] |
| 6.8 | Die Eignung der Community-Referenz `ucits-etf-issuer-holdings` als fachliche Referenz für Adapter-Verhalten und Datenmodell ist dokumentiert geprüft: übernehmbare Konzepte, Abweichungen, Lizenz-/Nutzungsgrenzen und Grund für Übernahme beziehungsweise Nichtübernahme. Ist die Referenz nicht verfügbar oder nicht passend, wird dies ausdrücklich festgehalten; es entsteht keine ungeprüfte Abhängigkeit und keine behauptete Übernahme. | [lokal verifizierbar] und [externe Verifikation — öffentlich erreichbare Community-Referenz] |

**Betriebsnachweise:**

- Fehler-Injektionen: HTTP-Timeout, HTTP-Fehlerstatus, ungültiges XLS/JSON-ähnliches Format je nach tatsächlicher Quelle, abgeschnittene Datei, geänderte Spalten, leere Tabelle, alter Stichtag, unbekannte ISIN, unbekannter Emittent. Alle Injektionen lokal über Testdoubles/Fixtures.
- Kalenderzeit-Gatter: nicht anwendbar für den Einzeladapter; zeitliche Erneuerung gehört zum Tageslauf in Schritt 9.
- Stabilitätsbilanz: Adapterfehler verändern keine bestehenden Snapshots und verursachen keine weiteren Quellenabrufe; Fixture-Ergebnisse bleiben deterministisch.
- Konkreter Verifikationsort: lokale Fixture- und Adaptertests; reale Einzelverifikation auf der Testinstanz unmittelbar nach dem ersten bereitstellungsfähigen Stand.
- Nicht anwendbare Injektion: GitHub- und Update-Fehler sind nicht anwendbar, weil dieser Schritt weder Issue-Automatik noch Update-Verhalten verändert.
