# Anforderung — Schritt 4: Snapshot-, Validierungs- und Zustandskern

## Ausgangstext und verbindliche Eingabe

Die verbindliche Schrittdefinition steht im Projektplan Abschnitt „Schritt 4: Snapshot-, Validierungs- und Zustandskern“. Dieses Artefakt übernimmt Zweck, Beschreibung, Abhängigkeiten und Akzeptanzkriterien ohne fachliche Abschwächung.

## Ziel

Ein verlässlicher, vollständig netzunabhängig testbarer fachlicher Kopfkern verwaltet Fonds, Emittenten, validierte Holdings-Snapshots, Quellen, Validierungsverletzungen und die expliziten Zustände `available`, `pending`, `unsupported` und `stale`, damit spätere API-, Adapter- und Aktualisierungsschritte niemals ungeprüfte oder überschriebene Bestände ausliefern.

## Fachliche Anforderungen

1. Snapshots werden append-only mit Emittenten-Stichtag, Abrufzeitpunkt, Quelle/Quellen-URL sowie eindeutigem Voll-/Teildeckungsausweis persistiert.
2. Positionen enthalten die von der Quelle gelieferten Attribute ISIN, Name, Ticker, Gewicht in Prozent, Land, Sektor, Währung und Asset-Klasse. Nicht gelieferte optionale Angaben bleiben leer und werden nicht erfunden.
3. Jeder importierte Bestand wird vor Übernahme validiert. Validierungsfehler erzeugen keinen neuen gültigen Snapshot und lassen den letzten validen Snapshot unverändert lesbar.
4. Volldeckung verlangt eine Gewichtssumme einschließlich der Grenzen 98–102 %. Der Emittenten-Stichtag darf nicht in der Zukunft liegen und höchstens 10 Kalendertage alt sein. Eine leere Positionsliste ist immer abzulehnen.
5. `stale` entsteht standardmäßig nach 72 Stunden ohne erfolgreichen validierten Erneuerungslauf, nicht bereits nach einem einzelnen Fehler. Die Schwellwerte sind konfigurierbar; 98/102/10/72 sind die Abnahme-Standardwerte.
6. Die 50-%-Zeilenregel ist ganzzahlig und rundungsfrei: überschritten genau dann, wenn `2 × abs(neu − referenz) > referenz`. Exakt 50 % ist nicht ablehnend, streng mehr ist verdächtig und wird abgelehnt. Beim ersten validen Snapshot fehlt die Basis. Bei Teildeckung wird nur innerhalb derselben Quelle und desselben Teildeckungsprofils verglichen.
7. Teildeckung darf nicht als Volldeckung persistiert werden und erhält ein eigenes Validierungsprofil ohne Ergänzung fehlender Positionen.
8. Wiederholte Verarbeitung derselben Quelle erzeugt keine unerwarteten Duplikate oder Überschreibungen; frühere Snapshots bleiben unverändert nachlesbar.
9. Prozessabbruch oder Datenbankfehler während Persistenz/Validierung dürfen keine halb geschriebenen gültigen Snapshots erzeugen.
10. Validierungsverletzungen werden sichtbar und maschinell auswertbar als vorbereitende Adapter-Gesundheitsinformation gespeichert.

## Akzeptanzkriterien

| ID | Akzeptanzkriterium | Verifikation |
|---|---|---|
| 4.1 | Jeder gespeicherte Snapshot enthält Positionen mit den verfügbaren Attributen ISIN, Name, Ticker, Gewicht, Land, Sektor, Währung und Asset-Klasse sowie Emittenten-Stichtag, Abrufzeitpunkt, Quelle/Quellen-URL und eindeutigem Voll-/Teildeckungsausweis. Nicht gelieferte optionale Positionsattribute bleiben ausdrücklich leer. | lokal |
| 4.2 | Wiederholte Verarbeitung derselben Quelle erzeugt keine unerwarteten Duplikate oder Überschreibungen; frühere Snapshots bleiben unverändert nachlesbar. | lokal |
| 4.3 | Manipulierte Fixtures mit Gewichtssumme außerhalb von 98–102 % bei Volldeckung, leerer Positionsliste, zukünftigem Stichtag oder einem Datenstand älter als 10 Kalendertage werden verworfen und erzeugen eine sichtbare Validierungsverletzung. | lokal |
| 4.4 | Nach einem Validierungsfehler bleibt der letzte valide Snapshot unverändert auslesbar und darf nicht durch den fehlerhaften Bestand ersetzt werden. | lokal |
| 4.5 | Die Zustandsübergänge sind deterministisch und maschinell abbildbar; `stale` entsteht erst nach 72 Stunden ohne erfolgreichen validierten Erneuerungslauf und nicht bereits beim ersten einzelnen Fehler. | lokal |
| 4.6 | Teildeckung kann nicht als Volldeckung persistiert werden; für teilgedeckte Quellen gilt ein eigenes Validierungsprofil ohne erfundene Ergänzung fehlender Positionen. | lokal |
| 4.7 | Prozessneustart während einer Persistenz- oder Validierungsoperation führt nicht zu halb geschriebenen gültigen Snapshots. | lokal |
| 4.8 | Die 50-%-Zeilenregel ist an Grenzfällen bewiesen: Referenzbasis und ganzzahlige Ungleichung sind dokumentiert, exakt 50 % wird nicht abgelehnt, streng mehr als 50 % wird als verdächtig markiert und abgelehnt, beim ersten validen Snapshot entfällt die Regel mangels Basis, und Teildeckung vergleicht nur innerhalb desselben Quellen-/Teildeckungsprofils. | lokal |

## Abhängigkeiten und Nicht-Ziele

- Abhängigkeiten: Schritte 1 und 2; die Client-Sicherheit aus Schritt 3 wird nicht verändert.
- Keine UI, keine externe Netznutzung, keine echten Emittentenabrufe, keine Adapter-Erkennung, keine ISIN-API und kein Tageslauf.
- Der externe Aktualisierungsnachweis der Testinstanz ist nicht Teil der lokalen Kernlogik und wird nach Bereitstellung/Owner-Merge als externer Restpunkt geführt.

## Offene Fragen

Keine.
