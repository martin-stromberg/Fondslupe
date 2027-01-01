# Snapshot-, Validierungs- und Zustandskern

## Einordnung dieses Standes

Die Anwendung enthält einen persistenten Kopfkern für Fonds, Emittenten,
Holdings-Snapshots, Positionsdaten und Validierungsentscheidungen. Der Kern ist in diesem
Milestone bewusst intern: Es gibt noch keine öffentliche ISIN-Abfrage, keinen
Emittentenadapter und keinen automatischen Aktualisierungslauf. Deshalb entstehen keine
echten Bestände allein durch den Betrieb der Anwendung, und der Kern führt selbst keine
Netzaufrufe aus.

## Fachliche Datenobjekte

- **Emittenten** besitzen einen eindeutigen, case-insensitiven Schlüssel und eine
  Support-Markierung.
- **Fonds** werden eindeutig über ihre normalisierte ISIN registriert und können einem
  Emittenten zugeordnet werden.
- **Snapshots** sind die einzige Quelle gültiger Positionsdaten. Jeder Snapshot enthält
  den Emittenten-Stichtag, Abrufzeitpunkt, Importzeitpunkt, Quellenschlüssel,
  Quellen-URL, einen eindeutigen Voll-/Teildeckungsausweis, einen Inhaltshash und die
  Positionsanzahl.
- **Positionen** behalten ihre Quellreihenfolge und enthalten — soweit die Quelle sie
  geliefert hat — ISIN, Name, Ticker, Gewicht in Prozent, Land, Sektor, Währung und
  Asset-Klasse. Nicht gelieferte optionale Angaben bleiben leer; der Kern ergänzt keine
  geschätzten oder erfundenen Werte.
- **Validierungsereignisse** sind maschinell lesbare append-only-Ereignisse mit Ergebnis,
  Verletzungscode, Meldung und Metrik-JSON. Sie sind die fachliche Grundlage späterer
  Adapter-Gesundheitsinformationen.

## Append-only- und Wiederholungsverhalten

Validierte Snapshots werden niemals überschrieben oder gelöscht. Zusätzlich zur
Service-Disziplin verhindern Datenbank-Trigger Updates und Deletes auf Snapshot-,
Positions- und Validierungsdaten. Eine exakte Wiederholung desselben fachlichen Inhalts
erzeugt keinen zweiten Snapshot; sie wird dennoch als erfolgreiche Validierung
protokolliert und zählt als Erneuerungslauf. Ändert die Quelle Nutzdaten, entsteht ein
neuer Snapshot, während der frühere Stand unverändert nachlesbar bleibt.

## Pflichtvalidierung vor Übernahme

Jeder importierte Stand wird vor Persistenz geprüft. Die Standardkonfiguration der
Abnahme ist:

| Regel | Standard |
|---|---:|
| Minimale Gewichtssumme bei Volldeckung (einschließlich) | 98 % |
| Maximale Gewichtssumme bei Volldeckung (einschließlich) | 102 % |
| Maximalalter des Emittenten-Stichtags | 10 Kalendertage |
| `stale` ohne erfolgreichen validierten Erneuerungslauf | 72 Stunden |

Zusätzlich gilt:

- Ein zukünftiger Emittenten-Stichtag wird verworfen.
- Eine leere Positionsliste wird immer verworfen, auch beim ersten Snapshot.
- Quellenschlüssel und Quellen-URL sind Pflicht.
- Teildeckung erhält kein Volldeckungs-Gewichtssummenprofil und keine erfundene
  Ergänzung fehlender Positionen.
- Teildeckung kann strukturell nicht als Volldeckung persistiert werden: `full` verwendet
  ausschließlich das Profil `full`; `partial` verlangt ein nichtleeres Profil ungleich
  `full`.

## Deterministische 50-%-Zeilenregel

Basis ist die Positionszahl des jüngsten validen Snapshots derselben ISIN und desselben
Deckungsprofils. Bei Teildeckung kommen zusätzlich nur Snapshots derselben Quelle als
Basis infrage. Die Regel lehnt genau dann ab, wenn die ganzzahlige Ungleichung

```text
2 × abs(neue Zeilenzahl − Referenzzeilenzahl) > Referenzzeilenzahl
```

erfüllt ist. Exakt 50 % oder weniger ist für diese Regel nicht ablehnend. Die
Entscheidung rundet nicht; nur der in Metriken und Meldungen angezeigte Prozentwert wird
auf zwei Nachkommastellen gerundet. Beim ersten validen Snapshot fehlt die Basis, daher
ist die Regel nicht anwendbar. Eine Überschreitung wird als verdächtige Zeilenänderung
mit dem Verletzungscode `suspicious-row-count-change` abgelehnt.

## Zustandsmodell

Der Zustand eines Fonds wird deterministisch aus den persistenten Fakten abgeleitet
statt redundant gespeichert:

| Zustand | Bedeutung |
|---|---|
| `pending` | Der Fonds ist registriert, besitzt aber noch keinen gültigen Snapshot. |
| `available` | Ein gültiger Snapshot existiert und der letzte erfolgreiche validierte Lauf liegt innerhalb der Frischefrist. |
| `stale` | Ein gültiger Snapshot existiert, aber seit dem letzten erfolgreichen validierten Erneuerungslauf ist die konfigurierte Frist erreicht oder überschritten. |
| `unsupported` | Der Fonds oder sein Emittent ist ausdrücklich als nicht unterstützt markiert; dieser Zustand hat Vorrang. |

Ein einzelner Validierungsfehler erzeugt nicht sofort `stale`. Er verändert weder den
letzten gültigen Snapshot noch den Zeitpunkt des letzten erfolgreichen Laufs. Nach einem
erneuten erfolgreichen validierten Lauf wird der Zustand wieder `available`.

## Transaktion und Prozessabbruch

Ein Import läuft in einer unmittelbaren SQLite-Schreibtransaktion. Entweder werden ein
vollständig validierter Snapshot samt allen Positionen und dem Validierungsereignis
gemeinsam sichtbar, oder es wird nur das Ablehnungsereignis sichtbar. Ein Fehler oder
Prozessabbruch vor dem Commit hinterlässt keinen halb geschriebenen gültigen Snapshot;
beim nächsten Öffnen rollt SQLite die unvollständige Transaktion zurück. Frühere gültige
Snapshots und fremde Fonds bleiben davon unberührt.

## Konfiguration

Die Schwellen sind installationslokal konfigurierbar; fehlende Werte verwenden die
verbindlichen Projektstandards.

| Einstellung | Standard |
|---|---:|
| `Fondslupe:SnapshotValidation:FullCoverageMinimumWeightPercent` | `98` |
| `Fondslupe:SnapshotValidation:FullCoverageMaximumWeightPercent` | `102` |
| `Fondslupe:SnapshotValidation:ReferenceDataMaximumAgeDays` | `10` |
| `Fondslupe:SnapshotValidation:StaleAfterHours` | `72` |

Unstimmige Schwellen (etwa Minimum größer als Maximum) oder nicht numerisch
interpretierbare Werte werden beim Start als Konfigurationsfehler abgelehnt.

## Grenzen dieses Milestones

- Es existiert noch kein Adapter und keine Erkennung, ob ein Emittent tatsächlich
  unterstützt werden kann.
- Es existiert noch kein öffentlicher Endpunkt, der `pending`, `available`, `stale` oder
  `unsupported` für Konsumenten ausliefert.
- Es existiert noch kein Tageslauf; das reale Kalendergatter der automatischen
  Aktualisierung wird erst mit den späteren Aktualisierungsschritten und der
  Endverifikation nachgewiesen.
- Eine Quelle, die Teildeckung falsch als Volldeckung deklariert, kann dieser Kern nicht
  semantisch erkennen. Die korrekte Deklaration ist Adapterverantwortung ab dem
  Adapter-Schritt.
